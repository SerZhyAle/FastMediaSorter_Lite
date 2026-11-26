Option Strict On

Imports Fms.UiKit.Host
Imports Fms.UiKit.Model
Imports Fms.UiKit.Shell
Imports Ui.Tests.Fixtures
Imports Ui.Tests.ShellTests
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class NavMemoryFacts

    Private Shared Sub PumpFor(ms As Integer)
        Dim stopAt As Long = Environment.TickCount64 + ms
        While Environment.TickCount64 < stopAt
            Sta.PumpDispatcher()
            Threading.Thread.Sleep(10)
        End While
    End Sub

    <Fact>
    Public Sub FiveTouches_OneSave()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                Dim mem As New NavMemory(host, "ctx") With {.SaveDelay = TimeSpan.FromMilliseconds(50)}
                For i As Integer = 1 To 5
                    mem.Capture("p1", New PageState With {.AnchorId = "r" & i.ToString()})
                Next
                PumpFor(200)
                Assert.Equal(1, host.SaveNavStateCalls)
            End Sub)
    End Sub

    <Fact>
    Public Sub Flush_WithoutChange_DoesNotSave()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                Dim mem As New NavMemory(host, "ctx")
                mem.Flush()
                Assert.Equal(0, host.SaveNavStateCalls)
            End Sub)
    End Sub

    <Fact>
    Public Sub NoContextKey_NeverSaves_And_PageStateOfReturnsCopy()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                Dim mem As New NavMemory(host, Nothing)
                mem.Capture("p1", New PageState With {
                    .Groups = New Dictionary(Of String, Boolean) From {{"g1", False}},
                    .View = "mouse"
                })
                mem.Flush()
                Assert.Equal(0, host.SaveNavStateCalls)

                Dim copy1 = mem.PageStateOf("p1")
                Assert.NotNull(copy1)
                copy1.Groups("g1") = True
                copy1.View = "keys"

                Dim copy2 = mem.PageStateOf("p1")
                Assert.False(copy2.Groups("g1"))
                Assert.Equal("mouse", copy2.View)
            End Sub)
    End Sub

    <Fact>
    Public Sub PageSwitch_Reopen_Fallback_And_ViewRemembered()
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

                Dim makeSpec As Func(Of WindowSpec) =
                    Function()
                        Dim pA As New PageNode("overview", "Overview", "app.info") With {.Content = Function() New SettingsPage()}
                        Dim pB As New PageNode("folders", "Folders", "content.folder") With {.Part = "sharing", .Content = Function() New SettingsPage()}
                        Dim tree As New NavTree With {.Sections = New NavSection() {New NavSection("s", "S") With {.Entries = New NavEntry() {pA, pB}}}}
                        Return New WindowSpec("mem-win", Function() "Mem", Function() tree) With {
                            .ContextKey = "MemCtx",
                            .FirstPage = "overview"
                        }
                    End Function

                Dim spec1 = makeSpec()
                KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {spec1}, Array.Empty(Of DialogScene)()))
                Dim w1 As New KitWindow(spec1, host) With {.Left = -32000}
                w1.Show()
                w1.Navigate("overview")
                stubs("overview").CapturedState = New PageState With {
                    .Groups = New Dictionary(Of String, Boolean) From {{"g1", False}},
                    .View = "mouse"
                }
                w1.Navigate("folders")
                w1.Navigate("overview")
                Assert.NotNull(stubs("overview").LastRestoredState)
                Assert.False(stubs("overview").LastRestoredState.Groups("g1"))
                Assert.Equal("mouse", stubs("overview").LastRestoredState.View)

                w1.Navigate("folders")
                stubs("folders").CapturedState = New PageState With {
                    .Groups = New Dictionary(Of String, Boolean) From {{"g2", True}},
                    .View = "mouse"
                }
                w1.Close()

                Dim w2 As New KitWindow(makeSpec(), host) With {.Left = -32000}
                w2.Show()
                Assert.Equal("folders", w2.CurrentPageId)
                Assert.NotNull(stubs("folders").LastRestoredState)
                Assert.Equal("mouse", stubs("folders").LastRestoredState.View)
                w2.Close()

                host.FixtureParts.RemovePart("sharing")
                Dim w3 As New KitWindow(makeSpec(), host) With {.Left = -32000}
                w3.Show()
                Assert.Equal("overview", w3.CurrentPageId)
                w3.Close()
            End Sub)
    End Sub

End Class
