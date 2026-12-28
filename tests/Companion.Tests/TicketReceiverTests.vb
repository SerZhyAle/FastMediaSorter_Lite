Option Strict On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.Json
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' Ticket FMSWIN-0389, DEVICE-EXCHANGE 1.21 items GJ, GM, GQ and GS: the pure core of the Windows ticket receiver. The packet is the
''' catalog's fixture <c>ticket-vector-s0045-a</c> (manifest.json and four payload files, copied byte for byte into TestData), sealed
''' in the test with the real box and the real segment sealer and a generated key pair, then judged, opened and deposited into a
''' temporary inbox. Nothing here touches the registry, the network or the owner's folders.
''' </summary>
Public Class TicketReceiverTests

    Private Const Omit As String = "<omit>"
    Private Const FixtureManifestSha256 As String = "d24baab4374df3606f2afe0ec0403f5dec31d0b28ef5080a1c69da5f3f3d9d76"
    Private Shared ReadOnly Inv As CultureInfo = CultureInfo.InvariantCulture

    ' ------------------------------------------------------------------ the rig

    Private NotInheritable Class TempDir
        Implements IDisposable

        Public ReadOnly Root As String

        Public Sub New()
            Root = Path.Combine(Path.GetTempPath(), "fms-ticket-" & Guid.NewGuid().ToString("N"))
            Directory.CreateDirectory(Root)
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            Try
                If Directory.Exists(Root) Then Directory.Delete(Root, True)
            Catch ex As IOException
            Catch ex As UnauthorizedAccessException
            End Try
        End Sub
    End Class

    Private NotInheritable Class MemoryPort
        Implements IExchangeSettingsPort

        Public ReadOnly Values As New Dictionary(Of String, String)(StringComparer.Ordinal)
        Public Writes As Integer

        Public Function GetValue(name As String) As String Implements IExchangeSettingsPort.GetValue
            Dim v As String = Nothing
            Return If(Values.TryGetValue(name, v), v, "")
        End Function

        Public Sub SetValue(name As String, value As String) Implements IExchangeSettingsPort.SetValue
            Writes += 1
            Values(name) = value
        End Sub

        Public Sub DeleteValue(name As String) Implements IExchangeSettingsPort.DeleteValue
            Writes += 1
            Values.Remove(name)
        End Sub
    End Class

    Private Shared Function Q(text As String) As String
        Return JsonSerializer.Serialize(text)
    End Function

    Private Shared Function Sha(bytes As Byte()) As String
        Return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()
    End Function

    ''' <summary>The catalog's fixture packet, read from the copied TestData.</summary>
    Private NotInheritable Class PacketFixture

        Public ReadOnly PacketDir As String
        Public ReadOnly PacketId As String = "ticket-vector-s0045-a"
        Public ReadOnly Names As New List(Of String)
        Public ReadOnly Sizes As New List(Of Long)
        Public ReadOnly Shas As New List(Of String)
        Public ReadOnly Mimes As New List(Of String)
        Public ReadOnly Roles As New List(Of String)
        Public ReadOnly Manifest As Byte()
        Public ReadOnly CreatedAt As Long
        Public ReadOnly Ttl As Long

        Public Sub New()
            PacketDir = Path.Combine(AppContext.BaseDirectory, "TestData", "ticket-packet-v1", "ticket-vector-s0045-a")
            Manifest = File.ReadAllBytes(Path.Combine(PacketDir, "manifest.json"))
            Using doc As JsonDocument = JsonDocument.Parse(Manifest)
                CreatedAt = doc.RootElement.GetProperty("createdAtEpochMs").GetInt64()
                Ttl = doc.RootElement.GetProperty("ttlSeconds").GetInt64()
                For Each f As JsonElement In doc.RootElement.GetProperty("files").EnumerateArray()
                    Names.Add(f.GetProperty("name").GetString())
                    Sizes.Add(f.GetProperty("size").GetInt64())
                    Shas.Add(f.GetProperty("sha256").GetString())
                    Mimes.Add(f.GetProperty("mimeType").GetString())
                    Roles.Add(f.GetProperty("role").GetString())
                Next
            End Using
        End Sub

        Public Function FileBytes(index As Integer) As Byte()
            Return File.ReadAllBytes(Path.Combine(PacketDir, Names(index)))
        End Function

        ''' <summary>The clear bytes of item GJ: the payload files in the order of `files`, then manifest.json.</summary>
        Public Function Clear() As Byte()
            Using ms As New MemoryStream()
                For i As Integer = 0 To Names.Count - 1
                    Dim b As Byte() = FileBytes(i)
                    ms.Write(b, 0, b.Length)
                Next
                ms.Write(Manifest, 0, Manifest.Length)
                Return ms.ToArray()
            End Using
        End Function

        ''' <summary>The `files` array of the box payload; one entry may carry another name or digest, and with
        ''' <paramref name="shiftSizes"/> the first file is stated one byte longer and the second one byte shorter (the total stays).</summary>
        Public Function FilesJson(Optional badIndex As Integer = -1, Optional name As String = Nothing, Optional sha256 As String = Nothing, Optional shiftSizes As Boolean = False) As String
            Dim items As New List(Of String)
            For i As Integer = 0 To Names.Count - 1
                Dim n As String = If(i = badIndex AndAlso name IsNot Nothing, name, Names(i))
                Dim h As String = If(i = badIndex AndAlso sha256 IsNot Nothing, sha256, Shas(i))
                Dim size As Long = Sizes(i) + If(shiftSizes AndAlso i = 0, 1L, If(shiftSizes AndAlso i = 1, -1L, 0L))
                items.Add("{""name"":" & Q(n) & ",""size"":" & size.ToString(Inv) & ",""sha256"":" & Q(h) & ",""mimeType"":" & Q(Mimes(i)) & ",""role"":" & Q(Roles(i)) & "}")
            Next
            Return "[" & String.Join(",", items) & "]"
        End Function

        ''' <summary>The box payload as text; <c>Omit</c> leaves a member out, Nothing takes the fixture's value.</summary>
        Public Function PayloadText(Optional ttl As String = Nothing, Optional created As String = Nothing, Optional files As String = Nothing,
                                    Optional packetId As String = Nothing, Optional formatVersion As String = "1",
                                    Optional manifestSize As String = Nothing, Optional manifestSha As String = Nothing) As String
            Dim members As New List(Of String)
            If formatVersion <> Omit Then members.Add("""formatVersion"":" & formatVersion)
            members.Add("""packetId"":" & Q(If(packetId, Me.PacketId)))
            If created <> Omit Then members.Add("""createdAtEpochMs"":" & If(created, CreatedAt.ToString(Inv)))
            If ttl <> Omit Then members.Add("""ttlSeconds"":" & If(ttl, Me.Ttl.ToString(Inv)))
            If files <> Omit Then members.Add("""files"":" & If(files, FilesJson()))
            If manifestSize <> Omit Then members.Add("""manifestSize"":" & If(manifestSize, Manifest.Length.ToString(Inv)))
            If manifestSha <> Omit Then members.Add("""manifestSha256"":" & Q(If(manifestSha, Sha(Manifest))))
            Return "{" & String.Join(",", members) & "}"
        End Function

    End Class

    ''' <summary>A sender, a receiver, the fixture sealed from one to the other, the box opened by the real receiver code, and a
    ''' temporary inbox to deposit into.</summary>
    Private NotInheritable Class Rig
        Implements IDisposable

        Public ReadOnly Fx As New PacketFixture()
        Public ReadOnly Sender As New SealedTestDevice("dev-sender")
        Public ReadOnly Receiver As New SealedTestDevice("dev-receiver")
        Public ReadOnly Inbox As New TempDir()
        Public ReadOnly Box As ExchangeSealedBox
        Public ReadOnly SealedBytes As Byte()
        Public ReadOnly Opened As TicketOpenedBox

        Public Sub New(Optional payloadText As String = Nothing, Optional tamperAt As Integer = -1, Optional nowEpochMs As Long = -1)
            Dim payload As Byte() = Encoding.UTF8.GetBytes(If(payloadText, Fx.PayloadText()))
            Dim recipients As New List(Of ExchangeSealedRecipient) From {New ExchangeSealedRecipient(Receiver.Id, Receiver.Key.Kem)}
            Dim res As ExchangeSealResult = ExchangeSealedBoxes.Seal(payload, ExchangeSealedContext.Ticket(Fx.PacketId), Sender.Id, Sender.Key, recipients, True)
            Assert.True(res.Succeeded)
            Dim valueKey As Byte() = ExchangeClipboardSeal.ValueKey(res.ContentKey, ExchangeClipboardSeal.TicketValueKeyInfo)
            Box = res.Box
            res.Wipe()
            SealedBytes = ExchangeClipboardSeal.SealBytes(Fx.Clear(), valueKey)
            Array.Clear(valueKey, 0, valueKey.Length)
            If tamperAt >= 0 Then SealedBytes(tamperAt) = CByte(SealedBytes(tamperAt) Xor &H1)
            Opened = TicketPacket.OpenBox(Box, Fx.PacketId, Sender.Id, Receiver.Id, Receiver.Key, Function(deviceId As String) Sender.Key.Kem, If(nowEpochMs >= 0, nowEpochMs, Fx.CreatedAt + 1000L))
        End Sub

        Public Function Deposit(Optional onPlaced As Action(Of String) = Nothing) As TicketDepositResult
            Assert.Equal(TicketBoxStatus.Opened, Opened.Status)
            Using src As New MemoryStream(SealedBytes, False)
                Return TicketReceiver.Deposit(Inbox.Root, Opened.Payload, src, SealedBytes.LongLength, Opened.ValueKey, onPlaced)
            End Using
        End Function

        Public ReadOnly Property NewFolder As String
            Get
                Return Path.Combine(Inbox.Root, "new")
            End Get
        End Property

        Public ReadOnly Property PacketFolder As String
            Get
                Return Path.Combine(Inbox.Root, "new", Fx.PacketId)
            End Get
        End Property

        Public Sub Dispose() Implements IDisposable.Dispose
            Opened.Wipe()
            Sender.Dispose()
            Receiver.Dispose()
            Inbox.Dispose()
        End Sub
    End Class

    Private Shared Function NewIsEmpty(inboxRoot As String) As Boolean
        Dim folder As String = Path.Combine(inboxRoot, "new")
        Return Not Directory.Exists(folder) OrElse Directory.GetFileSystemEntries(folder).Length = 0
    End Function

    Private Shared Function MemberNames(json As Byte()) As List(Of String)
        Using doc As JsonDocument = JsonDocument.Parse(json)
            Dim names As New List(Of String)
            For Each p As JsonProperty In doc.RootElement.EnumerateObject()
                names.Add(p.Name)
            Next
            Return names
        End Using
    End Function

    ' ------------------------------------------------------------------ the fixture itself

    <Fact>
    Public Sub Fixture_IsTheCatalogPacketByteForByte()
        Dim fx As New PacketFixture()
        Assert.Equal(FixtureManifestSha256, Sha(fx.Manifest))
        Assert.Equal(1446, fx.Manifest.Length)
        Assert.Equal(4, fx.Names.Count)
        For i As Integer = 0 To fx.Names.Count - 1
            Dim b As Byte() = fx.FileBytes(i)
            Assert.Equal(fx.Sizes(i), CLng(b.Length))
            Assert.Equal(fx.Shas(i), Sha(b))
        Next
    End Sub

    ' ------------------------------------------------------------------ the payload: judgement and its order

    <Fact>
    Public Sub Payload_FixtureIsAccepted_WithItsSizes()
        Dim fx As New PacketFixture()
        Dim r As TicketPayloadResult = TicketPacket.ParsePayload(Encoding.UTF8.GetBytes(fx.PayloadText()), fx.PacketId, fx.CreatedAt + 1000L)
        Assert.True(r.Accepted)
        Assert.Equal(fx.PacketId, r.Payload.PacketId)
        Assert.Equal(fx.CreatedAt, r.Payload.CreatedAtEpochMs)
        Assert.Equal(604800L, r.Payload.TtlSeconds)
        Assert.Equal(fx.Names, r.Payload.Files.Select(Function(f As TicketFileEntry) f.Name).ToList())
        Assert.Equal(fx.Roles, r.Payload.Files.Select(Function(f As TicketFileEntry) f.Role).ToList())
        Assert.Equal(495L, r.Payload.FilesSize)
        Assert.Equal(1446L, r.Payload.ManifestSize)
        Assert.Equal(1941L, r.Payload.ClearSize)
        Assert.Equal(1957L, r.Payload.SealedSize)
    End Sub

    <Theory>
    <InlineData(65535L, 65552L)>
    <InlineData(65536L, 65569L)>
    <InlineData(131071L, 131104L)>
    <InlineData(131072L, 131121L)>
    Public Sub Payload_SealedSizeIsClearPlus16PerSegment(fileSize As Long, expectedSealed As Long)
        Dim fx As New PacketFixture()
        Dim files As String = "[{""name"":""a.bin"",""size"":" & fileSize.ToString(Inv) & ",""sha256"":""" & New String("0"c, 64) & """,""mimeType"":""application/octet-stream""}]"
        Dim r As TicketPayloadResult = TicketPacket.ParsePayload(Encoding.UTF8.GetBytes(fx.PayloadText(files:=files, manifestSize:="1")), fx.PacketId, fx.CreatedAt + 1L)
        Assert.True(r.Accepted)
        Assert.Equal(expectedSealed, r.Payload.SealedSize)
        ' and it is what the real sealer produces for that many clear bytes
        Dim key As Byte() = New Byte(31) {}
        Assert.Equal(expectedSealed, CLng(ExchangeClipboardSeal.SealBytes(New Byte(CInt(r.Payload.ClearSize) - 1) {}, key).Length))
    End Sub

    <Theory>
    <InlineData("0")>
    <InlineData("-5")>
    <InlineData("""604800""")>
    <InlineData("1.5")>
    <InlineData("null")>
    <InlineData(Omit)>
    Public Sub Payload_TtlInvalid_IsJudgedBeforeExpiry(ttl As String)
        Dim fx As New PacketFixture()
        ' created in 1970: with a valid lifetime this packet would be long gone, yet the lifetime itself is judged first
        Dim r As TicketPayloadResult = TicketPacket.ParsePayload(Encoding.UTF8.GetBytes(fx.PayloadText(ttl:=ttl, created:="1")), fx.PacketId, fx.CreatedAt)
        Assert.False(r.Accepted)
        Assert.Equal(TicketRefusal.TtlInvalid, r.Refusal)
    End Sub

    <Fact>
    Public Sub Payload_ExpiresExactlyAtTheMillisecond()
        Dim fx As New PacketFixture()
        Dim text As Byte() = Encoding.UTF8.GetBytes(fx.PayloadText(ttl:="10", created:="1000000"))
        Dim atExpiry As TicketPayloadResult = TicketPacket.ParsePayload(text, fx.PacketId, 1010000L)
        Assert.False(atExpiry.Accepted)
        Assert.Equal(TicketRefusal.PacketExpired, atExpiry.Refusal)
        Dim oneBefore As TicketPayloadResult = TicketPacket.ParsePayload(text, fx.PacketId, 1009999L)
        Assert.True(oneBefore.Accepted)
        Dim past As TicketPayloadResult = TicketPacket.ParsePayload(text, fx.PacketId, 1010001L)
        Assert.Equal(TicketRefusal.PacketExpired, past.Refusal)
    End Sub

    <Fact>
    Public Sub Payload_ExpiredWinsOverALaterFault_ButTtlInvalidWinsOverExpired()
        Dim fx As New PacketFixture()
        ' an elapsed packet with a bad file list is PacketExpired: the lifetime is judged before the rest
        Dim expired As TicketPayloadResult = TicketPacket.ParsePayload(Encoding.UTF8.GetBytes(fx.PayloadText(ttl:="10", created:="1000000", files:="[]", formatVersion:="9")), fx.PacketId, 2000000L)
        Assert.Equal(TicketRefusal.PacketExpired, expired.Refusal)
        ' and one whose lifetime holds meets the later checks
        Dim later As TicketPayloadResult = TicketPacket.ParsePayload(Encoding.UTF8.GetBytes(fx.PayloadText(ttl:="10", created:="1000000", formatVersion:="9")), fx.PacketId, 1000000L)
        Assert.Equal(TicketRefusal.SchemaVersionUnsupported, later.Refusal)
    End Sub

    <Fact>
    Public Sub Payload_ExpiredDetailIsTheSentenceOfTheContractExample()
        Dim created As Long = New DateTimeOffset(2026, 11, 16, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds()
        Dim opened As Long = New DateTimeOffset(2026, 11, 23, 1, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds()
        Dim fx As New PacketFixture()
        Dim r As TicketPayloadResult = TicketPacket.ParsePayload(Encoding.UTF8.GetBytes(fx.PayloadText(ttl:="604800", created:=created.ToString(Inv))), fx.PacketId, opened)
        Assert.Equal(TicketRefusal.PacketExpired, r.Refusal)
        Assert.Equal("The lifetime ended 2026-11-23T00:00:00Z; the packet was opened 2026-11-23T01:00:00Z.", r.Detail)
        ' the verdict clear payload is exactly the one of item GQ
        Dim clear As String = Encoding.UTF8.GetString(TicketPacket.RefusalVerdict(r.Refusal, r.Detail).ToClearBytes())
        Assert.Equal("{""error"":""PacketExpired"",""detail"":""The lifetime ended 2026-11-23T00:00:00Z; the packet was opened 2026-11-23T01:00:00Z.""}", clear)
    End Sub

    <Fact>
    Public Sub Payload_ALifetimeNearTheTopOfTheRangeNeitherWrapsNorThrows()
        Assert.False(TicketPacket.IsExpired(Long.MaxValue - 5L, Long.MaxValue, Long.MaxValue))
        Assert.False(TicketPacket.IsExpired(0L, Long.MaxValue, Long.MaxValue))
        Assert.True(TicketPacket.IsExpired(Long.MinValue, 1L, 0L))
    End Sub

    <Fact>
    Public Sub Payload_TheRestOfTheRefusals()
        Dim fx As New PacketFixture()
        Dim now As Long = fx.CreatedAt + 1000L
        Dim cases As New List(Of Tuple(Of String, String)) From {
            Tuple.Create(fx.PayloadText(formatVersion:="2"), TicketRefusal.SchemaVersionUnsupported),
            Tuple.Create(fx.PayloadText(formatVersion:=Omit), TicketRefusal.SchemaVersionUnsupported),
            Tuple.Create(fx.PayloadText(packetId:="other-id"), TicketRefusal.PacketIdInvalid),
            Tuple.Create(fx.PayloadText(created:="""x"""), TicketRefusal.CreatedAtInvalid),
            Tuple.Create(fx.PayloadText(created:=Omit), TicketRefusal.CreatedAtInvalid),
            Tuple.Create(fx.PayloadText(files:=Omit), TicketRefusal.FilesMemberMissing),
            Tuple.Create(fx.PayloadText(files:="{}"), TicketRefusal.FilesMemberMissing),
            Tuple.Create(fx.PayloadText(manifestSize:=Omit), TicketRefusal.ManifestMissing),
            Tuple.Create(fx.PayloadText(manifestSize:="0"), TicketRefusal.ManifestMissing),
            Tuple.Create(fx.PayloadText(manifestSha:="ABC"), TicketRefusal.ManifestMissing),
            Tuple.Create(fx.PayloadText(manifestSha:=Omit), TicketRefusal.ManifestMissing),
            Tuple.Create(fx.PayloadText(files:="[{""name"":""a.txt"",""size"":1,""sha256"":""" & New String("a"c, 64) & """}]"), TicketRefusal.FileEntryInvalid),
            Tuple.Create(fx.PayloadText(files:="[{""name"":""a.txt"",""size"":-1,""sha256"":""" & New String("a"c, 64) & """,""mimeType"":""text/plain""}]"), TicketRefusal.FileEntryInvalid),
            Tuple.Create(fx.PayloadText(files:="[{""name"":""a.txt"",""size"":1,""sha256"":""" & New String("A"c, 64) & """,""mimeType"":""text/plain""}]"), TicketRefusal.FileEntryInvalid),
            Tuple.Create(fx.PayloadText(files:="[{""name"":""a.txt"",""size"":1,""sha256"":""" & New String("a"c, 64) & """,""mimeType"":""text/plain"",""role"":""video""}]"), TicketRefusal.RoleInvalid),
            Tuple.Create(fx.PayloadText(files:="[{""name"":""a.txt"",""size"":1,""sha256"":""" & New String("a"c, 64) & """,""mimeType"":""text/plain""},{""name"":""A.TXT"",""size"":1,""sha256"":""" & New String("a"c, 64) & """,""mimeType"":""text/plain""}]"), TicketRefusal.FileEntryInvalid),
            Tuple.Create(fx.PayloadText(files:=fx.FilesJson(1, "../escape.txt")), TicketRefusal.FileNameUnsafe),
            Tuple.Create(fx.PayloadText(files:="[{""name"":""big.bin"",""size"":209715201,""sha256"":""" & New String("a"c, 64) & """,""mimeType"":""x/y""}]"), TicketRefusal.PacketTooLarge)
        }
        Dim many As New List(Of String)
        For i As Integer = 0 To 50
            many.Add("{""name"":""f" & i.ToString(Inv) & ".txt"",""size"":1,""sha256"":""" & New String("a"c, 64) & """,""mimeType"":""text/plain""}")
        Next
        cases.Add(Tuple.Create(fx.PayloadText(files:="[" & String.Join(",", many) & "]"), TicketRefusal.TooManyFiles))
        cases.Add(Tuple.Create("[1,2]", TicketRefusal.ManifestInvalidJson))
        cases.Add(Tuple.Create("not json", TicketRefusal.ManifestInvalidJson))
        For Each c As Tuple(Of String, String) In cases
            Dim r As TicketPayloadResult = TicketPacket.ParsePayload(Encoding.UTF8.GetBytes(c.Item1), fx.PacketId, now)
            Assert.False(r.Accepted)
            Assert.Equal(c.Item2, r.Refusal)
            Assert.False(String.IsNullOrEmpty(r.Detail))
        Next
        ' exactly 50 files and a payload of exactly 200 MiB are the limits, not over them
        many.RemoveAt(50)
        Assert.True(TicketPacket.ParsePayload(Encoding.UTF8.GetBytes(fx.PayloadText(files:="[" & String.Join(",", many) & "]")), fx.PacketId, now).Accepted)
        Dim edge As String = "[{""name"":""big.bin"",""size"":209715200,""sha256"":""" & New String("a"c, 64) & """,""mimeType"":""x/y""}]"
        Assert.True(TicketPacket.ParsePayload(Encoding.UTF8.GetBytes(fx.PayloadText(files:=edge)), fx.PacketId, now).Accepted)
    End Sub

    <Fact>
    Public Sub Payload_AboveTheBoxLimitIsRefused()
        Dim fx As New PacketFixture()
        Dim big As Byte() = Encoding.UTF8.GetBytes(fx.PayloadText(files:="[]").Replace("}", ",""pad"":""" & New String("x"c, 70000) & """}"))
        Assert.True(big.Length > 65536)
        Assert.Equal(TicketRefusal.ManifestInvalidJson, TicketPacket.ParsePayload(big, fx.PacketId, fx.CreatedAt).Refusal)
    End Sub

    ' ------------------------------------------------------------------ names

    <Theory>
    <InlineData("text.md")>
    <InlineData("voice-note.m4a")>
    <InlineData("screenshot-01.png")>
    <InlineData("app-log.txt")>
    <InlineData("with space inside.txt")>
    <InlineData("a.b.c")>
    <InlineData(".hidden")>
    <InlineData("console.txt")>
    Public Sub FileName_SafeOnes(name As String)
        Assert.True(TicketPacket.IsSafeFileName(name))
    End Sub

    <Theory>
    <InlineData("")>
    <InlineData(".")>
    <InlineData("..")>
    <InlineData("../x.txt")>
    <InlineData("..\x.txt")>
    <InlineData("a/b")>
    <InlineData("a\b")>
    <InlineData("C:\x")>
    <InlineData("a:b")>
    <InlineData("a<b")>
    <InlineData("a>b")>
    <InlineData("a""b")>
    <InlineData("a|b")>
    <InlineData("a?b")>
    <InlineData("a*b")>
    <InlineData("a.")>
    <InlineData("a ")>
    <InlineData("CON")>
    <InlineData("con.txt")>
    <InlineData("NUL")>
    <InlineData("Aux.log")>
    <InlineData("COM1")>
    <InlineData("lpt9.dat")>
    <InlineData("manifest.json")>
    <InlineData("MANIFEST.JSON")>
    <InlineData("Manifest.Json")>
    <InlineData("x.fmspart")>
    <InlineData("manifest.json.fmspart")>
    Public Sub FileName_UnsafeOnes(name As String)
        Assert.False(TicketPacket.IsSafeFileName(name))
    End Sub

    <Fact>
    Public Sub FileName_ControlCharactersAndLengthAreRefused()
        Assert.False(TicketPacket.IsSafeFileName("a" & ChrW(7) & "b"))
        Assert.False(TicketPacket.IsSafeFileName("a" & ChrW(0) & "b"))
        Assert.False(TicketPacket.IsSafeFileName("a" & ChrW(&H7F) & "b"))
        ' the longest name is the one whose staging form `<name>.fmspart` still fits the 255-character component limit
        Assert.Equal(255, TicketPacket.MaxFileNameLength + TicketPacket.ReceiverTempSuffix.Length)
        Assert.True(TicketPacket.IsSafeFileName(New String("a"c, TicketPacket.MaxFileNameLength)))
        Assert.False(TicketPacket.IsSafeFileName(New String("a"c, TicketPacket.MaxFileNameLength + 1)))
        Assert.False(TicketPacket.IsSafeFileName(New String("a"c, 255)))
        Assert.False(TicketPacket.IsSafeFileName(New String("a"c, 256)))
    End Sub

    <Theory>
    <InlineData(248)>
    <InlineData(255)>
    <InlineData(256)>
    Public Sub FileName_WhoseStagingFormIsTooLongIsRefusedAtParseTime(length As Integer)
        ' it would pass a 255-character check but its `<name>.fmspart` file could never be created: the same failure at every tick for a week
        Dim fx As New PacketFixture()
        Dim r As TicketPayloadResult = TicketPacket.ParsePayload(Encoding.UTF8.GetBytes(fx.PayloadText(files:=fx.FilesJson(1, New String("n"c, length)))), fx.PacketId, fx.CreatedAt + 1L)
        Assert.False(r.Accepted)
        Assert.Equal(TicketRefusal.FileNameUnsafe, r.Refusal)
        ' the longest accepted name is the one whose staging form is exactly 255 characters
        Dim longest As String = New String("n"c, TicketPacket.MaxFileNameLength)
        Assert.Equal(255, (longest & TicketPacket.ReceiverTempSuffix).Length)
        Assert.True(TicketPacket.ParsePayload(Encoding.UTF8.GetBytes(fx.PayloadText(files:=fx.FilesJson(1, longest))), fx.PacketId, fx.CreatedAt + 1L).Accepted)
    End Sub

    <Theory>
    <InlineData("3f2a9c4e0b7d41e8a65c2d9f1e0b4a77", True)>
    <InlineData("ticket-vector-s0045-a", True)>
    <InlineData("A_b-9", True)>
    <InlineData("", False)>
    <InlineData("a b", False)>
    <InlineData("a.b", False)>
    <InlineData("a/b", False)>
    Public Sub PacketId_Grammar(id As String, valid As Boolean)
        Assert.Equal(valid, TicketPacket.IsValidPacketId(id))
    End Sub

    <Fact>
    Public Sub FileName_NonAsciiLettersAreSafe_AndNonAsciiPacketIdsAreNot()
        ' written with escapes: the source file stays pure ASCII
        Assert.True(TicketPacket.IsSafeFileName("caf" & ChrW(&HE9) & " " & ChrW(&H43F) & ChrW(&H440) & ".txt"))
        Assert.False(TicketPacket.IsValidPacketId("caf" & ChrW(&HE9)))
    End Sub

    <Fact>
    Public Sub PacketId_LengthAndDeviceNames()
        Assert.True(TicketPacket.IsValidPacketId(New String("a"c, 64)))
        Assert.False(TicketPacket.IsValidPacketId(New String("a"c, 65)))
        Dim fx As New PacketFixture()
        ' a grammar-valid id that Windows cannot make a folder of is refused
        Dim r As TicketPayloadResult = TicketPacket.ParsePayload(Encoding.UTF8.GetBytes(fx.PayloadText(packetId:="nul")), Nothing, fx.CreatedAt)
        Assert.Equal(TicketRefusal.PacketIdInvalid, r.Refusal)
    End Sub

    ' ------------------------------------------------------------------ opening the box

    <Fact>
    Public Sub OpenBox_FixtureOpensAndKeepsTheKeyOfTheTicketInfo()
        Using rig As New Rig()
            Assert.Equal(TicketBoxStatus.Opened, rig.Opened.Status)
            Assert.NotNull(rig.Opened.ValueKey)
            Assert.Equal(32, rig.Opened.ValueKey.Length)
            Assert.Equal(rig.SealedBytes.LongLength, rig.Opened.Payload.SealedSize)
        End Using
    End Sub

    <Fact>
    Public Sub OpenBox_AnElapsedPacketIsRefusedOnOpening_ExactlyAtTheExpiry()
        Dim fx As New PacketFixture()
        Dim expiry As Long = fx.CreatedAt + fx.Ttl * 1000L
        Using rig As New Rig(nowEpochMs:=expiry)
            Assert.Equal(TicketBoxStatus.Refused, rig.Opened.Status)
            Assert.Equal(TicketRefusal.PacketExpired, rig.Opened.Refusal)
            Assert.Null(rig.Opened.ValueKey)
        End Using
        Using rig As New Rig(nowEpochMs:=expiry - 1L)
            Assert.Equal(TicketBoxStatus.Opened, rig.Opened.Status)
        End Using
    End Sub

    <Fact>
    Public Sub OpenBox_AnUnsafeNameIsRefused_AndWrongSenderOrKeyOrAddresseeIsSkipped()
        Dim fx As New PacketFixture()
        Using rig As New Rig(fx.PayloadText(files:=fx.FilesJson(0, "../evil.txt")))
            Assert.Equal(TicketBoxStatus.Refused, rig.Opened.Status)
            Assert.Equal(TicketRefusal.FileNameUnsafe, rig.Opened.Refusal)
        End Using
        Using rig As New Rig()
            ' the record names another source device: the box is not judged, nothing is answered
            Dim other As TicketOpenedBox = TicketPacket.OpenBox(rig.Box, rig.Fx.PacketId, "dev-someone-else", rig.Receiver.Id, rig.Receiver.Key, Function(id As String) rig.Sender.Key.Kem, rig.Fx.CreatedAt)
            Assert.Equal(TicketBoxStatus.Skipped, other.Status)
            ' a key this device does not trust for the sender
            Using stranger As New SealedTestDevice("dev-stranger")
                Dim untrusted As TicketOpenedBox = TicketPacket.OpenBox(rig.Box, rig.Fx.PacketId, rig.Sender.Id, rig.Receiver.Id, rig.Receiver.Key, Function(id As String) stranger.Key.Kem, rig.Fx.CreatedAt)
                Assert.Equal(TicketBoxStatus.Skipped, untrusted.Status)
                ' a box addressed to another device only
                Dim notForMe As TicketOpenedBox = TicketPacket.OpenBox(rig.Box, rig.Fx.PacketId, rig.Sender.Id, stranger.Id, stranger.Key, Function(id As String) rig.Sender.Key.Kem, rig.Fx.CreatedAt)
                Assert.Equal(TicketBoxStatus.Skipped, notForMe.Status)
            End Using
            ' no key trusted at all
            Dim none As TicketOpenedBox = TicketPacket.OpenBox(rig.Box, rig.Fx.PacketId, rig.Sender.Id, rig.Receiver.Id, rig.Receiver.Key, Function(id As String) CStr(Nothing), rig.Fx.CreatedAt)
            Assert.Equal(TicketBoxStatus.Skipped, none.Status)
        End Using
    End Sub

    <Fact>
    Public Sub OpenBox_ABoxMovedToAnotherPacketDoesNotOpen()
        Using rig As New Rig()
            ' the context is the id the box was found under: the same box under another id fails its tag
            Dim moved As TicketOpenedBox = TicketPacket.OpenBox(rig.Box, "another-packet", rig.Sender.Id, rig.Receiver.Id, rig.Receiver.Key, Function(id As String) rig.Sender.Key.Kem, rig.Fx.CreatedAt)
            Assert.Equal(TicketBoxStatus.Refused, moved.Status)
            Assert.Equal(TicketRefusal.ManifestInvalidJson, moved.Refusal)
        End Using
    End Sub

    ' ------------------------------------------------------------------ the deposit

    <Fact>
    Public Sub Deposit_RoundTripPlacesEveryFileByteForByte_ManifestLast()
        Using rig As New Rig()
            Dim placed As New List(Of String)
            Dim manifestEarly As Boolean = False
            Dim onPlaced As Action(Of String) = Sub(name As String)
                                                    placed.Add(name)
                                                    If name <> "manifest.json" AndAlso File.Exists(Path.Combine(rig.PacketFolder, "manifest.json")) Then manifestEarly = True
                                                End Sub
            Dim result As TicketDepositResult = rig.Deposit(onPlaced)
            Assert.Equal(TicketDepositOutcome.Deposited, result.Outcome)
            Assert.Null(result.Refusal)
            Assert.Equal(rig.Fx.Names.Concat(New String() {"manifest.json"}).ToArray(), placed.ToArray())
            Assert.Equal(New String() {"text.md", "voice-note.m4a", "screenshot-01.png", "app-log.txt"}, rig.Fx.Names.ToArray())
            Assert.False(manifestEarly)
            For i As Integer = 0 To rig.Fx.Names.Count - 1
                Assert.Equal(rig.Fx.FileBytes(i), File.ReadAllBytes(Path.Combine(rig.PacketFolder, rig.Fx.Names(i))))
            Next
            Assert.Equal(rig.Fx.Manifest, File.ReadAllBytes(Path.Combine(rig.PacketFolder, "manifest.json")))
            ' exactly the five files of the packet: no temporary name and no mark is left for the listener to find
            Dim names As List(Of String) = Directory.GetFileSystemEntries(rig.PacketFolder).Select(Function(p As String) Path.GetFileName(p)).OrderBy(Function(n As String) n, StringComparer.Ordinal).ToList()
            Assert.Equal(New String() {"app-log.txt", "manifest.json", "screenshot-01.png", "text.md", "voice-note.m4a"}, names.ToArray())
            Assert.Equal(TicketInboxState.Present, TicketReceiver.Probe(rig.Inbox.Root, rig.Fx.PacketId))
        End Using
    End Sub

    <Fact>
    Public Sub Deposit_NoManifestExistsUntilEveryPayloadFileIsComplete()
        Using rig As New Rig()
            Dim seenManifestDuringPlacement As Boolean = False
            Dim seenTemporariesAtManifest As Integer = -1
            Dim onPlaced As Action(Of String) = Sub(name As String)
                                                    Dim manifest As String = Path.Combine(rig.PacketFolder, "manifest.json")
                                                    If name = "manifest.json" Then
                                                        seenTemporariesAtManifest = Directory.GetFiles(rig.PacketFolder, "*.fmspart").Length
                                                    ElseIf File.Exists(manifest) Then
                                                        seenManifestDuringPlacement = True
                                                    End If
                                                End Sub
            Assert.Equal(TicketDepositOutcome.Deposited, rig.Deposit(onPlaced).Outcome)
            Assert.False(seenManifestDuringPlacement)
            Assert.Equal(0, seenTemporariesAtManifest)
        End Using
    End Sub

    <Fact>
    Public Sub Deposit_OneChangedSealedByteRefusesAndPlacesNothing()
        For Each at As Integer In New Integer() {0, 100, 1500, 1956}
            Using rig As New Rig(tamperAt:=at)
                Dim result As TicketDepositResult = rig.Deposit()
                Assert.Equal(TicketDepositOutcome.Refused, result.Outcome)
                Assert.Equal(TicketRefusal.FileHashMismatch, result.Refusal)
                Assert.True(NewIsEmpty(rig.Inbox.Root))
                Assert.Equal(TicketInboxState.Absent, TicketReceiver.Probe(rig.Inbox.Root, rig.Fx.PacketId))
            End Using
        Next
    End Sub

    <Fact>
    Public Sub Deposit_AWrongFileDigestInThePayloadRefusesAndPlacesNothing()
        Dim fx As New PacketFixture()
        Dim placedAnything As Boolean = False
        Using rig As New Rig(fx.PayloadText(files:=fx.FilesJson(2, sha256:=New String("0"c, 64))))
            Assert.Equal(TicketBoxStatus.Opened, rig.Opened.Status)
            Dim result As TicketDepositResult = rig.Deposit(Sub(name As String) placedAnything = True)
            Assert.Equal(TicketDepositOutcome.Refused, result.Outcome)
            Assert.Equal(TicketRefusal.FileHashMismatch, result.Refusal)
            Assert.False(placedAnything)
            Assert.True(NewIsEmpty(rig.Inbox.Root))
        End Using
    End Sub

    <Fact>
    Public Sub Deposit_AWrongManifestDigestOrSizeRefusesAndPlacesNothing()
        Dim fx As New PacketFixture()
        Using rig As New Rig(fx.PayloadText(manifestSha:=New String("0"c, 64)))
            Dim result As TicketDepositResult = rig.Deposit()
            Assert.Equal(TicketDepositOutcome.Refused, result.Outcome)
            Assert.Equal(TicketRefusal.ManifestInvalidJson, result.Refusal)
            Assert.True(NewIsEmpty(rig.Inbox.Root))
        End Using
        ' stated file sizes that are not the real ones, with the total kept, shift the split: the digest of the first file fails
        ' and nothing is placed
        Assert.True(fx.Sizes(1) > 0L)
        Using rig As New Rig(fx.PayloadText(files:=fx.FilesJson(shiftSizes:=True)))
            Dim result As TicketDepositResult = rig.Deposit()
            Assert.Equal(TicketDepositOutcome.Refused, result.Outcome)
            Assert.Equal(TicketRefusal.FileHashMismatch, result.Refusal)
            Assert.True(NewIsEmpty(rig.Inbox.Root))
        End Using
    End Sub

    <Fact>
    Public Sub Deposit_ASealedSizeThatIsNotTheComputedOneIsRefusedBeforeAnyRead()
        Using rig As New Rig()
            Using src As New MemoryStream(rig.SealedBytes, False)
                Dim result As TicketDepositResult = TicketReceiver.Deposit(rig.Inbox.Root, rig.Opened.Payload, src, rig.SealedBytes.LongLength + 1L, rig.Opened.ValueKey)
                Assert.Equal(TicketDepositOutcome.Refused, result.Outcome)
                Assert.Equal(TicketRefusal.TotalSizeMismatch, result.Refusal)
                Assert.Equal(0L, src.Position)
            End Using
            ' extra bytes after the sealed ones in a seekable source are the same refusal
            Dim longer As Byte() = rig.SealedBytes.Concat(New Byte() {1}).ToArray()
            Using src As New MemoryStream(longer, False)
                Dim result As TicketDepositResult = TicketReceiver.Deposit(rig.Inbox.Root, rig.Opened.Payload, src, rig.SealedBytes.LongLength, rig.Opened.ValueKey)
                Assert.Equal(TicketRefusal.TotalSizeMismatch, result.Refusal)
            End Using
            Assert.True(NewIsEmpty(rig.Inbox.Root))
        End Using
    End Sub

    <Fact>
    Public Sub Deposit_ATruncatedSourceRefusesAndLeavesNothing()
        Using rig As New Rig()
            Dim cut As Byte() = rig.SealedBytes.Take(rig.SealedBytes.Length - 10).ToArray()
            ' the sealed size the server states is the right one; the bytes that arrived are short (an unseekable source: no length check)
            Using src As New NonSeekableStream(cut)
                Dim result As TicketDepositResult = TicketReceiver.Deposit(rig.Inbox.Root, rig.Opened.Payload, src, rig.SealedBytes.LongLength, rig.Opened.ValueKey)
                Assert.Equal(TicketDepositOutcome.Refused, result.Outcome)
                Assert.True(NewIsEmpty(rig.Inbox.Root))
            End Using
        End Using
    End Sub

    Private NotInheritable Class NonSeekableStream
        Inherits MemoryStream

        Public Sub New(bytes As Byte())
            MyBase.New(bytes, False)
        End Sub

        Public Overrides ReadOnly Property CanSeek As Boolean
            Get
                Return False
            End Get
        End Property
    End Class

    <Fact>
    Public Sub Deposit_AnExistingPacketIsNeverOverwritten()
        ' in done/, failed/ and processing/
        For Each where_ As String In New String() {"done", "failed", "processing"}
            Using rig As New Rig()
                Dim existing As String = Path.Combine(rig.Inbox.Root, where_, rig.Fx.PacketId)
                Directory.CreateDirectory(existing)
                File.WriteAllText(Path.Combine(existing, "sentinel.txt"), "keep")
                Dim result As TicketDepositResult = rig.Deposit()
                Assert.Equal(TicketDepositOutcome.AlreadyPresent, result.Outcome)
                Assert.True(TicketReceiver.IsPresent(rig.Inbox.Root, rig.Fx.PacketId))
                Assert.Equal("keep", File.ReadAllText(Path.Combine(existing, "sentinel.txt")))
                Assert.False(Directory.Exists(rig.PacketFolder))
            End Using
        Next
        ' a deposited packet in new/
        Using rig As New Rig()
            Directory.CreateDirectory(rig.PacketFolder)
            File.WriteAllText(Path.Combine(rig.PacketFolder, "manifest.json"), "old")
            File.WriteAllText(Path.Combine(rig.PacketFolder, "text.md"), "old text")
            Assert.Equal(TicketDepositOutcome.AlreadyPresent, rig.Deposit().Outcome)
            Assert.Equal("old", File.ReadAllText(Path.Combine(rig.PacketFolder, "manifest.json")))
            Assert.Equal("old text", File.ReadAllText(Path.Combine(rig.PacketFolder, "text.md")))
        End Using
        ' a folder of that name in new/ that this receiver did not make (someone else's upload) is left alone too
        Using rig As New Rig()
            Directory.CreateDirectory(rig.PacketFolder)
            File.WriteAllText(Path.Combine(rig.PacketFolder, "text.md"), "being uploaded")
            Assert.Equal(TicketDepositOutcome.AlreadyPresent, rig.Deposit().Outcome)
            Assert.Equal("being uploaded", File.ReadAllText(Path.Combine(rig.PacketFolder, "text.md")))
        End Using
    End Sub

    <Fact>
    Public Sub Deposit_ACrashedDepositOfThisReceiverIsRecognisedAndRedone()
        Using rig As New Rig()
            Directory.CreateDirectory(rig.PacketFolder)
            File.WriteAllText(Path.Combine(rig.PacketFolder, "manifest.json.fmspart"), "")
            File.WriteAllText(Path.Combine(rig.PacketFolder, "text.md.fmspart"), "half")
            File.WriteAllText(Path.Combine(rig.PacketFolder, "text.md"), "stale")
            Assert.Equal(TicketInboxState.Leftover, TicketReceiver.Probe(rig.Inbox.Root, rig.Fx.PacketId))
            Assert.False(TicketReceiver.IsPresent(rig.Inbox.Root, rig.Fx.PacketId))
            Assert.Equal(TicketDepositOutcome.Deposited, rig.Deposit().Outcome)
            Assert.Equal(rig.Fx.FileBytes(0), File.ReadAllBytes(Path.Combine(rig.PacketFolder, "text.md")))
            Assert.Equal(5, Directory.GetFiles(rig.PacketFolder).Length)
        End Using
    End Sub

    <Fact>
    Public Sub Deposit_AMissingInboxIsAFailureNotARefusal()
        Using rig As New Rig()
            Using src As New MemoryStream(rig.SealedBytes, False)
                Dim result As TicketDepositResult = TicketReceiver.Deposit(Path.Combine(rig.Inbox.Root, "no-such-inbox"), rig.Opened.Payload, src, rig.SealedBytes.LongLength, rig.Opened.ValueKey)
                Assert.Equal(TicketDepositOutcome.Failed, result.Outcome)
                Assert.Null(result.Refusal)
                Assert.False(Directory.Exists(Path.Combine(rig.Inbox.Root, "no-such-inbox")))
            End Using
        End Using
    End Sub

    ' ------------------------------------------------------------------ the verdict

    <Fact>
    Public Sub Verdict_FromResultJson_CarriesExactlyItsFourMembers()
        Using inbox As New TempDir()
            Dim folder As String = Path.Combine(inbox.Root, "done", "p1")
            Directory.CreateDirectory(folder)
            File.WriteAllText(Path.Combine(folder, "result.json"),
                              "{""packetId"":""p1"",""tickets"":[""fms-a:T-1"",""fms-b:T-2""],""verdict"":""filed"",""at"":""2026-11-23T01:00:00Z"",""execution"":{""x"":1},""builds"":[1],""publishIntent"":true}")
            Dim v As TicketVerdict = TicketReceiver.ReadVerdict(inbox.Root, "p1")
            Assert.NotNull(v)
            Assert.False(v.IsRefusal)
            Dim clear As Byte() = v.ToClearBytes()
            Assert.Equal(New String() {"packetId", "tickets", "verdict", "at"}, MemberNames(clear).ToArray())
            Using doc As JsonDocument = JsonDocument.Parse(clear)
                Assert.Equal("p1", doc.RootElement.GetProperty("packetId").GetString())
                Assert.Equal(New String() {"fms-a:T-1", "fms-b:T-2"}, doc.RootElement.GetProperty("tickets").EnumerateArray().Select(Function(e As JsonElement) e.GetString()).ToArray())
                Assert.Equal("filed", doc.RootElement.GetProperty("verdict").GetString())
                Assert.Equal("2026-11-23T01:00:00Z", doc.RootElement.GetProperty("at").GetString())
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub Verdict_FromReasonJson_CarriesExactlyErrorAndDetail()
        Using inbox As New TempDir()
            Dim folder As String = Path.Combine(inbox.Root, "failed", "p2")
            Directory.CreateDirectory(folder)
            File.WriteAllText(Path.Combine(folder, "reason.json"), "{""error"":""DedupHit"",""detail"":""already filed"",""extra"":7}")
            Dim v As TicketVerdict = TicketReceiver.ReadVerdict(inbox.Root, "p2")
            Assert.NotNull(v)
            Assert.True(v.IsRefusal)
            Dim clear As Byte() = v.ToClearBytes()
            Assert.Equal(New String() {"error", "detail"}, MemberNames(clear).ToArray())
            Assert.Equal("{""error"":""DedupHit"",""detail"":""already filed""}", Encoding.UTF8.GetString(clear))
        End Using
    End Sub

    <Fact>
    Public Sub Verdict_NothingYetOrUnusableIsNothing()
        Using inbox As New TempDir()
            Assert.Null(TicketReceiver.ReadVerdict(inbox.Root, "p3"))
            Directory.CreateDirectory(Path.Combine(inbox.Root, "done", "p3"))
            File.WriteAllText(Path.Combine(inbox.Root, "done", "p3", "result.json"), "{""packetId"":")
            Assert.Null(TicketReceiver.ReadVerdict(inbox.Root, "p3"))
            Directory.CreateDirectory(Path.Combine(inbox.Root, "failed", "p4"))
            File.WriteAllText(Path.Combine(inbox.Root, "failed", "p4", "reason.json"), "{""detail"":""no error name""}")
            Assert.Null(TicketReceiver.ReadVerdict(inbox.Root, "p4"))
            Assert.Null(TicketReceiver.ReadVerdict(inbox.Root, "../p3"))
        End Using
    End Sub

    <Fact>
    Public Sub Verdict_ProjectsFileIsReadBytesOrNothing()
        Using inbox As New TempDir()
            Assert.Null(TicketReceiver.ReadProjects(inbox.Root))
            File.WriteAllText(Path.Combine(inbox.Root, "projects.json"), "{""schemaVersion"":1}")
            Assert.Equal(Encoding.UTF8.GetBytes("{""schemaVersion"":1}"), TicketReceiver.ReadProjects(inbox.Root))
        End Using
    End Sub

    ' ------------------------------------------------------------------ item GS: the shortening

    Private Shared Function SealerTo(sender As SealedTestDevice, receiver As SealedTestDevice, packetId As String) As Func(Of Byte(), String)
        Return Function(clear As Byte()) As String
                   Dim recipients As New List(Of ExchangeSealedRecipient) From {New ExchangeSealedRecipient(sender.Id, sender.Key.Kem)}
                   Dim r As ExchangeSealResult = ExchangeSealedBoxes.Seal(clear, ExchangeSealedContext.TicketResult(packetId), receiver.Id, receiver.Key, recipients)
                   Return If(r.Succeeded, r.Box.ToJson(), Nothing)
               End Function
    End Function

    Private Shared Function OpenVerdictBox(boxJson As String, sender As SealedTestDevice, receiver As SealedTestDevice, packetId As String) As Byte()
        Dim box As ExchangeSealedBox = Nothing
        Assert.True(ExchangeSealedBox.TryParse(boxJson, box))
        Dim opened As ExchangeSealedOpenResult = ExchangeSealedBoxes.Open(box, sender.Id, sender.Key, ExchangeSealedContext.TicketResult(packetId), Function(id As String) receiver.Key.Kem)
        Assert.True(opened.Succeeded)
        Return opened.Payload
    End Function

    <Fact>
    Public Sub Shortening_AResultKeepsPacketIdAndTicketsAndFitsTheFrame()
        Using sender As New SealedTestDevice("dev-sender"), receiver As New SealedTestDevice("dev-receiver")
            Dim sealer As Func(Of Byte(), String) = SealerTo(sender, receiver, "p1")
            Dim tickets As New List(Of String) From {"fms-a:T-1", "fms-b:T-2"}
            Dim verdict As TicketVerdict = TicketVerdict.ForResult("p1", tickets, New String("v"c, 300000), "2026-11-23T01:00:00Z")
            ' the whole verdict does not fit: measured, not assumed
            Assert.True(TicketPacket.StatesFrameBytes("p1", sealer(verdict.ToClearBytes())) > ExchangeWire.MaxFrameAuthenticated)
            Dim fit As TicketFittedVerdict = TicketPacket.Fit("p1", verdict, sealer)
            Assert.True(fit.Fits)
            Assert.True(fit.LadderIndex >= 1)
            Assert.True(fit.FrameBytes <= ExchangeWire.MaxFrameAuthenticated)
            Assert.Equal(fit.FrameBytes, TicketPacket.StatesFrameBytes("p1", fit.BoxJson))
            Dim clear As Byte() = OpenVerdictBox(fit.BoxJson, sender, receiver, "p1")
            Assert.Equal(New String() {"packetId", "tickets", "verdict", "at"}, MemberNames(clear).ToArray())
            Using doc As JsonDocument = JsonDocument.Parse(clear)
                Assert.Equal("p1", doc.RootElement.GetProperty("packetId").GetString())
                Assert.Equal(tickets.ToArray(), doc.RootElement.GetProperty("tickets").EnumerateArray().Select(Function(e As JsonElement) e.GetString()).ToArray())
                Assert.Equal("2026-11-23T01:00:00Z", doc.RootElement.GetProperty("at").GetString())
                Dim kept As String = doc.RootElement.GetProperty("verdict").GetString()
                Assert.True(kept.Length > 0 AndAlso kept.Length <= TicketPacket.ShorteningLadder(fit.LadderIndex))
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub Shortening_ARefusalKeepsTheErrorName()
        Using sender As New SealedTestDevice("dev-sender"), receiver As New SealedTestDevice("dev-receiver")
            Dim sealer As Func(Of Byte(), String) = SealerTo(sender, receiver, "p9")
            Dim verdict As TicketVerdict = TicketVerdict.ForRefusal("FileHashMismatch", New String("d"c, 400000))
            Dim fit As TicketFittedVerdict = TicketPacket.Fit("p9", verdict, sealer)
            Assert.True(fit.Fits)
            Assert.True(fit.FrameBytes <= ExchangeWire.MaxFrameAuthenticated)
            Dim clear As Byte() = OpenVerdictBox(fit.BoxJson, sender, receiver, "p9")
            Assert.Equal(New String() {"error", "detail"}, MemberNames(clear).ToArray())
            Using doc As JsonDocument = JsonDocument.Parse(clear)
                Assert.Equal("FileHashMismatch", doc.RootElement.GetProperty("error").GetString())
                Assert.True(doc.RootElement.GetProperty("detail").GetString().Length <= 16384)
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub Shortening_AVerdictThatAlreadyFitsIsNotCut_AndTheLastStepIsTheLimit()
        Using sender As New SealedTestDevice("dev-sender"), receiver As New SealedTestDevice("dev-receiver")
            Dim sealer As Func(Of Byte(), String) = SealerTo(sender, receiver, "p5")
            Dim small As TicketVerdict = TicketVerdict.ForResult("p5", New String() {"fms-a:T-1"}, "filed", "2026-11-23T01:00:00Z")
            Dim whole As TicketFittedVerdict = TicketPacket.Fit("p5", small, sealer)
            Assert.True(whole.Fits)
            Assert.Equal(0, whole.LadderIndex)
            ' a limit that only the text-free verdict meets: the ladder runs to its end, and one byte less fits nothing
            Dim long5000 As TicketVerdict = TicketVerdict.ForResult("p5", New String() {"fms-a:T-1"}, New String("v"c, 5000), "2026-11-23T01:00:00Z")
            Dim bare As Integer = TicketPacket.StatesFrameBytes("p5", sealer(long5000.Shortened(0).ToClearBytes()))
            Dim atLimit As TicketFittedVerdict = TicketPacket.Fit("p5", long5000, sealer, bare)
            Assert.True(atLimit.Fits)
            Assert.Equal(TicketPacket.ShorteningLadder.Length - 1, atLimit.LadderIndex)
            Dim below As TicketFittedVerdict = TicketPacket.Fit("p5", long5000, sealer, bare - 1)
            Assert.False(below.Fits)
            Assert.Null(below.BoxJson)
        End Using
    End Sub

    <Fact>
    Public Sub Shortening_NeverCutsInsideASurrogatePair()
        Dim text As String = "a" & ChrW(&HD83D) & ChrW(&HDE00) & "b"
        ' "a" is 1 byte, the emoji 4: a cut at 2 or 3 or 4 bytes keeps only "a"; 5 keeps the pair; 6 keeps all
        Assert.Equal("a", TicketPacket.TruncateUtf8(text, 2))
        Assert.Equal("a", TicketPacket.TruncateUtf8(text, 4))
        Assert.Equal("a" & ChrW(&HD83D) & ChrW(&HDE00), TicketPacket.TruncateUtf8(text, 5))
        Assert.Equal(text, TicketPacket.TruncateUtf8(text, 6))
        Assert.Equal("", TicketPacket.TruncateUtf8(text, 0))
        Assert.Equal("", TicketPacket.TruncateUtf8(Nothing, 10))
    End Sub

    ' ------------------------------------------------------------------ the settings

    <Fact>
    Public Sub Settings_AreOffByDefault_ReadingWritesNothing_AndNamesAreShareValues()
        Dim port As New MemoryPort()
        Dim settings As New TicketReceiveSettings(port, Function(f As String) True)
        Assert.False(settings.IsEnabled())
        Assert.False(settings.IsActive())
        Assert.Equal("", settings.InboxFolder())
        Assert.Equal(0, port.Writes)
        Assert.Equal("Share_TicketReceiveEnabled", TicketReceiveSettings.EnabledValueName)
        Assert.Equal("Share_TicketInboxFolder", TicketReceiveSettings.InboxFolderValueName)
        For Each name As String In TicketReceiveSettings.AllNames
            Assert.StartsWith("Share_", name)
        Next
    End Sub

    <Fact>
    Public Sub Settings_ActiveOnlyWhenOnAndTheFolderExists()
        Using inbox As New TempDir()
            Dim port As New MemoryPort()
            Dim settings As New TicketReceiveSettings(port)
            settings.SetInboxFolder(inbox.Root)
            Assert.False(settings.IsActive())
            settings.SetEnabled(True)
            Assert.True(settings.IsEnabled())
            Assert.True(settings.IsActive())
            settings.SetInboxFolder(Path.Combine(inbox.Root, "gone"))
            Assert.True(settings.IsEnabled())
            Assert.False(settings.IsActive())
            settings.SetInboxFolder("relative\folder")
            Assert.False(settings.IsActive())
            settings.SetInboxFolder(inbox.Root)
            settings.SetEnabled(False)
            Assert.False(settings.IsActive())
        End Using
    End Sub

    <Fact>
    Public Sub Settings_ChangedIsRaisedOnlyForARealChange_AndAClearedFolderIsDeleted()
        Dim port As New MemoryPort()
        Dim settings As New TicketReceiveSettings(port, Function(f As String) True)
        Dim raised As Integer = 0
        AddHandler settings.Changed, Sub(s As Object, e As EventArgs) raised += 1
        settings.SetEnabled(False)
        Assert.Equal(0, raised)
        settings.SetEnabled(True)
        settings.SetEnabled(True)
        Assert.Equal(1, raised)
        settings.SetInboxFolder("  C:\Inbox  ")
        Assert.Equal("C:\Inbox", settings.InboxFolder())
        settings.SetInboxFolder("C:\Inbox")
        Assert.Equal(2, raised)
        settings.SetInboxFolder("")
        Assert.Equal(3, raised)
        Assert.False(port.Values.ContainsKey(TicketReceiveSettings.InboxFolderValueName))
        Assert.Equal("1", port.Values(TicketReceiveSettings.EnabledValueName))
    End Sub

    <Fact>
    Public Sub Settings_InboxFolderExists_And_Apply_Writes_Atomically_With_One_Event()
        Dim port As New MemoryPort()
        Dim existing As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {"C:\InboxA"}
        Dim settings As New TicketReceiveSettings(port, Function(f As String) existing.Contains(f))
        Dim raised As Integer = 0
        AddHandler settings.Changed, Sub(s As Object, e As EventArgs) raised += 1

        Assert.False(settings.InboxFolderExists())
        Dim changed As Boolean = False
        Assert.True(settings.Apply(True, "C:\InboxA", changed))
        Assert.True(changed)
        Assert.Equal(1, raised)
        Assert.True(settings.IsEnabled())
        Assert.True(settings.InboxFolderExists())
        Assert.True(settings.IsActive())

        ' Turning off keeps InboxFolderExists True while IsActive becomes False.
        Assert.True(settings.Apply(False, Nothing, changed))
        Assert.True(changed)
        Assert.Equal(2, raised)
        Assert.False(settings.IsEnabled())
        Assert.True(settings.InboxFolderExists())
        Assert.False(settings.IsActive())

        ' Repeating unchanged Apply raises no event.
        Assert.True(settings.Apply(False, Nothing, changed))
        Assert.False(changed)
        Assert.Equal(2, raised)
    End Sub

    ' ------------------------------------------------------------------ the state

    <Fact>
    Public Sub State_ReadingCreatesNothing_AndAnotherDeviceSeesNothing()
        Using dir As New TempDir()
            Dim folder As String = Path.Combine(dir.Root, "entry")
            Dim state As New TicketAgentState(folder, "dev-1")
            Assert.Empty(state.Pending(1000L))
            Assert.False(state.RoleDeclared())
            Assert.Equal("", state.ProjectsSha256())
            Assert.False(Directory.Exists(folder))
            Assert.True(state.AddPending("p1", "dev-sender", 5000L))
            Assert.True(File.Exists(Path.Combine(folder, TicketAgentState.FileName)))
            Dim other As New TicketAgentState(folder, "dev-2")
            Assert.Empty(other.Pending(5001L))
            Assert.Single(New TicketAgentState(folder, "dev-1").Pending(5001L))
        End Using
    End Sub

    <Fact>
    Public Sub State_PendingSurvivesAReload_IsDroppedSevenDaysAfterAck_AndRemovedWhenSent()
        Using dir As New TempDir()
            Dim ack As Long = 1000000L
            Dim state As New TicketAgentState(dir.Root, "dev-1")
            Assert.True(state.AddPending("p1", "dev-s1", ack))
            Assert.True(state.AddPending("p2", "dev-s2", ack + 10L))
            Assert.True(state.AddPending("p1", "dev-other", ack + 99L))
            Dim reloaded As IReadOnlyList(Of TicketPendingVerdict) = New TicketAgentState(dir.Root, "dev-1").Pending(ack + 1L)
            Assert.Equal(2, reloaded.Count)
            Assert.Equal("p1", reloaded(0).PacketId)
            Assert.Equal("dev-s1", reloaded(0).SenderDeviceId)
            Assert.Equal(ack, reloaded(0).AckAtEpochMs)
            Assert.Equal("p2", reloaded(1).PacketId)
            ' one millisecond before the seventh day it is still pending, at the seventh day the first is gone
            Assert.Equal(2, state.Pending(ack + TicketAgentState.PendingKeepMs - 1L).Count)
            Dim afterWeek As IReadOnlyList(Of TicketPendingVerdict) = state.Pending(ack + TicketAgentState.PendingKeepMs)
            Assert.Single(afterWeek)
            Assert.Equal("p2", afterWeek(0).PacketId)
            Assert.Single(New TicketAgentState(dir.Root, "dev-1").Pending(ack + TicketAgentState.PendingKeepMs))
            state.RemovePending("p2")
            Assert.Empty(New TicketAgentState(dir.Root, "dev-1").Pending(ack + TicketAgentState.PendingKeepMs))
        End Using
    End Sub

    <Fact>
    Public Sub State_KeepsTheProjectsMarkAndTheRole_WritesAtomically_AndForgets()
        Using dir As New TempDir()
            Dim state As New TicketAgentState(dir.Root, "dev-1")
            state.SetProjectsSha256(New String("a"c, 64))
            state.SetRoleDeclared(True)
            state.AddPending("p1", "dev-s1", 1L)
            Dim again As New TicketAgentState(dir.Root, "dev-1")
            Assert.Equal(New String("a"c, 64), again.ProjectsSha256())
            Assert.True(again.RoleDeclared())
            Assert.Single(again.Pending(2L))
            ' no temporary file is left beside the state
            Assert.Equal(New String() {TicketAgentState.FileName}, Directory.GetFiles(dir.Root).Select(Function(p As String) Path.GetFileName(p)).ToArray())
            ' the file holds no secret: only its own members
            Using doc As JsonDocument = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(dir.Root, TicketAgentState.FileName)))
                Dim names As List(Of String) = doc.RootElement.EnumerateObject().Select(Function(p As JsonProperty) p.Name).ToList()
                Assert.Equal(New String() {"schemaVersion", "deviceId", "roleDeclared", "projectsSha256", "pending", "attempts"}, names.ToArray())
            End Using
            state.Forget()
            Assert.False(File.Exists(Path.Combine(dir.Root, TicketAgentState.FileName)))
            Assert.Empty(New TicketAgentState(dir.Root, "dev-1").Pending(2L))
        End Using
    End Sub

    <Fact>
    Public Sub State_ACorruptFileCountsAsEmpty_AndABadPacketIdIsNotKept()
        Using dir As New TempDir()
            File.WriteAllText(Path.Combine(dir.Root, TicketAgentState.FileName), "{ not json")
            Dim state As New TicketAgentState(dir.Root, "dev-1")
            Assert.Empty(state.Pending(0L))
            Assert.False(state.AddPending("../escape", "dev-s1", 1L))
            Assert.False(state.AddPending("p1", "", 1L))
            Assert.True(state.AddPending("p1", "dev-s1", 1L))
            Assert.Single(state.Pending(2L))
        End Using
    End Sub

    ' ------------------------------------------------------------------ the state: R3, R5 and the back-off of R1

    ''' <summary>A state file of the shape the class writes, made by hand so a test can plant many entries without writing them one by one.</summary>
    Private Shared Sub WriteStateFile(statePath As String, deviceId As String, pendingCount As Integer, attemptCount As Integer, attemptNotBefore As Long)
        Dim sb As New StringBuilder()
        sb.Append("{""schemaVersion"":1,""deviceId"":").Append(Q(deviceId)).Append(",""roleDeclared"":false,""projectsSha256"":"""",""pending"":[")
        For i As Integer = 0 To pendingCount - 1
            If i > 0 Then sb.Append(","c)
            sb.Append("{""packetId"":""p").Append(i.ToString(Inv)).Append(""",""senderDeviceId"":""dev-s"",""ackAtEpochMs"":").Append((1000 + i).ToString(Inv)).Append("}"c)
        Next
        sb.Append("],""attempts"":[")
        For i As Integer = 0 To attemptCount - 1
            If i > 0 Then sb.Append(","c)
            sb.Append("{""packetId"":""a").Append(i.ToString(Inv)).Append(""",""count"":1,""notBeforeEpochMs"":").Append(attemptNotBefore.ToString(Inv)).Append(",""lastAtEpochMs"":").Append((1000000 + i).ToString(Inv)).Append("}"c)
        Next
        sb.Append("]}")
        Directory.CreateDirectory(Path.GetDirectoryName(statePath))
        File.WriteAllText(statePath, sb.ToString())
    End Sub

    Private Shared Function StateArrayLength(statePath As String, member As String) As Integer
        Using doc As JsonDocument = JsonDocument.Parse(File.ReadAllBytes(statePath))
            Return doc.RootElement.GetProperty(member).GetArrayLength()
        End Using
    End Function

    <Fact>
    Public Sub State_AFileThatCannotBeReadIsNotAnEmptyOne_NoWriterReplacesIt()
        Using dir As New TempDir()
            Dim statePath As String = Path.Combine(dir.Root, TicketAgentState.FileName)
            Dim state As New TicketAgentState(dir.Root, "dev-1")
            Assert.True(state.AddPending("p1", "dev-s1", 1L))
            state.SetRoleDeclared(True)
            Dim before As String = Convert.ToHexString(File.ReadAllBytes(statePath))
            ' a backup or antivirus tool holds the file: reading it gives a sharing violation
            Using held As New FileStream(statePath, FileMode.Open, FileAccess.Read, FileShare.None)
                Assert.False(state.AddPending("p2", "dev-s2", 2L))
                state.SetRoleDeclared(False)
                state.SetProjectsSha256(New String("a"c, 64))
                state.RemovePending("p1")
                Assert.Equal(0, state.NoteFailure("p3", 3L))
                state.ClearAttempt("p3")
                Assert.Empty(state.Pending(5L))
            End Using
            ' released: not one byte changed, nothing was moved aside, and the owed verdict is still owed
            Assert.Equal(before, Convert.ToHexString(File.ReadAllBytes(statePath)))
            Assert.False(File.Exists(statePath & TicketAgentState.BadSuffix))
            Assert.True(state.RoleDeclared())
            Dim owed As IReadOnlyList(Of TicketPendingVerdict) = state.Pending(5L)
            Assert.Single(owed)
            Assert.Equal("p1", owed(0).PacketId)
            Assert.True(state.AddPending("p2", "dev-s2", 2L))
            Assert.Equal(2, state.Pending(5L).Count)
        End Using
    End Sub

    <Theory>
    <InlineData("{ not json")>
    <InlineData("not json at all")>
    <InlineData("[1,2]")>
    <InlineData("{}")>
    <InlineData("{""deviceId"":5}")>
    <InlineData("{""schemaVersion"":1,""roleDeclared"":true}")>
    Public Sub State_ACorruptFileIsMovedAsideBeforeAFreshOneStarts(content As String)
        Using dir As New TempDir()
            Dim statePath As String = Path.Combine(dir.Root, TicketAgentState.FileName)
            Dim badPath As String = statePath & TicketAgentState.BadSuffix
            File.WriteAllText(badPath, "an older quarantined file")
            File.WriteAllText(statePath, content)
            Dim state As New TicketAgentState(dir.Root, "dev-1")
            ' a reader sees an empty state and moves nothing
            Assert.Empty(state.Pending(0L))
            Assert.Equal(content, File.ReadAllText(statePath))
            Assert.Equal("an older quarantined file", File.ReadAllText(badPath))
            ' the first writer moves it to `.bad` (replacing the older one) and starts a fresh file
            Assert.True(state.AddPending("p1", "dev-s1", 1L))
            Assert.Equal(content, File.ReadAllText(badPath))
            Dim owed As IReadOnlyList(Of TicketPendingVerdict) = New TicketAgentState(dir.Root, "dev-1").Pending(2L)
            Assert.Single(owed)
            Assert.Equal("p1", owed(0).PacketId)
        End Using
    End Sub

    <Fact>
    Public Sub State_AFileOverTheSizeCapIsMovedAside_AnEmptyOneAndAnotherDevicesAreJustReplaced()
        Using dir As New TempDir()
            Dim statePath As String = Path.Combine(dir.Root, TicketAgentState.FileName)
            Dim badPath As String = statePath & TicketAgentState.BadSuffix
            File.WriteAllBytes(statePath, New Byte(4 * 1024 * 1024) {})
            Dim state As New TicketAgentState(dir.Root, "dev-1")
            Assert.Empty(state.Pending(0L))
            Assert.True(state.AddPending("p1", "dev-s1", 1L))
            Assert.Equal(4L * 1024L * 1024L + 1L, New FileInfo(badPath).Length)
            File.Delete(badPath)
            ' a zero-length file holds nothing worth keeping
            File.WriteAllBytes(statePath, New Byte() {})
            Assert.True(New TicketAgentState(dir.Root, "dev-1").AddPending("p2", "dev-s1", 1L))
            Assert.False(File.Exists(badPath))
            ' a file written for another device id is empty for this one and is replaced, not quarantined
            Assert.Empty(New TicketAgentState(dir.Root, "dev-2").Pending(2L))
            Assert.True(New TicketAgentState(dir.Root, "dev-2").AddPending("p3", "dev-s3", 1L))
            Assert.False(File.Exists(badPath))
            Assert.Empty(New TicketAgentState(dir.Root, "dev-1").Pending(2L))
        End Using
    End Sub

    <Fact>
    Public Sub State_TheOldestOwedVerdictIsDroppedAtTheCap_AndTheCountIsReported()
        Using dir As New TempDir()
            WriteStateFile(Path.Combine(dir.Root, TicketAgentState.FileName), "dev-1", TicketAgentState.MaxPending, 0, 0L)
            Dim state As New TicketAgentState(dir.Root, "dev-1")
            Dim reported As New List(Of Integer)
            state.PendingDropped = Sub(count As Integer) reported.Add(count)
            ' an id that is already owed changes nothing and reports nothing
            Assert.True(state.AddPending("p5", "dev-s", 99L))
            Assert.Empty(reported)
            Assert.True(state.AddPending("fresh", "dev-s", 99L))
            Assert.Equal(New Integer() {1}, reported.ToArray())
            Dim owed As IReadOnlyList(Of TicketPendingVerdict) = state.Pending(5000L)
            Assert.Equal(TicketAgentState.MaxPending, owed.Count)
            Assert.Equal("p1", owed(0).PacketId)
            Assert.Equal("fresh", owed(owed.Count - 1).PacketId)
        End Using
    End Sub

    <Fact>
    Public Sub State_BackoffLadder_Is2_5_15_60Minutes_ThenEverySixHours()
        Const minute As Long = 60000L
        Assert.Equal(2L * minute, TicketAgentState.BackoffMs(0))
        Assert.Equal(2L * minute, TicketAgentState.BackoffMs(1))
        Assert.Equal(5L * minute, TicketAgentState.BackoffMs(2))
        Assert.Equal(15L * minute, TicketAgentState.BackoffMs(3))
        Assert.Equal(60L * minute, TicketAgentState.BackoffMs(4))
        Assert.Equal(360L * minute, TicketAgentState.BackoffMs(5))
        Assert.Equal(360L * minute, TicketAgentState.BackoffMs(6))
        Assert.Equal(360L * minute, TicketAgentState.BackoffMs(Integer.MaxValue))
    End Sub

    <Fact>
    Public Sub State_AFailedPacketIsNotFetchedAgainUntilItsBackoffEnds_AndTheCountSurvivesAReload()
        Using dir As New TempDir()
            Const minute As Long = 60000L
            Dim t0 As Long = 5000000L
            Dim state As New TicketAgentState(dir.Root, "dev-1")
            Assert.False(state.IsBackedOff("p1", t0))
            Assert.Equal(1, state.NoteFailure("p1", t0))
            Assert.True(state.IsBackedOff("p1", t0))
            Assert.True(state.IsBackedOff("p1", t0 + 2L * minute - 1L))
            Assert.False(state.IsBackedOff("p1", t0 + 2L * minute))
            Assert.False(state.IsBackedOff("p2", t0))
            ' a new process reads the same file; the second failure waits 5 minutes from its own time
            Dim again As New TicketAgentState(dir.Root, "dev-1")
            Assert.True(again.IsBackedOff("p1", t0 + 1L))
            Assert.Equal(2, again.NoteFailure("p1", t0 + 2L * minute))
            Assert.True(again.IsBackedOff("p1", t0 + 2L * minute + 5L * minute - 1L))
            Assert.False(again.IsBackedOff("p1", t0 + 2L * minute + 5L * minute))
            Assert.Equal(3, again.NoteFailure("p1", t0 + 8L * minute))
            Assert.Equal(1, again.NoteFailure("p2", t0 + 8L * minute))
            ' a packet that left the queue loses its count; the next failure starts the ladder again
            again.ClearAttempt("p1")
            Assert.False(again.IsBackedOff("p1", t0 + 8L * minute))
            Assert.True(again.IsBackedOff("p2", t0 + 8L * minute))
            Assert.Equal(1, again.NoteFailure("p1", t0 + 9L * minute))
            ' a bad id is never kept
            Assert.Equal(0, again.NoteFailure("../x", t0))
        End Using
    End Sub

    <Fact>
    Public Sub State_ABackoffFurtherAheadThanTheLongestOneIsIgnored_ACorruptEntryIsSkipped()
        Using dir As New TempDir()
            Const hour As Long = 3600000L
            Dim t0 As Long = 50L * hour
            Dim state As New TicketAgentState(dir.Root, "dev-1")
            For i As Integer = 1 To 6
                state.NoteFailure("p1", t0)
            Next
            Assert.True(state.IsBackedOff("p1", t0))
            Assert.True(state.IsBackedOff("p1", t0 + 5L * hour))
            ' the clock was set back by a day: an entry six hours ahead is the longest wait, more than that is a changed clock
            Assert.False(state.IsBackedOff("p1", t0 - 7L * hour))
            ' a hand-made file with bad entries: the good one is read, the others are skipped
            File.WriteAllText(Path.Combine(dir.Root, TicketAgentState.FileName),
                              "{""deviceId"":""dev-1"",""pending"":[],""attempts"":[1,{""packetId"":""../x"",""count"":1,""notBeforeEpochMs"":9,""lastAtEpochMs"":9}," &
                              "{""packetId"":""g1"",""count"":0,""notBeforeEpochMs"":9,""lastAtEpochMs"":9},{""packetId"":""g2"",""count"":2}," &
                              "{""packetId"":""ok"",""count"":2,""notBeforeEpochMs"":" & (t0 + hour).ToString(Inv) & ",""lastAtEpochMs"":" & t0.ToString(Inv) & "}]}")
            Assert.True(state.IsBackedOff("ok", t0))
            Assert.False(state.IsBackedOff("g1", 1L))
            Assert.False(state.IsBackedOff("g2", 1L))
        End Using
    End Sub

    <Fact>
    Public Sub State_FailedAttemptsAreBounded_AndDroppedSevenDaysAfterTheLastFailure()
        Using dir As New TempDir()
            Dim statePath As String = Path.Combine(dir.Root, TicketAgentState.FileName)
            Dim now As Long = 2000000L
            WriteStateFile(statePath, "dev-1", 0, TicketAgentState.MaxAttempts, 9000000L)
            Dim state As New TicketAgentState(dir.Root, "dev-1")
            Assert.True(state.IsBackedOff("a0", now))
            ' one more failure at the cap: the oldest one goes, the size stays
            Assert.Equal(1, state.NoteFailure("fresh", now))
            Assert.Equal(TicketAgentState.MaxAttempts, StateArrayLength(statePath, "attempts"))
            Assert.False(state.IsBackedOff("a0", now))
            Assert.True(state.IsBackedOff("a1", now))
            Assert.True(state.IsBackedOff("fresh", now))
            ' 7 days after the last failure of an entry it is dropped, with the same rule as an owed verdict (and the file is rewritten)
            Dim lastOfBatch As Long = 1000000L + TicketAgentState.MaxAttempts - 1L
            Assert.Empty(state.Pending(lastOfBatch + TicketAgentState.PendingKeepMs - 1L))
            Assert.Equal(2, StateArrayLength(statePath, "attempts"))
            Assert.Empty(state.Pending(now + TicketAgentState.PendingKeepMs))
            Assert.Equal(0, StateArrayLength(statePath, "attempts"))
        End Using
    End Sub

    <Fact>
    Public Sub State_ForgetAlsoRemovesTheQuarantinedFile()
        Using dir As New TempDir()
            Dim statePath As String = Path.Combine(dir.Root, TicketAgentState.FileName)
            File.WriteAllText(statePath, "{ not json")
            Dim state As New TicketAgentState(dir.Root, "dev-1")
            Assert.True(state.AddPending("p1", "dev-s1", 1L))
            Assert.True(File.Exists(statePath & TicketAgentState.BadSuffix))
            state.Forget()
            Assert.Empty(Directory.GetFiles(dir.Root))
        End Using
    End Sub

    ' --- Sza.AtomicFile migration (FMSWIN-1407) ---

    Private Shared Function ExpectedIndentedTicketState(roleDeclared As Boolean) As Byte()
        Using ms As New MemoryStream()
            Using w As New Utf8JsonWriter(ms, New JsonWriterOptions With {.Indented = True})
                w.WriteStartObject()
                w.WriteNumber("schemaVersion", 1)
                w.WriteString("deviceId", "dev-1")
                w.WriteBoolean("roleDeclared", roleDeclared)
                w.WriteString("projectsSha256", "")
                w.WriteStartArray("pending")
                w.WriteStartObject()
                w.WriteString("packetId", "p1")
                w.WriteString("senderDeviceId", "dev-s1")
                w.WriteNumber("ackAtEpochMs", 1234L)
                w.WriteEndObject()
                w.WriteEndArray()
                w.WriteStartArray("attempts")
                w.WriteEndArray()
                w.WriteEndObject()
            End Using
            Return ms.ToArray()
        End Using
    End Function

    <Fact>
    Public Sub State_PreChangeFixture_ReadsUnchanged_AndResavesByteIdentically()
        Using dir As New TempDir()
            Dim statePath As String = Path.Combine(dir.Root, TicketAgentState.FileName)
            Dim fixture As Byte() = ExpectedIndentedTicketState(False)
            File.WriteAllBytes(statePath, fixture)
            Dim state As New TicketAgentState(dir.Root, "dev-1")
            Assert.Single(state.Pending(2000L))
            Assert.Equal(fixture, File.ReadAllBytes(statePath))

            state.SetRoleDeclared(True)
            Assert.Equal(ExpectedIndentedTicketState(True), File.ReadAllBytes(statePath))
            Assert.Empty(Directory.GetFiles(dir.Root, "*.tmp"))
        End Using
    End Sub

    <Fact>
    Public Sub State_StaleTmpFile_IsReplacedAndRemovedOnSave()
        Using dir As New TempDir()
            Dim statePath As String = Path.Combine(dir.Root, TicketAgentState.FileName)
            File.WriteAllText(statePath & ".tmp", "stale-temp")
            Dim state As New TicketAgentState(dir.Root, "dev-1")
            Assert.True(state.AddPending("p1", "dev-s1", 10L))
            Assert.Single(state.Pending(20L))
            Assert.Empty(Directory.GetFiles(dir.Root, "*.tmp"))
        End Using
    End Sub

    <Fact>
    Public Sub State_Save_RetriesTransientLock_AndReturnsFalseOnPersistentLockWithoutTmpLeak()
        Using dir As New TempDir()
            Dim statePath As String = Path.Combine(dir.Root, TicketAgentState.FileName)
            Dim state As New TicketAgentState(dir.Root, "dev-1")
            Assert.True(state.AddPending("p1", "dev-s1", 10L))

            Using ready As New System.Threading.ManualResetEventSlim(False),
                  release As New System.Threading.ManualResetEventSlim(False)
                Dim holder As System.Threading.Tasks.Task = System.Threading.Tasks.Task.Run(
                    Sub()
                        Using lockStream As New FileStream(statePath, FileMode.Open, FileAccess.Read, FileShare.Read)
                            ready.Set()
                            release.Wait(100)
                        End Using
                    End Sub)
                Assert.True(ready.Wait(5000))
                Assert.True(state.AddPending("p2", "dev-s2", 20L))
                holder.GetAwaiter().GetResult()
            End Using
            Assert.Equal(2, state.Pending(30L).Count)
            Assert.Empty(Directory.GetFiles(dir.Root, "*.tmp"))

            Dim before As Byte() = File.ReadAllBytes(statePath)
            Using lockStream As New FileStream(statePath, FileMode.Open, FileAccess.Read, FileShare.Read)
                Assert.False(state.AddPending("p3", "dev-s3", 30L))
            End Using
            Assert.Equal(before, File.ReadAllBytes(statePath))
            Assert.Empty(Directory.GetFiles(dir.Root, "*.tmp"))
        End Using
    End Sub

End Class
