#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Input
Imports Sza.UiKit.Controls
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell

''' <summary>CustomPage body for window <c>photo-compare</c> (FMSWIN-0823):
''' Row 0 wrapping KitCommandBar, Row 1 KitSplit with two independent photo panes,
''' each carrying a compact single-line header and either the canvas or a failure state.</summary>
Friend NotInheritable Class PhotoCompareBody
    Inherits Grid

    Private ReadOnly _model As PhotoCompareModel
    Private ReadOnly _session As IPageSession
    Private ReadOnly _commands As KitCommand()
    Private ReadOnly _leftCanvas As PhotoCompareCanvas
    Private ReadOnly _rightCanvas As PhotoCompareCanvas
    Private ReadOnly _leftHeader As TextBlock
    Private ReadOnly _rightHeader As TextBlock
    Private ReadOnly _leftEmpty As KitEmptyState
    Private ReadOnly _rightEmpty As KitEmptyState
    Private _commandBar As KitCommandBar
    Private _hostWindow As Window

    Friend Sub New(model As PhotoCompareModel, session As IPageSession)
        If model Is Nothing Then Throw New ArgumentNullException(NameOf(model))
        _model = model
        _session = session

        UseLayoutRounding = True
        SnapsToDevicePixels = True
        AutomationProperties.SetAutomationId(Me, "photo-compare.body")

        RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto})
        RowDefinitions.Add(New RowDefinition With {.Height = New GridLength(1.0, GridUnitType.Star)})

        _commands = PhotoCompareWindow.Commands(_model)
        Dim metrics As KitMetrics = CurrentMetrics()

        Dim commandHost As FrameworkElement = BuildCommandRow(metrics)
        Grid.SetRow(commandHost, 0)
        Children.Add(commandHost)

        Dim leftPane As Grid = BuildSidePane(isLeft:=True, metrics:=metrics,
                                             headerOut:=_leftHeader, canvasOut:=_leftCanvas, emptyOut:=_leftEmpty)
        Dim rightPane As Grid = BuildSidePane(isLeft:=False, metrics:=metrics,
                                              headerOut:=_rightHeader, canvasOut:=_rightCanvas, emptyOut:=_rightEmpty)

        Dim split As New KitSplit With {
            .Name = "photo_compare_split",
            .First = leftPane,
            .Second = rightPane,
            .Ratio = 0.5,
            .SecondVisible = True
        }
        AutomationProperties.SetAutomationId(split, "photo-compare.split")
        Grid.SetRow(split, 1)
        Children.Add(split)

        AddHandler _model.StateChanged, AddressOf OnModelStateChanged
        AddHandler _model.DocumentChanged, AddressOf OnModelDocumentChanged
        AddHandler Loaded, AddressOf OnBodyLoaded
        AddHandler Unloaded, AddressOf OnBodyUnloaded

        RefreshSides()
        RefreshChrome()
    End Sub

    Friend Sub ApplyProbeScene(state As String)
        _model.ApplyProbeScene(state)
        RefreshSides()
        RefreshChrome()
    End Sub

    Private Function BuildCommandRow(metrics As KitMetrics) As FrameworkElement
        Dim gap As Double = Math.Max(2.0, Math.Round(metrics.ToolbarGap))
        Dim pad As Double = Math.Round(metrics.Gap)

        _commandBar = New KitCommandBar(_commands, Function() New CommandContext(Nothing, Nothing, _session)) With {
            .Name = "photo_compare_commands",
            .Wraps = True
        }
        AutomationProperties.SetAutomationId(_commandBar, "photo-compare.commands")

        Return New KitBarSurface(False) With {
            .Padding = New Thickness(pad, Math.Round(metrics.GroupGap), pad, Math.Max(0.0, Math.Round(metrics.GroupGap) - gap)),
            .Child = _commandBar
        }
    End Function

    Private Function BuildSidePane(isLeft As Boolean, metrics As KitMetrics,
                                   ByRef headerOut As TextBlock, ByRef canvasOut As PhotoCompareCanvas,
                                   ByRef emptyOut As KitEmptyState) As Grid
        Dim pane As New Grid()
        pane.RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto})
        pane.RowDefinitions.Add(New RowDefinition With {.Height = New GridLength(1.0, GridUnitType.Star)})

        Dim pad As Double = Math.Round(metrics.Gap)
        Dim groupGap As Double = Math.Round(metrics.GroupGap)
        Dim headerText As New TextBlock With {
            .Name = If(isLeft, "photo_compare_left_header", "photo_compare_right_header"),
            .FlowDirection = System.Windows.FlowDirection.LeftToRight,
            .TextTrimming = TextTrimming.CharacterEllipsis,
            .VerticalAlignment = VerticalAlignment.Center
        }
        headerText.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextPrimary")
        AutomationProperties.SetAutomationId(headerText, If(isLeft, "photo-compare.header.left", "photo-compare.header.right"))
        headerOut = headerText

        Dim headerSurface As New KitBarSurface(False) With {
            .Padding = New Thickness(pad, groupGap, pad, groupGap),
            .Child = headerText
        }
        Grid.SetRow(headerSurface, 0)
        pane.Children.Add(headerSurface)

        Dim contentHost As New Grid()
        canvasOut = New PhotoCompareCanvas(_model, isLeft)
        emptyOut = New KitEmptyState()
        contentHost.Children.Add(canvasOut)
        contentHost.Children.Add(emptyOut)
        Grid.SetRow(contentHost, 1)
        pane.Children.Add(contentHost)

        Return pane
    End Function

    Private Sub RefreshSides()
        ApplySideState(_model.Document.Left, _leftHeader, _leftCanvas, _leftEmpty)
        ApplySideState(_model.Document.Right, _rightHeader, _rightCanvas, _rightEmpty)
    End Sub

    Private Shared Sub ApplySideState(side As PhotoCompareSide, header As TextBlock,
                                      canvas As PhotoCompareCanvas, empty As KitEmptyState)
        header.Text = Localization.PlainValue(side.HeaderLine())
        If side.IsLoaded Then
            canvas.Visibility = Visibility.Visible
            empty.State = Nothing
            empty.Visibility = Visibility.Collapsed
        Else
            canvas.Visibility = Visibility.Collapsed
            empty.State = New EmptyState(side.FailureTitle()) With {
                .Detail = side.FailureDetail(),
                .Glyph = "status.warning"
            }
            empty.Visibility = Visibility.Visible
        End If
    End Sub

    Private Sub RefreshChrome()
        _commandBar?.Refresh()
        _session?.SetStatus(_model.StatusText(), Tone.Neutral)
    End Sub

    Private Sub OnModelStateChanged(sender As Object, e As EventArgs)
        RefreshChrome()
    End Sub

    Private Sub OnModelDocumentChanged(sender As Object, e As EventArgs)
        RefreshSides()
    End Sub

    Private Sub OnBodyLoaded(sender As Object, e As RoutedEventArgs)
        _hostWindow = Window.GetWindow(Me)
        If _hostWindow IsNot Nothing Then
            AddHandler _hostWindow.PreviewKeyDown, AddressOf OnWindowPreviewKeyDown
            AddHandler _hostWindow.Closed, AddressOf OnWindowClosed
        End If
        RefreshChrome()
    End Sub

    Private Sub OnBodyUnloaded(sender As Object, e As RoutedEventArgs)
        DetachWindowHandlers()
        RemoveHandler _model.StateChanged, AddressOf OnModelStateChanged
        RemoveHandler _model.DocumentChanged, AddressOf OnModelDocumentChanged
        _leftCanvas.Detach()
        _rightCanvas.Detach()
    End Sub

    Private Sub OnWindowClosed(sender As Object, e As EventArgs)
        DetachWindowHandlers()
        _model.ReleaseProbeDocumentIfOwned()
    End Sub

    Private Sub DetachWindowHandlers()
        If _hostWindow Is Nothing Then Return
        RemoveHandler _hostWindow.PreviewKeyDown, AddressOf OnWindowPreviewKeyDown
        RemoveHandler _hostWindow.Closed, AddressOf OnWindowClosed
        _hostWindow = Nothing
    End Sub

    Private Sub OnWindowPreviewKeyDown(sender As Object, e As KeyEventArgs)
        Dim mods As ModifierKeys = Keyboard.Modifiers
        Dim ctrl As Boolean = (mods And ModifierKeys.Control) = ModifierKeys.Control
        Dim alt As Boolean = (mods And ModifierKeys.Alt) = ModifierKeys.Alt
        If alt Then Return

        If e.Key = Key.Escape AndAlso Not ctrl Then
            e.Handled = True
            _session?.CloseWindow(Nothing)
            Return
        End If

        If ctrl Then Return

        Select Case e.Key
            Case Key.L
                e.Handled = True
                _model.ToggleLinkZoom()
            Case Key.Divide, Key.OemQuestion, Key.D0, Key.NumPad0
                e.Handled = True
                _model.ResetZoom()
            Case Key.Add, Key.OemPlus
                e.Handled = True
                _model.ZoomStep(zoomIn:=True, fast:=False)
            Case Key.Subtract, Key.OemMinus
                e.Handled = True
                _model.ZoomStep(zoomIn:=False, fast:=False)
        End Select
    End Sub

    Private Shared Function CurrentMetrics() As KitMetrics
        If KitApp.Host IsNot Nothing Then Return KitApp.Host.Metrics()
        Return KitMetrics.ForProfile(KitProfile.Compact, 1.0)
    End Function

End Class
#End If
