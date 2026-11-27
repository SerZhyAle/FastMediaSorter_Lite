Option Strict On

Imports System.Linq
Imports fmsl
Imports Fms.UiKit.Model
Imports Ui.Tests.Fixtures
Imports Xunit

' FMSWIN-0393 20-D1: the pages `video` and `audio` of the window `settings` (structure/v-settings-a.md sections 5 and 6).
<Trait("Kind", "UiKit")>
Public NotInheritable Class VideoAudioPageTests

    Private Shared Function BuildVideo(fixture As ViewerFixture) As SettingsPage
        Return CType(VideoPage.Node(fixture.Context()).Content.Invoke(), SettingsPage)
    End Function

    Private Shared Function BuildAudio(fixture As ViewerFixture) As SettingsPage
        Return CType(AudioPage.Node(fixture.Context()).Content.Invoke(), SettingsPage)
    End Function

    Private Shared Function RowOf(page As SettingsPage, id As String) As SettingBase
        Return page.Groups.SelectMany(Function(g) g.Rows).First(Function(r) r.Id = id)
    End Function

    Private Shared Function IdsOf(page As SettingsPage, groupId As String) As String()
        Return page.Groups.First(Function(g) g.Id = groupId).Rows.Select(Function(r) r.Id).ToArray()
    End Function

    <Fact>
    Public Sub Video_Node_Has_Purpose_Glyph_And_Help()
        Dim node As PageNode = VideoPage.Node(New ViewerFixture().Context())
        Assert.Equal("video", node.Id)
        Assert.Equal("content.video", node.Glyph)
        Assert.Equal("settings.video", node.HelpId)
        Assert.Equal(Localization.T("Как запускается и заканчивается видео, какие дорожки выбираются и чем его можно перематывать."), node.Purpose)
    End Sub

    <Fact>
    Public Sub Video_Has_Basic_Open_And_Controls_Collapsed_With_The_Rows_Of_Structure_5()
        Dim page As SettingsPage = BuildVideo(New ViewerFixture())
        Assert.Equal(New String() {"basic", "controls"}, page.Groups.Select(Function(g) g.Id).ToArray())
        Assert.Equal(New Boolean() {True, False}, page.Groups.Select(Function(g) g.InitiallyOpen).ToArray())
        Assert.Equal(New String() {"include_video_navigation", "video_autoplay", "video_end_action", "video_remember_position",
                                   "video_hide_cursor", "preferred_audio_language", "preferred_subtitle_language"}, IdsOf(page, "basic"))
        Assert.Equal(New String() {"video_click_action", "video_controls_delay", "video_controls_paused",
                                   "video_seek_short", "video_seek_medium", "video_seek_long"}, IdsOf(page, "controls"))
        Assert.All(page.Groups.SelectMany(Function(g) g.Rows), Sub(r) Assert.Equal(ApplyMode.AtOnce, r.Apply))
    End Sub

    <Fact>
    Public Sub Video_Seek_Rows_Are_Seconds_From_1_To_600()
        Dim page As SettingsPage = BuildVideo(New ViewerFixture())
        For Each id As String In {"video_seek_short", "video_seek_medium", "video_seek_long"}
            Dim row As NumberSetting = DirectCast(RowOf(page, id), NumberSetting)
            Assert.Equal(1, row.Minimum)
            Assert.Equal(600, row.Maximum)
        Next
        Assert.Equal(Localization.T("Короткий шаг перемотки"), RowOf(page, "video_seek_short").Caption)
        Assert.Equal(Localization.T("Скрывать указатель мыши через"), RowOf(page, "video_hide_cursor").Caption)
    End Sub

    <Fact>
    Public Sub Video_Navigation_Row_Stores_And_Reloads_The_Folder()
        Dim fixture As New ViewerFixture()
        Dim row As BoolSetting = DirectCast(RowOf(BuildVideo(fixture), "include_video_navigation"), BoolSetting)
        row.Write.Invoke(False)
        Assert.False(fixture.Preferences.IncludeVideoInNavigation)
        Assert.Contains("ApplyMediaKindNavigation", fixture.SettingsHost.Calls)
    End Sub

    <Fact>
    Public Sub Subtitle_Choices_Start_With_Do_Not_Choose_Then_Always_Off()
        Dim ids As String() = VideoPage.TrackLanguageChoices(subtitles:=True).Select(Function(c) c.Id).ToArray()
        Assert.Equal("", ids(0))
        Assert.Equal("::off::", ids(1))
        Assert.DoesNotContain("::off::", VideoPage.TrackLanguageChoices(subtitles:=False).Select(Function(c) c.Id))
    End Sub

    <Fact>
    Public Sub Audio_Node_And_Groups_Follow_Structure_6()
        Dim fixture As New ViewerFixture()
        Dim node As PageNode = AudioPage.Node(fixture.Context())
        Assert.Equal("audio", node.Id)
        Assert.Equal("settings.audio", node.HelpId)
        Assert.Equal(Localization.T("Переход между звуковыми файлами, громкость по умолчанию, панель плеера и таймер сна."), node.Purpose)
        Dim page As SettingsPage = BuildAudio(fixture)
        Assert.Equal(New String() {"basic", "display"}, page.Groups.Select(Function(g) g.Id).ToArray())
        Assert.Equal(New String() {"include_audio_navigation", "audio_end_action", "video_volume", "video_mute"}, IdsOf(page, "basic"))
        Assert.Equal(New String() {"audio_controls_visible", "audio_visualiser", "audio_sleep_timer"}, IdsOf(page, "display"))
        Assert.Equal(Localization.T("Воспроизведение"), page.Groups(0).Caption)
    End Sub

    <Fact>
    Public Sub Volume_And_Mute_Go_Through_The_Host_Never_A_Preference()
        Dim fixture As New ViewerFixture()
        fixture.SettingsHost.VolumePercent = 40
        Dim page As SettingsPage = BuildAudio(fixture)
        Dim volume As SliderSetting = DirectCast(RowOf(page, "video_volume"), SliderSetting)
        Assert.Equal(Localization.T("Громкость по умолчанию"), volume.Caption)
        Assert.Equal(Localization.T("Общий звук: аудио и видео. Начальная громкость воспроизведения, от 0 до 100 %."), volume.Description)
        Assert.Equal(0, volume.Minimum)
        Assert.Equal(100, volume.Maximum)
        Assert.Equal(40, volume.Read.Invoke())
        volume.Write.Invoke(70)
        DirectCast(RowOf(page, "video_mute"), BoolSetting).Write.Invoke(True)
        Assert.Equal(New String() {"SetVideoAudio:70,False", "SetVideoAudio:70,True"}, fixture.SettingsHost.Calls.ToArray())
        Assert.Equal(0, fixture.AppliedCount)
    End Sub

    <Fact>
    Public Sub Sleep_Timer_Is_Minutes_From_0_To_180()
        Dim row As NumberSetting = DirectCast(RowOf(BuildAudio(New ViewerFixture()), "audio_sleep_timer"), NumberSetting)
        Assert.Equal(Localization.T("Таймер сна"), row.Caption)
        Assert.Equal(0, row.Minimum)
        Assert.Equal(180, row.Maximum)
    End Sub
End Class
