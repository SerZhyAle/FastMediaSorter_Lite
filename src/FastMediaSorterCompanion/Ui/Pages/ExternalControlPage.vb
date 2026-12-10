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

    Private Const LogTail As Integer = 200
    Private Const FullLogTail As Integer = 5000
    Private Const SummaryCut As Integer = 100

    Private Shared Function W(key As String) As String
        Return ExternalControlWords.Text(key)
    End Function

    Friend Shared Function Node(ctx As ManagerPageContext) As PageNode
        Return New PageNode("external-control", W(ExternalControlKeys.Name), "action.adjust") With {   ' ICON_MAP row 9: feature.external-control when the file exists
            .IdentityInk = "settingsNavResources",
            .Purpose = Localization.T("Ваши устройства присылают этой программе команды; выполняется только то, что вы разрешили."),
            .Part = "exchange-account",
            .HelpId = "share-settings.external-control",
            .Keywords = New String() {Localization.T("команды"), Localization.T("удалённое управление")},
            .Availability = Function() If(ctx.ExchangeGateOpen AndAlso If(ctx.AccountStatus()?.Configured, False),
                                          Availability.Ready, Availability.Absent),
            .Content = Function() Build(ctx, ctx.ExternalControlPorts())}
    End Function

    Private Shared Function Build(ctx As ManagerPageContext, ports As ExternalControlPorts) As SettingsPage
        Dim entry As Func(Of ExternalControlEntry) = Function() If(ports.Entries Is Nothing, Nothing, ports.Entries.Invoke().FirstOrDefault())
        Dim listening As Func(Of Boolean) = Function() ports.Switch IsNot Nothing AndAlso ports.Switch.IsOn
        Dim groups As New List(Of SettingGroup) From {
            DeviceGroup(ports, entry),
            WaitingGroup(ports),
            ControllersGroup(ports, entry, listening),
            VerbsGroup(ports),
            RecentGroup(ports)}
        ' FMSWIN-0625 P6 (WINDOW.md section 4): a product that is both shows the target sections T1 to T5 and then the
        ' controller sections C1 to C3 - nothing between them, no other order.
        If ports.Controller IsNot Nothing Then
            Dim c2Open As Boolean = False
            groups.Add(DevicesToControlGroup(ports, Sub() c2Open = True))
            groups.Add(ChosenDeviceGroup(ports, Function() c2Open))
            groups.Add(SentGroup(ports))
        End If
        Return New SettingsPage With {
            .RefreshEvery = TimeSpan.FromSeconds(3),
            .Subscribe = Function(changed) Subscribe(ctx, ports, changed),
            .Groups = groups.ToArray()}
    End Function

    ''' <summary>Switch, pending list and agent: the events today's two surfaces follow (ExternalControlForm.vb:209-210).</summary>
    Private Shared Function Subscribe(ctx As ManagerPageContext, ports As ExternalControlPorts, changed As Action) As IDisposable
        If changed Is Nothing Then Return Nothing
        Dim dispatcher As System.Windows.Threading.Dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher
        Dim post As Action = Sub() dispatcher.BeginInvoke(changed)
        Dim onSwitch As EventHandler = Sub(s, e) post()
        Dim onPending As EventHandler = Sub(s, e) post()
        Dim onController As EventHandler = Sub(s, e) post()
        If ports.Switch IsNot Nothing Then AddHandler ports.Switch.Changed, onSwitch
        If ports.Pending IsNot Nothing Then AddHandler ports.Pending.Changed, onPending
        If ports.Controller IsNot Nothing Then AddHandler ports.Controller.Changed, onController
        Dim account As IDisposable = ctx.SubscribeAccount(changed)
        Return New Unsubscribe(Sub()
                                   If ports.Switch IsNot Nothing Then RemoveHandler ports.Switch.Changed, onSwitch
                                   If ports.Pending IsNot Nothing Then RemoveHandler ports.Pending.Changed, onPending
                                   If ports.Controller IsNot Nothing Then RemoveHandler ports.Controller.Changed, onController
                                   account?.Dispose()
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

    Private Shared Function DeviceGroup(ports As ExternalControlPorts, entry As Func(Of ExternalControlEntry)) As SettingGroup
        Dim choice As Func(Of ExternalControlStateChoice) =
            Function()
                Dim e = entry()
                Return ExternalControlModel.ChooseState(ports.Switch IsNot Nothing AndAlso ports.Switch.IsOn, If(e Is Nothing, 0, 1),
                                                        e IsNot Nothing AndAlso e.NeedsSignIn IsNot Nothing AndAlso e.NeedsSignIn.Invoke(),
                                                        e IsNot Nothing AndAlso e.HasLiveStream IsNot Nothing AndAlso e.HasLiveStream.Invoke())
            End Function
        Dim toAccount As Func(Of CommandContext, Task) =
            Function(c)
                c.Session.Navigate("exchange-account", "acc-state")
                Return Task.CompletedTask
            End Function
        Dim signIn As New KitCommand("ec-sign-in", W(ExternalControlKeys.SignIn), toAccount) With {.Glyph = "nav.forward"}
        Dim openExchange As New KitCommand("ec-open-exchange", W(ExternalControlKeys.OpenExchange), toAccount) With {.Glyph = "nav.forward"}

        Return New SettingGroup("ec-device", W(ExternalControlKeys.T1)) With {
            .InitiallyOpen = True,
            .Rows = New SettingBase() {
                New BoolSetting("ec-switch", W(ExternalControlKeys.Switch)) With {
                    .Key = ExchangeCommandSwitchNames.ShareManager,
                    .Description = W(ExternalControlKeys.SwitchNote),
                    .Read = Function() ports.Switch.IsOn,
                    .Write = Sub(v)
                                 If Not ports.Switch.SetByPerson(v) Then
                                     SaveFailed()
                                 End If
                             End Sub,
                    .DefaultValue = Function() False},
                New StateSetting("ec-state", Localization.T("Состояние")) With {
                    .Text = Function() W(choice().StateKey),
                    .State = Function() StateOf(choice(), signIn, openExchange)},
                New InfoSetting("ec-server", Localization.T("Сервер обмена")) With {
                    .Description = Localization.T("Команды приходят через этот сервер."),
                    .Value = Function() If(entry()?.DisplayName, ""),
                    .IsData = True}}}
    End Function

    Private Shared Function StateOf(c As ExternalControlStateChoice, signIn As KitCommand, openExchange As KitCommand) As Availability
        Dim text As String = W(c.StateKey)
        Select Case c.State
            Case ExternalControlState.Off : Return Availability.Off(text, Nothing)
            Case ExternalControlState.NoServer : Return Availability.Broken(text, openExchange)
            Case ExternalControlState.SignIn : Return Availability.Broken(text, signIn)
            Case ExternalControlState.Offline : Return Availability.Broken(text, Nothing)
            Case Else : Return Availability.Ready
        End Select
    End Function

    Private Shared Sub SaveFailed()
        AppFileLogger.WriteLine("External control page: a setting change was not saved.")
    End Sub

    ' ---- T2 ec-waiting ------------------------------------------------------------------------------------

    Private Shared Function WaitingGroup(ports As ExternalControlPorts) As SettingGroup
        Return New SettingGroup("ec-waiting", W(ExternalControlKeys.T2)) With {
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
        Return New ActionSetting("ecq-" & k, r.Title) With {
            .Description = String.Join(Environment.NewLine, lines),
            .Commands = New KitCommand() {
                New KitCommand("ecq-" & k & "-allow", W(ExternalControlKeys.Allow), answer(True)) With {.Glyph = "action.confirm"},
                New KitCommand("ecq-" & k & "-decline", W(ExternalControlKeys.Decline), answer(False)) With {.Glyph = "action.cancel"}}}
    End Function

    ' ---- T3 ec-controllers --------------------------------------------------------------------------------

    Private Shared Function ControllersGroup(ports As ExternalControlPorts, entry As Func(Of ExternalControlEntry),
                                             listening As Func(Of Boolean)) As SettingGroup
        Return New SettingGroup("ec-controllers", W(ExternalControlKeys.T3)) With {
            .InitiallyOpen = True,
            .Description = Localization.T("Отметьте устройства своей учётной записи, которым можно присылать команды, и выберите, что именно им можно."),
            .DynamicRows = Function() ControllerRows(ports, entry(), listening())}
    End Function

    Private Shared Function ControllerRows(ports As ExternalControlPorts, e As ExternalControlEntry, listening As Boolean) As SettingBase()
        If Not listening Then
            Return New SettingBase() {New InfoSetting("ec-t3-off", Localization.T("Устройства")) With {.Value = Function() W(ExternalControlKeys.T3Off)}}
        End If
        Dim controllers As IReadOnlyList(Of ExternalControlController) =
            If(e Is Nothing OrElse e.Controllers Is Nothing, Array.Empty(Of ExternalControlController)(), e.Controllers.Invoke())
        If controllers.Count = 0 Then
            Return New SettingBase() {New InfoSetting("ec-t3-empty", Localization.T("Устройства")) With {.Value = Function() W(ExternalControlKeys.T3Empty)}}
        End If
        Dim verbList As IReadOnlyList(Of RemoteControlVerbInfo) = If(ports.Verbs Is Nothing, Array.Empty(Of RemoteControlVerbInfo)(), ports.Verbs.Invoke())
        Dim classes As IReadOnlyList(Of ExternalControlClassRow) = ExternalControlModel.ClassRows(verbList, ports.VerbSummary)
        Dim rows As New List(Of SettingBase)
        For Each d In controllers
            rows.AddRange(DeviceRows(e, d, classes))
        Next
        Return rows.ToArray()
    End Function

    Private Shared Function DeviceRows(e As ExternalControlEntry, d As ExternalControlController,
                                       classes As IReadOnlyList(Of ExternalControlClassRow)) As IEnumerable(Of SettingBase)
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
                End If
            End Sub
        Dim result As New List(Of SettingBase) From {
            New InfoSetting("ecd-" & k & "-head", ExternalControlModel.DeviceDisplayName(d)) With {
                .Value = Function() ExternalControlModel.DeviceCaption(d),
                .Tone = Function() If(d.IsOnline, Tone.Ok, Tone.Neutral)},
            New BoolSetting("ecd-" & k & "-tick", W(ExternalControlKeys.AllowDevice)) With {
                .Read = Function() grant() IsNot Nothing,
                .Write = Sub(v)
                             Dim edit As Func(Of RemoteControlSettings, RemoteControlSettings)
                             If v Then
                                 edit = Function(s As RemoteControlSettings) ExternalControlModel.Tick(s, e.Id, d.DeviceId, d.KeyId, d.DeviceName)
                             Else
                                 edit = Function(s As RemoteControlSettings) ExternalControlModel.Untick(s, e.Id, d.DeviceId)
                             End If
                             write(edit)
                         End Sub}}
        For Each cls In classes
            result.Add(ClassRow(e, d, k, cls, grant, write))
        Next
        Return result
    End Function

    Private Shared Function ClassRow(e As ExternalControlEntry, d As ExternalControlController, k As String, cls As ExternalControlClassRow,
                                     grant As Func(Of RemoteControlGrant),
                                     write As Action(Of Func(Of RemoteControlSettings, RemoteControlSettings))) As SettingBase
        Dim risk As RemoteControlRisk = cls.Risk
        Dim asks As Boolean = ExternalControlModel.NeedsAlwaysConfirmation(risk, ExternalControlChoice.Always)
        Dim current As Func(Of ExternalControlChoice) = Function() ExternalControlModel.ChoiceOf(grant(), risk)
        Dim id As String = "ecd-" & k & "-c" & CInt(risk).ToString(CultureInfo.InvariantCulture)
        Dim apply As Action(Of ExternalControlChoice) =
            Sub(choice) write(Function(s) ExternalControlModel.ApplyChoice(s, e.Id, d.DeviceId, risk, choice))
        Return New ChoiceSetting(id, ExternalControlWords.ClassName(risk)) With {
            .Style = ChoiceStyle.Radio,
            .Description = cls.SummaryLine(SummaryCut),
            .Availability = Function() If(grant() IsNot Nothing, Availability.Ready, Availability.Absent),
            .VisibleWhen = Function() grant() IsNot Nothing,
            .Choices = Function() Items(asks, current()),
            .Read = Function() ChoiceId(current()),
            .Write = Sub(v)
                         Dim c As ExternalControlChoice = ChoiceOfId(v)
                         If asks AndAlso c = ExternalControlChoice.Always Then Return
                         apply(c)
                     End Sub,
            .Command = If(Not asks, Nothing,
                New KitCommand(id & "-always", W(ExternalControlKeys.Always) & "..",
                    Function(c)
                        apply(ExternalControlChoice.Always)
                        Return c.Session.RefreshAsync()
                    End Function) With {
                    .Glyph = "action.confirm",
                    .Availability = Function() If(current() = ExternalControlChoice.Always, Availability.Absent, Availability.Ready),
                    .Confirm = Function(c) AlwaysQuestion(ExternalControlModel.DeviceDisplayName(d))})}
    End Function

    Private Shared Function Items(asks As Boolean, current As ExternalControlChoice) As ChoiceItem()
        Dim list As New List(Of ChoiceItem) From {
            New ChoiceItem("no-access", W(ExternalControlKeys.NoAccess)),
            New ChoiceItem("ask", W(ExternalControlKeys.Ask))}
        If Not asks OrElse current = ExternalControlChoice.Always Then list.Add(New ChoiceItem("always", W(ExternalControlKeys.Always)))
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

    ' ---- T4 ec-verbs --------------------------------------------------------------------------------------

    Private Shared Function VerbsGroup(ports As ExternalControlPorts) As SettingGroup
        Dim readVerbs As Func(Of IReadOnlyList(Of RemoteControlVerbInfo)) =
            Function() If(ports.Verbs Is Nothing, Array.Empty(Of RemoteControlVerbInfo)(), ports.Verbs.Invoke())
        Dim verbs As New ListSpec(Of RemoteControlVerbInfo)("ec-verb-list-spec", Function(v) v.Name,
            Function(ct) Task.FromResult(Of IReadOnlyList(Of RemoteControlVerbInfo))(
                readVerbs().OrderBy(Function(v) v.Risk).ThenBy(Function(v) v.Name, StringComparer.Ordinal).ToList())) With {
            .Columns = New ListColumn(Of RemoteControlVerbInfo)() {
                New ListColumn(Of RemoteControlVerbInfo)("verb", Localization.T("Команда"),
                    Function(v) If(ports.VerbSummary Is Nothing, v.Name, If(ports.VerbSummary.Invoke(v.Name), v.Name))) With {.Weight = 3, .MinWidth = 200, .Required = True, .Sortable = False},
                New ListColumn(Of RemoteControlVerbInfo)("class", Localization.T("Вид"),
                    Function(v) ExternalControlWords.ClassName(v.Risk)) With {.Weight = 3, .MinWidth = 160, .Sortable = False},
                New ListColumn(Of RemoteControlVerbInfo)("asks", Localization.T("На этом устройстве"),
                    Function(v) If(v.Confirm = RemoteControlConfirm.Device, W(ExternalControlKeys.AsksHere), "")) With {
                    .Weight = 2, .MinWidth = 160, .Sortable = False}}}
        Return New SettingGroup("ec-verbs", W(ExternalControlKeys.T4)) With {
            .InitiallyOpen = False,
            .Description = Localization.T("Команды, которые другое устройство может попросить выполнить. Что из них разрешено, выбирается выше."),
            .VisibleWhen = Function() readVerbs().Count > 0,
            .Rows = New SettingBase() {New ListSetting("ec-verb-list", W(ExternalControlKeys.T4)) With {.List = verbs, .MaxRows = 12}}}
    End Function

    ' ---- T5 ec-recent -------------------------------------------------------------------------------------

    Private Shared Function LogSpec(ports As ExternalControlPorts, id As String, tail As Integer, maximum As Integer) As ListSpec(Of LogRow)
        Return New ListSpec(Of LogRow)(id, Function(r) r.Key,
            Function(ct) Task.Run(Function() LogRow.Read(ports, tail, maximum), ct)) With {
            .Columns = New ListColumn(Of LogRow)() {
                New ListColumn(Of LogRow)("time", Localization.T("Время"),
                    Function(r) r.Line.Time.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)) With {
                    .LtrValue = True, .MinWidth = 130, .Weight = 1, .Sortable = False},
                New ListColumn(Of LogRow)("device", Localization.T("Устройство"), Function(r) r.Who) With {.Weight = 2, .MinWidth = 130, .Sortable = False},
                New ListColumn(Of LogRow)("request", Localization.T("Запрос"),
                    Function(r) If(String.IsNullOrEmpty(r.Line.Verb), "", If(ports.VerbSummary(r.Line.Verb), r.Line.Verb))) With {
                    .Weight = 3, .MinWidth = 160, .Sortable = False},
                New ListColumn(Of LogRow)("result", Localization.T("Результат"),
                    Function(r) ExternalControlWords.OutcomeWord(r.Line.Outcome)) With {
                    .Weight = 1, .MinWidth = 110, .Sortable = False, .Tone = Function(r) OutcomeTone(r.Line.Outcome)}},
            .Empty = Function() New EmptyState(W(ExternalControlKeys.T5Empty))}
    End Function

    Private Shared Function OutcomeTone(token As String) As Tone
        Select Case token
            Case ExternalControlKeys.OutcomeDone, ExternalControlKeys.OutcomeAccepted : Return Tone.Ok
            Case ExternalControlKeys.OutcomeFailed, ExternalControlKeys.OutcomeSealedFailed : Return Tone.Danger
            Case Else : Return Tone.Warning
        End Select
    End Function

    Private Shared Function RecentGroup(ports As ExternalControlPorts) As SettingGroup
        Return New SettingGroup("ec-recent", W(ExternalControlKeys.T5)) With {
            .InitiallyOpen = True,
            .Description = Localization.T("Что просили другие устройства и что программа ответила. Здесь последние записи; журнал целиком открывается кнопкой ниже."),
            .Rows = New SettingBase() {
                New ListSetting("ec-log-list", W(ExternalControlKeys.T5)) With {
                    .List = LogSpec(ports, "ec-log-list-spec", LogTail, ExternalControlModel.RecentLineLimit), .MaxRows = 10}},
            .Commands = New KitCommand() {
                New KitCommand("ec-open-log", W(ExternalControlKeys.OpenLog),
                    Function(c) c.Session.ShowAsync(LogDialog(ports))) With {.Glyph = "nav.forward"}}}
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
    ''' and the answer shown under the verb - its data, or the refusal row of item GE, never the answer's message.</summary>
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
                    .LtrValue = True, .MinWidth = 130, .Weight = 1, .Sortable = False},
                New ListColumn(Of RemoteControlSentCommand)("device", Localization.T("Устройство"),
                    Function(r) If(String.IsNullOrEmpty(r.TargetDeviceName), ExternalControlModel.CutWithDots(r.TargetDeviceId, 8), r.TargetDeviceName)) With {
                    .Weight = 2, .MinWidth = 130, .Sortable = False},
                New ListColumn(Of RemoteControlSentCommand)("request", Localization.T("Запрос"),
                    Function(r) VerbText(runtime, r.Verb)) With {
                    .Weight = 3, .MinWidth = 160, .Sortable = False},
                New ListColumn(Of RemoteControlSentCommand)("result", Localization.T("Результат"),
                    Function(r) ExternalControlWords.OutcomeWord(r.OutcomeToken)) With {
                    .Weight = 1, .MinWidth = 110, .Sortable = False, .Tone = Function(r) OutcomeTone(r.OutcomeToken)}},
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
    Private Sub New(line As ExternalControlLogLine, key As String, who As String)
        Me.Line = line : Me.Key = key : Me.Who = who
    End Sub

    ''' <summary>Newest first by the line's own time, then the later-written first; at most maximum rows; a line not
    ''' in the log's shape is skipped (the rules of ExternalControlModel.RecentLines, :380-396).</summary>
    Friend Shared Function Read(ports As ExternalControlPorts, tail As Integer, maximum As Integer) As IReadOnlyList(Of LogRow)
        Dim raw As IReadOnlyList(Of String) = If(ports.ReadLog(tail), Array.Empty(Of String)())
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
            rows.Add(New LogRow(p.Line, ExternalControlLogRow.Key(p.Line, n), ExternalControlModel.LogWho(p.Line)))
        Next
        Return rows
    End Function
End Class
