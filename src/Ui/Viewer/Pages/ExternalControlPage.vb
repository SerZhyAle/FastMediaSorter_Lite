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

    Private Const FullLogTail As Integer = 5000
    Private Const SummaryCut As Integer = 100

    Private Shared Function W(key As String) As String
        Return ExternalControlWords.Text(key)
    End Function

    Friend Shared Function Node(ctx As ViewerPageContext) As PageNode
        Return New PageNode("external-control", W(ExternalControlKeys.Name), "action.adjust") With {
            .IdentityInk = "settingsNavResources",
            .Purpose = Localization.T("Ваши другие устройства присылают этой программе команды; выполняется только то, что вы разрешили."),
            .HelpId = "settings.external-control",
            .Content = Function() Build(ctx, ctx.Host.CreateExternalControlPorts())}
    End Function

    Private NotInheritable Class PageSnapshot
        Friend SwitchOn As Boolean
        Friend Entries As IReadOnlyList(Of ExternalControlEntry) = Array.Empty(Of ExternalControlEntry)()
        Friend EntryControllers As New Dictionary(Of String, IReadOnlyList(Of ExternalControlController))(StringComparer.Ordinal)
        Friend EntrySettings As New Dictionary(Of String, RemoteControlSettings)(StringComparer.Ordinal)
        Friend AnyNeedsSignIn As Boolean
        Friend AnyLiveStream As Boolean
        Friend Verbs As IReadOnlyList(Of RemoteControlVerbInfo) = Array.Empty(Of RemoteControlVerbInfo)()
        Friend Pending As IReadOnlyList(Of ExternalControlPendingRequest) = Array.Empty(Of ExternalControlPendingRequest)()
    End Class

    Friend Shared Function Build(ctx As ViewerPageContext, ports As ExternalControlPorts) As SettingsPage
        Dim whoOpen As Boolean = False
        Dim snap As PageSnapshot = CaptureSnapshot(ports)

        Dim readSnap As Func(Of PageSnapshot) = Function() snap
        Dim refreshSnap As Func(Of CancellationToken, Task) =
            Function(ct As CancellationToken)
                Return Task.Run(Sub()
                                    snap = CaptureSnapshot(ports)
                                End Sub, ct)
            End Function

        Dim setSwitch As Action(Of Boolean) =
            Sub(v As Boolean)
                If ports.Switch IsNot Nothing AndAlso ports.Switch.SetByPerson(v) Then
                    If v Then whoOpen = True
                    snap = CaptureSnapshot(ports)
                Else
                    SaveFailed()
                End If
            End Sub

        Dim deviceGroup As SettingGroup = BuildDeviceGroup(ctx, ports, readSnap, setSwitch)
        Dim controllersGroup As SettingGroup = BuildControllersGroup(ports, readSnap, Function() whoOpen, Sub() whoOpen = True, Sub() snap = CaptureSnapshot(ports))
        Dim logList As ListSpec(Of ExternalControlLogRow) = BuildLogList(ports)

        ' FMSWIN-0625 P6 (WINDOW.md section 4): a product that is both shows the target sections T1 to T5 and then the
        ' controller sections C1 to C3 - nothing between them, no other order. The page became a settings page so the
        ' sections keep that order: the log of T5 is a group like the others, not the page's own list below everything.
        Dim groups As New List(Of SettingGroup) From {
            deviceGroup,
            controllersGroup,
            RecentGroup(ports, logList)}
        If ports.Controller IsNot Nothing Then
            Dim c2Open As Boolean = False
            groups.Add(DevicesToControlGroup(ports, Sub() c2Open = True))
            groups.Add(ChosenDeviceGroup(ports, Function() c2Open))
            groups.Add(SentGroup(ports))
        End If

        Return New SettingsPage With {
            .Refresh = refreshSnap,
            .RefreshEvery = TimeSpan.FromSeconds(3),
            .Subscribe = Function(changed) Subscribe(ports, changed),
            .Groups = groups.ToArray()}
    End Function

    Private Shared Function CaptureSnapshot(ports As ExternalControlPorts) As PageSnapshot
        Dim nextSnap As New PageSnapshot With {
            .SwitchOn = ports.Switch IsNot Nothing AndAlso ports.Switch.IsOn,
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

    Private Shared Function Subscribe(ports As ExternalControlPorts, changed As Action) As IDisposable
        If changed Is Nothing Then Return Nothing
        Dim dispatcher As System.Windows.Threading.Dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher
        Dim post As Action = Sub()
                                 Try
                                     dispatcher.BeginInvoke(changed)
                                 Catch
                                 End Try
                             End Sub
        Dim onSwitch As EventHandler = Sub(s, e) post()
        Dim onPending As EventHandler = Sub(s, e) post()
        Dim onController As EventHandler = Sub(s, e) post()
        If ports.Switch IsNot Nothing Then AddHandler ports.Switch.Changed, onSwitch
        If ports.Pending IsNot Nothing Then AddHandler ports.Pending.Changed, onPending
        If ports.Controller IsNot Nothing Then AddHandler ports.Controller.Changed, onController
        Return New Unsubscribe(Sub()
                                   If ports.Switch IsNot Nothing Then RemoveHandler ports.Switch.Changed, onSwitch
                                   If ports.Pending IsNot Nothing Then RemoveHandler ports.Pending.Changed, onPending
                                   If ports.Controller IsNot Nothing Then RemoveHandler ports.Controller.Changed, onController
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

    ' ---- Group 1: ec-device --------------------------------------------------------------------------------

    Private Shared Function BuildDeviceGroup(ctx As ViewerPageContext, ports As ExternalControlPorts,
                                             readSnap As Func(Of PageSnapshot), setSwitch As Action(Of Boolean)) As SettingGroup
        Dim choice As Func(Of ExternalControlStateChoice) =
            Function()
                Dim s As PageSnapshot = readSnap()
                Dim switchNow As Boolean = If(ports.Switch IsNot Nothing, ports.Switch.IsOn, s.SwitchOn)
                Return ExternalControlModel.ChooseState(switchNow, s.Entries.Count, s.AnyNeedsSignIn, s.AnyLiveStream)
            End Function

        Dim toDevices As Func(Of CommandContext, Task) =
            Function(c)
                c.Session.Navigate("devices")
                Return Task.CompletedTask
            End Function

        Dim devicesAvailable As Func(Of Availability) =
            Function() If(ctx.Host.IsExchangeEnabled(), Availability.Ready, Availability.Absent)

        Dim openExchange As New KitCommand("ec-open-exchange", W(ExternalControlKeys.OpenExchange), toDevices) With {
            .Glyph = "app.settings", .Availability = devicesAvailable}
        Dim signIn As New KitCommand("ec-sign-in", W(ExternalControlKeys.SignIn), toDevices) With {
            .Glyph = "nav.forward", .Availability = devicesAvailable}

        Return New SettingGroup("ec-device", W(ExternalControlKeys.T1)) With {
            .InitiallyOpen = True,
            .Summary = Function() W(choice().StateKey),
            .Rows = New SettingBase() {
                New BoolSetting("external_control_switch", W(ExternalControlKeys.Switch)) With {
                    .Key = ExchangeCommandSwitchNames.Viewer,
                    .HelpAnchor = "external-control",
                    .Description = W(ExternalControlKeys.SwitchNote),
                    .Read = Function() ports.Switch IsNot Nothing AndAlso ports.Switch.IsOn,
                    .Write = setSwitch,
                    .DefaultValue = Function() False},
                New StateSetting("ec-state", Localization.T("Состояние")) With {
                    .Text = Function() W(choice().StateKey),
                    .Tone = Function() StateTone(choice().State),
                    .State = Function() StateOf(choice(), signIn, openExchange, ctx.Host.IsExchangeEnabled())},
                New InfoSetting("ec-waiting", W(ExternalControlKeys.T2)) With {
                    .Value = Function() CurrentPending(ports).Count.ToString(CultureInfo.CurrentCulture),
                    .Tone = Function() Tone.Warning,
                    .VisibleWhen = Function() CurrentPending(ports).Count > 0}},
            .DynamicRows = Function() CurrentPending(ports).Select(Function(r) RequestRow(ports, r)).ToArray()}
    End Function

    Private Shared Function CurrentPending(ports As ExternalControlPorts) As IReadOnlyList(Of ExternalControlPendingRequest)
        Return If(ports.Pending Is Nothing, Array.Empty(Of ExternalControlPendingRequest)(), ports.Pending.Snapshot())
    End Function

    Private Shared Function StateTone(state As ExternalControlState) As Tone
        Select Case state
            Case ExternalControlState.Ready : Return Tone.Ok
            Case ExternalControlState.Off : Return Tone.Neutral
            Case Else : Return Tone.Warning
        End Select
    End Function

    Private Shared Function StateOf(c As ExternalControlStateChoice, signIn As KitCommand,
                                    openExchange As KitCommand, devicesDrawn As Boolean) As Availability
        Dim text As String = W(c.StateKey)
        Select Case c.State
            Case ExternalControlState.Off : Return Availability.Off(text, Nothing)
            Case ExternalControlState.NoServer : Return Availability.Broken(text, If(devicesDrawn, openExchange, Nothing))
            Case ExternalControlState.SignIn : Return Availability.Broken(text, If(devicesDrawn, signIn, Nothing))
            Case ExternalControlState.Offline : Return Availability.Broken(text, Nothing)
            Case Else : Return Availability.Ready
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
        Return New ActionSetting("ecq-" & k, r.Title) With {
            .Description = String.Join(Environment.NewLine, lines),
            .MenuCaption = Localization.T("Ответить"),
            .Commands = New KitCommand() {
                New KitCommand("ecq-" & k & "-allow", W(ExternalControlKeys.Allow), answer(True)) With {.Glyph = "action.confirm"},
                New KitCommand("ecq-" & k & "-decline", W(ExternalControlKeys.Decline), answer(False)) With {.Glyph = "action.cancel"}}}
    End Function

    ' ---- Group 2: ec-controllers ---------------------------------------------------------------------------

    Private Shared Function BuildControllersGroup(ports As ExternalControlPorts, readSnap As Func(Of PageSnapshot),
                                                  isWhoOpen As Func(Of Boolean), openWho As Action,
                                                  resnap As Action) As SettingGroup
        Dim isSwitchOn As Func(Of Boolean) = Function() ports.Switch IsNot Nothing AndAlso ports.Switch.IsOn
        Dim countControllers As Func(Of Integer) =
            Function()
                Dim total As Integer = 0
                For Each pair In readSnap().EntryControllers
                    total += pair.Value.Count
                Next
                Return total
            End Function
        Dim countAllowed As Func(Of Integer) =
            Function()
                Dim s As PageSnapshot = readSnap()
                Dim allowed As Integer = 0
                For Each e As ExternalControlEntry In s.Entries
                    Dim list As IReadOnlyList(Of ExternalControlController) = Nothing
                    Dim settings As RemoteControlSettings = Nothing
                    s.EntryControllers.TryGetValue(e.Id, list)
                    s.EntrySettings.TryGetValue(e.Id, settings)
                    If list Is Nothing Then Continue For
                    For Each d As ExternalControlController In list
                        If ExternalControlModel.GrantOf(settings, e.Id, d.DeviceId, d.KeyId) IsNot Nothing Then allowed += 1
                    Next
                Next
                Return allowed
            End Function

        Return New SettingGroup("ec-controllers", W(ExternalControlKeys.T3)) With {
            .InitiallyOpen = False,
            .OpenWhen = Function() If(isWhoOpen(), CType(True, Boolean?), Nothing),
            .Description = Localization.T("Отметьте устройства своей учётной записи, которым можно присылать команды, и выберите, что именно им можно."),
            .Summary = Function()
                           If Not isSwitchOn() Then Return W(ExternalControlKeys.T3Off)
                           Dim n As Integer = countAllowed()
                           If n > 0 Then Return Localization.TF("Разрешено устройств: {0}", n)
                           Return Localization.T("Ни одно устройство не разрешено.")
                       End Function,
            .Rows = New SettingBase() {
                New InfoSetting("ec-t3-off", Localization.T("Устройства")) With {
                    .Value = Function() W(ExternalControlKeys.T3Off),
                    .VisibleWhen = Function() Not isSwitchOn()},
                New InfoSetting("ec-t3-empty", Localization.T("Устройства")) With {
                    .Value = Function() W(ExternalControlKeys.T3Empty),
                    .VisibleWhen = Function() isSwitchOn() AndAlso countControllers() = 0},
                New InfoSetting("ec-verbs", W(ExternalControlKeys.T4)) With {
                    .Value = Function() VerbsText(ports, readSnap().Verbs),
                    .VisibleWhen = Function() readSnap().Verbs.Count > 0}},
            .DynamicRows = Function() ControllerRows(ports, readSnap(), isSwitchOn(), openWho, resnap)}
    End Function

    Private Shared Function VerbsText(ports As ExternalControlPorts, verbs As IReadOnlyList(Of RemoteControlVerbInfo)) As String
        If verbs Is Nothing OrElse verbs.Count = 0 Then Return String.Empty
        Dim ordered = verbs.OrderBy(Function(v) v.Risk).ThenBy(Function(v) v.Name, StringComparer.Ordinal)
        Dim lines As New List(Of String)()
        For Each v As RemoteControlVerbInfo In ordered
            Dim summary As String = If(ports.VerbSummary Is Nothing, v.Name, If(ports.VerbSummary.Invoke(v.Name), v.Name))
            Dim parts As New List(Of String) From {summary, ExternalControlWords.ClassName(v.Risk)}
            If v.Confirm = RemoteControlConfirm.Device Then parts.Add(W(ExternalControlKeys.AsksHere))
            lines.Add(String.Join(" - ", parts))
        Next
        Return String.Join(Environment.NewLine, lines)
    End Function

    Private Shared Function ControllerRows(ports As ExternalControlPorts, snap As PageSnapshot, switchOn As Boolean,
                                           openWho As Action, resnap As Action) As SettingBase()
        If Not switchOn Then Return Array.Empty(Of SettingBase)()
        Dim classes As IReadOnlyList(Of ExternalControlClassRow) = ExternalControlModel.ClassRows(snap.Verbs, ports.VerbSummary)
        Dim multipleEntries As Boolean = snap.Entries.Count > 1
        Dim rows As New List(Of SettingBase)()
        For Each e As ExternalControlEntry In snap.Entries
            Dim controllers As IReadOnlyList(Of ExternalControlController) = Nothing
            If Not snap.EntryControllers.TryGetValue(e.Id, controllers) OrElse controllers Is Nothing Then Continue For
            For Each d As ExternalControlController In controllers
                rows.AddRange(DeviceRows(e, d, classes, multipleEntries, openWho, resnap))
            Next
        Next
        Return rows.ToArray()
    End Function

    Private Shared Function DeviceRows(e As ExternalControlEntry, d As ExternalControlController,
                                       classes As IReadOnlyList(Of ExternalControlClassRow),
                                       showEntryName As Boolean, openWho As Action, resnap As Action) As IEnumerable(Of SettingBase)
        Dim k As String = ExternalControlRowIds.Device(e.Id, d.DeviceId)
        Dim grant As Func(Of RemoteControlGrant) =
            Function() ExternalControlModel.GrantOf(If(e.ReadSettings Is Nothing, Nothing, e.ReadSettings.Invoke()), e.Id, d.DeviceId, d.KeyId)
        Dim write As Action(Of Func(Of RemoteControlSettings, RemoteControlSettings)) =
            Sub(edit)
                Dim currentControllers As IReadOnlyList(Of ExternalControlController) =
                    If(e.Controllers Is Nothing, Array.Empty(Of ExternalControlController)(), e.Controllers.Invoke())
                If Not ExternalControlModel.StillListed(currentControllers, d.DeviceId, d.KeyId) OrElse
                   e.UpdateSettings Is Nothing OrElse Not e.UpdateSettings.Invoke(edit) Then
                    SaveFailed()
                Else
                    resnap()
                End If
            End Sub

        Dim displayName As String = ExternalControlModel.DeviceDisplayName(d)
        Dim captionText As String = ExternalControlModel.DeviceCaption(d)
        If showEntryName AndAlso Not String.IsNullOrEmpty(e.DisplayName) Then
            captionText &= " - " & e.DisplayName
        End If

        ' FMSWIN-0626: the per-device "allow all" of T3 - always for every class in one write, with the contract's
        ' always-confirmation once when a non-safe class is among them (the per-class rule of WINDOW.md T3).
        Dim risks As RemoteControlRisk() = classes.Select(Function(c) c.Risk).ToArray()
        Dim confirmAllowAll As Func(Of CommandContext, QuestionDialog) = Nothing
        If risks.Any(Function(r) ExternalControlModel.NeedsAlwaysConfirmation(r, ExternalControlChoice.Always)) Then
            confirmAllowAll = Function(c) AlwaysQuestion(displayName)
        End If

        Dim result As New List(Of SettingBase) From {
            New InfoSetting("ecd-" & k & "-head", displayName) With {
                .IsData = True,
                .Value = Function() captionText,
                .Tone = Function() If(d.IsOnline, Tone.Ok, Tone.Neutral),
                .Command = New KitCommand("ecd-" & k & "-allow-all", Localization.T("Разрешить всё.."),
                    Function(c)
                        write(Function(s) ExternalControlModel.AllowAll(s, e.Id, d.DeviceId, risks))
                        Return c.Session.RefreshAsync()
                    End Function) With {
                    .Glyph = "action.confirm",
                    .Availability = Function() If(grant() Is Nothing OrElse ExternalControlModel.AllAlways(grant(), risks), Availability.Absent, Availability.Ready),
                    .Confirm = confirmAllowAll}},
            New BoolSetting("ecd-" & k & "-tick", W(ExternalControlKeys.AllowDevice)) With {
                .Description = displayName,
                .Read = Function() grant() IsNot Nothing,
                .Write = Sub(v)
                             If v Then openWho()
                             Dim edit As Func(Of RemoteControlSettings, RemoteControlSettings)
                             If v Then
                                 edit = Function(s As RemoteControlSettings) ExternalControlModel.Tick(s, e.Id, d.DeviceId, d.KeyId, d.DeviceName)
                             Else
                                 edit = Function(s As RemoteControlSettings) ExternalControlModel.Untick(s, e.Id, d.DeviceId)
                             End If
                             write(edit)
                         End Sub}}

        For Each cls As ExternalControlClassRow In classes
            result.Add(ClassRow(e, d, k, cls, grant, write))
        Next
        Return result
    End Function

    Private Shared Function ClassRow(e As ExternalControlEntry, d As ExternalControlController, k As String,
                                     cls As ExternalControlClassRow, grant As Func(Of RemoteControlGrant),
                                     write As Action(Of Func(Of RemoteControlSettings, RemoteControlSettings))) As SettingBase
        Dim risk As RemoteControlRisk = cls.Risk
        Dim asks As Boolean = ExternalControlModel.NeedsAlwaysConfirmation(risk, ExternalControlChoice.Always)
        Dim current As Func(Of ExternalControlChoice) = Function() ExternalControlModel.ChoiceOf(grant(), risk)
        Dim id As String = "ecd-" & k & "-c" & CInt(risk).ToString(CultureInfo.InvariantCulture)
        Dim apply As Action(Of ExternalControlChoice) =
            Sub(choice) write(Function(s) ExternalControlModel.ApplyChoice(s, e.Id, d.DeviceId, risk, choice))
        ' FMSWIN-0626: the dropdown of the "Совпадение имён" kind, not radio rows - the level choice takes one line.
        Return New ChoiceSetting(id, ExternalControlWords.ClassName(risk)) With {
            .Description = cls.SummaryLine(SummaryCut),
            .Availability = Function() If(grant() IsNot Nothing, Availability.Ready, Availability.Absent),
            .VisibleWhen = Function() grant() IsNot Nothing,
            .Choices = Function() ChoiceItems(asks, current()),
            .Read = Function() ChoiceId(current()),
            .Write = Sub(v)
                         Dim c As ExternalControlChoice = ChoiceOfId(v)
                         If asks AndAlso c = ExternalControlChoice.Always Then Return
                         apply(c)
                     End Sub,
            .Command = If(Not asks, Nothing,
                New KitCommand(id & "-always", Localization.T("Разрешать всегда.."),
                    Function(c)
                        apply(ExternalControlChoice.Always)
                        Return c.Session.RefreshAsync()
                    End Function) With {
                    .Glyph = "action.confirm",
                    .Availability = Function() If(current() = ExternalControlChoice.Always, Availability.Absent, Availability.Ready),
                    .Confirm = Function(c) AlwaysQuestion(ExternalControlModel.DeviceDisplayName(d))})}
    End Function

    Private Shared Function ChoiceItems(asks As Boolean, current As ExternalControlChoice) As ChoiceItem()
        Dim list As New List(Of ChoiceItem) From {
            New ChoiceItem("no-access", W(ExternalControlKeys.NoAccess)),
            New ChoiceItem("ask", W(ExternalControlKeys.Ask))}
        If Not asks OrElse current = ExternalControlChoice.Always Then
            list.Add(New ChoiceItem("always", W(ExternalControlKeys.Always)))
        End If
        Return list.ToArray()
    End Function

    Private Shared Function ChoiceId(c As ExternalControlChoice) As String
        Select Case c
            Case ExternalControlChoice.Ask : Return "ask"
            Case ExternalControlChoice.Always : Return "always"
            Case Else : Return "no-access"
        End Select
    End Function

    Private Shared Function ChoiceOfId(id As String) As ExternalControlChoice
        Select Case id
            Case "ask" : Return ExternalControlChoice.Ask
            Case "always" : Return ExternalControlChoice.Always
            Case Else : Return ExternalControlChoice.NoAccess
        End Select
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
            .Empty = Function() New EmptyState(W(ExternalControlKeys.T5Empty)),
            .Columns = New ListColumn(Of ExternalControlLogRow)() {
                New ListColumn(Of ExternalControlLogRow)("time", Localization.T("Время"),
                    Function(r) r.Line.Time.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)) With {
                    .LtrValue = True, .MinWidth = 130, .Weight = 1, .Required = True,
                    .SortKey = Function(r) -r.Rank},
                New ListColumn(Of ExternalControlLogRow)("device", Localization.T("Устройство"),
                    Function(r) ExternalControlModel.LogWho(r.Line)) With {
                    .MinWidth = 130, .Weight = 2, .Required = True, .Trim = ColumnTrim.End},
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
        Return ExternalControlModel.OrderedLines(raw, lineWords, FullLogTail)
    End Function

    Private Shared Function OutcomeTone(token As String) As Tone
        Select Case token
            Case ExternalControlKeys.OutcomeDone, ExternalControlKeys.OutcomeAccepted : Return Tone.Ok
            Case ExternalControlKeys.OutcomeFailed, ExternalControlKeys.OutcomeSealedFailed : Return Tone.Danger
            Case ExternalControlKeys.OutcomeDeclined : Return Tone.Neutral
            Case Else : Return Tone.Warning
        End Select
    End Function

    ' ---- Group: ec-recent (T5) -----------------------------------------------------------------------------

    ''' <summary>T5 as a group of the settings page (FMSWIN-0625 P6): the recent log embedded, `open-log` shows the whole log in
    ''' the report dialog (WINDOW.md section 4: the product's log view on Windows).</summary>
    Private Shared Function RecentGroup(ports As ExternalControlPorts, list As ListSpec(Of ExternalControlLogRow)) As SettingGroup
        Return New SettingGroup("ec-recent", W(ExternalControlKeys.T5)) With {
            .InitiallyOpen = True,
            .Description = Localization.T("Что просили другие устройства и что программа ответила. Здесь последние записи; журнал целиком открывается кнопкой ниже."),
            .Rows = New SettingBase() {
                New ListSetting("ec-log-list", W(ExternalControlKeys.T5)) With {.List = list, .MaxRows = 10}},
            .Commands = New KitCommand() {
                New KitCommand("ec-open-log", W(ExternalControlKeys.OpenLog),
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

    ' ---- C1 to C3 (FMSWIN-0625, WINDOW.md 0.11 section 4) -------------------------------------------------

    ''' <summary>C1: the devices of the account that declare `command-v1`, each with the transport that reaches it; picking a row
    ''' opens C2 for it and asks its `commands` (rule 14). No device: `c1-empty`.</summary>
    Private Shared Function DevicesToControlGroup(ports As ExternalControlPorts, openC2 As Action) As SettingGroup
        Dim runtime As ExternalControlControllerHost = ports.Controller
        Dim readDevices As Func(Of IReadOnlyList(Of RemoteControlTargetDevice)) = Function() runtime.DevicesNow()
        Return New SettingGroup("ec-c1", W(ExternalControlKeys.C1)) With {
            .InitiallyOpen = True,
            .Summary = Function() ChosenSummary(runtime),
            .Rows = New SettingBase() {
                New InfoSetting("ec-c1-empty", Localization.T("Устройства")) With {
                    .Value = Function() W(ExternalControlKeys.C1Empty),
                    .VisibleWhen = Function() readDevices().Count = 0}},
            .DynamicRows = Function() TargetDeviceRows(runtime, readDevices(), openC2).ToArray()}
    End Function

    Private Shared Function TargetDeviceRows(runtime As ExternalControlControllerHost,
                                            devices As IReadOnlyList(Of RemoteControlTargetDevice),
                                            openC2 As Action) As IEnumerable(Of SettingBase)
        Dim rows As New List(Of SettingBase)()
        For Each d As RemoteControlTargetDevice In devices
            If d Is Nothing Then Continue For
            Dim k As String = ExternalControlRowIds.Device("c1", d.DeviceId)
            rows.Add(New InfoSetting("ecc-" & k, ExternalControlModel.TargetDeviceName(d)) With {
                .IsData = True,
                .Value = Function() ExternalControlModel.TargetDeviceCaption(d),
                .Tone = Function() If(d.IsOnline, Tone.Ok, Tone.Neutral),
                .Command = New KitCommand("ecc-" & k & "-pick", Localization.T("Выбрать"),
                    Function(c)
                        ' the pick also re-asks the chosen device's `commands` after a failed ask (the fields reset with it)
                        If runtime.Pick(d.DeviceId) Then
                            openC2()
                            runtime.LoadCommandsAsync(CancellationToken.None)
                        End If
                        Return c.Session.RefreshAsync()
                    End Function) With {
                    .Glyph = "nav.forward"}})
            rows.Add(New InfoSetting("ecc-" & k & "-status", ExternalControlModel.TargetDeviceName(d)) With {
                .Value = Function() If(runtime.StatusLine(d.DeviceId), String.Empty),
                .VisibleWhen = Function() runtime.StatusLine(d.DeviceId) IsNot Nothing})
        Next
        Return rows
    End Function

    ''' <summary>C2: the chosen device's remote verbs with their arguments as fields, `send` with the waiting line (the Drive delay
    ''' for a device reached `via GD`, rule 24), the send-title confirmation for the classes that may change the target (rule 14)
    ''' and the answer shown under the verb - its data, or the refusal row of item GE, never the answer's message. The viewer
    ''' sends over the exchange server alone (it never holds the Drive OAuth pair), so no device shows the Drive delay.</summary>
    Private Shared Function ChosenDeviceGroup(ports As ExternalControlPorts, isOpen As Func(Of Boolean)) As SettingGroup
        Dim runtime As ExternalControlControllerHost = ports.Controller
        Return New SettingGroup("ec-c2", W(ExternalControlKeys.C2)) With {
            .InitiallyOpen = False,
            .OpenWhen = Function() If(isOpen(), CType(True, Boolean?), Nothing),
            .VisibleWhen = Function() runtime.ChosenDevice() IsNot Nothing,
            .Summary = Function() ChosenSummary(runtime),
            .Rows = New SettingBase() {
                New InfoSetting("ec-c2-waiting", Localization.T("Ответ")) With {
                    .Value = Function() WaitingText(runtime),
                    .Tone = Function() Tone.Neutral,
                    .VisibleWhen = Function() runtime.AsksRunning > 0}},
            .DynamicRows = Function() OfferedVerbRows(runtime).ToArray()}
    End Function

    Private Shared Function OfferedVerbRows(runtime As ExternalControlControllerHost) As IEnumerable(Of SettingBase)
        Dim chosen As RemoteControlTargetDevice = runtime.ChosenDevice()
        Dim rows As New List(Of SettingBase)()
        If chosen Is Nothing Then Return rows
        If Not chosen.CanSeal Then
            ' item GD: the device declares command-v1 but holds no key - it is listed and never asked
            rows.Add(New InfoSetting("ec-c2-nokey", Localization.T("Ответ")) With {
                .Value = Function() ConnectionDiagnosisLocalization.GetMessageText("e2e-missing"),
                .Tone = Function() Tone.Warning})
            Return rows
        End If
        Dim manifest As RemoteControlOfferedManifest = runtime.OfferedManifest()
        If manifest Is Nothing Then Return rows
        For Each verb As RemoteControlOfferedVerb In manifest.Verbs
            If verb Is Nothing Then Continue For
            rows.AddRange(VerbRows(runtime, verb))
        Next
        Return rows
    End Function

    Private Shared Function VerbRows(runtime As ExternalControlControllerHost,
                                     verb As RemoteControlOfferedVerb) As IEnumerable(Of SettingBase)
        Dim k As String = ExternalControlRowIds.Device("c2", verb.Name)
        Dim caption As String = If(String.IsNullOrEmpty(verb.Summary), verb.Name, verb.Summary)
        ' 0.12 (FMSWIN-0630) asks send-title for writes-user-data, leaves-machine, device-power and runs-code; safe and
        ' reads-user-data verbs send at once (rule 14; the one place the ask set is decided is the vocabulary)
        Dim asks As Boolean = RemoteControlRisks.AsksBeforeSend(verb.Risk)
        Dim confirmSend As Func(Of CommandContext, QuestionDialog) = Nothing
        If asks Then confirmSend = Function(c) ExternalControlDialogs.SendQuestion(ExternalControlWords.ClassName(verb.Risk))
        Dim rows As New List(Of SettingBase) From {
            New ActionSetting("ecv-" & k, caption) With {
                .Description = ExternalControlWords.ClassName(verb.Risk),
                .Commands = New KitCommand() {
                    New KitCommand("ecv-" & k & "-send", W(ExternalControlKeys.Send),
                        Function(c)
                            ' fire-and-forget: the waiting line shows while it runs, the Changed event refreshes the answer
                            runtime.SendAsync(verb, CancellationToken.None)
                            Return c.Session.RefreshAsync()
                        End Function) With {
                        .Glyph = "action.confirm",
                        .Confirm = confirmSend}}}}
        For Each argName As String In verb.ArgNames
            rows.Add(New TextSetting("ecv-" & ExternalControlRowIds.Device("c2", verb.Name & "|" & argName), argName) With {
                .Read = Function() runtime.ArgText(verb.Name, argName),
                .Write = Sub(text) runtime.SetArgText(verb.Name, argName, text),
                .LtrValue = True,
                .MaxLength = 500})
        Next
        Dim answer As Func(Of RemoteControlSendOutcome) = Function() runtime.AnswerOf(verb.Name)
        rows.Add(New InfoSetting("ecv-" & k & "-answer", Localization.T("Ответ")) With {
            .Value = Function() ExternalControlModel.AnswerText(answer()),
            .Tone = Function() AnswerTone(answer()),
            .VisibleWhen = Function() answer() IsNot Nothing})
        Return rows
    End Function

    ''' <summary>C3: the controller's own record of what it sent, newest first, in the line shape of T5 with the target's
    ''' deviceName (WINDOW.md section 4). No line: `c3-empty`.</summary>
    Private Shared Function SentGroup(ports As ExternalControlPorts) As SettingGroup
        Dim runtime As ExternalControlControllerHost = ports.Controller
        Dim list As New ListSpec(Of RemoteControlSentCommand)("ec-c3-list-spec",
            Function(r) r.Time.UtcTicks.ToString(CultureInfo.InvariantCulture) & "-" & ExternalControlRowIds.Device("c3", r.TargetDeviceId & "|" & r.Verb),
            Function(ct) Task.FromResult(Of IReadOnlyList(Of RemoteControlSentCommand))(runtime.SentNewestFirst())) With {
            .Columns = New ListColumn(Of RemoteControlSentCommand)() {
                New ListColumn(Of RemoteControlSentCommand)("time", Localization.T("Время"),
                    Function(r) r.Time.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)) With {
                    .LtrValue = True, .MinWidth = 130, .Weight = 1},
                New ListColumn(Of RemoteControlSentCommand)("device", Localization.T("Устройство"),
                    Function(r) If(String.IsNullOrEmpty(r.TargetDeviceName), ExternalControlModel.CutWithDots(r.TargetDeviceId, 8), r.TargetDeviceName)) With {
                    .Weight = 2, .MinWidth = 130},
                New ListColumn(Of RemoteControlSentCommand)("request", Localization.T("Запрос"),
                    Function(r) VerbText(runtime, r.Verb)) With {
                    .Weight = 3, .MinWidth = 160},
                New ListColumn(Of RemoteControlSentCommand)("result", Localization.T("Результат"),
                    Function(r) ExternalControlWords.OutcomeWord(r.OutcomeToken)) With {
                    .Weight = 1, .MinWidth = 110, .Tone = Function(r) OutcomeTone(r.OutcomeToken)}},
            .Empty = Function() New EmptyState(W(ExternalControlKeys.C3Empty))}
        Return New SettingGroup("ec-c3", W(ExternalControlKeys.C3)) With {
            .InitiallyOpen = False,
            .Rows = New SettingBase() {New ListSetting("ec-c3-list", W(ExternalControlKeys.C3)) With {.List = list, .MaxRows = 10}}}
    End Function

    Private Shared Function ChosenSummary(runtime As ExternalControlControllerHost) As String
        Dim chosen As RemoteControlTargetDevice = runtime.ChosenDevice()
        Return If(chosen Is Nothing, String.Empty, ExternalControlModel.TargetDeviceName(chosen))
    End Function

    Private Shared Function WaitingText(runtime As ExternalControlControllerHost) As String
        Dim chosen As RemoteControlTargetDevice = runtime.ChosenDevice()
        Dim readDelay As Func(Of RemoteControlTargetDevice, Integer?) = runtime.DriveDelayMinutes
        If chosen IsNot Nothing AndAlso readDelay IsNot Nothing Then
            Dim minutes As Integer? = readDelay.Invoke(chosen)
            If minutes.HasValue Then Return ExternalControlWords.TextF(ExternalControlKeys.WaitingGd, minutes.Value)
        End If
        Return W(ExternalControlKeys.Waiting)
    End Function

    ''' <summary>The summary of a sent verb for a C3 line: the offered manifest's summary, else the verb name (the manifest is the
    ''' only place the target's own words reached this window).</summary>
    Private Shared Function VerbText(runtime As ExternalControlControllerHost, verbName As String) As String
        Dim manifest As RemoteControlOfferedManifest = runtime.OfferedManifest()
        If manifest IsNot Nothing Then
            For Each verb As RemoteControlOfferedVerb In manifest.Verbs
                If verb IsNot Nothing AndAlso String.Equals(verb.Name, verbName, StringComparison.Ordinal) AndAlso
                   verb.Summary.Length > 0 Then Return verb.Summary
            Next
        End If
        Return If(String.IsNullOrEmpty(verbName), "-", verbName)
    End Function

    Private Shared Function AnswerTone(outcome As RemoteControlSendOutcome) As Tone
        If outcome Is Nothing OrElse outcome.Answer Is Nothing Then Return Tone.Neutral
        Select Case outcome.Answer.Status
            Case RemoteControlStatus.Done, RemoteControlStatus.Accepted : Return Tone.Ok
            Case RemoteControlStatus.Failed, RemoteControlStatus.Refused : Return Tone.Danger
            Case Else : Return Tone.Warning
        End Select
    End Function

    Friend Shared Function AlwaysQuestion(deviceName As String) As QuestionDialog
        Return ExternalControlDialogs.AlwaysQuestion(deviceName)
    End Function

    Private Shared Sub SaveFailed()
        AppFileLogger.WriteLine("External control page: a setting change was not saved.")
    End Sub

End Class
#End If
