Option Strict On

Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Documents
Imports System.Windows.Markup
Imports System.Windows.Media
Imports Fms.UiKit.Host
Imports Xunit

''' <summary>The left-to-right mark inside kit text: what a person reads on screen, measured by the position of each
''' character, because WPF ignores the U+202A .. U+202C pair the product writes.</summary>
<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class BidiOrderFacts

    Private Const OpenMark As Char = ChrW(&H202A)
    Private Const CloseMark As Char = ChrW(&H202C)

    <Theory>
    <InlineData("ar-SA", "exchange.example.org:8443")>
    <InlineData("ar-SA", "SHA256:Qm9ndXMgZmluZ2VycHJpbnQ")>
    <InlineData("ar-SA", "D:\Media\2026\")>
    <InlineData("ur-PK", "D:\Media\2026\")>
    Public Sub Marked_value_reads_in_its_own_order_inside_a_right_to_left_line(language As String, value As String)
        Sta.Run(
            Sub()
                Dim line As String = "العنوان " & Mark(value) & " الجديد"

                Dim marked As TextBlock = RightToLeftBlock(language)
                KitBidi.SetText(marked, line)
                Assert.Contains(value, VisualOrder(marked))

                ' The control: the same line set the old way draws the value reordered, so this measurement can fail.
                Dim unfixed As TextBlock = RightToLeftBlock(language)
                unfixed.Text = line
                Assert.DoesNotContain(value, VisualOrder(unfixed))
            End Sub)
    End Sub

    <Theory>
    <InlineData("ar-SA")>
    <InlineData("ur-PK")>
    Public Sub Marked_address_and_fingerprint_stay_in_order(language As String)
        Sta.Run(
            Sub()
                For Each value As String In {"exchange.example.org:8443", "SHA256:Qm9ndXMgZmluZ2VycHJpbnQ"}
                    Dim block As TextBlock = RightToLeftBlock(language)
                    KitBidi.SetText(block, "العنوان " & Mark(value))
                    Assert.Contains(value, VisualOrder(block))
                Next
            End Sub)
    End Sub

    <Fact>
    Public Sub Line_without_a_mark_is_plain_text_as_before()
        Sta.Run(
            Sub()
                Dim block As New TextBlock()
                KitBidi.SetText(block, "photo.jpg:42")
                Assert.Equal("photo.jpg:42", block.Text)

                KitBidi.SetText(block, "x " & Mark("host:1"))
                Assert.Equal("x host:1", KitBidi.ShownText(block))
                Assert.Equal(2, block.Inlines.Count)

                KitBidi.SetText(block, "plain again")
                Assert.Equal("plain again", block.Text)
                Assert.Equal("plain again", KitBidi.ShownText(block))
                Assert.Single(block.Inlines)
            End Sub)
    End Sub

    <Theory>
    <InlineData("2026-12-04 13:00", "2026-12-0413:00")>
    <InlineData("Shift+1 · Shift+2", "Shift+1·Shift+2")>
    <InlineData("_iN", "_iN")>
    <InlineData("current.log (845.2 KB)", "current.log(845.2KB)")>
    Public Sub Whole_value_line_reads_left_to_right_in_a_right_to_left_block(value As String, expected As String)
        Sta.Run(
            Sub()
                Dim block As TextBlock = RightToLeftBlock("ar-SA")
                KitBidi.SetText(block, value)
                Assert.Equal(expected, VisualOrder(block))
                Assert.Equal(value, KitBidi.ShownText(block))

                ' A line with an Arabic letter keeps the paragraph direction, and a left-to-right block keeps Text.
                Assert.False(KitBidi.IsWholeLeftToRight("التالية: 13:00"))
                Dim plain As New TextBlock()
                KitBidi.SetText(plain, value)
                Assert.Equal(value, plain.Text)
            End Sub)
    End Sub

    <Fact>
    Public Sub Marks_split_into_spans_and_never_stay_in_the_text()
        Assert.Equal("a b:1 c", KitBidi.Plain("a " & Mark("b:1") & " c"))
        Assert.Equal("", KitBidi.Plain(Nothing))

        ' A nested pair is one span, a stray closing mark is dropped, an unclosed mark reaches the end.
        Dim spans = KitBidi.Split(OpenMark & OpenMark & "x" & CloseMark & CloseMark & "y" & CloseMark & OpenMark & "z")
        Assert.Equal(New String() {"x|True", "y|False", "z|True"},
                     spans.Select(Function(s) s.Text & "|" & s.IsLeftToRight.ToString()).ToArray())
    End Sub

    <Fact>
    Public Sub Marked_value_box_is_selectable_and_holds_no_marks()
        Sta.Run(
            Sub()
                Dim box = Assert.IsType(Of RichTextBox)(KitBidi.ValueBox("x " & Mark("host:1")))
                Assert.True(box.IsReadOnly)
                box.SelectAll()
                Assert.Equal("x host:1", box.Selection.Text.TrimEnd())

                Dim plain = Assert.IsType(Of TextBox)(KitBidi.ValueBox("host:1"))
                Assert.Equal("host:1", plain.Text)
            End Sub)
    End Sub

    Private Shared Function Mark(value As String) As String
        Return OpenMark & value & CloseMark
    End Function

    Private Shared Function RightToLeftBlock(language As String) As TextBlock
        Return New TextBlock With {
            .FlowDirection = FlowDirection.RightToLeft,
            .Language = XmlLanguage.GetLanguage(language),
            .FontFamily = New FontFamily("Segoe UI")
        }
    End Function

    ''' <summary>The characters of a laid-out line from the left edge of the screen to the right one, without white
    ''' space and marks.</summary>
    Private Shared Function VisualOrder(block As TextBlock) As String
        Dim root As New Grid With {.FlowDirection = FlowDirection.LeftToRight}
        root.Children.Add(block)
        root.Measure(New Size(2000.0, 200.0))
        root.Arrange(New Rect(0.0, 0.0, 2000.0, 200.0))
        root.UpdateLayout()

        Dim toScreen As GeneralTransform = block.TransformToAncestor(root)
        Dim placed As New List(Of KeyValuePair(Of Double, Char))()
        For Each run As Run In block.Inlines.OfType(Of Run)().ToList()
            Dim text As String = run.Text
            For i As Integer = 0 To text.Length - 1
                Dim ch As Char = text(i)
                If Char.IsWhiteSpace(ch) OrElse ch = OpenMark OrElse ch = CloseMark Then Continue For
                Dim leading As Rect = run.ContentStart.GetPositionAtOffset(i, LogicalDirection.Forward).
                    GetCharacterRect(LogicalDirection.Forward)
                Dim trailing As Rect = run.ContentStart.GetPositionAtOffset(i + 1, LogicalDirection.Backward).
                    GetCharacterRect(LogicalDirection.Backward)
                Dim x As Double = toScreen.Transform(New Point((leading.X + trailing.X) / 2.0, leading.Y)).X
                placed.Add(New KeyValuePair(Of Double, Char)(x, ch))
            Next
        Next
        Return New String(placed.OrderBy(Function(p) p.Key).Select(Function(p) p.Value).ToArray())
    End Function

End Class
