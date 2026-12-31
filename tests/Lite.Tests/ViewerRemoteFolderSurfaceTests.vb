#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Runtime.ExceptionServices
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports Xunit

''' <summary>
''' Unit tests for the viewer remote folder surface (FMSWIN-1503):
''' folders-only remote folder never reports "empty", clickable subfolder layout/model,
''' mixed folder held-state, truly empty folder, refused subfolder handling,
''' Up navigation, bounded include-subfolders toggle, and non-reentrant button wiring.
''' </summary>
<Collection("LocalizationState")>
Public Class ViewerRemoteFolderSurfaceTests

    Private Shared Sub OnStaThread(test As Action)
        Dim failure As Exception = Nothing
        Dim thread As New Thread(
            Sub()
                Try
                    test()
                Catch ex As Exception
                    failure = ex
                End Try
            End Sub)
        thread.SetApartmentState(ApartmentState.STA)
        thread.IsBackground = True
        thread.Start()
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "Remote folder surface test did not finish.")
        If failure IsNot Nothing Then ExceptionDispatchInfo.Capture(failure).Throw()
    End Sub

    Private Shared Function NewDescriptor(Optional rootPath As String = "/media",
                                          Optional kind As ResourceKind = ResourceKind.Sftp,
                                          Optional deviceName As String = "SZAMEDIA",
                                          Optional displayName As String = "sz840gb") As ResourceDescriptor
        Return New ResourceDescriptor With {
            .Id = "res-1",
            .DisplayName = displayName,
            .Kind = kind,
            .Host = "192.0.2.10",
            .Port = 22,
            .UserName = "user",
            .RootPath = rootPath,
            .Origin = ResourceOrigin.Exchange,
            .ExchangeEntryId = "entry-1",
            .ExchangeDeviceId = "dev-1",
            .ExchangeResourceId = "r-1",
            .ExchangeDeviceName = deviceName
        }
    End Function

    Private Shared Function FolderEntry(name As String, fullPath As String) As ResourceEntry
        Return New ResourceEntry With {
            .Name = name,
            .FullPath = fullPath,
            .IsDirectory = True
        }
    End Function

    Private Shared Function FileEntry(name As String, fullPath As String, Optional size As Long = 100) As ResourceEntry
        Return New ResourceEntry With {
            .Name = name,
            .FullPath = fullPath,
            .IsDirectory = False,
            .Length = size
        }
    End Function

    Private NotInheritable Class FakeRemoteDirectoryProvider
        Implements IFileSystemProvider
        Implements IManagerDirectoryProvider

        Private ReadOnly _kind As ResourceKind
        Private ReadOnly _listings As New Dictionary(Of String, DirectoryListing)(StringComparer.Ordinal)

        Friend Sub New(kind As ResourceKind)
            _kind = kind
        End Sub

        Friend Sub SetListing(path As String, listing As DirectoryListing)
            _listings(path) = listing
        End Sub

        Public ReadOnly Property Kind As ResourceKind Implements IFileSystemProvider.Kind
            Get
                Return _kind
            End Get
        End Property

        Public ReadOnly Property Capabilities As ProviderCapabilities Implements IFileSystemProvider.Capabilities
            Get
                Return New ProviderCapabilities(canWrite:=False, canDelete:=False, canRename:=False,
                                                canCreateFolder:=False, needsMaterialisation:=True)
            End Get
        End Property

        Public Function ListEntries(remoteDir As String, ct As CancellationToken) As IReadOnlyList(Of ResourceEntry) Implements IFileSystemProvider.ListEntries
            Dim listing As DirectoryListing = ListChildren(remoteDir, ct)
            If listing.Outcome <> DirectoryOutcome.Listed Then
                Throw New ResourceFailureException(If(listing.Failure, New ResourceFailure(ResourceFailureKind.SftpStatus, 3, "permission denied")))
            End If
            Return listing.Entries
        End Function

        Public Function TryStat(path As String, ByRef entry As ResourceEntry) As Boolean Implements IFileSystemProvider.TryStat
            entry = Nothing
            Return False
        End Function

        Public Sub Download(remotePath As String, localPath As String, progress As IProgress(Of Long), ct As CancellationToken) Implements IFileSystemProvider.Download
        End Sub

        Public Sub Upload(localPath As String, remotePath As String, progress As IProgress(Of Long), ct As CancellationToken) Implements IFileSystemProvider.Upload
        End Sub

        Public Sub DeleteFile(remotePath As String) Implements IFileSystemProvider.DeleteFile
        End Sub

        Public Sub Rename(remotePath As String, newRemotePath As String) Implements IFileSystemProvider.Rename
        End Sub

        Public Sub CreateDirectory(remotePath As String) Implements IFileSystemProvider.CreateDirectory
        End Sub

        Public Function ListChildren(remoteDir As String, ct As CancellationToken) As DirectoryListing Implements IManagerDirectoryProvider.ListChildren
            ct.ThrowIfCancellationRequested()
            Dim found As DirectoryListing = Nothing
            If _listings.TryGetValue(remoteDir, found) Then Return found
            Return DirectoryListing.Missing()
        End Function

        Public Function StatEntry(path As String) As StatResult Implements IManagerDirectoryProvider.StatEntry
            Return StatResult.Missing()
        End Function

        Public Function IsWithinRoot(rootPath As String, path As String) As Boolean Implements IManagerDirectoryProvider.IsWithinRoot
            Return RemotePeerBrowserModel.Contains(_kind, rootPath, path)
        End Function

        Public Function PathsEqual(a As String, b As String) As Boolean Implements IManagerDirectoryProvider.PathsEqual
            Return RemotePeerBrowserModel.PathsEqual(_kind, a, b)
        End Function

        Public Function ParentOf(path As String) As String Implements IManagerDirectoryProvider.ParentOf
            Return RemotePeerBrowserModel.ParentOf(_kind, path)
        End Function

        Public Function RemoveEmptyDirectory(rootPath As String, path As String) As DirectoryRemoval Implements IManagerDirectoryProvider.RemoveEmptyDirectory
            Return DirectoryRemoval.Refused
        End Function
    End Class

    <Fact>
    Public Sub Folders_only_remote_folder_never_reports_empty_and_shows_breadcrumb()
        Localization.CurrentCode = "ru"
        Dim provider As New FakeRemoteDirectoryProvider(ResourceKind.Sftp)
        Dim subdirs As New List(Of ResourceEntry)()
        For i As Integer = 1 To 35
            Dim folderName As String = "Folder_" & i.ToString("00")
            subdirs.Add(FolderEntry(folderName, "/media/" & folderName))
        Next
        provider.SetListing("/media", DirectoryListing.Listed(subdirs))

        Using session As New ResourceSession(NewDescriptor("/media"), provider, "", 1024L * 1024L)
            session.LoadListing("/media", includeSubfolders:=False, CancellationToken.None)
            Assert.Empty(session.Entries)
            Assert.Equal(35, session.Subdirectories.Count)

            Dim rootModel As RemoteFolderSurfaceModel = RemoteFolderSurfaceRules.BuildModel(session, fileCount:=0, isHeld:=True)
            Assert.True(rootModel.IsRemote)
            Assert.Equal(RemoteFolderContentKind.FoldersOnly, rootModel.ContentKind)
            Assert.Equal("SZAMEDIA > sz840gb", rootModel.Breadcrumb)
            Assert.False(rootModel.CanGoUp)
            Assert.True(rootModel.ShowIncludeSubfoldersAction)

            Dim lines As String() = RemoteFolderSurfaceRules.SurfaceLines(rootModel, EmptyFolderHiddenSummary.Empty)
            Assert.Contains("SZAMEDIA > sz840gb", lines(0))
            Assert.DoesNotContain(lines, Function(l) l.Contains(Localization.T("Папка пустая"), StringComparison.Ordinal))
            Assert.Contains(lines, Function(l) l.Contains("35", StringComparison.Ordinal))

            Dim status As String = EmptyStateRules.StatusText(EmptyFolderHiddenSummary.Empty, session.Subdirectories.Count)
            Assert.Equal(Localization.TF("Подпапок: {0}", 35), status)
            Assert.DoesNotContain(Localization.T("Нет файлов в папке"), status)
        End Using
    End Sub

    <Fact>
    Public Sub Subfolder_layout_bounds_thirty_five_folders_with_scroll_and_fits_three_without_scroll()
        Dim area As New Rectangle(24, 24, 960, 480)
        Dim actions As New List(Of Size) From {New Size(110, 44), New Size(200, 44)}

        Dim photoLayout As RemoteFolderSurfaceLayout.Result = RemoteFolderSurfaceLayout.Arrange(
            area, textHeight:=72, actionButtonSizes:=actions, subfolderCount:=35,
            textToActionsGap:=16, actionsToFoldersGap:=16, buttonGap:=12,
            tileMinWidth:=150, tileMaxWidth:=280, tileHeight:=40,
            panelMaxWidth:=860, scrollbarWidth:=17, rtl:=False)
        Assert.True(photoLayout.NeedsScroll)
        Assert.True(photoLayout.SubfolderPanelBounds.Bottom <= area.Bottom)
        Assert.Equal(photoLayout.TextTop + 72 + 16, photoLayout.ActionButtonBounds(0).Top)
        Assert.Equal(photoLayout.ActionButtonBounds(0).Bottom + 16, photoLayout.SubfolderPanelBounds.Top)
        Assert.True(photoLayout.TextTop >= area.Top)

        Dim smallLayout As RemoteFolderSurfaceLayout.Result = RemoteFolderSurfaceLayout.Arrange(
            area, textHeight:=72, actionButtonSizes:=actions, subfolderCount:=3,
            textToActionsGap:=16, actionsToFoldersGap:=16, buttonGap:=12,
            tileMinWidth:=150, tileMaxWidth:=280, tileHeight:=40,
            panelMaxWidth:=860, scrollbarWidth:=17, rtl:=False)
        Assert.False(smallLayout.NeedsScroll)
        Assert.Equal(3, smallLayout.Columns)
        Assert.Equal(smallLayout.TextTop + 72 + 16, smallLayout.ActionButtonBounds(0).Top)
        Assert.Equal(smallLayout.ActionButtonBounds(0).Bottom + 16, smallLayout.SubfolderPanelBounds.Top)

        Dim rtlLayout As RemoteFolderSurfaceLayout.Result = RemoteFolderSurfaceLayout.Arrange(
            area, textHeight:=72, actionButtonSizes:=actions, subfolderCount:=3,
            textToActionsGap:=16, actionsToFoldersGap:=16, buttonGap:=12,
            tileMinWidth:=150, tileMaxWidth:=280, tileHeight:=40,
            panelMaxWidth:=860, scrollbarWidth:=17, rtl:=True)
        Assert.True(rtlLayout.ActionButtonBounds(0).Left > rtlLayout.ActionButtonBounds(1).Left)

        Dim narrowArea As New Rectangle(12, 12, 220, 400)
        Dim narrowLayout As RemoteFolderSurfaceLayout.Result = RemoteFolderSurfaceLayout.Arrange(
            narrowArea, textHeight:=80, actionButtonSizes:=actions, subfolderCount:=5,
            textToActionsGap:=16, actionsToFoldersGap:=16, buttonGap:=12,
            tileMinWidth:=150, tileMaxWidth:=280, tileHeight:=40,
            panelMaxWidth:=860, scrollbarWidth:=17, rtl:=False)
        Assert.Equal(1, narrowLayout.Columns)
        Assert.True(narrowLayout.SubfolderPanelBounds.Right <= narrowArea.Right)
        Assert.True(narrowLayout.SubfolderPanelBounds.Bottom <= narrowArea.Bottom)
    End Sub

    <Fact>
    Public Sub Mixed_held_remote_folder_shows_breadcrumb_file_count_hint_and_subfolders()
        Localization.CurrentCode = "ru"
        Dim provider As New FakeRemoteDirectoryProvider(ResourceKind.Sftp)
        provider.SetListing("/media", DirectoryListing.Listed(New ResourceEntry() {
            FileEntry("a.jpg", "/media/a.jpg"),
            FileEntry("b.jpg", "/media/b.jpg"),
            FolderEntry("Films", "/media/Films"),
            FolderEntry("Music", "/media/Music")
        }))

        Using session As New ResourceSession(NewDescriptor("/media"), provider, "", 1024L * 1024L)
            session.LoadListing("/media", includeSubfolders:=False, CancellationToken.None)
            Dim model As RemoteFolderSurfaceModel = RemoteFolderSurfaceRules.BuildModel(session, session.Entries.Count, isHeld:=True)
            Assert.Equal(RemoteFolderContentKind.Mixed, model.ContentKind)
            Assert.Equal(2, model.FileCount)
            Assert.Equal(2, model.Subfolders.Count)

            Dim lines As String() = RemoteFolderSurfaceRules.SurfaceLines(model, EmptyFolderHiddenSummary.Empty)
            Assert.Contains("SZAMEDIA > sz840gb", lines(0))
            Assert.Contains(Localization.TF("Файлов: {0}", 2), lines)
            Assert.Contains(Localization.T("Щёлкните здесь или нажмите пробел, чтобы показать первый файл"), lines)
            Assert.Contains(Localization.TF("Подпапок: {0}. Выберите папку ниже, чтобы открыть её.", 2), lines)
        End Using
    End Sub

    <Fact>
    Public Sub Truly_empty_remote_folder_shows_empty_text_and_allows_up_only_below_root()
        Localization.CurrentCode = "ru"
        Dim provider As New FakeRemoteDirectoryProvider(ResourceKind.Sftp)
        provider.SetListing("/media", DirectoryListing.Listed(Array.Empty(Of ResourceEntry)()))
        provider.SetListing("/media/EmptySub", DirectoryListing.Listed(Array.Empty(Of ResourceEntry)()))

        Using session As New ResourceSession(NewDescriptor("/media"), provider, "", 1024L * 1024L)
            session.LoadListing("/media", includeSubfolders:=False, CancellationToken.None)
            Dim rootModel As RemoteFolderSurfaceModel = RemoteFolderSurfaceRules.BuildModel(session, 0, isHeld:=False)
            Assert.Equal(RemoteFolderContentKind.Empty, rootModel.ContentKind)
            Assert.False(rootModel.CanGoUp)
            Dim rootLines As String() = RemoteFolderSurfaceRules.SurfaceLines(rootModel, EmptyFolderHiddenSummary.Empty)
            Assert.Contains(rootLines, Function(l) l.Contains(Localization.T("Папка пустая"), StringComparison.Ordinal))

            session.LoadListing("/media/EmptySub", includeSubfolders:=False, CancellationToken.None)
            Dim subModel As RemoteFolderSurfaceModel = RemoteFolderSurfaceRules.BuildModel(session, 0, isHeld:=False)
            Assert.Equal(RemoteFolderContentKind.Empty, subModel.ContentKind)
            Assert.True(subModel.CanGoUp)
            Assert.Equal("/media", subModel.ParentPath)
            Assert.Equal("SZAMEDIA > sz840gb > EmptySub", subModel.Breadcrumb)
            Dim subLines As String() = RemoteFolderSurfaceRules.SurfaceLines(subModel, EmptyFolderHiddenSummary.Empty)
            Assert.Contains(subLines, Function(l) l.Contains(Localization.T("Папка пустая"), StringComparison.Ordinal))
        End Using
    End Sub

    <Fact>
    Public Sub Refused_subfolder_keeps_current_session_state_intact_and_formats_refusal()
        Localization.CurrentCode = "ru"
        Dim provider As New FakeRemoteDirectoryProvider(ResourceKind.Sftp)
        provider.SetListing("/media", DirectoryListing.Listed(New ResourceEntry() {
            FileEntry("cover.jpg", "/media/cover.jpg"),
            FolderEntry("Private", "/media/Private")
        }))
        provider.SetListing("/media/Private", DirectoryListing.Denied())

        Using session As New ResourceSession(NewDescriptor("/media"), provider, "", 1024L * 1024L)
            session.LoadListing("/media", includeSubfolders:=False, CancellationToken.None)
            Dim ex As ResourceFailureException = Assert.Throws(Of ResourceFailureException)(
                Sub() session.LoadListing("/media/Private", includeSubfolders:=False, CancellationToken.None))

            Assert.Equal("/media", session.CurrentDirectory)
            Assert.Single(session.Entries)
            Assert.Equal("cover.jpg", session.Entries(0).Name)
            Assert.Single(session.Subdirectories)
            Assert.Equal("Private", session.Subdirectories(0).Name)
            Assert.False(session.IncludedSubfolders)

            Dim msg As String = RemoteFolderSurfaceRules.NavigationFailureText("Private", ex.Failure)
            Assert.Contains("Private", msg)
            Assert.Contains(ResourceMessages.ForFailure(ex.Failure), msg)
        End Using
    End Sub

    <Fact>
    Public Sub In_session_subfolder_and_up_navigation_updates_locator_and_last_place_store()
        Dim provider As New FakeRemoteDirectoryProvider(ResourceKind.Sftp)
        provider.SetListing("/media", DirectoryListing.Listed(New ResourceEntry() {FolderEntry("Films", "/media/Films")}))
        provider.SetListing("/media/Films", DirectoryListing.Listed(New ResourceEntry() {FolderEntry("2026", "/media/Films/2026")}))
        provider.SetListing("/media/Films/2026", DirectoryListing.Listed(New ResourceEntry() {FileEntry("trip.jpg", "/media/Films/2026/trip.jpg")}))

        Dim stored As String = ""
        Dim readValue As Func(Of String, String) = Function(name) stored
        Dim writeValue As Action(Of String, String) = Sub(name, value) stored = value

        Using session As New ResourceSession(NewDescriptor("/media"), provider, "", 1024L * 1024L)
            session.LoadListing("/media", includeSubfolders:=False, CancellationToken.None)
            Assert.Equal("/media", session.CurrentDirectory)
            Assert.True(RemotePeerBrowserModel.IsAtShareRoot(ResourceKind.Sftp, "/media", session.CurrentDirectory))

            session.LoadListing("/media/Films", includeSubfolders:=False, CancellationToken.None)
            Assert.Equal("/media/Films", session.CurrentDirectory)
            Assert.Contains("/media/Films", session.Locator)
            ViewerPeerLocationStore.Save("entry-1", "dev-1", "r-1", session.CurrentDirectory, session.IncludedSubfolders, readValue, writeValue)

            session.LoadListing("/media/Films/2026", includeSubfolders:=True, CancellationToken.None)
            Assert.Equal("/media/Films/2026", session.CurrentDirectory)
            Assert.Single(session.Entries)
            Assert.True(session.IncludedSubfolders)
            ViewerPeerLocationStore.Save("entry-1", "dev-1", "r-1", session.CurrentDirectory, session.IncludedSubfolders, readValue, writeValue)

            Dim saved As ViewerPeerLocation = ViewerPeerLocationStore.TryLoad("entry-1", "dev-1", readValue)
            Assert.NotNull(saved)
            Assert.Equal("/media/Films/2026", saved.RemotePath)
            Assert.True(saved.IncludeSubfolders)

            Dim up1 As String = RemotePeerBrowserModel.ParentPath(ResourceKind.Sftp, "/media", session.CurrentDirectory)
            Assert.Equal("/media/Films", up1)
            session.LoadListing(up1, includeSubfolders:=False, CancellationToken.None)
            Assert.Equal("/media/Films", session.CurrentDirectory)

            Dim up2 As String = RemotePeerBrowserModel.ParentPath(ResourceKind.Sftp, "/media", session.CurrentDirectory)
            Assert.Equal("/media", up2)
            session.LoadListing(up2, includeSubfolders:=False, CancellationToken.None)
            Assert.Null(RemotePeerBrowserModel.ParentPath(ResourceKind.Sftp, "/media", session.CurrentDirectory))
        End Using
    End Sub

    <Fact>
    Public Sub Bounded_include_subfolders_toggle_enforces_cap_and_surfaces_truncation_notice()
        Localization.CurrentCode = "ru"
        Dim provider As New FakeRemoteDirectoryProvider(ResourceKind.Sftp)
        provider.SetListing("/media", DirectoryListing.Listed(New ResourceEntry() {
            FolderEntry("D1", "/media/D1")
        }))
        provider.SetListing("/media/D1", DirectoryListing.Listed(New ResourceEntry() {
            FileEntry("p1.jpg", "/media/D1/p1.jpg"),
            FolderEntry("D2", "/media/D1/D2")
        }))
        provider.SetListing("/media/D1/D2", DirectoryListing.Listed(New ResourceEntry() {
            FileEntry("p2.jpg", "/media/D1/D2/p2.jpg")
        }))

        Dim policy As New RemoteSubfolderPolicy(maxDepth:=1, maxFolders:=64, maxEntries:=100)
        Using session As New ResourceSession(NewDescriptor("/media"), provider, "", 1024L * 1024L)
            session.LoadListing("/media", includeSubfolders:=False, CancellationToken.None, policy)
            Assert.False(session.IncludedSubfolders)
            Assert.Empty(session.Entries)
            Assert.Equal(String.Empty, RemoteFolderSurfaceRules.TruncationStatusText(session))

            session.LoadListing("/media", includeSubfolders:=True, CancellationToken.None, policy)
            Assert.True(session.IncludedSubfolders)
            Assert.True(session.SubfolderCapReached)
            Assert.Single(session.Entries)
            Assert.Equal("p1.jpg", session.Entries(0).Name)
            Assert.Equal(Localization.T("Только эта папка"), RemoteFolderSurfaceRules.IncludeSubfoldersCaption(True))
            Assert.Equal(Localization.T("Показать файлы из подпапок"), RemoteFolderSurfaceRules.IncludeSubfoldersCaption(False))

            Dim notice As String = RemoteFolderSurfaceRules.TruncationStatusText(session)
            Assert.Equal(
                Localization.TF("Показаны файлы из подпапок с ограничением ({0}). Откройте нужную подпапку для полного списка", 1),
                notice)

            session.LoadListing("/media", includeSubfolders:=False, CancellationToken.None, policy)
            Assert.False(session.IncludedSubfolders)
            Assert.Empty(session.Entries)
        End Using
    End Sub

    <Fact>
    Public Sub EnsureRemote_stores_controls_before_ControlAdded_and_hides_cleanly()
        OnStaThread(
            Sub()
                Using surface As New Panel()
                    Dim buttons As New EmptyStateActionButtons()
                    Dim reentries As Integer = 0
                    Dim seen As Integer = 0
                    Dim recognized As Integer = 0

                    Dim ensureRemote As Action =
                        Sub()
                            buttons.EnsureRemote(
                                surface,
                                wantUp:=True, buildUp:=Function() New Button With {.Name = "btn_Empty_Remote_Up", .Visible = False},
                                wantIncludeSubfolders:=True, buildIncludeSubfolders:=Function() New Button With {.Name = "btn_Empty_Remote_Include_Subfolders", .Visible = False},
                                wantSubfoldersPanel:=True, buildSubfoldersPanel:=Function() New FlowLayoutPanel With {.Name = "pnl_Empty_Remote_Subfolders", .Visible = False})
                        End Sub

                    AddHandler surface.ControlAdded,
                        Sub(sender As Object, e As ControlEventArgs)
                            seen += 1
                            If buttons.Contains(e.Control) Then
                                recognized += 1
                                Return
                            End If
                            reentries += 1
                        End Sub

                    ensureRemote()
                    ensureRemote()

                    Assert.Equal(0, reentries)
                    Assert.Equal(3, seen)
                    Assert.Equal(3, recognized)
                    Assert.Equal(3, buttons.CreatedCount())

                    Dim tile As New Button With {.Name = "tile_1"}
                    buttons.RemoteSubfoldersPanel.Controls.Add(tile)
                    Assert.True(buttons.Contains(tile))

                    buttons.RemoteUpButton.Visible = True
                    buttons.RemoteIncludeSubfoldersButton.Visible = True
                    buttons.RemoteSubfoldersPanel.Visible = True
                    buttons.HideAll()
                    Assert.False(buttons.RemoteUpButton.Visible)
                    Assert.False(buttons.RemoteIncludeSubfoldersButton.Visible)
                    Assert.False(buttons.RemoteSubfoldersPanel.Visible)
                End Using
            End Sub)
    End Sub

    <Fact>
    Public Sub RemoteFolderLoadingRules_delay_target_precedence_and_localized_text()
        Localization.CurrentCode = "en"
        Assert.Equal(500, RemoteFolderLoadingRules.IndicatorDelayMs)
        Assert.Equal(String.Empty, RemoteFolderLoadingRules.TargetName(Nothing))
        Assert.Equal("SZAMEDIA", RemoteFolderLoadingRules.TargetName(New ResourceDescriptor With {
            .ExchangeDeviceName = "SZAMEDIA", .DisplayName = "PHOTO", .Host = "192.0.2.10"}))
        Assert.Equal("PHOTO", RemoteFolderLoadingRules.TargetName(New ResourceDescriptor With {
            .ExchangeDeviceName = " ", .DisplayName = "PHOTO", .Host = "192.0.2.10"}))
        Assert.Equal("192.0.2.10", RemoteFolderLoadingRules.TargetName(New ResourceDescriptor With {
            .ExchangeDeviceName = "", .DisplayName = "", .Host = "192.0.2.10"}))
        Assert.Equal("SZAMEDIA", RemoteFolderLoadingRules.TargetName(New ResourceDescriptor With {
            .ExchangeDeviceName = "SZAMEDIA - Fast Media Sorter & Sharing for Windows", .DisplayName = "PHOTO", .Host = "192.0.2.10"}))
        Assert.Equal("Reading the folder on SZAMEDIA..", RemoteFolderLoadingRules.ReadingText("SZAMEDIA"))
        Assert.Equal("Reading the folder..", RemoteFolderLoadingRules.ReadingText(""))
    End Sub

    <Fact>
    Public Sub RemoteFolderSurfaceRules_names_unknown_type_files_with_and_without_eligible_files()
        Localization.CurrentCode = "ru"
        Dim provider As New FakeRemoteDirectoryProvider(ResourceKind.Sftp)
        Dim entries As New List(Of ResourceEntry)()
        For i As Integer = 1 To 13
            entries.Add(FileEntry("p" & i.ToString(System.Globalization.CultureInfo.InvariantCulture) & ".jpg",
                                  "/media/p" & i.ToString(System.Globalization.CultureInfo.InvariantCulture) & ".jpg"))
        Next
        provider.SetListing("/media", DirectoryListing.Listed(entries))

        Using session As New ResourceSession(NewDescriptor("/media"), provider, "", 1024L * 1024L)
            session.LoadListing("/media", includeSubfolders:=False, CancellationToken.None)
            Dim model As RemoteFolderSurfaceModel = RemoteFolderSurfaceRules.BuildModel(session, fileCount:=13, isHeld:=True)
            Dim linesWithFiles As String() = RemoteFolderSurfaceRules.SurfaceLines(model, New EmptyFolderHiddenSummary(0, 0, unsupportedCount:=1))
            Assert.Contains(Localization.TF("Файлов: {0}", 13), linesWithFiles)
            Assert.Contains(Localization.TF("Файлов неизвестного типа: {0}", 1), linesWithFiles)

            Dim emptyModel As RemoteFolderSurfaceModel = RemoteFolderSurfaceRules.BuildModel(session, fileCount:=0, isHeld:=True)
            Dim linesWithoutFiles As String() = RemoteFolderSurfaceRules.SurfaceLines(emptyModel, New EmptyFolderHiddenSummary(0, 0, unsupportedCount:=1))
            Assert.DoesNotContain(linesWithoutFiles, Function(l) l.Contains(Localization.T("Папка пустая"), StringComparison.Ordinal))
            Assert.Contains(Localization.TF("Файлов неизвестного типа: {0}", 1), linesWithoutFiles)
        End Using
    End Sub

    <Fact>
    Public Sub RemoteFolderSurfaceRules_breadcrumb_starts_with_computer_name_only()
        Localization.CurrentCode = "en"
        Dim provider As New FakeRemoteDirectoryProvider(ResourceKind.Sftp)
        provider.SetListing("/media", DirectoryListing.Listed(Array.Empty(Of ResourceEntry)()))
        Dim descriptor As ResourceDescriptor = NewDescriptor("/media", displayName:="PHOTO",
                                                             deviceName:="SZAMEDIA - Fast Media Sorter & Sharing for Windows")
        Using session As New ResourceSession(descriptor, provider, "", 1024L * 1024L)
            session.LoadListing("/media", includeSubfolders:=False, CancellationToken.None)
            Dim model As RemoteFolderSurfaceModel = RemoteFolderSurfaceRules.BuildModel(session, fileCount:=0, isHeld:=True)
            Assert.Equal("SZAMEDIA > PHOTO", model.Breadcrumb)
            Dim lines As String() = RemoteFolderSurfaceRules.SurfaceLines(model, EmptyFolderHiddenSummary.Empty)
            Assert.Contains("SZAMEDIA > PHOTO", lines)
        End Using
    End Sub

    <Fact>
    Public Sub EnsureRemoteCancel_stores_button_before_ControlAdded_and_hides_on_HideAll()
        OnStaThread(
            Sub()
                Using surface As New Panel()
                    Dim buttons As New EmptyStateActionButtons()
                    Dim seen As Integer = 0
                    Dim recognized As Integer = 0
                    Dim reentries As Integer = 0

                    AddHandler surface.ControlAdded,
                        Sub(sender As Object, e As ControlEventArgs)
                            seen += 1
                            If buttons.Contains(e.Control) Then
                                recognized += 1
                                Return
                            End If
                            reentries += 1
                        End Sub

                    buttons.EnsureRemoteCancel(surface, wantCancel:=True, buildCancel:=Function() New Button With {.Name = "btn_Empty_Remote_Cancel", .Visible = False})
                    buttons.EnsureRemoteCancel(surface, wantCancel:=True, buildCancel:=Function() New Button With {.Name = "btn_Empty_Remote_Cancel", .Visible = False})

                    Assert.Equal(0, reentries)
                    Assert.Equal(1, seen)
                    Assert.Equal(1, recognized)
                    Assert.Equal(1, buttons.CreatedCount())

                    buttons.RemoteCancelButton.Visible = True
                    buttons.HideAll()
                    Assert.False(buttons.RemoteCancelButton.Visible)
                End Using
            End Sub)
    End Sub

End Class
#End If
