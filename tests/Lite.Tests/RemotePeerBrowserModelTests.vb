#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Threading
Imports Xunit

''' <summary>
''' Unit coverage for FMSWIN-1501: remote folder browse model, bounded subfolder policy,
''' ResourceSession subdirectory retention, and per-computer last-place persistence.
''' </summary>
<Collection("ResourceRouting")>
Public Class RemotePeerBrowserModelTests
    Implements IDisposable

    Private ReadOnly workDir As String
    Private ReadOnly cacheRoot As String

    Public Sub New()
        workDir = Path.Combine(Path.GetTempPath(), "fms-peer-browse-" & Guid.NewGuid().ToString("N"))
        cacheRoot = Path.Combine(workDir, "remote-cache")
        Directory.CreateDirectory(cacheRoot)
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        Try
            If Directory.Exists(workDir) Then Directory.Delete(workDir, recursive:=True)
        Catch
        End Try
    End Sub

    ' ------------------------------------------------------------ classification ----

    <Fact>
    Public Sub Classify_Distinguishes_folders_only_mixed_empty_and_refused()
        Assert.Equal(RemoteFolderContentKind.FoldersOnly, RemotePeerBrowserModel.Classify(0, 3))
        Assert.Equal(RemoteFolderContentKind.Mixed, RemotePeerBrowserModel.Classify(2, 1))
        Assert.Equal(RemoteFolderContentKind.Mixed, RemotePeerBrowserModel.Classify(4, 0))
        Assert.Equal(RemoteFolderContentKind.Empty, RemotePeerBrowserModel.Classify(0, 0))
        Assert.Equal(RemoteFolderContentKind.Refused, RemotePeerBrowserModel.Classify(5, 2, refused:=True))

        Dim foldersOnly As DirectoryListing = DirectoryListing.Listed(New ResourceEntry() {
            DirEntry("/Films", "Films"),
            DirEntry("/Photos", "Photos"),
            DirEntry("/link", "link", isLink:=True),
            DirEntry("/.", ".")
        })
        Assert.Equal(RemoteFolderContentKind.FoldersOnly, RemotePeerBrowserModel.Classify(foldersOnly))

        Dim mixed As DirectoryListing = DirectoryListing.Listed(New ResourceEntry() {
            FileEntry("/a.jpg", "a.jpg"),
            DirEntry("/sub", "sub")
        })
        Assert.Equal(RemoteFolderContentKind.Mixed, RemotePeerBrowserModel.Classify(mixed))

        Dim emptyOrLinksOnly As DirectoryListing = DirectoryListing.Listed(New ResourceEntry() {
            DirEntry("/link", "link", isLink:=True),
            DirEntry("/..", "..")
        })
        Assert.Equal(RemoteFolderContentKind.Empty, RemotePeerBrowserModel.Classify(emptyOrLinksOnly))

        Assert.Equal(RemoteFolderContentKind.Refused, RemotePeerBrowserModel.Classify(DirectoryListing.Denied()))
        Assert.Equal(RemoteFolderContentKind.Refused, RemotePeerBrowserModel.Classify(DirectoryListing.Failed(New ResourceFailure(ResourceFailureKind.Auth))))
        Assert.Equal(RemoteFolderContentKind.Refused, RemotePeerBrowserModel.Classify(DirectoryListing.Failed(DriveFailures.FromReason(ExchangeDriveRequests.ReasonNotPermitted))))
        Assert.Equal(RemoteFolderContentKind.Refused, RemotePeerBrowserModel.Classify(DirectoryListing.Failed(DriveFailures.FromReason(ExchangeDriveRequests.ReasonPinRequired))))
    End Sub

    ' ------------------------------------------------------------ breadcrumb / Up / sorting ----

    <Fact>
    Public Sub Breadcrumb_and_Up_navigation_handle_Sftp_Drive_and_Smb()
        Assert.Equal("SZAMEDIA > sz840gb > Films",
                     RemotePeerBrowserModel.FormatBreadcrumb("SZAMEDIA", "sz840gb", ResourceKind.Sftp, "/media", "/media/Films"))
        Assert.Equal("SZAMEDIA > sz840gb",
                     RemotePeerBrowserModel.FormatBreadcrumb("SZAMEDIA", "sz840gb", ResourceKind.Sftp, "/media", "/media"))
        Assert.Equal("SZAMEDIA",
                     RemotePeerBrowserModel.FormatBreadcrumb("SZAMEDIA", "", ResourceKind.Sftp, "/", "/"))

        Assert.Equal("/media", RemotePeerBrowserModel.ParentPath(ResourceKind.Sftp, "/media", "/media/Films"))
        Assert.Equal("/media/Films", RemotePeerBrowserModel.ParentPath(ResourceKind.Sftp, "/media", "/media/Films/2026"))
        Assert.Null(RemotePeerBrowserModel.ParentPath(ResourceKind.Sftp, "/media", "/media"))
        Assert.True(RemotePeerBrowserModel.IsAtShareRoot(ResourceKind.Sftp, "/media", "/media"))
        Assert.False(RemotePeerBrowserModel.IsAtShareRoot(ResourceKind.Sftp, "/media", "/media/Films"))
        Assert.Null(RemotePeerBrowserModel.ParentPath(ResourceKind.Sftp, "/media", "/media/../etc"))
        Assert.Null(RemotePeerBrowserModel.ParentPath(ResourceKind.Sftp, "/media", "/media2/sub"))

        ' Drive uses POSIX "/" paths.
        Assert.Equal("W25 > Photos > 2026",
                     RemotePeerBrowserModel.FormatBreadcrumb("W25", "Photos", ResourceKind.Drive, "/", "/2026"))
        Assert.Equal("/", RemotePeerBrowserModel.ParentPath(ResourceKind.Drive, "/", "/2026"))
        Assert.Null(RemotePeerBrowserModel.ParentPath(ResourceKind.Drive, "/", "/"))
        Assert.Equal("/2026/Summer", RemotePeerBrowserModel.ChildPath(ResourceKind.Drive, "/2026", "Summer"))
        Assert.Null(RemotePeerBrowserModel.ChildPath(ResourceKind.Drive, "/2026", ".."))
        Assert.Null(RemotePeerBrowserModel.ChildPath(ResourceKind.Drive, "/2026", "a/b"))

        ' SMB uses Windows paths with case-insensitive containment.
        Assert.Equal("SZAMEDIA > sz840gb > Films > 2026",
                     RemotePeerBrowserModel.FormatBreadcrumb("SZAMEDIA", "sz840gb", ResourceKind.Smb, "\\srv\share", "\\srv\share\Films\2026"))
        Assert.Equal("\\srv\share\Films", RemotePeerBrowserModel.ParentPath(ResourceKind.Smb, "\\srv\share", "\\SRV\SHARE\Films\2026"))
        Assert.Null(RemotePeerBrowserModel.ParentPath(ResourceKind.Smb, "\\srv\share", "\\srv\share"))
    End Sub

    <Fact>
    Public Sub SelectChildFolders_sorts_by_name_and_skips_dots_files_and_links()
        Dim entries As ResourceEntry() = {
            FileEntry("/r/a.jpg", "a.jpg"),
            DirEntry("/r/zeta", "zeta"),
            DirEntry("/r/Alpha", "Alpha"),
            DirEntry("/r/beta", "beta"),
            DirEntry("/r/alpha", "alpha"),
            DirEntry("/r/symlink", "symlink", isLink:=True),
            DirEntry("/r/.", "."),
            DirEntry("/r/..", "..")
        }
        Dim sorted As IReadOnlyList(Of ResourceEntry) = RemotePeerBrowserModel.SelectChildFolders(entries)
        Assert.Equal(New String() {"Alpha", "alpha", "beta", "zeta"}, sorted.Select(Function(e) e.Name).ToArray())
    End Sub

    ' ------------------------------------------------------------ bounded cap enforcement ----

    <Fact>
    Public Sub RemoteSubfolderPolicy_defaults_and_validation()
        Dim p As RemoteSubfolderPolicy = RemoteSubfolderPolicy.Default
        Assert.Equal(3, p.MaxDepth)
        Assert.Equal(64, p.MaxFolders)
        Assert.Equal(2000, p.MaxEntries)
        Assert.True(p.CanDescend(0, 1, 0))
        Assert.False(p.CanDescend(3, 1, 0))
        Assert.False(p.CanDescend(0, 64, 0))
        Assert.False(p.CanDescend(0, 1, 2000))
        Assert.Throws(Of ArgumentOutOfRangeException)(Function() New RemoteSubfolderPolicy(-1, 1, 1))
        Assert.Throws(Of ArgumentOutOfRangeException)(Function() New RemoteSubfolderPolicy(0, 0, 1))
        Assert.Throws(Of ArgumentOutOfRangeException)(Function() New RemoteSubfolderPolicy(0, 1, 0))
        Assert.Throws(Of ArgumentOutOfRangeException)(
            Function() New SftpProvider(New ResourceDescriptor With {.Host = "h", .RootPath = "/"}, "pw", Nothing, maxListingFolders:=0))
    End Sub

    <Fact>
    Public Sub SftpProvider_WalkDirectoryBounded_enforces_depth_folder_and_entry_caps_and_skips_links_and_denied_children()
        Dim tree As New Dictionary(Of String, List(Of ResourceEntry))(StringComparer.Ordinal) From {
            {"/", New List(Of ResourceEntry) From {
                DirEntry("/a", "a"),
                DirEntry("/b", "b"),
                DirEntry("/denied", "denied"),
                DirEntry("/link", "link", isLink:=True),
                FileEntry("/root.jpg", "root.jpg")
            }},
            {"/a", New List(Of ResourceEntry) From {
                DirEntry("/a/deep1", "deep1"),
                FileEntry("/a/1.jpg", "1.jpg")
            }},
            {"/a/deep1", New List(Of ResourceEntry) From {
                DirEntry("/a/deep1/deep2", "deep2"),
                FileEntry("/a/deep1/2.jpg", "2.jpg")
            }},
            {"/a/deep1/deep2", New List(Of ResourceEntry) From {
                FileEntry("/a/deep1/deep2/3.jpg", "3.jpg")
            }},
            {"/b", New List(Of ResourceEntry) From {
                FileEntry("/b/b1.jpg", "b1.jpg")
            }},
            {"/link", New List(Of ResourceEntry) From {
                FileEntry("/link/never.jpg", "never.jpg")
            }}
        }

        Dim reader As Func(Of String, Integer, Action(Of ResourceEntry), CancellationToken, SftpProvider.DirectoryReadOutcome) =
            Function(dir As String, remaining As Integer, onEntry As Action(Of ResourceEntry), token As CancellationToken) As SftpProvider.DirectoryReadOutcome
                If dir = "/denied" Then Throw New ResourceFailureException(New ResourceFailure(ResourceFailureKind.SftpStatus, 3, "permission denied"))
                Dim out As New SftpProvider.DirectoryReadOutcome()
                Dim list As List(Of ResourceEntry) = Nothing
                If Not tree.TryGetValue(dir, list) Then Return out
                Dim added As Integer = 0
                For Each item As ResourceEntry In list
                    If added >= remaining Then
                        out.Truncated = True
                        Exit For
                    End If
                    added += 1
                    onEntry(item)
                Next
                Return out
            End Function

        ' Depth cap = 1 stops before /a/deep1/deep2 and marks Truncated.
        Dim depthResults As New List(Of ResourceEntry)()
        Dim depthOutcome = SftpProvider.WalkDirectoryBounded("/", True, maxDepth:=1, maxFolders:=10, maxEntries:=100,
                                                             reader, depthResults, CancellationToken.None,
                                                             AddressOf SftpProvider.IsSkippableSubfolderFailure)
        Assert.True(depthOutcome.Truncated)
        Assert.Contains(depthResults, Function(e) e.FullPath = "/a/1.jpg")
        Assert.DoesNotContain(depthResults, Function(e) e.FullPath = "/a/deep1/2.jpg")
        Assert.DoesNotContain(depthResults, Function(e) e.FullPath = "/link/never.jpg")

        ' Folder cap = 2 visits root + /a only.
        Dim folderResults As New List(Of ResourceEntry)()
        Dim folderOutcome = SftpProvider.WalkDirectoryBounded("/", True, maxDepth:=5, maxFolders:=2, maxEntries:=100,
                                                              reader, folderResults, CancellationToken.None,
                                                              AddressOf SftpProvider.IsSkippableSubfolderFailure)
        Assert.True(folderOutcome.Truncated)
        Assert.Equal(2, folderOutcome.FoldersVisited)
        Assert.Contains(folderResults, Function(e) e.FullPath = "/a/1.jpg")
        Assert.DoesNotContain(folderResults, Function(e) e.FullPath = "/b/b1.jpg")

        ' Entry cap = 3 stops cleanly and sets Truncated.
        Dim entryResults As New List(Of ResourceEntry)()
        Dim entryOutcome = SftpProvider.WalkDirectoryBounded("/", True, maxDepth:=5, maxFolders:=10, maxEntries:=3,
                                                             reader, entryResults, CancellationToken.None,
                                                             AddressOf SftpProvider.IsSkippableSubfolderFailure)
        Assert.True(entryOutcome.Truncated)
        Assert.Equal(3, entryResults.Count)

        ' Non-recursive visits root only.
        Dim flatResults As New List(Of ResourceEntry)()
        Dim flatOutcome = SftpProvider.WalkDirectoryBounded("/", False, maxDepth:=5, maxFolders:=10, maxEntries:=100,
                                                            reader, flatResults, CancellationToken.None,
                                                            AddressOf SftpProvider.IsSkippableSubfolderFailure)
        Assert.Equal(1, flatOutcome.FoldersVisited)
        Assert.False(flatOutcome.Truncated)

        ' Root refusal propagates.
        Assert.Throws(Of ResourceFailureException)(
            Sub() SftpProvider.WalkDirectoryBounded("/denied", False, 1, 5, 10, reader, New List(Of ResourceEntry)(),
                                                    CancellationToken.None, AddressOf SftpProvider.IsSkippableSubfolderFailure))
    End Sub

    ' ------------------------------------------------------------ ResourceSession.Subdirectories & bounded walk ----

    <Fact>
    Public Sub ResourceSession_retains_immediate_subdirectories_without_polluting_Entries()
        Dim provider As New ResourceTestProvider(Path.Combine(workDir, "mixed"))
        provider.PutFile("/drive/a.jpg", New Byte(9) {})
        provider.CreateDirectory("/drive/Zebra")
        provider.CreateDirectory("/drive/Alpha")
        provider.PutFile("/drive/Alpha/nested.jpg", New Byte(9) {})

        Dim desc As New ResourceDescriptor With {.Id = "r1", .Kind = ResourceKind.Sftp, .Host = "h", .RootPath = "/drive"}
        Using session As New ResourceSession(desc, provider, RemoteCacheStore.CreateSessionUnder(cacheRoot), 1024L * 1024L)
            session.LoadListing("/drive", CancellationToken.None)
            Assert.Single(session.Entries)
            Assert.Equal("a.jpg", session.Entries(0).Name)
            Assert.Equal(New String() {"Alpha", "Zebra"}, session.Subdirectories.Select(Function(d) d.Name).ToArray())
            Assert.False(session.SubfolderCapReached)
        End Using

        ' Folders-only root keeps Entries empty and populates Subdirectories.
        Dim foldersOnly As New ResourceTestProvider(Path.Combine(workDir, "folders-only"))
        foldersOnly.CreateDirectory("/root/Photos")
        foldersOnly.CreateDirectory("/root/Films")
        Using session As New ResourceSession(desc, foldersOnly, RemoteCacheStore.CreateSessionUnder(cacheRoot), 1024L * 1024L)
            session.LoadListing("/root", CancellationToken.None)
            Assert.Empty(session.Entries)
            Assert.Equal(New String() {"Films", "Photos"}, session.Subdirectories.Select(Function(d) d.Name).ToArray())
        End Using
    End Sub

    <Fact>
    Public Sub ResourceSession_bounded_LoadListing_walks_IManagerDirectoryProvider_with_caps_and_refusals()
        Dim fake As New FakeDirectoryProvider(ResourceKind.Smb)
        fake.SetListing("\\srv\share", DirectoryListing.Listed(New ResourceEntry() {
            DirEntry("\\srv\share\B", "B"),
            DirEntry("\\srv\share\A", "A"),
            DirEntry("\\srv\share\Refused", "Refused"),
            DirEntry("\\srv\share\LinkDir", "LinkDir", isLink:=True)
        }))
        fake.SetListing("\\srv\share\A", DirectoryListing.Listed(New ResourceEntry() {
            FileEntry("\\srv\share\A\1.jpg", "1.jpg"),
            DirEntry("\\srv\share\A\Sub", "Sub")
        }))
        fake.SetListing("\\srv\share\A\Sub", DirectoryListing.Listed(New ResourceEntry() {
            FileEntry("\\srv\share\A\Sub\deep.jpg", "deep.jpg")
        }))
        fake.SetListing("\\srv\share\B", DirectoryListing.Listed(New ResourceEntry() {
            FileEntry("\\srv\share\B\2.jpg", "2.jpg")
        }))
        fake.SetListing("\\srv\share\Refused", DirectoryListing.Denied())
        fake.SetListing("\\srv\share\LinkDir", DirectoryListing.Listed(New ResourceEntry() {
            FileEntry("\\srv\share\LinkDir\skip.jpg", "skip.jpg")
        }))

        Dim desc As New ResourceDescriptor With {.Id = "smb1", .Kind = ResourceKind.Smb, .RootPath = "\\srv\share"}
        Using session As New ResourceSession(desc, fake, "", 0)
            Dim policy As New RemoteSubfolderPolicy(maxDepth:=1, maxFolders:=10, maxEntries:=100)
            session.LoadListing("\\srv\share", includeSubfolders:=True, CancellationToken.None, policy:=policy)

            Assert.True(session.IncludedSubfolders)
            Assert.True(session.SubfolderCapReached)
            Assert.Equal(New String() {"A", "B", "Refused"}, session.Subdirectories.Select(Function(d) d.Name).ToArray())
            Assert.Equal(New String() {"1.jpg", "2.jpg"}, session.Entries.Select(Function(e) e.Name).OrderBy(Function(n) n).ToArray())
        End Using

        ' Denied root throws.
        Dim deniedFake As New FakeDirectoryProvider(ResourceKind.Smb)
        deniedFake.SetListing("\\srv\secret", DirectoryListing.Denied())
        Using session As New ResourceSession(desc, deniedFake, "", 0)
            Assert.Throws(Of ResourceFailureException)(
                Sub() session.LoadListing("\\srv\secret", includeSubfolders:=False, CancellationToken.None))
        End Using
    End Sub

    ' ------------------------------------------------------------ per-computer last-place store ----

    <Fact>
    Public Sub ViewerPeerLocationStore_roundtrips_per_computer_and_tolerates_corrupt_data()
        Dim hive As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        Dim readVal As Func(Of String, String) = Function(name As String) As String
                                                     Dim value As String = Nothing
                                                     Return If(hive.TryGetValue(name, value), value, "")
                                                 End Function
        Dim writeVal As Action(Of String, String) = Sub(name As String, value As String) hive(name) = value

        ' Missing data.
        Assert.Null(ViewerPeerLocationStore.TryLoad("entry1", "dev1", readVal))

        ' Save two computers independently.
        ViewerPeerLocationStore.Save("entry1", "dev1", "res-a", "/Films/2026", True, readVal, writeVal)
        ViewerPeerLocationStore.Save("entry1", "dev2", "res-b", "/Photos", False, readVal, writeVal)
        ViewerPeerLocationStore.Save("entry2", "dev1", "res-c", "/Music", True, readVal, writeVal)

        Dim a As ViewerPeerLocation = ViewerPeerLocationStore.TryLoad("ENTRY1", "DEV1", readVal)
        Assert.NotNull(a)
        Assert.Equal("res-a", a.ResourceId)
        Assert.Equal("/Films/2026", a.RemotePath)
        Assert.True(a.IncludeSubfolders)

        Dim b As ViewerPeerLocation = ViewerPeerLocationStore.TryLoad("entry1", "dev2", readVal)
        Assert.NotNull(b)
        Assert.Equal("res-b", b.ResourceId)
        Assert.Equal("/Photos", b.RemotePath)
        Assert.False(b.IncludeSubfolders)

        ' Traversal path is refused.
        ViewerPeerLocationStore.Save("entry1", "dev1", "res-bad", "/../etc", False, readVal, writeVal)
        Assert.Equal("res-a", ViewerPeerLocationStore.TryLoad("entry1", "dev1", readVal).ResourceId)

        ' Forget removes only target computer.
        ViewerPeerLocationStore.Forget("entry1", "dev2", readVal, writeVal)
        Assert.Null(ViewerPeerLocationStore.TryLoad("entry1", "dev2", readVal))
        Assert.NotNull(ViewerPeerLocationStore.TryLoad("entry2", "dev1", readVal))

        ' Corrupt JSON, wrong root type, and oversized payload return Nothing cleanly.
        hive(ViewerPeerLocationStore.Value_Name) = "{not-json"
        Assert.Null(ViewerPeerLocationStore.TryLoad("entry1", "dev1", readVal))
        hive(ViewerPeerLocationStore.Value_Name) = "[]"
        Assert.Null(ViewerPeerLocationStore.TryLoad("entry1", "dev1", readVal))
        hive(ViewerPeerLocationStore.Value_Name) = New String("x"c, ViewerPeerLocationStore.MaxJsonChars + 1)
        Assert.Null(ViewerPeerLocationStore.TryLoad("entry1", "dev1", readVal))

        ' Saving after corruption recovers cleanly.
        ViewerPeerLocationStore.Save("entry1", "dev1", "res-recovered", "/Recovered", True, readVal, writeVal)
        Dim recovered As ViewerPeerLocation = ViewerPeerLocationStore.TryLoad("entry1", "dev1", readVal)
        Assert.NotNull(recovered)
        Assert.Equal("res-recovered", recovered.ResourceId)
    End Sub

    <Fact>
    Public Sub ViewerPeerLastLocations_is_kept_and_excluded_from_logs_and_default_export()
        Assert.True(ProfileResetScope.IsKeptName(ViewerPeerLocationStore.Value_Name))
        Assert.False(ProfileResetScope.IsResetName(ViewerPeerLocationStore.Value_Name))
        Assert.DoesNotContain(ViewerPeerLocationStore.Value_Name, LogPackage.SafeSettingNames)
        Assert.DoesNotContain(ViewerPeerLocationStore.Value_Name,
                              ModernViewerPreferences.WritableProperties().Select(Function(p) p.Name))
    End Sub

    ' ------------------------------------------------------------ helpers ----

    Private Shared Function DirEntry(fullPath As String, name As String, Optional isLink As Boolean = False) As ResourceEntry
        Return New ResourceEntry With {.FullPath = fullPath, .Name = name, .IsDirectory = True, .IsLink = isLink}
    End Function

    Private Shared Function FileEntry(fullPath As String, name As String) As ResourceEntry
        Return New ResourceEntry With {.FullPath = fullPath, .Name = name, .Length = 123, .IsDirectory = False}
    End Function

    <Fact>
    Public Sub FormatBreadcrumb_and_TargetName_strip_program_suffix_from_computer_name()
        Assert.Equal("SZAMEDIA > sza8ext > MEDIA > MOV > _Show",
                     RemotePeerBrowserModel.FormatBreadcrumb("SZAMEDIA - Fast Media Sorter & Sharing for Windows", "sza8ext", ResourceKind.Sftp, "/", "/MEDIA/MOV/_Show"))
        Assert.Equal("MARK > PHOTO > 2002",
                     RemotePeerBrowserModel.FormatBreadcrumb("MARK (просмотрщик)", "PHOTO", ResourceKind.Sftp, "/", "/2002"))
        Assert.Equal("SZAMEDIA", RemoteFolderLoadingRules.TargetName(New ResourceDescriptor With {
            .ExchangeDeviceName = "SZAMEDIA - Fast Media Sorter & Sharing for Windows", .DisplayName = "PHOTO", .Host = "192.0.2.10"}))
    End Sub

    Private NotInheritable Class FakeDirectoryProvider
        Implements IFileSystemProvider
        Implements IManagerDirectoryProvider

        Private ReadOnly _kind As ResourceKind
        Private ReadOnly _listings As New Dictionary(Of String, DirectoryListing)(StringComparer.OrdinalIgnoreCase)

        Friend Sub New(kind As ResourceKind)
            _kind = kind
        End Sub

        Friend Sub SetListing(dirPath As String, listing As DirectoryListing)
            _listings(dirPath) = listing
        End Sub

        Public ReadOnly Property Kind As ResourceKind Implements IFileSystemProvider.Kind
            Get
                Return _kind
            End Get
        End Property

        Public ReadOnly Property Capabilities As ProviderCapabilities Implements IFileSystemProvider.Capabilities
            Get
                Return New ProviderCapabilities(canWrite:=False, canDelete:=False, canRename:=False,
                                                canCreateFolder:=False, needsMaterialisation:=False)
            End Get
        End Property

        Public Function ListEntries(dirPath As String, ct As CancellationToken) As IReadOnlyList(Of ResourceEntry) Implements IFileSystemProvider.ListEntries
            Return Array.Empty(Of ResourceEntry)()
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

        Public Function ListChildren(dirPath As String, ct As CancellationToken) As DirectoryListing Implements IManagerDirectoryProvider.ListChildren
            Dim found As DirectoryListing = Nothing
            If _listings.TryGetValue(dirPath, found) Then Return found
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

End Class
#End If
