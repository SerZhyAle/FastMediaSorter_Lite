#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Threading.Tasks
Imports System.Windows
Imports Sza.UiKit.Model

''' <summary>What an accepted drop does: the caption drawn at the pointer and the transfer it runs.</summary>
Friend NotInheritable Class PanelDropPlan

    Friend Sub New(caption As String, run As Func(Of Task))
        Me.Caption = caption
        Me.Run = run
    End Sub

    Friend ReadOnly Property Caption As String
    Friend ReadOnly Property Run As Func(Of Task)

End Class

''' <summary>Slice 23-Q: drag. Inside the window a drag moves and Ctrl copies; another program gets local files as a
''' copy; its files dropped on a pane copy and Shift moves. Every transfer goes through the manager door, and a drop
''' never creates a resource. A refused target shows the system's no-drop pointer.</summary>
Partial Friend NotInheritable Class FilePanelController

    ''' <summary>The private format of a drag that started in this window. It carries a token only: no path, no lease,
    ''' no credential.</summary>
    Friend Const DragFormat As String = "FastMediaSorter.FilePanelDrag"

    Private _drag As PanelDrag

    ''' <summary>The keys held over the current drop target; the body records them before a target is asked.</summary>
    Friend Property DropKeyStates As DragDropKeyStates

    ''' <summary>The data of a drag of <paramref name="rows"/>; Nothing when there is nothing to carry.</summary>
    Friend Function BeginDrag(pane As PaneModel, rows As IReadOnlyList(Of PanelFileRow)) As System.Windows.IDataObject
        _drag = Nothing
        If pane Is Nothing OrElse rows Is Nothing OrElse rows.Count = 0 Then Return Nothing
        Dim drag As New PanelDrag With {.Token = Guid.NewGuid().ToString("N"), .Pane = pane}
        Dim files As String()
        If pane.IsManagerMode Then
            drag.Location = pane.CurrentLocation
            drag.Entries = rows.Select(Function(row) pane.EntryOf(row.Identity)).Where(Function(entry) entry IsNot Nothing).ToList()
            If drag.Location Is Nothing OrElse drag.Entries.Count = 0 Then Return Nothing
            ' A remote selection has no local file to hand to another program.
            files = If(drag.Location.Place.NeedsConnection OrElse drag.Entries.Any(Function(entry) entry.DiskPath.Length = 0),
                       Array.Empty(Of String)(), drag.Entries.Select(Function(entry) entry.DiskPath).ToArray())
        Else
            files = rows.Select(Function(row) row.Path).Where(Function(path) Not String.IsNullOrEmpty(path)).ToArray()
            If files.Length = 0 Then Return Nothing
            drag.Paths = files
        End If

        Dim data As New DataObject()
        data.SetData(DragFormat, drag.Token)
        If files.Length > 0 Then data.SetData(DataFormats.FileDrop, files)
        _drag = drag
        Return data
    End Function

    ''' <summary>A drop on a row: into the folder under the pointer, else into the pane's folder.</summary>
    Friend Function RowDrop(pane As PaneModel, row As PanelFileRow, data As System.Windows.IDataObject) As PanelDropPlan
        If pane Is Nothing OrElse row Is Nothing OrElse Not pane.IsManagerMode OrElse pane.CurrentLocation Is Nothing Then Return Nothing
        Dim entry As ManagerEntry = pane.EntryOf(row.Identity)
        Dim destination As ManagerLocation = If(entry IsNot Nothing AndAlso entry.CanEnter,
                                                pane.CurrentLocation.WithDirectory(entry.ProviderPath), pane.CurrentLocation)
        Return PlanDrop(pane, destination, data, externalAllowed:=True)
    End Function

    ''' <summary>A drop on a pane's empty area. The viewing list is not a folder and takes nothing.</summary>
    Friend Function PaneDrop(pane As PaneModel, data As System.Windows.IDataObject) As PanelDropPlan
        If pane Is Nothing OrElse Not pane.IsManagerMode Then Return Nothing
        Return PlanDrop(pane, pane.CurrentLocation, data, externalAllowed:=True)
    End Function

    ''' <summary>A drop on a place of the tree: this window's own drags only.</summary>
    Friend Function NodeDrop(nodeId As String, data As System.Windows.IDataObject) As PanelDropPlan
        Return PlanDrop(Nothing, LocationOfNode(nodeId), data, externalAllowed:=False)
    End Function

    ''' <summary>A drop on a recipient chip: this window's own drags only; it moves, with Ctrl it copies.</summary>
    Friend Function ChipDrop(chipId As String, data As System.Windows.IDataObject) As PanelDropPlan
        Dim slot As Integer = FilePanelLegend.SlotOfChip(chipId)
        If slot < 1 OrElse _disposed OrElse _host Is Nothing OrElse data Is Nothing Then Return Nothing
        Dim own As PanelDrag = OwnDrag(data)
        Dim destination As String = _host.SlotDestination(slot)
        If own Is Nothing OrElse String.IsNullOrEmpty(destination) Then Return Nothing
        If own.Location IsNot Nothing Then
            Dim resolved As ManagerAddressResult = ManagerAddress.Resolve(destination, _resources)
            If resolved.Kind <> ManagerAddressKind.Ok Then Return Nothing
            Return PlanDrop(Nothing, resolved.Location, data, externalAllowed:=False)
        End If
        If _commandStarting OrElse BatchBusy() Then Return Nothing
        Dim copy As Boolean = (DropKeyStates And DragDropKeyStates.ControlKey) <> 0
        Return New PanelDropPlan(DropCaption(If(copy, ManagerCommandKind.Copy, ManagerCommandKind.Move)),
            Function() StartTriageBatchAsync(own.Paths, If(copy, BatchIntent.CopyToSlot, BatchIntent.MoveToSlot), slot, _session))
    End Function

    ''' <summary>The drag this window started, when <paramref name="data"/> is still its data.</summary>
    Private Function OwnDrag(data As System.Windows.IDataObject) As PanelDrag
        If _drag Is Nothing OrElse Not data.GetDataPresent(DragFormat) Then Return Nothing
        Return If(String.Equals(TryCast(data.GetData(DragFormat), String), _drag.Token, StringComparison.Ordinal), _drag, Nothing)
    End Function

    ''' <summary>The folder a tree node names, from the configured places only; Nothing for a heading, the viewing list
    ''' and a device that has to be attached first.</summary>
    Private Function LocationOfNode(nodeId As String) As ManagerLocation
        If String.IsNullOrEmpty(nodeId) OrElse FilePanelPlaces.IsSectionNode(nodeId) Then Return Nothing
        If nodeId.StartsWith(FilePanelPlaces.DriveNodePrefix, StringComparison.Ordinal) Then
            Dim placeId As String = nodeId.Substring(FilePanelPlaces.DriveNodePrefix.Length)
            Dim place As ManagerPlace = _localPlaces.FirstOrDefault(Function(p) String.Equals(p.Id, placeId, StringComparison.Ordinal))
            Return If(place Is Nothing, Nothing, ManagerLocation.AtRoot(place))
        End If
        If nodeId.StartsWith(FilePanelPlaces.FolderNodePrefix, StringComparison.Ordinal) Then
            Dim resolved As ManagerAddressResult = ManagerAddress.Resolve(
                nodeId.Substring(FilePanelPlaces.FolderNodePrefix.Length), _resources)
            Return If(resolved.Kind = ManagerAddressKind.Ok, resolved.Location, Nothing)
        End If
        If nodeId.StartsWith(FilePanelPlaces.ResourceNodePrefix, StringComparison.Ordinal) Then
            Dim resourceId As String = nodeId.Substring(FilePanelPlaces.ResourceNodePrefix.Length)
            Dim descriptor As ResourceDescriptor = _resources.FirstOrDefault(
                Function(r) String.Equals(r.Id, resourceId, StringComparison.OrdinalIgnoreCase))
            Return If(descriptor Is Nothing, Nothing, ManagerLocation.AtRoot(ManagerPlace.ForResource(descriptor)))
        End If
        Return Nothing
    End Function

    Private Function PlanDrop(targetPane As PaneModel, destination As ManagerLocation, data As System.Windows.IDataObject,
                              externalAllowed As Boolean) As PanelDropPlan
        If _disposed OrElse _host Is Nothing OrElse destination Is Nothing OrElse data Is Nothing Then Return Nothing
        If targetPane IsNot Nothing AndAlso Not targetPane.DestinationWritable() Then Return Nothing

        If data.GetDataPresent(DragFormat) Then
            Dim own As PanelDrag = OwnDrag(data)
            ' The viewing list is no folder to move out of, and a folder is not dropped onto itself.
            If own Is Nothing OrElse own.Location Is Nothing OrElse destination.SameAs(own.Location) Then Return Nothing
            Dim kind As ManagerCommandKind = If((DropKeyStates And DragDropKeyStates.ControlKey) <> 0,
                                                ManagerCommandKind.Copy, ManagerCommandKind.Move)
            If Not Allows(own.Pane, kind, own.Entries) Then Return Nothing
            Return New PanelDropPlan(DropCaption(kind), Function() DropOwnAsync(own, kind, destination))
        End If

        If Not externalAllowed OrElse targetPane Is Nothing OrElse IsBusyFor(targetPane) Then Return Nothing
        If Not data.GetDataPresent(DataFormats.FileDrop) Then Return Nothing
        Dim paths As String() = TryCast(data.GetData(DataFormats.FileDrop), String())
        If paths Is Nothing OrElse paths.Length = 0 Then Return Nothing
        Dim wanted As ManagerCommandKind = If((DropKeyStates And DragDropKeyStates.ShiftKey) <> 0,
                                              ManagerCommandKind.Move, ManagerCommandKind.Copy)
        Dim dropped As String() = paths.ToArray()
        Return New PanelDropPlan(DropCaption(wanted), Function() DropFilesAsync(targetPane, dropped, wanted, destination))
    End Function

    Private Shared Function DropCaption(kind As ManagerCommandKind) As String
        Return If(kind = ManagerCommandKind.Move, Localization.T("Переместить"), Localization.T("Копировать"))
    End Function

    ''' <summary>The same request as the command into the other pane builds.</summary>
    Private Async Function DropOwnAsync(drag As PanelDrag, kind As ManagerCommandKind, destination As ManagerLocation) As Task
        If Not drag.Pane.IsManagerMode OrElse Not drag.Location.SameAs(drag.Pane.CurrentLocation) Then
            Refuse(ManagerCommandPlanner.ReasonText(ManagerFailure.SourceChanged))
            Return
        End If
        Refuse(Await TransferAsync(drag.Pane, kind, drag.Entries, destination, "", _session))
    End Function

    ''' <summary>Files from another program: their one folder must be a place the manager already knows.</summary>
    Private Async Function DropFilesAsync(pane As PaneModel, paths As String(), kind As ManagerCommandKind,
                                          destination As ManagerLocation) As Task
        Dim folders As String() = paths.Select(Function(file) If(Path.GetDirectoryName(file), "")).
            Distinct(StringComparer.OrdinalIgnoreCase).ToArray()
        If folders.Length <> 1 Then
            Refuse(Localization.T("Перетащите объекты из одной папки"))
            Return
        End If
        Dim resolved As ManagerAddressResult = ManagerAddress.Resolve(folders(0), _resources)
        If resolved.Kind <> ManagerAddressKind.Ok Then
            Refuse(Localization.T("Это место недоступно"))
            Return
        End If
        Dim origin As ManagerLocation = resolved.Location
        If destination.SameAs(origin) Then Return

        Dim problem As String = Nothing
        Await GuardedAsync("FilePanel dropped files",
            Async Function() As Task
                Dim source As ManagerEndpointLease = Nothing
                Dim target As ManagerEndpointLease = Nothing
                Try
                    source = Await pane.CaptureEndpointAsync(origin)
                    target = Await pane.CaptureEndpointAsync(destination)
                    Dim lease As ManagerEndpointLease = source
                    Dim entries As List(Of ManagerEntry) = Await Task.Run(
                        Function() paths.Select(Function(path) ManagerEntry.FromResource(
                            origin.Place, ManagerTreePlan.RequireEntry(lease, path))).ToList())
                    If _disposed Then Return
                    Dim request As ManagerCommandRequest = ManagerCommandLauncher.BuildRequest(
                        kind, origin, 0, entries, source, target, destination.DirectoryPath, "", Preferences())
                    source = Nothing
                    target = Nothing
                    problem = Await SendAsync(request, _session)
                Finally
                    source?.Dispose()
                    target?.Dispose()
                End Try
            End Function)
        Refuse(problem)
    End Function

    Private NotInheritable Class PanelDrag
        Friend Property Token As String
        Friend Property Pane As PaneModel
        ''' <summary>Nothing for a drag out of the viewing list.</summary>
        Friend Property Location As ManagerLocation
        Friend Property Entries As List(Of ManagerEntry)
        ''' <summary>The files of a drag out of the viewing list.</summary>
        Friend Property Paths As String()
    End Class

End Class
#End If
