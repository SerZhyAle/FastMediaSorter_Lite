Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Input
Imports System.Windows.Media

Namespace Spike

    ''' <summary>Rail (for WindowKind.Shell), one-row page header, page body, status line. Built in code.</summary>
    Public NotInheritable Class SpikeShell
        Inherits Grid

        Private ReadOnly _window As Global.Fms.UiKit.Shell.KitWindow
        Private ReadOnly _host As Global.Fms.UiKit.Host.IKitHost
        Private ReadOnly _nodes As IReadOnlyList(Of SpikeNode)
        Private ReadOnly _status As Func(Of String)
        Private ReadOnly _visitedPages As New HashSet(Of String)(StringComparer.Ordinal)
        Private ReadOnly _groupElements As New List(Of FrameworkElement)()

        Private _railTree As TreeView
        Private _headerDock As DockPanel
        Private _bodyHost As Grid
        Private _statusText As TextBlock
        Private _currentPage As SpikePage
        Private _currentPageId As String = ""
        Private _currentViewId As String = ""
        Private _currentList As SpikeList
        Private _navState As Global.Fms.UiKit.Host.NavState

        Public Sub New(window As Global.Fms.UiKit.Shell.KitWindow, host As Global.Fms.UiKit.Host.IKitHost,
                       nodes As IReadOnlyList(Of SpikeNode), status As Func(Of String))
            If window Is Nothing Then Throw New ArgumentNullException(NameOf(window))
            If host Is Nothing Then Throw New ArgumentNullException(NameOf(host))

            _window = window
            _host = host
            _nodes = If(nodes, Array.Empty(Of SpikeNode)())
            _status = status

            _navState = If(Not String.IsNullOrWhiteSpace(window.Spec.ContextKey),
                           host.LoadNavState(window.Spec.ContextKey),
                           New Global.Fms.UiKit.Host.NavState With {.Pages = New Dictionary(Of String, Global.Fms.UiKit.Host.PageState)(StringComparer.Ordinal)})
            If _navState.Pages Is Nothing Then _navState.Pages = New Dictionary(Of String, Global.Fms.UiKit.Host.PageState)(StringComparer.Ordinal)

            BuildFrame()
            AddHandler _window.PreviewKeyDown, AddressOf OnWindowPreviewKeyDown
            AddHandler _window.Closed, AddressOf OnWindowClosed

            Dim initialId As String = ResolveInitialPageId()
            If Not String.IsNullOrEmpty(initialId) Then
                Navigate(initialId)
            End If
            RefreshStatus()
        End Sub

        Public ReadOnly Property CurrentPageId As String
            Get
                Return _currentPageId
            End Get
        End Property

        Public ReadOnly Property CurrentViewId As String
            Get
                Return _currentViewId
            End Get
        End Property

        Public Function BeginListEdit(key As String, columnId As String) As Boolean
            If _currentList Is Nothing Then Return False
            Return _currentList.BeginEdit(key, columnId)
        End Function

        Public Sub Navigate(pageId As String)
            Dim node As SpikeNode = _nodes.FirstOrDefault(Function(n) String.Equals(n.Id, pageId, StringComparison.Ordinal))
            If node Is Nothing Then Return

            Dim startTicks As Long = _host.TimingBegin()
            Dim isFirst As Boolean = _visitedPages.Add(pageId)

            If _currentPage IsNot Nothing AndAlso _currentPage.Closed IsNot Nothing Then
                _currentPage.Closed.Invoke()
            End If

            _currentPageId = pageId
            _currentPage = If(node.Build IsNot Nothing, node.Build.Invoke(), New SpikePage(pageId, node.Caption))
            _navState.LastPageId = pageId

            SelectRailNode(pageId)

            Dim viewId As String = ""
            If _currentPage.Views.Count > 0 Then
                Dim savedPage As Global.Fms.UiKit.Host.PageState = Nothing
                If _navState.Pages.TryGetValue(pageId, savedPage) AndAlso Not String.IsNullOrEmpty(savedPage.View) AndAlso
                   _currentPage.Views.Any(Function(v) String.Equals(v.Id, savedPage.View, StringComparison.Ordinal)) Then
                    viewId = savedPage.View
                Else
                    viewId = _currentPage.Views(0).Id
                End If
            End If
            _currentViewId = viewId

            RenderCurrentPage(node)
            PersistNavState()

            Dim timingName As String = _window.Spec.Id & "/" & pageId
            Dim kind As Global.Fms.UiKit.Host.KitTimingKind = If(isFirst, Global.Fms.UiKit.Host.KitTimingKind.FirstVisit, Global.Fms.UiKit.Host.KitTimingKind.RepeatVisit)
            Dispatcher.BeginInvoke(New Action(Sub() _host.TimingComplete(timingName, kind, startTicks)), System.Windows.Threading.DispatcherPriority.Loaded)
        End Sub

        Public Sub ShowView(viewId As String)
            If _currentPage Is Nothing OrElse _currentPage.Views.Count = 0 Then Return
            If Not _currentPage.Views.Any(Function(v) String.Equals(v.Id, viewId, StringComparison.Ordinal)) Then Return
            Dim startTicks As Long = _host.TimingBegin()
            _currentViewId = viewId
            Dim ps = EnsurePageState(_currentPageId)
            ps.View = viewId
            Dim node As SpikeNode = _nodes.FirstOrDefault(Function(n) String.Equals(n.Id, _currentPageId, StringComparison.Ordinal))
            If node IsNot Nothing Then RenderCurrentPage(node)
            PersistNavState()
            Dim timingName As String = _window.Spec.Id & "/" & _currentPageId & "/" & viewId
            Dispatcher.BeginInvoke(New Action(Sub() _host.TimingComplete(timingName, Global.Fms.UiKit.Host.KitTimingKind.RepeatVisit, startTicks)), System.Windows.Threading.DispatcherPriority.Loaded)
        End Sub

        Public Sub SetAllGroups(expanded As Boolean)
            For Each el As FrameworkElement In _groupElements
                Dim setter As Action(Of Boolean) = TryCast(el.Resources("SetExpanded"), Action(Of Boolean))
                If setter IsNot Nothing Then setter.Invoke(expanded)
            Next
        End Sub

        Public Sub Rebuild()
            PopulateRail()
            If Not String.IsNullOrEmpty(_currentPageId) Then
                Dim node As SpikeNode = _nodes.FirstOrDefault(Function(n) String.Equals(n.Id, _currentPageId, StringComparison.Ordinal))
                If node IsNot Nothing Then RenderCurrentPage(node)
            End If
            RefreshStatus()
        End Sub

        Public Sub RefreshStatus()
            If _statusText Is Nothing OrElse _status Is Nothing Then Return
            _statusText.Text = If(_status.Invoke(), "")
        End Sub

        Private Sub BuildFrame()
            Dim m As Double = Math.Max(0.5, _host.Metrics().Factor)
            Dim showRail As Boolean = (_window.Spec.Kind = Global.Fms.UiKit.Model.WindowKind.Shell) AndAlso _nodes.Count > 0

            RowDefinitions.Add(New RowDefinition With {.Height = New GridLength(1, GridUnitType.Star)})
            If _status IsNot Nothing Then
                RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto})
            End If

            If showRail Then
                ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(200.0 * m)})
                ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})

                Dim railBorder As New Border With {.BorderThickness = New Thickness(0, 0, 1, 0)}
                railBorder.SetResourceReference(Border.BackgroundProperty, "Theme.SurfaceRaised")
                railBorder.SetResourceReference(Border.BorderBrushProperty, "Theme.Hairline")

                _railTree = New TreeView With {
                    .BorderThickness = New Thickness(0),
                    .Background = Brushes.Transparent,
                    .Padding = New Thickness(0, 4.0 * m, 0, 4.0 * m)
                }
                _railTree.SetResourceReference(ItemsControl.ItemContainerStyleProperty, "Spike.TreeRow")
                PopulateRail()
                railBorder.Child = _railTree
                Grid.SetRow(railBorder, 0)
                Grid.SetColumn(railBorder, 0)
                Children.Add(railBorder)
            Else
                ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})
            End If

            Dim rightGrid As New Grid()
            rightGrid.RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto})
            rightGrid.RowDefinitions.Add(New RowDefinition With {.Height = New GridLength(1, GridUnitType.Star)})

            Dim headerBorder As New Border With {
                .BorderThickness = New Thickness(0, 0, 0, 1),
                .MinHeight = 32.0 * m,
                .Padding = New Thickness(12.0 * m, 2.0 * m, 12.0 * m, 2.0 * m)
            }
            headerBorder.SetResourceReference(Border.BackgroundProperty, "Theme.SurfaceWindow")
            headerBorder.SetResourceReference(Border.BorderBrushProperty, "Theme.Hairline")
            _headerDock = New DockPanel With {.LastChildFill = True}
            headerBorder.Child = _headerDock
            Grid.SetRow(headerBorder, 0)
            rightGrid.Children.Add(headerBorder)

            _bodyHost = New Grid With {.Margin = New Thickness(12.0 * m, 4.0 * m, 12.0 * m, 8.0 * m)}
            Grid.SetRow(_bodyHost, 1)
            rightGrid.Children.Add(_bodyHost)

            Grid.SetRow(rightGrid, 0)
            Grid.SetColumn(rightGrid, If(showRail, 1, 0))
            Children.Add(rightGrid)

            If _status IsNot Nothing Then
                Dim statusBorder As New Border With {
                    .BorderThickness = New Thickness(0, 1, 0, 0),
                    .MinHeight = 24.0 * m,
                    .Padding = New Thickness(8.0 * m, 2.0 * m, 8.0 * m, 2.0 * m)
                }
                statusBorder.SetResourceReference(Border.BackgroundProperty, "Theme.SurfaceWindow")
                statusBorder.SetResourceReference(Border.BorderBrushProperty, "Theme.Hairline")
                _statusText = New TextBlock With {
                    .VerticalAlignment = VerticalAlignment.Center,
                    .TextTrimming = TextTrimming.CharacterEllipsis
                }
                _statusText.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
                statusBorder.Child = _statusText
                Grid.SetRow(statusBorder, 1)
                Grid.SetColumnSpan(statusBorder, Math.Max(1, ColumnDefinitions.Count))
                Children.Add(statusBorder)
            End If
        End Sub

        Private Sub PopulateRail()
            If _railTree Is Nothing Then Return
            Dim m As Double = Math.Max(0.5, _host.Metrics().Factor)
            _railTree.Items.Clear()
            For Each node As SpikeNode In _nodes
                Dim localNode As SpikeNode = node
                Dim rowPanel As New StackPanel With {.Orientation = Orientation.Horizontal, .VerticalAlignment = VerticalAlignment.Center}
                If Not String.IsNullOrEmpty(localNode.GlyphId) Then
                    rowPanel.Children.Add(New Global.Fms.UiKit.Glyphs.KitGlyph With {
                        .GlyphId = localNode.GlyphId,
                        .Margin = New Thickness(0, 0, 8.0 * m, 0),
                        .VerticalAlignment = VerticalAlignment.Center
                    })
                End If
                rowPanel.Children.Add(New TextBlock With {
                    .Text = If(localNode.Caption IsNot Nothing, Global.Fms.UiKit.Host.KitText.PlainText(localNode.Caption.Invoke()), localNode.Id),
                    .VerticalAlignment = VerticalAlignment.Center,
                    .TextWrapping = TextWrapping.Wrap
                })
                Dim tvi As New TreeViewItem With {
                    .Header = rowPanel,
                    .Tag = localNode.Id
                }
                AddHandler tvi.Selected, Sub(s, e)
                                             If Not String.Equals(_currentPageId, localNode.Id, StringComparison.Ordinal) Then
                                                 Navigate(localNode.Id)
                                             End If
                                         End Sub
                _railTree.Items.Add(tvi)
            Next
        End Sub

        Private Sub SelectRailNode(pageId As String)
            If _railTree Is Nothing Then Return
            For Each obj As Object In _railTree.Items
                Dim tvi As TreeViewItem = TryCast(obj, TreeViewItem)
                If tvi IsNot Nothing AndAlso String.Equals(CStr(tvi.Tag), pageId, StringComparison.Ordinal) Then
                    tvi.IsSelected = True
                    Exit For
                End If
            Next
        End Sub

        Private Sub RenderCurrentPage(node As SpikeNode)
            Dim m As Double = Math.Max(0.5, _host.Metrics().Factor)
            _headerDock.Children.Clear()
            _bodyHost.Children.Clear()
            _bodyHost.RowDefinitions.Clear()
            _groupElements.Clear()
            _currentList = Nothing

            Dim activeGroups As List(Of SpikeGroup) = _currentPage.Groups
            Dim activeList As SpikeListModel = _currentPage.List
            If _currentPage.Views.Count > 0 Then
                Dim activeView = _currentPage.Views.FirstOrDefault(Function(v) String.Equals(v.Id, _currentViewId, StringComparison.Ordinal))
                If activeView IsNot Nothing Then
                    activeGroups = activeView.Groups
                    activeList = activeView.List
                End If
            End If

            ' Right side of one-row page header: Help, Expand/Collapse, View tabs
            Dim endPanel As New StackPanel With {.Orientation = Orientation.Horizontal, .VerticalAlignment = VerticalAlignment.Center}

            If _currentPage.Views.Count > 0 Then
                For Each vw As SpikeView In _currentPage.Views
                    Dim localView As SpikeView = vw
                    Dim isCurrent As Boolean = String.Equals(localView.Id, _currentViewId, StringComparison.Ordinal)
                    Dim tabBtn As New Button With {
                        .Content = If(localView.Caption IsNot Nothing, Global.Fms.UiKit.Host.KitText.ToAccessText(localView.Caption.Invoke()), localView.Id),
                        .FontWeight = If(isCurrent, FontWeights.SemiBold, FontWeights.Normal),
                        .Padding = New Thickness(8.0 * m, 0, 8.0 * m, 0),
                        .Margin = New Thickness(0, 0, 4.0 * m, 0)
                    }
                    tabBtn.SetResourceReference(FrameworkElement.StyleProperty, "Spike.ToolButton")
                    If isCurrent Then
                        tabBtn.BorderThickness = New Thickness(0, 0, 0, 2)
                        tabBtn.SetResourceReference(Control.BorderBrushProperty, "Theme.AccentRing")
                    End If
                    AddHandler tabBtn.Click, Sub(s, e) ShowView(localView.Id)
                    endPanel.Children.Add(tabBtn)
                Next
            End If

            If activeGroups.Any(Function(g) g.Collapsible) Then
                Dim expLabel As String = If(_host.Strings IsNot Nothing, _host.Strings.ExpandAll, "Expand all")
                Dim colLabel As String = If(_host.Strings IsNot Nothing, _host.Strings.CollapseAll, "Collapse all")
                Dim expBtn As New Button With {
                    .Content = expLabel,
                    .ToolTip = expLabel,
                    .Padding = New Thickness(6.0 * m, 0, 6.0 * m, 0),
                    .Margin = New Thickness(0, 0, 2.0 * m, 0)
                }
                expBtn.SetResourceReference(FrameworkElement.StyleProperty, "Spike.ToolButton")
                AddHandler expBtn.Click, Sub(s, e) SetAllGroups(True)
                Dim colBtn As New Button With {
                    .Content = colLabel,
                    .ToolTip = colLabel,
                    .Padding = New Thickness(6.0 * m, 0, 6.0 * m, 0),
                    .Margin = New Thickness(0, 0, 4.0 * m, 0)
                }
                colBtn.SetResourceReference(FrameworkElement.StyleProperty, "Spike.ToolButton")
                AddHandler colBtn.Click, Sub(s, e) SetAllGroups(False)
                endPanel.Children.Add(expBtn)
                endPanel.Children.Add(colBtn)
            End If

            If Not String.IsNullOrWhiteSpace(_window.Spec.HelpSurface) Then
                Dim helpLabel As String = If(_host.Strings IsNot Nothing, _host.Strings.Help, "Help")
                Dim helpBtn As New Button With {
                    .Content = New Global.Fms.UiKit.Glyphs.KitGlyph With {.GlyphId = "app.help"},
                    .ToolTip = helpLabel
                }
                System.Windows.Automation.AutomationProperties.SetName(helpBtn, helpLabel)
                helpBtn.SetResourceReference(FrameworkElement.StyleProperty, "Spike.ToolButton")
                AddHandler helpBtn.Click, Sub(s, e) _host.OpenHelp(_window.Spec.HelpSurface, "")
                endPanel.Children.Add(helpBtn)
            End If

            DockPanel.SetDock(endPanel, Dock.Right)
            _headerDock.Children.Add(endPanel)

            ' Start side of one-row page header: glyph (20 in identity ink), title (15 semibold), purpose (muted, trimmed)
            Dim startPanel As New DockPanel With {.LastChildFill = True, .VerticalAlignment = VerticalAlignment.Center}
            Dim glyphId As String = If(Not String.IsNullOrEmpty(_currentPage.GlyphId), _currentPage.GlyphId, node.GlyphId)
            If Not String.IsNullOrEmpty(glyphId) Then
                Dim pal As Global.Fms.UiKit.Host.KitPalette = _host.Palette()
                Dim inkBrush As Brush = Nothing
                If node.Ink IsNot Nothing AndAlso Not pal.IsHighContrast Then
                    Dim sb As New SolidColorBrush(node.Ink.Invoke(pal.IsDark))
                    sb.Freeze()
                    inkBrush = sb
                End If
                Dim headerGlyph As New Global.Fms.UiKit.Glyphs.KitGlyph With {
                    .GlyphId = glyphId,
                    .Ink = inkBrush,
                    .Side = 20.0 * m,
                    .Margin = New Thickness(0, 0, 8.0 * m, 0),
                    .VerticalAlignment = VerticalAlignment.Center
                }
                DockPanel.SetDock(headerGlyph, Dock.Left)
                startPanel.Children.Add(headerGlyph)
            End If

            Dim titleBlock As New TextBlock With {
                .Text = If(_currentPage.Caption IsNot Nothing, Global.Fms.UiKit.Host.KitText.PlainText(_currentPage.Caption.Invoke()), _currentPage.Id),
                .FontSize = 15.0 * m,
                .FontWeight = FontWeights.SemiBold,
                .VerticalAlignment = VerticalAlignment.Center,
                .Margin = New Thickness(0, 0, 12.0 * m, 0)
            }
            DockPanel.SetDock(titleBlock, Dock.Left)
            startPanel.Children.Add(titleBlock)

            If _currentPage.Purpose IsNot Nothing Then
                Dim purposeText As String = _currentPage.Purpose.Invoke()
                If Not String.IsNullOrEmpty(purposeText) Then
                    Dim purposeBlock As New TextBlock With {
                        .Text = purposeText,
                        .ToolTip = purposeText,
                        .TextTrimming = TextTrimming.CharacterEllipsis,
                        .VerticalAlignment = VerticalAlignment.Center
                    }
                    purposeBlock.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
                    startPanel.Children.Add(purposeBlock)
                End If
            End If
            _headerDock.Children.Add(startPanel)

            ' Page body
            Dim pageState = EnsurePageState(_currentPageId)
            Dim groupsStack As New StackPanel With {.Orientation = Orientation.Vertical}
            For Each grp As SpikeGroup In activeGroups
                Dim localGrp As SpikeGroup = grp
                Dim savedExp As Boolean? = Nothing
                Dim v As Boolean
                If pageState.Groups.TryGetValue(localGrp.Id, v) Then savedExp = v
                Dim el As FrameworkElement = SpikeRows.Build(localGrp, _host, _window, savedExp,
                                                             Sub(expanded)
                                                                 pageState.Groups(localGrp.Id) = expanded
                                                                 PersistNavState()
                                                             End Sub)
                _groupElements.Add(el)
                groupsStack.Children.Add(el)
            Next

            If activeList IsNot Nothing Then
                _bodyHost.RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto})
                _bodyHost.RowDefinitions.Add(New RowDefinition With {.Height = New GridLength(1, GridUnitType.Star)})
                If activeGroups.Count > 0 Then
                    Grid.SetRow(groupsStack, 0)
                    _bodyHost.Children.Add(groupsStack)
                End If
                _currentList = New SpikeList(activeList, _host, _window.Spec.ContextKey)
                Grid.SetRow(_currentList, 1)
                _bodyHost.Children.Add(_currentList)
            Else
                Dim sv As New ScrollViewer With {
                    .VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    .HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    .Content = groupsStack
                }
                _bodyHost.Children.Add(sv)
            End If
        End Sub

        Private Function ResolveInitialPageId() As String
            If Not String.IsNullOrEmpty(_navState.LastPageId) AndAlso
               _nodes.Any(Function(n) String.Equals(n.Id, _navState.LastPageId, StringComparison.Ordinal)) Then
                Return _navState.LastPageId
            End If
            If Not String.IsNullOrEmpty(_window.Spec.FirstPage) AndAlso
               _nodes.Any(Function(n) String.Equals(n.Id, _window.Spec.FirstPage, StringComparison.Ordinal)) Then
                Return _window.Spec.FirstPage
            End If
            Return If(_nodes.Count > 0, _nodes(0).Id, "")
        End Function

        Private Function EnsurePageState(pageId As String) As Global.Fms.UiKit.Host.PageState
            Dim ps As Global.Fms.UiKit.Host.PageState = Nothing
            If Not _navState.Pages.TryGetValue(pageId, ps) OrElse ps Is Nothing Then
                ps = New Global.Fms.UiKit.Host.PageState With {
                    .Groups = New Dictionary(Of String, Boolean)(StringComparer.Ordinal)
                }
                _navState.Pages(pageId) = ps
            End If
            If ps.Groups Is Nothing Then ps.Groups = New Dictionary(Of String, Boolean)(StringComparer.Ordinal)
            Return ps
        End Function

        Private Sub PersistNavState()
            If String.IsNullOrWhiteSpace(_window.Spec.ContextKey) Then Return
            _host.SaveNavState(_window.Spec.ContextKey, _navState)
        End Sub

        Private Sub OnWindowPreviewKeyDown(sender As Object, e As KeyEventArgs)
            If e.Key = Key.F1 AndAlso Not String.IsNullOrWhiteSpace(_window.Spec.HelpSurface) Then
                _host.OpenHelp(_window.Spec.HelpSurface, "")
                e.Handled = True
            ElseIf e.Key = Key.Escape AndAlso _window.Spec.Modal Then
                _window.Close()
                e.Handled = True
            ElseIf e.Key = Key.F AndAlso (Keyboard.Modifiers And ModifierKeys.Control) <> 0 AndAlso _currentList IsNot Nothing Then
                _currentList.FocusFilter()
                e.Handled = True
            ElseIf e.Key = Key.F6 Then
                If _railTree IsNot Nothing AndAlso Not _railTree.IsKeyboardFocusWithin Then
                    _railTree.Focus()
                ElseIf _currentList IsNot Nothing Then
                    _currentList.MoveFocus(New TraversalRequest(FocusNavigationDirection.First))
                Else
                    _bodyHost.MoveFocus(New TraversalRequest(FocusNavigationDirection.First))
                End If
                e.Handled = True
            End If
        End Sub

        Private Sub OnWindowClosed(sender As Object, e As EventArgs)
            If _currentPage IsNot Nothing AndAlso _currentPage.Closed IsNot Nothing Then
                _currentPage.Closed.Invoke()
                _currentPage.Closed = Nothing
            End If
            PersistNavState()
        End Sub

    End Class

End Namespace
