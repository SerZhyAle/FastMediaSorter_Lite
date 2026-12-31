Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports FastMediaSorterCompanion.AppCommands

''' <summary>The exchange account part of the manager fixture (ticket FMSWIN-0402, slice 13-D). The agent's status, the
''' account's devices, the client gate and the local server component come through the context's readers, so no agent is
''' started or created, no account store is read and no Drive host is built. The shared worlds of 13-sm-account rule 4.0:
''' <c>default</c> and <c>selected</c> (signed in, on line, three devices), <c>off</c> (signed out), <c>empty</c> (on line,
''' an empty directory), <c>loading</c> (connecting), <c>failed</c> (the certificate is not the pinned one) and <c>broken</c>
''' (waiting to reconnect). The first-steps states <c>fresh</c> and <c>half</c> are signed out and <c>all-failing</c> has to
''' sign in again, as the overview's snapshot says; every other state is the default world. The gate and the local server
''' follow the installed set. Each page slice adds its own data and its prefixed states here.</summary>
Friend NotInheritable Class ManagerAccount

    Friend Const ThisDeviceId As String = "dev-office-pc"
    Friend Const PhoneDeviceId As String = "dev-pixel"
    Friend Const LaptopDeviceId As String = "dev-laptop"
    Friend Const Login As String = "family"
    Friend Const Server As String = "exchange.example.net:8443"
    Private Const Fingerprint As String = "3F9A6C21D4E8B7F05A1C9E3D7B26F48A0C5E91D3B7A2F6E4C8D0B19A57E3C2F1"

    Private Sub New()
    End Sub

    ''' <summary>The states the account dialogs add to the manager fixture, so the layout probe and the capture runner
    ''' reach them (<c>default</c> and <c>invalid</c> are in the fixture's own list already). Slice 13-E1: the states of
    ''' <c>dlg-signin</c>; the dialog scripts its own flow, and each state here is the default world. Slice 13-E2 adds none:
    ''' <c>invalid</c> and <c>refused</c> of <c>dlg-password-change</c> and <c>dlg-account-delete</c> follow a typed secret
    ''' and an answer the probe does not give (kit gap K-27), so their scenes build no dialog for them. Slice 13-E3:
    ''' <c>expired</c> of <c>dlg-pairing-code</c> and <c>no-old</c> of <c>dlg-accept-cert</c>; the page
    ''' <c>exchange-account</c> uses the shared worlds, and its <c>selected</c> row is the one the kit's probe picks.</summary>
    Friend Shared ReadOnly Property States As IReadOnlyList(Of String)
        Get
            Return New String() {
                "publish", "probed", "untrusted", "register", "replace", "expired", "no-old",
                "px-off", "px-gate-open", "create", "password", "generate", "refused",
                "clip-drive", "clip-measured", "clip-running", "clip-no-account",
                "ec-off", "ec-ready-empty", "ec-request", "ec-sign-in", "ec-offline", "ec-log-empty",
                "drv-not-configured", "drv-signed-out", "drv-revoked", "drv-signing-in",
                "drv-queue-empty", "drv-unavailable", "drv-result",
                "sas", "no-storage", "offer-drives", "added"
            }
        End Get
    End Property

    ''' <summary>Opens the per-flow outward-access gate for state <c>px-gate-open</c> and restores it on dispose.</summary>
    Friend Shared Function EnterStateScope(program As String, state As String) As IDisposable
        If String.Equals(program, Catalogs.Manager, StringComparison.Ordinal) AndAlso
           String.Equals(state, "px-gate-open", StringComparison.OrdinalIgnoreCase) Then
            Return OutwardAccessFeatures.ForFlow(True)
        End If
        Return Nothing
    End Function

    Friend Shared Sub Apply(ctx As ManagerPageContext, state As String)
        Dim normalized As String = If(state, "default").ToLowerInvariant()
        Dim gateOpen As Boolean = ctx.Parts IsNot Nothing AndAlso ctx.Parts.Has("exchange-account")
        Dim serverInstalled As Boolean = ctx.Parts IsNot Nothing AndAlso ctx.Parts.Has("exchange-server")
        Dim agentState As ExchangeAgentState? = StateOf(normalized)
        Dim status As ExchangeDeviceStatus = StatusOf(agentState)
        Dim devices As IReadOnlyList(Of ExchangeDeviceRecord) = DevicesOf(agentState, normalized)
        Dim directory As ExchangeDirectorySnapshot = DirectoryOf(agentState, normalized, devices)
        Dim publishingFixture As ExchangePublishingFixture = PublishingFixtureOf(agentState, normalized)
        Dim invitations As IReadOnlyList(Of ExchangeAdminInvitation) = GuestInvitationsOf()
        Dim configured As Boolean = status IsNot Nothing

        ctx.ReadExchangeGate = Function() gateOpen
        ctx.ReadLocalServerInstalled = Function() serverInstalled
        ctx.ReadAccountAgent = Function() CType(Nothing, ExchangeDeviceAgent)
        ctx.CreateAccountAgent = Function() CType(Nothing, ExchangeDeviceAgent)
        ctx.ReadAccountStatus = Function() status
        ctx.ReadAccountDevices = Function() devices
        ctx.ReadAccountDirectory = Function() directory
        ctx.CreatePublishingModel = Function() ExchangePublishingPageModel.ForFixture(publishingFixture)
        ctx.ReadGuestInvitations = Function(ct) Task.FromResult(invitations)
        ctx.ReadLinkWorkerStatus = Function() Task.FromResult(CType(Nothing, WorkerStatus))
        ctx.SaveLinkFile = Function(s, fileName, content) Task.FromResult(CType(Nothing, String))
        ctx.ShowGuestInvitation = Function(s, code) Task.CompletedTask
        ' Clipboard fixture (slice 13-H): in-memory settings and seeded model, never touching registry or coordinator.
        Dim hasDrive As Boolean = String.Equals(normalized, "clip-drive", StringComparison.Ordinal) OrElse
                                  String.Equals(normalized, "clip-no-account", StringComparison.Ordinal)
        Dim clipAny As Boolean = gateOpen AndAlso (configured OrElse hasDrive)
        Dim receivedFolder As String = "D:\Downloads\Clipboard"
        Dim ticketPort As New InMemorySettingsPort()
        ticketPort.SetValue(TicketReceiveSettings.InboxFolderValueName, "D:\Inbox\Tickets")
        ticketPort.SetValue(TicketReceiveSettings.EnabledValueName, "0")
        Dim ticketSettings As New TicketReceiveSettings(ticketPort, Function(p) Not String.IsNullOrEmpty(p))

        ctx.ReadClipboardAnyAccount = Function() clipAny
        ctx.ReadClipboardDriveIsOn = Function() hasDrive
        ctx.ReadClipboardBlockTitle = Function() ClipboardMessages.BlockTitle(configured, hasDrive)
        ctx.ReadClipboardActionText = Function(isSend) ClipboardMessages.ActionText(isSend, configured, hasDrive)
        ctx.ReadClipboardFolder = Function() receivedFolder
        ctx.WriteClipboardFolder = Sub(v) receivedFolder = If(v, "")
        ctx.CreateClipboardShortcuts = Function(s, g, d) New ClipboardShortcutsResult(2, 0, 0)
        ctx.ReadTicketSettings = Function() ticketSettings
        ctx.CreateClipboardModel = Function() BuildClipboardModel(normalized, clipAny)

        ' External control fixture (slice 13-I): in-memory switch, access mode, grants, pending list and sample log.
        Dim accessModePort As New InMemorySettingsPort()
        Dim accessModeStore As New ExchangeRegistryAccessModeStore(ExchangeCommandProgram.ShareManager, accessModePort)
        Dim ecPorts As ExternalControlPorts = BuildExternalControlPorts(normalized, configured, hasDrive)
        ecPorts.AccessMode = accessModeStore
        ctx.AccessModeStore = accessModeStore
        ctx.ReadExternalControlPorts = Function() ecPorts
        ctx.ReadMyDevicesSnapshot = Function() BuildMyDevicesFixture(normalized, configured, accessModeStore.Mode)

        ' Google Drive fixture (slice 13-J1): snapshot-backed model, no DriveChannelHost constructed.
        Dim driveSnapshot As DriveFixtureSnapshot = BuildDriveFixture(normalized)
        ctx.CreateDriveModel = Function() DrivePageModel.ForFixture(driveSnapshot)
        ctx.NotifyDriveSignInChanged = Sub()
                                       End Sub
        ctx.OpenDriveHelpAction = Sub(helpId)
                                  End Sub
    End Sub

    ''' <summary>The agent's state in a fixture state; Nothing = signed out (no account on this PC, the dormant program).</summary>
    Private Shared Function StateOf(normalized As String) As ExchangeAgentState?
        Select Case normalized
            Case "off", "fresh", "half", "clip-no-account" : Return Nothing
            Case "loading" : Return ExchangeAgentState.Connecting
            Case "failed" : Return ExchangeAgentState.PinMismatch
            Case "broken" : Return ExchangeAgentState.Reconnecting
            Case "all-failing" : Return ExchangeAgentState.SignInAgain
            Case Else : Return ExchangeAgentState.Online
        End Select
    End Function

    Private Shared Function StatusOf(state As ExchangeAgentState?) As ExchangeDeviceStatus
        If Not state.HasValue Then Return Nothing
        Dim online As Boolean = state.Value = ExchangeAgentState.Online
        Dim features As String() = If(online,
                                      New String() {ExchangeWire.FeatureDirectory, ExchangeWire.FeaturePairing, ExchangeWire.FeatureClipboard},
                                      Array.Empty(Of String)())
        Return New ExchangeDeviceStatus(True, state.Value, "", features, ThisDeviceId, "Office PC", Login, Server,
                                        ExchangeCertificateKind.Pinned, Fingerprint, If(online, Server, ""))
    End Function

    ''' <summary>Three devices while on line (this PC, a phone, an offline laptop); none in the state <c>empty</c> and none
    ''' while the control stream is down.</summary>
    Private Shared Function DevicesOf(state As ExchangeAgentState?, normalized As String) As IReadOnlyList(Of ExchangeDeviceRecord)
        If Not state.HasValue OrElse state.Value <> ExchangeAgentState.Online Then Return Array.Empty(Of ExchangeDeviceRecord)()
        If String.Equals(normalized, "empty", StringComparison.Ordinal) Then Return Array.Empty(Of ExchangeDeviceRecord)()
        Return New ExchangeDeviceRecord() {
            Device(ThisDeviceId, "Office PC", ExchangeWire.ProductWindows, "26.11.25.1200", "windows", ExchangeWire.PresenceOnline, "2026-11-25T14:00:00Z"),
            Device(PhoneDeviceId, "Pixel 8", "fms-android", "3.4.0", "android", ExchangeWire.PresenceOnline, "2026-11-25T13:58:00Z"),
            Device(LaptopDeviceId, "Travel laptop", ExchangeWire.ProductWindows, "26.11.19.1500", "windows", ExchangeWire.PresenceOffline, "2026-11-24T18:30:00Z")}
    End Function

    Private Shared Function Device(id As String, name As String, product As String, version As String, platform As String,
                                   presence As String, lastSeen As String) As ExchangeDeviceRecord
        Return New ExchangeDeviceRecord("{}", id, name, product, version, platform,
                                        New String() {ExchangeWire.RoleResourceProducer, ExchangeWire.RoleResourceConsumer},
                                        presence, lastSeen)
    End Function

    ''' <summary>Publishing fixture per state (slice 13-G): default/selected/px-gate-open have two published folders
    ''' (the linked one first so probe «selected» picks it) and one refused; px-off has publication off; broken is
    ''' reconnecting; empty has no shares.</summary>
    Private Shared Function PublishingFixtureOf(state As ExchangeAgentState?, normalized As String) As ExchangePublishingFixture
        If Not state.HasValue Then
            Return New ExchangePublishingFixture With {.Configured = False, .Online = False, .Publish = False}
        End If
        Dim online As Boolean = state.Value = ExchangeAgentState.Online
        If String.Equals(normalized, "px-off", StringComparison.Ordinal) Then
            Return New ExchangePublishingFixture With {.Configured = True, .Online = online, .Publish = False, .ThirdParty = False}
        End If
        If Not online Then
            Dim down As New ExchangePublishSnapshot(True, False, ExchangePublishBlock.None, False,
                                                    Array.Empty(Of ExchangePublishRow)(), "")
            Return New ExchangePublishingFixture With {.Configured = True, .Online = False, .Publish = True, .Snapshot = down}
        End If
        If String.Equals(normalized, "empty", StringComparison.Ordinal) Then
            Dim noShares As New ExchangePublishSnapshot(True, False, ExchangePublishBlock.NoShares, True,
                                                        Array.Empty(Of ExchangePublishRow)(), "")
            Return New ExchangePublishingFixture With {.Configured = True, .Online = True, .Publish = True, .Snapshot = noShares}
        End If
        Dim rows As ExchangePublishRow() = {
            New ExchangePublishRow("Photos", ExchangePublishState.Published, ExchangeRefusal.Unknown, hasLink:=True, pinProtected:=False),
            New ExchangePublishRow("Family", ExchangePublishState.Published, ExchangeRefusal.Unknown, hasLink:=False, pinProtected:=True),
            New ExchangePublishRow("Archive", ExchangePublishState.Refused, ExchangeRefusal.Capacity, hasLink:=False, pinProtected:=False)
        }
        Dim snap As New ExchangePublishSnapshot(True, True, ExchangePublishBlock.None, True, rows, "exchange.example.net:22443")
        Return New ExchangePublishingFixture With {
            .Configured = True,
            .Online = True,
            .Publish = True,
            .ThirdParty = True,
            .Snapshot = snap
        }
    End Function

    Private Shared Function DirectoryOf(state As ExchangeAgentState?, normalized As String,
                                        devices As IReadOnlyList(Of ExchangeDeviceRecord)) As ExchangeDirectorySnapshot
        If Not state.HasValue OrElse state.Value <> ExchangeAgentState.Online Then Return ExchangeDirectorySnapshot.Empty
        If String.Equals(normalized, "empty", StringComparison.Ordinal) Then Return ExchangeDirectorySnapshot.Empty
        Dim resources As ExchangeResourceRecord() = {
            New ExchangeResourceRecord("{}", "res-photos", ThisDeviceId, ExchangeWire.KindSftpShare, "Photos", ExchangeWire.PresenceOnline, ""),
            New ExchangeResourceRecord("{}", "res-family", ThisDeviceId, ExchangeWire.KindSftpShare, "Family", ExchangeWire.PresenceOnline, "")
        }
        Dim broadcasts As ExchangeBroadcastRecord() = {
            New ExchangeBroadcastRecord("{}", "bc-screen", ThisDeviceId, "screen", "Desktop live"),
            New ExchangeBroadcastRecord("{}", "bc-camera", ThisDeviceId, "camera", "Studio camera")
        }
        Return New ExchangeDirectorySnapshot(1, devices, resources, broadcasts)
    End Function

    Private Shared Function GuestInvitationsOf() As IReadOnlyList(Of ExchangeAdminInvitation)
        Return New ExchangeAdminInvitation() {
            New ExchangeAdminInvitation With {.CodeHash = "hash-guest-1", .Kind = "guest", .CreatedAt = "2026-11-25 14:00", .Used = False},
            New ExchangeAdminInvitation With {.CodeHash = "hash-guest-2", .Kind = "guest", .CreatedAt = "2026-11-24 18:30", .Used = True},
            New ExchangeAdminInvitation With {.CodeHash = "hash-guest-3", .Kind = "guest", .CreatedAt = "2026-11-20 09:15", .Used = False}
        }
    End Function

    Private Shared Function BuildClipboardModel(normalized As String, anyAccount As Boolean) As ClipboardPageModel
        Dim model As New ClipboardPageModel(New ClipboardCoordinator(New ClipboardExchange(), Function() anyAccount))
        Select Case normalized
            Case "clip-measured"
                Dim measured As String = String.Join(Environment.NewLine, New String() {
                    Server & " - 12 KB",
                    "Google Drive - 4 KB",
                    Localization.TF("Измерено: {0}", "14:02")
                })
                model.SeedFixture(measured, "", False, Nothing)
            Case "clip-running"
                model.SeedFixture(ClipboardPageModel.UnknownSizeText(), ClipboardMessages.ProgressText(True, 42L, 100L), True, Nothing)
            Case "failed"
                Dim failText As String = ClipboardMessages.TextOf(New ClipboardLine(ClipboardLineCode.NoServer))
                model.SeedFixture(ClipboardPageModel.UnknownSizeText(), "", False, New ClipboardFinishedEventArgs(True, failText, False))
        End Select
        Return model
    End Function

    Private Shared ReadOnly SampleVerbs As New Lazy(Of IReadOnlyList(Of RemoteControlVerbInfo))(
        Function() RemoteVerbCatalogue.Build(ShareManagerCommandTable.Build()).Verbs())

    Private Shared Function BuildExternalControlPorts(normalized As String, configured As Boolean, hasDrive As Boolean) As ExternalControlPorts
        Dim switchPort As New InMemorySettingsPort()
        Dim listening As Boolean = Not String.Equals(normalized, "ec-off", StringComparison.Ordinal) AndAlso
                                   Not String.Equals(normalized, "off", StringComparison.Ordinal)
        switchPort.SetValue(ExchangeCommandSwitchNames.ShareManager, If(listening, "1", "0"))
        Dim cmdSwitch As New ExchangeRegistryCommandSwitch(ExchangeCommandProgram.ShareManager, switchPort)

        Dim pending As New ExternalControlPendingList()
        If String.Equals(normalized, "ec-request", StringComparison.Ordinal) Then
            pending.Add(ExternalControlWords.TextF(ExternalControlKeys.PromptTitle, "Pixel 8", ProductNames.ShareManager),
                        RemoteConsentPrompt.VerbWords("share list"),
                        ExternalControlWords.ClassName(RemoteControlRisk.Safe),
                        Sub(allowed)
                        End Sub)
        End If

        Dim controllers As IReadOnlyList(Of ExternalControlController)
        If String.Equals(normalized, "empty", StringComparison.Ordinal) OrElse
           String.Equals(normalized, "ec-ready-empty", StringComparison.Ordinal) Then
            controllers = Array.Empty(Of ExternalControlController)()
        Else
            controllers = New ExternalControlController() {
                New ExternalControlController(PhoneDeviceId, "key-pixel-1", "Pixel 8", True, "2026-11-25T13:58:00Z", "fms-android"),
                New ExternalControlController(LaptopDeviceId, "key-laptop-1", "Travel laptop", False, "2026-11-24T18:30:00Z", ExchangeWire.ProductWindows)
            }
        End If

        Dim settings As RemoteControlSettings = RemoteControlSettings.Off
        If controllers.Count > 0 Then
            settings = ExternalControlModel.Tick(settings, ExchangeDeviceAgent.CommandEntryId, PhoneDeviceId, "key-pixel-1", "Pixel 8")
            settings = ExternalControlModel.ApplyChoice(settings, ExchangeDeviceAgent.CommandEntryId, PhoneDeviceId, RemoteControlRisk.Safe, ExternalControlChoice.Ask)
        End If

        Dim needsSignIn As Boolean = String.Equals(normalized, "ec-sign-in", StringComparison.Ordinal) OrElse
                                     String.Equals(normalized, "all-failing", StringComparison.Ordinal)
        Dim liveStream As Boolean = Not needsSignIn AndAlso
                                    Not String.Equals(normalized, "ec-offline", StringComparison.Ordinal) AndAlso
                                    Not String.Equals(normalized, "broken", StringComparison.Ordinal) AndAlso
                                    Not String.Equals(normalized, "failed", StringComparison.Ordinal) AndAlso
                                    Not String.Equals(normalized, "loading", StringComparison.Ordinal)

        Dim entries As Func(Of IReadOnlyList(Of ExternalControlEntry)) =
            Function()
                Dim list As New List(Of ExternalControlEntry)()
                If configured Then
                    list.Add(New ExternalControlEntry(ExchangeDeviceAgent.CommandEntryId, Server,
                        Function() controllers,
                        Function() settings,
                        Function(edit)
                            If edit Is Nothing Then Return False
                            settings = edit.Invoke(settings)
                            Return True
                        End Function,
                        Function() needsSignIn,
                        Function() liveStream,
                        RemoteControlTransportKind.Server))
                End If
                If hasDrive Then
                    Dim driveControllers As IReadOnlyList(Of ExternalControlController) = New ExternalControlController() {
                        New ExternalControlController("dev-pixel-drive", "key-pixel-gd", "Pixel 8", True, "2026-12-12T10:00:00Z", "fms-android",
                                                      RemoteControlTransportKind.Drive)
                    }
                    list.Add(New ExternalControlEntry(ExchangeDeviceAgent.DriveCommandEntryId, DriveChannelText.PageTitle(),
                        Function() driveControllers,
                        Function() settings,
                        Function(edit)
                            If edit Is Nothing Then Return False
                            settings = edit.Invoke(settings)
                            Return True
                        End Function,
                        Function() False,
                        Function() True,
                        RemoteControlTransportKind.Drive))
                End If
                Return list.AsReadOnly()
            End Function

        Dim logLines As IReadOnlyList(Of String) = If(
            String.Equals(normalized, "empty", StringComparison.Ordinal) OrElse
            String.Equals(normalized, "ec-log-empty", StringComparison.Ordinal),
            Array.Empty(Of String)(),
            AccountDialogScenes.SampleExternalControlLogLines())

        Return New ExternalControlPorts With {
            .Switch = cmdSwitch,
            .Entries = entries,
            .Verbs = Function() SampleVerbs.Value,
            .VerbSummary = AddressOf RemoteConsentPrompt.VerbWords,
            .ReadLog = Function(tail) logLines,
            .Pending = pending
        }
    End Function

    ''' <summary>FMSWIN-1319: pure in-memory snapshot for the Share Manager "My devices" page in fixtures.</summary>
    Private Shared Function BuildMyDevicesFixture(normalized As String, configured As Boolean,
                                                    mode As RemoteControlAccessMode) As ManagerMyDevicesSnapshot
        If Not configured Then
            Return New ManagerMyDevicesSnapshot(False, False, mode, False, False, False,
                                                Array.Empty(Of ManagerMyDeviceItem)(), Array.Empty(Of ManagerMyDeviceItem)(), String.Empty)
        End If
        If String.Equals(normalized, "empty", StringComparison.Ordinal) Then
            Return New ManagerMyDevicesSnapshot(True, False, mode, True, False, mode = RemoteControlAccessMode.Strict,
                                                Array.Empty(Of ManagerMyDeviceItem)(), Array.Empty(Of ManagerMyDeviceItem)(), ThisDeviceId)
        End If
        Dim linked As New List(Of ManagerMyDeviceItem) From {
            New ManagerMyDeviceItem(PhoneDeviceId, "Pixel 8", "fms-android", ExchangeWire.PresenceOnline,
                                    "2026-11-25T13:58:00Z", ExchangeKitMyDeviceStatus.LinkedMember, 1UI,
                                    hasOfferedStorage:=True, primaryResourceId:="res-pixel", offersCommand:=True, declaresCircle:=True)}
        Dim unlinked As New List(Of ManagerMyDeviceItem) From {
            New ManagerMyDeviceItem(LaptopDeviceId, "Travel laptop", ExchangeWire.ProductWindows, ExchangeWire.PresenceOffline,
                                    DateTimeOffset.UtcNow.AddDays(-5).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture),
                                    ExchangeKitMyDeviceStatus.UpdateNeeded, 0UI,
                                    hasOfferedStorage:=False, primaryResourceId:=String.Empty, offersCommand:=True, declaresCircle:=False)}
        Return New ManagerMyDevicesSnapshot(True, True, mode, True, False, False,
                                            linked.AsReadOnly(), unlinked.AsReadOnly(), ThisDeviceId)
    End Function

    Private Shared Function BuildDriveFixture(normalized As String) As DriveFixtureSnapshot
        Select Case normalized
            Case "drv-not-configured"
                Return New DriveFixtureSnapshot With {.IsConfigured = False, .State = DriveChannelState.NotConfigured}
            Case "drv-signed-out", "off", "fresh", "half"
                Return New DriveFixtureSnapshot With {.IsConfigured = True, .State = DriveChannelState.SignedOut}
            Case "drv-revoked"
                Return New DriveFixtureSnapshot With {.IsConfigured = True, .State = DriveChannelState.SignedOut, .LastFailure = ExchangeDriveFailure.SignedOut}
            Case "drv-signing-in", "loading"
                Return New DriveFixtureSnapshot With {.IsConfigured = True, .State = DriveChannelState.SigningIn}
            Case "drv-unavailable", "broken", "failed"
                Return New DriveFixtureSnapshot With {
                    .IsConfigured = True, .State = DriveChannelState.Unavailable, .LastFailure = ExchangeDriveFailure.Offline,
                    .HasReachedDrive = True, .DeviceName = "Office PC", .DeviceId = "dev-office-pc-9a8b",
                    .QueueView = SampleDriveQueue()
                }
            Case "drv-queue-empty", "empty"
                Return New DriveFixtureSnapshot With {
                    .IsConfigured = True, .State = DriveChannelState.SignedIn, .HasReachedDrive = True,
                    .DeviceName = "Office PC", .DeviceId = "dev-office-pc-9a8b",
                    .QueueView = New DriveQueueView(Array.Empty(Of DriveQueueRow)(), 0, 0)
                }
            Case "drv-result"
                Return New DriveFixtureSnapshot With {
                    .IsConfigured = True, .State = DriveChannelState.SignedOut,
                    .ResultText = DriveChannelText.SignOutOutcome(New ExchangeDriveSignOutResult(True, 3, True))
                }
            Case Else
                Return New DriveFixtureSnapshot With {
                    .IsConfigured = True, .State = DriveChannelState.SignedIn, .HasReachedDrive = True,
                    .DeviceName = "Office PC", .DeviceId = "dev-office-pc-9a8b",
                    .QueueView = SampleDriveQueue()
                }
        End Select
    End Function

    Private Shared Function SampleDriveQueue() As DriveQueueView
        Dim noParents As IReadOnlyList(Of String) = Array.Empty(Of String)()
        Dim noProps As IReadOnlyDictionary(Of String, String) = New Dictionary(Of String, String)(StringComparer.Ordinal)
        Dim p1 As New ExchangeDrivePacket(
            New ExchangeDriveFile("pkt-folder-1", "pkt-1", ExchangeDrivePackets.FolderMimeType, 0L, "2026-11-25T13:45:00Z", "2026-11-25T13:45:00Z", noParents, noProps),
            New ExchangeDriveFile("pkt-m-1", "manifest.json", "application/json", 512L, "2026-11-25T13:45:00Z", "2026-11-25T13:45:00Z", noParents, noProps),
            New ExchangeDrivePacketManifest With {.PacketId = "p1", .PayloadKind = ExchangeDrivePayloadKind.Clipboard, .SenderDeviceName = "Office PC", .TargetDeviceName = "Pixel 8"},
            New ExchangeDriveFile() {New ExchangeDriveFile("pkt-f-1", "clip.bin", "application/octet-stream", 48128L, "2026-11-25T13:45:00Z", "2026-11-25T13:45:00Z", noParents, noProps)},
            ExchangeDriveAddress.ThisDevice, True)
        Dim p2 As New ExchangeDrivePacket(
            New ExchangeDriveFile("pkt-folder-2", "pkt-2", ExchangeDrivePackets.FolderMimeType, 0L, "2026-11-25T13:20:00Z", "2026-11-25T13:20:00Z", noParents, noProps),
            New ExchangeDriveFile("pkt-m-2", "manifest.json", "application/json", 512L, "2026-11-25T13:20:00Z", "2026-11-25T13:20:00Z", noParents, noProps),
            New ExchangeDrivePacketManifest With {.PacketId = "p2", .PayloadKind = ExchangeDrivePayloadKind.MediaFiles, .SenderDeviceName = "Pixel 8", .TargetDeviceName = "Office PC"},
            New ExchangeDriveFile() {New ExchangeDriveFile("pkt-f-2", "photo.jpg", "image/jpeg", 2457600L, "2026-11-25T13:20:00Z", "2026-11-25T13:20:00Z", noParents, noProps)},
            ExchangeDriveAddress.ThisDevice, False)
        Dim p3 As New ExchangeDrivePacket(
            New ExchangeDriveFile("pkt-folder-3", "pkt-3", ExchangeDrivePackets.FolderMimeType, 0L, "2026-11-25T12:10:00Z", "2026-11-25T12:10:00Z", noParents, noProps),
            New ExchangeDriveFile("pkt-m-3", "manifest.json", "application/json", 512L, "2026-11-25T12:10:00Z", "2026-11-25T12:10:00Z", noParents, noProps),
            New ExchangeDrivePacketManifest With {.PacketId = "p3", .PayloadKind = ExchangeDrivePayloadKind.Settings, .SenderDeviceName = "Travel laptop", .TargetDeviceName = "Office PC"},
            New ExchangeDriveFile() {New ExchangeDriveFile("pkt-f-3", "settings.json", "application/json", 12288L, "2026-11-25T12:10:00Z", "2026-11-25T12:10:00Z", noParents, noProps)},
            ExchangeDriveAddress.ThisDevice, False)
        Dim rows As DriveQueueRow() = {
            New DriveQueueRow(p1, DriveQueueRole.Sent),
            New DriveQueueRow(p2, DriveQueueRole.Waiting),
            New DriveQueueRow(p3, DriveQueueRole.Received)
        }
        Return New DriveQueueView(rows, 1, 0)
    End Function

    Private NotInheritable Class InMemorySettingsPort
        Implements IExchangeSettingsPort

        Private ReadOnly _values As New Dictionary(Of String, String)(StringComparer.Ordinal)

        Public Function GetValue(name As String) As String Implements IExchangeSettingsPort.GetValue
            Dim v As String = Nothing
            If name IsNot Nothing AndAlso _values.TryGetValue(name, v) Then Return v
            Return ""
        End Function

        Public Sub SetValue(name As String, value As String) Implements IExchangeSettingsPort.SetValue
            If name IsNot Nothing Then _values(name) = If(value, "")
        End Sub

        Public Sub DeleteValue(name As String) Implements IExchangeSettingsPort.DeleteValue
            If name IsNot Nothing Then _values.Remove(name)
        End Sub
    End Class

End Class
