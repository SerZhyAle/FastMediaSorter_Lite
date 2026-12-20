Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

' The persisted autostart switch as the scheduled operations page and editor read it (ticket FMSWIN-0393, specification
' 14-sm-scheduled, 14-A1; the read of Scheduled_Operation_Form.AutostartText).

Friend NotInheritable Class ScheduledAutostartState

    Private Sub New()
    End Sub

    ''' <summary>The host's stored autostart switch (IScheduledKitHost.AutostartEnabled, FMSWIN-0942); a read failure is
    ''' logged and answers False.</summary>
    Friend Shared Function Read() As Boolean
        Try
            Return ScheduledKitHost.Current.AutostartEnabled
        Catch ex As Exception
            AppFileLogger.LogException("Scheduled operations: reading the autostart setting", ex)
            Return False
        End Try
    End Function

End Class
