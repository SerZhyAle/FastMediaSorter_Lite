#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.IO
Imports System.Threading.Tasks

''' <summary>
''' Whether a path of the recent lists still exists, asked off the UI thread and remembered. The kit history page
''' greys a missing entry only once a probe proved it missing; an unknown path is drawn as present. It owns its own
''' scheduler with the policy of <c>History_Form.HistoryProbes</c> (two calls at once, 64 queued, one call per
''' path), so a list of dead network paths cannot pile blocked probes onto the thread pool; the old dialog keeps
''' its scheduler and the two never run on one screen (FMSWIN-0393 specs/21 slice 21-A1).
''' </summary>
Friend NotInheritable Class HistoryProbe

    Private Sub New()
    End Sub

    Private Shared ReadOnly Probes As New ProbeScheduler(Of Boolean)(
        New ProbePolicy With {.MaxActive = 2, .MaxPending = 64, .CoalesceByKey = True})

    Private Shared ReadOnly Owner As New Object()
    Private Shared ReadOnly Gate As New Object()
    Private Shared ReadOnly Known As New Dictionary(Of String, Boolean)(StringComparer.OrdinalIgnoreCase)

    ''' <summary>The existence check; a test replaces it.</summary>
    Friend Shared ExistsFunc As Func(Of String, Boolean) = AddressOf Exists

    ''' <summary>True when a probe proved the path missing, False when it proved it present, Nothing while it is not
    ''' probed yet (or the probe gave no answer).</summary>
    Friend Shared Function IsMissing(path As String) As Boolean?
        If String.IsNullOrEmpty(path) Then Return Nothing
        Dim present As Boolean
        Dim proven As Boolean
        SyncLock Gate
            proven = Known.TryGetValue(path, present)
        End SyncLock
        If proven Then Return Not present
        Return Nothing
    End Function

    ''' <summary>Probes every path of <paramref name="paths"/> that has no verdict yet; <paramref name="onDone"/> runs
    ''' on a pool thread after each answer (the caller marshals to its UI thread). Anything other than an answer leaves
    ''' the path unknown, never missing.</summary>
    Friend Shared Sub Request(paths As IEnumerable(Of String), onDone As Action)
        If paths Is Nothing Then Return
        Dim checker As Func(Of String, Boolean) = If(ExistsFunc, AddressOf Exists)
        For Each path As String In paths
            If String.IsNullOrEmpty(path) Then Continue For
            Dim answered As Boolean
            SyncLock Gate
                answered = Known.ContainsKey(path)
            End SyncLock
            If answered Then Continue For
            Dim entry As String = path
            Dim answer As Task(Of ProbeResult(Of Boolean)) = Probes.Submit(Owner, entry, Function() checker(entry))
            answer.ContinueWith(Sub(done) Finished(entry, done.Result, onDone), TaskScheduler.Default)
        Next
    End Sub

    ''' <summary>Forgets every verdict (the next request probes again).</summary>
    Friend Shared Sub Forget()
        SyncLock Gate
            Known.Clear()
        End SyncLock
    End Sub

    Private Shared Sub Finished(path As String, result As ProbeResult(Of Boolean), onDone As Action)
        If result.Status = ProbeStatus.Faulted Then AppFileLogger.LogException("History probe", result.Failure)
        If result.Status <> ProbeStatus.Completed Then Return
        SyncLock Gate
            Known(path) = result.Value
        End SyncLock
        If onDone Is Nothing Then Return
        Try
            onDone.Invoke()
        Catch ex As Exception
            AppFileLogger.LogException("History probe: the caller's repaint", ex)
        End Try
    End Sub

    Private Shared Function Exists(path As String) As Boolean
        Try
            Return File.Exists(path) OrElse Directory.Exists(path)
        Catch
            Return False
        End Try
    End Function

End Class
#End If
