#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq

' FMSWIN-0393 specs/20 slice 20-A5: the rows of the "My devices" list as data, without the owner-drawn list box. The body of
' Exchange_Devices_Panel.Render (:603-692) and AddDriveRows (:696-721) minus the control code; the panel is NOT edited here (20-A6
' makes it delegate). Row keys: structure v-settings-a 9.2. Whole-file "#If Not NETFRAMEWORK", like ExchangeEntryText.vb beside it.

''' <summary>What one row of the device list is.</summary>
Friend Enum DeviceRowKind
    ''' <summary>A folder of another device (the check column belongs to it).</summary>
    Folder
    ''' <summary>A device that has published no folder yet.</summary>
    NoFolders
    ''' <summary>A sentence about an account or the list (not ready, connecting, a new address).</summary>
    Note
End Enum

''' <summary>One row of the device list. Plain data, no control type.</summary>
Friend NotInheritable Class DeviceListRow

    Friend Sub New(kind As DeviceRowKind, entryId As String, group As ExchangeDeviceGroup, row As ExchangeDeviceRow, record As ExchangeResourceRecord,
                   viaDrive As Boolean, key As String, text As String, deviceText As String, stateText As String, muted As Boolean)
        Me.Kind = kind
        Me.EntryId = If(entryId, String.Empty)
        Me.Group = group
        Me.Row = row
        Me.Record = record
        Me.ViaDrive = viaDrive
        Me.Key = If(key, String.Empty)
        Me.Text = If(text, String.Empty)
        Me.DeviceText = If(deviceText, String.Empty)
        Me.StateText = If(stateText, String.Empty)
        Me.Muted = muted
    End Sub

    Friend ReadOnly Property Kind As DeviceRowKind
    ''' <summary>The id of the account (entry) the row belongs to; "" in the Google Drive group, which belongs to no account.</summary>
    Friend ReadOnly Property EntryId As String
    ''' <summary>The device of the row (Nothing for a <see cref="DeviceRowKind.Note"/>).</summary>
    Friend ReadOnly Property Group As ExchangeDeviceGroup
    ''' <summary>The folder (Nothing unless <see cref="Kind"/> is <see cref="DeviceRowKind.Folder"/>).</summary>
    Friend ReadOnly Property Row As ExchangeDeviceRow
    ''' <summary>The directory record of the folder (Nothing in the Drive group and for the other kinds).</summary>
    Friend ReadOnly Property Record As ExchangeResourceRecord
    ''' <summary>A row of the group «через Google Drive».</summary>
    Friend ReadOnly Property ViaDrive As Boolean
    ''' <summary>The identity of the row across a refresh: <c>entryId|resourceId</c>, <c>gd|resourceId</c>, <c>entryId|device:id</c>
    ''' or <c>entryId|note:n</c>.</summary>
    Friend ReadOnly Property Key As String
    ''' <summary>The folder name, or the sentence of a NoFolders / Note row.</summary>
    Friend ReadOnly Property Text As String
    ''' <summary>The device name ("" for a Note).</summary>
    Friend ReadOnly Property DeviceText As String
    ''' <summary>The state words of a folder ("" when it is attached and fine, and for the other kinds).</summary>
    Friend ReadOnly Property StateText As String
    ''' <summary>Drawn muted: a folder that cannot be ticked, a NoFolders row and a Note.</summary>
    Friend ReadOnly Property Muted As Boolean

End Class

''' <summary>What the list reads of one account: its id, the cached state of its feed and the address its last welcome announced.</summary>
Friend NotInheritable Class DeviceListSource

    Friend Sub New(entryId As String, state As ExchangeDevicesState, moved As String)
        Me.EntryId = If(entryId, String.Empty)
        Me.State = If(state, ExchangeDevicesState.Hidden)
        Me.Moved = If(moved, String.Empty)
    End Sub

    Friend ReadOnly Property EntryId As String
    ''' <summary><c>Feed.Current</c> of the account: read from cache, no server is contacted.</summary>
    Friend ReadOnly Property State As ExchangeDevicesState
    ''' <summary><c>ExchangeEntryMove.Announced(..)</c>, "" when there is nothing to say.</summary>
    Friend ReadOnly Property Moved As String

End Class

Friend NotInheritable Class ExchangeDevicesList

    Private Sub New()
    End Sub

    ''' <summary>The Note number of the "new address" row of an account.</summary>
    Friend Const NoteMoved As Integer = 0
    ''' <summary>The Note number of the row that says why an account shows no folders (not ready, connecting, nobody has published).</summary>
    Friend Const NoteStatus As Integer = 1

    ''' <summary>The key prefix of the group «через Google Drive».</summary>
    Friend Const DriveKey As String = "gd"

    ''' <summary>The agent state of an account as the list reads it (<c>Exchange_Devices_Panel.StateOfSource</c>).</summary>
    Friend Shared Function AccountState(state As ExchangeDevicesState) As ExchangeAgentState
        If state Is Nothing Then Return ExchangeAgentState.Stopped
        If state.Availability = ExchangeDevicesAvailability.Ready Then Return ExchangeAgentState.Online
        If state.Agent IsNot Nothing Then Return state.Agent.State
        Return ExchangeAgentState.Stopped
    End Function

    Friend Shared Function AccountLastReason(state As ExchangeDevicesState) As String
        If state Is Nothing OrElse state.Agent Is Nothing Then Return String.Empty
        Return If(state.Agent.LastReason, String.Empty)
    End Function

    ''' <summary>
    ''' The rows of the list: per account its notes, devices and folders (in the order of <paramref name="sources"/>), then the
    ''' rows of the Google Drive group when <paramref name="drive"/> offers one. <paramref name="resources"/> is the stored resource
    ''' list; an <see cref="InvalidOperationException"/> or <see cref="IOException"/> from it is swallowed into an empty list
    ''' (as <c>SafeResources</c> does). <paramref name="ownDeviceId"/> is this device's id for the Drive group when the Drive state
    ''' does not carry one (each account carries its own through its state).
    ''' </summary>
    Friend Shared Function Load(sources As IEnumerable(Of DeviceListSource),
                                resources As Func(Of IReadOnlyList(Of ResourceDescriptor)),
                                ownDeviceId As String,
                                Optional drive As ExchangeDevicesState = Nothing) As IReadOnlyList(Of DeviceListRow)
        Dim all As IReadOnlyList(Of ResourceDescriptor) = SafeResources(resources)
        Dim rows As New List(Of DeviceListRow)
        Dim list As List(Of DeviceListSource) = If(sources, Enumerable.Empty(Of DeviceListSource)()).Where(Function(s) s IsNot Nothing).ToList()
        For Each src As DeviceListSource In list
            AddAccountRows(rows, src, all)
        Next
        AddDriveRows(rows, list, all, drive, ownDeviceId)
        Return rows
    End Function

    Private Shared Sub AddAccountRows(rows As List(Of DeviceListRow), src As DeviceListSource, all As IReadOnlyList(Of ResourceDescriptor))
        Dim state As ExchangeDevicesState = src.State
        Dim agentState As ExchangeAgentState = AccountState(state)
        If src.Moved.Length > 0 Then
            rows.Add(NoteRow(src.EntryId, NoteMoved, ExchangeEntryText.AnnouncedAddress(src.Moved)))
        End If
        If state.Availability = ExchangeDevicesAvailability.Ready AndAlso state.Snapshot IsNot Nothing Then
            Dim mine As List(Of ResourceDescriptor) = all.Where(Function(r) String.Equals(If(r.ExchangeEntryId, ""), src.EntryId, StringComparison.Ordinal)).ToList()
            Dim groups As List(Of ExchangeDeviceGroup) = ExchangeDevicesModel.Build(state.Snapshot, mine, state.OwnDeviceId)
            If groups.Count = 0 Then
                rows.Add(NoteRow(src.EntryId, NoteStatus, ExchangeResourceText.Availability(state, False)))
            End If
            For Each g As ExchangeDeviceGroup In groups
                If g.Rows.Count = 0 Then
                    rows.Add(NoFoldersRow(src.EntryId, g, False))
                End If
                For Each r As ExchangeDeviceRow In g.Rows
                    Dim rid As String = r.ResourceId
                    Dim record As ExchangeResourceRecord = state.Snapshot.Resources.FirstOrDefault(Function(x) String.Equals(x.ResourceId, rid, StringComparison.Ordinal))
                    rows.Add(FolderRow(src.EntryId, g, r, record, False))
                Next
            Next
        Else
            ' NEW (structure 9.4): an account keeps one selectable row. A connecting account says so; the others say why they show nothing.
            Dim lastReason As String = AccountLastReason(state)
            Dim text As String
            If agentState = ExchangeAgentState.Online OrElse agentState = ExchangeAgentState.Connecting OrElse agentState = ExchangeAgentState.Reconnecting Then
                text = ExchangeEntryText.StateText(agentState, lastReason)
            Else
                text = ExchangeResourceText.Availability(state, False)
                If text.Length = 0 Then text = ExchangeEntryText.StateText(agentState, lastReason)
            End If
            rows.Add(NoteRow(src.EntryId, NoteStatus, text))
        End If
    End Sub

    ''' <summary>The group «через Google Drive»: only a folder no other road reaches (<c>ExchangeDevicesModel.BuildDriveGroups</c>).</summary>
    Private Shared Sub AddDriveRows(rows As List(Of DeviceListRow), sources As List(Of DeviceListSource), all As IReadOnlyList(Of ResourceDescriptor),
                                    drive As ExchangeDevicesState, ownDeviceId As String)
        If drive Is Nothing Then Return
        If drive.Availability <> ExchangeDevicesAvailability.Ready OrElse drive.Snapshot Is Nothing OrElse drive.Agent Is Nothing OrElse Not drive.Agent.Drive Then Return
        Dim listedElsewhere As New HashSet(Of String)(StringComparer.Ordinal)
        For Each src As DeviceListSource In sources
            Dim listed As ExchangeDirectorySnapshot = src.State.Snapshot
            If listed Is Nothing Then Continue For
            For Each record As ExchangeResourceRecord In listed.Resources
                listedElsewhere.Add(record.ResourceId)
            Next
        Next
        Dim own As String = If(String.IsNullOrEmpty(drive.OwnDeviceId), If(ownDeviceId, String.Empty), drive.OwnDeviceId)
        Dim groups As List(Of ExchangeDeviceGroup) = ExchangeDevicesModel.BuildDriveGroups(drive.Snapshot, listedElsewhere, all, own)
        For Each g As ExchangeDeviceGroup In groups
            For Each r As ExchangeDeviceRow In g.Rows
                rows.Add(FolderRow(String.Empty, g, r, Nothing, True))
            Next
        Next
    End Sub

    ''' <summary>Device display label with its program name beside it (DEVICE-EXCHANGE item JA, rule DN-3);
    ''' never hides the program when the name contains parentheses and avoids duplicating the raw slug when unnamed.</summary>
    Friend Shared Function GroupDeviceText(group As ExchangeDeviceGroup) As String
        If group Is Nothing Then Return String.Empty
        Dim programLabel As String = ExternalControlWords.ProgramDisplayName(group.Product)
        If programLabel.Length = 0 Then Return group.Name
        If String.Equals(group.Name, group.Product, StringComparison.Ordinal) Then Return programLabel
        Return ExternalControlModel.DeviceWithProgram(group.Name, programLabel)
    End Function

    Private Shared Function FolderRow(entryId As String, group As ExchangeDeviceGroup, row As ExchangeDeviceRow, record As ExchangeResourceRecord,
                                      viaDrive As Boolean) As DeviceListRow
        ' through Drive a tick needs no answer from the device, so only what can never be ticked reads muted (Exchange_Devices_Panel.vb:570)
        Dim tickable As Boolean = If(viaDrive, row.Supported AndAlso Not row.PinProtected, row.Supported AndAlso (row.Attached OrElse row.DeviceOnline))
        Dim state As String = If(viaDrive, ExchangeResourceText.RowStateViaDrive(row), ExchangeResourceText.RowState(row))
        Return New DeviceListRow(DeviceRowKind.Folder, entryId, group, row, record, viaDrive, PrefixOf(entryId, viaDrive) & "|" & row.ResourceId,
                                 row.Name, GroupDeviceText(group), state, Not tickable)
    End Function

    Private Shared Function NoFoldersRow(entryId As String, group As ExchangeDeviceGroup, viaDrive As Boolean) As DeviceListRow
        Return New DeviceListRow(DeviceRowKind.NoFolders, entryId, group, Nothing, Nothing, viaDrive, PrefixOf(entryId, viaDrive) & "|device:" & group.DeviceId,
                                 ExchangeResourceText.NoFolders(), GroupDeviceText(group), String.Empty, True)
    End Function

    Private Shared Function NoteRow(entryId As String, number As Integer, text As String) As DeviceListRow
        Return New DeviceListRow(DeviceRowKind.Note, entryId, Nothing, Nothing, Nothing, False,
                                 entryId & "|note:" & number.ToString(System.Globalization.CultureInfo.InvariantCulture), text, String.Empty, String.Empty, True)
    End Function

    ''' <summary>"gd" stands where a row of the Google Drive group has no entry (<c>Exchange_Devices_Panel.KeyOf</c>).</summary>
    Private Shared Function PrefixOf(entryId As String, viaDrive As Boolean) As String
        Return If(viaDrive, DriveKey, entryId)
    End Function

    Private Shared Function SafeResources(resources As Func(Of IReadOnlyList(Of ResourceDescriptor))) As IReadOnlyList(Of ResourceDescriptor)
        If resources Is Nothing Then Return New List(Of ResourceDescriptor)()
        Try
            Return If(resources.Invoke(), New List(Of ResourceDescriptor)())
        Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is IOException
            Return New List(Of ResourceDescriptor)()
        End Try
    End Function

End Class
#End If
