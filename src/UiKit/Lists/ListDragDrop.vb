Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Controls.Primitives
Imports System.Windows.Documents
Imports System.Windows.Input
Imports System.Windows.Media
Imports System.Windows.Threading
Imports Fms.UiKit.Controls
Imports Fms.UiKit.Host
Imports Fms.UiKit.Model

Namespace Lists

    ''' <summary>The drag hooks of a KitList (specification 04, slice 04-M rule 6; KIT_API.md 4.7.8). Off unless the
    ''' spec declares both DragOut and DropOn. A drag of the selected rows hands DragOut's data object to DoDragDrop; a
    ''' drop on a row asks DropOn, draws the offer's caption at the pointer and runs an accepted offer through the
    ''' list's CommandRunner, under the busy and failure rules of every command.</summary>
    Friend NotInheritable Class ListDragDrop

        ''' <summary>The command id an accepted drop runs under: one drop of a list runs at a time.</summary>
        Friend Const DropCommandId As String = "list-drop"

        Private Const ModifierStates As DragDropKeyStates =
            DragDropKeyStates.ShiftKey Or DragDropKeyStates.ControlKey Or DragDropKeyStates.AltKey

        Private ReadOnly _list As KitList
        Private ReadOnly _listBox As KitListBox

        ' The armed press: a drag starts once the pointer passes the system drag distance.
        Private _pressKey As String
        Private _pressPoint As Point
        Private _pressKeys As IReadOnlyList(Of String)
        Private _narrowOnReleaseKey As String

        ' The rows of a drag that started here, while it runs: a drop on one of them is refused.
        Private _draggedKeys As HashSet(Of String)

        ' The last offer, asked again only when the row, the data object or the modifier keys change.
        Private _offer As DropOffer
        Private _offerKey As String
        Private _offerData As System.Windows.IDataObject
        Private _offerStates As DragDropKeyStates

        Private _caption As CaptionAdorner
        Private _captionLayer As AdornerLayer

        Friend Sub New(list As KitList, listBox As KitListBox)
            If list Is Nothing Then Throw New ArgumentNullException(NameOf(list))
            If listBox Is Nothing Then Throw New ArgumentNullException(NameOf(listBox))
            _list = list
            _listBox = listBox
            IsOn = list.Source.HasDragDrop
            If Not IsOn Then Return

            _listBox.AllowDrop = True
            AddHandler _listBox.PreviewMouseLeftButtonDown, AddressOf OnPreviewMouseLeftButtonDown
            _listBox.AddHandler(UIElement.MouseLeftButtonDownEvent,
                                New MouseButtonEventHandler(AddressOf OnMouseLeftButtonDownAfterSelection), True)
            AddHandler _listBox.PreviewMouseMove, AddressOf OnPreviewMouseMove
            AddHandler _listBox.PreviewMouseLeftButtonUp, AddressOf OnPreviewMouseLeftButtonUp
            AddHandler _listBox.DragEnter, AddressOf OnDragOver
            AddHandler _listBox.DragOver, AddressOf OnDragOver
            AddHandler _listBox.DragLeave, AddressOf OnDragLeave
            AddHandler _listBox.Drop, AddressOf OnDrop
        End Sub

        ''' <summary>True when the spec declares both DragOut and DropOn.</summary>
        Friend ReadOnly Property IsOn As Boolean

        ''' <summary>The call that runs a drag. A fact replaces it, because DoDragDrop is a modal loop.</summary>
        Friend Property DoDragDropHook As Func(Of DependencyObject, System.Windows.IDataObject, DragDropEffects, DragDropEffects) =
            Function(source, data, allowed) System.Windows.DragDrop.DoDragDrop(source, data, allowed)

        ''' <summary>The caption drawn at the pointer; Nothing when none is drawn.</summary>
        Friend ReadOnly Property CaptionText As String
            Get
                Return _caption?.Text
            End Get
        End Property

        ''' <summary>Where the caption is drawn, in the list's coordinates; Rect.Empty when none is drawn.</summary>
        Friend ReadOnly Property CaptionBounds As Rect
            Get
                Return If(_caption Is Nothing, Rect.Empty, _caption.ChromeBounds)
            End Get
        End Property

        ''' <summary>The rows a drag from the pressed row carries: the rows a command acts on (the marked rows under
        ''' MarkMode, else the selection) when they hold the pressed row, else the pressed row alone.</summary>
        Friend Function DragKeysFor(pressedKey As String) As IReadOnlyList(Of String)
            If pressedKey Is Nothing Then Return Array.Empty(Of String)()
            Dim commandKeys = _list.Context().SelectedKeys
            If commandKeys.Contains(pressedKey) Then Return commandKeys
            Return New String() {pressedKey}
        End Function

        ''' <summary>Arms a drag from the pressed row. True when the press keeps a selection of several rows that holds
        ''' the row, as Windows Explorer does: the drag then carries all of them, and a release without a drag narrows
        ''' the selection to the row.</summary>
        Friend Function Press(key As String, modifiers As ModifierKeys, at As Point) As Boolean
            Disarm()
            If Not IsOn OrElse key Is Nothing Then Return False
            _pressKey = key
            _pressPoint = at
            Dim selection = _list.SelectionInternal
            If modifiers <> ModifierKeys.None OrElse selection.Keys.Count < 2 OrElse Not selection.IsSelected(key) Then Return False
            _narrowOnReleaseKey = key
            selection.SetCursorOnly(key)
            Return True
        End Function

        ''' <summary>The release of a press that started no drag.</summary>
        Friend Sub Release()
            Dim narrowKey = _narrowOnReleaseKey
            Disarm()
            If narrowKey IsNot Nothing Then _list.SelectionInternal.SelectSingle(narrowKey)
        End Sub

        ''' <summary>Hands DragOut's data object for the rows of keys, in list order, to DoDragDrop. The kit acts on no
        ''' result: what a target does with the data is the target's.</summary>
        Friend Function StartDrag(keys As IReadOnlyList(Of String)) As DragDropEffects
            If Not IsOn OrElse keys Is Nothing OrElse keys.Count = 0 Then Return DragDropEffects.None
            Dim wanted As New HashSet(Of String)(keys, StringComparer.Ordinal)
            Dim rows As New List(Of KitRow)(wanted.Count)
            For Each row As KitRow In _list.Core.Rows
                If Not row.IsGroup AndAlso wanted.Contains(row.Key) Then rows.Add(row)
            Next
            If rows.Count = 0 Then Return DragDropEffects.None

            Dim data As System.Windows.IDataObject
            Try
                data = _list.Source.DragDataOf(rows)
            Catch ex As Exception
                System.Diagnostics.Trace.TraceError("List {0}, DragOut: {1}: {2}", _list.Spec.Id, ex.GetType().Name, ex.Message)
                Return DragDropEffects.None
            End Try
            If data Is Nothing Then Return DragDropEffects.None

            _draggedKeys = New HashSet(Of String)(rows.Select(Function(row) row.Key), StringComparer.Ordinal)
            Try
                Return DoDragDropHook.Invoke(_listBox, data, DragDropEffects.Copy Or DragDropEffects.Move)
            Catch ex As Exception
                System.Diagnostics.Trace.TraceError("List {0}, drag: {1}: {2}", _list.Spec.Id, ex.GetType().Name, ex.Message)
                Return DragDropEffects.None
            Finally
                _draggedKeys = Nothing
                EndFeedback()
            End Try
        End Function

        ''' <summary>The effect of a drag over row, with the offer's caption drawn at the pointer, or no caption.</summary>
        Friend Function Feedback(row As KitRow, data As System.Windows.IDataObject, keyStates As DragDropKeyStates,
                                 allowed As DragDropEffects, at As Point) As DragDropEffects
            Dim offer = OfferFor(row, data, keyStates)
            Dim effect = EffectOf(offer, allowed)
            If effect = DragDropEffects.None Then
                HideCaption()
            Else
                ShowCaption(offer.Caption, at)
            End If
            Return effect
        End Function

        ''' <summary>DropOn's offer for row. Refused over no row, over a group row and over a row of a drag that started
        ''' here; a DropOn that throws refuses. Asked again only when the row, the data object or the modifier keys
        ''' change, so a DropOn that reads the modifiers is asked again when they change.</summary>
        Friend Function OfferFor(row As KitRow, data As System.Windows.IDataObject, keyStates As DragDropKeyStates) As DropOffer
            If Not IsOn OrElse row Is Nothing OrElse row.IsGroup OrElse data Is Nothing Then Return DropOffer.Refuse
            If _draggedKeys IsNot Nothing AndAlso _draggedKeys.Contains(row.Key) Then Return DropOffer.Refuse
            Dim states = keyStates And ModifierStates
            If _offer IsNot Nothing AndAlso String.Equals(_offerKey, row.Key, StringComparison.Ordinal) AndAlso
               Object.ReferenceEquals(_offerData, data) AndAlso _offerStates = states Then
                Return _offer
            End If

            Dim offer As DropOffer
            Try
                offer = _list.Source.DropOfferOn(row, data)
            Catch ex As Exception
                System.Diagnostics.Trace.TraceError("List {0}, DropOn: {1}: {2}", _list.Spec.Id, ex.GetType().Name, ex.Message)
                offer = DropOffer.Refuse
            End Try
            _offer = offer
            _offerKey = row.Key
            _offerData = data
            _offerStates = states
            Return offer
        End Function

        ''' <summary>Copy for an accepted offer when the source allows it, else None. Never Move: a source told Move may
        ''' delete its originals (the shell's unoptimized move) while the offer's command still runs.</summary>
        Friend Shared Function EffectOf(offer As DropOffer, allowed As DragDropEffects) As DragDropEffects
            If offer Is Nothing OrElse offer.Run Is Nothing Then Return DragDropEffects.None
            Return If((allowed And DragDropEffects.Copy) = DragDropEffects.Copy, DragDropEffects.Copy, DragDropEffects.None)
        End Function

        ''' <summary>A drop on row: the effect the source gets, and an accepted offer queued to run once the drop has
        ''' returned - the source waits inside DoDragDrop until then.</summary>
        Friend Function AcceptDrop(row As KitRow, data As System.Windows.IDataObject, keyStates As DragDropKeyStates,
                                   allowed As DragDropEffects) As DragDropEffects
            Dim offer = OfferFor(row, data, keyStates)
            Dim effect = EffectOf(offer, allowed)
            EndFeedback()
            If effect = DragDropEffects.None Then Return effect
            Dim key = row.Key
            Dim source = row.Source
            _listBox.Dispatcher.BeginInvoke(DispatcherPriority.Normal, New Action(Sub() RunQueued(offer, key, source)))
            Return effect
        End Function

        ''' <summary>Runs an accepted offer as a command of the list, through its CommandRunner.</summary>
        Friend Function RunOfferAsync(offer As DropOffer, rowKey As String, rowSource As Object) As Task
            If offer Is Nothing OrElse offer.Run Is Nothing Then Return Task.CompletedTask
            Dim run = offer.Run
            Dim command As New KitCommand(DropCommandId, offer.Caption, Function(context) run.Invoke())
            Return _list.Runner.RunAsync(command, New CommandContext(New String() {rowKey}, New Object() {rowSource}, Nothing))
        End Function

        Private Async Sub RunQueued(offer As DropOffer, rowKey As String, rowSource As Object)
            Try
                Await RunOfferAsync(offer, rowKey, rowSource)
            Catch ex As Exception
                System.Diagnostics.Trace.TraceError("List {0}, drop: {1}: {2}", _list.Spec.Id, ex.GetType().Name, ex.Message)
            End Try
        End Sub

        Private Sub OnPreviewMouseLeftButtonDown(sender As Object, e As MouseButtonEventArgs)
            Disarm()
            If _list.CellEditor.IsEditing Then Return
            Dim source = TryCast(e.OriginalSource, DependencyObject)
            Dim item = FindItem(source)
            Dim row = TryCast(item?.DataContext, KitRow)
            If row Is Nothing OrElse row.IsGroup OrElse IsInsideControlPart(source, item) Then Return
            If Press(row.Key, Keyboard.Modifiers, e.GetPosition(_listBox)) Then
                item.Focus()
                e.Handled = True
            End If
        End Sub

        ' After the row took the press: the rows the drag would carry, before a move can widen the selection.
        Private Sub OnMouseLeftButtonDownAfterSelection(sender As Object, e As MouseButtonEventArgs)
            If _pressKey IsNot Nothing Then _pressKeys = DragKeysFor(_pressKey)
        End Sub

        Private Sub OnPreviewMouseMove(sender As Object, e As MouseEventArgs)
            If _pressKey Is Nothing Then Return
            If e.LeftButton <> MouseButtonState.Pressed Then
                Disarm()
                Return
            End If
            Dim current = e.GetPosition(_listBox)
            If Math.Abs(current.X - _pressPoint.X) < SystemParameters.MinimumHorizontalDragDistance AndAlso
               Math.Abs(current.Y - _pressPoint.Y) < SystemParameters.MinimumVerticalDragDistance Then Return
            Dim keys = If(_pressKeys, DragKeysFor(_pressKey))
            Disarm()
            e.Handled = True
            StartDrag(keys)
        End Sub

        Private Sub OnPreviewMouseLeftButtonUp(sender As Object, e As MouseButtonEventArgs)
            If _pressKey IsNot Nothing Then Release()
        End Sub

        Private Sub OnDragOver(sender As Object, e As DragEventArgs)
            e.Effects = Feedback(RowFromVisual(TryCast(e.OriginalSource, DependencyObject)), e.Data, e.KeyStates,
                                 e.AllowedEffects, e.GetPosition(_listBox))
            e.Handled = True
        End Sub

        ' DragLeave also bubbles up when the pointer moves from one row to the next; the DragOver that follows draws
        ' the caption again. The offer is forgotten only when the pointer is outside the list.
        Private Sub OnDragLeave(sender As Object, e As DragEventArgs)
            HideCaption()
            Dim at = e.GetPosition(_listBox)
            If at.X < 0 OrElse at.Y < 0 OrElse at.X >= _listBox.ActualWidth OrElse at.Y >= _listBox.ActualHeight Then
                ForgetOffer()
            End If
        End Sub

        Private Sub OnDrop(sender As Object, e As DragEventArgs)
            e.Effects = AcceptDrop(RowFromVisual(TryCast(e.OriginalSource, DependencyObject)), e.Data, e.KeyStates,
                                   e.AllowedEffects)
            e.Handled = True
        End Sub

        Private Sub Disarm()
            _pressKey = Nothing
            _pressKeys = Nothing
            _narrowOnReleaseKey = Nothing
        End Sub

        Private Sub EndFeedback()
            HideCaption()
            ForgetOffer()
        End Sub

        Private Sub ForgetOffer()
            _offer = Nothing
            _offerKey = Nothing
            _offerData = Nothing
            _offerStates = DragDropKeyStates.None
        End Sub

        Private Sub ShowCaption(text As String, at As Point)
            If _caption Is Nothing Then
                _captionLayer = AdornerLayer.GetAdornerLayer(_listBox)
                If _captionLayer Is Nothing Then Return
                _caption = New CaptionAdorner(_listBox, If(_list.Host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0)))
                _captionLayer.Add(_caption)
            End If
            _caption.Show(text, at)
        End Sub

        Private Sub HideCaption()
            If _caption Is Nothing Then Return
            _captionLayer?.Remove(_caption)
            _caption = Nothing
            _captionLayer = Nothing
        End Sub

        Private Shared Function FindItem(node As DependencyObject) As KitListBoxItem
            Dim cur = node
            While cur IsNot Nothing
                Dim item = TryCast(cur, KitListBoxItem)
                If item IsNot Nothing Then Return item
                If TypeOf cur Is KitListBox Then Return Nothing
                cur = ParentOf(cur)
            End While
            Return Nothing
        End Function

        Private Shared Function RowFromVisual(node As DependencyObject) As KitRow
            Return TryCast(FindItem(node)?.DataContext, KitRow)
        End Function

        ''' <summary>A press on a part that owns the mouse - a check box, the group expander, a cell editor, a scroll
        ''' bar - arms no drag.</summary>
        Private Shared Function IsInsideControlPart(node As DependencyObject, item As KitListBoxItem) As Boolean
            Dim cur = node
            While cur IsNot Nothing AndAlso Not Object.ReferenceEquals(cur, item)
                If TypeOf cur Is ButtonBase OrElse TypeOf cur Is TextBoxBase OrElse TypeOf cur Is ComboBox OrElse
                   TypeOf cur Is ScrollBar OrElse TypeOf cur Is Thumb Then Return True
                cur = ParentOf(cur)
            End While
            Return False
        End Function

        Private Shared Function ParentOf(node As DependencyObject) As DependencyObject
            Return If(TypeOf node Is Visual, VisualTreeHelper.GetParent(node), LogicalTreeHelper.GetParent(node))
        End Function

        ''' <summary>The offer's caption, a label in the tooltip's place beside the pointer.</summary>
        Private NotInheritable Class CaptionAdorner
            Inherits Adorner

            Private ReadOnly _chrome As Border
            Private ReadOnly _label As TextBlock
            Private _at As Point

            Friend Sub New(adornedElement As UIElement, m As KitMetrics)
                MyBase.New(adornedElement)
                IsHitTestVisible = False
                _label = New TextBlock With {
                    .FontSize = m.Text,
                    .TextTrimming = TextTrimming.CharacterEllipsis
                }
                _label.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextPrimary")
                _chrome = New Border With {
                    .Child = _label,
                    .BorderThickness = New Thickness(m.Border),
                    .CornerRadius = New CornerRadius(m.Radius),
                    .Padding = New Thickness(m.ButtonPadX, m.Gap / 2.0, m.ButtonPadX, m.Gap / 2.0),
                    .MaxWidth = m.TipMaxWidth
                }
                _chrome.SetResourceReference(Border.BackgroundProperty, "Theme.SurfaceRaised")
                _chrome.SetResourceReference(Border.BorderBrushProperty, "Theme.Border")
                AddVisualChild(_chrome)
            End Sub

            Friend ReadOnly Property Text As String
                Get
                    Return _label.Text
                End Get
            End Property

            Friend ReadOnly Property ChromeBounds As Rect
                Get
                    Return New Rect(New Point(VisualTreeHelper.GetOffset(_chrome).X, VisualTreeHelper.GetOffset(_chrome).Y),
                                    _chrome.RenderSize)
                End Get
            End Property

            Friend Sub Show(text As String, at As Point)
                If Not String.Equals(_label.Text, text, StringComparison.Ordinal) Then
                    _label.Text = text
                    InvalidateMeasure()
                End If
                _at = at
                InvalidateArrange()
            End Sub

            Protected Overrides ReadOnly Property VisualChildrenCount As Integer
                Get
                    Return 1
                End Get
            End Property

            Protected Overrides Function GetVisualChild(index As Integer) As Visual
                If index <> 0 Then Throw New ArgumentOutOfRangeException(NameOf(index))
                Return _chrome
            End Function

            Protected Overrides Function MeasureOverride(constraint As Size) As Size
                Dim area = AdornedElement.RenderSize
                _chrome.Measure(New Size(Math.Max(0.0, area.Width), Double.PositiveInfinity))
                Return area
            End Function

            ' Below and after the pointer, by half a cursor; on the other side of it where the list ends.
            Protected Overrides Function ArrangeOverride(finalSize As Size) As Size
                Dim size = _chrome.DesiredSize
                Dim area = AdornedElement.RenderSize
                Dim x = _at.X + SystemParameters.CursorWidth / 2.0
                Dim y = _at.Y + SystemParameters.CursorHeight / 2.0
                If x + size.Width > area.Width Then x = _at.X - size.Width
                If y + size.Height > area.Height Then y = _at.Y - size.Height
                _chrome.Arrange(New Rect(New Point(Math.Max(0.0, x), Math.Max(0.0, y)), size))
                Return finalSize
            End Function
        End Class

    End Class

End Namespace
