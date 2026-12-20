Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Globalization
Imports System.Threading.Tasks

''' <summary>How the start-up restore ended (ticket FMSWIN-0932).</summary>
Friend Enum ServerRestoreOutcome
    ''' <summary>Nothing to restore: the server runs, no folder is published, the worker did not answer, or the
    ''' user's own Stop is recorded.</summary>
    NotNeeded = 0
    ''' <summary>The server was started and accepts a connection on its port.</summary>
    Verified = 1
    ''' <summary>The server was asked to start but does not run or its port does not accept a connection.</summary>
    Failed = 2
End Enum

''' <summary>
''' The user's own Stop of the sharing server, and the start-up restore it gates (ticket FMSWIN-0932). A server the
''' user stopped stays stopped; a server found stopped with published folders and no recorded Stop - an update, a
''' raw pipe <c>StopServer</c>, a stop nobody can name - is started again and its port is checked. The record is the
''' UTC time of the Stop in the account's registry hive; the start and stop themselves go to the state log with
''' their origin (<see cref="WorkerProcess.NoteServerChange"/>).
''' </summary>
Friend Module ServerStopRecord

    ''' <summary>Registry value under the program's hive: the UTC time of the user's Stop ("" = none).</summary>
    Friend Const ValueName As String = "Share_ServerUserStoppedUtc"

    ''' <summary>Closed origin tokens of the state log.</summary>
    Friend Const OriginUser As String = "user"
    Friend Const OriginRestore As String = "manager-restore"

    Friend Function UserStopped() As Boolean
        Try
            Return GetSetting(App_name, Second_App_Name, ValueName, "").Trim().Length > 0
        Catch
            Return False
        End Try
    End Function

    Friend Sub RecordUserStop()
        Try
            SaveSetting(App_name, Second_App_Name, ValueName, DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture))
        Catch
        End Try
    End Sub

    Friend Sub ClearUserStop()
        Try
            If UserStopped() Then SaveSetting(App_name, Second_App_Name, ValueName, "")
        Catch
        End Try
    End Sub

    ''' <summary>The restore decision, pure: the worker answered, its server is down, it holds a folder this program
    ''' published, and the user's own Stop is not recorded.</summary>
    Friend Function ShouldRestore(status As WorkerStatus, userStopped As Boolean) As Boolean
        If status Is Nothing OrElse status.Running OrElse userStopped Then Return False
        Return ShareServing.FmsHostsOf(status).Count > 0
    End Function

    ''' <summary>The verdict of a start, pure: the server runs on a port and that port accepted a connection.</summary>
    Friend Function Judge(after As WorkerStatus, accepts As Boolean) As ServerRestoreOutcome
        If after Is Nothing OrElse Not after.Running OrElse after.ListenPort <= 0 Then Return ServerRestoreOutcome.Failed
        Return If(accepts, ServerRestoreOutcome.Verified, ServerRestoreOutcome.Failed)
    End Function

    ''' <summary>Starts a server found stopped when <see cref="ShouldRestore"/> says so, then checks the worker's
    ''' status and a local connection to its port. Never throws; the verdict goes to the state log.</summary>
    Friend Async Function RestoreIfStoppedAsync(status As WorkerStatus) As Task(Of ServerRestoreOutcome)
        Try
            If Not ShouldRestore(status, UserStopped()) Then Return ServerRestoreOutcome.NotNeeded
            Await ShareController.StartServerAsync(OriginRestore)
            Dim after As WorkerStatus = Nothing
            ' The bind is retried by the worker for about two seconds (015 manual port), so the read waits for it.
            For attempt As Integer = 0 To 5
                after = Await ShareController.GetStatusAsync()
                If after IsNot Nothing AndAlso after.Running Then Exit For
                Await Task.Delay(1000)
            Next
            Dim port As Integer = If(after Is Nothing, 0, after.ListenPort)
            Dim accepts As Boolean = False
            If after IsNot Nothing AndAlso after.Running AndAlso port > 0 Then
                accepts = Await Task.Run(Function() SharePortCheck.AcceptsLocalConnection(port, ""))
            End If
            Dim outcome As ServerRestoreOutcome = Judge(after, accepts)
            WorkerProcess.NoteServerChange(If(outcome = ServerRestoreOutcome.Verified, "restore-verified", "restore-failed"), OriginRestore)
            Return outcome
        Catch ex As Exception
            AppFileLogger.LogException("Share: restoring a stopped server", ex)
            Return ServerRestoreOutcome.Failed
        End Try
    End Function

End Module
