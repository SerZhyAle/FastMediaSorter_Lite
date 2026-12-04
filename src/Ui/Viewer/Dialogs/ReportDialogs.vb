#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports Sza.UiKit.Model

''' <summary>batch-report (structure/v-dialogs.md 3.1, 22-E): sortable, filterable D3 table with Copy and Show in Explorer.</summary>
Friend NotInheritable Class BatchReportDialogs

    Private Sub New()
    End Sub

    Friend Shared Function Report(batchReport As BatchReport) As ReportDialog
        Dim ordered As IReadOnlyList(Of BatchItemResult) = If(batchReport?.RowsWorstFirst(), Array.Empty(Of BatchItemResult)())
        Dim keyByRow As New Dictionary(Of BatchItemResult, String)()
        For i As Integer = 0 To ordered.Count - 1
            keyByRow(ordered(i)) = i.ToString(CultureInfo.InvariantCulture) & ":" & If(ordered(i).Path, ordered(i).Name)
        Next

        Dim table As New ListSpec(Of BatchItemResult)(
            "batch-report.rows",
            Function(r)
                Dim k As String = Nothing
                If r IsNot Nothing AndAlso keyByRow.TryGetValue(r, k) Then Return k
                Return If(r?.Path, If(r?.Name, ""))
            End Function,
            Function(ct) Task.FromResult(ordered)) With {
            .MultiSelect = True,
            .Filter = True,
            .Empty = Function() New EmptyState(Localization.T("В отчёте нет файлов.")),
            .Columns = New ListColumn(Of BatchItemResult)() {
                New ListColumn(Of BatchItemResult)("name", Localization.T("Файл"), Function(r) If(r.Name, "")) With {
                    .Required = True, .Weight = 3, .MinWidth = 160, .Sortable = True, .LtrValue = True},
                New ListColumn(Of BatchItemResult)("state", Localization.T("Состояние"), Function(r) BatchReport.StateText(r.State)) With {
                    .Weight = 1, .MinWidth = 90, .Sortable = True,
                    .Tone = Function(r)
                                Select Case r.State
                                    Case BatchItemState.Failed : Return Tone.Danger
                                    Case BatchItemState.Skipped, BatchItemState.NotStarted : Return Tone.Warning
                                    Case Else : Return Tone.Ok
                                End Select
                            End Function},
                New ListColumn(Of BatchItemResult)("detail", Localization.T("Подробности"), Function(r) BatchReport.DetailText(r)) With {
                    .Weight = 4, .MinWidth = 180, .Sortable = True}}}

        Dim copyCmd As New KitCommand(
            "copy",
            Localization.T("Копировать"),
            Function(ctx)
                Dim selected As BatchItemResult() = ctx.SelectedRows.OfType(Of BatchItemResult)().ToArray()
                Dim text As String = BatchReportCommands.CopyText(selected, ordered)
                If text.Length = 0 Then Return Task.CompletedTask
                Try
                    Clipboard.SetText(text)
                    ctx.Session?.Notify(Localization.T("Скопировано в буфер обмена"), Tone.Ok)
                Catch ex As Exception
                    AppFileLogger.LogException("Batch report: copying to the clipboard", ex)
                    ctx.Session?.Notify(Localization.T("Буфер обмена занят другой программой. Повторите."), Tone.Danger)
                End Try
                Return Task.CompletedTask
            End Function) With {
            .Glyph = "action.copy",
            .Shortcut = "Ctrl+C",
            .CanRun = Function(ctx) ordered.Count > 0}

        Dim showCmd As New KitCommand(
            "show-in-folder",
            Localization.T("Показать в проводнике"),
            Function(ctx)
                Dim first As BatchItemResult = ctx.SelectedRows.OfType(Of BatchItemResult)().FirstOrDefault()
                If first IsNot Nothing Then BatchReportCommands.ShowInFolder(first)
                Return Task.CompletedTask
            End Function) With {
            .Glyph = "content.folder",
            .NeedsSelection = True}

        Return New ReportDialog("batch-report",
                                Localization.T("Отчёт об операции"),
                                If(batchReport IsNot Nothing, batchReport.SummaryLine(), String.Empty)) With {
            .Width = DialogWidth.Wide,
            .Table = table,
            .Commands = New KitCommand() {showCmd, copyCmd},
            .HelpSurface = "batch-report"}
    End Function

    Friend Shared Sub Show(owner As IWin32Window, report As BatchReport)
        Dim unused As DialogOutcome = KitDialogHost.Show(owner, BatchReportDialogs.Report(report))
    End Sub

End Class

''' <summary>file-details (structure/v-dialogs.md 3.2, 22-E): modeless single-instance D3 report that fills in asynchronously.</summary>
Friend NotInheritable Class FileDetailsDialogs

    Private Sub New()
    End Sub

    Friend Shared Function ToReportSection(section As FileDetailSection) As ReportSection
        If section Is Nothing OrElse section.IsEmpty Then Return Nothing
        Dim lines As New List(Of ReportLine)(section.Rows.Count)
        For Each row As FileDetailRow In section.Rows
            If row.Value.Length = 0 Then
                lines.Add(New ReportLine(Localization.T(row.LabelKey), String.Empty))
            Else
                lines.Add(New ReportLine(Localization.T(row.LabelKey), Localization.LtrValue(row.Value)))
            End If
        Next
        Return New ReportSection(Localization.T(section.TitleKey), lines.ToArray())
    End Function

    Friend Shared Function Details(filePath As String,
                                   mediaProvider As Func(Of String, Task(Of List(Of FileDetailSection))),
                                   Optional staticSections As IEnumerable(Of FileDetailSection) = Nothing) As ReportDialog
        Dim gate As New Object()
        Dim loaded As New List(Of FileDetailSection)()
        If staticSections IsNot Nothing Then
            For Each sec As FileDetailSection In staticSections
                If sec IsNot Nothing AndAlso Not sec.IsEmpty Then loaded.Add(sec)
            Next
        End If

        Dim copyFn As Func(Of String) =
            Function()
                Dim snap As FileDetailSection()
                SyncLock gate
                    snap = loaded.ToArray()
                End SyncLock
                Return FileDetailsReport.ToText(snap)
            End Function

        Dim summaryName As String = Localization.LtrValue(If(String.IsNullOrEmpty(filePath), String.Empty, Path.GetFileName(filePath)))
        Dim spec As New ReportDialog("file-details", Localization.T("О файле"), summaryName) With {
            .Width = DialogWidth.Medium,
            .Modal = False,
            .CopyText = copyFn,
            .CopiedLine = Localization.T("Скопировано в буфер обмена"),
            .CopyFailedLine = Localization.T("Буфер обмена занят другой программой. Повторите."),
            .HelpSurface = "file-details"}

        If staticSections IsNot Nothing Then
            spec.Sections = loaded.Select(AddressOf ToReportSection).Where(Function(s) s IsNot Nothing).ToArray()
            Return spec
        End If

        spec.LoadingText = Localization.T("Чтение метаданных файла..")
        spec.Source = Async Function(sink As ISectionSink, ct As CancellationToken) As Task
                          Try
                              Dim fileSections As List(Of FileDetailSection) =
                                  Await Task.Run(Function() FileDetails.BuildSections(filePath), ct).ConfigureAwait(False)
                              If ct.IsCancellationRequested Then Return
                              If fileSections IsNot Nothing Then
                                  For Each sec As FileDetailSection In fileSections
                                      If sec Is Nothing OrElse sec.IsEmpty Then Continue For
                                      SyncLock gate
                                          loaded.Add(sec)
                                      End SyncLock
                                      sink.Add(ToReportSection(sec))
                                  Next
                              End If

                              If mediaProvider IsNot Nothing AndAlso
                                 (FileDetails.IsAudioFile(filePath) OrElse FileDetails.IsVideoFile(filePath)) Then
                                  Dim mediaSections As List(Of FileDetailSection) = Await mediaProvider(filePath).ConfigureAwait(False)
                                  If ct.IsCancellationRequested Then Return
                                  If mediaSections IsNot Nothing Then
                                      For Each sec As FileDetailSection In mediaSections
                                          If sec Is Nothing OrElse sec.IsEmpty Then Continue For
                                          SyncLock gate
                                              loaded.Add(sec)
                                          End SyncLock
                                          sink.Add(ToReportSection(sec))
                                      Next
                                  End If
                              End If
                          Catch ex As OperationCanceledException
                          Catch ex As Exception
                              AppFileLogger.WriteLine("File details not read [" & ex.GetType().Name & "]: " & ex.Message)
                              Dim isEmpty As Boolean
                              SyncLock gate
                                  isEmpty = (loaded.Count = 0)
                              End SyncLock
                              If isEmpty Then
                                  sink.Fail(Localization.T("Не удалось прочитать сведения о файле."))
                              End If
                          End Try
                      End Function
        Return spec
    End Function

    Friend Shared Sub Show(owner As IWin32Window, filePath As String,
                           mediaProvider As Func(Of String, Task(Of List(Of FileDetailSection))))
        Dim unused As DialogOutcome = KitDialogHost.Show(owner, Details(filePath, mediaProvider))
    End Sub

End Class
#End If
