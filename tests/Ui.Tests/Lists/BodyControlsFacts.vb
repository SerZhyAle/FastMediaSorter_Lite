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
    Public Sub PathBar_preserves_underscores_in_crumb_buttons_and_menus()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim crumbs As PathCrumb() = {
                    New PathCrumb("C:\", "C:\"),
                    New PathCrumb("C:\first_dir", "first_dir"),
                    New PathCrumb("C:\first_dir\second_dir", "second_dir"),
                    New PathCrumb("C:\first_dir\second_dir\sub_alpha", "sub_alpha"),
                    New PathCrumb("C:\first_dir\second_dir\sub_alpha\a_b_c", "a_b_c")
                }
                Dim spec As New PathBarSpec(
                    Function() crumbs,
                    Function(p) Task.FromResult(Of String)(Nothing)) With {
                    .Siblings = Function(p, ct) Task.FromResult(New PathCrumb() {New PathCrumb(p & "\sib_one", "sib_one")})
                }
                Dim bar As New KitPathBar(spec, host) With {.VerticalAlignment = VerticalAlignment.Top}
                Dim win = ListTestHost.ShowElement(bar, 220, 120)
                Try
                    win.UpdateLayout()
                    Dim crumbsPanel = TryCast(bar.Template.FindName("PART_Crumbs", bar), StackPanel)
                    Assert.NotNull(crumbsPanel)

                    Dim overflowBtn = crumbsPanel.Children.OfType(Of Button)().FirstOrDefault(
                        Function(b) String.Equals(System.Windows.Automation.AutomationProperties.GetAutomationId(b), "path-overflow", StringComparison.Ordinal))
                    Assert.NotNull(overflowBtn)
                    Assert.NotNull(overflowBtn.ContextMenu)
                    Dim overflowTexts As New List(Of String)()
                    For Each mi As MenuItem In overflowBtn.ContextMenu.Items.OfType(Of MenuItem)()
                        Dim tb = TryCast(mi.Header, TextBlock)
                        Assert.NotNull(tb)
                        overflowTexts.Add(tb.Text)
                        Assert.Equal(tb.Text, UIElementAutomationPeer.CreatePeerForElement(mi).GetName())
                    Next
                    Assert.NotEmpty(overflowTexts)

                    Dim crumbButtons = crumbsPanel.Children.OfType(Of Button)().
                        Where(Function(b) Not Object.ReferenceEquals(b, overflowBtn) AndAlso TypeOf b.Content Is TextBlock).ToArray()
                    Assert.NotEmpty(crumbButtons)
                    Dim visibleTexts As New List(Of String)()
                    For Each btn As Button In crumbButtons
                        Dim tb = DirectCast(btn.Content, TextBlock)
                        visibleTexts.Add(tb.Text)
                        Assert.Equal(tb.Text, UIElementAutomationPeer.CreatePeerForElement(btn).GetName())
                    Next

                    Assert.Equal(crumbs.Select(Function(c) c.Caption).ToArray(), overflowTexts.Concat(visibleTexts).ToArray())
                    Assert.Contains("sub_alpha", overflowTexts.Concat(visibleTexts))
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    ''' <summary>FMSWIN-1091: ReloadRoots preserves expanded state across multiple levels, keeps selection,
    ''' avoids collapsing on child-refresh failure, drops removed/leaf subtrees, and skips collapsed roots.</summary>
    <Fact>
    Public Sub Tree_reload_preserves_expanded_nodes_selection_and_refreshes_children()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim notice As Action = Nothing
                Dim reloaded As Boolean = False
                Dim failDevicesOnReload As Boolean = False
                Dim collapsedCalls As Integer = 0
                Dim becomesLeafCalls As Integer = 0
                Dim localReloadGate As New TaskCompletionSource(Of TreeNodeSpec())(TaskCreationOptions.RunContinuationsAsynchronously)
                Dim driveCReloadDone As Integer = 0
                Dim devicesReloadFailed As Integer = 0

                Dim treeSpec As New TreeSpec(
                    "reload-tree",
                    Function()
                        If Not reloaded Then
                            Return {
                                New TreeNodeSpec("local", "Local v1", "device.computer") With {.HasChildren = True},
                                New TreeNodeSpec("devices", "Devices", "content.devices") With {.HasChildren = True},
                                New TreeNodeSpec("collapsed", "Collapsed", "source.resource") With {.HasChildren = True},
                                New TreeNodeSpec("becomesLeaf", "BecomesLeaf", "content.folder") With {.HasChildren = True},
                                New TreeNodeSpec("ephemeral", "Ephemeral", "content.folder")
                            }
                        End If
                        Return {
                            New TreeNodeSpec("local", "Local v2", "device.computer") With {.HasChildren = True},
                            New TreeNodeSpec("devices", "Devices", "content.devices") With {.HasChildren = True},
                            New TreeNodeSpec("collapsed", "Collapsed", "source.resource") With {.HasChildren = True},
                            New TreeNodeSpec("becomesLeaf", "BecomesLeaf", "content.folder") With {.HasChildren = False}
                        }
                    End Function,
                    Function(id, cancel)
                        Select Case id
                            Case "local"
                                If Not reloaded Then
                                    Return Task.FromResult({
                                        New TreeNodeSpec("driveC", "C:", "system.storage") With {.HasChildren = True}
                                    })
                                End If
                                Return localReloadGate.Task
                            Case "driveC"
                                If Not reloaded Then
                                    Return Task.FromResult({New TreeNodeSpec("sub1", "Sub 1", "content.folder")})
                                End If
                                System.Threading.Interlocked.Increment(driveCReloadDone)
                                Return Task.FromResult({
                                    New TreeNodeSpec("sub1", "Sub 1", "content.folder"),
                                    New TreeNodeSpec("sub2", "Sub 2", "content.folder")
                                })
                            Case "devices"
                                If failDevicesOnReload Then
                                    System.Threading.Interlocked.Increment(devicesReloadFailed)
                                    Throw New InvalidOperationException("offline")
                                End If
                                Return Task.FromResult({New TreeNodeSpec("dev1", "Phone", "content.devices")})
                            Case "collapsed"
                                System.Threading.Interlocked.Increment(collapsedCalls)
                                Return Task.FromResult({New TreeNodeSpec("hidden1", "Hidden", "content.folder")})
                            Case "becomesLeaf"
                                System.Threading.Interlocked.Increment(becomesLeafCalls)
                                Return Task.FromResult({New TreeNodeSpec("leafChild", "Leaf Child", "content.folder")})
                            Case Else
                                Return Task.FromResult(Array.Empty(Of TreeNodeSpec)())
                        End Select
                    End Function) With {
                    .Subscribe = Function(cb)
                                     notice = cb
                                     Return New ReloadSubscription()
                                 End Function
                }

                Dim tree As New KitTree(treeSpec, New FixtureSession(), host)
                Dim win = ListTestHost.ShowElement(tree, 300, 400)
                Try
                    Assert.NotNull(notice)
                    ListTestHost.WaitFor(tree.ExpandAsync("local"), win.Dispatcher)
                    ListTestHost.WaitFor(tree.ExpandAsync("driveC"), win.Dispatcher)
                    ListTestHost.WaitFor(tree.ExpandAsync("devices"), win.Dispatcher)
                    ListTestHost.WaitFor(tree.ExpandAsync("becomesLeaf"), win.Dispatcher)
                    Assert.Equal(1, becomesLeafCalls)

                    tree.SelectedId = "driveC"
                    ListTestHost.Pump(win.Dispatcher)
                    Dim selectedChanges As Integer = 0
                    AddHandler tree.SelectedChanged, Sub(s, e) selectedChanges += 1

                    reloaded = True
                    failDevicesOnReload = True
                    notice()
                    ' Wait for the dispatched ReloadRoots call to run while localReloadGate is still pending.
                    PumpUntil(win.Dispatcher, Function() tree.VisibleNodes.Any(Function(n) n.Id = "local" AndAlso n.Caption = "Local v2"))

                    ' Provisional children remain visible and expanded before async child refresh finishes.
                    Assert.True(tree.VisibleNodes.First(Function(n) n.Id = "local").IsExpanded)
                    Assert.True(tree.VisibleNodes.First(Function(n) n.Id = "driveC").IsExpanded)
                    Assert.Contains(tree.VisibleNodes, Function(n) n.Id = "sub1")
                    Assert.Contains(tree.VisibleNodes, Function(n) n.Id = "dev1")
                    Assert.DoesNotContain(tree.VisibleNodes, Function(n) n.Id = "ephemeral")
                    Assert.False(tree.VisibleNodes.First(Function(n) n.Id = "becomesLeaf").IsExpanded)
                    Assert.DoesNotContain(tree.VisibleNodes, Function(n) n.Id = "leafChild")
                    Assert.Equal("driveC", tree.SelectedId)
                    Assert.Equal(0, selectedChanges)

                    ' Release local refresh and wait for both driveC refresh and failing devices refresh.
                    localReloadGate.TrySetResult({
                        New TreeNodeSpec("driveC", "C: (OS)", "system.storage") With {.HasChildren = True},
                        New TreeNodeSpec("driveD", "D:", "source.removable")
                    })
                    PumpUntil(win.Dispatcher,
                              Function() System.Threading.Volatile.Read(driveCReloadDone) >= 1 AndAlso
                                         System.Threading.Volatile.Read(devicesReloadFailed) >= 1 AndAlso
                                         tree.VisibleNodes.Any(Function(n) n.Id = "sub2"))

                    Assert.Equal("Local v2", tree.VisibleNodes.First(Function(n) n.Id = "local").Caption)
                    Assert.True(tree.VisibleNodes.First(Function(n) n.Id = "local").IsExpanded)
                    Assert.Equal("C: (OS)", tree.VisibleNodes.First(Function(n) n.Id = "driveC").Caption)
                    Assert.True(tree.VisibleNodes.First(Function(n) n.Id = "driveC").IsExpanded)
                    Assert.Contains(tree.VisibleNodes, Function(n) n.Id = "driveD")
                    Assert.Contains(tree.VisibleNodes, Function(n) n.Id = "sub1")
                    Assert.Contains(tree.VisibleNodes, Function(n) n.Id = "sub2")
                    Assert.True(tree.VisibleNodes.First(Function(n) n.Id = "devices").IsExpanded)
                    Assert.Contains(tree.VisibleNodes, Function(n) n.Id = "dev1")
                    Assert.False(tree.VisibleNodes.First(Function(n) n.Id = "collapsed").IsExpanded)
                    Assert.Equal(0, collapsedCalls)
                    Assert.Equal(1, becomesLeafCalls)
                    Assert.Equal("driveC", tree.SelectedId)
                    Assert.Equal(0, selectedChanges)
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    ''' <summary>FMSWIN-1091: Stale child-refresh completions from an earlier ReloadRoots are ignored,
    ''' and collapsing a node while its refresh is in flight keeps it collapsed.</summary>
    <Fact>
    Public Sub Tree_reload_ignores_stale_refresh_and_respects_user_collapse_mid_reload()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim notice As Action = Nothing
                Dim callNum As Integer = 0
                Dim gate1 As New TaskCompletionSource(Of TreeNodeSpec())(TaskCreationOptions.RunContinuationsAsynchronously)
                Dim gate3 As New TaskCompletionSource(Of TreeNodeSpec())(TaskCreationOptions.RunContinuationsAsynchronously)
                Dim gate3Entered As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)

                Dim treeSpec As New TreeSpec(
                    "reload-race-tree",
                    Function() {New TreeNodeSpec("local", "Local", "device.computer") With {.HasChildren = True}},
                    Function(id, cancel)
                        Dim n = System.Threading.Interlocked.Increment(callNum)
                        Select Case n
                            Case 1
                                Return Task.FromResult({New TreeNodeSpec("oldChild", "Old", "content.folder")})
                            Case 2
                                Return gate1.Task
                            Case 3
                                Return Task.FromResult({New TreeNodeSpec("v2Child", "V2", "content.folder")})
                            Case 4
                                gate3Entered.TrySetResult(True)
                                Return gate3.Task
                            Case Else
                                Return Task.FromResult(Array.Empty(Of TreeNodeSpec)())
                        End Select
                    End Function) With {
                    .Subscribe = Function(cb)
                                     notice = cb
                                     Return New ReloadSubscription()
                                 End Function
                }

                Dim tree As New KitTree(treeSpec, New FixtureSession(), host)
                Dim win = ListTestHost.ShowElement(tree, 300, 400)
                Try
                    ListTestHost.WaitFor(tree.ExpandAsync("local"), win.Dispatcher)
                    Assert.Contains(tree.VisibleNodes, Function(n) n.Id = "oldChild")

                    ' Reload #1 blocks on gate1; reload #2 supersedes it with v2Child.
                    notice()
                    PumpUntil(win.Dispatcher, Function() System.Threading.Volatile.Read(callNum) >= 2)
                    notice()
                    PumpUntil(win.Dispatcher, Function() tree.VisibleNodes.Any(Function(n) n.Id = "v2Child"))

                    ' Completing the stale reload #1 must not overwrite v2Child.
                    gate1.TrySetResult({New TreeNodeSpec("staleChild", "Stale", "content.folder")})
                    ListTestHost.WaitFor(Task.Delay(50), win.Dispatcher)
                    Assert.True(tree.VisibleNodes.First(Function(n) n.Id = "local").IsExpanded)
                    Assert.Contains(tree.VisibleNodes, Function(n) n.Id = "v2Child")
                    Assert.DoesNotContain(tree.VisibleNodes, Function(n) n.Id = "staleChild")

                    ' Reload #3 blocks on gate3; collapsing while pending must keep local collapsed.
                    notice()
                    PumpUntil(win.Dispatcher, Function() gate3Entered.Task.IsCompleted)
                    tree.Collapse("local")
                    gate3.TrySetResult({New TreeNodeSpec("afterCollapse", "After", "content.folder")})
                    ListTestHost.WaitFor(Task.Delay(50), win.Dispatcher)
                    Assert.False(tree.VisibleNodes.First(Function(n) n.Id = "local").IsExpanded)
                    Assert.DoesNotContain(tree.VisibleNodes, Function(n) n.Id = "afterCollapse")
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    Private NotInheritable Class ReloadSubscription
        Implements IDisposable
        Public Sub Dispose() Implements IDisposable.Dispose
        End Sub
    End Class

    Private Shared Sub PumpUntil(dispatcher As System.Windows.Threading.Dispatcher, ready As Func(Of Boolean), Optional timeoutSeconds As Integer = 5)
        Dim deadline As DateTime = DateTime.UtcNow.AddSeconds(timeoutSeconds)
        While Not ready() AndAlso DateTime.UtcNow < deadline
            ListTestHost.Pump(dispatcher)
            System.Threading.Thread.Sleep(5)
        End While
        ListTestHost.Pump(dispatcher)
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
