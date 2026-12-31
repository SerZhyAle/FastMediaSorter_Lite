Option Strict On

Imports System.IO
Imports System.Linq
Imports System.Security.Cryptography
Imports System.Text.Json.Nodes
Imports System.Text.RegularExpressions
Imports FastMediaSorterCompanion
Imports AppExitCode = Sza.AppCommandsKit.AppExitCode
Imports AppCommandResponse = FastMediaSorterCompanion.AppCommands.AppCommandResponse
Imports Sza.AppCommandsKit
Imports Xunit

''' <summary>
''' Contract SCHEDULED-OPERATIONS 0.1 rules 12, 29 and 30 (ticket FMSWIN-0935, done criteria D1a-D1e, D6a, D6b): the one-time
''' import of the old folder, scheduling switched off never touching the store, and removal never removing the list. Every
''' test runs on a temporary store and a temporary old folder.
''' </summary>
<Collection(ScheduledCollection.Name)>
Public Class ScheduledImportTests

    Private Const IdA As String = "11111111-1111-1111-1111-111111111111"
    Private Const IdB As String = "22222222-2222-2222-2222-222222222222"
    Private Const IdC As String = "33333333-3333-3333-3333-333333333333"

    Private Shared Function OperationJson(id As String, Optional extra As String = "") As String
        Return "{""id"":""" & id & """,""version"":1,""name"":""op " & id.Substring(0, 1) & """,""record"":{""lastRun"":""2026-12-01T09:00:00""}" & extra & "}"
    End Function

    Private Shared Function Hashes(folder As String) As Dictionary(Of String, String)
        Dim result As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        If Not Directory.Exists(folder) Then Return result
        For Each file As String In Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            result(Path.GetRelativePath(folder, file)) = Convert.ToHexString(SHA256.HashData(System.IO.File.ReadAllBytes(file)))
        Next
        Return result
    End Function

    Private Shared Sub SameTree(expected As Dictionary(Of String, String), actual As Dictionary(Of String, String))
        Assert.Equal(expected.Keys.OrderBy(Function(k) k), actual.Keys.OrderBy(Function(k) k))
        For Each key As String In expected.Keys
            Assert.Equal(expected(key), actual(key))
        Next
    End Sub

    Private Shared Function OldFolder(tree As ScratchTree) As String
        tree.Write("old\" & IdA & ".json", OperationJson(IdA))
        tree.Write("old\" & IdB & ".json", OperationJson(IdB, ",""retryMissedRunsAtStart"":false"))
        tree.Write("old\" & IdC & ".json", OperationJson(IdC))
        System.IO.File.WriteAllBytes(Path.Combine(tree.Dir("old", "backup-secrets"), IdA & ".dpapi"), {1, 2, 3, 250, 0, 7})
        tree.Write("old\history.log", "h1" & vbLf)
        tree.Write("old\items.log", "i1" & vbLf)
        Return Path.Combine(tree.Root, "old")
    End Function

    Private Shared Function ReadObject(file As String) As JsonObject
        Return DirectCast(JsonNode.Parse(System.IO.File.ReadAllText(file)), JsonObject)
    End Function

    <Fact>
    Public Sub D1a_the_old_folder_is_carried_once_and_set_aside()
        Using tree As New ScratchTree()
            Dim old As String = OldFolder(tree)
            Dim store As String = Path.Combine(tree.Root, "store")
            Dim blob As Byte() = System.IO.File.ReadAllBytes(Path.Combine(old, "backup-secrets", IdA & ".dpapi"))

            Assert.Equal(ScheduledImportOutcome.Imported, ScheduledImport.Run(old, store, MissedRunPolicy.RunOnceAtStart, False))

            For Each id As String In {IdA, IdB, IdC}
                Dim root As JsonObject = ReadObject(Path.Combine(store, id & ".json"))
                Assert.NotNull(root("record"))
                Assert.True(System.IO.File.Exists(Path.Combine(old, ScheduledImport.MigratedFolderName, id & ".json")))
                Assert.False(System.IO.File.Exists(Path.Combine(old, id & ".json")))
            Next
            Assert.Equal(blob, System.IO.File.ReadAllBytes(Path.Combine(store, "backup-secrets", IdA & ".dpapi")))
            Assert.Equal("h1" & vbLf, System.IO.File.ReadAllText(Path.Combine(store, "history.log")))
            Assert.Equal("i1" & vbLf, System.IO.File.ReadAllText(Path.Combine(store, "items.log")))
            Assert.True(System.IO.File.Exists(Path.Combine(old, ScheduledImport.MigratedFolderName, "backup-secrets", IdA & ".dpapi")))
            Assert.True(System.IO.File.Exists(Path.Combine(old, ScheduledImport.MigratedFolderName, "items.log")))

            Dim storeBefore = Hashes(store)
            Dim oldBefore = Hashes(old)
            Assert.Equal(ScheduledImportOutcome.NothingToImport, ScheduledImport.Run(old, store, MissedRunPolicy.Skip, True))
            SameTree(storeBefore, Hashes(store))
            SameTree(oldBefore, Hashes(old))
        End Using
    End Sub

    <Fact>
    Public Sub D1b_what_the_store_holds_is_never_replaced()
        Using tree As New ScratchTree()
            Dim old As String = OldFolder(tree)
            Dim store As String = tree.Dir("store")
            System.IO.File.WriteAllText(Path.Combine(store, IdA & ".json"), OperationJson(IdA, ",""name2"":""store's own"""))
            System.IO.File.WriteAllText(Path.Combine(store, "history.log"), "store history" & vbLf)
            System.IO.File.WriteAllText(Path.Combine(store, "items.log"), "store items" & vbLf)
            Dim before = Hashes(store)

            Assert.Equal(ScheduledImportOutcome.Imported, ScheduledImport.Run(old, store, MissedRunPolicy.RunOnceAtStart, False))

            Dim after = Hashes(store)
            For Each name As String In {IdA & ".json", "history.log", "items.log"}
                Assert.Equal(before(name), after(name))
            Next
            ' The held id's old password is not copied over the store's operation, and its old file is still set aside.
            Assert.False(System.IO.File.Exists(Path.Combine(store, "backup-secrets", IdA & ".dpapi")))
            Assert.True(System.IO.File.Exists(Path.Combine(old, ScheduledImport.MigratedFolderName, IdA & ".json")))
        End Using
    End Sub

    <Fact>
    Public Sub D1c_old_program_wide_values_seed_only_what_is_missing()
        Using tree As New ScratchTree()
            Dim old As String = OldFolder(tree)
            Dim store As String = Path.Combine(tree.Root, "store")
            Assert.Equal(ScheduledImportOutcome.Imported, ScheduledImport.Run(old, store, MissedRunPolicy.RunOnceAtStart, True))
            Assert.True(ReadObject(Path.Combine(store, IdA & ".json"))("retryMissedRunsAtStart").GetValue(Of Boolean)())
            Assert.False(ReadObject(Path.Combine(store, IdB & ".json"))("retryMissedRunsAtStart").GetValue(Of Boolean)())
            Assert.True(ReadObject(Path.Combine(store, "store.json"))("paused").GetValue(Of Boolean)())
        End Using
        Using tree As New ScratchTree()
            Dim old As String = OldFolder(tree)
            Dim store As String = tree.Dir("store")
            System.IO.File.WriteAllText(Path.Combine(store, "store.json"), "{""version"":1,""paused"":false}")
            Assert.Equal(ScheduledImportOutcome.Imported, ScheduledImport.Run(old, store, MissedRunPolicy.Skip, True))
            Assert.False(ReadObject(Path.Combine(store, IdA & ".json"))("retryMissedRunsAtStart").GetValue(Of Boolean)())
            Assert.False(ReadObject(Path.Combine(store, "store.json"))("paused").GetValue(Of Boolean)())
        End Using
    End Sub

    <Fact>
    Public Sub D1d_a_read_back_that_differs_moves_nothing_and_leaves_no_copy()
        Using tree As New ScratchTree()
            Dim old As String = OldFolder(tree)
            Dim store As String = Path.Combine(tree.Root, "store")
            Dim oldBefore = Hashes(old)
            Try
                ScheduledImport.ReadBackFilter = Function(file, bytes) If(file.EndsWith("items.log", StringComparison.OrdinalIgnoreCase), New Byte() {0}, bytes)
                Assert.Equal(ScheduledImportOutcome.ReadBackDiffers, ScheduledImport.Run(old, store, MissedRunPolicy.RunOnceAtStart, False))
            Finally
                ScheduledImport.ReadBackFilter = Nothing
            End Try
            SameTree(oldBefore, Hashes(old))
            Assert.Empty(Hashes(store).Keys.Where(Function(k) Not k.Equals("write.lock", StringComparison.OrdinalIgnoreCase)))
            Assert.Equal(ScheduledImportOutcome.Imported, ScheduledImport.Run(old, store, MissedRunPolicy.RunOnceAtStart, False))
            Assert.True(System.IO.File.Exists(Path.Combine(store, IdC & ".json")))
        End Using
    End Sub

    <Fact>
    Public Sub D1d_an_old_file_held_open_moves_nothing_and_writes_nothing()
        Using tree As New ScratchTree()
            Dim old As String = OldFolder(tree)
            Dim store As String = Path.Combine(tree.Root, "store")
            Dim oldBefore = Hashes(old)
            Using held As New FileStream(Path.Combine(old, "history.log"), FileMode.Open, FileAccess.Read, FileShare.Read)
                Assert.Equal(ScheduledImportOutcome.Failed, ScheduledImport.Run(old, store, MissedRunPolicy.RunOnceAtStart, False))
            End Using
            SameTree(oldBefore, Hashes(old))
            Assert.False(Directory.Exists(store))
            Assert.Equal(ScheduledImportOutcome.Imported, ScheduledImport.Run(old, store, MissedRunPolicy.RunOnceAtStart, False))
        End Using
    End Sub

    <Fact>
    Public Sub D1e_D6a_with_scheduling_off_nothing_touches_the_store()
        Dim previous As String = Environment.GetEnvironmentVariable(ScheduledStoreFiles.FolderVariable)
        Using tree As New ScratchTree()
            Dim old As String = OldFolder(tree)
            Dim store As String = Path.Combine(tree.Root, "absent-store")
            Dim oldBefore = Hashes(old)
            Try
                Environment.SetEnvironmentVariable(ScheduledStoreFiles.FolderVariable, store)
                ScheduledHost.OfferedOverride = Function() False
                ScheduledHost.LegacyFolder = Function() old
                ScheduledHost.Start()
                Assert.False(ScheduledHost.HasEnabledOperations())
                Assert.Equal(ScheduledImportOutcome.NothingToImport, ScheduledHost.ImportLegacy())
                Dim list As Sza.AppCommandsKit.AppCommandResponse = ShareManagerObserve.ScheduleListResponse("r1")
                Assert.NotNull(list)
                Assert.NotEqual(AppExitCode.Done, list.ExitCode)
                Assert.Equal("", New ScheduledServices().BackupPassword(IdA))
                Assert.False(Directory.Exists(store))
                SameTree(oldBefore, Hashes(old))
            Finally
                ScheduledHost.OfferedOverride = Nothing
                ScheduledHost.LegacyFolder = AddressOf ScheduledImport.LegacyFolder
                Environment.SetEnvironmentVariable(ScheduledStoreFiles.FolderVariable, previous)
            End Try
        End Using
    End Sub

    <Fact>
    Public Sub D6a_every_store_folder_caller_is_behind_the_offer_check()
        For Each file As String In ExchangeTestSupport.CompanionSources()
            Dim text As String = System.IO.File.ReadAllText(file)
            If Not text.Contains("ScheduledStore.DefaultFolder()") Then Continue For
            If file.EndsWith("ScheduledStore.vb", StringComparison.OrdinalIgnoreCase) Then Continue For
            ' Host-neutral kit session API: accepts an optional storeFolder; the Share Manager does not call it directly.
            If file.EndsWith("ScheduledKitSession.vb", StringComparison.OrdinalIgnoreCase) Then Continue For
            Assert.True(text.Contains("IsOffered()"), "Store folder read without the rule-12 check: " & Path.GetFileName(file))
        Next
        Dim host As String = ExchangeTestSupport.ReadEngineSource("ScheduledHost.vb")
        Assert.True(host.IndexOf("ImportLegacy()", host.IndexOf("Friend Sub Start()", StringComparison.Ordinal), StringComparison.Ordinal) <
                    host.IndexOf("Engine.Start()", StringComparison.Ordinal), "The import must run before the first arm.")
    End Sub

    <Fact>
    Public Sub D6b_removal_and_reset_never_name_the_store()
        Dim root As String = ExchangeTestSupport.RepoRoot()
        Dim forbidden As New Regex("ScheduledOperations|userprofile|%USERPROFILE%", RegexOptions.IgnoreCase)
        For Each name As String In {"FastMediaSorter.iss", "FastMediaSorterServer.iss"}
            Dim lines As String() = System.IO.File.ReadAllLines(Path.Combine(root, "publishing", "installer", name))
            Dim section As String = ""
            For Each line As String In lines
                Dim trimmed As String = line.Trim()
                If trimmed.StartsWith("[") AndAlso trimmed.EndsWith("]") Then section = trimmed
                If trimmed.StartsWith(";") Then Continue For
                If section = "[UninstallDelete]" OrElse section = "[UninstallRun]" Then
                    Assert.False(forbidden.IsMatch(line), name & " removes the shared store: " & line)
                End If
            Next
        Next
        For Each relative As String In {Path.Combine("src", "UiKit", "Model", "PageReset.vb"), Path.Combine("src", "UiKit", "Shell", "PageResetController.vb")}
            Dim text As String = System.IO.File.ReadAllText(Path.Combine(root, relative))
            Assert.False(forbidden.IsMatch(text) OrElse text.Contains("ScheduledStore"), relative & " names the shared store")
        Next
    End Sub

End Class
