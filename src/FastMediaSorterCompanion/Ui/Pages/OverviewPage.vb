Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Threading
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
        Dim myDevices As SettingGroup = MyDevicesGroup(ctx)

        Dim state As New SettingGroup("state", Localization.T("Состояние")) With {
            .Collapsible = False,
            .ShowRowCount = False,
            .DynamicRows = Function() StateRows(ctx)}

        Dim attention As New SettingGroup("attention", Localization.T("Требует внимания")) With {
            .Collapsible = False,
            .HideWhenEmpty = True,
            .DynamicRows = Function() AttentionRows(ctx)}

        Dim firstSteps As SettingGroup = FirstStepsGroup.Build(ctx)

        Dim checks As New SettingGroup("checks", Localization.T("Проверки")) With {
            .Collapsible = True,
            .InitiallyOpen = False,
            .ShowRowCount = False,
            .Summary = Function() ChecksSummary(SnapshotOf(ctx).Current),
            .DynamicRows = Function() CheckRows(ctx),
            .Commands = New KitCommand() {CopyCommand(ctx)}}

        Dim counters As New SettingGroup("counters", Localization.T("Подключения")) With {
            .Collapsible = True,
            .InitiallyOpen = False,
            .ShowRowCount = False,
            .Part = "sharing",
            .VisibleWhen = Function() SnapshotOf(ctx).Current.Steps.ServerFeaturesOn,
            .Description = Localization.T("Счётчики хранятся только на этом ПК и никуда не отправляются."),
            .Summary = Function() CountersSummary(SnapshotOf(ctx).Current.Counters),
            .Rows = CounterRows(ctx),
            .Commands = New KitCommand() {ResetCommand(ctx)}}

        Return New SettingsPage With {
            .Groups = New SettingGroup() {myDevices, state, attention, firstSteps, checks, counters},
            .GroupOrder = Function() GroupOrder(ctx),
            .Commands = New KitCommand() {RecheckCommand(ctx)},
            .AsOf = Function() SnapshotOf(ctx).Current.TakenAtOrNothing,
            .Refresh = Function(ct) SnapshotOf(ctx).RefreshLocalAsync(ct),
            .Subscribe = Function(changed) SubscribeOverview(ctx, changed)}
    End Function

    ''' <summary>FMSWIN-1488: linked computers and "+ Add device" on the Overview in every state
    ''' (clean, signed in by password, linked).</summary>
    Private Shared Function MyDevicesGroup(ctx As ManagerPageContext) As SettingGroup
        Dim addCmd As New KitCommand(ExternalControlElementIds.MyDevicesAdd,
                                     ExternalControlWords.Text(ExternalControlKeys.MyDevicesAdd),
                                     Function(c) If(ctx Is Nothing, Task.CompletedTask, ctx.OpenLinkScreenAsync(c.Session))) With {
            .Glyph = "action.add",
            .Rank = CommandRank.Primary,
            .HelpAnchor = "overview-state",
            .Visible = Function() ctx Is Nothing OrElse Not If(ctx.MyDevicesSnapshot(), ManagerMyDevicesSnapshot.Empty).IsFallenOut}
        Dim openCmd As New KitCommand("overview-my-devices-open",
                                      ExternalControlWords.Text(ExternalControlKeys.MyDevices),
                                      Function(c)
                                          If c IsNot Nothing AndAlso c.Session IsNot Nothing AndAlso ctx IsNot Nothing AndAlso ctx.OpenMyDevicesAction Is Nothing Then
                                              c.Session.Navigate(ExternalControlElementIds.MyDevices, Nothing)
                                          ElseIf ctx IsNot Nothing Then
                                              ctx.OpenMyDevices()
                                          End If
                                          Return Task.CompletedTask
                                      End Function) With {
            .Glyph = "nav.forward",
            .HelpAnchor = "overview-state"}
        Return New SettingGroup(ExternalControlElementIds.MyDevices,
                                ExternalControlWords.Text(ExternalControlKeys.MyDevices)) With {
            .Collapsible = False,
            .Flow = GroupFlow.OneColumn,
            .ShowRowCount = False,
            .Part = "exchange-account",
            .VisibleWhen = Function() ctx IsNot Nothing AndAlso ctx.ExchangeGateOpen,
            .Commands = New KitCommand() {addCmd, openCmd},
            .DynamicRows = Function() MyDevicesOverviewRows(ctx)}
    End Function

    Private Shared Function MyDevicesOverviewRows(ctx As ManagerPageContext) As SettingBase()
        If ctx Is Nothing OrElse Not ctx.ExchangeGateOpen OrElse
           (ctx.Parts IsNot Nothing AndAlso Not ctx.Parts.Has("exchange-account")) Then
            Return Array.Empty(Of SettingBase)()
        End If
        Dim snap As ManagerMyDevicesSnapshot = If(ctx.MyDevicesSnapshot(), ManagerMyDevicesSnapshot.Empty)
        Dim computers As IReadOnlyList(Of LinkedComputer(Of ManagerMyDeviceItem)) = MyDevicesSection.OtherComputers(ctx)
        Dim rows As New List(Of SettingBase)()
        If snap.ShowRelinkNote Then
            rows.Add(New InfoSetting(ExternalControlElementIds.MyDevicesRelinkNote, String.Empty) With {
                .HelpAnchor = "overview-state",
                .Value = Function() ExternalControlWords.Text(ExternalControlKeys.MyDevicesRelinkNote),
                .Tone = Function() Tone.Warning,
                .Command = New KitCommand(ExternalControlElementIds.MyDevicesRelink,
                                          ExternalControlWords.Text(ExternalControlKeys.MyDevicesRelink),
                                          Function(c) ctx.OpenLinkScreenAsync(c.Session)) With {
                    .Rank = CommandRank.Primary,
                    .Glyph = "action.add"}})
        End If
        Dim offerRow As SettingBase = MyDevicesSection.BuildPreLinkDrivesOfferRow(ctx, "overview.my-devices.pre-link-drives-offer")
        If offerRow IsNot Nothing Then
            offerRow.HelpAnchor = "overview-state"
            rows.Add(offerRow)
        End If
        If computers.Count > 0 Then
            Dim onlineWord As String = ExternalControlWords.Text(ExternalControlKeys.Online)
            For i As Integer = 0 To computers.Count - 1
                Dim comp As LinkedComputer(Of ManagerMyDeviceItem) = computers(i)
                Dim member As ManagerMyDeviceItem = comp.StorageMember
                Dim rowId As String = "overview.my-device." & (i + 1).ToString(CultureInfo.InvariantCulture)
                Dim openCmd As KitCommand = Nothing
                If comp.OffersStorage AndAlso member IsNot Nothing Then
                    openCmd = New KitCommand("overview-my-device-open-" & (i + 1).ToString(CultureInfo.InvariantCulture),
                                             ExternalControlWords.Text(ExternalControlKeys.MyDevicesOpenFiles),
                                             Function(c) ctx.OpenPeerFilesAsync(member, c.Session)) With {
                        .Glyph = "content.folder"}
                End If
                Dim isOnline As Boolean = (member IsNot Nothing AndAlso member.IsOnline) OrElse
                                          String.Equals(comp.Presence, onlineWord, StringComparison.Ordinal)
                Dim summaryText As String = comp.RowSummaryText()
                rows.Add(New StateSetting(rowId, comp.Name) With {
                    .HelpAnchor = "overview-state",
                    .State = Function() Availability.Ready,
                    .Text = Function() summaryText,
                    .Tone = Function() If(isOnline, Tone.Ok, Tone.Neutral),
                    .TargetPage = If(ManagerUiCatalog.HasShareMainPage(ctx, ExternalControlElementIds.MyDevices), ExternalControlElementIds.MyDevices, Nothing),
                    .Command = openCmd})
            Next
            Return rows.ToArray()
        End If
        If snap.ShowRelinkNote Then Return rows.ToArray()
        rows.Add(New InfoSetting("overview.my-devices.empty", String.Empty) With {
            .HelpAnchor = "overview-state",
            .Value = Function() ExternalControlWords.Text(ExternalControlKeys.MyDevicesEmpty),
            .Tone = Function() Tone.Neutral})
        Return rows.ToArray()
    End Function

    Private Shared Function SubscribeOverview(ctx As ManagerPageContext, changed As Action) As IDisposable
        If changed Is Nothing Then Return Nothing
        Dim snapSub As IDisposable = SnapshotOf(ctx).Subscribe(changed)
        If ctx Is Nothing Then Return snapSub
        Dim dispatcher As Dispatcher = Dispatcher.CurrentDispatcher
        Dim post As Action = Sub()
                                 Try
                                     dispatcher.BeginInvoke(changed)
                                 Catch
                                 End Try
                             End Sub
        Dim accountSub As IDisposable = ctx.SubscribeAccount(changed)
        Dim circleSub As IDisposable = ctx.SubscribeCircle(post)
        Dim offeredSub As IDisposable = ctx.SubscribeOfferedFolders(post)
        Return New CombinedOverviewSub(snapSub, accountSub, circleSub, offeredSub)
    End Function

    Private NotInheritable Class CombinedOverviewSub
        Implements IDisposable

        Private _a As IDisposable
        Private _b As IDisposable
        Private _c As IDisposable
        Private _d As IDisposable

        Friend Sub New(a As IDisposable, b As IDisposable, c As IDisposable, d As IDisposable)
            _a = a
            _b = b
            _c = c
            _d = d
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            Interlocked.Exchange(_d, Nothing)?.Dispose()
            Interlocked.Exchange(_c, Nothing)?.Dispose()
            Interlocked.Exchange(_b, Nothing)?.Dispose()
            Interlocked.Exchange(_a, Nothing)?.Dispose()
        End Sub
    End Class

    ''' <summary>structure/sm-shell.md 4.2 + FMSWIN-1488: My devices leads every Overview group order.</summary>
    Friend Shared Function GroupOrder(ctx As ManagerPageContext) As String()
        Dim model As FirstStepsState = FirstStepsModel.StateFor(
            Function(p) ctx IsNot Nothing AndAlso ctx.Parts IsNot Nothing AndAlso ctx.Parts.Has(p),
            SnapshotOf(ctx).Current.Steps)
        If model.Dismissed OrElse model.Complete Then
            Return New String() {"my-devices", "state", "attention", "checks", "counters", "first-steps"}
        End If
        If model.NoStepDone Then
            Return New String() {"my-devices", "first-steps", "state", "attention", "checks", "counters"}
        End If
        Return New String() {"my-devices", "state", "attention", "first-steps", "checks", "counters"}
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
        Dim hideDuplicateEnable As Boolean = String.Equals(partId, "sharing", StringComparison.Ordinal) AndAlso
                                             part.Action = ShellAction.EnableServerFeatures AndAlso
                                             FirstStepsShowsServerFeaturesButton(ctx, snap)
        rows.Add(New StateSetting(rowId, caption) With {
            .HelpAnchor = "overview-state",
            .State = Function() Availability.Ready,
            .Text = Function() PartOf(ctx, partId).Words,
            .Tone = Function() ToTone(PartOf(ctx, partId).Mark),
            .Busy = Function() SnapshotOf(ctx).IsChecking(partId) OrElse PartOf(ctx, partId).Busy,
            .TargetPage = resolvedPage,
            .TargetWindow = resolvedWindow,
            .FollowAction = follow,
            .Command = If(hideDuplicateEnable, Nothing, RepairCommand(rowId, part))})
    End Sub

    Private Shared Function FirstStepsShowsServerFeaturesButton(ctx As ManagerPageContext, snap As ManagerSnapshot) As Boolean
        If snap Is Nothing OrElse snap.Steps Is Nothing Then Return False
        If snap.Steps.ServerFeaturesOn OrElse snap.Steps.AutostartPackaged Then Return False
        Dim hasPart As Func(Of String, Boolean) = Function(p) ctx IsNot Nothing AndAlso ctx.Parts IsNot Nothing AndAlso ctx.Parts.Has(p)
        If Not hasPart("sharing") Then Return False
        Dim fs As FirstStepsState = FirstStepsModel.StateFor(hasPart, snap.Steps)
        Return Not fs.Dismissed AndAlso Not fs.Complete
    End Function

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
        Dim resolved As SnapshotPart = If(SnapshotOf(ctx).Current.Parts.TryGetValue(partId, part), part, SnapshotPart.Empty)
        If String.Equals(partId, "exchange-account", StringComparison.Ordinal) Then
            Return ReconcileAccountPart(ctx, resolved)
        End If
        Return resolved
    End Function

    ''' <summary>FMSWIN-1539: prevents the Overview account row from staying on "connecting.." after the agent is
    ''' online or the device list has already arrived from the server. Never overrides real error states.</summary>
    Friend Shared Function ReconcileAccountPart(ctx As ManagerPageContext, part As SnapshotPart) As SnapshotPart
        If ctx Is Nothing OrElse part Is Nothing Then Return If(part, SnapshotPart.Empty)
        If part.Mark <> OverviewMark.Attention Then Return part
        Dim liveStatus As ExchangeDeviceStatus = ctx.AccountStatus()
        If liveStatus IsNot Nothing AndAlso liveStatus.Configured AndAlso liveStatus.State = ExchangeAgentState.Online Then
            Return New SnapshotPart With {
                .Id = "exchange-account",
                .Words = Localization.T("подключено"),
                .Mark = OverviewMark.Working,
                .Action = ShellAction.None,
                .ActionText = "",
                .Busy = False}
        End If
        Dim isHardError As Boolean = liveStatus IsNot Nothing AndAlso (
            liveStatus.State = ExchangeAgentState.SignInAgain OrElse
            liveStatus.State = ExchangeAgentState.PinMismatch OrElse
            liveStatus.State = ExchangeAgentState.UpdateNeeded OrElse
            liveStatus.State = ExchangeAgentState.Defect)
        If Not isHardError Then
            Dim devSnap As ManagerMyDevicesSnapshot = ctx.MyDevicesSnapshot()
            If devSnap IsNot Nothing AndAlso devSnap.Configured AndAlso (devSnap.LinkedMembers.Count > 0 OrElse devSnap.UnlinkedPeers.Count > 0) Then
                Return New SnapshotPart With {
                    .Id = "exchange-account",
                    .Words = Localization.T("подключено"),
                    .Mark = OverviewMark.Working,
                    .Action = ShellAction.None,
                    .ActionText = "",
                    .Busy = False}
            End If
        End If
        Return part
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
