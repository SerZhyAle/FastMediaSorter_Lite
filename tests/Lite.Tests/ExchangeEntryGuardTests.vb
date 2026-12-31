#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text.RegularExpressions
Imports Xunit

''' <summary>
''' Ticket 187 T-6 (rules 5, 10, 11, 12 and the dual-mode rule of 204): the gate and the honesty of the viewer's OWN exchange entries.
'''
'''   - no surface exists without <c>ExchangeFeatures.IsEnabled</c>: the section, the dialog, the dropped file and the pasted line;
'''   - direct exchange entries use the viewer's own client; L0269 permits the separate read-only Drive feed;
'''   - the entries' library is reached only from the entries' own files, so nothing else of the viewer can open a connection for them;
'''   - no log call of an entry's file takes a server, a login, a fingerprint, a token or a device id (rule 11);
'''   - a machine with no entry reads, creates and connects to nothing.
''' </summary>
Public Class ExchangeEntryGuardTests

    Private Shared Function Root() As String
        Return ExchangeWireTestKit.RepoRoot()
    End Function

    Private Shared Function Source(relative As String) As String
        Return File.ReadAllText(Path.Combine(Root(), "src", relative.Replace("/"c, Path.DirectorySeparatorChar)))
    End Function

    ''' <summary>The code of a file with comments and string literals removed, so a scan reads what runs.</summary>
    Private Shared Function CodeOnly(text As String) As String
        Dim noStrings As String = Regex.Replace(text, """(?:[^""]|"""")*""", """""")
        Return String.Join(vbLf, noStrings.Split({vbLf}, StringSplitOptions.None).Select(Function(l)
                                                                                           Dim i As Integer = l.IndexOf("'"c)
                                                                                           Return If(i >= 0, l.Substring(0, i), l)
                                                                                       End Function))
    End Function

    ' ---------------------------------------------------------------- the gate

    <Fact>
    Public Sub Every_surface_of_the_entries_is_behind_the_gate()
        ' the kit devices page exists only while the features are offered
        Dim page As String = Source("Ui/Viewer/Pages/DevicesPage.vb")
        Assert.Contains("ExchangeFeatures.IsEnabled()", page)

        ' a dropped .fmsexch file and a pasted FMSEXCH line open the dialog only while the features are offered
        Dim open As String = Source("Main_Form.ResourceOpen.vb")
        Dim file As Integer = open.IndexOf(ChrW(34) & ".fmsexch" & ChrW(34), StringComparison.Ordinal)
        Assert.True(file > 0)
        Assert.Contains("ExchangeFeatures.IsEnabled()", open.Substring(Math.Max(0, file - 200), 200))
        Dim pasted As Integer = open.IndexOf("ExchangeConnectInput.LooksLikeConnectionString(text)", StringComparison.Ordinal)
        Assert.True(pasted > 0)
        Assert.Contains("ExchangeFeatures.IsEnabled()", open.Substring(Math.Max(0, pasted - 120), 120))
    End Sub

    ' ---------------------------------------------------------------- the viewer is complete

    <Fact>
    Public Sub Direct_exchange_entries_use_the_viewer_client_and_only_the_Drive_feed_uses_the_agent()
        Dim files As String() = {"Resources/ExchangeDevicesPageBackend.vb", "Resources/ExchangeEntryApi.vb", "Resources/ExchangeViewerEntries.vb",
                                 "Resources/ExchangeEntryText.vb", "Exchange/ExchangeEntrySession.vb", "Exchange/ExchangeConsumer.vb", "Exchange/ExchangeConnectFlow.vb",
                                 "Exchange/ExchangeEntries.vb"}
        ' L0269 D2 explicitly uses the Share Manager's Drive-only read feed. The direct
        ' exchange entries still own their sessions and must never use the agent API.
        Dim banned As New Regex("\bExchangeAgentApi\b|ExchangeAgentLocator|\bExchangeAgentClient\b|ExchangeAgentPipe\.PipeName|FastMediaSorterCompanion\.exe")
        For Each f As String In files
            Dim code As String = CodeOnly(Source(f))
            Dim m As Match = banned.Match(code)
            Assert.False(m.Success, f & " reaches the Share Manager's agent (" & m.Value & ") - the viewer is a complete client (187 rule 5)")
            If f <> "Resources/ExchangeDevicesPageBackend.vb" Then Assert.DoesNotContain("ExchangeDevicesFeed.CreateDefault", code)
        Next
        Assert.Contains("_driveFeed = ExchangeDevicesFeed.CreateDefault()", CodeOnly(Source("Resources/ExchangeDevicesPageBackend.vb")))
        ' the one remaining use of the agent's road is the older resources that no entry claims, and it is named in one place
        Dim users As New List(Of String)
        For Each f As String In Directory.GetFiles(Path.Combine(Root(), "src"), "*.vb", SearchOption.AllDirectories)
            If f.Contains(Path.DirectorySeparatorChar & "obj" & Path.DirectorySeparatorChar) OrElse f.Contains(Path.DirectorySeparatorChar & "bin" & Path.DirectorySeparatorChar) Then Continue For
            If CodeOnly(File.ReadAllText(f)).Contains("ExchangeSync.CreateDefault") Then users.Add(Path.GetFileName(f))
        Next
        Assert.Equal({"ExchangeViewerEntries.vb"}, users.Distinct().OrderBy(Function(n) n).ToArray())
    End Sub

    <Fact>
    Public Sub Only_the_entries_own_files_open_a_session_for_an_entry()
        Dim allowed As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
            "ManagerExchangePlaces.vb", "ManagerExchangeAccess.vb", "ManagerProviderOpener.vb",
            "ExchangeDevicesPageBackend.vb", "ExchangeConsumerPortsFactory.vb", "ExternalControlViewerHost.vb", "ResourceCommit.vb",
            "ExchangeViewerEntries.vb", "ExchangeEntrySession.vb", "ExchangeConsumer.vb",
            "ExchangeConnectFlow.vb", "ExchangeEntries.vb", "ExchangeTunnel.vb", "HostingProbesLive.vb", "ExchangeEntryApi.vb", "ExchangeDevices.vb", "ExchangeEntryText.vb",
            "ViewerExchangeObserve.vb", ' exchange status CLI observe reads ExchangeEntryStore.CreateDefault().Load() behind ExchangeFeatures.IsEnabled() without opening a session
            "ViewerExchangeAccountCli.vb", ' local exchange sign-in/sign-out CLI implementation (FMSWIN-0876)
            "ViewerSetupCli.vb", ' local exchange setup CLI implementation (FMSWIN-0876)
            "Main_Form.AppCommands.vb", ' local exchange sign-in/sign-out/setup CLI verbs (FMSWIN-0876)
            "ViewerCircleRuntime.vb", ' viewer's own personal-circle runtime under src/Resources/ behind ExchangeFeatures.IsEnabled() (FMSWIN-1318)
            "ExchangeKitClient.vb", ' Sza.ExchangeKit library entry store host (FMSWIN-0900)
            "ExchangeKitCircle.vb", ' Sza.ExchangeKit library circle entry validation (FMSWIN-1289)
            "ExchangeKitCommands.vb", ' Sza.ExchangeKit library command host asks whether a device's personal circle is active (FMSWIN-1498)
            "ExchangeAccountMismatch.vb"} ' dormant read-only account mismatch detector (FMSWIN-1506)
        For Each f As String In Directory.GetFiles(Path.Combine(Root(), "src"), "*.vb", SearchOption.AllDirectories)
            If f.Contains(Path.DirectorySeparatorChar & "obj" & Path.DirectorySeparatorChar) OrElse f.Contains(Path.DirectorySeparatorChar & "bin" & Path.DirectorySeparatorChar) Then Continue For
            If f.Contains(Path.DirectorySeparatorChar & "FastMediaSorterCompanion" & Path.DirectorySeparatorChar) Then Continue For
            Dim code As String = CodeOnly(File.ReadAllText(f))
            If Regex.IsMatch(code, "ExchangeEntryHub\b|ExchangeEntryStore\b|ExchangeConsumer\.|ExchangeViewerHub\b|ExchangeFollowSync\b") Then
                Dim name As String = Path.GetFileName(f)
                ' the main window opens the dialog and picks the sync of an attached resource
                If name = "Main_Form.ResourceOpen.vb" OrElse name = "ResourceRegistry.vb" Then Continue For
                Assert.True(allowed.Contains(name), name & " reaches the entries' library outside the entries' own files")
            End If
        Next
    End Sub

    ' ---------------------------------------------------------------- rule 11

    <Fact>
    Public Sub No_log_call_of_an_entry_file_takes_a_server_a_login_a_fingerprint_a_token_or_an_id()
        Dim forbidden As New Regex("(?i)(\.server\b|\.login\b|login\b|fingerprint|\bpin\b|token|password|deviceid|\.endpoint|\.host\b|inputbox|loginbox)")
        Dim files As String() = {"Resources/ExchangeDevicesPageBackend.vb", "Resources/ExchangeEntryApi.vb", "Resources/ExchangeViewerEntries.vb",
                                 "Exchange/ExchangeEntrySession.vb", "Exchange/ExchangeConsumer.vb", "Exchange/ExchangeConnectFlow.vb", "Exchange/ExchangeEntries.vb"}
        Dim problems As New List(Of String)
        For Each f As String In files
            Dim lines As String() = Source(f).Split({vbLf}, StringSplitOptions.None)
            For i As Integer = 0 To lines.Length - 1
                Dim line As String = lines(i)
                If line.TrimStart().StartsWith("'", StringComparison.Ordinal) Then Continue For
                If Not (line.Contains("AppFileLogger.") OrElse line.Contains("Log.Invoke(") OrElse line.Contains(".Log(")) Then Continue For
                ' a statement may continue on the next lines
                Dim statement As String = line
                Dim j As Integer = i
                While statement.TrimEnd().EndsWith("_", StringComparison.Ordinal) OrElse statement.TrimEnd().EndsWith("&", StringComparison.Ordinal)
                    j += 1
                    If j >= lines.Length Then Exit While
                    statement &= lines(j)
                End While
                ' the text between the quotes is a fixed sentence; only what is concatenated in can carry a value
                Dim inCode As String = Regex.Replace(Regex.Replace(statement, """(?:[^""]|"""")*""", """"""), "ExchangeIds\.ForLog\([^)]*\)", "")
                If forbidden.IsMatch(inCode) Then problems.Add(f & ":" & (i + 1).ToString() & "  " & line.Trim())
            Next
        Next
        Assert.True(problems.Count = 0, "a log call that may carry a server, a login, a fingerprint, a token or an id:" & vbLf & String.Join(vbLf, problems))
    End Sub

    <Fact>
    Public Sub The_support_bundle_reports_numbers_of_entries_and_never_what_they_hold()
        Dim facts As New HostingReport.ClientFacts With {.Entries = 3, .WithToken = 2, .AutoAttach = 1}
        Dim text As String = HostingReport.DescribeClients(facts)
        Assert.Equal("3 (tokens present: 2; attaching new folders by themselves: 1)", text)
        Assert.Equal("none", HostingReport.DescribeClients(New HostingReport.ClientFacts()))
        ' the probe reads counts only: its body names no server, login, fingerprint or id
        Dim live As String = CodeOnly(Source("Support/HostingProbesLive.vb"))
        Dim at As Integer = live.IndexOf("Friend Function ReadClients()", StringComparison.Ordinal)
        Assert.True(at > 0)
        Dim body As String = live.Substring(at, live.IndexOf("End Function", at, StringComparison.Ordinal) - at)
        Assert.DoesNotMatch("(?i)\.(server|login|pin|deviceid|name)\b", body)
    End Sub

    ' ---------------------------------------------------------------- dual mode

    <Fact>
    Public Sub A_machine_with_no_entry_reads_creates_and_connects_to_nothing()
        Dim settings As New ExchangeStoresTests.MemorySettings()
        Dim root As String = Path.Combine(Path.GetTempPath(), "fms-noentry-" & Guid.NewGuid().ToString("N"))
        Dim store As New ExchangeEntryStore(settings, root, Nothing)
        Assert.Empty(store.Load())
        Assert.Equal(0, store.Count())
        Assert.Null(store.Find(ExchangeEntryStore.NewEntryId()))
        Assert.Null(store.FindByIdentity("203.0.113.5:22022", "alice"))
        Assert.False(store.Remove(ExchangeEntryStore.NewEntryId()))
        Assert.Equal(0, settings.Writes)
        Assert.False(Directory.Exists(root))
        Using hub As New ExchangeEntryHub(New ExchangeConsumerPorts With {.Entries = store})
            Assert.Null(hub.SessionFor(Nothing))
        End Using
        Assert.Equal(0, settings.Writes)
    End Sub

    <Fact>
    Public Sub The_value_the_entries_own_is_listed_so_a_dormant_run_can_assert_it_wrote_none_and_it_is_not_in_the_log_package()
        Assert.Equal({ExchangeEntryStore.ValueName, ExchangeEntryStore.RetiredDeviceIdsValueName, ExchangeEntryStore.LocalJoinDeclinedValueName}, ExchangeEntryStore.AllNames)
        Dim logPackage As String = Source("Support/LogPackage.vb")
        Assert.DoesNotContain(ExchangeEntryStore.ValueName, logPackage)
        Assert.DoesNotContain(ExchangeEntryStore.RetiredDeviceIdsValueName, logPackage)
        Assert.DoesNotContain(ExchangeEntryStore.LocalJoinDeclinedValueName, logPackage)
        Assert.DoesNotContain("Exchange_", logPackage.Substring(Math.Max(0, logPackage.IndexOf("SafeSettingNames", StringComparison.Ordinal))).Split({"End"}, StringSplitOptions.None)(0))
    End Sub

End Class
#End If
