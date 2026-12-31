Option Strict On
Option Explicit On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.IO
Imports System.Net
Imports System.Security
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion.AppCommands
Imports Sza.AppCommandsKit

''' <summary>
''' The exchange account verbs of the Share Manager's command line (tickets FMSWIN-0746, FMSWIN-0753, APP-COMMANDS rules 1, 5, 13, 14):
''' <c>exchange sign-in</c> (a registration when the connection string carries an invitation), <c>exchange sign-out</c>,
''' <c>exchange devices</c>, <c>exchange device-remove</c>, <c>exchange password-change</c>, <c>exchange account-delete</c>,
''' <c>exchange pairing-code</c>, <c>exchange link</c>, and <c>exchange mode</c>.
'''
''' The work is the account page's and sign-in window's own: <see cref="AccountSignInFlow"/> and <see cref="ExchangeDeviceAgent"/>,
''' so the password never leaves before the server's certificate is vouched for and no secret is ever written to a log line,
''' answer or event. Where the window asks the person, the verb asks its caller and refuses without the answer (rule 4):
''' the server's fingerprint in <c>--fingerprint</c>, leaving another account in <c>--replace</c>, destructive actions in <c>--yes</c>.
'''
''' All account verbs run locally in the manager alone and are never remote (REMOTE-CONTROL rule 7).
''' </summary>
Friend Module ShareManagerAccountCli

    Friend Const SignInVerb As String = "exchange sign-in"
    Friend Const SignOutVerb As String = "exchange sign-out"
    Friend Const DevicesVerb As String = "exchange devices"
    Friend Const DeviceRemoveVerb As String = "exchange device-remove"
    Friend Const PasswordChangeVerb As String = "exchange password-change"
    Friend Const AccountDeleteVerb As String = "exchange account-delete"
    Friend Const PairingCodeVerb As String = "exchange pairing-code"
    Friend Const LinkVerb As String = "exchange link"
    Friend Const ModeVerb As String = "exchange mode"

    ''' <summary>Verbs blocked inside a <c>device exec</c> shell (REMOTE-CONTROL 0.29 rule 36, P11).</summary>
    Friend Function IsBlockedInRemoteShell(verbName As String) As Boolean
        Return String.Equals(verbName, LinkVerb, StringComparison.Ordinal) OrElse
               String.Equals(verbName, DeviceRemoveVerb, StringComparison.Ordinal) OrElse
               String.Equals(verbName, ModeVerb, StringComparison.Ordinal)
    End Function

    ''' <summary>How long the network part may take: shorter than the verb's own bound, so the answer is the program's.</summary>
    Private Const NetworkBoundMs As Integer = 25000
    Private Const ConnectingPollMs As Integer = 50
    Private Const DefaultConnectingWaitMs As Integer = 5000

    Friend Enum DeviceLookupResult
        Matched = 0
        NotFound = 1
        ThisDevice = 2
        Ambiguous = 3
    End Enum

    ''' <summary>What both sides check before anything is started or sent. <paramref name="refusal"/> names the option.
    ''' <paramref name="fromRemoteShell"/> refuses P11 verbs inside a shell opened by <c>device exec</c>.</summary>
    Friend Function ValidateArguments(parsed As AppParsedCommand, ByRef refusal As AppCommandRefusal,
                                      Optional fromRemoteShell As Boolean = False) As Boolean
        refusal = Nothing
        If parsed Is Nothing OrElse parsed.Command Is Nothing Then Return True
        If fromRemoteShell AndAlso IsBlockedInRemoteShell(parsed.Command.Name) Then
            refusal = AppCommandRefusal.ForHost(AppCommandReason.UnknownVerb, AppCommandsProtocol.DetailUnknownVerb, parsed.Command.Name, Nothing, AppExitCode.Usage)
            Return False
        End If
        Select Case parsed.Command.Name
            Case SignInVerb
                If parsed.Has("server") Then
                    Dim address As ExchangeServerAddress = Nothing
                    If Not ExchangeServerAddress.TryParse(If(parsed.Value("server"), "").Trim(), address) Then refusal = Bad("--server")
                    If refusal Is Nothing AndAlso Not parsed.Has("login") Then refusal = Missing("--login")
                End If
                If refusal Is Nothing AndAlso parsed.Has("login") AndAlso If(parsed.Value("login"), "").Trim().Length = 0 Then refusal = Bad("--login")
                If refusal Is Nothing AndAlso parsed.Has("fingerprint") AndAlso
                   Not ExchangeTrust.IsFingerprint(parsed.Value("fingerprint")) Then refusal = Bad("--fingerprint")
                If refusal Is Nothing AndAlso parsed.Has("invitation-word-file") AndAlso
                   (parsed.Flag("code") OrElse String.IsNullOrWhiteSpace(parsed.Value("invitation-word-file"))) Then
                    refusal = Bad("--invitation-word-file")
                End If
            Case SignOutVerb
                If Not parsed.Flag("yes") Then refusal = Missing("--yes")
            Case DevicesVerb
                ' No extra options beyond --json and --result.
            Case DeviceRemoveVerb
                If String.IsNullOrWhiteSpace(parsed.Value("device")) Then
                    refusal = Bad("--device")
                ElseIf Not parsed.Flag("yes") Then
                    refusal = Missing("--yes")
                End If
            Case PasswordChangeVerb
                If String.IsNullOrWhiteSpace(parsed.Value("secret-file")) Then
                    refusal = Bad("--secret-file")
                ElseIf String.IsNullOrWhiteSpace(parsed.Value("new-secret-file")) Then
                    refusal = Bad("--new-secret-file")
                ElseIf Not parsed.Flag("yes") Then
                    refusal = Missing("--yes")
                End If
            Case AccountDeleteVerb
                If String.IsNullOrWhiteSpace(parsed.Value("secret-file")) Then
                    refusal = Bad("--secret-file")
                ElseIf Not parsed.Flag("yes") Then
                    refusal = Missing("--yes")
                End If
            Case PairingCodeVerb
                If String.IsNullOrWhiteSpace(parsed.Value("out")) Then refusal = Bad("--out")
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
                If String.Equals(modeText, ShareManagerCommandTable.ModePersonal, StringComparison.Ordinal) Then
                    If Not parsed.Flag("yes") Then refusal = Missing("--yes")
                ElseIf Not String.Equals(modeText, ShareManagerCommandTable.ModeStrict, StringComparison.Ordinal) Then
                    refusal = Bad("mode")
                End If
        End Select
        Return refusal Is Nothing
    End Function

    ''' <summary>Runs <c>exchange sign-in</c> on the manager's agent. Never throws for a refusal of the server or the network.
    ''' <paramref name="probe"/> replaces the first contact (tests only); <paramref name="readStdin"/> supplies stdin for tests.</summary>
    Friend Async Function SignInAsync(agent As ExchangeDeviceAgent, parsed As AppParsedCommand, workingDir As String,
                                      requestId As String,
                                      Optional probe As Func(Of String, CancellationToken, Task(Of ExchangeCertificateInfo)) = Nothing,
                                      Optional readStdin As Func(Of String) = Nothing) As Task(Of AppCommandResponse)
        Dim refusal As AppCommandRefusal = Nothing
        If Not ValidateArguments(parsed, refusal) Then Return Refuse(requestId, refusal)
        If agent Is Nothing Then Return NotOffered(requestId)

        Dim secretText As String = Nothing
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
        ElseIf Not CommandFiles.TryReadSecret(FullPath(parsed.Value("secret-file"), workingDir), secretText) OrElse secretText.Length = 0 Then
            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, ShareManagerCommandText.BadValue("--secret-file"))
        End If
        Dim useSharedWord As Boolean = parsed.Has("invitation-word-file")
        Dim wordText As String = Nothing
        If useSharedWord Then
            If Not CommandFiles.TryReadSecret(FullPath(parsed.Value("invitation-word-file"), workingDir), wordText) OrElse wordText.Length = 0 Then
                secretText = Nothing
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, ShareManagerCommandText.BadValue("--invitation-word-file"))
            End If
        End If

        Dim flow As New AccountSignInFlow(agent, agent.GetStatus(), probe)
        Try
            Dim input As ExchangeConnectInput = Nothing
            If parsed.Has("connection-file") Then
                Dim line As String = Nothing
                If Not CommandFiles.TryReadSecret(FullPath(parsed.Value("connection-file"), workingDir), line) Then
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, ShareManagerCommandText.BadValue("--connection-file"))
                End If
                input = flow.ReadString(line.Trim())
                If input Is Nothing Then
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument,
                                                     ExchangeJoinText.InputRefusal(ExchangeConnectionStringReason.NotAString, ""))
                End If
                If Not input.IsUsable Then
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument,
                                                     ExchangeJoinText.InputRefusal(input.Reason, input.Looks))
                End If
            End If
            If useSharedWord AndAlso flow.Register Then Return Refuse(requestId, Bad("--invitation-word-file"))
            Dim server As String = flow.ServerFor(parsed.Value("server"), input)
            Dim login As String = flow.LoginFor(parsed.Value("login"), input).Trim()
            If login.Length = 0 Then Return Refuse(requestId, Missing("--login"))

            Dim held As ExchangeDeviceStatus = agent.GetStatus()
            Dim replaces As Boolean = flow.ReplacesHeld(server, login)
            If replaces AndAlso Not parsed.Flag("replace") Then Return Refuse(requestId, Missing("--replace"))
            If Not replaces AndAlso IsSignedIn(held) Then
                Return Answer(requestId, ShareManagerCommandTable.AccountAlready)
            End If
            Dim registers As Boolean = flow.Register OrElse useSharedWord
            If registers Then
                Dim weak As String = PolicyRefusal(secretText)
                If weak IsNot Nothing Then Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument, weak)
            End If

            Using bound As New CancellationTokenSource(NetworkBoundMs)
                Try
                    ' First contact: the certificate, and nothing of the account. The caller vouches for it by naming it.
                    Dim failed As String = Await flow.ProbeAsync(server, bound.Token)
                    If failed IsNot Nothing Then Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Network, failed)
                    Dim untrusted As AppCommandRefusal = TrustRefusal(flow, parsed.Value("fingerprint"))
                    If untrusted IsNot Nothing Then
                        Dim answerUntrusted As AppCommandResponse = AppCommandsProtocol.ReasonResponse(
                            requestId, AppCommandReason.UntrustedCert, ShareManagerCommandText.ForRefusal(untrusted))
                        answerUntrusted.Data = AccountData(ShareManagerCommandTable.AccountUntrusted, flow.Probe.Fingerprint)
                        Return answerUntrusted
                    End If

                    Dim mode As String = If(useSharedWord, AccountSignInFlow.ModeInvitationWord,
                                            If(parsed.Flag("code"), AccountSignInFlow.ModeCode, AccountSignInFlow.ModePassword))
                    Dim wordSecret As SecureString = If(useSharedWord, New NetworkCredential(String.Empty, wordText).SecurePassword, Nothing)
                    wordText = Nothing
                    Dim outcome As AccountSignInFlow.Outcome = Await flow.SignInAsync(
                        server, login, mode, New NetworkCredential(String.Empty, secretText).SecurePassword,
                        If(parsed.Value("device-name"), "").Trim(), False, parsed.Flag("autostart"), replaces, bound.Token, wordSecret)
                    If outcome.Succeeded Then
                        Return Answer(requestId, If(registers, ShareManagerCommandTable.AccountRegistered, ShareManagerCommandTable.AccountSignedIn))
                    End If
                    If bound.IsCancellationRequested Then Return TimedOut(requestId)
                    Return AppCommandsProtocol.ReasonResponse(requestId, ReasonOf(flow.LastDiagnosisMessage),
                        If(String.IsNullOrEmpty(outcome.Refusal), ShareManagerCommandText.Failed(), outcome.Refusal))
                Catch ex As OperationCanceledException
                    Return TimedOut(requestId)
                End Try
            End Using
        Finally
            secretText = Nothing
            wordText = Nothing
            flow.Wipe()
        End Try
    End Function

    ''' <summary>Runs <c>exchange sign-out</c>: the device is revoked on the server and forgets the account. Done at once when none is set up.</summary>
    Friend Async Function SignOutAsync(agent As ExchangeDeviceAgent, parsed As AppParsedCommand, requestId As String) As Task(Of AppCommandResponse)
        Dim refusal As AppCommandRefusal = Nothing
        If Not ValidateArguments(parsed, refusal) Then Return Refuse(requestId, refusal)
        If agent Is Nothing Then Return NotOffered(requestId)
        Dim held As ExchangeDeviceStatus = agent.GetStatus()
        If held Is Nothing OrElse Not held.Configured Then
            Return SignedOut(requestId, ShareManagerCommandTable.AccountNone, True)
        End If
        Using bound As New CancellationTokenSource(NetworkBoundMs)
            Dim told As Boolean = Await agent.LeaveAccountAsync(bound.Token)
            Return SignedOut(requestId, ShareManagerCommandTable.AccountSignedOut, told)
        End Using
    End Function

    ''' <summary>Pure projection of the account's devices as <c>exchange devices</c> returns them. Never reads a key, token, secret, server, or login.</summary>
    Friend Function DevicesData(status As ExchangeDeviceStatus, devices As IEnumerable(Of ExchangeDeviceRecord),
                                Optional circleState As ExchangeCircleState = Nothing,
                                Optional scopeBytes As Byte() = Nothing,
                                Optional trustStore As IExchangeSealedTrustStore = Nothing) As AppJsonValue
        Dim streamOnline As Boolean = status IsNot Nothing AndAlso status.Configured AndAlso status.State = ExchangeAgentState.Online
        Dim items As AppJsonValue = AppJsonValue.NewArray()
        If streamOnline Then
            For Each r As ExchangeDeviceRecord In ExchangeDeviceListModel.Order(status, If(devices, Array.Empty(Of ExchangeDeviceRecord)()))
                If r Is Nothing Then Continue For
                Dim isSelf As Boolean = String.Equals(r.DeviceId, status.DeviceId, StringComparison.Ordinal)
                Dim linked As Boolean = False
                If circleState IsNot Nothing AndAlso scopeBytes IsNot Nothing AndAlso scopeBytes.Length > 0 Then
                    If isSelf Then
                        linked = True
                    ElseIf Not circleState.RemovedDeviceIds.Contains(r.DeviceId) Then
                        Dim keyChanged As Boolean = False
                        If trustStore IsNot Nothing Then
                            Dim kept As String = trustStore.TryGet(status.DeviceId, r.DeviceId)
                            If kept.Length > 0 AndAlso r.E2eKem.Length > 0 AndAlso Not String.Equals(kept, r.E2eKem, StringComparison.Ordinal) Then
                                keyChanged = True
                            End If
                        End If
                        linked = ExchangeCircleCrypto.VerifyMember(circleState, scopeBytes, r.DeviceId, r.E2eKem, r.Capabilities, keyChanged, r.Circle) = ExchangeCircleMemberStatus.Verified
                    End If
                End If
                Dim row As AppJsonValue = AppJsonValue.NewObject()
                row.Add("deviceId", AppJsonValue.Text(If(r.DeviceId, "")))
                row.Add("name", AppJsonValue.Text(DeviceDisplayName(r)))
                row.Add("product", AppJsonValue.Text(If(r.Product, "")))
                row.Add("online", AppJsonValue.Flag(r.IsOnline))
                row.Add("lastSeen", If(String.IsNullOrEmpty(r.LastSeen), AppJsonValue.Null, AppJsonValue.Text(r.LastSeen)))
                row.Add("thisDevice", AppJsonValue.Flag(isSelf))
                row.Add("linked", AppJsonValue.Flag(linked))
                If linked AndAlso circleState IsNot Nothing Then
                    row.Add("circleEpoch", AppJsonValue.Number(CInt(Math.Min(CLng(Integer.MaxValue), CLng(circleState.Epoch)))))
                End If
                items.Add(row)
            Next
        End If
        Dim data As AppJsonValue = AppJsonValue.NewObject()
        Dim configured As Boolean = status IsNot Nothing AndAlso status.Configured
        data.Add("state", AppJsonValue.Text(ShareManagerObserve.ExchangeStateToken(configured, If(status Is Nothing, ExchangeAgentState.NotConfigured, status.State))))
        data.Add("streamOnline", AppJsonValue.Flag(streamOnline))
        data.Add("devices", items)
        Return data
    End Function

    ''' <summary>Runs <c>exchange devices</c>: pure read of what the running manager already knows, with no extra network call.</summary>
    Friend Function Devices(agent As ExchangeDeviceAgent, requestId As String,
                            Optional offered As Boolean = True, Optional configuredOnDisk As Boolean = False) As AppCommandResponse
        If Not offered Then Return NotOffered(requestId)
        If agent Is Nothing Then
            If Not configuredOnDisk Then Return NotSetUp(requestId)
            Dim offlineStatus As New ExchangeDeviceStatus(True, ExchangeAgentState.Stopped, "", Array.Empty(Of String)(), "", "", "", "", ExchangeCertificateKind.None, "")
            Dim offlineResp As AppCommandResponse = AppCommandsProtocol.ReasonResponse(
                requestId, AppCommandReason.Network,
                Localization.T("Нет связи с сервером. Список устройств появится, когда связь восстановится."))
            offlineResp.Data = DevicesData(offlineStatus, Nothing)
            Return offlineResp
        End If
        Dim status As ExchangeDeviceStatus = agent.GetStatus()
        If status Is Nothing OrElse Not status.Configured Then Return NotSetUp(requestId)
        If status.State <> ExchangeAgentState.Online Then
            Dim downResp As AppCommandResponse = AppCommandsProtocol.ReasonResponse(
                requestId, AppCommandReason.Network,
                Localization.T("Нет связи с сервером. Список устройств появится, когда связь восстановится."))
            downResp.Data = DevicesData(status, Nothing)
            Return downResp
        End If
        Dim circleState As ExchangeCircleState = Nothing
        Dim scopeBytes As Byte() = Nothing
        Dim circleStore As IExchangeCircleStore = agent.CircleStore()
        If circleStore IsNot Nothing AndAlso circleStore.Exists() Then
            If circleStore.TryLoad(circleState) AndAlso circleState IsNot Nothing Then
                agent.TryGetCurrentCircleScope(scopeBytes)
            End If
        End If
        Dim data As AppJsonValue
        Using circleState
            data = DevicesData(status, agent.GetFullDirectory().Devices, circleState, scopeBytes, agent.CommandSealedTrust())
        End Using
        Dim rows As AppJsonValue = data.Find("devices")
        Dim count As Integer = If(rows Is Nothing, 0, rows.Items.Count)
        Return AppCommandsProtocol.DoneResponse(requestId, FormatDevicesMessage(count, data), data)
    End Function

    ''' <summary>Finds another device of the account by exact <c>DeviceId</c> (case-sensitive) or unique display name (case-insensitive).
    ''' Naming this device returns <see cref="DeviceLookupResult.ThisDevice"/>; two devices sharing a name return <see cref="DeviceLookupResult.Ambiguous"/>.</summary>
    Friend Function ResolveOtherDevice(devices As IEnumerable(Of ExchangeDeviceRecord), ownDeviceId As String,
                                       query As String, ByRef matched As ExchangeDeviceRecord) As DeviceLookupResult
        Dim candidates As List(Of ExchangeDeviceRecord) = Nothing
        Return ResolveOtherDevice(devices, ownDeviceId, query, matched, candidates)
    End Function

    ''' <summary>Overload that also returns the matching candidates when the result is <see cref="DeviceLookupResult.Ambiguous"/>.</summary>
    Friend Function ResolveOtherDevice(devices As IEnumerable(Of ExchangeDeviceRecord), ownDeviceId As String,
                                       query As String, ByRef matched As ExchangeDeviceRecord,
                                       ByRef candidates As List(Of ExchangeDeviceRecord)) As DeviceLookupResult
        matched = Nothing
        candidates = New List(Of ExchangeDeviceRecord)()
        Dim cleaned As String = If(query, "").Trim()
        If cleaned.Length = 0 Then Return DeviceLookupResult.NotFound
        If Not String.IsNullOrEmpty(ownDeviceId) AndAlso String.Equals(ownDeviceId, cleaned, StringComparison.Ordinal) Then
            Return DeviceLookupResult.ThisDevice
        End If
        Dim list As New List(Of ExchangeDeviceRecord)()
        If devices IsNot Nothing Then list.AddRange(devices)
        For Each d As ExchangeDeviceRecord In list
            If d Is Nothing Then Continue For
            If String.Equals(d.DeviceId, cleaned, StringComparison.Ordinal) Then
                If String.Equals(d.DeviceId, ownDeviceId, StringComparison.Ordinal) Then Return DeviceLookupResult.ThisDevice
                matched = d
                Return DeviceLookupResult.Matched
            End If
        Next
        Dim nameMatches As New List(Of ExchangeDeviceRecord)()
        For Each d As ExchangeDeviceRecord In list
            If d Is Nothing Then Continue For
            If String.Equals(DeviceDisplayName(d), cleaned, StringComparison.OrdinalIgnoreCase) OrElse
               (Not String.IsNullOrEmpty(d.DeviceName) AndAlso String.Equals(d.DeviceName, cleaned, StringComparison.OrdinalIgnoreCase)) Then
                nameMatches.Add(d)
            End If
        Next
        If nameMatches.Count > 1 Then
            candidates = nameMatches
            Return DeviceLookupResult.Ambiguous
        End If
        If nameMatches.Count = 1 Then
            If String.Equals(nameMatches(0).DeviceId, ownDeviceId, StringComparison.Ordinal) Then Return DeviceLookupResult.ThisDevice
            matched = nameMatches(0)
            Return DeviceLookupResult.Matched
        End If
        Return DeviceLookupResult.NotFound
    End Function

    ''' <summary>Runs <c>exchange device-remove</c>: revokes another device of the account.</summary>
    Friend Async Function DeviceRemoveAsync(agent As ExchangeDeviceAgent, parsed As AppParsedCommand, requestId As String,
                                              Optional offered As Boolean = True, Optional configuredOnDisk As Boolean = False,
                                              Optional connectingWaitMs As Integer = DefaultConnectingWaitMs) As Task(Of AppCommandResponse)
        Dim refusal As AppCommandRefusal = Nothing
        If Not ValidateArguments(parsed, refusal) Then Return Refuse(requestId, refusal)
        If Not offered Then Return NotOffered(requestId)
        If agent Is Nothing Then
            Return If(configuredOnDisk,
                      AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Network, ExchangeDeviceText.NoConnectionForAction()),
                      NotSetUp(requestId))
        End If

        Dim query As String = If(parsed.Value("device"), "").Trim()
        Using bound As New CancellationTokenSource(NetworkBoundMs)
            Try
                Dim status As ExchangeDeviceStatus = Await WaitWhileConnectingAsync(agent, bound.Token, connectingWaitMs)
                If status Is Nothing OrElse Not status.Configured Then Return NotSetUp(requestId)
                If status.State <> ExchangeAgentState.Online Then
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Network, ExchangeDeviceText.NoConnectionForAction())
                End If
                Dim snapshot As ExchangeDirectorySnapshot = Await WaitForDirectoryAsync(agent, bound.Token, Math.Min(connectingWaitMs, 3000))
                Dim matched As ExchangeDeviceRecord = Nothing
                Dim ambiguousCandidates As List(Of ExchangeDeviceRecord) = Nothing
                Select Case ResolveOtherDevice(snapshot.Devices, status.DeviceId, query, matched, ambiguousCandidates)
                    Case DeviceLookupResult.ThisDevice
                        Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument, ShareManagerCommandText.ExchangeDeviceIsThisDevice())
                    Case DeviceLookupResult.Ambiguous
                        Dim ambiguousText As String = ShareManagerCommandText.ExchangeDeviceAmbiguous(Localization.LtrValue(query))
                        Dim listText As String = FormatDeviceCandidates(ambiguousCandidates)
                        If listText.Length > 0 Then ambiguousText &= " " & listText
                        Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument, ambiguousText)
                    Case DeviceLookupResult.NotFound
                        Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing,
                                                         Localization.TF("Устройство «{0}» не найдено в учётной записи обмена.", Localization.LtrValue(query)))
                End Select

                Dim removed As ExchangeDeviceRemoveResult = Await agent.RemoveDeviceWithCircleRotationAsync(matched.DeviceId, bound.Token)
                If removed Is Nothing OrElse Not removed.Succeeded Then
                    If bound.IsCancellationRequested Then Return TimedOut(requestId)
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Network, ExchangeDeviceText.NoConnectionForAction())
                End If
                Dim displayName As String = DeviceDisplayName(matched)
                Dim data As AppJsonValue = AccountData(ShareManagerCommandTable.AccountDeviceRemoved)
                data.Add("deviceId", AppJsonValue.Text(matched.DeviceId))
                data.Add("name", AppJsonValue.Text(displayName))
                data.Add("circleRotated", AppJsonValue.Flag(removed.CircleRotated))
                If removed.CircleRotated Then
                    data.Add("circleEpoch", AppJsonValue.Number(CInt(Math.Min(CLng(Integer.MaxValue), CLng(removed.CircleEpoch)))))
                End If
                Return AppCommandsProtocol.DoneResponse(requestId, ShareManagerCommandText.ExchangeDeviceRemoved(Localization.LtrValue(displayName)), data)
            Catch ex As OperationCanceledException
                Return TimedOut(requestId)
            End Try
        End Using
    End Function

    ''' <summary>Runs <c>exchange password-change</c>: checks the new password policy locally before anything is sent, then changes the password.</summary>
    Friend Async Function PasswordChangeAsync(agent As ExchangeDeviceAgent, parsed As AppParsedCommand, workingDir As String, requestId As String,
                                                Optional offered As Boolean = True, Optional configuredOnDisk As Boolean = False,
                                                Optional connectingWaitMs As Integer = DefaultConnectingWaitMs) As Task(Of AppCommandResponse)
        Dim refusal As AppCommandRefusal = Nothing
        If Not ValidateArguments(parsed, refusal) Then Return Refuse(requestId, refusal)
        If Not offered Then Return NotOffered(requestId)

        Dim oldPassword As String = Nothing
        Dim newPassword As String = Nothing
        Try
            If Not CommandFiles.TryReadSecret(FullPath(parsed.Value("secret-file"), workingDir), oldPassword) OrElse oldPassword.Length = 0 Then
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, ShareManagerCommandText.BadValue("--secret-file"))
            End If
            If Not CommandFiles.TryReadSecret(FullPath(parsed.Value("new-secret-file"), workingDir), newPassword) OrElse newPassword.Length = 0 Then
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, ShareManagerCommandText.BadValue("--new-secret-file"))
            End If

            Dim weak As String = PolicyRefusal(newPassword)
            If weak IsNot Nothing Then Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument, weak)

            If agent Is Nothing Then
                Return If(configuredOnDisk,
                          AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Network, ExchangePasswordChangeText.NoStream()),
                          NotSetUp(requestId))
            End If

            Using bound As New CancellationTokenSource(NetworkBoundMs)
                Try
                    Dim status As ExchangeDeviceStatus = Await WaitWhileConnectingAsync(agent, bound.Token, connectingWaitMs)
                    If status Is Nothing OrElse Not status.Configured Then Return NotSetUp(requestId)
                    If status.State <> ExchangeAgentState.Online Then
                        Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Network, ExchangePasswordChangeText.NoStream())
                    End If
                    Dim result As ExchangePasswordChangeResult = Await agent.ChangePasswordAsync(oldPassword, newPassword, bound.Token)
                    oldPassword = Nothing
                    newPassword = Nothing
                    If result Is Nothing Then
                        If bound.IsCancellationRequested Then Return TimedOut(requestId)
                        Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Network, ExchangePasswordChangeText.NoStream())
                    End If
                    Select Case result.Outcome
                        Case ExchangePasswordChangeOutcome.Changed
                            Dim data As AppJsonValue = AccountData(ShareManagerCommandTable.AccountPasswordChanged)
                            data.Add("otherDevicesSignInAgain", AppJsonValue.Flag(True))
                            Return AppCommandsProtocol.DoneResponse(requestId, ExchangePasswordChangeText.Success(), data)
                        Case ExchangePasswordChangeOutcome.Refused
                            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error], ExchangePasswordChangeText.Failure(result.Refusal))
                        Case Else
                            If bound.IsCancellationRequested Then Return TimedOut(requestId)
                            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Network, ExchangePasswordChangeText.NoStream())
                    End Select
                Catch ex As OperationCanceledException
                    Return TimedOut(requestId)
                End Try
            End Using
        Finally
            oldPassword = Nothing
            newPassword = Nothing
        End Try
    End Function

    ''' <summary>Runs <c>exchange account-delete</c>: deletes the account on the server and clears local state only after server confirmation.</summary>
    Friend Async Function AccountDeleteAsync(agent As ExchangeDeviceAgent, parsed As AppParsedCommand, workingDir As String, requestId As String,
                                               Optional offered As Boolean = True, Optional configuredOnDisk As Boolean = False,
                                               Optional connectingWaitMs As Integer = DefaultConnectingWaitMs) As Task(Of AppCommandResponse)
        Dim refusal As AppCommandRefusal = Nothing
        If Not ValidateArguments(parsed, refusal) Then Return Refuse(requestId, refusal)
        If Not offered Then Return NotOffered(requestId)

        Dim password As String = Nothing
        Try
            If Not CommandFiles.TryReadSecret(FullPath(parsed.Value("secret-file"), workingDir), password) OrElse password.Length = 0 Then
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, ShareManagerCommandText.BadValue("--secret-file"))
            End If
            If agent Is Nothing Then
                Return If(configuredOnDisk,
                          AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Network,
                                                    ExchangeDeviceText.AccountDeletion(New ExchangeAccountDeleteResult(ExchangeAccountDeleteOutcome.Unconfirmed))),
                          NotSetUp(requestId))
            End If

            Using bound As New CancellationTokenSource(NetworkBoundMs)
                Try
                    Dim status As ExchangeDeviceStatus = Await WaitWhileConnectingAsync(agent, bound.Token, connectingWaitMs)
                    If status Is Nothing OrElse Not status.Configured Then Return NotSetUp(requestId)
                    If status.State <> ExchangeAgentState.Online Then
                        Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Network,
                                                         ExchangeDeviceText.AccountDeletion(New ExchangeAccountDeleteResult(ExchangeAccountDeleteOutcome.Unconfirmed)))
                    End If
                    Dim result As ExchangeAccountDeleteResult = Await agent.DeleteAccountAsync(status, password, bound.Token)
                    password = Nothing
                    If result Is Nothing Then
                        If bound.IsCancellationRequested Then Return TimedOut(requestId)
                        Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Network,
                                                         ExchangeDeviceText.AccountDeletion(New ExchangeAccountDeleteResult(ExchangeAccountDeleteOutcome.Unconfirmed)))
                    End If
                    Select Case result.Outcome
                        Case ExchangeAccountDeleteOutcome.Deleted
                            Dim data As AppJsonValue = AccountData(ShareManagerCommandTable.AccountDeleted)
                            data.Add("localCleared", AppJsonValue.Flag(True))
                            Return AppCommandsProtocol.DoneResponse(requestId, ExchangeDeviceText.AccountDeletion(result), data)
                        Case ExchangeAccountDeleteOutcome.CleanupIncomplete
                            Dim data As AppJsonValue = AccountData(ShareManagerCommandTable.AccountCleanupIncomplete)
                            data.Add("localCleared", AppJsonValue.Flag(False))
                            Dim incomplete As AppCommandResponse = AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error], ExchangeDeviceText.AccountDeletion(result))
                            incomplete.Data = data
                            Return incomplete
                        Case ExchangeAccountDeleteOutcome.Refused
                            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error], ExchangeDeviceText.AccountDeletion(result))
                        Case Else
                            If bound.IsCancellationRequested Then Return TimedOut(requestId)
                            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Network, ExchangeDeviceText.AccountDeletion(result))
                    End Select
                Catch ex As OperationCanceledException
                    Return TimedOut(requestId)
                End Try
            End Using
        Finally
            password = Nothing
        End Try
    End Function

    ''' <summary>Runs <c>exchange pairing-code</c>: requests a one-time code and writes it to <c>--out</c> only, never returning or logging it.</summary>
    Friend Async Function PairingCodeAsync(agent As ExchangeDeviceAgent, parsed As AppParsedCommand, workingDir As String, requestId As String,
                                             Optional offered As Boolean = True, Optional configuredOnDisk As Boolean = False,
                                             Optional connectingWaitMs As Integer = DefaultConnectingWaitMs) As Task(Of AppCommandResponse)
        Dim refusal As AppCommandRefusal = Nothing
        If Not ValidateArguments(parsed, refusal) Then Return Refuse(requestId, refusal)
        If Not offered Then Return NotOffered(requestId)

        Dim target As String = FullPath(parsed.Value("out"), workingDir)
        If target.Length = 0 OrElse Directory.Exists(target) Then Return Refuse(requestId, Bad("--out"))
        Dim folder As String = Path.GetDirectoryName(target)
        If String.IsNullOrEmpty(folder) OrElse Not Directory.Exists(folder) Then
            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, ShareManagerCommandText.ForReason(AppCommandReason.TargetMissing))
        End If
        Dim overwrite As Boolean = parsed.Flag("overwrite")
        If Not overwrite AndAlso File.Exists(target) Then
            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Exists, ShareManagerCommandText.ForReason(AppCommandReason.Exists))
        End If

        Dim offline As New ExchangePairingResult(False, "", "", ExchangeRefusal.Unknown, False)
        If agent Is Nothing Then
            Return If(configuredOnDisk,
                      AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Network, ExchangeDeviceText.PairingFailure(offline)),
                      NotSetUp(requestId))
        End If

        Using bound As New CancellationTokenSource(NetworkBoundMs)
            Try
                Dim status As ExchangeDeviceStatus = Await WaitWhileConnectingAsync(agent, bound.Token, connectingWaitMs)
                If status Is Nothing OrElse Not status.Configured Then Return NotSetUp(requestId)
                If status.State <> ExchangeAgentState.Online Then
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Network, ExchangeDeviceText.PairingFailure(offline))
                End If
                Dim result As ExchangePairingResult = Await agent.RequestPairingCodeAsync(bound.Token)
                If result Is Nothing OrElse Not result.Succeeded OrElse String.IsNullOrEmpty(result.Code) Then
                    If bound.IsCancellationRequested Then Return TimedOut(requestId)
                    If result Is Nothing OrElse Not result.Answered Then
                        Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Network, ExchangeDeviceText.PairingFailure(If(result, offline)))
                    End If
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error], ExchangeDeviceText.PairingFailure(result))
                End If

                Dim codeBytes As Byte() = New UTF8Encoding(False).GetBytes(result.Code & ControlChars.Lf)
                Try
                    If Not CommandFiles.TryWriteOut(target, codeBytes, overwrite) Then
                        Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Exists, ShareManagerCommandText.ForReason(AppCommandReason.Exists))
                    End If
                Catch ex As DirectoryNotFoundException
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, ShareManagerCommandText.ForReason(AppCommandReason.TargetMissing))
                Catch ex As IOException
                    If ex.HResult = &H80070070 OrElse ex.HResult = &H80070027 Then
                        Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.NoSpace, ShareManagerCommandText.ForReason(AppCommandReason.NoSpace))
                    End If
                    AppFileLogger.LogException("App command: writing pairing code", ex)
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error], ShareManagerCommandText.WriteFailed())
                Catch ex As UnauthorizedAccessException
                    AppFileLogger.LogException("App command: writing pairing code", ex)
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error], ShareManagerCommandText.WriteFailed())
                Finally
                    Array.Clear(codeBytes, 0, codeBytes.Length)
                End Try

                Dim data As AppJsonValue = AccountData(ShareManagerCommandTable.AccountPairingCodeWritten)
                data.Add("expiresAt", AppJsonValue.Text(If(result.ExpiresAt, "")))
                Return AppCommandsProtocol.DoneResponse(requestId, ShareManagerCommandText.ExchangePairingCodeWritten(), data)
            Catch ex As OperationCanceledException
                Return TimedOut(requestId)
            End Try
        End Using
    End Function

    ''' <summary>Runs <c>exchange link --out</c> or <c>exchange link --from</c> (REMOTE-CONTROL 0.29 rule 36, P24).
    ''' The link secret never appears in output, data, events, or logs; only the 8-hex SHA-256 of <c>linkId</c> is logged.</summary>
    Friend Async Function LinkAsync(agent As ExchangeDeviceAgent, parsed As AppParsedCommand, workingDir As String, requestId As String,
                                    Optional modeStore As ExchangeRegistryAccessModeStore = Nothing,
                                    Optional offered As Boolean = True,
                                    Optional configuredOnDisk As Boolean = False,
                                    Optional probe As Func(Of String, CancellationToken, Task(Of ExchangeCertificateInfo)) = Nothing) As Task(Of AppCommandResponse)
        Dim refusal As AppCommandRefusal = Nothing
        If Not ValidateArguments(parsed, refusal) Then Return Refuse(requestId, refusal)
        If Not offered Then Return NotOffered(requestId)

        If parsed.Has("out") Then
            Dim target As String = FullPath(parsed.Value("out"), workingDir)
            If target.Length = 0 OrElse Directory.Exists(target) Then Return Refuse(requestId, Bad("--out"))
            Dim folder As String = Path.GetDirectoryName(target)
            If String.IsNullOrEmpty(folder) OrElse Not Directory.Exists(folder) Then
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, ShareManagerCommandText.ForReason(AppCommandReason.TargetMissing))
            End If
            Dim overwrite As Boolean = parsed.Flag("overwrite")
            If Not overwrite AndAlso File.Exists(target) Then
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Exists, ShareManagerCommandText.ForReason(AppCommandReason.Exists))
            End If
            If agent Is Nothing Then
                Return If(configuredOnDisk,
                          AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Network, ExchangeDeviceText.NoConnectionForAction()),
                          NotSetUp(requestId))
            End If
            Using bound As New CancellationTokenSource(NetworkBoundMs)
                Try
                    Dim status As ExchangeDeviceStatus = Await WaitWhileConnectingAsync(agent, bound.Token, DefaultConnectingWaitMs)
                    If status Is Nothing OrElse Not status.Configured Then Return NotSetUp(requestId)
                    If status.State <> ExchangeAgentState.Online Then
                        Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Network, ExchangeDeviceText.NoConnectionForAction())
                    End If
                    Using created As ExchangeCircleLinkCreateResult = Await agent.CreateCircleLinkAsync(bound.Token)
                        If Not created.Succeeded Then
                            If bound.IsCancellationRequested Then Return TimedOut(requestId)
                            Select Case created.Outcome
                                Case ExchangeCircleLinkCreateOutcome.NotConfigured
                                    Return NotSetUp(requestId)
                                Case ExchangeCircleLinkCreateOutcome.Offline, ExchangeCircleLinkCreateOutcome.NotOffered
                                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Network, ExchangeDeviceText.NoConnectionForAction())
                                Case ExchangeCircleLinkCreateOutcome.NotDeclared
                                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error], ExchangeDeviceText.NotYetLinkable())
                                Case Else
                                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error], ShareManagerCommandText.Failed())
                            End Select
                        End If
                        Dim writeRefusal As ExchangeLinkStringResult = Nothing
                        If Not ExchangeLinkString.TryWriteFileStrict(target, created.LinkValue, overwrite, writeRefusal) Then
                            If writeRefusal IsNot Nothing AndAlso writeRefusal.Reason = ExchangeLinkStringReason.ParentMissing Then
                                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, ShareManagerCommandText.ForReason(AppCommandReason.TargetMissing))
                            End If
                            If writeRefusal IsNot Nothing AndAlso writeRefusal.Reason = ExchangeLinkStringReason.FileExists Then
                                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Exists, ShareManagerCommandText.ForReason(AppCommandReason.Exists))
                            End If
                            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.IoError, ShareManagerCommandText.WriteFailed())
                        End If
                        Dim linkHash As String = ExchangeCircleCrypto.LogTag(created.LinkValue.LinkId)
                        AppFileLogger.WriteLine("App command: exchange link created (" & linkHash & ")")
                        Dim data As AppJsonValue = AccountData(ShareManagerCommandTable.AccountLinkWritten)
                        data.Add("expiresAt", AppJsonValue.Text(DateTimeOffset.FromUnixTimeSeconds(created.ExpiresAtUnix).ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", Globalization.CultureInfo.InvariantCulture)))
                        data.Add("linkIdHash", AppJsonValue.Text(linkHash))
                        Return AppCommandsProtocol.DoneResponse(requestId, Localization.T("Одноразовая ссылка для связывания записана в файл."), data)
                    End Using
                Catch ex As OperationCanceledException
                    Return TimedOut(requestId)
                End Try
            End Using
        End If

        ' --from <file>
        Dim sourcePath As String = FullPath(parsed.Value("from"), workingDir)
        If sourcePath.Length = 0 OrElse Not File.Exists(sourcePath) Then
            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, ShareManagerCommandText.ForReason(AppCommandReason.TargetMissing))
        End If
        Dim readResult As ExchangeLinkStringResult = ExchangeLinkString.TryReadFile(sourcePath)
        If Not readResult.Succeeded OrElse readResult.Value Is Nothing Then
            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument, ShareManagerCommandText.BadValue("--from"))
        End If
        Using linkVal As ExchangeLinkStringValue = readResult.Value
            Dim linkHash As String = ExchangeCircleCrypto.LogTag(linkVal.LinkId)
            If ExchangeCircleLinkJoiner.IsLinkExpired(linkVal, DateTimeOffset.UtcNow.ToUnixTimeSeconds()) Then
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument, Localization.T("Срок действия ссылки для связывания истёк."))
            End If
            If agent Is Nothing Then Return NotOffered(requestId)
            Dim deviceName As String = If(parsed.Value("device-name"), String.Empty).Trim()
            Using bound As New CancellationTokenSource(NetworkBoundMs)
                Try
                    Dim joined As ExchangeCircleJoinCliResult = Await agent.JoinCircleFromLinkAsync(linkVal, deviceName, bound.Token, probe)
                    linkVal.Wipe()
                    If joined.Outcome = ExchangeCircleJoinCliOutcome.Untrusted Then
                        Dim untrustedResp As AppCommandResponse = AppCommandsProtocol.ReasonResponse(
                            requestId, AppCommandReason.UntrustedCert, AppCommandsText.ForReason(AppCommandReason.UntrustedCert))
                        untrustedResp.Data = AccountData(ShareManagerCommandTable.AccountUntrusted, joined.SeenFingerprint)
                        Return untrustedResp
                    End If
                    If Not joined.Succeeded Then
                        If bound.IsCancellationRequested Then Return TimedOut(requestId)
                        Select Case joined.Outcome
                            Case ExchangeCircleJoinCliOutcome.Expired
                                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument, Localization.T("Срок действия ссылки для связывания истёк."))
                            Case ExchangeCircleJoinCliOutcome.Network, ExchangeCircleJoinCliOutcome.NotOffered
                                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Network, ExchangeDeviceText.NoConnectionForAction())
                            Case Else
                                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error],
                                    LinkFailureOrRaw(joined.RefusalMessage))
                        End Select
                    End If
                    Dim store As ExchangeRegistryAccessModeStore = If(modeStore, ExchangeAccessModes.ShareManager)
                    store.SetLocally(RemoteControlAccessMode.Personal)
                    SettingsChangedNotice.Raise()
                    AppFileLogger.WriteLine("App command: exchange link joined (" & linkHash & ")")
                    Dim data As AppJsonValue = AccountData(ShareManagerCommandTable.AccountLinked)
                    data.Add("mode", AppJsonValue.Text(ShareManagerCommandTable.ModePersonal))
                    data.Add("circleEpoch", AppJsonValue.Number(CInt(Math.Min(CLng(Integer.MaxValue), CLng(joined.CircleEpoch)))))
                    data.Add("linkIdHash", AppJsonValue.Text(linkHash))
                    Return AppCommandsProtocol.DoneResponse(requestId, Localization.T("Устройство связано и переведено в личный режим."), data)
                Catch ex As OperationCanceledException
                    Return TimedOut(requestId)
                Finally
                    linkVal.Wipe()
                End Try
            End Using
        End Using
    End Function

    ''' <summary>Runs <c>exchange mode personal|strict</c> locally (REMOTE-CONTROL 0.29 rule 36, P24).</summary>
    Friend Function Mode(parsed As AppParsedCommand, requestId As String,
                         Optional modeStore As ExchangeRegistryAccessModeStore = Nothing) As AppCommandResponse
        Dim refusal As AppCommandRefusal = Nothing
        If Not ValidateArguments(parsed, refusal) Then Return Refuse(requestId, refusal)
        Dim modeToken As String = parsed.Values(0)
        Dim wanted As RemoteControlAccessMode = If(String.Equals(modeToken, ShareManagerCommandTable.ModePersonal, StringComparison.Ordinal),
                                                   RemoteControlAccessMode.Personal, RemoteControlAccessMode.Strict)
        Dim store As ExchangeRegistryAccessModeStore = If(modeStore, ExchangeAccessModes.ShareManager)
        Dim changed As Boolean = (store.Mode <> wanted)
        If changed Then
            If Not store.SetLocally(wanted) Then
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error], ExternalControlWords.Text(ExternalControlKeys.SaveFailed))
            End If
            SettingsChangedNotice.Raise()
        End If
        Dim data As AppJsonValue = AppJsonValue.NewObject()
        data.Add("mode", AppJsonValue.Text(RemoteControlAccessModes.Token(wanted)))
        data.Add("changed", AppJsonValue.Flag(changed))
        Dim modeWord As String = ExternalControlWords.Text(If(wanted = RemoteControlAccessMode.Personal, ExternalControlKeys.AccessModePersonal, ExternalControlKeys.AccessModeStrict))
        Dim message As String = If(changed,
            Localization.TF("Командой изменён режим доступа: {0}. Изменить можно в настройках, страница «{1}».",
                            modeWord, ExternalControlWords.Text(ExternalControlKeys.MyDevices)),
            Localization.T("Команда выполнена."))
        Return AppCommandsProtocol.DoneResponse(requestId, message, data)
    End Function

    ''' <summary>The line the person sees after a verb changed the account or asked for a pairing code; "" when nothing changed. Another program did it, so
    ''' it is never silent.</summary>
    Friend Function NoticeOf(response As AppCommandResponse, status As ExchangeDeviceStatus) As String
        If response Is Nothing OrElse response.Data Is Nothing Then Return ""
        Dim outcome As String = AppCommandsProtocol.GetString(response.Data, "outcome")
        If String.Equals(outcome, ShareManagerCommandTable.AccountCleanupIncomplete, StringComparison.Ordinal) Then
            Return If(response.Message, "")
        End If
        If response.ExitCode <> AppExitCode.Done Then Return ""
        Select Case outcome
            Case ShareManagerCommandTable.AccountSignedIn, ShareManagerCommandTable.AccountRegistered
                If status Is Nothing OrElse Not status.Configured Then Return response.Message
                Return Localization.TF("На связи: {0} на сервере {1}.", Localization.LtrValue(status.Login), Localization.LtrValue(status.Server))
            Case ShareManagerCommandTable.AccountSignedOut, ShareManagerCommandTable.AccountDeviceRemoved,
                 ShareManagerCommandTable.AccountPasswordChanged, ShareManagerCommandTable.AccountDeleted,
                 ShareManagerCommandTable.AccountLinked
                Return If(response.Message, "")
            Case ShareManagerCommandTable.AccountPairingCodeWritten
                Return ShareManagerCommandText.ExchangePairingCodeNotice()
            Case ShareManagerCommandTable.AccountLinkWritten
                Return Localization.T("Другая программа создала одноразовую ссылку для добавления устройства.")
            Case Else
                Return If(AppCommandsProtocol.GetBool(response.Data, "changed", False), If(response.Message, ""), "")
        End Select
    End Function

    ''' <summary>The caller's word on the certificate. A fingerprint the caller named must be the one presented, also for a
    ''' certificate the system trusts; without one, only a certificate the system trusts or the string pinned goes on.</summary>
    Friend Function TrustRefusal(flow As AccountSignInFlow, named As String) As AppCommandRefusal
        If Not String.IsNullOrEmpty(named) Then
            If Not String.Equals(named, flow.Probe.Fingerprint, StringComparison.Ordinal) Then Return Bad("--fingerprint")
            flow.TrustTicked(True)
            Return Nothing
        End If
        Return If(flow.Trusted, Nothing, Missing("--fingerprint"))
    End Function

    ''' <summary>The account is held and its stream is up or on its way: signing in again has nothing to change.</summary>
    Friend Function IsSignedIn(held As ExchangeDeviceStatus) As Boolean
        If held Is Nothing OrElse Not held.Configured Then Return False
        Return held.State = ExchangeAgentState.Online OrElse held.State = ExchangeAgentState.Connecting OrElse
               held.State = ExchangeAgentState.Reconnecting
    End Function

    ''' <summary>True when an account CLI command changed the signed-in account state so an open Share Manager navigation rail must refresh.</summary>
    Friend Function ShouldRefreshShell(answer As AppCommandResponse) As Boolean
        If answer Is Nothing OrElse answer.ExitCode <> AppExitCode.Done OrElse answer.Data Is Nothing Then Return False
        Dim outcome As String = If(AppCommandsProtocol.GetString(answer.Data, "outcome"), "")
        Return String.Equals(outcome, ShareManagerCommandTable.AccountSignedIn, StringComparison.Ordinal) OrElse
               String.Equals(outcome, ShareManagerCommandTable.AccountRegistered, StringComparison.Ordinal) OrElse
               String.Equals(outcome, ShareManagerCommandTable.AccountSignedOut, StringComparison.Ordinal) OrElse
               String.Equals(outcome, ShareManagerCommandTable.AccountDeleted, StringComparison.Ordinal) OrElse
               String.Equals(outcome, ShareManagerCommandTable.AccountCleanupIncomplete, StringComparison.Ordinal) OrElse
               String.Equals(outcome, ShareManagerCommandTable.AccountLinked, StringComparison.Ordinal) OrElse
               (Not String.IsNullOrEmpty(AppCommandsProtocol.GetString(answer.Data, "mode")) AndAlso AppCommandsProtocol.GetBool(answer.Data, "changed", False))
    End Function

    ''' <summary>The server could not be reached or did not answer: <c>network</c>; everything the server said: <c>error</c>.</summary>
    Friend Function ReasonOf(message As ConnectionDiagnosisMessage) As String
        If message Is Nothing Then Return AppCommandReason.[Error]
        For Each network As ConnectionDiagnosisMessage In {ConnectionDiagnosisMessages.UnreachableServer, ConnectionDiagnosisMessages.Unanswered,
                                                           ConnectionDiagnosisMessages.TlsFailed}
            If String.Equals(message.Code, network.Code, StringComparison.Ordinal) Then Return AppCommandReason.Network
        Next
        Return AppCommandReason.[Error]
    End Function

    Private Function PolicyRefusal(password As String) As String
        Dim verdict As ExchangePasswordPolicy.Verdict = ExchangePasswordPolicy.Check(password)
        Return If(verdict = ExchangePasswordPolicy.Verdict.Accepted, Nothing, ExchangeJoinText.PolicyFailure(verdict))
    End Function

    Private Function AccountData(outcome As String, Optional fingerprint As String = Nothing) As AppJsonValue
        Dim data As AppJsonValue = AppJsonValue.NewObject()
        data.Add("outcome", AppJsonValue.Text(outcome))
        If Not String.IsNullOrEmpty(fingerprint) Then data.Add("fingerprint", AppJsonValue.Text(fingerprint))
        Return data
    End Function

    Private Function Answer(requestId As String, outcome As String) As AppCommandResponse
        Return AppCommandsProtocol.DoneResponse(requestId, Localization.T("Вход выполнен"), AccountData(outcome))
    End Function

    Private Function SignedOut(requestId As String, outcome As String, told As Boolean) As AppCommandResponse
        Dim data As AppJsonValue = AccountData(outcome)
        data.Add("serverTold", AppJsonValue.Flag(told))
        Return AppCommandsProtocol.DoneResponse(requestId, Localization.T("Не подключено к серверу обмена."), data)
    End Function

    Private Function NotSetUp(requestId As String) As AppCommandResponse
        Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, ShareManagerCommandText.ExchangeNotSetUp())
    End Function

    Private Function DeviceDisplayName(r As ExchangeDeviceRecord) As String
        If r Is Nothing Then Return ""
        Return If(String.IsNullOrEmpty(r.DeviceName), If(r.Product, ""), r.DeviceName)
    End Function

    ''' <summary>Combines a device name with its item CX program display name without hiding the program when the name contains parentheses (DEVICE-EXCHANGE item JA, DN-3).</summary>
    Friend Function FormatDeviceWithProgram(name As String, product As String) As String
        Dim cleanName As String = If(name, "").Trim()
        Dim cleanProduct As String = If(product, "").Trim()
        Dim programLabel As String = ExternalControlWords.ProgramDisplayName(cleanProduct)
        If programLabel.Length = 0 Then Return cleanName
        If cleanName.Length = 0 OrElse String.Equals(cleanName, cleanProduct, StringComparison.Ordinal) Then Return programLabel
        Return ExternalControlModel.DeviceWithProgram(cleanName, programLabel)
    End Function

    ''' <summary>Formats one device record with its program display name and device id for human-readable listings (DN-3).</summary>
    Friend Function FormatDeviceLabel(d As ExchangeDeviceRecord) As String
        If d Is Nothing Then Return ""
        Dim display As String = FormatDeviceWithProgram(If(d.DeviceName, ""), If(d.Product, ""))
        If display.Length = 0 Then Return If(d.DeviceId, "")
        If String.IsNullOrEmpty(d.DeviceId) Then Return display
        Return display & " (" & d.DeviceId & ")"
    End Function

    ''' <summary>Formats ambiguous-device candidates with program identity and device id (DN-3).</summary>
    Friend Function FormatDeviceCandidates(candidates As IEnumerable(Of ExchangeDeviceRecord)) As String
        If candidates Is Nothing Then Return ""
        Dim parts As New List(Of String)()
        For Each d As ExchangeDeviceRecord In candidates
            Dim label As String = FormatDeviceLabel(d)
            If label.Length > 0 Then parts.Add(label)
        Next
        Return String.Join(", ", parts)
    End Function

    ''' <summary>Formats the human-readable <c>exchange devices</c> text with program identity beside each device name (DN-3).</summary>
    Friend Function FormatDevicesMessage(count As Integer, data As AppJsonValue) As String
        Dim header As String = ShareManagerCommandText.ExchangeDevicesCount(count)
        If data Is Nothing Then Return header
        Dim rows As AppJsonValue = data.Find("devices")
        If rows Is Nothing OrElse rows.Items.Count = 0 Then Return header
        Dim lines As New List(Of String)(rows.Items.Count + 1) From {header}
        For Each row As AppJsonValue In rows.Items
            If row Is Nothing Then Continue For
            Dim display As String = FormatDeviceWithProgram(AppCommandsProtocol.GetString(row, "name"), AppCommandsProtocol.GetString(row, "product"))
            Dim deviceId As String = If(AppCommandsProtocol.GetString(row, "deviceId"), "")
            If display.Length = 0 Then
                display = deviceId
            ElseIf deviceId.Length > 0 Then
                display &= " (" & deviceId & ")"
            End If
            If display.Length > 0 Then lines.Add(display)
        Next
        Return String.Join(Environment.NewLine, lines)
    End Function

    Private Async Function WaitWhileConnectingAsync(agent As ExchangeDeviceAgent, ct As CancellationToken, maxWaitMs As Integer) As Task(Of ExchangeDeviceStatus)
        Dim status As ExchangeDeviceStatus = agent.GetStatus()
        If status Is Nothing OrElse Not status.Configured OrElse status.State <> ExchangeAgentState.Connecting OrElse maxWaitMs <= 0 Then
            Return status
        End If
        Dim watch As Stopwatch = Stopwatch.StartNew()
        While status IsNot Nothing AndAlso status.Configured AndAlso status.State = ExchangeAgentState.Connecting AndAlso
              watch.ElapsedMilliseconds < maxWaitMs
            Await Task.Delay(ConnectingPollMs, ct)
            status = agent.GetStatus()
        End While
        Return status
    End Function

    Private Async Function WaitForDirectoryAsync(agent As ExchangeDeviceAgent, ct As CancellationToken, maxWaitMs As Integer) As Task(Of ExchangeDirectorySnapshot)
        Dim snapshot As ExchangeDirectorySnapshot = agent.GetFullDirectory()
        If snapshot.Revision > 0 OrElse snapshot.Devices.Count > 0 OrElse maxWaitMs <= 0 Then Return snapshot
        Dim watch As Stopwatch = Stopwatch.StartNew()
        While snapshot.Revision = 0 AndAlso snapshot.Devices.Count = 0 AndAlso watch.ElapsedMilliseconds < maxWaitMs
            Dim status As ExchangeDeviceStatus = agent.GetStatus()
            If status Is Nothing OrElse Not status.Configured OrElse status.State <> ExchangeAgentState.Online Then Exit While
            Await Task.Delay(ConnectingPollMs, ct)
            snapshot = agent.GetFullDirectory()
        End While
        Return snapshot
    End Function

    Private Function NotOffered(requestId As String) As AppCommandResponse
        Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.NotRunning,
                                         Localization.T("Компонент недоступен. Проверьте установку приложения."))
    End Function

    ''' <summary>FMSWIN-1446: the refusal of a link join in words; a reason without a sentence stays the token it was.</summary>
    Private Function LinkFailureOrRaw(reason As String) As String
        Dim why As String = LinkJoinFailureText.OfReason(reason)
        If why.Length > 0 Then Return why
        Return If(String.IsNullOrEmpty(reason), ShareManagerCommandText.Failed(), reason)
    End Function

    Private Function TimedOut(requestId As String) As AppCommandResponse
        Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Timeout, ShareManagerCommandText.ForReason(AppCommandReason.Timeout))
    End Function

    Private Function Refuse(requestId As String, refusal As AppCommandRefusal) As AppCommandResponse
        Return AppCommandsProtocol.ReasonResponse(requestId, refusal.Reason, ShareManagerCommandText.ForRefusal(refusal))
    End Function

    Private Function Bad(token As String) As AppCommandRefusal
        Return AppCommandRefusal.ForHost(AppCommandReason.BadArgument, AppCommandsProtocol.DetailBadValue, token, Nothing, AppExitCode.Usage)
    End Function

    Private Function Missing(token As String) As AppCommandRefusal
        Return AppCommandRefusal.ForHost(AppCommandReason.BadArgument, AppCommandsProtocol.DetailMissingArgument, token, Nothing, AppExitCode.Usage)
    End Function

    ''' <summary>A relative path is the caller's, never this process's. "" for one that cannot be a path.</summary>
    Private Function FullPath(raw As String, workingDir As String) As String
        If String.IsNullOrWhiteSpace(raw) Then Return ""
        Try
            If Path.IsPathFullyQualified(raw) OrElse Not Path.IsPathFullyQualified(If(workingDir, "")) Then Return raw
            Return Path.GetFullPath(raw, workingDir)
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException OrElse TypeOf ex Is PathTooLongException
            Return ""
        End Try
    End Function

End Module
