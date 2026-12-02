#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

''' <summary>A typed address that matches no saved resource, waiting for D5 res_Edit (21-G2, structure 15 item 11).
''' One-shot; UI thread only (the viewer and the kit Settings window share it).</summary>
Friend NotInheritable Class PendingResourceDraft

    Private Shared _draft As ResourceDescriptor

    Private Sub New()
    End Sub

    Friend Shared Sub Hold(draft As ResourceDescriptor)
        _draft = draft
    End Sub

    Friend Shared ReadOnly Property HasDraft As Boolean
        Get
            Return _draft IsNot Nothing
        End Get
    End Property

    ''' <summary>Returns the held draft once, then Nothing.</summary>
    Friend Shared Function Take() As ResourceDescriptor
        Dim d As ResourceDescriptor = _draft
        _draft = Nothing
        Return d
    End Function

End Class
#End If
