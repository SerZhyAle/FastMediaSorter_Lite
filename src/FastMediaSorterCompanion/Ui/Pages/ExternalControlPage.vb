Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>Page external-control (ticket FMSWIN-0402, slice 13-I; structure/sm-account.md section 4). Words: ExternalControlWords, shared with the viewer.</summary>
Friend NotInheritable Class ExternalControlPage

    Private Sub New()
    End Sub

    Friend Const WindowId As String = "external-control"
    Private Const LogTail As Integer = 200
    Private Const FullLogTail As Integer = 5000

    Private Shared Function W(key As String) As String
        Return ExternalControlWords.Text(key)
    End Function

    ''' <summary>FMSWIN-0778 (REMOTE-CONTROL 0.21, WINDOW.md section 3): standalone single-page External control window
    ''' (one instance, 720x600 default, 560x480 minimum, Escape and close button close).</summary>
    Friend Shared Function Window(ctx As ManagerPageContext) As WindowSpec
        Return New WindowSpec(WindowId, Function() W(ExternalControlKeys.Name), Function() NavTree.[Single](Node(ctx))) With {
            .Kind = WindowKind.SinglePage,
            .Modal = False,
            .CloseOnEscape = True,
            .DefaultWidth = 720,
            .DefaultHeight = 600,
            .MinWidth = 560,
            .MinHeight = 480,
            .PlacementKey = ExternalControlLauncher.BoundsKey,
            .HelpSurface = "manager-external-control",
            .Searchable = False,
            .FirstPage = WindowId}
    End Function

    Friend Shared Function Node(ctx As ManagerPageContext) As PageNode
        Return New PageNode(WindowId, W(ExternalControlKeys.Name), "action.adjust") With {
            .IdentityInk = "settingsNavResources",
            .Purpose = Localization.T("Ваши устройства присылают этой программе команды; выполняется только то, что вы разрешили."),
            .Part = "exchange-account",
            .HelpId = "share-settings.external-control",
            .Keywords = New String() {Localization.T("команды"), Localization.T("удалённое управление")},
            .Availability = Function() If(ctx.ExchangeGateOpen, Availability.Ready, Availability.Absent),
            .Content = Function() Build(ctx, ctx.ExternalControlPorts())}
    End Function

    Private Shared Function Build(ctx As ManagerPageContext, ports As ExternalControlPorts) As SettingsPage
        Dim accessState As New ExternalControlAccessUiState()
        Dim viewState As ExternalControlViewUiState = If(ports.Controller IsNot Nothing, ExternalControlPanel.CreateViewState(ports), Nothing)
        Dim whoOpen As Boolean = False
        Dim entries As Func(Of IReadOnlyList(Of ExternalControlEntry)) =
            Function() If(ports.Entries Is Nothing, Array.Empty(Of ExternalControlEntry)(), ports.Entries.Invoke())
        Dim listening As Func(Of Boolean) = Function() (ports.Switch IsNot Nothing AndAlso ports.Switch.IsOn) OrElse
                                                       ExternalControlPanel.IsPersonalLinked(ports)

        Dim choice As Func(Of ExternalControlStateChoice) = Function() StateOf(ports, entries())
        Dim toAccount As Func(Of CommandContext, Task) =
            Function(c)
                c.Session.OpenWindow("share-main", "exchange-account")
                Return Task.CompletedTask
            End Function
        Dim hasUsableAccount As Func(Of Boolean) =
            Function() entries().Any(
                Function(e) e IsNot Nothing AndAlso
                            (e.Transport = RemoteControlTransportKind.Drive OrElse
                             (e.Transport = RemoteControlTransportKind.Server AndAlso
                              Not (e.IsGuest IsNot Nothing AndAlso e.IsGuest.Invoke()) AndAlso
                              Not (e.NeedsSignIn IsNot Nothing AndAlso e.NeedsSignIn.Invoke()))))
        Dim readVerbs As Func(Of IReadOnlyList(Of RemoteControlVerbInfo)) =
            Function() If(ports.Verbs Is Nothing, Array.Empty(Of RemoteControlVerbInfo)(), ports.Verbs.Invoke())

        Dim isPersonalMode As Func(Of Boolean) =
            Function() ports.AccessMode IsNot Nothing AndAlso ports.AccessMode.Mode = RemoteControlAccessMode.Personal

        Dim deviceGrp As SettingGroup = DeviceGroup(ports, entries, choice, toAccount,
            Sub()
                whoOpen = True
                ExternalControlPanel.SwitchToThisDevice(ports, viewState)
            End Sub,
            elevated:=Not ctx.IsFixture AndAlso SingleInstanceProtocol.IsProcessElevated())
        Dim waitingGrp As SettingGroup = WaitingGroup(ports)
        Dim controllersGrp As SettingGroup = ControllersGroup(ports, accessState, listening, Function() whoOpen)
        Dim verbsGrp As SettingGroup = ExternalControlPanel.BuildAcceptedVerbsGroup(ports, readVerbs,
            Localization.T("Команды, которые другое устройство может попросить выполнить. Что из них разрешено, выбирается выше."))
        Dim recentGrp As SettingGroup = RecentGroup(ports)

        ' FMSWIN-1488: External control stays a separate window that links to the dedicated "My devices" page.
        Dim groups As New List(Of SettingGroup) From {MyDevicesSection.LinkToDevicesGroup(ctx)}
        If ports.AccessMode IsNot Nothing Then
            waitingGrp.VisibleWhen = Function() Not isPersonalMode()
        End If
        If ports.Controller IsNot Nothing Then
            Dim isThisDevice As Func(Of Boolean) = Function() viewState.ActiveView = ExternalControlView.ThisDevice
            deviceGrp.VisibleWhen = isThisDevice
            controllersGrp.VisibleWhen = Function() isThisDevice() AndAlso Not isPersonalMode()
            verbsGrp.VisibleWhen = Function() isThisDevice() AndAlso readVerbs().Count > 0
            recentGrp.VisibleWhen = isThisDevice

            groups.Add(ExternalControlPanel.BuildViewSwitcherGroup(ports, viewState, choice))
            groups.Add(waitingGrp)
            groups.Add(ExternalControlPanel.BuildC1Group(ports, viewState, hasUsableAccount, supportsDrive:=True,
                openExchange:=New KitCommand(ExternalControlElementIds.C1OpenExchange, W(ExternalControlKeys.OpenExchange), toAccount) With {
                    .Glyph = "nav.forward"}))
            groups.Add(ExternalControlPanel.BuildC2Group(ports, viewState))
            groups.Add(ExternalControlPanel.BuildDisallowedGroup(ports, viewState))
            groups.Add(ExternalControlPanel.BuildC3Group(ports, viewState))
            groups.Add(deviceGrp)
            groups.Add(controllersGrp)
            groups.Add(verbsGrp)
            groups.Add(recentGrp)
        Else
            If ports.AccessMode IsNot Nothing Then
                controllersGrp.VisibleWhen = Function() Not isPersonalMode()
            End If
            groups.Add(deviceGrp)
            groups.Add(waitingGrp)
            groups.Add(controllersGrp)
            groups.Add(verbsGrp)
            groups.Add(recentGrp)
        End If

        Return New SettingsPage With {
            .ShowRowCounts = False,
            .RefreshEvery = TimeSpan.FromSeconds(3),
            .Subscribe = Function(changed) Subscribe(ctx, ports, accessState, viewState, changed),
            .Commands = New KitCommand() {
                New KitCommand(ExternalControlKeys.Close, W(ExternalControlKeys.Close),
                    Function(c)
                        c.Session.CloseWindow(Nothing)
                        Return Task.CompletedTask
                    End Function) With {.Glyph = "action.cancel"}},
            .Groups = groups.ToArray()}
    End Function

    ''' <summary>Switch, pending list and agent: the events today's two surfaces follow (ExternalControlForm.vb:209-210).</summary>
    Private Shared Function Subscribe(ctx As ManagerPageContext, ports As ExternalControlPorts, accessState As ExternalControlAccessUiState,
                                      viewState As ExternalControlViewUiState, changed As Action) As IDisposable
        If changed Is Nothing Then Return Nothing
        Dim dispatcher As System.Windows.Threading.Dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher
        Dim post As Action = Sub() dispatcher.BeginInvoke(changed)
        If accessState IsNot Nothing Then accessState.RequestRefresh = post
        If viewState IsNot Nothing Then viewState.RequestRefresh = post
        Dim onSwitch As EventHandler = Sub(s, e) post()
        Dim onAccessMode As EventHandler = Sub(s, e) post()
        Dim onPending As EventHandler = Sub(s, e) post()
        Dim onController As EventHandler = Sub(s, e) post()
        If ports.Switch IsNot Nothing Then AddHandler ports.Switch.Changed, onSwitch
        If ports.AccessMode IsNot Nothing Then AddHandler ports.AccessMode.Changed, onAccessMode
        If ports.Pending IsNot Nothing Then AddHandler ports.Pending.Changed, onPending
        If ports.Controller IsNot Nothing Then AddHandler ports.Controller.Changed, onController
        Dim account As IDisposable = ctx.SubscribeAccount(changed)
        Dim circle As IDisposable = ctx.SubscribeCircle(post)
        Dim mode As IDisposable = ctx.SubscribeAccessMode(post)
        Dim drive As IDisposable = If(ctx.IsFixture, Nothing, DriveChannelHosts.SubscribeChanged(Sub(s, e) post()))
        Return New Unsubscribe(Sub()
                                   If accessState IsNot Nothing Then accessState.RequestRefresh = Nothing
                                   If viewState IsNot Nothing Then viewState.RequestRefresh = Nothing
                                   If ports.Switch IsNot Nothing Then RemoveHandler ports.Switch.Changed, onSwitch
                                   If ports.AccessMode IsNot Nothing Then RemoveHandler ports.AccessMode.Changed, onAccessMode
                                   If ports.Pending IsNot Nothing Then RemoveHandler ports.Pending.Changed, onPending
                                   If ports.Controller IsNot Nothing Then RemoveHandler ports.Controller.Changed, onController
                                   account?.Dispose()
                                   circle?.Dispose()
                                   mode?.Dispose()
                                   drive?.Dispose()
                               End Sub)
    End Function

    Private NotInheritable Class Unsubscribe
        Implements IDisposable
        Private _undo As Action
        Friend Sub New(undo As Action)
            _undo = undo
        End Sub
        Public Sub Dispose() Implements IDisposable.Dispose
            Interlocked.Exchange(_undo, Nothing)?.Invoke()
        End Sub
    End Class

    ' ---- T1 ec-device -------------------------------------------------------------------------------------

    Private Shared Function EntryOf(list As IReadOnlyList(Of ExternalControlEntry), transport As RemoteControlTransportKind) As ExternalControlEntry
        If list Is Nothing Then Return Nothing
        For Each e As ExternalControlEntry In list
            If e IsNot Nothing AndAlso e.Transport = transport Then Return e
        Next
        Return Nothing
    End Function

    Private Shared Function StateOf(ports As ExternalControlPorts, list As IReadOnlyList(Of ExternalControlEntry)) As ExternalControlStateChoice
        Dim serverCount As Integer = 0
        Dim serverNeedsSignIn As Boolean = False
        Dim serverLive As Boolean = False
        Dim driveConfigured As Boolean = False
        Dim driveActive As Boolean = False
        For Each e As ExternalControlEntry In list
            If e Is Nothing Then Continue For
            Dim needs As Boolean = e.NeedsSignIn IsNot Nothing AndAlso e.NeedsSignIn.Invoke()
            Dim live As Boolean = e.HasLiveStream IsNot Nothing AndAlso e.HasLiveStream.Invoke()
            If e.Transport = RemoteControlTransportKind.Drive Then
                driveConfigured = True
                If live Then driveActive = True
            Else
                serverCount += 1
                If needs Then serverNeedsSignIn = True
                If live Then serverLive = True
            End If
        Next
        Return ExternalControlModel.ChooseState((ports.Switch IsNot Nothing AndAlso ports.Switch.IsOn) OrElse ExternalControlPanel.IsPersonalLinked(ports),
                                                serverCount, serverNeedsSignIn, serverLive,
                                                driveConfigured, driveActive, supportsDrive:=True)
    End Function

    Private Shared Function DeviceGroup(ports As ExternalControlPorts, entries As Func(Of IReadOnlyList(Of ExternalControlEntry)),
                                        choice As Func(Of ExternalControlStateChoice),
                                        toAccount As Func(Of CommandContext, Task),
                                        Optional onTurnedOn As Action = Nothing,
                                        Optional elevated As Boolean = False) As SettingGroup
        Dim signIn As New KitCommand(ExternalControlKeys.SignIn, W(ExternalControlKeys.SignIn), toAccount) With {.Glyph = "nav.forward"}
        Dim openExchange As New KitCommand(ExternalControlKeys.OpenExchange, W(ExternalControlKeys.OpenExchange), toAccount) With {.Glyph = "nav.forward"}
        Dim isLinked As Func(Of Boolean) = Function() ExternalControlPanel.IsPersonalLinked(ports)

        Return New SettingGroup(ExternalControlKeys.T1, W(ExternalControlKeys.T1)) With {
            .InitiallyOpen = True,
            .Summary = Function() W(choice().StateKey),
            .Rows = New SettingBase() {
                New BoolSetting(ExternalControlKeys.Switch, W(ExternalControlKeys.Switch)) With {
                    .Key = ExchangeCommandSwitchNames.ShareManager,
                    .Description = W(ExternalControlKeys.SwitchNote),
                    .Read = Function() ports.Switch.IsOn,
                    .Write = Sub(v)
                                 If ports.Switch.SetByPerson(v) Then
                                     If v AndAlso onTurnedOn IsNot Nothing Then onTurnedOn()
                                 Else
                                     SaveFailed()
                                 End If
                             End Sub,
                    .DefaultValue = Function() False,
                    .VisibleWhen = Function() Not isLinked()},
                ExternalControlPanel.PersonalModeRow(isLinked, Nothing)},
            .DynamicRows = Function() DeviceDynamicRows(choice(), entries(), signIn, openExchange, elevated)}
    End Function

    Private Shared Function DeviceDynamicRows(c As ExternalControlStateChoice,
                                              list As IReadOnlyList(Of ExternalControlEntry),
                                              signIn As KitCommand,
                                              openExchange As KitCommand,
                                              elevated As Boolean) As SettingBase()
        Dim rows As New List(Of SettingBase) From {
            New InfoSetting(c.StateKey, String.Empty) With {
                .Value = Function() W(c.StateKey),
                .Tone = Function() ExternalControlPanel.StateTone(c.State),
                .Command = StateActionOf(c, signIn, openExchange)}}
        ' FMSWIN-1321: the switch and the grants save, the refusal of an elevated program stays - say it where they are set.
        If elevated Then
            rows.Add(New InfoSetting("ec-elevated", String.Empty) With {
                .Value = Function() ShareManagerSetupCli.ElevationWarning(),
                .Tone = Function() Tone.Warning})
        End If
        Dim serverEntry As ExternalControlEntry = EntryOf(list, RemoteControlTransportKind.Server)
        If serverEntry IsNot Nothing Then
            rows.Add(New InfoSetting("ec-server", Localization.T("Сервер обмена")) With {
                .Description = Localization.T("Команды приходят через этот сервер."),
                .Value = Function() If(serverEntry.DisplayName, ""),
                .IsData = True})
        End If
        If EntryOf(list, RemoteControlTransportKind.Drive) IsNot Nothing Then
            rows.Add(New InfoSetting("ec-drive", DriveChannelText.PageTitle()) With {
                .Description = Localization.T("Команды приходят через Google Drive."),
                .Value = Function() DriveChannelText.PageTitle(),
                .IsData = True})
        End If
        Return rows.ToArray()
    End Function

    Private Shared Function StateActionOf(c As ExternalControlStateChoice, signIn As KitCommand, openExchange As KitCommand) As KitCommand
        Select Case c.State
            Case ExternalControlState.NoServer : Return openExchange
            Case ExternalControlState.SignIn : Return signIn
            Case Else : Return Nothing
        End Select
    End Function

    Private Shared Sub SaveFailed()
        AppFileLogger.WriteLine("External control page: a setting change was not saved.")
    End Sub

    ' ---- T2 t2 --------------------------------------------------------------------------------------------

    Private Shared Function WaitingGroup(ports As ExternalControlPorts) As SettingGroup
        Return New SettingGroup(ExternalControlKeys.T2, W(ExternalControlKeys.T2)) With {
            .Description = Localization.T("Запросы с других устройств. Без ответа запрос отклоняется."),
            .HideWhenEmpty = True,
            .OpenWhen = Function() If(ports.Pending IsNot Nothing AndAlso ports.Pending.Snapshot().Count > 0, CType(True, Boolean?), Nothing),
            .DynamicRows = Function() If(ports.Pending Is Nothing,
                                         Array.Empty(Of SettingBase)(),
                                         ports.Pending.Snapshot().Select(Function(r) RequestRow(ports, r)).ToArray())}
    End Function

    Private Shared Function RequestRow(ports As ExternalControlPorts, r As ExternalControlPendingRequest) As SettingBase
        Dim k As String = ExternalControlRowIds.Device("q", r.Id)
        Dim lines As New List(Of String)
        If Not String.IsNullOrEmpty(r.Detail) Then lines.Add(r.Detail)
        If Not String.IsNullOrEmpty(r.Kind) Then lines.Add(ExternalControlWords.TextF(ExternalControlKeys.PromptKind, r.Kind))
        Dim answer As Func(Of Boolean, Func(Of CommandContext, Task)) =
            Function(allow) Function(c)
                                Try
                                    ports.Pending.Answer(r.Id, allow)
                                Catch ex As InvalidOperationException
                                    AppFileLogger.WriteLine("External control page: answer failed: " & ex.GetType().Name)
                                End Try
                                Return c.Session.RefreshAsync()
                            End Function
        Return New ActionSetting("t2-" & k, r.Title) With {
            .Description = String.Join(Environment.NewLine, lines),
            .Commands = New KitCommand() {
                New KitCommand(ExternalControlKeys.Allow, If(String.IsNullOrEmpty(r.AllowLabel), W(ExternalControlKeys.Allow), r.AllowLabel), answer(True)) With {.Glyph = "action.confirm"},
                New KitCommand(ExternalControlKeys.Decline, W(ExternalControlKeys.Decline), answer(False)) With {.Glyph = "action.cancel"}}}
    End Function

    ' ---- T3 t3 --------------------------------------------------------------------------------------------

    Private Shared Function ControllersGroup(ports As ExternalControlPorts, accessState As ExternalControlAccessUiState,
                                             listening As Func(Of Boolean),
                                             Optional isWhoOpen As Func(Of Boolean) = Nothing) As SettingGroup
        Return New SettingGroup(ExternalControlKeys.T3, W(ExternalControlKeys.T3)) With {
            .InitiallyOpen = True,
            .OpenWhen = Function() If(isWhoOpen IsNot Nothing AndAlso isWhoOpen(), CType(True, Boolean?), Nothing),
            .Description = Localization.T("Отметьте устройства своей учётной записи, которым можно присылать команды, и выберите, что именно им можно."),
            .DynamicRows = Function() ExternalControlAccessTable.BuildRows(ports, accessState, Function() ExternalControlAccessTable.Capture(ports),
                                                                           listening(), supportsDrive:=True, resnap:=Nothing)}
    End Function

    ' ---- T4 t4 is ExternalControlPanel.BuildAcceptedVerbsGroup --------------------------------------------

    ' ---- T5 t5 --------------------------------------------------------------------------------------------

    Private Shared Function LogSpec(ports As ExternalControlPorts, id As String, tail As Integer, maximum As Integer) As ListSpec(Of LogRow)
        Return New ListSpec(Of LogRow)(id, Function(r) r.Key,
            Function(ct) Task.Run(Function() LogRow.Read(ports, tail, maximum), ct)) With {
            .Columns = New ListColumn(Of LogRow)() {
                New ListColumn(Of LogRow)("time", Localization.T("Время"),
                    Function(r) r.Line.Time.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)) With {
                    .LtrValue = True, .MinWidth = 130, .Weight = 1, .Required = True, .Sortable = False},
                New ListColumn(Of LogRow)("device", Localization.T("Устройство"), Function(r) r.Who) With {
                    .Weight = 2, .MinWidth = 130, .Required = True, .Sortable = False},
                New ListColumn(Of LogRow)("program", Localization.T("Программа"), Function(r) r.Program) With {
                    .Weight = 2, .MinWidth = 120, .Trim = ColumnTrim.End, .Sortable = False},
                New ListColumn(Of LogRow)("request", Localization.T("Запрос"),
                    Function(r) If(String.IsNullOrEmpty(r.Line.Verb), "", If(ports.VerbSummary(r.Line.Verb), r.Line.Verb))) With {
                    .Weight = 3, .MinWidth = 160, .Priority = 1, .Sortable = False},
                New ListColumn(Of LogRow)("result", Localization.T("Результат"),
                    Function(r) ExternalControlWords.OutcomeWord(r.Line.Outcome)) With {
                    .Weight = 1, .MinWidth = 110, .Required = True, .Sortable = False, .Tone = Function(r) OutcomeTone(r.Line.Outcome)}},
            .Empty = Function() New EmptyState(W(ExternalControlKeys.T5Empty)) With {.AutomationId = ExternalControlKeys.T5Empty}}
    End Function

    Private Shared Function OutcomeTone(token As String) As Tone
        Select Case token
            Case ExternalControlKeys.OutcomeDone, ExternalControlKeys.OutcomeAccepted : Return Tone.Ok
            Case ExternalControlKeys.OutcomeFailed, ExternalControlKeys.OutcomeSealedFailed : Return Tone.Danger
            Case Else : Return Tone.Warning
        End Select
    End Function

    Private Shared Function RecentGroup(ports As ExternalControlPorts) As SettingGroup
        Return New SettingGroup(ExternalControlKeys.T5, W(ExternalControlKeys.T5)) With {
            .InitiallyOpen = True,
            .Description = Localization.T("Что просили другие устройства и что программа ответила. Здесь последние записи; журнал целиком открывается кнопкой ниже."),
            .Rows = New SettingBase() {
                New ListSetting("t5-list", W(ExternalControlKeys.T5)) With {
                    .List = LogSpec(ports, "t5-list-spec", LogTail, ExternalControlModel.RecentLineLimit), .MaxRows = 10}},
            .Commands = New KitCommand() {
                New KitCommand(ExternalControlKeys.OpenLog, W(ExternalControlKeys.OpenLog),
                    Function(c) c.Session.ShowAsync(LogDialog(ports))) With {.Glyph = "nav.forward"}}}
    End Function

    ' ---- D1 and D3 (Friend Shared: AccountDialogScenes builds them) ---------------------------------------

    Friend Shared Function AlwaysQuestion(deviceName As String) As QuestionDialog
        Return ExternalControlDialogs.AlwaysQuestion(deviceName)
    End Function

    ''' <summary>D3 of structure 7.10: the whole log, newest first, read off the UI thread by the table's Load.</summary>
    Friend Shared Function LogDialog(ports As ExternalControlPorts) As ReportDialog
        Dim spec = LogSpec(ports, "dlg-ec-log-table", FullLogTail, Integer.MaxValue)
        Return New ReportDialog("dlg-ec-log", W(ExternalControlKeys.T5),
                                Localization.T("Каждый запрос от другого устройства и то, чем он закончился. Новые сверху.")) With {
            .Width = DialogWidth.Wide,
            .HelpSurface = "manager-external-control-log",
            .Table = spec,
            .CopyText = Function() String.Join(Environment.NewLine,
                ExternalControlModel.RecentLines(If(ports.ReadLog(FullLogTail), Array.Empty(Of String)()),
                                                 ExternalControlWords.LineWords(ports.VerbSummary), Integer.MaxValue))}
    End Function

End Class

''' <summary>One parsed log line and its stable key (ExternalControlLogRow.Key, 13-C3).</summary>
Friend NotInheritable Class LogRow
    Friend ReadOnly Line As ExternalControlLogLine
    Friend ReadOnly Key As String
    Friend ReadOnly Who As String
    Friend ReadOnly Program As String
    Private Sub New(line As ExternalControlLogLine, key As String, who As String, program As String)
        Me.Line = line : Me.Key = key : Me.Who = who : Me.Program = program
    End Sub

    ''' <summary>Newest first by the line's own time, then the later-written first; at most maximum rows; a line not
    ''' in the log's shape is skipped (the rules of ExternalControlModel.RecentLines, :380-396).</summary>
    Friend Shared Function Read(ports As ExternalControlPorts, tail As Integer, maximum As Integer) As IReadOnlyList(Of LogRow)
        Dim raw As IReadOnlyList(Of String) = If(ports.ReadLog(tail), Array.Empty(Of String)())
        Dim programs As IReadOnlyDictionary(Of String, String) = ExternalControlPorts.DeviceProgramsById(ports)
        Dim parsed = raw.
            Select(Function(text, i) (Line:=ExternalControlModel.ParseLogLine(text), Index:=i)).
            Where(Function(p) p.Line IsNot Nothing).
            OrderByDescending(Function(p) p.Line.Time).ThenByDescending(Function(p) p.Index).
            Take(maximum).ToList()
        Dim seen As New Dictionary(Of Long, Integer)
        Dim rows As New List(Of LogRow)
        For Each p In parsed
            Dim ticks As Long = p.Line.Time.UtcTicks
            Dim n As Integer = 0
            seen.TryGetValue(ticks, n)
            seen(ticks) = n + 1
            Dim program As String = String.Empty
            If p.Line.Verified AndAlso Not String.IsNullOrEmpty(p.Line.DeviceId) Then
                programs.TryGetValue(p.Line.DeviceId, program)
            End If
            rows.Add(New LogRow(p.Line, ExternalControlLogRow.Key(p.Line, n), ExternalControlModel.LogWho(p.Line), If(program, String.Empty)))
        Next
        Return rows
    End Function
End Class
