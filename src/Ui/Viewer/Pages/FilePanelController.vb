#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Concurrent
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell

''' <summary>Window model for window <c>files</c> (slices 23-H and 23-I): owns the active pane, places tree state,
''' navigation commands, exchange directory adapter and window status line. Reaches the viewer only through
''' <see cref="IViewerFileHost"/>.</summary>
Partial Friend NotInheritable Class FilePanelController

    Private ReadOnly _ctx As ViewerPageContext
    Private ReadOnly _host As IViewerFileHost
    Private ReadOnly _isProbe As Boolean
    Private ReadOnly _paneA As PaneModel
    Private ReadOnly _paneB As PaneModel
    Private ReadOnly _credentialCache As New ConcurrentDictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
    Private ReadOnly _failedPlaces As New HashSet(Of String)(StringComparer.Ordinal)
    Private ReadOnly _rootSubscribers As New List(Of Action)()
    Private ReadOnly _subLock As New Object()

    Private _activePane As PaneModel
    Private _session As IPageSession
    Private _cancelReg As CancellationTokenRegistration
    Private _attached As Boolean
    Private _disposed As Boolean

    Private _resources As List(Of ResourceDescriptor) = New List(Of ResourceDescriptor)()
    Private _localPlaces As List(Of ManagerPlace) = New List(Of ManagerPlace)()
    Private _localDriveInfo As Dictionary(Of String, FilePanelPlaces.LocalDriveDisplayInfo) = New Dictionary(Of String, FilePanelPlaces.LocalDriveDisplayInfo)(StringComparer.Ordinal)
    Private _exchange As ManagerExchangePlaces
    Private _exchangeNodes As IReadOnlyList(Of ManagerExchangeNode) = Array.Empty(Of ManagerExchangeNode)()
    Private _exchangeLoading As Boolean
    Private _exchangeBusy As Boolean
    Private _exchangeTimer As System.Windows.Threading.DispatcherTimer
    Private _showTree As Boolean = True
    Private _probeForceDevices As Boolean
    Private _probeDevicesLoading As Boolean
    Private _statusOverrideText As String = ""
    Private _statusOverrideTone As Tone = Tone.Neutral
    Private _statusOverrideCommand As KitCommand
    Private _activeSelectionKeys As IReadOnlyList(Of String) = Array.Empty(Of String)()
    Private _activeSelectionRows As IReadOnlyList(Of Object) = Array.Empty(Of Object)()
    Private _thumbnails As FilePanelThumbnails
    Private _probeThumbnailSize As Integer

    ' The three things outside the program a pane reaches; a fact puts its own in their place.
    Private Shared ReadOnly DefaultLogicalDrivesSource As Func(Of String()) = AddressOf SafeLogicalDrives
    Private Shared ReadOnly DefaultDriveInfoSource As Func(Of String, FilePanelPlaces.LocalDriveDisplayInfo) = AddressOf ReadDriveDisplayInfoSafe
    Private Shared ReadOnly DefaultExchangeSource As Func(Of ManagerExchangePlaces) = Function() ManagerExchangePlaces.CreateDefault()

    Friend Property ResourceSource As Func(Of List(Of ResourceDescriptor)) = AddressOf LoadResourcesSafe
    Friend Property LogicalDrivesSource As Func(Of String()) = DefaultLogicalDrivesSource
    Friend Property DriveInfoSource As Func(Of String, FilePanelPlaces.LocalDriveDisplayInfo) = DefaultDriveInfoSource
    Friend Property ExchangeSource As Func(Of ManagerExchangePlaces) = DefaultExchangeSource
    ''' <summary>How a pane connects a place; Nothing is the application's own opener.</summary>
    Friend Property PlaceOpener As Func(Of ManagerPlace, CancellationToken, ManagerOpenResult)

    Friend Event StateChanged As EventHandler
    Friend Event TreeVisibilityChanged As EventHandler

    Friend Sub New(ctx As ViewerPageContext, Optional isProbe As Boolean = False)
        If ctx Is Nothing Then Throw New ArgumentNullException(NameOf(ctx))
        _ctx = ctx
        _host = ctx.Files
        _isProbe = isProbe
        _paneA = New PaneModel(Me, "a")
        _paneB = New PaneModel(Me, "b")
        _activePane = _paneA
        _twoPanes = Not isProbe AndAlso Preferences().FilesTwoPanes
        _showTree = isProbe OrElse Preferences().FilesShowTree
        ReadPlaces()
    End Sub

    Friend ReadOnly Property Context As ViewerPageContext
        Get
            Return _ctx
        End Get
    End Property

    Friend ReadOnly Property Host As IViewerFileHost
        Get
            Return _host
        End Get
    End Property

    Friend ReadOnly Property IsProbe As Boolean
        Get
            Return _isProbe
        End Get
    End Property

    Friend ReadOnly Property PaneA As PaneModel
        Get
            Return _paneA
        End Get
    End Property

    Friend ReadOnly Property ActivePane As PaneModel
        Get
            Return _activePane
        End Get
    End Property

    Friend Property ShowTree As Boolean
        Get
            Return _showTree
        End Get
        Set(value As Boolean)
            If _showTree = value Then Return
            _showTree = value
            RaiseEvent TreeVisibilityChanged(Me, EventArgs.Empty)
        End Set
    End Property

    ''' <summary>The pictures of the tiles, made on first use and released with the session.</summary>
    Friend ReadOnly Property Thumbnails As FilePanelThumbnails
        Get
            If _thumbnails Is Nothing Then
                _thumbnails = If(_isProbe,
                    New FilePanelThumbnails(_host, Function(row, px) FilePanelThumbnails.SamplePicture(row, px)),
                    New FilePanelThumbnails(_host))
                If _disposed Then _thumbnails.Dispose()
            End If
            Return _thumbnails
        End Get
    End Property

    ''' <summary>The thumbnail size in force; a probe scene holds its own and stores nothing.</summary>
    Friend Function ThumbnailTier() As Integer
        If _isProbe AndAlso _probeThumbnailSize > 0 Then Return _probeThumbnailSize
        Return FilePanelThumbnails.ResolveSize(Preferences())
    End Function

    Friend ReadOnly Property Places As TreeSpec
        Get
            Return FilePanelPlaces.Tree(_ctx)
        End Get
    End Property

    Friend ReadOnly Property LocalPlaces As IReadOnlyList(Of ManagerPlace)
        Get
            Return _localPlaces
        End Get
    End Property

    Friend Function LocalDriveInfoOf(placeId As String) As FilePanelPlaces.LocalDriveDisplayInfo
        If String.IsNullOrEmpty(placeId) OrElse _localDriveInfo Is Nothing Then Return Nothing
        Dim info As FilePanelPlaces.LocalDriveDisplayInfo = Nothing
        If _localDriveInfo.TryGetValue(placeId, info) Then Return info
        Return Nothing
    End Function

    Friend ReadOnly Property Resources As IReadOnlyList(Of ResourceDescriptor)
        Get
            Return _resources
        End Get
    End Property

    Friend ReadOnly Property ExchangeNodes As IReadOnlyList(Of ManagerExchangeNode)
        Get
            Return _exchangeNodes
        End Get
    End Property

    Friend ReadOnly Property IsExchangeLoading As Boolean
        Get
            Return _exchangeLoading OrElse _probeDevicesLoading
        End Get
    End Property

    Friend Function Preferences() As ModernViewerPreferences
        If _host IsNot Nothing Then
            Dim p As ModernViewerPreferences = _host.Preferences()
            If p IsNot Nothing Then Return p
        End If
        If _ctx.Preferences IsNot Nothing Then
            Dim p As ModernViewerPreferences = _ctx.Preferences.Invoke()
            If p IsNot Nothing Then Return p
        End If
        Return New ModernViewerPreferences()
    End Function

    Friend Sub SavePreferences()
        _host?.SavePreferences()
    End Sub

    Friend Function ExchangeSectionVisible() As Boolean
        Dim prefs As ModernViewerPreferences = Preferences()
        If Not prefs.FileManagerShowDevicePlaces Then Return False
        If _isProbe Then
            If _probeForceDevices OrElse _probeDevicesLoading Then Return True
            Dim hasPart As Boolean = If(KitApp.Host?.Parts?.Has("exchange-account"), False)
            Return hasPart AndAlso _exchangeNodes.Count > 0
        End If
        Return ExchangeFeatures.IsEnabled() AndAlso (_exchangeLoading OrElse _exchangeNodes.Count > 0)
    End Function

    Friend Function IsPlaceFailed(placeId As String) As Boolean
        If String.IsNullOrEmpty(placeId) Then Return False
        Return _failedPlaces.Contains(placeId)
    End Function

    Friend Sub MarkPlaceFailed(placeId As String, failed As Boolean)
        If String.IsNullOrEmpty(placeId) Then Return
        ' Do not call NotifyRootsChanged() here: KitTree.ReloadRoots rebuilds root nodes collapsed
        ' and does not read TreeNodeSpec.State, so reloading collapses "This PC" on any failed drive.
        If failed Then
            _failedPlaces.Add(placeId)
        Else
            _failedPlaces.Remove(placeId)
        End If
    End Sub

    Friend Sub Attach(session As IPageSession)
        If session Is Nothing Then Return
        _session = session
        If Not _attached Then
            _attached = True
            If _host IsNot Nothing Then
                AddHandler _host.ManagerLocationChanged, AddressOf OnHostManagerLocationChanged
                AddHandler _host.BatchItemDone, AddressOf OnHostBatchItemDone
                AddHandler _host.BatchCompleted, AddressOf OnHostBatchCompleted
                AddHandler _host.BatchProgressChanged, AddressOf OnHostBatchProgress
                AddHandler _host.ManagerArchiveProgress, AddressOf OnHostArchiveProgress
                AddHandler _host.ManagerPrepareProgress, AddressOf OnHostPrepareProgress
            End If
            _cancelReg = session.Cancel.Register(AddressOf EndSession)
            If Not _isProbe Then
                StartExchangeDiscovery()
            End If
        End If
    End Sub

    Friend Sub EndSession()
        If _disposed Then Return
        _disposed = True
        StopExchangeTimer()
        Try
            _cancelReg.Dispose()
        Catch
        End Try
        If _host IsNot Nothing Then
            RemoveHandler _host.ManagerLocationChanged, AddressOf OnHostManagerLocationChanged
            RemoveHandler _host.BatchItemDone, AddressOf OnHostBatchItemDone
            RemoveHandler _host.BatchCompleted, AddressOf OnHostBatchCompleted
            RemoveHandler _host.BatchProgressChanged, AddressOf OnHostBatchProgress
            RemoveHandler _host.ManagerArchiveProgress, AddressOf OnHostArchiveProgress
            RemoveHandler _host.ManagerPrepareProgress, AddressOf OnHostPrepareProgress
        End If
        EndRun()
        DisposeClipboard()
        _thumbnails?.Dispose()
        _paneA.EndSession()
        _paneB.EndSession()
        Try
            _exchange?.Dispose()
        Catch
        End Try
        _exchange = Nothing
        _credentialCache.Clear()
    End Sub

    Friend Sub SetActive(pane As PaneModel)
        If pane Is Nothing OrElse Object.ReferenceEquals(_activePane, pane) Then Return
        _activePane = pane
        _activeSelectionKeys = pane.SelectionKeys
        _activeSelectionRows = pane.SelectionRows
        If _statusIsRefusal Then ClearStatus()
        RaiseEvent ActivePaneChanged(Me, EventArgs.Empty)
        RaiseStateChanged()
        PaneCountsChanged(pane)
    End Sub

    Friend Sub OnSelectionChanged(pane As PaneModel, keys As IReadOnlyList(Of String), rows As IReadOnlyList(Of Object))
        If pane Is Nothing Then Return
        pane.SetSelection(keys)
        pane.SetSelectionRows(rows)
        pane.UpdateStatusText(pane.SelectionKeys.Count)
        If Object.ReferenceEquals(pane, _activePane) Then
            _activeSelectionKeys = pane.SelectionKeys
            _activeSelectionRows = pane.SelectionRows
            If _statusIsRefusal Then ClearStatus()
            RaiseStateChanged()
        End If
    End Sub

    Friend Function ActiveContext() As CommandContext
        Return New CommandContext(_activeSelectionKeys, _activeSelectionRows, _session)
    End Function

    Friend Function WindowCommands() As KitCommand()
        Return Commands(_activePane)
    End Function

    ''' <summary>The one command list of a pane (slice 23-J): bar, row menu and empty-area menu are built from it.</summary>
    Friend Function Commands(pane As PaneModel) As KitCommand()
        Return FilePanelCommands.Pane(_ctx, If(pane, _paneA))
    End Function

    Friend Function Status() As StatusLine
        Return FilePanelStatus.Window(Me)
    End Function

    Friend Sub SetStatus(text As String, Optional tone As Tone = Tone.Neutral, Optional command As KitCommand = Nothing)
        If Not String.IsNullOrEmpty(text) Then _lastReport = Nothing
        _statusOverrideText = If(text, "")
        _statusOverrideTone = tone
        _statusOverrideCommand = command
        _statusIsRefusal = False
        If _session IsNot Nothing AndAlso Not String.IsNullOrEmpty(text) Then
            _session.Notify(text, tone)
        End If
        RefreshPaneStatusLines()
        RaiseStateChanged()
    End Sub

    Friend Sub ClearStatus()
        If String.IsNullOrEmpty(_statusOverrideText) Then Return
        _statusOverrideText = ""
        _statusOverrideTone = Tone.Neutral
        _statusOverrideCommand = Nothing
        _statusIsRefusal = False
        RepaintStatus()
        RefreshPaneStatusLines()
        RaiseStateChanged()
    End Sub

    Private Sub RefreshPaneStatusLines()
        _paneA.RefreshStatusLine()
        _paneB.RefreshStatusLine()
    End Sub

    Friend Function SubscribeRoots(callback As Action) As IDisposable
        If callback Is Nothing Then Return New NullDisposable()
        SyncLock _subLock
            _rootSubscribers.Add(callback)
        End SyncLock
        Return New CallbackSubscription(Me, callback)
    End Function

    Friend Sub NotifyRootsChanged()
        Dim snapshot As Action()
        SyncLock _subLock
            snapshot = _rootSubscribers.ToArray()
        End SyncLock
        For Each cb As Action In snapshot
            Try
                cb.Invoke()
            Catch
            End Try
        Next
    End Sub

    Friend Sub ReadPlaces()
        Dim prefs As ModernViewerPreferences = Preferences()
        If _isProbe Then
            _resources = New List(Of ResourceDescriptor) From {
                New ResourceDescriptor With {.Id = "res-nas", .Kind = ResourceKind.Sftp, .DisplayName = "NAS Photos", .Host = "nas.local", .Port = 22, .UserName = "alex", .RootPath = "/photos"},
                New ResourceDescriptor With {.Id = "res-smb", .Kind = ResourceKind.Smb, .DisplayName = "Studio Share", .RootPath = "\\studio\media"}
            }
            _localPlaces = New List(Of ManagerPlace) From {
                ManagerPlace.ForDrive("C:\", "C:"),
                ManagerPlace.ForDrive("D:\", "D:")
            }
            _localDriveInfo = New Dictionary(Of String, FilePanelPlaces.LocalDriveDisplayInfo)(StringComparer.Ordinal) From {
                {"local:C:\", New FilePanelPlaces.LocalDriveDisplayInfo(DriveType.Fixed, True, "Windows")},
                {"local:D:\", New FilePanelPlaces.LocalDriveDisplayInfo(DriveType.CDRom, False, "")}
            }
            If _probeForceDevices OrElse If(KitApp.Host?.Parts?.Has("exchange-account"), False) Then
                _exchangeNodes = BuildProbeExchangeNodes()
            Else
                _exchangeNodes = Array.Empty(Of ManagerExchangeNode)()
            End If
            Return
        End If

        _resources = ResourceSource.Invoke()
        Dim drives As String()
        Dim preloadedInfo As Dictionary(Of String, FilePanelPlaces.LocalDriveDisplayInfo) = Nothing
        Dim useDefaultDrives As Boolean = Object.ReferenceEquals(LogicalDrivesSource, DefaultLogicalDrivesSource) AndAlso
                                          Object.ReferenceEquals(DriveInfoSource, DefaultDriveInfoSource)
        If useDefaultDrives Then
            FilePanelPlaces.ReadLocalDrives(drives, preloadedInfo)
        Else
            Dim drivesReader As Func(Of String()) = LogicalDrivesSource
            If drivesReader Is Nothing Then drivesReader = DefaultLogicalDrivesSource
            drives = drivesReader.Invoke()
        End If
        Dim built As List(Of ManagerPlace) = ManagerAddress.BuildPlaces(drives, _resources, prefs.FileManagerShowLocalPlaces, False)
        _localPlaces = built.Where(Function(p) p.Kind = ResourceKind.Local).ToList()
        Dim driveInfoMap As New Dictionary(Of String, FilePanelPlaces.LocalDriveDisplayInfo)(StringComparer.Ordinal)
        Dim reader As Func(Of String, FilePanelPlaces.LocalDriveDisplayInfo) = DriveInfoSource
        If reader Is Nothing Then reader = DefaultDriveInfoSource
        For Each place As ManagerPlace In _localPlaces
            Try
                Dim info As FilePanelPlaces.LocalDriveDisplayInfo = Nothing
                If preloadedInfo IsNot Nothing AndAlso preloadedInfo.TryGetValue(place.RootPath, info) AndAlso info IsNot Nothing Then
                    driveInfoMap(place.Id) = info
                Else
                    info = reader.Invoke(place.RootPath)
                    If info IsNot Nothing Then driveInfoMap(place.Id) = info
                End If
            Catch
                driveInfoMap(place.Id) = New FilePanelPlaces.LocalDriveDisplayInfo(DriveType.Unknown, False, "")
            End Try
        Next
        _localDriveInfo = driveInfoMap
    End Sub

    Friend Function NetworkResources() As IReadOnlyList(Of ResourceDescriptor)
        Dim prefs As ModernViewerPreferences = Preferences()
        If Not prefs.FileManagerShowResourcePlaces Then Return Array.Empty(Of ResourceDescriptor)()
        Return _resources.Where(Function(r) r.Kind = ResourceKind.Sftp OrElse r.Kind = ResourceKind.Smb OrElse r.Kind = ResourceKind.Unc).ToList()
    End Function

    Friend Async Function OpenPlaceAsync(nodeId As String, Optional pane As PaneModel = Nothing) As Task
        Dim target As PaneModel = If(pane, _activePane)
        If String.IsNullOrEmpty(nodeId) Then Return
        If String.Equals(nodeId, FilePanelPlaces.TriageNodeId, StringComparison.Ordinal) Then
            Await target.ReturnToTriageAsync()
            Return
        End If
        ' A place would take the pane out of the viewing list; refused before an attach is asked.
        If Not target.IsManagerMode AndAlso RefusedByBatch() Then Return
        If nodeId.StartsWith(FilePanelPlaces.DriveNodePrefix, StringComparison.Ordinal) Then
            Dim placeId As String = nodeId.Substring(FilePanelPlaces.DriveNodePrefix.Length)
            Dim place As ManagerPlace = _localPlaces.FirstOrDefault(Function(p) String.Equals(p.Id, placeId, StringComparison.Ordinal))
            If place IsNot Nothing Then
                Await target.NavigateAsync(ManagerIntent.Go, ManagerLocation.AtRoot(place))
            End If
            Return
        End If
        If nodeId.StartsWith(FilePanelPlaces.FolderNodePrefix, StringComparison.Ordinal) Then
            Dim folderPath As String = nodeId.Substring(FilePanelPlaces.FolderNodePrefix.Length)
            Dim resolved As ManagerAddressResult = ManagerAddress.Resolve(folderPath, _resources)
            If resolved.Kind = ManagerAddressKind.Ok Then
                Await target.NavigateAsync(ManagerIntent.Go, resolved.Location)
            End If
            Return
        End If
        If nodeId.StartsWith(FilePanelPlaces.ResourceNodePrefix, StringComparison.Ordinal) Then
            Dim resId As String = nodeId.Substring(FilePanelPlaces.ResourceNodePrefix.Length)
            Dim desc As ResourceDescriptor = _resources.FirstOrDefault(Function(r) String.Equals(r.Id, resId, StringComparison.OrdinalIgnoreCase))
            If desc IsNot Nothing Then
                Dim place As ManagerPlace = ManagerPlace.ForResource(desc)
                Await target.NavigateAsync(ManagerIntent.Go, ManagerLocation.AtRoot(place))
            End If
            Return
        End If
        If nodeId.StartsWith(FilePanelPlaces.DeviceNodePrefix, StringComparison.Ordinal) Then
            Dim devId As String = nodeId.Substring(FilePanelPlaces.DeviceNodePrefix.Length)
            Dim node As ManagerExchangeNode = _exchangeNodes.FirstOrDefault(Function(n) String.Equals(n.Id, devId, StringComparison.Ordinal))
            If node IsNot Nothing Then
                Await OpenExchangeNodeAsync(node, target)
            End If
        End If
    End Function

    Friend Async Function OpenExchangeNodeAsync(node As ManagerExchangeNode, pane As PaneModel) As Task
        If node Is Nothing Then Return
        If node.Kind <> ManagerExchangeNodeKind.Root Then
            If node.State = ManagerExchangeAvailability.SignInRequired OrElse node.State = ManagerExchangeAvailability.Revoked Then
                _host?.OpenSettings(FileSettingsTarget.FileManager)
            End If
            Return
        End If
        If node.Place IsNot Nothing Then
            If node.State <> ManagerExchangeAvailability.Available Then
                SetStatus(node.StateText, Tone.Warning)
                Return
            End If
            Await pane.NavigateAsync(ManagerIntent.Go, ManagerLocation.AtRoot(node.Place))
            Return
        End If
        If node.State <> ManagerExchangeAvailability.Available AndAlso node.State <> ManagerExchangeAvailability.Locked Then
            SetStatus(node.StateText, Tone.Warning)
            Return
        End If
        If _isProbe OrElse _exchange Is Nothing OrElse _session Is Nothing Then
            SetStatus(node.StateText, Tone.Warning)
            Return
        End If

        Dim skipConfirm As Boolean = ViewerCircleFolderPolicy.ShouldSkipManualAttachConfirm(
            ExchangeAccessModes.Viewer.Mode,
            ViewerCircleRuntime.Current.HasAnyActiveCircle(),
            ViewerCircleRuntime.Current.IsPersonalCircleResource(node.EntryId, node.DeviceId),
            node.PinProtected)
        If Not skipConfirm Then
            Dim confirm As QuestionDialog = FilePanelWindow.ExchangeAttachQuestion(node.Title)
            Dim outcome As DialogOutcome = Await _session.ShowAsync(confirm)
            If Not String.Equals(outcome.AnswerId, "yes", StringComparison.Ordinal) Then Return
        End If

        Try
            Await AttachDeviceAsync(pane, node)
        Catch ex As OperationCanceledException
        Catch ex As Exception
            AppFileLogger.LogException("FilePanel exchange attach", ex)
            SetStatus(FailureText.Describe(ex), Tone.Danger)
        End Try
    End Function

    Friend Async Function TestResourceAsync(resourceId As String) As Task
        Dim desc As ResourceDescriptor = _resources.FirstOrDefault(Function(r) String.Equals(r.Id, resourceId, StringComparison.OrdinalIgnoreCase))
        If desc Is Nothing Then Return
        If _isProbe Then
            SetStatus(Localization.T("Это место недоступно"), Tone.Warning)
            Return
        End If
        Dim place As ManagerPlace = ManagerPlace.ForResource(desc)
        PrimeCredential(place)
        Dim work As Func(Of IProgressSink, CancellationToken, Task) =
            Async Function(sink, ct)
                Dim status As ManagerStatusKind = Await Task.Run(
                    Function()
                        Dim opener = ManagerProviderOpener.Create(AddressOf LoadResourcesForOpener, AddressOf CredentialFor)
                        Dim opened As ManagerOpenResult = opener(place, ct)
                        Try
                            Return opened.Status
                        Finally
                            opened.Release()
                        End Try
                    End Function, ct)
                If status = ManagerStatusKind.Ok Then
                    MarkPlaceFailed(place.Id, False)
                    SetStatus(desc.DisplayName, Tone.Ok)
                Else
                    MarkPlaceFailed(place.Id, True)
                    Dim fakeResult As New ManagerListingResult(0, ManagerIntent.Go, ManagerLocation.AtRoot(place), status, Nothing, Nothing)
                    SetStatus(ManagerListingText.Describe(fakeResult), Tone.Warning)
                End If
            End Function
        If _session IsNot Nothing Then
            Await _session.RunInStatusAsync(Localization.T("Проверить"), work)
        Else
            Await work(Nothing, CancellationToken.None)
        End If
    End Function

    ''' <summary>Reads the device directory. A quiet read is the periodic one: no loading row, and the tree is rebuilt
    ''' only when what it draws has changed.</summary>
    Friend Async Function RefreshExchangeAsync(Optional quiet As Boolean = False) As Task
        If _isProbe Then
            NotifyRootsChanged()
            Return
        End If
        If Not ExchangeFeatures.IsEnabled() OrElse Not Preferences().FileManagerShowDevicePlaces Then
            StopExchangeTimer()
            _exchangeNodes = Array.Empty(Of ManagerExchangeNode)()
            _exchangeLoading = False
            NotifyRootsChanged()
            Return
        End If
        If _exchange Is Nothing Then
            _exchange = ExchangeSource.Invoke()
        End If
        If _exchangeBusy Then Return
        _exchangeBusy = True
        Dim drawn As String = PlacesSignature()
        If Not quiet Then
            _exchangeLoading = True
            NotifyRootsChanged()
        End If
        Try
            Dim adapter As ManagerExchangePlaces = _exchange
            Dim ct As CancellationToken = If(_session IsNot Nothing, _session.Cancel, CancellationToken.None)
            If Object.ReferenceEquals(ExchangeSource, DefaultExchangeSource) AndAlso
               ExchangeAccessModes.Viewer.Mode = RemoteControlAccessMode.Personal AndAlso
               ViewerCircleRuntime.Current.HasAnyActiveCircle() Then
                Await Task.Run(Function() ViewerCircleRuntime.Current.AutoSyncAllActiveCirclesAsync(ct), ct)
            End If
            Dim snapshot As ManagerExchangeSnapshot = Await Task.Run(Function() adapter.RefreshAsync(ct), ct)
            If _disposed Then Return
            _exchangeNodes = If(snapshot?.Nodes, DirectCast(Array.Empty(Of ManagerExchangeNode)(), IReadOnlyList(Of ManagerExchangeNode)))
            ReadPlaces()
            Dim nowTick As Long = Environment.TickCount64
            For Each pane As PaneModel In New PaneModel() {_paneA, _paneB}
                Dim place As ManagerPlace = pane.ExchangePlace
                If place Is Nothing OrElse place.ExchangeEntryId.Length = 0 Then Continue For
                Dim state As ManagerExchangeAvailability = adapter.StateOf(place)
                If state <> ManagerExchangeAvailability.Available Then
                    pane.StopForState(ExchangeStateText(state))
                ElseIf pane.NeedsHealForAvailable(nowTick) Then
                    pane.BeginHealForAvailable(nowTick)
                End If
            Next
        Catch ex As OperationCanceledException
        Catch ex As Exception
            AppFileLogger.LogException("FilePanel exchange refresh", ex)
        Finally
            _exchangeBusy = False
            _exchangeLoading = False
            If Not _disposed AndAlso (Not quiet OrElse Not String.Equals(drawn, PlacesSignature(), StringComparison.Ordinal)) Then
                NotifyRootsChanged()
            End If
        End Try
    End Function

    ''' <summary>What the places tree draws, as one text to compare.</summary>
    Private Function PlacesSignature() As String
        Return String.Join(vbLf, _localPlaces.Select(Function(p) p.Id).
            Concat(_resources.Select(Function(r) r.Id & vbTab & r.DisplayName)).
            Concat(_exchangeNodes.Select(Function(n) n.Id & vbTab & n.Title & vbTab & n.State.ToString())))
    End Function

    Private Sub StopExchangeTimer()
        _exchangeTimer?.Stop()
        _exchangeTimer = Nothing
    End Sub

    Friend Sub PrimeCredential(place As ManagerPlace)
        If place Is Nothing OrElse Not place.NeedsConnection OrElse place.ResourceId.Length = 0 OrElse _host Is Nothing Then Return
        Dim descriptor As ResourceDescriptor = _resources.FirstOrDefault(
            Function(r) String.Equals(r.Id, place.ResourceId, StringComparison.OrdinalIgnoreCase))
        If descriptor Is Nothing Then Return
        Dim password As String = Nothing
        Try
            password = _host.ManagerCredentialOf(descriptor)
        Catch ex As Exception
            AppFileLogger.LogException("FilePanel credential", ex)
        End Try
        If password Is Nothing Then
            Dim dropped As String = Nothing
            _credentialCache.TryRemove(descriptor.Id, dropped)
        Else
            _credentialCache(descriptor.Id) = password
        End If
    End Sub

    Friend Function CredentialFor(descriptor As ResourceDescriptor) As String
        Dim password As String = Nothing
        If descriptor IsNot Nothing AndAlso _credentialCache.TryGetValue(descriptor.Id, password) Then Return password
        Return Nothing
    End Function

    Friend Function LoadResourcesForOpener() As IEnumerable(Of ResourceDescriptor)
        If _isProbe Then Return _resources
        Return ResourceSource.Invoke()
    End Function

    Friend Sub ApplyProbeScene(state As String)
        _probeForceDevices = False
        _probeDevicesLoading = False
        _showTree = True
        ClearStatus()
        _paneA.ApplyProbeFilter(state)
        Select Case If(state, "")
            Case "mode-list"
                _paneA.ViewMode = FilePanelView.ListMode
                _probeThumbnailSize = 0
            Case "mode-thumbs"
                _paneA.ViewMode = FilePanelView.Thumbnails
                _probeThumbnailSize = 128
            Case "mode-thumbs-256"
                _paneA.ViewMode = FilePanelView.Thumbnails
                _probeThumbnailSize = 256
            Case Else
                _paneA.ViewMode = FilePanelView.Details
                _probeThumbnailSize = 0
        End Select
        _paneB.SetProbeMode("default")
        ArrangePanes(String.Equals(state, "two-panes", StringComparison.Ordinal))

        Select Case If(state, "default")
            Case "places-devices"
                _probeForceDevices = True
                ReadPlaces()
                _paneA.SetProbeMode("default")
            Case "places-loading"
                _probeForceDevices = True
                _probeDevicesLoading = True
                ReadPlaces()
                _paneA.SetProbeMode("default")
            Case "places-hidden"
                _showTree = False
                ReadPlaces()
                _paneA.SetProbeMode("default")
            Case "empty", "loading", "failed", "selected", "columns-all"
                ReadPlaces()
                _paneA.SetProbeMode(state)
            Case Else
                ReadPlaces()
                _paneA.SetProbeMode("default")
        End Select

        ApplyProbeOperation(state)
        RaiseEvent TreeVisibilityChanged(Me, EventArgs.Empty)
        NotifyRootsChanged()
        RaiseStateChanged()
    End Sub

    Friend Sub RaiseStateChanged()
        RaiseEvent StateChanged(Me, EventArgs.Empty)
    End Sub

    Friend Sub CloseWithResult(result As FilePanelResult)
        _session?.CloseWindow(result)
    End Sub

    Friend ReadOnly Property Session As IPageSession
        Get
            Return _session
        End Get
    End Property

    Friend ReadOnly Property ExchangeAdapter As ManagerExchangePlaces
        Get
            Return _exchange
        End Get
    End Property

    Friend Shared Function ExchangeStateText(state As ManagerExchangeAvailability) As String
        Return New ManagerExchangeNode("", "", "", ManagerExchangeNodeKind.Root, state, "", "", "", Nothing).StateText
    End Function

    Private Sub StartExchangeDiscovery()
        If Not ExchangeFeatures.IsEnabled() OrElse Not Preferences().FileManagerShowDevicePlaces Then Return
        Dim unused = RefreshExchangeAsync()
        ' A device comes, goes or is locked while the window stands open: the old panel's period.
        _exchangeTimer = New System.Windows.Threading.DispatcherTimer With {.Interval = TimeSpan.FromSeconds(3)}
        AddHandler _exchangeTimer.Tick, Sub(sender, e)
                                            Dim again = RefreshExchangeAsync(quiet:=True)
                                        End Sub
        _exchangeTimer.Start()
    End Sub

    Private Sub OnHostManagerLocationChanged(sender As Object, e As ManagerLocationChangedEventArgs)
        If _disposed Then Return
        NotifyRootsChanged()
        RaiseLegendChanged()
        For Each pane As PaneModel In New PaneModel() {_paneA, _paneB}
            If pane.IsManagerMode AndAlso pane.CurrentLocation IsNot Nothing AndAlso
               pane.CurrentLocation.IsAffectedBy(e.Location, e.IncludeDescendants) Then
                ' A run is still writing there: one read when it ends, as the old panel did.
                If _host.BatchIsRunning Then
                    pane.RereadPending = True
                Else
                    Dim unused = pane.ReReadAsync()
                End If
            End If
        Next
    End Sub

    Friend Async Function RunBackAsync(pane As PaneModel) As Task
        Await pane.GoBackAsync()
        RaiseStateChanged()
    End Function

    Friend Async Function RunForwardAsync(pane As PaneModel) As Task
        Await pane.GoForwardAsync()
        RaiseStateChanged()
    End Function

    Friend Async Function RunUpAsync(pane As PaneModel) As Task
        Await pane.GoUpAsync()
        RaiseStateChanged()
    End Function

    Friend Async Function RunRefreshAsync(pane As PaneModel) As Task
        If pane.IsManagerMode Then
            ReadPlaces()
            NotifyRootsChanged()
            If _exchangeTimer IsNot Nothing Then
                Dim unused = RefreshExchangeAsync(quiet:=True)
            End If
        End If
        Await pane.RefreshAsync()
        RaiseStateChanged()
    End Function

    Friend Async Function RunOpenAsync(pane As PaneModel, ctx As CommandContext) As Task
        If ctx Is Nothing OrElse ctx.SelectedKeys Is Nothing OrElse ctx.SelectedKeys.Count <> 1 Then Return
        Dim row As PanelFileRow = pane.ListModel.Find(ctx.SelectedKeys(0))
        If row Is Nothing Then Return
        Await pane.OpenRowAsync(row, ctx.Session)
        RaiseStateChanged()
    End Function

    Private Shared Function LoadResourcesSafe() As List(Of ResourceDescriptor)
        Try
            Return ResourceRegistry.Load()
        Catch ex As Exception
            AppFileLogger.LogException("FilePanel resource list", ex)
            Return New List(Of ResourceDescriptor)()
        End Try
    End Function

    Private Shared Function SafeLogicalDrives() As String()
        Try
            Return Environment.GetLogicalDrives()
        Catch
            Return Array.Empty(Of String)()
        End Try
    End Function

    Private Shared Function ReadDriveDisplayInfoSafe(rootPath As String) As FilePanelPlaces.LocalDriveDisplayInfo
        If String.IsNullOrWhiteSpace(rootPath) Then
            Return New FilePanelPlaces.LocalDriveDisplayInfo(DriveType.Unknown, False, "")
        End If
        Dim kind As DriveType = DriveType.Unknown
        Dim isReady As Boolean = False
        Dim label As String = ""
        Try
            Dim info As New DriveInfo(rootPath)
            Try
                kind = info.DriveType
            Catch
                kind = DriveType.Unknown
            End Try
            Try
                isReady = info.IsReady
            Catch
                isReady = False
            End Try
            If isReady Then
                Try
                    label = If(info.VolumeLabel, "").Trim()
                Catch
                    label = ""
                End Try
            End If
        Catch
            Return New FilePanelPlaces.LocalDriveDisplayInfo(kind, isReady, "")
        End Try
        Return New FilePanelPlaces.LocalDriveDisplayInfo(kind, isReady, label)
    End Function

    Private Shared Function BuildProbeExchangeNodes() As IReadOnlyList(Of ManagerExchangeNode)
        Dim lockedPlace As ManagerPlace = ManagerPlace.ForResource(New ResourceDescriptor With {
            .Id = "ex-phone-photos", .Kind = ResourceKind.Sftp, .DisplayName = "Camera",
            .Host = "127.0.0.1", .Port = 22, .RootPath = "/DCIM",
            .ExchangeEntryId = "acc-1", .ExchangeDeviceId = "dev-phone", .ExchangeResourceId = "r-dcim", .PinRequired = True})
        Return New ManagerExchangeNode() {
            New ManagerExchangeNode("acc-1", "", "Home Exchange (alex)", ManagerExchangeNodeKind.Account,
                                    ManagerExchangeAvailability.Available, "acc-1", "", "", Nothing),
            New ManagerExchangeNode("dev-phone", "acc-1", "Pixel 9", ManagerExchangeNodeKind.Device,
                                    ManagerExchangeAvailability.Available, "acc-1", "dev-phone", "", Nothing),
            New ManagerExchangeNode("root-locked", "dev-phone", "Camera", ManagerExchangeNodeKind.Root,
                                    ManagerExchangeAvailability.Locked, "acc-1", "dev-phone", "r-dcim", lockedPlace),
            New ManagerExchangeNode("dev-tablet", "acc-1", "Tablet", ManagerExchangeNodeKind.Device,
                                    ManagerExchangeAvailability.SignInRequired, "acc-1", "dev-tablet", "", Nothing)
        }
    End Function

    Friend Shared Function ToneOf(level As NotifyLevel) As Tone
        Select Case level
            Case NotifyLevel.Warning : Return Tone.Warning
            Case NotifyLevel.Error : Return Tone.Danger
            Case Else : Return Tone.Neutral
        End Select
    End Function

    Private NotInheritable Class NullDisposable
        Implements IDisposable
        Public Sub Dispose() Implements IDisposable.Dispose
        End Sub
    End Class

    Private NotInheritable Class CallbackSubscription
        Implements IDisposable
        Private ReadOnly _owner As FilePanelController
        Private _cb As Action

        Public Sub New(owner As FilePanelController, cb As Action)
            _owner = owner
            _cb = cb
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            Dim cb As Action = Interlocked.Exchange(_cb, Nothing)
            If cb Is Nothing Then Return
            SyncLock _owner._subLock
                _owner._rootSubscribers.Remove(cb)
            End SyncLock
        End Sub
    End Class

End Class

''' <summary>One pane of window <c>files</c> (slice 23-H): manages triage or file-manager listing, navigation history,
''' breadcrumbs, sorting and opening.</summary>
''' <summary>The kit calls a pane's load and the places' children off the UI thread; what they read belongs to it.</summary>
Friend NotInheritable Class FilePanelUiThread

    Private Sub New()
    End Sub

    ''' <summary>Runs the work on the dispatcher's thread; in place when there is no dispatcher or this is its thread.</summary>
    Friend Shared Function Run(Of T)(ui As System.Windows.Threading.Dispatcher, work As Func(Of Task(Of T)),
                                     cancel As CancellationToken) As Task(Of T)
        If ui Is Nothing OrElse ui.CheckAccess() Then Return work()
        Return ui.InvokeAsync(work, System.Windows.Threading.DispatcherPriority.Normal, cancel).Task.Unwrap()
    End Function

End Class

Partial Friend NotInheritable Class PaneModel

    Private ReadOnly _controller As FilePanelController
    Private ReadOnly _id As String
    Private ReadOnly _entryByIdentity As New Dictionary(Of String, ManagerEntry)(StringComparer.Ordinal)

    Private _nav As New ManagerNavigation()
    ' The thread the pane's view lives on; nothing while no view is bound.
    Private _ui As System.Windows.Threading.Dispatcher
    ' The folder of the rows last handed to the list; nothing for the viewing list.
    Private _shownFolder As String
    Private _showSort As Action(Of String, Boolean)
    ' Cancelled when the pane leaves the folder it shows or its window ends.
    Private _leave As New CancellationTokenSource()

    Private _listModel As PanelListModel
    Private _browser As ManagerBrowser
    Private _isManagerMode As Boolean
    Private _triageLoaded As Boolean
    Private _triageFolder As String = ""
    Private _triageCurrentPath As String = ""
    Private _triageIsLocalDisk As Boolean = True
    Private _retryTarget As ManagerLocation
    Private _lastFailureText As String = ""
    Private _exchangeUnavailable As Boolean
    Private _lastHealAttemptTick As Long
    Private Const HealRetryIntervalMs As Long = 15000L
    Private _freeSpaceBytes As Long?
    Private _selectedCount As Integer
    Private _probeMode As String = "default"
    Private _statusSetter As Action(Of String)
    Private _refreshListAsync As Func(Of Task)
    Private _refreshPathBar As Action
    Private _freeSpaceCts As CancellationTokenSource

    Friend Sub New(controller As FilePanelController, id As String)
        If controller Is Nothing Then Throw New ArgumentNullException(NameOf(controller))
        _controller = controller
        _id = If(id, "a")
        _listModel = New PanelListModel(StringComparer.OrdinalIgnoreCase)
    End Sub

    Friend ReadOnly Property Id As String
        Get
            Return _id
        End Get
    End Property

    Friend ReadOnly Property IsManagerMode As Boolean
        Get
            Return _isManagerMode
        End Get
    End Property

    Friend ReadOnly Property CurrentLocation As ManagerLocation
        Get
            Return _nav.Current
        End Get
    End Property

    Friend ReadOnly Property PlaceFailureText As String
        Get
            Return If(_lastFailureText, "")
        End Get
    End Property

    Friend ReadOnly Property ExchangePlace As ManagerPlace
        Get
            Return If(_nav.Current?.Place, _retryTarget?.Place)
        End Get
    End Property

    Friend ReadOnly Property ListModel As PanelListModel
        Get
            Return _listModel
        End Get
    End Property

    Friend ReadOnly Property TriageCurrentPath As String
        Get
            Return _triageCurrentPath
        End Get
    End Property

    Friend ReadOnly Property TriageIsLocalDisk As Boolean
        Get
            Return _triageIsLocalDisk
        End Get
    End Property

    Private _revealPending As Boolean
    Private _revealCurrent As Action
    Private _forgetRows As Action

    ''' <summary>A place changed during a run; it is read once when the run ends.</summary>
    Friend Property RereadPending As Boolean

    ''' <summary>reveal: select the viewer's file in a viewing list that has just arrived; forget: drop the selection and
    ''' the cursor, because the next rows are another folder's.</summary>
    Friend Sub BindReveal(reveal As Action, forget As Action)
        _revealCurrent = reveal
        _forgetRows = forget
    End Sub

    ''' <summary>The row of the viewer's file while a fresh viewing list still waits to select it; Nothing otherwise.</summary>
    Friend Function PendingRevealKey() As String
        If _isManagerMode OrElse Not _revealPending OrElse String.IsNullOrEmpty(_triageCurrentPath) Then Return Nothing
        Return _listModel.Find(_triageCurrentPath)?.Identity
    End Function

    Friend Sub RevealDone()
        _revealPending = False
    End Sub

    Friend Sub BindListRefresh(refreshAsync As Func(Of Task))
        _refreshListAsync = refreshAsync
    End Sub

    Friend Sub BindPathRefresh(refreshPath As Action)
        _refreshPathBar = refreshPath
    End Sub

    Friend Sub BindStatus(setter As Action(Of String))
        _ui = System.Windows.Threading.Dispatcher.FromThread(Thread.CurrentThread)
        _statusSetter = setter
        UpdateStatusText(_selectedCount)
    End Sub

    Friend Sub SetProbeMode(mode As String)
        _probeMode = If(mode, "default")
        If String.Equals(_probeMode, "failed", StringComparison.Ordinal) Then
            Dim fake As New ManagerListingResult(0, ManagerIntent.Go, Nothing, ManagerStatusKind.Disconnected, Nothing, Nothing)
            _lastFailureText = ManagerListingText.Describe(fake)
        Else
            _lastFailureText = ""
        End If
    End Sub

    Friend Function CanGoBack() As Boolean
        Return _isManagerMode AndAlso _nav.CanBack
    End Function

    Friend Function CanGoForward() As Boolean
        Return _isManagerMode AndAlso _nav.CanForward
    End Function

    Friend Function CanGoUp() As Boolean
        Return _isManagerMode AndAlso _nav.CanGoUp
    End Function

    Friend Function CanRefresh() As Boolean
        If _isManagerMode Then Return _nav.Current IsNot Nothing OrElse _retryTarget IsNot Nothing
        Return True
    End Function

    ''' <summary>Whether the caller may read the pane's and the viewer's state.</summary>
    Friend ReadOnly Property OnUiThread As Boolean
        Get
            Return _ui Is Nothing OrElse _ui.CheckAccess()
        End Get
    End Property

    ''' <summary>The kit calls this off the UI thread. The viewer's snapshot, the pane's rows and its status line belong
    ''' to the thread the pane's view lives on, so the read runs there.</summary>
    Friend Function LoadAsync(ct As CancellationToken) As Task(Of IReadOnlyList(Of PanelFileRow))
        Return FilePanelUiThread.Run(_ui, Function() ReadRowsAsync(ct), ct)
    End Function

    ''' <summary>A copy: the kit walks it off the UI thread while the model may change.</summary>
    Private Function ShownRows() As IReadOnlyList(Of PanelFileRow)
        _shownFolder = If(_isManagerMode, If(_nav.Current?.DirectoryPath, ""),
                          If(Not _triageIsLocalDisk AndAlso _triageFolder.Length > 0, _triageFolder, Nothing))
        Return VisibleRows().ToList()
    End Function

    Private Async Function ReadRowsAsync(ct As CancellationToken) As Task(Of IReadOnlyList(Of PanelFileRow))
        If _controller.IsProbe Then
            If String.Equals(_probeMode, "empty", StringComparison.Ordinal) Then
                _listModel.Load(Array.Empty(Of PanelFileRow)())
                UpdateStatusText(0)
                Return _listModel.Display
            End If
            If String.Equals(_probeMode, "loading", StringComparison.Ordinal) Then
                Dim tcs As New TaskCompletionSource(Of IReadOnlyList(Of PanelFileRow))(TaskCreationOptions.RunContinuationsAsynchronously)
                Using ct.Register(Sub() tcs.TrySetCanceled(ct))
                    Return Await tcs.Task
                End Using
            End If
            If String.Equals(_probeMode, "failed", StringComparison.Ordinal) Then
                Dim fake As New ManagerListingResult(0, ManagerIntent.Go, Nothing, ManagerStatusKind.Disconnected, Nothing, Nothing)
                Throw New InvalidOperationException(ManagerListingText.Describe(fake))
            End If
        End If

        If _isManagerMode Then
            UpdateStatusText(_selectedCount)
            Return ShownRows()
        End If

        If Not _triageLoaded Then
            LoadTriageSnapshot()
            _revealPending = True
        End If
        UpdateStatusText(_selectedCount)
        Return ShownRows()
    End Function

    ''' <summary>The kit asks this for every comparison of a sort: it only answers.</summary>
    Friend Function Comparer(columnId As String, descending As Boolean) As IComparer(Of PanelFileRow)
        Return New PanelRowSortComparer(ColumnOf(columnId), descending)
    End Function

    ''' <summary>The user chose a column in the header: the model takes the order and a place keeps it.</summary>
    Friend Sub ChooseSort(columnId As String, descending As Boolean)
        Dim column As PanelSortColumn = ColumnOf(columnId)
        _listModel.SetSort(column, descending)
        If Not _isManagerMode OrElse _nav.Current?.Place Is Nothing Then Return
        Dim prefs As ModernViewerPreferences = _controller.Preferences()
        If Not prefs.FileManagerRememberSort Then Return
        prefs.SetPlaceSort(_nav.Current.Place.Id, column, descending)
        _controller.SavePreferences()
    End Sub

    ''' <summary>How the pane's list is told an order the pane sets: (column id or nothing, descending).</summary>
    Friend Sub BindSort(show As Action(Of String, Boolean))
        _showSort = show
        If _isManagerMode AndAlso _listModel.SortColumn <> PanelSortColumn.None Then ShowModelSort()
    End Sub

    Private Sub ShowModelSort()
        Dim id As String = Nothing
        Select Case _listModel.SortColumn
            Case PanelSortColumn.Name : id = "col.name"
            Case PanelSortColumn.Kind : id = "col.kind"
            Case PanelSortColumn.Size : id = "col.size"
            Case PanelSortColumn.Modified : id = "col.modified"
        End Select
        _showSort?.Invoke(id, _listModel.SortDescending)
    End Sub

    Private Sub LeaveFolder()
        Dim left As CancellationTokenSource = _leave
        _leave = New CancellationTokenSource()
        left.Cancel()
    End Sub

    Friend Function EmptyState() As EmptyState
        If Not String.IsNullOrEmpty(_lastFailureText) Then
            Dim retryCmd As New KitCommand("cmd.retry_place", Localization.T("Повторить"),
                                           Function(c) RefreshAsync()) With {.Glyph = "action.refresh"}
            Return New EmptyState(_lastFailureText) With {.Command = retryCmd, .Glyph = "system.network-off"}
        End If
        Dim filtered As EmptyState = FilterEmptyState()
        If filtered IsNot Nothing Then Return filtered
        If _isManagerMode Then
            Return New EmptyState(Localization.T("Папка пуста")) With {.Glyph = "content.folder"}
        End If
        Return New EmptyState(Localization.T("Список просмотра пуст")) With {.Glyph = "view.grid"}
    End Function

    Friend Function GlyphOf(row As PanelFileRow) As String
        If row Is Nothing Then Return "content.document"
        If row.IsDirectory Then Return "content.folder"
        Select Case row.Kind
            Case MediaKind.Image : Return "content.image"
            Case MediaKind.Video : Return "content.video"
            Case MediaKind.Audio : Return "content.audio"
            Case MediaKind.Document : Return "content.document"
            Case Else : Return "content.document"
        End Select
    End Function

    Friend Function SortKey(column As PanelSortColumn, row As PanelFileRow) As IComparable
        If row Is Nothing Then Return ""
        Select Case column
            Case PanelSortColumn.Name : Return row.Name
            Case PanelSortColumn.Kind : Return CInt(row.Kind)
            Case PanelSortColumn.Size : Return row.SizeBytes
            Case PanelSortColumn.Modified : Return row.Modified
            Case Else : Return row.Name
        End Select
    End Function

    Friend Function ExtensionOf(row As PanelFileRow) As String
        If row Is Nothing OrElse row.IsDirectory Then Return ""
        Try
            Return Path.GetExtension(row.Name)
        Catch
            Return ""
        End Try
    End Function

    Friend Function FolderOf(row As PanelFileRow) As String
        If row Is Nothing Then Return ""
        ' The kit asks off the UI thread: only what the load left behind is read here.
        Dim shown As String = _shownFolder
        If shown IsNot Nothing Then Return shown
        Try
            Return If(Path.GetDirectoryName(row.Path), "")
        Catch
            Return ""
        End Try
    End Function

    Friend Function Crumbs() As PathCrumb()
        If Not _isManagerMode OrElse _nav.Current Is Nothing Then
            Return New PathCrumb() {
                New PathCrumb("", Localization.T("Список просмотра")) With {.Glyph = "view.grid"}
            }
        End If

        Dim loc As ManagerLocation = _nav.Current
        Dim result As New List(Of PathCrumb)()
        If loc.Place.Kind = ResourceKind.Sftp Then
            Dim rootNorm As String = loc.Place.RootPath.TrimEnd("/"c)
            If rootNorm.Length = 0 Then rootNorm = "/"
            result.Add(New PathCrumb(AddressTextFor(loc.Place, rootNorm), loc.Place.Title) With {.Glyph = "source.resource"})
            Dim rel As String = loc.DirectoryPath.TrimEnd("/"c)
            If rel.Length > rootNorm.Length AndAlso rel.StartsWith(rootNorm, StringComparison.Ordinal) Then
                Dim suffix As String = rel.Substring(rootNorm.Length).Trim("/"c)
                Dim built As String = If(rootNorm = "/", "", rootNorm)
                For Each seg As String In suffix.Split("/"c, StringSplitOptions.RemoveEmptyEntries)
                    built &= "/" & seg
                    result.Add(New PathCrumb(AddressTextFor(loc.Place, built), seg))
                Next
            End If
            Return result.ToArray()
        End If

        Dim rootLocal As String = loc.Place.RootPath.TrimEnd("\"c)
        Dim rootPath As String = If(rootLocal.EndsWith(":"c), rootLocal & "\", rootLocal)
        result.Add(New PathCrumb(rootPath, loc.Place.Title) With {.Glyph = "content.disk-container"})
        Dim curTrim As String = loc.DirectoryPath.TrimEnd("\"c)
        If curTrim.Length > rootLocal.Length AndAlso curTrim.StartsWith(rootLocal, StringComparison.OrdinalIgnoreCase) Then
            Dim suffix As String = curTrim.Substring(rootLocal.Length).Trim("\"c)
            Dim built As String = rootLocal
            For Each seg As String In suffix.Split("\"c, StringSplitOptions.RemoveEmptyEntries)
                built &= "\" & seg
                result.Add(New PathCrumb(built, seg))
            Next
        End If
        Return result.ToArray()
    End Function

    Friend Function AddressText() As String
        If Not _isManagerMode OrElse _nav.Current Is Nothing Then
            Return _triageFolder
        End If
        Return AddressTextFor(_nav.Current.Place, _nav.Current.DirectoryPath)
    End Function

    Friend Async Function GoAsync(typed As String) As Task(Of String)
        If String.IsNullOrWhiteSpace(typed) Then
            Await ReturnToTriageAsync()
            Return Nothing
        End If
        If _controller.IsProbe Then Return Nothing
        _controller.ReadPlaces()
        Dim resolved As ManagerAddressResult = ManagerAddress.Resolve(typed.Trim(), _controller.Resources)
        Select Case resolved.Kind
            Case ManagerAddressKind.Ok
                Await NavigateAsync(ManagerIntent.Go, resolved.Location)
                Return Nothing
            Case ManagerAddressKind.UnknownResource
                Return Localization.T("Такого ресурса нет в списке - добавьте его в настройках")
            Case ManagerAddressKind.AmbiguousResource
                Return Localization.T("Выберите место в списке слева")
            Case Else
                Return Localization.T("Адрес не распознан")
        End Select
    End Function

    Friend Function SiblingsAsync(crumbPath As String, ct As CancellationToken) As Task(Of PathCrumb())
        If _controller.IsProbe OrElse String.IsNullOrWhiteSpace(crumbPath) OrElse Not _isManagerMode Then
            Return Task.FromResult(Array.Empty(Of PathCrumb)())
        End If
        If _nav.Current Is Nothing OrElse _nav.Current.Place.NeedsConnection Then
            Return Task.FromResult(Array.Empty(Of PathCrumb)())
        End If
        Return Task.Run(Function() EnumerateSubdirCrumbs(crumbPath, ct), ct)
    End Function

    Friend Async Function ReturnToTriageAsync() As Task
        Dim wasPlace As Boolean = _isManagerMode
        If wasPlace AndAlso _controller.RefusedByBatch() Then Return
        _browser?.Cancel()
        CancelFreeSpace()
        LeaveFolder()
        _isManagerMode = False
        ' The next entry into a place starts with no folder and no history.
        _nav = New ManagerNavigation()
        _retryTarget = Nothing
        _lastFailureText = ""
        _exchangeUnavailable = False
        _lastHealAttemptTick = 0
        _freeSpaceBytes = Nothing
        _entryByIdentity.Clear()
        _listModel = New PanelListModel(StringComparer.OrdinalIgnoreCase)
        ' The viewing list comes back in the viewer's order.
        If wasPlace Then ShowModelSort()
        _triageLoaded = False
        LoadTriageSnapshot()
        If wasPlace Then
            _forgetRows?.Invoke()
            _revealPending = True
        End If
        _refreshPathBar?.Invoke()
        If _refreshListAsync IsNot Nothing Then Await _refreshListAsync.Invoke()
        UpdateStatusText(0)
        _syncSelection?.Invoke()
        _revealCurrent?.Invoke()
        _controller.ClearLastReport()
        _controller.ClearStatus()
        _controller.RaiseStateChanged()
    End Function

    Friend Async Function NavigateAsync(intent As ManagerIntent, target As ManagerLocation,
                                        Optional quiet As Boolean = False) As Task
        If target Is Nothing OrElse _controller.IsProbe Then Return
        If Not _isManagerMode AndAlso _controller.RefusedByBatch() Then Return
        EnsureBrowser()
        If Not _isManagerMode Then ReadStoredViewMode()
        _isManagerMode = True
        _retryTarget = target
        Dim priorFailureText As String = _lastFailureText
        If Not quiet Then
            _lastFailureText = ""
            _controller.ClearLastReport()
        End If
        _controller.PrimeCredential(target.Place)
        If Not quiet Then
            _controller.SetStatus(ManagerListingText.ReadingStatus(target), Tone.Neutral)
        End If

        Dim result As ManagerListingResult = Await _browser.Begin(intent, target)
        If _browser Is Nothing OrElse Not _browser.IsCurrent(result.Generation) Then Return

        Dim previous As ManagerLocation = _nav.Current
        Dim applied As ManagerApply = _nav.Apply(result)
        If applied = ManagerApply.Kept Then
            If Not result.IsListed Then
                Dim said As String = ManagerListingText.Describe(result)
                _lastFailureText = said
                If target.Place.ExchangeEntryId.Length > 0 Then _exchangeUnavailable = True
                _controller.MarkPlaceFailed(target.Place.Id, True)
                If Not _controller.HasUncleanReport Then
                    _controller.SetStatus(said, Tone.Warning)
                End If
                UpdateStatusText(_selectedCount)
                If _nav.Current Is Nothing AndAlso _refreshListAsync IsNot Nothing Then
                    _listModel.Load(Array.Empty(Of PanelFileRow)())
                    Await _refreshListAsync.Invoke()
                End If
            End If
            _controller.RaiseStateChanged()
            Return
        End If

        _exchangeUnavailable = False
        _lastHealAttemptTick = 0
        _lastFailureText = ""
        _controller.MarkPlaceFailed(target.Place.Id, False)
        Dim prefs As ModernViewerPreferences = _controller.Preferences()
        If previous Is Nothing OrElse Not previous.SameAs(_nav.Current) Then
            LeaveFolder()
            HiddenOverride = Nothing
            ContentOverride = Nothing
            ' Nothing carries into another folder: a cursor left behind would pick a row nobody chose.
            _forgetRows?.Invoke()
        End If
        _unfiltered = result.Entries
        Dim column As PanelSortColumn = _listModel.SortColumn
        Dim descending As Boolean = _listModel.SortDescending
        ' Entering from the viewing list starts by name; with remembered sorts every folder move asks the place.
        Dim restore As Boolean = applied = ManagerApply.Moved AndAlso (previous Is Nothing OrElse prefs.FileManagerRememberSort)
        If restore Then
            column = PanelSortColumn.Name
            descending = False
            ' Leaves name ascending when the place has no order of its own.
            If _nav.Current?.Place IsNot Nothing Then prefs.GetPlaceSort(_nav.Current.Place.Id, column, descending)
        End If
        _listModel = New PanelListModel(StringComparer.Ordinal)
        _listModel.SetSort(column, descending)
        If restore Then ShowModelSort()
        ShowEntries()
        _browser.KeepOnly(_nav.Current.Place.Id)

        If result.IsTruncated Then
            If Not _controller.HasUncleanReport Then
                _controller.SetStatus(ManagerListingText.Describe(result), Tone.Warning)
            End If
        ElseIf Not quiet Then
            _controller.ClearStatus()
        ElseIf priorFailureText.Length > 0 AndAlso String.Equals(_controller.OverrideText, priorFailureText, StringComparison.Ordinal) Then
            _controller.ClearStatus()
        End If

        _refreshPathBar?.Invoke()
        If _refreshListAsync IsNot Nothing Then Await _refreshListAsync.Invoke()
        UpdateStatusText(0)
        _syncSelection?.Invoke()
        BeginFreeSpaceRead(_nav.Current.Place)
        _controller.RaiseStateChanged()
    End Function

    Friend Async Function GoBackAsync() As Task
        If Not CanGoBack() Then Return
        Dim target As ManagerLocation = _nav.PeekBack()
        If target IsNot Nothing Then Await NavigateAsync(ManagerIntent.Back, target)
    End Function

    Friend Async Function GoForwardAsync() As Task
        If Not CanGoForward() Then Return
        Dim target As ManagerLocation = _nav.PeekForward()
        If target IsNot Nothing Then Await NavigateAsync(ManagerIntent.Forward, target)
    End Function

    Friend Async Function GoUpAsync() As Task
        If Not CanGoUp() Then Return
        Dim target As ManagerLocation = _nav.ParentTarget()
        If target IsNot Nothing Then Await NavigateAsync(ManagerIntent.Up, target)
    End Function

    Friend Async Function RefreshAsync(Optional quiet As Boolean = False) As Task
        If _isManagerMode Then
            If _nav.Current IsNot Nothing Then
                Await NavigateAsync(ManagerIntent.Refresh, _nav.Current, quiet)
            ElseIf _retryTarget IsNot Nothing Then
                Await NavigateAsync(ManagerIntent.Start, _retryTarget, quiet)
            End If
            Return
        End If
        _triageLoaded = False
        LoadTriageSnapshot()
        _refreshPathBar?.Invoke()
        If _refreshListAsync IsNot Nothing Then Await _refreshListAsync.Invoke()
        UpdateStatusText(0)
        _syncSelection?.Invoke()
    End Function

    ''' <summary>Takes files that left the viewer's folder off the triage list; a place reads its own folder.</summary>
    Friend Async Function DropRowsAsync(gone As IEnumerable(Of String)) As Task
        If _isManagerMode OrElse Not _triageLoaded Then Return
        If _listModel.RemovePaths(gone) = 0 Then Return
        If _refreshListAsync IsNot Nothing Then Await _refreshListAsync.Invoke()
        UpdateStatusText(_selectedCount)
        _syncSelection?.Invoke()
    End Function

    ''' <summary>Reads the source again and counts the selection that survived.</summary>
    Friend Function ReReadAsync() As Task
        Return RefreshAsync(quiet:=True)
    End Function

    ''' <summary>The pane's device is not available any more: its listing stops and the window says why.</summary>
    Friend Sub StopForState(said As String)
        _browser?.Cancel()
        _exchangeUnavailable = True
        _lastHealAttemptTick = 0
        Dim place As ManagerPlace = ExchangePlace
        If place IsNot Nothing Then _controller.MarkPlaceFailed(place.Id, True)
        Dim text As String = If(said, "")
        Dim changed As Boolean = Not String.Equals(_lastFailureText, text, StringComparison.Ordinal)
        _lastFailureText = text
        If Not _controller.HasUncleanReport Then
            _controller.SetStatus(said, Tone.Warning)
        End If
        If changed Then
            UpdateStatusText(_selectedCount)
            _controller.RaiseStateChanged()
        End If
    End Sub

    Friend Function NeedsHealForAvailable(nowTickMs As Long) As Boolean
        If Not _isManagerMode OrElse _controller.IsProbe Then Return False
        Dim place As ManagerPlace = ExchangePlace
        If place Is Nothing OrElse place.ExchangeEntryId.Length = 0 Then Return False
        Dim broken As Boolean = _exchangeUnavailable OrElse _lastFailureText.Length > 0 OrElse
            _controller.IsPlaceFailed(place.Id) OrElse
            (_nav.Current IsNot Nothing AndAlso (_browser Is Nothing OrElse _browser.KnownCapabilities(place) Is Nothing))
        If Not broken Then Return False
        If _lastHealAttemptTick > 0 AndAlso (nowTickMs - _lastHealAttemptTick) < HealRetryIntervalMs Then Return False
        Return True
    End Function

    Friend Sub BeginHealForAvailable(nowTickMs As Long)
        If IsListingBusy Then Return
        If _controller.IsBatchBusy Then
            RereadPending = True
            Return
        End If
        _lastHealAttemptTick = nowTickMs
        Dim unused = ReReadAsync()
    End Sub

    Friend Sub CancelActiveListing()
        If _browser Is Nothing OrElse Not _browser.IsBusy Then Return
        _browser.Cancel()
        _controller.SetStatus(Localization.T("Чтение папки отменено"), Tone.Warning)
        ' A first listing that never arrived: the viewing list's rows are no rows of a place.
        If _isManagerMode AndAlso _nav.Current Is Nothing Then
            _lastFailureText = Localization.T("Чтение папки отменено")
            _listModel.Load(Array.Empty(Of PanelFileRow)())
            If _refreshListAsync IsNot Nothing Then
                Dim unused = _refreshListAsync.Invoke()
            End If
        End If
    End Sub

    Friend ReadOnly Property IsListingBusy As Boolean
        Get
            Return _browser IsNot Nothing AndAlso _browser.IsBusy
        End Get
    End Property

    ''' <summary>A file that may not be started can still be shown where it lies.</summary>
    Private Shared Function RevealBlockedCommand(localPath As String) As KitCommand
        Return New KitCommand("files.blocked_reveal", Localization.T("Показать в проводнике"),
            Function(context)
                ManagerShellOpen.RevealInExplorer(localPath)
                Return Task.CompletedTask
            End Function)
    End Function

    Friend Async Function OpenRowAsync(row As PanelFileRow, session As IPageSession) As Task
        If row Is Nothing Then Return
        If Not _isManagerMode Then
            If _controller.RefusedByBatch() Then Return
            _controller.CloseWithResult(New FilePanelResult With {.TriagePath = row.Path})
            Return
        End If

        Dim entry As ManagerEntry = Nothing
        If Not _entryByIdentity.TryGetValue(row.Identity, entry) OrElse _nav.Current Is Nothing Then Return

        Dim prefs As ModernViewerPreferences = _controller.Preferences()
        Dim isLocal As Boolean = Not _nav.Current.Place.NeedsConnection
        Dim decision As ManagerOpenDecision = ManagerOpenPolicy.Evaluate(entry, prefs.FileManagerNonMediaOpenAction)

        Select Case decision.Kind
            Case ManagerOpenKind.Navigate
                If entry.CanEnter Then
                    Await NavigateAsync(ManagerIntent.Go, _nav.Current.WithDirectory(entry.ProviderPath))
                End If
            Case ManagerOpenKind.ViewerHandoff
                If _controller.RefusedByBatch() Then Return
                _controller.CloseWithResult(New FilePanelResult With {
                    .ManagerChoice = New ManagerActivationResult(_nav.Current, entry)
                })
            Case ManagerOpenKind.Blocked
                _controller.SetStatus(Localization.TF("Запуск файлов с расширением {0} заблокирован из соображений безопасности.", decision.BlockedExtension), Tone.Warning,
                                      If(decision.CanRevealInExplorer, RevealBlockedCommand(entry.ProviderPath), Nothing))
            Case ManagerOpenKind.ExternalOpen
                Dim usePicker As Boolean = decision.UsePicker OrElse String.Equals(prefs.FileManagerNonMediaOpenAction, "openWith", StringComparison.OrdinalIgnoreCase)
                Dim ownerHandle As IntPtr = If(session IsNot Nothing, session.OwnerHandle, IntPtr.Zero)
                If isLocal Then
                    ManagerShellOpen.OpenFile(ownerHandle, entry.ProviderPath, usePicker)
                Else
                    Await OpenRemoteExternalFileAsync(entry, usePicker, ownerHandle)
                End If
            Case ManagerOpenKind.Refused
                _controller.SetStatus(decision.Reason, Tone.Warning)
        End Select
    End Function

    Friend Sub UpdateStatusText(selectedCount As Integer)
        _selectedCount = selectedCount
        _statusSetter?.Invoke(CurrentStatusSummary())
        _controller.PaneCountsChanged(Me)
    End Sub

    ''' <summary>Repaints this pane's footer without notifying the window status band.</summary>
    Friend Sub RefreshStatusLine()
        _statusSetter?.Invoke(CurrentStatusSummary())
    End Sub

    Friend ReadOnly Property SelectedCount As Integer
        Get
            Return _selectedCount
        End Get
    End Property

    Friend ReadOnly Property FreeSpaceBytes As Long?
        Get
            Return _freeSpaceBytes
        End Get
    End Property

    Friend Function CurrentStatusSummary() As String
        Return FilePanelStatus.Pane(Me)
    End Function

    Friend Sub EndSession()
        CancelFreeSpace()
        LeaveFolder()
        _browser?.Cancel()
        Try
            _browser?.Dispose()
        Catch
        End Try
        _browser = Nothing
        ' The next opening starts unsorted, as the old panel did: neither a place's order nor one chosen in the
        ' viewing list is carried into it.
        If OnUiThread Then _showSort?.Invoke(Nothing, False)
        _isManagerMode = False
        _entryByIdentity.Clear()
    End Sub

    Private Sub LoadTriageSnapshot()
        _triageLoaded = True
        Dim snap As PanelListSnapshot = If(_controller.Host?.SnapshotFileList(), New PanelListSnapshot())
        _triageFolder = If(snap.Folder, "")
        _triageCurrentPath = If(snap.CurrentPath, "")
        _triageIsLocalDisk = snap.IsLocalDisk
        _listModel.Load(snap.Rows)
        Dim unused = FillMissingMetadataAsync()
    End Sub

    ' The most files one reading of the viewing list asks the file system about, as in the old panel.
    Private Const MetadataFillLimit As Integer = 2000

    ''' <summary>A file the viewer's scan never saw (opened by name, or put back by an undo) has no size or date: they
    ''' are read once, off this thread, and the list shows them when they arrive.</summary>
    Private Async Function FillMissingMetadataAsync() As Task
        If _controller.IsProbe Then Return
        Dim model As PanelListModel = _listModel
        Dim missing As List(Of PanelFileRow) = model.MissingMetadata(MetadataFillLimit)
        If missing.Count = 0 Then Return
        Dim left As CancellationToken = _leave.Token
        Dim paths As String() = missing.Select(Function(row) row.Path).ToArray()
        Dim facts As FileInfo() = Await Task.Run(Function() ReadFileFacts(paths, left))
        ' The pane went elsewhere meanwhile: these rows are not shown any more.
        If left.IsCancellationRequested OrElse Not Object.ReferenceEquals(model, _listModel) Then Return
        Dim found As Integer = 0
        For i As Integer = 0 To missing.Count - 1
            If facts(i) Is Nothing Then Continue For
            missing(i).SizeBytes = facts(i).Length
            missing(i).Modified = facts(i).LastWriteTime
            found += 1
        Next
        If found = 0 Then Return
        If model.SortColumn = PanelSortColumn.Size OrElse model.SortColumn = PanelSortColumn.Modified Then
            model.SetSort(model.SortColumn, model.SortDescending)
        End If
        If _refreshListAsync IsNot Nothing Then Await _refreshListAsync.Invoke()
        _syncSelection?.Invoke()
        _revealCurrent?.Invoke()
    End Function

    ''' <summary>One entry per path; Nothing where there is no such file or it cannot be read. The length is taken
    ''' here, so that reading it later asks the disk nothing.</summary>
    Private Shared Function ReadFileFacts(paths As String(), left As CancellationToken) As FileInfo()
        Dim facts(paths.Length - 1) As FileInfo
        For i As Integer = 0 To paths.Length - 1
            If left.IsCancellationRequested Then Exit For
            Try
                Dim info As New FileInfo(paths(i))
                If info.Exists Then facts(i) = info
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse
                                       TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException OrElse
                                       TypeOf ex Is System.Security.SecurityException
            End Try
        Next
        Return facts
    End Function

    Private Sub EnsureBrowser()
        If _browser IsNot Nothing Then Return
        Dim opener = If(_controller.PlaceOpener,
                        ManagerProviderOpener.Create(AddressOf _controller.LoadResourcesForOpener, AddressOf _controller.CredentialFor))
        _browser = New ManagerBrowser(opener, Sub(ex) AppFileLogger.LogException("FilePanel listing", ex))
    End Sub

    Private Async Function OpenRemoteExternalFileAsync(entry As ManagerEntry, usePicker As Boolean, ownerHandle As IntPtr) As Task
        If _browser Is Nothing OrElse _nav.Current Is Nothing Then Return
        Dim prefs As ModernViewerPreferences = _controller.Preferences()
        If Not ManagerExternalCache.IsWithinBudget(entry.SizeBytes, prefs.RemoteCacheMaxMb) Then
            _controller.SetStatus(Localization.T("Размер файла превышает лимит кэша."), Tone.Warning)
            Return
        End If
        ManagerExternalCache.PruneUnleased(prefs.RemoteCacheMaxMb)
        Dim targetPath As String = ManagerExternalCache.PrepareLeasePath(_nav.Current.Place.ResourceId, entry.ProviderPath, entry.Name)
        _controller.SetStatus(Localization.TF("Загрузка: {0}...", entry.Name), Tone.Neutral)
        Dim location As ManagerLocation = _nav.Current
        Dim left As CancellationToken = _leave.Token
        Try
            _controller.PrimeCredential(location.Place)
            Using lease As ManagerEndpointLease = Await ManagerEndpointCapture.CaptureAsync(location.Place, _browser, AddressOf _controller.LoadResourcesForOpener, _controller.ExchangeAdapter)
                Dim provider As IFileSystemProvider = lease.Provider
                Await Task.Run(Sub()
                                   Dim caps As ProviderCapabilities = lease.Capabilities
                                   If Not ResourceRefusalPolicy.IsAllowed(caps, ResourceVerb.Copy) Then Throw ManagerCommandPlanner.Failure(entry.ProviderPath, ManagerFailure.Permission)
                                   ResourceTransfer.DownloadVerified(provider, entry.ProviderPath, targetPath, True, Nothing, left)
                               End Sub)
            End Using
            ' The window was closed or the pane went elsewhere: no program starts unasked.
            If left.IsCancellationRequested Then Return
            If FileExistsSafe(targetPath) Then
                ManagerExternalCache.RetainLease(targetPath)
                _controller.SetStatus(ManagerExternalCache.RemoteNoticeText(), Tone.Neutral)
                ManagerShellOpen.OpenFile(ownerHandle, targetPath, usePicker)
            End If
        Catch ex As Exception
            If left.IsCancellationRequested Then Return
            AppFileLogger.LogException("FilePanel OpenRemoteExternalFile", ex)
            _controller.SetStatus(FailureText.Describe(ex), Tone.Danger)
        End Try
    End Function

    Private Sub BeginFreeSpaceRead(place As ManagerPlace)
        CancelFreeSpace()
        _freeSpaceBytes = Nothing
        If _controller.IsProbe OrElse place Is Nothing OrElse place.NeedsConnection OrElse place.Kind <> ResourceKind.Local Then Return
        _freeSpaceCts = New CancellationTokenSource()
        Dim ct As CancellationToken = _freeSpaceCts.Token
        Dim unused = ReadFreeSpaceCoreAsync(place, ct)
    End Sub

    Private Async Function ReadFreeSpaceCoreAsync(place As ManagerPlace, ct As CancellationToken) As Task
        Dim freeBytes As Long? = Await PlaceFreeSpace.ReadAsync(place, ct)
        If ct.IsCancellationRequested Then Return
        _freeSpaceBytes = freeBytes
        UpdateStatusText(_selectedCount)
    End Function

    Private Sub CancelFreeSpace()
        If _freeSpaceCts Is Nothing Then Return
        Try
            _freeSpaceCts.Cancel()
            _freeSpaceCts.Dispose()
        Catch
        End Try
        _freeSpaceCts = Nothing
    End Sub

    Private Function AddressTextFor(place As ManagerPlace, directoryPath As String) As String
        If place Is Nothing Then Return If(directoryPath, "")
        If place.Kind = ResourceKind.Sftp Then
            Dim descriptor As ResourceDescriptor = _controller.Resources.FirstOrDefault(
                Function(r) String.Equals(r.Id, place.ResourceId, StringComparison.OrdinalIgnoreCase))
            If descriptor IsNot Nothing Then Return ResourceLocator.Build(descriptor, directoryPath)
        End If
        Return If(directoryPath, "")
    End Function

    Private Shared Function ColumnOf(columnId As String) As PanelSortColumn
        Select Case If(columnId, "")
            Case "col.name" : Return PanelSortColumn.Name
            Case "col.kind" : Return PanelSortColumn.Kind
            Case "col.size" : Return PanelSortColumn.Size
            Case "col.modified" : Return PanelSortColumn.Modified
            Case Else : Return PanelSortColumn.None
        End Select
    End Function

    Private Shared Function FileExistsSafe(path As String) As Boolean
        Try
            Return File.Exists(path)
        Catch
            Return False
        End Try
    End Function

    Private Shared Function EnumerateSubdirCrumbs(parentPath As String, ct As CancellationToken) As PathCrumb()
        Dim items As New List(Of PathCrumb)()
        Try
            For Each dir As String In Directory.EnumerateDirectories(parentPath)
                If ct.IsCancellationRequested Then Exit For
                Dim name As String = Path.GetFileName(dir.TrimEnd("\"c, "/"c))
                If Not String.IsNullOrEmpty(name) Then
                    items.Add(New PathCrumb(dir, name) With {.Glyph = "content.folder"})
                End If
                If items.Count >= 100 Then Exit For
            Next
        Catch
        End Try
        items.Sort(Function(a, b) NaturalNameComparer.Instance.Compare(a.Caption, b.Caption))
        Return items.ToArray()
    End Function

    Private NotInheritable Class PanelRowSortComparer
        Implements IComparer(Of PanelFileRow)

        Private ReadOnly _column As PanelSortColumn
        Private ReadOnly _descending As Boolean

        Public Sub New(column As PanelSortColumn, descending As Boolean)
            _column = column
            _descending = descending
        End Sub

        Public Function Compare(x As PanelFileRow, y As PanelFileRow) As Integer Implements IComparer(Of PanelFileRow).Compare
            If Object.ReferenceEquals(x, y) Then Return 0
            If x Is Nothing Then Return -1
            If y Is Nothing Then Return 1
            If x.IsDirectory <> y.IsDirectory Then Return If(x.IsDirectory, -1, 1)
            Dim effCol As PanelSortColumn = If(x.IsDirectory AndAlso _column = PanelSortColumn.Size, PanelSortColumn.Name, _column)
            Dim cmp As Integer
            Select Case effCol
                Case PanelSortColumn.Name
                    cmp = NaturalNameComparer.Instance.Compare(x.Name, y.Name)
                Case PanelSortColumn.Kind
                    cmp = CInt(x.Kind).CompareTo(CInt(y.Kind))
                    If cmp = 0 Then cmp = NaturalNameComparer.Instance.Compare(x.Name, y.Name)
                Case PanelSortColumn.Size
                    cmp = x.SizeBytes.CompareTo(y.SizeBytes)
                Case PanelSortColumn.Modified
                    cmp = x.Modified.CompareTo(y.Modified)
                Case Else
                    cmp = 0
            End Select
            Return If(_descending, -cmp, cmp)
        End Function
    End Class

End Class
#End If
