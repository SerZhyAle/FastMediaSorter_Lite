Option Strict On

Imports System.Linq
Imports System.Reflection
Imports fmsl
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell
Imports Ui.Tests.Fixtures
Imports Ui.Tests.ShellTests
Imports Xunit

' FMSWIN-0393 20-B2: the opener of the window `settings`. OpenSettings itself reaches the viewer's default
' instance, which a unit fact does not create, so the open facts drive KitApp.OpenWindow - the call
' KitWindows.Open ends in - with the real spec id and the real alias map over a tree of stub pages.
<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class SettingsOpenerTests

    Private Shared Function StubPage(id As String) As PageNode
        Return New PageNode(id, id, "app.info") With {.Content = Function() New SettingsPage()}
    End Function

    Private Shared Function SpecOf(ParamArray pageIds As String()) As WindowSpec
        Dim entries As NavEntry() = pageIds.Select(Function(p) CType(StubPage(p), NavEntry)).ToArray()
        Dim tree As New NavTree With {.Sections = New NavSection() {New NavSection("s", "S") With {.Entries = entries}}}
        Return New WindowSpec(SettingsWindow.Id, Function() "Settings", Function() tree) With {
            .Modal = False,
            .FirstPage = "general",
            .Aliases = SettingsWindow.Aliases}
    End Function

    Private Shared Function Open(spec As WindowSpec, host As ShellFixtureHost, pageId As String, rowId As String,
                                 stubs As List(Of Tuple(Of String, StubPageBody)),
                                 ByRef restore As Action) As KitWindow
        Dim factoriesField As FieldInfo = GetType(PageHost).GetField("BodyFactories", BindingFlags.NonPublic Or BindingFlags.Static)
        Dim factories As System.Collections.IDictionary = DirectCast(factoriesField.GetValue(Nothing), System.Collections.IDictionary)
        Dim settingsKey As Type = GetType(SettingsPage)
        Dim hadPrevious As Boolean = factories.Contains(settingsKey)
        Dim previous As Object = If(hadPrevious, factories(settingsKey), Nothing)
        restore = Sub()
                      If hadPrevious Then
                          factories(settingsKey) = previous
                      Else
                          factories.Remove(settingsKey)
                      End If
                  End Sub
        PageHost.RegisterBody(settingsKey,
                              Function(p, c, s, h)
                                  Dim st As New StubPageBody(p, c)
                                  stubs.Add(Tuple.Create(p.Id, st))
                                  Return st
                              End Function)
        KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))
        Dim w As KitWindow = KitApp.OpenWindow(spec, IntPtr.Zero, pageId, rowId)
        w.Left = -32000
        Return w
    End Function

    <Fact>
    Public Sub Open_AliasedRetiredId_ReachesItsPage()
        Sta.Run(
            Sub()
                KitApp.CloseAll()
                Dim stubs As New List(Of Tuple(Of String, StubPageBody))()
                Dim restore As Action = Nothing
                Dim w As KitWindow = Nothing
                Try
                    w = Open(SpecOf("general", "devices", "history"), New ShellFixtureHost(), "resources/devices", Nothing, stubs, restore)
                    Assert.Equal("devices", w.CurrentPageId)
                Finally
                    w?.Close()
                    restore?.Invoke()
                End Try

                ' KIT REQUEST (section 6 R-10): the alias files/history -> history/history has a "page/group" value;
                ' KitWindow.Navigate / ShellRules.ResolvePage look up the page id "history/history" as a whole, so the
                ' open falls back to the first page. The fact for the group follows the kit fix.
            End Sub)
    End Sub

    <Fact>
    Public Sub Open_NodeAbsentFromTheTree_FallsBackToGeneral()
        Sta.Run(
            Sub()
                KitApp.CloseAll()
                Dim stubs As New List(Of Tuple(Of String, StubPageBody))()
                Dim restore As Action = Nothing
                Dim w As KitWindow = Nothing
                Try
                    w = Open(SpecOf("general"), New ShellFixtureHost(), "resources/devices", Nothing, stubs, restore)
                    Assert.Equal("general", w.CurrentPageId)
                Finally
                    w?.Close()
                    restore?.Invoke()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Open_NothingAndNoRememberedPage_IsGeneral_And_SecondOpenIsTheSameWindow()
        Sta.Run(
            Sub()
                KitApp.CloseAll()
                Dim stubs As New List(Of Tuple(Of String, StubPageBody))()
                Dim spec As WindowSpec = SpecOf("general", "devices")
                Dim restore As Action = Nothing
                Dim w As KitWindow = Nothing
                Try
                    w = Open(spec, New ShellFixtureHost(), Nothing, Nothing, stubs, restore)
                    Assert.Equal("general", w.CurrentPageId)
                    Dim again As KitWindow = KitApp.OpenWindow(spec, IntPtr.Zero, "devices", Nothing)
                    Assert.Same(w, again)
                    Assert.Single(KitApp.OpenWindows)
                    Assert.Equal("devices", w.CurrentPageId)
                    Assert.Same(w, KitWindows.Find(SettingsWindow.Id))
                    Assert.True(SettingsWindowOpener.IsOpen)
                Finally
                    w?.Close()
                    restore?.Invoke()
                End Try
                Assert.False(SettingsWindowOpener.IsOpen)
            End Sub)
    End Sub

    ' R-23: the window's own Applied; the shared Current.Applied is set and reset by the hotkeys opener.
    <Fact>
    Public Sub SettingsContext_HasItsOwnApplied_NotTheSharedOne()
        Dim currentField As FieldInfo = GetType(ViewerPageContext).GetField("_current", BindingFlags.NonPublic Or BindingFlags.Static)
        Dim ownField As FieldInfo = GetType(SettingsWindowOpener).GetField("_settingsContext", BindingFlags.NonPublic Or BindingFlags.Static)
        Assert.NotNull(currentField)
        Assert.NotNull(ownField)
        Dim savedCurrent As Object = currentField.GetValue(Nothing)
        Dim savedOwn As Object = ownField.GetValue(Nothing)
        Try
            Dim fixture As New ViewerFixture()
            Dim common As ViewerPageContext = fixture.Context()
            currentField.SetValue(Nothing, common)
            ownField.SetValue(Nothing, Nothing)

            Dim own As ViewerPageContext = SettingsWindowOpener.SettingsContext()
            Assert.NotSame(common, own)
            Assert.Same(common.Host, own.Host)
            Assert.Same(own, SettingsWindowOpener.SettingsContext())

            ' what the hotkeys opener leaves behind on the shared context
            common.Applied = Sub() Return
            own.Applied.Invoke()
            Assert.Equal(1, Enumerable.Count(fixture.SettingsHost.Calls, Function(c) c = "ApplyPreferences"))
        Finally
            currentField.SetValue(Nothing, savedCurrent)
            ownField.SetValue(Nothing, savedOwn)
        End Try
    End Sub

End Class
