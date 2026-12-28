Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model
Imports fmsl
Imports Ui.Tests.Fixtures
Imports Xunit

Namespace FilePanel

    ''' <summary>Slice 23-L: the recipient legend, the drop onto a chip and the window status line of window
    ''' <c>files</c>.</summary>
    <Collection("UiSerial")>
    Public Class FilePanelLegendFacts

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Sub Eleven_slot_chips_run_del_then_one_to_nine_and_zero_and_empty_slots_stay_drawn()
            Using SceneLanguage.Apply("ru")
                Dim ctx As ViewerPageContext = ViewerFixture.Context("default")
                Dim chips As KitChip() = FilePanelLegend.Chips(ctx)

                Assert.Equal({"slot.del", "slot.1", "slot.2", "slot.3", "slot.4", "slot.5", "slot.6", "slot.7", "slot.8", "slot.9",
                              "slot.0", "slot.edit"}, chips.Select(Function(c) c.Id).ToArray())
                Assert.Equal("DEL", chips(0).Key)
                Assert.Equal("0", chips(10).Key)
                Assert.Equal("", chips(3).Caption)
                Assert.Equal(Tone.Neutral, chips(3).Tone)
                Assert.NotNull(chips(3).Command)
            End Using
        End Sub

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Sub A_chip_tooltip_is_its_destination_and_the_reason_of_a_mark()
            Using SceneLanguage.Apply("ru")
                Dim ctx As ViewerPageContext = ViewerFixture.Context("default")
                Dim host = DirectCast(ctx.Files, FakeViewerFileHost)
                Dim chips As KitChip() = FilePanelLegend.Chips(ctx)

                Assert.Equal("Keep", chips(1).Caption)
                Assert.Equal(Tone.Neutral, chips(1).Tone)
                Assert.Equal(host.SlotDestination(1), chips(1).ToolTip)

                Dim reason As String = host.SlotVerdictOf(2).ReasonText
                Assert.Equal(Tone.Warning, chips(2).Tone)
                Assert.Equal(host.SlotDestination(2) & If(String.IsNullOrEmpty(reason), "", Environment.NewLine & reason), chips(2).ToolTip)
            End Using
        End Sub

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Sub The_probe_scenes_mark_every_unready_state_and_the_empty_one_hints_at_settings()
            Using SceneLanguage.Apply("ru")
                Dim ctx As ViewerPageContext = ViewerFixture.Context("default")
                Dim host = DirectCast(ctx.Files, FakeViewerFileHost)

                ctx.Panel.ApplyProbeScene("legend-states")
                Dim marked As String() = FilePanelLegend.Chips(ctx).Where(Function(c) c.Tone = Tone.Warning).Select(Function(c) c.Id).ToArray()
                Assert.Equal({"slot.3", "slot.4", "slot.5", "slot.6", "slot.9"}, marked)

                ctx.Panel.ApplyProbeScene("legend-empty")
                Dim chips As KitChip() = FilePanelLegend.Chips(ctx)
                Assert.Equal({"slot.del", "slot.hint", "slot.edit"}, chips.Select(Function(c) c.Id).ToArray())
                Assert.Null(chips(1).Command)
                chips(2).Command.Run.Invoke(New CommandContext(Nothing, Nothing, Nothing))
                Assert.Equal({FileSettingsTarget.Recipients}, host.OpenedSettings.ToArray())
            End Using
        End Sub

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Async Function A_click_moves_and_a_shift_click_copies() As Task
            Using SceneLanguage.Apply("ru")
                Dim ctx As ViewerPageContext = ViewerFixture.Context("default")
                Await SelectFirstRowAsync(ctx)
                Dim host = DirectCast(ctx.Files, FakeViewerFileHost)
                Dim chip As KitChip = FilePanelLegend.Chips(ctx)(1)
                Dim context As New CommandContext(Nothing, Nothing, Nothing)

                ctx.Panel.ShiftHeld = Function() False
                Await chip.Command.Run.Invoke(context)
                ctx.Panel.ShiftHeld = Function() True
                Await chip.Command.Run.Invoke(context)

                Assert.Equal({BatchIntent.MoveToSlot, BatchIntent.CopyToSlot}, host.BatchCalls.Select(Function(c) c.Item2).ToArray())
                Assert.All(host.BatchCalls, Sub(c) Assert.Equal(1, c.Item3))
            End Using
        End Function

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Async Function A_drop_on_a_slot_chip_moves_and_with_ctrl_copies() As Task
            Using SceneLanguage.Apply("ru")
                Dim ctx As ViewerPageContext = ViewerFixture.Context("default")
                Dim host = DirectCast(ctx.Files, FakeViewerFileHost)
                Dim pane As PaneModel = ctx.Panel.PaneA
                Dim rows As IReadOnlyList(Of PanelFileRow) = Await pane.LoadAsync(CancellationToken.None)
                Dim data As System.Windows.IDataObject = ctx.Panel.BeginDrag(pane, New PanelFileRow() {rows(0), rows(1)})

                Assert.Null(ctx.Panel.ChipDrop("slot.del", data))
                Assert.Null(ctx.Panel.ChipDrop("slot.edit", data))
                Assert.Null(ctx.Panel.ChipDrop("slot.3", data))
                Assert.Null(ctx.Panel.ChipDrop("slot.1", New System.Windows.DataObject(System.Windows.DataFormats.FileDrop, New String() {rows(0).Path})))

                Await ctx.Panel.ChipDrop("slot.1", data).Run.Invoke()
                ctx.Panel.DropKeyStates = System.Windows.DragDropKeyStates.ControlKey
                Await ctx.Panel.ChipDrop("slot.2", data).Run.Invoke()

                Assert.Equal({BatchIntent.MoveToSlot, BatchIntent.CopyToSlot}, host.BatchCalls.Select(Function(c) c.Item2).ToArray())
                Assert.Equal({1, 2}, host.BatchCalls.Select(Function(c) c.Item3).ToArray())
                Assert.Equal(2, host.BatchCalls(0).Item1.Count)
            End Using
        End Function

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Async Function A_run_shows_its_progress_stops_on_cancel_and_ends_in_a_clickable_report() As Task
            Using SceneLanguage.Apply("ru")
                Dim ctx As ViewerPageContext = ViewerFixture.Context("default")
                Await SelectFirstRowAsync(ctx)
                Dim host = DirectCast(ctx.Files, FakeViewerFileHost)
                Dim session As New FixtureSession()
                ctx.Panel.Attach(session)
                host.Running = True

                Await ctx.Panel.RunSlotAsync(ctx.Panel.PaneA, 1, False, session)
                Assert.Equal({Localization.T("Переместить")}, session.StatusJobs.ToArray())

                host.RaiseProgress(New BatchProgressEventArgs(2, 5, "IMG_0002.jpg", 0, 0))
                Dim line As StatusLine = ctx.Panel.Status()
                Assert.Equal(Localization.TF("Файл {0} из {1}: {2}", 2, 5, "IMG_0002.jpg"), line.Text)
                Assert.Equal(0.4, line.Fraction.Value, 3)
                Assert.NotNull(line.Command)
                Assert.Same(line.Command, ctx.Panel.Status().Command)

                Await line.Command.Run.Invoke(New CommandContext(Nothing, Nothing, Nothing))
                Assert.Equal(1, host.CancelCalls)
                Assert.Equal(Localization.T("Остановка.. текущий файл будет доделан"), ctx.Panel.Status().Text)
                Assert.Null(ctx.Panel.Status().Command)

                Dim report As New BatchReport With {.Kind = BatchRunKind.Move}
                report.Results.Add(New BatchItemResult With {.Path = "D:\Photos\2026\IMG_0001.jpg", .State = BatchItemState.Failed})
                host.RaiseCompleted(report)

                line = ctx.Panel.Status()
                Assert.Equal(PanelReportLine.Compose(report), line.Text)
                Assert.Equal(Tone.Warning, line.Tone)
                Assert.NotNull(line.Command)
                Await line.Command.Run.Invoke(New CommandContext(Nothing, Nothing, Nothing))
                Assert.Same(report, Assert.Single(host.ShownReports))
            End Using
        End Function

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Sub Failed_manager_batch_report_stays_above_offline_source_reread_and_exchange_stop()
            FilePanelThreadFacts.InPaneView(
                Sub(ctx As ViewerPageContext, view As FilePanelPaneView, win As System.Windows.Window, folder As String)
                    Dim host = DirectCast(ctx.Files, FakeViewerFileHost)
                    Dim session As New FixtureSession()
                    ctx.Panel.Attach(session)

                    Dim descriptor As New ResourceDescriptor With {
                        .Id = "phone", .DisplayName = "Phone", .Kind = ResourceKind.Sftp, .RootPath = "/root",
                        .Origin = ResourceOrigin.Exchange, .ExchangeEntryId = "entry", .ExchangeDeviceId = "device", .ExchangeResourceId = "resource"
                    }
                    Dim place As ManagerPlace = ManagerPlace.ForResource(descriptor)
                    Dim location As ManagerLocation = ManagerLocation.AtRoot(place)
                    Dim provider As New ManagerFakeProvider()
                    provider.PutFile("/root/big_2400mb.mp4")

                    ctx.Panel.ResourceSource = Function() New List(Of ResourceDescriptor) From {descriptor}
                    ctx.Panel.PlaceOpener = Function(p, cancel) ManagerOpenResult.Ok(provider)

                    Dim pane As PaneModel = view.Pane
                    ListTestHost.WaitFor(pane.NavigateAsync(ManagerIntent.Go, location), win.Dispatcher)
                    Assert.Equal(1, pane.ListModel.Rows.Count)

                    host.Running = True
                    host.RaiseLocationChanged(location)
                    Assert.True(pane.RereadPending)
                    provider.FailedTree = "/root"

                    Dim report As New BatchReport With {.Kind = BatchRunKind.Manager}
                    report.Results.Add(New BatchItemResult With {
                        .Path = "/root/big_2400mb.mp4",
                        .State = BatchItemState.Failed,
                        .Detail = Localization.T("Нет связи с ресурсом")
                    })
                    host.RaiseCompleted(report)

                    Dim clock As System.Diagnostics.Stopwatch = System.Diagnostics.Stopwatch.StartNew()
                    While Not ctx.Panel.IsPlaceFailed(place.Id) OrElse pane.IsListingBusy
                        Assert.True(clock.ElapsedMilliseconds < 4000, "offline reread did not finish in time")
                        ListTestHost.Pump(win.Dispatcher)
                        Thread.Sleep(10)
                    End While

                    Dim offlineText As String = FilePanelController.ExchangeStateText(ManagerExchangeAvailability.Offline)
                    pane.StopForState(offlineText)

                    Dim line As StatusLine = ctx.Panel.Status()
                    Assert.Equal(PanelReportLine.Compose(report), line.Text)
                    Assert.Contains("big_2400mb.mp4", line.Text)
                    Assert.Equal(Tone.Warning, line.Tone)
                    Assert.Same(ctx.Panel.ReportCommand, line.Command)
                    ListTestHost.WaitFor(line.Command.Run.Invoke(New CommandContext(Nothing, Nothing, Nothing)), win.Dispatcher)
                    Assert.Same(report, Assert.Single(host.ShownReports))
                    Assert.Contains(offlineText, FilePanelStatus.Pane(pane))

                    ListTestHost.WaitFor(pane.ReturnToTriageAsync(), win.Dispatcher)
                    Assert.Null(ctx.Panel.LastReport)
                End Sub)
        End Sub

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Async Function Operation_progress_shows_file_name_bytes_share_and_speed_when_total_bytes_known() As Task
            Using SceneLanguage.Apply("ru")
                Dim ctx As ViewerPageContext = ViewerFixture.Context("default")
                Await SelectFirstRowAsync(ctx)
                Dim host = DirectCast(ctx.Files, FakeViewerFileHost)
                Dim session As New FixtureSession()
                ctx.Panel.Attach(session)
                host.Running = True

                Await ctx.Panel.RunSlotAsync(ctx.Panel.PaneA, 1, True, session)
                host.RaiseProgress(New BatchProgressEventArgs(1, 1, "big_2400mb.mp4", 338690048L, 2576980377L, 16934502.0))

                Dim line As StatusLine = ctx.Panel.Status()
                Assert.Contains("big_2400mb.mp4", line.Text)
                Assert.Contains("323.0 МБ / 2.4 ГБ", line.Text)
                Assert.Contains("13%", line.Text)
                Assert.Contains("16.1 МБ/с", line.Text)
                Assert.Equal(0.131, line.Fraction.Value, 2)
            End Using
        End Function

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Async Function A_moved_file_leaves_the_viewer_list_and_an_undo_reads_the_list_again() As Task
            Dim ctx As ViewerPageContext = ViewerFixture.Context("default")
            Await SelectFirstRowAsync(ctx)
            Dim host = DirectCast(ctx.Files, FakeViewerFileHost)
            ctx.Panel.Attach(New FixtureSession())
            Dim pane As PaneModel = ctx.Panel.PaneA
            Dim total As Integer = pane.ListModel.Rows.Count
            Dim moved As String = pane.ListModel.Rows(0).Path

            host.RaiseItemDone(New BatchItemResult With {.Path = moved, .State = BatchItemState.Done,
                .Op = New BatchOp With {.Kind = FileOpKind.Move, .Source = moved}})
            Assert.Equal(total - 1, pane.ListModel.Rows.Count)
            Assert.Empty(pane.SelectedTriagePaths())

            host.RaiseCompleted(New BatchReport With {.Kind = BatchRunKind.Undo})
            Assert.Equal(total, pane.ListModel.Rows.Count)
        End Function

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Async Function A_pane_line_counts_the_selection_and_its_size() As Task
            Using SceneLanguage.Apply("ru")
                Dim ctx As ViewerPageContext = ViewerFixture.Context("default")
                Await SelectFirstRowAsync(ctx)
                Dim pane As PaneModel = ctx.Panel.PaneA

                Assert.Equal(Localization.TF("Выбрано: {0} из {1}", 1, pane.ListModel.Rows.Count) & " - " & PanelText.FormatSize(2450120L),
                             FilePanelStatus.Pane(pane))
            End Using
        End Function

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Sub Pane_line_omits_failure_text_already_shown_in_window_banner()
            FilePanelThreadFacts.InPaneView(
                Sub(ctx As ViewerPageContext, view As FilePanelPaneView, win As System.Windows.Window, folder As String)
                    Dim session As New FixtureSession()
                    ctx.Panel.Attach(session)
                    Dim descriptor As New ResourceDescriptor With {
                        .Id = "nas", .DisplayName = "NAS", .Kind = ResourceKind.Sftp, .RootPath = "/root"
                    }
                    Dim place As ManagerPlace = ManagerPlace.ForResource(descriptor)
                    Dim provider As New ManagerFakeProvider()
                    provider.FailedTree = "/root"
                    ctx.Panel.ResourceSource = Function() New List(Of ResourceDescriptor) From {descriptor}
                    ctx.Panel.PlaceOpener = Function(p, cancel) ManagerOpenResult.Ok(provider)

                    Dim pane As PaneModel = view.Pane
                    Dim pushed As String = ""
                    pane.BindStatus(Sub(text) pushed = If(text, ""))
                    ListTestHost.WaitFor(pane.NavigateAsync(ManagerIntent.Go, ManagerLocation.AtRoot(place)), win.Dispatcher)

                    Dim errText As String = pane.PlaceFailureText
                    Assert.False(String.IsNullOrEmpty(errText))
                    Assert.Equal(errText, ctx.Panel.Status().Text)
                    Assert.Equal(Tone.Warning, ctx.Panel.Status().Tone)
                    Assert.DoesNotContain(errText, FilePanelStatus.Pane(pane), StringComparison.Ordinal)
                    Assert.DoesNotContain(errText, pushed, StringComparison.Ordinal)

                    ctx.Panel.ClearStatus()
                    Assert.Contains(errText, FilePanelStatus.Pane(pane), StringComparison.Ordinal)
                    Assert.Contains(errText, pushed, StringComparison.Ordinal)
                End Sub)
        End Sub

        Private Shared Async Function SelectFirstRowAsync(ctx As ViewerPageContext) As Task
            Dim pane As PaneModel = ctx.Panel.PaneA
            Dim rows As IReadOnlyList(Of PanelFileRow) = Await pane.LoadAsync(CancellationToken.None)
            ctx.Panel.OnSelectionChanged(pane, {rows(0).Identity}, {CObj(rows(0))})
        End Function

    End Class

End Namespace
