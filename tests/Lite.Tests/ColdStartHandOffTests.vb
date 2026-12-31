#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Threading
Imports Xunit
Imports fmsl.AppCommands

''' <summary>
''' APP-COMMANDS 0.4 item AC, conformance case C24 (FMSWIN-0720): the decisions of the waiting client hand-off over a fake
''' program, clock and start - one start, one bound, nothing killed - and the signal the two real processes meet on. The
''' real processes are in <c>tests/Integration/AppCommandScenes.ps1</c>.
''' </summary>
Public Class ColdStartHandOffTests

    ''' <summary>A program that is not there until it is started, and then takes a few looks to listen.</summary>
    Private NotInheritable Class FakeProgram
        Friend Starts As Integer
        Friend Looks As Integer
        Friend Clock As Long
        Friend LooksUntilListening As Integer = 3
        Friend CanStart As Boolean = True
        Friend EndsAtOnce As Boolean
        Private running As Boolean

        Private Function Look() As InstanceState
            If Not running Then Return InstanceState.None
            Looks += 1
            Return If(Looks >= LooksUntilListening, InstanceState.Listening, InstanceState.Starting)
        End Function

        Private Function Start() As Func(Of Boolean)
            Starts += 1
            If Not CanStart Then Return Nothing
            running = Not EndsAtOnce
            Return Function() EndsAtOnce
        End Function

        Friend Function CallWithin(boundMs As Long) As HandOffResult
            Return ColdStartHandOff.AwaitListening(AddressOf Look, AddressOf Start, Function() Clock, boundMs,
                                                   Sub(ms) Clock += ms)
        End Function
    End Class

    <Fact>
    Public Sub C24_a_cold_call_starts_the_program_once_and_goes_on_only_when_it_listens()
        Dim program As New FakeProgram With {.LooksUntilListening = 5}
        Assert.Equal(HandOffResult.Listening, program.CallWithin(10000))
        Assert.Equal(1, program.Starts)
        Assert.Equal(5, program.Looks)
    End Sub

    <Fact>
    Public Sub C24_a_program_that_is_already_coming_up_is_waited_for_and_not_started_again()
        Dim looks As Integer = 0
        Dim starts As Integer = 0
        Dim clock As Long = 0
        Dim result As HandOffResult = ColdStartHandOff.AwaitListening(
            Function()
                looks += 1
                Return If(looks >= 4, InstanceState.Listening, InstanceState.Starting)
            End Function,
            Function() As Func(Of Boolean)
                starts += 1
                Return Nothing
            End Function,
            Function() clock, 10000, Sub(ms) clock += ms)
        Assert.Equal(HandOffResult.Listening, result)
        Assert.Equal(0, starts)
    End Sub

    <Fact>
    Public Sub C24_a_program_that_is_not_ready_inside_the_bound_is_a_timeout_and_is_not_killed()
        Dim program As New FakeProgram With {.LooksUntilListening = Integer.MaxValue}
        Assert.Equal(HandOffResult.TimedOut, program.CallWithin(1000))
        Assert.Equal(1, program.Starts)
        Assert.True(program.Clock >= 1000)
        ' Nothing in the hand-off can end the process it started.
        Dim source As String = TextOf("src", "AppCommands", "ColdStartHandOff.vb")
        Assert.DoesNotContain("TerminateProcess", source)
        Assert.DoesNotContain(".Kill(", source)
    End Sub

    <Fact>
    Public Sub C24_a_start_that_leaves_no_instance_is_a_failure_and_not_a_timeout()
        Dim refused As New FakeProgram With {.CanStart = False}
        Assert.Equal(HandOffResult.StartFailed, refused.CallWithin(10000))
        Dim ended As New FakeProgram With {.EndsAtOnce = True}
        Assert.Equal(HandOffResult.StartFailed, ended.CallWithin(10000))
        Assert.Equal(1, ended.Starts)
        Assert.True(ended.Clock < 10000)
    End Sub

    <Fact>
    Public Sub C24_one_caller_starts_the_program_one_time()
        Dim starts As Integer = 0
        Dim guarded As Func(Of Func(Of Boolean)) = ColdStartHandOff.Once(
            Function() As Func(Of Boolean)
                starts += 1
                Return Function() False
            End Function)
        Assert.NotNull(guarded())
        Assert.Null(guarded())
        Assert.Equal(1, starts)
    End Sub

    <Fact>
    Public Sub C24_two_cold_calls_at_once_start_one_program()
        Dim name As String = "FmsTestColdStart-" & Guid.NewGuid().ToString("N")
        Dim starts As Integer = 0
        Dim start As Func(Of Func(Of Boolean)) =
            Function() As Func(Of Boolean)
                ColdStartHandOff.Announce(name)
                Interlocked.Increment(starts)
                Return Function() False
            End Function
        Dim first As HandOffResult = HandOffResult.StartFailed
        Dim second As HandOffResult = HandOffResult.StartFailed
        Dim callers As Thread() = {
            New Thread(Sub() first = ColdStartHandOff.EnsureListening(name, start, AppCommandsProtocol.MonotonicMs() + 4000)),
            New Thread(Sub() second = ColdStartHandOff.EnsureListening(name, start, AppCommandsProtocol.MonotonicMs() + 4000))}
        Try
            For Each caller As Thread In callers
                caller.Start()
            Next
            Assert.True(SpinWait.SpinUntil(Function() Volatile.Read(starts) > 0, 3000), "nobody started the program")
            ColdStartHandOff.AnnounceListening()
            For Each caller As Thread In callers
                Assert.True(caller.Join(5000), "a caller did not return")
            Next
        Finally
            ColdStartHandOff.Withdraw()
        End Try
        Assert.Equal(HandOffResult.Listening, first)
        Assert.Equal(HandOffResult.Listening, second)
        Assert.Equal(1, starts)
    End Sub

    <Fact>
    Public Sub The_instance_is_seen_as_starting_then_listening_then_gone()
        Dim name As String = "FmsTestColdStart-" & Guid.NewGuid().ToString("N")
        Assert.Equal(InstanceState.None, ColdStartHandOff.Observe(name))
        ColdStartHandOff.Announce(name)
        Try
            Assert.Equal(InstanceState.Starting, ColdStartHandOff.Observe(name))
            ColdStartHandOff.AnnounceListening()
            Assert.Equal(InstanceState.Listening, ColdStartHandOff.Observe(name))
        Finally
            ColdStartHandOff.Withdraw()
        End Try
        Assert.Equal(InstanceState.None, ColdStartHandOff.Observe(name))
        ' An instance that announces nothing (an older build, the x86 viewer) is asked as it always was.
        Using claim As New Mutex(False, name)
            Assert.Equal(InstanceState.Listening, ColdStartHandOff.Observe(name))
        End Using
    End Sub

    <Fact>
    Public Sub The_mark_of_a_cold_start_is_read_once_and_not_passed_on()
        Environment.SetEnvironmentVariable(ColdStartHandOff.EnvironmentMark, ColdStartHandOff.MarkTargetFollows)
        ColdStartHandOff.TakeMark()
        Assert.Equal(ColdStartHandOff.MarkTargetFollows, ColdStartHandOff.StartedWith)
        Assert.Null(Environment.GetEnvironmentVariable(ColdStartHandOff.EnvironmentMark))
        ColdStartHandOff.TakeMark()
        Assert.Equal(String.Empty, ColdStartHandOff.StartedWith)
    End Sub

End Class
#End If
