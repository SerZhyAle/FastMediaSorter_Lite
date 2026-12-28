#If Not NETFRAMEWORK Then
Imports System.Diagnostics
Imports System.Windows.Forms

Friend NotInheritable Class ConnectionDiagnosisActions
    Private Sub New()
    End Sub

    Friend Shared Function SettingsStep(result As ConnectionDiagnosisResult) As ConnectionDiagnosisStep?
        If result Is Nothing Then Return Nothing
        Dim failed As Nullable(Of ConnectionDiagnosisStep) = result.ConfirmedFailedStep()
        If failed.HasValue AndAlso HasSettings(failed.Value) Then
            Return failed.Value
        End If
        If result.WalkedSteps IsNot Nothing Then
            For Each stepValue In result.WalkedSteps
                Dim outcome As ProbeOutcome = Nothing
                If result.StepOutcomes IsNot Nothing AndAlso result.StepOutcomes.TryGetValue(stepValue, outcome) AndAlso outcome = ProbeOutcome.Passed Then
                    Continue For
                End If
                If HasSettings(stepValue) Then Return stepValue
            Next
        End If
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
