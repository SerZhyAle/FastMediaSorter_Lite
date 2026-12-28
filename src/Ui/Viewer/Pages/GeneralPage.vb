#If Not NETFRAMEWORK Then
Option Strict On
Imports System.Globalization
Imports System.Linq
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>Page `general` of the window `settings` (structure/v-settings-a.md section 2). Every row AtOnce.</summary>
Friend NotInheritable Class GeneralPage
    Private Sub New()
    End Sub

    ''' <summary>Row settings_export_personal: a field of the page, False each time the page is built (structure 2.5).</summary>
    Private Shared _exportPersonal As Boolean

    Friend Shared Function Node(ctx As ViewerPageContext) As PageNode
        Return New PageNode("general", Localization.T("Общие"), "app.settings") With {
            .IdentityInk = "settingsNavGeneral",
            .Purpose = Localization.T("Язык, оформление, запуск программы и перенос настроек целиком."),
            .HelpId = "settings.general",
            .Content = Function() Build(ctx)}
    End Function

    Private Shared Function Build(ctx As ViewerPageContext) As SettingsPage
        _exportPersonal = False
        Return New SettingsPage With {
            .Groups = New SettingGroup() {SecondaryInstanceGroup(), BasicGroup(ctx), InterfaceGroup(ctx), StartupGroup(ctx), AdvancedGroup(ctx)}}
    End Function

    Private Shared Function SecondaryInstanceGroup() As SettingGroup
        Return New SettingGroup("secondary_instance_warning", "") With {
            .Collapsible = False,
            .InitiallyOpen = True,
            .Availability = Function() If(MultiWindowPolicy.IsSecondaryInstance(),
                                          Availability.Off(Localization.T("Это дополнительное окно. Изменения настроек действуют до его закрытия и не сохраняются - настройки хранит первое окно."), Nothing),
                                          Availability.Ready),
            .VisibleWhen = Function() MultiWindowPolicy.IsSecondaryInstance(),
            .Rows = Array.Empty(Of SettingBase)()}
    End Function

    ' ---- 2.2 basic «Язык и оформление» ---------------------------------------------------------------------------

    Private Shared Function BasicGroup(ctx As ViewerPageContext) As SettingGroup
        Dim language As New ChoiceSetting("interface_language", Localization.T("Язык интерфейса")) With {
            .Description = Localization.T("Выберите, на каком языке показывать интерфейс."),
            .Key = "UiLanguage",
            .Choices = Function() InterfaceChoices.Languages().
                Select(Function(l) New ChoiceItem(l.Code, l.Endonym) With {.Image = l.Image}).ToArray(),
            .Read = Function() Localization.CurrentCode,
            .Write = Sub(code) ctx.Host.SetUiLanguage(code),           ' not saved in a second window (secondary_instance_warning says so)
            .DefaultValue = Function() Localization.DefaultCode()}

        Dim theme As New ChoiceSetting("ui_theme", Localization.T("Тема оформления")) With {
            .Description = Localization.T("Светлая, тёмная или как в Windows - для всех окон просмотрщика и менеджера общего доступа."),
            .Key = "UiTheme",
            .Choices = Function() PageRows.ItemsOf(InterfaceChoices.Themes()),
            .Read = Function() ThemeModes.ToSetting(ThemeService.Mode),
            .Write = Sub(id) ThemeService.SetMode(ThemeModes.Parse(id)),   ' stores, repaints, tells the Share Manager
            .DefaultValue = Function() "system"}

        Dim scale As New ChoiceSetting("interface_scale", Localization.T("Масштаб интерфейса")) With {
            .Description = Localization.T("Множитель масштаба Windows для настроек, плавающих панелей и текстового просмотра. Системный - без изменения."),
            .Key = "InterfaceScaleRelativePercent",
            .Choices = Function() PageRows.ItemsOf(InterfaceChoices.ScaleItems(ctx.Preferences.Invoke())),
            .Read = Function() InterfaceChoices.ScaleId(ctx.Preferences.Invoke()),
            .Write = Sub(id) PageRows.Store(ctx, Sub(p) InterfaceChoices.WriteScale(p, id)),   ' no restart question: the kit follows the scale live
            .DefaultValue = Function() "0"}

        Dim motion = PageRows.Bool(ctx, "reduce_motion", Localization.T("Уменьшать анимацию"),
            Localization.T("Отключает декоративные переходы, анимацию ореола и движение фона у аудио без обложки."),
            Function(p) p.ReduceMotion, Sub(p, v) p.ReduceMotion = v)

        Return New SettingGroup("basic", Localization.T("Язык и оформление")) With {
            .InitiallyOpen = True,
            .Rows = New SettingBase() {language, theme, scale, motion}}
    End Function

    ' ---- 2.3 interface «Плавающие панели» ------------------------------------------------------------------------

    Private Shared Function InterfaceGroup(ctx As ViewerPageContext) As SettingGroup
        Dim pinned = PageRows.Bool(ctx, "chrome_pinned", Localization.T("Не скрывать плавающие панели"),
            Localization.T("Панели не исчезают сами и остаются над изображением постоянно."),
            Function(p) p.ChromePinned, Sub(p, v) p.ChromePinned = v)

        Dim size = PageRows.Choice(ctx, "chrome_size", Localization.T("Размер панелей"),
            Localization.T("Малые, средние или крупные; адаптивный следит и за шириной окна."),
            Function() PageRows.Items("small", Localization.T("Маленький"), "medium", Localization.T("Средний"), "large", Localization.T("Большой"),
                                      "adaptive", Localization.T("Адаптивный"), "touch", Localization.T("Крупные цели (касание)")),
            Function(p) p.ChromeSize, Sub(p, v) p.ChromeSize = v)

        Dim panelScale = PageRows.Slider(ctx, "chrome_scale", Localization.T("Масштаб панелей"),
            Localization.T("Масштаб плавающих панелей от 30 % до 300 %. Изменения сразу видны в окне просмотрщика."),
            UiScale.MinPanelScalePercent, UiScale.MaxPanelScalePercent, 10, UiScale.DefaultPanelScalePercent,
            Function(v) String.Format(CultureInfo.CurrentCulture, "{0} %", v),
            Function(p) p.ChromeScalePercent, Sub(p, v) p.ChromeScalePercent = v,
            live:=True)

        Dim opacity = PageRows.Slider(ctx, "chrome_opacity", Localization.T("Непрозрачность панели"),
            Localization.T("Чем меньше значение, тем прозрачнее плавающие панели."),
            0, 100, 10, 86, Function(v) String.Format(CultureInfo.CurrentCulture, "{0} %", v),
            Function(p) p.ChromeOpacityPercent, Sub(p, v) p.ChromeOpacityPercent = v)

        Dim corners = PageRows.Number(ctx, "chrome_corners", Localization.T("Скругление углов панелей"),
            Localization.T("Радиус скругления углов плавающих панелей в пикселях. 0 - прямые углы."),
            0, 16, 6, Localization.T("пикс."),
            Function(p) p.ChromeCornerRadius, Sub(p, v) p.ChromeCornerRadius = v)

        Dim resetPlacesCommand As New KitCommand("chrome_reset_places", Localization.T("Сбросить"),
            Function(c)
                ctx.Host.ResetChromePanelPlaces()            ' the viewer's own status line says what changed
                Return Task.CompletedTask
            End Function) With {.Glyph = "action.reset"}
        Dim resetPlaces As New ActionSetting("chrome_reset_places", Localization.T("Вернуть панели на места")) With {
            .Description = Localization.T("Возвращает перемещённые панели на места по умолчанию, в том числе потерянную. Кнопки и закрепление не меняются."),
            .Commands = New KitCommand() {resetPlacesCommand}}

        Return New SettingGroup("interface", Localization.T("Плавающие панели")) With {
            .InitiallyOpen = True,
            .Rows = New SettingBase() {pinned, size, panelScale, opacity, corners, resetPlaces}}
    End Function

    ' ---- 2.4 startup «Запуск» -----------------------------------------------------------------------------------

    Private Shared Function StartupGroup(ctx As ViewerPageContext) As SettingGroup
        Dim startOpen = PageRows.Choice(ctx, "startup_open", Localization.T("При запуске открывать"),
            Localization.T("Что будет показано при обычном запуске без файла в командной строке."),
            Function() PageRows.Items("home", Localization.T("Стартовую страницу"), "lastFolder", Localization.T("Последнюю папку"), "lastFile", Localization.T("Последний файл")),
            Function(p) p.StartupOpenMode, Sub(p, v) p.StartupOpenMode = v)

        Dim resumeRow = PageRows.Bool(ctx, "resume_last_playback", Localization.T("Продолжать с последнего файла"),
            Localization.T("При запуске открыть файл, который был на экране, и продолжить видео с той же позиции. Если файл недоступен - окно остаётся пустым."),
            Function(p) p.ResumeLastPlayback, Sub(p, v) p.ResumeLastPlayback = v)

        Dim backgroundPreload = PageRows.Bool(ctx, "background_preload", Localization.T("Фоновая подгрузка"),
            Localization.T("После показа текущего файла программа на фоне читает папку и заранее подгружает в память ближайшие файлы вперёд и назад."),
            Function(p) p.BackgroundPreload, Sub(p, v) p.BackgroundPreload = v)
        backgroundPreload.Key = "BackgroundPreload"
        backgroundPreload.DefaultValue = Function() True

        Dim preloadBuffer = PageRows.Number(ctx, "background_preload_buffer_size", Localization.T("Размер буфера"),
            Localization.T("Сколько соседних файлов вперёд и назад держать в памяти на фоне. Общий расход памяти ограничен автоматически."),
            ModernViewerPreferences.BackgroundPreloadBufferSizeMin,
            ModernViewerPreferences.BackgroundPreloadBufferSizeMax,
            BackgroundPreloadPlan.DefaultBufferSize,
            Nothing,
            Function(p) p.BackgroundPreloadBufferSize, Sub(p, v) p.BackgroundPreloadBufferSize = v)
        preloadBuffer.Key = "BackgroundPreloadBufferSize"
        preloadBuffer.EnabledWhen = Function() ctx.Preferences.Invoke().BackgroundPreload
        preloadBuffer.DisabledReason = Function() Localization.T("Сначала включите фоновую подгрузку.")

        Dim newWindows As New BoolSetting("allow_new_windows", Localization.T("Разрешать запуск в новых окнах")) With {
            .Description = Localization.T("Действует со следующего запуска. Настройки и позицию окна хранит первое окно. Помните: выделив в проводнике десять файлов, вы получите десять окон. По умолчанию выключено."),
            .Key = "AllowNewWindows",
            .Read = Function() ctx.Preferences.Invoke().AllowNewWindows,
            .Write = Sub(v)
                         Dim p As ModernViewerPreferences = ctx.Preferences.Invoke()
                         p.AllowNewWindows = v
                         p.PersistAllowNewWindows()          ' its own value at once, also from a second window
                     End Sub,
            .DefaultValue = Function() False}

        Dim appCommandsRow As New BoolSetting("app_commands", Localization.T("Разрешить команды от других программ")) With {
            .Description = Localization.T("Безопасные команды (commands, version, status, show, quit) работают всегда. Команды, затрагивающие файлы, экран, буфер обмена или сеть, выполняются только при включённой настройке. Изменить её можно здесь или командой setup на этом компьютере."),
            .Key = "AllowAppCommands",
            .Read = Function() AppCommands.AppCommandsSetting.IsAllowed(),
            .Write = Sub(v) AppCommands.AppCommandsSetting.SetAllowed(v),
            .DefaultValue = Function() False}

        Dim welcomeCommand As New KitCommand("welcome_replay", Localization.T("Открыть"),
            Function(c)
                ctx.Host.ShowWelcome()                       ' D7 over the viewer; a second press while it is open is a no-op
                Return Task.CompletedTask
            End Function) With {.Glyph = "app.help"}
        Dim welcome As New ActionSetting("welcome_replay", Localization.T("Показать приветственные шаги снова")) With {
            .Description = Localization.T("Открывает пошаговую настройку: язык, фон, сортировка, удаление и связи файлов."),
            .Commands = New KitCommand() {welcomeCommand}}

        Return New SettingGroup("startup", Localization.T("Запуск")) With {
            .InitiallyOpen = True,
            .Rows = New SettingBase() {startOpen, resumeRow, backgroundPreload, preloadBuffer, newWindows, appCommandsRow, welcome}}
    End Function

    ' ---- 2.5 advanced «Перенос и сброс настроек» -----------------------------------------------------------------

    Private Shared Function AdvancedGroup(ctx As ViewerPageContext) As SettingGroup
        Dim personal As New BoolSetting("settings_export_personal", Localization.T("Включить личные данные")) With {
            .Description = Localization.T("История папок и позиции просмотра попадут в файл. API-ключи и пароли - никогда."),
            .Read = Function() _exportPersonal,
            .Write = Sub(v) _exportPersonal = v}

        Dim transfer As New ActionSetting("settings_transfer", Localization.T("Дополнительные настройки")) With {
            .Description = Localization.T("Получатели, язык, тема, звук, OCR и история сохранятся."),
            .Commands = New KitCommand() {ExportCommand(ctx), ImportCommand(ctx), DefaultsCommand(ctx)}}

        Dim resetCommand As New KitCommand("profile_reset_all", Localization.T("Сбросить настройки"),
            Function(c) RunProfileReset(ctx, c)) With {
            .Rank = CommandRank.Destructive, .Glyph = "action.reset"}
        Dim reset As New ActionSetting("profile_reset_all", Localization.T("Сброс настроек")) With {
            .Description = Localization.T("Вернёт настройки просмотрщика к значениям по умолчанию. Язык, тема, пароли и история останутся. Прежние значения сохранятся в файл."),
            .EnabledWhen = Function() Not MultiWindowPolicy.IsSecondaryInstance(),
            .DisabledReason = Function() Localization.T("Сброс настроек выполняется из первого окна программы. Закройте это окно и откройте настройки там."),
            .Commands = New KitCommand() {resetCommand}}

        Return New SettingGroup("advanced", Localization.T("Перенос и сброс настроек")) With {
            .InitiallyOpen = False,
            .Summary = Function() Localization.T("Экспорт, импорт, возврат к умолчаниям"),
            .Description = Localization.T("Файл содержит только дополнительные настройки. Получатели, язык, тема, звук и OCR не включаются."),
            .Rows = New SettingBase() {personal, transfer, reset}}
    End Function

    Friend Shared Function ExportPersonalQuestion() As QuestionDialog
        Return PageRows.Question("q.settings-export-personal", Localization.T("Настройки"),
            Localization.T("В файл попадут пути к вашим папкам и позиции просмотра. Продолжить?"),
            Localization.T("Продолжить"))
    End Function

    Friend Shared Function DefaultsQuestion() As QuestionDialog
        Dim question = PageRows.Question("q.settings-defaults", Localization.T("Настройки"),
            Localization.T("Восстановить дополнительные настройки по умолчанию?"),
            Localization.T("Восстановить по умолчанию"), destructive:=True)
        question.Severity = Tone.Warning
        question.Detail = Localization.T("Получатели, язык, тема, звук, OCR и история сохранятся.")
        Return question
    End Function

    ''' <summary>D1 Tell: the settings could not be written and the change was taken back; the backup path must
    ''' be read whole.</summary>
    Friend Shared Function WriteFailedQuestion(text As String) As QuestionDialog
        Return New QuestionDialog("q.settings-write-failed", Localization.T("Настройки"), text) With {
            .Severity = Tone.Warning,
            .Answers = New DialogAnswer() {New DialogAnswer("close", Localization.T("Закрыть"), AnswerRole.Cancel)}}
    End Function

    Friend Shared Function ResetNothingQuestion() As QuestionDialog
        Return New QuestionDialog("q.profile-reset-nothing", Localization.T("Сброс настроек"),
            Localization.T("Настройки уже имеют значения по умолчанию - сбрасывать нечего.")) With {
            .Answers = New DialogAnswer() {New DialogAnswer("close", Localization.T("Закрыть"), AnswerRole.Cancel)}}
    End Function

    Friend Shared Function ResetFailedQuestion(reason As String) As QuestionDialog
        Return New QuestionDialog("q.profile-reset-failed", Localization.T("Ошибка"),
            Localization.TF("Не удалось запросить сброс настроек: {0}", reason)) With {
            .Severity = Tone.Danger,
            .Answers = New DialogAnswer() {New DialogAnswer("close", Localization.T("Закрыть"), AnswerRole.Cancel)}}
    End Function

    Private Shared Function CurrentHostState() As SettingsHostState
        Return New SettingsHostState With {
            .UiLanguage = Localization.CurrentCode,
            .UiTheme = ThemeModes.ToSetting(ThemeService.Mode),
            .SlideshowIntervalSec = SettingsHostState.FromIntervalMs(Slideshow_Base_Interval_Ms)
        }
    End Function

    Private Shared Function ApplyHostState(ctx As ViewerPageContext, incomingHost As SettingsHostState) As Boolean
        If incomingHost Is Nothing Then Return True
        Dim normalized As SettingsHostState = incomingHost.Clone()
        normalized.Normalize()
        If Not String.Equals(Localization.CurrentCode, normalized.UiLanguage, StringComparison.Ordinal) Then
            ctx.Host.SetUiLanguage(normalized.UiLanguage)
        End If
        Dim targetMode As ThemeMode = ThemeModes.Parse(normalized.UiTheme)
        If ThemeService.Mode <> targetMode Then
            ThemeService.SetMode(targetMode)
        End If
        If SettingsHostState.FromIntervalMs(Slideshow_Base_Interval_Ms) <> normalized.SlideshowIntervalSec Then
            Slideshow_Base_Interval_Ms = normalized.SlideshowIntervalSec * 1000
            ctx.Host.SaveSettingsNow()
        End If
        Return True
    End Function

    Private Shared Function ExportCommand(ctx As ViewerPageContext) As KitCommand
        Return New KitCommand("settings_export", Localization.T("Экспорт дополнительных настроек"),
            Async Function(c)
                Dim path As String = ctx.Host.PickSettingsExportPath(c.Session.OwnerHandle)
                If String.IsNullOrEmpty(path) Then Return
                Dim text As String = SettingsTransfer.ExportText(ctx.Preferences.Invoke(), _exportPersonal, CurrentHostState())
                Dim result As CommandResult = Await Task.Run(Function() SettingsTransfer.WriteExport(path, text))
                c.Session.Notify(result.Text, PageRows.ToneOf(result.Tone))
            End Function) With {
            .Glyph = "action.export",
            .Confirm = Function(c) If(_exportPersonal, ExportPersonalQuestion(), Nothing)}   ' asked only when row 1 is ticked
    End Function

    Private Shared Function ImportCommand(ctx As ViewerPageContext) As KitCommand
        Return New KitCommand("settings_import", Localization.T("Импорт дополнительных настроек"),
            Async Function(c)
                Dim path As String = ctx.Host.PickSettingsImportPath(c.Session.OwnerHandle)
                If String.IsNullOrEmpty(path) Then Return
                Dim live As ModernViewerPreferences = ctx.Preferences.Invoke()
                Dim liveHost As SettingsHostState = CurrentHostState()
                Dim plan As SettingsTransferPlan = Await Task.Run(Function() SettingsTransfer.ReadImport(path, live, liveHost))
                If plan.Failed IsNot Nothing Then c.Session.Notify(plan.Failed.Text, Tone.Danger) : Return
                If plan.NothingToChange Then
                    c.Session.Notify(plan.Summary)
                    Return
                End If
                Dim question As QuestionDialog = PageRows.ToQuestion(AskSpecs.SettingsImport(plan.Summary))
                question.Details = Function() plan.DetailLines
                Dim answer As DialogOutcome = Await c.Session.ShowAsync(question)
                If Not answer.IsAffirmative Then Return
                Dim destructive As Boolean = (answer.Role = AnswerRole.Destructive)
                Dim incoming = If(destructive, plan.Replace, plan.Merge)   ' «Заменить» is the destructive answer
                Dim incomingHost = If(destructive, plan.ReplaceHost, plan.MergeHost)
                Await Finish(ctx, c, SettingsTransfer.ApplyWithBackup(live, incoming,
                                                                   Function(p) ctx.Host.ReplacePreferences(p),
                                                                   liveHost, incomingHost,
                                                                   Function(h) ApplyHostState(ctx, h)))
            End Function) With {.Glyph = "action.import"}
    End Function

    Private Shared Function DefaultsCommand(ctx As ViewerPageContext) As KitCommand
        Return New KitCommand("settings_defaults", Localization.T("Восстановить по умолчанию"),
            Async Function(c)
                Dim live As ModernViewerPreferences = ctx.Preferences.Invoke()
                Dim defaults As ModernViewerPreferences = SettingsTransfer.Defaults(live)
                Await Finish(ctx, c, SettingsTransfer.ApplyWithBackup(live, defaults,
                                                                   Function(p) ctx.Host.ReplacePreferences(p)))
            End Function) With {
            .Glyph = "action.revert", .Rank = CommandRank.Destructive, .StartsGroup = True,
            .Confirm = Function(c) DefaultsQuestion()}
    End Function

    ''' <summary>The result texts of import and defaults (structure 2.5): status line, or a D1 Tell when a path must be read whole.</summary>
    Private Shared Async Function Finish(ctx As ViewerPageContext, c As CommandContext, outcome As SettingsTransferOutcome) As Task
        If outcome.WriteFailedPath IsNot Nothing Then
            Await c.Session.ShowAsync(WriteFailedQuestion(outcome.Result.Text))
        Else
            c.Session.Notify(outcome.Result.Text, PageRows.ToneOf(outcome.Result.Tone))
        End If
        Await c.Session.RefreshAsync()                       ' every row re-reads; replaces RequestSettingsWindowRestart + Close
    End Function

    Private Shared Async Function RunProfileReset(ctx As ViewerPageContext, c As CommandContext) As Task
        Dim store As New VbSettingsProfileStore()
        If Not ProfileResetRunner.HasAnyResetSettings(store) Then
            Await c.Session.ShowAsync(ResetNothingQuestion())
            Return
        End If
        Dim answer As DialogOutcome = Await c.Session.ShowAsync(PageRows.ToQuestion(AskSpecs.ProfileResetConfirm()))
        If answer.Role <> AnswerRole.Destructive Then Return  ' «Сбросить и закрыть» is answer 0, destructive
        Dim failure As String = Nothing
        Try
            ProfileResetRunner.RecordResetRequest(store)
            ctx.Host.RequestResetClose()
            c.Session.CloseWindow()
        Catch ex As Exception
            failure = FailureText.Describe(ex)                ' Await is not allowed inside Catch
        End Try
        If failure IsNot Nothing Then Await c.Session.ShowAsync(ResetFailedQuestion(failure))
    End Function
End Class
#End If
