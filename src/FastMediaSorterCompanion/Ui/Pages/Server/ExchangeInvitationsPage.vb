Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>Page `exchange-invitations` «Приглашения и регистрация» (structure/sm-server.md 6). FMSWIN-0393 stage 15-F.</summary>
Friend NotInheritable Class ExchangeInvitationsPage
    Private Sub New()
    End Sub

    Friend Const PageId As String = "exchange-invitations"

    Friend Shared Function Node(ctx As ManagerPageContext) As PageNode
        Return New PageNode(PageId, Localization.T("Приглашения и регистрация"), "content.invitation") With {
            .IdentityInk = "settingsNavOcr",
            .Part = "exchange-server",
            .Purpose = Localization.T("Одноразовые приглашения для регистрации новых пользователей на сервере."),
            .HelpId = "exchange-invitation-create",
            .Content = Function() Content(ctx.Server)}
    End Function

    Private Shared Function Content(s As ServerAdminContext) As PageContent
        Dim one = Function(c As CommandContext) As ExchangeInvitationRow
                      If c Is Nothing OrElse c.SelectedRows Is Nothing OrElse c.SelectedRows.Count = 0 Then Return Nothing
                      Return TryCast(c.SelectedRows(0), ExchangeInvitationRow)
                  End Function

        Dim list As New ListSpec(Of ExchangeInvitationRow)("exchange.inv.list",
                                                           Function(r) r.Hash,
                                                           Function(ct) s.LoadInvitationsRowsAsync(ct)) With {
            .MultiSelect = False,
            .Sizing = ColumnSizing.Computed,
            .DefaultSort = "created",
            .DefaultSortDescending = True,
            .DetailsPlace = DetailsPlace.None,
            .Empty = Function() New EmptyState(Localization.T("Приглашений нет.")) With {.Command = CreateCommand(s)},
            .Columns = New ListColumn(Of ExchangeInvitationRow)() {
                New ListColumn(Of ExchangeInvitationRow)("kind", Localization.T("Тип"), Function(r) r.KindText) With {
                    .MinWidth = 120, .Weight = 1, .Required = True},
                New ListColumn(Of ExchangeInvitationRow)("created", ExchangeAdminText.ColumnCreated(), Function(r) r.CreatedText) With {
                    .MinWidth = 110, .MaxWidth = 170, .Priority = 1,
                    .SortKey = Function(r) If(r.Created.HasValue, r.Created.Value.Ticks, 0L)},
                New ListColumn(Of ExchangeInvitationRow)("state", Localization.T("Состояние"), Function(r) r.StateText) With {
                    .MinWidth = 90, .MaxWidth = 140, .Priority = 2},
                New ListColumn(Of ExchangeInvitationRow)("hash", Localization.T("Хеш"), Function(r) r.ShortHash) With {
                    .MinWidth = 80, .MaxWidth = 120, .Priority = 3, .LtrValue = True, .Sortable = False}},
            .Commands = New KitCommand() {
                CreateCommand(s),
                WithdrawCommand(s, one)}}

        Return New ListPage With {
            .List = list,
            .Above = New SettingGroup() {RegistrationGroup(s), StatementGroup(s)},
            .RefreshEvery = TimeSpan.FromSeconds(10),
            .Subscribe = Function(onChange) s.Subscribe(onChange)}
    End Function

    Private Shared Function RegistrationGroup(s As ServerAdminContext) As SettingGroup
        Return New SettingGroup("registration", Localization.T("Регистрация")) With {
            .InitiallyOpen = True,
            .ShowRowCount = False,
            .Rows = New SettingBase() {
                New StateSetting("exchange.reg.shared", Localization.T("Общий пароль приглашения")) With {
                    .HelpAnchor = "exchange-shared-invitation",
                    .Text = Function() If(s.SharedInvitationOn, Localization.T("Включено"), Localization.T("Выключено")),
                    .Tone = Function() If(s.SharedInvitationOn, Tone.Ok, Tone.Neutral),
                    .Availability = Function() s.Row("exchange.reg.shared")},
                New ActionSetting("exchange.reg.shared.set", Localization.T("Задать общий пароль..")) With {
                    .HelpAnchor = "exchange-shared-invitation",
                    .Availability = Function() s.Row("exchange.reg.shared.set"),
                    .Commands = New KitCommand() {
                        New KitCommand("exchange.reg.shared.set.run", Localization.T("Задать общий пароль.."),
                                       Async Function(c As CommandContext)
                                           Await RunSetSharedFlowAsync(c, s, s.SharedInvitationKind, preferTyped:=False)
                                       End Function) With {.Availability = Function() s.Row("exchange.reg.shared.set")},
                        New KitCommand("exchange.reg.shared.off", Localization.T("Выключить"),
                                       Async Function(c As CommandContext)
                                           Dim r As ServerActionResult = Await ExchangeInvitationOps.DisableSharedAsync(c.Session.Cancel)
                                           s.SetResult(PageId, r)
                                           Await c.Session.RefreshAsync()
                                       End Function) With {
                            .Rank = CommandRank.Destructive,
                            .CanRun = Function(c) s.SharedInvitationOn,
                            .DisabledReason = Function(c) Localization.T("Выключено"),
                            .Confirm = Function(c) New QuestionDialog("exchange.reg.shared.off.confirm",
                                                                      Localization.T("Общий пароль приглашения"),
                                                                      Localization.T("Отключить общий пароль приглашения? Новые регистрации по нему станут невозможны.")) With {
                                .Severity = Tone.Warning,
                                .Answers = New DialogAnswer() {
                                    New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                                    New DialogAnswer("disable", Localization.T("Выключить"), AnswerRole.Destructive)}}}}},
                New InfoSetting("exchange.inv.result", "") With {
                    .Value = Function() s.LastResult(PageId).Text,
                    .Tone = Function() If(s.LastResult(PageId).Ok, Tone.Ok, Tone.Danger),
                    .VisibleWhen = Function() s.LastResult(PageId).Text <> ""}}}
    End Function

    Private Shared Function StatementGroup(s As ServerAdminContext) As SettingGroup
        Return New SettingGroup("statement", ExchangeAdminText.StatementTitle()) With {
            .InitiallyOpen = False,
            .ShowRowCount = False,
            .Rows = New SettingBase() {
                New InfoSetting("exchange.reg.statement", "") With {
                    .Value = Function()
                                 Dim rep = s.Snapshot?.Report
                                 Dim days As Integer = If(rep IsNot Nothing AndAlso rep.Answered AndAlso rep.LogRetentionDays > 0, rep.LogRetentionDays, 31)
                                 Dim sealed As Boolean = If(rep IsNot Nothing, rep.Sealed, True)
                                 Return String.Join(Environment.NewLine & Environment.NewLine, ExchangeStatement.Paragraphs(days, sealed))
                             End Function}}}
    End Function

    Private Shared Async Function RunSetSharedFlowAsync(c As CommandContext, s As ServerAdminContext, curKind As String, preferTyped As Boolean) As Task
        Dim input As SharedInvitationInput = ServerSetupDialogs.Admin.ShowSharedInvitation(c.Session.OwnerHandle, curKind, preferTyped)
        If input Is Nothing Then Return
        Dim op As AccountOpResult
        Try
            op = Await ExchangeInvitationOps.SetSharedAsync(input.Kind, input.TypedPassword, c.Session.Cancel)
        Finally
            input.TypedPassword?.Dispose()
        End Try
        s.SetResult(PageId, op.Result)
        Dim askOwn As Boolean = False
        If op.Result.Ok AndAlso op.Generated IsNot Nothing Then
            Try
                askOwn = ServerSetupDialogs.Admin.ShowGeneratedPassword(
                    c.Session.OwnerHandle, Localization.T("общий пароль"), op.Generated, False, ExchangePasswordSubject.SharedInvitation)
            Finally
                op.Generated.Dispose()
            End Try
        End If
        Await c.Session.RefreshAsync()
        If askOwn Then Await RunSetSharedFlowAsync(c, s, input.Kind, preferTyped:=True)
    End Function

    Friend Shared Function HasConfiguredAddress(s As ServerAdminContext) As Boolean
        If s Is Nothing Then Return False
        Dim endpoint As String = If(s.Network IsNot Nothing, s.Network.BaselineEndpoint, If(s.Model IsNot Nothing, s.Model.PublicEndpoint, ""))
        Return ExchangeInvitationOps.HasPublicEndpoint(endpoint)
    End Function

    Friend Shared Async Function RunCreateCommandAsync(c As CommandContext, s As ServerAdminContext,
                                                     Optional askKind As Func(Of IntPtr, String) = Nothing,
                                                     Optional createInvitation As Func(Of String, CancellationToken, Task(Of InvitationCreated)) = Nothing,
                                                     Optional showCreated As Action(Of IntPtr, InvitationCreated) = Nothing) As Task
        If c Is Nothing OrElse c.Session Is Nothing OrElse s Is Nothing Then Return
        If Not HasConfiguredAddress(s) Then
            Await ShowNoAddressOfferAsync(c, s)
            Return
        End If
        Dim kind As String = If(askKind IsNot Nothing,
                                askKind(c.Session.OwnerHandle),
                                ServerSetupDialogs.Admin.ShowCreateInvitation(c.Session.OwnerHandle))
        If String.IsNullOrEmpty(kind) Then Return
        Dim created As InvitationCreated = Await If(createInvitation IsNot Nothing,
                                                    createInvitation(kind, c.Session.Cancel),
                                                    ExchangeInvitationOps.CreateAsync(kind, c.Session.Cancel))
        s.SetResult(PageId, created.Result)
        If created.MissingAddress Then
            Await ShowNoAddressOfferAsync(c, s)
            Return
        End If
        If created.Result.Ok AndAlso created.Code.Length > 0 Then
            If showCreated IsNot Nothing Then
                showCreated(c.Session.OwnerHandle, created)
            Else
                ServerSetupDialogs.Admin.ShowInvitationCreated(c.Session.OwnerHandle, created)
            End If
        End If
        Await c.Session.RefreshAsync()
    End Function

    Private Shared Async Function ShowNoAddressOfferAsync(c As CommandContext, s As ServerAdminContext) As Task
        s.SetResult(PageId, New ServerActionResult(ExchangeAdminText.InvitationNeedsAddress(), False))
        Dim outcome As DialogOutcome = Await c.Session.ShowAsync(InvitationDialogs.NoAddress())
        If outcome IsNot Nothing AndAlso String.Equals(outcome.AnswerId, InvitationDialogs.OpenNetworkAnswerId, StringComparison.Ordinal) Then
            c.Session.Navigate(ExchangeNetworkPage.PageId, "exchange.ports.endpoint.suggest")
        End If
    End Function

    Private Shared Function CreateCommand(s As ServerAdminContext) As KitCommand
        Return New KitCommand("exchange.inv.create", Localization.T("Создать.."),
                              Function(c As CommandContext) RunCreateCommandAsync(c, s)) With {
            .Rank = CommandRank.Primary,
            .Glyph = "action.add",
            .Shortcut = "Insert",
            .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
            .Availability = Function() s.Row("exchange.inv.create")}
    End Function

    Private Shared Function WithdrawCommand(s As ServerAdminContext, one As Func(Of CommandContext, ExchangeInvitationRow)) As KitCommand
        Return New KitCommand("exchange.inv.withdraw", Localization.T("Отозвать приглашение"),
                              Async Function(c As CommandContext) As Task
                                  Dim row As ExchangeInvitationRow = one(c)
                                  If row Is Nothing OrElse row.Used Then Return
                                  Dim r As ServerActionResult = Await ExchangeInvitationOps.WithdrawAsync(row.Hash, c.Session.Cancel)
                                  s.SetResult(PageId, r)
                                  Await c.Session.RefreshAsync()
                              End Function) With {
            .Rank = CommandRank.Destructive,
            .Glyph = "action.delete",
            .Shortcut = "Delete",
            .NeedsSelection = True,
            .SingleSelection = True,
            .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
            .CanRun = Function(c)
                          Dim row As ExchangeInvitationRow = one(c)
                          Return row IsNot Nothing AndAlso Not row.Used
                      End Function,
            .Confirm = Function(c) New QuestionDialog("exchange.inv.withdraw.confirm",
                                                      Localization.T("Отозвать приглашение"),
                                                      Localization.T("Отозвать выбранное приглашение? Код перестанет действовать.")) With {
                .Severity = Tone.Warning,
                .Answers = New DialogAnswer() {
                    New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                    New DialogAnswer("withdraw", Localization.T("Отозвать"), AnswerRole.Destructive)}}}
    End Function
End Class
