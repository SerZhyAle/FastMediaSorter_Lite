Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>Dialog scenes of the settings pages (specs/12-sm-settings.md 4.0; ticket FMSWIN-0401 slices 12-C, 12-D1, 12-E).</summary>
Friend NotInheritable Class SettingsDialogScenes

    Private Sub New()
    End Sub

    Friend Shared Function All(ctx As ManagerPageContext) As DialogScene()
        Dim grantProbe As HostingProbe = FixtureGrantProbe()
        Return New DialogScene() {
            New DialogScene("withdraw-server", "share-main",
                            Function(state) NetworkPage.WithdrawQuestion()),
            New DialogScene("withdraw-server-result", "share-main",
                            Function(state) NetworkPage.WithdrawResult(WithdrawState(state))) With {
                .States = New String() {"declined", "failed", "installer"}},
            New DialogScene("service-switch", "share-main",
                            Function(state) ServiceCommands.Question(ServiceCommandKind.Switch, grantProbe, 0)),
            New DialogScene("service-return", "share-main",
                            Function(state) ServiceCommands.Question(ServiceCommandKind.ReturnToUser, grantProbe, 0)),
            New DialogScene("service-start", "share-main",
                            Function(state) ServiceCommands.Question(ServiceCommandKind.Start, grantProbe, 0)),
            New DialogScene("service-stop", "share-main",
                            Function(state) ServiceCommands.Question(ServiceCommandKind.Stop, grantProbe, 0)),
            New DialogScene("service-restart", "share-main",
                            Function(state) ServiceCommands.Question(ServiceCommandKind.Restart, grantProbe, 0)),
            New DialogScene("service-repair", "share-main",
                            Function(state) ServiceCommands.Question(ServiceCommandKind.Repair, grantProbe,
                                                                     If(String.Equals(state, "no-port", StringComparison.Ordinal), 0, 2222))) With {
                .States = New String() {"port", "no-port"}},
            New DialogScene("service-grant", "share-main",
                            Function(state) ServiceCommands.Question(ServiceCommandKind.Grant, grantProbe, 0)),
            New DialogScene("service-remove", "share-main",
                            Function(state) ServiceCommands.Question(ServiceCommandKind.Remove, grantProbe, 0)),
            New DialogScene("service-run", "share-main",
                            Function(state) ServiceRun(grantProbe, state)) With {
                .States = New String() {"running", "done", "declined", "failed"}},
            New DialogScene("send-logs-consent", "share-main",
                            Function(state) BuildConsentScene(state)) With {
                .States = New String() {"within-limit", "over-limit", "partial"}},
            New DialogScene("open-link-failed", "share-main",
                            Function(state) HelpPage.LinkFailed("https://serzhyale.github.io/FastMediaSorter_Lite/")),
            New DialogScene("open-log-failed", "share-main",
                            Function(state) HelpPage.LogFailed()),
            New DialogScene("send-logs-notice", "share-main",
                            Function(state) HelpPage.SendLogsNotice(NoticeVariant(state),
                                                                    "C:\Users\Public\AppData\Local\Temp\fms-server-logs-20261125.zip")) With {
                .States = New String() {"build-failed", "reveal-failed", "no-mail-handler", "mailto-failed"}},
            New DialogScene("q.defender-exclusion", "share-main",
                            Function(state) DefenderExclusionRow.Question(DefenderSceneTargets(), remove:=False)),
            New DialogScene("q.defender-exclusion-remove", "share-main",
                            Function(state) DefenderExclusionRow.Question(DefenderSceneTargets(), remove:=True))
        }
    End Function

    ''' <summary>Fixed targets, so the scene reads no folder of this computer.</summary>
    Private Shared Function DefenderSceneTargets() As AntivirusExclusionTargets
        Dim files As String() = {"C:\Program Files\FastMediaSorter\FastMediaSorterCompanion.exe"}
        Return New AntivirusExclusionTargets(files, files)
    End Function

    Private Shared Function WithdrawState(state As String) As ServerFeatures.WithdrawResult
        Select Case state
            Case "declined" : Return ServerFeatures.WithdrawResult.Declined
            Case "installer" : Return ServerFeatures.WithdrawResult.StillEnabledByInstaller
            Case Else : Return ServerFeatures.WithdrawResult.Failed
        End Select
    End Function

    ''' <summary>The «declined» and «failed» states also declare their failure, so the probe and capture draw it
    ''' with no job.</summary>
    Private Shared Function ServiceRun(probe As HostingProbe, state As String) As ProgressDialog
        Dim dialog As ProgressDialog = ServiceCommands.RunJob(ServiceCommandKind.Repair, probe, ServiceAttempt(state))
        Select Case state
            Case "declined" : dialog.ProbeFailure = ServiceCommands.JobOf(ServiceControl.ManageResult.Declined)
            Case "failed" : dialog.ProbeFailure = ServiceCommands.JobOf(ServiceControl.ManageResult.Failed)
        End Select
        Return dialog
    End Function

    Private Shared Function ServiceAttempt(state As String) As Func(Of Task(Of ServiceControl.ManageResult))
        Select Case state
            Case "running"
                Return Async Function() As Task(Of ServiceControl.ManageResult)
                           Await Task.Delay(60000)
                           Return ServiceControl.ManageResult.Succeeded
                       End Function
            Case "done"
                Return Function() Task.FromResult(ServiceControl.ManageResult.Succeeded)
            Case "declined"
                Return Function() Task.FromResult(ServiceControl.ManageResult.Declined)
            Case Else
                Return Function() Task.FromResult(ServiceControl.ManageResult.Failed)
        End Select
    End Function

    Private Shared Function BuildConsentScene(state As String) As QuestionDialog
        Dim overLimit As Boolean = String.Equals(state, "over-limit", StringComparison.Ordinal)
        Dim isPartial As Boolean = String.Equals(state, "partial", StringComparison.Ordinal)
        Dim pkg As New LogPackage.LogPackageResult With {
            .Path = "C:\Users\Public\AppData\Local\Temp\fms-server-logs-20261125-140200.zip",
            .SizeBytes = If(overLimit, LogPackage.MaxPackageBytes + 1024L * 1024L, 184320L),
            .OverSizeLimit = overLimit,
            .IsPartial = isPartial,
            .ServerSourcesFound = True,
            .Entries = New List(Of String) From {
                "report.txt (4 KB)",
                "companion.log (42 KB)",
                "sftp-server.log (128 KB)",
                "diagnostics.json (10 KB)"
            }
        }
        Return HelpPage.ConsentDialog(pkg, Not overLimit)
    End Function

    Private Shared Function NoticeVariant(state As String) As String
        Select Case state
            Case "reveal-failed", "no-mail-handler", "mailto-failed"
                Return state
            Case Else
                Return "build-failed"
        End Select
    End Function

    Private Shared Function FixtureGrantProbe() As HostingProbe
        Dim st As New WorkerStatus With {
            .Running = True,
            .ListenPort = 2222,
            .Roots = New List(Of ShareFolder) From {
                New ShareFolder With {.hostPath = "D:\Photos", .name = "Photos", .readOnly = False},
                New ShareFolder With {.hostPath = "D:\Music\Albums", .name = "Albums", .readOnly = True},
                New ShareFolder With {.hostPath = "D:\Video\Phone", .name = "Phone video", .readOnly = False}
            }
        }
        Return HostingProbe.ForFixture(
            ServerFeatures.ServerHostMode.SystemService,
            ServiceControl.ServiceState.Running,
            canSwitch:=False,
            canManage:=True,
            answering:=True,
            status:=st)
    End Function

End Class
