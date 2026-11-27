Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' The Share Manager overview's state model (ticket FMSWIN-0376), pure: plain inputs in, cards and warnings out. Fixes
''' the POSITIONING order, every gate-off case, every row of the warning table (one line per part, exactly one action)
''' and that a value planted in the scheduled records never reaches a card except as the operation's own name.
''' No window, no worker, no registry.
''' </summary>
Public Class OverviewStateTests

    Private Const Marker As String = "zz-secret-marker"

    Private Shared Function AllOn() As OverviewInputs
        Return New OverviewInputs With {
            .SftpInstalled = True, .ServerFeaturesOn = True, .WorkerAnswered = True, .SftpRunning = True,
            .Port = 2222, .FolderCount = 3,
            .AccountOffered = True, .AccountConfigured = True, .AccountState = ExchangeAgentState.Online,
            .LiveOffered = True, .BroadcastsOffered = True,
            .ScheduledInstalled = True, .ScheduledCount = 2, .ScheduledArmed = 2, .NextRun = New DateTime(2026, 11, 20, 3, 0, 0),
            .ExchangeServerInstalled = True, .ExchangeServerKind = ExchangeRunKind.ServiceRunning,
            .AutostartOn = True, .Now = New DateTime(2026, 11, 20, 1, 0, 0)}
    End Function

    Private Shared Function Card(model As OverviewModel, part As OverviewPart) As OverviewCard
        Return model.Cards.SingleOrDefault(Function(c) c.Part = part)
    End Function

    Private Shared Function NewOperation(name As String, enabled As Boolean) As ScheduledOperation
        Return New ScheduledOperation With {
            .Id = Guid.NewGuid().ToString("N"), .Name = name, .Action = ScheduledAction.Copy, .Enabled = enabled,
            .StartDate = New DateTime(2026, 11, 1), .AnchorMinutes = 3 * 60, .IntervalMinutes = 24 * 60,
            .HasExplicitRetryMissedRuns = True, .RetryMissedRunsAtStart = False}
    End Function

    <Fact>
    Public Sub Cards_follow_the_positioning_order()
        Dim model As OverviewModel = OverviewState.Build(AllOn())
        Dim parts As OverviewPart() = model.Cards.Select(Function(c) c.Part).ToArray()
        Assert.Equal(New OverviewPart() {OverviewPart.SftpFolders, OverviewPart.ExchangeAccount, OverviewPart.LiveBroadcast,
                                         OverviewPart.StreamsBroadcasts, OverviewPart.Scheduled, OverviewPart.ExchangeServer}, parts)
        Dim groups As OverviewGroup() = model.Cards.Select(Function(c) c.Group).ToArray()
        For i As Integer = 1 To groups.Length - 1
            Assert.True(groups(i) >= groups(i - 1), "a component heading must not repeat out of order")
        Next
    End Sub

    <Fact>
    Public Sub A_part_that_is_not_installed_or_offered_has_no_card()
        Dim inputs As OverviewInputs = AllOn()
        inputs.SftpInstalled = False
        inputs.LiveOffered = False
        inputs.ExchangeServerInstalled = False
        inputs.AccountOffered = False
        Dim model As OverviewModel = OverviewState.Build(inputs)
        Assert.Null(Card(model, OverviewPart.SftpFolders))
        Assert.Null(Card(model, OverviewPart.LiveBroadcast))
        Assert.Null(Card(model, OverviewPart.ExchangeServer))
        Assert.Null(Card(model, OverviewPart.ExchangeAccount))
        ' The StreamsPlayer verbs ride on the SFTP worker: no worker payload, no broadcasts card.
        Assert.Null(Card(model, OverviewPart.StreamsBroadcasts))
        Assert.NotNull(Card(model, OverviewPart.Scheduled))
    End Sub

    <Fact>
    Public Sub Only_the_client_card_survives_when_local_components_were_omitted()
        Dim inputs = AllOn()
        inputs.SftpInstalled = False
        inputs.LiveOffered = False
        inputs.ExchangeServerInstalled = False
        inputs.ScheduledInstalled = False
        Assert.Equal(OverviewPart.ExchangeAccount, OverviewState.Build(inputs).Cards.Single().Part)
    End Sub

    <Fact>
    Public Sub Server_features_off_keeps_the_sftp_card_with_its_enable_action()
        Dim inputs As OverviewInputs = AllOn()
        inputs.ServerFeaturesOn = False
        inputs.WorkerAnswered = False
        inputs.SftpRunning = False
        Dim sftp As OverviewCard = Card(OverviewState.Build(inputs), OverviewPart.SftpFolders)
        Assert.NotNull(sftp)
        Assert.Equal(OverviewMark.Off, sftp.Mark)
        Assert.Equal(Localization.T("выключено"), sftp.StateLine)
        Assert.Equal(OverviewAction.EnableSharing, sftp.Buttons.Single().Action)
    End Sub

    <Fact>
    Public Sub Sftp_state_follows_the_status_read()
        Dim inputs As OverviewInputs = AllOn()
        inputs.WorkerAnswered = False
        inputs.SftpRunning = False
        Dim stopped As OverviewCard = Card(OverviewState.Build(inputs), OverviewPart.SftpFolders)
        Assert.Equal(Localization.T("не запущено"), stopped.StateLine)
        inputs.WorkerAnswered = True
        inputs.SftpRunning = True
        Dim running As OverviewCard = Card(OverviewState.Build(inputs), OverviewPart.SftpFolders)
        Assert.Equal(OverviewMark.Working, running.Mark)
        Assert.Equal(Localization.TF("работает · папок: {0} · порт {1}", 3, 2222), running.StateLine)
        Assert.Equal(OverviewAction.ShareFolders, running.Buttons(0).Action)
        Assert.Contains(running.Buttons, Function(b) b.Action = OverviewAction.SharingDetails)
    End Sub

    <Fact>
    Public Sub No_card_has_more_than_three_buttons_and_every_warning_has_one_action()
        Dim inputs As OverviewInputs = AllOn()
        inputs.PortWarning = "port warning"
        inputs.ScheduledPaused = True
        inputs.ExchangeServerKind = ExchangeRunKind.ServiceStopped
        For Each c As OverviewCard In OverviewState.Build(inputs).Cards
            Assert.InRange(c.Buttons.Count, 1, OverviewState.MaxButtonsPerCard)
            If c.Warning IsNot Nothing Then
                Assert.NotEqual(OverviewAction.None, c.Warning.Action)
                Assert.False(String.IsNullOrEmpty(c.Warning.ActionText))
            End If
        Next
    End Sub

    <Fact>
    Public Sub Autostart_off_with_an_armed_operation_warns_and_offers_autostart()
        Dim inputs As OverviewInputs = AllOn()
        inputs.AutostartOn = False
        Dim w As OverviewWarning = Card(OverviewState.Build(inputs), OverviewPart.Scheduled).Warning
        Assert.NotNull(w)
        Assert.Equal(OverviewAction.EnableAutostart, w.Action)
        ' Gone when the condition is gone.
        inputs.AutostartOn = True
        Assert.Null(Card(OverviewState.Build(inputs), OverviewPart.Scheduled).Warning)
        ' And no warning when nothing is armed.
        inputs.AutostartOn = False
        inputs.ScheduledArmed = 0
        Assert.Null(Card(OverviewState.Build(inputs), OverviewPart.Scheduled).Warning)
    End Sub

    <Fact>
    Public Sub Paused_schedule_offers_resume_first()
        Dim inputs As OverviewInputs = AllOn()
        inputs.ScheduledPaused = True
        inputs.AutostartOn = False
        Dim w As OverviewWarning = Card(OverviewState.Build(inputs), OverviewPart.Scheduled).Warning
        Assert.Equal(OverviewAction.ResumeSchedule, w.Action)
        Assert.Equal(Localization.T("Расписание приостановлено."), w.Text)
    End Sub

    <Fact>
    Public Sub Failed_or_parked_operation_names_itself_and_opens_the_journal()
        Dim ops As New List(Of ScheduledOperation)()
        Dim good As ScheduledOperation = NewOperation("Good", True)
        good.Record.LastOutcome = ScheduledRunOutcome.Ok
        Dim failed As ScheduledOperation = NewOperation("Архив фото", True)
        failed.Record.LastOutcome = ScheduledRunOutcome.Failed
        failed.Record.LastError = "access denied for " & Marker
        ops.Add(good)
        ops.Add(failed)
        Dim inputs As OverviewInputs = AllOn()
        OverviewState.ReadScheduled(ops, inputs.Now, inputs)
        Assert.Equal(2, inputs.ScheduledCount)
        Assert.Equal(2, inputs.ScheduledArmed)
        Assert.True(inputs.NextRun.HasValue)
        Dim failedCard As OverviewCard = Card(OverviewState.Build(inputs), OverviewPart.Scheduled)
        Assert.Equal(OverviewAction.ScheduledJournal, failedCard.Warning.Action)
        Assert.Contains("Архив фото", failedCard.Warning.Text)
        Assert.DoesNotContain(Marker, failedCard.Warning.Text)
        Assert.DoesNotContain(Marker, failedCard.StateLine)

        ' A definition this build cannot run (class 10) is parked: the same warning, with the recorded reason.
        Dim parked As ScheduledOperation = NewOperation("Parked", True)
        parked.Halt = ScheduledHalt.InvalidDefinition
        OverviewState.ReadScheduled(New List(Of ScheduledOperation) From {parked}, inputs.Now, inputs)
        Assert.Equal(0, inputs.ScheduledArmed)
        Dim parkedCard As OverviewCard = Card(OverviewState.Build(inputs), OverviewPart.Scheduled)
        Assert.Equal(OverviewAction.ScheduledJournal, parkedCard.Warning.Action)
        Assert.Contains(ScheduledText.DescribeDetail("invalid-definition"), parkedCard.Warning.Text)

        ' A switched-off operation is not a warning.
        Dim off As ScheduledOperation = NewOperation("Off", False)
        off.Record.LastOutcome = ScheduledRunOutcome.Failed
        OverviewState.ReadScheduled(New List(Of ScheduledOperation) From {off}, inputs.Now, inputs)
        Assert.Null(Card(OverviewState.Build(inputs), OverviewPart.Scheduled).Warning)
    End Sub

    <Fact>
    Public Sub Sftp_warnings_one_line_in_priority_order()
        Dim inputs As OverviewInputs = AllOn()
        inputs.PortVerdict = PortVerdict.Blocked
        inputs.PortBlockedLine = "blocked line"
        Assert.Equal(OverviewAction.PortRepair, Card(OverviewState.Build(inputs), OverviewPart.SftpFolders).Warning.Action)
        inputs.PortWarning = "cannot bind"
        Assert.Equal(OverviewAction.NetworkSettings, Card(OverviewState.Build(inputs), OverviewPart.SftpFolders).Warning.Action)
        inputs.Refusal = "stale worker"
        Dim refused As OverviewCard = Card(OverviewState.Build(inputs), OverviewPart.SftpFolders)
        Assert.Equal("stale worker", refused.Warning.Text)
        Assert.Equal(OverviewMark.Problem, refused.Mark)
        ' Blocked only matters while sharing runs.
        inputs = AllOn()
        inputs.SftpRunning = False
        inputs.PortVerdict = PortVerdict.Blocked
        inputs.PortBlockedLine = "blocked line"
        Assert.Null(Card(OverviewState.Build(inputs), OverviewPart.SftpFolders).Warning)
    End Sub

    <Fact>
    Public Sub Stopped_exchange_service_warns_with_server_settings()
        Dim inputs As OverviewInputs = AllOn()
        inputs.ExchangeServerKind = ExchangeRunKind.ServiceStopped
        Dim serverCard As OverviewCard = Card(OverviewState.Build(inputs), OverviewPart.ExchangeServer)
        Assert.Equal(OverviewAction.ExchangeServerSettings, serverCard.Warning.Action)
        Assert.Equal(ExchangeText.TrayItem(ExchangeRunKind.ServiceStopped), serverCard.Warning.Text)
        inputs.ExchangeServerKind = ExchangeRunKind.ServiceRunning
        Assert.Null(Card(OverviewState.Build(inputs), OverviewPart.ExchangeServer).Warning)
    End Sub

    <Fact>
    Public Sub Background_line_names_the_host_and_autostart()
        Dim inputs As OverviewInputs = AllOn()
        Assert.Contains(Localization.T("Работает в фоне: менеджер в трее"), OverviewState.Build(inputs).BackgroundLine)
        inputs.ServiceHost = True
        inputs.AutostartOn = False
        Dim line As String = OverviewState.Build(inputs).BackgroundLine
        Assert.Contains(Localization.T("Работает в фоне: служба Windows и менеджер в трее"), line)
        Assert.Contains(Localization.T("запуск при входе: выкл."), line)
    End Sub

End Class
