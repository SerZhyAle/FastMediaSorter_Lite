Option Strict On

Imports System.Linq
Imports System.Windows
Imports System.Windows.Automation.Peers
Imports System.Windows.Automation.Provider
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell
Imports Ui.Tests.Fixtures
Imports Ui.Tests.ShellTests
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class ShellPeersFacts

    <Fact>
    Public Sub Peers_ExposeSelection_JumpInvoke_HeadingText_And_StatusLiveRegion()
        Sta.Run(
            Sub()
                KitApp.CloseAll()
                ShellSample.Reset()
                Dim host As New ShellFixtureHost()
                PageHost.RegisterBody(GetType(SettingsPage), Function(p, c, s, h) New StubPageBody(p, c))
                Dim cat = ShellSample.Catalog()
                KitApp.EnsureForTest(host, cat)
                Dim w As KitWindow = KitApp.OpenWindow(cat.Windows(0), IntPtr.Zero)
                w.Left = -32000
                Try
                    w.Navigate("overview")
                    Dim jumpRow = w.Rail.Rows.First(Function(r) r.Id = "scheduled")
                    w.Rail.SelectedItem = jumpRow

                    Dim railPeer = DirectCast(UIElementAutomationPeer.CreatePeerForElement(w.Rail), NavRailPeer)
                    Assert.Equal("nav", railPeer.GetAutomationId())
                    Assert.Equal(host.Strings.NavigationName, railPeer.GetName())
                    Assert.Equal(AutomationControlType.List, railPeer.GetAutomationControlType())

                    Dim overviewRow = w.Rail.Rows.First(Function(r) r.Id = "overview")
                    Dim overviewPeer = New NavRailItemPeer(overviewRow, railPeer)
                    Dim selProvider = TryCast(overviewPeer.GetPattern(PatternInterface.SelectionItem), ISelectionItemProvider)
                    Assert.NotNull(selProvider)
                    Assert.True(selProvider.IsSelected)

                    Dim jumpPeer = New NavRailItemPeer(jumpRow, railPeer)
                    Assert.Null(jumpPeer.GetPattern(PatternInterface.SelectionItem))
                    Dim invProvider = TryCast(jumpPeer.GetPattern(PatternInterface.Invoke), IInvokeProvider)
                    Assert.NotNull(invProvider)
                    Assert.Equal(jumpRow.Caption & ", " & host.Strings.OpensWindow, jumpPeer.GetName())

                    Dim jumps As Integer = 0
                    AddHandler w.Rail.JumpRequested, Sub(s, e) jumps += 1
                    invProvider.Invoke()
                    Assert.Equal(1, jumps)

                    Dim headingRow = w.Rail.Rows.First(Function(r) r.Kind = RailRowKind.Heading)
                    Dim headingPeer = New NavRailItemPeer(headingRow, railPeer)
                    Assert.Equal(AutomationControlType.ListItem, headingPeer.GetAutomationControlType())
                    Assert.Null(headingPeer.GetPattern(PatternInterface.SelectionItem))
                    Dim expandProvider = TryCast(headingPeer.GetPattern(PatternInterface.ExpandCollapse), IExpandCollapseProvider)
                    Assert.NotNull(expandProvider)
                    Assert.Equal(System.Windows.Automation.ExpandCollapseState.Expanded, expandProvider.ExpandCollapseState)
                    expandProvider.Collapse()
                    Dim collapsedHeadingRow = w.Rail.Rows.First(Function(r) r.Id = headingRow.Id)
                    Assert.False(collapsedHeadingRow.IsExpanded)
                    Dim collapsedPeer = New NavRailItemPeer(collapsedHeadingRow, railPeer)
                    Dim collapsedProvider = DirectCast(collapsedPeer.GetPattern(PatternInterface.ExpandCollapse), IExpandCollapseProvider)
                    Assert.Equal(System.Windows.Automation.ExpandCollapseState.Collapsed, collapsedProvider.ExpandCollapseState)
                    collapsedProvider.Expand()
                    Assert.True(w.Rail.Rows.First(Function(r) r.Id = headingRow.Id).IsExpanded)

                    Dim staticHeadingRow = New NavRailRow(RailRowKind.Heading, "static-h", "Static") With {.IsCollapsible = False}
                    Dim staticPeer = New NavRailItemPeer(staticHeadingRow, railPeer)
                    Assert.Equal(AutomationControlType.Text, staticPeer.GetAutomationControlType())
                    Assert.Null(staticPeer.GetPattern(PatternInterface.SelectionItem))
                    Assert.Null(staticPeer.GetPattern(PatternInterface.ExpandCollapse))

                    Dim statusPeer = DirectCast(UIElementAutomationPeer.CreatePeerForElement(w.StatusBandControl), StatusBandPeer)
                    Assert.Equal("status", statusPeer.GetAutomationId())
                    Assert.Equal(ShellSample.Status.Text, statusPeer.GetName())
                    Dim liveBefore As Integer = statusPeer.LiveRegionCount
                    w.Session.Notify("Updated status", Tone.Info)
                    Assert.Equal(liveBefore + 1, statusPeer.LiveRegionCount)
                    Assert.Equal("Updated status", statusPeer.GetName())
                Finally
                    KitApp.CloseAll()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub NavRailItemPeer_HelpText_MatchesDetailText_And_PrefersReason()
        Sta.Run(
            Sub()
                Dim rail As New NavRail()
                Dim railPeer = DirectCast(UIElementAutomationPeer.CreatePeerForElement(rail), NavRailPeer)

                Dim sameRow = New NavRailRow(RailRowKind.Hit, "hit.same", "Порт") With {
                    .DetailPage = "Сервер обмена",
                    .DetailGroup = "Сервер обмена"
                }
                Assert.Equal("Сервер обмена", New NavRailItemPeer(sameRow, railPeer).GetHelpText())

                Dim diffRow = New NavRailRow(RailRowKind.Hit, "hit.diff", "Адрес") With {
                    .DetailPage = "Сервер обмена",
                    .DetailGroup = "Сеть"
                }
                Assert.Equal("Сервер обмена " & ChrW(&HB7) & " Сеть", New NavRailItemPeer(diffRow, railPeer).GetHelpText())

                Dim pageRow = New NavRailRow(RailRowKind.Hit, "hit.page", "Основные")
                Assert.Equal("", New NavRailItemPeer(pageRow, railPeer).GetHelpText())

                Dim reasonRow = New NavRailRow(RailRowKind.Hit, "hit.reason", "Порт") With {
                    .DetailPage = "Сервер обмена",
                    .DetailGroup = "Сеть",
                    .Reason = "Отключено"
                }
                Assert.Equal("Отключено", New NavRailItemPeer(reasonRow, railPeer).GetHelpText())
            End Sub)
    End Sub

End Class
