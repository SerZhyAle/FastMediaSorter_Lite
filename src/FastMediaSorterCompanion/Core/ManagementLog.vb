Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

''' <summary>The Share Manager's own log opened from a help page (ticket FMSWIN-0401, part 12-A5): the call and the
''' log line of a failure, without a dialog; the caller says what to show when this returns False.</summary>
Friend Module ManagementLog
    ''' <summary>Opens the management log in the editor or, with <paramref name="folder"/>, its folder.
    ''' False when it could not be opened (the failure is logged here).</summary>
    Friend Function Open(folder As Boolean) As Boolean
        Try
            ManagementLogAccess.OpenShareLog(folder)
            Return True
        Catch ex As Exception
            AppFileLogger.LogException("Opening a management log", ex)
            Return False
        End Try
    End Function
End Module
