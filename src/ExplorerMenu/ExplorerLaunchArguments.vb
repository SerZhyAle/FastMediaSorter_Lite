#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq

''' <summary>
''' Strict validation and normalization of incoming Windows Explorer context-menu arguments (FMSWIN-0518).
''' </summary>
Public Module ExplorerLaunchArguments

    Public Const ConvertDocumentCommandPrefix As String = "::fms-convert-document::"

    Private ReadOnly RefusedConvertExtensions As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
        ".fd-sec", ".zip", ".cbz", ".7z", ".rar", ".cbr"
    }

    ''' <summary>
    ''' Repairs Windows Explorer's trailing-quote artifact on a drive root (for example <c>C:"</c> passed from
    ''' <c>"%1"</c> or <c>"%V"</c> when Explorer expands <c>C:\</c>) and returns the same string when not applicable.
    ''' </summary>
    Public Function RepairDriveRootQuote(raw As String) As String
        If String.IsNullOrWhiteSpace(raw) Then Return If(raw, String.Empty)
        Dim trimmed As String = raw.Trim()
        If trimmed.Length = 3 AndAlso IsAsciiLetter(trimmed(0)) AndAlso trimmed(1) = ":"c AndAlso trimmed(2) = """"c Then
            Return trimmed.Substring(0, 2) & "\"
        End If
        Return raw
    End Function

    ''' <summary>
    ''' Validates and canonicalizes a local drive or UNC path received from an Explorer verb.
    ''' Rejects device paths, wildcards, control characters, malformed UNC shares, and parent-traversal segments.
    ''' </summary>
    Public Function NormalizeExplorerPath(raw As String) As String
        If String.IsNullOrWhiteSpace(raw) Then Return String.Empty
        Dim pathText As String = raw.Trim()

        If pathText.Length >= 2 AndAlso pathText(0) = """"c AndAlso pathText(pathText.Length - 1) = """"c Then
            pathText = pathText.Substring(1, pathText.Length - 2).Trim()
        End If
        pathText = RepairDriveRootQuote(pathText).Trim()
        If pathText.Length = 0 Then Return String.Empty

        If pathText.StartsWith("\\?\", StringComparison.Ordinal) OrElse pathText.StartsWith("\\.\", StringComparison.Ordinal) Then
            Return String.Empty
        End If
        If pathText.IndexOfAny(New Char() {"*"c, "?"c, "<"c, ">"c, "|"c, """"c}) >= 0 Then
            Return String.Empty
        End If
        If pathText.Any(Function(c) Char.IsControl(c)) Then
            Return String.Empty
        End If

        Dim isDrive As Boolean = pathText.Length >= 3 AndAlso IsAsciiLetter(pathText(0)) AndAlso
                                 pathText(1) = ":"c AndAlso (pathText(2) = "\"c OrElse pathText(2) = "/"c)
        Dim isUnc As Boolean = pathText.StartsWith("\\", StringComparison.Ordinal) AndAlso pathText.Length > 2 AndAlso pathText(2) <> "\"c
        If Not isDrive AndAlso Not isUnc Then Return String.Empty
        If pathText.IndexOf(":"c, If(isDrive, 2, 0)) >= 0 Then Return String.Empty

        If isUnc Then
            Dim uncParts As String() = pathText.Substring(2).Split(New Char() {"\"c, "/"c}, StringSplitOptions.RemoveEmptyEntries)
            If uncParts.Length < 2 Then Return String.Empty
        End If

        For Each segment As String In pathText.Split("\"c, "/"c)
            If segment = ".." Then Return String.Empty
        Next

        Try
            Dim full As String = System.IO.Path.GetFullPath(pathText)
            Dim root As String = System.IO.Path.GetPathRoot(full)
            If Not String.IsNullOrEmpty(root) AndAlso full.Length > root.Length Then
                full = full.TrimEnd("\"c)
            End If
            Return full
        Catch
            Return String.Empty
        End Try
    End Function

    ''' <summary>
    ''' Parses <c>::fms-convert-document::&lt;path&gt;</c> into a validated canonical path, refusing empty paths,
    ''' secure containers (<c>.fd-sec</c>), and archive containers.
    ''' </summary>
    Public Function TryParseConvertDocument(raw As String, ByRef canonicalPath As String) As Boolean
        canonicalPath = String.Empty
        If String.IsNullOrWhiteSpace(raw) Then Return False
        Dim trimmed As String = raw.Trim()
        If Not trimmed.StartsWith(ConvertDocumentCommandPrefix, StringComparison.Ordinal) Then Return False

        Dim payload As String = trimmed.Substring(ConvertDocumentCommandPrefix.Length)
        Dim normalized As String = NormalizeExplorerPath(payload)
        If normalized.Length = 0 Then Return False

        Dim ext As String = System.IO.Path.GetExtension(normalized)
        If String.IsNullOrEmpty(ext) OrElse RefusedConvertExtensions.Contains(ext) Then Return False

        canonicalPath = normalized
        Return True
    End Function

    Private Function IsAsciiLetter(ch As Char) As Boolean
        Return (ch >= "A"c AndAlso ch <= "Z"c) OrElse (ch >= "a"c AndAlso ch <= "z"c)
    End Function

End Module
#End If
