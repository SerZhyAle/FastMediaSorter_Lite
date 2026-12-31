#If Not NETFRAMEWORK Then
Option Strict On
Option Explicit On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.IO
Imports System.Threading
Imports System.Threading.Tasks
Imports fmsl.AppCommands
Imports Sza.AppCommandsKit

''' <summary>
''' Local-only exchange account verbs of the viewer's command line (tickets FMSWIN-0876, FMSWIN-1320, APP-COMMANDS rules 1, 5, 13, 14):
''' <c>exchange sign-in</c> (registering when the connection string carries an invitation or <c>--invitation-word-file</c> is given),
''' <c>exchange sign-out</c>, <c>exchange devices</c>, <c>exchange device-remove</c>, <c>exchange link</c>, and <c>exchange mode</c>.
'''
''' Built over <see cref="ExchangeConnectFlow"/> and <see cref="ExchangeEntryStore"/> so certificate trust is verified before any
''' credential leaves the PC and no secret, login or server address is ever written to a log or response. Never remote (REMOTE-CONTROL rule 7).
''' </summary>
Friend Module ViewerExchangeAccountCli

    Friend Const SignInVerb As String = "exchange sign-in"
    Friend Const SignOutVerb As String = "exchange sign-out"
    Friend Const DevicesVerb As String = "exchange devices"
    Friend Const DeviceRemoveVerb As String = "exchange device-remove"
    Friend Const LinkVerb As String = "exchange link"
    Friend Const ModeVerb As String = "exchange mode"

    Private Const NetworkBoundMs As Integer = 25000

    ''' <summary>Verbs blocked inside a <c>device exec</c> shell (REMOTE-CONTROL 0.29 rule 36, P11).</summary>
    Friend Function IsBlockedInRemoteShell(verbName As String) As Boolean
        Return String.Equals(verbName, LinkVerb, StringComparison.Ordinal) OrElse
               String.Equals(verbName, DeviceRemoveVerb, StringComparison.Ordinal) OrElse
               String.Equals(verbName, ModeVerb, StringComparison.Ordinal)
    End Function

    ''' <summary>Checks command-line options before anything is started or sent. <paramref name="refusal"/> names the option.
    ''' <paramref name="fromRemoteShell"/> refuses P11 verbs inside a shell opened by <c>device exec</c>.</summary>
    Friend Function ValidateArguments(parsed As AppParsedCommand, ByRef refusal As AppCommandRefusal,
                                      Optional fromRemoteShell As Boolean = False) As Boolean
        refusal = Nothing
        If parsed Is Nothing OrElse parsed.Command Is Nothing Then Return True
        If fromRemoteShell AndAlso IsBlockedInRemoteShell(parsed.Command.Name) Then
            refusal = AppCommandRefusal.ForHost(AppCommandReason.UnknownVerb, AppCommandsProtocol.DetailUnknownVerb, parsed.Command.Name, parsed.Command, AppExitCode.Usage)
            Return False
        End If
        Select Case parsed.Command.Name
            Case SignInVerb
                If parsed.Has("server") Then
                    Dim address As ExchangeServerAddress = Nothing
                    If Not ExchangeServerAddress.TryParse(If(parsed.Value("server"), String.Empty).Trim(), address) Then refusal = Bad("--server")
                    If refusal Is Nothing AndAlso Not parsed.Has("login") Then refusal = Missing("--login")
                End If
                If refusal Is Nothing AndAlso parsed.Has("login") AndAlso If(parsed.Value("login"), String.Empty).Trim().Length = 0 Then
                    refusal = Bad("--login")
                End If
                If refusal Is Nothing AndAlso parsed.Has("fingerprint") AndAlso
                   Not ExchangeTrust.IsFingerprint(If(parsed.Value("fingerprint"), String.Empty).Trim()) Then
                    refusal = Bad("--fingerprint")
                End If
                If refusal Is Nothing AndAlso parsed.Has("invitation-word-file") AndAlso
                   (parsed.Flag("code") OrElse String.IsNullOrWhiteSpace(parsed.Value("invitation-word-file"))) Then
                    refusal = Bad("--invitation-word-file")
                End If
            Case SignOutVerb
                If Not parsed.Flag("yes") Then
                    refusal = Missing("--yes")
                Else
                    If parsed.Has("server") Then
                        Dim address As ExchangeServerAddress = Nothing
                        If Not ExchangeServerAddress.TryParse(If(parsed.Value("server"), String.Empty).Trim(), address) Then refusal = Bad("--server")
                    End If
                    If refusal Is Nothing AndAlso parsed.Has("login") Then
                        If Not parsed.Has("server") Then
                            refusal = Missing("--server")
                        ElseIf If(parsed.Value("login"), String.Empty).Trim().Length = 0 Then
                            refusal = Bad("--login")
                        End If
                    End If
                End If
            Case DevicesVerb
                ' No extra options beyond --json and --result.
            Case DeviceRemoveVerb
                If String.IsNullOrWhiteSpace(parsed.Value("device")) Then
                    refusal = Bad("--device")
                ElseIf Not parsed.Flag("yes") Then
                    refusal = Missing("--yes")
                End If
            Case LinkVerb
                If parsed.Has("out") Then
                    If String.IsNullOrWhiteSpace(parsed.Value("out")) Then refusal = Bad("--out")
                    If refusal Is Nothing AndAlso parsed.Has("device-name") Then refusal = Bad("--device-name")
                ElseIf parsed.Has("from") Then
                    If String.IsNullOrWhiteSpace(parsed.Value("from")) Then refusal = Bad("--from")
                    If refusal Is Nothing AndAlso parsed.Flag("overwrite") Then refusal = Bad("--overwrite")
                Else
                    refusal = Missing("--out")
                End If
            Case ModeVerb
                Dim modeText As String = If(parsed.Values.Count > 0, parsed.Values(0), String.Empty)
                If String.Equals(modeText, ViewerCommandTable.ModePersonal, StringComparison.Ordinal) Then
                    If Not parsed.Flag("yes") Then refusal = Missing("--yes")
                ElseIf Not String.Equals(modeText, ViewerCommandTable.ModeStrict, StringComparison.Ordinal) Then
                    refusal = Bad("mode")
                End If
        End Select
        Return refusal Is Nothing
    End Function

    ''' <summary>Runs <c>exchange sign-in</c> for the viewer using <see cref="ExchangeConnectFlow"/>.</summary>
    Friend Async Function SignInAsync(parsed As AppParsedCommand, workingDir As String, requestId As String,
                                      Optional ports As ExchangeConsumerPorts = Nothing,
                                      Optional offered As Boolean? = Nothing,
                                      Optional readStdin As Func(Of String) = Nothing) As Task(Of AppCommandResponse)
        Dim refusal As AppCommandRefusal = Nothing
        If Not ValidateArguments(parsed, refusal) Then Return Refuse(requestId, refusal)
        Dim isOffered As Boolean = If(offered.HasValue, offered.Value, ExchangeFeatures.IsEnabled())
        If Not isOffered Then Return NotOffered(requestId)

        Dim secretText As String = Nothing
        Dim wordText As String = Nothing
        Dim useCode As Boolean = parsed.Flag("code")
        Try
            If parsed.Flag("secret-stdin") Then
                Dim rawStdin As String = Nothing
                If readStdin IsNot Nothing Then
                    If Not CommandFiles.TryReadSecretFromText(readStdin.Invoke(), rawStdin) OrElse String.IsNullOrWhiteSpace(rawStdin) Then
                        Return Refuse(requestId, Bad("--secret-stdin"))
                    End If
                ElseIf Not CommandFiles.TryReadSecretFromStdin(rawStdin) OrElse String.IsNullOrWhiteSpace(rawStdin) Then
                    Return Refuse(requestId, Bad("--secret-stdin"))
                End If
                secretText = rawStdin
            ElseIf Not CommandFiles.TryReadSecret(FullPath(parsed.Value("secret-file"), workingDir), secretText) OrElse
               secretText.Length = 0 OrElse (useCode AndAlso secretText.Trim().Length = 0) Then
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing,
                    AppCommandsText.ForRefusal(Bad("--secret-file")))
            End If

            Dim useSharedWord As Boolean = parsed.Has("invitation-word-file")
            If useSharedWord Then
                If Not CommandFiles.TryReadSecret(FullPath(parsed.Value("invitation-word-file"), workingDir), wordText) OrElse wordText.Length = 0 Then
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing,
                        AppCommandsText.ForRefusal(Bad("--invitation-word-file")))
                End If
            End If

            Dim rawInput As String
            If parsed.Has("connection-file") Then
                Dim line As String = Nothing
                If Not CommandFiles.TryReadSecret(FullPath(parsed.Value("connection-file"), workingDir), line) Then
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing,
                        AppCommandsText.ForRefusal(Bad("--connection-file")))
                End If
                rawInput = If(line, String.Empty).Trim()
            Else
                rawInput = If(parsed.Value("server"), String.Empty).Trim()
            End If

            Dim input As ExchangeConnectInput = ExchangeConnectInput.Classify(rawInput)
            If Not input.IsUsable Then
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument,
                    ExchangeEntryText.InputRefusal(input.Reason, input.Looks))
            End If
            If useCode AndAlso input.HasInvitation Then
                Return Refuse(requestId, Bad("--code"))
            End If
            If useSharedWord AndAlso input.HasInvitation Then
                Return Refuse(requestId, Bad("--invitation-word-file"))
            End If

            Dim endpoint As String = input.Value.Endpoint
            Dim login As String = If(parsed.Has("login"), If(parsed.Value("login"), String.Empty).Trim(), If(input.Value.Login, String.Empty).Trim())
            If login.Length = 0 Then Return Refuse(requestId, Missing("--login"))

            Dim effectivePorts As ExchangeConsumerPorts = If(ports, ExchangeConsumerPortsFactory.Create())
            Dim existing As ExchangeEntry = effectivePorts.Entries.FindByIdentity(endpoint, login)
            If existing IsNot Nothing AndAlso effectivePorts.Entries.TokenStoreFor(existing.Id).Exists() AndAlso Not parsed.Flag("replace") Then
                Return SignedInAnswer(requestId, ViewerCommandTable.AccountAlready)
            End If

            Dim registers As Boolean = input.HasInvitation OrElse useSharedWord
            If registers Then
                Dim verdict As Integer = ExchangePasswordVerdict.Of(secretText)
                If verdict >= 0 Then
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument, ExchangeEntryText.PasswordPolicyFailure(verdict))
                End If
            End If

            Dim namedFp As String = If(parsed.Value("fingerprint"), String.Empty).Trim()
            Dim flowInput As String = rawInput
            Dim pinOfEntry As String = String.Empty
            If input.HasPin Then
                If namedFp.Length > 0 AndAlso Not String.Equals(namedFp, input.Value.Fingerprint, StringComparison.OrdinalIgnoreCase) Then
                    Return Refuse(requestId, Bad("--fingerprint"))
                End If
            ElseIf namedFp.Length > 0 Then
                Dim pinnedString As String = BuildPinnedConnectionString(endpoint, namedFp, input.Value.Name,
                    If(input.HasInvitation, input.Value.Invitation, String.Empty))
                If pinnedString Is Nothing Then Return Refuse(requestId, Bad("--fingerprint"))
                flowInput = pinnedString
            ElseIf existing IsNot Nothing Then
                pinOfEntry = existing.Pin
            End If

            Dim deviceName As String = If(parsed.Value("device-name"), String.Empty).Trim()
            Dim seenUntrustedFp As String = String.Empty
            Dim confirmTrust As Func(Of String, String, Boolean) =
                Function(hostPort As String, fp As String) As Boolean
                    seenUntrustedFp = If(fp, String.Empty)
                    Return False
                End Function

            Using bound As New CancellationTokenSource(NetworkBoundMs)
                Try
                    Dim result As ExchangeConnectResult
                    If registers Then
                        result = Await ExchangeConnectFlow.RegisterAsync(flowInput, login, secretText,
                            If(useSharedWord, wordText, String.Empty), deviceName, effectivePorts, confirmTrust, bound.Token).ConfigureAwait(False)
                    Else
                        result = Await ExchangeConnectFlow.RunAsync(flowInput, login, secretText, pinOfEntry,
                            deviceName, effectivePorts, confirmTrust, bound.Token, usePairingCode:=useCode).ConfigureAwait(False)
                    End If

                    If result Is Nothing Then
                        Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error],
                            AppCommandsText.ForReason(AppCommandReason.[Error]))
                    End If

                    Select Case result.Kind
                        Case ExchangeConnectResultKind.Added
                            Return SignedInAnswer(requestId, If(registers, ViewerCommandTable.AccountRegistered, ViewerCommandTable.AccountSignedIn))
                        Case ExchangeConnectResultKind.PinMismatch
                            Dim untrustedResp As AppCommandResponse = AppCommandsProtocol.ReasonResponse(
                                requestId, AppCommandReason.UntrustedCert, AppCommandsText.ForRefusal(Bad("--fingerprint")))
                            untrustedResp.Data = OutcomeData(ViewerCommandTable.AccountUntrusted, result.Seen)
                            Return untrustedResp
                        Case ExchangeConnectResultKind.TrustDeclined
                            Dim fpOut As String = If(String.IsNullOrEmpty(result.Seen), seenUntrustedFp, result.Seen)
                            Dim untrustedResp As AppCommandResponse = AppCommandsProtocol.ReasonResponse(
                                requestId, AppCommandReason.UntrustedCert, AppCommandsText.ForRefusal(Missing("--fingerprint")))
                            untrustedResp.Data = OutcomeData(ViewerCommandTable.AccountUntrusted, fpOut)
                            Return untrustedResp
                        Case ExchangeConnectResultKind.Cancelled
                            If bound.IsCancellationRequested Then Return TimedOut(requestId)
                            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error],
                                AppCommandsText.ForReason(AppCommandReason.[Error]))
                        Case ExchangeConnectResultKind.InputRefused
                            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument,
                                ExchangeEntryText.InputRefusal(result.Input.Reason, result.Input.Looks))
                        Case Else
                            Return AppCommandsProtocol.ReasonResponse(requestId, ReasonOfEnroll(result.Enroll),
                                ExchangeEntryText.FlowFailure(result, registers, useCode))
                    End Select
                Catch ex As OperationCanceledException
                    Return TimedOut(requestId)
                End Try
            End Using
        Finally
            secretText = Nothing
            wordText = Nothing
        End Try
    End Function

    ''' <summary>Runs <c>exchange sign-out</c> for the viewer: revokes on live sessions when available and removes local entries.</summary>
    Friend Async Function SignOutAsync(parsed As AppParsedCommand, requestId As String,
                                       Optional store As ExchangeEntryStore = Nothing,
                                       Optional revokeOnServer As Func(Of ExchangeEntry, CancellationToken, Task(Of Boolean)) = Nothing,
                                       Optional afterRemove As Action(Of ExchangeEntry) = Nothing,
                                       Optional offered As Boolean? = Nothing) As Task(Of AppCommandResponse)
        Dim refusal As AppCommandRefusal = Nothing
        If Not ValidateArguments(parsed, refusal) Then Return Refuse(requestId, refusal)
        Dim isOffered As Boolean = If(offered.HasValue, offered.Value, ExchangeFeatures.IsEnabled())
        If Not isOffered Then Return NotOffered(requestId)

        Dim entries As ExchangeEntryStore = If(store, ExchangeEntryStore.CreateDefault())
        Dim loaded As List(Of ExchangeEntry) = entries.Load()

        Dim filterServer As String = Nothing
        If parsed.Has("server") Then
            Dim addr As ExchangeServerAddress = Nothing
            If Not ExchangeServerAddress.TryParse(If(parsed.Value("server"), String.Empty).Trim(), addr) Then
                Return Refuse(requestId, Bad("--server"))
            End If
            filterServer = New ExchangeServerAddress(addr.Host.ToLowerInvariant(), addr.Port).ToString()
        End If
        Dim filterLogin As String = If(parsed.Has("login"), If(parsed.Value("login"), String.Empty).Trim(), Nothing)

        Dim matches As New List(Of ExchangeEntry)()
        For Each e As ExchangeEntry In loaded
            If e Is Nothing Then Continue For
            If filterServer IsNot Nothing AndAlso Not String.Equals(e.Server, filterServer, StringComparison.OrdinalIgnoreCase) Then Continue For
            If filterLogin IsNot Nothing AndAlso Not String.Equals(e.Login, filterLogin, StringComparison.OrdinalIgnoreCase) Then Continue For
            matches.Add(e)
        Next

        If matches.Count = 0 Then
            Return SignedOutAnswer(requestId, ViewerCommandTable.AccountNone, 0, True)
        End If

        Dim allTold As Boolean = True
        Using bound As New CancellationTokenSource(NetworkBoundMs)
            For Each entry As ExchangeEntry In matches
                Dim told As Boolean = False
                If revokeOnServer IsNot Nothing Then
                    Try
                        told = Await revokeOnServer.Invoke(entry, bound.Token).ConfigureAwait(False)
                    Catch ex As OperationCanceledException
                        told = False
                    Catch ex As IOException
                        told = False
                    Catch ex As ExchangeWireException
                        told = False
                    End Try
                End If
                If Not told Then allTold = False
                If afterRemove IsNot Nothing Then afterRemove.Invoke(entry)
                Try
                    ExternalControlOnboardingFile.DeleteIfExists(entries.TokenStoreFor(entry.Id).FolderPath)
                Catch ex As ArgumentException
                End Try
                entries.Remove(entry.Id)
            Next
        End Using

        Return SignedOutAnswer(requestId, ViewerCommandTable.AccountSignedOut, matches.Count, allTold)
    End Function

    ''' <summary>Best-effort server revoke on a currently live session for <paramref name="entry"/>.</summary>
    Friend Async Function RevokeLiveSessionAsync(entry As ExchangeEntry, ct As CancellationToken) As Task(Of Boolean)
        If entry Is Nothing Then Return False
        Dim hub As ExchangeEntryHub = ExchangeViewerHub.Current()
        If hub Is Nothing Then Return False
        Dim session As ExchangeEntrySession = hub.TryGetSession(entry.Id)
        If session Is Nothing Then Return False
        Dim live As ExchangeControlSession = session.LiveControlSession()
        If live Is Nothing Then Return False
        Return Await live.RevokeAsync(entry.DeviceId, ct).ConfigureAwait(False)
    End Function

    ''' <summary>Runs <c>exchange devices</c>: pure read of known devices across live viewer sessions, with additive
    ''' <c>linked</c> and optional <c>circleEpoch</c>. Never emits keys, tokens, secrets, server, or login.</summary>
    Friend Function Devices(requestId As String, Optional offered As Boolean? = Nothing) As AppCommandResponse
        Dim isOffered As Boolean = If(offered.HasValue, offered.Value, ExchangeFeatures.IsEnabled())
        If Not isOffered Then Return NotOffered(requestId)
        Dim store As ExchangeEntryStore = ExchangeEntryStore.CreateDefault()
        Dim entries As List(Of ExchangeEntry) = store.Load()
        If entries.Count = 0 Then
            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, Localization.T("Не подключено к серверу обмена."))
        End If
        Dim hub As ExchangeEntryHub = ExchangeViewerHub.Current()
        Dim anyOnline As Boolean = False
        Dim items As AppJsonValue = AppCommandsProtocol.JsonArr()
        Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
        For Each entry As ExchangeEntry In entries
            If entry Is Nothing Then Continue For
            Dim entrySession As ExchangeEntrySession = If(hub Is Nothing, Nothing, hub.TryGetSession(entry.Id))
            Dim live As ExchangeControlSession = If(entrySession Is Nothing, Nothing, entrySession.LiveControlSession())
            If live Is Nothing OrElse live.State <> ExchangeAgentState.Online Then Continue For
            Dim snap As ExchangeDirectorySnapshot = live.Model.Snapshot()
            If snap Is Nothing Then Continue For
            anyOnline = True
            Dim circleState As ExchangeCircleState = Nothing
            Dim scopeBytes As Byte() = Nothing
            Dim circleStore As IExchangeCircleStore = store.CircleStoreFor(entry.Id)
            If circleStore IsNot Nothing AndAlso circleStore.Exists() Then
                If circleStore.TryLoad(circleState) AndAlso circleState IsNot Nothing Then
                    live.TryBuildCurrentCircleScope(scopeBytes)
                End If
            End If
            Using circleState
                Dim trust As IExchangeSealedTrustStore = store.TrustStoreFor(entry.Id)
                For Each r As ExchangeDeviceRecord In snap.Devices
                    If r Is Nothing OrElse Not seen.Add(r.DeviceId) Then Continue For
                    Dim isSelf As Boolean = String.Equals(r.DeviceId, entry.DeviceId, StringComparison.Ordinal)
                    Dim linked As Boolean = False
                    If circleState IsNot Nothing AndAlso scopeBytes IsNot Nothing AndAlso scopeBytes.Length > 0 Then
                        If isSelf Then
                            linked = True
                        ElseIf Not circleState.RemovedDeviceIds.Contains(r.DeviceId) Then
                            Dim keyChanged As Boolean = False
                            If trust IsNot Nothing Then
                                Dim kept As String = trust.TryGet(entry.DeviceId, r.DeviceId)
                                If kept.Length > 0 AndAlso r.E2eKem.Length > 0 AndAlso Not String.Equals(kept, r.E2eKem, StringComparison.Ordinal) Then
                                    keyChanged = True
                                End If
                            End If
                            linked = ExchangeCircleCrypto.VerifyMember(circleState, scopeBytes, r.DeviceId, r.E2eKem, r.Capabilities, keyChanged, r.Circle) = ExchangeCircleMemberStatus.Verified
                        End If
                    End If
                    Dim row As AppJsonValue = AppCommandsProtocol.JsonObj()
                    row.Add("deviceId", AppJsonValue.Text(If(r.DeviceId, String.Empty)))
                    row.Add("name", AppJsonValue.Text(If(String.IsNullOrEmpty(r.DeviceName), If(r.Product, String.Empty), r.DeviceName)))
                    row.Add("product", AppJsonValue.Text(If(r.Product, String.Empty)))
                    row.Add("online", AppJsonValue.Flag(r.IsOnline))
                    row.Add("lastSeen", If(String.IsNullOrEmpty(r.LastSeen), AppJsonValue.Null, AppJsonValue.Text(r.LastSeen)))
                    row.Add("thisDevice", AppJsonValue.Flag(isSelf))
                    row.Add("linked", AppJsonValue.Flag(linked))
                    If linked AndAlso circleState IsNot Nothing Then
                        row.Add("circleEpoch", AppJsonValue.Number(Math.Min(CLng(Integer.MaxValue), CLng(circleState.Epoch))))
                    End If
                    items.Add(row)
                Next
            End Using
        Next
        Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
        data.Add("state", AppJsonValue.Text(If(anyOnline, "online", "stopped")))
        data.Add("streamOnline", AppJsonValue.Flag(anyOnline))
        data.Add("devices", items)
        If Not anyOnline Then
            Dim offlineResp As AppCommandResponse = AppCommandsProtocol.ReasonResponse(
                requestId, AppCommandReason.Network, AppCommandsText.ForReason(AppCommandReason.Network))
            offlineResp.Data = data
            Return offlineResp
        End If
        Return AppCommandsProtocol.DoneResponse(requestId, FormatDevicesMessage(items.Items.Count, data), data)
    End Function

    Friend NotInheritable Class ViewerLinkInviteHandle
        Implements IDisposable

        Friend ReadOnly LinkValue As ExchangeLinkStringValue
        Friend ReadOnly LinkId As String
        Friend ReadOnly ExpiresAtUnix As Long
        Private ReadOnly _owner As IDisposable

        Friend Sub New(linkValue As ExchangeLinkStringValue, linkId As String, expiresAtUnix As Long, owner As IDisposable)
            Me.LinkValue = linkValue
            Me.LinkId = linkId
            Me.ExpiresAtUnix = expiresAtUnix
            Me._owner = owner
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            If _owner IsNot Nothing Then _owner.Dispose()
        End Sub
    End Class

    ''' <summary>Runs <c>exchange device-remove</c> on the viewer: revokes another device and rotates the circle secret when in a circle.</summary>
    Friend Async Function DeviceRemoveAsync(parsed As AppParsedCommand, requestId As String,
                                              Optional offered As Boolean? = Nothing,
                                              Optional removeCircleMember As Func(Of String, String, CancellationToken, Task(Of ExchangeKitCircleRotationResult)) = Nothing) As Task(Of AppCommandResponse)
        Dim refusal As AppCommandRefusal = Nothing
        If Not ValidateArguments(parsed, refusal) Then Return Refuse(requestId, refusal)
        Dim isOffered As Boolean = If(offered.HasValue, offered.Value, ExchangeFeatures.IsEnabled())
        If Not isOffered Then Return NotOffered(requestId)
        Dim store As ExchangeEntryStore = ExchangeEntryStore.CreateDefault()
        Dim entries As List(Of ExchangeEntry) = store.Load()
        If entries.Count = 0 Then
            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, Localization.T("Не подключено к серверу обмена."))
        End If
        Dim hub As ExchangeEntryHub = ExchangeViewerHub.Current()
        If hub Is Nothing Then
            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Network, AppCommandsText.ForReason(AppCommandReason.Network))
        End If
        Dim query As String = If(parsed.Value("device"), String.Empty).Trim()
        Dim matchedEntry As ExchangeEntry = Nothing
        Dim matchedRecord As ExchangeDeviceRecord = Nothing
        Dim matchedSession As ExchangeControlSession = Nothing
        Dim sawThisDevice As Boolean = False
        Dim nameMatchCount As Integer = 0
        Dim ambiguousCandidates As New List(Of ExchangeDeviceRecord)()
        Dim anyOnline As Boolean = False
        For Each entry As ExchangeEntry In entries
            If entry Is Nothing Then Continue For
            Dim es As ExchangeEntrySession = hub.TryGetSession(entry.Id)
            Dim live As ExchangeControlSession = If(es Is Nothing, Nothing, es.LiveControlSession())
            If live Is Nothing OrElse live.State <> ExchangeAgentState.Online Then Continue For
            Dim snap As ExchangeDirectorySnapshot = live.Model.Snapshot()
            If snap Is Nothing Then Continue For
            anyOnline = True
            If String.Equals(entry.DeviceId, query, StringComparison.Ordinal) Then
                sawThisDevice = True
                Continue For
            End If
            For Each d As ExchangeDeviceRecord In snap.Devices
                If d Is Nothing Then Continue For
                If String.Equals(d.DeviceId, query, StringComparison.Ordinal) Then
                    If String.Equals(d.DeviceId, entry.DeviceId, StringComparison.Ordinal) Then
                        sawThisDevice = True
                    Else
                        matchedEntry = entry
                        matchedRecord = d
                        matchedSession = live
                    End If
                    Exit For
                End If
            Next
            If matchedRecord IsNot Nothing Then Exit For
            For Each d As ExchangeDeviceRecord In snap.Devices
                If d Is Nothing Then Continue For
                Dim disp As String = If(String.IsNullOrEmpty(d.DeviceName), If(d.Product, String.Empty), d.DeviceName)
                If String.Equals(disp, query, StringComparison.OrdinalIgnoreCase) OrElse
                   (Not String.IsNullOrEmpty(d.DeviceName) AndAlso String.Equals(d.DeviceName, query, StringComparison.OrdinalIgnoreCase)) Then
                    nameMatchCount += 1
                    ambiguousCandidates.Add(d)
                    If String.Equals(d.DeviceId, entry.DeviceId, StringComparison.Ordinal) Then
                        sawThisDevice = True
                    Else
                        matchedEntry = entry
                        matchedRecord = d
                        matchedSession = live
                    End If
                End If
            Next
        Next
        If Not anyOnline Then
            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Network, AppCommandsText.ForReason(AppCommandReason.Network))
        End If
        If sawThisDevice AndAlso matchedRecord Is Nothing Then
            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument,
                Localization.T("Это устройство нельзя удалить этой командой. Используйте exchange sign-out."))
        End If
        If nameMatchCount > 1 Then
            Dim ambiguousText As String = Localization.TF("Найдено несколько устройств с именем «{0}». Укажите идентификатор устройства.", Localization.LtrValue(query))
            Dim listText As String = FormatDeviceCandidates(ambiguousCandidates)
            If listText.Length > 0 Then ambiguousText &= " " & listText
            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument, ambiguousText)
        End If
        If matchedRecord Is Nothing OrElse matchedEntry Is Nothing OrElse matchedSession Is Nothing Then
            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing,
                Localization.TF("Устройство «{0}» не найдено в учётной записи обмена.", Localization.LtrValue(query)))
        End If

        Using bound As New CancellationTokenSource(NetworkBoundMs)
            Try
                Dim displayName As String = If(String.IsNullOrEmpty(matchedRecord.DeviceName), If(matchedRecord.Product, String.Empty), matchedRecord.DeviceName)
                Dim circleRotated As Boolean = False
                Dim newEpoch As UInteger = 0UI
                Dim circleStore As IExchangeCircleStore = store.CircleStoreFor(matchedEntry.Id)
                If circleStore IsNot Nothing AndAlso circleStore.Exists() AndAlso matchedSession.OffersCircle() Then
                    If removeCircleMember Is Nothing Then
                        Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Network, AppCommandsText.ForReason(AppCommandReason.Network))
                    End If
                    Dim res As ExchangeKitCircleRotationResult = Await removeCircleMember(
                        matchedEntry.Id, matchedRecord.DeviceId, bound.Token).ConfigureAwait(False)
                    If res.Outcome <> ExchangeKitCircleOutcome.Ok Then
                        Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Network, AppCommandsText.ForReason(AppCommandReason.Network))
                    End If
                    circleRotated = res.Rotated
                    newEpoch = res.NewEpoch
                Else
                    Dim revoked As Boolean = Await matchedSession.RevokeAsync(matchedRecord.DeviceId, bound.Token).ConfigureAwait(False)
                    If Not revoked Then
                        Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Network, AppCommandsText.ForReason(AppCommandReason.Network))
                    End If
                End If
                Dim data As AppJsonValue = OutcomeData(ViewerCommandTable.AccountDeviceRemoved)
                data.Add("deviceId", AppJsonValue.Text(matchedRecord.DeviceId))
                data.Add("name", AppJsonValue.Text(displayName))
                data.Add("circleRotated", AppJsonValue.Flag(circleRotated))
                If circleRotated Then
                    data.Add("circleEpoch", AppJsonValue.Number(Math.Min(CLng(Integer.MaxValue), CLng(newEpoch))))
                End If
                Return AppCommandsProtocol.DoneResponse(requestId, Localization.TF("Устройство «{0}» удалено из учётной записи обмена.", Localization.LtrValue(displayName)), data)
            Catch ex As OperationCanceledException
                Return TimedOut(requestId)
            End Try
        End Using
    End Function

    ''' <summary>Runs <c>exchange link --out</c> or <c>exchange link --from</c> on the viewer (REMOTE-CONTROL 0.29 rule 36, P24).</summary>
    Friend Async Function LinkAsync(parsed As AppParsedCommand, workingDir As String, requestId As String,
                                    Optional modeStore As ExchangeRegistryAccessModeStore = Nothing,
                                    Optional offered As Boolean? = Nothing,
                                    Optional createLinkInvite As Func(Of String, CancellationToken, Task(Of ViewerLinkInviteHandle)) = Nothing,
                                    Optional joinByLinkInput As Func(Of ExchangeKitCircleLinkInput, Func(Of String, String, Boolean), CancellationToken, Task(Of ExchangeKitCircleJoinResult)) = Nothing,
                                    Optional joinByLinkInputWithName As Func(Of ExchangeKitCircleLinkInput, String, Func(Of String, String, Boolean), CancellationToken, Task(Of ExchangeKitCircleJoinResult)) = Nothing) As Task(Of AppCommandResponse)
        Dim refusal As AppCommandRefusal = Nothing
        If Not ValidateArguments(parsed, refusal) Then Return Refuse(requestId, refusal)
        Dim isOffered As Boolean = If(offered.HasValue, offered.Value, ExchangeFeatures.IsEnabled())
        If Not isOffered Then Return NotOffered(requestId)

        If parsed.Has("out") Then
            Dim target As String = FullPath(parsed.Value("out"), workingDir)
            If target.Length = 0 OrElse Directory.Exists(target) Then Return Refuse(requestId, Bad("--out"))
            Dim folder As String = Path.GetDirectoryName(target)
            If String.IsNullOrEmpty(folder) OrElse Not Directory.Exists(folder) Then
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, AppCommandsText.ForReason(AppCommandReason.TargetMissing))
            End If
            Dim overwrite As Boolean = parsed.Flag("overwrite")
            If Not overwrite AndAlso File.Exists(target) Then
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Exists, AppCommandsText.ForReason(AppCommandReason.Exists))
            End If
            If createLinkInvite Is Nothing Then
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Network, AppCommandsText.ForReason(AppCommandReason.Network))
            End If
            Using bound As New CancellationTokenSource(NetworkBoundMs)
                Try
                    Using invite As ViewerLinkInviteHandle = Await createLinkInvite(String.Empty, bound.Token).ConfigureAwait(False)
                        Dim writeRefusal As ExchangeLinkStringResult = Nothing
                        If Not ExchangeLinkString.TryWriteFileStrict(target, invite.LinkValue, overwrite, writeRefusal) Then
                            If writeRefusal IsNot Nothing AndAlso writeRefusal.Reason = ExchangeLinkStringReason.ParentMissing Then
                                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, AppCommandsText.ForReason(AppCommandReason.TargetMissing))
                            End If
                            If writeRefusal IsNot Nothing AndAlso writeRefusal.Reason = ExchangeLinkStringReason.FileExists Then
                                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Exists, AppCommandsText.ForReason(AppCommandReason.Exists))
                            End If
                            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.IoError, AppCommandsText.ForReason(AppCommandReason.[Error]))
                        End If
                        Dim linkHash As String = ExchangeCircleCrypto.LogTag(invite.LinkId)
                        AppFileLogger.WriteLine("App command: exchange link created (" & linkHash & ")")
                        Dim data As AppJsonValue = OutcomeData(ViewerCommandTable.AccountLinkWritten)
                        data.Add("expiresAt", AppJsonValue.Text(DateTimeOffset.FromUnixTimeSeconds(invite.ExpiresAtUnix).ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", Globalization.CultureInfo.InvariantCulture)))
                        data.Add("linkIdHash", AppJsonValue.Text(linkHash))
                        Return AppCommandsProtocol.DoneResponse(requestId, Localization.T("Одноразовая ссылка для связывания записана в файл."), data)
                    End Using
                Catch ex As OperationCanceledException
                    Return TimedOut(requestId)
                Catch ex As ExchangeCircleNotDeclaredException
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error], ExchangeCircleNotDeclaredException.UserText())
                Catch ex As InvalidOperationException
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Network, AppCommandsText.ForReason(AppCommandReason.Network))
                End Try
            End Using
        End If

        ' --from <file>
        Dim sourcePath As String = FullPath(parsed.Value("from"), workingDir)
        If sourcePath.Length = 0 OrElse Not File.Exists(sourcePath) Then
            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, AppCommandsText.ForReason(AppCommandReason.TargetMissing))
        End If
        Dim readResult As ExchangeLinkStringResult = ExchangeLinkString.TryReadFile(sourcePath)
        If Not readResult.Succeeded OrElse readResult.Value Is Nothing Then
            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument, AppCommandsText.ForRefusal(Bad("--from")))
        End If
        Using linkVal As ExchangeLinkStringValue = readResult.Value
            Dim linkHash As String = ExchangeCircleCrypto.LogTag(linkVal.LinkId)
            If ExchangeCircleLinkJoiner.IsLinkExpired(linkVal, DateTimeOffset.UtcNow.ToUnixTimeSeconds()) Then
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument, Localization.T("Срок действия ссылки для связывания истёк."))
            End If
            Dim fmtRefusal As ExchangeLinkStringResult = Nothing
            Dim formatted As String = ExchangeLinkString.Format(linkVal, fmtRefusal)
            If formatted Is Nothing Then
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument, AppCommandsText.ForRefusal(Bad("--from")))
            End If
            Using kitInput As ExchangeKitCircleLinkInput = ExchangeKitCircleLinkInput.FromText(formatted)
                formatted = Nothing
                linkVal.Wipe()
                If Not kitInput.IsUsable Then
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument, AppCommandsText.ForRefusal(Bad("--from")))
                End If
                Dim seenUntrustedFp As String = String.Empty
                Dim expectedFp As String = If(kitInput.LinkValue Is Nothing, String.Empty, kitInput.LinkValue.Fingerprint)
                Dim confirmTrust As Func(Of String, String, Boolean) =
                    Function(hostPort As String, fp As String) As Boolean
                        seenUntrustedFp = If(fp, String.Empty)
                        If Not String.IsNullOrEmpty(expectedFp) Then
                            Return String.Equals(expectedFp, fp, StringComparison.Ordinal)
                        End If
                        Return False
                    End Function
                If joinByLinkInputWithName Is Nothing AndAlso joinByLinkInput Is Nothing Then
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Network, AppCommandsText.ForReason(AppCommandReason.Network))
                End If
                Dim deviceName As String = If(parsed.Value("device-name"), String.Empty).Trim()
                Using bound As New CancellationTokenSource(NetworkBoundMs)
                    Try
                        Dim joined As ExchangeKitCircleJoinResult = If(joinByLinkInputWithName IsNot Nothing,
                            Await joinByLinkInputWithName(kitInput, deviceName, confirmTrust, bound.Token).ConfigureAwait(False),
                            Await joinByLinkInput(kitInput, confirmTrust, bound.Token).ConfigureAwait(False))
                        If joined.Outcome = ExchangeKitCircleOutcome.Expired Then
                            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument, Localization.T("Срок действия ссылки для связывания истёк."))
                        End If
                        If joined.Outcome = ExchangeKitCircleOutcome.EnrollmentFailed AndAlso
                           (String.Equals(joined.RefusalReason, "TrustDeclined", StringComparison.Ordinal) OrElse
                            String.Equals(joined.RefusalReason, "PinMismatch", StringComparison.Ordinal)) Then
                            Dim untrustedResp As AppCommandResponse = AppCommandsProtocol.ReasonResponse(
                                requestId, AppCommandReason.UntrustedCert, AppCommandsText.ForReason(AppCommandReason.UntrustedCert))
                            untrustedResp.Data = OutcomeData(ViewerCommandTable.AccountUntrusted, seenUntrustedFp)
                            Return untrustedResp
                        End If
                        If joined.Outcome <> ExchangeKitCircleOutcome.Ok Then
                            If bound.IsCancellationRequested OrElse joined.Outcome = ExchangeKitCircleOutcome.TimedOut Then Return TimedOut(requestId)
                            If joined.Outcome = ExchangeKitCircleOutcome.Offline OrElse joined.Outcome = ExchangeKitCircleOutcome.NotOffered Then
                                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Network, AppCommandsText.ForReason(AppCommandReason.Network))
                            End If
                            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error], AppCommandsText.ForReason(AppCommandReason.[Error]))
                        End If
                        Dim targetStore As ExchangeRegistryAccessModeStore = If(modeStore, ExchangeAccessModes.Viewer)
                        targetStore.SetLocally(RemoteControlAccessMode.Personal)
                        AppFileLogger.WriteLine("App command: exchange link joined (" & linkHash & ")")
                        Dim data As AppJsonValue = OutcomeData(ViewerCommandTable.AccountLinked)
                        data.Add("mode", AppJsonValue.Text(ViewerCommandTable.ModePersonal))
                        data.Add("circleEpoch", AppJsonValue.Number(Math.Min(CLng(Integer.MaxValue), CLng(joined.Epoch))))
                        data.Add("linkIdHash", AppJsonValue.Text(linkHash))
                        Return AppCommandsProtocol.DoneResponse(requestId, Localization.T("Устройство связано и переведено в личный режим."), data)
                    Catch ex As OperationCanceledException
                        Return TimedOut(requestId)
                    End Try
                End Using
            End Using
        End Using
    End Function

    ''' <summary>Runs <c>exchange mode personal|strict</c> locally on the viewer (REMOTE-CONTROL 0.29 rule 36, P24).</summary>
    Friend Function SetMode(parsed As AppParsedCommand, requestId As String,
                            Optional modeStore As ExchangeRegistryAccessModeStore = Nothing) As AppCommandResponse
        Dim refusal As AppCommandRefusal = Nothing
        If Not ValidateArguments(parsed, refusal) Then Return Refuse(requestId, refusal)
        Dim modeToken As String = parsed.Values(0)
        Dim wanted As RemoteControlAccessMode = If(String.Equals(modeToken, ViewerCommandTable.ModePersonal, StringComparison.Ordinal),
                                                   RemoteControlAccessMode.Personal, RemoteControlAccessMode.Strict)
        Dim store As ExchangeRegistryAccessModeStore = If(modeStore, ExchangeAccessModes.Viewer)
        Dim changed As Boolean = (store.Mode <> wanted)
        If changed Then
            If Not store.SetLocally(wanted) Then
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error], ExternalControlWords.Text(ExternalControlKeys.SaveFailed))
            End If
        End If
        Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
        data.Add("mode", AppJsonValue.Text(RemoteControlAccessModes.Token(wanted)))
        data.Add("changed", AppJsonValue.Flag(changed))
        Dim modeWord As String = ExternalControlWords.Text(If(wanted = RemoteControlAccessMode.Personal, ExternalControlKeys.AccessModePersonal, ExternalControlKeys.AccessModeStrict))
        Dim message As String = If(changed,
            Localization.TF("Командой изменён режим доступа: {0}. Изменить можно в настройках, страница «{1}».",
                            modeWord, ExternalControlWords.Text(ExternalControlKeys.MyDevices)),
            Localization.T("Команда выполнена."))
        Return AppCommandsProtocol.DoneResponse(requestId, message, data)
    End Function

    ''' <summary>True when a viewer exchange account/link/mode command changed stored state.</summary>
    Friend Function Changed(response As AppCommandResponse) As Boolean
        If response Is Nothing OrElse response.ExitCode <> AppExitCode.Done OrElse response.Data Is Nothing Then Return False
        Dim outcome As String = AppCommandsProtocol.GetString(response.Data, "outcome")
        Return String.Equals(outcome, ViewerCommandTable.AccountSignedIn, StringComparison.Ordinal) OrElse
               String.Equals(outcome, ViewerCommandTable.AccountRegistered, StringComparison.Ordinal) OrElse
               String.Equals(outcome, ViewerCommandTable.AccountSignedOut, StringComparison.Ordinal) OrElse
               String.Equals(outcome, ViewerCommandTable.AccountDeviceRemoved, StringComparison.Ordinal) OrElse
               String.Equals(outcome, ViewerCommandTable.AccountLinked, StringComparison.Ordinal) OrElse
               (Not String.IsNullOrEmpty(AppCommandsProtocol.GetString(response.Data, "mode")) AndAlso AppCommandsProtocol.GetBool(response.Data, "changed", False))
    End Function

    Private Function BuildPinnedConnectionString(endpoint As String, fingerprint As String, name As String, invitation As String) As String
        Dim built As ExchangeConnectionStringResult = ExchangeConnectionString.Build(endpoint, fingerprint, If(name, String.Empty), String.Empty, If(invitation, String.Empty))
        If Not built.Succeeded Then
            built = ExchangeConnectionString.Build(endpoint, fingerprint, String.Empty, String.Empty, If(invitation, String.Empty))
        End If
        If Not built.Succeeded Then Return Nothing
        Dim refusal As ExchangeConnectionStringResult = Nothing
        Return ExchangeConnectionString.Format(built.Value, refusal)
    End Function

    Private Function ReasonOfEnroll(outcome As ExchangeConsumerEnrollOutcome) As String
        Select Case outcome
            Case ExchangeConsumerEnrollOutcome.Network, ExchangeConsumerEnrollOutcome.TimedOut,
                 ExchangeConsumerEnrollOutcome.Unanswered, ExchangeConsumerEnrollOutcome.TlsFailed
                Return AppCommandReason.Network
            Case ExchangeConsumerEnrollOutcome.BadInput
                Return AppCommandReason.BadArgument
            Case Else
                Return AppCommandReason.[Error]
        End Select
    End Function

    Private Function OutcomeData(outcome As String, Optional fingerprint As String = Nothing) As AppJsonValue
        Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
        data.Add("outcome", AppJsonValue.Text(outcome))
        If Not String.IsNullOrEmpty(fingerprint) Then data.Add("fingerprint", AppJsonValue.Text(fingerprint))
        Return data
    End Function

    Private Function SignedInAnswer(requestId As String, outcome As String) As AppCommandResponse
        Return AppCommandsProtocol.DoneResponse(requestId, Localization.T("Вход выполнен"), OutcomeData(outcome))
    End Function

    Private Function SignedOutAnswer(requestId As String, outcome As String, removedCount As Integer, serverTold As Boolean) As AppCommandResponse
        Dim data As AppJsonValue = OutcomeData(outcome)
        data.Add("removedCount", AppJsonValue.Number(CLng(removedCount)))
        data.Add("serverTold", AppJsonValue.Flag(serverTold))
        Return AppCommandsProtocol.DoneResponse(requestId, Localization.T("Не подключено к серверу обмена."), data)
    End Function

    Private Function NotOffered(requestId As String) As AppCommandResponse
        Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.NotRunning,
            Localization.T("Компонент недоступен. Проверьте установку приложения."))
    End Function

    Private Function TimedOut(requestId As String) As AppCommandResponse
        Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Timeout, AppCommandsText.ForReason(AppCommandReason.Timeout))
    End Function

    Private Function Refuse(requestId As String, refusal As AppCommandRefusal) As AppCommandResponse
        Return AppCommandsProtocol.ReasonResponse(requestId, refusal.Reason, AppCommandsText.ForRefusal(refusal))
    End Function

    Private Function Bad(token As String) As AppCommandRefusal
        Return AppCommandRefusal.ForHost(AppCommandReason.BadArgument, AppCommandsProtocol.DetailBadValue, token, Nothing, AppExitCode.Usage)
    End Function

    Private Function Missing(token As String) As AppCommandRefusal
        Return AppCommandRefusal.ForHost(AppCommandReason.BadArgument, AppCommandsProtocol.DetailMissingArgument, token, Nothing, AppExitCode.Usage)
    End Function

    ''' <summary>Combines a device name with its item CX program display name without hiding the program when the name contains parentheses (DEVICE-EXCHANGE item JA, DN-3).</summary>
    Friend Function FormatDeviceWithProgram(name As String, product As String) As String
        Dim cleanName As String = If(name, String.Empty).Trim()
        Dim cleanProduct As String = If(product, String.Empty).Trim()
        Dim programLabel As String = ExternalControlWords.ProgramDisplayName(cleanProduct)
        If programLabel.Length = 0 Then Return cleanName
        If cleanName.Length = 0 OrElse String.Equals(cleanName, cleanProduct, StringComparison.Ordinal) Then Return programLabel
        Return ExternalControlModel.DeviceWithProgram(cleanName, programLabel)
    End Function

    ''' <summary>Formats one device record with its program display name and device id for human-readable listings (DN-3).</summary>
    Friend Function FormatDeviceLabel(d As ExchangeDeviceRecord) As String
        If d Is Nothing Then Return String.Empty
        Dim display As String = FormatDeviceWithProgram(If(d.DeviceName, String.Empty), If(d.Product, String.Empty))
        If display.Length = 0 Then Return If(d.DeviceId, String.Empty)
        If String.IsNullOrEmpty(d.DeviceId) Then Return display
        Return display & " (" & d.DeviceId & ")"
    End Function

    ''' <summary>Formats ambiguous-device candidates with program identity and device id (DN-3).</summary>
    Friend Function FormatDeviceCandidates(candidates As IEnumerable(Of ExchangeDeviceRecord)) As String
        If candidates Is Nothing Then Return String.Empty
        Dim parts As New List(Of String)()
        For Each d As ExchangeDeviceRecord In candidates
            Dim label As String = FormatDeviceLabel(d)
            If label.Length > 0 Then parts.Add(label)
        Next
        Return String.Join(", ", parts)
    End Function

    ''' <summary>Formats the human-readable <c>exchange devices</c> text with program identity beside each device name (DN-3).</summary>
    Friend Function FormatDevicesMessage(count As Integer, data As AppJsonValue) As String
        Dim header As String = Localization.TF("Устройств в учётной записи: {0}.", count)
        If data Is Nothing Then Return header
        Dim rows As AppJsonValue = AppCommandsProtocol.GetArray(data, "devices")
        If rows Is Nothing OrElse rows.Items.Count = 0 Then Return header
        Dim lines As New List(Of String)(rows.Items.Count + 1) From {header}
        For Each row As AppJsonValue In rows.Items
            If row Is Nothing OrElse row.Kind <> AppJsonKind.Object Then Continue For
            Dim display As String = FormatDeviceWithProgram(AppCommandsProtocol.GetString(row, "name"), AppCommandsProtocol.GetString(row, "product"))
            Dim deviceId As String = If(AppCommandsProtocol.GetString(row, "deviceId"), String.Empty)
            If display.Length = 0 Then
                display = deviceId
            ElseIf deviceId.Length > 0 Then
                display &= " (" & deviceId & ")"
            End If
            If display.Length > 0 Then lines.Add(display)
        Next
        Return String.Join(Environment.NewLine, lines)
    End Function

    Private Function FullPath(raw As String, workingDir As String) As String
        If String.IsNullOrWhiteSpace(raw) Then Return String.Empty
        Try
            If Path.IsPathFullyQualified(raw) OrElse Not Path.IsPathFullyQualified(If(workingDir, String.Empty)) Then Return raw
            Return Path.GetFullPath(raw, workingDir)
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException OrElse TypeOf ex Is PathTooLongException
            Return String.Empty
        End Try
    End Function

End Module

''' <summary>No link was made: the server does not yet list this device as one that can be linked, so every device using the link would be
''' refused. The message is the sentence a person reads.</summary>
Friend NotInheritable Class ExchangeCircleNotDeclaredException
    Inherits InvalidOperationException

    Friend Sub New()
        MyBase.New(UserText())
    End Sub

    Friend Shared Function UserText() As String
        Return Localization.T("Сервер ещё не знает, что это устройство можно связать. Подождите минуту или перезапустите программу и создайте ссылку снова.")
    End Function
End Class
#End If
