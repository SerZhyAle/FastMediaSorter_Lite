#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Text
Imports System.Text.Json

' FMSWIN-0776 (REMOTE-CONTROL 0.20, WINDOW.md 0.20): pure model of the two-view External control panel (C1 picker + auto-state,
' C2 one-press intent groups, inline `..` argument forms behind `More`, volume/brightness sliders, inline list row actions, and
' the closed `not-allowed-there` group).
'
' Pure: no WinForms, no WPF, no Localization calls, no registry, no file or network I/O; linked directly into Lite.Tests.

''' <summary>The two views of a dual-role External control window (WINDOW.md 0.20 section 4).</summary>
Public Enum ExternalControlView
    ControlOthers = 0
    ThisDevice = 1
End Enum

''' <summary>The nine intent groups of C2 in fixed display order (WINDOW.md 0.20 section 4 C2).</summary>
Public Enum ExternalControlPanelGroupKind
    Sound = 0
    Screen = 1
    Power = 2
    Find = 3
    Program = 4
    Broadcasts = 5
    Shares = 6
    Schedule = 7
    Terminal = 8
End Enum

''' <summary>How one offered verb is rendered inside C2.</summary>
Public Enum ExternalControlVerbKind
    OnePress = 0
    InlineArgs = 1
    MediaButtons = 2
    VolumeSlider = 3
    BrightnessSlider = 4
    ListTrigger = 5
    RowAction = 6
End Enum

''' <summary>A target device in C1 paired with its reachability (WINDOW.md 0.20 section 4 C1: unreachable devices last, unpickable).</summary>
Public NotInheritable Class ExternalControlTargetItem

    Public ReadOnly Property Device As RemoteControlTargetDevice
    Public ReadOnly Property IsReachable As Boolean

    Public Sub New(device As RemoteControlTargetDevice, isReachable As Boolean)
        Me.Device = device
        Me.IsReachable = isReachable
    End Sub

    Public Overrides Function ToString() As String
        Return If(Device Is Nothing, NameOf(ExternalControlTargetItem), Device.DeviceName)
    End Function

End Class

''' <summary>One argument field for an inline <c>..</c> C2 form with resolved plain-word caption.</summary>
Public NotInheritable Class ExternalControlPanelField

    Public ReadOnly Property Name As String
    Public ReadOnly Property Label As String
    Public ReadOnly Property Kind As String
    Public ReadOnly Property Required As Boolean
    Public ReadOnly Property Values As IReadOnlyList(Of String)
    Public ReadOnly Property DefaultValue As String

    Public Sub New(name As String, label As String, kind As String, required As Boolean,
                   values As IReadOnlyList(Of String), defaultValue As String)
        Me.Name = If(name, String.Empty)
        Me.Label = If(label, String.Empty)
        Me.Kind = If(String.IsNullOrEmpty(kind), "string", kind)
        Me.Required = required
        Me.Values = If(values, Array.Empty(Of String)())
        Me.DefaultValue = If(defaultValue, String.Empty)
    End Sub

    Public Overrides Function ToString() As String
        Return Name
    End Function

End Class

''' <summary>One verb placed into a C2 group (or into <c>not-allowed-there</c>).</summary>
Public NotInheritable Class ExternalControlPanelVerb

    Public ReadOnly Property Verb As RemoteControlOfferedVerb
    Public ReadOnly Property GroupKind As ExternalControlPanelGroupKind
    Public ReadOnly Property Kind As ExternalControlVerbKind
    Public ReadOnly Property Caption As String
    Public ReadOnly Property ButtonCaption As String
    Public ReadOnly Property UsedSummaryFallback As Boolean
    Public ReadOnly Property RequiredFields As IReadOnlyList(Of ExternalControlPanelField)
    Public ReadOnly Property OptionalFields As IReadOnlyList(Of ExternalControlPanelField)

    Public Sub New(verb As RemoteControlOfferedVerb, groupKind As ExternalControlPanelGroupKind, kind As ExternalControlVerbKind,
                   caption As String, usedSummaryFallback As Boolean,
                   requiredFields As IReadOnlyList(Of ExternalControlPanelField),
                   optionalFields As IReadOnlyList(Of ExternalControlPanelField))
        Me.Verb = verb
        Me.GroupKind = groupKind
        Me.Kind = kind
        Me.Caption = If(caption, String.Empty)
        Me.ButtonCaption = If(kind = ExternalControlVerbKind.InlineArgs AndAlso Not Me.Caption.EndsWith("..", StringComparison.Ordinal),
                              Me.Caption & "..",
                              Me.Caption)
        Me.UsedSummaryFallback = usedSummaryFallback
        Me.RequiredFields = If(requiredFields, Array.Empty(Of ExternalControlPanelField)())
        Me.OptionalFields = If(optionalFields, Array.Empty(Of ExternalControlPanelField)())
    End Sub

    Public ReadOnly Property HasFields As Boolean
        Get
            Return RequiredFields.Count > 0 OrElse OptionalFields.Count > 0
        End Get
    End Property

    Public Overrides Function ToString() As String
        Return If(Verb Is Nothing, Caption, Verb.Name)
    End Function

End Class

''' <summary>One non-empty intent group in C2.</summary>
Public NotInheritable Class ExternalControlPanelGroup

    Public ReadOnly Property Kind As ExternalControlPanelGroupKind
    Public ReadOnly Property Key As String
    Public ReadOnly Property Heading As String
    Public ReadOnly Property Verbs As IReadOnlyList(Of ExternalControlPanelVerb)

    Public Sub New(kind As ExternalControlPanelGroupKind, key As String, heading As String,
                   verbs As IReadOnlyList(Of ExternalControlPanelVerb))
        Me.Kind = kind
        Me.Key = If(key, String.Empty)
        Me.Heading = If(heading, String.Empty)
        Me.Verbs = If(verbs, Array.Empty(Of ExternalControlPanelVerb)())
    End Sub

    Public Overrides Function ToString() As String
        Return Heading
    End Function

End Class

''' <summary>Complete C2 layout for one target manifest: ordered intent groups plus disallowed commands.</summary>
Public NotInheritable Class ExternalControlPanelPlan

    Public ReadOnly Property Groups As IReadOnlyList(Of ExternalControlPanelGroup)
    Public ReadOnly Property DisallowedVerbs As IReadOnlyList(Of ExternalControlPanelVerb)

    Public Sub New(groups As IReadOnlyList(Of ExternalControlPanelGroup),
                   disallowedVerbs As IReadOnlyList(Of ExternalControlPanelVerb))
        Me.Groups = If(groups, Array.Empty(Of ExternalControlPanelGroup)())
        Me.DisallowedVerbs = If(disallowedVerbs, Array.Empty(Of ExternalControlPanelVerb)())
    End Sub

    Public Function FindVerb(verbName As String) As ExternalControlPanelVerb
        If String.IsNullOrEmpty(verbName) Then Return Nothing
        For Each g As ExternalControlPanelGroup In Groups
            For Each v As ExternalControlPanelVerb In g.Verbs
                If v.Verb IsNot Nothing AndAlso String.Equals(v.Verb.Name, verbName, StringComparison.Ordinal) Then Return v
            Next
        Next
        Return Nothing
    End Function

    Public Overrides Function ToString() As String
        Return NameOf(ExternalControlPanelPlan)
    End Function

End Class

''' <summary>One row returned by <c>broadcast list</c>, <c>share list</c>, or <c>schedule list</c> for inline row actions.</summary>
Public NotInheritable Class ExternalControlListRow

    Public ReadOnly Property ArgName As String
    Public ReadOnly Property ArgValue As String
    Public ReadOnly Property Label As String

    Public Sub New(argName As String, argValue As String, label As String)
        Me.ArgName = If(argName, String.Empty)
        Me.ArgValue = If(argValue, String.Empty)
        Me.Label = If(label, String.Empty)
    End Sub

    Public Overrides Function ToString() As String
        Return Label
    End Function

End Class

''' <summary>Structured device telemetry parsed from <c>device status</c> / <c>device volume-get</c> JSON.</summary>
Public NotInheritable Class ExternalControlDeviceReadings

    Public Property BatteryPercent As Integer?
    Public Property Charging As Boolean?
    Public Property ScreenOn As Boolean?
    Public Property Locked As Boolean?
    Public Property VolumePercent As Integer?
    Public Property Muted As Boolean?
    Public Property KeepAwake As Boolean?

End Class

''' <summary>Localized caption callbacks injected by the UI layer into <see cref="ExternalControlPanelModel"/>.</summary>
Public NotInheritable Class ExternalControlPanelText

    Public Property GroupHeading As Func(Of ExternalControlPanelGroupKind, String, String)
    Public Property StandardVerbCaption As Func(Of String, String)
    Public Property StandardFieldCaption As Func(Of String, String)

End Class

Public NotInheritable Class ExternalControlPanelModel

    Private Sub New()
    End Sub

    Private Shared ReadOnly OmittedVerbs As New HashSet(Of String)(StringComparer.Ordinal) From {
        "commands", "version", "status", "exchange status", "device status", "device volume-get"}

    Private Shared ReadOnly OnePressNoArgVerbs As New HashSet(Of String)(StringComparer.Ordinal) From {
        "show", "quit", "resource list",
        "broadcast list", "share list", "schedule list", "schedule history",
        "broadcast open", "schedule open",
        "file current", "file next", "file previous", "file first", "file last",
        "slideshow stop",
        "device lock", "device screen-off", "device sleep", "device hibernate",
        "device restart", "device shutdown", "device ring", "device screenshot",
        "device power-cancel", "device flashlight", "device dnd-set", "device ask-cancel"}

    Private Shared ReadOnly ListRowActionVerbs As New HashSet(Of String)(StringComparer.Ordinal) From {
        "broadcast stop", "share remove", "schedule run", "schedule remove"}

    Private Shared ReadOnly ListTriggerVerbs As New HashSet(Of String)(StringComparer.Ordinal) From {
        "broadcast list", "share list", "schedule list"}

    ''' <summary>Resolves the initial view for a dual-role window (WINDOW.md 0.20 section 4).</summary>
    Public Shared Function ResolveInitialView(rememberedToken As String, openedFromSwitchOn As Boolean) As ExternalControlView
        If openedFromSwitchOn Then Return ExternalControlView.ThisDevice
        If String.Equals(rememberedToken, ExternalControlKeys.ViewThis, StringComparison.OrdinalIgnoreCase) Then
            Return ExternalControlView.ThisDevice
        End If
        Return ExternalControlView.ControlOthers
    End Function

    ''' <summary>Serializes a view to its stable key token for local persistence.</summary>
    Public Shared Function ViewToken(view As ExternalControlView) As String
        Return If(view = ExternalControlView.ThisDevice, ExternalControlKeys.ViewThis, ExternalControlKeys.ViewControl)
    End Function

    ''' <summary>True when a target device can currently accept asks (holds an e2e key and is online or reached via Drive).</summary>
    Public Shared Function IsTargetReachable(device As RemoteControlTargetDevice) As Boolean
        If device Is Nothing OrElse Not device.CanSeal Then Return False
        Return device.IsOnline OrElse device.Transport = RemoteControlTransportKind.Drive
    End Function

    ''' <summary>Orders C1 devices with reachable targets first and unreachable targets last (WINDOW.md 0.20 section 4 C1).</summary>
    Public Shared Function OrderTargets(devices As IEnumerable(Of RemoteControlTargetDevice)) As IReadOnlyList(Of ExternalControlTargetItem)
        Dim reachable As New List(Of ExternalControlTargetItem)()
        Dim unreachable As New List(Of ExternalControlTargetItem)()
        If devices IsNot Nothing Then
            For Each d As RemoteControlTargetDevice In devices
                If d Is Nothing Then Continue For
                If IsTargetReachable(d) Then
                    reachable.Add(New ExternalControlTargetItem(d, True))
                Else
                    unreachable.Add(New ExternalControlTargetItem(d, False))
                End If
            Next
        End If
        reachable.AddRange(unreachable)
        Return reachable.AsReadOnly()
    End Function

    ''' <summary>Picks the remembered reachable device if still present and reachable, else the first reachable device.</summary>
    Public Shared Function ResolveInitialTarget(devices As IEnumerable(Of RemoteControlTargetDevice), rememberedDeviceId As String) As String
        Dim ordered As IReadOnlyList(Of ExternalControlTargetItem) = OrderTargets(devices)
        If Not String.IsNullOrEmpty(rememberedDeviceId) Then
            For Each item As ExternalControlTargetItem In ordered
                If item.IsReachable AndAlso String.Equals(item.Device.DeviceId, rememberedDeviceId, StringComparison.Ordinal) Then
                    Return item.Device.DeviceId
                End If
            Next
        End If
        For Each item As ExternalControlTargetItem In ordered
            If item.IsReachable Then Return item.Device.DeviceId
        Next
        Return Nothing
    End Function

    ''' <summary>Fixed group key for non-program groups; empty string for <see cref="ExternalControlPanelGroupKind.Program"/>.</summary>
    Public Shared Function GroupKey(kind As ExternalControlPanelGroupKind) As String
        Select Case kind
            Case ExternalControlPanelGroupKind.Sound : Return ExternalControlKeys.GSound
            Case ExternalControlPanelGroupKind.Screen : Return ExternalControlKeys.GScreen
            Case ExternalControlPanelGroupKind.Power : Return ExternalControlKeys.GPower
            Case ExternalControlPanelGroupKind.Find : Return ExternalControlKeys.GFind
            Case ExternalControlPanelGroupKind.Broadcasts : Return ExternalControlKeys.GBroadcasts
            Case ExternalControlPanelGroupKind.Shares : Return ExternalControlKeys.GShares
            Case ExternalControlPanelGroupKind.Schedule : Return ExternalControlKeys.GSchedule
            Case ExternalControlPanelGroupKind.Terminal : Return ExternalControlKeys.GTerminal
            Case Else : Return String.Empty
        End Select
    End Function

    ''' <summary>Maps a verb name to its intent group in C2 (WINDOW.md 0.20 section 4 C2 and section 6).</summary>
    Public Shared Function ClassifyGroup(verbName As String) As ExternalControlPanelGroupKind
        Select Case verbName
            Case "device media-control", "device volume-set"
                Return ExternalControlPanelGroupKind.Sound
            Case "device brightness-set", "device screen-off", "device keep-awake", "device flashlight"
                Return ExternalControlPanelGroupKind.Screen
            Case "device power-cancel", "device lock", "device sleep", "device hibernate", "device restart", "device shutdown"
                Return ExternalControlPanelGroupKind.Power
            Case "device ring", "device notify", "device screenshot", "device dnd-set", "device ask", "device ask-cancel"
                Return ExternalControlPanelGroupKind.Find
            Case "broadcast list", "broadcast stop", "broadcast open"
                Return ExternalControlPanelGroupKind.Broadcasts
            Case "share list", "share add", "share remove"
                Return ExternalControlPanelGroupKind.Shares
            Case "schedule list", "schedule history", "schedule add", "schedule run", "schedule remove", "schedule open"
                Return ExternalControlPanelGroupKind.Schedule
            Case "device exec"
                Return ExternalControlPanelGroupKind.Terminal
            Case Else
                Return ExternalControlPanelGroupKind.Program
        End Select
    End Function

    ''' <summary>True when a verb should not appear as a button in C2 (meta/reading verbs, inactive power-cancel, or
    ''' ask-cancel while no question waits).</summary>
    Public Shared Function IsOmittedInPanel(verbName As String, powerCountdownActive As Boolean,
                                            Optional questionWaiting As Boolean = False) As Boolean
        If String.IsNullOrEmpty(verbName) Then Return True
        If OmittedVerbs.Contains(verbName) Then Return True
        If String.Equals(verbName, "device power-cancel", StringComparison.Ordinal) Then Return Not powerCountdownActive
        If String.Equals(verbName, "device ask-cancel", StringComparison.Ordinal) Then Return Not questionWaiting
        Return False
    End Function

    ''' <summary>Builds the grouped C2 panel plan and the disabled <c>not-allowed-there</c> list for a target manifest.</summary>
    Public Shared Function BuildPanel(manifest As RemoteControlOfferedManifest,
                                      targetProgramName As String,
                                      powerCountdownActive As Boolean,
                                      Optional text As ExternalControlPanelText = Nothing,
                                      Optional questionWaiting As Boolean = False) As ExternalControlPanelPlan
        Dim buckets As New Dictionary(Of ExternalControlPanelGroupKind, List(Of ExternalControlPanelVerb))()
        For Each kind As ExternalControlPanelGroupKind In [Enum].GetValues(GetType(ExternalControlPanelGroupKind))
            buckets(kind) = New List(Of ExternalControlPanelVerb)()
        Next
        Dim disallowed As New List(Of ExternalControlPanelVerb)()

        If manifest IsNot Nothing AndAlso manifest.Verbs IsNot Nothing Then
            For Each v As RemoteControlOfferedVerb In manifest.Verbs
                If v Is Nothing OrElse IsOmittedInPanel(v.Name, powerCountdownActive, questionWaiting) Then Continue For
                Dim grp As ExternalControlPanelGroupKind = ClassifyGroup(v.Name)
                Dim verbKind As ExternalControlVerbKind = ClassifyVerbKind(v)
                Dim usedFallback As Boolean = False
                Dim caption As String = ResolveVerbCaption(v, text, usedFallback)
                Dim reqFields As New List(Of ExternalControlPanelField)()
                Dim optFields As New List(Of ExternalControlPanelField)()
                BuildFields(v, text, reqFields, optFields)
                Dim item As New ExternalControlPanelVerb(v, grp, verbKind, caption, usedFallback, reqFields.AsReadOnly(), optFields.AsReadOnly())
                If Not v.IsAllowedHere Then
                    disallowed.Add(item)
                Else
                    buckets(grp).Add(item)
                End If
            Next
        End If

        Dim groups As New List(Of ExternalControlPanelGroup)()
        Dim programHeading As String = ResolveProgramHeading(manifest, targetProgramName)
        For Each kind As ExternalControlPanelGroupKind In [Enum].GetValues(GetType(ExternalControlPanelGroupKind))
            Dim list As List(Of ExternalControlPanelVerb) = buckets(kind)
            If list.Count = 0 Then Continue For
            OrderGroupVerbs(kind, list)
            Dim heading As String = If(kind = ExternalControlPanelGroupKind.Program,
                                       programHeading,
                                       If(text IsNot Nothing AndAlso text.GroupHeading IsNot Nothing,
                                          text.GroupHeading.Invoke(kind, programHeading),
                                          GroupKey(kind)))
            groups.Add(New ExternalControlPanelGroup(kind, GroupKey(kind), heading, list.AsReadOnly()))
        Next
        Return New ExternalControlPanelPlan(groups.AsReadOnly(), disallowed.AsReadOnly())
    End Function

    Private Shared Function ClassifyVerbKind(verb As RemoteControlOfferedVerb) As ExternalControlVerbKind
        Select Case verb.Name
            Case "device media-control" : Return ExternalControlVerbKind.MediaButtons
            Case "device volume-set" : Return ExternalControlVerbKind.VolumeSlider
            Case "device brightness-set" : Return ExternalControlVerbKind.BrightnessSlider
        End Select
        If ListTriggerVerbs.Contains(verb.Name) Then Return ExternalControlVerbKind.ListTrigger
        If ListRowActionVerbs.Contains(verb.Name) Then Return ExternalControlVerbKind.RowAction
        If OnePressNoArgVerbs.Contains(verb.Name) Then Return ExternalControlVerbKind.OnePress
        If verb.Args Is Nothing OrElse verb.Args.Count = 0 Then Return ExternalControlVerbKind.OnePress
        Return ExternalControlVerbKind.InlineArgs
    End Function

    ''' <summary>Resolves a verb caption per WINDOW.md 0.20 section 4 C2: section 6 standardized caption, else target
    ''' <c>remote.title</c>, else first sentence of <c>summary</c> cut to one line.</summary>
    Public Shared Function ResolveVerbCaption(verb As RemoteControlOfferedVerb,
                                              text As ExternalControlPanelText,
                                              ByRef usedSummaryFallback As Boolean) As String
        usedSummaryFallback = False
        If verb Is Nothing Then Return String.Empty
        If text IsNot Nothing AndAlso text.StandardVerbCaption IsNot Nothing Then
            Dim stdCaption As String = text.StandardVerbCaption.Invoke(verb.Name)
            If Not String.IsNullOrWhiteSpace(stdCaption) Then Return stdCaption.Trim()
        End If
        If Not String.IsNullOrWhiteSpace(verb.RemoteTitle) Then
            Return ExternalControlModel.CutWithDots(CollapseWhitespace(verb.RemoteTitle), 40)
        End If
        usedSummaryFallback = True
        Return FirstSentenceOneLine(verb.Summary, verb.Name)
    End Function

    ''' <summary>Extracts the first sentence of a manifest summary as a single clean line (WINDOW.md 0.20 section 4 C2 fallback).</summary>
    Public Shared Function FirstSentenceOneLine(summary As String, fallback As String) As String
        Dim clean As String = CollapseWhitespace(summary)
        If clean.Length = 0 Then Return If(fallback, String.Empty)
        Dim cutAt As Integer = -1
        For i As Integer = 0 To clean.Length - 1
            Dim ch As Char = clean(i)
            If ch = "."c OrElse ch = "!"c OrElse ch = "?"c Then
                If i = clean.Length - 1 OrElse Char.IsWhiteSpace(clean(i + 1)) Then
                    cutAt = If(ch = "."c, i, i + 1)
                    Exit For
                End If
            End If
        Next
        Dim sentence As String = If(cutAt > 0, clean.Substring(0, cutAt).Trim(), clean)
        If sentence.Length = 0 Then sentence = If(fallback, String.Empty)
        Return ExternalControlModel.CutWithDots(sentence, 64)
    End Function

    Private Shared Function CollapseWhitespace(value As String) As String
        If String.IsNullOrWhiteSpace(value) Then Return String.Empty
        Dim sb As New StringBuilder(value.Length)
        Dim lastWasSpace As Boolean = True
        For Each ch As Char In value
            If Char.IsWhiteSpace(ch) Then
                If Not lastWasSpace Then
                    sb.Append(" "c)
                    lastWasSpace = True
                End If
            Else
                sb.Append(ch)
                lastWasSpace = False
            End If
        Next
        Return sb.ToString().Trim()
    End Function

    Private Shared Sub BuildFields(verb As RemoteControlOfferedVerb,
                                   text As ExternalControlPanelText,
                                   reqFields As List(Of ExternalControlPanelField),
                                   optFields As List(Of ExternalControlPanelField))
        If verb Is Nothing OrElse verb.Args Is Nothing Then Return
        For Each a As RemoteControlOfferedArg In verb.Args
            If a Is Nothing OrElse a.Name.Length = 0 Then Continue For
            ' rule 30: the controller chooses the question-id itself; the person never types one
            If a.Name = "question-id" AndAlso verb.Name = "device ask" Then Continue For
            Dim label As String = Nothing
            If text IsNot Nothing AndAlso text.StandardFieldCaption IsNot Nothing Then
                label = text.StandardFieldCaption.Invoke(a.Name)
            End If
            If String.IsNullOrWhiteSpace(label) AndAlso Not String.IsNullOrWhiteSpace(a.Title) Then
                label = a.Title.Trim()
            End If
            If String.IsNullOrWhiteSpace(label) Then
                label = HumanizeArgName(a.Name)
            End If
            Dim field As New ExternalControlPanelField(a.Name, label, a.Kind, a.Required, a.Values, a.DefaultValue)
            If a.Required Then
                reqFields.Add(field)
            Else
                optFields.Add(field)
            End If
        Next
    End Sub

    Private Shared Function HumanizeArgName(name As String) As String
        If String.IsNullOrWhiteSpace(name) Then Return String.Empty
        Dim plain As String = name.Trim().TrimStart("-"c).Replace("-"c, " "c)
        If plain.Length = 0 Then Return String.Empty
        Return Char.ToUpperInvariant(plain(0)) & plain.Substring(1)
    End Function

    Private Shared Function ResolveProgramHeading(manifest As RemoteControlOfferedManifest, targetProgramName As String) As String
        If Not String.IsNullOrWhiteSpace(targetProgramName) Then Return targetProgramName.Trim()
        If manifest IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(manifest.Product) Then Return manifest.Product.Trim()
        Return "Program"
    End Function

    Private Shared Sub OrderGroupVerbs(kind As ExternalControlPanelGroupKind, list As List(Of ExternalControlPanelVerb))
        If kind = ExternalControlPanelGroupKind.Power Then
            list.Sort(Function(a, b)
                          Dim aCancel As Boolean = a.Verb IsNot Nothing AndAlso String.Equals(a.Verb.Name, "device power-cancel", StringComparison.Ordinal)
                          Dim bCancel As Boolean = b.Verb IsNot Nothing AndAlso String.Equals(b.Verb.Name, "device power-cancel", StringComparison.Ordinal)
                          If aCancel <> bCancel Then Return If(aCancel, -1, 1)
                          Return 0
                      End Function)
        ElseIf kind = ExternalControlPanelGroupKind.Program Then
            ' Older targets lacking remote.title fall back to summary and stand last in the program's group.
            list.Sort(Function(a, b) a.UsedSummaryFallback.CompareTo(b.UsedSummaryFallback))
        End If
    End Sub

    ''' <summary>Parses rows from <c>broadcast list</c>, <c>share list</c>, or <c>schedule list</c> answers for inline row buttons.</summary>
    Public Shared Function ParseListRows(verbName As String, dataJson As String) As IReadOnlyList(Of ExternalControlListRow)
        Dim rows As New List(Of ExternalControlListRow)()
        If String.IsNullOrWhiteSpace(verbName) OrElse String.IsNullOrWhiteSpace(dataJson) Then Return rows.AsReadOnly()
        Try
            Using doc As JsonDocument = JsonDocument.Parse(dataJson)
                Dim root As JsonElement = doc.RootElement
                If root.ValueKind <> JsonValueKind.Object Then Return rows.AsReadOnly()
                Select Case verbName
                    Case "broadcast list"
                        Dim arr As JsonElement = Nothing
                        If root.TryGetProperty("broadcasts", arr) AndAlso arr.ValueKind = JsonValueKind.Array Then
                            For Each item As JsonElement In arr.EnumerateArray()
                                If item.ValueKind <> JsonValueKind.Object Then Continue For
                                Dim id As String = JsonText(item, "id")
                                If id.Length = 0 Then Continue For
                                Dim title As String = JsonText(item, "title")
                                Dim kind As String = JsonText(item, "kind")
                                Dim label As String = If(title.Length > 0, title, id)
                                If kind.Length > 0 AndAlso Not String.Equals(label, kind, StringComparison.OrdinalIgnoreCase) Then
                                    label &= " (" & kind & ")"
                                End If
                                rows.Add(New ExternalControlListRow("id", id, label))
                            Next
                        End If
                    Case "share list"
                        Dim arr As JsonElement = Nothing
                        If root.TryGetProperty("shares", arr) AndAlso arr.ValueKind = JsonValueKind.Array Then
                            For Each item As JsonElement In arr.EnumerateArray()
                                If item.ValueKind <> JsonValueKind.Object Then Continue For
                                Dim folder As String = JsonText(item, "folder")
                                If folder.Length = 0 Then Continue For
                                Dim state As String = JsonText(item, "state")
                                Dim label As String = If(state.Length > 0, folder & " (" & state & ")", folder)
                                rows.Add(New ExternalControlListRow("target", folder, label))
                            Next
                        End If
                    Case "schedule list"
                        Dim arr As JsonElement = Nothing
                        If root.TryGetProperty("operations", arr) AndAlso arr.ValueKind = JsonValueKind.Array Then
                            For Each item As JsonElement In arr.EnumerateArray()
                                If item.ValueKind <> JsonValueKind.Object Then Continue For
                                Dim id As String = JsonText(item, "id")
                                If id.Length = 0 Then Continue For
                                Dim name As String = JsonText(item, "name")
                                Dim action As String = JsonText(item, "action")
                                Dim source As String = JsonText(item, "source")
                                Dim destination As String = JsonText(item, "destination")
                                If destination.Length = 0 Then destination = JsonText(item, "target")
                                Dim route As String = If(source.Length > 0 AndAlso destination.Length > 0,
                                                         source & " -> " & destination,
                                                         If(source.Length > 0, source, destination))
                                Dim startTime As String = JsonText(item, "startTime")
                                Dim label As String = If(name.Length > 0, name, id)
                                If action.Length > 0 Then label &= " (" & action & ")"
                                If route.Length > 0 Then label &= " - " & route
                                If startTime.Length > 0 Then label &= " - " & startTime
                                rows.Add(New ExternalControlListRow("target", id, label))
                            Next
                        End If
                End Select
            End Using
        Catch ex As JsonException
        End Try
        Return rows.AsReadOnly()
    End Function

    ''' <summary>Parses telemetry from a <c>device status</c> or <c>device volume-get</c> answer.</summary>
    Public Shared Function ParseDeviceReadings(dataJson As String) As ExternalControlDeviceReadings
        Dim r As New ExternalControlDeviceReadings()
        If String.IsNullOrWhiteSpace(dataJson) Then Return r
        Try
            Using doc As JsonDocument = JsonDocument.Parse(dataJson)
                Dim root As JsonElement = doc.RootElement
                If root.ValueKind <> JsonValueKind.Object Then Return r
                r.BatteryPercent = JsonInt(root, "batteryPercent")
                r.Charging = JsonBool(root, "charging")
                r.ScreenOn = JsonBool(root, "screenOn")
                r.Locked = JsonBool(root, "locked")
                r.VolumePercent = JsonInt(root, "volumePercent")
                If Not r.VolumePercent.HasValue Then r.VolumePercent = JsonInt(root, "level")
                r.Muted = JsonBool(root, "muted")
                r.KeepAwake = JsonBool(root, "keepAwake")
            End Using
        Catch ex As JsonException
        End Try
        Return r
    End Function

    ''' <summary>Parses <c>ready</c> from a target <c>status</c> answer.</summary>
    Public Shared Function ParseStatusReady(dataJson As String) As Boolean?
        If String.IsNullOrWhiteSpace(dataJson) Then Return Nothing
        Try
            Using doc As JsonDocument = JsonDocument.Parse(dataJson)
                If doc.RootElement.ValueKind = JsonValueKind.Object Then Return JsonBool(doc.RootElement, "ready")
            End Using
        Catch ex As JsonException
        End Try
        Return Nothing
    End Function

    ''' <summary>Parses the exchange server host from a target <c>exchange status</c> answer (REMOTE-CONTROL 0.23 rule 29,
    ''' WINDOW.md 0.23 section 4 C1). Returns the host without port and without IPv6 brackets when <c>connected</c> is JSON
    ''' <c>true</c> and <c>server</c> is a non-empty string; returns empty string otherwise and never falls back to product-specific
    ''' members.</summary>
    Public Shared Function ParseExchangeState(dataJson As String) As String
        If String.IsNullOrWhiteSpace(dataJson) Then Return String.Empty
        Try
            Using doc As JsonDocument = JsonDocument.Parse(dataJson)
                Dim root As JsonElement = doc.RootElement
                If root.ValueKind <> JsonValueKind.Object Then Return String.Empty
                Dim connected As Boolean? = JsonBool(root, "connected")
                If Not connected.HasValue OrElse Not connected.Value Then Return String.Empty
                Return ExtractServerHost(JsonText(root, "server"))
            End Using
        Catch ex As JsonException
        End Try
        Return String.Empty
    End Function

    ''' <summary>Extracts the host from a <c>&lt;host&gt;:&lt;port&gt;</c> server address without port or IPv6 brackets.</summary>
    Public Shared Function ExtractServerHost(server As String) As String
        If String.IsNullOrWhiteSpace(server) Then Return String.Empty
        Dim trimmed As String = server.Trim()
        If trimmed.StartsWith("[", StringComparison.Ordinal) Then
            Dim closeIdx As Integer = trimmed.IndexOf("]"c)
            If closeIdx <= 1 Then Return String.Empty
            Return trimmed.Substring(1, closeIdx - 1).Trim()
        End If
        Dim firstColon As Integer = trimmed.IndexOf(":"c)
        If firstColon < 0 Then Return trimmed
        Dim lastColon As Integer = trimmed.LastIndexOf(":"c)
        If firstColon = lastColon Then
            ' Single colon: <host>:<port>
            Dim host As String = trimmed.Substring(0, firstColon).Trim()
            Return host
        End If
        ' Multiple colons without brackets: bare IPv6 literal without port
        Return trimmed
    End Function

    Private Shared Function JsonText(obj As JsonElement, prop As String) As String
        Dim el As JsonElement = Nothing
        If obj.TryGetProperty(prop, el) AndAlso el.ValueKind = JsonValueKind.String Then Return If(el.GetString(), String.Empty)
        Return String.Empty
    End Function

    Private Shared Function JsonInt(obj As JsonElement, prop As String) As Integer?
        Dim el As JsonElement = Nothing
        Dim v As Integer
        If obj.TryGetProperty(prop, el) AndAlso el.ValueKind = JsonValueKind.Number AndAlso el.TryGetInt32(v) Then Return v
        Return Nothing
    End Function

    Private Shared Function JsonBool(obj As JsonElement, prop As String) As Boolean?
        Dim el As JsonElement = Nothing
        If obj.TryGetProperty(prop, el) Then
            If el.ValueKind = JsonValueKind.True Then Return True
            If el.ValueKind = JsonValueKind.False Then Return False
        End If
        Return Nothing
    End Function

End Class
#End If
