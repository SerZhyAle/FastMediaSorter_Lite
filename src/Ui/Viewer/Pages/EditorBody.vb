#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.ComponentModel
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Input
Imports System.Windows.Media
Imports Fms.UiKit.Controls
Imports Fms.UiKit.Glyphs
Imports Fms.UiKit.Host
Imports Fms.UiKit.Model
Imports Fms.UiKit.Shell

''' <summary>
''' CustomPage body for window <c>editor</c> (slice 23-O):
''' Row 0 wrapping toolbar (<c>editor.commands</c>), Row 1 fitted canvas (<c>editor.canvas</c>),
''' Row 2 thickness field, status line and five answer buttons (<c>editor.answers</c>).
''' </summary>
Friend NotInheritable Class EditorBody
    Inherits Grid

    Private Shared ReadOnly CanvasSurroundBrush As SolidColorBrush = CreateFrozenBrush(Color.FromRgb(32, 32, 32))

    Private ReadOnly _model As EditorModel
    Private ReadOnly _session As IPageSession
    Private ReadOnly _canvas As EditorCanvasElement
    Private ReadOnly _statusText As TextBlock
    Private ReadOnly _thicknessHost As ContentControl
    Private ReadOnly _toolbarButtons As New Dictionary(Of String, Button)(StringComparer.Ordinal)
    Private ReadOnly _answerButtons As New Dictionary(Of String, Button)(StringComparer.Ordinal)
    Private ReadOnly _toolbarCommands As KitCommand()
    Private ReadOnly _answerCommands As KitCommand()
    Private _colorPickPreview As Border
    Private _applyCropButton As Button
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

        _toolbarCommands = EditorWindow.Commands(_model)
        _answerCommands = EditorWindow.AnswerCommands(_model)

        Dim metrics As KitMetrics = CurrentMetrics()

        ' Row 0: wrapping command bar.
        Dim commandBar As FrameworkElement = BuildCommandRow(metrics)
        Grid.SetRow(commandBar, 0)
        Children.Add(commandBar)

        ' Row 1: neutral dark photo surround hosting the fitted canvas element.
        _canvas = New EditorCanvasElement(_model)
        Dim canvasHost As New Border With {
            .Background = CanvasSurroundBrush,
            .ClipToBounds = True,
            .Child = _canvas
        }
        Grid.SetRow(canvasHost, 1)
        Children.Add(canvasHost)

        ' Row 2: thickness + status line + five answers.
        _thicknessHost = New ContentControl With {
            .Focusable = False,
            .VerticalAlignment = VerticalAlignment.Center,
            .MinWidth = Math.Round(220.0 * metrics.Factor),
            .Margin = New Thickness(0, 0, Math.Round(metrics.Gap), 0)
        }
        _thicknessHost.Content = BuildThicknessRows()

        _statusText = New TextBlock With {
            .TextWrapping = TextWrapping.Wrap,
            .VerticalAlignment = VerticalAlignment.Center
        }
        _statusText.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextPrimary")
        AutomationProperties.SetAutomationId(_statusText, "editor.status")

        Dim answersRow As FrameworkElement = BuildAnswersRow(metrics)
        Grid.SetRow(answersRow, 2)
        Children.Add(answersRow)

        AddHandler _model.StateChanged, AddressOf OnModelStateChanged
        AddHandler _model.ThicknessExternalChanged, AddressOf OnThicknessExternalChanged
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
        Dim wrap As New WrapPanel With {
            .Orientation = Orientation.Horizontal,
            .UseLayoutRounding = True,
            .SnapsToDevicePixels = True
        }
        AutomationProperties.SetAutomationId(wrap, "editor.commands")

        Dim gap As Double = Math.Max(2.0, Math.Round(metrics.ToolbarGap))
        Dim pad As Double = Math.Round(metrics.Gap)
        Dim btnHeight As Double = Math.Max(Math.Round(metrics.TargetMin), Math.Round(metrics.ControlHeight))

        For Each cmd As KitCommand In _toolbarCommands
            Dim btn As Button = CreateToolbarButton(cmd, metrics, btnHeight)
            btn.Margin = New Thickness(0, 0, gap, gap)
            _toolbarButtons(cmd.Id) = btn
            If String.Equals(cmd.Id, "cmd.apply_crop", StringComparison.Ordinal) Then
                _applyCropButton = btn
            End If
            wrap.Children.Add(btn)
        Next

        Dim border As New Border With {
            .Padding = New Thickness(pad, Math.Round(metrics.GroupGap), pad, Math.Max(0.0, Math.Round(metrics.GroupGap) - gap)),
            .Child = wrap
        }
        border.SetResourceReference(Border.BackgroundProperty, "Theme.SurfaceCard")
        border.SetResourceReference(Border.BorderBrushProperty, "Theme.Border")
        border.SetResourceReference(Border.BorderThicknessProperty, "Metric.BorderThickness.Bottom")
        Return border
    End Function

    Private Function CreateToolbarButton(cmd As KitCommand, metrics As KitMetrics, btnHeight As Double) As Button
        Dim btn As New Button With {
            .MinHeight = btnHeight,
            .MinWidth = btnHeight,
            .VerticalContentAlignment = VerticalAlignment.Center,
            .HorizontalContentAlignment = HorizontalAlignment.Center
        }
        AutomationProperties.SetAutomationId(btn, cmd.Id)
        AutomationProperties.SetName(btn, cmd.Caption)
        ToolTipService.SetShowOnDisabled(btn, True)

        Dim isSwatch As Boolean = cmd.Id.StartsWith("color.swatch.", StringComparison.Ordinal)
        Dim isColorPick As Boolean = String.Equals(cmd.Id, "color.pick", StringComparison.Ordinal)

        If isSwatch Then
            btn.Width = btnHeight
            btn.Height = btnHeight
            btn.Padding = New Thickness(0)
            btn.SetResourceReference(StyleProperty, "Kit.FlatCommand")
            Dim idx As Integer = 0
            Integer.TryParse(cmd.Id.Substring("color.swatch.".Length), idx)
            Dim c As System.Drawing.Color = If(idx >= 1 AndAlso idx <= EditorToolCatalog.Swatches.Length,
                                               EditorToolCatalog.Swatches(idx - 1), System.Drawing.Color.Black)
            Dim side As Double = Math.Round(metrics.Glyph)
            Dim chip As New Border With {
                .Width = side,
                .Height = side,
                .Background = CreateFrozenBrush(Color.FromArgb(c.A, c.R, c.G, c.B)),
                .BorderThickness = New Thickness(1.0)
            }
            chip.SetResourceReference(Border.BorderBrushProperty, "Theme.Border")
            btn.Content = chip
            btn.ToolTip = cmd.Caption
        ElseIf isColorPick Then
            Dim padX As Double = Math.Round(metrics.ToolbarPadX)
            btn.Padding = New Thickness(padX, 0, padX, 0)
            btn.SetResourceReference(StyleProperty, "Kit.FlatCommand")
            Dim panel As New StackPanel With {.Orientation = Orientation.Horizontal, .VerticalAlignment = VerticalAlignment.Center}
            Dim side As Double = Math.Round(metrics.Glyph)
            _colorPickPreview = New Border With {
                .Width = side,
                .Height = side,
                .Margin = New Thickness(0, 0, Math.Round(metrics.GroupGap), 0),
                .BorderThickness = New Thickness(1.0)
            }
            _colorPickPreview.SetResourceReference(Border.BorderBrushProperty, "Theme.Border")
            panel.Children.Add(_colorPickPreview)
            panel.Children.Add(New TextBlock With {.Text = cmd.Caption, .VerticalAlignment = VerticalAlignment.Center})
            btn.Content = panel
            btn.ToolTip = cmd.Caption
        Else
            Dim padX As Double = Math.Round(metrics.ToolbarPadX)
            btn.Padding = New Thickness(padX, 0, padX, 0)
            btn.SetResourceReference(StyleProperty, If(cmd.Rank = CommandRank.Primary, "Kit.PrimaryCommand", "Kit.FlatCommand"))
            btn.Content = BuildCaptionContent(cmd, metrics)
            btn.ToolTip = ToolbarTooltipFor(cmd)
        End If

        Dim captured As KitCommand = cmd
        AddHandler btn.Click,
            Async Sub(s, e)
                e.Handled = True
                Await RunCommandAsync(captured)
            End Sub

        Return btn
    End Function

    Private Function BuildAnswersRow(metrics As KitMetrics) As FrameworkElement
        Dim footer As New Grid With {
            .UseLayoutRounding = True,
            .SnapsToDevicePixels = True
        }
        AutomationProperties.SetAutomationId(footer, "editor.answers")
        footer.RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto})
        footer.RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto})

        ' Sub-row 0: thickness (reading start) + status / size line (fills).
        Dim topRow As New Grid With {.Margin = New Thickness(0, 0, 0, Math.Round(metrics.GroupGap))}
        topRow.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})
        topRow.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1.0, GridUnitType.Star)})
        Grid.SetColumn(_thicknessHost, 0)
        Grid.SetColumn(_statusText, 1)
        topRow.Children.Add(_thicknessHost)
        topRow.Children.Add(_statusText)
        Grid.SetRow(topRow, 0)
        footer.Children.Add(topRow)

        ' Sub-row 1: five answers aligned to reading end.
        Dim gap As Double = Math.Round(metrics.AnswerGap)
        Dim btnHeight As Double = Math.Max(Math.Round(metrics.TargetMin), Math.Round(metrics.ControlHeight))
        Dim minW As Double = Math.Round(metrics.AnswerMinWidth)
        Dim padX As Double = Math.Round(metrics.ButtonPadX)

        Dim answersWrap As New WrapPanel With {
            .Orientation = Orientation.Horizontal,
            .HorizontalAlignment = HorizontalAlignment.Right,
            .UseLayoutRounding = True,
            .SnapsToDevicePixels = True
        }

        For i As Integer = 0 To _answerCommands.Length - 1
            Dim cmd As KitCommand = _answerCommands(i)
            Dim btn As New Button With {
                .MinWidth = minW,
                .MinHeight = btnHeight,
                .Padding = New Thickness(padX, 0, padX, 0),
                .Margin = New Thickness(If(i = 0, 0.0, gap), 0, 0, 0),
                .Content = BuildCaptionContent(cmd, metrics)
            }
            btn.SetResourceReference(StyleProperty, If(cmd.Rank = CommandRank.Primary, "Kit.PrimaryCommand", "Kit.FramedCommand"))
            AutomationProperties.SetAutomationId(btn, cmd.Id)
            AutomationProperties.SetName(btn, cmd.Caption)
            ToolTipService.SetShowOnDisabled(btn, True)

            Dim captured As KitCommand = cmd
            AddHandler btn.Click,
                Async Sub(s, e)
                    e.Handled = True
                    Await RunCommandAsync(captured)
                End Sub

            _answerButtons(cmd.Id) = btn
            answersWrap.Children.Add(btn)
        Next

        Grid.SetRow(answersWrap, 1)
        footer.Children.Add(answersWrap)

        Dim pad As Double = Math.Round(metrics.Gap)
        Dim border As New Border With {
            .Padding = New Thickness(pad, Math.Round(metrics.GroupGap), pad, Math.Round(metrics.GroupGap)),
            .Child = footer
        }
        border.SetResourceReference(Border.BackgroundProperty, "Theme.SurfaceCard")
        border.SetResourceReference(Border.BorderBrushProperty, "Theme.Border")
        border.SetResourceReference(Border.BorderThicknessProperty, "Metric.BorderThickness.Top")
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

    Private Shared Function BuildCaptionContent(cmd As KitCommand, metrics As KitMetrics) As FrameworkElement
        Dim panel As New StackPanel With {
            .Orientation = Orientation.Horizontal,
            .VerticalAlignment = VerticalAlignment.Center
        }
        If Not String.IsNullOrEmpty(cmd.Glyph) Then
            Dim side As Double = Math.Round(metrics.Glyph)
            Dim glyph As New KitGlyph With {
                .GlyphId = cmd.Glyph,
                .Side = side,
                .Margin = New Thickness(0, 0, Math.Round(metrics.GroupGap), 0)
            }
            glyph.SetResourceReference(KitGlyph.InkProperty, If(cmd.Rank = CommandRank.Primary, "Theme.AccentInk", "Theme.TextPrimary"))
            panel.Children.Add(glyph)
        End If
        panel.Children.Add(New TextBlock With {
            .Text = cmd.Caption,
            .VerticalAlignment = VerticalAlignment.Center
        })
        Return panel
    End Function

    Private Shared Function ToolbarTooltipFor(cmd As KitCommand) As String
        Select Case cmd.Id
            Case "tool.crop" : Return EditorToolCatalog.Hint(EditorTool.Crop)
            Case "tool.brush" : Return EditorToolCatalog.Hint(EditorTool.Brush)
            Case "tool.rect" : Return EditorToolCatalog.Hint(EditorTool.RectangleOutline)
            Case "tool.rect_filled" : Return EditorToolCatalog.Hint(EditorTool.RectangleFilled)
            Case "tool.ellipse" : Return EditorToolCatalog.Hint(EditorTool.EllipseOutline)
            Case "tool.ellipse_filled" : Return EditorToolCatalog.Hint(EditorTool.EllipseFilled)
            Case "cmd.rotate_left" : Return Localization.T("Повернуть влево (Ctrl+[); отразить - H / V")
            Case "cmd.rotate_right" : Return Localization.T("Повернуть вправо (Ctrl+]); отразить - H / V")
            Case Else
                If Not String.IsNullOrEmpty(cmd.Shortcut) Then
                    Return cmd.Caption & " (" & cmd.Shortcut & ")"
                End If
                Return cmd.Caption
        End Select
    End Function

    Private Async Function RunCommandAsync(cmd As KitCommand) As Task
        If cmd Is Nothing OrElse cmd.Run Is Nothing Then Return
        Dim ctx As New CommandContext(Nothing, Nothing, _session)
        If cmd.CanRun IsNot Nothing AndAlso Not cmd.CanRun.Invoke(ctx) Then Return
        Await cmd.Run.Invoke(ctx)
        RefreshAll()
    End Function

    Private Sub RefreshAll()
        Dim ctx As New CommandContext(Nothing, Nothing, _session)

        For Each cmd As KitCommand In _toolbarCommands
            Dim btn As Button = Nothing
            If Not _toolbarButtons.TryGetValue(cmd.Id, btn) Then Continue For
            btn.IsEnabled = If(cmd.CanRun IsNot Nothing, cmd.CanRun.Invoke(ctx), True)

            Dim isSelectedTool As Boolean = ToolMatches(cmd.Id, _model.CurrentTool)
            If cmd.Id.StartsWith("tool.", StringComparison.Ordinal) Then
                If isSelectedTool Then
                    btn.SetResourceReference(Button.BackgroundProperty, "Theme.SurfaceSelected")
                    btn.SetResourceReference(Button.BorderBrushProperty, "Theme.Accent")
                Else
                    btn.ClearValue(Button.BackgroundProperty)
                    btn.ClearValue(Button.BorderBrushProperty)
                End If
            End If
        Next

        If _applyCropButton IsNot Nothing Then
            _applyCropButton.Visibility = If(_model.HasCropFrame AndAlso Not _model.Saving, Visibility.Visible, Visibility.Collapsed)
        End If

        If _colorPickPreview IsNot Nothing Then
            Dim c As System.Drawing.Color = _model.CurrentColor
            _colorPickPreview.Background = CreateFrozenBrush(Color.FromArgb(c.A, c.R, c.G, c.B))
        End If

        For Each cmd As KitCommand In _answerCommands
            Dim btn As Button = Nothing
            If Not _answerButtons.TryGetValue(cmd.Id, btn) Then Continue For
            Dim enabled As Boolean = If(cmd.CanRun IsNot Nothing, cmd.CanRun.Invoke(ctx), True)
            btn.IsEnabled = enabled
            If Not enabled AndAlso cmd.DisabledReason IsNot Nothing Then
                Dim reason As String = cmd.DisabledReason.Invoke(ctx)
                btn.ToolTip = If(String.IsNullOrEmpty(reason), Nothing, reason)
            ElseIf Not String.IsNullOrEmpty(cmd.Shortcut) Then
                btn.ToolTip = cmd.Caption & " (" & cmd.Shortcut & ")"
            Else
                btn.ToolTip = Nothing
            End If
        Next

        _thicknessHost.IsEnabled = Not _model.Saving
        _statusText.Text = _model.CurrentStatusText()
    End Sub

    Private Shared Function ToolMatches(commandId As String, tool As EditorTool) As Boolean
        Select Case commandId
            Case "tool.crop" : Return tool = EditorTool.Crop
            Case "tool.brush" : Return tool = EditorTool.Brush
            Case "tool.rect" : Return tool = EditorTool.RectangleOutline
            Case "tool.rect_filled" : Return tool = EditorTool.RectangleFilled
            Case "tool.ellipse" : Return tool = EditorTool.EllipseOutline
            Case "tool.ellipse_filled" : Return tool = EditorTool.EllipseFilled
            Case Else : Return False
        End Select
    End Function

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
            e.Handled = True
            _model.ApplyCrop()
            Return
        End If

        If e.Key = Key.Escape AndAlso Not inTextBox Then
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
        If Not _model.IsProbeSession Then
            _model.Document.Dispose()
        End If
    End Sub

    Private Shared Function CurrentMetrics() As KitMetrics
        If KitApp.Host IsNot Nothing Then Return KitApp.Host.Metrics()
        Return KitMetrics.ForProfile(KitProfile.Compact, 1.0)
    End Function

    Private Shared Function CreateFrozenBrush(c As Color) As SolidColorBrush
        Dim b As New SolidColorBrush(c)
        b.Freeze()
        Return b
    End Function

End Class
#End If
