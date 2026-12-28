Option Strict On

Imports System.Diagnostics
Imports System.Linq
Imports System.Windows.Threading
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell
Imports Ui.Tests.Fixtures
Imports Ui.Tests.ShellTests
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class SearchFacts

    Private Shared Function MakeTree(Optional offReason As String = Nothing, Optional onJump As Action = Nothing) As NavTree
        Dim p1 As New PageNode("p1", "Alpha page", "app.info") With {
            .Purpose = "Port settings",
            .Content = Function() New SettingsPage With {
                .Groups = New SettingGroup() {
                    New SettingGroup("g1", "Network") With {
                        .Rows = New SettingBase() {
                            New BoolSetting("r1", "Порт сервера") With {
                                .Availability = If(offReason IsNot Nothing, Function() Availability.Off(offReason, Nothing), Nothing),
                                .Keywords = New String() {"alpha"}
                            }
                        }
                    }
                }
            }
        }
        Dim p2 As New PageNode("p2", "Beta page", "content.folder") With {
            .Part = "sharing",
            .Purpose = "Port sharing",
            .Content = Function() New SettingsPage()
        }
        Dim p3 As New PageNode("p3", "Gamma page", "app.help") With {
            .Purpose = "Port diagnostics",
            .Content = Function() New SettingsPage()
        }
        Dim j1 As New JumpNode("sched", "Schedule", "app.schedule", Sub(s) onJump?.Invoke()) With {
            .Keywords = New String() {"расписание"}
        }
        Return New NavTree With {
            .Sections = New NavSection() {
                New NavSection("s1", "S1") With {.Entries = New NavEntry() {p1, p2, p3, j1}}
            }
        }
    End Function

    <Fact>
    Public Sub Find_KeepsTreeOrder_AbsentPart_OffReason_BeforeIdle_NothingFound_Mark()
        Dim host As New ShellFixtureHost()
        Dim idx As New SearchIndex(host, New KitCatalog("test", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))
        idx.Begin(MakeTree(offReason:="Part is off"), Nothing)

        Dim hits = idx.Find("Port", 50)
        Assert.Equal({"p1", "p2", "p3"}, hits.Select(Function(h) h.PageId).ToArray())

        Dim rowHits = idx.Find("ПОРТ", 50)
        Assert.Contains(rowHits, Function(h) h.RowId = "r1" AndAlso h.Reason = "Part is off")

        Dim rows = idx.ToRows(rowHits.Where(Function(h) h.RowId = "r1").ToList(), "ПОРТ")
        Assert.Single(rows)
        Assert.Equal(0, rows(0).MarkStart)
        Assert.Equal(4, rows(0).MarkLength)

        Dim noneRows = idx.ToRows(Array.Empty(Of SearchHit)(), "zzz")
        Assert.Single(noneRows)
        Assert.Equal(RailRowKind.Heading, noneRows(0).Kind)
        Assert.Equal(host.Strings.NothingFound, noneRows(0).Caption)

        host.FixtureParts.RemovePart("sharing")
        idx.Drop()
        idx.Begin(MakeTree(), Nothing)
        Dim hitsNoSharing = idx.Find("Beta", 50)
        Assert.Empty(hitsNoSharing)
    End Sub

    <Fact>
    Public Sub ChoosingHit_Jump_Escape_And_NotSearchable()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                Dim stubs As New Dictionary(Of String, StubPageBody)(StringComparer.Ordinal)
                PageHost.RegisterBody(GetType(SettingsPage),
                                      Function(p, c, s, h)
                                          Dim st As New StubPageBody(p, c)
                                          stubs(p.Id) = st
                                          Return st
                                      End Function)

                Dim jumped As Integer = 0
                Dim spec As New WindowSpec("search-win", Function() "Search", Function() MakeTree(onJump:=Sub() jumped += 1))
                KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))
                Dim w As New KitWindow(spec, host)
                w.Navigate("p3")

                w.SearchBoxControl.Text = "Порт сервера"
                Assert.True(w.Rail.Rows.Any(Function(r) r.Kind = RailRowKind.Hit AndAlso r.Hit.RowId = "r1"))
                Dim hitRow = w.Rail.Rows.First(Function(r) r.Kind = RailRowKind.Hit AndAlso r.Hit.RowId = "r1")
                w.Rail.Activate(hitRow)

                Assert.Equal("p1", w.CurrentPageId)
                Assert.Contains("r1", stubs("p1").RevealedIds)
                Assert.Equal("", w.SearchBoxControl.Text)
                Assert.True(w.Rail.Rows.First(Function(r) r.Id = "p1").IsOpen)

                ' FMSWIN-1217: a page hit reveals the first row of that page the query matches.
                w.Navigate("p3")
                stubs("p1").RevealedIds.Clear()
                w.SearchBoxControl.Text = "alpha"
                w.Rail.Activate(w.Rail.Rows.First(Function(r) r.Kind = RailRowKind.Hit AndAlso
                                                              r.Hit.PageId = "p1" AndAlso r.Hit.RowId Is Nothing))
                Assert.Equal("p1", w.CurrentPageId)
                Assert.Contains("r1", stubs("p1").RevealedIds)

                w.SearchBoxControl.Text = "расписание"
                Dim jumpHit = w.Rail.Rows.First(Function(r) r.Kind = RailRowKind.Hit AndAlso r.Hit.Jump IsNot Nothing)
                w.Rail.Activate(jumpHit)
                Assert.Equal(1, jumped)

                w.SearchBoxControl.Text = "abc"
                Assert.True(w.SearchBoxControl.HandleEscape())
                Assert.Equal("", w.SearchBoxControl.Text)
                Assert.False(w.SearchBoxControl.HandleEscape())

                Dim noSearchSpec As New WindowSpec("no-search", Function() "NoSearch", Function() MakeTree()) With {.Searchable = False}
                Dim wNoSearch As New KitWindow(noSearchSpec, host)
                Assert.Null(wNoSearch.View.Search)

                Dim singleSpec As New WindowSpec("single-no-search", Function() "Single", Function() MakeTree()) With {.Kind = WindowKind.SinglePage}
                Dim wSingle As New KitWindow(singleSpec, host)
                Assert.Null(wSingle.View.Search)
            End Sub)
    End Sub

    <Fact>
    <Trait("Kind", "UiTiming")>
    Public Sub Find_400Entries_InBudget()
        Dim host As New ShellFixtureHost()
        Dim idx As New SearchIndex(host, New KitCatalog("test", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))
        Dim entries As New List(Of SearchHit)(400)
        For i As Integer = 1 To 400
            entries.Add(New SearchHit("p" & (i Mod 20).ToString(), "g" & (i Mod 5).ToString(), "r" & i.ToString()) With {
                .Caption = "Setting caption number " & i.ToString(),
                .Hint = "Description text for setting " & i.ToString()
            })
        Next
        idx.AddSyntheticEntries(entries)

        Dim times As New List(Of Double)(20)
        For run As Integer = 1 To 20
            Dim sw As Stopwatch = Stopwatch.StartNew()
            Dim hits = idx.Find("caption number 3", 50)
            sw.Stop()
            Assert.NotEmpty(hits)
            times.Add(sw.Elapsed.TotalMilliseconds)
        Next
        times.Sort()
        Dim median As Double = times(10)
        Assert.True(median < 50.0, $"Search median over 400 entries was {median:F2} ms >= 50 ms")
    End Sub

    <Fact>
    Public Sub Drop_AbortsPendingIdleCallback()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                Dim contentCalls As Integer = 0
                Dim p1 As New PageNode("p1", "Alpha", "app.info") With {
                    .Content = Function()
                                   contentCalls += 1
                                   Return New SettingsPage()
                               End Function
                }
                Dim p2 As New PageNode("p2", "Beta", "app.help") With {
                    .Content = Function()
                                   contentCalls += 1
                                   Return New SettingsPage()
                               End Function
                }
                Dim tree As New NavTree With {
                    .Sections = New NavSection() {
                        New NavSection("s1", "S1") With {.Entries = New NavEntry() {p1, p2}}
                    }
                }
                Dim idx As New SearchIndex(host, New KitCatalog("test", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))
                Dim disp As Dispatcher = Dispatcher.CurrentDispatcher

                idx.Begin(tree, disp)
                idx.Drop()
                DrainIdle(disp)
                Assert.Equal(0, contentCalls)
                Assert.Equal(0, idx.Count)
                Assert.False(idx.IsComplete)

                idx.Begin(tree, disp)
                DrainIdle(disp)
                Assert.Equal(2, contentCalls)
                Assert.True(idx.IsComplete)
            End Sub)
    End Sub

    <Fact>
    Public Sub ToRows_DeduplicatesSubtitle_PageHitEmpty_And_EmptyCaptionFallback()
        Dim host As New ShellFixtureHost()
        Dim idx As New SearchIndex(host, New KitCatalog("test", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))
        Dim hits As SearchHit() = {
            New SearchHit("p.main", Nothing, Nothing) With {.Caption = "Основные", .PageCaption = "Основные"},
            New SearchHit("j.sched", Nothing, Nothing) With {.Caption = "Schedule", .PageCaption = "Schedule"},
            New SearchHit("p.srv", "g.srv", "r.port") With {.Caption = "Порт", .PageCaption = "Сервер обмена", .GroupCaption = "Сервер обмена"},
            New SearchHit("p.srv", "g.net", "r.host") With {.Caption = "Адрес", .PageCaption = "Сервер обмена", .GroupCaption = "Сеть"},
            New SearchHit("p.srv", "g.net", "r.blank1") With {.Caption = "", .PageCaption = "Сервер обмена", .GroupCaption = "Сеть"},
            New SearchHit("p.srv", "g.srv", "r.blank2") With {.Caption = "   ", .PageCaption = "Сервер обмена", .GroupCaption = "Сервер обмена"},
            New SearchHit("p.srv", "g.none", "r.blank3") With {.Caption = "", .PageCaption = "Сервер обмена", .GroupCaption = ""}
        }

        Dim rows = idx.ToRows(hits, "")
        Assert.Equal(7, rows.Count)

        Assert.Equal("Основные", rows(0).Caption)
        Assert.Equal("", rows(0).DetailText)

        Assert.Equal("Schedule", rows(1).Caption)
        Assert.Equal("", rows(1).DetailText)

        Assert.Equal("Порт", rows(2).Caption)
        Assert.Equal("Сервер обмена", rows(2).DetailText)

        Assert.Equal("Адрес", rows(3).Caption)
        Assert.Equal("Сервер обмена " & ChrW(&HB7) & " Сеть", rows(3).DetailText)

        Assert.Equal("Сеть", rows(4).Caption)
        Assert.Equal("Сервер обмена", rows(4).DetailText)

        Assert.Equal("Сервер обмена", rows(5).Caption)
        Assert.Equal("", rows(5).DetailText)

        Assert.Equal("Сервер обмена", rows(6).Caption)
        Assert.Equal("", rows(6).DetailText)
    End Sub

    Private Shared Sub DrainIdle(disp As Dispatcher)
        Dim frame As New DispatcherFrame()
        disp.BeginInvoke(DispatcherPriority.SystemIdle, New Action(Sub() frame.Continue = False))
        Dispatcher.PushFrame(frame)
    End Sub

End Class
