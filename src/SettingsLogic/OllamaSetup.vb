#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Threading
Imports System.Threading.Tasks

' FMSWIN-0393 specs/20 slice 20-A3b: the Ollama commands of the OCR and translation rows, copied from
' Table_Form.Ocr.vb :28, :632-659, :700-712, :745-764, :767-795 and :841-843. Table_Form.Ocr.vb is compiled by net48 and
' is NOT edited (R20-22). The question before a download and Download_Progress_Form.RunAsync stay with the caller (they
' need an owner window); the busy flag and the status label are the caller's too.

''' <summary>The Ollama state hint, the model list, and the answers of the install, start and pull commands.</summary>
Friend NotInheritable Class OllamaSetup

    ' Popular, translation-capable Ollama models offered when none are installed (Table_Form.Ocr.vb :28).
    Private Shared ReadOnly OcrRecommendedModels As String() = {
        "qwen2.5:3b", "gemma2:2b", "qwen2.5:1.5b", "llama3.2:3b",
        "qwen2.5", "qwen2.5:7b", "llama3.2", "gemma2", "aya", "mistral", "phi3.5"
    }

    Private Sub New()
    End Sub

    ''' <summary>The recommended models, in the order the model list offers them after the installed ones.</summary>
    Friend Shared Function RecommendedModels() As IReadOnlyList(Of String)
        Return OcrRecommendedModels
    End Function

    ''' <summary>The line to show while the provider is Ollama: not installed, or not running. Nothing when both are fine.</summary>
    Friend Shared Function StateHint() As String
        If Not OllamaManager.IsInstalled() Then
            Return Localization.T("Ollama не установлен - нажмите «Установить Ollama».")
        End If
        If Not OllamaManager.IsProcessRunning() Then
            Return Localization.T("Ollama не запущен - нажмите «Запустить Ollama».")
        End If
        Return Nothing
    End Function

    ''' <summary>The model drop-down: installed models first, then the recommended ones not already listed. An
    ''' unreachable server gives the recommended list; only the caller's own cancellation is rethrown.</summary>
    Friend Shared Async Function ModelChoicesAsync(endpoint As String, ct As CancellationToken) As Task(Of IReadOnlyList(Of String))
        Dim installed As New List(Of String)
        Try
            Dim tr As New OllamaTranslator(If(endpoint, String.Empty).Trim(), "")
            Dim listed As List(Of String) = Await tr.ListModelsAsync(ct)
            If listed IsNot Nothing Then installed = listed
        Catch ex As OperationCanceledException When ct.IsCancellationRequested
            Throw
        Catch
        End Try

        Dim merged As New List(Of String)(installed)
        For Each m As String In OcrRecommendedModels
            If Not merged.Exists(Function(x) x.Equals(m, StringComparison.OrdinalIgnoreCase)) Then merged.Add(m)
        Next
        Return merged
    End Function

    ''' <summary>The checks before the install question: already installed is Ok, an unsupported system is Warning,
    ''' otherwise Nothing (go on and ask).</summary>
    Friend Shared Function InstallPrecheck() As CommandResult
        If OllamaManager.IsInstalled() Then
            Return CommandResult.Ok(Localization.T("Ollama уже установлен. Нажмите «Запустить Ollama»."))
        End If
        ' Nothing is offered that cannot run here: 32-bit Windows and Windows 7/8.1 cannot start Ollama's installer.
        If Not OllamaManager.IsSupportedOs() Then
            Return CommandResult.Warning(Localization.T("Ollama требует 64-разрядную Windows 10 или новее - на этом компьютере его не установить."))
        End If
        Return Nothing
    End Function

    ''' <summary>What to do with a downloaded installer: a genuine one is run, anything else is discarded and the
    ''' download page is opened. Each branch keeps its sentence of the old form. An empty or missing path is a failed
    ''' download.</summary>
    Friend Shared Function InstallerVerdict(installerPath As String) As CommandResult
        If Not String.IsNullOrEmpty(installerPath) AndAlso System.IO.File.Exists(installerPath) Then
            ' Only a file signed by Ollama is started; anything else is deleted and the download page opened.
            If OllamaManager.IsGenuineInstaller(installerPath) Then
                If OllamaManager.RunInstaller(installerPath) Then
                    Return CommandResult.Ok(Localization.T("Запуск установщика Ollama.."))
                End If
                ' A declined UAC prompt or an antivirus block: the status must not keep saying it is starting.
                OllamaManager.OpenWebPage()
                Return CommandResult.Warning(Localization.T("Не удалось запустить установщик Ollama - открываю сайт Ollama.."))
            End If
            OllamaManager.DiscardInstaller(installerPath)
            OllamaManager.OpenWebPage()
            Return CommandResult.Warning(Localization.T("Установщик Ollama не прошёл проверку подписи - открываю сайт Ollama.."))
        End If
        OllamaManager.OpenWebPage()
        Return CommandResult.Warning(Localization.T("Не удалось скачать. Открываю сайт Ollama.."))
    End Function

    ''' <summary>Starts the Ollama server and waits for it to answer (21 probes, 500 ms apart). Not installed is
    ''' Warning; up is Ok; no answer is Danger. The busy flag and the model list refresh are the caller's.</summary>
    Friend Shared Async Function StartAsync(endpoint As String, ct As CancellationToken) As Task(Of CommandResult)
        If Not OllamaManager.IsInstalled() Then
            Return CommandResult.Warning(Localization.T("Ollama не установлен - нажмите «Установить Ollama»."))
        End If

        OllamaManager.StartServer()

        Dim up As Boolean = False
        Dim tr As New OllamaTranslator(If(endpoint, String.Empty).Trim(), "")
        For i As Integer = 0 To 20
            If Await tr.ProbeAsync(ct) Then
                up = True
                Exit For
            End If
            Await Task.Delay(500, ct)
        Next

        If up Then Return CommandResult.Ok(Localization.T("Ollama запущен."))
        Return CommandResult.Danger(Localization.T("Не удалось запустить Ollama."))
    End Function

    ''' <summary>The line after a model pull.</summary>
    Friend Shared Function PullAnswer(ok As Boolean, modelName As String) As CommandResult
        If ok Then Return CommandResult.Ok(Localization.TF("Модель установлена: {0}", modelName))
        Return CommandResult.Danger(Localization.T("Не удалось загрузить модель (Ollama запущен?)"))
    End Function

End Class
#End If
