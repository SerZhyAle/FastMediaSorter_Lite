Option Strict On

Imports System.Threading.Tasks
Imports System.Windows.Controls
Imports System.Windows.Media
Imports System.Windows.Media.Imaging
Imports Fms.UiKit.Dialogs
Imports Fms.UiKit.Lists
Imports Fms.UiKit.Model
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class PickerWizardFacts

    <Fact>
    Public Sub Path_picker_refuses_empty_fills_known_place_and_returns_picked()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim dlg = KitDialogs.Build(DialogFixtures.PickFolder(), host)
                dlg.Left = -20000
                dlg.Top = -20000
                dlg.ShowActivated = False
                dlg.Show()
                Try
                    ListTestHost.Pump(dlg.Dispatcher)
                    Dim view = Assert.IsType(Of PickerView)(dlg.View)

                    view.PathBox.Text = ""
                    Dim emptyRes = dlg.PressAnswerForTestAsync("ok")
                    ListTestHost.WaitFor(emptyRes, dlg.Dispatcher)
                    Assert.Null(emptyRes.Result)
                    Assert.Equal("Укажите путь к папке.", view.ErrorMessage)

                    view.SelectKnownPlaceForTest("D:\Фото\Архив")
                    Assert.Equal("D:\Фото\Архив", view.PathBox.Text)

                    Dim okRes = dlg.PressAnswerForTestAsync("ok")
                    ListTestHost.WaitFor(okRes, dlg.Dispatcher)
                    Assert.NotNull(okRes.Result)
                    Assert.True(okRes.Result.IsAffirmative)
                    Assert.Equal("D:\Фото\Архив", okRes.Result.Picked)
                Finally
                    If dlg.IsLoaded Then dlg.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Candidate_picker_disables_ok_without_selection_and_accepts_selection()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim dlg = KitDialogs.Build(DialogFixtures.PickDevice(), host)
                dlg.Left = -20000
                dlg.Top = -20000
                dlg.ShowActivated = False
                dlg.Show()
                Try
                    ListTestHost.Pump(dlg.Dispatcher)
                    Dim view = Assert.IsType(Of PickerView)(dlg.View)
                    ListTestHost.WaitFor(view.CandidateList.RefreshAsync(), dlg.Dispatcher)
                    ListTestHost.Pump(dlg.Dispatcher)

                    Dim okBtn = dlg.Bar.ButtonFor("ok")
                    Assert.NotNull(okBtn)
                    Assert.False(okBtn.IsEnabled)

                    view.CandidateList.Selection.Select({"dev-2"})
                    ListTestHost.Pump(dlg.Dispatcher)
                    Assert.True(okBtn.IsEnabled)

                    Dim okRes = dlg.PressAnswerForTestAsync("ok")
                    ListTestHost.WaitFor(okRes, dlg.Dispatcher)
                    Assert.NotNull(okRes.Result)
                    Assert.Equal("dev-2", okRes.Result.Picked)
                Finally
                    If dlg.IsLoaded Then dlg.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Wizard_enforces_back_skip_refusal_and_shared_draft()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim step2LeaveCalled As Boolean = False
                Dim finishedDraft As DraftValues = Nothing
                Dim spec = DialogFixtures.SetupWizard(failStep3Once:=True)
                spec.Steps(1).Leave = Function(v, ct)
                                          step2LeaveCalled = True
                                          Return Task.FromResult(DraftResult.Applied)
                                      End Function
                Dim baseFinish = spec.Finish
                Dim wrappedSpec As New WizardDialog(
                    spec.Id, spec.Title, spec.Steps,
                    Function(v, ct)
                        finishedDraft = v
                        Return baseFinish.Invoke(v, ct)
                    End Function) With {
                    .FinishCaption = spec.FinishCaption,
                    .Draft = spec.Draft
                }

                Dim dlg = KitDialogs.Build(wrappedSpec, host)
                dlg.Left = -20000
                dlg.Top = -20000
                dlg.ShowActivated = False
                dlg.Show()
                Try
                    ListTestHost.Pump(dlg.Dispatcher)
                    Dim view = Assert.IsType(Of WizardView)(dlg.View)

                    ' Step 0 has no Back
                    Assert.Null(dlg.Bar.ButtonFor("back"))
                    Assert.NotNull(dlg.Bar.ButtonFor("next"))

                    ' Advance step 0 -> step 1
                    Dim t1 = dlg.PressAnswerForTestAsync("next")
                    ListTestHost.WaitFor(t1, dlg.Dispatcher)
                    Assert.Null(t1.Result)
                    Assert.Equal(1, view.CurrentStepIndex)

                    ' Step 1 is skippable: Skip advances without Leave
                    Assert.NotNull(dlg.Bar.ButtonFor("skip"))
                    Assert.NotNull(dlg.Bar.ButtonFor("back"))
                    Dim t2 = dlg.PressAnswerForTestAsync("skip")
                    ListTestHost.WaitFor(t2, dlg.Dispatcher)
                    Assert.Null(t2.Result)
                    Assert.Equal(2, view.CurrentStepIndex)
                    Assert.False(step2LeaveCalled)

                    ' Step 2 refuses once on Finish
                    Dim t3 = dlg.PressAnswerForTestAsync("finish")
                    ListTestHost.WaitFor(t3, dlg.Dispatcher)
                    Assert.Null(t3.Result)
                    Assert.Equal(2, view.CurrentStepIndex)
                    Assert.Equal("Папка временно недоступна.", dlg.LineText)

                    ' Second Finish succeeds with shared draft holding rows from step 1 and step 3
                    Dim t4 = dlg.PressAnswerForTestAsync("finish")
                    ListTestHost.WaitFor(t4, dlg.Dispatcher)
                    Assert.NotNull(t4.Result)
                    Assert.True(t4.Result.IsAffirmative)
                    Assert.NotNull(finishedDraft)
                    Assert.Equal("Домашний сервер", t4.Result.Values.Get(Of String)("server-name"))
                    Assert.Equal("D:\Общая", t4.Result.Values.Get(Of String)("share-folder"))
                Finally
                    If dlg.IsLoaded Then dlg.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub LivePreview_picker_starts_on_open_updates_frame_and_completes_with_picked_text()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim started As Integer = 0
                Dim disposed As Integer = 0
                Dim capturedSink As ILivePreviewSink = Nothing

                Dim spec As New PickerDialog("fixture-live-preview", "Camera scan", PickerKind.LivePreview) With {
                    .StatusText = "Point the camera",
                    .PreviewName = "Camera preview",
                    .StartPreview = Function(sink)
                                        started += 1
                                        capturedSink = sink
                                        Return New CallbackDisposable(Sub() disposed += 1)
                                    End Function
                }

                ' Probe body build never starts the live source.
                Dim probeBody = KitDialogs.BuildBody(spec, host)
                Assert.NotNull(probeBody)
                Assert.Equal(0, started)

                Dim dlg = KitDialogs.Build(spec, host)
                dlg.Left = -20000
                dlg.Top = -20000
                dlg.ShowActivated = False
                dlg.Show()
                Try
                    ListTestHost.Pump(dlg.Dispatcher)
                    Dim view = Assert.IsType(Of PickerView)(dlg.View)
                    Assert.Equal(1, started)
                    Assert.NotNull(capturedSink)
                    Assert.Single(view.Answers)
                    Assert.Equal("cancel", view.Answers(0).Id)
                    Assert.True(view.Answers(0).IsDefault)
                    Assert.Equal("Point the camera", view.LiveStatusText)

                    Dim pixels As Byte() = {0, 0, 0, 255, 255, 255, 255, 255, 255, 255, 255, 255, 0, 0, 0, 255}
                    Dim bmp = BitmapSource.Create(2, 2, 96, 96, PixelFormats.Bgr32, Nothing, pixels, 8)
                    bmp.Freeze()
                    capturedSink.SetFrame(bmp)
                    capturedSink.SetStatus("Code received", Tone.Ok)
                    ListTestHost.Pump(dlg.Dispatcher)
                    Assert.Same(bmp, view.LiveImage.Source)
                    Assert.Equal("Code received", view.LiveStatusText)

                    capturedSink.Complete("fms://decoded-code")
                    ListTestHost.Pump(dlg.Dispatcher)
                    Assert.False(dlg.IsLoaded)
                    Assert.NotNull(dlg.Outcome)
                    Assert.True(dlg.Outcome.IsAffirmative)
                    Assert.Equal("fms://decoded-code", dlg.Outcome.Picked)
                    Assert.Equal(1, disposed)
                    Assert.Null(view.LiveImage.Source)
                Finally
                    If dlg.IsLoaded Then dlg.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub LivePreview_picker_cancel_disposes_preview_and_returns_cancel()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim disposed As Integer = 0
                Dim spec As New PickerDialog("fixture-live-cancel", "Camera scan", PickerKind.LivePreview) With {
                    .StatusText = "Point the camera",
                    .StartPreview = Function(sink) New CallbackDisposable(Sub() disposed += 1)
                }

                Dim dlg = KitDialogs.Build(spec, host)
                dlg.Left = -20000
                dlg.Top = -20000
                dlg.ShowActivated = False
                dlg.Show()
                Try
                    ListTestHost.Pump(dlg.Dispatcher)
                    Dim t = dlg.PressAnswerForTestAsync("cancel")
                    ListTestHost.WaitFor(t, dlg.Dispatcher)
                    Assert.NotNull(t.Result)
                    Assert.False(t.Result.IsAffirmative)
                    Assert.Equal(AnswerRole.Cancel, t.Result.Role)
                    Assert.Equal(1, disposed)
                Finally
                    If dlg.IsLoaded Then dlg.Close()
                End Try
            End Sub)
    End Sub

    Private NotInheritable Class CallbackDisposable
        Implements IDisposable

        Private ReadOnly _onDispose As Action

        Friend Sub New(onDispose As Action)
            _onDispose = onDispose
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            _onDispose?.Invoke()
        End Sub
    End Class

End Class
