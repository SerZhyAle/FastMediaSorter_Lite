Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model

''' <summary>Seeds <see cref="ManagerPageContext.Server"/> for every Ui.Tests fixture state (FMSWIN-0393 stage 15-B..F).</summary>
Friend NotInheritable Class ManagerServer

    Private Sub New()
    End Sub

    Friend Shared Sub Apply(ctx As ManagerPageContext, normalized As String, parts As IInstalledParts)
        Dim hasLocal As Boolean = parts IsNot Nothing AndAlso parts.Has("exchange-server")
        Dim isService As Boolean = String.Equals(normalized, "service", StringComparison.Ordinal) OrElse
                                   (parts IsNot Nothing AndAlso parts.Has("service"))
        Dim isBroken As Boolean = String.Equals(normalized, "broken", StringComparison.Ordinal)
        Dim isEmpty As Boolean = String.Equals(normalized, "empty", StringComparison.Ordinal)
        Dim isOff As Boolean = String.Equals(normalized, "off", StringComparison.Ordinal)
        Dim isLoading As Boolean = String.Equals(normalized, "loading", StringComparison.Ordinal)
        Dim isFailed As Boolean = String.Equals(normalized, "failed", StringComparison.Ordinal)

        Dim report As New ExchangeProcess.InspectReport With {
            .Answered = Not isBroken,
            .ConfigPresent = Not isEmpty AndAlso Not isBroken,
            .Accounts = If(isEmpty OrElse isBroken, 0, 3),
            .Devices = If(isEmpty OrElse isBroken, 0, 4),
            .CertPresent = Not isEmpty AndAlso Not isBroken,
            .Fingerprint = If(isEmpty OrElse isBroken, "", "a1b2c3d4e5f60718293a4b5c6d7e8f90a1b2c3d4e5f60718293a4b5c6d7e8f90"),
            .Listen = ":22022",
            .PortRange = "40000-40100",
            .PublicEndpoint = If(isEmpty OrElse isBroken, "", "share.example.org:22022"),
            .KeepAwake = True,
            .LogRetentionDays = 31,
            .MaxAccounts = 10,
            .Sealed = True,
            .AdminOn = Not isOff AndAlso Not isEmpty AndAlso Not isBroken,
            .AdminPasswordSet = Not isEmpty AndAlso Not isBroken,
            .AdminSessionLifetimeMinutes = 15,
            .WebDir = If(isEmpty OrElse isBroken, "", "C:\Program Files\FastMediaSorter\web")
        }

        Dim snap As New ExchangeSnapshot With {
            .Report = report,
            .ConsolePid = If(isBroken OrElse isEmpty OrElse isOff OrElse isService, 0, 4200),
            .ServiceExists = isService,
            .ServiceState = If(isService, ServiceControl.ServiceState.Running, ServiceControl.ServiceState.NotInstalled),
            .Firewall = If(isBroken, ExchangeFirewall.RuleState.Unknown, ExchangeFirewall.RuleState.ThisProgram),
            .CanChangeFirewall = Not isBroken,
            .CanRegisterService = Not isService AndAlso (parts IsNot Nothing AndAlso parts.Has("server-edition")),
            .CanRemoveService = isService
        }

        Dim accView As ExchangeAccountsView = If(isEmpty, EmptyView(), SampleAccountsView())
        Dim devViews As ExchangeAccountsView() = If(isEmpty, Array.Empty(Of ExchangeAccountsView)(), SampleDeviceViews())

        Dim loadAccounts As Func(Of CancellationToken, Task(Of ExchangeAccountsView)) =
            Function(ct As CancellationToken) As Task(Of ExchangeAccountsView)
                If isLoading Then Return WaitForever(Of ExchangeAccountsView)(ct)
                If isFailed OrElse isBroken Then Return Task.FromException(Of ExchangeAccountsView)(New InvalidOperationException("fixture failed"))
                Return Task.FromResult(accView)
            End Function

        Dim loadDevices As Func(Of String, CancellationToken, Task(Of IReadOnlyList(Of ExchangeDeviceListRow))) =
            Function(filter As String, ct As CancellationToken) As Task(Of IReadOnlyList(Of ExchangeDeviceListRow))
                If isLoading Then Return WaitForever(Of IReadOnlyList(Of ExchangeDeviceListRow))(ct)
                If isFailed OrElse isBroken Then Return Task.FromException(Of IReadOnlyList(Of ExchangeDeviceListRow))(New InvalidOperationException("fixture failed"))
                Return Task.FromResult(ExchangeServerRows.Devices(devViews, filter))
            End Function

        Dim loadInvitations As Func(Of CancellationToken, Task(Of ExchangeAccountsView)) =
            Function(ct As CancellationToken) As Task(Of ExchangeAccountsView)
                If isLoading Then Return WaitForever(Of ExchangeAccountsView)(ct)
                If isFailed OrElse isBroken Then Return Task.FromException(Of ExchangeAccountsView)(New InvalidOperationException("fixture failed"))
                Return Task.FromResult(accView)
            End Function

        Dim loadAudit As Func(Of CancellationToken, Task(Of ExchangeAdminAuditView)) =
            Function(ct As CancellationToken) As Task(Of ExchangeAdminAuditView)
                If isFailed OrElse isBroken Then Return Task.FromResult(Of ExchangeAdminAuditView)(Nothing)
                Return Task.FromResult(accView.Audit)
            End Function

        Dim settings As New ExchangeSettings With {
            .KeepRunningOnExit = False,
            .KeepAccountPasswords = True,
            .ListenPort = 22022
        }

        Dim server As New ServerAdminContext(
            settings,
            snap,
            readSnapshot:=Function(ct) Task.FromResult(snap),
            loadAccounts:=loadAccounts,
            loadDevices:=loadDevices,
            loadInvitations:=loadInvitations,
            loadAudit:=loadAudit,
            localInstalledOverride:=hasLocal,
            persistSettings:=False) With {
            .InitialAccountsView = accView,
            .ManagementLogExists = Function() Not isEmpty AndAlso Not isBroken,
            .AuditLogExists = Function() Not isEmpty AndAlso Not isBroken,
            .AuditInitiallyOpen = String.Equals(normalized, "expanded", StringComparison.Ordinal),
            .PendingLogDaysOverride = If(String.Equals(normalized, "pending", StringComparison.Ordinal), 60, CType(Nothing, Integer?)),
            .InvalidRangeOverride = If(String.Equals(normalized, "invalid", StringComparison.Ordinal), New NumberRange(40100, 40000), CType(Nothing, NumberRange?)),
            .ShowDiagnosis = Function(owner, d) Task.CompletedTask,
            .AddResource = Function() Task.CompletedTask,
            .ReplayWelcome = Function() Task.CompletedTask
        }

        ctx.Server = server
        ctx.RemoteExchange = BuildRemoteContext(normalized)
    End Sub

    Private Shared Function BuildRemoteContext(normalized As String) As RemoteExchangeContext
        Dim port As New FixtureSettingsPort()
        Dim targets As New ExchangeAdminTargets(port, Function() New DateTime(2026, 11, 25, 14, 0, 0, DateTimeKind.Utc))
        Dim isEmpty As Boolean = String.Equals(normalized, "empty", StringComparison.Ordinal)
        Dim isOff As Boolean = String.Equals(normalized, "off", StringComparison.Ordinal)
        Dim isPending As Boolean = String.Equals(normalized, "pending", StringComparison.Ordinal)
        Dim isBroken As Boolean = String.Equals(normalized, "broken", StringComparison.Ordinal)
        Dim isFailed As Boolean = String.Equals(normalized, "failed", StringComparison.Ordinal)
        Dim isExpanded As Boolean = String.Equals(normalized, "expanded", StringComparison.Ordinal)

        Dim primaryTarget As ExchangeAdminTarget = Nothing
        If Not isEmpty Then
            Dim second As ExchangeAdminTarget = Nothing
            targets.Add("Home server", "share.example.org:22022", primaryTarget)
            targets.Add("Office server", "office.example.org:22022", second)
            If primaryTarget IsNot Nothing Then
                targets.SetPins(primaryTarget.Id,
                                "SHA256:a1b2c3d4e5f60718293a4b5c6d7e8f90a1b2c3d4e5f60718293a4b5c6d7e8f90",
                                "")
            End If
        End If

        Dim controller As New RemoteAdminController(
            targets,
            FixtureHandshake.Instance,
            Function() 0L,
            Function(span, ct) Task.CompletedTask,
            Sub(line)
            End Sub)
        If primaryTarget IsNot Nothing Then
            controller.ChooseTargetAsync(primaryTarget).GetAwaiter().GetResult()
        End If

        Dim confirm As New RemoteAdminConfirm(port)
        Dim rc As New RemoteExchangeContext(controller, confirm, isFixture:=True) With {
            .FixtureTargetName = If(primaryTarget IsNot Nothing, primaryTarget.Name, ""),
            .FixtureTargetAddress = If(primaryTarget IsNot Nothing, primaryTarget.Address, ""),
            .FixtureGroupsInitiallyOpen = isExpanded,
            .FixtureAnyConfirmSkipped = If(isExpanded, True, CType(Nothing, Boolean?))
        }

        If isEmpty Then
            rc.FixturePhaseOverride = RemoteAdminPhase.NoTarget
        ElseIf isOff Then
            rc.FixturePhaseOverride = RemoteAdminPhase.SignedOut
        ElseIf isPending Then
            rc.FixturePhaseOverride = RemoteAdminPhase.AskingTrust
            rc.FixtureTrustFingerprint = "SHA256:a1b2c3d4e5f60718293a4b5c6d7e8f90a1b2c3d4e5f60718293a4b5c6d7e8f90"
        ElseIf isBroken Then
            rc.FixturePhaseOverride = RemoteAdminPhase.SignedOut
            rc.FixtureStoppedByCert = True
            rc.FixtureTrustFingerprint = "SHA256:ff00ee11dd22cc33bb44aa5599668877ff00ee11dd22cc33bb44aa5599668877"
        ElseIf isFailed Then
            rc.FixturePhaseOverride = RemoteAdminPhase.SignedOut
            rc.FixtureReasonLine = Localization.T("Пароль администратора неверный.")
        Else
            rc.FixturePhaseOverride = RemoteAdminPhase.SignedIn
            rc.SeedStatus(New RemoteAdminStatusView(3, 20, 4, 2, 5, 1, 0, 2, 512L, True, True, 31, True))
            Dim grants As New Dictionary(Of String, IReadOnlyList(Of RemoteAdminGrantRow))(StringComparer.Ordinal) From {
                {"alice", New RemoteAdminGrantRow() {
                    New RemoteAdminGrantRow("g-1", "Family Photos", "resource", "guest-cam", "alice", "2026-11-20T10:00:00Z")}}}
            rc.SeedAccounts(New RemoteAdminAccountRow() {
                New RemoteAdminAccountRow("alice", "member", 2,
                                          New RemoteAdminLimits(5, Nothing, Nothing, Nothing, 1048576L),
                                          RemoteAdminLimits.Empty, "2026-10-12T08:30:00Z"),
                New RemoteAdminAccountRow("bob", "member", 1, RemoteAdminLimits.Empty, RemoteAdminLimits.Empty, "2026-11-01T12:00:00Z"),
                New RemoteAdminAccountRow("guest-cam", "guest", 1, RemoteAdminLimits.Empty, RemoteAdminLimits.Empty, "2026-11-20T18:15:00Z")},
                grants)
            rc.SeedDevices("alice", New RemoteAdminDeviceRow() {
                New RemoteAdminDeviceRow("dev-pc", "Home PC", "FMS_Win", "26.11", "Windows",
                                         Array.Empty(Of String)(), "2026-10-12T09:00:00Z", "2026-11-25T13:59:00Z", True, False),
                New RemoteAdminDeviceRow("dev-phone", "Pixel 9", "FMS_A", "26.11", "Android",
                                         Array.Empty(Of String)(), "2026-10-15T12:00:00Z", "2026-11-24T20:10:00Z", False, False)})
            rc.SeedInvitations(New RemoteAdminInvitationRow() {
                New RemoteAdminInvitationRow("9f8e7d6c5b4a3210", "member", "2026-11-24T10:00:00Z", "carol", False, "", ""),
                New RemoteAdminInvitationRow("1122334455667788", "guest", "2026-11-18T14:20:00Z", "", True, "2026-11-19T08:00:00Z", "guest-cam")})
            rc.SeedShared(New RemoteAdminSharedStatus(True, "member"))
            rc.SeedPolicy(New RemoteAdminPolicyView(20, 3, New RemoteAdminLimits(10, 50, 4, 2, 10485760L), persisted:=False))
        End If
        Return rc
    End Function

    Private NotInheritable Class FixtureSettingsPort
        Implements IExchangeSettingsPort

        Private ReadOnly _values As New Dictionary(Of String, String)(StringComparer.Ordinal)

        Public Function GetValue(name As String) As String Implements IExchangeSettingsPort.GetValue
            Dim v As String = Nothing
            Return If(_values.TryGetValue(name, v), v, Nothing)
        End Function

        Public Sub SetValue(name As String, value As String) Implements IExchangeSettingsPort.SetValue
            _values(name) = value
        End Sub

        Public Sub DeleteValue(name As String) Implements IExchangeSettingsPort.DeleteValue
            _values.Remove(name)
        End Sub
    End Class

    Private NotInheritable Class FixtureHandshake
        Implements IExchangeAdminHandshake

        Friend Shared ReadOnly Instance As New FixtureHandshake()

        Public Function ProbeAsync(host As String, port As Integer, ct As CancellationToken) As Task(Of ExchangeCertificateInfo) Implements IExchangeAdminHandshake.ProbeAsync
            Throw New InvalidOperationException("FixtureHandshake never connects.")
        End Function

        Public Function ConnectPinnedAsync(host As String, port As Integer, leafPin As String, keyPin As String,
                                           ct As CancellationToken) As Task(Of ExchangeTlsConnection) Implements IExchangeAdminHandshake.ConnectPinnedAsync
            Throw New InvalidOperationException("FixtureHandshake never connects.")
        End Function
    End Class

    Private Shared Async Function WaitForever(Of T)(ct As CancellationToken) As Task(Of T)
        Await Task.Delay(Timeout.Infinite, ct)
        Return Nothing
    End Function

    Private Shared Function EmptyView() As ExchangeAccountsView
        Return New ExchangeAccountsView With {
            .Reached = True,
            .Route = ExchangeAdminRoute.Offline,
            .Accounts = Array.Empty(Of ExchangeAdminAccount)(),
            .Invitations = Array.Empty(Of ExchangeAdminInvitation)(),
            .SharedInvitation = New ExchangeAdminSharedInvitation With {.Enabled = False, .Kind = "member"},
            .Audit = New ExchangeAdminAuditView()
        }
    End Function

    Private Shared Function SampleAccountsView() As ExchangeAccountsView
        Return New ExchangeAccountsView With {
            .Reached = True,
            .Route = ExchangeAdminRoute.Pipe,
            .Accounts = New ExchangeAdminAccount() {
                New ExchangeAdminAccount With {
                    .Login = "alice",
                    .Kind = "member",
                    .Devices = 2,
                    .CreatedAt = "2026-10-12T08:30:00Z",
                    .Limits = New ExchangeAccountLimits With {.DevicesPerAccount = 5, .ClipboardMaxBytes = 1048576}
                },
                New ExchangeAdminAccount With {
                    .Login = "bob",
                    .Kind = "member",
                    .Devices = 1,
                    .CreatedAt = "2026-11-01T12:00:00Z"
                },
                New ExchangeAdminAccount With {
                    .Login = "guest-cam",
                    .Kind = "guest",
                    .Devices = 1,
                    .CreatedAt = "2026-11-20T18:15:00Z",
                    .Limits = New ExchangeAccountLimits With {.BroadcastsPerAccount = 1}
                }
            },
            .Invitations = New ExchangeAdminInvitation() {
                New ExchangeAdminInvitation With {
                    .CodeHash = "9f8e7d6c5b4a3210",
                    .Kind = "member",
                    .CreatedAt = "2026-11-24T10:00:00Z",
                    .Used = False
                },
                New ExchangeAdminInvitation With {
                    .CodeHash = "1122334455667788",
                    .Kind = "guest",
                    .CreatedAt = "2026-11-18T14:20:00Z",
                    .Used = True
                }
            },
            .SharedInvitation = New ExchangeAdminSharedInvitation With {.Enabled = True, .Kind = "member"},
            .Audit = New ExchangeAdminAuditView With {
                .ActiveSessions = New List(Of ExchangeAdminSession) From {
                    New ExchangeAdminSession With {
                        .RemoteAddr = "127.0.0.1",
                        .ClientProduct = "local",
                        .SessionId = "s-01",
                        .ConnectedAt = "2026-11-25T13:50:00Z",
                        .LastOp = "list.accounts"
                    }
                },
                .Records = New List(Of ExchangeAdminAuditRecord) From {
                    New ExchangeAdminAuditRecord With {
                        .Seq = 2,
                        .Timestamp = "2026-11-25T13:55:00Z",
                        .RemoteAddr = "127.0.0.1",
                        .ClientProduct = "local",
                        .Op = "invitation.create",
                        .Target = "member",
                        .Status = "ok"
                    },
                    New ExchangeAdminAuditRecord With {
                        .Seq = 1,
                        .Timestamp = "2026-11-25T13:51:00Z",
                        .RemoteAddr = "127.0.0.1",
                        .ClientProduct = "local",
                        .Op = "account.add",
                        .Target = "alice",
                        .Status = "ok"
                    }
                }
            }
        }
    End Function

    Private Shared Function SampleDeviceViews() As ExchangeAccountsView()
        Return New ExchangeAccountsView() {
            New ExchangeAccountsView With {
                .Reached = True,
                .DevicesOf = "alice",
                .Devices = New ExchangeAdminDevice() {
                    New ExchangeAdminDevice With {
                        .DeviceId = "dev-pc",
                        .Name = "Home PC",
                        .Product = "FMS_Win",
                        .ProductVersion = "26.11",
                        .Platform = "Windows",
                        .Online = True,
                        .LastSeen = "2026-11-25T13:59:00Z"
                    },
                    New ExchangeAdminDevice With {
                        .DeviceId = "dev-phone",
                        .Name = "Pixel 9",
                        .Product = "FMS_A",
                        .ProductVersion = "26.11",
                        .Platform = "Android",
                        .Online = False,
                        .LastSeen = "2026-11-24T20:10:00Z"
                    }
                },
                .Resources = New ExchangeAdminResource() {
                    New ExchangeAdminResource With {
                        .ResourceId = "res-photos",
                        .Name = "Family Photos",
                        .DeviceName = "Home PC",
                        .Channels = New String() {"lan", "tunnel"},
                        .PinProtected = True,
                        .Sealed = True
                    }
                },
                .Broadcasts = New ExchangeAdminBroadcast() {
                    New ExchangeAdminBroadcast With {
                        .BroadcastId = "bro-1",
                        .Account = "alice",
                        .DeviceName = "Home PC",
                        .Kind = "camera",
                        .ListenersCount = 2,
                        .MaxListeners = 5,
                        .ActiveSeconds = 320
                    }
                },
                .ClipboardSlot = New ExchangeAdminClipboardInfo With {
                    .Present = True,
                    .Kind = "text",
                    .MimeType = "text/plain",
                    .SizeBytes = 256,
                    .SourceDeviceName = "Home PC",
                    .StoredAt = "2026-11-25T13:40:00Z"
                }
            },
            New ExchangeAccountsView With {
                .Reached = True,
                .DevicesOf = "bob",
                .Devices = New ExchangeAdminDevice() {
                    New ExchangeAdminDevice With {
                        .DeviceId = "dev-bob",
                        .Name = "Bob Tablet",
                        .Product = "FMS_A",
                        .ProductVersion = "26.11",
                        .Platform = "Android",
                        .Online = True,
                        .LastSeen = "2026-11-25T13:58:00Z"
                    }
                }
            }
        }
    End Function
End Class
