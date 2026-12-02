Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.IO
Imports System.Text

''' <summary>Export, .spres write and clipboard copy for a StreamsPlayer broadcast (FMSWIN-0393 stage 16-A2,
''' structure/sm-broadcasts.md 10.3). No UI or kit type.</summary>
Friend NotInheritable Class BroadcastExportService

    Private Sub New()
    End Sub

    Friend Shared Function Export(b As WorkerBroadcast, status As WorkerStatus) As BroadcastConfigResult
        If b Is Nothing Then Return Nothing
        Return Export(b, status, BroadcastExportPreferences.IncludeExternal(b.Id))
    End Function

    Friend Shared Function Export(b As WorkerBroadcast, status As WorkerStatus, includeExternal As Boolean) As BroadcastConfigResult
        If b Is Nothing OrElse status Is Nothing Then Return Nothing
        Return BroadcastConfigBuilder.Build(b, status, includeExternal)
    End Function

    Friend Shared Function SafeFileName(title As String) As String
        Dim safe As String = "broadcast"
        If Not String.IsNullOrWhiteSpace(title) Then
            safe = String.Join("_", title.Trim().Split(Path.GetInvalidFileNameChars()))
            If String.IsNullOrWhiteSpace(safe) Then safe = "broadcast"
        End If
        Return safe & ".spres"
    End Function

    Friend Shared Function WriteSpres(path As String, config As BroadcastConfigResult) As Boolean
        If String.IsNullOrWhiteSpace(path) OrElse config Is Nothing OrElse String.IsNullOrEmpty(config.ConfigJson) Then Return False
        Try
            File.WriteAllText(path, config.ConfigJson, New UTF8Encoding(False))
            Return True
        Catch ex As Exception
            AppFileLogger.LogException("BroadcastExportService.WriteSpres", ex)
            Return False
        End Try
    End Function

    Friend Shared Function CopyLink(config As BroadcastConfigResult) As Boolean
        If config Is Nothing OrElse String.IsNullOrEmpty(config.ClipboardLink) Then Return False
        Try
            Return SecureClipboard.SetSecret(config.ClipboardLink)
        Catch ex As Exception
            AppFileLogger.LogException("BroadcastExportService.CopyLink", ex)
            Return False
        End Try
    End Function

End Class
