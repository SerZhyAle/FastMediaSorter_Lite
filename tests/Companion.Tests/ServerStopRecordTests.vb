Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>Pure facts of ticket FMSWIN-0932 part 2: the start-up restore decision, its verdict, and the start button
''' of a stopped server on the overview.</summary>
Public Class ServerStopRecordTests

    Private Shared Function Status(running As Boolean, port As Integer, ParamArray owners As String()) As WorkerStatus
        Dim roots As New List(Of ShareFolder)()
        For i As Integer = 0 To owners.Length - 1
            roots.Add(New ShareFolder With {.name = "f" & i.ToString(), .hostPath = "C:\f" & i.ToString(), .owner = owners(i)})
        Next
        Return New WorkerStatus With {.Running = running, .ListenPort = port, .Roots = roots}
    End Function

    <Fact>
    Public Sub Restores_a_stopped_server_with_published_folders_and_no_recorded_stop()
        Assert.True(ServerStopRecord.ShouldRestore(Status(False, 0, "fms"), userStopped:=False))
        Assert.True(ServerStopRecord.ShouldRestore(Status(False, 0, ""), userStopped:=False))
    End Sub

    <Fact>
    Public Sub Leaves_alone_a_user_stop_a_running_server_no_folder_or_no_answer()
        Assert.False(ServerStopRecord.ShouldRestore(Status(False, 0, "fms"), userStopped:=True))
        Assert.False(ServerStopRecord.ShouldRestore(Status(True, 61423, "fms"), userStopped:=False))
        Assert.False(ServerStopRecord.ShouldRestore(Status(False, 0), userStopped:=False))
        Assert.False(ServerStopRecord.ShouldRestore(Status(False, 0, "filedo"), userStopped:=False))
        Assert.False(ServerStopRecord.ShouldRestore(Nothing, userStopped:=False))
    End Sub

    <Fact>
    Public Sub Verified_only_when_running_on_a_port_that_accepts_a_connection()
        Assert.Equal(ServerRestoreOutcome.Verified, ServerStopRecord.Judge(Status(True, 61423, "fms"), accepts:=True))
        Assert.Equal(ServerRestoreOutcome.Failed, ServerStopRecord.Judge(Status(True, 61423, "fms"), accepts:=False))
        Assert.Equal(ServerRestoreOutcome.Failed, ServerStopRecord.Judge(Status(False, 61423, "fms"), accepts:=True))
        Assert.Equal(ServerRestoreOutcome.Failed, ServerStopRecord.Judge(Status(True, 0, "fms"), accepts:=True))
        Assert.Equal(ServerRestoreOutcome.Failed, ServerStopRecord.Judge(Nothing, accepts:=True))
    End Sub

    <Fact>
    Public Sub Overview_offers_start_first_for_a_stopped_server_with_folders()
        Dim card As OverviewCard = OverviewState.BuildSftpCard(New OverviewInputs With {
            .SftpInstalled = True, .ServerFeaturesOn = True, .WorkerAnswered = True, .SftpRunning = False, .FolderCount = 2})
        Assert.Equal(OverviewAction.StartServer, card.Buttons(0).Action)
        Assert.Equal(ShellAction.StartServer, ShellActions.FromOverview(card.Buttons(0).Action))
    End Sub

    <Fact>
    Public Sub Overview_offers_no_start_without_folders()
        Dim card As OverviewCard = OverviewState.BuildSftpCard(New OverviewInputs With {
            .SftpInstalled = True, .ServerFeaturesOn = True, .WorkerAnswered = True, .SftpRunning = False, .FolderCount = 0})
        Assert.DoesNotContain(card.Buttons, Function(b) b.Action = OverviewAction.StartServer)
    End Sub

    <Fact>
    Public Sub Start_needs_the_server_gate_and_is_not_elevated()
        Assert.False(ShellActions.CanRun(ShellAction.StartServer, isPackaged:=False, serverFeaturesOn:=False))
        Assert.NotEmpty(ShellActions.DisabledReason(ShellAction.StartServer, isPackaged:=False, serverFeaturesOn:=False))
        Assert.True(ShellActions.CanRun(ShellAction.StartServer, isPackaged:=False, serverFeaturesOn:=True))
        Assert.False(ShellActions.IsElevated(ShellAction.StartServer))
        Assert.Equal(ShellAction.StartServer, ShellActions.From(DiagnosticAction.StartServer))
    End Sub

End Class
