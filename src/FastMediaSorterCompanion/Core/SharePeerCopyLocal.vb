#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Concurrent
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks

' FMSWIN-1513: Local root lookup, REMOTE-CONTROL 0.38 rule 33 canonical confinement, copy-only atomic .part
' writer with exact byte-count verification, flush, non-overwriting FreeNameRule placement, and .part cleanup.
' Never deletes any source file. Zero MessageBox/Clipboard/exception-message leaks.

Friend Enum SharePeerCopyLocalRole
    Source = 0
    Destination = 1
End Enum

''' <summary>Resolved local shared root metadata for a peer-copy operation.</summary>
Friend NotInheritable Class SharePeerCopyLocalRoot

    Public ReadOnly Property ResourceId As String
    Public ReadOnly Property ShareName As String
    Public ReadOnly Property HostPath As String
    Public ReadOnly Property IsReadOnly As Boolean
    Public ReadOnly Property HasAccessPin As Boolean
    Public ReadOnly Property IsLocallyAuthorizedForPin As Boolean
    Public ReadOnly Property IsStillShared As Boolean

    Friend Sub New(resourceId As String,
                   shareName As String,
                   hostPath As String,
                   isReadOnly As Boolean,
                   hasAccessPin As Boolean,
                   Optional isLocallyAuthorizedForPin As Boolean = False,
                   Optional isStillShared As Boolean = True)
        Me.ResourceId = If(resourceId, String.Empty)
        Me.ShareName = If(shareName, String.Empty)
        Me.HostPath = If(hostPath, String.Empty)
        Me.IsReadOnly = isReadOnly
        Me.HasAccessPin = hasAccessPin
        Me.IsLocallyAuthorizedForPin = isLocallyAuthorizedForPin
        Me.IsStillShared = isStillShared
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(SharePeerCopyLocalRoot)
    End Function

End Class

''' <summary>Typed outcome for local root resolution, confinement, and atomic placement.</summary>
Friend NotInheritable Class SharePeerCopyLocalResult(Of T)

    Public ReadOnly Property Ok As Boolean
    Public ReadOnly Property Value As T
    Public ReadOnly Property Reason As String

    Private Sub New(ok As Boolean, value As T, reason As String)
        Me.Ok = ok
        Me.Value = value
        Me.Reason = If(reason, String.Empty)
    End Sub

    Friend Shared Function Success(value As T) As SharePeerCopyLocalResult(Of T)
        Return New SharePeerCopyLocalResult(Of T)(True, value, String.Empty)
    End Function

    Friend Shared Function Fail(reason As String) As SharePeerCopyLocalResult(Of T)
        Return New SharePeerCopyLocalResult(Of T)(False, Nothing, reason)
    End Function

    Public Overrides Function ToString() As String
        Return NameOf(SharePeerCopyLocalResult(Of T))
    End Function

End Class

''' <summary>Lookup seam mapping a local <c>resourceId</c> to the worker's currently shared root and cloud state.</summary>
Friend Interface ISharePeerCopyLocalRootCatalog

    Function FindByResourceId(resourceId As String) As SharePeerCopyLocalRoot
    Function IsResourceStillShared(resourceId As String) As Boolean
    Function IsCloudDriveBlocked(path As String) As Boolean

End Interface

''' <summary>Default local root catalog backed by <see cref="ExchangeProducerState"/>, served <see cref="ShareFolder"/>s,
''' <see cref="ShareRootParamsStore"/>, <see cref="CloudDriveDetector"/>, and <see cref="PersonalOfferedStore"/>.</summary>
Friend NotInheritable Class SharePeerCopyLocalRootCatalog
    Implements ISharePeerCopyLocalRootCatalog

    Private ReadOnly _getProducerState As Func(Of ExchangeProducerState)
    Private ReadOnly _getServedFolders As Func(Of IReadOnlyList(Of ShareFolder))
    Private ReadOnly _getRootParams As Func(Of String, ShareRootParams)
    Private ReadOnly _cloudKeyOf As Func(Of String, String)
    Private ReadOnly _getAllowedClouds As Func(Of HashSet(Of String))
    Private ReadOnly _isLocalPinAuthorized As Func(Of String, Boolean)

    Friend Sub New(getProducerState As Func(Of ExchangeProducerState),
                   getServedFolders As Func(Of IReadOnlyList(Of ShareFolder)),
                   Optional getRootParams As Func(Of String, ShareRootParams) = Nothing,
                   Optional cloudKeyOf As Func(Of String, String) = Nothing,
                   Optional getAllowedClouds As Func(Of HashSet(Of String)) = Nothing,
                   Optional isLocalPinAuthorized As Func(Of String, Boolean) = Nothing)
        _getProducerState = getProducerState
        _getServedFolders = getServedFolders
        _getRootParams = If(getRootParams IsNot Nothing, getRootParams, New Func(Of String, ShareRootParams)(Function(hostPath) ShareRootParamsStore.GetFor(hostPath)))
        _cloudKeyOf = If(cloudKeyOf IsNot Nothing, cloudKeyOf, New Func(Of String, String)(AddressOf CloudDriveDetector.KeyOf))
        _getAllowedClouds = If(getAllowedClouds IsNot Nothing, getAllowedClouds, New Func(Of HashSet(Of String))(Function() PersonalOfferedStore.CreateDefault().LoadAllowedClouds()))
        _isLocalPinAuthorized = isLocalPinAuthorized
    End Sub

    Public Function FindByResourceId(resourceId As String) As SharePeerCopyLocalRoot Implements ISharePeerCopyLocalRootCatalog.FindByResourceId
        If String.IsNullOrEmpty(resourceId) OrElse _getProducerState Is Nothing OrElse _getServedFolders Is Nothing Then
            Return Nothing
        End If
        Dim state As ExchangeProducerState = _getProducerState.Invoke()
        If state Is Nothing OrElse state.Entries Is Nothing Then Return Nothing

        Dim shareName As String = Nothing
        For Each pair As KeyValuePair(Of String, ExchangeProducerEntry) In state.Entries
            If pair.Value IsNot Nothing AndAlso String.Equals(pair.Value.ResourceId, resourceId, StringComparison.Ordinal) Then
                shareName = pair.Key
                Exit For
            End If
        Next
        If String.IsNullOrEmpty(shareName) Then Return Nothing

        Dim folders As IReadOnlyList(Of ShareFolder) = _getServedFolders.Invoke()
        If folders Is Nothing Then Return Nothing
        Dim folder As ShareFolder = folders.FirstOrDefault(
            Function(f) f IsNot Nothing AndAlso f.IsFmsOwned AndAlso String.Equals(f.name, shareName, StringComparison.Ordinal))
        If folder Is Nothing OrElse String.IsNullOrWhiteSpace(folder.hostPath) Then Return Nothing

        Dim params As ShareRootParams = If(_getRootParams.Invoke(folder.hostPath), New ShareRootParams())
        Dim isReadOnly As Boolean = folder.[readOnly] OrElse Not params.IsWritable()
        Dim hasPin As Boolean = folder.pinProtected OrElse
                                Not String.IsNullOrEmpty(folder.accessPin) OrElse
                                Not String.IsNullOrEmpty(params.AccessPin)
        Dim pinAuthorized As Boolean = hasPin AndAlso _isLocalPinAuthorized IsNot Nothing AndAlso _isLocalPinAuthorized.Invoke(resourceId)
        Return New SharePeerCopyLocalRoot(resourceId, shareName, folder.hostPath, isReadOnly, hasPin, pinAuthorized, True)
    End Function

    Public Function IsResourceStillShared(resourceId As String) As Boolean Implements ISharePeerCopyLocalRootCatalog.IsResourceStillShared
        Dim root As SharePeerCopyLocalRoot = FindByResourceId(resourceId)
        Return root IsNot Nothing AndAlso root.IsStillShared
    End Function

    Public Function IsCloudDriveBlocked(path As String) As Boolean Implements ISharePeerCopyLocalRootCatalog.IsCloudDriveBlocked
        Dim driveRoot As String = TryGetDriveRoot(path)
        If driveRoot.Length = 0 Then Return False
        Dim cloudKey As String = String.Empty
        Try
            cloudKey = If(_cloudKeyOf.Invoke(driveRoot), String.Empty)
        Catch ex As Exception
            Return False
        End Try
        If cloudKey.Length = 0 Then Return False
        Dim allowed As HashSet(Of String) = _getAllowedClouds.Invoke()
        Return allowed Is Nothing OrElse Not allowed.Contains(cloudKey)
    End Function

    Friend Shared Function TryGetDriveRoot(path As String) As String
        If String.IsNullOrWhiteSpace(path) Then Return String.Empty
        Dim normalized As String = PersonalOfferedPathGuard.NormalizePath(path)
        If normalized.Length = 0 Then Return String.Empty
        Try
            Dim root As String = System.IO.Path.GetPathRoot(normalized)
            If String.IsNullOrEmpty(root) Then Return String.Empty
            If root.Length = 2 AndAlso root(1) = ":"c Then root &= "\"
            Return root
        Catch ex As Exception
            Return String.Empty
        End Try
    End Function

End Class

''' <summary>Rule 33 canonical full-path confinement checker enforcing secret-store exclusion,
''' reparse-point/symlink/junction escape rejection across every ancestor and leaf, cloud-drive gating,
''' read-only destination denial, and local access-PIN refusal.</summary>
Friend NotInheritable Class SharePeerCopyLocalConfinement

    Private ReadOnly _secretRoots As IReadOnlyList(Of String)
    Private ReadOnly _resolveLink As Func(Of String, String)
    Private ReadOnly _cloudKeyOf As Func(Of String, String)
    Private ReadOnly _allowedClouds As Func(Of HashSet(Of String))

    Friend Sub New(Optional secretRoots As IReadOnlyList(Of String) = Nothing,
                   Optional resolveLink As Func(Of String, String) = Nothing,
                   Optional cloudKeyOf As Func(Of String, String) = Nothing,
                   Optional allowedClouds As Func(Of HashSet(Of String)) = Nothing)
        _secretRoots = If(secretRoots, PersonalOfferedPathGuard.ProtectedSecretStoreRoots())
        _resolveLink = If(resolveLink, AddressOf ResolveRealFileSystemLink)
        _cloudKeyOf = cloudKeyOf
        _allowedClouds = allowedClouds
    End Sub

    Friend Function ResolveRoot(catalog As ISharePeerCopyLocalRootCatalog,
                                 resourceId As String,
                                 role As SharePeerCopyLocalRole) As SharePeerCopyLocalResult(Of String)
        If catalog Is Nothing OrElse String.IsNullOrEmpty(resourceId) Then
            Return SharePeerCopyLocalResult(Of String).Fail(RemoteControlPeerCopyReasons.ResourceNotFound)
        End If
        Dim root As SharePeerCopyLocalRoot = catalog.FindByResourceId(resourceId)
        If root Is Nothing OrElse Not root.IsStillShared OrElse String.IsNullOrWhiteSpace(root.HostPath) Then
            Return SharePeerCopyLocalResult(Of String).Fail(RemoteControlPeerCopyReasons.ResourceNotFound)
        End If

        Dim denied As String = DeniedReason(role)
        If root.HasAccessPin AndAlso Not root.IsLocallyAuthorizedForPin Then
            Return SharePeerCopyLocalResult(Of String).Fail(RemoteControlPeerCopyReasons.PinRequired)
        End If
        If role = SharePeerCopyLocalRole.Destination AndAlso root.IsReadOnly Then
            Return SharePeerCopyLocalResult(Of String).Fail(RemoteControlPeerCopyReasons.DestinationDenied)
        End If

        Dim canonicalRoot As String = String.Empty
        Dim refusal As PersonalOfferedPathRefusal = PersonalOfferedPathRefusal.None
        If Not PersonalOfferedPathGuard.ValidateOfferedRoot(root.HostPath, canonicalRoot, refusal, _secretRoots, _resolveLink) Then
            Return SharePeerCopyLocalResult(Of String).Fail(denied)
        End If

        ' Fail closed if any ancestor or leaf of the root itself is an unresolvable reparse point.
        If HasUnresolvableReparsePoint(root.HostPath) OrElse HasUnresolvableReparsePoint(canonicalRoot) Then
            Return SharePeerCopyLocalResult(Of String).Fail(denied)
        End If

        If IsCloudBlocked(catalog, root.HostPath) OrElse IsCloudBlocked(catalog, canonicalRoot) Then
            Return SharePeerCopyLocalResult(Of String).Fail(denied)
        End If

        If Not Directory.Exists(canonicalRoot) Then
            Return SharePeerCopyLocalResult(Of String).Fail(RemoteControlPeerCopyReasons.ResourceNotFound)
        End If

        Return SharePeerCopyLocalResult(Of String).Success(canonicalRoot)
    End Function

    Friend Function ResolveConfinedPath(rootCanonical As String,
                                        relativePosixPath As String,
                                        role As SharePeerCopyLocalRole,
                                        Optional mustExist As Boolean = False,
                                        Optional catalog As ISharePeerCopyLocalRootCatalog = Nothing) As SharePeerCopyLocalResult(Of String)
        Dim denied As String = DeniedReason(role)
        Dim normRoot As String = PersonalOfferedPathGuard.NormalizePath(rootCanonical)
        If normRoot.Length = 0 Then
            Return SharePeerCopyLocalResult(Of String).Fail(denied)
        End If
        If Not RemoteControlPeerCopyValidation.IsValidRelativePath(relativePosixPath) Then
            Return SharePeerCopyLocalResult(Of String).Fail(denied)
        End If
        If PersonalOfferedPathGuard.ContainsParentTraversalSegment(relativePosixPath) Then
            Return SharePeerCopyLocalResult(Of String).Fail(denied)
        End If

        Dim combined As String = If(String.IsNullOrEmpty(relativePosixPath),
                                    normRoot,
                                    Path.Combine(normRoot, relativePosixPath.Replace("/"c, "\"c)))
        If HasUnresolvableReparsePoint(combined) Then
            Return SharePeerCopyLocalResult(Of String).Fail(denied)
        End If

        Dim canonicalCandidate As String = String.Empty
        If Not PersonalOfferedPathGuard.TryResolveCanonicalPath(combined, canonicalCandidate, _resolveLink) Then
            Return SharePeerCopyLocalResult(Of String).Fail(denied)
        End If
        If Not PersonalOfferedPathGuard.IsPathAllowed(New String() {normRoot}, combined, _secretRoots, _resolveLink) Then
            Return SharePeerCopyLocalResult(Of String).Fail(denied)
        End If
        If Not PersonalOfferedPathGuard.IsSameOrDescendant(canonicalCandidate, normRoot) Then
            Return SharePeerCopyLocalResult(Of String).Fail(denied)
        End If
        If IsCloudBlocked(catalog, combined) OrElse IsCloudBlocked(catalog, canonicalCandidate) Then
            Return SharePeerCopyLocalResult(Of String).Fail(denied)
        End If

        If mustExist Then
            Dim exists As Boolean = Directory.Exists(canonicalCandidate) OrElse File.Exists(canonicalCandidate)
            If Not exists Then
                Return SharePeerCopyLocalResult(Of String).Fail(
                    If(role = SharePeerCopyLocalRole.Source,
                       RemoteControlPeerCopyReasons.SourceNotFound,
                       RemoteControlPeerCopyReasons.DestinationDenied))
            End If
        End If

        Return SharePeerCopyLocalResult(Of String).Success(canonicalCandidate)
    End Function

    Friend Function IsCloudBlocked(catalog As ISharePeerCopyLocalRootCatalog, path As String) As Boolean
        If _cloudKeyOf IsNot Nothing Then
            Dim driveRoot As String = SharePeerCopyLocalRootCatalog.TryGetDriveRoot(path)
            If driveRoot.Length > 0 Then
                Dim key As String = String.Empty
                Try
                    key = If(_cloudKeyOf.Invoke(driveRoot), String.Empty)
                Catch ex As Exception
                    Return False
                End Try
                If key.Length > 0 Then
                    Dim allowed As HashSet(Of String) = If(_allowedClouds Is Nothing, Nothing, _allowedClouds.Invoke())
                    Return allowed Is Nothing OrElse Not allowed.Contains(key)
                End If
            End If
            Return False
        End If
        Return catalog IsNot Nothing AndAlso catalog.IsCloudDriveBlocked(path)
    End Function

    ''' <summary>Checks every ancestor and leaf along <paramref name="rawPath"/> for a reparse point whose
    ''' target cannot be resolved; fails closed when detected.</summary>
    Private Function HasUnresolvableReparsePoint(rawPath As String) As Boolean
        Dim normalized As String = PersonalOfferedPathGuard.NormalizePath(rawPath)
        If normalized.Length = 0 Then Return True
        Dim driveRoot As String = String.Empty
        Try
            driveRoot = Path.GetPathRoot(normalized)
        Catch ex As Exception
            Return True
        End Try
        If String.IsNullOrEmpty(driveRoot) Then Return True
        Dim rest As String = normalized.Substring(driveRoot.Length)
        If rest.Length = 0 Then Return False

        Dim prefix As String = driveRoot
        For Each segment As String In rest.Split({"\"c}, StringSplitOptions.RemoveEmptyEntries)
            prefix = Path.Combine(prefix, segment)
            If IsReparsePointOnDisk(prefix) Then
                Dim target As String = String.Empty
                Try
                    target = If(_resolveLink.Invoke(prefix), String.Empty)
                Catch ex As Exception
                    Return True
                End Try
                If target.Length = 0 Then Return True
            End If
        Next
        Return False
    End Function

    Friend Shared Function IsReparsePointOnDisk(path As String) As Boolean
        Try
            Dim attrs As FileAttributes = File.GetAttributes(path)
            Return (attrs And FileAttributes.ReparsePoint) = FileAttributes.ReparsePoint
        Catch ex As Exception When TypeOf ex Is FileNotFoundException OrElse
                                   TypeOf ex Is DirectoryNotFoundException OrElse
                                   TypeOf ex Is PathTooLongException OrElse
                                   TypeOf ex Is ArgumentException OrElse
                                   TypeOf ex Is NotSupportedException
            Return False
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Return True
        End Try
    End Function

    Friend Shared Function IsValidWindowsFileName(name As String) As Boolean
        If String.IsNullOrEmpty(name) Then Return False
        If String.Equals(name, ".", StringComparison.Ordinal) OrElse String.Equals(name, "..", StringComparison.Ordinal) Then Return False
        Dim lastChar As Char = name(name.Length - 1)
        If lastChar = "."c OrElse lastChar = " "c Then Return False
        For Each ch As Char In name
            Dim code As Integer = AscW(ch)
            If code < &H20 OrElse "<>:""/\|?*".IndexOf(ch) >= 0 Then Return False
        Next
        Dim dot As Integer = name.IndexOf("."c)
        Dim stem As String = If(dot >= 0, name.Substring(0, dot), name)
        stem = stem.TrimEnd(" "c).ToUpperInvariant()
        Select Case stem
            Case "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$", "CLOCK$"
                Return False
        End Select
        If stem.Length = 4 AndAlso (stem.StartsWith("COM", StringComparison.Ordinal) OrElse stem.StartsWith("LPT", StringComparison.Ordinal)) Then
            Dim suffix As Char = stem(3)
            If (suffix >= "1"c AndAlso suffix <= "9"c) OrElse suffix = ChrW(&HB9) OrElse suffix = ChrW(&HB2) OrElse suffix = ChrW(&HB3) Then
                Return False
            End If
        End If
        Return True
    End Function

    Private Shared Function ResolveRealFileSystemLink(segmentPath As String) As String
        Try
            If Directory.Exists(segmentPath) Then
                Dim info As New DirectoryInfo(segmentPath)
                Dim target As FileSystemInfo = info.ResolveLinkTarget(returnFinalTarget:=True)
                If target IsNot Nothing Then Return target.FullName
            ElseIf File.Exists(segmentPath) Then
                Dim info As New FileInfo(segmentPath)
                Dim target As FileSystemInfo = info.ResolveLinkTarget(returnFinalTarget:=True)
                If target IsNot Nothing Then Return target.FullName
            End If
        Catch ex As Exception When TypeOf ex Is IOException OrElse
                                   TypeOf ex Is UnauthorizedAccessException OrElse
                                   TypeOf ex Is ArgumentException OrElse
                                   TypeOf ex Is NotSupportedException
        End Try
        Return String.Empty
    End Function

    Private Shared Function DeniedReason(role As SharePeerCopyLocalRole) As String
        Return If(role = SharePeerCopyLocalRole.Source,
                  RemoteControlPeerCopyReasons.SourceDenied,
                  RemoteControlPeerCopyReasons.DestinationDenied)
    End Function

End Class

''' <summary>Tracks active temporary <c>.part</c> files for one job so cancel/abort/error deletes all residue.</summary>
Friend NotInheritable Class SharePeerCopyPartTracker

    Private ReadOnly _gate As New Object()
    Private ReadOnly _paths As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

    Friend Sub Register(partPath As String)
        If String.IsNullOrEmpty(partPath) Then Return
        SyncLock _gate
            _paths.Add(partPath)
        End SyncLock
    End Sub

    Friend Sub Unregister(partPath As String)
        If String.IsNullOrEmpty(partPath) Then Return
        SyncLock _gate
            _paths.Remove(partPath)
        End SyncLock
    End Sub

    Friend ReadOnly Property ActiveCount As Integer
        Get
            SyncLock _gate
                Return _paths.Count
            End SyncLock
        End Get
    End Property

    Friend Sub CleanupAll()
        Dim snapshot As String()
        SyncLock _gate
            snapshot = _paths.ToArray()
            _paths.Clear()
        End SyncLock
        For Each partPath As String In snapshot
            TryDeleteQuietly(partPath)
        Next
    End Sub

    Friend Shared Sub TryDeleteQuietly(path As String)
        If String.IsNullOrEmpty(path) Then Return
        Try
            If File.Exists(path) Then File.Delete(path)
        Catch ex As Exception
        End Try
    End Sub

End Class

''' <summary>Outcome of an atomic local file commit.</summary>
Friend NotInheritable Class SharePeerCopyCommitInfo

    Public ReadOnly Property FinalPath As String
    Public ReadOnly Property FinalName As String
    Public ReadOnly Property BytesWritten As Long

    Friend Sub New(finalPath As String, finalName As String, bytesWritten As Long)
        Me.FinalPath = finalPath
        Me.FinalName = finalName
        Me.BytesWritten = bytesWritten
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(SharePeerCopyCommitInfo)
    End Function

End Class

''' <summary>Atomic copy-only local file writer: writes <c>.part</c>, flushes buffered writes, verifies exact byte count,
''' commits to a non-overwriting <c>name (2).ext</c> target via <see cref="FreeNameRule"/>, and removes <c>.part</c> on any failure.</summary>
Friend NotInheritable Class SharePeerCopyAtomicWriter

    Private Const DiskFullHResult As Integer = &H80070070
    Private Const DiskFullNtfsHResult As Integer = &H80070027
    Private Const MaxMoveAttempts As Integer = 64

    Private Shared ReadOnly DirectoryLocks As New ConcurrentDictionary(Of String, Object)(StringComparer.OrdinalIgnoreCase)

    Private Sub New()
    End Sub

    Friend Shared Async Function WriteAndCommitAsync(
        confinement As SharePeerCopyLocalConfinement,
        rootCanonical As String,
        targetDirCanonical As String,
        wantedFileName As String,
        expectedBytes As Long,
        writePayloadAsync As Func(Of Stream, CancellationToken, Task(Of Long)),
        tracker As SharePeerCopyPartTracker,
        ct As CancellationToken,
        Optional catalog As ISharePeerCopyLocalRootCatalog = Nothing,
        Optional beforeCommitCheck As Func(Of String) = Nothing,
        Optional lastWriteUtc As Nullable(Of DateTime) = Nothing,
        Optional lastWriteUtcAtCommit As Func(Of Nullable(Of DateTime)) = Nothing) As Task(Of SharePeerCopyLocalResult(Of SharePeerCopyCommitInfo))

        If confinement Is Nothing OrElse writePayloadAsync Is Nothing Then
            Return SharePeerCopyLocalResult(Of SharePeerCopyCommitInfo).Fail(RemoteControlPeerCopyReasons.CopyFailed)
        End If
        If Not RemoteControlPeerCopyValidation.IsValidItemName(wantedFileName) OrElse
           Not SharePeerCopyLocalConfinement.IsValidWindowsFileName(wantedFileName) Then
            Return SharePeerCopyLocalResult(Of SharePeerCopyCommitInfo).Fail(RemoteControlPeerCopyReasons.DestinationDenied)
        End If

        Dim dirCheck As SharePeerCopyLocalResult(Of String) = confinement.ResolveConfinedPath(
            rootCanonical, MakeRelativePosix(rootCanonical, targetDirCanonical), SharePeerCopyLocalRole.Destination, False, catalog)
        If Not dirCheck.Ok Then
            Return SharePeerCopyLocalResult(Of SharePeerCopyCommitInfo).Fail(dirCheck.Reason)
        End If

        Dim safeDir As String = dirCheck.Value
        Try
            Directory.CreateDirectory(safeDir)
        Catch ex As UnauthorizedAccessException
            Return SharePeerCopyLocalResult(Of SharePeerCopyCommitInfo).Fail(RemoteControlPeerCopyReasons.DestinationDenied)
        Catch ex As IOException
            Return SharePeerCopyLocalResult(Of SharePeerCopyCommitInfo).Fail(ClassifyIoFailure(ex))
        End Try

        Dim partName As String = ".fms-peercopy-" & Guid.NewGuid().ToString("N") & ".part"
        Dim partPath As String = Path.Combine(safeDir, partName)
        tracker?.Register(partPath)
        Dim committed As Boolean = False
        Try
            Dim bytesWritten As Long = 0
            Using fs As New FileStream(partPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 131072, useAsync:=True)
                bytesWritten = Await writePayloadAsync.Invoke(fs, ct).ConfigureAwait(False)
                ct.ThrowIfCancellationRequested()
                Await fs.FlushAsync(ct).ConfigureAwait(False)
            End Using

            ct.ThrowIfCancellationRequested()
            If expectedBytes >= 0 AndAlso bytesWritten <> expectedBytes Then
                Return SharePeerCopyLocalResult(Of SharePeerCopyCommitInfo).Fail(RemoteControlPeerCopyReasons.CopyFailed)
            End If

            ' Re-verify directory confinement and live root/policy state before moving into place (rule 33).
            Dim commitDirCheck As SharePeerCopyLocalResult(Of String) = confinement.ResolveConfinedPath(
                rootCanonical, MakeRelativePosix(rootCanonical, safeDir), SharePeerCopyLocalRole.Destination, True, catalog)
            If Not commitDirCheck.Ok Then
                Return SharePeerCopyLocalResult(Of SharePeerCopyCommitInfo).Fail(commitDirCheck.Reason)
            End If
            If beforeCommitCheck IsNot Nothing Then
                Dim abortReason As String = beforeCommitCheck.Invoke()
                If Not String.IsNullOrEmpty(abortReason) Then
                    Return SharePeerCopyLocalResult(Of SharePeerCopyCommitInfo).Fail(abortReason)
                End If
            End If

            ' The payload writer may have restarted on a changed source, so the date is read after it.
            If lastWriteUtcAtCommit IsNot Nothing Then lastWriteUtc = lastWriteUtcAtCommit.Invoke()
            If lastWriteUtc.HasValue Then
                Dim utc As DateTime = lastWriteUtc.Value
                If utc.Kind = DateTimeKind.Local Then
                    utc = utc.ToUniversalTime()
                ElseIf utc.Kind = DateTimeKind.Unspecified Then
                    utc = DateTime.SpecifyKind(utc, DateTimeKind.Utc)
                End If
                If SharePeerCopySshNetSession.IsValidSftpTimestamp(utc) Then
                    Try
                        File.SetLastWriteTimeUtc(partPath, utc)
                    Catch ex As Exception When TypeOf ex Is IOException OrElse
                                               TypeOf ex Is UnauthorizedAccessException OrElse
                                               TypeOf ex Is ArgumentOutOfRangeException
                    End Try
                End If
            End If

            Dim dirLock As Object = DirectoryLocks.GetOrAdd(safeDir, Function(k) New Object())
            Dim finalPath As String = Nothing
            Dim finalName As String = Nothing
            SyncLock dirLock
                For attempt As Integer = 1 To MaxMoveAttempts
                    Dim candidatePath As String = ChooseFreePath(safeDir, wantedFileName)
                    If String.IsNullOrEmpty(candidatePath) OrElse
                       Not IsConfinedChildPath(confinement, rootCanonical, safeDir, candidatePath, catalog) Then
                        Return SharePeerCopyLocalResult(Of SharePeerCopyCommitInfo).Fail(RemoteControlPeerCopyReasons.DestinationDenied)
                    End If
                    Dim candidateName As String = Path.GetFileName(candidatePath)
                    Try
                        File.Move(partPath, candidatePath, overwrite:=False)
                        finalPath = candidatePath
                        finalName = candidateName
                        committed = True
                        Exit For
                    Catch ex As IOException When File.Exists(candidatePath) OrElse Directory.Exists(candidatePath)
                        ' Concurrent writer claimed this name; retry with next FreeNameRule suffix.
                    End Try
                Next
            End SyncLock

            If Not committed OrElse String.IsNullOrEmpty(finalPath) Then
                Return SharePeerCopyLocalResult(Of SharePeerCopyCommitInfo).Fail(RemoteControlPeerCopyReasons.CopyFailed)
            End If
            tracker?.Unregister(partPath)
            Return SharePeerCopyLocalResult(Of SharePeerCopyCommitInfo).Success(
                New SharePeerCopyCommitInfo(finalPath, finalName, bytesWritten))
        Catch ex As OperationCanceledException
            Throw
        Catch ex As UnauthorizedAccessException
            Return SharePeerCopyLocalResult(Of SharePeerCopyCommitInfo).Fail(RemoteControlPeerCopyReasons.DestinationDenied)
        Catch ex As IOException
            Return SharePeerCopyLocalResult(Of SharePeerCopyCommitInfo).Fail(ClassifyIoFailure(ex))
        Finally
            If Not committed Then
                tracker?.Unregister(partPath)
                SharePeerCopyPartTracker.TryDeleteQuietly(partPath)
            End If
        End Try
    End Function

    Friend Shared Function AllocateDestinationFolder(
        confinement As SharePeerCopyLocalConfinement,
        rootCanonical As String,
        targetDirCanonical As String,
        wantedFolderName As String,
        Optional catalog As ISharePeerCopyLocalRootCatalog = Nothing) As SharePeerCopyLocalResult(Of String)

        If confinement Is Nothing OrElse
           Not RemoteControlPeerCopyValidation.IsValidItemName(wantedFolderName) OrElse
           Not SharePeerCopyLocalConfinement.IsValidWindowsFileName(wantedFolderName) Then
            Return SharePeerCopyLocalResult(Of String).Fail(RemoteControlPeerCopyReasons.DestinationDenied)
        End If
        Dim dirCheck As SharePeerCopyLocalResult(Of String) = confinement.ResolveConfinedPath(
            rootCanonical, MakeRelativePosix(rootCanonical, targetDirCanonical), SharePeerCopyLocalRole.Destination, False, catalog)
        If Not dirCheck.Ok Then Return SharePeerCopyLocalResult(Of String).Fail(dirCheck.Reason)

        Dim safeDir As String = dirCheck.Value
        Dim dirLock As Object = DirectoryLocks.GetOrAdd(safeDir, Function(k) New Object())
        SyncLock dirLock
            Try
                Directory.CreateDirectory(safeDir)
                Dim chosenPath As String = ChooseFreePath(safeDir, wantedFolderName)
                If String.IsNullOrEmpty(chosenPath) OrElse
                   Not IsConfinedChildPath(confinement, rootCanonical, safeDir, chosenPath, catalog) Then
                    Return SharePeerCopyLocalResult(Of String).Fail(RemoteControlPeerCopyReasons.DestinationDenied)
                End If
                Directory.CreateDirectory(chosenPath)
                Return SharePeerCopyLocalResult(Of String).Success(Path.GetFileName(chosenPath))
            Catch ex As UnauthorizedAccessException
                Return SharePeerCopyLocalResult(Of String).Fail(RemoteControlPeerCopyReasons.DestinationDenied)
            Catch ex As IOException
                Return SharePeerCopyLocalResult(Of String).Fail(ClassifyIoFailure(ex))
            End Try
        End SyncLock
    End Function

    Friend Shared Function ChooseFreePath(folder As String, wantedName As String) As String
        If Not SharePeerCopyLocalConfinement.IsValidWindowsFileName(wantedName) Then Return String.Empty
        Dim direct As String = Path.Combine(folder, wantedName)
        If Not File.Exists(direct) AndAlso Not Directory.Exists(direct) Then Return direct
        Return FreeNameRule.Find(folder, wantedName,
                                 Function(parent, name) Path.Combine(parent, name),
                                 Function(candidate) File.Exists(candidate) OrElse Directory.Exists(candidate),
                                 Nothing)
    End Function

    Private Shared Function IsConfinedChildPath(confinement As SharePeerCopyLocalConfinement,
                                                rootCanonical As String,
                                                safeDir As String,
                                                candidatePath As String,
                                                catalog As ISharePeerCopyLocalRootCatalog) As Boolean
        If String.IsNullOrEmpty(candidatePath) OrElse Not Path.IsPathFullyQualified(candidatePath) Then Return False
        Dim parentDir As String = Path.GetDirectoryName(candidatePath)
        Dim normParent As String = PersonalOfferedPathGuard.NormalizePath(parentDir)
        Dim normSafeDir As String = PersonalOfferedPathGuard.NormalizePath(safeDir)
        If normParent.Length = 0 OrElse normSafeDir.Length = 0 Then Return False
        If Not String.Equals(normParent, normSafeDir, StringComparison.OrdinalIgnoreCase) Then Return False
        If SharePeerCopyLocalConfinement.IsReparsePointOnDisk(candidatePath) Then Return False
        Return confinement.ResolveConfinedPath(
            rootCanonical,
            MakeRelativePosix(rootCanonical, candidatePath),
            SharePeerCopyLocalRole.Destination,
            False,
            catalog).Ok
    End Function

    Friend Shared Function ClassifyIoFailure(ex As IOException) As String
        If ex Is Nothing Then Return RemoteControlPeerCopyReasons.CopyFailed
        If ex.HResult = DiskFullHResult OrElse ex.HResult = DiskFullNtfsHResult Then
            Return RemoteControlPeerCopyReasons.DiskFull
        End If
        Return RemoteControlPeerCopyReasons.CopyFailed
    End Function

    Friend Shared Function MakeRelativePosix(rootCanonical As String, fullPath As String) As String
        Dim normRoot As String = PersonalOfferedPathGuard.NormalizePath(rootCanonical)
        Dim normFull As String = PersonalOfferedPathGuard.NormalizePath(fullPath)
        If normRoot.Length = 0 OrElse normFull.Length = 0 Then Return ".."
        If String.Equals(normRoot, normFull, StringComparison.OrdinalIgnoreCase) Then Return String.Empty
        Dim prefix As String = If(normRoot.EndsWith("\", StringComparison.Ordinal), normRoot, normRoot & "\")
        If Not normFull.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) Then Return ".."
        Return normFull.Substring(prefix.Length).Replace("\"c, "/"c)
    End Function

End Class
#End If
