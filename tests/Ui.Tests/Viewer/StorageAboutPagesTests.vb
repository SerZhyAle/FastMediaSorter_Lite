Option Strict On

Imports System.IO
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports fmsl
Imports Sza.UiKit.Model
Imports Ui.Tests.Fixtures
Imports Xunit

' FMSWIN-0393 20-F2: the pages `storage` and `about` of the window `settings` (structure/v-settings-a.md sections 13, 14).
' The pages read cache folders, open addresses and build the log archive through shared seams the facts replace, so the class
' is in the collection that serialises the viewer's process state and restores every seam after each fact.
<Trait("Kind", "UiKit")>
<Collection("ViewerProcessState")>
Public NotInheritable Class StorageAboutPagesTests
    Implements IDisposable

    Private ReadOnly _locations As Func(Of CacheLocations) = StoragePage.Locations
    Private ReadOnly _openLink As Func(Of String, CommandResult) = AboutPage.OpenLink
    Private ReadOnly _build As Func(Of LogPackage.LogPackageResult) = AboutPage.BuildLogPackage
    Private ReadOnly _send As Func(Of String, LogPackagePorts, CommandResult) = AboutPage.SendLogPackage
    Private ReadOnly _reveal As Action(Of String) = AboutPage.RevealLogPackage
    Private ReadOnly _isWallpaperRunning As Func(Of Boolean) = AboutPage.IsWallpaperRunning
    Private ReadOnly _launchWallpaper As Func(Of String, Boolean) = AboutPage.LaunchWallpaper
    Private ReadOnly _defenderFolder As Func(Of String) = AboutPage.ResolveDefenderFolder
    Private ReadOnly _defenderElevated As Func(Of Boolean) = AboutPage.IsDefenderCallerElevated
    Private ReadOnly _defenderAdd As Func(Of String, Boolean, AntivirusExclusionResult) = AboutPage.AddDefenderExclusion
    Private ReadOnly _defenderRemove As Func(Of String, Boolean, AntivirusExclusionResult) = AboutPage.RemoveDefenderExclusion
    Private ReadOnly _root As String = Path.Combine(Path.GetTempPath(), "fms-0406-f2-" & Guid.NewGuid().ToString("N"))

    Public Sub New()
        Directory.CreateDirectory(_root)
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        StoragePage.Locations = _locations
        AboutPage.OpenLink = _openLink
        AboutPage.BuildLogPackage = _build
        AboutPage.SendLogPackage = _send
        AboutPage.RevealLogPackage = _reveal
        AboutPage.IsWallpaperRunning = _isWallpaperRunning
        AboutPage.LaunchWallpaper = _launchWallpaper
        AboutPage.ResolveDefenderFolder = _defenderFolder
        AboutPage.IsDefenderCallerElevated = _defenderElevated
        AboutPage.AddDefenderExclusion = _defenderAdd
        AboutPage.RemoveDefenderExclusion = _defenderRemove
        Try
            Directory.Delete(_root, recursive:=True)
        Catch ex As IOException
            ' a temp folder left behind is harmless
        End Try
    End Sub

    Private Function TempLocations() As CacheLocations
        Dim decode As String = Directory.CreateDirectory(Path.Combine(_root, "decode")).FullName
        Return New CacheLocations With {
            .DecodeDir = decode, .DecodePattern = "*.dec",
            .ThumbnailDir = Path.Combine(_root, "thumbs"), .ThumbnailPattern = "*.thumb",
            .OcrDir = Path.Combine(_root, "ocr"),
            .ArchiveRoot = Path.Combine(_root, "archive"),
            .RemoteRoot = Path.Combine(_root, "remote")}
    End Function

    Private Shared Function RowOf(page As SettingsPage, id As String) As SettingBase
        Return page.Groups.SelectMany(Function(g) g.Rows).First(Function(r) r.Id = id)
    End Function

    Private Shared Function IdsOf(page As SettingsPage, groupId As String) As String()
        Return page.Groups.First(Function(g) g.Id = groupId).Rows.Select(Function(r) r.Id).ToArray()
    End Function

    Private Shared Function Context(session As FixtureSession) As CommandContext
        Return New CommandContext(Nothing, Nothing, session)
    End Function

    Private Shared Function BuildAbout(fixture As ViewerFixture) As SettingsPage
        Return CType(AboutPage.Node(fixture.Context()).Content.Invoke(), SettingsPage)
    End Function

    ' ---- page storage --------------------------------------------------------------------------------------------

    <Fact>
    Public Sub Storage_Node_Group_And_Commands_Follow_Structure_13()
        Dim fixture As New ViewerFixture()
        Dim node As PageNode = StoragePage.Node(fixture.Context())
        Assert.Equal("storage", node.Id)
        Assert.Equal("content.disk-container", node.Glyph)
        Assert.Equal("settings.storage", node.HelpId)
        Assert.Equal(Localization.T("Кэши программы: сколько места они могут занять, сколько занимают сейчас и как их очистить."), node.Purpose)

        Dim page As SettingsPage = CType(node.Content.Invoke(), SettingsPage)
        Dim group As SettingGroup = Assert.Single(page.Groups)
        Assert.Equal("basic", group.Id)
        Assert.Equal(String.Empty, group.Caption)
        Assert.False(group.Collapsible)
        Assert.Equal(New String() {"decode_cache_limit", "thumb_cache_limit", "archive_cache_limit", "remote_cache_limit", "confirm_large_remote_download", "ocr_disk_cache", "ocr_cache_limit", "temp_folder"},
                     IdsOf(page, "basic"))
        Assert.Equal("ConfirmLargeRemoteDownload", RowOf(page, "confirm_large_remote_download").Key)
        Assert.Null(RowOf(page, "confirm_large_remote_download").Command)
        Assert.Null(StoragePage.TempFolderRefusal(""))
        Assert.Null(StoragePage.TempFolderRefusal("D:\Fast"))
        Assert.NotNull(StoragePage.TempFolderRefusal("\\server\share"))
        Assert.Equal("decode_cache_clear", RowOf(page, "decode_cache_limit").Command.Id)
        Assert.Equal("thumb_cache_clear", RowOf(page, "thumb_cache_limit").Command.Id)
        Assert.Equal("archive_cache_clear", RowOf(page, "archive_cache_limit").Command.Id)
        Assert.Equal("remote_cache_clear", RowOf(page, "remote_cache_limit").Command.Id)
        Assert.Equal("ocr_cache_clear", RowOf(page, "ocr_cache_limit").Command.Id)
        Assert.Null(RowOf(page, "ocr_disk_cache").Command)
        Dim refresh As KitCommand = Assert.Single(page.Commands)
        Assert.Equal("storage_refresh", refresh.Id)
        Assert.Equal(TimeSpan.Zero, page.RefreshEvery)
        Assert.NotNull(page.Refresh)
    End Sub

    <Fact>
    Public Async Function Storage_Refresh_Measures_And_The_Caption_Reads_Memory() As Task
        Dim where As CacheLocations = TempLocations()
        StoragePage.Locations = Function() where
        File.WriteAllBytes(Path.Combine(where.DecodeDir, "a.dec"), New Byte(1048575) {})   ' exactly 1 MB
        Dim fixture As New ViewerFixture()
        Dim sizes As New StoragePage.Sizes()
        Dim page As SettingsPage = StoragePage.Build(fixture.Context(), sizes)
        Dim decode As KitCommand = RowOf(page, "decode_cache_limit").Command
        Dim thumbs As KitCommand = RowOf(page, "thumb_cache_limit").Command

        Assert.Equal(Localization.T("Очистить"), decode.LiveCaption.Invoke())          ' not measured yet

        Await page.Refresh.Invoke(CancellationToken.None)
        Assert.Equal(Localization.TF("Очистить: {0} МБ", StorageMeasurements.Megabytes(1048576)), decode.LiveCaption.Invoke())
        Assert.True(decode.CanRun.Invoke(Nothing))
        ' an empty cache: nothing to clear, said by the reason of the disabled command (D-sto-3)
        Assert.False(thumbs.CanRun.Invoke(Nothing))
        Assert.Equal(Localization.T("Очищать нечего: кэш пуст."), thumbs.DisabledReason.Invoke(Nothing))
    End Function

    <Fact>
    Public Async Function Storage_Clear_Asks_Destructively_Clears_Tells_And_Refreshes() As Task
        Dim where As CacheLocations = TempLocations()
        StoragePage.Locations = Function() where
        Dim cached As String = Path.Combine(where.DecodeDir, "a.dec")
        File.WriteAllBytes(cached, New Byte(9) {})
        Dim fixture As New ViewerFixture()
        Dim page As SettingsPage = StoragePage.Build(fixture.Context(), New StoragePage.Sizes())
        Dim decode As KitCommand = RowOf(page, "decode_cache_limit").Command
        Dim session As New FixtureSession()

        Dim question As QuestionDialog = decode.Confirm.Invoke(Context(session))
        Assert.Equal(StorageMeasurements.ConfirmText(StorageMeasurements.DecodeId), question.Message)
        Assert.Contains(question.Answers, Function(a) a.Role = AnswerRole.Destructive)

        Await decode.Run.Invoke(Context(session))
        Assert.False(File.Exists(cached))
        Assert.Equal((StorageMeasurements.DoneText(StorageMeasurements.DecodeId), Tone.Ok), session.Notices.Single())
        Assert.Equal(1, session.RefreshCount)
    End Function

    <Fact>
    Public Async Function Storage_Clear_Reports_Retained_Active_Sessions_With_Warning_Tone() As Task
        Dim where As CacheLocations = TempLocations()
        Directory.CreateDirectory(where.ArchiveRoot)
        Dim live As String = Path.Combine(where.ArchiveRoot, "111-live")
        Dim stale As String = Path.Combine(where.ArchiveRoot, "222-stale")
        For Each dir As String In New String() {live, stale}
            Directory.CreateDirectory(dir)
            File.WriteAllBytes(Path.Combine(dir, "x.bin"), New Byte(4) {})
            Directory.SetLastWriteTimeUtc(dir, Date.UtcNow.AddHours(-48))
        Next
        where.IsLiveProcess = Function(pid As Integer) pid = 111
        StoragePage.Locations = Function() where

        Dim fixture As New ViewerFixture()
        Dim page As SettingsPage = StoragePage.Build(fixture.Context(), New StoragePage.Sizes())
        Dim session As New FixtureSession()

        Await RowOf(page, "archive_cache_limit").Command.Run.Invoke(Context(session))
        Assert.True(Directory.Exists(live))
        Assert.False(Directory.Exists(stale))
        Dim notice = session.Notices.Single()
        Assert.Equal(Tone.Warning, notice.Tone)
        Assert.NotEqual(StorageMeasurements.DoneText(StorageMeasurements.ArchiveId), notice.Text)
        Assert.Equal(StorageMeasurements.OutcomeText(StorageMeasurements.ArchiveId, New CacheCleanupResult(1, 1, Nothing)), notice.Text)
        Assert.Equal(1, session.RefreshCount)
    End Function

    <Fact>
    Public Async Function Storage_Clear_Continues_Past_Locked_File_And_Reports_Partial_Cleanup() As Task
        Dim where As CacheLocations = TempLocations()
        StoragePage.Locations = Function() where
        Dim locked As String = Path.Combine(where.DecodeDir, "a-locked.dec")
        Dim free As String = Path.Combine(where.DecodeDir, "b-free.dec")
        File.WriteAllBytes(locked, New Byte(9) {})
        File.WriteAllBytes(free, New Byte(9) {})

        Dim fixture As New ViewerFixture()
        Dim page As SettingsPage = StoragePage.Build(fixture.Context(), New StoragePage.Sizes())
        Dim session As New FixtureSession()

        Using held As New FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.Read)
            Await RowOf(page, "decode_cache_limit").Command.Run.Invoke(Context(session))
        End Using

        Assert.False(File.Exists(free))
        Assert.True(File.Exists(locked))
        Dim notice = session.Notices.Single()
        Assert.Equal(Tone.Warning, notice.Tone)
        Assert.NotEqual(StorageMeasurements.DoneText(StorageMeasurements.DecodeId), notice.Text)
        Assert.Equal(1, session.RefreshCount)
    End Function

    <Fact>
    Public Async Function Storage_Clear_Reports_Total_Failure_With_Danger_Tone() As Task
        Dim where As CacheLocations = TempLocations()
        StoragePage.Locations = Function() where
        Dim locked As String = Path.Combine(where.DecodeDir, "only-locked.dec")
        File.WriteAllBytes(locked, New Byte(9) {})

        Dim fixture As New ViewerFixture()
        Dim page As SettingsPage = StoragePage.Build(fixture.Context(), New StoragePage.Sizes())
        Dim session As New FixtureSession()

        Using held As New FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.Read)
            Await RowOf(page, "decode_cache_limit").Command.Run.Invoke(Context(session))
        End Using

        Assert.True(File.Exists(locked))
        Dim notice = session.Notices.Single()
        Assert.Equal(Tone.Danger, notice.Tone)
        Assert.Equal(1, session.RefreshCount)
    End Function

    <Fact>
    Public Async Function Storage_Ocr_Clear_Goes_Through_The_Two_Host_Members() As Task
        Dim where As CacheLocations = TempLocations()
        StoragePage.Locations = Function() where
        Dim fixture As New ViewerFixture()
        Dim page As SettingsPage = StoragePage.Build(fixture.Context(), New StoragePage.Sizes())
        Await RowOf(page, "ocr_cache_limit").Command.Run.Invoke(Context(New FixtureSession()))
        Assert.Equal(New String() {"ClearOcrDiskCache", "ClearOcrMemoryCache"}, fixture.SettingsHost.Calls.ToArray())
    End Function

    <Fact>
    Public Sub Storage_Ocr_Limit_Reads_And_Writes_The_Pair()
        Dim fixture As New ViewerFixture()
        Dim page As SettingsPage = StoragePage.Build(fixture.Context(), New StoragePage.Sizes())
        Dim limit As NumberSetting = DirectCast(RowOf(page, "ocr_cache_limit"), NumberSetting)
        Dim settings As OcrTranslateSettings = fixture.SettingsHost.OcrSettings

        Assert.Equal(250, limit.Read.Invoke())                              ' DiskCache on, 250 MB stored

        limit.Write.Invoke(0)                                                ' 0 turns the disk cache off, the MB stay
        Assert.False(settings.DiskCache)
        Assert.Equal(250, fixture.Preferences.OcrDiskCacheMaxMb)
        Assert.Equal(0, limit.Read.Invoke())

        limit.Write.Invoke(-1)                                               ' -1 = no limit, stored as 0
        Assert.True(settings.DiskCache)
        Assert.Equal(0, fixture.Preferences.OcrDiskCacheMaxMb)
        Assert.Equal(-1, limit.Read.Invoke())
        Assert.Contains("MarkSettingsDirty", fixture.SettingsHost.Calls)
        Assert.Contains("OnOcrSettingsEdited:False,False", fixture.SettingsHost.Calls)

        DirectCast(RowOf(page, "ocr_disk_cache"), BoolSetting).Write.Invoke(False)
        Assert.False(settings.DiskCache)
    End Sub

    <Fact>
    Public Sub Storage_Limit_Writes_Apply_The_Preferences()
        Dim fixture As New ViewerFixture()
        Dim page As SettingsPage = StoragePage.Build(fixture.Context(), New StoragePage.Sizes())
        Dim archive As NumberSetting = DirectCast(RowOf(page, "archive_cache_limit"), NumberSetting)
        Assert.Equal(ModernViewerPreferences.ArchiveCacheMaxMbMin, archive.Minimum)
        Assert.Equal(ModernViewerPreferences.ArchiveCacheMaxMbMax, archive.Maximum)
        archive.Write.Invoke(4096)
        Assert.Equal(4096, fixture.Preferences.ArchiveCacheMaxMb)
        Assert.Equal(1, fixture.AppliedCount)
    End Sub

    ' ---- page about ----------------------------------------------------------------------------------------------

    <Fact>
    Public Sub About_Node_Groups_And_Rows_Follow_Structure_14()
        Dim fixture As New ViewerFixture()
        Dim node As PageNode = AboutPage.Node(fixture.Context())
        Assert.Equal("about", node.Id)
        Assert.Equal("app.info", node.Glyph)
        Assert.Equal("settings.about", node.HelpId)
        Dim page As SettingsPage = CType(node.Content.Invoke(), SettingsPage)
        Assert.Null(page.Refresh)                                            ' rule 3.4: building the page contacts nothing
        Assert.Equal(New String() {"basic", "support", "links", "related"}, page.Groups.Select(Function(g) g.Id).ToArray())
        Assert.Equal(New String() {"about_name", "about_intro", "about_version", "about_author", "about_updates", "about_wallpaper"}, IdsOf(page, "basic"))
        ' ABOUT-PAGE 1.1 rule 3: the name and the address are text of the row itself, and the block holds nothing else.
        Assert.Equal(AboutAuthor.Line, Localization.PlainValue(RowOf(page, "about_author").Description))
        Assert.Equal("https://sza.od.ua", AboutLinks.Address("about_author"))
        Assert.Equal(New String() {"support_send_logs", "project_help", "project_trust", "support_defender_exclusion", "project_email"}, IdsOf(page, "support"))
        Assert.Equal(New String() {"project_site", "project_github", "project_releases", "project_privacy", "project_license", "project_notices"}, IdsOf(page, "links"))
        Assert.Equal(New String() {"doc_html_intro", "doc_html_site", "related_android", "related_portal"}, IdsOf(page, "related"))
        Assert.False(page.Groups.First(Function(g) g.Id = "related").InitiallyOpen)
        Assert.Equal(ProductNames.Full, DirectCast(RowOf(page, "about_name"), InfoSetting).Value.Invoke())
        Assert.Equal(AboutPage.RunningVersion(), DirectCast(RowOf(page, "about_version"), InfoSetting).Value.Invoke())
        ' every row that opens something is an ActionSetting with ONE command of its own id; the Defender row has two
        Assert.Equal(New String() {"support_defender_exclusion", "support_defender_exclusion_remove"},
                     DirectCast(RowOf(page, "support_defender_exclusion"), ActionSetting).Commands.Select(Function(c) c.Id).ToArray())
        For Each row As ActionSetting In page.Groups.SelectMany(Function(g) g.Rows).OfType(Of ActionSetting)().
            Where(Function(r) r.Id <> "support_defender_exclusion")
            Dim command As KitCommand = Assert.Single(row.Commands)
            Assert.Equal(row.Id, command.Id)
        Next
    End Sub

    <Fact>
    Public Sub About_Holds_The_Inventory_Of_AboutItems()
        Dim page As SettingsPage = BuildAbout(New ViewerFixture())
        Dim ids = page.Groups.Select(Function(g) g.Id).Concat(page.Groups.SelectMany(Function(g) g.Rows).Select(Function(r) r.Id)).ToList()
        For Each item As String In AboutItems.Required
            Dim id As String = AboutItems.ViewerRow(item)
            Assert.True(ids.Contains(id), item & " -> " & id)
        Next
    End Sub

    <Theory>
    <InlineData(0, False)>
    <InlineData(1, True)>
    Public Async Function About_Defender_Command_Calls_Its_Engine_Action(index As Integer, remove As Boolean) As Task
        Dim calls As New List(Of String)()
        AboutPage.ResolveDefenderFolder = Function() "C:\Apps\Fms"
        AboutPage.IsDefenderCallerElevated = Function() True
        AboutPage.AddDefenderExclusion = Function(folder, elevated)
                                             calls.Add("add|" & folder & "|" & elevated.ToString())
                                             Return New AntivirusExclusionResult(AntivirusExclusionOutcome.Done,
                                                 AntivirusExclusionState.Excluded, AntivirusExclusionTargets.Empty)
                                         End Function
        AboutPage.RemoveDefenderExclusion = Function(folder, elevated)
                                                calls.Add("remove|" & folder & "|" & elevated.ToString())
                                                Return New AntivirusExclusionResult(AntivirusExclusionOutcome.Done,
                                                    AntivirusExclusionState.NotExcluded, AntivirusExclusionTargets.Empty)
                                            End Function
        Dim page As SettingsPage = BuildAbout(New ViewerFixture())
        Dim session As New FixtureSession()
        Await DirectCast(RowOf(page, "support_defender_exclusion"), ActionSetting).Commands(index).Run.Invoke(Context(session))
        Assert.Equal(New String() {If(remove, "remove", "add") & "|C:\Apps\Fms|True"}, calls.ToArray())
        Assert.Equal((AboutPage.DefenderExclusionAnswer(AntivirusExclusionOutcome.Done, remove).Text, Tone.Ok), session.Notices.Single())
    End Function

    <Fact>
    Public Sub About_Defender_Gives_Every_Outcome_Its_Own_Sentence()
        For Each remove As Boolean In New Boolean() {False, True}
            Dim texts As New List(Of String)()
            For Each outcome As AntivirusExclusionOutcome In [Enum].GetValues(Of AntivirusExclusionOutcome)()
                Dim answer As CommandResult = AboutPage.DefenderExclusionAnswer(outcome, remove)
                Assert.Equal(If(outcome = AntivirusExclusionOutcome.Done, CommandResult.ToneOk, CommandResult.ToneWarning), answer.Tone)
                texts.Add(answer.Text)
            Next
            Assert.Equal(texts.Count, texts.Distinct().Count())
        Next
    End Sub

    <Fact>
    Public Sub About_Defender_Question_Lists_Paths_And_Processes()
        Dim targets As New AntivirusExclusionTargets(New String() {"C:\Apps\Fms\a.dll"}, New String() {"C:\Apps\Fms\a.exe"})
        For Each remove As Boolean In New Boolean() {False, True}
            Dim message As String = Localization.PlainValue(AboutPage.DefenderExclusionQuestion(targets, remove).Message)
            Assert.Contains("C:\Apps\Fms\a.dll", message)
            Assert.Contains("C:\Apps\Fms\a.exe", message)
        Next
    End Sub

    <Fact>
    Public Async Function About_Link_Opens_The_Address_And_Tells_A_Failure() As Task
        Dim opened As New List(Of String)()
        AboutPage.OpenLink = Function(address)
                                 opened.Add(address)
                                 Return CommandResult.Warning("failed: " & address)
                             End Function
        Dim page As SettingsPage = BuildAbout(New ViewerFixture())
        Dim session As New FixtureSession()
        Await DirectCast(RowOf(page, "project_github"), ActionSetting).Commands(0).Run.Invoke(Context(session))
        Assert.Equal(New String() {AboutLinks.Address("project_github")}, opened.ToArray())
        Assert.Equal(Tone.Warning, session.Notices.Single().Tone)
    End Function

    <Fact>
    Public Async Function About_Wallpaper_Launches_Install_Or_Settings_And_Notifies() As Task
        Dim launched As New List(Of String)()
        Dim active As Boolean = False
        Dim result As Boolean = True
        Dim fail As Exception = Nothing
        AboutPage.IsWallpaperRunning = Function() active
        AboutPage.LaunchWallpaper = Function(flag)
                                        launched.Add(flag)
                                        If fail IsNot Nothing Then Throw fail
                                        Return result
                                    End Function
        Dim page As SettingsPage = BuildAbout(New ViewerFixture())
        Assert.Empty(launched)

        Dim cmd As KitCommand = DirectCast(RowOf(page, "about_wallpaper"), ActionSetting).Commands(0)
        Dim session As New FixtureSession()

        Await cmd.Run.Invoke(Context(session))
        Assert.Equal(New String() {WallpaperCli.FlagInstall}, launched.ToArray())
        Assert.Equal(Tone.Ok, session.Notices.Last().Tone)

        active = True
        Await cmd.Run.Invoke(Context(session))
        Assert.Equal(New String() {WallpaperCli.FlagInstall, WallpaperCli.FlagSettings}, launched.ToArray())
        Assert.Equal(Tone.Ok, session.Notices.Last().Tone)

        result = False
        Await cmd.Run.Invoke(Context(session))
        Assert.Equal(Tone.Warning, session.Notices.Last().Tone)

        fail = New InvalidOperationException("blocked")
        Await cmd.Run.Invoke(Context(session))
        Assert.Equal(Tone.Warning, session.Notices.Last().Tone)
    End Function

    Private Function FakePackage(Optional overSize As Boolean = False) As LogPackage.LogPackageResult
        Dim zip As String = Path.Combine(_root, "logs.zip")
        File.WriteAllBytes(zip, New Byte(9) {})
        Return New LogPackage.LogPackageResult With {
            .Path = zip, .SizeBytes = 10, .Entries = New List(Of String) From {"app.log"}, .OverSizeLimit = overSize}
    End Function

    <Fact>
    Public Async Function About_SendLogs_Open_Then_Send_Hands_The_Archive_Over() As Task
        Dim package As LogPackage.LogPackageResult = FakePackage()
        AboutPage.BuildLogPackage = Function() package
        Dim revealed As New List(Of String)()
        AboutPage.RevealLogPackage = Sub(p) revealed.Add(p)
        Dim sent As New List(Of String)()
        AboutPage.SendLogPackage = Function(p, ports)
                                       sent.Add(p & "|" & ports.Version)
                                       Return CommandResult.Neutral("handed")
                                   End Function
        Dim fixture As New ViewerFixture()
        Dim session As New FixtureSession()
        session.QueueOutcome("open")
        session.QueueOutcome("send")

        Await AboutPage.SendLogs(fixture.Context(), Context(session))

        Assert.Equal(2, session.Dialogs.Count)
        Assert.Equal(New String() {package.Path}, revealed.ToArray())
        Assert.Equal(New String() {package.Path & "|0.0.0.0-fake"}, sent.ToArray())
        Assert.Equal("handed", session.Notices.Single().Text)
        Assert.True(File.Exists(package.Path))                            ' a handed archive is the mail client's now
    End Function

    <Fact>
    Public Async Function About_SendLogs_Cancel_Deletes_The_Archive() As Task
        Dim package As LogPackage.LogPackageResult = FakePackage()
        AboutPage.BuildLogPackage = Function() package
        AboutPage.SendLogPackage = Function(p, ports)
                                       Throw New InvalidOperationException("must not send")
                                   End Function
        Dim session As New FixtureSession()                                  ' no queued answer = cancel
        Await AboutPage.SendLogs(New ViewerFixture().Context(), Context(session))
        Assert.False(File.Exists(package.Path))
        Assert.Empty(session.Notices)
    End Function

    <Fact>
    Public Sub About_SendLogs_Over_The_Ceiling_Disables_Send_And_Defaults_Open()
        Dim question As QuestionDialog = AboutPage.ConsentQuestion(FakePackage(overSize:=True))
        Dim sendAns = question.Answers.Single(Function(a) a.Id = "send")
        Assert.False(sendAns.Enabled)
        Dim openAns = question.Answers.Single(Function(a) a.Id = "open")
        Assert.True(openAns.IsDefault)
        Assert.NotNull(openAns.OnPress)
        Assert.Equal(New String() {"app.log"}, question.Details.Invoke().ToArray())
    End Sub

    <Fact>
    Public Async Function About_SendLogs_Build_Failure_Is_Told() As Task
        AboutPage.BuildLogPackage = Function() New LogPackage.LogPackageResult With {.Path = "", .Failure = New IOException("disk")}
        Dim session As New FixtureSession()
        Await AboutPage.SendLogs(New ViewerFixture().Context(), Context(session))
        Assert.Empty(session.Dialogs)
        Assert.Equal(Tone.Warning, session.Notices.Single().Tone)
    End Function

    ' ---- the tree --------------------------------------------------------------------------------------------------

    <Fact>
    Public Sub Tree_Program_Section_Lists_Storage_Then_About()
        Dim fixture As New ViewerFixture()
        Dim tree As NavTree = SettingsWindow.Spec(fixture.Context()).Tree.Invoke()
        Dim program As NavSection = tree.Sections.First(Function(s) s.Id = "program")
        Assert.Equal(New String() {"hotkeys", "gestures", "storage", "companion-programs", "about"}, program.Entries.Select(Function(e) e.Id).ToArray())
    End Sub
End Class
