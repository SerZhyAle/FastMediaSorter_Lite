#If Not NETFRAMEWORK Or DOCUMENT_PREVIEW_TESTS Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Threading

' Specification 277 section 5.1 item 4: the full-file search of a paged document. Every window of
' the file is read through a pager of its own, laid out exactly as the reader lays it out (the same
' tab width, the same dropped trailing line), and searched with the reader's own matcher, so a hit
' names the same window, line and column the reader shows. Literal search overlaps adjacent
' windows. Word and expression searches use bounded complete lines (MEDIA-VIEWER rule 8.9).
' Runs on the pool; the reader's pager is never touched. No WinForms reference;
' Main_Form.TextReader.vb starts it and shows the hits.

''' <summary>One hit of a full-file search: the window it is in and its place in that window's lines.</summary>
Public Structure TextFileHit
    Public ReadOnly Window As Integer
    Public ReadOnly Match As TextMatch

    Public Sub New(window As Integer, match As TextMatch)
        Me.Window = window
        Me.Match = match
    End Sub
End Structure

''' <summary>Everything the scan needs, captured on the UI thread.</summary>
Public NotInheritable Class TextFileSearchRequest
    Public Property SourcePath As String
    Public Property SourceEncoding As Encoding
    Public Property BomLength As Integer
    Public Property WindowBytes As Integer
    ''' <summary>The file size the reader's pager saw: a file of another size has other windows.</summary>
    Public Property ExpectedFileSize As Long
    Public Property TabWidth As Integer
    Public Property Query As String
    Public Property MatchCase As Boolean
    Public Property WholeWord As Boolean
    Public Property UseRegex As Boolean
End Class

''' <summary>What the scan found. <see cref="Problem"/> is Nothing for a complete scan, "limit" when it stopped at
''' <see cref="TextReaderLayout.MaxMatches"/> (the hits are the first ones), "timeout" or "pattern" when the regular
''' expression stopped it, "line-limit" for a continued line over the context budget, "changed" when the
''' file no longer has the size the reader saw.</summary>
Public NotInheritable Class TextFileSearchResult
    Public Property Hits As New List(Of TextFileHit)()
    Public Property Problem As String
    Public Property TotalWindows As Integer
End Class

Public Module TextFileSearch

    ' Maximum expanded characters held for a continued line, independent of file size.
    Friend Const MaxContextLineChars As Integer = 2 * TextFilePager.MaxWindowMb * 1048576
    Private ReadOnly LineEndCharacters As Char() = {ControlChars.Cr, ControlChars.Lf}

    Private Structure LinePart
        Public ReadOnly Window As Integer
        Public ReadOnly Line As Integer
        Public ReadOnly Start As Integer
        Public ReadOnly Length As Integer

        Public Sub New(window As Integer, line As Integer, start As Integer, length As Integer)
            Me.Window = window
            Me.Line = line
            Me.Start = start
            Me.Length = length
        End Sub
    End Structure

    ''' <summary>
    ''' Searches every window of the file in order and returns the hits in reading order (window, line, column).
    ''' A hit that crosses the cut inside a long line belongs to the window it starts in and reaches to that
    ''' window's end. <paramref name="progress"/> hears the number of windows done after each one. A cancellation
    ''' is checked between windows and ends the scan with <see cref="OperationCanceledException"/>.
    ''' </summary>
    Public Function Scan(request As TextFileSearchRequest, cancel As CancellationToken, progress As Action(Of Integer)) As TextFileSearchResult
        Return ScanCore(request, cancel, progress, Nothing)
    End Function

    ''' <summary>Contextual hits that start in the requested window, with the same coordinates as the full scan.</summary>
    Friend Function ScanWindow(request As TextFileSearchRequest, window As Integer, cancel As CancellationToken) As TextFileSearchResult
        Return ScanCore(request, cancel, Nothing, window)
    End Function

    Private Function ScanCore(request As TextFileSearchRequest, cancel As CancellationToken, progress As Action(Of Integer),
                              onlyWindow As Integer?) As TextFileSearchResult
        cancel.ThrowIfCancellationRequested()
        Dim result As New TextFileSearchResult()
        Dim pager As New TextFilePager(request.SourcePath, request.SourceEncoding, request.BomLength, request.WindowBytes,
                                      keepCutHistory:=False)
        result.TotalWindows = pager.TotalWindows
        If pager.FileSize <> request.ExpectedFileSize Then
            result.Problem = "changed"
            Return result
        End If
        If String.IsNullOrEmpty(request.Query) Then Return result
        If onlyWindow.HasValue OrElse request.WholeWord OrElse request.UseRegex Then
            ScanContextLines(request, pager, cancel, progress, onlyWindow, result)
        Else
            ScanLiteral(request, pager, cancel, progress, result)
        End If
        Return result
    End Function

    Private Sub ScanContextLines(request As TextFileSearchRequest, pager As TextFilePager, cancel As CancellationToken,
                                 progress As Action(Of Integer), onlyWindow As Integer?, result As TextFileSearchResult)
        Dim expression As Regex
        Try
            expression = TextReaderLayout.CreateSearchExpression(request.Query, request.MatchCase, request.WholeWord, request.UseRegex)
        Catch ex As ArgumentException
            result.Problem = "pattern"
            Return
        End Try

        Dim target As Integer = onlyWindow.GetValueOrDefault()
        If target < 0 OrElse target >= pager.TotalWindows Then Return
        Dim firstWindow As Integer = If(onlyWindow.HasValue, FindContextStart(pager, target, cancel), 0)
        If firstWindow < 0 Then
            result.Problem = "line-limit"
            Return
        End If

        Dim parts As New List(Of LinePart)()
        Dim joined As StringBuilder = Nothing
        Try
            For window As Integer = firstWindow To pager.TotalWindows - 1
                cancel.ThrowIfCancellationRequested()
                Dim raw As String = pager.ReadWindow(window)
                Dim isLast As Boolean = window = pager.TotalWindows - 1
                Dim continues As Boolean = Not isLast AndAlso EndsInsideLine(raw)
                Dim lines As String() = TextReaderLayout.BuildLines(raw, request.TabWidth, False, Not isLast).CopyLines
                For line As Integer = 0 To lines.Length - 1
                    cancel.ThrowIfCancellationRequested()
                    Dim continuesAfter As Boolean = continues AndAlso line = lines.Length - 1
                    ' Before the target only its leading continuation is needed.
                    If window < target AndAlso parts.Count = 0 AndAlso Not continuesAfter Then Continue For
                    Dim segment As String = lines(line)
                    Dim start As Integer = If(joined Is Nothing, 0, joined.Length)
                    parts.Add(New LinePart(window, line, start, segment.Length))
                    If continuesAfter OrElse joined IsNot Nothing Then
                        If segment.Length > MaxContextLineChars - start Then
                            result.Problem = "line-limit"
                            Return
                        End If
                        If joined Is Nothing Then joined = New StringBuilder()
                        joined.Append(segment)
                        If continuesAfter Then Continue For
                        segment = joined.ToString()
                        joined = Nothing
                    End If

                    AddContextMatches(segment, parts, expression, onlyWindow, cancel, result)
                    parts.Clear()
                    If result.Problem IsNot Nothing OrElse (onlyWindow.HasValue AndAlso window > target) Then Return
                Next
                If progress IsNot Nothing Then progress(window + 1)
                If onlyWindow.HasValue AndAlso window = target AndAlso parts.Count = 0 Then Return
            Next
        Catch ex As RegexMatchTimeoutException
            result.Problem = "timeout"
        End Try
    End Sub

    ' Find the start of the target's first logical line without scanning unrelated earlier lines.
    Private Function FindContextStart(pager As TextFilePager, target As Integer, cancel As CancellationToken) As Integer
        Dim chars As Long = 0
        For window As Integer = target - 1 To 0 Step -1
            cancel.ThrowIfCancellationRequested()
            Dim raw As String = pager.ReadWindow(window)
            If Not EndsInsideLine(raw) Then Return window + 1
            If raw.IndexOfAny(LineEndCharacters) >= 0 Then Return window
            chars += raw.Length
            If chars > MaxContextLineChars Then Return -1
        Next
        Return 0
    End Function

    Private Sub AddContextMatches(text As String, parts As List(Of LinePart), expression As Regex, onlyWindow As Integer?,
                                  cancel As CancellationToken, result As TextFileSearchResult)
        If text.Length = 0 Then Return
        Dim partIndex As Integer = 0
        Dim hit As Match = expression.Match(text)
        While hit.Success
            cancel.ThrowIfCancellationRequested()
            If hit.Length > 0 Then
                While hit.Index >= parts(partIndex).Start + parts(partIndex).Length
                    partIndex += 1
                End While
                Dim part As LinePart = parts(partIndex)
                If onlyWindow.HasValue AndAlso part.Window > onlyWindow.Value Then Return
                If Not onlyWindow.HasValue OrElse part.Window = onlyWindow.Value Then
                    Dim column As Integer = hit.Index - part.Start
                    result.Hits.Add(New TextFileHit(part.Window, New TextMatch(part.Line, column, Math.Min(hit.Length, part.Length - column))))
                    If result.Hits.Count = TextReaderLayout.MaxMatches Then
                        result.Problem = "limit"
                        Return
                    End If
                End If
            End If
            hit = hit.NextMatch()
        End While
    End Sub

    Private Sub ScanLiteral(request As TextFileSearchRequest, pager As TextFilePager, cancel As CancellationToken,
                            progress As Action(Of Integer), result As TextFileSearchResult)
        Dim current As String = pager.ReadWindow(0)
        ' Columns of this window's first line that a hit from the window before has already taken.
        Dim carried As Integer = 0
        For window As Integer = 0 To pager.TotalWindows - 1
            cancel.ThrowIfCancellationRequested()
            Dim isLast As Boolean = window = pager.TotalWindows - 1
            Dim following As String = If(isLast, Nothing, pager.ReadWindow(window + 1))
            Dim lines As TextReaderLines = TextReaderLayout.BuildLines(current, request.TabWidth, False, Not isLast)
            Dim problem As String = Nothing
            Dim matches As List(Of TextMatch) = TextReaderLayout.FindMatches(lines.CopyLines, request.Query,
                request.MatchCase, False, False, problem, carried)
            Dim firstLineStart As Integer = carried
            carried = 0
            If problem Is Nothing AndAlso Not isLast AndAlso EndsInsideLine(current) Then
                carried = AddCrossingMatches(request, lines.CopyLines, firstLineStart, following, matches)
            End If
            current = following
            Dim taken As Integer = Math.Min(TextReaderLayout.MaxMatches - result.Hits.Count, matches.Count)
            For i As Integer = 0 To taken - 1
                result.Hits.Add(New TextFileHit(window, matches(i)))
            Next
            ' Full: the hits are the first ones whenever anything could still follow.
            If result.Hits.Count >= TextReaderLayout.MaxMatches AndAlso
               (matches.Count > taken OrElse problem = "limit" OrElse window < pager.TotalWindows - 1) Then
                result.Problem = "limit"
                Return
            End If
            If problem IsNot Nothing Then
                result.Problem = problem
                Return
            End If
            If progress IsNot Nothing Then progress(window + 1)
        Next
    End Sub

    Private Function EndsInsideLine(windowText As String) As Boolean
        If windowText.Length = 0 Then Return False
        Dim tail As Char = windowText(windowText.Length - 1)
        Return tail <> ControlChars.Cr AndAlso tail <> ControlChars.Lf
    End Function

    ''' <summary>
    ''' The hits of the line a cut runs through: the end of this window's last line joined to the start of the
    ''' following window's first line, searched with the same matcher from where the last hit of that line ended.
    ''' A hit that starts in this window is added to <paramref name="matches"/>, as long as the window reaches;
    ''' the result is how many columns of the following line the added hits take.
    ''' </summary>
    Private Function AddCrossingMatches(request As TextFileSearchRequest, lines As String(), firstLineStart As Integer,
                                        following As String, matches As List(Of TextMatch)) As Integer
        Dim index As Integer = lines.Length - 1
        Dim line As String = lines(index)
        Dim reach As Integer = request.Query.Length - 1
        Dim searched As Integer = If(index = 0, firstLineStart, 0)
        If matches.Count > 0 AndAlso matches(matches.Count - 1).Line = index Then
            searched = matches(matches.Count - 1).Column + matches(matches.Count - 1).Length
        End If
        Dim start As Integer = Math.Max(searched, line.Length - reach)
        If start >= line.Length Then Return 0

        Dim before As String = line.Substring(start)
        Dim joined As String = before & StartOfFirstLine(following, request.TabWidth, reach)
        Dim jointProblem As String = Nothing
        Dim found As List(Of TextMatch) = TextReaderLayout.FindMatches(New String() {joined}, request.Query,
            request.MatchCase, False, False, jointProblem)
        Dim carried As Integer = 0
        For Each hit As TextMatch In found
            ' From here on the hits start in the following window, which finds them itself.
            If hit.Column >= before.Length Then Exit For
            matches.Add(New TextMatch(index, start + hit.Column, Math.Min(hit.Length, before.Length - hit.Column)))
            carried = Math.Max(0, hit.Column + hit.Length - before.Length)
        Next
        Return carried
    End Function

    ''' <summary>The start of a window's first line as the reader shows it (tabs expanded), at most
    ''' <paramref name="count"/> characters.</summary>
    Private Function StartOfFirstLine(windowText As String, tabWidth As Integer, count As Integer) As String
        Dim limit As Integer = Math.Min(windowText.Length, count)
        Dim ending As Integer = windowText.IndexOfAny(LineEndCharacters, 0, limit)
        Dim copy As String = Nothing
        Dim display As String = Nothing
        TextReaderLayout.ExpandLine(windowText.Substring(0, If(ending < 0, limit, ending)), Math.Max(1, tabWidth), False,
            copy, display)
        Return If(copy.Length > count, copy.Substring(0, count), copy)
    End Function

    ''' <summary>The hits of one window as the reader's in-window matches, and the index of the first of them in
    ''' <paramref name="hits"/> (-1 when the window has none).</summary>
    Public Function WindowMatches(hits As IList(Of TextFileHit), window As Integer, ByRef firstIndex As Integer) As List(Of TextMatch)
        Dim matches As New List(Of TextMatch)()
        firstIndex = -1
        If hits Is Nothing OrElse hits.Count = 0 Then Return matches
        Dim low As Integer = 0
        Dim high As Integer = hits.Count
        While low < high
            Dim middle As Integer = (low + high) \ 2
            If hits(middle).Window < window Then low = middle + 1 Else high = middle
        End While
        Dim i As Integer = low
        While i < hits.Count AndAlso hits(i).Window = window
            matches.Add(hits(i).Match)
            i += 1
        End While
        If matches.Count > 0 Then firstIndex = low
        Return matches
    End Function

    ''' <summary>
    ''' The next or previous hit. From a hit in the window on screen it steps by one, wrapping round; otherwise
    ''' (the reader moved to another window since) it starts at the reading position - forward the first hit at
    ''' or after <paramref name="line"/> of <paramref name="window"/>, backward the last one before it - wrapping
    ''' round too. -1 when there are no hits.
    ''' </summary>
    Public Function StepFrom(hits As IList(Of TextFileHit), current As Integer, window As Integer, line As Integer,
                             forward As Boolean) As Integer
        If hits Is Nothing OrElse hits.Count = 0 Then Return -1
        If current >= 0 AndAlso current < hits.Count AndAlso hits(current).Window = window Then
            Return TextReaderLayout.StepMatch(hits.Count, current, forward)
        End If
        If forward Then
            For i As Integer = 0 To hits.Count - 1
                If hits(i).Window > window OrElse (hits(i).Window = window AndAlso hits(i).Match.Line >= line) Then Return i
            Next
            Return 0
        End If
        For i As Integer = hits.Count - 1 To 0 Step -1
            If hits(i).Window < window OrElse (hits(i).Window = window AndAlso hits(i).Match.Line < line) Then Return i
        Next
        Return hits.Count - 1
    End Function

End Module
#End If
