Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Automation.Peers
Imports System.Windows.Controls
Imports System.Windows.Input
Imports System.Windows.Media

Namespace Shell

    Friend NotInheritable Class RailDragEventArgs
        Inherits EventArgs

        Friend Sub New(totalDelta As Double)
            Me.TotalDelta = totalDelta
        End Sub

        Friend ReadOnly Property TotalDelta As Double
    End Class

    Friend NotInheritable Class RailDragCompletedEventArgs
        Inherits EventArgs

        Friend Sub New(moved As Boolean)
            Me.Moved = moved
        End Sub

        Friend ReadOnly Property Moved As Boolean
    End Class

    Friend NotInheritable Class RailNudgeEventArgs
        Inherits EventArgs

        Friend Sub New(deltaUnits As Double)
            Me.DeltaUnits = deltaUnits
        End Sub

        Friend ReadOnly Property DeltaUnits As Double
    End Class

    ''' <summary>Resize handle on the content-side edge of the shell's navigation rail
    ''' (SETTINGS-NAVIGATION 2.9 section 2 rule 8): pointer drag, arrow keys (Ctrl for larger step),
    ''' double click or Home to restore the derived width, visible cue on hover/drag/focus.</summary>
    Friend NotInheritable Class RailHandle
        Inherits Control

        Private _dragging As Boolean
        Private _moved As Boolean
        Private _startX As Double
        Private _dragRef As IInputElement

        Shared Sub New()
            DefaultStyleKeyProperty.OverrideMetadata(GetType(RailHandle),
                                                     New FrameworkPropertyMetadata(GetType(RailHandle)))
        End Sub

        Private Shared ReadOnly IsDraggingPropertyKey As DependencyPropertyKey = DependencyProperty.RegisterReadOnly(
            NameOf(IsDragging), GetType(Boolean), GetType(RailHandle),
            New FrameworkPropertyMetadata(False))
        Public Shared ReadOnly IsDraggingProperty As DependencyProperty = IsDraggingPropertyKey.DependencyProperty

        Public Sub New()
            Focusable = True
            IsTabStop = True
            FocusVisualStyle = Nothing
            Cursor = Cursors.SizeWE
            SnapsToDevicePixels = True
            Probe.ProbeHint.SetAllow(Me, Probe.ProbeAllow.SmallTarget Or Probe.ProbeAllow.Overlap Or Probe.ProbeAllow.OffGrid)
        End Sub

        Public ReadOnly Property IsDragging As Boolean
            Get
                Return CBool(GetValue(IsDraggingProperty))
            End Get
        End Property

        Friend Event DragStarted As EventHandler
        Friend Event DragDelta As EventHandler(Of RailDragEventArgs)
        Friend Event DragCompleted As EventHandler(Of RailDragCompletedEventArgs)
        Friend Event NudgeRequested As EventHandler(Of RailNudgeEventArgs)
        Friend Event ResetRequested As EventHandler

        Protected Overrides Sub OnRenderSizeChanged(sizeInfo As SizeChangedInfo)
            MyBase.OnRenderSizeChanged(sizeInfo)
            If sizeInfo.NewSize.Width > 0.0 Then
                ' Center the hit zone over the content-side hairline at every scale (mirrors in RTL).
                RenderTransform = New TranslateTransform(sizeInfo.NewSize.Width / 2.0, 0.0)
            End If
        End Sub

        Protected Overrides Sub OnMouseLeftButtonDown(e As MouseButtonEventArgs)
            MyBase.OnMouseLeftButtonDown(e)
            e.Handled = True
            If e.ClickCount >= 2 Then
                CancelDrag()
                InvokeReset()
                Return
            End If
            Focus()
            _dragRef = TryCast(TemplatedParent, IInputElement)
            If _dragRef Is Nothing Then _dragRef = TryCast(VisualTreeHelper.GetParent(Me), IInputElement)
            _startX = If(_dragRef IsNot Nothing, e.GetPosition(_dragRef).X, e.GetPosition(Me).X)
            BeginDrag()
            CaptureMouse()
        End Sub

        Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
            MyBase.OnMouseMove(e)
            If Not _dragging Then Return
            Dim currentX As Double = If(_dragRef IsNot Nothing, e.GetPosition(_dragRef).X, e.GetPosition(Me).X)
            MoveDrag(currentX - _startX)
        End Sub

        Protected Overrides Sub OnMouseLeftButtonUp(e As MouseButtonEventArgs)
            MyBase.OnMouseLeftButtonUp(e)
            e.Handled = True
            CompleteDrag()
        End Sub

        Protected Overrides Sub OnLostMouseCapture(e As MouseEventArgs)
            MyBase.OnLostMouseCapture(e)
            CompleteDrag()
        End Sub

        Protected Overrides Sub OnKeyDown(e As KeyEventArgs)
            If HandleKey(e.Key, Keyboard.Modifiers) Then
                e.Handled = True
                Return
            End If
            MyBase.OnKeyDown(e)
        End Sub

        Friend Function HandleKey(key As Key, modifiers As ModifierKeys) As Boolean
            Dim dir As Double = If(FlowDirection = FlowDirection.RightToLeft, -1.0, 1.0)
            Dim big As Boolean = (modifiers And ModifierKeys.Control) = ModifierKeys.Control
            Dim stepUnits As Double = If(big, ShellRules.RailBigStepUnits, ShellRules.RailStepUnits)
            Select Case key
                Case Key.Left
                    RaiseEvent NudgeRequested(Me, New RailNudgeEventArgs(-dir * stepUnits))
                    Return True
                Case Key.Right
                    RaiseEvent NudgeRequested(Me, New RailNudgeEventArgs(dir * stepUnits))
                    Return True
                Case Key.Home
                    InvokeReset()
                    Return True
                Case Else
                    Return False
            End Select
        End Function

        Friend Sub BeginDrag()
            _moved = False
            _dragging = True
            SetValue(IsDraggingPropertyKey, True)
            RaiseEvent DragStarted(Me, EventArgs.Empty)
        End Sub

        Friend Sub MoveDrag(totalDelta As Double)
            If Not _dragging Then Return
            If Math.Abs(totalDelta) >= 1.0 Then _moved = True
            If _moved Then
                RaiseEvent DragDelta(Me, New RailDragEventArgs(totalDelta))
            End If
        End Sub

        Friend Sub CompleteDrag()
            If Not _dragging Then Return
            _dragging = False
            SetValue(IsDraggingPropertyKey, False)
            If IsMouseCaptured Then ReleaseMouseCapture()
            Dim didMove As Boolean = _moved
            _moved = False
            _dragRef = Nothing
            RaiseEvent DragCompleted(Me, New RailDragCompletedEventArgs(didMove))
        End Sub

        Friend Sub CancelDrag()
            If Not _dragging Then Return
            _dragging = False
            SetValue(IsDraggingPropertyKey, False)
            If IsMouseCaptured Then ReleaseMouseCapture()
            _moved = False
            _dragRef = Nothing
        End Sub

        Friend Sub InvokeReset()
            RaiseEvent ResetRequested(Me, EventArgs.Empty)
        End Sub

        Protected Overrides Function OnCreateAutomationPeer() As AutomationPeer
            Return New RailHandlePeer(Me)
        End Function

    End Class

    Friend NotInheritable Class RailHandlePeer
        Inherits FrameworkElementAutomationPeer

        Friend Sub New(owner As RailHandle)
            MyBase.New(owner)
        End Sub

        Protected Overrides Function GetAutomationControlTypeCore() As AutomationControlType
            Return AutomationControlType.Thumb
        End Function

        Protected Overrides Function GetClassNameCore() As String
            Return "RailHandle"
        End Function

        Protected Overrides Function GetAutomationIdCore() As String
            Dim explicitId As String = AutomationProperties.GetAutomationId(Owner)
            If Not String.IsNullOrEmpty(explicitId) Then Return explicitId
            Return "rail-handle"
        End Function

        Protected Overrides Function GetNameCore() As String
            Dim explicitName As String = AutomationProperties.GetName(Owner)
            If Not String.IsNullOrEmpty(explicitName) Then Return explicitName
            Return MyBase.GetNameCore()
        End Function

    End Class

End Namespace
