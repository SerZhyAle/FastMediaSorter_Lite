Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Runtime.CompilerServices
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>Page exchange-publishing (ticket FMSWIN-0402, slice 13-G; structure/sm-account.md section 2).</summary>
Friend NotInheritable Class PublishingPage

    Private Sub New()
    End Sub

    Friend Shared Function Node(ctx As ManagerPageContext) As PageNode
        Return New PageNode("exchange-publishing", Localization.T("Публикация"), "feature.publishing") With {
            .IdentityInk = "settingsNavRecipients",
            .Purpose = Localization.T("Какие папки открыты в учётной записи обмена и кто может открыть их снаружи."),
            .Part = "exchange-account",
            .HelpId = "share-settings.exchange-publishing",
            .Keywords = New String() {Localization.T("публикация"), Localization.T("ссылка"), Localization.T("гость"),
                                      "WinSCP", "FileZilla", "fmscfg"},
            .Availability = Function() If(Drawn(ctx), Availability.Ready, Availability.Absent),
            .Content = Function() Build(ctx)}
    End Function

    ''' <summary>S-SM 2.1 node 7: account configured, Sharing installed, server features on.</summary>
    Private Shared Function Drawn(ctx As ManagerPageContext) As Boolean
        Dim s As ExchangeDeviceStatus = ctx.AccountStatus()
        Dim sharing As Boolean = If(ctx.Parts IsNot Nothing, ctx.HasPart("sharing"), InstallComponentSelection.Current.Sharing)
        Dim serverOn As Boolean = If(ctx.ReadServerFeatures IsNot Nothing, ctx.ServerFeaturesOn, ServerFeatures.IsEnabled())
        Return ctx.ExchangeGateOpen AndAlso s IsNot Nothing AndAlso s.Configured AndAlso sharing AndAlso serverOn
    End Function

    Private Shared Function Build(ctx As ManagerPageContext) As SettingsPage
        Dim p As ExchangePublishingPageModel = ctx.Publishing
        Return New SettingsPage With {
            .ShowRowCounts = False,
            .Subscribe = Function(changed) ctx.SubscribePublishing(changed),
            .Groups = New SettingGroup() {PublishingGroup(ctx, p), OutsideGroup(ctx, p), GuestsGroup(ctx)}}
    End Function

    Private Shared Function Online(ctx As ManagerPageContext) As Boolean
        Dim s As ExchangeDeviceStatus = ctx.AccountStatus()
        Return s IsNot Nothing AndAlso s.State = ExchangeAgentState.Online
    End Function

    Private Shared Function Gate() As Func(Of CommandContext, String)
        Return Function(c) If(OutwardAccessFeatures.IsOffered(), Nothing, OutwardAccessFeatures.Reason())
    End Function

    Private Shared Function Selected(c As CommandContext) As ExchangePublishRow
        Return If(c.SelectedRows.Count = 1, DirectCast(c.SelectedRows(0), ExchangePublishRow), Nothing)
    End Function

    Private Shared Function HasLink(c As CommandContext) As Boolean
        Dim r As ExchangePublishRow = Selected(c)
        Return r IsNot Nothing AndAlso r.HasLink
    End Function

    ' ---- group publishing ---------------------------------------------------------------------------------

    Private Shared Function PublishingGroup(ctx As ManagerPageContext, p As ExchangePublishingPageModel) As SettingGroup
        Dim m As Func(Of ExchangePublishModel) = Function() p.Model()
        Dim shares As New ListSpec(Of ExchangePublishRow)("px-shares-list", Function(r) r.Name,
            Function(ct) Task.FromResult(p.Shares())) With {
            .Columns = New ListColumn(Of ExchangePublishRow)() {
                New ListColumn(Of ExchangePublishRow)("name", ExchangePublishText.ColumnFolder(), Function(r) r.DisplayName) With {
                    .Required = True, .Weight = 2, .MinWidth = 140, .Sortable = False},
                New ListColumn(Of ExchangePublishRow)("state", Localization.T("Состояние"),
                    Function(r) ExchangePublishText.RowState(r)) With {
                    .Weight = 3, .MinWidth = 160, .MaxLines = 2, .Trim = ColumnTrim.Wrap, .Sortable = False,
                    .Tone = Function(r) RowTone(r)}}}

        Return New SettingGroup("publishing", ExchangePublishText.GroupTitle()) With {
            .InitiallyOpen = True,
            .Description = Localization.T("Включите публикацию, и устройства вашей учётной записи смогут открывать общие папки этого компьютера через сервер обмена."),
            .Rows = New SettingBase() {
                New BoolSetting("px-publish", ExchangePublishText.PublishLabel()) With {
                    .Description = ExchangePublishText.PublishNote(),
                    .Read = Function() p.PublishShares(),
                    .Write = Sub(v) InBackground(p.SetPublishSharesAsync(v, CancellationToken.None)),
                    .VisibleWhen = Function() m().ShowPublishToggle},
                New StateSetting("px-state", Localization.T("Состояние публикации")) With {
                    .Text = Function() m().StateLine,
                    .State = Function() PublishState(m()),
                    .Tone = Function() PublishTone(m()),
                    .Busy = Function() m().Phase = ExchangePublishPhase.Applying,
                    .VisibleWhen = Function() m().ShowPersonalSummary OrElse m().PublishChecked OrElse m().Phase <> ExchangePublishPhase.Off},
                New BoolSetting("px-third", ExchangePublishText.ThirdPartyLabel()) With {
                    .Description = ExchangePublishText.ThirdPartyNote(),
                    .Read = Function() p.ThirdPartyPort(),
                    .Write = Sub(v) InBackground(p.SetThirdPartyPortAsync(v, CancellationToken.None)),
                    .VisibleWhen = Function() m().ShowThirdParty},
                New InfoSetting("px-endpoint", Localization.T("Адрес для WinSCP и FileZilla")) With {
                    .Value = Function() If(p.Endpoint().Length > 0, Localization.LtrValue(p.Endpoint()), ExchangePublishText.ThirdPartyWaiting()),
                    .IsData = True,
                    .VisibleWhen = Function() m().ShowEndpoint,
                    .Command = New KitCommand("px-copy-endpoint", ExchangePublishText.CopyEndpointButton(),
                        Function(c)
                            If p.CopyEndpoint() Then c.Session.Notify(ExchangePublishText.EndpointCopied(), Tone.Ok)
                            Return Task.CompletedTask
                        End Function) With {
                        .Glyph = "action.copy",
                        .Availability = Function() If(p.Endpoint().Length > 0, Availability.Ready, Availability.Absent)}},
                New ListSetting("px-shares", Localization.T("Папки")) With {
                    .Description = Localization.T("Папки, которые видны в учётной записи, и что с ними сейчас."),
                    .List = shares,
                    .MaxRows = 8,
                    .VisibleWhen = Function() m().ShowShares}},
            .Commands = New KitCommand() {
                New KitCommand("px-change-offered", Localization.T("Изменить список.."),
                    Function(c)
                        ctx.OpenOfferedFolders(c.Session)
                        Return Task.CompletedTask
                    End Function) With {
                    .Glyph = "action.edit",
                    .Visible = Function() m().ShowPersonalSummary},
                New KitCommand("px-publish-now", Localization.T("Опубликовать сейчас"),
                    Async Function(c)
                        Dim text As String = Await p.ApplyNowAsync(c.Session.Cancel)
                        c.Session.Notify(text)
                        Await c.Session.RefreshAsync()
                    End Function) With {
                    .Glyph = "action.upload",
                    .Rank = CommandRank.Primary,
                    .Visible = Function() m().ShowPublishToggle,
                    .DisabledReason = Function(c)
                                          If Not p.PublishShares() AndAlso Not p.HasExplicitPublishedFolders() Then Return Localization.T("Включите публикацию переключателем ниже.")
                                          If Not Online(ctx) Then Return Localization.T("Нет связи с сервером обмена.")
                                          Return Nothing
                                      End Function},
                New KitCommand("px-add-resource", Localization.T("Добавить ресурс для публикации.."),
                    Async Function(c)
                        c.Session.Navigate("folders", Nothing)
                        Await ResourceParamsDialog.OpenAsync(c.Session, ctx, Nothing, ResourceParamsMode.Add)
                    End Function) With {
                    .Glyph = "action.add",
                    .Availability = Function() If(ctx.ExchangeGateOpen, Availability.Ready, Availability.Absent)}}}
    End Function

    ''' <summary>ValueSetting.Write is an Action (KIT_API 2.5): the apply runs on, the publisher's Changed event
    ''' refreshes the page with the outcome, and a fault is logged by type name, never by its text.</summary>
    Private Shared Sub InBackground(work As Task)
        work.ContinueWith(Sub(t) AppFileLogger.WriteLine("Publishing page: apply failed: " & t.Exception.GetBaseException().GetType().Name),
                          TaskContinuationOptions.OnlyOnFaulted)
    End Sub

    Private Shared Function RowTone(r As ExchangePublishRow) As Tone
        Select Case r.State
            Case ExchangePublishState.Published : Return Tone.Ok
            Case ExchangePublishState.Refused : Return Tone.Danger
            Case Else : Return Tone.Warning
        End Select
    End Function

    ''' <summary>The state of the row from ONE read of the model: the producer works on its own thread, so a second read may
    ''' answer something else than the first. A wait is no fault and carries no reason (FMSWIN-0779).</summary>
    Friend Shared Function PublishState(m As ExchangePublishModel) As Availability
        Select Case m.Phase
            Case ExchangePublishPhase.Off : Return Availability.Off(Localization.T("Публикация выключена."), Nothing)
            Case ExchangePublishPhase.Blocked : Return Availability.Broken(m.StateLine, Nothing)
            Case Else : Return Availability.Ready
        End Select
    End Function

    ''' <summary>The green mark waits for the producer's answer.</summary>
    Friend Shared Function PublishTone(m As ExchangePublishModel) As Tone
        Select Case m.Phase
            Case ExchangePublishPhase.Published : Return Tone.Ok
            Case ExchangePublishPhase.Blocked : Return Tone.Danger
            Case Else : Return Tone.Neutral
        End Select
    End Function

    ' ---- group outside ------------------------------------------------------------------------------------

    Private Shared Function OutsideGroup(ctx As ManagerPageContext, p As ExchangePublishingPageModel) As SettingGroup
        Dim links As New ListSpec(Of ExchangePublishRow)("ou-links-list", Function(r) r.Name,
            Function(ct) Task.FromResult(p.LinkableShares())) With {
            .Columns = New ListColumn(Of ExchangePublishRow)() {
                New ListColumn(Of ExchangePublishRow)("name", ExchangePublishText.ColumnFolder(), Function(r) r.DisplayName) With {
                    .Required = True, .Weight = 2, .Sortable = False},
                New ListColumn(Of ExchangePublishRow)("link", ExchangePublishText.ColumnLink(),
                    Function(r) If(r.HasLink, ExchangePublishText.LinkCreatedCell(), Localization.T("не создана"))) With {
                    .Weight = 1, .MinWidth = 100, .Sortable = False,
                    .Tone = Function(r) If(r.HasLink, Tone.Ok, Tone.Neutral)}},
            .Empty = Function() New EmptyState(Localization.T("Нет опубликованных папок.")) With {
                .Detail = Localization.T("Включите публикацию и дождитесь, когда папка появится в списке.")},
            .Commands = LinkCommands(ctx, p)}

        Return New SettingGroup("outside", Localization.T("Доступ извне")) With {
            .InitiallyOpen = True,
            .Description = Localization.T("Ссылка на папку работает без учётной записи. Её открывает любой, у кого есть код или файл ссылки."),
            .OpenWhen = Function() If(OutwardAccessFeatures.IsOffered(), CType(Nothing, Boolean?), False),
            .Rows = New SettingBase() {
                New StateSetting("ou-state", Localization.T("Ссылки на папки")) With {
                    .Text = Function() If(OutwardAccessFeatures.IsOffered(), Localization.T("Ссылки можно создавать."),
                                          Localization.T("Создание и показ ссылок закрыты.")),
                    .State = Function() If(OutwardAccessFeatures.IsOffered(), Availability.Ready,
                                           Availability.Off(OutwardAccessFeatures.Reason(), Nothing))},
                New InfoSetting("ou-note", Localization.T("Что делает ссылка")) With {
                    .Value = Function() ExchangePublishText.LinkNote()},
                New ListSetting("ou-links", Localization.T("Ссылки")) With {
                    .Description = Localization.T("Выберите папку и создайте, покажите, замените или удалите её ссылку."),
                    .List = links,
                    .MaxRows = 8,
                    .VisibleWhen = Function() p.Model().ShowShares}}}
    End Function

    Private Shared Function LinkCommands(ctx As ManagerPageContext, p As ExchangePublishingPageModel) As KitCommand()
        Return New KitCommand() {
            New KitCommand("px-link-create", ExchangePublishText.CreateLinkButton(),
                Function(c)
                    Dim r As ExchangePublishRow = Selected(c)
                    If r Is Nothing Then Return Task.CompletedTask
                    Return CreateOrChangeAsync(c, ctx, p, r.Name, hasLink:=False)
                End Function) With {
                .Glyph = "action.add", .Rank = CommandRank.Primary, .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
                .NeedsSelection = True, .SingleSelection = True, .DisabledReason = Gate(),
                .CanRun = Function(c) Not HasLink(c)},
            New KitCommand("px-link-show", Localization.T("Показать код и QR.."),
                Function(c)
                    Dim r As ExchangePublishRow = Selected(c)
                    If r Is Nothing Then Return Task.CompletedTask
                    Return ShowLinkAsync(c, ctx, r.Name)
                End Function) With {
                .Glyph = "action.share", .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
                .NeedsSelection = True, .SingleSelection = True, .DisabledReason = Gate(),
                .CanRun = Function(c) HasLink(c)},
            New KitCommand("px-link-save", ExchangePublishText.SaveFileButton(),
                Async Function(c)
                    Dim r As ExchangePublishRow = Selected(c)
                    If r Is Nothing Then Return
                    Dim h As LinkHandOver = LinkHandOverModel.Build(ctx.Agent()?.Publisher, Await ctx.LinkWorkerStatusAsync(), r.Name, requireCode:=False)
                    If h Is Nothing Then
                        c.Session.Notify(ExchangePublishText.NoQr(), Tone.Warning)
                        Return
                    End If
                    If h.FingerprintInvalid Then
                        c.Session.Notify(Localization.T("Отпечаток ключа сервера неверен. Перезапустите общий доступ и повторите попытку."), Tone.Warning)
                    End If
                    If h.FileContent.Length = 0 Then
                        c.Session.Notify(ExchangePublishText.FileNotSaved(), Tone.Warning)
                        Return
                    End If
                    Dim said As String = Await ctx.SaveLinkFileAsync(c.Session, h.FileName, h.FileContent)
                    If said IsNot Nothing Then c.Session.Notify(said)
                End Function) With {
                .Glyph = "action.save", .Place = CommandPlace.More Or CommandPlace.RowMenu,
                .NeedsSelection = True, .SingleSelection = True, .DisabledReason = Gate(),
                .CanRun = Function(c) HasLink(c)},
            New KitCommand("px-link-password", Localization.T("Сменить пароль ссылки.."),
                Function(c)
                    Dim r As ExchangePublishRow = Selected(c)
                    If r Is Nothing Then Return Task.CompletedTask
                    Return CreateOrChangeAsync(c, ctx, p, r.Name, hasLink:=True)
                End Function) With {
                .Glyph = "action.edit", .Place = CommandPlace.More Or CommandPlace.RowMenu,
                .NeedsSelection = True, .SingleSelection = True, .DisabledReason = Gate(),
                .CanRun = Function(c) HasLink(c)},
            New KitCommand("px-link-new", ExchangePublishText.NewLinkButton(),
                Function(c) LinkActAsync(c, p, ExchangePublishingPageModel.LinkAct.Rotate)) With {
                .Glyph = "action.refresh", .Rank = CommandRank.Destructive, .Place = CommandPlace.More Or CommandPlace.RowMenu,
                .NeedsSelection = True, .SingleSelection = True, .DisabledReason = Gate(),
                .CanRun = Function(c) HasLink(c),
                .Confirm = Function(c)
                               Dim r As ExchangePublishRow = Selected(c)
                               Return If(r Is Nothing, Nothing, LinkNewQuestion(r.Name))
                           End Function},
            New KitCommand("px-link-remove", ExchangePublishText.RemoveLinkButton(),
                Function(c) LinkActAsync(c, p, ExchangePublishingPageModel.LinkAct.Remove)) With {
                .Glyph = "action.remove", .Rank = CommandRank.Destructive, .Place = CommandPlace.More Or CommandPlace.RowMenu,
                .NeedsSelection = True, .SingleSelection = True,
                .CanRun = Function(c) HasLink(c),
                .Confirm = Function(c)
                               Dim r As ExchangePublishRow = Selected(c)
                               Return If(r Is Nothing, Nothing, LinkRemoveQuestion(r.Name))
                           End Function}}
    End Function

    Private Shared Async Function CreateOrChangeAsync(c As CommandContext, ctx As ManagerPageContext,
                                                      p As ExchangePublishingPageModel, name As String, hasLink As Boolean) As Task
        Dim generated As New StrongBox(Of String)()
        Dim answer = Await c.Session.ShowAsync(LinkDialogs.Create(p, name, hasLink, generated))
        If Not answer.IsAffirmative Then Return
        c.Session.Notify(If(hasLink, Localization.TF("Пароль ссылки для «{0}» сменён.", name),
                                     ExchangePublishText.LinkCreated(name)), Tone.Ok)
        If generated.Value IsNot Nothing Then
            Dim held As String = generated.Value
            Try
                Await c.Session.ShowAsync(LinkDialogs.LinkPassword(name, Function() held))
            Finally
                held = String.Empty
                generated.Value = Nothing
            End Try
        End If
        If Not hasLink Then Await ShowLinkAsync(c, ctx, name)
        Await c.Session.RefreshAsync()
    End Function

    Private Shared Async Function ShowLinkAsync(c As CommandContext, ctx As ManagerPageContext, name As String) As Task
        Dim h As LinkHandOver = LinkHandOverModel.Build(ctx.Agent()?.Publisher, Await ctx.LinkWorkerStatusAsync(), name)
        If h Is Nothing Then
            c.Session.Notify(ExchangePublishText.NoQr(), Tone.Warning)
            Return
        End If
        If h.FingerprintInvalid Then
            c.Session.Notify(Localization.T("Отпечаток ключа сервера неверен. Перезапустите общий доступ и повторите попытку."), Tone.Warning)
        End If
        Await c.Session.ShowAsync(LinkDialogs.Link(h, name))
    End Function

    Private Shared Async Function LinkActAsync(c As CommandContext, p As ExchangePublishingPageModel,
                                               act As ExchangePublishingPageModel.LinkAct) As Task
        Dim r As ExchangePublishRow = Selected(c)
        If r Is Nothing Then Return
        Dim text As String = Await p.LinkActAsync(act, r.Name, c.Session.Cancel)
        If text.Length > 0 Then c.Session.Notify(text)
        Await c.Session.RefreshAsync()
    End Function

    ' ---- group guests -------------------------------------------------------------------------------------

    ''' <summary>The two draft rows of the group live in memory for the visit (structure 2.6: no key).</summary>
    Private NotInheritable Class GuestDraft
        Friend Target As String
        Friend Login As String = ""
    End Class

    Private Shared Function GuestsGroup(ctx As ManagerPageContext) As SettingGroup
        Dim draft As New GuestDraft()
        Dim targets As Func(Of IReadOnlyList(Of ChoiceTarget)) =
            Function() GuestGrantModel.Targets(ctx.AccountDirectory(), If(ctx.AccountStatus()?.DeviceId, ""),
                                               OutwardAccessFeatures.IsOffered())
        Dim chosen As Func(Of ChoiceTarget) =
            Function() targets().FirstOrDefault(Function(t) String.Equals(t.Id, draft.Target, StringComparison.Ordinal))
        Dim ready As Func(Of CommandContext, String) =
            Function(c)
                If chosen() Is Nothing OrElse draft.Login.Trim().Length = 0 Then
                    Return Localization.T("Выберите ресурс и укажите гостевой аккаунт.")
                End If
                Return Nothing
            End Function

        Dim invitations As New ListSpec(Of ExchangeAdminInvitation)("gu-invitations-list", Function(i) i.CodeHash,
            Function(ct) ctx.ListGuestInvitationsAsync(ct)) With {
            .Columns = New ListColumn(Of ExchangeAdminInvitation)() {
                New ListColumn(Of ExchangeAdminInvitation)("kind", Localization.T("Тип"), Function(i) Localization.T("гость")) With {.MinWidth = 70},
                New ListColumn(Of ExchangeAdminInvitation)("created", Localization.T("Создано"), Function(i) i.CreatedAt) With {
                    .Weight = 2, .MinWidth = 130, .LtrValue = True},
                New ListColumn(Of ExchangeAdminInvitation)("used", Localization.T("Использовано"),
                    Function(i) If(i.Used, Localization.T("Да"), Localization.T("Нет"))) With {.MinWidth = 100}},
            .DefaultSort = "created",
            .DefaultSortDescending = True,
            .Commands = New KitCommand() {
                New KitCommand("gu-invite", Localization.T("Создать гостевое приглашение.."),
                    Async Function(c)
                        If Not OutwardAccessFeatures.IsOffered() Then
                            c.Session.Notify(OutwardAccessFeatures.Reason(), Tone.Warning)
                            Return
                        End If
                        Dim rep As ExchangeAdminReply = Await ExchangeAdmin.CreateInvitationAsync("guest", c.Session.Cancel)
                        Dim created As ExchangeAdminInvitationCreated = If(rep.Ok, ExchangeAdminParser.InvitationCreated(rep.DataJson), Nothing)
                        If created Is Nothing OrElse String.IsNullOrEmpty(created.Code) Then
                            c.Session.Notify(Localization.T("Не удалось создать приглашение на сервере."), Tone.Danger)
                            Return
                        End If
                        c.Session.Notify(Localization.T("Гостевое приглашение создано."), Tone.Ok)
                        Await ctx.ShowGuestInvitationAsync(c.Session, created.Code)
                        Await c.Session.RefreshAsync()
                    End Function) With {.Glyph = "action.add", .DisabledReason = Gate()},
                New KitCommand("gu-invite-withdraw", Localization.T("Отозвать выбранное"),
                    Async Function(c)
                        If c.SelectedRows.Count = 0 Then Return
                        Dim i As ExchangeAdminInvitation = DirectCast(c.SelectedRows(0), ExchangeAdminInvitation)
                        Dim rep As ExchangeAdminReply = Await ExchangeAdmin.WithdrawInvitationAsync(i.CodeHash, c.Session.Cancel)
                        c.Session.Notify(If(rep.Ok, Localization.T("Приглашение отозвано."), Localization.T("Не удалось отозвать приглашение.")),
                                         If(rep.Ok, Tone.Ok, Tone.Danger))
                        Await c.Session.RefreshAsync()
                    End Function) With {
                    .Glyph = "action.remove", .Rank = CommandRank.Destructive, .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
                    .NeedsSelection = True, .SingleSelection = True,
                    .Confirm = Function(c) GuestWithdrawQuestion()}}}
        invitations.Empty = Function() New EmptyState(Localization.T("Гостевых приглашений нет.")) With {.Command = invitations.Commands(0)}

        Return New SettingGroup("guests", Localization.T("Гостевой доступ")) With {
            .InitiallyOpen = True,
            .Description = Localization.T("Гость входит под своим логином и видит только то, что вы ему дали."),
            .OpenWhen = Function() If(OutwardAccessFeatures.IsOffered(), CType(Nothing, Boolean?), False),
            .Rows = New SettingBase() {
                New StateSetting("gu-reason", Localization.T("Гостевой доступ к папкам")) With {
                    .State = Function() If(OutwardAccessFeatures.IsOffered(), Availability.Ready,
                                           Availability.Off(OutwardAccessFeatures.Reason(), Nothing))},
                New ChoiceSetting("gu-target", Localization.T("Ресурс")) With {
                    .Description = Localization.T("Что открывается гостю: папка или трансляция этого компьютера."),
                    .Choices = Function() targets().Select(Function(t) New ChoiceItem(t.Id, t.Caption)).ToArray(),
                    .Read = Function()
                                Dim list As IReadOnlyList(Of ChoiceTarget) = targets()
                                If draft.Target Is Nothing OrElse Not list.Any(Function(t) String.Equals(t.Id, draft.Target, StringComparison.Ordinal)) Then
                                    draft.Target = list.FirstOrDefault()?.Id
                                End If
                                Return draft.Target
                            End Function,
                    .Write = Sub(v) draft.Target = v,
                    .Availability = Function() If(targets().Count > 0, Availability.Ready,
                                                  Availability.Off(Localization.T("Нет ресурсов и трансляций этого компьютера."), Nothing))},
                New TextSetting("gu-login", Localization.T("Гостевой аккаунт")) With {
                    .Description = Localization.T("Логин гостя на сервере обмена."),
                    .MaxLength = 128,
                    .Read = Function() draft.Login,
                    .Write = Sub(v) draft.Login = If(v, "")},
                New ListSetting("gu-invitations", Localization.T("Гостевые приглашения")) With {
                    .Description = Localization.T("Приглашения гостей, созданные на сервере этого компьютера."),
                    .List = invitations,
                    .MaxRows = 6,
                    .Part = "exchange-server",
                    .VisibleWhen = Function() ctx.LocalServerInstalled},
                New InfoSetting("gu-invite-note", Localization.T("Приглашение гостя")) With {
                    .Value = Function() Localization.T("Приглашение создаётся на сервере обмена этого компьютера и показывается один раз."),
                    .Part = "exchange-server",
                    .VisibleWhen = Function() ctx.LocalServerInstalled}},
            .Commands = New KitCommand() {
                New KitCommand("gu-grant", Localization.T("Предоставить доступ"),
                    Function(c) GrantAsync(c, ctx, chosen(), draft.Login, remove:=False)) With {
                    .Glyph = "action.confirm", .DisabledReason = ready},
                New KitCommand("gu-grant-remove", Localization.T("Отозвать"),
                    Function(c) GrantAsync(c, ctx, chosen(), draft.Login, remove:=True)) With {
                    .Glyph = "action.remove", .Rank = CommandRank.Destructive, .DisabledReason = ready,
                    .Confirm = Function(c) GuestRevokeQuestion(draft.Login.Trim())}}}
    End Function

    Private Shared Async Function GrantAsync(c As CommandContext, ctx As ManagerPageContext, target As ChoiceTarget,
                                             login As String, remove As Boolean) As Task
        Dim agent As ExchangeDeviceAgent = ctx.Agent()
        If agent Is Nothing OrElse target Is Nothing Then Return
        c.Session.Notify(Await GuestGrantModel.SendAsync(agent, login.Trim(), target, remove, c.Session.Cancel))
    End Function

    ' ---- D1 factories (Friend Shared: AccountDialogScenes builds them) -----------------------------------

    Friend Shared Function LinkNewQuestion(name As String) As QuestionDialog
        Return ExchangeAccountPage.Destructive("dlg-link-new", Localization.T("Новая ссылка"),
                                               ExchangePublishText.RotateQuestion(name), Localization.T("Заменить ссылку"))
    End Function

    Friend Shared Function LinkRemoveQuestion(name As String) As QuestionDialog
        Return ExchangeAccountPage.Destructive("dlg-link-remove", ExchangePublishText.RemoveLinkButton(),
                                               ExchangePublishText.RemoveQuestion(name), ExchangePublishText.RemoveLinkButton())
    End Function

    Friend Shared Function GuestRevokeQuestion(login As String) As QuestionDialog
        Dim q As QuestionDialog = ExchangeAccountPage.Destructive("dlg-guest-revoke", Localization.T("Отозвать гостевой доступ"),
                                                                  Localization.TF("Отозвать гостевой доступ для «{0}»?", login),
                                                                  Localization.T("Отозвать"))
        q.Detail = Localization.T("Гость больше не увидит выбранный ресурс.")
        Return q
    End Function

    Friend Shared Function GuestWithdrawQuestion() As QuestionDialog
        Return ExchangeAccountPage.Destructive("dlg-guest-withdraw", Localization.T("Отозвать приглашение"),
                                               Localization.T("Отозвать это гостевое приглашение?"), Localization.T("Отозвать"))
    End Function

End Class

''' <summary>Raised when the local server did not answer the guest invitations list.</summary>
Friend NotInheritable Class ExchangeAdminUnavailableException
    Inherits Exception
    Friend Sub New()
        MyBase.New(Localization.T("Не удалось получить список приглашений. Сервер этого компьютера не отвечает."))
    End Sub
End Class
