#If Not NETFRAMEWORK Then
Option Strict On

Friend NotInheritable Class ViewerPageContext

    Private Shared _current As ViewerPageContext

    Friend Sub New()
        Applied = Sub() Return
    End Sub

    Friend Property Preferences As Func(Of ModernViewerPreferences)
    Friend Property Applied As Action
    ''' <summary>FMSWIN-0393 20-B1: how a Settings page reaches the viewer without naming a form; a test sets a fake.</summary>
    Friend Property Host As ISettingsViewerHost

    Friend Shared ReadOnly Property Current As ViewerPageContext
        Get
            If _current Is Nothing Then
                _current = New ViewerPageContext With {
                    .Preferences = Function() Main_Form.GetModernPreferences(),
                    .Host = New MainFormSettingsHost(),
                    .Applied = Sub() Return
                }
            End If
            Return _current
        End Get
    End Property

End Class
#End If
