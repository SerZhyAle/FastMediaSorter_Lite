#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Input
Imports Fms.UiKit.Controls
Imports Fms.UiKit.Host
Imports Fms.UiKit.Model
Imports Fms.UiKit.Rows

''' <summary>One pane of window <c>files</c> (slice 23-Q): the path bar with the name filter, the list and the pane's
''' status line. Focus or a press anywhere inside makes the pane active.</summary>
Friend NotInheritable Class FilePanelPaneView
    Inherits Grid

    Private ReadOnly _ctx As ViewerPageContext
    Private ReadOnly _session As IPageSession
    Private ReadOnly _pane As PaneModel
    Private ReadOnly _pathRow As Grid
    Private ReadOnly _pathHost As ContentControl
    Private ReadOnly _listHost As ContentControl
    Private ReadOnly _statusText As TextBlock
    Private ReadOnly _filterBox As TextBox
    Private ReadOnly _filterHint As TextBlock

    Private _pathBar As KitPathBar
    Private _list As KitList

    Friend Sub New(ctx As ViewerPageContext, session As IPageSession, pane As PaneModel, metrics As KitMetrics)
        _ctx = ctx
        _session = session
        _pane = pane
        Name = "files_pane_" & pane.Id
        AutomationProperties.SetAutomationId(Me, "files.pane." & pane.Id)
        RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto})
        RowDefinitions.Add(New RowDefinition With {.Height = New GridLength(1.0, GridUnitType.Star)})
        RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto})

        _pathRow = New Grid()
        _pathRow.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(2.0, GridUnitType.Star)})
        _pathRow.ColumnDefinitions.Add(New ColumnDefinition With {
            .Width = New GridLength(1.0, GridUnitType.Star), .MaxWidth = metrics.FilterWidth})
        _pathHost = New ContentControl With {.Focusable = False}
        RowHelp.SetAnchor(_pathHost, "txt_Manager_Address")
        _pathRow.Children.Add(_pathHost)

        _filterHint = New TextBlock With {
            .Text = Localization.T("Фильтр по имени"),
            .VerticalAlignment = VerticalAlignment.Center,
            .TextTrimming = TextTrimming.CharacterEllipsis,
            .Margin = New Thickness(metrics.ToolbarPadX, 0, metrics.ToolbarPadX, 0),
            .IsHitTestVisible = False
        }
        _filterHint.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
        ' A hint drawn inside the empty box; in a narrow pane it ends in an ellipsis and the box's tooltip says it whole.
        Fms.UiKit.Probe.ProbeHint.SetAllow(_filterHint, Fms.UiKit.Probe.ProbeAllow.Overlap Or Fms.UiKit.Probe.ProbeAllow.Trim)
        _filterBox = New TextBox With {
            .Name = "files_pane_" & pane.Id & "_filter",
            .Height = metrics.ControlHeight,
            .VerticalContentAlignment = VerticalAlignment.Center
        }
        _filterBox.SetResourceReference(StyleProperty, "Kit.TextBox")
        AutomationProperties.SetAutomationId(_filterBox, "files.pane." & pane.Id & ".filter")
        AutomationProperties.SetName(_filterBox, Localization.T("Фильтр"))
        _filterBox.ToolTip = Localization.T("Фильтр по имени")
        AddHandler _filterBox.TextChanged, AddressOf OnFilterTextChanged
        AddHandler _filterBox.PreviewKeyDown, AddressOf OnFilterKeyDown
        Dim filterCell As New Grid With {.Margin = New Thickness(metrics.ToolbarGap, 0, metrics.ToolbarGap, 0),
                                         .VerticalAlignment = VerticalAlignment.Center}
        filterCell.Children.Add(_filterBox)
        filterCell.Children.Add(_filterHint)
        Grid.SetColumn(filterCell, 1)
        _pathRow.Children.Add(filterCell)
        Children.Add(_pathRow)

        _listHost = New ContentControl With {.Focusable = False}
        Grid.SetRow(_listHost, 1)
        Children.Add(_listHost)

        _statusText = New TextBlock With {
            .Name = "files_pane_" & pane.Id & "_status",
            .TextTrimming = TextTrimming.CharacterEllipsis,
            .VerticalAlignment = VerticalAlignment.Center
        }
        _statusText.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
        AutomationProperties.SetAutomationId(_statusText, "files.pane." & pane.Id & ".status")
        Dim statusBorder As New Border With {
            .Child = _statusText,
            .Padding = New Thickness(Math.Round(metrics.Gap), Math.Round(metrics.GroupGap), Math.Round(metrics.Gap), Math.Round(metrics.GroupGap))
        }
        statusBorder.SetResourceReference(Border.BackgroundProperty, "Theme.SurfaceCard")
        statusBorder.SetResourceReference(Border.BorderBrushProperty, "Theme.Border")
        statusBorder.SetResourceReference(Border.BorderThicknessProperty, "Metric.BorderThickness.Top")
        Grid.SetRow(statusBorder, 2)
        Children.Add(statusBorder)

        RebuildPathBar()
        pane.BindPathRefresh(Sub() RebuildPathBar())
        pane.BindStatus(Sub(text) _statusText.Text = If(text, ""))
        pane.BindFilter(Sub() OnFilterShown())
        OnFilterShown()

        AddHandler GotKeyboardFocus, Sub(sender, e) _ctx.Panel.SetActive(_pane)
        AddHandler PreviewMouseDown, Sub(sender, e) _ctx.Panel.SetActive(_pane)
        ' The kit asks the list's own rows; the space around them is the pane's folder.
        FilePanelDropTarget.Wire(Me, _ctx.Panel, Function(e) _ctx.Panel.PaneDrop(_pane, e.Data), leaveRows:=True)
    End Sub

    Friend ReadOnly Property Pane As PaneModel
        Get
            Return _pane
        End Get
    End Property

    Friend ReadOnly Property List As KitList
        Get
            Return _list
        End Get
    End Property

    Friend ReadOnly Property ListHost As FrameworkElement
        Get
            Return _listHost
        End Get
    End Property

    Friend ReadOnly Property PathRow As FrameworkElement
        Get
            Return _pathRow
        End Get
    End Property

    Friend Sub EditPath()
        _pathBar?.Edit()
    End Sub

    Friend Sub FocusFilter()
        _filterBox.Focus()
        _filterBox.SelectAll()
    End Sub

    Friend Sub RebuildPathBar()
        Dim bar As New KitPathBar(New PathBarSpec(Function() _pane.Crumbs(), Function(typed) _pane.GoAsync(typed)) With {
            .Siblings = Function(crumbPath, ct) _pane.SiblingsAsync(crumbPath, ct),
            .EditText = Function() _pane.AddressText()
        }) With {
            .Name = "files_pane_" & _pane.Id & "_path"
        }
        RowHelp.SetAnchor(bar, "txt_Manager_Address")
        _pathBar = bar
        _pathHost.Content = bar
    End Sub

    Friend Sub RebuildList(allColumns As Boolean)
        If _list IsNot Nothing Then
            RemoveHandler _list.Activated, AddressOf OnListActivated
            RemoveHandler _list.CursorChanged, AddressOf OnListChanged
            RemoveHandler _list.Selection.Changed, AddressOf OnListChanged
        End If
        Dim stateId As String = If(allColumns OrElse _ctx.Panel.IsProbe, Nothing, "files.pane." & _pane.Id)
        Dim spec = FilePanelWindow.PaneList(_ctx, _pane, allColumns)
        Dim list As New KitList(spec, _session, stateId) With {
            .Name = "files_pane_" & _pane.Id & "_list"
        }
        AutomationProperties.SetName(list, Localization.T("Файлы"))
        AddHandler list.Activated, AddressOf OnListActivated
        AddHandler list.CursorChanged, AddressOf OnListChanged
        AddHandler list.Selection.Changed, AddressOf OnListChanged
        _list = list
        _pane.BindListRefresh(Function() list.RefreshAsync())
        _pane.BindList(Sub() SelectAllRows(), Sub(key) list.BeginEdit(key, "col.name"))
        _pane.BindSelection(Sub() UpdateSelection(), Sub() ClearRows())
        _pane.BindReveal(Sub() RevealCurrent(), Sub() _list?.ResetSelection())
        _pane.BindView(Sub()
                           spec.DefaultPresentation = FilePanelView.PresentationOf(_pane.ViewMode)
                           list.Presentation = spec.DefaultPresentation
                       End Sub,
                       Function(id) list.IsColumnVisible(id),
                       Sub(id, visible) list.SetColumnVisible(id, visible),
                       Sub() list.ShowUnsorted(),
                       Sub() RebuildTiles(list))
        _pane.BindSort(Sub(columnId, descending) list.ShowSort(columnId, descending))
        _listHost.Content = list
        Dim unused = ShowFirstRowsAsync(list)
    End Sub

    ''' <summary>The rows load off this thread: whatever acts on them waits for them.</summary>
    Private Async Function ShowFirstRowsAsync(list As KitList) As Task
        Await list.RefreshAsync()
        Await Dispatcher.InvokeAsync(Sub() RevealCurrent(), System.Windows.Threading.DispatcherPriority.Loaded)
    End Function

    ''' <summary>The viewer's current file, selected and in view, once a fresh viewing list is drawn.</summary>
    Private Sub RevealCurrent()
        Dim key As String = _pane.PendingRevealKey()
        If _list Is Nothing OrElse key Is Nothing Then Return
        SelectRow(key)
        If _list.Selection.Keys.Contains(key) Then _pane.RevealDone()
    End Sub

    ''' <summary>A tile asks for its picture when it is built: another presentation and back builds them anew,
    ''' keeping the rows and the selection.</summary>
    Private Shared Sub RebuildTiles(list As KitList)
        If list.Presentation <> ListPresentation.Tiles Then Return
        list.Presentation = ListPresentation.Compact
        list.Presentation = ListPresentation.Tiles
    End Sub

    ''' <summary>A pane that was never shown builds its list now; a built one reads its rows again.</summary>
    Friend Sub ShowRows()
        If _list Is Nothing Then
            RebuildList(False)
        Else
            Dim unused = _list.RefreshAsync()
        End If
    End Sub

    Friend Sub SelectFirstRows(count As Integer)
        If _list Is Nothing Then Return
        Dim keys As String() = _pane.VisibleRows().Take(count).Select(Function(r) r.Identity).ToArray()
        If keys.Length = 0 Then Return
        _list.Selection.[Select](keys)
        UpdateSelection()
    End Sub

    ''' <summary>The viewer's current file, selected and in view.</summary>
    Friend Sub SelectRow(key As String)
        If _list Is Nothing OrElse String.IsNullOrEmpty(key) Then Return
        _list.Selection.[Select](New String() {key})
        _list.ScrollTo(key)
        UpdateSelection()
    End Sub

    Friend Sub SelectAllRows()
        If _list Is Nothing Then Return
        UnmarkRows()
        _list.Selection.SelectAll()
    End Sub

    Friend Sub ClearRows()
        If _list Is Nothing Then Return
        UnmarkRows()
        _list.Selection.Clear()
    End Sub

    ''' <summary>Marks invert as marks; a plain highlight inverts as a highlight.</summary>
    Friend Sub InvertRows()
        If _list Is Nothing Then Return
        Dim selection = _list.Selection
        If selection.MarkedKeys.Count > 0 OrElse selection.Keys.Count = 0 Then
            If selection.MarkedKeys.Count > 0 Then selection.Invert() Else selection.SelectAll()
            Return
        End If
        Dim chosen As New HashSet(Of String)(selection.Keys, StringComparer.Ordinal)
        Dim rest As String() = _pane.VisibleRows().Select(Function(r) r.Identity).
            Where(Function(key) Not chosen.Contains(key)).ToArray()
        If rest.Length = 0 Then
            selection.Clear()
        Else
            selection.[Select](rest)
        End If
    End Sub

    Private Sub UnmarkRows()
        For Each key As String In _list.Selection.MarkedKeys.ToArray()
            _list.Selection.SetMark(key, False)
        Next
    End Sub

    Private Sub OnListActivated(sender As Object, e As EventArgs)
        _ctx.Panel.SetActive(_pane)
    End Sub

    Private Sub OnListChanged(sender As Object, e As EventArgs)
        UpdateSelection()
    End Sub

    ''' <summary>The rows a command acts on: the marked ones, else the highlighted ones, else the cursor row.</summary>
    Private Sub UpdateSelection()
        If _list Is Nothing Then Return
        Dim sel = _list.Selection
        Dim keys As IReadOnlyList(Of String) = If(sel.MarkedKeys.Count > 0, sel.MarkedKeys,
                                                  If(sel.Keys.Count > 0, sel.Keys,
                                                     If(Not String.IsNullOrEmpty(sel.CursorKey), New String() {sel.CursorKey}, Array.Empty(Of String)())))
        Dim shownKeys As New List(Of String)(keys.Count)
        Dim rows As New List(Of Object)(keys.Count)
        Dim visible As HashSet(Of String) = If(_pane.FilterText.Length = 0, Nothing,
            New HashSet(Of String)(_pane.VisibleRows().Select(Function(r) r.Identity), StringComparer.Ordinal))
        For Each key As String In keys
            ' A row the filter hides is no part of what a command acts on.
            If visible IsNot Nothing AndAlso Not visible.Contains(key) Then Continue For
            shownKeys.Add(key)
            Dim found As PanelFileRow = _pane.ListModel.Find(key)
            If found IsNot Nothing Then rows.Add(found)
        Next
        _ctx.Panel.OnSelectionChanged(_pane, shownKeys, rows)
    End Sub

    Private Sub OnFilterTextChanged(sender As Object, e As TextChangedEventArgs)
        _filterHint.Visibility = If(_filterBox.Text.Length = 0, Visibility.Visible, Visibility.Collapsed)
        Dim unused = _pane.SetFilterAsync(_filterBox.Text)
    End Sub

    ''' <summary>Esc clears the filter; a second Esc leaves it for the list.</summary>
    Private Sub OnFilterKeyDown(sender As Object, e As KeyEventArgs)
        If e.Key <> Key.Escape Then Return
        e.Handled = True
        If _filterBox.Text.Length > 0 Then
            _filterBox.Text = ""
        Else
            _list?.Activate()
        End If
    End Sub

    Private Sub OnFilterShown()
        If Not String.Equals(_filterBox.Text, _pane.FilterText, StringComparison.Ordinal) Then _filterBox.Text = _pane.FilterText
        UpdateSelection()
    End Sub

End Class
#End If
