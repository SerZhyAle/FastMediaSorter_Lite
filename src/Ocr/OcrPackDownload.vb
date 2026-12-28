Option Strict On

Imports System.Collections.Generic
Imports System.IO
Imports System.Net
Imports System.Net.Http
Imports System.Security.Cryptography

' FMSWIN-0629, OCR-OVERLAY 1.5 (F112) A.3/A.7: the on-demand language pack download is a
' recorded contract, not a fetch. This module owns its verdicts - the failure taxonomy, the
' digest verify, the pinned URL build, the whole-MB size estimate, the per-language size list
' and the installed-pack enumeration - and stays pure: the engine owns the I/O, the settings
' surfaces own the words' placement, and the tests own the decisions.
'
' Constant status (OCR-OVERLAY rule 13, policy row): the taxonomy kinds and the rounding are
' chosen here, NOT derived - they say how a failed install is reported, nothing about
' recognition geometry. The size the surfaces name is the RECORDED estimate rounded to whole
' MB (the Assumed decision of the spec: no live HEAD request - it adds a round trip and fails
' exactly when the person is deciding offline).

''' <summary>The five distinguishable states of a failed pack download (A.7): each names a
''' concrete retry or free-space action, and an already usable pack survives every one.</summary>
Friend Enum OcrPackFailure
    ''' <summary>The source host could not be reached: no network, a stalled line, a protocol error.</summary>
    Unreachable
    ''' <summary>The person cancelled the transfer.</summary>
    Cancelled
    ''' <summary>The delivered bytes do not match the digest recorded at pin time (or no digest is recorded).</summary>
    Corrupt
    ''' <summary>The OCR engine refused to open the delivered pack.</summary>
    Incompatible
    ''' <summary>The staged file could not be written or promoted: no access to the data folder.</summary>
    WriteDenied
End Enum

''' <summary>A failed pack install, carrying its taxonomy kind and the language it names.
''' The Message is the localized taxonomy sentence, so a generic failure reporter (the
''' download dialog's retry box) shows the state without knowing the taxonomy.</summary>
Friend NotInheritable Class OcrPackDownloadException
    Inherits Exception

    ''' <summary>The taxonomy kind of the failure.</summary>
    Public ReadOnly Property Kind As OcrPackFailure
    ''' <summary>The Tesseract code of the pack the failure names ("rus", "chi_sim").</summary>
    Public ReadOnly Property Language As String

    Public Sub New(kind As OcrPackFailure, language As String, Optional inner As Exception = Nothing)
        MyBase.New(OcrPackDownload.FailureText(kind, language), inner)
        Me.Kind = kind
        Me.Language = If(language, String.Empty)
    End Sub
End Class

''' <summary>The outcome of an explicit install request (the settings routes): whether every
''' requested pack is usable, and - when it is not - the classified failure that ended it.</summary>
Friend NotInheritable Class OcrPackInstallResult

    Public Sub New(ok As Boolean, failure As OcrPackFailure, language As String)
        Me.Ok = ok
        Me.Failure = failure
        Me.Language = If(language, String.Empty)
    End Sub

    ''' <summary>True when every requested pack is now on disk and usable.</summary>
    Public ReadOnly Property Ok As Boolean
    ''' <summary>The kind of the failure that ended the install (Unreachable when none was recorded).</summary>
    Public ReadOnly Property Failure As OcrPackFailure
    ''' <summary>The Tesseract code the failure names; empty when Ok.</summary>
    Public ReadOnly Property Language As String

    Public Shared Function Success() As OcrPackInstallResult
        Return New OcrPackInstallResult(True, OcrPackFailure.Unreachable, String.Empty)
    End Function
End Class

''' <summary>One installed pack of the removal list: a *.traineddata file in a per-user
''' tessdata directory (the plan's definition of a downloaded pack - a bundled copy that
''' EnsureTessData mirrored into the user dir is removable too: the bundled original still
''' serves recognition, so nothing is lost).</summary>
Friend NotInheritable Class InstalledPack

    Public Sub New(code As String, preferBest As Boolean, filePath As String, sizeBytes As Long)
        Me.Code = code
        Me.PreferBest = preferBest
        Me.FilePath = filePath
        Me.SizeBytes = sizeBytes
    End Sub

    ''' <summary>The Tesseract code ("rus", "chi_sim").</summary>
    Public ReadOnly Property Code As String
    ''' <summary>True when the file sits in the "best" directory.</summary>
    Public ReadOnly Property PreferBest As Boolean
    ''' <summary>The full path of the installed file.</summary>
    Public ReadOnly Property FilePath As String
    ''' <summary>The recorded size of the pinned artifact when the pins hold one, else the file's own length.</summary>
    Public ReadOnly Property SizeBytes As Long
End Class

Friend Module OcrPackDownload

    ''' <summary>The pinned source URL of one language and tier (passthrough of OcrPackPins, so
    ''' the download path and its tests name one module).</summary>
    Public Function PackUrl(code As String, preferBest As Boolean) As String
        Return OcrPackPins.PackUrl(code, preferBest)
    End Function

    ''' <summary>The recorded pin of one language and tier, or Nothing (passthrough of OcrPackPins).</summary>
    Public Function TryGetPin(code As String, preferBest As Boolean, ByRef pin As OcrPackPins.PackPin) As Boolean
        Return OcrPackPins.TryGetPin(code, preferBest, pin)
    End Function

    ''' <summary>The host the packs come from, as the download question and the settings row name it.</summary>
    Public Function SourceHost() As String
        Return "raw.githubusercontent.com"
    End Function

    ''' <summary>SHA-256 of the file against the recorded digest, ordinal-ignore-case (the pins
    ''' record lowercase hex; the offline manifest uppercase - both compare true).</summary>
    Public Function VerifyDigest(filePath As String, expectedDigest As String) As Boolean
        If String.IsNullOrWhiteSpace(expectedDigest) Then Return False
        Dim actual As String
#If Not NETFRAMEWORK Then
        If Environment.Is64BitProcess Then
            actual = Convert.ToHexString(FileEngineBridge.ComputeFileSha256(filePath))
            Return String.Equals(actual, expectedDigest, StringComparison.OrdinalIgnoreCase)
        End If
#End If
        Using hasher As SHA256 = SHA256.Create()
            Using stream As New FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read)
                Dim digest As Byte() = hasher.ComputeHash(stream)
                Dim builder As New Text.StringBuilder(digest.Length * 2)
                For Each b As Byte In digest
                    builder.Append(b.ToString("x2"))
                Next
                actual = builder.ToString()
            End Using
        End Using
        Return String.Equals(actual, expectedDigest, StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>The recorded byte size as the estimate the surfaces name: whole MB, nearest.</summary>
    Public Function SizeMbRounded(sizeBytes As Long) As Long
        Return CLng(Math.Round(sizeBytes / 1048576R))
    End Function

    ''' <summary>The taxonomy kind of an exception raised while installing one pack (A.7). The
    ''' order is the precedence: a classified exception says its own kind, a cancel is a cancel
    ''' whatever it surfaced through, then the carrier types.</summary>
    Public Function Classify(code As String, ex As Exception) As OcrPackFailure
        If ex Is Nothing Then Return OcrPackFailure.Unreachable
        If TypeOf ex Is OcrPackDownloadException Then Return DirectCast(ex, OcrPackDownloadException).Kind
        If TypeOf ex Is OperationCanceledException Then Return OcrPackFailure.Cancelled
        If TypeOf ex Is InvalidDataException Then Return OcrPackFailure.Corrupt
        If TypeOf ex Is WebException Then Return OcrPackFailure.Unreachable
        If TypeOf ex Is HttpRequestException Then Return OcrPackFailure.Unreachable
        If TypeOf ex Is TimeoutException Then Return OcrPackFailure.Unreachable
        If TypeOf ex Is UnauthorizedAccessException Then Return OcrPackFailure.WriteDenied
        If TypeOf ex Is IOException Then Return OcrPackFailure.WriteDenied
        Return OcrPackFailure.Unreachable
    End Function

    ''' <summary>The taxonomy sentence of one failure, naming the language (A.7: source
    ''' unreachable, cancelled, corrupt, incompatible, write denied - each with its action).</summary>
    Public Function FailureText(kind As OcrPackFailure, code As String) As String
        Dim name As String = OcrLanguageCatalog.DescribeTesseractCodes({If(code, String.Empty)})
        Select Case kind
            Case OcrPackFailure.Unreachable
                Return Localization.TF("Не удалось скачать языковой пакет OCR ({0}) - источник недоступен. Проверьте подключение к сети.", name)
            Case OcrPackFailure.Cancelled
                Return Localization.TF("Скачивание языкового пакета OCR ({0}) отменено.", name)
            Case OcrPackFailure.Corrupt
                Return Localization.TF("Языковой пакет OCR ({0}) повреждён: контрольная сумма не совпала. Частичный файл удалён - попробуйте ещё раз.", name)
            Case OcrPackFailure.Incompatible
                Return Localization.TF("Языковой пакет OCR ({0}) несовместим с движком распознавания и не установлен.", name)
            Case Else
                Return Localization.TF("Не удалось записать языковой пакет OCR ({0}): нет доступа к папке данных.", name)
        End Select
    End Function

    ''' <summary>The per-language size list of the missing codes ("Русский - 4 МБ, English - 4 МБ"):
    ''' each item is one localized fragment, the join is a list join, not a sentence splice.</summary>
    Public Function MissingSizeList(codes As IEnumerable(Of String), preferBest As Boolean) As String
        Dim items As New List(Of String)
        For Each code As String In If(codes, New List(Of String)())
            If String.IsNullOrWhiteSpace(code) Then Continue For
            Dim pin As OcrPackPins.PackPin = Nothing
            If Not OcrPackPins.TryGetPin(code, preferBest, pin) Then Continue For
            items.Add(Localization.TF("{0} - {1} МБ", OcrLanguageCatalog.DescribeTesseractCodes({code}),
                                       SizeMbRounded(pin.SizeBytes).ToString(Globalization.CultureInfo.InvariantCulture)))
        Next
        Return String.Join(", ", items)
    End Function

    ''' <summary>The installed packs of the two per-user tessdata directories (the removal list):
    ''' every *.traineddata file, its tier taken from the directory, its size from the pins when
    ''' they record one, else the file's own length. Read-only; the removal itself is the host's.</summary>
    Public Function ListInstalledPacks(fastDir As String, bestDir As String) As List(Of InstalledPack)
        Dim packs As New List(Of InstalledPack)
        AppendDir(packs, fastDir, preferBest:=False)
        AppendDir(packs, bestDir, preferBest:=True)
        packs.Sort(Function(a, b)
                       Dim byCode As Integer = String.Compare(a.Code, b.Code, StringComparison.Ordinal)
                       If byCode <> 0 Then Return byCode
                       Return If(a.PreferBest, 1, 0) - If(b.PreferBest, 1, 0)
                   End Function)
        Return packs
    End Function

    Private Sub AppendDir(packs As List(Of InstalledPack), dir As String, preferBest As Boolean)
        If String.IsNullOrWhiteSpace(dir) OrElse Not Directory.Exists(dir) Then Return
        For Each file As String In Directory.EnumerateFiles(dir, "*.traineddata")
            Dim code As String = Path.GetFileNameWithoutExtension(file)
            If code.Length = 0 Then Continue For
            Dim size As Long = -1L
            Dim pin As OcrPackPins.PackPin = Nothing
            If OcrPackPins.TryGetPin(code, preferBest, pin) Then
                size = pin.SizeBytes
            Else
                Try
                    size = New FileInfo(file).Length
                Catch
                    size = -1L
                End Try
            End If
            packs.Add(New InstalledPack(code, preferBest, file, size))
        Next
    End Sub

End Module
