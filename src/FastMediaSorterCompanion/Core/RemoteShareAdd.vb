Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Text.Json
Imports FastMediaSorterCompanion.AppCommands
Imports Sza.AppCommandsKit

''' <summary>Pure validation, consent context, and outcome formatting for remote <c>share add</c>.</summary>
Friend Module RemoteShareAdd

    Friend Const ProtectedFolderMessage As String = "Protected system and profile root folders cannot be shared."
    Friend Const InvalidFolderMessage As String = "The requested folder path is not valid."

    Friend Function ExtractFolderArg(argsJson As String) As String
        If String.IsNullOrWhiteSpace(argsJson) Then Return String.Empty
        Try
            Using doc As JsonDocument = JsonDocument.Parse(argsJson)
                Dim el As JsonElement = Nothing
                If doc.RootElement.ValueKind = JsonValueKind.Object AndAlso
                   doc.RootElement.TryGetProperty("folder", el) AndAlso
                   el.ValueKind = JsonValueKind.String Then
                    Return If(el.GetString(), String.Empty)
                End If
            End Using
        Catch ex As JsonException
        End Try
        Return String.Empty
    End Function

    ''' <summary>Refuses malformed paths and protected system or profile root folders before any confirmation prompt opens.</summary>
    Friend Function ValidateFolder(rawFolder As String, Optional protection As ProtectedFolders = Nothing) As RemoteControlAnswer
        Dim canonical As String = LaunchArguments.ResolveFolder(rawFolder, String.Empty)
        If canonical.Length = 0 Then
            Return RemoteControlAnswer.Create(RemoteControlStatus.Refused, RemoteControlRefusal.BadArgument.ExitCode,
                                              RemoteControlRefusal.BadArgument.Token, InvalidFolderMessage, Nothing)
        End If
        Dim checker As ProtectedFolders = If(protection, ProtectedFolders.ForThisMachine())
        If checker.Covers(canonical) Then
            Return RemoteControlAnswer.Create(RemoteControlStatus.Refused, RemoteControlRefusal.BadArgument.ExitCode,
                                              RemoteControlRefusal.BadArgument.Token, ProtectedFolderMessage, Nothing)
        End If
        Return Nothing
    End Function

    ''' <summary>Builds the pure consent context for <see cref="RemoteConsentPrompt"/> on a <c>share add</c> request.</summary>
    Friend Function BuildConsentContext(rawFolder As String,
                                        getParams As Func(Of String, ShareRootParams),
                                        accountConfigured As Func(Of Boolean),
                                        publishSettings As Func(Of ExchangePublishSettings)) As RemoteShareConsentContext
        Dim canonical As String = LaunchArguments.ResolveFolder(rawFolder, String.Empty)
        Dim prm As ShareRootParams = If(getParams IsNot Nothing AndAlso canonical.Length > 0, getParams.Invoke(canonical), Nothing)
        Dim writable As Boolean = If(prm Is Nothing, True, prm.IsWritable())
        Dim configured As Boolean = accountConfigured IsNot Nothing AndAlso accountConfigured.Invoke()
        Dim settings As ExchangePublishSettings = If(publishSettings Is Nothing, Nothing, publishSettings.Invoke())
        Dim publishAll As Boolean = settings IsNot Nothing AndAlso settings.PublishShares()
        Dim alreadyPublished As Boolean = settings IsNot Nothing AndAlso canonical.Length > 0 AndAlso settings.IsFolderPublished(canonical)
        Return New RemoteShareConsentContext With {
            .Writable = writable,
            .AccountConfigured = configured,
            .PublishAllOn = publishAll,
            .AlreadyPublished = alreadyPublished}
    End Function

    ''' <summary>Builds the local response and remote visibility explanation after sharing succeeded.</summary>
    Friend Function BuildAnswer(requestId As String,
                                canonicalFolder As String,
                                writable As Boolean,
                                accountConfigured As Boolean,
                                wantsPublish As Boolean,
                                published As Boolean,
                                block As ExchangePublishBlock,
                                agentState As ExchangeAgentState,
                                row As ExchangePublishRow) As AppCommandResponse
        Dim visibility As String
        If published Then
            visibility = ShareManagerCommandTable.VisibilityPublished
        ElseIf Not accountConfigured OrElse Not wantsPublish Then
            visibility = ShareManagerCommandTable.VisibilityLocalOnly
        Else
            visibility = ShareManagerCommandTable.VisibilityPublishPending
        End If

        Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
        data.Add("folder", AppJsonValue.Text(canonicalFolder))
        data.Add("shared", AppJsonValue.Flag(True))
        data.Add("writable", AppJsonValue.Flag(writable))
        data.Add("published", AppJsonValue.Flag(published))
        data.Add("visibility", AppJsonValue.Text(visibility))

        Dim accessMode As String = If(writable, "read-write", "read-only")
        Dim remoteMsg As String
        Dim localMsg As String
        If published Then
            remoteMsg = "Folder shared (" & accessMode & ") and published to your exchange account."
            localMsg = ShareManagerCommandText.ShareAddedPublished(canonicalFolder)
        ElseIf Not accountConfigured Then
            remoteMsg = "Folder shared (" & accessMode & ") on the local network only; no exchange account is configured on this PC."
            localMsg = ShareManagerCommandText.ShareAddedLocalOnly(canonicalFolder)
        ElseIf Not wantsPublish Then
            remoteMsg = "Folder shared (" & accessMode & ") on the local network only; exchange account publishing is turned off on this PC."
            localMsg = ShareManagerCommandText.ShareAddedLocalOnly(canonicalFolder)
        Else
            remoteMsg = "Folder shared (" & accessMode & "), but not visible in your exchange account yet (" &
                        PendingReasonText(block, agentState, row) & ")."
            localMsg = ShareManagerCommandText.ShareAddedPublishPending(canonicalFolder)
        End If

        Return AppCommandsProtocol.DoneResponse(requestId, localMsg, data, remoteMessage:=remoteMsg)
    End Function

    Private Function PendingReasonText(block As ExchangePublishBlock, agentState As ExchangeAgentState, row As ExchangePublishRow) As String
        If row IsNot Nothing AndAlso row.State = ExchangePublishState.Refused Then
            Return "the exchange server refused publication"
        End If
        If agentState <> ExchangeAgentState.Online Then
            Return "the exchange account is currently offline"
        End If
        Select Case block
            Case ExchangePublishBlock.PinLocked
                Return "another shared folder has an unsupported PIN configuration"
            Case ExchangePublishBlock.NoAddress
                Return "no reachable network address was found"
            Case ExchangePublishBlock.ServerNoE2e, ExchangePublishBlock.NoOwnKey, ExchangePublishBlock.NoOtherDevice
                Return "end-to-end encryption keys are not ready yet"
            Case Else
                Return "publication is pending"
        End Select
    End Function

End Module
