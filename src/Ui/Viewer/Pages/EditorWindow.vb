#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Drawing
Imports System.Threading.Tasks
Imports Fms.UiKit.Model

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

''' <summary>
''' Declaration of the kit image editor window (<c>editor</c>), its commands and its two D1 questions (slice 23-O).
''' </summary>
Friend NotInheritable Class EditorWindow

    Friend Const Id As String = "editor"
    Friend Const PageId As String = "editor-body"
    Friend Const HelpSurfaceId As String = "image-editor"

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
    ''' All toolbar commands in structure 6.3 order: the six exclusive tools, rotate left/right,
    ''' flip horizontal/vertical, colour picker, eight colour swatches, and apply crop.
    ''' </summary>
    Friend Shared Function Commands(model As EditorModel) As KitCommand()
        If model Is Nothing Then Throw New ArgumentNullException(NameOf(model))

        Dim list As New List(Of KitCommand)()

        ' Six exclusive tools in shipped order (Crop first, default Brush).
        list.Add(ToolCommand(model, "tool.crop", EditorTool.Crop, "action.crop"))
        list.Add(ToolCommand(model, "tool.brush", EditorTool.Brush, "tool.brush"))
        list.Add(ToolCommand(model, "tool.rect", EditorTool.RectangleOutline, "tool.rectangle"))
        list.Add(ToolCommand(model, "tool.rect_filled", EditorTool.RectangleFilled, "tool.rectangle"))
        list.Add(ToolCommand(model, "tool.ellipse", EditorTool.EllipseOutline, "tool.oval"))
        list.Add(ToolCommand(model, "tool.ellipse_filled", EditorTool.EllipseFilled, "tool.oval"))

        ' Transform commands.
        list.Add(New KitCommand("cmd.rotate_left", Localization.T("Повернуть влево"),
                                Function(c)
                                    model.Rotate(clockwise:=False)
                                    Return Task.CompletedTask
                                End Function) With {
            .Shortcut = "Ctrl+[",
            .CanRun = Function(c) Not model.Saving
        })
        list.Add(New KitCommand("cmd.rotate_right", Localization.T("Повернуть вправо"),
                                Function(c)
                                    model.Rotate(clockwise:=True)
                                    Return Task.CompletedTask
                                End Function) With {
            .Shortcut = "Ctrl+]",
            .CanRun = Function(c) Not model.Saving
        })
        list.Add(New KitCommand("cmd.flip_h", Localization.T("Отразить по горизонтали"),
                                Function(c)
                                    model.Flip(horizontal:=True)
                                    Return Task.CompletedTask
                                End Function) With {
            .Shortcut = "H",
            .CanRun = Function(c) Not model.Saving
        })
        list.Add(New KitCommand("cmd.flip_v", Localization.T("Отразить по вертикали"),
                                Function(c)
                                    model.Flip(horizontal:=False)
                                    Return Task.CompletedTask
                                End Function) With {
            .Shortcut = "V",
            .CanRun = Function(c) Not model.Saving
        })

        ' Colour picker and eight quick swatches.
        list.Add(New KitCommand("color.pick", Localization.T("Выбрать цвет"),
                                Function(c)
                                    Dim owner As IntPtr = If(c?.Session IsNot Nothing, c.Session.OwnerHandle, IntPtr.Zero)
                                    model.PickColor(owner)
                                    Return Task.CompletedTask
                                End Function) With {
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
                .CanRun = Function(c) model.CanUndo()
            },
            New KitCommand("cmd.redo", Localization.T("Вернуть"),
                           Function(c)
                               model.Redo()
                               Return Task.CompletedTask
                           End Function) With {
                .Glyph = "action.redo",
                .Shortcut = "Ctrl+Y",
                .CanRun = Function(c) model.CanRedo()
            },
            New KitCommand("cmd.save", Localization.T("Сохранить"),
                           Async Function(c)
                               Await model.SaveOverAsync(c?.Session)
                           End Function) With {
                .Glyph = "action.save",
                .Rank = CommandRank.Primary,
                .Shortcut = "Ctrl+S",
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
                .CanRun = Function(c) model.CanClose()
            }
        }
    End Function

    ''' <summary>
    ''' D1 question asked on closing with unsaved edits; never silenced by the "no confirmations" setting.
    ''' Answers declared in AnswerRules.Order: Cancel (default), Destructive (Save), Destructive (Discard).
    ''' </summary>
    Friend Shared Function Unsaved() As QuestionDialog
        Return New QuestionDialog("q.editor_unsaved",
                                  Localization.T("Правки не сохранены"),
                                  Localization.T("Закрыть редактор и потерять несохранённые правки?")) With {
            .Severity = Tone.Warning,
            .HelpSurface = HelpSurfaceId,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {
                    .Glyph = "nav.close",
                    .IsDefault = True
                },
                New DialogAnswer("save", Localization.T("Сохранить"), AnswerRole.Destructive) With {
                    .Glyph = "action.save"
                },
                New DialogAnswer("discard", Localization.T("Не сохранять"), AnswerRole.Destructive) With {
                    .Glyph = "action.revert"
                }
            }
        }
    End Function

    ''' <summary>
    ''' D1 question asked once per session before re-compressing a JPEG over itself; skipped when the
    ''' "no confirmations" setting is on or the user already confirmed in this session.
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
                                Return model.ConfirmationsOff OrElse model.JpegConfirmed
                            End If
                            Return Is_no_request_before_file_operation
                        End Function,
            .SkippedAnswer = "save",
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {
                    .Glyph = "nav.close",
                    .IsDefault = True
                },
                New DialogAnswer("save", Localization.T("Сохранить"), AnswerRole.Affirmative) With {
                    .Glyph = "action.save"
                }
            }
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
            .CanRun = Function(c) Not model.Saving
        }
    End Function

End Class
#End If
