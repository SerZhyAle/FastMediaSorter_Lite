#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading

Friend NotInheritable Class ManagerDestinationPlaces
    Private Sub New()
    End Sub

    Friend Shared Function Allowed(places As IEnumerable(Of ManagerPlace), resources As IEnumerable(Of ResourceDescriptor), exchange As ManagerExchangePlaces) As List(Of ManagerPlace)
        Return places.Where(
            Function(p) Not p.NeedsConnection OrElse resources.Any(Function(d) d.Id = p.ResourceId AndAlso Not d.ReadOnlyHint AndAlso
                                                                       Not d.PinRequired AndAlso Not d.PinChanged AndAlso Not d.ProtectionUnsupported AndAlso
                                                                       (p.ExchangeEntryId.Length = 0 OrElse ManagerExchangeAccess.CachedState(p, exchange) = ManagerExchangeAvailability.Available))).ToList()
    End Function

    Friend Shared Function Titled(place As ManagerPlace, exchange As ManagerExchangePlaces) As ManagerPlace
        If exchange Is Nothing OrElse place.ExchangeEntryId.Length = 0 Then Return place
        Dim nodes = exchange.Current.Nodes
        Dim root As ManagerExchangeNode = nodes.FirstOrDefault(Function(n) n.Place IsNot Nothing AndAlso n.Place.ExchangeIdentity = place.ExchangeIdentity)
        If root Is Nothing Then Return place
        Dim device As ManagerExchangeNode = nodes.FirstOrDefault(Function(n) n.Id = root.ParentId)
        Dim account As ManagerExchangeNode = nodes.FirstOrDefault(Function(n) n.Id = device?.ParentId)
        Dim title As String = String.Join(" / ", {account?.Title, device?.Title, root.Title})
        Return New ManagerPlace(place.Id, title, place.Kind, place.RootPath, place.ResourceId, place.ExchangeEntryId, place.ExchangeDeviceId, place.ExchangeResourceId)
    End Function
End Class

Friend NotInheritable Class ManagerDestinationRules
    Private Sub New()
    End Sub

    Friend Shared Function Validate(place As ManagerPlace, typed As String, ByRef normalized As String) As String
        normalized = ManagerPathRules.Normalize(place.Kind, typed)
        If normalized Is Nothing OrElse Not ManagerPathRules.Contains(place.Kind, place.RootPath, normalized) Then Return ManagerCommandPlanner.ReasonText(ManagerFailure.LinkOrRoot)
        Return Nothing
    End Function
End Class
#End If
