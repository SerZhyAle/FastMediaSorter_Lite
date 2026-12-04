#If Not NETFRAMEWORK Then
Option Strict On
Imports System.Globalization
Imports System.Threading.Tasks
Imports Fms.UiKit.Model

''' <summary>Page `translation` of the window `settings` (structure/v-settings-a.md section 12, slice 20-F1). Every row AtOnce.
''' Every write goes through the <see cref="OcrSettingsEditor"/> the page shares with `ocr` (<see cref="OcrPage.OcrEditorFor"/>)
''' and ends in <c>ctx.Host.MarkSettingsDirty()</c>. The row `ocr_server` is the page's only state (Ollama installed or
''' running), measured off the UI thread by <c>Refresh</c> and after each command; the API key is write-only (never read back).
''' The model row is a plain text box: the suggestion list of structure 12.5 K17 has no home in the kit yet, so the installed
''' models are not listed.</summary>
Friend NotInheritable Class TranslationPage
    Private Sub New()
    End Sub

    ''' <summary>A brand, the same word in every language - a constant, not a literal (as Table_Form.Ocr.vb :698).</summary>
    Private Const OllamaProductName As String = "Ollama"
    Private Const LibreTranslateProductName As String = "LibreTranslate"

    ''' <summary>The disk and process probe of Ollama (supported system, installed, running); a test replaces it.</summary>
    Friend Shared ServerProbe As Func(Of (Supported As Boolean, Installed As Boolean, Running As Boolean)) =
        Function() (OllamaManager.IsSupportedOs(), OllamaManager.IsInstalled(), OllamaManager.IsProcessRunning())

    ''' <summary>The measured state of the local Ollama, kept in memory so a row reads it without touching the disk.</summary>
    Private NotInheritable Class ServerState
        Friend Supported As Boolean = True
        Friend Installed As Boolean
        Friend Running As Boolean
        Friend Measured As Boolean
        Friend Busy As Boolean

        Friend Sub Measure()
            Dim probe As (Supported As Boolean, Installed As Boolean, Running As Boolean) = ServerProbe.Invoke()
            Supported = probe.Supported
            Installed = probe.Installed
            Running = probe.Running
            Measured = True
        End Sub

        Friend Function IsReady() As Boolean
            Return Not Measured OrElse (Supported AndAlso Installed AndAlso Running)
        End Function

        Friend Function Words() As String
            If Not Measured Then Return String.Empty
            If Not Supported Then Return Localization.T("Ollama требует 64-разрядную Windows 10 или новее - на этом компьютере его не установить.")
            If Not Installed Then Return Localization.T("Ollama не установлен - нажмите «Установить Ollama».")
            If Not Running Then Return Localization.T("Ollama не запущен - нажмите «Запустить Ollama».")
            Return Localization.T("Ollama запущен.")
        End Function
    End Class

    Friend Shared Function Node(ctx As ViewerPageContext) As PageNode
        Return New PageNode("translation", Localization.T("Перевод"), "action.translate") With {
            .IdentityInk = "settingsNavTranslation",
            .Purpose = Localization.T("Чем и на какой язык переводить распознанный текст и как показывать перевод поверх изображения."),
            .HelpId = "settings.translation",
            .Content = Function() Build(ctx)}
    End Function

    Private Shared Function Build(ctx As ViewerPageContext) As SettingsPage
        Dim state As New ServerState()
        Return New SettingsPage With {
            .Groups = New SettingGroup() {BasicGroup(ctx), ProviderGroup(ctx, state)},
            .Refresh = Function(ct) Task.Run(Sub() state.Measure())}
    End Function

    ''' <summary>Runs a write and then marks the preferences changed.</summary>
    Private Shared Sub Dirty(ctx As ViewerPageContext, write As Action)
        write()
        ctx.Host.MarkSettingsDirty()
    End Sub

    Private Shared Function IsOllama(editor As OcrSettingsEditor) As Boolean
        Return Not String.Equals(editor.ReadProvider(), "libretranslate", StringComparison.OrdinalIgnoreCase)
    End Function

    ' ---- 12.2 basic «Язык и панель перевода» ---------------------------------------------------------------------

    Private Shared Function BasicGroup(ctx As ViewerPageContext) As SettingGroup
        Dim editor As OcrSettingsEditor = OcrPage.OcrEditorFor(ctx)

        Dim target As New ChoiceSetting("ocr_target", Localization.T("Язык перевода")) With {
            .Description = Localization.T("Язык, на который будет переведён распознанный текст."),
            .Key = "TranslateTargetLang",
            .Choices = Function() OcrPage.LanguageItems(OcrLanguageCatalog.TargetLanguages()),
            .DefaultValue = Function() If(OcrLanguageCatalog.IsTargetLanguage(Localization.CurrentCode), Localization.CurrentCode, "en"),
            .Read = Function() TargetOf(editor.ReadTarget()),
            .Write = Sub(v) Dirty(ctx, Sub() editor.WriteTarget(v))}

        Dim overlay As New BoolSetting("ocr_overlay_visible", Localization.T("Показывать панель перевода")) With {
            .Description = Localization.T("Показывает или скрывает уже распознанный перевод поверх изображения."),
            .Key = "OverlayVisible",
            .DefaultValue = Function() True,
            .Read = Function() ctx.Host.EnsureOcrSettings().OverlayVisible,       ' the hotkey T changes it too: read on every activation
            .Write = Sub(v) Dirty(ctx, Sub() editor.WriteOverlayVisible(v))}

        Dim opacity As New SliderSetting("ocr_opacity", Localization.T("Непрозрачность панели")) With {
            .Description = Localization.T("Непрозрачность фона перевода: от 30 до 100 %."),
            .Key = "OverlayOpacity",
            .Minimum = 30, .Maximum = 100, .TickEvery = 10,
            .ValueText = Function(n) n.ToString(CultureInfo.CurrentCulture) & " %",
            .DefaultValue = Function() 100,
            .Read = Function() editor.ReadOpacityPercent(),
            .Write = Sub(v) Dirty(ctx, Sub() editor.WriteOpacityPercent(v))}

        Return New SettingGroup("basic", Localization.T("Язык и панель перевода")) With {
            .InitiallyOpen = True,
            .Rows = New SettingBase() {target, overlay, opacity}}
    End Function

    ''' <summary>A stored code the picker cannot show reads as English (OcrTranslateSettings.Load).</summary>
    Private Shared Function TargetOf(stored As String) As String
        Return If(OcrLanguageCatalog.IsTargetLanguage(stored), stored, "en")
    End Function

    ' ---- 12.3 provider «Сервис перевода» -------------------------------------------------------------------------

    Private Shared Function ProviderGroup(ctx As ViewerPageContext, state As ServerState) As SettingGroup
        Dim editor As OcrSettingsEditor = OcrPage.OcrEditorFor(ctx)

        ' Brand names: one word in every language, so they are not translated.
        Dim provider As New ChoiceSetting("ocr_provider", Localization.T("Переводчик")) With {
            .Description = Localization.T("Выберите локальный или сетевой движок, который выполнит перевод."),
            .Key = "TranslateProvider",
            .Choices = Function() New ChoiceItem() {New ChoiceItem("ollama", OllamaProductName), New ChoiceItem("libretranslate", LibreTranslateProductName)},
            .DefaultValue = Function() "ollama",
            .Read = Function() If(IsOllama(editor), "ollama", "libretranslate"),
            .Write = Sub(v) Dirty(ctx, Sub() editor.WriteProvider(v))}

        Dim endpoint As New TextSetting("ocr_endpoint", Localization.T("Адрес сервиса")) With {
            .Description = Localization.T("URL API выбранного сервиса перевода."),
            .Key = "TranslateEndpoint",
            .LtrValue = True,
            .DefaultValue = Function() String.Empty,
            .Read = Function() editor.ReadEndpoint(),
            .Validate = Function(v) If(SettingsSearchRules.IsServiceEndpoint(If(v, String.Empty).Trim()), Nothing,
                                       Localization.T("Укажите полный адрес HTTP или HTTPS.")),
            .Write = Sub(v) Dirty(ctx, Sub() editor.WriteEndpoint(v))}                 ' an invalid value never reaches here (Validate)

        Dim apiKey As New SecretSetting("ocr_api", Localization.T("API-ключ")) With {
            .Description = Localization.T("Ключ доступа нужен только сервисам, которые его требуют."),
            .Key = "TranslateApiKey",
            .HasValue = Function() editor.HasApiKey(),
            .Write = Sub(v) Dirty(ctx, Sub() editor.WriteApiKey(v)),
            .Clear = Sub() Dirty(ctx, Sub() editor.WriteApiKey(Nothing))}
        apiKey.EnabledWhen = Function() Not IsOllama(editor)
        apiKey.DisabledReason = Function() apiKey.Description & " " & Localization.TF("Доступно при включении: {0}.", LibreTranslateProductName)

        Return New SettingGroup("provider", Localization.T("Сервис перевода")) With {
            .InitiallyOpen = True,
            .Rows = New SettingBase() {provider, endpoint, ServerRow(ctx, editor, state), ModelRow(ctx, editor, state), apiKey}}
    End Function

    ''' <summary>The rows that only make sense for the local Ollama are greyed for another provider; the reason names the service.</summary>
    Private Shared Sub GreyUnlessOllama(row As SettingBase, editor As OcrSettingsEditor, description As String)
        row.EnabledWhen = Function() IsOllama(editor)
        row.DisabledReason = Function() description & " " & Localization.TF("Доступно при включении: {0}.", OllamaProductName)
    End Sub

    ' ---- row 3 ocr_server ----------------------------------------------------------------------------------------

    Private Shared Function ServerRow(ctx As ViewerPageContext, editor As OcrSettingsEditor, state As ServerState) As StateSetting
        Dim install As New KitCommand("ocr-ollama-install", Localization.T("Установить Ollama"),
            Function(c) RunInstall(ctx, state, c)) With {
            .Glyph = "action.install",
            .CanRun = Function(c) Not state.Busy}
        Dim start As New KitCommand("ocr-ollama-start", Localization.T("Запустить Ollama"),
            Function(c) RunStart(ctx, editor, state, c)) With {
            .Glyph = "action.run",
            .CanRun = Function(c) Not state.Busy}

        Dim row As New StateSetting("ocr_server", Localization.T("Локальный сервер Ollama")) With {
            .Description = Localization.T("Установите или запустите Ollama для локального перевода."),
            .State = Function() ServerAvailability(state, install, start),
            .Text = Function() state.Words(),
            .Tone = Function() If(state.IsReady(), Tone.Ok, Tone.Warning),
            .Busy = Function() state.Busy}
        GreyUnlessOllama(row, editor, row.Description)
        Return row
    End Function

    ''' <summary>One repair at a time: install while Ollama is absent, start while it is installed and not running.</summary>
    Private Shared Function ServerAvailability(state As ServerState, install As KitCommand, start As KitCommand) As Availability
        If Not state.Measured Then Return Availability.Ready
        If Not state.Supported Then Return Availability.Broken(state.Words(), Nothing)
        If Not state.Installed Then Return Availability.Broken(state.Words(), install)
        If Not state.Running Then Return Availability.Broken(state.Words(), start)
        Return Availability.Ready
    End Function

    Private Shared Async Function RunInstall(ctx As ViewerPageContext, state As ServerState, c As CommandContext) As Task
        state.Busy = True
        Try
            Dim answer As CommandResult = Await ctx.Host.InstallOllamaAsync(c.Session.OwnerHandle)
            If answer IsNot Nothing Then c.Session.Notify(answer.Text, PageRows.ToneOf(answer.Tone))
        Catch ex As Exception
            AppFileLogger.LogException("Settings: installing Ollama", ex)
            c.Session.Notify(FailureText.Describe(ex), Tone.Danger)
        Finally
            state.Busy = False
        End Try
        Await Task.Run(Sub() state.Measure())
        Await c.Session.RefreshAsync()
    End Function

    Private Shared Async Function RunStart(ctx As ViewerPageContext, editor As OcrSettingsEditor, state As ServerState,
                                           c As CommandContext) As Task
        Dim endpoint As String = editor.ReadEndpoint()
        Dim answer As CommandResult = Nothing
        state.Busy = True
        Try
            Await c.Session.RunInStatusAsync(Localization.T("Запуск Ollama.."),
                Async Function(sink, ct)
                    answer = Await OllamaSetup.StartAsync(endpoint, ct)
                End Function)
        Catch ex As OperationCanceledException
            ' the person closed the window: nothing to say
        Catch ex As Exception
            AppFileLogger.LogException("Settings: starting Ollama", ex)
            c.Session.Notify(FailureText.Describe(ex), Tone.Danger)
        Finally
            state.Busy = False
        End Try
        If answer IsNot Nothing Then c.Session.Notify(answer.Text, PageRows.ToneOf(answer.Tone))
        Await Task.Run(Sub() state.Measure())
        Await c.Session.RefreshAsync()
    End Function

    ' ---- row 4 ocr_model -----------------------------------------------------------------------------------------

    Private Shared Function ModelRow(ctx As ViewerPageContext, editor As OcrSettingsEditor, state As ServerState) As TextSetting
        Dim pull As New KitCommand("ocr-model-pull", Localization.T("Загрузить"),
            Function(c) RunPull(ctx, editor, state, c)) With {
            .Glyph = "action.download",
            .CanRun = Function(c) IsOllama(editor) AndAlso editor.ReadModel().Trim().Length > 0 AndAlso Not state.Busy,
            .DisabledReason = Function(c) If(editor.ReadModel().Trim().Length = 0, Localization.T("Укажите имя модели (например, llama3.2)"), Nothing)}

        Dim row As New TextSetting("ocr_model", Localization.T("Модель перевода")) With {
            .Description = Localization.T("Модель Ollama; отсутствующую модель можно загрузить этой же строкой."),
            .Key = "OllamaModel",
            .LtrValue = True,
            .DefaultValue = Function() "qwen2.5:3b",
            .Read = Function() editor.ReadModel(),
            .Write = Sub(v) Dirty(ctx, Sub() editor.WriteModel(v)),
            .Command = pull}
        GreyUnlessOllama(row, editor, row.Description)
        Return row
    End Function

    Private Shared Async Function RunPull(ctx As ViewerPageContext, editor As OcrSettingsEditor, state As ServerState,
                                          c As CommandContext) As Task
        Dim model As String = editor.ReadModel().Trim()
        If model.Length = 0 Then
            c.Session.Notify(Localization.T("Укажите имя модели (например, llama3.2)"), Tone.Warning)
            Return
        End If
        state.Busy = True
        Try
            Dim answer As CommandResult = Await ctx.Host.PullOllamaModelAsync(c.Session.OwnerHandle, editor.ReadEndpoint(), model)
            If answer IsNot Nothing Then c.Session.Notify(answer.Text, PageRows.ToneOf(answer.Tone))
        Catch ex As Exception
            AppFileLogger.LogException("Settings: pulling an Ollama model", ex)
            c.Session.Notify(FailureText.Describe(ex), Tone.Danger)
        Finally
            state.Busy = False
        End Try
        Await c.Session.RefreshAsync()
    End Function
End Class
#End If
