Option Strict On

Imports System.Globalization
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Controls.Primitives
Imports System.Windows.Media
Imports System.Windows.Media.Imaging
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Glyphs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Lists
Imports Sza.UiKit.Model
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

    <Fact>
    Public Sub ExtraWide_dialog_target_width_and_work_area_clamp_scale_cleanly()
        Dim m100 = KitMetrics.ForProfile(KitProfile.Compact, 1.0)
        Dim m150 = KitMetrics.ForProfile(KitProfile.Compact, 1.5)
        Dim m200 = KitMetrics.ForProfile(KitProfile.Compact, 2.0)

        Assert.Equal(920.0, KitDialog.TargetWidth(DialogWidth.ExtraWide, m100))
        Assert.Equal(1380.0, KitDialog.TargetWidth(DialogWidth.ExtraWide, m150))
        Assert.Equal(1840.0, KitDialog.TargetWidth(DialogWidth.ExtraWide, m200))

        Assert.Equal(920.0, KitDialog.ClampWidthToWorkArea(920.0, 1920.0))
        Assert.Equal(920.0, KitDialog.ClampWidthToWorkArea(920.0, 1280.0))
        Assert.Equal(864.0, KitDialog.ClampWidthToWorkArea(920.0, 960.0), 6)
        Assert.Equal(576.0, KitDialog.ClampWidthToWorkArea(920.0, 640.0), 6)
        Assert.Equal(920.0, KitDialog.ClampWidthToWorkArea(920.0, 0.0))
        Assert.Equal(920.0, KitDialog.ClampWidthToWorkArea(920.0, -100.0))
        Assert.Equal(920.0, KitDialog.ClampWidthToWorkArea(920.0, Double.NaN))
        Assert.Equal(920.0, KitDialog.ClampWidthToWorkArea(920.0, Double.PositiveInfinity))
    End Sub

    <Fact>
    Public Sub ExtraWide_candidate_picker_lets_body_fill_and_pins_answer_bar_with_many_rows()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim rows = Enumerable.Range(1, 40).Select(Function(i) $"cmd-{i:00}").ToArray()
                Dim list As New ListSpec(Of String)(
                    "fixture-many-commands",
                    Function(s) s,
                    Function(ct) Task.FromResult(Of IReadOnlyList(Of String))(rows)) With {
                    .Columns = {
                        New ListColumn(Of String)("cmd", "Command", Function(s) s) With {.Required = True, .Weight = 1},
                        New ListColumn(Of String)("desc", "What it does", Function(s) "Shows a drive's, folder's or file's size and free space") With {.Weight = 2},
                        New ListColumn(Of String)("target", "Works on", Function(s) "Drive, Folder, File") With {.Weight = 1},
                        New ListColumn(Of String)("safety", "Safety", Function(s) "Read-only") With {.Weight = 1}
                    }
                }
                Dim spec As New PickerDialog("fixture-extrawide-picker", "Choose a command", PickerKind.Candidates) With {
                    .Width = DialogWidth.ExtraWide,
                    .Candidates = list
                }
                Dim dlg = KitDialogs.Build(spec, host)
                dlg.Left = -20000
                dlg.Top = -20000
                dlg.ShowActivated = False
                dlg.Show()
                Try
                    ListTestHost.Pump(dlg.Dispatcher)
                    Dim view = Assert.IsType(Of PickerView)(dlg.View)
                    ListTestHost.WaitFor(view.CandidateList.RefreshAsync(), dlg.Dispatcher)
                    ListTestHost.Pump(dlg.Dispatcher)
                    dlg.UpdateLayout()

                    Dim root = Assert.IsAssignableFrom(Of FrameworkElement)(dlg.Content)
                    Dim bodyScroll = KitListBox.FindVisualChild(Of ScrollViewer)(root)
                    Assert.NotNull(bodyScroll)
                    Assert.Equal(ScrollBarVisibility.Disabled, bodyScroll.VerticalScrollBarVisibility)
                    Assert.InRange(dlg.Width, dlg.MinWidth, dlg.MaxWidth)
                    Assert.True(dlg.ActualHeight <= dlg.MaxHeight + 0.5, $"ActualHeight {dlg.ActualHeight} exceeded MaxHeight {dlg.MaxHeight}")
                    Dim barBottom = dlg.Bar.TranslatePoint(New Point(0, dlg.Bar.ActualHeight), root).Y
                    Assert.True(barBottom <= root.ActualHeight + 0.5, $"AnswerBar bottom {barBottom} exceeded client height {root.ActualHeight}")
                Finally
                    If dlg.IsLoaded Then dlg.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Long_candidate_picker_virtualizes_and_its_layout_settles()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim rows As IReadOnlyList(Of String) = Enumerable.Range(0, 300).Select(Function(i) "item-" & i).ToArray()
                Dim spec As New PickerDialog("fixture-long-picker", "Choose a window", PickerKind.Candidates) With {
                    .Candidates = New ListSpec(Of String)("pk.long", Function(s) s, Function(ct) Task.FromResult(rows)) With {
                        .Columns = {New ListColumn(Of String)("name", "Name", Function(s) s) With {.Required = True}}}}
                Dim dlg = KitDialogs.Build(spec, host)
                dlg.Left = -20000
                dlg.Top = -20000
                dlg.ShowActivated = False
                Dim passes As Integer = 0
                AddHandler dlg.LayoutUpdated, Sub(s, e)
                                                  passes += 1
                                                  ' An endless layout loop starves the dispatcher: end it here.
                                                  If passes > 500 Then Throw New InvalidOperationException("layout does not settle")
                                              End Sub
                dlg.Show()
                Try
                    ListTestHost.Pump(dlg.Dispatcher)
                    Dim view = Assert.IsType(Of PickerView)(dlg.View)
                    ListTestHost.WaitFor(view.CandidateList.RefreshAsync(), dlg.Dispatcher)
                    ListTestHost.Pump(dlg.Dispatcher)

                    Assert.InRange(view.CandidateList.RealizedRowCount(), 1, 100)
                Finally
                    If dlg.IsLoaded Then dlg.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Wizard_rail_wraps_long_step_captions_without_clipping_in_ltr_and_rtl()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim makeStep = Function(id As String, caption As String) As WizardStep
                                   Dim grp As New SettingGroup(id & "-g", "") With {
                                       .Collapsible = False,
                                       .Rows = New SettingBase() {New InfoSetting(id & "-info", "Info") With {.Value = Function() "Text"}}
                                   }
                                   Return New WizardStep(id, caption, New SettingGroup() {grp})
                               End Function

                For Each flowDir In New FlowDirection() {FlowDirection.LeftToRight, FlowDirection.RightToLeft}
                    Dim spec As New WizardDialog(
                        "fixture-wizard-rail-wrap",
                        "Welcome",
                        New WizardStep() {
                            makeStep("extra", "Дополнительные возможности"),
                            makeStep("security", "Sicherheitseinstellungen"),
                            makeStep("long", "Оченьдлинноесловодляпроверкипереноса")
                        },
                        Function(v, ct) Task.FromResult(DraftResult.Applied)) With {
                        .Draft = New DraftValues()
                    }
                    Dim dlg = KitDialogs.Build(spec, host)
                    dlg.FlowDirection = flowDir
                    dlg.Left = -20000
                    dlg.Top = -20000
                    dlg.ShowActivated = False
                    dlg.Show()
                    Try
                        ListTestHost.Pump(dlg.Dispatcher)
                        Dim view = Assert.IsType(Of WizardView)(dlg.View)
                        AssertWizardRailUnclipped(dlg, view, expectDoneAtIndex:=-1)

                        Dim tNext = dlg.PressAnswerForTestAsync("next")
                        ListTestHost.WaitFor(tNext, dlg.Dispatcher)
                        ListTestHost.Pump(dlg.Dispatcher)
                        Assert.Equal(1, view.CurrentStepIndex)
                        AssertWizardRailUnclipped(dlg, view, expectDoneAtIndex:=0)
                    Finally
                        If dlg.IsLoaded Then dlg.Close()
                    End Try
                Next
            End Sub)
    End Sub

    Private Shared Sub AssertWizardRailUnclipped(dlg As KitDialog, view As WizardView, expectDoneAtIndex As Integer)
        dlg.UpdateLayout()
        Dim root = Assert.IsType(Of Grid)(view.Content)
        Dim railBorder = Assert.IsType(Of Border)(root.Children(0))
        Dim railPanel = Assert.IsType(Of StackPanel)(railBorder.Child)
        Dim innerRailW As Double = railBorder.ActualWidth - railBorder.Padding.Left - railBorder.Padding.Right -
                                   railBorder.BorderThickness.Left - railBorder.BorderThickness.Right
        Assert.True(innerRailW > 0.0)
        Dim dpi As Double = VisualTreeHelper.GetDpi(dlg).PixelsPerDip

        For i As Integer = 0 To railPanel.Children.Count - 1
            Dim row = Assert.IsType(Of Grid)(railPanel.Children(i))
            Assert.Equal(2, row.ColumnDefinitions.Count)
            Assert.True(row.ColumnDefinitions(0).Width.IsAuto)
            Assert.True(row.ColumnDefinitions(1).Width.IsStar)

            Dim glyph As KitGlyph = row.Children.OfType(Of KitGlyph)().SingleOrDefault()
            Dim label As TextBlock = row.Children.OfType(Of TextBlock)().Single()
            Assert.Equal(TextWrapping.Wrap, label.TextWrapping)
            Assert.Equal(1, Grid.GetColumn(label))
            Assert.True(label.ActualWidth > 0.0)
            Assert.True(label.ActualWidth <= innerRailW + 0.5)

            If i = expectDoneAtIndex Then
                Assert.NotNull(glyph)
                Assert.Equal(0, Grid.GetColumn(glyph))
                Dim glyphRect As Rect = glyph.TransformToAncestor(row).TransformBounds(New Rect(0, 0, glyph.ActualWidth, glyph.ActualHeight))
                Dim labelRect As Rect = label.TransformToAncestor(row).TransformBounds(New Rect(0, 0, label.ActualWidth, label.ActualHeight))
                Assert.False(glyphRect.IntersectsWith(labelRect), $"glyph={glyphRect}, label={labelRect}, flow={dlg.FlowDirection}")
                Assert.True(glyphRect.Right <= labelRect.Left + 0.5, $"glyph={glyphRect} should precede label={labelRect} in row flow={dlg.FlowDirection}")
            Else
                Assert.Null(glyph)
            End If

            Dim clipGeo As Geometry = LayoutInformation.GetLayoutClip(label)
            If clipGeo IsNot Nothing AndAlso Not clipGeo.Bounds.IsEmpty Then
                Assert.True(clipGeo.Bounds.Width >= label.ActualWidth - 0.5)
                Assert.True(clipGeo.Bounds.Height >= label.ActualHeight - 0.5)
            End If

            Dim tf As New Typeface(label.FontFamily, label.FontStyle, label.FontWeight, label.FontStretch)
            Dim mode As TextFormattingMode = TextOptions.GetTextFormattingMode(label)
            Dim ft As New FormattedText(label.Text, CultureInfo.InvariantCulture, label.FlowDirection, tf, label.FontSize, Brushes.Black, Nothing, mode, dpi) With {
                .MaxTextWidth = Math.Max(1.0, label.ActualWidth - label.Padding.Left - label.Padding.Right + 0.5)
            }
            Dim innerH As Double = Math.Max(0.0, label.ActualHeight - label.Padding.Top - label.Padding.Bottom)
            Assert.True(ft.Height <= innerH + 0.5, $"Step '{label.Text}' wrapped height {ft.Height:0.#} exceeded ActualHeight {innerH:0.#}")
        Next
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
