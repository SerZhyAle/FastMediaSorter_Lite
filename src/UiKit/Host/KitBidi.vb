Imports System.Text
Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Controls.Primitives
Imports System.Windows.Documents
Imports System.Windows.Media

Namespace Host

    ''' <summary>A piece of a marked text: its characters and whether they must read left to right.</summary>
    Friend Structure BidiSpan

        Friend ReadOnly Text As String
        Friend ReadOnly IsLeftToRight As Boolean

        Friend Sub New(text As String, leftToRight As Boolean)
            Me.Text = text
            IsLeftToRight = leftToRight
        End Sub

    End Structure

    ''' <summary>The one place the kit reads the left-to-right mark of a value placed inside its text: a U+202A ..
    ''' U+202C pair, which the product writes with Localization.LtrValue. GDI honours the pair, WPF text does not, so
    ''' every marked span is drawn as a run of its own with FlowDirection = LeftToRight and the marks are never drawn.
    ''' A text without a mark is set exactly as before. A mark applies to text the kit draws through this class only;
    ''' captions, text editors and list cells take a whole-element left-to-right setting instead.</summary>
    Friend NotInheritable Class KitBidi

        Private Const OpenMark As Char = ChrW(&H202A)
        Private Const CloseMark As Char = ChrW(&H202C)

        Private Sub New()
        End Sub

        Friend Shared Function HasMarks(text As String) As Boolean
            Return Not String.IsNullOrEmpty(text) AndAlso
                   (text.IndexOf(OpenMark) >= 0 OrElse text.IndexOf(CloseMark) >= 0)
        End Function

        ''' <summary>The text as a person reads it and as it leaves the window: without the marks. Nothing returns "".</summary>
        Friend Shared Function Plain(text As String) As String
            If String.IsNullOrEmpty(text) Then Return ""
            If Not HasMarks(text) Then Return text
            Return text.Replace(OpenMark.ToString(), "").Replace(CloseMark.ToString(), "")
        End Function

        ''' <summary>The pieces of a marked text in logical order. Nested pairs make one span, a closing mark without
        ''' an opening one is dropped, and an opening mark that is never closed reaches the end of the text.</summary>
        Friend Shared Function Split(text As String) As List(Of BidiSpan)
            Dim spans As New List(Of BidiSpan)()
            Dim piece As New StringBuilder()
            Dim depth As Integer = 0
            For Each ch As Char In If(text, "")
                If ch = OpenMark Then
                    If depth = 0 Then Flush(spans, piece, False)
                    depth += 1
                ElseIf ch = CloseMark Then
                    If depth > 0 Then
                        depth -= 1
                        If depth = 0 Then Flush(spans, piece, True)
                    End If
                Else
                    piece.Append(ch)
                End If
            Next
            Flush(spans, piece, depth > 0)
            Return spans
        End Function

        Private Shared Sub Flush(spans As List(Of BidiSpan), piece As StringBuilder, leftToRight As Boolean)
            If piece.Length = 0 Then Return
            spans.Add(New BidiSpan(piece.ToString(), leftToRight))
            piece.Clear()
        End Sub

        Private Shared Function Runs(text As String) As List(Of Inline)
            Dim result As New List(Of Inline)()
            For Each span As BidiSpan In Split(text)
                Dim run As New Run(span.Text)
                ' Only a marked run sets the property: every other run keeps the direction of its line.
                If span.IsLeftToRight Then run.FlowDirection = FlowDirection.LeftToRight
                result.Add(run)
            Next
            Return result
        End Function

        ''' <summary>The line of a text element that may carry marked values. Set it instead of TextBlock.Text, in code
        ''' with SetText and in a template with host:KitBidi.Text.</summary>
        Public Shared ReadOnly TextProperty As DependencyProperty =
            DependencyProperty.RegisterAttached("Text", GetType(String), GetType(KitBidi),
                                                New PropertyMetadata(Nothing, AddressOf OnTextChanged))

        Public Shared Function GetText(element As DependencyObject) As String
            Return TryCast(element.GetValue(TextProperty), String)
        End Function

        Public Shared Sub SetText(element As DependencyObject, value As String)
            element.SetValue(TextProperty, value)
        End Sub

        Private Shared Sub OnTextChanged(d As DependencyObject, e As DependencyPropertyChangedEventArgs)
            Dim block As TextBlock = TryCast(d, TextBlock)
            If block IsNot Nothing Then Draw(block, TryCast(e.NewValue, String))
        End Sub

        Private Shared Sub Draw(block As TextBlock, value As String)
            DrawLine(block, value, block.FlowDirection = FlowDirection.RightToLeft)
        End Sub

        ''' <summary>Sets a line on a text element: marked values as runs of their own; in a right-to-left element a
        ''' line with no right-to-left letter (a date, a shortcut, a file name) as one left-to-right run, so its edge
        ''' characters and number groups keep their order while the line keeps its alignment (FMSWIN-0594); any other
        ''' line as plain Text. The caller passes the direction when the element is not in its window yet.</summary>
        Friend Shared Sub DrawLine(block As TextBlock, value As String, rightToLeft As Boolean)
            If block Is Nothing Then Return
            If HasMarks(value) Then
                block.Inlines.Clear()
                block.Inlines.AddRange(Runs(value))
            ElseIf rightToLeft AndAlso IsWholeLeftToRight(value) Then
                block.Inlines.Clear()
                block.Inlines.Add(New Run(value) With {.FlowDirection = FlowDirection.LeftToRight})
            Else
                block.Text = If(value, "")   ' replaces any runs a marked value left behind
            End If
        End Sub

        ''' <summary>True for a line that holds a letter or digit and no right-to-left letter (Hebrew, Arabic and their
        ''' presentation forms): a value that reads left to right as a whole.</summary>
        Friend Shared Function IsWholeLeftToRight(text As String) As Boolean
            If String.IsNullOrEmpty(text) Then Return False
            Dim hasWord As Boolean = False
            For Each ch As Char In text
                Dim code As Integer = AscW(ch)
                If (code >= &H590 AndAlso code <= &H8FF) OrElse (code >= &HFB1D AndAlso code <= &HFDFF) OrElse
                   (code >= &HFE70 AndAlso code <= &HFEFF) Then Return False
                If Char.IsLetterOrDigit(ch) Then hasWord = True
            Next
            Return hasWord
        End Function

        ''' <summary>What a text element reads: TextBlock.Text does not report a line drawn as runs.</summary>
        Friend Shared Function ShownText(block As TextBlock) As String
            If block Is Nothing Then Return ""
            Dim marked As String = GetText(block)
            If HasMarks(marked) Then Return Plain(marked)
            Dim shown As String = If(block.Text, "")
            If shown.Length = 0 AndAlso block.Inlines.Count > 0 Then
                Return String.Concat(block.Inlines.OfType(Of Run)().Select(Function(r) r.Text))
            End If
            Return shown
        End Function

        ''' <summary>A tool tip that repeats a line which may carry marked values.</summary>
        Public Shared ReadOnly ToolTipTextProperty As DependencyProperty =
            DependencyProperty.RegisterAttached("ToolTipText", GetType(String), GetType(KitBidi),
                                                New PropertyMetadata(Nothing, AddressOf OnToolTipTextChanged))

        Public Shared Function GetToolTipText(element As DependencyObject) As String
            Return TryCast(element.GetValue(ToolTipTextProperty), String)
        End Function

        Public Shared Sub SetToolTipText(element As DependencyObject, value As String)
            element.SetValue(ToolTipTextProperty, value)
        End Sub

        Private Shared Sub OnToolTipTextChanged(d As DependencyObject, e As DependencyPropertyChangedEventArgs)
            Dim element As FrameworkElement = TryCast(d, FrameworkElement)
            If element Is Nothing Then Return
            Dim value As String = TryCast(e.NewValue, String)
            If String.IsNullOrEmpty(value) Then
                element.ClearValue(FrameworkElement.ToolTipProperty)
            ElseIf HasMarks(value) Then
                Dim tip As New TextBlock With {.TextWrapping = TextWrapping.Wrap}
                Draw(tip, value)
                element.ToolTip = tip
            Else
                element.ToolTip = value
            End If
        End Sub

        ''' <summary>The content of a read-only rich text box: the selectable form of a marked value, since a TextBox
        ''' cannot hold runs.</summary>
        Public Shared ReadOnly DocumentTextProperty As DependencyProperty =
            DependencyProperty.RegisterAttached("DocumentText", GetType(String), GetType(KitBidi),
                                                New PropertyMetadata(Nothing, AddressOf OnDocumentTextChanged))

        Public Shared Function GetDocumentText(element As DependencyObject) As String
            Return TryCast(element.GetValue(DocumentTextProperty), String)
        End Function

        Public Shared Sub SetDocumentText(element As DependencyObject, value As String)
            element.SetValue(DocumentTextProperty, value)
        End Sub

        Private Shared Sub OnDocumentTextChanged(d As DependencyObject, e As DependencyPropertyChangedEventArgs)
            Dim box As RichTextBox = TryCast(d, RichTextBox)
            If box Is Nothing Then Return
            Dim paragraph As New Paragraph With {.Margin = New Thickness(0)}
            paragraph.Inlines.AddRange(Runs(TryCast(e.NewValue, String)))
            box.Document = New FlowDocument(paragraph) With {.PagePadding = New Thickness(0)}
        End Sub

        ''' <summary>A bare read-only, selectable box for one value: the usual TextBox, or the rich one when the value
        ''' carries a mark. The caller sets the colour and the layout.</summary>
        Friend Shared Function ValueBox(value As String) As TextBoxBase
            Dim box As TextBoxBase
            If HasMarks(value) Then
                Dim rich As New RichTextBox With {.AcceptsReturn = False}
                SetDocumentText(rich, value)
                box = rich
            Else
                box = New TextBox With {.Text = If(value, ""), .TextWrapping = TextWrapping.Wrap}
            End If
            box.IsReadOnly = True
            box.BorderThickness = New Thickness(0)
            box.Background = Brushes.Transparent
            box.Padding = New Thickness(0)
            Return box
        End Function

    End Class

    ''' <summary>Selects a wrapping, bidi-aware text template for plain String ToolTip content so U+202A..U+202C
    ''' marks render in left-to-right runs inside every kit tooltip, while UIElement content renders directly.</summary>
    Public NotInheritable Class ToolTipContentSelector
        Inherits DataTemplateSelector

        Public Property StringTemplate As DataTemplate

        Public Overrides Function SelectTemplate(item As Object, container As DependencyObject) As DataTemplate
            If TypeOf item Is String Then Return StringTemplate
            Return Nothing
        End Function

    End Class

End Namespace
