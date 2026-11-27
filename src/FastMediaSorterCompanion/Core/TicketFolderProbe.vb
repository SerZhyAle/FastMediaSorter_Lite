Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.IO
Imports System.Threading.Tasks

''' <summary>
''' N-16 (ticket FMSWIN-0402 part 13-C1): whether a folder can be the inbox root of the tickets received from the person's phone,
''' judged without stalling the caller's thread. The old settings partial and the page of 13-E3 both ask here.
''' </summary>
Friend NotInheritable Class TicketFolderProbe

    Private Sub New()
    End Sub

    ''' <summary>The longest the probe waits for a folder to answer. A folder on a drive that does not answer in this time is
    ''' "not reachable now": the same answer as a folder that is not there.</summary>
    Friend Const ProbeMs As Integer = 3000

    ''' <summary>A folder the receiver can use as the inbox root: fully qualified (a relative path would resolve against whatever
    ''' directory the program was started in; judged on the text alone, no file system access) and present. The existence probe is the
    ''' only file system access and it runs on a worker, bounded by <see cref="ProbeMs"/>: a folder that has not answered by then
    ''' counts as not reachable (the worker is left to end by itself; <c>Directory.Exists</c> never throws).</summary>
    Friend Shared Async Function ExistsAsync(folder As String) As Task(Of Boolean)
        If String.IsNullOrWhiteSpace(folder) OrElse Not Path.IsPathFullyQualified(folder) Then Return False
        Dim probe As Task(Of Boolean) = Task.Run(Function() Directory.Exists(folder))
        Dim finished As Task = Await Task.WhenAny(probe, Task.Delay(ProbeMs))
        If Not Object.ReferenceEquals(finished, probe) Then Return False
        Return Await probe
    End Function

End Class
