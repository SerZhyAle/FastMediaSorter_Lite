#If Not NETFRAMEWORK Then
Option Strict On
Option Explicit On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports Sza.AppCommandsKit

Namespace AppCommands

    ''' <summary>Safe summary of one configured resource for <c>resource list</c> (no addresses, ports, user names, paths,
    ''' fingerprints or credential handles).</summary>
    Friend NotInheritable Class ViewerResourceSummary
        Friend Property Id As String = String.Empty
        Friend Property Name As String = String.Empty
        Friend Property Kind As String = String.Empty
        Friend Property Origin As String = String.Empty
        Friend Property IsReadOnly As Boolean
    End Class

    ''' <summary>Safe snapshot of one viewer exchange entry for <c>exchange status</c> (REMOTE-CONTROL 0.23 rule 29).
    ''' Carries no account name, device id, key, token or certificate fingerprint.</summary>
    Friend NotInheritable Class ViewerExchangeSessionSnapshot
        Friend ReadOnly EntryId As String
        Friend ReadOnly Server As String
        Friend ReadOnly IsOnline As Boolean
        Friend ReadOnly ConnectedSinceUtc As DateTimeOffset?

        Friend Sub New(entryId As String, server As String, isOnline As Boolean, Optional connectedSinceUtc As DateTimeOffset? = Nothing)
            Me.EntryId = If(entryId, String.Empty)
            Me.Server = If(server, String.Empty)
            Me.IsOnline = isOnline
            Me.ConnectedSinceUtc = connectedSinceUtc
        End Sub
    End Class

    ''' <summary>FMSWIN-0726 / FMSWIN-0805 (REMOTE-CONTROL 0.23 rules 6, 7 and 29): the viewer's <c>exchange status</c> and
    ''' <c>resource list</c> answers. Pure data builders and live reads; whole-file mainline only.</summary>
    Friend Module ViewerExchangeObserve

        Friend Const StateNotConfigured As String = "not-configured"
        Friend Const StateOnline As String = "online"
        Friend Const StateOffline As String = "offline"
        Friend Const StateStopped As String = "stopped"

        Friend Function ExchangeStateToken(entryCount As Integer, onlineCount As Integer, running As Boolean) As String
            If entryCount <= 0 Then Return StateNotConfigured
            If onlineCount > 0 Then Return StateOnline
            Return If(running, StateOffline, StateStopped)
        End Function

        Friend Function ActiveExchangeFunctions(listening As Boolean, receivingBroadcast As Boolean) As IReadOnlyList(Of String)
            Dim list As New List(Of String)()
            If listening Then list.Add(ExchangeStatusFields.FunctionCommands)
            If receivingBroadcast Then list.Add(ExchangeStatusFields.FunctionReceive)
            Return list.AsReadOnly()
        End Function

        Friend Function ExchangeStatusData(entryCount As Integer, onlineCount As Integer, listening As Boolean, running As Boolean,
                                           Optional server As String = "",
                                           Optional connectedSinceUtc As DateTimeOffset? = Nothing,
                                           Optional receivingBroadcast As Boolean = False) As AppJsonValue
            Dim count As Integer = Math.Max(0, entryCount)
            Dim online As Integer = If(running, Math.Max(0, Math.Min(count, onlineCount)), 0)
            Dim state As String = ExchangeStateToken(count, online, running)
            Dim connected As Boolean = String.Equals(state, StateOnline, StringComparison.Ordinal)
            Dim normalizedServer As String = If(count > 0, ExchangeStatusFields.NormalizeServer(server), String.Empty)
            Dim sinceText As String = ExchangeStatusFields.FormatSinceUtc(connected, connectedSinceUtc)
            Dim functionsText As String = ExchangeStatusFields.FormatFunctions(ActiveExchangeFunctions(listening, running AndAlso receivingBroadcast))
            Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
            data.Add("accountConfigured", AppJsonValue.Flag(count > 0))
            data.Add("entryCount", AppJsonValue.Number(CLng(count)))
            data.Add("onlineCount", AppJsonValue.Number(CLng(online)))
            data.Add("state", AppJsonValue.Text(state))
            data.Add("listening", AppJsonValue.Flag(listening))
            data.Add("connected", AppJsonValue.Flag(connected))
            data.Add("server", AppJsonValue.Text(normalizedServer))
            data.Add("since", AppJsonValue.Text(sinceText))
            data.Add("functions", AppJsonValue.Text(functionsText))
            Return data
        End Function

        ''' <summary>Pure builder for the viewer's <c>exchange status</c> answer across zero or more configured account entries
        ''' (REMOTE-CONTROL 0.23 rule 29). When several sessions are live, <c>server</c> and <c>since</c> describe the same one:
        ''' <paramref name="preferredEntryId"/> when it is live, else the first live entry in account order.</summary>
        Friend Function ExchangeStatusData(entries As IReadOnlyList(Of ViewerExchangeSessionSnapshot), listening As Boolean, running As Boolean,
                                           Optional preferredEntryId As String = Nothing,
                                           Optional receivingBroadcast As Boolean = False) As AppJsonValue
            Dim count As Integer = 0
            Dim online As Integer = 0
            Dim preferredLive As ViewerExchangeSessionSnapshot = Nothing
            Dim firstLive As ViewerExchangeSessionSnapshot = Nothing
            Dim preferredConfigured As ViewerExchangeSessionSnapshot = Nothing
            Dim firstConfigured As ViewerExchangeSessionSnapshot = Nothing
            Dim hasPreferred As Boolean = Not String.IsNullOrEmpty(preferredEntryId)

            If entries IsNot Nothing Then
                For Each entry As ViewerExchangeSessionSnapshot In entries
                    If entry Is Nothing Then Continue For
                    count += 1
                    Dim isPreferred As Boolean = hasPreferred AndAlso String.Equals(entry.EntryId, preferredEntryId, StringComparison.Ordinal)
                    If running AndAlso entry.IsOnline Then
                        online += 1
                        If firstLive Is Nothing Then firstLive = entry
                        If isPreferred AndAlso preferredLive Is Nothing Then preferredLive = entry
                    End If
                    Dim normalized As String = ExchangeStatusFields.NormalizeServer(entry.Server)
                    If normalized.Length > 0 Then
                        If firstConfigured Is Nothing Then firstConfigured = entry
                        If isPreferred AndAlso preferredConfigured Is Nothing Then preferredConfigured = entry
                    End If
                Next
            End If

            Dim picked As ViewerExchangeSessionSnapshot = If(online > 0,
                If(preferredLive, firstLive),
                If(preferredConfigured, firstConfigured))
            Dim pickedServer As String = If(picked Is Nothing, String.Empty, picked.Server)
            Dim pickedSince As DateTimeOffset? = If(online > 0 AndAlso picked IsNot Nothing, picked.ConnectedSinceUtc, Nothing)
            Return ExchangeStatusData(count, online, listening, running, pickedServer, pickedSince, receivingBroadcast)
        End Function

        Friend Function ResourceListData(resources As IEnumerable(Of ViewerResourceSummary)) As AppJsonValue
            Dim items As AppJsonValue = AppCommandsProtocol.JsonArr()
            If resources IsNot Nothing Then
                For Each r As ViewerResourceSummary In resources
                    If r Is Nothing Then Continue For
                    Dim row As AppJsonValue = AppCommandsProtocol.JsonObj()
                    row.Add("id", AppJsonValue.Text(If(r.Id, String.Empty)))
                    row.Add("name", AppJsonValue.Text(If(r.Name, String.Empty)))
                    row.Add("kind", AppJsonValue.Text(If(r.Kind, String.Empty)))
                    row.Add("origin", AppJsonValue.Text(If(r.Origin, String.Empty)))
                    row.Add("readOnly", AppJsonValue.Flag(r.IsReadOnly))
                    items.Add(row)
                Next
            End If
            Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
            data.Add("resources", items)
            Return data
        End Function

        Friend Function ExchangeStatusResponse(requestId As String, running As Boolean,
                                               Optional preferredEntryId As String = Nothing,
                                               Optional receivingBroadcast As Boolean = False) As AppCommandResponse
            Dim snapshots As New List(Of ViewerExchangeSessionSnapshot)()
            Dim listening As Boolean = False
            If ExchangeFeatures.IsEnabled() Then
                Dim entryStore As ExchangeEntryStore = ExchangeEntryStore.CreateDefault()
                Dim entries As IReadOnlyList(Of ExchangeEntry) = entryStore.Load()
                Dim hasActiveCircle As Boolean = False
                If ExchangeAccessModes.Viewer.Mode = RemoteControlAccessMode.Personal Then
                    For Each entry As ExchangeEntry In entries
                        If entry Is Nothing OrElse entry.IsGuest Then Continue For
                        Dim circleStore As IExchangeCircleStore = entryStore.CircleStoreFor(entry.Id)
                        If circleStore IsNot Nothing AndAlso circleStore.Exists() Then
                            Dim state As ExchangeCircleState = Nothing
                            If circleStore.TryLoad(state) AndAlso state IsNot Nothing Then
                                state.Dispose()
                                hasActiveCircle = True
                                Exit For
                            End If
                        End If
                    Next
                End If
                listening = ExchangeCommandSwitches.Viewer.IsOn OrElse hasActiveCircle
                Dim hub As ExchangeEntryHub = If(running, ExchangeViewerHub.Current(), Nothing)
                For Each entry As ExchangeEntry In entries
                    If entry Is Nothing Then Continue For
                    Dim isOnline As Boolean = False
                    Dim serverText As String = entry.Server
                    Dim sinceUtc As DateTimeOffset? = Nothing
                    If running AndAlso hub IsNot Nothing Then
                        Dim entrySession As ExchangeEntrySession = hub.TryGetSession(entry.Id)
                        Dim control As ExchangeControlSession = If(entrySession Is Nothing, Nothing, entrySession.LiveControlSession())
                        Dim liveServer As String = String.Empty
                        Dim liveSince As DateTimeOffset? = Nothing
                        If control IsNot Nothing AndAlso control.State = ExchangeAgentState.Online AndAlso control.TryGetConnectedInfo(liveServer, liveSince) Then
                            isOnline = True
                            If Not String.IsNullOrEmpty(liveServer) Then serverText = liveServer
                            sinceUtc = liveSince
                        End If
                    End If
                    snapshots.Add(New ViewerExchangeSessionSnapshot(entry.Id, serverText, isOnline, sinceUtc))
                Next
            End If
            Dim data As AppJsonValue = ExchangeStatusData(snapshots, listening, running, preferredEntryId, receivingBroadcast)
            Dim entryCount As Integer = AppCommandsProtocol.GetInt(data, "entryCount", 0)
            Dim onlineCount As Integer = AppCommandsProtocol.GetInt(data, "onlineCount", 0)
            Dim message As String = If(entryCount > 0,
                Localization.TF("Учётных записей обмена: {0}. В сети: {1}. Состояние: {2}.", entryCount, onlineCount, AppCommandsProtocol.GetString(data, "state")),
                Localization.T("Учётных записей обмена не настроено."))
            Return AppCommandsProtocol.DoneResponse(requestId, message, data)
        End Function

        Friend Function ResourceListResponse(requestId As String) As AppCommandResponse
            Dim loaded As IReadOnlyList(Of ResourceDescriptor) = ResourceRegistry.Load()
            Dim list As New List(Of ViewerResourceSummary)(loaded.Count)
            For Each r As ResourceDescriptor In loaded
                If r Is Nothing Then Continue For
                Dim origin As String = If(String.IsNullOrEmpty(r.Origin), "manual", r.Origin)
                list.Add(New ViewerResourceSummary With {
                    .Id = If(r.Id, String.Empty),
                    .Name = If(r.DisplayName, String.Empty),
                    .Kind = r.Kind.ToString().ToLowerInvariant(),
                    .Origin = origin,
                    .IsReadOnly = r.ReadOnlyHint})
            Next
            Dim data As AppJsonValue = ResourceListData(list)
            Return AppCommandsProtocol.DoneResponse(requestId, Localization.TF("Настроенных ресурсов: {0}.", list.Count), data)
        End Function

    End Module

End Namespace
#End If
