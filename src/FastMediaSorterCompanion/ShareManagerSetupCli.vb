Option Strict On
Option Explicit On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion.AppCommands
Imports Sza.AppCommandsKit

''' <summary>
''' The setup verbs of the Share Manager's command line (ticket FMSWIN-0747, canon:CANONR-0402, the proposal "setup by local
''' command" over APP-COMMANDS rule 13 and REMOTE-CONTROL rules 8 to 10): the two switches and the grants a person sets in the
''' program's windows, set by that person's own command on this computer.
'''
''' What keeps the protection the two rules are there for:
'''   - no verb here is <c>remote</c>, and <c>device exec</c> refuses them (<see cref="DeviceVerbModel.StartsOwnSetup"/>, and the
'''     mark its shell carries), so no controller widens its own rights;
'''   - every widening call needs <c>--yes</c> (exit 10 naming it); <c>off</c> and <c>revoke</c> only narrow and need none;
'''   - one class or one verb per call, by its name: there is no "all"; <c>--verb</c> with a <c>confirm: device</c> verb refuses <c>--consent always</c>;
'''   - the person sees on the screen what changed and where it is turned off, and the change is in the program's log and in the
'''     person's own list of commands (section T5 of External control) with the caller's process id.
'''
''' A saved grant applies to the next remote request (the grants file is read per request). It does not lift the refusal of an
''' elevated program (FMSWIN-1321): <c>setup grant</c> and <c>setup status</c> report <c>elevated</c> and say so in words.
'''
''' The stores and their one writer each are the windows' own: <see cref="AppCommandsSetting"/>,
''' <see cref="ExchangeRegistryCommandSwitch.SetByPerson"/>, <see cref="TicketReceiveSettings.Apply"/> and the agent's
''' <c>UpdateCommandSettings</c>.
''' </summary>
Friend Module ShareManagerSetupCli

    Friend Const AllowVerb As String = "setup allow-commands"
    Friend Const ListenVerb As String = "setup listen"
    Friend Const GrantVerb As String = "setup grant"
    Friend Const RevokeVerb As String = "setup revoke"
    Friend Const TicketReceiveVerb As String = "setup ticket-receive"
    Friend Const StatusVerb As String = "setup status"

    ''' <summary>How long <c>setup grant</c> waits for the list of devices right after a start or a sign-in.</summary>
    Private Const DirectoryWaitMs As Integer = 10000
    Private Const DirectoryPollMs As Integer = 250

    Friend Function IsSetupVerb(name As String) As Boolean
        Return Array.IndexOf({AllowVerb, ListenVerb, GrantVerb, RevokeVerb, TicketReceiveVerb, StatusVerb,
                              ShareManagerSetupSwitchesCli.ServerFeaturesVerb, ShareManagerSetupSwitchesCli.LanOnlyVerb,
                              ShareManagerSetupSwitchesCli.LanViewersVerb}, name) >= 0
    End Function

    ''' <summary>What both sides check before anything is started or sent. <paramref name="fromRemoteShell"/>: the caller is a shell
    ''' that <c>device exec</c> opened for another device; the verb does not exist there.</summary>
    Friend Function ValidateArguments(parsed As AppParsedCommand, ByRef refusal As AppCommandRefusal, Optional fromRemoteShell As Boolean = False,
                                      Optional workingDir As String = Nothing) As Boolean
        refusal = Nothing
        If parsed Is Nothing OrElse parsed.Command Is Nothing OrElse Not IsSetupVerb(parsed.Command.Name) Then Return True
        If fromRemoteShell Then
            refusal = AppCommandRefusal.ForHost(AppCommandReason.UnknownVerb, AppCommandsProtocol.DetailUnknownVerb, parsed.Command.Name, Nothing, AppExitCode.Usage)
            Return False
        End If
        Select Case parsed.Command.Name
            Case AllowVerb, ListenVerb, ShareManagerSetupSwitchesCli.ServerFeaturesVerb
                If TurnsOn(parsed) AndAlso Not parsed.Flag("yes") Then refusal = MissingYes()
            Case ShareManagerSetupSwitchesCli.LanOnlyVerb
                ' "Off" opens the way from the internet, so this one asks for --yes the other way round.
                If Not TurnsOn(parsed) AndAlso Not parsed.Flag("yes") Then refusal = MissingYes()
            Case ShareManagerSetupSwitchesCli.LanViewersVerb
                Dim rawPort As String = parsed.Value("port")
                Dim port As Integer
                If TurnsOn(parsed) AndAlso Not parsed.Flag("yes") Then
                    refusal = MissingYes()
                ElseIf rawPort IsNot Nothing AndAlso (Not TurnsOn(parsed) OrElse Not ShareManagerSetupSwitchesCli.TryReadPort(rawPort, port)) Then
                    refusal = BadPort()
                End If
            Case GrantVerb
                If Not parsed.Flag("yes") Then
                    refusal = MissingYes()
                Else
                    Dim verbName As String = parsed.Value("verb")
                    If Not String.IsNullOrEmpty(verbName) AndAlso
                       String.Equals(parsed.Value("consent"), ShareManagerCommandTable.ConsentAlways, StringComparison.Ordinal) Then
                        Dim verbMeta As RemoteControlVerbInfo = ShareManagerRemoteTable.Catalogue.TryGet(verbName)
                        If verbMeta IsNot Nothing AndAlso verbMeta.Confirm = RemoteControlConfirm.Device Then
                            refusal = BadConsent()
                        End If
                    End If
                End If
            Case TicketReceiveVerb
                Dim rawFolder As String = parsed.Value("folder")
                If TurnsOn(parsed) Then
                    If Not parsed.Flag("yes") Then
                        refusal = MissingYes()
                    ElseIf rawFolder IsNot Nothing AndAlso LaunchArguments.ResolveFolder(rawFolder, workingDir).Length = 0 Then
                        refusal = BadFolder()
                    End If
                ElseIf rawFolder IsNot Nothing Then
                    refusal = BadFolder()
                End If
        End Select
        Return refusal Is Nothing
    End Function

    Friend Async Function RunAsync(parsed As AppParsedCommand, requestId As String, agent As ExchangeDeviceAgent,
                                   commandSwitch As ExchangeRegistryCommandSwitch,
                                   Optional ticketSettings As TicketReceiveSettings = Nothing,
                                   Optional workingDir As String = Nothing,
                                   Optional switchPorts As SetupSwitchPorts = Nothing,
                                   Optional elevated As Boolean = False) As Task(Of AppCommandResponse)
        Dim refusal As AppCommandRefusal = Nothing
        If Not ValidateArguments(parsed, refusal, False, workingDir) Then
            Return AppCommandsProtocol.ReasonResponse(requestId, refusal.Reason, ShareManagerCommandText.ForRefusal(refusal))
        End If
        Dim tickets As TicketReceiveSettings = If(ticketSettings, ExchangeTicketReceive.Settings)
        Select Case parsed.Command.Name
            Case AllowVerb
                Return AllowCommands(parsed, requestId, AddressOf AppCommandsSetting.IsAllowed, AddressOf AppCommandsSetting.SetAllowed)
            Case ListenVerb
                Return Listen(parsed, requestId, commandSwitch)
            Case GrantVerb
                Return Await GrantAsync(parsed, requestId, agent, elevated:=elevated)
            Case RevokeVerb
                Return Revoke(parsed, requestId, agent)
            Case TicketReceiveVerb
                Return TicketReceive(parsed, requestId, tickets, agent, workingDir)
            Case ShareManagerSetupSwitchesCli.ServerFeaturesVerb
                Return Await ShareManagerSetupSwitchesCli.ServerFeaturesAsync(TurnsOn(parsed), requestId, If(switchPorts, SetupSwitchPorts.Live()))
            Case ShareManagerSetupSwitchesCli.LanOnlyVerb
                Return Await ShareManagerSetupSwitchesCli.LanOnlyAsync(TurnsOn(parsed), requestId, If(switchPorts, SetupSwitchPorts.Live()))
            Case ShareManagerSetupSwitchesCli.LanViewersVerb
                Dim port As Integer
                Dim wantedPort As Integer? = If(ShareManagerSetupSwitchesCli.TryReadPort(parsed.Value("port"), port), port, CType(Nothing, Integer?))
                Return ShareManagerSetupSwitchesCli.LanViewers(TurnsOn(parsed), wantedPort, requestId, If(switchPorts, SetupSwitchPorts.Live()))
            Case Else
                Dim answer As AppCommandResponse = Status(requestId, agent, AppCommandsSetting.IsAllowed(), commandSwitch.IsOn, ticketSettings:=tickets,
                                                       elevated:=elevated)
                ShareManagerSetupSwitchesCli.AddState(answer.Data, If(switchPorts, SetupSwitchPorts.Live()))
                Return answer
        End Select
    End Function

    ''' <summary><c>setup allow-commands</c>: the setting of APP-COMMANDS rule 13, one value for both programs.</summary>
    Friend Function AllowCommands(parsed As AppParsedCommand, requestId As String, read As Func(Of Boolean), write As Action(Of Boolean)) As AppCommandResponse
        Dim wanted As Boolean = TurnsOn(parsed)
        Dim changed As Boolean = read.Invoke() <> wanted
        If changed Then
            write.Invoke(wanted)
            If read.Invoke() <> wanted Then Return NotSaved(requestId)
            SettingsChangedNotice.Raise()
        End If
        ' The setting's row stands in the viewer's window while a viewer is installed, else in the manager's own.
        Dim page As String = If(ViewerLauncher.ExePath().Length > 0, Localization.T("Общие"), Localization.T("Запуск и оформление"))
        Return Switched(requestId, "allowCommands", wanted, changed, AppCommandsText.SettingLabel(), page)
    End Function

    ''' <summary><c>setup listen</c>: the Share Manager's switch of REMOTE-CONTROL rule 8. The agent and the External control page
    ''' follow the switch's own news.</summary>
    Friend Function Listen(parsed As AppParsedCommand, requestId As String, commandSwitch As ExchangeRegistryCommandSwitch) As AppCommandResponse
        Dim wanted As Boolean = TurnsOn(parsed)
        Dim changed As Boolean = commandSwitch.IsOn <> wanted
        If changed Then
            If Not commandSwitch.SetByPerson(wanted) Then Return NotSaved(requestId)
            SettingsChangedNotice.Raise()
        End If
        Return Switched(requestId, "listening", wanted, changed, ExternalControlWords.Text(ExternalControlKeys.Switch),
                        ExternalControlWords.Text(ExternalControlKeys.Name))
    End Function

    ''' <summary><c>setup grant</c>: one class or one remote verb of REMOTE-CONTROL rule 8/9 with its consent of rule 10,
    ''' for a device listed on the exchange server or Google Drive with a trusted key - the devices the window offers, and no other.</summary>
    Friend Async Function GrantAsync(parsed As AppParsedCommand, requestId As String, agent As ExchangeDeviceAgent,
                                     Optional devicesNow As Func(Of IReadOnlyList(Of RemoteControlCandidate)) = Nothing,
                                     Optional hasDriveSignIn As Func(Of Boolean) = Nothing,
                                     Optional elevated As Boolean = False) As Task(Of AppCommandResponse)
        Dim filter As RemoteControlTransportKind? = ParseTransportFilter(parsed)
        If agent Is Nothing Then
            If filter.HasValue AndAlso filter.Value = RemoteControlTransportKind.Drive Then Return NoDrive(requestId)
            If filter.HasValue AndAlso filter.Value = RemoteControlTransportKind.Server Then Return NoAccount(requestId)
            Return NoChannel(requestId)
        End If
        If devicesNow Is Nothing Then
            Dim serverConfigured As Boolean = agent.GetStatus().Configured
            Dim driveConfigured As Boolean = If(hasDriveSignIn IsNot Nothing, hasDriveSignIn.Invoke(), DriveChannelHosts.IsSignedInNow())
            If filter.HasValue Then
                If filter.Value = RemoteControlTransportKind.Server AndAlso Not serverConfigured Then Return NoAccount(requestId)
                If filter.Value = RemoteControlTransportKind.Drive AndAlso Not driveConfigured Then Return NoDrive(requestId)
            ElseIf Not serverConfigured AndAlso Not driveConfigured Then
                Return NoChannel(requestId)
            End If
            devicesNow = Function() AllCandidates(agent, filter)
        End If
        Dim deviceId As String = parsed.Values(0).Trim()
        Dim matches As IReadOnlyList(Of RemoteControlCandidate) = Await FindMatchingDevicesAsync(deviceId, devicesNow, filter)
        If matches.Count = 0 Then
            Dim missingText As String = If(filter.HasValue AndAlso filter.Value = RemoteControlTransportKind.Server,
                Localization.TF("Устройство «{0}» не найдено в учётной записи обмена.", Localization.LtrValue(deviceId)),
                Localization.TF("Устройство «{0}» не найдено в списке устройств обмена или Google Drive.", Localization.LtrValue(deviceId)))
            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, missingText)
        End If
        Dim verbs As IReadOnlyList(Of RemoteControlVerbInfo) = ShareManagerRemoteTable.Catalogue.Verbs()
        Dim verbName As String = parsed.Value("verb")
        Dim verbMeta As RemoteControlVerbInfo = If(Not String.IsNullOrEmpty(verbName), ShareManagerRemoteTable.Catalogue.TryGet(verbName), Nothing)
        Dim risk As RemoteControlRisk
        If verbMeta IsNot Nothing Then
            risk = verbMeta.Risk
        Else
            RemoteControlRisks.TryParse(parsed.Value("class"), risk)
        End If
        Dim choice As ExternalControlChoice = If(parsed.Value("consent") = ShareManagerCommandTable.ConsentAlways, ExternalControlChoice.Always, ExternalControlChoice.Ask)
        Dim wantedLevel As RemoteControlGrantLevel = LevelFromChoice(choice)

        Dim snapshot As RemoteControlSettings = agent.CommandSnapshot()
        Dim changed As Boolean = False
        For Each device As RemoteControlCandidate In matches
            Dim entryId As String = EntryIdFor(device.Transport)
            Dim held As RemoteControlGrant = ExternalControlModel.GrantOf(snapshot, entryId, device.DeviceId, device.KeyId)
            Dim beforeGrant As RemoteControlGrant = If(held IsNot Nothing, held.Migrate(verbs), RemoteControlGrant.EmptyController(device.DeviceId, device.KeyId, device.DeviceName, verbs))
            Dim afterGrant As RemoteControlGrant = ApplyTargetGrant(beforeGrant, risk, verbMeta, wantedLevel, verbs)
            If Not SameEffectiveVerbs(beforeGrant, afterGrant, verbs) Then
                changed = True
                Exit For
            End If
        Next
        If changed Then
            Dim updated As Boolean = agent.UpdateCommandSettings(
                Function(settings)
                    Dim nextSettings As RemoteControlSettings = settings
                    For Each device As RemoteControlCandidate In matches
                        Dim entryId As String = EntryIdFor(device.Transport)
                        nextSettings = GrantedTarget(nextSettings, entryId, device, risk, verbMeta, wantedLevel, verbs)
                    Next
                    Return nextSettings
                End Function)
            If Not updated Then Return NotSaved(requestId)
            SettingsChangedNotice.Raise()
        End If
        Dim primary As RemoteControlCandidate = matches(0)
        Dim transportValue As String = String.Join(",", matches.Select(Function(d) TransportToken(d.Transport)).Distinct(StringComparer.Ordinal))
        Dim data As AppJsonValue = AppJsonValue.NewObject()
        data.Add("deviceId", AppJsonValue.Text(primary.DeviceId))
        If verbMeta IsNot Nothing Then
            data.Add("verb", AppJsonValue.Text(verbMeta.Name))
        Else
            data.Add("class", AppJsonValue.Text(RemoteControlRisks.Token(risk)))
        End If
        data.Add("consent", AppJsonValue.Text(parsed.Value("consent")))
        data.Add("transport", AppJsonValue.Text(transportValue))
        data.Add("changed", AppJsonValue.Flag(changed))
        data.Add("elevated", AppJsonValue.Flag(elevated))
        Dim subjectLabel As String = If(verbMeta IsNot Nothing, Localization.LtrValue(verbMeta.Name), ExternalControlWords.ClassName(risk))
        Dim message As String = If(changed,
            Localization.TF("Командой разрешено устройству «{0}»: {1} - {2}. Изменить можно в настройках, страница «{3}».",
                            NameOf_(primary.DeviceName, primary.DeviceId), subjectLabel, ExternalControlWords.ChoiceText(choice),
                            ExternalControlWords.Text(ExternalControlKeys.Name)),
            Localization.T("Команда выполнена."))
        If elevated AndAlso RefusedWhenElevated(risk, verbMeta, verbs) Then message &= " " & ElevationWarning()
        Return AppCommandsProtocol.DoneResponse(requestId, message, data)
    End Function

    ''' <summary>FMSWIN-1321: a program that runs with administrator rights saves a grant and still refuses every host verb and
    ''' <c>device exec</c> from another device (REMOTE-CONTROL rule 27). The answers and the window say it in these words.</summary>
    Friend Function ElevationWarning() As String
        Return ExternalControlWords.ElevationWarning()
    End Function

    ''' <summary>Whether the granted verb, or any verb of the granted class, is one an elevated program refuses.</summary>
    Private Function RefusedWhenElevated(risk As RemoteControlRisk, verbMeta As RemoteControlVerbInfo,
                                         verbs As IReadOnlyList(Of RemoteControlVerbInfo)) As Boolean
        If verbMeta IsNot Nothing Then Return RemoteCommandAnswers.IsBlockedWhenElevated(verbMeta.Name)
        Return verbs.Any(Function(v) v.Risk = risk AndAlso RemoteCommandAnswers.IsBlockedWhenElevated(v.Name))
    End Function

    ''' <summary>The settings after granting one class to an ungranted or existing controller without auto-granting <c>safe</c>.</summary>
    Friend Function Granted(settings As RemoteControlSettings, device As RemoteControlCandidate, risk As RemoteControlRisk,
                            choice As ExternalControlChoice) As RemoteControlSettings
        Return Granted(settings, EntryIdFor(device.Transport), device, risk, choice)
    End Function

    ''' <summary>The settings after granting one class in the specified carrier scope without widening other classes.</summary>
    Friend Function Granted(settings As RemoteControlSettings, entryId As String, device As RemoteControlCandidate, risk As RemoteControlRisk,
                            choice As ExternalControlChoice) As RemoteControlSettings
        Return GrantedTarget(settings, entryId, device, risk, Nothing, LevelFromChoice(choice), ShareManagerRemoteTable.Catalogue.Verbs())
    End Function

    Private Function LevelFromChoice(choice As ExternalControlChoice) As RemoteControlGrantLevel
        Select Case choice
            Case ExternalControlChoice.Always : Return RemoteControlGrantLevel.Always
            Case ExternalControlChoice.Ask : Return RemoteControlGrantLevel.Ask
            Case Else : Return RemoteControlGrantLevel.NoAccess
        End Select
    End Function

    Private Function ApplyTargetGrant(current As RemoteControlGrant, risk As RemoteControlRisk, verbMeta As RemoteControlVerbInfo,
                                    level As RemoteControlGrantLevel, verbs As IReadOnlyList(Of RemoteControlVerbInfo)) As RemoteControlGrant
        If verbMeta IsNot Nothing Then Return current.WithVerb(verbMeta, level, verbs)
        Return current.WithClassLevel(risk, level, verbs)
    End Function

    Private Function GrantedTarget(settings As RemoteControlSettings, entryId As String, device As RemoteControlCandidate,
                                   risk As RemoteControlRisk, verbMeta As RemoteControlVerbInfo, level As RemoteControlGrantLevel,
                                   verbs As IReadOnlyList(Of RemoteControlVerbInfo)) As RemoteControlSettings
        Dim held As RemoteControlGrant = ExternalControlModel.GrantOf(settings, entryId, device.DeviceId, device.KeyId)
        Dim baseGrant As RemoteControlGrant = If(held IsNot Nothing, held.Migrate(verbs), RemoteControlGrant.EmptyController(device.DeviceId, device.KeyId, device.DeviceName, verbs))
        Return settings.WithControllerOrDrop(entryId, ApplyTargetGrant(baseGrant, risk, verbMeta, level, verbs))
    End Function

    Private Function SameEffectiveVerbs(left As RemoteControlGrant, right As RemoteControlGrant,
                                        verbs As IReadOnlyList(Of RemoteControlVerbInfo)) As Boolean
        For Each v As RemoteControlVerbInfo In verbs
            If left.LevelFor(v, verbs) <> right.LevelFor(v, verbs) Then Return False
        Next
        Return True
    End Function

    ''' <summary><c>setup revoke</c>: the device loses every class at once (rule 9) on the chosen carrier (or both when omitted). A device that held nothing is done, unchanged.</summary>
    Friend Function Revoke(parsed As AppParsedCommand, requestId As String, agent As ExchangeDeviceAgent) As AppCommandResponse
        Dim deviceId As String = parsed.Values(0).Trim()
        Dim filter As RemoteControlTransportKind? = ParseTransportFilter(parsed)
        Dim entries As String() = TargetEntryIds(filter)
        Dim heldName As String = Nothing
        Dim anyHeld As Boolean = False
        If agent IsNot Nothing Then
            Dim snapshot As RemoteControlSettings = agent.CommandSnapshot()
            For Each entryId As String In entries
                Dim held As RemoteControlGrant = snapshot.Controller(entryId, deviceId)
                If held IsNot Nothing Then
                    anyHeld = True
                    If String.IsNullOrEmpty(heldName) Then heldName = held.DeviceName
                End If
            Next
            If anyHeld Then
                Dim updated As Boolean = agent.UpdateCommandSettings(
                    Function(settings)
                        Dim nextSettings As RemoteControlSettings = settings
                        For Each entryId As String In entries
                            nextSettings = ExternalControlModel.Untick(nextSettings, entryId, deviceId)
                        Next
                        Return nextSettings
                    End Function)
                If Not updated Then Return NotSaved(requestId)
                SettingsChangedNotice.Raise()
            End If
        End If
        Dim data As AppJsonValue = AppJsonValue.NewObject()
        data.Add("deviceId", AppJsonValue.Text(deviceId))
        data.Add("changed", AppJsonValue.Flag(anyHeld))
        Return AppCommandsProtocol.DoneResponse(requestId, If(anyHeld,
            Localization.TF("Командой отозваны все разрешения устройства «{0}».", NameOf_(heldName, deviceId)),
            Localization.T("Команда выполнена.")), data)
    End Function

    ''' <summary><c>setup ticket-receive</c> (ticket FMSWIN-0754): turns receiving sealed tickets from the person's phone on
    ''' with an existing inbox folder or off again (keeping the stored folder). The agent listens to <see cref="TicketReceiveSettings.Changed"/>
    ''' and declares or withdraws the <c>ticket-inbox</c> role on its existing refresh path.</summary>
    Friend Function TicketReceive(parsed As AppParsedCommand, requestId As String, settings As TicketReceiveSettings,
                                  agent As ExchangeDeviceAgent, Optional workingDir As String = Nothing) As AppCommandResponse
        Dim refusal As AppCommandRefusal = Nothing
        If Not ValidateArguments(parsed, refusal, False, workingDir) Then
            Return AppCommandsProtocol.ReasonResponse(requestId, refusal.Reason, ShareManagerCommandText.ForRefusal(refusal))
        End If
        Dim wanted As Boolean = TurnsOn(parsed)
        Dim resolvedFolder As String = Nothing
        If wanted Then
            Dim rawFolder As String = parsed.Value("folder")
            If rawFolder IsNot Nothing Then
                resolvedFolder = LaunchArguments.ResolveFolder(rawFolder, workingDir)
                If resolvedFolder.Length = 0 Then
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument, ShareManagerCommandText.ForRefusal(BadFolder()))
                End If
                If Not settings.FolderExists(resolvedFolder) Then
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing,
                                                     Localization.T("Папка не найдена или не отвечает. Выберите другую."))
                End If
            Else
                Dim currentFolder As String = settings.InboxFolder()
                If currentFolder.Length = 0 Then
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.BadArgument, ShareManagerCommandText.ForRefusal(MissingFolder()))
                End If
                If Not settings.FolderExists(currentFolder) Then
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing,
                                                     Localization.T("Папка не найдена или не отвечает. Выберите другую."))
                End If
            End If
        End If
        Dim changed As Boolean = False
        If Not settings.Apply(wanted, resolvedFolder, changed) OrElse settings.IsEnabled() <> wanted OrElse
           (resolvedFolder IsNot Nothing AndAlso Not String.Equals(settings.InboxFolder(), resolvedFolder, StringComparison.Ordinal)) Then
            Return NotSaved(requestId)
        End If
        If changed Then SettingsChangedNotice.Raise()
        Dim data As AppJsonValue = TicketReceiveState(settings, agent)
        data.Add("changed", AppJsonValue.Flag(changed))
        Dim message As String = Localization.T("Команда выполнена.")
        If changed Then
            Dim label As String = Localization.T("Принимать тикеты с телефона")
            message = If(wanted, Localization.TF("Включено командой: «{0}». Выключить можно в настройках, страница «{1}».",
                                                 label, Localization.T("Буфер обмена")),
                                 Localization.TF("Выключено командой: «{0}».", label))
        End If
        Return AppCommandsProtocol.DoneResponse(requestId, message, data)
    End Function

    ''' <summary><c>setup status</c>: both switches, ticket receiving state and the devices that may be granted, or hold a grant.
    ''' A read: with no agent the list is empty and none is created. Publishes ids, names, grants and ticket receiver booleans,
    ''' never a key, a login, a server or a folder path.</summary>
    Friend Function Status(requestId As String, agent As ExchangeDeviceAgent, allowCommands As Boolean, listening As Boolean,
                           Optional devices As IReadOnlyList(Of RemoteControlCandidate) = Nothing,
                           Optional ticketSettings As TicketReceiveSettings = Nothing,
                           Optional elevated As Boolean = False) As AppCommandResponse
        Dim rows As AppJsonValue = AppJsonValue.NewArray()
        If agent IsNot Nothing Then
            Dim settings As RemoteControlSettings = agent.CommandSnapshot()
            Dim listed As New HashSet(Of String)(StringComparer.Ordinal)
            For Each device As RemoteControlCandidate In If(devices, AllCandidates(agent, Nothing))
                Dim entryId As String = EntryIdFor(device.Transport)
                listed.Add(entryId & "|" & device.DeviceId)
                rows.Add(DeviceRow(device.DeviceId, device.DeviceName, device.Program, device.IsOnline, TransportToken(device.Transport),
                                   ExternalControlModel.GrantOf(settings, entryId, device.DeviceId, device.KeyId)))
            Next
            For Each pair As KeyValuePair(Of String, String) In {
                New KeyValuePair(Of String, String)(ExchangeDeviceAgent.CommandEntryId, ShareManagerCommandTable.TransportServer),
                New KeyValuePair(Of String, String)(ExchangeDeviceAgent.DriveCommandEntryId, ShareManagerCommandTable.TransportDrive)
            }
                For Each grant As RemoteControlGrant In settings.Controllers(pair.Key)
                    If Not listed.Contains(pair.Key & "|" & grant.DeviceId) Then
                        rows.Add(DeviceRow(grant.DeviceId, grant.DeviceName, "", False, pair.Value, grant))
                    End If
                Next
            Next
        End If
        Dim data As AppJsonValue = AppJsonValue.NewObject()
        data.Add("allowCommands", AppJsonValue.Flag(allowCommands))
        data.Add("listening", AppJsonValue.Flag(listening))
        data.Add("ticketReceive", TicketReceiveState(ticketSettings, agent))
        data.Add("devices", rows)
        data.Add("elevated", AppJsonValue.Flag(elevated))
        Dim message As String = Localization.T("Команда выполнена.")
        If elevated Then message &= " " & ElevationWarning()
        Return AppCommandsProtocol.DoneResponse(requestId, message, data)
    End Function

    Private Function TicketReceiveState(settings As TicketReceiveSettings, agent As ExchangeDeviceAgent) As AppJsonValue
        Dim state As AppJsonValue = AppJsonValue.NewObject()
        state.Add("enabled", AppJsonValue.Flag(If(settings IsNot Nothing, settings.IsEnabled(), False)))
        state.Add("folderExists", AppJsonValue.Flag(If(settings IsNot Nothing, settings.InboxFolderExists(), False)))
        state.Add("roleDeclared", AppJsonValue.Flag(agent IsNot Nothing AndAlso agent.IsTicketRoleDeclared()))
        Return state
    End Function

    Private Function DeviceRow(deviceId As String, name As String, product As String, online As Boolean, transport As String, grant As RemoteControlGrant) As AppJsonValue
        Dim catVerbs As IReadOnlyList(Of RemoteControlVerbInfo) = ShareManagerRemoteTable.Catalogue.Verbs()
        Dim effective As RemoteControlGrant = If(grant IsNot Nothing, grant.Migrate(catVerbs), Nothing)
        Dim classes As AppJsonValue = AppJsonValue.NewObject()
        If effective IsNot Nothing Then
            For Each risk As RemoteControlRisk In RemoteControlRisks.All
                Dim summary As String = effective.ClassSummary(risk, catVerbs)
                If String.Equals(summary, ShareManagerCommandTable.LevelNoAccess, StringComparison.Ordinal) Then Continue For
                classes.Add(RemoteControlRisks.Token(risk), AppJsonValue.Text(summary))
            Next
        End If
        Dim verbs As AppJsonValue = AppJsonValue.NewObject()
        For Each info As RemoteControlVerbInfo In catVerbs
            Dim level As RemoteControlGrantLevel = If(effective IsNot Nothing, effective.LevelFor(info, catVerbs), RemoteControlGrantLevel.NoAccess)
            verbs.Add(info.Name, AppJsonValue.Text(RemoteControlGrantLevels.Token(level)))
        Next
        Dim row As AppJsonValue = AppJsonValue.NewObject()
        row.Add("deviceId", AppJsonValue.Text(deviceId))
        row.Add("name", If(name Is Nothing, AppJsonValue.Null, AppJsonValue.Text(name)))
        row.Add("product", AppJsonValue.Text(If(product, "")))
        row.Add("online", AppJsonValue.Flag(online))
        row.Add("transport", AppJsonValue.Text(transport))
        row.Add("classes", classes)
        row.Add("verbs", verbs)
        Return row
    End Function

    ''' <summary>True when the answer says that something was changed: the person is told and their own log gets a line.</summary>
    Friend Function Changed(response As AppCommandResponse) As Boolean
        Return response IsNot Nothing AndAlso response.ExitCode = AppExitCode.Done AndAlso response.Data IsNot Nothing AndAlso
               AppCommandsProtocol.GetBool(response.Data, "changed", False)
    End Function

    ''' <summary>True when a changed setup verb affects pages of an already open <c>share-main</c> window that do not
    ''' subscribe to a dedicated change event (ticket FMSWIN-1175).</summary>
    Friend Function ShouldRefreshShell(verbName As String, response As AppCommandResponse) As Boolean
        If Not Changed(response) Then Return False
        Select Case verbName
            Case ShareManagerSetupSwitchesCli.ServerFeaturesVerb,
                 ShareManagerSetupSwitchesCli.LanOnlyVerb,
                 ShareManagerSetupSwitchesCli.LanViewersVerb,
                 AllowVerb
                Return True
            Case Else
                Return False
        End Select
    End Function

    ''' <summary>The line of the person's own log (REMOTE-CONTROL rule 11, shown in T5): this computer and the caller's process in the
    ''' place of a controller. Option names only, as in every other line.</summary>
    Friend Function PersonLogLine(parsed As AppParsedCommand, callerPid As Integer, machineName As String, at As DateTimeOffset) As String
        Dim names As String() = parsed.Options.Keys.ToArray()
        Return RemoteControlLogWriter.Describe(New RemoteControlLogEntry(
            at, machineName, "pid " & callerPid.ToString(CultureInfo.InvariantCulture), True, parsed.Command.Name, If(parsed.Command.Risk, AppCommandRisk.Safe),
            names, 0, names.Length + parsed.Values.Count, AppCommandStatus.Done, Nothing, AppExitCode.Done))
    End Function

    Private Function EntryIdFor(transport As RemoteControlTransportKind) As String
        Return If(transport = RemoteControlTransportKind.Drive, ExchangeDeviceAgent.DriveCommandEntryId, ExchangeDeviceAgent.CommandEntryId)
    End Function

    Private Function TransportToken(transport As RemoteControlTransportKind) As String
        Return If(transport = RemoteControlTransportKind.Drive, ShareManagerCommandTable.TransportDrive, ShareManagerCommandTable.TransportServer)
    End Function

    Private Function ParseTransportFilter(parsed As AppParsedCommand) As RemoteControlTransportKind?
        If parsed Is Nothing Then Return Nothing
        Dim raw As String = parsed.Value("transport")
        If String.IsNullOrWhiteSpace(raw) Then Return Nothing
        If String.Equals(raw.Trim(), ShareManagerCommandTable.TransportDrive, StringComparison.Ordinal) Then Return RemoteControlTransportKind.Drive
        If String.Equals(raw.Trim(), ShareManagerCommandTable.TransportServer, StringComparison.Ordinal) Then Return RemoteControlTransportKind.Server
        Return Nothing
    End Function

    Private Function TargetEntryIds(filter As RemoteControlTransportKind?) As String()
        If filter.HasValue Then Return {EntryIdFor(filter.Value)}
        Return {ExchangeDeviceAgent.CommandEntryId, ExchangeDeviceAgent.DriveCommandEntryId}
    End Function

    Private Function AllCandidates(agent As ExchangeDeviceAgent, filter As RemoteControlTransportKind?) As IReadOnlyList(Of RemoteControlCandidate)
        If agent Is Nothing Then Return Array.Empty(Of RemoteControlCandidate)()
        Dim list As New List(Of RemoteControlCandidate)()
        If Not filter.HasValue OrElse filter.Value = RemoteControlTransportKind.Server Then
            list.AddRange(agent.CommandControllerCandidates())
        End If
        If Not filter.HasValue OrElse filter.Value = RemoteControlTransportKind.Drive Then
            list.AddRange(agent.DriveCommandControllerCandidates())
        End If
        Return list.AsReadOnly()
    End Function

    Private Async Function FindMatchingDevicesAsync(deviceId As String, devicesNow As Func(Of IReadOnlyList(Of RemoteControlCandidate)),
                                                    filter As RemoteControlTransportKind?) As Task(Of IReadOnlyList(Of RemoteControlCandidate))
        Dim waited As Integer = 0
        Do
            Dim devices As IReadOnlyList(Of RemoteControlCandidate) = devicesNow.Invoke()
            Dim matches As New List(Of RemoteControlCandidate)()
            For Each device As RemoteControlCandidate In devices
                If device Is Nothing Then Continue For
                If filter.HasValue AndAlso device.Transport <> filter.Value Then Continue For
                If String.Equals(device.DeviceId, deviceId, StringComparison.Ordinal) Then matches.Add(device)
            Next
            If matches.Count > 0 Then Return matches.AsReadOnly()
            ' An empty list may only mean that the active directory snapshot has not arrived yet.
            If devices.Count > 0 OrElse waited >= DirectoryWaitMs Then Return Array.Empty(Of RemoteControlCandidate)()
            Await Task.Delay(DirectoryPollMs)
            waited += DirectoryPollMs
        Loop
    End Function

    Private Function Switched(requestId As String, member As String, wanted As Boolean, changed As Boolean, label As String, page As String) As AppCommandResponse
        Dim data As AppJsonValue = AppJsonValue.NewObject()
        data.Add(member, AppJsonValue.Flag(wanted))
        data.Add("changed", AppJsonValue.Flag(changed))
        Dim message As String = Localization.T("Команда выполнена.")
        If changed Then
            message = If(wanted, Localization.TF("Включено командой: «{0}». Выключить можно в настройках, страница «{1}».", label, page),
                                 Localization.TF("Выключено командой: «{0}».", label))
        End If
        Return AppCommandsProtocol.DoneResponse(requestId, message, data)
    End Function

    Private Function TurnsOn(parsed As AppParsedCommand) As Boolean
        Return String.Equals(parsed.Values(0), ShareManagerCommandTable.SwitchOn, StringComparison.Ordinal)
    End Function

    Private Function NameOf_(deviceName As String, deviceId As String) As String
        Return Localization.LtrValue(If(String.IsNullOrEmpty(deviceName), deviceId, deviceName))
    End Function

    Private Function MissingYes() As AppCommandRefusal
        Return AppCommandRefusal.ForHost(AppCommandReason.BadArgument, AppCommandsProtocol.DetailMissingArgument, "--yes", Nothing, AppExitCode.Usage)
    End Function

    Private Function MissingFolder() As AppCommandRefusal
        Return AppCommandRefusal.ForHost(AppCommandReason.BadArgument, AppCommandsProtocol.DetailMissingArgument, "--folder", Nothing, AppExitCode.Usage)
    End Function

    Private Function BadFolder() As AppCommandRefusal
        Return AppCommandRefusal.ForHost(AppCommandReason.BadArgument, AppCommandsProtocol.DetailBadValue, "--folder", Nothing, AppExitCode.Usage)
    End Function

    Private Function BadPort() As AppCommandRefusal
        Return AppCommandRefusal.ForHost(AppCommandReason.BadArgument, AppCommandsProtocol.DetailBadValue, "--port", Nothing, AppExitCode.Usage)
    End Function

    Private Function BadConsent() As AppCommandRefusal
        Return AppCommandRefusal.ForHost(AppCommandReason.BadArgument, AppCommandsProtocol.DetailBadValue, "--consent", Nothing, AppExitCode.Usage)
    End Function

    Private Function NoAccount(requestId As String) As AppCommandResponse
        Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, Localization.T("Не подключено к серверу обмена."))
    End Function

    Private Function NoDrive(requestId As String) As AppCommandResponse
        Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, Localization.T("Не выполнен вход в Google Drive."))
    End Function

    Private Function NoChannel(requestId As String) As AppCommandResponse
        Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, Localization.T("Не подключено к серверу обмена или Google Drive."))
    End Function

    Friend Function NotSaved(requestId As String) As AppCommandResponse
        Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error], ExternalControlWords.Text(ExternalControlKeys.SaveFailed))
    End Function

End Module
