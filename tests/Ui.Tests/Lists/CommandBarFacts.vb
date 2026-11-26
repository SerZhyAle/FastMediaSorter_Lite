Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Media
Imports Fms.UiKit.Controls
Imports Fms.UiKit.Glyphs
Imports Fms.UiKit.Lists
Imports Fms.UiKit.Model
Imports Fms.UiKit.Shell
Imports Ui.Tests.Fixtures
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class CommandBarFacts
    <Theory>
    <InlineData(2000, True)>
    <InlineData(200, False)>
    Public Sub OverflowRetainsThePrimaryAndKeepsMenuOrder(width As Double, wide As Boolean)
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                Dim catalog As New KitCatalog("test", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)())
                KitApp.EnsureForTest(host, catalog)
                Dim session As New FixtureSession()
                Dim context As Func(Of CommandContext) = Function() New CommandContext({"a"}, Nothing, session)
                Dim commands = ListFixtures.Operations(ListFixtures.Rows(0), New List(Of String)()).Commands
                Dim bar As New KitCommandBar(commands, context)
                Dim root As New Border With {.Child = bar}
                Dim window As New Window With {.Content = root}
                Try
                    root.Measure(New Size(width, 120))
                    root.Arrange(New Rect(0, 0, width, root.DesiredSize.Height))
                    root.UpdateLayout()

                    Assert.NotNull(bar.Template)
                    Dim surface = Assert.IsType(Of ContentControl)(bar.Template.FindName("PART_Items", bar))
                    Assert.IsAssignableFrom(Of Panel)(surface.Content)
                    Dim buttons = Descendants(Of Button)(bar).Where(Function(button) button.Visibility = Visibility.Visible).ToArray()
                    Dim ids = buttons.Select(Function(button) AutomationProperties.GetAutomationId(button)).ToArray()
                    Dim expected = If(wide, {"create", "edit", "run", "delete", "@more"}, {"create", "@more"})
                    Assert.Equal(expected, ids)

                    Dim menu = buttons.Last().ContextMenu
                    Assert.NotNull(menu)
                    Dim menuIds = menu.Items.OfType(Of MenuItem)().Select(Function(item) AutomationProperties.GetAutomationId(item))
                    Assert.Equal(If(wide, {"export"}, {"edit", "run", "delete", "export"}), menuIds)
                Finally
                    window.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub DangerNoteAnnouncesItselfAndUsesAnAccessibleCommand()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                KitApp.EnsureForTest(host, New KitCatalog("test", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))
                Dim note As New NoteLine(host)
                Assert.Equal(Visibility.Collapsed, note.Visibility)

                Dim session As New FixtureSession()
                note.Tone = Tone.Danger
                note.Text = "The list could not be loaded."
                note.CommandContext = Function() New CommandContext(Nothing, Nothing, session)
                note.Command = New KitCommand("retry", "Retry", Function(context) Task.CompletedTask)
                note.Measure(New Size(600, 120))
                note.Arrange(New Rect(0, 0, 600, note.DesiredSize.Height))
                note.UpdateLayout()

                Assert.Equal(AutomationLiveSetting.Assertive, AutomationProperties.GetLiveSetting(note))
                Assert.Equal("status.error", Assert.Single(Descendants(Of KitGlyph)(note)).GlyphId)
                Assert.True(Assert.Single(Descendants(Of KitCommandButton)(note)).ActualHeight >= host.Metrics().TargetMin)
            End Sub)
    End Sub

    Private Shared Iterator Function Descendants(Of T As DependencyObject)(root As DependencyObject) As IEnumerable(Of T)
        For index As Integer = 0 To VisualTreeHelper.GetChildrenCount(root) - 1
            Dim child = VisualTreeHelper.GetChild(root, index)
            Dim match = TryCast(child, T)
            If match IsNot Nothing Then Yield match
            For Each nested As T In Descendants(Of T)(child)
                Yield nested
            Next
        Next
    End Function
End Class
