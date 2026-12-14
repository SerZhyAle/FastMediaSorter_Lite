#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic

Friend Enum PhotoCompareEligibility
    Eligible = 0
    WrongCount = 1
    NotLocalDisk = 2
    NotStillImage = 3
End Enum

Friend Structure PhotoCompareCandidate

    Friend Sub New(path As String, isDirectory As Boolean, isLink As Boolean, Optional isLocalDisk As Boolean = True)
        Me.Path = If(path, "")
        Me.IsDirectory = isDirectory
        Me.IsLink = isLink
        Me.IsLocalDisk = isLocalDisk
    End Sub

    Friend ReadOnly Property Path As String
    Friend ReadOnly Property IsDirectory As Boolean
    Friend ReadOnly Property IsLink As Boolean
    Friend ReadOnly Property IsLocalDisk As Boolean

End Structure

''' <summary>Pure admission rules for side-by-side photo comparison (FMSWIN-0823):
''' exactly two local-disk still image files.</summary>
Friend Module PhotoComparePolicy

    Friend ReadOnly StillImageExtensions As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
        ".jpg", ".jpeg", ".png", ".bmp", ".tif", ".tiff", ".ico", ".wmf",
        ".emf", ".exif", ".webp", ".avif", ".heic", ".heif", ".jxl", ".gif"
    }

    Friend Function IsLocalDiskPath(filePath As String) As Boolean
        If String.IsNullOrWhiteSpace(filePath) Then Return False
        Dim trimmed As String = filePath.Trim()
        If trimmed.StartsWith("\\", StringComparison.Ordinal) OrElse trimmed.StartsWith("/", StringComparison.Ordinal) Then Return False
        If trimmed.IndexOf("://", StringComparison.Ordinal) >= 0 Then Return False
        If trimmed.Length < 3 Then Return False
        Dim drive As Char = trimmed(0)
        Dim isAsciiLetter As Boolean = (drive >= "A"c AndAlso drive <= "Z"c) OrElse (drive >= "a"c AndAlso drive <= "z"c)
        If Not isAsciiLetter OrElse trimmed(1) <> ":"c OrElse (trimmed(2) <> "\"c AndAlso trimmed(2) <> "/"c) Then
            Return False
        End If
        If trimmed.EndsWith(".fd-sec", StringComparison.OrdinalIgnoreCase) Then Return False
        Return True
    End Function

    Friend Function IsStillImagePath(filePath As String) As Boolean
        Dim ext As String = MediaKindClassifier.ExtensionOf(filePath)
        If ext.Length = 0 Then Return False
        Return StillImageExtensions.Contains(ext)
    End Function

    Friend Function Evaluate(candidates As IReadOnlyList(Of PhotoCompareCandidate)) As PhotoCompareEligibility
        If candidates Is Nothing OrElse candidates.Count <> 2 Then Return PhotoCompareEligibility.WrongCount
        For i As Integer = 0 To 1
            Dim item As PhotoCompareCandidate = candidates(i)
            If item.IsDirectory OrElse item.IsLink Then Return PhotoCompareEligibility.NotStillImage
            If Not item.IsLocalDisk OrElse Not IsLocalDiskPath(item.Path) Then Return PhotoCompareEligibility.NotLocalDisk
            If Not IsStillImagePath(item.Path) Then Return PhotoCompareEligibility.NotStillImage
        Next
        Return PhotoCompareEligibility.Eligible
    End Function

    Friend Function RefusalText(eligibility As PhotoCompareEligibility) As String
        If eligibility = PhotoCompareEligibility.Eligible Then Return Nothing
        Return Localization.T("Выберите ровно два локальных неподвижных фото для сравнения")
    End Function

End Module
#End If
