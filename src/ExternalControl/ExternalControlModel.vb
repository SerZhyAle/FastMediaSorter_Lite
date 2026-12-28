#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Text

' FMSWIN-0387 P1: the pure model of the External control window (REMOTE-CONTROL 0.8 rule 18, WINDOW.md section 4).
'
' No Form, no WinForms type, no Localization call, no registry, no file, no clock: every word, every verb summary and every time text
' comes in through a delegate, so the window and the facts feed the same functions. The decisions it holds, one place each:
'   T1  which state line and which action button (ChooseState);
'   T3  the class rows of a ticked device from the verb catalogue, in the fixed order (ClassRows), the three-way choice and its mapping
'       onto the grants of rules 9 and 10 (ChoiceOf, WithChoice, ApplyChoice), the tick (Tick, Untick, GrantOf) and whether choosing
'       "always" needs the confirmation of the window (NeedsAlwaysConfirmation);
'   T3  presence of a device (PresenceOf);
'   T5  the line of the log of rule 11 read back from the text RemoteControlLogWriter.Describe wrote, and the newest-first list of the
'       window (ParseLogLine, OutcomeTokenOf, FormatLine, RecentLines).
' Whole-file "#If Not NETFRAMEWORK": the feature is not in the x86 fallback.

''' <summary>The answer of <see cref="ExternalControlModel.ChooseState"/>: the T1 state line and the one optional action button.</summary>
Public NotInheritable Class ExternalControlStateChoice

    Public ReadOnly Property State As ExternalControlState
    Public ReadOnly Property ActionKind As ExternalControlActionKind
    Public ReadOnly Property SupportsDrive As Boolean

    Public Sub New(state As ExternalControlState, actionKind As ExternalControlActionKind, Optional supportsDrive As Boolean = False)
        Me.State = state
        Me.ActionKind = actionKind
        Me.SupportsDrive = supportsDrive
    End Sub

    ''' <summary>The key of the state line (WINDOW.md section 6).</summary>
    Public ReadOnly Property StateKey As String
        Get
            Return ExternalControlKeys.StateKey(State, SupportsDrive)
        End Get
    End Property

    ''' <summary>The key of the action button, or Nothing when the state has none.</summary>
    Public ReadOnly Property ActionKey As String
        Get
            Return ExternalControlKeys.ActionKey(ActionKind)
        End Get
    End Property

    Public Overrides Function ToString() As String
        Return NameOf(ExternalControlStateChoice)
    End Function

End Class

''' <summary>One class row of a ticked device: a risk class in which this program has at least one remote verb, with the summaries of
''' those verbs (WINDOW.md T3).</summary>
Public NotInheritable Class ExternalControlClassRow

    Public ReadOnly Property Risk As RemoteControlRisk

    ''' <summary>The verb names of the class, in the order of the catalogue.</summary>
    Public ReadOnly Property VerbNames As IReadOnlyList(Of String)

    ''' <summary>The summaries of those verbs in the product's words (the same order).</summary>
    Public ReadOnly Property Summaries As IReadOnlyList(Of String)

    Public Sub New(risk As RemoteControlRisk, verbNames As IEnumerable(Of String), summaries As IEnumerable(Of String))
        Me.Risk = risk
        Me.VerbNames = New List(Of String)(If(verbNames, Enumerable.Empty(Of String)())).AsReadOnly()
        Me.Summaries = New List(Of String)(If(summaries, Enumerable.Empty(Of String)())).AsReadOnly()
    End Sub

    ''' <summary>The key of the class name (<c>class-*</c>).</summary>
    Public ReadOnly Property ClassKey As String
        Get
            Return ExternalControlKeys.ClassKey(Risk)
        End Get
    End Property

    ''' <summary>The summaries as one line, cut with <c>..</c> when longer than <paramref name="maxLength"/> characters (WINDOW.md T3: at most
    ''' one line, cut with ..).</summary>
    Public Function SummaryLine(maxLength As Integer) As String
        Return ExternalControlModel.CutWithDots(String.Join(", ", Summaries.ToArray()), maxLength)
    End Function

    Public Overrides Function ToString() As String
        Return NameOf(ExternalControlClassRow)
    End Function

End Class

''' <summary>The presence of a device of the account: online, or offline since a moment (WINDOW.md T3: <c>online</c> or <c>offline-since</c>).</summary>
Public NotInheritable Class ExternalControlPresence

    Public ReadOnly Property IsOnline As Boolean

    ''' <summary>When the device was last seen; Nothing while it is online or when the directory gave no readable time.</summary>
    Public ReadOnly Property OfflineSince As DateTimeOffset?

    Public Sub New(isOnline As Boolean, offlineSince As DateTimeOffset?)
        Me.IsOnline = isOnline
        Me.OfflineSince = offlineSince
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(ExternalControlPresence)
    End Function

End Class

''' <summary>One line of the log of rule 11 as <see cref="RemoteControlLogWriter.Describe"/> wrote it, read back. Carries no argument value:
''' the log has none.</summary>
Public NotInheritable Class ExternalControlLogLine

    Public ReadOnly Property Time As DateTimeOffset

    ''' <summary>The controller's name as the log kept it; empty for a line that did not open (the log has only the clear id then).</summary>
    Public ReadOnly Property DeviceName As String

    ''' <summary>The device id in the line: the verified controller's id, or the frame's clear fromDeviceId of a line that did not open.</summary>
    Public ReadOnly Property DeviceId As String

    ''' <summary>False for <c>sealed-failed</c>: the box did not open, so the id is the frame's own, unverified (rule 11).</summary>
    Public ReadOnly Property Verified As Boolean

    ''' <summary>The verb name; empty when the line has none (the log writes <c>-</c>).</summary>
    Public ReadOnly Property Verb As String

    ''' <summary>One of <see cref="ExternalControlKeys.OutcomeTokens"/>: the word key of the outcome.</summary>
    Public ReadOnly Property Outcome As String

    Public Sub New(time As DateTimeOffset, deviceName As String, deviceId As String, verified As Boolean, verb As String, outcome As String)
        Me.Time = time
        Me.DeviceName = If(deviceName, String.Empty)
        Me.DeviceId = If(deviceId, String.Empty)
        Me.Verified = verified
        Me.Verb = If(verb, String.Empty)
        Me.Outcome = If(outcome, ExternalControlKeys.OutcomeFailed)
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(ExternalControlLogLine)
    End Function

End Class

''' <summary>The words a T5 line needs, injected so that the model stays pure: the window passes the program's words, a fact passes fakes.</summary>
Public NotInheritable Class ExternalControlLineWords

    ''' <summary>The summary of a verb in the product's words (RemoteConsentPrompt.VerbWords); Nothing shows the verb name.</summary>
    Public Property VerbSummary As Func(Of String, String)

    ''' <summary>The outcome word of a token of <see cref="ExternalControlKeys.OutcomeTokens"/> (ExternalControlWords.OutcomeWord).</summary>
    Public Property OutcomeWord As Func(Of String, String)

    ''' <summary>The word for a controller the log has no name for.</summary>
    Public Property UnknownDevice As String = "?"

    ''' <summary>The time as the person reads it; Nothing shows the local time in the current culture's short form.</summary>
    Public Property FormatTime As Func(Of DateTimeOffset, String)

    Public Overrides Function ToString() As String
        Return NameOf(ExternalControlLineWords)
    End Function

End Class

''' <summary>FMSWIN-0402 13-C3: the id of a row of a device (an automation id, a key of a row) built from the entry and the device.</summary>
Friend NotInheritable Class ExternalControlRowIds

    Private Sub New()
    End Sub

    ''' <summary>Every character outside the ASCII letters, the digits and "-" becomes "-" (model check M1), so the id has no white space, no
    ''' "@", no ":" and no "_"; the entry and the device are joined by "|" before the replacement, the way the window's own key
    ''' entryId|deviceId is built. Nothing counts as an empty text.</summary>
    Friend Shared Function Device(entryId As String, deviceId As String) As String
        Dim raw As String = If(entryId, String.Empty) & "|" & If(deviceId, String.Empty)
        Dim result As New StringBuilder(raw.Length)
        For Each c As Char In raw
            Dim keep As Boolean = (c >= "a"c AndAlso c <= "z"c) OrElse (c >= "A"c AndAlso c <= "Z"c) OrElse (c >= "0"c AndAlso c <= "9"c) OrElse c = "-"c
            result.Append(If(keep, c, "-"c))
        Next
        Return result.ToString()
    End Function

End Class

''' <summary>FMSWIN-0402 13-C3: the key of a row of the log (the log has no row id). FMSWIN-0406 20-A4: one row of the ordered log
''' (<see cref="ExternalControlModel.OrderedLines"/>) - the line, its key and its rank, 0 for the newest. Public because the ordered list
''' is the return type of a Public member.</summary>
Public NotInheritable Class ExternalControlLogRow

    Public ReadOnly Property Line As ExternalControlLogLine

    ''' <summary>The value of <see cref="Key"/> for this row. Named RowKey because the shared function <c>Key</c> (13-C3, called by
    ''' Companion.Tests) owns the name.</summary>
    Public ReadOnly Property RowKey As String
    Public ReadOnly Property Rank As Integer
    ''' <summary>Resolved item CX program display name for a verified log entry (DEVICE-EXCHANGE item JA, DN-3).</summary>
    Friend Property Program As String = String.Empty

    Friend Sub New(line As ExternalControlLogLine, rowKey As String, rank As Integer)
        Me.Line = line
        Me.RowKey = rowKey
        Me.Rank = rank
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(ExternalControlLogRow)
    End Function

    ''' <summary>The ticks (UTC) of the line's time plus the occurrence of that time among the equal times of the list (0 for the first), so two
    ''' lines of one second differ. Nothing for the line is the time zero.</summary>
    Friend Shared Function Key(line As ExternalControlLogLine, occurrence As Integer) As String
        Dim ticks As Long = If(line Is Nothing, 0L, line.Time.UtcTicks)
        Return ticks.ToString(CultureInfo.InvariantCulture) & "-" & occurrence.ToString(CultureInfo.InvariantCulture)
    End Function

End Class

Public NotInheritable Class ExternalControlModel

    Private Sub New()
    End Sub

    ''' <summary>WINDOW.md T5: the last 20 lines.</summary>
    Public Const RecentLineLimit As Integer = 20

    ''' <summary>The mark after the id of a line whose box did not open. WINDOW.md section 6 has no word for it, so it is a sign, never a key.</summary>
    Public Const UnverifiedMark As String = "?"

    Private Const LogSeparator As String = " | "
    Private Const CaptionSeparator As String = " - "
    Private Const IdShownLength As Integer = 8

    ' ---- Personal access mode visibility (REMOTE-CONTROL 0.29 rule 32, WINDOW.md 0.29 section 4) ------------------------

    ''' <summary>T3 grant table is visible only in Strict mode.</summary>
    Public Shared Function ShowsStrictGrantTable(mode As RemoteControlAccessMode) As Boolean
        Return mode = RemoteControlAccessMode.Strict
    End Function

    ''' <summary>T2 target consent section is visible only in Strict mode.</summary>
    Public Shared Function ShowsTargetConsentSection(mode As RemoteControlAccessMode) As Boolean
        Return mode = RemoteControlAccessMode.Strict
    End Function

    ''' <summary>T5 recent requests log stays visible in both Strict and Personal modes (P16).</summary>
    Public Shared Function ShowsRecentRequestsLog(mode As RemoteControlAccessMode) As Boolean
        Return True
    End Function

    ''' <summary>Quiet upgrade offer in "My devices" appears on unlinked Strict installations only (P3, P21).</summary>
    Public Shared Function ShowsUpgradeOffer(mode As RemoteControlAccessMode, hasActiveCircle As Boolean) As Boolean
        Return mode = RemoteControlAccessMode.Strict AndAlso Not hasActiveCircle
    End Function

    ''' <summary>Effective listening state reported by status / exchange status.</summary>
    Public Shared Function EffectiveListening(strictSwitchOn As Boolean, mode As RemoteControlAccessMode, hasActiveCircle As Boolean) As Boolean
        Return strictSwitchOn OrElse (mode = RemoteControlAccessMode.Personal AndAlso hasActiveCircle)
    End Function

    ' ---- T1 ---------------------------------------------------------------------------------------------------------------

    ''' <summary>The first state of WINDOW.md T1 that holds, with assumption A2 of the ticket for the inputs: off; no entry; an entry whose
    ''' declaration of command-v1 is due and could not be refreshed for want of a credential; no entry has a live stream; otherwise ready.</summary>
    ''' <param name="listeningOn">The switch of rule 8.</param>
    ''' <param name="entryCount">How many exchange account entries the program holds.</param>
    ''' <param name="anyEntryNeedsSignIn">An entry must sign in again to declare command-v1.</param>
    ''' <param name="anyLiveStream">At least one entry has a live control stream now.</param>
    Public Shared Function ChooseState(listeningOn As Boolean, entryCount As Integer, anyEntryNeedsSignIn As Boolean, anyLiveStream As Boolean) As ExternalControlStateChoice
        If Not listeningOn Then Return New ExternalControlStateChoice(ExternalControlState.Off, ExternalControlActionKind.None)
        If entryCount <= 0 Then Return New ExternalControlStateChoice(ExternalControlState.NoServer, ExternalControlActionKind.OpenExchange)
        If anyEntryNeedsSignIn Then Return New ExternalControlStateChoice(ExternalControlState.SignIn, ExternalControlActionKind.SignIn)
        If Not anyLiveStream Then Return New ExternalControlStateChoice(ExternalControlState.Offline, ExternalControlActionKind.None)
        Return New ExternalControlStateChoice(ExternalControlState.Ready, ExternalControlActionKind.None)
    End Function

    ''' <summary>Drive-aware T1 state resolution (WINDOW.md 0.18 section 4 T1): an active Google Drive channel reports ready
    ''' even when no exchange server account is configured or online.</summary>
    Public Shared Function ChooseState(listeningOn As Boolean, serverEntryCount As Integer, anyServerNeedsSignIn As Boolean, anyServerLiveStream As Boolean,
                                       driveConfigured As Boolean, driveActive As Boolean, Optional supportsDrive As Boolean = True) As ExternalControlStateChoice
        If Not listeningOn Then Return New ExternalControlStateChoice(ExternalControlState.Off, ExternalControlActionKind.None, supportsDrive)
        If serverEntryCount <= 0 AndAlso Not driveConfigured Then Return New ExternalControlStateChoice(ExternalControlState.NoServer, ExternalControlActionKind.OpenExchange, supportsDrive)
        If serverEntryCount > 0 AndAlso anyServerNeedsSignIn AndAlso Not driveActive Then Return New ExternalControlStateChoice(ExternalControlState.SignIn, ExternalControlActionKind.SignIn, supportsDrive)
        If Not anyServerLiveStream AndAlso Not driveActive Then Return New ExternalControlStateChoice(ExternalControlState.Offline, ExternalControlActionKind.None, supportsDrive)
        Return New ExternalControlStateChoice(ExternalControlState.Ready, ExternalControlActionKind.None, supportsDrive)
    End Function

    ' ---- T3 ---------------------------------------------------------------------------------------------------------------

    ''' <summary>The class rows of a ticked device: one per risk class in which the program has at least one remote verb, in the fixed order
    ''' safe, reads-user-data, writes-user-data, leaves-machine, device-power (WINDOW.md T3; the fifth class since 0.11, FMSWIN-0625). A shipping
    ''' build marks only safe verbs remote until the `device *` verbs land, so its window shows the safe row alone; the rows come from the
    ''' verbs, never from a fixed list.</summary>
    ''' <param name="verbs">The program's remote verbs (the entries of its manifest that carry remote, rule 7).</param>
    ''' <param name="summaryOf">The summary of a verb name in the product's words; Nothing uses the verb name.</param>
    Public Shared Function ClassRows(verbs As IEnumerable(Of RemoteControlVerbInfo), summaryOf As Func(Of String, String)) As IReadOnlyList(Of ExternalControlClassRow)
        Dim rows As New List(Of ExternalControlClassRow)()
        If verbs Is Nothing Then Return rows.AsReadOnly()
        Dim all As List(Of RemoteControlVerbInfo) = verbs.Where(Function(v) v IsNot Nothing).ToList()
        For Each risk As RemoteControlRisk In RemoteControlRisks.All
            Dim names As New List(Of String)()
            Dim summaries As New List(Of String)()
            For Each info As RemoteControlVerbInfo In all
                If info.Risk <> risk Then Continue For
                names.Add(info.Name)
                Dim summary As String = If(summaryOf Is Nothing, info.Name, summaryOf.Invoke(info.Name))
                summaries.Add(If(String.IsNullOrEmpty(summary), info.Name, summary))
            Next
            If names.Count > 0 Then rows.Add(New ExternalControlClassRow(risk, names, summaries))
        Next
        Return rows.AsReadOnly()
    End Function

    ''' <summary>The choice a class row shows for a grant (rules 9 and 10): not granted is no-access, granted with consent ask is ask, granted
    ''' with consent always is always. No grant at all shows no-access.</summary>
    Public Shared Function ChoiceOf(grant As RemoteControlGrant, risk As RemoteControlRisk) As ExternalControlChoice
        If grant Is Nothing OrElse Not grant.IsGranted(risk) Then Return ExternalControlChoice.NoAccess
        Return If(grant.ConsentFor(risk) = RemoteControlConsent.Always, ExternalControlChoice.Always, ExternalControlChoice.Ask)
    End Function

    ''' <summary>The grant after the person chose <paramref name="choice"/> for <paramref name="risk"/>: no-access drops the class, ask grants it with
    ''' consent ask, always grants it with consent always. Every other class of the grant is untouched.</summary>
    Public Shared Function WithChoice(grant As RemoteControlGrant, risk As RemoteControlRisk, choice As ExternalControlChoice) As RemoteControlGrant
        If grant Is Nothing Then Return Nothing
        Select Case choice
            Case ExternalControlChoice.Ask : Return grant.WithClass(risk, RemoteControlConsent.Ask)
            Case ExternalControlChoice.Always : Return grant.WithClass(risk, RemoteControlConsent.Always)
            Case Else : Return grant.WithoutClass(risk)
        End Select
    End Function

    ''' <summary>The settings after a choice on a ticked device, for the one writer of the grants (the host's UpdateSettings): the grant of
    ''' <paramref name="deviceId"/> on <paramref name="entryId"/> with the choice applied. The settings unchanged when the device is not ticked.</summary>
    Public Shared Function ApplyChoice(settings As RemoteControlSettings, entryId As String, deviceId As String, risk As RemoteControlRisk, choice As ExternalControlChoice) As RemoteControlSettings
        If settings Is Nothing Then Return Nothing
        Dim grant As RemoteControlGrant = settings.Controller(entryId, deviceId)
        If grant Is Nothing Then Return settings
        Return settings.WithController(entryId, WithChoice(grant, risk, choice))
    End Function

    ''' <summary>FMSWIN-0626 T3 "allow all": the settings after one command granted every class of a ticked device with consent always -
    ''' the same grants <see cref="ApplyChoice"/> gives per class, written at once. The settings unchanged for Nothing settings, an
    ''' unticked device or an empty risk list.</summary>
    Public Shared Function AllowAll(settings As RemoteControlSettings, entryId As String, deviceId As String, risks As IEnumerable(Of RemoteControlRisk)) As RemoteControlSettings
        If settings Is Nothing Then Return Nothing
        Dim grant As RemoteControlGrant = settings.Controller(entryId, deviceId)
        If grant Is Nothing OrElse risks Is Nothing Then Return settings
        Dim seen As Boolean = False
        For Each risk As RemoteControlRisk In risks
            seen = True
            grant = WithChoice(grant, risk, ExternalControlChoice.Always)
        Next
        If Not seen Then Return settings
        Return settings.WithController(entryId, grant)
    End Function

    ''' <summary>FMSWIN-0626 T3 "allow all": true when every class of the risk list is granted with consent always, so the button rests.
    ''' Nothing, or a list with no risk, is not all-always.</summary>
    Public Shared Function AllAlways(grant As RemoteControlGrant, risks As IEnumerable(Of RemoteControlRisk)) As Boolean
        If grant Is Nothing OrElse risks Is Nothing Then Return False
        Dim seen As Integer = 0
        For Each risk As RemoteControlRisk In risks
            seen += 1
            If ChoiceOf(grant, risk) <> ExternalControlChoice.Always Then Return False
        Next
        Return seen > 0
    End Function

    ''' <summary>FMSWIN-0723 T3 "I'm brave": ticks every currently listed controller of <paramref name="entryId"/> with its current key and
    ''' grants consent always to every class in <paramref name="risks"/> in one settings transform - the same per-controller grants rules 9 and 10
    ''' write individually, never a global wildcard grant. Unchanged for Nothing settings, empty controllers or empty risks.</summary>
    Public Shared Function AllowAllDevices(settings As RemoteControlSettings, entryId As String,
                                           controllers As IEnumerable(Of ExternalControlController),
                                           risks As IEnumerable(Of RemoteControlRisk)) As RemoteControlSettings
        If settings Is Nothing Then Return Nothing
        If controllers Is Nothing OrElse risks Is Nothing Then Return settings
        Dim riskList As RemoteControlRisk() = risks.ToArray()
        If riskList.Length = 0 Then Return settings
        Dim updated As RemoteControlSettings = settings
        For Each controller As ExternalControlController In controllers
            If controller Is Nothing OrElse String.IsNullOrEmpty(controller.DeviceId) Then Continue For
            If GrantOf(updated, entryId, controller.DeviceId, controller.KeyId) Is Nothing Then
                updated = Tick(updated, entryId, controller.DeviceId, controller.KeyId, controller.DeviceName)
            End If
            updated = AllowAll(updated, entryId, controller.DeviceId, riskList)
        Next
        Return updated
    End Function

    ''' <summary>FMSWIN-0723 T3 "I'm brave": true when at least one valid controller and one risk exist and every listed controller of
    ''' <paramref name="entryId"/> already holds consent always for every named risk, so the bulk button rests.</summary>
    Public Shared Function AllDevicesAlways(settings As RemoteControlSettings, entryId As String,
                                            controllers As IEnumerable(Of ExternalControlController),
                                            risks As IEnumerable(Of RemoteControlRisk)) As Boolean
        If settings Is Nothing OrElse controllers Is Nothing OrElse risks Is Nothing Then Return False
        Dim riskList As RemoteControlRisk() = risks.ToArray()
        If riskList.Length = 0 Then Return False
        Dim seen As Integer = 0
        For Each controller As ExternalControlController In controllers
            If controller Is Nothing OrElse String.IsNullOrEmpty(controller.DeviceId) Then Continue For
            seen += 1
            Dim grant As RemoteControlGrant = GrantOf(settings, entryId, controller.DeviceId, controller.KeyId)
            If Not AllAlways(grant, riskList) Then Return False
        Next
        Return seen > 0
    End Function

    ''' <summary>WINDOW.md T3: choosing always for any class but safe first asks the confirmation (always-title / always-body, cancel holding the focus).</summary>
    Public Shared Function NeedsAlwaysConfirmation(risk As RemoteControlRisk, choice As ExternalControlChoice) As Boolean
        Return choice = ExternalControlChoice.Always AndAlso risk <> RemoteControlRisk.Safe
    End Function

    ''' <summary>Ticking a device (rules 9 and 10): it gets safe with consent always and every other class no-access - exactly what
    ''' <see cref="RemoteControlSettings.TickController"/> does, kept there. Ticking a device that is already ticked with the same key changes
    ''' nothing; with another key it starts again from these defaults.</summary>
    Public Shared Function Tick(settings As RemoteControlSettings, entryId As String, deviceId As String, keyId As String, deviceName As String) As RemoteControlSettings
        If settings Is Nothing Then Return Nothing
        Return settings.TickController(entryId, deviceId, keyId, deviceName)
    End Function

    ''' <summary>Unticking a device drops it and all its grants at once (rule 9).</summary>
    Public Shared Function Untick(settings As RemoteControlSettings, entryId As String, deviceId As String) As RemoteControlSettings
        If settings Is Nothing Then Return Nothing
        Return settings.WithoutController(entryId, deviceId)
    End Function

    ''' <summary>The grant a ticked device holds, or Nothing when it is not ticked or its ticked key is not the key it presents now (rule 9: such a
    ''' device is not shown as ticked, and a reconcile drops the grant).</summary>
    Public Shared Function GrantOf(settings As RemoteControlSettings, entryId As String, deviceId As String, keyId As String) As RemoteControlGrant
        If settings Is Nothing Then Return Nothing
        Dim grant As RemoteControlGrant = settings.Controller(entryId, deviceId)
        If grant Is Nothing OrElse Not String.Equals(grant.KeyId, If(keyId, String.Empty), StringComparison.Ordinal) Then Return Nothing
        Return grant
    End Function

    ''' <summary>WINDOW.md T3: a controller is allowed when at least one command (or legacy class) is granted above no-access.</summary>
    Public Shared Function HoldsGrants(grant As RemoteControlGrant) As Boolean
        Return grant IsNot Nothing AndAlso grant.HasAnyGrant()
    End Function

    ''' <summary>Online, or offline since the directory's last-seen time (an RFC 3339 text; any offset). While online the time is ignored.</summary>
    Public Shared Function PresenceOf(isOnline As Boolean, lastSeen As String) As ExternalControlPresence
        If isOnline Then Return New ExternalControlPresence(True, Nothing)
        Dim moment As DateTimeOffset
        If Not String.IsNullOrEmpty(lastSeen) AndAlso
           DateTimeOffset.TryParse(lastSeen, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal Or DateTimeStyles.AdjustToUniversal, moment) Then
            Return New ExternalControlPresence(False, moment)
        End If
        Return New ExternalControlPresence(False, Nothing)
    End Function

    ' ---- T5 ---------------------------------------------------------------------------------------------------------------

    ''' <summary>Reads one line of the person's log back (the shape of <see cref="RemoteControlLogWriter.Describe"/>): time, controller name and
    ''' id, verb, outcome token. Nothing for a line that is not in that shape.</summary>
    Public Shared Function ParseLogLine(line As String) As ExternalControlLogLine
        If String.IsNullOrWhiteSpace(line) Then Return Nothing
        Dim parts As String() = line.Split(New String() {LogSeparator}, StringSplitOptions.None)
        If parts.Length < 5 Then Return Nothing
        Dim moment As DateTimeOffset
        If Not RemoteControlTime.TryParse(parts(0).Trim(), moment) Then Return Nothing

        Dim controller As String = FieldValue(parts, "controller=")
        Dim verb As String = FieldValue(parts, "verb=")
        Dim outcomeField As String = FieldValue(parts, "outcome=")
        If controller Is Nothing OrElse verb Is Nothing OrElse outcomeField Is Nothing Then Return Nothing

        Dim status As String = outcomeField
        Dim reason As String = String.Empty
        Dim slash As Integer = outcomeField.IndexOf("/"c)
        If slash >= 0 Then
            status = outcomeField.Substring(0, slash)
            reason = outcomeField.Substring(slash + 1)
        End If
        Dim token As String = OutcomeTokenOf(status, reason)

        ' controller=<name> (<id>); the name may hold " (" itself, so the id is the LAST parenthesis. The log writes "unverified (<id>)" for a box
        ' that did not open: that line is told by its outcome, never by a device that is merely named "unverified".
        Dim name As String = controller
        Dim id As String = String.Empty
        Dim parenAt As Integer = controller.LastIndexOf(" (", StringComparison.Ordinal)
        If parenAt >= 0 AndAlso controller.EndsWith(")", StringComparison.Ordinal) Then
            name = controller.Substring(0, parenAt)
            id = controller.Substring(parenAt + 2, controller.Length - parenAt - 3)
        End If
        Dim verified As Boolean = Not String.Equals(token, ExternalControlKeys.OutcomeSealedFailed, StringComparison.Ordinal)
        If Not verified Then name = String.Empty
        Dim verbName As String = If(String.Equals(verb, "-", StringComparison.Ordinal), String.Empty, verb)
        Return New ExternalControlLogLine(moment, name, id, verified, verbName, token)
    End Function

    ''' <summary>The outcome token of a line: the answer's status, or for a refusal the reason of the target's own table when it is one of the
    ''' words (not-permitted, declined, expired, unknown-verb, bad-argument, power-cancelled). Any other APP-COMMANDS reason is shown with the word of its
    ''' status (WINDOW.md section 6); the table has no word for the status refused, so it reads not-permitted.</summary>
    Public Shared Function OutcomeTokenOf(status As String, reason As String) As String
        Select Case status
            Case ExternalControlKeys.OutcomeSealedFailed : Return ExternalControlKeys.OutcomeSealedFailed
            Case "done" : Return ExternalControlKeys.OutcomeDone
            Case "accepted" : Return ExternalControlKeys.OutcomeAccepted
            Case "busy" : Return ExternalControlKeys.OutcomeBusy
            Case "failed" : Return ExternalControlKeys.OutcomeFailed
            Case "refused"
                Select Case reason
                    Case ExternalControlKeys.OutcomeNotPermitted, ExternalControlKeys.OutcomeDeclined, ExternalControlKeys.OutcomeExpired,
                         ExternalControlKeys.OutcomeUnknownVerb, ExternalControlKeys.OutcomeBadArgument, ExternalControlKeys.OutcomePowerCancelled
                        Return reason
                    Case Else
                        Return ExternalControlKeys.OutcomeNotPermitted
                End Select
            Case Else : Return ExternalControlKeys.OutcomeFailed
        End Select
    End Function

    ''' <summary>FMSWIN-0402 13-I: the controller column of a T5 log row - the verified device name, <paramref name="unknownDevice"/> for an
    ''' unnamed one, or the clear id cut to eight characters with <see cref="UnverifiedMark"/> when the box did not open.</summary>
    Public Shared Function LogWho(entry As ExternalControlLogLine, Optional unknownDevice As String = "?") As String
        If entry Is Nothing Then Throw New ArgumentNullException(NameOf(entry))
        If entry.Verified Then
            Return If(IsUnnamed(entry.DeviceName), If(unknownDevice, "?"), entry.DeviceName)
        End If
        Return CutWithDots(entry.DeviceId, IdShownLength) & UnverifiedMark
    End Function

    ''' <summary>The line of section T5: <c>{time} {deviceName} - {verb summary}: {outcome}</c>. A line whose box did not open shows the clear id,
    ''' cut to eight characters and marked unverified, and has no verb part (the log has no verb for it).</summary>
    Public Shared Function FormatLine(entry As ExternalControlLogLine, words As ExternalControlLineWords) As String
        If entry Is Nothing Then Throw New ArgumentNullException(NameOf(entry))
        Dim useWords As ExternalControlLineWords = If(words, New ExternalControlLineWords())
        Dim time As String = If(useWords.FormatTime Is Nothing, entry.Time.ToLocalTime().ToString("g", CultureInfo.CurrentCulture), useWords.FormatTime.Invoke(entry.Time))
        Dim who As String = LogWho(entry, useWords.UnknownDevice)
        Dim outcome As String = If(useWords.OutcomeWord Is Nothing, entry.Outcome, useWords.OutcomeWord.Invoke(entry.Outcome))
        If entry.Verb.Length = 0 Then
            Return String.Format(CultureInfo.InvariantCulture, "{0} {1}: {2}", time, who, outcome)
        End If
        Dim summary As String = If(useWords.VerbSummary Is Nothing, entry.Verb, useWords.VerbSummary.Invoke(entry.Verb))
        Return String.Format(CultureInfo.InvariantCulture, "{0} {1} - {2}: {3}", time, who, summary, outcome)
    End Function

    ''' <summary>FMSWIN-0726 (REMOTE-CONTROL 0.15 rule 25): picks the localized verb label in the controller's own language,
    ''' falling back to the target's offered summary and then the wire verb name.</summary>
    Public Shared Function VerbLabel(verbName As String, offeredSummary As String, verbSummary As Func(Of String, String)) As String
        If verbSummary IsNot Nothing AndAlso Not String.IsNullOrEmpty(verbName) Then
            Dim local As String = verbSummary.Invoke(verbName)
            If Not String.IsNullOrEmpty(local) AndAlso Not String.Equals(local, verbName, StringComparison.Ordinal) Then
                Return local
            End If
        End If
        If Not String.IsNullOrEmpty(offeredSummary) Then Return offeredSummary
        Return If(String.IsNullOrEmpty(verbName), "-", verbName)
    End Function

    ''' <summary>The list of section T5: the lines newest first, at most <paramref name="maximum"/> (20), each in the shape of
    ''' <see cref="FormatLine"/>. Lines are given oldest first (the host's tail), but their own times decide, and lines of one second keep the
    ''' later-written first. A line that is not in the log's shape is skipped and does not count.</summary>
    Public Shared Function RecentLines(linesOldestFirst As IEnumerable(Of String), words As ExternalControlLineWords, Optional maximum As Integer = RecentLineLimit) As IReadOnlyList(Of String)
        Dim result As New List(Of String)()
        For Each row As ExternalControlLogRow In OrderedLines(linesOldestFirst, words, maximum)
            result.Add(FormatLine(row.Line, words))
        Next
        Return result.AsReadOnly()
    End Function

    ''' <summary>FMSWIN-0406 20-A4: the rows behind <see cref="RecentLines"/> - the same order (newest first, lines of one second keep
    ''' the later-written first), the same skip rule (a line not in the log's shape is skipped and does not count) and the same limit,
    ''' but each row keeps its parsed line, its <see cref="ExternalControlLogRow.Key"/> (the occurrence of its time counted in the order
    ''' the lines were written, so a key stays the same when newer lines arrive) and its rank (0 for the newest). The words are not
    ''' used for the order; they are in the signature so a caller passes one set to both members.</summary>
    Public Shared Function OrderedLines(linesOldestFirst As IEnumerable(Of String), words As ExternalControlLineWords, Optional maximum As Integer = RecentLineLimit) As IReadOnlyList(Of ExternalControlLogRow)
        Dim result As New List(Of ExternalControlLogRow)()
        If linesOldestFirst Is Nothing OrElse maximum <= 0 Then Return result.AsReadOnly()
        Dim parsed As New List(Of KeyValuePair(Of Integer, ExternalControlLogLine))()
        Dim index As Integer = 0
        For Each line As String In linesOldestFirst
            Dim entry As ExternalControlLogLine = ParseLogLine(line)
            If entry IsNot Nothing Then parsed.Add(New KeyValuePair(Of Integer, ExternalControlLogLine)(index, entry))
            index += 1
        Next
        Dim occurrences As New Dictionary(Of Integer, Integer)()
        Dim seen As New Dictionary(Of Long, Integer)()
        For Each pair As KeyValuePair(Of Integer, ExternalControlLogLine) In parsed
            Dim ticks As Long = pair.Value.Time.UtcTicks
            Dim count As Integer = 0
            seen.TryGetValue(ticks, count)
            occurrences(pair.Key) = count
            seen(ticks) = count + 1
        Next
        Dim ordered As IEnumerable(Of KeyValuePair(Of Integer, ExternalControlLogLine)) =
            parsed.OrderByDescending(Function(p) p.Value.Time).ThenByDescending(Function(p) p.Key)
        Dim rank As Integer = 0
        For Each pair As KeyValuePair(Of Integer, ExternalControlLogLine) In ordered.Take(maximum)
            result.Add(New ExternalControlLogRow(pair.Value, ExternalControlLogRow.Key(pair.Value, occurrences(pair.Key)), rank))
            rank += 1
        Next
        Return result.AsReadOnly()
    End Function

    ' ---- helpers ----------------------------------------------------------------------------------------------------------

    ''' <summary>The text cut to <paramref name="maxLength"/> characters with <c>..</c> in place of the rest (house style: two dots). The text
    ''' unchanged when it fits; never cuts a surrogate pair in two.</summary>
    Public Shared Function CutWithDots(text As String, maxLength As Integer) As String
        If String.IsNullOrEmpty(text) Then Return String.Empty
        If text.Length <= maxLength Then Return text
        If maxLength <= 2 Then Return ".."
        Dim keep As Integer = maxLength - 2
        If keep > 0 AndAlso Char.IsHighSurrogate(text(keep - 1)) Then keep -= 1
        Return text.Substring(0, keep) & ".."
    End Function

    Private Shared Function FieldValue(parts As String(), prefix As String) As String
        For index As Integer = 1 To parts.Length - 1
            If parts(index).StartsWith(prefix, StringComparison.Ordinal) Then Return parts(index).Substring(prefix.Length)
        Next
        Return Nothing
    End Function

    ''' <summary>The log writes "?" for a name it has none for.</summary>
    Private Shared Function IsUnnamed(name As String) As Boolean
        Return String.IsNullOrEmpty(name) OrElse String.Equals(name, "?", StringComparison.Ordinal)
    End Function

    Public Overrides Function ToString() As String
        Return NameOf(ExternalControlModel)
    End Function

End Class
#End If
