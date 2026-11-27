#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Friend NotInheritable Class PanelKeys
    Private Sub New()
    End Sub

    Friend Shared Function SlotFromVirtualKey(virtualKey As Integer, ByRef topRow As Boolean) As Integer
        topRow = False
        Dim digit As Integer
        If virtualKey >= &H30 AndAlso virtualKey <= &H39 Then
            digit = virtualKey - &H30
            topRow = True
        ElseIf virtualKey >= &H60 AndAlso virtualKey <= &H69 Then
            digit = virtualKey - &H60
        Else
            Return -1
        End If
        Return If(digit = 0, 10, digit)
    End Function
End Class

Friend NotInheritable Class PanelReportLine
    Private Sub New()
    End Sub

    Friend Shared Function Compose(report As BatchReport) As String
        Dim line As String = report.SummaryLine()
        If Not report.IsClean Then line &= "  -  " & Localization.T("нажмите, чтобы увидеть подробности")
        Return line
    End Function

    Friend Shared Function IsClickable(report As BatchReport) As Boolean
        Return Not report.IsClean OrElse report.Results.Count > 0
    End Function
End Class
#End If
