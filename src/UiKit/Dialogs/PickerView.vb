Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Input
Imports System.Windows.Media
Imports Sza.UiKit.Controls
Imports Sza.UiKit.Glyphs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Lists
Imports Sza.UiKit.Model
Imports Microsoft.Win32

Namespace Dialogs

    ''' <summary>D6 - path or candidate picker dialog view.</summary>
    Friend NotInheritable Class PickerView
        Implements IDialogView

        ''' <summary>Rows of height a candidate list asks for before the user sizes the dialog. A finite height keeps
        ''' the list virtualized: the dialog is measured by content, which offers unbounded height.</summary>
        Private Const CandidateRowsCap As Integer = 18

        Private ReadOnly _spec As PickerDialog
        Private ReadOnly _host As IKitHost
        Private ReadOnly _root As Grid
        Private ReadOnly _answers As DialogAnswer()
        Private _dialog As KitDialog

        ' Path mode
        Private _pathBox As TextBox
        Private _browseButton As Button
        Private _errorText As TextBlock

        ' Candidates mode
        Private _list As KitList
        Private _candidatesLoadStarted As Boolean
        Private _previewHost As Border
        Private _candidatesGrid As Grid
        Private _previewColumn As ColumnDefinition
        Private _previewRow As RowDefinition
        Private _previewBeside As Boolean = True

        ' LivePreview mode
        Private _liveFrame As Border
        Private _liveImage As Image
        Private _liveStatus As TextBlock
        Private _liveHandle As IDisposable
        Private _liveClosed As Boolean

        Public Event AnswersChanged As EventHandler Implements IDialogView.AnswersChanged

        Friend Sub New(spec As PickerDialog, host As IKitHost)
            If spec Is Nothing Then Throw New ArgumentNullException(NameOf(spec))
            _spec = spec
            _host = host
            _answers = If(spec.Answers IsNot Nothing AndAlso spec.Answers.Length > 0,
                          spec.Answers,
                          AnswerRules.Defaults(spec, host?.Strings))
            _root = New Grid()
            If Not String.IsNullOrEmpty(spec.Subject) Then
                Dim m = CurrentMetrics()
                _root.RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto})
                _root.RowDefinitions.Add(New RowDefinition With {.Height = New GridLength(1, GridUnitType.Star)})
                Dim subj As New TextBlock With {
                    .TextWrapping = TextWrapping.Wrap,
                    .Margin = New Thickness(0, 0, 0, m.GroupGap)
                }
                KitBidi.SetText(subj, spec.Subject)
                subj.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextPrimary")
                Grid.SetRow(subj, 0)
                _root.Children.Add(subj)
            End If

            Select Case spec.Kind
                Case PickerKind.Path
                    BuildPathLayout()
                Case PickerKind.LivePreview
                    BuildLivePreviewLayout()
                Case Else
                    BuildCandidatesLayout()
            End Select
        End Sub

        Friend ReadOnly Property PathBox As TextBox
            Get
                Return _pathBox
            End Get
        End Property

        Friend ReadOnly Property CandidateList As KitList
            Get
                Return _list
            End Get
        End Property

        Friend ReadOnly Property LiveImage As Image
            Get
                Return _liveImage
            End Get
        End Property

        Friend ReadOnly Property LiveStatusText As String
            Get
                Return KitBidi.ShownText(_liveStatus)
            End Get
        End Property

        Friend ReadOnly Property ErrorMessage As String
            Get
                Return KitBidi.ShownText(_errorText)
            End Get
        End Property

        Public ReadOnly Property Content As FrameworkElement Implements IDialogView.Content
            Get
                Return _root
            End Get
        End Property

        Public ReadOnly Property Answers As IReadOnlyList(Of DialogAnswer) Implements IDialogView.Answers
            Get
                Return _answers
            End Get
        End Property

        Public ReadOnly Property LeadingCommands As IReadOnlyList(Of FrameworkElement) Implements IDialogView.LeadingCommands
            Get
                Return Array.Empty(Of FrameworkElement)()
            End Get
        End Property

        Public ReadOnly Property InitialFocus As IInputElement Implements IDialogView.InitialFocus
            Get
                If _spec.Kind = PickerKind.Path Then Return _pathBox
                If _spec.Kind = PickerKind.LivePreview Then Return Nothing
                Return _list
            End Get
        End Property

        Public ReadOnly Property Resizable As Boolean Implements IDialogView.Resizable
            Get
                Return True
            End Get
        End Property

        Public Function AnswerAsync(answer As DialogAnswer) As Task(Of DialogOutcome) Implements IDialogView.AnswerAsync
            If answer.Role = AnswerRole.Cancel Then
                Return Task.FromResult(New DialogOutcome(answer.Id, answer.Role, False, Nothing, Nothing))
            End If

            If _spec.ExtraAnswer IsNot Nothing AndAlso String.Equals(answer.Id, _spec.ExtraAnswer.Id, StringComparison.Ordinal) Then
                Return Task.FromResult(New DialogOutcome(answer.Id, answer.Role, False, Nothing, Nothing))
            End If

            If _spec.Kind = PickerKind.LivePreview Then
                Return Task.FromResult(Of DialogOutcome)(Nothing)
            End If

            Dim picked As String = CurrentPickedValue()
            If _spec.Kind = PickerKind.Candidates AndAlso String.IsNullOrEmpty(picked) Then
                Return Task.FromResult(Of DialogOutcome)(Nothing)
            End If

            If _spec.Validate IsNot Nothing Then
                Dim problem = _spec.Validate.Invoke(picked)
                If Not String.IsNullOrEmpty(problem) Then
                    ShowError(problem)
                    Return Task.FromResult(Of DialogOutcome)(Nothing)
                End If
            End If

            ShowError("")
            Return Task.FromResult(New DialogOutcome(answer.Id, answer.Role, False, Nothing, picked))
        End Function

        Public Sub Opened(dialog As KitDialog) Implements IDialogView.Opened
            _dialog = dialog
            If _spec.Kind = PickerKind.Candidates Then
                If _dialog IsNot Nothing Then
                    _dialog.LetBodyFill()
                    AddHandler _dialog.SizeChanged, AddressOf OnDialogSizeChanged
                    ArrangePreviewLayout()
                End If
                UpdateOkEnabled()
                If _list IsNot Nothing AndAlso Not _candidatesLoadStarted Then
                    _candidatesLoadStarted = True
                    Dim unused = RefreshAndSelectInitialAsync()
                End If
            ElseIf _spec.Kind = PickerKind.LivePreview Then
                StartLivePreview()
            ElseIf _pathBox IsNot Nothing Then
                _pathBox.Focus()
                _pathBox.SelectAll()
            End If
        End Sub

        Public Sub Closed() Implements IDialogView.Closed
            If _dialog IsNot Nothing Then
                RemoveHandler _dialog.SizeChanged, AddressOf OnDialogSizeChanged
            End If
            If _spec.Kind = PickerKind.LivePreview Then
                StopLivePreview()
            End If
        End Sub

        Friend Sub SelectKnownPlaceForTest(placeId As String)
            If _pathBox Is Nothing Then Return
            _pathBox.Text = If(placeId, "")
            ShowError("")
        End Sub

        Private Sub BuildPathLayout()
            Dim m = CurrentMetrics()
            Dim stack As New StackPanel()

            Dim inputRow As New Grid()
            inputRow.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})
            inputRow.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})

            _pathBox = New TextBox With {
                .Text = If(_spec.Initial, ""),
                .FlowDirection = FlowDirection.LeftToRight,
                .MinHeight = m.ControlHeight,
                .VerticalContentAlignment = VerticalAlignment.Center
            }
            _pathBox.SetResourceReference(FrameworkElement.StyleProperty, "Dialog.PickerPathBox")
            AutomationProperties.SetAutomationId(_pathBox, "picker-path")
            AutomationProperties.SetName(_pathBox, KitText.PlainText(_spec.Title))
            AddHandler _pathBox.TextChanged, Sub(s, e) ShowError("")
            Grid.SetColumn(_pathBox, 0)
            inputRow.Children.Add(_pathBox)

            Dim browseText = If(_host?.Strings?.Browse, "Browse..")
            _browseButton = New Button With {
                .Content = New AccessText With {.Text = KitText.ToAccessText(browseText)},
                .MinHeight = m.ControlHeight,
                .Margin = New Thickness(m.AnswerGap, 0, 0, 0),
                .Padding = New Thickness(m.ButtonPadX, 0, m.ButtonPadX, 0)
            }
            _browseButton.SetResourceReference(FrameworkElement.StyleProperty, "Dialog.AnswerButton")
            AutomationProperties.SetAutomationId(_browseButton, "picker-browse")
            AutomationProperties.SetName(_browseButton, KitText.PlainText(browseText))
            AddHandler _browseButton.Click, AddressOf OnBrowseClick
            Grid.SetColumn(_browseButton, 1)
            inputRow.Children.Add(_browseButton)

            stack.Children.Add(inputRow)

            _errorText = New TextBlock With {
                .TextWrapping = TextWrapping.Wrap,
                .Margin = New Thickness(0, m.ToolbarGap, 0, 0),
                .Visibility = Visibility.Collapsed
            }
            _errorText.SetResourceReference(TextBlock.ForegroundProperty, "Theme.DangerInk")
            stack.Children.Add(_errorText)

            Dim places = If(_spec.KnownPlaces IsNot Nothing, _spec.KnownPlaces.Invoke(), Nothing)
            If places IsNot Nothing AndAlso places.Length > 0 Then
                Dim placesPanel As New StackPanel With {.Margin = New Thickness(0, m.GroupGap, 0, 0)}
                For Each place As ChoiceItem In places
                    If place Is Nothing Then Continue For
                    Dim captured = place
                    Dim rowContent As New StackPanel With {
                        .Orientation = Orientation.Horizontal,
                        .VerticalAlignment = VerticalAlignment.Center
                    }
                    Dim glyphId = If(String.IsNullOrEmpty(place.Image), "content.folder", place.Image)
                    Dim placeGlyph As New KitGlyph With {
                        .GlyphId = glyphId,
                        .Side = m.Glyph,
                        .Margin = New Thickness(0, 0, m.AnswerGap, 0),
                        .VerticalAlignment = VerticalAlignment.Center
                    }
                    Probe.ProbeHint.SetAllow(placeGlyph, Probe.ProbeAllow.Decorative)
                    rowContent.Children.Add(placeGlyph)
                    Dim placeText As New TextBlock With {.VerticalAlignment = VerticalAlignment.Center}
                    KitBidi.SetText(placeText, place.Text)
                    rowContent.Children.Add(placeText)
                    Dim btn As New Button With {
                        .Content = rowContent,
                        .HorizontalContentAlignment = HorizontalAlignment.Left,
                        .MinHeight = m.RowHeight,
                        .Margin = New Thickness(0, 0, 0, m.ToolbarGap)
                    }
                    btn.SetResourceReference(FrameworkElement.StyleProperty, "Dialog.PickerPlaceButton")
                    AutomationProperties.SetAutomationId(btn, "place:" & place.Id)
                    AutomationProperties.SetName(btn, KitText.PlainText(place.Text))
                    AddHandler btn.Click,
                        Sub(s, e)
                            _pathBox.Text = captured.Id
                            ShowError("")
                            _pathBox.Focus()
                        End Sub
                    placesPanel.Children.Add(btn)
                Next
                stack.Children.Add(placesPanel)
            End If

            If _root.RowDefinitions.Count > 1 Then Grid.SetRow(stack, 1)
            _root.Children.Add(stack)
        End Sub

        Private Sub BuildCandidatesLayout()
            Dim m = CurrentMetrics()
            _candidatesGrid = New Grid()
            _candidatesGrid.RowDefinitions.Add(New RowDefinition With {.Height = New GridLength(1, GridUnitType.Star)})
            _previewRow = New RowDefinition With {.Height = GridLength.Auto}
            _candidatesGrid.RowDefinitions.Add(_previewRow)
            _candidatesGrid.RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto})

            _candidatesGrid.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})
            _previewColumn = New ColumnDefinition With {.Width = GridLength.Auto}
            _candidatesGrid.ColumnDefinitions.Add(_previewColumn)

            If _spec.Candidates IsNot Nothing Then
                _list = New KitList(_spec.Candidates, Nothing, Nothing, If(_host, Shell.KitApp.Host)) With {
                    .MaxRows = 0,
                    .MinHeight = m.RowHeight * 5,
                    .MaxHeight = m.RowHeight * CandidateRowsCap
                }
                System.Windows.Automation.AutomationProperties.SetName(_list, If(_spec.Title, ""))
                AddHandler _list.Selection.Changed, AddressOf OnCandidateSelectionChanged
                AddHandler _list.MouseDoubleClick, AddressOf OnCandidateDoubleClick
                AddHandler _list.PreviewKeyDown, AddressOf OnCandidatePreviewKeyDown
                Grid.SetRow(_list, 0)
                Grid.SetColumn(_list, 0)
                _candidatesGrid.Children.Add(_list)
            End If

            If _spec.Preview IsNot Nothing Then
                _previewHost = New Border With {
                    .Visibility = Visibility.Collapsed,
                    .Padding = New Thickness(m.GroupGap, 0, 0, 0)
                }
                Grid.SetRow(_previewHost, 0)
                Grid.SetColumn(_previewHost, 1)
                _candidatesGrid.Children.Add(_previewHost)
            End If

            _errorText = New TextBlock With {
                .TextWrapping = TextWrapping.Wrap,
                .Margin = New Thickness(0, m.ToolbarGap, 0, 0),
                .Visibility = Visibility.Collapsed
            }
            _errorText.SetResourceReference(TextBlock.ForegroundProperty, "Theme.DangerInk")
            Grid.SetRow(_errorText, 2)
            Grid.SetColumnSpan(_errorText, 2)
            _candidatesGrid.Children.Add(_errorText)

            If _root.RowDefinitions.Count > 1 Then Grid.SetRow(_candidatesGrid, 1)
            _root.Children.Add(_candidatesGrid)
            If _list IsNot Nothing Then
                _candidatesLoadStarted = True
                Dim unused = RefreshAndSelectInitialAsync()
            End If
        End Sub

        Private Async Function RefreshAndSelectInitialAsync() As Task
            If _list Is Nothing Then Return
            Await _list.RefreshAsync()
            If Not String.IsNullOrEmpty(_spec.Initial) Then
                _list.Selection.Select({_spec.Initial})
                UpdateOkEnabled()
                UpdatePreview()
            End If
        End Function

        Private Sub OnBrowseClick(sender As Object, e As RoutedEventArgs)
            Select Case _spec.PathKind
                Case PathKind.Folder
                    Dim dlg As New OpenFolderDialog()
                    If Not String.IsNullOrWhiteSpace(_pathBox.Text) Then
                        dlg.InitialDirectory = _pathBox.Text
                    End If
                    Dim accepted As Boolean? = If(_dialog IsNot Nothing, dlg.ShowDialog(_dialog), dlg.ShowDialog())
                    If accepted.GetValueOrDefault() AndAlso Not String.IsNullOrEmpty(dlg.FolderName) Then
                        _pathBox.Text = dlg.FolderName
                        ShowError("")
                    End If
                Case PathKind.SaveFile
                    Dim dlg As SaveFileDialog = CreateSaveFileDialog(_pathBox.Text)
                    Dim accepted As Boolean? = If(_dialog IsNot Nothing, dlg.ShowDialog(_dialog), dlg.ShowDialog())
                    If accepted.GetValueOrDefault() AndAlso Not String.IsNullOrEmpty(dlg.FileName) Then
                        _pathBox.Text = dlg.FileName
                        ShowError("")
                    End If
                Case Else
                    Dim dlg As New OpenFileDialog()
                    Dim accepted As Boolean? = If(_dialog IsNot Nothing, dlg.ShowDialog(_dialog), dlg.ShowDialog())
                    If accepted.GetValueOrDefault() AndAlso Not String.IsNullOrEmpty(dlg.FileName) Then
                        _pathBox.Text = dlg.FileName
                        ShowError("")
                    End If
            End Select
        End Sub

        Friend Shared Function CreateSaveFileDialog(currentPath As String) As SaveFileDialog
            Dim dlg As New SaveFileDialog With {
                .OverwritePrompt = True
            }
            If Not String.IsNullOrWhiteSpace(currentPath) Then
                Dim trimmed As String = currentPath.Trim()
                If IO.Path.IsPathFullyQualified(trimmed) AndAlso IO.Directory.Exists(trimmed) Then
                    dlg.InitialDirectory = trimmed
                Else
                    Dim dir As String = IO.Path.GetDirectoryName(trimmed)
                    If Not String.IsNullOrEmpty(dir) AndAlso IO.Path.IsPathFullyQualified(dir) AndAlso IO.Directory.Exists(dir) Then
                        dlg.InitialDirectory = dir
                    End If
                    Dim fileName As String = IO.Path.GetFileName(trimmed)
                    If Not String.IsNullOrEmpty(fileName) Then
                        dlg.FileName = fileName
                    End If
                End If
            End If
            Return dlg
        End Function

        Private Sub OnCandidateSelectionChanged(sender As Object, e As EventArgs)
            ShowError("")
            UpdateOkEnabled()
            UpdatePreview()
        End Sub

        Private Sub OnCandidateDoubleClick(sender As Object, e As MouseButtonEventArgs)
            TriggerCandidateAccept()
        End Sub

        Private Sub OnCandidatePreviewKeyDown(sender As Object, e As KeyEventArgs)
            If e.Key = Key.Enter AndAlso Keyboard.Modifiers = ModifierKeys.None Then
                If Not String.IsNullOrEmpty(CurrentPickedValue()) Then
                    e.Handled = True
                    TriggerCandidateAccept()
                End If
            End If
        End Sub

        Private Sub TriggerCandidateAccept()
            If _dialog Is Nothing OrElse String.IsNullOrEmpty(CurrentPickedValue()) Then Return
            Dim okAns = _answers.FirstOrDefault(Function(a) a.Role = AnswerRole.Affirmative)
            If okAns IsNot Nothing Then
                Dim unused = _dialog.PressAnswerForTestAsync(okAns.Id)
            End If
        End Sub

        Private Sub OnDialogSizeChanged(sender As Object, e As SizeChangedEventArgs)
            ' A dialog the user sized has a finite height of its own: the list fills it.
            If _list IsNot Nothing AndAlso _dialog IsNot Nothing AndAlso
               (_dialog.SizeToContent = SizeToContent.Manual OrElse _dialog.WindowState = WindowState.Maximized) Then
                _list.MaxHeight = Double.PositiveInfinity
            End If
            ArrangePreviewLayout()
        End Sub

        Private Sub ArrangePreviewLayout()
            If _previewHost Is Nothing OrElse _candidatesGrid Is Nothing Then Return
            Dim m = CurrentMetrics()
            Dim w As Double = If(_dialog IsNot Nothing AndAlso _dialog.ActualWidth > 0,
                                 _dialog.ActualWidth,
                                 If(_dialog IsNot Nothing AndAlso Not Double.IsNaN(_dialog.Width) AndAlso _dialog.Width > 0,
                                    _dialog.Width,
                                    m.DialogMedium))
            Dim beside As Boolean = (w >= m.DialogWide)
            If beside = _previewBeside AndAlso _previewHost.Child IsNot Nothing Then Return
            _previewBeside = beside
            If beside Then
                Grid.SetRow(_previewHost, 0)
                Grid.SetColumn(_previewHost, 1)
                _previewHost.Padding = New Thickness(m.GroupGap, 0, 0, 0)
                _previewColumn.Width = New GridLength(Math.Max(180.0, m.DialogNarrow * 0.55))
            Else
                Grid.SetRow(_previewHost, 1)
                Grid.SetColumn(_previewHost, 0)
                _previewHost.Padding = New Thickness(0, m.GroupGap, 0, 0)
                _previewColumn.Width = GridLength.Auto
            End If
        End Sub

        Private Sub UpdatePreview()
            If _previewHost Is Nothing OrElse _spec.Preview Is Nothing Then Return
            Dim key = CurrentPickedValue()
            If String.IsNullOrEmpty(key) Then
                _previewHost.Child = Nothing
                _previewHost.Visibility = Visibility.Collapsed
                Return
            End If
            Dim groups = _spec.Preview.Invoke(key)
            If groups Is Nothing OrElse groups.Length = 0 Then
                _previewHost.Child = Nothing
                _previewHost.Visibility = Visibility.Collapsed
                Return
            End If
            Dim rows As New KitRows(groups, Nothing, If(_host, Shell.KitApp.Host))
            Dim stack = rows.Stack
            If stack IsNot Nothing Then
                For Each g In stack.Groups
                    g.OpenForVisit()
                Next
            End If
            _previewHost.Child = New ScrollViewer With {
                .Focusable = False,
                .HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                .VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                .Content = rows
            }
            _previewHost.Visibility = Visibility.Visible
            ArrangePreviewLayout()
        End Sub

        Private Sub UpdateOkEnabled()
            If _dialog Is Nothing Then Return
            Dim hasSel As Boolean = Not String.IsNullOrEmpty(CurrentPickedValue())
            For Each a In _answers
                If a.Role = AnswerRole.Affirmative Then
                    _dialog.Bar.SetAnswerEnabled(a.Id, hasSel)
                End If
            Next
        End Sub

        Private Function CurrentPickedValue() As String
            If _spec.Kind = PickerKind.Path Then
                Return If(_pathBox?.Text, "")
            End If
            If _list Is Nothing OrElse _list.Selection.Keys.Count = 0 Then Return Nothing
            Return _list.Selection.Keys(0)
        End Function

        Private Sub ShowError(message As String)
            If _errorText Is Nothing Then Return
            KitBidi.SetText(_errorText, If(message, ""))
            _errorText.Visibility = If(String.IsNullOrEmpty(message), Visibility.Collapsed, Visibility.Visible)
        End Sub

        Private Function CurrentMetrics() As KitMetrics
            Return If(_host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0))
        End Function

        Private Sub BuildLivePreviewLayout()
            Dim m = CurrentMetrics()
            Dim grid As New Grid()
            grid.RowDefinitions.Add(New RowDefinition With {.Height = New GridLength(1, GridUnitType.Star)})
            grid.RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto})

            _liveImage = New Image With {
                .Stretch = Stretch.Uniform,
                .FlowDirection = FlowDirection.LeftToRight
            }
            Dim previewName As String = KitText.PlainText(If(_spec.PreviewName, _spec.Title))
            AutomationProperties.SetAutomationId(_liveImage, "picker-live-image")
            AutomationProperties.SetName(_liveImage, previewName)

            _liveFrame = New Border With {
                .MinHeight = Math.Round(240.0 * m.Factor),
                .HorizontalAlignment = HorizontalAlignment.Stretch,
                .VerticalAlignment = VerticalAlignment.Stretch,
                .Child = _liveImage
            }
            ' The letterbox of the live preview takes the neutral sunken surface role, never a black literal.
            _liveFrame.SetResourceReference(Border.BackgroundProperty, "Theme.SurfaceSunken")
            _liveFrame.SetResourceReference(Border.BorderThicknessProperty, "Metric.BorderThickness")
            _liveFrame.SetResourceReference(Border.BorderBrushProperty, "Theme.Border")
            AutomationProperties.SetAutomationId(_liveFrame, "picker-live-preview")
            AutomationProperties.SetName(_liveFrame, previewName)
            Grid.SetRow(_liveFrame, 0)
            grid.Children.Add(_liveFrame)

            _liveStatus = New TextBlock With {
                .TextWrapping = TextWrapping.Wrap,
                .TextAlignment = TextAlignment.Center,
                .Margin = New Thickness(0, m.GroupGap, 0, 0)
            }
            KitBidi.SetText(_liveStatus, If(_spec.StatusText, ""))
            _liveStatus.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextPrimary")
            AutomationProperties.SetAutomationId(_liveStatus, "picker-live-status")
            AutomationProperties.SetLiveSetting(_liveStatus, AutomationLiveSetting.Polite)
            Grid.SetRow(_liveStatus, 1)
            grid.Children.Add(_liveStatus)

            If _root.RowDefinitions.Count > 1 Then Grid.SetRow(grid, 1)
            _root.Children.Add(grid)
        End Sub

        Private Sub StartLivePreview()
            If _liveClosed OrElse _spec.StartPreview Is Nothing Then Return
            Try
                _liveHandle = _spec.StartPreview.Invoke(New LivePreviewSink(Me))
            Catch ex As Exception
                System.Diagnostics.Trace.TraceError("Dialog {0}: live preview start: {1}: {2}", _spec.Id, ex.GetType().Name, ex.Message)
                ApplyLiveStatus(If(_host?.Strings?.CommandFailed, "Command failed."), Tone.Danger)
            End Try
        End Sub

        Private Sub StopLivePreview()
            _liveClosed = True
            Dim handle As IDisposable = _liveHandle
            _liveHandle = Nothing
            If handle IsNot Nothing Then
                Try
                    handle.Dispose()
                Catch ex As Exception
                    System.Diagnostics.Trace.TraceError("Dialog {0}: live preview stop: {1}: {2}", _spec.Id, ex.GetType().Name, ex.Message)
                End Try
            End If
            If _liveImage IsNot Nothing Then _liveImage.Source = Nothing
        End Sub

        Private Sub ApplyLiveFrame(frame As ImageSource)
            If _liveClosed OrElse _liveImage Is Nothing Then Return
            _liveImage.Source = frame
        End Sub

        Private Sub ApplyLiveStatus(text As String, tone As Tone)
            If _liveClosed OrElse _liveStatus Is Nothing Then Return
            KitBidi.SetText(_liveStatus, If(text, ""))
            Dim key As String
            Select Case tone
                Case Tone.Ok : key = "Theme.SuccessInk"
                Case Tone.Warning : key = "Theme.WarningInk"
                Case Tone.Danger : key = "Theme.DangerInk"
                Case Else : key = "Theme.TextPrimary"
            End Select
            _liveStatus.SetResourceReference(TextBlock.ForegroundProperty, key)
        End Sub

        Private Sub CompleteLivePreview(picked As String)
            If _liveClosed Then Return
            Dim dlg As KitDialog = _dialog
            StopLivePreview()
            dlg?.CloseWithOutcome(New DialogOutcome("ok", AnswerRole.Affirmative, False, Nothing, picked))
        End Sub

        Private Sub DispatchToUi(action As Action)
            If _liveClosed OrElse _root Is Nothing Then Return
            If _root.Dispatcher.CheckAccess() Then
                action()
            Else
                _root.Dispatcher.BeginInvoke(action)
            End If
        End Sub

        Private NotInheritable Class LivePreviewSink
            Implements ILivePreviewSink

            Private ReadOnly _owner As PickerView

            Friend Sub New(owner As PickerView)
                _owner = owner
            End Sub

            Public Sub SetFrame(frame As ImageSource) Implements ILivePreviewSink.SetFrame
                _owner.DispatchToUi(Sub() _owner.ApplyLiveFrame(frame))
            End Sub

            Public Sub SetStatus(text As String, Optional tone As Tone = Tone.Neutral) Implements ILivePreviewSink.SetStatus
                _owner.DispatchToUi(Sub() _owner.ApplyLiveStatus(text, tone))
            End Sub

            Public Sub Complete(picked As String) Implements ILivePreviewSink.Complete
                _owner.DispatchToUi(Sub() _owner.CompleteLivePreview(picked))
            End Sub
        End Class

    End Class

End Namespace
