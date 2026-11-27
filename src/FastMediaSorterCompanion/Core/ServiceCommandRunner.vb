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
                SettingsChangedNotice.Raise()
            End If
            Return res
        Catch ex As Exception
            AppFileLogger.LogException("Hosting: manage action", ex)
            Return ServiceControl.ManageResult.Failed
        End Try
    End Function

End Module
