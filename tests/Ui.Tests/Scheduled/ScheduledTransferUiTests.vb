Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Sza.UiKit.Model
Imports Xunit

''' <summary>Model facts of the export / import transfer commands and D3 outcome dialogs of W2
''' (ticket FMSWIN-0403, specification 14-sm-scheduled, slice 14-F).</summary>
<Collection("UiSerial")>
<Trait("Kind", "UiModel")>
Public Class ScheduledTransferUiTests

    Private Shared Function CommandsOf(ctx As ManagerPageContext) As KitCommand()
        Return DirectCast(ScheduledPage.Build(ctx.Scheduled).List, ListSpec(Of ScheduledListRow)).Commands
    End Function

    Private Shared Function NoSelection(Optional session As IPageSession = Nothing) As CommandContext
        Return New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), session)
    End Function

    Private NotInheritable Class RecordingSession
        Implements IPageSession

        Friend ReadOnly Shown As New List(Of DialogSpec)()
        Friend RefreshCount As Integer
        Friend OnShow As Action(Of DialogSpec)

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

        Public Function RefreshAsync() As Task Implements IPageSession.RefreshAsync
            RefreshCount += 1
            Return Task.CompletedTask
        End Function

        Public Sub Notify(text As String, Optional tone As Tone = Tone.Neutral) Implements IPageSession.Notify
        End Sub

        Public Sub Navigate(pageId As String, Optional rowId As String = Nothing) Implements IPageSession.Navigate
        End Sub

        Public Sub OpenWindow(windowId As String, Optional pageId As String = Nothing) Implements IPageSession.OpenWindow
        End Sub

        Public Function ShowAsync(dialog As DialogSpec) As Task(Of DialogOutcome) Implements IPageSession.ShowAsync
            Shown.Add(dialog)
            OnShow?.Invoke(dialog)
            Return Task.FromResult(Of DialogOutcome)(Nothing)
        End Function

        Public Function RunAsync(job As ProgressDialog) As Task(Of DialogOutcome) Implements IPageSession.RunAsync
            Return Task.FromResult(Of DialogOutcome)(Nothing)
        End Function

        Public Sub CloseWindow(Optional result As Object = Nothing) Implements IPageSession.CloseWindow
        End Sub

        Public Function RunInStatusAsync(caption As String, work As Func(Of IProgressSink, CancellationToken, Task)) As Task Implements IPageSession.RunInStatusAsync
            Return Task.CompletedTask
        End Function

        Public Sub SetTitleDetail(text As String) Implements IPageSession.SetTitleDetail
        End Sub

        Public Sub SetStatus(text As String, Optional tone As Tone = Tone.Neutral) Implements IPageSession.SetStatus
        End Sub
    End Class

    <Fact>
    Public Sub Export_command_is_disabled_on_empty_fixture_with_policy_reason()
        Using SceneLanguage.Apply("ru")
            Dim emptyCtx As ManagerPageContext = ManagerFixture.Context("empty", "sharing")
            Dim emptyExport As KitCommand = CommandsOf(emptyCtx).Single(Function(c) c.Id = "managerSchedExport")
            Assert.False(emptyExport.CanRun.Invoke(NoSelection()))
            Assert.Equal(Localization.T("Нет операций для экспорта."), emptyExport.DisabledReason.Invoke(NoSelection()))

            Dim readyCtx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Dim readyExport As KitCommand = CommandsOf(readyCtx).Single(Function(c) c.Id = "managerSchedExport")
            Assert.True(readyExport.CanRun.Invoke(NoSelection()))
        End Using
    End Sub

    <Fact>
    Public Sub Import_result_dialog_sets_severity_and_verbatim_sentences()
        Using SceneLanguage.Apply("ru")
            Dim ok As ReportDialog = ScheduledOutcomeDialogs.ImportResult(New ScheduledImportResult(True, 3, 0, Nothing))
            Assert.Equal("scheduled-import-result", ok.Id)
            Assert.Equal(Tone.Info, ok.Severity)
            Assert.Equal(Localization.TF("Импортировано операций: {0}. Не импортировано: {1}.", 3, 0), ok.Summary)

            Dim partialImport As ReportDialog = ScheduledOutcomeDialogs.ImportResult(New ScheduledImportResult(True, 2, 1, Nothing))
            Assert.Equal(Tone.Warning, partialImport.Severity)
            Assert.Equal(Localization.TF("Импортировано операций: {0}. Не импортировано: {1}.", 2, 1), partialImport.Summary)

            Dim failed As ReportDialog = ScheduledOutcomeDialogs.ImportResult(ScheduledImportResult.Unreadable())
            Assert.Equal(Tone.Danger, failed.Severity)
            Assert.Equal(Localization.T("Импорт не удался: файл не читается как экспорт операций по расписанию."), failed.Summary)
        End Using
    End Sub

    <Fact>
    Public Async Function Export_command_shows_d3_on_failure_and_stays_silent_on_success() As Task
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            ctx.Scheduled.PickExportPath = Function(owner) "C:\temp\out.json"
            Dim exportCmd As KitCommand = CommandsOf(ctx).Single(Function(c) c.Id = "managerSchedExport")

            ctx.Scheduled.RunScheduledExport = Function(path) True
            Dim okSession As New RecordingSession()
            Await exportCmd.Run.Invoke(NoSelection(okSession))
            Assert.Empty(okSession.Shown)

            ctx.Scheduled.RunScheduledExport = Function(path) False
            Dim failSession As New RecordingSession()
            Await exportCmd.Run.Invoke(NoSelection(failSession))
            Dim report As ReportDialog = Assert.IsType(Of ReportDialog)(Assert.Single(failSession.Shown))
            Assert.Equal("scheduled-export-failed", report.Id)
            Assert.Equal(Tone.Danger, report.Severity)
            Assert.Equal(Localization.T("Не удалось записать файл экспорта."), report.Summary)
        End Using
    End Function

    <Fact>
    Public Async Function Import_command_refreshes_page_and_shows_result_dialog() As Task
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            ctx.Scheduled.PickImportPath = Function(owner) "C:\temp\in.json"
            ctx.Scheduled.RunScheduledImport = Function(path) New ScheduledImportResult(True, 2, 1, Nothing)

            Dim importCmd As KitCommand = CommandsOf(ctx).Single(Function(c) c.Id = "managerSchedImport")
            Dim session As New RecordingSession()
            Await importCmd.Run.Invoke(NoSelection(session))

            Assert.Equal(1, session.RefreshCount)
            Dim report As ReportDialog = Assert.IsType(Of ReportDialog)(Assert.Single(session.Shown))
            Assert.Equal("scheduled-import-result", report.Id)
            Assert.Equal(Tone.Warning, report.Severity)
        End Using
    End Function

    <Fact>
    Public Async Function Password_not_stored_d3_appears_after_editor_closes_and_clears_flag() As Task
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Dim session As New RecordingSession()
            session.OnShow = Sub(dialog)
                                 If dialog.Id = "scheduled-operation" Then
                                     ' Simulates D5 save setting the flag just before D5 closes.
                                     ctx.Scheduled.PasswordStoreFailedFor = "op-saved"
                                 End If
                             End Sub

            Await ctx.Scheduled.EditOperationAsync(session, Nothing, "")

            Assert.Equal(2, session.Shown.Count)
            Assert.Equal("scheduled-operation", session.Shown(0).Id)
            Dim report As ReportDialog = Assert.IsType(Of ReportDialog)(session.Shown(1))
            Assert.Equal("scheduled-password-not-stored", report.Id)
            Assert.Equal(Tone.Warning, report.Severity)
            Assert.Null(ctx.Scheduled.PasswordStoreFailedFor)
            Assert.Equal(1, session.RefreshCount)
        End Using
    End Function

    <Fact>
    Public Async Function Transfer_dialogs_never_leak_exception_text() As Task
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Dim secretPath As String = Path.Combine(Path.GetTempPath(), "fms-nonexistent-dir-secret-path-xyz", "export.json")
            ctx.Scheduled.PickExportPath = Function(owner) secretPath
            ctx.Scheduled.PickImportPath = Function(owner) secretPath

            Dim exportCmd As KitCommand = CommandsOf(ctx).Single(Function(c) c.Id = "managerSchedExport")
            Dim importCmd As KitCommand = CommandsOf(ctx).Single(Function(c) c.Id = "managerSchedImport")
            Dim session As New RecordingSession()

            Await exportCmd.Run.Invoke(NoSelection(session))
            Await importCmd.Run.Invoke(NoSelection(session))

            Assert.Equal(2, session.Shown.Count)
            For Each spec As DialogSpec In session.Shown
                Dim report As ReportDialog = Assert.IsType(Of ReportDialog)(spec)
                Assert.DoesNotContain("secret-path-xyz", report.Title, StringComparison.OrdinalIgnoreCase)
                Assert.DoesNotContain("secret-path-xyz", report.Summary, StringComparison.OrdinalIgnoreCase)
                Assert.DoesNotContain("IOException", report.Summary, StringComparison.OrdinalIgnoreCase)
            Next
        End Using
    End Function

End Class
