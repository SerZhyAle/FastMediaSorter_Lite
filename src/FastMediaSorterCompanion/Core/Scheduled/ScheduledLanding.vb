Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

' A folder that arrived with the wake, kept until the page can open the editor (ticket FMSWIN-0393, specification
' 14-sm-scheduled, 14-A1; formerly the two fields _schedPrefill / _schedOpenEditor of Scheduled_Manager_Panel).

''' <summary>A folder that arrived with the wake, kept until the page can open the editor; Take returns it once.</summary>
Friend NotInheritable Class ScheduledLanding

    Private ReadOnly _gate As New Object()
    Private _folder As String = ""

    ''' <summary>Remembers the folder; an empty one (or Nothing) forgets what was pending.</summary>
    Friend Sub Offer(folder As String)
        SyncLock _gate
            _folder = If(folder, "")
        End SyncLock
    End Sub

    ''' <summary>The pending folder, once; "" when nothing is pending.</summary>
    Friend Function Take() As String
        SyncLock _gate
            Dim folder As String = _folder
            _folder = ""
            Return folder
        End SyncLock
    End Function

    Friend ReadOnly Property HasPending As Boolean
        Get
            SyncLock _gate
                Return _folder.Length > 0
            End SyncLock
        End Get
    End Property

End Class
