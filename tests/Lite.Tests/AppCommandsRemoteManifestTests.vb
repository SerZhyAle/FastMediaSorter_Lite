Option Strict On

Imports System.Collections.Generic
Imports System.IO
Imports System.Text.RegularExpressions
Imports Xunit
Imports fmsl.AppCommands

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
    Private Shared ReadOnly ManagerFirstSlice As String() = {"commands", "version", "status", "show", "quit", "schedule open", "broadcast open"}

    ''' <summary>The viewer's own window verbs marked remote by FMSWIN-0630 (REMOTE-CONTROL 0.12 rule 6), in manifest order:
    ''' <c>open</c> (the rule 6 path-as-data case), the six file moves and the two slideshow verbs.</summary>
    Private Shared ReadOnly ViewerNormalVerbs As String() = {"open", "file current", "file next", "file previous", "file first", "file last", "file goto", "slideshow start", "slideshow stop"}

    ''' <summary>The Share Manager's own normal verb marked remote by FMSWIN-0630 (REMOTE-CONTROL 0.12 rule 6).</summary>
    Private Shared ReadOnly ManagerNormalVerbs As String() = {"schedule open"}

    ''' <summary>The 17 Windows `device *` verbs of REMOTE-CONTROL 0.11 rule 19 and 0.12 rules 26 and 27, the same rows in both tables.</summary>
    Private Shared ReadOnly WindowsDeviceVerbs As String() = DeviceVerbRows.Verbs

    Private Const ConformanceRead As String = "conformance read"
    Private Const ConformanceConfirm As String = "conformance confirm"
    Private Const ConformanceConstant As String = "REMOTE_CONFORMANCE_BUILD"

    Private Shared Function RemoteNames(manifest As CommandManifest) As List(Of String)
        Dim names As New List(Of String)()
        For Each spec As CommandSpec In manifest.Commands
            If spec.Remote IsNot Nothing Then names.Add(spec.Name)
        Next
        Return names
    End Function

    Private Shared Function Parsed(jsonText As String) As JsonObject
        Dim value As Object = Nothing
        Assert.True(CommandJson.TryParse(jsonText, value), "the document is not valid JSON")
        Return DirectCast(value, JsonObject)
    End Function

    ''' <summary>The entries of a document that carry the member remote: verb name -> the remote object.</summary>
    Private Shared Function RemoteMembersOf(jsonText As String) As Dictionary(Of String, JsonObject)
        Dim found As New Dictionary(Of String, JsonObject)(StringComparer.Ordinal)
        Dim commandsValue As Object = Nothing
        Assert.True(Parsed(jsonText).TryGet("commands", commandsValue))
        For Each entry As Object In DirectCast(commandsValue, List(Of Object))
            Dim o As JsonObject = DirectCast(entry, JsonObject)
            Dim remoteValue As Object = Nothing
            If o.TryGet("remote", remoteValue) Then found(o.GetString("name")) = DirectCast(remoteValue, JsonObject)
        Next
        Return found
    End Function

    <Fact>
    Public Sub The_remote_member_is_written_with_confirm_and_since_and_read_back()
        Dim viewer As Dictionary(Of String, JsonObject) = RemoteMembersOf(ViewerCommandTable.Build().ToJsonText())
        Assert.Equal(ViewerFirstSlice.Length + ViewerNormalVerbs.Length + WindowsDeviceVerbs.Length, viewer.Count)
        For Each pair As KeyValuePair(Of String, JsonObject) In viewer
            Assert.Equal("grant", pair.Value.GetString("confirm"))
            ' FMSWIN-0625: the `device *` verbs name the version that made them remote (rule 19); the first slice keeps its own.
            ' FMSWIN-0630: the viewer's own window verbs name NormalSince (0.12 rule 6).
            Dim since As String = If(Array.IndexOf(WindowsDeviceVerbs, pair.Key) >= 0, ViewerCommandTable.DeviceSince,
                                     If(Array.IndexOf(ViewerNormalVerbs, pair.Key) >= 0, ViewerCommandTable.NormalSince, ViewerCommandTable.RemoteSince))
            Assert.Equal(since, pair.Value.GetString("since"))
        Next
        Dim manager As Dictionary(Of String, JsonObject) = RemoteMembersOf(ShareManagerCommandTable.Build().ToJsonText())
        Assert.Equal(ManagerFirstSlice.Length + WindowsDeviceVerbs.Length, manager.Count)
        For Each pair As KeyValuePair(Of String, JsonObject) In manager
            Assert.Equal("grant", pair.Value.GetString("confirm"))
            Dim since As String = If(Array.IndexOf(WindowsDeviceVerbs, pair.Key) >= 0, ShareManagerCommandTable.DeviceSince,
                                     If(Array.IndexOf(ManagerNormalVerbs, pair.Key) >= 0, ShareManagerCommandTable.NormalSince, ShareManagerCommandTable.RemoteSince))
            Assert.Equal(since, pair.Value.GetString("since"))
        Next
    End Sub

    <Fact>
    Public Sub The_member_is_absent_on_every_verb_that_is_not_remote_and_since_is_written_only_when_set()
        Dim plain As New CommandManifest With {.Product = "p", .Exe = "p.exe", .CliVersion = "1.0"}
        plain.Commands.Add(New CommandSpec With {.Name = "plain", .Summary = "s", .Synopsis = "plain", .ColdStart = "oneshot", .Since = "1.0"})
        plain.Commands.Add(New CommandSpec With {.Name = "grant", .Summary = "s", .Synopsis = "grant", .ColdStart = "oneshot", .Since = "1.0",
                                                 .Remote = New CommandRemote With {.Confirm = CommandRemote.ConfirmGrant}})
        plain.Commands.Add(New CommandSpec With {.Name = "device", .Summary = "s", .Synopsis = "device", .ColdStart = "oneshot", .Since = "1.0",
                                                 .Remote = CommandRemote.Device("1.7")})
        Dim members As Dictionary(Of String, JsonObject) = RemoteMembersOf(plain.ToJsonText())
        Assert.False(members.ContainsKey("plain"))
        Assert.Equal("grant", members("grant").GetString("confirm"))
        Dim ignored As Object = Nothing
        Assert.False(members("grant").TryGet("since", ignored))
        Assert.Equal("device", members("device").GetString("confirm"))
        Assert.Equal("1.7", members("device").GetString("since"))
    End Sub

    <Fact>
    Public Sub The_remote_set_of_each_table_is_the_first_slice_the_normal_verbs_and_the_device_verbs()
        Dim expectedViewer As String() = ViewerFirstSlice.Concat(ViewerNormalVerbs).Concat(WindowsDeviceVerbs).ToArray()
        Dim expectedManager As String() = ManagerFirstSlice.Concat(WindowsDeviceVerbs).ToArray()
        Assert.Equal(expectedViewer, RemoteNames(ViewerCommandTable.Build()).ToArray())
        Assert.Equal(expectedManager, RemoteNames(ShareManagerCommandTable.Build()).ToArray())
    End Sub

    <Fact>
    Public Sub Every_remote_shipping_verb_is_safe_power_or_one_of_the_012_verbs_and_no_credential_argument_is_remote()
        ' Section 4.3 of the ticket: no reading or writing verb is remote in the shipping build, and no shipping verb is confirm device.
        ' FMSWIN-0625: the `device-power` class of REMOTE-CONTROL 0.11 rule 21 is the one further class a shipping verb may carry.
        ' FMSWIN-0630: 0.12 adds `device screenshot` of `reads-user-data` (rule 26) and `device exec` of `runs-code` (rule 27), and
        ' a Sensitive argument of a remote verb is admitted only with its explicit RemoteData marker (rule 6: `open`'s target).
        For Each manifest As CommandManifest In New CommandManifest() {ViewerCommandTable.Build(), ShareManagerCommandTable.Build()}
            For Each spec As CommandSpec In manifest.Commands
                If spec.Remote Is Nothing Then Continue For
                Dim label As String = manifest.Exe & " " & spec.Name
                Assert.True(spec.Risk = CommandRisk.Safe OrElse spec.Risk = CommandRisk.DevicePower _
                            OrElse spec.Risk = CommandRisk.ReadsUserData OrElse spec.Risk = CommandRisk.RunsCode, label & ": class " & spec.Risk)
                Assert.True(spec.Remote.Confirm = CommandRemote.ConfirmGrant, label & ": confirm " & spec.Remote.Confirm)
                Assert.False(spec.Interactive, label & ": interactive")
                For Each arg As CommandArg In spec.Args
                    Assert.True(Not arg.Sensitive OrElse arg.RemoteData, label & ": --" & arg.Name & " may carry a credential")
                Next
            Next
        Next
    End Sub

    <Fact>
    Public Sub The_command_set_version_of_each_program_is_held_and_the_since_of_the_member_stays_the_version_that_added_it()
        ' The viewer's set moved on to 1.3 (the --developer option), 1.4 (settings open, FMSWIN-0393), 1.5 (the `device *` verbs,
        ' FMSWIN-0625) and 1.6 (its own window verbs remote, FMSWIN-0630); the first-slice member stays as old as it is.
        ' The Share Manager's set moved to 1.5 (show --page), 1.6 (the `device *` verbs, FMSWIN-0625) and 1.7 (`schedule open`
        ' remote, FMSWIN-0630). APP-COMMANDS section 3: new remote verbs are a MINOR of the command set.
        Assert.Equal("1.6", ViewerCommandTable.CliVersion)
        Assert.Equal("1.2", ViewerCommandTable.RemoteSince)
        Assert.Equal("1.5", ViewerCommandTable.DeviceSince)
        Assert.Equal("1.6", ViewerCommandTable.NormalSince)
        Assert.Equal("1.7", ShareManagerCommandTable.CliVersion)
        Assert.Equal("1.4", ShareManagerCommandTable.RemoteSince)
        Assert.Equal("1.6", ShareManagerCommandTable.DeviceSince)
        Assert.Equal("1.7", ShareManagerCommandTable.NormalSince)
        Assert.Equal("1.6", ViewerCommandTable.Build().CliVersion)
        Assert.Equal("1.7", ShareManagerCommandTable.Build().CliVersion)
        ' Rule 18 of the profile: a verb is never newer than its manifest.
        For Each manifest As CommandManifest In New CommandManifest() {ViewerCommandTable.Build(), ShareManagerCommandTable.Build()}
            Dim cli As Version = Version.Parse(manifest.CliVersion)
            For Each spec As CommandSpec In manifest.Commands
                If spec.Remote Is Nothing Then Continue For
                Assert.True(Version.Parse(spec.Remote.Since) <= cli, spec.Name & ": remote.since is newer than the manifest")
            Next
        Next
    End Sub

    <Fact>
    Public Sub The_documents_on_disk_carry_the_same_remote_verbs_as_the_tables()
        Dim expectedViewer As String() = ViewerFirstSlice.Concat(ViewerNormalVerbs).Concat(WindowsDeviceVerbs).ToArray()
        Dim expectedManager As String() = ManagerFirstSlice.Concat(WindowsDeviceVerbs).ToArray()
        Dim viewer As Dictionary(Of String, JsonObject) = RemoteMembersOf(ConformanceSupport.TextOf("docs", "cli-commands.json"))
        Assert.Equal(expectedViewer, New List(Of String)(viewer.Keys).ToArray())
        Dim manager As Dictionary(Of String, JsonObject) = RemoteMembersOf(ConformanceSupport.TextOf("docs", "cli-commands.share-manager.json"))
        Assert.Equal(expectedManager, New List(Of String)(manager.Keys).ToArray())
        Dim viewerRoot As JsonObject = Parsed(ConformanceSupport.TextOf("docs", "cli-commands.json"))
        Assert.Equal("1.6", viewerRoot.GetString("cliVersion"))
        Dim managerRoot As JsonObject = Parsed(ConformanceSupport.TextOf("docs", "cli-commands.share-manager.json"))
        Assert.Equal("1.7", managerRoot.GetString("cliVersion"))
    End Sub

    <Fact>
    Public Sub The_readable_document_names_each_remote_verb_once_and_has_a_section_for_them()
        Dim text As String = ConformanceSupport.TextOf("docs", "CLI.md")
        Assert.Equal(ViewerFirstSlice.Length + ViewerNormalVerbs.Length + ManagerFirstSlice.Length + 2 * WindowsDeviceVerbs.Length,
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
        For Each manifest As CommandManifest In New CommandManifest() {ViewerCommandTable.Build(), ShareManagerCommandTable.Build()}
            Dim read As CommandSpec = manifest.Find(ConformanceRead)
            Dim confirm As CommandSpec = manifest.Find(ConformanceConfirm)
            Assert.NotNull(read)
            Assert.NotNull(confirm)
            Assert.Equal(CommandRisk.ReadsUserData, read.Risk)
            Assert.Equal(CommandRemote.ConfirmGrant, read.Remote.Confirm)
            Assert.Equal("sample", read.Returns(0).Name)
            Assert.Equal("string", read.Returns(0).Kind)
            Assert.Equal(CommandRisk.Safe, confirm.Risk)
            Assert.Equal(CommandRemote.ConfirmDevice, confirm.Remote.Confirm)
            Assert.Empty(confirm.Returns)
        Next
#Else
        For Each manifest As CommandManifest In New CommandManifest() {ViewerCommandTable.Build(), ShareManagerCommandTable.Build()}
            Assert.Null(manifest.Find(ConformanceRead))
            Assert.Null(manifest.Find(ConformanceConfirm))
            Dim text As String = manifest.ToJsonText() & manifest.ToReadableList()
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
