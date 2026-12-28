#If Not NETFRAMEWORK Then
Option Strict On
Imports System.Globalization
Imports Sza.UiKit.Model

''' <summary>Page `audio` of the window `settings` (structure/v-settings-a.md section 6, slice 20-D1). Every row AtOnce. The two
''' sound rows (<c>video_volume</c>, <c>video_mute</c>) read and write through the host's four sound members and never a
''' preference: the live fields of Main_Form are the truth, and <c>SetVideoAudioState</c> marks the settings dirty, so the registry
''' write is the viewer's own timer (structure 6.2 rows 3-4).</summary>
Friend NotInheritable Class AudioPage
    Private Sub New()
    End Sub

    Friend Shared Function Node(ctx As ViewerPageContext) As PageNode
        Return New PageNode("audio", Localization.T("Аудио"), "content.audio") With {
            .IdentityInk = "settingsNavAudio",
            .Purpose = Localization.T("Переход между звуковыми файлами, громкость по умолчанию, панель плеера и таймер сна."),
            .HelpId = "settings.audio",
            .Content = Function() Build(ctx)}
    End Function

    Private Shared Function Build(ctx As ViewerPageContext) As SettingsPage
        Return New SettingsPage With {.Groups = New SettingGroup() {BasicGroup(ctx), DisplayGroup(ctx)}}
    End Function

    Private Shared Function Defaulted(row As BoolSetting, key As String, value As Boolean) As BoolSetting
        row.Key = key
        row.DefaultValue = Function() value
        Return row
    End Function

    ' ---- 6.2 basic «Воспроизведение» ------------------------------------------------------------------------------

    Private Shared Function BasicGroup(ctx As ViewerPageContext) As SettingGroup
        Dim navigation = VideoPage.NavigationKindRow(ctx, "include_audio_navigation", Localization.T("Учитывать аудио при пролистывании файлов"),
            "IncludeAudioInNavigation", Function(p) p.IncludeAudioInNavigation, Sub(p, v) p.IncludeAudioInNavigation = v)

        Dim endAction As ChoiceSetting = PageRows.Choice(ctx, "audio_end_action", Localization.T("После окончания аудио"),
            Localization.T("Что делать, когда аудиодорожка достигла конца."),
            Function() PageRows.Items("next", Localization.T("Автопереход к следующему"), "stay", Localization.T("Проиграть и стоп"), "repeat", Localization.T("По кругу")),
            Function(p) p.AudioEndAction, Sub(p, v) p.AudioEndAction = v)
        endAction.Key = "AudioEndAction"
        endAction.DefaultValue = Function() "next"

        ' The description carries the sentence of the removed row shared_audio_settings for this row and the next (D-aud-1).
        ' Live commits track clicks and UIA RangeValuePattern updates as well as thumb drags; SetVideoAudioState only marks settings dirty.
        Dim volume As New SliderSetting("video_volume", Localization.T("Громкость по умолчанию")) With {
            .Description = Localization.T("Общий звук: аудио и видео. Начальная громкость воспроизведения, от 0 до 100 %."),
            .Key = "VideoVolume",
            .Minimum = 0, .Maximum = 100, .TickEvery = 10, .Live = True,
            .ValueText = Function(v) String.Format(CultureInfo.CurrentCulture, "{0} %", v),
            .DefaultValue = Function() 100,
            .Read = Function() ctx.Host.VideoVolumePercent(),
            .Write = Sub(v) ctx.Host.SetVideoAudio(v, ctx.Host.VideoMuted())}

        Dim mute As New BoolSetting("video_mute", Localization.T("Запускать без звука")) With {
            .Key = "VideoMuted",
            .DefaultValue = Function() False,
            .Read = Function() ctx.Host.VideoMuted(),
            .Write = Sub(v) ctx.Host.SetVideoAudio(ctx.Host.VideoVolumePercent(), v)}

        Return New SettingGroup("basic", Localization.T("Воспроизведение")) With {
            .InitiallyOpen = True,
            .Rows = New SettingBase() {navigation, endAction, volume, mute}}
    End Function

    ' ---- 6.3 display «Информация и управление» --------------------------------------------------------------------

    Private Shared Function DisplayGroup(ctx As ViewerPageContext) As SettingGroup
        Dim visible = Defaulted(PageRows.Bool(ctx, "audio_controls_visible", Localization.T("Всегда показывать панель аудио"),
            Localization.T("Оставляет транспортную панель видимой во время аудио."),
            Function(p) p.AudioControlsAlwaysVisible, Sub(p, v) p.AudioControlsAlwaysVisible = v), "AudioControlsAlwaysVisible", True)

        Dim visualiser = Defaulted(PageRows.Bool(ctx, "audio_visualiser", Localization.T("Визуализатор без обложки"),
            Localization.T("Показывает фирменные волны и частицы, если в аудио нет встроенной обложки."),
            Function(p) p.AudioVisualiser, Sub(p, v) p.AudioVisualiser = v), "AudioVisualiser", True)

        Dim sleepTimer As NumberSetting = PageRows.Number(ctx, "audio_sleep_timer", Localization.T("Таймер сна"),
            Localization.T("Через сколько минут остановить воспроизведение. 0 отключает таймер."),
            0, 180, 0, Localization.T("мин"), Function(p) p.SleepTimerMinutes, Sub(p, v) p.SleepTimerMinutes = v)
        sleepTimer.Key = "SleepTimerMinutes"

        Return New SettingGroup("display", Localization.T("Информация и управление")) With {
            .InitiallyOpen = True,
            .Rows = New SettingBase() {visible, visualiser, sleepTimer}}
    End Function
End Class
#End If
