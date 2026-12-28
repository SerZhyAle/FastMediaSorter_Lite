#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>Per-window-open state for section T3 (selected picker item, single-step undo plan, single-row confirmation memory).</summary>
Friend NotInheritable Class ExternalControlAccessUiState
    Friend SelectedPickerId As String
    Friend UndoPlan As ExternalControlAccessChangePlan
    Friend RequestRefresh As Action
    Friend ReadOnly ConfirmedSingleRowKeys As New HashSet(Of String)(StringComparer.Ordinal)
End Class

''' <summary>Snapshot of T3 entries, controllers, settings, and verbs read from <see cref="ExternalControlPorts"/>.</summary>
Friend NotInheritable Class ExternalControlAccessSnapshot
    Friend EntriesById As New Dictionary(Of String, ExternalControlEntry)(StringComparer.Ordinal)
    Friend Slots As New List(Of ExternalControlDeviceSlot)()
    Friend SettingsByEntry As New Dictionary(Of String, RemoteControlSettings)(StringComparer.Ordinal)
    Friend Verbs As IReadOnlyList(Of RemoteControlVerbInfo) = Array.Empty(Of RemoteControlVerbInfo)()
End Class

''' <summary>Shared T3 command access table UI builder compiled by both the mainline Viewer and Share Manager.</summary>
Friend NotInheritable Class ExternalControlAccessTable

    Private Sub New()
    End Sub

    Private Shared Function W(key As String) As String
        Return ExternalControlWords.Text(key)
    End Function

    Friend Shared Function Capture(ports As ExternalControlPorts) As ExternalControlAccessSnapshot
        Dim snap As New ExternalControlAccessSnapshot()
        If ports Is Nothing Then Return snap
        snap.Verbs = If(ports.Verbs Is Nothing, Array.Empty(Of RemoteControlVerbInfo)(), ports.Verbs.Invoke())
        Dim entries As IReadOnlyList(Of ExternalControlEntry) = If(ports.Entries Is Nothing, Array.Empty(Of ExternalControlEntry)(), ports.Entries.Invoke())
        Dim showEntryName As Boolean = entries.Count > 1
        For Each e As ExternalControlEntry In entries
            If e Is Nothing Then Continue For
            snap.EntriesById(e.Id) = e
            snap.SettingsByEntry(e.Id) = If(e.ReadSettings Is Nothing, RemoteControlSettings.Off, If(e.ReadSettings.Invoke(), RemoteControlSettings.Off))
            Dim list As IReadOnlyList(Of ExternalControlController) = If(e.Controllers Is Nothing, Array.Empty(Of ExternalControlController)(), e.Controllers.Invoke())
            For Each d As ExternalControlController In list
                If d Is Nothing Then Continue For
                snap.Slots.Add(New ExternalControlDeviceSlot(e.Id, e.DisplayName, showEntryName, d))
            Next
        Next
        Return snap
    End Function

    Friend Shared Function AllowedCount(snap As ExternalControlAccessSnapshot) As Integer
        If snap Is Nothing Then Return 0
        Dim count As Integer = 0
        For Each s As ExternalControlDeviceSlot In snap.Slots
            Dim settings As RemoteControlSettings = Nothing
            snap.SettingsByEntry.TryGetValue(s.EntryId, settings)
            If ExternalControlModel.HoldsGrants(ExternalControlModel.GrantOf(settings, s.EntryId, s.Controller.DeviceId, s.Controller.KeyId)) Then
                count += 1
            End If
        Next
        Return count
    End Function

    Friend Shared Function BuildRows(ports As ExternalControlPorts,
                                     state As ExternalControlAccessUiState,
                                     readSnapshot As Func(Of ExternalControlAccessSnapshot),
                                     isSwitchOn As Boolean,
                                     supportsDrive As Boolean,
                                     resnap As Action) As SettingBase()
        If Not isSwitchOn Then
            state.UndoPlan = Nothing
            Return New SettingBase() {
                New InfoSetting(ExternalControlKeys.T3Off, String.Empty) With {
                    .Value = Function() W(ExternalControlKeys.T3Off)}}
        End If

        Dim initial As ExternalControlAccessSnapshot = readSnapshot.Invoke()
        If initial.Slots.Count = 0 Then
            state.UndoPlan = Nothing
            Dim emptyKey As String = ExternalControlKeys.T3EmptyKey(supportsDrive)
            Return New SettingBase() {
                New InfoSetting(emptyKey, String.Empty) With {
                    .Value = Function() W(emptyKey)}}
        End If

        state.SelectedPickerId = ExternalControlAccessModel.ResolveSelection(state.SelectedPickerId, initial.Slots, initial.SettingsByEntry, initial.Verbs)

        Dim rows As New List(Of SettingBase)()

        rows.Add(New ChoiceSetting(ExternalControlKeys.T3For, W(ExternalControlKeys.T3For)) With {
            .Style = ChoiceStyle.Radio,
            .Choices = Function() PickerChoices(readSnapshot.Invoke()),
            .Read = Function()
                        Dim s As ExternalControlAccessSnapshot = readSnapshot.Invoke()
                        state.SelectedPickerId = ExternalControlAccessModel.ResolveSelection(state.SelectedPickerId, s.Slots, s.SettingsByEntry, s.Verbs)
                        Return state.SelectedPickerId
                    End Function,
            .Write = Sub(v)
                         state.SelectedPickerId = v
                         state.RequestRefresh?.Invoke()
                     End Sub})

        rows.Add(New ActionSetting("t3-bulk", W(ExternalControlKeys.T3)) With {
            .SearchOnlyCaption = True,
            .Commands = BulkCommands(ports, state, readSnapshot, resnap)})

        If state.UndoPlan IsNot Nothing Then
            Dim undoCount As Integer = state.UndoPlan.ChangedLevelsCount
            rows.Add(New ActionSetting(ExternalControlKeys.BulkDone, ExternalControlWords.TextF(ExternalControlKeys.BulkDone, undoCount)) With {
                .Commands = New KitCommand() {
                    New KitCommand(ExternalControlKeys.Undo, W(ExternalControlKeys.Undo),
                        Function(c) UndoAsync(c.Session, state, readSnapshot, resnap)) With {.Glyph = "action.undo"}}})
        End If

        rows.Add(New ChoiceTableSetting("t3-table", String.Empty) With {
            .Read = Function() BuildTableData(ports, state, readSnapshot.Invoke()),
            .SelectCell = Function(sel) SelectTableCellAsync(sel, ports, state, readSnapshot, resnap)})

        Return rows.ToArray()
    End Function

    Private Shared Function PickerChoices(snap As ExternalControlAccessSnapshot) As ChoiceItem()
        Dim sumNew As ExternalControlDeviceSummary = ExternalControlAccessModel.SummarizeNewDevices(
            snap.EntriesById.Keys, snap.SettingsByEntry, snap.Verbs)
        Dim newWord As String = W(ExternalControlAccessModel.SummaryKey(sumNew))
        Dim items As New List(Of ChoiceItem) From {
            New ChoiceItem(ExternalControlAccessModel.AllDevicesPickerId,
                           ExternalControlWords.TextF(ExternalControlKeys.AllDevices, snap.Slots.Count)) With {
                .AutomationId = ExternalControlKeys.AllDevices},
            New ChoiceItem(ExternalControlAccessModel.NewDevicesPickerId,
                           W(ExternalControlKeys.NewDevices) & " - " & newWord) With {
                .AutomationId = ExternalControlKeys.NewDevices}}
        For i As Integer = 0 To snap.Slots.Count - 1
            Dim slot As ExternalControlDeviceSlot = snap.Slots(i)
            Dim settings As RemoteControlSettings = Nothing
            snap.SettingsByEntry.TryGetValue(slot.EntryId, settings)
            Dim grant As RemoteControlGrant = ExternalControlModel.GrantOf(settings, slot.EntryId, slot.Controller.DeviceId, slot.Controller.KeyId)
            Dim sumKind As ExternalControlDeviceSummary = ExternalControlAccessModel.SummarizeDevice(grant, snap.Verbs)
            Dim summaryWord As String = W(ExternalControlAccessModel.SummaryKey(sumKind))
            Dim caption As String = ExternalControlModel.DeviceCaption(slot.Controller)
            If slot.ShowEntryName AndAlso Not String.IsNullOrEmpty(slot.EntryDisplayName) Then
                caption &= " - " & slot.EntryDisplayName
            End If
            items.Add(New ChoiceItem(slot.PickerId, caption & " - " & summaryWord) With {
                .AutomationId = ExternalControlElementIds.Device(i + 1)})
        Next
        Return items.ToArray()
    End Function

    Private Shared Function BulkCommands(ports As ExternalControlPorts,
                                         state As ExternalControlAccessUiState,
                                         readSnapshot As Func(Of ExternalControlAccessSnapshot),
                                         resnap As Action) As KitCommand()
        Dim makeBulk As Func(Of String, String, String, ExternalControlBulkOperation, Boolean, KitCommand) =
            Function(id, caption, glyph, op, withConfirm)
                Dim cmd As New KitCommand(id, caption,
                    Function(c) RunBulkAsync(c.Session, op, ports, state, readSnapshot, resnap)) With {
                    .Glyph = glyph,
                    .CanRun = Function(c) PlanBulk(op, ports, state, readSnapshot.Invoke()).ChangedLevelsCount > 0}
                If withConfirm Then
                    cmd.Confirm = Function(c)
                                      Dim s As ExternalControlAccessSnapshot = readSnapshot.Invoke()
                                      Dim plan As ExternalControlAccessChangePlan = PlanBulk(op, ports, state, s)
                                      If plan.RaisedNonSafeRisks.Count = 0 AndAlso Not plan.IsBulkAllToAll Then Return Nothing
                                      Return ConfirmationForPlan(plan, s.Slots.Count, s.Verbs)
                                  End Function
                End If
                Return cmd
            End Function

        Dim copyCmd As KitCommand = makeBulk(ExternalControlKeys.BulkCopy, W(ExternalControlKeys.BulkCopy), "action.copy", ExternalControlBulkOperation.CopyToAll, True)
        copyCmd.Visible = Function()
                              Dim s As ExternalControlAccessSnapshot = readSnapshot.Invoke()
                              Dim pick As String = ExternalControlAccessModel.ResolveSelection(state.SelectedPickerId, s.Slots, s.SettingsByEntry, s.Verbs)
                              Return s.Slots.Count > 1 AndAlso
                                     Not String.Equals(pick, ExternalControlAccessModel.AllDevicesPickerId, StringComparison.Ordinal) AndAlso
                                     Not ExternalControlAccessModel.IsNewDevicesPick(pick)
                          End Function

        Dim allToAllCmd As KitCommand = makeBulk(ExternalControlKeys.BulkAllToAll, W(ExternalControlKeys.BulkAllToAll), "action.confirm", ExternalControlBulkOperation.AllowAllToAll, True)

        Return New KitCommand() {
            makeBulk(ExternalControlKeys.BulkNone, W(ExternalControlKeys.BulkNone), "action.cancel", ExternalControlBulkOperation.DenyAll, False),
            makeBulk(ExternalControlKeys.BulkSafe, W(ExternalControlKeys.BulkSafe), "status.ok", ExternalControlBulkOperation.SafeOnly, False),
            makeBulk(ExternalControlKeys.BulkAsk, W(ExternalControlKeys.BulkAsk), "app.help", ExternalControlBulkOperation.AskAll, False),
            makeBulk(ExternalControlKeys.BulkAlways, W(ExternalControlKeys.BulkAlways), "action.confirm", ExternalControlBulkOperation.AllowAll, True),
            copyCmd,
            allToAllCmd}
    End Function

    Private Shared Function PlanBulk(op As ExternalControlBulkOperation,
                                     ports As ExternalControlPorts,
                                     state As ExternalControlAccessUiState,
                                     snap As ExternalControlAccessSnapshot) As ExternalControlAccessChangePlan
        Dim groups As IReadOnlyList(Of ExternalControlCommandGroup) = BuildGroups(ports, snap.Verbs)
        Dim pick As String = ExternalControlAccessModel.ResolveSelection(state.SelectedPickerId, snap.Slots, snap.SettingsByEntry, snap.Verbs)
        Return ExternalControlAccessModel.PlanBulkOperation(op, pick, snap.Slots, snap.SettingsByEntry, snap.Verbs, groups, snap.EntriesById.Keys)
    End Function

    Private Shared Function RunBulkAsync(session As IPageSession,
                                         op As ExternalControlBulkOperation,
                                         ports As ExternalControlPorts,
                                         state As ExternalControlAccessUiState,
                                         readSnapshot As Func(Of ExternalControlAccessSnapshot),
                                         resnap As Action) As Task
        Dim snap As ExternalControlAccessSnapshot = readSnapshot.Invoke()
        Dim plan As ExternalControlAccessChangePlan = PlanBulk(op, ports, state, snap)
        If plan.ChangedLevelsCount = 0 Then Return RefreshSessionAsync(session)
        If CommitPlan(plan, snap, state, session, resnap) Then
            state.UndoPlan = If(plan.ShowsUndo, plan, Nothing)
        End If
        Return RefreshSessionAsync(session)
    End Function

    Private Shared Function UndoAsync(session As IPageSession,
                                      state As ExternalControlAccessUiState,
                                      readSnapshot As Func(Of ExternalControlAccessSnapshot),
                                      resnap As Action) As Task
        Dim undoPlan As ExternalControlAccessChangePlan = state.UndoPlan
        If undoPlan Is Nothing Then Return RefreshSessionAsync(session)
        Dim snap As ExternalControlAccessSnapshot = readSnapshot.Invoke()
        Dim rollbackPlan As New ExternalControlAccessChangePlan(
            undoPlan.NextByEntry, undoPlan.PreviousByEntry, undoPlan.ChangedLevelsCount,
            Array.Empty(Of RemoteControlRisk)(), False, False, String.Empty, String.Empty, String.Empty, Nothing,
            isBulkAllToAll:=undoPlan.IsBulkAllToAll, isNewDevicesTarget:=undoPlan.IsNewDevicesTarget,
            templateChangedEntries:=undoPlan.TemplateChangedEntries)
        If CommitPlan(rollbackPlan, snap, state, session, resnap) Then
            state.UndoPlan = Nothing
        End If
        Return RefreshSessionAsync(session)
    End Function

    Private Shared Function BuildTableData(ports As ExternalControlPorts,
                                           state As ExternalControlAccessUiState,
                                           snap As ExternalControlAccessSnapshot) As ChoiceTableData
        Dim groups As IReadOnlyList(Of ExternalControlCommandGroup) = BuildGroups(ports, snap.Verbs)
        Dim pick As String = ExternalControlAccessModel.ResolveSelection(state.SelectedPickerId, snap.Slots, snap.SettingsByEntry, snap.Verbs)
        Dim targets As IReadOnlyList(Of ExternalControlDeviceSlot) = ExternalControlAccessModel.TargetSlots(pick, snap.Slots)
        Dim mixedWord As String = W(ExternalControlKeys.Mixed)
        Dim asksHereWord As String = W(ExternalControlKeys.AsksHere)

        Dim tableGroups As New List(Of ChoiceTableGroup)(groups.Count)
        For Each grp As ExternalControlCommandGroup In groups
            Dim grpState As ExternalControlRowState = ExternalControlAccessModel.GroupState(pick, grp, targets, snap.EntriesById.Keys, snap.SettingsByEntry, snap.Verbs)
            Dim tableRows As New List(Of ChoiceTableRow)(grp.Rows.Count)
            For Each r As ExternalControlCommandRow In grp.Rows
                Dim rState As ExternalControlRowState = ExternalControlAccessModel.RowState(pick, r, targets, snap.EntriesById.Keys, snap.SettingsByEntry, snap.Verbs)
                tableRows.Add(New ChoiceTableRow(r.RowId, r.Caption) With {
                    .Description = If(r.IsDeviceConfirm, asksHereWord, Nothing),
                    .Badge = If(rState.IsMixed, mixedWord, Nothing),
                    .BadgeTone = Tone.Warning,
                    .SelectedColumnId = rState.SelectedColumnId,
                    .UnavailableColumns = If(r.IsDeviceConfirm, New String() {ExternalControlAccessModel.ColAlwaysId}, Nothing),
                    .AutomationId = ExternalControlElementIds.Row(r.RowId),
                    .CellIdPrefix = ExternalControlElementIds.CellPrefix(r.RowId)})
            Next
            tableGroups.Add(New ChoiceTableGroup(grp.ClassKey, W(grp.ClassKey)) With {
                .SelectedColumnId = grpState.SelectedColumnId,
                .Badge = If(grpState.IsMixed, mixedWord, Nothing),
                .BadgeTone = Tone.Warning,
                .UnavailableColumns = If(grp.AllDeviceConfirm, New String() {ExternalControlAccessModel.ColAlwaysId}, Nothing),
                .AutomationId = grp.ClassKey,
                .CellIdPrefix = ExternalControlElementIds.ClassCellPrefix(grp.ClassKey),
                .Rows = tableRows.ToArray()})
        Next

        Return New ChoiceTableData With {
            .CaptionHeading = W(ExternalControlKeys.ColCommand),
            .CaptionHeadingAutomationId = ExternalControlKeys.ColCommand,
            .Columns = New ChoiceTableColumn() {
                New ChoiceTableColumn(ExternalControlAccessModel.ColNoneId, W(ExternalControlKeys.ColNone), W(ExternalControlKeys.NoAccess)) With {.AutomationId = ExternalControlKeys.ColNone},
                New ChoiceTableColumn(ExternalControlAccessModel.ColAskId, W(ExternalControlKeys.ColAsk), W(ExternalControlKeys.Ask)) With {.AutomationId = ExternalControlKeys.ColAsk},
                New ChoiceTableColumn(ExternalControlAccessModel.ColAlwaysId, W(ExternalControlKeys.ColAlways), W(ExternalControlKeys.Always)) With {.AutomationId = ExternalControlKeys.ColAlways}},
            .Groups = tableGroups.ToArray()}
    End Function

    Private Shared Async Function SelectTableCellAsync(sel As ChoiceTableSelection,
                                                       ports As ExternalControlPorts,
                                                       state As ExternalControlAccessUiState,
                                                       readSnapshot As Func(Of ExternalControlAccessSnapshot),
                                                       resnap As Action) As Task
        If sel Is Nothing Then Return
        Dim snap As ExternalControlAccessSnapshot = readSnapshot.Invoke()
        Dim groups As IReadOnlyList(Of ExternalControlCommandGroup) = BuildGroups(ports, snap.Verbs)
        Dim pick As String = ExternalControlAccessModel.ResolveSelection(state.SelectedPickerId, snap.Slots, snap.SettingsByEntry, snap.Verbs)

        Dim grp As ExternalControlCommandGroup = groups.FirstOrDefault(Function(g) String.Equals(g.ClassKey, sel.GroupId, StringComparison.Ordinal))
        If grp Is Nothing Then Return

        Dim plan As ExternalControlAccessChangePlan
        If sel.IsGroup Then
            plan = ExternalControlAccessModel.PlanGroupChange(grp, sel.ColumnId, pick, snap.Slots, snap.SettingsByEntry, snap.Verbs, groups, snap.EntriesById.Keys)
        Else
            Dim row As ExternalControlCommandRow = grp.Rows.FirstOrDefault(Function(r) String.Equals(r.RowId, sel.RowId, StringComparison.Ordinal))
            If row Is Nothing Then Return
            plan = ExternalControlAccessModel.PlanRowChange(row, sel.ColumnId, pick, snap.Slots, snap.SettingsByEntry, snap.Verbs, groups, snap.EntriesById.Keys)
        End If

        If plan.ChangedLevelsCount = 0 Then Return

        If plan.RaisedNonSafeRisks.Count > 0 Then
            Dim isSingleRowSingleDevice As Boolean = Not sel.IsGroup AndAlso Not plan.IsMultiCommandOrMultiDevice AndAlso Not plan.IsNewDevicesTarget AndAlso plan.SingleRisk.HasValue
            Dim singleKey As String = If(isSingleRowSingleDevice,
                plan.SingleDeviceEntryId & "|" & plan.SingleDeviceId & "|" & CInt(plan.SingleRisk.Value).ToString(CultureInfo.InvariantCulture),
                String.Empty)
            Dim alreadyConfirmed As Boolean = isSingleRowSingleDevice AndAlso state.ConfirmedSingleRowKeys.Contains(singleKey)
            If Not alreadyConfirmed Then
                If sel.Session Is Nothing Then Return
                Dim question As QuestionDialog = ConfirmationForPlan(plan, snap.Slots.Count, snap.Verbs)
                Dim outcome As DialogOutcome = Await sel.Session.ShowAsync(question)
                If outcome Is Nothing OrElse Not String.Equals(outcome.AnswerId, "always", StringComparison.Ordinal) Then
                    Return
                End If
                If isSingleRowSingleDevice Then state.ConfirmedSingleRowKeys.Add(singleKey)
            End If
        End If

        If CommitPlan(plan, snap, state, sel.Session, resnap) Then
            state.UndoPlan = If(plan.ShowsUndo, plan, Nothing)
        End If
        Await RefreshSessionAsync(sel.Session)
    End Function

    Private Shared Function BuildGroups(ports As ExternalControlPorts, verbs As IReadOnlyList(Of RemoteControlVerbInfo)) As IReadOnlyList(Of ExternalControlCommandGroup)
        Dim summaryOf As Func(Of String, String) = If(ports IsNot Nothing, ports.VerbSummary, Nothing)
        Return ExternalControlAccessModel.BuildGroups(verbs, summaryOf, W(ExternalControlKeys.RowBasics))
    End Function

    Private Shared Function ConfirmationForPlan(plan As ExternalControlAccessChangePlan, totalSlotCount As Integer,
                                                Optional verbs As IReadOnlyList(Of RemoteControlVerbInfo) = Nothing) As QuestionDialog
        Dim classNames As New List(Of String)(plan.RaisedNonSafeRisks.Count)
        For Each r As RemoteControlRisk In plan.RaisedNonSafeRisks
            classNames.Add(ExternalControlWords.ClassName(r))
        Next
        If plan.IsBulkAllToAll Then
            If classNames.Count = 0 AndAlso verbs IsNot Nothing Then
                Dim present As New HashSet(Of RemoteControlRisk)()
                For Each v As RemoteControlVerbInfo In verbs
                    If v IsNot Nothing AndAlso v.Risk <> RemoteControlRisk.Safe Then
                        present.Add(v.Risk)
                    End If
                Next
                For Each r As RemoteControlRisk In RemoteControlRisks.All
                    If present.Contains(r) Then classNames.Add(ExternalControlWords.ClassName(r))
                Next
            End If
            Return ExternalControlDialogs.BulkAllToAllQuestion(classNames.AsReadOnly())
        End If
        If plan.IsNewDevicesTarget Then
            Return ExternalControlDialogs.BulkAlwaysQuestion(W(ExternalControlKeys.NewDevices), classNames.AsReadOnly())
        End If
        If Not plan.IsMultiCommandOrMultiDevice AndAlso plan.RaisedNonSafeRisks.Count = 1 Then
            Return ExternalControlDialogs.AlwaysQuestion(plan.SingleDeviceName)
        End If
        Dim who As String = If(String.IsNullOrEmpty(plan.SingleDeviceName),
                               ExternalControlWords.TextF(ExternalControlKeys.AllDevices, totalSlotCount),
                               plan.SingleDeviceName)
        Return ExternalControlDialogs.BulkAlwaysQuestion(who, classNames.AsReadOnly())
    End Function

    Private NotInheritable Class EntryCommitItem
        Friend ReadOnly EntryId As String
        Friend ReadOnly Entry As ExternalControlEntry
        Friend ReadOnly Prev As RemoteControlSettings
        Friend ReadOnly Desired As RemoteControlSettings
        Friend ReadOnly ChangedDeviceIds As HashSet(Of String)
        Friend ReadOnly TemplateChanged As Boolean
        Friend ReadOnly KnownSlots As List(Of KeyValuePair(Of String, String))

        Friend Sub New(entryId As String, entry As ExternalControlEntry, prev As RemoteControlSettings,
                       desired As RemoteControlSettings, changedDeviceIds As HashSet(Of String),
                       templateChanged As Boolean, knownSlots As List(Of KeyValuePair(Of String, String)))
            Me.EntryId = entryId
            Me.Entry = entry
            Me.Prev = prev
            Me.Desired = desired
            Me.ChangedDeviceIds = changedDeviceIds
            Me.TemplateChanged = templateChanged
            Me.KnownSlots = knownSlots
        End Sub
    End Class

    Private Shared Function CommitPlan(plan As ExternalControlAccessChangePlan,
                                       snap As ExternalControlAccessSnapshot,
                                       state As ExternalControlAccessUiState,
                                       session As IPageSession,
                                       resnap As Action) As Boolean
        If plan Is Nothing OrElse plan.NextByEntry.Count = 0 Then Return False

        Dim templateChangedSet As New HashSet(Of String)(plan.TemplateChangedEntries, StringComparer.Ordinal)
        Dim bucketOrder As New List(Of String)()
        Dim buckets As New Dictionary(Of String, List(Of EntryCommitItem))(StringComparer.Ordinal)

        ' Ensure every controller being granted or widened is still listed with its presented key before writing anything.
        For Each pair As KeyValuePair(Of String, RemoteControlSettings) In plan.NextByEntry
            Dim entryId As String = pair.Key
            Dim desired As RemoteControlSettings = pair.Value
            Dim prev As RemoteControlSettings = Nothing
            plan.PreviousByEntry.TryGetValue(entryId, prev)
            Dim entry As ExternalControlEntry = Nothing
            If Not snap.EntriesById.TryGetValue(entryId, entry) OrElse entry.UpdateSettings Is Nothing Then
                SaveFailedNotice(session)
                Return False
            End If
            Dim liveControllers As IReadOnlyList(Of ExternalControlController) =
                If(entry.Controllers Is Nothing, Array.Empty(Of ExternalControlController)(), entry.Controllers.Invoke())

            Dim changedIds As New HashSet(Of String)(StringComparer.Ordinal)
            Dim knownSlots As New List(Of KeyValuePair(Of String, String))()
            For Each s As ExternalControlDeviceSlot In snap.Slots
                If Not String.Equals(s.EntryId, entryId, StringComparison.Ordinal) Then Continue For
                If Not String.IsNullOrEmpty(s.Controller.DeviceId) AndAlso Not String.IsNullOrEmpty(s.Controller.KeyId) Then
                    knownSlots.Add(New KeyValuePair(Of String, String)(s.Controller.DeviceId, s.Controller.KeyId))
                End If
                Dim beforeGrant As RemoteControlGrant = If(prev Is Nothing, Nothing, prev.Controller(entryId, s.Controller.DeviceId))
                Dim afterGrant As RemoteControlGrant = If(desired Is Nothing, Nothing, desired.Controller(entryId, s.Controller.DeviceId))
                If Not Object.ReferenceEquals(beforeGrant, afterGrant) Then
                    changedIds.Add(s.Controller.DeviceId)
                    If afterGrant IsNot Nothing AndAlso Not ExternalControlModel.StillListed(liveControllers, s.Controller.DeviceId, s.Controller.KeyId) Then
                        SaveFailedNotice(session)
                        Return False
                    End If
                End If
            Next
            If prev IsNot Nothing Then
                For Each g As RemoteControlGrant In prev.Controllers(entryId)
                    Dim afterGrant As RemoteControlGrant = If(desired Is Nothing, Nothing, desired.Controller(entryId, g.DeviceId))
                    If Not Object.ReferenceEquals(g, afterGrant) Then changedIds.Add(g.DeviceId)
                Next
            End If
            If desired IsNot Nothing Then
                For Each g As RemoteControlGrant In desired.Controllers(entryId)
                    Dim beforeGrant As RemoteControlGrant = If(prev Is Nothing, Nothing, prev.Controller(entryId, g.DeviceId))
                    If Not Object.ReferenceEquals(beforeGrant, g) Then changedIds.Add(g.DeviceId)
                Next
            End If

            Dim tplChanged As Boolean = templateChangedSet.Contains(entryId)
            If changedIds.Count = 0 AndAlso Not tplChanged Then Continue For

            Dim bucketKey As String = If(String.IsNullOrEmpty(entry.StorageGroup), "solo:" & entryId, "group:" & entry.StorageGroup)
            Dim bucket As List(Of EntryCommitItem) = Nothing
            If Not buckets.TryGetValue(bucketKey, bucket) Then
                bucket = New List(Of EntryCommitItem)()
                buckets(bucketKey) = bucket
                bucketOrder.Add(bucketKey)
            End If
            bucket.Add(New EntryCommitItem(entryId, entry, If(prev, RemoteControlSettings.Off), If(desired, RemoteControlSettings.Off), changedIds, tplChanged, knownSlots))
        Next

        If bucketOrder.Count = 0 Then Return False

        Dim committed As New List(Of List(Of EntryCommitItem))()
        For Each bucketKey As String In bucketOrder
            Dim bucket As List(Of EntryCommitItem) = buckets(bucketKey)
            Dim writer As Func(Of Func(Of RemoteControlSettings, RemoteControlSettings), Boolean) = bucket(0).Entry.UpdateSettings
            Dim saved As Boolean = writer.Invoke(Function(current) ApplyBucketChanges(current, bucket, isRollback:=False))
            If Not saved Then
                Dim rollbackOk As Boolean = True
                For i As Integer = committed.Count - 1 To 0 Step -1
                    Dim rollBucket As List(Of EntryCommitItem) = committed(i)
                    Dim rollWriter As Func(Of Func(Of RemoteControlSettings, RemoteControlSettings), Boolean) = rollBucket(0).Entry.UpdateSettings
                    If Not rollWriter.Invoke(Function(current) ApplyBucketChanges(current, rollBucket, isRollback:=True)) Then
                        rollbackOk = False
                        AppFileLogger.WriteLine("External control page: rollback failed after save failure.")
                    End If
                Next
                If Not rollbackOk AndAlso state IsNot Nothing Then
                    state.UndoPlan = Nothing
                End If
                resnap?.Invoke()
                SaveFailedNotice(session)
                Return False
            End If
            committed.Add(bucket)
        Next

        resnap?.Invoke()
        Return True
    End Function

    ''' <summary>Applies all entry changes (controllers, template, and known-device snapshot for newly armed templates) inside one atomic transform.</summary>
    Private Shared Function ApplyBucketChanges(current As RemoteControlSettings,
                                                 bucket As IReadOnlyList(Of EntryCommitItem),
                                                 isRollback As Boolean) As RemoteControlSettings
        Dim nextSettings As RemoteControlSettings = If(current, RemoteControlSettings.Off)
        For Each item As EntryCommitItem In bucket
            Dim target As RemoteControlSettings = If(isRollback, item.Prev, item.Desired)
            For Each deviceId As String In item.ChangedDeviceIds
                Dim targetGrant As RemoteControlGrant = target.Controller(item.EntryId, deviceId)
                If targetGrant Is Nothing Then
                    nextSettings = nextSettings.WithoutController(item.EntryId, deviceId)
                Else
                    nextSettings = nextSettings.WithController(item.EntryId, targetGrant)
                End If
            Next
            If item.TemplateChanged Then
                Dim targetTpl As RemoteControlGrant = target.NewDeviceTemplate(item.EntryId)
                nextSettings = nextSettings.WithNewDeviceTemplate(item.EntryId, targetTpl)
                If Not isRollback AndAlso targetTpl IsNot Nothing AndAlso targetTpl.HasAnyGrant() AndAlso item.KnownSlots.Count > 0 Then
                    nextSettings = nextSettings.WithKnownDevices(item.EntryId, item.KnownSlots)
                End If
            End If
        Next
        Return nextSettings
    End Function

    Private Shared Sub SaveFailedNotice(session As IPageSession)
        AppFileLogger.WriteLine("External control page: a setting change was not saved.")
        session?.Notify(W(ExternalControlKeys.SaveFailed), Tone.Danger)
    End Sub

    Private Shared Function RefreshSessionAsync(session As IPageSession) As Task
        If session Is Nothing Then Return Task.CompletedTask
        Return session.RefreshAsync()
    End Function

End Class
#End If
