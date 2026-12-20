#If Not NETFRAMEWORK Then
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

        Dim nextVerbs As New Dictionary(Of String, RemoteControlGrantLevel)(VerbLevels, StringComparer.Ordinal)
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
        Dim nextVerbs As New Dictionary(Of String, RemoteControlGrantLevel)(migrated.VerbLevels, StringComparer.Ordinal)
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
        Dim nextVerbs As New Dictionary(Of String, RemoteControlGrantLevel)(migrated.VerbLevels, StringComparer.Ordinal)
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
        Dim nextVerbs As New Dictionary(Of String, RemoteControlGrantLevel)(migrated.VerbLevels, StringComparer.Ordinal)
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
        Dim nextVerbs As New Dictionary(Of String, RemoteControlGrantLevel)(migrated.VerbLevels, StringComparer.Ordinal)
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
        Return New RemoteControlGrant(DeviceId, KeyId, DeviceName, copy, New Dictionary(Of String, RemoteControlGrantLevel)(VerbLevels, StringComparer.Ordinal), HasVerbGrants)
    End Function

    Public Function WithoutClass(risk As RemoteControlRisk) As RemoteControlGrant
        Dim copy As New Dictionary(Of RemoteControlRisk, RemoteControlConsent)()
        For Each pair As KeyValuePair(Of RemoteControlRisk, RemoteControlConsent) In Classes
            If pair.Key <> risk Then copy(pair.Key) = pair.Value
        Next
        Return New RemoteControlGrant(DeviceId, KeyId, DeviceName, copy, New Dictionary(Of String, RemoteControlGrantLevel)(VerbLevels, StringComparer.Ordinal), HasVerbGrants)
    End Function

    Public Overrides Function ToString() As String
        Return NameOf(RemoteControlGrant)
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
''' reset) and, per account entry, the ticked controllers with their grants (rule 9). Immutable.
''' </summary>
Public NotInheritable Class RemoteControlSettings

    Private ReadOnly _entries As IReadOnlyDictionary(Of String, IReadOnlyDictionary(Of String, RemoteControlGrant))

    ''' <summary>Rule 8: "listen to commands from my other devices".</summary>
    Public ReadOnly Property ListeningOn As Boolean

    Private Sub New(listeningOn As Boolean, entries As Dictionary(Of String, IReadOnlyDictionary(Of String, RemoteControlGrant)))
        Me.ListeningOn = listeningOn
        _entries = entries
    End Sub

    ''' <summary>Off on install and after every reset; no entry, no controller.</summary>
    Public Shared ReadOnly Property Off As RemoteControlSettings
        Get
            Return New RemoteControlSettings(False, New Dictionary(Of String, IReadOnlyDictionary(Of String, RemoteControlGrant))(StringComparer.Ordinal))
        End Get
    End Property

    Public ReadOnly Property EntryIds As IReadOnlyList(Of String)
        Get
            Return New List(Of String)(_entries.Keys).AsReadOnly()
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

    Public Function WithListening(isOn As Boolean) As RemoteControlSettings
        Return New RemoteControlSettings(isOn, CopyEntries(Nothing, Nothing))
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
        Return New RemoteControlSettings(ListeningOn, CopyEntries(If(entryId, String.Empty), grant))
    End Function

    ''' <summary>Stores <paramref name="grant"/> when at least one command or class is granted, or removes the controller when none is.</summary>
    Public Function WithControllerOrDrop(entryId As String, grant As RemoteControlGrant) As RemoteControlSettings
        If grant Is Nothing Then Return Me
        If Not grant.HasAnyGrant() Then Return WithoutController(entryId, grant.DeviceId)
        Return WithController(entryId, grant)
    End Function

    ''' <summary>Rule 9 (0.19): migrates all legacy class grants across every entry to per-command grants for <paramref name="catalogue"/>.</summary>
    Public Function MigrateForCatalogue(catalogue As IEnumerable(Of RemoteControlVerbInfo)) As RemoteControlSettings
        Dim catList As New List(Of RemoteControlVerbInfo)()
        If catalogue IsNot Nothing Then
            For Each info As RemoteControlVerbInfo In catalogue
                If info IsNot Nothing AndAlso Not String.IsNullOrEmpty(info.Name) Then catList.Add(info)
            Next
        End If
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
        If Not anyChanged Then Return Me
        Return New RemoteControlSettings(ListeningOn, nextEntries)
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
        Return New RemoteControlSettings(ListeningOn, copy)
    End Function

    Public Function WithoutEntry(entryId As String) As RemoteControlSettings
        Dim copy As Dictionary(Of String, IReadOnlyDictionary(Of String, RemoteControlGrant)) = CopyEntries(Nothing, Nothing)
        copy.Remove(If(entryId, String.Empty))
        Return New RemoteControlSettings(ListeningOn, copy)
    End Function

    ''' <summary>Rule 9: after a directory change a controller that is gone from the account, no longer holds e2e-v1 or presents
    ''' another key drops out of the list at once, and its grants with it.</summary>
    Public Function Reconcile(entryId As String, directory As IEnumerable(Of RemoteControlDirectoryDevice)) As RemoteControlSettings
        Dim live As New Dictionary(Of String, RemoteControlDirectoryDevice)(StringComparer.Ordinal)
        If directory IsNot Nothing Then
            For Each device As RemoteControlDirectoryDevice In directory
                If device IsNot Nothing Then live(device.DeviceId) = device
            Next
        End If
        Dim result As RemoteControlSettings = Me
        For Each grant As RemoteControlGrant In Controllers(entryId)
            Dim device As RemoteControlDirectoryDevice = Nothing
            If Not live.TryGetValue(grant.DeviceId, device) OrElse Not device.HoldsE2e OrElse Not String.Equals(device.KeyId, grant.KeyId, StringComparison.Ordinal) Then
                result = result.WithoutController(entryId, grant.DeviceId)
            End If
        Next
        Return result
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
                        writer.WriteEndObject()
                    Next
                    writer.WriteEndArray()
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

                Dim result As RemoteControlSettings = RemoteControlSettings.Off.WithListening(listening)
                Dim entries As JsonElement = Nothing
                If root.TryGetProperty("entries", entries) AndAlso entries.ValueKind = JsonValueKind.Array Then
                    For Each entry As JsonElement In entries.EnumerateArray()
                        result = ReadEntry(result, entry)
                    Next
                End If
                settings = result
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
        Dim controllers As JsonElement = Nothing
        If Not entry.TryGetProperty("controllers", controllers) OrElse controllers.ValueKind <> JsonValueKind.Array Then Return settings
        Dim result As RemoteControlSettings = settings
        For Each controller As JsonElement In controllers.EnumerateArray()
            Dim grant As RemoteControlGrant = ReadGrant(controller)
            If grant IsNot Nothing Then result = result.WithController(entryId, grant)
        Next
        Return result
    End Function

    Private Function ReadGrant(controller As JsonElement) As RemoteControlGrant
        If controller.ValueKind <> JsonValueKind.Object Then Return Nothing
        Dim deviceId As String = ReadString(controller, "deviceId")
        Dim keyId As String = ReadString(controller, "keyId")
        If String.IsNullOrEmpty(deviceId) OrElse String.IsNullOrEmpty(keyId) Then Return Nothing
        Dim classes As New List(Of KeyValuePair(Of RemoteControlRisk, RemoteControlConsent))()
        Dim classesElement As JsonElement = Nothing
        If controller.TryGetProperty("classes", classesElement) AndAlso classesElement.ValueKind = JsonValueKind.Object Then
            For Each member As JsonProperty In classesElement.EnumerateObject()
                Dim risk As RemoteControlRisk
                If RemoteControlRisks.TryParse(member.Name, risk) Then
                    Dim consent As RemoteControlConsent = RemoteControlConsent.Ask
                    If member.Value.ValueKind = JsonValueKind.String AndAlso String.Equals(member.Value.GetString(), "always", StringComparison.Ordinal) Then consent = RemoteControlConsent.Always
                    classes.Add(New KeyValuePair(Of RemoteControlRisk, RemoteControlConsent)(risk, consent))
                End If
            Next
        End If
        Dim verbs As New List(Of KeyValuePair(Of String, RemoteControlGrantLevel))()
        Dim hasVerbs As Boolean = False
        Dim verbsElement As JsonElement = Nothing
        If controller.TryGetProperty("verbs", verbsElement) AndAlso verbsElement.ValueKind = JsonValueKind.Object Then
            hasVerbs = True
            For Each member As JsonProperty In verbsElement.EnumerateObject()
                Dim level As RemoteControlGrantLevel = RemoteControlGrantLevel.NoAccess
                If member.Value.ValueKind = JsonValueKind.String Then
                    RemoteControlGrantLevels.TryParse(member.Value.GetString(), level)
                End If
                verbs.Add(New KeyValuePair(Of String, RemoteControlGrantLevel)(member.Name, level))
            Next
        End If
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
