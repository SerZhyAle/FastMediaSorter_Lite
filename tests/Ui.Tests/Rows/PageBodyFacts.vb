Option Strict On

Imports System.Diagnostics
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Controls.Primitives
Imports Fms.UiKit.Controls
Imports Fms.UiKit.Host
Imports Fms.UiKit.Model
Imports Fms.UiKit.Rows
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
                DirectCast(kr.Stack.FindRow("fb"), BoolRowModel).Checked = True
                Assert.Equal(0, frameWrites)
                Assert.True(frameDraft.Get(Of Boolean)("fb"))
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
