#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>Captures a file-manager endpoint lease off the UI thread with the projected capability policy (slice 23-D).</summary>
Friend NotInheritable Class ManagerEndpointCapture
    Private Sub New()
    End Sub

    Friend Shared Function CaptureAsync(place As ManagerPlace, browser As ManagerBrowser,
                                        resources As Func(Of IEnumerable(Of ResourceDescriptor)),
                                        exchange As ManagerExchangePlaces) As Task(Of ManagerEndpointLease)
        If place Is Nothing Then Throw New ArgumentNullException(NameOf(place))
        If browser Is Nothing Then Throw New ArgumentNullException(NameOf(browser))
        Return Task.Run(Function()
                            Dim connected As ResourceDescriptor = Nothing
                            Dim lease As ManagerEndpointLease = browser.CaptureEndpoint(
                                place, CancellationToken.None,
                                Function(provider)
                                    Dim list As IEnumerable(Of ResourceDescriptor) = If(place.NeedsConnection AndAlso resources IsNot Nothing, resources(), Nothing)
                                    Return ManagerPolicyProjection.Project(place, provider.Capabilities, list, exchange, connected, True)
                                End Function)
                            connected = lease.ConnectedDescriptor
                            Return lease
                        End Function)
    End Function
End Class

''' <summary>Builds an immutable ManagerCommandRequest from selection, endpoints and viewer preferences (slice 23-D).</summary>
Friend NotInheritable Class ManagerCommandLauncher
    Private Sub New()
    End Sub

    Friend Shared Function BuildRequest(kind As ManagerCommandKind, location As ManagerLocation, generation As Integer,
                                        entries As IReadOnlyList(Of ManagerEntry), source As ManagerEndpointLease,
                                        destination As ManagerEndpointLease, destPath As String, leaf As String,
                                        prefs As ModernViewerPreferences) As ManagerCommandRequest
        If prefs Is Nothing Then Throw New ArgumentNullException(NameOf(prefs))
        Return New ManagerCommandRequest(kind, location, generation, entries, source, destination,
                                         If(destPath, ""), If(leaf, ""),
                                         prefs.NameCollisionPolicy, prefs.ConfirmDelete, prefs.DeleteToRecycleBin)
    End Function
End Class
#End If
