Imports System.Globalization
Imports System.IO
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Data
Imports System.Windows.Media
Imports System.Windows.Media.Imaging
Imports Sza.UiKit.Glyphs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Lists
Imports Sza.UiKit.Model

Namespace Rows

    Friend NotInheritable Class RowBoolToVisibilityConverter
        Implements IValueConverter

        Public Function Convert(value As Object, targetType As Type, parameter As Object, culture As CultureInfo) As Object Implements IValueConverter.Convert
            Dim flag As Boolean = TypeOf value Is Boolean AndAlso CBool(value)
            Dim invert As Boolean = String.Equals(TryCast(parameter, String), "Invert", StringComparison.OrdinalIgnoreCase)
            If invert Then flag = Not flag
            Return If(flag, Visibility.Visible, Visibility.Collapsed)
        End Function

        Public Function ConvertBack(value As Object, targetType As Type, parameter As Object, culture As CultureInfo) As Object Implements IValueConverter.ConvertBack
            Return Binding.DoNothing
        End Function
    End Class

    Friend NotInheritable Class RowStringToVisibilityConverter
        Implements IValueConverter

        Public Function Convert(value As Object, targetType As Type, parameter As Object, culture As CultureInfo) As Object Implements IValueConverter.Convert
            Dim text As String = TryCast(value, String)
            Dim hasText As Boolean = Not String.IsNullOrEmpty(text)
            Dim invert As Boolean = String.Equals(TryCast(parameter, String), "Invert", StringComparison.OrdinalIgnoreCase)
            If invert Then hasText = Not hasText
            Return If(hasText, Visibility.Visible, Visibility.Collapsed)
        End Function

        Public Function ConvertBack(value As Object, targetType As Type, parameter As Object, culture As CultureInfo) As Object Implements IValueConverter.ConvertBack
            Return Binding.DoNothing
        End Function
    End Class

    Friend NotInheritable Class RowNullToVisibilityConverter
        Implements IValueConverter

        Public Function Convert(value As Object, targetType As Type, parameter As Object, culture As CultureInfo) As Object Implements IValueConverter.Convert
            Dim hasValue As Boolean = value IsNot Nothing
            Dim invert As Boolean = String.Equals(TryCast(parameter, String), "Invert", StringComparison.OrdinalIgnoreCase)
            If invert Then hasValue = Not hasValue
            Return If(hasValue, Visibility.Visible, Visibility.Collapsed)
        End Function

        Public Function ConvertBack(value As Object, targetType As Type, parameter As Object, culture As CultureInfo) As Object Implements IValueConverter.ConvertBack
            Return Binding.DoNothing
        End Function
    End Class

    Friend NotInheritable Class RowSpacing
        ' Keep the scalar metrics live when the kit replaces its scale resource dictionary.
        Public Shared ReadOnly LeftMarginProperty As DependencyProperty =
            DependencyProperty.RegisterAttached("LeftMargin", GetType(Double), GetType(RowSpacing),
                New PropertyMetadata(0.0, AddressOf OnLeftMarginChanged))

        Public Shared ReadOnly HorizontalPaddingProperty As DependencyProperty =
            DependencyProperty.RegisterAttached("HorizontalPadding", GetType(Double), GetType(RowSpacing),
                New PropertyMetadata(0.0, AddressOf OnHorizontalPaddingChanged))

        Private Sub New()
        End Sub

        Public Shared Function GetLeftMargin(element As FrameworkElement) As Double
            Return CDbl(element.GetValue(LeftMarginProperty))
        End Function

        Public Shared Sub SetLeftMargin(element As FrameworkElement, value As Double)
            element.SetValue(LeftMarginProperty, value)
        End Sub

        Public Shared Function GetHorizontalPadding(element As FrameworkElement) As Double
            Return CDbl(element.GetValue(HorizontalPaddingProperty))
        End Function

        Public Shared Sub SetHorizontalPadding(element As FrameworkElement, value As Double)
            element.SetValue(HorizontalPaddingProperty, value)
        End Sub

        Private Shared Sub OnLeftMarginChanged(element As DependencyObject, e As DependencyPropertyChangedEventArgs)
            element.SetCurrentValue(FrameworkElement.MarginProperty, New Thickness(CDbl(e.NewValue), 0, 0, 0))
        End Sub

        Private Shared Sub OnHorizontalPaddingChanged(element As DependencyObject, e As DependencyPropertyChangedEventArgs)
            Dim padding As Double = CDbl(e.NewValue)
            Dim target As DependencyProperty = If(TypeOf element Is Border, Border.PaddingProperty, Control.PaddingProperty)
            element.SetCurrentValue(target, New Thickness(padding, 0, padding, 0))
        End Sub
    End Class

    Friend NotInheritable Class RowChoiceImageConverter
        Implements IValueConverter

        Public Function Convert(value As Object, targetType As Type, parameter As Object, culture As CultureInfo) As Object Implements IValueConverter.Convert
            Dim assetName As String = TryCast(value, String)
            If String.IsNullOrEmpty(assetName) Then Return Nothing
            Dim host As IKitHost = Shell.KitApp.Host
            If host Is Nothing Then Return Nothing
            Try
                Using stream As Stream = host.OpenAsset(assetName)
                    If stream Is Nothing Then Return Nothing
                    Dim bmp As New BitmapImage()
                    bmp.BeginInit()
                    bmp.CacheOption = BitmapCacheOption.OnLoad
                    bmp.StreamSource = stream
                    bmp.EndInit()
                    bmp.Freeze()
                    Return bmp
                End Using
            Catch
                Return Nothing
            End Try
        End Function

        Public Function ConvertBack(value As Object, targetType As Type, parameter As Object, culture As CultureInfo) As Object Implements IValueConverter.ConvertBack
            Return Binding.DoNothing
        End Function
    End Class

    ''' <summary>Command buttons for setting rows and groups.</summary>
    Friend NotInheritable Class RowCommandStrip
        Inherits Panel

        Private Shared ReadOnly GapProperty As DependencyProperty =
            DependencyProperty.Register("Gap", GetType(Double), GetType(RowCommandStrip),
                                        New FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsMeasure))

        ' Layout rounding may arrange the strip up to half a device pixel narrower than the line it measured;
        ' without this slack the last button wraps outside the one-line row and covers the next one (FMSWIN-1210).
        Private Const WrapTolerance As Double = 0.5

        Private _commands As IReadOnlyList(Of KitCommand)
        Private ReadOnly _contextFactory As Func(Of CommandContext)
        Private ReadOnly _parts As IInstalledParts
        Private ReadOnly _glyphOnly As Boolean
        Private ReadOnly _buttons As New List(Of Tuple(Of KitCommand, Button))()

        Friend Sub New(commands As IReadOnlyList(Of KitCommand), contextFactory As Func(Of CommandContext),
                       parts As IInstalledParts, Optional glyphOnly As Boolean = False)
            VerticalAlignment = VerticalAlignment.Center
            SetResourceReference(GapProperty, If(glyphOnly, "Metric.GroupGap", "Metric.Gap"))
            _commands = If(commands, Array.Empty(Of KitCommand)())
            _contextFactory = contextFactory
            _parts = parts
            _glyphOnly = glyphOnly

            BuildButtons()
            RefreshEnabled()
            AddHandler Loaded, Sub(s, e) NotifyRowsPeer()
            AddHandler IsVisibleChanged, Sub(s, e) NotifyRowsPeer()
        End Sub

        ' A row peer keeps the child list it read before these buttons were drawn or shown, and a client with no
        ' event subscription never invalidates it (FMSWIN-1195). The group resets it asynchronously.
        Private Sub NotifyRowsPeer()
            Dim parent As DependencyObject = VisualTreeHelper.GetParent(Me)
            While parent IsNot Nothing
                Dim block As GroupBlock = TryCast(parent, GroupBlock)
                If block IsNot Nothing Then
                    block.QueueRowsPeerReset()
                    Return
                End If
                parent = VisualTreeHelper.GetParent(parent)
            End While
        End Sub

        Friend ReadOnly Property Commands As IReadOnlyList(Of KitCommand)
            Get
                Return _commands
            End Get
        End Property

        Friend ReadOnly Property Buttons As IReadOnlyList(Of Button)
            Get
                Return _buttons.Select(Function(p) p.Item2).ToArray()
            End Get
        End Property

        Protected Overrides Function MeasureOverride(constraint As Size) As Size
            For Each child As UIElement In InternalChildren
                child.Measure(New Size(constraint.Width, Double.PositiveInfinity))
            Next
            Return LayoutLines(constraint.Width, arrange:=False)
        End Function

        Protected Overrides Function ArrangeOverride(finalSize As Size) As Size
            LayoutLines(finalSize.Width, arrange:=True)
            Return finalSize
        End Function

        Private Function LayoutLines(availableWidth As Double, arrange As Boolean) As Size
            Dim gap As Double = CDbl(GetValue(GapProperty))
            Dim line As New List(Of UIElement)
            Dim width As Double = 0.0
            Dim height As Double = 0.0
            Dim widest As Double = 0.0
            Dim y As Double = 0.0
            For Each child As UIElement In InternalChildren
                If child.Visibility = Visibility.Collapsed Then Continue For
                Dim childWidth As Double = Math.Min(availableWidth, child.DesiredSize.Width)
                If line.Count > 0 AndAlso width + gap + childWidth > availableWidth + WrapTolerance Then
                    If arrange Then ArrangeLine(line, availableWidth, gap, y, height)
                    widest = Math.Max(widest, width)
                    y += height + gap
                    line.Clear()
                    width = 0.0
                    height = 0.0
                End If
                If line.Count > 0 Then width += gap
                line.Add(child)
                width += childWidth
                height = Math.Max(height, child.DesiredSize.Height)
            Next
            If arrange Then ArrangeLine(line, availableWidth, gap, y, height)
            Return New Size(Math.Max(widest, width), y + height)
        End Function

        Private Shared Sub ArrangeLine(line As List(Of UIElement), availableWidth As Double, gap As Double,
                                       y As Double, height As Double)
            ' WPF mirrors the panel coordinates for right-to-left flow.
            Dim x As Double = 0.0
            For Each child As UIElement In line
                Dim width As Double = Math.Min(availableWidth, child.DesiredSize.Width)
                child.Arrange(New Rect(x, y, width, height))
                x += width + gap
            Next
        End Sub

        Friend Sub RefreshEnabled()
            Dim ctx As CommandContext = If(_contextFactory IsNot Nothing, _contextFactory.Invoke(), New CommandContext(Nothing, Nothing, Nothing))
            Dim shownBefore As Visibility() = _buttons.Select(Function(p) p.Item2.Visibility).ToArray()
            For Each pair As Tuple(Of KitCommand, Button) In _buttons
                Dim cmd As KitCommand = pair.Item1
                Dim btn As Button = pair.Item2
                Dim avail As Availability = ModelWalk.StateOf(cmd, _parts)
                If avail.State = PartState.Absent OrElse Not ModelWalk.CommandIsVisible(cmd) Then
                    btn.Visibility = Visibility.Collapsed
                    btn.IsEnabled = False
                    Continue For
                End If
                btn.Visibility = Visibility.Visible

                Dim enabled As Boolean = (avail.State = PartState.Ready OrElse avail.State = PartState.Broken)
                Dim reason As String = If(avail.State = PartState.Off OrElse avail.State = PartState.Restricted, avail.Reason, Nothing)
                If enabled AndAlso cmd.CanRun IsNot Nothing Then
                    Try
                        enabled = cmd.CanRun.Invoke(ctx)
                    Catch
                        enabled = False
                    End Try
                End If
                If Not enabled AndAlso String.IsNullOrEmpty(reason) AndAlso cmd.DisabledReason IsNot Nothing Then
                    Try
                        reason = cmd.DisabledReason.Invoke(ctx)
                    Catch
                    End Try
                End If

                btn.IsEnabled = enabled
                If Not String.IsNullOrEmpty(reason) Then
                    btn.ToolTip = reason
                    AutomationProperties.SetHelpText(btn, reason)
                ElseIf IsBare(cmd) Then
                    btn.ToolTip = KitText.PlainText(cmd.Caption)
                End If

                If Not IsBare(cmd) AndAlso cmd.LiveCaption IsNot Nothing Then
                    Dim live As String = cmd.LiveCaption.Invoke()
                    If live IsNot Nothing Then
                        Dim at As AccessText = FindAccessText(btn.Content)
                        If at IsNot Nothing Then at.Text = KitText.ToAccessText(live)
                        AutomationProperties.SetName(btn, KitText.PlainText(live))
                    End If
                End If
            Next
            Visibility = If(_buttons.Any(Function(pair) pair.Item2.Visibility = Visibility.Visible),
                            Visibility.Visible, Visibility.Collapsed)
            If Not shownBefore.SequenceEqual(_buttons.Select(Function(p) p.Item2.Visibility)) Then NotifyRowsPeer()
        End Sub

        ''' <summary>Gives the drawn buttons new command objects, in place, so the keyboard focus stays on them. False,
        ''' with nothing changed, when the line is not the same buttons: the caller builds a new strip.</summary>
        Friend Function Retarget(commands As IReadOnlyList(Of KitCommand)) As Boolean
            Dim drawn As KitCommand() = commands.Where(Function(c) c IsNot Nothing).ToArray()
            If drawn.Length <> _buttons.Count Then Return False
            For i As Integer = 0 To drawn.Length - 1
                Dim old As KitCommand = _buttons(i).Item1
                If Not String.Equals(old.Id, drawn(i).Id, StringComparison.Ordinal) OrElse
                   Not String.Equals(old.Caption, drawn(i).Caption, StringComparison.Ordinal) OrElse
                   Not String.Equals(old.Glyph, drawn(i).Glyph, StringComparison.Ordinal) OrElse
                   old.HideCaption <> drawn(i).HideCaption OrElse
                   old.Rank <> drawn(i).Rank Then Return False
            Next
            For i As Integer = 0 To drawn.Length - 1
                _buttons(i) = Tuple.Create(drawn(i), _buttons(i).Item2)
            Next
            _commands = commands
            RefreshEnabled()
            Return True
        End Function

        Private Sub BuildButtons()
            For Each cmd As KitCommand In _commands
                If cmd Is Nothing Then Continue For
                Dim btn As Button = CreateButton(cmd)
                _buttons.Add(Tuple.Create(cmd, btn))
                Children.Add(btn)
            Next
        End Sub

        ''' <summary>The command is drawn as its glyph alone: every one of a glyph-only line, and one that hides its
        ''' own caption and has a glyph to show. The caption stays the tooltip and the accessible name.</summary>
        Private Function IsBare(cmd As KitCommand) As Boolean
            Return _glyphOnly OrElse (cmd.HideCaption AndAlso Not String.IsNullOrEmpty(cmd.Glyph))
        End Function

        Private Function CreateButton(cmd As KitCommand) As Button
            Dim bare As Boolean = IsBare(cmd)
            Dim hasGlyph As Boolean = Not String.IsNullOrEmpty(cmd.Glyph)
            Dim hasCaption As Boolean = Not bare AndAlso Not String.IsNullOrEmpty(cmd.Caption)
            Dim panel As New Grid With {
                .VerticalAlignment = VerticalAlignment.Center
            }

            If hasGlyph AndAlso hasCaption Then
                panel.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})
                panel.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})
                panel.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1.0, GridUnitType.Star)})
            ElseIf hasGlyph Then
                panel.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})
            ElseIf hasCaption Then
                panel.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1.0, GridUnitType.Star)})
            End If

            If hasGlyph Then
                Dim glyph As New KitGlyph With {
                    .GlyphId = cmd.Glyph,
                    .VerticalAlignment = VerticalAlignment.Center
                }
                glyph.SetResourceReference(KitGlyph.SideProperty, "Metric.Glyph")
                Probe.ProbeHint.SetAllow(glyph, Probe.ProbeAllow.Decorative)
                Grid.SetColumn(glyph, 0)
                panel.Children.Add(glyph)
                If hasCaption Then
                    Dim sp As New Border With {.IsHitTestVisible = False}
                    sp.SetResourceReference(WidthProperty, "Metric.Gap")
                    Grid.SetColumn(sp, 1)
                    panel.Children.Add(sp)
                End If
            End If

            If hasCaption Then
                Dim access As New AccessText With {
                    .Text = KitText.ToAccessText(cmd.Caption),
                    .VerticalAlignment = VerticalAlignment.Center,
                    .TextWrapping = TextWrapping.Wrap
                }
                Grid.SetColumn(access, If(hasGlyph, 2, 0))
                panel.Children.Add(access)
            End If

            Dim btn As New Button With {
                .Content = panel,
                .VerticalAlignment = VerticalAlignment.Center
            }
            If bare Then
                btn.SetResourceReference(StyleProperty, "Shell.HelpMark")
                btn.ToolTip = KitText.PlainText(cmd.Caption)
            Else
                btn.SetResourceReference(StyleProperty, "Kit.RowButton")
                If cmd.Rank = CommandRank.Primary Then
                    btn.Tag = "Primary"
                ElseIf cmd.Rank = CommandRank.Destructive Then
                    btn.Tag = "Danger"
                End If
            End If

            AutomationProperties.SetAutomationId(btn, cmd.Id)
            AutomationProperties.SetName(btn, If(Not String.IsNullOrEmpty(cmd.Caption), KitText.PlainText(cmd.Caption), cmd.Id))

            Dim running As Boolean = False
            AddHandler btn.Click,
                Async Sub(s, e)
                    ' Read at click time: Retarget may have given this button a newer command.
                    Dim captured As KitCommand = _buttons.FirstOrDefault(Function(p) p.Item2 Is btn)?.Item1
                    If running OrElse captured?.Run Is Nothing OrElse Not ModelWalk.CommandIsVisible(captured) Then Return
                    running = True
                    Dim ctx As CommandContext = Nothing
                    Try
                        ctx = If(_contextFactory IsNot Nothing, _contextFactory.Invoke(), New CommandContext(Nothing, Nothing, Nothing))
                        If captured.CanRun IsNot Nothing AndAlso Not captured.CanRun.Invoke(ctx) Then Return
                        If Not Await CommandRunner.ConfirmAsync(captured, ctx, ctx.Session) Then Return
                        If captured.Visible IsNot Nothing AndAlso Not ModelWalk.CommandIsVisible(captured) Then Return
                        If ModelWalk.StateOf(captured, _parts).State = PartState.Absent Then Return
                        If ctx.Session IsNot Nothing Then ctx.Session.Cancel.ThrowIfCancellationRequested()
                        Await captured.Run.Invoke(ctx)
                    Catch ex As OperationCanceledException When ctx?.Session IsNot Nothing AndAlso ctx.Session.Cancel.IsCancellationRequested
                    Catch
                        Dim message As String = Shell.KitApp.Host?.Strings?.CommandFailed
                        If Not String.IsNullOrEmpty(message) Then ctx?.Session?.Notify(message, Tone.Danger)
                    Finally
                        running = False
                        RefreshEnabled()
                    End Try
                End Sub

            Return btn
        End Function

        Private Shared Function FindAccessText(content As Object) As AccessText
            Dim p As Panel = TryCast(content, Panel)
            If p Is Nothing Then Return Nothing
            For Each child As UIElement In p.Children
                Dim at As AccessText = TryCast(child, AccessText)
                If at IsNot Nothing Then Return at
            Next
            Return Nothing
        End Function

    End Class

    Friend NotInheritable Class RowCommandPresenterConverter
        Implements IValueConverter

        Public Function Convert(value As Object, targetType As Type, parameter As Object, culture As CultureInfo) As Object Implements IValueConverter.Convert
            Dim row As RowModel = TryCast(value, RowModel)
            If row IsNot Nothing Then
                If row.FrameCommand Is Nothing Then Return Nothing
                Dim strip As New RowCommandStrip(New KitCommand() {row.FrameCommand}, row.Scope.CommandContext, row.Scope.Host.Parts)
                row.AttachFrameCommandStrip(strip)
                Return strip
            End If
            Dim cmd As KitCommand = TryCast(value, KitCommand)
            If cmd IsNot Nothing Then
                Return New RowCommandStrip(New KitCommand() {cmd}, Nothing, Nothing)
            End If
            Return Nothing
        End Function

        Public Function ConvertBack(value As Object, targetType As Type, parameter As Object, culture As CultureInfo) As Object Implements IValueConverter.ConvertBack
            Return Binding.DoNothing
        End Function
    End Class

    ''' <summary>Extracts plain accessible text for UIA item containers, falling back from known kit models to ToString.</summary>
    Friend NotInheritable Class ItemAccessibleNameConverter
        Implements IValueConverter

        Public Function Convert(value As Object, targetType As Type, parameter As Object, culture As CultureInfo) As Object Implements IValueConverter.Convert
            If value Is Nothing Then Return ""
            Dim choice As ChoiceItem = TryCast(value, ChoiceItem)
            If choice IsNot Nothing Then Return KitBidi.Plain(choice.Text)
            Dim row As RowModel = TryCast(value, RowModel)
            If row IsNot Nothing Then Return If(row.AccessibleName, "")
            Dim grp As GroupModel = TryCast(value, GroupModel)
            If grp IsNot Nothing Then Return If(grp.Caption, "")
            Dim draft As DraftBarRowModel = TryCast(value, DraftBarRowModel)
            If draft IsNot Nothing Then Return If(draft.PendingText, "")
            Dim radioOpt As RadioOptionModel = TryCast(value, RadioOptionModel)
            If radioOpt IsNot Nothing Then Return KitBidi.Plain(radioOpt.Text)
            Dim picker As PickerModel = TryCast(value, PickerModel)
            If picker IsNot Nothing Then Return KitText.PlainText(picker.Caption)
            Return KitBidi.Plain(value.ToString())
        End Function

        Public Function ConvertBack(value As Object, targetType As Type, parameter As Object, culture As CultureInfo) As Object Implements IValueConverter.ConvertBack
            Return Binding.DoNothing
        End Function
    End Class

End Namespace
