Option Strict On

Imports System.Threading.Tasks
Imports System.Windows.Controls
Imports Fms.UiKit.Model

Namespace Fixtures

    Friend NotInheritable Class RowKindsStore
        Public Property VideoAutoplay As Boolean = True
        Public Property CheckDep As Boolean = False
        Public Property ChoiceDrop As String = "nextFile"
        Public Property ChoiceRadio As String = "fast"
        Public Property Slider As Integer = 80
        Public Property CheckPart As Boolean = True
        Public Property Text As String = "Sample"
        Public Property TextLtr As String = "https://example.local:8443"
        Public Property TextLines As String = "Line 1" & Environment.NewLine & "Line 2"
        Public Property Number As Integer = 15
        Public Property DecValue As Decimal = 1.5D
        Public Property NumberOpt As Integer? = 30
        Public Property TimeMinutes As Integer = 9 * 60 + 30
        Public Property DurationHours As Integer? = 28
        Public Property FolderPath As String = "C:\Media"
        Public Property HasSecret As Boolean = True
        Public Property Picked As String = "Preset A"
        Public Property Shortcut As String = "Ctrl+Shift+V"
        Public Property CustomVal As Integer = 42
        Public Property RestrictedVal As Boolean = True
        Public Property Port As Integer = 8080
        Public Property Address As String = "127.0.0.1"
        Public Property DraftFlag As Boolean = True
        Public Property PageState As Availability = Availability.Ready
        Public Property GroupsInitiallyOpen As Boolean = True
        Public Property PendingDraft As Boolean = False
        Public Property InvalidDraft As Boolean = False

        Public Shared Function Preset(state As String) As RowKindsStore
            Dim s As New RowKindsStore()
            Select Case state
                Case "default"
                Case "invalid"
                    s.InvalidDraft = True
                    s.Text = "?"
                    s.FolderPath = "Z:\Missing"
                Case "pending"
                    s.PendingDraft = True
                Case "off"
                    s.PageState = Availability.Off(RowKindsFixture.T("Функция выключена."),
                                                   New KitCommand("turn_on", RowKindsFixture.T("Включить"), Function(c) Task.CompletedTask))
                Case "broken"
                    s.PageState = Availability.Broken(RowKindsFixture.T("Служба не отвечает."),
                                                      New KitCommand("repair", RowKindsFixture.T("Починить"), Function(c) Task.CompletedTask))
                Case "collapsed"
                    s.GroupsInitiallyOpen = False
                Case Else
                    Throw New ArgumentException("Unknown RowKindsStore state: " & If(state, ""), NameOf(state))
            End Select
            Return s
        End Function
    End Class

    Friend NotInheritable Class RowKindsFixture

        Private Shared ReadOnly Strings As New Dictionary(Of String, String())(StringComparer.Ordinal) From {
            {"Флажки и выбор", {"Flags and choices", "خيارات"}},
            {"Запускать видео автоматически", {"Autoplay videos", "تشغيل الفيديو تلقائياً"}},
            {"Если выключено, видео открывается на паузе.", {"When off, videos open paused.", "عند الإيقاف يفتح الفيديو متوقفاً."}},
            {"Зависимый флажок", {"Dependent option", "خيار تابع"}},
            {"Включите автозапуск выше.", {"Enable autoplay above.", "فعّل التشغيل التلقائي أعلاه."}},
            {"После окончания видео", {"After video ends", "بعد انتهاء الفيديو"}},
            {"Проиграть и стоп", {"Play and stop", "تشغيل وإيقاف"}},
            {"Автопереход к следующему", {"Advance to next", "الانتقال للتالي"}},
            {"По кругу", {"Repeat", "تكرار"}},
            {"Пауза на последнем кадре", {"Hold last frame", "التوقف عند الإطار الأخير"}},
            {"Режим скорости", {"Speed mode", "وضع السرعة"}},
            {"Быстро", {"Fast", "سريع"}},
            {"Обычно", {"Normal", "عادي"}},
            {"Точно", {"Accurate", "دقيق"}},
            {"Непрозрачность", {"Opacity", "الشفافية"}},
            {"Только с общим доступом", {"Sharing only", "للمشاركة فقط"}},
            {"Текст и числа", {"Text and numbers", "نص وأرقام"}},
            {"Имя", {"Name", "الاسم"}},
            {"Введите имя..", {"Enter name..", "أدخل الاسم.."}},
            {"Адрес", {"Address", "العنوان"}},
            {"Заметка", {"Note", "ملاحظة"}},
            {"Задержка", {"Delay", "التأخير"}},
            {"Масштаб", {"Scale", "المقياس"}},
            {"Лимит", {"Limit", "الحد"}},
            {"Время запуска", {"Start time", "وقت البدء"}},
            {"Срок хранения", {"Retention", "مدة الحفظ"}},
            {"Пути и ключи", {"Paths and keys", "مسارات ومفاتيح"}},
            {"Папка", {"Folder", "مجلد"}},
            {"Пароль доступа", {"Access password", "كلمة المرور"}},
            {"Профиль", {"Profile", "الملف الشخصي"}},
            {"Клавиша", {"Shortcut", "اختصار"}},
            {"Состояние и действия", {"State and actions", "الحالة والإجراءات"}},
            {"Сводка", {"Summary", "ملخص"}},
            {"Путь к файлу", {"File path", "مسار الملف"}},
            {"Служба работает", {"Service running", "الخدمة تعمل"}},
            {"Ошибка подключения", {"Connection error", "خطأ في الاتصال"}},
            {"Шаг выполнен", {"Step completed", "تمت الخطوة"}},
            {"Дополнительный шаг", {"Optional step", "خطوة اختيارية"}},
            {"Инструменты", {"Tools", "أدوات"}},
            {"Перейти к автозапуску", {"Go to autoplay", "الانتقال للتشغيل التلقائي"}},
            {"Произвольный блок", {"Custom block", "عنصر مخصص"}},
            {"Произвольное значение", {"Custom value", "قيمة مخصصة"}},
            {"Ограниченный параметр", {"Restricted option", "خيار مقيد"}},
            {"Заблокировано политикой.", {"Blocked by policy.", "محظور بواسطة السياسة."}},
            {"Сеть", {"Network", "الشبكة"}},
            {"Порт", {"Port", "المنفذ"}},
            {"Порт должен быть не меньше 1024.", {"Port must be at least 1024.", "يجب ألا يقل المنفذ عن 1024."}},
            {"Недопустимое имя.", {"Invalid name.", "الاسم غير صالح."}},
            {"Папка не найдена.", {"Folder not found.", "المجلد غير موجود."}},
            {"Изменено: {0}", {"Changed: {0}", "التغييرات: {0}"}},
            {"Применить", {"Apply", "تطبيق"}},
            {"Функция выключена.", {"Feature is off.", "الميزة متوقفة."}},
            {"Включить", {"Turn on", "تشغيل"}},
            {"Служба не отвечает.", {"Service is not responding.", "الخدمة لا تستجيب."}},
            {"Починить", {"Repair", "إصلاح"}}
        }

        Public Shared Property CurrentLanguage As String = "ru"

        Public Shared Function T(ru As String) As String
            If String.Equals(CurrentLanguage, "ru", StringComparison.OrdinalIgnoreCase) Then Return ru
            Dim cells As String() = Nothing
            If Strings.TryGetValue(ru, cells) Then
                If String.Equals(CurrentLanguage, "ar", StringComparison.OrdinalIgnoreCase) Then Return cells(1)
                Return cells(0)
            End If
            Return ru
        End Function

        Public Shared Function Window(Optional state As String = "default") As WindowSpec
            Dim store As RowKindsStore = RowKindsStore.Preset(state)
            Dim page As New PageNode("rows", "Rows", "app.info") With {
                .Purpose = "Fixture page with every row kind.",
                .Content = Function() BuildPage(store)
            }
            Return New WindowSpec("kit-rows", Function() "Kit Rows", Function() NavTree.Single(page))
        End Function

        Public Shared Function PageWith(id As String, caption As String, row As SettingBase) As PageNode
            Dim filler1 As Boolean = False
            Dim filler2 As Boolean = False
            Dim grp As New SettingGroup("g_" & id, caption) With {
                .InitiallyOpen = True,
                .Rows = New SettingBase() {
                    row,
                    New BoolSetting("filler_1", "Filler one") With {.Read = Function() filler1, .Write = Sub(v) filler1 = v},
                    New BoolSetting("filler_2", "Filler two") With {.Read = Function() filler2, .Write = Sub(v) filler2 = v}
                }
            }
            Return New PageNode(id, caption, "media.video") With {
                .Purpose = "Test page.",
                .Content = Function() New SettingsPage With {.Groups = New SettingGroup() {grp}}
            }
        End Function

        Public Shared Function WindowWith(page As PageNode) As WindowSpec
            Return New WindowSpec("settings", Function() "Settings", Function() NavTree.Single(page)) With {
                .HelpSurface = "settings"
            }
        End Function

        Private Shared Function BuildPage(store As RowKindsStore) As SettingsPage
            Dim open As Boolean = store.GroupsInitiallyOpen
            Dim repairCmd As New KitCommand("rep", T("Починить"), Function(c) Task.CompletedTask)
            Dim draftVals As New DraftValues()
            If store.InvalidDraft Then
                draftVals.SetPending("port", 80)
            ElseIf store.PendingDraft Then
                draftVals.SetPending("port", 9090)
                draftVals.SetPending("address", "127.0.0.2")
                draftVals.SetPending("draft_flag", False)
            End If

            Dim checks As New SettingGroup("checks", T("Флажки и выбор")) With {
                .InitiallyOpen = open,
                .Summary = Function() "6",
                .Rows = New SettingBase() {
                    New BoolSetting("video_autoplay", T("Запускать видео автоматически")) With {
                        .Description = T("Если выключено, видео открывается на паузе."),
                        .Key = "VideoAutoplay",
                        .Read = Function() store.VideoAutoplay,
                        .Write = Sub(v) store.VideoAutoplay = v
                    },
                    New BoolSetting("check_dep", T("Зависимый флажок")) With {
                        .EnabledWhen = Function() store.VideoAutoplay,
                        .DisabledReason = Function() T("Включите автозапуск выше."),
                        .Read = Function() store.CheckDep,
                        .Write = Sub(v) store.CheckDep = v
                    },
                    New ChoiceSetting("choice_drop", T("После окончания видео")) With {
                        .Choices = Function() New ChoiceItem() {
                            New ChoiceItem("stay", T("Проиграть и стоп")),
                            New ChoiceItem("nextFile", T("Автопереход к следующему")) With {.Description = T("Пауза на последнем кадре")},
                            New ChoiceItem("repeat", T("По кругу")),
                            New ChoiceItem("hold", T("Пауза на последнем кадре"))
                        },
                        .Read = Function() store.ChoiceDrop,
                        .Write = Sub(v) store.ChoiceDrop = v
                    },
                    New ChoiceSetting("choice_radio", T("Режим скорости")) With {
                        .Style = ChoiceStyle.Radio,
                        .Choices = Function() New ChoiceItem() {
                            New ChoiceItem("fast", T("Быстро")),
                            New ChoiceItem("normal", T("Обычно")),
                            New ChoiceItem("accurate", T("Точно"))
                        },
                        .Read = Function() store.ChoiceRadio,
                        .Write = Sub(v) store.ChoiceRadio = v
                    },
                    New SliderSetting("slider", T("Непрозрачность")) With {
                        .Minimum = 0,
                        .Maximum = 100,
                        .TickEvery = 10,
                        .ValueText = Function(v) v.ToString() & " %",
                        .Read = Function() store.Slider,
                        .Write = Sub(v) store.Slider = v
                    },
                    New BoolSetting("check_part", T("Только с общим доступом")) With {
                        .Part = "sharing",
                        .Read = Function() store.CheckPart,
                        .Write = Sub(v) store.CheckPart = v
                    }
                }
            }

            Dim numbers As New SettingGroup("numbers", T("Текст и числа")) With {
                .InitiallyOpen = open,
                .Summary = Function() "8",
                .Rows = New SettingBase() {
                    New TextSetting("text", T("Имя")) With {
                        .Placeholder = T("Введите имя.."),
                        .Availability = Function() If(store.InvalidDraft, Availability.Broken(T("Недопустимое имя."), Nothing), Availability.Ready),
                        .Read = Function() store.Text,
                        .Write = Sub(v) store.Text = v
                    },
                    New TextSetting("text_ltr", T("Адрес")) With {
                        .LtrValue = True,
                        .Monospace = True,
                        .Read = Function() store.TextLtr,
                        .Write = Sub(v) store.TextLtr = v
                    },
                    New TextSetting("text_lines", T("Заметка")) With {
                        .Lines = 3,
                        .Read = Function() store.TextLines,
                        .Write = Sub(v) store.TextLines = v
                    },
                    New NumberSetting("number", T("Задержка")) With {
                        .Minimum = 1,
                        .Maximum = 100,
                        .Unit = "s",
                        .Read = Function() store.Number,
                        .Write = Sub(v) store.Number = v
                    },
                    New DecimalSetting("decimal", T("Масштаб")) With {
                        .Minimum = 0.5D,
                        .Maximum = 5D,
                        .Increment = 0.5D,
                        .Decimals = 1,
                        .Read = Function() store.DecValue,
                        .Write = Sub(v) store.DecValue = v
                    },
                    New OptionalNumberSetting("number_opt", T("Лимит")) With {
                        .Minimum = 1,
                        .Maximum = 500,
                        .ValueWhenTicked = 30,
                        .Read = Function() store.NumberOpt,
                        .Write = Sub(v) store.NumberOpt = v
                    },
                    New TimeSetting("time", T("Время запуска")) With {
                        .MinuteStep = 5,
                        .Read = Function() store.TimeMinutes,
                        .Write = Sub(v) store.TimeMinutes = v
                    },
                    New DurationSetting("duration", T("Срок хранения")) With {
                        .Parts = DurationParts.DaysHours,
                        .Optional = True,
                        .UnitTexts = Function() New String() {"d", "h"},
                        .Read = Function() store.DurationHours,
                        .Write = Sub(v) store.DurationHours = v
                    }
                }
            }

            Dim paths As New SettingGroup("paths", T("Пути и ключи")) With {
                .InitiallyOpen = open,
                .Summary = Function() "4",
                .Rows = New SettingBase() {
                    New PathSetting("path", T("Папка")) With {
                        .PathKind = PathKind.Folder,
                        .Availability = Function() If(store.InvalidDraft, Availability.Broken(T("Папка не найдена."), Nothing), Availability.Ready),
                        .Read = Function() store.FolderPath,
                        .Write = Sub(v) store.FolderPath = v
                    },
                    New SecretSetting("secret", T("Пароль доступа")) With {
                        .HasValue = Function() store.HasSecret,
                        .Write = Sub(s) store.HasSecret = True,
                        .Clear = Sub() store.HasSecret = False
                    },
                    New PickSetting(Of String)("pick", T("Профиль")) With {
                        .Read = Function() store.Picked,
                        .Write = Sub(v) store.Picked = v,
                        .Display = Function(v) If(v, ""),
                        .Pickers = New ValuePicker(Of String)() {
                            New ValuePicker(Of String)("p1", "A", Function(s, c) Task.FromResult("Preset A")),
                            New ValuePicker(Of String)("p2", "B", Function(s, c) Task.FromResult("Preset B")),
                            New ValuePicker(Of String)("p3", "C", Function(s, c) Task.FromResult("Preset C"))
                        }
                    },
                    New ShortcutSetting("shortcut", T("Клавиша")) With {
                        .Read = Function() store.Shortcut,
                        .Write = Sub(v) store.Shortcut = v,
                        .Format = Function(ch) "Ctrl+K",
                        .Check = Function(c) Nothing,
                        .Clear = Sub() store.Shortcut = "",
                        .Reset = Sub() store.Shortcut = "Ctrl+Shift+V"
                    }
                }
            }

            Dim stateGroup As New SettingGroup("state", T("Состояние и действия")) With {
                .InitiallyOpen = open,
                .Summary = Function() "11",
                .Rows = New SettingBase() {
                    New InfoSetting("info", T("Сводка")) With {.Value = Function() "OK", .Tone = Function() Tone.Ok},
                    New InfoSetting("info_data", T("Путь к файлу")) With {.Value = Function() "C:\Media\Archive\Sample.mp4", .IsData = True},
                    New StateSetting("state_ok", T("Служба работает")) With {.State = Function() Availability.Ready},
                    New StateSetting("state_broken", T("Ошибка подключения")) With {.State = Function() Availability.Broken(T("Служба не отвечает."), repairCmd)},
                    New StepSetting("step_done", T("Шаг выполнен")) With {.Done = Function() True},
                    New StepSetting("step_open", T("Дополнительный шаг")) With {.Done = Function() False, .Optional = True},
                    New ActionSetting("action", T("Инструменты")) With {
                        .Commands = New KitCommand() {
                            New KitCommand("c1", "A", Function(c) Task.CompletedTask),
                            New KitCommand("c2", "B", Function(c) Task.CompletedTask),
                            New KitCommand("c3", "C", Function(c) Task.CompletedTask)
                        }
                    },
                    New LinkSetting("link", T("Перейти к автозапуску")) With {.TargetPage = "rows", .TargetRow = "video_autoplay"},
                    New CustomSetting("custom", T("Произвольный блок")) With {.Create = Function() New TextBlock With {.Text = "Custom"}},
                    New CustomValueSetting(Of Integer)("custom_value", T("Произвольное значение")) With {
                        .Read = Function() store.CustomVal,
                        .Write = Sub(v) store.CustomVal = v,
                        .Create = Function(slot) New TextBlock With {.Text = slot.Value.ToString()}
                    },
                    New BoolSetting("restricted", T("Ограниченный параметр")) With {
                        .Availability = Function() Availability.Restricted(T("Заблокировано политикой.")),
                        .Read = Function() store.RestrictedVal,
                        .Write = Sub(v) store.RestrictedVal = v
                    }
                }
            }

            Dim draftGroup As New SettingGroup("draft", T("Сеть")) With {
                .InitiallyOpen = open,
                .Summary = Function() "3",
                .Rows = New SettingBase() {
                    New NumberSetting("port", T("Порт")) With {
                        .Minimum = 1,
                        .Maximum = 65535,
                        .Apply = ApplyMode.Draft,
                        .DraftSet = "net",
                        .Availability = Function() If(draftVals.IsChanged("port") AndAlso draftVals.Get(Of Integer)("port") < 1024,
                                                      Availability.Broken(T("Порт должен быть не меньше 1024."), Nothing), Availability.Ready),
                        .Read = Function() store.Port,
                        .Write = Sub(v) store.Port = v,
                        .Validate = Function(v) If(v < 1024, T("Порт должен быть не меньше 1024."), Nothing)
                    },
                    New TextSetting("address", T("Адрес")) With {
                        .Apply = ApplyMode.Draft,
                        .DraftSet = "net",
                        .Read = Function() store.Address,
                        .Write = Sub(v) store.Address = v
                    },
                    New BoolSetting("draft_flag", T("Включить")) With {
                        .Apply = ApplyMode.Draft,
                        .DraftSet = "net",
                        .Read = Function() store.DraftFlag,
                        .Write = Sub(v) store.DraftFlag = v
                    }
                }
            }

            Dim netDraft As New DraftSet("net", T("Применить"),
                Function(values)
                    store.Port = values.Get(Of Integer)("port")
                    store.Address = values.Get(Of String)("address")
                    store.DraftFlag = values.Get(Of Boolean)("draft_flag")
                    Return Task.FromResult(DraftResult.Applied)
                End Function) With {
                .Values = draftVals,
                .PendingText = Function(v) String.Format(T("Изменено: {0}"), v.ChangedIds.Count),
                .Elevated = True
            }

            Return New SettingsPage With {
                .State = Function() store.PageState,
                .Groups = New SettingGroup() {checks, numbers, paths, stateGroup, draftGroup},
                .DraftSets = New DraftSet() {netDraft}
            }
        End Function

    End Class

End Namespace
