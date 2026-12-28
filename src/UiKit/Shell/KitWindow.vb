Imports System.ComponentModel
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Input
Imports System.Windows.Interop
Imports System.Windows.Media
Imports System.Windows.Threading
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Rows

Namespace Shell

    ''' <summary>A top-level kit window built from a WindowSpec. Not inheritable.</summary>
    Public NotInheritable Class KitWindow
        Inherits Window

        Private ReadOnly _spec As WindowSpec
        Private ReadOnly _host As IKitHost
        Private ReadOnly _startTicks As Long
        Private ReadOnly _sessionImpl As PageSession
        Private ReadOnly _placer As WindowPlacer
        Private ReadOnly _hasShell As Boolean
        Private ReadOnly _view As ShellView
        Private ReadOnly _rail As NavRail
        Private ReadOnly _pages As PageHost
        Private ReadOnly _memory As NavMemory
        Private ReadOnly _header As PageHeader
        Private ReadOnly _statusBand As StatusBand
        Private ReadOnly _searchBox As SearchBox
        Private ReadOnly _searchIndex As SearchIndex

        Private _ownerHandle As IntPtr = IntPtr.Zero
        Private _currentPageId As String
        Private _pageFailure As Exception
        Private _currentTree As NavTree
        Private _titleDetail As String
        Private _firstRendered As Boolean
        Private _inSearchMode As Boolean
        Private _subscribedBody As IPageBody
        Private _staleDraftBodies As New Dictionary(Of IPageBody, String)()   ' rebuilt when the draft ends
        Private _leaving As Boolean         ' a draft question is open or its apply runs
        Private _ownerClosing As Boolean    ' the Close in progress comes from a closing owner
        Private _hiddenToTray As Boolean
        Private _closed As Boolean
        Private _derivedRailWidth As Double
        Private _userRailWidthUnits As Integer
        Private _dragStartRailWidth As Double

        Public Sub New(spec As WindowSpec, host As IKitHost)
            If spec Is Nothing Then Throw New ArgumentNullException(NameOf(spec))
            If host Is Nothing Then Throw New ArgumentNullException(NameOf(host))

            _spec = spec
            _host = host
            _startTicks = host.TimingBegin()

            Title = If(spec.Title IsNot Nothing, KitText.PlainText(spec.Title.Invoke()), "")
            AutomationProperties.SetAutomationId(Me, spec.Id)
            UseLayoutRounding = True
            SnapsToDevicePixels = True
            TextOptions.SetTextFormattingMode(Me, TextFormattingMode.Display)

            ApplyLanguageSurface()
            SetResourceReference(FontSizeProperty, "Metric.Text")
            SetResourceReference(BackgroundProperty, "Theme.SurfaceWindow")
            SetResourceReference(ForegroundProperty, "Theme.TextPrimary")

            Dim m As Double = Math.Max(0.5, host.Metrics().Factor)
            MinWidth = spec.MinWidth * m
            MinHeight = spec.MinHeight * m
            Width = spec.DefaultWidth * m
            Height = spec.DefaultHeight * m

            _sessionImpl = New PageSession(Me, host)
            _placer = New WindowPlacer(Me, host)
            AddHandler ContentRendered, AddressOf OnContentRenderedInternal

            _hasShell = True

            If _hasShell Then
                Title = ShellRules.ComposeTitle(spec.Kind, Nothing, Nothing, If(spec.Title IsNot Nothing, spec.Title.Invoke(), ""))
                _derivedRailWidth = host.Metrics().RailDefaultWidth
                _view = New ShellView With {
                    .Kind = spec.Kind,
                    .RailWidth = _derivedRailWidth,
                    .NarrowBreakpoint = host.Metrics().DrawerBreakpoint,
                    .DrawerToggleName = If(host.Strings IsNot Nothing, host.Strings.NavigationName, "Navigation"),
                    .RailHandleName = ResolveRailHandleName(host.Strings)
                }
                AddHandler _view.ViewportWidthChanged, AddressOf OnViewViewportWidthChanged
                AddHandler _view.RailDragStarted, AddressOf OnRailDragStarted
                AddHandler _view.RailDragDelta, AddressOf OnRailDragDelta
                AddHandler _view.RailDragCompleted, AddressOf OnRailDragCompleted
                AddHandler _view.RailNudgeRequested, AddressOf OnRailNudgeRequested
                AddHandler _view.RailResetRequested, AddressOf OnRailResetRequested
                Content = _view

                _memory = New NavMemory(host, spec.ContextKey)
                AddHandler _memory.SaveDue, AddressOf OnMemorySaveDue
                _userRailWidthUnits = _memory.RailWidthUnits
                ApplyEffectiveRailWidth()

                _pages = New PageHost(Me, host, _sessionImpl)
                AddHandler _pages.Leaving, AddressOf OnPageLeaving
                AddHandler _pages.Shown, AddressOf OnPageShown

                If spec.Kind = WindowKind.Shell Then
                    _rail = New NavRail With {.IdentityHost = host}
                    If host.Strings IsNot Nothing Then
                        AutomationProperties.SetName(_rail, host.Strings.NavigationName)
                    End If
                    AddHandler _rail.PageRequested, AddressOf OnRailPageRequested
                    AddHandler _rail.JumpRequested, AddressOf OnRailJumpRequested
                    AddHandler _rail.HitRequested, AddressOf OnRailHitRequested
                    AddHandler _rail.SectionToggleRequested, AddressOf OnRailSectionToggleRequested
                    AddHandler _rail.SectionExpandRequested, AddressOf OnRailSectionExpandRequested
                    _view.Rail = _rail

                    If spec.Searchable Then
                        _searchIndex = New SearchIndex(host, KitApp.Catalog)
                        _searchBox = New SearchBox()
                        ApplySearchBoxStrings()
                        AddHandler _searchBox.QueryChanged, AddressOf OnSearchQueryChanged
                        AddHandler _searchBox.Committed, AddressOf OnSearchCommitted
                        AddHandler _searchBox.MoveToResults, AddressOf OnSearchMoveToResults
                        _view.Search = _searchBox
                    End If

                    RebuildRail()
                End If

                If spec.Kind = WindowKind.Shell OrElse spec.Kind = WindowKind.SinglePage Then
                    _header = New PageHeader()
                    _view.Header = _header
                End If

                _statusBand = New StatusBand()
                _statusBand.Bind(spec, _sessionImpl, host)
                _view.Status = _statusBand
            End If
        End Sub

        Public ReadOnly Property Spec As WindowSpec
            Get
                Return _spec
            End Get
        End Property

        Public ReadOnly Property Session As IPageSession
            Get
                Return _sessionImpl
            End Get
        End Property

        Public ReadOnly Property CurrentPageId As String
            Get
                Return If(_hasShell, _currentPageId, Nothing)
            End Get
        End Property

        Public ReadOnly Property IsNarrowMode As Boolean
            Get
                Return _view IsNot Nothing AndAlso _view.IsNarrowMode
            End Get
        End Property

        Public Property IsDrawerOpen As Boolean
            Get
                Return _view IsNot Nothing AndAlso _view.IsDrawerOpen
            End Get
            Set(value As Boolean)
                If _view IsNot Nothing Then _view.IsDrawerOpen = value
            End Set
        End Property

        Friend ReadOnly Property Host As IKitHost
            Get
                Return _host
            End Get
        End Property

        Friend ReadOnly Property HasShell As Boolean
            Get
                Return _hasShell
            End Get
        End Property

        Friend ReadOnly Property View As ShellView
            Get
                Return _view
            End Get
        End Property

        Friend ReadOnly Property Rail As NavRail
            Get
                Return _rail
            End Get
        End Property

        Friend ReadOnly Property DerivedRailWidth As Double
            Get
                Return _derivedRailWidth
            End Get
        End Property

        Friend ReadOnly Property UserRailWidthUnits As Integer
            Get
                Return _userRailWidthUnits
            End Get
        End Property

        Friend ReadOnly Property Pages As PageHost
            Get
                Return _pages
            End Get
        End Property

        ''' <summary>Why the last page the window tried to show did not open; Nothing when it opened.</summary>
        Friend ReadOnly Property PageFailure As Exception
            Get
                Return _pageFailure
            End Get
        End Property

        Friend ReadOnly Property Memory As NavMemory
            Get
                Return _memory
            End Get
        End Property

        Friend ReadOnly Property HeaderControl As PageHeader
            Get
                Return _header
            End Get
        End Property

        Friend ReadOnly Property StatusBandControl As StatusBand
            Get
                Return _statusBand
            End Get
        End Property

        Friend ReadOnly Property SearchBoxControl As SearchBox
            Get
                Return _searchBox
            End Get
        End Property

        Friend ReadOnly Property Placer As WindowPlacer
            Get
                Return _placer
            End Get
        End Property

        Friend Property OwnerHandle As IntPtr
            Get
                Return _ownerHandle
            End Get
            Set(value As IntPtr)
                Dim helper As New WindowInteropHelper(Me)
                If helper.Handle <> IntPtr.Zero Then
                    Throw New InvalidOperationException("OwnerHandle cannot be changed after the window handle exists.")
                End If
                _ownerHandle = value
                helper.Owner = value
            End Set
        End Property

        Friend Property ModalResult As Object

        ''' <summary>Goes to a page for a request that comes from outside the window (a wake, a command, a door).
        ''' It asks nothing: a draft stays pending on its page.</summary>
        Public Sub Navigate(pageId As String, Optional rowId As String = Nothing)
            If Not _hasShell Then Return
            NavigateInternal(pageId, rowId, force:=False)
        End Sub

        ''' <summary>A page change the user asked for (rail row, search hit, a page's own link): asks
        ''' WindowSpec.DraftQuestion when the open page holds a pending draft.</summary>
        Friend Sub UserNavigate(pageId As String, rowId As String)
            If Not _hasShell Then Return
            ' While a leave is under way only the open page may be revealed (a page's own apply may do that).
            If _leaving AndAlso Not String.Equals(ResolveTarget(CurrentTree(), pageId, force:=False),
                                                  _currentPageId, StringComparison.Ordinal) Then
                RestoreRail()
                Return
            End If

            Dim body As IPageBody = _pages.CurrentBody
            If _spec.DraftQuestion IsNot Nothing AndAlso body IsNot Nothing AndAlso body.HasPendingDraft Then
                Dim tree As NavTree = CurrentTree()
                Dim target As String = ResolveTarget(tree, pageId, force:=False)
                If target IsNot Nothing AndAlso Not String.Equals(target, _currentPageId, StringComparison.Ordinal) Then
                    Dim leftPage As DraftPage = DraftPageOf(tree, _currentPageId)
                    Dim leave As New DraftLeave(DraftLeaveKind.PageChange, New DraftPage() {leftPage}, leftPage)
                    Dim question As QuestionDialog = Nothing
                    If Not TryBuildDraftQuestion(leave, question) Then
                        RestoreRail()
                        Return
                    End If
                    If question IsNot Nothing Then
                        RestoreRail()
                        BeginLeave(leave, question, Sub() NavigateInternal(target, rowId, force:=False))
                        Return
                    End If
                End If
            End If

            NavigateInternal(pageId, rowId, force:=False)
        End Sub

        ''' <summary>Shows the draft question. Tests replace it; Nothing = the modal kit dialog.</summary>
        Friend Property DraftAsker As Func(Of QuestionDialog, Task(Of DialogOutcome))
        Friend Property WorkAreaReader As Func(Of IntPtr, Int32Rect) = AddressOf ShellNative.WorkAreaOf
        Friend Property DpiScaleReader As Func(Of IntPtr, Double) = AddressOf ShellNative.DpiScaleOf

        Friend Function ActiveLogicalWorkArea(refHwnd As IntPtr,
                                              Optional dpiScaleX As Double = 0.0,
                                              Optional dpiScaleY As Double = 0.0) As Size
            If refHwnd <> IntPtr.Zero Then
                Dim waReader As Func(Of IntPtr, Int32Rect) = If(WorkAreaReader, AddressOf ShellNative.WorkAreaOf)
                Dim px As Int32Rect = waReader.Invoke(refHwnd)
                Dim fallbackScale As Double = If(dpiScaleX > 0.0 AndAlso dpiScaleY > 0.0,
                                                 0.0,
                                                 If(DpiScaleReader, AddressOf ShellNative.DpiScaleOf).Invoke(refHwnd))
                Dim sx As Double = If(dpiScaleX > 0.0, dpiScaleX, fallbackScale)
                Dim sy As Double = If(dpiScaleY > 0.0, dpiScaleY, If(dpiScaleX > 0.0, dpiScaleX, fallbackScale))
                If px.Width > 0 AndAlso px.Height > 0 AndAlso sx > 0.0 AndAlso sy > 0.0 Then
                    Return New Size(px.Width / sx, px.Height / sy)
                End If
            End If
            Dim primary As Rect = SystemParameters.WorkArea
            If Not Double.IsNaN(primary.Width) AndAlso Not Double.IsInfinity(primary.Width) AndAlso primary.Width > 0.0 AndAlso
               Not Double.IsNaN(primary.Height) AndAlso Not Double.IsInfinity(primary.Height) AndAlso primary.Height > 0.0 Then
                Return New Size(primary.Width, primary.Height)
            End If
            Return Size.Empty
        End Function

        Friend Sub ApplyMinSizeLimits(refHwnd As IntPtr,
                                      Optional dpiScaleX As Double = 0.0,
                                      Optional dpiScaleY As Double = 0.0)
            Dim work As Size = ActiveLogicalWorkArea(refHwnd, dpiScaleX, dpiScaleY)
            Dim clamped As Size = ShellRules.ClampMinSize(_spec, _host.Metrics().Factor, work)
            MinWidth = clamped.Width
            MinHeight = clamped.Height
        End Sub

        Friend Sub RefreshMinSizeLimits()
            Dim hwnd As IntPtr = New WindowInteropHelper(Me).Handle
            Dim refHwnd As IntPtr = If(hwnd <> IntPtr.Zero, hwnd, _ownerHandle)
            ApplyMinSizeLimits(refHwnd)
        End Sub

        Friend Sub NotifyDpiChangedForTest(oldDpi As DpiScale, newDpi As DpiScale)
            OnDpiChanged(oldDpi, newDpi)
        End Sub

        Friend ReadOnly Property IsLeaving As Boolean
            Get
                Return _leaving
            End Get
        End Property

        Friend ReadOnly Property IsHiddenToTray As Boolean
            Get
                Return _hiddenToTray
            End Get
        End Property

        ''' <summary>Shows a window that a close hid to the tray.</summary>
        Friend Sub ShowFromTray()
            If _closed OrElse Not _hiddenToTray Then Return
            _hiddenToTray = False
            Show()
        End Sub

        ''' <summary>A close because the owner goes away: the tray hook is not asked.</summary>
        Friend Sub CloseForOwner()
            _ownerClosing = True
            Try
                Close()
            Finally
                _ownerClosing = False
            End Try
        End Sub

        Friend Sub RebuildRail(Optional forceRows As Boolean = False, Optional measureWidth As Boolean = True)
            If Not _hasShell OrElse _rail Is Nothing Then Return
            Dim tree As NavTree = If(_spec.Tree IsNot Nothing, _spec.Tree.Invoke(), Nothing)
            _currentTree = tree
            Dim allExpanded As IReadOnlyList(Of NavRailRow) = NavRailBuilder.Build(tree, _host.Parts, _host.Strings, KitApp.Catalog, expandAll:=True)
            Dim built As IReadOnlyList(Of NavRailRow) = NavRailBuilder.Build(tree, _host.Parts, _host.Strings, KitApp.Catalog, AddressOf SectionExpandedOf, expandAll:=False)
            Dim changed As Boolean = Not NavRailBuilder.SameRows(_rail.Rows, built)

            If Not forceRows AndAlso Not changed Then Return

            If Not _inSearchMode OrElse forceRows Then
                _rail.SetRows(built)
                _rail.OpenPageId = _currentPageId
                If measureWidth Then
                    UpdateDerivedRailWidth(ShellRules.RailWidth(_rail.MeasureWidest(allExpanded), _host.Metrics()))
                End If
            End If

            If measureWidth AndAlso changed AndAlso _searchIndex IsNot Nothing Then
                _searchIndex.Drop()
                If ShouldScheduleSearchIndex() Then
                    _searchIndex.Begin(tree, Dispatcher)
                End If
            End If

            If Not String.IsNullOrEmpty(_currentPageId) Then
                Dim drawn As IReadOnlyList(Of String) = NavRailBuilder.DrawnPageIds(allExpanded)
                If Not ContainsOrdinal(drawn, _currentPageId) Then
                    NavigateInternal(Nothing, Nothing, force:=False)
                End If
            End If
        End Sub

        Public Sub RefreshStatus()
            If Not _hasShell OrElse _statusBand Is Nothing Then Return
            _statusBand.Refresh()
        End Sub

        Friend Sub SetTitleDetail(text As String)
            If Not _hasShell Then Return
            _titleDetail = text
            UpdateWindowTitle()
        End Sub

        Friend Sub ApplyTheme()
            Dim hwnd As IntPtr = New WindowInteropHelper(Me).Handle
            If hwnd <> IntPtr.Zero Then
                _host.ApplyTitleBar(hwnd)
            End If
            ReevaluateComboBrushes(Me)
            If Not _hasShell Then Return
            _rail?.RefreshIdentityInks()
            If _header IsNot Nothing Then
                _header.RefreshState()
            End If
        End Sub

        ''' <summary>A live theme switch makes every combo box in the window read its style brushes again, so the box
        ''' never keeps the face of the previous theme (APP-STYLE section 2).</summary>
        Private Shared Sub ReevaluateComboBrushes(node As DependencyObject)
            If node Is Nothing Then Return
            Dim combo As System.Windows.Controls.ComboBox = TryCast(node, System.Windows.Controls.ComboBox)
            If combo IsNot Nothing Then
                combo.InvalidateProperty(System.Windows.Controls.Control.BackgroundProperty)
                combo.InvalidateProperty(System.Windows.Controls.Control.ForegroundProperty)
                combo.InvalidateProperty(System.Windows.Controls.Control.BorderBrushProperty)
            End If
            If TypeOf node Is System.Windows.Media.Visual OrElse TypeOf node Is System.Windows.Media.Media3D.Visual3D Then
                Dim count As Integer = System.Windows.Media.VisualTreeHelper.GetChildrenCount(node)
                For i As Integer = 0 To count - 1
                    ReevaluateComboBrushes(System.Windows.Media.VisualTreeHelper.GetChild(node, i))
                Next
            End If
        End Sub

        Friend Sub ApplyScale()
            RefreshMinSizeLimits()
            If Not _hasShell Then Return
            If _view IsNot Nothing Then
                _view.NarrowBreakpoint = _host.Metrics().DrawerBreakpoint
                ApplyEffectiveRailWidth()
            End If
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded,
                                   New Action(Sub()
                                                  If _rail IsNot Nothing AndAlso _view IsNot Nothing Then
                                                      Dim widthRows As IReadOnlyList(Of NavRailRow) = If(_currentTree IsNot Nothing,
                                                                                                         NavRailBuilder.Build(_currentTree, _host.Parts, _host.Strings, KitApp.Catalog, expandAll:=True),
                                                                                                         _rail.Rows)
                                                      UpdateDerivedRailWidth(ShellRules.RailWidth(_rail.MeasureWidest(widthRows), _host.Metrics()))
                                                  End If
                                                  _placer.ClampToWorkArea()
                                              End Sub))
        End Sub

        Friend Sub ApplyLanguage()
            ApplyLanguageSurface()
            If Not _hasShell Then
                If _spec.Title IsNot Nothing Then
                    Title = KitText.PlainText(_spec.Title.Invoke())
                End If
                Return
            End If

            ApplySearchBoxStrings()
            If _view IsNot Nothing AndAlso _host.Strings IsNot Nothing Then
                _view.DrawerToggleName = _host.Strings.NavigationName
                _view.RailHandleName = ResolveRailHandleName(_host.Strings)
            End If
            If _rail IsNot Nothing AndAlso _host.Strings IsNot Nothing Then
                AutomationProperties.SetName(_rail, _host.Strings.NavigationName)
            End If

            RebuildShell()
        End Sub

        ''' <summary>An installed part or a feature gate changed: the tree and the pages are built again.</summary>
        Friend Sub ApplyParts()
            If Not _hasShell OrElse _closed Then Return
            RebuildShell()
        End Sub

        ''' <summary>Drops every page without a draft, builds the tree again and shows the current page anew.</summary>
        Private Sub RebuildShell()
            If Not String.IsNullOrEmpty(_currentPageId) AndAlso _pages.CurrentBody IsNot Nothing Then
                _memory.Capture(_currentPageId, _pages.CurrentBody.CaptureState())
            End If

            _staleDraftBodies.Clear()
            For Each pair In _pages.BodiesWithDraft()
                _staleDraftBodies(pair.Value) = pair.Key
            Next
            _pages.DropCache(keepPendingDrafts:=True)

            If _searchBox IsNot Nothing Then
                _inSearchMode = False
                _searchBox.Clear()
            End If
            If _searchIndex IsNot Nothing Then
                _searchIndex.Drop()
            End If

            RebuildRail(forceRows:=True)
            If _searchIndex IsNot Nothing AndAlso _currentTree IsNot Nothing AndAlso ShouldScheduleSearchIndex() Then
                _searchIndex.Begin(_currentTree, Dispatcher)
            End If

            Dim target As String = _currentPageId
            NavigateInternal(target, Nothing, force:=True)
            UpdateWindowTitle()
            RefreshStatus()
        End Sub

        Protected Overrides Sub OnSourceInitialized(e As EventArgs)
            MyBase.OnSourceInitialized(e)
            Dim helper As New WindowInteropHelper(Me)
            Dim hwnd As IntPtr = helper.Handle
            If hwnd <> IntPtr.Zero Then
                If helper.Owner <> IntPtr.Zero Then ShowInTaskbar = False
                KitApp.Register(Me)
                Dim refHwnd As IntPtr = If(_ownerHandle <> IntPtr.Zero, _ownerHandle, hwnd)
                ApplyMinSizeLimits(refHwnd)
                _placer.ApplyAtSourceInitialized()
                ApplyMinSizeLimits(hwnd)
                _host.ApplyTitleBar(hwnd)
                If _spec.Modal Then
                    _host.PrepareDialog(hwnd, _ownerHandle)
                End If
                If _hasShell AndAlso String.IsNullOrEmpty(_currentPageId) Then
                    NavigateInternal(Nothing, Nothing, force:=False)
                End If
                _placer.Track()
            End If
        End Sub

        Protected Overrides Sub OnActivated(e As EventArgs)
            MyBase.OnActivated(e)
            If Not _hasShell Then Return
            _pages.SetWindowActive(WindowState <> WindowState.Minimized)
            RebuildRail()
            RefreshStatus()
        End Sub

        Protected Overrides Sub OnStateChanged(e As EventArgs)
            MyBase.OnStateChanged(e)
            If Not _hasShell Then Return
            _pages.SetWindowActive(WindowState <> WindowState.Minimized)
        End Sub

        Protected Overrides Sub OnClosing(e As CancelEventArgs)
            MyBase.OnClosing(e)
            If e.Cancel Then Return

            Dim forOwner As Boolean = _ownerClosing

            If RefusesClose(forOwner) Then
                e.Cancel = True
                ' A refused CloseWindow(result) must not be answered by a later close.
                ModalResult = Nothing
                Return
            End If

            If _hasShell AndAlso Not KitApp.IsClosingAll Then
                If _leaving Then
                    e.Cancel = True
                    Return
                End If
                Dim drafts = _pages.BodiesWithDraft()
                If drafts.Count > 0 Then
                    e.Cancel = True
                    LeaveForClose(drafts, forOwner)
                    Return
                End If
            End If

            If _hasShell Then
                If Not String.IsNullOrEmpty(_currentPageId) AndAlso _pages.CurrentBody IsNot Nothing Then
                    _memory.Capture(_currentPageId, _pages.CurrentBody.CaptureState())
                End If
                _memory.Flush()
            End If
            _placer.SaveNow()

            If HidesOnClose(forOwner) Then
                e.Cancel = True
                ' WPF refuses Hide while the window is closing.
                Dispatcher.BeginInvoke(New Action(AddressOf HideToTray))
            End If
        End Sub

        Protected Overrides Sub OnClosed(e As EventArgs)
            _closed = True
            _hiddenToTray = False
            _placer.StopTracking()
            DetachCurrentBodyEvents()
            _searchIndex?.Drop()
            _sessionImpl.Close()
            If _hasShell AndAlso _pages IsNot Nothing Then
                _pages.Close()
            End If
            KitApp.Unregister(Me)
            MyBase.OnClosed(e)
        End Sub

        Protected Overrides Sub OnKeyDown(e As KeyEventArgs)
            If _hasShell AndAlso ShellKeys.Handle(Me, e) Then
                e.Handled = True
                Return
            End If
            MyBase.OnKeyDown(e)
        End Sub

        Protected Overrides Sub OnDpiChanged(oldDpi As DpiScale, newDpi As DpiScale)
            MyBase.OnDpiChanged(oldDpi, newDpi)
            EditorHooks.ResetTextBoxLineMetrics(Me)
            Dim hwnd As IntPtr = New WindowInteropHelper(Me).Handle
            If hwnd <> IntPtr.Zero Then
                ApplyMinSizeLimits(hwnd, newDpi.DpiScaleX, newDpi.DpiScaleY)
            End If
            If Not _hasShell Then Return
            If _rail IsNot Nothing AndAlso _view IsNot Nothing Then
                Dim widthRows As IReadOnlyList(Of NavRailRow) = If(_currentTree IsNot Nothing,
                                                                   NavRailBuilder.Build(_currentTree, _host.Parts, _host.Strings, KitApp.Catalog, expandAll:=True),
                                                                   _rail.Rows)
                UpdateDerivedRailWidth(ShellRules.RailWidth(_rail.MeasureWidest(widthRows), _host.Metrics()))
            End If
        End Sub

        Private Function CurrentTree() As NavTree
            _currentTree = If(_currentTree, If(_spec.Tree IsNot Nothing, _spec.Tree.Invoke(), Nothing))
            Return _currentTree
        End Function

        ''' <summary>The page a request opens, or Nothing when it opens none.</summary>
        Private Function ResolveTarget(tree As NavTree, pageId As String, force As Boolean) As String
            Dim built As IReadOnlyList(Of NavRailRow) = NavRailBuilder.Build(tree, _host.Parts, _host.Strings, KitApp.Catalog, expandAll:=True)
            Dim drawn As IReadOnlyList(Of String) = NavRailBuilder.DrawnPageIds(built)

            If Not String.IsNullOrEmpty(pageId) AndAlso Not String.IsNullOrEmpty(_currentPageId) AndAlso Not force Then
                Dim mappedReq As String = ShellRules.[Alias](pageId, _spec.Aliases)
                If Not ContainsOrdinal(drawn, mappedReq) Then
                    Return Nothing
                End If
            End If

            Dim remembered As String = If(String.IsNullOrEmpty(pageId) AndAlso _memory IsNot Nothing, _memory.LastPageId, Nothing)
            Dim target As String = ShellRules.ResolvePage(pageId, remembered, _spec.FirstPage, drawn, _spec.Aliases)
            Return If(String.IsNullOrEmpty(target), Nothing, target)
        End Function

        Private Sub RestoreRail()
            If _rail IsNot Nothing AndAlso Not _inSearchMode Then _rail.RestoreOpenPage(_currentPageId)
        End Sub

        Private Shared Function DraftPageOf(tree As NavTree, pageId As String) As DraftPage
            Dim page As PageNode = NavRailBuilder.FindPage(tree, pageId)
            Dim caption As String = If(page IsNot Nothing, ShellRules.PlainCaption(page.Caption), Nothing)
            Return New DraftPage(pageId, If(String.IsNullOrEmpty(caption), pageId, caption))
        End Function

        ''' <summary>False = the delegate failed and the user stays where they are.</summary>
        Private Function TryBuildDraftQuestion(leave As DraftLeave, ByRef question As QuestionDialog) As Boolean
            question = Nothing
            If _spec.DraftQuestion Is Nothing Then Return True
            Try
                question = _spec.DraftQuestion.Invoke(leave)
                Return True
            Catch ex As Exception
                ReportLeaveFailure(ex)
                Return False
            End Try
        End Function

        Private Sub ReportLeaveFailure(ex As Exception)
            System.Diagnostics.Trace.TraceError("Window {0}: draft question: {1}: {2}", _spec.Id, ex.GetType().Name, ex.Message)
            Dim msg As String = If(_host.Strings IsNot Nothing, _host.Strings.CommandFailed, "CommandFailed")
            _sessionImpl.Notify(msg, Tone.Danger)
        End Sub

        Private Sub LeaveForClose(drafts As IReadOnlyList(Of KeyValuePair(Of String, IPageBody)), forOwner As Boolean)
            Dim tree As NavTree = CurrentTree()
            Dim pending As New List(Of String)()
            For Each pair In drafts
                pending.Add(pair.Key)
            Next

            ' Rail order; a page that is no longer drawn comes last.
            Dim pages As New List(Of DraftPage)()
            Dim rows As IReadOnlyList(Of NavRailRow) = NavRailBuilder.Build(tree, _host.Parts, _host.Strings, KitApp.Catalog)
            For Each id As String In NavRailBuilder.DrawnPageIds(rows)
                If pending.Remove(id) Then pages.Add(DraftPageOf(tree, id))
            Next
            For Each id As String In pending
                pages.Add(DraftPageOf(tree, id))
            Next

            Dim leave As New DraftLeave(DraftLeaveKind.Close, pages, DraftPageOf(tree, _currentPageId))
            Dim question As QuestionDialog = Nothing
            If Not TryBuildDraftQuestion(leave, question) Then Return
            If question IsNot Nothing Then
                BeginLeave(leave, question, Sub()
                                                If forOwner Then
                                                    CloseForOwner()
                                                Else
                                                    Close()
                                                End If
                                            End Sub)
                Return
            End If

            Dim firstDraftPageId As String = drafts(0).Key
            Dispatcher.BeginInvoke(
                New Action(Sub()
                               Navigate(firstDraftPageId)
                               Dim msg As String = If(_host.Strings IsNot Nothing, _host.Strings.Pending, "Pending")
                               _sessionImpl.Notify(msg, Tone.Warning)
                           End Sub))
        End Sub

        ''' <summary>Asks outside the event that raised the leave; user navigation and close wait until it ends.</summary>
        Private Sub BeginLeave(leave As DraftLeave, question As QuestionDialog, [resume] As Action)
            _leaving = True
            Dispatcher.BeginInvoke(New Action(Async Sub() Await RunLeaveAsync(leave, question, [resume])))
        End Sub

        Private Async Function RunLeaveAsync(leave As DraftLeave, question As QuestionDialog, [resume] As Action) As Task
            Dim proceed As Boolean = False
            Try
                If _closed Then Return
                If WindowState = WindowState.Minimized Then SystemCommands.RestoreWindow(Me)

                Dim ask As Func(Of QuestionDialog, Task(Of DialogOutcome)) = DraftAsker
                If ask Is Nothing Then ask = Function(q) Global.Sza.UiKit.Dialogs.KitDialogs.ShowAsync(Me, q)
                Dim outcome As DialogOutcome = Await ask.Invoke(question)
                If _closed Then Return

                Select Case outcome?.AnswerId
                    Case "apply"
                        proceed = Await ApplyLeaveAsync(leave.Pages)
                    Case "discard"
                        For Each page As DraftPage In leave.Pages
                            DraftBodyOf(page.Id)?.DiscardDrafts()
                        Next
                        proceed = True
                End Select
            Catch ex As Exception
                proceed = False
                If Not _closed Then ReportLeaveFailure(ex)
            Finally
                _leaving = False
            End Try

            If proceed AndAlso Not _closed Then [resume].Invoke()
        End Function

        ''' <summary>Applies page by page, each one shown while it applies. False = a page refused: it stays open
        ''' with the rows its draft session revealed.</summary>
        Private Async Function ApplyLeaveAsync(pages As IReadOnlyList(Of DraftPage)) As Task(Of Boolean)
            For Each page As DraftPage In pages
                Dim body As IPageBody = DraftBodyOf(page.Id)
                If body Is Nothing Then Continue For

                NavigateInternal(page.Id, Nothing, force:=False)
                Dim applied As Boolean = Await body.ApplyDraftsAsync()
                If _closed Then Return False
                If Not applied OrElse body.HasPendingDraft Then
                    NavigateInternal(page.Id, Nothing, force:=False)
                    Return False
                End If
            Next
            Return True
        End Function

        Private Function DraftBodyOf(pageId As String) As IPageBody
            For Each pair In _pages.BodiesWithDraft()
                If String.Equals(pair.Key, pageId, StringComparison.Ordinal) Then Return pair.Value
            Next
            Return Nothing
        End Function

        Private Function RefusesClose(forOwner As Boolean) As Boolean
            If forOwner OrElse KitApp.IsClosingAll OrElse Dispatcher.HasShutdownStarted OrElse _spec.MayClose Is Nothing Then Return False
            Try
                Return Not _spec.MayClose.Invoke()
            Catch ex As Exception
                System.Diagnostics.Trace.TraceError("Window {0}: may close: {1}: {2}", _spec.Id, ex.GetType().Name, ex.Message)
                Return False
            End Try
        End Function

        Private Function HidesOnClose(forOwner As Boolean) As Boolean
            If forOwner OrElse KitApp.IsClosingAll OrElse _spec.Modal OrElse _spec.CloseToTray Is Nothing Then Return False
            Try
                Return _spec.CloseToTray.Invoke()
            Catch ex As Exception
                System.Diagnostics.Trace.TraceError("Window {0}: close to tray: {1}: {2}", _spec.Id, ex.GetType().Name, ex.Message)
                Return False
            End Try
        End Function

        Private Sub HideToTray()
            If _closed Then Return
            _hiddenToTray = True
            If _hasShell Then _pages.SetWindowActive(False)
            Hide()
        End Sub

        Private Sub NavigateInternal(pageId As String, rowId As String, force As Boolean)
            Dim tree As NavTree = CurrentTree()
            Dim target As String = ResolveTarget(tree, pageId, force)
            If target Is Nothing Then Return

            If force OrElse Not String.Equals(target, _currentPageId, StringComparison.Ordinal) OrElse _pages.CurrentBody Is Nothing Then
                Dim page As PageNode = NavRailBuilder.FindPage(tree, target)
                If page Is Nothing Then Return
                Dim state As PageState = If(_memory IsNot Nothing, _memory.PageStateOf(target), Nothing)
                _pageFailure = Nothing
                Try
                    _pages.Show(page, state)
                Catch ex As Exception
                    _pageFailure = ex
                    System.Diagnostics.Trace.TraceWarning("Window {0}: page {1} failed: {2}", _spec.Id, target, ex.GetType().Name)
                    Dim msg As String = If(_host.Strings IsNot Nothing, _host.Strings.CommandFailed, "CommandFailed")
                    _sessionImpl.Notify(msg, Tone.Danger)
                    Return
                End Try

                _currentPageId = target
                If _memory IsNot Nothing Then _memory.LastPageId = target
                EnsureSectionExpanded(tree, target)
                If _rail IsNot Nothing Then _rail.OpenPageId = target
                UpdateWindowTitle()
                If Not force Then
                    RebuildRail()
                Else
                    RebuildRail(forceRows:=True, measureWidth:=False)
                End If
            ElseIf EnsureSectionExpanded(tree, target) Then
                RebuildRail(forceRows:=True, measureWidth:=False)
            End If

            If Not String.IsNullOrEmpty(rowId) AndAlso _pages.CurrentBody IsNot Nothing Then
                Dim mappedRow As String = ShellRules.[Alias](rowId, _spec.Aliases)
                _pages.CurrentBody.Reveal(mappedRow)
            End If
        End Sub

        Private Sub ApplyLanguageSurface()
            KitLanguageSurface.Apply(Me, _host)
        End Sub

        Private Sub ApplySearchBoxStrings()
            If _searchBox Is Nothing OrElse _host.Strings Is Nothing Then Return
            _searchBox.Prompt = _host.Strings.SearchPrompt
            _searchBox.ClearName = _host.Strings.ClearSearch
            AutomationProperties.SetName(_searchBox, _host.Strings.Search)
        End Sub

        Private Sub UpdateWindowTitle()
            Dim baseTitle As String = If(_spec.Title IsNot Nothing, _spec.Title.Invoke(), "")
            Dim pageCaption As String = If(_pages IsNot Nothing AndAlso _pages.CurrentPage IsNot Nothing, _pages.CurrentPage.Caption, Nothing)
            Title = ShellRules.ComposeTitle(_spec.Kind, pageCaption, _titleDetail, baseTitle)
        End Sub

        Private Sub OnContentRenderedInternal(sender As Object, e As EventArgs)
            If _firstRendered Then Return
            _firstRendered = True
            Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle,
                                   New Action(Sub()
                                                  _host.TimingComplete(_spec.Id, KitTimingKind.FirstVisit, _startTicks)
                                                  If _hasShell AndAlso _searchIndex IsNot Nothing AndAlso _currentTree IsNot Nothing AndAlso Not _searchIndex.IsComplete AndAlso ShouldScheduleSearchIndex() Then
                                                      _searchIndex.Begin(_currentTree, Dispatcher)
                                                  End If
                                              End Sub))
        End Sub

        Private Sub OnRailPageRequested(sender As Object, e As NavRailEventArgs)
            If e IsNot Nothing AndAlso e.Row IsNot Nothing Then
                UserNavigate(e.Row.Id, Nothing)
            End If
            If _view IsNot Nothing AndAlso _view.IsNarrowMode Then _view.CloseDrawer()
        End Sub

        Private Sub OnRailJumpRequested(sender As Object, e As NavRailEventArgs)
            If e Is Nothing OrElse e.Row Is Nothing Then Return
            Dim jump As JumpNode = TryCast(e.Row.Entry, JumpNode)
            If jump Is Nothing OrElse jump.Open Is Nothing Then Return
            Try
                jump.Open.Invoke(_sessionImpl)
            Catch
                Dim msg As String = If(_host.Strings IsNot Nothing, _host.Strings.CommandFailed, "CommandFailed")
                _sessionImpl.Notify(msg, Tone.Danger)
            End Try
            If _view IsNot Nothing AndAlso _view.IsNarrowMode Then _view.CloseDrawer()
        End Sub

        Private Function SectionExpandedOf(sectionId As String) As Boolean?
            If _memory Is Nothing Then Return Nothing
            Return _memory.SectionExpandedOf(sectionId)
        End Function

        Private Function EnsureSectionExpanded(tree As NavTree, pageId As String) As Boolean
            If tree Is Nothing OrElse tree.Sections Is Nothing OrElse String.IsNullOrEmpty(pageId) OrElse _memory Is Nothing Then
                Return False
            End If
            Dim secId As String = NavRailBuilder.SectionIdOfPage(tree, pageId)
            If String.IsNullOrEmpty(secId) Then Return False
            Dim targetSection As NavSection = Nothing
            For Each sec As NavSection In tree.Sections
                If sec IsNot Nothing AndAlso String.Equals(sec.Id, secId, StringComparison.Ordinal) Then
                    targetSection = sec
                    Exit For
                End If
            Next
            If targetSection Is Nothing OrElse String.IsNullOrEmpty(targetSection.Caption) OrElse Not targetSection.Collapsible Then
                Return False
            End If
            Dim remembered As Boolean? = _memory.SectionExpandedOf(secId)
            Dim currentlyExpanded As Boolean = If(remembered.HasValue, remembered.Value, targetSection.InitiallyOpen)
            If currentlyExpanded Then Return False
            _memory.SetSectionExpanded(secId, True)
            Return True
        End Function

        Private Sub OnRailSectionToggleRequested(sender As Object, e As NavRailEventArgs)
            If e Is Nothing OrElse e.Row Is Nothing OrElse _memory Is Nothing Then Return
            _memory.SetSectionExpanded(e.Row.Id, Not e.Row.IsExpanded)
            RebuildRail(forceRows:=True, measureWidth:=False)
        End Sub

        Private Sub OnRailSectionExpandRequested(sender As Object, e As NavRailSectionExpandEventArgs)
            If e Is Nothing OrElse e.Row Is Nothing OrElse _memory Is Nothing Then Return
            _memory.SetSectionExpanded(e.Row.Id, e.Expanded)
            RebuildRail(forceRows:=True, measureWidth:=False)
        End Sub

        Private Sub OnRailHitRequested(sender As Object, e As NavRailEventArgs)
            If e Is Nothing OrElse e.Row Is Nothing OrElse e.Row.Hit Is Nothing Then Return
            Dim hit As SearchHit = e.Row.Hit
            If hit.Jump IsNot Nothing Then
                If hit.Jump.Open IsNot Nothing Then
                    Try
                        hit.Jump.Open.Invoke(_sessionImpl)
                    Catch
                        Dim msg As String = If(_host.Strings IsNot Nothing, _host.Strings.CommandFailed, "CommandFailed")
                        _sessionImpl.Notify(msg, Tone.Danger)
                    End Try
                End If
            Else
                Dim targetRow As String = If(Not String.IsNullOrEmpty(hit.RowId), hit.RowId, hit.GroupId)
                Dim isPageHit As Boolean = String.IsNullOrEmpty(targetRow)
                ' A page hit opens on the first row of that page the query also matches (FMSWIN-1217).
                If isPageHit AndAlso _searchIndex IsNot Nothing AndAlso _searchBox IsNot Nothing Then
                    targetRow = _searchIndex.Find(_searchBox.Text, Integer.MaxValue).
                        FirstOrDefault(Function(h) Not String.IsNullOrEmpty(h.RowId) AndAlso
                                                   String.Equals(h.PageId, hit.PageId, StringComparison.Ordinal))?.RowId
                End If
                UserNavigate(hit.PageId, targetRow)
                If isPageHit AndAlso String.IsNullOrEmpty(targetRow) AndAlso
                   String.Equals(_currentPageId, hit.PageId, StringComparison.Ordinal) Then
                    TryCast(_pages.CurrentBody, Rows.SettingsPageBody)?.RevealFirstEditor()
                End If
            End If

            If _searchBox IsNot Nothing Then
                _searchBox.Clear()
            End If
            If _view IsNot Nothing AndAlso _view.IsNarrowMode Then _view.CloseDrawer()
        End Sub

        Private Function ShouldScheduleSearchIndex() As Boolean
            If _closed OrElse _searchIndex Is Nothing Then Return False
            Dim sceneHost As Probe.SceneHost = TryCast(_host, Probe.SceneHost)
            Return sceneHost Is Nothing OrElse Not sceneHost.Headless
        End Function

        Private Sub OnSearchQueryChanged(sender As Object, e As EventArgs)
            If _searchBox Is Nothing OrElse _searchIndex Is Nothing OrElse _rail Is Nothing Then Return
            Dim q As String = _searchBox.Text
            If String.IsNullOrWhiteSpace(q) Then
                _inSearchMode = False
                RebuildRail(forceRows:=True)
                _rail.OpenPageId = _currentPageId
                Return
            End If

            _inSearchMode = True
            If Not _searchIndex.IsComplete AndAlso _searchIndex.Count = 0 AndAlso _currentTree IsNot Nothing Then
                _searchIndex.Begin(_currentTree, Nothing)
            End If
            Dim hits As IReadOnlyList(Of SearchHit) = _searchIndex.Find(q, 50)
            Dim rows As IReadOnlyList(Of NavRailRow) = _searchIndex.ToRows(hits, q)
            _rail.SetRows(rows)
            _rail.SelectFirstSelectable()
        End Sub

        Private Sub OnSearchCommitted(sender As Object, e As EventArgs)
            If _rail IsNot Nothing AndAlso _inSearchMode Then
                _rail.ActivateSelectedHit()
            End If
        End Sub

        Private Sub OnSearchMoveToResults(sender As Object, e As EventArgs)
            If _rail IsNot Nothing AndAlso _inSearchMode Then
                _rail.FocusSelectedRow()
            End If
        End Sub

        Private Sub OnPageLeaving(pageId As String, body As IPageBody)
            DetachCurrentBodyEvents()
            If _memory IsNot Nothing AndAlso body IsNot Nothing Then
                _memory.Capture(pageId, body.CaptureState())
            End If
        End Sub

        Private Sub OnPageShown(page As PageNode, content As PageContent, body As IPageBody)
            DetachCurrentBodyEvents()
            _subscribedBody = body
            If _subscribedBody IsNot Nothing Then
                AddHandler _subscribedBody.StateChanged, AddressOf OnCurrentBodyStateChanged
            End If
            If _header IsNot Nothing Then
                _header.SetPage(page, content, body, _sessionImpl, _host, _spec)
            End If
            RefreshStatus()
        End Sub

        Private Sub OnCurrentBodyStateChanged(sender As Object, e As EventArgs)
            If _header IsNot Nothing Then
                _header.RefreshState()
            End If
            RefreshStatus()
            If _memory IsNot Nothing Then
                _memory.Touch()
            End If

            Dim body As IPageBody = TryCast(sender, IPageBody)
            If body IsNot Nothing AndAlso Not body.HasPendingDraft Then
                Dim deferredPageId As String = Nothing
                If _staleDraftBodies.TryGetValue(body, deferredPageId) Then
                    _staleDraftBodies.Remove(body)
                    _pages.DropCachedPage(deferredPageId)
                    If String.Equals(deferredPageId, _currentPageId, StringComparison.Ordinal) Then
                        NavigateInternal(deferredPageId, Nothing, force:=True)
                    End If
                End If
            End If
        End Sub

        Private Sub DetachCurrentBodyEvents()
            If _subscribedBody IsNot Nothing Then
                RemoveHandler _subscribedBody.StateChanged, AddressOf OnCurrentBodyStateChanged
                _subscribedBody = Nothing
            End If
        End Sub

        Private Sub OnMemorySaveDue(sender As Object, e As EventArgs)
            If Not String.IsNullOrEmpty(_currentPageId) AndAlso _pages IsNot Nothing AndAlso _pages.CurrentBody IsNot Nothing Then
                _memory.Capture(_currentPageId, _pages.CurrentBody.CaptureState())
            End If
        End Sub

        Private Shared Function ResolveRailHandleName(strings As IKitStrings) As String
            Dim railStrings As IKitRailStrings = TryCast(strings, IKitRailStrings)
            If railStrings IsNot Nothing AndAlso Not String.IsNullOrEmpty(railStrings.RailResizeName) Then
                Return railStrings.RailResizeName
            End If
            If strings IsNot Nothing AndAlso Not String.IsNullOrEmpty(strings.NavigationName) Then
                Return strings.NavigationName
            End If
            Return "Width of the section list"
        End Function

        Private Sub UpdateDerivedRailWidth(derived As Double)
            _derivedRailWidth = derived
            ApplyEffectiveRailWidth()
        End Sub

        Private Sub ApplyEffectiveRailWidth()
            If _view Is Nothing OrElse _spec.Kind <> WindowKind.Shell Then Return
            Dim target As Double = ShellRules.EffectiveRailWidth(_userRailWidthUnits, _derivedRailWidth, _view.ActualWidth, _host.Metrics())
            If Math.Abs(_view.RailWidth - target) > 0.01 Then
                _view.RailWidth = target
            End If
        End Sub

        Private Sub OnViewViewportWidthChanged(sender As Object, e As EventArgs)
            ApplyEffectiveRailWidth()
        End Sub

        Private Sub OnRailDragStarted(sender As Object, e As EventArgs)
            If _view Is Nothing Then Return
            _dragStartRailWidth = _view.RailWidth
        End Sub

        Private Sub OnRailDragDelta(sender As Object, e As RailDragEventArgs)
            If _view Is Nothing OrElse e Is Nothing OrElse _view.IsNarrowMode Then Return
            Dim target As Double = _dragStartRailWidth + e.TotalDelta
            _userRailWidthUnits = ShellRules.RailWidthToUnits(target, _view.ActualWidth, _host.Metrics())
            ApplyEffectiveRailWidth()
        End Sub

        Private Sub OnRailDragCompleted(sender As Object, e As RailDragCompletedEventArgs)
            If e Is Nothing OrElse Not e.Moved Then Return
            If _memory IsNot Nothing Then
                _memory.RailWidthUnits = _userRailWidthUnits
            End If
        End Sub

        Private Sub OnRailNudgeRequested(sender As Object, e As RailNudgeEventArgs)
            If _view Is Nothing OrElse e Is Nothing OrElse _view.IsNarrowMode Then Return
            Dim m As KitMetrics = _host.Metrics()
            Dim f As Double = Math.Max(0.5, m.Factor)
            Dim target As Double = _view.RailWidth + e.DeltaUnits * f
            _userRailWidthUnits = ShellRules.RailWidthToUnits(target, _view.ActualWidth, m)
            ApplyEffectiveRailWidth()
            If _memory IsNot Nothing Then
                _memory.RailWidthUnits = _userRailWidthUnits
            End If
        End Sub

        Private Sub OnRailResetRequested(sender As Object, e As EventArgs)
            If _view Is Nothing OrElse _view.IsNarrowMode Then Return
            _userRailWidthUnits = 0
            ApplyEffectiveRailWidth()
            If _memory IsNot Nothing Then
                _memory.RailWidthUnits = 0
            End If
        End Sub

        Private Shared Function ContainsOrdinal(list As IReadOnlyList(Of String), value As String) As Boolean
            If list Is Nothing OrElse String.IsNullOrEmpty(value) Then Return False
            For Each item As String In list
                If String.Equals(item, value, StringComparison.Ordinal) Then Return True
            Next
            Return False
        End Function

    End Class

End Namespace
