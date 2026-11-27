#If Not NETFRAMEWORK Then
Imports System.Collections.Generic
Imports System.Text

Friend NotInheritable Class FileDetailsReport
    Private Sub New()
    End Sub

    Friend Shared Function LineOf(label As String, value As String) As String
        If String.IsNullOrEmpty(value) Then Return label
        Return Localization.TF("{0}: {1}", label, Localization.LtrValue(value))
    End Function

    Friend Shared Function ToText(sections As IEnumerable(Of FileDetailSection)) As String
        Dim text As New StringBuilder
        For Each section In sections
            If section Is Nothing OrElse section.IsEmpty Then Continue For
            text.AppendLine(Localization.T(section.TitleKey))
            For Each row In section.Rows
                text.AppendLine(LineOf(Localization.T(row.LabelKey), row.Value))
            Next
            text.AppendLine()
        Next
        Return Localization.PlainValue(text.ToString())
    End Function
End Class
#End If
