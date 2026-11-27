#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports Xunit

''' <summary>
''' The Ollama commands and the OCR pack words without a form (FMSWIN-0393 specs/20 slice 20-A3b). Nothing here starts or
''' installs Ollama: only the pure answers and an unreachable-endpoint model list are exercised.
''' </summary>
Public Class OllamaSetupTests

    <Fact>
    Public Async Function An_unreachable_endpoint_gives_the_recommended_list_in_order() As Task
        Dim choices As IReadOnlyList(Of String) = Await OllamaSetup.ModelChoicesAsync("http://127.0.0.1:9", CancellationToken.None)
        Assert.Equal(OllamaSetup.RecommendedModels().ToArray(), choices.ToArray())
        Assert.Equal("qwen2.5:3b", choices(0))
    End Function

    <Fact>
    Public Sub A_failed_pull_is_danger_and_a_good_one_is_ok_with_the_model_name()
        Dim bad As CommandResult = OllamaSetup.PullAnswer(False, "m")
        Assert.Equal(CommandResult.ToneDanger, bad.Tone)

        Dim good As CommandResult = OllamaSetup.PullAnswer(True, "llama3.2")
        Assert.Equal(CommandResult.ToneOk, good.Tone)
        Assert.Contains("llama3.2", good.Text)
    End Sub

    <Fact>
    Public Sub OcrPackStatus_an_empty_missing_list_says_already_installed_and_a_non_empty_one_says_not_installed()
        Dim installed As String = OcrPackStatus.MissingText(New List(Of String)(), "rus")
        Assert.Equal(Localization.TF("Уже установлено: пакет {0}", "rus"), installed)

        Dim missing As String = OcrPackStatus.MissingText(New List(Of String) From {"rus"}, "rus")
        Assert.Equal(Localization.TF("Не установлено: пакет {0}", "rus"), missing)
        Assert.NotEqual(installed, missing)
        Assert.Contains("rus", missing)
    End Sub

    <Fact>
    Public Sub OcrPackStatus_a_pack_download_answers_ok_with_the_pack_and_danger_without_the_network()
        Dim ok As CommandResult = OcrPackStatus.DoneText(True, "rus+eng")
        Assert.Equal(CommandResult.ToneOk, ok.Tone)
        Assert.Contains("rus+eng", ok.Text)
        Assert.Equal(CommandResult.ToneDanger, OcrPackStatus.DoneText(False, "rus").Tone)
    End Sub

End Class
#End If
