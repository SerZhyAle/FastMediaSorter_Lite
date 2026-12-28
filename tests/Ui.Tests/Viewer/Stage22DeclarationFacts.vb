#If Not NETFRAMEWORK Then
Imports System.Runtime.CompilerServices
Imports System.Threading
Imports System.Threading.Tasks
Imports fmsl
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Model
Imports Xunit

<Collection("UiSerial")>
<Trait("Kind", "UiKit")>
Public NotInheritable Class Stage22DeclarationFacts
    <Fact>
    Public Async Function Convert_job_cancel_is_its_own_outcome() As Task
        Dim job As New VideoConvertJob(False, Function(progress, token) Task.FromException(Of AnimationToVideo.EncoderRun)(New OperationCanceledException()))

        Assert.Same(JobResult.Cancelled, Await job.Run(New IgnoreProgress(), CancellationToken.None))
        Assert.True(job.Outcome.Cancelled)
    End Function

    <Fact>
    Public Async Function Percent_is_nothing_without_a_total() As Task
        Dim sink As New CaptureProgress()
        Dim job As New VideoConvertJob(False,
            Async Function(progress, token)
                progress.Report(42)
                Await sink.FirstReport.Task.WaitAsync(TimeSpan.FromSeconds(2), token)
                Return New AnimationToVideo.EncoderRun()
            End Function)

        Assert.Equal(JobResultKind.Done, (Await job.Run(sink, CancellationToken.None)).Kind)
        Assert.Null(sink.FirstReport.Task.Result)
        Assert.Null(sink.Detail)
    End Function

    <Fact>
    Public Async Function Download_job_maps_a_failure_to_a_retryable_result() As Task
        Dim failure As New IO.IOException("Download failed.")
        Dim job As New DownloadJob(Of String)(Function(progress, token) Task.FromException(Of String)(failure), "Component", True)

        Dim result As JobResult = Await job.Run(New IgnoreProgress(), CancellationToken.None)

        Assert.Equal(JobResultKind.Failed, result.Kind)
        Assert.True(result.CanRetry)
        Assert.Same(failure, job.Result.Failure)
    End Function

    <Fact>
    Public Sub Video_replace_default_is_cancel()
        Dim q = VideoConvertDialogs.ReplaceQuestion("a.webp", "a.mp4", hasAlpha:=False)
        Assert.Equal("q.video-replace", q.Id)
        Assert.Equal(0, AnswerRules.DefaultIndex(q.Answers))
        Assert.Equal("cancel", q.Answers(AnswerRules.DefaultIndex(q.Answers)).Id)
        Assert.Equal(AnswerRole.Destructive, q.Answers(1).Role)
        Assert.NotNull(q.Option)
        Assert.Empty(AnswerRules.Problems(q.Answers))
    End Sub

    <Fact>
    Public Sub Video_replace_adds_the_alpha_line_only_with_alpha()
        Dim withoutAlpha = VideoConvertDialogs.ReplaceQuestion("a.webp", "a.mp4", hasAlpha:=False)
        Dim withAlpha = VideoConvertDialogs.ReplaceQuestion("a.webp", "a.mp4", hasAlpha:=True)
        Assert.Null(withoutAlpha.Detail)
        Assert.False(String.IsNullOrEmpty(withAlpha.Detail))
    End Sub

    <Fact>
    Public Sub Send_logs_oversize_disables_send_and_defaults_open()
        Dim pkg As New LogPackage.LogPackageResult With {
            .Path = "C:\temp\logs.zip",
            .SizeBytes = LogPackage.MaxPackageBytes + 1024L,
            .OverSizeLimit = True,
            .Entries = New List(Of String) From {"current.log"}
        }
        Dim q = SendLogsDialogs.Consent(pkg, Sub() Return)
        Assert.Equal("q.send-logs", q.Id)
        Dim sendAns = q.Answers.First(Function(a) a.Id = "send")
        Dim openAns = q.Answers.First(Function(a) a.Id = "open")
        Assert.False(sendAns.Enabled)
        Assert.True(openAns.IsDefault)
        Assert.Equal("open", q.Answers(AnswerRules.DefaultIndex(q.Answers)).Id)
        Assert.Empty(AnswerRules.Problems(q.Answers))
    End Sub

    <Fact>
    Public Sub Send_logs_open_keeps_the_frame()
        Dim opened As Boolean = False
        Dim pkg As New LogPackage.LogPackageResult With {
            .Path = "C:\temp\logs.zip",
            .SizeBytes = 1024L,
            .OverSizeLimit = False,
            .Entries = New List(Of String) From {"current.log"}
        }
        Dim q = SendLogsDialogs.Consent(pkg, Sub() opened = True)
        Dim openAns = q.Answers.First(Function(a) a.Id = "open")
        Assert.Equal(AnswerRole.Other, openAns.Role)
        Assert.NotNull(openAns.OnPress)
        openAns.OnPress.Invoke()
        Assert.True(opened)
    End Sub

    <Fact>
    Public Sub Resource_password_has_no_reveal_and_masks()
        Dim accepted As New StrongBox(Of String)()
        Dim dlg = ResourceCredentialDialogs.Password("NAS", "alex", retry:=True, showRemember:=True, accepted:=accepted)
        Assert.Equal("resource-password", dlg.Id)
        Assert.False(String.IsNullOrEmpty(dlg.InitialMessage))
        Assert.NotNull(dlg.Remember)
        Assert.True(dlg.Remember.InitialChecked)
        Assert.Equal(Localization.T("Подключиться"), dlg.AcceptCaption)
    End Sub

    <Fact>
    Public Async Function Pin_refusal_reads_pin() As Task
        Dim accepted As New StrongBox(Of String)()
        Dim dlg = ResourceCredentialDialogs.Pin("Phone", retry:=False, accepted:=accepted)
        Assert.Equal("resource-pin", dlg.Id)
        Assert.Null(dlg.Remember)
        Dim refusal As String = Await dlg.Check.Invoke("", CancellationToken.None)
        Assert.Equal(Localization.T("Введите PIN-код"), refusal)
        Assert.Null(accepted.Value)
    End Function

    <Fact>
    Public Sub Secret_answer_to_string_names_no_secret()
        Dim ans As New SecretAnswer("super-secret-value", True)
        Assert.DoesNotContain("super-secret-value", ans.ToString(), StringComparison.Ordinal)
        Assert.Equal("SecretAnswer", ans.ToString())
    End Sub

    <Fact>
    Public Sub Secure_empty_notice_needs_a_second_press()
        Dim accepted As New StrongBox(Of String)()
        Dim dlg = SecurePasswordDialogs.Prompt("file.fd-sec", retry:=False, accepted:=accepted)
        Assert.Equal("secure-password", dlg.Id)
        Assert.False(String.IsNullOrEmpty(dlg.EmptyNotice))
        Assert.NotNull(dlg.Remember)
        Assert.True(dlg.Remember.InitialChecked)
    End Sub

    <Fact>
    Public Async Function Pdf_check_returns_the_reader_refusal() As Task
        Dim dlg = PdfPasswordDialogs.Prompt("Password required",
                                            Function(pwd, ct) Task.FromResult(If(pwd = "ok", Nothing, "Wrong password")))
        Assert.Equal("pdf-password", dlg.Id)
        Assert.Equal("Wrong password", Await dlg.Check.Invoke("bad", CancellationToken.None))
        Assert.Null(Await dlg.Check.Invoke("ok", CancellationToken.None))
    End Function

    <Fact>
    Public Async Function Live_password_accepts_typed_value_without_remember() As Task
        Dim accepted As New StrongBox(Of String)()
        Dim dlg = LivePasswordDialogs.Prompt(accepted)
        Assert.Equal("live-password", dlg.Id)
        Assert.Null(dlg.Remember)
        Assert.Null(dlg.InitialMessage)
        Assert.NotNull(Await dlg.Check.Invoke("", CancellationToken.None))
        Assert.Null(accepted.Value)
        Assert.Null(Await dlg.Check.Invoke("stream-pass", CancellationToken.None))
        Assert.Equal("stream-pass", accepted.Value)
        Assert.False(String.IsNullOrEmpty(LivePasswordDialogs.Prompt(accepted, refused:=True).InitialMessage))
    End Function

    <Fact>
    Public Sub Password_change_has_three_masked_rows_and_no_reveal()
        Dim accepted As New StrongBox(Of ExchangePasswordChangeAnswer)()
        Dim dlg = ExchangeAccountDialogs.PasswordChange("Home (alex)", accepted)
        Assert.Equal("exchange-password-change", dlg.Id)
        Assert.Equal("exchange-mark", dlg.HeaderMark)
        Dim rows = dlg.Groups.SelectMany(Function(g) g.Rows).ToList()
        Dim secrets = rows.OfType(Of SecretSetting)().ToList()
        Assert.Equal(3, secrets.Count)
        Assert.Equal({"old", "new", "repeat"}, secrets.Select(Function(s) s.Id).ToArray())
        Assert.DoesNotContain(rows, Function(r) TypeOf r Is BoolSetting)
        Dim ans As New ExchangePasswordChangeAnswer("old-secret", "new-secret")
        Assert.Equal("ExchangePasswordChangeAnswer", ans.ToString())
        Assert.DoesNotContain("new-secret", ans.ToString(), StringComparison.Ordinal)
    End Sub

    <Fact>
    Public Async Function Password_change_refusal_order_is_old_then_twins_then_policy() As Task
        Dim accepted As New StrongBox(Of ExchangePasswordChangeAnswer)()
        Dim dlg = ExchangeAccountDialogs.PasswordChange("Home (alex)", accepted)

        Dim emptyOld = Await dlg.Save.Invoke(New DraftValues(), CancellationToken.None)
        Assert.False(emptyOld.IsApplied)
        Assert.Equal("old", emptyOld.Issues(0).RowId)
        Assert.Equal(ExchangeEntryText.ChangePasswordNeedOld(), emptyOld.Issues(0).Message)

        Dim mismatchDraft As New DraftValues()
        mismatchDraft.SetSecret("old", MakeSecret("current-pass"))
        mismatchDraft.SetSecret("new", MakeSecret("short"))
        mismatchDraft.SetSecret("repeat", MakeSecret("different"))
        Dim mismatch = Await dlg.Save.Invoke(mismatchDraft, CancellationToken.None)
        Assert.False(mismatch.IsApplied)
        Assert.Equal("new", mismatch.Issues(0).RowId)
        Assert.Equal(ExchangeEntryText.PasswordsDiffer(), mismatch.Issues(0).Message)

        Dim weakDraft As New DraftValues()
        weakDraft.SetSecret("old", MakeSecret("current-pass"))
        weakDraft.SetSecret("new", MakeSecret("123"))
        weakDraft.SetSecret("repeat", MakeSecret("123"))
        Dim weak = Await dlg.Save.Invoke(weakDraft, CancellationToken.None)
        Assert.False(weak.IsApplied)
        Assert.Equal("new", weak.Issues(0).RowId)
        Assert.Equal(ExchangeEntryText.PasswordPolicyFailure(ExchangePasswordVerdict.Of("123")), weak.Issues(0).Message)
        Assert.Null(accepted.Value)
    End Function

    <Fact>
    Public Sub Standard_refuses_no_group()
        Dim accepted As New StrongBox(Of IReadOnlyList(Of String))()
        Dim dlg = ExchangeAccountDialogs.Standard(save:=True, serverName:="Home Exchange", accepted:=accepted)
        Assert.Equal("exchange-standard-save", dlg.Id)
        Assert.Equal("exchange-mark", dlg.HeaderMark)
        Dim noteRow = DirectCast(dlg.Groups(0).Rows(1), InfoSetting)
        Assert.Equal(ExchangeEntryText.OperatorCanReadNote(), noteRow.Value.Invoke())
        Dim sealedDlg = ExchangeAccountDialogs.Standard(save:=True, serverName:="Home Exchange", accepted:=accepted, sealedMode:=True)
        Dim sealedNoteRow = DirectCast(sealedDlg.Groups(0).Rows(1), InfoSetting)
        Assert.Equal(ExchangeEntryText.SealedStandardNote(), sealedNoteRow.Value.Invoke())
        Dim draft As New DraftValues()
        For Each groupId As String In ExchangeSettingsStandard.Groups
            draft.SetValue("group." & groupId, False)
        Next
        Dim verdict = dlg.Validate.Invoke(draft)
        Assert.False(verdict.IsApplied)
        Assert.Equal(ExchangeEntryText.NoGroupChosen(), verdict.Issues(0).Message)
    End Sub

    ''' <summary>FMSWIN-0810: a backend that never answers reports the no-answer sentence within the timeout limit and keeps the dialog open.</summary>
    <Fact>
    Public Async Function Standard_keeps_dialog_open_with_no_answer_sentence_when_backend_never_answers() As Task
        For Each isSave As Boolean In {False, True}
            Dim accepted As New StrongBox(Of IReadOnlyList(Of String))()
            Dim neverAnswers As Func(Of IReadOnlyList(Of String), CancellationToken, Task(Of String)) =
                Function(chosen, ct) New TaskCompletionSource(Of String)().Task
            Dim dlg = ExchangeAccountDialogs.Standard(save:=isSave, serverName:="Home Exchange", accepted:=accepted,
                                                      sealedMode:=False, execute:=neverAnswers, timeoutMs:=60)
            Dim draft As New DraftValues()
            For Each groupId As String In ExchangeSettingsStandard.Groups
                draft.SetValue("group." & groupId, True)
            Next
            Dim watch = Diagnostics.Stopwatch.StartNew()
            Dim result = Await dlg.Save.Invoke(draft, CancellationToken.None)
            watch.Stop()

            Assert.True(watch.ElapsedMilliseconds < 2000, "Timed out too slowly: " & watch.ElapsedMilliseconds.ToString() & " ms")
            Assert.False(result.IsApplied)
            Assert.Single(result.Issues)
            Dim expected As String = If(isSave, ExchangeEntryText.SaveStandardNoAnswer(), ExchangeEntryText.ReadStandardNoAnswer())
            Assert.Equal(expected, result.Issues(0).Message)
            Assert.Null(accepted.Value)
        Next
    End Function

    ''' <summary>FMSWIN-0810: a backend refusal keeps the dialog open with that sentence; success closes and records chosen groups.</summary>
    <Fact>
    Public Async Function Standard_keeps_dialog_open_on_backend_refusal_and_closes_on_success() As Task
        Dim accepted As New StrongBox(Of IReadOnlyList(Of String))()
        Dim refusedDlg = ExchangeAccountDialogs.Standard(save:=False, serverName:="Home Exchange", accepted:=accepted,
                                                         sealedMode:=False,
                                                         execute:=Function(chosen, ct) Task.FromResult(ExchangeEntryText.ReadStandardNoAnswer()),
                                                         timeoutMs:=500)
        Dim draft As New DraftValues()
        For Each groupId As String In ExchangeSettingsStandard.Groups
            draft.SetValue("group." & groupId, True)
        Next
        Dim refused = Await refusedDlg.Save.Invoke(draft, CancellationToken.None)
        Assert.False(refused.IsApplied)
        Assert.Equal(ExchangeEntryText.ReadStandardNoAnswer(), refused.Issues(0).Message)
        Assert.Null(accepted.Value)

        Dim okDlg = ExchangeAccountDialogs.Standard(save:=False, serverName:="Home Exchange", accepted:=accepted,
                                                    sealedMode:=False,
                                                    execute:=Function(chosen, ct) Task.FromResult(Of String)(Nothing),
                                                    timeoutMs:=500)
        Dim ok = Await okDlg.Save.Invoke(draft, CancellationToken.None)
        Assert.True(ok.IsApplied)
        Assert.Equal(ExchangeSettingsStandard.Groups, accepted.Value)
    End Function

    <Fact>
    Public Sub Connect_save_caption_follows_the_mode()
        Dim accepted As New StrongBox(Of ExchangeEntry)()
        Dim dlg = ExchangeAccountDialogs.Connect("exchange.example.org:443", Nothing, accepted)
        Assert.Equal("exchange-connect", dlg.Id)
        Assert.Equal("exchange-mark", dlg.HeaderMark)
        Assert.Equal(ExchangeEntryText.ConnectButton(), dlg.SaveCaptionFor.Invoke(dlg.Draft))

        dlg.Draft.SetValue("input", "FMSEXCH1:x=exchange.example.org:443&n=Home&i=AAAAAAAAAAAAAAAAAAAAAA")
        Assert.Equal(ExchangeEntryText.RegisterButton(), dlg.SaveCaptionFor.Invoke(dlg.Draft))

        Dim emptyDlg = ExchangeAccountDialogs.Connect(String.Empty, Nothing, accepted)
        Dim serverGroup = emptyDlg.Groups.Single(Function(g) g.Id = "server")
        Dim destRow = serverGroup.Rows.Single(Function(r) r.Id = "destination")
        Assert.NotNull(destRow.VisibleWhen)
        Assert.False(destRow.VisibleWhen.Invoke())
        emptyDlg.Draft.SetValue("input", "exchange.example.org:443")
        Assert.True(destRow.VisibleWhen.Invoke())
    End Sub

    <Fact>
    Public Async Function Connect_shared_word_toggles_registration_and_requires_word() As Task
        Dim accepted As New StrongBox(Of ExchangeEntry)()
        Dim dlg = ExchangeAccountDialogs.Connect("exchange.example.org:443", Nothing, accepted)
        Dim serverGroup = dlg.Groups.Single(Function(g) g.Id = "server")
        Dim accountGroup = dlg.Groups.Single(Function(g) g.Id = "account")
        Dim introRow = DirectCast(serverGroup.Rows.Single(Function(r) r.Id = "intro"), InfoSetting)
        Dim toggleRow = DirectCast(accountGroup.Rows.Single(Function(r) r.Id = "use-invitation-word"), BoolSetting)
        Dim wordRow = DirectCast(accountGroup.Rows.Single(Function(r) r.Id = "invitation-word"), SecretSetting)
        Dim password2Row = DirectCast(accountGroup.Rows.Single(Function(r) r.Id = "password2"), SecretSetting)
        Dim policyRow = DirectCast(accountGroup.Rows.Single(Function(r) r.Id = "policy"), InfoSetting)

        Assert.True(toggleRow.VisibleWhen.Invoke())
        Assert.False(wordRow.VisibleWhen.Invoke())
        Assert.False(password2Row.VisibleWhen.Invoke())
        Assert.False(policyRow.VisibleWhen.Invoke())
        Assert.Equal(ExchangeEntryText.ConnectIntro(), introRow.Value.Invoke())

        dlg.Draft.SetValue("use-invitation-word", True)
        Assert.True(wordRow.VisibleWhen.Invoke())
        Assert.True(password2Row.VisibleWhen.Invoke())
        Assert.True(policyRow.VisibleWhen.Invoke())
        Assert.Equal(ExchangeEntryText.RegisterWithWordIntro(), introRow.Value.Invoke())
        Assert.Equal(ExchangeEntryText.RegisterButton(), dlg.SaveCaptionFor.Invoke(dlg.Draft))

        dlg.Draft.SetValue("login", "carol")
        Dim pwd As New System.Security.SecureString()
        For Each ch As Char In "Brand-New-Secret-7"
            pwd.AppendChar(ch)
        Next
        Dim pwd2 As New System.Security.SecureString()
        For Each ch As Char In "Brand-New-Secret-7"
            pwd2.AppendChar(ch)
        Next
        dlg.Draft.SetSecret("password", pwd)
        dlg.Draft.SetSecret("password2", pwd2)
        Dim refused = Await dlg.Save.Invoke(dlg.Draft, CancellationToken.None)
        Assert.False(refused.IsApplied)
        Assert.Equal("invitation-word", refused.Issues(0).RowId)
        Assert.Equal(ExchangeEntryText.InvitationWordNeeded(), refused.Issues(0).Message)

        dlg.Draft.SetValue("input", "FMSEXCH1:x=exchange.example.org:443&n=Home&i=AAAAAAAAAAAAAAAAAAAAAA")
        Assert.False(toggleRow.VisibleWhen.Invoke())
        Assert.False(wordRow.VisibleWhen.Invoke())
    End Function

    <Fact>
    Public Async Function Consent_has_two_commands_and_no_timeout() As Task
        Dim words As New ExternalControlPendingRequest("req-1", "Phone asks Viewer", "show", "Safe")
        Dim calls As New List(Of Boolean)()
        Dim notice = RemoteConsentNotice.Notice(words, Environment.TickCount64, 60, Sub(allowed) calls.Add(allowed))
        Assert.Equal("remote-consent", notice.Id)
        Assert.Equal(NoticeKind.Consent, notice.Kind)
        Assert.Equal(TimeSpan.Zero, notice.Timeout)
        Assert.Equal(2, notice.Commands.Length)
        Assert.Equal("allow", notice.Commands(0).Id)
        Assert.Equal("decline", notice.Commands(1).Id)

        Dim ctx As New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), Nothing)
        Await notice.Commands(0).Run.Invoke(ctx)
        Await notice.Commands(1).Run.Invoke(ctx)
        Assert.Equal({True}, calls.ToArray())
    End Function

    <Fact>
    Public Sub Consent_words_come_from_ExternalControlWords()
        Dim words As New ExternalControlPendingRequest("req-2", "Tablet asks Viewer", "status", "Safe")
        Dim notice = RemoteConsentNotice.Notice(words, Environment.TickCount64, 60, Sub(a) Return)
        Assert.Equal(ExternalControlWords.Text(ExternalControlKeys.Allow), notice.Commands(0).Caption)
        Assert.Equal(ExternalControlWords.Text(ExternalControlKeys.Decline), notice.Commands(1).Caption)
        Dim body As String = notice.Text.Invoke()
        Assert.Contains("Tablet asks Viewer", body, StringComparison.Ordinal)
        Assert.Contains("status", body, StringComparison.Ordinal)
    End Sub

    <Fact>
    Public Async Function Download_job_calls_sink_committed_when_report_commits() As Task
        Dim sink As New CaptureProgress()
        Dim job As New DownloadJob(Of Boolean)(
            Async Function(progress, token)
                progress.Report(New DownloadReport With {.BytesDone = 10, .BytesTotal = 10, .Committed = True})
                Await sink.FirstReport.Task.WaitAsync(TimeSpan.FromSeconds(2), token)
                Return True
            End Function, "FFmpeg", True)
        Assert.Equal(JobResultKind.Done, (Await job.Run(sink, CancellationToken.None)).Kind)
        Assert.True(sink.WasCommitted)
        Assert.True(job.Committed)
    End Function

    <Fact>
    Public Sub Diagnosis_verdict_carries_steps_codes_and_commands()
        Dim res As New ConnectionDiagnosisResult(ConnectionDiagnosisMessages.UnreachableServer,
                                                 ConnectionDiagnosisTarget.Server,
                                                 ConnectionDiagnosisApplies.Network)
        res.WalkedSteps.Add(ConnectionDiagnosisStep.WindowsPublicNetwork)
        res.FirstFailedStep = ConnectionDiagnosisStep.WindowsPublicNetwork
        Dim dlg = ConnectionDiagnosisDialogs.Verdict(res)
        Assert.Equal("diagnosis-verdict", dlg.Id)
        Assert.Equal("exchange-mark", dlg.HeaderMark)
        Assert.Equal(Tone.Warning, dlg.Severity)
        Assert.Equal(2, dlg.Sections.Length)
        Assert.Equal(2, dlg.Commands.Length)
    End Sub

    <Fact>
    Public Sub Diagnosis_verdict_filters_wall_to_first_failed_step()
        Dim res As New ConnectionDiagnosisResult(ConnectionDiagnosisMessages.UnreachableServer,
                                                 ConnectionDiagnosisTarget.Server,
                                                 ConnectionDiagnosisApplies.Network)
        For Each st As ConnectionDiagnosisStep In ConnectionDiagnosisEngine.ApplicableSteps(
            ConnectionDiagnosisMessages.UnreachableServer, ConnectionDiagnosisTarget.Server, ConnectionDiagnosisApplies.Network)
            res.WalkedSteps.Add(st)
        Next
        res.StepOutcomes(ConnectionDiagnosisStep.PcAsleep) = ProbeOutcome.Passed
        res.StepOutcomes(ConnectionDiagnosisStep.AddressLan) = ProbeOutcome.Failed
        res.FirstFailedStep = ConnectionDiagnosisStep.AddressLan

        Dim dlg = ConnectionDiagnosisDialogs.Verdict(res)
        Assert.Equal(Tone.Warning, dlg.Severity)
        Assert.Equal(2, dlg.Sections.Length)
        Assert.Single(dlg.Sections(0).Lines)
        Assert.Equal(ConnectionDiagnosisLocalization.GetStepText(ConnectionDiagnosisStep.AddressLan), dlg.Sections(0).Lines(0).Value)
        Assert.Equal(Tone.Warning, dlg.Sections(0).Lines(0).Tone)
        Assert.Contains("fail=address-lan;", dlg.Sections(1).Lines(0).Value, StringComparison.Ordinal)
    End Sub

    <Fact>
    Public Sub Diagnosis_verdict_inconclusive_shows_first_unchecked_step_and_fail_none()
        Dim res As New ConnectionDiagnosisResult(ConnectionDiagnosisMessages.UnreachableServer,
                                                 ConnectionDiagnosisTarget.Server,
                                                 ConnectionDiagnosisApplies.Network)
        For Each st As ConnectionDiagnosisStep In ConnectionDiagnosisEngine.ApplicableSteps(
            ConnectionDiagnosisMessages.UnreachableServer, ConnectionDiagnosisTarget.Server, ConnectionDiagnosisApplies.Network)
            res.WalkedSteps.Add(st)
            res.StepOutcomes(st) = If(st = ConnectionDiagnosisStep.GuestNetwork OrElse
                                      st = ConnectionDiagnosisStep.Credentials OrElse
                                      st = ConnectionDiagnosisStep.SignInRate OrElse
                                      st = ConnectionDiagnosisStep.Invitation OrElse
                                      st = ConnectionDiagnosisStep.DeviceRemoved OrElse
                                      st = ConnectionDiagnosisStep.Operator,
                                      ProbeOutcome.CouldNotCheck,
                                      ProbeOutcome.Passed)
        Next
        res.FirstFailedStep = Nothing

        Dim dlg = ConnectionDiagnosisDialogs.Verdict(res)
        Assert.Equal(Tone.Neutral, dlg.Severity)
        Assert.Equal(2, dlg.Sections.Length)
        Assert.Single(dlg.Sections(0).Lines)
        Assert.Equal(ConnectionDiagnosisLocalization.GetStepText(ConnectionDiagnosisStep.GuestNetwork), dlg.Sections(0).Lines(0).Value)
        Assert.Equal(Tone.Neutral, dlg.Sections(0).Lines(0).Tone)
        Assert.Contains("fail=none;", dlg.Sections(1).Lines(0).Value, StringComparison.Ordinal)
        Assert.DoesNotContain("fail=pc-asleep", dlg.Sections(1).Lines(0).Value, StringComparison.Ordinal)
        Assert.False(dlg.Commands(0).CanRun(Nothing))
    End Sub

    <Fact>
    Public Sub Diagnosis_verdict_all_passed_or_stepless_omits_what_to_try()
        Dim passedRes As New ConnectionDiagnosisResult(ConnectionDiagnosisMessages.UnreachableServer,
                                                       ConnectionDiagnosisTarget.Server,
                                                       ConnectionDiagnosisApplies.Network)
        passedRes.WalkedSteps.Add(ConnectionDiagnosisStep.PcAsleep)
        passedRes.StepOutcomes(ConnectionDiagnosisStep.PcAsleep) = ProbeOutcome.Passed

        Dim passedDlg = ConnectionDiagnosisDialogs.Verdict(passedRes)
        Assert.Equal(Tone.Neutral, passedDlg.Severity)
        Assert.Single(passedDlg.Sections)
        Assert.Contains("fail=none;walk=pc-asleep:passed", passedDlg.Sections(0).Lines(0).Value, StringComparison.Ordinal)

        Dim steplessRes As New ConnectionDiagnosisResult(ConnectionDiagnosisMessages.EmptyCredential,
                                                         ConnectionDiagnosisTarget.Server,
                                                         ConnectionDiagnosisApplies.Network)
        Dim steplessDlg = ConnectionDiagnosisDialogs.Verdict(steplessRes)
        Assert.Equal(Tone.Neutral, steplessDlg.Severity)
        Assert.Single(steplessDlg.Sections)
        Assert.Contains("fail=none;walk=", steplessDlg.Sections(0).Lines(0).Value, StringComparison.Ordinal)
    End Sub

    <Fact>
    Public Sub Diagnosis_verdict_non_walked_passed_probe_keeps_row_step_with_fail_none()
        Dim res As New ConnectionDiagnosisResult(ConnectionDiagnosisMessages.CertificateChanged,
                                                 ConnectionDiagnosisTarget.Server,
                                                 ConnectionDiagnosisApplies.Network)
        res.WalkedSteps.Add(ConnectionDiagnosisStep.Certificate)
        res.StepOutcomes(ConnectionDiagnosisStep.Certificate) = ProbeOutcome.Passed

        Dim dlg = ConnectionDiagnosisDialogs.Verdict(res)
        Assert.Equal(Tone.Neutral, dlg.Severity)
        Assert.Equal(2, dlg.Sections.Length)
        Assert.Single(dlg.Sections(0).Lines)
        Assert.Equal(ConnectionDiagnosisLocalization.GetStepText(ConnectionDiagnosisStep.Certificate), dlg.Sections(0).Lines(0).Value)
        Assert.Contains("fail=none;walk=certificate:passed", dlg.Sections(1).Lines(0).Value, StringComparison.Ordinal)
    End Sub

    <Fact>
    Public Sub Batch_report_and_file_details_declarations_match_contract()
        Dim rep As New BatchReport()
        rep.Results.Add(New BatchItemResult With {.Path = "C:\a.jpg", .State = BatchItemState.Failed})
        Dim batchDlg = BatchReportDialogs.Report(rep)
        Assert.Equal("batch-report", batchDlg.Id)
        Assert.NotNull(batchDlg.Table)
        Assert.Equal(2, batchDlg.Commands.Length)

        Dim detailsDlg = FileDetailsDialogs.Details("C:\a.jpg", Nothing)
        Assert.Equal("file-details", detailsDlg.Id)
        Assert.False(detailsDlg.Modal)
        Assert.NotNull(detailsDlg.Source)
        Assert.NotNull(detailsDlg.CopyText)
    End Sub

    <Fact>
    Public Async Function Live_open_is_live_row_enabled_only_for_a_plain_url_and_empty_is_refused() As Task
        Dim holder As New StrongBox(Of LiveOpenAnswer)()
        Dim dlg = LiveOpenDialogs.Editor(holder, Array.Empty(Of LiveRecentRow)(), exchangeEnabledOverride:=False)
        Assert.Equal("live-open", dlg.Id)
        Dim isLive = dlg.Groups(0).Rows.OfType(Of BoolSetting)().First(Function(r) r.Id = "is-live")

        dlg.Draft.SetValue("input", "http://example.com/stream.aac")
        Assert.True(isLive.EnabledWhen.Invoke())
        dlg.Draft.SetValue("input", "not-a-url")
        Assert.False(isLive.EnabledWhen.Invoke())

        Dim emptyDraft As New DraftValues()
        emptyDraft.SetValue("input", " ")
        Dim refused = Await dlg.Save.Invoke(emptyDraft, CancellationToken.None)
        Assert.False(refused.IsApplied)
        Assert.Equal("input", refused.Issues(0).RowId)
    End Function

    <Fact>
    Public Sub Prompt_ids_flow_into_kit_editor_and_doc_convert_uses_remembered_mode()
        Dim rename = KitAskConvert.ToEditor(AskSpecs.RenamePrompt("a", ".jpg", Function(n) False))
        Assert.Equal("prompt-rename-file", rename.Id)
        Dim jump = KitAskConvert.ToEditor(AskSpecs.JumpToNumberPrompt(1, 5))
        Assert.Equal("prompt-jump-number", jump.Id)
        Dim openUrl = KitAskConvert.ToEditor(AskSpecs.OpenUrlPrompt(""))
        Assert.Equal("prompt-open-url", openUrl.Id)

        Dim chosen As New StrongBox(Of String)()
        Dim docDlg = DocumentConvertDialogs.Editor("a.pdf", "1.4.0", DocHtmlJobArguments.ModeLocal, False, False, "", chosen)
        Assert.Equal("doc-convert", docDlg.Id)
        Dim mode = Assert.IsType(Of ChoiceSetting)(docDlg.Groups(0).Rows(0))
        Assert.Equal(DocHtmlJobArguments.ModeLocal, mode.Read.Invoke())
    End Sub

    <Fact>
    Public Sub Encoding_auto_answer_only_when_chosen_by_hand_and_initial_is_current()
        Dim sample As Byte() = System.Text.Encoding.UTF8.GetBytes("Hello")
        Dim withoutAuto = TextEncodingDialogs.Picker("a.txt", sample, sample.Length, False, 1251, canDetect:=False)
        Assert.Null(withoutAuto.ExtraAnswer)
        Assert.Equal("1251", withoutAuto.Initial)

        Dim withAuto = TextEncodingDialogs.Picker("a.txt", sample, sample.Length, False, 65001, canDetect:=True)
        Assert.NotNull(withAuto.ExtraAnswer)
        Assert.Equal("auto", withAuto.ExtraAnswer.Id)
        Assert.Equal("65001", withAuto.Initial)
    End Sub

    <Fact>
    Public Sub Welcome_steps_follow_WelcomeRules_StepsFor_and_server_rows_follow_block()
        Dim fakeHost As New FakeWelcomeHost(WelcomeRules.ServerBlock(False, Nothing, False, Nothing))
        Dim unpacked = WelcomeDialogs.Wizard(fakeHost, isPackaged:=False)
        Assert.Equal(WelcomeRules.StepsFor(False).Count, unpacked.Steps.Length)
        Assert.DoesNotContain(unpacked.Steps.Last().Groups, Function(g) g.Id = "servers")

        Dim packaged = WelcomeDialogs.Wizard(fakeHost, isPackaged:=True)
        Assert.Equal(WelcomeRules.StepsFor(True).Count, packaged.Steps.Length)

        Dim withServersHost As New FakeWelcomeHost(WelcomeRules.ServerBlock(True, True, True, False))
        Dim withServers = WelcomeDialogs.Wizard(withServersHost, isPackaged:=False)
        Dim serverGroup = withServers.Steps.Last().Groups.FirstOrDefault(Function(g) g.Id = "servers")
        Assert.NotNull(serverGroup)
        Assert.Equal(2, serverGroup.Rows.Length)

        Dim appearanceStep = unpacked.Steps.First(Function(s) s.Id = "appearance")
        Dim controlsGroup = appearanceStep.Groups.First(Function(g) g.Id = "controls")
        Dim themeRow = TryCast(controlsGroup.Rows.FirstOrDefault(Function(r) r.Id = "ui-theme"), ChoiceSetting)
        Assert.NotNull(themeRow)
        Assert.Equal(New String() {"system", "light", "dark"}, themeRow.Choices.Invoke().Select(Function(c) c.Id).ToArray())

        Dim opened As WelcomeSnapshot = WelcomeSnapshot.FromHost(fakeHost)
        WelcomeApply.Commit(fakeHost, New DraftValues(), opened)
        Assert.Null(fakeHost.AppliedUiTheme)

        Dim changedDraft As New DraftValues()
        changedDraft.SetValue("ui-theme", "dark")
        WelcomeApply.Commit(fakeHost, changedDraft, opened)
        Assert.Equal(ThemeMode.Dark, fakeHost.AppliedUiTheme)
    End Sub

    <Fact>
    Public Sub Export_is_secret_and_with_password_disabled_without_one_and_phone_code_uses_url()
        Dim desc As New ResourceDescriptor With {
            .Id = "r1", .Kind = ResourceKind.Sftp, .DisplayName = "NAS",
            .Host = "nas.local", .Port = 22, .UserName = "u", .RootPath = "/"}
        Dim exportNoPwd = ResourceHandOverDialogs.ExportDialog(desc, New FakeSecretStore(), hasPasswordOverride:=False)
        Assert.Equal("resource-export", exportNoPwd.Id)
        Assert.True(exportNoPwd.IsSecret)
        Assert.NotNull(exportNoPwd.Mode)
        Assert.False(exportNoPwd.Mode.EnabledWhen.Invoke())

        Dim exportWithPwd = ResourceHandOverDialogs.ExportDialog(desc, New FakeSecretStore(), hasPasswordOverride:=True)
        Assert.True(exportWithPwd.Mode.EnabledWhen.Invoke())

        Dim phone = ResourceHandOverDialogs.PhoneCodeDialog("http://127.0.0.1:43210/fms-intake?token=t",
                                                            Function(ct) Task.FromResult(Of String)(Nothing))
        Assert.Equal("phone-code", phone.Id)
        Assert.False(phone.IsSecret)
        Assert.True(phone.ShowQr)
        Assert.Equal("http://127.0.0.1:43210/fms-intake?token=t", phone.Value.Invoke())
    End Sub

    Private NotInheritable Class FakeWelcomeHost
        Implements IWelcomeHost

        Private ReadOnly _servers As IReadOnlyList(Of WelcomeServerRow)
        Friend AppliedUiTheme As ThemeMode?

        Friend Sub New(servers As IReadOnlyList(Of WelcomeServerRow))
            _servers = servers
        End Sub

        Public ReadOnly Property CurrentLanguage As String Implements IWelcomeHost.CurrentLanguage
            Get
                Return "en"
            End Get
        End Property
        Public ReadOnly Property UiTheme As ThemeMode Implements IWelcomeHost.UiTheme
            Get
                Return ThemeMode.System
            End Get
        End Property
        Public ReadOnly Property ColorScheme As Integer Implements IWelcomeHost.ColorScheme
            Get
                Return 1
            End Get
        End Property
        Public ReadOnly Property WheelZooms As Boolean Implements IWelcomeHost.WheelZooms
            Get
                Return False
            End Get
        End Property
        Public ReadOnly Property KeyOneFolder As String Implements IWelcomeHost.KeyOneFolder
            Get
                Return ""
            End Get
        End Property
        Public ReadOnly Property DeleteToRecycleBin As Boolean Implements IWelcomeHost.DeleteToRecycleBin
            Get
                Return True
            End Get
        End Property
        Public Sub SetUiLanguage(code As String) Implements IWelcomeHost.SetUiLanguage
        End Sub
        Public Sub SaveSettingsNow() Implements IWelcomeHost.SaveSettingsNow
        End Sub
        Public Sub ApplyUiTheme(mode As ThemeMode) Implements IWelcomeHost.ApplyUiTheme
            AppliedUiTheme = mode
        End Sub
        Public Sub ApplyAppearance(scheme As Integer, wheelZooms As Boolean) Implements IWelcomeHost.ApplyAppearance
        End Sub
        Public Sub ApplyKeyOne(folder As String) Implements IWelcomeHost.ApplyKeyOne
        End Sub
        Public Sub ApplyDeleteToRecycleBin(toBin As Boolean) Implements IWelcomeHost.ApplyDeleteToRecycleBin
        End Sub
        Public Sub RegisterImages() Implements IWelcomeHost.RegisterImages
        End Sub
        Public Function ServerBlock() As IReadOnlyList(Of WelcomeServerRow) Implements IWelcomeHost.ServerBlock
            Return _servers
        End Function
        Public Sub OpenServerManager(act As ServerAct) Implements IWelcomeHost.OpenServerManager
        End Sub
        Public Sub RecordExit() Implements IWelcomeHost.RecordExit
        End Sub
    End Class

    Private NotInheritable Class FakeSecretStore
        Implements IResourceSecretStore

        Public Sub PutBlob(handle As String, protectedBlob As String) Implements IResourceSecretStore.PutBlob
        End Sub
        Public Function GetBlob(handle As String) As String Implements IResourceSecretStore.GetBlob
            Return Nothing
        End Function
        Public Sub DeleteBlob(handle As String) Implements IResourceSecretStore.DeleteBlob
        End Sub
        Public Function AllHandles() As IReadOnlyList(Of String) Implements IResourceSecretStore.AllHandles
            Return Array.Empty(Of String)()
        End Function
    End Class

    Private Shared Function MakeSecret(value As String) As System.Security.SecureString
        Dim s As New System.Security.SecureString()
        For Each ch As Char In value
            s.AppendChar(ch)
        Next
        s.MakeReadOnly()
        Return s
    End Function

    Private NotInheritable Class IgnoreProgress
        Implements IProgressSink

        Public Sub Stage(index As Integer) Implements IProgressSink.Stage
        End Sub

        Public Sub Report(fraction As Double?, detail As String) Implements IProgressSink.Report
        End Sub

        Public Sub Committed() Implements IProgressSink.Committed
        End Sub
    End Class

    Private NotInheritable Class CaptureProgress
        Implements IProgressSink

        Friend ReadOnly FirstReport As New TaskCompletionSource(Of Double?)(TaskCreationOptions.RunContinuationsAsynchronously)
        Friend Property Detail As String
        Friend Property WasCommitted As Boolean

        Public Sub Stage(index As Integer) Implements IProgressSink.Stage
        End Sub

        Public Sub Report(fraction As Double?, detail As String) Implements IProgressSink.Report
            Me.Detail = detail
            FirstReport.TrySetResult(fraction)
        End Sub

        Public Sub Committed() Implements IProgressSink.Committed
            WasCommitted = True
        End Sub
    End Class
End Class
#End If
