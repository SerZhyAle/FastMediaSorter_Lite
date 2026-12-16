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

''' <summary>
''' Local-only exchange account verbs of the viewer's command line (ticket FMSWIN-0876, APP-COMMANDS rules 1, 5, 13, 14):
''' <c>exchange sign-in</c> (registering when the connection string carries an invitation or <c>--invitation-word-file</c> is given)
''' and <c>exchange sign-out</c>.
'''
''' Built over <see cref="ExchangeConnectFlow"/> and <see cref="ExchangeEntryStore"/> so certificate trust is verified before any
''' credential leaves the PC and no secret, login or server address is ever written to a log or response. Never remote (REMOTE-CONTROL rule 7).
''' </summary>
Friend Module ViewerExchangeAccountCli

    Friend Const SignInVerb As String = "exchange sign-in"
    Friend Const SignOutVerb As String = "exchange sign-out"

    Private Const NetworkBoundMs As Integer = 25000

    ''' <summary>Checks command-line options before anything is started or sent. <paramref name="refusal"/> names the option.</summary>
    Friend Function ValidateArguments(parsed As ParsedCommand, ByRef refusal As ParseRefusal) As Boolean
        refusal = Nothing
        If parsed Is Nothing OrElse parsed.Spec Is Nothing Then Return True
        Select Case parsed.Spec.Name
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
                   String.IsNullOrWhiteSpace(parsed.Value("invitation-word-file")) Then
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
        End Select
        Return refusal Is Nothing
    End Function

    ''' <summary>Runs <c>exchange sign-in</c> for the viewer using <see cref="ExchangeConnectFlow"/>.</summary>
    Friend Async Function SignInAsync(parsed As ParsedCommand, workingDir As String, requestId As String,
                                      Optional ports As ExchangeConsumerPorts = Nothing,
                                      Optional offered As Boolean? = Nothing) As Task(Of CommandResponse)
        Dim refusal As ParseRefusal = Nothing
        If Not ValidateArguments(parsed, refusal) Then Return Refuse(requestId, refusal)
        Dim isOffered As Boolean = If(offered.HasValue, offered.Value, ExchangeFeatures.IsEnabled())
        If Not isOffered Then Return NotOffered(requestId)

        Dim secretText As String = Nothing
        Dim wordText As String = Nothing
        Try
            If Not CommandFiles.TryReadSecret(FullPath(parsed.Value("secret-file"), workingDir), secretText) OrElse secretText.Length = 0 Then
                Return CommandResponse.ForReason(requestId, CommandReasons.TargetMissing,
                    AppCommandsText.ForRefusal(Bad("--secret-file")))
            End If

            Dim useSharedWord As Boolean = parsed.Has("invitation-word-file")
            If useSharedWord Then
                If Not CommandFiles.TryReadSecret(FullPath(parsed.Value("invitation-word-file"), workingDir), wordText) OrElse wordText.Length = 0 Then
                    Return CommandResponse.ForReason(requestId, CommandReasons.TargetMissing,
                        AppCommandsText.ForRefusal(Bad("--invitation-word-file")))
                End If
            End If

            Dim rawInput As String
            If parsed.Has("connection-file") Then
                Dim line As String = Nothing
                If Not CommandFiles.TryReadSecret(FullPath(parsed.Value("connection-file"), workingDir), line) Then
                    Return CommandResponse.ForReason(requestId, CommandReasons.TargetMissing,
                        AppCommandsText.ForRefusal(Bad("--connection-file")))
                End If
                rawInput = If(line, String.Empty).Trim()
            Else
                rawInput = If(parsed.Value("server"), String.Empty).Trim()
            End If

            Dim input As ExchangeConnectInput = ExchangeConnectInput.Classify(rawInput)
            If Not input.IsUsable Then
                Return CommandResponse.ForReason(requestId, CommandReasons.BadArgument,
                    ExchangeEntryText.InputRefusal(input.Reason, input.Looks))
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
                    Return CommandResponse.ForReason(requestId, CommandReasons.BadArgument, ExchangeEntryText.PasswordPolicyFailure(verdict))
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
                            deviceName, effectivePorts, confirmTrust, bound.Token).ConfigureAwait(False)
                    End If

                    If result Is Nothing Then
                        Return CommandResponse.ForReason(requestId, CommandReasons.OperationFailed,
                            AppCommandsText.ForReason(CommandReasons.OperationFailed))
                    End If

                    Select Case result.Kind
                        Case ExchangeConnectResultKind.Added
                            Return SignedInAnswer(requestId, If(registers, ViewerCommandTable.AccountRegistered, ViewerCommandTable.AccountSignedIn))
                        Case ExchangeConnectResultKind.PinMismatch
                            Dim untrustedResp As CommandResponse = Refuse(requestId, Bad("--fingerprint"))
                            untrustedResp.Data = OutcomeData(ViewerCommandTable.AccountUntrusted, result.Seen)
                            Return untrustedResp
                        Case ExchangeConnectResultKind.TrustDeclined
                            Dim fpOut As String = If(String.IsNullOrEmpty(result.Seen), seenUntrustedFp, result.Seen)
                            Dim untrustedResp As CommandResponse = Refuse(requestId, Missing("--fingerprint"))
                            untrustedResp.Data = OutcomeData(ViewerCommandTable.AccountUntrusted, fpOut)
                            Return untrustedResp
                        Case ExchangeConnectResultKind.Cancelled
                            If bound.IsCancellationRequested Then Return TimedOut(requestId)
                            Return CommandResponse.ForReason(requestId, CommandReasons.OperationFailed,
                                AppCommandsText.ForReason(CommandReasons.OperationFailed))
                        Case ExchangeConnectResultKind.InputRefused
                            Return CommandResponse.ForReason(requestId, CommandReasons.BadArgument,
                                ExchangeEntryText.InputRefusal(result.Input.Reason, result.Input.Looks))
                        Case Else
                            Return CommandResponse.ForReason(requestId, ReasonOfEnroll(result.Enroll),
                                ExchangeEntryText.FlowFailure(result, registers))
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
    Friend Async Function SignOutAsync(parsed As ParsedCommand, requestId As String,
                                       Optional store As ExchangeEntryStore = Nothing,
                                       Optional revokeOnServer As Func(Of ExchangeEntry, CancellationToken, Task(Of Boolean)) = Nothing,
                                       Optional afterRemove As Action(Of ExchangeEntry) = Nothing,
                                       Optional offered As Boolean? = Nothing) As Task(Of CommandResponse)
        Dim refusal As ParseRefusal = Nothing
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

    ''' <summary>True when <c>exchange sign-in</c> or <c>exchange sign-out</c> changed stored account entries.</summary>
    Friend Function Changed(response As CommandResponse) As Boolean
        If response Is Nothing OrElse response.ExitCode <> CommandExit.Done OrElse response.Data Is Nothing Then Return False
        Dim outcome As String = response.Data.GetString("outcome")
        Return String.Equals(outcome, ViewerCommandTable.AccountSignedIn, StringComparison.Ordinal) OrElse
               String.Equals(outcome, ViewerCommandTable.AccountRegistered, StringComparison.Ordinal) OrElse
               String.Equals(outcome, ViewerCommandTable.AccountSignedOut, StringComparison.Ordinal)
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
                Return CommandReasons.Network
            Case ExchangeConsumerEnrollOutcome.BadInput
                Return CommandReasons.BadArgument
            Case Else
                Return CommandReasons.OperationFailed
        End Select
    End Function

    Private Function OutcomeData(outcome As String, Optional fingerprint As String = Nothing) As JsonObject
        Dim data As New JsonObject()
        data.Add("outcome", outcome)
        If Not String.IsNullOrEmpty(fingerprint) Then data.Add("fingerprint", fingerprint)
        Return data
    End Function

    Private Function SignedInAnswer(requestId As String, outcome As String) As CommandResponse
        Return CommandResponse.Done(requestId, Localization.T("Вход выполнен"), OutcomeData(outcome))
    End Function

    Private Function SignedOutAnswer(requestId As String, outcome As String, removedCount As Integer, serverTold As Boolean) As CommandResponse
        Dim data As JsonObject = OutcomeData(outcome)
        data.Add("removedCount", removedCount)
        data.Add("serverTold", serverTold)
        Return CommandResponse.Done(requestId, Localization.T("Не подключено к серверу обмена."), data)
    End Function

    Private Function NotOffered(requestId As String) As CommandResponse
        Return CommandResponse.ForReason(requestId, CommandReasons.NotRunning,
            Localization.T("Компонент недоступен. Проверьте установку приложения."))
    End Function

    Private Function TimedOut(requestId As String) As CommandResponse
        Return CommandResponse.ForReason(requestId, CommandReasons.Timeout, AppCommandsText.ForReason(CommandReasons.Timeout))
    End Function

    Private Function Refuse(requestId As String, refusal As ParseRefusal) As CommandResponse
        Return CommandResponse.ForReason(requestId, refusal.Reason, AppCommandsText.ForRefusal(refusal))
    End Function

    Private Function Bad(token As String) As ParseRefusal
        Return New ParseRefusal With {.Reason = CommandReasons.BadArgument, .Detail = CommandLineParser.DetailBadValue, .Token = token}
    End Function

    Private Function Missing(token As String) As ParseRefusal
        Return New ParseRefusal With {.Reason = CommandReasons.BadArgument, .Detail = CommandLineParser.DetailMissingArgument, .Token = token}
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
#End If
