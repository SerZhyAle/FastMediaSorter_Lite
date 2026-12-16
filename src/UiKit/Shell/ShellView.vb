Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Input
Imports Sza.UiKit.Glyphs
Imports Sza.UiKit.Model

Namespace Shell

    ''' <summary>The content of a KitWindow. Parts are plain objects the window sets; Nothing hides a part.</summary>
    Friend NotInheritable Class ShellView
        Inherits Control

        Private _drawerToggle As Button
        Private _drawerBackdrop As Border
        Private _railHandle As RailHandle

        Shared Sub New()
            DefaultStyleKeyProperty.OverrideMetadata(GetType(ShellView),
                                                     New FrameworkPropertyMetadata(GetType(ShellView)))
            FocusableProperty.OverrideMetadata(GetType(ShellView), New FrameworkPropertyMetadata(False))
            IsTabStopProperty.OverrideMetadata(GetType(ShellView), New FrameworkPropertyMetadata(False))
        End Sub

        Public Shared ReadOnly KindProperty As DependencyProperty = DependencyProperty.Register(
            NameOf(Kind), GetType(WindowKind), GetType(ShellView),
            New FrameworkPropertyMetadata(WindowKind.Shell, AddressOf OnKindChanged))

        Public Shared ReadOnly SearchProperty As DependencyProperty = DependencyProperty.Register(
            NameOf(Search), GetType(Object), GetType(ShellView),
            New FrameworkPropertyMetadata(Nothing))

        Public Shared ReadOnly RailProperty As DependencyProperty = DependencyProperty.Register(
            NameOf(Rail), GetType(Object), GetType(ShellView),
            New FrameworkPropertyMetadata(Nothing))

        Public Shared ReadOnly HeaderProperty As DependencyProperty = DependencyProperty.Register(
            NameOf(Header), GetType(Object), GetType(ShellView),
            New FrameworkPropertyMetadata(Nothing))

        Public Shared ReadOnly BodyProperty As DependencyProperty = DependencyProperty.Register(
            NameOf(Body), GetType(Object), GetType(ShellView),
            New FrameworkPropertyMetadata(Nothing))

        Public Shared ReadOnly StatusProperty As DependencyProperty = DependencyProperty.Register(
            NameOf(Status), GetType(Object), GetType(ShellView),
            New FrameworkPropertyMetadata(Nothing))

        Public Shared ReadOnly RailWidthProperty As DependencyProperty = DependencyProperty.Register(
            NameOf(RailWidth), GetType(Double), GetType(ShellView),
            New FrameworkPropertyMetadata(216.0))

        Public Shared ReadOnly NarrowBreakpointProperty As DependencyProperty = DependencyProperty.Register(
            NameOf(NarrowBreakpoint), GetType(Double), GetType(ShellView),
            New FrameworkPropertyMetadata(ShellRules.DefaultDrawerBreakpoint, AddressOf OnNarrowBreakpointChanged))

        Private Shared ReadOnly IsNarrowModePropertyKey As DependencyPropertyKey = DependencyProperty.RegisterReadOnly(
            NameOf(IsNarrowMode), GetType(Boolean), GetType(ShellView),
            New FrameworkPropertyMetadata(False, AddressOf OnIsNarrowModeChanged))
        Public Shared ReadOnly IsNarrowModeProperty As DependencyProperty = IsNarrowModePropertyKey.DependencyProperty

        Public Shared ReadOnly IsDrawerOpenProperty As DependencyProperty = DependencyProperty.Register(
            NameOf(IsDrawerOpen), GetType(Boolean), GetType(ShellView),
            New FrameworkPropertyMetadata(False, AddressOf OnIsDrawerOpenChanged, AddressOf CoerceIsDrawerOpen))

        Public Shared ReadOnly DrawerToggleNameProperty As DependencyProperty = DependencyProperty.Register(
            NameOf(DrawerToggleName), GetType(String), GetType(ShellView),
            New FrameworkPropertyMetadata("Navigation"))

        Public Shared ReadOnly RailHandleNameProperty As DependencyProperty = DependencyProperty.Register(
            NameOf(RailHandleName), GetType(String), GetType(ShellView),
            New FrameworkPropertyMetadata("Width of the section list"))

        Public Shared ReadOnly DrawerToggleGlyphProperty As DependencyProperty = DependencyProperty.Register(
            NameOf(DrawerToggleGlyph), GetType(String), GetType(ShellView),
            New FrameworkPropertyMetadata(Nothing, AddressOf OnDrawerToggleGlyphChanged))

        Private Shared ReadOnly EffectiveDrawerGlyphPropertyKey As DependencyPropertyKey = DependencyProperty.RegisterReadOnly(
            NameOf(EffectiveDrawerGlyph), GetType(String), GetType(ShellView),
            New FrameworkPropertyMetadata("nav.more"))
        Public Shared ReadOnly EffectiveDrawerGlyphProperty As DependencyProperty = EffectiveDrawerGlyphPropertyKey.DependencyProperty

        Public Property Kind As WindowKind
            Get
                Return DirectCast(GetValue(KindProperty), WindowKind)
            End Get
            Set(value As WindowKind)
                SetValue(KindProperty, value)
            End Set
        End Property

        Public Property Search As Object
            Get
                Return GetValue(SearchProperty)
            End Get
            Set(value As Object)
                SetValue(SearchProperty, value)
            End Set
        End Property

        Public Property Rail As Object
            Get
                Return GetValue(RailProperty)
            End Get
            Set(value As Object)
                SetValue(RailProperty, value)
            End Set
        End Property

        Public Property Header As Object
            Get
                Return GetValue(HeaderProperty)
            End Get
            Set(value As Object)
                SetValue(HeaderProperty, value)
            End Set
        End Property

        Public Property Body As Object
            Get
                Return GetValue(BodyProperty)
            End Get
            Set(value As Object)
                SetValue(BodyProperty, value)
            End Set
        End Property

        Public Property Status As Object
            Get
                Return GetValue(StatusProperty)
            End Get
            Set(value As Object)
                SetValue(StatusProperty, value)
            End Set
        End Property

        Public Property RailWidth As Double
            Get
                Return CDbl(GetValue(RailWidthProperty))
            End Get
            Set(value As Double)
                SetValue(RailWidthProperty, value)
            End Set
        End Property

        Public Property NarrowBreakpoint As Double
            Get
                Return CDbl(GetValue(NarrowBreakpointProperty))
            End Get
            Set(value As Double)
                SetValue(NarrowBreakpointProperty, value)
            End Set
        End Property

        Public ReadOnly Property IsNarrowMode As Boolean
            Get
                Return CBool(GetValue(IsNarrowModeProperty))
            End Get
        End Property

        Public Property IsDrawerOpen As Boolean
            Get
                Return CBool(GetValue(IsDrawerOpenProperty))
            End Get
            Set(value As Boolean)
                SetValue(IsDrawerOpenProperty, value)
            End Set
        End Property

        Public Property DrawerToggleName As String
            Get
                Return DirectCast(GetValue(DrawerToggleNameProperty), String)
            End Get
            Set(value As String)
                SetValue(DrawerToggleNameProperty, value)
            End Set
        End Property

        Public Property RailHandleName As String
            Get
                Return DirectCast(GetValue(RailHandleNameProperty), String)
            End Get
            Set(value As String)
                SetValue(RailHandleNameProperty, value)
            End Set
        End Property

        Friend ReadOnly Property RailHandleControl As RailHandle
            Get
                Return _railHandle
            End Get
        End Property

        Friend Event ViewportWidthChanged As EventHandler
        Friend Event RailDragStarted As EventHandler
        Friend Event RailDragDelta As EventHandler(Of RailDragEventArgs)
        Friend Event RailDragCompleted As EventHandler(Of RailDragCompletedEventArgs)
        Friend Event RailNudgeRequested As EventHandler(Of RailNudgeEventArgs)
        Friend Event RailResetRequested As EventHandler

        Public Property DrawerToggleGlyph As String
            Get
                Return DirectCast(GetValue(DrawerToggleGlyphProperty), String)
            End Get
            Set(value As String)
                SetValue(DrawerToggleGlyphProperty, value)
            End Set
        End Property

        Public ReadOnly Property EffectiveDrawerGlyph As String
            Get
                Return DirectCast(GetValue(EffectiveDrawerGlyphProperty), String)
            End Get
        End Property

        Public Overrides Sub OnApplyTemplate()
            MyBase.OnApplyTemplate()
            If _drawerToggle IsNot Nothing Then
                RemoveHandler _drawerToggle.Click, AddressOf OnDrawerToggleClick
            End If
            If _drawerBackdrop IsNot Nothing Then
                RemoveHandler _drawerBackdrop.MouseLeftButtonDown, AddressOf OnDrawerBackdropClick
            End If
            If _railHandle IsNot Nothing Then
                RemoveHandler _railHandle.DragStarted, AddressOf OnRailHandleDragStarted
                RemoveHandler _railHandle.DragDelta, AddressOf OnRailHandleDragDelta
                RemoveHandler _railHandle.DragCompleted, AddressOf OnRailHandleDragCompleted
                RemoveHandler _railHandle.NudgeRequested, AddressOf OnRailHandleNudgeRequested
                RemoveHandler _railHandle.ResetRequested, AddressOf OnRailHandleResetRequested
            End If

            _drawerToggle = TryCast(GetTemplateChild("PART_DrawerToggle"), Button)
            If _drawerToggle IsNot Nothing Then
                AddHandler _drawerToggle.Click, AddressOf OnDrawerToggleClick
            End If
            _drawerBackdrop = TryCast(GetTemplateChild("PART_DrawerBackdrop"), Border)
            If _drawerBackdrop IsNot Nothing Then
                AddHandler _drawerBackdrop.MouseLeftButtonDown, AddressOf OnDrawerBackdropClick
            End If
            _railHandle = TryCast(GetTemplateChild("PART_RailHandle"), RailHandle)
            If _railHandle IsNot Nothing Then
                AddHandler _railHandle.DragStarted, AddressOf OnRailHandleDragStarted
                AddHandler _railHandle.DragDelta, AddressOf OnRailHandleDragDelta
                AddHandler _railHandle.DragCompleted, AddressOf OnRailHandleDragCompleted
                AddHandler _railHandle.NudgeRequested, AddressOf OnRailHandleNudgeRequested
                AddHandler _railHandle.ResetRequested, AddressOf OnRailHandleResetRequested
            End If

            RefreshDrawerGlyph()
            UpdateNarrowState(ActualWidth)
        End Sub

        Protected Overrides Sub OnRenderSizeChanged(sizeInfo As SizeChangedInfo)
            MyBase.OnRenderSizeChanged(sizeInfo)
            UpdateNarrowState(sizeInfo.NewSize.Width)
            If sizeInfo.WidthChanged Then
                RaiseEvent ViewportWidthChanged(Me, EventArgs.Empty)
            End If
        End Sub

        Friend Sub RefreshDrawerGlyph()
            Dim explicitGlyph As String = DrawerToggleGlyph
            If Not String.IsNullOrEmpty(explicitGlyph) Then
                SetValue(EffectiveDrawerGlyphPropertyKey, explicitGlyph)
                Return
            End If
            Dim cat As GlyphCatalog = GlyphCatalog.Current
            If cat IsNot Nothing AndAlso cat.Exists("nav.menu") Then
                SetValue(EffectiveDrawerGlyphPropertyKey, "nav.menu")
            Else
                SetValue(EffectiveDrawerGlyphPropertyKey, "nav.more")
            End If
        End Sub

        Friend Sub ToggleDrawer()
            If Not IsNarrowMode Then Return
            IsDrawerOpen = Not IsDrawerOpen
        End Sub

        Friend Sub CloseDrawer()
            If IsDrawerOpen Then
                IsDrawerOpen = False
            End If
        End Sub

        Friend Sub FocusDrawerToggle()
            If _drawerToggle IsNot Nothing AndAlso _drawerToggle.IsVisible Then
                _drawerToggle.Focus()
            End If
        End Sub

        Private Sub UpdateNarrowState(width As Double)
            Dim bp As Double = NarrowBreakpoint
            If bp <= 0.0 Then bp = ShellRules.DefaultDrawerBreakpoint
            Dim narrow As Boolean = (Kind = WindowKind.Shell) AndAlso width > 0.0 AndAlso width < bp
            SetValue(IsNarrowModePropertyKey, narrow)
            If Not narrow AndAlso IsDrawerOpen Then
                IsDrawerOpen = False
            End If
        End Sub

        Private Sub OnDrawerToggleClick(sender As Object, e As RoutedEventArgs)
            ToggleDrawer()
        End Sub

        Private Sub OnDrawerBackdropClick(sender As Object, e As MouseButtonEventArgs)
            CloseDrawer()
            e.Handled = True
        End Sub

        Private Sub OnRailHandleDragStarted(sender As Object, e As EventArgs)
            RaiseEvent RailDragStarted(Me, e)
        End Sub

        Private Sub OnRailHandleDragDelta(sender As Object, e As RailDragEventArgs)
            RaiseEvent RailDragDelta(Me, e)
        End Sub

        Private Sub OnRailHandleDragCompleted(sender As Object, e As RailDragCompletedEventArgs)
            RaiseEvent RailDragCompleted(Me, e)
        End Sub

        Private Sub OnRailHandleNudgeRequested(sender As Object, e As RailNudgeEventArgs)
            RaiseEvent RailNudgeRequested(Me, e)
        End Sub

        Private Sub OnRailHandleResetRequested(sender As Object, e As EventArgs)
            RaiseEvent RailResetRequested(Me, e)
        End Sub

        Private Shared Sub OnKindChanged(d As DependencyObject, e As DependencyPropertyChangedEventArgs)
            Dim view As ShellView = TryCast(d, ShellView)
            If view IsNot Nothing Then view.UpdateNarrowState(view.ActualWidth)
        End Sub

        Private Shared Sub OnNarrowBreakpointChanged(d As DependencyObject, e As DependencyPropertyChangedEventArgs)
            Dim view As ShellView = TryCast(d, ShellView)
            If view IsNot Nothing Then view.UpdateNarrowState(view.ActualWidth)
        End Sub

        Private Shared Sub OnIsNarrowModeChanged(d As DependencyObject, e As DependencyPropertyChangedEventArgs)
            Dim view As ShellView = TryCast(d, ShellView)
            If view IsNot Nothing AndAlso Not CBool(e.NewValue) AndAlso view.IsDrawerOpen Then
                view.IsDrawerOpen = False
            End If
        End Sub

        Private Shared Function CoerceIsDrawerOpen(d As DependencyObject, baseValue As Object) As Object
            Dim view As ShellView = TryCast(d, ShellView)
            If view IsNot Nothing AndAlso Not view.IsNarrowMode Then Return False
            Return baseValue
        End Function

        Private Shared Sub OnIsDrawerOpenChanged(d As DependencyObject, e As DependencyPropertyChangedEventArgs)
            Dim view As ShellView = TryCast(d, ShellView)
            If view Is Nothing Then Return
            If CBool(e.NewValue) Then
                Dim railControl As NavRail = TryCast(view.Rail, NavRail)
                If railControl IsNot Nothing Then
                    railControl.FocusOpenRow()
                End If
            End If
        End Sub

        Private Shared Sub OnDrawerToggleGlyphChanged(d As DependencyObject, e As DependencyPropertyChangedEventArgs)
            Dim view As ShellView = TryCast(d, ShellView)
            If view IsNot Nothing Then view.RefreshDrawerGlyph()
        End Sub

    End Class

End Namespace
