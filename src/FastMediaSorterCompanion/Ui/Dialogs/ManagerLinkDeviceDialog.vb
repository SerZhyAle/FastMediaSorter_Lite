Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>Optional 6-digit SAS display state for the Share Manager single-act link screen.</summary>
Friend NotInheritable Class ManagerLinkSasState

    Friend Sub New(deviceName As String, sasCode As String)
        Me.DeviceName = If(deviceName, String.Empty)
        Me.SasCode = If(sasCode, String.Empty)
    End Sub

    Friend ReadOnly Property DeviceName As String
    Friend ReadOnly Property SasCode As String

    Friend ReadOnly Property HasDevice As Boolean
        Get
            Return DeviceName.Trim().Length > 0
        End Get
    End Property

    Friend ReadOnly Property HasCode As Boolean
        Get
            Return SasCode.Trim().Length > 0
        End Get
    End Property

End Class

''' <summary>Result of creating a single-use FMSLINK1: invitation in Share Manager.</summary>
Friend NotInheritable Class ManagerLinkInviteResult

    Friend Sub New(linkText As String, expiresUtc As DateTime?, saveFile As Func(Of String, HandOffReport), errorText As String,
                   Optional disposeInvite As Action = Nothing)
        Me.LinkText = If(linkText, String.Empty)
        Me.ExpiresUtc = expiresUtc
        Me.SaveFile = saveFile
        Me.ErrorText = If(errorText, String.Empty)
        Me.DisposeInvite = disposeInvite
    End Sub

    Friend ReadOnly Property LinkText As String
    Friend ReadOnly Property ExpiresUtc As DateTime?
    Friend ReadOnly Property SaveFile As Func(Of String, HandOffReport)
    Friend ReadOnly Property ErrorText As String
    Friend ReadOnly Property DisposeInvite As Action

    Friend ReadOnly Property Succeeded As Boolean
        Get
            Return LinkText.Length > 0 AndAlso ErrorText.Length = 0
        End Get
    End Property

    Public Overrides Function ToString() As String
        Return "ManagerLinkInviteResult " & If(Succeeded, "Ok", "Failed")
    End Function

End Class

''' <summary>Host-provided actions backing <see cref="ManagerLinkDeviceDialog"/> (keeps UI declaration pure).</summary>
Friend Interface IManagerLinkScreenActions
    Function CreateInviteAsync(ct As CancellationToken) As Task(Of ManagerLinkInviteResult)
    Function JoinFromInputAsync(input As ExchangeKitCircleLinkInput, ownerHandle As IntPtr, ct As CancellationToken) As Task(Of String)
    Function PickLinkFile(ownerHandle As IntPtr) As String
    Function PickSaveLinkFile(ownerHandle As IntPtr, defaultFileName As String) As String
    Function ConfirmSasAsync(ct As CancellationToken) As Task(Of String)
    Sub ShowQrHandOver(ownerHandle As IntPtr, invite As ManagerLinkInviteResult)
End Interface

''' <summary>Single-act `link-screen` dialog (REMOTE-CONTROL 0.29 rule 32 P6/P8; WINDOW.md 0.29 section 4a).
''' Never asks which mode to use; shows the P8 one-sentence disclosure and auto-routes QR, .fmslink file, or SAS.</summary>
Friend NotInheritable Class ManagerLinkDeviceDialog

    Private Sub New()
    End Sub

    Friend Const DefaultLinkFileName As String = "device-link.fmslink"

    Friend Shared Function CreateDialog(actions As IManagerLinkScreenActions,
                                        Optional initialLinkText As String = Nothing,
                                        Optional activeSas As ManagerLinkSasState = Nothing,
                                        Optional ownerHandle As IntPtr = Nothing) As EditorDialog
        Dim draft As New DraftValues()
        Dim startLink As String = If(initialLinkText, String.Empty).Trim()

        Dim optInGroup As New SettingGroup("link-opt-in", String.Empty) With {
            .Collapsible = False,
            .Flow = GroupFlow.OneColumn,
            .Rows = New SettingBase() {
                New InfoSetting(ExternalControlElementIds.LinkOptInNote, String.Empty) With {
                    .Value = Function() ExternalControlWords.Text(ExternalControlKeys.LinkOptInNote)}}}

        Dim methodsGroup As New SettingGroup("link-methods", ExternalControlWords.Text(ExternalControlKeys.LinkScreen)) With {
            .Collapsible = False,
            .Flow = GroupFlow.OneColumn,
            .Rows = New SettingBase() {
                New TextSetting("link-input", ExternalControlWords.Text(ExternalControlKeys.LinkFileOpen)) With {
                    .LtrValue = True,
                    .Monospace = True,
                    .Read = Function() startLink}}}

        Dim sasGroup As New SettingGroup("link-sas", ExternalControlWords.Text(ExternalControlKeys.LinkScreen)) With {
            .Collapsible = False,
            .Flow = GroupFlow.OneColumn,
            .VisibleWhen = Function() activeSas IsNot Nothing AndAlso (activeSas.HasDevice OrElse activeSas.HasCode),
            .Rows = New SettingBase() {
                New InfoSetting(ExternalControlElementIds.LinkSasPrompt, String.Empty) With {
                    .Value = Function() ExternalControlWords.TextF(ExternalControlKeys.LinkSasPrompt, If(activeSas?.DeviceName, String.Empty)),
                    .VisibleWhen = Function() activeSas IsNot Nothing AndAlso activeSas.HasDevice},
                New InfoSetting(ExternalControlElementIds.LinkSasCode, String.Empty) With {
                    .Monospace = True,
                    .LtrValue = True,
                    .Value = Function() ExternalControlWords.TextF(ExternalControlKeys.LinkSasCode, If(activeSas?.SasCode, String.Empty)),
                    .VisibleWhen = Function() activeSas IsNot Nothing AndAlso activeSas.HasCode}}}

        Dim commands As EditorCommand() = {
            New EditorCommand(ExternalControlElementIds.LinkQr, ExternalControlWords.Text(ExternalControlKeys.LinkQr),
                Async Function(s As IEditorSession) As Task
                    If actions Is Nothing Then Return
                    Dim invite As ManagerLinkInviteResult = Await actions.CreateInviteAsync(CancellationToken.None)
                    If invite Is Nothing OrElse Not invite.Succeeded Then
                        s.Notify(If(invite?.ErrorText, ExchangeDeviceText.NoConnectionForAction()), Tone.Danger)
                        Return
                    End If
                    actions.ShowQrHandOver(s.OwnerHandle, invite)
                End Function) With {.Glyph = "action.share"},
            New EditorCommand(ExternalControlElementIds.LinkFileSave, ExternalControlWords.Text(ExternalControlKeys.LinkFileSave),
                Async Function(s As IEditorSession) As Task
                    If actions Is Nothing Then Return
                    Dim targetPath As String = actions.PickSaveLinkFile(s.OwnerHandle, DefaultLinkFileName)
                    If String.IsNullOrEmpty(targetPath) Then Return
                    Dim invite As ManagerLinkInviteResult = Await actions.CreateInviteAsync(CancellationToken.None)
                    If invite Is Nothing OrElse Not invite.Succeeded OrElse invite.SaveFile Is Nothing Then
                        s.Notify(If(invite?.ErrorText, ExchangeDeviceText.NoConnectionForAction()), Tone.Danger)
                        Return
                    End If
                    Dim report As HandOffReport = invite.SaveFile.Invoke(targetPath)
                    If report IsNot Nothing Then s.Notify(report.Text, report.Tone)
                End Function) With {.Glyph = "action.save"},
            New EditorCommand(ExternalControlElementIds.LinkFileOpen, ExternalControlWords.Text(ExternalControlKeys.LinkFileOpen),
                Function(s As IEditorSession) As Task
                    If actions Is Nothing Then Return Task.CompletedTask
                    Dim picked As String = actions.PickLinkFile(s.OwnerHandle)
                    If String.IsNullOrEmpty(picked) Then Return Task.CompletedTask
                    s.Values.SetValue("link-input", picked)
                    s.Refresh()
                    Return Task.CompletedTask
                End Function) With {.Glyph = "action.choose-file"}}

        Dim save As Func(Of DraftValues, CancellationToken, Task(Of DraftResult)) =
            Async Function(values As DraftValues, ct As CancellationToken) As Task(Of DraftResult)
                If actions Is Nothing Then Return DraftResult.Refused(ExchangeDeviceText.NoConnectionForAction())
                Dim typed As String = If(values.Get(Of String)("link-input"), startLink).Trim()
                If typed.Length = 0 Then
                    If activeSas IsNot Nothing AndAlso activeSas.HasCode Then
                        Dim sasErr As String = Await actions.ConfirmSasAsync(ct)
                        If String.IsNullOrEmpty(sasErr) Then Return DraftResult.Applied
                        Return DraftResult.Refused(sasErr)
                    End If
                    Return DraftResult.Refused(ExternalControlWords.Text(ExternalControlKeys.LinkFileOpen), "link-input")
                End If

                Dim parsed As ExchangeKitCircleLinkInput = Nothing
                If typed.StartsWith(ExchangeLinkString.Prefix, StringComparison.OrdinalIgnoreCase) Then
                    parsed = ExchangeKitCircleLinkInput.FromText(typed)
                Else
                    parsed = ExchangeKitCircleLinkInput.FromFile(typed)
                End If
                Using parsed
                    If parsed Is Nothing OrElse Not parsed.IsUsable Then
                        Return DraftResult.Refused(ExchangeJoinText.InputRefusal(If(parsed?.ReasonToken, String.Empty), String.Empty), "link-input")
                    End If
                    Dim effectiveOwner As IntPtr = If(ownerHandle <> IntPtr.Zero, ownerHandle, IntPtr.Zero)
                    Dim err As String = Await actions.JoinFromInputAsync(parsed, effectiveOwner, ct)
                    If String.IsNullOrEmpty(err) Then Return DraftResult.Applied
                    Return DraftResult.Refused(err, "link-input")
                End Using
            End Function

        Return New EditorDialog(ExternalControlElementIds.LinkScreen,
                                ExternalControlWords.Text(ExternalControlKeys.LinkScreen),
                                New SettingGroup() {optInGroup, methodsGroup, sasGroup},
                                save) With {
            .Width = DialogWidth.Medium,
            .HeaderMark = "exchange-mark",
            .SaveCaption = ExternalControlWords.Text(ExternalControlKeys.LinkConfirm),
            .Commands = commands,
            .Draft = draft,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", ExternalControlWords.Text(ExternalControlKeys.Cancel), AnswerRole.Cancel),
                New DialogAnswer(ExternalControlElementIds.LinkConfirm, ExternalControlWords.Text(ExternalControlKeys.LinkConfirm), AnswerRole.Affirmative) With {.IsDefault = True}}}
    End Function

    Friend Shared Function CreateQrHandOverDialog(linkText As String,
                                                  expiresUtc As DateTime?,
                                                  saveFile As Func(Of String, HandOffReport),
                                                  ownerHandle As IntPtr,
                                                  actions As IManagerLinkScreenActions) As HandOverDialog
        Dim handOff As Func(Of HandOffParts, HandOffReport) =
            Function(parts As HandOffParts) As HandOffReport
                If (parts And HandOffParts.Save) = HandOffParts.Save AndAlso saveFile IsNot Nothing AndAlso actions IsNot Nothing Then
                    Dim path As String = actions.PickSaveLinkFile(ownerHandle, DefaultLinkFileName)
                    If String.IsNullOrEmpty(path) Then Return Nothing
                    Return saveFile.Invoke(path)
                End If
                If SecureClipboard.SetSecret(linkText) Then
                    Return New HandOffReport(Localization.T("Код скопирован."), Tone.Ok)
                End If
                Return New HandOffReport(Localization.T("Не удалось скопировать код."), Tone.Danger)
            End Function

        Return New HandOverDialog(ExternalControlElementIds.LinkQr,
                                  ExternalControlWords.Text(ExternalControlKeys.LinkScreen),
                                  ExternalControlWords.Text(ExternalControlKeys.LinkQr),
                                  Function() linkText) With {
            .Width = DialogWidth.Medium,
            .IsSecret = True,
            .ShowQr = True,
            .ValueVisible = False,
            .SaveFileName = DefaultLinkFileName,
            .SaveCaption = ExternalControlWords.Text(ExternalControlKeys.LinkFileSave),
            .Warning = ExternalControlWords.Text(ExternalControlKeys.LinkOptInNote),
            .ExpiresAt = Function() expiresUtc,
            .CopiedLine = Localization.T("Код скопирован."),
            .CopyFailedLine = Localization.T("Не удалось скопировать код."),
            .HandOff = handOff}
    End Function

    Friend Shared Function CreateSasPromptQuestion(deviceName As String, sasCode As String) As QuestionDialog
        Dim body As String = ExternalControlWords.TextF(ExternalControlKeys.LinkSasPrompt, deviceName) &
                             Environment.NewLine & Environment.NewLine &
                             ExternalControlWords.TextF(ExternalControlKeys.LinkSasCode, sasCode)
        Return New QuestionDialog(ExternalControlElementIds.LinkSasPrompt,
                                  ExternalControlWords.Text(ExternalControlKeys.LinkScreen),
                                  body) With {
            .Severity = Tone.Info,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", ExternalControlWords.Text(ExternalControlKeys.Cancel), AnswerRole.Cancel) With {.IsDefault = True},
                New DialogAnswer(ExternalControlElementIds.LinkConfirm, ExternalControlWords.Text(ExternalControlKeys.LinkConfirm), AnswerRole.Affirmative)}}
    End Function

End Class
