Imports System.Diagnostics
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Controls.Primitives
Imports System.Windows.Input
Imports System.Windows.Media
Imports System.Windows.Threading
Imports Sza.UiKit.Controls
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model

Namespace Rows

    Friend NotInheritable Class SettingsPageBody
        Implements IPageBody

        Private ReadOnly _page As PageNode
        Private ReadOnly _content As SettingsPage
        Private _scope As RowScope
        Private _stack As GroupStack
        Private _root As DockPanel
        Private _strip As KitStateStrip
        Private _scroll As ScrollViewer
        Private _groupsPanel As StackPanel
        Private ReadOnly _groupBlocks As New Dictionary(Of GroupModel, GroupBlock)()
        Private _restoredState As PageState
        Private _active As Boolean = True
        Private _stale As Boolean
        Private _closed As Boolean
        Private _suppressStateEvent As Boolean
        Private _subscription As IDisposable
        Private _timer As DispatcherTimer
        Private _liveRead As Task
        Private _liveReadAgain As Boolean
        Private _changeQueued As Integer
        Private _pendingAnchorId As String
        Private _pendingAnchorOffset As Double
        Private _pendingAttempts As Integer
        Private _pendingScroll As Boolean
        Private ReadOnly _readers As New ReadGuard()

        Private Sub New(page As PageNode, content As SettingsPage)
            _page = page
            _content = content
        End Sub

        Friend Shared Function Create(page As PageNode, content As SettingsPage, session As IPageSession,
                                      host As IKitHost) As IPageBody
            If page Is Nothing Then Throw New ArgumentNullException(NameOf(page))
            If content Is Nothing Then Throw New ArgumentNullException(NameOf(content))
            If host Is Nothing Then Throw New ArgumentNullException(NameOf(host))

            Dim body As New SettingsPageBody(page, content)
            Dim scope As New RowScope(host, session, page.Id) With {
                .AfterCommit = content.AfterCommit,
                .Reevaluate = AddressOf body.ReevaluateAll,
                .Reveal = Sub(id) body.Reveal(id),
                .Container = Function() ModelWalk.Resolve(page.Part, content.State, host.Parts),
                .CommandContext = Function() New CommandContext(Nothing, Nothing, session),
                .ShowRowCounts = content.ShowRowCounts
            }
            If content.DraftSets IsNot Nothing AndAlso content.DraftSets.Length > 0 Then
                scope.Drafts = New DraftSession(content.DraftSets, scope)
                AddHandler scope.Drafts.Changed, AddressOf body.OnDraftsChanged
            End If

            body._scope = scope
            body._stack = New GroupStack(ModelWalk.Groups(content), scope, AddressOf body.Remembered)
            AddHandler body._stack.GroupStateChanged, AddressOf body.OnGroupStateChanged
            body.Build()
            body._stack.Refresh()
            body._strip.State = scope.Container.Invoke()
            body.Watch()
            Return body
        End Function

        Public ReadOnly Property Root As FrameworkElement Implements IPageBody.Root
            Get
                Return _root
            End Get
        End Property

        Friend ReadOnly Property Stack As GroupStack
            Get
                Return _stack
            End Get
        End Property

        Public ReadOnly Property HasCollapsibleGroups As Boolean Implements IPageBody.HasCollapsibleGroups
            Get
                If _closed OrElse _stack Is Nothing Then Return False
                For Each g As GroupModel In _stack.Groups
                    If g.IsShown AndAlso g.Collapsible AndAlso Not g.IsStateFixed Then Return True
                Next
                Return False
            End Get
        End Property

        Public ReadOnly Property AllExpanded As Boolean Implements IPageBody.AllExpanded
            Get
                If _closed OrElse _stack Is Nothing Then Return True
                For Each g As GroupModel In _stack.Groups
                    If g.IsShown AndAlso g.Collapsible AndAlso Not g.IsStateFixed Then
                        If Not g.IsOpen Then Return False
                    End If
                Next
                Return True
            End Get
        End Property

        Public ReadOnly Property AllCollapsed As Boolean Implements IPageBody.AllCollapsed
            Get
                If _closed OrElse _stack Is Nothing Then Return True
                For Each g As GroupModel In _stack.Groups
                    If g.IsShown AndAlso g.Collapsible AndAlso Not g.IsStateFixed Then
                        If g.IsOpen Then Return False
                    End If
                Next
                Return True
            End Get
        End Property

        Public ReadOnly Property HasPendingDraft As Boolean Implements IPageBody.HasPendingDraft
            Get
                If _closed OrElse _scope Is Nothing OrElse _scope.Drafts Is Nothing Then Return False
                Return _scope.Drafts.HasPending
            End Get
        End Property

        Public Event StateChanged As EventHandler Implements IPageBody.StateChanged

        Public Sub SetAllGroups(expanded As Boolean) Implements IPageBody.SetAllGroups
            If _closed OrElse _stack Is Nothing Then Return
            Dim changed As Boolean = False
            _suppressStateEvent = True
            Try
                For Each g As GroupModel In _stack.Groups
                    If g.IsShown AndAlso g.Collapsible AndAlso Not g.IsStateFixed Then
                        If g.IsOpen <> expanded Then
                            g.IsOpen = expanded
                            changed = True
                        End If
                    End If
                Next
            Finally
                _suppressStateEvent = False
            End Try
            If changed Then RaiseStateChanged()
        End Sub

        Public Function Reveal(rowId As String) As Boolean Implements IPageBody.Reveal
            If _closed OrElse _stack Is Nothing OrElse String.IsNullOrEmpty(rowId) Then Return False
            Dim group As GroupModel = _stack.FindGroup(rowId)
            Dim row As RowModel = Nothing
            If group Is Nothing Then
                row = _stack.FindRow(rowId)
                If row Is Nothing OrElse Not row.IsShown Then Return False
                group = _stack.Groups.FirstOrDefault(Function(g) g.Rows.Contains(row))
            End If
            If group Is Nothing OrElse Not group.IsShown Then Return False

            group.OpenForVisit()
            If _root IsNot Nothing Then
                _root.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, New Action(Sub() ScrollAndFocus(group, row)))
            End If
            Return True
        End Function

        ''' <summary>Focuses the first editor of the page that can take the keyboard: the target of a search hit
        ''' that names the page and no row (FMSWIN-1217).</summary>
        Friend Sub RevealFirstEditor()
            If _closed OrElse _stack Is Nothing OrElse _root Is Nothing Then Return
            _root.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, New Action(AddressOf FocusFirstEditor))
        End Sub

        Private Sub FocusFirstEditor()
            If _closed OrElse _groupsPanel Is Nothing Then Return
            For Each g As GroupModel In _stack.Groups
                If Not g.IsShown Then Continue For
                Dim rows As List(Of RowModel) = g.Rows.Where(Function(r) r.IsShown AndAlso r.IsEnabled).ToList()
                If rows.Count = 0 Then Continue For
                g.OpenForVisit()
                _groupsPanel.UpdateLayout()
                For Each row As RowModel In rows
                    Dim sr As SettingRow = FindSettingRow(_groupsPanel, row.Id)
                    If sr Is Nothing Then Continue For
                    Dim editor As UIElement = FindFirstFocusableEditor(sr, skipReadOnly:=True)
                    If editor Is Nothing Then Continue For
                    sr.BringIntoView()
                    editor.Focus()
                    Return
                Next
            Next
        End Sub

        ''' <summary>The cached values are re-read at once; a page with a Refresh then reads live state and the rows
        ''' re-read again (KIT_API 6.2). One live read runs at a time: a call that meets it asks for one more pass.</summary>
        Public Function RefreshInPlace() As Task Implements IPageBody.RefreshInPlace
            If _closed Then Return Task.CompletedTask
            If Not _active Then
                _stale = True
                Return Task.CompletedTask
            End If
            ReadRows()
            If _closed OrElse _content.Refresh Is Nothing Then Return Task.CompletedTask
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
                Dim token As CancellationToken = If(_scope.Session Is Nothing, CancellationToken.None, _scope.Session.Cancel)
                Dim pending As Task = _content.Refresh.Invoke(token)
                If pending IsNot Nothing Then Await pending
                If _closed Then Return
                If Not _active Then
                    _stale = True
                    Return
                End If
                ReadRows()
            Loop While _liveReadAgain AndAlso Not _closed
        End Function

        ''' <summary>Re-reads what is drawn, in place: the page strip, the group order, every row, then the header. It runs
        ''' posted to the dispatcher, where a throwing reader would end the program, so each part is guarded
        ''' (FMSWIN-0779).</summary>
        Private Sub ReadRows()
            _stale = False
            If _strip IsNot Nothing AndAlso _scope.Container IsNot Nothing Then
                _readers.Run("state of page " & _page.Id, Sub() _strip.State = _scope.Container.Invoke())
            End If
            If _content.GroupOrder IsNot Nothing Then
                _readers.Run("group order of page " & _page.Id,
                             Sub()
                                 _stack.Reorder(ModelWalk.Groups(_content))
                                 SyncGroupBlocks()
                             End Sub)
            End If
            _stack.Refresh()
            RaiseStateChanged()
        End Sub

        ''' <summary>The page's own freshness sources (KIT_API 4.2): Subscribe re-reads the rows, RefreshEvery runs a
        ''' whole refresh while the page is the open one.</summary>
        Private Sub Watch()
            If _content.Subscribe IsNot Nothing Then
                _subscription = _content.Subscribe.Invoke(AddressOf OnContentChanged)
            End If
            If _content.RefreshEvery > TimeSpan.Zero Then
                _timer = New DispatcherTimer With {.Interval = _content.RefreshEvery}
                AddHandler _timer.Tick, AddressOf OnTimerTick
                If _active Then _timer.Start()
            End If
        End Sub

        ''' <summary>Subscribe fired, on any thread. It re-reads only and never calls Refresh: a Refresh that raises its
        ''' own change would loop. Notifications that arrive before the posted re-read are folded into it.</summary>
        Private Sub OnContentChanged()
            Dim root As DockPanel = _root
            If _closed OrElse root Is Nothing Then Return
            If Interlocked.Exchange(_changeQueued, 1) <> 0 Then Return
            root.Dispatcher.BeginInvoke(New Action(AddressOf ApplyContentChange))
        End Sub

        Private Sub ApplyContentChange()
            Interlocked.Exchange(_changeQueued, 0)
            If _closed Then Return
            If _active Then
                ReadRows()
            Else
                _stale = True
            End If
        End Sub

        Private Async Sub OnTimerTick(sender As Object, e As EventArgs)
            If _closed OrElse Not _active Then Return
            If _liveRead IsNot Nothing AndAlso Not _liveRead.IsCompleted Then Return
            Try
                Await RefreshInPlace()
            Catch ex As OperationCanceledException
            Catch ex As Exception
                Trace.TraceWarning("Page refresh failed for " & _page.Id & ": " & ex.GetType().Name)
            End Try
        End Sub

        Public Function CaptureState() As PageState Implements IPageBody.CaptureState
            Dim groupsDict As New Dictionary(Of String, Boolean)(StringComparer.Ordinal)
            If Not _closed AndAlso _stack IsNot Nothing Then
                For Each g As GroupModel In _stack.Groups
                    If g.Collapsible AndAlso Not g.IsStateFixed Then
                        groupsDict(g.Id) = g.CapturedOpen
                    End If
                Next
            End If

            Dim anchorId As String = Nothing
            Dim anchorOffset As Double = 0.0
            Dim focusId As String = Nothing

            If Not _closed AndAlso _scroll IsNot Nothing AndAlso _groupsPanel IsNot Nothing Then
                Dim factor As Double = Math.Max(0.5, If(_scope.Host.Metrics() IsNot Nothing, _scope.Host.Metrics().Factor, 1.0))
                Dim firstRow As SettingRow = FindFirstVisibleRow(anchorOffset, factor)
                If firstRow IsNot Nothing AndAlso firstRow.Model IsNot Nothing Then
                    anchorId = firstRow.Model.Id
                End If

                Dim focused As DependencyObject = TryCast(Keyboard.FocusedElement, DependencyObject)
                If focused IsNot Nothing Then
                    Dim sr As SettingRow = FindAncestor(Of SettingRow)(focused)
                    If sr IsNot Nothing AndAlso sr.Model IsNot Nothing Then
                        focusId = sr.Model.Id
                    End If
                End If
            End If

            Return New PageState With {
                .Groups = groupsDict,
                .AnchorId = anchorId,
                .AnchorOffset = anchorOffset,
                .FocusId = focusId,
                .View = Nothing
            }
        End Function

        Public Sub RestoreState(state As PageState) Implements IPageBody.RestoreState
            If _closed OrElse _stack Is Nothing Then Return
            _restoredState = state
            _suppressStateEvent = True
            Try
                For Each g As GroupModel In _stack.Groups
                    Dim remVal As Boolean? = Remembered(g.Id)
                    g.ApplyRemembered(remVal)
                Next
            Finally
                _suppressStateEvent = False
            End Try

            If state IsNot Nothing AndAlso _root IsNot Nothing Then
                Dim anchorId As String = state.AnchorId
                Dim anchorOffset As Double = state.AnchorOffset
                Dim focusId As String = state.FocusId
                _root.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,
                    New Action(Sub() ApplyAnchorAndFocus(anchorId, anchorOffset, focusId)))
            End If
        End Sub

        Public Sub SetActive(active As Boolean) Implements IPageBody.SetActive
            If _closed Then Return
            _active = active
            If _timer IsNot Nothing Then
                If active Then _timer.Start() Else _timer.Stop()
            End If
            If _active AndAlso _stale Then
                Dim unused = RefreshInPlace()
            End If
        End Sub

        Public Function ApplyDraftsAsync() As Task(Of Boolean) Implements IPageBody.ApplyDraftsAsync
            If _closed OrElse _scope Is Nothing OrElse _scope.Drafts Is Nothing Then Return Task.FromResult(True)
            Return _scope.Drafts.ApplyAllAsync()
        End Function

        Public Sub DiscardDrafts() Implements IPageBody.DiscardDrafts
            If _closed OrElse _scope Is Nothing OrElse _scope.Drafts Is Nothing Then Return
            _scope.Drafts.RevertAll()
            RaiseStateChanged()
        End Sub

        Public Sub Close() Implements IPageBody.Close
            If _closed Then Return
            _closed = True
            If _timer IsNot Nothing Then
                _timer.Stop()
                RemoveHandler _timer.Tick, AddressOf OnTimerTick
                _timer = Nothing
            End If
            If _subscription IsNot Nothing Then
                Try
                    _subscription.Dispose()
                Catch ex As Exception
                    Trace.TraceWarning("Page unsubscribe failed for " & _page.Id & ": " & ex.GetType().Name)
                End Try
                _subscription = Nothing
            End If
            If _scope IsNot Nothing AndAlso _scope.Drafts IsNot Nothing Then
                RemoveHandler _scope.Drafts.Changed, AddressOf OnDraftsChanged
            End If
            If _stack IsNot Nothing Then
                RemoveHandler _stack.GroupStateChanged, AddressOf OnGroupStateChanged
                _stack.Close()
            End If
            If _scroll IsNot Nothing Then
                RemoveHandler _scroll.SizeChanged, AddressOf OnScrollSizeChanged
                RemoveHandler _scroll.ScrollChanged, AddressOf OnScrollLayoutChanged
            End If
            _pendingScroll = False
            _groupBlocks.Clear()
            If _root IsNot Nothing Then
                _root.Children.Clear()
            End If
        End Sub

        Private Sub Build()
            _root = New DockPanel With {.LastChildFill = True}
            _strip = New KitStateStrip With {
                .Name = "PART_PageStrip",
                .HostOverride = _scope.Host,
                .CommandContext = _scope.CommandContext
            }
            DockPanel.SetDock(_strip, Dock.Top)
            _root.Children.Add(_strip)

            _groupsPanel = New StackPanel With {
                .Orientation = Orientation.Vertical
            }
            _groupsPanel.SetResourceReference(FrameworkElement.MarginProperty, "Metric.PageBottomPadding")
            Grid.SetIsSharedSizeScope(_groupsPanel, True)
            If _content.CaptionMinWidth > 0.0 Then
                SettingRow.SetCaptionMinWidth(_groupsPanel, _content.CaptionMinWidth)
            End If
            If _content.ChoiceMinWidth > 0.0 Then
                SettingRow.SetChoiceMinWidth(_groupsPanel, _content.ChoiceMinWidth)
            End If

            _scroll = New ScrollViewer With {
                .HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                .VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                .Focusable = False,
                .Content = _groupsPanel
            }
            _scroll.SetResourceReference(Control.PaddingProperty, "Metric.ScrollBodyPadding")
            AddHandler _scroll.SizeChanged, AddressOf OnScrollSizeChanged
            AddHandler _scroll.ScrollChanged, AddressOf OnScrollLayoutChanged
            _root.Children.Add(_scroll)

            SyncGroupBlocks()
        End Sub

        ''' <summary>Puts the group blocks in model order, moving only a block that is out of place: a block that is
        ''' taken out of the tree loses the keyboard focus inside it, and this runs on every refresh.</summary>
        Private Sub SyncGroupBlocks()
            If _groupsPanel Is Nothing OrElse _stack Is Nothing Then Return
            Dim index As Integer = 0
            For Each gm As GroupModel In _stack.Groups
                Dim block As GroupBlock = Nothing
                If Not _groupBlocks.TryGetValue(gm, block) Then
                    block = New GroupBlock With {.Model = gm}
                    _groupBlocks(gm) = block
                End If
                If index >= _groupsPanel.Children.Count OrElse
                   Not Object.ReferenceEquals(_groupsPanel.Children(index), block) Then
                    _groupsPanel.Children.Remove(block)
                    _groupsPanel.Children.Insert(index, block)
                End If
                index += 1
            Next
        End Sub

        Private Sub OnScrollSizeChanged(sender As Object, e As SizeChangedEventArgs)
            If _groupsPanel Is Nothing Then Return
            Dim viewport As Double = If(_scroll.ViewportWidth > 0.0, _scroll.ViewportWidth, e.NewSize.Width)
            If viewport > 0.0 Then
                SettingRow.SetCaptionLimit(_groupsPanel, viewport * 0.4)
            End If
        End Sub

        ''' <summary>A restored scroll position is applied again while the viewport is still growing into its real
        ''' size: right after a window opens the extent is not measured yet and one scroll call clamps to zero
        ''' (WINDOWS-UI 3.3).</summary>
        Private Sub OnScrollLayoutChanged(sender As Object, e As ScrollChangedEventArgs)
            If Not _pendingScroll OrElse _closed Then Return
            If e.ExtentHeightChange = 0.0 AndAlso e.ViewportHeightChange = 0.0 Then Return
            ApplyPendingScroll()
        End Sub

        Private Sub ApplyPendingScroll()
            If Not _pendingScroll OrElse _closed OrElse _groupsPanel Is Nothing OrElse _scroll Is Nothing Then Return
            _pendingAttempts += 1
            If _pendingAttempts > 12 Then
                _pendingScroll = False
                Return
            End If
            Dim sr As SettingRow = FindSettingRow(_groupsPanel, _pendingAnchorId)
            If sr Is Nothing Then
                _pendingScroll = False
                Return
            End If
            Try
                Dim factor As Double = Math.Max(0.5, If(_scope.Host.Metrics() IsNot Nothing, _scope.Host.Metrics().Factor, 1.0))
                Dim topY As Double = sr.TranslatePoint(New Point(0.0, 0.0), _groupsPanel).Y
                Dim targetOffset As Double = Math.Max(0.0, topY - (_pendingAnchorOffset * factor))
                _scroll.ScrollToVerticalOffset(targetOffset)
                If _scroll.ViewportHeight > 0.0 AndAlso _scroll.ExtentHeight > 0.0 AndAlso
                   Math.Abs(_scroll.VerticalOffset - targetOffset) < 1.0 Then
                    _pendingScroll = False
                End If
            Catch
            End Try
        End Sub

        Private Function Remembered(groupId As String) As Boolean?
            If _restoredState Is Nothing OrElse _restoredState.Groups Is Nothing OrElse String.IsNullOrEmpty(groupId) Then Return Nothing
            Dim open As Boolean
            If _restoredState.Groups.TryGetValue(groupId, open) Then Return open
            Return Nothing
        End Function

        Private Sub ReevaluateAll()
            If _closed OrElse _stack Is Nothing Then Return
            Dim focusedRow As SettingRow = Nothing
            Dim beforeTop As Double = 0.0
            If _scroll IsNot Nothing Then
                Dim focused As DependencyObject = TryCast(Keyboard.FocusedElement, DependencyObject)
                If focused IsNot Nothing Then
                    focusedRow = FindAncestor(Of SettingRow)(focused)
                    If focusedRow IsNot Nothing AndAlso focusedRow.IsLoaded AndAlso _groupsPanel.IsLoaded Then
                        Try
                            beforeTop = focusedRow.TranslatePoint(New Point(0.0, 0.0), _groupsPanel).Y
                        Catch
                            focusedRow = Nothing
                        End Try
                    Else
                        focusedRow = Nothing
                    End If
                End If
            End If

            _stack.Reevaluate()

            If focusedRow IsNot Nothing AndAlso _scroll IsNot Nothing Then
                _groupsPanel.UpdateLayout()
                Try
                    Dim afterTop As Double = focusedRow.TranslatePoint(New Point(0.0, 0.0), _groupsPanel).Y
                    Dim delta As Double = afterTop - beforeTop
                    If Math.Abs(delta) > 0.5 Then
                        _scroll.ScrollToVerticalOffset(Math.Max(0.0, _scroll.VerticalOffset + delta))
                    End If
                Catch
                End Try
            End If

            ' Every row write ends here, so the header re-asks what its commands can do (FMSWIN-1217).
            RaiseStateChanged()
        End Sub

        Private Sub OnGroupStateChanged(sender As Object, e As EventArgs)
            If Not _suppressStateEvent Then RaiseStateChanged()
        End Sub

        Private Sub OnDraftsChanged(sender As Object, e As EventArgs)
            RaiseStateChanged()
        End Sub

        Private Sub RaiseStateChanged()
            RaiseEvent StateChanged(Me, EventArgs.Empty)
        End Sub

        Private Sub ScrollAndFocus(group As GroupModel, row As RowModel)
            If _closed OrElse _groupsPanel Is Nothing Then Return
            _groupsPanel.UpdateLayout()
            If row IsNot Nothing Then
                Dim sr As SettingRow = FindSettingRow(_groupsPanel, row.Id)
                If sr IsNot Nothing Then
                    sr.BringIntoView()
                    Dim focusable As UIElement = FindFirstFocusableEditor(sr)
                    If focusable IsNot Nothing Then
                        focusable.Focus()
                    End If
                    Return
                End If
            End If
            Dim block As GroupBlock = Nothing
            If group IsNot Nothing AndAlso _groupBlocks.TryGetValue(group, block) Then
                block.BringIntoView()
            End If
        End Sub

        Private Sub ApplyAnchorAndFocus(anchorId As String, anchorOffset As Double, focusId As String)
            If _closed OrElse _groupsPanel Is Nothing OrElse _scroll Is Nothing Then Return
            _groupsPanel.UpdateLayout()

            If Not String.IsNullOrEmpty(anchorId) Then
                _pendingAnchorId = anchorId
                _pendingAnchorOffset = anchorOffset
                _pendingAttempts = 0
                _pendingScroll = True
                ApplyPendingScroll()
            End If

            If Not String.IsNullOrEmpty(focusId) AndAlso _root.IsKeyboardFocusWithin Then
                Dim sr As SettingRow = FindSettingRow(_groupsPanel, focusId)
                If sr IsNot Nothing Then
                    Dim focusable As UIElement = FindFirstFocusableEditor(sr)
                    If focusable IsNot Nothing Then focusable.Focus()
                End If
            End If
        End Sub

        Private Function FindFirstVisibleRow(ByRef offsetUnits As Double, factor As Double) As SettingRow
            offsetUnits = 0.0
            Dim best As SettingRow = Nothing
            Dim bestY As Double = Double.PositiveInfinity
            Dim viewportTop As Double = _scroll.VerticalOffset
            For Each sr As SettingRow In Descendants(Of SettingRow)(_groupsPanel)
                If sr.Model Is Nothing OrElse Not sr.Model.IsShown OrElse sr.Visibility <> Visibility.Visible Then Continue For
                Try
                    Dim y As Double = sr.TranslatePoint(New Point(0.0, 0.0), _groupsPanel).Y
                    If y >= viewportTop - 0.5 AndAlso y < bestY Then
                        bestY = y
                        best = sr
                    End If
                Catch
                End Try
            Next
            If best IsNot Nothing Then
                offsetUnits = (bestY - viewportTop) / factor
            End If
            Return best
        End Function

        Friend Shared Function FindSettingRow(root As DependencyObject, rowId As String) As SettingRow
            For Each sr As SettingRow In Descendants(Of SettingRow)(root)
                If sr.Model IsNot Nothing AndAlso String.Equals(sr.Model.Id, rowId, StringComparison.Ordinal) Then
                    Return sr
                End If
            Next
            Return Nothing
        End Function

        Friend Shared Function FindFirstFocusableEditor(root As DependencyObject,
                                                        Optional skipReadOnly As Boolean = False) As UIElement
            If root Is Nothing Then Return Nothing
            Dim editorPart As DependencyObject = TryCast(If(TypeOf root Is Control, DirectCast(root, Control).Template?.FindName("PART_Editor", DirectCast(root, FrameworkElement)), Nothing), DependencyObject)
            Dim searchRoot As DependencyObject = If(editorPart, root)
            For Each fe As FrameworkElement In VisibleDescendants(Of FrameworkElement)(searchRoot)
                If Not (fe.Focusable AndAlso fe.IsEnabled AndAlso fe.Visibility = Visibility.Visible) Then Continue For
                If skipReadOnly Then
                    If TypeOf fe Is GroupHeaderBand Then Continue For
                    Dim tbBase As TextBoxBase = TryCast(fe, TextBoxBase)
                    If tbBase IsNot Nothing AndAlso tbBase.IsReadOnly Then Continue For
                    If Not KeyboardNavigation.GetIsTabStop(fe) Then Continue For
                    Dim radio As RadioButton = TryCast(fe, RadioButton)
                    If radio IsNot Nothing AndAlso Not radio.IsChecked.GetValueOrDefault(False) Then
                        Dim checkedSibling As RadioButton = FindCheckedRadioSibling(radio)
                        If checkedSibling IsNot Nothing Then Return checkedSibling
                    End If
                End If
                Return fe
            Next
            Return Nothing
        End Function

        Private Shared Function FindCheckedRadioSibling(radio As RadioButton) As RadioButton
            Dim groupHost As ItemsControl = FindAncestor(Of ItemsControl)(radio)
            If groupHost Is Nothing Then Return Nothing
            For Each candidate As RadioButton In VisibleDescendants(Of RadioButton)(groupHost)
                If candidate.IsChecked.GetValueOrDefault(False) AndAlso
                   candidate.Focusable AndAlso candidate.IsEnabled AndAlso
                   KeyboardNavigation.GetIsTabStop(candidate) AndAlso
                   String.Equals(candidate.GroupName, radio.GroupName, StringComparison.Ordinal) Then
                    Return candidate
                End If
            Next
            Return Nothing
        End Function

        Private Shared Function FindAncestor(Of T As DependencyObject)(start As DependencyObject) As T
            Dim cur As DependencyObject = start
            While cur IsNot Nothing
                Dim match As T = TryCast(cur, T)
                If match IsNot Nothing Then Return match
                cur = VisualTreeHelper.GetParent(cur)
            End While
            Return Nothing
        End Function

        Private Shared Iterator Function Descendants(Of T As DependencyObject)(root As DependencyObject) As IEnumerable(Of T)
            If root Is Nothing Then Return
            Dim count As Integer = VisualTreeHelper.GetChildrenCount(root)
            For i As Integer = 0 To count - 1
                Dim child As DependencyObject = VisualTreeHelper.GetChild(root, i)
                Dim match As T = TryCast(child, T)
                If match IsNot Nothing Then Yield match
                For Each nested As T In Descendants(Of T)(child)
                    Yield nested
                Next
            Next
        End Function

        Private Shared Iterator Function VisibleDescendants(Of T As DependencyObject)(root As DependencyObject) As IEnumerable(Of T)
            If root Is Nothing Then Return
            Dim count As Integer = VisualTreeHelper.GetChildrenCount(root)
            For i As Integer = 0 To count - 1
                Dim child As DependencyObject = VisualTreeHelper.GetChild(root, i)
                Dim ui As UIElement = TryCast(child, UIElement)
                If ui IsNot Nothing AndAlso ui.Visibility <> Visibility.Visible Then Continue For
                Dim match As T = TryCast(child, T)
                If match IsNot Nothing Then Yield match
                For Each nested As T In VisibleDescendants(Of T)(child)
                    Yield nested
                Next
            Next
        End Function

    End Class

End Namespace
