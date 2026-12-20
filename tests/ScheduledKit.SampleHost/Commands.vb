Imports System.Collections.Generic
Imports System.IO
Imports Sza.ScheduledKit

''' <summary>FMSWIN-0964: the five schedule verbs through public members only, over the temp store - list and history
''' dormant, add and run in the hosting session, run and remove from a session that does not host. Add and the backup
''' run need an installed FileDO.</summary>
Friend Module CommandSurface

    Private Const BackupName As String = "Sample backup"

    Friend Sub Verify(store As String, work As String, copyName As String)
        Dim backupFolder As String = Path.Combine(work, "backup")
        Directory.CreateDirectory(backupFolder)

        Using session As New ScheduledKitSession(store)
            ' FMSWIN-0986: non-friend compile check for public EditNewOperationAsync and CanonicalFolder.
            Dim editNew As Func(Of Sza.UiKit.Model.IPageSession, String, System.Threading.Tasks.Task) = AddressOf session.EditNewOperationAsync
            Require(editNew IsNot Nothing, "EditNewOperationAsync is reachable from a non-friend assembly")
            Require(ScheduledKitSession.CanonicalFolder("sub", work) = Path.Combine(work, "sub"), "CanonicalFolder resolves relative path")
            Require(ScheduledKitSession.CanonicalFolder("C:\Photos\*") = "", "CanonicalFolder refuses wildcard")

            Dim listed As ScheduledListAnswer = session.ReadScheduleList()
            Require(listed.Succeeded AndAlso listed.Operations.Count = 1 AndAlso listed.Operations(0).Name = copyName AndAlso
                    listed.Operations(0).Action = ScheduledCommandTokens.ActionCopy AndAlso listed.Operations(0).Members().Count = 10,
                    "list reads a dormant session")
            Require(listed.Members()(0).Key = "operations", "list names its data")
            Dim history As ScheduledHistoryAnswer = session.ReadScheduleHistory()
            Require(history.Succeeded AndAlso history.Entries.Count = 0 AndAlso history.Members()(0).Key = "entries",
                    "history reads a dormant session")
            Require(session.ReadScheduleHistory(last:=501).BadToken = "--last", "history refuses a count out of range")
            Require(Not session.IsStarted AndAlso Not File.Exists(Path.Combine(store, "host.json")), "list and history elect nobody")

            Require(session.Start() AndAlso session.IsHosting, "the session hosts")
            Dim request As New ScheduledBackupRequest With {
                .Source = Path.Combine(work, "source"), .Destination = backupFolder, .Daily = "03:00", .Name = BackupName, .Keep = 3}
            Dim added As ScheduledAddAnswer = session.AddBackup(request)
            Console.WriteLine("  add: " & added.Message)
            Require(added.Succeeded AndAlso added.Created AndAlso added.Id.Length > 0 AndAlso added.NextRun IsNot Nothing AndAlso
                    added.Members().Count = 3, "add creates a backup operation")
            Dim updated As ScheduledAddAnswer = session.AddBackup(request)
            Require(updated.Succeeded AndAlso Not updated.Created AndAlso updated.Id = added.Id, "add updates the matching operation")
            request.Keep = 0
            Require(session.AddBackup(request).BadToken = "--keep", "add names the refused value")

            Dim run As ScheduledRunAnswer = session.RunScheduledAsync(BackupName, wait:=True).GetAwaiter().GetResult()
            Console.WriteLine("  run: " & run.Outcome & " " & run.Message)
            Require(run.Succeeded AndAlso run.Completed AndAlso run.SucceededCount = 1 AndAlso run.Members().Count = 5,
                    "run waits for the outcome")
            Dim journal As ScheduledHistoryAnswer = session.ReadScheduleHistory(BackupName, 5)
            Require(journal.Succeeded AndAlso journal.Entries.Count > 0 AndAlso journal.Entries(0).OperationId = added.Id AndAlso
                    journal.Entries(0).Outcome = ScheduledCommandTokens.ResultOk AndAlso journal.Entries(0).Members().Count = 18,
                    "history answers the run, filtered by name")

            Require(session.RunScheduledAsync("no such operation").GetAwaiter().GetResult().Reason = ScheduledCommandTokens.ReasonTargetMissing,
                    "run tells a missing target")

            Dim all As ScheduledRunAnswer = session.RunAllScheduledAsync(wait:=True).GetAwaiter().GetResult()
            Require(all.Succeeded AndAlso all.Completed AndAlso all.QueuedCount = 2 AndAlso all.SucceededCount = 2, "run all waits for every run")

            Using other As New ScheduledKitSession(store)
                Require(other.Start() AndAlso Not other.IsHosting, "a second session does not host")
                Dim forwarded As ScheduledRunAnswer = other.RunScheduledAsync(added.Id, wait:=True).GetAwaiter().GetResult()
                Require(forwarded.Succeeded AndAlso forwarded.Queued AndAlso forwarded.Trigger = TriggerOutcome.Requested,
                        "a non-host forwards a run")
                Dim removed As ScheduledRemoveAnswer = other.RemoveOperation(BackupName)
                Require(removed.Succeeded AndAlso removed.Id = added.Id AndAlso removed.Members().Count = 2, "a non-host removes by name")
                Require(other.RemoveOperation(BackupName).Reason = ScheduledCommandTokens.ReasonTargetMissing, "remove tells a missing target")
                Require(other.ReadScheduleList().Operations.Count = 1, "the removed operation left the store")
            End Using
        End Using
    End Sub

    Private Sub Require(condition As Boolean, description As String)
        If Not condition Then Throw New InvalidOperationException(description)
        Console.WriteLine("PASS: " & description)
    End Sub

End Module
