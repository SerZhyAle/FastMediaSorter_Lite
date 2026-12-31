Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>Facts for stages 16-A1c, 16-D2, 16-E and 16-F: LiveOnAirState, LiveSourceCatalog,
''' LiveBroadcastPageModel and the single stop/exit wiring.</summary>
<Collection(UiLanguageCollection.Name)>
Public Class LiveBroadcastPageModelTests

    <Theory>
    <InlineData(False)>
    <InlineData(True)>
    Public Sub Source_ended_notice_is_delivered_once(useCapturedContext As Boolean)
        Dim queuedCtx As New QueuedContext()
        Dim modalContext As New SynchronizationContext()
        Dim previous As SynchronizationContext = SynchronizationContext.Current
        Dim notices As Integer = 0
        Try
            SynchronizationContext.SetSynchronizationContext(If(useCapturedContext, queuedCtx, modalContext))
            TrayContext.DispatchSourceEndedNotice(queuedCtx, Sub() notices += 1)

            If Not useCapturedContext Then
                Assert.Equal(0, notices)
                Assert.Single(queuedCtx.Pending)
                queuedCtx.Pending.Dequeue().Invoke()
            End If

            Assert.Equal(1, notices)
            Assert.Empty(queuedCtx.Pending)
        Finally
            SynchronizationContext.SetSynchronizationContext(previous)
        End Try
    End Sub

    Private NotInheritable Class QueuedContext
        Inherits SynchronizationContext

        Friend ReadOnly Pending As New Queue(Of Action)()

        Public Overrides Sub Post(callback As SendOrPostCallback, state As Object)
            Pending.Enqueue(Sub() callback(state))
        End Sub
    End Class

    Private Shared Function InRussian(Of T)(work As Func(Of T)) As T
        Dim saved As String = Localization.CurrentCode
        Try
            Localization.CurrentCode = "ru"
            Return work()
        Finally
            Localization.CurrentCode = saved
        End Try
    End Function

    <Fact>
    Public Sub Predicates_hold_for_all_four_source_kinds()
        Dim session As LiveSessionState = LiveSessionState.ForTest()
        Dim air As LiveOnAirState = LiveOnAirState.ForTest()
        Dim cat As New LiveSourceCatalog()
        Dim model As New LiveBroadcastPageModel(session, air, cat,
                                                readState:=Function() Nothing,
                                                readCanRotate:=Function() False,
                                                readHasAgent:=Function() False) With {.AttachLiveEvents = False}

        session.Kind = LiveSessionKind.Microphone
        session.NoSound = True
        Assert.False(model.IsVideo)
        Assert.False(model.NoSound)
        Assert.True(model.HasAudio)
        Assert.True(model.HasMicrophoneSound)
        Assert.False(model.UsesSystemAudio)

        session.Kind = LiveSessionKind.SystemAudio
        session.NoSound = False
        Assert.False(model.IsVideo)
        Assert.False(model.NoSound)
        Assert.True(model.HasAudio)
        Assert.False(model.HasMicrophoneSound)
        Assert.True(model.UsesSystemAudio)

        session.Kind = LiveSessionKind.Screen
        Assert.True(model.IsVideo)
        Assert.Equal(LiveVideoAudioSource.SystemAudio, session.VideoAudio)
        Assert.False(model.NoSound)
        Assert.True(model.HasAudio)
        Assert.False(model.HasMicrophoneSound)
        Assert.True(model.UsesSystemAudio)

        session.ScreenAudio = LiveVideoAudioSource.Microphone
        Assert.False(model.NoSound)
        Assert.True(model.HasAudio)
        Assert.True(model.HasMicrophoneSound)
        Assert.False(model.UsesSystemAudio)

        session.NoSound = True
        Assert.True(model.IsVideo)
        Assert.True(model.NoSound)
        Assert.False(model.HasAudio)
        Assert.False(model.HasMicrophoneSound)
        Assert.False(model.UsesSystemAudio)

        session.NoSound = False
        Assert.Equal(LiveVideoAudioSource.SystemAudio, session.VideoAudio)
        Assert.True(model.UsesSystemAudio)

        session.Kind = LiveSessionKind.Camera
        Assert.True(model.IsVideo)
        Assert.Equal(LiveVideoAudioSource.Microphone, session.VideoAudio)
        Assert.True(model.HasAudio)
        Assert.True(model.HasMicrophoneSound)
        Assert.False(model.UsesSystemAudio)

        session.CameraAudio = LiveVideoAudioSource.SystemAudio
        Assert.True(model.HasAudio)
        Assert.False(model.HasMicrophoneSound)
        Assert.True(model.UsesSystemAudio)

        session.CameraAudio = LiveVideoAudioSource.None
        Assert.True(model.NoSound)
        Assert.False(model.HasAudio)
    End Sub

    <Fact>
    Public Sub AirStateText_follows_the_five_row_priority_table()
        Dim session As LiveSessionState = LiveSessionState.ForTest()
        Dim air As LiveOnAirState = LiveOnAirState.ForTest()
        Dim cat As New LiveSourceCatalog()
        Dim model As New LiveBroadcastPageModel(session, air, cat,
                                                readState:=Function() Nothing,
                                                readCanRotate:=Function() False,
                                                readHasAgent:=Function() False) With {.AttachLiveEvents = False}

        ' 1. Idle, never started
        session.IdleCause = LiveIdleCause.NeverStarted
        Assert.Equal("Трансляция не начата.", InRussian(Function() model.AirStateText()))

        ' 2. Idle, stopped (and source ended shows the same stopped line while cause is in air_last)
        session.IdleCause = LiveIdleCause.Stopped
        Assert.Equal("Трансляция остановлена.", InRussian(Function() model.AirStateText()))
        session.IdleCause = LiveIdleCause.SourceEnded
        Assert.Equal("Трансляция остановлена.", InRussian(Function() model.AirStateText()))

        ' 3. On air, plain
        air.SetForTest(True, "Экран", New DateTime(2026, 11, 25, 14, 0, 0, DateTimeKind.Utc), 1)
        Assert.Equal("Идёт живая трансляция - Экран.", InRussian(Function() model.AirStateText()))

        ' 4. FMSWIN-1606: the refusal belongs to the server line, not to the state row
        session.ExchangeNote = "Сервер обмена не внёс эту трансляцию в список (сервер отклонил запрос)."
        Assert.Equal("Идёт живая трансляция - Экран.", InRussian(Function() model.AirStateText()))

        ' 5. On air and casting beats plain
        session.CastReceiverId = "dev-1"
        session.CastReceiverName = "TV"
        Assert.Equal("Воспроизводится на: TV", InRussian(Function() model.AirStateText()))
    End Sub

    <Fact>
    Public Sub ServerLine_names_the_state_of_the_announcement()
        Dim session As LiveSessionState = LiveSessionState.ForTest()
        Dim air As LiveOnAirState = LiveOnAirState.ForTest()
        Dim listed As Boolean = False
        Dim hasAgent As Boolean = True
        Dim model As New LiveBroadcastPageModel(session, air, New LiveSourceCatalog(),
                                                readState:=Function() Nothing,
                                                readCanRotate:=Function() False,
                                                readHasAgent:=Function() hasAgent,
                                                readServerStatus:=Function() Nothing,
                                                readServerAnswer:=Function(id) (listed, CType(Nothing, ExchangeRefusal?))) With {.AttachLiveEvents = False}

        Assert.Equal("", model.ServerLine().Text)
        air.SetForTest(True, "Экран", New DateTime(2026, 11, 25, 14, 0, 0, DateTimeKind.Utc), 1)
        Assert.Equal("Трансляция объявляется на сервере..", InRussian(Function() model.ServerLine().Text))
        session.ExchangeNote = "refused"
        Assert.Equal(LiveServerTone.Failed, model.ServerLine().Tone)
        listed = True
        Assert.Equal("Трансляция на сервере.", InRussian(Function() model.ServerLine().Text))
        hasAgent = False
        Assert.Equal("Трансляция доступна только в этой сети.", InRussian(Function() model.ServerLine().Text))
    End Sub

    <Fact>
    Public Sub Idle_account_broadcasts_and_third_party_casting_update_state_and_handover_text()
        Dim session As LiveSessionState = LiveSessionState.ForTest()
        Dim air As LiveOnAirState = LiveOnAirState.ForTest()
        Dim cat As New LiveSourceCatalog()
        Dim accountList As New List(Of ExchangeBroadcastRecord) From {
            New ExchangeBroadcastRecord("{}", "bc-mark", "dev-mark", "AUDIO_ONLY", "MARK")
        }
        Dim model As New LiveBroadcastPageModel(session, air, cat,
                                                readState:=Function() Nothing,
                                                readCanRotate:=Function() False,
                                                readHasAgent:=Function() True,
                                                readAccountBroadcasts:=Function() accountList) With {.AttachLiveEvents = False}

        Assert.False(model.OnAir)
        Assert.True(model.HasAccountBroadcasts)
        Assert.Equal("В учётной записи есть активные трансляции. Вы можете воспроизвести их на другом устройстве.", InRussian(Function() model.HandoverNote()))
        Assert.Equal("Воспроизвести на другом устройстве..", InRussian(Function() model.HandoverSummary()))

        session.CastBroadcastId = "bc-mark"
        session.CastReceiverId = "dev-phone"
        session.CastReceiverName = "Pixel 8"
        Assert.True(model.Casting)
        Assert.Equal("Воспроизводится на: Pixel 8", InRussian(Function() model.AirStateText()))
        Assert.Equal("Воспроизводится на: Pixel 8", InRussian(Function() model.AirSummary()))
        Assert.Equal("Воспроизводится на: Pixel 8", InRussian(Function() model.HandoverNote()))
        Assert.Equal("Воспроизводится на: Pixel 8", InRussian(Function() model.HandoverSummary()))
    End Sub

    <Fact>
    Public Sub GainText_and_ElapsedText_format_invariantly()
        Assert.Equal("x1.0", LiveBroadcastPageModel.GainText(1.0))
        Assert.Equal("x2.5", LiveBroadcastPageModel.GainText(2.5))
        Assert.Equal("1:02:05", LiveOnAirState.ElapsedText(TimeSpan.FromSeconds(3725)))
        Assert.Equal("0:00:00", LiveOnAirState.ElapsedText(TimeSpan.FromSeconds(-10)))
    End Sub

    <Fact>
    Public Sub Construction_and_predicates_never_enumerate_devices()
        Dim calls As Integer = 0
        Dim cat As New LiveSourceCatalog(
            enumerateMonitors:=Function()
                                   calls += 1
                                   Return New List(Of LiveScreenMonitor)()
                               End Function,
            enumerateWindows:=Function()
                                  calls += 1
                                  Return New List(Of LiveWindowChoice)()
                              End Function,
            enumerateCameras:=Function()
                                  calls += 1
                                  Return New List(Of LiveCameraDevice)()
                              End Function,
            enumerateModes:=Function(idx)
                                calls += 1
                                Return New List(Of LiveCameraMode)()
                            End Function)
        Dim session As LiveSessionState = LiveSessionState.ForTest()
        Dim air As LiveOnAirState = LiveOnAirState.ForTest()
        Dim model As New LiveBroadcastPageModel(session, air, cat,
                                                readState:=Function() Nothing,
                                                readCanRotate:=Function() False,
                                                readHasAgent:=Function() False) With {.AttachLiveEvents = False}

        Dim unused As Object() = {
            model.OnAir, model.Kind, model.IsVideo, model.NoSound, model.HasAudio, model.HasMicrophoneSound, model.UsesSystemAudio,
            model.HandOffReady, model.CanRotate, model.ExchangeAgent, model.Casting, model.LastRefusal,
            model.UploadBytesPerSecond(), model.UploadRateText(),
            model.OwnDevicesText(), model.AirStateText(), model.AirSummary(), model.SourceSummary(), model.HandoverSummary(), model.OptionsSummary(),
            cat.Monitors(), cat.Windows("", ""), cat.Cameras(), cat.Modes(0), cat.WindowAt("")
        }
        Assert.NotNull(unused)
        Assert.Equal(0, calls)
    End Sub

    <Fact>
    Public Async Function Subscribe_delivers_catalog_filled_and_leaves_no_handler_after_dispose() As Task
        Dim cat As New LiveSourceCatalog(
            enumerateMonitors:=Function() New List(Of LiveScreenMonitor) From {
                New LiveScreenMonitor With {.Index = 0, .Width = 1920, .Height = 1080, .IsPrimary = True}},
            enumerateWindows:=Function() New List(Of LiveWindowChoice) From {
                New LiveWindowChoice With {.Title = "Notes", .ProcessName = "notepad"}})
        Dim session As LiveSessionState = LiveSessionState.ForTest()
        Dim air As LiveOnAirState = LiveOnAirState.ForTest()
        Dim model As New LiveBroadcastPageModel(session, air, cat,
                                                readState:=Function() Nothing,
                                                readCanRotate:=Function() False,
                                                readHasAgent:=Function() False) With {.AttachLiveEvents = False}

        Dim hits As Integer = 0
        Dim subHandle As IDisposable = model.Subscribe(Sub() hits += 1)
        Await cat.FillScreenAsync()
        Assert.Equal(1, hits)
        Assert.Null(cat.WindowAt(""))
        Assert.Equal("Notes", cat.WindowAt("0").Title)

        air.SetForTest(True, "Экран", DateTime.UtcNow, 1)
        Assert.Equal(2, hits)

        subHandle.Dispose()
        Await cat.FillScreenAsync()
        air.SetForTest(False, "", DateTime.MinValue, 0)
        Assert.Equal(2, hits)
    End Function

    <Fact>
    Public Sub StateChanged_fires_on_start_and_not_on_listener_only_change_and_detach_cleans_up()
        Dim stateHits As Integer = 0
        Dim handler As Action = Sub() stateHits += 1
        LiveOnAirState.Current.Detach()
        LiveOnAirState.Current.SetForTest(False, "", DateTime.MinValue, 0)
        AddHandler LiveBroadcastHost.StateChanged, handler
        Try
            LiveOnAirState.Current.Attach()
            Dim started As New DateTime(2026, 11, 25, 14, 0, 0, DateTimeKind.Utc)
            LiveOnAirState.Current.SetForTest(True, "Микрофон", started, 0)
            Assert.Equal(1, stateHits)

            ' Listener-only update must not fire StateChanged.
            LiveOnAirState.Current.SetForTest(True, "Микрофон", started, 3)
            Assert.Equal(1, stateHits)

            LiveOnAirState.Current.Detach()
            LiveOnAirState.Current.SetForTest(False, "", DateTime.MinValue, 0)
            Assert.Equal(1, stateHits)
        Finally
            RemoveHandler LiveBroadcastHost.StateChanged, handler
            LiveOnAirState.Current.Detach()
            LiveOnAirState.Current.SetForTest(False, "", DateTime.MinValue, 0)
        End Try
    End Sub

    <Fact>
    Public Sub Refused_handover_returns_refusal_sentence_and_warning_flag()
        Dim session As LiveSessionState = LiveSessionState.ForTest()
        Dim air As LiveOnAirState = LiveOnAirState.ForTest()
        Dim cat As New LiveSourceCatalog()
        Dim stateWithoutHandOff As New LiveProducerState With {.Running = True, .DescriptorJson = "", .BarcodeText = ""}
        air.SetForTest(True, "Микрофон", DateTime.UtcNow, 0)
        Dim model As New LiveBroadcastPageModel(session, air, cat,
                                                readState:=Function() stateWithoutHandOff,
                                                readCanRotate:=Function() False,
                                                readHasAgent:=Function() False) With {.AttachLiveEvents = False}

        Dim expected As String = InRussian(Function() LiveStartRefusals.HandOffRefusal(stateWithoutHandOff))
        Assert.Equal(expected, InRussian(Function() model.HandoverNote()))
        Assert.True(model.HandoverNoteIsWarning())
    End Sub

    <Fact>
    Public Sub On_air_handover_note_says_the_password_travels_separately()
        Dim session As LiveSessionState = LiveSessionState.ForTest()
        Dim air As LiveOnAirState = LiveOnAirState.ForTest()
        Dim ready As New LiveProducerState With {.Running = True, .DescriptorJson = "{}", .BarcodeText = "code"}
        air.SetForTest(True, "Микрофон", DateTime.UtcNow, 0)
        Dim model As New LiveBroadcastPageModel(session, air, New LiveSourceCatalog(),
                                                readState:=Function() ready,
                                                readCanRotate:=Function() False,
                                                readHasAgent:=Function() False) With {.AttachLiveEvents = False}

        session.NoPassword = False
        session.LinkPassword = "secret12"
        Assert.Equal("Пароль не входит в ссылку, код, файл и QR-код. Передайте его зрителям отдельно.", InRussian(Function() model.HandoverNote()))

        session.NoPassword = True
        Assert.Equal("Пароль не задан: посмотреть сможет любой, у кого есть ссылка, код, файл или QR-код.", InRussian(Function() model.HandoverNote()))
    End Sub

    <Fact>
    Public Async Function Window_choices_show_the_program_name_only_for_equal_titles() As Task
        Dim cat As New LiveSourceCatalog(
            enumerateMonitors:=Function() New List(Of LiveScreenMonitor)(),
            enumerateWindows:=Function() New List(Of LiveWindowChoice) From {
                New LiveWindowChoice With {.Title = "Notes", .ProcessName = "notepad"},
                New LiveWindowChoice With {.Title = "Report", .ProcessName = "winword"},
                New LiveWindowChoice With {.Title = "Report", .ProcessName = "excel"}})
        Await cat.FillScreenAsync()

        Dim texts As String() = cat.Windows("", "").Skip(1).Select(Function(c) c.Text).ToArray()

        Assert.Equal(New String() {"Notes", "Report - winword", "Report - excel"}, texts)
    End Function

    <Fact>
    Public Async Function ClearStaleWindow_preserves_open_and_unfilled_targets_and_clears_absent_ones() As Task
        Dim openWindows As New List(Of LiveWindowChoice) From {
            New LiveWindowChoice With {.Title = "Notes", .ProcessName = "Notepad"},
            New LiveWindowChoice With {.Title = "Minimized App", .ProcessName = "app", .IsMinimized = True}
        }
        Dim cat As New LiveSourceCatalog(
            enumerateMonitors:=Function() New List(Of LiveScreenMonitor)(),
            enumerateWindows:=Function() openWindows)
        Dim session As LiveSessionState = LiveSessionState.ForTest()
        session.WindowTitle = "Closed Window"
        session.WindowProcess = "closed"
        Dim model As New LiveBroadcastPageModel(session, LiveOnAirState.ForTest(), cat,
                                                readState:=Function() Nothing,
                                                readCanRotate:=Function() False,
                                                readHasAgent:=Function() False) With {.AttachLiveEvents = False}

        ' Before any screen snapshot, the remembered window must not be cleared.
        Assert.False(cat.HasWindowsSnapshot)
        Assert.False(model.ClearStaleWindow(persist:=False))
        Assert.Equal("Closed Window", session.WindowTitle)

        ' Once filled, an absent window is cleared before subscribers refresh.
        Dim seenTitleOnNotify As String = "unset"
        Using subHandle As IDisposable = model.Subscribe(Sub() seenTitleOnNotify = session.WindowTitle)
            Await cat.FillScreenAsync()
        End Using
        Assert.True(cat.HasWindowsSnapshot)
        Assert.Equal("", seenTitleOnNotify)
        Assert.Equal("", session.WindowTitle)
        Assert.Equal("", session.WindowProcess)
        Assert.False(model.ClearStaleWindow(persist:=False))

        ' Open window matches with case-insensitive process name and is kept.
        session.WindowTitle = "Notes"
        session.WindowProcess = "notepad"
        Assert.Equal("0", cat.FindWindowId(session.WindowTitle, session.WindowProcess))
        Assert.False(model.ClearStaleWindow(persist:=False))
        Assert.Equal("Notes", session.WindowTitle)

        ' Minimized window remains in the snapshot and is kept (user may restore it before Start).
        session.WindowTitle = "Minimized App"
        session.WindowProcess = "app"
        Assert.Equal("1", cat.FindWindowId(session.WindowTitle, session.WindowProcess))
        Assert.False(model.ClearStaleWindow(persist:=False))
        Assert.Equal("Minimized App", session.WindowTitle)

        ' Orphan process name with empty title is also cleared once a snapshot exists.
        session.WindowTitle = ""
        session.WindowProcess = "stale"
        Assert.True(model.ClearStaleWindow(persist:=False))
        Assert.Equal("", session.WindowProcess)
    End Function

    <Fact>
    Public Sub UploadRate_formats_plain_localized_units_and_reads_live_state()
        Dim savedLang As String = Localization.CurrentCode
        Dim savedCulture As System.Globalization.CultureInfo = System.Globalization.CultureInfo.CurrentCulture
        Try
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture
            Localization.CurrentCode = "en"
            Assert.Equal("0 B/s", LiveBroadcastPageModel.FormatUploadRate(-5L))
            Assert.Equal("0 B/s", LiveBroadcastPageModel.FormatUploadRate(0L))
            Assert.Equal("512 B/s", LiveBroadcastPageModel.FormatUploadRate(512L))
            Assert.Equal("1.5 KB/s", LiveBroadcastPageModel.FormatUploadRate(1536L))
            Assert.Equal("2.5 MB/s", LiveBroadcastPageModel.FormatUploadRate(CLng(2.5 * 1024.0 * 1024.0)))

            Localization.CurrentCode = "ru"
            Assert.Equal("0 Б/с", LiveBroadcastPageModel.FormatUploadRate(0L))
            Assert.Equal("256.0 КБ/с", LiveBroadcastPageModel.FormatUploadRate(262144L))
            Assert.Equal("1.0 МБ/с", LiveBroadcastPageModel.FormatUploadRate(1024L * 1024L))

            Dim session As LiveSessionState = LiveSessionState.ForTest()
            Dim air As LiveOnAirState = LiveOnAirState.ForTest()
            Dim cat As New LiveSourceCatalog()
            Dim state As New LiveProducerState With {.Running = True, .UploadBytesPerSecond = 262144L}
            Dim model As New LiveBroadcastPageModel(session, air, cat,
                                                    readState:=Function() state,
                                                    readCanRotate:=Function() False,
                                                    readHasAgent:=Function() False) With {.AttachLiveEvents = False}
            Localization.CurrentCode = "en"
            Assert.Equal(262144L, model.UploadBytesPerSecond())
            Assert.Equal("256.0 KB/s", model.UploadRateText())

            state.Running = False
            Assert.Equal(0L, model.UploadBytesPerSecond())
            Assert.Equal("0 B/s", model.UploadRateText())
        Finally
            System.Globalization.CultureInfo.CurrentCulture = savedCulture
            Localization.CurrentCode = savedLang
        End Try
    End Sub

    <Fact>
    Public Sub Source_guards_hold_setfortest_device_enumeration_and_single_stop_path()
        ' 1. SetForTest( appears in no SM/ file other than Core\LiveOnAirState.vb (16-A1c).
        For Each src As String In ExchangeTestSupport.CompanionSources()
            Dim fileName As String = Path.GetFileName(src)
            If String.Equals(fileName, "LiveOnAirState.vb", StringComparison.OrdinalIgnoreCase) Then Continue For
            Dim code As String = ExchangeTestSupport.CodeOnly(File.ReadAllText(src))
            Assert.DoesNotContain("SetForTest(", code)
        Next

        ' 2. LivePageSource.vb never enumerates devices directly (16-D2).
        Dim liveSourceCode As String = ExchangeTestSupport.CodeOnly(ExchangeTestSupport.ReadSource("Ui\Pages\LivePageSource.vb"))
        Assert.DoesNotContain("EnumerateMonitors", liveSourceCode)
        Assert.DoesNotContain("EnumerateCameras", liveSourceCode)
        Assert.DoesNotContain("EnumerateModes", liveSourceCode)
        Assert.DoesNotContain("LiveWindowCatalog.Pick", liveSourceCode)

        ' 3. ShellActions.vb stops via LiveBroadcastHost.StopOnAir(); TrayContext.vb has no Controller().Stop( (16-E).
        Dim shellActions As String = ExchangeTestSupport.CodeOnly(ExchangeTestSupport.ReadSource("Core\ShellActions.vb"))
        Assert.Contains("LiveBroadcastHost.StopOnAir()", shellActions)

        Dim tray As String = ExchangeTestSupport.CodeOnly(ExchangeTestSupport.ReadSource("TrayContext.vb"))
        Assert.DoesNotContain("Controller().Stop(", tray)

        ' 4. TrayContext.AppCommands.vb and OnExitClicked call StopLiveThenExit() (16-F).
        Dim appCmds As String = ExchangeTestSupport.CodeOnly(ExchangeTestSupport.ReadSource("TrayContext.AppCommands.vb"))
        Assert.Contains("StopLiveThenExit()", appCmds)

        Dim exitIdx As Integer = tray.IndexOf("Sub OnExitClicked()", StringComparison.Ordinal)
        Assert.True(exitIdx >= 0, "OnExitClicked not found in TrayContext.vb")
        Dim exitEnd As Integer = tray.IndexOf("End Sub", exitIdx, StringComparison.Ordinal)
        Dim exitBody As String = tray.Substring(exitIdx, exitEnd - exitIdx)
        Assert.Contains("StopLiveThenExit()", exitBody)
    End Sub

    <Fact>
    Public Sub Own_devices_notice_and_localized_default_source_names_follow_ui_language()
        Dim savedLang As String = Localization.CurrentCode
        Try
            Dim session As LiveSessionState = LiveSessionState.ForTest()
            Dim air As LiveOnAirState = LiveOnAirState.ForTest()
            Dim hasAgent As Boolean = True
            Dim model As New LiveBroadcastPageModel(session, air, New LiveSourceCatalog(),
                                                    readState:=Function() Nothing,
                                                    readCanRotate:=Function() False,
                                                    readHasAgent:=Function() hasAgent) With {.AttachLiveEvents = False}

            Localization.CurrentCode = "ru"
            Assert.True(model.ShowOwnDevicesNotice)
            Assert.Equal("Ваши устройства увидят трансляцию сами: откройте на них StreamsPlayer или FMS.", model.OwnDevicesText())
            Assert.Equal("Экран STAGING", ScreenCaptureSource.DefaultDisplayName("STAGING", 0))
            Assert.Equal("Монитор 1", ScreenCaptureSource.DefaultDisplayName("", 0))
            Assert.Equal("Системный звук", WasapiAudioSource.DefaultDisplayName(True))
            Assert.Equal("Микрофон", WasapiAudioSource.DefaultDisplayName(False))
            Assert.Equal("USB Cam", CameraCaptureSource.DefaultDisplayName("USB Cam", 0))
            Assert.Equal("Камера 1", CameraCaptureSource.DefaultDisplayName("", 0))

            air.SetForTest(True, "Экран STAGING", DateTime.UtcNow, 0)
            Assert.True(model.ShowOwnDevicesNotice)
            Assert.Equal("Ваши устройства уже видят трансляцию: откройте на них StreamsPlayer или FMS", model.OwnDevicesText())

            session.ExchangeNote = "Refused."
            Assert.False(model.ShowOwnDevicesNotice)
            session.ExchangeNote = ""

            hasAgent = False
            Assert.False(model.ShowOwnDevicesNotice)

            Localization.CurrentCode = "en"
            hasAgent = True
            Assert.Equal("Your devices see it now: open StreamsPlayer or FMS on them", model.OwnDevicesText())
            Assert.Equal("Screen of STAGING", ScreenCaptureSource.DefaultDisplayName("STAGING", 0))
            Assert.Equal("Screen 1", ScreenCaptureSource.DefaultDisplayName("", 0))
            Assert.Equal("System audio", WasapiAudioSource.DefaultDisplayName(True))
            Assert.Equal("Microphone", WasapiAudioSource.DefaultDisplayName(False))
            Assert.Equal("Camera 1", CameraCaptureSource.DefaultDisplayName("", 0))

            air.SetForTest(False, "", DateTime.MinValue, 0)
            Assert.Equal("Your devices see the broadcast by themselves: open StreamsPlayer or FMS on them.", model.OwnDevicesText())
        Finally
            Localization.CurrentCode = savedLang
        End Try
    End Sub

    <Fact>
    Public Sub ListenersText_and_AirSummary_use_relay_count_only_when_known()
        Dim savedLang As String = Localization.CurrentCode
        Try
            Localization.CurrentCode = "en"
            Dim session As LiveSessionState = LiveSessionState.ForTest()
            Dim air As LiveOnAirState = LiveOnAirState.ForTest()
            Dim state As New LiveProducerState With {.Running = True, .RelayUrl = "https://exchange.example.net/v2/b/b1/stream"}
            Dim model As New LiveBroadcastPageModel(session, air, New LiveSourceCatalog(),
                                                    readState:=Function() state,
                                                    readCanRotate:=Function() False,
                                                    readHasAgent:=Function() True) With {.AttachLiveEvents = False}

            ' No relay figure yet -> keep honest disclaimer and local count only in summary.
            air.SetForTest(True, "Screen 1", DateTime.UtcNow, 1)
            Assert.Equal(Localization.TF("{0} (зрители через сервер не учитываются)", 1), model.ListenersText())
            Assert.Contains("1", model.AirSummary())

            ' Relay reports 0 -> plain combined count (1), no disclaimer.
            air.SetRelayListeners(0)
            Assert.Equal("1", model.ListenersText())

            ' Relay reports 2 -> combined count 3 in both row and summary.
            air.SetRelayListeners(2)
            Assert.Equal("3", model.ListenersText())
            Assert.Contains("3", model.AirSummary())

            ' Control stream lost -> cleared back to Nothing, disclaimer returns.
            air.SetRelayListeners(Nothing)
            Assert.Equal(Localization.TF("{0} (зрители через сервер не учитываются)", 1), model.ListenersText())
        Finally
            Localization.CurrentCode = savedLang
        End Try
    End Sub

    <Fact>
    Public Sub Fresh_live_session_has_no_source_chosen_and_never_defaults_to_microphone()
        Dim savedLang As String = Localization.CurrentCode
        Try
            Localization.CurrentCode = "en"
            Dim session As LiveSessionState = LiveSessionState.ForTest()
            Dim air As LiveOnAirState = LiveOnAirState.ForTest()
            Dim model As New LiveBroadcastPageModel(session, air, New LiveSourceCatalog(),
                                                    readState:=Function() Nothing,
                                                    readCanRotate:=Function() False,
                                                    readHasAgent:=Function() False) With {.AttachLiveEvents = False}
            Assert.False(session.SourceChosen)
            Assert.False(model.SourceChosen)
            Assert.False(model.IsVideo)
            Assert.False(model.HasAudio)
            Assert.False(model.HasMicrophoneSound)
            Assert.False(model.UsesSystemAudio)
            Assert.Equal("Not chosen", model.SourceSummary())

            session.Kind = LiveSessionKind.Screen
            Assert.True(session.SourceChosen)
            Assert.True(model.SourceChosen)
            Assert.Equal("Screen", model.SourceSummary())
        Finally
            Localization.CurrentCode = savedLang
        End Try
    End Sub

End Class
