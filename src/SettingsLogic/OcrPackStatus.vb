#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic

' FMSWIN-0393 specs/20 slice 20-A3b: the OCR language pack state, copied from Table_Form.Ocr.vb :847-890. The caller
' computes the missing codes (TesseractOcrEngine.MissingLanguageCodes) and runs OptionalRuntimeManager's download; neither
' type is linked into Lite.Tests, so neither is named here.

''' <summary>The words about an OCR language pack: what is missing, and how a download ended.</summary>
Friend NotInheritable Class OcrPackStatus

    Private Sub New()
    End Sub

    ''' <summary>«Уже установлено: пакет {0}» when nothing is missing, otherwise «Не установлено: пакет {0}».</summary>
    Friend Shared Function MissingText(missingCodes As IReadOnlyList(Of String), tessLangs As String) As String
        If missingCodes Is Nothing OrElse missingCodes.Count = 0 Then
            Return Localization.TF("Уже установлено: пакет {0}", tessLangs)
        End If
        Return Localization.TF("Не установлено: пакет {0}", tessLangs)
    End Function

    ''' <summary>FMSWIN-0629 (OCR-OVERLAY 1.5 A.3): the state line of the settings `ocr_download` row when
    ''' packs are missing - the registered missing sentence plus the same facts the download question names,
    ''' appended as one complete sentence: the per-language expected sizes (the recorded estimate, whole MB)
    ''' and the source host.</summary>
    Friend Shared Function MissingDetailText(missingCodes As IReadOnlyList(Of String), preferBest As Boolean, tessLangs As String) As String
        If missingCodes Is Nothing OrElse missingCodes.Count = 0 Then
            Return Localization.TF("Уже установлено: пакет {0}", tessLangs)
        End If
        Return Localization.TF("Не установлено: пакет {0}", tessLangs) & " " &
               Localization.TF("Не хватает: {0}. Источник: {1}.",
                               OcrPackDownload.MissingSizeList(missingCodes, preferBest),
                               Localization.LtrValue(OcrPackDownload.SourceHost()))
    End Function

    ''' <summary>The line after a pack download: Ok «Готово: пакет {0}» or Danger «Не удалось скачать (нет сети?)».</summary>
    Friend Shared Function DoneText(ok As Boolean, tessLangs As String) As CommandResult
        If ok Then Return CommandResult.Ok(Localization.TF("Готово: пакет {0}", tessLangs))
        Return CommandResult.Danger(Localization.T("Не удалось скачать (нет сети?)"))
    End Function

End Class
#End If
