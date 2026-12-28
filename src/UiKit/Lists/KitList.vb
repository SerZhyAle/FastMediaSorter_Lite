Imports System.Collections.ObjectModel
Imports System.Globalization
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Automation.Peers
Imports System.Windows.Automation.Provider
Imports System.Windows.Controls
Imports System.Windows.Controls.Primitives
Imports System.Windows.Input
Imports System.Windows.Media
Imports Sza.UiKit.Host
Imports Sza.UiKit.Lists
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell

Namespace Controls

    ''' <summary>The list of KIT_API.md section 4, from a ListSpec.</summary>
    Public NotInheritable Class KitList
        Inherits Control

        Private ReadOnly _spec As ListSpec
        Private ReadOnly _source As IListSource
        Private ReadOnly _session As IPageSession
        Private ReadOnly _stateId As String
        Private ReadOnly _host As IKitHost
        Private ReadOnly _core As ListCore
        Private ReadOnly _selection As ListSelection
        Private ReadOnly _runner As CommandRunner
        Private ReadOnly _store As ListStateStore
        Private ReadOnly _header As ListHeader
        Private ReadOnly _toolRow As ListToolRow
        Private ReadOnly _cellEditHost As CellEditHost
        Private ReadOnly _lazyValues As LazyValues
        Private ReadOnly _headerDrag As HeaderDrag
        Private ReadOnly _rubberBand As RubberBand
        Private ReadOnly _dragDrop As ListDragDrop
        Private ReadOnly _listBox As KitListBox
        Private ReadOnly _layout As New ListLayoutSnapshot()
        Private ReadOnly _loadingTimer As System.Windows.Threading.DispatcherTimer
        Private _loadingTextShown As Boolean
        Private _emptyControl As KitEmptyState
        Private _failedStrip As KitStateStrip
        Private _stateMessageText As TextBlock
        Private _loadingProgressBar As ProgressBar

        Private _failedHost As ContentControl
        Private _toolHost As ContentControl
        Private _headerHost As ContentControl
        Private _listHost As ContentControl
        Private _stateOverlay As ContentControl
        Private _scrollViewer As ScrollViewer

        Private _maxRows As Integer
        Private _frameless As Boolean
        Private _isActive As Boolean = True
        Private _syncingSelection As Boolean
        Private _pendingScrollKey As String
        Private _loadCts As CancellationTokenSource

        ' Scroll anchor across refresh
        Private _anchorKey As String
        Private _anchorDelta As Double
        Private _anchorIndex As Integer
        Private _previousCursorIndex As Integer = -1

        ' Type-ahead state
        Private _typeAhead As String = ""
        Private _lastTypeAheadTicks As Long

        ' Active visible columns and computed widths
        Private _visibleColumnIds As List(Of String)
        Private _columnWidths As ColumnResult() = Array.Empty(Of ColumnResult)()
        Private _appliedLayout As String
        Private _userWidths As Dictionary(Of String, Double)
        Private _presentation As ListPresentation = ListPresentation.Details

        Shared Sub New()
            DefaultStyleKeyProperty.OverrideMetadata(GetType(KitList), New FrameworkPropertyMetadata(GetType(KitList)))
            PageHost.RegisterBody(GetType(ListPage),
                                  Function(p, c, s, h) ListPageBody.Create(p, DirectCast(c, ListPage), s, h))
        End Sub

        ''' <summary>stateId is the context key the ListState is remembered under (IKitHost.LoadListState
        ''' (stateId, spec.Id)); Nothing = nothing is remembered.</summary>
        Public Sub New(spec As ListSpec, session As IPageSession, stateId As String)
            Me.New(spec, session, stateId, KitApp.Host)
        End Sub

        Friend Sub New(spec As ListSpec, session As IPageSession, stateId As String, host As IKitHost)
            If spec Is Nothing Then Throw New ArgumentNullException(NameOf(spec))
            _spec = spec
            _session = session
            _stateId = stateId
            _host = host
            _source = spec.CreateSource()
            _core = New ListCore(_source, Function() If(_host?.UiCulture, CultureInfo.CurrentUICulture))
            _selection = New ListSelection(Function() _core.Rows, spec.MultiSelect, spec.MarkMode)
            _runner = New CommandRunner(session, host)
            _store = New ListStateStore(host, stateId, _source)
            _presentation = _store.CurrentPresentation()
            _visibleColumnIds = _store.VisibleColumns().ToList()
            _userWidths = _store.State.Widths

            _core.Query.SortColumn = _store.State.SortColumn
            _core.Query.SortDescending = _store.State.SortDescending
            _core.Query.Facets = If(_store.State.Facets IsNot Nothing,
                                    New Dictionary(Of String, String)(_store.State.Facets, StringComparer.Ordinal),
                                    New Dictionary(Of String, String)(StringComparer.Ordinal))

            _header = New ListHeader(_source, _store, _host)
            AddHandler _header.SortRequested, Sub(columnId, descending) _spec.SortChosen?.Invoke(columnId, descending)
            _cellEditHost = New CellEditHost(Me, _host)
            _lazyValues = New LazyValues(_source, SynchronizationContext.Current)
            _headerDrag = New HeaderDrag(Me, _header)
            If ListToolRow.IsNeeded(_source) Then
                _toolRow = New ListToolRow(_source, _store, _host)
                AddHandler _toolRow.FilterApplied, AddressOf OnToolRowFilterApplied
                AddHandler _toolRow.FilterClearedAndReturnFocus, AddressOf OnToolRowFilterCleared
                AddHandler _toolRow.FacetSelected, AddressOf OnToolRowFacetSelected
                AddHandler _toolRow.PresentationSelected, AddressOf OnToolRowPresentationSelected
            End If

            _loadingTimer = New System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background) With {
                .Interval = TimeSpan.FromMilliseconds(150)
            }
            AddHandler _loadingTimer.Tick, AddressOf OnLoadingTimerTick

            _listBox = New KitListBox With {
                .ItemsSource = _core.Rows,
                .SelectionMode = If(spec.MultiSelect, SelectionMode.Extended, SelectionMode.Single)
            }
            ' The rows control is what takes the focus, so it carries the name given to the list.
            _listBox.SetBinding(AutomationProperties.NameProperty,
                                New System.Windows.Data.Binding With {.Source = Me, .Path = New PropertyPath(AutomationProperties.NameProperty)})
            _layout.Host = host
            _layout.Source = _source
            _layout.Presentation = _presentation
            _layout.Factor = Math.Max(0.5, CurrentMetrics().Factor)
            _layout.HasCheckColumn = _source.HasCheckColumn
            _layout.CheckCaption = If(spec.CheckCaption, "")
            _layout.RowRule = spec.RowRule
            _layout.OnToggleCheck = AddressOf OnToggleRowCheck
            _layout.OnToggleGroupCheck = AddressOf OnToggleGroupCheck
            _layout.OnToggleGroupExpand = AddressOf OnToggleGroupExpand
            _listBox.Layout = _layout
            _rubberBand = New RubberBand(Me, _listBox)
            _dragDrop = New ListDragDrop(Me, _listBox)

            AddHandler _listBox.ContainerPrepared, AddressOf OnContainerPrepared
            AddHandler _listBox.ContainerCleared, AddressOf OnContainerCleared

            AutomationProperties.SetAutomationId(Me, spec.Id)
            FlowDirection = If(If(_host?.IsRightToLeft, False), FlowDirection.RightToLeft, FlowDirection.LeftToRight)
            Focusable = False

            AddHandler _core.RowsChanging, AddressOf OnCoreRowsChanging
            AddHandler _core.RowsChanged, AddressOf OnCoreRowsChanged
            AddHandler _core.StateChanged, AddressOf OnCoreStateChanged
            AddHandler _store.Changed, AddressOf OnStoreChanged
            AddHandler _selection.Changed, AddressOf OnSelectionChanged
            AddHandler _selection.CursorChanged, AddressOf OnSelectionCursorChanged
            AddHandler _listBox.SelectionChanged, AddressOf OnListBoxSelectionChanged
            AddHandler _listBox.PreviewKeyDown, AddressOf OnListBoxPreviewKeyDown
            AddHandler _listBox.TextInput, AddressOf OnListBoxTextInput
            AddHandler _listBox.MouseDoubleClick, AddressOf OnListBoxMouseDoubleClick
            AddHandler _listBox.PreviewMouseRightButtonDown, AddressOf OnListBoxPreviewRightButtonDown
            AddHandler _listBox.ContextMenuOpening, AddressOf OnListBoxContextMenuOpening
            AddHandler _listBox.GotKeyboardFocus, AddressOf OnListBoxFocusChanged
            AddHandler _listBox.LostKeyboardFocus, AddressOf OnListBoxFocusChanged
            AddHandler _listBox.SizeChanged, AddressOf OnListBoxSizeChanged
            AddHandler Loaded, AddressOf OnKitListLoaded
            AddHandler ContextMenuOpening, AddressOf OnOwnContextMenuOpening

            UpdateMetricsIntoLayout()
        End Sub

        Public ReadOnly Property Selection As IListSelection
            Get
                Return _selection
            End Get
        End Property

        Public ReadOnly Property IsActive As Boolean
            Get
                Return _isActive
            End Get
        End Property

        Public Sub Activate()
            Dim win = Window.GetWindow(Me)
            If win IsNot Nothing Then
                ActiveList.Of(win)?.SetCurrent(Me)
            Else
                _isActive = True
                _listBox.IsListFocusedVisual = True
                _listBox.RefreshContainerStates()
            End If
            _listBox.Focus()
            RaiseEvent Activated(Me, EventArgs.Empty)
        End Sub

        ''' <summary>The presentation on screen. A value the declaration does not allow is ignored.</summary>
        Public Property Presentation As ListPresentation
            Get
                Return _presentation
            End Get
            Set(value As ListPresentation)
                If (_spec.Presentations And value) = 0 Then Return
                _store.SetPresentation(value)
            End Set
        End Property

        Public Function IsColumnVisible(columnId As String) As Boolean
            Return _store.VisibleColumns().Contains(columnId)
        End Function

        ''' <summary>A required column stays visible.</summary>
        Public Sub SetColumnVisible(columnId As String, visible As Boolean)
            _store.SetVisible(columnId, visible)
        End Sub

        ''' <summary>Drops the column sort: the rows show in the order they were loaded.</summary>
        Public Sub ShowUnsorted()
            _store.SetSort(Nothing, False)
            _spec.Unsorted?.Invoke()
        End Sub

        ''' <summary>Orders the rows by a column as a header click would, without telling SortChosen; no column id
        ''' is the load order. A column the list does not declare is ignored.</summary>
        Public Sub ShowSort(columnId As String, descending As Boolean)
            _store.SetSort(columnId, descending)
        End Sub

        Friend Sub CyclePresentation()
            Dim allowed As New List(Of ListPresentation)()
            If (_spec.Presentations And ListPresentation.Details) <> 0 Then allowed.Add(ListPresentation.Details)
            If (_spec.Presentations And ListPresentation.Compact) <> 0 Then allowed.Add(ListPresentation.Compact)
            If (_spec.Presentations And ListPresentation.Tiles) <> 0 Then allowed.Add(ListPresentation.Tiles)
            If allowed.Count <= 1 Then Return
            Dim idx As Integer = allowed.IndexOf(_presentation)
            Dim nextPres = allowed((idx + 1) Mod allowed.Count)
            _store.SetPresentation(nextPres)
        End Sub

        Friend ReadOnly Property HeaderDragController As HeaderDrag
            Get
                Return _headerDrag
            End Get
        End Property

        Friend ReadOnly Property RubberBandController As RubberBand
            Get
                Return _rubberBand
            End Get
        End Property

        Friend ReadOnly Property DragDropController As ListDragDrop
            Get
                Return _dragDrop
            End Get
        End Property

        Friend ReadOnly Property LazyCache As LazyValues
            Get
                Return _lazyValues
            End Get
        End Property

        Friend Function EstimateColumnContentPixels(c As ColumnInfo, factor As Double) As Double
            Return EstimateContentWidth(c, factor)
        End Function

        Public Function RefreshAsync() As Task
            If _core.State = ListLoadState.Loading AndAlso Not _loadingTextShown AndAlso Not _loadingTimer.IsEnabled Then
                _loadingTimer.Start()
            End If
            _lazyValues.Clear()
            Dim token As CancellationToken = If(_loadCts IsNot Nothing, _loadCts.Token,
                                                If(_session IsNot Nothing, _session.Cancel, CancellationToken.None))
            Return _core.RefreshAsync(token)
        End Function

        ''' <summary>Links the session token with the owner page's token, so closing the page cancels this list's loads.</summary>
        Friend Sub BindLoadCancel(pageToken As CancellationToken)
            _loadCts?.Dispose()
            Dim sessionToken As CancellationToken = If(_session IsNot Nothing, _session.Cancel, CancellationToken.None)
            _loadCts = CancellationTokenSource.CreateLinkedTokenSource(sessionToken, pageToken)
        End Sub

        ''' <summary>Stops the loading timer and the lazy cell requests; used when the owner page closes.</summary>
        Friend Sub StopLoading()
            _loadingTimer.Stop()
            ClearLoadingProgressBar()
            _lazyValues.Clear()
        End Sub

        Public Sub BeginEdit(key As String, columnId As String)
            Dim row = FindRow(key)
            If row IsNot Nothing Then
                _cellEditHost.Begin(row, columnId)
            End If
            OnBeginEditHook?.Invoke(key, columnId)
        End Sub

        Friend ReadOnly Property CellEditor As CellEditHost
            Get
                Return _cellEditHost
            End Get
        End Property

        ''' <summary>Drops the selection, the marks and the cursor: the next rows are another list's, and none of them
        ''' may inherit the old cursor's place.</summary>
        Public Sub ResetSelection()
            _selection.Reset()
        End Sub

        Public Sub ScrollTo(key As String)
            If String.IsNullOrEmpty(key) Then Return
            Dim idx As Integer = IndexOfRowKey(key)
            If idx < 0 Then
                _pendingScrollKey = key
                Return
            End If
            If _presentation <> ListPresentation.Details Then
                Dim tilePanel As KitTilePanel = KitTilePanel.FindIn(_listBox)
                If tilePanel IsNot Nothing Then
                    tilePanel.ScrollIndexIntoView(idx, alignToStart:=True)
                    _pendingScrollKey = Nothing
                    Return
                End If
            End If
            EnsureScrollViewer()
            If _scrollViewer IsNot Nothing Then
                _scrollViewer.ScrollToVerticalOffset(RowTopOffset(idx))
                _listBox.UpdateLayout()
                _pendingScrollKey = Nothing
            Else
                _pendingScrollKey = key
                _listBox.ScrollIntoView(_core.Rows(idx))
            End If
        End Sub

        Public Event Activated As EventHandler
        Public Event CursorChanged As EventHandler

        Friend ReadOnly Property Core As ListCore
            Get
                Return _core
            End Get
        End Property

        Friend ReadOnly Property Runner As CommandRunner
            Get
                Return _runner
            End Get
        End Property

        Friend ReadOnly Property Spec As ListSpec
            Get
                Return _spec
            End Get
        End Property

        Friend ReadOnly Property Source As IListSource
            Get
                Return _source
            End Get
        End Property

        Friend ReadOnly Property Host As IKitHost
            Get
                Return _host
            End Get
        End Property

        Friend ReadOnly Property StateId As String
            Get
                Return _stateId
            End Get
        End Property

        Friend ReadOnly Property LayoutSnapshot As ListLayoutSnapshot
            Get
                Return _layout
            End Get
        End Property

        Friend ReadOnly Property SelectionInternal As ListSelection
            Get
                Return _selection
            End Get
        End Property

        Friend ReadOnly Property StateStore As ListStateStore
            Get
                Return _store
            End Get
        End Property

        Friend ReadOnly Property Header As ListHeader
            Get
                Return _header
            End Get
        End Property

        Friend ReadOnly Property ToolRow As ListToolRow
            Get
                Return _toolRow
            End Get
        End Property

        Friend ReadOnly Property EmptyStateControl As KitEmptyState
            Get
                Return _emptyControl
            End Get
        End Property

        Friend ReadOnly Property FailedStripControl As KitStateStrip
            Get
                Return _failedStrip
            End Get
        End Property

        Friend ReadOnly Property LoadingProgressBar As ProgressBar
            Get
                If _stateOverlay Is Nothing OrElse _stateOverlay.Visibility <> Visibility.Visible Then Return Nothing
                Return _loadingProgressBar
            End Get
        End Property

        Friend ReadOnly Property StateMessageText As String
            Get
                If _stateOverlay Is Nothing OrElse _stateOverlay.Visibility <> Visibility.Visible Then Return ""
                If _stateMessageText IsNot Nothing Then
                    Return If(_stateMessageText.Text, "")
                End If
                Return ""
            End Get
        End Property

        Friend Function ColumnsCommand() As KitCommand
            Dim caption As String = If(_host?.Strings?.Columns, "Columns")
            Return New KitCommand("list-columns", caption,
                                  Function(ctx)
                                      _header.OpenChooser(_header)
                                      Return Task.CompletedTask
                                  End Function) With {.Place = CommandPlace.More}
        End Function

        Friend Property MaxRows As Integer
            Get
                Return _maxRows
            End Get
            Set(value As Integer)
                Dim clamped As Integer = Math.Max(0, value)
                If _maxRows = clamped Then Return
                _maxRows = clamped
                InvalidateMeasure()
            End Set
        End Property

        Friend Property Frameless As Boolean
            Get
                Return _frameless
            End Get
            Set(value As Boolean)
                If _frameless = value Then Return
                _frameless = value
                ApplyFrameStyle()
            End Set
        End Property

        Friend Property OnBeginEditHook As Action(Of String, String)
        Friend Property OnHeaderWidthChanged As Action(Of IReadOnlyList(Of ColumnInfo), ColumnResult())
        Friend Property OnStateVisualChanged As Action
        Friend Property OnFocusFilterHook As Action
        Friend Property OnCommandBarRefreshHook As Action

        Friend Function Context() As CommandContext
            Dim selectedKeys As IReadOnlyList(Of String) =
                If(_spec.MarkMode AndAlso _selection.MarkedKeys.Count > 0, _selection.MarkedKeys,
                   If(_spec.MarkMode AndAlso _selection.CursorKey IsNot Nothing, New String() {_selection.CursorKey}, _selection.Keys))
            Dim keySet As New HashSet(Of String)(selectedKeys, StringComparer.Ordinal)
            Dim selectedObjects As New List(Of Object)(selectedKeys.Count)
            For Each r As KitRow In _core.Rows
                If Not r.IsGroup AndAlso keySet.Contains(r.Key) Then
                    selectedObjects.Add(r.Source)
                End If
            Next
            Return New CommandContext(selectedKeys, selectedObjects, _session)
        End Function

        Friend Sub FocusFilter()
            If _toolRow IsNot Nothing Then
                _toolRow.FocusFilter()
            Else
                OnFocusFilterHook?.Invoke()
            End If
        End Sub

        Friend Sub SetActiveVisual(active As Boolean)
            _isActive = active
            _listBox.IsListFocusedVisual = active
            _listBox.RefreshContainerStates()
        End Sub

        Friend Sub SetVisibleColumnIds(ids As IReadOnlyList(Of String))
            _visibleColumnIds = If(ids, Array.Empty(Of String)()).ToList()
            RedistributeColumns()
        End Sub

        Friend Sub SetUserWidths(widths As Dictionary(Of String, Double))
            _userWidths = widths
            RedistributeColumns()
        End Sub

        Friend ReadOnly Property VisibleColumns As IReadOnlyList(Of ColumnInfo)
            Get
                Return _layout.VisibleColumns
            End Get
        End Property

        Friend ReadOnly Property ColumnWidths As ColumnResult()
            Get
                Return _columnWidths
            End Get
        End Property

        Friend Function RealizedRowCount() As Integer
            Return _listBox.CountRealizedContainers()
        End Function

        Friend Function RowTopOffsetInViewport(key As String) As Double
            Dim idx As Integer = IndexOfRowKey(key)
            If idx < 0 Then Return Double.NaN
            EnsureScrollViewer()
            Dim container = TryCast(_listBox.ItemContainerGenerator.ContainerFromIndex(idx), FrameworkElement)
            If container IsNot Nothing AndAlso _scrollViewer IsNot Nothing Then
                Dim pt = container.TransformToAncestor(_scrollViewer).Transform(New Point(0, 0))
                Return pt.Y
            End If
            Dim vOff As Double = If(_scrollViewer IsNot Nothing, _scrollViewer.VerticalOffset, 0.0)
            Return RowTopOffset(idx) - vOff
        End Function

        Friend Function HasVisibleHorizontalScrollBar() As Boolean
            EnsureScrollViewer()
            If _scrollViewer Is Nothing Then Return False
            Return _scrollViewer.ComputedHorizontalScrollBarVisibility = Visibility.Visible
        End Function

        Friend Function EffectiveViewportWidth() As Double
            EnsureScrollViewer()
            If _scrollViewer IsNot Nothing AndAlso _scrollViewer.ViewportWidth > 0 Then
                Return _scrollViewer.ViewportWidth
            End If
            If _listBox.ActualWidth > 0 Then Return _listBox.ActualWidth
            Dim borderW As Double = If(_frameless, 0.0, 2.0 * CurrentMetrics().Border)
            Return Math.Max(0.0, ActualWidth - borderW)
        End Function

        Friend Function EffectiveRowHeight() As Double
            Dim m = CurrentMetrics()
            Dim lines As Integer = 1
            For Each c As ColumnInfo In CurrentVisibleColumns()
                Dim colLines As Integer = Math.Max(1, c.MaxLines)
                If c.HasSecondary Then colLines = Math.Max(colLines, 2)
                If colLines > lines Then lines = colLines
            Next
            Return Math.Max(1.0, m.RowHeight * lines)
        End Function

        Friend Function RowHeightFor(row As KitRow) As Double
            If _presentation <> ListPresentation.Details OrElse row Is Nothing Then
                Return EffectiveRowHeight()
            End If
            Dim m = CurrentMetrics()
            Return Math.Max(1.0, Math.Max(1.0, m.RowHeight) * ListLayoutSnapshot.RowLinesFor(row, CurrentVisibleColumns()))
        End Function

        Friend Function RowTopOffset(idx As Integer) As Double
            If idx <= 0 Then Return 0.0
            Dim limit As Integer = Math.Min(idx, _core.Rows.Count)
            If _presentation <> ListPresentation.Details Then
                Return limit * EffectiveRowHeight()
            End If
            Dim m = CurrentMetrics()
            Dim baseH As Double = Math.Max(1.0, m.RowHeight)
            Dim cols = CurrentVisibleColumns()
            Dim total As Double = 0.0
            For i As Integer = 0 To limit - 1
                total += Math.Max(1.0, baseH * ListLayoutSnapshot.RowLinesFor(_core.Rows(i), cols))
            Next
            Return total
        End Function

        Friend Function TotalVisibleRowsHeight(maxRows As Integer, dpiY As Double) As Double
            If dpiY <= 0.0 Then dpiY = 1.0
            Dim visibleCount As Integer = Math.Min(_core.Rows.Count, Math.Max(0, maxRows))
            If visibleCount <= 0 Then Return 0.0
            If _presentation <> ListPresentation.Details Then
                Dim uniformH As Double = Math.Round(EffectiveRowHeight() * dpiY, MidpointRounding.AwayFromZero) / dpiY
                Return visibleCount * uniformH
            End If
            Dim m = CurrentMetrics()
            Dim baseH As Double = Math.Max(1.0, m.RowHeight)
            Dim cols = CurrentVisibleColumns()
            Dim total As Double = 0.0
            For i As Integer = 0 To visibleCount - 1
                Dim h As Double = Math.Max(1.0, baseH * ListLayoutSnapshot.RowLinesFor(_core.Rows(i), cols))
                total += Math.Round(h * dpiY, MidpointRounding.AwayFromZero) / dpiY
            Next
            Return total
        End Function

        Friend Function GetInnerControlForInternalUse() As KitListBox
            Return _listBox
        End Function

        Friend Sub SetHeaderElement(el As UIElement)
            If _headerHost IsNot Nothing Then
                _headerHost.Content = el
                _headerHost.Visibility = If(el Is Nothing, Visibility.Collapsed, Visibility.Visible)
            End If
        End Sub

        Friend Sub SetToolElement(el As UIElement)
            If _toolHost IsNot Nothing Then
                _toolHost.Content = el
                _toolHost.Visibility = If(el Is Nothing, Visibility.Collapsed, Visibility.Visible)
            End If
        End Sub

        Private _toolRowDetached As Boolean

        ''' <summary>Hands the tool row to the page header: the list no longer draws it. Nothing for a list that
        ''' needs no tool row.</summary>
        Friend Function DetachToolRow() As ListToolRow
            If _toolRow Is Nothing OrElse _toolRowDetached Then Return _toolRow
            _toolRowDetached = True
            If _toolHost IsNot Nothing Then
                _toolHost.Content = Nothing
                _toolHost.Visibility = Visibility.Collapsed
                _toolHost.UpdateLayout()
            End If
            _toolRow.UseInlineLook()
            Return _toolRow
        End Function

        Friend Sub SetFailedElement(el As UIElement)
            If _failedHost IsNot Nothing Then
                _failedHost.Content = el
                _failedHost.Visibility = If(el Is Nothing, Visibility.Collapsed, Visibility.Visible)
            End If
        End Sub

        Friend Sub SetStateOverlayElement(el As UIElement, hideList As Boolean)
            If _stateOverlay IsNot Nothing Then
                _stateOverlay.Content = el
                _stateOverlay.Visibility = If(el Is Nothing, Visibility.Collapsed, Visibility.Visible)
            End If
            If _listHost IsNot Nothing Then
                _listHost.Visibility = If(hideList, Visibility.Collapsed, Visibility.Visible)
            End If
        End Sub

        Friend Sub SetHeaderVisibility(visible As Boolean)
            If _headerHost IsNot Nothing Then
                _headerHost.Visibility = If(visible, Visibility.Visible, Visibility.Collapsed)
            End If
        End Sub

        ' --- Probe members (spec 04 4.0.8 E4-2; arrival rule: plain Friend until spec 05 defines IProbeList / IProbeStateTarget) ---
        Friend ReadOnly Property ProbeId As String
            Get
                Return _spec.Id
            End Get
        End Property

        Friend ReadOnly Property ProbePresentation As ListPresentation
            Get
                Return _presentation
            End Get
        End Property

        Friend ReadOnly Property ProbeSizing As ColumnSizing
            Get
                Return _spec.Sizing
            End Get
        End Property

        Friend ReadOnly Property ProbeFitsRows As Boolean
            Get
                Return _maxRows > 0
            End Get
        End Property

        Friend ReadOnly Property ProbeRowCount As Integer
            Get
                Return _core.LoadedCount
            End Get
        End Property

        Friend ReadOnly Property ProbeMaxRows As Integer
            Get
                Return _maxRows
            End Get
        End Property

        Friend ReadOnly Property ProbeRowHeight As Double
            Get
                Return EffectiveRowHeight()
            End Get
        End Property

        Friend ReadOnly Property ProbeHeaderHeight As Double
            Get
                Dim h As Double = 0.0
                If _headerHost IsNot Nothing AndAlso _headerHost.Visibility = Visibility.Visible Then
                    h += _headerHost.ActualHeight
                End If
                If _toolHost IsNot Nothing AndAlso _toolHost.Visibility = Visibility.Visible Then
                    h += _toolHost.ActualHeight
                End If
                If _failedHost IsNot Nothing AndAlso _failedHost.Visibility = Visibility.Visible Then
                    h += _failedHost.ActualHeight
                End If
                Return h
            End Get
        End Property

        Private _emptyStateHeight As Double

        Friend ReadOnly Property ProbeStateHeight As Double
            Get
                Return If(_core.State = ListLoadState.Empty AndAlso _spec.Empty IsNot Nothing, _emptyStateHeight, 0.0)
            End Get
        End Property

        Friend ReadOnly Property ProbeViewportWidth As Double
            Get
                Return EffectiveViewportWidth()
            End Get
        End Property

        Friend Function ApplyProbeState(state As String) As Boolean
            If String.IsNullOrEmpty(state) OrElse String.Equals(state, "default", StringComparison.OrdinalIgnoreCase) Then
                Return True
            End If
            If String.Equals(state, "selected", StringComparison.OrdinalIgnoreCase) Then
                Dim firstRow = _core.Rows.FirstOrDefault(Function(r) Not r.IsGroup)
                If firstRow IsNot Nothing Then
                    _selection.SelectSingle(firstRow.Key)
                    SyncListBoxSelectionFromModel()
                End If
                Return True
            End If
            If state.StartsWith("rows:", StringComparison.OrdinalIgnoreCase) Then
                Dim n As Integer
                If Integer.TryParse(state.Substring("rows:".Length), NumberStyles.Integer, CultureInfo.InvariantCulture, n) AndAlso n > 0 Then
                    _core.RepeatRowsForProbe(n)
                    Return True
                End If
                Return False
            End If
            If String.Equals(state, "empty", StringComparison.OrdinalIgnoreCase) Then
                _core.ForceState(ListLoadState.Empty)
                Return True
            End If
            If String.Equals(state, "loading", StringComparison.OrdinalIgnoreCase) Then
                _core.ForceState(ListLoadState.Loading)
                Return True
            End If
            If String.Equals(state, "failed", StringComparison.OrdinalIgnoreCase) Then
                _core.ForceState(ListLoadState.Failed)
                Return True
            End If
            If String.Equals(state, "compact", StringComparison.OrdinalIgnoreCase) Then
                _store.SetPresentation(ListPresentation.Compact)
                Return True
            End If
            If String.Equals(state, "tiles", StringComparison.OrdinalIgnoreCase) Then
                _store.SetPresentation(ListPresentation.Tiles)
                Return True
            End If
            If String.Equals(state, "columns:wide", StringComparison.OrdinalIgnoreCase) AndAlso _spec.Sizing = ColumnSizing.User Then
                For Each col As ColumnInfo In CurrentVisibleColumns()
                    _store.SetWidth(col.Id, Math.Max(col.MinWidth * 2.0, 260.0))
                Next
                Return True
            End If
            If OnProbeStateHook IsNot Nothing Then
                Return OnProbeStateHook.Invoke(state)
            End If
            Return False
        End Function

        Friend Property OnProbeStateHook As Func(Of String, Boolean)

        Public Overrides Sub OnApplyTemplate()
            MyBase.OnApplyTemplate()
            _failedHost = TryCast(GetTemplateChild("PART_FailedHost"), ContentControl)
            _toolHost = TryCast(GetTemplateChild("PART_ToolHost"), ContentControl)
            _headerHost = TryCast(GetTemplateChild("PART_HeaderHost"), ContentControl)
            _listHost = TryCast(GetTemplateChild("PART_ListHost"), ContentControl)
            _stateOverlay = TryCast(GetTemplateChild("PART_StateOverlay"), ContentControl)

            If _listHost IsNot Nothing Then
                _listHost.Content = _listBox
            End If
            If _headerHost IsNot Nothing Then
                _headerHost.Content = _header
                _headerHost.Visibility = Visibility.Visible
            End If
            If _toolHost IsNot Nothing Then
                If _toolRow IsNot Nothing AndAlso Not _toolRowDetached Then
                    _toolHost.Content = _toolRow
                    _toolHost.Visibility = Visibility.Visible
                Else
                    _toolHost.Content = Nothing
                    _toolHost.Visibility = Visibility.Collapsed
                End If
            End If
            If _presentation <> ListPresentation.Details Then
                _listBox.ApplyPresentation(_presentation, CurrentMetrics().Factor, EffectiveRowHeight())
                SetHeaderVisibility(False)
            End If
            ApplyFrameStyle()
            OnTemplateReadyHook?.Invoke()
            RedistributeColumns()
            UpdateStateVisuals()
            OnStateVisualChanged?.Invoke()
        End Sub

        Friend Property OnTemplateReadyHook As Action

        Protected Overrides Function MeasureOverride(constraint As Size) As Size
            UpdateMetricsIntoLayout()
            If _core.State = ListLoadState.Empty AndAlso _spec.Empty IsNot Nothing Then
                Dim measured = MyBase.MeasureOverride(New Size(constraint.Width, Double.PositiveInfinity))
                _emptyStateHeight = measured.Height
                Dim h As Double = If(Double.IsInfinity(constraint.Height), measured.Height, Math.Min(constraint.Height, measured.Height))
                Return New Size(measured.Width, h)
            End If
            If _maxRows > 0 AndAlso _core.State <> ListLoadState.Empty Then
                Dim m = CurrentMetrics()
                Dim dpiY As Double = VisualTreeHelper.GetDpi(Me).DpiScaleY
                If dpiY <= 0.0 Then dpiY = 1.0
                Dim roundedBorder As Double = Math.Round(m.Border * dpiY, MidpointRounding.AwayFromZero) / dpiY
                Dim borderV As Double = If(_frameless, 0.0, 2.0 * roundedBorder)
                Dim headerH As Double = 0.0
                If _headerHost IsNot Nothing AndAlso _headerHost.Visibility = Visibility.Visible Then
                    _headerHost.Measure(New Size(constraint.Width, Double.PositiveInfinity))
                    Dim roundedHeader As Double = Math.Round(m.ListHeaderHeight * dpiY, MidpointRounding.AwayFromZero) / dpiY
                    headerH = Math.Max(_headerHost.DesiredSize.Height, roundedHeader)
                End If
                Dim toolH As Double = 0.0
                If _toolHost IsNot Nothing AndAlso _toolHost.Visibility = Visibility.Visible Then
                    _toolHost.Measure(New Size(constraint.Width, Double.PositiveInfinity))
                    toolH = _toolHost.DesiredSize.Height
                End If
                Dim failedH As Double = 0.0
                If _failedHost IsNot Nothing AndAlso _failedHost.Visibility = Visibility.Visible Then
                    _failedHost.Measure(New Size(constraint.Width, Double.PositiveInfinity))
                    failedH = _failedHost.DesiredSize.Height
                End If
                Dim rowsH As Double = TotalVisibleRowsHeight(_maxRows, dpiY)
                Dim targetH As Double = Math.Ceiling((failedH + toolH + headerH + rowsH + borderV) * dpiY) / dpiY
                Dim boundedH As Double = If(Double.IsInfinity(constraint.Height), targetH, Math.Min(constraint.Height, targetH))
                Dim measured = MyBase.MeasureOverride(New Size(constraint.Width, boundedH))
                Return New Size(measured.Width, Math.Min(measured.Height, boundedH))
            End If
            Return MyBase.MeasureOverride(constraint)
        End Function

        Protected Overrides Function ArrangeOverride(arrangeBounds As Size) As Size
            Dim result = MyBase.ArrangeOverride(arrangeBounds)
            RedistributeColumns(result.Width, onlyIfChanged:=True)
            Return result
        End Function

        Protected Overrides Function OnCreateAutomationPeer() As AutomationPeer
            Return New KitListAutomationPeer(Me)
        End Function

        Private Sub OnKitListLoaded(sender As Object, e As RoutedEventArgs)
            EnsureScrollViewer()
            RedistributeColumns(onlyIfChanged:=True)
            If _maxRows > 0 Then InvalidateMeasure()
            If Not String.IsNullOrEmpty(_pendingScrollKey) Then
                Dim k = _pendingScrollKey
                _pendingScrollKey = Nothing
                ScrollTo(k)
            End If
        End Sub

        Private Sub OnListBoxSizeChanged(sender As Object, e As SizeChangedEventArgs)
            EnsureScrollViewer()
            RedistributeColumns(onlyIfChanged:=True)
        End Sub

        Private Sub EnsureScrollViewer()
            If _scrollViewer Is Nothing Then
                _scrollViewer = _listBox.FindScrollViewer()
                If _scrollViewer IsNot Nothing Then
                    AddHandler _scrollViewer.ScrollChanged, AddressOf OnScrollViewerScrollChanged
                End If
            End If
        End Sub

        Private Sub OnScrollViewerScrollChanged(sender As Object, e As ScrollChangedEventArgs)
            If Math.Abs(e.ViewportWidthChange) > 0.5 Then
                RedistributeColumns(onlyIfChanged:=True)
            End If
        End Sub

        Private Sub ApplyFrameStyle()
            Dim border = TryCast(GetTemplateChild("PART_Frame"), Border)
            If border Is Nothing Then Return
            If _frameless Then
                border.BorderThickness = New Thickness(0)
            Else
                border.SetResourceReference(Border.BorderThicknessProperty, "Metric.BorderThickness")
            End If
        End Sub

        Private Sub UpdateMetricsIntoLayout()
            Dim m = CurrentMetrics()
            _layout.BaseRowHeight = Math.Max(1.0, m.RowHeight)
            _layout.VisibleColumns = CurrentVisibleColumns()
            _layout.RowHeight = EffectiveRowHeight()
            _layout.CheckColumnWidth = m.StateColumnWidth
            _layout.CellPadX = m.ToolbarPadX
            _layout.GlyphSide = m.Glyph
            _layout.IsActiveList = _isActive
        End Sub

        ''' <summary>Shares the viewport between the visible columns and redraws header and rows. A call that comes
        ''' from the layout pass passes onlyIfChanged: redrawing an unchanged list invalidates its measure and the
        ''' next arrange would redraw it again, for ever (FMSWIN-1162).</summary>
        Friend Sub RedistributeColumns(Optional explicitWidth As Double = Double.NaN, Optional onlyIfChanged As Boolean = False)
            UpdateMetricsIntoLayout()
            Dim cols = CurrentVisibleColumns()
            Dim vpWidth As Double
            If Not Double.IsNaN(explicitWidth) AndAlso explicitWidth > 0 Then
                EnsureScrollViewer()
                If _scrollViewer IsNot Nothing AndAlso _scrollViewer.ViewportWidth > 0 Then
                    vpWidth = _scrollViewer.ViewportWidth
                Else
                    Dim borderW As Double = If(_frameless, 0.0, 2.0 * CurrentMetrics().Border)
                    vpWidth = Math.Max(0.0, explicitWidth - borderW)
                End If
            Else
                vpWidth = EffectiveViewportWidth()
            End If
            If vpWidth <= 0 Then Return

            Dim available As Double = Math.Max(0.0, vpWidth - If(_source.HasCheckColumn, _layout.CheckColumnWidth, 0.0))
            Dim factor As Double = Math.Max(0.5, CurrentMetrics().Factor)
            Dim requests(cols.Count - 1) As ColumnRequest
            Dim userSizing As Boolean = (_spec.Sizing = ColumnSizing.User)
            For i As Integer = 0 To cols.Count - 1
                Dim c = cols(i)
                Dim userW As Double = 0.0
                If userSizing AndAlso _userWidths IsNot Nothing AndAlso _userWidths.TryGetValue(c.Id, userW) Then
                    userW *= factor
                End If
                ' FMSWIN-0722: a column never gets narrower than its heading (APP-BEHAVIOUR rule 2), and a width
                ' the user stored before that floor existed is raised to it.
                Dim minW As Double = HeaderMinPixels(c, factor)
                If userW > 0 Then userW = Math.Max(userW, minW)
                Dim contentW As Double = Math.Max(minW, EstimateContentWidth(c, factor))
                requests(i) = New ColumnRequest With {
                    .Id = c.Id,
                    .MinWidth = minW,
                    .MaxWidth = c.MaxWidth * factor,
                    .Weight = c.Weight,
                    .ContentWidth = contentW,
                    .Priority = c.Priority,
                    .Required = c.Required,
                    .UserWidth = userW
                }
            Next

            Dim distributed = ColumnDistributor.Distribute(requests, available, userSizing)
            ' Column edges go on whole device pixels, counted from the first: layout rounding would otherwise take
            ' half a pixel up in one column after another. Computed lists round the final edge up so a fractional
            ' viewport does not leave a trailing band; the viewport clips the subpixel overrun.
            Dim pixelsPerUnit As Double = VisualTreeHelper.GetDpi(Me).DpiScaleX
            Dim edge As Double = 0.0
            Dim edgePixel As Double = 0.0
            Dim finalVisibleIndex As Integer = -1
            For i As Integer = 0 To distributed.Length - 1
                If Not distributed(i).Left Then finalVisibleIndex = i
            Next
            For i As Integer = 0 To distributed.Length - 1
                If distributed(i).Left Then Continue For
                edge += distributed(i).Width
                Dim edgeInPixels As Double = edge * pixelsPerUnit
                Dim nextPixel As Double = If(Not userSizing AndAlso i = finalVisibleIndex,
                                              Math.Ceiling(edgeInPixels - 0.001),
                                              Math.Floor(edgeInPixels + 0.001))
                distributed(i).Width = (nextPixel - edgePixel) / pixelsPerUnit
                edgePixel = nextPixel
            Next
            Dim applied = LayoutSignature(cols, distributed, pixelsPerUnit)
            Dim redraw As Boolean = Not onlyIfChanged OrElse Not String.Equals(applied, _appliedLayout, StringComparison.Ordinal)
            _appliedLayout = applied
            _columnWidths = distributed
            _layout.VisibleColumns = cols
            _layout.Widths = distributed
            If redraw Then _listBox.LayoutRevision += 1
            _listBox.RefreshContainerStates()

            If userSizing Then
                Dim sumW As Double = If(_source.HasCheckColumn, _layout.CheckColumnWidth, 0.0) +
                    distributed.Where(Function(d) Not d.Left).Sum(Function(d) d.Width)
                ScrollViewer.SetHorizontalScrollBarVisibility(_listBox,
                    If(sumW > vpWidth + 1.0, ScrollBarVisibility.Auto, ScrollBarVisibility.Disabled))
            Else
                ScrollViewer.SetHorizontalScrollBarVisibility(_listBox, ScrollBarVisibility.Disabled)
            End If

            If redraw Then
                _header.UpdateColumns(cols, distributed)
                OnHeaderWidthChanged?.Invoke(cols, distributed)
            End If
        End Sub

        ''' <summary>Everything the header cells and the row presenters are built from, apart from the rows.</summary>
        Private Function LayoutSignature(cols As IReadOnlyList(Of ColumnInfo), widths As ColumnResult(),
                                         pixelsPerUnit As Double) As String
            Dim m = CurrentMetrics()
            Dim s As New System.Text.StringBuilder()
            For Each part As Object In New Object() {
                    pixelsPerUnit, m.Factor, m.Border, m.ListHeaderHeight, m.ToolbarGap,
                    _layout.RowHeight, _layout.BaseRowHeight, _layout.CheckColumnWidth, _layout.CellPadX,
                    _layout.GlyphSide, _layout.IsActiveList, _layout.Presentation, FlowDirection,
                    _store.State.SortColumn, _store.State.SortDescending}
                s.Append(part).Append(ChrW(31))
            Next
            For i As Integer = 0 To Math.Min(cols.Count, widths.Length) - 1
                Dim c = cols(i)
                For Each part As Object In New Object() {c.Id, c.Header, c.Align, c.Trim, c.MaxLines, c.HasSecondary,
                                                         widths(i).Left, widths(i).Width}
                    s.Append(part).Append(ChrW(31))
                Next
            Next
            Return s.ToString()
        End Function

        ''' <summary>Smallest width of a column that shows its whole heading: the declared minimum, or the measured
        ''' heading text plus the cell padding, the sort glyph and the divider, whichever is wider.</summary>
        Friend Function HeaderMinPixels(c As ColumnInfo, factor As Double) As Double
            Dim declared As Double = c.MinWidth * factor
            Dim header As String = If(c.Header, "")
            If header.Length = 0 Then Return declared
            Dim m = CurrentMetrics()
            Dim typeface As New Typeface(FontFamily, FontStyle, FontWeight, FontStretch)
            Dim dpi As Double = VisualTreeHelper.GetDpi(Me).PixelsPerDip
            Dim text As New FormattedText(header, CultureInfo.CurrentUICulture, FlowDirection,
                                          typeface, FontSize, Foreground, dpi)
            Dim glyph As New FormattedText(ChrW(&H25B4), CultureInfo.CurrentUICulture, FlowDirection,
                                           typeface, FontSize, Foreground, dpi)
            Dim chrome As Double = 2.0 * m.ToolbarPadX + m.ToolbarGap + glyph.WidthIncludingTrailingWhitespace +
                                   Math.Max(m.Border, 4.0) + 2.0
            Return Math.Max(declared, Math.Ceiling(text.WidthIncludingTrailingWhitespace + chrome))
        End Function

        Private Function EstimateContentWidth(c As ColumnInfo, factor As Double) As Double
            Dim chars As Integer = If(c.Header, "").Length
            Dim limit As Integer = Math.Min(_core.Rows.Count, 40)
            For i As Integer = 0 To limit - 1
                Dim r = _core.Rows(i)
                If r.IsGroup Then Continue For
                Dim cell = r.Cell(c.Id)
                If cell IsNot Nothing AndAlso cell.Text IsNot Nothing Then
                    If cell.Text.Length > chars Then chars = cell.Text.Length
                End If
            Next
            Return Math.Max(c.MinWidth * factor, (chars * 7.2 + 16.0) * factor)
        End Function

        Private Function CurrentVisibleColumns() As IReadOnlyList(Of ColumnInfo)
            Dim byId = _source.Columns.ToDictionary(Function(c) c.Id, StringComparer.Ordinal)
            Dim result As New List(Of ColumnInfo)(_visibleColumnIds.Count)
            For Each id As String In _visibleColumnIds
                Dim c As ColumnInfo = Nothing
                If byId.TryGetValue(id, c) Then result.Add(c)
            Next
            If result.Count = 0 AndAlso _source.Columns.Count > 0 Then
                result.Add(_source.Columns(0))
            End If
            Return result
        End Function

        Private Function CurrentMetrics() As KitMetrics
            Return If(_host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0))
        End Function

        Private Sub OnCoreRowsChanging(sender As Object, e As EventArgs)
            _previousCursorIndex = _selection.CursorIndex()
            EnsureScrollViewer()
            If _scrollViewer IsNot Nothing AndAlso _core.Rows.Count > 0 Then
                Dim vOff As Double = _scrollViewer.VerticalOffset
                If _presentation <> ListPresentation.Details Then
                    Dim rh As Double = EffectiveRowHeight()
                    Dim idx As Integer = Math.Max(0, Math.Min(_core.Rows.Count - 1, CInt(Math.Floor(vOff / rh))))
                    _anchorKey = _core.Rows(idx).Key
                    _anchorDelta = vOff - (idx * rh)
                    _anchorIndex = idx
                Else
                    Dim m = CurrentMetrics()
                    Dim baseH As Double = Math.Max(1.0, m.RowHeight)
                    Dim cols = CurrentVisibleColumns()
                    Dim y As Double = 0.0
                    Dim idx As Integer = _core.Rows.Count - 1
                    Dim rowTop As Double = 0.0
                    For i As Integer = 0 To _core.Rows.Count - 1
                        Dim h As Double = Math.Max(1.0, baseH * ListLayoutSnapshot.RowLinesFor(_core.Rows(i), cols))
                        If y + h > vOff Then
                            idx = i
                            rowTop = y
                            Exit For
                        End If
                        rowTop = y
                        y += h
                    Next
                    _anchorKey = _core.Rows(idx).Key
                    _anchorDelta = vOff - rowTop
                    _anchorIndex = idx
                End If
            Else
                _anchorKey = Nothing
                _anchorDelta = 0.0
                _anchorIndex = 0
            End If
        End Sub

        Private Sub OnCoreRowsChanged(sender As Object, e As EventArgs)
            _selection.SyncAfterRowsChanged(_previousCursorIndex)
            SyncListBoxSelectionFromModel()

            If _anchorKey IsNot Nothing AndAlso _scrollViewer IsNot Nothing AndAlso _core.Rows.Count > 0 Then
                Dim newIdx As Integer = IndexOfRowKey(_anchorKey)
                If newIdx < 0 Then newIdx = Math.Max(0, Math.Min(_anchorIndex, _core.Rows.Count - 1))
                Dim nextOffset As Double = Math.Max(0.0, RowTopOffset(newIdx) + _anchorDelta)
                _scrollViewer.ScrollToVerticalOffset(nextOffset)
            End If

            If _maxRows > 0 Then InvalidateMeasure()
            RedistributeColumns()
            OnCommandBarRefreshHook?.Invoke()
        End Sub

        Private Sub OnCoreStateChanged(sender As Object, e As EventArgs)
            If _core.State <> ListLoadState.Loading Then
                _loadingTimer.Stop()
                _loadingTextShown = False
            ElseIf _core.WasStateForced Then
                _loadingTimer.Stop()
                _loadingTextShown = True
            End If
            UpdateStateVisuals()
            InvalidateMeasure()
            OnStateVisualChanged?.Invoke()
        End Sub

        Private Sub OnLoadingTimerTick(sender As Object, e As EventArgs)
            _loadingTimer.Stop()
            If _core.State = ListLoadState.Loading Then
                _loadingTextShown = True
                UpdateStateVisuals()
            End If
        End Sub

        Private Sub UpdateStateVisuals()
            If _listHost Is Nothing OrElse _stateOverlay Is Nothing Then Return
            Dim m = CurrentMetrics()
            Dim strings = _host?.Strings

            Select Case _core.State
                Case ListLoadState.Loading
                    SetFailedElement(Nothing)
                    _failedStrip = Nothing
                    SetHeaderVisibility(True)
                    ClearLoadingProgressBar()
                    If _loadingTextShown Then
                        Dim bar As ProgressBar = Nothing
                        Dim tb As TextBlock = Nothing
                        Dim loadingEl = BuildLoadingPlaceholder(If(strings?.Loading, "Loading.."), m, bar, tb)
                        _loadingProgressBar = bar
                        _stateMessageText = tb
                        SetStateOverlayElement(loadingEl, hideList:=False)
                    Else
                        _stateMessageText = Nothing
                        SetStateOverlayElement(Nothing, hideList:=False)
                    End If

                Case ListLoadState.Ready
                    SetFailedElement(Nothing)
                    _failedStrip = Nothing
                    ClearLoadingProgressBar()
                    _stateMessageText = Nothing
                    SetHeaderVisibility(True)
                    SetStateOverlayElement(Nothing, hideList:=False)

                Case ListLoadState.Empty
                    SetFailedElement(Nothing)
                    _failedStrip = Nothing
                    ClearLoadingProgressBar()
                    _stateMessageText = Nothing
                    If _spec.Empty IsNot Nothing Then
                        SetHeaderVisibility(False)
                        If _emptyControl Is Nothing Then
                            _emptyControl = New KitEmptyState With {
                                .HostOverride = _host,
                                .Context = AddressOf Context
                            }
                            _emptyControl.Attach(_runner)
                        End If
                        _emptyControl.State = _spec.Empty.Invoke()
                        SetStateOverlayElement(_emptyControl, hideList:=True)
                    Else
                        SetHeaderVisibility(True)
                        SetStateOverlayElement(Nothing, hideList:=False)
                    End If

                Case ListLoadState.NoMatch
                    SetFailedElement(Nothing)
                    _failedStrip = Nothing
                    ClearLoadingProgressBar()
                    SetHeaderVisibility(True)
                    _stateMessageText = BuildMutedPlaceholder(If(strings?.NothingFound, "Nothing found"), m)
                    SetStateOverlayElement(_stateMessageText, hideList:=True)

                Case ListLoadState.Failed
                    SetHeaderVisibility(True)
                    ClearLoadingProgressBar()
                    _stateMessageText = Nothing
                    SetStateOverlayElement(Nothing, hideList:=False)
                    Dim retry As New KitCommand("list-retry", If(strings?.Retry, "Retry"),
                                                Function(ctx) RefreshAsync())
                    _failedStrip = New KitStateStrip With {
                        .State = Availability.Broken(If(strings?.LoadFailed, "Failed to load."), retry),
                        .CommandContext = AddressOf Context,
                        .HostOverride = _host
                    }
                    SetFailedElement(_failedStrip)
            End Select
        End Sub

        Private Sub ClearLoadingProgressBar()
            If _loadingProgressBar IsNot Nothing Then
                _loadingProgressBar.IsIndeterminate = False
                _loadingProgressBar = Nothing
            End If
        End Sub

        Private Shared Function BuildLoadingPlaceholder(text As String, m As KitMetrics,
                                                        ByRef outBar As ProgressBar,
                                                        ByRef outText As TextBlock) As Grid
            Dim bar As New ProgressBar With {
                .Width = m.ProgressWidth,
                .Height = m.ProgressHeight,
                .IsIndeterminate = True,
                .Focusable = False,
                .IsTabStop = False,
                .VerticalAlignment = VerticalAlignment.Center,
                .Margin = New Thickness(0, 0, m.Gap, 0)
            }
            bar.SetResourceReference(FrameworkElement.StyleProperty, "Kit.ProgressTrack")
            bar.SetResourceReference(FrameworkElement.WidthProperty, "Metric.ProgressWidth")
            bar.SetResourceReference(FrameworkElement.HeightProperty, "Metric.ProgressHeight")
            AutomationProperties.SetName(bar, text)

            Dim tb As New TextBlock With {
                .Text = text,
                .VerticalAlignment = VerticalAlignment.Center,
                .TextWrapping = TextWrapping.Wrap
            }
            tb.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
            AutomationProperties.SetName(tb, text)

            Dim grid As New Grid With {
                .MinHeight = m.PlaceholderHeight,
                .VerticalAlignment = VerticalAlignment.Center,
                .Margin = New Thickness(m.Gutter, m.GroupGap, m.Gutter, m.GroupGap)
            }
            grid.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})
            grid.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1.0, GridUnitType.Star)})
            Grid.SetColumn(bar, 0)
            Grid.SetColumn(tb, 1)
            grid.Children.Add(bar)
            grid.Children.Add(tb)

            outBar = bar
            outText = tb
            Return grid
        End Function

        Private Shared Function BuildMutedPlaceholder(text As String, m As KitMetrics) As TextBlock
            Dim tb As New TextBlock With {
                .Text = text,
                .MinHeight = m.PlaceholderHeight,
                .VerticalAlignment = VerticalAlignment.Center,
                .Padding = New Thickness(m.Gutter, m.GroupGap, m.Gutter, m.GroupGap),
                .TextWrapping = TextWrapping.Wrap
            }
            tb.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
            AutomationProperties.SetName(tb, text)
            Return tb
        End Function

        Private Sub OnStoreChanged(sender As Object, e As EventArgs)
            Dim nextVisible = _store.VisibleColumns().ToList()
            Dim nextSortCol = _store.State.SortColumn
            Dim nextSortDesc = _store.State.SortDescending
            Dim sortChanged As Boolean = Not String.Equals(_core.Query.SortColumn, nextSortCol, StringComparison.Ordinal) OrElse
                                         _core.Query.SortDescending <> nextSortDesc

            Dim facetsChanged As Boolean = False
            Dim storedFacets = If(_store.State.Facets, New Dictionary(Of String, String)(StringComparer.Ordinal))
            Dim currentFacets = If(_core.Query.Facets, New Dictionary(Of String, String)(StringComparer.Ordinal))
            If storedFacets.Count <> currentFacets.Count Then
                facetsChanged = True
            Else
                For Each kv As KeyValuePair(Of String, String) In storedFacets
                    Dim cur As String = Nothing
                    If Not currentFacets.TryGetValue(kv.Key, cur) OrElse Not String.Equals(cur, kv.Value, StringComparison.Ordinal) Then
                        facetsChanged = True
                        Exit For
                    End If
                Next
            End If

            _visibleColumnIds = nextVisible
            _userWidths = _store.State.Widths
            Dim prevPresentation = _presentation
            _presentation = _store.CurrentPresentation()

            _core.Query.SortColumn = nextSortCol
            _core.Query.SortDescending = nextSortDesc
            If facetsChanged Then
                _core.Query.Facets = New Dictionary(Of String, String)(storedFacets, StringComparer.Ordinal)
            End If

            If sortChanged OrElse facetsChanged Then
                _core.Reproject()
            End If
            If prevPresentation <> _presentation Then
                _listBox.ApplyPresentation(_presentation, CurrentMetrics().Factor, EffectiveRowHeight())
                SetHeaderVisibility(_presentation = ListPresentation.Details AndAlso _core.State <> ListLoadState.Empty)
            End If
            _toolRow?.SyncFromStore()
            RedistributeColumns()
            If _maxRows > 0 Then InvalidateMeasure()
            OnPresentationChangedHook?.Invoke(_presentation)
        End Sub

        Private Sub OnContainerPrepared(row As KitRow)
            If row Is Nothing OrElse row.IsGroup Then Return
            For Each col As ColumnInfo In CurrentVisibleColumns()
                If col.HasLazyText Then
                    _lazyValues.Request(row, col.Id)
                End If
            Next
        End Sub

        Private Sub OnContainerCleared(row As KitRow)
            If row IsNot Nothing Then _lazyValues.Release(row)
        End Sub

        Friend Property OnPresentationChangedHook As Action(Of ListPresentation)

        Private Sub OnToolRowFilterApplied(text As String)
            If String.Equals(_core.Query.FilterText, If(text, ""), StringComparison.Ordinal) Then Return
            _core.Query.FilterText = If(text, "")
            _core.Reproject()
        End Sub

        Private Sub OnToolRowFilterCleared()
            _listBox.Focus()
        End Sub

        Private Sub OnToolRowFacetSelected(facetId As String, choiceId As String)
            ' Store.SetFacet already triggered OnStoreChanged which reprojects.
        End Sub

        Private Sub OnToolRowPresentationSelected(value As ListPresentation)
            ' Store.SetPresentation already triggered OnStoreChanged.
        End Sub

        Private Sub OnSelectionChanged(sender As Object, e As EventArgs)
            SyncListBoxSelectionFromModel()
            OnCommandBarRefreshHook?.Invoke()
        End Sub

        Private Sub OnSelectionCursorChanged(sender As Object, e As EventArgs)
            RaiseEvent CursorChanged(Me, EventArgs.Empty)
        End Sub

        Private Sub SyncListBoxSelectionFromModel()
            If _syncingSelection Then Return
            _syncingSelection = True
            Try
                Dim selectedKeys = New HashSet(Of String)(_selection.Keys, StringComparer.Ordinal)
                If _spec.MultiSelect Then
                    Dim toRemove As New List(Of Object)()
                    For Each obj As Object In _listBox.SelectedItems
                        Dim r = TryCast(obj, KitRow)
                        If r Is Nothing OrElse r.IsGroup OrElse Not selectedKeys.Contains(r.Key) Then
                            toRemove.Add(obj)
                        End If
                    Next
                    For Each obj As Object In toRemove
                        _listBox.SelectedItems.Remove(obj)
                    Next
                    Dim already As New HashSet(Of String)(StringComparer.Ordinal)
                    For Each obj As Object In _listBox.SelectedItems
                        Dim r = TryCast(obj, KitRow)
                        If r IsNot Nothing Then already.Add(r.Key)
                    Next
                    For Each r As KitRow In _core.Rows
                        If Not r.IsGroup AndAlso selectedKeys.Contains(r.Key) AndAlso Not already.Contains(r.Key) Then
                            _listBox.SelectedItems.Add(r)
                        End If
                    Next
                Else
                    Dim onlyKey = _selection.Keys.FirstOrDefault()
                    Dim found As KitRow = If(onlyKey IsNot Nothing, FindRow(onlyKey), Nothing)
                    If Not Object.ReferenceEquals(_listBox.SelectedItem, found) Then
                        _listBox.SelectedItem = found
                    End If
                End If
            Finally
                _syncingSelection = False
            End Try
        End Sub

        Private Sub OnListBoxSelectionChanged(sender As Object, e As SelectionChangedEventArgs)
            If _syncingSelection Then Return
            Dim selectedKeys As New List(Of String)()
            For Each obj As Object In _listBox.SelectedItems
                Dim r = TryCast(obj, KitRow)
                If r IsNot Nothing AndAlso Not r.IsGroup Then
                    selectedKeys.Add(r.Key)
                End If
            Next
            Dim cursor As String = Nothing
            If e.AddedItems IsNot Nothing AndAlso e.AddedItems.Count > 0 Then
                Dim addedRow = TryCast(e.AddedItems(e.AddedItems.Count - 1), KitRow)
                If addedRow IsNot Nothing Then cursor = addedRow.Key
            End If
            If cursor Is Nothing Then
                Dim curRow = TryCast(_listBox.SelectedItem, KitRow)
                If curRow IsNot Nothing Then cursor = curRow.Key
            End If
            If cursor Is Nothing Then cursor = _selection.CursorKey

            _syncingSelection = True
            Try
                _selection.ApplyFromControl(selectedKeys, cursor)
            Finally
                _syncingSelection = False
            End Try
        End Sub

        Private Sub OnListBoxFocusChanged(sender As Object, e As KeyboardFocusChangedEventArgs)
            Dim focused As Boolean = _listBox.IsKeyboardFocusWithin
            If focused Then
                Dim win = Window.GetWindow(Me)
                If win IsNot Nothing Then
                    ActiveList.Of(win)?.SetCurrent(Me)
                End If
                If Not _isActive Then
                    _isActive = True
                    RaiseEvent Activated(Me, EventArgs.Empty)
                End If
            End If
            _listBox.IsListFocusedVisual = focused OrElse _isActive
            _listBox.RefreshContainerStates()
        End Sub

        Private Async Sub OnListBoxPreviewKeyDown(sender As Object, e As KeyEventArgs)
            If e.Handled Then Return
            If _cellEditHost.IsEditing Then Return
            Dim mods = Keyboard.Modifiers
            Dim k = If(e.Key = Key.System, e.SystemKey, e.Key)

            ' Let cell editor hook intercept keys first when editing.
            If OnKeyDownHook IsNot Nothing AndAlso OnKeyDownHook.Invoke(e) Then Return

            If k = Key.A AndAlso mods = ModifierKeys.Control AndAlso _spec.MultiSelect Then
                e.Handled = True
                _selection.SelectAll()
                Return
            End If

            If k = Key.F5 AndAlso mods = ModifierKeys.None Then
                e.Handled = True
                Await RefreshAsync()
                Return
            End If

            If (k = Key.Apps) OrElse (k = Key.F10 AndAlso mods = ModifierKeys.Shift) Then
                e.Handled = True
                OpenRowMenu()
                Return
            End If

            ' Group expand/collapse with Left/Right
            Dim cursorRow = FindRow(_selection.CursorKey)
            If cursorRow IsNot Nothing AndAlso cursorRow.IsGroup Then
                If k = Key.Left AndAlso Not cursorRow.IsCollapsed Then
                    e.Handled = True
                    OnToggleGroupExpand(cursorRow)
                    Return
                ElseIf k = Key.Right AndAlso cursorRow.IsCollapsed Then
                    e.Handled = True
                    OnToggleGroupExpand(cursorRow)
                    Return
                End If
            End If

            If k = Key.Space AndAlso mods = ModifierKeys.None Then
                If _spec.MarkMode Then
                    e.Handled = True
                    ToggleMarkAndAdvance()
                    Return
                ElseIf _source.HasCheckColumn Then
                    e.Handled = True
                    ToggleCheckForSelection()
                    Return
                End If
            End If

            If k = Key.Insert AndAlso mods = ModifierKeys.None AndAlso _spec.MarkMode Then
                e.Handled = True
                ToggleMarkAndAdvance()
                Return
            End If

            If k = Key.F2 AndAlso mods = ModifierKeys.None Then
                If TryBeginEditOnCursor(CellEditKind.Text, CellEditKind.Choice) Then
                    e.Handled = True
                    Return
                End If
            End If

            If k = Key.Enter AndAlso mods = ModifierKeys.None Then
                If TryBeginEditOnCursor(CellEditKind.Shortcut, CellEditKind.Choice) Then
                    e.Handled = True
                    Return
                End If
                e.Handled = True
                Await RunDefaultCommandAsync()
                Return
            End If

            ' Navigation keys
            If k = Key.Up OrElse k = Key.Down OrElse k = Key.Home OrElse k = Key.End OrElse
               k = Key.PageUp OrElse k = Key.PageDown Then
                HandleNavigationKey(k, mods)
                e.Handled = True
                Return
            End If

            ' Declared command shortcut
            If _spec.Commands IsNot Nothing AndAlso _spec.Commands.Length > 0 Then
                Dim cmd = CommandLayout.ByShortcut(_spec.Commands, k, mods)
                If cmd IsNot Nothing Then
                    e.Handled = True
                    Await _runner.RunAsync(cmd, Context())
                    Return
                End If
            End If
        End Sub

        Friend Property OnKeyDownHook As Func(Of KeyEventArgs, Boolean)

        Private Function PageTargetIndex(curIdx As Integer, direction As Integer, vpH As Double) As Integer
            If _core.Rows.Count = 0 Then Return 0
            If _presentation <> ListPresentation.Details Then
                Dim rh As Double = EffectiveRowHeight()
                Dim pageStep As Integer = Math.Max(1, CInt(Math.Floor(Math.Max(rh, vpH) / rh)))
                Return Math.Max(0, Math.Min(_core.Rows.Count - 1, curIdx + (direction * pageStep)))
            End If
            Dim m = CurrentMetrics()
            Dim baseH As Double = Math.Max(1.0, m.RowHeight)
            Dim cols = CurrentVisibleColumns()
            Dim target As Integer = curIdx
            Dim used As Double = 0.0
            Dim i As Integer = curIdx
            While True
                Dim nextIdx As Integer = i + direction
                If nextIdx < 0 OrElse nextIdx >= _core.Rows.Count Then Exit While
                Dim nextH As Double = Math.Max(1.0, baseH * ListLayoutSnapshot.RowLinesFor(_core.Rows(nextIdx), cols))
                If target <> curIdx AndAlso used + nextH > vpH Then Exit While
                used += nextH
                target = nextIdx
                i = nextIdx
            End While
            Return target
        End Function

        Private Sub HandleNavigationKey(k As Key, mods As ModifierKeys)
            If _core.Rows.Count = 0 Then Return
            Dim curIdx As Integer = _selection.CursorIndex()
            If curIdx < 0 Then curIdx = 0
            Dim targetIdx As Integer = curIdx
            Select Case k
                Case Key.Up : targetIdx = Math.Max(0, curIdx - 1)
                Case Key.Down : targetIdx = Math.Min(_core.Rows.Count - 1, curIdx + 1)
                Case Key.Home : targetIdx = 0
                Case Key.End : targetIdx = _core.Rows.Count - 1
                Case Key.PageUp : targetIdx = PageTargetIndex(curIdx, -1, EffectiveViewportHeight())
                Case Key.PageDown : targetIdx = PageTargetIndex(curIdx, 1, EffectiveViewportHeight())
            End Select

            Dim targetKey As String = _core.Rows(targetIdx).Key
            If (mods And ModifierKeys.Shift) <> 0 AndAlso _spec.MultiSelect Then
                _selection.ExtendRangeTo(targetKey, additive:=(mods And ModifierKeys.Control) <> 0)
            ElseIf (mods And ModifierKeys.Control) <> 0 AndAlso _spec.MultiSelect Then
                _selection.SetCursorOnly(targetKey)
            Else
                _selection.SelectSingle(targetKey)
            End If
            EnsureIndexInView(targetIdx)
        End Sub

        Private Function EffectiveViewportHeight() As Double
            EnsureScrollViewer()
            If _scrollViewer IsNot Nothing AndAlso _scrollViewer.ViewportHeight > 0 Then Return _scrollViewer.ViewportHeight
            Return If(_listBox.ActualHeight > 0, _listBox.ActualHeight, 200.0)
        End Function

        Private Sub EnsureIndexInView(idx As Integer)
            If idx < 0 OrElse idx >= _core.Rows.Count Then Return
            EnsureScrollViewer()
            If _scrollViewer Is Nothing Then
                _listBox.ScrollIntoView(_core.Rows(idx))
                Return
            End If
            If _presentation <> ListPresentation.Details Then
                Dim tilePanel As KitTilePanel = KitTilePanel.FindIn(_listBox)
                If tilePanel IsNot Nothing Then
                    tilePanel.ScrollIndexIntoView(idx, alignToStart:=False)
                    Return
                End If
            End If
            Dim top As Double = RowTopOffset(idx)
            Dim bottom As Double = top + RowHeightFor(_core.Rows(idx))
            Dim vTop As Double = _scrollViewer.VerticalOffset
            Dim vBottom As Double = vTop + _scrollViewer.ViewportHeight
            If top < vTop Then
                _scrollViewer.ScrollToVerticalOffset(top)
            ElseIf bottom > vBottom AndAlso _scrollViewer.ViewportHeight > 0 Then
                _scrollViewer.ScrollToVerticalOffset(Math.Max(0.0, bottom - _scrollViewer.ViewportHeight))
            End If
        End Sub

        Private Sub OnListBoxTextInput(sender As Object, e As TextCompositionEventArgs)
            If String.IsNullOrEmpty(e.Text) OrElse Char.IsControl(e.Text(0)) Then Return
            Dim nowTicks As Long = Environment.TickCount64
            If nowTicks - _lastTypeAheadTicks > 1000L Then
                _typeAhead = e.Text
            Else
                _typeAhead &= e.Text
            End If
            _lastTypeAheadTicks = nowTicks

            Dim startIdx As Integer = Math.Max(0, _selection.CursorIndex())
            Dim culture = If(_host?.UiCulture, CultureInfo.CurrentUICulture)
            For offset As Integer = 0 To _core.Rows.Count - 1
                Dim idx As Integer = (startIdx + offset) Mod _core.Rows.Count
                Dim row = _core.Rows(idx)
                If row.IsGroup Then Continue For
                Dim firstText = If(row.Cells.FirstOrDefault()?.Text, "")
                If firstText.StartsWith(_typeAhead, True, culture) Then
                    _selection.SelectSingle(row.Key)
                    EnsureIndexInView(idx)
                    e.Handled = True
                    Return
                End If
            Next
        End Sub

        Private Async Sub OnListBoxMouseDoubleClick(sender As Object, e As MouseButtonEventArgs)
            If _cellEditHost.IsEditing Then Return
            If OnDoubleClickHook IsNot Nothing AndAlso OnDoubleClickHook.Invoke(e) Then Return
            Dim row = FindRowFromVisual(TryCast(e.OriginalSource, DependencyObject))
            If row Is Nothing OrElse row.IsGroup Then Return
            If TryBeginEditOnRow(row, CellEditKind.Shortcut) Then
                e.Handled = True
                Return
            End If
            e.Handled = True
            Await RunDefaultCommandAsync()
        End Sub

        Private Function TryBeginEditOnCursor(ParamArray kinds As CellEditKind()) As Boolean
            Dim row = FindRow(_selection.CursorKey)
            If row Is Nothing AndAlso _selection.Keys.Count > 0 Then row = FindRow(_selection.Keys(0))
            Return TryBeginEditOnRow(row, kinds)
        End Function

        Private Function TryBeginEditOnRow(row As KitRow, ParamArray kinds As CellEditKind()) As Boolean
            If row Is Nothing OrElse row.IsGroup Then Return False
            For Each col As ColumnInfo In CurrentVisibleColumns()
                Dim ed = _source.EditorOf(col.Id)
                If ed IsNot Nothing AndAlso kinds.Contains(ed.Kind) Then
                    Return _cellEditHost.Begin(row, col.Id)
                End If
            Next
            Return False
        End Function

        Friend Property OnDoubleClickHook As Func(Of MouseButtonEventArgs, Boolean)

        Private Sub OnListBoxPreviewRightButtonDown(sender As Object, e As MouseButtonEventArgs)
            Dim row = FindRowFromVisual(TryCast(e.OriginalSource, DependencyObject))
            If row Is Nothing OrElse row.IsGroup Then Return
            If Not _selection.IsSelected(row.Key) Then
                _selection.SelectSingle(row.Key)
            End If
        End Sub

        Private Sub OnListBoxContextMenuOpening(sender As Object, e As ContextMenuEventArgs)
            e.Handled = True
            If _spec.EmptyAreaCommands IsNot Nothing AndAlso
                FindRowFromVisual(TryCast(e.OriginalSource, DependencyObject)) Is Nothing Then
                OpenEmptyAreaMenu()
            Else
                OpenRowMenu()
            End If
        End Sub

        ''' <summary>The list box is hidden while a state overlay is shown, so the control itself answers there.</summary>
        Private Sub OnOwnContextMenuOpening(sender As Object, e As ContextMenuEventArgs)
            If e.Handled OrElse _spec.EmptyAreaCommands Is Nothing OrElse _listBox.IsVisible Then Return
            e.Handled = True
            OpenEmptyAreaMenu()
        End Sub

        Private Sub OpenEmptyAreaMenu()
            If _spec.EmptyAreaCommands Is Nothing OrElse _spec.EmptyAreaCommands.Length = 0 Then Return
            Dim menu = KitMenus.Build(_spec.EmptyAreaCommands, Nothing, AddressOf Context, _runner, _host)
            menu.PlacementTarget = Me
            menu.IsOpen = True
        End Sub

        Public Sub OpenRowMenu()
            If _spec.Commands Is Nothing OrElse _spec.Commands.Length = 0 Then Return
            Dim hasPart As Func(Of String, Boolean) = Function(part) If(_host?.Parts?.Has(part), False)
            Dim items = CommandLayout.RowMenu(_spec.Commands, _spec.DefaultCommand, hasPart)
            If items.Count = 0 Then Return
            Dim menu = KitMenus.Build(items, _spec.DefaultCommand, AddressOf Context, _runner, _host)
            menu.PlacementTarget = _listBox
            menu.IsOpen = True
        End Sub

        Friend Async Function RunDefaultCommandAsync() As Task
            If String.IsNullOrEmpty(_spec.DefaultCommand) OrElse _spec.Commands Is Nothing Then Return
            Dim cmd = _spec.Commands.FirstOrDefault(Function(c) c IsNot Nothing AndAlso String.Equals(c.Id, _spec.DefaultCommand, StringComparison.Ordinal))
            If cmd Is Nothing Then Return
            Await _runner.RunAsync(cmd, Context())
        End Function

        Private Sub ToggleCheckForSelection()
            Dim cursorRow = FindRow(_selection.CursorKey)
            If cursorRow Is Nothing Then Return
            If cursorRow.IsGroup Then
                OnToggleGroupCheck(cursorRow, Not cursorRow.IsChecked.GetValueOrDefault(False))
                Return
            End If
            Dim nextValue As Boolean = Not cursorRow.IsChecked.GetValueOrDefault(False)
            Dim keys = If(_selection.Keys.Count > 0, _selection.Keys, New String() {cursorRow.Key})
            For Each k As String In keys
                Dim r = FindRow(k)
                If r IsNot Nothing AndAlso Not r.IsGroup Then
                    _source.SetChecked(r, nextValue)
                End If
            Next
            If _source.IsGrouped Then _core.Reproject()
            OnCommandBarRefreshHook?.Invoke()
        End Sub

        Private Sub OnToggleRowCheck(row As KitRow, value As Boolean)
            If row Is Nothing OrElse row.IsGroup Then Return
            _source.SetChecked(row, value)
            If _source.IsGrouped Then _core.Reproject()
            OnCommandBarRefreshHook?.Invoke()
        End Sub

        Private Sub OnToggleGroupCheck(groupRow As KitRow, value As Boolean)
            If groupRow Is Nothing OrElse Not groupRow.IsGroup Then Return
            Dim groupKey As String = If(groupRow.Key.StartsWith("group:", StringComparison.Ordinal),
                                        groupRow.Key.Substring("group:".Length), groupRow.Key)
            For Each r As KitRow In _core.Rows
                If Not r.IsGroup AndAlso String.Equals(_source.GroupKeyOf(r), groupKey, StringComparison.Ordinal) Then
                    _source.SetChecked(r, value)
                End If
            Next
            _core.Reproject()
            OnCommandBarRefreshHook?.Invoke()
        End Sub

        Private Sub OnToggleGroupExpand(groupRow As KitRow)
            If groupRow Is Nothing OrElse Not groupRow.IsGroup Then Return
            Dim groupKey As String = If(groupRow.Key.StartsWith("group:", StringComparison.Ordinal),
                                        groupRow.Key.Substring("group:".Length), groupRow.Key)
            If _core.Query.CollapsedGroups Is Nothing Then
                _core.Query.CollapsedGroups = New HashSet(Of String)(StringComparer.Ordinal)
            End If
            If Not _core.Query.CollapsedGroups.Remove(groupKey) Then
                _core.Query.CollapsedGroups.Add(groupKey)
            End If
            _core.Reproject()
        End Sub

        Private Sub ToggleMarkAndAdvance()
            Dim idx As Integer = _selection.CursorIndex()
            If idx < 0 AndAlso _core.Rows.Count > 0 Then idx = 0
            If idx < 0 OrElse idx >= _core.Rows.Count Then Return
            Dim row = _core.Rows(idx)
            If Not row.IsGroup Then
                _selection.SetMark(row.Key, Not _selection.IsMarked(row.Key))
                _listBox.RefreshContainerStates()
            End If
            If idx + 1 < _core.Rows.Count Then
                _selection.SetCursorOnly(_core.Rows(idx + 1).Key)
                EnsureIndexInView(idx + 1)
            End If
        End Sub

        Private Function IndexOfRowKey(key As String) As Integer
            If key Is Nothing Then Return -1
            For i As Integer = 0 To _core.Rows.Count - 1
                If String.Equals(_core.Rows(i).Key, key, StringComparison.Ordinal) Then Return i
            Next
            Return -1
        End Function

        Private Function FindRow(key As String) As KitRow
            Dim idx = IndexOfRowKey(key)
            Return If(idx >= 0, _core.Rows(idx), Nothing)
        End Function

        Private Shared Function FindRowFromVisual(source As DependencyObject) As KitRow
            Dim cur = source
            While cur IsNot Nothing
                Dim item = TryCast(cur, KitListBoxItem)
                If item IsNot Nothing Then Return TryCast(item.DataContext, KitRow)
                cur = VisualTreeHelper.GetParent(cur)
            End While
            Return Nothing
        End Function

        Friend Sub TriggerKeyForTest(k As Key, Optional mods As ModifierKeys = ModifierKeys.None)
            If k = Key.F2 AndAlso mods = ModifierKeys.None Then
                If TryBeginEditOnCursor(CellEditKind.Text, CellEditKind.Choice) Then Return
            End If
            If k = Key.Enter AndAlso mods = ModifierKeys.None Then
                If TryBeginEditOnCursor(CellEditKind.Shortcut, CellEditKind.Choice) Then Return
                AwaitOnDispatcher(RunDefaultCommandAsync())
                Return
            End If
            If _spec.Commands IsNot Nothing Then
                Dim cmd = CommandLayout.ByShortcut(_spec.Commands, k, mods)
                If cmd IsNot Nothing Then
                    AwaitOnDispatcher(_runner.RunAsync(cmd, Context()))
                    Return
                End If
            End If
            If k = Key.A AndAlso mods = ModifierKeys.Control AndAlso _spec.MultiSelect Then
                _selection.SelectAll()
                Return
            End If
            If (k = Key.Insert OrElse k = Key.Space) AndAlso mods = ModifierKeys.None AndAlso _spec.MarkMode Then
                ToggleMarkAndAdvance()
            End If
        End Sub

        Private Sub AwaitOnDispatcher(t As Task)
            If t Is Nothing Then Return
            If Not t.IsCompleted Then
                Dim frame As New System.Windows.Threading.DispatcherFrame()
                t.ContinueWith(
                    Sub(unused)
                        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,
                                               New Action(Sub() frame.Continue = False))
                    End Sub,
                    TaskScheduler.Default)
                System.Windows.Threading.Dispatcher.PushFrame(frame)
            End If
            t.GetAwaiter().GetResult()
        End Sub

        Private NotInheritable Class KitListAutomationPeer
            Inherits FrameworkElementAutomationPeer
            Implements IGridProvider

            Private ReadOnly _list As KitList

            Public Sub New(owner As KitList)
                MyBase.New(owner)
                _list = owner
            End Sub

            Protected Overrides Function GetAutomationControlTypeCore() As AutomationControlType
                Return AutomationControlType.DataGrid
            End Function

            Public Overrides Function GetPattern(patternInterface As PatternInterface) As Object
                If patternInterface = PatternInterface.Grid Then Return Me
                Return MyBase.GetPattern(patternInterface)
            End Function

            Public ReadOnly Property ColumnCount As Integer Implements IGridProvider.ColumnCount
                Get
                    Return _list.VisibleColumns.Count + If(_list.Source.HasCheckColumn, 1, 0)
                End Get
            End Property

            Public ReadOnly Property RowCount As Integer Implements IGridProvider.RowCount
                Get
                    Return _list.Core.Rows.Count
                End Get
            End Property

            Public Function GetItem(row As Integer, column As Integer) As IRawElementProviderSimple Implements IGridProvider.GetItem
                If row < 0 OrElse row >= _list.Core.Rows.Count Then Return Nothing
                Dim container = TryCast(_list._listBox.ItemContainerGenerator.ContainerFromIndex(row), UIElement)
                If container Is Nothing Then Return Nothing
                Dim peer = UIElementAutomationPeer.CreatePeerForElement(container)
                Return If(peer IsNot Nothing, ProviderFromPeer(peer), Nothing)
            End Function
        End Class

    End Class

End Namespace
