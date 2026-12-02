Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>The disk list and its words (ticket FMSWIN-0400, slice 11-G1). Every worker answer and the drive-letter
''' reconcile are fakes: no disk, pipe or hive is touched.</summary>
<Collection(UiLanguageCollection.Name)>
Public Class DiskTextTests

    <Fact>
    Public Async Function The_head_row_takes_the_first_of_six_cases_that_matches() As Task
        Dim saved As String = Localization.CurrentCode
        Try
            Localization.CurrentCode = "en"
            Dim disks As New List(Of SharedDisk)()
            Dim source As DiskListSource = SourceOf(disks)
            Await source.Load(CancellationToken.None)
            Dim supported As WorkerStatus = SupportedStatus()
            Dim unsupported As New WorkerStatus With {.DiskSharingError = "no FileDO bundle"}

            ' 1: a running command wins over everything below it.
            source.IsBusy = True
            source.LastFailure = "refused"
            AssertHead(DiskText.HeadText(unsupported, source), Localization.T("Минутку.."), "Neutral", True)
            ' 2: sharing unavailable wins over a failed command.
            source.IsBusy = False
            AssertHead(DiskText.HeadText(unsupported, source), DiskSharing.UnavailableText(unsupported), "Warning", False)
            Assert.Contains("no FileDO bundle", DiskText.HeadText(unsupported, source).Text)
            ' 3: a failed command wins over the counts.
            AssertHead(DiskText.HeadText(supported, source), "Operation incomplete: refused", "Danger", False)
            ' 4: no disk.
            source.LastFailure = ""
            AssertHead(DiskText.HeadText(supported, source), "No disks are shared yet.", "Neutral", False)
            ' 5: disks, none open - an unknown state is not open.
            disks.Add(New SharedDisk With {.ContainerId = "a", .State = "closed"})
            disks.Add(New SharedDisk With {.ContainerId = "b", .State = "OPEN"})
            AssertHead(DiskText.HeadText(supported, source), "Shared disks: 2, none open.", "Neutral", False)
            ' 6: some open.
            disks(0).State = "open"
            AssertHead(DiskText.HeadText(supported, source), "Shared disks: 2, open: 1.", "Success", False)
        Finally
            Localization.CurrentCode = saved
        End Try
    End Function

    <Fact>
    Public Sub The_mode_and_the_autostart_sentence_follow_the_record_in_every_language()
        Dim saved As String = Localization.CurrentCode
        Try
            For Each code As String In Localization.Codes
                Localization.CurrentCode = code
                Assert.Equal(Localization.T("Только чтение"), DiskText.ModeText(New SharedDisk With {.ReadOnly = True}))
                Assert.Equal(Localization.T("Чтение и запись"), DiskText.ModeText(New SharedDisk()))
                Dim armed As New SharedDisk With {.Autostart = True}
                Assert.Equal(Localization.T("Да - диск открывается вместе с сервером"), DiskText.AutostartDetail(armed, True))
                Assert.Equal(Localization.T("Нет"), DiskText.AutostartDetail(New SharedDisk(), True))
                Assert.Equal(Localization.T("Не поддерживается этой версией сервера"), DiskText.AutostartDetail(armed, False))
            Next
        Finally
            Localization.CurrentCode = saved
        End Try
    End Sub

    <Fact>
    Public Async Function The_overview_line_counts_the_shared_and_the_open_disks() As Task
        Dim saved As String = Localization.CurrentCode
        Try
            Localization.CurrentCode = "en"
            Dim source As DiskListSource = SourceOf(New List(Of SharedDisk) From {
                New SharedDisk With {.ContainerId = "a", .State = "open"},
                New SharedDisk With {.ContainerId = "b", .State = "closed"},
                New SharedDisk With {.ContainerId = "c", .State = "failed"}})
            Assert.Equal("FileDO disks: 0 shared, 0 open", DiskText.OverviewLine(source))
            Await source.Load(CancellationToken.None)
            Assert.Equal("FileDO disks: 3 shared, 1 open", DiskText.OverviewLine(source))
        Finally
            Localization.CurrentCode = saved
        End Try
    End Function

    <Fact>
    Public Sub A_manager_that_did_not_start_has_one_of_two_notices()
        Assert.Equal("", DiskText.ManagerLaunchNotice(FileDoLaunchResult.Started))
        Assert.Equal(Localization.T("Не удалось запустить менеджер дисков FileDO."), DiskText.ManagerLaunchNotice(FileDoLaunchResult.Failed))
        Assert.Equal(Localization.T("Менеджер дисков FileDO не найден на этом ПК. Установите FileDO с его сайта и повторите."),
                     DiskText.ManagerLaunchNotice(FileDoLaunchResult.NotFound))
    End Sub

    <Fact>
    Public Async Function A_read_keeps_the_rows_reconciles_them_once_and_leaves_the_command_failure() As Task
        Dim reconciled As New List(Of String)()
        Dim disks As New List(Of SharedDisk) From {New SharedDisk With {.ContainerId = "a", .State = "open"}}
        Dim source As New DiskListSource(Function() Task.FromResult(Answer(disks)),
                                         Sub(current) reconciled.AddRange(current.Select(Function(d) d.ContainerId)))
        Assert.Empty(source.Rows)
        source.LastFailure = "refused"

        Dim rows As IReadOnlyList(Of SharedDisk) = Await source.Load(CancellationToken.None)

        Assert.Same(disks(0), rows.Single())
        Assert.Same(disks(0), source.Row("a"))
        Assert.Null(source.Row("A"))
        Assert.Equal({"a"}, reconciled.ToArray())
        Assert.Equal("refused", source.LastFailure)
        Assert.False(source.IsBusy)
    End Function

    <Fact>
    Public Async Function An_ok_answer_without_the_member_is_an_empty_list() As Task
        Dim source As DiskListSource = SourceOf(Nothing)
        Assert.Empty(Await source.Load(CancellationToken.None))
    End Function

    <Fact>
    Public Async Function A_refused_or_unreadable_answer_keeps_the_rows_and_writes_nothing() As Task
        Dim reconciles As Integer
        Dim answer As WorkerResponse = DiskTextTests.Answer(New List(Of SharedDisk) From {New SharedDisk With {.ContainerId = "a"}})
        Dim source As New DiskListSource(Function() Task.FromResult(answer), Sub(current) reconciles += 1)
        Await source.Load(CancellationToken.None)

        answer = New WorkerResponse With {.Ok = False, .SchemaVersion = 2, .Error = "not allowed"}
        Dim refused As DiskOperationRefusedException = Await Assert.ThrowsAsync(Of DiskOperationRefusedException)(
            Function() source.Load(CancellationToken.None))
        Assert.Equal("not allowed", refused.Reason)

        answer = New WorkerResponse With {.Ok = True, .SchemaVersion = 1}
        Await Assert.ThrowsAsync(Of DiskListException)(Function() source.Load(CancellationToken.None))

        Assert.Equal("a", source.Rows.Single().ContainerId)
        Assert.Equal(1, reconciles)
    End Function

    <Fact>
    Public Async Function A_cancelled_read_asks_nothing_or_drops_the_answer() As Task
        Dim asked As Integer
        Dim reconciles As Integer
        Using cancel As New CancellationTokenSource()
            Dim source As New DiskListSource(Function()
                                                 asked += 1
                                                 cancel.Cancel()
                                                 Return Task.FromResult(Answer(New List(Of SharedDisk) From {New SharedDisk()}))
                                             End Function, Sub(current) reconciles += 1)
            ' Cancelled while the answer was on its way: nothing is kept or written.
            Await Assert.ThrowsAnyAsync(Of OperationCanceledException)(Function() source.Load(cancel.Token))
            ' Cancelled before the read: nothing is asked.
            Await Assert.ThrowsAnyAsync(Of OperationCanceledException)(Function() source.Load(cancel.Token))
            Assert.Empty(source.Rows)
        End Using
        Assert.Equal(1, asked)
        Assert.Equal(0, reconciles)
    End Function

    <Fact>
    Public Async Function The_rows_stay_when_the_drive_letter_reconcile_fails() As Task
        Dim source As New DiskListSource(
            Function() Task.FromResult(Answer(New List(Of SharedDisk) From {New SharedDisk With {.ContainerId = "a"}})),
            Sub(current) Throw New InvalidOperationException("alias"))
        Await Assert.ThrowsAsync(Of InvalidOperationException)(Function() source.Load(CancellationToken.None))
        Assert.Equal("a", source.Rows.Single().ContainerId)
    End Function

    Private Shared Function SourceOf(disks As List(Of SharedDisk)) As DiskListSource
        Return New DiskListSource(Function() Task.FromResult(Answer(disks)), Sub(current) Assert.NotNull(current))
    End Function

    Private Shared Function Answer(disks As List(Of SharedDisk)) As WorkerResponse
        Return New WorkerResponse With {.Ok = True, .SchemaVersion = 2, .Disks = disks}
    End Function

    Private Shared Function SupportedStatus() As WorkerStatus
        Return New WorkerStatus With {.Capabilities = New Dictionary(Of String, Boolean) From {{"disk-sharing", True}}}
    End Function

    Private Shared Sub AssertHead(head As (Text As String, Tone As String, Busy As Boolean), text As String, tone As String, busy As Boolean)
        Assert.Equal(text, head.Text)
        Assert.Equal(tone, head.Tone)
        Assert.Equal(busy, head.Busy)
    End Sub

End Class
