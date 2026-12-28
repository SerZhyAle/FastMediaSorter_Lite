#If Not NETFRAMEWORK Then
Option Strict On
Imports System.Globalization
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports Sza.UiKit.Model

''' <summary>Page `images` of the window `settings` (structure/v-settings-a.md section 4, slice 20-C3). Every row AtOnce.
''' Rows of the preferences object go through <see cref="PageRows"/>; the rows that are flags of Common_Module (or public
''' fields of Main_Form) are written directly and followed by <c>ctx.Host.SaveSettingsNow()</c> (inferred from structure 4.2,
''' which names no other persistence).</summary>
Friend NotInheritable Class ImagesPage
    Private Sub New()
    End Sub

    ''' <summary>The cached answer of "is FFmpeg installed" (structure 4.2, row 5): HasFfmpegRuntime reads the disk, so it
    ''' runs in the page's Refresh off the UI thread and never inside an Availability lambda. Starts True: the download
    ''' command is drawn only after the first Refresh found the runtime missing.</summary>
    Private Shared _ffmpegInstalled As Boolean = True
    Private Shared _ffmpegBusy As Boolean

    ''' <summary>The disk probe; a test replaces it (the fact that reads it runs in the process-state collection).</summary>
    Friend Shared FfmpegProbe As Func(Of Boolean) = Function() OptionalRuntimeManager.HasFfmpegRuntime()

    ''' <summary>The consent-and-download flow of OptionalRuntimeManager; a test replaces it.</summary>
    Friend Shared FfmpegInstall As Func(Of IntPtr, Task(Of Boolean)) =
        Function(owner) OptionalRuntimeManager.EnsureFfmpegRuntimeInteractiveAsync(New OwnerHandle(owner))

    Private NotInheritable Class OwnerHandle
        Implements IWin32Window

        Private ReadOnly _handle As IntPtr

        Friend Sub New(handle As IntPtr)
            _handle = handle
        End Sub

        Public ReadOnly Property Handle As IntPtr Implements IWin32Window.Handle
            Get
                Return _handle
            End Get
        End Property
    End Class

    Friend Shared Function Node(ctx As ViewerPageContext) As PageNode
        Return New PageNode("images", Localization.T("Изображения"), "view.screen") With {
            .IdentityInk = "settingsNavViewing",
            .Purpose = Localization.T("Как показывается изображение, что рисуется вокруг него и как идёт слайд-шоу."),
            .HelpId = "settings.images",
            .Content = Function() Build(ctx)}
    End Function

    Private Shared Function Build(ctx As ViewerPageContext) As SettingsPage
        Return New SettingsPage With {
            .Groups = New SettingGroup() {BasicGroup(ctx), InfoGroup(ctx), BackgroundGroup(ctx), SlideshowGroup(ctx)},
            .Refresh = Function(ct) Task.Run(Sub() _ffmpegInstalled = FfmpegProbe.Invoke())}
    End Function

    ' ---- row helpers ----------------------------------------------------------------------------------------------

    ''' <summary>A flag of Common_Module: write it, run the repaint step if any, then save at once.</summary>
    Private Shared Function Flag(ctx As ViewerPageContext, id As String, caption As String, description As String,
                                 key As String, defaultValue As Boolean,
                                 read As Func(Of Boolean), write As Action(Of Boolean),
                                 Optional after As Action = Nothing) As BoolSetting
        Return New BoolSetting(id, caption) With {
            .Description = description, .Key = key,
            .Read = read, .DefaultValue = Function() defaultValue,
            .Write = Sub(v)
                         write(v)
                         If after IsNot Nothing Then after()
                         ctx.Host.SaveSettingsNow()
                     End Sub}
    End Function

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

    ' ---- 4.2 basic «Показ» ---------------------------------------------------------------------------------------

    Private Shared Function BasicGroup(ctx As ViewerPageContext) As SettingGroup
        Dim scale = Defaulted(PageRows.Choice(ctx, "new_image_scale", Localization.T("Масштаб нового изображения"),
            Localization.T("Начальный масштаб при открытии следующего изображения."),
            Function() PageRows.Items("fit", Localization.T("Вписать"), "actual", Localization.T("100 %"), "perFolder", Localization.T("Запоминать для папки")),
            Function(p) ScaleModeOf(p.NewImageScaleMode), Sub(p, v) p.NewImageScaleMode = v), "NewImageScaleMode", "fit")

        Dim exif = Flag(ctx, "exif_rotate", Localization.T("Автоповорот по EXIF"),
            Localization.T("Учитывает ориентацию, записанную камерой или телефоном."), "ExifAutoRotate", True,
            Function() Is_Exif_AutoRotate, Sub(v) Is_Exif_AutoRotate = v)       ' acts when the next picture is loaded

        Dim wheel = Flag(ctx, "wheel_zooms", Localization.T("Масштабирование колёсиком"),
            Localization.T("Колесо меняет масштаб; при отключении оно листает файлы."), "WheelZooms", False,
            Function() Zoom_Wheel_Zooms, Sub(v) Zoom_Wheel_Zooms = v)

        Dim hq = Flag(ctx, "hq_scaling", Localization.T("Качественное масштабирование"),
            Localization.T("Делает уменьшенные изображения резче, используя качественную интерполяцию."), "HighQualityScaling", True,
            Function() Is_HighQuality_Scaling, Sub(v) Is_HighQuality_Scaling = v, Sub() ctx.Host.RepaintMedia())

        Dim animated = Defaulted(PageRows.Bool(ctx, "animated_via_video", Localization.T("Анимированная графика через видео"),
            Localization.T("Длинная анимированная картинка проигрывается как видео - без масштаба, панорамы, OCR и редактора; короткие анимации показываются как раньше."),
            Function(p) p.AnimatedViaVideo,
            Sub(p, v)
                p.AnimatedViaVideo = v
                If Not v Then ctx.Host.PurgeAnimationVideoStore()
            End Sub), "AnimatedViaVideo", True)

        Return New SettingGroup("basic", Localization.T("Показ")) With {
            .InitiallyOpen = True,
            .Rows = New SettingBase() {scale, exif, wheel, hq, animated, FfmpegRow()}}
    End Function

    ''' <summary>Stored "fit" / "actual" / "perFolder"; anything else reads as "fit" (ReadChoice of the old window).</summary>
    Private Shared Function ScaleModeOf(stored As String) As String
        Return If(stored = "actual" OrElse stored = "perFolder", stored, "fit")
    End Function

    ''' <summary>FALLBACK FORM of structure 4.2 row 5 (the kit has no SettingBase.StateText, gap K6): the row
    ''' animated_via_video_ffmpeg stays as an InfoSetting right under row 5 and carries the command ffmpeg_download. The group has
    ''' 6 rows and the page 19.</summary>
    Private Shared Function FfmpegRow() As InfoSetting
        Dim download As New KitCommand("ffmpeg_download", Localization.T("Загрузить.."),
            Async Function(c)
                _ffmpegBusy = True
                Try
                    Await FfmpegInstall.Invoke(c.Session.OwnerHandle)
                Catch ex As Exception
                    AppFileLogger.LogException("Settings: downloading FFmpeg", ex)
                End Try
                _ffmpegBusy = False
                _ffmpegInstalled = Await Task.Run(FfmpegProbe)
                Await c.Session.RefreshAsync()
            End Function) With {
            .Glyph = "action.download",
            .Availability = Function() If(_ffmpegInstalled, Availability.Absent, Availability.Ready),
            .CanRun = Function(c) Not _ffmpegBusy}
        Return New InfoSetting("animated_via_video_ffmpeg", "FFmpeg") With {                  ' a program name: not translated (as ModernLayout.vb:1455)
            .Value = Function() If(_ffmpegInstalled, Localization.T("FFmpeg: установлен"), Localization.T("FFmpeg: не установлен")),
            .Tone = Function() If(_ffmpegInstalled, Tone.Neutral, Tone.Warning),
            .Command = download}
    End Function

    ' ---- 4.3 info «Сведения о файле» ----------------------------------------------------------------------------

    Private Shared Function InfoGroup(ctx As ViewerPageContext) As SettingGroup
        Dim overlay = Flag(ctx, "show_info_overlay", Localization.T("Информация поверх изображения"),
            Localization.T("Показывает имя файла и позицию в списке прямо на изображении."), "ShowInfoOverlay", False,
            Function() Is_Show_Info_Overlay, Sub(v) Is_Show_Info_Overlay = v, Sub() ctx.Host.RepaintMedia())

        Dim pictureSize = InfoFlagRow(ctx, "show_picture_size", Localization.T("Размеры изображения"),
            Localization.T("Показывает ширину и высоту текущего изображения."), "ShowPictureSizes")
        Dim fileSize = InfoFlagRow(ctx, "show_file_size", Localization.T("Размер файла"),
            Localization.T("Добавляет размер текущего файла в информационную строку."), "ShowFileSizes")
        Dim fileDate = InfoFlagRow(ctx, "show_file_date", Localization.T("Дата изменения файла"),
            Localization.T("Добавляет дату и время последнего изменения файла."), "ShowFileDates")

        Return New SettingGroup("info", Localization.T("Сведения о файле")) With {
            .InitiallyOpen = True,
            .Flow = GroupFlow.Auto,                                    ' four short switches: two columns on a wide page (R20-7)
            .Description = Localization.T("Имя и позиция файла могут рисоваться поверх изображения; размеры, размер и дата добавляются в информационную строку с именем файла."),
            .Rows = New SettingBase() {overlay, pictureSize, fileSize, fileDate}}
    End Function

    ''' <summary>One of the three public fields of Main_Form, reached through the host (the label is rebuilt when the next file is read).</summary>
    Private Shared Function InfoFlagRow(ctx As ViewerPageContext, id As String, caption As String, description As String,
                                        key As String) As BoolSetting
        Return Flag(ctx, id, caption, description, key, True,
                    Function() ctx.Host.InfoFlag(id), Sub(v) ctx.Host.SetInfoFlag(id, v))
    End Function

    ' ---- 4.4 background «Фон изображения» (collapsed) -----------------------------------------------------------

    Private Shared Function BackgroundGroup(ctx As ViewerPageContext) As SettingGroup
        ' Kind: ChoiceSetting with the six ids "0".."5" of structure 4.4 (the brief names a CustomValueSetting of Color; the
        ' stored value is an index of six calculation modes, not a colour - see the report).
        Dim colour = Defaulted(New ChoiceSetting("background_color", Localization.T("Цвет фона")) With {
            .Description = Localization.T("Выберите, как вычислять цвет свободной области вокруг фотографии."),
            .Choices = Function() PageRows.Items("0", Localization.T("По углу"), "1", Localization.T("Чёрный"), "2", Localization.T("Белый"), "3", Localization.T("По краю"), "4", Localization.T("По верху"), "5", Localization.T("По низу")),
            .Read = Function() ColourId(Form_Color_Scheme),
            .Write = Sub(id)
                         Form_Color_Scheme = Integer.Parse(id, CultureInfo.InvariantCulture)   ' no repaint call: applies when the frame is next drawn
                         ctx.Host.SaveSettingsNow()
                     End Sub}, "color_scheme", "1")

        Dim refresh As Action = Sub() ctx.Host.RefreshPerspective()

        Dim perspective = Flag(ctx, "perspective", Localization.T("Перспективный фон"),
            Localization.T("Продолжает края фотографии на свободную область экрана."), "isPerspective", True,
            Function() Is_Pespective, Sub(v) Is_Pespective = v, refresh)

        Dim dynamic = Flag(ctx, "dynamic_perspective", Localization.T("Динамический ореол"),
            Localization.T("Плавно смешивает продолжение изображения с выбранным фоном."), "DynamicPerspective", False,
            Function() Is_Dynamic_Perspective, Sub(v) Is_Dynamic_Perspective = v, refresh)
        dynamic.EnabledWhen = Function() Is_Pespective
        dynamic.DisabledReason = Function() Localization.T("Сначала включите перспективный фон.")

        Dim animated = Flag(ctx, "animated_perspective", Localization.T("Анимация ореола"),
            Localization.T("Проявляет ореол короткой анимацией при открытии следующего файла."), "AnimatedPerspective", True,
            Function() Is_Animated_Perspective, Sub(v) Is_Animated_Perspective = v, refresh)
        animated.EnabledWhen = Function() Is_Pespective AndAlso Is_Dynamic_Perspective
        animated.DisabledReason = Function() If(Not Is_Pespective,
            Localization.T("Сначала включите перспективный фон."), Localization.T("Сначала включите динамический ореол."))

        Dim speed = Defaulted(New ChoiceSetting("halo_speed", Localization.T("Скорость анимации ореола")) With {
            .Description = Localization.T("Медленная: 350 ms; Средняя: 175 ms; Быстрая: 88 ms."),
            .Choices = Function() PageRows.Items("slow", Localization.T("Медленная"), "medium", Localization.T("Средняя"), "fast", Localization.T("Быстрая")),
            .Read = Function() HaloSpeedToSetting(Halo_Animation_Speed),
            .Write = Sub(id)
                         Halo_Animation_Speed = HaloSpeedFromSetting(id)
                         refresh()
                         ctx.Host.SaveSettingsNow()
                     End Sub}, "AnimatedPerspectiveSpeed", "medium")
        speed.EnabledWhen = Function() Is_Pespective AndAlso Is_Dynamic_Perspective AndAlso Is_Animated_Perspective
        speed.DisabledReason = Function() If(Not Is_Pespective, Localization.T("Сначала включите перспективный фон."),
            If(Not Is_Dynamic_Perspective, Localization.T("Сначала включите динамический ореол."),
               Localization.T("Сначала включите анимацию ореола.")))

        ' No Summary: the words of the first two rows are the kit's own collapsed-header text (structure 4.4, inferred).
        Return New SettingGroup("background", Localization.T("Фон изображения")) With {
            .InitiallyOpen = False,
            .Rows = New SettingBase() {colour, perspective, dynamic, animated, speed}}
    End Function

    ''' <summary>Utils.ColorSchemeFromSetting: 0..5, anything else becomes 1.</summary>
    Private Shared Function ColourId(scheme As Integer) As String
        Return If(scheme >= 0 AndAlso scheme <= 5, scheme, 1).ToString(CultureInfo.InvariantCulture)
    End Function

    ' ---- 4.5 slideshow «Поведение слайд-шоу» ---------------------------------------------------------------------

    Private Shared Function SlideshowGroup(ctx As ViewerPageContext) As SettingGroup
        Dim interval As New DecimalSetting("slideshow_interval", Localization.T("Интервал слайд-шоу")) With {
            .Description = Localization.T("Базовая пауза между изображениями, в секундах."),
            .Keywords = New String() {Localization.T("Интервал слайдшоу")},     ' the old spelling stays searchable
            .Key = "SlideshowIntervalMs",
            .Minimum = 1D, .Maximum = 120D, .Increment = 0.1D, .Decimals = 1, .Unit = Localization.T("с"),
            .DefaultValue = Function() 10D,
            .Read = Function() Slideshow_Base_Interval_Ms / 1000D,
            .Write = Sub(v)
                         Slideshow_Base_Interval_Ms = CInt(v * 1000D)       ' an older 1.234 s stays 1234 ms until the person edits it
                         ctx.Host.SaveSettingsNow()
                     End Sub}

        Dim order = Defaulted(PageRows.Choice(ctx, "slideshow_random_order", Localization.T("Порядок показа"),
            Localization.T("Файлы идут по порядку папки или в случайном порядке без повторов до конца цикла."),
            Function() PageRows.Items("natural", Localization.T("Обычный порядок"), "shuffleCycle", Localization.T("Без повторов до конца цикла")),
            Function(p) If(p.SlideshowRandomOrder = "random", "shuffleCycle", p.SlideshowRandomOrder),   ' the editor shows two orders
            Sub(p, v) p.SlideshowRandomOrder = v), "SlideshowRandomOrder", "natural")

        Dim stopManual = Defaulted(PageRows.Bool(ctx, "stop_slideshow_manual", Localization.T("Останавливать при ручной навигации"),
            Localization.T("Ручной переход останавливает таймер слайд-шоу."),
            Function(p) p.StopSlideshowOnManualNavigation, Sub(p, v) p.StopSlideshowOnManualNavigation = v),
            "StopSlideshowOnManualNavigation", False)

        Dim ui = Defaulted(PageRows.Choice(ctx, "slideshow_ui", Localization.T("Интерфейс во время слайд-шоу"),
            Localization.T("Управление и статус можно временно скрывать для просмотра."),
            Function() PageRows.Items("none", Localization.T("Не скрывать"), "toolbar", Localization.T("Скрывать панель инструментов"),
                                      "toolbarAndStatus", Localization.T("Скрывать панель и статус")),
            Function(p) p.SlideshowUiMode, Sub(p, v) p.SlideshowUiMode = v), "SlideshowUiMode", "none")

        Return New SettingGroup("slideshow", Localization.T("Поведение слайд-шоу")) With {
            .InitiallyOpen = True,
            .Rows = New SettingBase() {interval, order, stopManual, ui}}
    End Function
End Class
#End If
