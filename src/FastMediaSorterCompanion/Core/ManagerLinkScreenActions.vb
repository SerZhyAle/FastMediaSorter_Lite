Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports Sza.UiKit.Model

''' <summary>WinForms/dialog bridge implementing <see cref="IManagerLinkScreenActions"/> so UI declarations
''' stay free of WinForms pickers and direct dialog calls (Test-UiStandard / SourceScans S3/S5/S6).</summary>
Friend NotInheritable Class ManagerLinkScreenActions
    Implements IManagerLinkScreenActions

    Private ReadOnly _ctx As ManagerPageContext

    Friend Sub New(ctx As ManagerPageContext)
        _ctx = ctx
    End Sub

    Public Async Function CreateInviteAsync(ct As CancellationToken) As Task(Of ManagerLinkInviteResult) Implements IManagerLinkScreenActions.CreateInviteAsync
        Dim agent As ExchangeDeviceAgent = If(_ctx IsNot Nothing, _ctx.Agent(), ExchangeDeviceHost.Current)
        If agent Is Nothing Then
            Return New ManagerLinkInviteResult(String.Empty, Nothing, Nothing, ExchangeDeviceText.NoConnectionForAction())
        End If
        Dim invite As ManagerCircleLinkInvite = Await agent.CreateCircleLinkInviteAsync(ct)
        If invite Is Nothing Then
            Return New ManagerLinkInviteResult(String.Empty, Nothing, Nothing, ExchangeDeviceText.NoConnectionForAction())
        End If
        Return New ManagerLinkInviteResult(
            invite.LinkText,
            invite.ExpiresUtc,
            Function(path As String) As HandOffReport
                If invite.WriteToFile(path) Then
                    Return New HandOffReport(Localization.TF("Файл сохранён: {0}", path), Tone.Ok)
                End If
                Return New HandOffReport(Localization.T("Не удалось сохранить файл."), Tone.Danger)
            End Function,
            String.Empty,
            Sub() invite.Dispose())
    End Function

    Public Async Function JoinFromInputAsync(input As ExchangeKitCircleLinkInput, ownerHandle As IntPtr, ct As CancellationToken) As Task(Of String) Implements IManagerLinkScreenActions.JoinFromInputAsync
        Dim agent As ExchangeDeviceAgent = If(_ctx IsNot Nothing, _ctx.AgentOrCreate(), Nothing)
        If agent Is Nothing Then Return ExchangeDeviceText.NoConnectionForAction()
        Dim res As ExchangeKitCircleJoinResult = Await agent.JoinCircleFromLinkAsync(
            input,
            Function(server As String, fingerprint As String) As Boolean
                Dim buttons As AskButton() = {
                    New AskButton(Localization.T("Отмена")),
                    New AskButton(ExternalControlWords.Text(ExternalControlKeys.LinkConfirm))
                }
                Dim question As New AskSpec(
                    server,
                    Localization.LtrValue(fingerprint),
                    AskIcon.Warning,
                    buttons,
                    defaultIndex:=0,
                    cancelIndex:=0) With {.Id = "link-trust-cert"}
                Dim owner As IWin32Window = If(ownerHandle = IntPtr.Zero, Nothing, Control.FromHandle(ownerHandle))
                Return ManagerBox.Choose(owner, question) = 1
            End Function,
            ct)
        If res.Succeeded Then Return String.Empty
        If res.RefusalReason.Length > 0 Then Return ExchangeJoinText.InputRefusal(res.RefusalReason, String.Empty)
        Return ExchangeDeviceText.NoConnectionForAction()
    End Function

    Public Function PickLinkFile(ownerHandle As IntPtr) As String Implements IManagerLinkScreenActions.PickLinkFile
        Using dlg As New OpenFileDialog() With {
            .Filter = "Link file (*.fmslink)|*.fmslink|*.*|*.*",
            .Title = ExternalControlWords.Text(ExternalControlKeys.LinkFileOpen),
            .CheckFileExists = True}
            Dim owner As IWin32Window = If(ownerHandle = IntPtr.Zero, Nothing, Control.FromHandle(ownerHandle))
            Return If(dlg.ShowDialog(owner) = DialogResult.OK, dlg.FileName, String.Empty)
        End Using
    End Function

    Public Function PickSaveLinkFile(ownerHandle As IntPtr, defaultFileName As String) As String Implements IManagerLinkScreenActions.PickSaveLinkFile
        Using dlg As New SaveFileDialog() With {
            .Filter = "Link file (*.fmslink)|*.fmslink|*.*|*.*",
            .FileName = If(String.IsNullOrEmpty(defaultFileName), ManagerLinkDeviceDialog.DefaultLinkFileName, defaultFileName),
            .Title = ExternalControlWords.Text(ExternalControlKeys.LinkFileSave),
            .OverwritePrompt = True}
            Dim owner As IWin32Window = If(ownerHandle = IntPtr.Zero, Nothing, Control.FromHandle(ownerHandle))
            Return If(dlg.ShowDialog(owner) = DialogResult.OK, dlg.FileName, String.Empty)
        End Using
    End Function

    Public Function ConfirmSasAsync(ct As CancellationToken) As Task(Of String) Implements IManagerLinkScreenActions.ConfirmSasAsync
        Return Task.FromResult(String.Empty)
    End Function

    Public Sub ShowQrHandOver(ownerHandle As IntPtr, invite As ManagerLinkInviteResult) Implements IManagerLinkScreenActions.ShowQrHandOver
        If invite Is Nothing OrElse Not invite.Succeeded Then Return
        Try
            Dim unused As DialogOutcome = Sza.UiKit.Dialogs.KitDialogs.Show(
                ownerHandle,
                ManagerLinkDeviceDialog.CreateQrHandOverDialog(invite.LinkText, invite.ExpiresUtc, invite.SaveFile, ownerHandle, Me))
        Finally
            invite.DisposeInvite?.Invoke()
        End Try
    End Sub

End Class
