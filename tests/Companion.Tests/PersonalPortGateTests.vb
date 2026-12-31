Option Strict On

Imports System.IO
Imports System.Text.RegularExpressions
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' REMOTE-CONTROL 0.29 rule 34 (Q3) and canon invariant 11: installer prepares the program-scoped
''' firewall rule without opening any listening port or enabling sharing before linking; once linked
''' in personal mode, Share Manager uses direct LAN without UAC when the rule is ready and falls back
''' transparently to exchange relay when it is absent or blocked.
''' </summary>
Public Class PersonalPortGateTests

    Private Shared Function InstallerFile(name As String) As String
        Return File.ReadAllText(Path.Combine(ExchangeTestSupport.RepoRoot(), "publishing", "installer", name))
    End Function

    ' --- ServerFeatures pure policy -----------------------------------------------------------

    <Fact>
    Public Sub Prepared_marker_alone_never_enables_sharing_before_link()
        ' Canon invariant 11: EvaluateEnabled intentionally has no firewall-prepared input.
        Assert.False(ServerFeatures.EvaluateEnabled(True, False, False, False, False, False))
        Assert.Equal(ServerFeatures.ServerHostMode.None, ServerFeatures.EvaluateHostMode(False, False, False, False, False))
        Assert.Equal(ServerFeatures.PersonalListeningPath.Dormant, ServerFeatures.EvaluatePersonalListeningPath(True, True, False, True))
        Assert.False(ServerFeatures.FirewallPreparedMarkerPath().Equals(ServerFeatures.MarkerPath(), StringComparison.OrdinalIgnoreCase))
        Assert.EndsWith("companion" & Path.DirectorySeparatorChar & "firewall-prepared.marker",
                        ServerFeatures.FirewallPreparedMarkerPath(), StringComparison.OrdinalIgnoreCase)
    End Sub

    <Fact>
    Public Sub Personal_circle_requires_personal_mode_non_guest_and_valid_state()
        Assert.False(ServerFeatures.EvaluatePersonalCircleActive(RemoteControlAccessMode.Strict, False, True))
        Assert.False(ServerFeatures.EvaluatePersonalCircleActive(RemoteControlAccessMode.Personal, True, True))
        Assert.False(ServerFeatures.EvaluatePersonalCircleActive(RemoteControlAccessMode.Personal, False, False))
        Assert.True(ServerFeatures.EvaluatePersonalCircleActive(RemoteControlAccessMode.Personal, False, True))
    End Sub

    <Fact>
    Public Sub Personal_mode_picks_direct_lan_or_relay_fallback_after_link()
        Assert.Equal(ServerFeatures.PersonalListeningPath.DirectLan,
                     ServerFeatures.EvaluatePersonalListeningPath(True, True, True, True))
        Assert.Equal(ServerFeatures.PersonalListeningPath.RelayFallback,
                     ServerFeatures.EvaluatePersonalListeningPath(True, True, True, False))
        Assert.Equal(ServerFeatures.PersonalListeningPath.Dormant,
                     ServerFeatures.EvaluatePersonalListeningPath(False, True, True, True))
        Assert.Equal(ServerFeatures.PersonalListeningPath.Dormant,
                     ServerFeatures.EvaluatePersonalListeningPath(True, False, True, True))
    End Sub

    <Fact>
    Public Sub Upgrade_safety_preserves_strict_enabled_and_withdraw_rules()
        Assert.True(ServerFeatures.EvaluateEnabled(True, False, False, True, False, False))
        Assert.True(ServerFeatures.EvaluateEnabled(True, False, False, False, True, False))
        Assert.True(ServerFeatures.EvaluateEnabled(True, False, True, False, False, False))
        Assert.True(ServerFeatures.EvaluateEnabled(True, True, False, False, False, False))
        Assert.True(ServerFeatures.EvaluateEnabled(True, False, False, False, False, True))
        Assert.Equal(ServerFeatures.ServerHostMode.SystemService, ServerFeatures.EvaluateHostMode(True, False, False, False, True))
        Assert.Equal(ServerFeatures.ServerHostMode.UserSession, ServerFeatures.EvaluateHostMode(False, False, False, False, True))
        Assert.True(ServerFeatures.EvaluateCanWithdraw(False, False, True, False))
        Assert.True(ServerFeatures.EvaluateCanWithdraw(False, False, False, True))
        Assert.False(ServerFeatures.EvaluateCanWithdraw(False, False, False, False))
        Assert.False(ServerFeatures.EvaluateCanWithdraw(True, False, True, True))
        Assert.False(ServerFeatures.EvaluateCanWithdraw(False, True, True, True))
    End Sub

    ' --- ShareController personal-mode gate and relay fallback --------------------------------

    <Fact>
    Public Sub ShareController_gates_worker_activation_and_peer_admission()
        Assert.False(ShareController.MayActivateWorker(False, False))
        Assert.True(ShareController.MayActivateWorker(True, False))
        Assert.True(ShareController.MayActivateWorker(False, True))

        Assert.True(ShareController.ShouldAdmitPersonalPeer(True, ExchangeCircleMemberStatus.Verified, False))
        Assert.False(ShareController.ShouldAdmitPersonalPeer(False, ExchangeCircleMemberStatus.Verified, False))
        Assert.False(ShareController.ShouldAdmitPersonalPeer(True, ExchangeCircleMemberStatus.Verified, True))

        For Each status As ExchangeCircleMemberStatus In [Enum].GetValues(GetType(ExchangeCircleMemberStatus))
            If status = ExchangeCircleMemberStatus.Verified Then Continue For
            Assert.False(ShareController.ShouldAdmitPersonalPeer(True, status, False))
        Next
    End Sub

    <Fact>
    Public Sub DecidePersonalPath_and_ReconcilePersonalPathAfterBind_avoid_uac_and_fall_back()
        Dim dormant As ShareController.PersonalPathActivation = ShareController.DecidePersonalPath(True, False, True, PortVerdict.Open)
        Assert.Equal(ServerFeatures.PersonalListeningPath.Dormant, dormant.Path)
        Assert.False(dormant.DirectLanReady)
        Assert.False(dormant.UsesRelayFallback)

        Dim direct As ShareController.PersonalPathActivation = ShareController.DecidePersonalPath(True, True, True, PortVerdict.Open)
        Assert.Equal(ServerFeatures.PersonalListeningPath.DirectLan, direct.Path)
        Assert.True(direct.DirectLanReady)
        Assert.False(direct.UsesRelayFallback)

        Dim relay As ShareController.PersonalPathActivation = ShareController.DecidePersonalPath(True, True, False, PortVerdict.Blocked)
        Assert.Equal(ServerFeatures.PersonalListeningPath.RelayFallback, relay.Path)
        Assert.False(relay.DirectLanReady)
        Assert.True(relay.UsesRelayFallback)

        Dim liveStatus As New WorkerStatus With {.Running = True, .ListenPort = 12345}
        direct.Status = liveStatus
        direct.ErrorText = "note"
        Dim downgraded As ShareController.PersonalPathActivation = ShareController.ReconcilePersonalPathAfterBind(direct, PortVerdict.Blocked)
        Assert.Equal(ServerFeatures.PersonalListeningPath.RelayFallback, downgraded.Path)
        Assert.False(downgraded.DirectLanReady)
        Assert.True(downgraded.UsesRelayFallback)
        Assert.Equal(PortVerdict.Blocked, downgraded.FirewallVerdict)
        Assert.Same(liveStatus, downgraded.Status)
        Assert.Equal("note", downgraded.ErrorText)
    End Sub

    <Fact>
    Public Sub ShareController_never_calls_elevation_or_runas()
        Dim code As String = ExchangeTestSupport.CodeOnly(ExchangeTestSupport.ReadSource("Core\ShareController.vb"))
        Assert.DoesNotContain("EnableViaElevation", code)
        Assert.DoesNotContain("runas", code, StringComparison.OrdinalIgnoreCase)
    End Sub

    ' --- static installer checks --------------------------------------------------------------

    <Fact>
    Public Sub EnableShareServer_script_supports_PrepareOnly_and_cleans_both_markers()
        Dim script As String = InstallerFile("enable-share-server.ps1")
        Assert.Contains("[switch]$PrepareOnly", script)
        Assert.Contains("firewall-prepared.marker", script)
        Assert.Contains("if ($PrepareOnly)", script)
        Assert.Contains("delete rule name=all program=", script)
        ' The non-Disable branch must never write server-features.enabled.
        Dim splitIdx As Integer = script.IndexOf("} else {", StringComparison.Ordinal)
        Assert.True(splitIdx > 0)
        Dim enableBranch As String = script.Substring(0, splitIdx)
        Assert.DoesNotContain("WriteAllText($marker", enableBranch)
        Assert.DoesNotContain("Set-Content", enableBranch)
        Assert.DoesNotContain("Add-Content", enableBranch)
        Assert.DoesNotContain("Out-File", enableBranch)
        ' The Disable branch removes both markers.
        Dim disableBranch As String = script.Substring(splitIdx)
        Assert.Contains("$EnabledMarkerName", disableBranch)
        Assert.Contains("$PreparedMarkerName", disableBranch)
    End Sub

    <Fact>
    Public Sub Inno_installers_preserve_frozen_anchors_and_prepare_without_opening_ports()
        Dim userIss As String = InstallerFile("FastMediaSorter.iss")
        Dim serverIss As String = InstallerFile("FastMediaSorterServer.iss")

        ' Frozen User anchors
        Assert.Contains("AppId={{7371E7F1-B8A8-4786-8173-5F5B2B6E6AC9}", userIss)
        Assert.Contains("UninstallDisplayName={#AppNameArp} {#Version}", userIss)
        Assert.Contains("DefaultDirName={autopf}\FastMediaSorter_LITE", userIss)
        Assert.Contains("OutputBaseFilename=FastMediaSorter-{#Version}-windows-x64-setup", userIss)
        Assert.DoesNotContain("AppMutex=FastMediaSorterCompanionSingleInstanceMutex", userIss)

        ' Frozen Server anchors
        Assert.Contains("AppId={{A9F3C61B-4D2E-4F58-9C7A-1E6B0D3F82A4}", serverIss)
        Assert.Contains("UninstallDisplayName={#AppNameArp} {#Version}", serverIss)
        Assert.Contains("DefaultDirName={autopf}\FastMediaSorter_Server", serverIss)
        Assert.Contains("OutputBaseFilename=FastMediaSorter-{#Version}-windows-x64-server-setup", serverIss)
        Assert.DoesNotContain("AppMutex=FastMediaSorterCompanionSingleInstanceMutex", serverIss)

        ' UninstallDelete cleans firewall-prepared.marker in both scripts.
        Assert.Contains("Type: files; Name: ""{app}\companion\firewall-prepared.marker""", userIss)
        Assert.Contains("Type: files; Name: ""{app}\companion\firewall-prepared.marker""", serverIss)

        ' Prepare-only branch in FastMediaSorter.iss must not write server-features.enabled.
        Dim prepareBranch As Match = Regex.Match(userIss, "(?s)else if \(CurStep = ssPostInstall\) and ShouldPrepareServerFirewallRule then\s*begin(.*?)end;")
        Assert.True(prepareBranch.Success)
        Assert.DoesNotContain("WriteServerFeaturesMarker", prepareBranch.Groups(1).Value)
        Assert.DoesNotContain("LaunchShareManager", prepareBranch.Groups(1).Value)
        Assert.Contains("WriteFirewallPreparedMarker", prepareBranch.Groups(1).Value)

        ' Server installer prepares installed worker rule without writing server-features.enabled.
        Dim serverPrepare As Match = Regex.Match(serverIss, "(?s)procedure PrepareInstalledWorkerFirewallRule;.*?begin(.*?)end;")
        Assert.True(serverPrepare.Success)
        Dim serverPrepareCode As String = Regex.Replace(serverPrepare.Groups(1).Value, "(?s)\{[^}]*\}", "")
        Assert.DoesNotContain("server-features.enabled", serverPrepareCode)
        Assert.Contains("firewall-prepared.marker", serverPrepareCode)
        Assert.Contains("delete rule name=all program=", serverPrepareCode)
    End Sub

    <Fact>
    Public Sub Elevated_firewall_prep_covers_tcp_and_udp_for_share_or_scheduled()
        Dim userIss As String = InstallerFile("FastMediaSorter.iss")
        Dim serverIss As String = InstallerFile("FastMediaSorterServer.iss")
        Dim enablePs1 As String = InstallerFile("enable-share-server.ps1")

        Assert.Contains("IsAdmin or IsAdminInstallMode", userIss)
        Assert.Contains("WizardIsComponentSelected('share') or WizardIsComponentSelected('scheduled')", userIss)
        Assert.Contains("protocol=TCP profile=domain,private,public enable=yes", userIss)
        Assert.Contains("protocol=UDP profile=domain,private,public enable=yes", userIss)

        Assert.Contains("protocol=TCP profile=domain,private,public enable=yes", serverIss)
        Assert.Contains("protocol=UDP profile=domain,private,public enable=yes", serverIss)

        Assert.Contains("protocol=TCP profile=domain,private,public enable=yes", enablePs1)
        Assert.Contains("protocol=UDP profile=domain,private,public enable=yes", enablePs1)
    End Sub

End Class
