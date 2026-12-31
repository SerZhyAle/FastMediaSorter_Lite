Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

''' <summary>How the one elevated repair ended.</summary>
Friend Enum FirewallRepairKind
    ''' <summary>The step succeeded.</summary>
    Done = 0
    ''' <summary>The user refused the administrator prompt.</summary>
    Declined = 1
    ''' <summary>The step ran or was tried and did not succeed.</summary>
    Failed = 2
End Enum

''' <summary>The result of <see cref="FirewallRepair.Run"/> with the one sentence that says it. A surface may stay silent on
''' <see cref="FirewallRepairKind.Done"/> and <see cref="FirewallRepairKind.Declined"/> and show only a failure.</summary>
Friend NotInheritable Class FirewallRepairOutcome
    Friend ReadOnly Property Kind As FirewallRepairKind
    Friend ReadOnly Property Text As String

    Friend Sub New(kind As FirewallRepairKind, text As String)
        Me.Kind = kind
        Me.Text = If(text, "")
    End Sub
End Class

''' <summary>
''' The repair behind a blocked sharing port, without a window (ticket FMSWIN-0400, part 11-F2; share-companion rule "Every
''' firewall delete names a program"): the question to ask and the one elevated step - the helper's <c>repair</c> where the
''' Windows service hosts the server, <see cref="ServerFeatures.EnableViaElevation"/> where the program does. It asks nothing
''' itself: a caller runs it only after the user agreed to <see cref="Question"/>, and off the UI thread.
''' </summary>
Friend NotInheritable Class FirewallRepair

    Private ReadOnly _serviceHost As Func(Of Boolean)
    Private ReadOnly _repairService As Func(Of ServiceControl.ManageResult)
    Private ReadOnly _enableForUser As Func(Of ServerFeatures.EnableResult)
    Private ReadOnly _hasCustomEnableForUser As Boolean
    Private ReadOnly _hostModeChanged As Action

    Friend Sub New()
        Me.New(Nothing, Nothing, Nothing, Nothing)
    End Sub

    ''' <summary>The same with the outside effects replaceable (a fixture or a fact hands in its own; the product passes
    ''' Nothing).</summary>
    Friend Sub New(serviceHost As Func(Of Boolean),
                   repairService As Func(Of ServiceControl.ManageResult),
                   enableForUser As Func(Of ServerFeatures.EnableResult),
                   hostModeChanged As Action)
        _serviceHost = serviceHost
        If _serviceHost Is Nothing Then _serviceHost = Function() ServerFeatures.IsSystemServiceHost()
        _repairService = repairService
        If _repairService Is Nothing Then _repairService = Function() ServiceControl.Manage(ServiceControl.ManageAction.Repair)
        _enableForUser = enableForUser
        _hasCustomEnableForUser = (enableForUser IsNot Nothing)
        If _enableForUser Is Nothing Then _enableForUser = Function() ServerFeatures.EnableViaElevation()
        _hostModeChanged = hostModeChanged
        If _hostModeChanged Is Nothing Then _hostModeChanged = Sub() ServerFeatures.RefreshHostMode()
    End Sub

    ''' <summary>True when the Windows service hosts the server; read on every call.</summary>
    Friend ReadOnly Property IsServiceHost As Boolean
        Get
            Return _serviceHost()
        End Get
    End Property

    ''' <summary>The question for the host mode of the moment.</summary>
    Friend Function Question(port As Integer) As (Title As String, Prompt As String, Affirmative As String)
        Return QuestionFor(IsServiceHost, port)
    End Function

    ''' <summary>The question for a host mode the caller has read, so that the question and <see cref="Run(Boolean)"/> speak
    ''' of the same one.</summary>
    Friend Shared Function QuestionFor(serviceHost As Boolean, port As Integer) As (Title As String, Prompt As String, Affirmative As String)
        If serviceHost Then
            Dim svcPrompt As String = If(port > 0,
                Localization.TF("Восстановить регистрацию службы раздачи и правило брандмауэра для порта {0}? Служба перезапустится, раздача прервётся на несколько секунд. Windows попросит подтверждения администратора.", port),
                Localization.T("Восстановить регистрацию службы раздачи и правила брандмауэра? Служба перезапустится, раздача прервётся на несколько секунд. Windows попросит подтверждения администратора."))
            Return (Localization.T("Восстановить службу раздачи?"), svcPrompt, Localization.T("Восстановить"))
        End If
        Dim userPrompt As String = If(port > 0,
            Localization.TF("Открыть порт {0} в брандмауэре Windows для программы раздачи? Windows попросит подтверждения администратора.", port),
            Localization.T("Убрать запрещающие правила и разрешить программе раздачи доступ в брандмауэре Windows? Windows попросит подтверждения администратора."))
        Return (Localization.T("Открыть порт в брандмауэре?"), userPrompt, Localization.T("Открыть порт"))
    End Function

    ''' <summary>The elevated step for the host mode of the moment (one UAC prompt).</summary>
    Friend Function Run() As FirewallRepairOutcome
        Return Run(IsServiceHost)
    End Function

    ''' <summary>The elevated step for a host mode the caller has read. An exception is logged and answered as a failure;
    ''' only a cancellation passes through.</summary>
    Friend Function Run(serviceHost As Boolean) As FirewallRepairOutcome
        Try
            If serviceHost Then
                Dim res As ServiceControl.ManageResult = _repairService()
                Select Case res
                    Case ServiceControl.ManageResult.Succeeded
                        _hostModeChanged()
                        Return New FirewallRepairOutcome(FirewallRepairKind.Done, HostingText.ManageResultLine(res))
                    Case ServiceControl.ManageResult.Declined
                        Return New FirewallRepairOutcome(FirewallRepairKind.Declined, HostingText.ManageResultLine(res))
                    Case Else
                        Return New FirewallRepairOutcome(FirewallRepairKind.Failed, HostingText.ManageResultLine(res))
                End Select
            End If
            Dim resUser As ServerFeatures.EnableResult
            If Not _hasCustomEnableForUser AndAlso Not ServerFeatures.IsStrictEnabled() AndAlso ServerFeatures.IsPersonalCircleActive() Then
                resUser = ServerFeatures.PrepareFirewallViaElevation()
            Else
                resUser = _enableForUser()
            End If
            Select Case resUser
                Case ServerFeatures.EnableResult.Enabled
                    Return New FirewallRepairOutcome(FirewallRepairKind.Done,
                                                     HostingText.ManageResultLine(ServiceControl.ManageResult.Succeeded))
                Case ServerFeatures.EnableResult.Declined
                    Return New FirewallRepairOutcome(FirewallRepairKind.Declined,
                                                     HostingText.ManageResultLine(ServiceControl.ManageResult.Declined))
                Case Else
                    Return UserFailure()
            End Select
        Catch ex As Exception When Not TypeOf ex Is OperationCanceledException
            AppFileLogger.LogException("Port check: repair", ex)
            Return UserFailure()
        End Try
    End Function

    Private Shared Function UserFailure() As FirewallRepairOutcome
        Return New FirewallRepairOutcome(FirewallRepairKind.Failed,
                                         Localization.T("Не удалось открыть порт в брандмауэре Windows."))
    End Function

End Class
