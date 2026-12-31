Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Runtime.CompilerServices
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>The dialogs of the five exchange account pages, registered for the model checks, the layout probe and the
''' capture runner (ticket FMSWIN-0402, specification 13-sm-account). Each page slice adds its own; every scene runs over a
''' scripted flow: no agent exists, nothing is contacted, and no value in a capture belongs to a real account or machine.</summary>
Friend NotInheritable Class AccountDialogScenes

    Private Sub New()
    End Sub

    Private Const SceneServer As String = "exchange.example.org:8443"
    Private Const SceneLogin As String = "anna"
    Private Const SceneDevice As String = "Office PC"
    Private Const SceneFingerprint As String = "SHA256:Qm9ndXMgc2NlbmUgZmluZ2VycHJpbnQgZm9yIHByb2Jl"
    ' A made-up invitation of the right shape (22 base64url characters, 16 zero bytes): the register state needs one.
    Private Const SceneInvitation As String = "AAAAAAAAAAAAAAAAAAAAAA"
    Private Const SceneMovedServer As String = "exchange.example.net:8443"
    Private Const SceneOldFingerprint As String = "SHA256:UHJldmlvdXMgc2NlbmUgZmluZ2VycHJpbnQgcHJvYmU"
    ' A made-up pairing code: no server issued it.
    Private Const SceneCode As String = "K7QM-4TXR"
    ' Made-up link code and password: no server issued them.
    Private Const SceneLinkCode As String = "FMSSFTP2:sample-not-a-working-link-code"
    Private Const SceneLinkPassword As String = "K7QM-4TXR-SAMPLE"
    Private Const SceneGuestLogin As String = "guest1"

    Friend Shared Function All(ctx As ManagerPageContext) As DialogScene()
        Return New DialogScene() {
            New DialogScene("dlg-signin", "share-main", Function(state) SignInScene(state)) With {
                .States = New String() {"default", "publish", "probed", "untrusted", "register", "replace", "invalid"}},
            New DialogScene("dlg-password-change", "share-main", Function(state) PasswordChangeScene(state)) With {
                .States = New String() {"default", "invalid", "refused"}},
            New DialogScene("dlg-account-delete", "share-main", Function(state) AccountDeleteScene(state)) With {
                .States = New String() {"default", "refused"}},
            New DialogScene("dlg-pairing-code", "share-main", Function(state) PairingCodeScene(state)) With {
                .States = New String() {"default", "expired"}},
            New DialogScene("dlg-accept-cert", "share-main", Function(state) AcceptCertScene(state)) With {
                .States = New String() {"default", "no-old"}},
            New DialogScene("dlg-disconnect", "share-main", Function(state) ExchangeAccountPage.DisconnectQuestion()) With {
                .States = New String() {"default"}},
            New DialogScene("dlg-update-address", "share-main",
                            Function(state) ExchangeAccountPage.UpdateAddressQuestion(SceneServer, SceneMovedServer)) With {
                .States = New String() {"default"}},
            New DialogScene("dlg-revoke-device", "share-main",
                            Function(state) ExchangeAccountPage.RevokeDeviceQuestion(Localization.T("Ноутбук"))) With {
                .States = New String() {"default"}},
            New DialogScene("dlg-revoke-this-device", "share-main",
                            Function(state) ExchangeAccountPage.RevokeThisDeviceQuestion()) With {
                .States = New String() {"default"}},
            New DialogScene("dlg-link-create", "share-main", Function(state) LinkCreateScene(state)) With {
                .States = New String() {"create", "password", "generate", "refused"}},
            New DialogScene("dlg-link-password", "share-main",
                            Function(state) LinkDialogs.LinkPassword(Localization.T("Фото"), Function() SceneLinkPassword)) With {
                .States = New String() {"default"}},
            New DialogScene("dlg-link", "share-main", Function(state) LinkScene()) With {
                .States = New String() {"default"}},
            New DialogScene("dlg-link-new", "share-main",
                            Function(state) PublishingPage.LinkNewQuestion(Localization.T("Фото"))) With {
                .States = New String() {"default"}},
            New DialogScene("dlg-link-remove", "share-main",
                            Function(state) PublishingPage.LinkRemoveQuestion(Localization.T("Фото"))) With {
                .States = New String() {"default"}},
            New DialogScene("dlg-guest-revoke", "share-main",
                            Function(state) PublishingPage.GuestRevokeQuestion(SceneGuestLogin)) With {
                .States = New String() {"default"}},
            New DialogScene("dlg-guest-withdraw", "share-main",
                            Function(state) PublishingPage.GuestWithdrawQuestion()) With {
                .States = New String() {"default"}},
            New DialogScene("dlg-ec-always", ExternalControlPage.WindowId,
                            Function(state) ExternalControlPage.AlwaysQuestion("Pixel 8")) With {
                .States = New String() {"default"}},
            New DialogScene(ExternalControlDialogs.RemoveMyDeviceDialogId, ExternalControlPage.WindowId,
                            Function(state) ExternalControlDialogs.RemoveMyDeviceQuestion("STAGING (FMS Viewer)")) With {
                .States = New String() {"default"}},
            New DialogScene("dlg-ec-bulk-always", ExternalControlPage.WindowId,
                            Function(state) ExternalControlDialogs.BulkAlwaysQuestion("Pixel 8", New String() {Localization.T("Безопасные команды")})) With {
                .States = New String() {"default"}},
            New DialogScene("dlg-ec-bulk-all-to-all", ExternalControlPage.WindowId,
                            Function(state) ExternalControlDialogs.BulkAllToAllQuestion(New String() {Localization.T("Команды, которые управляют питанием и экраном этого устройства"), Localization.T("Команды, которые выполняют ваш текст терминала на этом устройстве")})) With {
                .States = New String() {"default"}},
            New DialogScene("dlg-ec-log", ExternalControlPage.WindowId, Function(state) ExternalControlLogScene(state)) With {
                .States = New String() {"default", "empty"}},
            New DialogScene("dlg-drv-signout", "share-main",
                            Function(state) DrivePage.SignOutQuestion()) With {
                .States = New String() {"default"}},
            New DialogScene("dlg-drv-queue-delete", "share-main",
                            Function(state) DrivePage.QueueDeleteQuestion()) With {
                .States = New String() {"default"}},
            New DialogScene(ExternalControlElementIds.LinkScreen, "share-main",
                            Function(state) LinkScreenScene(state)) With {
                .States = New String() {"default", "sas"}},
            New DialogScene(ExternalControlElementIds.LinkQr, "share-main",
                            Function(state) ManagerLinkDeviceDialog.CreateQrHandOverDialog(
                                "FMSLINK1:sample-not-a-working-link", DateTime.UtcNow.AddMinutes(10), Nothing, IntPtr.Zero, Nothing)) With {
                .States = New String() {"default"}},
            New DialogScene(LinkScreenDialogs.LinkUsageResultDialogId, "share-main",
                            Function(state) LinkScreenDialogs.LinkUsageResultDialog(
                                If(IsState(state, "failed"), LinkInviteUsageOutcome.Failed(), LinkInviteUsageOutcome.Added("Galaxy Tab A")))) With {
                .States = New String() {"added", "failed"}},
            New DialogScene(ExternalControlElementIds.LinkSasPrompt, "share-main",
                            Function(state) ManagerLinkDeviceDialog.CreateSasPromptQuestion("Pixel 8", "123456")) With {
                .States = New String() {"default"}},
            New DialogScene(LinkScreenDialogs.DoneId, "share-main", Function(state) LinkDoneScene(state)) With {
                .States = New String() {"default", "no-storage", "empty", "offer-drives"}},
            New DialogScene(LinkScreenDialogs.ChooseComputerId, "share-main",
                            Function(state) LinkScreenDialogs.SampleChooseComputerDialog()) With {
                .States = New String() {"default"}}}
    End Function

    ''' <summary>FMSWIN-1489: the window after a successful link, over made-up computers.</summary>
    Private Shared Function LinkDoneScene(state As String) As DialogSpec
        Dim offers As Boolean = Not IsState(state, "no-storage")
        Dim computers As LinkedComputer(Of String)() = If(IsState(state, "empty"),
            Array.Empty(Of LinkedComputer(Of String))(),
            New LinkedComputer(Of String)() {
                New LinkedComputer(Of String)("Home PC", ExternalControlWords.Text(ExternalControlKeys.Online), offers, "home"),
                New LinkedComputer(Of String)("Pixel 8", ExternalControlWords.Text(ExternalControlKeys.Online), False, "phone")})
        Return LinkScreenDialogs.Done(SceneDevice, computers, offerOwnDrives:=IsState(state, "offer-drives"))
    End Function

    ''' <summary>FMSWIN-1319: single-act link-screen scene over no live agent or file picker.</summary>
    Private Shared Function LinkScreenScene(state As String) As DialogSpec
        Dim sas As ManagerLinkSasState = If(IsState(state, "sas"), New ManagerLinkSasState("Pixel 8", "123456"), Nothing)
        Return ManagerLinkDeviceDialog.CreateDialog(Nothing, activeSas:=sas, hasCamera:=False)
    End Function

    ''' <summary>dlg-ec-log (13-I): twelve sample lines or empty, never reading the machine's log file.</summary>
    Private Shared Function ExternalControlLogScene(state As String) As DialogSpec
        Dim empty As Boolean = IsState(state, "empty")
        Dim lines As IReadOnlyList(Of String) = If(empty, Array.Empty(Of String)(), SampleExternalControlLogLines())
        Dim ports As New ExternalControlPorts With {
            .VerbSummary = AddressOf RemoteConsentPrompt.VerbWords,
            .ReadLog = Function(tail) lines
        }
        Return ExternalControlPage.LogDialog(ports)
    End Function

    Friend Shared Function SampleExternalControlLogLines() As IReadOnlyList(Of String)
        Return New String() {
            "2026-11-25T13:10:00Z | id=c01 | controller=Pixel 8 (dev-pixel) | verb=share list | outcome=done",
            "2026-11-25T13:12:00Z | id=c02 | controller=Pixel 8 (dev-pixel) | verb=schedule list | outcome=done",
            "2026-11-25T13:15:00Z | id=c03 | controller=Travel laptop (dev-laptop) | verb=exchange status | outcome=done",
            "2026-11-25T13:18:00Z | id=c04 | controller=Pixel 8 (dev-pixel) | verb=share list | outcome=accepted",
            "2026-11-25T13:20:00Z | id=c05 | controller=Travel laptop (dev-laptop) | verb=share list | outcome=refused/declined",
            "2026-11-25T13:22:00Z | id=c06 | controller=Pixel 8 (dev-pixel) | verb=schedule list | outcome=refused/expired",
            "2026-11-25T13:25:00Z | id=c07 | controller=Pixel 8 (dev-pixel) | verb=share list | outcome=refused/not-permitted",
            "2026-11-25T13:28:00Z | id=c08 | controller=unverified (dev-unknown-9912) | verb=- | outcome=sealed-failed",
            "2026-11-25T13:30:00Z | id=c09 | controller=Pixel 8 (dev-pixel) | verb=exchange status | outcome=busy",
            "2026-11-25T13:33:00Z | id=c10 | controller=Travel laptop (dev-laptop) | verb=schedule list | outcome=failed",
            "2026-11-25T13:36:00Z | id=c11 | controller=Pixel 8 (dev-pixel) | verb=share list | outcome=done",
            "2026-11-25T13:40:00Z | id=c12 | controller=Pixel 8 (dev-pixel) | verb=exchange status | outcome=done"
        }
    End Function

    ''' <summary>dlg-link-create (13-F): «create» (no link), «password» (change password of existing link),
    ''' «generate» (lc-generate ticked), «refused» (no publisher: Save answers NotConnected).</summary>
    Private Shared Function LinkCreateScene(state As String) As DialogSpec
        Dim s As String = If(state, "create")
        Dim model As New ExchangePublishingPageModel(Function() Nothing)
        Dim hasLink As Boolean = IsState(s, "password")
        Dim generateInitially As Boolean = IsState(s, "generate")
        Return LinkDialogs.Create(model, Localization.T("Фото"), hasLink, New StrongBox(Of String)(), generateInitially)
    End Function

    ''' <summary>dlg-link (13-F): sample code that is not a working link.</summary>
    Private Shared Function LinkScene() As DialogSpec
        Dim share As String = Localization.T("Фото")
        Dim handOver As New LinkHandOver(SceneLinkCode, "{}", Nothing, "Photos.fmscfg", False)
        Return LinkDialogs.Link(handOver, share)
    End Function

    ''' <summary>dlg-pairing-code (13-E3) with a made-up code: nine minutes left, or «expired» a minute ago. The dialog counts
    ''' down against local time.</summary>
    Private Shared Function PairingCodeScene(state As String) As DialogSpec
        Return ExchangeAccountPage.PairingCode(SceneCode, DateTime.Now.AddMinutes(If(IsState(state, "expired"), -1, 9)))
    End Function

    ''' <summary>dlg-accept-cert (13-E3); «no-old» is an account that held no fingerprint before.</summary>
    Private Shared Function AcceptCertScene(state As String) As DialogSpec
        Return ExchangeAccountPage.AcceptCertQuestion(If(IsState(state, "no-old"), "", SceneOldFingerprint), SceneFingerprint)
    End Function

    ''' <summary>dlg-password-change (13-E2) over no call at all: an answer pressed in a scene refuses with the no-connection
    ''' line and contacts nothing. «invalid» (the policy refuses the typed new password) and «refused» (the server answers
    ''' bad-credentials) are drawn only after a typed secret and the affirmative answer, which neither the layout probe nor
    ''' the capture runner gives a dialog (kit gap K-27): those states build no dialog and read as not applicable.</summary>
    Private Shared Function PasswordChangeScene(state As String) As DialogSpec
        If IsState(state, "invalid") OrElse IsState(state, "refused") Then Return Nothing
        Return AccountDialogs.PasswordChange(SceneStatus(), Function() Nothing)
    End Function

    ''' <summary>dlg-account-delete (13-E2) over no call at all, as above; «refused» (the bad-password line under the field)
    ''' follows the answer too (K-27).</summary>
    Private Shared Function AccountDeleteScene(state As String) As DialogSpec
        If IsState(state, "refused") Then Return Nothing
        Return AccountDialogs.AccountDelete(SceneStatus(), Function() Nothing, New StrongBox(Of ExchangeAccountDeleteResult)())
    End Function

    ''' <summary>The signed-in account the two dialogs name: made up, on line.</summary>
    Private Shared Function SceneStatus() As ExchangeDeviceStatus
        Return New ExchangeDeviceStatus(True, ExchangeAgentState.Online, "", Array.Empty(Of String)(), "", SceneDevice,
                                        SceneLogin, SceneServer, ExchangeCertificateKind.CaSigned, "")
    End Function

    ''' <summary>dlg-signin (13-E1): «probed» holds a platform-valid probe, «untrusted» one that needs the person's trust,
    ''' «register» an invitation string, «replace» an account held on another server, «invalid» a refused string,
    ''' «publish» the publish choice made by the opener.</summary>
    Private Shared Function SignInScene(state As String) As DialogSpec
        Dim s As String = If(state, "default")
        Dim held As ExchangeDeviceStatus = Nothing
        If IsState(s, "replace") Then
            held = New ExchangeDeviceStatus(True, ExchangeAgentState.Online, "", Array.Empty(Of String)(), "", SceneDevice,
                                            "family", "exchange.example.net:8443", ExchangeCertificateKind.CaSigned, "")
        End If
        Dim platformValid As Boolean = IsState(s, "probed")
        Dim flow As New AccountSignInFlow(Nothing, held,
                                          Function(server, ct) Task.FromResult(New ExchangeCertificateInfo(SceneFingerprint, platformValid)))
        Dim text As String = Nothing
        If IsState(s, "register") Then text = InvitationString()
        If IsState(s, "invalid") Then text = "https://exchange.example.org/join"
        Dim dialog As EditorDialog = SignInDialog.Create(flow, SceneServer, SceneLogin, IsState(s, "publish"), text, SceneDevice)
        If platformValid OrElse IsState(s, "untrusted") Then
            ' After Create, whose reading of the string forgets any earlier probe; the scripted source answers at once.
            flow.ProbeAsync(SceneServer, CancellationToken.None).GetAwaiter().GetResult()
        End If
        Return dialog
    End Function

    Private Shared Function InvitationString() As String
        Dim built As ExchangeConnectionStringResult = ExchangeConnectionString.Build(SceneServer, "", "", SceneLogin, SceneInvitation)
        If Not built.Succeeded Then Throw New InvalidOperationException("The scene invitation string does not build.")
        Dim refusal As ExchangeConnectionStringResult = Nothing
        Dim text As String = ExchangeConnectionString.Format(built.Value, refusal)
        If refusal IsNot Nothing Then Throw New InvalidOperationException("The scene invitation string does not format.")
        Return text
    End Function

    Private Shared Function IsState(state As String, name As String) As Boolean
        Return String.Equals(state, name, StringComparison.Ordinal)
    End Function

End Class
