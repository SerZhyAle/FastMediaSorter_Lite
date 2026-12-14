Option Strict On
Option Explicit On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Security.Cryptography
Imports System.Text
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' Unit tests for <see cref="FileInboxReceiver"/> (FMSWIN-0801, DEVICE-EXCHANGE 1.36 item HX):
''' Windows filename sanitization, non-overwriting placement via FreeNameRule, and isolation from clipboard.
''' </summary>
Public Class FileInboxReceiverTests

    <Theory>
    <InlineData("photo.jpg", "photo.jpg")>
    <InlineData("a<b:c>d""e|f?g*.txt", "a_b_c_d_e_f_g_.txt")>
    <InlineData("CON.txt", "_CON.txt")>
    <InlineData("nul", "_nul")>
    <InlineData("LPT9.log", "_LPT9.log")>
    <InlineData("trailing. . ", "trailing")>
    <InlineData("   ", "file")>
    Public Sub SanitizeWindowsFileName_handles_invalid_reserved_and_blank_names(input As String, expected As String)
        Assert.Equal(expected, FileInboxReceiver.SanitizeWindowsFileName(input))
    End Sub

    <Fact>
    Public Sub PlaceVerifiedFiles_resolves_collisions_with_FreeNameRule_and_moves_temp_files()
        Dim root As String = Path.Combine(Path.GetTempPath(), "fms-inbox-test-" & Guid.NewGuid().ToString("N"))
        Dim destDir As String = Path.Combine(root, "inbox")
        Dim stageDir As String = Path.Combine(root, "stage")
        Directory.CreateDirectory(destDir)
        Directory.CreateDirectory(stageDir)
        Try
            File.WriteAllText(Path.Combine(destDir, "photo.jpg"), "existing")
            Dim t1 As String = Path.Combine(stageDir, "part-0.tmp")
            Dim t2 As String = Path.Combine(stageDir, "part-1.tmp")
            File.WriteAllText(t1, "new-one")
            File.WriteAllText(t2, "new-two")

            Dim sha1 As String = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("new-one"))).ToLowerInvariant()
            Dim sha2 As String = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("new-two"))).ToLowerInvariant()
            Dim manifest As New ExchangeFileManifest(1, ExchangeIds.NewId(), 1000L, New List(Of ExchangeFileManifestEntry) From {
                New ExchangeFileManifestEntry("photo.jpg", 7L, sha1, "image/jpeg"),
                New ExchangeFileManifestEntry("photo.jpg", 7L, sha2, "image/jpeg")
            })

            Dim placed As IReadOnlyList(Of String) = FileInboxReceiver.PlaceVerifiedFiles(destDir, manifest, New String() {t1, t2})
            Assert.Equal(2, placed.Count)
            Assert.Equal(Path.Combine(destDir, "photo (2).jpg"), placed(0))
            Assert.Equal(Path.Combine(destDir, "photo (3).jpg"), placed(1))
            Assert.Equal("existing", File.ReadAllText(Path.Combine(destDir, "photo.jpg")))
            Assert.Equal("new-one", File.ReadAllText(placed(0)))
            Assert.Equal("new-two", File.ReadAllText(placed(1)))
            Assert.False(File.Exists(t1))
            Assert.False(File.Exists(t2))
        Finally
            Try : Directory.Delete(root, True) : Catch : End Try
        End Try
    End Sub

    <Fact>
    Public Sub FileInboxReceiver_source_never_touches_system_clipboard()
        Dim dir As New DirectoryInfo(AppContext.BaseDirectory)
        While dir IsNot Nothing AndAlso Not File.Exists(Path.Combine(dir.FullName, "CLAUDE.md"))
            dir = dir.Parent
        End While
        Assert.NotNull(dir)
        Dim src As String = File.ReadAllText(Path.Combine(dir.FullName, "src", "FastMediaSorterCompanion", "Core", "FileInboxReceiver.vb"))
        Assert.DoesNotContain("System.Windows.Forms.Clipboard", src, StringComparison.Ordinal)
        Assert.DoesNotContain("Clipboard.Set", src, StringComparison.OrdinalIgnoreCase)
        Assert.DoesNotContain("Clipboard.Get", src, StringComparison.OrdinalIgnoreCase)
    End Sub

End Class
