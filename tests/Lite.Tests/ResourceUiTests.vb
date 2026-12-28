#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Net
Imports System.Net.Sockets
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Threading.Tasks
Imports Xunit

''' <summary>
''' 007 §3: the parts of the resource UI that can be held without a screen - what each failure class is
''' called, what a probe says about a real socket, which saved resource an address belongs to, and when
''' the resource button shows. WinForms dialog layout tests retired with the old forms in FMSWIN-0485.
''' </summary>
<Collection("LocalizationState")>
Public Class ResourceUiTests

    ' ------------------------------------------------------------------------ sentences ----

    <Fact>
    Public Sub Every_failure_class_has_its_own_sentence()
        Dim failures As New List(Of ResourceFailure) From {
            New ResourceFailure(ResourceFailureKind.Auth),
            New ResourceFailure(ResourceFailureKind.KeyMismatch),
            New ResourceFailure(ResourceFailureKind.Transport),
            New ResourceFailure(ResourceFailureKind.Timeout),
            New ResourceFailure(ResourceFailureKind.SftpStatus, 2),
            New ResourceFailure(ResourceFailureKind.SftpStatus, 3),
            New ResourceFailure(ResourceFailureKind.SftpStatus, 4),
            New ResourceFailure(ResourceFailureKind.Cancelled),
            New ResourceFailure(ResourceFailureKind.CredentialConflict),
            New ResourceFailure(ResourceFailureKind.Unsupported),
            New ResourceFailure(ResourceFailureKind.LocalIO)}

        Dim sentences As List(Of String) = failures.Select(Function(f) ResourceMessages.ForFailure(f)).ToList()

        Assert.All(sentences, Sub(s) Assert.False(String.IsNullOrWhiteSpace(s)))
        ' A dropped link, a refused password and a missing folder must never read the same.
        Assert.Equal(sentences.Count, sentences.Distinct(StringComparer.Ordinal).Count())
    End Sub

    <Fact>
    Public Sub Device_not_ready_local_io_uses_local_message_not_network_message()
        Dim saved As String = Localization.CurrentCode
        Try
            Dim codes As Integer() = {21, 34, 1112, 1167}
            For Each lang As String In Localization.Codes
                Localization.CurrentCode = lang
                Dim transportText As String = ResourceMessages.ForFailure(New ResourceFailure(ResourceFailureKind.Transport))
                Dim genericLocalText As String = ResourceMessages.ForFailure(New ResourceFailure(ResourceFailureKind.LocalIO))
                For Each code As Integer In codes
                    Dim text As String = ResourceMessages.ForFailure(New ResourceFailure(ResourceFailureKind.LocalIO, code))
                    Assert.False(String.IsNullOrWhiteSpace(text))
                    Assert.NotEqual(transportText, text)
                    Assert.NotEqual(genericLocalText, text)
                Next
            Next

            Localization.CurrentCode = "ru"
            Assert.Equal("Устройство не готово: нет диска или носитель отключён",
                         ResourceMessages.ForFailure(New ResourceFailure(ResourceFailureKind.LocalIO, 21)))
            Localization.CurrentCode = "en"
            Assert.Equal("The device is not ready: no disc or the drive is disconnected",
                         ResourceMessages.ForFailure(New ResourceFailure(ResourceFailureKind.LocalIO, 21)))
        Finally
            Localization.CurrentCode = saved
        End Try
    End Sub

    <Fact>
    Public Sub A_failure_sentence_never_carries_a_detail_it_was_given()
        Dim sentence As String = ResourceMessages.ForFailure(New ResourceFailure(ResourceFailureKind.Auth, 5, "alice@secret-host password=hunter2"))

        Assert.DoesNotContain("hunter2", sentence)
        Assert.DoesNotContain("secret-host", sentence)
    End Sub

    <Fact>
    Public Sub Protected_resource_PIN_retry_uses_the_inline_PIN_refusal()
        Dim saved As String = Localization.CurrentCode
        Try
            Dim auth As New ResourceFailure(ResourceFailureKind.Auth)
            Localization.CurrentCode = "en"
            Dim enMessage As String = ResourceCredentialRules.RetryLine(pinMode:=True)
            Assert.Contains("PIN", enMessage, StringComparison.OrdinalIgnoreCase)
            Assert.DoesNotContain("login", enMessage, StringComparison.OrdinalIgnoreCase)
            Assert.DoesNotContain("password", enMessage, StringComparison.OrdinalIgnoreCase)
            Assert.NotEqual(ResourceMessages.ForFailure(auth), enMessage)

            Localization.CurrentCode = "ru"
            Dim ruMessage As String = ResourceCredentialRules.RetryLine(pinMode:=True)
            Assert.Contains("PIN", ruMessage, StringComparison.OrdinalIgnoreCase)
            Assert.DoesNotContain("логин", ruMessage, StringComparison.OrdinalIgnoreCase)
            Assert.DoesNotContain("пароль", ruMessage, StringComparison.OrdinalIgnoreCase)
            Assert.NotEqual(ResourceMessages.ForFailure(auth), ruMessage)
        Finally
            Localization.CurrentCode = saved
        End Try
    End Sub

    <Fact>
    Public Sub Settings_open_failure_is_forwarded_without_changing_its_reason()
        Dim saved As String = Localization.CurrentCode
        Try
            Localization.CurrentCode = "en"
            Dim failure As New ResourceFailure(ResourceFailureKind.Transport)
            Dim message As String = Localization.TF("«{0}»: {1}", "NAS Photos", ResourceMessages.ForFailure(failure))
            Dim sent As String = Nothing

            ResourceUiRules.NotifySettingsOpenFailure(Sub(value) sent = value, message, failure)

            Assert.Equal(message, sent)
        Finally
            Localization.CurrentCode = saved
        End Try
    End Sub

    <Fact>
    Public Sub Cancelled_and_confirmed_key_mismatch_opens_are_not_forwarded_as_notices()
        Dim calls As Integer
        Dim notify As Action(Of String) = Sub(value) calls += 1

        ResourceUiRules.NotifySettingsOpenFailure(notify, "cancelled", New ResourceFailure(ResourceFailureKind.Cancelled))
        ResourceUiRules.NotifySettingsOpenFailure(notify, "key changed", New ResourceFailure(ResourceFailureKind.KeyMismatch),
                                                   keyMismatchConfirmationShown:=True)

        Assert.Equal(0, calls)
    End Sub

    <Fact>
    Public Sub Viewer_only_open_has_no_settings_callback_to_invoke()
        ResourceUiRules.NotifySettingsOpenFailure(Nothing, "network failure", New ResourceFailure(ResourceFailureKind.Transport))
    End Sub

    <Fact>
    Public Sub Settings_auto_close_decision_requires_successful_open_and_active_session()
        Assert.True(ResourceUiRules.ShouldCloseSettingsAfterOpen(opened:=True, sessionCancelled:=False))
        Assert.False(ResourceUiRules.ShouldCloseSettingsAfterOpen(opened:=False, sessionCancelled:=False))
        Assert.False(ResourceUiRules.ShouldCloseSettingsAfterOpen(opened:=True, sessionCancelled:=True))
        Assert.False(ResourceUiRules.ShouldCloseSettingsAfterOpen(opened:=False, sessionCancelled:=True))
    End Sub

    <Fact>
    Public Sub Settings_opened_callback_fires_only_when_open_succeeded_and_session_is_active()
        Dim calls As Integer
        Dim onOpened As Action = Sub() calls += 1

        ResourceUiRules.NotifySettingsOpened(onOpened, opened:=True, sessionCancelled:=False)
        Assert.Equal(1, calls)

        ResourceUiRules.NotifySettingsOpened(onOpened, opened:=False, sessionCancelled:=False)
        ResourceUiRules.NotifySettingsOpened(onOpened, opened:=True, sessionCancelled:=True)
        ResourceUiRules.NotifySettingsOpened(Nothing, opened:=True, sessionCancelled:=False)
        Assert.Equal(1, calls)
    End Sub

    <Fact>
    Public Sub An_import_that_is_too_new_names_the_way_out_and_the_others_do_not_quote_the_file()
        Dim tooNew As String = ResourceMessages.ForImportFailure(FmsConfigFailure.UpdateRequired)
        Dim broken As String = ResourceMessages.ForImportFailure(FmsConfigFailure.InvalidJson)

        Assert.Contains("Fast Media Sorter", tooNew)
        Assert.NotEqual(tooNew, broken)
        Assert.NotEqual(ResourceMessages.ForImportFailure(FmsConfigFailure.UnsupportedProtocol), broken)
        Assert.NotEqual(ResourceMessages.ForImportFailure(FmsConfigFailure.TooLarge), broken)
        Assert.NotEqual(ResourceMessages.ForImportFailure(FmsConfigFailure.BadFingerprint), broken)
        ' Every class of refusal has a sentence, not an empty string or an enum name.
        For Each failure As FmsConfigFailure In [Enum].GetValues(GetType(FmsConfigFailure)).Cast(Of FmsConfigFailure)().Where(Function(f) f <> FmsConfigFailure.None)
            Assert.False(String.IsNullOrWhiteSpace(ResourceMessages.ForImportFailure(failure)))
        Next
    End Sub

    ' ----------------------------------------------------------------------------- probe ----

    <Fact>
    Public Sub Bad_fingerprint_explains_the_problem_and_next_step()
        Dim saved As String = Localization.CurrentCode
        Try
            Localization.CurrentCode = "en"
            Dim message As String = ResourceMessages.ForImportFailure(FmsConfigFailure.BadFingerprint)
            Assert.Contains("fingerprint", message)
            Assert.Contains("missing or invalid", message)
            Assert.Contains("Export a new configuration", message)
        Finally
            Localization.CurrentCode = saved
        End Try
    End Sub

    ''' <summary>A one-shot loopback server that says <paramref name="greeting"/> (or nothing) to the first client.</summary>
    Private Shared Function Serve(greeting As String, ByRef port As Integer) As TcpListener
        Dim listener As New TcpListener(IPAddress.Loopback, 0)
        listener.Start()
        port = CType(listener.LocalEndpoint, IPEndPoint).Port
        Task.Run(Async Function()
                     Try
                         Using client As TcpClient = Await listener.AcceptTcpClientAsync()
                             If greeting IsNot Nothing Then
                                 Dim bytes As Byte() = Encoding.ASCII.GetBytes(greeting)
                                 Await client.GetStream().WriteAsync(bytes, 0, bytes.Length)
                             End If
                             Await Task.Delay(1500)
                         End Using
                     Catch ex As Exception
                     End Try
                 End Function)
        Return listener
    End Function

    <Fact>
    Public Sub Probe_an_ssh_banner_is_our_kind_of_server()
        Dim port As Integer
        Dim listener As TcpListener = Serve("SSH-2.0-OpenSSH_9.9" & vbCrLf, port)
        Try
            Assert.Equal(ProbeVerdict.SshOk, ResourceProbe.ProbeSftpAsync("127.0.0.1", port, CancellationToken.None).GetAwaiter().GetResult())
        Finally
            listener.Stop()
        End Try
    End Sub

    ''' <summary>A loopback server that accepts the first client and closes it at once without sending a byte (what a server at its
    ''' connection limit can do): the client reads end-of-stream before any banner.</summary>
    Private Shared Function ServeAcceptThenClose(ByRef port As Integer) As TcpListener
        Dim listener As New TcpListener(IPAddress.Loopback, 0)
        listener.Start()
        port = CType(listener.LocalEndpoint, IPEndPoint).Port
        Task.Run(Async Function()
                     Try
                         Using client As TcpClient = Await listener.AcceptTcpClientAsync()
                             ' leaving the Using closes the socket with nothing written
                         End Using
                     Catch ex As Exception
                     End Try
                 End Function)
        Return listener
    End Function

    ''' <summary>SHARE-SESSION 1.3 (iii): end of stream before any banner leaves the transport undetermined. It used to be folded into
    ''' "the port is open, but it is not an SSH server", which a server at its connection limit does not deserve.</summary>
    <Fact>
    Public Sub Probe_a_peer_that_closes_before_any_banner_is_closed_before_banner_not_not_ssh()
        Dim port As Integer
        Dim listener As TcpListener = ServeAcceptThenClose(port)
        Try
            Dim watch As Diagnostics.Stopwatch = Diagnostics.Stopwatch.StartNew()
            Dim verdict As ProbeVerdict = ResourceProbe.ProbeSftpAsync("127.0.0.1", port, CancellationToken.None, timeoutMs:=8000).GetAwaiter().GetResult()
            Assert.Equal(ProbeVerdict.ClosedBeforeBanner, verdict)
            ' with an 8 s budget the wait for a banner is 4 s, so a close seen inside 3 s was seen at once
            Assert.True(watch.ElapsedMilliseconds < 3000, "the close is seen at once, not after the wait for a banner")
        Finally
            listener.Stop()
        End Try
    End Sub

    <Fact>
    Public Sub The_closed_before_banner_sentence_does_not_say_what_the_peer_is_in_any_language()
        Dim saved As String = Localization.CurrentCode
        Try
            Localization.CurrentCode = "en"
            Assert.Equal("The server closed the connection before it answered. It may be at its connection limit; try again in a moment.",
                         ResourceProbe.VerdictSentence(ProbeVerdict.ClosedBeforeBanner))
            Assert.Equal("The port is open, but it is not an SSH server", ResourceProbe.VerdictSentence(ProbeVerdict.PortOpen))
            For Each code As String In Localization.Codes
                Localization.CurrentCode = code
                Dim closed As String = ResourceProbe.VerdictSentence(ProbeVerdict.ClosedBeforeBanner)
                Assert.False(String.IsNullOrWhiteSpace(closed))
                Assert.NotEqual(ResourceProbe.VerdictSentence(ProbeVerdict.PortOpen), closed)
                Assert.NotEqual(ResourceProbe.VerdictSentence(ProbeVerdict.Refused), closed)
                Assert.NotEqual(ResourceProbe.VerdictSentence(ProbeVerdict.Timeout), closed)
            Next
        Finally
            Localization.CurrentCode = saved
        End Try
    End Sub

    ''' <summary>The new verdict is appended: every earlier value keeps its number.</summary>
    <Fact>
    Public Sub The_probe_verdicts_keep_their_numbers_and_the_new_one_is_last()
        Assert.Equal(0, CInt(ProbeVerdict.SshOk))
        Assert.Equal(1, CInt(ProbeVerdict.PortOpen))
        Assert.Equal(2, CInt(ProbeVerdict.Refused))
        Assert.Equal(3, CInt(ProbeVerdict.Timeout))
        Assert.Equal(4, CInt(ProbeVerdict.BadInput))
        Assert.Equal(5, CInt(ProbeVerdict.ClosedBeforeBanner))
        Assert.Equal(5, [Enum].GetValues(GetType(ProbeVerdict)).Cast(Of Integer)().Max())
    End Sub

    <Fact>
    Public Sub Probe_anything_else_that_answers_is_only_an_open_port()
        Dim port As Integer
        Dim listener As TcpListener = Serve("HTTP/1.1 400 Bad Request" & vbCrLf, port)
        Try
            ' something that answers with another protocol is still "not SSH" - only an empty close became its own verdict
            Assert.Equal(ProbeVerdict.PortOpen, ResourceProbe.ProbeSftpAsync("127.0.0.1", port, CancellationToken.None).GetAwaiter().GetResult())
        Finally
            listener.Stop()
        End Try
    End Sub

    <Fact>
    Public Sub Probe_a_peer_that_says_nothing_is_an_open_port_not_a_hang()
        Dim port As Integer
        Dim listener As TcpListener = Serve(Nothing, port)
        Try
            Dim watch As Diagnostics.Stopwatch = Diagnostics.Stopwatch.StartNew()
            Dim verdict As ProbeVerdict = ResourceProbe.ProbeSftpAsync("127.0.0.1", port, CancellationToken.None, timeoutMs:=1000).GetAwaiter().GetResult()
            Assert.Equal(ProbeVerdict.PortOpen, verdict)
            Assert.True(watch.ElapsedMilliseconds < 5000, "the probe must be bounded by its own timeout")
        Finally
            listener.Stop()
        End Try
    End Sub

    <Fact>
    Public Sub Probe_a_closed_port_is_refused_and_bad_input_is_not_asked()
        Dim port As Integer
        Dim listener As TcpListener = Serve(Nothing, port)
        listener.Stop()
        Assert.Equal(ProbeVerdict.Refused, ResourceProbe.ProbeSftpAsync("127.0.0.1", port, CancellationToken.None, timeoutMs:=8000).GetAwaiter().GetResult())
        Assert.Equal(ProbeVerdict.BadInput, ResourceProbe.ProbeSftpAsync("", 22, CancellationToken.None).GetAwaiter().GetResult())
        Assert.Equal(ProbeVerdict.BadInput, ResourceProbe.ProbeSftpAsync("host", 0, CancellationToken.None).GetAwaiter().GetResult())
        Assert.Equal(ProbeVerdict.BadInput, ResourceProbe.ProbeSftpAsync("host", 70000, CancellationToken.None).GetAwaiter().GetResult())
    End Sub

    <Fact>
    Public Sub Probe_every_verdict_has_a_sentence()
        Dim sentences As List(Of String) = [Enum].GetValues(GetType(ProbeVerdict)).Cast(Of ProbeVerdict)().Select(Function(v) ResourceProbe.VerdictSentence(v)).ToList()
        Assert.All(sentences, Sub(s) Assert.False(String.IsNullOrWhiteSpace(s)))
        Assert.Equal(sentences.Count, sentences.Distinct(StringComparer.Ordinal).Count())
    End Sub

    ' ------------------------------------------------------------------------- address ----

    Private Shared Function Saved(id As String, host As String, port As Integer, user As String, root As String) As ResourceDescriptor
        Return New ResourceDescriptor With {.Id = id, .Kind = ResourceKind.Sftp, .Host = host, .Port = port, .UserName = user, .RootPath = root}
    End Function

    <Fact>
    Public Sub An_address_finds_the_saved_server_whatever_the_case_and_the_default_port()
        Dim list As New List(Of ResourceDescriptor) From {Saved("a", "NAS.local", 22, "alice", "/Photos")}

        Assert.Equal("a", ResourceMatching.FindForAddress(list, "nas.LOCAL", 0, "alice", "/Photos").Id)
        Assert.Equal("a", ResourceMatching.FindForAddress(list, "nas.local", 22, "", "/Photos").Id)
        Assert.Null(ResourceMatching.FindForAddress(list, "nas.local", 2222, "alice", "/Photos"))
        Assert.Null(ResourceMatching.FindForAddress(list, "other.local", 22, "alice", "/Photos"))
        ' The user the address names must be the saved one: a different login is a different resource.
        Assert.Null(ResourceMatching.FindForAddress(list, "nas.local", 22, "bob", "/Photos"))
    End Sub

    <Fact>
    Public Sub An_address_prefers_the_deepest_saved_root_it_is_under()
        Dim list As New List(Of ResourceDescriptor) From {
            Saved("root", "nas", 22, "alice", "/"),
            Saved("photos", "nas", 22, "alice", "/Photos"),
            Saved("videos", "nas", 22, "alice", "/Videos")}

        Assert.Equal("photos", ResourceMatching.FindForAddress(list, "nas", 22, "alice", "/Photos/2024/July").Id)
        Assert.Equal("videos", ResourceMatching.FindForAddress(list, "nas", 22, "alice", "/Videos").Id)
        Assert.Equal("root", ResourceMatching.FindForAddress(list, "nas", 22, "alice", "/Documents").Id)
        ' "/PhotosArchive" is not under "/Photos": a prefix of the text is not a parent folder.
        Assert.Equal("root", ResourceMatching.FindForAddress(list, "nas", 22, "alice", "/PhotosArchive").Id)
    End Sub

    <Fact>
    Public Sub An_address_outside_every_saved_root_still_uses_that_servers_saved_login()
        Dim list As New List(Of ResourceDescriptor) From {Saved("photos", "nas", 22, "alice", "/Photos")}

        Assert.Equal("photos", ResourceMatching.FindForAddress(list, "nas", 22, "alice", "/Elsewhere").Id)
    End Sub

    <Fact>
    Public Sub An_address_also_matches_a_stored_alternate_address_of_the_server()
        Dim imported As ResourceDescriptor = Saved("imported", "192.168.1.5", 2022, "fms", "/Share")
        imported.Endpoints = New List(Of ResourceEndpoint) From {
            New ResourceEndpoint With {.Kind = "portforward", .Host = "home.example.org", .Port = 55001}}

        Assert.Equal("imported", ResourceMatching.FindForAddress({imported}, "home.example.org", 55001, "fms", "/Share").Id)
    End Sub

    ' --------------------------------------------------------------------- ticket 118 ----

    <Fact>
    Public Sub ResourceButtonShouldShow_IsAFunctionOfTheCountAndArchiveMode()
        ' T-U1: no resources, no button - hidden, never a disabled stub.
        Assert.False(ResourceUiRules.ResourceButtonShouldShow(0, False))
        Assert.True(ResourceUiRules.ResourceButtonShouldShow(1, False))
        Assert.True(ResourceUiRules.ResourceButtonShouldShow(3, False))
        ' An open archive hides it exactly like the folder menu's resource entries.
        Assert.False(ResourceUiRules.ResourceButtonShouldShow(1, True))
        ' Removing the last resource flips the visible state back off.
        Dim wasVisible As Boolean = ResourceUiRules.ResourceButtonShouldShow(1, False)
        Assert.True(wasVisible)
        Assert.False(ResourceUiRules.ResourceButtonShouldShow(0, False))
    End Sub

    ' ------------------------------------------------------------------- FMSWIN-1078 ----

    <Fact>
    Public Sub LocalShareCount_uses_WorkerShares_Load_instead_of_Catalog()
        Dim settingsHost As String = ReadSrc("Main_Form.SettingsHost.vb")
        Dim body As String = ExtractMethod(settingsHost, "LocalShareCount")
        Assert.Contains("WorkerShares.Load().Count", body)
        Assert.DoesNotContain("WorkerShares.Catalog", body)

        Dim hostInterface As String = ReadSrc(Path.Combine("Ui", "Viewer", "SettingsViewerHost.vb"))
        Dim docMatch As Match = Regex.Match(hostInterface, "'''[^\n]*\n\s*Function LocalShareCount\(\) As Integer")
        Assert.True(docMatch.Success, "LocalShareCount declaration not found in SettingsViewerHost.vb")
        Assert.Contains("WorkerShares.Load().Count", docMatch.Value)
        Assert.DoesNotContain("WorkerShares.Catalog", docMatch.Value)
    End Sub

    <Fact>
    Public Sub SnapshotFileList_sets_DisplayName_from_ResourceDisplayName_and_keeps_cache_Path()
        Dim batchSource As String = ReadSrc("Main_Form.Batch.vb")
        Dim body As String = ExtractMethod(batchSource, "SnapshotFileList")
        Assert.Contains("New PanelFileRow With {.Path = path}", body)
        Assert.Contains("ResourceDisplayName(path)", body)
        Assert.Contains("row.DisplayName = displayName", body)
    End Sub

    <Fact>
    Public Sub PanelFileRow_DisplayName_hides_remote_cache_prefix_while_preserving_identity_and_sort()
        Dim rows As New List(Of PanelFileRow) From {
            New PanelFileRow With {.Path = "C:\remote-cache\1-a\00000_zebra.png", .DisplayName = "zebra.png"},
            New PanelFileRow With {.Path = "C:\remote-cache\1-a\00001_alpha.png", .DisplayName = "alpha.png"},
            New PanelFileRow With {.Path = "D:\photos\middle.png"}}

        Assert.Equal("zebra.png", rows(0).Name)
        Assert.Equal("C:\remote-cache\1-a\00000_zebra.png", rows(0).Path)
        Assert.Equal("C:\remote-cache\1-a\00000_zebra.png", rows(0).Identity)
        Assert.Equal("middle.png", rows(2).Name)

        Dim ordered As List(Of PanelFileRow) = PanelSort.Order(rows, PanelSortColumn.Name, False)
        Assert.Equal(New String() {"alpha.png", "middle.png", "zebra.png"},
                     ordered.Select(Function(r) r.Name).ToArray())
    End Sub

    ' ------------------------------------------------------------------- FMSWIN-1277 ----

    <Fact>
    Public Sub OwnsTriagePath_rejects_orphaned_or_foreign_remote_cache_paths_and_allows_owned_or_local()
        Dim cacheRoot As String = Path.Combine(Path.GetTempPath(), "fms1277-rc-" & Guid.NewGuid().ToString("N"))
        Dim sessionDir As String = Path.Combine(cacheRoot, "1234-a")
        Dim otherSessionDir As String = Path.Combine(cacheRoot, "5678-b")
        Dim foreignPath As String = Path.Combine(otherSessionDir, "00001_other.jpg")
        Dim localPath As String = Path.Combine(Path.GetTempPath(), "photos", "pic.jpg")
        Dim archivePath As String = Path.Combine(ArchivePaths.CacheRoot(), "1234-z", "00000_page.jpg")

        Dim provider As New FakeTriageProvider(New List(Of ResourceEntry) From {
            New ResourceEntry With {.Name = "owned.jpg", .FullPath = "/Downloads/owned.jpg", .Length = 10}})
        Dim descriptor As New ResourceDescriptor With {.Id = "r1", .Kind = ResourceKind.Sftp, .DisplayName = "Remote", .RootPath = "/Downloads"}
        Using session As New ResourceSession(descriptor, provider, sessionDir, 1024L * 1024L)
            session.LoadListing("/Downloads", CancellationToken.None)
            Dim ownedPath As String = session.Entries(0).LocalPath

            Assert.False(ResourceSessionSlot.OwnsTriagePath(ownedPath, Nothing, cacheRoot))
            Assert.True(ResourceSessionSlot.OwnsTriagePath(ownedPath, session, cacheRoot))
            Assert.False(ResourceSessionSlot.OwnsTriagePath(foreignPath, session, cacheRoot))
            Assert.True(ResourceSessionSlot.OwnsTriagePath(localPath, Nothing, cacheRoot))
            Assert.True(ResourceSessionSlot.OwnsTriagePath(archivePath, Nothing, cacheRoot))
            Assert.True(ResourceSessionSlot.OwnsTriagePath("", Nothing, cacheRoot))
        End Using
    End Sub

    <Fact>
    Public Sub ApplyTriageHandOff_selects_listed_file_without_leaving_resource_and_blocks_orphan_cache()
        Dim mainSource As String = ReadSrc("Main_Form.vb")
        Dim body As String = ExtractMethod(mainSource, "ApplyTriageHandOff")
        Assert.Contains("IndexOfFileInListIgnoreCase(triagePath)", body)
        Assert.Contains("ReadShowMediaFile(Mode_SetFile, bypass_Throttle:=True)", body)
        Assert.Contains("RemoteCachePaths.IsSessionCopy(triagePath)", body)
        Assert.Contains("TextEditorAllowsLeaving", body)
    End Sub

    <Fact>
    Public Sub ApplyArgument_checks_probe_existence_before_leaving_resource()
        Dim lifecycleSource As String = ReadSrc("Main_Form.Lifecycle.vb")
        Dim body As String = ExtractMethod(lifecycleSource, "ApplyArgument")
        Dim existsCheck As Integer = body.IndexOf("If Not probe.IsDirectory AndAlso Not probe.Exists Then", StringComparison.Ordinal)
        Dim leaveCall As Integer = body.IndexOf("LeaveResource()", StringComparison.Ordinal)
        Assert.True(existsCheck >= 0, "probe existence guard missing in ApplyArgument")
        Assert.True(leaveCall > existsCheck, "LeaveResource must run after probe existence check")
    End Sub

    <Fact>
    Public Sub LeaveResource_clears_closed_resource_state_unless_preserving_for_shutdown()
        Dim resourceSource As String = ReadSrc("Main_Form.Resource.vb")
        Dim leaveBody As String = ExtractMethod(resourceSource, "LeaveResource")
        Assert.Contains("preserveFolderForShutdown", leaveBody)
        Assert.Contains("ClearClosedResourceState()", leaveBody)

        Dim clearBody As String = ExtractMethod(resourceSource, "ClearClosedResourceState")
        Assert.Contains("file_Meta = Nothing", clearBody)
        Assert.Contains("folder_List_Loaded_For = """"", clearBody)
        Assert.Contains("NoteFileListReplaced()", clearBody)

        Dim mainSource As String = ReadSrc("Main_Form.vb")
        Dim selectedBody As String = ExtractMethod(mainSource, "TextBox1_SelectedIndexChanged")
        Dim captureIndex As Integer = selectedBody.IndexOf("Dim selected_Folder As String = cmbox_Media_Folder.SelectedItem.ToString()", StringComparison.Ordinal)
        Dim leaveIndex As Integer = selectedBody.IndexOf("LeaveResource()", StringComparison.Ordinal)
        Assert.True(captureIndex >= 0 AndAlso leaveIndex > captureIndex, "selected_Folder must be captured before LeaveResource")

        Dim lifecycleSource As String = ReadSrc("Main_Form.Lifecycle.vb")
        Assert.Contains("LeaveResource(preserveFolderForShutdown:=True)", lifecycleSource)
    End Sub

    <Fact>
    Public Sub SnapshotFileList_filters_orphaned_remote_cache_paths_and_ShownRows_hides_cache_folder()
        Dim batchSource As String = ReadSrc("Main_Form.Batch.vb")
        Dim snapshotBody As String = ExtractMethod(batchSource, "SnapshotFileList")
        Assert.Contains("ResourceSessionSlot.OwnsTriagePath(currentPath, activeResource)", snapshotBody)
        Assert.Contains("ResourceSessionSlot.OwnsTriagePath(path, activeResource)", snapshotBody)

        Dim controllerSource As String = ReadSrc(Path.Combine("Ui", "Viewer", "Pages", "FilePanelController.vb"))
        Dim shownBody As String = ExtractMethod(controllerSource, "ShownRows")
        Assert.Contains("Not _triageIsLocalDisk AndAlso _triageFolder.Length > 0, _triageFolder, Nothing", shownBody)
    End Sub

    Private NotInheritable Class FakeTriageProvider
        Implements IFileSystemProvider

        Private ReadOnly _entries As IReadOnlyList(Of ResourceEntry)

        Friend Sub New(entries As IReadOnlyList(Of ResourceEntry))
            _entries = entries
        End Sub

        Public ReadOnly Property Kind As ResourceKind Implements IFileSystemProvider.Kind
            Get
                Return ResourceKind.Sftp
            End Get
        End Property

        Public ReadOnly Property Capabilities As ProviderCapabilities Implements IFileSystemProvider.Capabilities
            Get
                Return New ProviderCapabilities(needsMaterialisation:=True)
            End Get
        End Property

        Public Function ListEntries(directory As String, ct As CancellationToken) As IReadOnlyList(Of ResourceEntry) Implements IFileSystemProvider.ListEntries
            Return _entries
        End Function

        Public Sub Download(remotePath As String, destinationFile As String, progress As IProgress(Of Long), ct As CancellationToken) Implements IFileSystemProvider.Download
            Throw New NotSupportedException()
        End Sub

        Public Sub Upload(sourceFile As String, remotePath As String, progress As IProgress(Of Long), ct As CancellationToken) Implements IFileSystemProvider.Upload
            Throw New NotSupportedException()
        End Sub

        Public Function TryStat(path As String, ByRef entry As ResourceEntry) As Boolean Implements IFileSystemProvider.TryStat
            entry = Nothing
            Return False
        End Function

        Public Sub DeleteFile(remotePath As String) Implements IFileSystemProvider.DeleteFile
            Throw New NotSupportedException()
        End Sub

        Public Sub Rename(remotePath As String, newRemotePath As String) Implements IFileSystemProvider.Rename
            Throw New NotSupportedException()
        End Sub

        Public Sub CreateDirectory(remotePath As String) Implements IFileSystemProvider.CreateDirectory
            Throw New NotSupportedException()
        End Sub
    End Class

    Private Shared Function FindSrcDir() As String
        Dim dir As New DirectoryInfo(AppContext.BaseDirectory)
        While dir IsNot Nothing
            Dim candidate As String = Path.Combine(dir.FullName, "src")
            If File.Exists(Path.Combine(candidate, "Main_Form.vb")) Then Return candidate
            dir = dir.Parent
        End While
        Throw New DirectoryNotFoundException("src not found above " & AppContext.BaseDirectory)
    End Function

    Private Shared Function ReadSrc(relativePath As String) As String
        Return File.ReadAllText(Path.Combine(FindSrcDir(), relativePath)).Replace(vbCr, "")
    End Function

    Private Shared Function ExtractMethod(source As String, name As String) As String
        Dim m As Match = Regex.Match(source, "(Sub|Function)\s+" & Regex.Escape(name) & "\b[\s\S]*?\n    End (Sub|Function)")
        Assert.True(m.Success, name & " not found")
        Return m.Value
    End Function

End Class
#End If
