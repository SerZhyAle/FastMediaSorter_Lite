Imports System.Collections.Specialized
Imports System.Globalization
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Automation.Peers
Imports System.Windows.Controls
Imports System.Windows.Documents
Imports System.Windows.Input
Imports System.Windows.Media
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model

Namespace Rows

    ''' <summary>Renders a choice-table row caption with optional bidi runs and an inline muted/toned badge.</summary>
    Friend NotInheritable Class ChoiceTableCaption

        Private Sub New()
        End Sub

        Public Shared ReadOnly CaptionProperty As DependencyProperty =
            DependencyProperty.RegisterAttached("Caption", GetType(String), GetType(ChoiceTableCaption),
                                                New PropertyMetadata(Nothing, AddressOf OnTextInputChanged))

        Public Shared ReadOnly BadgeProperty As DependencyProperty =
            DependencyProperty.RegisterAttached("Badge", GetType(String), GetType(ChoiceTableCaption),
                                                New PropertyMetadata(Nothing, AddressOf OnTextInputChanged))

        Public Shared ReadOnly BadgeToneProperty As DependencyProperty =
            DependencyProperty.RegisterAttached("BadgeTone", GetType(Tone), GetType(ChoiceTableCaption),
                                                New PropertyMetadata(Tone.Warning, AddressOf OnTextInputChanged))

        Private Shared ReadOnly HookedProperty As DependencyProperty =
            DependencyProperty.RegisterAttached("Hooked", GetType(Boolean), GetType(ChoiceTableCaption),
                                                New PropertyMetadata(False))

        Public Shared Function GetCaption(element As DependencyObject) As String
            If element Is Nothing Then Return Nothing
            Return TryCast(element.GetValue(CaptionProperty), String)
        End Function

        Public Shared Sub SetCaption(element As DependencyObject, value As String)
            If element Is Nothing Then Return
            element.SetValue(CaptionProperty, value)
        End Sub

        Public Shared Function GetBadge(element As DependencyObject) As String
            If element Is Nothing Then Return Nothing
            Return TryCast(element.GetValue(BadgeProperty), String)
        End Function

        Public Shared Sub SetBadge(element As DependencyObject, value As String)
            If element Is Nothing Then Return
            element.SetValue(BadgeProperty, value)
        End Sub

        Public Shared Function GetBadgeTone(element As DependencyObject) As Tone
            If element Is Nothing Then Return Tone.Warning
            Return DirectCast(element.GetValue(BadgeToneProperty), Tone)
        End Function

        Public Shared Sub SetBadgeTone(element As DependencyObject, value As Tone)
            If element Is Nothing Then Return
            element.SetValue(BadgeToneProperty, value)
        End Sub

        Private Shared Sub OnTextInputChanged(d As DependencyObject, e As DependencyPropertyChangedEventArgs)
            Dim tb As TextBlock = TryCast(d, TextBlock)
            If tb Is Nothing Then Return
            If Not CBool(tb.GetValue(HookedProperty)) Then
                tb.SetValue(HookedProperty, True)
                AddHandler tb.Loaded, AddressOf OnBlockLoaded
            End If
            Redraw(tb)
        End Sub

        Private Shared Sub OnBlockLoaded(sender As Object, e As RoutedEventArgs)
            Dim tb As TextBlock = TryCast(sender, TextBlock)
            If tb IsNot Nothing Then Redraw(tb)
        End Sub

        Private Shared Sub Redraw(tb As TextBlock)
            Dim caption As String = If(GetCaption(tb), "")
            Dim badge As String = If(GetBadge(tb), "")
            Dim rightToLeft As Boolean = (tb.FlowDirection = FlowDirection.RightToLeft)

            If String.IsNullOrEmpty(badge) Then
                KitBidi.DrawLine(tb, caption, rightToLeft)
                Return
            End If

            tb.Inlines.Clear()
            If KitBidi.HasMarks(caption) Then
                For Each span As BidiSpan In KitBidi.Split(caption)
                    Dim r As New Run(span.Text)
                    If span.IsLeftToRight Then r.FlowDirection = FlowDirection.LeftToRight
                    tb.Inlines.Add(r)
                Next
            ElseIf rightToLeft AndAlso KitBidi.IsWholeLeftToRight(caption) Then
                tb.Inlines.Add(New Run(caption) With {.FlowDirection = FlowDirection.LeftToRight})
            ElseIf Not String.IsNullOrEmpty(caption) Then
                tb.Inlines.Add(New Run(caption))
            End If

            If Not String.IsNullOrEmpty(caption) Then
                tb.Inlines.Add(New Run("  "))
            End If

            Dim badgeRun As New Run(badge) With {
                .FontWeight = FontWeights.Normal
            }
            badgeRun.SetResourceReference(TextElement.FontSizeProperty, "Metric.TextSmall")
            badgeRun.SetResourceReference(TextElement.ForegroundProperty, ToneInkKey(GetBadgeTone(tb)))
            If rightToLeft AndAlso KitBidi.IsWholeLeftToRight(badge) Then
                badgeRun.FlowDirection = FlowDirection.LeftToRight
            End If
            tb.Inlines.Add(badgeRun)
        End Sub

        Private Shared Function ToneInkKey(tone As Tone) As String
            Select Case tone
                Case Tone.Warning : Return "Theme.WarningInk"
                Case Tone.Danger : Return "Theme.DangerInk"
                Case Tone.Info : Return "Theme.InfoInk"
                Case Tone.Ok : Return "Theme.SuccessInk"
                Case Else : Return "Theme.TextMuted"
            End Select
        End Function

    End Class

    Friend NotInheritable Class ChoiceTableHeadingText
        Inherits TextBlock

        Protected Overrides Function OnCreateAutomationPeer() As AutomationPeer
            Return New HeadingPeer(Me)
        End Function

        Private NotInheritable Class HeadingPeer
            Inherits TextBlockAutomationPeer

            Public Sub New(owner As ChoiceTableHeadingText)
                MyBase.New(owner)
            End Sub

            Protected Overrides Function GetAutomationIdCore() As String
                Return AutomationProperties.GetAutomationId(Owner)
            End Function

            Protected Overrides Function GetAutomationControlTypeCore() As AutomationControlType
                Return If(String.IsNullOrEmpty(GetAutomationIdCore()), MyBase.GetAutomationControlTypeCore(), AutomationControlType.HeaderItem)
            End Function

            Protected Overrides Function IsControlElementCore() As Boolean
                If Not String.IsNullOrEmpty(GetAutomationIdCore()) Then Return True
                Return MyBase.IsControlElementCore()
            End Function

            Protected Overrides Function IsContentElementCore() As Boolean
                If Not String.IsNullOrEmpty(GetAutomationIdCore()) Then Return True
                Return MyBase.IsContentElementCore()
            End Function
        End Class
    End Class

    Friend NotInheritable Class ChoiceTableLineBorder
        Inherits Border

        Protected Overrides Function OnCreateAutomationPeer() As AutomationPeer
            Return New LinePeer(Me)
        End Function

        Private NotInheritable Class LinePeer
            Inherits FrameworkElementAutomationPeer

            Public Sub New(owner As ChoiceTableLineBorder)
                MyBase.New(owner)
            End Sub

            Protected Overrides Function GetAutomationIdCore() As String
                Return AutomationProperties.GetAutomationId(Owner)
            End Function

            Protected Overrides Function GetAutomationControlTypeCore() As AutomationControlType
                Return AutomationControlType.Group
            End Function

            Protected Overrides Function IsControlElementCore() As Boolean
                Return Not String.IsNullOrEmpty(GetAutomationIdCore())
            End Function

            Protected Overrides Function IsContentElementCore() As Boolean
                Return IsControlElementCore()
            End Function
        End Class
    End Class

    ''' <summary>One radio cell inside a choice-table row: Left/Right moves focus between offered cells without leaving the row.</summary>
    Friend NotInheritable Class ChoiceTableCellButton
        Inherits RadioButton

        Protected Overrides Sub OnGotKeyboardFocus(e As KeyboardFocusChangedEventArgs)
            MyBase.OnGotKeyboardFocus(e)
            Dim cell As ChoiceTableCellModel = TryCast(DataContext, ChoiceTableCellModel)
            If cell IsNot Nothing Then
                cell.Owner.SetTabStop(cell.ColumnId)
            End If
            Dim view As ChoiceTableView = FindAncestor(Of ChoiceTableView)(Me)
            If view IsNot Nothing Then
                view.EnsureChildVisibleBelowStickyHeader(Me)
            End If
        End Sub

        Protected Overrides Sub OnKeyDown(e As KeyEventArgs)
            If e Is Nothing Then Return
            Select Case e.Key
                Case Key.Left, Key.Right
                    Dim rtl As Boolean = (FlowDirection = FlowDirection.RightToLeft)
                    Dim stepDelta As Integer = If(e.Key = Key.Right, 1, -1)
                    If rtl Then stepDelta = -stepDelta
                    MoveWithinRow(stepDelta)
                    e.Handled = True
                    Return
                Case Key.Home
                    MoveToEdge(first:=True)
                    e.Handled = True
                    Return
                Case Key.End
                    MoveToEdge(first:=False)
                    e.Handled = True
                    Return
                Case Key.Enter
                    If IsEnabled AndAlso Visibility = Visibility.Visible Then
                        SetCurrentValue(IsCheckedProperty, True)
                        e.Handled = True
                        Return
                    End If
            End Select
            MyBase.OnKeyDown(e)
        End Sub

        Private Sub MoveWithinRow(stepDelta As Integer)
            Dim siblings As List(Of ChoiceTableCellButton) = SiblingButtons()
            If siblings.Count <= 1 Then Return
            Dim idx As Integer = siblings.IndexOf(Me)
            If idx < 0 Then Return
            Dim nextIdx As Integer = idx + stepDelta
            If nextIdx < 0 Then nextIdx = 0
            If nextIdx >= siblings.Count Then nextIdx = siblings.Count - 1
            FocusSibling(siblings(nextIdx))
        End Sub

        Private Sub MoveToEdge(first As Boolean)
            Dim siblings As List(Of ChoiceTableCellButton) = SiblingButtons()
            If siblings.Count = 0 Then Return
            FocusSibling(If(first, siblings(0), siblings(siblings.Count - 1)))
        End Sub

        Private Shared Sub FocusSibling(target As ChoiceTableCellButton)
            If target Is Nothing Then Return
            Dim cell As ChoiceTableCellModel = TryCast(target.DataContext, ChoiceTableCellModel)
            If cell IsNot Nothing Then
                cell.Owner.SetTabStop(cell.ColumnId)
            End If
            target.Focus()
        End Sub

        Private Function SiblingButtons() As List(Of ChoiceTableCellButton)
            Dim list As New List(Of ChoiceTableCellButton)()
            Dim strip As ItemsControl = FindAncestor(Of ItemsControl)(Me)
            If strip Is Nothing Then Return list
            GatherButtons(strip, list)
            list.Sort(Function(a, b)
                          Dim ca As ChoiceTableCellModel = TryCast(a.DataContext, ChoiceTableCellModel)
                          Dim cb As ChoiceTableCellModel = TryCast(b.DataContext, ChoiceTableCellModel)
                          Dim ia As Integer = If(ca IsNot Nothing, ca.ColumnIndex, 0)
                          Dim ib As Integer = If(cb IsNot Nothing, cb.ColumnIndex, 0)
                          Return ia.CompareTo(ib)
                      End Function)
            Return list
        End Function

        Private Shared Sub GatherButtons(node As DependencyObject, target As List(Of ChoiceTableCellButton))
            Dim count As Integer = VisualTreeHelper.GetChildrenCount(node)
            For i As Integer = 0 To count - 1
                Dim child As DependencyObject = VisualTreeHelper.GetChild(node, i)
                Dim btn As ChoiceTableCellButton = TryCast(child, ChoiceTableCellButton)
                If btn IsNot Nothing Then
                    If btn.Visibility = Visibility.Visible AndAlso btn.IsEnabled Then
                        target.Add(btn)
                    End If
                Else
                    GatherButtons(child, target)
                End If
            Next
        End Sub

        Private Shared Function FindAncestor(Of T As DependencyObject)(node As DependencyObject) As T
            Dim cur As DependencyObject = VisualTreeHelper.GetParent(node)
            While cur IsNot Nothing
                Dim hit As T = TryCast(cur, T)
                If hit IsNot Nothing Then Return hit
                cur = VisualTreeHelper.GetParent(cur)
            End While
            Return Nothing
        End Function

    End Class

    ''' <summary>Grouped multi-column choice table with sticky column headings and single-tab-stop rows.</summary>
    Friend Class ChoiceTableView
        Inherits Control

        Private _model As ChoiceTableRowModel
        Private _headerBand As FrameworkElement
        Private _headerTransform As TranslateTransform
        Private _ancestorScroll As ScrollViewer

        Shared Sub New()
            DefaultStyleKeyProperty.OverrideMetadata(GetType(ChoiceTableView),
                                                     New FrameworkPropertyMetadata(GetType(ChoiceTableView)))
            FocusableProperty.OverrideMetadata(GetType(ChoiceTableView), New FrameworkPropertyMetadata(False))
            IsTabStopProperty.OverrideMetadata(GetType(ChoiceTableView), New FrameworkPropertyMetadata(False))
        End Sub

        Public Sub New()
            AddHandler Loaded, AddressOf OnViewLoaded
            AddHandler Unloaded, AddressOf OnViewUnloaded
        End Sub

        Public Shared ReadOnly ModelProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(Model), GetType(ChoiceTableRowModel), GetType(ChoiceTableView),
                                        New FrameworkPropertyMetadata(Nothing, AddressOf OnModelChanged))

        Private Shared ReadOnly ChoiceStripWidthPropertyKey As DependencyPropertyKey =
            DependencyProperty.RegisterReadOnly(NameOf(ChoiceStripWidth), GetType(Double), GetType(ChoiceTableView),
                                                New FrameworkPropertyMetadata(216.0))

        Public Shared ReadOnly ChoiceStripWidthProperty As DependencyProperty = ChoiceStripWidthPropertyKey.DependencyProperty

        Public Property Model As ChoiceTableRowModel
            Get
                Return TryCast(GetValue(ModelProperty), ChoiceTableRowModel)
            End Get
            Set(value As ChoiceTableRowModel)
                SetValue(ModelProperty, value)
            End Set
        End Property

        Public ReadOnly Property ChoiceStripWidth As Double
            Get
                Return CDbl(GetValue(ChoiceStripWidthProperty))
            End Get
        End Property

        Friend ReadOnly Property StickyHeaderOffset As Double
            Get
                Return If(_headerTransform IsNot Nothing, _headerTransform.Y, 0.0)
            End Get
        End Property

        Public Overrides Sub OnApplyTemplate()
            MyBase.OnApplyTemplate()
            _headerBand = TryCast(GetTemplateChild("PART_HeaderBand"), FrameworkElement)
            If _headerBand IsNot Nothing Then
                _headerTransform = New TranslateTransform()
                _headerBand.RenderTransform = _headerTransform
            Else
                _headerTransform = Nothing
            End If
            UpdateStickyHeader()
        End Sub

        Protected Overrides Function MeasureOverride(constraint As Size) As Size
            UpdateChoiceStripWidth(constraint.Width)
            Return MyBase.MeasureOverride(constraint)
        End Function

        Protected Overrides Function ArrangeOverride(arrangeBounds As Size) As Size
            Dim arranged As Size = MyBase.ArrangeOverride(arrangeBounds)
            If _ancestorScroll IsNot Nothing AndAlso IsLoaded Then
                UpdateStickyHeader()
            End If
            Return arranged
        End Function

        Friend Sub EnsureChildVisibleBelowStickyHeader(child As FrameworkElement)
            If child Is Nothing OrElse _ancestorScroll Is Nothing OrElse _headerBand Is Nothing OrElse _headerTransform Is Nothing Then Return
            If _headerTransform.Y <= 0.5 Then Return
            Dim viewport As Visual = ResolveViewportVisual(_ancestorScroll)
            If viewport Is Nothing OrElse Not child.IsDescendantOf(viewport) Then Return
            Try
                Dim childTop As Double = child.TransformToAncestor(viewport).Transform(New Point(0.0, 0.0)).Y
                Dim headerHeight As Double = _headerBand.ActualHeight
                If childTop < headerHeight Then
                    Dim targetOffset As Double = Math.Max(0.0, _ancestorScroll.VerticalOffset - (headerHeight - childTop))
                    _ancestorScroll.ScrollToVerticalOffset(targetOffset)
                End If
            Catch
            End Try
        End Sub

        Private Sub UpdateChoiceStripWidth(availableWidth As Double)
            Dim m As ChoiceTableRowModel = Model
            Dim colCount As Integer = If(m IsNot Nothing AndAlso m.Columns IsNot Nothing, m.Columns.Count, 0)
            If colCount <= 0 Then
                If Math.Abs(ChoiceStripWidth - 0.0) > 0.5 Then
                    SetValue(ChoiceStripWidthPropertyKey, 0.0)
                End If
                Return
            End If

            Dim metrics As KitMetrics = If(m.Scope IsNot Nothing AndAlso m.Scope.Host IsNot Nothing,
                                           m.Scope.Host.Metrics(),
                                           KitMetrics.ForProfile(KitProfile.Ordinary, 1.0))
            Dim factor As Double = If(metrics IsNot Nothing AndAlso metrics.Factor > 0.0, metrics.Factor, 1.0)
            Dim targetMin As Double = If(metrics IsNot Nothing AndAlso metrics.TargetMin > 0.0, metrics.TargetMin, 20.0 * factor)
            Dim minCellW As Double = Math.Max(targetMin, 48.0 * factor)
            Dim gap As Double = If(metrics IsNot Nothing, metrics.Gap, 8.0 * factor)
            Dim fontSize As Double = If(metrics IsNot Nothing AndAlso metrics.Text > 0.0, metrics.Text, 12.0 * factor)

            Dim maxHeadingW As Double = 0.0
            Dim dpi As Double = 96.0
            Try
                dpi = VisualTreeHelper.GetDpi(Me).PixelsPerDip * 96.0
            Catch
            End Try
            Dim culture As CultureInfo = If(m.Scope IsNot Nothing AndAlso m.Scope.Host IsNot Nothing AndAlso m.Scope.Host.UiCulture IsNot Nothing,
                                            m.Scope.Host.UiCulture,
                                            CultureInfo.CurrentUICulture)
            Dim tf As New Typeface(FontFamily, FontStyle, FontWeights.SemiBold, FontStretch)
            Dim pixelsPerDip As Double = Math.Max(1.0, dpi / 96.0)
            For Each col As ChoiceTableColumnModel In m.Columns
                If String.IsNullOrEmpty(col.Heading) Then Continue For
                Dim ft As New FormattedText(col.Heading, culture, FlowDirection, tf, fontSize, Brushes.Transparent, pixelsPerDip)
                If ft.Width > maxHeadingW Then maxHeadingW = ft.Width
            Next

            Dim idealCellW As Double = Math.Max(minCellW, Math.Ceiling(maxHeadingW + 2.0 * gap))
            Dim availW As Double
            If Double.IsInfinity(availableWidth) OrElse availableWidth <= 0.0 Then
                Dim fallbackCaptionW As Double = If(metrics IsNot Nothing, metrics.EditorMaxWidth, 240.0 * factor)
                availW = (colCount * idealCellW) + fallbackCaptionW
            Else
                availW = availableWidth
            End If

            Dim capStripW As Double = Math.Max(colCount * minCellW, availW * 0.48)
            Dim cellW As Double = Math.Max(minCellW, Math.Min(idealCellW, Math.Floor(capStripW / colCount)))
            ' A cell is a whole number of device pixels: at 175% a fractional one rounds each column apart
            ' and neighbouring cells overlap by a pixel.
            cellW = Math.Ceiling(cellW * pixelsPerDip - 0.001) / pixelsPerDip
            Dim stripW As Double = cellW * colCount

            If Math.Abs(ChoiceStripWidth - stripW) > 0.01 Then
                SetValue(ChoiceStripWidthPropertyKey, stripW)
            End If
        End Sub

        Private Sub OnViewLoaded(sender As Object, e As RoutedEventArgs)
            AttachScrollViewer()
            UpdateStickyHeader()
        End Sub

        Private Sub OnViewUnloaded(sender As Object, e As RoutedEventArgs)
            DetachScrollViewer()
            If _headerTransform IsNot Nothing Then
                _headerTransform.Y = 0.0
            End If
        End Sub

        Private Sub AttachScrollViewer()
            Dim nextScroll As ScrollViewer = FindAncestorScrollViewer()
            If Object.ReferenceEquals(nextScroll, _ancestorScroll) Then Return
            DetachScrollViewer()
            _ancestorScroll = nextScroll
            If _ancestorScroll IsNot Nothing Then
                AddHandler _ancestorScroll.ScrollChanged, AddressOf OnAncestorScrollChanged
                AddHandler _ancestorScroll.SizeChanged, AddressOf OnAncestorSizeChanged
                AddHandler SizeChanged, AddressOf OnSelfSizeChanged
            End If
        End Sub

        Private Sub DetachScrollViewer()
            If _ancestorScroll IsNot Nothing Then
                RemoveHandler _ancestorScroll.ScrollChanged, AddressOf OnAncestorScrollChanged
                RemoveHandler _ancestorScroll.SizeChanged, AddressOf OnAncestorSizeChanged
                RemoveHandler SizeChanged, AddressOf OnSelfSizeChanged
                _ancestorScroll = Nothing
            End If
        End Sub

        Private Sub OnAncestorScrollChanged(sender As Object, e As ScrollChangedEventArgs)
            UpdateStickyHeader()
        End Sub

        Private Sub OnAncestorSizeChanged(sender As Object, e As SizeChangedEventArgs)
            UpdateStickyHeader()
        End Sub

        Private Sub OnSelfSizeChanged(sender As Object, e As SizeChangedEventArgs)
            UpdateStickyHeader()
        End Sub

        Private Sub UpdateStickyHeader()
            If _headerBand Is Nothing OrElse _headerTransform Is Nothing Then Return
            If _ancestorScroll Is Nothing OrElse Not IsLoaded Then
                If Math.Abs(_headerTransform.Y) > 0.25 Then _headerTransform.Y = 0.0
                Return
            End If
            Dim viewport As Visual = ResolveViewportVisual(_ancestorScroll)
            If viewport Is Nothing OrElse Not Me.IsDescendantOf(viewport) Then
                If Math.Abs(_headerTransform.Y) > 0.25 Then _headerTransform.Y = 0.0
                Return
            End If

            Try
                Dim topInViewport As Double = Me.TransformToAncestor(viewport).Transform(New Point(0.0, 0.0)).Y
                Dim maxOffset As Double = Math.Max(0.0, Me.ActualHeight - _headerBand.ActualHeight)
                Dim targetOffset As Double = If(topInViewport < 0.0, Math.Min(-topInViewport, maxOffset), 0.0)
                If Math.Abs(_headerTransform.Y - targetOffset) > 0.25 Then
                    _headerTransform.Y = targetOffset
                End If
            Catch
            End Try
        End Sub

        Private Function FindAncestorScrollViewer() As ScrollViewer
            Dim cur As DependencyObject = VisualTreeHelper.GetParent(Me)
            While cur IsNot Nothing
                Dim sv As ScrollViewer = TryCast(cur, ScrollViewer)
                If sv IsNot Nothing Then Return sv
                cur = VisualTreeHelper.GetParent(cur)
            End While
            Return Nothing
        End Function

        Private Shared Function ResolveViewportVisual(sv As ScrollViewer) As Visual
            If sv Is Nothing Then Return Nothing
            If sv.Template IsNot Nothing Then
                Dim presenter As Visual = TryCast(sv.Template.FindName("PART_ScrollContentPresenter", sv), Visual)
                If presenter IsNot Nothing Then Return presenter
            End If
            Return sv
        End Function

        Private Shared Sub OnModelChanged(d As DependencyObject, e As DependencyPropertyChangedEventArgs)
            Dim view As ChoiceTableView = TryCast(d, ChoiceTableView)
            If view Is Nothing Then Return
            If view._model IsNot Nothing Then
                RemoveHandler view._model.Columns.CollectionChanged, AddressOf view.OnColumnsChanged
            End If
            view._model = TryCast(e.NewValue, ChoiceTableRowModel)
            view.DataContext = view._model
            If view._model IsNot Nothing Then
                AddHandler view._model.Columns.CollectionChanged, AddressOf view.OnColumnsChanged
            End If
            view.InvalidateMeasure()
        End Sub

        Private Sub OnColumnsChanged(sender As Object, e As NotifyCollectionChangedEventArgs)
            InvalidateMeasure()
        End Sub

    End Class

End Namespace
