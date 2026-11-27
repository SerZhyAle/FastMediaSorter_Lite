#If Not NETFRAMEWORK Then
Option Strict On

Imports Fms.UiKit.Model

Friend NotInheritable Class AskScenes
    Private Sub New()
    End Sub

    Friend Shared Function All() As DialogScene()
        Dim none As New AskFileFacts(1024, New Date(2026, 1, 2, 3, 4, 5))
        Return {
            QuestionScene("ask-name-collision", Function() AskSpecs.NameCollision("photo.jpg", none, none)),
            QuestionScene("ask-replace-policy-warning", Function() AskSpecs.ReplacePolicyWarning("photo.jpg")),
            QuestionScene("ask-settings-import", Function() AskSpecs.SettingsImport("1")),
            QuestionScene("ask-hotkey-conflict", Function() AskSpecs.HotkeyConflict("Ctrl+K", "Action")),
            QuestionScene("ask-reset-hotkeys", Function() AskSpecs.ResetHotkeys()),
            QuestionScene("ask-profile-reset-confirm", Function() AskSpecs.ProfileResetConfirm()),
            QuestionScene("ask-editor-unsaved-close", Function() AskSpecs.EditorUnsavedClose()),
            QuestionScene("ask-text-edit-unsaved", Function() AskSpecs.TextEditUnsaved("note.txt")),
            QuestionScene("ask-text-edit-conflict", Function() AskSpecs.TextEditConflict("note.txt")),
            QuestionScene("ask-text-edit-missing", Function() AskSpecs.TextEditMissing("note.txt")),
            QuestionScene("ask-text-edit-unencodable", Function() AskSpecs.TextEditUnencodable("Windows-1251", New String() {"U+5B57"}, 1)),
            QuestionScene("ask-text-draft-found", Function() AskSpecs.TextDraftFound("note.txt", "14:32")),
            QuestionScene("ask-html-history-clear", Function() AskSpecs.HtmlHistoryClear()),
            QuestionScene("ask-document-convert-panel-browser", Function() AskSpecs.DocumentConvertPanel("book.epub", "doc-html-translate 1.0", DocHtmlJobArguments.ModeBrowser)),
            QuestionScene("ask-document-convert-panel-local", Function() AskSpecs.DocumentConvertPanel("book.epub", "doc-html-translate 1.0", DocHtmlJobArguments.ModeLocal, opensInViewer:=True, recognitionForced:=True)),
            QuestionScene("ask-document-convert-panel-paid", Function() AskSpecs.DocumentConvertPanel("notes.txt", "doc-html-translate 1.0", DocHtmlJobArguments.ModePaid, scopeNote:="selection")),
            QuestionScene("ask-document-paid-approval", Function() AskSpecs.DocumentPaidApproval("notes.selection.txt", 5, "selection")),
            QuestionScene("ask-document-paid-no-limit", Function() AskSpecs.DocumentPaidNoLimit("book.epub")),
            QuestionScene("ask-document-converter-missing", Function() AskSpecs.DocumentConverterMissing(False, "")),
            QuestionScene("ask-document-job-running", Function() AskSpecs.DocumentJobRunning("book.epub")),
            QuestionScene("ask-document-results-full", Function() AskSpecs.DocumentResultsFull(1100, 1024)),
            QuestionScene("ask-close-with-unfinished-file-operations", Function() AskSpecs.CloseWithUnfinishedFileOperations(2)),
            QuestionScene("ask-text-open-binary", Function() AskSpecs.TextOpenBinary("data.bin")),
            PromptScene("ask-rename-prompt", Function() AskSpecs.RenamePrompt("photo", ".jpg", Nothing)),
            PromptScene("ask-jump-to-number-prompt", Function() AskSpecs.JumpToNumberPrompt(3, 42)),
            PromptScene("ask-open-url-prompt", Function() AskSpecs.OpenUrlPrompt("http://server/video.mp4"))
        }
    End Function

    Private Shared Function QuestionScene(id As String, make As Func(Of AskSpec)) As DialogScene
        Return New DialogScene(id, "ask", Function(state) KitAskConvert.ToQuestion(make.Invoke(), id)) With {
            .States = {"default"}
        }
    End Function

    Private Shared Function PromptScene(id As String, make As Func(Of PromptSpec)) As DialogScene
        Return New DialogScene(id, "ask", Function(state) KitAskConvert.ToEditor(make.Invoke(), id)) With {
            .States = {"default", "invalid"}
        }
    End Function
End Class
#End If
