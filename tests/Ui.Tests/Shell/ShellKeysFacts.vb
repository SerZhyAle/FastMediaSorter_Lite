Option Strict On

Imports System.Windows
Imports System.Windows.Input
Imports Fms.UiKit.Model
Imports Fms.UiKit.Shell
Imports Ui.Tests.Fixtures
Imports Ui.Tests.ShellTests
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class ShellKeysFacts

    <Fact>
    Public Sub NextRegion_Wraps_And_SkipsAbsentStatus()
        Dim all = New ShellRegion() {ShellRegion.Tree, ShellRegion.Page, ShellRegion.Status}
        Assert.Equal(ShellRegion.Tree, ShellKeys.NextRegion(ShellRegion.Status, all, forward:=True))
        Assert.Equal(ShellRegion.Status, ShellKeys.NextRegion(ShellRegion.Tree, all, forward:=False))
        Assert.Equal(ShellRegion.Page, ShellKeys.NextRegion(ShellRegion.Page, {ShellRegion.Page}, forward:=True))

        Dim noStatus = New ShellRegion() {ShellRegion.Tree, ShellRegion.Page}
        Assert.Equal(ShellRegion.Tree, ShellKeys.NextRegion(ShellRegion.Page, noStatus, forward:=True))
    End Sub

    <Fact>
    Public Sub Escape_Modeless_F1_And_Modal()
        Sta.Run(
            Sub()
                KitApp.CloseAll()
                Dim host As New ShellFixtureHost()
                Dim stub As New StubPageBody With {.HasCollapsibleGroups = True, .AllExpanded = True, .AllCollapsed = False}
                PageHost.RegisterBody(GetType(SettingsPage), Function(p, c, s, h) stub)

                Dim p1 As New PageNode("p1", "Page 1", "app.info") With {.Content = Function() New SettingsPage()}
                Dim spec As New WindowSpec("keys-win", Function() "Keys", Function() NavTree.Single(p1)) With {.HelpSurface = "settings"}
                KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))
                Dim w As KitWindow = KitApp.OpenWindow(spec, IntPtr.Zero)
                w.Left = -32000
                Try
                    Dim src As PresentationSource = PresentationSource.FromVisual(w)
                    Assert.NotNull(src)

                    ' Escape on modeless: handled, window stays open
                    Dim escArgs As New KeyEventArgs(Keyboard.PrimaryDevice, src, 0, Key.Escape) With {.RoutedEvent = UIElement.KeyDownEvent}
                    Assert.True(ShellKeys.Handle(w, escArgs))
                    Assert.Contains(w, KitApp.OpenWindows)

                    ' F1 opens the page's help row, <surface>.<page id>
                    Dim f1Args As New KeyEventArgs(Keyboard.PrimaryDevice, src, 0, Key.F1) With {.RoutedEvent = UIElement.KeyDownEvent}
                    Assert.True(ShellKeys.Handle(w, f1Args))
                    Assert.Single(host.HelpCalls)
                    Assert.Equal("settings.p1", host.HelpCalls(0).Item1)
                    Assert.Null(host.HelpCalls(0).Item2)

                    ' CollapseAll / ExpandAll guards
                    Assert.True(w.HeaderControl.CanCollapseAll)
                    w.HeaderControl.CollapseAll()
                    Assert.Equal(1, stub.SetAllGroupsCalls)
                    Assert.False(w.HeaderControl.CanCollapseAll)
                    Assert.True(w.HeaderControl.CanExpandAll)
                Finally
                    w.Close()
                End Try

                ' Escape on modal closes window and returns Nothing
                Dim modalSpec As New WindowSpec("keys-modal", Function() "M",
                    Function() NavTree.Single(New PageNode("m", "M", "app.info") With {
                        .Content = Function() New CustomPage With {
                            .Create = Function(sess)
                                          Dim b As New System.Windows.Controls.Border()
                                          AddHandler b.Loaded,
                                              Sub(s, e)
                                                  Dim win = TryCast(Window.GetWindow(b), KitWindow)
                                                  Dim src = PresentationSource.FromVisual(win)
                                                  Dim esc = New KeyEventArgs(Keyboard.PrimaryDevice, src, 0, Key.Escape) With {.RoutedEvent = UIElement.KeyDownEvent}
                                                  ShellKeys.Handle(win, esc)
                                              End Sub
                                          Return b
                                      End Function
                        }
                    })) With {.Kind = WindowKind.SinglePage, .Modal = True}
                Dim res = KitApp.OpenModal(modalSpec, IntPtr.Zero)
                Assert.Null(res)
            End Sub)
    End Sub

End Class
