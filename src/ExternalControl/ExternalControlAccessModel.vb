#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Linq

' FMSWIN-0775: pure model of section T3 "Who can control this device" as one command access table
' (REMOTE-CONTROL 0.19 rule 9, WINDOW.md 0.19 section 4 T3). No UI, no Localization, no I/O.

Public Enum ExternalControlDeviceSummary
    None = 0
    Safe = 1
    All = 2
    Custom = 3
End Enum

Public Enum ExternalControlBulkOperation
    DenyAll = 0
    SafeOnly = 1
    AskAll = 2
    AllowAll = 3
    CopyToAll = 4
    AllowAllToAll = 5
End Enum

''' <summary>One candidate device row in the T3 picker (bound to one entry/carrier scope).</summary>
Public NotInheritable Class ExternalControlDeviceSlot

    Public ReadOnly Property EntryId As String
    Public ReadOnly Property EntryDisplayName As String
    Public ReadOnly Property ShowEntryName As Boolean
    Public ReadOnly Property Controller As ExternalControlController
    Public ReadOnly Property PickerId As String

    Public Sub New(entryId As String, entryDisplayName As String, showEntryName As Boolean, controller As ExternalControlController)
        If controller Is Nothing Then Throw New ArgumentNullException(NameOf(controller))
        Me.EntryId = If(entryId, String.Empty)
        Me.EntryDisplayName = If(entryDisplayName, String.Empty)
        Me.ShowEntryName = showEntryName
        Me.Controller = controller
        Me.PickerId = ExternalControlRowIds.Device(Me.EntryId, controller.DeviceId)
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(ExternalControlDeviceSlot)
    End Function

End Class

''' <summary>One command row in the T3 table (the four base verbs share <c>row-basics</c>).</summary>
Public NotInheritable Class ExternalControlCommandRow

    Public ReadOnly Property RowId As String
    Public ReadOnly Property Risk As RemoteControlRisk
    Public ReadOnly Property Caption As String
    Public ReadOnly Property Verbs As IReadOnlyList(Of RemoteControlVerbInfo)
    Public ReadOnly Property IsBasics As Boolean
    Public ReadOnly Property IsDeviceConfirm As Boolean

    Public Sub New(rowId As String, risk As RemoteControlRisk, caption As String,
                   verbs As IEnumerable(Of RemoteControlVerbInfo), isBasics As Boolean, isDeviceConfirm As Boolean)
        Me.RowId = If(rowId, String.Empty)
        Me.Risk = risk
        Me.Caption = If(caption, String.Empty)
        Me.Verbs = New List(Of RemoteControlVerbInfo)(If(verbs, Enumerable.Empty(Of RemoteControlVerbInfo)())).AsReadOnly()
        Me.IsBasics = isBasics
        Me.IsDeviceConfirm = isDeviceConfirm
    End Sub

    Public Overrides Function ToString() As String
        Return RowId
    End Function

End Class

''' <summary>One risk-class group of rows in the T3 table.</summary>
Public NotInheritable Class ExternalControlCommandGroup

    Public ReadOnly Property Risk As RemoteControlRisk
    Public ReadOnly Property ClassKey As String
    Public ReadOnly Property Rows As IReadOnlyList(Of ExternalControlCommandRow)
    Public ReadOnly Property AllDeviceConfirm As Boolean

    Public Sub New(risk As RemoteControlRisk, rows As IEnumerable(Of ExternalControlCommandRow))
        Me.Risk = risk
        Me.ClassKey = ExternalControlKeys.ClassKey(risk)
        Dim list As New List(Of ExternalControlCommandRow)(If(rows, Enumerable.Empty(Of ExternalControlCommandRow)()))
        Me.Rows = list.AsReadOnly()
        Me.AllDeviceConfirm = list.Count > 0 AndAlso list.All(Function(r) r.IsDeviceConfirm)
    End Sub

    Public Overrides Function ToString() As String
        Return ClassKey
    End Function

End Class

''' <summary>Selection mark and mixed-state flag for one table row or group row.</summary>
Public NotInheritable Class ExternalControlRowState

    Public ReadOnly Property SelectedColumnId As String
    Public ReadOnly Property IsMixed As Boolean

    Public Sub New(selectedColumnId As String, isMixed As Boolean)
        Me.SelectedColumnId = selectedColumnId
        Me.IsMixed = isMixed
    End Sub

End Class

''' <summary>Result of planning a single-row, group-row, or bulk T3 access change with exact undo and confirmation facts.</summary>
Public NotInheritable Class ExternalControlAccessChangePlan

    Public ReadOnly Property PreviousByEntry As IReadOnlyDictionary(Of String, RemoteControlSettings)
    Public ReadOnly Property NextByEntry As IReadOnlyDictionary(Of String, RemoteControlSettings)
    Public ReadOnly Property ChangedLevelsCount As Integer
    Public ReadOnly Property RaisedNonSafeRisks As IReadOnlyList(Of RemoteControlRisk)
    Public ReadOnly Property ShowsUndo As Boolean
    Public ReadOnly Property IsMultiCommandOrMultiDevice As Boolean
    Public ReadOnly Property SingleDeviceName As String
    Public ReadOnly Property SingleDeviceEntryId As String
    Public ReadOnly Property SingleDeviceId As String
    Public ReadOnly Property SingleRisk As RemoteControlRisk?
    Public ReadOnly Property IsBulkAllToAll As Boolean
    Public ReadOnly Property IsNewDevicesTarget As Boolean
    Public ReadOnly Property TemplateChangedEntries As IReadOnlyCollection(Of String)

    Public Sub New(previousByEntry As IReadOnlyDictionary(Of String, RemoteControlSettings),
                   nextByEntry As IReadOnlyDictionary(Of String, RemoteControlSettings),
                   changedLevelsCount As Integer,
                   raisedNonSafeRisks As IReadOnlyList(Of RemoteControlRisk),
                   showsUndo As Boolean,
                   isMultiCommandOrMultiDevice As Boolean,
                   singleDeviceName As String,
                   singleDeviceEntryId As String,
                   singleDeviceId As String,
                   singleRisk As RemoteControlRisk?,
                   Optional isBulkAllToAll As Boolean = False,
                   Optional isNewDevicesTarget As Boolean = False,
                   Optional templateChangedEntries As IEnumerable(Of String) = Nothing)
        Me.PreviousByEntry = previousByEntry
        Me.NextByEntry = nextByEntry
        Me.ChangedLevelsCount = changedLevelsCount
        Me.RaisedNonSafeRisks = raisedNonSafeRisks
        Me.ShowsUndo = showsUndo
        Me.IsMultiCommandOrMultiDevice = isMultiCommandOrMultiDevice
        Me.SingleDeviceName = If(singleDeviceName, String.Empty)
        Me.SingleDeviceEntryId = If(singleDeviceEntryId, String.Empty)
        Me.SingleDeviceId = If(singleDeviceId, String.Empty)
        Me.SingleRisk = singleRisk
        Me.IsBulkAllToAll = isBulkAllToAll
        Me.IsNewDevicesTarget = isNewDevicesTarget
        Me.TemplateChangedEntries = New List(Of String)(If(templateChangedEntries, Enumerable.Empty(Of String)())).AsReadOnly()
    End Sub

End Class

Public NotInheritable Class ExternalControlAccessModel

    Public Const AllDevicesPickerId As String = "all"
    Public Const NewDevicesPickerId As String = "new-devices"
    Public Const BasicsRowId As String = "row-basics"

    Public Shared Function IsNewDevicesPick(selectedPickerId As String) As Boolean
        Return String.Equals(selectedPickerId, NewDevicesPickerId, StringComparison.Ordinal)
    End Function
    Public Const ColNoneId As String = "none"
    Public Const ColAskId As String = "ask"
    Public Const ColAlwaysId As String = "always"

    Private Sub New()
    End Sub

    Public Shared Function SummaryKey(kind As ExternalControlDeviceSummary) As String
        Select Case kind
            Case ExternalControlDeviceSummary.Safe : Return ExternalControlKeys.SumSafe
            Case ExternalControlDeviceSummary.All : Return ExternalControlKeys.SumAll
            Case ExternalControlDeviceSummary.Custom : Return ExternalControlKeys.SumCustom
            Case Else : Return ExternalControlKeys.SumNone
        End Select
    End Function

    Public Shared Function ColumnIdFor(level As RemoteControlGrantLevel) As String
        Select Case level
            Case RemoteControlGrantLevel.Ask : Return ColAskId
            Case RemoteControlGrantLevel.Always : Return ColAlwaysId
            Case Else : Return ColNoneId
        End Select
    End Function

    Public Shared Function LevelForColumn(columnId As String) As RemoteControlGrantLevel
        Select Case columnId
            Case ColAskId : Return RemoteControlGrantLevel.Ask
            Case ColAlwaysId : Return RemoteControlGrantLevel.Always
            Case Else : Return RemoteControlGrantLevel.NoAccess
        End Select
    End Function

    ''' <summary>Groups remote commands in fixed risk order with <c>row-basics</c> first in Safe and empty classes omitted.</summary>
    Public Shared Function BuildGroups(verbs As IEnumerable(Of RemoteControlVerbInfo),
                                       summaryOf As Func(Of String, String),
                                       basicsCaption As String) As IReadOnlyList(Of ExternalControlCommandGroup)
        Dim list As List(Of RemoteControlVerbInfo) = NormalizeVerbs(verbs)
        Dim groups As New List(Of ExternalControlCommandGroup)()
        For Each risk As RemoteControlRisk In RemoteControlRisks.All
            Dim inRisk As List(Of RemoteControlVerbInfo) = list.Where(Function(v) v.Risk = risk).OrderBy(Function(v) v.Name, StringComparer.Ordinal).ToList()
            If inRisk.Count = 0 Then Continue For

            Dim rows As New List(Of ExternalControlCommandRow)()
            If risk = RemoteControlRisk.Safe Then
                Dim baseList As New List(Of RemoteControlVerbInfo)()
                Dim nonBase As New List(Of RemoteControlVerbInfo)()
                For Each v As RemoteControlVerbInfo In inRisk
                    If RemoteControlBaseVerbs.IsBaseVerb(v.Name) Then
                        baseList.Add(v)
                    Else
                        nonBase.Add(v)
                    End If
                Next
                If baseList.Count > 0 Then
                    Dim cap As String = If(String.IsNullOrEmpty(basicsCaption), BasicsRowId, basicsCaption)
                    rows.Add(New ExternalControlCommandRow(BasicsRowId, risk, cap, baseList, True, False))
                End If
                For Each v As RemoteControlVerbInfo In nonBase
                    rows.Add(SingleVerbRow(v, summaryOf))
                Next
            Else
                For Each v As RemoteControlVerbInfo In inRisk
                    rows.Add(SingleVerbRow(v, summaryOf))
                Next
            End If

            If rows.Count > 0 Then groups.Add(New ExternalControlCommandGroup(risk, rows))
        Next
        Return groups.AsReadOnly()
    End Function

    Private Shared Function SingleVerbRow(v As RemoteControlVerbInfo, summaryOf As Func(Of String, String)) As ExternalControlCommandRow
        Dim summary As String = If(summaryOf Is Nothing, v.Name, summaryOf.Invoke(v.Name))
        If String.IsNullOrEmpty(summary) Then summary = v.Name
        Dim isDevice As Boolean = v.Confirm = RemoteControlConfirm.Device
        Return New ExternalControlCommandRow(v.Name.Replace(" "c, "-"c), v.Risk, summary, New RemoteControlVerbInfo() {v}, False, isDevice)
    End Function

    ''' <summary>Summarizes one controller device's effective access across all remote commands.</summary>
    Public Shared Function SummarizeDevice(grant As RemoteControlGrant, verbs As IEnumerable(Of RemoteControlVerbInfo)) As ExternalControlDeviceSummary
        Dim list As List(Of RemoteControlVerbInfo) = NormalizeVerbs(verbs)
        If list.Count = 0 OrElse grant Is Nothing Then Return ExternalControlDeviceSummary.None

        Dim allNone As Boolean = True
        Dim safeOnly As Boolean = True
        Dim allMax As Boolean = True

        For Each v As RemoteControlVerbInfo In list
            Dim lvl As RemoteControlGrantLevel = grant.LevelFor(v, list)
            Dim maxLvl As RemoteControlGrantLevel = RemoteControlGrantLevels.ClampFor(v.Confirm, RemoteControlGrantLevel.Always)
            If lvl <> RemoteControlGrantLevel.NoAccess Then allNone = False
            If lvl <> maxLvl Then allMax = False
            If v.Risk = RemoteControlRisk.Safe Then
                If lvl <> maxLvl Then safeOnly = False
            Else
                If lvl <> RemoteControlGrantLevel.NoAccess Then safeOnly = False
            End If
        Next

        If allNone Then Return ExternalControlDeviceSummary.None
        If safeOnly Then Return ExternalControlDeviceSummary.Safe
        If allMax Then Return ExternalControlDeviceSummary.All
        Return ExternalControlDeviceSummary.Custom
    End Function

    ''' <summary>Summarizes the local <c>new-devices</c> template across the active entries; returns Custom when entries diverge.</summary>
    Public Shared Function SummarizeNewDevices(entryIds As IEnumerable(Of String),
                                               settingsByEntry As IReadOnlyDictionary(Of String, RemoteControlSettings),
                                               verbs As IEnumerable(Of RemoteControlVerbInfo)) As ExternalControlDeviceSummary
        Dim list As List(Of RemoteControlVerbInfo) = NormalizeVerbs(verbs)
        Dim ids As List(Of String) = NormalizeEntryIds(entryIds)
        If list.Count = 0 OrElse ids.Count = 0 Then Return ExternalControlDeviceSummary.None

        Dim firstTpl As RemoteControlGrant = TemplateOf(ids(0), settingsByEntry)
        Dim firstSummary As ExternalControlDeviceSummary = SummarizeDevice(firstTpl, list)
        For i As Integer = 1 To ids.Count - 1
            Dim otherTpl As RemoteControlGrant = TemplateOf(ids(i), settingsByEntry)
            For Each v As RemoteControlVerbInfo In list
                Dim l1 As RemoteControlGrantLevel = If(firstTpl Is Nothing, RemoteControlGrantLevel.NoAccess, firstTpl.LevelFor(v, list))
                Dim l2 As RemoteControlGrantLevel = If(otherTpl Is Nothing, RemoteControlGrantLevel.NoAccess, otherTpl.LevelFor(v, list))
                If l1 <> l2 Then Return ExternalControlDeviceSummary.Custom
            Next
        Next
        Return firstSummary
    End Function

    ''' <summary>WINDOW.md T3: opens on <c>all-devices</c> when no device is allowed yet, otherwise on the first allowed device;
    ''' keeps the person's current pick (<c>all-devices</c>, <c>new-devices</c>, or a listed device) while it remains valid.</summary>
    Public Shared Function ResolveSelection(currentPick As String,
                                            slots As IReadOnlyList(Of ExternalControlDeviceSlot),
                                            settingsByEntry As IReadOnlyDictionary(Of String, RemoteControlSettings),
                                            verbs As IEnumerable(Of RemoteControlVerbInfo)) As String
        If String.Equals(currentPick, NewDevicesPickerId, StringComparison.Ordinal) Then Return NewDevicesPickerId
        If slots Is Nothing OrElse slots.Count = 0 Then Return AllDevicesPickerId
        If String.Equals(currentPick, AllDevicesPickerId, StringComparison.Ordinal) Then Return AllDevicesPickerId
        If Not String.IsNullOrEmpty(currentPick) Then
            For Each s As ExternalControlDeviceSlot In slots
                If String.Equals(s.PickerId, currentPick, StringComparison.Ordinal) Then Return currentPick
            Next
        End If
        Dim list As List(Of RemoteControlVerbInfo) = NormalizeVerbs(verbs)
        For Each s As ExternalControlDeviceSlot In slots
            If SummarizeDevice(GrantOf(s, settingsByEntry), list) <> ExternalControlDeviceSummary.None Then
                Return s.PickerId
            End If
        Next
        Return AllDevicesPickerId
    End Function

    Public Shared Function TargetSlots(selectedPickerId As String, slots As IReadOnlyList(Of ExternalControlDeviceSlot)) As IReadOnlyList(Of ExternalControlDeviceSlot)
        If slots Is Nothing OrElse slots.Count = 0 Then Return Array.Empty(Of ExternalControlDeviceSlot)()
        If String.Equals(selectedPickerId, AllDevicesPickerId, StringComparison.Ordinal) Then Return slots
        For Each s As ExternalControlDeviceSlot In slots
            If String.Equals(s.PickerId, selectedPickerId, StringComparison.Ordinal) Then
                Return New ExternalControlDeviceSlot() {s}
            End If
        Next
        Return Array.Empty(Of ExternalControlDeviceSlot)()
    End Function

    Public Shared Function RowState(row As ExternalControlCommandRow,
                                    targetSlots As IReadOnlyList(Of ExternalControlDeviceSlot),
                                    settingsByEntry As IReadOnlyDictionary(Of String, RemoteControlSettings),
                                    verbs As IEnumerable(Of RemoteControlVerbInfo)) As ExternalControlRowState
        If row Is Nothing OrElse row.Verbs.Count = 0 OrElse targetSlots Is Nothing OrElse targetSlots.Count = 0 Then
            Return New ExternalControlRowState(Nothing, False)
        End If
        Dim list As List(Of RemoteControlVerbInfo) = NormalizeVerbs(verbs)
        Dim first As RemoteControlGrantLevel = LevelOfRow(row, GrantOf(targetSlots(0), settingsByEntry), list)
        For i As Integer = 1 To targetSlots.Count - 1
            Dim lvl As RemoteControlGrantLevel = LevelOfRow(row, GrantOf(targetSlots(i), settingsByEntry), list)
            If lvl <> first Then Return New ExternalControlRowState(Nothing, True)
        Next
        Return New ExternalControlRowState(ColumnIdFor(first), False)
    End Function

    Public Shared Function RowState(selectedPickerId As String,
                                    row As ExternalControlCommandRow,
                                    targetSlots As IReadOnlyList(Of ExternalControlDeviceSlot),
                                    entryIds As IEnumerable(Of String),
                                    settingsByEntry As IReadOnlyDictionary(Of String, RemoteControlSettings),
                                    verbs As IEnumerable(Of RemoteControlVerbInfo)) As ExternalControlRowState
        If Not IsNewDevicesPick(selectedPickerId) Then Return RowState(row, targetSlots, settingsByEntry, verbs)
        Dim ids As List(Of String) = NormalizeEntryIds(entryIds)
        If row Is Nothing OrElse row.Verbs.Count = 0 OrElse ids.Count = 0 Then
            Return New ExternalControlRowState(Nothing, False)
        End If
        Dim list As List(Of RemoteControlVerbInfo) = NormalizeVerbs(verbs)
        Dim first As RemoteControlGrantLevel = LevelOfRow(row, TemplateOf(ids(0), settingsByEntry), list)
        For i As Integer = 1 To ids.Count - 1
            Dim lvl As RemoteControlGrantLevel = LevelOfRow(row, TemplateOf(ids(i), settingsByEntry), list)
            If lvl <> first Then Return New ExternalControlRowState(Nothing, True)
        Next
        Return New ExternalControlRowState(ColumnIdFor(first), False)
    End Function

    Public Shared Function GroupState(group As ExternalControlCommandGroup,
                                      targetSlots As IReadOnlyList(Of ExternalControlDeviceSlot),
                                      settingsByEntry As IReadOnlyDictionary(Of String, RemoteControlSettings),
                                      verbs As IEnumerable(Of RemoteControlVerbInfo)) As ExternalControlRowState
        If group Is Nothing OrElse group.Rows.Count = 0 OrElse targetSlots Is Nothing OrElse targetSlots.Count = 0 Then
            Return New ExternalControlRowState(Nothing, False)
        End If
        Dim list As List(Of RemoteControlVerbInfo) = NormalizeVerbs(verbs)
        Dim grants As New List(Of RemoteControlGrant)(targetSlots.Count)
        For Each s As ExternalControlDeviceSlot In targetSlots
            grants.Add(GrantOf(s, settingsByEntry))
        Next
        Return GroupStateForGrants(group, grants, list)
    End Function

    Public Shared Function GroupState(selectedPickerId As String,
                                      group As ExternalControlCommandGroup,
                                      targetSlots As IReadOnlyList(Of ExternalControlDeviceSlot),
                                      entryIds As IEnumerable(Of String),
                                      settingsByEntry As IReadOnlyDictionary(Of String, RemoteControlSettings),
                                      verbs As IEnumerable(Of RemoteControlVerbInfo)) As ExternalControlRowState
        If Not IsNewDevicesPick(selectedPickerId) Then Return GroupState(group, targetSlots, settingsByEntry, verbs)
        Dim ids As List(Of String) = NormalizeEntryIds(entryIds)
        If group Is Nothing OrElse group.Rows.Count = 0 OrElse ids.Count = 0 Then
            Return New ExternalControlRowState(Nothing, False)
        End If
        Dim list As List(Of RemoteControlVerbInfo) = NormalizeVerbs(verbs)
        Dim grants As New List(Of RemoteControlGrant)(ids.Count)
        For Each entryId As String In ids
            grants.Add(TemplateOf(entryId, settingsByEntry))
        Next
        Return GroupStateForGrants(group, grants, list)
    End Function

    Private Shared Function GroupStateForGrants(group As ExternalControlCommandGroup,
                                                grants As IReadOnlyList(Of RemoteControlGrant),
                                                list As IReadOnlyList(Of RemoteControlVerbInfo)) As ExternalControlRowState
        Dim allNone As Boolean = True
        Dim allAsk As Boolean = True
        Dim allMax As Boolean = Not group.AllDeviceConfirm
        For Each g As RemoteControlGrant In grants
            For Each r As ExternalControlCommandRow In group.Rows
                Dim lvl As RemoteControlGrantLevel = LevelOfRow(r, g, list)
                If lvl <> RemoteControlGrantLevel.NoAccess Then allNone = False
                If lvl <> RemoteControlGrantLevel.Ask Then allAsk = False
                Dim rowMax As RemoteControlGrantLevel = If(r.IsDeviceConfirm, RemoteControlGrantLevel.Ask, RemoteControlGrantLevel.Always)
                If lvl <> rowMax Then allMax = False
            Next
        Next
        If allNone Then Return New ExternalControlRowState(ColNoneId, False)
        If allAsk Then Return New ExternalControlRowState(ColAskId, False)
        If allMax Then Return New ExternalControlRowState(ColAlwaysId, False)
        Return New ExternalControlRowState(Nothing, False)
    End Function

    Public Shared Function PlanRowChange(row As ExternalControlCommandRow,
                                         targetColumnId As String,
                                         selectedPickerId As String,
                                         slots As IReadOnlyList(Of ExternalControlDeviceSlot),
                                         settingsByEntry As IReadOnlyDictionary(Of String, RemoteControlSettings),
                                         verbs As IEnumerable(Of RemoteControlVerbInfo),
                                         groups As IReadOnlyList(Of ExternalControlCommandGroup),
                                         Optional entryIds As IEnumerable(Of String) = Nothing) As ExternalControlAccessChangePlan
        Dim targetLevel As RemoteControlGrantLevel = LevelForColumn(targetColumnId)
        Dim transform As Func(Of RemoteControlGrant, IReadOnlyList(Of RemoteControlVerbInfo), RemoteControlGrant) =
            Function(grant, verbList)
                Dim updated As RemoteControlGrant = grant
                For Each v As RemoteControlVerbInfo In row.Verbs
                    updated = updated.WithVerb(v, targetLevel, verbList)
                Next
                Return updated
            End Function
        If IsNewDevicesPick(selectedPickerId) Then
            Return BuildTemplatePlan(ResolveEntryIds(entryIds, slots, settingsByEntry), settingsByEntry, verbs, groups, showsUndo:=True, transform:=transform)
        End If
        Dim targets As IReadOnlyList(Of ExternalControlDeviceSlot) = TargetSlots(selectedPickerId, slots)
        Dim showsUndo As Boolean = String.Equals(selectedPickerId, AllDevicesPickerId, StringComparison.Ordinal)
        Return BuildPlan(targets, settingsByEntry, verbs, groups, showsUndo, transform)
    End Function

    Public Shared Function PlanGroupChange(group As ExternalControlCommandGroup,
                                           targetColumnId As String,
                                           selectedPickerId As String,
                                           slots As IReadOnlyList(Of ExternalControlDeviceSlot),
                                           settingsByEntry As IReadOnlyDictionary(Of String, RemoteControlSettings),
                                           verbs As IEnumerable(Of RemoteControlVerbInfo),
                                           groups As IReadOnlyList(Of ExternalControlCommandGroup),
                                           Optional entryIds As IEnumerable(Of String) = Nothing) As ExternalControlAccessChangePlan
        Dim targetLevel As RemoteControlGrantLevel = LevelForColumn(targetColumnId)
        Dim transform As Func(Of RemoteControlGrant, IReadOnlyList(Of RemoteControlVerbInfo), RemoteControlGrant) =
            Function(grant, verbList) grant.WithClassLevel(group.Risk, targetLevel, verbList)
        If IsNewDevicesPick(selectedPickerId) Then
            Return BuildTemplatePlan(ResolveEntryIds(entryIds, slots, settingsByEntry), settingsByEntry, verbs, groups, showsUndo:=True, transform:=transform)
        End If
        Dim targets As IReadOnlyList(Of ExternalControlDeviceSlot) = TargetSlots(selectedPickerId, slots)
        Return BuildPlan(targets, settingsByEntry, verbs, groups, showsUndo:=True, transform:=transform)
    End Function

    Public Shared Function PlanBulkOperation(op As ExternalControlBulkOperation,
                                             selectedPickerId As String,
                                             slots As IReadOnlyList(Of ExternalControlDeviceSlot),
                                             settingsByEntry As IReadOnlyDictionary(Of String, RemoteControlSettings),
                                             verbs As IEnumerable(Of RemoteControlVerbInfo),
                                             groups As IReadOnlyList(Of ExternalControlCommandGroup),
                                             Optional entryIds As IEnumerable(Of String) = Nothing) As ExternalControlAccessChangePlan
        Dim list As List(Of RemoteControlVerbInfo) = NormalizeVerbs(verbs)
        If op = ExternalControlBulkOperation.AllowAllToAll Then
            Return BuildAllToAllPlan(slots, ResolveEntryIds(entryIds, slots, settingsByEntry), settingsByEntry, list, groups)
        End If
        If op = ExternalControlBulkOperation.CopyToAll Then
            If slots Is Nothing OrElse slots.Count <= 1 OrElse
               String.Equals(selectedPickerId, AllDevicesPickerId, StringComparison.Ordinal) OrElse
               IsNewDevicesPick(selectedPickerId) Then
                Return EmptyPlan()
            End If
            Dim sourceSlot As ExternalControlDeviceSlot = Nothing
            Dim others As New List(Of ExternalControlDeviceSlot)()
            For Each s As ExternalControlDeviceSlot In slots
                If String.Equals(s.PickerId, selectedPickerId, StringComparison.Ordinal) Then
                    sourceSlot = s
                Else
                    others.Add(s)
                End If
            Next
            If sourceSlot Is Nothing OrElse others.Count = 0 Then Return EmptyPlan()
            Dim sourceGrant As RemoteControlGrant = GrantOf(sourceSlot, settingsByEntry)
            Dim desired As New Dictionary(Of String, RemoteControlGrantLevel)(StringComparer.Ordinal)
            For Each v As RemoteControlVerbInfo In list
                desired(v.Name) = If(sourceGrant Is Nothing, RemoteControlGrantLevel.NoAccess, sourceGrant.LevelFor(v, list))
            Next
            Return BuildPlan(others.AsReadOnly(), settingsByEntry, list, groups, showsUndo:=True,
                             Function(grant, verbList)
                                 Dim updated As RemoteControlGrant = grant
                                 For Each v As RemoteControlVerbInfo In verbList
                                     Dim lvl As RemoteControlGrantLevel = RemoteControlGrantLevel.NoAccess
                                     desired.TryGetValue(v.Name, lvl)
                                     updated = updated.WithVerb(v, lvl, verbList)
                                 Next
                                 Return updated
                             End Function)
        End If

        Dim transform As Func(Of RemoteControlGrant, IReadOnlyList(Of RemoteControlVerbInfo), RemoteControlGrant) =
            Function(grant, verbList)
                Select Case op
                    Case ExternalControlBulkOperation.DenyAll : Return grant.WithAllLevels(RemoteControlGrantLevel.NoAccess, verbList)
                    Case ExternalControlBulkOperation.SafeOnly : Return grant.WithSafeOnly(verbList)
                    Case ExternalControlBulkOperation.AskAll : Return grant.WithAllLevels(RemoteControlGrantLevel.Ask, verbList)
                    Case ExternalControlBulkOperation.AllowAll : Return grant.WithAllLevels(RemoteControlGrantLevel.Always, verbList)
                    Case Else : Return grant
                End Select
            End Function
        If IsNewDevicesPick(selectedPickerId) Then
            Return BuildTemplatePlan(ResolveEntryIds(entryIds, slots, settingsByEntry), settingsByEntry, list, groups, showsUndo:=True, transform:=transform)
        End If
        Dim targets As IReadOnlyList(Of ExternalControlDeviceSlot) = TargetSlots(selectedPickerId, slots)
        Return BuildPlan(targets, settingsByEntry, list, groups, showsUndo:=True, transform:=transform)
    End Function

    Private Shared Function BuildTemplatePlan(entryIds As IReadOnlyList(Of String),
                                              settingsByEntry As IReadOnlyDictionary(Of String, RemoteControlSettings),
                                              verbs As IEnumerable(Of RemoteControlVerbInfo),
                                              groups As IReadOnlyList(Of ExternalControlCommandGroup),
                                              showsUndo As Boolean,
                                              transform As Func(Of RemoteControlGrant, IReadOnlyList(Of RemoteControlVerbInfo), RemoteControlGrant)) As ExternalControlAccessChangePlan
        If entryIds Is Nothing OrElse entryIds.Count = 0 OrElse groups Is Nothing Then Return EmptyPlan()
        Dim verbList As List(Of RemoteControlVerbInfo) = NormalizeVerbs(verbs)
        If verbList.Count = 0 Then Return EmptyPlan()

        Dim prevMap As New Dictionary(Of String, RemoteControlSettings)(StringComparer.Ordinal)
        Dim nextMap As New Dictionary(Of String, RemoteControlSettings)(StringComparer.Ordinal)
        Dim templateChanged As New List(Of String)()
        Dim changedRowsTotal As Integer = 0
        Dim raisedRiskSet As New HashSet(Of RemoteControlRisk)()

        For Each entryId As String In entryIds
            Dim entryPrev As RemoteControlSettings = Nothing
            If settingsByEntry IsNot Nothing Then settingsByEntry.TryGetValue(entryId, entryPrev)
            If entryPrev Is Nothing Then entryPrev = RemoteControlSettings.Off
            Dim currentTpl As RemoteControlGrant = entryPrev.NewDeviceTemplate(entryId)
            Dim seedTpl As RemoteControlGrant = If(currentTpl,
                RemoteControlGrant.EmptyController(RemoteControlSettings.NewDeviceTemplateDeviceId, String.Empty, String.Empty, verbList))
            Dim updatedTpl As RemoteControlGrant = transform.Invoke(seedTpl, verbList)
            Dim entryChangedRows As Integer = CountChangedRows(groups, currentTpl, updatedTpl, verbList, raisedRiskSet)
            If entryChangedRows > 0 Then
                changedRowsTotal += entryChangedRows
                prevMap(entryId) = entryPrev
                nextMap(entryId) = entryPrev.WithNewDeviceTemplate(entryId, updatedTpl)
                templateChanged.Add(entryId)
            End If
        Next

        If changedRowsTotal = 0 Then Return EmptyPlan()

        Dim orderedRaised As List(Of RemoteControlRisk) = OrderRisks(raisedRiskSet)
        Return New ExternalControlAccessChangePlan(prevMap, nextMap, changedRowsTotal, orderedRaised.AsReadOnly(),
                                                   showsUndo, isMultiCommandOrMultiDevice:=True,
                                                   String.Empty, String.Empty, String.Empty, Nothing,
                                                   isBulkAllToAll:=False, isNewDevicesTarget:=True,
                                                   templateChangedEntries:=templateChanged)
    End Function

    Private Shared Function BuildAllToAllPlan(slots As IReadOnlyList(Of ExternalControlDeviceSlot),
                                              entryIds As IReadOnlyList(Of String),
                                              settingsByEntry As IReadOnlyDictionary(Of String, RemoteControlSettings),
                                              verbList As IReadOnlyList(Of RemoteControlVerbInfo),
                                              groups As IReadOnlyList(Of ExternalControlCommandGroup)) As ExternalControlAccessChangePlan
        If groups Is Nothing OrElse verbList.Count = 0 Then Return EmptyPlan()
        If (slots Is Nothing OrElse slots.Count = 0) AndAlso (entryIds Is Nothing OrElse entryIds.Count = 0) Then Return EmptyPlan()

        Dim prevMap As New Dictionary(Of String, RemoteControlSettings)(StringComparer.Ordinal)
        Dim nextMap As New Dictionary(Of String, RemoteControlSettings)(StringComparer.Ordinal)
        Dim templateChanged As New List(Of String)()
        Dim changedRowsTotal As Integer = 0
        Dim raisedRiskSet As New HashSet(Of RemoteControlRisk)()

        If slots IsNot Nothing Then
            For Each s As ExternalControlDeviceSlot In slots
                Dim entryCurrent As RemoteControlSettings = Nothing
                If Not nextMap.TryGetValue(s.EntryId, entryCurrent) Then
                    If settingsByEntry IsNot Nothing Then settingsByEntry.TryGetValue(s.EntryId, entryCurrent)
                    If entryCurrent Is Nothing Then entryCurrent = RemoteControlSettings.Off
                End If
                Dim currentGrant As RemoteControlGrant = ExternalControlModel.GrantOf(entryCurrent, s.EntryId, s.Controller.DeviceId, s.Controller.KeyId)
                Dim seedGrant As RemoteControlGrant = If(currentGrant,
                    RemoteControlGrant.EmptyController(s.Controller.DeviceId, s.Controller.KeyId, s.Controller.DeviceName, verbList))
                Dim updatedGrant As RemoteControlGrant = seedGrant.WithAllLevels(RemoteControlGrantLevel.Always, verbList)
                Dim slotChanged As Integer = CountChangedRows(groups, currentGrant, updatedGrant, verbList, raisedRiskSet)
                If slotChanged > 0 Then
                    changedRowsTotal += slotChanged
                    If Not prevMap.ContainsKey(s.EntryId) Then prevMap(s.EntryId) = entryCurrent
                    nextMap(s.EntryId) = entryCurrent.WithControllerOrDrop(s.EntryId, updatedGrant)
                End If
            Next
        End If

        If entryIds IsNot Nothing Then
            For Each entryId As String In entryIds
                Dim origEntry As RemoteControlSettings = Nothing
                If settingsByEntry IsNot Nothing Then settingsByEntry.TryGetValue(entryId, origEntry)
                If origEntry Is Nothing Then origEntry = RemoteControlSettings.Off
                Dim entryCurrent As RemoteControlSettings = Nothing
                If Not nextMap.TryGetValue(entryId, entryCurrent) Then entryCurrent = origEntry
                Dim currentTpl As RemoteControlGrant = entryCurrent.NewDeviceTemplate(entryId)
                Dim seedTpl As RemoteControlGrant = If(currentTpl,
                    RemoteControlGrant.EmptyController(RemoteControlSettings.NewDeviceTemplateDeviceId, String.Empty, String.Empty, verbList))
                Dim updatedTpl As RemoteControlGrant = seedTpl.WithAllLevels(RemoteControlGrantLevel.Always, verbList)
                Dim tplChanged As Integer = CountChangedRows(groups, currentTpl, updatedTpl, verbList, raisedRiskSet)
                If tplChanged > 0 Then
                    changedRowsTotal += tplChanged
                    If Not prevMap.ContainsKey(entryId) Then prevMap(entryId) = origEntry
                    nextMap(entryId) = entryCurrent.WithNewDeviceTemplate(entryId, updatedTpl)
                    templateChanged.Add(entryId)
                End If
            Next
        End If

        If changedRowsTotal = 0 Then Return EmptyPlan()

        Dim orderedRaised As List(Of RemoteControlRisk) = OrderRisks(raisedRiskSet)
        Return New ExternalControlAccessChangePlan(prevMap, nextMap, changedRowsTotal, orderedRaised.AsReadOnly(),
                                                   showsUndo:=True, isMultiCommandOrMultiDevice:=True,
                                                   String.Empty, String.Empty, String.Empty, Nothing,
                                                   isBulkAllToAll:=True, isNewDevicesTarget:=False,
                                                   templateChangedEntries:=templateChanged)
    End Function

    Private Shared Function CountChangedRows(groups As IReadOnlyList(Of ExternalControlCommandGroup),
                                             beforeGrant As RemoteControlGrant,
                                             afterGrant As RemoteControlGrant,
                                             verbList As IReadOnlyList(Of RemoteControlVerbInfo),
                                             raisedRiskSet As HashSet(Of RemoteControlRisk)) As Integer
        Dim changed As Integer = 0
        For Each g As ExternalControlCommandGroup In groups
            For Each r As ExternalControlCommandRow In g.Rows
                Dim beforeLvl As RemoteControlGrantLevel = LevelOfRow(r, beforeGrant, verbList)
                Dim afterLvl As RemoteControlGrantLevel = LevelOfRow(r, afterGrant, verbList)
                If beforeLvl <> afterLvl Then
                    changed += 1
                    If afterLvl = RemoteControlGrantLevel.Always AndAlso beforeLvl <> RemoteControlGrantLevel.Always AndAlso g.Risk <> RemoteControlRisk.Safe Then
                        raisedRiskSet.Add(g.Risk)
                    End If
                End If
            Next
        Next
        Return changed
    End Function

    Private Shared Function OrderRisks(riskSet As HashSet(Of RemoteControlRisk)) As List(Of RemoteControlRisk)
        Dim ordered As New List(Of RemoteControlRisk)()
        For Each r As RemoteControlRisk In RemoteControlRisks.All
            If riskSet.Contains(r) Then ordered.Add(r)
        Next
        Return ordered
    End Function

    Private Shared Function NormalizeEntryIds(entryIds As IEnumerable(Of String)) As List(Of String)
        Dim list As New List(Of String)()
        If entryIds Is Nothing Then Return list
        Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
        For Each id As String In entryIds
            If Not String.IsNullOrEmpty(id) AndAlso seen.Add(id) Then list.Add(id)
        Next
        list.Sort(StringComparer.Ordinal)
        Return list
    End Function

    Private Shared Function ResolveEntryIds(entryIds As IEnumerable(Of String),
                                            slots As IReadOnlyList(Of ExternalControlDeviceSlot),
                                            settingsByEntry As IReadOnlyDictionary(Of String, RemoteControlSettings)) As IReadOnlyList(Of String)
        Dim explicitIds As List(Of String) = NormalizeEntryIds(entryIds)
        If explicitIds.Count > 0 Then Return explicitIds.AsReadOnly()
        Dim inferred As New List(Of String)()
        If settingsByEntry IsNot Nothing Then inferred.AddRange(settingsByEntry.Keys)
        If slots IsNot Nothing Then
            For Each s As ExternalControlDeviceSlot In slots
                If s IsNot Nothing Then inferred.Add(s.EntryId)
            Next
        End If
        Return NormalizeEntryIds(inferred).AsReadOnly()
    End Function

    Private Shared Function TemplateOf(entryId As String,
                                       settingsByEntry As IReadOnlyDictionary(Of String, RemoteControlSettings)) As RemoteControlGrant
        If String.IsNullOrEmpty(entryId) OrElse settingsByEntry Is Nothing Then Return Nothing
        Dim settings As RemoteControlSettings = Nothing
        If Not settingsByEntry.TryGetValue(entryId, settings) OrElse settings Is Nothing Then Return Nothing
        Return settings.NewDeviceTemplate(entryId)
    End Function

    Private Shared Function BuildPlan(targetSlots As IReadOnlyList(Of ExternalControlDeviceSlot),
                                      settingsByEntry As IReadOnlyDictionary(Of String, RemoteControlSettings),
                                      verbs As IEnumerable(Of RemoteControlVerbInfo),
                                      groups As IReadOnlyList(Of ExternalControlCommandGroup),
                                      showsUndo As Boolean,
                                      transform As Func(Of RemoteControlGrant, IReadOnlyList(Of RemoteControlVerbInfo), RemoteControlGrant)) As ExternalControlAccessChangePlan
        If targetSlots Is Nothing OrElse targetSlots.Count = 0 OrElse groups Is Nothing Then Return EmptyPlan()
        Dim verbList As List(Of RemoteControlVerbInfo) = NormalizeVerbs(verbs)
        If verbList.Count = 0 Then Return EmptyPlan()

        Dim prevMap As New Dictionary(Of String, RemoteControlSettings)(StringComparer.Ordinal)
        Dim nextMap As New Dictionary(Of String, RemoteControlSettings)(StringComparer.Ordinal)
        Dim changedRowsTotal As Integer = 0
        Dim raisedNonSafeCommandsTotal As Integer = 0
        Dim raisedRiskSet As New HashSet(Of RemoteControlRisk)()

        For Each s As ExternalControlDeviceSlot In targetSlots
            Dim entryPrev As RemoteControlSettings = Nothing
            If Not nextMap.TryGetValue(s.EntryId, entryPrev) Then
                If settingsByEntry IsNot Nothing Then settingsByEntry.TryGetValue(s.EntryId, entryPrev)
                If entryPrev Is Nothing Then entryPrev = RemoteControlSettings.Off
            End If
            Dim currentGrant As RemoteControlGrant = ExternalControlModel.GrantOf(entryPrev, s.EntryId, s.Controller.DeviceId, s.Controller.KeyId)
            Dim seedGrant As RemoteControlGrant = If(currentGrant,
                RemoteControlGrant.EmptyController(s.Controller.DeviceId, s.Controller.KeyId, s.Controller.DeviceName, verbList))
            Dim updatedGrant As RemoteControlGrant = transform.Invoke(seedGrant, verbList)

            Dim slotChangedRows As Integer = 0
            For Each g As ExternalControlCommandGroup In groups
                For Each r As ExternalControlCommandRow In g.Rows
                    Dim beforeLvl As RemoteControlGrantLevel = LevelOfRow(r, currentGrant, verbList)
                    Dim afterLvl As RemoteControlGrantLevel = LevelOfRow(r, updatedGrant, verbList)
                    If beforeLvl <> afterLvl Then
                        slotChangedRows += 1
                        If afterLvl = RemoteControlGrantLevel.Always AndAlso beforeLvl <> RemoteControlGrantLevel.Always AndAlso g.Risk <> RemoteControlRisk.Safe Then
                            raisedNonSafeCommandsTotal += 1
                            raisedRiskSet.Add(g.Risk)
                        End If
                    End If
                Next
            Next

            If slotChangedRows > 0 Then
                changedRowsTotal += slotChangedRows
                If Not prevMap.ContainsKey(s.EntryId) Then prevMap(s.EntryId) = entryPrev
                nextMap(s.EntryId) = entryPrev.WithControllerOrDrop(s.EntryId, updatedGrant)
            End If
        Next

        If changedRowsTotal = 0 Then Return EmptyPlan()

        Dim orderedRaised As New List(Of RemoteControlRisk)()
        For Each r As RemoteControlRisk In RemoteControlRisks.All
            If raisedRiskSet.Contains(r) Then orderedRaised.Add(r)
        Next
        Dim singleDevName As String = If(targetSlots.Count = 1, DisplayNameOf(targetSlots(0).Controller), String.Empty)
        Dim singleEntryId As String = If(targetSlots.Count = 1, targetSlots(0).EntryId, String.Empty)
        Dim singleDevId As String = If(targetSlots.Count = 1, targetSlots(0).Controller.DeviceId, String.Empty)
        Dim isMulti As Boolean = targetSlots.Count > 1 OrElse raisedNonSafeCommandsTotal > 1 OrElse orderedRaised.Count > 1
        Dim singleRisk As RemoteControlRisk? = If(Not isMulti AndAlso orderedRaised.Count = 1, CType(orderedRaised(0), RemoteControlRisk?), Nothing)

        Return New ExternalControlAccessChangePlan(prevMap, nextMap, changedRowsTotal, orderedRaised.AsReadOnly(),
                                                   showsUndo, isMulti, singleDevName, singleEntryId, singleDevId, singleRisk)
    End Function

    Private Shared Function DisplayNameOf(controller As ExternalControlController) As String
        Dim baseName As String = If(String.IsNullOrWhiteSpace(controller.DeviceName), ExternalControlModel.CutWithDots(controller.DeviceId, 8), controller.DeviceName)
        Dim programLabel As String = ExternalControlWords.ProgramDisplayName(controller.Program)
        If programLabel.Length = 0 Then Return baseName
        Return baseName & " - " & programLabel
    End Function

    Private Shared Function EmptyPlan() As ExternalControlAccessChangePlan
        Dim emptySettings As New Dictionary(Of String, RemoteControlSettings)(StringComparer.Ordinal)
        Return New ExternalControlAccessChangePlan(emptySettings, emptySettings, 0, Array.Empty(Of RemoteControlRisk)(),
                                                   False, False, String.Empty, String.Empty, String.Empty, Nothing)
    End Function

    Private Shared Function GrantOf(slot As ExternalControlDeviceSlot,
                                    settingsByEntry As IReadOnlyDictionary(Of String, RemoteControlSettings)) As RemoteControlGrant
        If slot Is Nothing OrElse settingsByEntry Is Nothing Then Return Nothing
        Dim settings As RemoteControlSettings = Nothing
        If Not settingsByEntry.TryGetValue(slot.EntryId, settings) Then Return Nothing
        Return ExternalControlModel.GrantOf(settings, slot.EntryId, slot.Controller.DeviceId, slot.Controller.KeyId)
    End Function

    Private Shared Function LevelOfRow(row As ExternalControlCommandRow, grant As RemoteControlGrant,
                                       verbs As IReadOnlyList(Of RemoteControlVerbInfo)) As RemoteControlGrantLevel
        If row Is Nothing OrElse row.Verbs.Count = 0 OrElse grant Is Nothing Then Return RemoteControlGrantLevel.NoAccess
        Return grant.LevelFor(row.Verbs(0), verbs)
    End Function

    Private Shared Function NormalizeVerbs(verbs As IEnumerable(Of RemoteControlVerbInfo)) As List(Of RemoteControlVerbInfo)
        Dim list As New List(Of RemoteControlVerbInfo)()
        If verbs Is Nothing Then Return list
        For Each v As RemoteControlVerbInfo In verbs
            If v IsNot Nothing AndAlso Not String.IsNullOrEmpty(v.Name) Then list.Add(v)
        Next
        Return list
    End Function

End Class
#End If
