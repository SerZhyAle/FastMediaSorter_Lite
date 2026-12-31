Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>W1 «Сеть» (structure/sm-settings.md section 2, ticket FMSWIN-0401 slice 12-C).
''' One header-less group with the draft set networkPolicy and the withdraw command.</summary>
Friend NotInheritable Class NetworkPage

    Private Sub New()
    End Sub

    Private NotInheritable Class WarnedInPendingLine
        Implements INetworkPolicyQuestions

        Friend Shared ReadOnly Instance As New WarnedInPendingLine()

        Private Sub New()
        End Sub

        Public Function ConfirmPortChangeAsync(oldPort As Integer, newPort As Integer, serviceHost As Boolean) As Task(Of Boolean) _
            Implements INetworkPolicyQuestions.ConfirmPortChangeAsync
            Return Task.FromResult(True)
        End Function

        Public Function ConfirmLanOnlyAsync() As Task(Of Boolean) _
            Implements INetworkPolicyQuestions.ConfirmLanOnlyAsync
            Return Task.FromResult(True)
        End Function
    End Class

    Friend Shared Function Node(ctx As ManagerPageContext) As PageNode
        Return New PageNode("network", Localization.T("Сеть"), "system.wifi") With {
            .Purpose = Localization.T("Подключения и доступ к общим папкам."),
            .IdentityInk = "settingsNavResources",
            .HelpId = "share-main.network",
            .Part = "sharing",
            .Availability = Function() If(ctx.ServerFeaturesOn AndAlso (ctx.WorkerAvailable OrElse ctx.NetworkPortBroken),
                                          Availability.Ready,
                                          Availability.Absent),
            .Content = Function() CType(Build(ctx), PageContent)}
    End Function

    Friend Shared Function PendingLine(ctx As ManagerPageContext, d As DraftValues) As String
        If d Is Nothing OrElse ctx Is Nothing Then Return ""
        Dim b As NetworkPolicyBaseline = ctx.NetworkBaseline
        If d.IsChanged("numPort") AndAlso b IsNot Nothing AndAlso b.PortInForce > 0 Then
            Dim newPort As Integer = d.Get(Of Integer)("numPort")
            If newPort <> b.PortInForce Then
                Dim line As String = Localization.TF("Порт {0} ещё не применён - нажмите «Применить».", newPort) & " " &
                                     Localization.T("Все QR-коды и файлы .fmscfg, уже выданные телефонам, и правило проброса порта на роутере перестанут работать - их придётся создать заново. Работающая раздача перезапустится на новом порту.")
                If ctx.NetworkServiceHost Then
                    line &= " " & Localization.T("Раздачу ведёт служба Windows: при перезапуске Windows может запросить подтверждение администратора.")
                End If
                Return line
            End If
        End If
        If d.IsChanged("chkLanOnly") AndAlso d.Get(Of Boolean)("chkLanOnly") AndAlso
           (b Is Nothing OrElse Not b.LanOnly) AndAlso
           NetworkPolicyApply.LiveServerRunning(ctx.LastStatus) Then
            Return Localization.T("Изменения сети ещё не применены - нажмите «Применить».") & " " &
                   Localization.T("Программа перестанет просить роутер открыть порт (UPnP/NAT-PMP) и не будет выдавать адрес из интернета. Адрес из интернета в уже выданных кодах перестанет работать; по локальной сети всё продолжит работать. Работающая раздача перезапустится.")
        End If
        If d.ChangedIds.Count > 0 Then
            Return Localization.T("Изменения сети ещё не применены - нажмите «Применить».")
        End If
        Return ""
    End Function

    Friend Shared Function ResultOf(outcome As NetworkApplyOutcome) As DraftResult
        If outcome Is Nothing Then Return DraftResult.Refused(Localization.T("Не удалось сохранить настройки. Попробуйте ещё раз."))
        Select Case outcome.Result
            Case NetworkApplyResult.Applied
                Return DraftResult.Applied
            Case NetworkApplyResult.Declined
                Return DraftResult.Refused(String.Empty)
            Case NetworkApplyResult.SaveFailed
                Return DraftResult.Refused(Localization.T("Не удалось сохранить настройки. Попробуйте ещё раз."))
            Case NetworkApplyResult.PushRefused, NetworkApplyResult.NotServed
                Dim portWarn As String = ShareController.PortWarning(outcome.Status)
                If Not String.IsNullOrEmpty(portWarn) Then Return DraftResult.Refused(portWarn)
                Dim policyWarn As String = ShareController.PolicyWarning()
                If Not String.IsNullOrEmpty(policyWarn) Then Return DraftResult.Refused(policyWarn)
                Return DraftResult.Refused(String.Empty)
            Case Else
                Return DraftResult.Refused(String.Empty)
        End Select
    End Function

    Private Shared Async Function ApplyAsync(ctx As ManagerPageContext, d As DraftValues) As Task(Of DraftResult)
        Dim b As NetworkPolicyBaseline = If(ctx.NetworkBaseline, New NetworkPolicyBaseline(0, ShareSettings.SuggestedFixedPort, ShareSettings.DefaultMaxConnections, False))
        Dim draft As New NetworkPolicyDraft With {
            .Port = If(d.IsChanged("numPort"), d.Get(Of Integer)("numPort"), b.ShownPort),
            .MaxConnections = If(d.IsChanged("numMaxConns"), d.Get(Of Integer)("numMaxConns"), b.MaxConnections),
            .LanOnly = If(d.IsChanged("chkLanOnly"), d.Get(Of Boolean)("chkLanOnly"), b.LanOnly)
        }
        Dim outcome As NetworkApplyOutcome = Await NetworkPolicyApply.RunAsync(
            draft, b, ctx.LastStatus, WarnedInPendingLine.Instance, CancellationToken.None)
        If outcome IsNot Nothing AndAlso outcome.Result = NetworkApplyResult.Applied Then
            ctx.NetworkBaseline = New NetworkPolicyBaseline(draft.Port, draft.Port, draft.MaxConnections, draft.LanOnly)
        End If
        Return ResultOf(outcome)
    End Function

    Private Shared Function Build(ctx As ManagerPageContext) As SettingsPage
        Dim canWithdraw As Boolean = ctx.CanWithdrawServer
        Dim draftSet As New DraftSet("networkPolicy", Localization.T("Применить"), Function(d) ApplyAsync(ctx, d)) With {
            .RevertCaption = Localization.T("Отменить изменения"),
            .PendingText = Function(d) PendingLine(ctx, d),
            .Values = ctx.NetworkDraftValues}

        Dim pickFreePort As New KitCommand("network.pickFreePort", Localization.T("Подобрать свободный"),
            Function(c)
                Dim shown As Integer = If(ctx.NetworkBaseline IsNot Nothing, ctx.NetworkBaseline.ShownPort, ShareSettings.SuggestedFixedPort)
                Dim found As Integer = FreePortFinder.FindFree(shown)
                If found <> ShareSettings.UnsetPort Then
                    c.Session.Notify(Localization.TF("Свободный порт: {0} - введите его в поле «Порт».", found), Tone.Neutral)
                End If
                Return Task.CompletedTask
            End Function) With {
            .Glyph = "action.refresh"}

        Dim withdrawCmd As New KitCommand("network.withdraw", Localization.T("Выключить функции сервера.."),
            Function(c) RunWithdrawAsync(ctx, c)) With {
            .Glyph = "system.power",
            .Rank = CommandRank.Destructive,
            .Elevated = True,
            .Confirm = Function(c) WithdrawQuestion()}

        Dim rows As SettingBase() = {
            New BoolSetting("chkLanOnly", Localization.T("Только локальная сеть (без доступа из интернета)")) With {
                .Description = Localization.T("Относится ко всей раздаче, а не к одному коду: пока включено, программа не просит роутер открыть порт (UPnP/NAT-PMP) и не даёт адрес из интернета. Адрес из интернета, уже вписанный в выданные коды, перестаёт работать; по локальной сети всё работает как раньше."),
                .Glyph = "system.network-policy",
                .Apply = ApplyMode.Draft,
                .DraftSet = "networkPolicy",
                .Read = Function() ctx.NetworkBaseline.LanOnly,
                .DefaultValue = Function() False},
            New NumberSetting("numPort", Localization.T("Порт")) With {
                .Description = ShareText.PortHint(),
                .Minimum = ShareSettings.MinFixedPort,
                .Maximum = ShareSettings.MaxFixedPort,
                .Increment = 1,
                .Apply = ApplyMode.Draft,
                .DraftSet = "networkPolicy",
                .Read = Function() ctx.NetworkBaseline.ShownPort,
                .DefaultValue = Function() ShareSettings.SuggestedFixedPort,
                .Command = pickFreePort},
            New NumberSetting("numMaxConns", Localization.T("Максимум одновременных подключений")) With {
                .Description = Localization.T("Сколько устройств могут быть подключены одновременно. По умолчанию 10; можно от 1 до 99999. Значение меньше 2 может кратко отклонять переподключение телефона."),
                .Minimum = ShareSettings.MinMaxConnections,
                .Maximum = ShareSettings.MaxMaxConnections,
                .Increment = 1,
                .Apply = ApplyMode.Draft,
                .DraftSet = "networkPolicy",
                .Read = Function() ctx.NetworkBaseline.MaxConnections,
                .DefaultValue = Function() ShareSettings.DefaultMaxConnections},
            New InfoSetting("networkReachNote", Localization.T("Доступ")) With {
                .Value = Function() ShareText.NetworkReachNote(),
                .Tone = Function() Tone.Neutral},
            New ActionSetting("withdrawServer", Localization.T("Выключить функции сервера..")) With {
                .Description = Localization.T("Останавливает раздачу и убирает разрешение в брандмауэре Windows (нужны права администратора). Список папок и пароль сохраняются; включить всё снова можно в любой момент."),
                .VisibleWhen = Function() canWithdraw,
                .Commands = New KitCommand() {withdrawCmd}}}

        Dim lanOnlyWarning As New SettingGroup("network.lanOnly", "") With {
            .Collapsible = False,
            .InitiallyOpen = True,
            .Availability = Function()
                                Dim line As String = NetworkStateText.LanOnlyLine()   ' one read: the worker's answer may change between two
                                Return If(line.Length > 0, Availability.Off(line, Nothing), Availability.Ready)
                            End Function,
            .VisibleWhen = Function() NetworkStateText.LanOnlyLine().Length > 0,
            .Rows = Array.Empty(Of SettingBase)()}

        Dim portWarning As New SettingGroup("network.portWarning", "") With {
            .Collapsible = False,
            .InitiallyOpen = True,
            .Availability = Function()
                                Dim line As String = ctx.NetworkPortLine()
                                Return If(line.Length > 0, Availability.Broken(line, Nothing), Availability.Ready)
                            End Function,
            .VisibleWhen = Function() ctx.NetworkPortLine().Length > 0,
            .Rows = Array.Empty(Of SettingBase)()}

        Return New SettingsPage With {
            .ShowRowCounts = False,
            .DraftSets = New DraftSet() {draftSet},
            .Groups = New SettingGroup() {
                portWarning,
                lanOnlyWarning,
                New SettingGroup("access", "") With {.Collapsible = False, .Rows = rows}},
            .Refresh = Function(ct) ctx.RefreshNetworkAsync(ct),
            .RefreshEvery = TimeSpan.Zero,
            .Subscribe = Function(changed) ctx.OnFoldersChanged(changed)}
    End Function

    Private Shared Async Function RunWithdrawAsync(ctx As ManagerPageContext, c As CommandContext) As Task
        Try
            Await ShareController.StopServerAsync(ServerStopRecord.OriginUser)
        Catch ex As Exception
            AppFileLogger.LogException("Withdraw: stopping the server", ex)
        End Try
        Dim r As ServerFeatures.WithdrawResult = Await Task.Run(Function() ServerFeatures.WithdrawViaElevation())
        Select Case r
            Case ServerFeatures.WithdrawResult.Withdrawn
                SettingsChangedNotice.Raise()
                ctx.ReportPartsChanged()
                c.Session.Notify(Localization.T("Функции сервера выключены."), Tone.Ok)
                Await c.Session.RefreshAsync()
            Case ServerFeatures.WithdrawResult.StillEnabledByInstaller
                SettingsChangedNotice.Raise()
                Await c.Session.ShowAsync(WithdrawResult(r))
                Await c.Session.RefreshAsync()
            Case Else
                Await c.Session.ShowAsync(WithdrawResult(r))
        End Select
    End Function

    Friend Shared Function WithdrawQuestion() As QuestionDialog
        Return New QuestionDialog("withdraw-server",
                                  Localization.T("Выключение функций сервера"),
                                  Localization.T("Выключить функции сервера?")) With {
            .Detail = Localization.T("Раздача остановится, подключённые телефоны будут отключены, а разрешение в брандмауэре Windows будет удалено - для этого понадобятся права администратора. Список папок и пароль сохранятся; включить всё снова можно в любой момент."),
            .Severity = Tone.Warning,
            .Width = DialogWidth.Medium,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                New DialogAnswer("withdraw", Localization.T("Выключить"), AnswerRole.Affirmative) With {.Elevated = True}}}
    End Function

    Friend Shared Function WithdrawResult(r As ServerFeatures.WithdrawResult) As QuestionDialog
        Dim msg As String
        Dim sev As Tone
        Select Case r
            Case ServerFeatures.WithdrawResult.Declined
                msg = Localization.T("Ничего не изменено: права администратора не получены. Раздача остановлена - её можно снова включить в главном окне.")
                sev = Tone.Info
            Case ServerFeatures.WithdrawResult.StillEnabledByInstaller
                msg = Localization.T("Разрешение в брандмауэре удалено, но функции сервера включены установщиком для всего компьютера. Чтобы выключить их полностью, измените установку: Параметры Windows - Приложения.")
                sev = Tone.Info
            Case Else
                msg = HostingText.ManageFailedLine()
                sev = Tone.Warning
        End Select
        Return New QuestionDialog("withdraw-server-result",
                                  Localization.T("Выключение функций сервера"),
                                  msg) With {
            .Severity = sev,
            .Width = DialogWidth.Medium,
            .Answers = New DialogAnswer() {
                New DialogAnswer("ok", Localization.T("ОК"), AnswerRole.Affirmative) With {.IsDefault = True}}}
    End Function

End Class
