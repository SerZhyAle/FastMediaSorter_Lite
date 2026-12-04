Option Strict On

Imports System.Reflection
Imports Sza.UiKit.Model
Imports Xunit

<Trait("Kind", "UiKit")>
Public NotInheritable Class ValueSettingFacts

    <Fact>
    Public Sub Value_settings_and_groups_have_expected_defaults()
        Dim grp As New SettingGroup("g1", "Group")
        Assert.True(grp.Collapsible)
        Assert.Equal(GroupFlow.Auto, grp.Flow)

        Dim b As New BoolSetting("b", "Bool")
        Assert.Equal(ApplyMode.AtOnce, b.Apply)

        Dim c As New ChoiceSetting("c", "Choice")
        Assert.Equal(ChoiceStyle.DropDown, c.Style)

        Dim t As New TextSetting("t", "Text")
        Assert.Equal(1, t.Lines)

        Dim p As New PathSetting("p", "Path")
        Assert.Equal(PathKind.Folder, p.PathKind)

        Dim n As New NumberSetting("n", "Number")
        Assert.Equal(100, n.Maximum)
        Assert.Equal(1, n.Increment)

        Dim rng As New NumberRangeSetting("rng", "Range")
        Assert.Equal(100, rng.Maximum)
        Assert.Equal(1, rng.Increment)

        Dim d As New DecimalSetting("d", "Decimal")
        Assert.Equal(1, d.Decimals)
        Assert.Equal(100D, d.Maximum)
        Assert.Equal(1D, d.Increment)

        Dim tm As New TimeSetting("tm", "Time")
        Assert.Equal(1, tm.MinuteStep)

        Dim dur As New DurationSetting("dur", "Duration")
        Assert.Equal(DurationParts.HoursMinutes, dur.Parts)
    End Sub

    <Fact>
    Public Sub Worked_video_page_declaration_compiles_with_two_groups_and_six_rows()
        Dim autoplay As Boolean = True
        Dim endAction As String = "stay"
        Dim delaySec As Integer = 3
        Dim opacity As Integer = 86

        Dim playback As New SettingGroup("video_playback", "Воспроизведение") With {
            .InitiallyOpen = True,
            .Rows = New SettingBase() {
                New BoolSetting("video_autoplay", "Запускать видео автоматически") With {
                    .Description = "Если выключено, видео открывается на паузе.",
                    .Key = "VideoAutoplay",
                    .Read = Function() autoplay,
                    .Write = Sub(v) autoplay = v,
                    .DefaultValue = Function() True
                },
                New ChoiceSetting("video_end_action", "После окончания видео") With {
                    .Key = "VideoEndAction",
                    .Choices = Function() New ChoiceItem() {
                        New ChoiceItem("stay", "Проиграть и стоп"),
                        New ChoiceItem("nextFile", "Автопереход к следующему"),
                        New ChoiceItem("repeat", "По кругу")
                    },
                    .Read = Function() endAction,
                    .Write = Sub(v) endAction = v,
                    .DefaultValue = Function() "stay"
                },
                New NumberSetting("video_controls_delay", "Задержка скрытия панели управления видео, с") With {
                    .Key = "VideoControlsHideDelaySec",
                    .Minimum = 1,
                    .Maximum = 15,
                    .Read = Function() delaySec,
                    .Write = Sub(v) delaySec = v,
                    .DefaultValue = Function() 3
                }
            }
        }

        Dim panel As New SettingGroup("video_panel", "Панель и звук") With {
            .InitiallyOpen = True,
            .Summary = Function() $"Непрозрачность {opacity} %",
            .Rows = New SettingBase() {
                New SliderSetting("chrome_opacity", "Непрозрачность панели (%)") With {
                    .Key = "ChromeOpacityPercent",
                    .Minimum = 30,
                    .Maximum = 100,
                    .TickEvery = 10,
                    .ValueText = Function(v) $"{v} %",
                    .Read = Function() opacity,
                    .Write = Sub(v) opacity = v,
                    .DefaultValue = Function() 86
                },
                New LinkSetting("shared_audio_settings", "Общий звук: аудио и видео") With {
                    .Description = "Громкость по умолчанию задаётся на странице звука.",
                    .TargetPage = "audio",
                    .TargetRow = "video_volume"
                },
                New InfoSetting("video_track_keys", "Дорожки") With {
                    .Value = Function() "A - звуковая дорожка, V - субтитры.",
                    .Keywords = New String() {"субтитры", "аудио"}
                }
            }
        }

        Dim page As New SettingsPage With {.Groups = New SettingGroup() {playback, panel}}
        Assert.Equal(2, page.Groups.Length)
        Assert.Equal(3, page.Groups(0).Rows.Length)
        Assert.Equal(3, page.Groups(1).Rows.Length)
    End Sub

    <Fact>
    Public Sub Every_value_setting_is_sealed_and_takes_id_and_caption()
        Dim types As Type() = {
            GetType(BoolSetting),
            GetType(ChoiceSetting),
            GetType(TextSetting),
            GetType(PathSetting),
            GetType(SliderSetting),
            GetType(NumberSetting),
            GetType(NumberRangeSetting),
            GetType(DecimalSetting),
            GetType(OptionalNumberSetting),
            GetType(TimeSetting),
            GetType(DurationSetting)
        }
        For Each t As Type In types
            Assert.True(GetType(SettingBase).IsAssignableFrom(t), t.Name)
            Assert.True(t.IsSealed, t.Name & " must be NotInheritable")
            Dim ctors As ConstructorInfo() = t.GetConstructors(BindingFlags.Public Or BindingFlags.Instance)
            Assert.Single(ctors)
            Dim ps As ParameterInfo() = ctors(0).GetParameters()
            Assert.Equal(2, ps.Length)
            Assert.Equal(GetType(String), ps(0).ParameterType)
            Assert.Equal(GetType(String), ps(1).ParameterType)
        Next
    End Sub

End Class
