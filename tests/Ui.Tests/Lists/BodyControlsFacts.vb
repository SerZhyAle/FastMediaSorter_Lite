Option Strict On

Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation.Peers
Imports System.Windows.Controls
Imports Sza.UiKit.Controls
Imports Sza.UiKit.Lists
Imports Sza.UiKit.Model
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class BodyControlsFacts

    <Fact>
    Public Sub Tree_loads_children_once_handles_error_reveals_grandchild_and_mirrors_in_arabic()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim childrenCalls As Integer = 0
                Dim failBad As Boolean = True
                Dim treeSpec As New TreeSpec(
                    "places-tree",
                    Function() {
                        New TreeNodeSpec("root", "Root", "nav.folder") With {.HasChildren = True},
                        New TreeNodeSpec("broken", "Broken", "nav.folder") With {.HasChildren = True}
                    },
                    Function(id, cancel)
                        If id = "broken" AndAlso failBad Then
                            Throw New InvalidOperationException("offline")
                        End If
                        If id = "root" Then
                            childrenCalls += 1
                            Return Task.FromResult({New TreeNodeSpec("child", "Child", "nav.folder") With {.HasChildren = True}})
                        End If
                        If id = "child" Then
                            Return Task.FromResult({New TreeNodeSpec("grandchild", "Grandchild", "nav.folder")})
                        End If
                        Return Task.FromResult(Array.Empty(Of TreeNodeSpec)())
                    End Function)

                Dim tree As New KitTree(treeSpec, New FixtureSession(), host)
                Dim win = ListTestHost.ShowElement(tree, 300, 400)
                Try
                    ' Expanding root calls Children once; collapsing and re-expanding does not call again
                    Dim t1 = tree.ExpandAsync("root")
                    ListTestHost.WaitFor(t1, win.Dispatcher)
                    Assert.True(t1.Result)
                    Assert.Equal(1, childrenCalls)

                    tree.Collapse("root")
                    Dim t2 = tree.ExpandAsync("root")
                    ListTestHost.WaitFor(t2, win.Dispatcher)
                    Assert.Equal(1, childrenCalls)

                    ' Throwing Children leaves node collapsed
                    Dim tBroken = tree.ExpandAsync("broken")
                    ListTestHost.WaitFor(tBroken, win.Dispatcher)
                    Assert.False(tBroken.Result)

                    ' Reveal grandchild expands its parents
                    Dim tRev = tree.RevealAsync("grandchild")
                    ListTestHost.WaitFor(tRev, win.Dispatcher)
                    Assert.True(tRev.Result)
                    Assert.Equal("grandchild", tree.SelectedId)
                    Assert.Contains(tree.VisibleNodes, Function(n) n.Id = "grandchild")
                Finally
                    win.Close()
                End Try

                ' Arabic RTL places expander on the right edge of the node
                Dim arHost = ListTestHost.EnsureHost()
                arHost.IsRightToLeft = True
                Dim rtlTree As New KitTree(treeSpec, New FixtureSession(), arHost)
                Dim rtlWin = ListTestHost.ShowElement(rtlTree, 300, 400)
                Try
                    rtlWin.UpdateLayout()
                    Assert.Equal(FlowDirection.RightToLeft, rtlTree.FlowDirection)
                    Dim rowEl = rtlTree.FindRowElement("root")
                    Assert.NotNull(rowEl)
                    Dim rowPeer = UIElementAutomationPeer.CreatePeerForElement(rowEl)
                    Assert.NotNull(rowPeer)
                    Assert.Equal("Root", rowPeer.GetName())
                    Dim expBtn = KitListBox.FindVisualChild(Of Button)(rowEl)
                    Assert.NotNull(expBtn)
                    Dim pt = expBtn.TransformToAncestor(rtlWin).Transform(New Point(0, 0))
                    Assert.True(pt.X > rtlWin.ActualWidth * 0.5, $"Expected RTL expander on right side; x={pt.X}, width={rtlWin.ActualWidth}")
                Finally
                    rtlWin.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub PathBar_collapses_overflow_crumbs_and_shows_error_on_refused_Go()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim crumbs = Enumerable.Range(1, 12).
                    Select(Function(i) New PathCrumb("C:\Dir" & i.ToString(), "Folder" & i.ToString())).ToArray()
                Dim spec As New PathBarSpec(
                    Function() crumbs,
                    Function(p) Task.FromResult(If(p = "bad", "Путь не найден.", Nothing)))
                Dim bar As New KitPathBar(spec, host) With {.VerticalAlignment = VerticalAlignment.Top}
                Dim win = ListTestHost.ShowElement(bar, 300, 120)
                Try
                    win.UpdateLayout()
                    Assert.True(bar.HasOverflowMenu)
                    Assert.True(bar.CollapsedCrumbCount > 0)
                    Assert.True(bar.VisibleCrumbCount >= 1)

                    Dim errTask = bar.SubmitPathAsync("bad")
                    ListTestHost.WaitFor(errTask, win.Dispatcher)
                    Assert.Equal("Путь не найден.", bar.ErrorMessage)
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Split_clamps_ratio_and_hides_second_pane()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim first As New Border()
                Dim second As New Border()
                Dim split As New KitSplit With {
                    .First = first,
                    .Second = second,
                    .Ratio = 2.0
                }
                Assert.Equal(0.9, split.Ratio)
                split.Ratio = -1.0
                Assert.Equal(0.1, split.Ratio)

                Dim win = ListTestHost.ShowElement(split, 600, 300)
                Try
                    split.SecondVisible = False
                    ListTestHost.Pump(win.Dispatcher)
                    win.UpdateLayout()
                    Assert.True(Math.Abs(first.ActualWidth - 600.0) <= 1.5, $"First width={first.ActualWidth}")
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

End Class
