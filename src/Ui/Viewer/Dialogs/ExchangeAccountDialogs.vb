#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Net
Imports System.Runtime.CompilerServices
Imports System.Security
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports Sza.UiKit.Model

''' <summary>D5 exchange account dialogs (22-G, structure/v-dialogs.md 4.6, 5.1, 5.2):
''' exchange-password-change, exchange-connect, exchange-standard-save / exchange-standard-read.
''' Masked secret rows have no reveal control; secrets leave only inside Save and are wiped when the dialog closes.</summary>
Friend NotInheritable Class ExchangeAccountDialogs

    Private Sub New()
    End Sub

    ''' <summary>exchange-password-change (structure/v-dialogs.md 4.6): old password, new password twice, policy note.
    ''' Refusal order: old empty -> new and repeat differ -> policy failure.</summary>
    Friend Shared Function PasswordChange(accountName As String,
                                          accepted As StrongBox(Of ExchangePasswordChangeAnswer)) As EditorDialog
        Dim oldRow As New SecretSetting("old", ExchangeEntryText.ChangePasswordOldLabel()) With {
            .HasValue = Function() False}
        Dim newRow As New SecretSetting("new", ExchangeEntryText.ChangePasswordNewLabel()) With {
            .HasValue = Function() False}
        Dim repeatRow As New SecretSetting("repeat", ExchangeEntryText.ChangePasswordRepeatLabel()) With {
            .HasValue = Function() False}
        Dim policy As New InfoSetting("policy", String.Empty) With {
            .Value = Function() ExchangeEntryText.PasswordPolicyNote()}
        Dim group As New SettingGroup("password", String.Empty) With {
            .Collapsible = False,
            .Flow = GroupFlow.OneColumn,
            .Rows = New SettingBase() {oldRow, newRow, repeatRow, policy}}
        Dim save As Func(Of DraftValues, CancellationToken, Task(Of DraftResult)) =
            Function(draft As DraftValues, token As CancellationToken)
                Using oldValue As SecureString = draft.TakeSecret("old")
                    Dim oldText As String = If(oldValue Is Nothing, String.Empty, New NetworkCredential(String.Empty, oldValue).Password)
                    If oldText.Length = 0 Then
                        Return Task.FromResult(DraftResult.Refused(ExchangeEntryText.ChangePasswordNeedOld(), "old"))
                    End If
                    Using newValue As SecureString = draft.TakeSecret("new"),
                          repeatValue As SecureString = draft.TakeSecret("repeat")
                        Dim newText As String = If(newValue Is Nothing, String.Empty, New NetworkCredential(String.Empty, newValue).Password)
                        Dim repeatText As String = If(repeatValue Is Nothing, String.Empty, New NetworkCredential(String.Empty, repeatValue).Password)
                        If Not String.Equals(newText, repeatText, StringComparison.Ordinal) Then
                            Return Task.FromResult(DraftResult.Refused(ExchangeEntryText.PasswordsDiffer(), "new"))
                        End If
                        Dim verdict As Integer = ExchangePasswordVerdict.Of(newText)
                        If verdict >= 0 Then
                            Return Task.FromResult(DraftResult.Refused(ExchangeEntryText.PasswordPolicyFailure(verdict), "new"))
                        End If
                        accepted.Value = New ExchangePasswordChangeAnswer(oldText, newText)
                        Return Task.FromResult(DraftResult.Applied)
                    End Using
                End Using
            End Function
        Return New EditorDialog("exchange-password-change", ExchangeEntryText.ChangePasswordTitle(accountName),
                                New SettingGroup() {group}, save) With {
            .Width = DialogWidth.Medium,
            .SaveCaption = ExchangeEntryText.ChangePasswordButton(),
            .InitialFocus = "old",
            .HeaderMark = "exchange-mark",
            .Draft = New DraftValues()}
    End Function

    ''' <summary>Door target of exchange-password-change (4.0.7): kit only.</summary>
    Friend Shared Function ChangePasswordKit(owner As IWin32Window, accountName As String) As ExchangePasswordChangeAnswer
        Dim accepted As New StrongBox(Of ExchangePasswordChangeAnswer)()
        Dim outcome As DialogOutcome = KitDialogHost.Show(owner, PasswordChange(accountName, accepted))
        Return If(outcome.IsAffirmative, accepted.Value, Nothing)
    End Function

    ''' <summary>exchange-connect (structure/v-dialogs.md 5.1): join or re-sign an exchange account, or register by
    ''' invitation. Classification comes exclusively from ExchangeConnectInput.Classify; nothing is sent before Save.</summary>
    Friend Shared Function Connect(initialText As String, signInAgain As ExchangeEntry,
                                   accepted As StrongBox(Of ExchangeEntry),
                                   Optional ownerHandle As IntPtr = Nothing,
                                   Optional ports As ExchangeConsumerPorts = Nothing) As EditorDialog
        Dim signInMode As Boolean = signInAgain IsNot Nothing
        Dim initialInput As String = If(signInMode, signInAgain.Server, If(initialText, String.Empty).Trim())
        Dim initialLogin As String = If(signInMode, signInAgain.Login, String.Empty)
        Dim pinOfEntry As String = If(signInMode, signInAgain.Pin, String.Empty)
        Dim values As New DraftValues()
        Dim helperFailure As String = String.Empty
        Dim lastInputSeen As String = initialInput
        Dim loginHintApplied As String = String.Empty

        Dim currentInput As Func(Of String) =
            Function()
                Dim raw As String = values.Get(Of String)("input")
                Dim text As String = If(raw Is Nothing, initialInput, raw)
                If Not String.Equals(text, lastInputSeen, StringComparison.Ordinal) Then
                    lastInputSeen = text
                    helperFailure = String.Empty
                End If
                Return text
            End Function

        Dim classify As Func(Of ExchangeConnectInput) =
            Function() ExchangeConnectInput.Classify(currentInput())

        Dim useSharedWord As Func(Of Boolean) =
            Function() Not signInMode AndAlso Not classify().HasInvitation AndAlso values.Get(Of Boolean)("use-invitation-word")

        Dim isRegister As Func(Of Boolean) =
            Function() Not signInMode AndAlso (classify().HasInvitation OrElse useSharedWord())

        Dim applyInput As Action(Of IEditorSession, String) =
            Sub(session As IEditorSession, text As String)
                helperFailure = String.Empty
                lastInputSeen = text
                Dim parsed As ExchangeConnectInput = ExchangeConnectInput.Classify(text)
                If Not signInMode AndAlso parsed.Value IsNot Nothing AndAlso parsed.Value.Login.Length > 0 Then
                    Dim existingLogin As String = If(values.Get(Of String)("login"), initialLogin)
                    If String.IsNullOrEmpty(existingLogin) OrElse String.Equals(existingLogin, loginHintApplied, StringComparison.Ordinal) Then
                        loginHintApplied = parsed.Value.Login
                        session.Values.SetValue("login", parsed.Value.Login)
                    End If
                End If
                session.Values.SetValue("input", text)
                session.Refresh()
            End Sub

        Dim initialParsed As ExchangeConnectInput = ExchangeConnectInput.Classify(initialInput)
        If Not signInMode AndAlso initialLogin.Length = 0 AndAlso initialParsed.Value IsNot Nothing AndAlso initialParsed.Value.Login.Length > 0 Then
            initialLogin = initialParsed.Value.Login
            loginHintApplied = initialLogin
        End If

        Dim serverGroup As New SettingGroup("server", Localization.T("Сервер")) With {
            .Collapsible = False,
            .Flow = GroupFlow.OneColumn,
            .Rows = New SettingBase() {
                New InfoSetting("intro", String.Empty) With {
                    .Value = Function() If(Not signInMode AndAlso classify().HasInvitation,
                                           ExchangeEntryText.RegisterIntro(),
                                           If(useSharedWord(), ExchangeEntryText.RegisterWithWordIntro(), ExchangeEntryText.ConnectIntro()))},
                New TextSetting("input", ExchangeEntryText.InputLabel()) With {
                    .LtrValue = True,
                    .Read = Function() initialInput,
                    .EnabledWhen = Function() Not signInMode},
                New InfoSetting("destination", String.Empty) With {
                    .Value = Function() DestinationText(classify(), helperFailure),
                    .Tone = Function() DestinationTone(classify(), helperFailure),
                    .VisibleWhen = Function() DestinationText(classify(), helperFailure).Length > 0}}}

        Dim accountGroup As New SettingGroup("account", Localization.T("Учётная запись")) With {
            .Collapsible = False,
            .Flow = GroupFlow.OneColumn,
            .Rows = New SettingBase() {
                New BoolSetting("use-invitation-word", ExchangeEntryText.UseInvitationWordLabel()) With {
                    .Read = Function() False,
                    .VisibleWhen = Function() Not signInMode AndAlso Not classify().HasInvitation},
                New SecretSetting("invitation-word", ExchangeEntryText.InvitationWordLabel()) With {
                    .Description = ExchangeEntryText.InvitationWordNote(),
                    .HasValue = Function() False,
                    .VisibleWhen = useSharedWord},
                New TextSetting("login", ExchangeEntryText.LoginLabel()) With {
                    .LtrValue = True,
                    .Read = Function() initialLogin,
                    .EnabledWhen = Function() Not signInMode},
                New SecretSetting("password", ExchangeEntryText.PasswordLabel()) With {
                    .HasValue = Function() False},
                New SecretSetting("password2", ExchangeEntryText.PasswordTwiceLabel()) With {
                    .HasValue = Function() False,
                    .VisibleWhen = isRegister},
                New InfoSetting("policy", String.Empty) With {
                    .Value = Function() ExchangeEntryText.PasswordPolicyNote(),
                    .VisibleWhen = isRegister}}}

        Dim commands As EditorCommand() = {
            New EditorCommand("paste", ExchangeEntryText.PasteButton(),
                Async Function(s As IEditorSession)
                    Dim decoded As QrDecodeResult = Await QrCodeDecoder.DecodeClipboardAsync()
                    If decoded.Succeeded Then
                        applyInput(s, decoded.Text)
                    Else
                        helperFailure = decoded.FailureMessage
                        s.Notify(decoded.FailureMessage, Tone.Danger)
                        s.Refresh()
                    End If
                End Function) With {
                .Glyph = "action.paste",
                .DisabledReason = Function(v) If(signInMode, ExchangeEntryText.ConnectTitle(), Nothing)},
            New EditorCommand("open-file", ExchangeEntryText.OpenFileButton(),
                Function(s As IEditorSession)
                    Dim picked As ExchangeConnectFileRead = ViewerDialogDoors.ReadConnectFile(s.OwnerHandle)
                    If picked.Cancelled Then Return Task.CompletedTask
                    If picked.Succeeded Then
                        applyInput(s, picked.Text)
                    Else
                        helperFailure = picked.FailureMessage
                        s.Notify(picked.FailureMessage, Tone.Danger)
                        s.Refresh()
                    End If
                    Return Task.CompletedTask
                End Function) With {
                .Glyph = "action.choose-file",
                .DisabledReason = Function(v) If(signInMode, ExchangeEntryText.ConnectTitle(), Nothing)}}

        Dim uiSync As SynchronizationContext = SynchronizationContext.Current

        Dim save As Func(Of DraftValues, CancellationToken, Task(Of DraftResult)) =
            Async Function(draft As DraftValues, ct As CancellationToken) As Task(Of DraftResult)
                Dim inputText As String = If(draft.Get(Of String)("input"), initialInput)
                Dim loginText As String = If(draft.Get(Of String)("login"), initialLogin)
                Dim parsedNow As ExchangeConnectInput = ExchangeConnectInput.Classify(inputText)
                Dim hasStringInvitation As Boolean = Not signInMode AndAlso parsedNow.HasInvitation
                Dim useSharedNow As Boolean = Not signInMode AndAlso Not hasStringInvitation AndAlso draft.Get(Of Boolean)("use-invitation-word")
                Dim registerNow As Boolean = hasStringInvitation OrElse useSharedNow
                Dim typed As String = String.Empty
                Dim typedAgain As String = String.Empty
                Dim sharedWord As String = String.Empty
                Try
                    Using pwdSecret As SecureString = draft.TakeSecret("password"),
                          pwd2Secret As SecureString = draft.TakeSecret("password2"),
                          wordSecret As SecureString = draft.TakeSecret("invitation-word")
                        If pwdSecret IsNot Nothing Then typed = New NetworkCredential(String.Empty, pwdSecret).Password
                        If pwd2Secret IsNot Nothing Then typedAgain = New NetworkCredential(String.Empty, pwd2Secret).Password
                        If useSharedNow AndAlso wordSecret IsNot Nothing Then sharedWord = New NetworkCredential(String.Empty, wordSecret).Password
                    End Using

                    If useSharedNow AndAlso sharedWord.Length = 0 Then
                        Return DraftResult.Refused(ExchangeEntryText.InvitationWordNeeded(), "invitation-word")
                    End If
                    If registerNow Then
                        If Not String.Equals(typed, typedAgain, StringComparison.Ordinal) Then
                            Return DraftResult.Refused(ExchangeEntryText.PasswordsDiffer(), "password")
                        End If
                        Dim verdict As Integer = ExchangePasswordVerdict.Of(typed)
                        If verdict >= 0 Then
                            Return DraftResult.Refused(ExchangeEntryText.PasswordPolicyFailure(verdict), "password")
                        End If
                    End If

                    Dim effectivePorts As ExchangeConsumerPorts = If(ports, ExchangeConsumerPortsFactory.Create())
                    Dim confirmTrust As Func(Of String, String, Boolean) =
                        Function(hostPort As String, fingerprint As String) As Boolean
                            If uiSync IsNot Nothing AndAlso Not Object.ReferenceEquals(SynchronizationContext.Current, uiSync) Then
                                Dim answer As Boolean = False
                                uiSync.Send(Sub(state) answer = ViewerDialogDoors.ConfirmConnectTrust(ownerHandle, hostPort, fingerprint), Nothing)
                                Return answer
                            End If
                            Return ViewerDialogDoors.ConfirmConnectTrust(ownerHandle, hostPort, fingerprint)
                        End Function

                    Dim result As ExchangeConnectResult = Nothing
                    Try
                        If registerNow Then
                            result = Await ExchangeConnectFlow.RegisterAsync(inputText, loginText, typed,
                                                                             If(useSharedNow, sharedWord, String.Empty),
                                                                             String.Empty, effectivePorts, confirmTrust, ct)
                        Else
                            result = Await ExchangeConnectFlow.RunAsync(inputText, loginText, typed, pinOfEntry, String.Empty,
                                                                        effectivePorts, confirmTrust, ct)
                        End If
                    Catch ex As OperationCanceledException
                        Return DraftResult.Refused(String.Empty, Nothing)
                    Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is IO.IOException
                        AppFileLogger.WriteLine("Exchange: adding a server failed - " & ex.GetType().Name)
                        Return DraftResult.Refused(ExchangeEntryText.FlowFailure(Nothing, registerNow), "input")
                    End Try

                    If result Is Nothing Then Return DraftResult.Refused(String.Empty, Nothing)
                    Select Case result.Kind
                        Case ExchangeConnectResultKind.Added
                            accepted.Value = result.Entry
                            Return DraftResult.Applied
                        Case ExchangeConnectResultKind.PinMismatch
                            Dim isNotNamed As Boolean = result.Input IsNot Nothing AndAlso result.Input.HasPin AndAlso Not result.HasHeldServerEntry
                            ViewerDialogDoors.ShowConnectPinMismatch(ownerHandle, result.Input.Value.Endpoint, result.Expected, result.Seen, isNotNamed)
                            Return DraftResult.Refused(ExchangeEntryText.PinMismatch(result.Input.Value.Endpoint, result.Expected, result.Seen, isNotNamed), "input")
                        Case ExchangeConnectResultKind.Cancelled
                            Return DraftResult.Refused(String.Empty, Nothing)
                        Case Else
                            Dim refusalRow As String = If(useSharedNow AndAlso result.Kind = ExchangeConnectResultKind.Failed AndAlso result.Refusal = ExchangeRefusal.InvitationInvalid,
                                                          "invitation-word", "input")
                            Return DraftResult.Refused(ExchangeEntryText.FlowFailure(result, registerNow), refusalRow)
                    End Select
                Finally
                    typed = String.Empty
                    typedAgain = String.Empty
                    sharedWord = String.Empty
                End Try
            End Function

        Dim focusRow As String = If(initialInput.Length = 0, "input", If(initialLogin.Length = 0 AndAlso Not signInMode, "login", "password"))
        Return New EditorDialog("exchange-connect", ExchangeEntryText.ConnectTitle(),
                                New SettingGroup() {serverGroup, accountGroup}, save) With {
            .Width = DialogWidth.Medium,
            .HeaderMark = "exchange-mark",
            .HelpSurface = "exchange-connect",
            .Draft = values,
            .SaveCaption = ExchangeEntryText.ConnectButton(),
            .SaveCaptionFor = Function(v)
                                  Dim parsed As ExchangeConnectInput = ExchangeConnectInput.Classify(If(v.Get(Of String)("input"), initialInput))
                                  Dim reg As Boolean = Not signInMode AndAlso (parsed.HasInvitation OrElse v.Get(Of Boolean)("use-invitation-word"))
                                  Return If(reg, ExchangeEntryText.RegisterButton(), ExchangeEntryText.ConnectButton())
                              End Function,
            .InitialFocus = focusRow,
            .Commands = commands}
    End Function

    ''' <summary>Door target of exchange-connect (4.0.7): kit only.</summary>
    Friend Shared Function ConnectKit(owner As IWin32Window, initialText As String, signInAgain As ExchangeEntry) As ExchangeEntry
        Dim accepted As New StrongBox(Of ExchangeEntry)()
        Dim handle As IntPtr = If(owner IsNot Nothing, owner.Handle, IntPtr.Zero)
        Dim outcome As DialogOutcome = KitDialogHost.Show(owner, Connect(initialText, signInAgain, accepted, handle))
        Return If(outcome.IsAffirmative, accepted.Value, Nothing)
    End Function

    ''' <summary>FMSWIN-0725: plain-language trust prompt with the verification code behind a collapsed Details group.
    ''' Cancel is the safe default.</summary>
    Friend Shared Function ConfirmTrust(title As String, question As String, fingerprint As String) As EditorDialog
        Dim mainGroup As New SettingGroup("trust-main", String.Empty) With {
            .Collapsible = False,
            .Flow = GroupFlow.OneColumn,
            .Rows = New SettingBase() {
                New InfoSetting("trust-question", String.Empty) With {
                    .Value = Function() If(question, String.Empty)}}}
        Dim detailsGroup As New SettingGroup("trust-details", Localization.T("Подробности")) With {
            .Collapsible = True,
            .InitiallyOpen = False,
            .Flow = GroupFlow.OneColumn,
            .Rows = New SettingBase() {
                New InfoSetting("trust-code", ExchangeEntryText.VerificationCodeLabel()) With {
                    .Value = Function() Localization.LtrValue(If(fingerprint, String.Empty)),
                    .IsData = True}}}
        Dim groups As SettingGroup() = If(String.IsNullOrEmpty(fingerprint),
                                          New SettingGroup() {mainGroup},
                                          New SettingGroup() {mainGroup, detailsGroup})
        Return New EditorDialog("exchange-trust-confirm", If(title, ExchangeEntryText.TrustTitle()),
                                groups,
                                Function(draft, ct) Task.FromResult(DraftResult.Applied)) With {
            .Width = DialogWidth.Medium,
            .HeaderMark = "exchange-mark",
            .Draft = New DraftValues(),
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                New DialogAnswer("trust", Localization.T("Доверять"), AnswerRole.Affirmative)}}
    End Function

    Friend Shared Function ConfirmTrustKit(owner As IWin32Window, title As String, question As String, fingerprint As String) As Boolean
        Dim outcome As DialogOutcome = KitDialogHost.Show(owner, ConfirmTrust(title, question, fingerprint))
        Return outcome.IsAffirmative
    End Function

    ''' <summary>FMSWIN-0725: plain-language mismatch notice with expected and received verification codes behind collapsed Details.</summary>
    Friend Shared Function PinMismatchDialog(title As String, summary As String, expected As String, seen As String) As EditorDialog
        Dim mainGroup As New SettingGroup("mismatch-main", String.Empty) With {
            .Collapsible = False,
            .Flow = GroupFlow.OneColumn,
            .Rows = New SettingBase() {
                New InfoSetting("mismatch-summary", String.Empty) With {
                    .Value = Function() If(summary, String.Empty),
                    .Tone = Function() Tone.Warning}}}
        Dim detailsGroup As New SettingGroup("mismatch-details", Localization.T("Подробности")) With {
            .Collapsible = True,
            .InitiallyOpen = False,
            .Flow = GroupFlow.OneColumn,
            .Rows = New SettingBase() {
                New InfoSetting("mismatch-expected", ExchangeEntryText.ExpectedCodeLabel()) With {
                    .Value = Function() Localization.LtrValue(If(expected, String.Empty)),
                    .IsData = True},
                New InfoSetting("mismatch-seen", ExchangeEntryText.ReceivedCodeLabel()) With {
                    .Value = Function() Localization.LtrValue(If(seen, String.Empty)),
                    .IsData = True}}}
        Return New EditorDialog("exchange-pin-mismatch", If(title, ExchangeEntryText.ConnectTitle()),
                                New SettingGroup() {mainGroup, detailsGroup},
                                Function(draft, ct) Task.FromResult(DraftResult.Applied)) With {
            .Width = DialogWidth.Medium,
            .HeaderMark = "exchange-mark",
            .Draft = New DraftValues(),
            .Answers = New DialogAnswer() {
                New DialogAnswer("close", Localization.T("Закрыть"), AnswerRole.Cancel) With {.IsDefault = True}}}
    End Function

    Friend Shared Sub ShowPinMismatchKit(owner As IWin32Window, title As String, summary As String, expected As String, seen As String)
        KitDialogHost.Show(owner, PinMismatchDialog(title, summary, expected, seen))
    End Sub

    Friend Const DefaultStandardTimeoutMs As Integer = 12000

    ''' <summary>exchange-standard-save / exchange-standard-read (structure/v-dialogs.md 5.2): choose settings groups
    ''' to save to or read from the exchange server standard. When <paramref name="execute"/> is supplied, it runs while
    ''' the dialog stays open; a non-empty refusal message or a timeout keeps the dialog open and shows the sentence.</summary>
    Friend Shared Function Standard(save As Boolean, serverName As String,
                                    accepted As StrongBox(Of IReadOnlyList(Of String)),
                                    Optional sealedMode As Boolean = False,
                                    Optional execute As Func(Of IReadOnlyList(Of String), CancellationToken, Task(Of String)) = Nothing,
                                    Optional timeoutMs As Integer = DefaultStandardTimeoutMs) As EditorDialog
        Dim id As String = If(save, "exchange-standard-save", "exchange-standard-read")
        Dim title As String = If(save, ExchangeEntryText.SaveStandardTitle(serverName), ExchangeEntryText.ReadStandardTitle(serverName))
        Dim confirmCaption As String = If(save, ExchangeEntryText.SaveStandardConfirm(), ExchangeEntryText.ReadStandardConfirm())

        Dim introGroup As New SettingGroup("intro", String.Empty) With {
            .Collapsible = False,
            .Flow = GroupFlow.OneColumn,
            .Rows = New SettingBase() {
                New InfoSetting("explanation", String.Empty) With {
                    .Value = Function() If(save, ExchangeEntryText.SaveStandardExplanation(), ExchangeEntryText.ReadStandardExplanation())},
                New InfoSetting("operator-note", String.Empty) With {
                    .Value = Function() If(sealedMode, ExchangeEntryText.SealedStandardNote(), ExchangeEntryText.OperatorCanReadNote()),
                    .Tone = Function() Tone.Neutral}}}

        Dim groupRows As New List(Of SettingBase)()
        For Each groupId As String In ExchangeSettingsStandard.Groups
            groupRows.Add(New BoolSetting("group." & groupId, ExchangeEntryText.GroupTitle(groupId)) With {
                .Read = Function() True})
        Next
        Dim groupsSection As New SettingGroup("groups", Localization.T("Что включить")) With {
            .Collapsible = False,
            .Flow = GroupFlow.OneColumn,
            .Rows = groupRows.ToArray()}

        Dim firstRowId As String = If(ExchangeSettingsStandard.Groups.Count > 0, "group." & ExchangeSettingsStandard.Groups(0), Nothing)
        Dim pickChosen As Func(Of DraftValues, IReadOnlyList(Of String)) =
            Function(draft As DraftValues)
                Dim ticked As New List(Of String)()
                For Each groupId As String In ExchangeSettingsStandard.Groups
                    If draft.Get(Of Boolean)("group." & groupId) Then ticked.Add(groupId)
                Next
                Return ExchangeSettingsStandard.ChosenGroups(ticked)
            End Function

        Dim validate As Func(Of DraftValues, DraftResult) =
            Function(draft As DraftValues)
                If pickChosen(draft).Count = 0 Then
                    Return DraftResult.Refused(ExchangeEntryText.NoGroupChosen(), firstRowId)
                End If
                Return DraftResult.Applied
            End Function

        Dim saveAction As Func(Of DraftValues, CancellationToken, Task(Of DraftResult)) =
            Async Function(draft As DraftValues, ct As CancellationToken) As Task(Of DraftResult)
                Dim chosen As IReadOnlyList(Of String) = pickChosen(draft)
                If chosen.Count = 0 Then
                    Return DraftResult.Refused(ExchangeEntryText.NoGroupChosen(), firstRowId)
                End If
                If execute IsNot Nothing Then
                    Dim effectiveTimeoutMs As Integer = If(timeoutMs > 0, timeoutMs, DefaultStandardTimeoutMs)
                    Dim noAnswer As String = If(save, ExchangeEntryText.SaveStandardNoAnswer(), ExchangeEntryText.ReadStandardNoAnswer())
                    Using deadline As New CancellationTokenSource(effectiveTimeoutMs)
                        Using linked As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct, deadline.Token)
                            Dim runTask As Task(Of String) = execute.Invoke(chosen, linked.Token)
                            Dim waitTask As Task = Task.Delay(Timeout.Infinite, linked.Token)
                            Dim finished As Task = Await Task.WhenAny(runTask, waitTask)
                            If finished IsNot runTask Then
                                Dim unused = runTask.ContinueWith(Sub(t)
                                                                      Dim ignored = t.Exception
                                                                  End Sub, TaskContinuationOptions.OnlyOnFaulted)
                                If ct.IsCancellationRequested Then
                                    Return DraftResult.Refused(String.Empty, Nothing)
                                End If
                                Return DraftResult.Refused(noAnswer, Nothing)
                            End If
                            Dim refusal As String
                            Try
                                refusal = Await runTask
                            Catch ex As OperationCanceledException
                                If ct.IsCancellationRequested Then
                                    Return DraftResult.Refused(String.Empty, Nothing)
                                End If
                                Return DraftResult.Refused(noAnswer, Nothing)
                            End Try
                            If Not String.IsNullOrEmpty(refusal) Then
                                Return DraftResult.Refused(refusal, Nothing)
                            End If
                        End Using
                    End Using
                End If
                accepted.Value = chosen
                Return DraftResult.Applied
            End Function

        Return New EditorDialog(id, title, New SettingGroup() {introGroup, groupsSection}, saveAction) With {
            .Width = DialogWidth.Medium,
            .HeaderMark = "exchange-mark",
            .HelpSurface = "exchange-settings-standard",
            .Draft = New DraftValues(),
            .SaveCaption = confirmCaption,
            .Validate = validate,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel),
                New DialogAnswer("save", confirmCaption, AnswerRole.Affirmative) With {.IsDefault = True}}}
    End Function

    ''' <summary>Door target of exchange-standard (4.0.7): kit only.</summary>
    Friend Shared Function StandardKit(owner As IWin32Window, save As Boolean, serverName As String, sealedMode As Boolean) As IReadOnlyList(Of String)
        Dim accepted As New StrongBox(Of IReadOnlyList(Of String))()
        Dim outcome As DialogOutcome = KitDialogHost.Show(owner, Standard(save, serverName, accepted, sealedMode))
        Return If(outcome.IsAffirmative, accepted.Value, Nothing)
    End Function

    ''' <summary>Door target of exchange-standard with in-dialog execution (FMSWIN-0810).</summary>
    Friend Shared Function StandardExecuteKit(owner As IWin32Window, save As Boolean, serverName As String, sealedMode As Boolean,
                                              execute As Func(Of IReadOnlyList(Of String), CancellationToken, Task(Of String))) As Boolean
        Dim accepted As New StrongBox(Of IReadOnlyList(Of String))()
        Dim outcome As DialogOutcome = KitDialogHost.Show(owner, Standard(save, serverName, accepted, sealedMode, execute))
        Return outcome.IsAffirmative AndAlso accepted.Value IsNot Nothing
    End Function

    Private Shared Function DestinationText(input As ExchangeConnectInput, helperFailure As String) As String
        If Not String.IsNullOrEmpty(helperFailure) Then Return helperFailure
        Select Case input.Kind
            Case ExchangeConnectInputKind.ConnectionString, ExchangeConnectInputKind.Address
                Dim text As String = ExchangeEntryText.Destination(input.Value.Endpoint)
                If input.Value.Name.Length > 0 Then text &= Environment.NewLine & ExchangeEntryText.ServerLabel(input.Value.Name)
                Return text
            Case ExchangeConnectInputKind.Refused
                Return ExchangeEntryText.InputRefusal(input.Reason, input.Looks)
            Case Else
                Return String.Empty
        End Select
    End Function

    Private Shared Function DestinationTone(input As ExchangeConnectInput, helperFailure As String) As Tone
        If Not String.IsNullOrEmpty(helperFailure) OrElse input.Kind = ExchangeConnectInputKind.Refused Then
            Return Tone.Danger
        End If
        Return Tone.Neutral
    End Function

End Class
#End If
