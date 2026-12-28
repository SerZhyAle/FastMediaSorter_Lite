Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>P10a state of the personal-mode offered-folders list (REMOTE-CONTROL 0.29 rule 33).</summary>
Friend Enum PersonalOfferedStateKind
    ''' <summary>No local edit has been made: every fixed and removable ready drive is offered automatically
    ''' and newly plugged drives are added automatically.</summary>
    Untouched = 0
    ''' <summary>User-curated list (from first local edit or preserved pre-link shares): newly plugged drives
    ''' are surfaced inside offered-new-drive-offer and are not added automatically.</summary>
    Edited = 1
End Enum

''' <summary>One entry in the personal-mode offered drives/folders list.</summary>
Friend NotInheritable Class PersonalOfferedEntry
    Public Property HostPath As String = ""
    Public Property Name As String = ""
    Public Property IsReadOnly As Boolean
    Public Property IsDrive As Boolean

    Friend Function Clone() As PersonalOfferedEntry
        Return New PersonalOfferedEntry With {
            .HostPath = If(HostPath, ""),
            .Name = If(Name, ""),
            .IsReadOnly = IsReadOnly,
            .IsDrive = IsDrive}
    End Function

    Friend Function DisplayCaption() As String
        Dim trimmed As String = If(Name, "").Trim()
        If trimmed.Length > 0 Then Return trimmed
        Return FolderText.DisplayName(HostPath)
    End Function
End Class

''' <summary>A ready fixed or removable drive visible to the signed-in user without elevation.</summary>
Friend NotInheritable Class PersonalOfferedDrive
    Public ReadOnly Property RootPath As String
    Public ReadOnly Property VolumeLabel As String
    Public ReadOnly Property DriveType As DriveType

    Friend Sub New(rootPath As String, volumeLabel As String, driveType As DriveType)
        Me.RootPath = PersonalOfferedPathGuard.NormalizePath(rootPath)
        Me.VolumeLabel = If(volumeLabel, "").Trim()
        Me.DriveType = driveType
    End Sub

    Friend Function DisplayLabel() As String
        If VolumeLabel.Length > 0 Then
            Return RootPath & " (" & VolumeLabel & ")"
        End If
        Return RootPath
    End Function

    ''' <summary>Returns ready Fixed and Removable drives under the signed-in user's rights (no elevation).</summary>
    Friend Shared Function EnumerateReadyDrives() As IReadOnlyList(Of PersonalOfferedDrive)
        Dim result As New List(Of PersonalOfferedDrive)()
        Try
            For Each drive As DriveInfo In DriveInfo.GetDrives()
                If drive Is Nothing OrElse Not drive.IsReady Then Continue For
                If drive.DriveType <> DriveType.Fixed AndAlso drive.DriveType <> DriveType.Removable Then Continue For
                Dim label As String = ""
                Try
                    label = If(drive.VolumeLabel, "")
                Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                    label = ""
                End Try
                Dim root As String = PersonalOfferedPathGuard.NormalizePath(drive.Name)
                If root.Length = 0 Then Continue For
                result.Add(New PersonalOfferedDrive(root, label, drive.DriveType))
            Next
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
        End Try
        Return result.OrderBy(Function(d) d.RootPath, StringComparer.OrdinalIgnoreCase).ToArray()
    End Function
End Class

''' <summary>Persisted shape of the local-only P10a offered-folders state.</summary>
Friend NotInheritable Class PersonalOfferedSnapshot
    Public Property StateKind As PersonalOfferedStateKind = PersonalOfferedStateKind.Untouched
    Public Property StartedFromPreLink As Boolean
    Public Property Entries As List(Of PersonalOfferedEntry) = New List(Of PersonalOfferedEntry)()
    Public Property HasPersistedState As Boolean
End Class

''' <summary>Result of a local offered-folder edit.</summary>
Friend NotInheritable Class PersonalOfferedEditResult
    Public Property Ok As Boolean
    Public Property Refusal As PersonalOfferedPathRefusal = PersonalOfferedPathRefusal.None
    Public Property ErrorText As String = ""

    Friend Shared Function Success() As PersonalOfferedEditResult
        Return New PersonalOfferedEditResult With {.Ok = True}
    End Function

    Friend Shared Function Failed(refusal As PersonalOfferedPathRefusal, errorText As String) As PersonalOfferedEditResult
        Return New PersonalOfferedEditResult With {.Ok = False, .Refusal = refusal, .ErrorText = If(errorText, "")}
    End Function
End Class

''' <summary>
''' Local-only store for P10a offered-folders state. Never added to LogPackage.SafeSettingNames,
''' never imported/exported, and never modified remotely (REMOTE-CONTROL 0.29 rule 33, P11).
''' Reading is strictly dormant and never creates keys or values.
''' </summary>
Friend NotInheritable Class PersonalOfferedStore

    Friend Const ValueName As String = "Share_PersonalOfferedState"

    Private NotInheritable Class PersistedDto
        Public Property v As Integer = 1
        Public Property mode As String = "untouched"
        Public Property startedFromPreLink As Boolean
        Public Property entries As List(Of PersonalOfferedEntry) = New List(Of PersonalOfferedEntry)()
    End Class

    Private Shared ReadOnly JsonOpts As New JsonSerializerOptions With {
        .PropertyNameCaseInsensitive = True
    }

    Private ReadOnly _port As IExchangeSettingsPort

    Friend Sub New(port As IExchangeSettingsPort)
        _port = If(port, New ExchangeRegistrySettings())
    End Sub

    Friend Shared Function CreateDefault() As PersonalOfferedStore
        Return New PersonalOfferedStore(New ExchangeRegistrySettings())
    End Function

    ''' <summary>Pure dormant read: never writes to the backing store.</summary>
    Friend Function Load() As PersonalOfferedSnapshot
        Dim raw As String = _port.GetValue(ValueName)
        If String.IsNullOrWhiteSpace(raw) Then Return New PersonalOfferedSnapshot()
        Try
            Dim dto As PersistedDto = JsonSerializer.Deserialize(Of PersistedDto)(raw, JsonOpts)
            If dto Is Nothing Then Return New PersonalOfferedSnapshot()
            Dim isEdited As Boolean = String.Equals(dto.mode, "edited", StringComparison.OrdinalIgnoreCase)
            Dim entries As New List(Of PersonalOfferedEntry)()
            If dto.entries IsNot Nothing Then
                For Each entry As PersonalOfferedEntry In dto.entries
                    If entry Is Nothing OrElse String.IsNullOrWhiteSpace(entry.HostPath) Then Continue For
                    entries.Add(entry.Clone())
                Next
            End If
            Return New PersonalOfferedSnapshot With {
                .StateKind = If(isEdited, PersonalOfferedStateKind.Edited, PersonalOfferedStateKind.Untouched),
                .StartedFromPreLink = dto.startedFromPreLink,
                .Entries = entries,
                .HasPersistedState = True}
        Catch ex As JsonException
            Return New PersonalOfferedSnapshot()
        End Try
    End Function

    Friend Function Save(snapshot As PersonalOfferedSnapshot) As Boolean
        If snapshot Is Nothing Then Return False
        Try
            Dim dto As New PersistedDto With {
                .v = 1,
                .mode = If(snapshot.StateKind = PersonalOfferedStateKind.Edited, "edited", "untouched"),
                .startedFromPreLink = snapshot.StartedFromPreLink,
                .entries = If(snapshot.Entries, New List(Of PersonalOfferedEntry)()).Select(Function(e) e.Clone()).ToList()}
            _port.SetValue(ValueName, JsonSerializer.Serialize(dto, JsonOpts))
            Return True
        Catch
            Return False
        End Try
    End Function

    Friend Function ResetToUntouched() As Boolean
        Return Save(New PersonalOfferedSnapshot With {
            .StateKind = PersonalOfferedStateKind.Untouched,
            .StartedFromPreLink = False,
            .Entries = New List(Of PersonalOfferedEntry)(),
            .HasPersistedState = True})
    End Function

End Class

''' <summary>
''' Manager of personal-mode offered drives and folders ("What is open to my devices", P10, P10a, P11).
''' Built on ShareController, ShareServing, ShareRootParams, ShareRootParamsStore, ShareKnownFolders,
''' and ShareRootNames. Opening or reading never mutates state.
''' </summary>
Friend NotInheritable Class PersonalOfferedManager

    Private Shared ReadOnly s_current As New Lazy(Of PersonalOfferedManager)(
        Function() New PersonalOfferedManager(
            PersonalOfferedStore.CreateDefault(),
            AddressOf PersonalOfferedDrive.EnumerateReadyDrives,
            AddressOf ReadLivePreLinkPaths,
            AddressOf ShareRootParamsStore.GetFor,
            AddressOf ShareRootParamsStore.TrySetFor,
            AddressOf ApplyLiveWorkerAsync,
            AddressOf ServerFeatures.IsPersonalCircleActive),
        LazyThreadSafetyMode.PublicationOnly)

    Friend Shared ReadOnly Property Current As PersonalOfferedManager
        Get
            Return s_current.Value
        End Get
    End Property

    Private ReadOnly _gate As New Object()
    Private ReadOnly _store As PersonalOfferedStore
    Private ReadOnly _enumerateDrives As Func(Of IReadOnlyList(Of PersonalOfferedDrive))
    Private ReadOnly _readPreLinkPaths As Func(Of IReadOnlyList(Of String))
    Private ReadOnly _getParams As Func(Of String, ShareRootParams)
    Private ReadOnly _trySetParams As Func(Of String, ShareRootParams, Boolean)
    Private ReadOnly _applyWorker As Func(Of List(Of ShareFolder), IReadOnlyList(Of String), Task)
    Private ReadOnly _isPersonalActive As Func(Of Boolean)
    Private ReadOnly _secretRoots As IReadOnlyList(Of String)
    Private ReadOnly _resolveLink As Func(Of String, String)

    Private _knownDrivesInitialized As Boolean
    Private ReadOnly _knownDriveRoots As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
    Private ReadOnly _pendingNewDrives As New List(Of PersonalOfferedDrive)()

    Friend Event Changed As EventHandler

    Friend Sub New(store As PersonalOfferedStore,
                   enumerateDrives As Func(Of IReadOnlyList(Of PersonalOfferedDrive)),
                   readPreLinkPaths As Func(Of IReadOnlyList(Of String)),
                   getParams As Func(Of String, ShareRootParams),
                   trySetParams As Func(Of String, ShareRootParams, Boolean),
                   applyWorker As Func(Of List(Of ShareFolder), IReadOnlyList(Of String), Task),
                   isPersonalActive As Func(Of Boolean),
                   Optional secretRoots As IReadOnlyList(Of String) = Nothing,
                   Optional resolveLink As Func(Of String, String) = Nothing)
        _store = If(store, PersonalOfferedStore.CreateDefault())
        _enumerateDrives = If(enumerateDrives, Function() Array.Empty(Of PersonalOfferedDrive)())
        _readPreLinkPaths = If(readPreLinkPaths, Function() Array.Empty(Of String)())
        _getParams = If(getParams, Function(p) New ShareRootParams())
        _trySetParams = If(trySetParams, Function(p, v) True)
        _applyWorker = If(applyWorker, Function(f, b) Task.CompletedTask)
        _isPersonalActive = If(isPersonalActive, Function() False)
        _secretRoots = If(secretRoots, PersonalOfferedPathGuard.ProtectedSecretStoreRoots())
        _resolveLink = resolveLink
    End Sub

    Private Shared Function ReadLivePreLinkPaths() As IReadOnlyList(Of String)
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim list As New List(Of String)()
        For Each host As String In ShareServing.FmsHostsOf(ShareServing.Current.LastStatus)
            If Not String.IsNullOrWhiteSpace(host) AndAlso seen.Add(host) Then list.Add(host)
        Next
        For Each known As String In ShareKnownFolders.All()
            If Not String.IsNullOrWhiteSpace(known) AndAlso seen.Add(known) Then list.Add(known)
        Next
        Return list
    End Function

    Private Shared Async Function ApplyLiveWorkerAsync(folders As List(Of ShareFolder), blockedPaths As IReadOnlyList(Of String)) As Task
        Await ShareController.SharePersonalOfferedAsync(folders, startServing:=True, blockedPaths:=blockedPaths)
        Dim pub As ExchangePublisher = ExchangeDeviceHost.Current?.Publisher
        If pub IsNot Nothing Then
            Dim unused As Task = pub.ApplyNowAsync(CancellationToken.None)
        End If
    End Function

    ' --- read-only inspection (opening the screen changes nothing) ------------------------------------------

    Friend Function EffectiveStateKind() As PersonalOfferedStateKind
        Dim snap As PersonalOfferedSnapshot = _store.Load()
        If snap.HasPersistedState Then Return snap.StateKind
        Return If(BuildPreLinkEntries().Count > 0, PersonalOfferedStateKind.Edited, PersonalOfferedStateKind.Untouched)
    End Function

    Friend Function ResolveEntries() As IReadOnlyList(Of PersonalOfferedEntry)
        Dim snap As PersonalOfferedSnapshot = _store.Load()
        If snap.HasPersistedState Then
            If snap.StateKind = PersonalOfferedStateKind.Untouched Then Return BuildUntouchedDriveEntries()
            Return FilterValidEntries(snap.Entries)
        End If
        Dim preLink As List(Of PersonalOfferedEntry) = BuildPreLinkEntries()
        If preLink.Count > 0 Then Return preLink
        Return BuildUntouchedDriveEntries()
    End Function

    Friend Function IsEmpty() As Boolean
        Return ResolveEntries().Count = 0
    End Function

    Friend Function CanAddAllDrives() As Boolean
        If EffectiveStateKind() <> PersonalOfferedStateKind.Edited Then Return False
        Return AvailableDrivesToAdd().Count > 0
    End Function

    Friend Function AvailableDrivesToAdd() As IReadOnlyList(Of PersonalOfferedDrive)
        Dim existing As New HashSet(Of String)(ResolveEntries().Select(Function(e) e.HostPath), StringComparer.OrdinalIgnoreCase)
        Dim result As New List(Of PersonalOfferedDrive)()
        For Each drive As PersonalOfferedDrive In SafeDrives()
            Dim canonical As String = ""
            Dim refusal As PersonalOfferedPathRefusal = PersonalOfferedPathRefusal.None
            If Not PersonalOfferedPathGuard.ValidateOfferedRoot(drive.RootPath, canonical, refusal, _secretRoots, _resolveLink) Then Continue For
            If Not existing.Contains(canonical) Then result.Add(drive)
        Next
        Return result
    End Function

    Friend Function PendingNewDrives() As IReadOnlyList(Of PersonalOfferedDrive)
        SyncLock _gate
            Return _pendingNewDrives.ToArray()
        End SyncLock
    End Function

    Friend Function IsTargetPathAllowed(candidatePath As String) As Boolean
        Dim roots As IReadOnlyList(Of String) = ResolveEntries().Select(Function(e) e.HostPath).ToArray()
        Return PersonalOfferedPathGuard.IsPathAllowed(roots, candidatePath, _secretRoots, _resolveLink)
    End Function

    Friend Function IsRelativeTargetPathAllowed(rootPath As String, relativeSubPath As String) As Boolean
        Dim roots As IReadOnlyList(Of String) = ResolveEntries().Select(Function(e) e.HostPath).ToArray()
        Return PersonalOfferedPathGuard.IsRelativePathAllowed(roots, rootPath, relativeSubPath, _secretRoots, _resolveLink)
    End Function

    ''' <summary>Builds the worker folder payload with unique names, read-only flags, and preserved PINs
    ''' (accessPin is never logged or shown in UI).</summary>
    Friend Function BuildWorkerFolders() As List(Of ShareFolder)
        Dim entries As IReadOnlyList(Of PersonalOfferedEntry) = ResolveEntries()
        If entries.Count = 0 Then Return New List(Of ShareFolder)()
        Dim hosts As New List(Of String)(entries.Count)
        Dim wanted As New List(Of String)(entries.Count)
        Dim validEntries As New List(Of PersonalOfferedEntry)(entries.Count)
        For Each entry As PersonalOfferedEntry In entries
            Dim canonical As String = ""
            Dim refusal As PersonalOfferedPathRefusal = PersonalOfferedPathRefusal.None
            If Not PersonalOfferedPathGuard.ValidateOfferedRoot(entry.HostPath, canonical, refusal, _secretRoots, _resolveLink) Then Continue For
            hosts.Add(canonical)
            wanted.Add(If(entry.Name, ""))
            validEntries.Add(entry)
        Next
        Dim uniqueNames As List(Of String) = ShareRootNames.MakeUnique(wanted, hosts)
        Dim folders As New List(Of ShareFolder)(validEntries.Count)
        For i As Integer = 0 To validEntries.Count - 1
            Dim prm As ShareRootParams = If(_getParams(hosts(i)), New ShareRootParams())
            Dim pin As String = If(prm.AccessPin, "")
            folders.Add(New ShareFolder With {
                .name = uniqueNames(i),
                .hostPath = hosts(i),
                .readOnly = validEntries(i).IsReadOnly,
                .accessPin = If(pin.Length > 0, pin, Nothing)})
        Next
        Return folders
    End Function

    ' --- hot-plug drive handling ----------------------------------------------------------------------------

    Friend Function RefreshDrives() As Boolean
        Dim currentDrives As IReadOnlyList(Of PersonalOfferedDrive) = SafeDrives()
        Dim currentMap As New Dictionary(Of String, PersonalOfferedDrive)(StringComparer.OrdinalIgnoreCase)
        For Each d As PersonalOfferedDrive In currentDrives
            If d.RootPath.Length > 0 AndAlso Not currentMap.ContainsKey(d.RootPath) Then
                currentMap(d.RootPath) = d
            End If
        Next

        Dim changedFlag As Boolean = False
        Dim stateKind As PersonalOfferedStateKind = EffectiveStateKind()
        Dim existingRoots As New HashSet(Of String)(ResolveEntries().Select(Function(e) e.HostPath), StringComparer.OrdinalIgnoreCase)

        SyncLock _gate
            If Not _knownDrivesInitialized Then
                _knownDriveRoots.Clear()
                For Each key As String In currentMap.Keys
                    _knownDriveRoots.Add(key)
                Next
                _knownDrivesInitialized = True
                Return False
            End If

            Dim added As New List(Of PersonalOfferedDrive)()
            Dim removed As New List(Of String)()
            For Each kv As KeyValuePair(Of String, PersonalOfferedDrive) In currentMap
                If Not _knownDriveRoots.Contains(kv.Key) Then added.Add(kv.Value)
            Next
            For Each known As String In _knownDriveRoots
                If Not currentMap.ContainsKey(known) Then removed.Add(known)
            Next

            If added.Count = 0 AndAlso removed.Count = 0 Then Return False

            For Each remRoot As String In removed
                _knownDriveRoots.Remove(remRoot)
                Dim removedPending As Integer = _pendingNewDrives.RemoveAll(
                    Function(d) String.Equals(d.RootPath, remRoot, StringComparison.OrdinalIgnoreCase))
                If removedPending > 0 Then changedFlag = True
            Next
            For Each addDrive As PersonalOfferedDrive In added
                _knownDriveRoots.Add(addDrive.RootPath)
            Next

            If stateKind = PersonalOfferedStateKind.Untouched Then
                changedFlag = True
            Else
                For Each addDrive As PersonalOfferedDrive In added
                    Dim canonical As String = ""
                    Dim refusal As PersonalOfferedPathRefusal = PersonalOfferedPathRefusal.None
                    If Not PersonalOfferedPathGuard.ValidateOfferedRoot(addDrive.RootPath, canonical, refusal, _secretRoots, _resolveLink) Then Continue For
                    If existingRoots.Contains(canonical) Then Continue For
                    If Not _pendingNewDrives.Any(Function(p) String.Equals(p.RootPath, canonical, StringComparison.OrdinalIgnoreCase)) Then
                        _pendingNewDrives.Add(New PersonalOfferedDrive(canonical, addDrive.VolumeLabel, addDrive.DriveType))
                        changedFlag = True
                    End If
                Next
            End If
        End SyncLock

        If changedFlag Then RaiseEvent Changed(Me, EventArgs.Empty)
        Return changedFlag
    End Function

    Friend Async Function RefreshDrivesAsync() As Task(Of Boolean)
        Dim changedFlag As Boolean = RefreshDrives()
        If changedFlag AndAlso EffectiveStateKind() = PersonalOfferedStateKind.Untouched Then
            Await ApplyNowAsync()
        End If
        Return changedFlag
    End Function

    Friend Sub DismissNewDriveOffer(driveRoot As String)
        Dim norm As String = PersonalOfferedPathGuard.NormalizePath(driveRoot)
        If norm.Length = 0 Then Return
        Dim removed As Boolean
        SyncLock _gate
            removed = _pendingNewDrives.RemoveAll(Function(d) String.Equals(d.RootPath, norm, StringComparison.OrdinalIgnoreCase)) > 0
        End SyncLock
        If removed Then RaiseEvent Changed(Me, EventArgs.Empty)
    End Sub

    ' --- local edit operations (first edit transitions Untouched -> Edited) ---------------------------------

    Friend Function AddDrive(driveRoot As String) As PersonalOfferedEditResult
        Dim canonical As String = ""
        Dim refusal As PersonalOfferedPathRefusal = PersonalOfferedPathRefusal.None
        If Not PersonalOfferedPathGuard.ValidateOfferedRoot(driveRoot, canonical, refusal, _secretRoots, _resolveLink) Then
            Return PersonalOfferedEditResult.Failed(refusal, RefusalMessage(refusal))
        End If
        Dim snap As PersonalOfferedSnapshot = MaterializeForEdit()
        If snap.Entries.Any(Function(e) String.Equals(e.HostPath, canonical, StringComparison.OrdinalIgnoreCase)) Then
            DismissNewDriveOffer(canonical)
            Return PersonalOfferedEditResult.Success()
        End If
        Dim driveInfo As PersonalOfferedDrive = SafeDrives().FirstOrDefault(Function(d) String.Equals(d.RootPath, canonical, StringComparison.OrdinalIgnoreCase))
        Dim label As String = If(driveInfo IsNot Nothing, driveInfo.VolumeLabel, "")
        snap.Entries.Add(New PersonalOfferedEntry With {
            .HostPath = canonical,
            .Name = ShareRootNames.ForFolder(canonical, Function(ignored) label),
            .IsReadOnly = False,
            .IsDrive = True})
        If Not _store.Save(snap) Then Return PersonalOfferedEditResult.Failed(PersonalOfferedPathRefusal.InvalidPath, ExternalControlWords.Text(ExternalControlKeys.SaveFailed))
        RemovePending(canonical)
        RaiseEvent Changed(Me, EventArgs.Empty)
        Return PersonalOfferedEditResult.Success()
    End Function

    Friend Async Function AddDriveAsync(driveRoot As String) As Task(Of PersonalOfferedEditResult)
        Dim res As PersonalOfferedEditResult = AddDrive(driveRoot)
        If res.Ok Then Await ApplyNowAsync()
        Return res
    End Function

    Friend Function AddFolder(folderPath As String) As PersonalOfferedEditResult
        Dim canonical As String = ""
        Dim refusal As PersonalOfferedPathRefusal = PersonalOfferedPathRefusal.None
        If Not PersonalOfferedPathGuard.ValidateOfferedRoot(folderPath, canonical, refusal, _secretRoots, _resolveLink) Then
            Return PersonalOfferedEditResult.Failed(refusal, RefusalMessage(refusal))
        End If
        Dim snap As PersonalOfferedSnapshot = MaterializeForEdit()
        If snap.Entries.Any(Function(e) String.Equals(e.HostPath, canonical, StringComparison.OrdinalIgnoreCase)) Then
            Return PersonalOfferedEditResult.Success()
        End If
        Dim prm As ShareRootParams = If(_getParams(canonical), New ShareRootParams())
        Dim label As String = If(prm.Label, "").Trim()
        snap.Entries.Add(New PersonalOfferedEntry With {
            .HostPath = canonical,
            .Name = If(label.Length > 0, label, ShareRootNames.ForFolder(canonical)),
            .IsReadOnly = Not prm.IsWritable(),
            .IsDrive = PersonalOfferedPathGuard.IsDriveRoot(canonical)})
        If Not _store.Save(snap) Then Return PersonalOfferedEditResult.Failed(PersonalOfferedPathRefusal.InvalidPath, ExternalControlWords.Text(ExternalControlKeys.SaveFailed))
        RemovePending(canonical)
        RaiseEvent Changed(Me, EventArgs.Empty)
        Return PersonalOfferedEditResult.Success()
    End Function

    Friend Async Function AddFolderAsync(folderPath As String) As Task(Of PersonalOfferedEditResult)
        Dim res As PersonalOfferedEditResult = AddFolder(folderPath)
        If res.Ok Then Await ApplyNowAsync()
        Return res
    End Function

    Friend Function SetReadOnly(hostPath As String, isReadOnly As Boolean) As PersonalOfferedEditResult
        Dim norm As String = PersonalOfferedPathGuard.NormalizePath(hostPath)
        If norm.Length = 0 Then Return PersonalOfferedEditResult.Failed(PersonalOfferedPathRefusal.InvalidPath, RefusalMessage(PersonalOfferedPathRefusal.InvalidPath))
        Dim snap As PersonalOfferedSnapshot = MaterializeForEdit()
        Dim entry As PersonalOfferedEntry = snap.Entries.FirstOrDefault(Function(e) String.Equals(e.HostPath, norm, StringComparison.OrdinalIgnoreCase))
        If entry Is Nothing Then Return PersonalOfferedEditResult.Failed(PersonalOfferedPathRefusal.NotFound, RefusalMessage(PersonalOfferedPathRefusal.InvalidPath))
        entry.IsReadOnly = isReadOnly
        Dim prm As ShareRootParams = If(_getParams(entry.HostPath), New ShareRootParams()).Clone()
        prm.IsReadOnly = isReadOnly
        ' A destination overrides IsReadOnly in ShareRootParams.IsWritable(); clear it so SFTP enforces read-only.
        If isReadOnly Then prm.IsDestination = False
        If Not _trySetParams(entry.HostPath, prm) Then Return PersonalOfferedEditResult.Failed(PersonalOfferedPathRefusal.InvalidPath, ExternalControlWords.Text(ExternalControlKeys.SaveFailed))
        If Not _store.Save(snap) Then Return PersonalOfferedEditResult.Failed(PersonalOfferedPathRefusal.InvalidPath, ExternalControlWords.Text(ExternalControlKeys.SaveFailed))
        RaiseEvent Changed(Me, EventArgs.Empty)
        Return PersonalOfferedEditResult.Success()
    End Function

    Friend Async Function SetReadOnlyAsync(hostPath As String, isReadOnly As Boolean) As Task(Of PersonalOfferedEditResult)
        Dim res As PersonalOfferedEditResult = SetReadOnly(hostPath, isReadOnly)
        If res.Ok Then Await ApplyNowAsync()
        Return res
    End Function

    Friend Function Rename(hostPath As String, newName As String) As PersonalOfferedEditResult
        Dim norm As String = PersonalOfferedPathGuard.NormalizePath(hostPath)
        If norm.Length = 0 Then Return PersonalOfferedEditResult.Failed(PersonalOfferedPathRefusal.InvalidPath, RefusalMessage(PersonalOfferedPathRefusal.InvalidPath))
        Dim snap As PersonalOfferedSnapshot = MaterializeForEdit()
        Dim entry As PersonalOfferedEntry = snap.Entries.FirstOrDefault(Function(e) String.Equals(e.HostPath, norm, StringComparison.OrdinalIgnoreCase))
        If entry Is Nothing Then Return PersonalOfferedEditResult.Failed(PersonalOfferedPathRefusal.NotFound, RefusalMessage(PersonalOfferedPathRefusal.InvalidPath))
        Dim cleaned As String = ShareRootNames.Clean(newName)
        entry.Name = If(cleaned.Length > 0, cleaned, ShareRootNames.ForFolder(entry.HostPath))
        Dim prm As ShareRootParams = If(_getParams(entry.HostPath), New ShareRootParams()).Clone()
        prm.Label = cleaned
        If Not _trySetParams(entry.HostPath, prm) Then Return PersonalOfferedEditResult.Failed(PersonalOfferedPathRefusal.InvalidPath, ExternalControlWords.Text(ExternalControlKeys.SaveFailed))
        If Not _store.Save(snap) Then Return PersonalOfferedEditResult.Failed(PersonalOfferedPathRefusal.InvalidPath, ExternalControlWords.Text(ExternalControlKeys.SaveFailed))
        RaiseEvent Changed(Me, EventArgs.Empty)
        Return PersonalOfferedEditResult.Success()
    End Function

    Friend Async Function RenameAsync(hostPath As String, newName As String) As Task(Of PersonalOfferedEditResult)
        Dim res As PersonalOfferedEditResult = Rename(hostPath, newName)
        If res.Ok Then Await ApplyNowAsync()
        Return res
    End Function

    ''' <summary>Removes an entry from the curated list. Does not erase pre-link ShareRootParams so
    ''' switching back to strict mode preserves existing PINs and metadata.</summary>
    Friend Function Remove(hostPath As String) As PersonalOfferedEditResult
        Dim norm As String = PersonalOfferedPathGuard.NormalizePath(hostPath)
        If norm.Length = 0 Then Return PersonalOfferedEditResult.Failed(PersonalOfferedPathRefusal.InvalidPath, RefusalMessage(PersonalOfferedPathRefusal.InvalidPath))
        Dim snap As PersonalOfferedSnapshot = MaterializeForEdit()
        snap.Entries.RemoveAll(Function(e) String.Equals(e.HostPath, norm, StringComparison.OrdinalIgnoreCase))
        If Not _store.Save(snap) Then Return PersonalOfferedEditResult.Failed(PersonalOfferedPathRefusal.InvalidPath, ExternalControlWords.Text(ExternalControlKeys.SaveFailed))
        RaiseEvent Changed(Me, EventArgs.Empty)
        Return PersonalOfferedEditResult.Success()
    End Function

    Friend Async Function RemoveAsync(hostPath As String) As Task(Of PersonalOfferedEditResult)
        Dim res As PersonalOfferedEditResult = Remove(hostPath)
        If res.Ok Then Await ApplyNowAsync()
        Return res
    End Function

    ''' <summary>Adds all ready fixed/removable drives not already in the list, preserving existing
    ''' pre-link shares and PINs. Remains in Edited state.</summary>
    Friend Function AddAllDrives() As PersonalOfferedEditResult
        Dim snap As PersonalOfferedSnapshot = MaterializeForEdit()
        Dim existing As New HashSet(Of String)(snap.Entries.Select(Function(e) e.HostPath), StringComparer.OrdinalIgnoreCase)
        For Each drive As PersonalOfferedDrive In SafeDrives()
            Dim canonical As String = ""
            Dim refusal As PersonalOfferedPathRefusal = PersonalOfferedPathRefusal.None
            If Not PersonalOfferedPathGuard.ValidateOfferedRoot(drive.RootPath, canonical, refusal, _secretRoots, _resolveLink) Then Continue For
            If existing.Add(canonical) Then
                snap.Entries.Add(New PersonalOfferedEntry With {
                    .HostPath = canonical,
                    .Name = ShareRootNames.ForFolder(canonical, Function(ignored) drive.VolumeLabel),
                    .IsReadOnly = False,
                    .IsDrive = True})
            End If
        Next
        If Not _store.Save(snap) Then Return PersonalOfferedEditResult.Failed(PersonalOfferedPathRefusal.InvalidPath, ExternalControlWords.Text(ExternalControlKeys.SaveFailed))
        SyncLock _gate
            _pendingNewDrives.Clear()
        End SyncLock
        RaiseEvent Changed(Me, EventArgs.Empty)
        Return PersonalOfferedEditResult.Success()
    End Function

    Friend Async Function AddAllDrivesAsync() As Task(Of PersonalOfferedEditResult)
        Dim res As PersonalOfferedEditResult = AddAllDrives()
        If res.Ok Then Await ApplyNowAsync()
        Return res
    End Function

    ''' <summary>Returns from Edited to Untouched state ("Show all drives again").</summary>
    Friend Function ShowAllDrivesAgain() As PersonalOfferedEditResult
        If Not _store.ResetToUntouched() Then
            Return PersonalOfferedEditResult.Failed(PersonalOfferedPathRefusal.InvalidPath, ExternalControlWords.Text(ExternalControlKeys.SaveFailed))
        End If
        SyncLock _gate
            _pendingNewDrives.Clear()
        End SyncLock
        RaiseEvent Changed(Me, EventArgs.Empty)
        Return PersonalOfferedEditResult.Success()
    End Function

    Friend Async Function ShowAllDrivesAgainAsync() As Task(Of PersonalOfferedEditResult)
        Dim res As PersonalOfferedEditResult = ShowAllDrivesAgain()
        If res.Ok Then Await ApplyNowAsync()
        Return res
    End Function

    Friend Async Function ApplyNowAsync() As Task
        If Not _isPersonalActive.Invoke() Then Return
        Await _applyWorker(BuildWorkerFolders(), _secretRoots)
    End Function

    Friend Shared Function RefusalMessage(refusal As PersonalOfferedPathRefusal) As String
        Select Case refusal
            Case PersonalOfferedPathRefusal.SecretStore
                Return Localization.T("Эту папку нельзя открыть: она хранит ключи и настройки программы.")
            Case Else
                Return Localization.T("Не удалось прочитать путь. Выберите другую папку.")
        End Select
    End Function

    ' --- helpers --------------------------------------------------------------------------------------------

    Private Function MaterializeForEdit() As PersonalOfferedSnapshot
        Dim snap As PersonalOfferedSnapshot = _store.Load()
        If snap.HasPersistedState AndAlso snap.StateKind = PersonalOfferedStateKind.Edited Then
            snap.Entries = FilterValidEntries(snap.Entries)
            Return snap
        End If
        Dim preLink As List(Of PersonalOfferedEntry) = If(snap.HasPersistedState, New List(Of PersonalOfferedEntry)(), BuildPreLinkEntries())
        Dim startedPreLink As Boolean = preLink.Count > 0
        Dim entries As List(Of PersonalOfferedEntry) = If(startedPreLink, preLink, BuildUntouchedDriveEntries())
        Return New PersonalOfferedSnapshot With {
            .StateKind = PersonalOfferedStateKind.Edited,
            .StartedFromPreLink = startedPreLink,
            .Entries = entries,
            .HasPersistedState = True}
    End Function

    Private Function BuildUntouchedDriveEntries() As List(Of PersonalOfferedEntry)
        Dim list As New List(Of PersonalOfferedEntry)()
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each drive As PersonalOfferedDrive In SafeDrives()
            Dim canonical As String = ""
            Dim refusal As PersonalOfferedPathRefusal = PersonalOfferedPathRefusal.None
            If Not PersonalOfferedPathGuard.ValidateOfferedRoot(drive.RootPath, canonical, refusal, _secretRoots, _resolveLink) Then Continue For
            If Not seen.Add(canonical) Then Continue For
            list.Add(New PersonalOfferedEntry With {
                .HostPath = canonical,
                .Name = ShareRootNames.ForFolder(canonical, Function(ignored) drive.VolumeLabel),
                .IsReadOnly = False,
                .IsDrive = True})
        Next
        Return list
    End Function

    Private Function BuildPreLinkEntries() As List(Of PersonalOfferedEntry)
        Dim list As New List(Of PersonalOfferedEntry)()
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim rawPaths As IReadOnlyList(Of String) = _readPreLinkPaths.Invoke()
        If rawPaths Is Nothing Then Return list
        For Each raw As String In rawPaths
            Dim canonical As String = ""
            Dim refusal As PersonalOfferedPathRefusal = PersonalOfferedPathRefusal.None
            If Not PersonalOfferedPathGuard.ValidateOfferedRoot(raw, canonical, refusal, _secretRoots, _resolveLink) Then Continue For
            If Not seen.Add(canonical) Then Continue For
            Dim prm As ShareRootParams = If(_getParams(canonical), New ShareRootParams())
            Dim label As String = If(prm.Label, "").Trim()
            list.Add(New PersonalOfferedEntry With {
                .HostPath = canonical,
                .Name = If(label.Length > 0, label, ShareRootNames.ForFolder(canonical)),
                .IsReadOnly = Not prm.IsWritable(),
                .IsDrive = PersonalOfferedPathGuard.IsDriveRoot(canonical)})
        Next
        Return list
    End Function

    Private Function FilterValidEntries(rawEntries As IEnumerable(Of PersonalOfferedEntry)) As List(Of PersonalOfferedEntry)
        Dim list As New List(Of PersonalOfferedEntry)()
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        If rawEntries Is Nothing Then Return list
        For Each entry As PersonalOfferedEntry In rawEntries
            If entry Is Nothing Then Continue For
            Dim canonical As String = ""
            Dim refusal As PersonalOfferedPathRefusal = PersonalOfferedPathRefusal.None
            If Not PersonalOfferedPathGuard.ValidateOfferedRoot(entry.HostPath, canonical, refusal, _secretRoots, _resolveLink) Then Continue For
            If Not seen.Add(canonical) Then Continue For
            Dim clone As PersonalOfferedEntry = entry.Clone()
            clone.HostPath = canonical
            list.Add(clone)
        Next
        Return list
    End Function

    Private Function SafeDrives() As IReadOnlyList(Of PersonalOfferedDrive)
        Try
            Dim drives As IReadOnlyList(Of PersonalOfferedDrive) = _enumerateDrives.Invoke()
            If drives Is Nothing Then Return Array.Empty(Of PersonalOfferedDrive)()
            Return drives
        Catch
            Return Array.Empty(Of PersonalOfferedDrive)()
        End Try
    End Function

    Private Sub RemovePending(canonical As String)
        SyncLock _gate
            _pendingNewDrives.RemoveAll(Function(d) String.Equals(d.RootPath, canonical, StringComparison.OrdinalIgnoreCase))
        End SyncLock
    End Sub

End Class
