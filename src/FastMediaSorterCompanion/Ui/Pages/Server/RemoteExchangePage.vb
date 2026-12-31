Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Security
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>Page `remote-exchange` «Сервер на другом компьютере» (structure/sm-server.md 8).
''' FMSWIN-0393 stage 15-H / FMSWIN-0474. Part = "remote-admin": absent while the remote-admin gate is shut.
''' Keeps zero references to local server drivers (RemoteAdminSeparationTests).</summary>
Friend NotInheritable Class RemoteExchangePage
    Private Sub New()
    End Sub

    Friend Const PageId As String = "remote-exchange"

    Friend Shared Function Node(ctx As ManagerPageContext) As PageNode
        Return New PageNode(PageId, Localization.T("Сервер на другом компьютере"), "feature.remote-admin") With {
            .IdentityInk = "settingsNavViewing",
            .Part = "remote-admin",
            .Purpose = Localization.T("Сервер обмена на другом компьютере: вход, учётные записи, устройства и приглашения."),
            .HelpId = "share-settings.remote-exchange",
            .Content = Function() Content(If(ctx?.RemoteExchange, RemoteExchangeContext.Shared))}
    End Function

    Private Shared Function Content(rc As RemoteExchangeContext) As PageContent
        Return New SettingsPage With {
            .ShowRowCounts = False,
            .Subscribe = Function(onChange) rc.Subscribe(onChange),
            .Commands = New KitCommand() {SignInCommand(rc)},
            .Groups = New SettingGroup() {
                ConnectionGroup(rc),
                StatusGroup(rc),
                AccountsGroup(rc),
                DevicesGroup(rc),
                InvitationsGroup(rc),
                SharedInvitationGroup(rc),
                LimitsGroup(rc)}}
    End Function

    ' ---- Primary page command: remote.signin ---------------------------------------------------

    Private Shared Function SignInCommand(rc As RemoteExchangeContext) As KitCommand
        Return New KitCommand("remote.signin", Localization.T("Войти"),
                              Async Function(c As CommandContext) As Task
                                  If rc.CanCancelSignIn Then
                                      rc.Controller.CancelSignIn()
                                      Return
                                  End If
                                  If rc.CanSignOut Then
                                      Await rc.Controller.EndSessionAsync()
                                      Await c.Session.RefreshAsync()
                                      Return
                                  End If
                                  Await RunSignInFlowAsync(c, rc)
                              End Function) With {
            .Rank = CommandRank.Primary,
            .Glyph = "action.connect-device",
            .LiveCaption = Function()
                               If rc.CanCancelSignIn Then Return Localization.T("Отмена")
                               If rc.CanSignOut Then Return Localization.T("Выйти")
                               Return Localization.T("Войти")
                           End Function,
            .CanRun = Function(c) rc.CanCancelSignIn OrElse rc.CanSignOut OrElse rc.CanSignIn}
    End Function

    Private Shared Async Function RunSignInFlowAsync(c As CommandContext, rc As RemoteExchangeContext) As Task
        If Not rc.CanSignIn Then Return
        Dim check As Func(Of String, CancellationToken, Task(Of String)) =
            Async Function(secret As String, ct As CancellationToken) As Task(Of String)
                Await rc.Controller.SignInAsync(Function() If(secret, "").ToCharArray())
                If rc.Controller.State.Phase = RemoteAdminPhase.SignedOut AndAlso
                   rc.Controller.StoppedByCertificate Is Nothing AndAlso
                   rc.Controller.State.ReasonLine.Length > 0 Then
                    Return rc.Controller.State.ReasonLine
                End If
                Return Nothing
            End Function
        Await c.Session.ShowAsync(HandOverDialogs.AdminPassword(isSignIn:=True, check:=check))
        If rc.CardsLive Then
            Await rc.LoadStatusAsync(c.Session.Cancel)
        End If
        Await c.Session.RefreshAsync()
    End Function

    ' ---- Group 8.1: connection -----------------------------------------------------------------

    Private Shared Function ConnectionGroup(rc As RemoteExchangeContext) As SettingGroup
        Dim addCmd As New KitCommand("remote.conn.add", Localization.T("Добавить сервер.."),
                                     Async Function(c As CommandContext) As Task
                                         Dim holder As New RemoteDialogs.TargetHolder()
                                         Dim outcome As DialogOutcome = Await c.Session.ShowAsync(
                                             RemoteDialogs.ServerTarget(rc.Controller.Targets, Nothing, holder))
                                         If outcome IsNot Nothing AndAlso outcome.IsAffirmative AndAlso holder.SavedId.Length > 0 Then
                                             rc.SelectTargetById(holder.SavedId)
                                         End If
                                         Await c.Session.RefreshAsync()
                                     End Function) With {
            .Glyph = "action.add",
            .CanRun = Function(c) rc.CanChooseTarget,
            .DisabledReason = Function(c) Localization.T("Сначала выйдите.")}

        Dim editCmd As New KitCommand("remote.conn.edit", Localization.T("Изменить сервер.."),
                                      Async Function(c As CommandContext) As Task
                                          Dim curId As String = rc.SelectedTargetIdOrNothing()
                                          If String.IsNullOrEmpty(curId) Then Return
                                          Dim holder As New RemoteDialogs.TargetHolder()
                                          Await c.Session.ShowAsync(RemoteDialogs.ServerTarget(rc.Controller.Targets, curId, holder))
                                          Await rc.ReloadTargetAsync()
                                          Await c.Session.RefreshAsync()
                                      End Function) With {
            .Glyph = "action.edit",
            .CanRun = Function(c) rc.CanEditTarget,
            .DisabledReason = Function(c) Localization.T("Сначала выйдите.")}

        Return New SettingGroup("connection", Localization.T("Подключение")) With {
            .InitiallyOpen = True,
            .Rows = New SettingBase() {
                New ChoiceSetting("remote.conn.target", Localization.T("Сервер")) With {
                    .Style = ChoiceStyle.DropDown,
                    .Choices = Function() rc.TargetChoices(),
                    .Read = Function() rc.SelectedTargetIdOrNothing(),
                    .Write = Sub(v) rc.SelectTargetById(v),
                    .EnabledWhen = Function() rc.CanChooseTarget,
                    .DisabledReason = Function() Localization.T("Сначала выйдите.")},
                New ActionSetting("remote.conn.manage", Localization.T("Управление серверами")) With {
                    .MenuCaption = Localization.T("Ещё"),
                    .Commands = New KitCommand() {addCmd, editCmd}},
                New StateSetting("remote.conn.state", "") With {
                    .Text = Function() rc.BannerAndHintText(),
                    .Tone = Function()
                                If rc.Phase = RemoteAdminPhase.SignedIn Then Return Tone.Warning
                                If rc.StoppedByCert OrElse rc.Phase = RemoteAdminPhase.Disabled Then Return Tone.Danger
                                Return Tone.Info
                            End Function},
                New InfoSetting("remote.conn.fp", Localization.T("Отпечаток сертификата сервера")) With {
                    .IsData = True,
                    .LtrValue = True,
                    .Value = Function()
                                 Dim fp As String = Localization.LtrValue(rc.TrustFingerprint)
                                 If rc.ShowsTrustPanel AndAlso rc.TrustNoteText().Length > 0 Then
                                     Return rc.TrustNoteText() & Environment.NewLine & fp
                                 End If
                                 Return fp
                             End Function,
                    .VisibleWhen = Function() rc.ShowsTrustPanel OrElse rc.StoppedByCert},
                New ActionSetting("remote.conn.trust", "") With {
                    .VisibleWhen = Function() rc.ShowsTrustPanel,
                    .Commands = New KitCommand() {
                        New KitCommand("remote.conn.trust.no", Localization.T("Не доверять"),
                                       Async Function(c As CommandContext) As Task
                                           Await rc.Controller.AnswerTrustAsync(False)
                                           Await c.Session.RefreshAsync()
                                       End Function) With {.Glyph = "action.cancel"},
                        New KitCommand("remote.conn.trust.yes", Localization.T("Доверять этому сертификату"),
                                       Async Function(c As CommandContext) As Task
                                           Await rc.Controller.AnswerTrustAsync(True)
                                           If rc.CardsLive Then Await rc.LoadStatusAsync(c.Session.Cancel)
                                           Await c.Session.RefreshAsync()
                                       End Function) With {.Glyph = "action.confirm", .Rank = CommandRank.Destructive}}},
                New InfoSetting("remote.conn.stop", "") With {
                    .Tone = Function() Tone.Danger,
                    .Value = Function() Localization.T("Сертификат сервера изменился, войти нельзя. Откройте «Изменить сервер..» и выберите «Забыть принятый сертификат»."),
                    .VisibleWhen = Function() rc.StoppedByCert},
                New ActionSetting("remote.conn.retry", "") With {
                    .VisibleWhen = Function() rc.ShowsRetry,
                    .Commands = New KitCommand() {
                        New KitCommand("remote.conn.retry.run", Localization.T("Попробовать снова"),
                                       Async Function(c As CommandContext) As Task
                                           Await RunSignInFlowAsync(c, rc)
                                       End Function) With {.Glyph = "action.refresh", .CanRun = Function(c) rc.CanSignIn}}},
                New ActionSetting("remote.conn.askagain", "") With {
                    .VisibleWhen = Function() rc.AnyConfirmSkipped(),
                    .Commands = New KitCommand() {
                        New KitCommand("remote.conn.askagain.run", Localization.T("Спрашивать снова перед каждым удалением"),
                                       Async Function(c As CommandContext) As Task
                                           rc.ResetAllConfirmations()
                                           Await c.Session.RefreshAsync()
                                       End Function) With {.Glyph = "action.refresh"}}}}}
    End Function

    ' ---- Group 8.2: status ---------------------------------------------------------------------

    Private Shared Function StatusGroup(rc As RemoteExchangeContext) As SettingGroup
        Dim list As New ListSpec(Of KeyValuePair(Of String, String))("remote.status.list",
                                                                     Function(r) r.Key,
                                                                     Function(ct) Task.FromResult(rc.StatusRows())) With {
            .MultiSelect = False,
            .Sizing = ColumnSizing.Computed,
            .Empty = Function() New EmptyState(Localization.T("Войдите, чтобы увидеть это.")),
            .Columns = New ListColumn(Of KeyValuePair(Of String, String))() {
                New ListColumn(Of KeyValuePair(Of String, String))("item", Localization.T("Параметр"), Function(r) r.Key) With {
                    .MinWidth = 180, .Weight = 2, .Required = True, .Sortable = False},
                New ListColumn(Of KeyValuePair(Of String, String))("value", Localization.T("Значение"), Function(r) r.Value) With {
                    .MinWidth = 100, .Weight = 1, .Required = True, .Sortable = False}}}

        Dim refreshCmd As New KitCommand("remote.status.refresh", Localization.T("Обновить"),
                                         Async Function(c As CommandContext) As Task
                                             Await rc.LoadStatusAsync(c.Session.Cancel)
                                             Await c.Session.RefreshAsync()
                                         End Function) With {
            .Glyph = "action.refresh",
            .CanRun = Function(c) rc.CardsLive,
            .DisabledReason = Function(c) Localization.T("Войдите, чтобы увидеть это.")}

        Return New SettingGroup("status", Localization.T("Состояние")) With {
            .InitiallyOpen = True,
            .HeaderCommands = New KitCommand() {refreshCmd},
            .Rows = New SettingBase() {
                LastKnownRow("remote.status.last", Function() Not rc.CardsLive AndAlso rc.HasStatusRows),
                New ListSetting("remote.status.list", Localization.T("Состояние")) With {
                    .List = list,
                    .MaxRows = 8},
                GroupNoteRow(rc, "remote.status.note", "status")}}
    End Function

    ' ---- Group 8.3: accounts -------------------------------------------------------------------

    Private Shared Function AccountsGroup(rc As RemoteExchangeContext) As SettingGroup
        Dim one = Function(c As CommandContext) As RemoteAdminAccountRow
                      If c Is Nothing OrElse c.SelectedRows Is Nothing OrElse c.SelectedRows.Count = 0 Then Return Nothing
                      Return TryCast(c.SelectedRows(0), RemoteAdminAccountRow)
                  End Function

        Dim list As New ListSpec(Of RemoteAdminAccountRow)("remote.accounts.list",
                                                           Function(r) r.Login,
                                                           Function(ct) Task.FromResult(rc.CachedAccounts())) With {
            .MultiSelect = False,
            .Sizing = ColumnSizing.Computed,
            .DefaultSort = "login",
            .DetailsPlace = DetailsPlace.Below,
            .Details = Function(row) AccountGrantsDetails(rc, row),
            .Empty = Function() New EmptyState(If(rc.CardsLive, Localization.T("Учётных записей нет."), Localization.T("Войдите, чтобы увидеть это."))),
            .Columns = New ListColumn(Of RemoteAdminAccountRow)() {
                New ListColumn(Of RemoteAdminAccountRow)("login", Localization.T("Логин"), Function(r) r.Login) With {
                    .MinWidth = 140, .Weight = 2, .Required = True, .LtrValue = True},
                New ListColumn(Of RemoteAdminAccountRow)("kind", Localization.T("Тип"), Function(r) RemoteExchangeContext.KindWord(r.Kind)) With {
                    .MinWidth = 80, .Priority = 1},
                New ListColumn(Of RemoteAdminAccountRow)("devices", Localization.T("Устройства"),
                    Function(r) r.Devices.ToString(CultureInfo.CurrentCulture)) With {
                    .MinWidth = 70, .MaxWidth = 100, .Align = ColumnAlign.End, .Priority = 1,
                    .SortKey = Function(r) r.Devices},
                New ListColumn(Of RemoteAdminAccountRow)("limits", Localization.T("Свои лимиты"), Function(r) RemoteExchangeContext.LimitsLine(r.Limits)) With {
                    .MinWidth = 120, .Weight = 2, .Priority = 2, .Trim = ColumnTrim.End}},
            .Commands = New KitCommand() {
                AddAccountCommand(rc),
                ChangePasswordCommand(rc, one),
                ChangeKindCommand(rc, one),
                AccountLimitsCommand(rc, one),
                RemoveAccountCommand(rc, one)}}

        Dim refreshCmd As New KitCommand("remote.accounts.refresh", Localization.T("Обновить"),
                                         Async Function(c As CommandContext) As Task
                                             Await rc.LoadAccountsAsync(c.Session.Cancel)
                                             Await c.Session.RefreshAsync()
                                         End Function) With {
            .Glyph = "action.refresh",
            .CanRun = Function(c) rc.CardsLive,
            .DisabledReason = Function(c) Localization.T("Войдите, чтобы увидеть это.")}

        Return New SettingGroup("accounts", Localization.T("Учётные записи")) With {
            .InitiallyOpen = rc.FixtureGroupsInitiallyOpen,
            .HeaderCommands = New KitCommand() {refreshCmd},
            .Rows = New SettingBase() {
                LastKnownRow("remote.accounts.last", Function() Not rc.CardsLive AndAlso rc.HasAccountsRows),
                New ListSetting("remote.accounts.list", Localization.T("Учётные записи")) With {
                    .List = list,
                    .MaxRows = 8},
                GroupNoteRow(rc, "remote.accounts.note", "accounts")}}
    End Function

    Private Shared Function AccountGrantsDetails(rc As RemoteExchangeContext, row As RemoteAdminAccountRow) As SettingGroup()
        Dim login As String = If(row IsNot Nothing, row.Login, "")
        Dim grantsList As New ListSpec(Of RemoteAdminGrantRow)("remote.accounts.grants",
                                                               Function(g) If(g.GrantId.Length > 0, g.GrantId, g.Kind & "/" & g.TargetId & "/" & g.GrantedBy),
                                                               Function(ct) rc.LoadGrantsForAccountAsync(login, ct)) With {
            .MultiSelect = False,
            .Sizing = ColumnSizing.Computed,
            .Empty = Function() New EmptyState(If(String.IsNullOrEmpty(login),
                                                  Localization.T("Выберите учётную запись, чтобы увидеть её доступы."),
                                                  Localization.T("Доступов нет."))),
            .Columns = New ListColumn(Of RemoteAdminGrantRow)() {
                New ListColumn(Of RemoteAdminGrantRow)("kind", Localization.T("Тип"),
                    Function(g) If(g.Kind = "resource", Localization.T("Ресурс"), If(g.Kind = "broadcast", Localization.T("Трансляция"), g.Kind))) With {
                    .MinWidth = 90, .Priority = 1},
                New ListColumn(Of RemoteAdminGrantRow)("target", Localization.T("Объект доступа"), Function(g) g.TargetId) With {
                    .MinWidth = 140, .Weight = 2, .Required = True, .LtrValue = True},
                New ListColumn(Of RemoteAdminGrantRow)("by", Localization.T("Выдал"), Function(g) g.GrantedBy) With {
                    .MinWidth = 100, .Weight = 1, .Priority = 2, .LtrValue = True}}}

        Return New SettingGroup() {
            New SettingGroup("remote.accounts.grants.group", Localization.T("Доступы выбранной учётной записи")) With {
                .Collapsible = False,
                .InitiallyOpen = True,
                .Rows = New SettingBase() {
                    New ListSetting("remote.accounts.grants", Localization.T("Доступы выбранной учётной записи")) With {
                        .List = grantsList,
                        .MaxRows = 5}}}}
    End Function

    Private Shared Function AddAccountCommand(rc As RemoteExchangeContext) As KitCommand
        Return New KitCommand("remote.accounts.add", Localization.T("Добавить.."),
                              Async Function(c As CommandContext) As Task
                                  Dim changed As Boolean = False
                                  Dim doneLine As String = ""
                                  Dim dlg As EditorDialog = AccountDialog.Build(
                                      AccountDialogMode.Add, ServerTarget.Remote, "", preferTyped:=True,
                                      save:=Async Function(d As DraftValues, ct As CancellationToken) As Task(Of DraftResult)
                                                Dim login As String = ExchangeLoginRules.Normalize(If(d.Get(Of String)("account.login"), ""))
                                                If ExchangeLoginRules.Check(login) <> ExchangeLoginRules.Verdict.Accepted Then
                                                    Return DraftResult.Refused(ExchangeAdminText.LoginHint(), "account.login")
                                                End If
                                                Dim kind As String = If(d.IsChanged("account.kind"), d.Get(Of String)("account.kind"), AccountDialog.KindMember)
                                                Dim plain As String = ""
                                                Dim refusal As String = ReadCheckedSecret(d, "account.password", plain)
                                                If refusal IsNot Nothing Then Return DraftResult.Refused(refusal, "account.password")
                                                Dim res As RemoteAdminResult(Of RemoteAdminAccountAdded)
                                                Try
                                                    res = Await rc.Controller.CallAsync(
                                                        Function(ops, token) ops.AccountAddAsync(login, plain, kind, token), isMutation:=True)
                                                Finally
                                                    plain = Nothing
                                                End Try
                                                If res Is Nothing Then Return DraftResult.Applied
                                                If RemoteExchangeContext.IsNameableRefusal(res) Then
                                                    Dim field As String = If(res.Code = ExchangeAdminCodes.WeakPassword, "account.password",
                                                                             If(res.Code = ExchangeAdminCodes.BadKind, "account.kind", "account.login"))
                                                    Return DraftResult.Refused(ExchangeAdminText.Failure(res.Code), field)
                                                End If
                                                If Not res.IsDone Then
                                                    rc.SetGroupNote("accounts", RemoteAdminWords.ForOutcome(res.Outcome, True), False)
                                                    Return DraftResult.Applied
                                                End If
                                                Dim line As String = ExchangeAdminText.AccountAdded(res.Value.Login)
                                                If res.Value.OverCap Then line = line & " " & Localization.T("Аккаунтов теперь больше, чем разрешает предел сервера.")
                                                changed = True
                                                doneLine = rc.NamedMessage(line)
                                                Return DraftResult.Applied
                                            End Function)
                                  Await c.Session.ShowAsync(dlg)
                                  If changed Then
                                      Await rc.LoadAccountsAsync(c.Session.Cancel)
                                      rc.SetGroupNote("accounts", doneLine, True)
                                  End If
                                  Await c.Session.RefreshAsync()
                              End Function) With {
            .Rank = CommandRank.Primary,
            .Glyph = "action.add",
            .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
            .CanRun = Function(c) rc.CardsLive,
            .DisabledReason = Function(c) Localization.T("Войдите, чтобы увидеть это.")}
    End Function

    Private Shared Function ChangePasswordCommand(rc As RemoteExchangeContext, one As Func(Of CommandContext, RemoteAdminAccountRow)) As KitCommand
        Return New KitCommand("remote.accounts.password", Localization.T("Сменить пароль.."),
                              Async Function(c As CommandContext) As Task
                                  Dim row As RemoteAdminAccountRow = one(c)
                                  If row Is Nothing Then Return
                                  Dim login As String = row.Login
                                  Dim changed As Boolean = False
                                  Dim doneLine As String = ""
                                  Dim dlg As EditorDialog = AccountDialog.Build(
                                      AccountDialogMode.Reset, ServerTarget.Remote, login, preferTyped:=True,
                                      save:=Async Function(d As DraftValues, ct As CancellationToken) As Task(Of DraftResult)
                                                Dim plain As String = ""
                                                Dim refusal As String = ReadCheckedSecret(d, "account.password", plain)
                                                If refusal IsNot Nothing Then Return DraftResult.Refused(refusal, "account.password")
                                                Dim res As RemoteAdminResult(Of RemoteAdminPasswordChanged)
                                                Try
                                                    res = Await rc.Controller.CallAsync(
                                                        Function(ops, token) ops.AccountPasswdAsync(login, plain, token), isMutation:=True)
                                                Finally
                                                    plain = Nothing
                                                End Try
                                                If res Is Nothing Then Return DraftResult.Applied
                                                If RemoteExchangeContext.IsNameableRefusal(res) Then
                                                    Return DraftResult.Refused(ExchangeAdminText.Failure(res.Code), "account.password")
                                                End If
                                                If Not res.IsDone Then
                                                    rc.SetGroupNote("accounts", RemoteAdminWords.ForOutcome(res.Outcome, True), False)
                                                    Return DraftResult.Applied
                                                End If
                                                changed = True
                                                doneLine = rc.NamedMessage(ExchangeAdminText.PasswordReset(login, res.Value.SignedOut > 0))
                                                Return DraftResult.Applied
                                            End Function)
                                  Await c.Session.ShowAsync(dlg)
                                  If changed Then
                                      Await rc.LoadAccountsAsync(c.Session.Cancel)
                                      rc.SetGroupNote("accounts", doneLine, True)
                                  End If
                                  Await c.Session.RefreshAsync()
                              End Function) With {
            .Glyph = "action.change-password",
            .NeedsSelection = True,
            .SingleSelection = True,
            .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
            .CanRun = Function(c) rc.CardsLive AndAlso one(c) IsNot Nothing}
    End Function

    Private Shared Function ChangeKindCommand(rc As RemoteExchangeContext, one As Func(Of CommandContext, RemoteAdminAccountRow)) As KitCommand
        Return New KitCommand("remote.accounts.kind", Localization.T("Сменить тип.."),
                              Async Function(c As CommandContext) As Task
                                  Dim row As RemoteAdminAccountRow = one(c)
                                  If row Is Nothing Then Return
                                  Dim login As String = row.Login
                                  Dim currentKind As String = If(String.Equals(row.Kind, AccountDialog.KindGuest, StringComparison.OrdinalIgnoreCase),
                                                                 AccountDialog.KindGuest, AccountDialog.KindMember)
                                  Dim changed As Boolean = False
                                  Dim noteLine As String = ""
                                  Dim noteOk As Boolean = True
                                  Dim dlg As EditorDialog = AccountDialog.Build(
                                      AccountDialogMode.Kind, ServerTarget.Remote, login, preferTyped:=False,
                                      currentKind:=currentKind,
                                      save:=Async Function(d As DraftValues, ct As CancellationToken) As Task(Of DraftResult)
                                                Dim kind As String = If(d.IsChanged("account.kind"), d.Get(Of String)("account.kind"), currentKind)
                                                If String.Equals(kind, currentKind, StringComparison.Ordinal) Then
                                                    noteLine = rc.NamedMessage(Localization.TF("Тип аккаунта «{0}» уже такой, менять нечего.", login))
                                                    Return DraftResult.Applied
                                                End If
                                                Dim res As RemoteAdminResult(Of Boolean) = Await rc.Controller.CallAsync(
                                                    Function(ops, token) ops.AccountKindAsync(login, kind, token), isMutation:=True)
                                                If res Is Nothing Then Return DraftResult.Applied
                                                If RemoteExchangeContext.IsNameableRefusal(res) Then
                                                    Return DraftResult.Refused(ExchangeAdminText.Failure(res.Code), "account.kind")
                                                End If
                                                If Not res.IsDone Then
                                                    noteLine = RemoteAdminWords.ForOutcome(res.Outcome, True)
                                                    noteOk = False
                                                    Return DraftResult.Applied
                                                End If
                                                If Not res.Value Then
                                                    noteLine = rc.NamedMessage(Localization.TF("Тип аккаунта «{0}» уже такой, менять нечего.", login))
                                                    Return DraftResult.Applied
                                                End If
                                                changed = True
                                                noteLine = rc.NamedMessage(Localization.TF("Тип аккаунта «{0}» изменён.", login))
                                                Return DraftResult.Applied
                                            End Function)
                                  Await c.Session.ShowAsync(dlg)
                                  If changed Then Await rc.LoadAccountsAsync(c.Session.Cancel)
                                  If noteLine.Length > 0 Then rc.SetGroupNote("accounts", noteLine, noteOk)
                                  Await c.Session.RefreshAsync()
                              End Function) With {
            .Glyph = "action.edit",
            .NeedsSelection = True,
            .SingleSelection = True,
            .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
            .CanRun = Function(c) rc.CardsLive AndAlso one(c) IsNot Nothing}
    End Function

    Private Shared Function AccountLimitsCommand(rc As RemoteExchangeContext, one As Func(Of CommandContext, RemoteAdminAccountRow)) As KitCommand
        Return New KitCommand("remote.accounts.limits", Localization.T("Лимиты.."),
                              Async Function(c As CommandContext) As Task
                                  Dim row As RemoteAdminAccountRow = one(c)
                                  If row Is Nothing Then Return
                                  Dim login As String = row.Login
                                  Dim current As ExchangeAccountLimits = RemoteExchangeContext.ToAccountLimits(row.Limits)
                                  Dim changed As Boolean = False
                                  Dim doneLine As String = ""
                                  Dim dlg As EditorDialog = LimitsDialog.Build(
                                      ServerTarget.Remote, login, current,
                                      save:=Async Function(d As DraftValues, ct As CancellationToken) As Task(Of DraftResult)
                                                Dim extracted As ExchangeAccountLimits = LimitsDialog.ExtractRemoteLimits(d, current)
                                                Dim remoteLimits As RemoteAdminLimits = RemoteExchangeContext.ToRemoteLimits(extracted)
                                                Dim res As RemoteAdminResult = Await rc.Controller.CallAsync(
                                                    Function(ops, token) ops.AccountLimitsAsync(login, remoteLimits, token), isMutation:=True)
                                                If res Is Nothing Then Return DraftResult.Applied
                                                If RemoteExchangeContext.IsNameableRefusal(res) Then
                                                    Return DraftResult.Refused(ExchangeAdminText.Failure(res.Code), "limits.devices")
                                                End If
                                                If Not res.IsDone Then
                                                    rc.SetGroupNote("accounts", RemoteAdminWords.ForOutcome(res.Outcome, True), False)
                                                    Return DraftResult.Applied
                                                End If
                                                changed = True
                                                doneLine = rc.NamedMessage(If(remoteLimits.IsEmpty,
                                                                              Localization.TF("Лимиты аккаунта «{0}» сняты.", login),
                                                                              Localization.TF("Лимиты аккаунта «{0}» сохранены.", login)))
                                                Return DraftResult.Applied
                                            End Function)
                                  Await c.Session.ShowAsync(dlg)
                                  If changed Then
                                      Await rc.LoadAccountsAsync(c.Session.Cancel)
                                      rc.SetGroupNote("accounts", doneLine, True)
                                  End If
                                  Await c.Session.RefreshAsync()
                              End Function) With {
            .Glyph = "action.edit",
            .NeedsSelection = True,
            .SingleSelection = True,
            .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
            .CanRun = Function(c) rc.CardsLive AndAlso one(c) IsNot Nothing}
    End Function

    Private Shared Function RemoveAccountCommand(rc As RemoteExchangeContext, one As Func(Of CommandContext, RemoteAdminAccountRow)) As KitCommand
        Return New KitCommand("remote.accounts.remove", Localization.T("Удалить.."),
                              Async Function(c As CommandContext) As Task
                                  Dim row As RemoteAdminAccountRow = one(c)
                                  If row Is Nothing Then Return
                                  Dim login As String = row.Login
                                  Dim msg As String = String.Join(Environment.NewLine, {
                                      rc.ServerLine(),
                                      Localization.TF("Удалить аккаунт «{0}»?", login),
                                      Localization.T("Его устройства, ресурсы и буфер обмена будут удалены с сервера.")})
                                  Dim q As QuestionDialog = RemoteDialogs.ConfirmQuestion(
                                      msg, Localization.T("Удалить"), allowSkip:=True,
                                      skipWhen:=Function() rc.Confirm.IsSkipped(RemoteAdminConfirmKind.AccountRemove))
                                  Dim o As DialogOutcome = Await c.Session.ShowAsync(q)
                                  If o Is Nothing OrElse Not o.IsAffirmative Then Return
                                  rc.Confirm.RecordAnswer(RemoteAdminConfirmKind.AccountRemove, True, o.OptionChecked)
                                  Dim res As RemoteAdminResult = Await rc.Controller.CallAsync(
                                      Function(ops, token) ops.AccountRemoveAsync(login, token), isMutation:=True)
                                  If res Is Nothing Then Return
                                  If res.IsDone Then
                                      Await rc.LoadAccountsAsync(c.Session.Cancel)
                                      rc.SetGroupNote("accounts", rc.NamedMessage(Localization.TF("Аккаунт «{0}» удалён.", login)), True)
                                  Else
                                      rc.SetGroupNote("accounts", RemoteAdminWords.ForOutcome(res.Outcome, True), False)
                                  End If
                                  Await c.Session.RefreshAsync()
                              End Function) With {
            .Rank = CommandRank.Destructive,
            .Glyph = "action.delete",
            .NeedsSelection = True,
            .SingleSelection = True,
            .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
            .CanRun = Function(c) rc.CardsLive AndAlso one(c) IsNot Nothing}
    End Function

    ' ---- Group 8.4: devices --------------------------------------------------------------------

    Private Shared Function DevicesGroup(rc As RemoteExchangeContext) As SettingGroup
        Dim one = Function(c As CommandContext) As RemoteAdminDeviceRow
                      If c Is Nothing OrElse c.SelectedRows Is Nothing OrElse c.SelectedRows.Count = 0 Then Return Nothing
                      Return TryCast(c.SelectedRows(0), RemoteAdminDeviceRow)
                  End Function

        Dim list As New ListSpec(Of RemoteAdminDeviceRow)("remote.devices.list",
                                                          Function(d) d.DeviceId,
                                                          Function(ct) Task.FromResult(rc.CachedDevices())) With {
            .MultiSelect = False,
            .Sizing = ColumnSizing.Computed,
            .Empty = Function() New EmptyState(
                If(Not rc.CardsLive, Localization.T("Войдите, чтобы увидеть это."),
                   If(String.IsNullOrEmpty(rc.SelectedDevicesLoginOrNothing()),
                      Localization.T("Выберите учётную запись, чтобы увидеть её устройства."),
                      Localization.T("Устройств нет.")))),
            .Columns = New ListColumn(Of RemoteAdminDeviceRow)() {
                New ListColumn(Of RemoteAdminDeviceRow)("device", Localization.T("Устройство"),
                    Function(d) If(d.DeviceName.Length > 0, d.DeviceName, If(d.Product.Length > 0, ExternalControlWords.ProgramDisplayName(d.Product), d.DeviceId))) With {
                    .MinWidth = 140, .Weight = 2, .Required = True},
                New ListColumn(Of RemoteAdminDeviceRow)("program", Localization.T("Программа"),
                    Function(d) ExternalControlWords.ProgramDisplayName(d.Product)) With {
                    .MinWidth = 120, .Weight = 1, .Priority = 1, .Trim = ColumnTrim.End},
                New ListColumn(Of RemoteAdminDeviceRow)("platform", Localization.T("Платформа"), Function(d) d.Platform) With {
                    .MinWidth = 90, .Priority = 1},
                New ListColumn(Of RemoteAdminDeviceRow)("lastseen", Localization.T("Последняя активность"), Function(d) d.LastSeen) With {
                    .MinWidth = 120, .Priority = 2, .LtrValue = True},
                New ListColumn(Of RemoteAdminDeviceRow)("state", Localization.T("Состояние"),
                    Function(d) If(d.SignedOut, Localization.T("Вход сброшен"), If(d.Online, Localization.T("В сети"), Localization.T("Не в сети")))) With {
                    .MinWidth = 90, .Priority = 1}},
            .Commands = New KitCommand() {
                RevokeDeviceCommand(rc, one),
                PairingCodeCommand(rc)}}

        Dim refreshCmd As New KitCommand("remote.devices.refresh", Localization.T("Обновить"),
                                         Async Function(c As CommandContext) As Task
                                             Await rc.LoadDevicesAsync(c.Session.Cancel)
                                             Await c.Session.RefreshAsync()
                                         End Function) With {
            .Glyph = "action.refresh",
            .CanRun = Function(c) rc.CardsLive,
            .DisabledReason = Function(c) Localization.T("Войдите, чтобы увидеть это.")}

        Return New SettingGroup("devices", Localization.T("Устройства")) With {
            .InitiallyOpen = rc.FixtureGroupsInitiallyOpen,
            .HeaderCommands = New KitCommand() {refreshCmd},
            .Rows = New SettingBase() {
                LastKnownRow("remote.devices.last", Function() Not rc.CardsLive AndAlso rc.HasDevicesRows),
                New ChoiceSetting("remote.devices.account", Localization.T("Учётная запись")) With {
                    .Style = ChoiceStyle.DropDown,
                    .Choices = Function() rc.AccountChoices(),
                    .Read = Function() rc.SelectedDevicesLoginOrNothing(),
                    .Write = Sub(v) rc.SetSelectedDevicesLogin(v),
                    .EnabledWhen = Function() rc.CardsLive,
                    .DisabledReason = Function() Localization.T("Войдите, чтобы увидеть это.")},
                New ListSetting("remote.devices.list", Localization.T("Устройства")) With {
                    .List = list,
                    .MaxRows = 8},
                GroupNoteRow(rc, "remote.devices.note", "devices")}}
    End Function

    Private Shared Function RevokeDeviceCommand(rc As RemoteExchangeContext, one As Func(Of CommandContext, RemoteAdminDeviceRow)) As KitCommand
        Return New KitCommand("remote.devices.revoke", Localization.T("Отозвать устройство.."),
                              Async Function(c As CommandContext) As Task
                                  Dim dev As RemoteAdminDeviceRow = one(c)
                                  Dim login As String = rc.SelectedDevicesLoginOrNothing()
                                  If dev Is Nothing OrElse String.IsNullOrEmpty(login) Then Return
                                  Dim shown As String = If(String.IsNullOrWhiteSpace(dev.DeviceName), dev.DeviceId, dev.DeviceName)
                                  Dim msg As String = String.Join(Environment.NewLine, {
                                      rc.ServerLine(),
                                      Localization.TF("Отозвать устройство «{0}» аккаунта «{1}»?", shown, login),
                                      Localization.T("Чтобы вернуться, ему придётся войти заново.")})
                                  Dim q As QuestionDialog = RemoteDialogs.ConfirmQuestion(
                                      msg, Localization.T("Отозвать"), allowSkip:=True,
                                      skipWhen:=Function() rc.Confirm.IsSkipped(RemoteAdminConfirmKind.DeviceRevoke))
                                  Dim o As DialogOutcome = Await c.Session.ShowAsync(q)
                                  If o Is Nothing OrElse Not o.IsAffirmative Then Return
                                  rc.Confirm.RecordAnswer(RemoteAdminConfirmKind.DeviceRevoke, True, o.OptionChecked)
                                  Dim res As RemoteAdminResult = Await rc.Controller.CallAsync(
                                      Function(ops, token) ops.DeviceRevokeAsync(login, dev.DeviceId, token), isMutation:=True)
                                  If res Is Nothing Then Return
                                  If res.IsDone Then
                                      Await rc.LoadDevicesForCurrentLoginAsync(c.Session.Cancel)
                                      rc.SetGroupNote("devices", rc.NamedMessage(Localization.TF("Устройство «{0}» отозвано.", shown)), True)
                                  ElseIf res.Kind = ExchangeRemoteAdminOutcomeKind.Failed AndAlso res.Code = ExchangeAdminCodes.NotFound Then
                                      Await rc.LoadDevicesForCurrentLoginAsync(c.Session.Cancel)
                                      rc.SetGroupNote("devices", rc.NamedMessage(RemoteAdminWords.DeviceRevokeNotFound()), True)
                                  Else
                                      rc.SetGroupNote("devices", RemoteAdminWords.ForOutcome(res.Outcome, True), False)
                                  End If
                                  Await c.Session.RefreshAsync()
                              End Function) With {
            .Rank = CommandRank.Destructive,
            .Glyph = "action.delete",
            .NeedsSelection = True,
            .SingleSelection = True,
            .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
            .CanRun = Function(c) rc.CardsLive AndAlso one(c) IsNot Nothing AndAlso Not String.IsNullOrEmpty(rc.SelectedDevicesLoginOrNothing())}
    End Function

    Private Shared Function PairingCodeCommand(rc As RemoteExchangeContext) As KitCommand
        Return New KitCommand("remote.devices.pair", Localization.T("Код сопряжения.."),
                              Async Function(c As CommandContext) As Task
                                  Dim login As String = rc.SelectedDevicesLoginOrNothing()
                                  If String.IsNullOrEmpty(login) Then Return
                                  Dim res As RemoteAdminResult(Of RemoteAdminPairingCode) = Await rc.Controller.CallAsync(
                                      Function(ops, token) ops.DevicePairingCodeAsync(login, token), isMutation:=True)
                                  If res Is Nothing Then Return
                                  If Not res.IsDone Then
                                      rc.SetGroupNote("devices", RemoteAdminWords.ForOutcome(res.Outcome, True), False)
                                      Await c.Session.RefreshAsync()
                                      Return
                                  End If
                                  Await c.Session.ShowAsync(RemoteDialogs.PairingCode(login, res.Value.Code, res.Value.ExpiresAt))
                                  rc.SetGroupNote("devices", rc.NamedMessage(Localization.TF("Код привязки для «{0}» показан один раз.", login)), True)
                                  Await c.Session.RefreshAsync()
                              End Function) With {
            .Glyph = "action.secure",
            .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
            .CanRun = Function(c) rc.CardsLive AndAlso Not String.IsNullOrEmpty(rc.SelectedDevicesLoginOrNothing())}
    End Function

    ' ---- Group 8.5: invitations ----------------------------------------------------------------

    Private Shared Function InvitationsGroup(rc As RemoteExchangeContext) As SettingGroup
        Dim one = Function(c As CommandContext) As RemoteAdminInvitationRow
                      If c Is Nothing OrElse c.SelectedRows Is Nothing OrElse c.SelectedRows.Count = 0 Then Return Nothing
                      Return TryCast(c.SelectedRows(0), RemoteAdminInvitationRow)
                  End Function

        Dim list As New ListSpec(Of RemoteAdminInvitationRow)("remote.inv.list",
                                                              Function(r) r.CodeHash,
                                                              Function(ct) Task.FromResult(rc.CachedInvitations())) With {
            .MultiSelect = False,
            .Sizing = ColumnSizing.Computed,
            .Empty = Function() New EmptyState(If(rc.CardsLive, Localization.T("Приглашений нет."), Localization.T("Войдите, чтобы увидеть это."))),
            .Columns = New ListColumn(Of RemoteAdminInvitationRow)() {
                New ListColumn(Of RemoteAdminInvitationRow)("kind", Localization.T("Тип"), Function(r) RemoteExchangeContext.KindWord(r.Kind)) With {
                    .MinWidth = 90, .Required = True},
                New ListColumn(Of RemoteAdminInvitationRow)("login", Localization.T("Для логина"), Function(r) r.ExpectedLogin) With {
                    .MinWidth = 110, .Weight = 1, .Priority = 1, .LtrValue = True},
                New ListColumn(Of RemoteAdminInvitationRow)("created", Localization.T("Создано"), Function(r) r.CreatedAt) With {
                    .MinWidth = 120, .Priority = 2, .LtrValue = True},
                New ListColumn(Of RemoteAdminInvitationRow)("state", Localization.T("Состояние"),
                    Function(r) If(r.Used, Localization.T("Использовано"), Localization.T("Ожидает"))) With {
                    .MinWidth = 90, .Priority = 1}},
            .Commands = New KitCommand() {
                CreateInvitationCommand(rc),
                WithdrawInvitationCommand(rc, one)}}

        Dim refreshCmd As New KitCommand("remote.inv.refresh", Localization.T("Обновить"),
                                         Async Function(c As CommandContext) As Task
                                             Await rc.LoadInvitationsAsync(c.Session.Cancel)
                                             Await c.Session.RefreshAsync()
                                         End Function) With {
            .Glyph = "action.refresh",
            .CanRun = Function(c) rc.CardsLive,
            .DisabledReason = Function(c) Localization.T("Войдите, чтобы увидеть это.")}

        Return New SettingGroup("invitations", Localization.T("Приглашения")) With {
            .InitiallyOpen = rc.FixtureGroupsInitiallyOpen,
            .HeaderCommands = New KitCommand() {refreshCmd},
            .Rows = New SettingBase() {
                LastKnownRow("remote.inv.last", Function() Not rc.CardsLive AndAlso rc.HasInvitationsRows),
                New ListSetting("remote.inv.list", Localization.T("Приглашения")) With {
                    .List = list,
                    .MaxRows = 8},
                GroupNoteRow(rc, "remote.inv.note", "invitations")}}
    End Function

    Private Shared Function CreateInvitationCommand(rc As RemoteExchangeContext) As KitCommand
        Return New KitCommand("remote.inv.create", Localization.T("Создать.."),
                              Async Function(c As CommandContext) As Task
                                  Dim createdPayload As InvitationCreated = Nothing
                                  Dim dlg As EditorDialog = InvitationDialogs.Create(
                                      ServerTarget.Remote,
                                      save:=Async Function(d As DraftValues, ct As CancellationToken) As Task(Of DraftResult)
                                                Dim kind As String = If(d.IsChanged("inv.kind"), d.Get(Of String)("inv.kind"), InvitationDialogs.KindMember)
                                                Dim expected As String = If(d.IsChanged("inv.login"), If(d.Get(Of String)("inv.login"), "").Trim(), "")
                                                Dim res As RemoteAdminResult(Of RemoteAdminInvitationCreated) = Await rc.Controller.CallAsync(
                                                    Function(ops, token) ops.InvitationCreateAsync(kind, expected, token), isMutation:=True)
                                                If res Is Nothing Then Return DraftResult.Applied
                                                If RemoteExchangeContext.IsNameableRefusal(res) Then
                                                    Dim field As String = If(res.Code = ExchangeAdminCodes.BadKind, "inv.kind", "inv.login")
                                                    Return DraftResult.Refused(ExchangeAdminText.Failure(res.Code), field)
                                                End If
                                                If Not res.IsDone Then
                                                    rc.SetGroupNote("invitations", RemoteAdminWords.ForOutcome(res.Outcome, True), False)
                                                    Return DraftResult.Applied
                                                End If
                                                createdPayload = New InvitationCreated(
                                                    New ServerActionResult("", True),
                                                    res.Value.Code,
                                                    res.Value.ConnectionString,
                                                    RemoteExchangeContext.InviteKindWord(kind),
                                                    kind)
                                                Return DraftResult.Applied
                                            End Function)
                                  Await c.Session.ShowAsync(dlg)
                                  If createdPayload IsNot Nothing Then
                                      Await c.Session.ShowAsync(InvitationDialogs.Created(createdPayload))
                                      Await rc.LoadInvitationsAsync(c.Session.Cancel)
                                      rc.SetGroupNote("invitations", rc.NamedMessage(Localization.T("Приглашение создано")), True)
                                  End If
                                  Await c.Session.RefreshAsync()
                              End Function) With {
            .Rank = CommandRank.Primary,
            .Glyph = "action.add",
            .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
            .CanRun = Function(c) rc.CardsLive,
            .DisabledReason = Function(c) Localization.T("Войдите, чтобы увидеть это.")}
    End Function

    Private Shared Function WithdrawInvitationCommand(rc As RemoteExchangeContext, one As Func(Of CommandContext, RemoteAdminInvitationRow)) As KitCommand
        Return New KitCommand("remote.inv.withdraw", Localization.T("Отозвать приглашение.."),
                              Async Function(c As CommandContext) As Task
                                  Dim row As RemoteAdminInvitationRow = one(c)
                                  If row Is Nothing Then Return
                                  Dim msg As String = String.Join(Environment.NewLine, {
                                      rc.ServerLine(),
                                      Localization.TF("Отозвать приглашение ({0}), созданное {1}?",
                                                      RemoteExchangeContext.InviteKindWord(row.Kind), Localization.LtrValue(row.CreatedAt)),
                                      Localization.T("Его больше нельзя будет использовать.")})
                                  Dim q As QuestionDialog = RemoteDialogs.ConfirmQuestion(
                                      msg, Localization.T("Отозвать"), allowSkip:=True,
                                      skipWhen:=Function() rc.Confirm.IsSkipped(RemoteAdminConfirmKind.InvitationWithdraw))
                                  Dim o As DialogOutcome = Await c.Session.ShowAsync(q)
                                  If o Is Nothing OrElse Not o.IsAffirmative Then Return
                                  rc.Confirm.RecordAnswer(RemoteAdminConfirmKind.InvitationWithdraw, True, o.OptionChecked)
                                  Dim res As RemoteAdminResult = Await rc.Controller.CallAsync(
                                      Function(ops, token) ops.InvitationWithdrawAsync(row.CodeHash, token), isMutation:=True)
                                  If res Is Nothing Then Return
                                  If res.IsDone Then
                                      Await rc.LoadInvitationsAsync(c.Session.Cancel)
                                      rc.SetGroupNote("invitations", rc.NamedMessage(Localization.T("Приглашение отозвано.")), True)
                                  Else
                                      rc.SetGroupNote("invitations", RemoteAdminWords.ForOutcome(res.Outcome, True), False)
                                  End If
                                  Await c.Session.RefreshAsync()
                              End Function) With {
            .Rank = CommandRank.Destructive,
            .Glyph = "action.delete",
            .NeedsSelection = True,
            .SingleSelection = True,
            .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
            .CanRun = Function(c) rc.CardsLive AndAlso one(c) IsNot Nothing}
    End Function

    ' ---- Group 8.6: shared-invitation ----------------------------------------------------------

    Private Shared Function SharedInvitationGroup(rc As RemoteExchangeContext) As SettingGroup
        Dim setCmd As New KitCommand("remote.shared.set", Localization.T("Задать пароль.."),
                                     Async Function(c As CommandContext) As Task
                                         Dim curKind As String = If(rc.SharedStatus IsNot Nothing AndAlso
                                                                    String.Equals(rc.SharedStatus.Kind, InvitationDialogs.KindGuest, StringComparison.OrdinalIgnoreCase),
                                                                    InvitationDialogs.KindGuest, InvitationDialogs.KindMember)
                                         Dim changed As Boolean = False
                                         Dim dlg As EditorDialog = InvitationDialogs.SharedCode(
                                             ServerTarget.Remote, curKind, preferTyped:=True,
                                             save:=Async Function(d As DraftValues, ct As CancellationToken) As Task(Of DraftResult)
                                                       Dim kind As String = If(d.IsChanged("shared.kind"), d.Get(Of String)("shared.kind"), curKind)
                                                       Dim plain As String = ""
                                                       Dim refusal As String = ReadCheckedSecret(d, "shared.password", plain)
                                                       If refusal IsNot Nothing Then Return DraftResult.Refused(refusal, "shared.password")
                                                       Dim res As RemoteAdminResult
                                                       Try
                                                           res = Await rc.Controller.CallAsync(
                                                               Function(ops, token) ops.SharedInvitationSetAsync(plain, kind, token), isMutation:=True)
                                                       Finally
                                                           plain = Nothing
                                                       End Try
                                                       If res Is Nothing Then Return DraftResult.Applied
                                                       If RemoteExchangeContext.IsNameableRefusal(res) Then
                                                           Dim field As String = If(res.Code = ExchangeAdminCodes.BadKind, "shared.kind", "shared.password")
                                                           Return DraftResult.Refused(ExchangeAdminText.Failure(res.Code), field)
                                                       End If
                                                       If Not res.IsDone Then
                                                           rc.SetGroupNote("shared-invitation", RemoteAdminWords.ForOutcome(res.Outcome, True), False)
                                                           Return DraftResult.Applied
                                                       End If
                                                       changed = True
                                                       Return DraftResult.Applied
                                                   End Function)
                                         Await c.Session.ShowAsync(dlg)
                                         If changed Then
                                             Await rc.LoadSharedStatusAsync(c.Session.Cancel)
                                             rc.SetGroupNote("shared-invitation", rc.NamedMessage(Localization.T("Общий пароль приглашения установлен.")), True)
                                         End If
                                         Await c.Session.RefreshAsync()
                                     End Function) With {
            .Glyph = "action.change-password",
            .CanRun = Function(c) rc.CardsLive AndAlso rc.SharedStatus IsNot Nothing,
            .DisabledReason = Function(c) Localization.T("Войдите, чтобы увидеть это.")}

        Dim offCmd As New KitCommand("remote.shared.off", Localization.T("Выключить"),
                                     Async Function(c As CommandContext) As Task
                                         Dim msg As String = String.Join(Environment.NewLine, {
                                             rc.ServerLine(),
                                             Localization.T("Отключить общий пароль приглашения? Новые регистрации по нему станут невозможны.")})
                                         Dim q As QuestionDialog = RemoteDialogs.ConfirmQuestion(msg, Localization.T("Выключить"), allowSkip:=False)
                                         Dim o As DialogOutcome = Await c.Session.ShowAsync(q)
                                         If o Is Nothing OrElse Not o.IsAffirmative Then Return
                                         Dim kind As String = If(rc.SharedStatus IsNot Nothing AndAlso
                                                                 String.Equals(rc.SharedStatus.Kind, InvitationDialogs.KindGuest, StringComparison.OrdinalIgnoreCase),
                                                                 InvitationDialogs.KindGuest, InvitationDialogs.KindMember)
                                         Dim res As RemoteAdminResult = Await rc.Controller.CallAsync(
                                             Function(ops, token) ops.SharedInvitationOffAsync(kind, token), isMutation:=True)
                                         If res Is Nothing Then Return
                                         If res.IsDone Then
                                             Await rc.LoadSharedStatusAsync(c.Session.Cancel)
                                             rc.SetGroupNote("shared-invitation", rc.NamedMessage(Localization.T("Общий пароль приглашения выключен.")), True)
                                         Else
                                             rc.SetGroupNote("shared-invitation", RemoteAdminWords.ForOutcome(res.Outcome, True), False)
                                         End If
                                         Await c.Session.RefreshAsync()
                                     End Function) With {
            .Rank = CommandRank.Destructive,
            .Glyph = "action.delete",
            .CanRun = Function(c) rc.CardsLive AndAlso rc.SharedStatus IsNot Nothing AndAlso rc.SharedStatus.Enabled}

        Dim refreshCmd As New KitCommand("remote.shared.refresh", Localization.T("Обновить"),
                                         Async Function(c As CommandContext) As Task
                                             Await rc.LoadSharedStatusAsync(c.Session.Cancel)
                                             Await c.Session.RefreshAsync()
                                         End Function) With {
            .Glyph = "action.refresh",
            .CanRun = Function(c) rc.CardsLive,
            .DisabledReason = Function(c) Localization.T("Войдите, чтобы увидеть это.")}

        Return New SettingGroup("shared-invitation", Localization.T("Общее приглашение")) With {
            .InitiallyOpen = rc.FixtureGroupsInitiallyOpen,
            .HeaderCommands = New KitCommand() {refreshCmd},
            .Rows = New SettingBase() {
                New StateSetting("remote.shared.state", Localization.T("Общее приглашение")) With {
                    .Text = Function() rc.SharedStateText(),
                    .Tone = Function() If(rc.SharedStatus IsNot Nothing AndAlso rc.SharedStatus.Enabled, Tone.Ok, Tone.Neutral)},
                New ActionSetting("remote.shared.actions", "") With {
                    .Commands = New KitCommand() {setCmd, offCmd}},
                GroupNoteRow(rc, "remote.shared.note", "shared-invitation")}}
    End Function

    ' ---- Group 8.7: limits ---------------------------------------------------------------------

    Private Shared Function LimitsGroup(rc As RemoteExchangeContext) As SettingGroup
        Dim editCmd As New KitCommand("remote.limits.edit", Localization.T("Изменить.."),
                                      Async Function(c As CommandContext) As Task
                                          Dim view As RemoteAdminPolicyView = rc.PolicyView
                                          If view Is Nothing Then Return
                                          Dim curLimits As ExchangeAccountLimits = RemoteExchangeContext.ToAccountLimits(view.Defaults)
                                          Dim curMax As Integer? = view.MaxAccounts
                                          Dim changed As Boolean = False
                                          Dim doneLine As String = ""
                                          Dim dlg As EditorDialog = LimitsDialog.Build(
                                              ServerTarget.Remote, "", curLimits,
                                              isServerPolicy:=True, currentMaxAccounts:=curMax,
                                              save:=Async Function(d As DraftValues, ct As CancellationToken) As Task(Of DraftResult)
                                                        Dim typedMax As Integer? = LimitsDialog.ExtractRemoteMaxAccounts(d, curMax)
                                                        Dim typedLimits As RemoteAdminLimits = RemoteExchangeContext.ToRemoteLimits(
                                                            LimitsDialog.ExtractRemoteLimits(d, curLimits))
                                                        Dim sendMax As Integer? = If(typedMax.HasValue AndAlso Not Nullable.Equals(typedMax, curMax), typedMax, Nothing)
                                                        Dim sendLimits As RemoteAdminLimits = RemoteExchangeContext.DiffLimits(typedLimits, view.Defaults)
                                                        If Not sendMax.HasValue AndAlso sendLimits.IsEmpty Then
                                                            doneLine = rc.NamedMessage(Localization.T("Правила сервера не изменились."))
                                                            Return DraftResult.Applied
                                                        End If
                                                        Dim res As RemoteAdminResult(Of RemoteAdminPolicyView) = Await rc.Controller.CallAsync(
                                                            Function(ops, token) ops.PolicySetAsync(sendMax, sendLimits, token), isMutation:=True)
                                                        If res Is Nothing Then Return DraftResult.Applied
                                                        If RemoteExchangeContext.IsNameableRefusal(res) Then
                                                            Return DraftResult.Refused(ExchangeAdminText.Failure(res.Code), "limits.maxaccounts")
                                                        End If
                                                        If Not res.IsDone Then
                                                            rc.SetGroupNote("limits", RemoteAdminWords.ForOutcome(res.Outcome, True), False)
                                                            Return DraftResult.Applied
                                                        End If
                                                        changed = True
                                                        Dim line As String = Localization.T("Правила сервера сохранены.")
                                                        If res.Value IsNot Nothing AndAlso Not res.Value.Persisted Then
                                                            line = line & " " & Localization.T("Изменение действует до перезапуска сервера.")
                                                        End If
                                                        doneLine = rc.NamedMessage(line)
                                                        Return DraftResult.Applied
                                                    End Function)
                                          Await c.Session.ShowAsync(dlg)
                                          If changed Then Await rc.LoadPolicyAsync(c.Session.Cancel)
                                          If doneLine.Length > 0 Then rc.SetGroupNote("limits", doneLine, True)
                                          Await c.Session.RefreshAsync()
                                      End Function) With {
            .Glyph = "action.edit",
            .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
            .CanRun = Function(c) rc.CardsLive AndAlso rc.PolicyView IsNot Nothing}

        Dim list As New ListSpec(Of KeyValuePair(Of String, String))("remote.limits.list",
                                                                     Function(r) r.Key,
                                                                     Function(ct) Task.FromResult(rc.PolicyRows())) With {
            .MultiSelect = False,
            .Sizing = ColumnSizing.Computed,
            .Empty = Function() New EmptyState(Localization.T("Войдите, чтобы увидеть это.")),
            .Columns = New ListColumn(Of KeyValuePair(Of String, String))() {
                New ListColumn(Of KeyValuePair(Of String, String))("item", Localization.T("Параметр"), Function(r) r.Key) With {
                    .MinWidth = 200, .Weight = 2, .Required = True, .Sortable = False},
                New ListColumn(Of KeyValuePair(Of String, String))("value", Localization.T("Значение"), Function(r) r.Value) With {
                    .MinWidth = 100, .Weight = 1, .Required = True, .Sortable = False}},
            .Commands = New KitCommand() {editCmd}}

        Dim refreshCmd As New KitCommand("remote.limits.refresh", Localization.T("Обновить"),
                                         Async Function(c As CommandContext) As Task
                                             Await rc.LoadPolicyAsync(c.Session.Cancel)
                                             Await c.Session.RefreshAsync()
                                         End Function) With {
            .Glyph = "action.refresh",
            .CanRun = Function(c) rc.CardsLive,
            .DisabledReason = Function(c) Localization.T("Войдите, чтобы увидеть это.")}

        Return New SettingGroup("limits", Localization.T("Ограничения и политика")) With {
            .InitiallyOpen = rc.FixtureGroupsInitiallyOpen,
            .HeaderCommands = New KitCommand() {refreshCmd},
            .Rows = New SettingBase() {
                LastKnownRow("remote.limits.last", Function() Not rc.CardsLive AndAlso rc.PolicyView IsNot Nothing),
                New ListSetting("remote.limits.list", Localization.T("Ограничения и политика")) With {
                    .List = list,
                    .MaxRows = 8},
                New InfoSetting("remote.limits.ephemeral", "") With {
                    .Value = Function() Localization.T("Изменение действует до перезапуска сервера."),
                    .Tone = Function() Tone.Warning,
                    .VisibleWhen = Function() rc.PolicyView IsNot Nothing AndAlso Not rc.PolicyView.Persisted},
                GroupNoteRow(rc, "remote.limits.note", "limits")}}
    End Function

    ' ---- Shared helpers ------------------------------------------------------------------------

    Private Shared Function LastKnownRow(id As String, visible As Func(Of Boolean)) As InfoSetting
        Return New InfoSetting(id, "") With {
            .Value = Function() Localization.T("Последнее известное состояние"),
            .Tone = Function() Tone.Info,
            .VisibleWhen = visible}
    End Function

    Private Shared Function GroupNoteRow(rc As RemoteExchangeContext, id As String, groupId As String) As InfoSetting
        Return New InfoSetting(id, "") With {
            .Value = Function() rc.GroupNote(groupId).Text,
            .Tone = Function() If(rc.GroupNote(groupId).Ok, Tone.Ok, Tone.Danger),
            .VisibleWhen = Function() rc.GroupNote(groupId).Text <> ""}
    End Function

    Private Shared Function ReadCheckedSecret(d As DraftValues, rowId As String, ByRef plain As String) As String
        plain = ""
        Dim taken As SecureString = d.TakeSecret(rowId)
        Dim text As String = ExchangeAccountOps.ToPlain(taken)
        Dim verdict As ExchangePasswordPolicy.Verdict = ExchangePasswordPolicy.Check(text)
        If verdict <> ExchangePasswordPolicy.Verdict.Accepted Then
            text = Nothing
            Return ExchangeText.PolicyReason(verdict)
        End If
        plain = text
        Return Nothing
    End Function
End Class
