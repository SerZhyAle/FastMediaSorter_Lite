Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Runtime.InteropServices
Imports System.Windows.Forms

''' <summary>Builds and copies the support diagnostics envelope (DIAGNOSTIC-REPORT 0.15 section 8.A, spec 10-C).</summary>
Friend Module SupportEnvelope

    Friend Function Build(lines As IEnumerable(Of DiagnosticLine)) As String
        Dim os As String = ""
        Dim arch As String = ""
        Try
            os = Environment.OSVersion.VersionString
            arch = RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant()
        Catch
        End Try
        Return DiagnosticsModel.ToEnvelopeJson(
            If(lines, Array.Empty(Of DiagnosticLine)()),
            AppFileLogger.VersionText(),
            EditionToken(),
            DateTime.UtcNow,
            os,
            arch,
            Localization.CurrentCode)
    End Function

    Friend Function EditionToken() As String
        Try
            If AutostartManager.IsPackaged() Then Return "store"
            Return If(ServiceControl.IsOrdinaryEdition(), "user", "server")
        Catch
            Return ""
        End Try
    End Function

    Friend Function CopyToClipboard(lines As IEnumerable(Of DiagnosticLine)) As Boolean
        Try
            Dim json As String = Build(lines)
            DiagnosticsModel.LastEnvelopeJson = json
            Return SecureClipboard.TrySetDataObject(New DataObject(DataFormats.UnicodeText, json))
        Catch ex As Exception
            AppFileLogger.LogException("SupportEnvelope: copying the report", ex)
            Return False
        End Try
    End Function

End Module
