Option Strict On

Imports System.Threading.Tasks
Imports Fms.UiKit.Model

Friend NotInheritable Class DialogFixtures
    Private Sub New()
    End Sub

    Friend Shared SkipDelete As Boolean

    Friend Shared Function DeleteFiles(names As IReadOnlyList(Of String)) As QuestionDialog
        Return New QuestionDialog("fixture-delete-files", "Удаление файлов",
                                  "Удалить выбранные файлы без возможности восстановления?") With {
            .Detail = "Файлы будут удалены с диска, минуя корзину.",
            .Severity = Tone.Warning,
            .Details = Function() names,
            .Option = New DialogOption("Больше не спрашивать"),
            .SkipWhen = Function() SkipDelete,
            .SkippedAnswer = "delete",
            .Answers = {
                New DialogAnswer("cancel", "Отмена", AnswerRole.Cancel) With {.IsDefault = True},
                New DialogAnswer("delete", "Удалить", AnswerRole.Destructive) With {.Glyph = "action.delete"}}}
    End Function

    Friend Shared Function Notice() As QuestionDialog
        Return New QuestionDialog("fixture-notice", "Экспорт настроек", "Настройки сохранены в файл.") With {
            .Severity = Tone.Info}
    End Function

    Friend Shared Function CopyJob(steps As Integer, failAt As Integer) As ProgressDialog
        Return New ProgressDialog(
            "fixture-copy",
            "Копирование файлов",
            Async Function(sink, cancel)
                sink.Stage(0)
                sink.Report(0.0, "Подготовка..")
                Await Task.Delay(10, cancel)
                sink.Stage(1)
                For i As Integer = 1 To steps
                    cancel.ThrowIfCancellationRequested()
                    If failAt >= 0 AndAlso i = failAt Then
                        Return JobResult.Failed("Нет доступа к папке назначения.")
                    End If
                    sink.Report(i / CDbl(Math.Max(1, steps)), $"Скопировано {i} из {steps}")
                    Await Task.Delay(5, cancel)
                Next
                sink.Stage(2)
                sink.Report(1.0, "Проверка завершена.")
                Return JobResult.Done($"Скопировано файлов: {steps}", CopyReport())
            End Function) With {
            .Stages = {"Подготовка", "Копирование", "Проверка"}
        }
    End Function

    Friend Shared Function CopyReport() As ReportDialog
        Return New ReportDialog("fixture-copy-report", "Отчёт о копировании", "Копирование завершено.") With {
            .Severity = Tone.Ok,
            .Sections = {
                New ReportSection("Итоги", {
                    New ReportLine("Скопировано", "10"),
                    New ReportLine("Пропущено", "0")
                }),
                New ReportSection("Назначение", {
                    New ReportLine("Папка", "D:\Архив\2026")
                })
            },
            .CopyText = Function() "Скопировано: 10; Пропущено: 0"
        }
    End Function

    Friend Shared Function RenameFile(currentName As String, taken As ISet(Of String)) As EditorDialog
        Dim draft As New DraftValues()
        Dim name As New TextSetting("name", "Введите новое имя файла:") With {
            .Read = Function() currentName,
            .Description = "Расширение можно оставить прежним.",
            .Validate = Function(text) If(String.IsNullOrWhiteSpace(text), "Введите имя файла.", Nothing)}
        Return New EditorDialog(
            "fixture-rename", "Переименование файла",
            {New SettingGroup("rename", "") With {.Rows = {name}}},
            Function(values, cancel)
                Dim typed = values.Get(Of String)("name")
                If taken IsNot Nothing AndAlso taken.Contains(typed) Then
                    Return Task.FromResult(DraftResult.Refused("Файл с таким именем уже есть.", "name"))
                End If
                Return Task.FromResult(DraftResult.Applied)
            End Function) With {
            .SaveCaption = "Переименовать",
            .InitialFocus = "name",
            .SelectAllOnFocus = True,
            .Draft = draft}
    End Function

    Friend Shared Function ResourcePassword(accept As String) As SecretDialog
        Return New SecretDialog(
            "fixture-secret", "Пароль ресурса", "Введите пароль для ресурса «Архив».",
            Async Function(secret, cancel)
                Await Task.Delay(20, cancel)
                Return If(secret = accept, Nothing, "Пароль не подходит.")
            End Function) With {
            .FieldCaption = "Пароль",
            .Remember = New DialogOption("Запомнить на этом компьютере")}
    End Function

    Friend Shared Function PickFolder() As PickerDialog
        Return New PickerDialog("fixture-pick-folder", "Выбор папки", PickerKind.Path) With {
            .PathKind = PathKind.Folder,
            .Initial = "D:\Фото",
            .KnownPlaces = Function() {
                New ChoiceItem("C:\Users\Public\Pictures", "Изображения") With {.Image = "nav.folder"},
                New ChoiceItem("D:\Фото\Архив", "Архив фото") With {.Image = "nav.folder"},
                New ChoiceItem("E:\Видео", "Видео") With {.Image = "nav.folder"}
            },
            .Validate = Function(path) If(String.IsNullOrWhiteSpace(path), "Укажите путь к папке.", Nothing)
        }
    End Function

    Friend Shared Function PickDevice() As PickerDialog
        Dim devices As Tuple(Of String, String, String)() = {
            Tuple.Create("dev-1", "Pixel 9", "192.168.1.24"),
            Tuple.Create("dev-2", "Galaxy Tab", "192.168.1.31"),
            Tuple.Create("dev-3", "iPad Air", "192.168.1.45"),
            Tuple.Create("dev-4", "NAS Home", "192.168.1.10"),
            Tuple.Create("dev-5", "Рабочий ноутбук", "192.168.1.52")
        }
        Dim list As New ListSpec(Of Tuple(Of String, String, String))(
            "fixture-devices",
            Function(d) d.Item1,
            Function(ct) Task.FromResult(Of IReadOnlyList(Of Tuple(Of String, String, String)))(devices)) With {
            .Columns = {
                New ListColumn(Of Tuple(Of String, String, String))("name", "Устройство", Function(d) d.Item2) With {.Required = True, .Weight = 2},
                New ListColumn(Of Tuple(Of String, String, String))("addr", "Адрес", Function(d) d.Item3) With {.Weight = 1, .LtrValue = True}
            }
        }
        Return New PickerDialog("fixture-pick-device", "Выбор устройства", PickerKind.Candidates) With {
            .Candidates = list,
            .Preview = Function(key)
                           Dim found = devices.FirstOrDefault(Function(d) d.Item1 = key)
                           If found Is Nothing Then Return Nothing
                           Return {
                               New SettingGroup("device-preview", "Сведения") With {
                                   .Rows = {
                                       New InfoSetting("dev-name", "Устройство") With {.Value = Function() found.Item2},
                                       New InfoSetting("dev-addr", "Адрес") With {.Value = Function() found.Item3}
                                   }
                               }
                           }
                       End Function
        }
    End Function

    Friend Shared Function SetupWizard(Optional ByRef step2LeaveCount As Integer = 0,
                                       Optional failStep3Once As Boolean = True) As WizardDialog
        Dim draft As New DraftValues()
        Dim refusedOnce As Boolean = False
        Dim skippedStepCount As Integer = 0

        Dim step1 As New WizardStep("step1", "Имя сервера", {
            New SettingGroup("g1", "") With {
                .Rows = {
                    New TextSetting("server-name", "Название") With {
                        .Read = Function() "Домашний сервер",
                        .Validate = Function(t) If(String.IsNullOrWhiteSpace(t), "Введите название.", Nothing)
                    }
                }
            }
        }) With {
            .Purpose = "Задайте имя, под которым сервер будет виден в сети."
        }

        Dim step2 As New WizardStep("step2", "Облако", {
            New SettingGroup("g2", "") With {
                .Rows = {
                    New TextSetting("cloud-key", "Ключ доступа") With {
                        .Read = Function() ""
                    }
                }
            }
        }) With {
            .Purpose = "Этот шаг можно пропустить и настроить позже.",
            .Skippable = True,
            .Leave = Function(values, ct)
                         skippedStepCount += 1
                         Return Task.FromResult(DraftResult.Applied)
                     End Function
        }

        Dim step3 As New WizardStep("step3", "Папка", {
            New SettingGroup("g3", "") With {
                .Rows = {
                    New TextSetting("share-folder", "Путь") With {
                        .Read = Function() "D:\Общая"
                    }
                }
            }
        }) With {
            .Purpose = "Выберите первую общую папку.",
            .Leave = Function(values, ct)
                         If failStep3Once AndAlso Not refusedOnce Then
                             refusedOnce = True
                             Return Task.FromResult(DraftResult.Refused("Папка временно недоступна.", "share-folder"))
                         End If
                         Return Task.FromResult(DraftResult.Applied)
                     End Function
        }

        Return New WizardDialog(
            "fixture-wizard",
            "Мастер настройки",
            {step1, step2, step3},
            Function(values, ct) Task.FromResult(DraftResult.Applied)) With {
            .FinishCaption = "Завершить",
            .Draft = draft
        }
    End Function

    Friend Shared Function Invitation(Optional expiresAt As DateTime? = Nothing) As HandOverDialog
        Dim exp As DateTime = If(expiresAt, DateTime.Now.AddMinutes(10))
        Return New HandOverDialog(
            "fixture-handover",
            "Приглашение для гостя",
            "Передайте этот код гостю. Он показывается один раз.",
            Function() "fms://invite/9A4F-7C2E-11B0-88D3") With {
            .IsSecret = True,
            .ShowQr = True,
            .SaveFileName = "invitation.txt",
            .Warning = "После закрытия окна код нельзя будет посмотреть повторно.",
            .ExpiresAt = Function() exp
        }
    End Function

End Class
