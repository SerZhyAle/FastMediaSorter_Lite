Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.IO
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
End Class
