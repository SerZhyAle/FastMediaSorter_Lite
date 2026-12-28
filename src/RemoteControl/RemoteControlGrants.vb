#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text
Imports System.Text.Json

' REMOTE-CONTROL 0.6 rules 7 to 10: what a target can be asked (the verb catalogue), the switch, the grants per controller
' and the consent per class, as plain immutable values with a serialise/parse pair.
'
' Rule 8: the switch is changed only by the person in the program's own window - never by a command, a remote request, an
' imported settings file or the server. This folder cannot enforce that (it has no window and no file), so IRemoteControlStore
' is the ONE writer a binding gives to the settings window and to nothing else, and a settings import must not carry the
' stored value. Rule 9: the grants are held on the target only and are kept per account entry and controller.

''' <summary>One verb of the product's APP-COMMANDS manifest that carries the member remote (rules 6 and 7).</summary>
Public NotInheritable Class RemoteControlVerbInfo

    Public ReadOnly Property Name As String
    Public ReadOnly Property Risk As RemoteControlRisk
    Public ReadOnly Property Confirm As RemoteControlConfirm

    ''' <summary>The option names of the manifest entry's args[] (an args member outside this set is bad-argument).</summary>
    Public ReadOnly Property ArgNames As IReadOnlyCollection(Of String)

    Private ReadOnly _argSet As HashSet(Of String)

    Public Sub New(name As String, risk As RemoteControlRisk, confirm As RemoteControlConfirm, argNames As IEnumerable(Of String))
        Me.Name = If(name, String.Empty)
        Me.Risk = risk
        Me.Confirm = confirm
        _argSet = New HashSet(Of String)(If(argNames, Enumerable.Empty(Of String)()), StringComparer.Ordinal)
        Me.ArgNames = _argSet
    End Sub

    Public Function AllowsArg(argName As String) As Boolean
        Return argName IsNot Nothing AndAlso _argSet.Contains(argName)
    End Function

    Public Overrides Function ToString() As String
        Return Name
    End Function

End Class

''' <summary>
''' Gives, for a verb name, its class, its confirm and its option names - and nothing for a verb that is in no manifest or
''' is in one but not remote (rule 13: both are unknown-verb, so a controller cannot list hidden verbs). Phase P6 binds each
''' program's table to this interface; the judge reads nothing else about a verb.
''' </summary>
Public Interface IRemoteControlVerbCatalogue
    ''' <summary>The remote verb of that exact name, or Nothing.</summary>
    Function TryGet(verb As String) As RemoteControlVerbInfo
End Interface

Public NotInheritable Class RemoteControlVerbCatalogue
    Implements IRemoteControlVerbCatalogue

    Private ReadOnly _verbs As New Dictionary(Of String, RemoteControlVerbInfo)(StringComparer.Ordinal)

    Public Sub New(verbs As IEnumerable(Of RemoteControlVerbInfo))
        If verbs IsNot Nothing Then
            For Each info As RemoteControlVerbInfo In verbs
                If info IsNot Nothing Then _verbs(info.Name) = info
            Next
        End If
    End Sub

    Public Function TryGet(verb As String) As RemoteControlVerbInfo Implements IRemoteControlVerbCatalogue.TryGet
        Dim info As RemoteControlVerbInfo = Nothing
        If verb IsNot Nothing AndAlso _verbs.TryGetValue(verb, info) Then Return info
        Return Nothing
    End Function

    Public ReadOnly Property Count As Integer
        Get
            Return _verbs.Count
        End Get
    End Property

    ''' <summary>FMSWIN-0387 P2 (additive): every remote verb of the catalogue, ordered by name, for the External control window's class rows
    ''' (T3) and its read-only list of commands (T4). A copy: the caller may keep it; the catalogue itself never changes after it is built.</summary>
    Public Function Verbs() As IReadOnlyList(Of RemoteControlVerbInfo)
        Return _verbs.Values.OrderBy(Function(info) info.Name, StringComparer.Ordinal).ToList().AsReadOnly()
    End Function

End Class

''' <summary>A device of the account as the directory lists it, for dropping a removed controller (rule 9).</summary>
Public NotInheritable Class RemoteControlDirectoryDevice

    Public ReadOnly Property DeviceId As String
    Public ReadOnly Property DeviceName As String

    ''' <summary>The key the target trusts for that device (DEVICE-EXCHANGE items DG and DH).</summary>
    Public ReadOnly Property KeyId As String

    ''' <summary>The device holds e2e-v1: only such a device can be a controller (rule 2).</summary>
    Public ReadOnly Property HoldsE2e As Boolean

    Public Sub New(deviceId As String, keyId As String, holdsE2e As Boolean, Optional deviceName As String = Nothing)
        Me.DeviceId = If(deviceId, String.Empty)
        Me.KeyId = If(keyId, String.Empty)
        Me.HoldsE2e = holdsE2e
        Me.DeviceName = If(deviceName, String.Empty)
    End Sub

End Class

''' <summary>What one ticked controller may ask on one account entry (rule 9) and how each command/class is confirmed
''' (rule 10). Immutable: every change returns a new value.</summary>
Public NotInheritable Class RemoteControlGrant

    Public ReadOnly Property DeviceId As String

    ''' <summary>The key the person ticked; a request sealed by another key is judged not-permitted.</summary>
    Public ReadOnly Property KeyId As String

    ''' <summary>The controller's name as the target's own list shows it (rule 10, rule 11).</summary>
    Public ReadOnly Property DeviceName As String

    Public ReadOnly Property Classes As IReadOnlyDictionary(Of RemoteControlRisk, RemoteControlConsent)

    ''' <summary>True when this grant holds per-command levels (REMOTE-CONTROL 0.19 rule 9); False for a legacy class-only grant.</summary>
    Public ReadOnly Property HasVerbGrants As Boolean

    ''' <summary>Explicit per-command access levels (empty when <see cref="HasVerbGrants"/> is False).</summary>
    Public ReadOnly Property VerbLevels As IReadOnlyDictionary(Of String, RemoteControlGrantLevel)

    Private Sub New(deviceId As String, keyId As String, deviceName As String,
                    classes As Dictionary(Of RemoteControlRisk, RemoteControlConsent),
                    verbLevels As Dictionary(Of String, RemoteControlGrantLevel),
                    hasVerbGrants As Boolean)
        Me.DeviceId = If(deviceId, String.Empty)
        Me.KeyId = If(keyId, String.Empty)
        Me.DeviceName = If(deviceName, String.Empty)
        Me.Classes = classes
        Me.VerbLevels = verbLevels
        Me.HasVerbGrants = hasVerbGrants
    End Sub

    ''' <summary>In-memory grant for a verified DEVICE-EXCHANGE 1.43 circle member in personal mode (REMOTE-CONTROL 0.29 rule 32):
    ''' Always across all six risk classes, never persisted to disk.</summary>
    Public Shared Function PersonalMember(deviceId As String, keyId As String, deviceName As String) As RemoteControlGrant
        Dim classes As New Dictionary(Of RemoteControlRisk, RemoteControlConsent)()
        For Each risk As RemoteControlRisk In RemoteControlRisks.All
            classes(risk) = RemoteControlConsent.Always
        Next
        Return New RemoteControlGrant(deviceId, keyId, deviceName, classes, New Dictionary(Of String, RemoteControlGrantLevel)(StringComparer.Ordinal), False)
    End Function

    ''' <summary>Rule 9: a newly ticked controller gets safe and nothing else, with the default consent of rule 10.</summary>
    Public Shared Function NewController(deviceId As String, keyId As String, deviceName As String) As RemoteControlGrant
        Dim classes As New Dictionary(Of RemoteControlRisk, RemoteControlConsent)()
        classes(RemoteControlRisk.Safe) = RemoteControlRisks.DefaultConsent(RemoteControlRisk.Safe)
        Return New RemoteControlGrant(deviceId, keyId, deviceName, classes, New Dictionary(Of String, RemoteControlGrantLevel)(StringComparer.Ordinal), False)
    End Function

    ''' <summary>Rule 9 (0.19): a newly allowed controller gets every safe command at always (clamped for confirm: device) and every other command at no-access.</summary>
    Public Shared Function NewController(deviceId As String, keyId As String, deviceName As String,
                                         catalogue As IEnumerable(Of RemoteControlVerbInfo)) As RemoteControlGrant
        Dim catList As List(Of RemoteControlVerbInfo) = ToVerbList(catalogue)
        If catList.Count = 0 Then Return NewController(deviceId, keyId, deviceName)
        Dim verbs As New Dictionary(Of String, RemoteControlGrantLevel)(StringComparer.Ordinal)
        For Each info As RemoteControlVerbInfo In catList
            Dim raw As RemoteControlGrantLevel = If(info.Risk = RemoteControlRisk.Safe, RemoteControlGrantLevel.Always, RemoteControlGrantLevel.NoAccess)
            verbs(info.Name) = RemoteControlGrantLevels.ClampFor(info.Confirm, raw)
        Next
        Return New RemoteControlGrant(deviceId, keyId, deviceName, ComputeLowestClasses(verbs, catList), verbs, True)
    End Function

    ''' <summary>A per-command grant with every command in <paramref name="catalogue"/> at no-access.</summary>
    Public Shared Function EmptyController(deviceId As String, keyId As String, deviceName As String,
                                           catalogue As IEnumerable(Of RemoteControlVerbInfo)) As RemoteControlGrant
        Dim catList As List(Of RemoteControlVerbInfo) = ToVerbList(catalogue)
        Dim verbs As New Dictionary(Of String, RemoteControlGrantLevel)(StringComparer.Ordinal)
        For Each info As RemoteControlVerbInfo In catList
            verbs(info.Name) = RemoteControlGrantLevel.NoAccess
        Next
        Return New RemoteControlGrant(deviceId, keyId, deviceName, New Dictionary(Of RemoteControlRisk, RemoteControlConsent)(), verbs, True)
    End Function

    ''' <summary>Copies this grant's per-command levels onto a target controller (clamping confirm: device to ask/no-access).</summary>
    Public Function ForController(deviceId As String, keyId As String, deviceName As String,
                                  catalogue As IEnumerable(Of RemoteControlVerbInfo)) As RemoteControlGrant
        Dim catList As List(Of RemoteControlVerbInfo) = ToVerbList(catalogue)
        If catList.Count = 0 Then
            Return New RemoteControlGrant(deviceId, keyId, deviceName,
                                          CopyClasses(Classes),
                                          CopyVerbs(VerbLevels),
                                          HasVerbGrants)
        End If
        Dim migrated As RemoteControlGrant = Migrate(catList)
        Dim nextVerbs As New Dictionary(Of String, RemoteControlGrantLevel)(StringComparer.Ordinal)
        For Each info As RemoteControlVerbInfo In catList
            Dim lvl As RemoteControlGrantLevel = migrated.LevelFor(info, catList)
            nextVerbs(info.Name) = RemoteControlGrantLevels.ClampFor(info.Confirm, lvl)
        Next
        Dim nextClasses As Dictionary(Of RemoteControlRisk, RemoteControlConsent) = ComputeLowestClasses(nextVerbs, catList)
        Return New RemoteControlGrant(deviceId, keyId, deviceName, nextClasses, nextVerbs, True)
    End Function

    ''' <summary>A grant with exactly the given classes (used by the parser of the settings file).</summary>
    Public Shared Function WithClasses(deviceId As String, keyId As String, deviceName As String, classes As IEnumerable(Of KeyValuePair(Of RemoteControlRisk, RemoteControlConsent))) As RemoteControlGrant
        Dim copy As New Dictionary(Of RemoteControlRisk, RemoteControlConsent)()
        If classes IsNot Nothing Then
            For Each pair As KeyValuePair(Of RemoteControlRisk, RemoteControlConsent) In classes
                copy(pair.Key) = pair.Value
            Next
        End If
        Return New RemoteControlGrant(deviceId, keyId, deviceName, copy, New Dictionary(Of String, RemoteControlGrantLevel)(StringComparer.Ordinal), False)
    End Function

    ''' <summary>A grant with explicit per-command access levels (REMOTE-CONTROL 0.19).</summary>
    Public Shared Function WithVerbLevels(deviceId As String, keyId As String, deviceName As String,
                                          verbLevels As IEnumerable(Of KeyValuePair(Of String, RemoteControlGrantLevel)),
                                          Optional classes As IEnumerable(Of KeyValuePair(Of RemoteControlRisk, RemoteControlConsent)) = Nothing) As RemoteControlGrant
        Dim verbCopy As New Dictionary(Of String, RemoteControlGrantLevel)(StringComparer.Ordinal)
        If verbLevels IsNot Nothing Then
            For Each pair As KeyValuePair(Of String, RemoteControlGrantLevel) In verbLevels
                If Not String.IsNullOrEmpty(pair.Key) Then verbCopy(pair.Key) = pair.Value
            Next
        End If
        Dim classCopy As New Dictionary(Of RemoteControlRisk, RemoteControlConsent)()
        If classes IsNot Nothing Then
            For Each pair As KeyValuePair(Of RemoteControlRisk, RemoteControlConsent) In classes
                classCopy(pair.Key) = pair.Value
            Next
        End If
        Return New RemoteControlGrant(deviceId, keyId, deviceName, classCopy, verbCopy, True)
    End Function

    Public Function IsGranted(risk As RemoteControlRisk) As Boolean
        Return Classes.ContainsKey(risk)
    End Function

    ''' <summary>The chosen consent of a granted class; Ask for a class that is not granted (fail closed).</summary>
    Public Function ConsentFor(risk As RemoteControlRisk) As RemoteControlConsent
        Dim consent As RemoteControlConsent
        If Classes.TryGetValue(risk, consent) Then Return consent
        Return RemoteControlConsent.Ask
    End Function

    ''' <summary>Rule 9 (0.19): True when at least one command (or legacy class) is granted above no-access.</summary>
    Public Function HasAnyGrant() As Boolean
        If HasVerbGrants Then
            For Each level As RemoteControlGrantLevel In VerbLevels.Values
                If level <> RemoteControlGrantLevel.NoAccess Then Return True
            Next
            Return False
        End If
        Return Classes.Count > 0
    End Function

    ''' <summary>Effective access level for a single remote command (rule 9).</summary>
    Public Function LevelFor(verb As RemoteControlVerbInfo, Optional catalogue As IEnumerable(Of RemoteControlVerbInfo) = Nothing) As RemoteControlGrantLevel
        If verb Is Nothing Then Return RemoteControlGrantLevel.NoAccess
        If Not HasVerbGrants Then
            ' FMSWIN-0914: `file send` became remote after grants went per command, so no class grant of an older store
            ' ever showed it to the person - it is never taken over from one.
            If String.Equals(verb.Name, "file send", StringComparison.Ordinal) Then Return RemoteControlGrantLevel.NoAccess
            Dim consent As RemoteControlConsent
            If Not Classes.TryGetValue(verb.Risk, consent) Then Return RemoteControlGrantLevel.NoAccess
            Dim raw As RemoteControlGrantLevel = If(consent = RemoteControlConsent.Always, RemoteControlGrantLevel.Always, RemoteControlGrantLevel.Ask)
            Return RemoteControlGrantLevels.ClampFor(verb.Confirm, raw)
        End If

        Dim stored As RemoteControlGrantLevel
        If VerbLevels.TryGetValue(verb.Name, stored) Then
            Return RemoteControlGrantLevels.ClampFor(verb.Confirm, stored)
        End If

        If RemoteControlBaseVerbs.IsBaseVerb(verb.Name) Then
            For Each baseName As String In RemoteControlBaseVerbs.Names
                If VerbLevels.TryGetValue(baseName, stored) Then
                    Return RemoteControlGrantLevels.ClampFor(verb.Confirm, stored)
                End If
            Next
        End If

        ' Rule 9 (0.19): a newly added command in class safe starts at always iff every other safe command stands at always;
        ' every newly added command outside safe starts at no-access.
        If verb.Risk = RemoteControlRisk.Safe AndAlso catalogue IsNot Nothing Then
            Dim anyExistingSafe As Boolean = False
            Dim allExistingSafeAlways As Boolean = True
            For Each candidate As RemoteControlVerbInfo In catalogue
                If candidate Is Nothing OrElse candidate.Risk <> RemoteControlRisk.Safe Then Continue For
                If String.Equals(candidate.Name, verb.Name, StringComparison.Ordinal) Then Continue For
                Dim candidateLevel As RemoteControlGrantLevel
                If Not VerbLevels.TryGetValue(candidate.Name, candidateLevel) Then Continue For
                anyExistingSafe = True
                Dim effective As RemoteControlGrantLevel = RemoteControlGrantLevels.ClampFor(candidate.Confirm, candidateLevel)
                If effective <> RemoteControlGrantLevels.ClampFor(candidate.Confirm, RemoteControlGrantLevel.Always) Then
                    allExistingSafeAlways = False
                    Exit For
                End If
            Next
            If anyExistingSafe AndAlso allExistingSafeAlways Then
                Return RemoteControlGrantLevels.ClampFor(verb.Confirm, RemoteControlGrantLevel.Always)
            End If
        End If

        Return RemoteControlGrantLevel.NoAccess
    End Function

    ''' <summary>Rule 9 (0.19): losslessly migrates legacy class grants to per-command grants, resolves newly added commands,
    ''' clamps confirm: device commands, and recomputes the backward-compatible lowest-level class map.</summary>
    Public Function Migrate(catalogue As IEnumerable(Of RemoteControlVerbInfo)) As RemoteControlGrant
        Dim catList As List(Of RemoteControlVerbInfo) = ToVerbList(catalogue)
        If catList.Count = 0 Then Return Me

        Dim nextVerbs As Dictionary(Of String, RemoteControlGrantLevel) = CopyVerbs(VerbLevels)
        For Each info As RemoteControlVerbInfo In catList
            Dim current As RemoteControlGrantLevel = LevelFor(info, catList)
            nextVerbs(info.Name) = RemoteControlGrantLevels.ClampFor(info.Confirm, current)
        Next
        Dim nextClasses As Dictionary(Of RemoteControlRisk, RemoteControlConsent) = ComputeLowestClasses(nextVerbs, catList)
        If HasVerbGrants AndAlso SameVerbs(VerbLevels, nextVerbs) AndAlso SameClasses(Classes, nextClasses) Then Return Me
        Return New RemoteControlGrant(DeviceId, KeyId, DeviceName, nextClasses, nextVerbs, True)
    End Function

    ''' <summary>Sets the level of one command (or all four base verbs when <paramref name="verb"/> is a base verb).</summary>
    Public Function WithVerb(verb As RemoteControlVerbInfo, level As RemoteControlGrantLevel,
                             catalogue As IEnumerable(Of RemoteControlVerbInfo)) As RemoteControlGrant
        If verb Is Nothing Then Return Me
        Dim catList As List(Of RemoteControlVerbInfo) = ToVerbList(catalogue)
        Dim migrated As RemoteControlGrant = Migrate(catList)
        Dim nextVerbs As Dictionary(Of String, RemoteControlGrantLevel) = CopyVerbs(migrated.VerbLevels)
        Dim clamped As RemoteControlGrantLevel = RemoteControlGrantLevels.ClampFor(verb.Confirm, level)
        If RemoteControlBaseVerbs.IsBaseVerb(verb.Name) Then
            For Each baseName As String In RemoteControlBaseVerbs.Names
                Dim info As RemoteControlVerbInfo = FindVerb(catList, baseName)
                If info IsNot Nothing Then
                    nextVerbs(baseName) = RemoteControlGrantLevels.ClampFor(info.Confirm, clamped)
                ElseIf nextVerbs.ContainsKey(baseName) OrElse String.Equals(baseName, verb.Name, StringComparison.Ordinal) Then
                    nextVerbs(baseName) = clamped
                End If
            Next
        Else
            nextVerbs(verb.Name) = clamped
        End If
        Dim nextClasses As Dictionary(Of RemoteControlRisk, RemoteControlConsent) = ComputeLowestClasses(nextVerbs, catList)
        Return New RemoteControlGrant(DeviceId, KeyId, DeviceName, nextClasses, nextVerbs, True)
    End Function

    ''' <summary>Sets every command of <paramref name="risk"/> in <paramref name="catalogue"/> to <paramref name="level"/> (clamped for confirm: device).</summary>
    Public Function WithClassLevel(risk As RemoteControlRisk, level As RemoteControlGrantLevel,
                                   catalogue As IEnumerable(Of RemoteControlVerbInfo)) As RemoteControlGrant
        Dim catList As List(Of RemoteControlVerbInfo) = ToVerbList(catalogue)
        If catList.Count = 0 Then
            If level = RemoteControlGrantLevel.NoAccess Then Return WithoutClass(risk)
            Return WithClass(risk, If(level = RemoteControlGrantLevel.Always, RemoteControlConsent.Always, RemoteControlConsent.Ask))
        End If
        Dim migrated As RemoteControlGrant = Migrate(catList)
        Dim nextVerbs As Dictionary(Of String, RemoteControlGrantLevel) = CopyVerbs(migrated.VerbLevels)
        For Each info As RemoteControlVerbInfo In catList
            If info.Risk = risk Then
                nextVerbs(info.Name) = RemoteControlGrantLevels.ClampFor(info.Confirm, level)
            End If
        Next
        Dim nextClasses As Dictionary(Of RemoteControlRisk, RemoteControlConsent) = ComputeLowestClasses(nextVerbs, catList)
        Return New RemoteControlGrant(DeviceId, KeyId, DeviceName, nextClasses, nextVerbs, True)
    End Function

    ''' <summary>Sets every command in <paramref name="catalogue"/> to <paramref name="level"/> (clamped for confirm: device).</summary>
    Public Function WithAllLevels(level As RemoteControlGrantLevel, catalogue As IEnumerable(Of RemoteControlVerbInfo)) As RemoteControlGrant
        Dim catList As List(Of RemoteControlVerbInfo) = ToVerbList(catalogue)
        Dim migrated As RemoteControlGrant = Migrate(catList)
        Dim nextVerbs As Dictionary(Of String, RemoteControlGrantLevel) = CopyVerbs(migrated.VerbLevels)
        For Each info As RemoteControlVerbInfo In catList
            nextVerbs(info.Name) = RemoteControlGrantLevels.ClampFor(info.Confirm, level)
        Next
        Dim nextClasses As Dictionary(Of RemoteControlRisk, RemoteControlConsent) = ComputeLowestClasses(nextVerbs, catList)
        Return New RemoteControlGrant(DeviceId, KeyId, DeviceName, nextClasses, nextVerbs, True)
    End Function

    ''' <summary>Sets every safe command to always (clamped) and every non-safe command to no-access.</summary>
    Public Function WithSafeOnly(catalogue As IEnumerable(Of RemoteControlVerbInfo)) As RemoteControlGrant
        Dim catList As List(Of RemoteControlVerbInfo) = ToVerbList(catalogue)
        Dim migrated As RemoteControlGrant = Migrate(catList)
        Dim nextVerbs As Dictionary(Of String, RemoteControlGrantLevel) = CopyVerbs(migrated.VerbLevels)
        For Each info As RemoteControlVerbInfo In catList
            Dim raw As RemoteControlGrantLevel = If(info.Risk = RemoteControlRisk.Safe, RemoteControlGrantLevel.Always, RemoteControlGrantLevel.NoAccess)
            nextVerbs(info.Name) = RemoteControlGrantLevels.ClampFor(info.Confirm, raw)
        Next
        Dim nextClasses As Dictionary(Of RemoteControlRisk, RemoteControlConsent) = ComputeLowestClasses(nextVerbs, catList)
        Return New RemoteControlGrant(DeviceId, KeyId, DeviceName, nextClasses, nextVerbs, True)
    End Function

    ''' <summary>Summary token for setup status classes map: Nothing when all commands in the class are no-access,
    ''' "ask" when all are ask, "always" when all are always, or "mixed" when commands in the class differ.</summary>
    Public Function ClassSummary(risk As RemoteControlRisk, catalogue As IEnumerable(Of RemoteControlVerbInfo)) As String
        Dim catList As List(Of RemoteControlVerbInfo) = ToVerbList(catalogue)
        Dim seen As Boolean = False
        Dim uniform As RemoteControlGrantLevel = RemoteControlGrantLevel.NoAccess
        For Each info As RemoteControlVerbInfo In catList
            If info.Risk <> risk Then Continue For
            Dim lvl As RemoteControlGrantLevel = LevelFor(info, catList)
            If Not seen Then
                seen = True
                uniform = lvl
            ElseIf lvl <> uniform Then
                Return "mixed"
            End If
        Next
        If Not seen OrElse uniform = RemoteControlGrantLevel.NoAccess Then Return Nothing
        Return RemoteControlGrantLevels.Token(uniform)
    End Function

    ''' <summary>Grants the class (or changes its consent).</summary>
    Public Function WithClass(risk As RemoteControlRisk, consent As RemoteControlConsent) As RemoteControlGrant
        Dim copy As New Dictionary(Of RemoteControlRisk, RemoteControlConsent)()
        For Each pair As KeyValuePair(Of RemoteControlRisk, RemoteControlConsent) In Classes
            copy(pair.Key) = pair.Value
        Next
        copy(risk) = consent
        Return New RemoteControlGrant(DeviceId, KeyId, DeviceName, copy, CopyVerbs(VerbLevels), HasVerbGrants)
    End Function

    Public Function WithoutClass(risk As RemoteControlRisk) As RemoteControlGrant
        Dim copy As New Dictionary(Of RemoteControlRisk, RemoteControlConsent)()
        For Each pair As KeyValuePair(Of RemoteControlRisk, RemoteControlConsent) In Classes
            If pair.Key <> risk Then copy(pair.Key) = pair.Value
        Next
        Return New RemoteControlGrant(DeviceId, KeyId, DeviceName, copy, CopyVerbs(VerbLevels), HasVerbGrants)
    End Function

    Public Overrides Function ToString() As String
        Return NameOf(RemoteControlGrant)
    End Function

    Private Shared Function CopyClasses(source As IReadOnlyDictionary(Of RemoteControlRisk, RemoteControlConsent)) As Dictionary(Of RemoteControlRisk, RemoteControlConsent)
        Dim copy As New Dictionary(Of RemoteControlRisk, RemoteControlConsent)()
        If source IsNot Nothing Then
            For Each pair As KeyValuePair(Of RemoteControlRisk, RemoteControlConsent) In source
                copy(pair.Key) = pair.Value
            Next
        End If
        Return copy
    End Function

    Private Shared Function CopyVerbs(source As IReadOnlyDictionary(Of String, RemoteControlGrantLevel)) As Dictionary(Of String, RemoteControlGrantLevel)
        Dim copy As New Dictionary(Of String, RemoteControlGrantLevel)(StringComparer.Ordinal)
        If source IsNot Nothing Then
            For Each pair As KeyValuePair(Of String, RemoteControlGrantLevel) In source
                copy(pair.Key) = pair.Value
            Next
        End If
        Return copy
    End Function

    Private Shared Function ToVerbList(catalogue As IEnumerable(Of RemoteControlVerbInfo)) As List(Of RemoteControlVerbInfo)
        Dim list As New List(Of RemoteControlVerbInfo)()
        If catalogue Is Nothing Then Return list
        For Each info As RemoteControlVerbInfo In catalogue
            If info IsNot Nothing AndAlso Not String.IsNullOrEmpty(info.Name) Then list.Add(info)
        Next
        Return list
    End Function

    Private Shared Function FindVerb(catList As List(Of RemoteControlVerbInfo), name As String) As RemoteControlVerbInfo
        For Each info As RemoteControlVerbInfo In catList
            If String.Equals(info.Name, name, StringComparison.Ordinal) Then Return info
        Next
        Return Nothing
    End Function

    Private Shared Function ComputeLowestClasses(verbs As Dictionary(Of String, RemoteControlGrantLevel),
                                                 catList As List(Of RemoteControlVerbInfo)) As Dictionary(Of RemoteControlRisk, RemoteControlConsent)
        Dim classes As New Dictionary(Of RemoteControlRisk, RemoteControlConsent)()
        For Each risk As RemoteControlRisk In RemoteControlRisks.All
            Dim anyInRisk As Boolean = False
            Dim lowest As RemoteControlGrantLevel = RemoteControlGrantLevel.Always
            For Each info As RemoteControlVerbInfo In catList
                If info.Risk <> risk Then Continue For
                anyInRisk = True
                Dim lvl As RemoteControlGrantLevel = RemoteControlGrantLevel.NoAccess
                verbs.TryGetValue(info.Name, lvl)
                lvl = RemoteControlGrantLevels.ClampFor(info.Confirm, lvl)
                If lvl < lowest Then lowest = lvl
            Next
            If anyInRisk AndAlso lowest <> RemoteControlGrantLevel.NoAccess Then
                classes(risk) = If(lowest = RemoteControlGrantLevel.Always, RemoteControlConsent.Always, RemoteControlConsent.Ask)
            End If
        Next
        Return classes
    End Function

    Private Shared Function SameVerbs(a As IReadOnlyDictionary(Of String, RemoteControlGrantLevel),
                                      b As Dictionary(Of String, RemoteControlGrantLevel)) As Boolean
        If a.Count <> b.Count Then Return False
        For Each pair As KeyValuePair(Of String, RemoteControlGrantLevel) In b
            Dim oldVal As RemoteControlGrantLevel
            If Not a.TryGetValue(pair.Key, oldVal) OrElse oldVal <> pair.Value Then Return False
        Next
        Return True
    End Function

    Private Shared Function SameClasses(a As IReadOnlyDictionary(Of RemoteControlRisk, RemoteControlConsent),
                                        b As Dictionary(Of RemoteControlRisk, RemoteControlConsent)) As Boolean
        If a.Count <> b.Count Then Return False
        For Each pair As KeyValuePair(Of RemoteControlRisk, RemoteControlConsent) In b
            Dim oldVal As RemoteControlConsent
            If Not a.TryGetValue(pair.Key, oldVal) OrElse oldVal <> pair.Value Then Return False
        Next
        Return True
    End Function

End Class

''' <summary>
''' The persisted state of the listening feature of one program: the switch of rule 8 (OFF by default and after every
''' reset) and, per account entry, the ticked controllers with their grants (rule 9), the local new-device default
''' template, and durable per-carrier first-sight / blocked-device history. Immutable.
''' </summary>
Public NotInheritable Class RemoteControlSettings

    ''' <summary>Synthetic device id held by local per-carrier new-device default templates (never stored in controllers[]).</summary>
    Public Const NewDeviceTemplateDeviceId As String = "__new-devices__"

    Private ReadOnly _entries As IReadOnlyDictionary(Of String, IReadOnlyDictionary(Of String, RemoteControlGrant))
    Private ReadOnly _newDeviceTemplates As IReadOnlyDictionary(Of String, RemoteControlGrant)
    Private ReadOnly _knownDevices As IReadOnlyDictionary(Of String, IReadOnlyDictionary(Of String, String))
    Private ReadOnly _blockedDevices As IReadOnlyDictionary(Of String, HashSet(Of String))

    ''' <summary>Rule 8: "listen to commands from my other devices".</summary>
    Public ReadOnly Property ListeningOn As Boolean

    ''' <summary>REMOTE-CONTROL 0.29 rule 32 (P1): local-only target access mode (never serialized, never imported, defaults to Strict).</summary>
    Public ReadOnly Property AccessMode As RemoteControlAccessMode

    Private Sub New(listeningOn As Boolean,
                    entries As Dictionary(Of String, IReadOnlyDictionary(Of String, RemoteControlGrant)),
                    Optional newDeviceTemplates As Dictionary(Of String, RemoteControlGrant) = Nothing,
                    Optional knownDevices As Dictionary(Of String, IReadOnlyDictionary(Of String, String)) = Nothing,
                    Optional blockedDevices As Dictionary(Of String, HashSet(Of String)) = Nothing,
                    Optional accessMode As RemoteControlAccessMode = RemoteControlAccessMode.Strict)
        Me.ListeningOn = listeningOn
        Me.AccessMode = accessMode
        _entries = entries
        _newDeviceTemplates = If(newDeviceTemplates, New Dictionary(Of String, RemoteControlGrant)(StringComparer.Ordinal))
        _knownDevices = If(knownDevices, New Dictionary(Of String, IReadOnlyDictionary(Of String, String))(StringComparer.Ordinal))
        _blockedDevices = If(blockedDevices, New Dictionary(Of String, HashSet(Of String))(StringComparer.Ordinal))
    End Sub

    ''' <summary>Sets the local-only access mode while preserving all strict grants, templates, and device history.</summary>
    Public Function WithAccessMode(mode As RemoteControlAccessMode) As RemoteControlSettings
        If Me.AccessMode = mode Then Return Me
        Return New RemoteControlSettings(ListeningOn, CopyEntries(Nothing, Nothing), CopyTemplates(), CopyKnown(), CopyBlocked(), mode)
    End Function

    ''' <summary>Off on install and after every reset; no entry, no controller, empty templates and history.</summary>
    Public Shared ReadOnly Property Off As RemoteControlSettings
        Get
            Return New RemoteControlSettings(False, New Dictionary(Of String, IReadOnlyDictionary(Of String, RemoteControlGrant))(StringComparer.Ordinal))
        End Get
    End Property

    Public ReadOnly Property EntryIds As IReadOnlyList(Of String)
        Get
            Dim union As New HashSet(Of String)(StringComparer.Ordinal)
            For Each k As String In _entries.Keys : union.Add(k) : Next
            For Each k As String In _newDeviceTemplates.Keys : union.Add(k) : Next
            For Each k As String In _knownDevices.Keys : union.Add(k) : Next
            For Each k As String In _blockedDevices.Keys : union.Add(k) : Next
            Dim list As New List(Of String)(union)
            list.Sort(StringComparer.Ordinal)
            Return list.AsReadOnly()
        End Get
    End Property

    Public Function Controllers(entryId As String) As IReadOnlyList(Of RemoteControlGrant)
        Dim list As New List(Of RemoteControlGrant)()
        Dim byDevice As IReadOnlyDictionary(Of String, RemoteControlGrant) = Nothing
        If _entries.TryGetValue(If(entryId, String.Empty), byDevice) Then list.AddRange(byDevice.Values)
        Return list.AsReadOnly()
    End Function

    ''' <summary>The grant of a ticked controller on that entry, or Nothing.</summary>
    Public Function Controller(entryId As String, deviceId As String) As RemoteControlGrant
        Dim byDevice As IReadOnlyDictionary(Of String, RemoteControlGrant) = Nothing
        Dim grant As RemoteControlGrant = Nothing
        If _entries.TryGetValue(If(entryId, String.Empty), byDevice) AndAlso byDevice.TryGetValue(If(deviceId, String.Empty), grant) Then Return grant
        Return Nothing
    End Function

    ''' <summary>The local new-device default template for <paramref name="entryId"/>, or Nothing when every command is at no-access.</summary>
    Public Function NewDeviceTemplate(entryId As String) As RemoteControlGrant
        Dim tpl As RemoteControlGrant = Nothing
        If _newDeviceTemplates.TryGetValue(If(entryId, String.Empty), tpl) Then Return tpl
        Return Nothing
    End Function

    ''' <summary>Sets or clears the local new-device default template for <paramref name="entryId"/>.</summary>
    Public Function WithNewDeviceTemplate(entryId As String, template As RemoteControlGrant) As RemoteControlSettings
        Dim key As String = If(entryId, String.Empty)
        Dim nextTemplates As Dictionary(Of String, RemoteControlGrant) = CopyTemplates()
        If template Is Nothing OrElse Not template.HasAnyGrant() Then
            nextTemplates.Remove(key)
        Else
            Dim normalized As RemoteControlGrant = If(template.HasVerbGrants,
                RemoteControlGrant.WithVerbLevels(NewDeviceTemplateDeviceId, String.Empty, String.Empty, template.VerbLevels, template.Classes),
                RemoteControlGrant.WithClasses(NewDeviceTemplateDeviceId, String.Empty, String.Empty, template.Classes))
            nextTemplates(key) = normalized
        End If
        Return New RemoteControlSettings(ListeningOn, CopyEntries(Nothing, Nothing), nextTemplates, CopyKnown(), CopyBlocked(), AccessMode)
    End Function

    ''' <summary>Clears the local new-device default template for <paramref name="entryId"/>.</summary>
    Public Function WithoutNewDeviceTemplate(entryId As String) As RemoteControlSettings
        Return WithNewDeviceTemplate(entryId, Nothing)
    End Function

    ''' <summary>Clears all local new-device default templates across every entry (e.g. profile reset).</summary>
    Public Function WithoutAllNewDeviceTemplates() As RemoteControlSettings
        If _newDeviceTemplates.Count = 0 Then Return Me
        Return New RemoteControlSettings(ListeningOn, CopyEntries(Nothing, Nothing),
                                         New Dictionary(Of String, RemoteControlGrant)(StringComparer.Ordinal),
                                         CopyKnown(), CopyBlocked(), AccessMode)
    End Function

    ''' <summary>First-seen devices recorded for <paramref name="entryId"/> (deviceId -&gt; trusted keyId).</summary>
    Public Function KnownDevices(entryId As String) As IReadOnlyDictionary(Of String, String)
        Dim map As IReadOnlyDictionary(Of String, String) = Nothing
        If _knownDevices.TryGetValue(If(entryId, String.Empty), map) Then Return map
        Return New Dictionary(Of String, String)(StringComparer.Ordinal)
    End Function

    ''' <summary>Revoked or key-changed device ids for <paramref name="entryId"/> that must never auto-inherit new-devices.</summary>
    Public Function BlockedDevices(entryId As String) As IReadOnlyCollection(Of String)
        Dim setIds As HashSet(Of String) = Nothing
        If _blockedDevices.TryGetValue(If(entryId, String.Empty), setIds) Then
            Return New List(Of String)(setIds).AsReadOnly()
        End If
        Return Array.Empty(Of String)()
    End Function

    ''' <summary>Records currently listed devices as known for <paramref name="entryId"/> without overwriting existing keys.
    ''' A deviceId already known under a different key is added to <see cref="BlockedDevices"/>.</summary>
    Public Function WithKnownDevices(entryId As String, devices As IEnumerable(Of KeyValuePair(Of String, String))) As RemoteControlSettings
        If devices Is Nothing Then Return Me
        Dim key As String = If(entryId, String.Empty)
        Dim nextKnown As Dictionary(Of String, IReadOnlyDictionary(Of String, String)) = CopyKnown()
        Dim nextBlocked As Dictionary(Of String, HashSet(Of String)) = CopyBlocked()
        Dim entryKnown As Dictionary(Of String, String) = CloneKnownForEntry(nextKnown, key)
        Dim entryBlocked As HashSet(Of String) = CloneBlockedForEntry(nextBlocked, key)
        Dim changed As Boolean = False
        For Each pair As KeyValuePair(Of String, String) In devices
            If String.IsNullOrEmpty(pair.Key) OrElse String.IsNullOrEmpty(pair.Value) Then Continue For
            Dim existingKey As String = Nothing
            If entryKnown.TryGetValue(pair.Key, existingKey) Then
                If Not String.Equals(existingKey, pair.Value, StringComparison.Ordinal) AndAlso entryBlocked.Add(pair.Key) Then
                    changed = True
                End If
            Else
                entryKnown(pair.Key) = pair.Value
                changed = True
            End If
        Next
        If Not changed Then Return Me
        nextKnown(key) = entryKnown
        nextBlocked(key) = entryBlocked
        Return New RemoteControlSettings(ListeningOn, CopyEntries(Nothing, Nothing), CopyTemplates(), nextKnown, nextBlocked, AccessMode)
    End Function

    ''' <summary>Adds device ids to <see cref="BlockedDevices"/> for <paramref name="entryId"/> without polluting <see cref="KnownDevices"/>.</summary>
    Friend Function WithBlockedDevices(entryId As String, deviceIds As IEnumerable(Of String)) As RemoteControlSettings
        If deviceIds Is Nothing Then Return Me
        Dim key As String = If(entryId, String.Empty)
        Dim nextBlocked As Dictionary(Of String, HashSet(Of String)) = CopyBlocked()
        Dim entryBlocked As HashSet(Of String) = CloneBlockedForEntry(nextBlocked, key)
        Dim changed As Boolean = False
        For Each id As String In deviceIds
            If Not String.IsNullOrEmpty(id) AndAlso entryBlocked.Add(id) Then changed = True
        Next
        If Not changed Then Return Me
        nextBlocked(key) = entryBlocked
        Return New RemoteControlSettings(ListeningOn, CopyEntries(Nothing, Nothing), CopyTemplates(), CopyKnown(), nextBlocked, AccessMode)
    End Function

    ''' <summary>True when any entry holds controller grants, a non-empty new-device template, or durable device history.</summary>
    Public Function HasAnyPersistedData() As Boolean
        For Each entryId As String In EntryIds
            If Controllers(entryId).Count > 0 Then Return True
            Dim tpl As RemoteControlGrant = NewDeviceTemplate(entryId)
            If tpl IsNot Nothing AndAlso tpl.HasAnyGrant() Then Return True
            If KnownDevices(entryId).Count > 0 Then Return True
            If BlockedDevices(entryId).Count > 0 Then Return True
        Next
        Return False
    End Function

    Public Function WithListening(isOn As Boolean) As RemoteControlSettings
        Return New RemoteControlSettings(isOn, CopyEntries(Nothing, Nothing), CopyTemplates(), CopyKnown(), CopyBlocked(), AccessMode)
    End Function

    ''' <summary>Ticks a controller: it gets the defaults of rule 9 and 10. Ticking one that is already ticked with the same key
    ''' changes nothing; with another key it starts again from the defaults.</summary>
    Public Function TickController(entryId As String, deviceId As String, keyId As String, deviceName As String) As RemoteControlSettings
        Dim existing As RemoteControlGrant = Controller(entryId, deviceId)
        If existing IsNot Nothing AndAlso String.Equals(existing.KeyId, keyId, StringComparison.Ordinal) Then Return Me
        Return WithController(entryId, RemoteControlGrant.NewController(deviceId, keyId, deviceName))
    End Function

    ''' <summary>Rule 9 (0.19): ticks a controller using per-command defaults (safe commands at always, others at no-access).</summary>
    Public Function TickController(entryId As String, deviceId As String, keyId As String, deviceName As String,
                                   catalogue As IEnumerable(Of RemoteControlVerbInfo)) As RemoteControlSettings
        Dim existing As RemoteControlGrant = Controller(entryId, deviceId)
        If existing IsNot Nothing AndAlso String.Equals(existing.KeyId, keyId, StringComparison.Ordinal) Then Return Me
        Return WithController(entryId, RemoteControlGrant.NewController(deviceId, keyId, deviceName, catalogue))
    End Function

    ''' <summary>Stores a grant (a new or a changed one) for its controller on that entry.</summary>
    Public Function WithController(entryId As String, grant As RemoteControlGrant) As RemoteControlSettings
        If grant Is Nothing Then Throw New ArgumentNullException(NameOf(grant))
        Return New RemoteControlSettings(ListeningOn, CopyEntries(If(entryId, String.Empty), grant), CopyTemplates(), CopyKnown(), CopyBlocked(), AccessMode)
    End Function

    ''' <summary>Stores <paramref name="grant"/> when at least one command or class is granted, or removes the controller when none is.</summary>
    Public Function WithControllerOrDrop(entryId As String, grant As RemoteControlGrant) As RemoteControlSettings
        If grant Is Nothing Then Return Me
        If Not grant.HasAnyGrant() Then Return WithoutController(entryId, grant.DeviceId)
        Return WithController(entryId, grant)
    End Function

    ''' <summary>Rule 9 (0.19/0.26): migrates all legacy class grants and new-device templates across every entry to per-command grants for <paramref name="catalogue"/>.</summary>
    Public Function MigrateForCatalogue(catalogue As IEnumerable(Of RemoteControlVerbInfo)) As RemoteControlSettings
        Dim catList As List(Of RemoteControlVerbInfo) = ToVerbListStatic(catalogue)
        If catList.Count = 0 Then Return Me
        Dim anyChanged As Boolean = False
        Dim nextEntries As New Dictionary(Of String, IReadOnlyDictionary(Of String, RemoteControlGrant))(StringComparer.Ordinal)
        For Each entry As KeyValuePair(Of String, IReadOnlyDictionary(Of String, RemoteControlGrant)) In _entries
            Dim nextByDevice As New Dictionary(Of String, RemoteControlGrant)(StringComparer.Ordinal)
            For Each pair As KeyValuePair(Of String, RemoteControlGrant) In entry.Value
                Dim migrated As RemoteControlGrant = pair.Value.Migrate(catList)
                If Not Object.ReferenceEquals(migrated, pair.Value) Then anyChanged = True
                nextByDevice(pair.Key) = migrated
            Next
            nextEntries(entry.Key) = nextByDevice
        Next
        Dim nextTemplates As New Dictionary(Of String, RemoteControlGrant)(StringComparer.Ordinal)
        For Each pair As KeyValuePair(Of String, RemoteControlGrant) In _newDeviceTemplates
            Dim migrated As RemoteControlGrant = pair.Value.Migrate(catList)
            If Not Object.ReferenceEquals(migrated, pair.Value) Then anyChanged = True
            nextTemplates(pair.Key) = migrated
        Next
        If Not anyChanged Then Return Me
        Return New RemoteControlSettings(ListeningOn, nextEntries, nextTemplates, CopyKnown(), CopyBlocked(), AccessMode)
    End Function

    ''' <summary>Drops a controller and its grants at once (rule 9).</summary>
    Public Function WithoutController(entryId As String, deviceId As String) As RemoteControlSettings
        Dim copy As Dictionary(Of String, IReadOnlyDictionary(Of String, RemoteControlGrant)) = CopyEntries(Nothing, Nothing)
        Dim byDevice As IReadOnlyDictionary(Of String, RemoteControlGrant) = Nothing
        If copy.TryGetValue(If(entryId, String.Empty), byDevice) Then
            Dim rest As New Dictionary(Of String, RemoteControlGrant)(StringComparer.Ordinal)
            For Each pair As KeyValuePair(Of String, RemoteControlGrant) In byDevice
                If Not String.Equals(pair.Key, deviceId, StringComparison.Ordinal) Then rest(pair.Key) = pair.Value
            Next
            copy(If(entryId, String.Empty)) = rest
        End If
        Return New RemoteControlSettings(ListeningOn, copy, CopyTemplates(), CopyKnown(), CopyBlocked(), AccessMode)
    End Function

    ''' <summary>Removes an entry's grants, new-device template, known history, and blocked history (carrier sign-out).</summary>
    Public Function WithoutEntry(entryId As String) As RemoteControlSettings
        Dim key As String = If(entryId, String.Empty)
        Dim copy As Dictionary(Of String, IReadOnlyDictionary(Of String, RemoteControlGrant)) = CopyEntries(Nothing, Nothing)
        copy.Remove(key)
        Dim nextTemplates As Dictionary(Of String, RemoteControlGrant) = CopyTemplates()
        nextTemplates.Remove(key)
        Dim nextKnown As Dictionary(Of String, IReadOnlyDictionary(Of String, String)) = CopyKnown()
        nextKnown.Remove(key)
        Dim nextBlocked As Dictionary(Of String, HashSet(Of String)) = CopyBlocked()
        nextBlocked.Remove(key)
        Return New RemoteControlSettings(ListeningOn, copy, nextTemplates, nextKnown, nextBlocked, AccessMode)
    End Function

    ''' <summary>Rule 9: after a directory change a controller that is gone from the account, no longer holds e2e-v1 or presents
    ''' another key drops out of the list at once, and its grants with it.</summary>
    Public Function Reconcile(entryId As String, directory As IEnumerable(Of RemoteControlDirectoryDevice)) As RemoteControlSettings
        Dim unused As IReadOnlyList(Of RemoteControlGrant) = Nothing
        Return Reconcile(entryId, directory, Nothing, String.Empty, unused, allowInheritance:=False)
    End Function

    ''' <summary>REMOTE-CONTROL 0.26 rule 9: reconciles grants against <paramref name="directory"/>, records durable first-sight and
    ''' revoked/key-changed history, and optionally inherits the entry's <c>new-devices</c> template onto genuinely first-seen e2e-v1 devices.</summary>
    Public Function Reconcile(entryId As String,
                              directory As IEnumerable(Of RemoteControlDirectoryDevice),
                              catalogue As IEnumerable(Of RemoteControlVerbInfo),
                              ownDeviceId As String,
                              ByRef inherited As IReadOnlyList(Of RemoteControlGrant),
                              Optional allowInheritance As Boolean = True) As RemoteControlSettings
        Dim key As String = If(entryId, String.Empty)
        Dim selfId As String = If(ownDeviceId, String.Empty)
        Dim catList As List(Of RemoteControlVerbInfo) = ToVerbListStatic(catalogue)
        Dim live As New Dictionary(Of String, RemoteControlDirectoryDevice)(StringComparer.Ordinal)
        If directory IsNot Nothing Then
            For Each device As RemoteControlDirectoryDevice In directory
                If device IsNot Nothing AndAlso Not String.IsNullOrEmpty(device.DeviceId) Then
                    live(device.DeviceId) = device
                End If
            Next
        End If

        Dim nextEntries As Dictionary(Of String, IReadOnlyDictionary(Of String, RemoteControlGrant)) = CopyEntries(Nothing, Nothing)
        Dim nextByDevice As New Dictionary(Of String, RemoteControlGrant)(StringComparer.Ordinal)
        Dim existingByDevice As IReadOnlyDictionary(Of String, RemoteControlGrant) = Nothing
        If nextEntries.TryGetValue(key, existingByDevice) Then
            For Each pair As KeyValuePair(Of String, RemoteControlGrant) In existingByDevice
                nextByDevice(pair.Key) = pair.Value
            Next
        End If

        Dim nextKnown As Dictionary(Of String, IReadOnlyDictionary(Of String, String)) = CopyKnown()
        Dim entryKnown As Dictionary(Of String, String) = CloneKnownForEntry(nextKnown, key)
        Dim nextBlocked As Dictionary(Of String, HashSet(Of String)) = CopyBlocked()
        Dim entryBlocked As HashSet(Of String) = CloneBlockedForEntry(nextBlocked, key)

        Dim controllersChanged As Boolean = False
        Dim knownChanged As Boolean = False
        Dim blockedChanged As Boolean = False

        ' Seed known history from any existing grants (upgrade safety).
        For Each grant As RemoteControlGrant In nextByDevice.Values
            If Not String.IsNullOrEmpty(grant.DeviceId) AndAlso Not String.IsNullOrEmpty(grant.KeyId) AndAlso Not entryKnown.ContainsKey(grant.DeviceId) Then
                entryKnown(grant.DeviceId) = grant.KeyId
                knownChanged = True
            End If
        Next

        ' Drop grants whose device left the directory, lost e2e-v1, or changed key; block those ids permanently for auto-inheritance.
        For Each grant As RemoteControlGrant In New List(Of RemoteControlGrant)(nextByDevice.Values)
            Dim device As RemoteControlDirectoryDevice = Nothing
            If Not live.TryGetValue(grant.DeviceId, device) OrElse Not device.HoldsE2e OrElse Not String.Equals(device.KeyId, grant.KeyId, StringComparison.Ordinal) Then
                nextByDevice.Remove(grant.DeviceId)
                controllersChanged = True
                If entryBlocked.Add(grant.DeviceId) Then blockedChanged = True
            End If
        Next

        ' Mark any previously known device that disappeared, lost e2e-v1, or changed key as blocked.
        For Each pair As KeyValuePair(Of String, String) In New List(Of KeyValuePair(Of String, String))(entryKnown)
            If selfId.Length > 0 AndAlso String.Equals(pair.Key, selfId, StringComparison.Ordinal) Then Continue For
            Dim device As RemoteControlDirectoryDevice = Nothing
            If Not live.TryGetValue(pair.Key, device) OrElse Not device.HoldsE2e OrElse
               String.IsNullOrEmpty(device.KeyId) OrElse Not String.Equals(device.KeyId, pair.Value, StringComparison.Ordinal) Then
                If entryBlocked.Add(pair.Key) Then blockedChanged = True
            End If
        Next

        Dim template As RemoteControlGrant = NewDeviceTemplate(key)
        If template IsNot Nothing AndAlso catList.Count > 0 Then
            template = template.Migrate(catList)
        End If
        Dim canInherit As Boolean = allowInheritance AndAlso template IsNot Nothing AndAlso template.HasAnyGrant() AndAlso catList.Count > 0
        Dim inheritedList As New List(Of RemoteControlGrant)()

        For Each device As RemoteControlDirectoryDevice In live.Values
            If selfId.Length > 0 AndAlso String.Equals(device.DeviceId, selfId, StringComparison.Ordinal) Then Continue For
            If Not device.HoldsE2e OrElse String.IsNullOrEmpty(device.KeyId) Then Continue For
            If entryBlocked.Contains(device.DeviceId) Then Continue For
            If entryKnown.ContainsKey(device.DeviceId) Then Continue For

            entryKnown(device.DeviceId) = device.KeyId
            knownChanged = True

            If canInherit AndAlso Not nextByDevice.ContainsKey(device.DeviceId) Then
                Dim granted As RemoteControlGrant = template.ForController(device.DeviceId, device.KeyId, device.DeviceName, catList)
                If granted.HasAnyGrant() Then
                    nextByDevice(device.DeviceId) = granted
                    controllersChanged = True
                    inheritedList.Add(granted)
                End If
            End If
        Next

        inherited = inheritedList.AsReadOnly()
        If Not controllersChanged AndAlso Not knownChanged AndAlso Not blockedChanged Then Return Me

        If controllersChanged Then
            If nextByDevice.Count > 0 OrElse nextEntries.ContainsKey(key) Then
                nextEntries(key) = nextByDevice
            End If
        End If
        If entryKnown.Count > 0 OrElse nextKnown.ContainsKey(key) Then nextKnown(key) = entryKnown
        If entryBlocked.Count > 0 OrElse nextBlocked.ContainsKey(key) Then nextBlocked(key) = entryBlocked
        Return New RemoteControlSettings(ListeningOn, nextEntries, CopyTemplates(), nextKnown, nextBlocked, AccessMode)
    End Function

    Private Shared Function ToVerbListStatic(catalogue As IEnumerable(Of RemoteControlVerbInfo)) As List(Of RemoteControlVerbInfo)
        Dim list As New List(Of RemoteControlVerbInfo)()
        If catalogue Is Nothing Then Return list
        For Each info As RemoteControlVerbInfo In catalogue
            If info IsNot Nothing AndAlso Not String.IsNullOrEmpty(info.Name) Then list.Add(info)
        Next
        Return list
    End Function

    Private Function CopyTemplates() As Dictionary(Of String, RemoteControlGrant)
        Dim copy As New Dictionary(Of String, RemoteControlGrant)(StringComparer.Ordinal)
        For Each pair As KeyValuePair(Of String, RemoteControlGrant) In _newDeviceTemplates
            If pair.Value IsNot Nothing Then copy(pair.Key) = pair.Value
        Next
        Return copy
    End Function

    Private Function CopyKnown() As Dictionary(Of String, IReadOnlyDictionary(Of String, String))
        Dim copy As New Dictionary(Of String, IReadOnlyDictionary(Of String, String))(StringComparer.Ordinal)
        For Each entry As KeyValuePair(Of String, IReadOnlyDictionary(Of String, String)) In _knownDevices
            Dim inner As New Dictionary(Of String, String)(StringComparer.Ordinal)
            For Each pair As KeyValuePair(Of String, String) In entry.Value
                inner(pair.Key) = pair.Value
            Next
            copy(entry.Key) = inner
        Next
        Return copy
    End Function

    Private Function CopyBlocked() As Dictionary(Of String, HashSet(Of String))
        Dim copy As New Dictionary(Of String, HashSet(Of String))(StringComparer.Ordinal)
        For Each entry As KeyValuePair(Of String, HashSet(Of String)) In _blockedDevices
            copy(entry.Key) = New HashSet(Of String)(entry.Value, StringComparer.Ordinal)
        Next
        Return copy
    End Function

    Private Shared Function CloneKnownForEntry(allKnown As Dictionary(Of String, IReadOnlyDictionary(Of String, String)), entryId As String) As Dictionary(Of String, String)
        Dim clone As New Dictionary(Of String, String)(StringComparer.Ordinal)
        Dim existing As IReadOnlyDictionary(Of String, String) = Nothing
        If allKnown.TryGetValue(entryId, existing) Then
            For Each pair As KeyValuePair(Of String, String) In existing
                clone(pair.Key) = pair.Value
            Next
        End If
        Return clone
    End Function

    Private Shared Function CloneBlockedForEntry(allBlocked As Dictionary(Of String, HashSet(Of String)), entryId As String) As HashSet(Of String)
        Dim clone As New HashSet(Of String)(StringComparer.Ordinal)
        Dim existing As HashSet(Of String) = Nothing
        If allBlocked.TryGetValue(entryId, existing) Then
            For Each id As String In existing
                clone.Add(id)
            Next
        End If
        Return clone
    End Function

    Private Function CopyEntries(replaceEntry As String, replaceGrant As RemoteControlGrant) As Dictionary(Of String, IReadOnlyDictionary(Of String, RemoteControlGrant))
        Dim copy As New Dictionary(Of String, IReadOnlyDictionary(Of String, RemoteControlGrant))(StringComparer.Ordinal)
        For Each entry As KeyValuePair(Of String, IReadOnlyDictionary(Of String, RemoteControlGrant)) In _entries
            Dim byDevice As New Dictionary(Of String, RemoteControlGrant)(StringComparer.Ordinal)
            For Each pair As KeyValuePair(Of String, RemoteControlGrant) In entry.Value
                byDevice(pair.Key) = pair.Value
            Next
            copy(entry.Key) = byDevice
        Next
        If replaceGrant IsNot Nothing Then
            Dim target As New Dictionary(Of String, RemoteControlGrant)(StringComparer.Ordinal)
            Dim current As IReadOnlyDictionary(Of String, RemoteControlGrant) = Nothing
            If copy.TryGetValue(replaceEntry, current) Then
                For Each pair As KeyValuePair(Of String, RemoteControlGrant) In current
                    target(pair.Key) = pair.Value
                Next
            End If
            target(replaceGrant.DeviceId) = replaceGrant
            copy(replaceEntry) = target
        End If
        Return copy
    End Function

    Public Overrides Function ToString() As String
        Return NameOf(RemoteControlSettings)
    End Function

End Class

''' <summary>The serialised form of <see cref="RemoteControlSettings"/>: one JSON object with v 1. Parsing fails CLOSED: text
''' that is not exactly this shape reads as the switch off with no controller, so a damaged or hand-edited file can
''' never open the feature.</summary>
Public Module RemoteControlSettingsJson

    Public Function Serialize(settings As RemoteControlSettings) As String
        If settings Is Nothing Then Throw New ArgumentNullException(NameOf(settings))
        Using stream As New MemoryStream()
            Using writer As New Utf8JsonWriter(stream)
                writer.WriteStartObject()
                writer.WriteNumber("v", 1)
                writer.WriteBoolean("listening", settings.ListeningOn)
                writer.WriteStartArray("entries")
                For Each entryId As String In settings.EntryIds
                    writer.WriteStartObject()
                    writer.WriteString("entry", entryId)
                    writer.WriteStartArray("controllers")
                    For Each grant As RemoteControlGrant In settings.Controllers(entryId)
                        writer.WriteStartObject()
                        writer.WriteString("deviceId", grant.DeviceId)
                        writer.WriteString("keyId", grant.KeyId)
                        writer.WriteString("name", grant.DeviceName)
                        WriteClassesAndVerbs(writer, grant)
                        writer.WriteEndObject()
                    Next
                    writer.WriteEndArray()
                    Dim template As RemoteControlGrant = settings.NewDeviceTemplate(entryId)
                    If template IsNot Nothing AndAlso template.HasAnyGrant() Then
                        writer.WriteStartObject("newDevices")
                        WriteClassesAndVerbs(writer, template)
                        writer.WriteEndObject()
                    End If
                    Dim known As IReadOnlyDictionary(Of String, String) = settings.KnownDevices(entryId)
                    If known.Count > 0 Then
                        writer.WriteStartObject("knownDevices")
                        For Each deviceId As String In known.Keys.OrderBy(Function(k) k, StringComparer.Ordinal)
                            writer.WriteString(deviceId, known(deviceId))
                        Next
                        writer.WriteEndObject()
                    End If
                    Dim blocked As IReadOnlyCollection(Of String) = settings.BlockedDevices(entryId)
                    If blocked.Count > 0 Then
                        writer.WriteStartArray("blockedDevices")
                        For Each deviceId As String In blocked.OrderBy(Function(k) k, StringComparer.Ordinal)
                            writer.WriteStringValue(deviceId)
                        Next
                        writer.WriteEndArray()
                    End If
                    writer.WriteEndObject()
                Next
                writer.WriteEndArray()
                writer.WriteEndObject()
            End Using
            Return Encoding.UTF8.GetString(stream.ToArray())
        End Using
    End Function

    ''' <summary>The settings in the text, or <see cref="RemoteControlSettings.Off"/> when the text is not exactly this shape.</summary>
    Public Function Parse(json As String) As RemoteControlSettings
        Dim settings As RemoteControlSettings = Nothing
        If TryParse(json, settings) Then Return settings
        Return RemoteControlSettings.Off
    End Function

    Public Function TryParse(json As String, ByRef settings As RemoteControlSettings) As Boolean
        settings = Nothing
        If String.IsNullOrWhiteSpace(json) Then Return False
        Try
            Using doc As JsonDocument = JsonDocument.Parse(json)
                Dim root As JsonElement = doc.RootElement
                If root.ValueKind <> JsonValueKind.Object Then Return False
                Dim v As JsonElement = Nothing
                Dim vNumber As Integer
                If Not root.TryGetProperty("v", v) OrElse v.ValueKind <> JsonValueKind.Number OrElse Not v.TryGetInt32(vNumber) OrElse vNumber <> 1 Then Return False

                Dim listening As Boolean = False
                Dim listeningElement As JsonElement = Nothing
                If root.TryGetProperty("listening", listeningElement) AndAlso listeningElement.ValueKind = JsonValueKind.True Then listening = True

                Dim result As RemoteControlSettings = RemoteControlSettings.Off.WithListening(listening).WithAccessMode(RemoteControlAccessMode.Strict)
                Dim entries As JsonElement = Nothing
                If root.TryGetProperty("entries", entries) AndAlso entries.ValueKind = JsonValueKind.Array Then
                    For Each entry As JsonElement In entries.EnumerateArray()
                        result = ReadEntry(result, entry)
                    Next
                End If
                ' REMOTE-CONTROL 0.29 rule 32 (P1): ignore any imported/tampered accessMode/mode property; always parse as Strict.
                settings = result.WithAccessMode(RemoteControlAccessMode.Strict)
                Return True
            End Using
        Catch ex As JsonException
            Return False
        End Try
    End Function

    Private Function ReadEntry(settings As RemoteControlSettings, entry As JsonElement) As RemoteControlSettings
        If entry.ValueKind <> JsonValueKind.Object Then Return settings
        Dim idElement As JsonElement = Nothing
        If Not entry.TryGetProperty("entry", idElement) OrElse idElement.ValueKind <> JsonValueKind.String Then Return settings
        Dim entryId As String = idElement.GetString()
        Dim result As RemoteControlSettings = settings
        Dim controllers As JsonElement = Nothing
        If entry.TryGetProperty("controllers", controllers) AndAlso controllers.ValueKind = JsonValueKind.Array Then
            For Each controller As JsonElement In controllers.EnumerateArray()
                Dim grant As RemoteControlGrant = ReadGrant(controller)
                If grant IsNot Nothing Then result = result.WithController(entryId, grant)
            Next
        End If
        Dim templateElement As JsonElement = Nothing
        If entry.TryGetProperty("newDevices", templateElement) AndAlso templateElement.ValueKind = JsonValueKind.Object Then
            Dim template As RemoteControlGrant = ReadTemplate(templateElement)
            If template IsNot Nothing AndAlso template.HasAnyGrant() Then
                result = result.WithNewDeviceTemplate(entryId, template)
            End If
        End If
        Dim knownElement As JsonElement = Nothing
        If entry.TryGetProperty("knownDevices", knownElement) AndAlso knownElement.ValueKind = JsonValueKind.Object Then
            Dim known As New List(Of KeyValuePair(Of String, String))()
            For Each prop As JsonProperty In knownElement.EnumerateObject()
                If prop.Value.ValueKind = JsonValueKind.String Then
                    Dim kem As String = prop.Value.GetString()
                    If Not String.IsNullOrEmpty(prop.Name) AndAlso Not String.IsNullOrEmpty(kem) Then
                        known.Add(New KeyValuePair(Of String, String)(prop.Name, kem))
                    End If
                End If
            Next
            If known.Count > 0 Then result = result.WithKnownDevices(entryId, known)
        End If
        Dim blockedElement As JsonElement = Nothing
        If entry.TryGetProperty("blockedDevices", blockedElement) AndAlso blockedElement.ValueKind = JsonValueKind.Array Then
            Dim blockedIds As New List(Of String)()
            For Each item As JsonElement In blockedElement.EnumerateArray()
                If item.ValueKind = JsonValueKind.String Then
                    Dim id As String = item.GetString()
                    If Not String.IsNullOrEmpty(id) Then blockedIds.Add(id)
                End If
            Next
            If blockedIds.Count > 0 Then
                result = result.WithBlockedDevices(entryId, blockedIds)
            End If
        End If
        Return result
    End Function

    Private Sub WriteClassesAndVerbs(writer As Utf8JsonWriter, grant As RemoteControlGrant)
        writer.WriteStartObject("classes")
        For Each risk As RemoteControlRisk In RemoteControlRisks.All
            If grant.IsGranted(risk) Then
                writer.WriteString(RemoteControlRisks.Token(risk), If(grant.ConsentFor(risk) = RemoteControlConsent.Always, "always", "ask"))
            End If
        Next
        writer.WriteEndObject()
        If grant.HasVerbGrants Then
            writer.WriteStartObject("verbs")
            For Each verbName As String In grant.VerbLevels.Keys.OrderBy(Function(k) k, StringComparer.Ordinal)
                writer.WriteString(verbName, RemoteControlGrantLevels.Token(grant.VerbLevels(verbName)))
            Next
            writer.WriteEndObject()
        End If
    End Sub

    Private Function ReadTemplate(obj As JsonElement) As RemoteControlGrant
        If obj.ValueKind <> JsonValueKind.Object Then Return Nothing
        Dim classes As List(Of KeyValuePair(Of RemoteControlRisk, RemoteControlConsent)) = ReadClasses(obj)
        Dim hasVerbs As Boolean = False
        Dim verbs As List(Of KeyValuePair(Of String, RemoteControlGrantLevel)) = ReadVerbs(obj, hasVerbs)
        If hasVerbs Then
            Return RemoteControlGrant.WithVerbLevels(RemoteControlSettings.NewDeviceTemplateDeviceId, String.Empty, String.Empty, verbs, classes)
        End If
        Return RemoteControlGrant.WithClasses(RemoteControlSettings.NewDeviceTemplateDeviceId, String.Empty, String.Empty, classes)
    End Function

    Private Function ReadClasses(obj As JsonElement) As List(Of KeyValuePair(Of RemoteControlRisk, RemoteControlConsent))
        Dim classes As New List(Of KeyValuePair(Of RemoteControlRisk, RemoteControlConsent))()
        Dim classesElement As JsonElement = Nothing
        If obj.TryGetProperty("classes", classesElement) AndAlso classesElement.ValueKind = JsonValueKind.Object Then
            For Each member As JsonProperty In classesElement.EnumerateObject()
                Dim risk As RemoteControlRisk
                If RemoteControlRisks.TryParse(member.Name, risk) Then
                    Dim consent As RemoteControlConsent = RemoteControlConsent.Ask
                    If member.Value.ValueKind = JsonValueKind.String AndAlso String.Equals(member.Value.GetString(), "always", StringComparison.Ordinal) Then consent = RemoteControlConsent.Always
                    classes.Add(New KeyValuePair(Of RemoteControlRisk, RemoteControlConsent)(risk, consent))
                End If
            Next
        End If
        Return classes
    End Function

    Private Function ReadVerbs(obj As JsonElement, ByRef hasVerbs As Boolean) As List(Of KeyValuePair(Of String, RemoteControlGrantLevel))
        Dim verbs As New List(Of KeyValuePair(Of String, RemoteControlGrantLevel))()
        hasVerbs = False
        Dim verbsElement As JsonElement = Nothing
        If obj.TryGetProperty("verbs", verbsElement) AndAlso verbsElement.ValueKind = JsonValueKind.Object Then
            hasVerbs = True
            For Each member As JsonProperty In verbsElement.EnumerateObject()
                Dim level As RemoteControlGrantLevel = RemoteControlGrantLevel.NoAccess
                If member.Value.ValueKind = JsonValueKind.String Then
                    RemoteControlGrantLevels.TryParse(member.Value.GetString(), level)
                End If
                verbs.Add(New KeyValuePair(Of String, RemoteControlGrantLevel)(member.Name, level))
            Next
        End If
        Return verbs
    End Function

    Private Function ReadGrant(controller As JsonElement) As RemoteControlGrant
        If controller.ValueKind <> JsonValueKind.Object Then Return Nothing
        Dim deviceId As String = ReadString(controller, "deviceId")
        Dim keyId As String = ReadString(controller, "keyId")
        If String.IsNullOrEmpty(deviceId) OrElse String.IsNullOrEmpty(keyId) Then Return Nothing
        Dim classes As List(Of KeyValuePair(Of RemoteControlRisk, RemoteControlConsent)) = ReadClasses(controller)
        Dim hasVerbs As Boolean = False
        Dim verbs As List(Of KeyValuePair(Of String, RemoteControlGrantLevel)) = ReadVerbs(controller, hasVerbs)
        Dim name As String = ReadString(controller, "name")
        If hasVerbs Then
            Return RemoteControlGrant.WithVerbLevels(deviceId, keyId, name, verbs, classes)
        End If
        Return RemoteControlGrant.WithClasses(deviceId, keyId, name, classes)
    End Function

    Private Function ReadString(element As JsonElement, name As String) As String
        Dim value As JsonElement = Nothing
        If element.TryGetProperty(name, value) AndAlso value.ValueKind = JsonValueKind.String Then Return value.GetString()
        Return String.Empty
    End Function

End Module

''' <summary>Where the settings live (a registry value, a file, a DPAPI blob - the binding's choice, not this folder's).
''' Only the program's own settings window may call Save (rule 8).</summary>
Public Interface IRemoteControlStore
    ''' <summary>The stored settings; <see cref="RemoteControlSettings.Off"/> when nothing is stored or it cannot be read.</summary>
    Function Load() As RemoteControlSettings
    Sub Save(settings As RemoteControlSettings)
End Interface

''' <summary>The in-memory store of the tests. It keeps the SERIALISED text, so a round trip through the serialise/parse pair
''' is part of every Load.</summary>
Public NotInheritable Class MemoryRemoteControlStore
    Implements IRemoteControlStore

    Private _text As String
    Private _saveCount As Integer

    Public ReadOnly Property SaveCount As Integer
        Get
            Return _saveCount
        End Get
    End Property

    Public Function Load() As RemoteControlSettings Implements IRemoteControlStore.Load
        Return RemoteControlSettingsJson.Parse(_text)
    End Function

    Public Sub Save(settings As RemoteControlSettings) Implements IRemoteControlStore.Save
        _text = RemoteControlSettingsJson.Serialize(settings)
        _saveCount += 1
    End Sub

    ''' <summary>The stored text (null before the first Save), for a test that damages it.</summary>
    Public Property StoredText As String
        Get
            Return _text
        End Get
        Set(value As String)
            _text = value
        End Set
    End Property

End Class
#End If
