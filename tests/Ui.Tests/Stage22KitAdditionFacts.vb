Option Strict On

Imports System.Threading.Tasks
Imports Fms.UiKit.Dialogs
Imports Fms.UiKit.Model
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class Stage22KitAdditionFacts

    <Fact>
    Public Sub Defaults_keep_the_04_behaviour()
        Dim ans As New DialogAnswer("ok", "OK", AnswerRole.Affirmative)
        Assert.True(ans.Enabled)
        Assert.Null(ans.OnPress)

        Dim q As New QuestionDialog("q.sample", "Title", "Body")
        Assert.True(q.Modal)
        Assert.Null(q.AcceptCaption)

        Dim info As New InfoSetting("i.sample", "Caption")
        Assert.False(info.Monospace)

        Dim secret As New SecretDialog("s.sample", "Title", "Subject", Function(v, ct) Task.FromResult(Of String)(Nothing))
        Assert.Null(secret.InitialMessage)
        Assert.Null(secret.EmptyNotice)
    End Sub

    <Fact>
    Public Sub An_answer_with_OnPress_is_never_the_closing_cancel()
        Dim bad As DialogAnswer() = {
            New DialogAnswer("cancel", "Cancel", AnswerRole.Cancel) With {.OnPress = Sub() Return}
        }
        Dim issues = AnswerRules.Problems(bad)
        Assert.NotEmpty(issues)
    End Sub

    <Fact>
    Public Sub A_destructive_answer_is_never_default_even_when_disabled_answers_exist()
        Dim answers As DialogAnswer() = {
            New DialogAnswer("send", "Send", AnswerRole.Affirmative) With {.Enabled = False},
            New DialogAnswer("delete", "Delete", AnswerRole.Destructive),
            New DialogAnswer("cancel", "Cancel", AnswerRole.Cancel)
        }
        Assert.Equal(2, AnswerRules.DefaultIndex(answers))

        Dim noSafe As DialogAnswer() = {
            New DialogAnswer("send", "Send", AnswerRole.Affirmative) With {.Enabled = False},
            New DialogAnswer("delete", "Delete", AnswerRole.Destructive)
        }
        Assert.Equal(-1, AnswerRules.DefaultIndex(noSafe))
    End Sub

    <Fact>
    Public Sub AcceptCaption_overrides_default_affirmative_caption()
        Dim spec As New SecretDialog("s.connect", "Title", "Subject", Function(v, ct) Task.FromResult(Of String)(Nothing)) With {
            .AcceptCaption = "Connect"
        }
        Dim defaults = AnswerRules.Defaults(spec, Nothing)
        Assert.Equal(2, defaults.Length)
        Assert.Equal("Connect", defaults(1).Caption)
    End Sub

    <Fact>
    Public Sub OnPress_runs_and_keeps_dialog_open_and_disabled_answer_is_disabled()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim pressed As Integer = 0
                Dim spec As New QuestionDialog("q.onpress-test", "Title", "Body") With {
                    .Answers = {
                        New DialogAnswer("open", "Open", AnswerRole.Other) With {.OnPress = Sub() pressed += 1, .IsDefault = True},
                        New DialogAnswer("cancel", "Cancel", AnswerRole.Cancel),
                        New DialogAnswer("send", "Send", AnswerRole.Affirmative) With {.Enabled = False}
                    }
                }
                Dim dlg = KitDialogs.Build(spec, host)
                dlg.Left = -20000
                dlg.Top = -20000
                dlg.ShowActivated = False
                dlg.Show()
                Try
                    Assert.False(dlg.Bar.ButtonFor("send").IsEnabled)
                    Assert.Same(dlg.Bar.ButtonFor("open"), dlg.Bar.DefaultButton)

                    Dim openTask = dlg.PressAnswerForTestAsync("open")
                    ListTestHost.WaitFor(openTask, dlg.Dispatcher)
                    Assert.Equal(1, pressed)
                    Assert.Null(openTask.Result)
                    Assert.True(dlg.IsLoaded)
                    Assert.False(dlg.Bar.ButtonFor("send").IsEnabled)
                Finally
                    If dlg.IsLoaded Then dlg.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Secret_initial_message_and_empty_notice_behave_as_specified()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim accepted As String = Nothing
                Dim spec As New SecretDialog("s.empty-test", "Title", "Subject",
                                             Function(secret, ct)
                                                 accepted = secret
                                                 Return Task.FromResult(Of String)(Nothing)
                                             End Function) With {
                    .InitialMessage = "Retry message",
                    .EmptyNotice = "Empty password warning",
                    .AcceptCaption = "Open"
                }
                Dim dlg = KitDialogs.Build(spec, host)
                dlg.Left = -20000
                dlg.Top = -20000
                dlg.ShowActivated = False
                dlg.Show()
                Try
                    Dim view = Assert.IsType(Of SecretView)(dlg.View)
                    Assert.Equal("Retry message", view.ErrorMessage)

                    ' First press with empty secret shows EmptyNotice and does not accept
                    Dim first = dlg.PressAnswerForTestAsync("ok")
                    ListTestHost.WaitFor(first, dlg.Dispatcher)
                    Assert.Null(first.Result)
                    Assert.Null(accepted)
                    Assert.Equal("Empty password warning", view.ErrorMessage)

                    ' Typing clears the empty notice and resets the confirmation latch
                    view.SecretBox.Password = "x"
                    Assert.Equal("", view.ErrorMessage)
                    view.SecretBox.Password = ""

                    ' Pressing again after clearing triggers the notice once more, then second press accepts
                    Dim again = dlg.PressAnswerForTestAsync("ok")
                    ListTestHost.WaitFor(again, dlg.Dispatcher)
                    Assert.Null(again.Result)
                    Assert.Equal("Empty password warning", view.ErrorMessage)

                    Dim second = dlg.PressAnswerForTestAsync("ok")
                    ListTestHost.WaitFor(second, dlg.Dispatcher)
                    Assert.NotNull(second.Result)
                    Assert.True(second.Result.IsAffirmative)
                    Assert.Equal("", accepted)
                Finally
                    If dlg.IsLoaded Then dlg.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub KitSwitch_accepts_dotted_dialog_ids()
        Dim parsed = Global.fmsl.KitSwitch.Parse("q.video-replace, q.send-logs, resource-password")
        Assert.Contains("q.video-replace", parsed)
        Assert.Contains("q.send-logs", parsed)
        Assert.Contains("resource-password", parsed)
    End Sub

    <Fact>
    Public Sub SaveCaptionFor_updates_affirmative_button_when_draft_changes()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim draft As New DraftValues()
                Dim group As New SettingGroup("g", "") With {
                    .Collapsible = False,
                    .Rows = New SettingBase() {
                        New TextSetting("mode", "Mode") With {.Read = Function() "connect"}}}
                Dim spec As New EditorDialog("ed.caption-test", "Title", New SettingGroup() {group},
                                             Function(v, ct) Task.FromResult(DraftResult.Applied)) With {
                    .Draft = draft,
                    .SaveCaption = "Connect",
                    .SaveCaptionFor = Function(v) If(String.Equals(v.Get(Of String)("mode"), "register", StringComparison.Ordinal), "Register", "Connect")}
                Dim dlg = KitDialogs.Build(spec, host)
                dlg.Left = -20000
                dlg.Top = -20000
                dlg.ShowActivated = False
                dlg.Show()
                Try
                    Assert.Equal("Connect", dlg.Bar.Answers.First(Function(a) a.Role = AnswerRole.Affirmative).Caption)
                    draft.SetValue("mode", "register")
                    Assert.Equal("Register", dlg.Bar.Answers.First(Function(a) a.Role = AnswerRole.Affirmative).Caption)
                Finally
                    If dlg.IsLoaded Then dlg.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub HeaderMark_draws_header_band_and_resolves_exchange_mark_glyph()
        Sta.Run(
            Sub()
                Dim host = FixtureHost.ForViewer()
                Dim catalog As New Fms.UiKit.Glyphs.GlyphCatalog(host)
                Assert.True(catalog.Exists("exchange-mark"))

                Dim group As New SettingGroup("g", "") With {
                    .Collapsible = False,
                    .Rows = New SettingBase() {New InfoSetting("i", "") With {.Value = Function() "body"}}}
                Dim spec As New EditorDialog("ed.mark-test", "Exchange Dialog", New SettingGroup() {group},
                                             Function(v, ct) Task.FromResult(DraftResult.Applied)) With {
                    .HeaderMark = "exchange-mark"}
                Dim body = KitDialogs.BuildBody(spec, host)
                Dim root = Assert.IsType(Of System.Windows.Controls.Grid)(body)
                Assert.Equal(4, root.RowDefinitions.Count)
            End Sub)
    End Sub

    <Fact>
    Public Sub Consent_notice_builds_with_zero_timeout_and_two_commands()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim ticks As Integer = 0
                Dim spec As New NoticeSpec("consent.tick", NoticeKind.Consent,
                                           Function()
                                               ticks += 1
                                               Return "Countdown " & ticks.ToString()
                                           End Function) With {
                    .Timeout = TimeSpan.Zero,
                    .Commands = {
                        New KitCommand("allow", "Allow", Function(c) Task.CompletedTask),
                        New KitCommand("decline", "Decline", Function(c) Task.CompletedTask)}}
                Using notice = KitNotices.Build(spec, host)
                    Assert.True(ticks >= 1)
                    Dim before As Integer = ticks
                    notice.RefreshText()
                    Assert.True(ticks > before)
                End Using
            End Sub)
    End Sub

    <Fact>
    Public Sub Progress_committed_disables_cancel_and_renders_subject()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim committedReady As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
                Dim finishGate As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
                Dim spec As New ProgressDialog("p.commit-test", "Title",
                    Async Function(sink, ct)
                        sink.Report(0.5, "Half")
                        sink.Committed()
                        committedReady.TrySetResult(True)
                        Await finishGate.Task
                        Return JobResult.Done(Nothing)
                    End Function) With {.Subject = "Installing component"}
                Dim dlg = KitDialogs.Build(spec, host)
                dlg.Left = -20000
                dlg.Top = -20000
                dlg.ShowActivated = False
                dlg.Show()
                Try
                    ListTestHost.WaitFor(committedReady.Task, dlg.Dispatcher)
                    ' Pump dispatcher so Committed event updates the answer bar.
                    dlg.Dispatcher.Invoke(Sub() Return, System.Windows.Threading.DispatcherPriority.Background)
                    Dim view = Assert.IsType(Of ProgressView)(dlg.View)
                    Assert.True(view.IsCommitted)
                    Assert.False(dlg.Bar.ButtonFor("cancel").IsEnabled)
                Finally
                    finishGate.TrySetResult(True)
                    If dlg.IsLoaded Then dlg.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Picker_extra_answer_closes_without_selection()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim spec As New PickerDialog("pk.extra-test", "Pick", PickerKind.Candidates) With {
                    .Candidates = New ListSpec(Of String)("pk.rows", Function(s) s,
                        Function(ct) Task.FromResult(Of IReadOnlyList(Of String))({"a", "b"})) With {
                        .Columns = {New ListColumn(Of String)("name", "Name", Function(s) s) With {.Required = True}}},
                    .ExtraAnswer = New DialogAnswer("auto", "Auto", AnswerRole.Other)}
                Dim dlg = KitDialogs.Build(spec, host)
                dlg.Left = -20000
                dlg.Top = -20000
                dlg.ShowActivated = False
                dlg.Show()
                Try
                    Dim press = dlg.PressAnswerForTestAsync("auto")
                    ListTestHost.WaitFor(press, dlg.Dispatcher)
                    Assert.NotNull(press.Result)
                    Assert.Equal("auto", press.Result.AnswerId)
                Finally
                    If dlg.IsLoaded Then dlg.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Report_source_streams_sections_and_commands_run()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim ran As Boolean = False
                Dim spec As New ReportDialog("rp.source-test", "Report", "Summary") With {
                    .Modal = False,
                    .LoadingText = "Loading..",
                    .Source = Function(sink, ct)
                                  sink.Add(New ReportSection("File", {New ReportLine("Name", "a.jpg")}))
                                  Return Task.CompletedTask
                              End Function,
                    .Commands = {New KitCommand("act", "Action",
                        Function(ctx)
                            ran = True
                            Return Task.CompletedTask
                        End Function)}}
                Dim dlg = KitDialogs.Build(spec, host)
                dlg.Left = -20000
                dlg.Top = -20000
                dlg.ShowActivated = False
                dlg.Show()
                Try
                    dlg.Dispatcher.Invoke(Sub() Return, System.Windows.Threading.DispatcherPriority.Background)
                    Dim view = Assert.IsType(Of ReportView)(dlg.View)
                    Assert.True(view.SectionsCount >= 1)
                    Assert.Single(view.LeadingCommands)
                    Dim btn = Assert.IsType(Of System.Windows.Controls.Button)(view.LeadingCommands(0))
                    btn.RaiseEvent(New System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent))
                    dlg.Dispatcher.Invoke(Sub() Return, System.Windows.Threading.DispatcherPriority.Background)
                    Assert.True(ran)
                Finally
                    If dlg.IsLoaded Then dlg.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub HandOver_receive_closes_with_picked_value()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim tcs As New TaskCompletionSource(Of String)(TaskCreationOptions.RunContinuationsAsynchronously)
                Dim spec As New HandOverDialog("ho.receive-test", "Phone", "Scan", Function() "http://127.0.0.1:1/fms-intake") With {
                    .Receive = Function(ct) tcs.Task,
                    .WaitingText = "Waiting.."}
                Dim dlg = KitDialogs.Build(spec, host)
                dlg.Left = -20000
                dlg.Top = -20000
                dlg.ShowActivated = False
                dlg.Show()
                Try
                    tcs.TrySetResult("FMSSFTP2:sample")
                    Dim deadline = DateTime.UtcNow.AddSeconds(2)
                    While dlg.Outcome Is Nothing AndAlso DateTime.UtcNow < deadline
                        dlg.Dispatcher.Invoke(Sub() Return, System.Windows.Threading.DispatcherPriority.Background)
                    End While
                    Assert.NotNull(dlg.Outcome)
                    Assert.True(dlg.Outcome.IsAffirmative)
                    Assert.Equal("FMSSFTP2:sample", dlg.Outcome.Picked)
                Finally
                    If dlg.IsLoaded Then dlg.Close()
                End Try
            End Sub)
    End Sub

End Class
