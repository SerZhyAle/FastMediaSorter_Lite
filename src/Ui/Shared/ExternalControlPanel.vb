#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>Per-window-open view state for dual-role External control (<c>view-control</c> vs <c>view-this</c>).</summary>
Friend NotInheritable Class ExternalControlViewUiState
    Friend ActiveView As ExternalControlView
    Friend RequestRefresh As Action
    Friend TargetInitialized As Boolean
End Class

''' <summary>Shared C1 to C3 control panel and two-view switcher builder compiled by both the mainline Viewer and Share Manager.</summary>
Friend NotInheritable Class ExternalControlPanel

    Private Sub New()
    End Sub

    Private Shared Function W(key As String) As String
        Return ExternalControlWords.Text(key)
    End Function

    Friend Shared Function CreateViewState(ports As ExternalControlPorts) As ExternalControlViewUiState
        Dim openedFromSwitch As Boolean = ports IsNot Nothing AndAlso ports.OpenedFromSwitchOn IsNot Nothing AndAlso ports.OpenedFromSwitchOn.Invoke()
        Dim remembered As String = If(ports Is Nothing OrElse ports.LoadLastView Is Nothing, String.Empty, ports.LoadLastView.Invoke())
        Return New ExternalControlViewUiState With {
            .ActiveView = ExternalControlPanelModel.ResolveInitialView(remembered, openedFromSwitch)}
    End Function

    Friend Shared Sub SwitchToThisDevice(ports As ExternalControlPorts, viewState As ExternalControlViewUiState)
        If viewState Is Nothing Then Return
        viewState.ActiveView = ExternalControlView.ThisDevice
        ports?.SaveLastView?.Invoke(ExternalControlPanelModel.ViewToken(ExternalControlView.ThisDevice))
    End Sub

    ''' <summary>True in personal mode with a linked circle: the program accepts commands with no switch and no grant table.</summary>
    Friend Shared Function IsPersonalLinked(ports As ExternalControlPorts) As Boolean
        Return ports IsNot Nothing AndAlso ports.PersonalLinked IsNot Nothing AndAlso ports.PersonalLinked.Invoke()
    End Function

    ''' <summary>T1 in personal mode with a linked circle, in place of the strict switch: what linked devices may do and the way to
    ''' change it ("My devices": strict mode, remove a device).</summary>
    Friend Shared Function PersonalModeRow(isLinked As Func(Of Boolean), openMyDevices As KitCommand) As SettingBase
        Return New InfoSetting("ec-personal", String.Empty) With {
            .Value = Function() W(ExternalControlKeys.AccessModeNote),
            .VisibleWhen = isLinked,
            .Command = openMyDevices}
    End Function

    Friend Shared Function StateTone(state As ExternalControlState) As Tone
        Select Case state
            Case ExternalControlState.Ready : Return Tone.Ok
            Case ExternalControlState.Off : Return Tone.Neutral
            Case Else : Return Tone.Warning
        End Select
    End Function

    Friend Shared Function BuildViewSwitcherGroup(ports As ExternalControlPorts, viewState As ExternalControlViewUiState,
                                                  stateChoice As Func(Of ExternalControlStateChoice)) As SettingGroup
        Return New SettingGroup("ec-view", W(ExternalControlKeys.Name)) With {
            .InitiallyOpen = True,
            .Collapsible = False,
            .Rows = New SettingBase() {
                New ChoiceSetting("ec-view-choice", W(ExternalControlKeys.Name)) With {
                    .Style = ChoiceStyle.Radio,
                    .Choices = Function() New ChoiceItem() {
                        New ChoiceItem(ExternalControlKeys.ViewControl, W(ExternalControlKeys.ViewControl)) With {.AutomationId = ExternalControlKeys.ViewControl},
                        New ChoiceItem(ExternalControlKeys.ViewThis, W(ExternalControlKeys.ViewThis)) With {.AutomationId = ExternalControlKeys.ViewThis}},
                    .Read = Function() ExternalControlPanelModel.ViewToken(viewState.ActiveView),
                    .Write = Sub(v)
                                 Dim nextView As ExternalControlView = ExternalControlPanelModel.ResolveInitialView(v, False)
                                 If nextView <> viewState.ActiveView Then
                                     viewState.ActiveView = nextView
                                     ports?.SaveLastView?.Invoke(ExternalControlPanelModel.ViewToken(nextView))
                                     viewState.RequestRefresh?.Invoke()
                                 End If
                             End Sub},
                New InfoSetting(ExternalControlElementIds.ViewState, String.Empty) With {
                    .Value = Function() W(stateChoice().StateKey),
                    .Tone = Function() StateTone(stateChoice().State),
                    .VisibleWhen = Function() viewState.ActiveView = ExternalControlView.ControlOthers}}}
    End Function

    Friend Shared Function BuildC1Group(ports As ExternalControlPorts, viewState As ExternalControlViewUiState,
                                        hasUsableAccount As Func(Of Boolean), supportsDrive As Boolean,
                                        openExchange As KitCommand) As SettingGroup
        Dim runtime As ExternalControlControllerHost = ports.Controller
        Return New SettingGroup(ExternalControlKeys.C1, W(ExternalControlKeys.C1)) With {
            .InitiallyOpen = True,
            .VisibleWhen = Function() viewState.ActiveView = ExternalControlView.ControlOthers,
            .Summary = Function() ChosenSummary(runtime),
            .DynamicRows = Function() BuildC1Rows(runtime, viewState, hasUsableAccount, supportsDrive, openExchange)}
    End Function

    Private Shared Function BuildC1Rows(runtime As ExternalControlControllerHost, viewState As ExternalControlViewUiState,
                                        hasUsableAccount As Func(Of Boolean), supportsDrive As Boolean,
                                        openExchange As KitCommand) As SettingBase()
        If Not viewState.TargetInitialized Then
            viewState.TargetInitialized = True
            runtime.EnsureInitialTargetPicked()
        End If
        Dim ordered As IReadOnlyList(Of ExternalControlTargetItem) = ExternalControlPanelModel.OrderTargets(runtime.DevicesNow())
        If ordered.Count = 0 Then
            If Not hasUsableAccount() Then
                Dim key As String = ExternalControlKeys.C1NoAccountKey(supportsDrive)
                Return New SettingBase() {
                    New InfoSetting(key, String.Empty) With {
                        .Value = Function() W(key),
                        .Command = openExchange}}
            End If
            Return New SettingBase() {
                New InfoSetting(ExternalControlKeys.C1Empty, String.Empty) With {
                    .Value = Function() W(ExternalControlKeys.C1Empty)}}
        End If

        Dim rows As New List(Of SettingBase)()
        Dim reachable As New List(Of ExternalControlTargetItem)()
        Dim unreachable As New List(Of ExternalControlTargetItem)()
        For Each item As ExternalControlTargetItem In ordered
            If item.IsReachable Then
                reachable.Add(item)
            Else
                unreachable.Add(item)
            End If
        Next

        If reachable.Count > 0 Then
            rows.Add(New ChoiceSetting("c1-picker", W(ExternalControlKeys.C1)) With {
                .Style = ChoiceStyle.Radio,
                .Choices = Function() reachable.Select(
                    Function(item, idx) New ChoiceItem(item.Device.DeviceId, ExternalControlModel.TargetDeviceCaption(item.Device)) With {
                        .AutomationId = ExternalControlElementIds.Device(idx + 1)}).ToArray(),
                .Read = Function()
                            Dim chosen As RemoteControlTargetDevice = runtime.ChosenDevice()
                            Return If(chosen Is Nothing, String.Empty, chosen.DeviceId)
                        End Function,
                .Write = Sub(deviceId)
                             If runtime.Pick(deviceId) Then
                                 Dim ignore = runtime.LoadCommandsAsync(CancellationToken.None)
                                 viewState.RequestRefresh?.Invoke()
                             End If
                         End Sub})

            rows.Add(New InfoSetting("c1-state", Localization.T("Состояние")) With {
                .Value = Function()
                             Dim chosen As RemoteControlTargetDevice = runtime.ChosenDevice()
                             Return If(chosen Is Nothing, String.Empty, runtime.AutoStateLine(chosen.DeviceId))
                         End Function,
                .VisibleWhen = Function()
                                   Dim chosen As RemoteControlTargetDevice = runtime.ChosenDevice()
                                   Return chosen IsNot Nothing AndAlso Not String.IsNullOrEmpty(runtime.AutoStateLine(chosen.DeviceId))
                               End Function})
        End If

        For i As Integer = 0 To unreachable.Count - 1
            Dim item As ExternalControlTargetItem = unreachable(i)
            Dim d As RemoteControlTargetDevice = item.Device
            Dim caption As String = ExternalControlModel.TargetDeviceCaption(d)
            If Not d.CanSeal Then
                caption &= " - " & ConnectionDiagnosisLocalization.GetMessageText("e2e-missing")
            End If
            rows.Add(New InfoSetting(ExternalControlElementIds.Device(reachable.Count + i + 1), ExternalControlModel.TargetDeviceName(d)) With {
                .Value = Function() caption,
                .Tone = Function() Tone.Neutral})
        Next
        Return rows.ToArray()
    End Function

    Friend Shared Function BuildC2Group(ports As ExternalControlPorts, viewState As ExternalControlViewUiState) As SettingGroup
        Dim runtime As ExternalControlControllerHost = ports.Controller
        Return New SettingGroup(ExternalControlKeys.C2, W(ExternalControlKeys.C2)) With {
            .InitiallyOpen = True,
            .VisibleWhen = Function() viewState.ActiveView = ExternalControlView.ControlOthers AndAlso runtime.ChosenDevice() IsNot Nothing,
            .Summary = Function() ChosenSummary(runtime),
            .DynamicRows = Function() BuildC2Rows(runtime)}
    End Function

    Private Shared Function BuildC2Rows(runtime As ExternalControlControllerHost) As SettingBase()
        Dim chosen As RemoteControlTargetDevice = runtime.ChosenDevice()
        If chosen Is Nothing Then Return Array.Empty(Of SettingBase)()
        If Not chosen.CanSeal Then
            Return New SettingBase() {
                New InfoSetting("c2-nokey", Localization.T("Ответ")) With {
                    .Value = Function() ConnectionDiagnosisLocalization.GetMessageText("e2e-missing"),
                    .Tone = Function() Tone.Warning}}
        End If

        Dim manifest As RemoteControlOfferedManifest = runtime.OfferedManifest()
        If manifest Is Nothing Then
            If runtime.AsksRunning > 0 Then
                Return New SettingBase() {
                    New InfoSetting(WaitingKey(runtime), Localization.T("Ответ")) With {
                        .Value = Function() WaitingText(runtime),
                        .Tone = Function() Tone.Neutral}}
            End If
            Return Array.Empty(Of SettingBase)()
        End If

        Dim plan As ExternalControlPanelPlan = CurrentPlan(runtime, chosen, manifest)
        Dim rows As New List(Of SettingBase)()
        Dim expandedVerb As String = runtime.ExpandedVerb()

        For Each grp As ExternalControlPanelGroup In plan.Groups
            Dim grpKey As String = ExternalControlPanelModel.GroupKey(grp.Kind)
            Dim grpRowId As String = If(String.IsNullOrEmpty(grpKey), "g-program", grpKey)
            Dim grpCommands As KitCommand() = BuildGroupCommands(runtime, chosen, grp)
            If grpCommands.Length > 0 Then
                rows.Add(New ActionSetting(grpRowId, grp.Heading) With {
                    .Commands = grpCommands})
            End If

            For Each item As ExternalControlPanelVerb In grp.Verbs
                If item.Kind = ExternalControlVerbKind.VolumeSlider Then
                    Dim volVerb As RemoteControlOfferedVerb = item.Verb
                    rows.Add(New SliderSetting(ExternalControlElementIds.DoCommand("device volume-set"), ExternalControlWords.VolumeCaption()) With {
                        .Minimum = 0,
                        .Maximum = 100,
                        .TickEvery = 10,
                        .Live = False,
                        .ValueText = Function(v) v.ToString(CultureInfo.CurrentCulture) & " %",
                        .Read = Function() runtime.VolumePercent(chosen.DeviceId),
                        .Write = Sub(v)
                                     Dim args As New Dictionary(Of String, String)(StringComparer.Ordinal) From {
                                         {"level", v.ToString(CultureInfo.InvariantCulture)}}
                                     Dim ignore = runtime.SendWithArgsAsync(volVerb, args, CancellationToken.None)
                                 End Sub})
                ElseIf item.Kind = ExternalControlVerbKind.BrightnessSlider Then
                    Dim brVerb As RemoteControlOfferedVerb = item.Verb
                    rows.Add(New SliderSetting(ExternalControlElementIds.DoCommand("device brightness-set"), item.Caption) With {
                        .Minimum = 0,
                        .Maximum = 100,
                        .TickEvery = 10,
                        .Live = False,
                        .ValueText = Function(v) v.ToString(CultureInfo.CurrentCulture) & " %",
                        .Read = Function() runtime.BrightnessPercent(chosen.DeviceId),
                        .Write = Sub(v)
                                     Dim args As New Dictionary(Of String, String)(StringComparer.Ordinal) From {
                                         {"level", v.ToString(CultureInfo.InvariantCulture)}}
                                     Dim ignore = runtime.SendWithArgsAsync(brVerb, args, CancellationToken.None)
                                 End Sub})
                End If
            Next

            If Not String.IsNullOrEmpty(expandedVerb) Then
                Dim openItem As ExternalControlPanelVerb = grp.Verbs.FirstOrDefault(
                    Function(v) v.Verb IsNot Nothing AndAlso String.Equals(v.Verb.Name, expandedVerb, StringComparison.Ordinal))
                If openItem IsNot Nothing Then
                    AppendInlineForm(rows, runtime, chosen, openItem)
                End If
            End If

            AppendListRows(rows, runtime, chosen, grp)

            Dim grpKind As ExternalControlPanelGroupKind = grp.Kind
            Dim lastVerb As String = runtime.GroupVerbOf(chosen.DeviceId, grpKind)
            Dim answerRowId As String = If(Not String.IsNullOrEmpty(lastVerb),
                                           ExternalControlElementIds.Answer(lastVerb),
                                           "answer." & grpRowId)
            rows.Add(New InfoSetting(answerRowId, Localization.T("Ответ")) With {
                .Value = Function()
                             If runtime.GroupAsksRunning(chosen.DeviceId, grpKind) > 0 Then Return WaitingText(runtime)
                             Return ExternalControlModel.AnswerText(runtime.GroupAnswerOf(chosen.DeviceId, grpKind))
                         End Function,
                .Tone = Function()
                            If runtime.GroupAsksRunning(chosen.DeviceId, grpKind) > 0 Then Return Tone.Neutral
                            Return AnswerTone(runtime.GroupAnswerOf(chosen.DeviceId, grpKind))
                        End Function,
                .VisibleWhen = Function() runtime.GroupAsksRunning(chosen.DeviceId, grpKind) > 0 OrElse
                                          runtime.GroupAnswerOf(chosen.DeviceId, grpKind) IsNot Nothing})
        Next
        Return rows.ToArray()
    End Function

    Private Shared Function BuildGroupCommands(runtime As ExternalControlControllerHost,
                                               chosen As RemoteControlTargetDevice,
                                               grp As ExternalControlPanelGroup) As KitCommand()
        Dim cmds As New List(Of KitCommand)()
        For Each item As ExternalControlPanelVerb In grp.Verbs
            Dim verb As RemoteControlOfferedVerb = item.Verb
            If verb Is Nothing Then Continue For
            If String.Equals(verb.Name, RemoteControlPhoneQuestion.CancelVerb, StringComparison.Ordinal) Then
                ' listed only while a question waits; the withdrawal carries the question-id itself (rule 30)
                cmds.Add(New KitCommand(ExternalControlElementIds.DoCommand(verb.Name), item.ButtonCaption,
                    Function(c)
                        runtime.WithdrawQuestion(chosen.DeviceId)
                        Return c.Session.RefreshAsync()
                    End Function))
                Continue For
            End If
            Select Case item.Kind
                Case ExternalControlVerbKind.MediaButtons
                    For Each act As String In New String() {"previous", "play-pause", "next", "stop"}
                        Dim actionToken As String = act
                        Dim btnCaption As String = ExternalControlWords.MediaActionCaption(actionToken)
                        cmds.Add(New KitCommand(ExternalControlElementIds.DoCommandValue(verb.Name, actionToken), btnCaption,
                            Function(c)
                                Dim args As New Dictionary(Of String, String)(StringComparer.Ordinal) From {{"action", actionToken}}
                                Dim ignore = runtime.SendWithArgsAsync(verb, args, CancellationToken.None)
                                Return c.Session.RefreshAsync()
                            End Function))
                    Next
                Case ExternalControlVerbKind.VolumeSlider
                    cmds.Add(New KitCommand(ExternalControlElementIds.DoCommandValue(verb.Name, "mute"), ExternalControlWords.MuteCaption(),
                        Function(c)
                            Dim targetMute As Boolean = Not runtime.VolumeMuted(chosen.DeviceId)
                            Dim args As New Dictionary(Of String, String)(StringComparer.Ordinal) From {
                                {"mute", If(targetMute, "true", "false")}}
                            Dim ignore = runtime.SendWithArgsAsync(verb, args, CancellationToken.None)
                            Return c.Session.RefreshAsync()
                        End Function) With {
                        .Checked = Function() runtime.VolumeMuted(chosen.DeviceId)})
                Case ExternalControlVerbKind.BrightnessSlider, ExternalControlVerbKind.RowAction
                    ' Rendered as a slider or inline on list rows, never as a bare button requiring typed ids.
                Case ExternalControlVerbKind.InlineArgs
                    Dim openVerbName As String = verb.Name
                    cmds.Add(New KitCommand(ExternalControlElementIds.DoCommand(verb.Name), item.ButtonCaption,
                        Function(c)
                            runtime.ToggleExpandedVerb(openVerbName)
                            Return c.Session.RefreshAsync()
                        End Function) With {
                        .Checked = Function() String.Equals(runtime.ExpandedVerb(), openVerbName, StringComparison.Ordinal)})
                Case Else
                    Dim sendConfirm As Func(Of CommandContext, QuestionDialog) = ConfirmOf(chosen, verb, item.Caption)
                    cmds.Add(New KitCommand(ExternalControlElementIds.DoCommand(verb.Name), item.ButtonCaption,
                        Function(c)
                            Dim ignore = runtime.SendWithArgsAsync(verb, Nothing, CancellationToken.None)
                            Return c.Session.RefreshAsync()
                        End Function) With {
                        .Confirm = sendConfirm})
            End Select
        Next
        Return cmds.ToArray()
    End Function

    Private Shared Sub AppendInlineForm(rows As List(Of SettingBase),
                                        runtime As ExternalControlControllerHost,
                                        chosen As RemoteControlTargetDevice,
                                        item As ExternalControlPanelVerb)
        Dim verb As RemoteControlOfferedVerb = item.Verb
        If String.Equals(verb.Name, RemoteControlPhoneQuestion.AskVerb, StringComparison.Ordinal) Then
            AppendQuestionForm(rows, runtime, chosen, item)
            Return
        End If
        Dim fields As New List(Of ExternalControlPanelField)(item.RequiredFields)
        If runtime.ShowMoreArgs() Then fields.AddRange(item.OptionalFields)
        For Each f As ExternalControlPanelField In fields
            Dim argName As String = f.Name
            Dim rowId As String = ExternalControlElementIds.Arg(verb.Name, argName)
            If String.Equals(f.Kind, "bool", StringComparison.OrdinalIgnoreCase) Then
                rows.Add(New BoolSetting(rowId, f.Label) With {
                    .Read = Function()
                                Dim txt As String = runtime.ArgText(verb.Name, argName)
                                If txt.Length = 0 Then Return String.Equals(f.DefaultValue, "true", StringComparison.OrdinalIgnoreCase)
                                Return String.Equals(txt, "true", StringComparison.OrdinalIgnoreCase)
                            End Function,
                    .Write = Sub(v) runtime.SetArgText(verb.Name, argName, If(v, "true", "false"))})
            ElseIf String.Equals(f.Kind, "enum", StringComparison.OrdinalIgnoreCase) AndAlso f.Values.Count > 0 Then
                rows.Add(New ChoiceSetting(rowId, f.Label) With {
                    .Choices = Function() f.Values.Select(Function(v) New ChoiceItem(v, v)).ToArray(),
                    .Read = Function()
                                Dim txt As String = runtime.ArgText(verb.Name, argName)
                                Return If(txt.Length > 0, txt, If(f.DefaultValue.Length > 0, f.DefaultValue, f.Values(0)))
                            End Function,
                    .Write = Sub(v) runtime.SetArgText(verb.Name, argName, v)})
            Else
                rows.Add(New TextSetting(rowId, f.Label) With {
                    .Read = Function()
                                Dim txt As String = runtime.ArgText(verb.Name, argName)
                                Return If(txt.Length > 0, txt, f.DefaultValue)
                            End Function,
                    .Write = Sub(text) runtime.SetArgText(verb.Name, argName, text),
                    .LtrValue = True,
                    .MaxLength = 8192})
            End If
        Next
        Dim actions As New List(Of KitCommand)()
        If item.OptionalFields.Count > 0 Then
            actions.Add(New KitCommand(ExternalControlKeys.More, W(ExternalControlKeys.More),
                Function(c)
                    runtime.ToggleShowMoreArgs()
                    Return c.Session.RefreshAsync()
                End Function) With {
                .Checked = Function() runtime.ShowMoreArgs()})
        End If
        actions.Add(New KitCommand(ExternalControlKeys.Send, W(ExternalControlKeys.Send),
            Function(c)
                Dim argsToSend As New Dictionary(Of String, String)(StringComparer.Ordinal)
                For Each f As ExternalControlPanelField In fields
                    Dim txt As String = runtime.ArgText(verb.Name, f.Name)
                    If String.IsNullOrEmpty(txt) AndAlso f.Required Then
                        If String.Equals(f.Kind, "bool", StringComparison.OrdinalIgnoreCase) Then
                            txt = If(String.Equals(f.DefaultValue, "true", StringComparison.OrdinalIgnoreCase), "true", "false")
                        ElseIf String.Equals(f.Kind, "enum", StringComparison.OrdinalIgnoreCase) AndAlso f.Values.Count > 0 Then
                            txt = If(f.DefaultValue.Length > 0, f.DefaultValue, f.Values(0))
                        ElseIf f.DefaultValue.Length > 0 Then
                            txt = f.DefaultValue
                        End If
                    End If
                    If Not String.IsNullOrEmpty(txt) Then argsToSend(f.Name) = txt
                Next
                Dim ignore = runtime.SendWithArgsAsync(verb, argsToSend, CancellationToken.None)
                Return c.Session.RefreshAsync()
            End Function) With {
            .Rank = CommandRank.Primary,
            .Glyph = "action.confirm",
            .Confirm = ConfirmOf(chosen, verb, item.Caption)})
        rows.Add(New ActionSetting("arg-actions." & ExternalControlElementIds.VerbSlug(verb.Name), item.Caption) With {
            .SearchOnlyCaption = True,
            .Commands = actions.ToArray()})
    End Sub

    ''' <summary>The `device ask` fields (rule 30): the question, two to four answers (the manifest's one string array, one row
    ''' per answer) and, behind `more`, the timeout. No `question-id` field: the controller chooses it.</summary>
    Private Shared Sub AppendQuestionForm(rows As List(Of SettingBase),
                                          runtime As ExternalControlControllerHost,
                                          chosen As RemoteControlTargetDevice,
                                          item As ExternalControlPanelVerb)
        Const QuestionArg As String = "question"
        Const OptionsArg As String = "options"
        Const TimeoutArg As String = "timeout-seconds"
        Dim verbName As String = item.Verb.Name
        Dim answerArgs As String() = Enumerable.Range(1, RemoteControlPhoneQuestion.MaxOptions).Select(
            Function(n) OptionsArg & "-" & n.ToString(CultureInfo.InvariantCulture)).ToArray()

        rows.Add(QuestionRow(runtime, verbName, QuestionArg, ExternalControlWords.StandardFieldCaption(QuestionArg),
                             RemoteControlPhoneQuestion.MaxQuestionChars, String.Empty))
        For i As Integer = 0 To answerArgs.Length - 1
            rows.Add(QuestionRow(runtime, verbName, answerArgs(i),
                                 String.Format(CultureInfo.CurrentCulture, "{0} {1}", ExternalControlWords.StandardFieldCaption(OptionsArg), i + 1),
                                 RemoteControlPhoneQuestion.MaxOptionChars, String.Empty))
        Next
        Dim defaultSeconds As String = RemoteControlPhoneQuestion.DefaultSeconds.ToString(CultureInfo.InvariantCulture)
        If runtime.ShowMoreArgs() Then
            rows.Add(QuestionRow(runtime, verbName, TimeoutArg, ExternalControlWords.StandardFieldCaption(TimeoutArg), 4, defaultSeconds))
        End If

        Dim more As New KitCommand(ExternalControlKeys.More, W(ExternalControlKeys.More),
            Function(c)
                runtime.ToggleShowMoreArgs()
                Return c.Session.RefreshAsync()
            End Function) With {
            .Checked = Function() runtime.ShowMoreArgs()}
        Dim send As New KitCommand(ExternalControlKeys.Send, W(ExternalControlKeys.Send),
            Function(c)
                Dim answers As List(Of String) = answerArgs.Select(Function(a) runtime.ArgText(verbName, a).Trim()).
                                                           Where(Function(t) t.Length > 0).ToList()
                Dim secondsText As String = runtime.ArgText(verbName, TimeoutArg).Trim()
                If secondsText.Length = 0 Then secondsText = defaultSeconds
                Dim seconds As Integer
                If Not Integer.TryParse(secondsText, NumberStyles.None, CultureInfo.InvariantCulture, seconds) Then seconds = 0
                Dim ignore = runtime.AskQuestionAsync(runtime.ArgText(verbName, QuestionArg).Trim(), answers, seconds)
                Return c.Session.RefreshAsync()
            End Function) With {
            .Rank = CommandRank.Primary,
            .Glyph = "action.confirm",
            .CanRun = Function(c) Not runtime.IsQuestionWaiting(chosen.DeviceId)}
        rows.Add(New ActionSetting("arg-actions." & ExternalControlElementIds.VerbSlug(verbName), item.Caption) With {
            .SearchOnlyCaption = True,
            .Commands = New KitCommand() {more, send}})
    End Sub

    Private Shared Function QuestionRow(runtime As ExternalControlControllerHost, verbName As String, argName As String,
                                        caption As String, maxLength As Integer, fallback As String) As SettingBase
        Return New TextSetting(ExternalControlElementIds.Arg(verbName, argName), caption) With {
            .Read = Function()
                        Dim txt As String = runtime.ArgText(verbName, argName)
                        Return If(txt.Length > 0, txt, fallback)
                    End Function,
            .Write = Sub(text) runtime.SetArgText(verbName, argName, text),
            .MaxLength = maxLength}
    End Function

    Private Shared Sub AppendListRows(rows As List(Of SettingBase),
                                      runtime As ExternalControlControllerHost,
                                      chosen As RemoteControlTargetDevice,
                                      grp As ExternalControlPanelGroup)
        Dim listVerbName As String
        Select Case grp.Kind
            Case ExternalControlPanelGroupKind.Broadcasts : listVerbName = "broadcast list"
            Case ExternalControlPanelGroupKind.Shares : listVerbName = "share list"
            Case ExternalControlPanelGroupKind.Schedule : listVerbName = "schedule list"
            Case Else : Return
        End Select
        Dim dataJson As String = runtime.ListDataJson(chosen.DeviceId, listVerbName)
        If String.IsNullOrEmpty(dataJson) Then Return
        Dim listRows As IReadOnlyList(Of ExternalControlListRow) = ExternalControlPanelModel.ParseListRows(listVerbName, dataJson)
        If listRows.Count = 0 Then Return

        Dim rowVerbs As New List(Of ExternalControlPanelVerb)()
        For Each item As ExternalControlPanelVerb In grp.Verbs
            If item.Kind = ExternalControlVerbKind.RowAction AndAlso item.Verb IsNot Nothing Then
                rowVerbs.Add(item)
            End If
        Next
        If rowVerbs.Count = 0 Then Return

        For i As Integer = 0 To listRows.Count - 1
            Dim rowItem As ExternalControlListRow = listRows(i)
            Dim rowIndex As Integer = i + 1
            Dim rowCmds As New List(Of KitCommand)(rowVerbs.Count)
            For Each actVerb As ExternalControlPanelVerb In rowVerbs
                Dim verbObj As RemoteControlOfferedVerb = actVerb.Verb
                Dim cmdId As String = ExternalControlElementIds.DoCommandRow(verbObj.Name, rowIndex)
                rowCmds.Add(New KitCommand(cmdId, actVerb.Caption,
                    Function(c)
                        Dim args As New Dictionary(Of String, String)(StringComparer.Ordinal) From {
                            {rowItem.ArgName, rowItem.ArgValue}}
                        Dim ignore = runtime.SendWithArgsAsync(verbObj, args, CancellationToken.None)
                        Return c.Session.RefreshAsync()
                    End Function) With {
                    .Confirm = ConfirmOf(chosen, verbObj, actVerb.Caption)})
            Next
            rows.Add(New ActionSetting("list-row." & ExternalControlElementIds.VerbSlug(listVerbName) & "." & rowIndex.ToString(CultureInfo.InvariantCulture), rowItem.Label) With {
                .Commands = rowCmds.ToArray()})
        Next
    End Sub

    ''' <summary>T4 (WINDOW.md 0.27 section 3): the accepted commands under one heading per risk class.</summary>
    Friend Shared Function BuildAcceptedVerbsGroup(ports As ExternalControlPorts,
                                                   readVerbs As Func(Of IReadOnlyList(Of RemoteControlVerbInfo)),
                                                   Optional description As String = Nothing,
                                                   Optional visibleWhen As Func(Of Boolean) = Nothing) As SettingGroup
        Return New SettingGroup(ExternalControlKeys.T4, W(ExternalControlKeys.T4)) With {
            .InitiallyOpen = False,
            .Description = description,
            .VisibleWhen = If(visibleWhen, Function() readVerbs().Count > 0),
            .DynamicRows = Function() BuildAcceptedVerbRows(ports, readVerbs())}
    End Function

    Private Shared Function BuildAcceptedVerbRows(ports As ExternalControlPorts,
                                                  verbs As IReadOnlyList(Of RemoteControlVerbInfo)) As SettingBase()
        Dim rows As New List(Of SettingBase)()
        For Each risk As RemoteControlRisk In RemoteControlRisks.All
            Dim inClass As List(Of RemoteControlVerbInfo) = verbs.Where(Function(v) v.Risk = risk).
                OrderBy(Function(v) v.Name, StringComparer.Ordinal).ToList()
            If inClass.Count = 0 Then Continue For
            rows.Add(New InfoSetting(ExternalControlElementIds.AcceptedClass(risk), ExternalControlWords.ClassName(risk)) With {
                .Value = Function() String.Empty})
            For Each info As RemoteControlVerbInfo In inClass
                Dim summary As String = If(ports.VerbSummary Is Nothing, info.Name, If(ports.VerbSummary.Invoke(info.Name), info.Name))
                Dim asks As String = If(info.Confirm = RemoteControlConfirm.Device, W(ExternalControlKeys.AsksHere), String.Empty)
                rows.Add(New InfoSetting("t4-verb." & ExternalControlElementIds.VerbSlug(info.Name), summary) With {
                    .Value = Function() asks})
            Next
        Next
        Return rows.ToArray()
    End Function

    Friend Shared Function BuildDisallowedGroup(ports As ExternalControlPorts, viewState As ExternalControlViewUiState) As SettingGroup
        Dim runtime As ExternalControlControllerHost = ports.Controller
        Return New SettingGroup(ExternalControlKeys.NotAllowedThere, ExternalControlWords.NotAllowedGroupTitle()) With {
            .DynamicCaption = Function() ExternalControlWords.TextF(ExternalControlKeys.NotAllowedThere, DisallowedVerbs(runtime).Count),
            .InitiallyOpen = False,
            .VisibleWhen = Function() viewState.ActiveView = ExternalControlView.ControlOthers AndAlso
                                      DisallowedVerbs(runtime).Count > 0,
            .DynamicRows = Function() BuildDisallowedRows(runtime)}
    End Function

    Private Shared Function DisallowedVerbs(runtime As ExternalControlControllerHost) As IReadOnlyList(Of ExternalControlPanelVerb)
        Dim chosen As RemoteControlTargetDevice = runtime.ChosenDevice()
        Dim manifest As RemoteControlOfferedManifest = runtime.OfferedManifest()
        If chosen Is Nothing OrElse manifest Is Nothing Then Return Array.Empty(Of ExternalControlPanelVerb)()
        Return CurrentPlan(runtime, chosen, manifest).DisallowedVerbs
    End Function

    Private Shared Function BuildDisallowedRows(runtime As ExternalControlControllerHost) As SettingBase()
        Dim disallowed As IReadOnlyList(Of ExternalControlPanelVerb) = DisallowedVerbs(runtime)
        If disallowed.Count = 0 Then Return Array.Empty(Of SettingBase)()
        Dim cmds As New List(Of KitCommand)(disallowed.Count)
        For Each item As ExternalControlPanelVerb In disallowed
            Dim verbName As String = If(item.Verb Is Nothing, item.Caption, item.Verb.Name)
            cmds.Add(New KitCommand(ExternalControlElementIds.DoCommand(verbName), item.ButtonCaption,
                Function(c) Task.CompletedTask) With {
                .CanRun = Function(c) False})
        Next
        Return New SettingBase() {
            New ActionSetting("not-allowed-list", ExternalControlWords.NotAllowedGroupTitle()) With {
                .SearchOnlyCaption = True,
                .Commands = cmds.ToArray()}}
    End Function

    Friend Shared Function BuildC3Group(ports As ExternalControlPorts, viewState As ExternalControlViewUiState) As SettingGroup
        Dim runtime As ExternalControlControllerHost = ports.Controller
        Dim list As New ListSpec(Of RemoteControlSentCommand)("c3-list-spec",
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
                    Function(r) SentVerbLabel(runtime, r.Verb, ports.VerbSummary)) With {
                    .Weight = 3, .MinWidth = 160, .Sortable = False},
                New ListColumn(Of RemoteControlSentCommand)("result", Localization.T("Результат"),
                    Function(r) If(r.Detail.Length > 0, r.Detail, ExternalControlWords.OutcomeWord(r.OutcomeToken))) With {
                    .Weight = 1, .MinWidth = 110, .Sortable = False, .Tone = Function(r) OutcomeTone(r.OutcomeToken)}},
            .Empty = Function() New EmptyState(W(ExternalControlKeys.C3Empty)) With {.AutomationId = ExternalControlKeys.C3Empty}}
        Return New SettingGroup(ExternalControlKeys.C3, W(ExternalControlKeys.C3)) With {
            .InitiallyOpen = False,
            .VisibleWhen = Function() viewState.ActiveView = ExternalControlView.ControlOthers,
            .Rows = New SettingBase() {New ListSetting("c3-list", W(ExternalControlKeys.C3)) With {.List = list, .MaxRows = 10}}}
    End Function

    Private Shared Function SentVerbLabel(runtime As ExternalControlControllerHost, verbName As String, verbSummary As Func(Of String, String)) As String
        Dim std As String = ExternalControlWords.StandardVerbCaption(verbName)
        If Not String.IsNullOrEmpty(std) Then Return std
        Dim manifest As RemoteControlOfferedManifest = runtime.OfferedManifest()
        If manifest IsNot Nothing AndAlso manifest.Verbs IsNot Nothing Then
            For Each verb As RemoteControlOfferedVerb In manifest.Verbs
                If verb IsNot Nothing AndAlso String.Equals(verb.Name, verbName, StringComparison.Ordinal) Then
                    Dim usedFallback As Boolean = False
                    Return ExternalControlPanelModel.ResolveVerbCaption(verb, PanelText(), usedFallback)
                End If
            Next
        End If
        Return ExternalControlModel.VerbLabel(verbName, Nothing, verbSummary)
    End Function

    Private Shared Function CurrentPlan(runtime As ExternalControlControllerHost,
                                        chosen As RemoteControlTargetDevice,
                                        manifest As RemoteControlOfferedManifest) As ExternalControlPanelPlan
        Dim rawProgram As String = If(Not String.IsNullOrWhiteSpace(chosen.ProgramName),
                                      chosen.ProgramName,
                                      If(manifest IsNot Nothing, manifest.Product, String.Empty))
        Return ExternalControlPanelModel.BuildPanel(
            manifest,
            ExternalControlWords.ProgramDisplayName(rawProgram),
            runtime.IsPowerCountdownActive(chosen.DeviceId),
            PanelText(),
            runtime.IsQuestionWaiting(chosen.DeviceId))
    End Function

    Private Shared Function PanelText() As ExternalControlPanelText
        Return New ExternalControlPanelText With {
            .GroupHeading = Function(kind, programName)
                                Dim k As String = ExternalControlPanelModel.GroupKey(kind)
                                Return If(String.IsNullOrEmpty(k), programName, W(k))
                            End Function,
            .StandardVerbCaption = AddressOf ExternalControlWords.StandardVerbCaption,
            .StandardFieldCaption = AddressOf ExternalControlWords.StandardFieldCaption}
    End Function

    Private Shared Function ConfirmOf(chosen As RemoteControlTargetDevice,
                                      verb As RemoteControlOfferedVerb,
                                      actionCaption As String) As Func(Of CommandContext, QuestionDialog)
        If verb Is Nothing OrElse Not RemoteControlRisks.AsksBeforeSend(verb.Risk) Then Return Nothing
        Return Function(c) ExternalControlDialogs.SendQuestion(
            actionCaption, ExternalControlModel.TargetDeviceName(chosen), verb.Risk, verb.Name, verb.RemoteReturns)
    End Function

    Private Shared Function ChosenSummary(runtime As ExternalControlControllerHost) As String
        Dim chosen As RemoteControlTargetDevice = runtime.ChosenDevice()
        Return If(chosen Is Nothing, String.Empty, ExternalControlModel.TargetDeviceName(chosen))
    End Function

    Private Shared Function WaitingKey(runtime As ExternalControlControllerHost) As String
        Dim chosen As RemoteControlTargetDevice = runtime.ChosenDevice()
        Dim readDelay As Func(Of RemoteControlTargetDevice, Integer?) = runtime.DriveDelayMinutes
        If chosen IsNot Nothing AndAlso readDelay IsNot Nothing Then
            Dim minutes As Integer? = readDelay.Invoke(chosen)
            If minutes.HasValue Then Return ExternalControlKeys.WaitingGd
        End If
        Return ExternalControlKeys.Waiting
    End Function

    Private Shared Function WaitingText(runtime As ExternalControlControllerHost) As String
        Dim chosen As RemoteControlTargetDevice = runtime.ChosenDevice()
        If chosen Is Nothing Then Return W(ExternalControlKeys.Waiting)
        Dim text As String = W(ExternalControlKeys.Waiting)
        Dim readDelay As Func(Of RemoteControlTargetDevice, Integer?) = runtime.DriveDelayMinutes
        If readDelay IsNot Nothing Then
            Dim minutes As Integer? = readDelay.Invoke(chosen)
            If minutes.HasValue Then text = ExternalControlWords.TextF(ExternalControlKeys.WaitingGd, minutes.Value)
        End If
        ' a late answer says which device is waited for
        Return Localization.TF("{0}: {1}", ExternalControlModel.TargetDeviceName(chosen), text)
    End Function

    Private Shared Function AnswerTone(outcome As RemoteControlSendOutcome) As Tone
        If outcome Is Nothing OrElse outcome.Answer Is Nothing Then Return Tone.Neutral
        ' a question nobody answered or the person withdrew is no error
        If outcome.Sent IsNot Nothing Then
            If outcome.Sent.OutcomeToken = ExternalControlKeys.OutcomeAskWithdrawn Then Return Tone.Neutral
            If outcome.Sent.OutcomeToken = ExternalControlKeys.OutcomeNoReply Then Return Tone.Warning
        End If
        Select Case outcome.Answer.Status
            Case RemoteControlStatus.Done, RemoteControlStatus.Accepted : Return Tone.Ok
            Case RemoteControlStatus.Failed, RemoteControlStatus.Refused : Return Tone.Danger
            Case Else : Return Tone.Warning
        End Select
    End Function

    Private Shared Function OutcomeTone(token As String) As Tone
        Select Case token
            Case ExternalControlKeys.OutcomeDone, ExternalControlKeys.OutcomeAccepted : Return Tone.Ok
            Case ExternalControlKeys.OutcomeFailed, ExternalControlKeys.OutcomeSealedFailed : Return Tone.Danger
            Case ExternalControlKeys.OutcomeDeclined, ExternalControlKeys.OutcomeAskWithdrawn : Return Tone.Neutral
            Case Else : Return Tone.Warning
        End Select
    End Function

End Class
#End If
