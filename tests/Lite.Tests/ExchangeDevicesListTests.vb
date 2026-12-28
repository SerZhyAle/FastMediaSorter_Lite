#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports Xunit

''' <summary>
''' The rows of the "My devices" list as data (FMSWIN-0393 specs/20 slice 20-A5). The fixtures are those of
''' <c>ExchangeDevicesPanelTests</c> (<c>ManagerExchangeFixture</c>), re-used and not edited.
''' </summary>
<Collection("LocalizationState")>
Public Class ExchangeDevicesListTests

    Private Shared Function NoResources() As IReadOnlyList(Of ResourceDescriptor)
        Return New List(Of ResourceDescriptor)()
    End Function

    Private Shared Function Saved() As IReadOnlyList(Of ResourceDescriptor)
        Return New List(Of ResourceDescriptor) From {ManagerExchangeFixture.ExchangeTestDescriptor()}
    End Function

    Private Shared Function ReadFails() As IReadOnlyList(Of ResourceDescriptor)
        Throw New IOException("the registry could not be read")
    End Function

    Private Shared Function ReadyState(ParamArray roots As ExchangeResourceRecord()) As ExchangeDevicesState
        Return ManagerExchangeFixture.ExchangeTestReady(ManagerExchangeFixture.ExchangeTestDirectoryOf(roots))
    End Function

    Private Shared Function AgentState(availability As ExchangeDevicesAvailability, state As ExchangeAgentState) As ExchangeDevicesState
        Return New ExchangeDevicesState(availability, New ExchangeAgentStateInfo(True, state, Array.Empty(Of String)(), "self", "this pc", ""), Nothing)
    End Function

    Private Shared Function One(entryId As String, state As ExchangeDevicesState, Optional moved As String = "") As IEnumerable(Of DeviceListSource)
        Return {New DeviceListSource(entryId, state, moved)}
    End Function

    <Fact>
    Public Sub An_account_that_is_not_ready_gives_one_note_with_the_availability_sentence()
        Dim state As New ExchangeDevicesState(ExchangeDevicesAvailability.NotRunning, Nothing, Nothing)
        Dim rows As IReadOnlyList(Of DeviceListRow) = ExchangeDevicesList.Load(One("entry", state), AddressOf NoResources, "")
        Dim row As DeviceListRow = Assert.Single(rows)
        Assert.Equal(DeviceRowKind.Note, row.Kind)
        Assert.Equal(ExchangeResourceText.Availability(state, False), row.Text)
        Assert.NotEqual("", row.Text)
        Assert.True(row.Muted)
        Assert.Equal("entry|note:1", row.Key)
        Assert.Equal("entry", row.EntryId)
        Assert.Null(row.Group)
    End Sub

    <Theory>
    <InlineData(1)>
    <InlineData(3)>
    <InlineData(2)>
    Public Sub A_connecting_account_gives_the_state_text_note(agentValue As Integer)
        Dim agent As ExchangeAgentState = CType(agentValue, ExchangeAgentState)
        Dim state As ExchangeDevicesState = AgentState(ExchangeDevicesAvailability.Offline, agent)
        Dim row As DeviceListRow = Assert.Single(ExchangeDevicesList.Load(One("entry", state), AddressOf NoResources, ""))
        Assert.Equal(DeviceRowKind.Note, row.Kind)
        Assert.Equal(ExchangeEntryText.StateText(agent), row.Text)
        Assert.Equal("entry|note:1", row.Key)
    End Sub

    <Fact>
    Public Sub A_hidden_account_still_keeps_one_selectable_row()
        Dim row As DeviceListRow = Assert.Single(ExchangeDevicesList.Load(One("entry", ExchangeDevicesState.Hidden), AddressOf NoResources, ""))
        Assert.Equal(DeviceRowKind.Note, row.Kind)
        Assert.Equal(ExchangeEntryText.StateText(ExchangeAgentState.Stopped), row.Text)
    End Sub

    <Fact>
    Public Sub A_new_address_is_a_note_before_the_rest_of_the_account()
        Dim state As New ExchangeDevicesState(ExchangeDevicesAvailability.NotRunning, Nothing, Nothing)
        Dim rows As IReadOnlyList(Of DeviceListRow) = ExchangeDevicesList.Load(One("entry", state, "10.0.0.5:22022"), AddressOf NoResources, "")
        Assert.Equal(2, rows.Count)
        Assert.Equal("entry|note:0", rows(0).Key)
        Assert.Equal(ExchangeEntryText.AnnouncedAddress("10.0.0.5:22022"), rows(0).Text)
        Assert.Equal("entry|note:1", rows(1).Key)
    End Sub

    <Fact>
    Public Sub A_ready_account_without_devices_with_folders_says_that_nobody_published()
        Dim state As ExchangeDevicesState = New ExchangeDevicesState(ExchangeDevicesAvailability.Ready, Nothing,
            New ExchangeDirectorySnapshot(1, Array.Empty(Of ExchangeDeviceRecord)(), Array.Empty(Of ExchangeResourceRecord)(), Array.Empty(Of ExchangeBroadcastRecord)()))
        Dim row As DeviceListRow = Assert.Single(ExchangeDevicesList.Load(One("entry", state), AddressOf NoResources, ""))
        Assert.Equal(DeviceRowKind.Note, row.Kind)
        Assert.Equal(ExchangeResourceText.Availability(state, False), row.Text)
    End Sub

    <Fact>
    Public Sub A_device_without_folders_gives_a_NoFolders_row_and_a_listed_folder_a_Folder_row()
        Dim state As ExchangeDevicesState = ReadyState(ManagerExchangeFixture.ExchangeTestRoot("resource", "device"))
        Dim rows As IReadOnlyList(Of DeviceListRow) = ExchangeDevicesList.Load(One("entry", state), AddressOf NoResources, "")
        Dim folder As DeviceListRow = Assert.Single(rows, Function(r) r.Kind = DeviceRowKind.Folder)
        Assert.Equal("entry|resource", folder.Key)
        Assert.Equal("Same label", folder.Text)
        Assert.Equal("Same label - producer", folder.DeviceText)
        Assert.Equal("resource", folder.Row.ResourceId)
        Assert.NotNull(folder.Record)
        Assert.False(folder.ViaDrive)
        Dim empty As DeviceListRow = Assert.Single(rows, Function(r) r.Kind = DeviceRowKind.NoFolders)
        Assert.Equal("entry|device:device2", empty.Key)
        Assert.Equal(ExchangeResourceText.NoFolders(), empty.Text)
        Assert.True(empty.Muted)
    End Sub

    <Fact>
    Public Sub A_folder_that_is_attached_and_fine_has_an_empty_state_text()
        Dim state As ExchangeDevicesState = ReadyState(ManagerExchangeFixture.ExchangeTestRoot("resource", "device"))
        Dim rows As IReadOnlyList(Of DeviceListRow) = ExchangeDevicesList.Load(One("entry", state), AddressOf Saved, "")
        Dim folder As DeviceListRow = Assert.Single(rows, Function(r) r.Kind = DeviceRowKind.Folder)
        Assert.True(folder.Row.Attached)
        Assert.Equal("", folder.StateText)
        Assert.False(folder.Muted)
    End Sub

    <Fact>
    Public Sub An_unattached_folder_of_an_offline_device_is_muted_and_says_why()
        Dim snapshot As New ExchangeDirectorySnapshot(1, {ManagerExchangeFixture.ExchangeTestDevice(presence:="offline")},
            {ManagerExchangeFixture.ExchangeTestRoot("resource", "device")}, Array.Empty(Of ExchangeBroadcastRecord)())
        Dim rows As IReadOnlyList(Of DeviceListRow) = ExchangeDevicesList.Load(One("entry", ManagerExchangeFixture.ExchangeTestReady(snapshot)), AddressOf NoResources, "")
        Dim folder As DeviceListRow = Assert.Single(rows)
        Assert.True(folder.Muted)
        Assert.Equal(ExchangeResourceText.RowState(folder.Row), folder.StateText)
        Assert.NotEqual("", folder.StateText)
    End Sub

    <Fact>
    Public Sub Keys_are_unique_across_accounts_and_the_drive_group()
        Dim a As ExchangeDevicesState = ReadyState(ManagerExchangeFixture.ExchangeTestRoot("resource", "device"))
        Dim b As ExchangeDevicesState = ReadyState(ManagerExchangeFixture.ExchangeTestRoot("resource", "device"))
        Dim driveSnapshot As New ExchangeDirectorySnapshot(1, {ManagerExchangeFixture.ExchangeTestDevice("dd")},
            {ManagerExchangeFixture.ExchangeTestRoot("drive-resource", "dd")}, Array.Empty(Of ExchangeBroadcastRecord)())
        Dim drive As New ExchangeDevicesState(ExchangeDevicesAvailability.Ready,
            New ExchangeAgentStateInfo(False, ExchangeAgentState.NotConfigured, Array.Empty(Of String)(), "self", "this pc", "", True), driveSnapshot)
        Dim sources As DeviceListSource() = {New DeviceListSource("one", a, ""), New DeviceListSource("two", b, "")}
        Dim rows As IReadOnlyList(Of DeviceListRow) = ExchangeDevicesList.Load(sources, AddressOf NoResources, "", drive)
        Assert.Equal(rows.Count, rows.Select(Function(r) r.Key).Distinct(StringComparer.Ordinal).Count())
        Dim gd As DeviceListRow = Assert.Single(rows, Function(r) r.ViaDrive)
        Assert.Equal("gd|drive-resource", gd.Key)
        Assert.Equal("", gd.EntryId)
        Assert.Equal(DeviceRowKind.Folder, gd.Kind)
        Assert.Equal(ExchangeResourceText.RowStateViaDrive(gd.Row), gd.StateText)
        Assert.Contains("one|resource", rows.Select(Function(r) r.Key))
        Assert.Contains("two|resource", rows.Select(Function(r) r.Key))
    End Sub

    <Fact>
    Public Sub The_drive_group_is_absent_without_a_drive_listing()
        Dim drive As ExchangeDevicesState = AgentState(ExchangeDevicesAvailability.Offline, ExchangeAgentState.Connecting)
        Assert.Empty(ExchangeDevicesList.Load(Array.Empty(Of DeviceListSource)(), AddressOf NoResources, "", drive))
        Assert.Empty(ExchangeDevicesList.Load(Nothing, AddressOf NoResources, ""))
    End Sub

    <Fact>
    Public Sub An_IOException_from_the_resource_read_gives_no_folder_row_and_no_throw()
        Dim state As New ExchangeDevicesState(ExchangeDevicesAvailability.NotRunning, Nothing, Nothing)
        Dim rows As IReadOnlyList(Of DeviceListRow) = ExchangeDevicesList.Load(One("entry", state), AddressOf ReadFails, "")
        Assert.DoesNotContain(rows, Function(r) r.Kind = DeviceRowKind.Folder)
        Assert.Single(rows)
        ' with a directory the read still cannot throw: nothing is attached, so the folder is simply not ticked
        Dim ready As ExchangeDevicesState = ReadyState(ManagerExchangeFixture.ExchangeTestRoot("resource", "device"))
        Dim folder As DeviceListRow = Assert.Single(ExchangeDevicesList.Load(One("entry", ready), AddressOf ReadFails, ""), Function(r) r.Kind = DeviceRowKind.Folder)
        Assert.False(folder.Row.Attached)
    End Sub

    <Fact>
    Public Sub AccountState_follows_the_old_panel_rule()
        Assert.Equal(ExchangeAgentState.Online, ExchangeDevicesList.AccountState(ReadyState()))
        Assert.Equal(ExchangeAgentState.SignInAgain, ExchangeDevicesList.AccountState(AgentState(ExchangeDevicesAvailability.Offline, ExchangeAgentState.SignInAgain)))
        Assert.Equal(ExchangeAgentState.Stopped, ExchangeDevicesList.AccountState(ExchangeDevicesState.Hidden))
    End Sub

    <Fact>
    Public Sub A_replaced_reconnecting_account_shows_the_canonical_session_replaced_sentence()
        Dim state As New ExchangeDevicesState(ExchangeDevicesAvailability.Offline,
            New ExchangeAgentStateInfo(True, ExchangeAgentState.Reconnecting, Array.Empty(Of String)(), "self", "this pc", ConnectionDiagnosisMessages.SessionReplaced.Code),
            Nothing)
        Dim row As DeviceListRow = Assert.Single(ExchangeDevicesList.Load(One("entry", state), AddressOf NoResources, ""))
        Assert.Equal(DeviceRowKind.Note, row.Kind)
        Assert.Equal(ExchangeEntryText.StateText(ExchangeAgentState.Reconnecting, ConnectionDiagnosisMessages.SessionReplaced.Code), row.Text)
        Assert.Equal(ConnectionDiagnosisLocalization.GetMessageText(ConnectionDiagnosisMessages.SessionReplaced.Code, Localization.CurrentCode), row.Text)
    End Sub

    <Fact>
    Public Sub Device_rows_and_drive_rows_always_show_program_display_name_even_with_parentheses()
        Dim winDev As New ExchangeDeviceRecord("{}", "dev-win", "MARK (FMS Share)", "fms-windows", "", "", Array.Empty(Of String)(), "online", "")
        Dim unnamedAndroid As New ExchangeDeviceRecord("{}", "dev-and", "", "fms-android", "", "", Array.Empty(Of String)(), "online", "")
        Dim folder As New ExchangeResourceRecord("{}", "r-win", "dev-win", ExchangeWire.KindSftpShare, "Photos", "online", "")
        Dim driveFolder As New ExchangeResourceRecord("{}", "r-gd", "dev-and", ExchangeWire.KindSftpShare, "Camera", "online", "")
        Dim serverSnap As New ExchangeDirectorySnapshot(1, {winDev}, {folder}, Array.Empty(Of ExchangeBroadcastRecord)())
        Dim driveSnap As New ExchangeDirectorySnapshot(1, {unnamedAndroid}, {driveFolder}, Array.Empty(Of ExchangeBroadcastRecord)())
        Dim driveState As New ExchangeDevicesState(ExchangeDevicesAvailability.Ready,
            New ExchangeAgentStateInfo(True, ExchangeAgentState.Online, Array.Empty(Of String)(), "self", "self", "", drive:=True), driveSnap)

        Dim rows As IReadOnlyList(Of DeviceListRow) = ExchangeDevicesList.Load(
            One("entry", ManagerExchangeFixture.ExchangeTestReady(serverSnap)), AddressOf NoResources, "", driveState)
        Dim winRow As DeviceListRow = Assert.Single(rows, Function(r) Not r.ViaDrive AndAlso r.Kind = DeviceRowKind.Folder)
        Dim gdRow As DeviceListRow = Assert.Single(rows, Function(r) r.ViaDrive AndAlso r.Kind = DeviceRowKind.Folder)

        Assert.Equal("MARK (FMS Share) - " & ProductNames.Full, winRow.DeviceText)
        Assert.Equal("Fast Media Sorter & Organizer for Android", gdRow.DeviceText)
    End Sub

End Class
#End If
