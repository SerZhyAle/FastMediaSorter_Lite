Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Media
Imports Sza.UiKit.Controls
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Glyphs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Probe
Imports Ui.Tests.Fixtures
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class ModalChromeFacts

    <Fact>
    Public Sub Help_button_visibility_routing_header_mark_and_swap_view()
        Sta.Run(
            Sub()
                Using host = FixtureHost.ForManager()
                    Sza.UiKit.Shell.KitApp.EnsureForTest(host, New KitCatalog("fixture", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))

                    ' No HelpSurface -> no header band, 3 rows, no help button
                    Dim plainSpec As New QuestionDialog("q.plain", "Plain", "Body")
                    Dim plainDlg = KitDialogs.Build(plainSpec, host)
                    Try
                        Assert.Null(plainDlg.HelpButton)
                        Dim plainRoot = Assert.IsType(Of Grid)(plainDlg.Content)
                        Assert.Equal(3, plainRoot.RowDefinitions.Count)
                    Finally
                        If plainDlg.IsLoaded Then plainDlg.Close()
                    End Try

                    ' Unknown HelpSurface -> no help button, 3 rows
                    Dim unknownSpec As New QuestionDialog("q.unknown", "Unknown", "Body") With {
                        .HelpSurface = "no-such-surface"}
                    Dim unknownDlg = KitDialogs.Build(unknownSpec, host)
                    Try
                        Assert.Null(unknownDlg.HelpButton)
                        Dim unknownRoot = Assert.IsType(Of Grid)(unknownDlg.Content)
                        Assert.Equal(3, unknownRoot.RowDefinitions.Count)
                    Finally
                        If unknownDlg.IsLoaded Then unknownDlg.Close()
                    End Try

                    ' Known HelpSurface without HeaderMark (e.g. scheduled-operation) -> visible PART_Help in AnswerBar, 3 rows
                    Dim opSpec As New QuestionDialog("q.sched", "Scheduled", "Body") With {
                        .HelpSurface = "scheduled-operation",
                        .HelpAnchor = "preview"}
                    Dim opDlg = KitDialogs.Build(opSpec, host)
                    opDlg.Left = -20000
                    opDlg.Top = -20000
                    opDlg.ShowActivated = False
                    opDlg.Show()
                    Try
                        ListTestHost.Pump(opDlg.Dispatcher)
                        Dim root = Assert.IsType(Of Grid)(opDlg.Content)
                        Assert.Equal(3, root.RowDefinitions.Count)
                        Assert.NotNull(opDlg.HelpButton)
                        Assert.Equal("PART_Help", opDlg.HelpButton.Name)
                        Assert.Equal(Visibility.Visible, opDlg.HelpButton.Visibility)
                        Assert.Equal("help", AutomationProperties.GetAutomationId(opDlg.HelpButton))
                        Assert.False(String.IsNullOrWhiteSpace(AutomationProperties.GetName(opDlg.HelpButton)))
                        Assert.Same(opDlg.HelpButton, FindButtonByAutomationId(opDlg.Bar, "help"))

                        host.HelpOpened.Clear()
                        opDlg.HelpButton.RaiseEvent(New RoutedEventArgs(Button.ClickEvent))
                        Assert.Single(host.HelpOpened)
                        Dim clickedRoute = host.HelpOpened(0)

                        host.HelpOpened.Clear()
                        Assert.True(opDlg.OpenHelp(Nothing))
                        Assert.Single(host.HelpOpened)
                        Assert.Equal(clickedRoute, host.HelpOpened(0))
                        Assert.Equal("scheduled-operation#preview", clickedRoute)

                        ' SwapView to spec without help removes PART_Help from dialog and AnswerBar (still 3 rows)
                        opDlg.SwapView(plainSpec, New QuestionView(plainSpec, host))
                        ListTestHost.Pump(opDlg.Dispatcher)
                        Assert.Null(opDlg.HelpButton)
                        Assert.Null(FindButtonByAutomationId(opDlg.Bar, "help"))
                        Assert.Equal(3, root.RowDefinitions.Count)

                        ' SwapView back to spec with help restores PART_Help inside AnswerBar, 3 rows, and new route
                        Dim diskSpec As New QuestionDialog("q.disk", "Disk", "Body") With {
                            .HelpSurface = "scheduled-operation",
                            .HelpAnchor = "drive-side"}
                        opDlg.SwapView(diskSpec, New QuestionView(diskSpec, host))
                        ListTestHost.Pump(opDlg.Dispatcher)
                        Assert.NotNull(opDlg.HelpButton)
                        Assert.Same(opDlg.HelpButton, FindButtonByAutomationId(opDlg.Bar, "help"))
                        Assert.Equal(3, root.RowDefinitions.Count)

                        host.HelpOpened.Clear()
                        opDlg.HelpButton.RaiseEvent(New RoutedEventArgs(Button.ClickEvent))
                        Assert.Equal({"scheduled-operation#drive-side"}, host.HelpOpened.ToArray())

                        ' SwapView to HeaderMark + HelpSurface adds row 4, moves PART_Help to header band, and removes it from AnswerBar
                        Dim swapMarkedSpec As New QuestionDialog("q.marked.swap", "Marked", "Body") With {
                            .HeaderMark = "exchange-mark",
                            .HelpSurface = "scheduled-operation"}
                        opDlg.SwapView(swapMarkedSpec, New QuestionView(swapMarkedSpec, host))
                        ListTestHost.Pump(opDlg.Dispatcher)
                        Assert.Equal(4, root.RowDefinitions.Count)
                        Assert.NotNull(opDlg.HelpButton)
                        Assert.Equal(2, Grid.GetColumn(opDlg.HelpButton))
                        Assert.Null(FindButtonByAutomationId(opDlg.Bar, "help"))
                    Finally
                        If opDlg.IsLoaded Then opDlg.Close()
                    End Try

                    ' HeaderMark + HelpSurface keeps 4 rows and places PART_Help in column 2
                    Dim markedSpec As New QuestionDialog("q.marked", "Marked", "Body") With {
                        .HeaderMark = "exchange-mark",
                        .HelpSurface = "scheduled-operation"}
                    Dim markedBody = KitDialogs.BuildBody(markedSpec, host)
                    Dim markedRoot = Assert.IsType(Of Grid)(markedBody)
                    Assert.Equal(4, markedRoot.RowDefinitions.Count)
                    Dim markedHelp = FindButtonByAutomationId(markedRoot, "help")
                    Assert.NotNull(markedHelp)
                    Assert.Equal(2, Grid.GetColumn(markedHelp))
                End Using
            End Sub)
    End Sub

    <Fact>
    Public Sub Modal_owner_scope_dims_disables_and_restores_across_nested_and_exception_paths()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost(dark:=False, factor:=1.0)
                Dim pal = ScenePalettes.For("light")
                host.SetPalette(pal)
                host.RaiseThemeChanged()

                Dim commands As KitCommand() = {
                    New KitCommand("managerSchedRemote", "On another device..", Function(ctx) Task.CompletedTask) With {
                        .Glyph = "content.devices",
                        .Place = CommandPlace.Bar},
                    New KitCommand("managerSchedRunAll", "Run all", Function(ctx) Task.CompletedTask) With {
                        .Glyph = "media.play",
                        .Place = CommandPlace.More}}
                Dim bar As New KitCommandBar(commands, Function() New CommandContext(Nothing, Nothing, Nothing))
                Dim content As New StackPanel()
                content.Children.Add(bar)

                Dim owner As New Window With {
                    .WindowStyle = WindowStyle.None,
                    .ShowInTaskbar = False,
                    .ShowActivated = False,
                    .Left = -20000,
                    .Top = -20000,
                    .Width = 500,
                    .Height = 120,
                    .Content = content}
                Dim innerOwner As New Window With {
                    .WindowStyle = WindowStyle.None,
                    .ShowInTaskbar = False,
                    .ShowActivated = False,
                    .Left = -20000,
                    .Top = -20000,
                    .Width = 300,
                    .Height = 100,
                    .Content = New Border()}
                Dim emptyOwner As New Window With {.Content = Nothing}

                owner.Show()
                innerOwner.Show()
                Try
                    ListTestHost.Pump(owner.Dispatcher)
                    owner.UpdateLayout()

                    Dim remoteBtn = FindButtonByAutomationId(bar, "managerSchedRemote")
                    Dim moreBtn = FindButtonByAutomationId(bar, "@more")
                    Assert.NotNull(remoteBtn)
                    Assert.NotNull(moreBtn)
                    Dim remoteGlyph = FindVisual(Of KitGlyph)(remoteBtn)
                    Dim moreGlyph = FindVisual(Of KitGlyph)(moreBtn)
                    Assert.NotNull(remoteGlyph)
                    Assert.NotNull(moreGlyph)

                    Assert.Equal(DependencyProperty.UnsetValue, content.ReadLocalValue(UIElement.IsEnabledProperty))
                    Assert.Equal(DependencyProperty.UnsetValue, content.ReadLocalValue(UIElement.OpacityProperty))
                    Assert.True(remoteBtn.IsEnabled)
                    Assert.True(moreBtn.IsEnabled)
                    Assert.Equal(pal.ColorOf("TextPrimary"), Assert.IsType(Of SolidColorBrush)(remoteGlyph.Ink).Color)
                    Assert.Equal(pal.ColorOf("TextPrimary"), Assert.IsType(Of SolidColorBrush)(moreGlyph.Ink).Color)

                    ' Empty owner without content is a safe no-op
                    Assert.Null(KitDialogs.BeginModalOwnerScope(emptyOwner, host))

                    ' Same-owner nested scopes (0 -> 1 -> 2 -> 1 -> 0) do not double-dim or prematurely restore
                    Using outer = KitDialogs.BeginModalOwnerScope(owner, host)
                        Assert.NotNull(outer)
                        ListTestHost.Pump(owner.Dispatcher)
                        Assert.False(content.IsEnabled)
                        Assert.Equal(KitDialogs.ModalOwnerDimOpacity, content.Opacity, 3)
                        Assert.False(remoteBtn.IsEnabled)
                        Assert.False(moreBtn.IsEnabled)
                        Assert.Equal(pal.ColorOf("TextDisabled"), Assert.IsType(Of SolidColorBrush)(remoteGlyph.Ink).Color)
                        Assert.Equal(pal.ColorOf("TextDisabled"), Assert.IsType(Of SolidColorBrush)(moreGlyph.Ink).Color)

                        Using nested = KitDialogs.BeginModalOwnerScope(owner, host)
                            Assert.NotNull(nested)
                            Assert.False(content.IsEnabled)
                            Assert.Equal(KitDialogs.ModalOwnerDimOpacity, content.Opacity, 3)
                        End Using

                        ' Still disabled and dimmed until outer exits
                        Assert.False(content.IsEnabled)
                        Assert.Equal(KitDialogs.ModalOwnerDimOpacity, content.Opacity, 3)
                        Assert.False(remoteBtn.IsEnabled)
                        Assert.False(moreBtn.IsEnabled)

                        ' Stacked distinct owner dims/restores independently
                        Dim innerContent = DirectCast(innerOwner.Content, UIElement)
                        Using innerScope = KitDialogs.BeginModalOwnerScope(innerOwner, host)
                            Assert.False(innerContent.IsEnabled)
                            Assert.Equal(KitDialogs.ModalOwnerDimOpacity, innerContent.Opacity, 3)
                            Assert.False(content.IsEnabled)
                        End Using
                        Assert.True(innerContent.IsEnabled)
                        Assert.Equal(1.0, innerContent.Opacity, 3)
                        Assert.False(content.IsEnabled)
                    End Using

                    ListTestHost.Pump(owner.Dispatcher)
                    Assert.Equal(DependencyProperty.UnsetValue, content.ReadLocalValue(UIElement.IsEnabledProperty))
                    Assert.Equal(DependencyProperty.UnsetValue, content.ReadLocalValue(UIElement.OpacityProperty))
                    Assert.True(remoteBtn.IsEnabled)
                    Assert.True(moreBtn.IsEnabled)
                    Assert.Equal(pal.ColorOf("TextPrimary"), Assert.IsType(Of SolidColorBrush)(remoteGlyph.Ink).Color)
                    Assert.Equal(pal.ColorOf("TextPrimary"), Assert.IsType(Of SolidColorBrush)(moreGlyph.Ink).Color)

                    ' Exception safety restores prior state
                    Try
                        Using scope = KitDialogs.BeginModalOwnerScope(owner, host)
                            Assert.False(content.IsEnabled)
                            Throw New InvalidOperationException("Simulated dialog failure")
                        End Using
                    Catch ex As InvalidOperationException
                    End Try
                    Assert.True(content.IsEnabled)
                    Assert.Equal(1.0, content.Opacity, 3)

                    ' High contrast disables without reducing opacity
                    host.IsHighContrast = True
                    Using hcScope = KitDialogs.BeginModalOwnerScope(owner, host)
                        Assert.False(content.IsEnabled)
                        Assert.Equal(1.0, content.Opacity, 3)
                    End Using
                    Assert.True(content.IsEnabled)
                    Assert.Equal(1.0, content.Opacity, 3)
                Finally
                    If innerOwner.IsLoaded Then innerOwner.Close()
                    If owner.IsLoaded Then owner.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Disabled_primary_command_and_help_mark_apply_disabled_visual_triggers()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost(dark:=False, factor:=1.0)
                Dim pal = ScenePalettes.For("light")
                host.SetPalette(pal)
                host.RaiseThemeChanged()

                Dim primaryBtn As New Button With {.Content = "Primary"}
                primaryBtn.SetResourceReference(FrameworkElement.StyleProperty, "Kit.PrimaryCommand")
                Dim helpBtn As New Button With {.Content = New KitGlyph With {.GlyphId = "app.help", .Side = 16.0}}
                helpBtn.SetResourceReference(FrameworkElement.StyleProperty, "Shell.HelpMark")

                Dim panel As New StackPanel With {.Orientation = Orientation.Horizontal}
                panel.Children.Add(primaryBtn)
                panel.Children.Add(helpBtn)

                Dim win = ListTestHost.ShowElement(panel, 240, 80)
                Try
                    Assert.Equal(pal.ColorOf("AccentRing"), Assert.IsType(Of SolidColorBrush)(primaryBtn.BorderBrush).Color)
                    Assert.Equal(pal.ColorOf("TextPrimary"), Assert.IsType(Of SolidColorBrush)(helpBtn.Foreground).Color)

                    panel.IsEnabled = False
                    ListTestHost.Pump(win.Dispatcher)
                    win.UpdateLayout()

                    Assert.Equal(pal.ColorOf("Hairline"), Assert.IsType(Of SolidColorBrush)(primaryBtn.BorderBrush).Color)
                    Assert.Equal(pal.ColorOf("TextDisabled"), Assert.IsType(Of SolidColorBrush)(helpBtn.Foreground).Color)

                    panel.IsEnabled = True
                    ListTestHost.Pump(win.Dispatcher)
                    win.UpdateLayout()

                    Assert.Equal(pal.ColorOf("AccentRing"), Assert.IsType(Of SolidColorBrush)(primaryBtn.BorderBrush).Color)
                    Assert.Equal(pal.ColorOf("TextPrimary"), Assert.IsType(Of SolidColorBrush)(helpBtn.Foreground).Color)
                Finally
                    If win.IsLoaded Then win.Close()
                End Try
            End Sub)
    End Sub

    Private Shared Function FindButtonByAutomationId(root As DependencyObject, automationId As String) As Button
        If root Is Nothing Then Return Nothing
        Dim btn = TryCast(root, Button)
        If btn IsNot Nothing AndAlso String.Equals(AutomationProperties.GetAutomationId(btn), automationId, StringComparison.Ordinal) Then
            Return btn
        End If
        Dim count = VisualTreeHelper.GetChildrenCount(root)
        For i As Integer = 0 To count - 1
            Dim hit = FindButtonByAutomationId(VisualTreeHelper.GetChild(root, i), automationId)
            If hit IsNot Nothing Then Return hit
        Next
        Return Nothing
    End Function

    Private Shared Function FindVisual(Of T As DependencyObject)(root As DependencyObject) As T
        If root Is Nothing Then Return Nothing
        If TypeOf root Is T Then Return DirectCast(root, T)
        Dim count = VisualTreeHelper.GetChildrenCount(root)
        For i As Integer = 0 To count - 1
            Dim hit = FindVisual(Of T)(VisualTreeHelper.GetChild(root, i))
            If hit IsNot Nothing Then Return hit
        Next
        Return Nothing
    End Function

End Class
