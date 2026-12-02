Option Strict On
Option Infer On

Imports System.Collections.Generic
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Input
Imports Fms.UiKit.Controls
Imports Fms.UiKit.Model
Imports Xunit

''' <summary>Mouse input as the tree sees it: the preview event, then, when asked, the bubbling one that inherits what
''' the preview handlers decided.</summary>
Friend NotInheritable Class TreeInput
    Private Sub New()
    End Sub

    Friend Shared Sub Mouse(target As UIElement, button As MouseButton, down As Boolean, bubble As Boolean)
        Dim preview As New MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, button) With {
            .RoutedEvent = If(down, UIElement.PreviewMouseDownEvent, UIElement.PreviewMouseUpEvent)
        }
        target.RaiseEvent(preview)
        If Not bubble Then Return
        Dim promoted As New MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, button) With {
            .RoutedEvent = If(down, UIElement.MouseDownEvent, UIElement.MouseUpEvent),
            .Handled = preview.Handled
        }
        target.RaiseEvent(promoted)
    End Sub

    Friend Shared Sub Key(target As UIElement, window As Window, pressed As System.Windows.Input.Key)
        target.RaiseEvent(New KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window), 0, pressed) With {
            .RoutedEvent = UIElement.PreviewKeyDownEvent
        })
    End Sub

End Class

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class KitTreeActivationFacts

    Private NotInheritable Class Seen
        Friend Changed As Integer
        Friend Activated As Integer
    End Class

    <Fact>
    Public Sub A_right_click_and_the_menu_key_open_the_nodes_menu_and_leave_the_selection()
        WithTree(
            Sub(tree As KitTree, win As Window, seen As Seen)
                Dim other As FrameworkElement = tree.FindRowElement("b")
                TreeInput.Mouse(other, MouseButton.Right, down:=True, bubble:=True)
                TreeInput.Mouse(other, MouseButton.Right, down:=False, bubble:=True)
                AssertMenuOf(tree, "b")
                Assert.Equal("a", tree.SelectedId)
                Assert.Equal(0, seen.Changed)

                TreeInput.Key(other, win, Key.Apps)
                AssertMenuOf(tree, "b")
                Assert.Equal("a", tree.SelectedId)
                Assert.Equal(0, seen.Changed)
            End Sub)
    End Sub

    <Fact>
    Public Sub The_selected_node_asked_again_by_a_click_or_Enter_is_activated()
        WithTree(
            Sub(tree As KitTree, win As Window, seen As Seen)
                Dim chosen As FrameworkElement = tree.FindRowElement("a")
                TreeInput.Mouse(chosen, MouseButton.Left, down:=True, bubble:=False)
                TreeInput.Mouse(chosen, MouseButton.Left, down:=False, bubble:=False)
                Assert.Equal(1, seen.Activated)

                ' A release over the selected node alone, or a press on another node, activates nothing.
                TreeInput.Mouse(chosen, MouseButton.Left, down:=False, bubble:=False)
                TreeInput.Mouse(tree.FindRowElement("b"), MouseButton.Left, down:=True, bubble:=False)
                TreeInput.Mouse(tree.FindRowElement("b"), MouseButton.Left, down:=False, bubble:=False)
                Assert.Equal(1, seen.Activated)

                TreeInput.Key(chosen, win, Key.Return)
                Assert.Equal(2, seen.Activated)
                Assert.Equal(0, seen.Changed)

                TreeInput.Key(tree.FindRowElement("b"), win, Key.Return)
                Assert.Equal("b", tree.SelectedId)
                Assert.Equal(1, seen.Changed)
                Assert.Equal(2, seen.Activated)
            End Sub)
    End Sub

    Private Shared Sub AssertMenuOf(tree As KitTree, nodeId As String)
        Dim menu As ContextMenu = tree.OpenedMenu
        Assert.NotNull(menu)
        Try
            Assert.True(menu.IsOpen)
            Assert.Equal("open-" & nodeId, AutomationProperties.GetAutomationId(DirectCast(menu.Items(0), MenuItem)))
        Finally
            menu.IsOpen = False
            tree.OpenedMenu = Nothing
        End Try
    End Sub

    ''' <summary>Two nodes, each with one command of its own; "a" is selected before the counting starts.</summary>
    Private Shared Sub WithTree(body As Action(Of KitTree, Window, Seen))
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim spec As New TreeSpec(
                    "activation-tree",
                    Function() {New TreeNodeSpec("a", "A", "content.folder"), New TreeNodeSpec("b", "B", "content.folder")},
                    Function(id, cancel) Task.FromResult(Array.Empty(Of TreeNodeSpec)())) With {
                    .Commands = Function(id) {New KitCommand("open-" & id, "Open", Function(context) Task.CompletedTask)}
                }
                Dim tree As New KitTree(spec, New FixtureSession(), host)
                Dim win As Window = ListTestHost.ShowElement(tree, 300, 400)
                Try
                    tree.SelectedId = "a"
                    ListTestHost.Pump(win.Dispatcher)
                    Dim seen As New Seen()
                    AddHandler tree.SelectedChanged, Sub(sender As Object, e As EventArgs) seen.Changed += 1
                    AddHandler tree.SelectedActivated, Sub(sender As Object, e As EventArgs) seen.Activated += 1
                    body.Invoke(tree, win, seen)
                Finally
                    System.Windows.Input.Mouse.Capture(Nothing)
                    win.Close()
                End Try
            End Sub)
    End Sub

End Class
