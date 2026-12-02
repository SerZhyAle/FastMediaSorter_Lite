Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>Facts for stages 16-A2 and 16-C: BroadcastRow, BroadcastsPageModel, BroadcastExportService,
''' BroadcastCreateRequest and BroadcastCreateFlow.</summary>
<Collection(UiLanguageCollection.Name)>
Public Class BroadcastsPageModelTests

    Private Shared Function InRussian(Of T)(work As Func(Of T)) As T
        Dim saved As String = Localization.CurrentCode
        Try
            Localization.CurrentCode = "ru"
            Return work()
        Finally
            Localization.CurrentCode = saved
        End Try
    End Function

    <Fact>
    Public Sub BroadcastRow_formats_folder_file_expired_until_revoked_and_token_prefix()
        Dim folderRow As BroadcastRow = InRussian(Function() BroadcastRow.From(New WorkerBroadcast With {
            .Id = "1", .Title = "Album", .Kind = "folder", .ItemCount = 12,
            .Token = "abcdef123456", .ExpiresAt = "2099-01-01T00:00:00Z", .Expired = False}))
        Dim fileRow As BroadcastRow = InRussian(Function() BroadcastRow.From(New WorkerBroadcast With {
            .Id = "2", .Title = "Clip", .Kind = "file", .ItemCount = 1,
            .Token = "short", .ExpiresAt = "", .Expired = False}))
        Dim expiredRow As BroadcastRow = InRussian(Function() BroadcastRow.From(New WorkerBroadcast With {
            .Id = "3", .Title = "Old", .Kind = "file", .ItemCount = 1,
            .Token = "1234567", .ExpiresAt = "2020-01-01T00:00:00Z", .Expired = True}))

        Assert.Equal("Папка (12)", folderRow.KindText)
        Assert.Equal("abcdef..", folderRow.TokenPrefix)
        Assert.Equal("Файл", fileRow.KindText)
        Assert.Equal("short", fileRow.TokenPrefix)
        Assert.Equal("До отзыва", fileRow.Expires)
        Assert.Equal("Срок истёк", expiredRow.Expires)
        Assert.Equal("123456..", expiredRow.TokenPrefix)

        ' ExpiresSort orders expired first, then dated, then until revoked.
        Assert.True(String.CompareOrdinal(expiredRow.ExpiresSort, folderRow.ExpiresSort) < 0)
        Assert.True(String.CompareOrdinal(folderRow.ExpiresSort, fileRow.ExpiresSort) < 0)
    End Sub

    <Fact>
    Public Sub SafeFileName_replaces_invalid_chars_and_handles_empty()
        Assert.Equal("a_b.spres", BroadcastExportService.SafeFileName("a:b"))
        Assert.Equal("broadcast.spres", BroadcastExportService.SafeFileName(""))
        Assert.Equal("broadcast.spres", BroadcastExportService.SafeFileName("   "))
    End Sub

    <Fact>
    Public Sub DefaultTitle_derives_folder_file_and_localized_fallback()
        Assert.Equal("Podcasts", InRussian(Function() BroadcastCreateRequest.DefaultTitle("D:\Media\Podcasts\", isFolder:=True)))
        Assert.Equal("Concert", InRussian(Function() BroadcastCreateRequest.DefaultTitle("D:\Media\Concert.mp4", isFolder:=False)))
        Assert.Equal("Трансляция", InRussian(Function() BroadcastCreateRequest.DefaultTitle("", isFolder:=False)))
    End Sub

    <Fact>
    Public Sub TakePendingCreateTarget_returns_once_and_never_while_degraded()
        Dim model As New BroadcastsPageModel()
        model.PendingCreateTarget = "D:\Media\Clip.mp4"
        model.Degraded = True
        Assert.Equal("", model.TakePendingCreateTarget())
        Assert.Equal("D:\Media\Clip.mp4", model.PendingCreateTarget)

        model.Degraded = False
        Assert.Equal("D:\Media\Clip.mp4", model.TakePendingCreateTarget())
        Assert.Equal("", model.TakePendingCreateTarget())
    End Sub

    <Fact>
    Public Async Function RefreshAsync_applies_degraded_rules_from_canned_responses() As Task
        Dim saved As String = Localization.CurrentCode
        Try
            Localization.CurrentCode = "ru"
            Dim missingStatus As New BroadcastsPageModel(getStatusAsync:=Function() Task.FromResult(Of WorkerStatus)(Nothing))
            Await missingStatus.RefreshAsync(CancellationToken.None)
            Assert.True(missingStatus.Degraded)
            Assert.Equal(BroadcastMessages.Text(BroadcastNoticeReason.Failed), missingStatus.DegradedText)

            Dim unsupportedStatus As New BroadcastsPageModel(
                getStatusAsync:=Function() Task.FromResult(New WorkerStatus With {.BroadcastSupported = False}))
            Await unsupportedStatus.RefreshAsync(CancellationToken.None)
            Assert.True(unsupportedStatus.Degraded)
            Assert.Equal(BroadcastMessages.Text(BroadcastNoticeReason.WorkerTooOld), unsupportedStatus.DegradedText)

            Dim workerTooOldList As New BroadcastsPageModel(
                getStatusAsync:=Function() Task.FromResult(New WorkerStatus With {.BroadcastSupported = True, .BroadcastEnabled = True, .BroadcastPort = 8090}),
                listAsync:=Function() Task.FromResult(New WorkerResponse With {.Ok = False, .Error = BroadcastController.UnsupportedRequestError}))
            Await workerTooOldList.RefreshAsync(CancellationToken.None)
            Assert.True(workerTooOldList.Degraded)

            Dim transientListError As New BroadcastsPageModel(
                getStatusAsync:=Function() Task.FromResult(New WorkerStatus With {.BroadcastSupported = True, .BroadcastEnabled = True, .BroadcastPort = 8090}),
                listAsync:=Function() Task.FromResult(New WorkerResponse With {.Ok = False, .Error = "timeout"}))
            Await transientListError.RefreshAsync(CancellationToken.None)
            Assert.False(transientListError.Degraded)
        Finally
            Localization.CurrentCode = saved
        End Try
    End Function

    <Fact>
    Public Sub LanOnlyDefault_returns_the_stored_LanOnlyExport_value()
        Dim saved As New ShareSettings()
        saved.Load()
        Dim original As Boolean = saved.LanOnlyExport
        Try
            saved.LanOnlyExport = True
            saved.Save()
            Assert.True(BroadcastCreateRequest.LanOnlyDefault())

            saved.LanOnlyExport = False
            saved.Save()
            Assert.False(BroadcastCreateRequest.LanOnlyDefault())
        Finally
            saved.LanOnlyExport = original
            saved.Save()
        End Try
    End Sub

End Class
