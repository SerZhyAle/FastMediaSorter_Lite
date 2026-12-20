Option Strict On

Imports System.Collections.Generic
Imports System.IO
Imports System.Text
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' FMSWIN-0980: one Windows user signed in through two sessions at once must never run two
''' Share Managers. The per-session mutex cannot see the other session, so every cold-start
''' route consults <see cref="CrossSessionGuard"/>: a same-user copy in another session takes the
''' Existing role, is answered, and never connects a second time for the same device.
''' </summary>
Public Class CrossSessionGuardTests

    Private Shared Function Peer(pid As Integer, session As Integer, user As String) As CrossSessionGuard.SessionPeer
        Return New CrossSessionGuard.SessionPeer With {.Pid = pid, .SessionId = session, .UserName = user}
    End Function

    Private Shared Function Peers(ParamArray items As CrossSessionGuard.SessionPeer()) As List(Of CrossSessionGuard.SessionPeer)
        Dim result As New List(Of CrossSessionGuard.SessionPeer)()
        For Each item As CrossSessionGuard.SessionPeer In items
            result.Add(item)
        Next
        Return result
    End Function

    <Fact>
    Public Sub Same_user_peer_in_another_session_counts()
        Assert.True(CrossSessionGuard.OtherSessionPeerExists(Peers(Peer(200, 2, "owner")), 100, 1, "owner"))
    End Sub

    <Fact>
    Public Sub User_name_comparison_ignores_case()
        Assert.True(CrossSessionGuard.OtherSessionPeerExists(Peers(Peer(200, 2, "OWNER")), 100, 1, "owner"))
    End Sub

    <Fact>
    Public Sub Same_session_peers_and_self_never_count()
        Assert.False(CrossSessionGuard.OtherSessionPeerExists(Peers(Peer(101, 1, "owner")), 100, 1, "owner"))
        Assert.False(CrossSessionGuard.OtherSessionPeerExists(Peers(Peer(100, 2, "owner")), 100, 1, "owner"))
        Assert.False(CrossSessionGuard.OtherSessionPeerExists(New List(Of CrossSessionGuard.SessionPeer)(), 100, 1, "owner"))
        Assert.False(CrossSessionGuard.OtherSessionPeerExists(Nothing, 100, 1, "owner"))
    End Sub

    <Fact>
    Public Sub Other_users_never_count()
        Assert.False(CrossSessionGuard.OtherSessionPeerExists(Peers(Peer(200, 2, "someone-else")), 100, 1, "owner"))
    End Sub

    <Fact>
    Public Sub Unknown_peer_user_is_not_proof()
        Assert.False(CrossSessionGuard.OtherSessionPeerExists(Peers(Peer(200, 2, "")), 100, 1, "owner"))
        Assert.False(CrossSessionGuard.OtherSessionPeerExists(Peers(Peer(200, 2, Nothing)), 100, 1, "owner"))
    End Sub

    <Fact>
    Public Sub Unknown_own_user_fails_closed_but_same_session_stays_quiet()
        Assert.True(CrossSessionGuard.OtherSessionPeerExists(Peers(Peer(200, 2, "owner")), 100, 1, ""))
        Assert.False(CrossSessionGuard.OtherSessionPeerExists(Peers(Peer(101, 1, "owner")), 100, 1, ""))
    End Sub

    ' ------------------------------------------------------------ conformance ----

    Private Shared Function RepoRoot() As String
        Dim dir As New DirectoryInfo(AppContext.BaseDirectory)
        While dir IsNot Nothing
            If File.Exists(Path.Combine(dir.FullName, "FastMediaSorter.sln")) Then Return dir.FullName
            dir = dir.Parent
        End While
        Throw New InvalidOperationException("repository root not found above " & AppContext.BaseDirectory)
    End Function

    Private Shared Function TextOf(ParamArray relative As String()) As String
        Dim parts As New List(Of String)({RepoRoot()})
        parts.AddRange(relative)
        Return File.ReadAllText(Path.Combine(parts.ToArray()), Encoding.UTF8).Replace(vbCrLf, vbLf)
    End Function

    Private Shared Function CountOccurrences(text As String, token As String) As Integer
        Dim count As Integer = 0
        Dim at As Integer = 0
        While True
            at = text.IndexOf(token, at, StringComparison.Ordinal)
            If at < 0 Then Return count
            count += 1
            at += token.Length
        End While
    End Function

    <Fact>
    Public Sub Startup_checks_the_cross_session_guard_before_the_tray_run()
        Dim program As String = TextOf("src", "FastMediaSorterCompanion", "Program.vb")
        Dim guardAt As Integer = program.IndexOf("CrossSessionGuard.SameUserCopyInOtherSession()", StringComparison.Ordinal)
        Assert.True(guardAt >= 0)
        Dim trayAt As Integer = program.IndexOf("New TrayContext(", StringComparison.Ordinal)
        Assert.True(trayAt > guardAt)
    End Sub

    <Fact>
    Public Sub The_single_instance_mutex_anchor_is_unchanged()
        Dim program As String = TextOf("src", "FastMediaSorterCompanion", "Program.vb")
        Assert.Contains("Public Const MutexName As String = ""FastMediaSorterCompanionSingleInstanceMutex""", program)
        Assert.DoesNotContain("Global\FastMediaSorterCompanionSingleInstanceMutex", program)
    End Sub

    <Fact>
    Public Sub Command_client_answers_before_any_cold_start()
        Dim client As String = TextOf("src", "FastMediaSorterCompanion", "ShareManagerCommandClient.vb")
        Dim guardAt As Integer = client.IndexOf("CrossSessionGuard.SameUserCopyInOtherSession()", StringComparison.Ordinal)
        Assert.True(guardAt >= 0)
        Assert.True(client.IndexOf("ColdStartHandOff.StartDetached(", StringComparison.Ordinal) > guardAt)
        Assert.Contains("AlreadyRunningInAnotherSession", client)
    End Sub

    <Fact>
    Public Sub Oneshot_cold_start_starts_no_tray_and_holds_no_manager_mutex()
        Dim client As String = TextOf("src", "FastMediaSorterCompanion", "ShareManagerCommandClient.vb")
        Dim coldAt As Integer = client.IndexOf("Private Function ColdStart(", StringComparison.Ordinal)
        Assert.True(coldAt >= 0)
        Dim endAt As Integer = client.IndexOf("End Function", coldAt, StringComparison.Ordinal)
        Assert.True(endAt > coldAt)
        Dim slice As String = client.Substring(coldAt, endAt - coldAt)
        Assert.Contains("""oneshot""", slice)
        Assert.DoesNotContain("StartDetached", slice)
        Assert.DoesNotContain("Program.MutexName", slice)
        Assert.DoesNotContain("TrayFlag", slice)
    End Sub

    <Fact>
    Public Sub Viewer_launcher_counts_an_other_session_manager_as_running()
        Dim launcher As String = TextOf("src", "Main_Form.ShareLauncher.vb")
        Assert.Equal(4, CountOccurrences(launcher, "CrossSessionGuard.SameUserCopyInOtherSession(CompanionProcessName)"))
        Assert.Equal(4, CountOccurrences(launcher, "OrElse elsewhere"))
    End Sub

End Class
