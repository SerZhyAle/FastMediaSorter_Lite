#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports Sza.UiKit.Model

''' <summary>Opened values of the welcome wizard so Commit writes only what the user changed (22-J1).</summary>
Friend Structure WelcomeSnapshot
    Friend ReadOnly Language As String
    Friend ReadOnly UiTheme As ThemeMode
    Friend ReadOnly Scheme As Integer
    Friend ReadOnly WheelZooms As Boolean
    Friend ReadOnly KeyOne As String
    Friend ReadOnly DeleteBin As Boolean

    Friend Sub New(language As String, uiTheme As ThemeMode, scheme As Integer, wheelZooms As Boolean, keyOne As String, deleteBin As Boolean)
        Me.Language = If(language, String.Empty)
        Me.UiTheme = uiTheme
        Me.Scheme = scheme
        Me.WheelZooms = wheelZooms
        Me.KeyOne = If(keyOne, String.Empty)
        Me.DeleteBin = deleteBin
    End Sub

    Friend Shared Function FromHost(host As IWelcomeHost) As WelcomeSnapshot
        Return New WelcomeSnapshot(host.CurrentLanguage, host.UiTheme, host.ColorScheme, host.WheelZooms, host.KeyOneFolder, host.DeleteToRecycleBin)
    End Function
End Structure

''' <summary>Extracted logic of the welcome wizard (22-J1): where-paths, finish recap and diff-based commit.</summary>
Friend NotInheritable Class WelcomeApply

    Private Sub New()
    End Sub

    Friend Shared Function WherePath(rowId As String) As String
        Dim keys As String() = WelcomeRules.WherePathKeys(rowId)
        If keys.Length = 0 Then Return String.Empty
        Dim parts(keys.Length) As String
        parts(0) = Localization.T("Настройки")
        For i As Integer = 0 To keys.Length - 1
            parts(i + 1) = Localization.T(keys(i))
        Next
        Return String.Join(If(Localization.IsRightToLeft(), " ← ", " → "), parts)
    End Function

    Friend Shared Function DestinationsPath() As String
        Return String.Join(If(Localization.IsRightToLeft(), " ← ", " → "), Localization.T("Настройки"), Localization.T("Получатели"))
    End Function

    Friend Shared Function AppearanceHow(wheelZooms As Boolean) As String
        If wheelZooms Then
            Return Localization.T("Колесо меняет масштаб у курсора, файлы листают стрелки.")
        End If
        Return Localization.T("Колесо переходит к следующему или предыдущему файлу, а Ctrl с колесом меняет масштаб.")
    End Function

    Friend Shared Function UiThemeName(mode As ThemeMode) As String
        Select Case mode
            Case ThemeMode.Light : Return Localization.T("Светлая")
            Case ThemeMode.Dark : Return Localization.T("Тёмная")
            Case Else : Return Localization.T("Как в системе")
        End Select
    End Function

    Friend Shared Function DraftUiTheme(draft As DraftValues, fallback As ThemeMode) As ThemeMode
        If draft Is Nothing OrElse Not draft.IsChanged("ui-theme") Then Return fallback
        Dim raw As String = draft.Get(Of String)("ui-theme")
        If String.IsNullOrEmpty(raw) Then Return fallback
        Return ThemeModes.Parse(raw)
    End Function

    Friend Shared Function SchemeName(index As Integer) As String
        Select Case index
            Case 0 : Return Localization.T("По углу")
            Case 1 : Return Localization.T("Чёрный")
            Case 2 : Return Localization.T("Белый")
            Case 3 : Return Localization.T("По краю")
            Case 4 : Return Localization.T("По верху")
            Case 5 : Return Localization.T("По низу")
            Case Else : Return Localization.T("Чёрный")
        End Select
    End Function

    Friend Shared Function DraftScheme(draft As DraftValues, fallback As Integer) As Integer
        Dim raw As String = If(draft?.Get(Of String)("color-scheme"), Nothing)
        Dim parsed As Integer
        If Not String.IsNullOrEmpty(raw) AndAlso Integer.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, parsed) AndAlso
           parsed >= 0 AndAlso parsed < Utils.Color_Scheme_Count Then
            Return parsed
        End If
        If fallback < 0 OrElse fallback >= Utils.Color_Scheme_Count Then Return WelcomeRules.DefaultColorScheme
        Return fallback
    End Function

    Friend Shared Function DraftBool(draft As DraftValues, key As String, fallback As Boolean) As Boolean
        If draft Is Nothing OrElse Not draft.IsChanged(key) Then Return fallback
        Return draft.Get(Of Boolean)(key)
    End Function

    Friend Shared Function DraftString(draft As DraftValues, key As String, fallback As String) As String
        If draft Is Nothing OrElse Not draft.IsChanged(key) Then Return If(fallback, String.Empty)
        Return If(draft.Get(Of String)(key), String.Empty)
    End Function

    Friend Shared Function FinishSummary(host As IWelcomeHost, draft As DraftValues, opened As WelcomeSnapshot) As String
        Dim lang As String = DraftString(draft, "language", opened.Language)
        Dim langIndex As Integer = Math.Max(0, Localization.IndexOf(lang))
        Dim uiTheme As ThemeMode = DraftUiTheme(draft, opened.UiTheme)
        Dim scheme As Integer = DraftScheme(draft, opened.Scheme)
        Dim wheelZooms As Boolean = DraftBool(draft, "wheel-zooms", opened.WheelZooms)
        Dim keyOne As String = DraftString(draft, "key-one", opened.KeyOne)
        Dim deleteBin As Boolean = DraftBool(draft, "delete-bin", opened.DeleteBin)
        Dim wheelDesc As String = If(wheelZooms,
                                     Localization.T("Колесо меняет масштаб у курсора, файлы листают стрелки."),
                                     Localization.T("Колесо переходит к следующему или предыдущему файлу, а Ctrl с колесом меняет масштаб."))
        Dim deleteDesc As String = If(deleteBin,
                                      Localization.T("Файлы после Del уходят в Корзину."),
                                      Localization.T("Файлы после Del удаляются окончательно."))
        Return String.Join(Environment.NewLine, {
            Localization.TF("{0}: {1} - {2}", Localization.T("Язык интерфейса"),
                            Localization.Names(langIndex), WherePath("interface_language")),
            Localization.TF("{0}: {1} - {2}", Localization.T("Тема оформления"),
                            UiThemeName(uiTheme), WherePath("ui_theme")),
            Localization.TF("{0}: {1} - {2}", Localization.T("Внешний вид"), SchemeName(scheme),
                            WherePath("background_color")),
            Localization.TF("{0}: {1} - {2}", Localization.T("Масштабирование колёсиком"),
                            wheelDesc, WherePath("wheel_zooms")),
            Localization.TF("{0}: {1} - {2}", Localization.TF("Папка для клавиши {0}", 1),
                            If(String.IsNullOrEmpty(keyOne), Localization.T("Не выбрана"), Localization.LtrValue(keyOne)),
                            DestinationsPath()),
            Localization.TF("{0}: {1} - {2}", Localization.T("Удалять в Корзину"),
                            deleteDesc, WherePath("delete_to_recycle_bin"))})
    End Function

    Friend Shared Sub Commit(host As IWelcomeHost, draft As DraftValues, opened As WelcomeSnapshot)
        If host Is Nothing Then Return
        Dim lang As String = DraftString(draft, "language", opened.Language)
        If Not String.IsNullOrEmpty(lang) AndAlso Not String.Equals(lang, host.CurrentLanguage, StringComparison.Ordinal) Then
            host.SetUiLanguage(lang)
            host.SaveSettingsNow()
        End If

        Dim uiTheme As ThemeMode = DraftUiTheme(draft, opened.UiTheme)
        If uiTheme <> opened.UiTheme Then
            host.ApplyUiTheme(uiTheme)
        End If

        Dim scheme As Integer = DraftScheme(draft, opened.Scheme)
        Dim wheelZooms As Boolean = DraftBool(draft, "wheel-zooms", opened.WheelZooms)
        If scheme <> opened.Scheme OrElse wheelZooms <> opened.WheelZooms Then
            host.ApplyAppearance(scheme, wheelZooms)
        End If

        Dim keyOne As String = DraftString(draft, "key-one", opened.KeyOne)
        If Not String.Equals(keyOne, opened.KeyOne, StringComparison.Ordinal) Then
            host.ApplyKeyOne(keyOne)
        End If

        Dim deleteBin As Boolean = DraftBool(draft, "delete-bin", opened.DeleteBin)
        If deleteBin <> opened.DeleteBin Then
            host.ApplyDeleteToRecycleBin(deleteBin)
        End If

        If DraftBool(draft, "register-images", False) Then
            host.RegisterImages()
        End If
    End Sub

    Friend Shared Function ServerName(server As WelcomeServer) As String
        Return If(server = WelcomeServer.ExchangeServer, ProductNames.ExchangeServer, Localization.T("Сервер папок для Android"))
    End Function

    Friend Shared Function ServerWhat(server As WelcomeServer) As String
        If server = WelcomeServer.ExchangeServer Then
            Return Localization.T("Собственный сервер обмена этого ПК. Управляется в Share Manager.")
        End If
        Return Localization.T("Раздаёт папки этого ПК на телефон. Управляется в Share Manager.")
    End Function

    Friend Shared Function ServerStatusText(pill As ServerPill) As String
        If pill = ServerPill.Green Then Return Localization.T("Работает")
        Return Localization.T("Не запущен - менеджер включит его по вашему выбору")
    End Function

End Class

''' <summary>welcome (structure/v-dialogs.md 7.1, Q-D10, 22-J1): D7 step wizard over WelcomeRules and WelcomeApply.</summary>
Friend NotInheritable Class WelcomeDialogs

    Private Sub New()
    End Sub

    Friend Shared Function Wizard(host As IWelcomeHost, isPackaged As Boolean) As WizardDialog
        Dim opened As WelcomeSnapshot = WelcomeSnapshot.FromHost(host)
        Dim draft As New DraftValues()
        Dim appliedLanguage As String = opened.Language
        AddHandler draft.Changed,
            Sub(s, e)
                If draft.IsChanged("language") Then
                    Dim picked As String = draft.Get(Of String)("language")
                    If Not String.IsNullOrEmpty(picked) AndAlso Not String.Equals(picked, appliedLanguage, StringComparison.Ordinal) Then
                        appliedLanguage = picked
                        host.SetUiLanguage(picked)
                        host.SaveSettingsNow()
                    End If
                End If
            End Sub

        Dim steps As New List(Of WizardStep)()
        For Each stepKind As WelcomeStep In WelcomeRules.StepsFor(isPackaged)
            steps.Add(StepOf(host, stepKind, draft, opened))
        Next

        Dim finish As Func(Of DraftValues, CancellationToken, Task(Of DraftResult)) =
            Function(values As DraftValues, token As CancellationToken)
                WelcomeApply.Commit(host, values, opened)
                Return Task.FromResult(DraftResult.Applied)
            End Function

        Return New WizardDialog("welcome", Localization.T("Добро пожаловать"), steps.ToArray(), finish) With {
            .Width = DialogWidth.Wide,
            .Draft = draft,
            .FinishCaption = Localization.T("Готово"),
            .HelpSurface = "welcome"}
    End Function

    Friend Shared Sub Show(owner As IWin32Window, host As IWelcomeHost, isPackaged As Boolean,
                           Optional cancelToken As CancellationToken = Nothing)
        Try
            If cancelToken.CanBeCanceled Then
                Dim timedOut As Boolean = False
                Dim unused As DialogOutcome = KitDialogHost.ShowWithTimeout(owner, Wizard(host, isPackaged), 0, timedOut, cancelToken)
            Else
                Dim unused As DialogOutcome = KitDialogHost.Show(owner, Wizard(host, isPackaged))
            End If
        Finally
            If WelcomeRules.ShouldRecordExit(cancelToken.IsCancellationRequested) Then host.RecordExit()
        End Try
    End Sub

    Private Shared Function InfoParts(stepId As String, what As Func(Of String), why As Func(Of String),
                                      how As Func(Of String), where As Func(Of String)) As SettingGroup
        Dim guideId As String = stepId & "-guide"
        Return New SettingGroup(guideId, String.Empty) With {
            .Collapsible = False,
            .Rows = New SettingBase() {
                New InfoSetting(guideId & "-what", Localization.T("Что это")) With {.Value = what},
                New InfoSetting(guideId & "-why", Localization.T("Зачем")) With {.Value = why},
                New InfoSetting(guideId & "-how", Localization.T("Как будет работать")) With {.Value = how},
                New InfoSetting(guideId & "-where", Localization.T("Где это менять")) With {.Value = where}}}
    End Function

    Private Shared Function StepOf(host As IWelcomeHost, kind As WelcomeStep,
                                   draft As DraftValues, opened As WelcomeSnapshot) As WizardStep
        Select Case kind
            Case WelcomeStep.Language
                Dim guide = InfoParts("language",
                    Function() Localization.T("Язык, на котором говорят окна, подсказки и сообщения программы."),
                    Function() Localization.T("Программа выбрала язык по настройкам Windows. Если вам нужен другой, выберите его здесь."),
                    Function() Localization.T("Все окна, подсказки и вопросы сразу станут на этом языке. Сменить его можно в любой момент в окне настроек."),
                    Function() Localization.TF("Позже меняется здесь: {0}.", WelcomeApply.WherePath("interface_language")))
                Dim langChoice As New ChoiceSetting("language", Localization.T("Язык интерфейса")) With {
                    .Style = ChoiceStyle.DropDown,
                    .Read = Function() opened.Language,
                    .Choices = Function()
                                   Dim items(Localization.Codes.Length - 1) As ChoiceItem
                                   For i As Integer = 0 To Localization.Codes.Length - 1
                                       items(i) = New ChoiceItem(Localization.Codes(i), Localization.Names(i))
                                   Next
                                   Return items
                               End Function}
                Dim choiceGroup As New SettingGroup("choice", String.Empty) With {
                    .Collapsible = False,
                    .Rows = New SettingBase() {langChoice}}
                Return New WizardStep("language", Localization.T("Язык интерфейса"), New SettingGroup() {guide, choiceGroup}) With {
                    .Skippable = False}

            Case WelcomeStep.Appearance
                Dim guide = InfoParts("appearance",
                    Function() Localization.T("Фон вокруг картинки и то, что делает колесо мыши."),
                    Function() Localization.T("Фон должен спокойно обрамлять снимок, а колесо не должно случайно менять масштаб, когда вы листаете."),
                    Function() WelcomeApply.AppearanceHow(WelcomeApply.DraftBool(draft, "wheel-zooms", opened.WheelZooms)),
                    Function() Localization.TF("Тема - {0}; фон - {1}; колесо - {2}.",
                                               WelcomeApply.WherePath("ui_theme"),
                                               WelcomeApply.WherePath("background_color"),
                                               WelcomeApply.WherePath("wheel_zooms")))
                Dim themeChoice As New ChoiceSetting("ui-theme", Localization.T("Тема оформления")) With {
                    .Style = ChoiceStyle.DropDown,
                    .Read = Function() ThemeModes.ToSetting(opened.UiTheme),
                    .DefaultValue = Function() ThemeModes.ToSetting(WelcomeRules.DefaultUiTheme),
                    .Choices = Function() {
                        New ChoiceItem("system", Localization.T("Как в системе")),
                        New ChoiceItem("light", Localization.T("Светлая")),
                        New ChoiceItem("dark", Localization.T("Тёмная"))}}
                Dim schemeChoice As New ChoiceSetting("color-scheme", Localization.T("Цвет фона")) With {
                    .Style = ChoiceStyle.DropDown,
                    .Read = Function()
                                Dim s As Integer = opened.Scheme
                                If s < 0 OrElse s >= Utils.Color_Scheme_Count Then s = WelcomeRules.DefaultColorScheme
                                Return s.ToString(CultureInfo.InvariantCulture)
                            End Function,
                    .Choices = Function() {
                        New ChoiceItem("0", Localization.T("По углу")),
                        New ChoiceItem("1", Localization.T("Чёрный")),
                        New ChoiceItem("2", Localization.T("Белый")),
                        New ChoiceItem("3", Localization.T("По краю")),
                        New ChoiceItem("4", Localization.T("По верху")),
                        New ChoiceItem("5", Localization.T("По низу"))}}
                Dim wheelBool As New BoolSetting("wheel-zooms", Localization.T("Колесо мыши меняет масштаб, а не файлы")) With {
                    .Read = Function() opened.WheelZooms,
                    .DefaultValue = Function() WelcomeRules.DefaultWheelZooms}
                Dim controlsGroup As New SettingGroup("controls", String.Empty) With {
                    .Collapsible = False,
                    .Rows = New SettingBase() {themeChoice, schemeChoice, wheelBool}}
                Return New WizardStep("appearance", Localization.T("Внешний вид"), New SettingGroup() {guide, controlsGroup}) With {
                    .Skippable = False}

            Case WelcomeStep.Sorting
                Dim guide = InfoParts("sorting",
                    Function() Localization.T("Цифры 0-9 переносят открытый файл в папку, закреплённую за этой клавишей."),
                    Function() Localization.T("Сортировка одним нажатием - основной приём медиа- и файлового менеджера. Папки назначаются заранее, поэтому нажатие не требует раздумий."),
                    Function() Localization.T("Цифра переносит файл. Shift с цифрой верхнего ряда копирует его в ту же папку вместо переноса."),
                    Function() Localization.TF("Папки назначаются здесь: {0}; переход после копирования - {1}.",
                                               WelcomeApply.DestinationsPath(), WelcomeApply.WherePath("advance_after_copy")))
                Dim keyOnePath As New PathSetting("key-one", Localization.TF("Папка для клавиши {0}", 1)) With {
                    .PathKind = PathKind.Folder,
                    .MustExist = False,
                    .Read = Function() opened.KeyOne}
                Dim moreNote As New InfoSetting("more-keys", String.Empty) With {
                    .Value = Function() Localization.TF("Остальные девять папок задаются здесь: {0}.", WelcomeApply.DestinationsPath())}
                Dim sortingGroup As New SettingGroup("sorting", String.Empty) With {
                    .Collapsible = False,
                    .Rows = New SettingBase() {keyOnePath, moreNote}}
                Return New WizardStep("sorting", Localization.T("Как устроена сортировка"), New SettingGroup() {guide, sortingGroup}) With {
                    .Skippable = False,
                    .Leave = Function(values As DraftValues, token As CancellationToken)
                                 Dim folder As String = WelcomeApply.DraftString(values, "key-one", opened.KeyOne)
                                 If Not WelcomeRules.KeyOneMayBind(folder, Directory.Exists(folder)) Then
                                     Return Task.FromResult(DraftResult.Refused(Localization.T("Папка больше не доступна. Выберите другую."), "key-one"))
                                 End If
                                 Return Task.FromResult(DraftResult.Applied)
                             End Function}

            Case WelcomeStep.Delete
                Dim guide = InfoParts("delete",
                    Function() Localization.T("Del отправляет файл в Корзину, откуда его можно восстановить. Shift+Del удаляет окончательно."),
                    Function() Localization.T("Ошибка при сортировке не должна стоить файла. Корзина - страховка, которая есть почти всегда."),
                    Function() Localization.T("Если на диске нет Корзины (сетевой диск, флешка), программа скажет об этом до удаления."),
                    Function() Localization.TF("Позже меняется здесь: {0} и {1}.",
                                               WelcomeApply.WherePath("delete_to_recycle_bin"), WelcomeApply.WherePath("confirm_delete")))
                Dim deleteBool As New BoolSetting("delete-bin", Localization.T("Удалять в Корзину")) With {
                    .Read = Function() opened.DeleteBin,
                    .DefaultValue = Function() True}
                Dim deleteGroup As New SettingGroup("delete", String.Empty) With {
                    .Collapsible = False,
                    .Rows = New SettingBase() {deleteBool}}
                Return New WizardStep("delete", Localization.T("Безопасное удаление"), New SettingGroup() {guide, deleteGroup}) With {
                    .Skippable = False}

            Case WelcomeStep.Associations
                Dim guide = InfoParts("associations",
                    Function() Localization.T("Двойной щелчок по картинке в Проводнике откроет её в этой программе."),
                    Function() Localization.T("Файловые связи меняют то, что делает Проводник, поэтому без вашего согласия ничего не меняется."),
                    Function() Localization.T("Если включить, связи записываются только для вашей учётной записи и не требуют прав администратора. Изменить это можно в настройках."),
                    Function() Localization.TF("Позже меняется здесь: {0} и {1}.",
                                               WelcomeApply.WherePath("image_associations"), WelcomeApply.WherePath("video_associations")))
                Dim assocBool As New BoolSetting("register-images", Localization.T("Открывать картинки в этой программе")) With {
                    .Read = Function() False,
                    .DefaultValue = Function() False}
                Dim assocGroup As New SettingGroup("associations", String.Empty) With {
                    .Collapsible = False,
                    .Rows = New SettingBase() {assocBool}}
                Return New WizardStep("associations", Localization.T("Открывать картинки здесь"), New SettingGroup() {guide, assocGroup}) With {
                    .Skippable = False}

            Case Else
                Dim guide = InfoParts("finish",
                    Function() Localization.T("Выбранное сохранено. Всё остальное осталось по умолчанию."),
                    Function() Localization.T("Эти шаги - всё, что нужно понять новичку. Остальные параметры собраны в окне настроек, где работает поиск."),
                    Function() Localization.T("Откройте папку, чтобы начать. Окно настроек и F1 вернут эту справку в любой момент."),
                    Function() Localization.TF("Вернуть эти шаги: {0} или клавиша F1.", WelcomeApply.WherePath("welcome_replay")))
                Dim summaryRow As New InfoSetting("summary", String.Empty) With {
                    .Value = Function() WelcomeApply.FinishSummary(host, draft, opened)}
                Dim groups As New List(Of SettingGroup) From {
                    guide,
                    New SettingGroup("summary", String.Empty) With {.Collapsible = False, .Rows = New SettingBase() {summaryRow}}}

                Dim serverBlock As IReadOnlyList(Of WelcomeServerRow) = host.ServerBlock()
                If serverBlock IsNot Nothing AndAlso serverBlock.Count > 0 Then
                    Dim serverSettings As New List(Of SettingBase)(serverBlock.Count)
                    For Each row As WelcomeServerRow In serverBlock
                        Dim captured As WelcomeServerRow = row
                        Dim rowId As String = If(captured.Server = WelcomeServer.ExchangeServer, "server-exchange", "server-share")
                        serverSettings.Add(New StateSetting(rowId, WelcomeApply.ServerName(captured.Server)) With {
                            .Description = WelcomeApply.ServerWhat(captured.Server),
                            .State = Function() If(captured.Pill = ServerPill.Green,
                                                   Availability.Ready,
                                                   Availability.Off(WelcomeApply.ServerStatusText(captured.Pill), Nothing)),
                            .Tone = Function() If(captured.Pill = ServerPill.Green, Tone.Ok, Tone.Warning),
                            .Text = Function() WelcomeApply.ServerStatusText(captured.Pill),
                            .FollowAction = Sub(session) host.OpenServerManager(captured.Act)})
                    Next
                    groups.Add(New SettingGroup("servers", Localization.T("Серверы на этом ПК")) With {
                        .Collapsible = False,
                        .Rows = serverSettings.ToArray()})
                End If

                Return New WizardStep("finish", Localization.T("Всё готово"), groups.ToArray()) With {
                    .Skippable = False}
        End Select
    End Function

End Class
#End If
