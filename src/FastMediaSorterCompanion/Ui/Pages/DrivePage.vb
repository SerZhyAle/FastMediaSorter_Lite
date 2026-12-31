Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Globalization
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>Page drive (ticket FMSWIN-0469, spec 13 slice 13-J1; structure/sm-account.md section 5).
''' Reading the model makes no network request.</summary>
Friend NotInheritable Class DrivePage

    Private Sub New()
    End Sub

    Friend Const HelpId As String = "share-settings.drive"

    Friend Shared Function Node(ctx As ManagerPageContext) As PageNode
        Return New PageNode("drive", DriveChannelText.PageTitle(), "source.cloud") With {
            .IdentityInk = "settingsNavViewing",
            .Purpose = DriveChannelText.PageDescription(),
            .Part = "exchange-account",
            .HelpId = HelpId,
            .Keywords = New String() {"Google", Localization.T("облако")},
            .Availability = Function() If(ctx.ExchangeGateOpen, Availability.Ready, Availability.Absent),
            .Content = Function() Build(ctx)}
    End Function

    Private Shared Function SignedIn(m As DrivePageModel) As Boolean
        Dim s As DriveChannelState = m.State
        Return s = DriveChannelState.SignedIn OrElse s = DriveChannelState.Unavailable
    End Function

    Private Shared Function Build(ctx As ManagerPageContext) As SettingsPage
        Dim m As DrivePageModel = ctx.Drive
        Return New SettingsPage With {
            .ShowRowCounts = False,
            .Subscribe = Function(changed) ctx.SubscribeDrive(changed),
            .Groups = New SettingGroup() {AccountGroup(ctx, m), DeviceGroup(m)}}
    End Function

    ' ---- group account ------------------------------------------------------------------------------------

    Private Shared Function AccountGroup(ctx As ManagerPageContext, m As DrivePageModel) As SettingGroup
        Dim cancel As New KitCommand("drv-cancel", DriveChannelText.CancelButton(),
            Function(c)
                m.CancelSignIn()
                Return c.Session.RefreshAsync()
            End Function) With {
            .Glyph = "action.cancel",
            .Availability = Function() If(m.State = DriveChannelState.SigningIn, Availability.Ready, Availability.Absent)}
        Dim signIn As New KitCommand("drv-signin", DriveChannelText.SignInButton(),
            Async Function(c)
                Await m.SignInAsync()
                ctx.DriveSignInChanged()
                Await c.Session.RefreshAsync()
            End Function) With {
            .Glyph = "action.confirm", .Rank = CommandRank.Primary,
            .Availability = Function()
                                Dim s As DriveChannelState = m.State
                                Return If(s = DriveChannelState.NotConfigured OrElse s = DriveChannelState.SignedOut,
                                          Availability.Ready, Availability.Absent)
                            End Function,
            .DisabledReason = Function(c) If(m.IsConfigured, Nothing,
                                             DriveChannelText.StateDetail(DriveChannelState.NotConfigured, m.LastFailure))}

        Return New SettingGroup("account", DriveChannelText.AccountGroupTitle()) With {
            .InitiallyOpen = True,
            .Rows = New SettingBase() {
                New StateSetting("drv-state", Localization.T("Связь с Google Drive")) With {
                    .Text = Function() DriveChannelText.StateLine(m.State),
                    .State = Function() StateOf(m, signIn),
                    .Busy = Function() m.State = DriveChannelState.SigningIn OrElse m.State = DriveChannelState.SigningOut,
                    .Command = cancel},
                New InfoSetting("drv-detail", Localization.T("Подробности")) With {
                    .Value = Function() Detail(m),
                    .VisibleWhen = Function() Detail(m).Length > 0},
                New InfoSetting("drv-result", Localization.T("Итог последней операции")) With {
                    .Value = Function() m.ResultText(),
                    .Tone = Function() Tone.Warning,
                    .VisibleWhen = Function() Not String.IsNullOrEmpty(m.ResultText())},
                New InfoSetting("drv-access", Localization.T("Что нужно для входа")) With {.Value = Function() DriveChannelText.AccessNote()},
                New InfoSetting("drv-scope", Localization.T("Что видит приложение")) With {.Value = Function() DriveChannelText.ScopeNote()},
                New InfoSetting("drv-privacy", Localization.T("Где хранятся данные")) With {.Value = Function() DriveChannelText.PrivacyNote()},
                New ActionSetting("drv-portal", Localization.T("Облачные хранилища (портал)")) With {
                    .Commands = New KitCommand() {
                        New KitCommand("drv-portal-open", Localization.T("Открыть портал"),
                            Function(c)
                                ctx.OpenBrowser(ShareLinks.ExchangePortalUrl("clouds"))
                                Return Task.CompletedTask
                            End Function) With {.Glyph = "nav.open-external"}}}},
            .Commands = New KitCommand() {
                signIn,
                New KitCommand("drv-signout", DriveChannelText.SignOutButton(),
                    Async Function(c)
                        Await m.SignOutAsync()
                        ctx.DriveSignInChanged()
                        Await c.Session.RefreshAsync()
                    End Function) With {
                    .Glyph = "system.network-off",
                    .Availability = Function() If(SignedIn(m), Availability.Ready, Availability.Absent),
                    .Confirm = Function(c) SignOutQuestion()},
                New KitCommand("drv-help", DriveChannelText.HelpLink(),
                    Function(c)
                        ctx.OpenDriveHelp(HelpId)
                        Return Task.CompletedTask
                    End Function) With {.Glyph = "app.help"}}}
    End Function

    Private Shared Function Detail(m As DrivePageModel) As String
        Return If(DriveChannelText.StateDetail(m.State, m.LastFailure, m.HasReachedDrive), "")
    End Function

    ''' <summary>Structure 5.2, row drv-state. State and failure are read once: the channel changes them on its own thread,
    ''' and the sentence of a state read later may be empty, which a reason never is (FMSWIN-0779).</summary>
    Private Shared Function StateOf(m As DrivePageModel, signIn As KitCommand) As Availability
        Dim state As DriveChannelState = m.State
        Dim failure As ExchangeDriveFailure = m.LastFailure
        Select Case state
            Case DriveChannelState.NotConfigured : Return Availability.Restricted(DriveChannelText.StateDetail(state, failure))
            Case DriveChannelState.SignedOut
                Dim why As String = DriveChannelText.StateDetail(state, failure)
                Return If(failure = ExchangeDriveFailure.SignedOut, Availability.Broken(why, signIn), Availability.Off(why, signIn))
            Case DriveChannelState.Unavailable : Return Availability.Broken(DriveChannelText.FailureDetail(failure), Nothing)
            Case Else : Return Availability.Ready
        End Select
    End Function

    ' ---- group device -------------------------------------------------------------------------------------

    Private Shared Function DeviceGroup(m As DrivePageModel) As SettingGroup
        Dim resolved As Func(Of Boolean) = Function() SignedIn(m) AndAlso Not String.IsNullOrEmpty(m.DeviceId)
        Dim queue As New ListSpec(Of DriveQueueRow)("drv-queue-list", Function(r) r.Packet.FolderId,
            Function(ct) Task.FromResult(m.QueueRows())) With {
            .Columns = New ListColumn(Of DriveQueueRow)() {
                New ListColumn(Of DriveQueueRow)("state", DriveChannelText.QueueColumnState(),
                    Function(r) DriveChannelText.QueueRoleWord(r.Role)) With {.Weight = 2, .MinWidth = 120, .Sortable = False},
                New ListColumn(Of DriveQueueRow)("kind", DriveChannelText.QueueColumnKind(),
                    Function(r) DriveChannelText.QueueKindWord(If(r.Packet.Manifest Is Nothing, ExchangeDrivePayloadKind.Unknown, r.Packet.Manifest.PayloadKind))) With {
                    .Weight = 1, .MinWidth = 80, .Sortable = False},
                New ListColumn(Of DriveQueueRow)("device", DriveChannelText.QueueColumnDevice(),
                    Function(r) If(r.Packet.Manifest Is Nothing, "", DriveChannelText.QueuePeer(r.Role, r.Packet.Manifest, AddressOf m.ProgramForDevice))) With {
                    .Weight = 3, .MinWidth = 180, .Trim = ColumnTrim.End, .Required = True, .Sortable = False},
                New ListColumn(Of DriveQueueRow)("size", DriveChannelText.QueueColumnSize(),
                    Function(r) ByteSizeText.Format(r.Packet.DriveBytes)) With {
                    .Weight = 1, .MinWidth = 80, .Align = ColumnAlign.End, .LtrValue = True, .Sortable = False},
                New ListColumn(Of DriveQueueRow)("created", DriveChannelText.QueueColumnCreated(),
                    Function(r) If(r.Packet.HasManifestCreatedAt,
                                   r.Packet.ManifestCreatedAt.ToLocalTime().ToString("g", CultureInfo.CurrentCulture), "-")) With {
                    .Weight = 1, .MinWidth = 130, .LtrValue = True, .Sortable = False}},
            .Empty = Function() New EmptyState(DriveChannelText.QueueState(m.State, m.LastFailure, m.QueueView)),
            .Commands = New KitCommand() {
                New KitCommand("drv-queue-delete", DriveChannelText.QueueDeleteButton(),
                    Async Function(c As CommandContext) As Task
                        If c.SelectedRows Is Nothing OrElse c.SelectedRows.Count = 0 Then Return
                        Dim row As DriveQueueRow = TryCast(c.SelectedRows(0), DriveQueueRow)
                        If row Is Nothing Then Return
                        Dim said As String = Await m.DeleteAsync(row, c.Session.Cancel)
                        If said IsNot Nothing Then c.Session.Notify(said, Tone.Danger)
                        Await c.Session.RefreshAsync()
                    End Function) With {
                    .Glyph = "action.remove", .Rank = CommandRank.Destructive,
                    .Place = CommandPlace.Bar Or CommandPlace.RowMenu, .Shortcut = "Delete",
                    .NeedsSelection = True, .SingleSelection = True,
                    .DisabledReason = Function(c) If(m.Deleting, Localization.T("Идёт другая операция. Дождитесь её окончания."), Nothing),
                    .Confirm = Function(c) QueueDeleteQuestion()}}}

        Return New SettingGroup("device", DriveChannelText.DeviceGroupTitle()) With {
            .InitiallyOpen = SignedIn(m),
            .Rows = New SettingBase() {
                New InfoSetting("drv-device-name", Localization.T("Имя этого ПК в Google Drive")) With {
                    .Description = Localization.T("Под этим именем другие ваши устройства видят этот ПК."),
                    .Value = Function() If(String.IsNullOrEmpty(m.DeviceName), "-", ExternalControlModel.DeviceWithProgram(m.DeviceName, ExternalControlWords.ProgramDisplayName("fms-windows"))),
                    .VisibleWhen = resolved},
                New InfoSetting("drv-device-id", Localization.T("Идентификатор")) With {
                    .Value = Function() Cut8(m.DeviceId), .IsData = True,
                    .VisibleWhen = resolved},
                New ListSetting("drv-queue", DriveChannelText.QueueGroupTitle()) With {
                    .Description = DriveChannelText.QueueNote(),
                    .List = queue, .MaxRows = 8},
                New InfoSetting("drv-queue-extra", Localization.T("Не показано в списке")) With {
                    .Value = Function() Extras(m),
                    .VisibleWhen = Function() SignedIn(m) AndAlso Extras(m).Length > 0}}}
    End Function

    Private Shared Function Extras(m As DrivePageModel) As String
        Dim v As DriveQueueView = m.QueueView
        Return If(v Is Nothing, "", If(DriveChannelText.QueueExtras(v), ""))
    End Function

    Private Shared Function Cut8(id As String) As String
        If String.IsNullOrEmpty(id) Then Return "-"
        Return If(id.Length <= 8, id, id.Substring(0, 8) & "..")
    End Function

    ' ---- D1 factories -------------------------------------------------------------------------------------

    Friend Shared Function SignOutQuestion() As QuestionDialog
        Return ExchangeAccountPage.Destructive("dlg-drv-signout", DriveChannelText.SignOutButton(),
                                               DriveChannelText.SignOutQuestion(), DriveChannelText.SignOutButton())
    End Function

    Friend Shared Function QueueDeleteQuestion() As QuestionDialog
        Return ExchangeAccountPage.Destructive("dlg-drv-queue-delete", DriveChannelText.QueueDeleteButton(),
                                               DriveChannelText.QueueDeleteQuestion(), DriveChannelText.QueueDeleteButton())
    End Function

End Class
