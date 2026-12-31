Option Strict On

Imports System.Collections.Generic
Imports System.IO
Imports System.Text.RegularExpressions
Imports Xunit
Imports fmsl.AppCommands
Imports Sza.AppCommandsKit

''' <summary>
''' FMSWIN-0373 P6 and P7, contract REMOTE-CONTROL 0.6 rules 6, 7, 13 and 17: the manifest member <c>remote</c> in both command
''' tables and in the generated documents, the first-slice verbs and only those, the bumped <c>cliVersion</c>, and case R13 - the
''' two test verbs of the conformance build are in no shipping table, document or project file. Pure model facts: they run on
''' both runtimes (the decision half that reads src/RemoteControl is RemoteVerbCatalogueTests, modern only).
''' FMSWIN-0625 adds the 15 Windows `device *` verbs of REMOTE-CONTROL 0.11 rule 19 to both tables beside the first slice, with
''' their own <c>since</c> (DeviceSince) and the MINOR bump of each command set.
''' FMSWIN-0630 adds REMOTE-CONTROL 0.12: the viewer's own window verbs and the Share Manager's <c>schedule open</c> marked
''' remote (rule 6, NormalSince) with the MINOR bump of each command set, and the device rows gain `device screenshot` (rule 26)
''' and `device exec` (rule 27).
''' </summary>
Public Class AppCommandsRemoteManifestTests

    Private Shared ReadOnly ViewerFirstSlice As String() = {"commands", "version", "status", "show", "quit"}
    Private Shared ReadOnly ManagerBeforeDevice As String() = {
        "commands", "version", "status", "show", "quit", "share add", "share remove", "schedule open",
        "broadcast open", "broadcast list", "broadcast stop", "share list",
        "share peer-copy-start", "share peer-copy-status", "share peer-copy-cancel",
        "schedule list", "exchange status",
        "file send", "schedule add", "schedule remove", "schedule run", "schedule history"}

    ''' <summary>The viewer's own window verbs marked remote by FMSWIN-0630 (REMOTE-CONTROL 0.12 rule 6), in manifest order:
    ''' <c>open</c> (the rule 6 path-as-data case), the six file moves and the two slideshow verbs.</summary>
    Private Shared ReadOnly ViewerNormalVerbs As String() = {"open", "file current", "file next", "file previous", "file first", "file last", "file goto", "slideshow start", "slideshow stop"}

    ''' <summary>The viewer's exchange verbs marked remote by FMSWIN-0726 (REMOTE-CONTROL 0.15).</summary>
    Private Shared ReadOnly ViewerExchangeVerbs As String() = {"exchange status", "resource list"}

    ''' <summary>The Share Manager's own normal verb marked remote by FMSWIN-0630 (REMOTE-CONTROL 0.12 rule 6).</summary>
    Private Shared ReadOnly ManagerNormalVerbs As String() = {"schedule open"}

    ''' <summary>The Share Manager's exchange verbs marked remote by FMSWIN-0726 (REMOTE-CONTROL 0.15).</summary>
    Private Shared ReadOnly ManagerExchangeVerbs As String() = {
        "share add", "share remove", "broadcast list", "broadcast stop", "share list",
        "schedule list", "exchange status", "schedule add", "schedule remove", "schedule run", "schedule history"}

    Private Shared ReadOnly ManagerPeerCopyVerbs As String() = {
        "share peer-copy-start", "share peer-copy-status", "share peer-copy-cancel"}

    Private Shared ReadOnly ManagerDeviceConfirmVerbs As String() = {"share add", "share remove", "schedule add", "schedule remove"}

    ''' <summary>The 17 Windows `device *` verbs of REMOTE-CONTROL 0.11 rule 19 and 0.12 rules 26 and 27, the same rows in both tables.</summary>
    Private Shared ReadOnly WindowsDeviceVerbs As String() = DeviceVerbRows.Verbs

    Private Const ConformanceRead As String = "conformance read"
    Private Const ConformanceConfirm As String = "conformance confirm"
    Private Const ConformanceConstant As String = "REMOTE_CONFORMANCE_BUILD"

    Private Shared Function RemoteNames(manifest As AppCommandManifest) As List(Of String)
        Dim names As New List(Of String)()
        For Each spec As AppManifestCommand In manifest.Commands
            If spec.Remote IsNot Nothing Then names.Add(spec.Name)
        Next
        Return names
    End Function

    Private Shared Function Parsed(jsonText As String) As AppJsonValue
        Dim value As AppJsonValue = Nothing
        Assert.True(AppJson.TryParse(jsonText, value), "the document is not valid JSON")
        Return value
    End Function

    ''' <summary>The entries of a document that carry the member remote: verb name -> the remote object.</summary>
    Private Shared Function RemoteMembersOf(jsonText As String) As Dictionary(Of String, AppJsonValue)
        Dim found As New Dictionary(Of String, AppJsonValue)(StringComparer.Ordinal)
        Dim commandsValue As AppJsonValue = Parsed(jsonText).Find("commands")
        Assert.NotNull(commandsValue)
        For Each entry As AppJsonValue In commandsValue.Items
            Dim remoteValue As AppJsonValue = entry.Find("remote")
            If remoteValue IsNot Nothing Then found(entry.TextOf("name")) = remoteValue
        Next
        Return found
    End Function

    <Fact>
    Public Sub The_remote_member_is_written_with_confirm_and_since_and_read_back()
        Dim viewer As Dictionary(Of String, AppJsonValue) = RemoteMembersOf(ViewerCommandTable.Build().ToJson(AppManifestWriteOptions.Default))
        Assert.Equal(ViewerFirstSlice.Length + ViewerNormalVerbs.Length + ViewerExchangeVerbs.Length + WindowsDeviceVerbs.Length, viewer.Count)
        For Each pair As KeyValuePair(Of String, AppJsonValue) In viewer
            Assert.Equal("grant", pair.Value.TextOf("confirm"))
            Dim since As String = If(Array.IndexOf(WindowsDeviceVerbs, pair.Key) >= 0, ViewerCommandTable.DeviceSince,
                                     If(Array.IndexOf(ViewerExchangeVerbs, pair.Key) >= 0, ViewerCommandTable.ExchangeSince,
                                     If(Array.IndexOf(ViewerNormalVerbs, pair.Key) >= 0, ViewerCommandTable.NormalSince, ViewerCommandTable.RemoteSince)))
            Assert.Equal(since, pair.Value.TextOf("since"))
        Next
        Dim manager As Dictionary(Of String, AppJsonValue) = RemoteMembersOf(ShareManagerCommandTable.Build().ToJson(AppManifestWriteOptions.Default))
        Assert.Equal(ManagerBeforeDevice.Length + WindowsDeviceVerbs.Length, manager.Count)
        For Each pair As KeyValuePair(Of String, AppJsonValue) In manager
            Dim expectedConfirm As String = If(Array.IndexOf(ManagerDeviceConfirmVerbs, pair.Key) >= 0, "device", "grant")
            Assert.Equal(expectedConfirm, pair.Value.TextOf("confirm"))
            Dim since As String = If(Array.IndexOf(WindowsDeviceVerbs, pair.Key) >= 0, ShareManagerCommandTable.DeviceSince,
                                     If(Array.IndexOf(ManagerPeerCopyVerbs, pair.Key) >= 0, ShareManagerCommandTable.PeerCopySince,
                                     If(Array.IndexOf(ManagerExchangeVerbs, pair.Key) >= 0, ShareManagerCommandTable.ExchangeSince,
                                     If(Array.IndexOf(ManagerNormalVerbs, pair.Key) >= 0, ShareManagerCommandTable.NormalSince,
                                     If(pair.Key = "file send", ShareManagerCommandTable.FileSendRemoteSince, ShareManagerCommandTable.RemoteSince)))))
            Assert.Equal(since, pair.Value.TextOf("since"))
        Next
    End Sub

    <Fact>
    Public Sub The_member_is_absent_on_every_verb_that_is_not_remote_and_since_is_written_only_when_set()
        Dim plain As New AppCommandManifest With {.Product = "p", .Exe = "p.exe", .CliVersion = "1.0"}
        plain.Commands.Add(New AppManifestCommand With {.Name = "plain", .Summary = "s", .Synopsis = "plain", .ColdStart = "oneshot", .Since = "1.0"})
        plain.Commands.Add(New AppManifestCommand With {.Name = "grant", .Summary = "s", .Synopsis = "grant", .ColdStart = "oneshot", .Since = "1.0",
                                                 .Remote = New AppManifestRemote With {.Confirm = "grant"}})
        plain.Commands.Add(New AppManifestCommand With {.Name = "device", .Summary = "s", .Synopsis = "device", .ColdStart = "oneshot", .Since = "1.0",
                                                 .Remote = AppManifestRemote.Device("1.7")})
        Dim members As Dictionary(Of String, AppJsonValue) = RemoteMembersOf(plain.ToJson(AppManifestWriteOptions.Default))
        Assert.False(members.ContainsKey("plain"))
        Assert.Equal("grant", members("grant").TextOf("confirm"))
        Assert.Null(members("grant").Find("since"))
        Assert.Equal("device", members("device").TextOf("confirm"))
        Assert.Equal("1.7", members("device").TextOf("since"))
    End Sub

    <Fact>
    Public Sub The_remote_set_of_each_table_is_the_first_slice_the_normal_verbs_and_the_device_verbs()
        Dim expectedViewer As String() = ViewerFirstSlice.Concat(ViewerNormalVerbs).Concat(ViewerExchangeVerbs).Concat(WindowsDeviceVerbs).ToArray()
        Dim expectedManager As String() = ManagerBeforeDevice.Concat(WindowsDeviceVerbs).ToArray()
        Assert.Equal(expectedViewer, RemoteNames(ViewerCommandTable.Build()).ToArray())
        Assert.Equal(expectedManager, RemoteNames(ShareManagerCommandTable.Build()).ToArray())
    End Sub

    <Fact>
    Public Sub Every_remote_shipping_verb_is_safe_power_or_one_of_the_012_verbs_and_no_credential_argument_is_remote()
        ' FMSWIN-0726 (REMOTE-CONTROL 0.15): exchange verbs add writes-user-data / leaves-machine and confirm: device for
        ' share add, share remove, schedule add, and schedule remove; credential arguments remain non-remote.
        For Each manifest As AppCommandManifest In New AppCommandManifest() {ViewerCommandTable.Build(), ShareManagerCommandTable.Build()}
            For Each spec As AppManifestCommand In manifest.Commands
                If spec.Remote Is Nothing Then Continue For
                Dim label As String = manifest.Exe & " " & spec.Name
                Assert.True(spec.Risk = AppCommandRisk.Safe OrElse spec.Risk = AppCommandRisk.DevicePower _
                            OrElse spec.Risk = AppCommandRisk.ReadsUserData OrElse spec.Risk = AppCommandRisk.WritesUserData _
                            OrElse spec.Risk = AppCommandRisk.LeavesMachine OrElse spec.Risk = AppCommandRisk.RunsCode, label & ": class " & spec.Risk)
                Dim expectedConfirm As String = If(Array.IndexOf(ManagerDeviceConfirmVerbs, spec.Name) >= 0, "device", "grant")
                Assert.Equal(expectedConfirm, spec.Remote.Confirm)
                Assert.False(spec.Interactive, label & ": interactive")
                For Each arg As AppManifestArg In spec.Args
                    Assert.True(Not arg.Sensitive OrElse arg.RemoteData, label & ": --" & arg.Name & " may carry a credential")
                Next
            Next
        Next
    End Sub

    <Fact>
    Public Sub The_command_set_version_of_each_program_is_held_and_the_since_of_the_member_stays_the_version_that_added_it()
        ' FMSWIN-0726 (REMOTE-CONTROL 0.15): viewer moves to 1.8 and manager to 1.11 for exchange remote verbs;
        ' FMSWIN-0766 (OCR-INVOCATION 1.3 Part 2): viewer moves to 1.9 (`page status`, `page open`);
        ' FMSWIN-0752 -> 1.12, FMSWIN-0753 -> 1.13, FMSWIN-0754 -> 1.14 (`setup ticket-receive`),
        ' FMSWIN-0760 -> 1.15 (`setup grant`/`revoke` `--transport`, `setup status` `transport`).
        ' FMSWIN-0776 (REMOTE-CONTROL 0.20): viewer moves to 1.10 and manager to 1.17 (`commands --lang`, `remote.title`, `arg.title`, `remote.access`).
        ' FMSWIN-0778: viewer moves to 1.11 (`show --page external-control`);
        ' FMSWIN-0802: viewer moves to 1.12 (headless `picture *` verbs).
        ' FMSWIN-0808: manager moves to 1.18 (`quit --stop-sharing`, `foldersOpen`/`sharingStopped`).
        ' FMSWIN-0829: manager moves to 1.20 (`schedule list` adds `source`, `destination`, `startTime`, `intervalMinutes`).
        ' FMSWIN-0805 (REMOTE-CONTROL 0.23 rule 29): viewer moved to 1.13 and manager to 1.21 (`exchange status` adds `connected`, `server`, `since`, `functions`).
        ' FMSWIN-0876: viewer moves to 1.14 for local-only `exchange sign-in`/`sign-out` and `setup` verbs.
        ' FMSWIN-0801: manager moves to 1.22 (`file send`, `file queue`, `file cancel`).
        ' FMSWIN-0883: manager moves to 1.23 (`broadcast list` live entries add `listeners` and `uploadBytesPerSecond`).
        ' FMSWIN-0887: manager moves to 1.24 (six local `schedule remote-*` requester verbs).
        ' FMSWIN-0803: manager moves to 1.25 (local `exchange ask` and `exchange ask-cancel`).
        ' FMSWIN-0914: manager moves to 1.26 (`file send` becomes remote).
        ' FMSWIN-0922: manager moves to 1.27 (local `file received-folder`).
        ' FMSWIN-0971: manager moves to 1.28 (`schedule add` excludes, `schedule list` exclude fields).
        ' FMSWIN-1102 -> 1.29 (`setup` switches); FMSWIN-1158 -> 1.30 (local `disk list`, start-failure members).
        ' FMSWIN-1233 -> viewer 1.15 (local `sort destinations`, `sort set`, `sort history`).
        ' FMSWIN-1272 -> viewer 1.16 (`--code` on `exchange sign-in`).
        ' FMSWIN-1320 -> viewer 1.17, manager 1.31 (REMOTE-CONTROL 0.29 rule 36 P24, APP-COMMANDS 0.15).
        ' FMSWIN-1321 -> manager 1.32 (`elevated` in `setup grant` and `setup status`).
        ' FMSWIN-1379 -> viewer 1.18 (`elevated` in `setup grant` and `setup status`).
        ' FMSWIN-1386 -> viewer 1.19, manager 1.33 (`product` in CLI device listings).
        ' FMSWIN-1438 -> manager 1.34 (`show --page offered-screen`).
        ' FMSWIN-1474 -> manager 1.36 (local `antivirus *`).
        ' FMSWIN-1514 -> manager 1.37 (remote `share peer-copy-*`).
        Assert.Equal("1.21", ViewerCommandTable.CliVersion)
        Assert.Equal("1.2", ViewerCommandTable.RemoteSince)
        Assert.Equal("1.5", ViewerCommandTable.DeviceSince)
        Assert.Equal("1.6", ViewerCommandTable.NormalSince)
        Assert.Equal("1.8", ViewerCommandTable.ExchangeSince)
        Assert.Equal("1.9", ViewerCommandTable.PageSince)
        Assert.Equal("1.12", ViewerCommandTable.PictureSince)
        Assert.Equal("1.38", ShareManagerCommandTable.CliVersion)
        Assert.Equal("1.4", ShareManagerCommandTable.RemoteSince)
        Assert.Equal("1.6", ShareManagerCommandTable.DeviceSince)
        Assert.Equal("1.7", ShareManagerCommandTable.NormalSince)
        Assert.Equal("1.11", ShareManagerCommandTable.ExchangeSince)
        Assert.Equal("1.37", ShareManagerCommandTable.PeerCopySince)
        Assert.Equal("1.21", ViewerCommandTable.Build().CliVersion)
        Assert.Equal("1.38", ShareManagerCommandTable.Build().CliVersion)
        ' Rule 18 of the profile: a verb is never newer than its manifest.
        For Each manifest As AppCommandManifest In New AppCommandManifest() {ViewerCommandTable.Build(), ShareManagerCommandTable.Build()}
            Dim cli As Version = Version.Parse(manifest.CliVersion)
            For Each spec As AppManifestCommand In manifest.Commands
                If spec.Remote Is Nothing Then Continue For
                Assert.True(Version.Parse(spec.Remote.Since) <= cli, spec.Name & ": remote.since is newer than the manifest")
            Next
        Next
    End Sub

    <Fact>
    Public Sub The_documents_on_disk_carry_the_same_remote_verbs_as_the_tables()
        Dim expectedViewer As String() = ViewerFirstSlice.Concat(ViewerNormalVerbs).Concat(ViewerExchangeVerbs).Concat(WindowsDeviceVerbs).ToArray()
        Dim expectedManager As String() = ManagerBeforeDevice.Concat(WindowsDeviceVerbs).ToArray()
        Dim viewer As Dictionary(Of String, AppJsonValue) = RemoteMembersOf(ConformanceSupport.TextOf("docs", "cli-commands.json"))
        Assert.Equal(expectedViewer, New List(Of String)(viewer.Keys).ToArray())
        Dim manager As Dictionary(Of String, AppJsonValue) = RemoteMembersOf(ConformanceSupport.TextOf("docs", "cli-commands.share-manager.json"))
        Assert.Equal(expectedManager, New List(Of String)(manager.Keys).ToArray())
        Dim viewerRoot As AppJsonValue = Parsed(ConformanceSupport.TextOf("docs", "cli-commands.json"))
        Assert.Equal("1.21", viewerRoot.TextOf("cliVersion"))
        Dim managerRoot As AppJsonValue = Parsed(ConformanceSupport.TextOf("docs", "cli-commands.share-manager.json"))
        Assert.Equal("1.38", managerRoot.TextOf("cliVersion"))
    End Sub

    <Fact>
    Public Sub The_readable_document_names_each_remote_verb_once_and_has_a_section_for_them()
        Dim text As String = ConformanceSupport.TextOf("docs", "CLI.md")
        Assert.Equal(ViewerFirstSlice.Length + ViewerNormalVerbs.Length + ViewerExchangeVerbs.Length + ManagerBeforeDevice.Length + 2 * WindowsDeviceVerbs.Length,
                     Regex.Matches(text, "- Remote: may be asked from another device of the same account").Count)
        Assert.Contains("Remote commands", text)
    End Sub

    ' ---------------------------------------------------------------------------------------------
    ' R13: the test verbs exist in no shipping artifact
    ' ---------------------------------------------------------------------------------------------

    <Fact>
    Public Sub R13_the_tables_of_a_build_without_the_constant_hold_neither_conformance_verb()
#If REMOTE_CONFORMANCE_BUILD Then
        ' A conformance build (the constant passed by hand): the two verbs are there, with the class and the confirm of rule 17.
        For Each manifest As AppCommandManifest In New AppCommandManifest() {ViewerCommandTable.Build(), ShareManagerCommandTable.Build()}
            Dim read As AppManifestCommand = manifest.Find(ConformanceRead)
            Dim confirm As AppManifestCommand = manifest.Find(ConformanceConfirm)
            Assert.NotNull(read)
            Assert.NotNull(confirm)
            Assert.Equal(AppCommandRisk.ReadsUserData, read.Risk)
            Assert.Equal("grant", read.Remote.Confirm)
            Assert.Equal("sample", read.Returns(0).Name)
            Assert.Equal("string", read.Returns(0).Kind)
            Assert.Equal(AppCommandRisk.Safe, confirm.Risk)
            Assert.Equal("device", confirm.Remote.Confirm)
            Assert.Empty(confirm.Returns)
        Next
#Else
        For Each manifest As AppCommandManifest In New AppCommandManifest() {ViewerCommandTable.Build(), ShareManagerCommandTable.Build()}
            Assert.Null(manifest.Find(ConformanceRead))
            Assert.Null(manifest.Find(ConformanceConfirm))
            Dim text As String = manifest.ToJson(AppManifestWriteOptions.Default) & AppCommandsProtocol.ToReadableList(manifest, False)
            Assert.DoesNotContain(ConformanceRead, text)
            Assert.DoesNotContain(ConformanceConfirm, text)
        Next
#End If
    End Sub

    <Fact>
    Public Sub R13_the_generated_documents_hold_neither_conformance_verb()
        For Each name As String In New String() {"cli-commands.json", "cli-commands.share-manager.json", "CLI.md"}
            Dim text As String = ConformanceSupport.TextOf("docs", name)
            Assert.DoesNotContain(ConformanceRead, text)
            Assert.DoesNotContain(ConformanceConfirm, text)
        Next
    End Sub

    ''' <summary>Folders that hold no shipping project file or script: build output, scratch, history, the documents.</summary>
    Private Shared ReadOnly SkippedFolders As String() = {"bin", "obj", "temp", "packages", ".git", "node_modules", "docs", "dist"}

    ''' <summary>The file kinds a build or a package is driven by.</summary>
    Private Shared ReadOnly BuildFileKinds As String() = {".vbproj", ".props", ".targets", ".sln", ".slnx", ".ps1", ".psm1", ".yml", ".yaml", ".iss", ".isi", ".cmd", ".bat"}

    Private Shared Sub FindConstant(folder As String, root As String, found As List(Of String))
        For Each path As String In Directory.GetFiles(folder)
            Dim kind As String = System.IO.Path.GetExtension(path).ToLowerInvariant()
            If Array.IndexOf(BuildFileKinds, kind) < 0 Then Continue For
            ' A gate (Test-*.ps1) names the constant to look for it; it defines nothing.
            If System.IO.Path.GetFileName(path).StartsWith("Test-", StringComparison.Ordinal) Then Continue For
            If File.ReadAllText(path).Contains(ConformanceConstant) Then found.Add(path.Substring(root.Length).TrimStart("\"c))
        Next
        For Each sub1 As String In Directory.GetDirectories(folder)
            If Array.IndexOf(SkippedFolders, System.IO.Path.GetFileName(sub1).ToLowerInvariant()) >= 0 Then Continue For
            FindConstant(sub1, root, found)
        Next
    End Sub

    <Fact>
    Public Sub R13_no_project_file_build_script_workflow_or_installer_script_defines_the_conformance_constant()
        Dim root As String = ConformanceSupport.RepoRoot()
        Dim found As New List(Of String)()
        FindConstant(root, root, found)
        Assert.True(found.Count = 0, "a shipping file names " & ConformanceConstant & ": " & String.Join(", ", found.ToArray()))
    End Sub

    <Fact>
    Public Sub R13_the_constant_guards_both_hooks_and_the_whole_of_the_verb_file_and_nothing_else_names_the_verbs()
        ' The verbs are compiled in only behind the constant: each table reaches them only inside the #If, and the verb names are
        ' spelled in no other shipping source (a literal outside the #If would be in the exe).
        For Each table As String In New String() {"ViewerCommandTable.vb", "ShareManagerCommandTable.vb"}
            Dim source As String = ConformanceSupport.TextOf("src", "AppCommands", table)
            Dim guarded As Integer = Regex.Matches(source, "#If REMOTE_CONFORMANCE_BUILD Then\n[^\n]*\n[^\n]*\n[^\n]*RemoteConformanceVerbs\.AddTo\(m, RemoteSince\)\n#End If").Count
            Assert.Equal(1, guarded)
            ' Every mention of the module is that one guarded call.
            Assert.Equal(1, Regex.Matches(source, "RemoteConformanceVerbs").Count)
        Next
        Dim verbFile As String = ConformanceSupport.TextOf("src", "AppCommands", "RemoteConformanceVerbs.vb")
        Assert.StartsWith("#If REMOTE_CONFORMANCE_BUILD AndAlso Not NETFRAMEWORK Then", verbFile)
        Assert.EndsWith("#End If" & vbLf, verbFile)
        Dim root As String = ConformanceSupport.RepoRoot()
        Dim leaks As New List(Of String)()
        For Each path As String In Directory.GetFiles(System.IO.Path.Combine(root, "src"), "*.vb", SearchOption.AllDirectories)
            If path.Contains("\obj\") OrElse path.Contains("\bin\") Then Continue For
            If String.Equals(System.IO.Path.GetFileName(path), "RemoteConformanceVerbs.vb", StringComparison.Ordinal) Then Continue For
            Dim text As String = File.ReadAllText(path)
            If text.Contains(ConformanceRead) OrElse text.Contains(ConformanceConfirm) Then leaks.Add(path.Substring(root.Length).TrimStart("\"c))
        Next
        Assert.True(leaks.Count = 0, "a source outside the guarded file spells a conformance verb: " & String.Join(", ", leaks.ToArray()))
    End Sub

End Class
