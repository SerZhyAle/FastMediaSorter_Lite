Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports FastMediaSorterCompanion
Imports Fms.UiKit.Host
Imports Fms.UiKit.Model

''' <summary>Fixture values for the four settings pages of share-main (ticket FMSWIN-0401, slices 12-B..12-E).</summary>
Friend Module ManagerSettings

    Friend Function Startup(state As String, Optional parts As IInstalledParts = Nothing,
                            Optional setId As String = "sharing") As StartupSnapshot
        Dim normalized As String = If(state, "default").ToLowerInvariant()
        Dim isStore As Boolean = String.Equals(setId, "store", StringComparison.Ordinal)
        Dim hasViewer As Boolean = If(parts IsNot Nothing, parts.Has("viewer"), Not String.Equals(setId, "server", StringComparison.Ordinal))
        Dim isBroken As Boolean = String.Equals(normalized, "broken", StringComparison.Ordinal)
        Return New StartupSnapshot With {
            .AutostartOn = Not isStore AndAlso Not isBroken,
            .OpenWindowOnStart = False,
            .AppCommandsAllowed = False,
            .AutostartNote = If(isBroken,
                                Localization.T("Этот пункт автозагрузки отключён в Windows (Диспетчер задач - Автозагрузка приложений), поэтому значок не появляется при входе. Поставьте галочку заново, чтобы включить его."),
                                ""),
            .ViewerPath = If(hasViewer, "C:\Program Files\FastMediaSorter_LITE\FastMediaSorter_LITE.exe", ""),
            .Theme = ThemeModes.ToSetting(ThemeMode.System),
            .Language = "ru"
        }
    End Function

    Friend Sub Apply(ctx As ManagerPageContext, state As String, parts As IInstalledParts, setId As String)
        If ctx Is Nothing Then Return
        Dim normalized As String = If(state, "default").ToLowerInvariant()
        Dim isStore As Boolean = String.Equals(setId, "store", StringComparison.Ordinal)
        Dim isServiceSet As Boolean = parts IsNot Nothing AndAlso parts.Has("service")
        Dim hasViewer As Boolean = parts Is Nothing OrElse parts.Has("viewer")

        ctx.IsFixture = True
        ctx.IsPackagedOverride = isStore
        ctx.Startup.UseFixture(Startup(normalized, parts, setId))

        ctx.NetworkBaseline = New NetworkPolicyBaseline(2222, 2222, ShareSettings.DefaultMaxConnections, False)
        ctx.OpenedWithPort = 2222
        ctx.NetworkServiceHost = isServiceSet OrElse String.Equals(normalized, "s2", StringComparison.Ordinal) OrElse
                                 String.Equals(normalized, "s3", StringComparison.Ordinal) OrElse
                                 String.Equals(normalized, "s4", StringComparison.Ordinal)
        ctx.CanWithdrawServer = Not isStore AndAlso Not isServiceSet
        ctx.NetworkPortBroken = String.Equals(normalized, "broken", StringComparison.Ordinal)

        If String.Equals(normalized, "pending", StringComparison.Ordinal) Then
            Dim dv As New DraftValues()
            dv.Bind("numPort", Function() CObj(2222))
            dv.Bind("numMaxConns", Function() CObj(ShareSettings.DefaultMaxConnections))
            dv.Bind("chkLanOnly", Function() CObj(False))
            dv.SetPending("numPort", 2223)
            ctx.NetworkDraftValues = dv
        Else
            ctx.NetworkDraftValues = Nothing
        End If

        ctx.HostingProbe = BuildHostingProbe(normalized, ctx.LastStatus, hasViewer)
        ctx.HostingProbeBusy = String.Equals(normalized, "probing", StringComparison.Ordinal)
    End Sub

    Private Function BuildHostingProbe(normalized As String, status As WorkerStatus, hasViewer As Boolean) As HostingProbe
        Dim runningStatus As WorkerStatus = If(status, New WorkerStatus With {.Running = True, .ListenPort = 2222})
        Select Case normalized
            Case "s1"
                Return HostingProbe.ForFixture(
                    ServerFeatures.ServerHostMode.UserSession,
                    ServiceControl.ServiceState.NotInstalled,
                    canSwitch:=True,
                    canManage:=False,
                    answering:=True,
                    status:=runningStatus,
                    dataDir:="C:\Users\User\AppData\Local\FastMediaSorterCompanion",
                    isOrdinary:=True)
            Case "s3"
                Dim stoppedStatus As New WorkerStatus With {
                    .Running = False,
                    .ListenPort = 2222,
                    .Roots = runningStatus.Roots
                }
                Return HostingProbe.ForFixture(
                    ServerFeatures.ServerHostMode.SystemService,
                    ServiceControl.ServiceState.Stopped,
                    canSwitch:=False,
                    canManage:=True,
                    answering:=False,
                    status:=stoppedStatus,
                    dataDir:="C:\ProgramData\FastMediaSorterCompanion",
                    isOrdinary:=hasViewer)
            Case "s4"
                Return HostingProbe.ForFixture(
                    ServerFeatures.ServerHostMode.SystemService,
                    ServiceControl.ServiceState.Running,
                    canSwitch:=False,
                    canManage:=False,
                    answering:=True,
                    status:=runningStatus,
                    dataDir:="C:\ProgramData\FastMediaSorterCompanion",
                    isOrdinary:=True)
            Case Else
                ' default, s2, probing
                Return HostingProbe.ForFixture(
                    ServerFeatures.ServerHostMode.SystemService,
                    ServiceControl.ServiceState.Running,
                    canSwitch:=False,
                    canManage:=True,
                    answering:=True,
                    status:=runningStatus,
                    dataDir:="C:\ProgramData\FastMediaSorterCompanion",
                    isOrdinary:=hasViewer)
        End Select
    End Function

End Module
