#If Not NETFRAMEWORK Then
Imports System.Globalization

Friend NotInheritable Class VideoConvertText
    Private Sub New()
    End Sub

    Friend Shared Function Percent(value As Integer) As String
        Return Localization.TF("Создаю видео.. {0} %", Math.Clamp(value, 0, 100).ToString(CultureInfo.CurrentCulture))
    End Function

    Friend Shared ReadOnly Property CancelledLine As String
        Get
            Return Localization.T("Преобразование отменено")
        End Get
    End Property
End Class
#End If
