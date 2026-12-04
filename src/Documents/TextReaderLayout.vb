#If Not NETFRAMEWORK Or DOCUMENT_PREVIEW_TESTS Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.Text
Imports System.Text.RegularExpressions

' Specification 277 sections 4.2 and 5.1: the pure half of the full text reader - how a decoded
' window becomes lines, what is drawn for them, the reader palette and the in-memory search.
' No WinForms reference; Main_Form.TextReader.vb only measures and paints what this returns.

''' <summary>One search hit: a logical line of the window and a column range in its expanded text.</summary>
Public Structure TextMatch
    Public ReadOnly Line As Integer
    Public ReadOnly Column As Integer
    Public ReadOnly Length As Integer

    Public Sub New(line As Integer, column As Integer, length As Integer)
        Me.Line = line
        Me.Column = column
        Me.Length = length
    End Sub
End Structure

''' <summary>What a highlighted span is (P3.8, `TextSyntaxHighlighter`). The highlighter only says which kind a
''' stretch of a line is; the colour of a kind is decided here, in <see cref="TextReaderPalette"/>, per theme.
''' The values index the palette's token table, so a new kind goes at the end.</summary>
Public Enum TextTokenKind
    ''' <summary>A property name, an attribute, an INI or YAML key, a link text.</summary>
    Key = 0
    ''' <summary>A string value, a code span or a fenced code line.</summary>
    StringValue = 1
    ''' <summary>A number or a timestamp.</summary>
    Number = 2
    ''' <summary>true / false / null, a tag name, a list marker, a log level of no concern.</summary>
    Keyword = 3
    ''' <summary>A comment, a link address, a stack-trace frame.</summary>
    Comment = 4
    ''' <summary>A Markdown heading or an INI section header.</summary>
    Heading = 5
    ''' <summary>A log level of an error or worse.</summary>
    ErrorLevel = 6
    ''' <summary>A log level of a warning.</summary>
    WarningLevel = 7
End Enum

''' <summary>The colours of one reader theme: the surface, the text and the dimmer ink of the gutter and the
''' status line, and one ink per <see cref="TextTokenKind"/>. The one table of reader colours (section 4.2,
''' `TextTheme`).</summary>
Public Structure TextReaderPalette
    Public ReadOnly Back As Color
    Public ReadOnly Ink As Color
    Public ReadOnly Muted As Color
    Private ReadOnly tokens As Color()

    Public Sub New(back As Color, ink As Color, muted As Color)
        Me.Back = back
        Me.Ink = ink
        Me.Muted = muted
        Me.tokens = Nothing
    End Sub

    ''' <summary>A palette with a token table: one ink per <see cref="TextTokenKind"/>, in the enum's order.</summary>
    Public Sub New(back As Color, ink As Color, muted As Color, tokenInks As Color())
        Me.Back = back
        Me.Ink = ink
        Me.Muted = muted
        Me.tokens = tokenInks
    End Sub

    ''' <summary>The ink of a token kind; the plain ink when the palette has no table or no entry for it.</summary>
    Public Function TokenInk(kind As TextTokenKind) As Color
        Dim index As Integer = CInt(kind)
        If tokens Is Nothing OrElse index < 0 OrElse index >= tokens.Length Then Return Ink
        Return tokens(index)
    End Function
End Structure

''' <summary>The lines of one window: what a copy takes (tabs expanded) and what is drawn (the same text with
''' the whitespace markers in place). Both arrays have the same length line by line and character by
''' character, so a column means the same place in either.</summary>
Public NotInheritable Class TextReaderLines
    Public Property CopyLines As String()
    Public Property DisplayLines As String()
    ''' <summary>Line terminators inside the window: what the next window's first line number adds.</summary>
    Public Property Terminators As Integer
End Class

Public Module TextReaderLayout

    Public Const SpaceMarker As Char = ChrW(&HB7)
    Public Const TabMarker As Char = ChrW(&H2192)
    Public Const LineEndMarker As String = ChrW(&HB6)
    ''' <summary>A line longer than this is cut into rows even without word wrap: one drawn string stays bounded.</summary>
    Public Const MaxUnwrappedRowChars As Integer = 4096
    ''' <summary>The search stops counting here; the count says so.</summary>
    Public Const MaxMatches As Integer = 100000
    Public ReadOnly RegexTimeout As TimeSpan = TimeSpan.FromSeconds(1)

    ''' <summary>
    ''' Splits a decoded window on CR, LF and CRLF, expands tabs to <paramref name="tabWidth"/> columns and,
    ''' when <paramref name="markWhitespace"/> is on, draws spaces as a middle dot and a tab as an arrow
    ''' followed by its padding. <paramref name="dropTrailingEmpty"/> drops the empty piece after a final line
    ''' break - set for every window but the last, whose next window starts on that line.
    ''' </summary>
    Public Function BuildLines(text As String, tabWidth As Integer, markWhitespace As Boolean,
                               dropTrailingEmpty As Boolean) As TextReaderLines
        Dim width As Integer = Math.Max(1, tabWidth)
        Dim copyLines As New List(Of String)()
        Dim displayLines As New List(Of String)()
        Dim terminators As Integer = 0
        Dim source As String = If(text, "")
        Dim start As Integer = 0
        Dim i As Integer = 0
        While i <= source.Length
            Dim atEnd As Boolean = i = source.Length
            Dim c As Char = If(atEnd, ControlChars.NullChar, source(i))
            If atEnd OrElse c = ControlChars.Cr OrElse c = ControlChars.Lf Then
                Dim raw As String = source.Substring(start, i - start)
                Dim copy As String = Nothing
                Dim display As String = Nothing
                ExpandLine(raw, width, markWhitespace, copy, display)
                copyLines.Add(copy)
                displayLines.Add(display)
                If atEnd Then Exit While
                terminators += 1
                If c = ControlChars.Cr AndAlso i + 1 < source.Length AndAlso source(i + 1) = ControlChars.Lf Then i += 1
                start = i + 1
            End If
            i += 1
        End While
        If dropTrailingEmpty AndAlso copyLines.Count > 1 AndAlso copyLines(copyLines.Count - 1).Length = 0 Then
            copyLines.RemoveAt(copyLines.Count - 1)
            displayLines.RemoveAt(displayLines.Count - 1)
        End If
        Return New TextReaderLines With {
            .CopyLines = copyLines.ToArray(),
            .DisplayLines = displayLines.ToArray(),
            .Terminators = terminators
        }
    End Function

    ''' <summary>One line: tabs to the next multiple of the tab width. The copy keeps spaces; the drawn text
    ''' carries the markers in the same columns.</summary>
    Public Sub ExpandLine(raw As String, tabWidth As Integer, markWhitespace As Boolean,
                          ByRef copy As String, ByRef display As String)
        If raw.IndexOf(ControlChars.Tab) < 0 Then
            copy = raw
            display = If(markWhitespace, raw.Replace(" "c, SpaceMarker), raw)
            Return
        End If
        Dim copyText As New StringBuilder(raw.Length + 16)
        Dim displayText As New StringBuilder(raw.Length + 16)
        For Each c As Char In raw
            If c = ControlChars.Tab Then
                Dim pad As Integer = tabWidth - (copyText.Length Mod tabWidth)
                copyText.Append(" "c, pad)
                If markWhitespace Then
                    displayText.Append(TabMarker)
                    If pad > 1 Then displayText.Append(" "c, pad - 1)
                Else
                    displayText.Append(" "c, pad)
                End If
            Else
                copyText.Append(c)
                displayText.Append(If(markWhitespace AndAlso c = " "c, SpaceMarker, c))
            End If
        Next
        copy = copyText.ToString()
        display = displayText.ToString()
    End Sub

    ''' <summary>The reader palette of a stored `TextTheme`; "system" follows the viewer's own scheme, which
    ''' the caller passes as its surface colour and ink.</summary>
    Public Function Palette(theme As String, systemBack As Color, systemInk As Color) As TextReaderPalette
        Select Case theme
            Case "light"
                Return New TextReaderPalette(Color.FromArgb(250, 250, 250), Color.FromArgb(32, 32, 32), Color.FromArgb(118, 118, 118), LightTokenInks)
            Case "dark"
                Return New TextReaderPalette(Color.FromArgb(30, 30, 30), Color.FromArgb(220, 220, 220), Color.FromArgb(140, 140, 140), DarkTokenInks)
            Case "sepia"
                Return New TextReaderPalette(Color.FromArgb(244, 236, 216), Color.FromArgb(91, 70, 54), Color.FromArgb(140, 118, 96), SepiaTokenInks)
            Case "black"
                Return New TextReaderPalette(Color.Black, Color.FromArgb(204, 204, 204), Color.FromArgb(128, 128, 128), DarkTokenInks)
            Case Else
                Return New TextReaderPalette(systemBack, systemInk, Color.FromArgb(150, systemInk), SystemTokenInks(systemBack))
        End Select
    End Function

    ' --- token inks (P3.8) --------------------------------------------------------------------------
    ' One ink per TextTokenKind, in the enum's order: Key, StringValue, Number, Keyword, Comment, Heading,
    ' ErrorLevel, WarningLevel. Each set is at 4.5 : 1 or better against the surface it belongs to
    ' (TextSyntaxHighlighterTests holds it for all five themes, by name).

    ''' <summary>The contrast a token ink must keep against its surface (WCAG AA for text).</summary>
    Public Const TokenContrastFloor As Double = 4.5R

    Private ReadOnly LightTokenInks As Color() = {
        Color.FromArgb(0, 90, 170), Color.FromArgb(163, 21, 21), Color.FromArgb(0, 110, 70), Color.FromArgb(135, 40, 170),
        Color.FromArgb(80, 110, 60), Color.FromArgb(150, 60, 0), Color.FromArgb(190, 0, 0), Color.FromArgb(140, 85, 0)}

    ''' <summary>For both dark surfaces: the near-black "dark" and the pure black.</summary>
    Private ReadOnly DarkTokenInks As Color() = {
        Color.FromArgb(86, 156, 214), Color.FromArgb(206, 145, 120), Color.FromArgb(181, 206, 168), Color.FromArgb(197, 134, 192),
        Color.FromArgb(106, 153, 85), Color.FromArgb(220, 220, 170), Color.FromArgb(244, 135, 113), Color.FromArgb(220, 180, 80)}

    Private ReadOnly SepiaTokenInks As Color() = {
        Color.FromArgb(0, 70, 140), Color.FromArgb(140, 40, 20), Color.FromArgb(20, 95, 50), Color.FromArgb(115, 40, 140),
        Color.FromArgb(85, 105, 55), Color.FromArgb(125, 60, 0), Color.FromArgb(165, 20, 20), Color.FromArgb(120, 72, 0)}

    ''' <summary>The "system" theme follows the viewer's own surface, which is pure white or pure black; any other
    ''' surface still gets the light or the dark set pulled to <see cref="TokenContrastFloor"/>.</summary>
    Private Function SystemTokenInks(back As Color) As Color()
        If back.ToArgb() = Color.White.ToArgb() Then Return LightTokenInks
        If back.ToArgb() = Color.Black.ToArgb() Then Return DarkTokenInks
        Dim source As Color() = If(TokenLuminance(back) > 0.179R, LightTokenInks, DarkTokenInks)
        Dim result(source.Length - 1) As Color
        For i As Integer = 0 To source.Length - 1
            result(i) = EnsureTokenContrast(source(i), back, TokenContrastFloor)
        Next
        Return result
    End Function

    ' The names carry "Token": Utils (a Module of the same namespace) already owns RelativeLuminance and
    ' ContrastRatio, and a second module member of the same name would make every unqualified call ambiguous.

    ''' <summary>WCAG relative luminance of a colour (alpha ignored).</summary>
    Public Function TokenLuminance(c As Color) As Double
        Return 0.2126R * SrgbLinear(c.R) + 0.7152R * SrgbLinear(c.G) + 0.0722R * SrgbLinear(c.B)
    End Function

    Private Function SrgbLinear(channel As Byte) As Double
        Dim v As Double = channel / 255.0R
        Return If(v <= 0.04045R, v / 12.92R, Math.Pow((v + 0.055R) / 1.055R, 2.4R))
    End Function

    ''' <summary>WCAG contrast ratio of two colours, 1 to 21, whichever order.</summary>
    Public Function TokenContrast(a As Color, b As Color) As Double
        Dim la As Double = TokenLuminance(a)
        Dim lb As Double = TokenLuminance(b)
        Return (Math.Max(la, lb) + 0.05R) / (Math.Min(la, lb) + 0.05R)
    End Function

    ''' <summary>The ink itself when it already reads at <paramref name="minimum"/> on the surface, else the ink
    ''' blended towards whichever of black and white contrasts more, in twentieths, up to that colour (which
    ''' reads at 4.58 : 1 on any surface at worst).</summary>
    Public Function EnsureTokenContrast(ink As Color, back As Color, minimum As Double) As Color
        If TokenContrast(ink, back) >= minimum Then Return ink
        Dim target As Color = If(TokenContrast(Color.Black, back) >= TokenContrast(Color.White, back), Color.Black, Color.White)
        For stepIndex As Integer = 1 To 19
            Dim t As Double = stepIndex / 20.0R
            ' Channels are Bytes: widen before subtracting, or a darker target overflows.
            Dim candidate As Color = Color.FromArgb(
                CInt(CInt(ink.R) + (CInt(target.R) - CInt(ink.R)) * t),
                CInt(CInt(ink.G) + (CInt(target.G) - CInt(ink.G)) * t),
                CInt(CInt(ink.B) + (CInt(target.B) - CInt(ink.B)) * t))
            If TokenContrast(candidate, back) >= minimum Then Return candidate
        Next
        Return target
    End Function

    ''' <summary>The tint under a search hit; the current hit is stronger. Translucent like the selection band,
    ''' so the theme's ink stays readable on it.</summary>
    Public Function MatchBandColor(isCurrent As Boolean) As Color
        Return If(isCurrent, Color.FromArgb(150, 255, 150, 0), Color.FromArgb(80, 255, 200, 0))
    End Function

    ''' <summary>Digits the gutter needs for the largest line number on screen.</summary>
    Public Function GutterDigits(lastLineNumber As Long) As Integer
        Return Math.Max(2, Math.Max(1L, lastLineNumber).ToString(Globalization.CultureInfo.InvariantCulture).Length)
    End Function

    ''' <summary>
    ''' Every hit of <paramref name="query"/> in the lines, in reading order. Literal by default; a regular
    ''' expression only when <paramref name="useRegex"/>, bounded by <see cref="RegexTimeout"/> per line. An
    ''' invalid pattern or a timeout ends the search with what was found and sets <paramref name="problem"/>.
    ''' Hits never overlap and an empty hit is skipped. <paramref name="firstLineStart"/> is the column of the
    ''' first line the search starts at; a word or lookbehind test still sees the text before it.
    ''' </summary>
    Public Function FindMatches(lines As String(), query As String, matchCase As Boolean, wholeWord As Boolean,
                                useRegex As Boolean, ByRef problem As String,
                                Optional firstLineStart As Integer = 0) As List(Of TextMatch)
        problem = Nothing
        Dim matches As New List(Of TextMatch)()
        If lines Is Nothing OrElse String.IsNullOrEmpty(query) Then Return matches
        If useRegex OrElse wholeWord Then
            Dim expression As Regex
            Try
                expression = CreateSearchExpression(query, matchCase, wholeWord, useRegex)
            Catch ex As ArgumentException
                problem = "pattern"
                Return matches
            End Try
            For line As Integer = 0 To lines.Length - 1
                Try
                    Dim hit As Match = expression.Match(lines(line), SearchStart(lines(line), line, firstLineStart))
                    While hit.Success
                        If hit.Length > 0 Then
                            matches.Add(New TextMatch(line, hit.Index, hit.Length))
                            If matches.Count >= MaxMatches Then
                                problem = "limit"
                                Return matches
                            End If
                        End If
                        hit = hit.NextMatch()
                    End While
                Catch ex As RegexMatchTimeoutException
                    problem = "timeout"
                    Return matches
                End Try
            Next
            Return matches
        End If

        Dim comparison As StringComparison = If(matchCase, StringComparison.Ordinal, StringComparison.OrdinalIgnoreCase)
        For line As Integer = 0 To lines.Length - 1
            Dim text As String = lines(line)
            Dim index As Integer = text.IndexOf(query, SearchStart(text, line, firstLineStart), comparison)
            While index >= 0
                matches.Add(New TextMatch(line, index, query.Length))
                If matches.Count >= MaxMatches Then
                    problem = "limit"
                    Return matches
                End If
                index = text.IndexOf(query, index + query.Length, comparison)
            End While
        Next
        Return matches
    End Function

    Friend Function CreateSearchExpression(query As String, matchCase As Boolean, wholeWord As Boolean,
                                           useRegex As Boolean) As Regex
        Dim pattern As String = If(useRegex, query, Regex.Escape(query))
        If wholeWord Then pattern = "(?<![\p{L}\p{N}_])(?:" & pattern & ")(?![\p{L}\p{N}_])"
        Dim options As RegexOptions = RegexOptions.CultureInvariant
        If Not matchCase Then options = options Or RegexOptions.IgnoreCase
        Return New Regex(pattern, options, RegexTimeout)
    End Function

    Private Function SearchStart(text As String, line As Integer, firstLineStart As Integer) As Integer
        Return If(line = 0, Math.Min(Math.Max(0, firstLineStart), text.Length), 0)
    End Function

    ''' <summary>The first hit at or after a line, for a new search that starts where the reader is; wraps to
    ''' the first hit. -1 when there is none.</summary>
    Public Function FirstMatchFrom(matches As IList(Of TextMatch), line As Integer) As Integer
        If matches Is Nothing OrElse matches.Count = 0 Then Return -1
        For i As Integer = 0 To matches.Count - 1
            If matches(i).Line >= line Then Return i
        Next
        Return 0
    End Function

    ''' <summary>The next or previous hit index, wrapping round.</summary>
    Public Function StepMatch(count As Integer, current As Integer, forward As Boolean) As Integer
        If count <= 0 Then Return -1
        If current < 0 Then Return If(forward, 0, count - 1)
        If forward Then Return (current + 1) Mod count
        Return (current - 1 + count) Mod count
    End Function

    ''' <summary>The code page a binary file is shown in (section 4.1): one byte is one character.</summary>
    Public Const BinaryViewCodePage As Integer = 28591

    ''' <summary>A binary file on screen (section 4.1): every control character becomes a visible sign of the same length, so
    ''' nothing draws as nothing, no NUL ends a drawn string and a column stays where it was. Tabs and line ends keep their work.</summary>
    Public Function EscapeControlCharacters(text As String) As String
        If String.IsNullOrEmpty(text) Then Return text
        Dim characters As Char() = text.ToCharArray()
        For index As Integer = 0 To characters.Length - 1
            Dim code As Integer = Convert.ToInt32(characters(index))
            If code = 9 OrElse code = 10 OrElse code = 13 Then Continue For
            If code < 32 Then
                characters(index) = Convert.ToChar(&H2400 + code)
            ElseIf code = 127 Then
                characters(index) = Convert.ToChar(&H2421)
            ElseIf code >= 128 AndAlso code < 160 Then
                characters(index) = Convert.ToChar(&HB7)
            End If
        Next
        Return New String(characters)
    End Function

    ''' <summary>The encoding's short name for the status line: UTF-8, UTF-16 LE, windows-1251, ..</summary>
    Public Function EncodingName(encoding As Encoding, hasBom As Boolean) As String
        If encoding Is Nothing Then Return ""
        Dim name As String
        Select Case encoding.CodePage
            Case 65001 : name = "UTF-8"
            Case 1200 : name = "UTF-16 LE"
            Case 1201 : name = "UTF-16 BE"
            Case 12000 : name = "UTF-32 LE"
            Case 12001 : name = "UTF-32 BE"
            Case Else : name = encoding.WebName
        End Select
        Return If(hasBom, name & " BOM", name)
    End Function

    ''' <summary>The terminator name for the status line; empty for a window without one. Mixed is a word the
    ''' caller translates, so it is not named here.</summary>
    Public Function LineEndingName(kind As LineEndingKind) As String
        Select Case kind
            Case LineEndingKind.Crlf : Return "CRLF"
            Case LineEndingKind.Lf : Return "LF"
            Case LineEndingKind.Cr : Return "CR"
            Case Else : Return ""
        End Select
    End Function

    ''' <summary>
    ''' The characters of <paramref name="line"/> from <paramref name="start"/> that fit into
    ''' <paramref name="width"/> pixels, cut after the last space when the line goes on, never between a
    ''' surrogate pair. At least one character, so a too narrow surface still makes progress.
    ''' </summary>
    Public Function FitRow(line As String, start As Integer, width As Integer, charWidth As Func(Of String, Integer, Integer)) As Integer
        Dim used As Integer = 0
        Dim count As Integer = 0
        Dim i As Integer = start
        While i < line.Length
            Dim units As Integer = If(Char.IsHighSurrogate(line(i)) AndAlso i + 1 < line.Length, 2, 1)
            Dim w As Integer = charWidth(line, i)
            If count > 0 AndAlso used + w > width Then Exit While
            used += w
            count += units
            i += units
        End While
        If start + count < line.Length Then
            Dim space As Integer = line.LastIndexOf(" "c, start + count - 1, count)
            If space > start Then count = space - start + 1
        End If
        Return Math.Max(1, count)
    End Function

End Module
#End If
