Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' Ticket FMSWIN-0400, part 11-E1: the phone code builder, its access key, the file name and the QR picture over in-memory
''' status and rows. No fact reads or writes the registry, starts the worker, opens a window or touches the clipboard: the
''' folders carry their own parameters (the builder never asks the store), so nothing is read from disk either.
''' </summary>
<Collection(UiLanguageCollection.Name)>
Public Class PhoneCodeBuilderTests

    Private Const Password As String = "s3cr3t-pw-7731"

    Private Shared Function Status(Optional reach As WorkerReachability = Nothing) As WorkerStatus
        Return New WorkerStatus With {
            .Running = True,
            .ListenPort = 2222,
            .Username = "fms",
            .Password = Password,
            .Fingerprint = "SHA256:8f6TQvCbXjDMOyu4A9JzKcWlEHmR5pNsGgVaU2wYqhk",
            .Roots = New List(Of ShareFolder) From {
                New ShareFolder With {.name = "Photos", .hostPath = "C:\__fms_phone_code__\Photos"},
                New ShareFolder With {.name = "Music", .hostPath = "C:\__fms_phone_code__\Music"}
            },
            .Reachability = If(reach, New WorkerReachability With {.LanAddress = "192.168.1.50"})
        }
    End Function

    Private Shared Function Row(hostPath As String, name As String, Optional served As Boolean = True, Optional label As String = "") As FolderRow
        Return New FolderRow With {.HostPath = hostPath, .Name = name, .Served = served, .Params = New ShareRootParams With {.Label = label}}
    End Function

    Private Shared Function Photos(Optional served As Boolean = True, Optional label As String = "") As FolderRow
        Return Row("C:\__fms_phone_code__\Photos", "Photos", served, label)
    End Function

    Private Shared Function Music(Optional served As Boolean = True) As FolderRow
        Return Row("C:\__fms_phone_code__\Music", "Music", served)
    End Function

    ' No test reads this PC's own "LAN only" setting.
    Private Shared Function NewBuilder() As PhoneCodeBuilder
        Return New PhoneCodeBuilder() With {.ServerLanOnly = Function() False}
    End Function

    <Fact>
    Public Sub A_server_limited_to_the_local_network_keeps_the_internet_address_out_of_every_code()
        Dim reach As New WorkerReachability With {.LanAddress = "192.168.1.50", .ExternalHost = "203.0.113.5"}
        Dim builder As PhoneCodeBuilder = NewBuilder()
        builder.ServerLanOnly = Function() True
        Dim json As String = builder.Build(Status(reach), New List(Of FolderRow) From {Photos()}).Code.Json
        Assert.DoesNotContain("203.0.113.5", json)
        Assert.Contains("192.168.1.50", json)
    End Sub

    <Fact>
    Public Sub No_served_folder_gives_the_sentence_and_no_code()
        Dim builder As PhoneCodeBuilder = NewBuilder()
        For Each rows As List(Of FolderRow) In New List(Of List(Of FolderRow)) From {
            New List(Of FolderRow)(),
            New List(Of FolderRow) From {Photos(served:=False)},
            New List(Of FolderRow) From {Row("D:\not-a-root", "Elsewhere")}}
            Dim result As PhoneCodeResult = builder.Build(Status(), rows)
            Assert.Null(result.Code)
            Assert.Null(builder.Last)
            Assert.Equal(PhoneCodeRefusal.NoFolder, result.Refusal)
            Assert.Equal(Localization.T("Отметьте хотя бы одну папку."), result.Text)
        Next
    End Sub

    <Fact>
    Public Sub A_row_the_worker_has_no_root_for_is_asked_for_but_not_covered()
        Dim result As PhoneCodeResult = NewBuilder().Build(Status(),
            New List(Of FolderRow) From {Photos(), Row("D:\not-a-root", "Elsewhere")})
        Assert.NotNull(result.Code)
        Assert.Equal(New String() {"C:\__fms_phone_code__\Photos"}, result.Selection.Selected.Select(Function(r) r.hostPath).ToArray())
        Assert.Equal(2, result.Selection.RequestedPaths.Count)
    End Sub

    <Fact>
    Public Sub NoPassword_leaves_the_password_out_of_the_json_and_the_text()
        Dim builder As New PhoneCodeBuilder() With {.ServerLanOnly = Function() False, .NoPassword = True}
        Dim result As PhoneCodeResult = builder.Build(Status(), New List(Of FolderRow) From {Photos()})
        Assert.NotNull(result.Code)
        Assert.False(result.Code.PasswordIncluded)
        Assert.DoesNotContain(Password, result.Code.Json)
        Assert.Contains("""password"":""""", result.Code.Json)
        Assert.Equal(Localization.T("Пароль в код не включён. Скопируйте его кнопкой в группе «Доступ с телефона»."), result.Text)
        Assert.DoesNotContain(Password, result.Text)
        Assert.Same(result.Code, builder.Last)
    End Sub

    <Fact>
    Public Sub The_default_code_carries_the_password_and_says_nothing()
        Dim builder As PhoneCodeBuilder = NewBuilder()
        Dim result As PhoneCodeResult = builder.Build(Status(), New List(Of FolderRow) From {Photos(), Music()})
        Assert.True(result.Code.PasswordIncluded)
        Assert.Contains("""password"":""" & Password & """", result.Code.Json)
        Assert.Equal("", result.Text)
        Assert.False(result.Code.TooBigForQr)
        Assert.NotNull(result.Code.Qr)
        Assert.True(result.Code.Qr.PixelSize > 0)
        Assert.Equal(New Byte() {&H89, &H50, &H4E, &H47}, result.Code.Qr.Png.Take(4).ToArray())
    End Sub

    <Fact>
    Public Sub LanOnly_keeps_the_internet_address_out_of_the_code()
        Dim reach As New WorkerReachability With {.LanAddress = "192.168.1.50", .ExternalHost = "203.0.113.5"}
        Dim rows As New List(Of FolderRow) From {Photos()}
        Dim lanOnly As New PhoneCodeBuilder() With {.ServerLanOnly = Function() False, .LanOnly = True}
        Assert.Contains("203.0.113.5", NewBuilder().Build(Status(reach), rows).Code.Json)
        Assert.DoesNotContain("203.0.113.5", lanOnly.Build(Status(reach), rows).Code.Json)
    End Sub

    <Fact>
    Public Sub A_malformed_key_fingerprint_is_refused_with_its_own_sentence()
        Dim bad As WorkerStatus = Status()
        bad.Fingerprint = "SHA256:abc123"
        Dim result As PhoneCodeResult = NewBuilder().Build(bad, New List(Of FolderRow) From {Photos()})
        Assert.Null(result.Code)
        Assert.Equal(PhoneCodeRefusal.BadFingerprint, result.Refusal)
        Assert.Equal(Localization.T("Отпечаток ключа сервера неверен. Перезапустите общий доступ и повторите попытку."), result.Text)
    End Sub

    <Fact>
    Public Sub The_builder_copies_the_parameters_and_blanks_a_label_equal_to_the_folder_name()
        Dim named As FolderRow = Photos(label:="Photos")
        Dim own As FolderRow = Music()
        own.Params.Label = "Family music"
        Dim selection As PhoneCodeSelection = PhoneCodeBuilder.SelectFolders(Status(), New List(Of FolderRow) From {named, own})
        Assert.Equal("", selection.PerRoot("C:\__fms_phone_code__\Photos").Label)
        Assert.Equal("Family music", selection.PerRoot("C:\__fms_phone_code__\Music").Label)
        Assert.Equal("Photos", named.Params.Label)   ' the caller's row is not consumed
        Assert.NotSame(named.Params, selection.PerRoot("C:\__fms_phone_code__\Photos"))
    End Sub

    <Fact>
    Public Sub The_revision_key_moves_with_the_switches_and_the_parameters()
        Dim rows As New List(Of FolderRow) From {Photos()}
        Dim selection As PhoneCodeSelection = PhoneCodeBuilder.SelectFolders(Status(), rows)
        Dim key As String = PhoneCodeAccessCheck.AccessKeyOf(selection.Selected, "User")
        Dim plain As String = NewBuilder().RevisionKey(selection, key)
        Dim lanOnly As New PhoneCodeBuilder() With {.ServerLanOnly = Function() False, .LanOnly = True}
        Dim noPassword As New PhoneCodeBuilder() With {.ServerLanOnly = Function() False, .NoPassword = True}
        Assert.NotEqual(plain, lanOnly.RevisionKey(selection, key))
        Assert.NotEqual(plain, noPassword.RevisionKey(selection, key))
        rows(0).Params.Label = "Renamed"
        Assert.NotEqual(plain, NewBuilder().RevisionKey(PhoneCodeBuilder.SelectFolders(Status(), rows), key))
        Assert.NotEqual(plain, NewBuilder().RevisionKey(selection, PhoneCodeAccessCheck.AccessKeyOf(selection.Selected, "SystemService")))
    End Sub

    <Fact>
    Public Sub The_access_key_names_the_mode_and_each_root_with_its_write_flag()
        Dim roots As New List(Of ShareFolder) From {
            New ShareFolder With {.hostPath = "C:\a", .readOnly = True},
            New ShareFolder With {.hostPath = "C:\b", .readOnly = False}}
        Assert.Equal("mode=User" & vbLf & "C:\a|ro" & vbLf & "C:\b|rw" & vbLf, PhoneCodeAccessCheck.AccessKeyOf(roots, "User"))
    End Sub

    <Fact>
    Public Sub The_suggested_file_name_is_the_one_folder_or_nothing()
        Assert.Equal("Photos", PhoneCodeFiles.SuggestedName(New List(Of FolderRow) From {Photos()}))
        Assert.Equal("Holiday", PhoneCodeFiles.SuggestedName(New List(Of FolderRow) From {Photos(label:="Holiday")}))
        Assert.Equal("", PhoneCodeFiles.SuggestedName(New List(Of FolderRow) From {Photos(), Music()}))
        Assert.Equal("Music", PhoneCodeFiles.SuggestedName(New List(Of FolderRow) From {Photos(served:=False), Music()}))
        Assert.Equal("", PhoneCodeFiles.SuggestedName(Nothing))
    End Sub

    <Fact>
    Public Sub The_qr_picture_reads_its_size_from_the_png_header_and_no_bytes_make_no_picture()
        Assert.Null(QrCodeImage.FromPng(Nothing))
        Assert.Null(QrCodeImage.FromPng(New Byte() {}))
        Assert.Equal(0, QrCodeImage.FromPng(New Byte() {1, 2, 3}).PixelSize)
        Dim png As Byte() = {&H89, &H50, &H4E, &H47, &HD, &HA, &H1A, &HA, 0, 0, 0, &HD, &H49, &H48, &H44, &H52, 0, 0, 1, &H2C, 0, 0, 1, &H2C}
        Assert.Equal(300, QrCodeImage.FromPng(png).PixelSize)
    End Sub

    <Fact>
    Public Async Function BuildAsync_answers_what_Build_answers() As System.Threading.Tasks.Task
        Dim result As PhoneCodeResult = Await NewBuilder().BuildAsync(Status(), New List(Of FolderRow) From {Photos()}, CancellationToken.None)
        Assert.NotNull(result.Code)
        Using cts As New CancellationTokenSource()
            cts.Cancel()
            Await Assert.ThrowsAnyAsync(Of OperationCanceledException)(
                Function() NewBuilder().BuildAsync(Status(), New List(Of FolderRow) From {Photos()}, cts.Token))
        End Using
    End Function

    <Fact>
    Public Async Function Recheck_uses_the_retry_budget_after_a_timeout() As System.Threading.Tasks.Task
        Dim budgets As New List(Of TimeSpan)()
        Dim check As New PhoneCodeAccessCheck(Function() True, Nothing) With {
            .ScanOverride = Function(roots, budget, forService)
                                budgets.Add(budget)
                                Return New FolderAccess.SubtreeScan With {.Completed = budgets.Count > 1}
                            End Function}
        Assert.Equal(PhoneCodeAccessCheck.Access_Check_Budget, check.CurrentBudget)

        Dim rows As New List(Of FolderRow) From {Photos()}
        Dim first As AccessCheckResult = Await check.RunAsync(rows, Status(), CancellationToken.None)
        Assert.False(first.Finished)
        Assert.Equal(PreflightState.TimedOut, first.State)

        Dim retried As AccessCheckResult = Await check.RetryAsync(rows, Status(), CancellationToken.None)
        Assert.True(retried.Finished)
        Assert.Equal(PreflightState.Allowed, retried.State)
        Assert.Equal(PhoneCodeAccessCheck.Retry_Check_Budget, check.CurrentBudget)
        Assert.Equal(New TimeSpan() {PhoneCodeAccessCheck.Access_Check_Budget, PhoneCodeAccessCheck.Retry_Check_Budget}, budgets.ToArray())
    End Function

    <Fact>
    Public Sub The_new_core_files_hold_no_window_or_kit_type()
        For Each file As String In New String() {"PhoneCodeBuilder.vb", "PhoneCodeAccessCheck.vb", "PhoneCodeFiles.vb", "PhoneIntakeFlow.vb", "QrCodeImage.vb"}
            Dim code As String = String.Join(vbLf, ExchangeTestSupport.ReadSource("Core\" & file).Split({vbCrLf, vbLf}, StringSplitOptions.None).
                Where(Function(l) Not l.TrimStart().StartsWith("'", StringComparison.Ordinal)))
            Assert.DoesNotContain("System.Windows", code)
            Assert.DoesNotContain("Sza.UiKit", code)
            Assert.DoesNotContain("MessageBox", code)
        Next
    End Sub

End Class
