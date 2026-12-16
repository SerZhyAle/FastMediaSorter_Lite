Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Sza.UiKit.Model

''' <summary>Fixture data for stages 16-B, 16-C, 16-D1, 16-D2 and 16-E (pages broadcasts and live).</summary>
Friend NotInheritable Class ManagerBroadcasts

        Private Shared ReadOnly FixedNowUtc As New DateTime(2026, 11, 25, 14, 12, 34, DateTimeKind.Utc)
        Private Shared ReadOnly FixedStartedUtc As New DateTime(2026, 11, 25, 14, 0, 0, DateTimeKind.Utc)

        Private Sub New()
        End Sub

        Friend Shared Sub Apply(ctx As ManagerPageContext, normalized As String)
            ApplyBroadcasts(ctx, normalized)
            ApplyLive(ctx, normalized)
        End Sub

        Private Shared Sub ApplyBroadcasts(ctx As ManagerPageContext, normalized As String)
            Dim isOff As Boolean = String.Equals(normalized, "off", StringComparison.Ordinal) OrElse
                                   String.Equals(normalized, "gate-off", StringComparison.Ordinal) OrElse
                                   String.Equals(normalized, "fresh", StringComparison.Ordinal)
            Dim isEmpty As Boolean = String.Equals(normalized, "empty", StringComparison.Ordinal)
            Dim isLoading As Boolean = String.Equals(normalized, "loading", StringComparison.Ordinal)
            Dim isFailed As Boolean = String.Equals(normalized, "failed", StringComparison.Ordinal)

            Dim status As New WorkerStatus With {
                .Running = Not isOff,
                .ListenPort = 2222,
                .BroadcastSupported = Not isOff,
                .BroadcastEnabled = Not isOff AndAlso Not isEmpty AndAlso Not isFailed,
                .BroadcastPort = If(Not isOff AndAlso Not isEmpty AndAlso Not isFailed, 8090, 0),
                .BroadcastReachability = New WorkerReachability With {
                    .LanAddress = "192.168.1.20"
                }
            }

            Dim rows As WorkerBroadcast() = If(isEmpty OrElse isLoading OrElse isOff OrElse isFailed,
                                               Array.Empty(Of WorkerBroadcast)(),
                                               SampleBroadcasts())

            Dim model As New BroadcastsPageModel(
                initialStatus:=status,
                getStatusAsync:=Function()
                                    If isFailed Then Return Task.FromResult(Of WorkerStatus)(Nothing)
                                    Return Task.FromResult(status)
                                End Function,
                listAsync:=Function()
                               If isFailed Then Return Task.FromResult(New WorkerResponse With {.Ok = False, .Error = "fixture failure"})
                               Return Task.FromResult(New WorkerResponse With {.Ok = True, .Broadcasts = rows.ToList()})
                           End Function,
                setPolicyAsync:=Function(en)
                                    status.BroadcastEnabled = en
                                    Return Task.FromResult(New WorkerResponse With {.Ok = True})
                                End Function,
                refreshBroadcastAsync:=Function(id) Task.FromResult(New WorkerResponse With {.Ok = True}),
                revokeBroadcastAsync:=Function(id) Task.FromResult(New WorkerResponse With {.Ok = True}))

            If isFailed Then
                model.SeedForTest(status, Array.Empty(Of WorkerBroadcast)(), degraded:=True,
                                  degradedText:=BroadcastMessages.Text(BroadcastNoticeReason.Failed))
            Else
                model.SeedForTest(status, rows, degraded:=False, degradedText:="")
            End If

            ctx.Broadcasts = model
            ctx.ReadBroadcastsOffered = Function() Not isOff AndAlso ctx.Parts IsNot Nothing AndAlso ctx.Parts.Has("sharing")
            ctx.BroadcastLanOnlyDefault = Function() True
            ctx.BroadcastCreateRunAsync = Function(req, st, ct)
                                              Return Task.FromResult(New BroadcastCreateOutcome With {
                                                  .Ok = True,
                                                  .Broadcast = SampleBroadcasts()(0)
                                              })
                                          End Function
        End Sub

        Private Shared Sub ApplyLive(ctx As ManagerPageContext, normalized As String)
            Dim session As LiveSessionState = LiveSessionState.ForTest()
            session.AudioPort = LiveProducerContract.DefaultAudioPort
            session.AudioBitrateKbps = LiveProducerContract.DefaultAudioBitrateKbps
            session.MicrophoneGain = 1.0
            session.MaxListeners = 0
            session.ShowCursor = True
            session.AllowLanVideoViewers = False
            session.OnAirChip = True
            session.Title = "Studio stream"

            Dim air As LiveOnAirState = LiveOnAirState.ForTest()
            Dim sources As New LiveSourceCatalog(
                enumerateMonitors:=Function() New List(Of LiveScreenMonitor)(),
                enumerateWindows:=Function() New List(Of LiveWindowChoice)(),
                enumerateCameras:=Function() New List(Of LiveCameraDevice)(),
                enumerateModes:=Function(idx) New List(Of LiveCameraMode)())

            Dim producerState As LiveProducerState = Nothing
            Dim canRotate As Boolean = False
            Dim hasAgent As Boolean = True

            Select Case normalized
                Case "expanded"
                    session.Kind = LiveSessionKind.Screen
                    session.LinkPassword = "sample-secret"
                    session.OnAirBroadcastId = "bc-live-fixture"
                    session.MonitorIndex = 0
                    sources.SeedForTest(
                        monitors:=New LiveScreenMonitor() {
                            New LiveScreenMonitor With {.Index = 0, .Width = 1920, .Height = 1080, .IsPrimary = True},
                            New LiveScreenMonitor With {.Index = 1, .Width = 2560, .Height = 1440, .IsPrimary = False}},
                        windows:=New LiveWindowChoice() {
                            New LiveWindowChoice With {.Title = "Presentation - Slide 1", .ProcessName = "presenter"},
                            New LiveWindowChoice With {.Title = "Media Player", .ProcessName = "player"}})
                    air.SetForTest(True, Localization.T("Экран"), FixedStartedUtc, 2)
                    producerState = New LiveProducerState With {
                        .Running = True,
                        .BroadcastId = "bc-live-fixture",
                        .SourceName = Localization.T("Экран"),
                        .StartedAtUtc = FixedStartedUtc,
                        .Listeners = 2,
                        .UploadBytesPerSecond = 262144L,
                        .Port = LiveProducerContract.DefaultAudioPort,
                        .DescriptorJson = "{""fixture"":true}",
                        .BarcodeText = "fmsbcast:fixture",
                        .LanEndpointOn = True
                    }
                    canRotate = True

                Case "broken"
                    session.Kind = LiveSessionKind.Camera
                    session.LastRefusal = LiveStartRefusals.Sentence(
                        LiveStartResult.Failed(LiveStartRefusal.PortTaken),
                        LiveProducerContract.DefaultAudioPort, False, False)
                    session.IdleCause = LiveIdleCause.NeverStarted

                Case "pending"
                    Dim dv As New DraftValues()
                    dv.Bind("options_port", Function() CObj(session.AudioPort))
                    dv.Bind("options_lan_viewers", Function() CObj(session.AllowLanVideoViewers))
                    dv.SetPending("options_port", LiveProducerContract.DefaultAudioPort + 1)
                    ctx.LiveDraftValues = dv

                Case "invalid"
                    Dim dv As New DraftValues()
                    dv.Bind("options_port", Function() CObj(session.AudioPort))
                    dv.Bind("options_lan_viewers", Function() CObj(session.AllowLanVideoViewers))
                    dv.SetPending("options_port", 80)
                    ctx.LiveDraftValues = dv

                Case Else
                    ctx.LiveDraftValues = Nothing
            End Select

            Dim model As New LiveBroadcastPageModel(
                session, air, sources,
                readState:=Function() producerState,
                readCanRotate:=Function() canRotate,
                readHasAgent:=Function() hasAgent,
                clockUtc:=Function() FixedNowUtc,
                readAccountBroadcasts:=Function() Array.Empty(Of ExchangeBroadcastRecord)()) With {
                    .AttachLiveEvents = False,
                    .LevelPeak = If(String.Equals(normalized, "expanded", StringComparison.Ordinal), 0.42, 0.0)
                }

            ctx.LiveSources = sources
            ctx.Live = model
            ctx.LiveAirToggle = Nothing
            ctx.ReadLiveOffered = Function() ctx.Parts IsNot Nothing AndAlso ctx.Parts.Has("sharing")
        End Sub

        Private Shared Function SampleBroadcasts() As WorkerBroadcast()
            Return New WorkerBroadcast() {
                New WorkerBroadcast With {
                    .Id = "bc-folder-1",
                    .Token = "abcdef1234567890",
                    .Kind = "folder",
                    .HostPath = "D:\Media\Podcasts",
                    .Title = "Podcasts",
                    .ItemCount = 12,
                    .CreatedAt = "2026-11-25T10:15:00Z",
                    .ExpiresAt = "2026-11-26T10:15:00Z",
                    .Hits = 18,
                    .BytesServed = 148500000L,
                    .Expired = False},
                New WorkerBroadcast With {
                    .Id = "bc-file-2",
                    .Token = "987654fedcba3210",
                    .Kind = "file",
                    .HostPath = "D:\Media\Concert.mp4",
                    .Title = "Concert",
                    .ItemCount = 1,
                    .CreatedAt = "2026-11-25T12:30:00Z",
                    .ExpiresAt = "",
                    .Hits = 4,
                    .BytesServed = 52428800L,
                    .Expired = False},
                New WorkerBroadcast With {
                    .Id = "bc-expired-3",
                    .Token = "deadbeef00112233",
                    .Kind = "file",
                    .HostPath = "D:\Media\Sample.mp3",
                    .Title = "Sample track",
                    .ItemCount = 1,
                    .CreatedAt = "2026-11-24T08:00:00Z",
                    .ExpiresAt = "2026-11-24T09:00:00Z",
                    .Hits = 7,
                    .BytesServed = 9437184L,
                    .Expired = True}}
        End Function

    End Class
