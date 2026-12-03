Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.IO
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Xunit

<Collection(ScheduledCollection.Name)>
Public Class ServerLogReviewTests
    <Theory>
    <InlineData(False)>
    <InlineData(True)>
    Public Sub Cancel_only_deletes_an_archive_before_any_handoff_requested(requested As Boolean)
        Dim file = Path.Combine(Path.GetTempPath(), "fms-review-" & Guid.NewGuid().ToString("N") & ".zip")
        System.IO.File.WriteAllText(file, "reviewed archive")
        Try
            Dim state As New SendLogsCommand.ExportReviewState()
            If requested Then state.RequestHandoff()
            SendLogsCommand.FinishReview(file, state)
            Assert.Equal(requested, System.IO.File.Exists(file))
        Finally
            System.IO.File.Delete(file)
        End Try
    End Sub

    ' The review loop with the real send decision and a stand-in for the mail editor. A script past its end answers
    ' "cancel", so a review that should have ended shows up in the question count.
    <Theory>
    <InlineData("send", "Cancelled", 1, False)>
    <InlineData("reveal,send", "Cancelled", 3, True)>
    <InlineData("send", "Sent", 2, True)>
    <InlineData("send,send", "Sent,Cancelled", 3, True)>
    Public Async Function A_cancelled_mail_editor_discards_an_archive_nothing_else_handed_off(
            answers As String, editorResults As String, expectedQuestions As Integer, kept As Boolean) As Task
        Dim file = Path.Combine(Path.GetTempPath(), "fms-review-" & Guid.NewGuid().ToString("N") & ".zip")
        System.IO.File.WriteAllText(file, "reviewed archive")
        Try
            Dim script As New Queue(Of String)(answers.Split(","c))
            Dim results As New Queue(Of String)(editorResults.Split(","c))
            Dim questions As Integer = 0
            Await SendLogsCommand.ReviewAsync(file,
                Function()
                    questions += 1
                    Return Task.FromResult(If(script.Count > 0, script.Dequeue(), "cancel"))
                End Function,
                Function() SendLogsCommand.SendPackage(IntPtr.Zero, file,
                    Function() DirectCast([Enum].Parse(GetType(MailSender.MailSendOutcome), results.Dequeue()), MailSender.MailSendOutcome)),
                Function() True,
                Function(variantId, shownPath) Task.CompletedTask)
            Assert.Equal(expectedQuestions, questions)
            Assert.Equal(kept, System.IO.File.Exists(file))
        Finally
            System.IO.File.Delete(file)
        End Try
    End Function

    <Fact>
    Public Async Function The_route_without_a_mail_client_keeps_the_archive_and_shows_its_notice() As Task
        Dim file = Path.Combine(Path.GetTempPath(), "fms-review-" & Guid.NewGuid().ToString("N") & ".zip")
        System.IO.File.WriteAllText(file, "reviewed archive")
        Try
            Dim script As New Queue(Of String)({"send"})
            Dim notices As New List(Of String)()
            Await SendLogsCommand.ReviewAsync(file,
                Function() Task.FromResult(If(script.Count > 0, script.Dequeue(), "cancel")),
                Function() SendLogsCommand.SendOutcome.NoMailHandler,
                Function() True,
                Function(variantId, shownPath)
                    notices.Add(variantId)
                    Return Task.CompletedTask
                End Function)
            Assert.Equal("no-mail", Assert.Single(notices))
            Assert.True(System.IO.File.Exists(file))
        Finally
            System.IO.File.Delete(file)
        End Try
    End Function
End Class
