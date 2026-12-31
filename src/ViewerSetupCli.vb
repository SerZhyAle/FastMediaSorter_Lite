#If Not NETFRAMEWORK Then
Option Strict On
Option Explicit On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Threading.Tasks
Imports fmsl.AppCommands
Imports Sza.AppCommandsKit

''' <summary>
''' Local-only setup verbs of the viewer's command line (ticket FMSWIN-0876, canon:CANONR-0402,
''' APP-COMMANDS rule 13 and REMOTE-CONTROL rules 8 to 10): <c>setup allow-commands</c>, <c>setup listen</c>,
''' <c>setup grant</c>, <c>setup revoke</c>, and <c>setup status</c>.
'''
''' Kept at <c>src/</c> root alongside <see cref="ExchangeCommandSwitches.Viewer"/>'s settings window callers so the
''' <c>ExchangeCommandDeclarationTests</c> source guard permits <c>.SetByPerson(</c> while keeping all verbs local-only
''' (never <c>remote</c>, refused inside <c>device exec</c> shells via <see cref="DeviceVerbModel.ExecMarkVariable"/>).
'''
''' A saved grant does not lift the refusal of an elevated program (FMSWIN-1379, as FMSWIN-1321 in the Share Manager):
''' <c>setup grant</c> and <c>setup status</c> report <c>elevated</c> and say so in words.
''' </summary>
Friend Module ViewerSetupCli

    Friend Const AllowVerb As String = "setup allow-commands"
    Friend Const ListenVerb As String = "setup listen"
    Friend Const GrantVerb As String = "setup grant"
    Friend Const RevokeVerb As String = "setup revoke"
    Friend Const StatusVerb As String = "setup status"

    Private Const DirectoryWaitMs As Integer = 10000
    Private Const DirectoryPollMs As Integer = 250

    Friend Function IsSetupVerb(name As String) As Boolean
        Return Array.IndexOf({AllowVerb, ListenVerb, GrantVerb, RevokeVerb, StatusVerb}, name) >= 0
    End Function

    ''' <summary>Validates arguments on both client and receiver sides. <paramref name="fromRemoteShell"/> refuses
    ''' calls running inside a shell opened by <c>device exec</c>.</summary>
    Friend Function ValidateArguments(parsed As AppParsedCommand, ByRef refusal As AppCommandRefusal,
                                      Optional fromRemoteShell As Boolean = False,
                                      Optional catalogue As RemoteControlVerbCatalogue = Nothing) As Boolean
        refusal = Nothing
        If parsed Is Nothing OrElse parsed.Command Is Nothing OrElse Not IsSetupVerb(parsed.Command.Name) Then Return True
        If fromRemoteShell Then
            refusal = AppCommandRefusal.ForHost(AppCommandReason.UnknownVerb, AppCommandsProtocol.DetailUnknownVerb, parsed.Command.Name, parsed.Command, AppExitCode.Usage)
            Return False
        End If
        Select Case parsed.Command.Name
            Case AllowVerb, ListenVerb
                If TurnsOn(parsed) AndAlso Not parsed.Flag("yes") Then refusal = MissingYes()
            Case GrantVerb
                If Not parsed.Flag("yes") Then
                    refusal = MissingYes()
                Else
                    Dim verbName As String = parsed.Value("verb")
                    If Not String.IsNullOrEmpty(verbName) AndAlso
                       String.Equals(parsed.Value("consent"), ViewerCommandTable.ConsentAlways, StringComparison.Ordinal) Then
                        Dim cat As RemoteControlVerbCatalogue = If(catalogue, RemoteVerbCatalogue.Build(ViewerCommandTable.Build()))
                        Dim verbMeta As RemoteControlVerbInfo = cat.TryGet(verbName)
                        If verbMeta IsNot Nothing AndAlso verbMeta.Confirm = RemoteControlConfirm.Device Then
                            refusal = BadConsent()
                        End If
                    End If
                End If
        End Select
        Return refusal Is Nothing
    End Function

    Friend Async Function RunAsync(parsed As AppParsedCommand, requestId As String, host As ExchangeCommandHost,
                                   commandSwitch As ExchangeRegistryCommandSwitch,
                                   Optional catalogue As RemoteControlVerbCatalogue = Nothing,
                                   Optional elevated As Boolean = False) As Task(Of AppCommandResponse)
        Dim refusal As AppCommandRefusal = Nothing
        If Not ValidateArguments(parsed, refusal, False, catalogue) Then
            Return AppCommandsProtocol.ReasonResponse(requestId, refusal.Reason, AppCommandsText.ForRefusal(refusal))
        End If
        Select Case parsed.Command.Name
            Case AllowVerb
                Return AllowCommands(parsed, requestId, AddressOf AppCommandsSetting.IsAllowed, AddressOf AppCommandsSetting.SetAllowed)
            Case ListenVerb
                Return Listen(parsed, requestId, commandSwitch)
            Case GrantVerb
                Return Await GrantAsync(parsed, requestId, host, catalogue, elevated:=elevated).ConfigureAwait(False)
            Case RevokeVerb
                Return Revoke(parsed, requestId, host)
            Case Else
                Return Status(requestId, host, AppCommandsSetting.IsAllowed(), commandSwitch.IsOn, catalogue, elevated)
        End Select
    End Function

    ''' <summary><c>setup allow-commands</c>: APP-COMMANDS rule 13 setting, shared with the viewer Settings General page.</summary>
    Friend Function AllowCommands(parsed As AppParsedCommand, requestId As String,
                                  read As Func(Of Boolean), write As Action(Of Boolean)) As AppCommandResponse
        Dim wanted As Boolean = TurnsOn(parsed)
        Dim changed As Boolean = read.Invoke() <> wanted
        If changed Then
            write.Invoke(wanted)
            If read.Invoke() <> wanted Then Return NotSaved(requestId)
        End If
        Return Switched(requestId, "allowCommands", wanted, changed, AppCommandsText.SettingLabel(), Localization.T("Общие"))
    End Function

    ''' <summary><c>setup listen</c>: the viewer's own switch of REMOTE-CONTROL rule 8.</summary>
    Friend Function Listen(parsed As AppParsedCommand, requestId As String,
                           commandSwitch As ExchangeRegistryCommandSwitch) As AppCommandResponse
        Dim wanted As Boolean = TurnsOn(parsed)
        Dim changed As Boolean = commandSwitch.IsOn <> wanted
        If changed Then
            If Not commandSwitch.SetByPerson(wanted) Then Return NotSaved(requestId)
        End If
        Return Switched(requestId, "listening", wanted, changed,
                        ExternalControlWords.Text(ExternalControlKeys.Switch),
                        ExternalControlWords.Text(ExternalControlKeys.Name))
    End Function

    ''' <summary><c>setup grant</c>: grants one class or one verb to a controller device across matching viewer entries.</summary>
    Friend Async Function GrantAsync(parsed As AppParsedCommand, requestId As String, host As ExchangeCommandHost,
                                     Optional catalogue As RemoteControlVerbCatalogue = Nothing,
                                     Optional entriesNow As Func(Of IReadOnlyList(Of ExchangeCommandEntryInfo)) = Nothing,
                                     Optional controllersNow As Func(Of String, IReadOnlyList(Of ExchangeCommandController)) = Nothing,
                                     Optional elevated As Boolean = False) As Task(Of AppCommandResponse)
        Dim readEntries As Func(Of IReadOnlyList(Of ExchangeCommandEntryInfo)) = entriesNow
        If readEntries Is Nothing AndAlso host IsNot Nothing Then readEntries = AddressOf host.Entries
        If readEntries Is Nothing Then Return NoAccount(requestId)
        Dim entries As IReadOnlyList(Of ExchangeCommandEntryInfo) = readEntries.Invoke()
        If entries Is Nothing OrElse entries.Count = 0 Then Return NoAccount(requestId)

        Dim readControllers As Func(Of String, IReadOnlyList(Of ExchangeCommandController)) = controllersNow
        If readControllers Is Nothing AndAlso host IsNot Nothing Then readControllers = AddressOf host.Controllers
        If readControllers Is Nothing Then Return NoAccount(requestId)

        Dim deviceId As String = parsed.Values(0).Trim()
        Dim temporaryHolds As New List(Of IDisposable)()
        Try
            ' When listening is currently off, pin sessions briefly so directory snapshots can arrive.
            If controllersNow Is Nothing AndAlso host IsNot Nothing AndAlso Not host.SwitchIsOn Then
                For Each entry As ExchangeCommandEntryInfo In entries
                    If entry IsNot Nothing Then temporaryHolds.Add(host.HoldSession(entry.EntryId))
                Next
            End If

            Dim matches As List(Of KeyValuePair(Of String, ExchangeCommandController)) =
                Await FindMatchingDevicesAsync(deviceId, entries, readControllers).ConfigureAwait(False)
            If matches.Count = 0 Then
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing,
                    Localization.TF("Устройство «{0}» не найдено в учётной записи обмена.", Localization.LtrValue(deviceId)))
            End If

            Dim cat As RemoteControlVerbCatalogue = If(catalogue, RemoteVerbCatalogue.Build(ViewerCommandTable.Build()))
            Dim verbs As IReadOnlyList(Of RemoteControlVerbInfo) = cat.Verbs()
            Dim verbName As String = parsed.Value("verb")
            Dim verbMeta As RemoteControlVerbInfo = If(Not String.IsNullOrEmpty(verbName), cat.TryGet(verbName), Nothing)
            Dim risk As RemoteControlRisk
            If verbMeta IsNot Nothing Then
                risk = verbMeta.Risk
            Else
                RemoteControlRisks.TryParse(parsed.Value("class"), risk)
            End If
            Dim choice As ExternalControlChoice = If(parsed.Value("consent") = ViewerCommandTable.ConsentAlways,
                                                     ExternalControlChoice.Always, ExternalControlChoice.Ask)
            Dim wantedLevel As RemoteControlGrantLevel = LevelFromChoice(choice)

            Dim changed As Boolean = False
            For Each pair As KeyValuePair(Of String, ExchangeCommandController) In matches
                Dim entryId As String = pair.Key
                Dim device As ExchangeCommandController = pair.Value
                Dim snapshot As RemoteControlSettings = host.Snapshot(entryId)
                Dim held As RemoteControlGrant = ExternalControlModel.GrantOf(snapshot, entryId, device.DeviceId, device.KeyId)
                Dim beforeGrant As RemoteControlGrant = If(held IsNot Nothing, held.Migrate(verbs),
                    RemoteControlGrant.EmptyController(device.DeviceId, device.KeyId, device.DeviceName, verbs))
                Dim afterGrant As RemoteControlGrant = ApplyTargetGrant(beforeGrant, risk, verbMeta, wantedLevel, verbs)
                If Not SameEffectiveVerbs(beforeGrant, afterGrant, verbs) Then
                    Dim updated As Boolean = host.UpdateSettings(entryId,
                        Function(settings)
                            Dim currentHeld As RemoteControlGrant = ExternalControlModel.GrantOf(settings, entryId, device.DeviceId, device.KeyId)
                            Dim baseGrant As RemoteControlGrant = If(currentHeld IsNot Nothing, currentHeld.Migrate(verbs),
                                RemoteControlGrant.EmptyController(device.DeviceId, device.KeyId, device.DeviceName, verbs))
                            Return settings.WithControllerOrDrop(entryId, ApplyTargetGrant(baseGrant, risk, verbMeta, wantedLevel, verbs))
                        End Function)
                    If Not updated Then Return NotSaved(requestId)
                    changed = True
                End If
            Next

            Dim primary As ExchangeCommandController = matches(0).Value
            Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
            data.Add("deviceId", AppJsonValue.Text(primary.DeviceId))
            If verbMeta IsNot Nothing Then
                data.Add("verb", AppJsonValue.Text(verbMeta.Name))
            Else
                data.Add("class", AppJsonValue.Text(RemoteControlRisks.Token(risk)))
            End If
            data.Add("consent", AppJsonValue.Text(parsed.Value("consent")))
            data.Add("changed", AppJsonValue.Flag(changed))
            data.Add("elevated", AppJsonValue.Flag(elevated))
            Dim subjectLabel As String = If(verbMeta IsNot Nothing, Localization.LtrValue(verbMeta.Name), ExternalControlWords.ClassName(risk))
            Dim message As String = If(changed,
                Localization.TF("Командой разрешено устройству «{0}»: {1} - {2}. Изменить можно в настройках, страница «{3}».",
                                NameOf_(primary.DeviceName, primary.DeviceId), subjectLabel,
                                ExternalControlWords.ChoiceText(choice),
                                ExternalControlWords.Text(ExternalControlKeys.Name)),
                Localization.T("Команда выполнена."))
            If elevated AndAlso RefusedWhenElevated(risk, verbMeta, verbs) Then message &= " " & ExternalControlWords.ElevationWarning()
            Return AppCommandsProtocol.DoneResponse(requestId, message, data)
        Finally
            For Each hold As IDisposable In temporaryHolds
                Try
                    If hold IsNot Nothing Then hold.Dispose()
                Catch ex As ObjectDisposedException
                End Try
            Next
        End Try
    End Function

    ''' <summary><c>setup revoke</c>: revokes all grants for <c>device-id</c> across all configured entries.</summary>
    Friend Function Revoke(parsed As AppParsedCommand, requestId As String, host As ExchangeCommandHost) As AppCommandResponse
        Dim deviceId As String = parsed.Values(0).Trim()
        Dim heldName As String = Nothing
        Dim anyHeld As Boolean = False
        If host IsNot Nothing Then
            For Each entry As ExchangeCommandEntryInfo In host.Entries()
                If entry Is Nothing Then Continue For
                Dim snapshot As RemoteControlSettings = host.Snapshot(entry.EntryId)
                Dim held As RemoteControlGrant = snapshot.Controller(entry.EntryId, deviceId)
                If held Is Nothing Then Continue For
                anyHeld = True
                If String.IsNullOrEmpty(heldName) Then heldName = held.DeviceName
                Dim entryId As String = entry.EntryId
                If Not host.UpdateSettings(entryId, Function(settings) ExternalControlModel.Untick(settings, entryId, deviceId)) Then
                    Return NotSaved(requestId)
                End If
            Next
        End If
        Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
        data.Add("deviceId", AppJsonValue.Text(deviceId))
        data.Add("changed", AppJsonValue.Flag(anyHeld))
        Return AppCommandsProtocol.DoneResponse(requestId, If(anyHeld,
            Localization.TF("Командой отозваны все разрешения устройства «{0}».", NameOf_(heldName, deviceId)),
            Localization.T("Команда выполнена.")), data)
    End Function

    ''' <summary><c>setup status</c>: pure read of both switches and controller devices/grants across entries.</summary>
    Friend Function Status(requestId As String, host As ExchangeCommandHost, allowCommands As Boolean, listening As Boolean,
                           Optional catalogue As RemoteControlVerbCatalogue = Nothing,
                           Optional elevated As Boolean = False) As AppCommandResponse
        Dim cat As RemoteControlVerbCatalogue = If(catalogue, RemoteVerbCatalogue.Build(ViewerCommandTable.Build()))
        Dim catVerbs As IReadOnlyList(Of RemoteControlVerbInfo) = cat.Verbs()
        Dim rows As AppJsonValue = AppCommandsProtocol.JsonArr()
        If host IsNot Nothing Then
            Dim listed As New HashSet(Of String)(StringComparer.Ordinal)
            For Each entry As ExchangeCommandEntryInfo In host.Entries()
                If entry Is Nothing Then Continue For
                Dim settings As RemoteControlSettings = host.Snapshot(entry.EntryId)
                For Each device As ExchangeCommandController In host.Controllers(entry.EntryId)
                    If device Is Nothing Then Continue For
                    Dim key As String = entry.EntryId & "|" & device.DeviceId
                    If Not listed.Add(key) Then Continue For
                    rows.Add(DeviceRow(device.DeviceId, device.DeviceName, device.Program, device.IsOnline,
                                       ExternalControlModel.GrantOf(settings, entry.EntryId, device.DeviceId, device.KeyId), catVerbs))
                Next
                For Each grant As RemoteControlGrant In settings.Controllers(entry.EntryId)
                    Dim key As String = entry.EntryId & "|" & grant.DeviceId
                    If Not listed.Add(key) Then Continue For
                    rows.Add(DeviceRow(grant.DeviceId, grant.DeviceName, String.Empty, False, grant, catVerbs))
                Next
            Next
        End If
        Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
        data.Add("allowCommands", AppJsonValue.Flag(allowCommands))
        data.Add("listening", AppJsonValue.Flag(listening))
        data.Add("devices", rows)
        data.Add("elevated", AppJsonValue.Flag(elevated))
        Dim message As String = Localization.T("Команда выполнена.")
        If elevated Then message &= " " & ExternalControlWords.ElevationWarning()
        Return AppCommandsProtocol.DoneResponse(requestId, message, data)
    End Function

    ''' <summary>Whether the granted verb, or any verb of the granted class, is one an elevated program refuses.</summary>
    Private Function RefusedWhenElevated(risk As RemoteControlRisk, verbMeta As RemoteControlVerbInfo,
                                         verbs As IReadOnlyList(Of RemoteControlVerbInfo)) As Boolean
        If verbMeta IsNot Nothing Then Return RemoteCommandAnswers.IsBlockedWhenElevated(verbMeta.Name)
        Return verbs.Any(Function(v) v.Risk = risk AndAlso RemoteCommandAnswers.IsBlockedWhenElevated(v.Name))
    End Function

    ''' <summary>True when a setup command mutated stored settings.</summary>
    Friend Function Changed(response As AppCommandResponse) As Boolean
        Return response IsNot Nothing AndAlso response.ExitCode = AppExitCode.Done AndAlso response.Data IsNot Nothing AndAlso
               AppCommandsProtocol.GetBool(response.Data, "changed", False)
    End Function

    ''' <summary>Formats one T5 person-log line with the caller PID and option names (no values).</summary>
    Friend Function PersonLogLine(parsed As AppParsedCommand, callerPid As Integer, machineName As String, at As DateTimeOffset) As String
        Dim names As String() = parsed.Options.Keys.ToArray()
        Return RemoteControlLogWriter.Describe(New RemoteControlLogEntry(
            at, machineName, "pid " & callerPid.ToString(CultureInfo.InvariantCulture), True, parsed.Command.Name, parsed.Command.Risk,
            names, 0, names.Length + parsed.Values.Count, AppCommandStatus.Done, Nothing, AppExitCode.Done))
    End Function

    ''' <summary>Appends <see cref="PersonLogLine"/> to each configured entry's T5 log file.</summary>
    Friend Sub AppendPersonLog(parsed As AppParsedCommand, callerPid As Integer, store As ExchangeEntryStore)
        If parsed Is Nothing OrElse store Is Nothing Then Return
        Dim line As String = PersonLogLine(parsed, callerPid, Environment.MachineName, DateTimeOffset.Now)
        For Each entry As ExchangeEntry In store.Load()
            If entry Is Nothing Then Continue For
            Try
                Dim personLog As New ExchangeCommandLogFile(store.TokenStoreFor(entry.Id).FolderPath)
                personLog.Append(line)
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is ArgumentException
                AppFileLogger.LogException("App command: the person's log", ex)
            End Try
        Next
    End Sub

    Private Function DeviceRow(deviceId As String, name As String, product As String, online As Boolean,
                               grant As RemoteControlGrant, catVerbs As IReadOnlyList(Of RemoteControlVerbInfo)) As AppJsonValue
        Dim effective As RemoteControlGrant = If(grant IsNot Nothing, grant.Migrate(catVerbs), Nothing)
        Dim classes As AppJsonValue = AppCommandsProtocol.JsonObj()
        If effective IsNot Nothing Then
            For Each risk As RemoteControlRisk In RemoteControlRisks.All
                Dim summary As String = effective.ClassSummary(risk, catVerbs)
                If String.IsNullOrEmpty(summary) OrElse String.Equals(summary, ViewerCommandTable.LevelNoAccess, StringComparison.Ordinal) Then Continue For
                classes.Add(RemoteControlRisks.Token(risk), AppJsonValue.Text(summary))
            Next
        End If
        Dim verbs As AppJsonValue = AppCommandsProtocol.JsonObj()
        For Each info As RemoteControlVerbInfo In catVerbs
            Dim level As RemoteControlGrantLevel = If(effective IsNot Nothing, effective.LevelFor(info, catVerbs), RemoteControlGrantLevel.NoAccess)
            verbs.Add(info.Name, AppJsonValue.Text(RemoteControlGrantLevels.Token(level)))
        Next
        Dim row As AppJsonValue = AppCommandsProtocol.JsonObj()
        row.Add("deviceId", AppJsonValue.Text(deviceId))
        row.Add("name", AppJsonValue.Text(name))
        row.Add("product", AppJsonValue.Text(If(product, String.Empty)))
        row.Add("online", AppJsonValue.Flag(online))
        row.Add("classes", classes)
        row.Add("verbs", verbs)
        Return row
    End Function

    Private Async Function FindMatchingDevicesAsync(deviceId As String, entries As IReadOnlyList(Of ExchangeCommandEntryInfo),
                                                    readControllers As Func(Of String, IReadOnlyList(Of ExchangeCommandController))) As Task(Of List(Of KeyValuePair(Of String, ExchangeCommandController)))
        Dim waited As Integer = 0
        Do
            Dim matches As New List(Of KeyValuePair(Of String, ExchangeCommandController))()
            Dim anyListed As Boolean = False
            For Each entry As ExchangeCommandEntryInfo In entries
                If entry Is Nothing Then Continue For
                Dim controllers As IReadOnlyList(Of ExchangeCommandController) = readControllers.Invoke(entry.EntryId)
                If controllers Is Nothing Then Continue For
                If controllers.Count > 0 Then anyListed = True
                For Each device As ExchangeCommandController In controllers
                    If device Is Nothing Then Continue For
                    If String.Equals(device.DeviceId, deviceId, StringComparison.Ordinal) Then
                        matches.Add(New KeyValuePair(Of String, ExchangeCommandController)(entry.EntryId, device))
                    End If
                Next
            Next
            If matches.Count > 0 Then Return matches
            If anyListed OrElse waited >= DirectoryWaitMs Then Return New List(Of KeyValuePair(Of String, ExchangeCommandController))()
            Await Task.Delay(DirectoryPollMs).ConfigureAwait(False)
            waited += DirectoryPollMs
        Loop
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

    Private Function SameEffectiveVerbs(left As RemoteControlGrant, right As RemoteControlGrant,
                                        verbs As IReadOnlyList(Of RemoteControlVerbInfo)) As Boolean
        For Each v As RemoteControlVerbInfo In verbs
            If left.LevelFor(v, verbs) <> right.LevelFor(v, verbs) Then Return False
        Next
        Return True
    End Function

    Private Function Switched(requestId As String, member As String, wanted As Boolean, changed As Boolean, label As String, page As String) As AppCommandResponse
        Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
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
        Return String.Equals(parsed.Values(0), ViewerCommandTable.SwitchOn, StringComparison.Ordinal)
    End Function

    Private Function NameOf_(deviceName As String, deviceId As String) As String
        Return Localization.LtrValue(If(String.IsNullOrEmpty(deviceName), deviceId, deviceName))
    End Function

    Private Function MissingYes() As AppCommandRefusal
        Return AppCommandRefusal.ForHost(AppCommandReason.BadArgument, AppCommandsProtocol.DetailMissingArgument, "--yes", Nothing, AppExitCode.Usage)
    End Function

    Private Function BadConsent() As AppCommandRefusal
        Return AppCommandRefusal.ForHost(AppCommandReason.BadArgument, AppCommandsProtocol.DetailBadValue, "--consent", Nothing, AppExitCode.Usage)
    End Function

    Private Function NoAccount(requestId As String) As AppCommandResponse
        Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, Localization.T("Не подключено к серверу обмена."))
    End Function

    Private Function NotSaved(requestId As String) As AppCommandResponse
        Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error], ExternalControlWords.Text(ExternalControlKeys.SaveFailed))
    End Function

End Module
#End If
