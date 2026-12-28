Option Strict On

Imports System.IO
Imports System.Linq
Imports System.Threading
Imports FastMediaSorterCompanion
Imports Sza.FileEngineKit
Imports Xunit

''' <summary>
''' Backup of a FileDO backup set (ticket FMSWIN-1208): the probe and the list answer, the command line, the two wire
''' actions of SCHEDULED-OPERATIONS 0.5, the checks of a save, the run and the refused restore.
''' </summary>
<Collection(ScheduledCollection.Name)>
Public Class ScheduledBackupSetTests

    Private Shared Function SetOp(Optional setName As String = "Docs") As ScheduledOperation
        Dim o As New ScheduledOperation With {
            .Id = "0123456789abcdef0123456789abcdef", .Name = "set", .Action = ScheduledAction.Backup,
            .BackupSource = BackupSourceKind.BackupSet, .BackupSetName = setName}
        o.Destination.Path = "E:\Backups"
        Return o
    End Function

    Private Shared Function TempFolder() As String
        Dim folder As String = Path.Combine(Path.GetTempPath(), "fms-1208-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(folder)
        Return folder
    End Function

    Private Shared Function Launching(runFolder As String, events As String, exitCode As Integer,
                                      seen As List(Of FillLaunch)) As ScheduledServices
        Return New ScheduledServices With {
            .Clock = Function() New DateTime(2026, 12, 24, 3, 0, 0),
            .LocateFileDo = Function() "C:\stub\filedo.exe",
            .FileDoHasBackupGenerations = Function(exe As String) True,
            .FileDoHasBackupSet = Function(exe As String) True,
            .BackupPassword = Function(id As String) "",
            .BackupRunFolder = Function() runFolder,
            .LaunchFill = Function(launch As FillLaunch, ct As CancellationToken) As FillLaunchOutcome
                              seen.Add(launch)
                              File.WriteAllText(launch.Arguments(launch.Arguments.IndexOf("--events") + 1), events)
                              Return New FillLaunchOutcome With {.Started = True, .ExitCode = exitCode}
                          End Function}
    End Function

    Private Shared Function Ended(verdict As String, Optional numbers As String = "{}") As String
        Return "{""schemaVersion"":1,""kind"":""result"",""data"":{""verdict"":""" & verdict & """,""numbers"":" & numbers & "}}" & vbLf
    End Function

    <Fact>
    Public Sub Catalog_probe_needs_the_backup_set_entry_with_run_and_list()
        Assert.True(FileDoBackupProbe.CatalogNamesBackupSet(
            "{""commands"":[{""name"":""backup set"",""options"":[""list"",""show"",""run""]}]}"))
        Assert.False(FileDoBackupProbe.CatalogNamesBackupSet("{""commands"":[{""name"":""backup set"",""options"":[""list""]}]}"))
        Assert.False(FileDoBackupProbe.CatalogNamesBackupSet("{""commands"":[{""name"":""backup"",""options"":[""run"",""list""]}]}"))
        Assert.False(FileDoBackupProbe.CatalogNamesBackupSet("not json"))
        Assert.False(FileDoBackupProbe.CatalogNamesBackupSet(""))
        Assert.False(FileDoBackupProbe.HasBackupSet("C:\no-such-folder\filedo.exe"))
    End Sub

    ' Trimmed from `filedo commands --json` (commands 1.2, FMSWIN-1227): `backup set` is only a family operation.
    Private Const FamilyCatalog As String =
        "{""schemaVersion"":1,""product"":""FileDO"",""cliVersion"":""1.2""," &
        """commands"":[{""name"":""backup"",""options"":[""to"",""gen"",""verify""]}]," &
        """families"":[{""name"":""target-first"",""operations"":[" &
        "{""name"":""backup verify"",""options"":[""--json""]}," &
        "{""name"":""backup set"",""aliases"":[],""options"":[""create"",""add"",""list"",""show"",""run"",""--events"",""--stop-file"",""--no-ui"",""--json"",""nohist""]}]}," &
        "{""name"":""fdsec"",""operations"":[]}]}"

    <Fact>
    Public Sub Catalog_probe_reads_the_family_operations()
        Assert.True(FileDoBackupProbe.CatalogNamesBackupSet(FamilyCatalog))
        Assert.False(FileDoBackupProbe.CatalogNamesBackupSet(FamilyCatalog.Replace("""run"",", "")))
        Assert.False(FileDoBackupProbe.CatalogNamesBackupSet("{""families"":[{""name"":""target-first""},1]}"))
    End Sub

    <Fact>
    Public Sub Set_names_are_read_and_another_answer_is_nothing()
        Assert.Equal(New String() {"Docs", "My photos"}, FileDoBackupProbe.ParseSetNames(
            "{""data"":{""sets"":[{""name"":""Docs""},{""name"":""My photos""},{""other"":1}]}}").ToArray())
        Assert.Empty(FileDoBackupProbe.ParseSetNames("{""data"":{""sets"":[]}}"))
        Assert.Null(FileDoBackupProbe.ParseSetNames("{""data"":{}}"))
        Assert.Null(FileDoBackupProbe.ParseSetNames("usage: filedo"))
        Assert.Null(FileDoBackupProbe.ListBackupSets("C:\no-such-folder\filedo.exe"))
    End Sub

    <Fact>
    Public Sub Set_arguments_name_the_set_and_carry_no_excludes()
        Dim args As List(Of String) = BackupCommandLine.SetArguments(
            "My photos", "E:\Bak", BackupRetentionMode.Generations, 7, 30, False, False, "s", True, "ev.jsonl", "stop")
        Assert.Equal(New String() {"backup", "set", "run", "My photos", "to", "E:\Bak", "gen", "7", "stem", "s", "sec",
                                   "pe:" & BackupCommandLine.PasswordVariable, "y", "--no-ui", "--events", "ev.jsonl",
                                   "--stop-file", "stop", "--json", "nohist"}, args.ToArray())
        Assert.DoesNotContain("--exclude-dir", args)
        Assert.DoesNotContain("--exclude-file", args)
    End Sub

    <Fact>
    Public Sub Wire_round_trip_uses_its_own_actions_that_an_older_build_parks()
        For Each pair In {(BackupRetentionMode.Generations, "backup_set"), (BackupRetentionMode.Dated, "backup_set_dated")}
            Dim op As ScheduledOperation = SetOp()
            op.BackupRetention = pair.Item1
            op.BackupExcludeDirs = "bin"
            Dim text As String = ScheduledJson.Serialize(op)
            Assert.Contains("""" & pair.Item2 & """", text)
            Assert.DoesNotContain("backupExclude", text)
            Dim read As ScheduledOperation = ScheduledJson.Deserialize(text)
            Assert.True(read.IsBackupSet)
            Assert.Equal("Docs", read.BackupSetName)
            Assert.Equal(pair.Item1, read.BackupRetention)
            Assert.Equal(ScheduledHalt.None, read.Halt)
        Next
        ' An older build knows neither token; the same rule parks any unknown one.
        Assert.Equal(ScheduledHalt.InvalidDefinition,
                     ScheduledJson.Deserialize("{""id"":""n1"",""action"":""backup_set_v2""}").Halt)
        Dim folder As ScheduledOperation = SetOp()
        folder.BackupSource = BackupSourceKind.Folder
        Assert.DoesNotContain("backupSetName", ScheduledJson.Serialize(folder))
    End Sub

    <Fact>
    Public Sub Switching_back_to_a_folder_removes_the_stored_set_name()
        Dim folder As String = TempFolder()
        Try
            Dim store As New ScheduledStore(folder)
            store.SaveDefinition(SetOp())
            Dim changed As ScheduledOperation = SetOp()
            changed.BackupSource = BackupSourceKind.Folder
            changed.BackupSetName = ""
            changed.Source.Path = "D:\Photos"
            store.SaveDefinition(changed)
            Dim stored As String = Directory.GetFiles(folder, "*.json", SearchOption.AllDirectories).
                Select(Function(f) File.ReadAllText(f)).Single(Function(t) t.Contains(changed.Id))
            Assert.DoesNotContain("backupSetName", stored)
            Assert.False(store.TryLoad(changed.Id).IsBackupSet)
        Finally
            Directory.Delete(folder, recursive:=True)
        End Try
    End Sub

    <Fact>
    Public Sub A_save_needs_a_set_name_and_asks_nothing_of_a_source_folder()
        Dim blank As ScheduledOperation = SetOp("  ")
        ScheduledValidation.Normalize(blank)
        Dim codes = ScheduledValidation.Validate(blank, Nothing).Select(Function(i) i.Code).ToList()
        Assert.Contains(ScheduledIssueCode.BackupSetMissing, codes)
        Assert.DoesNotContain(ScheduledIssueCode.SourceMissing, codes)

        Dim named As ScheduledOperation = SetOp()
        ScheduledValidation.Normalize(named)
        Assert.Empty(ScheduledValidation.Validate(named, Nothing))
    End Sub

    <Fact>
    Public Sub A_done_run_starts_the_set_verb_and_shows_the_set_name()
        Dim destination As String = TempFolder()
        Dim runs As String = TempFolder()
        Try
            Dim op As ScheduledOperation = SetOp()
            op.Destination.Path = destination
            Dim seen As New List(Of FillLaunch)()
            Dim events As String = Ended("Done", "{""files"":4,""bytes"":100,""generation"":1,""keepCount"":7}")
            Dim result As ScheduledRunResult =
                New ScheduledExecutor(Launching(runs, events, 0, seen)).Run(op, CancellationToken.None)
            Assert.Equal(ScheduledRunOutcome.Ok, result.Outcome)
            Assert.Equal(4, result.Files)
            Assert.Equal(New String() {"backup", "set", "run", "Docs", "to"}, seen.Single().Arguments.Take(5).ToArray())
            Assert.Equal("Docs", op.DescribeSource())
        Finally
            Directory.Delete(destination, recursive:=True)
            Directory.Delete(runs, recursive:=True)
        End Try
    End Sub

    <Fact>
    Public Sub Exit_11_with_a_reachable_destination_walls_on_the_set()
        Dim destination As String = TempFolder()
        Dim runs As String = TempFolder()
        Try
            Dim op As ScheduledOperation = SetOp()
            op.Destination.Path = destination
            Dim result As ScheduledRunResult =
                New ScheduledExecutor(Launching(runs, Ended("Not proven"), 11, New List(Of FillLaunch)())).Run(op, CancellationToken.None)
            Assert.Equal(ScheduledRunOutcome.Wall, result.Outcome)
            Assert.Equal("backup-set-unreachable|Docs", result.Detail)
        Finally
            Directory.Delete(destination, recursive:=True)
            Directory.Delete(runs, recursive:=True)
        End Try
    End Sub

    <Fact>
    Public Sub A_FileDO_without_the_set_verb_walls_and_starts_nothing()
        Dim destination As String = TempFolder()
        Try
            Dim op As ScheduledOperation = SetOp()
            op.Destination.Path = destination
            Dim seen As New List(Of FillLaunch)()
            Dim services As ScheduledServices = Launching(destination, "", 0, seen)
            services.FileDoHasBackupSet = Function(exe As String) False
            Dim result As ScheduledRunResult = New ScheduledExecutor(services).Run(op, CancellationToken.None)
            Assert.Equal(ScheduledRunOutcome.Wall, result.Outcome)
            Assert.StartsWith("backup-filedo-set-unsupported", result.Detail, StringComparison.Ordinal)
            Assert.Empty(seen)
        Finally
            Directory.Delete(destination, recursive:=True)
        End Try
    End Sub

    <Fact>
    Public Sub Restore_is_refused_for_a_set_operation()
        Dim state As ScheduledCommandState = ScheduledBackupRestorePolicy.CheckOperation(SetOp(), False, False)
        Assert.False(state.Enabled)
        Assert.Equal(Localization.T("Набор резервного копирования восстанавливается в самой FileDO."), state.Reason)
    End Sub

    Private NotInheritable Class SetProbeDiscoveryEnv
        Implements IFileEngineDiscoveryEnvironment

        Public ReadOnly ExePath As String
        Public Sub New(exePath As String)
            Me.ExePath = exePath
        End Sub

        Public Function GetEnvironmentVariable(name As String) As String Implements IFileEngineDiscoveryEnvironment.GetEnvironmentVariable
            If String.Equals(name, "FMS_FILEDO_EXE", StringComparison.OrdinalIgnoreCase) Then Return ExePath
            Return ""
        End Function

        Public Function FileExists(path As String) As Boolean Implements IFileEngineDiscoveryEnvironment.FileExists
            Return String.Equals(path, ExePath, StringComparison.OrdinalIgnoreCase)
        End Function

        Public Function GetLastWriteTimeUtc(path As String) As DateTime Implements IFileEngineDiscoveryEnvironment.GetLastWriteTimeUtc
            Return New DateTime(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc)
        End Function

        Public Function ResolveFinalPath(path As String) As String Implements IFileEngineDiscoveryEnvironment.ResolveFinalPath
            Return path
        End Function

        Public Function ReadInstallRecords() As IReadOnlyList(Of FileEngineInstallRecord) Implements IFileEngineDiscoveryEnvironment.ReadInstallRecords
            Return Array.Empty(Of FileEngineInstallRecord)()
        End Function

        Public Function ReadRegisteredApplicationCommand(exeName As String) As String Implements IFileEngineDiscoveryEnvironment.ReadRegisteredApplicationCommand
            Return ""
        End Function

        Public Function GetPathDirectories() As IReadOnlyList(Of String) Implements IFileEngineDiscoveryEnvironment.GetPathDirectories
            Return Array.Empty(Of String)()
        End Function

        Public Function GetRealApplicationDirectory() As String Implements IFileEngineDiscoveryEnvironment.GetRealApplicationDirectory
            Return ""
        End Function

        Public Function ProbeManifest(exePath As String, timeoutMs As Integer) As FileEngineProbeOutput Implements IFileEngineDiscoveryEnvironment.ProbeManifest
            Return New FileEngineProbeOutput With {.Started = True, .ExitCode = 0, .StandardOutput = FamilyCatalog}
        End Function
    End Class

    Private NotInheritable Class SetProbeTransport
        Implements IFileEngineProcessTransport

        Public LastRequest As FileEngineProcessRequest

        Public Function Execute(request As FileEngineProcessRequest, cancellationToken As CancellationToken) As FileEngineProcessOutput Implements IFileEngineProcessTransport.Execute
            LastRequest = request
            Return New FileEngineProcessOutput With {
                .Started = True,
                .ExitCode = 0,
                .StandardOutput = "{""schemaVersion"":1,""command"":""backup set"",""status"":""done"",""verdict"":""Done"",""exitCode"":0,""data"":{""sets"":[{""name"":""Docs""},{""name"":""Photos""}]}}"
            }
        End Function
    End Class

    <Fact>
    Public Sub BackupSet_probe_list_and_executor_use_shared_state_via_FileEngineKit()
        Const stubExe As String = "C:\Stub\filedo.exe"
        Dim transport As New SetProbeTransport()
        Dim isolation As New FileEngineIsolationOptions With {
            .ProductName = "FastMediaSorter",
            .StateDirectory = "C:\State\FastMediaSorter\filedo-state",
            .SuppressHistory = True
        }
        Try
            FileDoLocator.ConfigureForTests(New SetProbeDiscoveryEnv(stubExe), transport, isolation)
            Assert.True(FileDoBackupProbe.HasBackupSet(stubExe))
            Dim sets As List(Of String) = FileDoBackupProbe.ListBackupSets(stubExe)
            Assert.NotNull(sets)
            Assert.Equal(New String() {"Docs", "Photos"}, sets.ToArray())
            Assert.NotNull(transport.LastRequest)
            Assert.False(transport.LastRequest.EnvironmentVariables.ContainsKey("FILEDO_STATE_DIR"))
            Assert.Contains("--json", transport.LastRequest.Arguments)
            Assert.Contains("nohist", transport.LastRequest.Arguments)
        Finally
            FileDoLocator.ResetForTests()
        End Try

        Dim destination As String = TempFolder()
        Dim source As String = TempFolder()
        Dim runs As String = TempFolder()
        Try
            Dim seen As New List(Of FillLaunch)()
            Dim services As ScheduledServices = Launching(runs, Ended("Done", "{""files"":1,""bytes"":10,""generation"":1,""keepCount"":7}"), 0, seen)

            Dim setOpItem As ScheduledOperation = SetOp()
            setOpItem.Destination.Path = destination
            Assert.Equal(ScheduledRunOutcome.Ok, New ScheduledExecutor(services).Run(setOpItem, CancellationToken.None).Outcome)
            Assert.True(seen.Last().UseSharedState)
            Assert.Equal("backup set", seen.Last().OperationName)

            Dim folderOp As New ScheduledOperation With {.Id = "fedcba9876543210fedcba9876543210", .Name = "folder", .Action = ScheduledAction.Backup}
            folderOp.Source.Path = source
            folderOp.Destination.Path = destination
            Assert.Equal(ScheduledRunOutcome.Ok, New ScheduledExecutor(services).Run(folderOp, CancellationToken.None).Outcome)
            Assert.False(seen.Last().UseSharedState)
            Assert.Equal("backup", seen.Last().OperationName)
        Finally
            Directory.Delete(destination, recursive:=True)
            Directory.Delete(source, recursive:=True)
            Directory.Delete(runs, recursive:=True)
        End Try
    End Sub

End Class
