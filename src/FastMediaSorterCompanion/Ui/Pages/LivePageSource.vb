Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Model

''' <summary>W1 «Живая трансляция», groups «Источник» and «Передать другим людям» (FMSWIN-0393 stage 16-D2;
''' structure/sm-broadcasts.md 2.3-2.4). No lambda here enumerates a device: the lists are filled only by an act.</summary>
Friend NotInheritable Class LivePageSource

    Private Sub New()
    End Sub

    Friend Shared Function Groups(ctx As ManagerPageContext, m As LiveBroadcastPageModel) As SettingGroup()
        Return New SettingGroup() {SourceGroup(ctx, m), HandoverGroup(ctx, m)}
    End Function

    ' ---- group «Источник» -------------------------------------------------------------------------------------------

    Private Shared Function SourceGroup(ctx As ManagerPageContext, m As LiveBroadcastPageModel) As SettingGroup
        Dim s As LiveSessionState = m.Session
        Dim cat As LiveSourceCatalog = m.Sources
        Dim idle As Func(Of Boolean) = Function() Not m.OnAir
        Dim isScreen As Func(Of Boolean) = Function() m.Kind = LiveSessionKind.Screen
        Dim isCamera As Func(Of Boolean) = Function() m.Kind = LiveSessionKind.Camera

        Return New SettingGroup("source", Localization.T("Источник")) With {
            .InitiallyOpen = True,
            .OpenWhen = Function() As Boolean?
                            If m.OnAir Then Return False
                            Return Nothing
                        End Function,
            .Summary = Function() m.SourceSummary(),
            .Rows = New SettingBase() {
                New ChoiceSetting("source_kind", Localization.T("Что передавать")) With {
                    .Description = Localization.T("Источник выбирается до начала трансляции и не меняется, пока она идёт."),
                    .HelpAnchor = "source-group",
                    .Style = ChoiceStyle.Radio,
                    .Choices = Function() New ChoiceItem() {
                        New ChoiceItem("screen", Localization.T("Экран")),
                        New ChoiceItem("system", Localization.T("Системный звук")),
                        New ChoiceItem("camera", Localization.T("Камера")),
                        New ChoiceItem("microphone", Localization.T("Микрофон"))},
                    .Read = Function() If(s.SourceChosen, KindId(s.Kind), Nothing),
                    .Write = Sub(v) ApplyKind(ctx, m, v),
                    .EnabledWhen = idle},
                New TextSetting("source_title", Localization.T("Название")) With {
                    .Description = Localization.T("Название, под которым трансляцию видят зрители."),
                    .HelpAnchor = "source-group", .Key = "Live_Title",
                    .Read = Function() s.Title,
                    .Write = Sub(v)
                                 s.Title = If(v, "")
                                 If Not ctx.IsFixture Then s.SaveStored()
                             End Sub,
                    .EnabledWhen = idle},
                New NumberSetting("source_bitrate", Localization.T("Битрейт, кбит/с")) With {
                    .Description = Localization.T("Выше битрейт - лучше звук и больше трафик."),
                    .HelpAnchor = "source-group", .Key = "Live_AudioBitrateKbps",
                    .Minimum = 32, .Maximum = 320,
                    .Read = Function() s.AudioBitrateKbps,
                    .DefaultValue = Function() LiveProducerContract.DefaultAudioBitrateKbps,
                    .Write = Sub(v)
                                 s.AudioBitrateKbps = v
                                 If Not ctx.IsFixture Then s.SaveStored()
                             End Sub,
                    .EnabledWhen = idle, .VisibleWhen = Function() m.HasAudio},
                New SliderSetting("source_gain", Localization.T("Усиление микрофона")) With {
                    .Description = Localization.T("Громкость микрофона в трансляции. Меняется только до начала трансляции."),
                    .HelpAnchor = "source-group", .Key = "Live_MicrophoneGain",
                    .Minimum = CInt(Math.Round(LiveProducerSettings.MinGain * 10)),
                    .Maximum = CInt(Math.Round(LiveProducerSettings.MaxGain * 10)),
                    .TickEvery = 10,
                    .ValueText = Function(v) LiveBroadcastPageModel.GainText(v / 10.0),
                    .Read = Function() CInt(Math.Round(s.MicrophoneGain * 10)),
                    .DefaultValue = Function() 10,
                    .Write = Sub(v)
                                 s.MicrophoneGain = v / 10.0
                                 If Not ctx.IsFixture Then s.SaveStored()
                             End Sub,
                    .EnabledWhen = idle, .VisibleWhen = Function() m.HasMicrophoneSound},
                New ChoiceSetting("source_monitor", Localization.T("Экран")) With {
                    .Description = Localization.T("Какой экран передавать. Если выбрано окно, экран не используется."),
                    .HelpAnchor = "source-group", .Key = "Live_ScreenMonitorIndex",
                    .Choices = Function() MonitorItems(cat),
                    .Read = Function() Known(s.MonitorIndex.ToString(CultureInfo.InvariantCulture), cat.Monitors(), "0"),
                    .Write = Sub(v)
                                 Dim parsed As Integer
                                 If Integer.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, parsed) Then
                                     s.MonitorIndex = parsed
                                     If Not ctx.IsFixture Then s.SaveStored()
                                 End If
                             End Sub,
                    .EnabledWhen = Function() idle() AndAlso s.WindowTitle.Length = 0,
                    .VisibleWhen = isScreen},
                New ChoiceSetting("source_window", Localization.T("Окно")) With {
                    .Description = Localization.T("Показывает одно окно вместо всего экрана. Окно должно быть открыто и не свёрнуто."),
                    .HelpAnchor = "source-group", .Key = "Live_ScreenWindowTitle",
                    .Choices = Function() Items(cat.Windows(s.WindowTitle, s.WindowProcess)),
                    .Read = Function() WindowId(cat, s),
                    .Write = Sub(v)
                                 Dim w As LiveWindowChoice = cat.WindowAt(v)
                                 s.WindowTitle = If(w Is Nothing, "", w.Title)
                                 s.WindowProcess = If(w Is Nothing, "", w.ProcessName)
                                 If Not ctx.IsFixture Then s.SaveStored()
                             End Sub,
                    .Command = RefreshCommand("source_window_refresh", Function() If(ctx.IsFixture, Task.CompletedTask, FillScreenAndClearAsync(ctx, m))),
                    .EnabledWhen = idle, .VisibleWhen = isScreen},
                New ChoiceSetting("source_camera", Localization.T("Камера")) With {
                    .Description = Localization.T("Список камер читается только когда вы выбираете этот источник."),
                    .HelpAnchor = "source-group", .Key = "Live_CameraDeviceIndex",
                    .Choices = Function() CameraItems(cat),
                    .Read = Function() Known(s.CameraIndex.ToString(CultureInfo.InvariantCulture), cat.Cameras(), "-1"),
                    .Write = Sub(v)
                                 If v = "-1" Then Return
                                 Dim parsed As Integer
                                 If Integer.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, parsed) Then
                                     s.CameraIndex = parsed
                                     If Not ctx.IsFixture Then
                                         s.SaveStored()
                                         Fire(cat.FillModesAsync(s.CameraIndex))
                                     End If
                                 End If
                             End Sub,
                    .Command = RefreshCommand("source_camera_refresh", Function() If(ctx.IsFixture, Task.CompletedTask, cat.FillCamerasAsync())),
                    .EnabledWhen = idle, .VisibleWhen = isCamera},
                New ChoiceSetting("source_mode", Localization.T("Режим")) With {
                    .Description = Localization.T("Разрешение и частота кадров камеры. «Авто» - режим по умолчанию."),
                    .HelpAnchor = "source-group", .Key = "Live_CameraModeIndex",
                    .Choices = Function() ModeItems(cat, s.CameraIndex),
                    .Read = Function() Known(s.CameraModeIndex.ToString(CultureInfo.InvariantCulture), cat.Modes(s.CameraIndex), "-1"),
                    .Write = Sub(v)
                                 Dim parsed As Integer
                                 If Integer.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, parsed) Then
                                     s.CameraModeIndex = parsed
                                     If Not ctx.IsFixture Then s.SaveStored()
                                 End If
                             End Sub,
                    .EnabledWhen = idle, .VisibleWhen = isCamera},
                New ChoiceSetting("source_sound", Localization.T("Звук")) With {
                    .Description = Localization.T("Какой звук передавать вместе с изображением."),
                    .HelpAnchor = "source-group",
                    .Style = ChoiceStyle.Radio,
                    .Choices = Function() New ChoiceItem() {
                        New ChoiceItem("system", Localization.T("Системный звук")) With {.AutomationId = "source_sound_system"},
                        New ChoiceItem("microphone", Localization.T("Микрофон")) With {.AutomationId = "source_sound_microphone"},
                        New ChoiceItem("none", Localization.T("Без звука")) With {.AutomationId = "source_sound_none"}},
                    .Read = Function() VideoAudioId(s.VideoAudio),
                    .Write = Sub(v) s.VideoAudio = ParseVideoAudio(v),
                    .EnabledWhen = idle, .VisibleWhen = Function() m.IsVideo},
                New InfoSetting("source_system_note", "") With {
                    .HelpAnchor = "source-group",
                    .Value = Function() Localization.T("Системный звук захватывает всё, что воспроизводит этот ПК, включая саму эту трансляцию, если слушать её на этом же ПК."),
                    .Tone = Function() Tone.Warning,
                    .VisibleWhen = Function() m.UsesSystemAudio AndAlso
                                              Not WasapiAudioSource.SupportsProcessLoopbackExclusion}}}
    End Function

    Private Shared Function KindId(kind As LiveSessionKind) As String
        Select Case kind
            Case LiveSessionKind.SystemAudio : Return "system"
            Case LiveSessionKind.Screen : Return "screen"
            Case LiveSessionKind.Camera : Return "camera"
            Case Else : Return "microphone"
        End Select
    End Function

    ''' <summary>The act that fills a device list (structure 2.4, last paragraph): choosing screen or camera.</summary>
    Friend Shared Sub ApplyKind(ctx As ManagerPageContext, m As LiveBroadcastPageModel, id As String)
        Dim s As LiveSessionState = m.Session
        Dim cat As LiveSourceCatalog = m.Sources
        Select Case id
            Case "system" : s.Kind = LiveSessionKind.SystemAudio
            Case "screen"
                s.Kind = LiveSessionKind.Screen
                If Not ctx.IsFixture Then Fire(FillScreenAndClearAsync(ctx, m))
            Case "camera"
                s.Kind = LiveSessionKind.Camera
                If Not ctx.IsFixture Then
                    Fire(cat.FillCamerasAsync().ContinueWith(Function(t) cat.FillModesAsync(s.CameraIndex)).Unwrap())
                End If
            Case Else : s.Kind = LiveSessionKind.Microphone
        End Select
    End Sub

    Private Shared Async Function FillScreenAndClearAsync(ctx As ManagerPageContext, m As LiveBroadcastPageModel) As Task
        Await m.Sources.FillScreenAsync()
        m.ClearStaleWindow(persist:=Not ctx.IsFixture)
    End Function

    Private Shared Function VideoAudioId(sound As LiveVideoAudioSource) As String
        Select Case sound
            Case LiveVideoAudioSource.SystemAudio : Return "system"
            Case LiveVideoAudioSource.Microphone : Return "microphone"
            Case Else : Return "none"
        End Select
    End Function

    Private Shared Function ParseVideoAudio(id As String) As LiveVideoAudioSource
        Select Case id
            Case "system" : Return LiveVideoAudioSource.SystemAudio
            Case "microphone" : Return LiveVideoAudioSource.Microphone
            Case Else : Return LiveVideoAudioSource.None
        End Select
    End Function

    Private Shared Function RefreshCommand(id As String, fill As Func(Of Task)) As KitCommand
        Return New KitCommand(id, Localization.T("Обновить список"),
            Async Function(c)
                Await fill()
                If c.Session IsNot Nothing Then Await c.Session.RefreshAsync()
            End Function) With {
            .Glyph = "action.refresh", .HelpAnchor = "source-group"}
    End Function

    ''' <summary>Observes a fill: a failed enumeration leaves the previous list and is logged, never shown as an error box.</summary>
    Private Shared Sub Fire(t As Task)
        t.ContinueWith(Sub(x) AppFileLogger.LogException("Live source list", x.Exception.GetBaseException()),
                       TaskContinuationOptions.OnlyOnFaulted)
    End Sub

    Private Shared Function Items(list As IReadOnlyList(Of ChoiceRecord)) As ChoiceItem()
        Return list.Select(Function(r) New ChoiceItem(r.Id, r.Text)).ToArray()
    End Function

    Private Shared Function MonitorItems(cat As LiveSourceCatalog) As ChoiceItem()
        Dim found As ChoiceItem() = Items(cat.Monitors())
        If found.Length > 0 Then Return found
        Return New ChoiceItem() {New ChoiceItem("0", Localization.T("Экран"))}
    End Function

    Private Shared Function CameraItems(cat As LiveSourceCatalog) As ChoiceItem()
        Dim found As ChoiceItem() = Items(cat.Cameras())
        If found.Length > 0 Then Return found
        Return New ChoiceItem() {New ChoiceItem("-1", Localization.T("Камеры не найдены."))}
    End Function

    Private Shared Function ModeItems(cat As LiveSourceCatalog, cameraIndex As Integer) As ChoiceItem()
        Dim auto As New ChoiceItem("-1", Localization.T("Авто"))
        Return {auto}.Concat(Items(cat.Modes(cameraIndex))).ToArray()
    End Function

    ''' <summary>A stored index the new list no longer has falls back (structure 2.4: index 0 / «Авто»).</summary>
    Private Shared Function Known(id As String, list As IReadOnlyList(Of ChoiceRecord), fallback As String) As String
        Return If(list.Any(Function(r) r.Id = id), id, fallback)
    End Function

    Private Shared Function WindowId(cat As LiveSourceCatalog, s As LiveSessionState) As String
        Return cat.FindWindowId(s.WindowTitle, s.WindowProcess)
    End Function

    ' ---- group «Передать другим людям» ------------------------------------------------------------------------------

    Private Shared Function HandoverGroup(ctx As ManagerPageContext, m As LiveBroadcastPageModel) As SettingGroup
        Dim session As LiveBroadcastSession = LiveBroadcastSession.Current
        Dim s As LiveSessionState = m.Session
        Dim ready As Func(Of CommandContext, Boolean) = Function(c) m.OnAir AndAlso m.HandOffReady
        Dim reason As Func(Of CommandContext, String) =
            Function(c) If(Not m.OnAir, Localization.T("Доступно, когда идёт трансляция."), m.HandOffRefusalText())
        ' Off air the link actions are hidden, so the setup rows below are not pushed down by disabled buttons.
        Dim onAir As Func(Of Boolean) = Function() m.OnAir

        Return New SettingGroup("handover", Localization.T("Передать другим людям")) With {
            .InitiallyOpen = False,
            .OpenWhen = Function() As Boolean?
                            If m.Casting Then Return True
                            If m.OnAir Then Return False
                            If m.HasAccountBroadcasts Then Return True
                            Return Nothing
                        End Function,
            .Summary = Function() m.HandoverSummary(),
            .Rows = New SettingBase() {
                New InfoSetting("handover_note", "") With {
                    .HelpAnchor = "handover",
                    .Value = Function() m.HandoverNote(),
                    .Tone = Function() If(m.HandoverNoteIsWarning(), Tone.Warning, Tone.Neutral)},
                Row("handover_link", Localization.T("Кладёт в буфер обмена ссылку на эту трансляцию."),
                    New KitCommand("live_link_copy", Localization.T("Скопировать ссылку на трансляцию"),
                        Function(c) Feedback(c, session.CopyLink(), Localization.T("Ссылка скопирована."))) With {
                        .Glyph = "action.copy", .CanRun = ready, .DisabledReason = reason}, onAir),
                Row("handover_code", Localization.T("Кладёт в буфер обмена код трансляции для импорта в приложении-приёмнике."),
                    New KitCommand("live_code_copy", Localization.T("Скопировать код для импорта"),
                        Function(c) Feedback(c, session.CopyCode(), Localization.T("Код скопирован."))) With {
                        .Glyph = "action.copy", .CanRun = ready, .DisabledReason = reason}, onAir),
                Row("handover_file", Localization.T("Сохраняет файл .fmsbcast с описанием трансляции для импорта."),
                    New KitCommand("live_file_save", Localization.T("Сохранить файл для импорта"),
                        Function(c) SaveFileAsync(c, session)) With {
                        .Glyph = "action.save", .CanRun = ready, .DisabledReason = reason}, onAir),
                Row("handover_qr", Localization.T("Показывает QR-код трансляции для считывания другим устройством."),
                    New KitCommand("live_qr_show", Localization.T("Показать QR-код"),
                        Function(c) ShowQrAsync(c)) With {
                        .Glyph = "action.show-code", .CanRun = ready, .DisabledReason = reason}, onAir),
                Row("handover_password_copy", Localization.T("Пароль не показывается. Передайте его вместе со ссылкой."),
                    New KitCommand("live_password_copy", Localization.T("Скопировать пароль ссылки"),
                        Function(c) Feedback(c, session.CopyPassword(), Localization.T("Пароль скопирован."))) With {
                        .Glyph = "action.copy",
                        .CanRun = Function(c) m.OnAir AndAlso s.EffectiveLinkPassword.Length > 0,
                        .DisabledReason = reason}, onAir),
                Row("handover_password_new", Localization.T("Старый пароль перестаёт открывать трансляцию, идущие просмотры продолжаются."),
                    New KitCommand("live_password_new", Localization.T("Новый пароль ссылки"),
                        Function(c) Feedback(c,
                            If(session.RotateLinkPassword(), "", Localization.T("Не удалось сменить пароль ссылки.")),
                            Localization.T("Пароль ссылки сменён: со старым паролем трансляцию больше не открыть, уже идущие просмотры продолжаются. Передайте новый пароль вместе со ссылкой."))) With {
                        .CanRun = Function(c) m.OnAir AndAlso m.CanRotate,
                        .DisabledReason = reason}, onAir),
                Row("handover_cast", Localization.T("Показывает вашу трансляцию или трансляцию другого устройства учётной записи на выбранном устройстве."),
                    New KitCommand("live_cast", Localization.T("Воспроизвести на другом устройстве.."),
                        Function(c) CastAsync(c, m)) With {
                        .Glyph = "media.play",
                        .LiveCaption = Function() If(m.Casting, Localization.T("Остановить воспроизведение"),
                                                     Localization.T("Воспроизвести на другом устройстве..")),
                        .CanRun = Function(c) m.Casting OrElse (m.ExchangeAgent AndAlso (m.OnAir OrElse m.HasAccountBroadcasts)),
                        .DisabledReason = Function(c) If(Not m.ExchangeAgent, Localization.T("Нужна учётная запись сервера обмена."),
                                                        Localization.T("Нет активных трансляций в учётной записи."))},
                    Function() m.OnAir OrElse m.Casting OrElse m.HasAccountBroadcasts)}}
    End Function

    ''' <summary>One ActionSetting per hand-out command. The button carries the only drawn caption; the row keeps the
    ''' same words for search and accessibility.</summary>
    Private Shared Function Row(id As String, description As String, command As KitCommand,
                                visibleWhen As Func(Of Boolean)) As ActionSetting
        command.HelpAnchor = "handover"
        Return New ActionSetting(id, command.Caption) With {
            .SearchOnlyCaption = True, .VisibleWhen = visibleWhen,
            .Description = description, .HelpAnchor = "handover", .Commands = New KitCommand() {command}}
    End Function

    ''' <summary>"" = success: a toast with the success words; otherwise the sentence in the status line (Warning).</summary>
    Private Shared Function Feedback(c As CommandContext, refusal As String, success As String) As Task
        If refusal.Length = 0 Then
            KitNotices.Show(New NoticeSpec("live_toast", NoticeKind.Toast, Function() success) With {
                .Tone = Tone.Ok, .Timeout = TimeSpan.FromSeconds(5)})
        ElseIf c.Session IsNot Nothing Then
            c.Session.Notify(refusal, Tone.Warning)
        End If
        Return Task.CompletedTask
    End Function

    ''' <summary>The system Save dialog: it shows the folder and asks before it overwrites a file.</summary>
    Private Shared Async Function SaveFileAsync(c As CommandContext, session As LiveBroadcastSession) As Task
        If c.Session Is Nothing Then Return
        Dim dlg As New Microsoft.Win32.SaveFileDialog With {
            .Title = Localization.T("Сохранить файл для импорта"),
            .Filter = "FMS broadcast (*.fmsbcast)|*.fmsbcast",
            .DefaultExt = ".fmsbcast",
            .AddExtension = True,
            .InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            .FileName = session.NextFileName()}
        If Not dlg.ShowDialog().GetValueOrDefault() Then Return
        Await Feedback(c, session.WriteFile(dlg.FileName), Localization.TF("Файл сохранён: {0}", dlg.FileName))
    End Function

    ''' <summary>D8 of structure 2.4. The barcode never carries the link password; the dialog stays secret because a
    ''' sealed broadcast puts its key in the code.</summary>
    Friend Shared Function QrDialog(barcodeText As Func(Of String), qrPng As Func(Of Byte())) As HandOverDialog
        Return New HandOverDialog("live_qr", Localization.T("QR-код трансляции"), Localization.T("Живая трансляция"),
                                  barcodeText) With {
            .IsSecret = True,
            .ShowQr = True,
            .QrImage = Function() BroadcastsPage.PngToImageSource(qrPng())}
    End Function

    Private Shared Async Function ShowQrAsync(c As CommandContext) As Task
        If c.Session Is Nothing Then Return
        Await c.Session.ShowAsync(QrDialog(
            Function() If(LiveBroadcastHost.CurrentState()?.BarcodeText, ""),
            Function() LiveBroadcastSession.Current.QrImage()))
    End Function

    Friend Shared Function BroadcastPicker(targets As IReadOnlyList(Of LiveCastTarget)) As PickerDialog
        Dim list As New ListSpec(Of LiveCastTarget)("live_cast_broadcasts", Function(b) b.BroadcastId,
                Function(ct As CancellationToken) Task.FromResult(targets)) With {
            .Columns = New ListColumn(Of LiveCastTarget)() {
                New ListColumn(Of LiveCastTarget)("title", Localization.T("Название"),
                    Function(b) b.Title) With {.Required = True, .Weight = 2},
                New ListColumn(Of LiveCastTarget)("device", Localization.T("Устройство"),
                    Function(b) b.DeviceName) With {.Weight = 1},
                New ListColumn(Of LiveCastTarget)("program", Localization.T("Программа"),
                    Function(b) ExternalControlWords.ProgramDisplayName(b.Product)) With {.Weight = 1},
                New ListColumn(Of LiveCastTarget)("kind", Localization.T("Тип"),
                    Function(b) LiveCastFlow.ModeDisplayText(b.Mode)) With {.Weight = 1}}}
        Return New PickerDialog("live_cast_broadcast_pick", Localization.T("Выбрать трансляцию.."), PickerKind.Candidates) With {
            .Candidates = list}
    End Function

    Friend Shared Function CastPicker(candidates As IReadOnlyList(Of ExchangeDeviceRecord)) As PickerDialog
        Dim list As New ListSpec(Of ExchangeDeviceRecord)("live_cast_candidates", Function(d) d.DeviceId,
                Function(ct As CancellationToken) Task.FromResult(candidates)) With {
            .Columns = New ListColumn(Of ExchangeDeviceRecord)() {
                New ListColumn(Of ExchangeDeviceRecord)("device", Localization.T("Устройство"),
                    Function(d) If(String.IsNullOrEmpty(d.DeviceName), d.DeviceId, d.DeviceName)) With {.Required = True, .Weight = 2},
                New ListColumn(Of ExchangeDeviceRecord)("program", Localization.T("Программа"),
                    Function(d) ExternalControlWords.ProgramDisplayName(d.Product)) With {.Weight = 1}}}
        Return New PickerDialog("live_cast_pick", Localization.T("Воспроизвести на другом устройстве.."), PickerKind.Candidates) With {
            .Candidates = list}
    End Function

    Private Shared Async Function CastAsync(c As CommandContext, m As LiveBroadcastPageModel) As Task
        If c.Session Is Nothing Then Return
        If m.Casting Then
            Await LiveCastFlow.StopAsync()
            Await c.Session.RefreshAsync()
            Return
        End If
        Dim agent As ExchangeDeviceAgent = ExchangeDeviceHost.Current
        If agent Is Nothing Then
            c.Session.Notify(Localization.T("Нужна учётная запись сервера обмена."), Tone.Warning)
            Return
        End If
        Dim state As LiveProducerState = LiveBroadcastHost.CurrentState()
        Dim targets As List(Of LiveCastTarget) = LiveCastFlow.AvailableBroadcasts(agent, state)
        If targets.Count = 0 Then
            c.Session.Notify(Localization.T("Нет активных трансляций в учётной записи."), Tone.Warning)
            Return
        End If
        Dim chosenBroadcast As LiveCastTarget
        If targets.Count = 1 AndAlso targets(0).IsOwn Then
            chosenBroadcast = targets(0)
        Else
            Dim pickedBroadcast As DialogOutcome = Await c.Session.ShowAsync(BroadcastPicker(targets))
            If Not pickedBroadcast.IsAffirmative OrElse String.IsNullOrEmpty(pickedBroadcast.Picked) Then Return
            chosenBroadcast = targets.FirstOrDefault(Function(b) String.Equals(b.BroadcastId, pickedBroadcast.Picked, StringComparison.Ordinal))
            If chosenBroadcast Is Nothing Then Return
        End If
        Dim candidates As List(Of ExchangeDeviceRecord) = LiveCastFlow.Candidates(agent, chosenBroadcast)
        If candidates Is Nothing OrElse candidates.Count = 0 Then
            c.Session.Notify(Localization.T("Нет доступных устройств для воспроизведения."), Tone.Warning)
            Return
        End If
        Dim picked As DialogOutcome = Await c.Session.ShowAsync(CastPicker(candidates))
        If Not picked.IsAffirmative OrElse String.IsNullOrEmpty(picked.Picked) Then Return
        Dim chosen As ExchangeDeviceRecord = candidates.FirstOrDefault(Function(d) d.DeviceId = picked.Picked)
        If chosen Is Nothing Then Return
        Dim baseReceiverName As String = If(String.IsNullOrEmpty(chosen.DeviceName), chosen.DeviceId, chosen.DeviceName)
        Dim receiverName As String = ExternalControlModel.DeviceWithProgram(baseReceiverName, ExternalControlWords.ProgramDisplayName(chosen.Product))
        Dim result As LiveCastResult = Nothing
        Await c.Session.RunInStatusAsync(Localization.T("Отправка запроса.."),
            Async Function(sink, ct)
                result = Await LiveCastFlow.StartAsync(chosenBroadcast.BroadcastId, chosen.DeviceId, receiverName, ct)
            End Function)
        If result IsNot Nothing AndAlso Not result.Ok AndAlso Not String.IsNullOrEmpty(result.Sentence) Then
            c.Session.Notify(result.Sentence, Tone.Warning)
        End If
        Await c.Session.RefreshAsync()
    End Function

End Class
