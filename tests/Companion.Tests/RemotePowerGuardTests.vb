Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' FMSWIN-0748 (REMOTE-CONTROL rule 22, case R15d): the countdown every power action of another device waits out, on a clock and an
''' input counter of the test's own. The queue of the target around it is RemotePowerWaitTests in tests/Lite.Tests.
''' </summary>
<Collection("Exchange device host")>
Public Class RemotePowerGuardTests

    Private Shared ReadOnly Patience As TimeSpan = TimeSpan.FromSeconds(15)

    Private NotInheritable Class GuardRig
        Public NowTicks As Long = New DateTimeOffset(2026, 12, 11, 12, 0, 0, TimeSpan.Zero).UtcTicks
        Public Input As Integer = 7

        ''' <summary>Nothing is shown: the notice is posted to nowhere.</summary>
        Public Function Guard() As RemotePowerGuard
            Return New RemotePowerGuard(Sub(action) Return, Function() New DateTimeOffset(Interlocked.Read(NowTicks), TimeSpan.Zero),
                                        Function() CUInt(Volatile.Read(Input)))
        End Function

        Public Sub Pass(seconds As Integer)
            Interlocked.Add(NowTicks, TimeSpan.FromSeconds(seconds).Ticks)
        End Sub
    End Class

    <Fact>
    Public Async Function R15d_With_no_delay_the_action_still_waits_15_seconds() As Task
        RemotePowerPending.Completed()
        Dim clock As New GuardRig()
        Dim waiting As Task(Of Boolean) = clock.Guard().WaitAsync("device lock", "lock", "Phone", 0, CancellationToken.None)
        Await Task.Delay(400)
        Assert.False(waiting.IsCompleted, "the action ran at once")
        clock.Pass(14)
        Await Task.Delay(400)
        Assert.False(waiting.IsCompleted, "the action ran a second early")
        clock.Pass(1)
        Assert.True(Await waiting.WaitAsync(Patience))
    End Function

    <Fact>
    Public Async Function Any_input_at_the_device_stops_the_action() As Task
        RemotePowerPending.Completed()
        Dim clock As New GuardRig()
        Dim waiting As Task(Of Boolean) = clock.Guard().WaitAsync("device lock", "lock", "Phone", 0, CancellationToken.None)
        Await Task.Delay(300)
        Volatile.Write(clock.Input, 8)
        Assert.False(Await waiting.WaitAsync(Patience))
        Assert.Equal(RemotePowerCancelReason.LocalInput, RemotePowerPending.CancelledBy)
    End Function

    <Fact>
    Public Async Function A_second_action_of_the_program_waits_until_the_first_countdown_is_over() As Task
        RemotePowerPending.Completed()
        Dim clock As New GuardRig()
        Dim first As Task(Of Boolean) = clock.Guard().WaitAsync("device lock", "lock", "Phone", 0, CancellationToken.None)
        Dim second As Task(Of Boolean) = clock.Guard().WaitAsync("device sleep", "sleep", "PC", 0, CancellationToken.None)
        Await Task.Delay(300)
        Assert.Equal("device lock", RemotePowerPending.Verb)
        Assert.True(RemotePowerPending.Cancel())
        Assert.False(Await first.WaitAsync(Patience))
        Await Task.Delay(300)
        Assert.Equal("device sleep", RemotePowerPending.Verb)
        clock.Pass(16)
        Assert.True(Await second.WaitAsync(Patience), "the second action was answered as cancelled although nobody stopped it")
    End Function

End Class
