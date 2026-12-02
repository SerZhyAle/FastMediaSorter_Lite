Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Controls.Primitives
Imports System.Windows.Input

Namespace Controls

    ''' <summary>Two-pane splitter with a draggable/keyboard 4-unit divider and Ratio clamped to 0.1..0.9.</summary>
    Public NotInheritable Class KitSplit
        Inherits Control

        Public Shared ReadOnly FirstProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(First), GetType(FrameworkElement), GetType(KitSplit),
                                        New FrameworkPropertyMetadata(Nothing))

        Public Shared ReadOnly SecondProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(Second), GetType(FrameworkElement), GetType(KitSplit),
                                        New FrameworkPropertyMetadata(Nothing))

        Public Shared ReadOnly RatioProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(Ratio), GetType(Double), GetType(KitSplit),
                                        New FrameworkPropertyMetadata(0.5, AddressOf OnLayoutPropertyChanged, AddressOf CoerceRatio))

        Public Shared ReadOnly SecondVisibleProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(SecondVisible), GetType(Boolean), GetType(KitSplit),
                                        New FrameworkPropertyMetadata(True, AddressOf OnLayoutPropertyChanged))

        Private _colFirst As ColumnDefinition
        Private _colDivider As ColumnDefinition
        Private _colSecond As ColumnDefinition
        Private _divider As Thumb

        Shared Sub New()
            DefaultStyleKeyProperty.OverrideMetadata(GetType(KitSplit), New FrameworkPropertyMetadata(GetType(KitSplit)))
        End Sub

        Public Sub New()
            Focusable = False
        End Sub

        Public Property First As FrameworkElement
            Get
                Return TryCast(GetValue(FirstProperty), FrameworkElement)
            End Get
            Set(value As FrameworkElement)
                SetValue(FirstProperty, value)
            End Set
        End Property

        Public Property Second As FrameworkElement
            Get
                Return TryCast(GetValue(SecondProperty), FrameworkElement)
            End Get
            Set(value As FrameworkElement)
                SetValue(SecondProperty, value)
            End Set
        End Property

        Public Property Ratio As Double
            Get
                Return CDbl(GetValue(RatioProperty))
            End Get
            Set(value As Double)
                SetValue(RatioProperty, value)
            End Set
        End Property

        Public Property SecondVisible As Boolean
            Get
                Return CBool(GetValue(SecondVisibleProperty))
            End Get
            Set(value As Boolean)
                SetValue(SecondVisibleProperty, value)
            End Set
        End Property

        Public Overrides Sub OnApplyTemplate()
            MyBase.OnApplyTemplate()
            _colFirst = TryCast(GetTemplateChild("PART_ColFirst"), ColumnDefinition)
            _colDivider = TryCast(GetTemplateChild("PART_ColDivider"), ColumnDefinition)
            _colSecond = TryCast(GetTemplateChild("PART_ColSecond"), ColumnDefinition)
            _divider = TryCast(GetTemplateChild("PART_Divider"), Thumb)

            If _divider IsNot Nothing Then
                AutomationProperties.SetAutomationId(_divider, "split-divider")
                AutomationProperties.SetName(_divider, "Pane divider")
                Probe.ProbeHint.SetAllow(_divider, Probe.ProbeAllow.SmallTarget)
                AddHandler _divider.DragDelta, AddressOf OnDividerDragDelta
                AddHandler _divider.KeyDown, AddressOf OnDividerKeyDown
            End If

            ApplyColumns()
        End Sub

        Private Shared Function CoerceRatio(d As DependencyObject, baseValue As Object) As Object
            Dim v As Double = CDbl(baseValue)
            If Double.IsNaN(v) OrElse Double.IsInfinity(v) Then Return 0.5
            Return Math.Max(0.1, Math.Min(0.9, v))
        End Function

        Private Shared Sub OnLayoutPropertyChanged(d As DependencyObject, e As DependencyPropertyChangedEventArgs)
            Dim split = TryCast(d, KitSplit)
            split?.ApplyColumns()
        End Sub

        Private Sub ApplyColumns()
            If _colFirst Is Nothing OrElse _colDivider Is Nothing OrElse _colSecond Is Nothing Then Return
            If SecondVisible Then
                Dim r As Double = Ratio
                _colFirst.Width = New GridLength(r, GridUnitType.Star)
                _colDivider.Width = New GridLength(4.0, GridUnitType.Pixel)
                _colSecond.Width = New GridLength(1.0 - r, GridUnitType.Star)
                If _divider IsNot Nothing Then _divider.Visibility = Visibility.Visible
            Else
                _colFirst.Width = New GridLength(1.0, GridUnitType.Star)
                _colDivider.Width = New GridLength(0.0, GridUnitType.Pixel)
                _colSecond.Width = New GridLength(0.0, GridUnitType.Pixel)
                If _divider IsNot Nothing Then _divider.Visibility = Visibility.Collapsed
            End If
        End Sub

        Private Sub OnDividerDragDelta(sender As Object, e As DragDeltaEventArgs)
            If ActualWidth <= 4.0 Then Return
            Dim deltaRatio As Double = e.HorizontalChange / (ActualWidth - 4.0)
            If FlowDirection = FlowDirection.RightToLeft Then deltaRatio = -deltaRatio
            Ratio = Ratio + deltaRatio
        End Sub

        Private Sub OnDividerKeyDown(sender As Object, e As KeyEventArgs)
            Dim stepVal As Double = 0.05
            If e.Key = Key.Left Then
                e.Handled = True
                Ratio = Ratio - stepVal
            ElseIf e.Key = Key.Right Then
                e.Handled = True
                Ratio = Ratio + stepVal
            End If
        End Sub

    End Class

End Namespace
