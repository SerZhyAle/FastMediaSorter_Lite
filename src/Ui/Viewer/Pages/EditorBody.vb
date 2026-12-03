#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.ComponentModel
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Controls.Primitives
Imports System.Windows.Input
Imports System.Windows.Media
Imports Fms.UiKit.Controls
Imports Fms.UiKit.Host
Imports Fms.UiKit.Model
Imports Fms.UiKit.Shell
Imports Fms.UiKit.Theme

''' <summary>
''' CustomPage body for window <c>editor</c> (slice 23-O):
''' Row 0 wrapping <see cref="KitCommandBar"/> (<c>editor.commands</c>), Row 1 fitted canvas (<c>editor.canvas</c>),
''' Row 2 the adjustment panel (<c>editor.adjust</c>, only while it is open, FMSWIN-0545),
''' Row 3 <see cref="KitAnswerRow"/> with thickness field and five answers (<c>editor.answers</c>); status moves to window status line.
''' </summary>
Friend NotInheritable Class EditorBody
    Inherits Grid

    Private ReadOnly _model As EditorModel
    Private ReadOnly _session As IPageSession
    Private ReadOnly _canvas As EditorCanvasElement
    Private ReadOnly _thicknessHost As ContentControl
    Private ReadOnly _toolbarCommands As KitCommand()
    Private ReadOnly _answerCommands As KitCommand()
    Private ReadOnly _adjustHost As ContentControl
    Private _commandBar As KitCommandBar
    Private _answersRow As KitAnswerRow
    Private _adjustBar As KitCommandBar
    Private _hostWindow As Window

    Friend Sub New(model As EditorModel, session As IPageSession)
        If model Is Nothing Then Throw New ArgumentNullException(NameOf(model))
        _model = model
        _session = session

        UseLayoutRounding = True
        SnapsToDevicePixels = True
        AutomationProperties.SetAutomationId(Me, "editor.body")

        RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto})
        RowDefinitions.Add(New RowDefinition With {.Height = New GridLength(1.0, GridUnitType.Star)})
        RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto})
        RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto})

        _toolbarCommands = EditorWindow.Commands(_model)
        _answerCommands = EditorWindow.AnswerCommands(_model)

        Dim metrics As KitMetrics = CurrentMetrics()

        ' Row 0: wrapping command bar.
        Dim commandBar As FrameworkElement = BuildCommandRow(metrics)
        Grid.SetRow(commandBar, 0)
        Children.Add(commandBar)

        ' Row 1: neutral dark photo surround from Theme.PhotoSurround hosting the fitted canvas element.
        _canvas = New EditorCanvasElement(_model)
        Dim canvasHost As New Border With {
            .ClipToBounds = True,
            .Child = _canvas
        }
        canvasHost.SetResourceReference(Border.BackgroundProperty, ThemeResources.Key("PhotoSurround"))
        Grid.SetRow(canvasHost, 1)
        Children.Add(canvasHost)

        ' Row 2: the adjustment panel, built only while it is open.
        _adjustHost = New ContentControl With {
            .Focusable = False,
            .HorizontalContentAlignment = HorizontalAlignment.Stretch,
            .Visibility = Visibility.Collapsed
        }
        AutomationProperties.SetAutomationId(_adjustHost, "editor.adjust")
        Grid.SetRow(_adjustHost, 2)
        Children.Add(_adjustHost)

        ' Row 3: thickness + five answers.
        _thicknessHost = New ContentControl With {
            .Focusable = False,
            .VerticalAlignment = VerticalAlignment.Center,
            .MinWidth = Math.Round(220.0 * metrics.Factor)
        }
        _thicknessHost.Content = BuildThicknessRows()

        Dim answersRow As FrameworkElement = BuildAnswersRow(metrics)
        Grid.SetRow(answersRow, 3)
        Children.Add(answersRow)

        AddHandler _model.StateChanged, AddressOf OnModelStateChanged
        AddHandler _model.ThicknessExternalChanged, AddressOf OnThicknessExternalChanged
        AddHandler _model.AdjustmentPanelChanged, AddressOf OnAdjustmentPanelChanged
        AddHandler _canvas.TextRequested, AddressOf OnTextRequested
        AddHandler Loaded, AddressOf OnBodyLoaded
        AddHandler Unloaded, AddressOf OnBodyUnloaded

        Dim titleDetail As String = _model.TitleDetailText()
        If _session IsNot Nothing AndAlso Not String.IsNullOrEmpty(titleDetail) Then
            _session.SetTitleDetail(titleDetail)
        End If

        RefreshAll()
    End Sub

    Friend ReadOnly Property Model As EditorModel
        Get
            Return _model
        End Get
    End Property

    Friend Sub ApplyProbeScene(state As String)
        _model.ApplyProbeScene(state)
        _thicknessHost.Content = BuildThicknessRows()
        RefreshAll()
    End Sub

    Private Function BuildCommandRow(metrics As KitMetrics) As FrameworkElement
        Dim gap As Double = Math.Max(2.0, Math.Round(metrics.ToolbarGap))
        Dim pad As Double = Math.Round(metrics.Gap)

        _commandBar = New KitCommandBar(_toolbarCommands, Function() New CommandContext(Nothing, Nothing, _session)) With {
            .Name = "editor_commands",
            .Wraps = True
        }
        AutomationProperties.SetAutomationId(_commandBar, "editor.commands")

        Dim border As New KitBarSurface(False) With {
            .Padding = New Thickness(pad, Math.Round(metrics.GroupGap), pad, Math.Max(0.0, Math.Round(metrics.GroupGap) - gap)),
            .Child = _commandBar
        }
        Return border
    End Function

    Private Function BuildAnswersRow(metrics As KitMetrics) As FrameworkElement
        _answersRow = New KitAnswerRow(_answerCommands, Function() New CommandContext(Nothing, Nothing, _session), _thicknessHost) With {
            .Name = "editor_answers"
        }
        AutomationProperties.SetAutomationId(_answersRow, "editor.answers")

        Dim pad As Double = Math.Round(metrics.Gap)
        Dim border As New KitBarSurface(True) With {
            .Padding = New Thickness(pad, Math.Round(metrics.GroupGap), pad, Math.Round(metrics.GroupGap)),
            .Child = _answersRow
        }
        Return border
    End Function

    Private Function BuildThicknessRows() As KitRows
        Dim setting As New NumberSetting("thickness", Localization.T("Толщина:")) With {
            .Minimum = EditorDocument.Min_Thickness,
            .Maximum = EditorDocument.Max_Thickness,
            .Increment = 1,
            .DefaultValue = Function() EditorDocument.Default_Thickness,
            .Read = Function() _model.Thickness,
            .Write = Sub(v) _model.SetThickness(v),
            .EnabledWhen = Function() Not _model.Saving
        }
        Dim grp As New SettingGroup("editor-thickness", "") With {
            .Collapsible = False,
            .Rows = New SettingBase() {setting}
        }
        Dim rows As New KitRows(New SettingGroup() {grp}, _session)
        rows.ToolTip = Localization.T("Толщина линии в пикселях картинки")
        AutomationProperties.SetName(rows, Localization.T("Толщина линии в пикселях картинки"))
        Return rows
    End Function

    Private Sub RebuildAdjustPanel()
        If Not _model.Adjusting Then
            _adjustBar = Nothing
            _adjustHost.Content = Nothing
            _adjustHost.Visibility = Visibility.Collapsed
            Return
        End If

        Dim metrics As KitMetrics = CurrentMetrics()
        _adjustBar = New KitCommandBar(EditorWindow.AdjustCommands(_model), Function() New CommandContext(Nothing, Nothing, _session)) With {
            .Name = "editor_adjust_commands",
            .Wraps = True
        }
        AutomationProperties.SetAutomationId(_adjustBar, "editor.adjust_commands")

        Dim stack As New StackPanel()
        stack.Children.Add(BuildAdjustRows())
        stack.Children.Add(_adjustBar)

        Dim pad As Double = Math.Round(metrics.Gap)
        _adjustHost.Content = New KitBarSurface(True) With {
            .Padding = New Thickness(pad, Math.Round(metrics.GroupGap), pad, Math.Round(metrics.GroupGap)),
            .Child = stack
        }
        _adjustHost.Visibility = Visibility.Visible
        _adjustBar.Refresh()
    End Sub

    Private Function BuildAdjustRows() As KitRows
        Dim percentText As Func(Of Integer, String) = Function(v) v.ToString() & " %"
        Dim brightness As New SliderSetting("adjust.brightness", Localization.T("Яркость:")) With {
            .Minimum = EditorAdjustment.Min_Brightness,
            .Maximum = EditorAdjustment.Max_Brightness,
            .Live = True,
            .ValueText = Function(v) If(v > 0, "+" & v.ToString(), v.ToString()),
            .Read = Function() _model.PendingAdjustment.Brightness,
            .Write = Sub(v) _model.SetAdjustment(_model.PendingAdjustment.WithBrightness(v))
        }
        Dim contrast As New SliderSetting("adjust.contrast", Localization.T("Контраст:")) With {
            .Minimum = 0,
            .Maximum = EditorAdjustment.Max_Percent,
            .Live = True,
            .ValueText = percentText,
            .Read = Function() _model.PendingAdjustment.ContrastPercent,
            .Write = Sub(v) _model.SetAdjustment(_model.PendingAdjustment.WithContrast(v))
        }
        Dim saturation As New SliderSetting("adjust.saturation", Localization.T("Насыщенность:")) With {
            .Minimum = 0,
            .Maximum = EditorAdjustment.Max_Percent,
            .Live = True,
            .ValueText = percentText,
            .Read = Function() _model.PendingAdjustment.SaturationPercent,
            .Write = Sub(v) _model.SetAdjustment(_model.PendingAdjustment.WithSaturation(v))
        }
        Dim filter As New ChoiceSetting("adjust.filter", Localization.T("Фильтр:")) With {
            .Style = ChoiceStyle.DropDown,
            .Choices = Function() New ChoiceItem() {
                New ChoiceItem(NameOf(EditorColorFilter.None), Localization.T("Без фильтра")),
                New ChoiceItem(NameOf(EditorColorFilter.Grayscale), Localization.T("Оттенки серого")),
                New ChoiceItem(NameOf(EditorColorFilter.Sepia), Localization.T("Сепия")),
                New ChoiceItem(NameOf(EditorColorFilter.Negative), Localization.T("Негатив"))},
            .Read = Function() _model.PendingAdjustment.Filter.ToString(),
            .Write = Sub(v)
                         Dim chosen As EditorColorFilter
                         If [Enum].TryParse(v, chosen) Then _model.SetAdjustment(_model.PendingAdjustment.WithFilter(chosen))
                     End Sub
        }
        Dim grp As New SettingGroup("editor-adjust", "") With {
            .Collapsible = False,
            .Rows = New SettingBase() {brightness, contrast, saturation, filter}
        }
        Return New KitRows(New SettingGroup() {grp}, _session)
    End Function

    Private Sub RefreshAll()
        _commandBar?.Refresh()
        _answersRow?.Refresh()
        _adjustBar?.Refresh()
        _thicknessHost.IsEnabled = Not _model.Saving
        _session?.SetStatus(_model.CurrentStatusText(), _model.CurrentStatusTone())
    End Sub

    Private Sub OnAdjustmentPanelChanged(sender As Object, e As EventArgs)
        RebuildAdjustPanel()
    End Sub

    Private Async Sub OnTextRequested(origin As System.Drawing.Point)
        Await _model.PlaceTextAsync(_session, origin)
    End Sub

    Private Sub OnModelStateChanged(sender As Object, e As EventArgs)
        RefreshAll()
    End Sub

    Private Sub OnThicknessExternalChanged(sender As Object, e As EventArgs)
        _thicknessHost.Content = BuildThicknessRows()
    End Sub

    Private Sub OnBodyLoaded(sender As Object, e As RoutedEventArgs)
        _hostWindow = Window.GetWindow(Me)
        If _hostWindow IsNot Nothing Then
            AddHandler _hostWindow.PreviewKeyDown, AddressOf OnWindowPreviewKeyDown
            AddHandler _hostWindow.Closing, AddressOf OnWindowClosing
            AddHandler _hostWindow.Closed, AddressOf OnWindowClosed
        End If
    End Sub

    Private Sub OnBodyUnloaded(sender As Object, e As RoutedEventArgs)
        DetachWindowHandlers()
        RemoveHandler _model.StateChanged, AddressOf OnModelStateChanged
        RemoveHandler _model.ThicknessExternalChanged, AddressOf OnThicknessExternalChanged
        RemoveHandler _model.AdjustmentPanelChanged, AddressOf OnAdjustmentPanelChanged
        RemoveHandler _canvas.TextRequested, AddressOf OnTextRequested
        _canvas.Detach()
    End Sub

    Private Sub DetachWindowHandlers()
        If _hostWindow Is Nothing Then Return
        RemoveHandler _hostWindow.PreviewKeyDown, AddressOf OnWindowPreviewKeyDown
        RemoveHandler _hostWindow.Closing, AddressOf OnWindowClosing
        RemoveHandler _hostWindow.Closed, AddressOf OnWindowClosed
        _hostWindow = Nothing
    End Sub

    Private Async Sub OnWindowPreviewKeyDown(sender As Object, e As KeyEventArgs)
        If _model.Saving Then Return

        Dim mods As ModifierKeys = Keyboard.Modifiers
        Dim ctrl As Boolean = (mods And ModifierKeys.Control) = ModifierKeys.Control
        Dim alt As Boolean = (mods And ModifierKeys.Alt) = ModifierKeys.Alt
        Dim shift As Boolean = (mods And ModifierKeys.Shift) = ModifierKeys.Shift
        Dim inTextBox As Boolean = TypeOf Keyboard.FocusedElement Is TextBox

        If ctrl AndAlso Not alt Then
            Select Case e.Key
                Case Key.Z
                    e.Handled = True
                    If shift Then _model.Redo() Else _model.Undo()
                    Return
                Case Key.Y
                    e.Handled = True
                    _model.Redo()
                    Return
                Case Key.S
                    e.Handled = True
                    Await _model.SaveOverAsync(_session)
                    Return
                Case Key.OemOpenBrackets
                    e.Handled = True
                    _model.Rotate(clockwise:=False)
                    Return
                Case Key.OemCloseBrackets
                    e.Handled = True
                    _model.Rotate(clockwise:=True)
                    Return
            End Select
        ElseIf Not alt AndAlso Not inTextBox Then
            Select Case e.Key
                Case Key.B
                    e.Handled = True
                    _model.SelectTool(EditorTool.Brush)
                    Return
                Case Key.R
                    e.Handled = True
                    _model.SelectTool(EditorTool.RectangleOutline)
                    Return
                Case Key.O
                    e.Handled = True
                    _model.SelectTool(EditorTool.EllipseOutline)
                    Return
                Case Key.C
                    e.Handled = True
                    _model.SelectTool(EditorTool.Crop)
                    Return
                Case Key.T
                    e.Handled = True
                    _model.SelectTool(EditorTool.Text)
                    Return
                Case Key.E
                    e.Handled = True
                    _model.SelectTool(EditorTool.Eraser)
                    Return
                Case Key.H
                    e.Handled = True
                    _model.Flip(horizontal:=True)
                    Return
                Case Key.V
                    e.Handled = True
                    _model.Flip(horizontal:=False)
                    Return
                Case Key.OemOpenBrackets
                    e.Handled = True
                    _model.StepThickness(-1)
                    Return
                Case Key.OemCloseBrackets
                    e.Handled = True
                    _model.StepThickness(+1)
                    Return
            End Select
        End If

        If e.Key = Key.Enter AndAlso Not inTextBox Then
            If _model.Adjusting Then
                ' A focused button or list keeps its own Enter.
                Dim focused As IInputElement = Keyboard.FocusedElement
                If TypeOf focused Is ButtonBase OrElse TypeOf focused Is ComboBox OrElse TypeOf focused Is ComboBoxItem Then Return
                e.Handled = True
                _model.ApplyAdjustments()
                Return
            End If
            e.Handled = True
            _model.ApplyCrop()
            Return
        End If

        If e.Key = Key.Escape AndAlso Not inTextBox Then
            ' An open list closes itself first.
            If TypeOf Keyboard.FocusedElement Is ComboBoxItem Then Return
            e.Handled = True
            If _model.HandleEscapePeel() Then Return
            Await _model.RequestCloseAsync(_session)
        End If
    End Sub

    Private Sub OnWindowClosing(sender As Object, e As CancelEventArgs)
        If _model.Saving Then
            e.Cancel = True
            Return
        End If
        If _model.CanCloseImmediately() Then Return

        e.Cancel = True
        Dispatcher.BeginInvoke(New Action(Async Sub() Await _model.RequestCloseAsync(_session)))
    End Sub

    Private Sub OnWindowClosed(sender As Object, e As EventArgs)
        DetachWindowHandlers()
        _model.ReleasePreview()
        If Not _model.IsProbeSession Then
            _model.Document.Dispose()
        End If
    End Sub

    Private Shared Function CurrentMetrics() As KitMetrics
        If KitApp.Host IsNot Nothing Then Return KitApp.Host.Metrics()
        Return KitMetrics.ForProfile(KitProfile.Compact, 1.0)
    End Function

End Class
#End If
