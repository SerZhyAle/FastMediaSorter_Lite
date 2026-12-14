#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Text.RegularExpressions
Imports Xunit

''' <summary>
''' FMSWIN-0625 Phase 3 (REMOTE-CONTROL 0.11 rules 21 and 22): the pure countdown of rule 22 - the window math, the
''' --delay-seconds reading and the pending state the three cancel paths write - and the refusal the cancel answers with.
''' The notice itself (RemotePowerNotice) is checked for its words and its surface kind statically: it shows no literal of
''' its own, and the runner of the device verbs names no shell, no script and no elevation (rule 6). Pure: no window, no clock.
''' </summary>
<Collection("Remote power pending")>
Public Class RemoteControlPowerTests

    Private Shared ReadOnly Now0 As New DateTimeOffset(2026, 12, 4, 12, 0, 0, TimeSpan.Zero)

    ' ---------------------------------------------------------------------------------------------
    ' The countdown math of rule 22
    ' ---------------------------------------------------------------------------------------------

    <Fact>
    Public Sub The_action_runs_after_the_delay_and_the_countdown_is_its_last_15_seconds()
        ' Never less than 15 seconds, also with no delay: the person needs that time to stop it (rule 22, effectiveWait).
        Assert.Equal(Now0.AddSeconds(15), RemotePowerCountdown.RunAt(Now0, 0))
        Assert.Equal(Now0.AddSeconds(15), RemotePowerCountdown.RunAt(Now0, 14))
        Assert.Equal(Now0.AddSeconds(16), RemotePowerCountdown.RunAt(Now0, 16))
        Assert.Equal(Now0.AddSeconds(600), RemotePowerCountdown.RunAt(Now0, 600))
        ' The bounds of rule 22: --delay-seconds is 0 to 600, and an out-of-range value is refused by the reader, not clamped here.
        Assert.Equal(Now0.AddSeconds(600), RemotePowerCountdown.RunAt(Now0, 700))
        Assert.Equal(Now0.AddSeconds(15), RemotePowerCountdown.RunAt(Now0, -5))

        Dim runAt As DateTimeOffset = RemotePowerCountdown.RunAt(Now0, 120)
        Assert.Equal(Now0.AddSeconds(105), RemotePowerCountdown.CountdownStart(runAt))
        Assert.False(RemotePowerCountdown.InCountdown(runAt, Now0.AddSeconds(104)))
        Assert.True(RemotePowerCountdown.InCountdown(runAt, Now0.AddSeconds(105)))
        ' A delay under 15 seconds: the whole wait is the countdown.
        Assert.True(RemotePowerCountdown.InCountdown(RemotePowerCountdown.RunAt(Now0, 5), Now0))

        ' The seconds the countdown line shows: capped at the constant of rule 22, 0 once the moment has come.
        Assert.Equal(RemoteControlLimits.PowerCountdownSeconds, RemotePowerCountdown.SecondsLeft(runAt, Now0.AddSeconds(90)))
        Assert.Equal(15, RemotePowerCountdown.SecondsLeft(runAt, Now0.AddSeconds(105)))
        Assert.Equal(3, RemotePowerCountdown.SecondsLeft(runAt, Now0.AddSeconds(117)))
        Assert.Equal(0, RemotePowerCountdown.SecondsLeft(runAt, Now0.AddSeconds(121)))
        Assert.Equal(15, RemotePowerCountdown.CountdownSeconds)
    End Sub

    <Fact>
    Public Sub The_delay_reading_accepts_whole_numbers_0_to_600_and_refuses_everything_else()
        Dim delay As Integer = -1
        Assert.True(RemotePowerCountdown.TryReadDelaySeconds("0", delay))
        Assert.Equal(0, delay)
        Assert.True(RemotePowerCountdown.TryReadDelaySeconds("600", delay))
        Assert.Equal(600, delay)
        Assert.False(RemotePowerCountdown.TryReadDelaySeconds("601", delay))
        Assert.False(RemotePowerCountdown.TryReadDelaySeconds("-1", delay))
        Assert.False(RemotePowerCountdown.TryReadDelaySeconds("15.5", delay))
        Assert.False(RemotePowerCountdown.TryReadDelaySeconds("abc", delay))
        Assert.False(RemotePowerCountdown.TryReadDelaySeconds(Nothing, delay))
        Assert.False(RemotePowerCountdown.TryReadDelaySeconds(" 15", delay))
    End Sub

    ' ---------------------------------------------------------------------------------------------
    ' The pending state: one countdown at a time, the three cancel paths, false when nothing stood
    ' ---------------------------------------------------------------------------------------------

    <Fact>
    Public Sub The_pending_state_holds_one_countdown_at_a_time()
        RemotePowerPending.Completed()
        Assert.False(RemotePowerPending.Standing)
        Assert.True(RemotePowerPending.TryBegin("device sleep", "put to sleep", "Phone", Now0.AddSeconds(15)))
        Assert.True(RemotePowerPending.Standing)
        Assert.Equal("device sleep", RemotePowerPending.Verb)
        Assert.Equal(Now0.AddSeconds(15), RemotePowerPending.RunAt)
        ' one countdown at a time: the second waits for its turn in the guard and begins only after this one is over
        Assert.False(RemotePowerPending.TryBegin("device shutdown", "shut down", "Phone", Now0.AddSeconds(15)))
        Assert.Equal("device sleep", RemotePowerPending.Verb)
        RemotePowerPending.Completed()
    End Sub

    <Fact>
    Public Sub A_cancel_stops_the_pending_action_and_names_the_path_and_false_means_nothing_stood()
        RemotePowerPending.Completed()
        Assert.False(RemotePowerPending.Cancel(RemotePowerCancelReason.NoticeButton))
        Assert.Equal(DateTimeOffset.MinValue, RemotePowerPending.RunAt)

        Assert.True(RemotePowerPending.TryBegin("device restart", "restart", "Phone", Now0.AddSeconds(15)))
        Assert.True(RemotePowerPending.Cancel(RemotePowerCancelReason.NoticeButton))
        Assert.False(RemotePowerPending.Standing)
        Assert.Equal(RemotePowerCancelReason.NoticeButton, RemotePowerPending.CancelledBy)
        Assert.False(RemotePowerPending.Cancel(RemotePowerCancelReason.PowerCancel))

        ' The `device power-cancel` path answers by the same state: rule 20's table, data {cancelled: true..false}.
        Assert.True(RemotePowerPending.TryBegin("device lock", "lock", "Phone", Now0.AddSeconds(15)))
        Assert.True(RemotePowerPending.Cancel(RemotePowerCancelReason.PowerCancel))
        Assert.Equal(RemotePowerCancelReason.PowerCancel, RemotePowerPending.CancelledBy)

        ' Local input of a person present at the device (GetLastInputInfo polling).
        Assert.True(RemotePowerPending.TryBegin("device shutdown", "shut down", "Phone", Now0.AddSeconds(15)))
        Assert.True(RemotePowerPending.Cancel(RemotePowerCancelReason.LocalInput))
        Assert.Equal(RemotePowerCancelReason.LocalInput, RemotePowerPending.CancelledBy)
        RemotePowerPending.Completed()
    End Sub

    <Fact>
    Public Sub The_power_cancelled_refusal_is_refused_16_and_part_of_the_closed_set()
        Assert.Equal("power-cancelled", RemoteControlRefusal.PowerCancelled.Token)
        Assert.Equal(RemoteControlStatus.Refused, RemoteControlRefusal.PowerCancelled.Status)
        Assert.Equal(16, RemoteControlRefusal.PowerCancelled.ExitCode)
        Assert.Contains(RemoteControlRefusal.PowerCancelled, RemoteControlRefusal.All)
        Assert.Same(RemoteControlRefusal.PowerCancelled, RemoteControlRefusal.FromToken("power-cancelled"))
    End Sub

    ' ---------------------------------------------------------------------------------------------
    ' The notice of section 5b and the runner of the device verbs: static shape checks
    ' ---------------------------------------------------------------------------------------------

    <Fact>
    Public Sub The_power_notice_shows_no_word_of_its_own_and_the_runner_names_no_shell_and_no_elevation()
        Dim notice As String = ConformanceSupport.TextOf("src", "ExternalControl", "RemotePowerNotice.vb")
        ' WINDOW.md section 5b: the notice's words come from ExternalControlWords/ExternalControlKeys alone.
        Assert.Contains("ExternalControlKeys.PowerCountdown", notice)
        Assert.Contains("ExternalControlKeys.PowerCancel", notice)
        Assert.False(Regex.IsMatch(notice, "[А-Яа-яЁё]{3,}"), "the notice carries a literal word of its own")

        ' REMOTE-CONTROL rule 6: no verb of the namespace runs a shell, a script, a path to an executable - with the one
        ' exception of `device exec` (0.12 rule 27) inside RunExecAsync; rule 19 names one platform API per verb.
        Dim runner As String = ConformanceSupport.TextOf("src", "AppCommands", "DeviceVerbs.vb")
        Assert.DoesNotContain("Process.Start", runner)
        For Each forbidden As String In New String() {"powershell", "Shell(", "runas", "StartShell", "WScript"}
            Assert.DoesNotContain(forbidden, runner)
        Next
        Dim execStart As Integer = runner.IndexOf("Private Async Function RunExecAsync(", StringComparison.Ordinal)
        Dim execEnd As Integer = runner.IndexOf("End Function", execStart, StringComparison.Ordinal)
        Assert.True(execStart > 0 AndAlso execEnd > execStart, "RunExecAsync not found in DeviceVerbs.vb")
        Dim execBody As String = runner.Substring(execStart, execEnd - execStart + "End Function".Length)
        Assert.Contains("New System.Diagnostics.ProcessStartInfo(""cmd.exe"", ""/d /c "" & command)", execBody)
        Assert.Contains(".UseShellExecute = False", execBody)
        Assert.Contains("IsProcessElevated()", execBody)
        Dim outsideExec As String = runner.Substring(0, execStart) & runner.Substring(execEnd + "End Function".Length)
        Dim outsideCodeLines As New System.Text.StringBuilder()
        For Each rawLine As String In outsideExec.Split(New String() {vbCrLf, vbLf}, StringSplitOptions.None)
            If rawLine.TrimStart().StartsWith("'", StringComparison.Ordinal) Then Continue For
            outsideCodeLines.AppendLine(rawLine)
        Next
        Dim outsideCode As String = outsideCodeLines.ToString()
        Assert.DoesNotContain("cmd.exe", outsideCode)
        Assert.DoesNotContain("ProcessStartInfo", outsideCode)
        ' The countdown guard is fail closed: no bound host answers a power verb failed (the runner reads it).
        Assert.Contains("PowerGuard", runner)
    End Sub

End Class
#End If
