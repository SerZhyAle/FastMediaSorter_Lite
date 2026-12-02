#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Input
Imports Fms.UiKit.Controls
Imports Fms.UiKit.Host
Imports Fms.UiKit.Model
Imports Fms.UiKit.Rows
Imports Fms.UiKit.Shell

''' <summary>The body of window <c>files</c> (slices 23-H to 23-Q, KIT 8.5): composes kit controls
''' (KitCommandBar, KitSplit, KitTree) and one or two pane views; no colour or size literals.</summary>
Friend NotInheritable Class FilePanelBody
    Inherits Grid

    Private ReadOnly _ctx As ViewerPageContext
    Private ReadOnly _session As IPageSession
    Private ReadOnly _commandHost As Border
    Private ReadOnly _workspaceHost As ContentControl
    Private ReadOnly _split As KitSplit
    Private ReadOnly _placesHost As ContentControl
    Private ReadOnly _panes As KitSplit
    Private ReadOnly _viewA As FilePanelPaneView
    Private ReadOnly _viewB As FilePanelPaneView

    Private ReadOnly _legendHost As Border
    Private ReadOnly _legend As KitChipStrip

    Private _commandBar As KitCommandBar
    Private _placesTree As KitTree
    Private _allColumns As Boolean
    Private _hostWindow As Window

    Friend Sub New(ctx As ViewerPageContext, session As IPageSession)
        If ctx Is Nothing Then Throw New ArgumentNullException(NameOf(ctx))
        _ctx = ctx
        _session = session
        _ctx.Panel.Attach(session)

        UseLayoutRounding = True
        SnapsToDevicePixels = True
        AutomationProperties.SetAutomationId(Me, "files.body")

        RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto})
        RowDefinitions.Add(New RowDefinition With {.Height = New GridLength(1.0, GridUnitType.Star)})
        RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto})

        Dim metrics As KitMetrics = CurrentMetrics()
        Dim cmdPad As New Thickness(Math.Round(metrics.Gap), Math.Round(metrics.GroupGap), Math.Round(metrics.Gap), Math.Round(metrics.GroupGap))

        _commandHost = New Border With {.Padding = cmdPad}
        _commandHost.SetResourceReference(Border.BackgroundProperty, "Theme.SurfaceCard")
        _commandHost.SetResourceReference(Border.BorderBrushProperty, "Theme.Border")
        _commandHost.SetResourceReference(Border.BorderThicknessProperty, "Metric.BorderThickness.Bottom")
        RebuildCommandBar()
        Grid.SetRow(_commandHost, 0)
        Children.Add(_commandHost)

        _placesHost = New ContentControl With {.Focusable = False}
        RowHelp.SetAnchor(_placesHost, "lst_Manager_Places")
        RebuildPlacesTree()

        _viewA = New FilePanelPaneView(_ctx, _session, _ctx.Panel.PaneA, metrics)
        _viewB = New FilePanelPaneView(_ctx, _session, _ctx.Panel.PaneB, metrics)
        _viewA.RebuildList(allColumns:=False)
        ' Added after the view's own handler: the pressed pane is the active one when the Tab walk is laid out.
        AddHandler _viewA.PreviewMouseDown, AddressOf OnPanePressed
        AddHandler _viewB.PreviewMouseDown, AddressOf OnPanePressed

        _panes = New KitSplit With {
            .Name = "files_panes",
            .First = _viewA,
            .Second = _viewB
        }
        AutomationProperties.SetAutomationId(_panes, "files.panes")
        ApplyPanes()

        _split = New KitSplit With {
            .Name = "files_split",
            .Ratio = InitialTreeRatio(),
            .SecondVisible = True
        }
        AutomationProperties.SetAutomationId(_split, "files.split")

        _workspaceHost = New ContentControl With {.Focusable = False}
        Grid.SetRow(_workspaceHost, 1)
        Children.Add(_workspaceHost)
        ApplyTreeVisibility()

        ' The recipient legend under the lists (slice 23-L); a drag of this window drops onto a chip.
        _legend = New KitChipStrip(Function() FilePanelLegend.Chips(_ctx)) With {.Name = "files_legend"}
        AutomationProperties.SetAutomationId(_legend, "files.legend")
        FilePanelDropTarget.Wire(_legend, _ctx.Panel,
                                 Function(e) _ctx.Panel.ChipDrop(FilePanelLegend.ChipIdOf(TryCast(e.OriginalSource, DependencyObject)), e.Data),
                                 leaveRows:=False)
        _legendHost = New Border With {.Padding = cmdPad, .Child = _legend}
        _legendHost.SetResourceReference(Border.BackgroundProperty, "Theme.SurfaceCard")
        _legendHost.SetResourceReference(Border.BorderBrushProperty, "Theme.Border")
        _legendHost.SetResourceReference(Border.BorderThicknessProperty, "Metric.BorderThickness.Top")
        Grid.SetRow(_legendHost, 2)
        Children.Add(_legendHost)
        ApplyTabOrder()

        AddHandler _ctx.Panel.StateChanged, AddressOf OnControllerStateChanged
        AddHandler _ctx.Panel.TreeVisibilityChanged, AddressOf OnTreeVisibilityChanged
        AddHandler _ctx.Panel.PanesChanged, AddressOf OnPanesChanged
        AddHandler _ctx.Panel.ActivePaneChanged, AddressOf OnActivePaneChanged
        AddHandler _ctx.Panel.LegendChanged, AddressOf OnLegendChanged
        AddHandler Loaded, AddressOf OnBodyLoaded
        AddHandler Unloaded, AddressOf OnBodyUnloaded
    End Sub

    Friend Sub ApplyProbeScene(state As String)
        Dim wantAllCols As Boolean = String.Equals(state, "columns-all", StringComparison.Ordinal)
        _ctx.Panel.ApplyProbeScene(state)
        ApplyTreeVisibility()
        RebuildPlacesTree()
        _viewA.RebuildPathBar()
        _viewB.RebuildPathBar()

        If wantAllCols <> _allColumns Then
            _allColumns = wantAllCols
            _viewA.RebuildList(_allColumns)
        Else
            _viewA.ShowRows()
        End If
        _viewA.Pane.ApplyViewMode()

        Select Case If(state, "")
            Case "selected"
                _viewA.SelectFirstRows(3)
            Case "disabled-triage"
                _viewA.SelectFirstRows(1)
            Case "menu-selection"
                _viewA.SelectFirstRows(3)
                OpenRowMenuWhenShown()
        End Select

        _commandBar.Refresh()
        If String.Equals(state, "menu-view", StringComparison.Ordinal) Then _commandBar.OpenMenu("cmd.view")
    End Sub

    ''' <summary>A popup needs a real window: a scene built off screen shows the selection alone.</summary>
    Private Sub OpenRowMenuWhenShown()
        Dim list As KitList = _viewA.List
        If list IsNot Nothing AndAlso PresentationSource.FromVisual(list) IsNot Nothing Then list.OpenRowMenu()
    End Sub

    Private Shared Sub SetTabRegion(element As FrameworkElement, index As Integer)
        KeyboardNavigation.SetTabNavigation(element, KeyboardNavigationMode.Local)
        KeyboardNavigation.SetTabIndex(element, index)
    End Sub

    Private Function ActiveView() As FilePanelPaneView
        Return If(Object.ReferenceEquals(_ctx.Panel.ActivePane, _viewB.Pane), _viewB, _viewA)
    End Function

    ''' <summary>Tab walks the active list, the other list, the places, the command bar and the path rows (slice 23-Q).
    ''' The order is laid out on a press and on a change of the arrangement, never on keyboard focus: re-ordering under
    ''' a running walk would send Tab back and forth between the two lists.</summary>
    Private Sub ApplyTabOrder()
        Dim first As FilePanelPaneView = ActiveView()
        Dim second As FilePanelPaneView = If(Object.ReferenceEquals(first, _viewA), _viewB, _viewA)
        SetTabRegion(first.ListHost, 0)
        SetTabRegion(second.ListHost, 1)
        SetTabRegion(_placesHost, 2)
        SetTabRegion(_commandHost, 3)
        SetTabRegion(first.PathRow, 4)
        SetTabRegion(second.PathRow, 5)
        ' Not built yet while the panes are first arranged.
        If _legendHost IsNot Nothing Then SetTabRegion(_legendHost, 6)
    End Sub

    ''' <summary>The second pane is laid out only while two panes are on; a hidden one is out of the Tab walk.</summary>
    Private Sub ApplyPanes()
        Dim two As Boolean = _ctx.Panel.TwoPanes
        ' Whoever was working in the pane that goes continues in the first pane's list.
        Dim leaving As Boolean = Not two AndAlso
            (_viewB.IsKeyboardFocusWithin OrElse (_viewB.List IsNot Nothing AndAlso _viewB.List.IsActive))
        _viewB.Visibility = If(two, Visibility.Visible, Visibility.Collapsed)
        _panes.SecondVisible = two
        If two Then _viewB.ShowRows()
        If leaving Then _viewA.List?.Activate()
        ApplyTabOrder()
    End Sub

    ''' <summary>A bar belongs to one pane's commands, so a change of the active pane builds it again.</summary>
    Private Sub RebuildCommandBar()
        _commandBar = New KitCommandBar(_ctx.Panel.WindowCommands(), Function() _ctx.Panel.ActiveContext()) With {
            .Name = "files_commands",
            .Wraps = True
        }
        AutomationProperties.SetAutomationId(_commandBar, "files.commands")
        _commandHost.Child = _commandBar
    End Sub

    Private Shared Function CurrentMetrics() As KitMetrics
        If KitApp.Host IsNot Nothing Then
            Dim m As KitMetrics = KitApp.Host.Metrics()
            If m IsNot Nothing Then Return m
        End If
        Return KitMetrics.ForProfile(KitProfile.Compact, 1.0)
    End Function

    Friend ReadOnly Property PlacesTree As KitTree
        Get
            Return _placesTree
        End Get
    End Property

    Private Sub RebuildPlacesTree()
        If _placesTree IsNot Nothing Then
            RemoveHandler _placesTree.SelectedChanged, AddressOf OnPlacesSelectedChanged
            RemoveHandler _placesTree.SelectedActivated, AddressOf OnPlacesSelectedChanged
        End If
        Dim tree As New KitTree(_ctx.Panel.Places, _session) With {
            .Name = "files_places"
        }
        AutomationProperties.SetName(tree, Localization.T("Места"))
        RowHelp.SetAnchor(tree, "lst_Manager_Places")
        AddHandler tree.SelectedChanged, AddressOf OnPlacesSelectedChanged
        ' Asking again for the selected node opens it too: the active pane may show something else by now.
        AddHandler tree.SelectedActivated, AddressOf OnPlacesSelectedChanged
        ' A selection dropped on a place goes into that place's folder; another program's files do not.
        FilePanelDropTarget.Wire(tree, _ctx.Panel,
                                 Function(e) _ctx.Panel.NodeDrop(tree.NodeIdOf(TryCast(e.OriginalSource, DependencyObject)), e.Data),
                                 leaveRows:=False)
        _placesTree = tree
        _placesHost.Content = tree
    End Sub

    Private Sub ApplyTreeVisibility()
        If _ctx.Panel.ShowTree Then
            If Object.ReferenceEquals(_workspaceHost.Content, _panes) Then
                _workspaceHost.Content = Nothing
            End If
            _split.First = _placesHost
            _split.Second = _panes
            _workspaceHost.Content = _split
        Else
            _split.First = Nothing
            _split.Second = Nothing
            _workspaceHost.Content = _panes
        End If
    End Sub

    Private Shared Function InitialTreeRatio() As Double
        ' G48 / STYLE_FINAL 8.2: keeps tree captions uncut at MinWidth=720 (~202 px) and within 176..320 at DefaultWidth=1100 (~308 px).
        Return 0.28
    End Function

    Private Async Sub OnPlacesSelectedChanged(sender As Object, e As EventArgs)
        If _placesTree Is Nothing Then Return
        Dim nodeId As String = _placesTree.SelectedId
        If String.IsNullOrEmpty(nodeId) OrElse FilePanelPlaces.IsSectionNode(nodeId) Then Return
        If _ctx.Panel.IsProbe Then Return
        Await _ctx.Panel.OpenPlaceAsync(nodeId, _ctx.Panel.ActivePane)
    End Sub

    Private Sub OnControllerStateChanged(sender As Object, e As EventArgs)
        _commandBar.Refresh()
    End Sub

    Private Sub OnTreeVisibilityChanged(sender As Object, e As EventArgs)
        ApplyTreeVisibility()
    End Sub

    Private Sub OnPanesChanged(sender As Object, e As EventArgs)
        ApplyPanes()
    End Sub

    Private Sub OnActivePaneChanged(sender As Object, e As EventArgs)
        RebuildCommandBar()
    End Sub

    Private Sub OnLegendChanged(sender As Object, e As EventArgs)
        _legend.Refresh()
    End Sub

    ''' <summary>Recipients are edited in another window, so coming back reads them again.</summary>
    Private Sub OnWindowActivated(sender As Object, e As EventArgs)
        _legend.Refresh()
        ' The press that activated the window is delivered next and has to find the new chips.
        _legend.UpdateLayout()
    End Sub

    Private Sub OnPanePressed(sender As Object, e As MouseButtonEventArgs)
        ApplyTabOrder()
    End Sub

    Private Sub OnBodyLoaded(sender As Object, e As RoutedEventArgs)
        _hostWindow = Window.GetWindow(Me)
        If _hostWindow IsNot Nothing Then
            AddHandler _hostWindow.PreviewKeyDown, AddressOf OnWindowPreviewKeyDown
            AddHandler _hostWindow.Activated, AddressOf OnWindowActivated
        End If
    End Sub

    Private Sub OnBodyUnloaded(sender As Object, e As RoutedEventArgs)
        If _hostWindow IsNot Nothing Then
            RemoveHandler _hostWindow.PreviewKeyDown, AddressOf OnWindowPreviewKeyDown
            RemoveHandler _hostWindow.Activated, AddressOf OnWindowActivated
            _hostWindow = Nothing
        End If
        RemoveHandler _ctx.Panel.StateChanged, AddressOf OnControllerStateChanged
        RemoveHandler _ctx.Panel.TreeVisibilityChanged, AddressOf OnTreeVisibilityChanged
        RemoveHandler _ctx.Panel.PanesChanged, AddressOf OnPanesChanged
        RemoveHandler _ctx.Panel.ActivePaneChanged, AddressOf OnActivePaneChanged
        RemoveHandler _ctx.Panel.LegendChanged, AddressOf OnLegendChanged
    End Sub

    ''' <summary>The panel's keys (slices 23-J and 23-Q). A command key runs the command the way its button does, so a
    ''' disabled one says why. A text box keeps every key but the navigation ones.</summary>
    Private Async Sub OnWindowPreviewKeyDown(sender As Object, e As KeyEventArgs)
        If e.Handled Then Return
        Dim mods As ModifierKeys = Keyboard.Modifiers
        Dim alt As Boolean = (mods And ModifierKeys.Alt) = ModifierKeys.Alt
        Dim ctrl As Boolean = (mods And ModifierKeys.Control) = ModifierKeys.Control
        Dim shift As Boolean = (mods And ModifierKeys.Shift) = ModifierKeys.Shift
        Dim k As Key = If(e.Key = Key.System, e.SystemKey, e.Key)
        Dim panel As FilePanelController = _ctx.Panel
        Dim typing As Boolean = TypeOf e.OriginalSource Is TextBox

        If alt Then
            If ctrl Then Return
            Select Case k
                Case Key.Left
                    e.Handled = True
                    Await panel.InvokeAsync("cmd.back")
                Case Key.Right
                    e.Handled = True
                    Await panel.InvokeAsync("cmd.forward")
                Case Key.Up
                    e.Handled = True
                    Await panel.InvokeAsync("cmd.up")
                Case Key.D
                    e.Handled = True
                    ActiveView().EditPath()
                Case Key.Enter
                    If typing Then Return
                    e.Handled = True
                    Await panel.InvokeAsync("cmd.properties")
            End Select
            Return
        End If

        If k = Key.F5 AndAlso mods = ModifierKeys.None Then
            e.Handled = True
            Await panel.InvokeAsync("cmd.refresh")
            Return
        End If

        If k = Key.F9 AndAlso mods = ModifierKeys.None Then
            e.Handled = True
            Await panel.InvokeAsync("view.two_panes")
            Return
        End If

        If k = Key.F AndAlso mods = ModifierKeys.Control Then
            e.Handled = True
            ActiveView().FocusFilter()
            Return
        End If

        If k = Key.Escape Then
            ' A running read goes first, then an open editor (its own Esc), then a running batch, then the window.
            If panel.ActivePane.IsListingBusy Then
                e.Handled = True
                panel.ActivePane.CancelActiveListing()
            ElseIf Not typing AndAlso panel.Host IsNot Nothing AndAlso panel.Host.BatchIsRunning Then
                e.Handled = True
                panel.CancelOperation()
            End If
            Return
        End If

        If typing Then Return

        Dim commandId As String = Nothing
        If ctrl Then
            If shift Then
                Select Case k
                    Case Key.A
                        e.Handled = True
                        ActiveView().ClearRows()
                    Case Key.N
                        commandId = "cmd.new_folder"
                End Select
            Else
                Select Case k
                    Case Key.A
                        commandId = "cmd.select_all"
                    Case Key.I
                        e.Handled = True
                        ActiveView().InvertRows()
                    Case Key.L
                        commandId = "view.cycle"
                    Case Key.Z
                        commandId = "cmd.undo"
                    Case Key.C
                        commandId = "cmd.copy"
                    Case Key.X
                        commandId = "cmd.cut"
                    Case Key.V
                        commandId = "cmd.paste"
                End Select
            End If
        ElseIf k = Key.Delete Then
            ' The triage queue has no permanent delete: both keys ask it.
            commandId = If(shift AndAlso panel.ActivePane.IsManagerMode, "cmd.delete_permanently", "cmd.delete")
        ElseIf k = Key.F2 AndAlso Not shift Then
            commandId = "cmd.rename"
        ElseIf k = Key.F8 Then
            commandId = If(shift, "cmd.to_other.copy", "cmd.to_other.move")
        ElseIf k = Key.Enter AndAlso Not shift Then
            Dim list As KitList = ActiveView().List
            If list IsNot Nothing AndAlso list.IsKeyboardFocusWithin AndAlso list.Selection.MarkedKeys.Count > 1 Then
                e.Handled = True
                panel.Refuse(FilePanelController.OpenRefusal(panel.ActiveContext()))
            End If
        Else
            Dim virtualKey As Integer = KeyInterop.VirtualKeyFromKey(k)
            Dim topRow As Boolean = False
            If PanelKeys.SlotFromVirtualKey(virtualKey, topRow) > 0 Then
                e.Handled = True
                Await panel.HandleSlotKeyAsync(panel.ActivePane, virtualKey, shift, _session)
            End If
        End If

        If commandId Is Nothing Then Return
        e.Handled = True
        Await panel.InvokeAsync(commandId)
    End Sub

End Class
#End If
