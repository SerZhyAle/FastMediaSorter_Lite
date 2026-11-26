Imports System.Collections.ObjectModel
Imports System.ComponentModel
Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Controls.Primitives
Imports System.Windows.Data
Imports System.Windows.Input
Imports System.Windows.Media

Namespace Spike

    Friend NotInheritable Class SpikeRowItem
        Implements INotifyPropertyChanged

        Private _checked As Boolean
        Private _groupKey As String
        Private _groupCaption As String
        Private _isInfo As Boolean
        Private _cells As Dictionary(Of String, String)
        Private _cellInfo As Dictionary(Of String, Boolean)

        Public ReadOnly Property Key As String
        Public Property Raw As Object

        Public Property Checked As Boolean
            Get
                Return _checked
            End Get
            Set(value As Boolean)
                If _checked <> value Then
                    _checked = value
                    RaiseEvent PropertyChanged(Me, New PropertyChangedEventArgs(NameOf(Checked)))
                End If
            End Set
        End Property

        Public Property GroupKey As String
            Get
                Return _groupKey
            End Get
            Set(value As String)
                If _groupKey <> value Then
                    _groupKey = value
                    RaiseEvent PropertyChanged(Me, New PropertyChangedEventArgs(NameOf(GroupKey)))
                End If
            End Set
        End Property

        Public Property GroupCaption As String
            Get
                Return _groupCaption
            End Get
            Set(value As String)
                If _groupCaption <> value Then
                    _groupCaption = value
                    RaiseEvent PropertyChanged(Me, New PropertyChangedEventArgs(NameOf(GroupCaption)))
                End If
            End Set
        End Property

        Public Property IsInfo As Boolean
            Get
                Return _isInfo
            End Get
            Set(value As Boolean)
                If _isInfo <> value Then
                    _isInfo = value
                    RaiseEvent PropertyChanged(Me, New PropertyChangedEventArgs(NameOf(IsInfo)))
                End If
            End Set
        End Property

        Public Property Cells As Dictionary(Of String, String)
            Get
                Return _cells
            End Get
            Set(value As Dictionary(Of String, String))
                _cells = value
                RaiseEvent PropertyChanged(Me, New PropertyChangedEventArgs(NameOf(Cells)))
            End Set
        End Property

        Public Property CellInfo As Dictionary(Of String, Boolean)
            Get
                Return _cellInfo
            End Get
            Set(value As Dictionary(Of String, Boolean))
                _cellInfo = value
                RaiseEvent PropertyChanged(Me, New PropertyChangedEventArgs(NameOf(CellInfo)))
            End Set
        End Property

        Public Sub New(key As String, raw As Object)
            Me.Key = key
            Me.Raw = raw
            _cells = New Dictionary(Of String, String)(StringComparer.Ordinal)
            _cellInfo = New Dictionary(Of String, Boolean)(StringComparer.Ordinal)
        End Sub

        Public Event PropertyChanged As PropertyChangedEventHandler Implements INotifyPropertyChanged.PropertyChanged
    End Class

    ''' <summary>Internal abstraction for the three list candidates (DataGrid, ListView, ColumnsPanel).</summary>
    Friend Interface ISpikeListBody
        ReadOnly Property Element As FrameworkElement
        ReadOnly Property SelectedItems As IReadOnlyList(Of SpikeRowItem)
        ReadOnly Property RealizedRowCount As Integer
        Sub Bind(items As ObservableCollection(Of SpikeRowItem), view As ICollectionView)
        Sub SelectKeys(keys As HashSet(Of String))
        Sub ScrollToFraction(fraction As Double)
        Function BeginEdit(key As String, columnId As String) As Boolean
        Function CommitEdit() As Boolean
        Sub CancelEdit()
        Event SelectionChanged As EventHandler
        Event RowActivated As EventHandler
    End Interface

    ''' <summary>Command bar, filter box, header, rows, details pane, empty state - over one of three base
    ''' controls.</summary>
    Public NotInheritable Class SpikeList
        Inherits Grid

        Friend Shared CreateAlternativeBody As Func(Of SpikeListBase, SpikeListModel, Global.Fms.UiKit.Host.IKitHost, ISpikeListBody) =
            Function(kind, model, host)
                Select Case kind
                    Case SpikeListBase.ListView : Return New SpikeListA(model, host)
                    Case SpikeListBase.ColumnsPanel : Return New SpikeListC(model, host)
                    Case Else : Return Nothing
                End Select
            End Function

        Private ReadOnly _model As SpikeListModel
        Private ReadOnly _host As Global.Fms.UiKit.Host.IKitHost
        Private ReadOnly _contextKey As String
        Private ReadOnly _items As New ObservableCollection(Of SpikeRowItem)()
        Private ReadOnly _byKey As New Dictionary(Of String, SpikeRowItem)(StringComparer.Ordinal)
        Private ReadOnly _view As ICollectionView
        Private ReadOnly _cmdButtons As New List(Of Tuple(Of SpikeCommand, Button))()
        Private ReadOnly _menuItems As New List(Of Tuple(Of SpikeCommand, MenuItem))()
        Private ReadOnly _hiddenCols As New HashSet(Of String)(StringComparer.Ordinal)

        Private _filterBox As TextBox
        Private _grid As DataGrid
        Private _altBody As ISpikeListBody
        Private _emptyPanel As StackPanel
        Private _detailsBorder As Border
        Private _detailsText As TextBlock
        Private _editOverlay As Border
        Private _activeEditCommit As Func(Of Boolean)
        Private _activeEditCancel As Action
        Private _sortColumn As String = ""
        Private _sortDesc As Boolean
        Private _refreshHandler As EventHandler
        Private _suppressCheckCallback As Boolean

        Public Sub New(model As SpikeListModel, host As Global.Fms.UiKit.Host.IKitHost)
            Me.New(model, host, Nothing)
        End Sub

        Friend Sub New(model As SpikeListModel, host As Global.Fms.UiKit.Host.IKitHost, contextKey As String)
            If model Is Nothing Then Throw New ArgumentNullException(NameOf(model))
            If host Is Nothing Then Throw New ArgumentNullException(NameOf(host))

            _model = model
            _host = host
            _contextKey = contextKey
            _view = CollectionViewSource.GetDefaultView(_items)
            _view.Filter = AddressOf FilterPredicate

            Dim m As Double = Math.Max(0.5, host.Metrics().Factor)

            LoadPersistedState()

            RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto}) ' command bar / filter
            RowDefinitions.Add(New RowDefinition With {.Height = New GridLength(1, GridUnitType.Star)}) ' list / empty
            RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto}) ' inline edit bar
            RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto}) ' details pane

            Dim topBar As UIElement = BuildCommandAndFilterBar(m)
            If topBar IsNot Nothing Then
                Grid.SetRow(topBar, 0)
                Children.Add(topBar)
            End If

            Dim listContainer As New Grid()
            Grid.SetRow(listContainer, 1)

            If SpikeOptions.ListBase <> SpikeListBase.DataGrid AndAlso CreateAlternativeBody IsNot Nothing Then
                _altBody = CreateAlternativeBody(SpikeOptions.ListBase, _model, _host)
                If _altBody IsNot Nothing Then
                    _altBody.Bind(_items, _view)
                    AddHandler _altBody.SelectionChanged, Sub(s, e) OnSelectionChanged()
                    AddHandler _altBody.RowActivated, Sub(s, e) InvokeDefaultCommand()
                    listContainer.Children.Add(_altBody.Element)
                End If
            End If

            If _altBody Is Nothing Then
                _grid = BuildDataGrid(m)
                listContainer.Children.Add(_grid)
            End If

            _emptyPanel = BuildEmptyState(m)
            listContainer.Children.Add(_emptyPanel)
            Children.Add(listContainer)

            _editOverlay = New Border With {
                .Visibility = Visibility.Collapsed,
                .Padding = New Thickness(8.0 * m, 4.0 * m, 8.0 * m, 4.0 * m),
                .BorderThickness = New Thickness(0, 1, 0, 1)
            }
            _editOverlay.SetResourceReference(Border.BackgroundProperty, "Theme.SurfaceSunken")
            _editOverlay.SetResourceReference(Border.BorderBrushProperty, "Theme.AccentRing")
            Grid.SetRow(_editOverlay, 2)
            Children.Add(_editOverlay)

            If _model.Details IsNot Nothing Then
                _detailsBorder = New Border With {
                    .BorderThickness = New Thickness(1, 0, 1, 1),
                    .Padding = New Thickness(8.0 * m, 4.0 * m, 8.0 * m, 4.0 * m),
                    .Visibility = Visibility.Collapsed
                }
                _detailsBorder.SetResourceReference(Border.BackgroundProperty, "Theme.SurfaceWindow")
                _detailsBorder.SetResourceReference(Border.BorderBrushProperty, "Theme.Border")
                _detailsText = New TextBlock With {.TextWrapping = TextWrapping.Wrap}
                _detailsText.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
                _detailsBorder.Child = _detailsText
                Grid.SetRow(_detailsBorder, 3)
                Children.Add(_detailsBorder)
            End If

            If _model.GroupKey IsNot Nothing Then
                _view.GroupDescriptions.Add(New PropertyGroupDescription(NameOf(SpikeRowItem.GroupCaption)))
            End If

            _refreshHandler = Sub(s, e)
                                  If Dispatcher.CheckAccess() Then
                                      Sync()
                                  Else
                                      Dispatcher.BeginInvoke(New Action(AddressOf Sync))
                                  End If
                              End Sub
            AddHandler _model.RefreshRequested, _refreshHandler
            AddHandler Unloaded, Sub(s, e)
                                     RemoveHandler _model.RefreshRequested, _refreshHandler
                                     SavePersistedState()
                                 End Sub
            AddHandler KeyDown, AddressOf OnListKeyDown

            Sync()
            UpdateCommandStates()
        End Sub

        Public ReadOnly Property SelectedKeys As IReadOnlyList(Of String)
            Get
                Dim list As New List(Of String)()
                For Each item As SpikeRowItem In GetSelectedRowItems()
                    list.Add(item.Key)
                Next
                Return list
            End Get
        End Property

        Public ReadOnly Property RealizedRowCount As Integer
            Get
                If _altBody IsNot Nothing Then Return _altBody.RealizedRowCount
                If _grid Is Nothing Then Return 0
                Dim count As Integer = 0
                For i As Integer = 0 To _grid.Items.Count - 1
                    If _grid.ItemContainerGenerator.ContainerFromIndex(i) IsNot Nothing Then
                        count += 1
                    End If
                Next
                Return count
            End Get
        End Property

        Friend Sub FocusFilter()
            If _filterBox IsNot Nothing Then
                _filterBox.Focus()
                _filterBox.SelectAll()
            End If
        End Sub

        Public Sub ScrollToFraction(fraction As Double)
            Dim clamped As Double = Math.Max(0.0, Math.Min(1.0, fraction))
            If _altBody IsNot Nothing Then
                _altBody.ScrollToFraction(clamped)
                Return
            End If
            If _grid Is Nothing OrElse _items.Count = 0 Then Return
            Dim sv As ScrollViewer = FindDescendant(Of ScrollViewer)(_grid)
            If sv IsNot Nothing AndAlso sv.ScrollableHeight > 0 Then
                sv.ScrollToVerticalOffset(sv.ScrollableHeight * clamped)
            Else
                Dim idx As Integer = Math.Min(_items.Count - 1, Math.Max(0, CInt(Math.Floor((_items.Count - 1) * clamped))))
                _grid.ScrollIntoView(_items(idx))
            End If
        End Sub

        Public Sub Sync()
            Dim selected As New HashSet(Of String)(SelectedKeys, StringComparer.Ordinal)
            Dim rawList As List(Of Object) = If(_model.Load IsNot Nothing, _model.Load.Invoke().ToList(), New List(Of Object)())
            Dim seen As New HashSet(Of String)(StringComparer.Ordinal)

            _suppressCheckCallback = True
            Try
                For i As Integer = 0 To rawList.Count - 1
                    Dim raw As Object = rawList(i)
                    Dim key As String = If(_model.Key IsNot Nothing, _model.Key.Invoke(raw), i.ToString(Globalization.CultureInfo.InvariantCulture))
                    seen.Add(key)

                    Dim item As SpikeRowItem = Nothing
                    Dim isNew As Boolean = Not _byKey.TryGetValue(key, item)
                    If isNew Then
                        item = New SpikeRowItem(key, raw)
                        _byKey(key) = item
                        _items.Add(item)
                    Else
                        item.Raw = raw
                    End If

                    UpdateRowItem(item, raw)
                Next

                For i As Integer = _items.Count - 1 To 0 Step -1
                    If Not seen.Contains(_items(i).Key) Then
                        _byKey.Remove(_items(i).Key)
                        _items.RemoveAt(i)
                    End If
                Next
            Finally
                _suppressCheckCallback = False
            End Try

            _view.Refresh()
            RestoreSelection(selected)
            UpdateEmptyState()
            UpdateCommandStates()
            UpdateDetailsPane()
        End Sub

        Public Function BeginEdit(key As String, columnId As String) As Boolean
            If _altBody IsNot Nothing Then Return _altBody.BeginEdit(key, columnId)
            Dim col As SpikeColumn = _model.Columns.FirstOrDefault(Function(c) String.Equals(c.Id, columnId, StringComparison.Ordinal))
            If col Is Nothing OrElse col.Editor Is Nothing Then Return False
            Dim item As SpikeRowItem = Nothing
            If String.IsNullOrEmpty(key) OrElse Not _byKey.TryGetValue(key, item) Then Return False

            CancelEdit()
            Dim m As Double = Math.Max(0.5, _host.Metrics().Factor)

            Dim scEditor As SpikeShortcutEditor = TryCast(col.Editor, SpikeShortcutEditor)
            If scEditor IsNot Nothing Then
                Dim panel As New StackPanel()
                panel.SetResourceReference(FrameworkElement.StyleProperty, "Spike.ShortcutCell")
                Dim captured As Global.Fms.UiKit.Model.KeyChord? = Nothing
                Dim currentText As String = If(col.Text IsNot Nothing, col.Text.Invoke(item.Raw), "")

                Dim box As New TextBox With {
                    .Text = currentText,
                    .IsReadOnly = True,
                    .MinWidth = 220.0 * m,
                    .HorizontalAlignment = HorizontalAlignment.Left
                }
                box.SetResourceReference(FrameworkElement.StyleProperty, "Spike.TextBox")

                Dim errText As New TextBlock With {
                    .Visibility = Visibility.Collapsed,
                    .TextWrapping = TextWrapping.Wrap,
                    .Margin = New Thickness(0, 2.0 * m, 0, 0)
                }
                errText.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Danger")

                AddHandler box.PreviewKeyDown,
                    Sub(s, e)
                        e.Handled = True
                        Dim k As System.Windows.Input.Key = If(e.Key = System.Windows.Input.Key.System, e.SystemKey, e.Key)
                        If k = System.Windows.Input.Key.Escape Then
                            CancelEdit()
                            Return
                        End If
                        If k = System.Windows.Input.Key.Enter Then
                            CommitEdit()
                            Return
                        End If
                        If k = System.Windows.Input.Key.LeftCtrl OrElse k = System.Windows.Input.Key.RightCtrl OrElse
                           k = System.Windows.Input.Key.LeftShift OrElse k = System.Windows.Input.Key.RightShift OrElse
                           k = System.Windows.Input.Key.LeftAlt OrElse k = System.Windows.Input.Key.RightAlt OrElse
                           k = System.Windows.Input.Key.LWin OrElse k = System.Windows.Input.Key.RWin Then
                            Return
                        End If
                        Dim mods As ModifierKeys = Keyboard.Modifiers
                        Dim chord As New Global.Fms.UiKit.Model.KeyChord With {
                            .VirtualKey = KeyInterop.VirtualKeyFromKey(k),
                            .Control = (mods And ModifierKeys.Control) <> 0,
                            .Shift = (mods And ModifierKeys.Shift) <> 0,
                            .Alt = (mods And ModifierKeys.Alt) <> 0,
                            .Windows = (mods And ModifierKeys.Windows) <> 0
                        }
                        captured = chord
                        Dim formatted As String = If(scEditor.Format IsNot Nothing, scEditor.Format.Invoke(chord), "")
                        box.Text = If(String.IsNullOrEmpty(formatted), k.ToString(), formatted)
                        Dim msg As String = If(scEditor.Check IsNot Nothing, scEditor.Check.Invoke(item.Raw, chord), Nothing)
                        If String.IsNullOrEmpty(msg) Then
                            errText.Text = ""
                            errText.Visibility = Visibility.Collapsed
                        Else
                            errText.Text = msg
                            errText.Visibility = Visibility.Visible
                        End If
                    End Sub

                panel.Children.Add(box)
                panel.Children.Add(errText)
                _editOverlay.Child = panel
                _editOverlay.Visibility = Visibility.Visible
                _activeEditCommit = Function()
                                        If captured.HasValue AndAlso scEditor.Commit IsNot Nothing Then
                                            scEditor.Commit.Invoke(item.Raw, captured.Value)
                                        End If
                                        CancelEdit()
                                        Return True
                                    End Function
                _activeEditCancel = Sub()
                                        _editOverlay.Visibility = Visibility.Collapsed
                                        _editOverlay.Child = Nothing
                                        _activeEditCommit = Nothing
                                        _activeEditCancel = Nothing
                                    End Sub
                box.Focus()
                Return True
            End If

            Dim choiceEditor As SpikeChoiceEditor = TryCast(col.Editor, SpikeChoiceEditor)
            If choiceEditor IsNot Nothing Then
                Dim combo As New ComboBox With {
                    .DisplayMemberPath = "Value",
                    .SelectedValuePath = "Key",
                    .Width = 220.0 * m,
                    .HorizontalAlignment = HorizontalAlignment.Left
                }
                combo.SetResourceReference(FrameworkElement.StyleProperty, "Spike.ComboBox")
                combo.ItemsSource = If(choiceEditor.Choices IsNot Nothing, choiceEditor.Choices.Invoke(item.Raw), Array.Empty(Of KeyValuePair(Of String, String))())
                If choiceEditor.Current IsNot Nothing Then combo.SelectedValue = choiceEditor.Current.Invoke(item.Raw)
                AddHandler combo.SelectionChanged,
                    Sub(s, e)
                        If choiceEditor.Commit IsNot Nothing AndAlso combo.SelectedValue IsNot Nothing Then
                            choiceEditor.Commit.Invoke(item.Raw, CStr(combo.SelectedValue))
                        End If
                        CancelEdit()
                    End Sub
                _editOverlay.Child = combo
                _editOverlay.Visibility = Visibility.Visible
                _activeEditCommit = Function()
                                        If choiceEditor.Commit IsNot Nothing AndAlso combo.SelectedValue IsNot Nothing Then
                                            choiceEditor.Commit.Invoke(item.Raw, CStr(combo.SelectedValue))
                                        End If
                                        CancelEdit()
                                        Return True
                                    End Function
                _activeEditCancel = Sub()
                                        _editOverlay.Visibility = Visibility.Collapsed
                                        _editOverlay.Child = Nothing
                                        _activeEditCommit = Nothing
                                        _activeEditCancel = Nothing
                                    End Sub
                combo.Focus()
                Return True
            End If

            Return False
        End Function

        Public Function CommitEdit() As Boolean
            If _altBody IsNot Nothing Then Return _altBody.CommitEdit()
            If _activeEditCommit Is Nothing Then Return False
            Return _activeEditCommit.Invoke()
        End Function

        Public Sub CancelEdit()
            If _altBody IsNot Nothing Then
                _altBody.CancelEdit()
                Return
            End If
            If _activeEditCancel IsNot Nothing Then _activeEditCancel.Invoke()
        End Sub

        Private Sub UpdateRowItem(item As SpikeRowItem, raw As Object)
            If _model.CheckGet IsNot Nothing Then item.Checked = _model.CheckGet.Invoke(raw)
            If _model.RowInfo IsNot Nothing Then item.IsInfo = _model.RowInfo.Invoke(raw)
            If _model.GroupKey IsNot Nothing Then
                Dim gk As String = _model.GroupKey.Invoke(raw)
                item.GroupKey = gk
                item.GroupCaption = If(_model.GroupCaption IsNot Nothing, _model.GroupCaption.Invoke(gk), gk)
            End If
            Dim cells As New Dictionary(Of String, String)(_model.Columns.Count, StringComparer.Ordinal)
            Dim cellInfo As New Dictionary(Of String, Boolean)(_model.Columns.Count, StringComparer.Ordinal)
            For Each col As SpikeColumn In _model.Columns
                cells(col.Id) = If(col.Text IsNot Nothing, If(col.Text.Invoke(raw), ""), "")
                cellInfo(col.Id) = col.InfoTone IsNot Nothing AndAlso col.InfoTone.Invoke(raw)
            Next
            item.Cells = cells
            item.CellInfo = cellInfo
        End Sub

        Private Function FilterPredicate(obj As Object) As Boolean
            If _filterBox Is Nothing OrElse String.IsNullOrWhiteSpace(_filterBox.Text) Then Return True
            Dim item As SpikeRowItem = TryCast(obj, SpikeRowItem)
            If item Is Nothing Then Return True
            Dim q As String = _filterBox.Text.Trim()
            For Each v As String In item.Cells.Values
                If v IsNot Nothing AndAlso _host.UiCulture.CompareInfo.IndexOf(v, q, Globalization.CompareOptions.IgnoreCase) >= 0 Then
                    Return True
                End If
            Next
            Return False
        End Function

        Private Function BuildCommandAndFilterBar(m As Double) As UIElement
            If _model.Commands.Count = 0 AndAlso Not _model.Filter Then Return Nothing

            Dim bar As New DockPanel With {
                .MinHeight = 28.0 * m,
                .Margin = New Thickness(0, 0, 0, 4.0 * m),
                .LastChildFill = False
            }

            Dim leftWrap As New WrapPanel With {.Orientation = Orientation.Horizontal, .VerticalAlignment = VerticalAlignment.Center}
            Dim primary = _model.Commands.Where(Function(c) c.Primary AndAlso Not c.UnderMore).ToList()
            Dim normal = _model.Commands.Where(Function(c) Not c.Primary AndAlso Not c.Destructive AndAlso Not c.UnderMore).ToList()
            Dim destructive = _model.Commands.Where(Function(c) c.Destructive AndAlso Not c.Primary AndAlso Not c.UnderMore).ToList()
            Dim more = _model.Commands.Where(Function(c) c.UnderMore).ToList()

            For Each cmd As SpikeCommand In primary
                Dim btn As Button = CreateCommandButton(cmd, isPrimary:=True, m:=m)
                btn.Margin = New Thickness(0, 0, 8.0 * m, 2.0 * m)
                leftWrap.Children.Add(btn)
                _cmdButtons.Add(Tuple.Create(cmd, btn))
            Next

            For Each cmd As SpikeCommand In normal
                Dim btn As Button = CreateCommandButton(cmd, isPrimary:=False, m:=m)
                btn.Margin = New Thickness(0, 0, 2.0 * m, 2.0 * m)
                leftWrap.Children.Add(btn)
                _cmdButtons.Add(Tuple.Create(cmd, btn))
            Next

            If more.Count > 0 Then
                Dim moreCaption As String = If(_host.Strings IsNot Nothing, _host.Strings.More, "More")
                Dim moreBtn As New Button With {
                    .Content = Global.Fms.UiKit.Host.KitText.ToAccessText(moreCaption) & " ▾",
                    .Padding = New Thickness(6.0 * m, 0, 6.0 * m, 0),
                    .Margin = New Thickness(0, 0, 2.0 * m, 2.0 * m)
                }
                moreBtn.SetResourceReference(FrameworkElement.StyleProperty, "Spike.ToolButton")
                Dim moreMenu As New ContextMenu()
                moreMenu.SetResourceReference(FrameworkElement.StyleProperty, "Spike.Menu")
                For Each cmd As SpikeCommand In more
                    Dim mi As MenuItem = CreateMenuItem(cmd)
                    moreMenu.Items.Add(mi)
                    _menuItems.Add(Tuple.Create(cmd, mi))
                Next
                AddHandler moreBtn.Click, Sub(s, e)
                                              UpdateCommandStates()
                                              moreMenu.PlacementTarget = moreBtn
                                              moreMenu.Placement = PlacementMode.Bottom
                                              moreMenu.IsOpen = True
                                          End Sub
                leftWrap.Children.Add(moreBtn)
            End If

            For idx As Integer = 0 To destructive.Count - 1
                Dim cmd As SpikeCommand = destructive(idx)
                Dim btn As Button = CreateCommandButton(cmd, isPrimary:=False, m:=m)
                btn.SetResourceReference(Control.ForegroundProperty, "Theme.Danger")
                btn.Margin = New Thickness(If(idx = 0, 16.0 * m, 2.0 * m), 0, 2.0 * m, 2.0 * m)
                leftWrap.Children.Add(btn)
                _cmdButtons.Add(Tuple.Create(cmd, btn))
            Next

            DockPanel.SetDock(leftWrap, Dock.Left)
            bar.Children.Add(leftWrap)

            If _model.Filter Then
                _filterBox = New TextBox With {
                    .Width = 176.0 * m,
                    .VerticalAlignment = VerticalAlignment.Center
                }
                _filterBox.SetResourceReference(FrameworkElement.StyleProperty, "Spike.TextBox")
                Dim searchLabel As String = If(_host.Strings IsNot Nothing, _host.Strings.Search, "Search")
                System.Windows.Automation.AutomationProperties.SetName(_filterBox, searchLabel)
                _filterBox.ToolTip = searchLabel
                AddHandler _filterBox.TextChanged, Sub(s, e)
                                                       _view.Refresh()
                                                       UpdateEmptyState()
                                                   End Sub
                DockPanel.SetDock(_filterBox, Dock.Right)
                bar.Children.Add(_filterBox)
            End If

            Return bar
        End Function

        Private Function CreateCommandButton(cmd As SpikeCommand, isPrimary As Boolean, m As Double) As Button
            Dim cap As String = If(cmd.Caption IsNot Nothing, Global.Fms.UiKit.Host.KitText.ToAccessText(cmd.Caption.Invoke()), cmd.Id)
            Dim contentPanel As New StackPanel With {.Orientation = Orientation.Horizontal, .VerticalAlignment = VerticalAlignment.Center}
            If Not String.IsNullOrEmpty(cmd.GlyphId) Then
                Dim g As New Global.Fms.UiKit.Glyphs.KitGlyph With {
                    .GlyphId = cmd.GlyphId,
                    .Margin = New Thickness(0, 0, 6.0 * m, 0),
                    .VerticalAlignment = VerticalAlignment.Center
                }
                contentPanel.Children.Add(g)
            End If
            contentPanel.Children.Add(New AccessText With {.Text = cap, .VerticalAlignment = VerticalAlignment.Center})

            Dim btn As New Button With {
                .Content = contentPanel,
                .IsDefault = isPrimary,
                .Padding = New Thickness(If(isPrimary, 8.0 * m, 6.0 * m), 0, If(isPrimary, 8.0 * m, 6.0 * m), 0)
            }
            btn.SetResourceReference(FrameworkElement.StyleProperty, If(isPrimary, "Spike.Button", "Spike.ToolButton"))
            AddHandler btn.Click, Sub(s, e) ExecuteCommand(cmd)
            Return btn
        End Function

        Private Function CreateMenuItem(cmd As SpikeCommand) As MenuItem
            Dim cap As String = If(cmd.Caption IsNot Nothing, Global.Fms.UiKit.Host.KitText.ToAccessText(cmd.Caption.Invoke()), cmd.Id)
            Dim mi As New MenuItem With {.Header = cap}
            If cmd.Destructive Then mi.SetResourceReference(Control.ForegroundProperty, "Theme.Danger")
            AddHandler mi.Click, Sub(s, e) ExecuteCommand(cmd)
            Return mi
        End Function

        Private Function BuildDataGrid(m As Double) As DataGrid
            Dim dg As New DataGrid With {
                .AutoGenerateColumns = False,
                .IsReadOnly = True,
                .CanUserAddRows = False,
                .CanUserDeleteRows = False,
                .CanUserResizeRows = False,
                .HeadersVisibility = DataGridHeadersVisibility.Column,
                .GridLinesVisibility = DataGridGridLinesVisibility.None,
                .SelectionMode = If(_model.MultiSelect, DataGridSelectionMode.Extended, DataGridSelectionMode.Single),
                .SelectionUnit = DataGridSelectionUnit.FullRow,
                .BorderThickness = New Thickness(1),
                .ItemsSource = _view,
                .EnableRowVirtualization = True,
                .EnableColumnVirtualization = False
            }
            dg.SetResourceReference(Control.BackgroundProperty, "Theme.SurfaceRaised")
            dg.SetResourceReference(Control.ForegroundProperty, "Theme.TextPrimary")
            dg.SetResourceReference(Control.BorderBrushProperty, "Theme.Border")
            dg.SetResourceReference(DataGrid.RowStyleProperty, "Spike.ListRow")
            dg.SetResourceReference(DataGrid.ColumnHeaderStyleProperty, "Spike.ListHeader")

            VirtualizingPanel.SetIsVirtualizing(dg, True)
            VirtualizingPanel.SetVirtualizationMode(dg, VirtualizationMode.Recycling)
            VirtualizingPanel.SetScrollUnit(dg, ScrollUnit.Pixel)
            VirtualizingPanel.SetIsVirtualizingWhenGrouping(dg, True)

            If _model.CheckGet IsNot Nothing Then
                Dim checkFactory As New FrameworkElementFactory(GetType(CheckBox))
                checkFactory.SetBinding(ToggleButton.IsCheckedProperty, New Binding(NameOf(SpikeRowItem.Checked)) With {.Mode = BindingMode.TwoWay, .UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged})
                checkFactory.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center)
                checkFactory.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center)
                checkFactory.SetValue(FrameworkElement.MinWidthProperty, 20.0 * m)
                checkFactory.SetValue(FrameworkElement.MinHeightProperty, 20.0 * m)
                checkFactory.SetValue(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Center)
                checkFactory.SetValue(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center)
                checkFactory.AddHandler(ButtonBase.ClickEvent, New RoutedEventHandler(AddressOf OnRowCheckClick))
                Dim checkCol As New DataGridTemplateColumn With {
                    .Header = If(_model.CheckCaption IsNot Nothing, Global.Fms.UiKit.Host.KitText.PlainText(_model.CheckCaption.Invoke()), ""),
                    .Width = New DataGridLength(60.0 * m),
                    .CellTemplate = New DataTemplate With {.VisualTree = checkFactory}
                }
                dg.Columns.Add(checkCol)
            End If

            For Each col As SpikeColumn In _model.Columns
                Dim textFactory As New FrameworkElementFactory(GetType(TextBlock))
                textFactory.SetBinding(TextBlock.TextProperty, New Binding("Cells[" & col.Id & "]"))
                textFactory.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center)
                textFactory.SetValue(TextBlock.PaddingProperty, New Thickness(6.0 * m, 1.0 * m, 6.0 * m, 1.0 * m))
                If col.WrapLines > 1 Then
                    textFactory.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap)
                Else
                    textFactory.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis)
                End If
                If col.LtrValue Then
                    textFactory.SetValue(FrameworkElement.FlowDirectionProperty, FlowDirection.LeftToRight)
                End If
                If col.AlignEnd Then
                    textFactory.SetValue(TextBlock.TextAlignmentProperty, TextAlignment.Right)
                End If

                Dim dgCol As New DataGridTemplateColumn With {
                    .Header = If(col.Caption IsNot Nothing, Global.Fms.UiKit.Host.KitText.PlainText(col.Caption.Invoke()), col.Id),
                    .MinWidth = col.MinWidth * m,
                    .Width = If(col.Weight > 0, New DataGridLength(col.Weight, DataGridLengthUnitType.Star), DataGridLength.Auto),
                    .SortMemberPath = "Cells[" & col.Id & "]",
                    .CellTemplate = New DataTemplate With {.VisualTree = textFactory},
                    .Visibility = If(_hiddenCols.Contains(col.Id) AndAlso Not col.Required, Visibility.Collapsed, Visibility.Visible)
                }
                dgCol.HeaderStringFormat = col.Id
                dg.Columns.Add(dgCol)
            Next

            If _model.GroupKey IsNot Nothing Then
                Dim gs As New GroupStyle()
                Dim expFactory As New FrameworkElementFactory(GetType(Expander))
                expFactory.SetValue(Expander.IsExpandedProperty, True)
                expFactory.SetValue(FrameworkElement.MinHeightProperty, 24.0 * m)
                expFactory.SetBinding(HeaderedContentControl.HeaderProperty, New Binding("Name"))
                expFactory.SetResourceReference(Control.BackgroundProperty, "Theme.Band")
                expFactory.SetResourceReference(Control.ForegroundProperty, "Theme.TextPrimary")
                Dim ipFactory As New FrameworkElementFactory(GetType(ItemsPresenter))
                expFactory.AppendChild(ipFactory)
                Dim ct As New ControlTemplate(GetType(GroupItem)) With {.VisualTree = expFactory}
                Dim st As New Style(GetType(GroupItem))
                st.Setters.Add(New Setter(Control.TemplateProperty, ct))
                gs.ContainerStyle = st
                dg.GroupStyle.Add(gs)
            End If

            If _model.Commands.Count > 0 Then
                Dim rowMenu As New ContextMenu()
                rowMenu.SetResourceReference(FrameworkElement.StyleProperty, "Spike.Menu")
                For Each cmd As SpikeCommand In _model.Commands
                    Dim mi As MenuItem = CreateMenuItem(cmd)
                    rowMenu.Items.Add(mi)
                    _menuItems.Add(Tuple.Create(cmd, mi))
                Next
                AddHandler rowMenu.Opened, Sub(s, e) UpdateCommandStates()
                dg.ContextMenu = rowMenu
            End If

            ' Header context menu for column chooser
            Dim colMenu As New ContextMenu()
            colMenu.SetResourceReference(FrameworkElement.StyleProperty, "Spike.Menu")
            Dim colsTitle As String = If(_host.Strings IsNot Nothing, _host.Strings.Columns, "Columns..")
            Dim titleItem As New MenuItem With {.Header = colsTitle, .IsEnabled = False}
            colMenu.Items.Add(titleItem)
            For i As Integer = 0 To _model.Columns.Count - 1
                Dim c As SpikeColumn = _model.Columns(i)
                Dim colIndex As Integer = i + If(_model.CheckGet IsNot Nothing, 1, 0)
                Dim mi As New MenuItem With {
                    .Header = If(c.Caption IsNot Nothing, Global.Fms.UiKit.Host.KitText.PlainText(c.Caption.Invoke()), c.Id),
                    .IsCheckable = True,
                    .IsChecked = Not _hiddenCols.Contains(c.Id),
                    .IsEnabled = Not c.Required
                }
                AddHandler mi.Click, Sub(s, e)
                                         If c.Required Then Return
                                         If mi.IsChecked Then
                                             _hiddenCols.Remove(c.Id)
                                             dg.Columns(colIndex).Visibility = Visibility.Visible
                                         Else
                                             _hiddenCols.Add(c.Id)
                                             dg.Columns(colIndex).Visibility = Visibility.Collapsed
                                         End If
                                         SavePersistedState()
                                     End Sub
                colMenu.Items.Add(mi)
            Next
            AddHandler dg.ContextMenuOpening,
                Sub(s, e)
                    Dim dep As DependencyObject = TryCast(e.OriginalSource, DependencyObject)
                    While dep IsNot Nothing
                        If TypeOf dep Is DataGridColumnHeader Then
                            colMenu.IsOpen = True
                            e.Handled = True
                            Return
                        End If
                        dep = VisualTreeHelper.GetParent(dep)
                    End While
                End Sub

            AddHandler dg.SelectionChanged, Sub(s, e) OnSelectionChanged()
            AddHandler dg.MouseDoubleClick, Sub(s, e) InvokeDefaultCommand()
            AddHandler dg.Sorting,
                Sub(s, e)
                    e.Handled = True
                    Dim colId As String = TryCast(e.Column.HeaderStringFormat, String)
                    If String.IsNullOrEmpty(colId) Then Return
                    If String.Equals(_sortColumn, colId, StringComparison.Ordinal) Then
                        _sortDesc = Not _sortDesc
                    Else
                        _sortColumn = colId
                        _sortDesc = False
                    End If
                    ApplySort()
                    SavePersistedState()
                End Sub

            Return dg
        End Function

        Private Sub OnRowCheckClick(sender As Object, e As RoutedEventArgs)
            If _suppressCheckCallback OrElse _model.CheckSet Is Nothing Then Return
            Dim cb As CheckBox = TryCast(sender, CheckBox)
            If cb Is Nothing Then Return
            Dim item As SpikeRowItem = TryCast(cb.DataContext, SpikeRowItem)
            If item Is Nothing Then Return
            _model.CheckSet.Invoke(item.Raw, cb.IsChecked.GetValueOrDefault(False))
        End Sub

        Private Sub ApplySort()
            _view.SortDescriptions.Clear()
            If String.IsNullOrEmpty(_sortColumn) Then Return
            Dim lcv As ListCollectionView = TryCast(_view, ListCollectionView)
            If lcv IsNot Nothing Then
                Dim colId As String = _sortColumn
                Dim desc As Boolean = _sortDesc
                lcv.CustomSort = New SpikeRowComparer(colId, desc, _host.UiCulture)
            End If
        End Sub

        Private NotInheritable Class SpikeRowComparer
            Implements System.Collections.IComparer

            Private ReadOnly _colId As String
            Private ReadOnly _desc As Boolean
            Private ReadOnly _culture As Globalization.CultureInfo

            Public Sub New(colId As String, desc As Boolean, culture As Globalization.CultureInfo)
                _colId = colId
                _desc = desc
                _culture = If(culture, Globalization.CultureInfo.CurrentCulture)
            End Sub

            Public Function Compare(x As Object, y As Object) As Integer Implements System.Collections.IComparer.Compare
                Dim a As SpikeRowItem = TryCast(x, SpikeRowItem)
                Dim b As SpikeRowItem = TryCast(y, SpikeRowItem)
                If a Is Nothing OrElse b Is Nothing Then Return 0
                Dim sa As String = ""
                Dim sb As String = ""
                a.Cells.TryGetValue(_colId, sa)
                b.Cells.TryGetValue(_colId, sb)
                Dim cmp As Integer = _culture.CompareInfo.Compare(If(sa, ""), If(sb, ""), Globalization.CompareOptions.IgnoreCase)
                Return If(_desc, -cmp, cmp)
            End Function
        End Class

        Private Function BuildEmptyState(m As Double) As StackPanel
            Dim panel As New StackPanel With {
                .HorizontalAlignment = HorizontalAlignment.Center,
                .VerticalAlignment = VerticalAlignment.Center,
                .Visibility = Visibility.Collapsed,
                .Margin = New Thickness(16.0 * m)
            }
            Dim title As New TextBlock With {
                .Text = If(_model.EmptyTitle IsNot Nothing, _model.EmptyTitle.Invoke(), If(_host.Strings IsNot Nothing, _host.Strings.NothingFound, "")),
                .FontWeight = FontWeights.SemiBold,
                .HorizontalAlignment = HorizontalAlignment.Center,
                .TextWrapping = TextWrapping.Wrap
            }
            title.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
            panel.Children.Add(title)
            If _model.EmptyHint IsNot Nothing Then
                Dim hint As New TextBlock With {
                    .Text = _model.EmptyHint.Invoke(),
                    .Margin = New Thickness(0, 4.0 * m, 0, 0),
                    .HorizontalAlignment = HorizontalAlignment.Center,
                    .TextWrapping = TextWrapping.Wrap
                }
                hint.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
                panel.Children.Add(hint)
            End If
            Return panel
        End Function

        Private Sub UpdateEmptyState()
            Dim hasRows As Boolean = Not _view.IsEmpty
            If _emptyPanel IsNot Nothing Then
                _emptyPanel.Visibility = If(hasRows, Visibility.Collapsed, Visibility.Visible)
            End If
        End Sub

        Private Sub OnSelectionChanged()
            UpdateCommandStates()
            UpdateDetailsPane()
        End Sub

        Private Sub UpdateDetailsPane()
            If _detailsBorder Is Nothing OrElse _model.Details Is Nothing Then Return
            Dim sel = GetSelectedRowItems()
            If sel.Count = 1 Then
                _detailsText.Text = If(_model.Details.Invoke(sel(0).Raw), "")
                _detailsBorder.Visibility = Visibility.Visible
            Else
                _detailsBorder.Visibility = Visibility.Collapsed
            End If
        End Sub

        Private Sub UpdateCommandStates()
            Dim count As Integer = GetSelectedRowItems().Count
            For Each pair In _cmdButtons
                pair.Item2.IsEnabled = IsCommandEnabled(pair.Item1, count)
            Next
            For Each pair In _menuItems
                pair.Item2.IsEnabled = IsCommandEnabled(pair.Item1, count)
            Next
        End Sub

        Private Shared Function IsCommandEnabled(cmd As SpikeCommand, selectedCount As Integer) As Boolean
            Select Case cmd.Selection
                Case SpikeSelection.One : Return selectedCount = 1
                Case SpikeSelection.OneOrMore : Return selectedCount >= 1
                Case Else : Return True
            End Select
        End Function

        Private Function GetSelectedRowItems() As IReadOnlyList(Of SpikeRowItem)
            If _altBody IsNot Nothing Then Return _altBody.SelectedItems
            Dim result As New List(Of SpikeRowItem)()
            If _grid IsNot Nothing Then
                For Each obj As Object In _grid.SelectedItems
                    Dim item As SpikeRowItem = TryCast(obj, SpikeRowItem)
                    If item IsNot Nothing Then result.Add(item)
                Next
            End If
            Return result
        End Function

        Private Sub RestoreSelection(keys As HashSet(Of String))
            If keys.Count = 0 Then Return
            If _altBody IsNot Nothing Then
                _altBody.SelectKeys(keys)
                Return
            End If
            If _grid Is Nothing Then Return
            _grid.SelectedItems.Clear()
            For Each item As SpikeRowItem In _items
                If keys.Contains(item.Key) Then
                    _grid.SelectedItems.Add(item)
                End If
            Next
        End Sub

        Private Sub InvokeDefaultCommand()
            If String.IsNullOrEmpty(_model.DefaultCommandId) Then Return
            Dim cmd As SpikeCommand = _model.Commands.FirstOrDefault(Function(c) String.Equals(c.Id, _model.DefaultCommandId, StringComparison.Ordinal))
            If cmd IsNot Nothing Then ExecuteCommand(cmd)
        End Sub

        Private Sub ExecuteCommand(cmd As SpikeCommand)
            Dim sel = GetSelectedRowItems()
            If Not IsCommandEnabled(cmd, sel.Count) Then Return
            Dim win As Window = Window.GetWindow(Me)
            Dim rawRows As List(Of Object) = sel.Select(Function(r) r.Raw).ToList()
            Dim ctx As New SpikeRunContext(win, rawRows)

            If cmd.Confirm IsNot Nothing Then
                If Not SpikeAsk.Show(win, _host, cmd.Confirm, ctx) Then Return
            End If
            If cmd.Run IsNot Nothing Then
                cmd.Run.Invoke(ctx)
            End If
            Dim kitWin As Global.Fms.UiKit.Shell.KitWindow = TryCast(win, Global.Fms.UiKit.Shell.KitWindow)
            If kitWin IsNot Nothing Then
                Dim shell As SpikeShell = SpikeWindows.ShellOf(kitWin)
                If shell IsNot Nothing Then shell.RefreshStatus()
            End If
        End Sub

        Private Sub OnListKeyDown(sender As Object, e As KeyEventArgs)
            If _editOverlay.Visibility = Visibility.Visible Then Return
            If e.Key = Key.Enter AndAlso Keyboard.Modifiers = ModifierKeys.None Then
                InvokeDefaultCommand()
                e.Handled = True
                Return
            End If
            Dim vk As Integer = KeyInterop.VirtualKeyFromKey(If(e.Key = Key.System, e.SystemKey, e.Key))
            Dim mods As ModifierKeys = Keyboard.Modifiers
            For Each cmd As SpikeCommand In _model.Commands
                If cmd.Chord.VirtualKey = 0 Then Continue For
                If cmd.Chord.VirtualKey = vk AndAlso
                   cmd.Chord.Control = ((mods And ModifierKeys.Control) <> 0) AndAlso
                   cmd.Chord.Shift = ((mods And ModifierKeys.Shift) <> 0) AndAlso
                   cmd.Chord.Alt = ((mods And ModifierKeys.Alt) <> 0) Then
                    ExecuteCommand(cmd)
                    e.Handled = True
                    Return
                End If
            Next
        End Sub

        Private Sub LoadPersistedState()
            If String.IsNullOrWhiteSpace(_contextKey) Then Return
            Dim st As Global.Fms.UiKit.Host.ListState = _host.LoadListState(_contextKey, _model.Id)
            If st Is Nothing Then Return
            If Not String.IsNullOrEmpty(st.SortColumn) Then
                _sortColumn = st.SortColumn
                _sortDesc = st.SortDescending
            End If
            If st.Visible IsNot Nothing AndAlso st.Visible.Length > 0 Then
                Dim vis As New HashSet(Of String)(st.Visible, StringComparer.Ordinal)
                For Each col As SpikeColumn In _model.Columns
                    If Not col.Required AndAlso Not vis.Contains(col.Id) Then _hiddenCols.Add(col.Id)
                Next
            End If
        End Sub

        Private Sub SavePersistedState()
            If String.IsNullOrWhiteSpace(_contextKey) Then Return
            Dim visible As String() = _model.Columns.Where(Function(c) c.Required OrElse Not _hiddenCols.Contains(c.Id)).Select(Function(c) c.Id).ToArray()
            Dim st As New Global.Fms.UiKit.Host.ListState With {
                .Visible = visible,
                .SortColumn = _sortColumn,
                .SortDescending = _sortDesc,
                .Order = _model.Columns.Select(Function(c) c.Id).ToArray()
            }
            _host.SaveListState(_contextKey, _model.Id, st)
        End Sub

        Private Shared Function FindDescendant(Of T As DependencyObject)(root As DependencyObject) As T
            If root Is Nothing Then Return Nothing
            Dim count As Integer = VisualTreeHelper.GetChildrenCount(root)
            For i As Integer = 0 To count - 1
                Dim child As DependencyObject = VisualTreeHelper.GetChild(root, i)
                If TypeOf child Is T Then Return DirectCast(child, T)
                Dim nested As T = FindDescendant(Of T)(child)
                If nested IsNot Nothing Then Return nested
            Next
            Return Nothing
        End Function

    End Class

End Namespace
