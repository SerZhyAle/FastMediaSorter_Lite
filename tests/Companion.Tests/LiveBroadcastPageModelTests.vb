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
        Dim trayContext As New QueuedContext()
        Dim modalContext As New SynchronizationContext()
        Dim previous As SynchronizationContext = SynchronizationContext.Current
        Dim notices As Integer = 0
        Try
            SynchronizationContext.SetSynchronizationContext(If(useCapturedContext, trayContext, modalContext))
            TrayContext.DispatchSourceEndedNotice(trayContext, Sub() notices += 1)

            If Not useCapturedContext Then
                Assert.Equal(0, notices)
                Assert.Single(trayContext.Pending)
                trayContext.Pending.Dequeue().Invoke()
            End If

            Assert.Equal(1, notices)
            Assert.Empty(trayContext.Pending)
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

        session.Kind = LiveSessionKind.SystemAudio
        session.NoSound = False
        Assert.False(model.IsVideo)
        Assert.False(model.NoSound)
        Assert.True(model.HasAudio)
        Assert.False(model.HasMicrophoneSound)

        session.Kind = LiveSessionKind.Screen
        session.NoSound = False
        Assert.True(model.IsVideo)
        Assert.False(model.NoSound)
        Assert.True(model.HasAudio)
        Assert.True(model.HasMicrophoneSound)

        session.NoSound = True
        Assert.True(model.IsVideo)
        Assert.True(model.NoSound)
        Assert.False(model.HasAudio)
        Assert.False(model.HasMicrophoneSound)

        session.Kind = LiveSessionKind.Camera
        session.NoSound = False
        Assert.True(model.IsVideo)
        Assert.True(model.HasAudio)
        Assert.True(model.HasMicrophoneSound)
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

        ' 4. On air with exchange note beats plain
        session.ExchangeNote = "Сервер обмена не внёс эту трансляцию в список (сервер отклонил запрос)."
        Assert.Equal(session.ExchangeNote, InRussian(Function() model.AirStateText()))

        ' 5. On air and casting beats exchange note
        session.CastReceiverId = "dev-1"
        session.CastReceiverName = "TV"
        Assert.Equal("Воспроизводится на: TV", InRussian(Function() model.AirStateText()))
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
            model.OnAir, model.Kind, model.IsVideo, model.NoSound, model.HasAudio, model.HasMicrophoneSound,
            model.HandOffReady, model.CanRotate, model.ExchangeAgent, model.Casting, model.LastRefusal,
            model.AirStateText(), model.AirSummary(), model.SourceSummary(), model.HandoverSummary(), model.OptionsSummary(),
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

End Class
