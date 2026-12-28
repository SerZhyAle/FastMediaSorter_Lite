Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Drawing
Imports System.Windows.Forms
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>Pure facts for slice 10-F (<see cref="ShareIcons.TrayIconResource"/>, <see cref="TrayContext.ApplyTrayMenu"/>).</summary>
<Collection(UiLanguageCollection.Name)>
Public Class TrayMenuTests
    Implements IDisposable

    Private ReadOnly _savedCode As String

    Public Sub New()
        _savedCode = Localization.CurrentCode
        Localization.CurrentCode = "ru"
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        Localization.CurrentCode = _savedCode
    End Sub

    <Theory>
    <InlineData(False, CInt(TrayState.Idle), "share-tray-light.ico")>
    <InlineData(True, CInt(TrayState.Idle), "share-tray-dark.ico")>
    <InlineData(False, CInt(TrayState.Sharing), "share-tray-sharing-light.ico")>
    <InlineData(True, CInt(TrayState.Sharing), "share-tray-sharing-dark.ico")>
    <InlineData(False, CInt(TrayState.OnAir), "share-tray-onair-light.ico")>
    <InlineData(True, CInt(TrayState.OnAir), "share-tray-onair-dark.ico")>
    Public Sub TrayIconResource_maps_every_ink_and_state(lightTaskbar As Boolean, state As Integer, expected As String)
        Assert.Equal(expected, ShareIcons.TrayIconResource(lightTaskbar, CType(state, TrayState)))
    End Sub

    <Fact>
    Public Sub CreateTrayIcon_falls_back_to_idle_icon_when_state_asset_is_absent()
        Using idle As Icon = ShareIcons.CreateTrayIcon(False, TrayState.Idle)
            Using sharing As Icon = ShareIcons.CreateTrayIcon(False, TrayState.Sharing)
                Using onAir As Icon = ShareIcons.CreateTrayIcon(True, TrayState.OnAir)
                    Assert.NotNull(idle)
                    Assert.NotNull(sharing)
                    Assert.NotNull(onAir)
                End Using
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub ApplyTrayMenu_shows_expected_rows_per_set_and_never_has_trayRunAll()
        Using menu As ContextMenuStrip = TrayContext.CreateMenuShellForTests()
            Assert.Null(menu.Items("trayRunAll"))
            Assert.NotNull(menu.Items("trayOpen"))
            Assert.NotNull(menu.Items("trayShare"))
            Assert.NotNull(menu.Items("trayBroadcasts"))
            Assert.NotNull(menu.Items("trayLive"))
            Assert.NotNull(menu.Items("trayLiveStop"))
            Assert.NotNull(menu.Items("trayScheduled"))
            Assert.Equal(Localization.T("Операции по расписанию"), menu.Items("trayScheduled").Text)
            Assert.NotNull(menu.Items("trayPause"))
            Assert.NotNull(menu.Items("trayExchange"))
            Assert.NotNull(menu.Items("traySettings"))
            Assert.NotNull(menu.Items("trayDescription"))
            Assert.NotNull(menu.Items("trayStopSharing"))
            Assert.NotNull(menu.Items("trayViewer"))
            Assert.NotNull(menu.Items("trayExit"))

            ' Set B (scheduling-only, no viewer, not on air)
            Dim schedOnlySnap As ManagerSnapshot = MakeSnapshot(TrayState.Idle, broadcasts:=False, exchangeInstalled:=False, onAir:=False)
            TrayContext.ApplyTrayMenu(menu, schedOnlySnap,
                                      sharingInstalled:=False, serverFeaturesOn:=False,
                                      liveOffered:=False, liveRunning:=False, liveSource:="",
                                      clipboardOffered:=False, clipboardRunning:=False,
                                      scheduledOffered:=True, scheduledCount:=2, scheduledPaused:=False, scheduledHint:="",
                                      viewerPresent:=False)
            Assert.False(menu.Items("trayShare").Available)
            Assert.False(menu.Items("trayBroadcasts").Available)
            Assert.False(menu.Items("trayLive").Available)
            Assert.False(menu.Items("trayLiveStop").Available)
            Assert.True(menu.Items("trayScheduled").Available)
            Assert.True(menu.Items("trayPause").Available)
            Assert.False(menu.Items("trayExchange").Available)
            Assert.False(menu.Items("trayDescription").Available)
            Assert.False(menu.Items("trayStopSharing").Available)
            Assert.False(menu.Items("trayViewer").Available)

            ' On air + sharing + exchange + viewer
            Dim onAirSnap As ManagerSnapshot = MakeSnapshot(TrayState.OnAir, broadcasts:=True, exchangeInstalled:=True, onAir:=True)
            TrayContext.ApplyTrayMenu(menu, onAirSnap,
                                      sharingInstalled:=True, serverFeaturesOn:=True,
                                      liveOffered:=True, liveRunning:=True, liveSource:="Screen 1",
                                      clipboardOffered:=True, clipboardRunning:=False,
                                      scheduledOffered:=True, scheduledCount:=1, scheduledPaused:=True, scheduledHint:="",
                                      viewerPresent:=True)
            Assert.True(menu.Items("trayShare").Available)
            Assert.True(menu.Items("trayBroadcasts").Available)
            Assert.True(menu.Items("trayLive").Available)
            Assert.True(menu.Items("trayLiveStop").Available)
            Assert.Equal(Localization.TF("Идёт живая трансляция - {0}.", "Screen 1"), menu.Items("trayLive").Text)
            Assert.Equal(Localization.T("Возобновить расписание"), menu.Items("trayPause").Text)
            Assert.True(menu.Items("trayExchange").Available)
            Assert.True(menu.Items("trayStopSharing").Available)
            Assert.True(menu.Items("trayStopSharing").Enabled)
            Assert.True(menu.Items("trayViewer").Available)
        End Using
    End Sub

    ''' <summary>UI-SIZING section 8: the tray menu is the system-menu variant - neither the menu nor a row sets a font of
    ''' its own, and every row that does something has an accessible name.</summary>
    <Fact>
    Public Sub Tray_menu_rows_keep_the_system_menu_font_and_have_a_name()
        Using menu As ContextMenuStrip = TrayContext.CreateMenuShellForTests()
            Assert.Equal(SystemFonts.MenuFont, menu.Font)
            For Each item As ToolStripItem In menu.Items
                Assert.Equal(menu.Font, item.Font)
                If TypeOf item Is ToolStripMenuItem Then Assert.False(String.IsNullOrEmpty(item.AccessibilityObject.Name), item.Name)
            Next
        End Using
    End Sub

    <Fact>
    Public Sub Tray_tooltip_is_suppressed_while_context_menu_is_open_and_restored_after()
        Assert.Equal("", TrayContext.ResolveTrayTooltipText(menuOpen:=True, text:="Share Manager - Fast Media Sorter & Sharing"))
        Assert.Equal("Share Manager - Fast Media Sorter & Sharing",
                     TrayContext.ResolveTrayTooltipText(menuOpen:=False, text:="Share Manager - Fast Media Sorter & Sharing"))
        Assert.Equal("", TrayContext.ResolveTrayTooltipText(menuOpen:=False, text:=Nothing))
    End Sub

    Private Shared Function MakeSnapshot(tray As TrayState, broadcasts As Boolean, exchangeInstalled As Boolean, onAir As Boolean) As ManagerSnapshot
        Dim parts As New Dictionary(Of String, SnapshotPart)(StringComparer.Ordinal) From {
            {"sharing", New SnapshotPart With {.Id = "sharing", .Mark = OverviewMark.Working}}
        }
        Return New ManagerSnapshot(
            DateTime.Now, Nothing, Array.Empty(Of DiagnosticLine)(), parts,
            New SharingCounters With {.Running = True, .Reachable = True}, New StepFacts(),
            "", tray, 0, OverviewMark.Working, False, 1, onAir, If(onAir, "Screen 1", ""),
            New ScheduledHeadFact(), broadcasts, exchangeInstalled, ExchangeRunKind.ServiceRunning,
            Array.Empty(Of DiagnosticLine)())
    End Function

End Class
