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

    Friend Shared Function RecentRows(Optional store As LiveBroadcastStore = Nothing) As List(Of LiveBroadcastDescriptor)
        Return If(store, New LiveBroadcastStore()).LoadAll()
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
