Option Strict On

Imports System.Diagnostics
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Automation.Peers
Imports System.Windows.Controls
Imports System.Windows.Controls.Primitives
Imports Sza.UiKit.Controls
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Rows
Imports Ui.Tests.Fixtures
Imports Ui.Tests.Rows
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class PageBodyFacts

    <Fact>
    Public Sub SettingsPageBody_supports_lazy_groups_reveal_collapse_pair_active_close_and_drafts()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                Dim session As New FakeSession()
                Dim autoplay As Boolean = True
                Dim readCount As Integer = 0
                Dim showThird As Boolean = True
                Dim textVal As String = "stored"
                Dim draftFlag As Boolean = False
                Dim pageState As Availability = Availability.Ready

                Dim g1 As New SettingGroup("g1", "Playback") With {
                    .InitiallyOpen = True,
                    .Rows = New SettingBase() {
                        New BoolSetting("r1", "Row 1") With {
                            .Read = Function()
                                        readCount += 1
                                        Return autoplay
                                    End Function,
                            .Write = Sub(v)
                                         autoplay = v
                                         showThird = v
                                     End Sub
                        },
                        New TextSetting("r2", "Row 2") With {
                            .Read = Function() textVal,
                            .Write = Sub(v) textVal = v
                        },
                        New BoolSetting("r3", "Row 3") With {
                            .VisibleWhen = Function() showThird,
                            .Read = Function() True,
                            .Write = Sub(v)
                                     End Sub
                        }
                    }
                }

                Dim g2 As New SettingGroup("g2", "Panel") With {
                    .InitiallyOpen = False,
                    .Rows = New SettingBase() {
                        New BoolSetting("r4", "Row 4") With {
                            .Read = Function() False,
                            .Write = Sub(v)
                                     End Sub
                        },
                        New BoolSetting("r5", "Row 5") With {
                            .Apply = ApplyMode.Draft,
                            .DraftSet = "d1",
                            .Read = Function() draftFlag,
                            .Write = Sub(v)
                                     End Sub
                        },
                        New BoolSetting("r6", "Row 6") With {
                            .Read = Function() False,
                            .Write = Sub(v)
                                     End Sub
                        }
                    }
                }

                Dim sp As New SettingsPage With {
                    .State = Function() pageState,
                    .Groups = New SettingGroup() {g1, g2},
                    .DraftSets = New DraftSet() {
                        New DraftSet("d1", "Apply", Function(v) Task.FromResult(DraftResult.Applied))
                    }
                }
                Dim page As New PageNode("video", "Video", "media.video") With {
                    .Purpose = "Video settings",
                    .Content = Function() sp
                }
                Dim win As New WindowSpec("settings", Function() "Settings", Function() NavTree.Single(page))

                Dim bench As RowBench = RowBench.ShowPage(win, "video", 744.0, 600.0, host, session)
                Dim body As IPageBody = bench.Body

                ' 2 groups, 6 row models, only 3 row elements while g2 is closed
                Assert.Equal(2, bench.Groups.Count)
                Assert.Equal(6, bench.Groups.Sum(Function(g) g.Rows.Count))
                Assert.Equal(3, RowBench.Descendants(Of SettingRow)(body.Root).Count())

                ' Reveal row in closed group opens it for visit without changing CaptureState
                Assert.True(body.Reveal("r4"))
                Sta.PumpDispatcher()
                Assert.True(bench.Groups(1).IsOpen)
                Assert.False(body.CaptureState().Groups("g2"))
                Assert.False(body.Reveal("no_such_id"))

                ' Collapse pair
                body.SetAllGroups(False)
                Assert.True(body.AllCollapsed)
                Assert.False(body.AllExpanded)
                Dim captured As PageState = body.CaptureState()
                Assert.False(captured.Groups("g1"))
                Assert.False(captured.Groups("g2"))

                body.SetAllGroups(True)
                Assert.True(body.AllExpanded)
                Assert.False(body.AllCollapsed)
                bench.Relayout(744.0, 600.0)

                ' RestoreState reproduces group states
                body.RestoreState(captured)
                Assert.False(bench.Groups(0).IsOpen)
                Assert.False(bench.Groups(1).IsOpen)
                body.SetAllGroups(True)
                bench.Relayout(744.0, 600.0)

                ' Commit in row 1 hides row 3 without rebuilding row 2
                Dim row2Before As FrameworkElement = bench.Editor("r2")
                DirectCast(bench.Groups(0).Find("r1"), BoolRowModel).Checked = False
                Assert.False(bench.Groups(0).Find("r3").IsShown)
                Assert.Same(row2Before, bench.Editor("r2"))

                ' RefreshInPlace updates untouched row and skips row with uncommitted text
                Dim r2Model = DirectCast(bench.Groups(0).Find("r2"), TextRowModel)
                r2Model.Text = "typing"
                textVal = "external"
                autoplay = True
                body.RefreshInPlace().GetAwaiter().GetResult()
                Assert.Equal("typing", r2Model.Text)
                Assert.True(DirectCast(bench.Groups(0).Find("r1"), BoolRowModel).Checked)

                ' SetActive(False) defers RefreshInPlace until SetActive(True)
                body.SetActive(False)
                Dim readsBefore As Integer = readCount
                body.RefreshInPlace().GetAwaiter().GetResult()
                Assert.Equal(readsBefore, readCount)
                body.SetActive(True)
                Assert.True(readCount > readsBefore)

                ' Page Off state shows strip outside scroll viewer and disables rows
                pageState = Availability.Off("Page off", Nothing)
                body.RefreshInPlace().GetAwaiter().GetResult()
                Dim strip = RowBench.Descendants(Of KitStateStrip)(body.Root).First()
                Assert.Equal(Visibility.Visible, strip.Visibility)
                Assert.False(bench.Groups(0).Find("r1").IsEnabled)
                Assert.Null(RowBench.Descendants(Of KitStateStrip)(RowBench.Descendants(Of ScrollViewer)(body.Root).First()).FirstOrDefault(Function(s) Object.ReferenceEquals(s, strip)))

                ' HasPendingDraft & DiscardDrafts
                pageState = Availability.Ready
                body.RefreshInPlace().GetAwaiter().GetResult()
                DirectCast(bench.Groups(1).Find("r5"), BoolRowModel).Checked = True
                Assert.True(body.HasPendingDraft)
                body.DiscardDrafts()
                Assert.False(body.HasPendingDraft)
                Assert.True(body.ApplyDraftsAsync().GetAwaiter().GetResult())

                ' Close prevents further Read calls
                body.Close()
                Dim readsAfterClose As Integer = readCount
                body.RefreshInPlace().GetAwaiter().GetResult()
                Assert.Equal(readsAfterClose, readCount)

                ' KitRows with FrameDraft writes nothing on edit
                Dim frameWrites As Integer = 0
                Dim frameDraft As New DraftValues()
                Dim kr As New KitRows(New SettingGroup() {
                    New SettingGroup("fg", "Frame") With {
                        .InitiallyOpen = True,
                        .Rows = New SettingBase() {
                            New BoolSetting("fb", "Flag") With {
                                .Read = Function() False,
                                .Write = Sub(v) frameWrites += 1
                            }
                        }
                    }
                }, session, host) With {.FrameDraft = frameDraft}
                RowBench.LayoutElement(kr, 500.0, 300.0)
                Dim fbRow = DirectCast(kr.Stack.FindRow("fb"), BoolRowModel)
                fbRow.Checked = True
                Assert.Equal(0, frameWrites)
                Assert.True(frameDraft.Get(Of Boolean)("fb"))
                Assert.True(fbRow.IsPending)
                Assert.Null(fbRow.StateText)
            End Sub)
    End Sub

    ' The Share Manager overview: a check builds a new row descriptor on every pass and the descriptor captures the
    ' values of that pass, so the drawn row has to follow the new descriptor, and the page has to be told to re-read.
    <Fact>
    Public Sub SettingsPageBody_follows_a_live_page_and_a_kept_row_takes_the_new_descriptor()
        Sta.Run(
            Sub()
                Dim words As String = "not responding"
                Dim aim As String = "first"
                Dim ran As New List(Of String)()
                Dim changed As Action = Nothing
                Dim unsubscribed As Boolean = False
                Dim liveReads As Integer = 0

                Dim checks As Func(Of SettingBase()) =
                    Function()
                        Dim seenWords As String = words
                        Dim seenAim As String = aim
                        Return New SettingBase() {
                            New StateSetting("check", "Check") With {
                                .Text = Function() seenWords,
                                .Command = New KitCommand("check-act", "Fix",
                                                          Function(ctx)
                                                              ran.Add(seenAim)
                                                              Return Task.CompletedTask
                                                          End Function)
                            }
                        }
                    End Function

                Dim sp As New SettingsPage With {
                    .Groups = New SettingGroup() {
                        New SettingGroup("checks", "Checks") With {.InitiallyOpen = True, .DynamicRows = checks}
                    },
                    .Refresh = Function(token)
                                   liveReads += 1
                                   If liveReads = 1 Then
                                       words = "all works"
                                       aim = "second"
                                   End If
                                   Return Task.CompletedTask
                               End Function,
                    .Subscribe = Function(callback)
                                     changed = callback
                                     Return New ReleaseProbe(Sub() unsubscribed = True)
                                 End Function
                }
                Dim page As New PageNode("overview", "Overview", "media.video") With {
                    .Purpose = "Overview",
                    .Content = Function() sp
                }
                Dim win As New WindowSpec("manager", Function() "Manager", Function() NavTree.Single(page))

                Dim bench As RowBench = RowBench.ShowPage(win, "overview", 744.0, 600.0, New ShellFixtureHost(), New FakeSession())
                Dim body As IPageBody = bench.Body
                Dim row = DirectCast(bench.Groups(0).Find("check"), StateRowModel)
                Dim button = RowBench.Descendants(Of Button)(body.Root).Single(Function(b) AutomationProperties.GetAutomationId(b) = "check-act")
                Assert.NotNull(changed)
                Assert.Equal("not responding", row.Words)

                ' "Check again": the live read runs, the same row shows the new words, the same button runs the new command
                body.RefreshInPlace().GetAwaiter().GetResult()
                bench.Relayout(744.0, 600.0)
                Assert.Equal(1, liveReads)
                Assert.Same(row, bench.Groups(0).Find("check"))
                Assert.Equal("all works", row.Words)
                Assert.Same(button, RowBench.Descendants(Of Button)(body.Root).Single(Function(b) AutomationProperties.GetAutomationId(b) = "check-act"))
                button.RaiseEvent(New RoutedEventArgs(ButtonBase.ClickEvent))
                Sta.PumpDispatcher()
                Assert.Equal(New String() {"second"}, ran.ToArray())

                ' a change reported by the engine re-reads the rows and does not start a live read
                words = "stopped"
                changed.Invoke()
                changed.Invoke()
                Sta.PumpDispatcher()
                Assert.Equal("stopped", row.Words)
                Assert.Equal(1, liveReads)

                ' the same holds for the button after the group was closed and opened again
                body.SetAllGroups(False)
                bench.Relayout(744.0, 600.0)
                body.SetAllGroups(True)
                bench.Relayout(744.0, 600.0)
                aim = "third"
                changed.Invoke()
                Sta.PumpDispatcher()
                button = RowBench.Descendants(Of Button)(body.Root).Single(Function(b) AutomationProperties.GetAutomationId(b) = "check-act")
                button.RaiseEvent(New RoutedEventArgs(ButtonBase.ClickEvent))
                Sta.PumpDispatcher()
                Assert.Equal(New String() {"second", "third"}, ran.ToArray())

                ' a page that is not the open one only remembers that it is stale
                body.SetActive(False)
                words = "later"
                changed.Invoke()
                Sta.PumpDispatcher()
                Assert.Equal("stopped", row.Words)
                body.SetActive(True)
                Assert.Equal("later", row.Words)
                Assert.Equal(2, liveReads)

                body.Close()
                Assert.True(unsubscribed)
                changed.Invoke()
                Sta.PumpDispatcher()
                Assert.Equal(2, liveReads)
            End Sub)
    End Sub

    <Fact>
    Public Sub SettingsPageBody_draws_an_initially_hidden_action_row_when_refresh_shows_it()
        Sta.Run(
            Sub()
                Dim showGrant As Boolean = False
                Dim nextShowGrant As Boolean = True

                Dim stopRow As New ActionSetting("stopService", "Stop service") With {
                    .Commands = New KitCommand() {
                        New KitCommand("hosting.stop", "Stop", Function(ctx) Task.CompletedTask)
                    }
                }
                Dim grantRowSetting As New ActionSetting("grantRoots", "Grant roots") With {
                    .VisibleWhen = Function() showGrant,
                    .Commands = New KitCommand() {
                        New KitCommand("hosting.grant", "Grant", Function(ctx) Task.CompletedTask)
                    }
                }

                Dim sp As New SettingsPage With {
                    .Groups = New SettingGroup() {
                        New SettingGroup("service", "Service") With {
                            .InitiallyOpen = True,
                            .Rows = New SettingBase() {stopRow, grantRowSetting}
                        }
                    },
                    .Refresh = Function(token)
                                   showGrant = nextShowGrant
                                   Return Task.CompletedTask
                               End Function
                }
                Dim page As New PageNode("hosting", "Hosting", "system.service") With {
                    .Purpose = "Hosting",
                    .Content = Function() sp
                }
                Dim win As New WindowSpec("share-main", Function() "Share", Function() NavTree.Single(page))

                Dim bench As RowBench = RowBench.ShowPage(win, "hosting", 744.0, 600.0, New ShellFixtureHost(), New FakeSession())
                Dim body As IPageBody = bench.Body
                Dim buttonById As Func(Of String, Button) =
                    Function(id) RowBench.Descendants(Of Button)(body.Root).
                        FirstOrDefault(Function(b) String.Equals(AutomationProperties.GetAutomationId(b), id, StringComparison.Ordinal))
                Dim peerById As Func(Of String, AutomationPeer) =
                    Function(id)
                        Dim gb As GroupBlock = RowBench.Descendants(Of GroupBlock)(body.Root).FirstOrDefault()
                        If gb Is Nothing Then Return Nothing
                        Dim rootPeer As AutomationPeer = UIElementAutomationPeer.CreatePeerForElement(gb)
                        If rootPeer Is Nothing Then Return Nothing
                        Dim stack As New Stack(Of AutomationPeer)()
                        stack.Push(rootPeer)
                        While stack.Count > 0
                            Dim cur As AutomationPeer = stack.Pop()
                            If String.Equals(cur.GetAutomationId(), id, StringComparison.Ordinal) Then Return cur
                            Dim children As List(Of AutomationPeer) = cur.GetChildren()
                            If children IsNot Nothing Then
                                For Each child As AutomationPeer In children
                                    stack.Push(child)
                                Next
                            End If
                        End While
                        Return Nothing
                    End Function

                Assert.False(bench.Groups(0).Find("grantRoots").IsShown)
                Assert.NotNull(buttonById("hosting.stop"))
                Assert.Null(buttonById("hosting.grant"))
                ' Query the UIA peer tree while grantRoots is still hidden (mirrors live Window.Show).
                Assert.NotNull(peerById("hosting.stop"))
                Assert.Null(peerById("hosting.grant"))

                nextShowGrant = True
                body.RefreshInPlace().GetAwaiter().GetResult()
                Sta.PumpDispatcher()
                body.Root.UpdateLayout()
                Sta.PumpDispatcher()

                Assert.True(bench.Groups(0).Find("grantRoots").IsShown)
                Dim grantBtn As Button = buttonById("hosting.grant")
                Assert.NotNull(grantBtn)
                Assert.Equal(Visibility.Visible, grantBtn.Visibility)
                Assert.True(grantBtn.ActualHeight > 0.0)
                Assert.NotNull(peerById("hosting.grant"))

                nextShowGrant = False
                body.RefreshInPlace().GetAwaiter().GetResult()
                Sta.PumpDispatcher()
                body.Root.UpdateLayout()
                Sta.PumpDispatcher()

                Assert.False(bench.Groups(0).Find("grantRoots").IsShown)
                Dim grantRow As SettingRow = bench.FindSettingRow("grantRoots")
                Assert.NotNull(grantRow)
                Assert.Equal(Visibility.Collapsed, grantRow.Visibility)
                Dim container As ContentPresenter = TryCast(System.Windows.Media.VisualTreeHelper.GetParent(grantRow), ContentPresenter)
                Assert.NotNull(container)
                Assert.Equal(Visibility.Collapsed, container.Visibility)
                Assert.Null(peerById("hosting.grant"))

                nextShowGrant = True
                body.RefreshInPlace().GetAwaiter().GetResult()
                Sta.PumpDispatcher()
                body.Root.UpdateLayout()
                Sta.PumpDispatcher()

                Assert.True(bench.Groups(0).Find("grantRoots").IsShown)
                Assert.Equal(Visibility.Visible, container.Visibility)
                grantBtn = buttonById("hosting.grant")
                Assert.NotNull(grantBtn)
                Assert.Equal(Visibility.Visible, grantBtn.Visibility)
                Assert.True(grantBtn.ActualHeight > 0.0)
                Assert.NotNull(peerById("hosting.grant"))

                body.Close()
            End Sub)
    End Sub

    ''' <summary>FMSWIN-0779: a re-read is posted to the dispatcher, so a reader that threw there ended the program.</summary>
    <Fact>
    Public Sub SettingsPageBody_keeps_the_page_when_a_reader_throws_on_a_posted_refresh()
        Sta.Run(
            Sub()
                Dim failing As Boolean = False
                Dim pageFailing As Boolean = False
                Dim words As String = "first"
                Dim changed As Action = Nothing
                Dim log As New WarningProbe()
                Dim failOr As Func(Of String) =
                    Function()
                        If failing Then Throw New InvalidOperationException("C:\private\folder")
                        Return words
                    End Function

                Dim sp As New SettingsPage With {
                    .State = Function() If(pageFailing, Availability.Broken("", Nothing), Availability.Ready),
                    .Groups = New SettingGroup() {
                        New SettingGroup("g", "Group") With {
                            .InitiallyOpen = True,
                            .Rows = New SettingBase() {
                                New StateSetting("bad-state", "Bad state") With {
                                    .State = Function() If(failing, Availability.Broken("", Nothing), Availability.Ready),
                                    .Text = Function() words},
                                New BoolSetting("bad-condition", "Bad condition") With {
                                    .Read = Function() True,
                                    .Write = Sub(v)
                                             End Sub,
                                    .EnabledWhen = Function() failOr.Invoke().Length > 0},
                                New StateSetting("good", "Good") With {
                                    .State = Function() Availability.Ready,
                                    .Text = Function() words}
                            }
                        },
                        New SettingGroup("bad-group", "Bad group") With {
                            .InitiallyOpen = True,
                            .VisibleWhen = Function() failOr.Invoke().Length > 0,
                            .Rows = New SettingBase() {
                                New StateSetting("after", "After") With {
                                    .State = Function() Availability.Ready,
                                    .Text = Function() words}
                            }
                        }
                    },
                    .Subscribe = Function(callback)
                                     changed = callback
                                     Return New ReleaseProbe(Sub()
                                                             End Sub)
                                 End Function
                }
                Dim page As New PageNode("overview", "Overview", "media.video") With {
                    .Purpose = "Overview",
                    .Content = Function() sp
                }
                Dim win As New WindowSpec("manager", Function() "Manager", Function() NavTree.Single(page))
                Dim bench As RowBench = RowBench.ShowPage(win, "overview", 744.0, 600.0, New ShellFixtureHost(), New FakeSession())
                Dim bad = DirectCast(bench.Groups(0).Find("bad-state"), StateRowModel)
                Dim good = DirectCast(bench.Groups(0).Find("good"), StateRowModel)
                Dim after = DirectCast(bench.Groups(1).Find("after"), StateRowModel)

                Trace.Listeners.Add(log)
                Try
                    failing = True
                    words = "second"
                    changed.Invoke()
                    Sta.PumpDispatcher()
                    Assert.Equal("first", bad.Words)
                    Assert.Equal("second", good.Words)
                    Assert.Equal("second", after.Words)
                    Assert.True(bench.Groups(1).IsShown)

                    Dim written As Integer = log.Lines.Count
                    Assert.Contains(log.Lines, Function(l) l.Contains("row overview/bad-state: ArgumentException"))
                    Assert.Contains(log.Lines, Function(l) l.Contains("row overview/bad-condition: InvalidOperationException"))
                    Assert.Contains(log.Lines, Function(l) l.Contains("group overview/bad-group: InvalidOperationException"))
                    Assert.DoesNotContain(log.Lines, Function(l) l.Contains("overview/good"))
                    Assert.DoesNotContain(log.Lines, Function(l) l.Contains("private"))

                    ' the next poll meets the same faults and does not write them again
                    changed.Invoke()
                    Sta.PumpDispatcher()
                    Assert.Equal(written, log.Lines.Count)

                    failing = False
                    words = "third"
                    changed.Invoke()
                    Sta.PumpDispatcher()
                    Assert.Equal("third", bad.Words)
                    Assert.Equal("third", good.Words)

                    pageFailing = True
                    words = "fourth"
                    changed.Invoke()
                    Sta.PumpDispatcher()
                    Assert.Equal("fourth", good.Words)
                    Assert.Contains(log.Lines, Function(l) l.Contains("state of page overview: ArgumentException"))
                Finally
                    Trace.Listeners.Remove(log)
                End Try
                bench.Body.Close()
            End Sub)
    End Sub

    <Fact>
    Public Sub SettingsPageBody_applies_scroll_viewport_and_bottom_content_padding()
        Sta.Run(
            Sub()
                For Each factor As Double In New Double() {1.0, 1.5}
                    Dim host As New ShellFixtureHost(dark:=False, factor:=factor)
                    Dim session As New FakeSession()
                    Dim sp As New SettingsPage With {
                        .Groups = New SettingGroup() {
                            New SettingGroup("g1", "General") With {
                                .InitiallyOpen = True,
                                .Rows = New SettingBase() {
                                    New BoolSetting("r1", "Option") With {.Read = Function() False, .Write = Sub(v)
                                                                                                           End Sub}
                                }
                            }
                        }
                    }
                    Dim page As New PageNode("acc", "Account", "app.info") With {.Purpose = "Account", .Content = Function() sp}
                    Dim win As New WindowSpec("pad-win", Function() "Pad", Function() NavTree.Single(page))
                    Dim bench As RowBench = RowBench.ShowPage(win, "acc", 744.0, 600.0, host, session)
                    Dim sv As ScrollViewer = RowBench.Descendants(Of ScrollViewer)(bench.Body.Root).First()
                    Dim panel As StackPanel = Assert.IsType(Of StackPanel)(sv.Content)
                    Assert.Equal(New Thickness(0.0, 0.0, 0.0, 4.0 * factor), sv.Padding)
                    Assert.Equal(New Thickness(0.0, 0.0, 0.0, 12.0 * factor), panel.Margin)
                Next
            End Sub)
    End Sub

    Private NotInheritable Class WarningProbe
        Inherits TraceListener

        Public ReadOnly Property Lines As New List(Of String)()

        Public Overrides Sub Write(message As String)
        End Sub

        Public Overrides Sub WriteLine(message As String)
            If message IsNot Nothing AndAlso message.StartsWith("Refresh failed for ", StringComparison.Ordinal) Then Lines.Add(message)
        End Sub
    End Class

    Private NotInheritable Class ReleaseProbe
        Implements IDisposable

        Private ReadOnly _released As Action

        Public Sub New(released As Action)
            _released = released
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            _released.Invoke()
        End Sub
    End Class

End Class

<Trait("Kind", "UiTiming")>
<Collection("UiSerial")>
Public NotInheritable Class PageBodyTimingFacts

    <Fact>
    Public Sub Commit_and_refresh_40_rows_stay_within_budgets()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                Dim session As New FakeSession()
                Dim vals(39) As Boolean
                Dim rows(39) As SettingBase
                For i As Integer = 0 To 39
                    Dim idx As Integer = i
                    rows(i) = New BoolSetting("row_" & i.ToString(), "Option " & i.ToString()) With {
                        .Description = "Description " & i.ToString(),
                        .Read = Function() vals(idx),
                        .Write = Sub(v) vals(idx) = v
                    }
                Next

                Dim sp As New SettingsPage With {
                    .Groups = New SettingGroup() {
                        New SettingGroup("g40", "Forty") With {.InitiallyOpen = True, .Rows = rows}
                    }
                }
                Dim page As New PageNode("p40", "Forty", "app.info") With {.Purpose = "Timing", .Content = Function() sp}
                Dim win As New WindowSpec("timing", Function() "Timing", Function() NavTree.Single(page))
                Dim bench As RowBench = RowBench.ShowPage(win, "p40", 744.0, 600.0, host, session)
                Dim row0 = DirectCast(bench.Groups(0).Find("row_0"), BoolRowModel)

                For w As Integer = 1 To 5
                    row0.Checked = Not row0.Checked
                    bench.Body.RefreshInPlace().GetAwaiter().GetResult()
                Next

                Dim commitTimes As New List(Of Double)()
                Dim refreshTimes As New List(Of Double)()
                For run As Integer = 1 To 20
                    Dim sw = Stopwatch.StartNew()
                    row0.Checked = Not row0.Checked
                    sw.Stop()
                    commitTimes.Add(sw.Elapsed.TotalMilliseconds)

                    sw.Restart()
                    bench.Body.RefreshInPlace().GetAwaiter().GetResult()
                    sw.Stop()
                    refreshTimes.Add(sw.Elapsed.TotalMilliseconds)
                Next

                commitTimes.Sort()
                refreshTimes.Sort()
                Dim commitMedian As Double = commitTimes(10)
                Dim refreshMedian As Double = refreshTimes(10)
                Assert.True(commitMedian <= 50.0, $"Commit median {commitMedian:F2} ms > 50 ms")
                Assert.True(refreshMedian <= 16.0, $"Refresh median {refreshMedian:F2} ms > 16 ms")
            End Sub)
    End Sub

End Class
