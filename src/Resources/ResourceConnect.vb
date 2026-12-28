#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>
''' Dials ONE endpoint of an SFTP resource for <see cref="EndpointResolver"/>: connects, lets the
''' <see cref="HostKeyGate"/> judge the key BEFORE authentication, authenticates, and hands back the
''' connected provider. TCP reachability alone is never a success - the resolver's contract is a
''' VERIFIED session. One attempt, no backoff (<see cref="SftpProvider.ConnectOnce"/>): the race has its
''' own budget, and the reconnect with backoff belongs to a session that is already open.
''' </summary>
Friend NotInheritable Class SftpEndpointDialer
    Implements IEndpointDialer

    Private ReadOnly descriptor As ResourceDescriptor
    Private ReadOnly password As String
    Private ReadOnly gate As HostKeyGate
    Private ReadOnly includeSubfolders As Func(Of Boolean)
    Private ReadOnly resourcePin As String
    Private ReadOnly exchangeTiming As Boolean

    Friend Sub New(descriptor As ResourceDescriptor, password As String, gate As HostKeyGate, includeSubfolders As Func(Of Boolean),
                   Optional resourcePin As String = Nothing, Optional exchangeTiming As Boolean = False)
        Me.descriptor = descriptor
        Me.password = password
        Me.gate = gate
        Me.includeSubfolders = includeSubfolders
        Me.resourcePin = resourcePin
        Me.exchangeTiming = exchangeTiming
    End Sub

    Public Function DialAsync(endpoint As FmsEndpoint, ct As CancellationToken) As Task(Of DialResult) Implements IEndpointDialer.DialAsync
        Return Task.Run(Function() Dial(endpoint, ct))
    End Function

    Private Function Dial(endpoint As FmsEndpoint, ct As CancellationToken) As DialResult
        If ct.IsCancellationRequested Then Return DialResult.Failed(New ResourceFailure(ResourceFailureKind.Cancelled))
        ' The descriptor stays the resource's; only the address is this candidate's.
        Dim pinned As String = If(String.IsNullOrEmpty(descriptor.PinnedFingerprint), If(gate?.Pin, ""), descriptor.PinnedFingerprint)
        Dim attempt As New ResourceDescriptor With {
            .Id = descriptor.Id, .DisplayName = descriptor.DisplayName, .Kind = ResourceKind.Sftp,
            .Host = endpoint.Host, .Port = endpoint.Port, .UserName = descriptor.UserName,
            .RootPath = descriptor.RootPath, .ReadOnlyHint = descriptor.ReadOnlyHint,
            .PinnedFingerprint = pinned, .PinRequired = descriptor.PinRequired,
            .ProtectionUnsupported = descriptor.ProtectionUnsupported,
            .ExchangeEntryId = descriptor.ExchangeEntryId, .ExchangeResourceId = descriptor.ExchangeResourceId}
        Dim provider As SftpProvider = Nothing
        Try
            provider = New SftpProvider(attempt, password, gate, includeSubfolders:=includeSubfolders, resourcePin:=resourcePin)
            Dim budgetMs As Integer = If(exchangeTiming, ChannelPriorityRules.ExchangeAttemptMs(endpoint), ResolutionLimits.CandidateMs)
            provider.ConnectOnce(ct, budgetMs)
            If ct.IsCancellationRequested Then
                provider.Dispose()
                Return DialResult.Failed(New ResourceFailure(ResourceFailureKind.Cancelled))
            End If
            Return DialResult.Verified(provider)
        Catch ex As Exception
            provider?.Dispose()
            Return DialResult.Failed(ResourceFailure.FromException(ex))
        End Try
    End Function
End Class

''' <summary>What a connection attempt came to, with what the caller needs to explain it.</summary>
Friend NotInheritable Class ConnectOutcome
    Friend Sub New(provider As IFileSystemProvider, failure As ResourceFailure, Optional refusal As HostKeyDecision = Nothing)
        Me.Provider = provider
        Me.Failure = failure
        Me.HostKeyRefusal = refusal
    End Sub

    ''' <summary>The connected provider, or Nothing.</summary>
    Friend ReadOnly Property Provider As IFileSystemProvider
    Friend ReadOnly Property Failure As ResourceFailure
    ''' <summary>For a host-key refusal: what the pin said and what the server offered.</summary>
    Friend ReadOnly Property HostKeyRefusal As HostKeyDecision
    Friend ReadOnly Property Succeeded As Boolean
        Get
            Return Provider IsNot Nothing
        End Get
    End Property
End Class

''' <summary>
''' Opens a resource: the one place that turns a <see cref="ResourceDescriptor"/> and a credential into a
''' connected <see cref="IFileSystemProvider"/> (007 §2.2, §5). Everything that needs the user - the
''' trust prompt - comes in as a delegate, so the logic is the same for the viewer, the manager's
''' "Test" and the tests, and none of it touches a form.
''' </summary>
Friend Module ResourceConnect

    ''' <param name="consent">Asked once, for an unpinned server, with the offered fingerprint; True only on
    ''' an explicit accept. Cancel is the dialog's default (100 §14.1).</param>
    ''' <param name="persistPin">Stores an accepted fingerprint BEFORE authentication proceeds. False means it
    ''' was not stored, and the connection stops - there is no fall back to "accept any key".</param>
    Friend Async Function ConnectAsync(descriptor As ResourceDescriptor, password As String,
                                       consent As Func(Of String, CancellationToken, Boolean),
                                       persistPin As Func(Of String, Boolean),
                                       includeSubfolders As Func(Of Boolean),
                                       ct As CancellationToken,
                                       Optional dialerOverride As IEndpointDialer = Nothing,
                                       Optional tunnelSource As IExchangeTunnelSource = Nothing,
                                       Optional resourcePin As String = Nothing,
                                       Optional clockOverride As IResolutionClock = Nothing,
                                       Optional secretsOverride As IResourceSecretStore = Nothing,
                                       Optional unprotectOverride As Func(Of String, SecretProtectionResult) = Nothing,
                                       Optional gateOverride As HostKeyGate = Nothing) As Task(Of ConnectOutcome)
        If descriptor Is Nothing Then Throw New ArgumentNullException(NameOf(descriptor))
        If descriptor.ProtectionUnsupported Then Return New ConnectOutcome(Nothing, New ResourceFailure(ResourceFailureKind.Unsupported))
        Select Case descriptor.Kind
            Case ResourceKind.Sftp
                Return Await ConnectSftpAsync(descriptor, password, consent, persistPin, includeSubfolders, ct, dialerOverride, tunnelSource, resourcePin, clockOverride, secretsOverride, unprotectOverride, gateOverride).ConfigureAwait(False)
            Case ResourceKind.Smb
                Return Await Task.Run(Function() ConnectSmb(descriptor, password, includeSubfolders)).ConfigureAwait(False)
            Case Else
                Return New ConnectOutcome(Nothing, New ResourceFailure(ResourceFailureKind.Unsupported))
        End Select
    End Function

    ''' <summary>
    ''' True when an initially unpinned server gained a persisted host-key pin during the first
    ''' attempt, no host-key refusal occurred, the caller did not cancel, and the failure is a
    ''' retryable transport or timeout error (for example, the initial SSH handshake timed out
    ''' while the user was verifying the fingerprint). One clean reconnect round then connects
    ''' immediately using the newly saved pin without prompting a second time.
    ''' </summary>
    Friend Function ShouldReconnectAfterTrust(wasUnpinned As Boolean, gate As HostKeyGate,
                                              failure As ResourceFailure, ct As CancellationToken) As Boolean
        If Not wasUnpinned OrElse gate Is Nothing OrElse ct.IsCancellationRequested Then Return False
        If String.IsNullOrEmpty(gate.Pin) OrElse gate.LastRefusal IsNot Nothing Then Return False
        Return failure Is Nothing OrElse failure.IsRetryable
    End Function

    Private Async Function ConnectSftpAsync(descriptor As ResourceDescriptor, password As String,
                                            consent As Func(Of String, CancellationToken, Boolean),
                                            persistPin As Func(Of String, Boolean),
                                            includeSubfolders As Func(Of Boolean),
                                            ct As CancellationToken,
                                            dialerOverride As IEndpointDialer,
                                            tunnelSource As IExchangeTunnelSource, resourcePin As String,
                                            clockOverride As IResolutionClock,
                                            secretsOverride As IResourceSecretStore,
                                            unprotectOverride As Func(Of String, SecretProtectionResult),
                                            gateOverride As HostKeyGate) As Task(Of ConnectOutcome)
        NetworkChangeTracker.EnsureListening()
        Dim clock As IResolutionClock = If(clockOverride, New SystemResolutionClock())
        Dim wasUnpinned As Boolean = String.IsNullOrEmpty(descriptor.PinnedFingerprint) AndAlso
                                     (gateOverride Is Nothing OrElse String.IsNullOrEmpty(gateOverride.Pin))
        Dim gate As HostKeyGate = If(gateOverride, New HostKeyGate(descriptor.PinnedFingerprint, consent, persistPin, Function() clock.NowMs))
        Dim pin As String = resourcePin
        If String.IsNullOrEmpty(pin) Then
            If descriptor.PinChanged Then
                ResourcePinMemory.Forget(descriptor)
            Else
                pin = ResourcePinMemory.GetPin(descriptor)
                If String.IsNullOrEmpty(pin) AndAlso Not String.IsNullOrEmpty(descriptor.PinSecretHandle) Then
                    Dim secretStore As IResourceSecretStore = If(secretsOverride, New RegistryResourceSecretStore())
                    Dim pinRead As CredentialReadResult = ResourceCommit.ReadPin(descriptor, secretStore, unprotectOverride)
                    If pinRead.Outcome = CredentialReadOutcome.Ok Then pin = pinRead.Secret
                End If
            End If
        End If
        If descriptor.PinRequired AndAlso String.IsNullOrEmpty(pin) Then Return New ConnectOutcome(Nothing, New ResourceFailure(ResourceFailureKind.Auth))
        Dim exchangeTiming As Boolean = ResourceOrigin.IsOfTheExchange(descriptor)
        Dim dialer As IEndpointDialer = If(dialerOverride, New SftpEndpointDialer(descriptor, password, gate, includeSubfolders, pin, exchangeTiming))

        Dim candidates As List(Of FmsEndpoint) = EndpointResolver.PlanCandidates(CandidatesOf(descriptor))
        If tunnelSource IsNot Nothing Then
            ' ticket 171 rule 6: the tunnel is one more candidate, LAST, with the longest head-start for the direct ones; dialling it is what
            ' creates the forwarder and asks the exchange for a stream, so a round that a direct address wins never touches the exchange
            candidates.Add(ExchangeTunnelRules.Candidate())
            dialer = New ExchangeTunnelDialer(dialer, tunnelSource)
        End If
        ' Spec 228 rule 2: Fastest to slowest: LAN -> IPv6 -> port forward -> tunnel -> drive
        candidates = ChannelPriorityRules.SortCandidates(candidates)
        ' One handshake at a time for first-use trust and resource PIN authentication.
        Dim lanes As Integer = If(descriptor.PinRequired OrElse wasUnpinned, 1, ResolutionLimits.MaxLanes)
        Dim outcome As ResolutionOutcome = Await EndpointResolver.ResolveAsync(
            candidates, dialer, clock, ct, lanes, AddressOf gate.ConsentMsSoFar, exchangeTiming).ConfigureAwait(False)

        If Not outcome.Succeeded AndAlso ShouldReconnectAfterTrust(wasUnpinned, gate, outcome.Failure, ct) Then
            Dim postTrustLanes As Integer = If(descriptor.PinRequired, 1, ResolutionLimits.MaxLanes)
            outcome = Await EndpointResolver.ResolveAsync(
                candidates, dialer, clock, ct, postTrustLanes, AddressOf gate.ConsentMsSoFar, exchangeTiming).ConfigureAwait(False)
        End If

        If outcome.Succeeded Then
            If descriptor.PinRequired Then ResourcePinMemory.SetPin(descriptor, pin)
            Dim reconnectLanes As Integer = If(descriptor.PinRequired, 1, ResolutionLimits.MaxLanes)
            Dim provider = TryCast(outcome.Session, SftpProvider)
            If provider IsNot Nothing Then
                provider.ReconnectClock = clock
                provider.ReconnectRound = Async Function(token)
                                              Dim nextRound = Await EndpointResolver.ResolveAsync(candidates, dialer, clock, token,
                                                  reconnectLanes, AddressOf gate.ConsentMsSoFar, exchangeTiming).ConfigureAwait(False)
                                              If Not nextRound.Succeeded Then Return ResourceResult(Of SftpProvider).Fail(nextRound.Failure)
                                              Dim nextProvider = TryCast(nextRound.Session, SftpProvider)
                                              If nextProvider Is Nothing Then
                                                  nextRound.Session.Dispose()
                                                  Return ResourceResult(Of SftpProvider).Fail(New ResourceFailure(ResourceFailureKind.Unsupported))
                                              End If
                                              Return ResourceResult(Of SftpProvider).Ok(nextProvider)
                                          End Function
            End If
            Return New ConnectOutcome(DirectCast(outcome.Session, IFileSystemProvider), Nothing)
        End If
        Dim failure As ResourceFailure = outcome.Failure
        If failure Is Nothing Then
            failure = New ResourceFailure(ResourceFailureKind.Transport, Nothing, "no connection")
        ElseIf Not failure.IsFatalForAttempt Then
            failure = New ResourceFailure(failure.Kind, failure.StatusCode, "no connection")
        End If
        Return New ConnectOutcome(Nothing, failure, gate.LastRefusal)
    End Function

    ''' <summary>The addresses to race: primary candidate first, then endpoints in descriptor. None for a resource whose producer says it has no
    ''' direct address now (item HO): the tunnel is then the first candidate and starts at once, and nothing dials the name.</summary>
    Friend Function CandidatesOf(descriptor As ResourceDescriptor) As List(Of FmsEndpoint)
        Dim list As New List(Of FmsEndpoint)()
        If descriptor.NoDirectAddress Then Return list
        Dim port As Integer = If(descriptor.Port > 0, descriptor.Port, 22)
        If descriptor.Endpoints IsNot Nothing AndAlso descriptor.Endpoints.Count > 0 Then
            Dim primaryKind As String = "primary"
            If ResourceOrigin.IsOfTheExchange(descriptor) Then
                Dim primary = descriptor.Endpoints.FirstOrDefault(Function(e) String.Equals(e.Host, descriptor.Host, StringComparison.OrdinalIgnoreCase) AndAlso
                                                                          If(e.Port > 0, e.Port, 22) = port)
                If primary IsNot Nothing Then primaryKind = ChannelPriorityRules.NormalizeKind(primary.Kind, primary.Host)
            End If
            list.Add(New FmsEndpoint With {.Kind = primaryKind, .Host = descriptor.Host, .Port = port})
            For Each e As ResourceEndpoint In descriptor.Endpoints
                Dim k As String = ChannelPriorityRules.NormalizeKind(e.Kind, e.Host)
                list.Add(New FmsEndpoint With {.Kind = k, .Host = e.Host, .Port = If(e.Port > 0, e.Port, 22)})
            Next
        Else
            list.Add(New FmsEndpoint With {.Kind = "manual", .Host = descriptor.Host, .Port = port})
        End If
        Return list
    End Function

    Private Function ConnectSmb(descriptor As ResourceDescriptor, password As String, includeSubfolders As Func(Of Boolean)) As ConnectOutcome
        Dim uncRoot As String = SmbPathUtil.ExtractUncRoot(descriptor.RootPath)
        If String.IsNullOrEmpty(uncRoot) Then
            Return New ConnectOutcome(Nothing, New ResourceFailure(ResourceFailureKind.Unsupported, Nothing, "invalid UNC root"))
        End If
        Try
            Dim lease As ResourceResult(Of SmbConnectionLease) =
                SmbConnectionManager.SharedInstance.AcquireLease(uncRoot, descriptor.UserName, If(password, ""))
            If Not lease.Succeeded Then Return New ConnectOutcome(Nothing, lease.Failure)
            Return New ConnectOutcome(New SmbProvider(descriptor, lease.Value, includeSubfolders:=includeSubfolders), Nothing)
        Catch ex As Exception
            Return New ConnectOutcome(Nothing, ResourceFailure.FromException(ex))
        End Try
    End Function

End Module

''' <summary>
''' Where an accepted host key is written (007 §3.3). It sits next to the resource it protects: the same
''' server reached through another root of the same document must not ask again, and a key learned for
''' one root is never written over a different key already pinned for another.
''' </summary>
Friend Module ResourcePins

    ''' <summary>Pins <paramref name="fingerprint"/> on <paramref name="descriptor"/> and on every other
    ''' resource that is the same server and user (they share an address) and has no pin yet. A resource
    ''' that is not in the list yet (a dialog still open) is pinned in memory only. False when the
    ''' registry could not be written - the caller must then NOT authenticate.</summary>
    Friend Function Persist(descriptor As ResourceDescriptor, fingerprint As String,
                            readValue As Func(Of String, String), writeValue As Action(Of String, String)) As Boolean
        If descriptor Is Nothing OrElse String.IsNullOrEmpty(fingerprint) Then Return False
        Dim digest As Byte() = Nothing
        If Not SshFingerprint.TryParse(fingerprint, digest) Then Return False
        Try
            Dim all As List(Of ResourceDescriptor) = ResourceRegistry.Parse(readValue("Resources"))
            Dim changed As Boolean
            For Each other As ResourceDescriptor In all
                If other.Kind <> ResourceKind.Sftp OrElse Not String.IsNullOrEmpty(other.PinnedFingerprint) Then Continue For
                Dim same As Boolean = String.Equals(other.Id, descriptor.Id, StringComparison.OrdinalIgnoreCase) OrElse
                                      (String.Equals(other.UserName, descriptor.UserName, StringComparison.Ordinal) AndAlso SharesAddress(other, descriptor))
                If Not same Then Continue For
                other.PinnedFingerprint = fingerprint
                changed = True
            Next
            If changed Then ResourceRegistry.Save(all, readValue, writeValue)
            descriptor.PinnedFingerprint = fingerprint
            Return True
        Catch ex As Exception
            Return False
        End Try
    End Function

    Private Function SharesAddress(a As ResourceDescriptor, b As ResourceDescriptor) As Boolean
        For Each x As FmsEndpoint In ResourceConnect.CandidatesOf(a)
            For Each y As FmsEndpoint In ResourceConnect.CandidatesOf(b)
                If x.Key() = y.Key() Then Return True
            Next
        Next
        Return False
    End Function

End Module

''' <summary>PINs live only in this process, keyed by account entry and resource. Nothing is persisted or logged.</summary>
Friend NotInheritable Class ResourcePinMemory
    Private Sub New()
    End Sub
    Private Shared ReadOnly Pins As New Dictionary(Of String, String)(StringComparer.Ordinal)
    Private Shared Function Key(resource As ResourceDescriptor) As String
        Return If(resource.ExchangeEntryId, "") & ":" & If(String.IsNullOrEmpty(resource.ExchangeResourceId), resource.Id, resource.ExchangeResourceId)
    End Function
    Friend Shared Function GetPin(resource As ResourceDescriptor) As String
        SyncLock Pins
            Dim pin As String = Nothing
            Pins.TryGetValue(Key(resource), pin)
            Return pin
        End SyncLock
    End Function
    Friend Shared Sub SetPin(resource As ResourceDescriptor, pin As String)
        SyncLock Pins
            Pins(Key(resource)) = pin
        End SyncLock
    End Sub
    Friend Shared Sub ForgetEntry(entryId As String)
        SyncLock Pins
            For Each pinKey As String In Pins.Keys.Where(Function(k) k.StartsWith(entryId & ":", StringComparison.Ordinal)).ToArray()
                Pins.Remove(pinKey)
            Next
        End SyncLock
    End Sub
    Friend Shared Sub Forget(resource As ResourceDescriptor)
        SyncLock Pins
            Pins.Remove(Key(resource))
        End SyncLock
    End Sub
End Class

''' <summary>Spec 228 rule 2: Fastest to slowest channel order (LAN -> IPv6 -> port forward -> tunnel -> drive).</summary>
Friend Module ChannelPriorityRules
    Friend Const ExchangeDirectStaggerMs As Integer = 250

    Friend Function IsDirect(endpoint As FmsEndpoint) As Boolean
        Dim kind As String = NormalizeKind(endpoint.Kind, endpoint.Host)
        Return kind = "lan" OrElse kind = "ipv6"
    End Function

    Friend Function ExchangeAttemptMs(endpoint As FmsEndpoint) As Integer
        If IsDirect(endpoint) Then Return 3000
        If NormalizeKind(endpoint.Kind, endpoint.Host) = "tunnel" Then Return 10000
        Return ResolutionLimits.CandidateMs
    End Function

    Friend Function ChannelRank(kind As String) As Integer
        Select Case If(kind, "").ToLowerInvariant()
            Case "lan" : Return 1
            Case "ipv6" : Return 2
            Case "portforward", "wan" : Return 3
            Case "tunnel" : Return 4
            Case "drive", "gd", "googledrive" : Return 5
            Case Else : Return 10
        End Select
    End Function

    Friend Function NormalizeKind(kind As String, host As String) As String
        Dim k As String = If(kind, "").ToLowerInvariant()
        If k = "lan" OrElse k = "ipv6" OrElse k = "portforward" OrElse k = "wan" OrElse k = "tunnel" OrElse k = "drive" Then
            Return k
        End If
        Return ExchangeAttach.KindOfHost(host)
    End Function

    Friend Function SortCandidates(candidates As IEnumerable(Of FmsEndpoint)) As List(Of FmsEndpoint)
        Return If(candidates, Enumerable.Empty(Of FmsEndpoint)()).OrderBy(Function(e)
            Dim k As String = NormalizeKind(e.Kind, e.Host)
            Return ChannelRank(k)
        End Function).ToList()
    End Function
End Module
#End If
