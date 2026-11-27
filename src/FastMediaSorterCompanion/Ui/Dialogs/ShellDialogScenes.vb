Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports Fms.UiKit.Model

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
                            Function(state) ShellDialogs.ExitBusy(If(state = "several",
                                New String() {Localization.TF("Живая трансляция: {0}", SampleBroadcastSource),
                                              Localization.TF("Операция по расписанию: {0}", SampleOperationName),
                                              Localization.T("Обмен буфером обмена")},
                                New String() {Localization.TF("Операция по расписанию: {0}", SampleOperationName)}))) With {
                .States = New String() {"default", "several"}},
            New DialogScene("counters-reset", "share-main", Function(state) ShellDialogs.CountersReset()) With {
                .States = New String() {"default"}}}
    End Function

End Class
