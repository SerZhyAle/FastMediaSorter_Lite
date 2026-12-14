Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports FastMediaSorterCompanion
Imports FastMediaSorterCompanion.AppCommands
Imports Xunit

''' <summary>
''' Pure unit tests for <see cref="ShutdownRecoveryGuard"/> (FMSWIN-0758 item 3): argument validation,
''' shutdown-level ordering, immediate cancellation when the Share Manager stays alive, and bounded
''' retry/relaunch when the Share Manager exited while the Windows session continued.
''' </summary>
Public Class ShutdownRecoveryGuardTests

    <Fact>
    Public Sub Guard_shutdown_level_is_inside_last_application_range_below_share_manager()
        Assert.Equal(&H100UI, ShutdownRecoveryGuard.GuardShutdownLevel)
        Assert.True(ShutdownRecoveryGuard.GuardShutdownLevel >= DeviceVerbs.MinAppShutdownLevel)
        Assert.True(ShutdownRecoveryGuard.GuardShutdownLevel <= DeviceVerbs.MaxAppShutdownLevel)
        Assert.True(ShutdownRecoveryGuard.GuardShutdownLevel < DeviceVerbs.LateShutdownLevel)
    End Sub

    <Fact>
    Public Sub Guard_arguments_round_trip_and_reject_invalid_values()
        Dim args As String() = ShutdownRecoveryGuard.BuildArguments(4242, "Local\FmsShutdownGuard_abc123", 90)
        Dim parsed As New ShutdownRecoveryGuard.GuardRequest()
        Assert.True(ShutdownRecoveryGuard.TryParseArgs(args, parsed))
        Assert.Equal(4242, parsed.ParentPid)
        Assert.Equal("Local\FmsShutdownGuard_abc123", parsed.CancelEventName)
        Assert.Equal(90, parsed.WatchSeconds)

        Assert.False(ShutdownRecoveryGuard.TryParseArgs(Nothing, parsed))
        Assert.False(ShutdownRecoveryGuard.TryParseArgs({"--tray"}, parsed))
        Assert.False(ShutdownRecoveryGuard.TryParseArgs({"--shutdown-guard", "0", "Local\FmsShutdownGuard_abc", "90"}, parsed))
        Assert.False(ShutdownRecoveryGuard.TryParseArgs({"--shutdown-guard", "4242", "Global\Foreign", "90"}, parsed))
        Assert.False(ShutdownRecoveryGuard.TryParseArgs({"--shutdown-guard", "4242", "Local\FmsShutdownGuard_abc", "1"}, parsed))
        Assert.False(ShutdownRecoveryGuard.TryParseArgs({"--shutdown-guard", "4242", "Local\FmsShutdownGuard_abc", "999"}, parsed))
    End Sub

    <Fact>
    Public Sub Guard_exits_as_cancelled_without_relaunching_when_share_manager_survives()
        Dim now As Long = 0L
        Dim launches As Integer = 0
        Dim outcome As ShutdownRecoveryGuard.GuardOutcome = ShutdownRecoveryGuard.RunGuardCore(
            isCancelled:=Function() now >= 1000L,
            isParentAlive:=Function() True,
            isManagerRunning:=Function() True,
            tryLaunchAndVerify:=Function()
                                    launches += 1
                                    Return True
                                End Function,
            sleepMs:=Sub(ms) now += ms,
            nowMs:=Function() now,
            watchMs:=90000L,
            relaunchDelayMs:=4000,
            retryIntervalMs:=5000,
            pollIntervalMs:=500)
        Assert.Equal(ShutdownRecoveryGuard.GuardOutcome.Cancelled, outcome)
        Assert.Equal(0, launches)
    End Sub

    <Fact>
    Public Sub Guard_exits_as_parent_still_running_when_watch_window_expires()
        Dim now As Long = 0L
        Dim launches As Integer = 0
        Dim outcome As ShutdownRecoveryGuard.GuardOutcome = ShutdownRecoveryGuard.RunGuardCore(
            isCancelled:=Function() False,
            isParentAlive:=Function() True,
            isManagerRunning:=Function() True,
            tryLaunchAndVerify:=Function()
                                    launches += 1
                                    Return True
                                End Function,
            sleepMs:=Sub(ms) now += ms,
            nowMs:=Function() now,
            watchMs:=10000L,
            relaunchDelayMs:=4000,
            retryIntervalMs:=5000,
            pollIntervalMs:=500)
        Assert.Equal(ShutdownRecoveryGuard.GuardOutcome.ParentStillRunning, outcome)
        Assert.Equal(0, launches)
    End Sub

    <Fact>
    Public Sub Guard_retries_and_relaunches_when_parent_exits_without_cancel_and_shutdown_later_aborts()
        Dim now As Long = 0L
        Dim launches As Integer = 0
        Dim outcome As ShutdownRecoveryGuard.GuardOutcome = ShutdownRecoveryGuard.RunGuardCore(
            isCancelled:=Function() False,
            isParentAlive:=Function() now < 1500L,
            isManagerRunning:=Function() False,
            tryLaunchAndVerify:=Function()
                                    launches += 1
                                    Return launches >= 3
                                End Function,
            sleepMs:=Sub(ms) now += ms,
            nowMs:=Function() now,
            watchMs:=90000L,
            relaunchDelayMs:=4000,
            retryIntervalMs:=5000,
            pollIntervalMs:=500)
        Assert.Equal(ShutdownRecoveryGuard.GuardOutcome.Relaunched, outcome)
        Assert.Equal(3, launches)
        Assert.True(now >= 1500L + 4000L + 10000L)
    End Sub

    <Fact>
    Public Sub Guard_stops_without_launching_when_manager_mutex_is_already_held_again()
        Dim now As Long = 0L
        Dim launches As Integer = 0
        Dim outcome As ShutdownRecoveryGuard.GuardOutcome = ShutdownRecoveryGuard.RunGuardCore(
            isCancelled:=Function() False,
            isParentAlive:=Function() False,
            isManagerRunning:=Function() True,
            tryLaunchAndVerify:=Function()
                                    launches += 1
                                    Return True
                                End Function,
            sleepMs:=Sub(ms) now += ms,
            nowMs:=Function() now,
            watchMs:=30000L,
            relaunchDelayMs:=4000,
            retryIntervalMs:=5000,
            pollIntervalMs:=500)
        Assert.Equal(ShutdownRecoveryGuard.GuardOutcome.AlreadyRunning, outcome)
        Assert.Equal(0, launches)
    End Sub

End Class
