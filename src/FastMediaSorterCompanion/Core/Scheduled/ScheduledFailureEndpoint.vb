Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

' The server a failed scheduled operation talks to, for the connection diagnosis (ticket FMSWIN-0393, specification
' 14-sm-scheduled, 14-A1; formerly Scheduled_Manager_Panel.TryFailureEndpoint).
'
' Pure over its arguments: it reads no engine and no ScheduledHost; the registry lookup is a parameter, so the program passes
' ScheduledResourceRegistry.Find and a fact passes a lambda.

Friend NotInheritable Class ScheduledFailureEndpoint

    Private Sub New()
    End Sub

    ''' <summary>True when the failure is one the connection diagnosis explains: outcome Wall, Failed or Refused and a
    ''' registered resource with a host on either side. The run's own detail is a folder or a reason, never a host, so it is
    ''' not used. False for two local folders, Drive and a resource since removed. A resource with no direct address of its own
    ''' (DEVICE-EXCHANGE item HO) is reached through its exchange server, so that server is the one to ask about.</summary>
    ''' <param name="exchangeServerOf">Nothing = <see cref="ExchangeTunnelSources.ServerOf"/>.</param>
    Friend Shared Function TryFind(failure As ScheduledFailureInfo, operation As ScheduledOperation,
                                   find As Func(Of String, ResourceDescriptor),
                                   ByRef host As String, ByRef port As Integer,
                                   Optional exchangeServerOf As Func(Of ResourceDescriptor, ExchangeServerAddress) = Nothing) As Boolean
        host = ""
        port = 0
        If failure Is Nothing OrElse operation Is Nothing OrElse find Is Nothing Then Return False
        If failure.Outcome <> ScheduledRunOutcome.Wall AndAlso failure.Outcome <> ScheduledRunOutcome.Failed AndAlso
           failure.Outcome <> ScheduledRunOutcome.Refused Then Return False
        For Each side As ScheduledLocation In {operation.Source, operation.Destination}
            If side Is Nothing OrElse side.Kind <> ScheduledLocationKind.Resource Then Continue For
            Dim descriptor As ResourceDescriptor = find(side.ResourceId)
            If descriptor IsNot Nothing AndAlso descriptor.NoDirectAddress Then
                Dim server As ExchangeServerAddress = If(exchangeServerOf Is Nothing, ExchangeTunnelSources.ServerOf(descriptor), exchangeServerOf(descriptor))
                If server Is Nothing Then Continue For
                host = server.Host
                port = server.Port
                Return True
            End If
            If descriptor IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(descriptor.Host) Then
                host = descriptor.Host
                port = descriptor.Port
                Return True
            End If
        Next
        Return False
    End Function

    ''' <summary>The context the connection diagnosis runs with for the server <see cref="TryFind"/> found (the construction of
    ''' Scheduled_Manager_Panel.OnScheduledDiagnoseClicked, slice 14-B).</summary>
    Friend Shared Function ContextFor(host As String, port As Integer) As ConnectionDiagnosisContext
        Return New ConnectionDiagnosisContext(host, port, ConnectionDiagnosisTarget.Server, ConnectionDiagnosisMessages.UnreachableServer)
    End Function

End Class
