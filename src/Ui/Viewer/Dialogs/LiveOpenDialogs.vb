#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Runtime.CompilerServices
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports Sza.UiKit.Model

''' <summary>Outcome of the live-open dialog (22-H1).</summary>
Friend NotInheritable Class LiveOpenAnswer
    Friend ReadOnly Descriptor As LiveBroadcastDescriptor
    Friend ReadOnly OnDemandUrl As String
    Friend ReadOnly SettingsRequested As Boolean

    Friend Sub New(descriptor As LiveBroadcastDescriptor, onDemandUrl As String, settingsRequested As Boolean)
        Me.Descriptor = descriptor
        Me.OnDemandUrl = onDemandUrl
        Me.SettingsRequested = settingsRequested
    End Sub
End Class

''' <summary>live-open (structure/v-dialogs.md 6.2, 22-H1): D5 editor over LiveOpenFlow with recent broadcasts,
''' optional Exchange devices directory, paste and .fmsbcast file intake.</summary>
Friend NotInheritable Class LiveOpenDialogs

    Private Sub New()
    End Sub

    Friend Shared Function Editor(holder As StrongBox(Of LiveOpenAnswer),
                                  Optional sampleRecent As IReadOnlyList(Of LiveRecentRow) = Nothing,
                                  Optional exchangeEnabledOverride As Boolean? = Nothing) As EditorDialog
        Dim store As New LiveBroadcastStore()
        Dim draft As New DraftValues()
        Dim exchangeOn As Boolean = If(exchangeEnabledOverride.HasValue, exchangeEnabledOverride.Value, ExchangeFeatures.IsEnabled())
        Dim selectedRow As New StrongBox(Of LiveRecentRow)(Nothing)
        Dim directoryRows As New StrongBox(Of IReadOnlyList(Of LiveRecentRow))(Nothing)
        Dim showDevices As New StrongBox(Of Boolean)(False)
        Dim lastAppliedKey As New StrongBox(Of String)(Nothing)

        Dim readInput As Func(Of String) = Function() If(draft.Get(Of String)("input"), String.Empty)

        Dim input As New TextSetting("input", Localization.T("Вставьте код или ссылку трансляции")) With {
            .LtrValue = True,
            .Read = Function() String.Empty,
            .Validate = Function(v) If(String.IsNullOrWhiteSpace(v), Localization.T("Введите адрес или код трансляции"), Nothing)}

        Dim isLive As New BoolSetting("is-live", Localization.T("Это live-трансляция")) With {
            .Read = Function() False,
            .DefaultValue = Function() False,
            .EnabledWhen = Function()
                               Dim txt As String = readInput().Trim()
                               If txt.Length = 0 Then Return True
                               If selectedRow.Value IsNot Nothing AndAlso String.Equals(txt, selectedRow.Value.Url, StringComparison.Ordinal) Then Return False
                               Return LiveOpenFlow.IsLiveRowEnabled(txt)
                           End Function}

        Dim sourceRows As New List(Of SettingBase) From {input, isLive}
        If Not exchangeOn Then
            sourceRows.Add(New InfoSetting("lan-hint", String.Empty) With {
                .Value = Function() Localization.T("ПК и вещающее устройство должны находиться в одной локальной сети (Wi-Fi / Ethernet).")})
        Else
            Dim autoCastCmd As New KitCommand(
                "open-autocast-settings",
                Localization.T("Настроить автоприём.."),
                Function(ctx)
                    holder.Value = New LiveOpenAnswer(Nothing, Nothing, settingsRequested:=True)
                    ctx.Session?.CloseWindow()
                    Return Task.CompletedTask
                End Function) With {.Glyph = "app.settings"}
            sourceRows.Add(New ActionSetting("auto-cast", String.Empty) With {
                .Commands = New KitCommand() {autoCastCmd}})
        End If

        Dim loadRows As Func(Of CancellationToken, Task(Of IReadOnlyList(Of LiveRecentRow))) =
            Function(ct As CancellationToken)
                If sampleRecent IsNot Nothing Then Return Task.FromResult(sampleRecent)
                If showDevices.Value AndAlso directoryRows.Value IsNot Nothing Then Return Task.FromResult(directoryRows.Value)
                Dim raw As List(Of LiveBroadcastDescriptor) = LiveOpenFlow.RecentRows(store)
                Dim rows As New List(Of LiveRecentRow)(raw.Count)
                For i As Integer = 0 To raw.Count - 1
                    Dim d As LiveBroadcastDescriptor = raw(i)
                    Dim hostText As String = LiveOpenFlow.HostOf(d.Url)
                    Dim titleText As String = If(Not String.IsNullOrEmpty(d.Title), d.Title, hostText)
                    rows.Add(New LiveRecentRow("r:" & i.ToString(CultureInfo.InvariantCulture), titleText, hostText, d.Url, d))
                Next
                Return Task.FromResult(Of IReadOnlyList(Of LiveRecentRow))(rows)
            End Function

        Dim hasRecent As Boolean = If(sampleRecent IsNot Nothing, sampleRecent.Count > 0, LiveOpenFlow.RecentRows(store).Count > 0)

        Dim pickRowCmd As New KitCommand(
            "pick-recent",
            Localization.T("Выбрать"),
            Function(ctx)
                Dim chosen As LiveRecentRow = ctx.SelectedRows.OfType(Of LiveRecentRow)().FirstOrDefault()
                If chosen Is Nothing Then Return Task.CompletedTask
                If chosen.IsRefused Then
                    selectedRow.Value = Nothing
                    draft.SetValue("input", String.Empty)
                    ctx.Session?.Notify(chosen.RefusalText, Tone.Warning)
                    Return Task.CompletedTask
                End If
                selectedRow.Value = chosen
                lastAppliedKey.Value = chosen.Key
                draft.SetValue("input", chosen.Url)
                draft.SetValue("is-live", True)
                Return Task.CompletedTask
            End Function) With {
                .NeedsSelection = True,
                .Visible = Function() If(showDevices.Value AndAlso directoryRows.Value IsNot Nothing, directoryRows.Value.Count > 0, hasRecent)}

        Dim recentListSpec As New ListSpec(Of LiveRecentRow)(
            "live-open.recent",
            Function(r) r.Key,
            loadRows) With {
            .MultiSelect = False,
            .Filter = False,
            .DefaultCommand = "pick-recent",
            .Commands = New KitCommand() {pickRowCmd},
            .Empty = Function() New EmptyState(Localization.T("Недавних трансляций нет.")),
            .Columns = New ListColumn(Of LiveRecentRow)() {
                New ListColumn(Of LiveRecentRow)("name", Localization.T("Устройство / Название"), Function(r) r.Title) With {
                    .Required = True, .Weight = 2, .MinWidth = 160, .Sortable = False},
                New ListColumn(Of LiveRecentRow)("address", Localization.T("Адрес"), Function(r) r.Address) With {
                    .Weight = 2, .MinWidth = 160, .Sortable = False, .LtrValue = True,
                    .Tone = Function(r) If(r.IsRefused, Tone.Warning, Tone.Neutral)}}}

        Dim recentSetting As New ListSetting("recent-list", Localization.T("Недавние трансляции")) With {
            .List = recentListSpec,
            .MaxRows = 6}
        Dim noteSetting As New InfoSetting("recent-note", String.Empty) With {
            .Value = Function() If(showDevices.Value, String.Empty,
                                   Localization.T("Адреса в списке - последние известные: устройство могло остановить или перезапустить трансляцию."))}

        Dim groups As SettingGroup() = {
            New SettingGroup("source", String.Empty) With {.Collapsible = False, .Rows = sourceRows.ToArray()},
            New SettingGroup("recent", String.Empty) With {.Collapsible = False, .Rows = New SettingBase() {recentSetting, noteSetting}}}

        Dim commands As New List(Of EditorCommand) From {
            New EditorCommand("paste", Localization.T("Вставить"),
                Async Function(session As IEditorSession) As Task
                    Dim qr As QrDecodeResult = Await QrCodeDecoder.DecodeClipboardAsync().ConfigureAwait(True)
                    If qr.Succeeded Then
                        selectedRow.Value = Nothing
                        session.Values.SetValue("input", qr.Text)
                        session.Refresh()
                    Else
                        session.Notify(qr.FailureMessage, Tone.Danger)
                    End If
                End Function) With {.Glyph = "action.paste"},
            New EditorCommand("open-file", Localization.T("Файл .fmsbcast.."),
                Function(session As IEditorSession) As Task
                    Dim picked As String = ViewerDialogDoors.PickOpenFile(
                        session.OwnerHandle,
                        Localization.T("Выбрать файл .fmsbcast"),
                        Localization.T("Трансляции (*.fmsbcast)|*.fmsbcast|Все файлы (*.*)|*.*"))
                    If String.IsNullOrEmpty(picked) Then Return Task.CompletedTask
                    Dim res As LiveBroadcastReadResult
                    If PhoneConnectionIntake.IsImageFile(picked) Then
                        Dim qr As QrDecodeResult = QrCodeDecoder.DecodeFile(picked)
                        If Not qr.Succeeded Then
                            session.Notify(qr.FailureMessage, Tone.Danger)
                            Return Task.CompletedTask
                        End If
                        res = LiveOpenFlow.Read(qr.Text)
                    Else
                        res = LiveBroadcastReader.ReadFile(picked)
                    End If
                    If res.Status = LiveReadStatus.Ok AndAlso res.Descriptor IsNot Nothing Then
                        selectedRow.Value = New LiveRecentRow("file", If(res.Descriptor.Title, ""), LiveOpenFlow.HostOf(res.Descriptor.Url), res.Descriptor.Url, res.Descriptor)
                        session.Values.SetValue("input", res.Descriptor.Url)
                        session.Values.SetValue("is-live", True)
                        session.Refresh()
                    Else
                        session.Notify(LiveBroadcastMessages.ForReadStatus(res.Status), Tone.Danger)
                    End If
                    Return Task.CompletedTask
                End Function) With {.Glyph = "action.choose-file"}}

        If exchangeOn Then
            commands.Add(New EditorCommand("devices", Localization.T("Мои устройства"),
                Async Function(session As IEditorSession) As Task
                    showDevices.Value = True
                    Try
                        Dim client As New ExchangeAgentClient()
                        Dim result As ExchangeAgentDirectoryResult =
                            Await client.GetDirectoryAsync(-1, 0, session.Cancel, liveBroadcasts:=True).ConfigureAwait(True)
                        If Not result.Reply.IsOk OrElse result.Snapshot Is Nothing Then
                            directoryRows.Value = Array.Empty(Of LiveRecentRow)()
                            session.Notify(Localization.T("Подключение.."), Tone.Info)
                        Else
                            Dim broadcasts = result.Snapshot.Broadcasts
                            Dim devicesById As New Dictionary(Of String, ExchangeDeviceRecord)(StringComparer.Ordinal)
                            For Each dev As ExchangeDeviceRecord In result.Snapshot.Devices
                                If dev IsNot Nothing AndAlso Not String.IsNullOrEmpty(dev.DeviceId) Then
                                    devicesById(dev.DeviceId) = dev
                                End If
                            Next
                            Dim parsedRows As New List(Of LiveDirectoryRow)(broadcasts.Count)
                            For Each rec As ExchangeBroadcastRecord In broadcasts
                                parsedRows.Add(LiveBroadcastRecords.RowOf(rec.Raw))
                            Next
                            Dim superseded As HashSet(Of Integer) = LiveBroadcastRecords.SupersededIndexes(parsedRows)
                            Dim built As New List(Of LiveRecentRow)()
                            For i As Integer = 0 To broadcasts.Count - 1
                                If superseded.Contains(i) Then Continue For
                                Dim rec As ExchangeBroadcastRecord = broadcasts(i)
                                Dim row As LiveDirectoryRow = parsedRows(i)
                                Dim devRec As ExchangeDeviceRecord = Nothing
                                devicesById.TryGetValue(rec.DeviceId, devRec)
                                Dim deviceLabel As String = If(devRec Is Nothing, String.Empty,
                                    ExternalControlModel.DeviceWithProgram(devRec.DeviceName, ExternalControlWords.ProgramDisplayName(devRec.Product)))
                                If Not row.IsPlayable Then
                                    Dim baseRefTitle As String = If(String.IsNullOrWhiteSpace(rec.Title), row.RefusalText, rec.Title)
                                    Dim refTitle As String = If(deviceLabel.Length = 0, baseRefTitle,
                                        If(String.IsNullOrWhiteSpace(baseRefTitle), deviceLabel, deviceLabel & " - " & baseRefTitle))
                                    built.Add(New LiveRecentRow("ref:" & rec.BroadcastId,
                                                                refTitle,
                                                                row.RefusalText, String.Empty, Nothing, Nothing, row.RefusalText))
                                Else
                                    Dim d As LiveBroadcastDescriptor = row.Descriptor
                                    Dim baseTitle As String = If(Not String.IsNullOrWhiteSpace(d.Title), d.Title, rec.Title)
                                    Dim rowTitle As String = If(deviceLabel.Length = 0, baseTitle,
                                        If(String.IsNullOrWhiteSpace(baseTitle), deviceLabel, deviceLabel & " - " & baseTitle))
                                    built.Add(New LiveRecentRow("dir:" & rec.BroadcastId,
                                                                rowTitle, LiveOpenFlow.HostOf(d.Url), d.Url, d, rec.BroadcastId))
                                End If
                            Next
                            directoryRows.Value = built
                        End If
                        session.Refresh()
                    Catch ex As OperationCanceledException
                    End Try
                End Function) With {.Glyph = "content.devices"})
        End If

        Dim save As Func(Of DraftValues, CancellationToken, Task(Of DraftResult)) =
            Async Function(values As DraftValues, token As CancellationToken) As Task(Of DraftResult)
                Dim rawText As String = If(values.Get(Of String)("input"), String.Empty).Trim()
                Dim descriptor As LiveBroadcastDescriptor = Nothing
                Dim broadcastId As String = Nothing
                If selectedRow.Value IsNot Nothing AndAlso selectedRow.Value.Descriptor IsNot Nothing AndAlso
                   String.Equals(rawText, selectedRow.Value.Url, StringComparison.Ordinal) Then
                    descriptor = selectedRow.Value.Descriptor
                    broadcastId = selectedRow.Value.BroadcastId
                Else
                    Dim request As LiveOpenRequest = LiveOpenFlow.Classify(rawText, values.Get(Of Boolean)("is-live"))
                    If request.Refusal IsNot Nothing Then Return DraftResult.Refused(request.Refusal, "input")
                    If request.OnDemandUrl IsNot Nothing Then
                        holder.Value = New LiveOpenAnswer(Nothing, request.OnDemandUrl, settingsRequested:=False)
                        Return DraftResult.Applied
                    End If
                    descriptor = request.Descriptor
                End If

                If Not String.IsNullOrEmpty(broadcastId) Then
                    Dim client As New ExchangeAgentClient()
                    Dim reply As ExchangeAgentReply = Await client.SendAsync(
                        ExchangeAgentPipe.BuildRequest(ExchangeAgentPipe.RequestGetBroadcast, Sub(o) o("broadcastId") = broadcastId),
                        4000, token).ConfigureAwait(True)
                    If Not reply.IsOk Then
                        Return DraftResult.Refused(LiveBroadcastMessages.ForReadStatus(LiveReadStatus.NotBroadcast), "input")
                    End If
                    Dim parsed As LiveBroadcastReadResult = LiveBroadcastRecords.ReadRecord(reply.DataJson)
                    If parsed.Status <> LiveReadStatus.Ok Then
                        Return DraftResult.Refused(LiveBroadcastMessages.ForReadStatus(parsed.Status), "input")
                    End If
                    descriptor = parsed.Descriptor
                    Dim sealError As String = Await LiveBroadcastRecords.PrepareAsync(descriptor, token).ConfigureAwait(True)
                    If sealError.Length > 0 Then
                        Return DraftResult.Refused(ConnectionDiagnosisLocalization.GetMessageText(ExchangeAgentPipe.ErrorMessage(sealError).Code), "input")
                    End If
                End If

                If descriptor IsNot Nothing Then store.Upsert(descriptor)
                holder.Value = New LiveOpenAnswer(descriptor, Nothing, settingsRequested:=False)
                Return DraftResult.Applied
            End Function

        Return New EditorDialog("live-open", Localization.T("Открыть live-трансляцию"), groups, save) With {
            .Width = DialogWidth.Wide,
            .Draft = draft,
            .SaveCaption = Localization.T("Подключиться"),
            .InitialFocus = "input",
            .Commands = commands.ToArray(),
            .HelpSurface = "live-broadcast"}
    End Function

    Friend Shared Function Open(owner As IWin32Window) As LiveOpenAnswer
        Dim holder As New StrongBox(Of LiveOpenAnswer)()
        Dim outcome As DialogOutcome = KitDialogHost.Show(owner, Editor(holder))
        If holder.Value IsNot Nothing AndAlso (outcome.IsAffirmative OrElse holder.Value.SettingsRequested) Then
            Return holder.Value
        End If
        Return New LiveOpenAnswer(Nothing, Nothing, settingsRequested:=False)
    End Function

End Class
#End If
