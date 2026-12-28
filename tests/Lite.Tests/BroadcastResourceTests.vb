#If Not NETFRAMEWORK Then
Option Strict On

Imports System
Imports System.Globalization
Imports System.IO
Imports System.IO.Compression
Imports System.Text
Imports Xunit

''' <summary>
''' Deterministic tests for BROADCAST-RESOURCE 1.1 model and reader in Sza.ExchangeKit.Core
''' (FMSWIN-1356). Runs on net10.0-windows via ProjectReference; net48 compilation of
''' BroadcastResource.vb is verified by compile-check across net48;net8.0-windows;net10.0-windows.
''' </summary>
Public Class BroadcastResourceTests

    Private Const SampleDocument As String =
        "{" &
        """schemaVersion"": 1," &
        """kind"": ""broadcast""," &
        """resourceName"": ""Dune (2021)""," &
        """protocol"": ""http""," &
        """mediaKind"": ""video""," &
        """playlist"": false," &
        """itemCount"": 1," &
        """accessPaths"": [" &
        "{ ""kind"": ""lan"", ""host"": ""192.168.1.100"", ""port"": 55272 }," &
        "{ ""kind"": ""ipv6"", ""host"": ""2a02::1"", ""port"": 55272 }," &
        "{ ""kind"": ""portforward"", ""host"": ""46.54.0.135"", ""port"": 55272 }" &
        "]," &
        """path"": ""/b/hT9xAbCd""," &
        """durationSeconds"": 8520," &
        """expiresAt"": ""2026-08-09T21:00:00Z""," &
        """accessNote"": ""Forward port 55272""," &
        """createdAt"": ""2026-08-08T21:00:00Z""" &
        "}"

    <Fact>
    Public Sub ValidV1Document_ReadsEveryField_AndLifetime()
        Dim read As BroadcastResourceRead = BroadcastResourceReader.Read(SampleDocument)
        Assert.True(read.IsAccepted)
        Assert.Equal(BroadcastResourceStatus.Ok, read.Status)

        Dim resource As BroadcastResource = read.Resource
        Assert.NotNull(resource)
        Assert.Equal(1, resource.SchemaVersion)
        Assert.Equal("Dune (2021)", resource.ResourceName)
        Assert.Equal("video", resource.MediaKind)
        Assert.False(resource.Playlist)
        Assert.Equal(1, resource.ItemCount)
        Assert.Equal("/b/hT9xAbCd", resource.Path)
        Assert.Equal(8520L, resource.DurationSeconds)
        Assert.Equal("Forward port 55272", resource.AccessNote)
        Assert.Equal(3, resource.AccessPaths.Count)
        Assert.Equal("lan", resource.AccessPaths(0).Kind)
        Assert.Equal("192.168.1.100", resource.AccessPaths(0).Host)
        Assert.Equal(55272, resource.AccessPaths(0).Port)
        Assert.True(resource.HasLifetime)
        Assert.NotNull(resource.CreatedAt)

        Dim expiry As DateTimeOffset = resource.ExpiresAt.Value
        Assert.False(resource.IsExpiredAt(expiry.AddTicks(-1)))
        Assert.True(resource.IsExpiredAt(expiry))
        Assert.True(resource.IsExpiredAt(expiry.AddTicks(1)))
    End Sub

    <Fact>
    Public Sub EmptyLifetime_MeansUntilRevoked()
        Dim doc As String =
            "{""schemaVersion"":1,""kind"":""broadcast"",""protocol"":""http"",""mediaKind"":""audio""," &
            """itemCount"":1,""accessPaths"":[{""kind"":""lan"",""host"":""192.168.1.100"",""port"":55272}]," &
            """path"":""/b/tok"",""expiresAt"":""""}"
        Dim read As BroadcastResourceRead = BroadcastResourceReader.Read(doc)
        Assert.True(read.IsAccepted)
        Assert.False(read.Resource.HasLifetime)
        Assert.Null(read.Resource.ExpiresAt)
        Assert.False(read.Resource.IsExpiredAt(DateTimeOffset.MaxValue))
    End Sub

    <Fact>
    Public Sub UnknownFieldsIgnored_AndUnknownAccessPathKindsSkipped()
        Dim doc As String =
            "{""schemaVersion"":1,""kind"":""broadcast"",""protocol"":""http"",""mediaKind"":""video""," &
            """itemCount"":1,""aFieldOfTheFuture"":{""anything"":true}," &
            """accessPaths"":[" &
            "{""kind"":""quic"",""host"":""203.0.113.9"",""port"":55272}," &
            "{""kind"":""lan"",""host"":""192.168.1.100"",""port"":55272}," &
            "{""kind"":""lan"",""host"":"""",""port"":55272}," &
            "{""kind"":""lan"",""host"":""192.168.1.101"",""port"":70000}" &
            "],""path"":""/b/tok""}"
        Dim read As BroadcastResourceRead = BroadcastResourceReader.Read(doc)
        Assert.True(read.IsAccepted)
        Assert.Single(read.Resource.AccessPaths)
        Assert.Equal("lan", read.Resource.AccessPaths(0).Kind)
        Assert.Equal("192.168.1.100", read.Resource.AccessPaths(0).Host)
    End Sub

    <Fact>
    Public Sub SchemaVersionGreaterThanOne_IsRefusedAsUnsupportedVersion()
        Dim doc As String = SampleDocument.Replace("""schemaVersion"": 1", """schemaVersion"": 2")
        Dim read As BroadcastResourceRead = BroadcastResourceReader.Read(doc)
        Assert.False(read.IsAccepted)
        Assert.Equal(BroadcastResourceStatus.UnsupportedVersion, read.Status)
        Assert.Null(read.Resource)
    End Sub

    <Theory>
    <InlineData("")>
    <InlineData("   ")>
    <InlineData("not json at all")>
    <InlineData("[1,2,3]")>
    <InlineData("{""some"":""other document""}")>
    <InlineData("{""schemaVersion"":0,""kind"":""broadcast""}")>
    Public Sub NonResourceInputs_ReturnNotResourceDocument(input As String)
        Assert.Equal(BroadcastResourceStatus.NotResourceDocument, BroadcastResourceReader.Read(input).Status)
    End Sub

    <Fact>
    Public Sub MissingKindDiscriminator_ReturnsNotResourceDocument()
        Dim doc As String = SampleDocument.Replace("""kind"": ""broadcast"",", String.Empty)
        Assert.Equal(BroadcastResourceStatus.NotResourceDocument, BroadcastResourceReader.Read(doc).Status)
    End Sub

    <Theory>
    <InlineData("""protocol"": ""http""", """protocol"": ""https""")>
    <InlineData("""path"": ""/b/hT9xAbCd""", """path"": ""b/no-slash""")>
    <InlineData("""path"": ""/b/hT9xAbCd""", """path"": ""/b/token?secret=other""")>
    <InlineData("""path"": ""/b/hT9xAbCd""", """path"": ""/b/token/../other""")>
    <InlineData("""path"": ""/b/hT9xAbCd""", """path"": ""//other.example/b/token""")>
    <InlineData("""path"": ""/b/hT9xAbCd""", """path"": """"")>
    <InlineData("""itemCount"": 1", """itemCount"": 0")>
    <InlineData("""mediaKind"": ""video""", """mediaKind"": ""film""")>
    <InlineData("""expiresAt"": ""2026-08-09T21:00:00Z""", """expiresAt"": ""next tuesday""")>
    <InlineData("""durationSeconds"": 8520", """durationSeconds"": -1")>
    Public Sub MalformedV1Documents_ReturnInvalidDocument(original As String, broken As String)
        Dim doc As String = SampleDocument.Replace(original, broken)
        Assert.Equal(BroadcastResourceStatus.InvalidDocument, BroadcastResourceReader.Read(doc).Status)
    End Sub

    <Theory>
    <InlineData("user:password@other.example")>
    <InlineData("other.example/path")>
    <InlineData("other.example?query")>
    <InlineData("[other.example")>
    <InlineData("[other.example]")>
    Public Sub HostInjection_IsRejected(host As String)
        Dim doc As String = SampleDocument.Replace("192.168.1.100", host).Replace("2a02::1", host).Replace("46.54.0.135", host)
        Assert.Equal(BroadcastResourceStatus.InvalidDocument, BroadcastResourceReader.Read(doc).Status)
    End Sub

    <Fact>
    Public Sub LoneEscapedSurrogate_ReturnsInvalidDocument()
        Dim doc As String = SampleDocument.Replace("Dune (2021)", "\uD800")
        Assert.Equal(BroadcastResourceStatus.InvalidDocument, BroadcastResourceReader.Read(doc).Status)
    End Sub

    <Fact>
    Public Sub CompressedQrPayload_RoundTrips_AndRejectsDecompressionBomb()
        Dim compressed As String = Convert.ToBase64String(Gzip(Encoding.UTF8.GetBytes(SampleDocument)))
        Dim read As BroadcastResourceRead = BroadcastResourceReader.Read(BroadcastResourceReader.CompressedPrefix & compressed)
        Assert.True(read.IsAccepted)
        Assert.Equal("Dune (2021)", read.Resource.ResourceName)
        Assert.Equal("/b/hT9xAbCd", read.Resource.Path)

        Assert.Equal(BroadcastResourceStatus.InvalidDocument, BroadcastResourceReader.Read(BroadcastResourceReader.CompressedPrefix & "!!!not-base64!!!").Status)

        Dim bombBytes As Byte() = Encoding.UTF8.GetBytes(New String(" "c, BroadcastResourceReader.MaximumDocumentBytes + 1))
        Dim bombPayload As String = BroadcastResourceReader.CompressedPrefix & Convert.ToBase64String(Gzip(bombBytes))
        Assert.Equal(BroadcastResourceStatus.InvalidDocument, BroadcastResourceReader.Read(bombPayload).Status)
    End Sub

    <Fact>
    Public Sub AccessPathsOverLimit_AreBoundedAndInterleavedAcrossKinds()
        Dim sb As New StringBuilder()
        sb.Append("{""schemaVersion"":1,""kind"":""broadcast"",""protocol"":""http"",""path"":""/b/tok"",""accessPaths"":[")
        Dim first As Boolean = True
        For i As Integer = 1 To 18
            If Not first Then sb.Append(","c)
            first = False
            sb.Append("{""kind"":""lan"",""host"":""10.0.0.").Append(i.ToString(CultureInfo.InvariantCulture)).Append(""",""port"":8080}")
        Next
        sb.Append(",{""kind"":""ipv6"",""host"":""2a02::1"",""port"":8080}")
        sb.Append(",{""kind"":""portforward"",""host"":""46.54.0.135"",""port"":8080}")
        sb.Append("]}")

        Dim read As BroadcastResourceRead = BroadcastResourceReader.Read(sb.ToString())
        Assert.True(read.IsAccepted)
        Assert.Equal(BroadcastResourceReader.MaximumAccessPaths, read.Resource.AccessPaths.Count)
        Assert.Contains(read.Resource.AccessPaths, Function(p) p.Kind = "ipv6")
        Assert.Contains(read.Resource.AccessPaths, Function(p) p.Kind = "portforward")
    End Sub

    <Fact>
    Public Sub LongResourceName_IsTruncatedWithoutSplittingSurrogatePair()
        Dim prefix As New String("A"c, BroadcastResourceReader.MaximumResourceNameLength - 1)
        Dim emoji As String = Char.ConvertFromUtf32(&H1F600)
        Dim doc As String = SampleDocument.Replace("Dune (2021)", prefix & emoji & "tail")
        Dim read As BroadcastResourceRead = BroadcastResourceReader.Read(doc)
        Assert.True(read.IsAccepted)
        Assert.Equal(BroadcastResourceReader.MaximumResourceNameLength - 1, read.Resource.ResourceName.Length)
        Assert.False(Char.IsHighSurrogate(read.Resource.ResourceName(read.Resource.ResourceName.Length - 1)))
    End Sub

    Private Shared Function Gzip(bytes As Byte()) As Byte()
        Using output As New MemoryStream()
            Using gz As New GZipStream(output, CompressionMode.Compress, leaveOpen:=True)
                gz.Write(bytes, 0, bytes.Length)
            End Using
            Return output.ToArray()
        End Using
    End Function

End Class
#End If
