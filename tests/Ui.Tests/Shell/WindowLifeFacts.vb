Option Strict On

Imports System.Windows
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell
Imports Ui.Tests.Fixtures
Imports Ui.Tests.ShellTests
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class WindowLifeFacts

    Private Shared Function MakeTwoPageSpec(id As String, Optional modal As Boolean = False) As WindowSpec
        Dim p1 As New PageNode("overview", "Overview", "app.info") With {.Content = Function() New SettingsPage()}
        Dim p2 As New PageNode("folders", "Folders", "content.folder") With {.Content = Function() New SettingsPage()}
        Dim tree As New NavTree With {.Sections = New NavSection() {New NavSection("s", "S") With {.Entries = New NavEntry() {p1, p2}}}}
        Return New WindowSpec(id, Function() id, Function() tree) With {
            .ContextKey = "Ctx_" & id,
            .PlacementKey = "Pl_" & id,
            .FirstPage = "overview",
            .Modal = modal
        }
    End Function

    <Fact>
    Public Sub Close_SavesStateCancelsSessionClosesBodies_And_OwnerHandleAfterShowThrows()
        Sta.Run(
            Sub()
                KitApp.CloseAll()
                Dim host As New ShellFixtureHost()
                Dim stubs As New List(Of StubPageBody)()
                PageHost.RegisterBody(GetType(SettingsPage),
                                      Function(p, c, s, h)
                                          Dim st As New StubPageBody(p, c)
                                          stubs.Add(st)
                                          Return st
                                      End Function)
                Dim spec = MakeTwoPageSpec("life-1")
                KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))
                Dim w As KitWindow = KitApp.OpenWindow(spec, IntPtr.Zero)
                w.Left = -32000
                w.Navigate("folders")
                Assert.Throws(Of InvalidOperationException)(Sub() w.OwnerHandle = New IntPtr(123))
                w.Close()

                Assert.True(host.SaveNavStateCalls >= 1)
                Assert.True(host.SavePlacementCalls >= 1)
                Assert.True(w.Session.Cancel.IsCancellationRequested)
                Assert.All(stubs, Sub(st) Assert.Equal(1, st.CloseCalls))
                Assert.Empty(KitApp.OpenWindows)
            End Sub)
    End Sub

    <Fact>
    Public Sub Draft_KeepsWindowAndWarns_ThenDraftEndedCloses()
        Sta.Run(
            Sub()
                KitApp.CloseAll()
                Dim host As New ShellFixtureHost()
                Dim stubs As New Dictionary(Of String, StubPageBody)(StringComparer.Ordinal)
                PageHost.RegisterBody(GetType(SettingsPage),
                                      Function(p, c, s, h)
                                          Dim st As New StubPageBody(p, c)
                                          stubs(p.Id) = st
                                          Return st
                                      End Function)
                Dim spec = MakeTwoPageSpec("life-draft")
                KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))
                Dim w As KitWindow = KitApp.OpenWindow(spec, IntPtr.Zero)
                w.Left = -32000
                Try
                    w.Navigate("folders")
                    stubs("folders").HasPendingDraft = True
                    w.Navigate("overview")

                    w.Close()
                    Sta.PumpDispatcher()

                    Assert.Contains(w, KitApp.OpenWindows)
                    Assert.Equal("folders", w.CurrentPageId)
                    Dim ps = DirectCast(w.Session, PageSession)
                    Assert.NotNull(ps.Notice)
                    Assert.Equal(host.Strings.Pending, ps.Notice.Text)
                    Assert.Equal(Tone.Warning, ps.Notice.Tone)
                    Assert.Equal(0, stubs("folders").ApplyDraftCalls)
                    Assert.Equal(0, stubs("folders").DiscardDraftCalls)

                    stubs("folders").HasPendingDraft = False
                    w.Close()
                    Assert.Empty(KitApp.OpenWindows)
                Finally
                    KitApp.CloseAll()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub CloseOwnedBy_CloseAll_MinimisedRestore_And_ModalResult()
        Sta.Run(
            Sub()
                KitApp.CloseAll()
                Dim host As New ShellFixtureHost()
                Dim stubs As New Dictionary(Of String, StubPageBody)(StringComparer.Ordinal)
                PageHost.RegisterBody(GetType(SettingsPage),
                                      Function(p, c, s, h)
                                          Dim st As New StubPageBody(p, c)
                                          stubs(p.Id) = st
                                          Return st
                                      End Function)

                Dim sA1 = MakeTwoPageSpec("own-a1")
                Dim sA2 = MakeTwoPageSpec("own-a2")
                Dim sB1 = MakeTwoPageSpec("own-b1")
                KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {sA1, sA2, sB1}, Array.Empty(Of DialogScene)()))

                ' Create windows with synthetic non-zero OwnerHandle not validated by Win32 Show: test CloseOwnedBy with handle 0 vs real owner.
                Dim ownerWinA As New Window With {.Width = 50, .Height = 50, .Left = -32000, .WindowStyle = WindowStyle.None, .ShowInTaskbar = False}
                Dim ownerWinB As New Window With {.Width = 50, .Height = 50, .Left = -32000, .WindowStyle = WindowStyle.None, .ShowInTaskbar = False}
                ownerWinA.Show()
                ownerWinB.Show()
                Dim hA As IntPtr = New System.Windows.Interop.WindowInteropHelper(ownerWinA).Handle
                Dim hB As IntPtr = New System.Windows.Interop.WindowInteropHelper(ownerWinB).Handle
                Try
                    Dim wA1 = KitApp.OpenWindow(sA1, hA)
                    Dim wA2 = KitApp.OpenWindow(sA2, hA)
                    Dim wB1 = KitApp.OpenWindow(sB1, hB)
                    wA1.Left = -32000 : wA2.Left = -32000 : wB1.Left = -32000

                    Assert.True(KitApp.CloseOwnedBy(hA))
                    Assert.Single(KitApp.OpenWindows)
                    Assert.Same(wB1, KitApp.OpenWindows(0))

                    Dim wA3 = KitApp.OpenWindow(sA1, hA)
                    wA3.Left = -32000
                    DirectCast(wA3.Pages.CurrentBody, StubPageBody).HasPendingDraft = True
                    Assert.False(KitApp.CloseOwnedBy(hA))
                    Assert.Equal(2, KitApp.OpenWindows.Count)

                    ' Minimised restore
                    wB1.WindowState = WindowState.Minimized
                    Dim reopened = KitApp.OpenWindow(sB1, hB)
                    Assert.Same(wB1, reopened)
                    Assert.NotEqual(WindowState.Minimized, wB1.WindowState)

                    ' CloseAll asks nothing even with pending draft
                    KitApp.CloseAll()
                    Assert.Empty(KitApp.OpenWindows)

                    ' Modal returns CloseWindow result
                    Dim modalSpec As New WindowSpec("modal-test", Function() "Modal",
                        Function() NavTree.Single(New PageNode("m", "M", "app.info") With {
                            .Content = Function() New CustomPage With {
                                .Create = Function(sess)
                                              Dim b As New System.Windows.Controls.Border()
                                              AddHandler b.Loaded, Sub(s, e) sess.CloseWindow("x")
                                              Return b
                                          End Function
                            }
                        })) With {.Kind = WindowKind.SinglePage, .Modal = True}
                    Dim modalRes As Object = KitApp.OpenModal(modalSpec, hB)
                    Assert.Equal("x", modalRes)
                Finally
                    KitApp.CloseAll()
                    ownerWinA.Close()
                    ownerWinB.Close()
                End Try
            End Sub)
    End Sub

End Class
