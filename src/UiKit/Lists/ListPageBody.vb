Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Input
Imports System.Windows.Threading
Imports Fms.UiKit.Controls
Imports Fms.UiKit.Glyphs
Imports Fms.UiKit.Host
Imports Fms.UiKit.Model
Imports Fms.UiKit.Rows

Namespace Lists

    ''' <summary>The body of a ListPage. Implements the 15 members of Rows.IPageBody.</summary>
    Friend NotInheritable Class ListPageBody
        Implements IPageBody
        Implements IHeaderToolsBody

        Private NotInheritable Class ViewRuntime
            Friend ReadOnly Id As String
            Friend ReadOnly Caption As String
            Friend ReadOnly Spec As ListSpec
            Friend ReadOnly AboveGroups As SettingGroup()
            Friend AboveRows As KitRows
            Friend List As KitList
            Friend CommandBar As KitCommandBar
            Friend Details As DetailsPane
            Friend SelectionCountText As TextBlock
            Friend RefreshButton As Button
            Friend ViewButton As Button
            Friend Loaded As Boolean

            Friend Sub New(id As String, caption As String, spec As ListSpec, above As SettingGroup())
                Me.Id = id
                Me.Caption = caption
                Me.Spec = spec
                Me.AboveGroups = above
            End Sub
        End Class

        Private ReadOnly _page As PageNode
        Private ReadOnly _content As ListPage
        Private ReadOnly _session As IPageSession
        Private ReadOnly _host As IKitHost
        Private ReadOnly _stateId As String
        Private ReadOnly _root As Grid
        Private ReadOnly _sharedRows As KitRows
        Private ReadOnly _aboveHost As ContentControl
        Private ReadOnly _barBorder As Border
        Private ReadOnly _barRow As Grid
        Private ReadOnly _viewSelectorPanel As StackPanel
        Private ReadOnly _commandBarHost As ContentControl
        Private ReadOnly _endInfoPanel As StackPanel
        Private ReadOnly _contentArea As Grid
        Private ReadOnly _views As New List(Of ViewRuntime)()

        Private _activeView As ViewRuntime
        ' Set once the page header took the bar line (ListPage.ToolsInHeader).
        Private _headerTools As StackPanel
        Private _headerFacetHost As ContentControl
        Private _isActive As Boolean = True
        Private _closed As Boolean
        Private _timer As DispatcherTimer
        Private _ticking As Boolean
        Private _liveRead As Task
        Private _liveReadAgain As Boolean
        Private _subscription As IDisposable
        Private ReadOnly _loadCts As New System.Threading.CancellationTokenSource()

        Shared Sub New()
            Shell.PageHost.RegisterBody(GetType(ListPage),
                                        Function(p, c, s, h) ListPageBody.Create(p, DirectCast(c, ListPage), s, h))
        End Sub

        Friend Shared Function Create(page As PageNode, content As ListPage,
                                      session As IPageSession, host As IKitHost) As IPageBody
            If content Is Nothing Then Throw New ArgumentNullException(NameOf(content))
            Dim body As New ListPageBody(page, content, session, host)
            body.StartInitialRefresh()
            Return body
        End Function

        Private Sub New(page As PageNode, content As ListPage, session As IPageSession, host As IKitHost)
            _page = page
            _content = content
            _session = session
            _host = host
            _stateId = If(page?.Id, "list-page")

            Dim m = If(host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0))
            _root = New Grid With {
                .FlowDirection = If(If(host?.IsRightToLeft, False), FlowDirection.RightToLeft, FlowDirection.LeftToRight)
            }
            _root.RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto}) ' Shared
            _root.RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto}) ' Above
            _root.RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto}) ' Command bar row
            _root.RowDefinitions.Add(New RowDefinition With {.Height = New GridLength(1, GridUnitType.Star)}) ' List + Details

            If content.Shared IsNot Nothing AndAlso content.Shared.Length > 0 AndAlso host IsNot Nothing Then
                _sharedRows = New KitRows(content.Shared, session, host)
                Grid.SetRow(_sharedRows, 0)
                _root.Children.Add(_sharedRows)
            End If

            _aboveHost = New ContentControl With {.Focusable = False, .HorizontalContentAlignment = HorizontalAlignment.Stretch}
            Grid.SetRow(_aboveHost, 1)
            _root.Children.Add(_aboveHost)

            Dim barBorder As New Border With {
                .MinHeight = m.CommandBarHeight,
                .Padding = New Thickness(m.Gutter, m.GroupGap, m.Gutter, m.GroupGap)
            }
            barBorder.SetResourceReference(Border.BorderBrushProperty, "Theme.BorderDim")
            barBorder.BorderThickness = New Thickness(0, 0, 0, m.Border)

            ' A grid, so the children stand in reading order and the keyboard visits them in that order.
            _barRow = New Grid()
            _barRow.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})
            _barRow.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})
            _barRow.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})
            _viewSelectorPanel = New StackPanel With {
                .Orientation = Orientation.Horizontal,
                .VerticalAlignment = VerticalAlignment.Center,
                .Margin = New Thickness(0, 0, m.Gap, 0)
            }
            Grid.SetColumn(_viewSelectorPanel, 0)
            _barRow.Children.Add(_viewSelectorPanel)

            _endInfoPanel = New StackPanel With {
                .Orientation = Orientation.Horizontal,
                .VerticalAlignment = VerticalAlignment.Center,
                .Margin = New Thickness(m.Gap, 0, 0, 0)
            }
            _commandBarHost = New ContentControl With {
                .Focusable = False,
                .VerticalAlignment = VerticalAlignment.Center,
                .HorizontalContentAlignment = HorizontalAlignment.Stretch
            }
            Grid.SetColumn(_commandBarHost, 1)
            _barRow.Children.Add(_commandBarHost)
            Grid.SetColumn(_endInfoPanel, 2)
            _barRow.Children.Add(_endInfoPanel)
            barBorder.Child = _barRow
            Grid.SetRow(barBorder, 2)
            _root.Children.Add(barBorder)
            _barBorder = barBorder

            _contentArea = New Grid()
            Grid.SetRow(_contentArea, 3)
            _root.Children.Add(_contentArea)

            If content.Views IsNot Nothing AndAlso content.Views.Length > 0 Then
                For Each v As ListPageView In content.Views
                    If v Is Nothing OrElse v.List Is Nothing Then Continue For
                    _views.Add(New ViewRuntime(v.Id, v.Caption, v.List, v.Above))
                Next
            ElseIf content.List IsNot Nothing Then
                _views.Add(New ViewRuntime("default", "", content.List, content.Above))
            End If

            BuildViewSelector(m)
            If _views.Count > 0 Then
                ActivateView(_views(0), startLoad:=False)
            End If

            AddHandler _root.SizeChanged, AddressOf OnRootSizeChanged
            AddHandler _root.PreviewKeyDown, AddressOf OnRootPreviewKeyDown

            If content.Subscribe IsNot Nothing Then
                _subscription = content.Subscribe.Invoke(Sub() OnContentChanged())
            End If
            If content.RefreshEvery > TimeSpan.Zero Then
                _timer = New DispatcherTimer With {.Interval = content.RefreshEvery}
                AddHandler _timer.Tick, AddressOf OnTimerTick
                _timer.Start()
            End If
        End Sub

        Friend ReadOnly Property List As KitList
            Get
                Return _activeView?.List
            End Get
        End Property

        Friend ReadOnly Property ActiveDetailsPane As DetailsPane
            Get
                Return _activeView?.Details
            End Get
        End Property

        Friend ReadOnly Property ActiveSelectionCountText As String
            Get
                If _activeView?.SelectionCountText Is Nothing OrElse _activeView.SelectionCountText.Visibility <> Visibility.Visible Then
                    Return ""
                End If
                Return If(_activeView.SelectionCountText.Text, "")
            End Get
        End Property

        Friend ReadOnly Property ActiveViewId As String
            Get
                Return If(_activeView?.Id, "")
            End Get
        End Property

        Friend Sub FocusFilter()
            _activeView?.List?.FocusFilter()
        End Sub

        Friend Sub SelectView(viewId As String)
            Dim target = _views.FirstOrDefault(Function(v) String.Equals(v.Id, viewId, StringComparison.Ordinal))
            If target Is Nothing AndAlso _views.Count > 0 Then target = _views(0)
            If target IsNot Nothing Then
                ActivateView(target, startLoad:=True)
            End If
        End Sub

        ' --- Rows.IPageBody ---
        Public ReadOnly Property Root As FrameworkElement Implements IPageBody.Root
            Get
                Return _root
            End Get
        End Property

        Public ReadOnly Property HasCollapsibleGroups As Boolean Implements IPageBody.HasCollapsibleGroups
            Get
                Return False
            End Get
        End Property

        Public ReadOnly Property AllExpanded As Boolean Implements IPageBody.AllExpanded
            Get
                Return True
            End Get
        End Property

        Public ReadOnly Property AllCollapsed As Boolean Implements IPageBody.AllCollapsed
            Get
                Return True
            End Get
        End Property

        Public ReadOnly Property HasPendingDraft As Boolean Implements IPageBody.HasPendingDraft
            Get
                Return False
            End Get
        End Property

        Public Event StateChanged As EventHandler Implements IPageBody.StateChanged

        ' --- Rows.IHeaderToolsBody ---
        Public Function TakeHeaderTools() As FrameworkElement Implements IHeaderToolsBody.TakeHeaderTools
            If Not _content.ToolsInHeader Then Return Nothing
            If _headerTools IsNot Nothing Then Return _headerTools

            Dim m = If(_host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0))
            _headerFacetHost = New ContentControl With {.Focusable = False, .VerticalAlignment = VerticalAlignment.Center}
            _headerTools = New StackPanel With {
                .Orientation = Orientation.Horizontal,
                .VerticalAlignment = VerticalAlignment.Center,
                .FlowDirection = _root.FlowDirection,
                .Margin = New Thickness(m.Gap, 0, 0, 0)
            }
            _barBorder.Child = Nothing
            _barBorder.Visibility = Visibility.Collapsed
            _headerTools.Children.Add(_headerFacetHost)
            _headerTools.Children.Add(_barRow)
            ShowHeaderFacets(_activeView)
            Return _headerTools
        End Function

        Private Sub ShowHeaderFacets(v As ViewRuntime)
            If _headerFacetHost Is Nothing Then Return
            _headerFacetHost.Content = v?.List?.DetachToolRow()
        End Sub

        Public Sub SetAllGroups(expanded As Boolean) Implements IPageBody.SetAllGroups
            ' List pages do not expose header expand/collapse (04-J rule 8).
        End Sub

        Public Function Reveal(rowId As String) As Boolean Implements IPageBody.Reveal
            If String.IsNullOrEmpty(rowId) Then Return False
            If _sharedRows IsNot Nothing AndAlso _sharedRows.Reveal(rowId) Then Return True

            For Each v As ViewRuntime In _views
                EnsureViewBuilt(v)
                If v.AboveRows IsNot Nothing AndAlso v.AboveRows.Reveal(rowId) Then
                    If Not Object.ReferenceEquals(v, _activeView) Then ActivateView(v, startLoad:=True)
                    Return True
                End If
            Next

            If _activeView?.List IsNot Nothing Then
                Dim found = _activeView.List.Core.Rows.FirstOrDefault(Function(r) Not r.IsGroup AndAlso String.Equals(r.Key, rowId, StringComparison.Ordinal))
                If found IsNot Nothing Then
                    _activeView.List.Selection.[Select]({rowId})
                    _activeView.List.ScrollTo(rowId)
                    Return True
                End If
            End If
            Return False
        End Function

        ''' <summary>The cached values are re-read at once. A page with a Refresh then reads live state, and the open
        ''' list loads and the rows re-read after it (KIT_API 6.2). One live read runs at a time: a call that meets it
        ''' asks for one more pass. A page that is not the open one only remembers that it is stale.</summary>
        Public Function RefreshInPlace() As Task Implements IPageBody.RefreshInPlace
            ' A page that was not the open one is refreshed whole by SetActive, so nothing has to be kept here.
            If _closed OrElse Not _isActive Then Return Task.CompletedTask
            If _content.Refresh Is Nothing Then Return ReloadAsync()
            ReadRows()
            If _liveRead IsNot Nothing AndAlso Not _liveRead.IsCompleted Then
                _liveReadAgain = True
                Return _liveRead
            End If
            _liveRead = ReadLiveStateAsync()
            Return _liveRead
        End Function

        Private Async Function ReadLiveStateAsync() As Task
            Do
                _liveReadAgain = False
                Dim pending As Task = _content.Refresh.Invoke(If(_session IsNot Nothing, _session.Cancel, _loadCts.Token))
                If pending IsNot Nothing Then Await pending
                If _closed OrElse Not _isActive Then Return
                Await ReloadAsync()
            Loop While _liveReadAgain AndAlso Not _closed
        End Function

        Private Sub ReadRows()
            _sharedRows?.RefreshInPlace()
            _activeView?.AboveRows?.RefreshInPlace()
        End Sub

        ''' <summary>Re-reads the rows and loads the open list, without a live read.</summary>
        Private Async Function ReloadAsync() As Task
            ReadRows()
            ' The rows above the list (a head line with counts) read the same source the list just loaded,
            ' so they are read again AFTER the load: before it they show the previous answer.
            Await RefreshViewAsync(_activeView)
        End Function

        ''' <summary>One list load followed by a re-read of the rows above it (see <see cref="ReloadAsync"/>).</summary>
        Private Async Function RefreshViewAsync(v As ViewRuntime) As Task
            If v?.List Is Nothing Then Return
            Await v.List.RefreshAsync()
            RefreshAboveRows(v)
        End Function

        Private Sub RefreshAboveRows(v As ViewRuntime)
            If _closed OrElse v?.AboveRows Is Nothing Then Return
            Dim disp As Dispatcher = _root.Dispatcher
            If disp Is Nothing OrElse disp.HasShutdownStarted Then Return
            Dim act As Action = Sub()
                                    If Not _closed Then v.AboveRows.RefreshInPlace()
                                End Sub
            If disp.CheckAccess() Then act() Else disp.BeginInvoke(act)
        End Sub

        Public Function CaptureState() As PageState Implements IPageBody.CaptureState
            Return New PageState With {
                .View = If(_activeView?.Id, "")
            }
        End Function

        Public Sub RestoreState(state As PageState) Implements IPageBody.RestoreState
            If state Is Nothing OrElse String.IsNullOrEmpty(state.View) Then Return
            Dim target = _views.FirstOrDefault(Function(v) String.Equals(v.Id, state.View, StringComparison.Ordinal))
            If target Is Nothing AndAlso _views.Count > 0 Then target = _views(0)
            If target IsNot Nothing AndAlso Not Object.ReferenceEquals(target, _activeView) Then
                ActivateView(target, startLoad:=True)
            End If
        End Sub

        Public Sub SetActive(active As Boolean) Implements IPageBody.SetActive
            If _closed Then Return
            Dim returning As Boolean = active AndAlso Not _isActive
            _isActive = active
            If _timer IsNot Nothing Then
                If active Then _timer.Start() Else _timer.Stop()
            End If
            If returning Then
                Dim unused = RefreshInPlace()
            End If
        End Sub

        Public Function ApplyDraftsAsync() As Task(Of Boolean) Implements IPageBody.ApplyDraftsAsync
            Return Task.FromResult(True)
        End Function

        Public Sub DiscardDrafts() Implements IPageBody.DiscardDrafts
        End Sub

        Public Sub Close() Implements IPageBody.Close
            If _closed Then Return
            _closed = True
            ' Cancel every running load of this page first, then stop timers and detach what the page attached.
            Try
                _loadCts.Cancel()
            Catch ex As Exception
                System.Diagnostics.Trace.TraceError("ListPageBody.Close: cancel failed: {0}", ex.Message)
            End Try
            RemoveHandler _root.SizeChanged, AddressOf OnRootSizeChanged
            RemoveHandler _root.PreviewKeyDown, AddressOf OnRootPreviewKeyDown
            If _timer IsNot Nothing Then
                _timer.Stop()
                RemoveHandler _timer.Tick, AddressOf OnTimerTick
                _timer = Nothing
            End If
            For Each v As ViewRuntime In _views
                If v.List IsNot Nothing Then
                    RemoveHandler v.List.Selection.Changed, AddressOf OnActiveListChanged
                    RemoveHandler v.List.Core.RowsChanged, AddressOf OnActiveListChanged
                    v.List.OnCommandBarRefreshHook = Nothing
                    v.List.OnHeaderWidthChanged = Nothing
                    v.List.StopLoading()
                End If
            Next
            If _subscription IsNot Nothing Then
                Try
                    _subscription.Dispose()
                Catch
                End Try
                _subscription = Nothing
            End If
        End Sub

        ''' <summary>Probe state target (spec 04 4.0.8): view:&lt;id&gt; opens that view, every other state goes to the open list.</summary>
        Friend Function ApplyProbeState(state As String) As Boolean
            If String.IsNullOrEmpty(state) Then Return False
            If state.StartsWith("view:", StringComparison.OrdinalIgnoreCase) Then
                Dim id As String = state.Substring("view:".Length)
                Dim target = _views.FirstOrDefault(Function(v) String.Equals(v.Id, id, StringComparison.Ordinal))
                If target Is Nothing Then Return False
                ActivateView(target, startLoad:=True)
                Return True
            End If
            Dim open = _activeView?.List
            If open Is Nothing Then Return False
            Return open.ApplyProbeState(state)
        End Function

        Private Sub StartInitialRefresh()
            If _activeView?.List IsNot Nothing Then
                _activeView.Loaded = True
                Dim unused = RefreshViewAsync(_activeView)
            End If
        End Sub

        Private Sub BuildViewSelector(m As KitMetrics)
            _viewSelectorPanel.Children.Clear()
            If _views.Count <= 1 Then
                _viewSelectorPanel.Visibility = Visibility.Collapsed
                Return
            End If
            _viewSelectorPanel.Visibility = Visibility.Visible
            For Each v As ViewRuntime In _views
                Dim captured As ViewRuntime = v
                Dim btn As New Button With {
                    .Content = v.Caption,
                    .MinHeight = m.ControlHeight,
                    .Padding = New Thickness(m.ButtonPadX, 0, m.ButtonPadX, 0),
                    .Margin = New Thickness(0, 0, m.ToolbarGap, 0)
                }
                AutomationProperties.SetAutomationId(btn, "view:" & v.Id)
                AutomationProperties.SetName(btn, v.Caption)
                AddHandler btn.Click, Sub(s, e)
                                          e.Handled = True
                                          ActivateView(captured, startLoad:=True)
                                      End Sub
                v.ViewButton = btn
                _viewSelectorPanel.Children.Add(btn)
            Next
        End Sub

        Private Sub EnsureViewBuilt(v As ViewRuntime)
            If v.List IsNot Nothing Then Return
            Dim m = If(_host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0))
            Dim strings = _host?.Strings

            If v.AboveGroups IsNot Nothing AndAlso v.AboveGroups.Length > 0 AndAlso _host IsNot Nothing Then
                v.AboveRows = New KitRows(v.AboveGroups, _session, _host)
            End If

            v.List = New KitList(v.Spec, _session, _stateId, _host) With {
                .Frameless = True
            }
            AutomationProperties.SetName(v.List, If(String.IsNullOrEmpty(v.Caption), If(_page?.Caption, ""), v.Caption))
            v.CommandBar = New KitCommandBar(v.Spec.Commands, AddressOf v.List.Context) With {
                .Wraps = False,
                .Look = CommandLook.Flat
            }
            v.CommandBar.Attach(v.List.Runner)
            v.CommandBar.AppendToMore({v.List.ColumnsCommand()})

            v.SelectionCountText = New TextBlock With {
                .VerticalAlignment = VerticalAlignment.Center,
                .Margin = New Thickness(0, 0, m.Gap, 0),
                .Visibility = Visibility.Collapsed
            }
            v.SelectionCountText.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")

            Dim refreshCaption As String = If(strings?.Refresh, "Refresh")
            Dim refreshGlyph As New KitGlyph With {
                .GlyphId = "action.refresh",
                .Side = m.Glyph,
                .VerticalAlignment = VerticalAlignment.Center
            }
            refreshGlyph.SetResourceReference(KitGlyph.InkProperty, "Theme.TextPrimary")
            Probe.ProbeHint.SetAllow(refreshGlyph, Probe.ProbeAllow.Decorative)
            v.RefreshButton = New Button With {
                .Content = refreshGlyph,
                .MinWidth = m.TargetMin,
                .MinHeight = m.ControlHeight,
                .Padding = New Thickness(m.ToolbarPadX, 0, m.ToolbarPadX, 0),
                .ToolTip = refreshCaption
            }
            v.RefreshButton.SetResourceReference(FrameworkElement.StyleProperty, "Kit.FlatCommand")
            AutomationProperties.SetAutomationId(v.RefreshButton, "list-refresh")
            AutomationProperties.SetName(v.RefreshButton, refreshCaption)
            AddHandler v.RefreshButton.Click,
                Async Sub(s, e)
                    e.Handled = True
                    Try
                        Await RefreshInPlace()
                    Catch ex As OperationCanceledException
                    Catch ex As Exception
                        TraceRefreshFailure(ex)
                        _session?.Notify(If(strings?.CommandFailed, ""), Tone.Danger)
                    End Try
                End Sub

            If v.Spec.DetailsPlace <> DetailsPlace.None Then
                v.Details = New DetailsPane(v.List, _session, _host)
            End If

            v.List.OnCommandBarRefreshHook = Sub()
                                                 v.CommandBar.Refresh()
                                                 UpdateSelectionCount(v)
                                             End Sub
            v.List.OnHeaderWidthChanged = Sub(cols, widths)
                                              v.Details?.Refresh()
                                          End Sub
            v.List.BindLoadCancel(_loadCts.Token)
            AddHandler v.List.Selection.Changed, AddressOf OnActiveListChanged
            AddHandler v.List.Core.RowsChanged, AddressOf OnActiveListChanged
        End Sub

        Private Sub ActivateView(v As ViewRuntime, startLoad As Boolean)
            EnsureViewBuilt(v)
            _activeView = v

            For Each item As ViewRuntime In _views
                If item.ViewButton IsNot Nothing Then
                    item.ViewButton.SetResourceReference(FrameworkElement.StyleProperty,
                        If(Object.ReferenceEquals(item, v), "Kit.PrimaryCommand", "Kit.FlatCommand"))
                End If
            Next

            _aboveHost.Content = v.AboveRows
            _aboveHost.Visibility = If(v.AboveRows Is Nothing, Visibility.Collapsed, Visibility.Visible)

            _commandBarHost.Content = v.CommandBar
            _endInfoPanel.Children.Clear()
            _endInfoPanel.Children.Add(v.SelectionCountText)
            _endInfoPanel.Children.Add(v.RefreshButton)
            ShowHeaderFacets(v)

            ArrangeContentArea()
            v.CommandBar.Refresh()
            UpdateSelectionCount(v)
            v.Details?.Refresh()

            If startLoad AndAlso Not v.Loaded AndAlso Not _closed Then
                v.Loaded = True
                Dim unused = RefreshViewAsync(v)
            End If
            RaiseEvent StateChanged(Me, EventArgs.Empty)
        End Sub

        Private Sub ArrangeContentArea()
            _contentArea.Children.Clear()
            _contentArea.RowDefinitions.Clear()
            _contentArea.ColumnDefinitions.Clear()
            If _activeView Is Nothing Then Return

            Dim m = If(_host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0))
            Dim list = _activeView.List
            Dim details = _activeView.Details
            Dim place = _activeView.Spec.DetailsPlace

            If details Is Nothing OrElse place = DetailsPlace.None Then
                _contentArea.Children.Add(list)
                Return
            End If

            Dim widthNow As Double = If(_root.ActualWidth > 0, _root.ActualWidth, _root.Width)
            Dim heightNow As Double = If(_contentArea.ActualHeight > 0, _contentArea.ActualHeight, If(_root.ActualHeight > 0, _root.ActualHeight, 400.0))
            Dim useBeside As Boolean = (place = DetailsPlace.Beside AndAlso Not Double.IsNaN(widthNow) AndAlso widthNow >= m.DetailsBesideMinPage)

            If useBeside Then
                _contentArea.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})
                _contentArea.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(m.DetailsBesideWidth, GridUnitType.Pixel)})

                Grid.SetColumn(list, 0)
                Grid.SetRow(list, 0)
                _contentArea.Children.Add(list)

                details.MaxHeight = Double.PositiveInfinity
                details.BorderThickness = New Thickness(m.Border, 0, 0, 0)
                Grid.SetColumn(details, 1)
                Grid.SetRow(details, 0)
                _contentArea.Children.Add(details)
            Else
                _contentArea.RowDefinitions.Add(New RowDefinition With {.Height = New GridLength(1, GridUnitType.Star)})
                _contentArea.RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto})

                Grid.SetRow(list, 0)
                Grid.SetColumn(list, 0)
                _contentArea.Children.Add(list)

                details.MaxHeight = Math.Max(m.PlaceholderHeight, heightNow * 0.4)
                details.BorderThickness = New Thickness(0, m.Border, 0, 0)
                Grid.SetRow(details, 1)
                Grid.SetColumn(details, 0)
                _contentArea.Children.Add(details)
            End If
        End Sub

        Private Sub OnRootSizeChanged(sender As Object, e As SizeChangedEventArgs)
            ArrangeContentArea()
        End Sub

        ''' <summary>Subscribe fired, on any thread. It re-reads only and never calls Refresh: a Refresh that raises
        ''' its own change would loop. On a page that is not the open one SetActive catches up.</summary>
        Private Sub OnContentChanged()
            If _closed Then Return
            Dim disp As Dispatcher = _root.Dispatcher
            If disp Is Nothing OrElse disp.HasShutdownStarted Then Return
            Dim act As Action =
                Sub()
                    If Not _closed AndAlso _isActive Then
                        Dim unused = ReloadAsync()
                    End If
                End Sub
            If disp.CheckAccess() Then act() Else disp.BeginInvoke(act)
        End Sub

        Private Async Sub OnTimerTick(sender As Object, e As EventArgs)
            If _closed OrElse Not _isActive OrElse _ticking Then Return
            _ticking = True
            Try
                Await RefreshInPlace()
            Catch ex As OperationCanceledException
            Catch ex As Exception
                TraceRefreshFailure(ex)
            Finally
                _ticking = False
            End Try
        End Sub

        Private Sub TraceRefreshFailure(ex As Exception)
            System.Diagnostics.Trace.TraceWarning("Page refresh failed for " & _stateId & ": " & ex.GetType().Name)
        End Sub

        Private Sub OnActiveListChanged(sender As Object, e As EventArgs)
            If _activeView Is Nothing Then Return
            _activeView.CommandBar?.Refresh()
            UpdateSelectionCount(_activeView)
            _activeView.Details?.Refresh()
        End Sub

        Private Sub UpdateSelectionCount(v As ViewRuntime)
            If v.SelectionCountText Is Nothing Then Return
            Dim selectedCount As Integer = v.List.Selection.Keys.Count
            If Not v.Spec.MultiSelect OrElse selectedCount <= 0 Then
                v.SelectionCountText.Visibility = Visibility.Collapsed
                Return
            End If
            Dim strings = _host?.Strings
            v.SelectionCountText.Text = If(strings IsNot Nothing,
                                           strings.SelectedCount(selectedCount, v.List.Core.MatchedCount),
                                           selectedCount.ToString() & " / " & v.List.Core.MatchedCount.ToString())
            v.SelectionCountText.Visibility = Visibility.Visible
        End Sub

        Private Sub OnRootPreviewKeyDown(sender As Object, e As KeyEventArgs)
            If e.Key <> Key.F6 OrElse _activeView Is Nothing Then Return
            Dim stops As New List(Of UIElement)()
            ' In the page header the tool row is outside this body, and so outside its F6 round.
            If _headerTools Is Nothing AndAlso _activeView.List.ToolRow IsNot Nothing Then stops.Add(_activeView.List.ToolRow)
            stops.Add(_activeView.List)
            If _activeView.Details IsNot Nothing Then stops.Add(_activeView.Details)
            If stops.Count <= 1 Then Return

            Dim currentIdx As Integer = -1
            For i As Integer = 0 To stops.Count - 1
                If stops(i).IsKeyboardFocusWithin Then
                    currentIdx = i
                    Exit For
                End If
            Next

            Dim back As Boolean = (Keyboard.Modifiers And ModifierKeys.Shift) <> 0
            Dim nextIdx As Integer = If(back, currentIdx - 1, currentIdx + 1)
            If nextIdx < 0 OrElse nextIdx >= stops.Count Then Return ' Let ShellKeys take over.

            e.Handled = True
            Dim target = stops(nextIdx)
            If Object.ReferenceEquals(target, _activeView.List.ToolRow) Then
                _activeView.List.FocusFilter()
            ElseIf Object.ReferenceEquals(target, _activeView.List) Then
                _activeView.List.Activate()
            Else
                target.MoveFocus(New TraversalRequest(FocusNavigationDirection.First))
            End If
        End Sub

    End Class

End Namespace
