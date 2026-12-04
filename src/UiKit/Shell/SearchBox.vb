Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Documents
Imports System.Windows.Input
Imports System.Windows.Media

Namespace Shell

    Friend NotInheritable Class SearchBox
        Inherits Control

        Private _textBox As TextBox
        Private _clearButton As Button

        Shared Sub New()
            DefaultStyleKeyProperty.OverrideMetadata(GetType(SearchBox),
                                                     New FrameworkPropertyMetadata(GetType(SearchBox)))
            FocusableProperty.OverrideMetadata(GetType(SearchBox), New FrameworkPropertyMetadata(False))
            IsTabStopProperty.OverrideMetadata(GetType(SearchBox), New FrameworkPropertyMetadata(False))
        End Sub

        Public Shared ReadOnly TextProperty As DependencyProperty = DependencyProperty.Register(
            NameOf(Text), GetType(String), GetType(SearchBox),
            New FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, AddressOf OnTextPropertyChanged))

        Public Shared ReadOnly PromptProperty As DependencyProperty = DependencyProperty.Register(
            NameOf(Prompt), GetType(String), GetType(SearchBox),
            New FrameworkPropertyMetadata(""))

        Public Shared ReadOnly ClearNameProperty As DependencyProperty = DependencyProperty.Register(
            NameOf(ClearName), GetType(String), GetType(SearchBox),
            New FrameworkPropertyMetadata(""))

        Public Property Text As String
            Get
                Return DirectCast(GetValue(TextProperty), String)
            End Get
            Set(value As String)
                SetValue(TextProperty, If(value, ""))
            End Set
        End Property

        Public Property Prompt As String
            Get
                Return DirectCast(GetValue(PromptProperty), String)
            End Get
            Set(value As String)
                SetValue(PromptProperty, If(value, ""))
            End Set
        End Property

        Public Property ClearName As String
            Get
                Return DirectCast(GetValue(ClearNameProperty), String)
            End Get
            Set(value As String)
                SetValue(ClearNameProperty, If(value, ""))
            End Set
        End Property

        Friend Event QueryChanged As EventHandler
        Friend Event Committed As EventHandler
        Friend Event MoveToResults As EventHandler

        Friend Sub FocusBox()
            ApplyTemplate()
            If _textBox IsNot Nothing Then
                _textBox.Focus()
                _textBox.SelectAll()
            Else
                Focus()
            End If
        End Sub

        Friend Sub Clear()
            Text = ""
        End Sub

        Friend Function HandleEscape() As Boolean
            If String.IsNullOrEmpty(Text) Then Return False
            Text = ""
            Return True
        End Function

        Public Overrides Sub OnApplyTemplate()
            MyBase.OnApplyTemplate()
            If _textBox IsNot Nothing Then
                RemoveHandler _textBox.PreviewKeyDown, AddressOf OnTextBoxPreviewKeyDown
            End If
            If _clearButton IsNot Nothing Then
                RemoveHandler _clearButton.Click, AddressOf OnClearClick
            End If

            _textBox = TryCast(GetTemplateChild("PART_Text"), TextBox)
            _clearButton = TryCast(GetTemplateChild("PART_Clear"), Button)

            If _textBox IsNot Nothing Then
                AddHandler _textBox.PreviewKeyDown, AddressOf OnTextBoxPreviewKeyDown
            End If
            If _clearButton IsNot Nothing Then
                AddHandler _clearButton.Click, AddressOf OnClearClick
            End If
        End Sub

        Private Sub OnTextBoxPreviewKeyDown(sender As Object, e As KeyEventArgs)
            Select Case e.Key
                Case Key.Enter
                    RaiseEvent Committed(Me, EventArgs.Empty)
                    e.Handled = True
                Case Key.Down
                    RaiseEvent MoveToResults(Me, EventArgs.Empty)
                    e.Handled = True
                Case Key.Escape
                    If HandleEscape() Then
                        e.Handled = True
                    End If
            End Select
        End Sub

        Private Sub OnClearClick(sender As Object, e As RoutedEventArgs)
            Clear()
            FocusBox()
        End Sub

        Private Sub OnQueryTextChanged()
            RaiseEvent QueryChanged(Me, EventArgs.Empty)
        End Sub

        Private Shared Sub OnTextPropertyChanged(d As DependencyObject, e As DependencyPropertyChangedEventArgs)
            Dim box As SearchBox = TryCast(d, SearchBox)
            If box Is Nothing Then Return
            box.OnQueryTextChanged()
        End Sub

    End Class

    ''' <summary>Attached properties that fill a TextBlock with a caption whose matched run has a marked background.</summary>
    Friend NotInheritable Class MarkedText

        Private Sub New()
        End Sub

        Public Shared ReadOnly TextProperty As DependencyProperty = DependencyProperty.RegisterAttached(
            "Text", GetType(String), GetType(MarkedText),
            New PropertyMetadata(Nothing, AddressOf OnMarkedChanged))

        Public Shared ReadOnly StartProperty As DependencyProperty = DependencyProperty.RegisterAttached(
            "Start", GetType(Integer), GetType(MarkedText),
            New PropertyMetadata(0, AddressOf OnMarkedChanged))

        Public Shared ReadOnly LengthProperty As DependencyProperty = DependencyProperty.RegisterAttached(
            "Length", GetType(Integer), GetType(MarkedText),
            New PropertyMetadata(0, AddressOf OnMarkedChanged))

        Public Shared ReadOnly MarkBrushProperty As DependencyProperty = DependencyProperty.RegisterAttached(
            "MarkBrush", GetType(Brush), GetType(MarkedText),
            New PropertyMetadata(Nothing, AddressOf OnMarkedChanged))

        Public Shared Function GetText(obj As DependencyObject) As String
            Return DirectCast(obj.GetValue(TextProperty), String)
        End Function

        Public Shared Sub SetText(obj As DependencyObject, value As String)
            obj.SetValue(TextProperty, value)
        End Sub

        Public Shared Function GetStart(obj As DependencyObject) As Integer
            Return CInt(obj.GetValue(StartProperty))
        End Function

        Public Shared Sub SetStart(obj As DependencyObject, value As Integer)
            obj.SetValue(StartProperty, value)
        End Sub

        Public Shared Function GetLength(obj As DependencyObject) As Integer
            Return CInt(obj.GetValue(LengthProperty))
        End Function

        Public Shared Sub SetLength(obj As DependencyObject, value As Integer)
            obj.SetValue(LengthProperty, value)
        End Sub

        Public Shared Function GetMarkBrush(obj As DependencyObject) As Brush
            Return DirectCast(obj.GetValue(MarkBrushProperty), Brush)
        End Function

        Public Shared Sub SetMarkBrush(obj As DependencyObject, value As Brush)
            obj.SetValue(MarkBrushProperty, value)
        End Sub

        Private Shared Sub OnMarkedChanged(d As DependencyObject, e As DependencyPropertyChangedEventArgs)
            Dim tb As TextBlock = TryCast(d, TextBlock)
            If tb Is Nothing Then Return
            tb.Inlines.Clear()

            Dim text As String = GetText(tb)
            If String.IsNullOrEmpty(text) Then Return

            Dim start As Integer = GetStart(tb)
            Dim len As Integer = GetLength(tb)
            Dim markBrush As Brush = GetMarkBrush(tb)

            If len <= 0 OrElse start < 0 OrElse start >= text.Length OrElse markBrush Is Nothing Then
                tb.Inlines.Add(New Run(text))
                Return
            End If

            Dim actualLen As Integer = Math.Min(len, text.Length - start)
            If start > 0 Then
                tb.Inlines.Add(New Run(text.Substring(0, start)))
            End If
            tb.Inlines.Add(New Run(text.Substring(start, actualLen)) With {.Background = markBrush})
            If start + actualLen < text.Length Then
                tb.Inlines.Add(New Run(text.Substring(start + actualLen)))
            End If
        End Sub

    End Class

End Namespace
