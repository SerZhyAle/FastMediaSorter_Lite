Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Reflection
Imports System.Runtime.InteropServices
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports FastMediaSorterCompanion.AppCommands
Imports Sza.AppCommandsKit
Imports Xunit

''' <summary>
''' The Windows side of the `device *` verbs (FMSWIN-0748). The verbs answered `error` on every PC because two interface ids of
''' the audio system were wrong and the shutdown call missed a parameter and a privilege; nothing but a real call shows that, so
''' the declarations are held here against the ids of the Windows SDK and against the audio system of the PC that runs the test.
''' No test changes the volume, and none calls restart, shutdown or sleep.
''' </summary>
<Collection("Exchange device host")>
Public Class DeviceVerbsWindowsTests

    Private Const EnumeratorClass As String = "BCDE0395-E52F-467C-8E3D-C4579291692E"

    Private Shared Function Run(ParamArray words As String()) As Task(Of AppCommandResponse)
        Dim parsed As AppParsedCommand = Nothing
        Dim refusal As AppCommandRefusal = KitCommandTestSupport.ParseWords(words, ShareManagerCommandTable.Build(), parsed)
        Assert.True(refusal Is Nothing, "refused: " & If(refusal Is Nothing, "", AppCommandsProtocol.MapParseDetail(refusal) & " " & AppCommandsProtocol.NormalizeOffendingWord(refusal)))
        Return DeviceVerbs.RunAsync(parsed, "r-748", "test", CancellationToken.None)
    End Function

    Private Shared Function Nested(name As String) As Type
        Dim found As Type = GetType(DeviceVerbs).GetNestedType(name, BindingFlags.NonPublic)
        Assert.True(found IsNot Nothing, name & " is not in DeviceVerbs")
        Return found
    End Function

    ' ---------------------------------------------------------------- audio

    <Theory>
    <InlineData("MMDeviceEnumerator", EnumeratorClass)>
    <InlineData("IMMDeviceEnumerator", "A95664D2-9614-4F35-A746-DE8DB63617E6")>
    <InlineData("IMMDevice", "D666063F-1587-4E43-81F1-B948E807363F")>
    <InlineData("IAudioEndpointVolume", "5CDF2C82-841E-4546-9722-0CF74078229A")>
    Public Sub The_audio_interfaces_carry_the_ids_of_the_Windows_SDK(name As String, id As String)
        Assert.Equal(New Guid(id), Nested(name).GUID)
    End Sub

    <Fact>
    Public Sub The_audio_system_of_this_PC_knows_the_enumerator_interface()
        Dim created As Object = Activator.CreateInstance(Type.GetTypeFromCLSID(New Guid(EnumeratorClass)))
        Dim unknown As IntPtr = Marshal.GetIUnknownForObject(created)
        Try
            Dim answered As IntPtr = IntPtr.Zero
            Assert.Equal(0, Marshal.QueryInterface(unknown, Nested("IMMDeviceEnumerator").GUID, answered))
            Marshal.Release(answered)
        Finally
            Marshal.Release(unknown)
        End Try
    End Sub

    <Theory>
    <InlineData("--level", "500")>
    <InlineData("--level", "-1")>
    <InlineData("--level", "loud")>
    <InlineData("--delta", "101")>
    Public Async Function A_wrong_volume_value_is_a_bad_argument_with_or_without_an_audio_device(name As String, value As String) As Task
        Dim parsed As AppParsedCommand = Nothing
        Dim refusal As AppCommandRefusal = KitCommandTestSupport.ParseWords(New String() {"device", "volume-set", name & "=" & value}, ShareManagerCommandTable.Build(), parsed)
        If refusal IsNot Nothing Then
            Assert.Equal(AppCommandReason.BadArgument, refusal.Reason)
            Return
        End If
        Dim response As AppCommandResponse = Await DeviceVerbs.RunAsync(parsed, "r-748", "test", CancellationToken.None)
        Assert.Equal(AppCommandReason.BadArgument, response.Reason)
    End Function

    ' ---------------------------------------------------------------- the answer and the words of a request

    <Theory>
    <InlineData("device status")>
    <InlineData("device volume-get")>
    <InlineData("device power-cancel")>
    Public Async Function The_answer_carries_the_id_of_its_request(verb As String) As Task
        ' The program that started a local command takes only the answer with its own id; any other is no answer (exit 2).
        Assert.True(AppCommandsProtocol.IsAnswerTo(Await Run(verb.Split(" "c)), "r-748"))
    End Function

    <Theory>
    <InlineData("{""mute"":false}", "false")>
    <InlineData("{""mute"":true}", "true")>
    Public Sub Another_device_can_turn_the_sound_off_and_on_again(args As String, expected As String)
        Dim words As New List(Of String) From {"device", "volume-set"}
        Assert.True(RemoteCommandAnswers.TryArgWords(args, words))
        Dim parsed As AppParsedCommand = Nothing
        Assert.Null(KitCommandTestSupport.ParseWords(words, ShareManagerRemoteTable.Manifest, parsed))
        Assert.Equal(expected, parsed.Value("mute"))
    End Sub

    <Fact>
    Public Sub A_text_that_looks_like_an_option_stays_a_text()
        Dim words As New List(Of String) From {"device", "notify"}
        Assert.True(RemoteCommandAnswers.TryArgWords("{""title"":""--sound"",""text"":""a=b""}", words))
        Dim parsed As AppParsedCommand = Nothing
        Assert.Null(KitCommandTestSupport.ParseWords(words, ShareManagerRemoteTable.Manifest, parsed))
        Assert.Equal("--sound", parsed.Value("title"))
        Assert.Equal("a=b", parsed.Value("text"))
        Assert.False(parsed.Flag("sound"))
    End Sub

    ' ---------------------------------------------------------------- restart and shutdown

    <Fact>
    Public Sub The_shutdown_call_has_the_six_parameters_of_Windows()
        Dim method As MethodInfo = GetType(DeviceVerbs).GetMethod("InitiateSystemShutdownEx", BindingFlags.NonPublic Or BindingFlags.Static)
        Assert.NotNull(method)
        Assert.Equal({GetType(String), GetType(String), GetType(UInteger), GetType(Boolean), GetType(Boolean), GetType(UInteger)},
                     method.GetParameters().Select(Function(p) p.ParameterType).ToArray())
    End Sub

    <Fact>
    Public Sub The_shutdown_privilege_of_this_process_can_be_turned_on()
        Assert.True(DeviceVerbs.EnableShutdownPrivilege())
    End Sub

    <Fact>
    Public Sub Late_shutdown_order_places_process_in_last_application_range()
        Dim beforeLevel As UInteger = 0UI
        Dim beforeFlags As UInteger = 0UI
        Assert.True(DeviceVerbs.TryGetShutdownOrder(beforeLevel, beforeFlags))
        Try
            Assert.False(DeviceVerbs.RequestLateShutdownOrder(&H99UI))
            Assert.False(DeviceVerbs.RequestLateShutdownOrder(&H280UI))
            Assert.True(DeviceVerbs.RequestLateShutdownOrder())
            Dim afterLevel As UInteger = 0UI
            Dim afterFlags As UInteger = 0UI
            Assert.True(DeviceVerbs.TryGetShutdownOrder(afterLevel, afterFlags))
            Assert.Equal(DeviceVerbs.LateShutdownLevel, afterLevel)
            Assert.True(afterLevel >= DeviceVerbs.MinAppShutdownLevel AndAlso afterLevel <= DeviceVerbs.MaxAppShutdownLevel)
        Finally
            If beforeLevel >= DeviceVerbs.MinAppShutdownLevel AndAlso beforeLevel <= DeviceVerbs.MaxAppShutdownLevel Then
                DeviceVerbs.RequestLateShutdownOrder(beforeLevel)
            End If
        End Try
    End Sub

    <Fact>
    Public Sub Winsrv_veto_xpath_targets_provider_event_10001_and_utc_timestamp()
        Dim since As New DateTime(2026, 12, 12, 2, 9, 22, 500, DateTimeKind.Utc)
        Dim xpath As String = DeviceVerbs.ShutdownVetoLookup.BuildWinsrvVetoXPath(since)
        Assert.Equal("*[System[Provider[@Name='Microsoft-Windows-Winsrv'] and EventID=10001 and TimeCreated[@SystemTime>='2026-12-12T02:09:22.500Z']]]", xpath)
    End Sub

    <Fact>
    Public Sub Winsrv_veto_xml_extracts_blocking_app_name_and_strips_paths_and_punctuation()
        Dim normalXml As String =
            "<Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'>" &
            "<System><Provider Name='Microsoft-Windows-Winsrv'/><EventID>10001</EventID></System>" &
            "<EventData><Data Name='AppName'>ThermoHID.exe</Data><Data Name='ResponseTime'>0</Data></EventData>" &
            "</Event>"
        Assert.Equal("ThermoHID.exe", DeviceVerbs.ShutdownVetoLookup.ParseBlockingAppFromEventXml(normalXml))

        ' Adjacent elements in reverse order with no whitespace between them must still find AppName.
        Dim reversedAdjacentXml As String =
            "<Event><EventData><Data Name='ResponseTime'>0</Data><Data Name='AppName'>C:\Tools\ThermoHID.exe.</Data></EventData></Event>"
        Assert.Equal("ThermoHID.exe", DeviceVerbs.ShutdownVetoLookup.ParseBlockingAppFromEventXml(reversedAdjacentXml))

        Dim unnamedXml As String = "<Event><EventData><Data>Notepad.exe</Data><Data>10</Data></EventData></Event>"
        Assert.Equal("Notepad.exe", DeviceVerbs.ShutdownVetoLookup.ParseBlockingAppFromEventXml(unnamedXml))

        ' DTD declarations must be refused (no external entity expansion).
        Dim dtdXml As String = "<!DOCTYPE foo [<!ENTITY xxe 'evil'>]><Event><EventData><Data Name='AppName'>&xxe;</Data></EventData></Event>"
        Assert.Null(DeviceVerbs.ShutdownVetoLookup.ParseBlockingAppFromEventXml(dtdXml))
        Assert.Null(DeviceVerbs.ShutdownVetoLookup.ParseBlockingAppFromEventXml("not xml"))
        Assert.Null(DeviceVerbs.ShutdownVetoLookup.SanitizeBlockingAppName("   "))
        Assert.Null(DeviceVerbs.ShutdownVetoLookup.SanitizeBlockingAppName("C:\OnlyFolder\"))
        Assert.Equal("App.exe", DeviceVerbs.ShutdownVetoLookup.SanitizeBlockingAppName("  C:\Users\secret\App.exe" & vbCrLf & ". "))
    End Sub

    <Theory>
    <InlineData(True, "Restart was blocked by ThermoHID.exe.")>
    <InlineData(False, "Shutdown was blocked by ThermoHID.exe.")>
    Public Sub Failed_shutdown_response_names_blocking_app_in_message_and_data_for_both_restart_and_shutdown(restart As Boolean, expectedRemote As String)
        Dim req As New AppCommandRequest With {.RequestId = "r-758", .Command = If(restart, "device restart", "device shutdown")}
        Dim resp As AppCommandResponse = DeviceVerbs.BuildShutdownFailedResponse(req, restart, "C:\Vendor\ThermoHID.exe")
        Assert.Equal(AppCommandStatus.Failed, resp.Status)
        Assert.Equal(AppExitCode.Failed, resp.ExitCode)
        Assert.Equal(AppCommandReason.[Error], resp.Reason)
        Assert.NotNull(resp.Data)
        Assert.Equal("ThermoHID.exe", AppCommandsProtocol.GetString(resp.Data, "blockedBy"))
        Assert.Contains("ThermoHID.exe", resp.Message)
        Assert.Equal(expectedRemote, AppCommandsProtocol.GetRemoteMessage(resp))

        Dim unknown As AppCommandResponse = DeviceVerbs.BuildShutdownFailedResponse(req, restart, Nothing)
        Assert.Equal(AppCommandStatus.Failed, unknown.Status)
        Assert.Equal(AppExitCode.Failed, unknown.ExitCode)
        Assert.Null(unknown.Data)
        Assert.NotEmpty(AppCommandsProtocol.GetRemoteMessage(unknown))
    End Sub

    <Fact>
    Public Sub Winsrv_live_query_for_future_timestamp_returns_nothing_without_throwing()
        Assert.Null(DeviceVerbs.ShutdownVetoLookup.FindBlockingApp(DateTime.UtcNow.AddDays(1)))
    End Sub

    ' ---------------------------------------------------------------- restart return state & ARSO (FMSWIN-0759)

    Private Shared Function BaselineArsoFacts() As RestartReturnFacts
        Return New RestartReturnFacts With {
            .WindowsBuild = 19045,
            .IsRemoteSession = False,
            .CurrentSessionId = 1UI,
            .ActiveConsoleSessionId = 1UI,
            .CurrentUserSid = "S-1-5-21-1000-1001",
            .LastLoggedOnUserSid = "S-1-5-21-1000-1001",
            .CurrentUserName = "alice",
            .CurrentUserDomainName = "HOMEPC",
            .MachineName = "HOMEPC",
            .IsDomainOrEntraManaged = False,
            .AutoAdminLogon = Nothing,
            .DefaultUserName = Nothing,
            .DefaultDomainName = Nothing,
            .AutoLogonCount = Nothing,
            .LegalNoticeCaption = Nothing,
            .LegalNoticeText = Nothing,
            .ForceSmartCard = Nothing,
            .DisableAutomaticRestartSignOn = Nothing,
            .AutomaticRestartSignOnConfig = Nothing,
            .UserArsoOptOut = Nothing,
            .LegacyArsoUserConsent = Nothing,
            .WillStartOnSignIn = True}
    End Function

    <Fact>
    Public Sub EvaluateRestartReturn_covers_arso_autoadminlogon_rdp_policies_managed_and_autostart()
        ' Home PC with ARSO enabled + Share Manager autostart active -> by-itself + UseArso
        Dim home As RestartReturnAssessment = DeviceVerbs.EvaluateRestartReturn(BaselineArsoFacts())
        Assert.True(home.ArsoEligible)
        Assert.False(home.AutoAdminLogonEligible)
        Assert.True(home.UseArso)
        Assert.True(home.ReturnsByItself)
        Assert.Equal("by-itself", home.Token)

        ' Autostart off (e.g. Viewer or Manager without Run entry): ARSO signs user in, but program won't start -> after-sign-in
        Dim noAutostart As RestartReturnFacts = BaselineArsoFacts()
        noAutostart.WillStartOnSignIn = False
        Dim noAutoResult As RestartReturnAssessment = DeviceVerbs.EvaluateRestartReturn(noAutostart)
        Assert.True(noAutoResult.ArsoEligible)
        Assert.False(noAutoResult.ReturnsByItself)
        Assert.Equal("after-sign-in", noAutoResult.Token)

        ' RDP session or console session mismatch -> ARSO ineligible -> after-sign-in
        Dim rdp As RestartReturnFacts = BaselineArsoFacts()
        rdp.IsRemoteSession = True
        Assert.False(DeviceVerbs.EvaluateRestartReturn(rdp).ArsoEligible)
        Assert.Equal("after-sign-in", DeviceVerbs.EvaluateRestartReturn(rdp).Token)

        Dim sessionMismatch As RestartReturnFacts = BaselineArsoFacts()
        sessionMismatch.CurrentSessionId = 2UI
        Assert.False(DeviceVerbs.EvaluateRestartReturn(sessionMismatch).ArsoEligible)

        ' LastLoggedOnUserSID mismatch -> ARSO ineligible
        Dim sidMismatch As RestartReturnFacts = BaselineArsoFacts()
        sidMismatch.LastLoggedOnUserSid = "S-1-5-21-9999-1002"
        Assert.False(DeviceVerbs.EvaluateRestartReturn(sidMismatch).ArsoEligible)

        ' OS policies & user opt-out
        Dim disabledPolicy As RestartReturnFacts = BaselineArsoFacts()
        disabledPolicy.DisableAutomaticRestartSignOn = 1
        Assert.False(DeviceVerbs.EvaluateRestartReturn(disabledPolicy).ArsoEligible)

        Dim userOptOut As RestartReturnFacts = BaselineArsoFacts()
        userOptOut.UserArsoOptOut = 1
        Assert.False(DeviceVerbs.EvaluateRestartReturn(userOptOut).ArsoEligible)

        Dim legacyOptOut As RestartReturnFacts = BaselineArsoFacts()
        legacyOptOut.LegacyArsoUserConsent = 0
        Assert.False(DeviceVerbs.EvaluateRestartReturn(legacyOptOut).ArsoEligible)

        Dim oldBuild As RestartReturnFacts = BaselineArsoFacts()
        oldBuild.WindowsBuild = 17134
        Assert.False(DeviceVerbs.EvaluateRestartReturn(oldBuild).ArsoEligible)

        ' Managed domain/Entra PC requires AutomaticRestartSignOnConfig = 2
        Dim managedDefault As RestartReturnFacts = BaselineArsoFacts()
        managedDefault.IsDomainOrEntraManaged = True
        Assert.False(DeviceVerbs.EvaluateRestartReturn(managedDefault).ArsoEligible)
        managedDefault.AutomaticRestartSignOnConfig = 2
        Assert.True(DeviceVerbs.EvaluateRestartReturn(managedDefault).ArsoEligible)

        ' Classic AutoAdminLogon recovers even over RDP or ARSO opt-out, unless legal notice/smart card/count=0 blocks
        Dim autoLogon As RestartReturnFacts = BaselineArsoFacts()
        autoLogon.IsRemoteSession = True
        autoLogon.AutoAdminLogon = "1"
        autoLogon.DefaultUserName = "ALICE"
        autoLogon.DefaultDomainName = "."
        Dim autoResult As RestartReturnAssessment = DeviceVerbs.EvaluateRestartReturn(autoLogon)
        Assert.False(autoResult.ArsoEligible)
        Assert.True(autoResult.AutoAdminLogonEligible)
        Assert.True(autoResult.ReturnsByItself)
        Assert.Equal("by-itself", autoResult.Token)

        autoLogon.AutoLogonCount = 0
        Assert.False(DeviceVerbs.EvaluateRestartReturn(autoLogon).AutoAdminLogonEligible)

        Dim legalNotice As RestartReturnFacts = BaselineArsoFacts()
        legalNotice.AutoAdminLogon = "1"
        legalNotice.DefaultUserName = "alice"
        legalNotice.LegalNoticeText = "Banner"
        Dim legalResult As RestartReturnAssessment = DeviceVerbs.EvaluateRestartReturn(legalNotice)
        Assert.False(legalResult.AutoAdminLogonEligible)
        Assert.False(legalResult.ArsoEligible)

        Dim smartCard As RestartReturnFacts = BaselineArsoFacts()
        smartCard.ForceSmartCard = 1
        Assert.False(DeviceVerbs.EvaluateRestartReturn(smartCard).ArsoEligible)
    End Sub

    <Fact>
    Public Sub Arso_pinvokes_and_flags_are_strictly_non_forced()
        Dim initiateShutdown As MethodInfo = GetType(DeviceVerbs).GetMethod("InitiateShutdownW", BindingFlags.NonPublic Or BindingFlags.Static)
        Assert.NotNull(initiateShutdown)
        Assert.Equal(GetType(UInteger), initiateShutdown.ReturnType)
        Assert.Equal({GetType(String), GetType(String), GetType(UInteger), GetType(UInteger), GetType(UInteger)},
                     initiateShutdown.GetParameters().Select(Function(p) p.ParameterType).ToArray())

        Dim regRestart As MethodInfo = GetType(DeviceVerbs).GetMethod("RegisterApplicationRestart", BindingFlags.NonPublic Or BindingFlags.Static)
        Assert.NotNull(regRestart)
        Assert.Equal(GetType(Integer), regRestart.ReturnType)
        Assert.Equal({GetType(String), GetType(UInteger)},
                     regRestart.GetParameters().Select(Function(p) p.ParameterType).ToArray())

        ' SHUTDOWN_RESTART (0x4) | SHUTDOWN_RESTARTAPPS (0x80) | SHUTDOWN_ARSO (0x2000) = 0x2084; force bits (0x1 | 0x2) must be 0.
        Assert.Equal(&H2084UI, DeviceVerbs.ArsoRestartFlags)
        Assert.Equal(0UI, DeviceVerbs.ArsoRestartFlags And &H3UI)
    End Sub

    <Fact>
    Public Sub SubmitRestart_prefers_arso_when_eligible_and_falls_back_cleanly_on_os_refusal()
        Dim regCalls As Integer = 0
        Dim arsoCalls As Integer = 0
        Dim stdCalls As Integer = 0
        Dim actualReturns As Boolean = False

        Dim arsoAssess As New RestartReturnAssessment(False, True, True, True, True, "by-itself")
        Assert.True(DeviceVerbs.SubmitRestart("Restart", arsoAssess,
            Sub() regCalls += 1,
            Function(m, f, r)
                arsoCalls += 1
                Assert.Equal(DeviceVerbs.ArsoRestartFlags, f)
                Return 0UI
            End Function,
            Function(m)
                stdCalls += 1
                Return True
            End Function, actualReturns))
        Assert.Equal(1, regCalls)
        Assert.Equal(1, arsoCalls)
        Assert.Equal(0, stdCalls)
        Assert.True(actualReturns)

        ' ARSO refused by Windows -> falls back to InitiateSystemShutdownEx, reports after-sign-in without AutoAdminLogon
        regCalls = 0 : arsoCalls = 0 : stdCalls = 0
        Assert.True(DeviceVerbs.SubmitRestart("Restart", arsoAssess,
            Sub() regCalls += 1,
            Function(m, f, r)
                arsoCalls += 1
                Return 5UI
            End Function,
            Function(m)
                stdCalls += 1
                Return True
            End Function, actualReturns))
        Assert.Equal(1, regCalls)
        Assert.Equal(1, arsoCalls)
        Assert.Equal(1, stdCalls)
        Assert.False(actualReturns)

        ' Non-ARSO with AutoAdminLogon -> skips InitiateShutdownW and still reports by-itself
        regCalls = 0 : arsoCalls = 0 : stdCalls = 0
        Dim autoAssess As New RestartReturnAssessment(True, False, True, False, True, "by-itself")
        Assert.True(DeviceVerbs.SubmitRestart("Restart", autoAssess,
            Sub() regCalls += 1,
            Function(m, f, r)
                arsoCalls += 1
                Return 0UI
            End Function,
            Function(m)
                stdCalls += 1
                Return True
            End Function, actualReturns))
        Assert.Equal(0, regCalls)
        Assert.Equal(0, arsoCalls)
        Assert.Equal(1, stdCalls)
        Assert.True(actualReturns)
    End Sub

    <Theory>
    <InlineData(True, "by-itself", "Restart accepted. The device will return by itself.")>
    <InlineData(False, "after-sign-in", "Restart accepted. The device will return only after somebody signs in on it.")>
    Public Sub BuildRestartAcceptedResponse_preserves_returns_token_and_remote_message(returnsByItself As Boolean, expectedToken As String, expectedRemoteMsg As String)
        Dim req As New AppCommandRequest With {.RequestId = "r-759", .Command = "device restart"}
        Dim resp As AppCommandResponse = DeviceVerbs.BuildRestartAcceptedResponse(req, returnsByItself)
        Assert.Equal(AppCommandStatus.Accepted, resp.Status)
        Assert.Equal(AppExitCode.Done, resp.ExitCode)
        Assert.Equal(expectedToken, AppCommandsProtocol.GetString(resp.Data, "returns"))
        Assert.Equal(expectedRemoteMsg, AppCommandsProtocol.GetRemoteMessage(resp))

        Dim answer As RemoteControlAnswer = RemoteCommandAnswers.FromResponse(resp)
        Assert.Equal(RemoteControlStatus.Accepted, answer.Status)
        Assert.Equal(0, answer.ExitCode)
        Assert.Equal(expectedRemoteMsg, answer.Message)
        Assert.Contains(expectedToken, answer.DataJson)

        Dim parsed As RemoteControlAnswer = Nothing
        Assert.True(RemoteControlAnswer.TryParse(answer.ToClearJson(), parsed))
        Assert.Equal(RemoteControlStatus.Accepted, parsed.Status)
        Assert.Equal("{""returns"":""" & expectedToken & """}", parsed.DataJson)
        Assert.Equal(expectedRemoteMsg, parsed.Message)
    End Sub

    <Fact>
    Public Sub ProbeRestartReturnFacts_runs_non_destructively_and_returns_known_token()
        Dim assessment As RestartReturnAssessment = DeviceVerbs.AssessRestartReturn(Nothing)
        Assert.NotNull(assessment)
        Assert.True(DeviceRestartReturn.IsKnown(assessment.Token))
    End Sub

    Private NotInheritable Class ScriptedGuard
        Implements IRemoteControlPowerGuard

        Public Answer As Boolean

        Public Function WaitAsync(verb As String, actionWord As String, asker As String, delaySeconds As Integer,
                                  ct As CancellationToken) As Task(Of Boolean) Implements IRemoteControlPowerGuard.WaitAsync
            Return Task.FromResult(Answer)
        End Function
    End Class

    <Theory>
    <InlineData(False, "power-cancelled", 16)>
    <InlineData(True, "switch-off", 12)>
    Public Async Function A_stopped_or_no_longer_permitted_power_verb_is_refused_and_does_not_run(waitedOut As Boolean, reason As String, exitCode As Integer) As Task
        ' screen-off is the harmless one of the class, should this ever run it.
        Dim parsed As AppParsedCommand = Nothing
        Assert.Null(KitCommandTestSupport.ParseWords(New String() {"device", "screen-off"}, ShareManagerCommandTable.Build(), parsed))
        Dim before As DeviceVerbHost = DeviceVerbHosts.Current()
        DeviceVerbHosts.Register(New DeviceVerbHost("test", Nothing, Nothing, New ScriptedGuard() With {.Answer = waitedOut}, Nothing))
        Try
            Dim response As AppCommandResponse = Await DeviceVerbs.RunAsync(parsed, "r-748", "test", CancellationToken.None, Function() False)
            Assert.Equal(AppCommandStatus.Refused, response.Status)
            Assert.Equal(reason, response.Reason)
            Assert.Equal(exitCode, response.ExitCode)
            Dim answer As RemoteControlAnswer = RemoteCommandAnswers.FromResponse(response)
            Assert.Equal(If(waitedOut, "not-permitted", "power-cancelled"), answer.Reason)
            Assert.Equal(exitCode, answer.ExitCode)
        Finally
            DeviceVerbHosts.Register(before)
        End Try
    End Function

    ' ---------------------------------------------------------------- how Windows ends the session

    <DllImport("user32")> Private Shared Function SendMessage(windowHandle As IntPtr, message As Integer, wParam As IntPtr, lParam As IntPtr) As IntPtr
    End Function

    <Theory>
    <InlineData(1, True)>
    <InlineData(0, False)>
    Public Async Function The_end_of_the_session_is_heard_and_so_is_a_program_that_stopped_it(ends As Integer, expected As Boolean) As Task
        Using watch As DeviceVerbs.SessionEndWatch = DeviceVerbs.SessionEndWatch.Start()
            Dim handle As IntPtr = watch.Handle
            Dim telling As Task = Task.Run(Sub() SendMessage(handle, DeviceVerbs.SessionEndWatch.WM_ENDSESSION, New IntPtr(ends), IntPtr.Zero))
            Assert.Equal(expected, Await watch.EndsWithinAsync(TimeSpan.FromSeconds(10)))
            Assert.Equal(Not expected, Await Task.WhenAny(telling, Task.Delay(1000)) Is telling)      ' the answer gets its time to leave
            Await telling
        End Using
    End Function

    <Fact>
    Public Async Function Silence_means_the_session_did_not_end() As Task
        Using watch As DeviceVerbs.SessionEndWatch = DeviceVerbs.SessionEndWatch.Start()
            Assert.False(Await watch.EndsWithinAsync(TimeSpan.FromMilliseconds(200)))
        End Using
    End Function

    <Fact>
    Public Sub The_verbs_that_end_the_session_promise_only_that_Windows_took_them()
        Dim manifest As AppCommandManifest = ShareManagerCommandTable.Build()
        For Each verb As String In {"device sleep", "device hibernate", "device restart", "device shutdown"}
            Assert.Equal(AppCommandStatus.Accepted, manifest.Find(verb).Wait)
        Next
        For Each verb As String In {"device lock", "device screen-off"}
            Assert.Equal(AppCommandStatus.Done, manifest.Find(verb).Wait)
            Assert.True(manifest.Find(verb).TimeoutMs >= 20000, verb & " has no room for its countdown of 15 seconds")
        Next
    End Sub

    ' ---------------------------------------------------------------- keep-awake

    <Fact>
    Public Async Function Keep_awake_ends_by_itself_when_its_time_is_over() As Task
        Try
            DeviceVerbs.SetKeepAwake(True, 100)
            Assert.True(DeviceVerbs.KeepAwakeOn)
            For i As Integer = 1 To 100
                If Not DeviceVerbs.KeepAwakeOn Then Exit For
                Await Task.Delay(20)
            Next
            Assert.False(DeviceVerbs.KeepAwakeOn)
        Finally
            DeviceVerbs.SetKeepAwake(False, 0)
        End Try
    End Function

    <Fact>
    Public Async Function A_new_keep_awake_replaces_the_one_before_it() As Task
        Try
            DeviceVerbs.SetKeepAwake(True, 50)
            DeviceVerbs.SetKeepAwake(True, 0)
            Await Task.Delay(300)
            Assert.True(DeviceVerbs.KeepAwakeOn, "the end of the first call turned the second one off")
            DeviceVerbs.SetKeepAwake(True, 50)
            Await Task.Delay(500)
            Assert.False(DeviceVerbs.KeepAwakeOn, "the call with no limit outlived the call with a limit")
        Finally
            DeviceVerbs.SetKeepAwake(False, 0)
        End Try
    End Function

    <Fact>
    Public Async Function The_keep_awake_verb_says_what_it_did() As Task
        Try
            Assert.Equal("done", (Await Run("device", "keep-awake", "--enabled", "--minutes", "1")).Status)
            Assert.True(DeviceVerbs.KeepAwakeOn)
        Finally
            DeviceVerbs.SetKeepAwake(False, 0)
        End Try
    End Function

    ' ---------------------------------------------------------------- idle time

    <Theory>
    <InlineData(10000L, 4000UI, 6000L)>
    <InlineData(4294967296L + 10000L, 4000UI, 6000L)>
    <InlineData(4294967296L * 3 + 500L, 4294967295UI, 501L)>
    <InlineData(7000L, 7000UI, 0L)>
    Public Sub The_idle_time_is_right_after_49_days_of_uptime(now As Long, input As UInteger, expected As Long)
        Assert.Equal(expected, DeviceVerbs.IdleMs(now, input))
    End Sub

End Class
