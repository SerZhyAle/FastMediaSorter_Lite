#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System
Imports System.Threading.Tasks

''' <summary>
''' The ten commands of the Documents pages of the Settings window: each does the store calls and the off-thread work
''' of the old handler in <c>Table_Form.Documents.vb</c> and returns the answer as a <see cref="CommandResult"/>; none of
''' them touches a control. Moved verbatim (FMSWIN-0393 specs/21 slice 21-A2): every sentence is an existing key. A
''' command that has no answer of its own today returns an empty <c>ok</c> result, and the caller keeps showing the
''' row's own description. Whole-file mainline only.
''' </summary>
Friend NotInheritable Class DocumentSettingsCommands

    Private Sub New()
    End Sub

    ''' <summary>Row <c>doc_clear_history</c>: forgets the remembered reading positions. Bookmarks and the
    ''' appearance records stay.</summary>
    Friend Shared Function ClearReadingHistoryAsync(p As ModernViewerPreferences) As Task(Of CommandResult)
        p.DocumentPageHistory = "[]"
        Return Task.FromResult(CommandResult.Ok(String.Empty))
    End Function

    ''' <summary>Row <c>doc_reset_pdf</c>: every stored <c>Pdf*</c> value goes back to its default;
    ''' <c>FullPdfReader</c> starts with <c>Full</c> and stays.</summary>
    Friend Shared Function ResetPdfAsync(p As ModernViewerPreferences) As Task(Of CommandResult)
        p.ResetDocumentAppearance("pdf")
        Return Task.FromResult(CommandResult.Ok(String.Empty))
    End Function

    ''' <summary>Row <c>doc_reset_epub</c>: every stored <c>Epub*</c> value goes back to its default;
    ''' <c>FullEpubReader</c> stays.</summary>
    Friend Shared Function ResetEpubAsync(p As ModernViewerPreferences) As Task(Of CommandResult)
        p.ResetDocumentAppearance("epub")
        Return Task.FromResult(CommandResult.Ok(String.Empty))
    End Function

    ''' <summary>Row <c>textdoc_clear_history</c>: forgets the encodings and places remembered per file, off the UI
    ''' thread. The files stay as they are; the answer is the row's explanation.</summary>
    Friend Shared Async Function ClearTextHistoryAsync() As Task(Of CommandResult)
        Try
            Dim problem As String = Await Task.Run(
                Function()
                    Dim encodings As TextEncodingMemory = TextEncodingMemory.Current
                    encodings.Clear()
                    Dim places As TextPositionMemory = TextPositionMemory.Current
                    places.Clear()
                    places.Save()
                    Return encodings.Diagnostic & places.Diagnostic
                End Function).ConfigureAwait(False)
            If problem.Length > 0 Then AppFileLogger.LogMessage("Clearing the text file history: " & problem)
            Return If(problem.Length = 0, CommandResult.Ok(Localization.T("История текстовых файлов очищена.")),
                      CommandResult.Danger(Localization.T("Историю не удалось очистить: файл записей недоступен для записи.")))
        Catch ex As Exception
            AppFileLogger.LogException("Settings: clearing the text file history", ex)
            Return CommandResult.Danger(Localization.T("Историю не удалось очистить: файл записей недоступен для записи."))
        End Try
    End Function

    ''' <summary>Row <c>html_reset_appearance</c>: the preference part runs at once, before the returned task starts
    ''' (the caller applies and refreshes in between, as the old handler did); the per-page overrides of the state
    ''' file are cleared off the UI thread and a failure is only logged.</summary>
    Friend Shared Function ResetHtmlAppearanceAsync(p As ModernViewerPreferences) As Task(Of CommandResult)
        p.ResetHtmlAppearance()
        Return Task.Run(
            Function() As CommandResult
                Try
                    Dim state As HtmlReaderState = HtmlReaderState.Current
                    state.ResetAllAppearance()
                    state.Save()
                Catch ex As Exception
                    AppFileLogger.LogException("Settings: resetting the HTML document appearance", ex)
                End Try
                Return CommandResult.Ok(String.Empty)
            End Function)
    End Function

    ''' <summary>Row <c>html_clear_history</c>: removes the reading records and the per-page appearance. The question
    ''' that precedes it stays with the caller.</summary>
    Friend Shared Async Function ClearHtmlHistoryAsync() As Task(Of CommandResult)
        Dim failed As Boolean
        Try
            failed = Await Task.Run(Function()
                                        Dim state As HtmlReaderState = HtmlReaderState.Current
                                        state.Clear()
                                        Return state.Diagnostic.Length > 0
                                    End Function).ConfigureAwait(False)
        Catch ex As Exception
            AppFileLogger.LogException("Settings: clearing the HTML reading history", ex)
            failed = True
        End Try
        Return If(failed, CommandResult.Danger(Localization.T("Историю не удалось очистить: файл записей недоступен для записи.")),
                  CommandResult.Ok(Localization.T("История HTML-страниц очищена.")))
    End Function

    ''' <summary>Row <c>html_clear_runtime</c>: clears only the folders this program owns for its own runs. It runs on
    ''' the thread that calls it, which must be the UI thread that owns the environments.</summary>
    Friend Shared Function ClearHtmlRuntimeAsync() As Task(Of CommandResult)
        Dim complete As Boolean
        Try
            complete = HtmlRuntimeService.ClearOwnedData()
        Catch ex As Exception
            AppFileLogger.LogException("Settings: clearing the HTML runtime data", ex)
        End Try
        Return Task.FromResult(If(complete, CommandResult.Ok(Localization.T("Временные данные просмотра HTML-страниц удалены.")),
                                  CommandResult.Warning(Localization.T("Часть данных используется открытой страницей и останется. Закройте HTML-страницы и повторите очистку."))))
    End Function

    ''' <summary>Row <c>html_runtime_status</c>: the explicit runtime check, detection only, off the UI thread.</summary>
    Friend Shared Async Function CheckHtmlRuntimeAsync() As Task(Of CommandResult)
        Try
            Dim answer As String = Await Task.Run(Function() HtmlRuntimeService.DescribeAvailability()).ConfigureAwait(False)
            Return CommandResult.Neutral(answer)
        Catch ex As Exception
            AppFileLogger.LogException("Settings: checking the HTML runtime", ex)
            Return CommandResult.Danger(Localization.T("Не удалось проверить компонент просмотра HTML-страниц."))
        End Try
    End Function

    ''' <summary>Row <c>doc_converter_check</c>: the explicit readiness check of doc-html-translate, off the UI thread;
    ''' nothing is installed or downloaded.</summary>
    Friend Shared Async Function CheckConverterAsync(location As String) As Task(Of CommandResult)
        Try
            Dim probe = Await Task.Run(Function() DocHtmlConverterLocator.Probe(location)).ConfigureAwait(False)
            Select Case probe.State
                Case DocHtmlConverterState.Ready
                    Return CommandResult.Ok(Localization.TF("Готово: {0}", probe.VersionText))
                Case DocHtmlConverterState.NotRunnable
                    Return CommandResult.Warning(Localization.TF("Программа не ответила на проверку версии: {0}", probe.ExePath))
                Case Else
                    Return CommandResult.Warning(If(probe.FromExplicitChoice, Localization.TF("Выбранная программа не найдена: {0}", probe.ExePath),
                                                    Localization.T("doc-html-translate не найдена на этом компьютере.")))
            End Select
        Catch ex As Exception
            AppFileLogger.LogException("Settings: checking doc-html-translate", ex)
            Return CommandResult.Danger(Localization.T("Не удалось проверить doc-html-translate."))
        End Try
    End Function

    ''' <summary>Row <c>doc_converter_clear</c>: every page of doc-html-translate kept by the viewer except the one a
    ''' running job is writing. <paramref name="clear"/> is <c>Main_Form.ClearDocumentResultsAsync</c>, passed in so this
    ''' class never reaches the main window.</summary>
    Friend Shared Async Function ClearConverterPagesAsync(clear As Func(Of Task(Of (Removed As Integer, Kept As Integer)))) As Task(Of CommandResult)
        Try
            Dim cleared = Await clear().ConfigureAwait(False)
            Return If(cleared.Kept > 0, CommandResult.Warning(Localization.TF("Удалено готовых страниц: {0}; заняты и оставлены: {1}.", cleared.Removed, cleared.Kept)),
                      CommandResult.Ok(Localization.TF("Удалено готовых страниц: {0}.", cleared.Removed)))
        Catch ex As Exception
            AppFileLogger.LogException("Settings: clearing doc-html-translate results", ex)
            Return CommandResult.Danger(Localization.T("Не удалось очистить готовые страницы."))
        End Try
    End Function

End Class
#End If
