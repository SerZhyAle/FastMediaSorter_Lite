Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>W1 «Живая трансляция» (FMSWIN-0393 stages 16-D1, 16-D2, 16-E; structure/sm-broadcasts.md section 2).
''' One body for idle and on air: rows are enabled, read-only or hidden by the predicates of LiveBroadcastPageModel.</summary>
Friend NotInheritable Class LivePage

    Private Sub New()
    End Sub

    Friend Shared Function Node(ctx As ManagerPageContext) As PageNode
        Return New PageNode("live", Localization.T("Живая трансляция"), "feature.live-broadcast") With {
            .IdentityInk = "settingsNavAudio",
            .Purpose = Localization.T("Звук, экран или камера этого ПК - зрителям в вашей сети и через сервер обмена."),
            .Part = "sharing",
            .HelpId = "share-live-broadcast",
            .Keywords = New String() {Localization.T("Микрофон"), Localization.T("Экран"), Localization.T("Камера"),
                                      Localization.T("Системный звук"), Localization.T("В эфире")},
            .Availability = Function() If(ctx.LiveOffered(), Availability.Ready, Availability.Absent),
            .Badge = Function() If(ctx.Live.OnAirState.IsOnAir, Localization.T("В эфире"), ""),
            .BadgeTone = Function() If(ctx.Live.OnAirState.IsOnAir, Tone.Danger, Tone.Neutral),
            .Content = Function() Build(ctx)}
    End Function

    Private Shared Function Build(ctx As ManagerPageContext) As SettingsPage
        If Not ctx.IsFixture Then LiveChip.EnsureAttached(ctx)
        Dim m As LiveBroadcastPageModel = ctx.Live
        Dim s As LiveSessionState = m.Session
        If Not ctx.IsFixture Then s.LoadStored()
        Dim net As DraftValues = If(ctx.LiveDraftValues, New DraftValues())
        m.DraftPending = net.ChangedIds.Count > 0
        AddHandler net.Changed, Sub(sender, e) m.DraftPending = net.ChangedIds.Count > 0

        Dim groups As New List(Of SettingGroup) From {AirGroup(ctx, m)}
        groups.AddRange(LivePageSource.Groups(ctx, m))
        groups.Add(OptionsGroup(ctx, m, s))

        Return New SettingsPage With {
            .ShowRowCounts = False,
            .Groups = groups.ToArray(),
            .DraftSets = New DraftSet() {
                New DraftSet("live_network", Localization.T("Применить"), Function(v) ApplyNetworkAsync(ctx, v, s)) With {
                    .Values = net}},
            .Subscribe = Function(changed) ctx.SubscribeLive(changed)}
    End Function

    ' ---- group «Эфир» -------------------------------------------------------------------------------------------

    Private Shared Function AirGroup(ctx As ManagerPageContext, m As LiveBroadcastPageModel) As SettingGroup
        Return New SettingGroup("air", Localization.T("Эфир")) With {
            .InitiallyOpen = True,
            .Summary = Function() m.AirSummary(),
            .Commands = New KitCommand() {AirToggle(ctx)},
            .Rows = New SettingBase() {
                New InfoSetting("air_own_devices", "") With {
                    .HelpAnchor = "air",
                    .Value = Function() m.OwnDevicesText(),
                    .Tone = Function() If(m.OnAir, Tone.Ok, Tone.Info),
                    .VisibleWhen = Function() m.ShowOwnDevicesNotice},
                New StateSetting("air_state", Localization.T("Состояние")) With {
                    .HelpAnchor = "air",
                    .Text = Function() AirStateRowText(m),
                    .Tone = Function() If(m.OnAir OrElse m.Casting, Tone.Info, Tone.Neutral)},
                New InfoSetting("air_server", Localization.T("Сервер обмена")) With {
                    .HelpAnchor = "air",
                    .Value = Function() m.ServerLine().Text,
                    .Tone = Function() ServerLineTone(m),
                    .VisibleWhen = Function() m.OnAir},
                New InfoSetting("air_source", Localization.T("Что передавать")) With {
                    .HelpAnchor = "air",
                    .Value = Function() m.SourceSummary(),
                    .Tone = Function() If(m.SourceChosen, Tone.Neutral, Tone.Warning)},
                New InfoSetting("air_time", Localization.T("Время в эфире")) With {
                    .HelpAnchor = "air",
                    .Value = Function() If(m.OnAir, m.ElapsedNowText(), "0:00:00")},
                New InfoSetting("air_listeners", Localization.T("Слушателей")) With {
                    .HelpAnchor = "air",
                    .Value = Function() If(m.OnAir, m.ListenersText(), "0")},
                New InfoSetting("air_upload_rate", Localization.T("Скорость отправки")) With {
                    .HelpAnchor = "air",
                    .Value = Function() If(m.OnAir, m.UploadRateText(), LiveBroadcastPageModel.FormatUploadRate(0L))},
                New LevelMeterSetting("air_level", Localization.T("Уровень звука")) With {
                    .HelpAnchor = "air",
                    .Level = Function() If(m.OnAir, m.LevelPeak, 0.0),
                    .VisibleWhen = Function() m.OnAir AndAlso m.HasAudio},
                New InfoSetting("air_last", Localization.T("Последняя попытка")) With {
                    .HelpAnchor = "air",
                    .Value = Function() m.LastRefusal,
                    .Tone = Function() Tone.Warning,
                    .VisibleWhen = Function() Not m.OnAir AndAlso m.LastRefusal.Length > 0}}}
    End Function

    Private Shared Function ServerLineTone(m As LiveBroadcastPageModel) As Tone
        Select Case m.ServerLine().Tone
            Case LiveServerTone.Listed : Return Tone.Ok
            Case LiveServerTone.Failed : Return Tone.Warning
            Case Else : Return Tone.Info
        End Select
    End Function

    ''' <summary>FMSWIN-1596: shows the manual-start note only while idle; omitted while on air or casting.</summary>
    Friend Shared Function AirStateRowText(m As LiveBroadcastPageModel) As String
        If m.OnAir OrElse m.Casting Then Return m.AirStateText()
        Return m.AirStateText() & " " & Localization.T("Трансляция начинается только вашей командой на этой странице.")
    End Function

    ''' <summary>The one air_toggle object: the page's group strip, the chip (16-E) and the overview row share it.</summary>
    Friend Shared Function AirToggle(ctx As ManagerPageContext) As KitCommand
        If ctx.LiveAirToggle IsNot Nothing Then Return ctx.LiveAirToggle
        Dim m As LiveBroadcastPageModel = ctx.Live
        ctx.LiveAirToggle = New KitCommand("air_toggle", Localization.T("Начать трансляцию"), Function(c) ToggleAsync(c, m, ctx)) With {
            .Rank = CommandRank.Primary,
            .Place = CommandPlace.Bar,
            .LiveCaption = Function() If(m.OnAir, Localization.T("Остановить трансляцию"), Localization.T("Начать трансляцию")),
            .Availability = Function() If(ctx.LiveOffered(), Availability.Ready, Availability.Absent),
            .CanRun = Function(c) m.OnAir OrElse Not m.DraftPending,
            .DisabledReason = Function(c) Localization.T("Примените или отмените изменения в группе «Зрители и доступ»."),
            .HelpAnchor = "air"}
        Return ctx.LiveAirToggle
    End Function

    Private Shared Async Function ToggleAsync(c As CommandContext, m As LiveBroadcastPageModel, ctx As ManagerPageContext) As Task
        Dim session As LiveBroadcastSession = LiveBroadcastSession.Current
        If m.OnAir Then
            session.Stop()
            If c.Session IsNot Nothing Then Await c.Session.RefreshAsync()
            Return
        End If
        If Not m.SourceChosen Then
            If c.Session Is Nothing Then Return
            Dim choice As DialogOutcome = Await c.Session.ShowAsync(ChooseSourceQuestion())
            If choice Is Nothing OrElse Not choice.IsAffirmative Then Return
            LivePageSource.ApplyKind(ctx, m, choice.AnswerId)
            Await c.Session.RefreshAsync()
        End If
        Dim need As RelayConsentNeed = session.RelayConsentNeed()
        If need IsNot Nothing Then
            If c.Session Is Nothing Then Return
            Dim answer As DialogOutcome = Await c.Session.ShowAsync(RelayQuestion())
            If Not answer.IsAffirmative Then Return
            need.Remember()
        End If
        Dim result As LiveStartResult = session.Start()
        If result IsNot Nothing AndAlso Not result.Ok AndAlso result.Refusal = LiveStartRefusal.EncoderUnavailable AndAlso c.Session IsNot Nothing Then
            Dim dlAnswer As DialogOutcome = Await c.Session.ShowAsync(MissingRuntimeQuestion())
            If dlAnswer.IsAffirmative Then
                Dim downloaded As Boolean = False
                Dim cancelled As Boolean = False
                Await c.Session.RunInStatusAsync(Localization.T("Загрузка.."),
                    Async Function(sink, ct)
                        Try
                            Await LiveFfmpegRuntime.DownloadAsync(
                                Sub(pct) sink.Report(pct / 100.0, Localization.TF("Загрузка.. {0}%", pct.ToString())),
                                ct)
                            downloaded = True
                        Catch ex As OperationCanceledException
                            cancelled = True
                        Catch ex As Exception
                            Diagnostics.Trace.WriteLine("LiveFfmpegRuntime download failed: " & ex.GetType().Name)
                        End Try
                    End Function)
                If downloaded Then
                    session.Start()
                ElseIf cancelled Then
                    c.Session.Notify(Localization.T("Загрузка отменена."), Tone.Info)
                Else
                    c.Session.Notify(Localization.T("Не удалось скачать нужную часть. Проверьте интернет и попробуйте снова."), Tone.Danger)
                End If
            End If
        End If
        If c.Session Is Nothing Then Return
        Await c.Session.RefreshAsync()
        ' A start attempt adds rows to the page: bring the status and its Start/Stop button back into view.
        c.Session.Navigate("live", "air")
    End Function

    ''' <summary>FMSWIN-1595: asks which source to broadcast when the user clicks Start before choosing one.</summary>
    Friend Shared Function ChooseSourceQuestion() As QuestionDialog
        Return New QuestionDialog("live_choose_source",
                                  Localization.T("Что передавать"),
                                  Localization.T("Выберите источник для начала трансляции.")) With {
            .Severity = Tone.Info,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                New DialogAnswer("screen", Localization.T("Экран"), AnswerRole.Affirmative),
                New DialogAnswer("system", Localization.T("Системный звук"), AnswerRole.Affirmative),
                New DialogAnswer("camera", Localization.T("Камера"), AnswerRole.Affirmative),
                New DialogAnswer("microphone", Localization.T("Микрофон"), AnswerRole.Affirmative)}}
    End Function

    ''' <summary>FMSWIN-0835: one-button prompt when the live broadcast runtime is not yet on disk.</summary>
    Friend Shared Function MissingRuntimeQuestion() As QuestionDialog
        Return New QuestionDialog("live_missing_runtime",
                                  Localization.T("Нужна ещё одна часть программы"),
                                  Localization.TF("Чтобы вести трансляцию, программе нужна ещё одна часть (около {0} МБ). Скачать её?",
                                                  LiveFfmpegRuntime.DownloadMb.ToString())) With {
            .Severity = Tone.Info,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel),
                New DialogAnswer("download", Localization.T("Скачать"), AnswerRole.Affirmative) With {.IsDefault = True}}}
    End Function

    ''' <summary>D1 of structure 7.5. The stored consent is RelayConsentNeed = Nothing, so SkipWhen is not needed here.</summary>
    Friend Shared Function RelayQuestion() As QuestionDialog
        Return New QuestionDialog("live_relay_consent", ExchangeAdminText.StatementTitle(), ExchangeStatement.Paragraphs()(0)) With {
            .Severity = Tone.Info,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                New DialogAnswer("continue", Localization.T("Продолжить"), AnswerRole.Affirmative)}}
    End Function

    ' ---- group «Зрители и доступ» ---------------------------------------------------------------------------------

    Private Shared Function OptionsGroup(ctx As ManagerPageContext, m As LiveBroadcastPageModel, s As LiveSessionState) As SettingGroup
        Return New SettingGroup("options", Localization.T("Зрители и доступ")) With {
            .InitiallyOpen = False,
            .Summary = Function() m.OptionsSummary(),
            .Commands = New KitCommand() {
                New KitCommand("options_portal_open", Localization.T("Живая трансляция (портал)"),
                    Function(c)
                        If Not ctx.IsFixture Then NetworkInfo.OpenInBrowser(ShareLinks.ExchangePortalUrl("live-broadcast"))
                        Return Task.CompletedTask
                    End Function) With {.Glyph = "nav.open-external", .HelpAnchor = "options"}},
            .Rows = New SettingBase() {
                New NumberSetting("options_port", Localization.T("Номер для подключения")) With {
                    .Description = Localization.T("Зрители используют этот номер, чтобы подключиться к вашему компьютеру. Если номер занят, выберите другой и снова запустите трансляцию."),
                    .HelpAnchor = "options", .Key = "Live_AudioPort",
                    .Minimum = LiveProducerSettings.MinPort, .Maximum = LiveProducerSettings.MaxPort,
                    .Read = Function() s.AudioPort,
                    .DefaultValue = Function() LiveProducerContract.DefaultAudioPort,
                    .Apply = ApplyMode.Draft, .DraftSet = "live_network",
                    .EnabledWhen = Function() Not m.OnAir},
                New SecretSetting("options_password", Localization.T("Пароль ссылки")) With {
                    .HelpAnchor = "options",
                    .HasValue = Function() s.EffectiveLinkPassword.Length > 0,
                    .Write = Sub(v) s.LinkPassword = If(v, "").Trim(),
                    .EnabledWhen = Function() Not m.OnAir AndAlso Not s.NoPassword,
                    .Command = New KitCommand("options_password_random", Localization.T("Случайный"),
                        Function(c)
                            s.LinkPassword = LiveBroadcastSession.NewPassword()
                            Return If(c.Session Is Nothing, Task.CompletedTask, c.Session.RefreshAsync())
                        End Function) With {.HelpAnchor = "options", .CanRun = Function(c) Not m.OnAir AndAlso Not s.NoPassword}},
                New BoolSetting("options_no_password", Localization.T("Без пароля")) With {
                    .Description = Localization.T("Без пароля ссылка, код и файл содержат только адрес в вашей сети. Чтобы передать трансляцию за пределы сети, задайте пароль."),
                    .HelpAnchor = "options",
                    .Read = Function() s.NoPassword,
                    .Write = Sub(v) s.NoPassword = v,
                    .EnabledWhen = Function() Not m.OnAir},
                New NumberSetting("options_max_listeners", Localization.T("Зрителей через сервер (0 - без ограничений)")) With {
                    .Description = Localization.T("Предел зрителей, которые смотрят через сервер обмена. Новое значение действует и во время трансляции."),
                    .HelpAnchor = "options", .Key = "Live_MaxListeners",
                    .Minimum = 0, .Maximum = 10000,
                    .Read = Function() s.MaxListeners,
                    .DefaultValue = Function() 0,
                    .Write = Sub(v) WriteMaxListeners(ctx, m, s, v)},
                New BoolSetting("options_lan_viewers", Localization.T("Разрешить зрителям в моей сети")) With {
                    .Description = Localization.T("Зрители в вашей сети смотрят видео прямо с этого ПК. Без отметки видео идёт только через сервер обмена. Изменение действует и во время трансляции."),
                    .HelpAnchor = "options", .Key = "Live_AllowLanVideoViewers",
                    .Read = Function() s.AllowLanVideoViewers,
                    .DefaultValue = Function() False,
                    .Apply = ApplyMode.Draft, .DraftSet = "live_network",
                    .VisibleWhen = Function() m.IsVideo},
                New BoolSetting("options_cursor", Localization.T("Показывать курсор")) With {
                    .Description = Localization.T("Действует со следующей трансляции."),
                    .HelpAnchor = "options", .Key = "Live_ScreenCursor",
                    .Read = Function() s.ShowCursor,
                    .DefaultValue = Function() True,
                    .Write = Sub(v)
                                 If Not ctx.IsFixture Then LiveBroadcastOptions.ForHive().SetShowCursor(v)
                                 s.ShowCursor = v
                             End Sub,
                    .VisibleWhen = Function() m.Kind = LiveSessionKind.Screen},
                New BoolSetting("options_chip", Localization.T("Метка «В эфире» на экране")) With {
                    .Description = Localization.T("Маленькая метка поверх всех окон с кнопкой остановки показывается, пока идёт трансляция."),
                    .HelpAnchor = "options", .Key = "Live_OnAirChip",
                    .Read = Function() s.OnAirChip,
                    .DefaultValue = Function() True,
                    .Write = Sub(v)
                                 s.OnAirChip = v
                                 If Not ctx.IsFixture Then
                                     s.SaveStored()
                                     LiveChip.Sync()
                                 End If
                             End Sub}}}
    End Function

    Private Shared Sub WriteMaxListeners(ctx As ManagerPageContext, m As LiveBroadcastPageModel, s As LiveSessionState, value As Integer)
        If Not ctx.IsFixture AndAlso m.OnAir Then LiveBroadcastHost.Controller().UpdateMaxListeners(value)
        s.MaxListeners = value
        If Not ctx.IsFixture Then s.SaveStored()
    End Sub

    ''' <summary>structure 2.6.4: the viewers switch first (it may be refused), then the port. A refusal keeps the draft.</summary>
    Private Shared Function ApplyNetworkAsync(ctx As ManagerPageContext, v As DraftValues, s As LiveSessionState) As Task(Of DraftResult)
        If ctx.IsFixture Then
            If v.IsChanged("options_lan_viewers") Then s.AllowLanVideoViewers = v.Get(Of Boolean)("options_lan_viewers")
            If v.IsChanged("options_port") Then s.AudioPort = v.Get(Of Integer)("options_port")
            Return Task.FromResult(DraftResult.Applied)
        End If
        Dim controller As LiveBroadcastController = LiveBroadcastHost.Controller()
        If v.IsChanged("options_lan_viewers") Then
            Dim allow As Boolean = v.Get(Of Boolean)("options_lan_viewers")
            Dim result As LiveStartResult
            Try
                result = LiveBroadcastOptions.ForHive().SetAllowLanViewers(allow, controller)
            Catch
                result = LiveStartResult.Failed(LiveStartRefusal.None)
            End Try
            If Not result.Ok Then
                Return Task.FromResult(DraftResult.Refused(
                    LiveStartRefusals.Sentence(result, controller.State.Port, True, allow), "options_lan_viewers"))
            End If
            s.AllowLanVideoViewers = allow
        End If
        If v.IsChanged("options_port") Then
            s.AudioPort = v.Get(Of Integer)("options_port")
            s.SaveStored()
        End If
        Return Task.FromResult(DraftResult.Applied)
    End Function

    ''' <summary>The overview row of structure 6.5 that this area hands to sm-shell.</summary>
    Friend Shared Function OverviewRows(ctx As ManagerPageContext) As SettingBase()
        Dim air As LiveOnAirState = ctx.Live.OnAirState
        Return New SettingBase() {
            New InfoSetting("state_live", Localization.T("Живая трансляция")) With {
                .Value = Function() Localization.TF("Идёт живая трансляция - {0}.", air.SourceName),
                .Tone = Function() Tone.Danger,
                .Command = AirToggle(ctx),
                .VisibleWhen = Function() air.IsOnAir},
            New LinkSetting("state_live_open", Localization.T("Открыть страницу трансляции")) With {
                .TargetPage = "live",
                .VisibleWhen = Function() air.IsOnAir}}
    End Function

End Class
