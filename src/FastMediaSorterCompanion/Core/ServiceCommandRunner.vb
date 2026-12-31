Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Threading.Tasks

''' <summary>
''' Runs one elevated service action off the UI thread (ticket FMSWIN-0401, slice 12-A3; structure sm-settings 8.2.2).
''' The helper blocks on the UAC prompt and on the work (migrate-to-server includes worker calls, a deep ACL walk and a
''' 30 s service-start wait), so it is never run on the UI thread (ticket 054 H-15). It never throws.
''' </summary>
Friend Module ServiceCommandRunner

    ''' <summary>Test seam: the call that reaches the elevated helper.</summary>
    Friend Manage As Func(Of ServiceControl.ManageAction, List(Of String), List(Of String), ServiceControl.ManageResult) =
        Function(action As ServiceControl.ManageAction, roots As List(Of String), readOnlyRoots As List(Of String)) _
            ServiceControl.Manage(action, roots, readOnlyRoots)

    ''' <summary>Test seam: brings this program's own worker back once the service is gone.</summary>
    Friend [Resume] As Func(Of Task) = AddressOf ResumeOwnSharingAsync

    ''' <summary>Roots and read-only roots are passed for <c>MigrateToServer</c> and <c>GrantRoots</c> only; every other
    ''' action passes Nothing. On success the cached host mode is refreshed (so the page reads the new one) and the
    ''' settings-changed notice is raised. An exception is logged and answered as <c>Failed</c>.</summary>
    Friend Async Function RunAsync(action As ServiceControl.ManageAction,
                                   roots As List(Of String),
                                   readOnlyRoots As List(Of String)) As Task(Of ServiceControl.ManageResult)
        Try
            Dim invoke As Func(Of ServiceControl.ManageAction, List(Of String), List(Of String), ServiceControl.ManageResult) = Manage
            Dim res As ServiceControl.ManageResult = Await Task.Run(Function() invoke(action, roots, readOnlyRoots))
            If res = ServiceControl.ManageResult.Succeeded Then
                ServerFeatures.RefreshHostMode()
                ' The helper only removes the service. Nothing else starts the worker before the next logon, while the
                ' dialog promises that sharing goes on from this program.
                If HandsSharingBack(action) Then Await [Resume]()
                SettingsChangedNotice.Raise()
            End If
            Return res
        Catch ex As Exception
            AppFileLogger.LogException("Hosting: manage action", ex)
            Return ServiceControl.ManageResult.Failed
        End Try
    End Function

    Friend Function HandsSharingBack(action As ServiceControl.ManageAction) As Boolean
        Return action = ServiceControl.ManageAction.MigrateToUser OrElse
            (action = ServiceControl.ManageAction.Remove AndAlso ServiceControl.IsOrdinaryEdition())
    End Function

    ''' <summary>The same resume as at logon: start the worker, reconcile it, and start its server unless the user
    ''' stopped it. A failure stays visible on the overview; the service action itself did succeed.</summary>
    Private Async Function ResumeOwnSharingAsync() As Task
        Try
            Dim st As WorkerStatus = Await ShareController.EnsureRunningReconciledAsync()
            If ServerStopRecord.ShouldRestore(st, ServerStopRecord.UserStopped()) Then Await ServerStopRecord.RestoreIfStoppedAsync(st)
        Catch ex As Exception
            AppFileLogger.LogException("Hosting: resume own sharing", ex)
        End Try
    End Function

End Module
