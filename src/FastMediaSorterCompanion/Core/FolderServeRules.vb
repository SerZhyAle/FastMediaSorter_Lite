Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

''' <summary>The serve rule of the folder list (ticket FMSWIN-0400, slice 11-A1).</summary>
Friend NotInheritable Class FolderServeRules

    Private Sub New()
    End Sub

    ''' <summary>True when taking <paramref name="changedPath"/> out of the served set leaves a running server
    ''' with no served folder - the apply then stops it. A root another owner serves keeps the server up.</summary>
    Friend Shared Function WillStopServer(rows As IReadOnlyList(Of FolderRow), changedPath As String,
                                          serverRuns As Boolean, hasExternalRoots As Boolean) As Boolean
        If hasExternalRoots Then Return False
        If Not serverRuns OrElse rows Is Nothing Then Return False
        Dim changedIsServed As Boolean = False
        For Each r As FolderRow In rows
            If r Is Nothing OrElse Not r.Served Then Continue For
            If String.Equals(r.HostPath, changedPath, StringComparison.OrdinalIgnoreCase) Then
                changedIsServed = True
            Else
                Return False
            End If
        Next
        Return changedIsServed
    End Function

End Class
