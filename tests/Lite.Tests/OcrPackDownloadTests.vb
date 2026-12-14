Option Strict On

Imports System.IO
Imports System.Net
Imports System.Security.Cryptography
Imports Xunit

' FMSWIN-0629 (OCR-OVERLAY 1.5 A.3/A.7): the verdicts of the on-demand pack download, held at the
' pure rung - the failure taxonomy, the digest verify, the pinned URL build, the whole-MB size
' rounding, the pin manifest's completeness and the removal-list enumeration. The engine's own
' I/O (staging, the scratch engine open before promotion) is release evidence on both exes.
Public Class OcrPackDownloadTests

    ' --- the failure taxonomy (A.7) ---------------------------------------------------

    <Fact>
    Public Sub AClassifiedException_SaysItsOwnKind()
        ' A digest mismatch raised as Corrupt must not be re-read as its carrier type.
        Assert.Equal(OcrPackFailure.Corrupt,
                     OcrPackDownload.Classify("rus", New OcrPackDownloadException(OcrPackFailure.Corrupt, "rus")))
        Assert.Equal(OcrPackFailure.Incompatible,
                     OcrPackDownload.Classify("eng", New OcrPackDownloadException(OcrPackFailure.Incompatible, "eng")))
    End Sub

    <Fact>
    Public Sub ACancel_IsACancel_WhateverItSurfacedThrough()
        Assert.Equal(OcrPackFailure.Cancelled,
                     OcrPackDownload.Classify("rus", New OperationCanceledException()))
    End Sub

    <Fact>
    Public Sub ADigestMismatch_IsCorrupt()
        Assert.Equal(OcrPackFailure.Corrupt,
                     OcrPackDownload.Classify("rus", New System.IO.InvalidDataException("checksum")))
    End Sub

    <Fact>
    Public Sub NetworkProblems_AreUnreachable()
        Assert.Equal(OcrPackFailure.Unreachable, OcrPackDownload.Classify("rus", New WebException()))
        Assert.Equal(OcrPackFailure.Unreachable, OcrPackDownload.Classify("rus", New TimeoutException()))
    End Sub

    <Fact>
    Public Sub WriteProblems_AreWriteDenied()
        Assert.Equal(OcrPackFailure.WriteDenied,
                     OcrPackDownload.Classify("rus", New UnauthorizedAccessException()))
        Assert.Equal(OcrPackFailure.WriteDenied, OcrPackDownload.Classify("rus", New IOException("disk")))
    End Sub

    <Fact>
    Public Sub AnUnknownFailure_IsUnreachable_NeverSilent()
        Assert.Equal(OcrPackFailure.Unreachable, OcrPackDownload.Classify("rus", New Exception("boom")))
        Assert.Equal(OcrPackFailure.Unreachable, OcrPackDownload.Classify("rus", Nothing))
    End Sub

    <Fact>
    Public Sub TheFailureSentence_NamesTheLanguage()
        Dim text As String = OcrPackDownload.FailureText(OcrPackFailure.Corrupt, "rus")
        Assert.Contains("Русский", text)
        Assert.DoesNotContain("{0}", text)
    End Sub

    ' --- the digest verify (A.3) ------------------------------------------------------

    <Fact>
    Public Sub TheDigestVerify_MatchesOnlyTheRecordedBytes()
        Dim target As String = TempFile(New Byte() {1, 2, 3, 4, 5})
        Try
            Assert.True(OcrPackDownload.VerifyDigest(target, Sha256Hex(New Byte() {1, 2, 3, 4, 5})))
            Assert.False(OcrPackDownload.VerifyDigest(target, Sha256Hex(New Byte() {5, 4, 3, 2, 1})))
        Finally
            Try
                File.Delete(target)
            Catch
            End Try
        End Try
    End Sub

    <Fact>
    Public Sub TheDigestVerify_ComparesIgnoreCase()
        ' The pins record lowercase hex; the offline manifest uppercase - both compare true.
        Dim target As String = TempFile(New Byte() {9, 9, 9})
        Try
            Dim upper As String = Sha256Hex(New Byte() {9, 9, 9}).ToUpperInvariant()
            Assert.True(OcrPackDownload.VerifyDigest(target, upper))
            ' No recorded digest means no install: an unrecorded artifact is never fetched.
            Assert.False(OcrPackDownload.VerifyDigest(target, String.Empty))
            Assert.False(OcrPackDownload.VerifyDigest(target, Nothing))
        Finally
            Try
                File.Delete(target)
            Catch
            End Try
        End Try
    End Sub

    ' --- the pinned URL build (A.3) --------------------------------------------------

    <Fact>
    Public Sub ThePackUrls_ArePinnedToTheRecordedRevisions()
        Assert.Equal("https://raw.githubusercontent.com/tesseract-ocr/tessdata_fast/" &
                     OcrPackPins.FastRevision & "/rus.traineddata",
                     OcrPackDownload.PackUrl("rus", False))
        Assert.Equal("https://raw.githubusercontent.com/tesseract-ocr/tessdata_best/" &
                     OcrPackPins.BestRevision & "/eng.traineddata",
                     OcrPackDownload.PackUrl("eng", True))
    End Sub

    <Fact>
    Public Sub NoPackUrlNamesAMovingBranch()
        For Each preferBest As Boolean In {False, True}
            Assert.DoesNotContain("/main/", OcrPackDownload.PackUrl("rus", preferBest))
        Next
        Assert.DoesNotContain("/main/", OcrPackPins.FastBaseUrl)
        Assert.DoesNotContain("/main/", OcrPackPins.BestBaseUrl)
    End Sub

    <Fact>
    Public Sub TheRevisions_AreExactCommits_NeverBranches()
        Assert.Matches("^[0-9a-f]{40}$", OcrPackPins.FastRevision)
        Assert.Matches("^[0-9a-f]{40}$", OcrPackPins.BestRevision)
    End Sub

    ' --- the whole-MB size estimate ---------------------------------------------------

    <Fact>
    Public Sub TheRecordedSize_RoundsToWholeMegabytes()
        Assert.Equal(4L, OcrPackDownload.SizeMbRounded(4113088L))     ' 3.92 -> 4
        Assert.Equal(15L, OcrPackDownload.SizeMbRounded(15400601L))   ' 14.69 -> 15
        Assert.Equal(1L, OcrPackDownload.SizeMbRounded(531275L))      ' 0.51 -> 1
        Assert.Equal(0L, OcrPackDownload.SizeMbRounded(431500L))     ' 0.41 -> 0
    End Sub

    <Fact>
    Public Sub TheMissingSizeList_NamesEachLanguageWithItsSize_SkipsUnpinnedCodes()
        ' The recorded estimate, rounded to whole MB, one fragment per language.
        Dim list As String = OcrPackDownload.MissingSizeList({"rus", "xyz"}, False)
        Assert.Contains("Русский", list)
        Assert.Contains(Localization.TF("{0} - {1} МБ", "Русский", "4"), list)
        Assert.DoesNotContain("xyz", list)
        Assert.DoesNotContain("{0}", list)
        Assert.Equal(String.Empty, OcrPackDownload.MissingSizeList(New String() {}, False))
    End Sub

    ' --- the pin manifest's completeness --------------------------------------------

    <Fact>
    Public Sub EveryCataloguedLanguage_HasADigestAndSizeInBothTiers()
        ' A code the settings can hand to the download path must never arrive unpinned:
        ' an unrecorded artifact is refused, so the catalogue and the manifest must agree.
        For Each entry As LanguageEntry In OcrLanguageCatalog.SourceLanguages()
            For Each code As String In OcrTranslateSettings.TessLanguages(entry.Code).Split("+"c)
                For Each preferBest As Boolean In {False, True}
                    Dim pin As OcrPackPins.PackPin = Nothing
                    Assert.True(OcrPackPins.TryGetPin(code, preferBest, pin),
                                "no pin for " & code & If(preferBest, " (best)", " (fast)"))
                    Assert.Matches("^[0-9a-f]{64}$", pin.Digest)
                    Assert.True(pin.SizeBytes > 0, "no size for " & code)
                Next
            Next
        Next
    End Sub

    ' --- the removal list enumeration (A.1) ------------------------------------------

    <Fact>
    Public Sub TheRemovalList_EnumeratesBothUserDirectories_WithTierAndRecordedSize()
        Dim fastDir As String = TempDir()
        Dim bestDir As String = TempDir()
        Try
            File.WriteAllBytes(Path.Combine(fastDir, "eng.traineddata"), New Byte() {1})
            File.WriteAllBytes(Path.Combine(fastDir, "rus.traineddata"), New Byte() {1})
            File.WriteAllBytes(Path.Combine(bestDir, "eng.traineddata"), New Byte() {1})
            File.WriteAllText(Path.Combine(fastDir, "notes.txt"), "not a pack")

            Dim packs As List(Of InstalledPack) = OcrPackDownload.ListInstalledPacks(fastDir, bestDir)
            ' Sorted by code, then tier - and the non-pack file is not a row.
            Assert.Equal({"eng", "eng", "rus"}, packs.Select(Function(p) p.Code).ToArray())
            Assert.Equal({False, True, False}, packs.Select(Function(p) p.PreferBest).ToArray())
            ' The size comes from the pins when they record one.
            Assert.Equal(4113088L, packs(0).SizeBytes)
            Assert.Equal(15400601L, packs(1).SizeBytes)
            Dim pin As OcrPackPins.PackPin = Nothing
            OcrPackPins.TryGetPin("rus", False, pin)
            Assert.Equal(pin.SizeBytes, packs(2).SizeBytes)
        Finally
            DeleteDir(fastDir)
            DeleteDir(bestDir)
        End Try
    End Sub

    <Fact>
    Public Sub AnUnpinnedPack_IsListedToo_WithItsOwnLength()
        Dim fastDir As String = TempDir()
        Try
            File.WriteAllBytes(Path.Combine(fastDir, "xyz.traineddata"), New Byte() {7, 7, 7, 7})
            Dim packs As List(Of InstalledPack) = OcrPackDownload.ListInstalledPacks(fastDir, fastDir & "-none")
            Assert.Equal(1, packs.Count)
            Assert.Equal("xyz", packs(0).Code)
            Assert.Equal(4L, packs(0).SizeBytes)
        Finally
            DeleteDir(fastDir)
        End Try
    End Sub

    <Fact>
    Public Sub MissingDirectories_GiveAnEmptyRemovalList()
        Assert.Empty(OcrPackDownload.ListInstalledPacks(Path.Combine(Path.GetTempPath(), "fms-none-" & Guid.NewGuid().ToString("N")),
                                                        Path.Combine(Path.GetTempPath(), "fms-none-" & Guid.NewGuid().ToString("N"))))
    End Sub

    ' --- helpers ----------------------------------------------------------------------

    Private Shared Function TempDir() As String
        Dim dir As String = Path.Combine(Path.GetTempPath(), "fms-ocrpack-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(dir)
        Return dir
    End Function

    Private Shared Sub DeleteDir(dir As String)
        Try
            If Directory.Exists(dir) Then Directory.Delete(dir, True)
        Catch
        End Try
    End Sub

    Private Shared Function TempFile(bytes As Byte()) As String
        Dim target As String = Path.Combine(Path.GetTempPath(), "fms-ocrpack-" & Guid.NewGuid().ToString("N") & ".bin")
        File.WriteAllBytes(target, bytes)
        Return target
    End Function

    Private Shared Function Sha256Hex(bytes As Byte()) As String
        Using hasher As SHA256 = SHA256.Create()
            Dim digest As Byte() = hasher.ComputeHash(bytes)
            Dim builder As New Text.StringBuilder(digest.Length * 2)
            For Each b As Byte In digest
                builder.Append(b.ToString("x2"))
            Next
            Return builder.ToString()
        End Using
    End Function

End Class
