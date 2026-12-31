#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports Xunit

''' <summary>Unit tests for the remote peer folder browser state machine (FMSWIN-1502).</summary>
Public Class ViewerPeerFilesBrowserTests

    Private NotInheritable Class DisposableFlag
        Implements IDisposable

        Public Property DisposeCount As Integer

        Public Sub Dispose() Implements IDisposable.Dispose
            DisposeCount += 1
        End Sub
    End Class

    Private NotInheritable Class FakeBrowseHost
        Implements IRemotePeerBrowseHost

        Public Property AttachHandler As Func(Of RemotePeerBrowserShare, RemotePeerAttachResult)
        Public Property AsyncAttachHandler As Func(Of RemotePeerBrowserShare, Task(Of RemotePeerAttachResult))
        Public Property OpenHandler As Func(Of RemotePeerBrowserShare, ResourceDescriptor, RemotePeerBrowseConnection)
        Public Property SavedLocations As New Dictionary(Of String, ViewerPeerLocation)(StringComparer.Ordinal)
        Public Property SaveCount As Integer
        Public Property OpenedFlags As New List(Of DisposableFlag)()

        Public Function EnsureAttachedAsync(share As RemotePeerBrowserShare, ct As CancellationToken) As Task(Of RemotePeerAttachResult) Implements IRemotePeerBrowseHost.EnsureAttachedAsync
            If AsyncAttachHandler IsNot Nothing Then
                Return AsyncAttachHandler(share)
            End If
            If AttachHandler IsNot Nothing Then
                Return Task.FromResult(AttachHandler(share))
            End If
            Return Task.FromResult(RemotePeerAttachResult.Ok(MakeResource(share.Row.ResourceId, share.Row.Name, share.EntryId, share.DeviceId, ResourceKind.Sftp, "/")))
        End Function

        Public Function OpenBrowseConnectionAsync(share As RemotePeerBrowserShare, resource As ResourceDescriptor, ct As CancellationToken) As Task(Of RemotePeerBrowseConnection) Implements IRemotePeerBrowseHost.OpenBrowseConnectionAsync
            If OpenHandler IsNot Nothing Then
                Return Task.FromResult(OpenHandler(share, resource))
            End If
            Return Task.FromResult(RemotePeerBrowseConnection.Failed("not configured"))
        End Function

        Public Function ReadLastPlace(entryId As String, deviceId As String) As ViewerPeerLocation Implements IRemotePeerBrowseHost.ReadLastPlace
            Dim found As ViewerPeerLocation = Nothing
            SavedLocations.TryGetValue(ViewerPeerLocationStore.KeyOf(entryId, deviceId), found)
            Return found
        End Function

        Public Sub SaveLastPlace(entryId As String, deviceId As String, resourceId As String, remotePath As String, includeSubfolders As Boolean) Implements IRemotePeerBrowseHost.SaveLastPlace
            SaveCount += 1
            SavedLocations(ViewerPeerLocationStore.KeyOf(entryId, deviceId)) = New ViewerPeerLocation With {
                .EntryId = entryId,
                .DeviceId = deviceId,
                .ResourceId = resourceId,
                .RemotePath = remotePath,
                .IncludeSubfolders = includeSubfolders
            }
        End Sub
    End Class

    Private Shared Function MakeResource(resourceId As String, name As String, entryId As String, deviceId As String,
                                         kind As ResourceKind, rootPath As String) As ResourceDescriptor
        Return New ResourceDescriptor With {
            .Id = "local-" & resourceId,
            .DisplayName = name,
            .Kind = kind,
            .RootPath = rootPath,
            .ExchangeEntryId = entryId,
            .ExchangeDeviceId = deviceId,
            .ExchangeResourceId = resourceId
        }
    End Function

    Private Shared Function MakeShare(computer As String, entryId As String, deviceId As String,
                                      resourceId As String, shareName As String,
                                      Optional isProtected As Boolean = False,
                                      Optional isAttached As Boolean = True,
                                      Optional isMultiComputer As Boolean = False) As RemotePeerBrowserShare
        Dim row As New ViewerPeerFolderRow(resourceId, shareName, isProtected, True, True, isAttached)
        Return New RemotePeerBrowserShare(computer, entryId, deviceId, row, isMultiComputer)
    End Function

    Private Shared Function DirEntry(fullPath As String, name As String, Optional isLink As Boolean = False) As ResourceEntry
        Return New ResourceEntry With {.FullPath = fullPath, .Name = name, .IsDirectory = True, .IsLink = isLink}
    End Function

    Private Shared Function FileEntry(fullPath As String, name As String) As ResourceEntry
        Return New ResourceEntry With {.FullPath = fullPath, .Name = name, .IsDirectory = False, .Length = 1024}
    End Function

    Private Shared Function MapConnection(resource As ResourceDescriptor,
                                          map As Dictionary(Of String, DirectoryListing),
                                          Optional flag As DisposableFlag = Nothing) As RemotePeerBrowseConnection
        Return RemotePeerBrowseConnection.FromDelegate(
            resource, resource.Kind, resource.RootPath,
            Function(dirPath As String, ct As CancellationToken) As DirectoryListing
                Dim listing As DirectoryListing = Nothing
                If map.TryGetValue(dirPath, listing) Then Return listing
                Return DirectoryListing.Missing()
            End Function,
            flag)
    End Function

    <Fact>
    Public Async Function Folders_only_root_sorts_folders_skips_links_and_does_not_say_empty() As Task
        Dim share As RemotePeerBrowserShare = MakeShare("SZAMEDIA", "e1", "d1", "r1", "sz840gb")
        Dim res As ResourceDescriptor = MakeResource("r1", "sz840gb", "e1", "d1", ResourceKind.Sftp, "/")
        Dim map As New Dictionary(Of String, DirectoryListing)(StringComparer.Ordinal) From {
            {"/", DirectoryListing.Listed({
                DirEntry("/Zeta", "Zeta"),
                DirEntry("/alpha", "alpha"),
                DirEntry("/.", "."),
                DirEntry("/..", ".."),
                DirEntry("/Shortcut", "Shortcut", isLink:=True)
            })}
        }
        Dim host As New FakeBrowseHost With {
            .OpenHandler = Function(s, r) MapConnection(res, map)
        }

        Using controller As New RemotePeerBrowserController({share}, "SZAMEDIA", host)
            Dim stepRes As RemotePeerBrowserStepResult = Await controller.EnterItemAsync(RemotePeerBrowserController.ShareItemKey(share), CancellationToken.None)
            Assert.True(stepRes.Succeeded)
            Assert.True(controller.IsInsideShare)
            Assert.Equal(RemoteFolderContentKind.FoldersOnly, controller.CurrentContentKind)
            Assert.Equal(0, controller.CurrentFileCount)
            Assert.Equal({"alpha", "Zeta"}, controller.CurrentFolders.Select(Function(f) f.Name).ToArray())
            Assert.Equal("SZAMEDIA > sz840gb", controller.BreadcrumbText())
            Assert.Contains("2", controller.SummaryText())
            Assert.Contains(Localization.TF("В этой папке нет файлов, но есть подпапки: {0}. Выберите папку выше.", 2), controller.SummaryText())
            Assert.DoesNotContain("Выберите папку ниже", controller.SummaryText())
            Assert.All(controller.CurrentItems(), Sub(item) Assert.NotEqual(Localization.T("Папка"), item.Details))
            Assert.DoesNotContain(Localization.T("В этой папке нет файлов и подпапок."), controller.SummaryText())
        End Using
    End Function

    <Fact>
    Public Sub FormatFolderDetails_returns_short_local_date_or_empty_for_missing_timestamp()
        Assert.Equal(String.Empty, RemotePeerBrowserController.FormatFolderDetails(Date.MinValue))
        Assert.Equal(String.Empty, RemotePeerBrowserController.FormatFolderDetails(New Date(1900, 1, 1, 0, 0, 0, DateTimeKind.Utc)))
        Dim stamp As New Date(2026, 6, 15, 12, 0, 0, DateTimeKind.Utc)
        Assert.Equal(stamp.ToLocalTime().ToString("d", System.Globalization.CultureInfo.CurrentCulture),
                     RemotePeerBrowserController.FormatFolderDetails(stamp))
    End Sub

    <Fact>
    Public Async Function Mixed_folder_and_files_only_folder_report_counts_and_empty_hint() As Task
        Dim share As RemotePeerBrowserShare = MakeShare("SZAMEDIA", "e1", "d1", "r1", "sz840gb")
        Dim res As ResourceDescriptor = MakeResource("r1", "sz840gb", "e1", "d1", ResourceKind.Sftp, "/")
        Dim map As New Dictionary(Of String, DirectoryListing)(StringComparer.Ordinal) From {
            {"/", DirectoryListing.Listed({
                DirEntry("/Films", "Films"),
                FileEntry("/cover.jpg", "cover.jpg")
            })},
            {"/Films", DirectoryListing.Listed({
                FileEntry("/Films/a.mp4", "a.mp4"),
                FileEntry("/Films/b.mp4", "b.mp4")
            })}
        }
        Dim host As New FakeBrowseHost With {
            .OpenHandler = Function(s, r) MapConnection(res, map)
        }

        Using controller As New RemotePeerBrowserController({share}, "SZAMEDIA", host)
            Assert.True((Await controller.EnterItemAsync(RemotePeerBrowserController.ShareItemKey(share), CancellationToken.None)).Succeeded)
            Assert.Equal(RemoteFolderContentKind.Mixed, controller.CurrentContentKind)
            Assert.Equal(1, controller.CurrentFileCount)
            Assert.Single(controller.CurrentFolders)
            Assert.Contains("1", controller.SummaryText())

            Assert.True((Await controller.EnterItemAsync(RemotePeerBrowserController.DirItemKey("/Films"), CancellationToken.None)).Succeeded)
            Assert.Equal(RemoteFolderContentKind.Mixed, controller.CurrentContentKind)
            Assert.Equal(2, controller.CurrentFileCount)
            Assert.Empty(controller.CurrentFolders)
            Assert.Contains("2", controller.EmptyListText())
        End Using
    End Function

    <Fact>
    Public Async Function Empty_folder_reports_empty_state() As Task
        Dim share As RemotePeerBrowserShare = MakeShare("SZAMEDIA", "e1", "d1", "r1", "EmptyShare")
        Dim res As ResourceDescriptor = MakeResource("r1", "EmptyShare", "e1", "d1", ResourceKind.Sftp, "/")
        Dim map As New Dictionary(Of String, DirectoryListing)(StringComparer.Ordinal) From {
            {"/", DirectoryListing.Listed(Array.Empty(Of ResourceEntry)())}
        }
        Dim host As New FakeBrowseHost With {
            .OpenHandler = Function(s, r) MapConnection(res, map)
        }

        Using controller As New RemotePeerBrowserController({share}, "SZAMEDIA", host)
            Assert.True((Await controller.EnterItemAsync(RemotePeerBrowserController.ShareItemKey(share), CancellationToken.None)).Succeeded)
            Assert.Equal(RemoteFolderContentKind.Empty, controller.CurrentContentKind)
            Assert.Empty(controller.CurrentItems())
            Assert.Equal(Localization.T("В этой папке нет файлов и подпапок."), controller.SummaryText())
            Assert.Equal(Localization.T("В этой папке нет файлов и подпапок."), controller.EmptyListText())
        End Using
    End Function

    <Fact>
    Public Async Function Refused_folder_surfaces_novice_notice_and_preserves_parent_place() As Task
        Dim share As RemotePeerBrowserShare = MakeShare("SZAMEDIA", "e1", "d1", "r1", "sz840gb")
        Dim res As ResourceDescriptor = MakeResource("r1", "sz840gb", "e1", "d1", ResourceKind.Sftp, "/")
        Dim map As New Dictionary(Of String, DirectoryListing)(StringComparer.Ordinal) From {
            {"/", DirectoryListing.Listed({
                DirEntry("/Private", "Private"),
                DirEntry("/Public", "Public"),
                FileEntry("/index.jpg", "index.jpg")
            })},
            {"/Private", DirectoryListing.Denied(New ResourceFailure(ResourceFailureKind.SftpStatus, 3))}
        }
        Dim host As New FakeBrowseHost With {
            .OpenHandler = Function(s, r) MapConnection(res, map)
        }

        Using controller As New RemotePeerBrowserController({share}, "SZAMEDIA", host)
            Assert.True((Await controller.EnterItemAsync(RemotePeerBrowserController.ShareItemKey(share), CancellationToken.None)).Succeeded)
            Dim stepRes As RemotePeerBrowserStepResult = Await controller.EnterItemAsync(RemotePeerBrowserController.DirItemKey("/Private"), CancellationToken.None)

            Assert.False(stepRes.Succeeded)
            Assert.True(stepRes.IsRefusal)
            Assert.Contains("Private", stepRes.Notice)
            Assert.Equal("/", controller.CurrentPath)
            Assert.Equal("SZAMEDIA > sz840gb", controller.BreadcrumbText())
            Assert.Equal(1, controller.CurrentFileCount)
            Assert.Equal({"Private", "Public"}, controller.CurrentFolders.Select(Function(f) f.Name).ToArray())
            Assert.True(controller.LastNoticeIsRefusal)
            Assert.Equal(stepRes.Notice, controller.SummaryText())
        End Using
    End Function

    <Fact>
    Public Async Function Double_click_enter_breadcrumb_up_and_disposal_work_end_to_end() As Task
        Dim share1 As RemotePeerBrowserShare = MakeShare("SZAMEDIA", "e1", "d1", "r1", "sz840gb")
        Dim share2 As RemotePeerBrowserShare = MakeShare("SZAMEDIA", "e1", "d1", "r2", "Music")
        Dim res1 As ResourceDescriptor = MakeResource("r1", "sz840gb", "e1", "d1", ResourceKind.Sftp, "/")
        Dim res2 As ResourceDescriptor = MakeResource("r2", "Music", "e1", "d1", ResourceKind.Sftp, "/")
        Dim flag1 As New DisposableFlag()
        Dim flag2 As New DisposableFlag()
        Dim map1 As New Dictionary(Of String, DirectoryListing)(StringComparer.Ordinal) From {
            {"/", DirectoryListing.Listed({DirEntry("/Films", "Films")})},
            {"/Films", DirectoryListing.Listed({DirEntry("/Films/2026", "2026")})},
            {"/Films/2026", DirectoryListing.Listed({FileEntry("/Films/2026/a.jpg", "a.jpg")})}
        }
        Dim map2 As New Dictionary(Of String, DirectoryListing)(StringComparer.Ordinal) From {
            {"/", DirectoryListing.Listed({DirEntry("/Jazz", "Jazz")})}
        }
        Dim host As New FakeBrowseHost With {
            .OpenHandler = Function(s, r) If(s.Row.ResourceId = "r1", MapConnection(res1, map1, flag1), MapConnection(res2, map2, flag2))
        }

        Using controller As New RemotePeerBrowserController({share1, share2}, "SZAMEDIA", host)
            Assert.False(controller.CanGoUp)
            Assert.True((Await controller.EnterItemAsync(RemotePeerBrowserController.ShareItemKey(share1), CancellationToken.None)).Succeeded)
            Assert.True(controller.CanGoUp)
            Assert.Equal("SZAMEDIA > sz840gb", controller.BreadcrumbText())

            Assert.True((Await controller.EnterItemAsync(RemotePeerBrowserController.DirItemKey("/Films"), CancellationToken.None)).Succeeded)
            Assert.Equal("SZAMEDIA > sz840gb > Films", controller.BreadcrumbText())

            Assert.True((Await controller.EnterItemAsync(RemotePeerBrowserController.DirItemKey("/Films/2026"), CancellationToken.None)).Succeeded)
            Assert.Equal("SZAMEDIA > sz840gb > Films > 2026", controller.BreadcrumbText())

            Assert.True((Await controller.GoUpAsync(CancellationToken.None)).Succeeded)
            Assert.Equal("/Films", controller.CurrentPath)
            Assert.True((Await controller.GoUpAsync(CancellationToken.None)).Succeeded)
            Assert.Equal("/", controller.CurrentPath)

            ' Stepping up from share root returns to the share list and disposes the temporary connection.
            Assert.True((Await controller.GoUpAsync(CancellationToken.None)).Succeeded)
            Assert.False(controller.IsInsideShare)
            Assert.False(controller.CanGoUp)
            Assert.Equal(1, flag1.DisposeCount)
            Assert.Equal(RemotePeerBrowserController.ShareItemKey(share1), controller.SelectedItemKey)

            ' Entering another share and disposing the controller disposes the second connection.
            Assert.True((Await controller.EnterItemAsync(RemotePeerBrowserController.ShareItemKey(share2), CancellationToken.None)).Succeeded)
            Assert.Equal(0, flag2.DisposeCount)
        End Using
        Assert.Equal(1, flag2.DisposeCount)
    End Function

    <Fact>
    Public Async Function Open_uses_current_folder_and_persists_bounded_include_subfolders() As Task
        Dim share As RemotePeerBrowserShare = MakeShare("SZAMEDIA", "e1", "d1", "r1", "sz840gb")
        Dim res As ResourceDescriptor = MakeResource("r1", "sz840gb", "e1", "d1", ResourceKind.Sftp, "/")
        Dim map As New Dictionary(Of String, DirectoryListing)(StringComparer.Ordinal) From {
            {"/", DirectoryListing.Listed({DirEntry("/Films", "Films")})},
            {"/Films", DirectoryListing.Listed({DirEntry("/Films/2026", "2026")})},
            {"/Films/2026", DirectoryListing.Listed({DirEntry("/Films/2026/Trips", "Trips")})}
        }
        Dim host As New FakeBrowseHost With {
            .OpenHandler = Function(s, r) MapConnection(res, map)
        }

        Using controller As New RemotePeerBrowserController({share}, "SZAMEDIA", host)
            Assert.True((Await controller.EnterItemAsync(RemotePeerBrowserController.ShareItemKey(share), CancellationToken.None)).Succeeded)
            Assert.True((Await controller.EnterItemAsync(RemotePeerBrowserController.DirItemKey("/Films"), CancellationToken.None)).Succeeded)
            Assert.True((Await controller.EnterItemAsync(RemotePeerBrowserController.DirItemKey("/Films/2026"), CancellationToken.None)).Succeeded)

            ' Highlighting a child folder must not change Open away from the folder the person stands in.
            controller.SelectItem(RemotePeerBrowserController.DirItemKey("/Films/2026/Trips"))
            controller.IncludeSubfolders = True

            Dim opened As RemotePeerOpenResult = Await controller.ResolveOpenTargetAsync(CancellationToken.None)
            Assert.True(opened.Succeeded)
            Assert.Equal("/Films/2026", opened.Target.StartPath)
            Assert.True(opened.Target.IncludeSubfolders)
            Assert.Equal(1, host.SaveCount)

            Dim saved As ViewerPeerLocation = host.ReadLastPlace("e1", "d1")
            Assert.NotNull(saved)
            Assert.Equal("r1", saved.ResourceId)
            Assert.Equal("/Films/2026", saved.RemotePath)
            Assert.True(saved.IncludeSubfolders)
        End Using
    End Function

    <Fact>
    Public Async Function Initialize_restores_last_place_and_falls_back_when_missing_or_refused() As Task
        Dim share As RemotePeerBrowserShare = MakeShare("SZAMEDIA", "e1", "d1", "r1", "sz840gb")
        Dim res As ResourceDescriptor = MakeResource("r1", "sz840gb", "e1", "d1", ResourceKind.Sftp, "/")
        Dim map As New Dictionary(Of String, DirectoryListing)(StringComparer.Ordinal) From {
            {"/Films/2026", DirectoryListing.Listed({DirEntry("/Films/2026/Raw", "Raw")})},
            {"/Secret", DirectoryListing.Denied(New ResourceFailure(ResourceFailureKind.SftpStatus, 3))}
        }

        ' 1. Successful restore
        Dim okFlag As New DisposableFlag()
        Dim okHost As New FakeBrowseHost With {
            .OpenHandler = Function(s, r) MapConnection(res, map, okFlag)
        }
        okHost.SaveLastPlace("e1", "d1", "r1", "/Films/2026", True)
        Using controller As New RemotePeerBrowserController({share}, "SZAMEDIA", okHost)
            Await controller.InitializeAsync(CancellationToken.None)
            Assert.True(controller.IsInsideShare)
            Assert.Equal("/Films/2026", controller.CurrentPath)
            Assert.True(controller.IncludeSubfolders)
            Assert.Equal("SZAMEDIA > sz840gb > Films > 2026", controller.BreadcrumbText())
        End Using
        Assert.Equal(1, okFlag.DisposeCount)

        ' 2. Missing folder falls back cleanly to share list and disposes temp connection
        Dim missFlag As New DisposableFlag()
        Dim missHost As New FakeBrowseHost With {
            .OpenHandler = Function(s, r) MapConnection(res, map, missFlag)
        }
        missHost.SaveLastPlace("e1", "d1", "r1", "/Gone", True)
        Using controller As New RemotePeerBrowserController({share}, "SZAMEDIA", missHost)
            Await controller.InitializeAsync(CancellationToken.None)
            Assert.False(controller.IsInsideShare)
            Assert.False(controller.IncludeSubfolders)
            Assert.Equal(1, missFlag.DisposeCount)
        End Using

        ' 3. Refused folder falls back cleanly to share list and disposes temp connection
        Dim denyFlag As New DisposableFlag()
        Dim denyHost As New FakeBrowseHost With {
            .OpenHandler = Function(s, r) MapConnection(res, map, denyFlag)
        }
        denyHost.SaveLastPlace("e1", "d1", "r1", "/Secret", True)
        Using controller As New RemotePeerBrowserController({share}, "SZAMEDIA", denyHost)
            Await controller.InitializeAsync(CancellationToken.None)
            Assert.False(controller.IsInsideShare)
            Assert.False(controller.IncludeSubfolders)
            Assert.Equal(1, denyFlag.DisposeCount)
        End Using
    End Function

    <Fact>
    Public Async Function Pin_protected_share_handles_cancel_refusal_and_success() As Task
        Dim lockedShare As RemotePeerBrowserShare = MakeShare("SZAMEDIA", "e1", "d1", "r-pin", "Vault", isProtected:=True, isAttached:=False)
        Dim res As ResourceDescriptor = MakeResource("r-pin", "Vault", "e1", "d1", ResourceKind.Sftp, "/")
        Dim map As New Dictionary(Of String, DirectoryListing)(StringComparer.Ordinal) From {
            {"/", DirectoryListing.Listed({DirEntry("/Docs", "Docs")})}
        }

        ' Cancel stays at share list without error notice
        Dim cancelHost As New FakeBrowseHost With {
            .AttachHandler = Function(s) RemotePeerAttachResult.Canceled(),
            .OpenHandler = Function(s, r) MapConnection(res, map)
        }
        Using controller As New RemotePeerBrowserController({lockedShare}, "SZAMEDIA", cancelHost)
            Assert.Equal("status.locked", controller.CurrentItems()(0).Glyph)
            Dim stepRes As RemotePeerBrowserStepResult = Await controller.EnterItemAsync(RemotePeerBrowserController.ShareItemKey(lockedShare), CancellationToken.None)
            Assert.True(stepRes.Cancelled)
            Assert.False(controller.IsInsideShare)
            Assert.False(controller.LastNoticeIsRefusal)
        End Using

        ' Refusal keeps share list and surfaces notice
        Dim refuseHost As New FakeBrowseHost With {
            .AttachHandler = Function(s) RemotePeerAttachResult.Failed("Wrong PIN"),
            .OpenHandler = Function(s, r) MapConnection(res, map)
        }
        Using controller As New RemotePeerBrowserController({lockedShare}, "SZAMEDIA", refuseHost)
            Dim stepRes As RemotePeerBrowserStepResult = Await controller.EnterItemAsync(RemotePeerBrowserController.ShareItemKey(lockedShare), CancellationToken.None)
            Assert.True(stepRes.IsRefusal)
            Assert.Equal("Wrong PIN", stepRes.Notice)
            Assert.False(controller.IsInsideShare)
        End Using

        ' Unattached PIN-protected share is not auto-prompted on InitializeAsync
        Dim initAttachCalled As Boolean = False
        Dim initHost As New FakeBrowseHost With {
            .AttachHandler = Function(s)
                                 initAttachCalled = True
                                 Return RemotePeerAttachResult.Ok(res)
                             End Function,
            .OpenHandler = Function(s, r) MapConnection(res, map)
        }
        initHost.SaveLastPlace("e1", "d1", "r-pin", "/Docs", False)
        Using controller As New RemotePeerBrowserController({lockedShare}, "SZAMEDIA", initHost)
            Await controller.InitializeAsync(CancellationToken.None)
            Assert.False(initAttachCalled)
            Assert.False(controller.IsInsideShare)
        End Using
    End Function

    Private NotInheritable Class FakeDriveChannel
        Implements IDriveJobChannel

        Public Property EntriesByPath As New Dictionary(Of String, ExchangeDriveListingEntry())(StringComparer.Ordinal)
        Public Property ErrorByPath As New Dictionary(Of String, String)(StringComparer.Ordinal)

        Private ReadOnly _jobs As New Dictionary(Of String, ExchangeAgentDriveJob)(StringComparer.Ordinal)
        Private _nextId As Integer

        Public Function ListAsync(resourceId As String, path As String, ct As CancellationToken) As Task(Of ExchangeAgentDriveJobResult) Implements IDriveJobChannel.ListAsync
            _nextId += 1
            Dim jobId As String = "job-" & _nextId.ToString(System.Globalization.CultureInfo.InvariantCulture)
            Dim errToken As String = Nothing
            If ErrorByPath.TryGetValue(If(path, ""), errToken) Then
                _jobs(jobId) = New ExchangeAgentDriveJob(jobId, ExchangeAgentDriveJobState.Failed, errToken, "PHONE", Nothing, Array.Empty(Of ExchangeAgentDriveFile)(), "")
            Else
                Dim items As ExchangeDriveListingEntry() = Nothing
                If Not EntriesByPath.TryGetValue(If(path, ""), items) Then items = Array.Empty(Of ExchangeDriveListingEntry)()
                Dim listing As New ExchangeDriveListingReply("", items)
                _jobs(jobId) = New ExchangeAgentDriveJob(jobId, ExchangeAgentDriveJobState.Done, "", "PHONE", listing, Array.Empty(Of ExchangeAgentDriveFile)(), "")
            End If
            Return Task.FromResult(New ExchangeAgentDriveJobResult(New ExchangeAgentReply(ExchangeAgentReplyKind.Ok, "", "{}"), _jobs(jobId)))
        End Function

        Public Function FetchAsync(resourceId As String, paths As IEnumerable(Of String), directory As String, ct As CancellationToken) As Task(Of ExchangeAgentDriveJobResult) Implements IDriveJobChannel.FetchAsync
            Return Task.FromResult(New ExchangeAgentDriveJobResult(New ExchangeAgentReply(ExchangeAgentReplyKind.Refused, "unsupported", ""), Nothing))
        End Function

        Public Function JobAsync(jobId As String, waitMs As Integer, ct As CancellationToken) As Task(Of ExchangeAgentDriveJobResult) Implements IDriveJobChannel.JobAsync
            Dim job As ExchangeAgentDriveJob = Nothing
            If _jobs.TryGetValue(jobId, job) Then
                Return Task.FromResult(New ExchangeAgentDriveJobResult(New ExchangeAgentReply(ExchangeAgentReplyKind.Ok, "", "{}"), job))
            End If
            Return Task.FromResult(New ExchangeAgentDriveJobResult(New ExchangeAgentReply(ExchangeAgentReplyKind.Refused, "missing", ""), Nothing))
        End Function

        Public Function CancelAsync(jobId As String, ct As CancellationToken) As Task(Of ExchangeAgentReply) Implements IDriveJobChannel.CancelAsync
            Return Task.FromResult(New ExchangeAgentReply(ExchangeAgentReplyKind.Ok, "", "{}"))
        End Function
    End Class

    <Fact>
    Public Async Function Drive_provider_browses_subfolders_and_classifies_refusals() As Task
        Dim share As RemotePeerBrowserShare = MakeShare("PHONE", "e1", "d-gd", "r-gd", "Camera")
        Dim res As ResourceDescriptor = MakeResource("r-gd", "Camera", "e1", "d-gd", ResourceKind.Drive, "/")
        Dim channel As New FakeDriveChannel()
        channel.EntriesByPath("") = {
            New ExchangeDriveListingEntry("2026", True, 0, DateTimeOffset.UtcNow),
            New ExchangeDriveListingEntry("Locked", True, 0, DateTimeOffset.UtcNow)
        }
        channel.EntriesByPath("2026") = {
            New ExchangeDriveListingEntry("Trips", True, 0, DateTimeOffset.UtcNow),
            New ExchangeDriveListingEntry("photo.jpg", False, 500, DateTimeOffset.UtcNow)
        }
        channel.ErrorByPath("Locked") = ExchangeDriveRequests.ReasonNotPermitted

        Dim drive As New DriveProvider(channel, "r-gd", "PHONE")
        Dim host As New FakeBrowseHost With {
            .OpenHandler = Function(s, r) RemotePeerBrowseConnection.FromDriveProvider(res, drive, "/")
        }

        Using controller As New RemotePeerBrowserController({share}, "PHONE", host)
            Assert.True((Await controller.EnterItemAsync(RemotePeerBrowserController.ShareItemKey(share), CancellationToken.None)).Succeeded)
            Assert.Equal(RemoteFolderContentKind.FoldersOnly, controller.CurrentContentKind)
            Assert.Equal({"2026", "Locked"}, controller.CurrentFolders.Select(Function(f) f.Name).ToArray())

            ' Refusal on Locked keeps root intact
            Dim denied As RemotePeerBrowserStepResult = Await controller.EnterItemAsync(RemotePeerBrowserController.DirItemKey("/Locked"), CancellationToken.None)
            Assert.True(denied.IsRefusal)
            Assert.Equal("/", controller.CurrentPath)

            ' Entering 2026 shows mixed content and updates breadcrumb
            Assert.True((Await controller.EnterItemAsync(RemotePeerBrowserController.DirItemKey("/2026"), CancellationToken.None)).Succeeded)
            Assert.Equal(RemoteFolderContentKind.Mixed, controller.CurrentContentKind)
            Assert.Equal("PHONE > Camera > 2026", controller.BreadcrumbText())
        End Using
    End Function

    Private NotInheritable Class RecordingSyncContext
        Inherits SynchronizationContext

        Public Property PostCount As Integer

        Public Overrides Sub Post(d As SendOrPostCallback, state As Object)
            PostCount += 1
            Dim previous As SynchronizationContext = SynchronizationContext.Current
            SynchronizationContext.SetSynchronizationContext(Me)
            Try
                d(state)
            Finally
                SynchronizationContext.SetSynchronizationContext(previous)
            End Try
        End Sub
    End Class

    <Fact>
    Public Async Function Async_attach_resumes_open_browse_connection_on_caller_synchronization_context() As Task
        Dim share As RemotePeerBrowserShare = MakeShare("SZAMEDIA", "e1", "d1", "r1", "sz840gb")
        Dim res As ResourceDescriptor = MakeResource("r1", "sz840gb", "e1", "d1", ResourceKind.Sftp, "/")
        Dim map As New Dictionary(Of String, DirectoryListing)(StringComparer.Ordinal) From {
            {"/", DirectoryListing.Listed({DirEntry("/Films", "Films")})}
        }

        Dim previousContext As SynchronizationContext = SynchronizationContext.Current
        Dim recording As New RecordingSyncContext()
        Dim observedContexts As New List(Of SynchronizationContext)()

        Dim host As New FakeBrowseHost With {
            .AsyncAttachHandler = Function(s) Task.Run(
                Async Function()
                    Await Task.Delay(15).ConfigureAwait(False)
                    Return RemotePeerAttachResult.Ok(res)
                End Function),
            .OpenHandler = Function(s, r)
                               observedContexts.Add(SynchronizationContext.Current)
                               Return MapConnection(res, map)
                           End Function
        }
        host.SavedLocations(ViewerPeerLocationStore.KeyOf("e1", "d1")) = New ViewerPeerLocation With {
            .EntryId = "e1",
            .DeviceId = "d1",
            .ResourceId = "r1",
            .RemotePath = "/",
            .IncludeSubfolders = False
        }

        SynchronizationContext.SetSynchronizationContext(recording)
        Try
            Using enterController As New RemotePeerBrowserController({share}, "SZAMEDIA", host)
                Dim stepRes As RemotePeerBrowserStepResult = Await enterController.EnterItemAsync(RemotePeerBrowserController.ShareItemKey(share), CancellationToken.None)
                Assert.True(stepRes.Succeeded)
            End Using

            Using initController As New RemotePeerBrowserController({share}, "SZAMEDIA", host)
                Await initController.InitializeAsync(CancellationToken.None)
                Assert.True(initController.IsInsideShare)
            End Using
        Finally
            SynchronizationContext.SetSynchronizationContext(previousContext)
        End Try

        Assert.Equal(2, observedContexts.Count)
        Assert.Same(recording, observedContexts(0))
        Assert.Same(recording, observedContexts(1))
        Assert.True(recording.PostCount >= 2)
    End Function

    <Fact>
    Public Sub Step_loading_indicator_is_delayed_cancellable_and_resets_on_dispose()
        Localization.CurrentCode = "ru"
        Dim share As RemotePeerBrowserShare = MakeShare("SZAMEDIA", "e1", "d1", "r1", "sz840gb")
        Dim host As New FakeBrowseHost()

        Using controller As New RemotePeerBrowserController({share}, "SZAMEDIA", host)
            Dim target As String = controller.TargetComputerForItem(RemotePeerBrowserController.ShareItemKey(share))
            Assert.Equal("SZAMEDIA", target)

            Using stepScope As RemotePeerBrowserStepScope = controller.BeginStep(target, CancellationToken.None)
                Assert.True(controller.IsBusy)
                Assert.False(controller.IsLoadingNoticeVisible)
                Assert.Equal(String.Empty, controller.LoadingText())

                Assert.True(controller.ShowLoadingIndicatorIfCurrent(stepScope.StepId))
                Assert.True(controller.IsLoadingNoticeVisible)
                Dim expected As String = RemoteFolderLoadingRules.ReadingText("SZAMEDIA")
                Assert.Equal(expected, controller.LoadingText())
                Assert.Equal(expected, controller.SummaryText())

                Assert.False(controller.ShowLoadingIndicatorIfCurrent(stepScope.StepId))
                Assert.False(controller.ShowLoadingIndicatorIfCurrent(stepScope.StepId + 1))

                controller.CancelActiveStep()
                Assert.True(stepScope.Token.IsCancellationRequested)
            End Using

            Assert.False(controller.IsBusy)
            Assert.False(controller.IsLoadingNoticeVisible)
            Assert.Equal(String.Empty, controller.LoadingText())
        End Using
    End Sub

    <Fact>
    Public Async Function File_count_parity_matches_viewer_filter_and_explains_skipped_files() As Task
        Localization.CurrentCode = "ru"
        Dim supported As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {".jpg", ".png"}
        Dim docs As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {".pdf", ".txt"}
        Dim filterNoDocs As New RemoteFolderFileFilter(supported, docs, includeDocumentsInNavigation:=False)
        Dim share As RemotePeerBrowserShare = MakeShare("SZAMEDIA", "e1", "d1", "r1", "PHOTO")
        Dim res As ResourceDescriptor = MakeResource("r1", "PHOTO", "e1", "d1", ResourceKind.Sftp, "/")

        Dim entriesJunk As New List(Of ResourceEntry)()
        Dim entriesUnknown As New List(Of ResourceEntry)()
        Dim entriesHiddenDoc As New List(Of ResourceEntry)()
        For i As Integer = 1 To 13
            Dim file As ResourceEntry = FileEntry("/p" & i.ToString(System.Globalization.CultureInfo.InvariantCulture) & ".jpg",
                                                  "p" & i.ToString(System.Globalization.CultureInfo.InvariantCulture) & ".jpg")
            entriesJunk.Add(file)
            entriesUnknown.Add(file)
            entriesHiddenDoc.Add(file)
        Next
        entriesJunk.Add(FileEntry("/Thumbs.db", "Thumbs.db"))
        entriesUnknown.Add(FileEntry("/notes.bin", "notes.bin"))
        entriesHiddenDoc.Add(FileEntry("/readme.pdf", "readme.pdf"))

        Dim map As New Dictionary(Of String, DirectoryListing)(StringComparer.Ordinal) From {
            {"/", DirectoryListing.Listed({
                DirEntry("/Junk", "Junk"),
                DirEntry("/Unknown", "Unknown"),
                DirEntry("/HiddenDoc", "HiddenDoc"),
                DirEntry("/OnlyUnknown", "OnlyUnknown")
            })},
            {"/Junk", DirectoryListing.Listed(entriesJunk)},
            {"/Unknown", DirectoryListing.Listed(entriesUnknown)},
            {"/HiddenDoc", DirectoryListing.Listed(entriesHiddenDoc)},
            {"/OnlyUnknown", DirectoryListing.Listed({
                FileEntry("/a.bin", "a.bin"),
                FileEntry("/b.xyz", "b.xyz")
            })}
        }
        Dim host As New FakeBrowseHost With {
            .OpenHandler = Function(s, r) MapConnection(res, map)
        }

        Using controller As New RemotePeerBrowserController({share}, "SZAMEDIA", host, filterNoDocs)
            Assert.True((Await controller.EnterItemAsync(RemotePeerBrowserController.ShareItemKey(share), CancellationToken.None)).Succeeded)

            Assert.True((Await controller.EnterItemAsync(RemotePeerBrowserController.DirItemKey("/Junk"), CancellationToken.None)).Succeeded)
            Assert.Equal(13, controller.CurrentFileCount)
            Assert.Equal(0, controller.CurrentHiddenSummary.UnsupportedCount)
            Assert.Equal(0, controller.CurrentHiddenSummary.HiddenDocumentCount)
            Assert.DoesNotContain(Localization.TF("Файлов неизвестного типа: {0}", 1), controller.SummaryText())

            Assert.True((Await controller.GoUpAsync(CancellationToken.None)).Succeeded)
            Assert.True((Await controller.EnterItemAsync(RemotePeerBrowserController.DirItemKey("/Unknown"), CancellationToken.None)).Succeeded)
            Assert.Equal(13, controller.CurrentFileCount)
            Assert.Equal(1, controller.CurrentHiddenSummary.UnsupportedCount)
            Assert.Contains("13", controller.SummaryText())
            Assert.Contains(Localization.TF("Файлов неизвестного типа: {0}", 1), controller.SummaryText())
            Assert.Contains(Localization.TF("Файлов неизвестного типа: {0}", 1), controller.EmptyListText())

            Assert.True((Await controller.GoUpAsync(CancellationToken.None)).Succeeded)
            Assert.True((Await controller.EnterItemAsync(RemotePeerBrowserController.DirItemKey("/HiddenDoc"), CancellationToken.None)).Succeeded)
            Assert.Equal(13, controller.CurrentFileCount)
            Assert.Equal(1, controller.CurrentHiddenSummary.HiddenDocumentCount)
            Assert.Contains(Localization.TF("Скрыто настройками документов: {0}", 1), controller.SummaryText())

            Assert.True((Await controller.GoUpAsync(CancellationToken.None)).Succeeded)
            Assert.True((Await controller.EnterItemAsync(RemotePeerBrowserController.DirItemKey("/OnlyUnknown"), CancellationToken.None)).Succeeded)
            Assert.Equal(0, controller.CurrentFileCount)
            Assert.Equal(2, controller.CurrentHiddenSummary.UnsupportedCount)
            Assert.DoesNotContain(Localization.T("В этой папке нет файлов и подпапок."), controller.SummaryText())
            Assert.Contains(Localization.TF("Файлов неизвестного типа: {0}", 2), controller.SummaryText())
            Assert.Contains(Localization.TF("Файлов неизвестного типа: {0}", 2), controller.EmptyListText())
        End Using
    End Function

End Class
#End If
