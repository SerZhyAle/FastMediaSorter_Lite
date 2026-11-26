#If Not NETFRAMEWORK Then
Option Strict On

Friend NotInheritable Class ViewerPageContext

    Private Shared _current As ViewerPageContext

    Public Sub New()
        Applied = Sub() Return
    End Sub

    Friend Property Preferences As Func(Of ModernViewerPreferences)
    Friend Property Applied As Action

    Friend Shared ReadOnly Property Current As ViewerPageContext
        Get
            If _current Is Nothing Then
                _current = New ViewerPageContext With {
                    .Preferences = Function() Main_Form.GetModernPreferences(),
                    .Applied = Sub() Return
                }
            End If
            Return _current
        End Get
    End Property

End Class
#End If
