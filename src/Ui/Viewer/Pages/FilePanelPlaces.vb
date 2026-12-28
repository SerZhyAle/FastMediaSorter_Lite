#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>Declaration of the places tree <c>files.places</c> (slice 23-I, structure 3.2-3.5).</summary>
Friend NotInheritable Class FilePanelPlaces

    Friend Const TreeId As String = "files.places"
    Friend Const TriageNodeId As String = "place.triage"
    Friend Const LocalSectionId As String = "place.section.local"
    Friend Const NetworkSectionId As String = "place.section.network"
    Friend Const DevicesSectionId As String = "place.section.devices"
    Friend Const DriveNodePrefix As String = "place.drive."
    Friend Const FolderNodePrefix As String = "place.folder."
    Friend Const ResourceNodePrefix As String = "place.resource."
    Friend Const DeviceNodePrefix As String = "place.device."
    Friend Const DevicesLoadingNodeId As String = "place.devices.loading"

    Private Sub New()
    End Sub

    Friend Shared Function Tree(ctx As ViewerPageContext) As TreeSpec
        If ctx Is Nothing Then Throw New ArgumentNullException(NameOf(ctx))
        Dim panel As FilePanelController = ctx.Panel
        ' The kit asks for children off the UI thread; the panel's places and the viewer's preferences belong to it.
        Dim ui As System.Windows.Threading.Dispatcher = System.Windows.Threading.Dispatcher.FromThread(Thread.CurrentThread)
        Return New TreeSpec(TreeId,
                            Function() BuildRoots(panel),
                            Function(parentId, ct) FilePanelUiThread.Run(ui, Function() LoadChildrenAsync(panel, parentId, ct), ct)) With {
            .Commands = Function(nodeId) BuildNodeCommands(panel, nodeId),
            .Subscribe = Function(cb) panel.SubscribeRoots(cb)
        }
    End Function

    ''' <summary>Maps an exchange node availability to the kit Availability state (structure 3.3).</summary>
    Friend Shared Function NodeState(availability As ManagerExchangeAvailability,
                                     Optional stateText As String = Nothing,
                                     Optional retryCommand As KitCommand = Nothing,
                                     Optional openSettingsCommand As KitCommand = Nothing) As Availability
        Dim text As String = If(String.IsNullOrEmpty(stateText), FilePanelController.ExchangeStateText(availability), stateText)
        Select Case availability
            Case ManagerExchangeAvailability.Available
                Return Sza.UiKit.Model.Availability.Ready
            Case ManagerExchangeAvailability.Locked
                Return Sza.UiKit.Model.Availability.Ready
            Case ManagerExchangeAvailability.Offline
                Return Sza.UiKit.Model.Availability.Broken(text, retryCommand)
            Case ManagerExchangeAvailability.SignInRequired,
                 ManagerExchangeAvailability.SharePaused,
                 ManagerExchangeAvailability.Revoked
                Return Sza.UiKit.Model.Availability.Broken(text, openSettingsCommand)
            Case ManagerExchangeAvailability.Removed,
                 ManagerExchangeAvailability.Unsupported
                Return Sza.UiKit.Model.Availability.Broken(text, Nothing)
            Case Else
                Return Sza.UiKit.Model.Availability.Ready
        End Select
    End Function

    Friend Shared Function NodeTone(availability As ManagerExchangeAvailability) As Tone
        Select Case availability
            Case ManagerExchangeAvailability.Locked : Return Tone.Warning
            Case ManagerExchangeAvailability.SignInRequired, ManagerExchangeAvailability.SharePaused : Return Tone.Warning
            Case ManagerExchangeAvailability.Unsupported, ManagerExchangeAvailability.Revoked : Return Tone.Danger
            Case Else : Return Tone.Neutral
        End Select
    End Function

    ''' <summary>Viewer-side display metadata for a logical drive in the Places tree.</summary>
    Friend NotInheritable Class LocalDriveDisplayInfo
        Friend Sub New(driveType As DriveType, isReady As Boolean, volumeLabel As String)
            Me.DriveType = driveType
            Me.IsReady = isReady
            Me.VolumeLabel = If(volumeLabel, "").Trim()
        End Sub

        Friend ReadOnly Property DriveType As DriveType
        Friend ReadOnly Property IsReady As Boolean
        Friend ReadOnly Property VolumeLabel As String
    End Class

    ''' <summary>Maps a FileDO <c>query drives</c> drive type token to <see cref="DriveType"/>.</summary>
    Friend Shared Function ParseDriveType(rawType As String) As DriveType
        If String.IsNullOrWhiteSpace(rawType) Then Return DriveType.Unknown
        Select Case rawType.Trim().ToLowerInvariant()
            Case "fixed" : Return DriveType.Fixed
            Case "removable" : Return DriveType.Removable
            Case "cdrom", "cd-rom", "optical" : Return DriveType.CDRom
            Case "network", "remote" : Return DriveType.Network
            Case "ram", "ramdisk" : Return DriveType.Ram
            Case "no-root-directory", "norootdirectory" : Return DriveType.NoRootDirectory
            Case Else : Return DriveType.Unknown
        End Select
    End Function

    ''' <summary>Reads logical drives and display metadata via <c>filedo query drives --json</c>.</summary>
    Friend Shared Function TryQueryLocalDrives(ByRef roots As String(),
                                               ByRef displayByRoot As Dictionary(Of String, LocalDriveDisplayInfo)) As Boolean
        roots = Array.Empty(Of String)()
        displayByRoot = New Dictionary(Of String, LocalDriveDisplayInfo)(StringComparer.OrdinalIgnoreCase)
        Dim engineDrives As IReadOnlyList(Of FileEngineDriveEntry) = Nothing
        If Not FileEngineBridge.TryQueryDrives(engineDrives) OrElse engineDrives Is Nothing Then Return False
        Dim rootList As New List(Of String)(engineDrives.Count)
        For Each d As FileEngineDriveEntry In engineDrives
            If d Is Nothing OrElse String.IsNullOrWhiteSpace(d.Root) Then Continue For
            rootList.Add(d.Root)
            displayByRoot(d.Root) = New LocalDriveDisplayInfo(ParseDriveType(d.DriveTypeRaw), d.IsReady, d.VolumeName)
        Next
        If rootList.Count = 0 Then Return False
        roots = rootList.ToArray()
        Return True
    End Function

    ''' <summary>Reads logical drives via FileDO when available, falling back to <see cref="DriveInfo.GetDrives"/>.</summary>
    Friend Shared Sub ReadLocalDrives(ByRef roots As String(),
                                      ByRef displayByRoot As Dictionary(Of String, LocalDriveDisplayInfo))
        If TryQueryLocalDrives(roots, displayByRoot) Then Return
        displayByRoot = New Dictionary(Of String, LocalDriveDisplayInfo)(StringComparer.OrdinalIgnoreCase)
        Dim rootList As New List(Of String)()
        Try
            For Each drive As DriveInfo In DriveInfo.GetDrives()
                Dim name As String = ""
                Try
                    name = drive.Name
                Catch
                    Continue For
                End Try
                If String.IsNullOrWhiteSpace(name) Then Continue For
                rootList.Add(name)
                Dim kind As DriveType = DriveType.Unknown
                Dim isReady As Boolean = False
                Dim label As String = ""
                Try
                    kind = drive.DriveType
                Catch
                    kind = DriveType.Unknown
                End Try
                Try
                    isReady = drive.IsReady
                Catch
                    isReady = False
                End Try
                If isReady Then
                    Try
                        label = If(drive.VolumeLabel, "").Trim()
                    Catch
                        label = ""
                    End Try
                End If
                displayByRoot(name) = New LocalDriveDisplayInfo(kind, isReady, label)
            Next
            roots = rootList.ToArray()
            Return
        Catch
        End Try
        Try
            roots = Environment.GetLogicalDrives()
        Catch
            roots = Array.Empty(Of String)()
        End Try
    End Sub

    ''' <summary>Maps a Windows drive type to its ICON-SET catalog glyph (not content.disk-container, which is .fdd).</summary>
    Friend Shared Function DriveGlyph(info As LocalDriveDisplayInfo) As String
        If info Is Nothing Then Return "system.storage"
        Select Case info.DriveType
            Case DriveType.Removable, DriveType.CDRom
                Return "source.removable"
            Case DriveType.Network
                Return "system.local-network"
            Case Else
                Return "system.storage"
        End Select
    End Function

    ''' <summary>Formats a local drive caption with volume label and optical/empty/not-ready cue.</summary>
    Friend Shared Function DriveCaption(baseTitle As String, info As LocalDriveDisplayInfo) As String
        Dim title As String = If(baseTitle, "").Trim()
        If info Is Nothing Then Return title
        Select Case info.DriveType
            Case DriveType.CDRom
                If Not info.IsReady Then Return Localization.TF("{0} CD/DVD (пусто)", title)
                If info.VolumeLabel.Length > 0 Then Return title & " CD/DVD (" & info.VolumeLabel & ")"
                Return title & " CD/DVD"
            Case DriveType.Removable
                If Not info.IsReady Then Return Localization.TF("{0} (пусто)", title)
                If info.VolumeLabel.Length > 0 Then Return title & " (" & info.VolumeLabel & ")"
                Return Localization.TF("{0} (съёмный)", title)
            Case Else
                If Not info.IsReady Then Return Localization.TF("{0} (не готов)", title)
                If info.VolumeLabel.Length > 0 Then Return title & " (" & info.VolumeLabel & ")"
                Return title
        End Select
    End Function

    ''' <summary>Returns True only when a drive can be expanded (ready, non-probe).</summary>
    Friend Shared Function DriveHasChildren(isProbe As Boolean, info As LocalDriveDisplayInfo) As Boolean
        If isProbe Then Return False
        If info Is Nothing Then Return True
        Return info.IsReady
    End Function

    Friend Shared Function IsSectionNode(nodeId As String) As Boolean
        Return String.Equals(nodeId, LocalSectionId, StringComparison.Ordinal) OrElse
               String.Equals(nodeId, NetworkSectionId, StringComparison.Ordinal) OrElse
               String.Equals(nodeId, DevicesSectionId, StringComparison.Ordinal) OrElse
               String.Equals(nodeId, DevicesLoadingNodeId, StringComparison.Ordinal)
    End Function

    Private Shared Function BuildRoots(panel As FilePanelController) As TreeNodeSpec()
        Dim roots As New List(Of TreeNodeSpec)()
        roots.Add(New TreeNodeSpec(TriageNodeId, Localization.T("Список просмотра"), "view.grid") With {
            .HasChildren = False,
            .IsHeading = False
        })

        Dim prefs As ModernViewerPreferences = panel.Preferences()
        If prefs.FileManagerShowLocalPlaces AndAlso panel.LocalPlaces.Count > 0 Then
            roots.Add(New TreeNodeSpec(LocalSectionId, Localization.T("Этот компьютер"), "device.computer") With {
                .HasChildren = True,
                .IsHeading = False
            })
        End If

        If prefs.FileManagerShowResourcePlaces AndAlso panel.NetworkResources().Count > 0 Then
            roots.Add(New TreeNodeSpec(NetworkSectionId, Localization.T("Сетевые ресурсы"), "source.resource") With {
                .HasChildren = True,
                .IsHeading = False
            })
        End If

        If panel.ExchangeSectionVisible() Then
            Dim caption As String = If(ExchangeAccessModes.Viewer.Mode = RemoteControlAccessMode.Personal AndAlso
                                       ViewerCircleRuntime.Current.HasAnyActiveCircle(),
                                       ExternalControlWords.Text(ExternalControlKeys.MyDevices),
                                       ExchangeResourceText.SectionTitle())
            If String.IsNullOrEmpty(caption) Then caption = Localization.T("Мои устройства")
            roots.Add(New TreeNodeSpec(DevicesSectionId, caption, "content.devices") With {
                .HasChildren = True,
                .IsHeading = False
            })
        End If

        Return roots.ToArray()
    End Function

    Private Shared Function LoadChildrenAsync(panel As FilePanelController, parentId As String, ct As CancellationToken) As Task(Of TreeNodeSpec())
        If String.Equals(parentId, LocalSectionId, StringComparison.Ordinal) Then
            Dim list As New List(Of TreeNodeSpec)()
            For Each place As ManagerPlace In panel.LocalPlaces
                Dim captured As ManagerPlace = place
                Dim driveInfo As LocalDriveDisplayInfo = panel.LocalDriveInfoOf(place.Id)
                list.Add(New TreeNodeSpec(DriveNodePrefix & place.Id,
                                          DriveCaption(place.Title, driveInfo),
                                          DriveGlyph(driveInfo)) With {
                    .HasChildren = DriveHasChildren(panel.IsProbe, driveInfo),
                    .IsHeading = False,
                    .State = Function() PlaceAvailability(panel, captured)
                })
            Next
            Return Task.FromResult(list.ToArray())
        End If

        If String.Equals(parentId, NetworkSectionId, StringComparison.Ordinal) Then
            Dim list As New List(Of TreeNodeSpec)()
            For Each desc As ResourceDescriptor In panel.NetworkResources()
                Dim capturedDesc As ResourceDescriptor = desc
                Dim glyph As String = If(desc.Kind = ResourceKind.Sftp, "source.resource", "system.local-network")
                Dim placeId As String = ManagerPlace.ForResource(desc).Id
                Dim caption As String = If(String.IsNullOrWhiteSpace(desc.DisplayName), desc.Id, desc.DisplayName)
                list.Add(New TreeNodeSpec(ResourceNodePrefix & desc.Id, caption, glyph) With {
                    .HasChildren = False,
                    .IsHeading = False,
                    .State = Function() ResourceAvailability(panel, placeId, capturedDesc)
                })
            Next
            Return Task.FromResult(list.ToArray())
        End If

        If String.Equals(parentId, DevicesSectionId, StringComparison.Ordinal) Then
            If panel.IsExchangeLoading Then
                Return Task.FromResult(New TreeNodeSpec() {
                    New TreeNodeSpec(DevicesLoadingNodeId, Localization.T("Устройства обновляются.."), "content.devices") With {
                        .HasChildren = False,
                        .IsHeading = True
                    }
                })
            End If
            Dim topNodes = panel.ExchangeNodes.Where(Function(n) String.IsNullOrEmpty(n.ParentId)).ToList()
            If topNodes.Count = 0 Then
                Return Task.FromResult(New TreeNodeSpec() {
                    New TreeNodeSpec(DevicesLoadingNodeId, ExchangeResourceText.NoFolders(), "content.devices") With {
                        .HasChildren = False,
                        .IsHeading = True
                    }
                })
            End If
            Return Task.FromResult(topNodes.Select(Function(n) BuildExchangeNode(panel, n)).ToArray())
        End If

        If parentId.StartsWith(DeviceNodePrefix, StringComparison.Ordinal) Then
            Dim devId As String = parentId.Substring(DeviceNodePrefix.Length)
            Dim children = panel.ExchangeNodes.Where(Function(n) String.Equals(n.ParentId, devId, StringComparison.Ordinal)).ToList()
            Return Task.FromResult(children.Select(Function(n) BuildExchangeNode(panel, n)).ToArray())
        End If

        If Not panel.IsProbe AndAlso (parentId.StartsWith(DriveNodePrefix, StringComparison.Ordinal) OrElse parentId.StartsWith(FolderNodePrefix, StringComparison.Ordinal)) Then
            Dim rootPath As String = ResolveLocalNodePath(panel, parentId)
            If Not String.IsNullOrEmpty(rootPath) Then
                Return Task.Run(Function() EnumerateLocalFolderNodes(rootPath, ct), ct)
            End If
        End If

        Return Task.FromResult(Array.Empty(Of TreeNodeSpec)())
    End Function

    Private Shared Function BuildExchangeNode(panel As FilePanelController, node As ManagerExchangeNode) As TreeNodeSpec
        Dim glyph As String
        Select Case node.Kind
            Case ManagerExchangeNodeKind.Account : glyph = "content.person"
            Case ManagerExchangeNodeKind.Device : glyph = "content.devices"
            Case Else : glyph = "content.folder"
        End Select
        Dim hasKids As Boolean = panel.ExchangeNodes.Any(Function(c) String.Equals(c.ParentId, node.Id, StringComparison.Ordinal))
        Dim retryCmd As New KitCommand("cmd.exchange_retry", Localization.T("Повторить"),
                                       Function(c) panel.RefreshExchangeAsync()) With {.Glyph = "action.refresh"}
        Dim settingsCmd As New KitCommand("cmd.exchange_settings", Localization.T("Изменить.."),
                                          Function(c)
                                              panel.Host?.OpenSettings(FileSettingsTarget.FileManager)
                                              Return Task.CompletedTask
                                          End Function)
        Dim captured As ManagerExchangeNode = node
        Return New TreeNodeSpec(DeviceNodePrefix & node.Id, node.Title, glyph) With {
            .HasChildren = hasKids,
            .IsHeading = False,
            .State = Function() NodeState(captured.State, captured.StateText, retryCmd, settingsCmd),
            .Tone = Function() NodeTone(captured.State)
        }
    End Function

    Private Shared Function BuildNodeCommands(panel As FilePanelController, nodeId As String) As KitCommand()
        If String.IsNullOrEmpty(nodeId) OrElse IsSectionNode(nodeId) Then Return Array.Empty(Of KitCommand)()
        Dim list As New List(Of KitCommand)()
        Dim capturedId As String = nodeId
        list.Add(New KitCommand("cmd.node_open", Localization.T("Открыть"),
                                Function(c) panel.OpenPlaceAsync(capturedId, panel.ActivePane)))
        list.Add(New KitCommand("cmd.node_open_second", Localization.T("Открыть во второй панели"),
                                Function(c) panel.OpenPlaceAsync(capturedId, panel.PaneB)) With {
            .CanRun = Function(c) panel.TwoPanes,
            .DisabledReason = Function(c) If(panel.TwoPanes, Nothing, Localization.T("Включите две панели"))
        })
        If nodeId.StartsWith(ResourceNodePrefix, StringComparison.Ordinal) Then
            Dim resId As String = nodeId.Substring(ResourceNodePrefix.Length)
            list.Add(New KitCommand("cmd.node_edit", Localization.T("Изменить.."),
                                    Function(c)
                                        panel.Host?.OpenSettings(FileSettingsTarget.Resources)
                                        Return Task.CompletedTask
                                    End Function))
            list.Add(New KitCommand("cmd.node_test", Localization.T("Проверить"),
                                    Function(c) panel.TestResourceAsync(resId)))
        End If
        Return list.ToArray()
    End Function

    Private Shared Function PlaceAvailability(panel As FilePanelController, place As ManagerPlace) As Availability
        If Not panel.IsPlaceFailed(place.Id) Then Return Sza.UiKit.Model.Availability.Ready
        Dim retryCmd As New KitCommand("cmd.place_retry", Localization.T("Повторить"),
                                       Function(c) panel.OpenPlaceAsync(DriveNodePrefix & place.Id, panel.ActivePane)) With {.Glyph = "action.refresh"}
        Return Sza.UiKit.Model.Availability.Broken(Localization.T("Это место недоступно"), retryCmd)
    End Function

    Private Shared Function ResourceAvailability(panel As FilePanelController, placeId As String, desc As ResourceDescriptor) As Availability
        If Not panel.IsPlaceFailed(placeId) Then Return Sza.UiKit.Model.Availability.Ready
        Dim retryCmd As New KitCommand("cmd.res_retry", Localization.T("Повторить"),
                                       Function(c) panel.OpenPlaceAsync(ResourceNodePrefix & desc.Id, panel.ActivePane)) With {.Glyph = "action.refresh"}
        Return Sza.UiKit.Model.Availability.Broken(Localization.T("Это место недоступно"), retryCmd)
    End Function

    Private Shared Function ResolveLocalNodePath(panel As FilePanelController, nodeId As String) As String
        If nodeId.StartsWith(DriveNodePrefix, StringComparison.Ordinal) Then
            Dim placeId As String = nodeId.Substring(DriveNodePrefix.Length)
            Dim place As ManagerPlace = panel.LocalPlaces.FirstOrDefault(Function(p) String.Equals(p.Id, placeId, StringComparison.Ordinal))
            Return If(place?.RootPath, "")
        End If
        If nodeId.StartsWith(FolderNodePrefix, StringComparison.Ordinal) Then
            Return nodeId.Substring(FolderNodePrefix.Length)
        End If
        Return ""
    End Function

    Private Shared Function EnumerateLocalFolderNodes(parentPath As String, ct As CancellationToken) As TreeNodeSpec()
        Dim nodes As New List(Of TreeNodeSpec)()
        Try
            For Each dir As String In Directory.EnumerateDirectories(parentPath)
                If ct.IsCancellationRequested Then Exit For
                Dim name As String = Path.GetFileName(dir.TrimEnd("\"c, "/"c))
                If String.IsNullOrEmpty(name) Then Continue For
                nodes.Add(New TreeNodeSpec(FolderNodePrefix & dir, name, "content.folder") With {
                    .HasChildren = False,
                    .IsHeading = False
                })
                If nodes.Count >= 100 Then Exit For
            Next
        Catch
        End Try
        nodes.Sort(Function(a, b) NaturalNameComparer.Instance.Compare(a.Caption, b.Caption))
        Return nodes.ToArray()
    End Function

End Class
#End If
