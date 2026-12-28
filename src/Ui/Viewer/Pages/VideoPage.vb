#If Not NETFRAMEWORK Then
Option Strict On
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>Page `video` of the window `settings` (structure/v-settings-a.md section 5, slice 20-D1). Every row AtOnce, every
''' row a property of the preferences object, so each goes through <see cref="PageRows"/> (write, then <c>ctx.Applied</c>, the
''' step the old <c>ApplyExpandedPreferences</c> was). <c>video_hide_cursor</c> arrives from `general/interface` (R20-19).
''' The two sound rows are on the page `audio` (<see cref="AudioPage"/>).</summary>
Friend NotInheritable Class VideoPage
    Private Sub New()
    End Sub

    Friend Shared Function Node(ctx As ViewerPageContext) As PageNode
        Return New PageNode("video", Localization.T("Видео"), "content.video") With {
            .IdentityInk = "settingsNavVideo",
            .Purpose = Localization.T("Как запускается и заканчивается видео, какие дорожки выбираются и чем его можно перематывать."),
            .HelpId = "settings.video",
            .Content = Function() Build(ctx)}
    End Function

    Private Shared Function Build(ctx As ViewerPageContext) As SettingsPage
        Return New SettingsPage With {.Groups = New SettingGroup() {BasicGroup(ctx), ControlsGroup(ctx)}}
    End Function

    ' ---- row helpers ----------------------------------------------------------------------------------------------

    Private Shared Function Defaulted(row As BoolSetting, key As String, value As Boolean) As BoolSetting
        row.Key = key
        row.DefaultValue = Function() value
        Return row
    End Function

    Private Shared Function Defaulted(row As ChoiceSetting, key As String, value As String) As ChoiceSetting
        row.Key = key
        row.DefaultValue = Function() value
        Return row
    End Function

    Private Shared Function Keyed(row As NumberSetting, key As String) As NumberSetting
        row.Key = key
        Return row
    End Function

    ''' <summary>A kind-of-file switch: the preference is written and applied, then the viewer reloads the folder through its single
    ''' reload path (structure 5.2 row 1; the old AddNavigationKindCheck did the same two steps).</summary>
    Friend Shared Function NavigationKindRow(ctx As ViewerPageContext, id As String, caption As String, key As String,
                                             read As Func(Of ModernViewerPreferences, Boolean),
                                             write As Action(Of ModernViewerPreferences, Boolean)) As BoolSetting
        Dim row = Defaulted(PageRows.Bool(ctx, id, caption,
            Localization.T("Выключенные типы не показываются в текущей папке и не входят в счётчик."), read, write), key, True)
        Dim stored As Action(Of Boolean) = row.Write
        row.Write = Sub(v)
                        stored(v)
                        ctx.Host.ApplyMediaKindNavigation()
                    End Sub
        Return row
    End Function

    ' ---- 5.2 basic «Воспроизведение» -------------------------------------------------------------------------------

    Private Shared Function BasicGroup(ctx As ViewerPageContext) As SettingGroup
        Dim navigation = NavigationKindRow(ctx, "include_video_navigation", Localization.T("Учитывать видео при пролистывании файлов"),
            "IncludeVideoInNavigation", Function(p) p.IncludeVideoInNavigation, Sub(p, v) p.IncludeVideoInNavigation = v)

        Dim autoplay = Defaulted(PageRows.Bool(ctx, "video_autoplay", Localization.T("Запускать видео автоматически"),
            Localization.T("Если выключено, видео открывается на паузе."),
            Function(p) p.VideoAutoplay, Sub(p, v) p.VideoAutoplay = v), "VideoAutoplay", True)

        Dim preloadDriver = Defaulted(PageRows.Bool(ctx, "video_preload_driver", Localization.T("Ускорять загрузку медиаконтента за счёт видеокарты"),
            Localization.T("Если программа запускается сразу с видео, видеокарта готовится к нему заранее, и первый кадр появляется раньше. Действует со следующего запуска."),
            Function(p) p.PreloadVideoDriver, Sub(p, v) p.PreloadVideoDriver = v), "PreloadVideoDriver", True)

        Dim endAction = Defaulted(PageRows.Choice(ctx, "video_end_action", Localization.T("После окончания видео"),
            Localization.T("Что делать, когда воспроизведение достигло конца."),
            Function() PageRows.Items("stay", Localization.T("Проиграть и стоп"), "nextFile", Localization.T("Автопереход к следующему"), "repeat", Localization.T("По кругу")),
            Function(p) p.VideoEndAction, Sub(p, v) p.VideoEndAction = v), "VideoEndAction", "stay")

        Dim remember = Defaulted(PageRows.Bool(ctx, "video_remember_position", Localization.T("Запоминать позицию просмотра"),
            Localization.T("Изменившийся файл всегда начинается с начала."),
            Function(p) p.RememberVideoPosition, Sub(p, v) p.RememberVideoPosition = v), "RememberVideoPosition", True)

        Dim hideCursor = Keyed(PageRows.Number(ctx, "video_hide_cursor", Localization.T("Скрывать указатель мыши через"),
            Localization.T("Скрывает указатель после стольких секунд неподвижности во время слайд-шоу и полноэкранного просмотра. 0 - не скрывать."),
            0, 30, 3, Localization.T("с"), Function(p) p.HideCursorAfterSec, Sub(p, v) p.HideCursorAfterSec = v), "HideCursorAfterSec")

        Dim audioLanguage = Defaulted(PageRows.Choice(ctx, "preferred_audio_language", Localization.T("Предпочтительный язык звука"),
            Localization.T("Если такой дорожки нет, выбор остаётся за плеером."),
            Function() TrackLanguageChoices(subtitles:=False),
            Function(p) p.PreferredAudioLanguage, Sub(p, v) p.PreferredAudioLanguage = v), "PreferredAudioLanguage", "")

        Dim subtitleLanguage = Defaulted(PageRows.Choice(ctx, "preferred_subtitle_language", Localization.T("Предпочтительный язык субтитров"),
            Localization.T("Если субтитров на этом языке нет, плеер покажет свои по умолчанию."),
            Function() TrackLanguageChoices(subtitles:=True),
            Function(p) p.PreferredSubtitleLanguage, Sub(p, v) p.PreferredSubtitleLanguage = v), "PreferredSubtitleLanguage", "")

        Dim chooseFrames As New KitCommand("video_frames_choose", Localization.T("Выбрать папку.."),
            Function(c)
                Dim start As String = FramesFolderInForce(ctx)
                Dim chosen As String = ctx.Host.PickVideoFramesFolder(c.Session.OwnerHandle, start)
                If chosen Is Nothing Then Return Task.CompletedTask
                PageRows.Store(ctx, Sub(p) p.VideoFramesFolder = NormalizeFramesFolder(chosen))
                Return c.Session.RefreshAsync()
            End Function) With {.Glyph = "action.choose-folder"}

        Dim defaultFrames As New KitCommand("video_frames_default", Localization.T("Папка по умолчанию"),
            Function(c)
                PageRows.Store(ctx, Sub(p) p.VideoFramesFolder = String.Empty)
                Return c.Session.RefreshAsync()
            End Function) With {
            .Glyph = "action.reset",
            .CanRun = Function(c) Not String.IsNullOrEmpty(ctx.Preferences.Invoke().VideoFramesFolder)}

        Dim framesFolder As New ActionSetting("video_frames_folder", Localization.T("Папка для сохранённых кадров")) With {
            .Description = Localization.T("Папка, куда сохраняются кадры из видео. Кнопка «Папка по умолчанию» возвращает стандартный путь."),
            .Key = "VideoFramesFolder",
            .Commands = New KitCommand() {chooseFrames, defaultFrames}}

        Dim framesFolderValue As New InfoSetting("video_frames_folder_value", String.Empty) With {
            .IsData = True,
            .Value = Function() Localization.TF("Кадр из видео сохраняется сюда: {0}", Localization.LtrValue(FramesFolderInForce(ctx)))}

        Return New SettingGroup("basic", Localization.T("Воспроизведение")) With {
            .InitiallyOpen = True,
            .Rows = New SettingBase() {navigation, autoplay, preloadDriver, endAction, remember, hideCursor, audioLanguage, subtitleLanguage, framesFolder, framesFolderValue}}
    End Function

    Friend Shared Function FramesFolderInForce(ctx As ViewerPageContext) As String
        Dim chosen As String = ctx.Preferences.Invoke().VideoFramesFolder
        Return If(String.IsNullOrWhiteSpace(chosen), VideoFrameCapture.DefaultFolder(), chosen)
    End Function

    Friend Shared Function NormalizeFramesFolder(path As String) As String
        If String.IsNullOrWhiteSpace(path) Then Return String.Empty
        Dim trimmed As String = path.Trim()
        If VideoFrameCapture.SameFolder(trimmed, VideoFrameCapture.DefaultFolder()) Then Return String.Empty
        Return trimmed
    End Function

    ''' <summary>The choice list of Table_Form.TrackLanguageChoices (structure 5.2 rows 6-7): "do not choose" first, for subtitles
    ''' also "always off", then every target language, the one equal to the system language captioned as such. The catalogue is a
    ''' static list in memory, so the lambda may read it (KIT 2.9 rule 3).</summary>
    Friend Shared Function TrackLanguageChoices(subtitles As Boolean) As ChoiceItem()
        Dim list As New List(Of (Id As String, Text As String)) From {("", Localization.T("Не выбирать"))}
        If subtitles Then list.Add(("::off::", Localization.T("Всегда выключены")))
        Dim systemCode As String = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName
        For Each language As LanguageEntry In OcrLanguageCatalog.TargetLanguages()
            Dim caption As String = language.DisplayName()
            If String.Equals(language.Code, systemCode, StringComparison.OrdinalIgnoreCase) Then
                caption = Localization.TF("{0} - язык системы", caption)
            End If
            list.Add((language.Code, caption))
        Next
        Return PageRows.ItemsOf(list)
    End Function

    ' ---- 5.3 controls «Управление воспроизведением» (collapsed) -----------------------------------------------------

    Private Shared Function ControlsGroup(ctx As ViewerPageContext) As SettingGroup
        Dim click = Defaulted(PageRows.Choice(ctx, "video_click_action", Localization.T("Одиночный клик по видео"),
            Localization.T("Действие левой кнопки мыши на поверхности видео."),
            Function() PageRows.Items("pauseResume", Localization.T("Пауза / продолжить"), "nextFile", Localization.T("Следующий файл")),
            Function(p) p.VideoSingleClickAction, Sub(p, v) p.VideoSingleClickAction = v), "VideoSingleClickAction", "pauseResume")

        Dim delay = Keyed(PageRows.Number(ctx, "video_controls_delay", Localization.T("Задержка скрытия панели управления видео"),
            Localization.T("Через сколько секунд бездействия скрывать панель управления видео."),
            1, 15, 3, Localization.T("с"), Function(p) p.VideoControlsHideDelaySec, Sub(p, v) p.VideoControlsHideDelaySec = v), "VideoControlsHideDelaySec")

        Dim paused = Defaulted(PageRows.Bool(ctx, "video_controls_paused", Localization.T("Показывать панель при паузе"),
            Localization.T("Не скрывает управление, пока видео поставлено на паузу."),
            Function(p) p.ShowVideoControlsWhenPaused, Sub(p, v) p.ShowVideoControlsWhenPaused = v), "ShowVideoControlsWhenPaused", True)

        Dim shortSeek = Keyed(PageRows.Number(ctx, "video_seek_short", Localization.T("Короткий шаг перемотки"),
            Localization.T("Прыжок назад или вперёд по Shift+стрелкам, от 1 до 600 секунд."),
            1, 600, 3, Localization.T("с"), Function(p) p.SeekShortSec, Sub(p, v) p.SeekShortSec = v), "SeekShortSec")

        Dim mediumSeek = Keyed(PageRows.Number(ctx, "video_seek_medium", Localization.T("Средний шаг перемотки"),
            Localization.T("Прыжок назад или вперёд по Alt+стрелкам."),
            1, 600, 10, Localization.T("с"), Function(p) p.SeekMediumSec, Sub(p, v) p.SeekMediumSec = v), "SeekMediumSec")

        Dim longSeek = Keyed(PageRows.Number(ctx, "video_seek_long", Localization.T("Длинный шаг перемотки"),
            Localization.T("Прыжок назад или вперёд по Ctrl+стрелкам."),
            1, 600, 60, Localization.T("с"), Function(p) p.SeekLongSec, Sub(p, v) p.SeekLongSec = v), "SeekLongSec")

        ' No Summary: the words of the first two rows are the kit's own collapsed-header text (as images/background, 4.4).
        Return New SettingGroup("controls", Localization.T("Управление воспроизведением")) With {
            .InitiallyOpen = False,
            .Rows = New SettingBase() {click, delay, paused, shortSeek, mediumSeek, longSeek}}
    End Function
End Class
#End If
