#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports Fms.UiKit.Model

''' <summary>download-progress (structure/v-dialogs.md 2.2, 22-D): kit D2 over DownloadJob with in-frame Retry and K-D5 commit.</summary>
Friend NotInheritable Class DownloadDialogs

    Private Sub New()
    End Sub

    Friend Shared Function Progress(Of T)(title As String, componentName As String, job As DownloadJob(Of T),
                                          Optional subjectText As String = Nothing) As ProgressDialog
        Dim resolvedTitle As String = If(String.IsNullOrEmpty(title), Localization.T("Загрузка компонента"), title)
        Dim resolvedSubject As String = If(String.IsNullOrEmpty(subjectText),
                                           Localization.TF("Загрузка: {0}", componentName),
                                           subjectText)
        Return New ProgressDialog("download-progress", resolvedTitle, AddressOf job.Run) With {
            .Width = DialogWidth.Medium,
            .Subject = resolvedSubject,
            .CanCancel = True,
            .CloseWhenDone = True}
    End Function

    Friend NotInheritable Class Door
        Implements IDownloadDoor

        Public Function RunAsync(Of T)(owner As IWin32Window, title As String, captionText As String,
                                       work As Func(Of IProgress(Of DownloadReport), CancellationToken, Task(Of T)),
                                       canRetry As Boolean) As Task(Of DownloadRun(Of T)) Implements IDownloadDoor.RunAsync
            Dim job As New DownloadJob(Of T)(work, title, canRetry)
            Dim unused As DialogOutcome = KitDialogHost.Show(owner, Progress(Localization.T("Загрузка компонента"), title, job, captionText))
            Dim result As DownloadRun(Of T) = If(job.Result, New DownloadRun(Of T) With {.Cancelled = True})
            result.FailureShown = (result.Failure IsNot Nothing)
            Return Task.FromResult(result)
        End Function
    End Class

End Class
#End If
