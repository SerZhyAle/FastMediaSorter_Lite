Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Security
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Model

''' <summary>W3 dialog scene registration (M23) and the kit implementation of <see cref="IServerSetupDialogs"/>
''' and <see cref="IServerAdminDialogs"/> (FMSWIN-0393 stages 15-G1 and 15-G2).</summary>
Friend NotInheritable Class ServerDialogs
    Private Sub New()
    End Sub

    Friend Const FixtureSecretPlaceholder As String = "SAMPLE-NOT-A-REAL-SECRET-VALUE"
    Private Const FixtureConnString As String = "FMSEXCH1:example-not-a-working-connection-string"
    Private Const FixtureSignInLink As String = "https://example.invalid/#sample"
    Private Const FixtureInviteCode As String = "K7QM-4TXR-SAMPLE"

    Friend Shared Function Scenes(ctx As ManagerPageContext) As DialogScene()
        Dim winId As String = ServerWindowSpec.WindowId
        Dim noopSave As Func(Of DraftValues, CancellationToken, Task(Of DraftResult)) =
            Function(d, ct) Task.FromResult(DraftResult.Applied)

        Return New DialogScene() {
            New DialogScene(ServerSetupDialog.DialogId, winId,
                            Function(state) BuildSetupScene(state)) With {
                .States = New String() {"default", "invalid", "result"}},
            New DialogScene(HandOverDialogs.PasswordId, winId,
                            Function(state) HandOverDialogs.Password("anna", Function() FixtureSecretPlaceholder,
                                                                     generated:=True, offerOwn:=True, kept:=False)) With {
                .States = New String() {"default"}},
            New DialogScene(HandOverDialogs.ConnectionStringId, winId,
                            Function(state) BuildConnectionStringScene()) With {
                .States = New String() {"default"}},
            New DialogScene(HandOverDialogs.ConnectionStringQrId, winId,
                            Function(state) HandOverDialogs.ConnectionStringQr(FixtureConnString)) With {
                .States = New String() {"default"}},
            New DialogScene(AccountDialog.AddId, winId,
                            Function(state) AccountDialog.Build(AccountDialogMode.Add, ServerTarget.Local, "", False, noopSave,
                                                                firstAccount:=Not IsState(state, "invalid"),
                                                                initialLogin:=If(IsState(state, "invalid"), "a b", ""))) With {
                .States = New String() {"default", "invalid"}},
            New DialogScene(AccountDialog.ResetId, winId,
                            Function(state) AccountDialog.Build(AccountDialogMode.Reset, ServerTarget.Local, "anna", False, noopSave)) With {
                .States = New String() {"default"}},
            New DialogScene(AccountDialog.KindId, winId,
                            Function(state) AccountDialog.Build(AccountDialogMode.Kind, ServerTarget.Remote, "anna", False, noopSave,
                                                                currentKind:=AccountDialog.KindMember, offeredOverride:=True)) With {
                .States = New String() {"default"}},
            New DialogScene(LimitsDialog.DialogId, winId,
                            Function(state) LimitsDialog.Build(ServerTarget.Local, "anna",
                                                               New ExchangeAccountLimits With {.DevicesPerAccount = 5, .ClipboardMaxBytes = 1048576L * 10L},
                                                               noopSave)) With {
                .States = New String() {"default"}},
            New DialogScene(InvitationDialogs.CreateId, winId,
                            Function(state) InvitationDialogs.Create(ServerTarget.Local, noopSave, offeredOverride:=True)) With {
                .States = New String() {"default"}},
            New DialogScene(InvitationDialogs.SharedCodeId, winId,
                            Function(state) InvitationDialogs.SharedCode(ServerTarget.Local, InvitationDialogs.KindMember, False, noopSave, offeredOverride:=True)) With {
                .States = New String() {"default"}},
            New DialogScene(InvitationDialogs.CreatedId, winId,
                            Function(state) InvitationDialogs.Created(New InvitationCreated(
                                New ServerActionResult("", True), FixtureInviteCode, FixtureConnString,
                                ExchangeServerRows.KindCaption(InvitationDialogs.KindMember), InvitationDialogs.KindMember))) With {
                .States = New String() {"default"}},
            New DialogScene(InvitationDialogs.NoAddressId, winId,
                            Function(state) InvitationDialogs.NoAddress()) With {
                .States = New String() {"default"}},
            New DialogScene(HandOverDialogs.AdminPasswordId, winId,
                            Function(state) HandOverDialogs.AdminPassword(isSignIn:=False,
                                                                          check:=Function(s, ct) Task.FromResult(Of String)(Nothing))) With {
                .States = New String() {"default"}},
            New DialogScene(LocalAccountPickerDialog.DialogId, winId,
                            Function(state) LocalAccountPickerDialog.Build(New String() {"anna", "bob", "family"}, "anna")) With {
                .States = New String() {"default"}}}.
            Concat(RemoteDialogs.Scenes(ctx)).
            ToArray()
    End Function

    Private Shared Function BuildSetupScene(state As String) As WizardDialog
        Dim holder As New ServerSetupDialog.Holder()
        Dim login As String = "anna"
        If IsState(state, "invalid") Then
            login = "a b"
        ElseIf IsState(state, "result") Then
            holder.Result = New ExchangeWizardResult With {
                .Outcome = ExchangeWizardOutcome.Done,
                .AccountCreated = True,
                .Login = "anna",
                .Password = "",
                .LocalAddress = "127.0.0.1:22022",
                .PublicEndpoint = "exchange.example.org:22022",
                .Fingerprint = "SHA256:Qm9ndXMgc2NlbmUgZmluZ2VycHJpbnQgZm9yIHByb2Jl"}
        End If
        Dim fixtureConn As Func(Of ExchangeProcess.ConnectionStringResult) =
            Function() New ExchangeProcess.ConnectionStringResult With {
                .Outcome = ExchangeProcess.ConnectionStringOutcome.Made,
                .Text = FixtureConnString}
        Return ServerSetupDialog.Build(FixturePorts.Instance, login, False, True, holder, fixtureConn)
    End Function

    Private Shared Function BuildConnectionStringScene() As EditorDialog
        Dim holder As New ConnectionStringHolder With {
            .Result = New ExchangeProcess.ConnectionStringResult With {
                .Outcome = ExchangeProcess.ConnectionStringOutcome.Made,
                .Text = FixtureConnString}}
        Dim make As Func(Of String, String, ExchangeProcess.ConnectionStringResult) =
            Function(name, login) New ExchangeProcess.ConnectionStringResult With {
                .Outcome = ExchangeProcess.ConnectionStringOutcome.Made,
                .Text = FixtureConnString}
        Return HandOverDialogs.ConnectionString(make, Function(t) FixtureSignInLink, holder)
    End Function

    Private Shared Function IsState(state As String, name As String) As Boolean
        Return String.Equals(state, name, StringComparison.Ordinal)
    End Function

    ''' <summary>Harmless wizard ports for scene construction; never runs the wizard.</summary>
    Friend NotInheritable Class FixturePorts
        Implements IExchangeWizardPorts

        Friend Shared ReadOnly Instance As New FixturePorts()

        Private Sub New()
        End Sub

        Public Function Inspect() As ExchangeProcess.InspectReport Implements IExchangeWizardPorts.Inspect
            Throw New InvalidOperationException("FixturePorts never executes.")
        End Function
        Public Function ServiceExists() As Boolean Implements IExchangeWizardPorts.ServiceExists
            Throw New InvalidOperationException("FixturePorts never executes.")
        End Function
        Public Function IsConsoleRunning() As Boolean Implements IExchangeWizardPorts.IsConsoleRunning
            Throw New InvalidOperationException("FixturePorts never executes.")
        End Function
        Public Function GeneratePassword() As String Implements IExchangeWizardPorts.GeneratePassword
            Throw New InvalidOperationException("FixturePorts never executes.")
        End Function
        Public Function AddAccountAsync(login As String, secret As String, ct As CancellationToken) As Task(Of ExchangeAdminReply) Implements IExchangeWizardPorts.AddAccountAsync
            Throw New InvalidOperationException("FixturePorts never executes.")
        End Function
        Public Function Start() As ExchangeProcess.StartOutcome Implements IExchangeWizardPorts.Start
            Throw New InvalidOperationException("FixturePorts never executes.")
        End Function
        Public Function AgentOffered() As Boolean Implements IExchangeWizardPorts.AgentOffered
            Throw New InvalidOperationException("FixturePorts never executes.")
        End Function
        Public Function ProbeAsync(server As String, ct As CancellationToken) As Task(Of ExchangeCertificateInfo) Implements IExchangeWizardPorts.ProbeAsync
            Throw New InvalidOperationException("FixturePorts never executes.")
        End Function
        Public Function EnrollAsync(request As ExchangeEnrollRequest, ct As CancellationToken) As Task(Of ExchangeEnrollResult) Implements IExchangeWizardPorts.EnrollAsync
            Throw New InvalidOperationException("FixturePorts never executes.")
        End Function
        Public Function MachineName() As String Implements IExchangeWizardPorts.MachineName
            Throw New InvalidOperationException("FixturePorts never executes.")
        End Function
        Public Function DelayAsync(milliseconds As Integer, ct As CancellationToken) As Task Implements IExchangeWizardPorts.DelayAsync
            Throw New InvalidOperationException("FixturePorts never executes.")
        End Function
    End Class
End Class

''' <summary>Kit implementation of <see cref="IServerSetupDialogs"/> and <see cref="IServerAdminDialogs"/>.
''' Opens follow-up hand-over dialogs only after the primary dialog has closed (never nested).</summary>
Friend NotInheritable Class KitServerSetupDialogs
    Implements IServerSetupDialogs, IServerAdminDialogs

    Public Function AskPassword(owner As IntPtr) As String Implements IServerSetupDialogs.AskPassword
        Dim entered As String = Nothing
        Dim spec As SecretDialog = HandOverDialogs.AdminPassword(
            isSignIn:=False,
            confirm:=False,
            check:=Function(secret, ct)
                       Dim verdict As ExchangePasswordPolicy.Verdict = ExchangePasswordPolicy.Check(secret)
                       If verdict <> ExchangePasswordPolicy.Verdict.Accepted Then
                           Return Task.FromResult(ExchangeText.PolicyReason(verdict))
                       End If
                       entered = secret
                       Return Task.FromResult(Of String)(Nothing)
                   End Function)
        Dim outcome As DialogOutcome = KitDialogs.Show(owner, spec)
        If outcome Is Nothing OrElse Not outcome.IsAffirmative Then
            entered = Nothing
            Return Nothing
        End If
        Return entered
    End Function

    Public Function ShowSetup(owner As IntPtr, ports As IExchangeWizardPorts, defaultLogin As String, firstRun As Boolean,
                              enrollThisPc As Boolean) As ExchangeWizardResult Implements IServerSetupDialogs.ShowSetup
        Dim run As New ServerSetupDialog.Holder()
        KitDialogs.Show(owner, ServerSetupDialog.Build(ports, defaultLogin, firstRun, enrollThisPc, run))
        Dim r As ExchangeWizardResult = run.Result
        If r Is Nothing Then Return Nothing
        If Not String.IsNullOrEmpty(r.Password) Then
            Dim secret As String = r.Password
            Try
                KitDialogs.Show(owner, HandOverDialogs.Password(r.Login, Function() secret,
                                                                generated:=True, offerOwn:=False, kept:=run.Kept,
                                                                subject:=ExchangePasswordSubject.Account))
            Finally
                secret = Nothing
            End Try
        End If
        r.Wipe()
        If Not firstRun AndAlso run.OpenAddressSettings AndAlso r.AccountCreated AndAlso String.IsNullOrEmpty(r.PublicEndpoint) Then
            KitShellSession.OpenServerWindow?.Invoke(ExchangeNetworkPage.PageId)
        End If
        Return r
    End Function

    Public Sub ShowConnectionString(owner As IntPtr, make As Func(Of String, String, ExchangeProcess.ConnectionStringResult),
                                    link As Func(Of String, String)) Implements IServerSetupDialogs.ShowConnectionString
        Dim last As New ConnectionStringHolder()
        Dim outcome As DialogOutcome = KitDialogs.Show(owner, HandOverDialogs.ConnectionString(make, link, last))
        If outcome IsNot Nothing AndAlso outcome.IsAffirmative AndAlso last.Made Then
            KitDialogs.Show(owner, HandOverDialogs.ConnectionStringQr(last.Result.Text))
        End If
    End Sub

    Public Function ShowAddAccount(owner As IntPtr, firstAccount As Boolean) As AccountDialogInput Implements IServerAdminDialogs.ShowAddAccount
        Dim captured As AccountDialogInput = Nothing
        Dim spec As EditorDialog = AccountDialog.Build(
            AccountDialogMode.Add, ServerTarget.Local, "", preferTyped:=False,
            firstAccount:=firstAccount,
            save:=Function(d, ct)
                      Dim login As String = ExchangeLoginRules.Normalize(If(d.Get(Of String)("account.login"), ""))
                      If ExchangeLoginRules.Check(login) <> ExchangeLoginRules.Verdict.Accepted Then
                          Return Task.FromResult(DraftResult.Refused(ExchangeAdminText.LoginHint(), "account.login"))
                      End If
                      Dim modeVal As String = If(d.IsChanged("account.password.mode"), d.Get(Of String)("account.password.mode"), AccountDialog.PasswordModeGenerate)
                      Dim typed As SecureString = Nothing
                      If String.Equals(modeVal, AccountDialog.PasswordModeType, StringComparison.Ordinal) Then
                          Dim refusal As String = TakeCheckedSecret(d, "account.password", typed)
                          If refusal IsNot Nothing Then Return Task.FromResult(DraftResult.Refused(refusal, "account.password"))
                      End If
                      captured = New AccountDialogInput With {.Login = login, .Kind = AccountDialog.KindMember, .TypedPassword = typed}
                      Return Task.FromResult(DraftResult.Applied)
                  End Function)
        Dim outcome As DialogOutcome = KitDialogs.Show(owner, spec)
        If outcome Is Nothing OrElse Not outcome.IsAffirmative Then
            captured?.TypedPassword?.Dispose()
            Return Nothing
        End If
        Return captured
    End Function

    Public Function ShowResetPassword(owner As IntPtr, login As String, preferTyped As Boolean) As AccountDialogInput Implements IServerAdminDialogs.ShowResetPassword
        Dim captured As AccountDialogInput = Nothing
        Dim initialMode As String = If(preferTyped, AccountDialog.PasswordModeType, AccountDialog.PasswordModeGenerate)
        Dim spec As EditorDialog = AccountDialog.Build(
            AccountDialogMode.Reset, ServerTarget.Local, login, preferTyped:=preferTyped,
            save:=Function(d, ct)
                      Dim modeVal As String = If(d.IsChanged("account.password.mode"), d.Get(Of String)("account.password.mode"), initialMode)
                      Dim typed As SecureString = Nothing
                      If String.Equals(modeVal, AccountDialog.PasswordModeType, StringComparison.Ordinal) Then
                          Dim refusal As String = TakeCheckedSecret(d, "account.password", typed)
                          If refusal IsNot Nothing Then Return Task.FromResult(DraftResult.Refused(refusal, "account.password"))
                      End If
                      Dim signOut As Boolean = If(d.IsChanged("account.signout"), d.Get(Of Boolean)("account.signout"), True)
                      captured = New AccountDialogInput With {.Login = login, .TypedPassword = typed, .SignOutEveryDevice = signOut}
                      Return Task.FromResult(DraftResult.Applied)
                  End Function)
        Dim outcome As DialogOutcome = KitDialogs.Show(owner, spec)
        If outcome Is Nothing OrElse Not outcome.IsAffirmative Then
            captured?.TypedPassword?.Dispose()
            Return Nothing
        End If
        Return captured
    End Function

    Public Function ShowAccountLimits(owner As IntPtr, login As String, current As ExchangeAccountLimits) As ExchangeAccountLimits Implements IServerAdminDialogs.ShowAccountLimits
        Dim captured As ExchangeAccountLimits = Nothing
        Dim spec As EditorDialog = LimitsDialog.Build(
            ServerTarget.Local, login, current,
            save:=Function(d, ct)
                      captured = LimitsDialog.ExtractLocalLimits(d, current)
                      Return Task.FromResult(DraftResult.Applied)
                  End Function)
        Dim outcome As DialogOutcome = KitDialogs.Show(owner, spec)
        If outcome Is Nothing OrElse Not outcome.IsAffirmative Then Return Nothing
        Return captured
    End Function

    Public Function ShowGeneratedPassword(owner As IntPtr, login As String, password As SecureString, kept As Boolean,
                                          subject As ExchangePasswordSubject) As Boolean Implements IServerAdminDialogs.ShowGeneratedPassword
        Dim plain As String = ExchangeAccountOps.ToPlain(password)
        Try
            Dim offerOwn As Boolean = (subject <> ExchangePasswordSubject.Administrator)
            Dim spec As EditorDialog = HandOverDialogs.Password(login, Function() plain,
                                                                generated:=True, offerOwn:=offerOwn, kept:=kept, subject:=subject)
            Dim outcome As DialogOutcome = KitDialogs.Show(owner, spec)
            Return outcome IsNot Nothing AndAlso String.Equals(outcome.AnswerId, HandOverDialogs.OwnPasswordAnswer, StringComparison.Ordinal)
        Finally
            plain = Nothing
        End Try
    End Function

    Public Sub ShowKeptPassword(owner As IntPtr, login As String, password As SecureString) Implements IServerAdminDialogs.ShowKeptPassword
        Dim plain As String = ExchangeAccountOps.ToPlain(password)
        Try
            Dim spec As EditorDialog = HandOverDialogs.Password(login, Function() plain,
                                                                generated:=False, offerOwn:=False, kept:=True)
            KitDialogs.Show(owner, spec)
        Finally
            plain = Nothing
        End Try
    End Sub

    Public Function PickLocalAccount(owner As IntPtr, logins As IReadOnlyList(Of String)) As String Implements IServerAdminDialogs.PickLocalAccount
        Dim outcome As DialogOutcome = KitDialogs.Show(owner, LocalAccountPickerDialog.Build(logins))
        If outcome Is Nothing OrElse Not outcome.IsAffirmative Then Return Nothing
        Return outcome.Picked
    End Function

    Public Function ShowCreateInvitation(owner As IntPtr) As String Implements IServerAdminDialogs.ShowCreateInvitation
        Dim chosen As String = Nothing
        Dim spec As EditorDialog = InvitationDialogs.Create(
            ServerTarget.Local,
            save:=Function(d, ct)
                      Dim k As String = If(d.IsChanged("inv.kind"), d.Get(Of String)("inv.kind"), InvitationDialogs.KindMember)
                      chosen = If(OutwardAccessFeatures.IsOffered() AndAlso String.Equals(k, InvitationDialogs.KindGuest, StringComparison.OrdinalIgnoreCase),
                                  InvitationDialogs.KindGuest, InvitationDialogs.KindMember)
                      Return Task.FromResult(DraftResult.Applied)
                  End Function)
        Dim outcome As DialogOutcome = KitDialogs.Show(owner, spec)
        If outcome Is Nothing OrElse Not outcome.IsAffirmative Then Return Nothing
        Return chosen
    End Function

    Public Sub ShowInvitationCreated(owner As IntPtr, created As InvitationCreated) Implements IServerAdminDialogs.ShowInvitationCreated
        If created Is Nothing Then Return
        KitDialogs.Show(owner, InvitationDialogs.Created(created))
    End Sub

    Public Function ShowSharedInvitation(owner As IntPtr, currentKind As String, preferTyped As Boolean) As SharedInvitationInput Implements IServerAdminDialogs.ShowSharedInvitation
        Dim captured As SharedInvitationInput = Nothing
        Dim initialKind As String = If(String.Equals(currentKind, InvitationDialogs.KindGuest, StringComparison.OrdinalIgnoreCase),
                                       InvitationDialogs.KindGuest, InvitationDialogs.KindMember)
        Dim initialMode As String = If(preferTyped, InvitationDialogs.PasswordModeType, InvitationDialogs.PasswordModeGenerate)
        Dim spec As EditorDialog = InvitationDialogs.SharedCode(
            ServerTarget.Local, initialKind, preferTyped,
            save:=Function(d, ct)
                      Dim k As String = If(d.IsChanged("shared.kind"), d.Get(Of String)("shared.kind"), initialKind)
                      If Not OutwardAccessFeatures.IsOffered() AndAlso String.Equals(k, InvitationDialogs.KindGuest, StringComparison.OrdinalIgnoreCase) Then
                          Return Task.FromResult(DraftResult.Refused(OutwardAccessFeatures.Reason(), "shared.kind"))
                      End If
                      Dim modeVal As String = If(d.IsChanged("shared.password.mode"), d.Get(Of String)("shared.password.mode"), initialMode)
                      Dim typed As SecureString = Nothing
                      If String.Equals(modeVal, InvitationDialogs.PasswordModeType, StringComparison.Ordinal) Then
                          Dim refusal As String = TakeCheckedSecret(d, "shared.password", typed)
                          If refusal IsNot Nothing Then Return Task.FromResult(DraftResult.Refused(refusal, "shared.password"))
                      End If
                      captured = New SharedInvitationInput With {
                          .Kind = If(OutwardAccessFeatures.IsOffered() AndAlso String.Equals(k, InvitationDialogs.KindGuest, StringComparison.OrdinalIgnoreCase),
                                     InvitationDialogs.KindGuest, InvitationDialogs.KindMember),
                          .TypedPassword = typed}
                      Return Task.FromResult(DraftResult.Applied)
                  End Function)
        Dim outcome As DialogOutcome = KitDialogs.Show(owner, spec)
        If outcome Is Nothing OrElse Not outcome.IsAffirmative Then
            captured?.TypedPassword?.Dispose()
            Return Nothing
        End If
        Return captured
    End Function

    ''' <summary>Reads a typed secret from <paramref name="d"/>, validates it against the password policy, and returns an
    ''' independent copy owned by the caller (EditorView.Closed wipes the draft's own SecureStrings).</summary>
    Private Shared Function TakeCheckedSecret(d As DraftValues, rowId As String, ByRef copy As SecureString) As String
        copy = Nothing
        Dim taken As SecureString = d.TakeSecret(rowId)
        Dim plain As String = ExchangeAccountOps.ToPlain(taken)
        Try
            Dim verdict As ExchangePasswordPolicy.Verdict = ExchangePasswordPolicy.Check(plain)
            If verdict <> ExchangePasswordPolicy.Verdict.Accepted Then
                Return ExchangeText.PolicyReason(verdict)
            End If
            copy = taken.Copy()
            copy.MakeReadOnly()
            Return Nothing
        Finally
            plain = Nothing
        End Try
    End Function
End Class
