#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Linq
Imports Sza.UiKit.Model

''' <summary>Slice 23-L: the texts of the window status line and of a pane's own line.</summary>
Friend NotInheritable Class FilePanelStatus

    Private Sub New()
    End Sub

    ''' <summary>The declared line of the window: what was just said (a refusal first), the running operation, the last
    ''' report, or the viewer's own message. Idle selection counts live in each pane's own footer.</summary>
    Friend Shared Function Window(panel As FilePanelController) As StatusLine
        If panel Is Nothing Then Return New StatusLine With {.Text = "", .Tone = Tone.Neutral}
        Dim running As Boolean = panel.Operation IsNot Nothing

        If panel.OverrideText.Length > 0 Then
            Dim said As New StatusLine With {.Text = panel.OverrideText, .Tone = panel.OverrideTone}
            If running Then
                ShowRun(said, panel)
            Else
                said.Command = panel.OverrideCommand
            End If
            Return said
        End If

        If running Then
            Dim line As New StatusLine With {.Text = OperationText(panel), .Tone = If(panel.IsStopping, Tone.Warning, Tone.Info)}
            ShowRun(line, panel)
            Return line
        End If

        Dim report As BatchReport = panel.LastReport
        If report IsNot Nothing Then
            Dim line As New StatusLine With {.Text = PanelReportLine.Compose(report),
                                             .Tone = If(report.IsClean, Tone.Neutral, Tone.Warning)}
            If PanelReportLine.IsClickable(report) Then line.Command = panel.ReportCommand
            Return line
        End If

        If panel.Host IsNot Nothing Then
            Dim message As NotifyMessage = panel.Host.StatusMessageNow
            If Not String.IsNullOrEmpty(message.Text) Then
                Return New StatusLine With {.Text = message.Text, .Tone = FilePanelController.ToneOf(message.Level)}
            End If
            If Not String.IsNullOrEmpty(panel.Host.StatusLineText) Then
                Return New StatusLine With {.Text = panel.Host.StatusLineText, .Tone = Tone.Neutral}
            End If
        End If
        Return New StatusLine With {.Text = "", .Tone = Tone.Neutral}
    End Function

    ''' <summary>Selected of all with the size of the selected files, the filter, and the free space of a local
    ''' place.</summary>
    Friend Shared Function Pane(model As PaneModel) As String
        If model Is Nothing Then Return ""
        Dim parts As New List(Of String) From {Localization.TF("Выбрано: {0} из {1}", model.SelectedCount, model.ListModel.Rows.Count)}
        If model.SelectedCount > 0 AndAlso model.SelectionRows IsNot Nothing Then
            Dim files As PanelFileRow() = model.SelectionRows.OfType(Of PanelFileRow)().
                Where(Function(row) Not row.IsDirectory AndAlso row.SizeBytes >= 0).ToArray()
            If files.Length > 0 Then parts.Add(PanelText.FormatSize(files.Sum(Function(row) row.SizeBytes)))
        End If
        If model.FilterText.Length > 0 Then parts.Add(Localization.TF("Фильтр: {0}", model.FilterText))
        If model.IsManagerMode AndAlso model.FreeSpaceBytes.HasValue Then
            parts.Add(Localization.TF("свободно {0}", PanelText.FormatSize(model.FreeSpaceBytes.Value)))
        End If
        If model.IsManagerMode AndAlso model.Controller.ClipboardSummary.Length > 0 Then
            parts.Add(model.Controller.ClipboardSummary)
        End If
        If model.IsManagerMode AndAlso model.PlaceFailureText.Length > 0 AndAlso
           Not String.Equals(model.Controller.Status().Text, model.PlaceFailureText, StringComparison.Ordinal) Then
            parts.Add(model.PlaceFailureText)
        End If
        Return String.Join(" - ", parts)
    End Function

    ''' <summary>Which file of how many, the archive's counts, or that the run is stopping.</summary>
    Friend Shared Function OperationText(panel As FilePanelController) As String
        If panel Is Nothing Then Return ""
        If panel.IsStopping Then Return Localization.T("Остановка.. текущий файл будет доделан")
        Dim progress As BatchProgressEventArgs = panel.Operation
        If progress Is Nothing Then Return ""
        If panel.OperationIsArchive Then Return Localization.TF("Архив: записей {0}; размер: {1}", progress.Index, PanelText.FormatSize(progress.BytesDone))
        Return PanelText.FormatBatchProgress(progress.Index, progress.Total, progress.Name, progress.BytesDone, progress.TotalBytes, progress.BytesPerSecond, progress.IsWaitingForConnection)
    End Function

    ''' <summary>Below zero while the end is unknown.</summary>
    Friend Shared Function FractionOf(panel As FilePanelController) As Double
        Dim progress As BatchProgressEventArgs = panel?.Operation
        If progress Is Nothing OrElse panel.OperationIsArchive Then Return -1.0
        If progress.TotalBytes > 0 Then
            Return Math.Max(0.0, Math.Min(1.0, progress.BytesDone / CDbl(progress.TotalBytes)))
        End If
        If progress.Total <= 0 Then Return -1.0
        Return Math.Max(0.0, Math.Min(1.0, progress.Index / CDbl(progress.Total)))
    End Function

    Private Shared Sub ShowRun(line As StatusLine, panel As FilePanelController)
        line.Fraction = FractionOf(panel)
        If Not panel.IsStopping Then line.Command = panel.CancelCommand
    End Sub

End Class
#End If
