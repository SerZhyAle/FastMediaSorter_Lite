Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Input
Imports System.Windows.Threading
Imports Fms.UiKit.Host
Imports Fms.UiKit.Model
Imports Fms.UiKit.Probe

Namespace Lists

    ''' <summary>Filter box, choice facets and optional presentation switch above KitList.</summary>
    Friend NotInheritable Class ListToolRow
        Inherits Control

        Private ReadOnly _source As IListSource
        Private ReadOnly _store As ListStateStore
        Private ReadOnly _host As IKitHost
        Private ReadOnly _facetCombos As New Dictionary(Of String, ComboBox)(StringComparer.Ordinal)
        Private ReadOnly _filterTimer As DispatcherTimer

        Private _leftPanel As StackPanel
        Private _presentationHost As ContentControl
        Private _filterHost As ContentControl
        Private _filterBox As TextBox
        Private _filterPlaceholder As TextBlock
        Private _suppressEvents As Boolean

        Friend Event FilterApplied As Action(Of String)
        Friend Event FilterClearedAndReturnFocus As Action
        Friend Event FacetSelected As Action(Of String, String)
        Friend Event PresentationSelected As Action(Of ListPresentation)

        Friend Shared Function IsNeeded(source As IListSource) As Boolean
            If source Is Nothing Then Return False
            If source.Spec.Filter Then Return True
            If source.FacetIds.Count > 0 Then Return True
            Return HasMultiplePresentations(source.Spec)
        End Function

        Friend Shared Function HasMultiplePresentations(spec As ListSpec) As Boolean
            If spec Is Nothing OrElse Not spec.PresentationSwitch Then Return False
            Dim p As Integer = CInt(spec.Presentations)
            Dim count As Integer = 0
            If (p And CInt(ListPresentation.Details)) <> 0 Then count += 1
            If (p And CInt(ListPresentation.Compact)) <> 0 Then count += 1
            If (p And CInt(ListPresentation.Tiles)) <> 0 Then count += 1
            Return count > 1
        End Function

        Friend Sub New(source As IListSource, store As ListStateStore, host As IKitHost)
            If source Is Nothing Then Throw New ArgumentNullException(NameOf(source))
            If store Is Nothing Then Throw New ArgumentNullException(NameOf(store))
            _source = source
            _store = store
            _host = host
            Focusable = False
            SetResourceReference(StyleProperty, "Kit.ListToolRowStyle")

            _filterTimer = New DispatcherTimer(DispatcherPriority.Background) With {
                .Interval = TimeSpan.FromMilliseconds(150)
            }
            AddHandler _filterTimer.Tick, AddressOf OnFilterTimerTick
        End Sub

        Friend ReadOnly Property FilterText As String
            Get
                Return If(_filterBox?.Text, "")
            End Get
        End Property

        Public Overrides Sub OnApplyTemplate()
            MyBase.OnApplyTemplate()
            _leftPanel = TryCast(GetTemplateChild("PART_ToolStart"), StackPanel)
            _presentationHost = TryCast(GetTemplateChild("PART_PresentationHost"), ContentControl)
            _filterHost = TryCast(GetTemplateChild("PART_FilterHost"), ContentControl)
            BuildContents()
        End Sub

        Friend Sub FocusFilter()
            If _filterBox Is Nothing Then Return
            _filterBox.Focus()
            _filterBox.SelectAll()
        End Sub

        Friend Sub SyncFromStore()
            _suppressEvents = True
            Try
                For Each kv As KeyValuePair(Of String, ComboBox) In _facetCombos
                    Dim stored As String = ""
                    If _store.State.Facets IsNot Nothing Then
                        _store.State.Facets.TryGetValue(kv.Key, stored)
                    End If
                    SelectComboChoice(kv.Value, If(stored, ""))
                Next
                RebuildPresentationSwitch()
            Finally
                _suppressEvents = False
            End Try
        End Sub

        Friend Sub SetFilterTextForTest(text As String)
            If _filterBox Is Nothing Then Return
            _filterBox.Text = If(text, "")
        End Sub

        Friend Sub PressEscapeInFilterForTest()
            If _filterBox Is Nothing Then Return
            _filterTimer.Stop()
            _filterBox.Text = ""
            UpdatePlaceholderVisibility()
            RaiseEvent FilterApplied("")
            RaiseEvent FilterClearedAndReturnFocus()
        End Sub

        Friend Sub SelectFacetForTest(facetId As String, choiceId As String)
            Dim combo As ComboBox = Nothing
            If Not _facetCombos.TryGetValue(facetId, combo) Then Return
            SelectComboChoice(combo, If(choiceId, ""))
        End Sub

        Friend Sub RebuildPresentationSwitch()
            If _presentationHost Is Nothing Then Return
            If Not HasMultiplePresentations(_source.Spec) Then
                _presentationHost.Content = Nothing
                _presentationHost.Visibility = Visibility.Collapsed
                Return
            End If

            Dim m = If(_host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0))
            Dim strings = _host?.Strings
            Dim current = _store.CurrentPresentation()
            Dim panel As New StackPanel With {
                .Orientation = Orientation.Horizontal,
                .VerticalAlignment = VerticalAlignment.Center
            }

            Dim options As Tuple(Of ListPresentation, String)() = {
                Tuple.Create(ListPresentation.Details, If(strings?.ViewDetails, "Details")),
                Tuple.Create(ListPresentation.Compact, If(strings?.ViewCompact, "Compact")),
                Tuple.Create(ListPresentation.Tiles, If(strings?.ViewTiles, "Tiles"))
            }

            For Each opt In options
                If (_source.Spec.Presentations And opt.Item1) = 0 Then Continue For
                Dim capturedPres As ListPresentation = opt.Item1
                Dim btn As New Button With {
                    .Content = opt.Item2,
                    .MinHeight = m.ControlHeight,
                    .Padding = New Thickness(m.ToolbarPadX, 0, m.ToolbarPadX, 0),
                    .Margin = New Thickness(0, 0, m.ToolbarGap, 0)
                }
                btn.SetResourceReference(StyleProperty, If(current = capturedPres, "Kit.PrimaryCommand", "Kit.FlatCommand"))
                AutomationProperties.SetAutomationId(btn, "view:" & capturedPres.ToString().ToLowerInvariant())
                AutomationProperties.SetName(btn, opt.Item2)
                AddHandler btn.Click,
                    Sub(s, e)
                        e.Handled = True
                        If _suppressEvents Then Return
                        _store.SetPresentation(capturedPres)
                        RaiseEvent PresentationSelected(capturedPres)
                        RebuildPresentationSwitch()
                    End Sub
                panel.Children.Add(btn)
            Next

            _presentationHost.Content = panel
            _presentationHost.Visibility = Visibility.Visible
        End Sub

        Private Sub BuildContents()
            Dim m = If(_host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0))
            Dim strings = _host?.Strings

            If _leftPanel IsNot Nothing Then
                _leftPanel.Children.Clear()
                _facetCombos.Clear()

                For Each facetId As String In _source.FacetIds
                    Dim caption As String = _source.FacetCaption(facetId)
                    Dim choices As ChoiceItem() = If(_source.FacetChoices(facetId), Array.Empty(Of ChoiceItem)())

                    Dim lbl As New TextBlock With {
                        .Text = caption,
                        .VerticalAlignment = VerticalAlignment.Center,
                        .Margin = New Thickness(0, 0, m.ToolbarGap, 0)
                    }
                    lbl.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
                    _leftPanel.Children.Add(lbl)

                    Dim combo As New ComboBox With {
                        .MinHeight = m.ControlHeight,
                        .VerticalAlignment = VerticalAlignment.Center,
                        .Margin = New Thickness(0, 0, m.Gap, 0),
                        .DisplayMemberPath = NameOf(ChoiceItem.Text),
                        .SelectedValuePath = NameOf(ChoiceItem.Id),
                        .ItemsSource = choices
                    }
                    combo.SetResourceReference(FrameworkElement.StyleProperty, "Kit.ComboBox")
                    AutomationProperties.SetAutomationId(combo, "facet:" & facetId)
                    AutomationProperties.SetName(combo, caption)

                    Dim stored As String = ""
                    If _store.State.Facets IsNot Nothing Then
                        _store.State.Facets.TryGetValue(facetId, stored)
                    End If
                    SelectComboChoice(combo, If(stored, ""))

                    Dim capturedFacetId As String = facetId
                    AddHandler combo.SelectionChanged,
                        Sub(s, e)
                            If _suppressEvents Then Return
                            Dim chosen = TryCast(combo.SelectedItem, ChoiceItem)
                            Dim nextId As String = If(chosen?.Id, "")
                            _store.SetFacet(capturedFacetId, nextId)
                            RaiseEvent FacetSelected(capturedFacetId, nextId)
                        End Sub

                    _facetCombos(facetId) = combo
                    _leftPanel.Children.Add(combo)
                Next
            End If

            RebuildPresentationSwitch()

            If _filterHost IsNot Nothing Then
                If _source.Spec.Filter Then
                    Dim filterCaption As String = If(strings?.Filter, "Filter")
                    Dim border As New Border With {
                        .Width = m.FilterWidth,
                        .Height = m.ControlHeight
                    }
                    border.SetResourceReference(Border.BackgroundProperty, "Theme.SurfaceSunken")
                    border.SetResourceReference(Border.BorderBrushProperty, "Theme.Border")
                    border.SetResourceReference(Border.BorderThicknessProperty, "Metric.BorderThickness")

                    Dim inner As New Grid()
                    _filterPlaceholder = New TextBlock With {
                        .Text = filterCaption,
                        .VerticalAlignment = VerticalAlignment.Center,
                        .Margin = New Thickness(m.ToolbarPadX, 0, m.ToolbarPadX, 0),
                        .IsHitTestVisible = False
                    }
                    _filterPlaceholder.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")

                    _filterBox = New TextBox With {
                        .BorderThickness = New Thickness(0),
                        .Background = System.Windows.Media.Brushes.Transparent,
                        .VerticalContentAlignment = VerticalAlignment.Center,
                        .Padding = New Thickness(m.ToolbarPadX, 0, m.ToolbarPadX, 0)
                    }
                    _filterBox.SetResourceReference(TextBox.ForegroundProperty, "Theme.TextPrimary")
                    _filterBox.SetResourceReference(TextBox.CaretBrushProperty, "Theme.TextPrimary")
                    AutomationProperties.SetAutomationId(_filterBox, "list-filter")
                    AutomationProperties.SetName(_filterBox, filterCaption)

                    AddHandler _filterBox.TextChanged, AddressOf OnFilterTextChanged
                    AddHandler _filterBox.PreviewKeyDown, AddressOf OnFilterPreviewKeyDown

                    ProbeHint.SetAllow(_filterPlaceholder, ProbeAllow.Overlap)   ' a hint drawn inside the empty box
                    inner.Children.Add(_filterPlaceholder)
                    inner.Children.Add(_filterBox)
                    border.Child = inner

                    _filterHost.Content = border
                    _filterHost.Visibility = Visibility.Visible
                Else
                    _filterBox = Nothing
                    _filterPlaceholder = Nothing
                    _filterHost.Content = Nothing
                    _filterHost.Visibility = Visibility.Collapsed
                End If
            End If
        End Sub

        Private Sub OnFilterTextChanged(sender As Object, e As TextChangedEventArgs)
            UpdatePlaceholderVisibility()
            _filterTimer.Stop()
            _filterTimer.Start()
        End Sub

        Private Sub OnFilterTimerTick(sender As Object, e As EventArgs)
            _filterTimer.Stop()
            RaiseEvent FilterApplied(If(_filterBox?.Text, ""))
        End Sub

        Private Sub OnFilterPreviewKeyDown(sender As Object, e As KeyEventArgs)
            If e.Key = Key.Escape Then
                e.Handled = True
                _filterTimer.Stop()
                If _filterBox IsNot Nothing Then _filterBox.Text = ""
                UpdatePlaceholderVisibility()
                RaiseEvent FilterApplied("")
                RaiseEvent FilterClearedAndReturnFocus()
            End If
        End Sub

        Private Sub UpdatePlaceholderVisibility()
            If _filterPlaceholder Is Nothing OrElse _filterBox Is Nothing Then Return
            _filterPlaceholder.Visibility = If(String.IsNullOrEmpty(_filterBox.Text), Visibility.Visible, Visibility.Collapsed)
        End Sub

        Private Shared Sub SelectComboChoice(combo As ComboBox, choiceId As String)
            If combo Is Nothing Then Return
            Dim items = TryCast(combo.ItemsSource, IEnumerable(Of ChoiceItem))
            If items Is Nothing Then Return
            Dim found = items.FirstOrDefault(Function(c) String.Equals(If(c.Id, ""), choiceId, StringComparison.Ordinal))
            If found Is Nothing Then found = items.FirstOrDefault()
            combo.SelectedItem = found
        End Sub

    End Class

End Namespace
