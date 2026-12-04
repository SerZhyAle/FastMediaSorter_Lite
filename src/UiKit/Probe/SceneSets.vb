Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports Sza.UiKit.Host

Namespace Probe

    Friend NotInheritable Class SceneSets
        Friend Const Live As String = "live"

        Private Shared ReadOnly Sets As SceneParts() = {
            New SceneParts("viewer-only", {"viewer"}),
            New SceneParts("sharing", {"viewer", "sharing", "scheduling", "exchange-account", "filedo"}),
            New SceneParts("scheduling-only", {"viewer", "scheduling"}),
            New SceneParts("sharing-exchange", {"viewer", "sharing", "scheduling", "exchange-account", "filedo", "exchange-server"}),
            New SceneParts("store", {"viewer", "sharing", "scheduling", "exchange-account"}),
            New SceneParts("server", {"sharing", "scheduling", "service", "filedo", "exchange-account"}),
            New SceneParts("server-exchange", {"sharing", "scheduling", "service", "filedo", "exchange-account", "exchange-server", "remote-admin"})
        }

        Private Shared ReadOnly ById As Dictionary(Of String, SceneParts) =
            Sets.ToDictionary(Function(item) item.SetId, StringComparer.Ordinal)

        Friend Shared ReadOnly Property Ids As IReadOnlyList(Of String) =
            Array.AsReadOnly(Sets.Select(Function(item) item.SetId).ToArray())

        Private Sub New()
        End Sub

        Friend Shared Function IsKnown(setId As String) As Boolean
            Return setId IsNot Nothing AndAlso ById.ContainsKey(setId)
        End Function

        Friend Shared Function Parts(setId As String) As IInstalledParts
            Dim result As SceneParts = Nothing
            If setId Is Nothing OrElse Not ById.TryGetValue(setId, result) Then
                Throw New ArgumentException($"Unknown named set '{setId}'.", NameOf(setId))
            End If
            Return result
        End Function
    End Class

    Friend NotInheritable Class SceneParts
        Implements IInstalledParts

        Private ReadOnly Installed As HashSet(Of String)

        Friend Sub New(setId As String, partIds As IEnumerable(Of String))
            Me.SetId = setId
            Installed = New HashSet(Of String)(partIds, StringComparer.Ordinal)
        End Sub

        Public ReadOnly Property SetId As String Implements IInstalledParts.SetId

        Public Function Has(partId As String) As Boolean Implements IInstalledParts.Has
            Return Installed.Contains(partId)
        End Function
    End Class

End Namespace
