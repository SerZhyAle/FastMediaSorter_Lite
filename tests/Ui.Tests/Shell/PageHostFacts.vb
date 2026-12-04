Option Strict On

Imports System.Diagnostics
Imports System.Linq
Imports System.Windows
Imports System.Windows.Controls
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell
Imports Ui.Tests.Fixtures
Imports Ui.Tests.ShellTests
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class PageHostFacts

    Private Shared Sub RegisterStubSettingsFactory(created As List(Of Tuple(Of String, StubPageBody)))
        PageHost.RegisterBody(GetType(SettingsPage),
                              Function(p, c, s, h)
                                  Dim stub As New StubPageBody(p, c)
                                  If created IsNot Nothing Then created.Add(Tuple.Create(p.Id, stub))
                                  Return stub
                              End Function)
    End Sub

    Private Shared Function MakeSettingsPage(id As String, caption As String) As PageNode
        Return New PageNode(id, caption, "app.info") With {
            .Purpose = "Purpose " & id,
            .Content = Function() New SettingsPage()
        }
    End Function

    Private Shared Function MakeCustomPage(id As String, caption As String, closedCounter As Action) As PageNode
        Return New PageNode(id, caption, "app.info") With {
            .Purpose = "Custom " & id,
            .Content = Function() New CustomPage With {
                .Create = Function(s) New Border(),
                .Subscribe = Function(cb) New ActionDisposable(closedCounter)
            }
        }
    End Function

    Private NotInheritable Class ActionDisposable
        Implements IDisposable
        Private ReadOnly _act As Action
        Public Sub New(act As Action)
            _act = act
        End Sub
        Public Sub Dispose() Implements IDisposable.Dispose
            _act?.Invoke()
        End Sub
    End Class

    Private Shared Sub PumpContextIdle()
        Dim frame As New System.Windows.Threading.DispatcherFrame()
        System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(
            System.Windows.Threading.DispatcherPriority.ApplicationIdle,
            New Action(Sub() frame.Continue = False))
        System.Windows.Threading.Dispatcher.PushFrame(frame)
    End Sub

    <Fact>
    Public Sub FirstVisit_ThenRepeatVisit_AreTimed()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                RegisterStubSettingsFactory(Nothing)
                Dim tree As New NavTree With {
                    .Sections = New NavSection() {
                        New NavSection("s", "S") With {
                            .Entries = New NavEntry() {MakeSettingsPage("p1", "Page 1"), MakeSettingsPage("p2", "Page 2")}
                        }
                    }
                }
                Dim spec As New WindowSpec("win-t", Function() "Win", Function() tree)
                KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))
                Dim w As New KitWindow(spec, host)
                w.Navigate("p1")
                PumpContextIdle()
                w.Navigate("p2")
                PumpContextIdle()
                w.Navigate("p1")
                PumpContextIdle()

                Dim p1Timings = host.Timings.Where(Function(t) t.Item1 = "kit.win-t.p1").ToList()
                Assert.Equal(2, p1Timings.Count)
                Assert.Equal(KitTimingKind.FirstVisit, p1Timings(0).Item2)
                Assert.Equal(KitTimingKind.RepeatVisit, p1Timings(1).Item2)
            End Sub)
    End Sub

    <Fact>
    Public Sub SettingsPage_IsCachedForGood()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                Dim created As New List(Of Tuple(Of String, StubPageBody))()
                RegisterStubSettingsFactory(created)
                Dim entries As New List(Of NavEntry)()
                For i As Integer = 1 To 7
                    entries.Add(MakeSettingsPage("p" & i.ToString(), "Page " & i.ToString()))
                Next
                Dim tree As New NavTree With {.Sections = New NavSection() {New NavSection("s", "S") With {.Entries = entries.ToArray()}}}
                Dim spec As New WindowSpec("win-cache", Function() "Win", Function() tree)
                KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))
                Dim w As New KitWindow(spec, host)
                w.Navigate("p1")
                Dim firstBody = w.Pages.CurrentBody
                For i As Integer = 2 To 7
                    w.Navigate("p" & i.ToString())
                Next
                w.Navigate("p1")
                Assert.Same(firstBody, w.Pages.CurrentBody)
            End Sub)
    End Sub

    <Fact>
    Public Sub FifthCustomPage_ClosesTheFirst()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                Dim closeCounts(4) As Integer
                Dim entries As New List(Of NavEntry)()
                For i As Integer = 0 To 4
                    Dim idx = i
                    entries.Add(MakeCustomPage("c" & idx.ToString(), "C" & idx.ToString(), Sub() closeCounts(idx) += 1))
                Next
                Dim tree As New NavTree With {.Sections = New NavSection() {New NavSection("s", "S") With {.Entries = entries.ToArray()}}}
                Dim spec As New WindowSpec("win-lru", Function() "Win", Function() tree)
                KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))
                Dim w As New KitWindow(spec, host)
                For i As Integer = 0 To 4
                    w.Navigate("c" & i.ToString())
                Next
                Assert.Equal(1, closeCounts(0))
                Assert.Equal(0, closeCounts(1))
                Assert.Equal(0, closeCounts(2))
                Assert.Equal(0, closeCounts(3))
                Assert.Equal(0, closeCounts(4))
            End Sub)
    End Sub

    <Fact>
    Public Sub Leaving_Deactivates_Showing_Activates()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                Dim created As New List(Of Tuple(Of String, StubPageBody))()
                RegisterStubSettingsFactory(created)
                Dim tree As New NavTree With {
                    .Sections = New NavSection() {
                        New NavSection("s", "S") With {.Entries = New NavEntry() {MakeSettingsPage("p1", "P1"), MakeSettingsPage("p2", "P2")}}
                    }
                }
                Dim spec As New WindowSpec("win-act", Function() "Win", Function() tree)
                KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))
                Dim w As New KitWindow(spec, host)
                w.Navigate("p1")
                Dim b1 = created.First(Function(x) x.Item1 = "p1").Item2
                Assert.Equal(New Boolean() {True}, b1.ActiveCalls.ToArray())
                w.Navigate("p2")
                Dim b2 = created.First(Function(x) x.Item1 = "p2").Item2
                Assert.Equal(New Boolean() {True, False}, b1.ActiveCalls.ToArray())
                Assert.Equal(New Boolean() {True}, b2.ActiveCalls.ToArray())
            End Sub)
    End Sub

    <Fact>
    Public Sub Navigate_UnknownId_And_Aliases_And_TitleAndMark()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                Dim created As New List(Of Tuple(Of String, StubPageBody))()
                RegisterStubSettingsFactory(created)
                Dim tree As New NavTree With {
                    .Sections = New NavSection() {
                        New NavSection("s", "S") With {.Entries = New NavEntry() {MakeSettingsPage("overview", "Overview"), MakeSettingsPage("folders", "Folders")}}
                    }
                }
                Dim spec As New WindowSpec("win-nav", Function() "Manager", Function() tree) With {
                    .Aliases = New Dictionary(Of String, String) From {{"old", "folders"}, {"oldrow", "port"}}
                }
                KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))
                Dim w As New KitWindow(spec, host)
                w.Navigate("overview")
                Assert.Equal("Overview - Manager", w.Title)
                Assert.Equal("overview", w.Rail.OpenPageId)

                w.Navigate("nope")
                Assert.Equal("overview", w.CurrentPageId)

                w.Navigate("old", "oldrow")
                Assert.Equal("folders", w.CurrentPageId)
                Dim foldersStub = created.First(Function(x) x.Item1 = "folders").Item2
                Assert.Contains("port", foldersStub.RevealedIds)
            End Sub)
    End Sub

    <Fact>
    Public Sub Jump_RunsOpen_And_ThrowingContent_Notifies()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                RegisterStubSettingsFactory(Nothing)
                Dim jumped As Integer = 0
                Dim badPage As New PageNode("bad", "Bad", "app.info") With {
                    .Content = Function()
                                   Throw New InvalidOperationException("boom")
                               End Function
                }
                Dim jump As New JumpNode("j1", "Jump", "app.schedule", Sub(s) jumped += 1)
                Dim tree As New NavTree With {
                    .Sections = New NavSection() {
                        New NavSection("s", "S") With {.Entries = New NavEntry() {MakeSettingsPage("ok", "OK"), badPage, jump}}
                    }
                }
                Dim spec As New WindowSpec("win-j", Function() "Win", Function() tree)
                KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))
                Dim w As New KitWindow(spec, host)
                w.Navigate("ok")

                Dim jumpRow = w.Rail.Rows.First(Function(r) r.Id = "j1")
                w.Rail.Activate(jumpRow)
                Assert.Equal(1, jumped)
                Assert.Equal("ok", w.CurrentPageId)

                w.Navigate("bad")
                Assert.Equal("ok", w.CurrentPageId)
                Dim ps As PageSession = DirectCast(w.Session, PageSession)
                Assert.NotNull(ps.Notice)
                Assert.Equal(Tone.Danger, ps.Notice.Tone)
            End Sub)
    End Sub

    <Fact>
    Public Sub OpenWindow_Twice_IsOneWindow()
        Sta.Run(
            Sub()
                KitApp.CloseAll()
                Dim host As New ShellFixtureHost()
                RegisterStubSettingsFactory(Nothing)
                Dim tree As New NavTree With {.Sections = New NavSection() {New NavSection("s", "S") With {.Entries = New NavEntry() {MakeSettingsPage("p1", "P1")}}}}
                Dim spec As New WindowSpec("win-single-inst", Function() "Win", Function() tree)
                KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))
                Dim w1 As KitWindow = KitApp.OpenWindow(spec, IntPtr.Zero)
                w1.Left = -32000
                Try
                    Dim w2 As KitWindow = KitApp.OpenWindow(spec, IntPtr.Zero)
                    Assert.Same(w1, w2)
                    Assert.Equal(1, KitApp.OpenWindows.Count)
                Finally
                    w1.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    <Trait("Kind", "UiTiming")>
    Public Sub PageSwitch_Timing()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                RegisterStubSettingsFactory(Nothing)
                Dim tree As New NavTree With {
                    .Sections = New NavSection() {
                        New NavSection("s", "S") With {.Entries = New NavEntry() {MakeSettingsPage("p1", "P1"), MakeSettingsPage("p2", "P2")}}
                    }
                }
                Dim spec As New WindowSpec("win-speed", Function() "Win", Function() tree)
                KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))
                Dim w As New KitWindow(spec, host)
                w.Navigate("p1")
                w.Navigate("p2")
                Dim sw As Stopwatch = Stopwatch.StartNew()
                w.Navigate("p1")
                Sta.PumpDispatcher()
                sw.Stop()
                Assert.True(sw.Elapsed.TotalMilliseconds <= 150.0, $"Repeat page switch took {sw.Elapsed.TotalMilliseconds:F1} ms > 150 ms")
            End Sub)
    End Sub

End Class
