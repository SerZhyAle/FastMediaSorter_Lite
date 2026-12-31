Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System
Imports System.Collections.Generic
Imports System.Globalization

''' <summary>One computer of "My devices" with the linked programs on it.</summary>
Friend NotInheritable Class MyDevicesGroup(Of T)
    Friend Sub New(title As String, isThisComputer As Boolean, members As IReadOnlyList(Of T))
        Me.Title = title
        Me.IsThisComputer = isThisComputer
        Me.Members = members
    End Sub

    Friend ReadOnly Property Title As String
    Friend ReadOnly Property IsThisComputer As Boolean
    Friend ReadOnly Property Members As IReadOnlyList(Of T)
End Class

''' <summary>The ordered content of "My devices": linked devices by computer, then the records that are not linked, and any folded older offline duplicates.</summary>
Friend NotInheritable Class MyDevicesList(Of T)
    Friend Sub New(groups As IReadOnlyList(Of MyDevicesGroup(Of T)), notLinked As IReadOnlyList(Of T),
                   Optional foldedDuplicates As IReadOnlyList(Of T) = Nothing)
        Me.Groups = groups
        Me.NotLinked = notLinked
        Me.FoldedDuplicates = If(foldedDuplicates, Array.Empty(Of T)())
    End Sub

    Friend ReadOnly Property Groups As IReadOnlyList(Of MyDevicesGroup(Of T))
    Friend ReadOnly Property NotLinked As IReadOnlyList(Of T)
    Friend ReadOnly Property FoldedDuplicates As IReadOnlyList(Of T)
End Class

''' <summary>
''' Window-free list model of "My devices" (REMOTE-CONTROL 0.35; WINDOW.md 0.35 section 4a, "One order"), shared by
''' the viewer and the Share Manager. Every account record stays its own row; nothing is merged.
''' </summary>
Friend NotInheritable Class MyDevicesListModel

    ''' <summary>The fixed short program names of DEVICE-EXCHANGE item DN-1.</summary>
    Private Shared ReadOnly ShortProgramNames As String() = {
        "FMS Share", "FMS Viewer", "CyrFlip", "FileDO", "STREAMS Player", "FMS Agent", "FMS Web", "FMS", "StreamsPlayer"}

    ''' <summary>Trailing " - &lt;program&gt;" display suffixes produced by DeviceWithProgram / DisplayLabel / ProductNames (longest first).</summary>
    Private Shared ReadOnly ProgramDisplaySuffixes As String() = {
        "Share Manager - Fast Media Sorter & Sharing",
        "Fast Media Sorter & Sharing for Windows",
        "Fast Media Sorter & Organizer for Android",
        "Fast Media Sorter & Organizer для годинника",
        "Fast Media Sorter & Organizer per orologio",
        "Fast Media Sorter & Organizer pour montre",
        "Fast Media Sorter & Organizer para relógio",
        "Fast Media Sorter & Organizer para reloj",
        "Fast Media Sorter & Organizer для часов",
        "Fast Media Sorter & Organizer for Watch",
        "Fast Media Sorter & Organizer für Uhr",
        "Fast Media Sorter & Organizer للساعة",
        "घड़ी के लिए Fast Media Sorter & Organizer",
        "ঘড়ির জন্য Fast Media Sorter & Organizer",
        "گھڑی کے لیے Fast Media Sorter & Organizer",
        "Fast Media Sorter & Organizer 手表版",
        "Fast Media Sorter & Sharing",
        "Fast Media Sorter & Organizer",
        "FastMediaSorter for Web",
        "StreamsPlayer for Android",
        "StreamsPlayer for Windows",
        "STREAMS Player for Windows",
        "StreamsPlayer для годинника",
        "StreamsPlayer per orologio",
        "StreamsPlayer pour montre",
        "StreamsPlayer para relógio",
        "StreamsPlayer para reloj",
        "StreamsPlayer для часов",
        "StreamsPlayer for Watch",
        "StreamsPlayer für Uhr",
        "StreamsPlayer للساعة",
        "घड़ी के लिए StreamsPlayer",
        "ঘড়ির জন্য StreamsPlayer",
        "گھڑی کے لیے StreamsPlayer",
        "StreamsPlayer 手表版",
        "STREAMS Player",
        "StreamsPlayer",
        "CyrFlip for Windows",
        "CyrFlip",
        "FileDO Commander",
        "FileDO",
        "Share Manager",
        "FastMediaSorter"}

    ''' <summary>Known DN-1 short names and legacy localized viewer/Share Manager suffixes that may appear in trailing parentheses.</summary>
    Private Shared ReadOnly BracketProgramSuffixes As String() = {
        "Fast Media Sorter & Sharing for Windows",
        "Fast Media Sorter & Sharing",
        "FileDO Commander",
        "STREAMS Player",
        "StreamsPlayer",
        "Share Manager",
        "FMS Share",
        "FMS Viewer",
        "FMS Agent",
        "FMS Web",
        "CyrFlip",
        "FileDO",
        "FMS",
        "viewer",
        "просмотрщик",
        "переглядач",
        "Betrachter",
        "visualizzatore",
        "visor",
        "visionneuse",
        "visualizador",
        "العارض",
        "عارض",
        "व्यूअर",
        "ভিউয়ার",
        "ویوئر",
        "ویوور",
        "查看器",
        "share",
        "менеджер общего доступа",
        "общий доступ",
        "менеджер спільного доступу",
        "спільний доступ",
        "Freigabe-Manager",
        "Gestore condivisione",
        "Gestor de uso compartido",
        "Gestionnaire de partage",
        "Gerenciador de compartilhamento",
        "مدير المشاركة",
        "शेयर मैनेजर",
        "শেয়ার ম্যানেজার",
        "شیئر مینیجر",
        "共享管理器"}

    Private Sub New()
    End Sub

    ''' <summary>WINDOW.md 0.36 section 4a: offline records older than 30 days (or with no readable lastSeen) are long unseen.</summary>
    Friend Shared ReadOnly LongUnseenLimit As TimeSpan = TimeSpan.FromDays(30)

    ''' <summary>Parses an RFC 3339 timestamp to UTC.</summary>
    Friend Shared Function TryParseLastSeenUtc(lastSeen As String, ByRef moment As DateTimeOffset) As Boolean
        moment = DateTimeOffset.MinValue
        If String.IsNullOrWhiteSpace(lastSeen) Then Return False
        Return DateTimeOffset.TryParse(lastSeen, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal Or DateTimeStyles.AdjustToUniversal, moment)
    End Function

    ''' <summary>True when a device is not online and either has no readable RFC 3339 lastSeen or was last seen more than 30 days ago.</summary>
    Friend Shared Function IsLongUnseen(isOnline As Boolean, lastSeen As String, nowUtc As DateTimeOffset) As Boolean
        If isOnline Then Return False
        Dim moment As DateTimeOffset
        If Not TryParseLastSeenUtc(lastSeen, moment) Then Return True
        Return (nowUtc.ToUniversalTime() - moment) > LongUnseenLimit
    End Function

    ''' <summary>Returns the records matching <see cref="IsLongUnseen"/> in input order.</summary>
    Friend Shared Function LongUnseenOf(Of T)(items As IEnumerable(Of T),
                                              isOnline As Func(Of T, Boolean),
                                              lastSeen As Func(Of T, String),
                                              nowUtc As DateTimeOffset) As IReadOnlyList(Of T)
        Dim result As New List(Of T)()
        If items Is Nothing Then Return result.AsReadOnly()
        For Each item As T In items
            If item Is Nothing Then Continue For
            Dim online As Boolean = (isOnline IsNot Nothing AndAlso isOnline(item))
            Dim seen As String = If(lastSeen Is Nothing, String.Empty, lastSeen(item))
            If IsLongUnseen(online, seen, nowUtc) Then result.Add(item)
        Next
        Return result.AsReadOnly()
    End Function

    ''' <summary>True when a not-linked record should display the update hint: it requires an update and is not long unseen.</summary>
    Friend Shared Function ShouldShowUpdateHint(requiresUpdate As Boolean, isOnline As Boolean, lastSeen As String, nowUtc As DateTimeOffset) As Boolean
        Return requiresUpdate AndAlso Not IsLongUnseen(isOnline, lastSeen, nowUtc)
    End Function

    ''' <summary>The computer name of a device name: without trailing " - &lt;program&gt;" or " (&lt;known program or legacy localized suffix&gt;)".
    ''' Text in brackets that is no known program name stays part of the name, and a name is never stripped down to empty.</summary>
    Friend Shared Function ComputerName(deviceName As String) As String
        Dim name As String = If(deviceName, String.Empty).Trim()
        If name.Length = 0 Then Return String.Empty

        Dim changed As Boolean = True
        While changed AndAlso name.Length > 0
            changed = False
            For Each program As String In ProgramDisplaySuffixes
                Dim suffix As String = " - " & program
                If name.Length > suffix.Length AndAlso name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) Then
                    Dim candidate As String = name.Substring(0, name.Length - suffix.Length).TrimEnd()
                    If candidate.Length > 0 Then
                        name = candidate
                        changed = True
                        Exit For
                    End If
                End If
            Next
            If changed Then Continue While

            For Each program As String In BracketProgramSuffixes
                For Each brackets As String() In New String()() {
                    New String() {" (", ")"},
                    New String() {"（", "）"},
                    New String() {" (", "）"}}
                    Dim suffix As String = brackets(0) & program & brackets(1)
                    If name.Length > suffix.Length AndAlso name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) Then
                        Dim candidate As String = name.Substring(0, name.Length - suffix.Length).TrimEnd()
                        If candidate.Length > 0 Then
                            name = candidate
                            changed = True
                            Exit For
                        End If
                    End If
                Next
                If changed Then Exit For
            Next
        End While
        Return name
    End Function

    ''' <summary>Groups the linked items by computer (this computer first, then by name; inside a group by program
    ''' name) and keeps every other item in the not-linked list, in the same order of computer and program.</summary>
    Friend Shared Function Build(Of T)(items As IEnumerable(Of T),
                                       deviceId As Func(Of T, String),
                                       deviceName As Func(Of T, String),
                                       programName As Func(Of T, String),
                                       isLinked As Func(Of T, Boolean),
                                       thisComputer As String) As MyDevicesList(Of T)
        Return Build(Of T)(items, deviceId, deviceName, programName, isLinked, thisComputer, Nothing, Nothing)
    End Function

    ''' <summary>Groups the linked items by computer, orders equal-(deviceName, programName) rows online and most recently seen first,
    ''' and folds subsequent offline duplicates into <see cref="MyDevicesList(Of T).FoldedDuplicates"/> while keeping simultaneously online rows visible.</summary>
    Friend Shared Function Build(Of T)(items As IEnumerable(Of T),
                                       deviceId As Func(Of T, String),
                                       deviceName As Func(Of T, String),
                                       programName As Func(Of T, String),
                                       isLinked As Func(Of T, Boolean),
                                       thisComputer As String,
                                       isOnline As Func(Of T, Boolean),
                                       lastSeen As Func(Of T, String)) As MyDevicesList(Of T)
        Dim compare As Comparison(Of T) =
            Function(a, b)
                Dim c As Integer = StringComparer.CurrentCultureIgnoreCase.Compare(ComputerName(deviceName(a)), ComputerName(deviceName(b)))
                If c <> 0 Then Return c
                c = StringComparer.CurrentCultureIgnoreCase.Compare(If(programName(a), ""), If(programName(b), ""))
                If c <> 0 Then Return c
                c = StringComparer.CurrentCultureIgnoreCase.Compare(If(deviceName(a), ""), If(deviceName(b), ""))
                If c <> 0 Then Return c
                If isOnline IsNot Nothing Then
                    Dim onA As Boolean = isOnline(a)
                    Dim onB As Boolean = isOnline(b)
                    If onA <> onB Then Return If(onB, 1, -1)
                End If
                If lastSeen IsNot Nothing Then
                    Dim tsA As DateTimeOffset
                    Dim tsB As DateTimeOffset
                    Dim hasA As Boolean = TryParseLastSeenUtc(lastSeen(a), tsA)
                    Dim hasB As Boolean = TryParseLastSeenUtc(lastSeen(b), tsB)
                    If hasA <> hasB Then Return If(hasB, 1, -1)
                    If hasA AndAlso hasB Then
                        c = tsB.CompareTo(tsA)
                        If c <> 0 Then Return c
                    End If
                End If
                Return StringComparer.Ordinal.Compare(deviceId(a), deviceId(b))
            End Function

        Dim linked As New List(Of T)()
        Dim notLinked As New List(Of T)()
        If items IsNot Nothing Then
            For Each item As T In items
                If item Is Nothing Then Continue For
                If isLinked(item) Then linked.Add(item) Else notLinked.Add(item)
            Next
        End If
        linked.Sort(compare)
        notLinked.Sort(compare)

        ' A record with no name has no computer to share: it is a group of its own.
        Dim byKey As New Dictionary(Of String, List(Of T))(StringComparer.OrdinalIgnoreCase)
        Dim order As New List(Of KeyValuePair(Of String, List(Of T)))()
        For Each item As T In linked
            Dim title As String = ComputerName(deviceName(item))
            Dim key As String = If(title.Length > 0, title, ChrW(0) & deviceId(item))
            Dim members As List(Of T) = Nothing
            If Not byKey.TryGetValue(key, members) Then
                members = New List(Of T)()
                byKey(key) = members
                order.Add(New KeyValuePair(Of String, List(Of T))(title, members))
            End If
            members.Add(item)
        Next

        Dim own As String = ComputerName(thisComputer)
        Dim first As New List(Of MyDevicesGroup(Of T))()
        Dim rest As New List(Of MyDevicesGroup(Of T))()
        Dim folded As New List(Of T)()
        For Each pair As KeyValuePair(Of String, List(Of T)) In order
            Dim visibleMembers As List(Of T)
            If isOnline IsNot Nothing Then
                visibleMembers = New List(Of T)()
                Dim seenNames As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
                For Each member As T In pair.Value
                    Dim rawName As String = If(deviceName(member), String.Empty).Trim()
                    Dim rawProg As String = If(programName(member), String.Empty).Trim()
                    Dim nameKey As String = rawName & ChrW(0) & rawProg
                    If rawName.Length > 0 AndAlso Not seenNames.Add(nameKey) AndAlso Not isOnline(member) Then
                        folded.Add(member)
                    Else
                        visibleMembers.Add(member)
                    End If
                Next
            Else
                visibleMembers = pair.Value
            End If
            Dim isOwn As Boolean = own.Length > 0 AndAlso String.Equals(pair.Key, own, StringComparison.OrdinalIgnoreCase)
            Dim group As New MyDevicesGroup(Of T)(pair.Key, isOwn, visibleMembers.AsReadOnly())
            If isOwn Then first.Add(group) Else rest.Add(group)
        Next
        first.AddRange(rest)
        Return New MyDevicesList(Of T)(first.AsReadOnly(), notLinked.AsReadOnly(), folded.AsReadOnly())
    End Function

End Class

''' <summary>Which side of device linking this device is on (WINDOW.md 0.36 section 4a).</summary>
Friend Enum LinkScreenChoice
    None = 0
    AddMine = 1
    JoinMine = 2
End Enum

''' <summary>Active step of the guided link screen (one step visible at a time).</summary>
Friend Enum LinkScreenStep
    ChooseRole = 0
    OpenOtherDevice = 1
    ExchangeLink = 2
    VerifyCode = 3
    ConfirmLink = 4
End Enum

''' <summary>Pure navigation state machine for the mirrored link-screen dialogs (REMOTE-CONTROL 0.36, WINDOW.md 0.36 section 4a).</summary>
Friend NotInheritable Class LinkScreenState

    Friend Sub New(choice As LinkScreenChoice, stepValue As LinkScreenStep, hasSas As Boolean,
                   Optional joinOnly As Boolean = False,
                   Optional pasteCodeOpen As Boolean = False,
                   Optional isDirectConfirm As Boolean = False)
        Me.JoinOnly = joinOnly
        If joinOnly Then
            Me.Choice = LinkScreenChoice.JoinMine
            Me.CurrentStep = If(stepValue = LinkScreenStep.ChooseRole, LinkScreenStep.OpenOtherDevice, stepValue)
        Else
            Me.Choice = choice
            Me.CurrentStep = stepValue
        End If
        Me.HasSas = hasSas
        Me.IsDirectConfirm = isDirectConfirm
        Me.PasteCodeOpen = pasteCodeOpen AndAlso Me.CurrentStep = LinkScreenStep.ExchangeLink AndAlso Me.Choice = LinkScreenChoice.JoinMine
    End Sub

    Friend ReadOnly Property Choice As LinkScreenChoice
    Friend ReadOnly Property CurrentStep As LinkScreenStep
    Friend ReadOnly Property HasSas As Boolean
    Friend ReadOnly Property JoinOnly As Boolean
    Friend ReadOnly Property PasteCodeOpen As Boolean
    Friend ReadOnly Property IsDirectConfirm As Boolean

    Friend ReadOnly Property StepNumber As Integer
        Get
            Return CInt(CurrentStep)
        End Get
    End Property

    Friend ReadOnly Property ShowOptInNote As Boolean
        Get
            Return Choice <> LinkScreenChoice.None
        End Get
    End Property

    Friend ReadOnly Property ShowLinkCodeField As Boolean
        Get
            Return Choice = LinkScreenChoice.JoinMine AndAlso CurrentStep = LinkScreenStep.ExchangeLink AndAlso PasteCodeOpen
        End Get
    End Property

    Friend ReadOnly Property CanConfirm As Boolean
        Get
            Return (Choice = LinkScreenChoice.JoinMine AndAlso (CurrentStep = LinkScreenStep.ExchangeLink OrElse CurrentStep = LinkScreenStep.ConfirmLink)) OrElse
                   (CurrentStep = LinkScreenStep.VerifyCode AndAlso HasSas)
        End Get
    End Property

    Friend ReadOnly Property CanGoBack As Boolean
        Get
            If IsDirectConfirm Then Return False
            If JoinOnly Then
                Return CurrentStep <> LinkScreenStep.ChooseRole AndAlso CurrentStep <> LinkScreenStep.OpenOtherDevice
            End If
            Return CurrentStep <> LinkScreenStep.ChooseRole
        End Get
    End Property

    Friend ReadOnly Property CanGoNext As Boolean
        Get
            Return (Not IsDirectConfirm) AndAlso
                   (CurrentStep = LinkScreenStep.OpenOtherDevice OrElse (CurrentStep = LinkScreenStep.ExchangeLink AndAlso HasSas))
        End Get
    End Property

    Friend Shared Function DirectConfirm(Optional joinOnly As Boolean = False) As LinkScreenState
        Return New LinkScreenState(LinkScreenChoice.JoinMine, LinkScreenStep.ConfirmLink, False, joinOnly, pasteCodeOpen:=False, isDirectConfirm:=True)
    End Function

    Friend Shared Function Initial(initialLinkText As String, hasSas As Boolean, Optional joinOnly As Boolean = False) As LinkScreenState
        If hasSas Then
            Return New LinkScreenState(LinkScreenChoice.JoinMine, LinkScreenStep.VerifyCode, True, joinOnly)
        End If
        If Not String.IsNullOrWhiteSpace(initialLinkText) Then
            Return DirectConfirm(joinOnly)
        End If
        If joinOnly Then
            Return New LinkScreenState(LinkScreenChoice.JoinMine, LinkScreenStep.OpenOtherDevice, False, True)
        End If
        Return New LinkScreenState(LinkScreenChoice.None, LinkScreenStep.ChooseRole, False, False)
    End Function

    Friend Function OpenPasteCode() As LinkScreenState
        If Choice = LinkScreenChoice.JoinMine AndAlso CurrentStep = LinkScreenStep.ExchangeLink Then
            Return New LinkScreenState(Choice, CurrentStep, HasSas, JoinOnly, pasteCodeOpen:=True, isDirectConfirm:=False)
        End If
        Return Me
    End Function

    Friend Function ConfirmPickedLink() As LinkScreenState
        Return New LinkScreenState(LinkScreenChoice.JoinMine, LinkScreenStep.ConfirmLink, HasSas, JoinOnly, pasteCodeOpen:=False, isDirectConfirm:=False)
    End Function

    Friend Function SelectChoice(selected As LinkScreenChoice) As LinkScreenState
        If JoinOnly Then
            Return New LinkScreenState(LinkScreenChoice.JoinMine, LinkScreenStep.OpenOtherDevice, HasSas, True)
        End If
        If selected = LinkScreenChoice.None Then
            Return New LinkScreenState(LinkScreenChoice.None, LinkScreenStep.ChooseRole, HasSas, False)
        End If
        Return New LinkScreenState(selected, LinkScreenStep.OpenOtherDevice, HasSas, False)
    End Function

    Friend Function NextStep() As LinkScreenState
        If CurrentStep = LinkScreenStep.OpenOtherDevice Then
            Return New LinkScreenState(Choice, LinkScreenStep.ExchangeLink, HasSas, JoinOnly)
        End If
        If CurrentStep = LinkScreenStep.ExchangeLink AndAlso HasSas Then
            Return New LinkScreenState(Choice, LinkScreenStep.VerifyCode, True, JoinOnly)
        End If
        Return Me
    End Function

    Friend Function PreviousStep() As LinkScreenState
        If IsDirectConfirm Then Return Me
        Select Case CurrentStep
            Case LinkScreenStep.ConfirmLink
                Return New LinkScreenState(Choice, LinkScreenStep.ExchangeLink, HasSas, JoinOnly)
            Case LinkScreenStep.VerifyCode
                Return New LinkScreenState(Choice, LinkScreenStep.ExchangeLink, HasSas, JoinOnly)
            Case LinkScreenStep.ExchangeLink
                Return New LinkScreenState(Choice, LinkScreenStep.OpenOtherDevice, HasSas, JoinOnly)
            Case LinkScreenStep.OpenOtherDevice
                If JoinOnly Then Return Me
                Return New LinkScreenState(LinkScreenChoice.None, LinkScreenStep.ChooseRole, HasSas, False)
            Case Else
                Return Me
        End Select
    End Function

    Friend Shared Function NumberedStepText(stepNumber As Integer, body As String) As String
        Return stepNumber.ToString(CultureInfo.InvariantCulture) & ". " & If(body, String.Empty)
    End Function

End Class
