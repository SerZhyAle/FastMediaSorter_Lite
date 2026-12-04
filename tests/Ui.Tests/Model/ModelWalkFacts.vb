Option Strict On

Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Xunit

<Trait("Kind", "UiKit")>
Public NotInheritable Class ModelWalkFacts

    Private NotInheritable Class SetParts
        Implements IInstalledParts

        Private ReadOnly _parts As HashSet(Of String)

        Public Sub New(ParamArray parts As String())
            _parts = New HashSet(Of String)(parts, StringComparer.Ordinal)
        End Sub

        Public ReadOnly Property SetId As String Implements IInstalledParts.SetId
            Get
                Return "test"
            End Get
        End Property

        Public Function Has(partId As String) As Boolean Implements IInstalledParts.Has
            Return _parts.Contains(partId)
        End Function
    End Class

    <Fact>
    Public Sub Resolve_returns_absent_without_calling_lambda_when_part_missing()
        Dim called As Boolean = False
        Dim row As New BoolSetting("r1", "Row") With {
            .Part = "sharing",
            .Availability = Function()
                                called = True
                                Return Availability.Ready
                            End Function
        }
        Dim state As Availability = ModelWalk.StateOf(row, New SetParts("viewer"))
        Assert.Equal(PartState.Absent, state.State)
        Assert.False(called)

        Dim nullLambdaRow As New BoolSetting("r2", "Row 2") With {
            .Availability = Function() Nothing
        }
        Assert.Equal(PartState.Ready, ModelWalk.StateOf(nullLambdaRow, New SetParts("viewer")).State)
    End Sub

    <Fact>
    Public Sub Entries_drops_absent_and_groups_honours_order()
        Dim p1 As New PageNode("p1", "Page 1", "app.info")
        Dim p2 As New PageNode("p2", "Page 2", "app.info") With {.Part = "sharing"}
        Dim p3 As New PageNode("p3", "Page 3", "app.info")
        Dim tree As New NavTree With {
            .Sections = New NavSection() {
                New NavSection("s1", "Sec") With {.Entries = New NavEntry() {p1, p2, p3}}
            }
        }

        Dim visible = ModelWalk.Entries(tree, New SetParts("viewer"))
        Assert.Equal(New String() {"p1", "p3"}, visible.Select(Function(e) e.Id).ToArray())

        Dim g1 As New SettingGroup("g1", "One")
        Dim g2 As New SettingGroup("g2", "Two")
        Dim g3 As New SettingGroup("g3", "Three")
        Dim sp As New SettingsPage With {
            .Groups = New SettingGroup() {g1, g2, g3},
            .GroupOrder = Function() New String() {"g3", "missing", "g1"}
        }
        Dim ordered = ModelWalk.Groups(sp)
        Assert.Equal(New String() {"g3", "g1", "g2"}, ordered.Select(Function(g) g.Id).ToArray())
    End Sub

    <Fact>
    Public Sub Search_entries_and_inventory_follow_declared_rows_and_states()
        Dim autoplay As Boolean = True
        Dim endAction As String = "stay"
        Dim delaySec As Integer = 3
        Dim opacity As Integer = 86

        Dim playback As New SettingGroup("video_playback", "Воспроизведение") With {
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
                },
                New BoolSetting("absent_row", "Absent") With {.Part = "sharing"},
                New BoolSetting("hidden_row", "Hidden") With {.VisibleWhen = Function() False}
            },
            .DynamicRows = Function() New SettingBase() {New BoolSetting("dyn_row", "Dynamic")}
        }

        Dim panel As New SettingGroup("video_panel", "Панель и звук") With {
            .Availability = Function() Availability.Off("Turned off", Nothing),
            .Rows = New SettingBase() {
                New SliderSetting("chrome_opacity", "Непрозрачность панели (%)") With {
                    .Key = "ChromeOpacityPercent",
                    .Minimum = 30,
                    .Maximum = 100,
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

        Dim page As New PageNode("video", "Видео", "media.video") With {
            .Purpose = "Настройки видео.",
            .Content = Function() New SettingsPage With {.Groups = New SettingGroup() {playback, panel}}
        }

        Dim entries = ModelWalk.SearchEntries(page, New SetParts("viewer"))
        Assert.Equal(1 + 2 + 6, entries.Count)

        Dim choiceEntry = entries.Single(Function(e) e.RowId = "video_end_action")
        Assert.Contains("Проиграть и стоп", choiceEntry.Options)
        Assert.Contains("По кругу", choiceEntry.Options)
        Assert.DoesNotContain(entries, Function(e) e.RowId = "absent_row")
        Assert.DoesNotContain(entries, Function(e) e.RowId = "hidden_row")
        Assert.DoesNotContain(entries, Function(e) e.RowId = "dyn_row")

        Assert.Contains(ModelWalk.Rows(playback), Function(r) r.Id = "dyn_row")
        Assert.DoesNotContain(ModelWalk.DeclaredRows(playback), Function(r) r.Id = "dyn_row")

        Dim offRow = entries.Single(Function(e) e.RowId = "chrome_opacity")
        Assert.Equal("Turned off", offRow.Reason)

        Dim emptyGroup As New SettingGroup("empty", "Empty")
        Assert.Empty(ModelWalk.Rows(emptyGroup))
        Assert.Empty(ModelWalk.DeclaredRows(emptyGroup))

        Dim win As New WindowSpec("settings", Function() "Settings", Function() NavTree.Single(page))
        Dim lines = ModelInventory.Lines(win)
        Assert.Equal(8, lines.Count)
        Dim autoLine = lines.Single(Function(l) l.RowId = "video_autoplay")
        Assert.Equal("Bool", autoLine.Kind)
        Assert.Equal("VideoAutoplay", autoLine.Key)
        Assert.Equal("True", autoLine.DefaultText)
        Assert.Equal("Choice", lines.Single(Function(l) l.RowId = "video_end_action").Kind)

        Dim jsonl As String = Global.fmsl.KitInventory.Export(New KitCatalog("viewer", New WindowSpec() {win}, Array.Empty(Of DialogScene)()))
        Assert.Contains("""row"":""video_autoplay""", jsonl)
        Assert.Contains("""key"":""VideoAutoplay""", jsonl)

        Assert.False(PartStateRules.RowsEnabled(PartState.Off))
        Assert.False(PartStateRules.RowsEnabled(PartState.Restricted))
        Assert.True(PartStateRules.RowsEnabled(PartState.Ready))
        Assert.True(PartStateRules.RowsEnabled(PartState.Broken))
    End Sub

End Class
