Option Strict On

Imports System.Windows.Automation
Imports System.Windows.Automation.Peers
Imports Fms.UiKit.Controls
Imports Fms.UiKit.Host
Imports Fms.UiKit.Model
Imports Fms.UiKit.Rows
Imports Ui.Tests.Fixtures
Imports Ui.Tests.Rows
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class EditBudgetFacts

    ' THE ONE STATEMENT. Everything asserted below follows from it; nothing else names "video_autoplay".
    Private Shared Function TheOneStatement(store As RowKindsStore) As SettingBase
        Return New BoolSetting("video_autoplay", RowKindsFixture.T("Запускать видео автоматически")) With {
            .Description = RowKindsFixture.T("Если выключено, видео открывается на паузе."),
            .Key = "VideoAutoplay",
            .Read = Function() store.VideoAutoplay,
            .Write = Sub(v) store.VideoAutoplay = v
        }
    End Function

    <Fact>
    Public Sub One_statement_gives_the_row_everything()
        Sta.Run(
            Sub()
                RowKindsFixture.CurrentLanguage = "ru"
                Dim store As New RowKindsStore With {.VideoAutoplay = False}
                Dim page As PageNode = RowKindsFixture.PageWith("video", "Видео", TheOneStatement(store))
                Dim window As WindowSpec = RowKindsFixture.WindowWith(page)
                Dim bench As RowBench = RowBench.ShowPage(window, "video", 744.0)

                ' 1 drawn, with its caption and its full description
                Dim editor = bench.Editor("video_autoplay")
                Assert.NotNull(editor)
                Assert.Contains("Если выключено", bench.TextOf("video_autoplay"))
                ' 2 automation id and accessible name
                Assert.Equal("video_autoplay", AutomationProperties.GetAutomationId(editor))
                Assert.Equal(KitText.PlainText(RowKindsFixture.T("Запускать видео автоматически")),
                             UIElementAutomationPeer.CreatePeerForElement(editor).GetName())
                ' 3 search entry, with no registration
                Dim entries = ModelWalk.SearchEntries(page, bench.Host.FixtureParts)
                Assert.Contains(entries, Function(e) e.RowId = "video_autoplay" AndAlso e.Hint.StartsWith("Если выключено"))
                ' 4 inventory line with the stored key
                Assert.Contains(ModelInventory.Lines(window), Function(l) l.RowId = "video_autoplay" AndAlso l.Key = "VideoAutoplay" AndAlso l.Kind = "Bool")
                ' 5 help anchor
                Assert.Equal("video_autoplay", HelpRoute.AnchorOf(editor))
                ' 6 keyboard: in the Tab order, toggle commits
                Assert.Contains("video_autoplay", bench.TabOrder())
                bench.Toggle("video_autoplay")
                Assert.True(store.VideoAutoplay)
                ' 7 remembered focus and reveal
                Assert.True(bench.Body.Reveal("video_autoplay"))
            End Sub)
    End Sub

    <Fact>
    Public Sub RowKindsFixture_builds_all_six_presets_and_renders_every_row_kind()
        Sta.Run(
            Sub()
                RowKindsFixture.CurrentLanguage = "ru"
                For Each state As String In {"default", "invalid", "pending", "off", "broken", "collapsed"}
                    Dim win As WindowSpec = RowKindsFixture.Window(state)
                    Dim bench As RowBench = RowBench.ShowPage(win, "rows", 960.0, 600.0)
                    Assert.Equal(5, bench.Groups.Count)
                    Assert.Equal(32, bench.Groups.Sum(Function(g) g.Rows.Count))
                    Assert.Equal(state = "invalid" OrElse state = "pending", bench.Body.HasPendingDraft)
                    Dim port = DirectCast(bench.Groups.Single(Function(g) g.Id = "draft").Find("port"), NumberRowModel)
                    Dim strip = RowBench.Descendants(Of KitStateStrip)(bench.Root).First()
                    Select Case state
                        Case "invalid"
                            Assert.Equal(80, port.Value)
                            Assert.True(port.IsRefused)
                            Assert.True(bench.Groups.Single(Function(g) g.Id = "numbers").Find("text").IsRefused)
                            Assert.True(bench.Groups.Single(Function(g) g.Id = "paths").Find("path").IsRefused)
                        Case "pending"
                            Dim draft = bench.Groups.Single(Function(g) g.Id = "draft")
                            Assert.All(draft.Rows, Sub(row) Assert.True(row.IsPending))
                            Assert.Equal(9090, port.Value)
                        Case "off"
                            Assert.Equal(PartState.Off, strip.PartStateValue)
                            Assert.False(port.IsEnabled)
                        Case "broken"
                            Assert.Equal(PartState.Broken, strip.PartStateValue)
                        Case "collapsed"
                            Assert.All(bench.Groups, Sub(group) Assert.False(group.IsOpen))
                            Assert.Null(bench.Editor("video_autoplay"))
                    End Select
                Next
                Assert.Throws(Of ArgumentException)(Function() RowKindsFixture.Window("no_such_state"))
            End Sub)
    End Sub

End Class
