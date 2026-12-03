Imports System.Threading
Imports System.Threading.Tasks

Namespace Model

    ''' <summary>The services of the window a page or a command runs in.</summary>
    Public Interface IPageSession
        ReadOnly Property OwnerHandle As IntPtr
        ReadOnly Property Cancel As CancellationToken
        Function RefreshAsync() As Task
        Sub Notify(text As String, Optional tone As Tone = Tone.Neutral)
        Sub Navigate(pageId As String, Optional rowId As String = Nothing)
        Sub OpenWindow(windowId As String, Optional pageId As String = Nothing)
        Function ShowAsync(dialog As DialogSpec) As Task(Of DialogOutcome)
        Function RunAsync(job As ProgressDialog) As Task(Of DialogOutcome)
        Sub CloseWindow(Optional result As Object = Nothing)
        Function RunInStatusAsync(caption As String,
                                  work As Func(Of IProgressSink, CancellationToken, Task)) As Task
        Sub SetTitleDetail(text As String)
        ''' <summary>Persistent page status shown in the window status line beneath transient notices and running work; Nothing/empty clears it.</summary>
        Sub SetStatus(text As String, Optional tone As Tone = Tone.Neutral)
    End Interface

End Namespace
