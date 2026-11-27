#If Not NETFRAMEWORK Then
Imports System.Globalization

Friend NotInheritable Class DownloadProgressText
    Private Sub New()
    End Sub

    Friend Shared Function Detail(report As DownloadReport) As String
        If Not String.IsNullOrEmpty(report.Detail) Then Return report.Detail
        If report.BytesTotal > 0 Then
            Return Localization.TF("{0} из {1} МБ", Megabytes(report.BytesDone), Megabytes(report.BytesTotal))
        End If
        If report.BytesDone > 0 Then Return Localization.TF("{0} МБ", Megabytes(report.BytesDone))
        Return Nothing
    End Function

    Friend Shared Function Megabytes(bytes As Long) As String
        Return (bytes / (1024.0 * 1024.0)).ToString("0.0", CultureInfo.CurrentCulture)
    End Function

    Friend Shared ReadOnly Property Installing As String
        Get
            Return Localization.T("Установка..")
        End Get
    End Property

    Friend Shared ReadOnly Property Cancelling As String
        Get
            Return Localization.T("Отменяю..")
        End Get
    End Property
End Class
#End If
