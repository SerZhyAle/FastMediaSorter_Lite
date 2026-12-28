Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Controls.Primitives
Imports System.Windows.Input
Imports System.Windows.Media
Imports Sza.UiKit.Model

Namespace Rows

    Friend Interface IEditCommit
        Sub CommitEdit()      ' Enter, focus loss, thumb release
        Sub CancelEdit()      ' Esc: the editor returns to the stored (or pending) value
    End Interface

    Friend Enum CommitTrigger
        None = 0
        EnterAndFocusLoss = 1     ' text box, number box, path box, password box
        ThumbRelease = 2          ' slider: drag end, key-up, track click, wheel, programmatic value change, focus loss
    End Enum

    Friend NotInheritable Class EditorHooks

        Private Sub New()
        End Sub

        Public Shared ReadOnly CommitOnProperty As DependencyProperty =
            DependencyProperty.RegisterAttached("CommitOn", GetType(CommitTrigger), GetType(EditorHooks),
                                                New PropertyMetadata(CommitTrigger.None, AddressOf OnCommitOnChanged))

        Public Shared ReadOnly LtrValueProperty As DependencyProperty =
            DependencyProperty.RegisterAttached("LtrValue", GetType(Boolean), GetType(EditorHooks),
                                                New PropertyMetadata(False, AddressOf OnLtrValueChanged))

        Public Shared ReadOnly MonospaceProperty As DependencyProperty =
            DependencyProperty.RegisterAttached("Monospace", GetType(Boolean), GetType(EditorHooks),
                                                New PropertyMetadata(False, AddressOf OnMonospaceChanged))

        Public Shared ReadOnly PlaceholderProperty As DependencyProperty =
            DependencyProperty.RegisterAttached("Placeholder", GetType(String), GetType(EditorHooks),
                                                New PropertyMetadata(Nothing))

        Public Shared ReadOnly GuardDisabledChoicesProperty As DependencyProperty =
            DependencyProperty.RegisterAttached("GuardDisabledChoices", GetType(Boolean), GetType(EditorHooks),
                                                New PropertyMetadata(False, AddressOf OnGuardDisabledChoicesChanged))

        Private Shared ReadOnly RevertingChoiceProperty As DependencyProperty =
            DependencyProperty.RegisterAttached("RevertingChoice", GetType(Boolean), GetType(EditorHooks),
                                                New PropertyMetadata(False))

        Private Shared ReadOnly SliderDraggingProperty As DependencyProperty =
            DependencyProperty.RegisterAttached("SliderDragging", GetType(Boolean), GetType(EditorHooks),
                                                New PropertyMetadata(False))

        Private Shared ReadOnly SliderKeyHeldProperty As DependencyProperty =
            DependencyProperty.RegisterAttached("SliderKeyHeld", GetType(Boolean), GetType(EditorHooks),
                                                New PropertyMetadata(False))

        Private Shared ReadOnly SliderPendingTrackCommitProperty As DependencyProperty =
            DependencyProperty.RegisterAttached("SliderPendingTrackCommit", GetType(Boolean), GetType(EditorHooks),
                                                New PropertyMetadata(False))

        Public Shared Function GetCommitOn(element As DependencyObject) As CommitTrigger
            Return CType(element.GetValue(CommitOnProperty), CommitTrigger)
        End Function

        Public Shared Sub SetCommitOn(element As DependencyObject, value As CommitTrigger)
            element.SetValue(CommitOnProperty, value)
        End Sub

        Public Shared Function GetLtrValue(element As DependencyObject) As Boolean
            Return CBool(element.GetValue(LtrValueProperty))
        End Function

        Public Shared Sub SetLtrValue(element As DependencyObject, value As Boolean)
            element.SetValue(LtrValueProperty, value)
        End Sub

        Public Shared Function GetMonospace(element As DependencyObject) As Boolean
            Return CBool(element.GetValue(MonospaceProperty))
        End Function

        Public Shared Sub SetMonospace(element As DependencyObject, value As Boolean)
            element.SetValue(MonospaceProperty, value)
        End Sub

        Public Shared Function GetPlaceholder(element As DependencyObject) As String
            Return TryCast(element.GetValue(PlaceholderProperty), String)
        End Function

        Public Shared Sub SetPlaceholder(element As DependencyObject, value As String)
            element.SetValue(PlaceholderProperty, value)
        End Sub

        Public Shared Function GetGuardDisabledChoices(element As DependencyObject) As Boolean
            Return CBool(element.GetValue(GuardDisabledChoicesProperty))
        End Function

        Public Shared Sub SetGuardDisabledChoices(element As DependencyObject, value As Boolean)
            element.SetValue(GuardDisabledChoicesProperty, value)
        End Sub

        ''' <summary>Discards cached WPF TextBoxView line metrics for <paramref name="tb"/> without altering
        ''' its effective TextFormattingMode value source. WPF TextBox does not override OnDpiChanged, so
        ''' Display-mode wrapping can retain stale line metrics across a DPI change and fail an internal
        ''' invariant in TextBoxView.ArrangeVisuals.</summary>
        Friend Shared Sub ResetTextBoxMetrics(tb As TextBox)
            If tb Is Nothing Then Return
            Dim current As TextFormattingMode = TextOptions.GetTextFormattingMode(tb)
            Dim alternate As TextFormattingMode = If(current = TextFormattingMode.Display,
                                                     TextFormattingMode.Ideal,
                                                     TextFormattingMode.Display)
            tb.SetCurrentValue(TextOptions.TextFormattingModeProperty, alternate)
            tb.SetCurrentValue(TextOptions.TextFormattingModeProperty, current)
            tb.InvalidateProperty(TextOptions.TextFormattingModeProperty)
        End Sub

        ''' <summary>Discards cached WPF TextBoxView line metrics for every TextBox in the visual tree rooted
        ''' at <paramref name="root"/>.</summary>
        Friend Shared Sub ResetTextBoxLineMetrics(root As DependencyObject)
            If root Is Nothing OrElse Not TypeOf root Is Visual Then Return
            Dim tb As TextBox = TryCast(root, TextBox)
            If tb IsNot Nothing Then
                ResetTextBoxMetrics(tb)
            End If
            Dim count As Integer = VisualTreeHelper.GetChildrenCount(root)
            For i As Integer = 0 To count - 1
                ResetTextBoxLineMetrics(VisualTreeHelper.GetChild(root, i))
            Next
        End Sub

        Private Shared Sub OnLtrValueChanged(d As DependencyObject, e As DependencyPropertyChangedEventArgs)
            Dim fe As FrameworkElement = TryCast(d, FrameworkElement)
            If fe Is Nothing Then Return
            If CBool(e.NewValue) Then
                fe.FlowDirection = FlowDirection.LeftToRight
            Else
                fe.ClearValue(FrameworkElement.FlowDirectionProperty)
            End If
        End Sub

        Private Shared Sub OnMonospaceChanged(d As DependencyObject, e As DependencyPropertyChangedEventArgs)
            Dim ctrl As Control = TryCast(d, Control)
            If ctrl Is Nothing Then Return
            If CBool(e.NewValue) Then
                ctrl.FontFamily = New FontFamily("Consolas")
            Else
                ctrl.ClearValue(Control.FontFamilyProperty)
            End If
        End Sub

        Private Shared Sub OnCommitOnChanged(d As DependencyObject, e As DependencyPropertyChangedEventArgs)
            Dim fe As FrameworkElement = TryCast(d, FrameworkElement)
            If fe Is Nothing Then Return

            Dim oldMode As CommitTrigger = CType(e.OldValue, CommitTrigger)
            Dim newMode As CommitTrigger = CType(e.NewValue, CommitTrigger)
            If oldMode = newMode Then Return

            Detach(fe, oldMode)
            Attach(fe, newMode)
        End Sub

        Private Shared Sub Detach(fe As FrameworkElement, mode As CommitTrigger)
            Select Case mode
                Case CommitTrigger.EnterAndFocusLoss
                    Dim nb As NumberBox = TryCast(fe, NumberBox)
                    If nb IsNot Nothing Then
                        RemoveHandler nb.Committed, AddressOf OnNumberCommitted
                        RemoveHandler nb.Cancelled, AddressOf OnNumberCancelled
                        RemoveHandler nb.LostKeyboardFocus, AddressOf OnElementLostKeyboardFocus
                        Return
                    End If
                    Dim pb As PasswordBox = TryCast(fe, PasswordBox)
                    If pb IsNot Nothing Then
                        RemoveHandler pb.PreviewKeyDown, AddressOf OnPasswordKeyDown
                        RemoveHandler pb.LostKeyboardFocus, AddressOf OnPasswordLostFocus
                        RemoveHandler pb.PasswordChanged, AddressOf OnPasswordChanged
                        Return
                    End If
                    RemoveHandler fe.PreviewKeyDown, AddressOf OnTextBoxKeyDown
                    RemoveHandler fe.LostKeyboardFocus, AddressOf OnElementLostKeyboardFocus
                Case CommitTrigger.ThumbRelease
                    fe.RemoveHandler(Thumb.DragStartedEvent, New DragStartedEventHandler(AddressOf OnSliderDragStarted))
                    fe.RemoveHandler(Thumb.DragCompletedEvent, New DragCompletedEventHandler(AddressOf OnSliderDragCompleted))
                    fe.RemoveHandler(RangeBase.ValueChangedEvent, New RoutedPropertyChangedEventHandler(Of Double)(AddressOf OnSliderValueChanged))
                    fe.RemoveHandler(UIElement.MouseWheelEvent, New MouseWheelEventHandler(AddressOf OnSliderMouseWheel))
                    fe.RemoveHandler(UIElement.PreviewMouseLeftButtonUpEvent, New MouseButtonEventHandler(AddressOf OnSliderPreviewMouseLeftButtonUp))
                    fe.RemoveHandler(UIElement.LostMouseCaptureEvent, New MouseEventHandler(AddressOf OnSliderLostMouseCapture))
                    RemoveHandler fe.PreviewKeyUp, AddressOf OnSliderKeyUp
                    RemoveHandler fe.PreviewKeyDown, AddressOf OnSliderKeyDown
                    RemoveHandler fe.LostKeyboardFocus, AddressOf OnSliderLostKeyboardFocus
                    RemoveHandler fe.Unloaded, AddressOf OnSliderUnloaded
                    ResetSliderTransientState(fe)
            End Select
        End Sub

        Private Shared Sub Attach(fe As FrameworkElement, mode As CommitTrigger)
            Select Case mode
                Case CommitTrigger.EnterAndFocusLoss
                    Dim nb As NumberBox = TryCast(fe, NumberBox)
                    If nb IsNot Nothing Then
                        AddHandler nb.Committed, AddressOf OnNumberCommitted
                        AddHandler nb.Cancelled, AddressOf OnNumberCancelled
                        AddHandler nb.LostKeyboardFocus, AddressOf OnElementLostKeyboardFocus
                        Return
                    End If
                    Dim pb As PasswordBox = TryCast(fe, PasswordBox)
                    If pb IsNot Nothing Then
                        AddHandler pb.PreviewKeyDown, AddressOf OnPasswordKeyDown
                        AddHandler pb.LostKeyboardFocus, AddressOf OnPasswordLostFocus
                        AddHandler pb.PasswordChanged, AddressOf OnPasswordChanged
                        Return
                    End If
                    AddHandler fe.PreviewKeyDown, AddressOf OnTextBoxKeyDown
                    AddHandler fe.LostKeyboardFocus, AddressOf OnElementLostKeyboardFocus
                Case CommitTrigger.ThumbRelease
                    fe.AddHandler(Thumb.DragStartedEvent, New DragStartedEventHandler(AddressOf OnSliderDragStarted), True)
                    fe.AddHandler(Thumb.DragCompletedEvent, New DragCompletedEventHandler(AddressOf OnSliderDragCompleted), True)
                    fe.AddHandler(RangeBase.ValueChangedEvent, New RoutedPropertyChangedEventHandler(Of Double)(AddressOf OnSliderValueChanged))
                    fe.AddHandler(UIElement.MouseWheelEvent, New MouseWheelEventHandler(AddressOf OnSliderMouseWheel), True)
                    fe.AddHandler(UIElement.PreviewMouseLeftButtonUpEvent, New MouseButtonEventHandler(AddressOf OnSliderPreviewMouseLeftButtonUp), True)
                    fe.AddHandler(UIElement.LostMouseCaptureEvent, New MouseEventHandler(AddressOf OnSliderLostMouseCapture), True)
                    AddHandler fe.PreviewKeyUp, AddressOf OnSliderKeyUp
                    AddHandler fe.PreviewKeyDown, AddressOf OnSliderKeyDown
                    AddHandler fe.LostKeyboardFocus, AddressOf OnSliderLostKeyboardFocus
                    AddHandler fe.Unloaded, AddressOf OnSliderUnloaded
            End Select
        End Sub

        Private Shared Sub OnTextBoxKeyDown(sender As Object, e As KeyEventArgs)
            Dim fe As FrameworkElement = TryCast(sender, FrameworkElement)
            If fe Is Nothing Then Return
            Dim target As IEditCommit = TryCast(fe.DataContext, IEditCommit)
            If target Is Nothing Then Return

            Dim tb As TextBox = TryCast(fe, TextBox)
            Dim isMultiLine As Boolean = tb IsNot Nothing AndAlso tb.AcceptsReturn

            If e.Key = Key.Enter Then
                If Not isMultiLine OrElse (Keyboard.Modifiers And ModifierKeys.Control) = ModifierKeys.Control Then
                    target.CommitEdit()
                    e.Handled = True
                End If
            ElseIf e.Key = Key.Escape Then
                Dim row As RowModel = TryCast(fe.DataContext, RowModel)
                Dim wasEditing As Boolean = row Is Nothing OrElse row.IsEditing OrElse row.IsRefused
                If wasEditing Then
                    target.CancelEdit()
                    e.Handled = True
                End If
            End If
        End Sub

        Private Shared Sub OnElementLostKeyboardFocus(sender As Object, e As KeyboardFocusChangedEventArgs)
            Dim fe As FrameworkElement = TryCast(sender, FrameworkElement)
            If fe Is Nothing Then Return
            ' Ignore internal focus moves inside composite controls (e.g. NumberBox PART_Text -> PART_Up)
            If e.NewFocus IsNot Nothing Then
                Dim dep As DependencyObject = TryCast(e.NewFocus, DependencyObject)
                If dep IsNot Nothing AndAlso IsDescendantOf(dep, fe) Then Return
            End If

            Dim target As IEditCommit = TryCast(fe.DataContext, IEditCommit)
            If target Is Nothing Then Return
            target.CommitEdit()

            Dim row As RowModel = TryCast(fe.DataContext, RowModel)
            If row IsNot Nothing AndAlso Not IsDraftRow(row) AndAlso (row.IsEditing OrElse row.IsRefused) Then
                target.CancelEdit()
            End If
        End Sub

        Private Shared Sub OnNumberCommitted(sender As Object, e As EventArgs)
            Dim fe As FrameworkElement = TryCast(sender, FrameworkElement)
            Dim target As IEditCommit = If(fe IsNot Nothing, TryCast(fe.DataContext, IEditCommit), Nothing)
            If target IsNot Nothing Then target.CommitEdit()
        End Sub

        Private Shared Sub OnNumberCancelled(sender As Object, e As EventArgs)
            Dim fe As FrameworkElement = TryCast(sender, FrameworkElement)
            Dim target As IEditCommit = If(fe IsNot Nothing, TryCast(fe.DataContext, IEditCommit), Nothing)
            If target IsNot Nothing Then target.CancelEdit()
        End Sub

        Private Shared Sub OnPasswordChanged(sender As Object, e As RoutedEventArgs)
            Dim pb As PasswordBox = TryCast(sender, PasswordBox)
            Dim row As SecretRowModel = If(pb IsNot Nothing, TryCast(pb.DataContext, SecretRowModel), Nothing)
            If row IsNot Nothing Then
                Using password = pb.SecurePassword
                    row.IsEditing = password.Length > 0
                End Using
            End If
        End Sub

        Private Shared Sub OnPasswordKeyDown(sender As Object, e As KeyEventArgs)
            Dim pb As PasswordBox = TryCast(sender, PasswordBox)
            Dim row As SecretRowModel = If(pb IsNot Nothing, TryCast(pb.DataContext, SecretRowModel), Nothing)
            If row Is Nothing Then Return

            If e.Key = Key.Enter Then
                row.CommitSecret(pb)
                e.Handled = True
            ElseIf e.Key = Key.Escape AndAlso (row.IsEditing OrElse row.IsRefused) Then
                pb.Clear()
                row.ClearRefusal()
                row.IsEditing = False
                e.Handled = True
            End If
        End Sub

        Private Shared Sub OnPasswordLostFocus(sender As Object, e As KeyboardFocusChangedEventArgs)
            Dim pb As PasswordBox = TryCast(sender, PasswordBox)
            Dim row As SecretRowModel = If(pb IsNot Nothing, TryCast(pb.DataContext, SecretRowModel), Nothing)
            If row Is Nothing Then Return
            row.CommitSecret(pb)
            If Not IsDraftRow(row) AndAlso (row.IsEditing OrElse row.IsRefused) Then
                pb.Clear()
                row.ClearRefusal()
                row.IsEditing = False
            End If
        End Sub

        Private Shared Sub OnSliderDragStarted(sender As Object, e As DragStartedEventArgs)
            Dim fe As FrameworkElement = TryCast(sender, FrameworkElement)
            If fe Is Nothing Then Return
            fe.SetValue(SliderDraggingProperty, True)
            fe.SetValue(SliderPendingTrackCommitProperty, False)
        End Sub

        Private Shared Sub OnSliderDragCompleted(sender As Object, e As DragCompletedEventArgs)
            Dim fe As FrameworkElement = TryCast(sender, FrameworkElement)
            If fe Is Nothing Then Return
            fe.SetValue(SliderDraggingProperty, False)
            CommitSliderIfEditing(fe)
        End Sub

        Private Shared Sub OnSliderValueChanged(sender As Object, e As RoutedPropertyChangedEventArgs(Of Double))
            Dim fe As FrameworkElement = TryCast(sender, FrameworkElement)
            If fe Is Nothing OrElse Not fe.IsLoaded Then Return
            If e Is Nothing OrElse Not Object.ReferenceEquals(e.OriginalSource, fe) Then Return
            Dim row As SliderRowModel = TryCast(fe.DataContext, SliderRowModel)
            If row Is Nothing OrElse row.Source.Live Then Return
            If row.IsNotifyingFromModel OrElse Not row.IsEditing Then Return
            If CBool(fe.GetValue(SliderDraggingProperty)) OrElse IsSliderCapturedBy(Of Thumb)(fe) Then Return
            If CBool(fe.GetValue(SliderKeyHeldProperty)) Then Return
            If IsSliderCapturedBy(Of RepeatButton)(fe) Then
                fe.SetValue(SliderPendingTrackCommitProperty, True)
                Return
            End If
            fe.SetValue(SliderPendingTrackCommitProperty, False)
            row.CommitEdit()
        End Sub

        Private Shared Sub OnSliderMouseWheel(sender As Object, e As MouseWheelEventArgs)
            Dim fe As FrameworkElement = TryCast(sender, FrameworkElement)
            If fe Is Nothing OrElse Not fe.IsLoaded Then Return
            If CBool(fe.GetValue(SliderDraggingProperty)) OrElse IsSliderCapturedBy(Of Thumb)(fe) Then Return
            If CBool(fe.GetValue(SliderKeyHeldProperty)) OrElse IsSliderCapturedBy(Of RepeatButton)(fe) Then Return
            Dim row As RowModel = TryCast(fe.DataContext, RowModel)
            If row IsNot Nothing AndAlso (Not row.IsEditing OrElse row.IsRefused) Then Return
            CommitSliderIfEditing(fe)
        End Sub

        Private Shared Sub OnSliderPreviewMouseLeftButtonUp(sender As Object, e As MouseButtonEventArgs)
            Dim fe As FrameworkElement = TryCast(sender, FrameworkElement)
            If fe Is Nothing Then Return
            If Not CBool(fe.GetValue(SliderPendingTrackCommitProperty)) Then Return
            fe.SetValue(SliderPendingTrackCommitProperty, False)
            CommitSliderIfEditing(fe)
        End Sub

        Private Shared Sub OnSliderLostMouseCapture(sender As Object, e As MouseEventArgs)
            Dim fe As FrameworkElement = TryCast(sender, FrameworkElement)
            If fe Is Nothing Then Return
            If Not CBool(fe.GetValue(SliderPendingTrackCommitProperty)) Then Return
            fe.SetValue(SliderPendingTrackCommitProperty, False)
            CommitSliderIfEditing(fe)
        End Sub

        Private Shared Sub OnSliderKeyUp(sender As Object, e As KeyEventArgs)
            If Not IsSliderNavigationKey(e.Key) Then Return
            Dim fe As FrameworkElement = TryCast(sender, FrameworkElement)
            If fe Is Nothing Then Return
            fe.SetValue(SliderKeyHeldProperty, False)
            CommitSliderIfEditing(fe)
        End Sub

        Private Shared Sub OnSliderKeyDown(sender As Object, e As KeyEventArgs)
            Dim fe As FrameworkElement = TryCast(sender, FrameworkElement)
            If fe Is Nothing Then Return
            If e.Key = Key.Escape Then
                fe.SetValue(SliderKeyHeldProperty, False)
                fe.SetValue(SliderPendingTrackCommitProperty, False)
                Dim row As RowModel = TryCast(fe.DataContext, RowModel)
                Dim target As IEditCommit = TryCast(fe.DataContext, IEditCommit)
                If target IsNot Nothing AndAlso (row Is Nothing OrElse row.IsEditing) Then
                    target.CancelEdit()
                    e.Handled = True
                End If
            ElseIf IsSliderNavigationKey(e.Key) Then
                fe.SetValue(SliderKeyHeldProperty, True)
            End If
        End Sub

        Private Shared Sub OnSliderLostKeyboardFocus(sender As Object, e As KeyboardFocusChangedEventArgs)
            Dim fe As FrameworkElement = TryCast(sender, FrameworkElement)
            If fe Is Nothing Then Return
            If e IsNot Nothing AndAlso e.NewFocus IsNot Nothing Then
                Dim dep As DependencyObject = TryCast(e.NewFocus, DependencyObject)
                If dep IsNot Nothing AndAlso IsDescendantOf(dep, fe) Then Return
            End If
            fe.SetValue(SliderKeyHeldProperty, False)
            fe.SetValue(SliderPendingTrackCommitProperty, False)
            Dim row As RowModel = TryCast(fe.DataContext, RowModel)
            Dim target As IEditCommit = TryCast(fe.DataContext, IEditCommit)
            If target Is Nothing Then Return
            If row Is Nothing OrElse row.IsEditing Then
                target.CommitEdit()
                If row IsNot Nothing AndAlso Not IsDraftRow(row) AndAlso row.IsEditing Then
                    target.CancelEdit()
                End If
            End If
        End Sub

        Private Shared Sub OnSliderUnloaded(sender As Object, e As RoutedEventArgs)
            Dim fe As FrameworkElement = TryCast(sender, FrameworkElement)
            If fe Is Nothing Then Return
            ResetSliderTransientState(fe)
        End Sub

        Private Shared Sub CommitSliderIfEditing(fe As FrameworkElement)
            Dim row As RowModel = TryCast(fe.DataContext, RowModel)
            Dim target As IEditCommit = TryCast(fe.DataContext, IEditCommit)
            If target Is Nothing Then Return
            If row Is Nothing OrElse row.IsEditing Then
                target.CommitEdit()
            End If
        End Sub

        Private Shared Sub ResetSliderTransientState(fe As FrameworkElement)
            fe.ClearValue(SliderDraggingProperty)
            fe.ClearValue(SliderKeyHeldProperty)
            fe.ClearValue(SliderPendingTrackCommitProperty)
        End Sub

        Private Shared Function IsSliderNavigationKey(key As Key) As Boolean
            Select Case key
                Case Key.Left, Key.Right, Key.Up, Key.Down, Key.PageUp, Key.PageDown, Key.Home, Key.End
                    Return True
                Case Else
                    Return False
            End Select
        End Function

        Private Shared Function IsSliderCapturedBy(Of T As DependencyObject)(fe As FrameworkElement) As Boolean
            Dim captured As T = TryCast(Mouse.Captured, T)
            If captured Is Nothing Then Return False
            Return IsDescendantOf(captured, fe)
        End Function

        Private Shared Function IsDraftRow(row As RowModel) As Boolean
            If row.Scope.Drafts IsNot Nothing AndAlso row.Scope.Drafts.IsDraft(row.Setting) Then Return True
            Return row.Setting.Apply = ApplyMode.Draft
        End Function

        Private Shared Function IsDescendantOf(child As DependencyObject, ancestor As DependencyObject) As Boolean
            Dim cur As DependencyObject = child
            While cur IsNot Nothing
                If Object.ReferenceEquals(cur, ancestor) Then Return True
                cur = VisualTreeHelper.GetParent(cur)
            End While
            Return False
        End Function

        Private Shared Sub OnGuardDisabledChoicesChanged(d As DependencyObject, e As DependencyPropertyChangedEventArgs)
            Dim combo As ComboBox = TryCast(d, ComboBox)
            If combo Is Nothing Then Return
            Dim oldVal As Boolean = CBool(e.OldValue)
            Dim newVal As Boolean = CBool(e.NewValue)
            If oldVal = newVal Then Return
            If newVal Then
                AddHandler combo.PreviewKeyDown, AddressOf OnChoiceComboPreviewKeyDown
                AddHandler combo.SelectionChanged, AddressOf OnChoiceComboSelectionChanged
            Else
                RemoveHandler combo.PreviewKeyDown, AddressOf OnChoiceComboPreviewKeyDown
                RemoveHandler combo.SelectionChanged, AddressOf OnChoiceComboSelectionChanged
            End If
        End Sub

        Private Shared Function IsChoiceSelectable(item As Object) As Boolean
            Dim choice As ChoiceItem = TryCast(item, ChoiceItem)
            Return choice Is Nothing OrElse choice.IsEnabled
        End Function

        Private Shared Function HasDisabledChoice(combo As ComboBox) As Boolean
            For Each item As Object In combo.Items
                Dim choice As ChoiceItem = TryCast(item, ChoiceItem)
                If choice IsNot Nothing AndAlso Not choice.IsEnabled Then Return True
            Next
            Return False
        End Function

        Private Shared Sub OnChoiceComboPreviewKeyDown(sender As Object, e As KeyEventArgs)
            Dim combo As ComboBox = TryCast(sender, ComboBox)
            If combo Is Nothing OrElse e Is Nothing OrElse Not combo.IsEnabled OrElse combo.IsDropDownOpen Then Return
            If (Keyboard.Modifiers And (ModifierKeys.Alt Or ModifierKeys.Control)) <> 0 Then Return
            If Not HasDisabledChoice(combo) Then Return

            Dim count As Integer = combo.Items.Count
            If count = 0 Then Return

            Select Case e.Key
                Case Key.Down, Key.Right, Key.PageDown
                    Dim startIdx As Integer = Math.Max(0, combo.SelectedIndex + 1)
                    For i As Integer = startIdx To count - 1
                        If IsChoiceSelectable(combo.Items(i)) Then
                            combo.SelectedIndex = i
                            Exit For
                        End If
                    Next
                    e.Handled = True
                Case Key.Up, Key.Left, Key.PageUp
                    Dim startIdx As Integer = If(combo.SelectedIndex < 0, count - 1, combo.SelectedIndex - 1)
                    For i As Integer = startIdx To 0 Step -1
                        If IsChoiceSelectable(combo.Items(i)) Then
                            combo.SelectedIndex = i
                            Exit For
                        End If
                    Next
                    e.Handled = True
                Case Key.Home
                    For i As Integer = 0 To count - 1
                        If IsChoiceSelectable(combo.Items(i)) Then
                            combo.SelectedIndex = i
                            Exit For
                        End If
                    Next
                    e.Handled = True
                Case Key.End
                    For i As Integer = count - 1 To 0 Step -1
                        If IsChoiceSelectable(combo.Items(i)) Then
                            combo.SelectedIndex = i
                            Exit For
                        End If
                    Next
                    e.Handled = True
            End Select
        End Sub

        Private Shared Sub OnChoiceComboSelectionChanged(sender As Object, e As SelectionChangedEventArgs)
            Dim combo As ComboBox = TryCast(sender, ComboBox)
            If combo Is Nothing OrElse CBool(combo.GetValue(RevertingChoiceProperty)) Then Return
            Dim chosen As ChoiceItem = TryCast(combo.SelectedItem, ChoiceItem)
            If chosen Is Nothing OrElse chosen.IsEnabled Then Return

            Dim row As ChoiceRowModel = TryCast(combo.DataContext, ChoiceRowModel)
            If row IsNot Nothing AndAlso String.Equals(row.Value, chosen.Id, StringComparison.Ordinal) Then
                Return
            End If

            Dim previous As Object = Nothing
            If e IsNot Nothing AndAlso e.RemovedItems IsNot Nothing AndAlso e.RemovedItems.Count > 0 Then
                Dim prevCandidate As Object = e.RemovedItems(0)
                If IsChoiceSelectable(prevCandidate) AndAlso combo.Items.Contains(prevCandidate) Then
                    previous = prevCandidate
                End If
            End If
            If previous Is Nothing AndAlso row IsNot Nothing AndAlso row.Value IsNot Nothing Then
                For Each item As Object In combo.Items
                    Dim ci As ChoiceItem = TryCast(item, ChoiceItem)
                    If ci IsNot Nothing AndAlso String.Equals(ci.Id, row.Value, StringComparison.Ordinal) Then
                        previous = ci
                        Exit For
                    End If
                Next
            End If

            combo.SetValue(RevertingChoiceProperty, True)
            Try
                combo.SelectedItem = previous
            Finally
                combo.SetValue(RevertingChoiceProperty, False)
            End Try
        End Sub

    End Class

End Namespace
