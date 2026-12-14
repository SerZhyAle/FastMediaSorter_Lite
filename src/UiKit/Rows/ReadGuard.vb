Imports System.Collections.Generic
Imports System.Diagnostics

Namespace Rows

    ''' <summary>Runs the readers a page declared while that page is already on screen. A re-read is posted to the
    ''' dispatcher, so an exception out of one reader would end the whole program; here it ends only that read, what was
    ''' drawn stays, and the log gets the place and the type of the fault - never its text, which may quote a person's
    ''' data. Each fault of a place is written once, however often the page is read again (FMSWIN-0779).</summary>
    Friend NotInheritable Class ReadGuard

        Private _reported As HashSet(Of String)

        ''' <summary>True when the reader finished.</summary>
        Friend Function Run(place As String, read As Action) As Boolean
            Try
                read.Invoke()
                Return True
            Catch ex As Exception
                Dim fault As String = place & ": " & ex.GetType().Name
                If _reported Is Nothing Then _reported = New HashSet(Of String)(StringComparer.Ordinal)
                If _reported.Add(fault) Then Trace.TraceWarning("Refresh failed for " & fault)
                Return False
            End Try
        End Function

    End Class

End Namespace
