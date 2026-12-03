Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports fmsl
Imports Fms.UiKit.Model
Imports Ui.Tests.Fixtures
Imports Xunit

''' <summary>FMSWIN-0479 / 21-G1, 21-G2: Resources page groups, commands, mirror row rules and pending draft.</summary>
<Trait("Kind", "UiModel")>
Public NotInheritable Class ResourcesPageTests

    <Fact>
    Public Sub Sharing_group_hidden_without_ShareManager_and_scheduling_state_shown_in_set_B()
        Dim fx As New ViewerFixture()
        fx.SettingsHost.ShareInstalled = False
        Dim page = ResourcesPage.Build(fx.Context(), fx.SettingsHost.CreateResourceListSource())
        Dim sharingGroup = page.Above.Single(Function(g) g.Id = "sharing")
        Assert.False(sharingGroup.VisibleWhen.Invoke())

        fx.SettingsHost.ShareInstalled = True
        fx.SettingsHost.SharingInstalled = False
        fx.SettingsHost.SchedulingInstalled = True
        Assert.True(sharingGroup.VisibleWhen.Invoke())
        Dim stateRow = Assert.IsType(Of StateSetting)(sharingGroup.Rows.Single(Function(r) r.Id = "sharing_state"))
        Assert.Equal(Localization.T("Установлены операции по расписанию; общий доступ не установлен."), stateRow.Text.Invoke())
    End Sub

    <Fact>
    Public Async Function Mirror_row_disables_Edit_and_Remove_and_Remove_notifies_host() As Task
        Dim fx As New ViewerFixture()
        Dim source = fx.SettingsHost.CreateResourceListSource()
        Dim page = ResourcesPage.Build(fx.Context(), source)
        Dim listSpec = Assert.IsType(Of ListSpec(Of ResourceRow))(page.List)
        Dim rows = Await listSpec.Load.Invoke(CancellationToken.None)
        Dim mirror = rows.Single(Function(r) r.IsManaged)
        Dim sftp = rows.Single(Function(r) r.Descriptor.Id = "res-sftp-1")

        Dim editCmd = listSpec.Commands.Single(Function(k) k.Id = "res_Edit")
        Dim removeCmd = listSpec.Commands.Single(Function(k) k.Id = "res_Remove")
        Dim cameraCmd = listSpec.Commands.Single(Function(k) k.Id = "res_ScanCamera")

        Dim mirrorCtx As New CommandContext({mirror.Descriptor.Id}, {mirror}, Nothing)
        Assert.False(editCmd.CanRun.Invoke(mirrorCtx))
        Assert.False(removeCmd.CanRun.Invoke(mirrorCtx))
        Assert.Equal(ResourceRowText.ManagedNote(), editCmd.DisabledReason.Invoke(mirrorCtx))
        Assert.Equal(Availability.Absent, cameraCmd.Availability.Invoke())

        Dim accessCol = listSpec.Columns.Single(Function(c) c.Id = "access")
        Assert.Equal("status.ok", accessCol.Glyph.Invoke(sftp))

        Dim sftpCtx As New CommandContext({sftp.Descriptor.Id}, {sftp}, New DummySession())
        Dim confirm = removeCmd.Confirm.Invoke(sftpCtx)
        Assert.Equal("q.remove-resource", confirm.Id)
        Await removeCmd.Run.Invoke(sftpCtx)
        Assert.Contains("ApplyResourceChanges:1", fx.SettingsHost.Calls)
    End Function

    <Fact>
    Public Sub Pending_draft_group_follows_PendingResourceDraft_state()
        Dim fx As New ViewerFixture()
        Dim source = fx.SettingsHost.CreateResourceListSource()
        Dim page = ResourcesPage.Build(fx.Context(), source)
        Dim draftGroup = page.Above.Single(Function(g) g.Id = "pending-draft")

        PendingResourceDraft.Hold(Nothing)
        Assert.False(draftGroup.VisibleWhen.Invoke())

        PendingResourceDraft.Hold(New ResourceDescriptor With {.Kind = ResourceKind.Sftp, .Host = "draft.invalid", .Port = 22, .UserName = "u"})
        Try
            Assert.True(draftGroup.VisibleWhen.Invoke())
            Dim taken = PendingResourceDraft.Take()
            Assert.Equal("draft.invalid", taken.Host)
            Assert.False(draftGroup.VisibleWhen.Invoke())
        Finally
            PendingResourceDraft.Hold(Nothing)
        End Try
    End Sub

    Private NotInheritable Class DummySession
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

End Class
