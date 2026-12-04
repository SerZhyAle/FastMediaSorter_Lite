Option Strict On

Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports fmsl
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell
Imports Ui.Tests.Fixtures
Imports Xunit

' FMSWIN-0476 (21-D1): Hotkeys in the Settings window.
<Trait("Kind", "UiKit")>
Public NotInheritable Class HotkeysPageTests

    Private Shared Function BuildPage(fixture As ViewerFixture) As SettingsPage
        Return CType(HotkeysPage.Node(fixture.Context()).Content.Invoke(), SettingsPage)
    End Function

    Private Shared Function AllRows(page As SettingsPage) As ShortcutSetting()
        Return page.Groups.SelectMany(Function(g) g.Rows).Cast(Of ShortcutSetting)().ToArray()
    End Function

    <Fact>
    Public Sub Page_Has_Seventy_Rows_In_Seven_Groups_Only_Navigation_Open()
        Dim fixture As New ViewerFixture()
        Dim node As PageNode = HotkeysPage.Node(fixture.Context())
        Assert.Equal("hotkeys", node.Id)
        Assert.Equal("hotkeys", node.HelpId)
        Assert.Equal(Localization.T("Переназначьте клавиши действий. Системные сочетания, F11 и Esc остаются за программой."), node.Purpose)

        Dim page As SettingsPage = BuildPage(fixture)
        Assert.Equal(HotkeyBindings.AreaIds(), page.Groups.Select(Function(g) g.Id).ToArray())
        Assert.True(page.Groups(0).InitiallyOpen)
        For i As Integer = 1 To page.Groups.Length - 1
            Assert.False(page.Groups(i).InitiallyOpen, page.Groups(i).Id)
        Next

        Dim rows As ShortcutSetting() = AllRows(page)
        Assert.Equal(CustomHotkeys.Catalog.Count, rows.Length)
        Assert.Equal(70, rows.Length)
        For Each r As ShortcutSetting In rows
            Assert.NotNull(CustomHotkeys.Find(r.Id))
        Next

        Dim slot1 As ShortcutSetting = rows.First(Function(r) r.Id = "recipient1")
        Assert.Equal(Localization.TF("Переместить в папку {0}", CustomHotkeys.SlotDigit(1)), slot1.Caption)
    End Sub

    <Fact>
    Public Sub Format_Refuses_AltF4_Check_Reports_Conflict_And_Write_Reassigns_And_Reloads()
        Dim fixture As New ViewerFixture()
        Dim page As SettingsPage = BuildPage(fixture)
        Dim rows As ShortcutSetting() = AllRows(page)
        Dim first As ShortcutSetting = rows.First(Function(r) Not String.IsNullOrEmpty(r.Read.Invoke()))
        Dim second As ShortcutSetting = rows.First(Function(r) r.Id <> first.Id AndAlso Not String.IsNullOrEmpty(r.Read.Invoke()))
        Dim takenCombo As String = first.Read.Invoke()

        Assert.Equal(String.Empty, second.Format.Invoke(New KeyChord() With {.VirtualKey = &H73, .Alt = True}))
        Dim conflict As String = second.Check.Invoke(takenCombo)
        Assert.NotNull(conflict)
        Assert.Contains(HotkeyBindings.CaptionOf(CustomHotkeys.Find(first.Id)), conflict)

        Assert.True(second.IsDefault.Invoke())
        second.Write.Invoke(takenCombo)
        Assert.Equal(takenCombo, second.Read.Invoke())
        Assert.Equal(String.Empty, first.Read.Invoke())
        Assert.False(second.IsDefault.Invoke())
        Assert.False(first.IsDefault.Invoke())
        Assert.Contains("ReloadCustomHotkeys", fixture.SettingsHost.Calls)

        second.Clear.Invoke()
        Assert.Equal(String.Empty, second.Read.Invoke())
        Assert.False(second.IsDefault.Invoke())

        second.Reset.Invoke()
        Assert.NotEqual(String.Empty, second.Read.Invoke())
        Assert.True(second.IsDefault.Invoke())
    End Sub

    <Fact>
    Public Sub ResetAll_Keeps_Foreign_Ids_And_Catalog_Drops_SpikeText()
        Dim fixture As New ViewerFixture()
        fixture.Preferences.CustomHotkeysJson = "{""futureAction"":""Ctrl+Alt+Z"",""nextFile"":""K""}"
        Dim page As SettingsPage = BuildPage(fixture)
        Dim resetAll As KitCommand = page.Commands.First(Function(c) c.Id = "hotkeys.reset-all")
        Assert.Equal(CommandRank.Destructive, resetAll.Rank)
        Assert.NotNull(resetAll.Confirm)

        Dim session As New StubSession()
        resetAll.Run.Invoke(New CommandContext(Nothing, Nothing, session)).GetAwaiter().GetResult()
        Assert.Contains("futureAction", fixture.Preferences.CustomHotkeysJson)
        Assert.DoesNotContain("nextFile", fixture.Preferences.CustomHotkeysJson)

        Dim cat As KitCatalog = ViewerUiCatalog.Catalog(fixture.Context())
        Assert.Null(cat.Find("spike-text"))
        Dim settings As WindowSpec = cat.Find(SettingsWindow.Id)
        Assert.NotNull(settings)
        Dim hotkeys As PageNode = NavRailBuilder.FindPage(settings.Tree.Invoke(), "hotkeys")
        Assert.NotNull(hotkeys)
        Assert.Equal("hotkeys", hotkeys.HelpId)
    End Sub

    Private NotInheritable Class StubSession
        Implements IPageSession

        Public ReadOnly Property OwnerHandle As IntPtr Implements IPageSession.OwnerHandle
            Get
                Return IntPtr.Zero
            End Get
        End Property

        Public ReadOnly Property Cancel As CancellationToken Implements IPageSession.Cancel
            Get
                Return CancellationToken.None
            End Get
        End Property

        Public Sub Navigate(pageId As String, Optional rowId As String = Nothing) Implements IPageSession.Navigate
        End Sub

        Public Sub OpenWindow(windowId As String, Optional pageId As String = Nothing) Implements IPageSession.OpenWindow
        End Sub

        Public Sub Notify(text As String, Optional tone As Tone = Tone.Neutral) Implements IPageSession.Notify
        End Sub

        Public Function RefreshAsync() As Task Implements IPageSession.RefreshAsync
            Return Task.CompletedTask
        End Function

        Public Function ShowAsync(dialog As DialogSpec) As Task(Of DialogOutcome) Implements IPageSession.ShowAsync
            Return Task.FromResult(Of DialogOutcome)(Nothing)
        End Function

        Public Function RunAsync(job As ProgressDialog) As Task(Of DialogOutcome) Implements IPageSession.RunAsync
            Return Task.FromResult(Of DialogOutcome)(Nothing)
        End Function

        Public Sub CloseWindow(Optional result As Object = Nothing) Implements IPageSession.CloseWindow
        End Sub

        Public Function RunInStatusAsync(caption As String, work As Func(Of IProgressSink, CancellationToken, Task)) As Task Implements IPageSession.RunInStatusAsync
            Return Task.CompletedTask
        End Function

        Public Sub SetTitleDetail(text As String) Implements IPageSession.SetTitleDetail
        End Sub

        Public Sub SetStatus(text As String, Optional tone As Tone = Tone.Neutral) Implements IPageSession.SetStatus
        End Sub
    End Class

End Class
