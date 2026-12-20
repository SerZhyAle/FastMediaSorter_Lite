Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

''' <summary>One process-wide "a Share Manager setting changed" signal (ticket FMSWIN-0401, slice 12-A1).
''' The name is inferred (spec 12 problem P-S7); a subscriber's failure never reaches the caller.</summary>
Friend Module SettingsChangedNotice

    Friend Event Raised As EventHandler

    Friend Sub Raise()
        Dim handlers As [Delegate]() = If(RaisedEvent Is Nothing, Array.Empty(Of [Delegate])(), RaisedEvent.GetInvocationList())
        For Each handler As [Delegate] In handlers
            Try
                DirectCast(handler, EventHandler)(Nothing, EventArgs.Empty)
            Catch ex As Exception
                AppFileLogger.LogException("Settings changed notice", ex)
            End Try
        Next
    End Sub

End Module
