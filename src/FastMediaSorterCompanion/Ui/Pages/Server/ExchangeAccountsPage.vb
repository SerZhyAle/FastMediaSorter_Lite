Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>Page `exchange-accounts` «Учётные записи» with in-place audit group (structure/sm-server.md 4). FMSWIN-0393 stage 15-D.</summary>
Friend NotInheritable Class ExchangeAccountsPage
    Private Sub New()
    End Sub

    Friend Const PageId As String = "exchange-accounts"

    Friend Shared Function Node(ctx As ManagerPageContext) As PageNode
        Return New PageNode(PageId, ExchangeAdminText.AccountsTitle(), "content.person") With {
            .IdentityInk = "settingsNavRecipients",
            .Part = "exchange-server",
            .Purpose = Localization.T("Учётную запись создаёт оператор сервера - то есть вы."),
            .HelpId = "exchange-account-admin",
            .Content = Function() Content(ctx.Server)}
    End Function

    Private Shared Function Content(s As ServerAdminContext) As PageContent
        Dim one = Function(c As CommandContext) As ExchangeAccountRow
                      If c Is Nothing OrElse c.SelectedRows Is Nothing OrElse c.SelectedRows.Count = 0 Then Return Nothing
                      Return TryCast(c.SelectedRows(0), ExchangeAccountRow)
                  End Function

        Dim list As New ListSpec(Of ExchangeAccountRow)("exchange.accounts.list",
                                                        Function(r) r.Login,
                                                        Function(ct) s.LoadAccountsRowsAsync(ct)) With {
            .MultiSelect = False,
            .Sizing = ColumnSizing.Computed,
            .DefaultSort = "login",
            .DetailsPlace = DetailsPlace.None,
            .Empty = Function() New EmptyState(
                If(s.Model.Kind = ExchangeRunKind.NotConfigured,
                   Localization.T("Учётных записей нет. Нажмите «Настроить сервер..» на странице «Сервер»: оно создаст первую."),
                   Localization.T("Учётных записей нет."))) With {.Command = AddCommand(s)},
            .Columns = New ListColumn(Of ExchangeAccountRow)() {
                New ListColumn(Of ExchangeAccountRow)("login", ExchangeAdminText.ColumnLogin(), Function(r) r.Login) With {
                    .MinWidth = 160, .Weight = 2, .Required = True, .LtrValue = True},
                New ListColumn(Of ExchangeAccountRow)("kind", Localization.T("Тип"), Function(r) r.KindText) With {
                    .MinWidth = 190, .Weight = 1, .Priority = 2},
                New ListColumn(Of ExchangeAccountRow)("devices", ExchangeAdminText.ColumnDevices(),
                    Function(r) r.DeviceCount.ToString(CultureInfo.CurrentCulture)) With {
                    .MinWidth = 70, .MaxWidth = 110, .Align = ColumnAlign.End, .Priority = 1,
                    .SortKey = Function(r) r.DeviceCount},
                New ListColumn(Of ExchangeAccountRow)("created", ExchangeAdminText.ColumnCreated(), Function(r) r.CreatedText) With {
                    .MinWidth = 110, .MaxWidth = 170, .Priority = 2,
                    .SortKey = Function(r) If(r.Created.HasValue, r.Created.Value.Ticks, 0L)},
                New ListColumn(Of ExchangeAccountRow)("limits", Localization.T("Свои лимиты"), Function(r) r.LimitsText) With {
                    .MinWidth = 100, .Weight = 1, .Priority = 3, .Trim = ColumnTrim.End}},
            .Commands = New KitCommand() {
                AddCommand(s),
                ResetCommand(s, one),
                LimitsCommand(s, one),
                RemoveCommand(s, one),
                ShowPasswordCommand(s, one),
                DevicesCommand(s, one)}}

        Return New ListPage With {
            .List = list,
            .Above = New SettingGroup() {OfflineGroup(s), NotesGroup(s), AuditGroup(s)},
            .RefreshEvery = TimeSpan.FromSeconds(10),
            .Subscribe = Function(onChange) s.Subscribe(onChange)}
    End Function

    Private Shared Function OfflineGroup(s As ServerAdminContext) As SettingGroup
        Return New SettingGroup("accounts.offline", "") With {
            .Collapsible = False,
            .InitiallyOpen = True,
            .Availability = Function() If(Not s.IsServerRunning(),
                                          Availability.Off(ExchangeAdminText.OfflineNote(), Nothing),
                                          Availability.Ready),
            .VisibleWhen = Function() Not s.IsServerRunning(),
            .Rows = Array.Empty(Of SettingBase)()}
    End Function

    Private Shared Function NotesGroup(s As ServerAdminContext) As SettingGroup
        Return New SettingGroup("accounts.notes", "") With {
            .Collapsible = False,
            .InitiallyOpen = True,
            .Description = Localization.T("Каждый человек входит в свою запись со всех своих устройств; чужих записей и устройств он не видит. Пароль сервер хранит только в виде хеша."),
            .Rows = New SettingBase() {
                New InfoSetting("exchange.accounts.result", "") With {
                    .Value = Function() s.LastResult(PageId).Text,
                    .Tone = Function() If(s.LastResult(PageId).Ok, Tone.Ok, Tone.Danger),
                    .VisibleWhen = Function() s.LastResult(PageId).Text <> ""}}}
    End Function

    Private Shared Function AuditGroup(s As ServerAdminContext) As SettingGroup
        Dim sessionsList As New ListSpec(Of ExchangeAdminSession)("exchange.audit.sessions.list",
                                                                  Function(r) If(r.SessionId, "") & "/" & If(r.RemoteAddr, ""),
                                                                  Function(ct) Task.FromResult(s.AuditSessions)) With {
            .MultiSelect = False,
            .Sizing = ColumnSizing.Computed,
            .Empty = Function() New EmptyState(
                If(Not s.IsServerRunning(),
                   Localization.T("Сервер не запущен: сеансов нет."),
                   Localization.T("Активных сеансов нет."))),
            .Columns = New ListColumn(Of ExchangeAdminSession)() {
                New ListColumn(Of ExchangeAdminSession)("addr", ExchangeAdminText.ColumnRemoteAddr(), Function(r) If(r.RemoteAddr, "")) With {
                    .MinWidth = 100, .Weight = 1, .Required = True, .LtrValue = True},
                New ListColumn(Of ExchangeAdminSession)("operator", ExchangeAdminText.ColumnOperator(),
                    Function(r) If(String.IsNullOrEmpty(r.ClientProduct), "unknown", r.ClientProduct)) With {
                    .MinWidth = 80, .Priority = 1},
                New ListColumn(Of ExchangeAdminSession)("session", Localization.T("Сессия"), Function(r) If(r.SessionId, "")) With {
                    .MinWidth = 80, .Priority = 3, .LtrValue = True},
                New ListColumn(Of ExchangeAdminSession)("connected", Localization.T("Подключено"), Function(r) If(r.ConnectedAt, "")) With {
                    .MinWidth = 90, .Priority = 2},
                New ListColumn(Of ExchangeAdminSession)("lastop", Localization.T("Последняя операция"), Function(r) If(r.LastOp, "")) With {
                    .MinWidth = 90, .Priority = 2}}}

        Dim eventsList As New ListSpec(Of ExchangeAdminAuditRecord)("exchange.audit.events.list",
                                                                    Function(r) r.Seq.ToString(CultureInfo.InvariantCulture),
                                                                    Function(ct) Task.FromResult(s.AuditEvents)) With {
            .MultiSelect = False,
            .Sizing = ColumnSizing.Computed,
            .DefaultSort = "seq",
            .DefaultSortDescending = True,
            .Empty = Function() New EmptyState(
                If(Not s.IsServerRunning(),
                   Localization.T("Сервер не запущен: сеансов нет."),
                   Localization.T("Событий пока нет."))),
            .Columns = New ListColumn(Of ExchangeAdminAuditRecord)() {
                New ListColumn(Of ExchangeAdminAuditRecord)("seq", ExchangeAdminText.ColumnSeq(),
                    Function(r) r.Seq.ToString(CultureInfo.InvariantCulture)) With {
                    .MinWidth = 44, .MaxWidth = 70, .Align = ColumnAlign.End, .SortKey = Function(r) r.Seq},
                New ListColumn(Of ExchangeAdminAuditRecord)("time", ExchangeAdminText.ColumnTime(), Function(r) If(r.Timestamp, "")) With {
                    .MinWidth = 100, .Priority = 1},
                New ListColumn(Of ExchangeAdminAuditRecord)("addr", ExchangeAdminText.ColumnRemoteAddr(), Function(r) If(r.RemoteAddr, "")) With {
                    .MinWidth = 90, .Priority = 3, .LtrValue = True},
                New ListColumn(Of ExchangeAdminAuditRecord)("operator", ExchangeAdminText.ColumnOperator(),
                    Function(r) If(String.IsNullOrEmpty(r.ClientProduct), If(r.OperatorName, ""), r.ClientProduct)) With {
                    .MinWidth = 80, .Priority = 2},
                New ListColumn(Of ExchangeAdminAuditRecord)("op", ExchangeAdminText.ColumnOperation(), Function(r) If(r.Op, "")) With {
                    .MinWidth = 90, .Weight = 1, .Required = True},
                New ListColumn(Of ExchangeAdminAuditRecord)("target", ExchangeAdminText.ColumnTarget(),
                    Function(r) If(String.IsNullOrEmpty(r.Target), "-", r.Target)) With {
                    .MinWidth = 80, .Priority = 2, .LtrValue = True},
                New ListColumn(Of ExchangeAdminAuditRecord)("status", ExchangeAdminText.ColumnStatus(), Function(r) If(r.Status, "")) With {
                    .MinWidth = 64, .Priority = 1}}}

        Dim refreshAudit As New KitCommand("exchange.audit.refresh", Localization.T("Обновить"),
                                           Async Function(c As CommandContext)
                                               Await s.LoadAuditAsync(c.Session.Cancel)
                                               Await c.Session.RefreshAsync()
                                           End Function) With {.Glyph = "action.refresh"}

        Return New SettingGroup("audit", Localization.T("Сеансы и события")) With {
            .InitiallyOpen = s.AuditInitiallyOpen,
            .ShowRowCount = False,
            .HeaderCommands = New KitCommand() {refreshAudit},
            .Rows = New SettingBase() {
                New ListSetting("exchange.audit.sessions", ExchangeAdminText.ActiveSessionsTitle()) With {
                    .List = sessionsList,
                    .MaxRows = 6,
                    .HelpAnchor = "exchange-admin-audit",
                    .Availability = Function() s.Row("exchange.audit.sessions")},
                New ListSetting("exchange.audit.events", Localization.T("Журнал операций (последние 100 событий)")) With {
                    .List = eventsList,
                    .MaxRows = 8,
                    .HelpAnchor = "exchange-admin-audit",
                    .Availability = Function() s.Row("exchange.audit.events")},
                New ActionSetting("exchange.audit.openfile", Localization.T("Открыть файл журнала действий")) With {
                    .EnabledWhen = Function() s.CanOpenAuditLog(),
                    .Commands = New KitCommand() {
                        New KitCommand("exchange.audit.openfile.run", Localization.T("Открыть файл журнала действий"),
                                       Function(c)
                                           Try
                                               ManagementLogAccess.OpenServerAuditLog(ExchangeProcess.DataDir())
                                           Catch ex As Exception
                                               AppFileLogger.LogException("Exchange: open server audit log", ex)
                                               c.Session.Notify(ExchangeAdminText.Failure(ExchangeAdminCodes.Internal), Tone.Warning)
                                           End Try
                                           Return Task.CompletedTask
                                       End Function) With {.Glyph = "action.edit"}}}}}
    End Function

    ' ---- Commands ------------------------------------------------------------------------------

    Private Shared Function AddCommand(s As ServerAdminContext) As KitCommand
        Return New KitCommand("exchange.accounts.add", Localization.T("Добавить.."),
                              Async Function(c As CommandContext) As Task
                                  Dim first As Boolean = s.AccountsView IsNot Nothing AndAlso s.AccountsView.Reached AndAlso s.AccountsView.Accounts.Count = 0
                                  Dim input As AccountDialogInput = ServerSetupDialogs.Admin.ShowAddAccount(c.Session.OwnerHandle, first)
                                  If input Is Nothing Then Return
                                  Dim op As AccountOpResult
                                  Try
                                      op = Await ExchangeAccountOps.AddAsync(input.Login, input.Kind, input.TypedPassword, c.Session.Cancel, s.Settings)
                                  Finally
                                      input.TypedPassword?.Dispose()
                                  End Try
                                  s.SetResult(PageId, op.Result)
                                  Dim askOwn As Boolean = False
                                  If op.Result.Ok AndAlso op.Generated IsNot Nothing Then
                                      Try
                                          askOwn = ServerSetupDialogs.Admin.ShowGeneratedPassword(
                                              c.Session.OwnerHandle, input.Login, op.Generated, op.Kept, ExchangePasswordSubject.Account)
                                      Finally
                                          op.Generated.Dispose()
                                      End Try
                                  End If
                                  Await c.Session.RefreshAsync()
                                  If askOwn Then Await RunResetFlowAsync(c, s, input.Login, preferTyped:=True)
                              End Function) With {
            .Rank = CommandRank.Primary,
            .Glyph = "action.add",
            .Shortcut = "Insert",
            .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
            .Availability = Function() s.Row("exchange.accounts.add")}
    End Function

    Private Shared Function ResetCommand(s As ServerAdminContext, one As Func(Of CommandContext, ExchangeAccountRow)) As KitCommand
        Return New KitCommand("exchange.accounts.reset", ExchangeAdminText.ResetPasswordButton(),
                              Async Function(c As CommandContext) As Task
                                  Dim row As ExchangeAccountRow = one(c)
                                  If row Is Nothing Then Return
                                  Await RunResetFlowAsync(c, s, row.Login, preferTyped:=False)
                              End Function) With {
            .Shortcut = "F2",
            .NeedsSelection = True,
            .SingleSelection = True,
            .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
            .Availability = Function() s.Row("exchange.accounts.reset")}
    End Function

    Private Shared Async Function RunResetFlowAsync(c As CommandContext, s As ServerAdminContext, login As String, preferTyped As Boolean) As Task
        Dim input As AccountDialogInput = ServerSetupDialogs.Admin.ShowResetPassword(c.Session.OwnerHandle, login, preferTyped)
        If input Is Nothing Then Return
        Dim op As AccountOpResult
        Try
            op = Await ExchangeAccountOps.ResetPasswordAsync(login, input.TypedPassword, input.SignOutEveryDevice, c.Session.Cancel, s.Settings)
        Finally
            input.TypedPassword?.Dispose()
        End Try
        s.SetResult(PageId, op.Result)
        Dim askOwn As Boolean = False
        If op.Result.Ok AndAlso op.Generated IsNot Nothing Then
            Try
                askOwn = ServerSetupDialogs.Admin.ShowGeneratedPassword(
                    c.Session.OwnerHandle, login, op.Generated, op.Kept, ExchangePasswordSubject.Account)
            Finally
                op.Generated.Dispose()
            End Try
        End If
        Await c.Session.RefreshAsync()
        If askOwn Then Await RunResetFlowAsync(c, s, login, preferTyped:=True)
    End Function

    Private Shared Function LimitsCommand(s As ServerAdminContext, one As Func(Of CommandContext, ExchangeAccountRow)) As KitCommand
        Return New KitCommand("exchange.accounts.limits", Localization.T("Лимиты.."),
                              Async Function(c As CommandContext) As Task
                                  Dim row As ExchangeAccountRow = one(c)
                                  If row Is Nothing Then Return
                                  Dim updated As ExchangeAccountLimits = ServerSetupDialogs.Admin.ShowAccountLimits(c.Session.OwnerHandle, row.Login, row.Limits)
                                  If updated Is Nothing Then Return
                                  Dim r As ServerActionResult = Await ExchangeAccountOps.SetLimitsAsync(row.Login, updated, c.Session.Cancel)
                                  s.SetResult(PageId, r)
                                  Await c.Session.RefreshAsync()
                              End Function) With {
            .Shortcut = "Alt+Enter",
            .NeedsSelection = True,
            .SingleSelection = True,
            .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
            .Availability = Function() s.Row("exchange.accounts.limits")}
    End Function

    Private Shared Function RemoveCommand(s As ServerAdminContext, one As Func(Of CommandContext, ExchangeAccountRow)) As KitCommand
        Return New KitCommand("exchange.accounts.remove", Localization.T("Удалить.."),
                              Async Function(c As CommandContext) As Task
                                  Dim row As ExchangeAccountRow = one(c)
                                  If row Is Nothing Then Return
                                  Dim r As ServerActionResult = Await ExchangeAccountOps.RemoveAsync(row.Login, c.Session.Cancel)
                                  s.SetResult(PageId, r)
                                  Await c.Session.RefreshAsync()
                              End Function) With {
            .Rank = CommandRank.Destructive,
            .Glyph = "action.delete",
            .Shortcut = "Delete",
            .NeedsSelection = True,
            .SingleSelection = True,
            .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
            .Availability = Function() s.Row("exchange.accounts.remove"),
            .Confirm = Function(c)
                           Dim row As ExchangeAccountRow = one(c)
                           Dim login As String = If(row IsNot Nothing, row.Login, "")
                           Return New QuestionDialog("exchange.accounts.remove.confirm",
                                                     ExchangeAdminText.RemoveAccountButton(),
                                                     ExchangeAdminText.RemoveAccountQuestion(login)) With {
                               .Severity = Tone.Warning,
                               .Answers = New DialogAnswer() {
                                   New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                                   New DialogAnswer("remove", Localization.T("Удалить"), AnswerRole.Destructive)}}
                       End Function}
    End Function

    Private Shared Function ShowPasswordCommand(s As ServerAdminContext, one As Func(Of CommandContext, ExchangeAccountRow)) As KitCommand
        Return New KitCommand("exchange.accounts.showpw", Localization.T("Пароль учётной записи.."),
                              Function(c As CommandContext)
                                  Dim row As ExchangeAccountRow = one(c)
                                  If row Is Nothing Then Return Task.CompletedTask
                                  Dim kept = ExchangeAccountOps.KeptPassword(row.Login)
                                  If kept Is Nothing Then
                                      s.SetResult(PageId, New ServerActionResult(ExchangeAdminText.NotKept(row.Login), False))
                                      Return Task.CompletedTask
                                  End If
                                  Try
                                      ServerSetupDialogs.Admin.ShowKeptPassword(c.Session.OwnerHandle, row.Login, kept)
                                  Finally
                                      kept.Dispose()
                                  End Try
                                  Return Task.CompletedTask
                              End Function) With {
            .Place = CommandPlace.More Or CommandPlace.RowMenu,
            .NeedsSelection = True,
            .SingleSelection = True,
            .CanRun = Function(c)
                          Dim row As ExchangeAccountRow = one(c)
                          Return row IsNot Nothing AndAlso row.HasKeptPassword
                      End Function,
            .DisabledReason = Function(c) Localization.T("Пароль не хранится: включите хранение на странице «Сеть и сертификат».")}
    End Function

    Private Shared Function DevicesCommand(s As ServerAdminContext, one As Func(Of CommandContext, ExchangeAccountRow)) As KitCommand
        Return New KitCommand("exchange.accounts.devices", Localization.T("Устройства этой учётной записи"),
                              Function(c As CommandContext)
                                  Dim row As ExchangeAccountRow = one(c)
                                  If row Is Nothing Then Return Task.CompletedTask
                                  s.DevicesAccountFilter = row.Login
                                  c.Session.Navigate(ExchangeDevicesPage.PageId, Nothing)
                                  Return Task.CompletedTask
                              End Function) With {
            .Place = CommandPlace.More Or CommandPlace.RowMenu,
            .NeedsSelection = True,
            .SingleSelection = True}
    End Function
End Class
