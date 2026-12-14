Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports Sza.UiKit.Model

Friend NotInheritable Class ShellDialogScenes

    Private Sub New()
    End Sub

    Private Const SampleBroadcastSource As String = "Screen 1"
    Private Const SampleOperationName As String = "Backup"

    Friend Shared Function All(ctx As ManagerPageContext) As DialogScene()
        Return New DialogScene() {
            New DialogScene("draft-leave", "share-main",
                            Function(state) ShellDialogs.DraftLeave(If(state = "several",
                                New String() {Localization.T("Сеть"), Localization.T("Хостинг")},
                                New String() {Localization.T("Сеть")}))) With {
                .States = New String() {"default", "several"}},
            New DialogScene("exit-busy", "share-main",
                            Function(state)
                                Select Case state
                                    Case "several"
                                        Return ShellDialogs.ExitBusy(
                                            New String() {Localization.TF("Живая трансляция: {0}", SampleBroadcastSource),
                                                          Localization.TF("Операция по расписанию: {0}", SampleOperationName),
                                                          Localization.T("Обмен буфером обмена")})
                                    Case "sharing"
                                        Return ShellDialogs.ExitBusy(Array.Empty(Of String)(), workerRunning:=True)
                                    Case "sharing-and-busy"
                                        Return ShellDialogs.ExitBusy(
                                            New String() {Localization.TF("Операция по расписанию: {0}", SampleOperationName)},
                                            workerRunning:=True)
                                    Case Else
                                        Return ShellDialogs.ExitBusy(
                                            New String() {Localization.TF("Операция по расписанию: {0}", SampleOperationName)})
                                End Select
                            End Function) With {
                .States = New String() {"default", "several", "sharing", "sharing-and-busy"}},
            New DialogScene("counters-reset", "share-main", Function(state) ShellDialogs.CountersReset()) With {
                .States = New String() {"default"}},
            New DialogScene("qr-zoom", "share-main",
                            Function(state) QrZoomDialog.Spec(
                                Localization.T("QR-код для телефона"),
                                AddressOf QrZoomDialog.SamplePicture,
                                carriesAccess:=String.Equals(state, "access", StringComparison.Ordinal))) With {
                .States = New String() {"default", "access"}},
            New DialogScene("camera-scan", "share-main",
                            Function(state) CameraScanDialog.Spec(
                                Nothing,
                                If(String.Equals(state, "unavailable", StringComparison.Ordinal),
                                   Localization.T("Камера недоступна"), Nothing))) With {
                .States = New String() {"default", "unavailable"}}}
    End Function

End Class
