#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Strict On

Imports System.Collections.Generic
Imports System.Text.Json
Imports System.Text.Json.Nodes

' FMSWIN-0884: local-pipe cast-offer payload shared by the Share Manager agent (ExchangeDeviceAgent)
' and the modern viewer (Main_Form.LiveBroadcast). Carries the broadcast record together with the
' asking device's id/name (DEVICE-EXCHANGE 7.8 `fromDeviceId`) and remaining prompt lifetime so the
' viewer names the asking device and offered broadcast and auto-dismisses when the 60 s cast timeout
' expires, while remaining backward-compatible with bare broadcast-record replies from older agents.

Friend NotInheritable Class ExchangeCastOffer

    ''' <summary>Default cast-offer answer timeout in milliseconds (DEVICE-EXCHANGE item R: 60 s).</summary>
    Public Const DefaultPromptTimeoutMs As Integer = 60000
    ''' <summary>Upper bound on the prompt auto-dismiss timer in milliseconds.</summary>
    Public Const MaxPromptTimeoutMs As Integer = 60000

    Public ReadOnly Record As ExchangeBroadcastRecord
    Public ReadOnly FromDeviceId As String
    Public ReadOnly FromDeviceName As String
    Public ReadOnly RemainingMs As Integer?
    Public ReadOnly StopBroadcastId As String

    Public Sub New(record As ExchangeBroadcastRecord, fromDeviceId As String, fromDeviceName As String, remainingMs As Integer?)
        Me.Record = record
        Me.FromDeviceId = If(fromDeviceId, "").Trim()
        Me.FromDeviceName = If(fromDeviceName, "").Trim()
        Me.RemainingMs = remainingMs
        Me.StopBroadcastId = ""
    End Sub

    Public Sub New(stopBroadcastId As String)
        Me.Record = Nothing
        Me.FromDeviceId = ""
        Me.FromDeviceName = ""
        Me.RemainingMs = Nothing
        Me.StopBroadcastId = If(stopBroadcastId, "").Trim()
    End Sub

    Public ReadOnly Property IsStop As Boolean
        Get
            Return StopBroadcastId.Length > 0
        End Get
    End Property

    ''' <summary>Builds the local-pipe `GetCastOffer` metadata reply for a viewer that requested `includeMeta: true`.</summary>
    Public Shared Function BuildLocalMetaJson(broadcastRaw As String, fromDeviceId As String, fromDeviceName As String, remainingMs As Long) As String
        If String.IsNullOrWhiteSpace(broadcastRaw) Then Return "null"
        Dim broadcastNode As JsonNode
        Try
            broadcastNode = JsonNode.Parse(broadcastRaw)
        Catch ex As JsonException
            Return "null"
        End Try
        If TypeOf broadcastNode IsNot JsonObject Then Return "null"
        Dim obj As New JsonObject()
        obj("broadcast") = broadcastNode
        If Not String.IsNullOrWhiteSpace(fromDeviceId) Then obj("fromDeviceId") = fromDeviceId.Trim()
        If Not String.IsNullOrWhiteSpace(fromDeviceName) Then obj("fromDeviceName") = fromDeviceName.Trim()
        If remainingMs > 0L Then obj("remainingMs") = Math.Min(remainingMs, CLng(MaxPromptTimeoutMs))
        Return obj.ToJsonString()
    End Function

    ''' <summary>Parses a `GetCastOffer` local-pipe reply: stop signal, wrapped metadata object, or legacy bare broadcast record.</summary>
    Public Shared Function TryParse(dataJson As String, ByRef offer As ExchangeCastOffer) As Boolean
        offer = Nothing
        If String.IsNullOrWhiteSpace(dataJson) OrElse String.Equals(dataJson.Trim(), "null", StringComparison.Ordinal) Then Return False
        Try
            Using doc As JsonDocument = JsonDocument.Parse(dataJson)
                Dim root As JsonElement = doc.RootElement
                If root.ValueKind <> JsonValueKind.Object Then Return False

                Dim stopEl As JsonElement = Nothing
                If root.TryGetProperty("stopBroadcastId", stopEl) AndAlso stopEl.ValueKind = JsonValueKind.String Then
                    Dim stopId As String = If(stopEl.GetString(), "").Trim()
                    If stopId.Length = 0 Then Return False
                    offer = New ExchangeCastOffer(stopId)
                    Return True
                End If

                Dim broadcastEl As JsonElement = Nothing
                If root.TryGetProperty("broadcast", broadcastEl) AndAlso broadcastEl.ValueKind = JsonValueKind.Object Then
                    Dim record As ExchangeBroadcastRecord = Nothing
                    If Not ExchangeRecordReader.TryReadBroadcast(broadcastEl.GetRawText(), record) Then Return False
                    Dim fromId As String = ReadString(root, "fromDeviceId")
                    If fromId.Length = 0 Then fromId = record.DeviceId
                    Dim fromName As String = ReadString(root, "fromDeviceName")
                    Dim remaining As Integer? = ReadPositiveInt(root, "remainingMs")
                    offer = New ExchangeCastOffer(record, fromId, fromName, remaining)
                    Return True
                End If

                Dim bare As ExchangeBroadcastRecord = Nothing
                If Not ExchangeRecordReader.TryReadBroadcast(dataJson, bare) Then Return False
                offer = New ExchangeCastOffer(bare, bare.DeviceId, "", Nothing)
                Return True
            End Using
        Catch ex As JsonException
            Return False
        End Try
    End Function

    ''' <summary>Looks up a device's display name in the directory snapshot; returns empty when absent (never returns raw deviceId).</summary>
    Public Shared Function ResolveDeviceName(devices As IReadOnlyList(Of ExchangeDeviceRecord), deviceId As String) As String
        If devices Is Nothing OrElse String.IsNullOrWhiteSpace(deviceId) Then Return ""
        Dim target As String = deviceId.Trim()
        For Each d As ExchangeDeviceRecord In devices
            If d Is Nothing Then Continue For
            If String.Equals(d.DeviceId, target, StringComparison.Ordinal) Then
                Return If(d.DeviceName, "").Trim()
            End If
        Next
        Return ""
    End Function

    ''' <summary>Returns the best human-readable broadcast title, preferring the descriptor title over the outer record title.</summary>
    Public Shared Function ResolveBroadcastTitle(descriptorTitle As String, recordTitle As String) As String
        If Not String.IsNullOrWhiteSpace(descriptorTitle) Then Return descriptorTitle.Trim()
        If Not String.IsNullOrWhiteSpace(recordTitle) Then Return recordTitle.Trim()
        Return ""
    End Function

    ''' <summary>Clamps an advertised remaining offer lifetime into (0, 60 s], falling back to 60 s when absent or non-positive.</summary>
    Public Shared Function ResolveTimeoutMs(remainingMs As Integer?) As Integer
        If Not remainingMs.HasValue OrElse remainingMs.Value <= 0 Then Return DefaultPromptTimeoutMs
        Return Math.Min(remainingMs.Value, MaxPromptTimeoutMs)
    End Function

    Private Shared Function ReadString(root As JsonElement, name As String) As String
        Dim el As JsonElement = Nothing
        If root.TryGetProperty(name, el) AndAlso el.ValueKind = JsonValueKind.String Then Return If(el.GetString(), "").Trim()
        Return ""
    End Function

    Private Shared Function ReadPositiveInt(root As JsonElement, name As String) As Integer?
        Dim el As JsonElement = Nothing
        Dim value As Long
        If root.TryGetProperty(name, el) AndAlso el.ValueKind = JsonValueKind.Number AndAlso el.TryGetInt64(value) AndAlso value > 0L Then
            Return CInt(Math.Min(value, CLng(Integer.MaxValue)))
        End If
        Return Nothing
    End Function

    Public Overrides Function ToString() As String
        Return "ExchangeCastOffer"
    End Function

End Class
#End If
