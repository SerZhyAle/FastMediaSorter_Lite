Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Security
Imports System.Threading
Imports System.Threading.Tasks
Imports fmsl
Imports Sza.UiKit.Model
Imports Xunit

''' <summary>FMSWIN-0479 / 21-H: D5 res_Edit declarations, secret handling, commit refusals and key reset.</summary>
<Trait("Kind", "UiModel")>
Public NotInheritable Class ResourceEditDialogTests

    Private NotInheritable Class InMemorySecrets
        Implements IResourceSecretStore

        Friend ReadOnly Values As New Dictionary(Of String, String)(StringComparer.Ordinal)
        Friend FailWrite As Boolean

        Public Sub PutBlob(handle As String, protectedBlob As String) Implements IResourceSecretStore.PutBlob
            If FailWrite Then Throw New InvalidOperationException("store refused")
            Values(handle) = protectedBlob
        End Sub

        Public Function GetBlob(handle As String) As String Implements IResourceSecretStore.GetBlob
            Dim v As String = Nothing
            If handle IsNot Nothing AndAlso Values.TryGetValue(handle, v) Then Return v
            Return Nothing
        End Function

        Public Sub DeleteBlob(handle As String) Implements IResourceSecretStore.DeleteBlob
            If handle IsNot Nothing Then Values.Remove(handle)
        End Sub

        Public Function AllHandles() As IReadOnlyList(Of String) Implements IResourceSecretStore.AllHandles
            Return Values.Keys.ToList()
        End Function
    End Class

    Private Shared Function MakeSecret(value As String) As SecureString
        Dim s As New SecureString()
        For Each ch As Char In value
            s.AppendChar(ch)
        Next
        s.MakeReadOnly()
        Return s
    End Function

    <Fact>
    Public Sub Sftp_shows_nine_rows_and_key_command_and_Smb_shows_six_rows()
        Dim store As String = String.Empty
        Dim source As New ResourceListSource(readValue:=Function(k) store, writeValue:=Sub(k, v) store = v, secretStore:=New InMemorySecrets())

        Dim sftpDlg = ResourceEditDialog.Create(source, Nothing, Nothing, Sub(d) Return)
        Dim sftpRows = sftpDlg.Groups(0).Rows
        Dim sftpVisible = sftpRows.Where(Function(r) r.VisibleWhen Is Nothing OrElse r.VisibleWhen.Invoke()).ToList()
        Assert.Equal(9, sftpVisible.Count)
        Dim keyRow = Assert.IsType(Of InfoSetting)(sftpRows.Single(Function(r) r.Id = "res_KeyValue"))
        Assert.NotNull(keyRow.Command)
        Assert.Equal("res_ForgetKey", keyRow.Command.Id)

        sftpDlg.Draft.SetValue("res_Kind", "smb")
        Dim smbVisible = sftpRows.Where(Function(r) r.VisibleWhen Is Nothing OrElse r.VisibleWhen.Invoke()).ToList()
        Assert.Equal(6, smbVisible.Count)
    End Sub

    <Fact>
    Public Async Function Existing_resource_disables_kind_and_empty_password_keeps_handle() As Task
        Dim secrets As New InMemorySecrets()
        secrets.Values("sec-keep") = "p@ss-0393"
        Dim existing As New ResourceDescriptor With {
            .Id = "res-1", .Kind = ResourceKind.Sftp, .DisplayName = "NAS", .Host = "nas.local",
            .Port = 22, .UserName = "alex", .RootPath = "/media", .SecretHandle = "sec-keep",
            .PinnedFingerprint = "SHA256:pin-1"}
        Dim store As String = ResourceRegistry.Serialize(New List(Of ResourceDescriptor) From {existing})
        Dim source As New ResourceListSource(readValue:=Function(k) store, writeValue:=Sub(k, v) store = v, secretStore:=secrets)

        Dim saved As ResourceDescriptor = Nothing
        Dim dlg = ResourceEditDialog.Create(source, existing, Nothing, Sub(d) saved = d)

        Dim kindRow = dlg.Groups(0).Rows.Single(Function(r) r.Id = "res_Kind")
        Assert.False(kindRow.EnabledWhen.Invoke())
        Assert.False(String.IsNullOrEmpty(kindRow.DisabledReason.Invoke()))

        dlg.Draft.SetValue("res_Name", "NAS Renamed")
        Dim res = Await dlg.Save.Invoke(dlg.Draft, CancellationToken.None)
        Assert.True(res.IsApplied)
        Assert.NotNull(saved)
        Assert.Equal("NAS Renamed", saved.DisplayName)
        Assert.Equal("sec-keep", saved.SecretHandle)
        Assert.DoesNotContain("p@ss-0393", store, StringComparison.Ordinal)
    End Function

    <Fact>
    Public Async Function Commit_refusal_keeps_dialog_open_and_forgetting_key_clears_pin() As Task
        Dim secrets As New InMemorySecrets() With {.FailWrite = True}
        Dim existing As New ResourceDescriptor With {
            .Id = "res-2", .Kind = ResourceKind.Sftp, .DisplayName = "NAS", .Host = "nas.local",
            .Port = 22, .UserName = "alex", .RootPath = "/", .SecretHandle = "sec-2",
            .PinnedFingerprint = "SHA256:old-pin"}
        Dim store As String = ResourceRegistry.Serialize(New List(Of ResourceDescriptor) From {existing})
        Dim source As New ResourceListSource(readValue:=Function(k) store, writeValue:=Sub(k, v) store = v, secretStore:=secrets)

        Dim saved As ResourceDescriptor = Nothing
        Dim dlg = ResourceEditDialog.Create(source, existing, Nothing, Sub(d) saved = d)

        Dim keyRow = Assert.IsType(Of InfoSetting)(dlg.Groups(0).Rows.Single(Function(r) r.Id = "res_KeyValue"))
        Assert.Equal("SHA256:old-pin", keyRow.Value.Invoke())
        Dim confirm = keyRow.Command.Confirm.Invoke(New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), Nothing))
        Assert.Equal("q.forget-server-key", confirm.Id)

        Dim dummySession As New StubPageSession()
        Await keyRow.Command.Run.Invoke(New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), dummySession))
        Assert.Equal(ResourceDraftRules.ShowKey(String.Empty), keyRow.Value.Invoke())
        Assert.False(keyRow.Command.CanRun.Invoke(New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), dummySession)))

        dlg.Draft.SetSecret("res_Password", MakeSecret("p@ss-0393"))
        Dim refusal = Await dlg.Save.Invoke(dlg.Draft, CancellationToken.None)
        Assert.False(refusal.IsApplied)
        Assert.Null(saved)
        Assert.DoesNotContain("p@ss-0393", refusal.Issues(0).Message, StringComparison.Ordinal)
    End Function

    Private NotInheritable Class StubPageSession
        Implements IPageSession

        Public ReadOnly Property OwnerHandle As IntPtr Implements IPageSession.OwnerHandle
            Get
                Return IntPtr.Zero
            End Get
        End Property
        Public ReadOnly Property Cancel As CancellationToken Implements IPageSession.Cancel
            Get
                Return CancellationToken.None
            End Get
        End Property
        Public Sub Notify(text As String, Optional tone As Tone = Tone.Neutral) Implements IPageSession.Notify
        End Sub
        Public Function RefreshAsync() As Task Implements IPageSession.RefreshAsync
            Return Task.CompletedTask
        End Function
        Public Function ShowAsync(dialog As DialogSpec) As Task(Of DialogOutcome) Implements IPageSession.ShowAsync
            Return Task.FromResult(New DialogOutcome("cancel", AnswerRole.Cancel, False, Nothing, Nothing))
        End Function
        Public Function RunAsync(progress As ProgressDialog) As Task(Of DialogOutcome) Implements IPageSession.RunAsync
            Return Task.FromResult(New DialogOutcome("cancel", AnswerRole.Cancel, False, Nothing, Nothing))
        End Function
        Public Sub Navigate(pageId As String, Optional rowId As String = Nothing) Implements IPageSession.Navigate
        End Sub
        Public Sub OpenWindow(windowId As String, Optional pageId As String = Nothing) Implements IPageSession.OpenWindow
        End Sub
        Public Sub CloseWindow(Optional result As Object = Nothing) Implements IPageSession.CloseWindow
        End Sub
        Public Function RunInStatusAsync(caption As String, work As Func(Of IProgressSink, CancellationToken, Task)) As Task Implements IPageSession.RunInStatusAsync
            Return Task.CompletedTask
        End Function
        Public Sub SetTitleDetail(detail As String) Implements IPageSession.SetTitleDetail
        End Sub

        Public Sub SetStatus(text As String, Optional tone As Tone = Tone.Neutral) Implements IPageSession.SetStatus
        End Sub
    End Class

    ''' <summary>FMSWIN-0773: a folder that opens through the exchange server has no address to show or to change; its name can be changed.</summary>
    <Fact>
    Public Async Function A_folder_without_an_address_shows_its_way_and_keeps_it_through_a_rename() As Task
        Dim secrets As New InMemorySecrets()
        secrets.Values("sec-away") = "p@ss-0773"
        Dim existing As New ResourceDescriptor With {
            .Id = "res-away", .Kind = ResourceKind.Sftp, .DisplayName = "Camera", .Port = 2022, .UserName = "fms", .RootPath = "/Camera",
            .SecretHandle = "sec-away", .PinnedFingerprint = "SHA256:pin-1", .NoDirectAddress = True,
            .Origin = ResourceOrigin.Exchange, .ExchangeResourceId = "EBESExQVFhcYGRobHB0eHw"}
        existing.Host = ResourceAddressNames.StandInHost(existing)
        Dim store As String = ResourceRegistry.Serialize(New List(Of ResourceDescriptor) From {existing})
        Dim source As New ResourceListSource(readValue:=Function(k) store, writeValue:=Sub(k, v) store = v, secretStore:=secrets)

        Dim saved As ResourceDescriptor = Nothing
        Dim dlg = ResourceEditDialog.Create(source, existing, Nothing, Sub(d) saved = d)
        Dim visible = dlg.Groups(0).Rows.Where(Function(r) r.VisibleWhen Is Nothing OrElse r.VisibleWhen.Invoke()).Select(Function(r) r.Id).ToList()
        Assert.Contains("res_Name", visible)
        Assert.Contains("res_Way", visible)
        For Each hidden As String In {"res_Host", "res_Port", "res_User", "res_Folder"}
            Assert.DoesNotContain(hidden, visible)
        Next
        Assert.Equal(ResourceMessages.DisplayAddress(existing), Assert.IsType(Of InfoSetting)(dlg.Groups(0).Rows.Single(Function(r) r.Id = "res_Way")).Value.Invoke())

        dlg.Draft.SetValue("res_Name", "Trip")
        Assert.True((Await dlg.Save.Invoke(dlg.Draft, CancellationToken.None)).IsApplied)
        Assert.Equal("Trip", saved.DisplayName)
        Assert.True(saved.NoDirectAddress)
        Assert.Equal(existing.Host, saved.Host)
        Assert.Equal(existing.ExchangeResourceId, saved.ExchangeResourceId)
        Assert.Equal("sec-away", saved.SecretHandle)
    End Function

End Class
