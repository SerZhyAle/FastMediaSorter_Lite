#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>Page `external-control` (20-E2, structure/v-settings-a.md section 10): union of the old remote-control
''' group, ExternalControlForm and ExternalControlLogForm. Words come from ExternalControlWords.</summary>
Friend NotInheritable Class ExternalControlPage

    Private Sub New()
    End Sub

    Friend Const WindowId As String = "external-control"
    Private Const PlacementKey As String = "ExternalControl_Bounds"
    Private Const FullLogTail As Integer = 5000

    Private Shared Function W(key As String) As String
        Return ExternalControlWords.Text(key)
    End Function

    ''' <summary>FMSWIN-0778 (REMOTE-CONTROL 0.21, WINDOW.md section 3): standalone single-page External control window
    ''' (one instance, 720x600 default, 560x480 minimum, Escape and close button close).</summary>
    Friend Shared Function Window(ctx As ViewerPageContext) As WindowSpec
        Return New WindowSpec(WindowId, Function() W(ExternalControlKeys.Name), Function() NavTree.[Single](Node(ctx))) With {
            .Kind = WindowKind.SinglePage,
            .Modal = False,
            .CloseOnEscape = True,
            .DefaultWidth = 720,
            .DefaultHeight = 600,
            .MinWidth = 560,
            .MinHeight = 480,
            .PlacementKey = PlacementKey,
            .HelpSurface = "viewer-external-control",
            .Searchable = False,
            .FirstPage = WindowId}
    End Function

    Friend Shared Function Node(ctx As ViewerPageContext) As PageNode
        Return New PageNode(WindowId, W(ExternalControlKeys.Name), "action.adjust") With {
            .IdentityInk = "settingsNavResources",
            .Purpose = Localization.T("Ваши другие устройства присылают этой программе команды; выполняется только то, что вы разрешили."),
            .HelpId = "settings.external-control",
            .Content = Function() Build(ctx, ctx.Host.CreateExternalControlPorts())}
    End Function

    Private NotInheritable Class PageSnapshot
        Friend SwitchOn As Boolean
        Friend PersonalLinked As Boolean
        Friend Entries As IReadOnlyList(Of ExternalControlEntry) = Array.Empty(Of ExternalControlEntry)()
        Friend EntryControllers As New Dictionary(Of String, IReadOnlyList(Of ExternalControlController))(StringComparer.Ordinal)
        Friend EntrySettings As New Dictionary(Of String, RemoteControlSettings)(StringComparer.Ordinal)
        Friend AnyNeedsSignIn As Boolean
        Friend AnyLiveStream As Boolean
        Friend Verbs As IReadOnlyList(Of RemoteControlVerbInfo) = Array.Empty(Of RemoteControlVerbInfo)()
        Friend Pending As IReadOnlyList(Of ExternalControlPendingRequest) = Array.Empty(Of ExternalControlPendingRequest)()
    End Class

    Friend Shared Function Build(ctx As ViewerPageContext, ports As ExternalControlPorts,
                                 Optional backend As IDevicesPageBackend = Nothing) As SettingsPage
        Dim devicesBackend As IDevicesPageBackend = If(backend, ctx.Host.CreateDevicesBackend())
        Dim whoOpen As Boolean = False
        Dim accessState As New ExternalControlAccessUiState()
        Dim snap As PageSnapshot = CaptureSnapshot(ports)

        Dim readSnap As Func(Of PageSnapshot) = Function() snap
        Dim refreshSnap As Func(Of CancellationToken, Task) =
            Function(ct As CancellationToken)
                Return Task.Run(Sub()
                                    snap = CaptureSnapshot(ports)
                                End Sub, ct)
            End Function

        Dim viewState As ExternalControlViewUiState = If(ports.Controller IsNot Nothing, ExternalControlPanel.CreateViewState(ports), Nothing)
        Dim setSwitch As Action(Of Boolean) =
            Sub(v As Boolean)
                If ports.Switch IsNot Nothing AndAlso ports.Switch.SetByPerson(v) Then
                    If v Then
                        whoOpen = True
                        ExternalControlPanel.SwitchToThisDevice(ports, viewState)
                    End If
                    snap = CaptureSnapshot(ports)
                Else
                    SaveFailed()
                End If
            End Sub

        Dim choice As Func(Of ExternalControlStateChoice) =
            Function()
                Dim s As PageSnapshot = readSnap()
                Dim switchNow As Boolean = If(ports.Switch IsNot Nothing, ports.Switch.IsOn, s.SwitchOn)
                Return ExternalControlModel.ChooseState(switchNow OrElse s.PersonalLinked, s.Entries.Count, s.AnyNeedsSignIn, s.AnyLiveStream)
            End Function
        Dim toDevices As Func(Of CommandContext, Task) =
            Function(c)
                ctx.Host.OpenDevicesSettings()
                Return Task.CompletedTask
            End Function
        Dim devicesAvailable As Func(Of Availability) =
            Function() If(ctx.Host.IsExchangeEnabled(), Availability.Ready, Availability.Absent)
        Dim hasUsableAccount As Func(Of Boolean) =
            Function() readSnap().Entries.Any(
                Function(e) e IsNot Nothing AndAlso
                            Not (e.IsGuest IsNot Nothing AndAlso e.IsGuest.Invoke()) AndAlso
                            Not (e.NeedsSignIn IsNot Nothing AndAlso e.NeedsSignIn.Invoke()))

        Dim isPersonalMode As Func(Of Boolean) =
            Function() ports.AccessMode IsNot Nothing AndAlso ports.AccessMode.Mode = RemoteControlAccessMode.Personal

        Dim deviceGroup As SettingGroup = BuildDeviceGroup(ctx, ports, choice, toDevices, devicesAvailable, setSwitch,
                                                           Function() readSnap().PersonalLinked)
        Dim waitingGrp As SettingGroup = WaitingGroup(ports, isPersonalMode)
        Dim controllersGroup As SettingGroup = BuildControllersGroup(ports, accessState, readSnap, Function() whoOpen, Sub() snap = CaptureSnapshot(ports))
        Dim verbsGrp As SettingGroup = ExternalControlPanel.BuildAcceptedVerbsGroup(ports, Function() readSnap().Verbs)
        Dim logList As ListSpec(Of ExternalControlLogRow) = BuildLogList(ports)
        Dim recentGrp As SettingGroup = RecentGroup(ports, logList)

        ' FMSWIN-1488: External control stays a separate window that links to the dedicated "My devices" window.
        Dim groups As New List(Of SettingGroup) From {BuildMyDevicesLinkGroup(ctx)}
        If ports.AccessMode IsNot Nothing Then
            waitingGrp.VisibleWhen = Function() Not isPersonalMode()
        End If
        If ports.Controller IsNot Nothing Then
            Dim isThisDevice As Func(Of Boolean) = Function() viewState.ActiveView = ExternalControlView.ThisDevice
            deviceGroup.VisibleWhen = isThisDevice
            controllersGroup.VisibleWhen = Function() isThisDevice() AndAlso Not isPersonalMode()
            verbsGrp.VisibleWhen = Function() isThisDevice() AndAlso readSnap().Verbs.Count > 0
            recentGrp.VisibleWhen = isThisDevice

            groups.Add(ExternalControlPanel.BuildViewSwitcherGroup(ports, viewState, choice))
            groups.Add(waitingGrp)
            groups.Add(ExternalControlPanel.BuildC1Group(ports, viewState, hasUsableAccount, supportsDrive:=False,
                openExchange:=New KitCommand(ExternalControlElementIds.C1OpenExchange, W(ExternalControlKeys.OpenExchange), toDevices) With {
                    .Glyph = "app.settings", .Availability = devicesAvailable}))
            groups.Add(ExternalControlPanel.BuildC2Group(ports, viewState))
            groups.Add(ExternalControlPanel.BuildDisallowedGroup(ports, viewState))
            groups.Add(ExternalControlPanel.BuildC3Group(ports, viewState))
            groups.Add(deviceGroup)
            groups.Add(controllersGroup)
            groups.Add(verbsGrp)
            groups.Add(recentGrp)
        Else
            controllersGroup.VisibleWhen = Function() Not isPersonalMode()
            groups.Add(deviceGroup)
            groups.Add(waitingGrp)
            groups.Add(controllersGroup)
            groups.Add(verbsGrp)
            groups.Add(recentGrp)
        End If

        Return New SettingsPage With {
            .Refresh = refreshSnap,
            .RefreshEvery = TimeSpan.FromSeconds(3),
            .Subscribe = Function(changed) Subscribe(ports, devicesBackend, accessState, viewState, changed),
            .Commands = New KitCommand() {
                New KitCommand(ExternalControlKeys.Close, W(ExternalControlKeys.Close),
                    Function(c)
                        c.Session.CloseWindow(Nothing)
                        Return Task.CompletedTask
                    End Function) With {.Glyph = "action.cancel"}},
            .Groups = groups.ToArray()}
    End Function

    Private Shared Function CaptureSnapshot(ports As ExternalControlPorts) As PageSnapshot
        Dim nextSnap As New PageSnapshot With {
            .SwitchOn = ports.Switch IsNot Nothing AndAlso ports.Switch.IsOn,
            .PersonalLinked = ExternalControlPanel.IsPersonalLinked(ports),
            .Verbs = If(ports.Verbs Is Nothing, Array.Empty(Of RemoteControlVerbInfo)(), ports.Verbs.Invoke()),
            .Pending = If(ports.Pending Is Nothing, Array.Empty(Of ExternalControlPendingRequest)(), ports.Pending.Snapshot())}
        Dim entries As IReadOnlyList(Of ExternalControlEntry) = If(ports.Entries Is Nothing, Array.Empty(Of ExternalControlEntry)(), ports.Entries.Invoke())
        nextSnap.Entries = entries
        For Each e As ExternalControlEntry In entries
            If e.NeedsSignIn IsNot Nothing AndAlso e.NeedsSignIn.Invoke() Then nextSnap.AnyNeedsSignIn = True
            If e.HasLiveStream IsNot Nothing AndAlso e.HasLiveStream.Invoke() Then nextSnap.AnyLiveStream = True
            nextSnap.EntryControllers(e.Id) = If(e.Controllers Is Nothing, Array.Empty(Of ExternalControlController)(), e.Controllers.Invoke())
            nextSnap.EntrySettings(e.Id) = If(e.ReadSettings Is Nothing, Nothing, e.ReadSettings.Invoke())
        Next
        Return nextSnap
    End Function

    Private Shared Function Subscribe(ports As ExternalControlPorts, devicesBackend As IDevicesPageBackend,
                                      accessState As ExternalControlAccessUiState,
                                      viewState As ExternalControlViewUiState, changed As Action) As IDisposable
        If changed Is Nothing Then Return Nothing
        Dim dispatcher As System.Windows.Threading.Dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher
        Dim post As Action = Sub()
                                 Try
                                     dispatcher.BeginInvoke(changed)
                                 Catch
                                 End Try
                             End Sub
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
        Dim circleSub As IDisposable = If(devicesBackend Is Nothing, Nothing, devicesBackend.SubscribeCircle(post))
        Return New Unsubscribe(Sub()
                                   If accessState IsNot Nothing Then accessState.RequestRefresh = Nothing
                                   If viewState IsNot Nothing Then viewState.RequestRefresh = Nothing
                                   If ports.Switch IsNot Nothing Then RemoveHandler ports.Switch.Changed, onSwitch
                                   If ports.AccessMode IsNot Nothing Then RemoveHandler ports.AccessMode.Changed, onAccessMode
                                   If ports.Pending IsNot Nothing Then RemoveHandler ports.Pending.Changed, onPending
                                   If ports.Controller IsNot Nothing Then RemoveHandler ports.Controller.Changed, onController
                                   circleSub?.Dispose()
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

    ' ---- Group 1: t1 ---------------------------------------------------------------------------------------

    Private Shared Function BuildDeviceGroup(ctx As ViewerPageContext, ports As ExternalControlPorts,
                                             choice As Func(Of ExternalControlStateChoice),
                                             toDevices As Func(Of CommandContext, Task),
                                             devicesAvailable As Func(Of Availability),
                                             setSwitch As Action(Of Boolean),
                                             isLinked As Func(Of Boolean)) As SettingGroup
        Dim openExchange As New KitCommand(ExternalControlKeys.OpenExchange, W(ExternalControlKeys.OpenExchange), toDevices) With {
            .Glyph = "app.settings", .Availability = devicesAvailable}
        Dim signIn As New KitCommand(ExternalControlKeys.SignIn, W(ExternalControlKeys.SignIn), toDevices) With {
            .Glyph = "nav.forward", .Availability = devicesAvailable}

        Dim rows As New List(Of SettingBase) From {
            New BoolSetting(ExternalControlKeys.Switch, W(ExternalControlKeys.Switch)) With {
                .Key = ExchangeCommandSwitchNames.Viewer,
                .HelpAnchor = "external-control",
                .Description = W(ExternalControlKeys.SwitchNote),
                .Read = Function() ports.Switch IsNot Nothing AndAlso ports.Switch.IsOn,
                .Write = setSwitch,
                .DefaultValue = Function() False,
                .VisibleWhen = Function() Not isLinked()},
            ExternalControlPanel.PersonalModeRow(isLinked, Nothing)}

        ' FMSWIN-1379: the switch and the grants save, the refusal of an elevated program stays - say it where they are set.
        Dim elevated As Boolean = SingleInstanceProtocol.IsProcessElevated()

        Return New SettingGroup(ExternalControlKeys.T1, W(ExternalControlKeys.T1)) With {
            .InitiallyOpen = True,
            .Summary = Function() W(choice().StateKey),
            .Rows = rows.ToArray(),
            .DynamicRows = Function()
                               Dim c As ExternalControlStateChoice = choice()
                               Dim actionCmd As KitCommand = StateActionOf(c, signIn, openExchange, ctx.Host.IsExchangeEnabled())
                               Dim shown As New List(Of SettingBase) From {
                                   New InfoSetting(c.StateKey, String.Empty) With {
                                       .Value = Function() W(c.StateKey),
                                       .Tone = Function() ExternalControlPanel.StateTone(c.State),
                                       .Command = actionCmd}}
                               If elevated Then
                                   shown.Add(New InfoSetting("ec-elevated", String.Empty) With {
                                       .Value = Function() ExternalControlWords.ElevationWarning(),
                                       .Tone = Function() Tone.Warning})
                               End If
                               Return shown.ToArray()
                           End Function}
    End Function

    ''' <summary>Standalone T2 group placed above both views in dual-role mode (WINDOW.md 0.20/0.21); hidden in personal mode (0.29 rule 32).</summary>
    Private Shared Function WaitingGroup(ports As ExternalControlPorts, isPersonalMode As Func(Of Boolean)) As SettingGroup
        Return New SettingGroup(ExternalControlKeys.T2, W(ExternalControlKeys.T2)) With {
            .HideWhenEmpty = True,
            .OpenWhen = Function() If(Not isPersonalMode() AndAlso CurrentPending(ports).Count > 0, CType(True, Boolean?), Nothing),
            .DynamicRows = Function() If(isPersonalMode(),
                                         Array.Empty(Of SettingBase)(),
                                         CurrentPending(ports).Select(Function(r) RequestRow(ports, r)).ToArray())}
    End Function

    Private Shared Function CurrentPending(ports As ExternalControlPorts) As IReadOnlyList(Of ExternalControlPendingRequest)
        Return If(ports.Pending Is Nothing, Array.Empty(Of ExternalControlPendingRequest)(), ports.Pending.Snapshot())
    End Function

    Private Shared Function StateActionOf(c As ExternalControlStateChoice, signIn As KitCommand,
                                          openExchange As KitCommand, devicesDrawn As Boolean) As KitCommand
        If Not devicesDrawn Then Return Nothing
        Select Case c.State
            Case ExternalControlState.NoServer : Return openExchange
            Case ExternalControlState.SignIn : Return signIn
            Case Else : Return Nothing
        End Select
    End Function

    Private Shared Function RequestRow(ports As ExternalControlPorts, r As ExternalControlPendingRequest) As SettingBase
        Dim k As String = ExternalControlRowIds.Device("q", r.Id)
        Dim lines As New List(Of String)()
        If Not String.IsNullOrEmpty(r.Detail) Then lines.Add(r.Detail)
        If Not String.IsNullOrEmpty(r.Kind) Then lines.Add(r.Kind)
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
            .MenuCaption = Localization.T("Ответить"),
            .Commands = New KitCommand() {
                New KitCommand(ExternalControlKeys.Allow, W(ExternalControlKeys.Allow), answer(True)) With {.Glyph = "action.confirm"},
                New KitCommand(ExternalControlKeys.Decline, W(ExternalControlKeys.Decline), answer(False)) With {.Glyph = "action.cancel"}}}
    End Function

    ' ---- Group 2: t3 ---------------------------------------------------------------------------------------

    Private Shared Function BuildControllersGroup(ports As ExternalControlPorts,
                                                  accessState As ExternalControlAccessUiState,
                                                  readSnap As Func(Of PageSnapshot),
                                                  isWhoOpen As Func(Of Boolean),
                                                  resnap As Action) As SettingGroup
        Dim isSwitchOn As Func(Of Boolean) = Function() ports.Switch IsNot Nothing AndAlso ports.Switch.IsOn
        Dim toAccessSnap As Func(Of ExternalControlAccessSnapshot) =
            Function() ToAccessSnapshot(readSnap())

        Return New SettingGroup(ExternalControlKeys.T3, W(ExternalControlKeys.T3)) With {
            .InitiallyOpen = True,
            .OpenWhen = Function() If(isWhoOpen(), CType(True, Boolean?), Nothing),
            .Description = Localization.T("Отметьте устройства своей учётной записи, которым можно присылать команды, и выберите, что именно им можно."),
            .Summary = Function()
                           If Not isSwitchOn() Then Return W(ExternalControlKeys.T3Off)
                           Dim n As Integer = ExternalControlAccessTable.AllowedCount(toAccessSnap())
                           If n > 0 Then Return Localization.TF("Разрешено устройств: {0}", n)
                           Return Localization.T("Ни одно устройство не разрешено.")
                       End Function,
            .DynamicRows = Function() ExternalControlAccessTable.BuildRows(ports, accessState, toAccessSnap, isSwitchOn(), supportsDrive:=False, resnap:=resnap)}
    End Function

    ' ---- Group 3: t4 is ExternalControlPanel.BuildAcceptedVerbsGroup ---------------------------------------

    Private Shared Function ToAccessSnapshot(s As PageSnapshot) As ExternalControlAccessSnapshot
        Dim snap As New ExternalControlAccessSnapshot() With {.Verbs = s.Verbs}
        Dim showEntryName As Boolean = s.Entries.Count > 1
        For Each e As ExternalControlEntry In s.Entries
            If e Is Nothing Then Continue For
            snap.EntriesById(e.Id) = e
            Dim settings As RemoteControlSettings = Nothing
            s.EntrySettings.TryGetValue(e.Id, settings)
            snap.SettingsByEntry(e.Id) = If(settings, RemoteControlSettings.Off)
            Dim list As IReadOnlyList(Of ExternalControlController) = Nothing
            s.EntryControllers.TryGetValue(e.Id, list)
            If list Is Nothing Then Continue For
            For Each d As ExternalControlController In list
                If d Is Nothing Then Continue For
                snap.Slots.Add(New ExternalControlDeviceSlot(e.Id, e.DisplayName, showEntryName, d))
            Next
        Next
        Return snap
    End Function

    ' ---- List: externalControlLog --------------------------------------------------------------------------

    Private Shared Function BuildLogList(ports As ExternalControlPorts) As ListSpec(Of ExternalControlLogRow)
        Dim lineWords As ExternalControlLineWords = ExternalControlWords.LineWords(ports.VerbSummary)
        Return New ListSpec(Of ExternalControlLogRow)("externalControlLog", Function(r) r.RowKey,
            Function(ct) Task.Run(Function() ReadLogRows(ports, lineWords), ct)) With {
            .MultiSelect = True,
            .Filter = True,
            .DefaultSort = "time",
            .DefaultSortDescending = True,
            .Sizing = ColumnSizing.Computed,
            .DetailsPlace = DetailsPlace.None,
            .Empty = Function() New EmptyState(W(ExternalControlKeys.T5Empty)) With {.AutomationId = ExternalControlKeys.T5Empty},
            .Columns = New ListColumn(Of ExternalControlLogRow)() {
                New ListColumn(Of ExternalControlLogRow)("time", Localization.T("Время"),
                    Function(r) r.Line.Time.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)) With {
                    .LtrValue = True, .MinWidth = 130, .Weight = 1, .Required = True,
                    .SortKey = Function(r) -r.Rank},
                New ListColumn(Of ExternalControlLogRow)("device", Localization.T("Устройство"),
                    Function(r) ExternalControlModel.LogWho(r.Line)) With {
                    .MinWidth = 130, .Weight = 2, .Required = True, .Trim = ColumnTrim.End},
                New ListColumn(Of ExternalControlLogRow)("program", Localization.TC("settings.nav", "Программа"),
                    Function(r) r.Program) With {
                    .MinWidth = 120, .Weight = 2, .Trim = ColumnTrim.End},
                New ListColumn(Of ExternalControlLogRow)("request", Localization.T("Запрос"),
                    Function(r) If(String.IsNullOrEmpty(r.Line.Verb), String.Empty,
                                   If(ports.VerbSummary Is Nothing, r.Line.Verb, If(ports.VerbSummary.Invoke(r.Line.Verb), r.Line.Verb)))) With {
                    .MinWidth = 160, .Weight = 3, .Priority = 1, .Trim = ColumnTrim.End},
                New ListColumn(Of ExternalControlLogRow)("result", Localization.T("Результат"),
                    Function(r) ExternalControlWords.OutcomeWord(r.Line.Outcome)) With {
                    .MinWidth = 110, .Weight = 1, .Required = True,
                    .Tone = Function(r) OutcomeTone(r.Line.Outcome)}},
            .Commands = New KitCommand() {
                New KitCommand("ec-log-copy", Localization.T("Копировать"),
                    Function(c)
                        Dim text As String = String.Join(Environment.NewLine,
                            c.SelectedRows.OfType(Of ExternalControlLogRow)().Select(
                                Function(r) ExternalControlModel.FormatLine(r.Line, lineWords)))
                        If text.Length = 0 Then Return Task.CompletedTask
                        Try
                            System.Windows.Clipboard.SetText(text)
                        Catch ex As Exception
                            AppFileLogger.LogException("External control log copy", ex)
                            c.Session.Notify(Localization.T("Не удалось прочитать журнал."), Tone.Warning)
                        End Try
                        Return Task.CompletedTask
                    End Function) With {
                    .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
                    .Glyph = "action.copy",
                    .Shortcut = "Ctrl+C",
                    .NeedsSelection = True,
                    .SingleSelection = False}}}
    End Function

    Private Shared Function ReadLogRows(ports As ExternalControlPorts, lineWords As ExternalControlLineWords) As IReadOnlyList(Of ExternalControlLogRow)
        If ports.ReadLog Is Nothing Then Return Array.Empty(Of ExternalControlLogRow)()
        Dim raw As IReadOnlyList(Of String) = ports.ReadLog.Invoke(FullLogTail)
        If raw Is Nothing Then Return Array.Empty(Of ExternalControlLogRow)()
        Dim rows As IReadOnlyList(Of ExternalControlLogRow) = ExternalControlModel.OrderedLines(raw, lineWords, FullLogTail)
        Dim programs As IReadOnlyDictionary(Of String, String) = ExternalControlPorts.DeviceProgramsById(ports)
        For Each row As ExternalControlLogRow In rows
            If row.Line.Verified AndAlso Not String.IsNullOrEmpty(row.Line.DeviceId) Then
                Dim label As String = String.Empty
                If programs.TryGetValue(row.Line.DeviceId, label) Then row.Program = label
            End If
        Next
        Return rows
    End Function

    Private Shared Function OutcomeTone(token As String) As Tone
        Select Case token
            Case ExternalControlKeys.OutcomeDone, ExternalControlKeys.OutcomeAccepted : Return Tone.Ok
            Case ExternalControlKeys.OutcomeFailed, ExternalControlKeys.OutcomeSealedFailed : Return Tone.Danger
            Case ExternalControlKeys.OutcomeDeclined : Return Tone.Neutral
            Case Else : Return Tone.Warning
        End Select
    End Function

    ' ---- Group: t5 -----------------------------------------------------------------------------------------

    ''' <summary>T5 as a group of the External control window: the recent log embedded, `open-log` shows the whole log in
    ''' the report dialog (WINDOW.md section 4: the product's log view on Windows).</summary>
    Private Shared Function RecentGroup(ports As ExternalControlPorts, list As ListSpec(Of ExternalControlLogRow)) As SettingGroup
        Return New SettingGroup(ExternalControlKeys.T5, W(ExternalControlKeys.T5)) With {
            .InitiallyOpen = True,
            .Description = Localization.T("Что просили другие устройства и что программа ответила. Здесь последние записи; журнал целиком открывается кнопкой ниже."),
            .Rows = New SettingBase() {
                New ListSetting("t5-list", W(ExternalControlKeys.T5)) With {.List = list, .MaxRows = 10}},
            .Commands = New KitCommand() {
                New KitCommand(ExternalControlKeys.OpenLog, W(ExternalControlKeys.OpenLog),
                    Function(c) c.Session.ShowAsync(LogDialog(ports))) With {.Glyph = "nav.forward"}}}
    End Function

    ''' <summary>The whole log, newest first, as the report dialog `open-log` shows it (its own list instance of the same columns).</summary>
    Friend Shared Function LogDialog(ports As ExternalControlPorts) As ReportDialog
        Dim spec As ListSpec(Of ExternalControlLogRow) = BuildLogList(ports)
        Return New ReportDialog("dlg-ec-log", W(ExternalControlKeys.T5),
                                Localization.T("Каждый запрос от другого устройства и то, чем он закончился. Новые сверху.")) With {
            .Width = DialogWidth.Wide,
            .HelpSurface = "viewer-external-control-log",
            .Table = spec,
            .CopyText = Function() String.Join(Environment.NewLine,
                ExternalControlModel.RecentLines(ports.ReadLog(FullLogTail),
                                                 ExternalControlWords.LineWords(ports.VerbSummary), Integer.MaxValue))}
    End Function

    ' ---- My devices link (FMSWIN-1488) ---------------------------------------------------------------------

    Private Shared Function BuildMyDevicesLinkGroup(ctx As ViewerPageContext) As SettingGroup
        Return New SettingGroup("my-devices-link", String.Empty) With {
            .Collapsible = False,
            .InitiallyOpen = True,
            .DynamicRows = Function() New SettingBase() {
                New ActionSetting("my-devices-link-row", W(ExternalControlKeys.MyDevices)) With {
                    .Commands = New KitCommand() {
                        New KitCommand(ExternalControlElementIds.MyDevices, W(ExternalControlKeys.MyDevices),
                            Function(c)
                                ctx.Host.OpenMyDevices()
                                Return Task.CompletedTask
                            End Function) With {.Glyph = "nav.forward"}}}}}
    End Function

    ' ---- Dialogs ------------------------------------------------------------------------------------------

    Friend Shared Function AlwaysQuestion(deviceName As String) As QuestionDialog
        Return ExternalControlDialogs.AlwaysQuestion(deviceName)
    End Function

    Private Shared Sub SaveFailed()
        AppFileLogger.WriteLine("External control page: a setting change was not saved.")
    End Sub

End Class
#End If
