Imports System.Collections.ObjectModel
Imports System.Windows
Imports System.Windows.Automation.Peers
Imports System.Windows.Controls
Imports System.Windows.Input
Imports System.Windows.Threading

Namespace Shell

    Friend NotInheritable Class NavRailEventArgs
        Inherits EventArgs

        Public Sub New(row As NavRailRow)
            Me.Row = row
        End Sub

        Public ReadOnly Property Row As NavRailRow
    End Class

    Friend NotInheritable Class NavRail
        Inherits ListBox

        Private _rows As IReadOnlyList(Of NavRailRow) = New ReadOnlyCollection(Of NavRailRow)(Array.Empty(Of NavRailRow)())
        Private _openPageId As String
        Private _coalesceDelay As TimeSpan = TimeSpan.FromMilliseconds(60)
        Private ReadOnly _coalesceTimer As DispatcherTimer
        Private _pendingPageRow As NavRailRow
        Private _suppressSelectionEvent As Boolean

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

            Dim openRow As NavRailRow = Nothing
            Dim refocusRow As NavRailRow = Nothing
            For Each row As NavRailRow In _rows
                If row Is Nothing Then Continue For
                Dim isPage As Boolean = (row.Kind = RailRowKind.Page OrElse row.Kind = RailRowKind.ChildPage)
                Dim openNow As Boolean = isPage AndAlso Not String.IsNullOrEmpty(_openPageId) AndAlso
                                         String.Equals(row.Id, _openPageId, StringComparison.Ordinal)
                row.IsOpen = openNow
                If openNow Then openRow = row
                If Not String.IsNullOrEmpty(focusedId) AndAlso row.Kind <> RailRowKind.Heading AndAlso
                   String.Equals(row.Id, focusedId, StringComparison.Ordinal) Then
                    refocusRow = row
                End If
            Next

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

        Friend Function MeasureWidest() As Double
            If _rows Is Nothing OrElse _rows.Count = 0 Then Return 0.0

            ApplyTemplate()
            UpdateLayout()

            Dim widest As Double = 0.0
            Dim inf As New Size(Double.PositiveInfinity, Double.PositiveInfinity)

            For Each row As NavRailRow In _rows
                If row Is Nothing Then Continue For
                Dim container As NavRailItem = TryCast(ItemContainerGenerator.ContainerFromItem(row), NavRailItem)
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
                    If r IsNot Nothing AndAlso r.Kind <> RailRowKind.Heading Then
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
                If r IsNot Nothing AndAlso r.Kind <> RailRowKind.Heading Then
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
            If row.Kind = RailRowKind.Jump OrElse row.Kind = RailRowKind.Hit Then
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

            If selected.Kind = RailRowKind.Heading Then
                Dim idx As Integer = SelectedIndex
                Dim nextRow As NavRailRow = Nothing
                For i As Integer = idx + 1 To _rows.Count - 1
                    If _rows(i) IsNot Nothing AndAlso _rows(i).Kind <> RailRowKind.Heading Then
                        nextRow = _rows(i)
                        Exit For
                    End If
                Next
                If nextRow Is Nothing Then
                    For i As Integer = idx - 1 To 0 Step -1
                        If _rows(i) IsNot Nothing AndAlso _rows(i).Kind <> RailRowKind.Heading Then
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
                Case RailRowKind.Jump, RailRowKind.Hit
                    ' Cursor moves; OpenPageId does not change.
            End Select
        End Sub

        Protected Overrides Sub OnPreviewKeyDown(e As KeyEventArgs)
            If e.Key = Key.Left OrElse e.Key = Key.Right Then
                e.Handled = True
                Return
            End If
            Dim selected As NavRailRow = TryCast(SelectedItem, NavRailRow)
            If selected IsNot Nothing Then
                If e.Key = Key.Enter OrElse e.Key = Key.Space Then
                    If selected.Kind = RailRowKind.Jump Then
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
