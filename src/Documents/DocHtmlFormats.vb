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
''' Unified converter input catalog from OCR-INVOCATION 1.2 item A (FMSWIN-0765).
''' Shared by the Explorer context menu planner, Explorer launch validation, and the viewer.
''' </summary>
Public Module DocHtmlFormats

    ''' <summary>Document formats accepted by doc-html-translate (OCR-INVOCATION 1.2 item A).</summary>
    Public ReadOnly DocumentExtensions As String() = {
        ".epub", ".pdf", ".txt", ".md", ".fb2", ".rtf", ".html", ".htm", ".mobi", ".azw3"
    }

    ''' <summary>Comic archives accepted by doc-html-translate (OCR-INVOCATION 1.2 item A).</summary>
    Public ReadOnly ComicArchiveExtensions As String() = {
        ".cbz", ".cbr", ".cb7", ".cbt"
    }

    ''' <summary>All non-image inputs offered for document conversion in Explorer and the viewer.</summary>
    Public ReadOnly ConvertibleDocumentExtensions As String() =
        DocumentExtensions.Concat(ComicArchiveExtensions).ToArray()

    ''' <summary>
    ''' Document formats without a full built-in reader where the placeholder offers conversion as its main action.
    ''' Comic archives stay out of this set so browsing pictures inside them remains the main action.
    ''' </summary>
    Public ReadOnly PlaceholderMainActionExtensions As String() = {
        ".epub", ".fb2", ".mobi", ".azw3", ".rtf"
    }

    ''' <summary>Still image inputs accepted by doc-html-translate (OCR-INVOCATION sections 1 and 1.2 item A).</summary>
    Public ReadOnly ImageExtensions As String() = {
        ".png", ".jpg", ".jpeg", ".webp", ".gif", ".bmp", ".tif", ".tiff", ".jxl"
    }

    Private ReadOnly ConvertibleSet As New HashSet(Of String)(ConvertibleDocumentExtensions, StringComparer.OrdinalIgnoreCase)
    Private ReadOnly ComicSet As New HashSet(Of String)(ComicArchiveExtensions, StringComparer.OrdinalIgnoreCase)
    Private ReadOnly PlaceholderMainActionSet As New HashSet(Of String)(PlaceholderMainActionExtensions, StringComparer.OrdinalIgnoreCase)

    Public Function IsConvertibleDocumentExtension(extension As String) As Boolean
        Dim normalized As String = NormalizeExtension(extension)
        Return normalized.Length > 0 AndAlso ConvertibleSet.Contains(normalized)
    End Function

    Public Function IsConvertibleDocumentPath(filePath As String) As Boolean
        Return IsConvertibleDocumentExtension(ExtensionOfPath(filePath))
    End Function

    Public Function IsComicArchiveExtension(extension As String) As Boolean
        Dim normalized As String = NormalizeExtension(extension)
        Return normalized.Length > 0 AndAlso ComicSet.Contains(normalized)
    End Function

    Public Function IsComicArchivePath(filePath As String) As Boolean
        Return IsComicArchiveExtension(ExtensionOfPath(filePath))
    End Function

    Public Function IsPlaceholderMainActionExtension(extension As String) As Boolean
        Dim normalized As String = NormalizeExtension(extension)
        Return normalized.Length > 0 AndAlso PlaceholderMainActionSet.Contains(normalized)
    End Function

    Public Function IsPlaceholderMainActionPath(filePath As String) As Boolean
        Return IsPlaceholderMainActionExtension(ExtensionOfPath(filePath))
    End Function

    Private Function NormalizeExtension(extension As String) As String
        If String.IsNullOrWhiteSpace(extension) Then Return String.Empty
        Dim trimmed As String = extension.Trim()
        If trimmed(0) <> "."c Then trimmed = "." & trimmed
        Return trimmed
    End Function

    Private Function ExtensionOfPath(filePath As String) As String
        If String.IsNullOrWhiteSpace(filePath) Then Return String.Empty
        Try
            Return Path.GetExtension(filePath.Trim())
        Catch ex As ArgumentException
            Return String.Empty
        End Try
    End Function

End Module
#End If
