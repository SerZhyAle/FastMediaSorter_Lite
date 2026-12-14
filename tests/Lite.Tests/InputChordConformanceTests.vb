#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.IO
Imports System.Security.Cryptography
Imports System.Text.Json
Imports System.Windows.Forms
Imports Xunit

Namespace Lite.Tests
    ' INPUT-CHORD 0.7 rules 1-3. Mouse chords and global hooks are outside this viewer.
    Public Class InputChordConformanceTests
        Private Shared ReadOnly VectorDirectory As String = Path.Combine(AppContext.BaseDirectory, "TestData", "input-chord-vectors")
        Private Const VectorFile As String = "chord-tokens.jsonl"

        <Fact>
        Public Sub The_vendored_vector_file_matches_its_recorded_digest()
            Dim provenance As String = File.ReadAllText(Path.Combine(VectorDirectory, "PROVENANCE.txt"))
            Dim actual As String = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(VectorDirectory, VectorFile)))).ToLowerInvariant()
            Assert.Contains("  " & actual & "  " & VectorFile, provenance)
        End Sub

        <Fact>
        Public Sub All_eighty_two_keyboard_rows_conform()
            Dim keyboardRows As Integer
            Dim mouseRows As Integer
            For Each line In File.ReadAllLines(Path.Combine(VectorDirectory, VectorFile))
                If String.IsNullOrWhiteSpace(line) Then Continue For
                Using doc = JsonDocument.Parse(line)
                    Dim row = doc.RootElement
                    If row.GetProperty("kind").GetString() = "mouse" Then
                        mouseRows += 1
                        Continue For
                    End If
                    keyboardRows += 1
                    Dim written As String = row.GetProperty("in").GetString()
                    Dim inertEl As JsonElement
                    Dim isInert As Boolean = row.TryGetProperty("inert", inertEl) AndAlso inertEl.GetBoolean()
                    If isInert Then
                        ' Non-canonical WinForms Keys enum names (MediaStop, NumLock) are kept readable by
                        ' Canonical for legacy factory extras, but Parse refuses them via HasCanonicalTrigger
                        ' so Load treats them as inert (INPUT-CHORD rule 3).
                        Dim actual As String = CustomHotkeys.Canonical(written)
                        Assert.True(actual.Length = 0 OrElse CustomHotkeys.Parse(written) = Keys.None,
                                    "Inert chord '" & written & "' must not bind (Canonical='" & actual & "').")
                    Else
                        Dim expected As String = row.GetProperty("canonical").GetString()
                        Assert.True(String.Equals(expected, CustomHotkeys.Canonical(written), StringComparison.Ordinal),
                                    "Chord '" & written & "' must normalize to '" & expected & "'.")
                    End If
                End Using
            Next
            Assert.Equal(82, keyboardRows)
            Assert.Equal(18, mouseRows)
        End Sub
    End Class
End Namespace
#End If
