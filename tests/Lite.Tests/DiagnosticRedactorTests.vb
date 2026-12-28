#If Not NETFRAMEWORK Then
Option Strict On
Imports System.IO
Imports System.Text
Imports System.Security.Cryptography
Imports System.Text.Json
Imports Xunit

Public Class DiagnosticRedactorTests
    <Fact>
    Public Sub Catalog_structured_values_match_one_of_the_two_permitted_outputs()
        Dim path = IO.Path.Combine(AppContext.BaseDirectory, "TestData", "diagnostic-vectors", "redaction-structured-value.txt")
        Assert.Equal("1B166E64137C4577EDD7F83CFC499DDB18DA30567723F7D74321038526180F2D", Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))))
        Dim actual As String = Nothing
        Dim allowed As New List(Of String)()
        Dim count = 0
        For Each line In File.ReadAllLines(path).Concat({"INPUT="})
            If line.StartsWith("INPUT=", StringComparison.Ordinal) Then
                If actual IsNot Nothing Then
                    Assert.Contains(actual, allowed)
                    count += 1
                End If
                actual = DiagnosticRedactor.Clean(line.Substring(6))
                allowed.Clear()
            ElseIf line.StartsWith("EXPECTED-FIELD=", StringComparison.Ordinal) OrElse line.StartsWith("EXPECTED-DROP=", StringComparison.Ordinal) Then
                allowed.Add(line.Substring(line.IndexOf("="c) + 1))
            End If
        Next
        Assert.Equal(3, count)
    End Sub
    <Theory>
    <InlineData("https://example.test/p?TOKEN=NEEDLE&x=1")>
    <InlineData("https://example.test/p?x=1&amp;X-Amz-Signature=NEEDLE")>
    <InlineData("https://example.test/live/NEEDLE/secret/17.ts")>
    <InlineData("Authorization: Bearer NEEDLE secret")>
    <InlineData("deviceToken=NEEDLE pairingCode=NEEDLE certFingerprint=NEEDLE")>
    <InlineData("exchangeLogin=NEEDLE serverAddress=NEEDLE oldPin=NEEDLE newPin=NEEDLE")>
    <InlineData("folderParams={""folders"":[{""accessPin"":""NEEDLE""}]}")>
    <InlineData("source=Host=example.test;User=guest;Password=NEEDLE;Timeout=15")>
    Public Sub Credential_shapes_and_exchange_values_are_redacted(text As String)
        Dim clean = DiagnosticRedactor.Clean(text)
        Assert.DoesNotContain("NEEDLE", clean)
        Assert.Contains("[REDACTED]", clean)
    End Sub

    <Fact>
    Public Sub Url_userinfo_is_stripped_without_emitting_a_placeholder()
        ' Sza.DiagnosticsKit StripUserInfo removes userInfo@ entirely instead of emitting [REDACTED]@.
        Dim clean = DiagnosticRedactor.Clean("http://user:NEEDLE/with?hash#inside@example.test/play")
        Assert.DoesNotContain("NEEDLE", clean)
        Assert.Equal("http://example.test/play", clean)
    End Sub

    <Fact>
    Public Sub Exchange_scalar_and_json_pin_fields_are_redacted()
        Assert.Equal(
            "exchangeLogin=[REDACTED] serverAddress=[REDACTED] oldPin=[REDACTED] newPin=[REDACTED]",
            DiagnosticRedactor.Clean("exchangeLogin=NEEDLE serverAddress=NEEDLE oldPin=NEEDLE newPin=NEEDLE"))
        Assert.Equal("oldPin=""[REDACTED]"" new_pin='[REDACTED]'", DiagnosticRedactor.Clean("oldPin=""1234"" new_pin='5678'"))
        Assert.Equal("{""oldPin"":""[REDACTED]"",""newPin"":""[REDACTED]""}", DiagnosticRedactor.Clean("{""oldPin"":""1234"",""newPin"":""5678""}"))
    End Sub

    <Fact>
    Public Sub Multiline_json_document_redacts_secret_fields_and_values_while_staying_valid_json()
        Dim source = "{" & vbLf &
                     "  ""label"": ""Family""," & vbLf &
                     "  ""accessPin"": ""4821""," & vbLf &
                     "  ""note"": ""oldPin=9999 token=abcd""" & vbLf &
                     "}"
        Dim clean = DiagnosticRedactor.Clean(source)
        Assert.DoesNotContain("4821", clean)
        Assert.DoesNotContain("9999", clean)
        Assert.DoesNotContain("abcd", clean)
        Using doc = JsonDocument.Parse(clean)
            Assert.Equal("Family", doc.RootElement.GetProperty("label").GetString())
            Assert.Equal("[REDACTED]", doc.RootElement.GetProperty("accessPin").GetString())
            Assert.Equal("oldPin=[REDACTED] token=[REDACTED]", doc.RootElement.GetProperty("note").GetString())
        End Using
    End Sub

    <Fact>
    Public Sub Catalog_case_salt_and_private_key_field_is_redacted()
        Dim clean = DiagnosticRedactor.Clean("salt=9fQk2 privateKey=MIIEvAsynthetic")
        Assert.Equal("salt=[REDACTED] privateKey=[REDACTED]", clean)
    End Sub

    <Fact>
    Public Sub A_private_key_is_removed_across_separate_sink_calls_and_following_lines_survive()
        Dim redactor As New DiagnosticRedactor()
        Assert.Equal("[REDACTED]", redactor.Redact("prefix -----BEGIN PRIVATE KEY-----"))
        Assert.Equal("", redactor.Redact("NEEDLE"))
        Assert.Equal("", redactor.Redact("-----END PRIVATE KEY-----"))
        Assert.Equal("Exception: ordinary failure", redactor.Redact("Exception: ordinary failure"))
    End Sub

    <Fact>
    Public Sub Redaction_precedes_compaction_even_when_the_raw_tail_would_start_inside_a_key()
        Dim raw = "safe head" & vbLf & "-----BEGIN RSA PRIVATE KEY-----" & vbLf &
            String.Concat(Enumerable.Repeat("NEEDLE key bytes" & vbLf, 180000)) &
            "-----END RSA PRIVATE KEY-----" & vbLf & "Exception: safe after key" & vbLf
        Using source As New MemoryStream(Encoding.UTF8.GetBytes(raw))
            Dim compacted = LogPackage.CompactRedacted(source)
            Dim clean = Encoding.UTF8.GetString(compacted.HeadBytes) & Encoding.UTF8.GetString(compacted.TailBytes)
            Assert.DoesNotContain("NEEDLE", clean)
            Assert.DoesNotContain("PRIVATE KEY", clean)
            Assert.Contains("Exception: safe after key", clean)
            Assert.Equal(0, compacted.DroppedMiddleBytes)
        End Using
    End Sub

    <Fact>
    Public Sub An_unterminated_private_key_never_leaves_its_body_in_the_archive()
        Using source As New MemoryStream(Encoding.UTF8.GetBytes("-----BEGIN OPENSSH PRIVATE KEY-----" & vbLf & "NEEDLE"))
            Dim compacted = LogPackage.CompactRedacted(source)
            Assert.DoesNotContain("NEEDLE", Encoding.UTF8.GetString(compacted.HeadBytes))
        End Using
    End Sub

    ''' <summary>DIAGNOSTIC-REPORT rule 3: a redaction that runs out of time drops that line only, marks it, and never
    ''' passes it through. Uses a deterministic per-line timeout trigger and a zero-budget check because
    ''' Sza.DiagnosticsKit removed the old "a://" backtracking and defaults LineTimeout to 500 ms (RegexTimeout 250 ms).</summary>
    <Fact>
    Public Sub A_line_that_outlasts_the_time_budget_is_replaced_by_the_marker_and_its_neighbours_survive()
        Dim slow As String = "NEEDLE secret payload"
        Dim expectedMarker = "[Diag] PATH REDACTION TIMEOUT | dropped_line_bytes=" & Encoding.UTF8.GetByteCount(slow).ToString(Globalization.CultureInfo.InvariantCulture)
        Dim perLineRedactor = New DiagnosticRedactor(Sub(o)
                                                         o.AddLineRule(Function(line)
                                                                           If String.Equals(line, slow, StringComparison.Ordinal) Then Throw New TimeoutException("simulated budget overrun")
                                                                           Return line
                                                                       End Function)
                                                     End Sub)
        Dim clean = perLineRedactor.Redact("Exception: before" & vbLf & slow & vbLf & "Exception: after")
        Assert.Equal("Exception: before" & vbLf & expectedMarker & vbLf & "Exception: after", clean)

        Dim zeroBudgetRedactor = New DiagnosticRedactor(Sub(o) o.LineTimeout = TimeSpan.Zero)
        Assert.Equal(expectedMarker, zeroBudgetRedactor.RedactLine(slow))
    End Sub

    <Fact>
    Public Sub Trace_fragments_and_flushes_do_not_bypass_the_sink_redactor()
        Using output As New StringWriter()
            Dim writer As New DiagnosticTextWriter(output, New DiagnosticRedactor(), New Object())
            writer.Write("deviceToken=")
            writer.Flush()
            Assert.Equal("", output.ToString())
            writer.WriteLine("NEEDLE")
            Assert.DoesNotContain("NEEDLE", output.ToString())
            Assert.Contains("[REDACTED]", output.ToString())
        End Using
    End Sub
End Class
#End If
