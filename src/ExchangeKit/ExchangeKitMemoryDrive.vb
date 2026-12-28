#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.IO
Imports System.Net
Imports System.Net.Http
Imports System.Text
Imports System.Text.Json.Nodes
Imports System.Threading

' FMSWIN-0962: the in-memory Drive (appDataFolder, v3) behind ExchangeKitDriveStore.CreateInMemory - the calls the kit's Drive
' client makes (list with paging, about, folder create, multipart create, media update, resumable upload, download, delete),
' with the server's clock in ServerNow and the `Date` header taken from it. No token endpoint: the in-memory store hands the
' client a fixed bearer that never leaves the process. Friend: a host reaches it only through the opaque public store.

Friend NotInheritable Class ExchangeKitMemoryDriveHandler
    Inherits HttpMessageHandler

    Friend Const RootId As String = "rootAppData"

    Private NotInheritable Class Item
        Public Id As String = ""
        Public Name As String = ""
        Public MimeType As String = "application/octet-stream"
        Public ParentId As String = ""
        Public Content As Byte() = Array.Empty(Of Byte)()
        Public CreatedTime As DateTimeOffset
        Public ModifiedTime As DateTimeOffset
        Public AppProperties As New Dictionary(Of String, String)(StringComparer.Ordinal)

        Public ReadOnly Property IsFolder As Boolean
            Get
                Return MimeType = "application/vnd.google-apps.folder"
            End Get
        End Property
    End Class

    Private NotInheritable Class UploadSession
        Public Name As String = ""
        Public ParentId As String = ""
        Public MimeType As String = ""
        Public Total As Long
        Public Received As New MemoryStream()
    End Class

    Private ReadOnly _lock As New Object()
    Private ReadOnly _items As New List(Of Item)
    Private ReadOnly _sessions As New Dictionary(Of String, UploadSession)(StringComparer.Ordinal)
    Private _nextId As Integer = 1
    Private _serverNow As DateTimeOffset

    Friend Sub New(serverNow As DateTimeOffset)
        _serverNow = serverNow
    End Sub

    Friend Property QuotaLimit As Long = 15L * 1024 * 1024 * 1024
    Friend Property QuotaUsage As Long

    Friend ReadOnly Property ServerNow As DateTimeOffset
        Get
            SyncLock _lock
                Return _serverNow
            End SyncLock
        End Get
    End Property

    Friend Sub Advance(span As TimeSpan)
        SyncLock _lock
            _serverNow = _serverNow + span
        End SyncLock
    End Sub

    Friend ReadOnly Property FileCount As Integer
        Get
            SyncLock _lock
                Return _items.Count
            End SyncLock
        End Get
    End Property

    Protected Overrides Async Function SendAsync(request As HttpRequestMessage, cancellationToken As CancellationToken) As Task(Of HttpResponseMessage)
        Dim query As New Dictionary(Of String, String)(StringComparer.Ordinal)
        For Each pair As String In request.RequestUri.Query.TrimStart("?"c).Split("&"c)
            If pair.Length = 0 Then Continue For
            Dim eq As Integer = pair.IndexOf("="c)
            query(Uri.UnescapeDataString(If(eq < 0, pair, pair.Substring(0, eq)))) = If(eq < 0, "", Uri.UnescapeDataString(pair.Substring(eq + 1)))
        Next
        Dim body As Byte() = Array.Empty(Of Byte)()
        Dim contentType As String = ""
        Dim range As Headers.ContentRangeHeaderValue = Nothing
        If request.Content IsNot Nothing Then
            body = Await request.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(False)
            contentType = If(request.Content.Headers.ContentType IsNot Nothing, request.Content.Headers.ContentType.ToString(), "")
            range = request.Content.Headers.ContentRange
        End If
        SyncLock _lock
            Dim response As HttpResponseMessage = Route(request.Method.Method, request.RequestUri.AbsolutePath, query, body, contentType, range)
            response.Headers.Date = _serverNow
            Return response
        End SyncLock
    End Function

    Private Function Route(method As String, path As String, query As Dictionary(Of String, String), body As Byte(), contentType As String,
                           range As Headers.ContentRangeHeaderValue) As HttpResponseMessage
        Const FilesPath As String = "/drive/v3/files"
        Const UploadPath As String = "/upload/drive/v3/files"
        Const ResumePath As String = "/upload/resumable/"
        If path = FilesPath AndAlso method = "GET" Then Return List(query)
        If path = FilesPath AndAlso method = "POST" Then Return CreateFolder(body)
        If path = "/drive/v3/about" AndAlso method = "GET" Then Return About()
        If path.StartsWith(FilesPath & "/", StringComparison.Ordinal) AndAlso method = "GET" Then Return Download(path.Substring(FilesPath.Length + 1))
        If path.StartsWith(FilesPath & "/", StringComparison.Ordinal) AndAlso method = "DELETE" Then Return Delete(path.Substring(FilesPath.Length + 1))
        If path = UploadPath AndAlso method = "POST" Then
            Dim kind As String = Nothing
            query.TryGetValue("uploadType", kind)
            Return If(kind = "resumable", StartResumable(body), CreateMultipart(body, contentType))
        End If
        If path.StartsWith(UploadPath & "/", StringComparison.Ordinal) AndAlso method = "PATCH" Then Return Patch(path.Substring(UploadPath.Length + 1), body)
        If path.StartsWith(ResumePath, StringComparison.Ordinal) AndAlso method = "PUT" Then Return ResumeUpload(path.Substring(ResumePath.Length), body, contentType, range)
        Return Failure(404, "notFound")
    End Function

    Private Shared Function Failure(status As Integer, reason As String) As HttpResponseMessage
        Dim text As String = "{""error"":{""code"":" & status.ToString(Globalization.CultureInfo.InvariantCulture) & ",""errors"":[{""reason"":""" & reason & """}]}}"
        Return New HttpResponseMessage(CType(status, HttpStatusCode)) With {.Content = New StringContent(text, Encoding.UTF8, "application/json")}
    End Function

    Private Shared Function Json(node As JsonNode) As HttpResponseMessage
        Return New HttpResponseMessage(HttpStatusCode.OK) With {.Content = New StringContent(node.ToJsonString(), Encoding.UTF8, "application/json")}
    End Function

    Private Shared Function Stamp(value As DateTimeOffset) As String
        Return value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", Globalization.CultureInfo.InvariantCulture)
    End Function

    Private Shared Function ItemJson(f As Item) As JsonObject
        Dim obj As New JsonObject()
        obj("id") = f.Id
        obj("name") = f.Name
        obj("mimeType") = f.MimeType
        If Not f.IsFolder Then obj("size") = f.Content.Length.ToString(Globalization.CultureInfo.InvariantCulture)
        obj("createdTime") = Stamp(f.CreatedTime)
        obj("modifiedTime") = Stamp(f.ModifiedTime)
        obj("parents") = New JsonArray(JsonValue.Create(f.ParentId))
        If f.AppProperties.Count > 0 Then
            Dim props As New JsonObject()
            For Each pair As KeyValuePair(Of String, String) In f.AppProperties
                props(pair.Key) = pair.Value
            Next
            obj("appProperties") = props
        End If
        Return obj
    End Function

    Private Function Add(name As String, mimeType As String, content As Byte(), parentId As String, props As Dictionary(Of String, String)) As Item
        Dim f As New Item() With {
            .Id = "m" & _nextId.ToString(Globalization.CultureInfo.InvariantCulture),
            .Name = name, .MimeType = mimeType, .Content = content,
            .ParentId = If(parentId = "appDataFolder", RootId, parentId),
            .CreatedTime = _serverNow, .ModifiedTime = _serverNow}
        _nextId += 1
        If props IsNot Nothing Then
            For Each pair As KeyValuePair(Of String, String) In props
                f.AppProperties(pair.Key) = pair.Value
            Next
        End If
        _items.Add(f)
        Return f
    End Function

    Private Function List(query As Dictionary(Of String, String)) As HttpResponseMessage
        Const PageSize As Integer = 1000
        Dim offset As Integer = 0
        Dim token As String = Nothing
        If query.TryGetValue("pageToken", token) Then Integer.TryParse(token, offset)
        Dim files As New JsonArray()
        For Each f As Item In _items.Skip(offset).Take(PageSize)
            files.Add(ItemJson(f))
        Next
        Dim root As New JsonObject()
        root("files") = files
        If offset + PageSize < _items.Count Then root("nextPageToken") = (offset + PageSize).ToString(Globalization.CultureInfo.InvariantCulture)
        Return Json(root)
    End Function

    Private Function About() As HttpResponseMessage
        Dim quota As New JsonObject()
        If QuotaLimit > 0 Then quota("limit") = QuotaLimit.ToString(Globalization.CultureInfo.InvariantCulture)
        Dim used As Long = QuotaUsage + _items.Sum(Function(f) CLng(f.Content.Length))
        quota("usage") = used.ToString(Globalization.CultureInfo.InvariantCulture)
        Dim root As New JsonObject()
        root("storageQuota") = quota
        Return Json(root)
    End Function

    Private Function CreateFolder(body As Byte()) As HttpResponseMessage
        Dim meta As JsonObject = CType(JsonNode.Parse(body), JsonObject)
        Return Json(ItemJson(Add(CStr(meta("name")), CStr(meta("mimeType")), Array.Empty(Of Byte)(), CStr(meta("parents")(0)), Nothing)))
    End Function

    Private Function CreateMultipart(body As Byte(), contentType As String) As HttpResponseMessage
        Dim metadataJson As String = ""
        Dim media As Byte() = Nothing
        Dim mediaType As String = ""
        If Not ParseMultipart(body, contentType, metadataJson, media, mediaType) Then Return Failure(400, "badRequest")
        Dim meta As JsonObject = CType(JsonNode.Parse(metadataJson), JsonObject)
        Dim props As Dictionary(Of String, String) = Nothing
        Dim propsNode As JsonNode = meta("appProperties")
        If propsNode IsNot Nothing Then
            props = New Dictionary(Of String, String)(StringComparer.Ordinal)
            For Each pair As KeyValuePair(Of String, JsonNode) In CType(propsNode, JsonObject)
                props(pair.Key) = CStr(pair.Value)
            Next
        End If
        Return Json(ItemJson(Add(CStr(meta("name")), mediaType, media, CStr(meta("parents")(0)), props)))
    End Function

    Private Shared Function ParseMultipart(body As Byte(), contentType As String, ByRef metadataJson As String, ByRef media As Byte(), ByRef mediaType As String) As Boolean
        Dim at As Integer = contentType.IndexOf("boundary=", StringComparison.OrdinalIgnoreCase)
        If at < 0 Then Return False
        Dim boundary As String = contentType.Substring(at + "boundary=".Length).Trim().Trim(""""c)
        Dim semicolon As Integer = boundary.IndexOf(";"c)
        If semicolon >= 0 Then boundary = boundary.Substring(0, semicolon).Trim().Trim(""""c)
        Dim text As String = ExchangeCompat.Latin1.GetString(body)
        Dim delimiter As String = "--" & boundary
        Dim parts As New List(Of String)
        Dim position As Integer = text.IndexOf(delimiter, StringComparison.Ordinal)
        While position >= 0
            Dim start As Integer = position + delimiter.Length
            If start + 2 > text.Length OrElse text.Substring(start, 2) = "--" Then Exit While
            start += 2
            Dim nextAt As Integer = text.IndexOf(delimiter, start, StringComparison.Ordinal)
            If nextAt < 0 Then Exit While
            parts.Add(text.Substring(start, nextAt - 2 - start))
            position = nextAt
        End While
        If parts.Count <> 2 Then Return False
        Dim headerEnd0 As Integer = parts(0).IndexOf(vbCrLf & vbCrLf, StringComparison.Ordinal)
        Dim headerEnd1 As Integer = parts(1).IndexOf(vbCrLf & vbCrLf, StringComparison.Ordinal)
        If headerEnd0 < 0 OrElse headerEnd1 < 0 Then Return False
        metadataJson = Encoding.UTF8.GetString(ExchangeCompat.Latin1.GetBytes(parts(0).Substring(headerEnd0 + 4)))
        media = ExchangeCompat.Latin1.GetBytes(parts(1).Substring(headerEnd1 + 4))
        mediaType = "application/octet-stream"
        For Each line As String In parts(1).Substring(0, headerEnd1).Split(New String() {vbCrLf}, StringSplitOptions.RemoveEmptyEntries)
            If line.StartsWith("Content-Type:", StringComparison.OrdinalIgnoreCase) Then mediaType = line.Substring("Content-Type:".Length).Trim()
        Next
        Return True
    End Function

    Private Function Patch(id As String, body As Byte()) As HttpResponseMessage
        Dim f As Item = _items.FirstOrDefault(Function(x) x.Id = id)
        If f Is Nothing Then Return Failure(404, "notFound")
        f.Content = body
        f.ModifiedTime = _serverNow
        Return Json(ItemJson(f))
    End Function

    Private Function Download(id As String) As HttpResponseMessage
        Dim f As Item = _items.FirstOrDefault(Function(x) x.Id = id)
        If f Is Nothing Then Return Failure(404, "notFound")
        Return New HttpResponseMessage(HttpStatusCode.OK) With {.Content = New ByteArrayContent(f.Content)}
    End Function

    Private Function Delete(id As String) As HttpResponseMessage
        Dim f As Item = _items.FirstOrDefault(Function(x) x.Id = id)
        If f Is Nothing Then Return Failure(404, "notFound")
        RemoveTree(f)
        Return New HttpResponseMessage(HttpStatusCode.NoContent)
    End Function

    Private Sub RemoveTree(target As Item)
        For Each child As Item In _items.Where(Function(x) x.ParentId = target.Id).ToList()
            RemoveTree(child)
        Next
        _items.Remove(target)
    End Sub

    Private Function StartResumable(body As Byte()) As HttpResponseMessage
        Dim meta As JsonObject = CType(JsonNode.Parse(body), JsonObject)
        Dim id As String = "s" & _nextId.ToString(Globalization.CultureInfo.InvariantCulture)
        _nextId += 1
        _sessions(id) = New UploadSession() With {.Name = CStr(meta("name")), .ParentId = CStr(meta("parents")(0))}
        Dim response As New HttpResponseMessage(HttpStatusCode.OK)
        response.Headers.Location = New Uri("https://www.googleapis.com/upload/resumable/" & id)
        response.Content = New StringContent("")
        Return response
    End Function

    Private Function ResumeUpload(sessionId As String, body As Byte(), contentType As String, range As Headers.ContentRangeHeaderValue) As HttpResponseMessage
        Dim session As UploadSession = Nothing
        If Not _sessions.TryGetValue(sessionId, session) Then Return Failure(404, "notFound")
        If range IsNot Nothing AndAlso range.Length.HasValue Then session.Total = range.Length.Value
        If body.Length > 0 Then
            If range Is Nothing OrElse Not range.From.HasValue OrElse range.From.Value <> session.Received.Length Then Return Incomplete(session)
            session.Received.Write(body, 0, body.Length)
            session.MimeType = If(contentType.Length > 0, contentType, "application/octet-stream")
        End If
        If session.Total > 0 AndAlso session.Received.Length >= session.Total Then
            Dim f As Item = Add(session.Name, session.MimeType, session.Received.ToArray(), session.ParentId, Nothing)
            _sessions.Remove(sessionId)
            Return Json(ItemJson(f))
        End If
        Return Incomplete(session)
    End Function

    Private Shared Function Incomplete(session As UploadSession) As HttpResponseMessage
        Dim response As New HttpResponseMessage(CType(308, HttpStatusCode))
        If session.Received.Length > 0 Then response.Headers.TryAddWithoutValidation("Range", "bytes=0-" & (session.Received.Length - 1).ToString(Globalization.CultureInfo.InvariantCulture))
        response.Content = New StringContent("")
        Return response
    End Function
End Class

''' <summary>The bearer of the in-memory store: a fixed value that never leaves the process and is not a Google token.</summary>
Friend NotInheritable Class ExchangeKitMemoryDriveTokens
    Implements IExchangeDriveTokens

    Public Function GetAccessTokenAsync(cancellation As CancellationToken) As Task(Of String) Implements IExchangeDriveTokens.GetAccessTokenAsync
        Return Task.FromResult("in-memory")
    End Function

    Public Sub Invalidate() Implements IExchangeDriveTokens.Invalidate
    End Sub
End Class
#End If
