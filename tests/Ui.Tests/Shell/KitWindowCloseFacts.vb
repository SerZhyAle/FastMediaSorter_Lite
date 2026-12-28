Option Strict On

Imports System.Windows
Imports System.Windows.Threading
Imports Sza.UiKit.Model
Imports Sza.UiKit.Probe
Imports Sza.UiKit.Shell
Imports Ui.Tests.Fixtures
Imports Ui.Tests.ShellTests
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class KitWindowCloseFacts

    <Fact>
    Public Sub MayClose_refuses_the_person_and_is_not_asked_for_the_owner_or_CloseAll()
        Sta.Run(
            Sub()
                KitApp.CloseAll()
                Dim host As New ShellFixtureHost()
                PageHost.RegisterBody(GetType(SettingsPage), Function(p, c, s, h) New StubPageBody(p, c))
                Dim page As New PageNode("only", "Only", "app.info") With {.Content = Function() New SettingsPage()}
                Dim spec As New WindowSpec("may-close", Function() "may-close", Function() NavTree.Single(page)) With {
                    .Kind = WindowKind.SinglePage
                }
                Dim allowed As Boolean = False
                Dim asked As Integer = 0
                spec.MayClose = Function()
                                    asked += 1
                                    Return allowed
                                End Function
                KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))
                Try
                    Dim w As KitWindow = OpenOffScreen(spec)
                    w.Close()
                    w.Session.CloseWindow("answer")
                    Assert.Contains(w, KitApp.OpenWindows)
                    Assert.Equal(2, asked)
                    Assert.Null(w.ModalResult)
                    Assert.False(w.Session.Cancel.IsCancellationRequested)

                    allowed = True
                    w.Close()
                    Assert.Empty(KitApp.OpenWindows)

                    allowed = False
                    asked = 0
                    OpenOffScreen(spec).CloseForOwner()
                    Assert.Empty(KitApp.OpenWindows)
                    OpenOffScreen(spec)
                    KitApp.CloseAll()
                    Assert.Empty(KitApp.OpenWindows)
                    Assert.Equal(0, asked)

                    spec.MayClose = Function() As Boolean
                                        Throw New InvalidOperationException("broken")
                                    End Function
                    OpenOffScreen(spec).Close()
                    Assert.Empty(KitApp.OpenWindows)
                Finally
                    KitApp.CloseAll()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Close_DropsSearchIndex_And_HeadlessProbeSkipsBackgroundIndexing()
        Sta.Run(
            Sub()
                KitApp.CloseAll()
                Dim host As New ShellFixtureHost()
                PageHost.RegisterBody(GetType(SettingsPage), Function(p, c, s, h) New StubPageBody(p, c))
                Dim p2Builds As Integer = 0
                Dim p1 As New PageNode("p1", "First", "app.info") With {
                    .Content = Function() New SettingsPage()
                }
                Dim p2 As New PageNode("p2", "Second", "app.help") With {
                    .Content = Function()
                                   p2Builds += 1
                                   Return New SettingsPage()
                               End Function
                }
                Dim tree As New NavTree With {
                    .Sections = New NavSection() {
                        New NavSection("s1", "S1") With {.Entries = New NavEntry() {p1, p2}}
                    }
                }
                Dim spec As New WindowSpec("search-close", Function() "search-close", Function() tree) With {
                    .Kind = WindowKind.Shell,
                    .Searchable = True
                }
                KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))
                Try
                    Dim w As New KitWindow(spec, host)
                    w.Navigate("p1")
                    w.Close()
                    ProbeStage.DrainDispatcher(DispatcherPriority.SystemIdle)
                    Assert.Equal(0, p2Builds)

                    Dim scene As New ProbeScene With {.Language = "ru", .ScalePercent = 100, .SetId = "viewer-only"}
                    Dim shHeadless As New SceneHost(host, scene, SceneSets.Parts("viewer-only"))
                    Using stage = ProbeStage.ForPage(spec, "p1", scene, shHeadless, ProbeOptions.Default)
                        ProbeStage.DrainDispatcher(DispatcherPriority.SystemIdle)
                        Assert.Equal(0, p2Builds)
                    End Using
                    ProbeStage.DrainDispatcher(DispatcherPriority.SystemIdle)
                    Assert.Equal(0, p2Builds)

                    Dim shLive As New SceneHost(host, scene, SceneSets.Parts("viewer-only")) With {.Headless = False}
                    Dim wLive As New KitWindow(spec, shLive)
                    wLive.Navigate("p1")
                    ProbeStage.DrainDispatcher(DispatcherPriority.SystemIdle)
                    Assert.Equal(1, p2Builds)
                    wLive.Close()
                Finally
                    KitApp.CloseAll()
                End Try
            End Sub)
    End Sub

    Private Shared Function OpenOffScreen(spec As WindowSpec) As KitWindow
        Dim window As KitWindow = KitApp.OpenWindow(spec, IntPtr.Zero)
        window.Left = -32000
        Return window
    End Function

End Class
