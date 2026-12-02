Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports Xunit

''' <summary>
''' «Продолжить» is two words in six languages: the answer of a confirmation (Continue) and the video menu's second
''' state (Resume). The plain key carries the first; the video menu asks for its own context. Found on the captured
''' export confirmation of the Settings window (FMSWIN-0486): the question ended in «Continue?» and its button read
''' «Resume». The Lite.Tests parity run is the wider guard; this runs where the UI tests run.
''' </summary>
<Collection("UiSerial")>
<Trait("Kind", "UiKit")>
Public NotInheritable Class ContinueWordFacts

    <Theory>
    <InlineData("en", "Continue", "Resume")>
    <InlineData("de", "Fortfahren", "Fortsetzen")>
    <InlineData("it", "Continua", "Riprendi")>
    <InlineData("es", "Continuar", "Reanudar")>
    <InlineData("fr", "Continuer", "Reprendre")>
    <InlineData("pt", "Continuar", "Retomar")>
    Public Sub A_confirmation_continues_and_the_video_menu_resumes(code As String, confirmation As String, videoMenu As String)
        Using SceneLanguage.Apply(code)
            Assert.Equal(confirmation, Global.fmsl.Localization.T("Продолжить"))
            Assert.Equal(videoMenu, Global.fmsl.Localization.TC("video", "Продолжить"))
        End Using
    End Sub

    <Theory>
    <InlineData("uk", "Продовжити")>
    <InlineData("ar", "متابعة")>
    <InlineData("hi", "जारी रखें")>
    <InlineData("zh", "继续")>
    Public Sub The_other_languages_use_one_word_for_both(code As String, word As String)
        Using SceneLanguage.Apply(code)
            Assert.Equal(word, Global.fmsl.Localization.T("Продолжить"))
            Assert.Equal(word, Global.fmsl.Localization.TC("video", "Продолжить"))
        End Using
    End Sub

End Class
