#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.Json
Imports Xunit

''' <summary>A fact that needs the Go module's generated connection-string vectors: skipped, loudly and by name, when the file
''' is not there. A vector this test made up would prove only that the VB codec agrees with itself.</summary>
Public NotInheritable Class ExchangeConnectionStringVectorFactAttribute
    Inherits FactAttribute

    Public Sub New()
        If Not File.Exists(ExchangeConnectionStringCorpus.Path(ExchangeConnectionStringCorpus.FileName)) Then
            Skip = "the Go module's connection-string vectors are absent (exchange-server/testdata/vectors/connection-string-v1.json); run `go run ./cmd/exchange-vectors -out testdata/vectors` in exchange-server"
        End If
    End Sub
End Class

Friend NotInheritable Class ExchangeConnectionStringCorpus

    Public Const FileName As String = "connection-string-v1.json"

    Private Sub New()
    End Sub

    Friend Shared Function Path(name As String) As String
        Dim root As String = ExchangeWireTestKit.RepoRoot()
        If root.Length = 0 Then Return ""
        Return System.IO.Path.Combine(root, "exchange-server", "testdata", "vectors", name)
    End Function

    Friend Shared Function Sha256Hex(bytes As Byte()) As String
        Using h As SHA256 = SHA256.Create()
            Return Convert.ToHexString(h.ComputeHash(bytes)).ToLowerInvariant()
        End Using
    End Function

    ''' <summary>The hash PROVENANCE.txt names for the file, or "".</summary>
    Friend Shared Function ProvenanceHash(name As String) As String
        Dim p As String = Path("PROVENANCE.txt")
        If Not File.Exists(p) Then Return ""
        For Each line As String In File.ReadAllLines(p, New UTF8Encoding(False))
            Dim f() As String = line.Split(New Char() {" "c}, StringSplitOptions.RemoveEmptyEntries)
            If f.Length = 2 AndAlso f(0) = name Then Return f(1)
        Next
        Return ""
    End Function

    Friend NotInheritable Class VectorCase
        Public Name As String = ""
        Public Kind As String = ""
        Public Verdict As String = ""
        Public Reason As String = ""
        Public Looks As String = ""
        Public Canonical As String = ""
        Public Raw As Byte() = New Byte() {}
        Public HasFields As Boolean
        Public X As String = ""
        Public Host As String = ""
        Public Port As Integer
        Public Fp As String = ""
        Public N As String = ""
        Public U As String = ""
        Public I As String = ""
    End Class

    Friend Shared Function Load() As List(Of VectorCase)
        Dim list As New List(Of VectorCase)
        Using doc As JsonDocument = JsonDocument.Parse(File.ReadAllBytes(Path(FileName)))
            For Each item As JsonElement In doc.RootElement.GetProperty("cases").EnumerateArray()
                Dim c As New VectorCase()
                c.Name = item.GetProperty("name").GetString()
                c.Kind = item.GetProperty("kind").GetString()
                c.Verdict = item.GetProperty("verdict").GetString()
                c.Reason = Str(item, "reason")
                c.Looks = Str(item, "looks")
                c.Canonical = Str(item, "canonical")
                Dim hexText As String = Str(item, "inputHex")
                c.Raw = If(hexText.Length > 0, Convert.FromHexString(hexText), Encoding.UTF8.GetBytes(Str(item, "input")))
                Dim f As JsonElement
                If item.TryGetProperty("fields", f) Then
                    c.HasFields = True
                    c.X = f.GetProperty("x").GetString()
                    c.Host = f.GetProperty("host").GetString()
                    c.Port = f.GetProperty("port").GetInt32()
                    c.Fp = Str(f, "fp")
                    c.N = Str(f, "n")
                    c.U = Str(f, "u")
                    c.I = Str(f, "i")
                End If
                list.Add(c)
            Next
        End Using
        Return list
    End Function

    Private Shared Function Str(e As JsonElement, name As String) As String
        Dim v As JsonElement
        If e.TryGetProperty(name, v) AndAlso v.ValueKind = JsonValueKind.String Then Return v.GetString()
        Return ""
    End Function
End Class

''' <summary>
''' Ticket 187 T-1. The VB codec of the exchange connection string is a second implementation, held to the vectors the Go
''' module GENERATES (exchange-server/cmd/exchange-vectors): every case is read as bytes, the verdict, the reason, the members
''' and the canonical text a writer produces are compared; the file's SHA-256 is compared with its PROVENANCE.txt first, so a
''' hand edit of a vector fails here by name and the replay below can never be made to agree with itself.
''' </summary>
Public Class ExchangeConnectionStringTests

    <ExchangeConnectionStringVectorFact>
    Public Sub The_vector_file_is_the_one_its_provenance_names()
        Dim bytes As Byte() = File.ReadAllBytes(ExchangeConnectionStringCorpus.Path(ExchangeConnectionStringCorpus.FileName))
        Dim named As String = ExchangeConnectionStringCorpus.ProvenanceHash(ExchangeConnectionStringCorpus.FileName)
        Assert.NotEqual("", named)
        Assert.Equal(named, ExchangeConnectionStringCorpus.Sha256Hex(bytes))
    End Sub

    <ExchangeConnectionStringVectorFact>
    Public Sub One_changed_byte_in_the_vector_file_no_longer_matches_its_provenance()
        Dim bytes As Byte() = File.ReadAllBytes(ExchangeConnectionStringCorpus.Path(ExchangeConnectionStringCorpus.FileName))
        bytes(bytes.Length \ 2) = CByte(bytes(bytes.Length \ 2) Xor 1)
        Assert.NotEqual(ExchangeConnectionStringCorpus.ProvenanceHash(ExchangeConnectionStringCorpus.FileName), ExchangeConnectionStringCorpus.Sha256Hex(bytes))
    End Sub

    <ExchangeConnectionStringVectorFact>
    Public Sub Every_vector_case_is_read_the_way_the_file_says()
        Dim cases As List(Of ExchangeConnectionStringCorpus.VectorCase) = ExchangeConnectionStringCorpus.Load()
        Assert.True(cases.Count >= 100, "the file is meant to be broad")
        Dim failures As New List(Of String)
        For Each c As ExchangeConnectionStringCorpus.VectorCase In cases
            Dim r As ExchangeConnectionStringResult =
                If(c.Kind = "file", ExchangeConnectionString.ParseFile(c.Raw), ExchangeConnectionString.Parse(Encoding.UTF8.GetString(c.Raw)))
            If c.Verdict = "refused" Then
                If r.Succeeded OrElse r.Reason <> c.Reason OrElse r.Looks <> c.Looks Then
                    failures.Add(c.Name & ": want refusal " & c.Reason & "/" & c.Looks & ", got " & If(r.Succeeded, "a value", r.Reason & "/" & r.Looks))
                End If
                Continue For
            End If
            If Not r.Succeeded Then
                failures.Add(c.Name & ": want a value, got " & r.Reason)
                Continue For
            End If
            Dim v As ExchangeConnectionStringValue = r.Value
            If Not c.HasFields OrElse v.Endpoint <> c.X OrElse v.Host <> c.Host OrElse v.Port <> c.Port OrElse v.Fingerprint <> c.Fp OrElse v.Name <> c.N OrElse v.Login <> c.U OrElse v.Invitation <> c.I Then
                failures.Add(c.Name & ": members differ (" & v.Endpoint & " / " & v.Fingerprint & " / " & v.Name & " / " & v.Login & ")")
            End If
            Dim refusal As ExchangeConnectionStringResult = Nothing
            Dim text As String = ExchangeConnectionString.Format(v, refusal)
            If text Is Nothing OrElse text <> c.Canonical Then
                failures.Add(c.Name & ": a writer produces '" & text & "', the vector says '" & c.Canonical & "'")
            End If
        Next
        Assert.True(failures.Count = 0, String.Join(vbLf, failures))
    End Sub

    <ExchangeConnectionStringVectorFact>
    Public Sub The_cases_the_proposals_asked_for_are_in_the_file()
        Dim names As New HashSet(Of String)(ExchangeConnectionStringCorpus.Load().Select(Function(c) c.Name))
        For Each n As String In {"with-fp-plus-slash", "name-escapes", "ipv6-literal", "port-leading-zero", "login-upper-case", "lower-case-hex",
                                 "fp-url-safe-alphabet", "fp-padded", "fp-lower-prefix", "raw-non-ascii", "name-empty", "field-without-equals",
                                 "file-bom", "file-two-lines", "file-4097", "share-code", "newer-major", "length-512",
                                 "length-512-cyrillic", "name-zero-width-joiners", "name-65-cyrillic", "over-512-cyrillic", "name-bidi-U+202E"}
            Assert.True(names.Contains(n), "the vector " & n & " is missing")
        Next
    End Sub

    ' ---- direct cases, so a machine without the Go module still holds the codec to its own rules ----

    <Fact>
    Public Sub A_writer_orders_the_members_and_escapes_with_the_form_serializer()
        Dim r As ExchangeConnectionStringResult = ExchangeConnectionString.Build("Exchange.Example.org:22022", "SHA256:AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8", "Home~NAS* ", "Alice")
        Assert.True(r.Succeeded, r.Reason)
        Dim refusal As ExchangeConnectionStringResult = Nothing
        Dim text As String = ExchangeConnectionString.Format(r.Value, refusal)
        Assert.Equal("FMSEXCH1:x=exchange.example.org%3A22022&fp=SHA256%3AAAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8&n=Home%7ENAS*+&u=alice", text)
        Assert.Equal(text, ExchangeConnectionString.Format(ExchangeConnectionString.Parse(text).Value, refusal))
    End Sub

    <Fact>
    Public Sub Only_one_leading_byte_order_mark_is_dropped()
        Dim mark As String = ChrW(&HFEFF)
        Dim line As String = "FMSEXCH1:x=a.test:80"
        Assert.True(ExchangeConnectionString.Parse(mark & line).Succeeded)
        Assert.True(ExchangeConnectionString.ParseFile(Encoding.UTF8.GetBytes(mark & line & vbCrLf)).Succeeded)
        Assert.Equal(ExchangeConnectionStringReason.NotAString, ExchangeConnectionString.Parse(mark & mark & line).Reason)
        Assert.Equal(ExchangeConnectionStringReason.NotAString, ExchangeConnectionString.ParseFile(Encoding.UTF8.GetBytes(mark & mark & line)).Reason)
        Assert.Equal(ExchangeConnectionStringReason.NotAString, ExchangeConnectionString.ParseFile(Encoding.UTF8.GetBytes(vbLf & mark & line)).Reason)
    End Sub

    <Fact>
    Public Sub A_string_carries_no_secret_member()
        Dim r As ExchangeConnectionStringResult = ExchangeConnectionString.Parse("FMSEXCH1:x=192.0.2.10%3A22022&password=hunter2&token=abc&code=123456")
        Assert.True(r.Succeeded)
        Dim refusal As ExchangeConnectionStringResult = Nothing
        Assert.Equal("FMSEXCH1:x=192.0.2.10%3A22022", ExchangeConnectionString.Format(r.Value, refusal))
    End Sub

    <Fact>
    Public Sub Another_prefix_and_other_families_are_refused_by_name()
        Assert.Equal(ExchangeConnectionStringReason.NewerMajor, ExchangeConnectionString.Parse("FMSEXCH2:x=a.b%3A1").Reason)
        Dim share As ExchangeConnectionStringResult = ExchangeConnectionString.Parse("FMSSFTP2:abc")
        Assert.Equal(ExchangeConnectionStringReason.NotAString, share.Reason)
        Assert.Equal(ExchangeConnectionStringReason.LooksShareCode, share.Looks)
    End Sub

    <Fact>
    Public Sub An_ipv6_literal_is_written_in_its_short_form()
        Dim r As ExchangeConnectionStringResult = ExchangeConnectionString.Build("[2001:0DB8:0:0:0:0:0:7]:22022", "", "", "")
        Assert.True(r.Succeeded)
        Assert.Equal("[2001:db8::7]:22022", r.Value.Endpoint)
        Assert.False(ExchangeConnectionString.Build("[fe80::1%eth0]:22022", "", "", "").Succeeded)
        Assert.False(ExchangeConnectionString.Build("2001:db8::7:22022", "", "", "").Succeeded)
    End Sub

    ' ---- DEVICE-EXCHANGE item BO: the display name ---------------------------------------------------------

    <Fact>
    Public Sub A_name_with_a_bidirectional_control_is_refused_and_the_joiners_are_not()
        For Each cp As Integer In {&H61C, &H200E, &H200F, &H202A, &H202B, &H202C, &H202D, &H202E, &H2066, &H2067, &H2068, &H2069}
            Dim name As String = "Home" & ChrW(cp) & "NAS"
            Dim built As ExchangeConnectionStringResult = ExchangeConnectionString.Build("a.b:1", "", name, "")
            Assert.False(built.Succeeded, "U+" & cp.ToString("X4") & " in a built name")
            Assert.Equal(ExchangeConnectionStringReason.BadName, built.Reason)
            Dim read As ExchangeConnectionStringResult = ExchangeConnectionString.Parse("FMSEXCH1:x=a.b%3A1&n=" & ExchangeConnectionString.Escape(name))
            Assert.False(read.Succeeded, "U+" & cp.ToString("X4") & " in a read string")
            Assert.Equal(ExchangeConnectionStringReason.BadName, read.Reason)
        Next
        ' an emoji sequence needs the joiner, so U+200C and U+200D stay allowed
        For Each cp As Integer In {&H200C, &H200D}
            Dim built As ExchangeConnectionStringResult = ExchangeConnectionString.Build("a.b:1", "", "Home" & ChrW(cp) & "NAS", "")
            Assert.True(built.Succeeded, "U+" & cp.ToString("X4") & ": " & built.Reason)
        Next
    End Sub

    <Fact>
    Public Sub A_writer_shortens_a_name_that_would_not_fit_instead_of_refusing_the_whole_string()
        Dim emoji As String = ChrW(&HD83D) & ChrW(&HDE00) ' U+1F600, 12 characters once encoded
        Dim name As String = String.Concat(Enumerable.Repeat(emoji, 64))
        Dim built As ExchangeConnectionStringResult = ExchangeConnectionString.Build("a.b:1", "SHA256:AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8", name, New String("u"c, 64))
        Assert.True(built.Succeeded, built.Reason)
        Dim refusal As ExchangeConnectionStringResult = Nothing
        Dim text As String = ExchangeConnectionString.Format(built.Value, refusal)
        Assert.NotNull(text)
        Assert.True(text.Length <= ExchangeConnectionString.MaxText, text.Length.ToString())
        ' it must read back, with every other member as it was and the name a shorter prefix of the original
        Dim back As ExchangeConnectionStringResult = ExchangeConnectionString.Parse(text)
        Assert.True(back.Succeeded, back.Reason)
        Assert.Equal(built.Value.Endpoint, back.Value.Endpoint)
        Assert.Equal(built.Value.Fingerprint, back.Value.Fingerprint)
        Assert.Equal(built.Value.Login, back.Value.Login)
        Assert.True(back.Value.Name.Length > 0 AndAlso back.Value.Name.Length < name.Length)
        Assert.StartsWith(back.Value.Name, name, StringComparison.Ordinal)
        ' the longest prefix that fits: one more scalar value would not
        Assert.True(text.Length + 12 > ExchangeConnectionString.MaxText)
    End Sub

    ' ---- ticket 224 rule 1 / 226 rule 1: the invitation the string carries ---------------------------------

    ''' <summary>An invitation id in the wire's own form: 22 characters of base64url that decode to 16 bytes.</summary>
    Private Const InvitationId As String = "QPmYv_VdgvQYk9Y5TS241A"

    <Fact>
    Public Sub An_invitation_string_parses_and_round_trips_with_the_code_last()
        Dim text As String = "FMSEXCH1:x=exchange.example.org%3A22022&fp=SHA256%3AAAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8&n=Home+NAS&u=carol&i=" & InvitationId
        Dim r As ExchangeConnectionStringResult = ExchangeConnectionString.Parse(text)
        Assert.True(r.Succeeded, r.Reason)
        Assert.Equal(InvitationId, r.Value.Invitation)
        Assert.Equal("carol", r.Value.Login)
        Dim refusal As ExchangeConnectionStringResult = Nothing
        Assert.Equal(text, ExchangeConnectionString.Format(r.Value, refusal))
        ' a value built the operator's way carries the same code
        Dim built As ExchangeConnectionStringResult = ExchangeConnectionString.Build("Exchange.Example.org:22022", "SHA256:AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8", "Home NAS", "carol", InvitationId)
        Assert.True(built.Succeeded, built.Reason)
        Assert.Equal(InvitationId, built.Value.Invitation)
    End Sub

    <Fact>
    Public Sub A_plain_string_carries_no_invitation()
        Dim r As ExchangeConnectionStringResult = ExchangeConnectionString.Parse("FMSEXCH1:x=192.0.2.10%3A22022")
        Assert.True(r.Succeeded)
        Assert.Equal("", r.Value.Invitation)
        Assert.Equal("", ExchangeConnectionString.Build("192.0.2.10:22022", "", "", "").Value.Invitation)
    End Sub

    <Fact>
    Public Sub A_bad_invitation_is_refused_by_name()
        Assert.Equal("bad-i", ExchangeConnectionStringReason.BadInv)
        Assert.Equal(ExchangeConnectionStringReason.BadInv, ExchangeConnectionString.Parse("FMSEXCH1:x=a.b%3A1&i=short").Reason)
        Assert.Equal(ExchangeConnectionStringReason.BadInv, ExchangeConnectionString.Parse("FMSEXCH1:x=a.b%3A1&i=" & New String("A"c, 23)).Reason)
        Assert.Equal(ExchangeConnectionStringReason.BadInv, ExchangeConnectionString.Parse("FMSEXCH1:x=a.b%3A1&i=QPmYv_VdgvQYk9Y5TS241%2F").Reason)
        ' a second spelling of the same 16 bytes (the last character's low bits set) is not an id either
        Assert.Equal(ExchangeConnectionStringReason.BadInv, ExchangeConnectionString.Parse("FMSEXCH1:x=a.b%3A1&i=" & InvitationId.Substring(0, 21) & "B").Reason)
        Assert.Equal(ExchangeConnectionStringReason.BadInv, ExchangeConnectionString.Parse("FMSEXCH1:x=a.b%3A1&i=").Reason)
        Assert.Equal(ExchangeConnectionStringReason.RepeatedKey, ExchangeConnectionString.Parse("FMSEXCH1:x=a.b%3A1&i=" & InvitationId & "&i=" & InvitationId).Reason)
        Assert.False(ExchangeConnectionString.Build("a.b:1", "", "", "", "not-an-invitation").Succeeded)
    End Sub

    <Fact>
    Public Sub The_invitation_code_is_a_capability_id_not_a_secret_of_other_families()
        ' the member is named `i` (DEVICE-EXCHANGE item AR) and no other spelling is read
        Dim r As ExchangeConnectionStringResult = ExchangeConnectionString.Parse("FMSEXCH1:x=a.b%3A1&invitation=" & InvitationId)
        Assert.True(r.Succeeded)
        Assert.Equal("", r.Value.Invitation)
    End Sub
End Class
#End If
