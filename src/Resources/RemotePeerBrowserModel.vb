#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Text.Json

''' <summary>
''' Classification of what a remote folder holds from the viewer's perspective (FMSWIN-1501).
''' </summary>
Friend Enum RemoteFolderContentKind
    Empty = 0
    FoldersOnly = 1
    Mixed = 2
    Refused = 3
End Enum

''' <summary>
''' Safe limits for bounded recursive subfolder walks on remote shares (FMSWIN-1501),
''' keeping a whole remote drive from being read blindly.
''' </summary>
Friend NotInheritable Class RemoteSubfolderPolicy

    Friend Const DefaultMaxDepth As Integer = 3
    Friend Const DefaultMaxFolders As Integer = 64
    Friend Const DefaultMaxEntries As Integer = 2000

    Friend Shared ReadOnly [Default] As New RemoteSubfolderPolicy(DefaultMaxDepth, DefaultMaxFolders, DefaultMaxEntries)

    Friend Sub New(maxDepth As Integer, maxFolders As Integer, maxEntries As Integer)
        If maxDepth < 0 Then Throw New ArgumentOutOfRangeException(NameOf(maxDepth))
        If maxFolders < 1 Then Throw New ArgumentOutOfRangeException(NameOf(maxFolders))
        If maxEntries < 1 Then Throw New ArgumentOutOfRangeException(NameOf(maxEntries))
        Me.MaxDepth = maxDepth
        Me.MaxFolders = maxFolders
        Me.MaxEntries = maxEntries
    End Sub

    Friend ReadOnly Property MaxDepth As Integer
    Friend ReadOnly Property MaxFolders As Integer
    Friend ReadOnly Property MaxEntries As Integer

    Friend Function CanDescend(currentDepth As Integer, foldersVisited As Integer, entriesCollected As Integer) As Boolean
        Return currentDepth < MaxDepth AndAlso foldersVisited < MaxFolders AndAlso entriesCollected < MaxEntries
    End Function

    Friend Function CanCollectEntry(entriesCollected As Integer) As Boolean
        Return entriesCollected < MaxEntries
    End Function

End Class

''' <summary>
''' Pure navigation, breadcrumb, sorting, and classification helpers for browsing folders
''' of a remote peer computer (FMSWIN-1501).
''' Treats both <see cref="ResourceKind.Sftp"/> and <see cref="ResourceKind.Drive"/> as POSIX "/" paths,
''' and SMB/UNC/Local as Windows paths.
''' </summary>
Friend NotInheritable Class RemotePeerBrowserModel

    Friend Const BreadcrumbSeparator As String = " > "

    Private Sub New()
    End Sub

    Friend Shared Function IsPosixKind(kind As ResourceKind) As Boolean
        Return kind = ResourceKind.Sftp OrElse kind = ResourceKind.Drive
    End Function

    Friend Shared Function NormalizePath(kind As ResourceKind, path As String) As String
        If IsPosixKind(kind) Then
            Return FmsConfigReader.CanonicalVirtualPath(path)
        End If
        Return ManagerPathRules.NormalizeLocal(path)
    End Function

    Friend Shared Function EffectiveRoot(kind As ResourceKind, rootPath As String) As String
        If IsPosixKind(kind) AndAlso String.IsNullOrWhiteSpace(rootPath) Then Return "/"
        Return NormalizePath(kind, rootPath)
    End Function

    Friend Shared Function PathsEqual(kind As ResourceKind, a As String, b As String) As Boolean
        Dim na As String = NormalizePath(kind, a)
        Dim nb As String = NormalizePath(kind, b)
        If na Is Nothing OrElse nb Is Nothing Then Return False
        Dim comparison As StringComparison = If(IsPosixKind(kind), StringComparison.Ordinal, StringComparison.OrdinalIgnoreCase)
        Return String.Equals(na, nb, comparison)
    End Function

    Friend Shared Function Contains(kind As ResourceKind, rootPath As String, targetPath As String) As Boolean
        Dim root As String = EffectiveRoot(kind, rootPath)
        Dim target As String = NormalizePath(kind, targetPath)
        If root Is Nothing OrElse target Is Nothing Then Return False
        Dim comparison As StringComparison = If(IsPosixKind(kind), StringComparison.Ordinal, StringComparison.OrdinalIgnoreCase)
        If String.Equals(root, target, comparison) Then Return True
        Dim separator As Char = If(IsPosixKind(kind), "/"c, "\"c)
        Dim prefix As String = If(root.EndsWith(separator), root, root & separator)
        Return target.StartsWith(prefix, comparison)
    End Function

    Friend Shared Function ParentOf(kind As ResourceKind, path As String) As String
        Dim normalized As String = NormalizePath(kind, path)
        If normalized Is Nothing Then Return Nothing
        If IsPosixKind(kind) Then
            If normalized = "/" Then Return Nothing
            Dim slash As Integer = normalized.LastIndexOf("/"c)
            Return If(slash <= 0, "/", normalized.Substring(0, slash))
        End If
        Return ManagerPathRules.ParentOf(kind, normalized)
    End Function

    ''' <summary>
    ''' Returns the parent directory bounded by <paramref name="rootPath"/>, or Nothing when already at
    ''' the share root (so callers step up to the computer's share list) or when the path is invalid/outside root.
    ''' </summary>
    Friend Shared Function ParentPath(kind As ResourceKind, rootPath As String, currentPath As String) As String
        Dim root As String = EffectiveRoot(kind, rootPath)
        Dim current As String = NormalizePath(kind, currentPath)
        If root Is Nothing OrElse current Is Nothing Then Return Nothing
        If Not Contains(kind, root, current) Then Return Nothing
        Dim comparison As StringComparison = If(IsPosixKind(kind), StringComparison.Ordinal, StringComparison.OrdinalIgnoreCase)
        If String.Equals(root, current, comparison) Then Return Nothing
        Dim up As String = ParentOf(kind, current)
        If up Is Nothing OrElse Not Contains(kind, root, up) Then Return Nothing
        If Not IsPosixKind(kind) Then
            If String.Equals(up, root, StringComparison.OrdinalIgnoreCase) Then Return root
            If up.Length > root.Length AndAlso up.StartsWith(root, StringComparison.OrdinalIgnoreCase) Then
                Return root & up.Substring(root.Length)
            End If
        End If
        Return up
    End Function

    Friend Shared Function IsAtShareRoot(kind As ResourceKind, rootPath As String, currentPath As String) As Boolean
        If String.IsNullOrWhiteSpace(currentPath) Then Return True
        Dim root As String = EffectiveRoot(kind, rootPath)
        If root Is Nothing Then Return True
        If PathsEqual(kind, root, currentPath) Then Return True
        Return ParentPath(kind, root, currentPath) Is Nothing
    End Function

    Friend Shared Function ChildPath(kind As ResourceKind, parentDir As String, childName As String) As String
        If String.IsNullOrWhiteSpace(childName) Then Return Nothing
        If childName = "." OrElse childName = ".." Then Return Nothing
        If childName.IndexOf(ChrW(0)) >= 0 Then Return Nothing
        If childName.IndexOf("/"c) >= 0 OrElse childName.IndexOf("\"c) >= 0 Then Return Nothing

        Dim parentNormalized As String = EffectiveRoot(kind, parentDir)
        If parentNormalized Is Nothing Then Return Nothing

        Dim combined As String
        If IsPosixKind(kind) Then
            combined = If(parentNormalized = "/", "/" & childName, parentNormalized.TrimEnd("/"c) & "/" & childName)
        Else
            combined = System.IO.Path.Combine(parentNormalized, childName)
        End If
        Return NormalizePath(kind, combined)
    End Function

    Friend Shared Function RelativeSegments(kind As ResourceKind, rootPath As String, currentPath As String) As IReadOnlyList(Of String)
        If String.IsNullOrWhiteSpace(currentPath) Then Return Array.Empty(Of String)()
        Dim root As String = EffectiveRoot(kind, rootPath)
        Dim current As String = NormalizePath(kind, currentPath)
        If root Is Nothing OrElse current Is Nothing Then Return Array.Empty(Of String)()
        If Not Contains(kind, root, current) Then Return Array.Empty(Of String)()
        Dim comparison As StringComparison = If(IsPosixKind(kind), StringComparison.Ordinal, StringComparison.OrdinalIgnoreCase)
        If String.Equals(root, current, comparison) Then Return Array.Empty(Of String)()

        Dim tail As String = current.Substring(root.Length)
        If IsPosixKind(kind) Then
            Return tail.Split(New Char() {"/"c}, StringSplitOptions.RemoveEmptyEntries)
        End If
        Return tail.Split(New Char() {"\"c, "/"c}, StringSplitOptions.RemoveEmptyEntries)
    End Function

    Friend Shared Function FormatBreadcrumb(computerName As String, shareName As String,
                                            kind As ResourceKind, rootPath As String, currentPath As String) As String
        Return FormatBreadcrumb(computerName, shareName, RelativeSegments(kind, rootPath, currentPath))
    End Function

    Friend Shared Function FormatBreadcrumb(computerName As String, shareName As String,
                                            relativeSegments As IEnumerable(Of String)) As String
        Dim parts As New List(Of String)()
        AddNonEmpty(parts, MyDevicesListModel.ComputerName(computerName))
        AddNonEmpty(parts, shareName)
        If relativeSegments IsNot Nothing Then
            For Each segment As String In relativeSegments
                AddNonEmpty(parts, segment)
            Next
        End If
        Return String.Join(BreadcrumbSeparator, parts)
    End Function

    Private Shared Sub AddNonEmpty(parts As List(Of String), value As String)
        If String.IsNullOrWhiteSpace(value) Then Return
        parts.Add(value.Trim())
    End Sub

    ''' <summary>
    ''' Filters to navigable subdirectories (skipping files, ".", "..", and symbolic links/reparse points)
    ''' and sorts by name case-insensitively with an ordinal tie-breaker.
    ''' </summary>
    Friend Shared Function SelectChildFolders(entries As IEnumerable(Of ResourceEntry)) As IReadOnlyList(Of ResourceEntry)
        If entries Is Nothing Then Return Array.Empty(Of ResourceEntry)()
        Dim result As New List(Of ResourceEntry)()
        For Each item As ResourceEntry In entries
            If item Is Nothing OrElse Not item.IsDirectory OrElse item.IsLink Then Continue For
            If String.IsNullOrEmpty(item.Name) OrElse item.Name = "." OrElse item.Name = ".." Then Continue For
            result.Add(item)
        Next
        result.Sort(Function(a As ResourceEntry, b As ResourceEntry) As Integer
                        Dim cmp As Integer = StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name)
                        If cmp <> 0 Then Return cmp
                        Return StringComparer.Ordinal.Compare(a.Name, b.Name)
                    End Function)
        Return result
    End Function

    ''' <summary>
    ''' Filters <paramref name="entries"/> to sorted immediate child subdirectories of <paramref name="parentDir"/>.
    ''' </summary>
    Friend Shared Function SelectImmediateChildFolders(kind As ResourceKind, parentDir As String,
                                                       entries As IEnumerable(Of ResourceEntry)) As IReadOnlyList(Of ResourceEntry)
        Dim normalizedParent As String = EffectiveRoot(kind, parentDir)
        If normalizedParent Is Nothing OrElse entries Is Nothing Then Return Array.Empty(Of ResourceEntry)()
        Dim candidates As IReadOnlyList(Of ResourceEntry) = SelectChildFolders(entries)
        If candidates.Count = 0 Then Return candidates
        Dim immediate As New List(Of ResourceEntry)(candidates.Count)
        For Each item As ResourceEntry In candidates
            Dim parent As String = ParentOf(kind, item.FullPath)
            If parent IsNot Nothing AndAlso PathsEqual(kind, parent, normalizedParent) Then
                immediate.Add(item)
            End If
        Next
        Return immediate
    End Function

    Friend Shared Function IsRefusal(failure As ResourceFailure) As Boolean
        If failure Is Nothing Then Return False
        If failure.Kind = ResourceFailureKind.Auth Then Return True
        If failure.Kind = ResourceFailureKind.SftpStatus AndAlso failure.StatusCode.HasValue AndAlso failure.StatusCode.Value = 3 Then Return True
        If failure.Kind = ResourceFailureKind.LocalIO AndAlso
           String.Equals(failure.Detail, "access denied", StringComparison.OrdinalIgnoreCase) Then Return True
        Dim driveReason As String = DriveFailures.ReasonOf(failure)
        If driveReason.Length > 0 Then
            Return String.Equals(driveReason, ExchangeDriveRequests.ReasonNotPermitted, StringComparison.Ordinal) OrElse
                   String.Equals(driveReason, ExchangeDriveRequests.ReasonPinRequired, StringComparison.Ordinal)
        End If
        Return False
    End Function

    Friend Shared Function Classify(fileCount As Integer, folderCount As Integer,
                                    Optional refused As Boolean = False) As RemoteFolderContentKind
        If refused Then Return RemoteFolderContentKind.Refused
        If fileCount <= 0 AndAlso folderCount <= 0 Then Return RemoteFolderContentKind.Empty
        If fileCount <= 0 Then Return RemoteFolderContentKind.FoldersOnly
        Return RemoteFolderContentKind.Mixed
    End Function

    Friend Shared Function Classify(listing As DirectoryListing) As RemoteFolderContentKind
        If listing Is Nothing Then Return RemoteFolderContentKind.Empty
        If listing.Outcome = DirectoryOutcome.Denied OrElse IsRefusal(listing.Failure) Then
            Return RemoteFolderContentKind.Refused
        End If
        If listing.Outcome <> DirectoryOutcome.Listed Then Return RemoteFolderContentKind.Empty

        Dim fileCount As Integer = 0
        If listing.Entries IsNot Nothing Then
            For Each item As ResourceEntry In listing.Entries
                If item IsNot Nothing AndAlso Not item.IsDirectory Then fileCount += 1
            Next
        End If
        Dim folderCount As Integer = SelectChildFolders(listing.Entries).Count
        Return Classify(fileCount, folderCount, refused:=False)
    End Function

End Class

''' <summary>
''' Shared delayed-loading constants and copy for remote folder reads in the picker and viewer (FMSWIN-1537).
''' </summary>
Friend NotInheritable Class RemoteFolderLoadingRules

    Friend Const IndicatorDelayMs As Integer = 500

    Private Sub New()
    End Sub

    Friend Shared Function TargetName(descriptor As ResourceDescriptor) As String
        If descriptor Is Nothing Then Return String.Empty
        If Not String.IsNullOrWhiteSpace(descriptor.ExchangeDeviceName) Then
            Dim cleanName As String = MyDevicesListModel.ComputerName(descriptor.ExchangeDeviceName)
            If cleanName.Length > 0 Then Return cleanName
        End If
        If Not String.IsNullOrWhiteSpace(descriptor.DisplayName) Then Return descriptor.DisplayName.Trim()
        If Not String.IsNullOrWhiteSpace(descriptor.Host) Then Return descriptor.Host.Trim()
        Return String.Empty
    End Function

    Friend Shared Function ReadingText(targetName As String) As String
        If String.IsNullOrWhiteSpace(targetName) Then Return Localization.T("Читаю папку..")
        Return Localization.TF("Читаю папку на {0}..", Localization.LtrValue(targetName.Trim()))
    End Function

End Class

''' <summary>
''' Snapshot of the viewer's media-extension filter so the remote folder picker counts the exact same
''' eligible files as the viewer and reports skipped hidden-document or unknown-type files (FMSWIN-1537).
''' </summary>
Friend NotInheritable Class RemoteFolderFileFilter

    Friend Sub New(supportedExtensions As ISet(Of String),
                   documentExtensions As ISet(Of String),
                   includeDocumentsInNavigation As Boolean)
        Me.SupportedExtensions = supportedExtensions
        Me.DocumentExtensions = documentExtensions
        Me.IncludeDocumentsInNavigation = includeDocumentsInNavigation
    End Sub

    Friend ReadOnly Property SupportedExtensions As ISet(Of String)
    Friend ReadOnly Property DocumentExtensions As ISet(Of String)
    Friend ReadOnly Property IncludeDocumentsInNavigation As Boolean

    Friend Sub ClassifyEntries(entries As IEnumerable(Of ResourceEntry),
                               ByRef eligibleCount As Integer,
                               ByRef hiddenSummary As EmptyFolderHiddenSummary)
        eligibleCount = 0
        hiddenSummary = EmptyFolderHiddenSummary.Empty
        If entries Is Nothing Then Return

        Dim excludedNames As List(Of String) = Nothing
        For Each entry As ResourceEntry In entries
            If entry Is Nothing OrElse entry.IsDirectory Then Continue For
            If MediaBrowsing.IsJunk(entry.Name) Then Continue For
            If SupportedExtensions Is Nothing OrElse MediaBrowsing.IsEligible(entry.Name, SupportedExtensions) Then
                eligibleCount += 1
            Else
                If excludedNames Is Nothing Then excludedNames = New List(Of String)()
                excludedNames.Add(entry.Name)
            End If
        Next

        If excludedNames IsNot Nothing Then
            hiddenSummary = EmptyStateRules.CountHidden(
                excludedNames,
                SupportedExtensions,
                DocumentExtensions,
                IncludeDocumentsInNavigation,
                includeArchives:=False)
        End If
    End Sub

    Friend Shared Function AppendSkippedNotes(baseText As String, hiddenSummary As EmptyFolderHiddenSummary) As String
        Dim parts As New List(Of String)(3)
        If Not String.IsNullOrEmpty(baseText) Then parts.Add(baseText)
        If hiddenSummary.HasHiddenDocuments Then
            parts.Add(Localization.TF("Скрыто настройками документов: {0}", hiddenSummary.HiddenDocumentCount))
        End If
        If hiddenSummary.HasUnsupportedFiles Then
            parts.Add(Localization.TF("Файлов неизвестного типа: {0}", hiddenSummary.UnsupportedCount))
        End If
        Return String.Join(" ", parts)
    End Function

End Class

''' <summary>
''' Last opened location for one remote peer computer (FMSWIN-1501).
''' </summary>
Friend NotInheritable Class ViewerPeerLocation
    Public Property EntryId As String = ""
    Public Property DeviceId As String = ""
    Public Property ResourceId As String = ""
    Public Property RemotePath As String = ""
    Public Property IncludeSubfolders As Boolean
End Class

''' <summary>
''' Per-computer last-place persistence in the SZA\FastMediaSorter registry hive (FMSWIN-1501).
''' Excluded from <c>LogPackage.SafeSettingNames</c> and <c>ModernViewerPreferences</c> (default profile export)
''' as personal path data, matching <c>FileManagerPlaceSorts</c>; kept in <c>ProfileResetScope.KeptNames</c>.
''' </summary>
Friend NotInheritable Class ViewerPeerLocationStore

    Friend Const Value_Name As String = "ViewerPeerLastLocations"
    Friend Const MaxEntries As Integer = 128
    Friend Const MaxJsonChars As Integer = 256 * 1024

    Private Sub New()
    End Sub

    Friend Shared Function KeyOf(entryId As String, deviceId As String) As String
        If String.IsNullOrWhiteSpace(entryId) OrElse String.IsNullOrWhiteSpace(deviceId) Then Return ""
        Dim e As String = entryId.Trim().ToLowerInvariant()
        Dim d As String = deviceId.Trim().ToLowerInvariant()
        Return e.Length.ToString(CultureInfo.InvariantCulture) & ":" & e & "|" &
               d.Length.ToString(CultureInfo.InvariantCulture) & ":" & d
    End Function

    Friend Shared Function TryLoad(entryId As String, deviceId As String) As ViewerPeerLocation
        Return TryLoad(entryId, deviceId, AddressOf ResourceRegistry.HiveRead)
    End Function

    Friend Shared Function TryLoad(entryId As String, deviceId As String,
                                   readValue As Func(Of String, String)) As ViewerPeerLocation
        If readValue Is Nothing Then Return Nothing
        Dim key As String = KeyOf(entryId, deviceId)
        If key.Length = 0 Then Return Nothing
        Dim map As Dictionary(Of String, ViewerPeerLocation) = Parse(readValue(Value_Name))
        Dim found As ViewerPeerLocation = Nothing
        If map.TryGetValue(key, found) Then Return found
        Return Nothing
    End Function

    Friend Shared Sub Save(entryId As String, deviceId As String, resourceId As String,
                           remotePath As String, includeSubfolders As Boolean)
        Save(entryId, deviceId, resourceId, remotePath, includeSubfolders,
             AddressOf ResourceRegistry.HiveRead, AddressOf ResourceRegistry.HiveWrite)
    End Sub

    Friend Shared Sub Save(entryId As String, deviceId As String, resourceId As String,
                           remotePath As String, includeSubfolders As Boolean,
                           readValue As Func(Of String, String),
                           writeValue As Action(Of String, String))
        If readValue Is Nothing OrElse writeValue Is Nothing Then Return
        Dim key As String = KeyOf(entryId, deviceId)
        If key.Length = 0 OrElse String.IsNullOrWhiteSpace(resourceId) Then Return
        Dim safePath As String = If(remotePath, "")
        If Not IsSafeRemotePath(safePath) Then Return

        Dim map As Dictionary(Of String, ViewerPeerLocation) = Parse(readValue(Value_Name))
        map(key) = New ViewerPeerLocation With {
            .EntryId = entryId.Trim(),
            .DeviceId = deviceId.Trim(),
            .ResourceId = resourceId.Trim(),
            .RemotePath = safePath,
            .IncludeSubfolders = includeSubfolders
        }
        If map.Count > MaxEntries Then
            Dim excess As List(Of String) = map.Keys.
                Where(Function(k As String) Not String.Equals(k, key, StringComparison.Ordinal)).
                Take(map.Count - MaxEntries).ToList()
            For Each victim As String In excess
                map.Remove(victim)
            Next
        End If
        writeValue(Value_Name, Serialize(map))
    End Sub

    Friend Shared Sub Forget(entryId As String, deviceId As String)
        Forget(entryId, deviceId, AddressOf ResourceRegistry.HiveRead, AddressOf ResourceRegistry.HiveWrite)
    End Sub

    Friend Shared Sub Forget(entryId As String, deviceId As String,
                             readValue As Func(Of String, String),
                             writeValue As Action(Of String, String))
        If readValue Is Nothing OrElse writeValue Is Nothing Then Return
        Dim key As String = KeyOf(entryId, deviceId)
        If key.Length = 0 Then Return
        Dim map As Dictionary(Of String, ViewerPeerLocation) = Parse(readValue(Value_Name))
        If map.Remove(key) Then
            writeValue(Value_Name, Serialize(map))
        End If
    End Sub

    Friend Shared Function Parse(raw As String) As Dictionary(Of String, ViewerPeerLocation)
        Dim result As New Dictionary(Of String, ViewerPeerLocation)(StringComparer.Ordinal)
        If String.IsNullOrWhiteSpace(raw) OrElse raw.Length > MaxJsonChars Then Return result
        Try
            Using doc As JsonDocument = JsonDocument.Parse(raw)
                If doc.RootElement.ValueKind <> JsonValueKind.Object Then Return result
                For Each prop As JsonProperty In doc.RootElement.EnumerateObject()
                    If result.Count >= MaxEntries Then Exit For
                    If prop.Value.ValueKind <> JsonValueKind.Object Then Continue For
                    Try
                        Dim item As ViewerPeerLocation = JsonSerializer.Deserialize(Of ViewerPeerLocation)(prop.Value.GetRawText())
                        If item Is Nothing Then Continue For
                        Dim key As String = KeyOf(item.EntryId, item.DeviceId)
                        If key.Length = 0 OrElse String.IsNullOrWhiteSpace(item.ResourceId) Then Continue For
                        Dim safePath As String = If(item.RemotePath, "")
                        If Not IsSafeRemotePath(safePath) Then Continue For
                        item.EntryId = item.EntryId.Trim()
                        item.DeviceId = item.DeviceId.Trim()
                        item.ResourceId = item.ResourceId.Trim()
                        item.RemotePath = safePath
                        result(key) = item
                    Catch
                        ' Skip malformed individual entry and keep valid ones.
                    End Try
                Next
            End Using
        Catch
            Return New Dictionary(Of String, ViewerPeerLocation)(StringComparer.Ordinal)
        End Try
        Return result
    End Function

    Friend Shared Function Serialize(map As IDictionary(Of String, ViewerPeerLocation)) As String
        If map Is Nothing OrElse map.Count = 0 Then Return "{}"
        Return JsonSerializer.Serialize(map)
    End Function

    Private Shared Function IsSafeRemotePath(path As String) As Boolean
        If String.IsNullOrEmpty(path) Then Return True
        If path.IndexOf(ChrW(0)) >= 0 Then Return False
        For Each segment As String In path.Split("/"c, "\"c)
            If segment = ".." Then Return False
        Next
        Return True
    End Function

End Class
#End If
