#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Drawing
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>
''' Modal return value of the kit image editor window (slice 23-O).
''' </summary>
Friend NotInheritable Class EditorResult

    Friend Sub New(savedPath As String, savedOverOriginal As Boolean)
        Me.SavedPath = If(savedPath, "")
        Me.SavedOverOriginal = savedOverOriginal
    End Sub

    Friend ReadOnly Property SavedPath As String
    Friend ReadOnly Property SavedOverOriginal As Boolean

End Class

''' <summary>What the text dialog was answered with; the text stays empty when it was cancelled.</summary>
Friend NotInheritable Class EditorTextEntry

    Friend Property Text As String = ""
    Friend Property Size As Integer

End Class

''' <summary>
''' Declaration of the kit image editor window (<c>editor</c>), its commands, its two D1 questions (slice 23-O)
''' and the text dialog (FMSWIN-0545).
''' </summary>
Friend NotInheritable Class EditorWindow

    Friend Const Id As String = "editor"
    Friend Const PageId As String = "editor-body"
    Friend Const HelpSurfaceId As String = "image-editor"
    Friend Const Max_Text_Length As Integer = 200

    Private Sub New()
    End Sub

    Friend Shared Function Window(ctx As ViewerPageContext, document As EditorDocument) As WindowSpec
        Dim effectiveDoc As EditorDocument = If(document, EditorDocument.Probe())
        Dim page As New PageNode(PageId, Localization.T("Редактирование изображения"), "action.edit") With {
            .Purpose = Localization.T("Рисование, поворот и обрезка изображения; сохранение поверх оригинала или в новый файл"),
            .Content = Function() New CustomPage With {
                .Create = Function(session)
                              Dim model As New EditorModel(ctx, effectiveDoc)
                              Return New EditorBody(model, session)
                          End Function,
                .Scenes = EditorScenes.All()
            }
        }

        Return New WindowSpec(Id, Function() Localization.T("Редактирование изображения"),
                              Function() NavTree.[Single](page)) With {
            .Kind = WindowKind.Canvas,
            .Modal = True,
            .MinWidth = 900,
            .MinHeight = 700,
            .DefaultWidth = 1100,
            .DefaultHeight = 800,
            .PlacementKey = "Editor",
            .ContextKey = "editor",
            .HelpSurface = HelpSurfaceId,
            .Searchable = False
        }
    End Function

    ''' <summary>
    ''' All toolbar commands in structure 6.3 order: the eight exclusive tools, rotate left/right/half,
    ''' flip horizontal/vertical, the adjustment panel, colour picker, eight colour swatches, and apply crop.
    ''' </summary>
    Friend Shared Function Commands(model As EditorModel) As KitCommand()
        If model Is Nothing Then Throw New ArgumentNullException(NameOf(model))

        Dim list As New List(Of KitCommand)()

        ' Eight exclusive tools: the six in shipped order (Crop first, default Brush), then text and eraser.
        list.Add(ToolCommand(model, "tool.crop", EditorTool.Crop, "action.crop"))
        list.Add(ToolCommand(model, "tool.brush", EditorTool.Brush, "tool.brush"))
        list.Add(ToolCommand(model, "tool.rect", EditorTool.RectangleOutline, "tool.rectangle"))
        list.Add(ToolCommand(model, "tool.rect_filled", EditorTool.RectangleFilled, "tool.rectangle"))
        list.Add(ToolCommand(model, "tool.ellipse", EditorTool.EllipseOutline, "tool.oval"))
        list.Add(ToolCommand(model, "tool.ellipse_filled", EditorTool.EllipseFilled, "tool.oval"))
        list.Add(ToolCommand(model, "tool.text", EditorTool.Text, "tool.text"))
        list.Add(ToolCommand(model, "tool.eraser", EditorTool.Eraser, "tool.eraser"))

        ' Transform commands.
        list.Add(New KitCommand("cmd.rotate_left", Localization.T("Повернуть влево"),
                                Function(c)
                                    model.Rotate(clockwise:=False)
                                    Return Task.CompletedTask
                                End Function) With {
            .Glyph = "action.rotate",
            .Shortcut = "Ctrl+[",
            .Hint = Localization.T("Повернуть влево (Ctrl+[); отразить - H / V"),
            .CanRun = Function(c) model.CanEdit,
            .DisabledReason = Function(c) model.EditBlockedReason()
        })
        list.Add(New KitCommand("cmd.rotate_right", Localization.T("Повернуть вправо"),
                                Function(c)
                                    model.Rotate(clockwise:=True)
                                    Return Task.CompletedTask
                                End Function) With {
            .Glyph = "action.rotate",
            .Shortcut = "Ctrl+]",
            .Hint = Localization.T("Повернуть вправо (Ctrl+]); отразить - H / V"),
            .CanRun = Function(c) model.CanEdit,
            .DisabledReason = Function(c) model.EditBlockedReason()
        })
        list.Add(New KitCommand("cmd.rotate_180", Localization.T("Повернуть на 180°"),
                                Function(c)
                                    model.RotateHalf()
                                    Return Task.CompletedTask
                                End Function) With {
            .Glyph = "action.rotate",
            .Hint = Localization.T("Повернуть на 180°"),
            .CanRun = Function(c) model.CanEdit,
            .DisabledReason = Function(c) model.EditBlockedReason()
        })
        list.Add(New KitCommand("cmd.flip_h", Localization.T("Отразить по горизонтали"),
                                Function(c)
                                    model.Flip(horizontal:=True)
                                    Return Task.CompletedTask
                                End Function) With {
            .Glyph = "action.flip",
            .Shortcut = "H",
            .Hint = Localization.T("Отразить по горизонтали") & " (H)",
            .CanRun = Function(c) model.CanEdit,
            .DisabledReason = Function(c) model.EditBlockedReason()
        })
        list.Add(New KitCommand("cmd.flip_v", Localization.T("Отразить по вертикали"),
                                Function(c)
                                    model.Flip(horizontal:=False)
                                    Return Task.CompletedTask
                                End Function) With {
            .Glyph = "action.flip",
            .Shortcut = "V",
            .Hint = Localization.T("Отразить по вертикали") & " (V)",
            .CanRun = Function(c) model.CanEdit,
            .DisabledReason = Function(c) model.EditBlockedReason()
        })

        ' Colour adjustments and filters: opens the panel; a second press closes it without applying.
        list.Add(New KitCommand("cmd.adjust", Localization.T("Коррекция"),
                                Function(c)
                                    If model.Adjusting Then
                                        model.CancelAdjustments()
                                    Else
                                        model.OpenAdjustments()
                                    End If
                                    Return Task.CompletedTask
                                End Function) With {
            .Glyph = "action.adjust",
            .Hint = Localization.T("Яркость, контраст, насыщенность и фильтры"),
            .Checked = Function() model.Adjusting,
            .CanRun = Function(c) Not model.Saving
        })

        ' Colour picker and eight quick swatches.
        list.Add(New KitCommand("color.pick", Localization.T("Выбрать цвет"),
                                Function(c)
                                    Dim owner As IntPtr = If(c?.Session IsNot Nothing, c.Session.OwnerHandle, IntPtr.Zero)
                                    model.PickColor(owner)
                                    Return Task.CompletedTask
                                End Function) With {
            .Swatch = Function() ToMediaColor(model.CurrentColor),
            .Hint = Localization.T("Выбрать цвет"),
            .CanRun = Function(c) Not model.Saving
        })

        For i As Integer = 0 To EditorToolCatalog.Swatches.Length - 1
            Dim idx As Integer = i
            Dim swatchColor As Color = EditorToolCatalog.Swatches(idx)
            list.Add(New KitCommand("color.swatch." & (idx + 1).ToString(), EditorToolCatalog.SwatchName(idx),
                                    Function(c)
                                        model.SelectColor(swatchColor)
                                        Return Task.CompletedTask
                                    End Function) With {
                .Swatch = Function() ToMediaColor(swatchColor),
                .HideCaption = True,
                .Hint = EditorToolCatalog.SwatchName(idx),
                .CanRun = Function(c) Not model.Saving
            })
        Next

        ' Apply crop (visible only while a crop frame exists).
        list.Add(New KitCommand("cmd.apply_crop", Localization.T("Применить обрезку"),
                                Function(c)
                                    model.ApplyCrop()
                                    Return Task.CompletedTask
                                End Function) With {
            .Glyph = "action.confirm",
            .Rank = CommandRank.Primary,
            .Shortcut = "Enter",
            .Hint = Localization.T("Применить обрезку") & " (Enter)",
            .Visible = Function() model.HasCropFrame AndAlso Not model.Saving,
            .CanRun = Function(c) model.CanApplyCrop()
        })

        Return list.ToArray()
    End Function

    ''' <summary>
    ''' The five footer commands in reading order: Undo, Redo, Save, Save as.., Close.
    ''' </summary>
    Friend Shared Function AnswerCommands(model As EditorModel) As KitCommand()
        If model Is Nothing Then Throw New ArgumentNullException(NameOf(model))

        Return New KitCommand() {
            New KitCommand("cmd.undo", Localization.T("Отменить"),
                           Function(c)
                               model.Undo()
                               Return Task.CompletedTask
                           End Function) With {
                .Glyph = "action.undo",
                .Shortcut = "Ctrl+Z",
                .Hint = Localization.T("Отменить") & " (Ctrl+Z)",
                .CanRun = Function(c) model.CanUndo()
            },
            New KitCommand("cmd.redo", Localization.T("Вернуть"),
                           Function(c)
                               model.Redo()
                               Return Task.CompletedTask
                           End Function) With {
                .Glyph = "action.redo",
                .Shortcut = "Ctrl+Y",
                .Hint = Localization.T("Вернуть") & " (Ctrl+Y)",
                .CanRun = Function(c) model.CanRedo()
            },
            New KitCommand("cmd.save", Localization.T("Сохранить"),
                           Async Function(c)
                               Await model.SaveOverAsync(c?.Session)
                           End Function) With {
                .Glyph = "action.save",
                .Rank = CommandRank.Primary,
                .Shortcut = "Ctrl+S",
                .Hint = Localization.T("Сохранить") & " (Ctrl+S)",
                .CanRun = Function(c) model.CanSaveOver(),
                .DisabledReason = Function(c) model.SaveDisabledReason()
            },
            New KitCommand("cmd.save_as", Localization.T("Сохранить как.."),
                           Async Function(c)
                               Await model.SaveAsAsync(c?.Session)
                           End Function) With {
                .Glyph = "action.save",
                .CanRun = Function(c) model.CanSaveAs()
            },
            New KitCommand("cmd.close", Localization.T("Закрыть"),
                           Async Function(c)
                               Await model.RequestCloseAsync(c?.Session)
                           End Function) With {
                .Glyph = "nav.close",
                .Shortcut = "Esc",
                .Hint = Localization.T("Закрыть") & " (Esc)",
                .CanRun = Function(c) model.CanClose()
            }
        }
    End Function

    ''' <summary>
    ''' D1 question asked on closing with unsaved edits; never silenced by the "no confirmations" setting.
    ''' Answers declared in AnswerRules.Order: Cancel (default), Negative (do not save), Affirmative (Save) - Save is the
    ''' final affirmative answer, and Cancel keeps the default because saving re-compresses over the original
    ''' (BUTTONS section 13 item U).
    ''' </summary>
    Friend Shared Function Unsaved() As QuestionDialog
        Return New QuestionDialog("q.editor_unsaved",
                                  Localization.T("Правки не сохранены"),
                                  Localization.T("Закрыть редактор и потерять несохранённые правки?")) With {
            .Severity = Tone.Warning,
            .HelpSurface = HelpSurfaceId,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {
                    .IsDefault = True
                },
                New DialogAnswer("discard", Localization.T("Не сохранять"), AnswerRole.Negative),
                New DialogAnswer("save", Localization.T("Сохранить"), AnswerRole.Affirmative)
            }
        }
    End Function

    ''' <summary>
    ''' D1 question asked before every re-compression of a JPEG over itself, until the user switches it off: by the box
    ''' inside it (until the program closes) or by the JPEG setting.
    ''' </summary>
    Friend Shared Function JpegRecompress(Optional ctx As ViewerPageContext = Nothing,
                                          Optional model As EditorModel = Nothing) As QuestionDialog
        Return New QuestionDialog("q.jpeg_recompress",
                                  Localization.T("Редактирование изображения"),
                                  Localization.T("JPEG будет пересжат - это необратимо. Дата съёмки и остальные EXIF-данные сохранятся. Продолжить?")) With {
            .Severity = Tone.Warning,
            .HelpSurface = HelpSurfaceId,
            .SkipWhen = Function()
                            If model IsNot Nothing Then
                                Return model.ConfirmationsOff OrElse model.JpegQuestionOffForRun
                            End If
                            Return Is_no_request_before_jpeg_recompress
                        End Function,
            .SkippedAnswer = "save",
            .Option = New DialogOption(Localization.T("Не спрашивать до закрытия программы")),
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {
                    .IsDefault = True
                },
                New DialogAnswer("save", Localization.T("Сохранить"), AnswerRole.Affirmative)
            }
        }
    End Function

    ''' <summary>The three commands of the adjustment panel: apply, reset to neutral, close without applying.</summary>
    Friend Shared Function AdjustCommands(model As EditorModel) As KitCommand()
        If model Is Nothing Then Throw New ArgumentNullException(NameOf(model))

        Return New KitCommand() {
            New KitCommand("cmd.adjust_apply", Localization.T("Применить"),
                           Function(c)
                               model.ApplyAdjustments()
                               Return Task.CompletedTask
                           End Function) With {
                .Glyph = "action.confirm",
                .Rank = CommandRank.Primary,
                .Shortcut = "Enter",
                .Hint = Localization.T("Применить") & " (Enter)",
                .CanRun = Function(c) Not model.Saving
            },
            New KitCommand("cmd.adjust_reset", Localization.T("Сбросить"),
                           Function(c)
                               model.ResetAdjustment()
                               Return Task.CompletedTask
                           End Function) With {
                .Glyph = "action.reset",
                .CanRun = Function(c) model.HasPendingAdjustment AndAlso Not model.Saving
            },
            New KitCommand("cmd.adjust_cancel", Localization.T("Отмена"),
                           Function(c)
                               model.CancelAdjustments()
                               Return Task.CompletedTask
                           End Function) With {
                .Shortcut = "Esc",
                .Hint = Localization.T("Отмена") & " (Esc)",
                .CanRun = Function(c) Not model.Saving
            }
        }
    End Function

    ''' <summary>D5 dialog asking for one line of text and its size in picture pixels (FMSWIN-0545).</summary>
    Friend Shared Function PlaceText(offeredSize As Integer, entry As EditorTextEntry) As EditorDialog
        If entry Is Nothing Then Throw New ArgumentNullException(NameOf(entry))

        Dim words As New TextSetting("text", Localization.T("Текст")) With {
            .MaxLength = Max_Text_Length,
            .Read = Function() ""
        }
        Dim size As New NumberSetting("size", Localization.T("Размер в пикселях")) With {
            .Minimum = EditorImageOps.Min_Text_Size,
            .Maximum = EditorImageOps.Max_Text_Size,
            .Increment = 1,
            .Read = Function() offeredSize
        }
        Dim rows As New SettingGroup("editor-text", String.Empty) With {
            .Collapsible = False,
            .Rows = New SettingBase() {words, size}
        }
        Dim save As Func(Of DraftValues, CancellationToken, Task(Of DraftResult)) =
            Function(draft As DraftValues, token As CancellationToken)
                entry.Text = If(draft.Get(Of String)("text"), "")
                entry.Size = draft.Get(Of Integer)("size")
                Return Task.FromResult(DraftResult.Applied)
            End Function

        Return New EditorDialog("d.editor_text", Localization.T("Добавить текст"), New SettingGroup() {rows}, save) With {
            .HelpSurface = HelpSurfaceId,
            .SaveCaption = Localization.T("Применить"),
            .InitialFocus = "text"
        }
    End Function

    Private Shared Function ToolCommand(model As EditorModel, id As String, tool As EditorTool, glyph As String) As KitCommand
        Return New KitCommand(id, EditorToolCatalog.Name(tool),
                              Function(c)
                                  model.SelectTool(tool)
                                  Return Task.CompletedTask
                              End Function) With {
            .Glyph = glyph,
            .Shortcut = EditorToolCatalog.KeyOf(tool),
            .Hint = EditorToolCatalog.Hint(tool),
            .Checked = Function() model.CurrentTool = tool,
            .CanRun = Function(c) model.CanEdit,
            .DisabledReason = Function(c) model.EditBlockedReason()
        }
    End Function

    Private Shared Function ToMediaColor(c As Color) As System.Windows.Media.Color
        Return System.Windows.Media.Color.FromArgb(c.A, c.R, c.G, c.B)
    End Function

End Class
#End If
