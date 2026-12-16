Imports System.Windows
Imports System.Windows.Controls.Primitives
Imports System.Windows.Input
Imports System.Windows.Media
Imports Sza.UiKit.Host

Namespace Lists

    Friend NotInheritable Class DetailsGrowEventArgs
        Inherits EventArgs

        Friend Sub New(delta As Double)
            Me.Delta = delta
        End Sub

        ''' <summary>How much the details pane should grow; negative shrinks it.</summary>
        Friend ReadOnly Property Delta As Double
    End Class

    ''' <summary>The draggable border between a list and its details pane. It lies over the pane's own hairline,
    ''' so a page keeps its layout until the person moves it. Below the list it changes the pane's height, beside
    ''' it the width. Arrow keys move it (Ctrl for a larger step), a double click or Home gives the automatic
    ''' size back, and the cue shows on hover, drag and keyboard focus - the behaviour of the rail handle
    ''' (SETTINGS-NAVIGATION section 2 rule 8).</summary>
    Friend NotInheritable Class DetailsHandle
        Inherits Thumb

        Public Shared ReadOnly IsBesideProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(IsBeside), GetType(Boolean), GetType(DetailsHandle),
                                        New FrameworkPropertyMetadata(False, AddressOf OnIsBesideChanged))

        Private _moved As Boolean

        Shared Sub New()
            DefaultStyleKeyProperty.OverrideMetadata(GetType(DetailsHandle),
                                                     New FrameworkPropertyMetadata(GetType(DetailsHandle)))
        End Sub

        Public Sub New()
            Focusable = True
            IsTabStop = True
            FocusVisualStyle = Nothing
            Cursor = Cursors.SizeNS
            SnapsToDevicePixels = True
            Probe.ProbeHint.SetAllow(Me, Probe.ProbeAllow.SmallTarget Or Probe.ProbeAllow.Overlap Or Probe.ProbeAllow.OffGrid)
            AddHandler DragStarted, Sub(s, e) _moved = False
            AddHandler DragDelta, AddressOf OnMoved
            AddHandler DragCompleted, AddressOf OnReleased
        End Sub

        ''' <summary>True when the pane stands beside the list and the handle is vertical.</summary>
        Public Property IsBeside As Boolean
            Get
                Return CBool(GetValue(IsBesideProperty))
            End Get
            Set(value As Boolean)
                SetValue(IsBesideProperty, value)
            End Set
        End Property

        ''' <summary>A pointer move: the size is shown, not yet kept.</summary>
        Friend Event Grow As EventHandler(Of DetailsGrowEventArgs)
        ''' <summary>The pointer let go after a move: keep the size on screen.</summary>
        Friend Event Released As EventHandler
        ''' <summary>A keyboard step: show and keep at once.</summary>
        Friend Event Stepped As EventHandler(Of DetailsGrowEventArgs)
        Friend Event ResetRequested As EventHandler

        Private Shared Sub OnIsBesideChanged(d As DependencyObject, e As DependencyPropertyChangedEventArgs)
            Dim handle = DirectCast(d, DetailsHandle)
            handle.Cursor = If(CBool(e.NewValue), Cursors.SizeWE, Cursors.SizeNS)
            handle.CentreOnHairline()
        End Sub

        Protected Overrides Sub OnRenderSizeChanged(sizeInfo As SizeChangedInfo)
            MyBase.OnRenderSizeChanged(sizeInfo)
            CentreOnHairline()
        End Sub

        ' Half of the hit zone reaches over the list, half over the pane (mirrors by itself right to left).
        Private Sub CentreOnHairline()
            RenderTransform = If(IsBeside,
                                 New TranslateTransform(-ActualWidth / 2.0, 0.0),
                                 New TranslateTransform(0.0, -ActualHeight / 2.0))
        End Sub

        ' The thumb's deltas are measured from where it was pressed, in its own mirrored coordinates: the pane
        ' grows when the handle moves towards the list, in both reading directions.
        Private Sub OnMoved(sender As Object, e As DragDeltaEventArgs)
            Dim delta = -If(IsBeside, e.HorizontalChange, e.VerticalChange)
            If Math.Abs(delta) >= 1.0 Then _moved = True
            If _moved Then RaiseEvent Grow(Me, New DetailsGrowEventArgs(delta))
        End Sub

        Private Sub OnReleased(sender As Object, e As DragCompletedEventArgs)
            If Not _moved Then Return
            _moved = False
            RaiseEvent Released(Me, EventArgs.Empty)
        End Sub

        Protected Overrides Sub OnPreviewMouseLeftButtonDown(e As MouseButtonEventArgs)
            MyBase.OnPreviewMouseLeftButtonDown(e)
            If e.ClickCount < 2 Then
                Focus()
                Return
            End If
            e.Handled = True
            RaiseEvent ResetRequested(Me, EventArgs.Empty)
        End Sub

        Protected Overrides Sub OnKeyDown(e As KeyEventArgs)
            If HandleKey(e.Key, Keyboard.Modifiers) Then
                e.Handled = True
                Return
            End If
            MyBase.OnKeyDown(e)
        End Sub

        Friend Function HandleKey(key As Key, modifiers As ModifierKeys) As Boolean
            Dim big = (modifiers And ModifierKeys.Control) = ModifierKeys.Control
            Dim stepUnits = If(big, Shell.ShellRules.RailBigStepUnits, Shell.ShellRules.RailStepUnits)
            ' An arrow moves the border the way it points; right to left the pane stands on the other side.
            Dim side As Double = If(FlowDirection = FlowDirection.RightToLeft, -1.0, 1.0)
            Dim delta As Double
            If key = Key.Home Then
                RaiseEvent ResetRequested(Me, EventArgs.Empty)
                Return True
            ElseIf IsBeside AndAlso (key = Key.Left OrElse key = Key.Right) Then
                delta = If(key = Key.Left, stepUnits, -stepUnits) * side
            ElseIf Not IsBeside AndAlso (key = Key.Up OrElse key = Key.Down) Then
                delta = If(key = Key.Up, stepUnits, -stepUnits)
            Else
                Return False
            End If
            RaiseEvent Stepped(Me, New DetailsGrowEventArgs(delta))
            Return True
        End Function

        ''' <summary>The nearest size the window has room for: the pane keeps one line (below) or a readable width
        ''' (beside), and the list keeps its header and a few rows or its own readable width. Room that is not known
        ''' yet does not limit. The stored choice is never rewritten by this.</summary>
        Friend Shared Function Clamp(size As Double, room As Double, beside As Boolean, m As KitMetrics) As Double
            Dim least = If(beside, m.DetailsBesideWidth * 0.6, m.PlaceholderHeight)
            Dim listLeast = If(beside, m.DetailsBesideWidth, m.CommandBarHeight + m.ListHeaderHeight + m.RowHeight * 3.0)
            Dim most = If(room > 0.0, Math.Max(least, room - listLeast), Double.PositiveInfinity)
            Return Math.Max(least, Math.Min(most, size))
        End Function

    End Class

End Namespace
