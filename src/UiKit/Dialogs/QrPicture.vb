Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Automation.Peers
Imports System.Windows.Automation.Provider
Imports System.Windows.Controls
Imports System.Windows.Input
Imports System.Windows.Media

Namespace Dialogs

    ''' <summary>The picture of a hand-over frame: black on white in every theme, focusable, one action.
    ''' A left click, Space or the automation Invoke raise Activated; a right or middle click raises Dismissed.
    ''' Enter stays with the dialog's default answer.</summary>
    Friend NotInheritable Class QrPicture
        Inherits Border

        Private ReadOnly _image As Image
        Private _pressed As MouseButton?

        Friend Event Activated As EventHandler
        Friend Event Dismissed As EventHandler

        Friend Sub New(name As String)
            Focusable = True
            Background = Brushes.White   ' a scanner needs a light ground whatever the theme
            SetResourceReference(Border.BorderThicknessProperty, "Metric.BorderThickness")
            SetResourceReference(Border.BorderBrushProperty, "Theme.Border")
            AutomationProperties.SetAutomationId(Me, "handover-picture")
            AutomationProperties.SetName(Me, If(name, ""))
            _image = New Image With {.Stretch = Stretch.Uniform}
            RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.NearestNeighbor)
            Child = _image
        End Sub

        Friend Property Source As ImageSource
            Get
                Return _image.Source
            End Get
            Set(value As ImageSource)
                _image.Source = value
            End Set
        End Property

        Friend Sub Activate()
            RaiseEvent Activated(Me, EventArgs.Empty)
        End Sub

        Friend Sub Dismiss()
            RaiseEvent Dismissed(Me, EventArgs.Empty)
        End Sub

        Protected Overrides Sub OnIsKeyboardFocusedChanged(e As DependencyPropertyChangedEventArgs)
            MyBase.OnIsKeyboardFocusedChanged(e)
            SetResourceReference(Border.BorderBrushProperty, If(IsKeyboardFocused, "Theme.AccentRing", "Theme.Border"))
        End Sub

        Protected Overrides Sub OnMouseDown(e As MouseButtonEventArgs)
            MyBase.OnMouseDown(e)
            If e.ChangedButton <> MouseButton.Left AndAlso e.ChangedButton <> MouseButton.Right AndAlso
               e.ChangedButton <> MouseButton.Middle Then Return
            _pressed = e.ChangedButton
            If e.ChangedButton = MouseButton.Left Then Focus()
            CaptureMouse()
            e.Handled = True
        End Sub

        ' The action runs on the release, and only over the picture, as a button does.
        Protected Overrides Sub OnMouseUp(e As MouseButtonEventArgs)
            MyBase.OnMouseUp(e)
            If Not _pressed.HasValue OrElse _pressed.Value <> e.ChangedButton Then Return
            _pressed = Nothing
            ReleaseMouseCapture()
            e.Handled = True
            Dim at As Point = e.GetPosition(Me)
            If at.X < 0 OrElse at.Y < 0 OrElse at.X > ActualWidth OrElse at.Y > ActualHeight Then Return
            If e.ChangedButton = MouseButton.Left Then
                Activate()
            Else
                Dismiss()
            End If
        End Sub

        Protected Overrides Sub OnKeyDown(e As KeyEventArgs)
            MyBase.OnKeyDown(e)
            If e.Handled OrElse e.Key <> Key.Space OrElse Keyboard.Modifiers <> ModifierKeys.None Then Return
            e.Handled = True
            If Not e.IsRepeat Then Activate()
        End Sub

        Protected Overrides Function OnCreateAutomationPeer() As AutomationPeer
            Return New QrPicturePeer(Me)
        End Function

        Private NotInheritable Class QrPicturePeer
            Inherits FrameworkElementAutomationPeer
            Implements IInvokeProvider

            Friend Sub New(owner As QrPicture)
                MyBase.New(owner)
            End Sub

            Public Overrides Function GetPattern(patternInterface As PatternInterface) As Object
                If patternInterface = PatternInterface.Invoke Then Return Me
                Return MyBase.GetPattern(patternInterface)
            End Function

            Protected Overrides Function GetAutomationControlTypeCore() As AutomationControlType
                Return AutomationControlType.Button
            End Function

            Protected Overrides Function GetClassNameCore() As String
                Return NameOf(QrPicture)
            End Function

            Private Sub Invoke() Implements IInvokeProvider.Invoke
                Dim picture = DirectCast(Owner, QrPicture)
                picture.Dispatcher.BeginInvoke(New Action(AddressOf picture.Activate))
            End Sub
        End Class

    End Class

    ''' <summary>Holds its child square and centred: the preferred side, cut down to the room there is, or with
    ''' Fill all the room there is. Never under MinimumSide.</summary>
    Friend NotInheritable Class QrSquare
        Inherits Decorator

        Friend Const MinimumSide As Double = 160.0

        Friend Property PreferredSide As Double = MinimumSide
        Friend Property Fill As Boolean

        ''' <summary>The side the child was last arranged with.</summary>
        Friend ReadOnly Property Side As Double
            Get
                Return _side
            End Get
        End Property

        Private _side As Double

        Friend Shared Function SideFor(width As Double, height As Double, preferred As Double, fill As Boolean) As Double
            Dim room As Double = Math.Min(width, height)
            Dim side As Double
            If fill Then
                side = If(Double.IsInfinity(room), preferred, room)
            Else
                side = Math.Min(room, preferred)
            End If
            Return Math.Max(MinimumSide, side)
        End Function

        Protected Overrides Function MeasureOverride(constraint As Size) As Size
            Dim side As Double = SideFor(constraint.Width, constraint.Height, PreferredSide, Fill)
            Child?.Measure(New Size(side, side))
            Return New Size(side, side)
        End Function

        Protected Overrides Function ArrangeOverride(arrangeSize As Size) As Size
            _side = SideFor(arrangeSize.Width, arrangeSize.Height, PreferredSide, Fill)
            Child?.Arrange(New Rect((arrangeSize.Width - _side) / 2.0, (arrangeSize.Height - _side) / 2.0, _side, _side))
            Return arrangeSize
        End Function

    End Class

End Namespace
