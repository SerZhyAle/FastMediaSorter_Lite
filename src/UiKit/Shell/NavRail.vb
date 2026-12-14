Imports System.Collections.ObjectModel
Imports System.Windows
Imports System.Windows.Automation.Peers
Imports System.Windows.Controls
Imports System.Windows.Input
Imports System.Windows.Media
Imports System.Windows.Threading
Imports Sza.UiKit.Host

Namespace Shell

    Friend NotInheritable Class NavRailEventArgs
        Inherits EventArgs

        Public Sub New(row As NavRailRow)
            Me.Row = row
        End Sub

        Public ReadOnly Property Row As NavRailRow
    End Class

    Friend NotInheritable Class NavRailSectionExpandEventArgs
        Inherits EventArgs

        Public Sub New(row As NavRailRow, expanded As Boolean)
            Me.Row = row
            Me.Expanded = expanded
        End Sub

        Public ReadOnly Property Row As NavRailRow
        Public ReadOnly Property Expanded As Boolean
    End Class

    Friend NotInheritable Class DisclosureMarker

        Private Sub New()
        End Sub

        Public Shared ReadOnly IsExpandedProperty As DependencyProperty = DependencyProperty.RegisterAttached(
            "IsExpanded", GetType(Boolean), GetType(DisclosureMarker),
            New PropertyMetadata(True, AddressOf OnIsExpandedChanged))

        Public Shared Function GetIsExpanded(element As DependencyObject) As Boolean
            If element Is Nothing Then Return True
            Return CBool(element.GetValue(IsExpandedProperty))
        End Function

        Public Shared Sub SetIsExpanded(element As DependencyObject, value As Boolean)
            If element Is Nothing Then Return
            element.SetValue(IsExpandedProperty, value)
        End Sub

        Private Shared Sub OnIsExpandedChanged(d As DependencyObject, e As DependencyPropertyChangedEventArgs)
            Dim fe As FrameworkElement = TryCast(d, FrameworkElement)
            If fe Is Nothing Then Return
            RemoveHandler fe.Loaded, AddressOf OnElementLoaded
            AddHandler fe.Loaded, AddressOf OnElementLoaded
            ApplyAngle(fe, CBool(e.NewValue))
        End Sub

        Private Shared Sub OnElementLoaded(sender As Object, e As RoutedEventArgs)
            Dim fe As FrameworkElement = TryCast(sender, FrameworkElement)
            If fe Is Nothing Then Return
            ApplyAngle(fe, GetIsExpanded(fe))
        End Sub

        Private Shared Sub ApplyAngle(fe As FrameworkElement, isExpanded As Boolean)
            ' The marker is a glyph, which keeps itself left-to-right: the reading direction is its parent's.
            Dim parent As FrameworkElement = TryCast(VisualTreeHelper.GetParent(fe), FrameworkElement)
            Dim angle As Double
            If isExpanded Then
                angle = 0.0
            ElseIf parent IsNot Nothing AndAlso parent.FlowDirection = FlowDirection.RightToLeft Then
                angle = 90.0
            Else
                angle = -90.0
            End If
            fe.RenderTransform = New RotateTransform(angle)
        End Sub

    End Class

    Friend NotInheritable Class NavRail
        Inherits ListBox

        Private _rows As IReadOnlyList(Of NavRailRow) = New ReadOnlyCollection(Of NavRailRow)(Array.Empty(Of NavRailRow)())
        Private _openPageId As String
        Private _coalesceDelay As TimeSpan = TimeSpan.FromMilliseconds(60)
        Private ReadOnly _coalesceTimer As DispatcherTimer
        Private _pendingPageRow As NavRailRow
        Private _suppressSelectionEvent As Boolean
        Friend Property IdentityHost As IKitHost

        Shared Sub New()
            DefaultStyleKeyProperty.OverrideMetadata(GetType(NavRail),
                                                     New FrameworkPropertyMetadata(GetType(NavRail)))
        End Sub

        Public Sub New()
            SelectionMode = SelectionMode.Single
            IsTextSearchEnabled = True
            TextSearch.SetTextPath(Me, NameOf(NavRailRow.Caption))
            ScrollViewer.SetHorizontalScrollBarVisibility(Me, ScrollBarVisibility.Disabled)
            ScrollViewer.SetVerticalScrollBarVisibility(Me, ScrollBarVisibility.Auto)
            VirtualizingPanel.SetIsVirtualizing(Me, False)
            KeyboardNavigation.SetTabNavigation(Me, KeyboardNavigationMode.Once)

            _coalesceTimer = New DispatcherTimer With {.Interval = _coalesceDelay}
            AddHandler _coalesceTimer.Tick, AddressOf OnCoalesceTick
        End Sub

        Friend Event PageRequested As EventHandler(Of NavRailEventArgs)
        Friend Event JumpRequested As EventHandler(Of NavRailEventArgs)
        Friend Event HitRequested As EventHandler(Of NavRailEventArgs)
        Friend Event SectionToggleRequested As EventHandler(Of NavRailEventArgs)
        Friend Event SectionExpandRequested As EventHandler(Of NavRailSectionExpandEventArgs)

        Friend Shared Function IsRowSelectable(row As NavRailRow) As Boolean
            Return row IsNot Nothing AndAlso (row.Kind <> RailRowKind.Heading OrElse row.IsCollapsible)
        End Function

        Friend Sub RequestSectionExpanded(row As NavRailRow, expanded As Boolean)
            If row Is Nothing OrElse row.Kind <> RailRowKind.Heading OrElse Not row.IsCollapsible Then Return
            If row.IsExpanded = expanded Then Return
            RaiseEvent SectionExpandRequested(Me, New NavRailSectionExpandEventArgs(row, expanded))
        End Sub

        Friend Property CoalesceDelay As TimeSpan
            Get
                Return _coalesceDelay
            End Get
            Set(value As TimeSpan)
                _coalesceDelay = If(value < TimeSpan.Zero, TimeSpan.Zero, value)
                _coalesceTimer.Interval = _coalesceDelay
            End Set
        End Property

        Friend ReadOnly Property Rows As IReadOnlyList(Of NavRailRow)
            Get
                Return _rows
            End Get
        End Property

        Friend Property OpenPageId As String
            Get
                Return _openPageId
            End Get
            Set(value As String)
                _openPageId = value
                Dim matched As NavRailRow = Nothing
                For Each row As NavRailRow In _rows
                    If row Is Nothing Then Continue For
                    Dim isPage As Boolean = (row.Kind = RailRowKind.Page OrElse row.Kind = RailRowKind.ChildPage)
                    Dim openNow As Boolean = isPage AndAlso Not String.IsNullOrEmpty(value) AndAlso
                                             String.Equals(row.Id, value, StringComparison.Ordinal)
                    row.IsOpen = openNow
                    row.HoldsOpenPage = row.FoldsAway(value)
                    If openNow Then matched = row
                Next

                If matched IsNot Nothing AndAlso Not IsKeyboardFocusWithin Then
                    _suppressSelectionEvent = True
                    Try
                        SelectedItem = matched
                    Finally
                        _suppressSelectionEvent = False
                    End Try
                End If
            End Set
        End Property

        ''' <summary>Puts the open mark, the selection and a focus held in the rail back on this page, after a
        ''' page change that did not happen. Raises no event.</summary>
        Friend Sub RestoreOpenPage(pageId As String)
            _coalesceTimer.Stop()
            _pendingPageRow = Nothing
            OpenPageId = pageId

            Dim target As NavRailRow = Nothing
            For Each row As NavRailRow In _rows
                If row IsNot Nothing AndAlso row.IsOpen Then
                    target = row
                    Exit For
                End If
            Next
            If target Is Nothing Then Return

            Dim hadFocus As Boolean = IsKeyboardFocusWithin
            _suppressSelectionEvent = True
            Try
                SelectedItem = target
            Finally
                _suppressSelectionEvent = False
            End Try
            If Not hadFocus Then Return

            UpdateLayout()
            Dim container As NavRailItem = TryCast(ItemContainerGenerator.ContainerFromItem(target), NavRailItem)
            If container IsNot Nothing Then container.Focus()
        End Sub

        Friend Sub SetRows(rows As IReadOnlyList(Of NavRailRow))
            Dim focusedRow As NavRailRow = TryCast(SelectedItem, NavRailRow)
            Dim focusedId As String = If(focusedRow IsNot Nothing, focusedRow.Id, Nothing)
            Dim hadFocus As Boolean = IsKeyboardFocusWithin

            _coalesceTimer.Stop()
            _pendingPageRow = Nothing
            _rows = If(rows, New ReadOnlyCollection(Of NavRailRow)(Array.Empty(Of NavRailRow)()))
            RefreshIdentityInks()

            Dim openRow As NavRailRow = Nothing
            Dim refocusRow As NavRailRow = Nothing
            For Each row As NavRailRow In _rows
                If row Is Nothing Then Continue For
                Dim isPage As Boolean = (row.Kind = RailRowKind.Page OrElse row.Kind = RailRowKind.ChildPage)
                Dim openNow As Boolean = isPage AndAlso Not String.IsNullOrEmpty(_openPageId) AndAlso
                                         String.Equals(row.Id, _openPageId, StringComparison.Ordinal)
                row.IsOpen = openNow
                row.HoldsOpenPage = row.FoldsAway(_openPageId)
                If openNow Then openRow = row
                If Not String.IsNullOrEmpty(focusedId) AndAlso IsRowSelectable(row) AndAlso
                   String.Equals(row.Id, focusedId, StringComparison.Ordinal) Then
                    refocusRow = row
                End If
            Next

            If refocusRow Is Nothing AndAlso focusedRow IsNot Nothing AndAlso Not String.IsNullOrEmpty(focusedRow.SectionId) Then
                For Each row As NavRailRow In _rows
                    If row IsNot Nothing AndAlso row.Kind = RailRowKind.Heading AndAlso row.IsCollapsible AndAlso
                       String.Equals(row.Id, focusedRow.SectionId, StringComparison.Ordinal) Then
                        refocusRow = row
                        Exit For
                    End If
                Next
            End If

            _suppressSelectionEvent = True
            Try
                ItemsSource = _rows
                If refocusRow IsNot Nothing Then
                    SelectedItem = refocusRow
                ElseIf openRow IsNot Nothing Then
                    SelectedItem = openRow
                Else
                    SelectedItem = Nothing
                End If
            Finally
                _suppressSelectionEvent = False
            End Try

            If hadFocus AndAlso SelectedItem IsNot Nothing Then
                UpdateLayout()
                Dim container As NavRailItem = TryCast(ItemContainerGenerator.ContainerFromItem(SelectedItem), NavRailItem)
                If container IsNot Nothing Then container.Focus()
            End If
        End Sub

        Friend Sub RefreshIdentityInks()
            If IdentityHost Is Nothing OrElse Not _rows.Any(Function(row) Not String.IsNullOrEmpty(row?.IdentityInk)) Then Return

            Dim highContrast As Boolean = IdentityHost.IsHighContrast
            Dim palette As KitPalette = IdentityHost.Palette()
            Dim normal As Color = ThemeColor("Theme.SurfaceRaised", palette)
            Dim hovered As Color = ThemeColor("Theme.ControlHover", palette)
            Dim selected As Color = ThemeColor("Theme.SelectionFill", palette)
            Dim text As Color = ThemeColor("Theme.TextPrimary", palette)
            Dim selectedText As Color = ThemeColor("Theme.SelectionInk", palette)
            For Each row As NavRailRow In _rows
                If String.IsNullOrEmpty(row?.IdentityInk) Then Continue For
                Dim ink As Color? = If(highContrast, Nothing, IdentityHost.IdentityInk(row.IdentityInk))
                If Not ink.HasValue Then
                    row.SetIdentityGlyphInks(Nothing, Nothing, Nothing)
                Else
                    row.SetIdentityGlyphInks(ReadableIdentityBrush(ink.Value, text, normal),
                                             ReadableIdentityBrush(ink.Value, text, hovered),
                                             ReadableIdentityBrush(ink.Value, selectedText, selected))
                End If
            Next
        End Sub

        Private Function ThemeColor(key As String, palette As KitPalette) As Color
            Dim themed As SolidColorBrush = TryCast(TryFindResource(key), SolidColorBrush)
            Return If(themed Is Nothing, palette.ColorOf(key.Substring("Theme.".Length)), themed.Color)
        End Function

        Private Shared Function ReadableIdentityBrush(ink As Color, text As Color, fill As Color) As Brush
            Dim opaqueInk As Color = KitPalette.Blend(ink, fill, ink.A / 255.0)
            For stepIndex As Integer = 0 To 100
                Dim candidate As Color = KitPalette.Blend(opaqueInk, text, 1.0 - stepIndex / 100.0)
                If KitPalette.Contrast(candidate, fill) >= 3.0 Then
                    Dim brush As New SolidColorBrush(candidate)
                    brush.Freeze()
                    Return brush
                End If
            Next
            Return Nothing   ' use the foreground declared by the current rail theme
        End Function

        Friend Function MeasureWidest() As Double
            Return MeasureWidest(_rows)
        End Function

        Friend Function MeasureWidest(rows As IReadOnlyList(Of NavRailRow)) As Double
            If rows Is Nothing OrElse rows.Count = 0 Then Return 0.0

            ApplyTemplate()
            UpdateLayout()

            Dim useRealized As Boolean = Object.ReferenceEquals(rows, _rows)
            Dim widest As Double = 0.0
            Dim inf As New Size(Double.PositiveInfinity, Double.PositiveInfinity)

            For Each row As NavRailRow In rows
                If row Is Nothing Then Continue For
                Dim container As NavRailItem = If(useRealized, TryCast(ItemContainerGenerator.ContainerFromItem(row), NavRailItem), Nothing)
                If container IsNot Nothing Then
                    container.ApplyTemplate()
                    container.Measure(inf)
                    If container.DesiredSize.Width > widest Then
                        widest = container.DesiredSize.Width
                    End If
                Else
                    Dim probe As New NavRailItem With {
                        .DataContext = row,
                        .Content = row
                    }
                    If Application.Current IsNot Nothing Then
                        probe.Resources = Application.Current.Resources
                    End If
                    probe.ApplyTemplate()
                    probe.Measure(inf)
                    If probe.DesiredSize.Width > widest Then
                        widest = probe.DesiredSize.Width
                    End If
                End If
            Next

            Return widest
        End Function

        Friend Sub Activate(row As NavRailRow)
            If row Is Nothing Then Return
            Select Case row.Kind
                Case RailRowKind.Page, RailRowKind.ChildPage
                    _coalesceTimer.Stop()
                    _pendingPageRow = Nothing
                    OpenPageId = row.Id
                    RaiseEvent PageRequested(Me, New NavRailEventArgs(row))
                Case RailRowKind.Jump
                    RaiseEvent JumpRequested(Me, New NavRailEventArgs(row))
                Case RailRowKind.Hit
                    RaiseEvent HitRequested(Me, New NavRailEventArgs(row))
                Case RailRowKind.Heading
                    If row.IsCollapsible Then
                        RaiseEvent SectionToggleRequested(Me, New NavRailEventArgs(row))
                    End If
            End Select
        End Sub

        Friend Sub FocusOpenRow()
            Dim target As NavRailRow = Nothing
            For Each r As NavRailRow In _rows
                If r IsNot Nothing AndAlso r.IsOpen Then
                    target = r
                    Exit For
                End If
            Next
            If target Is Nothing Then
                For Each r As NavRailRow In _rows
                    If IsRowSelectable(r) Then
                        target = r
                        Exit For
                    End If
                Next
            End If
            If target Is Nothing Then Return

            _suppressSelectionEvent = True
            Try
                SelectedItem = target
            Finally
                _suppressSelectionEvent = False
            End Try

            UpdateLayout()
            Dim container As NavRailItem = TryCast(ItemContainerGenerator.ContainerFromItem(target), NavRailItem)
            If container IsNot Nothing Then
                container.Focus()
            Else
                Focus()
            End If
        End Sub

        Friend Sub SelectFirstSelectable()
            For Each r As NavRailRow In _rows
                If IsRowSelectable(r) Then
                    _suppressSelectionEvent = True
                    Try
                        SelectedItem = r
                    Finally
                        _suppressSelectionEvent = False
                    End Try
                    Return
                End If
            Next
        End Sub

        Friend Sub FocusSelectedRow()
            If SelectedItem Is Nothing Then SelectFirstSelectable()
            If SelectedItem Is Nothing Then Return
            UpdateLayout()
            Dim container As NavRailItem = TryCast(ItemContainerGenerator.ContainerFromItem(SelectedItem), NavRailItem)
            If container IsNot Nothing Then
                container.Focus()
            Else
                Focus()
            End If
        End Sub

        Friend Sub ActivateSelectedHit()
            Dim row As NavRailRow = TryCast(SelectedItem, NavRailRow)
            If row IsNot Nothing AndAlso row.Kind = RailRowKind.Hit Then
                Activate(row)
                Return
            End If
            For Each r As NavRailRow In _rows
                If r IsNot Nothing AndAlso r.Kind = RailRowKind.Hit Then
                    Activate(r)
                    Return
                End If
            Next
        End Sub

        Friend Sub OnItemMousePressed(row As NavRailRow)
            If row Is Nothing Then Return
            If row.Kind = RailRowKind.Page OrElse row.Kind = RailRowKind.ChildPage Then
                _coalesceTimer.Stop()
                _pendingPageRow = Nothing
                OpenPageId = row.Id
                RaiseEvent PageRequested(Me, New NavRailEventArgs(row))
            End If
        End Sub

        Friend Sub OnItemMouseReleased(row As NavRailRow)
            If row Is Nothing Then Return
            If row.Kind = RailRowKind.Jump OrElse row.Kind = RailRowKind.Hit OrElse
               (row.Kind = RailRowKind.Heading AndAlso row.IsCollapsible) Then
                Activate(row)
            End If
        End Sub

        Protected Overrides Function GetContainerForItemOverride() As DependencyObject
            Return New NavRailItem()
        End Function

        Protected Overrides Function IsItemItsOwnContainerOverride(item As Object) As Boolean
            Return TypeOf item Is NavRailItem
        End Function

        Protected Overrides Sub OnSelectionChanged(e As SelectionChangedEventArgs)
            MyBase.OnSelectionChanged(e)
            If _suppressSelectionEvent Then Return

            Dim selected As NavRailRow = TryCast(SelectedItem, NavRailRow)
            If selected Is Nothing Then Return

            If selected.Kind = RailRowKind.Heading AndAlso Not selected.IsCollapsible Then
                Dim idx As Integer = SelectedIndex
                Dim nextRow As NavRailRow = Nothing
                For i As Integer = idx + 1 To _rows.Count - 1
                    If IsRowSelectable(_rows(i)) Then
                        nextRow = _rows(i)
                        Exit For
                    End If
                Next
                If nextRow Is Nothing Then
                    For i As Integer = idx - 1 To 0 Step -1
                        If IsRowSelectable(_rows(i)) Then
                            nextRow = _rows(i)
                            Exit For
                        End If
                    Next
                End If
                SelectedItem = nextRow
                Return
            End If

            Select Case selected.Kind
                Case RailRowKind.Page, RailRowKind.ChildPage
                    _openPageId = selected.Id
                    For Each r As NavRailRow In _rows
                        If r IsNot Nothing Then
                            r.IsOpen = (r Is selected)
                        End If
                    Next
                    _pendingPageRow = selected
                    _coalesceTimer.Stop()
                    _coalesceTimer.Interval = _coalesceDelay
                    _coalesceTimer.Start()
                Case RailRowKind.Jump, RailRowKind.Hit, RailRowKind.Heading
                    ' Cursor moves; OpenPageId does not change.
            End Select
        End Sub

        Protected Overrides Sub OnPreviewKeyDown(e As KeyEventArgs)
            Dim isRtl As Boolean = (FlowDirection = FlowDirection.RightToLeft)
            Dim collapseKey As Key = If(isRtl, Key.Right, Key.Left)
            Dim expandKey As Key = If(isRtl, Key.Left, Key.Right)
            Dim selected As NavRailRow = TryCast(SelectedItem, NavRailRow)

            If e.Key = collapseKey OrElse e.Key = expandKey Then
                If selected IsNot Nothing Then
                    If selected.Kind = RailRowKind.Heading AndAlso selected.IsCollapsible Then
                        If e.Key = collapseKey AndAlso selected.IsExpanded Then
                            RequestSectionExpanded(selected, False)
                        ElseIf e.Key = expandKey AndAlso Not selected.IsExpanded Then
                            RequestSectionExpanded(selected, True)
                        End If
                    ElseIf e.Key = collapseKey AndAlso Not String.IsNullOrEmpty(selected.SectionId) Then
                        For Each r As NavRailRow In _rows
                            If r IsNot Nothing AndAlso r.Kind = RailRowKind.Heading AndAlso r.IsCollapsible AndAlso
                               String.Equals(r.Id, selected.SectionId, StringComparison.Ordinal) Then
                                SelectedItem = r
                                UpdateLayout()
                                Dim container As NavRailItem = TryCast(ItemContainerGenerator.ContainerFromItem(r), NavRailItem)
                                If container IsNot Nothing Then container.Focus()
                                Exit For
                            End If
                        Next
                    End If
                End If
                e.Handled = True
                Return
            End If

            If selected IsNot Nothing Then
                If e.Key = Key.Enter OrElse e.Key = Key.Space Then
                    If selected.Kind = RailRowKind.Jump OrElse (selected.Kind = RailRowKind.Heading AndAlso selected.IsCollapsible) Then
                        Activate(selected)
                        e.Handled = True
                        Return
                    ElseIf selected.Kind = RailRowKind.Hit AndAlso e.Key = Key.Enter Then
                        Activate(selected)
                        e.Handled = True
                        Return
                    ElseIf selected.Kind = RailRowKind.Page OrElse selected.Kind = RailRowKind.ChildPage Then
                        e.Handled = True
                        Return
                    End If
                End If
            End If
            MyBase.OnPreviewKeyDown(e)
        End Sub

        Protected Overrides Function OnCreateAutomationPeer() As AutomationPeer
            Return New NavRailPeer(Me)
        End Function

        Private Sub OnCoalesceTick(sender As Object, e As EventArgs)
            _coalesceTimer.Stop()
            Dim row As NavRailRow = _pendingPageRow
            _pendingPageRow = Nothing
            If row IsNot Nothing Then
                RaiseEvent PageRequested(Me, New NavRailEventArgs(row))
            End If
        End Sub

    End Class

    Friend NotInheritable Class NavRailItem
        Inherits ListBoxItem

        Private _pressedOnSelf As Boolean

        Shared Sub New()
            DefaultStyleKeyProperty.OverrideMetadata(GetType(NavRailItem),
                                                     New FrameworkPropertyMetadata(GetType(NavRailItem)))
        End Sub

        Protected Overrides Sub OnMouseLeftButtonDown(e As MouseButtonEventArgs)
            _pressedOnSelf = True
            MyBase.OnMouseLeftButtonDown(e)
            Dim rail As NavRail = TryCast(ItemsControl.ItemsControlFromItemContainer(Me), NavRail)
            Dim row As NavRailRow = TryCast(DataContext, NavRailRow)
            If rail IsNot Nothing AndAlso row IsNot Nothing Then
                rail.OnItemMousePressed(row)
            End If
        End Sub

        Protected Overrides Sub OnMouseLeftButtonUp(e As MouseButtonEventArgs)
            Dim wasPressed As Boolean = _pressedOnSelf
            _pressedOnSelf = False
            MyBase.OnMouseLeftButtonUp(e)
            If Not wasPressed Then Return
            Dim rail As NavRail = TryCast(ItemsControl.ItemsControlFromItemContainer(Me), NavRail)
            Dim row As NavRailRow = TryCast(DataContext, NavRailRow)
            If rail IsNot Nothing AndAlso row IsNot Nothing Then
                rail.OnItemMouseReleased(row)
            End If
        End Sub

        Protected Overrides Function OnCreateAutomationPeer() As AutomationPeer
            ' ListBoxItemAutomationPeer (created by NavRailPeer.CreateItemAutomationPeer) delegates
            ' visual bounds/offscreen queries to this wrapper peer; returning an ItemAutomationPeer here recurses.
            Return MyBase.OnCreateAutomationPeer()
        End Function

    End Class

End Namespace
