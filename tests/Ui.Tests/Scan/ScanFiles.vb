Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.IO
Imports System.Text
Imports System.Text.RegularExpressions

Friend Structure ScanHit
    Friend Path As String
    Friend LineNumber As Integer
    Friend Member As String
    Friend Text As String
End Structure

Friend NotInheritable Class ScanFiles

    Private Shared ReadOnly MemberLambdaRx As New Regex(
        "\.([A-Za-z_][A-Za-z0-9_]*)\s*=\s*(?:Async\s+)?(Function|Sub)\s*\(",
        RegexOptions.Compiled Or RegexOptions.IgnoreCase)

    Private Sub New()
    End Sub

    ''' <summary>Repository-relative paths (forward slashes) under a folder, by extension, sorted.</summary>
    Friend Shared Function Under(folder As String, extension As String) As IReadOnlyList(Of String)
        Dim absDir As String = RepoRoot.Combine(folder)
        If Not Directory.Exists(absDir) Then Return Array.Empty(Of String)()

        Dim ext As String = If(extension.StartsWith("."c), extension, "." & extension)
        Dim rootLen As Integer = RepoRoot.Path.TrimEnd("\"c, "/"c).Length + 1
        Dim result As New List(Of String)()

        For Each f As String In Directory.GetFiles(absDir, "*" & ext, SearchOption.AllDirectories)
            Dim rel As String = f.Substring(rootLen).Replace("\"c, "/"c)
            If rel.Contains("/bin/", StringComparison.OrdinalIgnoreCase) OrElse
               rel.Contains("/obj/", StringComparison.OrdinalIgnoreCase) Then
                Continue For
            End If
            result.Add(rel)
        Next
        result.Sort(StringComparer.Ordinal)
        Return result
    End Function

    Friend Shared Function Lines(relativePath As String) As String()
        Dim full As String = RepoRoot.Combine(relativePath)
        If Not File.Exists(full) Then Return Array.Empty(Of String)()
        Return File.ReadAllLines(full)
    End Function

    ''' <summary>A VB line without its comment and with every string literal replaced by "".</summary>
    Friend Shared Function Code(line As String) As String
        If String.IsNullOrEmpty(line) Then Return ""
        Dim sb As New StringBuilder(line.Length)
        Dim i As Integer = 0
        Dim inStr As Boolean = False
        While i < line.Length
            Dim ch As Char = line(i)
            If inStr Then
                If ch = """"c Then
                    If i + 1 < line.Length AndAlso line(i + 1) = """"c Then
                        i += 2
                        Continue While
                    End If
                    inStr = False
                    sb.Append(""""c)
                End If
                i += 1
                Continue While
            End If

            If ch = """"c Then
                inStr = True
                sb.Append(""""c)
                i += 1
                Continue While
            End If
            If ch = "'"c Then
                Exit While
            End If
            If (ch = "R"c OrElse ch = "r"c) AndAlso i + 3 <= line.Length AndAlso
               (i = 0 OrElse Char.IsWhiteSpace(line(i - 1)) OrElse line(i - 1) = ":"c) AndAlso
               String.Compare(line, i, "REM", 0, 3, StringComparison.OrdinalIgnoreCase) = 0 AndAlso
               (i + 3 = line.Length OrElse Char.IsWhiteSpace(line(i + 3))) Then
                Exit While
            End If
            sb.Append(ch)
            i += 1
        End While
        Return sb.ToString()
    End Function

    ''' <summary>The string literals of a VB line (outside comments).</summary>
    Friend Shared Function Literals(line As String) As IReadOnlyList(Of String)
        Dim result As New List(Of String)()
        If String.IsNullOrEmpty(line) Then Return result
        Dim i As Integer = 0
        While i < line.Length
            Dim ch As Char = line(i)
            If ch = "'"c Then Exit While
            If (ch = "R"c OrElse ch = "r"c) AndAlso i + 3 <= line.Length AndAlso
               (i = 0 OrElse Char.IsWhiteSpace(line(i - 1)) OrElse line(i - 1) = ":"c) AndAlso
               String.Compare(line, i, "REM", 0, 3, StringComparison.OrdinalIgnoreCase) = 0 AndAlso
               (i + 3 = line.Length OrElse Char.IsWhiteSpace(line(i + 3))) Then
                Exit While
            End If
            If ch = """"c Then
                i += 1
                Dim sb As New StringBuilder()
                While i < line.Length
                    If line(i) = """"c Then
                        If i + 1 < line.Length AndAlso line(i + 1) = """"c Then
                            sb.Append(""""c)
                            i += 2
                        Else
                            i += 1
                            Exit While
                        End If
                    Else
                        sb.Append(line(i))
                        i += 1
                    End If
                End While
                result.Add(sb.ToString())
            Else
                i += 1
            End If
        End While
        Return result
    End Function

    ''' <summary>The bodies of lambdas assigned to a named member in an object initializer.</summary>
    Friend Shared Function LambdaBodies(lines As String(), memberNames As IEnumerable(Of String),
                                        Optional relativePath As String = "") As IReadOnlyList(Of ScanHit)
        Dim result As New List(Of ScanHit)()
        If lines Is Nothing OrElse lines.Length = 0 Then Return result
        Dim filter As HashSet(Of String) = Nothing
        If memberNames IsNot Nothing Then
            filter = New HashSet(Of String)(memberNames, StringComparer.OrdinalIgnoreCase)
        End If

        Dim i As Integer = 0
        While i < lines.Length
            Dim rawCode As String = Code(lines(i))
            Dim m As Match = MemberLambdaRx.Match(rawCode)
            If Not m.Success Then
                i += 1
                Continue While
            End If
            Dim member As String = m.Groups(1).Value
            Dim kind As String = m.Groups(2).Value
            If filter IsNot Nothing AndAlso Not filter.Contains(member) Then
                i += 1
                Continue While
            End If

            ' Find closing ')' of parameter list
            Dim openPos As Integer = m.Index + m.Length - 1
            Dim depth As Integer = 0
            Dim closePos As Integer = -1
            For p As Integer = openPos To rawCode.Length - 1
                If rawCode(p) = "("c Then
                    depth += 1
                ElseIf rawCode(p) = ")"c Then
                    depth -= 1
                    If depth = 0 Then
                        closePos = p
                        Exit For
                    End If
                End If
            Next

            Dim tail As String = If(closePos >= 0 AndAlso closePos + 1 < rawCode.Length, rawCode.Substring(closePos + 1).Trim(), "")
            Dim body As New StringBuilder()
            Dim startLine As Integer = i + 1

            If tail.Length > 0 AndAlso Not tail.StartsWith("_", StringComparison.Ordinal) Then
                ' Single-line lambda (or expression continuing across lines with trailing operators)
                body.AppendLine(tail)
                i += 1
            Else
                ' Multi-line lambda ending at End Function / End Sub
                Dim endMarker As String = "End " & kind
                Dim nest As Integer = 1
                Dim j As Integer = i + 1
                While j < lines.Length AndAlso nest > 0
                    Dim lc As String = Code(lines(j)).Trim()
                    If Regex.IsMatch(lc, "\b(?:Function|Sub)\s*\(", RegexOptions.IgnoreCase) AndAlso
                       Not Regex.IsMatch(lc, "\bEnd\s+(?:Function|Sub)\b", RegexOptions.IgnoreCase) Then
                        ' Check if multi-line nested lambda
                        Dim idxParen As Integer = lc.IndexOf("("c)
                        Dim subDepth As Integer = 0
                        Dim subClose As Integer = -1
                        For p As Integer = idxParen To lc.Length - 1
                            If lc(p) = "("c Then
                                subDepth += 1
                            ElseIf lc(p) = ")"c Then
                                subDepth -= 1
                                If subDepth = 0 Then
                                    subClose = p
                                    Exit For
                                End If
                            End If
                        Next
                        If subClose >= 0 AndAlso lc.Substring(subClose + 1).Trim().Length = 0 Then
                            nest += 1
                        End If
                    End If
                    If Regex.IsMatch(lc, "^End\s+(?:Function|Sub)\b", RegexOptions.IgnoreCase) Then
                        nest -= 1
                        If nest = 0 Then
                            j += 1
                            Exit While
                        End If
                    End If
                    body.AppendLine(lc)
                    j += 1
                End While
                i = j
            End If

            result.Add(New ScanHit With {
                .Path = relativePath,
                .LineNumber = startLine,
                .Member = member,
                .Text = body.ToString()
            })
        End While

        Return result
    End Function

    Friend Shared Function Line(scan As String, relativePath As String, lineNumber As Integer, message As String) As String
        Return $"{scan} {relativePath}:{lineNumber}: {message}"
    End Function

End Class
