#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>FMSWIN-1548: a command menu dropped under the button that opened it. It touches WPF controls, which the
''' declaration files under src/Ui do not name outside a Create lambda (source scan S3).</summary>
Friend NotInheritable Class KitAnchoredMenu

    Private Sub New()
    End Sub

    Friend Shared Function Show(items As KitCommand(), c As CommandContext) As Task
        If items Is Nothing OrElse items.Length = 0 Then Return Task.CompletedTask
        Dim menu As System.Windows.Controls.ContextMenu = Sza.UiKit.Lists.KitMenus.Create(items, Function() c)
        Dim anchor As System.Windows.UIElement = FindAnchor(TryCast(System.Windows.Input.Keyboard.FocusedElement, System.Windows.DependencyObject))
        If anchor Is Nothing Then
            anchor = FindAnchor(TryCast(System.Windows.Input.Mouse.DirectlyOver, System.Windows.DependencyObject))
        End If
        If anchor IsNot Nothing Then
            menu.PlacementTarget = anchor
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom
        Else
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint
        End If
        menu.IsOpen = True
        Return Task.CompletedTask
    End Function

    Private Shared Function FindAnchor(node As System.Windows.DependencyObject) As System.Windows.UIElement
        Dim current As System.Windows.DependencyObject = node
        While current IsNot Nothing
            If TypeOf current Is System.Windows.Controls.Primitives.ButtonBase Then
                Return DirectCast(current, System.Windows.UIElement)
            End If
            If TypeOf current Is System.Windows.Media.Visual OrElse TypeOf current Is System.Windows.Media.Media3D.Visual3D Then
                current = System.Windows.Media.VisualTreeHelper.GetParent(current)
            Else
                current = System.Windows.LogicalTreeHelper.GetParent(current)
            End If
        End While
        Return Nothing
    End Function

End Class
#End If
