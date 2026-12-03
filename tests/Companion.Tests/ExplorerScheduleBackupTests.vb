Option Strict On
Option Explicit On

Imports System
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' FMSWIN-0518: parsing, launch classification, landing resolution, draft prefill,
''' and version-gated forwarding for Explorer scheduled-backup launches.
''' </summary>
Public NotInheritable Class ExplorerScheduleBackupTests

    Private Shared Function SchedulingFacts() As LandingFacts
        Dim facts As New LandingFacts()
        facts.Installed.Add(ShareLanding.PartScheduling)
        Return facts
    End Function

    <Fact>
    Public Sub CompanionCommand_ParsesScheduleBackup_AndRepairsDriveRootQuote()
        Dim cmd As CompanionCommand = CompanionCommand.Parse(CompanionCommand.ScheduleBackupCommandPrefix & "C:\Photos")
        Assert.Equal(CompanionCommandKind.ScheduleBackup, cmd.Kind)
        Assert.Equal("C:\Photos", cmd.TargetPath)

        Dim rootCmd As CompanionCommand = CompanionCommand.Parse(CompanionCommand.ScheduleBackupCommandPrefix & "D:""")
        Assert.Equal(CompanionCommandKind.ScheduleBackup, rootCmd.Kind)
        Assert.Equal("D:\", rootCmd.TargetPath)
        Assert.Equal("E:\", CompanionCommand.CanonicalFolder("E:"""))

        Assert.Equal(CompanionCommandKind.Invalid, CompanionCommand.Parse(CompanionCommand.ScheduleBackupCommandPrefix & "..\bad").Kind)
        Assert.Equal(CompanionCommandKind.Invalid, CompanionCommand.Parse(CompanionCommand.ScheduleBackupCommandPrefix & "relative").Kind)
        Assert.Equal(CompanionCommandKind.Invalid, CompanionCommand.Parse(CompanionCommand.ScheduleBackupCommandPrefix & "\\?\C:\bad").Kind)
    End Sub

    <Fact>
    Public Sub LaunchArguments_And_ShareLanding_RouteScheduleBackupToEditorWithBackupAction()
        Dim payload As String = CompanionCommand.ScheduleBackupCommandPrefix & "C:\Photos"
        Dim plan As LaunchPlan = LaunchArguments.Classify(New String() {payload})
        Assert.True(plan.WindowRequested)
        Assert.Equal(payload, plan.SchedulePayload)
        Assert.Null(plan.Folder)

        Dim coldReq As LandingRequest = ShareLanding.ColdStartRequest(plan)
        Assert.Equal(LandingIntent.ScheduledBackupFolder, coldReq.Intent)
        Assert.Equal("C:\Photos", coldReq.Folder)

        Dim markerReq As LandingRequest = ShareLanding.FromCompanionCommand(CompanionCommand.Parse(payload))
        Assert.Equal(LandingIntent.ScheduledBackupFolder, markerReq.Intent)
        Assert.Equal("C:\Photos", markerReq.Folder)

        Dim landing As Landing = ShareLanding.Resolve(coldReq, SchedulingFacts())
        Assert.Equal(LandingWindow.W2, landing.Window)
        Assert.Equal("scheduled", landing.NodeId)
        Assert.Equal(LandingDialog.ScheduledBackupEditor, landing.Dialog)
        Assert.Equal("C:\Photos", landing.DialogArg)

        Dim refused As Landing = ShareLanding.Resolve(coldReq, New LandingFacts())
        Assert.Equal(LandingWindow.None, refused.Window)
        Assert.Equal(LandingAnswer.NotInstalled, refused.Answer)

        Dim draft As ScheduledOperationDraft = ScheduledOperationDraft.NewDefault(
            "C:\Photos", New DateTime(2026, 12, 2, 10, 30, 0), ScheduledAction.Backup)
        Assert.Equal(ScheduledAction.Backup, draft.Action)
        Assert.Equal("C:\Photos", draft.Source.Path)
    End Sub

    <Fact>
    Public Sub CompatiblePayload_GatesScheduleBackupByReceiverVersion()
        Dim payload As String = CompanionCommand.ScheduleBackupCommandPrefix & "C:\Photos"
        Dim tooOld As New Version(26, 10, 1, 0)
        Dim scheduleOnly As Version = ShareActivationPolicy.MinScheduleVersion

        Assert.Equal(Program.ShowWindowCommand, Program.CompatiblePayload(payload, Nothing))
        Assert.Equal(Program.ShowWindowCommand, Program.CompatiblePayload(payload, tooOld))
        Assert.Equal(CompanionCommand.ScheduleCommandPrefix & "C:\Photos", Program.CompatiblePayload(payload, scheduleOnly))
        Assert.Equal(payload, Program.CompatiblePayload(payload, ShareActivationPolicy.MinScheduleBackupVersion))
    End Sub

End Class
