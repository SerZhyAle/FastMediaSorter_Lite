Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Controls.Primitives
Imports Sza.UiKit.Glyphs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Lists
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell

Namespace Controls
    Public NotInheritable Class KitCommandBar
        Inherits Control

        Private ReadOnly _context As Func(Of CommandContext)
        Private ReadOnly _sourceCommands As KitCommand()
        Private _runner As CommandRunner
        Private _surface As ContentControl
        Private _panel As Panel
        Private _buttons As KitCommandButton() = Array.Empty(Of KitCommandButton)()
        Private _extra As KitCommand() = Array.Empty(Of KitCommand)()
        Private _bar As List(Of KitCommand)
        Private _declaredMore As List(Of KitCommand) = New List(Of KitCommand)()
        Private _actualMore As KitCommand() = Array.Empty(Of KitCommand)()
        Private _more As Button
        Private _moreGlyph As KitGlyph
        Private _wraps As Boolean
        Private _look As CommandLook
        Private _listening As Boolean

        Shared Sub New()
            DefaultStyleKeyProperty.OverrideMetadata(GetType(KitCommandBar), New FrameworkPropertyMetadata(GetType(KitCommandBar)))
        End Sub

        Public Sub New(commands As KitCommand(), context As Func(Of CommandContext))
            If context Is Nothing Then Throw New ArgumentNullException(NameOf(context))
            _sourceCommands = If(commands, Array.Empty(Of KitCommand)()).ToArray()
            Me.Commands = Array.AsReadOnly(_sourceCommands)
            _context = context
            Focusable = False
            SetResourceReference(TemplateProperty, "Kit.CommandBarTemplate")
            AddHandler Loaded, AddressOf OnLoaded
            AddHandler Unloaded, AddressOf OnUnloaded
        End Sub

        Public ReadOnly Property Commands As IReadOnlyList(Of KitCommand)

        ''' <summary>A long bar wraps whole buttons onto a further row.</summary>
        Public Property Wraps As Boolean
            Get
                Return _wraps
            End Get
            Set(value As Boolean)
                If value = _wraps Then Return
                _wraps = value
                _bar = Nothing
                If _surface IsNot Nothing Then Refresh()
            End Set
        End Property

        Friend Property Look As CommandLook
            Get
                Return _look
            End Get
            Set(value As CommandLook)
                If value = _look Then Return
                _look = value
                _bar = Nothing
                If _surface IsNot Nothing Then Refresh()
            End Set
        End Property

        ''' <summary>Opens the menu of a bar command that declares a submenu, as its button does.</summary>
        Public Sub OpenMenu(commandId As String)
            Dim button = _buttons.FirstOrDefault(Function(item) String.Equals(item.Command.Id, commandId, StringComparison.Ordinal))
            If button Is Nothing OrElse PresentationSource.FromVisual(button) Is Nothing Then Return
            button.OpenMenu()
        End Sub

        Friend Sub Attach(runner As CommandRunner)
            If runner Is Nothing Then Throw New ArgumentNullException(NameOf(runner))
            StopListening()
            _runner = runner
            _bar = Nothing
            If _surface IsNot Nothing Then Refresh()
        End Sub

        Friend Sub AppendToMore(items As IReadOnlyList(Of KitCommand))
            _extra = If(items, Array.Empty(Of KitCommand)()).ToArray()
            If _surface IsNot Nothing Then Refresh()
        End Sub

        Public Overrides Sub OnApplyTemplate()
            If _surface IsNot Nothing Then _surface.Content = Nothing
            MyBase.OnApplyTemplate()
            _surface = TryCast(GetTemplateChild("PART_Items"), ContentControl)
            _bar = Nothing
            Refresh()
        End Sub

        Public Sub Refresh()
            If _surface Is Nothing Then Return
            If _runner Is Nothing Then _runner = New CommandRunner(_context()?.Session, KitApp.Host)
            If IsLoaded AndAlso Not _listening Then
                AddHandler _runner.StateChanged, AddressOf OnCommandStateChanged
                _listening = True
            End If
            Dim host = _runner.Host
            FlowDirection = If(If(host?.IsRightToLeft, False), FlowDirection.RightToLeft, FlowDirection.LeftToRight)
            Dim hasPart As Func(Of String, Boolean) = Function(part) If(host?.Parts?.Has(part), False)
            Dim desired = CommandLayout.Bar(_sourceCommands, hasPart)
            _declaredMore = CommandLayout.More(_sourceCommands, hasPart)
            _declaredMore.AddRange(_extra.Where(Function(command) command IsNot Nothing))
            Dim metrics = If(host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0))
            If _bar Is Nothing OrElse Not _bar.SequenceEqual(desired) Then
                _bar = desired
                Rebuild(metrics)
            End If
            For Each button As KitCommandButton In _buttons
                button.Refresh()
            Next
            UpdateMoreCaption()
            If _wraps Then UpdateMore(_bar.Count)
            _panel.InvalidateMeasure()
        End Sub

        Private Sub Rebuild(metrics As KitMetrics)
            _buttons = _bar.Select(Function(command) New KitCommandButton(command, _context, _runner, _look)).ToArray()
            If _more IsNot Nothing Then
                RemoveHandler _more.Click, AddressOf OnMoreClick
                RemoveHandler _more.IsEnabledChanged, AddressOf OnMoreIsEnabledChanged
            End If
            _moreGlyph = Nothing
            _more = New Button With {.MinWidth = metrics.TargetMin, .MinHeight = metrics.ControlHeight}
            _more.Padding = New Thickness(metrics.ToolbarPadX, 0, metrics.ToolbarPadX, 0)
            _more.SetResourceReference(StyleProperty, "Kit.FlatCommand")
            AutomationProperties.SetAutomationId(_more, "@more")
            AddHandler _more.Click, AddressOf OnMoreClick
            AddHandler _more.IsEnabledChanged, AddressOf OnMoreIsEnabledChanged
            _actualMore = Array.Empty(Of KitCommand)()
            Dim slots As CommandSlot() = _bar.Select(Function(command, index) New CommandSlot With {
                 .Gap = GapBefore(index, metrics)
            }).ToArray()

            If _wraps Then
                Dim wrapped As New WrapPanel()
                For i As Integer = 0 To _buttons.Length - 1
                    _buttons(i).Margin = New Thickness(slots(i).Gap, 0, 0, metrics.ToolbarGap)
                    wrapped.Children.Add(_buttons(i))
                Next
                _more.Margin = New Thickness(metrics.ToolbarGap, 0, 0, metrics.ToolbarGap)
                wrapped.Children.Add(_more)
                _panel = wrapped
            Else
                _panel = New OverflowPanel(Me, slots, metrics.ToolbarGap)
            End If

            _surface.Content = _panel
        End Sub

        Private Function GapBefore(index As Integer, metrics As KitMetrics) As Double
            If index = 0 Then Return 0
            If _bar(index).Rank = CommandRank.Destructive AndAlso _bar(index - 1).Rank <> CommandRank.Destructive Then
                Return metrics.DestructiveGap
            End If
            If _bar(index - 1).Rank = CommandRank.Primary Then Return metrics.PrimaryGap
            Return metrics.ToolbarGap
        End Function

        Private Sub UpdateMoreCaption()
            Dim caption As String = If(_runner.Host?.Strings?.More, "More")
            If String.Equals(AutomationProperties.GetName(_more), caption, StringComparison.Ordinal) Then
                ApplyMoreGlyphInk()
                Return
            End If
            Dim glyph = KitCommandButton.CommandIcon(New KitCommand("@more", caption, Nothing) With {.Glyph = "nav.more"}, _runner.Host)
            _moreGlyph = TryCast(glyph, KitGlyph)
            Dim content As New StackPanel With {.Orientation = Orientation.Horizontal}
            If glyph IsNot Nothing Then content.Children.Add(glyph)
            content.Children.Add(New AccessText With {.Text = KitText.ToAccessText(caption)})
            _more.Content = content
            AutomationProperties.SetName(_more, ShellRules.PlainCaption(caption))
            ApplyMoreGlyphInk()
        End Sub

        Private Sub OnMoreIsEnabledChanged(sender As Object, e As DependencyPropertyChangedEventArgs)
            ApplyMoreGlyphInk()
        End Sub

        Private Sub ApplyMoreGlyphInk()
            If _more Is Nothing OrElse _moreGlyph Is Nothing Then Return
            _moreGlyph.SetResourceReference(KitGlyph.InkProperty, If(_more.IsEnabled, "Theme.TextPrimary", "Theme.TextDisabled"))
        End Sub

        Private Sub UpdateMore(visibleCount As Integer)
            Dim commands = _bar.Skip(visibleCount).Concat(_declaredMore).
                DistinctBy(Function(command) command.Id, StringComparer.Ordinal).ToArray()
            If _wraps Then _more.Visibility = If(commands.Length = 0, Visibility.Collapsed, Visibility.Visible)
            If commands.SequenceEqual(_actualMore) Then Return
            If _more.ContextMenu IsNot Nothing Then _more.ContextMenu.IsOpen = False
            _actualMore = commands
            _more.ContextMenu = If(commands.Length = 0, Nothing,
                                   KitMenus.Build(commands, Nothing, _context, _runner, _runner.Host))
        End Sub

        Private Sub OnMoreClick(sender As Object, e As RoutedEventArgs)
            Dim menu = _more.ContextMenu
            If menu Is Nothing Then Return
            menu.PlacementTarget = _more
            menu.Placement = PlacementMode.Bottom
            menu.IsOpen = True
        End Sub

        Private Sub OnLoaded(sender As Object, e As RoutedEventArgs)
            Refresh()
        End Sub

        Private Sub OnUnloaded(sender As Object, e As RoutedEventArgs)
            StopListening()
        End Sub

        Private Sub OnCommandStateChanged(sender As Object, e As EventArgs)
            Refresh()
        End Sub

        Private Sub StopListening()
            If Not _listening Then Return
            RemoveHandler _runner.StateChanged, AddressOf OnCommandStateChanged
            _listening = False
        End Sub

        Private NotInheritable Class OverflowPanel
            Inherits Panel

            Private ReadOnly _owner As KitCommandBar
            Private ReadOnly _slots As CommandSlot()
            Private ReadOnly _moreGap As Double
            Private _visibleCount As Integer
            Private _showMore As Boolean

            Public Sub New(owner As KitCommandBar, slots As CommandSlot(), moreGap As Double)
                _owner = owner
                _slots = slots
                _moreGap = moreGap
                For Each button In owner._buttons
                    Children.Add(button)
                Next
                Children.Add(owner._more)
            End Sub

            Protected Overrides Function MeasureOverride(availableSize As Size) As Size
                Dim unconstrained As New Size(Double.PositiveInfinity, availableSize.Height)
                For i As Integer = 0 To _slots.Length - 1
                    Dim child = InternalChildren(i)
                    child.Measure(unconstrained)
                    _slots(i).Width = child.DesiredSize.Width
                Next
                Dim more = _owner._more
                more.Measure(unconstrained)
                Dim widths = _slots.Select(Function(slot) slot.Width).ToArray()
                Dim gaps = _slots.Select(Function(slot) slot.Gap).ToArray()
                Dim primary = _owner._bar.Count > 0 AndAlso _owner._bar(0).Rank = CommandRank.Primary
                Dim needsMore = _owner._declaredMore.Count > 0 OrElse
                    CommandLayout.OverflowCount(widths, gaps, 0, availableSize.Width, primary) > 0
                Dim moved = If(needsMore, CommandLayout.OverflowCount(widths, gaps,
                    more.DesiredSize.Width + _moreGap, availableSize.Width, primary), 0)
                _visibleCount = _slots.Length - moved
                _showMore = moved > 0 OrElse _owner._declaredMore.Count > 0
                _owner.UpdateMore(_visibleCount)

                Dim width As Double = 0
                Dim height As Double = 0
                For i As Integer = 0 To _slots.Length - 1
                    Dim child = InternalChildren(i)
                    child.Visibility = If(i < _visibleCount, Visibility.Visible, Visibility.Hidden)
                    If i >= _visibleCount Then Continue For
                    width += _slots(i).Gap + _slots(i).Width
                    height = Math.Max(height, child.DesiredSize.Height)
                Next
                more.Visibility = If(_showMore, Visibility.Visible, Visibility.Hidden)
                If _showMore Then
                    width += more.DesiredSize.Width + If(_visibleCount > 0, _moreGap, 0)
                    height = Math.Max(height, more.DesiredSize.Height)
                End If
                Return New Size(width, height)
            End Function

            Protected Overrides Function ArrangeOverride(finalSize As Size) As Size
                Dim left As Double = 0
                For i As Integer = 0 To _slots.Length - 1
                    If i < _visibleCount Then
                        left += _slots(i).Gap
                        InternalChildren(i).Arrange(New Rect(left, 0, _slots(i).Width, finalSize.Height))
                        left += _slots(i).Width
                    Else
                        InternalChildren(i).Arrange(New Rect(0, 0, 0, 0))
                    End If
                Next
                Dim more = _owner._more
                Dim start = left + If(_visibleCount > 0, _moreGap, 0)
                more.Arrange(If(_showMore, New Rect(start, 0, more.DesiredSize.Width, finalSize.Height), New Rect(0, 0, 0, 0)))
                Return finalSize
            End Function
        End Class
    End Class
End Namespace
