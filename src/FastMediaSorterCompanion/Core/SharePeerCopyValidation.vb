#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.Text
Imports System.Text.Json

' FMSWIN-1513: Strict argument validation for REMOTE-CONTROL 0.38 rule 38 / DEVICE-EXCHANGE 1.54 item JU
' direct peer-to-peer SFTP copy verbs (share peer-copy-start, share peer-copy-status, share peer-copy-cancel).
' Zero unknown or secret arguments are accepted; every failure maps cleanly to bad-argument.

''' <summary>Validated arguments for <c>share peer-copy-start</c>. Immutable.</summary>
Friend NotInheritable Class SharePeerCopyStartArgs

    Public ReadOnly Property JobId As String
    Public ReadOnly Property Direction As String
    Public ReadOnly Property SourceResourceId As String
    Public ReadOnly Property SourcePath As String
    Public ReadOnly Property DestinationResourceId As String
    Public ReadOnly Property DestinationPath As String
    Public ReadOnly Property Items As IReadOnlyList(Of String)
    Public ReadOnly Property Collision As String
    Public ReadOnly Property ConnectTimeoutSeconds As Integer

    Friend Sub New(jobId As String,
                   direction As String,
                   sourceResourceId As String,
                   sourcePath As String,
                   destinationResourceId As String,
                   destinationPath As String,
                   items As IReadOnlyList(Of String),
                   collision As String,
                   connectTimeoutSeconds As Integer)
        Me.JobId = jobId
        Me.Direction = direction
        Me.SourceResourceId = sourceResourceId
        Me.SourcePath = sourcePath
        Me.DestinationResourceId = destinationResourceId
        Me.DestinationPath = destinationPath
        Me.Items = items
        Me.Collision = collision
        Me.ConnectTimeoutSeconds = connectTimeoutSeconds
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(SharePeerCopyStartArgs)
    End Function

End Class

''' <summary>Validated arguments for <c>share peer-copy-status</c>. Immutable.</summary>
Friend NotInheritable Class SharePeerCopyStatusArgs

    Public ReadOnly Property JobId As String
    Public ReadOnly Property ItemOffset As Integer
    Public ReadOnly Property ItemLimit As Integer
    Public ReadOnly Property FailureOffset As Integer
    Public ReadOnly Property FailureLimit As Integer

    Friend Sub New(jobId As String,
                   itemOffset As Integer,
                   itemLimit As Integer,
                   failureOffset As Integer,
                   failureLimit As Integer)
        Me.JobId = jobId
        Me.ItemOffset = itemOffset
        Me.ItemLimit = itemLimit
        Me.FailureOffset = failureOffset
        Me.FailureLimit = failureLimit
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(SharePeerCopyStatusArgs)
    End Function

End Class

''' <summary>Validated arguments for <c>share peer-copy-cancel</c>. Immutable.</summary>
Friend NotInheritable Class SharePeerCopyCancelArgs

    Public ReadOnly Property JobId As String

    Friend Sub New(jobId As String)
        Me.JobId = jobId
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(SharePeerCopyCancelArgs)
    End Function

End Class

''' <summary>Outcome of parsing a peer-copy verb argument JSON object.</summary>
Friend NotInheritable Class SharePeerCopyValidationResult(Of T)

    Public ReadOnly Property Ok As Boolean
    Public ReadOnly Property Value As T
    Public ReadOnly Property InvalidField As String
    Public ReadOnly Property Reason As String

    Private Sub New(ok As Boolean, value As T, invalidField As String, reason As String)
        Me.Ok = ok
        Me.Value = value
        Me.InvalidField = If(invalidField, String.Empty)
        Me.Reason = If(reason, String.Empty)
    End Sub

    Friend Shared Function Success(value As T) As SharePeerCopyValidationResult(Of T)
        Return New SharePeerCopyValidationResult(Of T)(True, value, String.Empty, String.Empty)
    End Function

    Friend Shared Function BadArgument(fieldName As String) As SharePeerCopyValidationResult(Of T)
        Return New SharePeerCopyValidationResult(Of T)(False, Nothing, fieldName, RemoteControlRefusal.BadArgument.Token)
    End Function

    Public Overrides Function ToString() As String
        Return NameOf(SharePeerCopyValidationResult(Of T))
    End Function

End Class

''' <summary>Strict JSON argument parsers for the three peer-copy remote verbs (rule 38).</summary>
Friend Module SharePeerCopyValidation

    Private ReadOnly StartAllowedKeys As New HashSet(Of String)(StringComparer.Ordinal) From {
        "job-id",
        "direction",
        "src-resource",
        "src-path",
        "dst-resource",
        "dst-path",
        "items",
        "collision",
        "connect-timeout-seconds"
    }

    Private ReadOnly StatusAllowedKeys As New HashSet(Of String)(StringComparer.Ordinal) From {
        "job-id",
        "item-offset",
        "item-limit",
        "failure-offset",
        "failure-limit"
    }

    Private ReadOnly CancelAllowedKeys As New HashSet(Of String)(StringComparer.Ordinal) From {
        "job-id"
    }

    Friend Function ParseStartArgs(argsJson As String,
                                   Optional allowPush As Boolean = True) As SharePeerCopyValidationResult(Of SharePeerCopyStartArgs)
        Dim properties As Dictionary(Of String, JsonElement) = Nothing
        Dim doc As JsonDocument = Nothing
        If Not TryParseStrictObject(argsJson, StartAllowedKeys, doc, properties) Then
            Return SharePeerCopyValidationResult(Of SharePeerCopyStartArgs).BadArgument("args")
        End If

        Using doc
            Dim jobId As String = Nothing
            If Not TryReadRequiredString(properties, "job-id", jobId) OrElse
               Not RemoteControlPeerCopyValidation.IsValidJobId(jobId) Then
                Return SharePeerCopyValidationResult(Of SharePeerCopyStartArgs).BadArgument("job-id")
            End If

            Dim direction As String = RemoteControlPeerCopyLimits.DirectionPull
            If Not TryReadOptionalString(properties, "direction", RemoteControlPeerCopyLimits.DirectionPull, direction) Then
                Return SharePeerCopyValidationResult(Of SharePeerCopyStartArgs).BadArgument("direction")
            End If
            If Not RemoteControlPeerCopyValidation.IsValidDirection(direction) Then
                Return SharePeerCopyValidationResult(Of SharePeerCopyStartArgs).BadArgument("direction")
            End If
            If String.Equals(direction, RemoteControlPeerCopyLimits.DirectionPush, StringComparison.Ordinal) AndAlso Not allowPush Then
                Return SharePeerCopyValidationResult(Of SharePeerCopyStartArgs).BadArgument("direction")
            End If

            Dim srcResource As String = Nothing
            If Not TryReadRequiredString(properties, "src-resource", srcResource) OrElse
               Not RemoteControlPeerCopyValidation.IsValidResourceId(srcResource) Then
                Return SharePeerCopyValidationResult(Of SharePeerCopyStartArgs).BadArgument("src-resource")
            End If

            Dim srcPath As String = String.Empty
            If Not TryReadOptionalString(properties, "src-path", String.Empty, srcPath) OrElse
               Not RemoteControlPeerCopyValidation.IsValidRelativePath(srcPath) Then
                Return SharePeerCopyValidationResult(Of SharePeerCopyStartArgs).BadArgument("src-path")
            End If

            Dim dstResource As String = Nothing
            If Not TryReadRequiredString(properties, "dst-resource", dstResource) OrElse
               Not RemoteControlPeerCopyValidation.IsValidResourceId(dstResource) Then
                Return SharePeerCopyValidationResult(Of SharePeerCopyStartArgs).BadArgument("dst-resource")
            End If

            Dim dstPath As String = String.Empty
            If Not TryReadOptionalString(properties, "dst-path", String.Empty, dstPath) OrElse
               Not RemoteControlPeerCopyValidation.IsValidRelativePath(dstPath) Then
                Return SharePeerCopyValidationResult(Of SharePeerCopyStartArgs).BadArgument("dst-path")
            End If

            Dim items As List(Of String) = Nothing
            If Not TryReadItemsArray(properties, "items", items) Then
                Return SharePeerCopyValidationResult(Of SharePeerCopyStartArgs).BadArgument("items")
            End If

            Dim collision As String = RemoteControlPeerCopyLimits.CollisionRename
            If Not TryReadOptionalString(properties, "collision", RemoteControlPeerCopyLimits.CollisionRename, collision) OrElse
               Not RemoteControlPeerCopyValidation.IsValidCollision(collision) Then
                Return SharePeerCopyValidationResult(Of SharePeerCopyStartArgs).BadArgument("collision")
            End If

            Dim connectTimeoutSeconds As Integer = RemoteControlPeerCopyLimits.ConnectTimeoutDefaultSeconds
            If Not TryReadOptionalStrictInt(properties, "connect-timeout-seconds",
                                            RemoteControlPeerCopyLimits.ConnectTimeoutDefaultSeconds,
                                            connectTimeoutSeconds) OrElse
               Not RemoteControlPeerCopyValidation.IsValidConnectTimeoutSeconds(connectTimeoutSeconds) Then
                Return SharePeerCopyValidationResult(Of SharePeerCopyStartArgs).BadArgument("connect-timeout-seconds")
            End If

            Return SharePeerCopyValidationResult(Of SharePeerCopyStartArgs).Success(
                New SharePeerCopyStartArgs(jobId, direction, srcResource, srcPath, dstResource, dstPath,
                                           items.AsReadOnly(), collision, connectTimeoutSeconds))
        End Using
    End Function

    Friend Function ParseStatusArgs(argsJson As String) As SharePeerCopyValidationResult(Of SharePeerCopyStatusArgs)
        Dim properties As Dictionary(Of String, JsonElement) = Nothing
        Dim doc As JsonDocument = Nothing
        If Not TryParseStrictObject(argsJson, StatusAllowedKeys, doc, properties) Then
            Return SharePeerCopyValidationResult(Of SharePeerCopyStatusArgs).BadArgument("args")
        End If

        Using doc
            Dim jobId As String = Nothing
            If Not TryReadRequiredString(properties, "job-id", jobId) OrElse
               Not RemoteControlPeerCopyValidation.IsValidJobId(jobId) Then
                Return SharePeerCopyValidationResult(Of SharePeerCopyStatusArgs).BadArgument("job-id")
            End If

            Dim itemOffset As Integer = 0
            If Not TryReadOptionalStrictInt(properties, "item-offset", 0, itemOffset) OrElse itemOffset < 0 Then
                Return SharePeerCopyValidationResult(Of SharePeerCopyStatusArgs).BadArgument("item-offset")
            End If

            Dim itemLimit As Integer = RemoteControlPeerCopyLimits.PageLimitDefault
            If Not TryReadOptionalStrictInt(properties, "item-limit", RemoteControlPeerCopyLimits.PageLimitDefault, itemLimit) OrElse
               itemLimit < RemoteControlPeerCopyLimits.PageLimitMin OrElse
               itemLimit > RemoteControlPeerCopyLimits.PageLimitMax Then
                Return SharePeerCopyValidationResult(Of SharePeerCopyStatusArgs).BadArgument("item-limit")
            End If

            Dim failureOffset As Integer = 0
            If Not TryReadOptionalStrictInt(properties, "failure-offset", 0, failureOffset) OrElse failureOffset < 0 Then
                Return SharePeerCopyValidationResult(Of SharePeerCopyStatusArgs).BadArgument("failure-offset")
            End If

            Dim failureLimit As Integer = RemoteControlPeerCopyLimits.PageLimitDefault
            If Not TryReadOptionalStrictInt(properties, "failure-limit", RemoteControlPeerCopyLimits.PageLimitDefault, failureLimit) OrElse
               failureLimit < RemoteControlPeerCopyLimits.PageLimitMin OrElse
               failureLimit > RemoteControlPeerCopyLimits.PageLimitMax Then
                Return SharePeerCopyValidationResult(Of SharePeerCopyStatusArgs).BadArgument("failure-limit")
            End If

            Return SharePeerCopyValidationResult(Of SharePeerCopyStatusArgs).Success(
                New SharePeerCopyStatusArgs(jobId, itemOffset, itemLimit, failureOffset, failureLimit))
        End Using
    End Function

    Friend Function ParseCancelArgs(argsJson As String) As SharePeerCopyValidationResult(Of SharePeerCopyCancelArgs)
        Dim properties As Dictionary(Of String, JsonElement) = Nothing
        Dim doc As JsonDocument = Nothing
        If Not TryParseStrictObject(argsJson, CancelAllowedKeys, doc, properties) Then
            Return SharePeerCopyValidationResult(Of SharePeerCopyCancelArgs).BadArgument("args")
        End If

        Using doc
            Dim jobId As String = Nothing
            If Not TryReadRequiredString(properties, "job-id", jobId) OrElse
               Not RemoteControlPeerCopyValidation.IsValidJobId(jobId) Then
                Return SharePeerCopyValidationResult(Of SharePeerCopyCancelArgs).BadArgument("job-id")
            End If

            Return SharePeerCopyValidationResult(Of SharePeerCopyCancelArgs).Success(New SharePeerCopyCancelArgs(jobId))
        End Using
    End Function

    Private Function TryParseStrictObject(argsJson As String,
                                          allowedKeys As HashSet(Of String),
                                          ByRef doc As JsonDocument,
                                          ByRef properties As Dictionary(Of String, JsonElement)) As Boolean
        doc = Nothing
        properties = Nothing
        If String.IsNullOrWhiteSpace(argsJson) Then Return False
        If Encoding.UTF8.GetByteCount(argsJson) > RemoteControlLimits.PayloadMaxBytes Then Return False

        Try
            doc = JsonDocument.Parse(argsJson, New JsonDocumentOptions With {
                .AllowTrailingCommas = False,
                .CommentHandling = JsonCommentHandling.Disallow,
                .MaxDepth = 8
            })
        Catch ex As JsonException
            Return False
        End Try

        If doc.RootElement.ValueKind <> JsonValueKind.Object Then
            doc.Dispose()
            doc = Nothing
            Return False
        End If

        Dim map As New Dictionary(Of String, JsonElement)(StringComparer.Ordinal)
        For Each prop As JsonProperty In doc.RootElement.EnumerateObject()
            ' Reject any unknown key (including secret-shaped args) and any duplicate property name.
            If Not allowedKeys.Contains(prop.Name) OrElse Not map.TryAdd(prop.Name, prop.Value) Then
                doc.Dispose()
                doc = Nothing
                Return False
            End If
        Next

        properties = map
        Return True
    End Function

    Private Function TryReadRequiredString(properties As Dictionary(Of String, JsonElement),
                                           key As String,
                                           ByRef value As String) As Boolean
        value = Nothing
        Dim el As JsonElement = Nothing
        If Not properties.TryGetValue(key, el) OrElse el.ValueKind <> JsonValueKind.String Then Return False
        value = el.GetString()
        Return value IsNot Nothing
    End Function

    Private Function TryReadOptionalString(properties As Dictionary(Of String, JsonElement),
                                           key As String,
                                           defaultValue As String,
                                           ByRef value As String) As Boolean
        value = defaultValue
        Dim el As JsonElement = Nothing
        If Not properties.TryGetValue(key, el) Then Return True
        If el.ValueKind <> JsonValueKind.String Then Return False
        value = el.GetString()
        Return value IsNot Nothing
    End Function

    Private Function TryReadOptionalStrictInt(properties As Dictionary(Of String, JsonElement),
                                              key As String,
                                              defaultValue As Integer,
                                              ByRef value As Integer) As Boolean
        value = defaultValue
        Dim el As JsonElement = Nothing
        If Not properties.TryGetValue(key, el) Then Return True
        If el.ValueKind <> JsonValueKind.Number Then Return False
        Dim raw As String = el.GetRawText()
        If String.IsNullOrEmpty(raw) OrElse raw.IndexOf("."c) >= 0 OrElse
           raw.IndexOf("e"c) >= 0 OrElse raw.IndexOf("E"c) >= 0 Then
            Return False
        End If
        Return el.TryGetInt32(value)
    End Function

    Private Function TryReadItemsArray(properties As Dictionary(Of String, JsonElement),
                                       key As String,
                                       ByRef items As List(Of String)) As Boolean
        items = Nothing
        Dim el As JsonElement = Nothing
        If Not properties.TryGetValue(key, el) OrElse el.ValueKind <> JsonValueKind.Array Then Return False

        Dim result As New List(Of String)()
        Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
        For Each entry As JsonElement In el.EnumerateArray()
            If entry.ValueKind <> JsonValueKind.String Then Return False
            Dim name As String = entry.GetString()
            If Not RemoteControlPeerCopyValidation.IsValidItemName(name) Then Return False
            If Not seen.Add(name) Then Return False
            result.Add(name)
            If result.Count > RemoteControlPeerCopyLimits.ItemsMaxCount Then Return False
        Next

        If result.Count < RemoteControlPeerCopyLimits.ItemsMinCount Then Return False
        items = result
        Return True
    End Function

End Module
#End If
