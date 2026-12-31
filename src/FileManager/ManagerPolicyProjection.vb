#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading

Friend NotInheritable Class ManagerPolicyProjection
    Private Sub New()
    End Sub

    Friend Shared Function Project(place As ManagerPlace, caps As ProviderCapabilities, resources As IEnumerable(Of ResourceDescriptor), exchange As ManagerExchangePlaces, connected As ResourceDescriptor, freshExchange As Boolean) As ProviderCapabilities
        If Not place.NeedsConnection Then Return caps
        Dim descriptor As ResourceDescriptor = resources.FirstOrDefault(Function(d) String.Equals(d.Id, place.ResourceId, StringComparison.OrdinalIgnoreCase))
        If descriptor Is Nothing OrElse descriptor.Kind <> place.Kind OrElse Not ManagerPathRules.AreEqual(place.Kind, descriptor.RootPath, place.RootPath) OrElse
           ManagerPlace.ForResource(descriptor).ExchangeIdentity <> place.ExchangeIdentity Then
            Throw ManagerCommandPlanner.Failure(place.Title, ManagerFailure.Permission)
        End If
        If place.ExchangeEntryId.Length > 0 Then
            If freshExchange Then
                ManagerExchangeAccess.Validate(place, descriptor, CancellationToken.None)
            Else
                ManagerExchangeAccess.RequireAvailable(ManagerExchangeAccess.CachedState(place, exchange))
            End If
        End If
        If place.ExchangeEntryId.Length > 0 Then
            If descriptor.ProtectionUnsupported Then Throw New ManagerExchangeException(ManagerExchangeAvailability.Unsupported)
            If descriptor.PinRequired OrElse descriptor.PinChanged Then Throw New ManagerExchangeException(ManagerExchangeAvailability.Locked)
        ElseIf descriptor.PinRequired OrElse descriptor.PinChanged OrElse descriptor.ProtectionUnsupported Then
            Throw ManagerCommandPlanner.Failure(place.Title, ManagerFailure.Permission)
        End If
        If connected IsNot Nothing AndAlso (Not String.Equals(connected.Host, descriptor.Host, StringComparison.OrdinalIgnoreCase) OrElse
            connected.Port <> descriptor.Port OrElse Not String.Equals(connected.UserName, descriptor.UserName, StringComparison.Ordinal) OrElse
            Not String.Equals(connected.PinnedFingerprint, descriptor.PinnedFingerprint, StringComparison.Ordinal) OrElse
            connected.SecretHandle <> descriptor.SecretHandle OrElse ManagerPlace.ForResource(connected).ExchangeIdentity <> place.ExchangeIdentity) Then
            Throw ManagerCommandPlanner.Failure(place.Title, ManagerFailure.Permission)
        End If
        If Not descriptor.ReadOnlyHint Then Return caps
        Return New ProviderCapabilities(canWrite:=False, canDelete:=False, canRename:=False, canCreateFolder:=False,
                                        hasRecycleBin:=False, needsMaterialisation:=caps.NeedsMaterialisation, isMetered:=caps.IsMetered, costHint:=caps.CostHint,
                                        supportsStreamingRead:=caps.SupportsStreamingRead)
    End Function

    Friend Shared Function Allows(kind As ManagerCommandKind, policy As ProviderCapabilities, entries As IEnumerable(Of ManagerEntry), location As ManagerLocation) As Boolean
        Return ManagerCommandPlanner.Allows(kind, policy, entries, location)
    End Function
End Class
#End If
