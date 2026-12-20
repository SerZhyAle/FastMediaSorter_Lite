Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Input
Imports Sza.UiKit.Controls
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model

Namespace Lists

    Friend Enum CellEditKind
        Text = 0
        Choice = 1
        Shortcut = 2
    End Enum

    ''' <summary>The untyped face of one CellEditor(Of TRow), made by ListSource(Of TRow).</summary>
    Friend Interface ICellEdit
        ReadOnly Property Kind As CellEditKind
        Function CanEdit(row As KitRow) As Boolean
        Function DisabledReason(row As KitRow) As String
        Function Initial(row As KitRow) As String
        ReadOnly Property SelectStem As Boolean
        Function Choices(row As KitRow) As ChoiceItem()
        Function Format(chord As KeyChord) As String
        Function Check(row As KitRow, value As String) As String
        Function CommitAsync(row As KitRow, value As String) As Task(Of String)
    End Interface

    ''' <summary>Hosts one inline cell editor (Text, Choice, Shortcut) inside KitList.</summary>
    Friend NotInheritable Class CellEditHost

        Private ReadOnly _list As KitList
        Private ReadOnly _host As IKitHost
        Private _row As KitRow
        Private _columnId As String
        Private _editor As ICellEdit
        Private _editorRoot As StackPanel
        Private _errorText As TextBlock
        Private _textBox As TextBox
        Private _comboBox As ComboBox
        Private _shortcutBox As TextBox
        Private _currentValue As String
        Private _committing As Boolean

        Friend Sub New(list As KitList, host As IKitHost)
            If list Is Nothing Then Throw New ArgumentNullException(NameOf(list))
            _list = list
            _host = host
        End Sub

        Friend ReadOnly Property IsEditing As Boolean
            Get
                Return _editor IsNot Nothing
            End Get
        End Property

        Friend ReadOnly Property ActiveError As String
            Get
                Return KitBidi.ShownText(_errorText)
            End Get
        End Property

        Friend ReadOnly Property ActiveTextBox As TextBox
            Get
                Return _textBox
            End Get
        End Property

        Friend ReadOnly Property ActiveComboBox As ComboBox
            Get
                Return _comboBox
            End Get
        End Property

        Friend ReadOnly Property ActiveShortcutBox As TextBox
            Get
                Return _shortcutBox
            End Get
        End Property

        Friend Function Begin(row As KitRow, columnId As String) As Boolean
            If row Is Nothing OrElse row.IsGroup OrElse String.IsNullOrEmpty(columnId) Then Return False

            Dim isVisible As Boolean = _list.VisibleColumns.Any(Function(c) String.Equals(c.Id, columnId, StringComparison.Ordinal))
            If Not isVisible Then
                Throw New InvalidOperationException("Cannot edit hidden column: " & columnId)
            End If

            Dim editor As ICellEdit = _list.Source.EditorOf(columnId)
            If editor Is Nothing Then Return False

            If Not editor.CanEdit(row) Then
                Dim reason As String = editor.DisabledReason(row)
                If Not String.IsNullOrEmpty(reason) Then
                    _list.Context()?.Session?.Notify(reason, Tone.Neutral)
                End If
                Return False
            End If

            If IsEditing Then Cancel()

            _row = row
            _columnId = columnId
            _editor = editor
            _currentValue = If(editor.Initial(row), "")

            Dim col = _list.Source.Columns.FirstOrDefault(Function(c) String.Equals(c.Id, columnId, StringComparison.Ordinal))
            _editorRoot = New StackPanel With {
                .Orientation = Orientation.Vertical,
                .VerticalAlignment = VerticalAlignment.Center
            }

            _errorText = New TextBlock With {
                .TextWrapping = TextWrapping.Wrap,
                .Visibility = Visibility.Collapsed
            }
            _errorText.SetResourceReference(TextBlock.ForegroundProperty, "Theme.DangerInk")

            Select Case editor.Kind
                Case CellEditKind.Text
                    _textBox = New TextBox With {
                        .Text = _currentValue,
                        .VerticalContentAlignment = VerticalAlignment.Center
                    }
                    _textBox.SetResourceReference(FrameworkElement.StyleProperty, "Kit.CellTextEditor")
                    AutomationProperties.SetName(_textBox, If(col?.Header, columnId))
                    AddHandler _textBox.TextChanged, AddressOf OnTextChanged
                    AddHandler _textBox.PreviewKeyDown, AddressOf OnTextPreviewKeyDown
                    AddHandler _textBox.LostKeyboardFocus, AddressOf OnTextLostFocus
                    _editorRoot.Children.Add(_textBox)
                    _editorRoot.Children.Add(_errorText)

                Case CellEditKind.Choice
                    Dim choices = If(editor.Choices(row), Array.Empty(Of ChoiceItem)())
                    _comboBox = New ComboBox With {
                        .ItemsSource = choices,
                        .DisplayMemberPath = NameOf(ChoiceItem.Text),
                        .SelectedValuePath = NameOf(ChoiceItem.Id),
                        .SelectedValue = _currentValue,
                        .IsDropDownOpen = True
                    }
                    _comboBox.SetResourceReference(FrameworkElement.StyleProperty, "Kit.ComboBox")
                    AutomationProperties.SetName(_comboBox, If(col?.Header, columnId))
                    AddHandler _comboBox.SelectionChanged, AddressOf OnChoiceChanged
                    AddHandler _comboBox.PreviewKeyDown, AddressOf OnChoicePreviewKeyDown
                    _editorRoot.Children.Add(_comboBox)
                    _editorRoot.Children.Add(_errorText)

                Case CellEditKind.Shortcut
                    Dim prompt As String = If(_host?.Strings?.PressChord, If(col?.Header, "Press shortcut"))
                    _shortcutBox = New TextBox With {
                        .Text = prompt,
                        .IsReadOnly = True,
                        .VerticalContentAlignment = VerticalAlignment.Center
                    }
                    _shortcutBox.SetResourceReference(FrameworkElement.StyleProperty, "Kit.CellShortcutEditor")
                    AutomationProperties.SetName(_shortcutBox, If(col?.Header, columnId))
                    AddHandler _shortcutBox.PreviewKeyDown, AddressOf OnShortcutPreviewKeyDown
                    _editorRoot.Children.Add(_shortcutBox)
                    _editorRoot.Children.Add(_errorText)
            End Select

            _list.LayoutSnapshot.ActiveEditKey = row.Key
            _list.LayoutSnapshot.ActiveEditColumnId = columnId
            _list.LayoutSnapshot.ActiveEditorElement = _editorRoot
            _list.GetInnerControlForInternalUse().LayoutRevision += 1
            _list.GetInnerControlForInternalUse().RefreshContainerStates()

            If _textBox IsNot Nothing Then
                _textBox.Focus()
                SelectInitialText(_textBox, editor.SelectStem)
            ElseIf _comboBox IsNot Nothing Then
                _comboBox.Focus()
            ElseIf _shortcutBox IsNot Nothing Then
                _shortcutBox.Focus()
            End If

            Return True
        End Function

        Friend Async Function CommitAsync() As Task(Of Boolean)
            If Not IsEditing OrElse _committing Then Return False
            Dim value As String = _currentValue
            If _editor.Kind = CellEditKind.Text AndAlso _textBox IsNot Nothing Then
                value = _textBox.Text
            End If

            Dim checkMsg As String = _editor.Check(_row, value)
            If Not String.IsNullOrEmpty(checkMsg) Then
                ShowError(checkMsg)
                Return False
            End If

            _committing = True
            If _editorRoot IsNot Nothing Then _editorRoot.IsEnabled = False
            Try
                Dim commitProblem As String
                Try
                    commitProblem = Await _editor.CommitAsync(_row, value)
                Catch ex As Exception
                    System.Diagnostics.Trace.TraceError("CellEdit {0}/{1}: {2}: {3}", _list.Spec.Id, _columnId, ex.GetType().Name, ex.Message)
                    commitProblem = If(_host?.Strings?.CommandFailed, "Command failed.")
                End Try

                If Not String.IsNullOrEmpty(commitProblem) Then
                    ShowError(commitProblem)
                    Return False
                End If

                ClearActiveEditor()
                Await _list.RefreshAsync()
                Return True
            Finally
                _committing = False
                If _editorRoot IsNot Nothing Then _editorRoot.IsEnabled = True
            End Try
        End Function

        Friend Sub Cancel()
            If Not IsEditing Then Return
            ClearActiveEditor()
        End Sub

        Friend Async Function HandleShortcutKeyAsync(key As Key, mods As ModifierKeys) As Task(Of Boolean)
            If Not IsEditing OrElse _editor.Kind <> CellEditKind.Shortcut Then Return False
            If key = Key.Escape AndAlso mods = ModifierKeys.None Then
                Cancel()
                Return True
            End If
            If IsModifierOnly(key) Then Return False

            Dim chord As New KeyChord With {
                .VirtualKey = KeyInterop.VirtualKeyFromKey(key),
                .Control = (mods And ModifierKeys.Control) <> 0,
                .Alt = (mods And ModifierKeys.Alt) <> 0,
                .Shift = (mods And ModifierKeys.Shift) <> 0,
                .Windows = (mods And ModifierKeys.Windows) <> 0,
                .Extended = Rows.ShortcutBox.IsExtendedKeyMessage(KeyInterop.VirtualKeyFromKey(key))
            }
            Dim formatted As String = _editor.Format(chord)
            If String.IsNullOrEmpty(formatted) Then Return False

            Dim problem As String = _editor.Check(_row, formatted)
            If Not String.IsNullOrEmpty(problem) Then
                ShowError(problem)
                Return False
            End If

            _currentValue = formatted
            Return Await CommitAsync()
        End Function

        Private Sub ClearActiveEditor()
            If _textBox IsNot Nothing Then
                RemoveHandler _textBox.TextChanged, AddressOf OnTextChanged
                RemoveHandler _textBox.PreviewKeyDown, AddressOf OnTextPreviewKeyDown
                RemoveHandler _textBox.LostKeyboardFocus, AddressOf OnTextLostFocus
            End If
            If _comboBox IsNot Nothing Then
                RemoveHandler _comboBox.SelectionChanged, AddressOf OnChoiceChanged
                RemoveHandler _comboBox.PreviewKeyDown, AddressOf OnChoicePreviewKeyDown
            End If
            If _shortcutBox IsNot Nothing Then
                RemoveHandler _shortcutBox.PreviewKeyDown, AddressOf OnShortcutPreviewKeyDown
            End If

            _row = Nothing
            _columnId = Nothing
            _editor = Nothing
            _editorRoot = Nothing
            _errorText = Nothing
            _textBox = Nothing
            _comboBox = Nothing
            _shortcutBox = Nothing
            _currentValue = Nothing

            _list.LayoutSnapshot.ActiveEditKey = Nothing
            _list.LayoutSnapshot.ActiveEditColumnId = Nothing
            _list.LayoutSnapshot.ActiveEditorElement = Nothing
            _list.GetInnerControlForInternalUse().LayoutRevision += 1
            _list.GetInnerControlForInternalUse().RefreshContainerStates()
        End Sub

        Private Sub ShowError(message As String)
            If _errorText Is Nothing Then Return
            KitBidi.SetText(_errorText, If(message, ""))
            _errorText.Visibility = If(String.IsNullOrEmpty(message), Visibility.Collapsed, Visibility.Visible)
        End Sub

        Private Sub OnTextChanged(sender As Object, e As TextChangedEventArgs)
            If _editor Is Nothing OrElse _textBox Is Nothing Then Return
            _currentValue = _textBox.Text
            ShowError(_editor.Check(_row, _currentValue))
        End Sub

        Private Async Sub OnTextPreviewKeyDown(sender As Object, e As KeyEventArgs)
            If e.Key = Key.Escape Then
                e.Handled = True
                Cancel()
            ElseIf e.Key = Key.Enter Then
                e.Handled = True
                Await CommitAsync()
            End If
        End Sub

        Private Async Sub OnTextLostFocus(sender As Object, e As KeyboardFocusChangedEventArgs)
            If Not IsEditing OrElse _committing Then Return
            Await CommitAsync()
        End Sub

        Private Async Sub OnChoiceChanged(sender As Object, e As SelectionChangedEventArgs)
            If Not IsEditing OrElse _committing OrElse _comboBox Is Nothing Then Return
            Dim chosen = TryCast(_comboBox.SelectedItem, ChoiceItem)
            If chosen Is Nothing Then Return
            _currentValue = chosen.Id
            Await CommitAsync()
        End Sub

        Private Sub OnChoicePreviewKeyDown(sender As Object, e As KeyEventArgs)
            If e.Key = Key.Escape Then
                e.Handled = True
                Cancel()
            End If
        End Sub

        Private Async Sub OnShortcutPreviewKeyDown(sender As Object, e As KeyEventArgs)
            e.Handled = True
            Dim k = If(e.Key = Key.System, e.SystemKey, e.Key)
            Await HandleShortcutKeyAsync(k, Keyboard.Modifiers)
        End Sub

        Private Shared Sub SelectInitialText(tb As TextBox, selectStem As Boolean)
            Dim text As String = If(tb.Text, "")
            If selectStem Then
                Dim dot As Integer = text.LastIndexOf("."c)
                If dot > 0 Then
                    tb.Select(0, dot)
                    Return
                End If
            End If
            tb.SelectAll()
        End Sub

        Private Shared Function IsModifierOnly(k As Key) As Boolean
            Return k = Key.LeftCtrl OrElse k = Key.RightCtrl OrElse
                   k = Key.LeftShift OrElse k = Key.RightShift OrElse
                   k = Key.LeftAlt OrElse k = Key.RightAlt OrElse
                   k = Key.LWin OrElse k = Key.RWin OrElse
                   k = Key.System
        End Function

    End Class

End Namespace
