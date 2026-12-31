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
    ''' <summary>"" for an ordinary drive; the <see cref="CloudDriveDetector"/> key of a cloud drive.</summary>
    Public ReadOnly Property CloudKey As String

    Friend ReadOnly Property IsCloud As Boolean
        Get
            Return CloudKey.Length > 0
        End Get
    End Property

    Friend Sub New(rootPath As String, volumeLabel As String, driveType As DriveType, Optional cloudKey As String = "")
        Me.CloudKey = If(cloudKey, "")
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
                result.Add(New PersonalOfferedDrive(root, label, drive.DriveType, CloudDriveDetector.KeyOf(drive.Name)))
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
    ''' <summary>The stored list took the worker's served folders into account when it was written. False on a list an
    ''' older build stored: folders served beside it are taken in once instead of being dropped.</summary>
    Public Property ServedKnown As Boolean
    ''' <summary>FMSWIN-1493: True once the user accepted or dismissed the one-time pre-link drives offer.</summary>
    Public Property PreLinkDrivesOfferDismissed As Boolean
    ''' <summary>FMSWIN-1539: True once the user answered the post-link own-drives question (Yes or Not now).</summary>
    Public Property OwnDrivesChoiceMade As Boolean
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
    ''' <summary>Cloud volumes the person agreed to open. A value of its own, so "Show all drives again" keeps it.</summary>
    Friend Const CloudValueName As String = "Share_PersonalCloudAllowed"

    Private NotInheritable Class PersistedDto
        Public Property v As Integer = 1
        Public Property mode As String = "untouched"
        Public Property startedFromPreLink As Boolean
        Public Property servedKnown As Boolean
        Public Property preLinkDrivesOfferDismissed As Boolean
        Public Property ownDrivesChoiceMade As Boolean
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
                .ServedKnown = dto.servedKnown,
                .PreLinkDrivesOfferDismissed = dto.preLinkDrivesOfferDismissed,
                .OwnDrivesChoiceMade = dto.ownDrivesChoiceMade,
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
                .servedKnown = True,
                .preLinkDrivesOfferDismissed = snapshot.PreLinkDrivesOfferDismissed,
                .ownDrivesChoiceMade = snapshot.OwnDrivesChoiceMade,
                .entries = If(snapshot.Entries, New List(Of PersonalOfferedEntry)()).Select(Function(e) e.Clone()).ToList()}
            _port.SetValue(ValueName, JsonSerializer.Serialize(dto, JsonOpts))
            Return True
        Catch
            Return False
        End Try
    End Function

    ''' <summary>Pure read; a damaged value is "nothing agreed".</summary>
    Friend Function LoadAllowedClouds() As HashSet(Of String)
        Dim result As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim raw As String = _port.GetValue(CloudValueName)
        If String.IsNullOrWhiteSpace(raw) Then Return result
        Try
            For Each key As String In If(JsonSerializer.Deserialize(Of List(Of String))(raw), New List(Of String)())
                If Not String.IsNullOrEmpty(key) Then result.Add(key)
            Next
        Catch ex As JsonException
        End Try
        Return result
    End Function

    Friend Function AllowClouds(keys As IEnumerable(Of String)) As Boolean
        Dim all As HashSet(Of String) = LoadAllowedClouds()
        Dim added As Boolean = False
        For Each key As String In keys
            If Not String.IsNullOrEmpty(key) AndAlso all.Add(key) Then added = True
        Next
        If Not added Then Return True
        Try
            _port.SetValue(CloudValueName, JsonSerializer.Serialize(all.ToList()))
            Return True
        Catch
            Return False
        End Try
    End Function

    Friend Function ResetToUntouched() As Boolean
        Return Save(New PersonalOfferedSnapshot With {
            .StateKind = PersonalOfferedStateKind.Untouched,
            .StartedFromPreLink = False,
            .PreLinkDrivesOfferDismissed = False,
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
            AddressOf ServerFeatures.IsPersonalCircleActive,
            readServedFolders:=AddressOf ReadLiveServedFoldersAsync,
            applyRespectingStop:=AddressOf ApplyLiveWorkerRespectingStopAsync,
            log:=AddressOf AppFileLogger.LogException),
        LazyThreadSafetyMode.ExecutionAndPublication)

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
    Private ReadOnly _readServedFolders As Func(Of Task(Of List(Of ShareFolder)))
    Private ReadOnly _applyRespectingStop As Func(Of List(Of ShareFolder), IReadOnlyList(Of String), Task)
    Private ReadOnly _log As Action(Of String, Exception)

    ''' <summary>One first decision at a time, and one push at a time: a push takes the list when its turn comes, so an
    ''' older list never lands after a newer one.</summary>
    Private ReadOnly _decideGate As New SemaphoreSlim(1, 1)
    Private ReadOnly _pushGate As New SemaphoreSlim(1, 1)
    Private _lastPushed As String
    Private _lastPushedTick As Long

    ''' <summary>The waits between the attempts of <see cref="ApplyEffectiveListAsync"/>.</summary>
    Friend Property RetryDelays As TimeSpan() = {TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30)}

    ''' <summary>Linking switches the mode and then reports the link: the same list within this time is pushed once.</summary>
    Private Const SameListMs As Long = 30000

    Private _knownDrivesInitialized As Boolean
    ''' <summary>A cloud drive appeared and the worker has not had the list since: it was pushed without the
    ''' drive's exclusion, so an edited list is pushed again too.</summary>
    Private _cloudArrived As Boolean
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
                   Optional resolveLink As Func(Of String, String) = Nothing,
                   Optional readServedFolders As Func(Of Task(Of List(Of ShareFolder))) = Nothing,
                   Optional applyRespectingStop As Func(Of List(Of ShareFolder), IReadOnlyList(Of String), Task) = Nothing,
                   Optional log As Action(Of String, Exception) = Nothing)
        _store = If(store, PersonalOfferedStore.CreateDefault())
        _enumerateDrives = If(enumerateDrives, Function() Array.Empty(Of PersonalOfferedDrive)())
        _readPreLinkPaths = If(readPreLinkPaths, Function() Array.Empty(Of String)())
        _getParams = If(getParams, Function(p) New ShareRootParams())
        _trySetParams = If(trySetParams, Function(p, v) True)
        _applyWorker = If(applyWorker, Function(f, b) Task.CompletedTask)
        _isPersonalActive = If(isPersonalActive, Function() False)
        _secretRoots = If(secretRoots, PersonalOfferedPathGuard.ProtectedSecretStoreRoots())
        _resolveLink = resolveLink
        _readServedFolders = readServedFolders
        _applyRespectingStop = If(applyRespectingStop, _applyWorker)
        _log = If(log, Sub(text, ex)
                       End Sub)
    End Sub

    ''' <summary>What a page shows before the first decision. A guess only: nothing is ever pushed or stored from it in
    ''' the running program (<see cref="DecideFirstListAsync"/> asks the worker).</summary>
    Private Shared Function ReadLivePreLinkPaths() As IReadOnlyList(Of String)
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim list As New List(Of String)()
        For Each host As String In ShareServing.FmsHostsOf(ShareServing.Current.LastStatus)
            If Not String.IsNullOrWhiteSpace(host) AndAlso seen.Add(host) Then list.Add(host)
        Next
        ' Once the worker answered, a folder it does not serve is known but not shared.
        If ShareServing.Current.LastStatus IsNot Nothing Then Return list
        For Each known As String In ShareKnownFolders.All()
            If Not String.IsNullOrWhiteSpace(known) AndAlso seen.Add(known) Then list.Add(known)
        Next
        Return list
    End Function

    ''' <summary>The folders the worker serves, from its own stored list; the worker is started when needed. Nothing =
    ''' unknown (no answer, a refusal, or a list the worker could not read), never "none".</summary>
    Private Shared Async Function ReadLiveServedFoldersAsync() As Task(Of List(Of ShareFolder))
        Dim status As WorkerStatus = Await ShareController.EnsureRunningReconciledAsync()
        If status Is Nothing Then Return Nothing
        ShareServing.Current.LastStatus = status
        Return ServedFoldersOf(status)
    End Function

    Friend Shared Function ServedFoldersOf(status As WorkerStatus) As List(Of ShareFolder)
        If status Is Nothing Then Return Nothing
        Dim served As List(Of ShareFolder) = ShareController.FmsFoldersOnly(status.Roots)
        Dim problem As String = If(status.LastError, "")
        If served.Count = 0 AndAlso (problem.StartsWith("read shares", StringComparison.Ordinal) OrElse
                                     problem.StartsWith("parse shares", StringComparison.Ordinal)) Then Return Nothing
        Return served
    End Function

    Private Shared Function ApplyLiveWorkerAsync(folders As List(Of ShareFolder), blockedPaths As IReadOnlyList(Of String)) As Task
        ' A person's own act (linking, an edit) starts the server, so their earlier Stop no longer holds.
        ServerStopRecord.ClearUserStop()
        Return PushLiveAsync(folders, blockedPaths, startServing:=True)
    End Function

    Private Shared Function ApplyLiveWorkerRespectingStopAsync(folders As List(Of ShareFolder), blockedPaths As IReadOnlyList(Of String)) As Task
        Return PushLiveAsync(folders, blockedPaths, startServing:=Not ServerStopRecord.UserStopped())
    End Function

    ''' <summary>Throws when the list did not reach the worker or was refused; the worker's own words may name a folder,
    ''' so they are not repeated.</summary>
    Private Shared Async Function PushLiveAsync(folders As List(Of ShareFolder), blockedPaths As IReadOnlyList(Of String), startServing As Boolean) As Task
        Dim res As ShareController.ShareResult = Await ShareController.SharePersonalOfferedAsync(folders, startServing:=startServing, blockedPaths:=blockedPaths)
        If res.Status IsNot Nothing Then
            ShareServing.Current.LastStatus = res.Status
            ManagerSnapshotService.Instance.NoteWorkerStatus(res.Status)
        End If
        If Not res.Reachable Then Throw New InvalidOperationException("the share worker was not reached")
        If Not String.IsNullOrEmpty(res.ErrorText) Then Throw New InvalidOperationException("the share worker refused the list or the start")
        Dim pub As ExchangePublisher = ExchangeDeviceHost.Current?.Publisher
        If pub IsNot Nothing Then
            Dim unused As Task = pub.ApplyNowAsync(CancellationToken.None)
        End If
        Dim snapRefresh As Task = ManagerSnapshotService.Instance.RefreshLocalAsync(CancellationToken.None)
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

    ' --- cloud drives (REMOTE-CONTROL 0.36 rule 33) ---------------------------------------------------------

    ''' <summary>The ready cloud drive an entry's root is, or Nothing (an ordinary drive or a folder).</summary>
    Friend Function CloudDriveAt(hostPath As String) As PersonalOfferedDrive
        Return CloudDrives().FirstOrDefault(Function(d) String.Equals(d.RootPath, PersonalOfferedPathGuard.NormalizePath(hostPath), StringComparison.OrdinalIgnoreCase))
    End Function

    Friend Function IsCloudClosed(hostPath As String) As Boolean
        Dim drive As PersonalOfferedDrive = CloudDriveAt(hostPath)
        Return drive IsNot Nothing AndAlso Not _store.LoadAllowedClouds().Contains(drive.CloudKey)
    End Function

    ''' <summary>The entries other devices reach: the list excluding cloud drives nobody agreed to open.</summary>
    Friend Function OpenEntries() As IReadOnlyList(Of PersonalOfferedEntry)
        Dim closed As HashSet(Of String) = ClosedCloudRoots()
        Return ResolveEntries().Where(Function(e) Not closed.Contains(e.HostPath)).ToArray()
    End Function

    ''' <summary>The worker's exclusions: the secret stores and every closed cloud drive. A drive holding a folder
    ''' opened on purpose is left to the folder list, since blocking it would close that folder too.</summary>
    Friend Function BlockedPaths() As IReadOnlyList(Of String)
        Dim result As New List(Of String)(_secretRoots)
        Dim open As String() = OpenEntries().Select(Function(e) e.HostPath).ToArray()
        For Each root As String In ClosedCloudRoots()
            If Not open.Any(Function(p) p.StartsWith(root, StringComparison.OrdinalIgnoreCase)) Then result.Add(root)
        Next
        Return result
    End Function

    ''' <summary>The one agreement: the person opens a listed cloud drive to their devices.</summary>
    Friend Async Function AllowCloudAsync(hostPath As String) As Task(Of PersonalOfferedEditResult)
        Dim refused As PersonalOfferedEditResult = Await RefuseUnknownListAsync()
        If refused IsNot Nothing Then Return refused
        Dim drive As PersonalOfferedDrive = CloudDriveAt(hostPath)
        If drive Is Nothing Then Return PersonalOfferedEditResult.Failed(PersonalOfferedPathRefusal.NotFound, RefusalMessage(PersonalOfferedPathRefusal.NotFound))
        If Not _store.AllowClouds({drive.CloudKey}) Then Return PersonalOfferedEditResult.Failed(PersonalOfferedPathRefusal.InvalidPath, ExternalControlWords.Text(ExternalControlKeys.SaveFailed))
        RaiseEvent Changed(Me, EventArgs.Empty)
        Await ApplyNowAsync()
        Return PersonalOfferedEditResult.Success()
    End Function

    Private Function CloudDrives() As IEnumerable(Of PersonalOfferedDrive)
        Return SafeDrives().Where(Function(d) d.IsCloud)
    End Function

    Private Function ClosedCloudRoots() As HashSet(Of String)
        Dim result As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim clouds As PersonalOfferedDrive() = CloudDrives().ToArray()
        If clouds.Length = 0 Then Return result
        Dim allowed As HashSet(Of String) = _store.LoadAllowedClouds()
        For Each drive As PersonalOfferedDrive In clouds
            If Not allowed.Contains(drive.CloudKey) Then result.Add(drive.RootPath)
        Next
        Return result
    End Function

    ''' <summary>Adding a cloud drive on purpose is the agreement for it.</summary>
    Private Function AllowAdded(roots As IEnumerable(Of String)) As Boolean
        Dim keys As String() = roots.Select(Function(r) CloudDriveAt(r)).Where(Function(d) d IsNot Nothing).Select(Function(d) d.CloudKey).ToArray()
        Return keys.Length = 0 OrElse _store.AllowClouds(keys)
    End Function

    Friend Function IsTargetPathAllowed(candidatePath As String) As Boolean
        Dim roots As IReadOnlyList(Of String) = OpenEntries().Select(Function(e) e.HostPath).ToArray()
        Return PersonalOfferedPathGuard.IsPathAllowed(roots, candidatePath, _secretRoots, _resolveLink)
    End Function

    Friend Function IsRelativeTargetPathAllowed(rootPath As String, relativeSubPath As String) As Boolean
        Dim roots As IReadOnlyList(Of String) = OpenEntries().Select(Function(e) e.HostPath).ToArray()
        Return PersonalOfferedPathGuard.IsRelativePathAllowed(roots, rootPath, relativeSubPath, _secretRoots, _resolveLink)
    End Function

    ''' <summary>Builds the worker folder payload with unique names, read-only flags, and preserved PINs
    ''' (accessPin is never logged or shown in UI).</summary>
    Friend Function BuildWorkerFolders() As List(Of ShareFolder)
        Dim entries As IReadOnlyList(Of PersonalOfferedEntry) = OpenEntries()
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
                If addDrive.IsCloud Then
                    _cloudArrived = True
                    changedFlag = True
                End If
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
        If Not changedFlag OrElse Not _isPersonalActive.Invoke() Then Return changedFlag
        If Await DecideFirstListAsync() AndAlso (_cloudArrived OrElse EffectiveStateKind() = PersonalOfferedStateKind.Untouched) Then
            If Await ApplyNowAsync(respectUserStop:=True) Then _cloudArrived = False
        End If
        Return changedFlag
    End Function

    ' --- the first list and its push without a click (FMSWIN-1444) ------------------------------------------

    ''' <summary>
    ''' Makes the list other devices get equal to the list the person sees: after linking, at a program start and after a
    ''' switch to personal mode. The first time, folders shared before are read from the worker and become the list;
    ''' without an answer nothing is stored or pushed. Never throws; repeats a few times and logs. False = not pushed.
    ''' </summary>
    Friend Async Function ApplyEffectiveListAsync(Optional respectUserStop As Boolean = False) As Task(Of Boolean)
        Try
            For attempt As Integer = 0 To RetryDelays.Length
                If Not _isPersonalActive.Invoke() Then Return False
                If Await DecideFirstListAsync() Then
                    RefreshDrives()   ' the baseline a plugged drive is compared with
                    If Await ApplyNowAsync(respectUserStop, skipSameList:=True) Then Return True
                End If
                If attempt < RetryDelays.Length Then Await Task.Delay(RetryDelays(attempt))
            Next
            _log("Personal offered folders: the list was not published; the next start or change tries again", Nothing)
        Catch ex As Exception
            _log("Personal offered folders: publishing the list", ex)
        End Try
        Return False
    End Function

    ''' <summary>Stores the first list once: the folders the worker serves as the person's own list, or "all drives" when
    ''' it serves none. False = the worker's folders are unknown and nothing was stored.</summary>
    Private Async Function DecideFirstListAsync() As Task(Of Boolean)
        If _readServedFolders Is Nothing Then Return True
        Dim decided As Boolean = False
        Await _decideGate.WaitAsync()
        Try
            Dim snap As PersonalOfferedSnapshot = _store.Load()
            If snap.HasPersistedState AndAlso snap.ServedKnown Then Return True
            Dim served As List(Of ShareFolder) = Await _readServedFolders.Invoke()
            If served Is Nothing Then
                _log("Personal offered folders: the share worker did not tell its folders, nothing was changed", Nothing)
                Return False
            End If
            Dim entries As List(Of PersonalOfferedEntry) = EntriesFromServed(served)
            If entries.Count < served.Count Then
                _log("Personal offered folders: " & (served.Count - entries.Count).ToString(Globalization.CultureInfo.InvariantCulture) &
                     " shared folder(s) hold keys or have no usable path and are not offered", Nothing)
            End If
            ' A cloud drive the person shared before linking stays as it is.
            If Not snap.HasPersistedState Then AllowAdded(entries.Select(Function(e) e.HostPath))
            decided = _store.Save(FirstSnapshot(snap, entries))
            If Not decided Then _log("Personal offered folders: the first list could not be stored", Nothing)
        Catch ex As Exception
            _log("Personal offered folders: reading the shared folders", ex)
        Finally
            _decideGate.Release()
        End Try
        If decided Then RaiseEvent Changed(Me, EventArgs.Empty)
        Return decided
    End Function

    Private Function FirstSnapshot(snap As PersonalOfferedSnapshot, served As List(Of PersonalOfferedEntry)) As PersonalOfferedSnapshot
        If Not snap.HasPersistedState Then
            Return New PersonalOfferedSnapshot With {
                .StateKind = If(served.Count > 0, PersonalOfferedStateKind.Edited, PersonalOfferedStateKind.Untouched),
                .StartedFromPreLink = served.Count > 0,
                .Entries = served}
        End If
        ' Stored by an older build, which did not see what was served beside its list.
        Dim untouched As Boolean = snap.StateKind = PersonalOfferedStateKind.Untouched
        Dim current As List(Of PersonalOfferedEntry) = If(untouched, BuildUntouchedDriveEntries(), FilterValidEntries(snap.Entries))
        Dim have As New HashSet(Of String)(current.Select(Function(e) e.HostPath), StringComparer.OrdinalIgnoreCase)
        Dim extra As List(Of PersonalOfferedEntry) = served.Where(Function(e) Not have.Contains(e.HostPath) AndAlso Not (untouched AndAlso e.IsDrive)).ToList()
        If extra.Count = 0 Then Return snap
        current.AddRange(extra)
        Return New PersonalOfferedSnapshot With {
            .StateKind = PersonalOfferedStateKind.Edited,
            .StartedFromPreLink = snap.StartedFromPreLink,
            .PreLinkDrivesOfferDismissed = snap.PreLinkDrivesOfferDismissed,
            .OwnDrivesChoiceMade = snap.OwnDrivesChoiceMade,
            .Entries = current}
    End Function

    ''' <summary>The worker's folders as entries. The worker's own name is kept: the published resource id hangs on it.
    ''' Read-only is kept and only ever tightened by the local settings; the PIN stays with the worker.</summary>
    Private Function EntriesFromServed(served As IEnumerable(Of ShareFolder)) As List(Of PersonalOfferedEntry)
        Dim raw As New List(Of PersonalOfferedEntry)()
        For Each root As ShareFolder In served
            If root Is Nothing OrElse String.IsNullOrWhiteSpace(root.hostPath) Then Continue For
            raw.Add(New PersonalOfferedEntry With {
                .HostPath = root.hostPath,
                .Name = If(root.name, ""),
                .IsReadOnly = ShareController.ReconciledReadOnly(root.readOnly, _getParams(root.hostPath)),
                .IsDrive = PersonalOfferedPathGuard.IsDriveRoot(PersonalOfferedPathGuard.NormalizePath(root.hostPath))})
        Next
        Return FilterValidEntries(raw)
    End Function

    ''' <summary>The person changed the served folders on another page ("Folders"). There is one worker list, so the change
    ''' becomes the offered list; the next push would undo it otherwise. Before a first decision outside personal mode
    ''' nothing is stored: linking reads the worker then.</summary>
    Friend Sub TakeServedList(served As IEnumerable(Of ShareFolder))
        Try
            Dim snap As PersonalOfferedSnapshot = _store.Load()
            If Not snap.HasPersistedState AndAlso Not _isPersonalActive.Invoke() Then Return
            Dim entries As List(Of PersonalOfferedEntry) = EntriesFromServed(If(served, Array.Empty(Of ShareFolder)()))
            Dim current As IReadOnlyList(Of PersonalOfferedEntry) = ResolveEntries()
            Dim listed As New HashSet(Of String)(current.Select(Function(e) e.HostPath), StringComparer.OrdinalIgnoreCase)
            Dim added As String() = entries.Select(Function(e) e.HostPath).Where(Function(p) Not listed.Contains(p) AndAlso IsCloudClosed(p)).ToArray()
            ' A closed cloud drive is never served, so its absence from the worker's list is not a removal.
            Dim closed As HashSet(Of String) = ClosedCloudRoots()
            Dim have As New HashSet(Of String)(entries.Select(Function(e) e.HostPath), StringComparer.OrdinalIgnoreCase)
            entries.AddRange(current.Where(Function(e) closed.Contains(e.HostPath) AndAlso Not have.Contains(e.HostPath)))
            ' A drive newly ticked on the other page is added on purpose; the push that carried it still blocked it.
            If added.Length > 0 AndAlso AllowAdded(added) Then
                Dim unused As Task = ApplyNowAsync(respectUserStop:=True)
            End If
            If snap.HasPersistedState AndAlso String.Equals(Fingerprint(entries), Fingerprint(current), StringComparison.Ordinal) Then Return
            If Not _store.Save(New PersonalOfferedSnapshot With {
                    .StateKind = PersonalOfferedStateKind.Edited,
                    .StartedFromPreLink = snap.StartedFromPreLink,
                    .PreLinkDrivesOfferDismissed = snap.PreLinkDrivesOfferDismissed,
                    .OwnDrivesChoiceMade = snap.OwnDrivesChoiceMade,
                    .Entries = entries}) Then
                _log("Personal offered folders: a change of the shared folders could not be stored", Nothing)
                Return
            End If
            RaiseEvent Changed(Me, EventArgs.Empty)
        Catch ex As Exception
            _log("Personal offered folders: taking over a change of the shared folders", ex)
        End Try
    End Sub

    Private Shared Function Fingerprint(entries As IEnumerable(Of PersonalOfferedEntry)) As String
        Return String.Join(vbLf, entries.Select(Function(e) e.HostPath.ToUpperInvariant() & "|" & e.Name & "|" & If(e.IsReadOnly, "1", "0")).
                                 OrderBy(Function(line) line, StringComparer.Ordinal))
    End Function

    ''' <summary>An edit starts from the real list: while the folders shared before are unknown it is refused, because its
    ''' push would drop them. Nothing = go on.</summary>
    Private Async Function RefuseUnknownListAsync() As Task(Of PersonalOfferedEditResult)
        If Await DecideFirstListAsync() Then Return Nothing
        Return PersonalOfferedEditResult.Failed(PersonalOfferedPathRefusal.None, Localization.T("Служба общего доступа не отвечает."))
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
        If Not AllowAdded({canonical}) Then Return PersonalOfferedEditResult.Failed(PersonalOfferedPathRefusal.InvalidPath, ExternalControlWords.Text(ExternalControlKeys.SaveFailed))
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
        Dim refused As PersonalOfferedEditResult = Await RefuseUnknownListAsync()
        If refused IsNot Nothing Then Return refused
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
        If Not AllowAdded({canonical}) Then Return PersonalOfferedEditResult.Failed(PersonalOfferedPathRefusal.InvalidPath, ExternalControlWords.Text(ExternalControlKeys.SaveFailed))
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
        Dim refused As PersonalOfferedEditResult = Await RefuseUnknownListAsync()
        If refused IsNot Nothing Then Return refused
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
        Dim refused As PersonalOfferedEditResult = Await RefuseUnknownListAsync()
        If refused IsNot Nothing Then Return refused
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
        Dim refused As PersonalOfferedEditResult = Await RefuseUnknownListAsync()
        If refused IsNot Nothing Then Return refused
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
        Dim refused As PersonalOfferedEditResult = Await RefuseUnknownListAsync()
        If refused IsNot Nothing Then Return refused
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
        snap.PreLinkDrivesOfferDismissed = True
        snap.OwnDrivesChoiceMade = True
        If Not _store.Save(snap) Then Return PersonalOfferedEditResult.Failed(PersonalOfferedPathRefusal.InvalidPath, ExternalControlWords.Text(ExternalControlKeys.SaveFailed))
        SyncLock _gate
            _pendingNewDrives.Clear()
        End SyncLock
        RaiseEvent Changed(Me, EventArgs.Empty)
        Return PersonalOfferedEditResult.Success()
    End Function

    Friend Async Function AddAllDrivesAsync() As Task(Of PersonalOfferedEditResult)
        Dim refused As PersonalOfferedEditResult = Await RefuseUnknownListAsync()
        If refused IsNot Nothing Then Return refused
        Dim res As PersonalOfferedEditResult = AddAllDrives()
        If res.Ok Then Await ApplyNowAsync()
        Return res
    End Function

    ''' <summary>FMSWIN-1493: returns the number of pre-link folders when the one-time drives offer should be shown,
    ''' or 0 otherwise. Pure dormant read (never writes or pushes).</summary>
    Friend Function PreLinkDrivesOfferFolderCount() As Integer
        If Not _isPersonalActive.Invoke() Then Return 0
        Dim snap As PersonalOfferedSnapshot = _store.Load()
        Dim entries As List(Of PersonalOfferedEntry)
        If snap.HasPersistedState Then
            If snap.PreLinkDrivesOfferDismissed Then Return 0
            If snap.StateKind <> PersonalOfferedStateKind.Edited OrElse Not snap.StartedFromPreLink Then Return 0
            entries = FilterValidEntries(snap.Entries)
        Else
            entries = BuildPreLinkEntries()
            If entries.Count = 0 Then Return 0
        End If
        If entries.Count = 0 Then Return 0
        If entries.Any(Function(e) e.IsDrive OrElse PersonalOfferedPathGuard.IsDriveRoot(e.HostPath)) Then Return 0
        If Not AvailableDrivesToAdd().Any(Function(d) Not d.IsCloud) Then Return 0
        Return entries.Count
    End Function

    ''' <summary>FMSWIN-1493: true when this computer should show the one-time offer to open all drives.</summary>
    Friend Function ShouldOfferPreLinkDrives() As Boolean
        Return PreLinkDrivesOfferFolderCount() > 0
    End Function

    ''' <summary>FMSWIN-1493: dismisses the one-time offer permanently while keeping existing folders unchanged.</summary>
    Friend Function DismissPreLinkDrivesOffer() As PersonalOfferedEditResult
        Dim snap As PersonalOfferedSnapshot = MaterializeForEdit()
        snap.PreLinkDrivesOfferDismissed = True
        If Not _store.Save(snap) Then
            Return PersonalOfferedEditResult.Failed(PersonalOfferedPathRefusal.InvalidPath, ExternalControlWords.Text(ExternalControlKeys.SaveFailed))
        End If
        RaiseEvent Changed(Me, EventArgs.Empty)
        Return PersonalOfferedEditResult.Success()
    End Function

    Friend Async Function DismissPreLinkDrivesOfferAsync() As Task(Of PersonalOfferedEditResult)
        Dim refused As PersonalOfferedEditResult = Await RefuseUnknownListAsync()
        If refused IsNot Nothing Then Return refused
        Return DismissPreLinkDrivesOffer()
    End Function

    ''' <summary>FMSWIN-1493: accepts the one-time offer, opening all ready drives beside existing folders and dismissing the offer.</summary>
    Friend Function AcceptPreLinkDrivesOfferAsync() As Task(Of PersonalOfferedEditResult)
        Return AddAllDrivesAsync()
    End Function

    ''' <summary>FMSWIN-1539: true when the post-link "Done: device added" dialog should ask whether to open this
    ''' computer's own drives. Pure dormant read (never writes or pushes).</summary>
    Friend Function ShouldOfferOwnDrivesAfterLink() As Boolean
        If Not _isPersonalActive.Invoke() Then Return False
        If Not SafeDrives().Any(Function(d) Not d.IsCloud) Then Return False
        Dim snap As PersonalOfferedSnapshot = _store.Load()
        If Not snap.HasPersistedState Then Return True
        If snap.OwnDrivesChoiceMade Then Return False
        If snap.StateKind = PersonalOfferedStateKind.Edited Then
            Dim valid As List(Of PersonalOfferedEntry) = FilterValidEntries(snap.Entries)
            If valid.Any(Function(e) e.IsDrive OrElse PersonalOfferedPathGuard.IsDriveRoot(e.HostPath)) Then Return False
            Return AvailableDrivesToAdd().Any(Function(d) Not d.IsCloud)
        End If
        Return True
    End Function

    ''' <summary>FMSWIN-1539: user answered "Yes" to opening this computer's own drives after linking.</summary>
    Friend Async Function AcceptOwnDrivesOfferAsync() As Task(Of PersonalOfferedEditResult)
        Dim refused As PersonalOfferedEditResult = Await RefuseUnknownListAsync()
        If refused IsNot Nothing Then Return refused
        Dim snap As PersonalOfferedSnapshot = _store.Load()
        If snap.HasPersistedState AndAlso snap.StateKind = PersonalOfferedStateKind.Edited AndAlso FilterValidEntries(snap.Entries).Count > 0 Then
            Dim res As PersonalOfferedEditResult = AddAllDrives()
            If Not res.Ok Then Return res
            Await ApplyNowAsync(respectUserStop:=False, skipSameList:=False)
            Return res
        End If
        Dim untouchedSnap As New PersonalOfferedSnapshot With {
            .StateKind = PersonalOfferedStateKind.Untouched,
            .StartedFromPreLink = False,
            .PreLinkDrivesOfferDismissed = True,
            .OwnDrivesChoiceMade = True,
            .Entries = New List(Of PersonalOfferedEntry)(),
            .HasPersistedState = True}
        If Not _store.Save(untouchedSnap) Then
            Return PersonalOfferedEditResult.Failed(PersonalOfferedPathRefusal.InvalidPath, ExternalControlWords.Text(ExternalControlKeys.SaveFailed))
        End If
        SyncLock _gate
            _pendingNewDrives.Clear()
        End SyncLock
        RaiseEvent Changed(Me, EventArgs.Empty)
        Await ApplyNowAsync(respectUserStop:=False, skipSameList:=False)
        Return PersonalOfferedEditResult.Success()
    End Function

    ''' <summary>FMSWIN-1539: user answered "Not now" to opening this computer's own drives after linking.
    ''' Preserves pre-link or already-curated folders; on a fresh untouched computer persists an empty list and unshares.</summary>
    Friend Async Function DeclineOwnDrivesOfferAsync() As Task(Of PersonalOfferedEditResult)
        Dim refused As PersonalOfferedEditResult = Await RefuseUnknownListAsync()
        If refused IsNot Nothing Then Return refused
        Dim snap As PersonalOfferedSnapshot = _store.Load()
        If snap.HasPersistedState AndAlso snap.StateKind = PersonalOfferedStateKind.Edited Then
            snap.OwnDrivesChoiceMade = True
            snap.PreLinkDrivesOfferDismissed = True
            snap.Entries = FilterValidEntries(snap.Entries)
            If Not _store.Save(snap) Then
                Return PersonalOfferedEditResult.Failed(PersonalOfferedPathRefusal.InvalidPath, ExternalControlWords.Text(ExternalControlKeys.SaveFailed))
            End If
            RaiseEvent Changed(Me, EventArgs.Empty)
            Return PersonalOfferedEditResult.Success()
        End If
        Dim closedSnap As New PersonalOfferedSnapshot With {
            .StateKind = PersonalOfferedStateKind.Edited,
            .StartedFromPreLink = False,
            .PreLinkDrivesOfferDismissed = True,
            .OwnDrivesChoiceMade = True,
            .Entries = New List(Of PersonalOfferedEntry)(),
            .HasPersistedState = True}
        If Not _store.Save(closedSnap) Then
            Return PersonalOfferedEditResult.Failed(PersonalOfferedPathRefusal.InvalidPath, ExternalControlWords.Text(ExternalControlKeys.SaveFailed))
        End If
        RaiseEvent Changed(Me, EventArgs.Empty)
        Await ApplyNowAsync(respectUserStop:=True, skipSameList:=False)
        Return PersonalOfferedEditResult.Success()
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

    ''' <summary>Pushes the effective list. Never throws: a failure is logged. True = the worker has the list.</summary>
    ''' <param name="respectUserStop">Nobody asked for sharing now (a start, a plugged drive): a server the person
    ''' stopped gets the list and stays stopped.</param>
    ''' <param name="skipSameList">The same list pushed a moment ago is not pushed again.</param>
    Friend Async Function ApplyNowAsync(Optional respectUserStop As Boolean = False, Optional skipSameList As Boolean = False) As Task(Of Boolean)
        If Not _isPersonalActive.Invoke() Then Return False
        Await _pushGate.WaitAsync()
        Try
            Dim folders As List(Of ShareFolder) = BuildWorkerFolders()
            Dim print As String = Fingerprint(OpenEntries())
            If skipSameList AndAlso String.Equals(print, _lastPushed, StringComparison.Ordinal) AndAlso
               Environment.TickCount64 - _lastPushedTick < SameListMs Then Return True
            _lastPushed = Nothing
            If respectUserStop Then
                Await _applyRespectingStop(folders, BlockedPaths())
            Else
                Await _applyWorker(folders, BlockedPaths())
            End If
            _lastPushed = print
            _lastPushedTick = Environment.TickCount64
            Return True
        Catch ex As Exception
            _log("Personal offered folders: publishing the list", ex)
            Return False
        Finally
            _pushGate.Release()
        End Try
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
            .PreLinkDrivesOfferDismissed = snap.PreLinkDrivesOfferDismissed,
            .OwnDrivesChoiceMade = snap.OwnDrivesChoiceMade,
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
