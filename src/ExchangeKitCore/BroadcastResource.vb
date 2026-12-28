Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

' Ported from StreamsPlayer.Core BroadcastResource.cs and BroadcastResourceReader.cs
' (BROADCAST-RESOURCE 1.1 contract, schemaVersion 1; CANONR-1251 / FMSWIN-1356).
' Multi-targets net48;net8.0-windows;net10.0-windows using System.Text.Json (zero new dependencies).

Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.IO.Compression
Imports System.Linq
Imports System.Text
Imports System.Text.Json

''' <summary>
''' The status of reading a broadcast resource document (BROADCAST-RESOURCE 1.1, schemaVersion 1).
''' An import surface answers a refusal with one sentence, never with an exception.
''' </summary>
Public Enum BroadcastResourceStatus
    ''' <summary>A valid v1 document; <see cref="BroadcastResourceRead.Resource"/> carries it.</summary>
    Ok

    ''' <summary>The text is not a broadcast resource document at all (a random JSON file, an empty read).</summary>
    NotResourceDocument

    ''' <summary>Unmistakably a broadcast resource, written by a version this build cannot honour (schemaVersion above 1).</summary>
    UnsupportedVersion

    ''' <summary>A broadcast resource this build cannot read: a v1 document that is malformed, or a protocol this build does not speak.</summary>
    InvalidDocument
End Enum

''' <summary>
''' The outcome of reading a broadcast resource document. <see cref="Resource"/> is Nothing
''' for every status other than <see cref="BroadcastResourceStatus.Ok"/>.
''' </summary>
Public NotInheritable Class BroadcastResourceRead
    Implements IEquatable(Of BroadcastResourceRead)

    Public Shared ReadOnly NotResourceDocument As New BroadcastResourceRead(BroadcastResourceStatus.NotResourceDocument, Nothing)
    Public Shared ReadOnly UnsupportedVersion As New BroadcastResourceRead(BroadcastResourceStatus.UnsupportedVersion, Nothing)
    Public Shared ReadOnly InvalidDocument As New BroadcastResourceRead(BroadcastResourceStatus.InvalidDocument, Nothing)

    Public Sub New(status As BroadcastResourceStatus, resource As BroadcastResource)
        Me.Status = status
        Me.Resource = resource
    End Sub

    Public ReadOnly Property Status As BroadcastResourceStatus
    Public ReadOnly Property Resource As BroadcastResource

    Public ReadOnly Property IsAccepted As Boolean
        Get
            Return Status = BroadcastResourceStatus.Ok AndAlso Resource IsNot Nothing
        End Get
    End Property

    Public Overloads Function Equals(other As BroadcastResourceRead) As Boolean Implements IEquatable(Of BroadcastResourceRead).Equals
        If other Is Nothing Then Return False
        If Object.ReferenceEquals(Me, other) Then Return True
        Return Status = other.Status AndAlso Object.Equals(Resource, other.Resource)
    End Function

    Public Overrides Function Equals(obj As Object) As Boolean
        Return Equals(TryCast(obj, BroadcastResourceRead))
    End Function

    Public Overrides Function GetHashCode() As Integer
        Dim hash As Integer = CInt(Status)
        If Resource IsNot Nothing Then
            hash = (hash * 397) Xor Resource.GetHashCode()
        End If
        Return hash
    End Function

    Public Overrides Function ToString() As String
        Return "BroadcastResourceRead { Status = " & Status.ToString() & ", HasResource = " & (Resource IsNot Nothing).ToString() & " }"
    End Function

End Class

''' <summary>
''' One address a broadcast resource can be reached on. The URL is composed from the three facts
''' (<c>http://{host}:{port}{path}</c>, IPv6 bracketed) and never transmitted.
''' </summary>
Public NotInheritable Class BroadcastAccessPath
    Implements IEquatable(Of BroadcastAccessPath)

    Public Sub New(kind As String, host As String, port As Integer)
        Me.Kind = kind
        Me.Host = host
        Me.Port = port
    End Sub

    Public ReadOnly Property Kind As String
    Public ReadOnly Property Host As String
    Public ReadOnly Property Port As Integer

    Public Overloads Function Equals(other As BroadcastAccessPath) As Boolean Implements IEquatable(Of BroadcastAccessPath).Equals
        If other Is Nothing Then Return False
        If Object.ReferenceEquals(Me, other) Then Return True
        Return String.Equals(Kind, other.Kind, StringComparison.Ordinal) AndAlso
               String.Equals(Host, other.Host, StringComparison.Ordinal) AndAlso
               Port = other.Port
    End Function

    Public Overrides Function Equals(obj As Object) As Boolean
        Return Equals(TryCast(obj, BroadcastAccessPath))
    End Function

    Public Overrides Function GetHashCode() As Integer
        Dim hash As Integer = If(Kind Is Nothing, 0, StringComparer.Ordinal.GetHashCode(Kind))
        hash = (hash * 397) Xor If(Host Is Nothing, 0, StringComparer.Ordinal.GetHashCode(Host))
        hash = (hash * 397) Xor Port
        Return hash
    End Function

    Public Overrides Function ToString() As String
        Return "BroadcastAccessPath { Kind = " & Kind & ", Host = " & Host & ", Port = " & Port.ToString(CultureInfo.InvariantCulture) & " }"
    End Function

End Class

''' <summary>
''' A <c>.spres</c> broadcast resource document (BROADCAST-RESOURCE 1.1, schemaVersion 1).
''' Ordering of <see cref="AccessPaths"/> is advice; racing them is the contract. Unknown fields
''' are ignored and unknown <see cref="AccessPaths"/> kinds are skipped at read time.
''' </summary>
Public NotInheritable Class BroadcastResource
    Implements IEquatable(Of BroadcastResource)

    ''' <summary>The contract version this build speaks.</summary>
    Public Const SupportedSchemaVersion As Integer = 1

    Public Sub New(schemaVersion As Integer,
                   resourceName As String,
                   mediaKind As String,
                   playlist As Boolean,
                   itemCount As Integer,
                   accessPaths As IReadOnlyList(Of BroadcastAccessPath),
                   path As String,
                   durationSeconds As Long,
                   expiresAt As DateTimeOffset?,
                   accessNote As String,
                   createdAt As DateTimeOffset?)
        Me.SchemaVersion = schemaVersion
        Me.ResourceName = resourceName
        Me.MediaKind = mediaKind
        Me.Playlist = playlist
        Me.ItemCount = itemCount
        Me.AccessPaths = accessPaths
        Me.Path = path
        Me.DurationSeconds = durationSeconds
        Me.ExpiresAt = expiresAt
        Me.AccessNote = accessNote
        Me.CreatedAt = createdAt
    End Sub

    Public ReadOnly Property SchemaVersion As Integer
    Public ReadOnly Property ResourceName As String
    Public ReadOnly Property MediaKind As String
    Public ReadOnly Property Playlist As Boolean
    Public ReadOnly Property ItemCount As Integer
    Public ReadOnly Property AccessPaths As IReadOnlyList(Of BroadcastAccessPath)
    Public ReadOnly Property Path As String
    Public ReadOnly Property DurationSeconds As Long
    Public ReadOnly Property ExpiresAt As DateTimeOffset?
    Public ReadOnly Property AccessNote As String
    Public ReadOnly Property CreatedAt As DateTimeOffset?

    ''' <summary>True when the document carries a lifetime (False = until revoked).</summary>
    Public ReadOnly Property HasLifetime As Boolean
        Get
            Return ExpiresAt.HasValue
        End Get
    End Property

    ''' <summary>True when this resource is past its stated lifetime at <paramref name="now"/>.</summary>
    Public Function IsExpiredAt(now As DateTimeOffset) As Boolean
        Return ExpiresAt.HasValue AndAlso now >= ExpiresAt.Value
    End Function

    Public Overloads Function Equals(other As BroadcastResource) As Boolean Implements IEquatable(Of BroadcastResource).Equals
        If other Is Nothing Then Return False
        If Object.ReferenceEquals(Me, other) Then Return True
        Return SchemaVersion = other.SchemaVersion AndAlso
               String.Equals(ResourceName, other.ResourceName, StringComparison.Ordinal) AndAlso
               String.Equals(MediaKind, other.MediaKind, StringComparison.Ordinal) AndAlso
               Playlist = other.Playlist AndAlso
               ItemCount = other.ItemCount AndAlso
               Object.Equals(AccessPaths, other.AccessPaths) AndAlso
               String.Equals(Path, other.Path, StringComparison.Ordinal) AndAlso
               DurationSeconds = other.DurationSeconds AndAlso
               Nullable.Equals(ExpiresAt, other.ExpiresAt) AndAlso
               String.Equals(AccessNote, other.AccessNote, StringComparison.Ordinal) AndAlso
               Nullable.Equals(CreatedAt, other.CreatedAt)
    End Function

    Public Overrides Function Equals(obj As Object) As Boolean
        Return Equals(TryCast(obj, BroadcastResource))
    End Function

    Public Overrides Function GetHashCode() As Integer
        Dim hash As Integer = SchemaVersion
        hash = (hash * 397) Xor If(ResourceName Is Nothing, 0, StringComparer.Ordinal.GetHashCode(ResourceName))
        hash = (hash * 397) Xor If(MediaKind Is Nothing, 0, StringComparer.Ordinal.GetHashCode(MediaKind))
        hash = (hash * 397) Xor Playlist.GetHashCode()
        hash = (hash * 397) Xor ItemCount
        hash = (hash * 397) Xor If(AccessPaths Is Nothing, 0, AccessPaths.GetHashCode())
        hash = (hash * 397) Xor If(Path Is Nothing, 0, StringComparer.Ordinal.GetHashCode(Path))
        hash = (hash * 397) Xor DurationSeconds.GetHashCode()
        hash = (hash * 397) Xor ExpiresAt.GetHashCode()
        hash = (hash * 397) Xor If(AccessNote Is Nothing, 0, StringComparer.Ordinal.GetHashCode(AccessNote))
        hash = (hash * 397) Xor CreatedAt.GetHashCode()
        Return hash
    End Function

    Public Overrides Function ToString() As String
        Return "BroadcastResource { SchemaVersion = " & SchemaVersion.ToString(CultureInfo.InvariantCulture) &
               ", MediaKind = " & MediaKind & ", Path = " & Path & " }"
    End Function

End Class

''' <summary>
''' Reads a <c>.spres</c> broadcast resource document (BROADCAST-RESOURCE 1.1, schemaVersion 1).
''' Returns a status-bearing result and never throws on hostile or malformed input.
''' Accepts plain UTF-8 JSON and the compressed QR form <c>SPRES1:</c> + base64(gzip(JSON)).
''' </summary>
Public NotInheritable Class BroadcastResourceReader

    ''' <summary>The fixed prefix of the compressed QR payload.</summary>
    Public Const CompressedPrefix As String = "SPRES1:"

    ''' <summary>The byte/character ceiling of one document read.</summary>
    Public Const MaximumDocumentBytes As Integer = 1024 * 1024

    ''' <summary>The maximum number of access paths kept from one document.</summary>
    Public Const MaximumAccessPaths As Integer = 16

    ''' <summary>The longest <c>resourceName</c> kept (UTF-16 units, truncated on text-element boundaries).</summary>
    Public Const MaximumResourceNameLength As Integer = 256

    ''' <summary>The longest <c>accessNote</c> kept (UTF-16 units, truncated on text-element boundaries).</summary>
    Public Const MaximumAccessNoteLength As Integer = 1024

    Private Sub New()
    End Sub

    ''' <summary>Reads one document from text (plain JSON or the compressed QR form).</summary>
    Public Shared Function Read(text As String) As BroadcastResourceRead
        If String.IsNullOrWhiteSpace(text) Then
            Return BroadcastResourceRead.NotResourceDocument
        End If

        Dim trimmed As String = text.Trim()
        If trimmed.Length > MaximumDocumentBytes Then
            Return BroadcastResourceRead.InvalidDocument
        End If
        If trimmed.Length = 0 Then
            Return BroadcastResourceRead.NotResourceDocument
        End If

        If trimmed.StartsWith(CompressedPrefix, StringComparison.OrdinalIgnoreCase) Then
            ' A compressed payload is unmistakably a broadcast resource document; a failure to decode it
            ' is an unreadable document, not "not a document".
            Dim decompressed As String = TryDecompress(trimmed.Substring(CompressedPrefix.Length))
            If decompressed Is Nothing Then
                Return BroadcastResourceRead.InvalidDocument
            End If

            trimmed = decompressed
        End If

        If trimmed.Length > MaximumDocumentBytes OrElse Not trimmed.StartsWith("{", StringComparison.Ordinal) Then
            Return BroadcastResourceRead.NotResourceDocument
        End If

        Try
            Dim options As New JsonDocumentOptions With {
                .MaxDepth = 16,
                .AllowTrailingCommas = False,
                .CommentHandling = JsonCommentHandling.Disallow
            }
            Using document As JsonDocument = JsonDocument.Parse(trimmed, options)
                Return ReadDocument(document.RootElement)
            End Using
        Catch ex As JsonException
            Return BroadcastResourceRead.NotResourceDocument
        Catch ex As InvalidOperationException
            ' JsonElement rejects lone escaped surrogates when a string is materialized.
            Return BroadcastResourceRead.InvalidDocument
        End Try
    End Function

    Private Shared Function ReadDocument(root As JsonElement) As BroadcastResourceRead
        If root.ValueKind <> JsonValueKind.Object Then
            Return BroadcastResourceRead.NotResourceDocument
        End If

        ' schemaVersion first: reject anything greater than supported, by name.
        Dim schemaVersionElement As JsonElement
        Dim schemaVersion As Integer = 0
        If Not root.TryGetProperty("schemaVersion", schemaVersionElement) OrElse
           schemaVersionElement.ValueKind <> JsonValueKind.Number OrElse
           Not schemaVersionElement.TryGetInt32(schemaVersion) Then
            Return BroadcastResourceRead.NotResourceDocument
        End If

        If schemaVersion > BroadcastResource.SupportedSchemaVersion Then
            Return BroadcastResourceRead.UnsupportedVersion
        End If

        If schemaVersion < 1 Then
            Return BroadcastResourceRead.NotResourceDocument
        End If

        ' The reserved discriminator: an unknown kind is not this document.
        Dim kindElement As JsonElement
        If Not root.TryGetProperty("kind", kindElement) OrElse
           kindElement.ValueKind <> JsonValueKind.String OrElse
           Not String.Equals(kindElement.GetString(), "broadcast", StringComparison.Ordinal) Then
            Return BroadcastResourceRead.NotResourceDocument
        End If

        ' protocol is ALWAYS "http" in v1; anything else is a document this build cannot honour.
        Dim protocolElement As JsonElement
        If Not root.TryGetProperty("protocol", protocolElement) OrElse
           protocolElement.ValueKind <> JsonValueKind.String OrElse
           Not String.Equals(protocolElement.GetString(), "http", StringComparison.Ordinal) Then
            Return BroadcastResourceRead.InvalidDocument
        End If

        Dim pathElement As JsonElement
        If Not root.TryGetProperty("path", pathElement) OrElse
           pathElement.ValueKind <> JsonValueKind.String Then
            Return BroadcastResourceRead.InvalidDocument
        End If

        Dim path As String = pathElement.GetString()
        If String.IsNullOrEmpty(path) OrElse
           Not path.StartsWith("/b/", StringComparison.Ordinal) OrElse
           path.Length <= 3 OrElse
           Not IsValidPathToken(path, 3) Then
            Return BroadcastResourceRead.InvalidDocument
        End If

        Dim mediaKind As String = "video"
        Dim mediaKindElement As JsonElement
        If root.TryGetProperty("mediaKind", mediaKindElement) Then
            If mediaKindElement.ValueKind <> JsonValueKind.String Then
                Return BroadcastResourceRead.InvalidDocument
            End If
            Dim mk As String = mediaKindElement.GetString()
            If Not String.Equals(mk, "video", StringComparison.Ordinal) AndAlso
               Not String.Equals(mk, "audio", StringComparison.Ordinal) Then
                Return BroadcastResourceRead.InvalidDocument
            End If
            mediaKind = mk
        End If

        Dim accessPaths As IReadOnlyList(Of BroadcastAccessPath) = ReadAccessPaths(root)
        If accessPaths.Count = 0 Then
            ' One path, many addresses: a document with no usable address cannot be raced.
            Return BroadcastResourceRead.InvalidDocument
        End If

        Dim itemCount As Integer = 1
        Dim itemCountElement As JsonElement
        If root.TryGetProperty("itemCount", itemCountElement) Then
            If itemCountElement.ValueKind <> JsonValueKind.Number OrElse
               Not itemCountElement.TryGetInt32(itemCount) OrElse
               itemCount < 1 Then
                Return BroadcastResourceRead.InvalidDocument
            End If
        End If

        Dim playlist As Boolean = False
        Dim playlistElement As JsonElement
        If root.TryGetProperty("playlist", playlistElement) Then
            If playlistElement.ValueKind <> JsonValueKind.True AndAlso playlistElement.ValueKind <> JsonValueKind.False Then
                Return BroadcastResourceRead.InvalidDocument
            End If
            playlist = playlistElement.GetBoolean()
        End If

        Dim durationSeconds As Long = 0
        Dim durationElement As JsonElement
        If root.TryGetProperty("durationSeconds", durationElement) Then
            If durationElement.ValueKind <> JsonValueKind.Number OrElse
               Not durationElement.TryGetInt64(durationSeconds) OrElse
               durationSeconds < 0 Then
                Return BroadcastResourceRead.InvalidDocument
            End If
        End If

        ' expiresAt: absent, null, or "" = until revoked; a value that does not parse is an invalid document.
        Dim expiresAt As DateTimeOffset? = Nothing
        Dim expiresElement As JsonElement
        If root.TryGetProperty("expiresAt", expiresElement) Then
            If expiresElement.ValueKind = JsonValueKind.String Then
                Dim raw As String = expiresElement.GetString()
                If Not String.IsNullOrEmpty(raw) Then
                    Dim parsed As DateTimeOffset
                    If Not DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, parsed) Then
                        Return BroadcastResourceRead.InvalidDocument
                    End If
                    expiresAt = parsed.ToUniversalTime()
                End If
            ElseIf expiresElement.ValueKind <> JsonValueKind.Null Then
                Return BroadcastResourceRead.InvalidDocument
            End If
        End If

        Dim createdAt As DateTimeOffset? = Nothing
        Dim createdElement As JsonElement
        If root.TryGetProperty("createdAt", createdElement) AndAlso createdElement.ValueKind = JsonValueKind.String Then
            Dim raw As String = createdElement.GetString()
            Dim parsed As DateTimeOffset
            If Not String.IsNullOrEmpty(raw) AndAlso
               DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, parsed) Then
                createdAt = parsed.ToUniversalTime()
            End If
        End If

        Dim itemName As String = TruncateTextElements(StringOrEmpty(root, "resourceName"), MaximumResourceNameLength)
        Dim note As String = TruncateTextElements(StringOrEmpty(root, "accessNote"), MaximumAccessNoteLength)

        Return New BroadcastResourceRead(
            BroadcastResourceStatus.Ok,
            New BroadcastResource(
                schemaVersion,
                itemName,
                mediaKind,
                playlist,
                itemCount,
                accessPaths,
                path,
                durationSeconds,
                expiresAt,
                note,
                createdAt))
    End Function

    ''' <summary>
    ''' Usable access paths in the document's order. Unknown <c>kind</c> entries are skipped
    ''' (the additive channel for v2), as are entries without a valid host or port. At most
    ''' <see cref="MaximumAccessPaths"/> are kept.
    ''' </summary>
    Private Shared Function ReadAccessPaths(root As JsonElement) As IReadOnlyList(Of BroadcastAccessPath)
        Dim pathsElement As JsonElement
        If Not root.TryGetProperty("accessPaths", pathsElement) OrElse pathsElement.ValueKind <> JsonValueKind.Array Then
            Return Array.Empty(Of BroadcastAccessPath)()
        End If

        Dim paths As New List(Of BroadcastAccessPath)()
        For Each entry As JsonElement In pathsElement.EnumerateArray()
            If entry.ValueKind <> JsonValueKind.Object Then Continue For

            Dim kindElement As JsonElement
            If Not entry.TryGetProperty("kind", kindElement) OrElse kindElement.ValueKind <> JsonValueKind.String Then Continue For

            ' Known kinds only: lan, ipv6, portforward.
            Dim kind As String = kindElement.GetString()
            If Not String.Equals(kind, "lan", StringComparison.Ordinal) AndAlso
               Not String.Equals(kind, "ipv6", StringComparison.Ordinal) AndAlso
               Not String.Equals(kind, "portforward", StringComparison.Ordinal) Then
                Continue For
            End If

            Dim hostElement As JsonElement
            If Not entry.TryGetProperty("host", hostElement) OrElse hostElement.ValueKind <> JsonValueKind.String Then Continue For
            Dim host As String = hostElement.GetString()
            If String.IsNullOrWhiteSpace(host) OrElse Not IsHost(host) Then Continue For

            Dim portElement As JsonElement
            Dim port As Integer = 0
            If Not entry.TryGetProperty("port", portElement) OrElse
               portElement.ValueKind <> JsonValueKind.Number OrElse
               Not portElement.TryGetInt32(port) OrElse
               port < 1 OrElse port > 65535 Then
                Continue For
            End If

            ' Each kind is bounded on its own so many lan paths cannot crowd out ipv6 and portforward ones.
            Dim existingCount As Integer = 0
            For Each existing As BroadcastAccessPath In paths
                If String.Equals(existing.Kind, kind, StringComparison.Ordinal) Then existingCount += 1
            Next
            If existingCount < MaximumAccessPaths Then
                paths.Add(New BroadcastAccessPath(kind, host, port))
            End If
        Next

        Return If(paths.Count <= MaximumAccessPaths, paths, InterleaveKinds(paths))
    End Function

    ''' <summary>Takes the first <see cref="MaximumAccessPaths"/> paths kind by kind in turn, preserving each kind's document order.</summary>
    Private Shared Function InterleaveKinds(paths As List(Of BroadcastAccessPath)) As List(Of BroadcastAccessPath)
        Dim byKind As List(Of List(Of BroadcastAccessPath)) = paths.GroupBy(Function(p) p.Kind, StringComparer.Ordinal).Select(Function(g) g.ToList()).ToList()
        Dim result As New List(Of BroadcastAccessPath)(MaximumAccessPaths)
        Dim round As Integer = 0
        While result.Count < MaximumAccessPaths
            Dim any As Boolean = False
            For Each group As List(Of BroadcastAccessPath) In byKind
                If round < group.Count AndAlso result.Count < MaximumAccessPaths Then
                    result.Add(group(round))
                    any = True
                End If
            Next
            If Not any Then Exit While
            round += 1
        End While
        Return result
    End Function

    Private Shared Function IsValidPathToken(path As String, startIndex As Integer) As Boolean
        For i As Integer = startIndex To path.Length - 1
            Dim c As Char = path(i)
            If Not IsAsciiLetterOrDigit(c) AndAlso c <> "-"c AndAlso c <> "_"c Then
                Return False
            End If
        Next
        Return True
    End Function

    Private Shared Function IsAsciiLetterOrDigit(c As Char) As Boolean
        Return (c >= "0"c AndAlso c <= "9"c) OrElse
               (c >= "A"c AndAlso c <= "Z"c) OrElse
               (c >= "a"c AndAlso c <= "z"c)
    End Function

    Private Shared Function IsHost(host As String) As Boolean
        If host.IndexOf("["c) >= 0 OrElse host.IndexOf("]"c) >= 0 Then
            Return host.StartsWith("[", StringComparison.Ordinal) AndAlso
                   host.EndsWith("]", StringComparison.Ordinal) AndAlso
                   host.Length > 2 AndAlso
                   Uri.CheckHostName(host.Substring(1, host.Length - 2)) = UriHostNameType.IPv6
        End If

        Return Uri.CheckHostName(host) <> UriHostNameType.Unknown
    End Function

    Private Shared Function StringOrEmpty(root As JsonElement, propertyName As String) As String
        Dim element As JsonElement
        If root.TryGetProperty(propertyName, element) AndAlso element.ValueKind = JsonValueKind.String Then
            Dim value As String = element.GetString()
            Return If(value, String.Empty)
        End If
        Return String.Empty
    End Function

    ''' <summary>Truncates text to at most <paramref name="maxLength"/> UTF-16 units without splitting a text element.</summary>
    Private Shared Function TruncateTextElements(text As String, maxLength As Integer) As String
        If String.IsNullOrEmpty(text) OrElse maxLength <= 0 Then Return String.Empty
        If text.Length <= maxLength Then Return text

        Dim endIndex As Integer = 0
        While endIndex < text.Length
#If NETFRAMEWORK Then
            Dim elemLen As Integer = StringInfo.GetNextTextElement(text, endIndex).Length
#Else
            Dim elemLen As Integer = StringInfo.GetNextTextElementLength(text, endIndex)
#End If
            Dim nextIndex As Integer = endIndex + elemLen
            If nextIndex > maxLength Then Exit While
            endIndex = nextIndex
        End While

        Return text.Substring(0, endIndex)
    End Function

    ''' <summary>base64(gzip(text)), or Nothing when the payload is invalid or exceeds <see cref="MaximumDocumentBytes"/>.</summary>
    Private Shared Function TryDecompress(base64Payload As String) As String
        Try
            Dim compressed As Byte() = Convert.FromBase64String(base64Payload)
            Using compressedStream As New MemoryStream(compressed)
                Using gzip As New GZipStream(compressedStream, CompressionMode.Decompress)
                    Using decompressed As New MemoryStream()
                        Dim buffer(8191) As Byte
                        While True
                            Dim read As Integer = gzip.Read(buffer, 0, buffer.Length)
                            If read <= 0 Then Exit While
                            If decompressed.Length + read > MaximumDocumentBytes Then
                                Return Nothing
                            End If
                            decompressed.Write(buffer, 0, read)
                        End While
                        If decompressed.Length = 0 OrElse decompressed.Length > MaximumDocumentBytes Then
                            Return Nothing
                        End If
                        Return Encoding.UTF8.GetString(decompressed.ToArray())
                    End Using
                End Using
            End Using
        Catch ex As FormatException
            Return Nothing
        Catch ex As InvalidDataException
            Return Nothing
        Catch ex As IOException
            Return Nothing
        End Try
    End Function

End Class
