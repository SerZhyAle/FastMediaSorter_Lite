Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Linq
Imports FastMediaSorterCompanion
Imports Sza.UiKit.Model
Imports Xunit

''' <summary>Model checks for the "My devices" table on <see cref="ExchangeAccountPage"/> (ticket FMSWIN-1273).</summary>
<Collection("UiSerial")>
<Trait("Kind", "UiModel")>
Public Class ExchangeAccountPageTests

    <Fact>
    Public Sub Devices_list_uses_single_line_rows_balanced_columns_and_search_only_caption()
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Dim page = DirectCast(ExchangeAccountPage.Node(ctx).Content.Invoke(), SettingsPage)
            Dim devicesGroup = page.Groups.Single(Function(g) g.Id = "devices")
            Dim listRow = DirectCast(devicesGroup.Rows.Single(Function(r) r.Id = "acc-devices"), ListSetting)

            Assert.True(listRow.SearchOnlyCaption)
            Assert.Equal(FastMediaSorterCompanion.Localization.T("Устройства"), listRow.Caption)
            Assert.Equal(8, listRow.MaxRows)

            Dim spec = DirectCast(listRow.List, ListSpec(Of ExchangeDeviceRecord))
            Assert.Equal(ColumnSizing.Computed, spec.Sizing)
            Assert.Equal(New String() {"device", "program", "state", "last-seen"}, spec.Columns.Select(Function(c) c.Id).ToArray())

            Dim deviceCol = spec.Columns(0)
            Assert.True(deviceCol.Required)
            Assert.Equal(140, deviceCol.MinWidth)
            Assert.Equal(3.0, deviceCol.Weight)
            Assert.Equal(ColumnTrim.End, deviceCol.Trim)
            Assert.Equal(1, deviceCol.MaxLines)
            Assert.False(deviceCol.Sortable)

            Dim programCol = spec.Columns(1)
            Assert.Equal(120, programCol.MinWidth)
            Assert.Equal(2.0, programCol.Weight)
            Assert.Equal(ColumnTrim.End, programCol.Trim)
            Assert.Equal(1, programCol.MaxLines)
            Assert.False(programCol.Sortable)

            Dim stateCol = spec.Columns(2)
            Assert.Equal(100, stateCol.MinWidth)
            Assert.Equal(180, stateCol.MaxWidth)
            Assert.Equal(1.0, stateCol.Weight)
            Assert.True(deviceCol.Weight > stateCol.Weight)
            Assert.Equal(ColumnTrim.End, stateCol.Trim)
            Assert.Equal(1, stateCol.MaxLines)
            Assert.False(stateCol.Sortable)

            Dim lastSeenCol = spec.Columns(3)
            Assert.Equal(110, lastSeenCol.MinWidth)
            Assert.Equal(190, lastSeenCol.MaxWidth)
            Assert.Equal(1.0, lastSeenCol.Weight)
            Assert.Equal(ColumnAlign.End, lastSeenCol.Align)
            Assert.Equal(1, lastSeenCol.Priority)
            Assert.True(lastSeenCol.LtrValue)
            Assert.False(lastSeenCol.Sortable)
        End Using
    End Sub

    <Fact>
    Public Sub Devices_state_column_tone_distinguishes_online_paused_and_offline()
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Dim page = DirectCast(ExchangeAccountPage.Node(ctx).Content.Invoke(), SettingsPage)
            Dim devicesGroup = page.Groups.Single(Function(g) g.Id = "devices")
            Dim listRow = DirectCast(devicesGroup.Rows.Single(Function(r) r.Id = "acc-devices"), ListSetting)
            Dim spec = DirectCast(listRow.List, ListSpec(Of ExchangeDeviceRecord))
            Dim stateCol = spec.Columns.Single(Function(c) c.Id = "state")

            Dim online As New ExchangeDeviceRecord("{}", "d1", "PC", "fms", "1", "windows",
                                                   Array.Empty(Of String)(), ExchangeWire.PresenceOnline, "")
            Dim paused As New ExchangeDeviceRecord("{}", "d2", "Phone", "fms-android", "1", "android",
                                                   Array.Empty(Of String)(), ExchangeWire.PresenceOffline, "",
                                                   offlineReason:=ExchangeWire.OfflineReasonTimeLimit)
            Dim offline As New ExchangeDeviceRecord("{}", "d3", "Laptop", "fms", "1", "windows",
                                                    Array.Empty(Of String)(), ExchangeWire.PresenceOffline, "")

            Assert.Equal(Tone.Ok, stateCol.Tone.Invoke(online))
            Assert.Equal(Tone.Warning, stateCol.Tone.Invoke(paused))
            Assert.Equal(Tone.Neutral, stateCol.Tone.Invoke(offline))
        End Using
    End Sub

End Class
