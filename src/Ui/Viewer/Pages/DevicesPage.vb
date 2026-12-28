#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>Page `devices` (20-E1, structure/v-settings-a.md section 9): exchange server accounts and other devices'
''' folders that can be attached as resources. Absent while ExchangeFeatures.IsEnabled() is False.</summary>
Friend NotInheritable Class DevicesPage

    Private Sub New()
    End Sub

    Friend Shared Function Node(ctx As ViewerPageContext) As PageNode
        Return New PageNode("devices", ExchangeResourceText.SectionTitle(), "content.devices") With {
            .IdentityInk = "settingsNavResources",
            .Part = "exchange-account",
            .Purpose = Localization.T("Учётные записи сервера обмена на этом компьютере и папки ваших устройств, которые можно подключить как ресурсы."),
            .HelpId = "settings.devices",
            .Availability = Function() If(ctx.Host.IsExchangeEnabled(), Availability.Ready, Availability.Absent),
            .Content = Function() Build(ctx, ctx.Host.CreateDevicesBackend())}
    End Function

    Friend Shared Function Build(ctx As ViewerPageContext, backend As IDevicesPageBackend) As ListPage
        Dim noSelection As String = Localization.T("Выберите учётную запись в списке")
        Dim activeSession As IPageSession = Nothing

        Dim entryIdOf As Func(Of CommandContext, String) =
            Function(c As CommandContext)
                If c IsNot Nothing AndAlso c.SelectedRows IsNot Nothing AndAlso c.SelectedRows.Count > 0 Then
                    Dim row As DeviceListRow = TryCast(c.SelectedRows(0), DeviceListRow)
                    If row IsNot Nothing AndAlso Not String.IsNullOrEmpty(row.EntryId) Then Return row.EntryId
                End If
                Return backend.SoleEntryId()
            End Function

        Dim isOnline As Func(Of CommandContext, Boolean) =
            Function(c)
                Dim id As String = entryIdOf(c)
                Return Not String.IsNullOrEmpty(id) AndAlso backend.AgentStateOf(id) = ExchangeAgentState.Online
            End Function

        Dim canSignInAgain As Func(Of CommandContext, Boolean) =
            Function(c)
                Dim id As String = entryIdOf(c)
                If String.IsNullOrEmpty(id) Then Return False
                Dim st As ExchangeAgentState = backend.AgentStateOf(id)
                Return st = ExchangeAgentState.SignInAgain OrElse st = ExchangeAgentState.PinMismatch OrElse backend.NeedsPinEnrollment(id)
            End Function

        Dim canDiagnose As Func(Of CommandContext, Boolean) =
            Function(c)
                Dim id As String = entryIdOf(c)
                If String.IsNullOrEmpty(id) Then Return False
                Dim st As ExchangeAgentState = backend.AgentStateOf(id)
                Return st = ExchangeAgentState.SignInAgain OrElse st = ExchangeAgentState.PinMismatch OrElse
                       st = ExchangeAgentState.Reconnecting OrElse st = ExchangeAgentState.Connecting
            End Function

        Dim canUpdateAddress As Func(Of CommandContext, Boolean) =
            Function(c)
                Dim id As String = entryIdOf(c)
                Return Not String.IsNullOrEmpty(id) AndAlso backend.MovedAddressOf(id).Length > 0
            End Function

        Dim canStandard As Func(Of CommandContext, Boolean) =
            Function(c)
                Dim id As String = entryIdOf(c)
                Return Not String.IsNullOrEmpty(id) AndAlso backend.OffersSettings(id)
            End Function

        Dim hasEntry As Func(Of CommandContext, Boolean) =
            Function(c) Not String.IsNullOrEmpty(entryIdOf(c))

        Dim barAndMenu As CommandPlace = CommandPlace.Bar Or CommandPlace.RowMenu
        Dim moreAndMenu As CommandPlace = CommandPlace.More Or CommandPlace.RowMenu

        Dim addCommand As New KitCommand("devices_add", ExchangeEntryText.AddButton(),
            Function(c)
                activeSession = c.Session
                Return backend.AddAccountAsync(c.Session)
            End Function) With {
            .Rank = CommandRank.Primary,
            .Place = CommandPlace.Bar,
            .Glyph = "source.exchange-server",
            .Availability = Function() If(ctx.Host.IsExchangeEnabled(), Availability.Ready, Availability.Absent)}

        Dim commandSet As KitCommand() = {
            addCommand,
            New KitCommand("devices_attach_all", ExchangeEntryText.AttachAllButton(),
                Function(c)
                    activeSession = c.Session
                    Return backend.AttachAllAsync(entryIdOf(c), c.Session)
                End Function) With {
                .NeedsSelection = True, .SingleSelection = True, .Place = barAndMenu, .Glyph = "action.reconnect",
                .CanRun = isOnline, .DisabledReason = Function(c) noSelection},
            New KitCommand("devices_sign_in_again", ExchangeEntryText.SignInAgainButton(),
                Function(c)
                    activeSession = c.Session
                    Return backend.SignInAgainAsync(entryIdOf(c), c.Session)
                End Function) With {
                .NeedsSelection = True, .SingleSelection = True, .Place = barAndMenu, .Glyph = "action.reconnect",
                .CanRun = canSignInAgain, .DisabledReason = Function(c) noSelection},
            New KitCommand("devices_diagnose", ConnectionDiagnosisLocalization.DoorButtonText(Localization.CurrentCode),
                Function(c)
                    activeSession = c.Session
                    Return backend.DiagnoseAsync(entryIdOf(c), c.Session)
                End Function) With {
                .NeedsSelection = True, .SingleSelection = True, .Place = barAndMenu, .Glyph = "action.test-connection",
                .CanRun = canDiagnose, .DisabledReason = Function(c) noSelection},
            New KitCommand("devices_update_address", ExchangeEntryText.UpdateAddressButton(),
                Function(c)
                    activeSession = c.Session
                    Return backend.UpdateAddressAsync(entryIdOf(c), c.Session)
                End Function) With {
                .NeedsSelection = True, .SingleSelection = True, .Place = barAndMenu, .Glyph = "action.refresh",
                .CanRun = canUpdateAddress, .DisabledReason = Function(c) noSelection,
                .Confirm = Function(c)
                               Dim id As String = entryIdOf(c)
                               Dim entry As ExchangeEntry = backend.EntryOf(id)
                               Return UpdateAddressQuestion(If(entry?.Server, String.Empty), backend.MovedAddressOf(id))
                           End Function},
            New KitCommand("devices_hand_on", ExchangeEntryText.HandOnButton(),
                Function(c)
                    activeSession = c.Session
                    backend.HandOn(entryIdOf(c), c.Session)
                    Return Task.CompletedTask
                End Function) With {
                .NeedsSelection = True, .SingleSelection = True, .Place = moreAndMenu, .Glyph = "action.copy",
                .CanRun = isOnline, .DisabledReason = Function(c) noSelection},
            New KitCommand("devices_change_password", ExchangeEntryText.ChangePasswordButton(),
                Function(c)
                    activeSession = c.Session
                    Return backend.ChangePasswordAsync(entryIdOf(c), c.Session)
                End Function) With {
                .NeedsSelection = True, .SingleSelection = True, .Place = moreAndMenu, .Glyph = "action.edit",
                .CanRun = isOnline, .DisabledReason = Function(c) noSelection},
            New KitCommand("devices_save_standard", ExchangeEntryText.SaveStandardButton(),
                Function(c)
                    activeSession = c.Session
                    Return backend.SaveStandardAsync(entryIdOf(c), c.Session)
                End Function) With {
                .Place = moreAndMenu, .Glyph = "action.upload",
                .CanRun = canStandard, .DisabledReason = Function(c) noSelection},
            New KitCommand("devices_read_standard", ExchangeEntryText.ReadStandardButton(),
                Function(c)
                    activeSession = c.Session
                    Return backend.ReadStandardAsync(entryIdOf(c), c.Session)
                End Function) With {
                .Place = moreAndMenu, .Glyph = "action.download",
                .CanRun = canStandard, .DisabledReason = Function(c) noSelection},
            New KitCommand("devices_sign_out", ExchangeEntryText.SignOutButton(),
                Function(c)
                    activeSession = c.Session
                    Return backend.SignOutAsync(entryIdOf(c), c.Session)
                End Function) With {
                .Rank = CommandRank.Destructive, .NeedsSelection = True, .SingleSelection = True,
                .Place = moreAndMenu, .Glyph = "nav.exit",
                .CanRun = hasEntry, .DisabledReason = Function(c) noSelection,
                .Confirm = Function(c)
                               Dim entry As ExchangeEntry = backend.EntryOf(entryIdOf(c))
                               Return SignOutQuestion(If(entry?.DisplayName, String.Empty), If(entry?.Login, String.Empty))
                           End Function}}

        Dim list As New ListSpec(Of DeviceListRow)("devices_list", Function(r) r.Key,
            Function(ct) Task.FromResult(backend.LoadRows())) With {
            .Same = Function(a, b) String.Equals(a.Key, b.Key, StringComparison.Ordinal) AndAlso
                                   String.Equals(a.Text, b.Text, StringComparison.Ordinal) AndAlso
                                   String.Equals(a.DeviceText, b.DeviceText, StringComparison.Ordinal) AndAlso
                                   String.Equals(a.StateText, b.StateText, StringComparison.Ordinal) AndAlso
                                   a.Muted = b.Muted AndAlso
                                   IsAttached(a) = IsAttached(b),
            .GroupKey = Function(r) If(r.ViaDrive, ExchangeDevicesList.DriveKey, r.EntryId),
            .GroupCaption = Function(g) backend.GroupCaption(g),
            .GroupOrder = Function() backend.GroupOrder(),
            .Checked = AddressOf IsAttached,
            .SetChecked = Sub(r, wanted)
                              Dim unused As Task = backend.ToggleRowAsync(r, wanted, activeSession)
                          End Sub,
            .CheckCaption = Localization.T("Подключена"),
            .RowTone = Function(r) If(r.Muted, Tone.Neutral, Tone.Neutral),
            .Filter = False,
            .MultiSelect = False,
            .RowRule = False,
            .Sizing = ColumnSizing.Computed,
            .DetailsPlace = DetailsPlace.Beside,
            .Details = Function(r) AccountDetails(backend, r, Sub(s) activeSession = s),
            .Empty = Function() New EmptyState(Localization.T("Сервер обмена ещё не добавлен.")) With {
                .Detail = Localization.T("Укажите адрес, логин и пароль - и здесь появятся все папки вашей учётной записи."),
                .Command = addCommand,
                .Glyph = "source.exchange-server"},
            .Columns = New ListColumn(Of DeviceListRow)() {
                New ListColumn(Of DeviceListRow)("name", Localization.T("Папка"), Function(r) r.Text) With {
                    .MinWidth = 160, .Weight = 2, .Priority = 0, .Required = True, .Trim = ColumnTrim.End, .Sortable = False,
                    .Glyph = Function(r) If(r.Kind = DeviceRowKind.Folder, "content.folder", Nothing)},
                New ListColumn(Of DeviceListRow)("device", Localization.T("Устройство"), Function(r) r.DeviceText) With {
                    .MinWidth = 120, .Weight = 1, .Priority = 1, .Trim = ColumnTrim.End, .Sortable = False,
                    .Secondary = AddressOf DeviceSecondary,
                    .Tone = AddressOf DeviceTone},
                New ListColumn(Of DeviceListRow)("state", Localization.T("Состояние"), Function(r) r.StateText) With {
                    .MinWidth = 140, .Weight = 1, .Priority = 2, .Trim = ColumnTrim.End, .MaxLines = 1, .Sortable = False}},
            .Commands = commandSet}

        Dim ecPorts As ExternalControlPorts = ctx.Host.CreateExternalControlPorts()
        Dim myDevicesGroup As SettingGroup = BuildMyDevicesGroup(backend, ecPorts, Sub(s) activeSession = s)
        Dim ecGroup As SettingGroup = ExternalControlDialogs.SettingsGroup(
            ExchangeCommandSwitchNames.Viewer,
            Function() ecPorts,
            Sub(fromSwitch) ctx.Host.OpenExternalControlWindow(fromSwitch),
            part:="exchange-account")
        Dim accessModeGroup As SettingGroup = BuildAccessModeGroup(backend)

        Return New ListPage With {
            .Subscribe = Function(changed) SubscribeWithSwitch(backend, ecPorts, changed),
            .Above = New SettingGroup() {myDevicesGroup, ecGroup, accessModeGroup},
            .List = list}
    End Function

    Private Shared Function BuildMyDevicesGroup(backend As IDevicesPageBackend,
                                                ecPorts As ExternalControlPorts,
                                                captureSession As Action(Of IPageSession)) As SettingGroup
        Dim addCmd As New KitCommand(ExternalControlElementIds.MyDevicesAdd, ExternalControlWords.Text(ExternalControlKeys.MyDevicesAdd),
            Function(c)
                captureSession(c.Session)
                Return backend.OpenLinkScreenAsync(c.Session)
            End Function) With {
            .Rank = CommandRank.Primary,
            .Glyph = "action.add"}

        Dim logCmd As New KitCommand(ExternalControlElementIds.MyDevicesLog, ExternalControlWords.Text(ExternalControlKeys.MyDevicesLog),
            Function(c)
                captureSession(c.Session)
                Return c.Session.ShowAsync(ExternalControlPage.LogDialog(ecPorts))
            End Function) With {
            .Glyph = "nav.forward"}

        Return New SettingGroup(ExternalControlElementIds.MyDevices, ExternalControlWords.Text(ExternalControlKeys.MyDevices)) With {
            .InitiallyOpen = True,
            .Flow = GroupFlow.OneColumn,
            .ShowRowCount = False,
            .Commands = New KitCommand() {addCmd, logCmd},
            .DynamicRows = Function() BuildMyDevicesRows(backend, captureSession)}
    End Function

    Private Shared Function BuildMyDevicesRows(backend As IDevicesPageBackend,
                                               captureSession As Action(Of IPageSession)) As SettingBase()
        Dim snap As ViewerMyDevicesSnapshot = If(backend.GetMyDevicesSnapshot(), ViewerMyDevicesSnapshot.Empty)
        Dim rows As New List(Of SettingBase)()

        If snap.ShowUpgradeOffer Then
            rows.Add(New ActionSetting(ExternalControlElementIds.MyDevicesUpgradeOffer,
                                       ExternalControlWords.Text(ExternalControlKeys.MyDevicesUpgradeOffer)) With {
                .Commands = New KitCommand() {
                    New KitCommand(ExternalControlElementIds.MyDevicesUpgradeOffer & ".action",
                                   ExternalControlWords.Text(ExternalControlKeys.MyDevicesAdd),
                                   Function(c)
                                       captureSession(c.Session)
                                       Return backend.OpenLinkScreenAsync(c.Session)
                                   End Function) With {.Glyph = "action.add"}}})
        End If

        If snap.ServerNeedsUpdate Then
            rows.Add(New InfoSetting(ExternalControlElementIds.MyDevicesServerUpdate, String.Empty) With {
                .Value = Function() ExternalControlWords.Text(ExternalControlKeys.MyDevicesServerUpdate),
                .Tone = Function() Tone.Warning})
        End If

        If snap.LinkedMembers.Count = 0 Then
            rows.Add(New InfoSetting(ExternalControlElementIds.MyDevicesEmpty, String.Empty) With {
                .Value = Function() ExternalControlWords.Text(ExternalControlKeys.MyDevicesEmpty)})
        Else
            For i As Integer = 0 To snap.LinkedMembers.Count - 1
                Dim idx As Integer = i + 1
                Dim member As ViewerMyDeviceItem = snap.LinkedMembers(i)
                Dim cmds As New List(Of KitCommand)()
                If member.HasOfferedStorage Then
                    Dim entryIdOpen As String = member.EntryId
                    Dim devIdOpen As String = member.DeviceId
                    cmds.Add(New KitCommand(ExternalControlElementIds.MyDeviceOpenFiles(idx),
                                            ExternalControlWords.Text(ExternalControlKeys.MyDevicesOpenFiles),
                                            Function(c)
                                                captureSession(c.Session)
                                                Return backend.OpenPeerFilesAsync(entryIdOpen, devIdOpen, c.Session)
                                            End Function) With {.Glyph = "content.folder"})
                End If
                Dim devIdCtrl As String = member.DeviceId
                cmds.Add(New KitCommand(ExternalControlElementIds.MyDeviceControl(idx),
                                        ExternalControlWords.Text(ExternalControlKeys.MyDevicesControl),
                                        Function(c)
                                            captureSession(c.Session)
                                            backend.OpenPeerControl(devIdCtrl)
                                            Return Task.CompletedTask
                                        End Function) With {.Glyph = "action.adjust"})
                Dim entryIdRm As String = member.EntryId
                Dim devIdRm As String = member.DeviceId
                cmds.Add(New KitCommand(ExternalControlElementIds.MyDeviceRemove(idx),
                                        ExternalControlWords.Text(ExternalControlKeys.MyDevicesRemove),
                                        Function(c)
                                            captureSession(c.Session)
                                            Return backend.RemoveCircleMemberAsync(entryIdRm, devIdRm, c.Session)
                                        End Function) With {.Rank = CommandRank.Destructive, .Glyph = "action.delete"})

                rows.Add(New ActionSetting(ExternalControlElementIds.MyDevice(idx), member.DisplayLabel()) With {
                    .Description = member.PresenceText(),
                    .Commands = cmds.ToArray()})
            Next
        End If

        Dim updateIdx As Integer = 0
        For Each peer As ViewerMyDeviceItem In snap.UnlinkedPeers
            If peer.Status <> ExchangeKitMyDeviceStatus.UpdateNeeded Then Continue For
            updateIdx += 1
            Dim rowId As String = If(updateIdx = 1,
                                     ExternalControlElementIds.MyDevicesUpdateDevice,
                                     ExternalControlElementIds.MyDevicesUpdateDevice & "." & updateIdx.ToString(System.Globalization.CultureInfo.InvariantCulture))
            rows.Add(New InfoSetting(rowId, peer.DisplayLabel()) With {
                .Value = Function() ExternalControlWords.Text(ExternalControlKeys.MyDevicesUpdateDevice),
                .Tone = Function() Tone.Warning})
        Next

        Return rows.ToArray()
    End Function

    Private Shared Function BuildAccessModeGroup(backend As IDevicesPageBackend) As SettingGroup
        Dim modeChoice As New ChoiceSetting(ExternalControlElementIds.AccessMode, ExternalControlWords.Text(ExternalControlKeys.AccessMode)) With {
            .Style = ChoiceStyle.Radio,
            .Choices = Function() New ChoiceItem() {
                New ChoiceItem(RemoteControlAccessModes.Token(RemoteControlAccessMode.Personal),
                               ExternalControlWords.Text(ExternalControlKeys.AccessModePersonal)) With {
                    .AutomationId = ExternalControlElementIds.AccessModePersonal},
                New ChoiceItem(RemoteControlAccessModes.Token(RemoteControlAccessMode.Strict),
                               ExternalControlWords.Text(ExternalControlKeys.AccessModeStrict)) With {
                    .AutomationId = ExternalControlElementIds.AccessModeStrict}},
            .Read = Function() RemoteControlAccessModes.Token(backend.GetAccessMode()),
            .Write = Sub(v)
                         Dim parsed As RemoteControlAccessMode = RemoteControlAccessMode.Strict
                         If RemoteControlAccessModes.TryParse(v, parsed) Then
                             backend.SetAccessMode(parsed)
                         End If
                     End Sub}
        Dim noteRow As New InfoSetting(ExternalControlElementIds.AccessModeNote, String.Empty) With {
            .Value = Function() ExternalControlWords.Text(ExternalControlKeys.AccessModeNote)}

        Return New SettingGroup("access-mode-advanced", ExternalControlWords.Text(ExternalControlKeys.AccessMode)) With {
            .InitiallyOpen = False,
            .Flow = GroupFlow.OneColumn,
            .Rows = New SettingBase() {modeChoice, noteRow}}
    End Function

    Private Shared Function SubscribeWithSwitch(backend As IDevicesPageBackend, ports As ExternalControlPorts, changed As Action) As IDisposable
        Dim inner As IDisposable = backend.Subscribe(changed)
        If changed Is Nothing Then Return inner
        Dim disp As System.Windows.Threading.Dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher
        Dim post As Action = Sub()
                                 Try
                                     disp.BeginInvoke(changed)
                                 Catch
                                 End Try
                             End Sub
        Dim onSwitch As EventHandler = Sub(s, e) post()
        Dim onMode As EventHandler = Sub(s, e) post()
        If ports IsNot Nothing AndAlso ports.Switch IsNot Nothing Then AddHandler ports.Switch.Changed, onSwitch
        If ports IsNot Nothing AndAlso ports.AccessMode IsNot Nothing Then AddHandler ports.AccessMode.Changed, onMode
        Dim circleSub As IDisposable = backend.SubscribeCircle(post)
        Return New CombinedDispose(inner, Sub()
                                              If ports IsNot Nothing AndAlso ports.Switch IsNot Nothing Then RemoveHandler ports.Switch.Changed, onSwitch
                                              If ports IsNot Nothing AndAlso ports.AccessMode IsNot Nothing Then RemoveHandler ports.AccessMode.Changed, onMode
                                              circleSub?.Dispose()
                                          End Sub)
    End Function

    Private NotInheritable Class CombinedDispose
        Implements IDisposable
        Private _inner As IDisposable
        Private _extra As Action
        Friend Sub New(inner As IDisposable, extra As Action)
            _inner = inner : _extra = extra
        End Sub
        Public Sub Dispose() Implements IDisposable.Dispose
            Dim e As Action = Interlocked.Exchange(_extra, Nothing)
            e?.Invoke()
            Dim i As IDisposable = Interlocked.Exchange(_inner, Nothing)
            i?.Dispose()
        End Sub
    End Class

    Friend Shared Function UpdateAddressQuestion(oldAddress As String, newAddress As String) As QuestionDialog
        Return New QuestionDialog("q.devices-update-address", ExchangeResourceText.SectionTitle(),
                                  ExchangeEntryText.UpdateAddressQuestion(oldAddress, newAddress)) With {
            .Severity = Tone.Info,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel),
                New DialogAnswer("ok", ExchangeEntryText.UpdateAddressButton(), AnswerRole.Affirmative) With {.IsDefault = True}}}
    End Function

    Friend Shared Function SignOutQuestion(displayName As String, login As String) As QuestionDialog
        Return New QuestionDialog("q.devices-sign-out", ExchangeResourceText.SectionTitle(),
                                  ExchangeEntryText.SignOutQuestion(displayName, login)) With {
            .Severity = Tone.Warning,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                New DialogAnswer("signout", ExchangeEntryText.SignOutButton(), AnswerRole.Destructive)}}
    End Function

    ''' <summary>What "attach everything listed" could not attach: the folders of each device with the reason of each.</summary>
    Friend Shared Function AttachAllReport(result As ExchangeAttachAllResult) As ReportDialog
        Dim sections As ReportSection() = result.Skipped.
            GroupBy(Function(f)
                        Dim programLabel As String = ExternalControlWords.ProgramDisplayName(f.Product)
                        If programLabel.Length = 0 Then Return f.DeviceName
                        If String.Equals(f.DeviceName, f.Product, StringComparison.Ordinal) Then Return programLabel
                        Return ExternalControlModel.DeviceWithProgram(f.DeviceName, programLabel)
                    End Function, StringComparer.CurrentCultureIgnoreCase).
            Select(Function(g) New ReportSection(g.Key, g.Select(
                Function(f) New ReportLine(f.FolderName, ExchangeResourceText.SkipReason(f)) With {.Tone = Tone.Warning}).ToArray())).ToArray()
        Return New ReportDialog("devices-attach-report", ExchangeResourceText.SectionTitle(), ExchangeEntryText.AttachAllLine(result)) With {
            .Width = DialogWidth.Medium,
            .Severity = Tone.Warning,
            .Sections = sections}
    End Function

    ''' <summary>The report as the interface catalogue draws it.</summary>
    Friend Shared Function SampleAttachAllReport() As ReportDialog
        Return AttachAllReport(New ExchangeAttachAllResult(True, 1, 0, New List(Of ExchangeSkippedFolder) From {
            New ExchangeSkippedFolder("Camera", "Pixel 8", ExchangeAttachOutcome.PinNeeded, deviceOnline:=True),
            New ExchangeSkippedFolder("Photos", "Home PC", ExchangeAttachOutcome.NoAccess, deviceOnline:=False)}))
    End Function

    Private Shared Function IsAttached(row As DeviceListRow) As Boolean
        Return row IsNot Nothing AndAlso row.Kind = DeviceRowKind.Folder AndAlso row.Row IsNot Nothing AndAlso row.Row.Attached
    End Function

    Private Shared Function DeviceSecondary(row As DeviceListRow) As String
        If row Is Nothing OrElse row.Group Is Nothing Then Return String.Empty
        If row.Row IsNot Nothing AndAlso row.Row.State = ExchangeResourceState.SharePaused Then
            Return ExchangeResourceText.SharePaused()
        End If
        Return If(row.Group.Online, Localization.T("в сети"), Localization.T("не в сети"))
    End Function

    Private Shared Function DeviceTone(row As DeviceListRow) As Tone
        If row Is Nothing OrElse row.Group Is Nothing Then Return Tone.Neutral
        Return If(row.Group.Online, Tone.Ok, Tone.Neutral)
    End Function

    Private Shared Function AccountDetails(backend As IDevicesPageBackend, row As DeviceListRow,
                                           captureSession As Action(Of IPageSession)) As SettingGroup()
        If row Is Nothing OrElse String.IsNullOrEmpty(row.EntryId) Then Return Array.Empty(Of SettingGroup)()
        Dim entryId As String = row.EntryId
        If backend.EntryOf(entryId) Is Nothing Then Return Array.Empty(Of SettingGroup)()
        Return New SettingGroup() {
            New SettingGroup("account", Localization.T("Учётная запись")) With {
                .Collapsible = False,
                .Flow = GroupFlow.OneColumn,
                .Rows = New SettingBase() {
                    New InfoSetting("devices_d_server", Localization.T("Сервер")) With {
                        .IsData = True,
                        .LtrValue = True,
                        .Value = Function() If(backend.EntryOf(entryId)?.Server, String.Empty)},
                    New InfoSetting("devices_d_login", Localization.T("Логин")) With {
                        .IsData = True,
                        .LtrValue = True,
                        .Value = Function() If(backend.EntryOf(entryId)?.Login, String.Empty)},
                    New StateSetting("devices_d_state", Localization.T("Связь")) With {
                        .Text = Function() ExchangeEntryText.StateText(backend.AgentStateOf(entryId), backend.AgentLastReasonOf(entryId)),
                        .Tone = Function() AccountStateTone(backend.AgentStateOf(entryId), backend.AgentLastReasonOf(entryId))},
                    New StateSetting("devices_d_auto", ExchangeEntryText.AutoAttachCheckbox()) With {
                        .Description = ExchangeEntryText.AutoAttachNote(),
                        .Text = Function() If(If(backend.EntryOf(entryId)?.AutoAttach, False),
                                              Localization.T("включено"), Localization.T("выключено")),
                        .Tone = Function() If(If(backend.EntryOf(entryId)?.AutoAttach, False), Tone.Ok, Tone.Neutral),
                        .Command = New KitCommand("devices_auto_attach", Localization.T("Включить"),
                            Function(c)
                                captureSession(c.Session)
                                Dim currentlyOn As Boolean = If(backend.EntryOf(entryId)?.AutoAttach, False)
                                Return backend.SetAutoAttachAsync(entryId, Not currentlyOn, c.Session)
                            End Function) With {
                            .LiveCaption = Function() If(If(backend.EntryOf(entryId)?.AutoAttach, False),
                                                         Localization.T("Выключить"), Localization.T("Включить"))}}}}}
    End Function

    Private Shared Function AccountStateTone(state As ExchangeAgentState, Optional lastReason As String = "") As Tone
        Select Case state
            Case ExchangeAgentState.Online : Return Tone.Ok
            Case ExchangeAgentState.Reconnecting
                If String.Equals(lastReason, ConnectionDiagnosisMessages.SessionReplaced.Code, StringComparison.Ordinal) Then Return Tone.Warning
                Return Tone.Neutral
            Case ExchangeAgentState.SignInAgain, ExchangeAgentState.PinMismatch, ExchangeAgentState.UpdateNeeded : Return Tone.Warning
            Case Else : Return Tone.Neutral
        End Select
    End Function

End Class
#End If
