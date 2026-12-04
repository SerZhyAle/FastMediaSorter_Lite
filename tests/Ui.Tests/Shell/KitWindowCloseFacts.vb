Option Strict On

Imports System.Windows
Imports Sza.UiKit.Model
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

    Private Shared Function OpenOffScreen(spec As WindowSpec) As KitWindow
        Dim window As KitWindow = KitApp.OpenWindow(spec, IntPtr.Zero)
        window.Left = -32000
        Return window
    End Function

End Class
