Option Strict On

Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

''' <summary>One progress report from a download: bytes so far, the total when the server
''' said it (-1 when it did not), and an optional line of its own (Ollama's pull states).</summary>
Public NotInheritable Class DownloadReport
    Public Property BytesDone As Long
    Public Property BytesTotal As Long = -1
    Public Property Detail As String = ""
    ''' <summary>The work has passed the point where it can stop (a runtime package is
    ''' downloaded and verified, and is being installed): the dialog greys Cancel out
    ''' instead of offering a button that would be ignored (audit 050 D-20).</summary>
    Public Property Committed As Boolean
End Class

''' <summary>What became of a download run through Download_Progress_Form:
''' finished with a value, cancelled by the user, or failed with the exception that ended it.
''' Cancelled is its own outcome and never a failure (APP-BEHAVIOUR rule 3).</summary>
Public NotInheritable Class DownloadRun(Of T)
    Public Property Value As T
    Public Property Cancelled As Boolean
    Public Property Failure As Exception
    ''' <summary>True when the progress frame already displayed the failure and offered Retry/Close (22-D).</summary>
    Public Property FailureShown As Boolean
    Public ReadOnly Property Succeeded As Boolean
        Get
            Return Not Cancelled AndAlso Failure Is Nothing
        End Get
    End Property
End Class

#If Not NETFRAMEWORK Then
''' <summary>Door between Lite.Tests-linked Download_Progress_Form and the kit download-progress dialog (22-D).</summary>
Friend Interface IDownloadDoor
    Function RunAsync(Of T)(owner As IWin32Window, title As String, captionText As String,
                            work As Func(Of IProgress(Of DownloadReport), CancellationToken, Task(Of T)),
                            canRetry As Boolean) As Task(Of DownloadRun(Of T))
End Interface

''' <summary>Mainline door to the kit download-progress dialog (spec 22 section 5.3; old WinForms form retired).</summary>
Friend NotInheritable Class Download_Progress_Form

    Private Sub New()
    End Sub

    Friend Shared Property KitDoor As IDownloadDoor

    Friend Shared Async Function RunAsync(Of T)(owner As IWin32Window, title As String, captionText As String,
                                               work As Func(Of IProgress(Of DownloadReport), CancellationToken, Task(Of T)),
                                               Optional canRetry As Boolean = True) As Task(Of DownloadRun(Of T))
        Dim door As IDownloadDoor = KitDoor
        If door IsNot Nothing Then
            Return Await door.RunAsync(owner, title, captionText, work, canRetry).ConfigureAwait(True)
        End If
        Return New DownloadRun(Of T) With {.Cancelled = True}
    End Function

End Class
#End If
