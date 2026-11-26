Option Strict On

Imports System.Diagnostics
Imports System.Linq
Imports Fms.UiKit.Model
Imports Fms.UiKit.Shell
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
                                .Availability = If(offReason IsNot Nothing, Function() Availability.Off(offReason, Nothing), Nothing)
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

End Class
