#If Not NETFRAMEWORK Then
Imports System.Diagnostics
Imports System.Windows.Forms

Friend NotInheritable Class ConnectionDiagnosisActions
    Private Sub New()
    End Sub

    Friend Shared Function SettingsStep(result As ConnectionDiagnosisResult) As ConnectionDiagnosisStep?
        If result.FirstFailedStep.HasValue AndAlso HasSettings(result.FirstFailedStep.Value) Then
            Return result.FirstFailedStep.Value
        End If
        For Each stepValue In result.WalkedSteps
            If HasSettings(stepValue) Then Return stepValue
        Next
        Return Nothing
    End Function

    Private Shared Function HasSettings(stepValue As ConnectionDiagnosisStep) As Boolean
        Return Not String.IsNullOrEmpty(ConnectionDiagnosisStepInfo.WindowsSettingsUriOf(stepValue))
    End Function

    Friend Shared Function OpenSettings(stepValue As ConnectionDiagnosisStep) As Boolean
        Dim uri As String = ConnectionDiagnosisStepInfo.WindowsSettingsUriOf(stepValue)
        If String.IsNullOrEmpty(uri) Then Return False
        Try
            Process.Start(New ProcessStartInfo(uri) With {.UseShellExecute = True})?.Dispose()
            Return True
        Catch ex As Exception
            ExchangeHost.Current.Log("Connection diagnosis: failed to open settings - " & ex.Message)
            Return False
        End Try
    End Function

    Friend Shared Function CopyCodes(result As ConnectionDiagnosisResult) As Boolean
        Try
            Clipboard.SetText(result.ToRedactedDiagnosticString())
            Return True
        Catch ex As Exception
            ExchangeHost.Current.Log("Connection diagnosis: clipboard copy failed - " & ex.Message)
            Return False
        End Try
    End Function
End Class
#End If
