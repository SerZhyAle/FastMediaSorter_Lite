Option Strict On

Imports System.IO
Imports System.Threading

' FMSWIN-0925: sign-in input, the typed sign-in outcome, the stored entries, sign-out and the "sign in again" signal.

''' <summary>Why a sign-in input was not accepted.</summary>
Public Enum ExchangeKitInputRefusal
    None = 0
    ''' <summary>Nothing was given.</summary>
    Empty = 1
    ''' <summary>The text or the file is not a connection string: <see cref="ExchangeKitSignInInput.ReasonToken"/> says why.</summary>
    NotAccepted = 2
    ''' <summary>The picture holds no readable QR code.</summary>
    NoQrCode = 3
    ''' <summary>The file does not exist or cannot be read.</summary>
    FileUnreadable = 4
End Enum

''' <summary>What a person gave to sign in with: a connection string (or a typed host:port), a picture of its QR code, or an
''' invitation file (.fmsexch). The string may hold a one-time invitation: the object never shows its text.</summary>
Public NotInheritable Class ExchangeKitSignInInput

    Friend ReadOnly Property Classified As ExchangeConnectInput
    Public ReadOnly Property Refusal As ExchangeKitInputRefusal
    ''' <summary>The connection-string reason token ("not-a-string", "bad-fp", "newer-major", ..), else "".</summary>
    Public ReadOnly Property ReasonToken As String
    ''' <summary>What a refused text resembles ("share-code", "url"), else "".</summary>
    Public ReadOnly Property Looks As String

    Private Sub New(classified As ExchangeConnectInput, refusal As ExchangeKitInputRefusal, reasonToken As String, looks As String)
        Me.Classified = classified
        Me.Refusal = refusal
        Me.ReasonToken = reasonToken
        Me.Looks = looks
    End Sub

    Public ReadOnly Property IsUsable As Boolean
        Get
            Return Refusal = ExchangeKitInputRefusal.None
        End Get
    End Property

    ''' <summary>host:port the password would go to; show it before the person types one. "" when refused.</summary>
    Public ReadOnly Property Server As String
        Get
            Return If(IsUsable, Classified.Value.Endpoint, "")
        End Get
    End Property

    ''' <summary>The server's own name from the string: a label of unverified origin, may be "".</summary>
    Public ReadOnly Property ServerName As String
        Get
            Return If(IsUsable, Classified.Value.Name, "")
        End Get
    End Property

    ''' <summary>True when the string carries the certificate fingerprint: no trust question is asked.</summary>
    Public ReadOnly Property HasFingerprint As Boolean
        Get
            Return IsUsable AndAlso Classified.HasPin
        End Get
    End Property

    ''' <summary>A connection string or a host:port.</summary>
    Public Shared Function FromText(text As String) As ExchangeKitSignInInput
        Return FromClassified(ExchangeConnectInput.Classify(text))
    End Function

    ''' <summary>A picture that holds the string's QR code (png, jpg, bmp, gif; at most 4096 pixels a side).</summary>
    Public Shared Function FromPicture(content As Byte()) As ExchangeKitSignInInput
        Dim text As String = ""
        If Not ExchangeQrDecoder.TryDecodeBytes(content, text) Then Return Refused(ExchangeKitInputRefusal.NoQrCode)
        Return FromText(text)
    End Function

    ''' <summary>An invitation or connection file (.fmsexch), or a picture file of the QR code, told apart by the extension.</summary>
    Public Shared Function FromFile(filePath As String) As ExchangeKitSignInInput
        If String.IsNullOrWhiteSpace(filePath) Then Return Refused(ExchangeKitInputRefusal.Empty)
        Try
            Dim info As New FileInfo(filePath)
            If Not info.Exists Then Return Refused(ExchangeKitInputRefusal.FileUnreadable)
            If ExchangeQrDecoder.IsImageFile(filePath) Then
                Dim text As String = ""
                If Not ExchangeQrDecoder.TryDecodeFile(filePath, text) Then Return Refused(ExchangeKitInputRefusal.NoQrCode)
                Return FromText(text)
            End If
            If info.Length > ExchangeConnectionString.MaxFile Then
                Return New ExchangeKitSignInInput(Nothing, ExchangeKitInputRefusal.NotAccepted, ExchangeConnectionStringReason.FileTooLong, "")
            End If
            Return FromClassified(ExchangeConnectInput.ClassifyFile(File.ReadAllBytes(filePath)))
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse
                                   TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException
            Return Refused(ExchangeKitInputRefusal.FileUnreadable)
        End Try
    End Function

    Private Shared Function FromClassified(classified As ExchangeConnectInput) As ExchangeKitSignInInput
        If classified.IsUsable Then Return New ExchangeKitSignInInput(classified, ExchangeKitInputRefusal.None, "", "")
        Return New ExchangeKitSignInInput(classified,
            If(classified.Kind = ExchangeConnectInputKind.Empty, ExchangeKitInputRefusal.Empty, ExchangeKitInputRefusal.NotAccepted),
            classified.Reason, classified.Looks)
    End Function

    Private Shared Function Refused(reason As ExchangeKitInputRefusal) As ExchangeKitSignInInput
        Return New ExchangeKitSignInInput(Nothing, reason, "", "")
    End Function

    Public Overrides Function ToString() As String
        Return "ExchangeKitSignInInput " & Refusal.ToString()
    End Function

End Class

''' <summary>How a sign-in ended.</summary>
Public Enum ExchangeKitSignInOutcome
    Added = ExchangeConnectResultKind.Added
    InputRefused = ExchangeConnectResultKind.InputRefused
    ''' <summary>The server's certificate is not the expected one: nothing was sent to it.</summary>
    PinMismatch = ExchangeConnectResultKind.PinMismatch
    ''' <summary>The certificate is unknown and was not accepted.</summary>
    TrustDeclined = ExchangeConnectResultKind.TrustDeclined
    ''' <summary>See <see cref="ExchangeKitSignInResult.Failure"/> and <see cref="ExchangeKitSignInResult.RefusalReason"/>.</summary>
    JoinFailed = ExchangeConnectResultKind.Failed
    Cancelled = ExchangeConnectResultKind.Cancelled
End Enum

''' <summary>Why the join itself failed.</summary>
Public Enum ExchangeKitJoinFailure
    None = 0
    ''' <summary>The server refused; see <see cref="ExchangeKitSignInResult.RefusalReason"/> ("bad-credentials", "device-revoked", ..).</summary>
    Refused = ExchangeConsumerEnrollOutcome.Refused
    Untrusted = ExchangeConsumerEnrollOutcome.Untrusted
    TlsFailed = ExchangeConsumerEnrollOutcome.TlsFailed
    Network = ExchangeConsumerEnrollOutcome.Network
    TimedOut = ExchangeConsumerEnrollOutcome.TimedOut
    Protocol = ExchangeConsumerEnrollOutcome.Protocol
    ''' <summary>No login or no password: nothing was sent.</summary>
    BadInput = ExchangeConsumerEnrollOutcome.BadInput
    ''' <summary>The server enrolled the device, but it could not be stored here.</summary>
    StoreFailed = ExchangeConsumerEnrollOutcome.StoreFailed
    ''' <summary>The host holds as many sign-ins as the kit keeps.</summary>
    TooMany = ExchangeConsumerEnrollOutcome.TooMany
    Unanswered = ExchangeConsumerEnrollOutcome.Unanswered
End Enum

''' <summary>The result of one <see cref="ExchangeKitClient.SignInAsync"/>.</summary>
Public NotInheritable Class ExchangeKitSignInResult
    Public ReadOnly Property Outcome As ExchangeKitSignInOutcome
    ''' <summary>The key of the stored entry; "" unless <see cref="ExchangeKitSignInOutcome.Added"/>.</summary>
    Public ReadOnly Property EntryId As String = ""
    ''' <summary>Set when the outcome is <see cref="ExchangeKitSignInOutcome.InputRefused"/>.</summary>
    Public ReadOnly Property Input As ExchangeKitSignInInput
    Public ReadOnly Property Failure As ExchangeKitJoinFailure
    ''' <summary>The server's reason token, else "".</summary>
    Public ReadOnly Property RefusalReason As String = ""
    ''' <summary>The fingerprint the string or the stored entry held, else "".</summary>
    Public ReadOnly Property ExpectedFingerprint As String = ""
    ''' <summary>The fingerprint the server presented, else "".</summary>
    Public ReadOnly Property SeenFingerprint As String = ""

    Friend Sub New(input As ExchangeKitSignInInput, result As ExchangeConnectResult)
        Me.Input = input
        Outcome = CType(result.Kind, ExchangeKitSignInOutcome)
        ' a cancelled certificate probe arrives as a failed join
        If result.Enroll = ExchangeConsumerEnrollOutcome.Cancelled Then Outcome = ExchangeKitSignInOutcome.Cancelled
        If result.Entry IsNot Nothing Then EntryId = result.Entry.Id
        If Outcome = ExchangeKitSignInOutcome.JoinFailed Then
            Failure = CType(result.Enroll, ExchangeKitJoinFailure)
            If Failure = ExchangeKitJoinFailure.Refused Then RefusalReason = ExchangeRefusals.WireName(result.Refusal)
        End If
        ExpectedFingerprint = result.Expected
        SeenFingerprint = result.Seen
    End Sub

    Friend Sub New(input As ExchangeKitSignInInput)
        Me.Input = input
        Outcome = ExchangeKitSignInOutcome.InputRefused
    End Sub

    Public Overrides Function ToString() As String
        Return "ExchangeKitSignInResult " & Outcome.ToString()
    End Function
End Class

''' <summary>One sign-in this host holds.</summary>
Public NotInheritable Class ExchangeKitEntry
    Public ReadOnly Property EntryId As String
    ''' <summary>The server's name, else its address.</summary>
    Public ReadOnly Property ServerLabel As String
    Public ReadOnly Property DeviceId As String
    Public ReadOnly Property DeviceName As String
    ''' <summary>True when no token is stored any more (revoked, or unreadable): sign in again.</summary>
    Public ReadOnly Property NeedsSignIn As Boolean

    Friend Sub New(entry As ExchangeEntry, needsSignIn As Boolean)
        EntryId = entry.Id
        ServerLabel = entry.DisplayName
        DeviceId = entry.DeviceId
        DeviceName = entry.DeviceName
        Me.NeedsSignIn = needsSignIn
    End Sub
End Class

''' <summary>The result of one <see cref="ExchangeKitClient.SignOutAsync"/>. The entry is gone from this host in every case.</summary>
Public NotInheritable Class ExchangeKitSignOutResult
    ''' <summary>False: the server was not told, so it lists this device until another device of the account removes it.</summary>
    Public ReadOnly Property ServerTold As Boolean

    Friend Sub New(serverTold As Boolean)
        Me.ServerTold = serverTold
    End Sub
End Class

''' <summary>Why a call asks the person to sign in again.</summary>
Public Enum ExchangeKitSignInRequiredReason
    DeviceRevoked = 1
    ''' <summary>The token is no longer accepted (the password changed, ..) or is no longer stored.</summary>
    TokenNotAccepted = 2
    ''' <summary>The server presents another certificate than the one this entry trusts.</summary>
    ServerKeyChanged = 3
End Enum

''' <summary>Thrown by a call on an entry that cannot work until the person signs in again.</summary>
Public NotInheritable Class ExchangeKitSignInRequiredException
    Inherits InvalidOperationException

    Public ReadOnly Property EntryId As String
    Public ReadOnly Property Reason As ExchangeKitSignInRequiredReason

    Friend Sub New(entryId As String, reason As ExchangeKitSignInRequiredReason, token As String)
        MyBase.New("sign in again: " & token)
        Me.EntryId = entryId
        Me.Reason = reason
    End Sub
End Class

Partial Public NotInheritable Class ExchangeKitClient

    ''' <summary>Signs in (enroll) and stores the entry. Signing in again with the same server and login keeps the entry and its
    ''' device; a command listener of that entry is stopped, start it again.</summary>
    ''' <param name="confirmTrust">Asked with (host:port, fingerprint) only for an unknown certificate of an input without a
    ''' fingerprint; True trusts and remembers it. May run off the UI thread. Nothing: such a certificate is declined.</param>
    Public Async Function SignInAsync(input As ExchangeKitSignInInput, login As String, password As String, deviceName As String,
                                      Optional confirmTrust As Func(Of String, String, Boolean) = Nothing,
                                      Optional ct As CancellationToken = Nothing) As Task(Of ExchangeKitSignInResult)
        If input Is Nothing Then Throw New ArgumentNullException(NameOf(input))
        If Not input.IsUsable Then Return New ExchangeKitSignInResult(input)
        ' signing in again: the entry's own fingerprint stays the trust anchor unless the input brings one
        Dim held As ExchangeEntry = _ports.Entries.FindByIdentity(input.Server, If(login, "").Trim())
        Dim result As ExchangeConnectResult
        Try
            result = Await ExchangeConnectFlow.RunClassifiedAsync(input.Classified, login, password, If(held Is Nothing, "", held.Pin),
                                                                  deviceName, _ports, confirmTrust, ct).ConfigureAwait(False)
        Catch ex As OperationCanceledException
            result = New ExchangeConnectResult(ExchangeConnectResultKind.Cancelled, Nothing, input.Classified,
                                               ExchangeConsumerEnrollOutcome.Cancelled, ExchangeRefusal.Unknown, "", "")
        End Try
        If result.Kind = ExchangeConnectResultKind.Added Then
            Dim listener As ExchangeKitCommandListener = ListenerOf(result.Entry.Id)
            If listener IsNot Nothing Then Await listener.StopAsync().ConfigureAwait(False)
            Await ReleasePublisherAsync(result.Entry.Id, 5000, CancellationToken.None).ConfigureAwait(False)
        End If
        Return New ExchangeKitSignInResult(input, result)
    End Function

    ''' <summary>The sign-ins this host holds, oldest first. Makes no network call and creates nothing.</summary>
    Public Function ListEntries() As IReadOnlyList(Of ExchangeKitEntry)
        Return _ports.Entries.Load().Select(
            Function(e)
                Dim token As String = ""
                Return New ExchangeKitEntry(e, Not _ports.Entries.TokenStoreFor(e.Id).TryLoad(e.DeviceId, token))
            End Function).ToList().AsReadOnly()
    End Function

    ''' <summary>Removes one sign-in: the device removes itself from the account when the server is reachable, then the entry,
    ''' its token and its device key are deleted here in every case.</summary>
    ''' <param name="timeoutMs">The longest the wait for the server takes.</param>
    Public Async Function SignOutAsync(entryId As String, timeoutMs As Integer,
                                       Optional ct As CancellationToken = Nothing) As Task(Of ExchangeKitSignOutResult)
        Dim entry As ExchangeEntry = EntryOf(entryId)
        Dim told As Boolean = False
        Try
            Dim listener As ExchangeKitCommandListener = ListenerOf(entry.Id)
            If listener IsNot Nothing Then Await listener.StopAsync().ConfigureAwait(False)
            Await ReleasePublisherAsync(entry.Id, timeoutMs, ct).ConfigureAwait(False)
            told = Await WithSessionAsync(Of Boolean)(entry, ct, Async Function(session)
                Await session.GetDirectoryAsync(0, timeoutMs, ct).ConfigureAwait(False)
                Dim asks As ExchangeKitSignInRequiredException = Await AsksAgainAsync(session, ct).ConfigureAwait(False)
                ' a revoked device is already gone from the account
                If asks IsNot Nothing Then Return asks.Reason = ExchangeKitSignInRequiredReason.DeviceRevoked
                Dim live As ExchangeControlSession = session.LiveControlSession()
                If live Is Nothing Then Return False
                Dim sent As Boolean = Await live.RevokeAsync(entry.DeviceId, ct).ConfigureAwait(False)
                ' the frame gets a moment to leave before the stream is closed
                If sent Then Await Task.Delay(150, CancellationToken.None).ConfigureAwait(False)
                Return sent
            End Function).ConfigureAwait(False)
        Catch ex As Exception When TypeOf ex Is OperationCanceledException OrElse TypeOf ex Is IOException OrElse
                                   TypeOf ex Is ExchangeWireException OrElse TypeOf ex Is InvalidOperationException
            ' the leaving goes on here whatever the server's side did
            ExchangeHost.Current.Log("Exchange: sign-out could not tell the server: " & ex.GetType().Name)
        End Try
        _ports.CommandDeclared?.Forget(entry.DeviceId)
        _ports.Entries.Remove(entry.Id)
        SyncLock _hooks
            _hooks.Remove(entry.Id)
        End SyncLock
        Return New ExchangeKitSignOutResult(told)
    End Function

    ''' <summary>Waits for the entry's directory and throws when the session stopped because the person must sign in again.</summary>
    Private Async Function DirectoryOfAsync(session As ExchangeEntrySession, timeoutMs As Integer,
                                            ct As CancellationToken) As Task(Of ExchangeAgentDirectoryResult)
        Dim answer As ExchangeAgentDirectoryResult = Await session.GetDirectoryAsync(0, timeoutMs, ct).ConfigureAwait(False)
        Dim asks As ExchangeKitSignInRequiredException = Await AsksAgainAsync(session, ct).ConfigureAwait(False)
        If asks IsNot Nothing Then Throw asks
        Return answer
    End Function

    Private Shared Async Function AsksAgainAsync(session As ExchangeEntrySession,
                                                 ct As CancellationToken) As Task(Of ExchangeKitSignInRequiredException)
        Dim info As ExchangeAgentStateInfo = (Await session.GetStateAsync(ct).ConfigureAwait(False)).Info
        Select Case info.State
            Case ExchangeAgentState.PinMismatch
                Return New ExchangeKitSignInRequiredException(session.Entry.Id, ExchangeKitSignInRequiredReason.ServerKeyChanged, info.LastReason)
            Case ExchangeAgentState.SignInAgain
                Return New ExchangeKitSignInRequiredException(session.Entry.Id,
                    If(info.LastReason = ExchangeRefusals.WireName(ExchangeRefusal.DeviceRevoked),
                       ExchangeKitSignInRequiredReason.DeviceRevoked, ExchangeKitSignInRequiredReason.TokenNotAccepted), info.LastReason)
            Case Else
                Return Nothing
        End Select
    End Function

End Class
