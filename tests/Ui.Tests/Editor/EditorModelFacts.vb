Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Model
Imports Xunit

''' <summary>
''' Model and behaviour facts for window <c>editor</c> (slice 23-O).
''' </summary>
<Collection("UiSerial")>
Public Class EditorModelFacts

    <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "editor")>
    Public Sub Escape_peels_gesture_then_crop_frame_then_allows_close()
        Using doc As Global.fmsl.EditorDocument = Global.fmsl.EditorDocument.Probe()
            Dim model As New Global.fmsl.EditorModel(Nothing, doc)
            Dim gestureActive As Boolean = True
            model.ActiveGestureCancel = Function()
                                            If Not gestureActive Then Return False
                                            gestureActive = False
                                            Return True
                                        End Function
            model.SelectTool(Global.fmsl.EditorTool.Crop)
            model.UpdateCropFrame(New Rectangle(10, 10, 120, 80))

            ' First Escape cancels the active gesture; crop frame stays.
            Assert.True(model.HandleEscapePeel())
            Assert.False(gestureActive)
            Assert.True(model.HasCropFrame)

            ' Second Escape drops the crop frame.
            Assert.True(model.HandleEscapePeel())
            Assert.False(model.HasCropFrame)

            ' Third Escape reaches the window close layer.
            Assert.False(model.HandleEscapePeel())
        End Using
    End Sub

    <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "editor")>
    Public Sub Save_command_is_disabled_with_unchanged_reason_on_clean_picture()
        Using SceneLanguage.Apply("ru")
            Using doc As Global.fmsl.EditorDocument = Global.fmsl.EditorDocument.Probe()
                Dim model As New Global.fmsl.EditorModel(Nothing, doc)
                Dim saveCmd As KitCommand = Global.fmsl.EditorWindow.AnswerCommands(model).
                    First(Function(c) String.Equals(c.Id, "cmd.save", StringComparison.Ordinal))
                Dim ctx As New CommandContext(Nothing, Nothing, Nothing)

                Assert.False(saveCmd.CanRun.Invoke(ctx))
                Assert.Equal("Нечего сохранять: изображение не изменено", saveCmd.DisabledReason.Invoke(ctx))
            End Using
        End Using
    End Sub

    <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "editor")>
    Public Async Function Close_during_save_is_refused() As Task
        Using doc As Global.fmsl.EditorDocument = Global.fmsl.EditorDocument.Probe()
            Dim gate As New TaskCompletionSource(Of Boolean)()
            doc.SaveWriter = Function(bmp, target, exif, pol) gate.Task
            Dim model As New Global.fmsl.EditorModel(Nothing, doc) With {
                .UseIsolatedJpegSession = True,
                .ConfirmationsOffProvider = Function() True
            }
            model.CommitBrush(New Point() {New Point(10, 10), New Point(30, 10)})

            Dim session As New FakePageSession()
            Dim saveTask As Task(Of Boolean) = model.SaveOverAsync(session)

            Assert.True(model.Saving)
            Assert.False(model.CanClose())
            Assert.False(model.CanCloseImmediately())

            Await model.RequestCloseAsync(session)
            Assert.False(session.Closed)

            gate.SetResult(True)
            Dim saved As Boolean = Await saveTask
            Assert.True(saved)
            Assert.True(session.Closed)
        End Using
    End Function

    <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "editor")>
    Public Sub Unsaved_question_default_is_Cancel_and_matches_AnswerRules()
        Using SceneLanguage.Apply("ru")
            Dim q As QuestionDialog = Global.fmsl.EditorWindow.Unsaved()
            Assert.Equal("q.editor_unsaved", q.Id)
            Assert.NotNull(q.Answers)
            Assert.Equal(3, q.Answers.Length)
            Assert.Empty(AnswerRules.Problems(q.Answers))

            Dim defIdx As Integer = AnswerRules.DefaultIndex(q.Answers)
            Assert.True(defIdx >= 0)
            Assert.Equal("cancel", q.Answers(defIdx).Id)
            Assert.Equal("Отмена", q.Answers(defIdx).Caption)
            Assert.Equal(AnswerRole.Cancel, q.Answers(defIdx).Role)
            Assert.Null(q.Answers(defIdx).Glyph)

            Dim saveAns = q.Answers.Single(Function(a) a.Id = "save")
            Assert.Equal(AnswerRole.Affirmative, saveAns.Role)
            Assert.Null(saveAns.Glyph)

            Dim discardAns = q.Answers.Single(Function(a) a.Id = "discard")
            Assert.Equal(AnswerRole.Negative, discardAns.Role)
            Assert.Null(discardAns.Glyph)

            ' Reading order Cancel, Don't save, Save: the affirmative answer stands last (BUTTONS section 13 item U).
            Assert.Equal(New String() {"cancel", "discard", "save"},
                         AnswerRules.Order(q.Answers).Select(Function(i) q.Answers(i).Id).ToArray())

            Dim cancelIdx As Integer = AnswerRules.CancelIndex(q.Answers)
            Assert.Equal(defIdx, cancelIdx)
        End Using
    End Sub

    <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "editor")>
    Public Async Function Jpeg_question_is_asked_every_time_until_the_user_switches_it_off() As Task
        ' Opt-out ON -> skipped immediately without showing the dialog.
        Using doc1 As Global.fmsl.EditorDocument = Global.fmsl.EditorDocument.Probe()
            Dim model1 As New Global.fmsl.EditorModel(Nothing, doc1) With {
                .UseIsolatedJpegSession = True,
                .ConfirmationsOffProvider = Function() True
            }
            Dim session1 As New FakePageSession() With {.NextAnswerId = "cancel"}
            Assert.True(Await model1.ConfirmJpegIfNeededAsync("photo.jpg", session1))
            Assert.Equal(0, session1.ShowCount)
        End Using

        ' Opt-out OFF -> answering is not a choice to stop asking: the next save asks again.
        Using doc2 As Global.fmsl.EditorDocument = Global.fmsl.EditorDocument.Probe()
            Dim model2 As New Global.fmsl.EditorModel(Nothing, doc2) With {
                .UseIsolatedJpegSession = True,
                .ConfirmationsOffProvider = Function() False
            }
            Dim session2 As New FakePageSession() With {.NextAnswerId = "save"}
            Assert.True(Await model2.ConfirmJpegIfNeededAsync("photo.jpg", session2))
            Assert.True(Await model2.ConfirmJpegIfNeededAsync("second.jpeg", session2))
            Assert.Equal(2, session2.ShowCount)
            Assert.False(model2.JpegQuestionOffForRun)

            ' The box inside the question, ticked, silences it until the program closes - on «Save» only.
            session2.NextOptionChecked = True
            session2.NextAnswerId = "cancel"
            Assert.False(Await model2.ConfirmJpegIfNeededAsync("third.jpg", session2))
            Assert.False(model2.JpegQuestionOffForRun)
            session2.NextAnswerId = "save"
            Assert.True(Await model2.ConfirmJpegIfNeededAsync("third.jpg", session2))
            Assert.True(model2.JpegQuestionOffForRun)
            Assert.True(Await model2.ConfirmJpegIfNeededAsync("fourth.jpg", session2))
            Assert.Equal(4, session2.ShowCount)

            Dim question As QuestionDialog = Global.fmsl.EditorWindow.JpegRecompress(Nothing, model2)
            Assert.NotNull(question.Option)
            Assert.False(question.Option.InitialChecked)
        End Using
    End Function

    <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "editor")>
    Public Async Function Save_as_onto_the_original_jpeg_asks_the_same_question() As Task
        Using doc As Global.fmsl.EditorDocument = Global.fmsl.EditorDocument.Probe()
            Dim writes As Integer = 0
            doc.SaveWriter = Function(bmp, target, exif, pol)
                                 writes += 1
                                 Return Task.FromResult(True)
                             End Function
            Dim picked As String = "sample.jpg"
            Dim model As New Global.fmsl.EditorModel(Nothing, doc) With {
                .UseIsolatedJpegSession = True,
                .ConfirmationsOffProvider = Function() False,
                .SaveFilePicker = Function(owner, folder, name, filter) picked
            }
            Dim session As New FakePageSession() With {.NextAnswerId = "cancel"}

            Assert.False(Await model.SaveAsAsync(session))
            Assert.Equal(1, session.ShowCount)
            Assert.Equal(0, writes)

            ' A new file leaves the original as it was, so there is nothing to ask about.
            picked = "copy.jpg"
            Assert.True(Await model.SaveAsAsync(session))
            Assert.Equal(1, session.ShowCount)
            Assert.Equal(1, writes)
        End Using
    End Function

    <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "editor")>
    Public Sub Eight_swatches_carry_eight_distinct_accessible_names()
        Using SceneLanguage.Apply("ru")
            Using doc As Global.fmsl.EditorDocument = Global.fmsl.EditorDocument.Probe()
                Dim model As New Global.fmsl.EditorModel(Nothing, doc)
                Dim swatches As KitCommand() = Global.fmsl.EditorWindow.Commands(model).
                    Where(Function(c) c.Id.StartsWith("color.swatch.", StringComparison.Ordinal)).ToArray()
                Assert.Equal(8, swatches.Length)
                Dim names As New HashSet(Of String)(StringComparer.Ordinal)
                For Each sw As KitCommand In swatches
                    Assert.False(String.IsNullOrWhiteSpace(sw.Caption))
                    Assert.True(names.Add(sw.Caption), $"Duplicate swatch caption '{sw.Caption}'")
                Next
            End Using
        End Using
    End Sub

    <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "editor")>
    Public Sub Probe_scenes_cover_all_eight_states()
        Using SceneLanguage.Apply("ru")
            Using doc As Global.fmsl.EditorDocument = Global.fmsl.EditorDocument.Probe()
                Dim model As New Global.fmsl.EditorModel(Nothing, doc)
                Dim scenes = Global.fmsl.EditorScenes.All()
                Assert.Equal(8, scenes.Length)

                model.ApplyProbeScene("adjust")
                Assert.True(model.Adjusting)
                Assert.True(model.HasPendingAdjustment)

                model.ApplyProbeScene("crop")
                Assert.True(model.HasCropFrame)
                Assert.Contains("обрезка:", model.CurrentStatusText())

                model.ApplyProbeScene("refused")
                Assert.False(model.CanSaveOver())
                Assert.Contains("файл только для чтения", model.CurrentStatusText())

                model.ApplyProbeScene("saving")
                Assert.True(model.Saving)
                Assert.Equal("Сохраняю..", model.CurrentStatusText())

                model.ApplyProbeScene("failed")
                Assert.Contains("Не удалось сохранить:", model.CurrentStatusText())

                model.ApplyProbeScene("steps-dropped")
                Assert.True(model.Document.StepsWereDropped)
                Assert.Contains("Старые шаги отброшены: лимит памяти", model.CurrentStatusText())
            End Using
        End Using
    End Sub

    <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "editor")>
    Public Sub Editor_window_spec_has_expected_metadata()
        Using SceneLanguage.Apply("ru")
            Dim spec As WindowSpec = Global.fmsl.EditorWindow.Window(Nothing, Global.fmsl.EditorDocument.Probe())
            Assert.Equal("editor", spec.Id)
            Assert.Equal(WindowKind.Canvas, spec.Kind)
            Assert.True(spec.Modal)
            Assert.Equal(900, spec.MinWidth)
            Assert.Equal(480, spec.MinHeight)
            Assert.Equal(1100, spec.DefaultWidth)
            Assert.Equal(800, spec.DefaultHeight)
            Assert.Equal("Editor", spec.PlacementKey)
            Assert.Equal("editor", spec.ContextKey)
            Assert.Equal("image-editor", spec.HelpSurface)
        End Using
    End Sub

    <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "editor")>
    Public Sub Editor_window_clamps_to_1080p_work_area_at_175_scale()
        Dim spec As WindowSpec = Global.fmsl.EditorWindow.Window(Nothing, Global.fmsl.EditorDocument.Probe())
        Dim work175Dpi As New System.Windows.Int32Rect(0, 0, 1920, 996)
        Dim owner1080p As New System.Windows.Int32Rect(0, 0, 1920, 1080)

        ' WPF WM_GETMINMAXINFO enforces MinWidth/MinHeight in physical pixels; both must stay inside 1080p @ 175%.
        Assert.True(CDbl(spec.MinWidth) * 1.75 <= work175Dpi.Width)
        Assert.True(CDbl(spec.MinHeight) * 1.75 <= work175Dpi.Height)

        Dim rectDpi As System.Windows.Int32Rect = Sza.UiKit.Shell.WindowPlacer.DefaultRect(spec, 1.0, 1.75, owner1080p, work175Dpi)
        Assert.InRange(rectDpi.Height, CInt(Math.Ceiling(CDbl(spec.MinHeight) * 1.75)), work175Dpi.Height)
        Assert.InRange(rectDpi.Width, CInt(Math.Ceiling(CDbl(spec.MinWidth) * 1.75)), work175Dpi.Width)
        Assert.True(rectDpi.Y >= work175Dpi.Y AndAlso rectDpi.Y + rectDpi.Height <= work175Dpi.Y + work175Dpi.Height)
        Assert.False(Sza.UiKit.Shell.WindowPlacer.IsBelowMinimum(spec, 1.0, 1.75, work175Dpi, work175Dpi))

        ' In-app 175% scale at 100% OS DPI on 1080p (1920x1040 work area).
        Dim workInApp175 As New System.Windows.Int32Rect(0, 0, 1920, 1040)
        Dim rectInApp As System.Windows.Int32Rect = Sza.UiKit.Shell.WindowPlacer.DefaultRect(spec, 1.75, 1.0, owner1080p, workInApp175)
        Assert.InRange(rectInApp.Height, CInt(Math.Ceiling(CDbl(spec.MinHeight) * 1.75)), workInApp175.Height)
        Assert.True(rectInApp.Y >= workInApp175.Y AndAlso rectInApp.Y + rectInApp.Height <= workInApp175.Y + workInApp175.Height)
    End Sub

    <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "editor")>
    Public Sub Toolbar_And_Answer_Commands_Expose_Checked_Swatches_Visible_And_Tone()
        Using SceneLanguage.Apply("ru")
            Using doc As Global.fmsl.EditorDocument = Global.fmsl.EditorDocument.Probe()
                Dim model As New Global.fmsl.EditorModel(Nothing, doc)
                Dim cmds As KitCommand() = Global.fmsl.EditorWindow.Commands(model)

                Dim brushCmd = cmds.First(Function(c) String.Equals(c.Id, "tool.brush", StringComparison.Ordinal))
                Dim cropCmd = cmds.First(Function(c) String.Equals(c.Id, "tool.crop", StringComparison.Ordinal))
                Dim applyCmd = cmds.First(Function(c) String.Equals(c.Id, "cmd.apply_crop", StringComparison.Ordinal))
                Dim pickCmd = cmds.First(Function(c) String.Equals(c.Id, "color.pick", StringComparison.Ordinal))
                Dim swatches = cmds.Where(Function(c) c.Id.StartsWith("color.swatch.", StringComparison.Ordinal)).ToArray()

                Assert.True(brushCmd.Checked.Invoke())
                Assert.False(cropCmd.Checked.Invoke())
                Assert.False(applyCmd.Visible.Invoke())

                model.SelectTool(Global.fmsl.EditorTool.Crop)
                Assert.False(brushCmd.Checked.Invoke())
                Assert.True(cropCmd.Checked.Invoke())

                model.UpdateCropFrame(New Rectangle(10, 10, 100, 80))
                Assert.True(applyCmd.Visible.Invoke())

                Assert.NotNull(pickCmd.Swatch)
                Assert.True(pickCmd.Swatch.Invoke().HasValue)
                Assert.False(pickCmd.HideCaption)
                Assert.All(swatches, Sub(sw)
                                         Assert.NotNull(sw.Swatch)
                                         Assert.True(sw.Swatch.Invoke().HasValue)
                                         Assert.True(sw.HideCaption)
                                     End Sub)

                Dim answers As KitCommand() = Global.fmsl.EditorWindow.AnswerCommands(model)
                Assert.Equal({"cmd.undo", "cmd.redo", "cmd.save", "cmd.save_as", "cmd.close"},
                             answers.Select(Function(c) c.Id).ToArray())

                Assert.Equal(Tone.Neutral, model.CurrentStatusTone())
                model.ApplyProbeScene("saving")
                Assert.Equal(Tone.Info, model.CurrentStatusTone())
                model.ApplyProbeScene("failed")
                Assert.Equal(Tone.Danger, model.CurrentStatusTone())
            End Using
        End Using
    End Sub

    ' ---------------------- half turn, colour adjustments, text and eraser (FMSWIN-0545) ----

    <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "editor")>
    Public Sub Adjustment_panel_blocks_editing_and_apply_is_one_step()
        Using SceneLanguage.Apply("ru")
            Using doc As Global.fmsl.EditorDocument = Global.fmsl.EditorDocument.Probe()
                Dim model As New Global.fmsl.EditorModel(Nothing, doc)
                Dim halfTurn As KitCommand = Global.fmsl.EditorWindow.Commands(model).
                    First(Function(c) String.Equals(c.Id, "cmd.rotate_180", StringComparison.Ordinal))
                Dim ctx As New CommandContext(Nothing, Nothing, Nothing)
                Dim before As Color = doc.Bitmap.GetPixel(5, 5)

                model.OpenAdjustments()
                Assert.True(model.Adjusting)
                Assert.False(model.CanEdit)
                Assert.False(model.CanSaveAs())
                Assert.False(halfTurn.CanRun.Invoke(ctx))
                Assert.Equal("Сначала примените или отмените коррекцию", halfTurn.DisabledReason.Invoke(ctx))
                model.CommitBrush(New Point() {New Point(10, 10), New Point(30, 10)})
                model.RotateHalf()
                Assert.Equal(0, doc.EditsMade)

                model.SetAdjustment(New Global.fmsl.EditorAdjustment(brightness:=20))
                Assert.NotNull(model.PreviewBitmap)
                Assert.True(model.HasPendingAdjustment)
                Assert.False(model.CanCloseImmediately())
                Assert.Equal(before, doc.Bitmap.GetPixel(5, 5))

                Assert.True(model.ApplyAdjustments())
                Assert.False(model.Adjusting)
                Assert.Null(model.PreviewBitmap)
                Assert.Equal(1, doc.UndoCount)
                Assert.NotEqual(before, doc.Bitmap.GetPixel(5, 5))
            End Using
        End Using
    End Sub

    <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "editor")>
    Public Sub Escape_cancels_the_adjustment_and_neutral_values_add_no_step()
        Using doc As Global.fmsl.EditorDocument = Global.fmsl.EditorDocument.Probe()
            Dim model As New Global.fmsl.EditorModel(Nothing, doc)

            model.OpenAdjustments()
            Assert.True(model.CanCloseImmediately())
            model.SetAdjustment(New Global.fmsl.EditorAdjustment(filter:=Global.fmsl.EditorColorFilter.Negative))
            Assert.True(model.HandleEscapePeel())
            Assert.False(model.Adjusting)
            Assert.False(doc.Changed)
            Assert.False(doc.CanUndo)
            Assert.True(model.CanCloseImmediately())

            model.OpenAdjustments()
            Assert.True(model.ApplyAdjustments())
            Assert.False(doc.CanUndo)
        End Using
    End Sub

    <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "editor")>
    Public Async Function Text_dialog_places_what_it_saves_and_nothing_on_cancel() As Task
        Using doc As Global.fmsl.EditorDocument = Global.fmsl.EditorDocument.Probe()
            Dim model As New Global.fmsl.EditorModel(Nothing, doc)
            model.SelectTool(Global.fmsl.EditorTool.Text)

            ' A cancelled dialog never runs its save.
            Dim session As New FakePageSession()
            Await model.PlaceTextAsync(session, New Point(40, 40))
            Assert.Equal(1, session.ShowCount)
            Assert.False(doc.Changed)

            session.OnShow = Async Function(dialog As DialogSpec)
                                 Dim editor As EditorDialog = DirectCast(dialog, EditorDialog)
                                 Dim draft As New DraftValues()
                                 draft.SetValue("text", "Hello")
                                 draft.SetValue("size", 48)
                                 Await editor.Save.Invoke(draft, CancellationToken.None)
                             End Function
            Await model.PlaceTextAsync(session, New Point(40, 40))
            Assert.Equal(1, doc.UndoCount)
            Assert.True(doc.Changed)
        End Using
    End Function

    <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "editor")>
    Public Sub Eraser_stroke_through_the_model_puts_the_picture_back()
        Using doc As Global.fmsl.EditorDocument = Global.fmsl.EditorDocument.Probe()
            Dim model As New Global.fmsl.EditorModel(Nothing, doc)
            Dim before As Color = doc.Bitmap.GetPixel(20, 10)
            Dim stroke As Point() = {New Point(10, 10), New Point(30, 10)}

            model.CommitBrush(stroke)
            Assert.NotEqual(before, doc.Bitmap.GetPixel(20, 10))

            model.SelectTool(Global.fmsl.EditorTool.Eraser)
            Assert.NotNull(model.EraserUnderlay())
            model.CommitErase(stroke)
            Assert.Equal(before, doc.Bitmap.GetPixel(20, 10))
            Assert.Equal(2, doc.UndoCount)
        End Using
    End Sub

    Private NotInheritable Class FakePageSession
        Implements IPageSession

        ''' <summary>What the person does while a dialog is up; Nothing leaves it untouched.</summary>
        Friend Property OnShow As Func(Of DialogSpec, Task)
        Friend Property NextAnswerId As String = "cancel"
        ''' <summary>Whether the person ticks the box of the next dialogs.</summary>
        Friend Property NextOptionChecked As Boolean
        Friend Property ShowCount As Integer
        Friend Property Closed As Boolean
        Friend Property ClosedResult As Object
        Friend Property LastStatusText As String
        Friend Property LastStatusTone As Tone = Tone.Neutral

        Public ReadOnly Property OwnerHandle As IntPtr Implements IPageSession.OwnerHandle
            Get
                Return IntPtr.Zero
            End Get
        End Property

        Public ReadOnly Property Cancel As CancellationToken Implements IPageSession.Cancel
            Get
                Return CancellationToken.None
            End Get
        End Property

        Public Function RefreshAsync() As Task Implements IPageSession.RefreshAsync
            Return Task.CompletedTask
        End Function

        Public Sub Notify(text As String, Optional tone As Tone = Tone.Neutral) Implements IPageSession.Notify
        End Sub

        Public Sub Navigate(pageId As String, Optional rowId As String = Nothing) Implements IPageSession.Navigate
        End Sub

        Public Sub OpenWindow(windowId As String, Optional pageId As String = Nothing) Implements IPageSession.OpenWindow
        End Sub

        Public Async Function ShowAsync(dialog As DialogSpec) As Task(Of DialogOutcome) Implements IPageSession.ShowAsync
            ShowCount += 1
            If OnShow IsNot Nothing Then Await OnShow.Invoke(dialog)
            Dim role As AnswerRole = AnswerRole.Cancel
            If dialog?.Answers IsNot Nothing Then
                Dim match = dialog.Answers.FirstOrDefault(Function(a) String.Equals(a.Id, NextAnswerId, StringComparison.Ordinal))
                If match IsNot Nothing Then role = match.Role
            End If
            Return New DialogOutcome(NextAnswerId, role, NextOptionChecked, Nothing, Nothing)
        End Function

        Public Function RunAsync(job As ProgressDialog) As Task(Of DialogOutcome) Implements IPageSession.RunAsync
            Return Task.FromResult(New DialogOutcome("close", AnswerRole.Cancel, False, Nothing, Nothing))
        End Function

        Public Sub CloseWindow(Optional result As Object = Nothing) Implements IPageSession.CloseWindow
            Closed = True
            ClosedResult = result
        End Sub

        Public Function RunInStatusAsync(caption As String, work As Func(Of IProgressSink, CancellationToken, Task)) As Task Implements IPageSession.RunInStatusAsync
            Return Task.CompletedTask
        End Function

        Public Sub SetTitleDetail(text As String) Implements IPageSession.SetTitleDetail
        End Sub

        Public Sub SetStatus(text As String, Optional tone As Tone = Tone.Neutral) Implements IPageSession.SetStatus
            LastStatusText = text
            LastStatusTone = tone
        End Sub

    End Class

End Class
