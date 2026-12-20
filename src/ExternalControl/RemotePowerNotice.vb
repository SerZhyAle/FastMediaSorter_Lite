#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Threading
Imports System.Threading.Tasks
Imports System.Runtime.InteropServices
Imports Sza.UiKit.Model

' FMSWIN-0625 Phase 3 (REMOTE-CONTROL 0.11 rule 22, WINDOW.md section 5b): the power countdown on the target, shared by
' the viewer and the Share Manager. A power verb that passed the grants and the consent waits out here before it runs:
' the notice shows `power-title` with the action, `power-countdown` counting down from 15 and one `power-cancel`, which
' holds the focus, non-activating; the wait is cancellable throughout by the notice button, by a `device power-cancel`
' request (which writes RemotePowerPending through src\AppCommands\DeviceVerbs.vb) and by any input of a person present
' at the device (GetLastInputInfo polling - the assumption of FMSWIN-0625, weighed against a low-level hook). One countdown
' stands at a time: a second power action waits for its turn, whichever account or command line it came from. Words come
' exclusively from ExternalControlWords; the pure math and the pending state are src\RemoteControl\RemoteControlPower.vb.

''' <summary>The notice of the power countdown (WINDOW.md section 5b), in the shape of the consent notice: a toast of
''' its own, topmost, that does not take the focus, with the one Cancel action.</summary>
Friend NotInheritable Class RemotePowerNotice

    Private Sub New()
    End Sub

    Friend Shared Function Notice(title As String, startedAt As Long, dueAt As DateTimeOffset,
                                   clock As Func(Of DateTimeOffset), cancel As Action) As NoticeSpec
        If cancel Is Nothing Then Throw New ArgumentNullException(NameOf(cancel))
        Dim once As Integer = 0
        Dim stopIt As Func(Of Task) =
            Function()
                If Interlocked.Exchange(once, 1) = 0 Then cancel()
                Return Task.CompletedTask
            End Function
        Dim text As Func(Of String) =
            Function()
                Dim left As Integer = RemotePowerCountdown.SecondsLeft(dueAt, clock.Invoke())
                Return title & Environment.NewLine &
                       ExternalControlWords.TextF(ExternalControlKeys.PowerCountdown, left)
            End Function
        Return New NoticeSpec("remote-power", NoticeKind.Toast, text) With {
            .Tone = Tone.Warning,
            .Glyph = "status.power",
            .Timeout = TimeSpan.Zero,
            .Commands = {New KitCommand("power-cancel", ExternalControlWords.Text(ExternalControlKeys.PowerCancel),
                                        Function(context) stopIt()) With {.Glyph = "action.cancel"}}}
    End Function

End Class

''' <summary>The rule 22 guard the device verb runner calls (IRemoteControlPowerGuard): waits out the --delay-seconds
''' wait and the 15-second countdown, shows the notice in the countdown part, and reads the three cancel paths. One
''' shared class; each program constructs one with its own post to the UI thread and its own clock.</summary>
Friend NotInheritable Class RemotePowerGuard
    Implements IRemoteControlPowerGuard

    ''' <summary>How often the cancel paths are read while the window is open (the notice button answers at once; this
    ''' poll only covers a `device power-cancel` request and local input).</summary>
    Private Const PollMs As Integer = 250

    ''' <summary>The turn of the one countdown this process may show.</summary>
    Private Shared ReadOnly Turn As New SemaphoreSlim(1, 1)

    Private ReadOnly _post As Action(Of Action)
    Private ReadOnly _clock As Func(Of DateTimeOffset)
    Private ReadOnly _lastInput As Func(Of UInteger)

    ''' <param name="post">Runs an action on the program's UI thread (posted; the caller does not wait); Nothing runs it inline.</param>
    ''' <param name="clock">The program's own clock; Nothing takes <c>DateTimeOffset.UtcNow</c>.</param>
    ''' <param name="lastInput">The moment of the last local input as a counter; Nothing asks Windows.</param>
    Friend Sub New(Optional post As Action(Of Action) = Nothing, Optional clock As Func(Of DateTimeOffset) = Nothing,
                   Optional lastInput As Func(Of UInteger) = Nothing)
        _post = post
        _clock = If(clock, Function() DateTimeOffset.UtcNow)
        _lastInput = If(lastInput, AddressOf LastInputTick)
    End Sub

    Public Function WaitAsync(verb As String, actionWord As String, asker As String,
                              delaySeconds As Integer, ct As CancellationToken) As Task(Of Boolean) Implements IRemoteControlPowerGuard.WaitAsync
        If ct.IsCancellationRequested Then Return Task.FromResult(False)
        Return WaitTurnAsync(verb, actionWord, asker, delaySeconds, ct)
    End Function

    Private Async Function WaitTurnAsync(verb As String, actionWord As String, asker As String,
                                         delaySeconds As Integer, ct As CancellationToken) As Task(Of Boolean)
        Await Turn.WaitAsync(ct).ConfigureAwait(False)
        Try
            Return Await WaitCoreAsync(verb, actionWord, asker, delaySeconds, ct).ConfigureAwait(False)
        Finally
            Turn.Release()
        End Try
    End Function

    Private Async Function WaitCoreAsync(verb As String, actionWord As String, asker As String,
                                         delaySeconds As Integer, ct As CancellationToken) As Task(Of Boolean)
        Dim startedAt As Long = Environment.TickCount64
        Dim runAt As DateTimeOffset = RemotePowerCountdown.RunAt(_clock.Invoke(), delaySeconds)
        If Not RemotePowerPending.TryBegin(verb, actionWord, asker, runAt) Then Return False
        Dim title As String = ExternalControlWords.TextF(ExternalControlKeys.PowerTitle, If(asker, String.Empty), If(actionWord, String.Empty))
        Dim notice As PostedNotice = Nothing
        Dim shown As Boolean = False
        Dim inputAtStart As UInteger = _lastInput.Invoke()
        Try
            Do
                If Not RemotePowerPending.Standing Then Return False
                If _lastInput.Invoke() <> inputAtStart Then
                    ' a person present at the device typed or moved something since the wait began (rule 22; the same
                    ' cancel rules hold throughout the delay and the countdown)
                    RemotePowerPending.Cancel(RemotePowerCancelReason.LocalInput)
                    Return False
                End If
                If Not RemotePowerCountdown.InCountdown(runAt, _clock.Invoke()) Then
                    ' the delay part of the wait: no notice yet
                    Await Task.Delay(PollMs, ct).ConfigureAwait(False)
                    Continue Do
                End If
                If Not shown Then
                    shown = True
                    notice = New PostedNotice(_post)
                    notice.Show(Function()
                                    KitWindows.EnsureApp()
                                    Return Sza.UiKit.Dialogs.KitNotices.Show(
                                        RemotePowerNotice.Notice(title, startedAt, runAt, _clock,
                                                                 Sub() RemotePowerPending.Cancel(RemotePowerCancelReason.NoticeButton)))
                                End Function)
                End If
                Await Task.Delay(PollMs, ct).ConfigureAwait(False)
                If Not RemotePowerPending.Standing Then Return False
            Loop While _clock.Invoke() < runAt
            Return True
        Catch ex As OperationCanceledException
            RemotePowerPending.Cancel(RemotePowerCancelReason.PowerCancel)
            Throw
        Finally
            RemotePowerPending.Completed()
            If shown AndAlso notice IsNot Nothing Then notice.Dispose()
        End Try
    End Function

    ''' <summary>One notice posted to the UI thread, where the guard's thread cannot hold the reference: the show runs
    ''' posted (the caller does not wait), so the handle takes what the UI thread built under a lock, and a dispose that
    ''' runs before the show (the wait can end first) closes the notice the moment it appears. Nothing was shown when
    ''' the build failed - the other two cancel paths still cover the window.</summary>
    Private NotInheritable Class PostedNotice
        Implements IDisposable

        Private ReadOnly _post As Action(Of Action)
        Private ReadOnly _gate As New Object()
        Private _notice As IDisposable
        Private _disposed As Boolean

        Public Sub New(post As Action(Of Action))
            _post = post
        End Sub

        Public Sub Show(build As Func(Of IDisposable))
            Poster().Invoke(
                Sub()
                    Dim built As IDisposable = Nothing
                    Try
                        built = build.Invoke()
                    Catch ex As Exception
                    End Try
                    Dim tooLate As Boolean
                    SyncLock _gate
                        tooLate = _disposed
                        If Not tooLate Then _notice = built
                    End SyncLock
                    If tooLate Then PostDispose(built)
                End Sub)
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            Dim held As IDisposable
            SyncLock _gate
                _disposed = True
                held = _notice
                _notice = Nothing
            End SyncLock
            PostDispose(held)
        End Sub

        Private Sub PostDispose(notice As IDisposable)
            If notice Is Nothing Then Return
            Poster().Invoke(Sub()
                                 Try
                                     notice.Dispose()
                                 Catch ex As Exception
                                 End Try
                             End Sub)
        End Sub

        Private Function Poster() As Action(Of Action)
            Return If(_post, Sub(action) action())
        End Function

    End Class

    ''' <summary>The moment of the last input as Windows counts it. Only a change of it matters here, so the 32-bit counter that
    ''' starts again every 49.7 days is never compared with a clock.</summary>
    Private Shared Function LastInputTick() As UInteger
        Dim info As New LASTINPUTINFO With {.cbSize = CUInt(Marshal.SizeOf(GetType(LASTINPUTINFO)))}
        If Not GetLastInputInfo(info) Then Return 0UI
        Return info.dwTime
    End Function

    <StructLayout(LayoutKind.Sequential)>
    Private Structure LASTINPUTINFO
        Public cbSize As UInteger
        Public dwTime As UInteger
    End Structure

    <DllImport("user32")> Private Shared Function GetLastInputInfo(ByRef plii As LASTINPUTINFO) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

End Class
#End If
