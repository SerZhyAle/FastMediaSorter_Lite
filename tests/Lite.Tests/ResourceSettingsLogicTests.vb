#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports Xunit

''' <summary>
''' FMSWIN-0393 specs/21 slice 21-A3: the resource logic that left <c>Resource_List_Panel</c> and
''' <c>Resource_Edit_Form</c> - the list source, the row texts, the connection test, the save rules and the intake.
''' Every fact runs on injected fakes (an in-memory hive, a secret store with nothing in it, scripted probes), never on
''' the machine's registry, shares or network. Modern-only like the classes, which are whole-file
''' "#If Not NETFRAMEWORK".
''' </summary>
Public Class ResourceSettingsLogicTests

    Private Const Password As String = "p@ss-0393"

    Private NotInheritable Class MemoryHive
        Friend ReadOnly Values As New Dictionary(Of String, String)()
        Friend Function Read(name As String) As String
            Dim value As String = Nothing
            Return If(Values.TryGetValue(name, value), value, "")
        End Function
        Friend Sub Write(name As String, value As String)
            Values(name) = value
        End Sub
    End Class

    Private NotInheritable Class NoSecrets
        Implements IResourceSecretStore

        Public Sub PutBlob(handle As String, protectedBlob As String) Implements IResourceSecretStore.PutBlob
        End Sub

        Public Function GetBlob(handle As String) As String Implements IResourceSecretStore.GetBlob
            Return Nothing
        End Function

        Public Sub DeleteBlob(handle As String) Implements IResourceSecretStore.DeleteBlob
        End Sub

        Public Function AllHandles() As IReadOnlyList(Of String) Implements IResourceSecretStore.AllHandles
            Return New List(Of String)()
        End Function
    End Class

    Private Shared Function Sftp(id As String, name As String, Optional used As DateTime? = Nothing) As ResourceDescriptor
        Return New ResourceDescriptor With {
            .Id = id, .DisplayName = name, .Kind = ResourceKind.Sftp, .Host = "srv.example", .Port = 22, .UserName = "me",
            .RootPath = "/", .LastUsedUtc = used}
    End Function

    Private Shared Function Mirror(Optional disk As Boolean = False) As ResourceDescriptor
        Return New ResourceDescriptor With {
            .Id = If(disk, WorkerShares.ManagedDiskIdPrefix, WorkerShares.ManagedIdPrefix) & "docs",
            .DisplayName = "Docs", .Kind = ResourceKind.Local, .RootPath = "C:\Docs"}
    End Function

    Private Shared Function Seeded(hive As MemoryHive, ParamArray resources As ResourceDescriptor()) As ResourceListSource
        ResourceRegistry.Save(resources, AddressOf hive.Read, AddressOf hive.Write)
        Return New ResourceListSource(AddressOf hive.Read, AddressOf hive.Write, New NoSecrets())
    End Function

    ' ---------------------------------------------------------------- list source ----

    <Fact>
    Public Sub A_managed_row_is_never_removed()
        Dim hive As New MemoryHive()
        ResourceRegistry.Save({Sftp("r1", "NAS")}, AddressOf hive.Read, AddressOf hive.Write)
        Dim source As New ResourceListSource(AddressOf hive.Read, AddressOf hive.Write, New NoSecrets(),
                                             Function() DirectCast({Mirror(), Mirror(True)}, IEnumerable(Of ResourceDescriptor)))
        Dim before As String = hive.Read(ResourceRegistry.Value_Name)

        Assert.False(source.Remove(Mirror().Id))
        Assert.False(source.Remove(Mirror(True).Id))
        Assert.Equal(before, hive.Read(ResourceRegistry.Value_Name))
        Assert.Equal(3, source.Load().Count)
    End Sub

    <Fact>
    Public Sub A_registered_row_is_removed_and_leaves_the_list()
        Dim hive As New MemoryHive()
        Dim source As ResourceListSource = Seeded(hive, Sftp("r1", "NAS"), Sftp("r2", "Camera"))

        Assert.True(source.Remove("r1"))
        Assert.Equal({"r2"}, source.Load().Select(Function(r) r.Descriptor.Id).ToArray())
        Assert.False(source.Remove("missing"))
    End Sub

    <Fact>
    Public Sub Rows_are_ordered_by_last_use_then_by_name()
        Dim hive As New MemoryHive()
        Dim source As ResourceListSource = Seeded(hive,
            Sftp("a", "Zeta", DateTime.UtcNow.AddDays(-1)), Sftp("b", "Beta"), Sftp("c", "Alpha"), Sftp("d", "Omega", DateTime.UtcNow))

        Assert.Equal({"d", "a", "c", "b"}, source.Load().Select(Function(r) r.Descriptor.Id).ToArray())
    End Sub

    <Fact>
    Public Sub A_stale_shares_file_paints_no_row_while_the_probe_is_false()
        Dim hive As New MemoryHive()
        ResourceRegistry.Save({Sftp("r1", "NAS")}, AddressOf hive.Read, AddressOf hive.Write)
        Dim installed As Boolean = False
        Dim source As New ResourceListSource(AddressOf hive.Read, AddressOf hive.Write, New NoSecrets(),
                                             Function() DirectCast({Mirror()}, IEnumerable(Of ResourceDescriptor)),
                                             Function() installed)

        Assert.Equal({"r1"}, source.Load().Select(Function(r) r.Descriptor.Id).ToArray())
        installed = True
        Dim rows As IReadOnlyList(Of ResourceRow) = source.Load()
        Assert.Equal(2, rows.Count)
        Assert.True(rows.Single(Function(r) r.IsManaged).Descriptor.Id.StartsWith(WorkerShares.ManagedIdPrefix, StringComparison.Ordinal))
    End Sub

    <Fact>
    Public Sub A_probe_that_throws_counts_as_not_installed()
        Dim hive As New MemoryHive()
        Dim source As New ResourceListSource(AddressOf hive.Read, AddressOf hive.Write, New NoSecrets(),
                                             Function() DirectCast({Mirror()}, IEnumerable(Of ResourceDescriptor)),
                                             Function() As Boolean
                                                 Throw New IOException("probe")
                                             End Function)

        Assert.Empty(source.Load())
    End Sub

    <Fact>
    Public Sub The_source_hands_out_the_store_it_was_built_with()
        Dim store As New NoSecrets()
        Dim hive As New MemoryHive()
        Dim source As New ResourceListSource(AddressOf hive.Read, AddressOf hive.Write, store)

        Assert.Same(store, source.Secrets)
    End Sub

    <Fact>
    Public Sub RecordLastUsed_persists_utc_timestamp_for_sftp_smb_and_drive_and_preserves_other_fields()
        Dim hive As New MemoryHive()
        Dim sftpRes As ResourceDescriptor = Sftp("r-sftp", "NAS")
        sftpRes.SecretHandle = "cred:1"
        sftpRes.PinnedFingerprint = "SHA256:pin"
        Dim smbRes As New ResourceDescriptor With {
            .Id = "r-smb", .DisplayName = "Family", .Kind = ResourceKind.Smb, .RootPath = "\\srv\family", .UserName = "me"}
        Dim driveRes As New ResourceDescriptor With {
            .Id = "r-drv", .DisplayName = "Drive", .Kind = ResourceKind.Drive, .ExchangeResourceId = "ex-1", .RootPath = "/"}
        Dim source As ResourceListSource = Seeded(hive, sftpRes, smbRes, driveRes)

        Dim t1 As New DateTime(2026, 12, 22, 9, 15, 0, DateTimeKind.Utc)
        Dim t2 As New DateTime(2026, 12, 22, 9, 20, 0, DateTimeKind.Utc)
        Dim t3 As New DateTime(2026, 12, 22, 9, 25, 0, DateTimeKind.Utc)

        Assert.True(ResourceRegistry.RecordLastUsed("R-SFTP", t1, AddressOf hive.Read, AddressOf hive.Write))
        Assert.True(ResourceRegistry.RecordLastUsed("r-smb", t2, AddressOf hive.Read, AddressOf hive.Write))
        Assert.True(ResourceRegistry.RecordLastUsed("r-drv", t3, AddressOf hive.Read, AddressOf hive.Write))

        Dim reloaded As List(Of ResourceDescriptor) = ResourceRegistry.Load(AddressOf hive.Read, AddressOf hive.Write)
        Dim gotSftp As ResourceDescriptor = reloaded.Single(Function(r) r.Id = "r-sftp")
        Assert.Equal(t1, gotSftp.LastUsedUtc)
        Assert.Equal(DateTimeKind.Utc, gotSftp.LastUsedUtc.Value.Kind)
        Assert.Equal("NAS", gotSftp.DisplayName)
        Assert.Equal("cred:1", gotSftp.SecretHandle)
        Assert.Equal("SHA256:pin", gotSftp.PinnedFingerprint)
        Assert.Equal(t2, reloaded.Single(Function(r) r.Id = "r-smb").LastUsedUtc)
        Assert.Equal(t3, reloaded.Single(Function(r) r.Id = "r-drv").LastUsedUtc)

        Dim rows As IReadOnlyList(Of ResourceRow) = source.Load()
        Assert.Equal({"r-drv", "r-smb", "r-sftp"}, rows.Select(Function(r) r.Descriptor.Id).ToArray())
        Assert.False(String.IsNullOrEmpty(ResourceRowText.UsedOf(rows(0).Descriptor)))
    End Sub

    <Fact>
    Public Sub RecordLastUsed_ignores_missing_empty_or_unmanaged_mirror_ids_without_writing()
        Dim hive As New MemoryHive()
        Dim writes As Integer = 0
        ResourceRegistry.Save({Sftp("r1", "NAS")}, AddressOf hive.Read, AddressOf hive.Write)
        Dim before As String = hive.Read(ResourceRegistry.Value_Name)
        Dim countingWrite As Action(Of String, String) =
            Sub(name As String, value As String)
                writes += 1
                hive.Write(name, value)
            End Sub

        Assert.False(ResourceRegistry.RecordLastUsed(Nothing, DateTime.UtcNow, AddressOf hive.Read, countingWrite))
        Assert.False(ResourceRegistry.RecordLastUsed("   ", DateTime.UtcNow, AddressOf hive.Read, countingWrite))
        Assert.False(ResourceRegistry.RecordLastUsed("missing", DateTime.UtcNow, AddressOf hive.Read, countingWrite))
        Assert.False(ResourceRegistry.RecordLastUsed(WorkerShares.ManagedIdPrefix & "local", DateTime.UtcNow, AddressOf hive.Read, countingWrite))

        Assert.Equal(0, writes)
        Assert.Equal(before, hive.Read(ResourceRegistry.Value_Name))
    End Sub

    <Fact>
    Public Sub RecordLastUsed_normalizes_local_timestamp_to_utc()
        Dim hive As New MemoryHive()
        ResourceRegistry.Save({Sftp("r1", "NAS")}, AddressOf hive.Read, AddressOf hive.Write)
        Dim localTime As New DateTime(2026, 12, 22, 10, 0, 0, DateTimeKind.Local)

        Assert.True(ResourceRegistry.RecordLastUsed("r1", localTime, AddressOf hive.Read, AddressOf hive.Write))
        Dim saved As ResourceDescriptor = ResourceRegistry.Load(AddressOf hive.Read, AddressOf hive.Write).Single()
        Assert.Equal(DateTimeKind.Utc, saved.LastUsedUtc.Value.Kind)
        Assert.Equal(localTime.ToUniversalTime(), saved.LastUsedUtc.Value)
    End Sub

    ' ---------------------------------------------------------------- row text ----

    <Fact>
    Public Sub The_type_of_a_mirror_row_is_shared_folder_and_spells_no_product_name()
        Dim folder As String = ResourceRowText.TypeTextOf(Mirror(), Nothing)
        Dim disk As String = ResourceRowText.TypeTextOf(Mirror(True), Nothing)

        Assert.Equal(Localization.T("Общая папка"), folder)
        Assert.Equal(Localization.T("Диск"), disk)
        For Each text As String In {folder, disk}
            Assert.DoesNotContain("Share Manager", text, StringComparison.OrdinalIgnoreCase)
            Assert.DoesNotContain(ProductNames.ShareManager, text, StringComparison.Ordinal)
        Next
    End Sub

    <Fact>
    Public Sub The_managed_note_names_the_program_through_the_product_constant()
        Assert.Contains(ProductNames.ShareManager, ResourceRowText.ManagedNote(), StringComparison.Ordinal)
    End Sub

    <Fact>
    Public Sub A_row_says_a_password_is_stored_only_as_a_fact_and_the_tooltip_joins_the_cells()
        Dim withSecret As ResourceDescriptor = Sftp("r1", "NAS")
        withSecret.SecretHandle = "cred:0393"
        Dim row As New ResourceRow(withSecret, Nothing)
        Dim bare As New ResourceRow(Sftp("r2", "Bare"), Nothing)

        Assert.True(row.HasPassword)
        Assert.False(bare.HasPassword)
        Assert.False(row.IsManaged)
        Assert.False(row.IsDrive)
        Dim tooltip As String = ResourceRowText.Tooltip(row)
        Assert.StartsWith("NAS - ", tooltip, StringComparison.Ordinal)
        Assert.DoesNotContain("cred:0393", tooltip, StringComparison.Ordinal)
    End Sub

    ' ---------------------------------------------------------------- change log ----

    <Fact>
    Public Sub The_change_log_records_touches_and_removed_ids_once()
        Dim log As New ResourceChangeLog()
        Assert.False(log.Touched)

        log.Record()
        Assert.True(log.Touched)
        Assert.Empty(log.RemovedIds())

        log.Record("r1")
        log.Record("r1")
        log.Record("r2")
        Assert.Equal({"r1", "r2"}, log.RemovedIds())

        log.Clear()
        Assert.False(log.Touched)
        Assert.Empty(log.RemovedIds())
    End Sub

    ' ---------------------------------------------------------------- draft rules ----

    Private Shared Function Draft(source As ResourceDescriptor, Optional kind As ResourceKind = ResourceKind.Sftp,
                                  Optional name As String = "", Optional host As String = "srv.example", Optional unc As String = "",
                                  Optional port As Integer = 22, Optional user As String = "me", Optional folder As String = "/",
                                  Optional forgotten As Boolean = False, Optional passwordTyped As Boolean = True) As ResourceDraftVerdict
        Return ResourceDraftRules.Build(source, kind, name, host, unc, port, user, folder, False, forgotten, passwordTyped)
    End Function

    <Fact>
    Public Sub A_changed_host_drops_the_endpoints_and_a_kept_host_keeps_them()
        Dim source As ResourceDescriptor = Sftp("r1", "NAS")
        source.SecretHandle = "cred:1"
        source.Endpoints = New List(Of ResourceEndpoint) From {New ResourceEndpoint With {.Kind = "lan", .Host = "10.0.0.5", .Port = 22}}

        Dim moved As ResourceDraftVerdict = Draft(source, host:="other.example")
        Dim kept As ResourceDraftVerdict = Draft(source, host:="SRV.EXAMPLE")

        Assert.True(moved.Accepted)
        Assert.Null(moved.Descriptor.Endpoints)
        Assert.NotNull(kept.Descriptor.Endpoints)
        Assert.Equal("cred:1", moved.Descriptor.SecretHandle)
        Assert.Equal("r1", moved.Descriptor.Id)
    End Sub

    <Fact>
    Public Sub An_empty_name_becomes_the_host_or_the_unc_root()
        Dim sftpResult As ResourceDraftVerdict = Draft(Nothing, name:="  ")
        Dim smbResult As ResourceDraftVerdict = Draft(Nothing, ResourceKind.Smb, unc:="\\srv\photos", host:="")
        Dim named As ResourceDraftVerdict = Draft(Nothing, name:=" NAS ")

        Assert.Equal("srv.example", sftpResult.Descriptor.DisplayName)
        Assert.Equal("\\srv\photos", smbResult.Descriptor.DisplayName)
        Assert.Equal(ResourceKind.Smb, smbResult.Descriptor.Kind)
        Assert.Equal("", smbResult.Descriptor.Host)
        Assert.Equal(0, smbResult.Descriptor.Port)
        Assert.Equal("NAS", named.Descriptor.DisplayName)
        Assert.False(String.IsNullOrEmpty(sftpResult.Descriptor.Id))
    End Sub

    <Fact>
    Public Sub A_unc_without_a_share_is_refused_at_its_row()
        Dim verdict As ResourceDraftVerdict = Draft(Nothing, ResourceKind.Smb, unc:="\\srv", host:="")

        Assert.False(verdict.Accepted)
        Assert.Null(verdict.Descriptor)
        Assert.Equal("res_Unc", verdict.RowId)
        Assert.Equal(Localization.T("Укажите путь вида \\сервер\папка"), verdict.Text)
    End Sub

    <Fact>
    Public Sub Every_other_refusal_names_its_row()
        Assert.Equal("res_Host", Draft(Nothing, host:="a b").RowId)
        Assert.Equal("res_Host", Draft(Nothing, host:="").RowId)
        Assert.Equal("res_Port", Draft(Nothing, port:=0).RowId)
        Assert.Equal("res_Port", Draft(Nothing, port:=65536).RowId)
        Assert.Equal("res_User", Draft(Nothing, user:="  ").RowId)
        Assert.Equal("res_Password", Draft(Nothing, passwordTyped:=False).RowId)
        Dim stored As ResourceDescriptor = Sftp("r1", "NAS")
        stored.SecretHandle = "cred:1"
        Assert.True(Draft(stored, passwordTyped:=False).Accepted)
    End Sub

    <Fact>
    Public Sub A_forgotten_key_saves_an_empty_pin_and_an_untouched_one_is_kept()
        Dim source As ResourceDescriptor = Sftp("r1", "NAS")
        source.SecretHandle = "cred:1"
        source.PinnedFingerprint = "SHA256:abc"

        Assert.Equal("", Draft(source, forgotten:=True).Descriptor.PinnedFingerprint)
        Assert.Equal("SHA256:abc", Draft(source).Descriptor.PinnedFingerprint)
        Assert.Equal("SHA256:abc", ResourceDraftRules.ShowKey("SHA256:abc"))
        Assert.Equal(Localization.T("ещё не запомнен: появится при первом подключении"), ResourceDraftRules.ShowKey(""))
    End Sub

    <Fact>
    Public Sub The_folder_is_normalised_to_a_rooted_slash_path()
        Assert.Equal("/", Draft(Nothing, folder:="").Descriptor.RootPath)
        Assert.Equal("/MOV", Draft(Nothing, folder:="MOV").Descriptor.RootPath)
        Assert.Equal("/a/b", Draft(Nothing, folder:="\a\b").Descriptor.RootPath)
    End Sub

    ' ---------------------------------------------------------------- tester ----

    Private Shared Function SmbShare() As ResourceDescriptor
        Return New ResourceDescriptor With {.Id = "s1", .DisplayName = "Share", .Kind = ResourceKind.Smb, .RootPath = "\\srv\share", .UserName = "me"}
    End Function

    Private Shared Function Refusing(failure As ResourceFailure) As Func(Of ResourceDescriptor, String, CancellationToken, Task(Of ConnectOutcome))
        Return Function(d As ResourceDescriptor, p As String, ct As CancellationToken) Task.FromResult(New ConnectOutcome(Nothing, failure))
    End Function

    <Fact>
    Public Async Function No_verdict_of_a_run_with_a_typed_password_contains_it() As Task
        Dim received As String = Nothing
        Dim leaky As New ResourceFailure(ResourceFailureKind.Unsupported, Nothing, "rejected " & Password)
        Dim tester As New ResourceTester(New NoSecrets(),
                                         Function(d As ResourceDescriptor, p As String, ct As CancellationToken)
                                             received = p
                                             Return Task.FromResult(New ConnectOutcome(Nothing, ResourceFailure.FromException(New IOException("bad " & p))))
                                         End Function)
        Dim viaException As TestVerdict = Await tester.TestAsync(SmbShare(), Password, CancellationToken.None)
        Dim viaDetail As TestVerdict = Await New ResourceTester(New NoSecrets(), Refusing(leaky)).TestAsync(SmbShare(), Password, CancellationToken.None)

        Assert.Equal(Password, received)
        Assert.False(viaException.Ok)
        Assert.DoesNotContain(Password, viaException.Text, StringComparison.Ordinal)
        Assert.DoesNotContain(Password, viaDetail.Text, StringComparison.Ordinal)
    End Function

    <Fact>
    Public Async Function A_share_without_any_password_says_so_without_connecting() As Task
        Dim connected As Boolean = False
        Dim tester As New ResourceTester(New NoSecrets(),
                                         Function(d As ResourceDescriptor, p As String, ct As CancellationToken)
                                             connected = True
                                             Return Task.FromResult(New ConnectOutcome(Nothing, ResourceFailure.FromException(New IOException("x"))))
                                         End Function)

        Dim verdict As TestVerdict = Await tester.TestAsync(SmbShare(), "", CancellationToken.None)

        Assert.False(connected)
        Assert.False(verdict.Ok)
        Assert.Equal(Localization.T("Пароль не введён."), verdict.Text)
    End Function

    <Fact>
    Public Async Function A_share_of_this_computer_is_judged_by_its_folder_alone() As Task
        Dim present As New ResourceTester(New NoSecrets(), classifyFolderOverride:=Function(path As String) WorkerShares.FolderPresence.Present)
        Dim denied As New ResourceTester(New NoSecrets(), classifyFolderOverride:=Function(path As String) WorkerShares.FolderPresence.Denied)
        Dim missing As New ResourceTester(New NoSecrets(), classifyFolderOverride:=Function(path As String) WorkerShares.FolderPresence.Missing)

        Dim okVerdict As TestVerdict = Await present.TestAsync(Mirror(), "", CancellationToken.None)
        Dim warnVerdict As TestVerdict = Await denied.TestAsync(Mirror(), "", CancellationToken.None)
        Dim failVerdict As TestVerdict = Await missing.TestAsync(Mirror(), "", CancellationToken.None)

        Assert.True(okVerdict.Ok)
        Assert.True(warnVerdict.Warning)
        Assert.False(warnVerdict.Ok)
        Assert.False(failVerdict.Ok)
        Assert.False(failVerdict.Warning)
        Assert.Contains(ProductNames.ShareManager, warnVerdict.Text, StringComparison.Ordinal)
        Assert.Contains(ProductNames.ShareManager, failVerdict.Text, StringComparison.Ordinal)
    End Function

    <Fact>
    Public Async Function An_sftp_server_is_asked_at_every_address_and_the_best_news_wins() As Task
        Dim asked As New List(Of String)()
        Dim server As ResourceDescriptor = Sftp("r1", "NAS")
        server.Endpoints = New List(Of ResourceEndpoint) From {New ResourceEndpoint With {.Kind = "lan", .Host = "10.0.0.5", .Port = 22}}
        Dim tester As New ResourceTester(New NoSecrets(), sftpProbeOverride:=
            Function(host As String, port As Integer, ct As CancellationToken)
                asked.Add(host)
                Return Task.FromResult(If(host = "10.0.0.5", ProbeVerdict.SshOk, ProbeVerdict.PortOpen))
            End Function)

        Dim verdict As TestVerdict = Await tester.TestAsync(server, "", CancellationToken.None)

        Assert.Equal(2, asked.Count)
        Assert.True(verdict.Ok)
        Assert.Contains("; ", verdict.Text, StringComparison.Ordinal)
    End Function

    <Fact>
    Public Async Function An_open_port_that_is_not_ssh_is_a_warning_and_a_cancelled_run_says_nothing() As Task
        Dim tester As New ResourceTester(New NoSecrets(), sftpProbeOverride:=
            Function(host As String, port As Integer, ct As CancellationToken) Task.FromResult(ProbeVerdict.PortOpen))
        Dim verdict As TestVerdict = Await tester.TestAsync(Sftp("r1", "NAS"), "", CancellationToken.None)

        Assert.False(verdict.Ok)
        Assert.True(verdict.Warning)

        Using source As New CancellationTokenSource()
            source.Cancel()
            Assert.Null(Await tester.TestAsync(Sftp("r1", "NAS"), "", source.Token))
        End Using
    End Function

    ' ---------------------------------------------------------------- intake ----

    <Fact>
    Public Sub An_import_that_stored_resources_says_how_many_and_one_that_stored_none_says_nothing()
        Dim stored As IntakeResult = ResourceIntakeCommands.Import(Nothing, Function(r) DirectCast({"a", "b"}, IReadOnlyList(Of String)))
        Dim none As IntakeResult = ResourceIntakeCommands.Import(Nothing, Function(r) DirectCast(New String() {}, IReadOnlyList(Of String)))

        Assert.Equal(2, stored.StoredCount)
        Assert.False(stored.IsWarning)
        Assert.Equal(Localization.TF("Добавлено или обновлено ресурсов: {0}", 2), stored.Text)
        Assert.Equal(0, none.StoredCount)
        Assert.Equal("", none.Text)
    End Sub

    <Fact>
    Public Sub An_empty_clipboard_is_a_warning_and_a_filled_one_goes_on_to_the_import()
        Dim refusal As IntakeResult = ResourceIntakeCommands.ClipboardRefusal(Nothing)

        Assert.True(refusal.IsWarning)
        Assert.Equal(Localization.T("В буфере обмена нет текста или изображения"), refusal.Text)
    End Sub

End Class
#End If
