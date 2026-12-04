Option Strict On

Imports System.Threading.Tasks
Imports System.Windows
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell
Imports Ui.Tests.Fixtures
Imports Ui.Tests.ShellTests
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class TrayCloseFacts

    Private Shared Function MakeSpec(id As String, toTray As Func(Of Boolean)) As WindowSpec
        Dim p1 As New PageNode("overview", "Overview", "app.info") With {.Content = Function() New SettingsPage()}
        Dim p2 As New PageNode("folders", "Folders", "content.folder") With {.Content = Function() New SettingsPage()}
        Dim tree As New NavTree With {.Sections = New NavSection() {New NavSection("s", "S") With {.Entries = New NavEntry() {p1, p2}}}}
        Return New WindowSpec(id, Function() id, Function() tree) With {
            .ContextKey = "Ctx_" & id,
            .PlacementKey = "Pl_" & id,
            .FirstPage = "overview",
            .CloseToTray = toTray
        }
    End Function

    Private Shared Sub Prepare(stubs As Dictionary(Of String, StubPageBody), host As ShellFixtureHost, spec As WindowSpec)
        PageHost.RegisterBody(GetType(SettingsPage),
                              Function(p, c, s, h)
                                  Dim st As New StubPageBody(p, c)
                                  stubs(p.Id) = st
                                  Return st
                              End Function)
        KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))
    End Sub

    <Fact>
    Public Sub Close_HidesTheSameWindow_OpenBringsItBack()
        Sta.Run(
            Sub()
                KitApp.CloseAll()
                Dim host As New ShellFixtureHost()
                Dim stubs As New Dictionary(Of String, StubPageBody)(StringComparer.Ordinal)
                Dim toTray As Boolean = True
                Dim spec = MakeSpec("tray-1", Function() toTray)
                Prepare(stubs, host, spec)
                Try
                    Dim w As KitWindow = KitApp.OpenWindow(spec, IntPtr.Zero)
                    w.Left = -32000
                    w.Navigate("folders")
                    Dim saved As Integer = host.SavePlacementCalls

                    w.Close()
                    Sta.PumpDispatcher()

                    Assert.True(w.IsHiddenToTray)
                    Assert.False(w.IsVisible)
                    Assert.Contains(w, KitApp.OpenWindows)
                    Assert.False(w.Session.Cancel.IsCancellationRequested)
                    Assert.True(host.SavePlacementCalls > saved)
                    Assert.Equal(0, stubs("folders").CloseCalls)
                    Assert.False(stubs("folders").ActiveCalls.Last())

                    Dim again As KitWindow = KitApp.OpenWindow(spec, IntPtr.Zero)
                    Sta.PumpDispatcher()
                    Assert.Same(w, again)
                    Assert.True(w.IsVisible)
                    Assert.False(w.IsHiddenToTray)
                    Assert.Equal("folders", w.CurrentPageId)

                    ' The hook is asked at each close.
                    toTray = False
                    w.Close()
                    Sta.PumpDispatcher()
                    Assert.Empty(KitApp.OpenWindows)
                    Assert.Equal(1, stubs("folders").CloseCalls)
                Finally
                    KitApp.CloseAll()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub CloseAll_AClosingOwner_AndAFailingHook_ReallyClose()
        Sta.Run(
            Sub()
                KitApp.CloseAll()
                Dim host As New ShellFixtureHost()
                Dim stubs As New Dictionary(Of String, StubPageBody)(StringComparer.Ordinal)
                Dim fail As Boolean = False
                Dim spec = MakeSpec("tray-2", Function() As Boolean
                                                  If fail Then Throw New InvalidOperationException("boom")
                                                  Return True
                                              End Function)
                Prepare(stubs, host, spec)
                Dim owner As New Window With {.Width = 50, .Height = 50, .Left = -32000, .WindowStyle = WindowStyle.None, .ShowInTaskbar = False}
                owner.Show()
                Try
                    Dim handle As IntPtr = New System.Windows.Interop.WindowInteropHelper(owner).Handle
                    KitApp.OpenWindow(spec, handle).Left = -32000
                    Assert.True(KitApp.CloseOwnedBy(handle))
                    Assert.Empty(KitApp.OpenWindows)

                    KitApp.OpenWindow(spec, IntPtr.Zero).Left = -32000
                    KitApp.CloseAll()
                    Assert.Empty(KitApp.OpenWindows)

                    fail = True
                    Dim w = KitApp.OpenWindow(spec, IntPtr.Zero)
                    w.Left = -32000
                    w.Close()
                    Sta.PumpDispatcher()
                    Assert.Empty(KitApp.OpenWindows)
                Finally
                    KitApp.CloseAll()
                    owner.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub PendingDraft_IsAskedBeforeTheWindowHides()
        Sta.Run(
            Sub()
                KitApp.CloseAll()
                Dim host As New ShellFixtureHost()
                Dim stubs As New Dictionary(Of String, StubPageBody)(StringComparer.Ordinal)
                Dim spec = MakeSpec("tray-3", Function() True)
                spec.DraftQuestion = Function(leave) New QuestionDialog("draft", "Draft", "Leave?")
                Prepare(stubs, host, spec)
                Try
                    Dim w As KitWindow = KitApp.OpenWindow(spec, IntPtr.Zero)
                    w.Left = -32000
                    stubs("overview").HasPendingDraft = True
                    stubs("overview").ResolvesDraft = True
                    Dim chosen As String = "cancel"
                    w.DraftAsker = Function(q) Task.FromResult(New DialogOutcome(chosen, AnswerRole.Other, False, Nothing, Nothing))

                    w.Close()
                    Sta.PumpDispatcher()
                    Assert.True(w.IsVisible)
                    Assert.False(w.IsHiddenToTray)

                    chosen = "discard"
                    w.Close()
                    Sta.PumpDispatcher()
                    Assert.True(w.IsHiddenToTray)
                    Assert.Equal(1, stubs("overview").DiscardDraftCalls)
                    Assert.Contains(w, KitApp.OpenWindows)
                Finally
                    KitApp.CloseAll()
                End Try
            End Sub)
    End Sub

End Class
