Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports FastMediaSorterCompanion
Imports Sza.AppCommandsKit
Imports Xunit

''' <summary>
''' Pure facts for slice 10-A3 (<see cref="ShareLanding"/>): every row of the 15-intent table of
''' structure/sm-shell.md 8.2, the substitutes of rule R3, the two answers <c>NotInstalled</c> and
''' <c>NotDrawn</c>, the refusal of <c>show --page</c> (8.3 c) and the drafts rule R5 (section 1.6 moment 3).
''' No window, no registry, no process.
''' </summary>
Public Class ShareLandingTests

    Private Const SampleFolder As String = "D:\Photos\Trip"
    Private Const SamplePath As String = "D:\Video\film.mkv"
    Private Const SampleReason As String = "The broadcasts service does not answer."

    ''' <summary>Every part installed, the gate open, signed in, live and broadcasts offered, the local
    ''' exchange server present, no remote gate.</summary>
    Private Shared Function Everything() As LandingFacts
        Dim facts As New LandingFacts With {
            .GateOpen = True,
            .SignedIn = True,
            .LiveOffered = True,
            .BroadcastsDrawn = True,
            .LocalServer = True}
        For Each part As String In {ShareLanding.PartSharing, ShareLanding.PartFileDo, ShareLanding.PartService,
                                    ShareLanding.PartScheduling, ShareLanding.PartExchangeAccount}
            facts.Installed.Add(part)
        Next
        Return facts
    End Function

    Private Shared Function GateShut() As LandingFacts
        Dim facts As LandingFacts = Everything()
        facts.GateOpen = False
        Return facts
    End Function

    Private Shared Function Without(facts As LandingFacts, ParamArray parts As String()) As LandingFacts
        For Each part As String In parts
            facts.Installed.Remove(part)
        Next
        Return facts
    End Function

    Private Shared Function Land(intent As LandingIntent, source As LandingSource, facts As LandingFacts) As Landing
        Return ShareLanding.Resolve(New LandingRequest(intent, source), facts)
    End Function

    Private Shared Function ShowPage(pageId As String, source As LandingSource, facts As LandingFacts) As Landing
        Return ShareLanding.Resolve(New LandingRequest(LandingIntent.Page, source) With {.PageId = pageId}, facts)
    End Function

    Private Shared Sub AssertOn(landing As Landing, window As LandingWindow, nodeId As String,
                                Optional groupId As String = "", Optional answer As LandingAnswer = LandingAnswer.None)
        Assert.Equal(window, landing.Window)
        Assert.Equal(nodeId, landing.NodeId)
        Assert.Equal(groupId, landing.GroupId)
        Assert.Equal(answer, landing.Answer)
    End Sub

    ''' <summary>No window is raised; only the answer goes back.</summary>
    Private Shared Sub AssertNoWindow(landing As Landing, answer As LandingAnswer)
        Assert.Equal(LandingWindow.None, landing.Window)
        Assert.Equal("", landing.NodeId)
        Assert.Equal(LandingDialog.None, landing.Dialog)
        Assert.Equal(answer, landing.Answer)
        Assert.False(landing.WriteLanded)
    End Sub

    ' --- 8.2 rows 1-2: Overview, Page ----------------------------------------------------------------

    <Fact>
    Public Sub Row01_Overview_always_opens_overview_and_greets_only_when_the_first_start_is_due()
        For Each source As LandingSource In {LandingSource.Tray, LandingSource.Verb, LandingSource.Marker, LandingSource.Viewer}
            Dim facts As LandingFacts = Everything()
            facts.LastSettingsPage = "network"          ' R2: only the intent Settings reads the stored page
            Dim plain As Landing = Land(LandingIntent.Overview, source, facts)
            AssertOn(plain, LandingWindow.W1, "overview")
            Assert.False(plain.WriteLanded)
            Assert.False(plain.Substituted)
            Assert.Equal("share-main", plain.WindowId)

            facts.FirstStartDue = True
            Dim greeting As Landing = Land(LandingIntent.Overview, source, facts)
            AssertOn(greeting, LandingWindow.W1, "overview")
            Assert.True(greeting.WriteLanded)
        Next
        ' overview is always drawn, with the gate shut and without Sharing too.
        AssertOn(Land(LandingIntent.Overview, LandingSource.Tray, Without(GateShut(), ShareLanding.PartSharing)),
                 LandingWindow.W1, "overview")
    End Sub

    <Fact>
    Public Sub Row02_Page_opens_every_drawn_page_on_its_own_window_and_never_writes_landed()
        Dim facts As LandingFacts = Everything()
        facts.RemoteGate = True
        facts.FirstStartDue = True
        For Each id As String In ShareLanding.PageIds
            If id.StartsWith("jump-", StringComparison.Ordinal) Then Continue For
            Dim landing As Landing = ShowPage(id, LandingSource.Verb, facts)
            Assert.Equal(ShareLanding.WindowOf(id), landing.Window)
            Assert.Equal(id, landing.NodeId)
            Assert.Equal(LandingAnswer.None, landing.Answer)
            Assert.False(landing.WriteLanded, id)
            Assert.False(landing.Substituted, id)
        Next
    End Sub

    <Fact>
    Public Sub Row02_Page_accepts_the_29_spellings_and_a_jump_id_lands_on_the_window_it_points_to()
        Dim ids As IReadOnlyList(Of String) = ShareLanding.PageIds
        Assert.Equal(29, ids.Count)
        Assert.Equal(29, ids.Distinct(StringComparer.Ordinal).Count())
        Assert.Equal(15, ids.Where(Function(id) ShareLanding.WindowOf(id) = LandingWindow.W1).Count())
        Assert.Equal(2, ids.Where(Function(id) ShareLanding.WindowOf(id) = LandingWindow.W2).Count())
        Assert.Equal(1, ids.Where(Function(id) ShareLanding.WindowOf(id) = LandingWindow.W4).Count())
        Assert.Equal(1, ids.Where(Function(id) ShareLanding.WindowOf(id) = LandingWindow.W5).Count())
        Assert.Equal(7, ids.Where(Function(id) ShareLanding.WindowOf(id) = LandingWindow.W3).Count())
        Assert.Equal(3, ids.Where(Function(id) ShareLanding.WindowOf(id) = LandingWindow.None).Count())
        Assert.All(ids, Sub(id) Assert.Equal(id.ToLowerInvariant(), id))

        AssertOn(ShowPage("jump-scheduled", LandingSource.Verb, Everything()), LandingWindow.W2, "scheduled")
        AssertOn(ShowPage("jump-exchange", LandingSource.Verb, Everything()), LandingWindow.W3, "exchange")
        AssertOn(ShowPage("jump-main", LandingSource.Verb, Everything()), LandingWindow.W1, "overview")
        Dim remoteOnly As LandingFacts = Everything()
        remoteOnly.LocalServer = False
        remoteOnly.RemoteGate = True
        AssertOn(ShowPage("jump-exchange", LandingSource.Verb, remoteOnly), LandingWindow.W3, "remote-exchange")
    End Sub

    <Fact>
    Public Sub Row02_Page_is_refused_without_a_window_and_names_NotDrawn_or_NotInstalled_by_cause()
        ' In this install but not drawn now (the gate, an offer, the remote gate): NotDrawn.
        AssertNoWindow(ShowPage("phone", LandingSource.Verb, GateShut()), LandingAnswer.NotDrawn)
        AssertNoWindow(ShowPage("network", LandingSource.Verb, GateShut()), LandingAnswer.NotDrawn)
        Dim noLive As LandingFacts = Everything()
        noLive.LiveOffered = False
        AssertNoWindow(ShowPage("live", LandingSource.Verb, noLive), LandingAnswer.NotDrawn)
        AssertNoWindow(ShowPage("remote-exchange", LandingSource.Verb, Everything()), LandingAnswer.NotDrawn)

        ' Not in this install: NotInstalled.
        AssertNoWindow(ShowPage("disks", LandingSource.Verb, Without(Everything(), ShareLanding.PartFileDo)), LandingAnswer.NotInstalled)
        AssertNoWindow(ShowPage("folders", LandingSource.Verb, Without(Everything(), ShareLanding.PartSharing)), LandingAnswer.NotInstalled)
        AssertNoWindow(ShowPage("offered-screen", LandingSource.Verb, Without(Everything(), ShareLanding.PartSharing)), LandingAnswer.NotInstalled)
        AssertNoWindow(ShowPage("scheduled", LandingSource.Verb, Without(Everything(), ShareLanding.PartScheduling)), LandingAnswer.NotInstalled)
        AssertNoWindow(ShowPage("jump-scheduled", LandingSource.Verb, Without(Everything(), ShareLanding.PartScheduling)), LandingAnswer.NotInstalled)
        Dim noServer As LandingFacts = Everything()
        noServer.LocalServer = False
        AssertNoWindow(ShowPage("exchange", LandingSource.Verb, noServer), LandingAnswer.NotInstalled)
        AssertNoWindow(ShowPage("jump-exchange", LandingSource.Verb, noServer), LandingAnswer.NotInstalled)
    End Sub

    <Fact>
    Public Sub Row02_Page_from_a_cold_start_lands_on_overview_with_the_answer()
        Dim landing As Landing = ShowPage("phone", LandingSource.ColdStart, GateShut())
        AssertOn(landing, LandingWindow.W1, "overview", answer:=LandingAnswer.NotDrawn)
        Assert.True(landing.Substituted)
        AssertOn(ShowPage("scheduled", LandingSource.ColdStart, Everything()), LandingWindow.W2, "scheduled")
        Dim offered As Landing = ShowPage("offered-screen", LandingSource.ColdStart, GateShut())
        AssertOn(offered, LandingWindow.W5, "offered-screen")
        Assert.Equal("offered-screen", offered.WindowId)
        AssertOn(ShowPage("offered-screen", LandingSource.ColdStart, Without(Everything(), ShareLanding.PartSharing)),
                 LandingWindow.W1, "overview", answer:=LandingAnswer.NotInstalled)
    End Sub

    <Fact>
    Public Sub Row02_Offered_screen_opens_W5_even_when_signed_out_or_with_gate_shut()
        Dim signedOutAndShut As LandingFacts = GateShut()
        signedOutAndShut.SignedIn = False
        signedOutAndShut.DriveSignedIn = False
        Dim landing As Landing = ShowPage("offered-screen", LandingSource.Verb, signedOutAndShut)
        AssertOn(landing, LandingWindow.W5, "offered-screen")
        Assert.Equal("offered-screen", landing.WindowId)
        Assert.False(landing.Substituted)

        ' Without PartSharing, a non-verb source falls back to overview with NotInstalled.
        AssertOn(ShowPage("offered-screen", LandingSource.Marker, Without(Everything(), ShareLanding.PartSharing)),
                 LandingWindow.W1, "overview", answer:=LandingAnswer.NotInstalled)
    End Sub

    ' --- 8.2 rows 3-6: Share, Folder, AddResource, AddResourceCamera --------------------------------

    <Fact>
    Public Sub Row03_Share_opens_the_phone_code_or_folders_while_the_gate_is_shut()
        Dim landing As Landing = Land(LandingIntent.Share, LandingSource.Tray, Everything())
        AssertOn(landing, LandingWindow.W1, "phone", "code")
        Assert.False(landing.Substituted)

        Dim gate As Landing = Land(LandingIntent.Share, LandingSource.Tray, GateShut())
        AssertOn(gate, LandingWindow.W1, "folders")             ' its gate state says why: no notice
        Assert.True(gate.Substituted)

        AssertOn(Land(LandingIntent.Share, LandingSource.Tray, Without(Everything(), ShareLanding.PartSharing)),
                 LandingWindow.W1, "overview", answer:=LandingAnswer.NotInstalled)
    End Sub

    <Fact>
    Public Sub Row04_Folder_proposes_the_folder_over_folders_or_selects_a_shared_one()
        For Each source As LandingSource In {LandingSource.Marker, LandingSource.Verb, LandingSource.Viewer, LandingSource.ColdStart}
            Dim proposal As Landing = ShareLanding.Resolve(
                New LandingRequest(LandingIntent.Folder, source) With {.Folder = SampleFolder}, Everything())
            AssertOn(proposal, LandingWindow.W1, "folders")
            Assert.Equal(LandingDialog.FolderProposal, proposal.Dialog)
            Assert.Equal(SampleFolder, proposal.DialogArg)
            Assert.Equal("", proposal.SelectRow)
        Next

        Dim sharedFolder As LandingFacts = Everything()
        sharedFolder.AlreadyShared = True
        Dim selected As Landing = ShareLanding.Resolve(
            New LandingRequest(LandingIntent.Folder, LandingSource.Marker) With {.Folder = SampleFolder}, sharedFolder)
        AssertOn(selected, LandingWindow.W1, "folders")
        Assert.Equal(LandingDialog.None, selected.Dialog)
        Assert.Equal(SampleFolder, selected.SelectRow)
    End Sub

    <Fact>
    Public Sub Row04_Folder_with_the_gate_shut_asks_nothing_and_without_Sharing_answers_NotInstalled()
        Dim gate As Landing = ShareLanding.Resolve(
            New LandingRequest(LandingIntent.Folder, LandingSource.Marker) With {.Folder = SampleFolder}, GateShut())
        AssertOn(gate, LandingWindow.W1, "folders")
        Assert.Equal(LandingDialog.None, gate.Dialog)           ' the proposal waits in its queue
        Assert.Equal("", gate.DialogArg)

        Dim noSharing As LandingFacts = Without(Everything(), ShareLanding.PartSharing)
        AssertOn(ShareLanding.Resolve(New LandingRequest(LandingIntent.Folder, LandingSource.Marker) With {.Folder = SampleFolder}, noSharing),
                 LandingWindow.W1, "overview", answer:=LandingAnswer.NotInstalled)
        ' A verb is answered, never given a window, for a part this install does not have.
        AssertNoWindow(ShareLanding.Resolve(New LandingRequest(LandingIntent.Folder, LandingSource.Verb) With {.Folder = SampleFolder}, noSharing),
                       LandingAnswer.NotInstalled)
    End Sub

    <Fact>
    Public Sub Row05_AddResource_opens_the_add_dialog_over_folders_and_none_while_the_gate_is_shut()
        Dim landing As Landing = Land(LandingIntent.AddResource, LandingSource.Marker, Everything())
        AssertOn(landing, LandingWindow.W1, "folders")
        Assert.Equal(LandingDialog.ResourceAdd, landing.Dialog)

        Dim gate As Landing = Land(LandingIntent.AddResource, LandingSource.Marker, GateShut())
        AssertOn(gate, LandingWindow.W1, "folders")
        Assert.Equal(LandingDialog.None, gate.Dialog)

        AssertOn(Land(LandingIntent.AddResource, LandingSource.Marker, Without(Everything(), ShareLanding.PartSharing)),
                 LandingWindow.W1, "overview", answer:=LandingAnswer.NotInstalled)
    End Sub

    <Fact>
    Public Sub Row06_AddResourceCamera_opens_the_camera_scan_over_the_phone_intake_or_over_folders()
        Dim landing As Landing = Land(LandingIntent.AddResourceCamera, LandingSource.Marker, Everything())
        AssertOn(landing, LandingWindow.W1, "phone", "intake")
        Assert.Equal(LandingDialog.CameraScan, landing.Dialog)

        Dim gate As Landing = Land(LandingIntent.AddResourceCamera, LandingSource.Marker, GateShut())
        AssertOn(gate, LandingWindow.W1, "folders")
        Assert.Equal(LandingDialog.CameraScan, gate.Dialog)     ' the scan reads a phone code: no server feature

        AssertOn(Land(LandingIntent.AddResourceCamera, LandingSource.Marker, Without(Everything(), ShareLanding.PartSharing)),
                 LandingWindow.W1, "overview", answer:=LandingAnswer.NotInstalled)
    End Sub

    ' --- 8.2 rows 7-8: Scheduled, ScheduledFolder ------------------------------------------------------

    <Fact>
    Public Sub Row07_Scheduled_opens_the_second_window_and_leaves_the_main_window_alone()
        For Each facts As LandingFacts In {Everything(), GateShut()}
            facts.PendingDraftPage = "network"
            Dim landing As Landing = Land(LandingIntent.Scheduled, LandingSource.Tray, facts)
            AssertOn(landing, LandingWindow.W2, "scheduled")
            Assert.Equal("scheduled-manager", landing.WindowId)
            Assert.Equal("", landing.DraftBadge)
        Next

        Dim absent As LandingFacts = Without(Everything(), ShareLanding.PartScheduling)
        AssertNoWindow(Land(LandingIntent.Scheduled, LandingSource.Tray, absent), LandingAnswer.NotInstalled)
        AssertNoWindow(Land(LandingIntent.Scheduled, LandingSource.Verb, absent), LandingAnswer.NotInstalled)
        AssertNoWindow(Land(LandingIntent.Scheduled, LandingSource.Marker, absent), LandingAnswer.NotInstalled)
        ' The main window asked for a window this install does not have: its overview gets the answer.
        AssertOn(Land(LandingIntent.Scheduled, LandingSource.Window, absent),
                 LandingWindow.W1, "overview", answer:=LandingAnswer.NotInstalled)
    End Sub

    <Fact>
    Public Sub Row08_ScheduledFolder_opens_the_editor_with_the_source_filled()
        Dim landing As Landing = ShareLanding.Resolve(
            New LandingRequest(LandingIntent.ScheduledFolder, LandingSource.Marker) With {.Folder = SampleFolder}, Everything())
        AssertOn(landing, LandingWindow.W2, "scheduled")
        Assert.Equal(LandingDialog.ScheduledEditor, landing.Dialog)
        Assert.Equal(SampleFolder, landing.DialogArg)

        AssertNoWindow(ShareLanding.Resolve(New LandingRequest(LandingIntent.ScheduledFolder, LandingSource.Marker) With {.Folder = SampleFolder},
                                            Without(Everything(), ShareLanding.PartScheduling)),
                       LandingAnswer.NotInstalled)
    End Sub

    ' --- 8.2 rows 9-12: Broadcasts, BroadcastPath, Live, Exchange --------------------------------------

    <Fact>
    Public Sub Row09_Broadcasts_opens_its_page_or_the_overview_with_the_snapshot_reason()
        AssertOn(Land(LandingIntent.Broadcasts, LandingSource.Tray, Everything()), LandingWindow.W1, "broadcasts")

        Dim gate As LandingFacts = GateShut()
        gate.BroadcastsReason = SampleReason
        Dim gateLanding As Landing = Land(LandingIntent.Broadcasts, LandingSource.Tray, gate)
        AssertOn(gateLanding, LandingWindow.W1, "overview", answer:=LandingAnswer.NotDrawn)
        Assert.Equal(SampleReason, gateLanding.Notice)          ' the gate-shut case says why
        Assert.True(gateLanding.Substituted)

        Dim notOffered As LandingFacts = Everything()
        notOffered.BroadcastsDrawn = False
        Dim plain As Landing = Land(LandingIntent.Broadcasts, LandingSource.Verb, notOffered)
        AssertOn(plain, LandingWindow.W1, "overview", answer:=LandingAnswer.NotDrawn)
        Assert.Equal("", plain.Notice)                          ' no reason in the snapshot: the standard sentence

        AssertOn(Land(LandingIntent.Broadcasts, LandingSource.Tray, Without(Everything(), ShareLanding.PartSharing)),
                 LandingWindow.W1, "overview", answer:=LandingAnswer.NotInstalled)
    End Sub

    <Fact>
    Public Sub Row10_BroadcastPath_opens_the_create_dialog_with_the_path_over_broadcasts()
        Dim landing As Landing = ShareLanding.Resolve(
            New LandingRequest(LandingIntent.BroadcastPath, LandingSource.Marker) With {.Path = SamplePath}, Everything())
        AssertOn(landing, LandingWindow.W1, "broadcasts")
        Assert.Equal(LandingDialog.BroadcastCreate, landing.Dialog)
        Assert.Equal(SamplePath, landing.DialogArg)

        Dim gate As LandingFacts = GateShut()
        gate.BroadcastsReason = SampleReason
        Dim notDrawn As Landing = ShareLanding.Resolve(
            New LandingRequest(LandingIntent.BroadcastPath, LandingSource.Marker) With {.Path = SamplePath}, gate)
        AssertOn(notDrawn, LandingWindow.W1, "overview", answer:=LandingAnswer.NotDrawn)
        Assert.Equal(LandingDialog.None, notDrawn.Dialog)
        Assert.Equal(SampleReason, notDrawn.Notice)
    End Sub

    <Fact>
    Public Sub Row11_Live_opens_the_live_page_and_a_stale_call_lands_on_overview()
        AssertOn(Land(LandingIntent.Live, LandingSource.Chip, Everything()), LandingWindow.W1, "live")
        AssertOn(Land(LandingIntent.Live, LandingSource.Tray, GateShut()), LandingWindow.W1, "live")     ' live reads no gate

        Dim notOffered As LandingFacts = Everything()
        notOffered.LiveOffered = False
        AssertOn(Land(LandingIntent.Live, LandingSource.Tray, notOffered),
                 LandingWindow.W1, "overview", answer:=LandingAnswer.NotDrawn)
    End Sub

    <Fact>
    Public Sub Row12_Exchange_opens_the_server_window_on_its_first_drawn_page()
        Dim localServer As Landing = Land(LandingIntent.Exchange, LandingSource.Tray, Everything())
        AssertOn(localServer, LandingWindow.W3, "exchange")
        Assert.Equal("exchange-server", localServer.WindowId)

        Dim remote As LandingFacts = Everything()
        remote.LocalServer = False
        remote.RemoteGate = True
        AssertOn(Land(LandingIntent.Exchange, LandingSource.Tray, remote), LandingWindow.W3, "remote-exchange")

        remote.RemoteGate = False
        AssertOn(Land(LandingIntent.Exchange, LandingSource.Tray, remote),
                 LandingWindow.W1, "overview", answer:=LandingAnswer.NotInstalled)
    End Sub

    ' --- 8.2 rows 13-15: Settings, PlainStart, NoWindow -----------------------------------------------

    <Fact>
    Public Sub Row13_Settings_restores_only_a_drawn_settings_page_else_startup()
        For Each page As String In {"startup", "network", "hosting", "help"}
            Dim facts As LandingFacts = Everything()
            facts.LastSettingsPage = page
            Dim landing As Landing = Land(LandingIntent.Settings, LandingSource.Tray, facts)
            AssertOn(landing, LandingWindow.W1, page)
            Assert.False(landing.Substituted)
        Next

        Dim gate As LandingFacts = GateShut()
        gate.LastSettingsPage = "network"
        Dim shut As Landing = Land(LandingIntent.Settings, LandingSource.Tray, gate)
        AssertOn(shut, LandingWindow.W1, "startup")
        Assert.True(shut.Substituted)

        Dim noService As LandingFacts = Without(Everything(), ShareLanding.PartService)
        noService.LastSettingsPage = "hosting"
        AssertOn(Land(LandingIntent.Settings, LandingSource.Tray, noService), LandingWindow.W1, "startup")

        ' The stored value is the last page of any kind: one that is no settings page is not restored.
        For Each other As String In {"", "folders", "overview", "scheduled"}
            Dim facts As LandingFacts = Everything()
            facts.LastSettingsPage = other
            Dim landing As Landing = Land(LandingIntent.Settings, LandingSource.Tray, facts)
            AssertOn(landing, LandingWindow.W1, "startup")
            Assert.False(landing.Substituted)
        Next
    End Sub

    <Fact>
    Public Sub Row14_PlainStart_greets_once_then_follows_the_startup_setting_then_shows_the_tray_hint()
        Dim due As LandingFacts = Everything()
        due.FirstStartDue = True
        due.OpenWindowAtStart = True
        Dim greeting As Landing = Land(LandingIntent.PlainStart, LandingSource.ColdStart, due)
        AssertOn(greeting, LandingWindow.W1, "overview")
        Assert.True(greeting.WriteLanded)
        Assert.False(greeting.TrayHint)

        Dim atStart As LandingFacts = Everything()
        atStart.OpenWindowAtStart = True
        Dim opened As Landing = Land(LandingIntent.PlainStart, LandingSource.Marker, atStart)
        AssertOn(opened, LandingWindow.W1, "overview")
        Assert.False(opened.WriteLanded)

        Dim hint As Landing = Land(LandingIntent.PlainStart, LandingSource.ColdStart, GateShut())
        AssertNoWindow(hint, LandingAnswer.None)
        Assert.True(hint.TrayHint)

        ' --tray / start --silent: nothing at all, not even the hint, and landed is not written.
        Dim silent As Landing = ShareLanding.Resolve(
            New LandingRequest(LandingIntent.PlainStart, LandingSource.ColdStart) With {.Silent = True}, due)
        AssertNoWindow(silent, LandingAnswer.None)
        Assert.False(silent.TrayHint)
    End Sub

    <Fact>
    Public Sub Row15_NoWindow_lands_nowhere_from_any_source()
        For Each source As LandingSource In [Enum].GetValues(GetType(LandingSource))
            Dim facts As LandingFacts = Everything()
            facts.FirstStartDue = True
            facts.PendingDraftPage = "network"
            Dim landing As Landing = Land(LandingIntent.NoWindow, source, facts)
            AssertNoWindow(landing, LandingAnswer.None)
            Assert.False(landing.TrayHint)
            Assert.Equal("", landing.WindowId)
            Assert.Equal("", landing.DraftBadge)
        Next
    End Sub

    ' --- rules R1, R3, R4, R5, R8 -------------------------------------------------------------------------

    <Fact>
    Public Sub R3_a_human_input_for_a_page_that_is_not_drawn_takes_the_substitute()
        ' The gate shut: folders in its gate state, which says why; no notice.
        For Each id As String In {"phone", "internet", "network", "disks", "hosting"}
            Dim landing As Landing = ShowPage(id, LandingSource.Marker, GateShut())
            AssertOn(landing, LandingWindow.W1, "folders")
            Assert.True(landing.Substituted, id)
        Next
        ' The gate open, the part not in this package.
        AssertOn(ShowPage("disks", LandingSource.Marker, Without(Everything(), ShareLanding.PartFileDo)),
                 LandingWindow.W1, "overview", answer:=LandingAnswer.NotInstalled)
        AssertOn(ShowPage("hosting", LandingSource.Marker, Without(Everything(), ShareLanding.PartService)),
                 LandingWindow.W1, "overview", answer:=LandingAnswer.NotInstalled)
        ' Every page of the part sharing without Sharing.
        For Each id As String In {"folders", "phone", "internet", "disks", "network", "hosting", "broadcasts"}
            AssertOn(ShowPage(id, LandingSource.Marker, Without(Everything(), ShareLanding.PartSharing)),
                     LandingWindow.W1, "overview", answer:=LandingAnswer.NotInstalled)
        Next

        ' Signed out: the signed-out account page says it.
        Dim signedOut As LandingFacts = Everything()
        signedOut.SignedIn = False
        For Each id As String In {"exchange-publishing", "exchange-clipboard"}
            AssertOn(ShowPage(id, LandingSource.Marker, signedOut), LandingWindow.W1, "exchange-account")
        Next
        ' WINDOW.md 0.21 section 2 items 6 & 9: external-control opens its own W4 window even when signed out.
        AssertOn(ShowPage("external-control", LandingSource.Verb, signedOut), LandingWindow.W4, "external-control")
        ' Signed in, nothing to publish (the gate shut).
        AssertOn(ShowPage("exchange-publishing", LandingSource.Marker, GateShut()),
                 LandingWindow.W1, "exchange-account", answer:=LandingAnswer.NotDrawn)
        ' The account part not installed.
        AssertOn(ShowPage("exchange-clipboard", LandingSource.Marker, Without(Everything(), ShareLanding.PartExchangeAccount)),
                 LandingWindow.W1, "overview", answer:=LandingAnswer.NotInstalled)

        ' live not offered.
        Dim noLive As LandingFacts = Everything()
        noLive.LiveOffered = False
        AssertOn(ShowPage("live", LandingSource.Marker, noLive), LandingWindow.W1, "overview", answer:=LandingAnswer.NotDrawn)
        ' broadcasts not drawn: the snapshot's reason.
        Dim noBroadcasts As LandingFacts = Everything()
        noBroadcasts.BroadcastsDrawn = False
        noBroadcasts.BroadcastsReason = SampleReason
        Dim broadcasts As Landing = ShowPage("broadcasts", LandingSource.Marker, noBroadcasts)
        AssertOn(broadcasts, LandingWindow.W1, "overview", answer:=LandingAnswer.NotDrawn)
        Assert.Equal(SampleReason, broadcasts.Notice)

        ' A page of W2 without Scheduling: no W2; the overview of W1 only when W1 asked.
        Dim noScheduling As LandingFacts = Without(Everything(), ShareLanding.PartScheduling)
        AssertNoWindow(ShowPage("scheduled-history", LandingSource.Marker, noScheduling), LandingAnswer.NotInstalled)
        AssertOn(ShowPage("scheduled-history", LandingSource.Window, noScheduling),
                 LandingWindow.W1, "overview", answer:=LandingAnswer.NotInstalled)
        ' A page of W3 when W3 does not exist.
        Dim noW3 As LandingFacts = Everything()
        noW3.LocalServer = False
        AssertOn(ShowPage("exchange-devices", LandingSource.Marker, noW3),
                 LandingWindow.W1, "overview", answer:=LandingAnswer.NotInstalled)
    End Sub

    <Fact>
    Public Sub R4_purposeful_intents_ignore_the_first_start_and_never_write_landed()
        Dim purposeful As LandingIntent() = {
            LandingIntent.Page, LandingIntent.Share, LandingIntent.Folder, LandingIntent.AddResource,
            LandingIntent.AddResourceCamera, LandingIntent.Scheduled, LandingIntent.ScheduledFolder,
            LandingIntent.Broadcasts, LandingIntent.BroadcastPath, LandingIntent.Live, LandingIntent.Exchange,
            LandingIntent.Settings}
        For Each intent As LandingIntent In purposeful
            Dim request As New LandingRequest(intent, LandingSource.Marker) With {
                .PageId = "folders", .Folder = SampleFolder, .Path = SamplePath}
            Dim due As LandingFacts = Everything()
            due.FirstStartDue = True
            Dim withGreetingDue As Landing = ShareLanding.Resolve(request, due)
            Assert.False(withGreetingDue.WriteLanded, intent.ToString())
            Assert.Equal(ShareLanding.Resolve(request, Everything()).ToString(), withGreetingDue.ToString())
        Next
    End Sub

    <Fact>
    Public Sub R5_a_landing_on_another_page_badges_the_page_that_keeps_its_draft()
        Dim facts As LandingFacts = Everything()
        facts.PendingDraftPage = "network"
        facts.LastSettingsPage = "network"

        Dim away As Landing = Land(LandingIntent.Overview, LandingSource.Tray, facts)
        AssertOn(away, LandingWindow.W1, "overview")
        Assert.Equal("network", away.DraftBadge)                ' the draft stays on its page; nothing is discarded

        Dim back As Landing = Land(LandingIntent.Settings, LandingSource.Tray, facts)
        AssertOn(back, LandingWindow.W1, "network")
        Assert.Equal("", back.DraftBadge)

        Assert.Equal("", Land(LandingIntent.Scheduled, LandingSource.Tray, facts).DraftBadge)   ' W1 is not touched
        Dim shut As LandingFacts = GateShut()
        shut.PendingDraftPage = "network"
        Assert.Equal("", ShowPage("phone", LandingSource.Verb, shut).DraftBadge)               ' refused: no window
        Assert.Equal("", Land(LandingIntent.Overview, LandingSource.Tray, Everything()).DraftBadge)
    End Sub

    <Fact>
    Public Sub R1_R8_the_same_request_lands_the_same_way_and_leaves_its_arguments_unchanged()
        Dim facts As LandingFacts = Everything()
        facts.PendingDraftPage = "startup"
        Dim request As New LandingRequest(LandingIntent.Folder, LandingSource.Marker) With {.Folder = SampleFolder}
        Dim first As String = ShareLanding.Resolve(request, facts).ToString()
        Assert.Equal(first, ShareLanding.Resolve(request, facts).ToString())
        Assert.Equal(SampleFolder, request.Folder)
        Assert.Equal(LandingIntent.Folder, request.Intent)
        Assert.Equal(5, facts.Installed.Count)
        Assert.Equal("startup", facts.PendingDraftPage)
        Assert.True(facts.GateOpen)
    End Sub

    <Fact>
    Public Sub Missing_arguments_never_throw()
        Assert.Equal(LandingWindow.None, ShareLanding.Resolve(Nothing, Everything()).Window)
        AssertOn(ShareLanding.Resolve(New LandingRequest(LandingIntent.Overview, LandingSource.Tray), Nothing),
                 LandingWindow.W1, "overview")
        AssertNoWindow(ShowPage("folders", LandingSource.Verb, Nothing), LandingAnswer.NotInstalled)
        AssertNoWindow(ShowPage(Nothing, LandingSource.Verb, Everything()), LandingAnswer.NotDrawn)
        Assert.False(ShareLanding.IsInstalled("folders", Nothing))
    End Sub

    ' --- 10-G1: cold-start order, waiting proposal, double-click equals trayOpen ----------------------

    <Fact>
    Public Sub ColdStartRequest_follows_ForwardPayload_priority_order()
        ' Clipboard wins over everything else.
        Dim clipPlan As New LaunchPlan With {
            .ClipboardSendRequested = True, .Folder = SampleFolder, .AddResourceRequested = True,
            .WindowRequested = True, .PageId = "scheduled"}
        Assert.Equal(LandingIntent.NoWindow, ShareLanding.ColdStartRequest(clipPlan).Intent)

        ' Folder wins over add-resource, schedule, broadcast, page and show.
        Dim folderPlan As New LaunchPlan With {
            .Folder = SampleFolder, .AddResourceCameraRequested = True,
            .SchedulePayload = CompanionCommand.ScheduleCommandPrefix & SampleFolder, .PageId = "network"}
        Dim folderReq As LandingRequest = ShareLanding.ColdStartRequest(folderPlan)
        Assert.Equal(LandingIntent.Folder, folderReq.Intent)
        Assert.Equal(SampleFolder, folderReq.Folder)
        Assert.Equal(LandingSource.ColdStart, folderReq.Source)

        ' Camera wins over AddResource; AddResource wins over Schedule; Schedule wins over Broadcast; Broadcast wins over Page.
        Assert.Equal(LandingIntent.AddResourceCamera,
                     ShareLanding.ColdStartRequest(New LaunchPlan With {.AddResourceCameraRequested = True, .AddResourceRequested = True}).Intent)
        Assert.Equal(LandingIntent.AddResource,
                     ShareLanding.ColdStartRequest(New LaunchPlan With {.AddResourceRequested = True, .SchedulePayload = CompanionCommand.ScheduleCommandPrefix}).Intent)
        Assert.Equal(LandingIntent.Scheduled,
                     ShareLanding.ColdStartRequest(New LaunchPlan With {.SchedulePayload = CompanionCommand.ScheduleCommandPrefix, .PageId = "overview"}).Intent)
        Dim bcReq As LandingRequest = ShareLanding.ColdStartRequest(New LaunchPlan With {
            .BroadcastPayload = CompanionCommand.BroadcastCommandPrefix & SamplePath, .PageId = "overview"})
        Assert.Equal(LandingIntent.BroadcastPath, bcReq.Intent)
        Assert.Equal(SamplePath, bcReq.Path)

        ' Page wins over bare WindowRequested; WindowRequested wins over PlainStart.
        Dim pageReq As LandingRequest = ShareLanding.ColdStartRequest(New LaunchPlan With {.WindowRequested = True, .PageId = "scheduled"})
        Assert.Equal(LandingIntent.Page, pageReq.Intent)
        Assert.Equal("scheduled", pageReq.PageId)
        Assert.Equal(LandingIntent.Overview, ShareLanding.ColdStartRequest(New LaunchPlan With {.WindowRequested = True}).Intent)
        Dim silentReq As LandingRequest = ShareLanding.ColdStartRequest(New LaunchPlan With {.SilentTray = True})
        Assert.Equal(LandingIntent.PlainStart, silentReq.Intent)
        Assert.True(silentReq.Silent)
    End Sub

    <Fact>
    Public Sub Waiting_folder_proposal_stays_in_queue_while_gate_is_shut_and_double_click_matches_trayOpen()
        Dim now As Long = 1000L
        Dim queue As New FolderProposalQueue(Function() now)
        Assert.Equal(ProposalVerdict.Queued, queue.Offer(SampleFolder, Function(p) False))
        ' Even after the dedup window elapses, an unanswered proposal remains pending and deduplicated.
        now += FolderProposalQueue.DedupWindowMs + 60000L
        Assert.Equal(1, queue.PendingCount)
        Assert.Equal(ProposalVerdict.Duplicate, queue.Offer(SampleFolder, Function(p) False))
        Assert.Equal(SampleFolder, queue.TakeNext())

        ' Tray double-click and trayOpen both route through Overview/Tray (Q-13).
        Dim tray As String = ExchangeTestSupport.CodeOnly(ExchangeTestSupport.ReadSource("TrayContext.vb"))
        Assert.Contains("AddHandler _notifyIcon.DoubleClick, Sub() LandOn(LandingIntent.Overview, LandingSource.Tray)", tray)
        Assert.Contains("AddHandler Row(menu, ""trayOpen"").Click, Sub() LandOn(LandingIntent.Overview, LandingSource.Tray)", tray)
    End Sub

    <Fact>
    Public Sub Drive_only_sign_in_draws_external_control_and_clipboard_while_publishing_still_requires_exchange_account()
        Dim facts As LandingFacts = Everything()
        facts.SignedIn = False
        facts.DriveSignedIn = True
        AssertOn(ShowPage("external-control", LandingSource.Verb, facts), LandingWindow.W4, "external-control")
        AssertOn(ShowPage("exchange-clipboard", LandingSource.Verb, facts), LandingWindow.W1, "exchange-clipboard")
        AssertNoWindow(ShowPage("exchange-publishing", LandingSource.Verb, facts), LandingAnswer.NotDrawn)
    End Sub

    <Fact>
    Public Sub Startup_decision_matrix_shows_window_for_manual_starts_and_keeps_logon_and_programmatic_starts_in_tray()
        Dim updated As LandingFacts = Everything()
        updated.FirstStartDue = False
        updated.OpenWindowAtStart = False

        Dim updatedOpen As LandingFacts = Everything()
        updatedOpen.FirstStartDue = False
        updatedOpen.OpenWindowAtStart = True

        Dim fresh As LandingFacts = Everything()
        fresh.FirstStartDue = True
        fresh.OpenWindowAtStart = False

        ' 1. Bare manual start (Explorer, taskbar, shortcut without --show, post-update).
        Dim barePlan As LaunchPlan = LaunchArguments.Classify(New String() {}, isStartupTask:=False)
        Assert.Equal(Program.ShowWindowCommand, barePlan.ForwardPayload())
        Dim bareUpdated As Landing = ShareLanding.Resolve(ShareLanding.ColdStartRequest(barePlan), updated)
        AssertOn(bareUpdated, LandingWindow.W1, "overview")
        Assert.False(bareUpdated.TrayHint)
        Assert.False(bareUpdated.WriteLanded)
        Dim bareFresh As Landing = ShareLanding.Resolve(ShareLanding.ColdStartRequest(barePlan), fresh)
        AssertOn(bareFresh, LandingWindow.W1, "overview")
        Assert.False(bareFresh.TrayHint)
        Assert.True(bareFresh.WriteLanded)

        ' 2. Explicit show spellings (shortcut, Start menu, installer last page).
        For Each showArg As String In {"--show", "/show", Program.ShowWindowCommand}
            Dim showPlan As LaunchPlan = LaunchArguments.Classify(New String() {showArg})
            Assert.Equal(Program.ShowWindowCommand, showPlan.ForwardPayload())
            Dim showLanding As Landing = ShareLanding.Resolve(ShareLanding.ColdStartRequest(showPlan), updated)
            AssertOn(showLanding, LandingWindow.W1, "overview")
            Assert.False(showLanding.TrayHint)
        Next

        ' 3. Windows logon autostart, unpackaged (--tray, /tray).
        For Each trayArg As String In {Program.TrayFlag, "/tray"}
            Dim trayPlan As LaunchPlan = LaunchArguments.Classify(New String() {trayArg})
            Assert.Equal("", trayPlan.ForwardPayload())
            For Each f As LandingFacts In {fresh, updatedOpen}
                Dim trayLanding As Landing = ShareLanding.Resolve(ShareLanding.ColdStartRequest(trayPlan), f)
                AssertNoWindow(trayLanding, LandingAnswer.None)
                Assert.False(trayLanding.TrayHint)
                Assert.False(trayLanding.WriteLanded)
            Next
        Next

        ' 4. Windows logon autostart, packaged MSIX (StartupTask, no command-line arguments).
        Dim startupTaskPlan As LaunchPlan = LaunchArguments.Classify(New String() {}, isStartupTask:=True)
        Assert.Equal("", startupTaskPlan.ForwardPayload())
        For Each f As LandingFacts In {fresh, updatedOpen}
            Dim taskLanding As Landing = ShareLanding.Resolve(ShareLanding.ColdStartRequest(startupTaskPlan), f)
            AssertNoWindow(taskLanding, LandingAnswer.None)
            Assert.False(taskLanding.TrayHint)
            Assert.False(taskLanding.WriteLanded)
        Next

        ' 5. Start by another program: start --silent.
        Dim manifest As Sza.AppCommandsKit.AppCommandManifest = FastMediaSorterCompanion.AppCommands.ShareManagerCommandTable.Build()
        Dim parsedStartSilent As Sza.AppCommandsKit.AppParsedCommand = Sza.AppCommandsKit.AppCommandParser.Parse(
            manifest, {"start", "--silent"}, FastMediaSorterCompanion.AppCommands.AppCommandsProtocol.FmsParseOptions).Parsed
        Assert.NotNull(parsedStartSilent)
        Dim silentCmdPlan As LaunchPlan = LaunchArguments.FromCommand(parsedStartSilent, "")
        Assert.Equal("", LaunchArguments.LegacyForwardOf(parsedStartSilent, ""))
        Dim silentCmdLanding As Landing = ShareLanding.Resolve(ShareLanding.ColdStartRequest(silentCmdPlan), updatedOpen)
        AssertNoWindow(silentCmdLanding, LandingAnswer.None)
        Assert.False(silentCmdLanding.TrayHint)

        ' 6. Start by another program: start (and ::fms-plain-start:: marker).
        Dim parsedStart As Sza.AppCommandsKit.AppParsedCommand = Sza.AppCommandsKit.AppCommandParser.Parse(
            manifest, {"start"}, FastMediaSorterCompanion.AppCommands.AppCommandsProtocol.FmsParseOptions).Parsed
        Assert.NotNull(parsedStart)
        Dim startCmdPlan As LaunchPlan = LaunchArguments.FromCommand(parsedStart, "")
        Assert.Equal(Program.PlainStartCommand, LaunchArguments.LegacyForwardOf(parsedStart, ""))
        Dim plainMarkerPlan As LaunchPlan = LaunchArguments.Classify(New String() {Program.PlainStartCommand})
        Assert.Equal(Program.PlainStartCommand, plainMarkerPlan.ForwardPayload())
        For Each p As LaunchPlan In {startCmdPlan, plainMarkerPlan}
            Dim stayTray As Landing = ShareLanding.Resolve(ShareLanding.ColdStartRequest(p), updated)
            AssertNoWindow(stayTray, LandingAnswer.None)
            Assert.True(stayTray.TrayHint)
            Dim openBySetting As Landing = ShareLanding.Resolve(ShareLanding.ColdStartRequest(p), updatedOpen)
            AssertOn(openBySetting, LandingWindow.W1, "overview")
        Next

        ' 7. Direct ColdStartRequest safety for NoArguments plans.
        Assert.Equal(LandingIntent.Overview, ShareLanding.ColdStartRequest(New LaunchPlan With {.NoArguments = True}).Intent)
        Dim directSilent As LandingRequest = ShareLanding.ColdStartRequest(New LaunchPlan With {.NoArguments = True, .SilentTray = True})
        Assert.Equal(LandingIntent.PlainStart, directSilent.Intent)
        Assert.True(directSilent.Silent)
    End Sub

End Class
