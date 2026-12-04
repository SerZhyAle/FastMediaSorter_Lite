Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>Page `exchange-devices` «Устройства и ресурсы» (structure/sm-server.md 5). FMSWIN-0393 stage 15-E.</summary>
Friend NotInheritable Class ExchangeDevicesPage
    Private Sub New()
    End Sub

    Friend Const PageId As String = "exchange-devices"

    Friend Shared Function Node(ctx As ManagerPageContext) As PageNode
        Return New PageNode(PageId, Localization.T("Устройства и ресурсы"), "content.devices") With {
            .IdentityInk = "settingsNavResources",
            .Part = "exchange-server",
            .Purpose = Localization.T("Устройства учётных записей, опубликованные ресурсы, трансляции и буферы обмена на этом сервере."),
            .HelpId = "exchange-account-admin",
            .Content = Function() Content(ctx.Server)}
    End Function

    Private Shared Function Content(s As ServerAdminContext) As PageContent
        Dim one = Function(c As CommandContext) As ExchangeDeviceListRow
                      If c Is Nothing OrElse c.SelectedRows Is Nothing OrElse c.SelectedRows.Count = 0 Then Return Nothing
                      Return TryCast(c.SelectedRows(0), ExchangeDeviceListRow)
                  End Function

        Dim kindFacet As New ListFacet(Of ExchangeDeviceListRow)(
            "kind",
            Localization.T("Тип"),
            Function() New ChoiceItem() {
                New ChoiceItem("", Localization.T("Все типы")),
                New ChoiceItem("device", ExchangeServerRows.DeviceKindCaption(DeviceListKind.Device)),
                New ChoiceItem("resource", ExchangeServerRows.DeviceKindCaption(DeviceListKind.Resource)),
                New ChoiceItem("broadcast", ExchangeServerRows.DeviceKindCaption(DeviceListKind.Broadcast)),
                New ChoiceItem("clipboard", ExchangeServerRows.DeviceKindCaption(DeviceListKind.Clipboard))},
            Function(r, choice) String.Equals(r.Kind.ToString(), choice, StringComparison.OrdinalIgnoreCase))

        Dim list As New ListSpec(Of ExchangeDeviceListRow)("exchange.devices.list",
                                                           Function(r) r.Key,
                                                           Function(ct) s.LoadDevicesRowsAsync(ct)) With {
            .MultiSelect = False,
            .Filter = True,
            .Sizing = ColumnSizing.Computed,
            .DetailsPlace = DetailsPlace.None,
            .GroupKey = Function(r) r.Account,
            .GroupCaption = Function(k) Localization.LtrValue(k),
            .Facets = New ListFacet(Of ExchangeDeviceListRow)() {kindFacet},
            .Empty = Function() New EmptyState(
                If(String.IsNullOrEmpty(s.DevicesAccountFilter),
                   Localization.T("Устройств и ресурсов пока нет."),
                   Localization.T("У этой учётной записи нет устройств и ресурсов."))),
            .Columns = New ListColumn(Of ExchangeDeviceListRow)() {
                New ListColumn(Of ExchangeDeviceListRow)("kind", Localization.T("Тип"),
                    Function(r) ExchangeServerRows.DeviceKindCaption(r.Kind)) With {
                    .MinWidth = 96, .MaxWidth = 140, .SortKey = Function(r) CInt(r.Kind)},
                New ListColumn(Of ExchangeDeviceListRow)("name", Localization.T("Название"), Function(r) r.Name) With {
                    .MinWidth = 130, .Weight = 2, .Required = True, .Trim = ColumnTrim.End},
                New ListColumn(Of ExchangeDeviceListRow)("detail", Localization.T("Подробности"), Function(r) r.DetailText) With {
                    .MinWidth = 140, .Weight = 2, .Priority = 2, .Trim = ColumnTrim.End},
                New ListColumn(Of ExchangeDeviceListRow)("state", Localization.T("Состояние"), Function(r) r.StateText) With {
                    .MinWidth = 90, .MaxWidth = 140, .Priority = 3},
                New ListColumn(Of ExchangeDeviceListRow)("lastseen", Localization.T("Последний раз в сети"), Function(r) r.LastSeenText) With {
                    .MinWidth = 110, .MaxWidth = 170, .Priority = 4,
                    .SortKey = Function(r) If(r.LastSeen.HasValue, r.LastSeen.Value.Ticks, 0L)}},
            .Commands = New KitCommand() {
                RevokeCommand(s, one),
                UnpublishCommand(s, one),
                StopBroadcastCommand(s, one),
                ClearClipboardCommand(s, one),
                JoinLocalCommand(s),
                RefreshCommand()}}

        Return New ListPage With {
            .List = list,
            .Above = New SettingGroup() {FilterGroup(s), ResultGroup(s)},
            .RefreshEvery = TimeSpan.FromSeconds(10),
            .Subscribe = Function(onChange) s.Subscribe(onChange)}
    End Function

    Private Shared Function FilterGroup(s As ServerAdminContext) As SettingGroup
        Return New SettingGroup("filter", "") With {
            .Collapsible = False,
            .InitiallyOpen = True,
            .VisibleWhen = Function() Not String.IsNullOrEmpty(s.DevicesAccountFilter),
            .Rows = New SettingBase() {
                New InfoSetting("exchange.devices.filter", "") With {
                    .Value = Function() Localization.TF("Учётная запись: {0}", Localization.LtrValue(s.DevicesAccountFilter))},
                New ActionSetting("exchange.devices.allaccounts", Localization.T("Показать все учётные записи")) With {
                    .Commands = New KitCommand() {
                        New KitCommand("exchange.devices.allaccounts.run", Localization.T("Показать все учётные записи"),
                                       Async Function(c As CommandContext)
                                           s.DevicesAccountFilter = ""
                                           Await c.Session.RefreshAsync()
                                       End Function)}}}}
    End Function

    Private Shared Function ResultGroup(s As ServerAdminContext) As SettingGroup
        Return New SettingGroup("devices.result", "") With {
            .Collapsible = False,
            .InitiallyOpen = True,
            .VisibleWhen = Function() s.LastResult(PageId).Text <> "",
            .Rows = New SettingBase() {
                New InfoSetting("exchange.devices.result", "") With {
                    .Value = Function() s.LastResult(PageId).Text,
                    .Tone = Function() If(s.LastResult(PageId).Ok, Tone.Ok, Tone.Danger)}}}
    End Function

    ' ---- Commands ------------------------------------------------------------------------------

    Private Shared Function RevokeCommand(s As ServerAdminContext, one As Func(Of CommandContext, ExchangeDeviceListRow)) As KitCommand
        Return New KitCommand("exchange.devices.revoke", Localization.T("Отозвать устройство.."),
                              Async Function(c As CommandContext) As Task
                                  Dim row As ExchangeDeviceListRow = one(c)
                                  If row Is Nothing OrElse row.Kind <> DeviceListKind.Device Then Return
                                  Dim r As ServerActionResult = Await ExchangeAccountOps.RevokeDeviceAsync(row.Account, row.Id, c.Session.Cancel, row.Name)
                                  s.SetResult(PageId, r)
                                  Await c.Session.RefreshAsync()
                              End Function) With {
            .Rank = CommandRank.Destructive,
            .Shortcut = "Delete",
            .NeedsSelection = True,
            .SingleSelection = True,
            .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
            .Availability = Function() s.Row("exchange.devices.revoke"),
            .CanRun = Function(c)
                          Dim row As ExchangeDeviceListRow = one(c)
                          Return row IsNot Nothing AndAlso row.Kind = DeviceListKind.Device
                      End Function,
            .Confirm = Function(c)
                           Dim row As ExchangeDeviceListRow = one(c)
                           Dim shown As String = If(row IsNot Nothing, row.Name, "")
                           Return New QuestionDialog("exchange.devices.revoke.confirm",
                                                     Localization.T("Отозвать устройство.."),
                                                     ExchangeAdminText.RevokeDeviceQuestion(shown)) With {
                               .Severity = Tone.Warning,
                               .Answers = New DialogAnswer() {
                                   New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                                   New DialogAnswer("revoke", Localization.T("Отозвать"), AnswerRole.Destructive)}}
                       End Function}
    End Function

    Private Shared Function UnpublishCommand(s As ServerAdminContext, one As Func(Of CommandContext, ExchangeDeviceListRow)) As KitCommand
        Return New KitCommand("exchange.devices.unpublish", ExchangeAdminText.UnpublishResourceButton(),
                              Async Function(c As CommandContext) As Task
                                  Dim row As ExchangeDeviceListRow = one(c)
                                  If row Is Nothing OrElse row.Kind <> DeviceListKind.Resource Then Return
                                  Dim r As ServerActionResult = Await ExchangeAccountOps.UnpublishResourceAsync(row.Account, row.Id, c.Session.Cancel, row.Name)
                                  s.SetResult(PageId, r)
                                  Await c.Session.RefreshAsync()
                              End Function) With {
            .Rank = CommandRank.Destructive,
            .NeedsSelection = True,
            .SingleSelection = True,
            .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
            .Availability = Function() s.Row("exchange.devices.unpublish"),
            .CanRun = Function(c)
                          Dim row As ExchangeDeviceListRow = one(c)
                          Return row IsNot Nothing AndAlso row.Kind = DeviceListKind.Resource
                      End Function,
            .Confirm = Function(c)
                           Dim row As ExchangeDeviceListRow = one(c)
                           Dim shown As String = If(row IsNot Nothing, row.Name, "")
                           Return New QuestionDialog("exchange.devices.unpublish.confirm",
                                                     ExchangeAdminText.UnpublishResourceButton(),
                                                     ExchangeAdminText.UnpublishResourceConfirm(shown)) With {
                               .Severity = Tone.Warning,
                               .Answers = New DialogAnswer() {
                                   New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                                   New DialogAnswer("unpublish", ExchangeAdminText.UnpublishResourceButton(), AnswerRole.Destructive)}}
                       End Function}
    End Function

    Private Shared Function StopBroadcastCommand(s As ServerAdminContext, one As Func(Of CommandContext, ExchangeDeviceListRow)) As KitCommand
        Return New KitCommand("exchange.devices.stopbroadcast", ExchangeAdminText.StopBroadcastButton(),
                              Async Function(c As CommandContext) As Task
                                  Dim row As ExchangeDeviceListRow = one(c)
                                  If row Is Nothing OrElse row.Kind <> DeviceListKind.Broadcast Then Return
                                  Dim r As ServerActionResult = Await ExchangeAccountOps.StopBroadcastAsync(row.Account, row.Id, c.Session.Cancel)
                                  s.SetResult(PageId, r)
                                  Await c.Session.RefreshAsync()
                              End Function) With {
            .Rank = CommandRank.Destructive,
            .NeedsSelection = True,
            .SingleSelection = True,
            .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
            .Availability = Function() s.Row("exchange.devices.stopbroadcast"),
            .CanRun = Function(c)
                          Dim row As ExchangeDeviceListRow = one(c)
                          Return row IsNot Nothing AndAlso row.Kind = DeviceListKind.Broadcast
                      End Function,
            .Confirm = Function(c)
                           Dim row As ExchangeDeviceListRow = one(c)
                           Dim shown As String = If(row IsNot Nothing, row.Id, "")
                           Return New QuestionDialog("exchange.devices.stopbroadcast.confirm",
                                                     ExchangeAdminText.StopBroadcastButton(),
                                                     ExchangeAdminText.StopBroadcastConfirm(shown)) With {
                               .Severity = Tone.Warning,
                               .Answers = New DialogAnswer() {
                                   New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                                   New DialogAnswer("stop", ExchangeAdminText.StopBroadcastButton(), AnswerRole.Destructive)}}
                       End Function}
    End Function

    Private Shared Function ClearClipboardCommand(s As ServerAdminContext, one As Func(Of CommandContext, ExchangeDeviceListRow)) As KitCommand
        Return New KitCommand("exchange.devices.clearclip", ExchangeAdminText.ClearClipboardButton(),
                              Async Function(c As CommandContext) As Task
                                  Dim row As ExchangeDeviceListRow = one(c)
                                  If row Is Nothing OrElse row.Kind <> DeviceListKind.Clipboard Then Return
                                  Dim r As ServerActionResult = Await ExchangeAccountOps.ClearClipboardAsync(row.Account, c.Session.Cancel)
                                  s.SetResult(PageId, r)
                                  Await c.Session.RefreshAsync()
                              End Function) With {
            .Rank = CommandRank.Destructive,
            .NeedsSelection = True,
            .SingleSelection = True,
            .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
            .Availability = Function() s.Row("exchange.devices.clearclip"),
            .CanRun = Function(c)
                          Dim row As ExchangeDeviceListRow = one(c)
                          Return row IsNot Nothing AndAlso row.Kind = DeviceListKind.Clipboard
                      End Function,
            .Confirm = Function(c)
                           Dim row As ExchangeDeviceListRow = one(c)
                           Dim acc As String = If(row IsNot Nothing, row.Account, "")
                           Return New QuestionDialog("exchange.devices.clearclip.confirm",
                                                     ExchangeAdminText.ClearClipboardButton(),
                                                     ExchangeAdminText.ClearClipboardConfirm(acc)) With {
                               .Severity = Tone.Warning,
                               .Answers = New DialogAnswer() {
                                   New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                                   New DialogAnswer("clear", ExchangeAdminText.ClearClipboardButton(), AnswerRole.Destructive)}}
                       End Function}
    End Function

    Private Shared Function JoinLocalCommand(s As ServerAdminContext) As KitCommand
        Return New KitCommand("exchange.devices.joinlocal", ExchangeJoinText.JoinLocalButton(),
                              Async Function(c As CommandContext) As Task
                                  Try
                                      Dim ports As New ExchangeLocalJoinPorts()
                                      Dim login As String = If(Not String.IsNullOrEmpty(s.DevicesAccountFilter), s.DevicesAccountFilter, Nothing)
                                      If String.IsNullOrEmpty(login) Then
                                          Dim reply As ExchangeAdminReply = Await ports.ListAccountsAsync(c.Session.Cancel)
                                          If reply.Ok AndAlso reply.Route = ExchangeAdminRoute.Pipe Then
                                              Dim accounts As List(Of String) = ExchangeAdminParser.Accounts(reply.DataJson).Select(Function(a) a.Login).ToList()
                                              If accounts.Count > 1 Then
                                                  login = ServerSetupDialogs.Admin.PickLocalAccount(c.Session.OwnerHandle, accounts)
                                                  If String.IsNullOrEmpty(login) Then Return
                                              ElseIf accounts.Count = 1 Then
                                                  login = accounts(0)
                                              End If
                                          End If
                                      End If
                                      Dim outcome As ExchangeLocalJoinOutcome = Await ExchangeLocalJoin.JoinLocalAsync(ports, login, c.Session.Cancel)
                                      Dim good As Boolean = (outcome = ExchangeLocalJoinOutcome.Joined OrElse
                                                             outcome = ExchangeLocalJoinOutcome.AlreadyJoined)
                                      Dim msg As String = ExchangeJoinText.LocalJoinOutcomeText(outcome)
                                      s.SetResult(PageId, New ServerActionResult(msg, good))
                                      c.Session.Notify(msg, If(good, Tone.Ok, Tone.Warning))
                                      Await c.Session.RefreshAsync()
                                  Catch ex As Exception
                                      AppFileLogger.LogException("Exchange local join", ex)
                                      Dim fail As String = Localization.T("Не удалось подключиться к локальному серверу.")
                                      s.SetResult(PageId, New ServerActionResult(fail, False))
                                      c.Session.Notify(fail, Tone.Warning)
                                  End Try
                              End Function) With {
            .Place = CommandPlace.More,
            .Availability = Function() If(s.LocalInstalled, s.Row("exchange.devices.joinlocal"), Availability.Absent)}
    End Function

    Private Shared Function RefreshCommand() As KitCommand
        Return New KitCommand("exchange.devices.refresh", Localization.T("Обновить"),
                              Function(c As CommandContext) c.Session.RefreshAsync()) With {
            .Glyph = "action.refresh",
            .Shortcut = "F5",
            .Place = CommandPlace.Bar}
    End Function
End Class
