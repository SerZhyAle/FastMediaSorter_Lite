Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>Page "overview" of share-main: structure/sm-shell.md 4.
''' Groups: state, attention, first-steps, checks, counters; header command overview-recheck; AsOf.</summary>
Friend NotInheritable Class OverviewPage

    Private Shared ReadOnly WorstOrder As String() = {
        "server-features", "worker", "listener", "firewall", "internet", "account",
        "local-exchange-server", "schedule-paused", "operation-last-run", "filedo", "autostart"}

    Private Sub New()
    End Sub

    Friend Shared Function Node(ctx As ManagerPageContext) As PageNode
        Return New PageNode("overview", Localization.T("Обзор"), "feature.hosting-status") With {
            .IdentityInk = "settingsNavGeneral",
            .Purpose = Localization.T("Что работает на этом ПК, что требует внимания и с чего начать."),
            .HelpId = "share-overview",
            .Badge = Function() OverviewBadge(SnapshotOf(ctx).Current),
            .BadgeTone = Function() If(SnapshotOf(ctx).Current.HasProblem, Tone.Danger, Tone.Warning),
            .Content = Function() Build(ctx)}
    End Function

    Private Shared Function OverviewBadge(snap As ManagerSnapshot) As String
        Return If(snap.FailedCount > 0, snap.FailedCount.ToString(CultureInfo.CurrentCulture), "")
    End Function

    Friend Shared Function Build(ctx As ManagerPageContext) As SettingsPage
        Dim state As New SettingGroup("state", Localization.T("Состояние")) With {
            .Collapsible = False,
            .DynamicRows = Function() StateRows(ctx)}

        Dim attention As New SettingGroup("attention", Localization.T("Требует внимания")) With {
            .Collapsible = False,
            .HideWhenEmpty = True,
            .DynamicRows = Function() AttentionRows(ctx)}

        Dim firstSteps As SettingGroup = FirstStepsGroup.Build(ctx)

        Dim checks As New SettingGroup("checks", Localization.T("Проверки")) With {
            .Collapsible = True,
            .InitiallyOpen = False,
            .Summary = Function() ChecksSummary(SnapshotOf(ctx).Current),
            .DynamicRows = Function() CheckRows(ctx),
            .Commands = New KitCommand() {CopyCommand(ctx)}}

        Dim counters As New SettingGroup("counters", Localization.T("Подключения")) With {
            .Collapsible = True,
            .InitiallyOpen = False,
            .Part = "sharing",
            .VisibleWhen = Function() SnapshotOf(ctx).Current.Steps.ServerFeaturesOn,
            .Description = Localization.T("Счётчики хранятся только на этом ПК и никуда не отправляются."),
            .Summary = Function() CountersSummary(SnapshotOf(ctx).Current.Counters),
            .Rows = CounterRows(ctx),
            .Commands = New KitCommand() {ResetCommand(ctx)}}

        Return New SettingsPage With {
            .Groups = New SettingGroup() {state, attention, firstSteps, checks, counters},
            .GroupOrder = Function() GroupOrder(ctx),
            .Commands = New KitCommand() {RecheckCommand(ctx)},
            .AsOf = Function() SnapshotOf(ctx).Current.TakenAtOrNothing,
            .Refresh = Function(ct) SnapshotOf(ctx).RefreshLocalAsync(ct),
            .Subscribe = Function(changed) SnapshotOf(ctx).Subscribe(changed)}
    End Function

    ''' <summary>structure/sm-shell.md 4.2: three group orders.</summary>
    Friend Shared Function GroupOrder(ctx As ManagerPageContext) As String()
        Dim model As FirstStepsState = FirstStepsModel.StateFor(
            Function(p) ctx IsNot Nothing AndAlso ctx.Parts IsNot Nothing AndAlso ctx.Parts.Has(p),
            SnapshotOf(ctx).Current.Steps)
        If model.Dismissed OrElse model.Complete Then
            Return New String() {"state", "attention", "checks", "counters", "first-steps"}
        End If
        If model.NoStepDone Then
            Return New String() {"first-steps", "state", "attention", "checks", "counters"}
        End If
        Return New String() {"state", "attention", "first-steps", "checks", "counters"}
    End Function

    Private Shared Function RecheckCommand(ctx As ManagerPageContext) As KitCommand
        Return New KitCommand("overview-recheck", Localization.T("Проверить снова"),
                              Async Function(c)
                                  Dim ok As Boolean = Await SnapshotOf(ctx).RefreshAllAsync(c.Session.Cancel)
                                  If ok Then
                                      c.Session.Notify(Localization.T("Проверка закончена."), Tone.Neutral)
                                  Else
                                      c.Session.Notify(Localization.T("Не удалось выполнить проверку."), Tone.Warning)
                                  End If
                              End Function) With {
            .Glyph = "action.test-connection",
            .Rank = CommandRank.Primary,
            .Place = CommandPlace.Bar,
            .HelpAnchor = "overview-checks"}
    End Function

    Private Shared Function CopyCommand(ctx As ManagerPageContext) As KitCommand
        Return New KitCommand("overview-copy", Localization.T("Копировать для поддержки"),
                              Function(c)
                                  Dim ok As Boolean = SupportEnvelope.CopyToClipboard(SnapshotOf(ctx).Current.Lines)
                                  If ok Then
                                      c.Session.Notify(Localization.T("Результат скопирован в буфер обмена. Вставьте его в письмо в поддержку."), Tone.Neutral)
                                  Else
                                      c.Session.Notify(Localization.T("Не удалось скопировать результат."), Tone.Warning)
                                  End If
                                  Return Task.CompletedTask
                              End Function) With {
            .Glyph = "action.copy",
            .Place = CommandPlace.More,
            .HelpAnchor = "overview-checks"}
    End Function

    ' ---- state: one row per installed part plus program (4.3) --------------------------------------------------

    Private Shared Function StateRows(ctx As ManagerPageContext) As SettingBase()
        Dim snap As ManagerSnapshot = SnapshotOf(ctx).Current
        Dim rows As New List(Of SettingBase)
        AddPartRow(rows, ctx, snap, "state.sharing", Localization.T("Папки для телефона"), "sharing",
                   targetPage:="folders")
        AddPartRow(rows, ctx, snap, "state.scheduling", Localization.T("Операции по расписанию"), "scheduling",
                   targetWindow:="scheduled-manager")
        AddPartRow(rows, ctx, snap, "state.exchange-account", Localization.T("Учётная запись обмена"),
                   "exchange-account", targetPage:="exchange-account")
        AddPartRow(rows, ctx, snap, "state.exchange-server", Localization.T("Сервер обмена"), "exchange-server",
                   targetWindow:="exchange-server")
        If snap.OnAir Then
            AddPartRow(rows, ctx, snap, "state.live", Localization.T("Живая трансляция"), "live", targetPage:="live")
        End If
        rows.Add(ProgramRow(ctx, snap))
        Return rows.ToArray()
    End Function

    Private Shared Sub AddPartRow(rows As List(Of SettingBase), ctx As ManagerPageContext, snap As ManagerSnapshot,
                                  rowId As String, caption As String, partId As String,
                                  Optional targetPage As String = Nothing, Optional targetWindow As String = Nothing)
        Dim part As SnapshotPart = Nothing
        If Not snap.Parts.TryGetValue(partId, part) Then Return
        Dim resolvedPage As String = If(Not String.IsNullOrEmpty(targetPage) AndAlso ManagerUiCatalog.HasShareMainPage(ctx, targetPage), targetPage, Nothing)
        Dim resolvedWindow As String = If(Not String.IsNullOrEmpty(targetWindow) AndAlso ManagerUiCatalog.HasWindow(targetWindow), targetWindow, Nothing)
        ' A target the new windows do not declare yet is still a link: it opens the old window (ticket FMSWIN-0466).
        Dim follow As Action(Of IPageSession) = Nothing
        If resolvedPage Is Nothing AndAlso resolvedWindow Is Nothing Then
            If Not String.IsNullOrEmpty(targetPage) Then
                follow = Sub(s) Call (New KitShellSession(s)).Navigate(targetPage, Nothing)
            ElseIf Not String.IsNullOrEmpty(targetWindow) Then
                follow = Sub(s) Call (New KitShellSession(s)).OpenWindow(targetWindow, Nothing)
            End If
        End If
        rows.Add(New StateSetting(rowId, caption) With {
            .HelpAnchor = "overview-state",
            .State = Function() Availability.Ready,
            .Text = Function() PartOf(ctx, partId).Words,
            .Tone = Function() ToTone(PartOf(ctx, partId).Mark),
            .Busy = Function() SnapshotOf(ctx).IsChecking(partId) OrElse PartOf(ctx, partId).Busy,
            .TargetPage = resolvedPage,
            .TargetWindow = resolvedWindow,
            .FollowAction = follow,
            .Command = RepairCommand(rowId, part)})
    End Sub

    Private Shared Function ProgramRow(ctx As ManagerPageContext, snap As ManagerSnapshot) As SettingBase
        Dim hasSharing As Boolean = ctx IsNot Nothing AndAlso ctx.Parts IsNot Nothing AndAlso ctx.Parts.Has("sharing")
        Dim description As String = If(hasSharing,
            Localization.T("Закрытие окон ничего не останавливает: общий доступ и трансляции работают в фоне, пока работает менеджер в трее или служба Windows. Операции по расписанию выполняются только пока запущен менеджер.") & " " & Localization.T("Если включить службу расписания, операции выполняются и без запущенной программы."),
            Localization.T("Закрытие окон ничего не останавливает. Операции по расписанию выполняются только пока запущен менеджер.") & " " & Localization.T("Если включить службу расписания, операции выполняются и без запущенной программы."))
        Return New StateSetting("state.program", Localization.T("Программа")) With {
            .HelpAnchor = "overview-state",
            .Description = description,
            .State = Function() Availability.Ready,
            .Text = Function() PartOf(ctx, "program").Words,
            .Tone = Function() ToTone(PartOf(ctx, "program").Mark),
            .Command = RepairCommand("state.program", PartOf(ctx, "program"))}
    End Function

    ' ---- attention: failing lines only, worst first (4.4) ------------------------------------------------------

    Private Shared Function AttentionRows(ctx As ManagerPageContext) As SettingBase()
        Return SnapshotOf(ctx).Current.Lines.
            Where(Function(l) l IsNot Nothing AndAlso l.Verdict = DiagnosticVerdict.Fails).
            OrderBy(Function(l)
                        Dim idx As Integer = Array.IndexOf(WorstOrder, DiagnosticsModel.CheckToken(l.Check))
                        Return If(idx >= 0, idx, Integer.MaxValue)
                    End Function).
            ThenBy(Function(l) l.OperationIndex).
            Select(Function(l) CheckRow(ctx, l, "attention", "overview-attention", Tone.Danger, showInternetHint:=False)).
            ToArray()
    End Function

    ' ---- checks: every line, model order (4.5) -----------------------------------------------------------------

    Private Shared Function CheckRows(ctx As ManagerPageContext) As SettingBase()
        Return SnapshotOf(ctx).Current.Lines.
            Where(Function(l) l IsNot Nothing).
            Select(Function(l) CheckRow(ctx, l, "check", "overview-checks", VerdictTone(l.Verdict), showInternetHint:=True)).
            ToArray()
    End Function

    Private Shared Function CheckRow(ctx As ManagerPageContext, line As DiagnosticLine, prefix As String,
                                     anchor As String, tone As Tone, showInternetHint As Boolean) As SettingBase
        Dim token As String = DiagnosticsModel.CheckToken(line.Check)
        Dim rowId As String = prefix & "." & token & If(line.OperationIndex > 0, "." & line.OperationIndex.ToString(CultureInfo.InvariantCulture), "")
        Dim words As String = line.Reason
        If showInternetHint AndAlso token = "internet" AndAlso Not SnapshotOf(ctx).Current.FullRunAt.HasValue Then
            words = Localization.T("Ещё не проверялось: проверка из интернета запускается кнопкой «Проверить снова».")
        End If
        Dim action As ShellAction = ShellActions.From(line.Action)
        Return New StateSetting(rowId, line.Title) With {
            .HelpAnchor = anchor,
            .Part = PartOfCheck(token),
            .State = Function() Availability.Ready,
            .Text = Function() words,
            .Tone = Function() tone,
            .Busy = Function() SnapshotOf(ctx).IsChecking(token),
            .Command = If(action = ShellAction.None, Nothing,
                New KitCommand(rowId.Replace("."c, "-"c) & "-act", line.ActionText,
                               Function(c) ShellActions.Run(action, New KitShellSession(c.Session))) With {
                    .Glyph = ActionGlyph(action),
                    .Elevated = ShellActions.IsElevated(action),
                    .CanRun = Function(c) ShellActions.CanRun(action),
                    .DisabledReason = Function(c) ShellActions.DisabledReason(action)})}
    End Function

    Private Shared Function VerdictTone(verdict As DiagnosticVerdict) As Tone
        Select Case verdict
            Case DiagnosticVerdict.Works : Return Tone.Ok
            Case DiagnosticVerdict.Fails : Return Tone.Danger
            Case Else : Return Tone.Neutral
        End Select
    End Function

    Private Shared Function PartOfCheck(token As String) As String
        Select Case token
            Case "server-features", "worker", "listener", "firewall", "internet" : Return "sharing"
            Case "schedule-paused", "operation-last-run", "filedo" : Return "scheduling"
            Case "account" : Return "exchange-account"
            Case "local-exchange-server" : Return "exchange-server"
            Case Else : Return Nothing
        End Select
    End Function

    Friend Shared Function ChecksSummary(snap As ManagerSnapshot) As String
        Dim ok As Integer = Enumerable.Count(snap.Lines, Function(l) l IsNot Nothing AndAlso l.Verdict = DiagnosticVerdict.Works)
        Dim failed As Integer = Enumerable.Count(snap.Lines, Function(l) l IsNot Nothing AndAlso l.Verdict = DiagnosticVerdict.Fails)
        Dim unknown As Integer = Enumerable.Count(snap.Lines, Function(l) l IsNot Nothing AndAlso l.Verdict = DiagnosticVerdict.NotChecked)
        If failed = 0 AndAlso unknown = 0 Then Return Localization.TF("{0} в порядке", ok)
        If unknown = 0 Then
            Return If(IsSingularCount(failed),
                      Localization.TF("{0} в порядке · {1} требует внимания", ok, failed),
                      Localization.TF("{0} в порядке · {1} требуют внимания", ok, failed))
        End If
        If failed = 0 Then Return Localization.TF("{0} в порядке · не проверено: {1}", ok, unknown)
        Return If(IsSingularCount(failed),
                  Localization.TF("{0} в порядке · {1} требует внимания · не проверено: {2}", ok, failed, unknown),
                  Localization.TF("{0} в порядке · {1} требуют внимания · не проверено: {2}", ok, failed, unknown))
    End Function

    Private Shared Function IsSingularCount(count As Integer) As Boolean
        Dim absCount As Integer = Math.Abs(count)
        Dim code As String = Localization.CurrentCode
        If String.Equals(code, "ru", StringComparison.Ordinal) OrElse String.Equals(code, "uk", StringComparison.Ordinal) Then
            Return (absCount Mod 10 = 1) AndAlso (absCount Mod 100 <> 11)
        End If
        Return absCount = 1
    End Function

    ' ---- counters: five read-only rows (4.6) -------------------------------------------------------------------

    Private Shared Function CounterRows(ctx As ManagerPageContext) As SettingBase()
        Dim c As Func(Of SharingCounters) = Function() SnapshotOf(ctx).Current.Counters
        Return New SettingBase() {
            CounterRow("counters.state", Localization.T("Раздача"), Function() c().StateWords,
                       Function() If(c().Running, Tone.Ok, Tone.Neutral)),
            CounterRow("counters.last-connection", Localization.T("Последнее подключение"), Function() c().LastConnectionWords),
            CounterRow("counters.connections", Localization.T("Подключений"), Function() c().ConnectionsWords),
            CounterRow("counters.files", Localization.T("Файлов отдано"), Function() c().FilesWords),
            CounterRow("counters.first-use", Localization.T("Используется с"), Function() c().FirstUseWords)}
    End Function

    Private Shared Function CounterRow(rowId As String, caption As String, words As Func(Of String),
                                       Optional toneFn As Func(Of Tone) = Nothing) As SettingBase
        Dim resolvedTone As Func(Of Tone) = If(toneFn IsNot Nothing, toneFn, Function() Tone.Neutral)
        Return New StateSetting(rowId, caption) With {
            .HelpAnchor = "overview-counters",
            .State = Function() Availability.Ready,
            .Text = words,
            .Tone = resolvedTone}
    End Function

    Friend Shared Function CountersSummary(c As SharingCounters) As String
        If c Is Nothing OrElse Not c.HasStats Then Return Localization.T("нет данных")
        Return Localization.TF("Подключений: {0} · файлов отдано: {1}", c.TotalConnections, c.FilesServedTotal)
    End Function

    Private Shared Function ResetCommand(ctx As ManagerPageContext) As KitCommand
        Return New KitCommand("counters-reset", Localization.T("Сбросить счётчики"),
                              Async Function(c)
                                  Dim refusal As String = Await ShellActions.ResetCountersAsync()
                                  If refusal Is Nothing Then
                                      Await SnapshotOf(ctx).RefreshLocalAsync(c.Session.Cancel)
                                  Else
                                      c.Session.Notify(refusal, Tone.Danger)
                                  End If
                              End Function) With {
            .Glyph = "action.delete",
            .Rank = CommandRank.Destructive,
            .Place = CommandPlace.More,
            .HelpAnchor = "overview-counters",
            .Confirm = Function(c) ShellDialogs.CountersReset(),
            .CanRun = Function(c) SnapshotOf(ctx).Current.WorkerAnsweredOnce}
    End Function

    Private Shared Function SnapshotOf(ctx As ManagerPageContext) As ManagerSnapshotService
        Return If(ctx IsNot Nothing AndAlso ctx.Snapshot IsNot Nothing, ctx.Snapshot, ManagerSnapshotService.Instance)
    End Function

    Private Shared Function PartOf(ctx As ManagerPageContext, partId As String) As SnapshotPart
        Dim part As SnapshotPart = Nothing
        Return If(SnapshotOf(ctx).Current.Parts.TryGetValue(partId, part), part, SnapshotPart.Empty)
    End Function

    Private Shared Function RepairCommand(rowId As String, part As SnapshotPart) As KitCommand
        If part Is Nothing OrElse part.Action = ShellAction.None Then Return Nothing
        Dim action As ShellAction = part.Action
        Return New KitCommand(rowId.Replace("."c, "-"c) & "-act", part.ActionText,
                              Function(c) ShellActions.Run(action, New KitShellSession(c.Session))) With {
            .Glyph = ActionGlyph(action),
            .Elevated = ShellActions.IsElevated(action),
            .Rank = If(action = ShellAction.StopLive, CommandRank.Destructive, CommandRank.Normal),
            .CanRun = Function(c) ShellActions.CanRun(action),
            .DisabledReason = Function(c) ShellActions.DisabledReason(action)}
    End Function

    Private Shared Function ActionGlyph(action As ShellAction) As String
        Select Case action
            Case ShellAction.ScheduledJournal : Return "source.recent"
            Case Else : Return ""
        End Select
    End Function

    Friend Shared Function ToTone(mark As OverviewMark) As Tone
        Select Case mark
            Case OverviewMark.Working : Return Tone.Ok
            Case OverviewMark.Attention : Return Tone.Warning
            Case OverviewMark.Problem : Return Tone.Danger
            Case Else : Return Tone.Neutral
        End Select
    End Function

End Class
