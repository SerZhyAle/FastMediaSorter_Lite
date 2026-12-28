#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic

Friend NotInheritable Class LiveOpenRequest
    Friend Sub New(Optional descriptor As LiveBroadcastDescriptor = Nothing,
                   Optional onDemandUrl As String = Nothing, Optional refusal As String = Nothing)
        Me.Descriptor = descriptor
        Me.OnDemandUrl = onDemandUrl
        Me.Refusal = refusal
    End Sub

    Friend ReadOnly Property Descriptor As LiveBroadcastDescriptor
    Friend ReadOnly Property OnDemandUrl As String
    Friend ReadOnly Property Refusal As String
End Class

Friend NotInheritable Class LiveRecentRow
    Friend Sub New(key As String, title As String, address As String, url As String,
                   descriptor As LiveBroadcastDescriptor,
                   Optional broadcastId As String = Nothing, Optional refusalText As String = Nothing)
        Me.Key = If(key, String.Empty)
        Me.Title = If(title, String.Empty)
        Me.Address = If(address, String.Empty)
        Me.Url = If(url, String.Empty)
        Me.Descriptor = descriptor
        Me.BroadcastId = broadcastId
        Me.RefusalText = refusalText
    End Sub

    Friend ReadOnly Property Key As String
    Friend ReadOnly Property Title As String
    Friend ReadOnly Property Address As String
    Friend ReadOnly Property Url As String
    Friend ReadOnly Property Descriptor As LiveBroadcastDescriptor
    Friend ReadOnly Property BroadcastId As String
    Friend ReadOnly Property RefusalText As String
    Friend ReadOnly Property IsRefused As Boolean
        Get
            Return Descriptor Is Nothing AndAlso Not String.IsNullOrEmpty(RefusalText)
        End Get
    End Property
End Class

Friend NotInheritable Class LiveOpenFlow
    Private Sub New()
    End Sub

    Friend Shared Function Classify(input As String, isLive As Boolean) As LiveOpenRequest
        Dim text As String = If(input, "").Trim()
        If text.Length = 0 Then Return New LiveOpenRequest(refusal:=Localization.T("Введите адрес или код трансляции"))

        Dim parsed = Read(text)
        If parsed.Status = LiveReadStatus.Ok AndAlso parsed.Descriptor IsNot Nothing Then
            Return New LiveOpenRequest(descriptor:=parsed.Descriptor)
        End If
        If parsed.Status = LiveReadStatus.NotBroadcast AndAlso IsHttpAddress(text) Then
            If Not isLive Then Return New LiveOpenRequest(onDemandUrl:=text)
            Dim descriptor = LiveBroadcastLinkReader.CreateExplicitLiveDescriptor(text)
            If descriptor IsNot Nothing Then Return New LiveOpenRequest(descriptor:=descriptor)
        End If
        Return New LiveOpenRequest(refusal:=LiveBroadcastMessages.ForReadStatus(parsed.Status))
    End Function

    ''' <summary>After a refusal: ask for the password again only when the password was the reason (a wrong pair is 401;
    ''' a certificate that does not match or a broken seal is refused without it) and only where a person types it. The
    ''' account's own pair comes out of the sealed record, not from anyone's memory (LIVE-BROADCAST item BF).</summary>
    Friend Shared Function AsksPasswordAgain(descriptor As LiveBroadcastDescriptor, httpStatus As Integer) As Boolean
        Return httpStatus = 401 AndAlso descriptor IsNot Nothing AndAlso descriptor.AuthScheme.Length > 0 AndAlso
               Not String.Equals(descriptor.AuthUser, LiveCredentialPairs.OwnUser, StringComparison.Ordinal)
    End Function

    Friend Shared Function RecentRows(Optional store As LiveBroadcastStore = Nothing) As List(Of LiveBroadcastDescriptor)
        Return If(store, New LiveBroadcastStore()).LoadAll()
    End Function

    ''' <summary>host:port - never the path or the query, which can carry a token.</summary>
    Friend Shared Function HostOf(url As String) As String
        Dim parsed As Uri = Nothing
        If Not String.IsNullOrEmpty(url) AndAlso Uri.TryCreate(url, UriKind.Absolute, parsed) Then Return parsed.Authority
        Return If(url, String.Empty)
    End Function

    Friend Shared Function IsLiveRowEnabled(input As String) As Boolean
        Dim text As String = If(input, "").Trim()
        Return IsHttpAddress(text) AndAlso Read(text).Status = LiveReadStatus.NotBroadcast
    End Function

    Private Shared Function IsHttpAddress(text As String) As Boolean
        Return text.StartsWith("http://", StringComparison.OrdinalIgnoreCase) OrElse
               text.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
    End Function

    Friend Shared Function Read(text As String) As LiveBroadcastReadResult
        Dim res As LiveBroadcastReadResult = LiveBroadcastIngress.TryRead(text)
        If res IsNot Nothing Then Return res

        res = LiveBroadcastReader.ReadText(text)
        If res.Status = LiveReadStatus.NotBroadcast Then
            Dim link As LiveBroadcastReadResult = LiveBroadcastLinkReader.ReadLink(text)
            If link.Status = LiveReadStatus.Ok Then Return link
        End If
        Return res
    End Function

End Class
#End If
