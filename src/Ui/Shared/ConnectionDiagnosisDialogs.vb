#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Runtime.CompilerServices
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports Sza.UiKit.Model

''' <summary>diagnosis-run and diagnosis-verdict (structure/v-dialogs.md 2.3, 22-E): shared between the viewer and the
''' Share Manager. All visible words come from ConnectionDiagnosisLocalization (never viewer Localization).</summary>
Friend NotInheritable Class ConnectionDiagnosisDialogs

    Private Const ExchangeMarkGlyph As String = "exchange-mark"

    Private Sub New()
    End Sub

    Friend Shared Function Run(context As ConnectionDiagnosisContext,
                               holder As StrongBox(Of ConnectionDiagnosisResult)) As ProgressDialog
        Dim job As Func(Of IProgressSink, CancellationToken, Task(Of JobResult)) =
            Async Function(sink As IProgressSink, token As CancellationToken) As Task(Of JobResult)
                sink.Report(Nothing, Nothing)
                Try
                    holder.Value = Await New ConnectionDiagnosisEngine().DiagnoseAsync(context, token).ConfigureAwait(True)
                    Return JobResult.Done(Nothing)
                Catch ex As OperationCanceledException
                    Return JobResult.Cancelled
                End Try
            End Function
        Return New ProgressDialog("diagnosis-run", ConnectionDiagnosisLocalization.GetUiText("dialog_title"), job) With {
            .Width = DialogWidth.Narrow,
            .Subject = ConnectionDiagnosisLocalization.GetUiText("diagnosis_running"),
            .CanCancel = True,
            .CloseWhenDone = True,
            .HeaderMark = ExchangeMarkGlyph,
            .HelpSurface = "connection-diagnosis"}
    End Function

    Friend Shared Function Verdict(result As ConnectionDiagnosisResult) As ReportDialog
        Dim effective As ConnectionDiagnosisResult = If(result,
            New ConnectionDiagnosisResult(ConnectionDiagnosisMessages.UnreachableServer,
                                          ConnectionDiagnosisTarget.Server,
                                          ConnectionDiagnosisApplies.Network))
        Dim summaryText As String = If(effective.InitialMessage IsNot Nothing,
                                       ConnectionDiagnosisLocalization.GetMessageText(effective.InitialMessage.Code),
                                       ConnectionDiagnosisLocalization.GetUiText("dialog_title"))

        Dim confirmedFail As Nullable(Of ConnectionDiagnosisStep) = effective.ConfirmedFailedStep()
        Dim adviceSteps As List(Of ConnectionDiagnosisStep) = effective.RelevantSteps()
        Dim sections As New List(Of ReportSection)()
        If adviceSteps.Count > 0 Then
            Dim stepLines As New List(Of ReportLine)(adviceSteps.Count)
            For i As Integer = 0 To adviceSteps.Count - 1
                Dim st As ConnectionDiagnosisStep = adviceSteps(i)
                Dim isFirstFailed As Boolean = confirmedFail.HasValue AndAlso confirmedFail.Value = st
                stepLines.Add(New ReportLine((i + 1).ToString(CultureInfo.InvariantCulture) & ".",
                                             ConnectionDiagnosisLocalization.GetStepText(st)) With {
                    .Tone = If(isFirstFailed, Tone.Warning, Tone.Neutral)})
            Next
            sections.Add(New ReportSection(ConnectionDiagnosisLocalization.GetUiText("what_to_try"), stepLines.ToArray()))
        End If

        sections.Add(New ReportSection(
            ConnectionDiagnosisLocalization.GetUiText("btn_details"),
            {New ReportLine(ConnectionDiagnosisLocalization.GetUiText("diagnosis_codes"),
                            effective.ToRedactedDiagnosticString())}))

        Dim settingsStep As ConnectionDiagnosisStep? = ConnectionDiagnosisActions.SettingsStep(effective)
        Dim openSettingsCmd As New KitCommand(
            "open-settings",
            ConnectionDiagnosisLocalization.GetUiText("btn_open_settings"),
            Function(ctx)
                If settingsStep.HasValue Then ConnectionDiagnosisActions.OpenSettings(settingsStep.Value)
                Return Task.CompletedTask
            End Function) With {
            .Glyph = "nav.settings",
            .CanRun = Function(ctx) settingsStep.HasValue,
            .DisabledReason = Function(ctx) If(settingsStep.HasValue, Nothing, ConnectionDiagnosisLocalization.GetUiText("diagnosis_no_settings_page"))}

        Dim copyCmd As New KitCommand(
            "copy",
            ConnectionDiagnosisLocalization.GetUiText("btn_copy"),
            Function(ctx)
                If ConnectionDiagnosisActions.CopyCodes(effective) Then
                    ctx.Session?.Notify(ConnectionDiagnosisLocalization.GetUiText("codes_copied"), Tone.Ok)
                End If
                Return Task.CompletedTask
            End Function) With {
            .Glyph = "action.copy",
            .Shortcut = "Ctrl+C"}

        Return New ReportDialog("diagnosis-verdict",
                                ConnectionDiagnosisLocalization.GetUiText("dialog_title"),
                                summaryText) With {
            .Width = DialogWidth.Medium,
            .Severity = If(confirmedFail.HasValue, Tone.Warning, Tone.Neutral),
            .HeaderMark = ExchangeMarkGlyph,
            .Sections = sections.ToArray(),
            .Commands = New KitCommand() {openSettingsCmd, copyCmd},
            .Answers = {New DialogAnswer("close", ConnectionDiagnosisLocalization.GetUiText("btn_close"), AnswerRole.Cancel) With {.IsDefault = True}},
            .HelpSurface = "connection-diagnosis"}
    End Function

    Friend Shared Function RunAndShowAsync(owner As IWin32Window, context As ConnectionDiagnosisContext) As Task
        Dim holder As New StrongBox(Of ConnectionDiagnosisResult)()
        Dim unused As DialogOutcome = KitDialogHost.Show(owner, Run(context, holder))
        If holder.Value IsNot Nothing Then
            Dim verdictOutcome As DialogOutcome = KitDialogHost.Show(owner, Verdict(holder.Value))
        End If
        Return Task.CompletedTask
    End Function

End Class
#End If
