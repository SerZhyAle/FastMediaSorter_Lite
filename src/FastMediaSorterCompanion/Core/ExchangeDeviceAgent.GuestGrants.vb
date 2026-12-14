Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Linq
Imports System.Text
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks

Partial Friend NotInheritable Class ExchangeDeviceAgent
    Private NotInheritable Class GuestResourceLogin
        Public ReadOnly VirtualRoot As String
        Public ReadOnly Login As String
        Public Password As String

        Public Sub New(virtualRoot As String, login As String, password As String)
            Me.VirtualRoot = virtualRoot
            Me.Login = login
            Me.Password = password
        End Sub

        Public Sub Wipe()
            Password = ""
        End Sub

        Public Overrides Function ToString() As String
            Return "GuestResourceLogin"
        End Function
    End Class

    Private ReadOnly _guestGate As New SemaphoreSlim(1, 1)
    Private ReadOnly _guestStamps As New Dictionary(Of String, String)(StringComparer.Ordinal)
    Private ReadOnly _guestKeys As New Dictionary(Of String, Tuple(Of ExchangeSealedBroadcastSession, String))(StringComparer.Ordinal)
    Private ReadOnly _guestResourceLogins As New Dictionary(Of String, GuestResourceLogin)(StringComparer.Ordinal)
    Private _guestSession As ExchangeControlSession
    Private _guestGeneration As Integer
    Private _guestSeenGeneration As Integer

    ' A successful result means the request was sent. The directory is the authority for the grant's existence.
    Public Async Function GrantGuestAsync(guest As String, targetId As String, broadcast As Boolean, remove As Boolean, ct As CancellationToken) As Task(Of String)
        Dim view = GetSealedRecipients()
        If view Is Nothing Then Return "not-connected"
        If Not broadcast AndAlso Not remove AndAlso Not OutwardAccessFeatures.IsOffered() Then Return "no-access"
        If Not view.CanSealThroughServer Then Return If(view.ServerMessage?.Code, "e2e-missing")
        guest = ExchangeLoginRules.Normalize(guest)
        If guest.Length = 0 OrElse Not ExchangeIds.IsValidId(targetId) Then Return "bad-request"
        Dim snapshot = GetFullDirectory()
        If broadcast Then
            If Not snapshot.Broadcasts.Any(Function(b) b.BroadcastId = targetId AndAlso b.DeviceId = view.OwnDeviceId) Then Return "unknown-resource"
        ElseIf Not snapshot.Resources.Any(Function(r) r.ResourceId = targetId AndAlso r.DeviceId = view.OwnDeviceId) Then
            Return "unknown-resource"
        End If
        Dim session As ExchangeControlSession
        SyncLock _gate
            session = _session
        End SyncLock
        If session Is Nothing Then Return "not-connected"
        For Each raw In snapshot.Grants
            Using doc = JsonDocument.Parse(raw)
                Dim g = doc.RootElement
                If GrantText(g, "guest") <> guest OrElse GrantText(g, If(broadcast, "broadcastId", "resourceId")) <> targetId Then Continue For
                If Not remove Then
                    Await RefreshGuestGrantsAsync().ConfigureAwait(False)
                    Return ""
                End If
                Dim existingGrantId As String = GrantText(g, "grantId")
                Dim sent As Boolean = Await session.SendAsync(ExchangeMessages.Ungrant(existingGrantId), ct).ConfigureAwait(False)
                If sent AndAlso Not broadcast Then Await RevokeGuestResourceLoginAsync(existingGrantId).ConfigureAwait(False)
                Return If(sent, "", "not-connected")
            End Using
        Next
        If remove Then Return "no-access"
        Dim grantId As String = LiveProducerTokens.NewId()
        Using key = KeyStore().TryLoad(view.OwnDeviceId)
            If key Is Nothing Then Return "e2e-missing"
            Dim box = ExchangeSealedGrants.RegisteringBox(grantId, view.OwnDeviceId, key)
            If box.Length = 0 Then Return "sealed-failed"
            Dim frame = ExchangeMessages.GrantTo(grantId, guest, If(broadcast, "", targetId), If(broadcast, targetId, ""), "", "", box)
            Dim reply = Await session.RequestAsync(frame, New String() {ExchangeEnvelopeTypes.Granted}, 4000, ct).ConfigureAwait(False)
            If reply Is Nothing Then Return "not-connected"
            If reply.Is(ExchangeEnvelopeTypes.Refused) Then Return reply.Text("reason")
            Return ""
        End Using
    End Function

    Private Async Function RefreshGuestGrantsAsync() As Task
        Await _guestGate.WaitAsync().ConfigureAwait(False)
        Try
            Dim publisher As ExchangeSealedBroadcastPublisher
            SyncLock _gate
                publisher = _liveSealedPublisher
            End SyncLock
            If publisher IsNot Nothing Then
                Await publisher.PublishAsync(AddressOf RefreshGuestGrantsCoreAsync).ConfigureAwait(False)
            Else
                Await RefreshGuestGrantsCoreAsync().ConfigureAwait(False)
            End If
        Catch ex As OperationCanceledException
        Catch ex As ObjectDisposedException
        Finally
            _guestGate.Release()
        End Try
    End Function

    Private Async Function RefreshGuestGrantsCoreAsync() As Task
        Try
            Dim session As ExchangeControlSession
            Dim ct As CancellationToken
            SyncLock _gate
                session = _session
                If session Is Nothing OrElse _cts Is Nothing Then Return
                ct = _cts.Token
            End SyncLock
            If Not ReferenceEquals(_guestSession, session) OrElse _guestSeenGeneration <> Volatile.Read(_guestGeneration) Then
                _guestStamps.Clear()
                If Not ReferenceEquals(_guestSession, session) Then _guestKeys.Clear()
                _guestSession = session
                _guestSeenGeneration = Volatile.Read(_guestGeneration)
            End If
            Dim view = session.Sealed
            If Not view.CanSealThroughServer Then Return
            Dim snapshot = GetFullDirectory()
            Dim present As New HashSet(Of String)(StringComparer.Ordinal)
            Using key = KeyStore().TryLoad(view.OwnDeviceId)
                If key Is Nothing Then Return
                For Each raw In snapshot.Grants
                    Using doc = JsonDocument.Parse(raw)
                        Dim g = doc.RootElement
                        Dim id = GrantText(g, "grantId")
                        If Not ExchangeIds.IsValidId(id) Then Continue For
                        present.Add(id)
                        Dim resourceId = GrantText(g, "resourceId")
                        Dim broadcastId = GrantText(g, "broadcastId")
                        Dim payload As String = ""
                        Dim live As ExchangeSealedBroadcastSession = Nothing
                        If resourceId.Length > 0 Then
                            If Not OutwardAccessFeatures.IsOffered() Then Continue For
                            Dim record = snapshot.Resources.FirstOrDefault(Function(r) r.ResourceId = resourceId AndAlso r.DeviceId = view.OwnDeviceId)
                            If record Is Nothing Then Continue For
                            Dim access = ExchangeSealedAccess.Resolve(record, view, TrustStore(), key)
                            If Not access.Opened Then Continue For
                            Dim accessInfo As ExchangeAccessInfo = Nothing
                            If Not ExchangeResourceAccess.TryRead(access.AccessJson, record.Name, accessInfo) Then Continue For
                            Dim virtualRoot As String = GrantLoginHelper.NormalizeVirtualRoot(accessInfo.Root)
                            If virtualRoot.Length = 0 Then Continue For
                            Dim grantLogin As GuestResourceLogin = Await EnsureGuestResourceLoginAsync(id, virtualRoot).ConfigureAwait(False)
                            If grantLogin Is Nothing Then Continue For
                            Dim grantedAccessJson As String = ""
                            If Not GrantLoginHelper.ReplaceAccessCredentials(access.AccessJson, record.Name, grantLogin.Login, grantLogin.Password, grantedAccessJson) Then Continue For
                            payload = ExchangeSealedGrants.ResourcePayload(grantedAccessJson)
                        Else
                            Dim record = snapshot.Broadcasts.FirstOrDefault(Function(b) b.BroadcastId = broadcastId AndAlso b.DeviceId = view.OwnDeviceId)
                            live = CurrentSealed()
                            If record Is Nothing OrElse live Is Nothing OrElse live.BroadcastId <> broadcastId Then Continue For
                            Dim access = ExchangeSealedBroadcastAccess.Resolve(record, view, TrustStore(), key)
                            If Not access.Opened Then Continue For
                            payload = ExchangeSealedGrants.BroadcastPayload(access.AccessJson)
                        End If
                        Dim recipients = ExchangeSealedAccess.GuestRecipientsOf(raw)
                        ' Keep only a digest of a payload, never its plaintext, in the change detector.
                        Dim stamp = Convert.ToHexString(Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(raw & payload)))
                        Dim previous As String = Nothing
                        If _guestStamps.TryGetValue(id, previous) AndAlso previous = stamp Then Continue For
                        DropGuestKey(id)
                        If live IsNot Nothing AndAlso recipients.Count > 0 AndAlso ExchangeSealedGrants.HasRelayKey(payload) Then
                            Dim groupKey = live.AddLink()
                            If groupKey.Length = 0 Then Continue For
                            _guestKeys(id) = Tuple.Create(live, groupKey)
                            payload = ExchangeSealedGrants.WithRelayKey(payload, groupKey)
                        End If
                        If recipients.Count > 0 Then
                            Dim box = ExchangeSealedGrants.SealPayload(payload, id, view.OwnDeviceId, key, recipients)
                            If String.IsNullOrEmpty(box) Then Continue For
                            If Not Await session.SendAsync(ExchangeMessages.GrantTo(id, GrantText(g, "guest"), resourceId, broadcastId, "", "", box), ct).ConfigureAwait(False) Then Continue For
                        End If
                        _guestStamps(id) = stamp
                    End Using
                Next
            End Using
            For Each id In _guestKeys.Keys.Where(Function(k) Not present.Contains(k)).ToArray()
                DropGuestKey(id)
                _guestStamps.Remove(id)
            Next
            For Each id In _guestResourceLogins.Keys.Where(Function(k) Not present.Contains(k)).ToArray()
                Await RevokeGuestResourceLoginAsync(id).ConfigureAwait(False)
                _guestStamps.Remove(id)
            Next
        Catch ex As OperationCanceledException
        Catch ex As ObjectDisposedException
        Catch ex As JsonException
        End Try
    End Function

    Private Async Function EnsureGuestResourceLoginAsync(grantId As String, virtualRoot As String) As Task(Of GuestResourceLogin)
        Dim existing As GuestResourceLogin = Nothing
        If _guestResourceLogins.TryGetValue(grantId, existing) Then
            If String.Equals(existing.VirtualRoot, virtualRoot, StringComparison.Ordinal) Then Return existing
            Await RevokeGuestResourceLoginAsync(grantId).ConfigureAwait(False)
        End If
        Dim creator = _ports.CreateGrantLogin
        If creator Is Nothing Then Return Nothing
        Dim login As String = GrantLoginHelper.GuestLoginName(grantId)
        If login.Length = 0 Then Return Nothing
        Dim generated As String = GrantLoginHelper.GenerateGuestPassword()
        Try
            Dim resp As WorkerResponse = Await creator(virtualRoot, login, generated).ConfigureAwait(False)
            If resp IsNot Nothing AndAlso Not resp.Ok AndAlso String.Equals(resp.ErrorKind, GrantLoginErrorKinds.NameTaken, StringComparison.Ordinal) Then
                Dim revoker = _ports.RevokeGrantLogin
                If revoker IsNot Nothing Then
                    Await revoker(login).ConfigureAwait(False)
                    resp = Await creator(virtualRoot, login, generated).ConfigureAwait(False)
                End If
            End If
            If resp Is Nothing OrElse Not resp.Ok Then Return Nothing
            Dim created As New GuestResourceLogin(virtualRoot, login, generated)
            _guestResourceLogins(grantId) = created
            Return created
        Catch ex As OperationCanceledException
            Throw
        Catch ex As Exception
            Return Nothing
        Finally
            generated = ""
        End Try
    End Function

    Private Async Function RevokeGuestResourceLoginAsync(grantId As String) As Task
        Dim login As String = GrantLoginHelper.GuestLoginName(grantId)
        Dim tracked As GuestResourceLogin = Nothing
        If _guestResourceLogins.TryGetValue(grantId, tracked) Then
            login = tracked.Login
            tracked.Wipe()
            _guestResourceLogins.Remove(grantId)
        End If
        If String.IsNullOrEmpty(login) Then Return
        Dim revoker = _ports.RevokeGrantLogin
        If revoker Is Nothing Then Return
        Try
            Await revoker(login).ConfigureAwait(False)
        Catch
        End Try
    End Function

    Private Async Function DropAllGuestResourceLoginsAsync() As Task
        For Each id As String In _guestResourceLogins.Keys.ToArray()
            Await RevokeGuestResourceLoginAsync(id).ConfigureAwait(False)
        Next
        _guestStamps.Clear()
    End Function

    Private Sub DropGuestKey(id As String)
        Dim kept As Tuple(Of ExchangeSealedBroadcastSession, String) = Nothing
        If _guestKeys.TryGetValue(id, kept) Then
            kept.Item1.WithdrawLink(kept.Item2)
            _guestKeys.Remove(id)
        End If
    End Sub

    Private Shared Function GrantText(root As JsonElement, name As String) As String
        Dim value As JsonElement
        If root.TryGetProperty(name, value) AndAlso value.ValueKind = JsonValueKind.String Then Return value.GetString()
        Return ""
    End Function
End Class
