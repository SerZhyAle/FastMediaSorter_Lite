#If Not NETFRAMEWORK Then
Option Strict On

Imports Sza.UiKit.Model

Friend NotInheritable Class AskScenes
    Private Sub New()
    End Sub

    Friend Shared Function All() As DialogScene()
        Dim none As New AskFileFacts(1024, New Date(2026, 1, 2, 3, 4, 5))
        Return {
            QuestionScene("ask-name-collision", Function() AskSpecs.NameCollision("photo.jpg", none, none)),
            QuestionScene("q.batch-collision", Function() AskSpecs.BatchNameCollision(3, 10)),
            QuestionScene("ask-replace-policy-warning", Function() AskSpecs.ReplacePolicyWarning("photo.jpg")),
            QuestionScene("ask-settings-import", Function() AskSpecs.SettingsImport("1")),
            QuestionScene("ask-hotkey-conflict", Function() AskSpecs.HotkeyConflict("Ctrl+K", "Action")),
            QuestionScene("ask-reset-hotkeys", Function() AskSpecs.ResetHotkeys()),
            QuestionScene("ask-reset-gesture-actions", Function() AskSpecs.ResetGestureActions()),
            QuestionScene("ask-clear-recent-list", Function() AskSpecs.ClearRecentList(False)),
            QuestionScene("ask-profile-reset-confirm", Function() AskSpecs.ProfileResetConfirm()),
            QuestionScene("ask-text-edit-unsaved", Function() AskSpecs.TextEditUnsaved("note.txt")),
            QuestionScene("ask-text-edit-conflict", Function() AskSpecs.TextEditConflict("note.txt")),
            QuestionScene("ask-text-edit-missing", Function() AskSpecs.TextEditMissing("note.txt")),
            QuestionScene("ask-text-edit-unencodable", Function() AskSpecs.TextEditUnencodable("Windows-1251", New String() {"U+5B57"}, 1)),
            QuestionScene("ask-text-draft-found", Function() AskSpecs.TextDraftFound("note.txt", "14:32")),
            QuestionScene("ask-html-history-clear", Function() AskSpecs.HtmlHistoryClear()),
            QuestionScene("ask-clear-reading-history", Function() AskSpecs.ClearReadingHistory()),
            QuestionScene("ask-reset-pdf-settings", Function() AskSpecs.ResetPdfSettings()),
            QuestionScene("ask-reset-epub-settings", Function() AskSpecs.ResetEpubSettings()),
            QuestionScene("ask-clear-text-history", Function() AskSpecs.ClearTextHistory()),
            QuestionScene("ask-reset-html-appearance", Function() AskSpecs.ResetHtmlAppearance()),
            QuestionScene("ask-clear-converter-pages", Function() AskSpecs.ClearConverterPages()),
            QuestionScene("ask-document-convert-panel-browser", Function() AskSpecs.DocumentConvertPanel("book.epub", "doc-html-translate 1.0", DocHtmlJobArguments.ModeBrowser)),
            QuestionScene("ask-document-convert-panel-local", Function() AskSpecs.DocumentConvertPanel("book.epub", "doc-html-translate 1.0", DocHtmlJobArguments.ModeLocal, opensInViewer:=True, recognitionForced:=True)),
            QuestionScene("ask-document-convert-panel-paid", Function() AskSpecs.DocumentConvertPanel("notes.txt", "doc-html-translate 1.0", DocHtmlJobArguments.ModePaid, scopeNote:="selection")),
            QuestionScene("ask-document-paid-approval", Function() AskSpecs.DocumentPaidApproval("notes.selection.txt", 5, "selection")),
            QuestionScene("ask-document-paid-no-limit", Function() AskSpecs.DocumentPaidNoLimit("book.epub")),
            QuestionScene("ask-document-converter-missing", Function() AskSpecs.DocumentConverterMissing(False, "")),
            QuestionScene("ask-document-job-running", Function() AskSpecs.DocumentJobRunning("book.epub")),
            QuestionScene("ask-document-results-full", Function() AskSpecs.DocumentResultsFull(1100, 1024)),
            QuestionScene("ask-document-result-empty-page", Function() AskSpecs.DocumentResultEmptyPage("book.epub")),
            QuestionScene("ask-document-convert-show-here", Function() AskSpecs.DocumentConvertShowHere("book.epub")),
            QuestionScene("ask-close-with-unfinished-file-operations", Function() AskSpecs.CloseWithUnfinishedFileOperations(2)),
            QuestionScene("ask-text-open-binary", Function() AskSpecs.TextOpenBinary("data.bin")),
            QuestionScene("q.slow-transfer", Function() AskSpecs.SlowTransfer("120 MB")),
            QuestionScene("q.html-external-link", Function() AskSpecs.ExternalLink("https://example.org/page", "q.html-external-link")),
            QuestionScene("q.html-external-resources", Function() AskSpecs.ExternalResources(New String() {"https://cdn.example.org", "https://fonts.example.org"})),
            QuestionScene("q.browser-translate-install", Function() AskSpecs.BrowserTranslateInstall()),
            QuestionScene("q.assoc-image-done", Function() AskSpecs.AssociationsDone(New String() {".jpg", ".png", ".webp", ".heic"}, "q.assoc-image-done")),
            QuestionScene("q.ocr-packs", Function() AskSpecs.OcrPacks(New String() {"eng", "rus"}, False)),
            QuestionScene("q.streams-done", Function() AskSpecs.StreamsDone(Localization.TF("Каталог потоков успешно создан: {0} записей.", 42))),
            QuestionScene("q.resource-pin-new", Function() AskSpecs.TrustNewServer("nas.local", "SHA256:sample-fingerprint")),
            QuestionScene("q.resource-cert", Function() AskSpecs.TrustCertificate(ExchangeResourceText.CertificateTitle(), ExchangeResourceText.CertificateQuestion("server.example.org", "SHA256:sample-fingerprint"), "q.resource-cert")),
            QuestionScene("q.secure-translate", Function() AskSpecs.SecureTranslate("translator.example.org")),
            QuestionScene("q.share-missing", Function() AskSpecs.ShareComponentMissing(ProductNames.ShareManager)),
            QuestionScene("q.runtime-install", Function() AskSpecs.RuntimeInstall(Localization.T("Загрузка компонента"))),
            QuestionScene("q.runtime-vc", Function() AskSpecs.RuntimeVcInstall(Localization.T("Установка компонента Windows"))),
            QuestionScene("q.html-insecure", Function() AskSpecs.InsecureConnection(Localization.TF("Адрес {0} использует незащищённое соединение HTTP: страницу можно подсмотреть или подменить по дороге. Открыть всё равно?", "http://example.org"))),
            QuestionScene("q.remove-resource", Function() AskSpecs.RemoveResource("NAS Photos")),
            QuestionScene("q.forget-server-key", Function() AskSpecs.ForgetServerKey("SHA256:sample-fingerprint")),
            PromptScene("prompt-rename-file", Function() AskSpecs.RenamePrompt("photo", ".jpg", Nothing)),
            PromptScene("prompt-jump-number", Function() AskSpecs.JumpToNumberPrompt(3, 42)),
            PromptScene("prompt-open-url", Function() AskSpecs.OpenUrlPrompt("http://server/video.mp4"))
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
