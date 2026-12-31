Option Strict On
Option Explicit On
Option Infer On
Option Compare Binary

Imports System.Globalization
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion.AppCommands
Imports Sza.AppCommandsKit

''' <summary>What the three switch verbs read and change (ticket FMSWIN-1102). <see cref="Live"/> is the windows' own stores;
''' a fact gives its own, so that no test reaches the firewall, the worker or the registry.</summary>
Friend NotInheritable Class SetupSwitchPorts

    Friend Property SharingInstalled As Func(Of Boolean)
    Friend Property FeaturesEnabled As Func(Of Boolean)
    Friend Property HostMode As Func(Of ServerFeatures.ServerHostMode)
    Friend Property CanEnable As Func(Of Boolean)
    Friend Property CanWithdraw As Func(Of Boolean)
    ''' <summary>The one UAC prompt of turning the server features on.</summary>
    Friend Property Enable As Func(Of Task(Of ServerFeatures.EnableResult))
    ''' <summary>Stops sharing, then the one UAC prompt of turning the server features off.</summary>
    Friend Property Withdraw As Func(Of Task(Of ServerFeatures.WithdrawResult))

    Friend Property ReadLanOnly As Func(Of Boolean)
    ''' <summary>Stores "local network only" and gives it to a running worker; False leaves the old value stored.</summary>
    Friend Property ApplyLanOnly As Func(Of Boolean, Task(Of Boolean))

    Friend Property ReadLanViewers As Func(Of Boolean)
    Friend Property ReadViewerPort As Func(Of Integer)
    Friend Property OnAir As Func(Of Boolean)
    Friend Property WriteViewerPort As Action(Of Integer)
    ''' <summary>Stores "allow viewers on my network", applying it to a running broadcast first.</summary>
    Friend Property WriteLanViewers As Func(Of Boolean, LiveStartResult)

    Friend Shared Function Live() As SetupSwitchPorts
        Return New SetupSwitchPorts With {
            .SharingInstalled = Function() InstallComponentSelection.Current.Sharing,
            .FeaturesEnabled = Function() ServerFeatures.IsEnabled(),
            .HostMode = Function() ServerFeatures.HostMode(),
            .CanEnable = Function() ServerFeatures.CanEnable(),
            .CanWithdraw = Function() ServerFeatures.CanWithdraw(),
            .Enable = Function() Task.Run(Function() ServerFeatures.EnableViaElevation()),
            .Withdraw = AddressOf StopSharingAndWithdrawAsync,
            .ReadLanOnly = AddressOf StoredLanOnly,
            .ApplyLanOnly = AddressOf ApplyLanOnlyAsync,
            .ReadLanViewers = Function() LiveBroadcastOptions.ForHive().Load().AllowLanVideoViewers,
            .ReadViewerPort = Function() LiveProducerSettings.ClampPort(LiveBroadcastOptions.ForHive().Load().AudioPort),
            .OnAir = AddressOf BroadcastOnAir,
            .WriteViewerPort = AddressOf StoreViewerPort,
            .WriteLanViewers = AddressOf StoreLanViewers}
    End Function

    Private Shared Async Function StopSharingAndWithdrawAsync() As Task(Of ServerFeatures.WithdrawResult)
        Try
            Await ShareController.StopServerAsync(ServerStopRecord.OriginUser)
        Catch ex As Exception
            AppFileLogger.LogException("Withdraw: stopping the server", ex)
        End Try
        Return Await Task.Run(Function() ServerFeatures.WithdrawViaElevation())
    End Function

    Private Shared Function StoredLanOnly() As Boolean
        Dim s As New ShareSettings()
        s.Load()
        Return s.LanOnly
    End Function

    Private Shared Sub StoreLanOnly(value As Boolean)
        Dim s As New ShareSettings()
        s.Load()
        s.LanOnly = value
        s.Save()
    End Sub

    ''' <summary>With no worker to tell, the value is stored and goes with the next start of sharing; with one, it is the
    ''' window's own apply (<see cref="NetworkPolicyApply"/>) with the port and the connection cap left as they are.</summary>
    Private Shared Async Function ApplyLanOnlyAsync(wanted As Boolean) As Task(Of Boolean)
        Dim status As WorkerStatus = Nothing
        If ServerFeatures.IsEnabled() Then status = Await ShareController.GetStatusAsync()
        If status Is Nothing Then
            StoreLanOnly(wanted)
            Return StoredLanOnly() = wanted
        End If
        Dim baseline As NetworkPolicyBaseline = NetworkPolicyBaseline.Read(status)
        Dim draft As New NetworkPolicyDraft With {.Port = baseline.ShownPort, .MaxConnections = baseline.MaxConnections, .LanOnly = wanted}
        Dim outcome As NetworkApplyOutcome = Await NetworkPolicyApply.RunAsync(draft, baseline, status, New CommandConsent(), CancellationToken.None)
        If outcome.Result = NetworkApplyResult.Applied Then Return True
        If outcome.Result <> NetworkApplyResult.SaveFailed Then StoreLanOnly(Not wanted)
        Return False
    End Function

    Private Shared Function BroadcastOnAir() As Boolean
        Dim state As LiveProducerState = LiveBroadcastHost.CurrentState()
        Return state IsNot Nothing AndAlso state.Running
    End Function

    ' An open "Live broadcast" page holds copies of these values and writes the port back at a start: both are updated.
    Private Shared Sub StoreViewerPort(port As Integer)
        LiveBroadcastOptions.ForHive().SetAudioPort(port)
        LiveSessionState.Current.AudioPort = port
    End Sub

    Private Shared Function StoreLanViewers(allow As Boolean) As LiveStartResult
        Dim controller As LiveBroadcastController = If(BroadcastOnAir(), LiveBroadcastHost.Controller(), Nothing)
        Dim result As LiveStartResult = LiveBroadcastOptions.ForHive().SetAllowLanViewers(allow, controller)
        If result.Ok Then LiveSessionState.Current.AllowLanVideoViewers = allow
        Return result
    End Function

    ''' <summary>The command line is the person's consent, so the window's question is already answered. The port does not
    ''' change here, so its question is never asked.</summary>
    Private NotInheritable Class CommandConsent
        Implements INetworkPolicyQuestions

        Public Function ConfirmPortChangeAsync(oldPort As Integer, newPort As Integer, serviceHost As Boolean) As Task(Of Boolean) _
            Implements INetworkPolicyQuestions.ConfirmPortChangeAsync
            Return Task.FromResult(False)
        End Function

        Public Function ConfirmLanOnlyAsync() As Task(Of Boolean) Implements INetworkPolicyQuestions.ConfirmLanOnlyAsync
            Return Task.FromResult(True)
        End Function

    End Class

End Class

''' <summary>
''' <c>setup server-features</c>, <c>setup lan-only</c> and <c>setup lan-viewers</c> (ticket FMSWIN-1102), with their state in
''' <c>setup status</c>. Same limits as the other setup verbs (<see cref="ShareManagerSetupCli"/>), which checks <c>--yes</c>
''' before a call gets here: it is needed by the direction that widens access, so by <c>lan-only off</c> and not by
''' <c>lan-only on</c>.
''' </summary>
Friend Module ShareManagerSetupSwitchesCli

    Friend Const ServerFeaturesVerb As String = "setup server-features"
    Friend Const LanOnlyVerb As String = "setup lan-only"
    Friend Const LanViewersVerb As String = "setup lan-viewers"

    ''' <summary>The value of <c>--port</c> as a port a broadcast may bind.</summary>
    Friend Function TryReadPort(text As String, ByRef port As Integer) As Boolean
        Return Integer.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, port) AndAlso
               port >= LiveProducerSettings.MinPort AndAlso port <= LiveProducerSettings.MaxPort
    End Function

    Friend Async Function ServerFeaturesAsync(wanted As Boolean, requestId As String, ports As SetupSwitchPorts) As Task(Of AppCommandResponse)
        Dim label As String = Localization.T("Функции сервера общего доступа")
        Dim changed As Boolean = ports.FeaturesEnabled.Invoke() <> wanted
        If changed AndAlso wanted Then
            If Not ports.SharingInstalled.Invoke() OrElse Not ports.CanEnable.Invoke() Then
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing,
                                                 Localization.T("Компонент общего доступа не установлен - включать нечего."))
            End If
            Select Case Await ports.Enable.Invoke()
                Case ServerFeatures.EnableResult.Enabled
                Case ServerFeatures.EnableResult.Declined
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Cancelled,
                                                     HostingText.ManageResultLine(ServiceControl.ManageResult.Declined))
                Case Else
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error],
                                                     Localization.T("Не удалось открыть порт в брандмауэре Windows."))
            End Select
            If Not ports.FeaturesEnabled.Invoke() Then Return ShareManagerSetupCli.NotSaved(requestId)
        ElseIf changed Then
            If Not ports.CanWithdraw.Invoke() Then
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing,
                    Localization.T("Функции сервера здесь включены службой Windows или пакетом программы и командой не выключаются."))
            End If
            Select Case Await ports.Withdraw.Invoke()
                Case ServerFeatures.WithdrawResult.Withdrawn
                Case ServerFeatures.WithdrawResult.Declined
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Cancelled,
                        Localization.T("Ничего не изменено: права администратора не получены. Раздача остановлена - её можно снова включить в главном окне."))
                Case ServerFeatures.WithdrawResult.StillEnabledByInstaller
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error],
                        Localization.T("Разрешение в брандмауэре удалено, но функции сервера включены установщиком для всего компьютера. Чтобы выключить их полностью, измените установку: Параметры Windows - Приложения."))
                Case Else
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error], HostingText.ManageFailedLine())
            End Select
        End If
        If changed Then SettingsChangedNotice.Raise()
        Dim data As AppJsonValue = ServerState(ports)
        data.Add("changed", AppJsonValue.Flag(changed))
        Return Answer(requestId, wanted, changed, label, Localization.T("Сеть"), data)
    End Function

    Friend Async Function LanOnlyAsync(wanted As Boolean, requestId As String, ports As SetupSwitchPorts) As Task(Of AppCommandResponse)
        Dim changed As Boolean = ports.ReadLanOnly.Invoke() <> wanted
        If changed Then
            If Not Await ports.ApplyLanOnly.Invoke(wanted) Then
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error],
                                                 Localization.T("Работающая раздача не приняла изменение. Настройка осталась прежней."))
            End If
            SettingsChangedNotice.Raise()
        End If
        Dim data As AppJsonValue = AppJsonValue.NewObject()
        data.Add("lanOnly", AppJsonValue.Flag(wanted))
        data.Add("changed", AppJsonValue.Flag(changed))
        Return Answer(requestId, wanted, changed, Localization.T("Только локальная сеть (без доступа из интернета)"),
                      Localization.T("Сеть"), data)
    End Function

    ''' <summary><paramref name="port"/> is Nothing when <c>--port</c> was not given. The port cannot change on air, as in the
    ''' window.</summary>
    Friend Function LanViewers(wanted As Boolean, port As Integer?, requestId As String, ports As SetupSwitchPorts) As AppCommandResponse
        Dim portChanged As Boolean = port.HasValue AndAlso port.Value <> ports.ReadViewerPort.Invoke()
        If portChanged AndAlso ports.OnAir.Invoke() Then
            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Busy,
                                             Localization.T("Сначала остановите трансляцию: порт не меняется во время эфира."))
        End If
        Dim stateChanged As Boolean = ports.ReadLanViewers.Invoke() <> wanted
        If portChanged Then
            ports.WriteViewerPort.Invoke(port.Value)
            If ports.ReadViewerPort.Invoke() <> port.Value Then Return ShareManagerSetupCli.NotSaved(requestId)
        End If
        If stateChanged Then
            Dim result As LiveStartResult = ports.WriteLanViewers.Invoke(wanted)
            If Not result.Ok Then
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error],
                                                 LiveStartRefusals.Sentence(result, ports.ReadViewerPort.Invoke(), True, wanted))
            End If
        End If
        Dim changed As Boolean = portChanged OrElse stateChanged
        If changed Then SettingsChangedNotice.Raise()
        Dim data As AppJsonValue = ViewersState(ports)
        data.Add("changed", AppJsonValue.Flag(changed))
        Return Answer(requestId, wanted, changed, Localization.T("Разрешить зрителям в моей сети"),
                      Localization.T("Живая трансляция"), data)
    End Function

    ''' <summary>The three states <c>setup status</c> adds.</summary>
    Friend Sub AddState(data As AppJsonValue, ports As SetupSwitchPorts)
        data.Add("serverFeatures", ServerState(ports))
        data.Add("lanOnly", AppJsonValue.Flag(ports.ReadLanOnly.Invoke()))
        data.Add("lanViewers", ViewersState(ports))
    End Sub

    Private Function ServerState(ports As SetupSwitchPorts) As AppJsonValue
        Dim state As AppJsonValue = AppJsonValue.NewObject()
        state.Add("enabled", AppJsonValue.Flag(ports.FeaturesEnabled.Invoke()))
        state.Add("host", AppJsonValue.Text(HostToken(ports.HostMode.Invoke())))
        Return state
    End Function

    Private Function ViewersState(ports As SetupSwitchPorts) As AppJsonValue
        Dim state As AppJsonValue = AppJsonValue.NewObject()
        state.Add("enabled", AppJsonValue.Flag(ports.ReadLanViewers.Invoke()))
        state.Add("port", AppJsonValue.Number(ports.ReadViewerPort.Invoke()))
        state.Add("onAir", AppJsonValue.Flag(ports.OnAir.Invoke()))
        Return state
    End Function

    Private Function HostToken(mode As ServerFeatures.ServerHostMode) As String
        Select Case mode
            Case ServerFeatures.ServerHostMode.SystemService : Return ShareManagerCommandTable.HostService
            Case ServerFeatures.ServerHostMode.UserSession : Return ShareManagerCommandTable.HostUser
            Case Else : Return ShareManagerCommandTable.HostNone
        End Select
    End Function

    Private Function Answer(requestId As String, wanted As Boolean, changed As Boolean, label As String, page As String,
                            data As AppJsonValue) As AppCommandResponse
        Dim message As String = Localization.T("Команда выполнена.")
        If changed Then
            message = If(wanted, Localization.TF("Включено командой: «{0}». Выключить можно в настройках, страница «{1}».", label, page),
                                 Localization.TF("Выключено командой: «{0}».", label))
        End If
        Return AppCommandsProtocol.DoneResponse(requestId, message, data)
    End Function

End Module
