#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>Optional 6-digit SAS display state for the single-act link screen.</summary>
Friend NotInheritable Class ViewerLinkSasState

    Friend Sub New(deviceName As String, sasCode As String)
        Me.DeviceName = If(deviceName, String.Empty)
        Me.SasCode = If(sasCode, String.Empty)
    End Sub

    Friend ReadOnly Property DeviceName As String
    Friend ReadOnly Property SasCode As String

    Friend ReadOnly Property HasDevice As Boolean
        Get
            Return DeviceName.Trim().Length > 0
        End Get
    End Property

    Friend ReadOnly Property HasCode As Boolean
        Get
            Return SasCode.Trim().Length > 0
        End Get
    End Property

End Class

''' <summary>Host-provided actions backing <see cref="ViewerLinkDeviceDialog"/> (keeps UI declaration pure).</summary>
Friend Interface IViewerLinkScreenActions
    Function CreateInviteAsync(ct As CancellationToken) As Task(Of ViewerLinkInviteResult)
    Function JoinFromInputAsync(input As ExchangeKitCircleLinkInput, ownerHandle As IntPtr, ct As CancellationToken) As Task(Of String)
    Function PickLinkFile(ownerHandle As IntPtr) As String
    Function PickSaveLinkFile(ownerHandle As IntPtr, defaultFileName As String) As String
    Function ConfirmSasAsync(ct As CancellationToken) As Task(Of String)
End Interface

''' <summary>Result of creating a single-use FMSLINK1: link invitation.</summary>
Friend NotInheritable Class ViewerLinkInviteResult

    Friend Sub New(linkText As String, expiresUtc As DateTime?, saveFile As Func(Of String, HandOffReport), errorText As String,
                   Optional disposeInvite As Action = Nothing,
                   Optional waitForUsage As Func(Of CancellationToken, Task(Of LinkInviteUsageOutcome)) = Nothing)
        Me.LinkText = If(linkText, String.Empty)
        Me.ExpiresUtc = expiresUtc
        Me.SaveFile = saveFile
        Me.ErrorText = If(errorText, String.Empty)
        Me.DisposeInvite = disposeInvite
        Me.WaitForUsageAsync = waitForUsage
    End Sub

    Friend ReadOnly Property LinkText As String
    Friend ReadOnly Property ExpiresUtc As DateTime?
    Friend ReadOnly Property SaveFile As Func(Of String, HandOffReport)
    Friend ReadOnly Property ErrorText As String
    Friend ReadOnly Property DisposeInvite As Action
    Friend ReadOnly Property WaitForUsageAsync As Func(Of CancellationToken, Task(Of LinkInviteUsageOutcome))

    Friend ReadOnly Property Succeeded As Boolean
        Get
            Return LinkText.Length > 0 AndAlso ErrorText.Length = 0
        End Get
    End Property

    Public Overrides Function ToString() As String
        Return "ViewerLinkInviteResult " & If(Succeeded, "Ok", "Failed")
    End Function

End Class

''' <summary>Guided `link-screen` dialog (REMOTE-CONTROL 0.36 rule 32 P6/P8; WINDOW.md 0.36 section 4a).
''' Opens on two choices with nothing to type, then shows one numbered step at a time with short button verbs,
''' a wide `link-code-field` on the join step, and no access-mode question.</summary>
Friend NotInheritable Class ViewerLinkDeviceDialog

    Private Sub New()
    End Sub

    Friend Const DefaultLinkFileName As String = "device-link.fmslink"

    Private Shared Function W(key As String) As String
        Return ExternalControlWords.Text(key)
    End Function

    ''' <summary>FMSWIN-1489 / FMSWIN-1539: the "Done" window over what "My devices" shows at this moment.</summary>
    Friend Shared Function CreateDoneDialog(snapshot As ViewerMyDevicesSnapshot,
                                            Optional offerOwnDrives As Boolean = False,
                                            Optional explainFirewallPrompt As Boolean = False) As ReportDialog
        Dim own As String = If(snapshot Is Nothing, String.Empty, snapshot.OwnDeviceName)
        If String.IsNullOrWhiteSpace(own) Then own = Environment.MachineName
        Return LinkScreenDialogs.Done(own, LinkScreenDialogs.OtherComputers(
            ViewerCircleModel.GroupSnapshot(snapshot, Environment.MachineName),
            Function(m As ViewerMyDeviceItem) m.DisplayLabel(),
            Function(m As ViewerMyDeviceItem) m.PresenceText(),
            Function(m As ViewerMyDeviceItem) m.IsOnline,
            Function(m As ViewerMyDeviceItem) m.HasOfferedStorage,
            foldersOnlyCount:=Function(m As ViewerMyDeviceItem) m.FoldersOnlyCount,
            hasOpenDrive:=Function(m As ViewerMyDeviceItem) m.OfferedDriveCount > 0,
            offeredDriveCount:=Function(m As ViewerMyDeviceItem) m.OfferedDriveCount,
            offeredFolderCount:=Function(m As ViewerMyDeviceItem) m.OfferedFolderCount,
            isPendingOffline:=Function(m As ViewerMyDeviceItem) m.Status = ExchangeKitMyDeviceStatus.PendingSecretUpdate AndAlso Not m.IsOnline),
            accountMismatch:=(snapshot IsNot Nothing AndAlso snapshot.ShareManagerAccountMismatch),
            offerOwnDrives:=offerOwnDrives,
            explainFirewallPrompt:=explainFirewallPrompt)
    End Function

    ''' <summary>Shows "Done" after a successful link; "Yes" / "Not now" route own-drives choice to Share Manager,
    ''' and "Open files" leads to the folders of the linked computers.</summary>
    Friend Shared Async Function ShowDoneAsync(ownerHandle As IntPtr,
                                               show As Func(Of DialogSpec, Task(Of DialogOutcome)),
                                               onOpened As Action,
                                               ct As CancellationToken,
                                               Optional snapshotProvider As Func(Of ViewerMyDevicesSnapshot) = Nothing,
                                               Optional switchShareManagerAsync As Func(Of CancellationToken, Task(Of Boolean)) = Nothing,
                                               Optional offerOwnDrives As Boolean? = Nothing,
                                               Optional openOwnDrivesAsync As Func(Of CancellationToken, Task(Of Boolean)) = Nothing,
                                               Optional declineOwnDrivesAsync As Func(Of CancellationToken, Task(Of Boolean)) = Nothing) As Task
        Dim snap As ViewerMyDevicesSnapshot = If(snapshotProvider Is Nothing,
                                                 ViewerCircleRuntime.Current.BuildMyDevicesSnapshot(),
                                                 snapshotProvider.Invoke())
        Dim shouldOfferDrives As Boolean = If(offerOwnDrives.HasValue, offerOwnDrives.Value, ViewerMainWindowDoor.IsShareComponentInstalled())
        Dim explainFirewall As Boolean = False
        If shouldOfferDrives Then
            Dim baseDir As String = If(AppContext.BaseDirectory, String.Empty)
            Dim preparedPath As String = System.IO.Path.Combine(baseDir, "companion", "firewall-prepared.marker")
            Dim enabledPath As String = System.IO.Path.Combine(baseDir, "companion", "server-features.enabled")
            explainFirewall = Not (System.IO.File.Exists(preparedPath) OrElse System.IO.File.Exists(enabledPath))
        End If
        Dim outcome As DialogOutcome = Await show(CreateDoneDialog(snap, offerOwnDrives:=shouldOfferDrives, explainFirewallPrompt:=explainFirewall))
        If outcome Is Nothing Then Return
        If String.Equals(outcome.AnswerId, LinkScreenDialogs.UseHereTooAnswer, StringComparison.Ordinal) Then
            Dim switcher As Func(Of CancellationToken, Task(Of Boolean)) =
                If(switchShareManagerAsync, AddressOf ViewerCircleRuntime.Current.SwitchShareManagerToMyDevicesAsync)
            Await switcher.Invoke(ct)
            Return
        End If
        If String.Equals(outcome.AnswerId, LinkScreenDialogs.OpenOwnDrivesAnswer, StringComparison.Ordinal) Then
            Dim opener As Func(Of CancellationToken, Task(Of Boolean)) =
                If(openOwnDrivesAsync, AddressOf ViewerCircleRuntime.Current.OpenOwnDrivesInShareManagerAsync)
            Await opener.Invoke(ct)
            Return
        End If
        If String.Equals(outcome.AnswerId, LinkScreenDialogs.NotNowAnswer, StringComparison.Ordinal) Then
            Dim decliner As Func(Of CancellationToken, Task(Of Boolean)) =
                If(declineOwnDrivesAsync, AddressOf ViewerCircleRuntime.Current.DeclineOwnDrivesInShareManagerAsync)
            Await decliner.Invoke(ct)
            Return
        End If
        If String.Equals(outcome.AnswerId, LinkScreenDialogs.OpenFilesAnswer, StringComparison.Ordinal) Then
            Await ViewerPeerFilesDialog.RunLinkedAsync(ownerHandle, show, onOpened, ct, offerOtherServer:=False)
        End If
    End Function

    Friend Shared Function CreateDialog(actions As IViewerLinkScreenActions,
                                        Optional initialLinkText As String = Nothing,
                                        Optional activeSas As ViewerLinkSasState = Nothing,
                                        Optional ownerHandle As IntPtr = Nothing,
                                        Optional joinOnly As Boolean = False,
                                        Optional initialLinkFilePath As String = Nothing,
                                        Optional hasCamera As Boolean? = Nothing) As EditorDialog
        Dim draft As New DraftValues()
        Dim startLink As String = If(initialLinkText, String.Empty).Trim()
        Dim startFile As String = If(initialLinkFilePath, String.Empty).Trim()
        Dim cameraAvailable As Boolean = If(hasCamera.HasValue, hasCamera.Value, CameraPresence.IsCameraPresent())
        Dim hasSas As Boolean = activeSas IsNot Nothing AndAlso (activeSas.HasDevice OrElse activeSas.HasCode)

        Dim selectedFilePath As String = String.Empty
        Dim selectedLinkText As String = String.Empty
        Dim selectedPreview As LinkPreviewInfo = Nothing
        If Not hasSas AndAlso (startFile.Length > 0 OrElse startLink.Length > 0) Then
            Dim inspected As LinkPreviewInfo = LinkScreenDialogs.InspectInput(startLink, startFile)
            If inspected.IsValid Then
                selectedPreview = inspected
                selectedFilePath = startFile
                selectedLinkText = If(startFile.Length > 0, String.Empty, startLink)
            End If
        End If

        Dim state As LinkScreenState = If(selectedPreview IsNot Nothing AndAlso selectedPreview.IsValid,
                                          LinkScreenState.DirectConfirm(joinOnly),
                                          LinkScreenState.Initial(String.Empty, hasSas, joinOnly))

        Dim refresh As Func(Of CommandContext, Task) =
            Function(c As CommandContext) As Task
                If c IsNot Nothing AndAlso c.Session IsNot Nothing Then Return c.Session.RefreshAsync()
                Return Task.CompletedTask
            End Function

        ' FMSWIN-1489: the answers belong to the step, so a step change gives the open dialog new ones.
        Dim dlg As EditorDialog = Nothing
        Dim moveTo As Func(Of CommandContext, LinkScreenState, Task) =
            Function(c As CommandContext, target As LinkScreenState) As Task
                state = target
                LinkScreenDialogs.ShowStep(dlg, draft, state)
                Return refresh.Invoke(c)
            End Function

        Dim notify As Action(Of CommandContext, String, Tone) =
            Sub(c As CommandContext, text As String, tone As Tone)
                If c IsNot Nothing AndAlso c.Session IsNot Nothing Then c.Session.Notify(text, tone)
            End Sub

        Dim resolveOwner As Func(Of CommandContext, IntPtr) =
            Function(c As CommandContext) As IntPtr
                If c IsNot Nothing AndAlso c.Session IsNot Nothing AndAlso c.Session.OwnerHandle <> IntPtr.Zero Then
                    Return c.Session.OwnerHandle
                End If
                Return ownerHandle
            End Function

        Dim choiceGroup As New SettingGroup("link-choice", String.Empty) With {
            .Collapsible = False,
            .ShowHeader = False,
            .Flow = GroupFlow.OneColumn,
            .VisibleWhen = Function() Not joinOnly AndAlso state.CurrentStep = LinkScreenStep.ChooseRole,
            .Rows = New SettingBase() {
                New ActionSetting("link-join-mine-row", W(ExternalControlKeys.LinkJoinMine)) With {
                    .SearchOnlyCaption = True,
                    .Commands = New KitCommand() {
                        New KitCommand(ExternalControlElementIds.LinkJoinMine, W(ExternalControlKeys.LinkJoinMine),
                            Function(c As CommandContext) As Task
                                Return moveTo.Invoke(c, state.SelectChoice(LinkScreenChoice.JoinMine))
                            End Function) With {.Rank = CommandRank.Primary, .Glyph = "nav.forward"}}},
                New ActionSetting("link-add-mine-row", W(ExternalControlKeys.LinkAddMine)) With {
                    .SearchOnlyCaption = True,
                    .Commands = New KitCommand() {
                        New KitCommand(ExternalControlElementIds.LinkAddMine, W(ExternalControlKeys.LinkAddMine),
                            Function(c As CommandContext) As Task
                                If actions Is Nothing OrElse c Is Nothing OrElse c.Session Is Nothing Then
                                    notify.Invoke(c, Localization.T("Не удалось подключиться к ресурсу"), Tone.Danger)
                                    Return Task.CompletedTask
                                End If
                                Return RunAddDeviceFlowAsync(actions, c.Session, resolveOwner.Invoke(c), CancellationToken.None)
                            End Function) With {.Glyph = "action.add"}}}}}

        Dim optInGroup As New SettingGroup("link-opt-in", String.Empty) With {
            .Collapsible = False,
            .ShowHeader = False,
            .Flow = GroupFlow.OneColumn,
            .VisibleWhen = Function() state.ShowOptInNote,
            .Rows = New SettingBase() {
                New InfoSetting(ExternalControlElementIds.LinkOptInNote, String.Empty) With {
                    .Value = Function() W(ExternalControlKeys.LinkOptInNote)}}}

        Dim joinOpenGroup As New SettingGroup("link-join-open", String.Empty) With {
            .Collapsible = False,
            .ShowHeader = False,
            .Flow = GroupFlow.OneColumn,
            .VisibleWhen = Function() state.Choice = LinkScreenChoice.JoinMine AndAlso state.CurrentStep = LinkScreenStep.OpenOtherDevice,
            .Rows = New SettingBase() {
                New InfoSetting(ExternalControlElementIds.LinkStepJoinOpen, String.Empty) With {
                    .Value = Function() LinkScreenState.NumberedStepText(1, ExternalControlWords.Text(ExternalControlKeys.LinkStepJoinOpen))}}}

        Dim acceptPickedLink As Func(Of CommandContext, String, Boolean, Task) =
            Function(c As CommandContext, value As String, fromFile As Boolean) As Task
                Dim inspected As LinkPreviewInfo = LinkScreenDialogs.InspectInput(
                    If(fromFile, String.Empty, value), If(fromFile, value, String.Empty))
                If Not inspected.IsValid Then
                    notify.Invoke(c, ExchangeEntryText.InputRefusal(inspected.ErrorReason, String.Empty), Tone.Danger)
                    Return Task.CompletedTask
                End If
                selectedPreview = inspected
                selectedFilePath = If(fromFile, value, String.Empty)
                selectedLinkText = If(fromFile, String.Empty, value)
                Return moveTo.Invoke(c, state.ConfirmPickedLink())
            End Function

        Dim pickLinkFile As Func(Of CommandContext, Task) =
            Function(c As CommandContext) As Task
                If actions Is Nothing Then Return Task.CompletedTask
                Dim picked As String = actions.PickLinkFile(resolveOwner.Invoke(c))
                If String.IsNullOrEmpty(picked) Then Return Task.CompletedTask
                Return acceptPickedLink.Invoke(c, picked, True)
            End Function

        Dim joinExchangeRows As New List(Of SettingBase)()
        If cameraAvailable Then
            joinExchangeRows.Add(
                New ActionSetting(ExternalControlElementIds.LinkStepJoinQr,
                                  LinkScreenDialogs.FirstWay(2, W(ExternalControlKeys.LinkStepJoinQr))) With {
                    .Commands = New KitCommand() {
                        New KitCommand(ExternalControlElementIds.LinkQrScan, W(ExternalControlKeys.LinkQrScan), pickLinkFile) With {
                            .Glyph = "action.share"}}})
        End If
        joinExchangeRows.Add(
            New ActionSetting(ExternalControlElementIds.LinkStepJoinFile,
                              If(cameraAvailable,
                                 LinkScreenDialogs.SecondWay(W(ExternalControlKeys.LinkStepJoinFile)),
                                 LinkScreenState.NumberedStepText(2, W(ExternalControlKeys.LinkStepJoinFile)))) With {
                .Commands = New KitCommand() {
                    New KitCommand(ExternalControlElementIds.LinkFileOpen, W(ExternalControlKeys.LinkFileOpen), pickLinkFile) With {
                        .Glyph = "action.choose-file"}}})
        joinExchangeRows.Add(
            New ActionSetting(LinkScreenDialogs.PasteCodeRowId, LinkScreenDialogs.PasteCodeCaption()) With {
                .SearchOnlyCaption = True,
                .VisibleWhen = Function() Not state.ShowLinkCodeField,
                .Commands = New KitCommand() {
                    New KitCommand(LinkScreenDialogs.PasteCodeCommandId, LinkScreenDialogs.PasteCodeCaption(),
                        Function(c As CommandContext) As Task
                            Return moveTo.Invoke(c, state.OpenPasteCode())
                        End Function) With {.Glyph = "action.paste"}}})
        joinExchangeRows.Add(
            New TextSetting(ExternalControlElementIds.LinkCodeField, W(ExternalControlKeys.LinkCodeField)) With {
                .LtrValue = True,
                .Monospace = True,
                .Lines = 2,
                .VisibleWhen = Function() state.ShowLinkCodeField,
                .Read = Function() String.Empty})

        Dim joinExchangeGroup As New SettingGroup("link-join-exchange", String.Empty) With {
            .Collapsible = False,
            .ShowHeader = False,
            .Flow = GroupFlow.OneColumn,
            .VisibleWhen = Function() state.Choice = LinkScreenChoice.JoinMine AndAlso state.CurrentStep = LinkScreenStep.ExchangeLink,
            .Rows = joinExchangeRows.ToArray()}

        Dim confirmGroup As New SettingGroup("link-confirm-group", String.Empty) With {
            .Collapsible = False,
            .ShowHeader = False,
            .Flow = GroupFlow.OneColumn,
            .VisibleWhen = Function() state.CurrentStep = LinkScreenStep.ConfirmLink AndAlso selectedPreview IsNot Nothing AndAlso selectedPreview.IsValid,
            .Rows = New SettingBase() {
                New InfoSetting(LinkScreenDialogs.ConfirmQuestionRowId, String.Empty) With {
                    .Value = Function() If(selectedPreview Is Nothing, String.Empty, selectedPreview.QuestionText())},
                New InfoSetting(LinkScreenDialogs.ConfirmServerRowId, LinkScreenDialogs.ServerCaption()) With {
                    .LtrValue = True,
                    .Value = Function() If(selectedPreview Is Nothing, String.Empty, selectedPreview.ServerText()),
                    .VisibleWhen = Function() selectedPreview IsNot Nothing AndAlso selectedPreview.ServerText().Length > 0}}}

        Dim sasGroup As New SettingGroup("link-sas", String.Empty) With {
            .Collapsible = False,
            .ShowHeader = False,
            .Flow = GroupFlow.OneColumn,
            .VisibleWhen = Function() state.CurrentStep = LinkScreenStep.VerifyCode AndAlso hasSas,
            .Rows = New SettingBase() {
                New InfoSetting(ExternalControlElementIds.LinkSasPrompt, String.Empty) With {
                    .Value = Function() LinkScreenState.NumberedStepText(3, ExternalControlWords.TextF(ExternalControlKeys.LinkSasPrompt, If(activeSas?.DeviceName, String.Empty))),
                    .VisibleWhen = Function() activeSas IsNot Nothing AndAlso activeSas.HasDevice},
                New InfoSetting(ExternalControlElementIds.LinkSasCode, String.Empty) With {
                    .Monospace = True,
                    .LtrValue = True,
                    .Value = Function() ExternalControlWords.TextF(ExternalControlKeys.LinkSasCode, If(activeSas?.SasCode, String.Empty)),
                    .VisibleWhen = Function() activeSas IsNot Nothing AndAlso activeSas.HasCode}}}

        Dim navGroup As New SettingGroup("link-nav", String.Empty) With {
            .Collapsible = False,
            .ShowHeader = False,
            .Flow = GroupFlow.OneColumn,
            .VisibleWhen = Function() state.CanGoBack OrElse state.CanGoNext,
            .DynamicRows = Function()
                               Dim cmds As New List(Of KitCommand)()
                               If state.CanGoBack Then
                                   cmds.Add(New KitCommand(ExternalControlElementIds.LinkStepBack, W(ExternalControlKeys.LinkStepBack),
                                       Function(c As CommandContext) As Task
                                           If state.CurrentStep = LinkScreenStep.ConfirmLink Then
                                               selectedPreview = Nothing
                                               selectedFilePath = String.Empty
                                               selectedLinkText = String.Empty
                                           End If
                                           Return moveTo.Invoke(c, state.PreviousStep())
                                       End Function))
                               End If
                               If state.CanGoNext Then
                                   cmds.Add(New KitCommand(ExternalControlElementIds.LinkStepNext, W(ExternalControlKeys.LinkStepNext),
                                       Function(c As CommandContext) As Task
                                           Return moveTo.Invoke(c, state.NextStep())
                                       End Function) With {.Rank = CommandRank.Primary})
                               End If
                               If cmds.Count = 0 Then Return Array.Empty(Of SettingBase)()
                               Return New SettingBase() {
                                   New ActionSetting("link-nav-row", String.Empty) With {
                                       .SearchOnlyCaption = True,
                                       .Commands = cmds.ToArray()}}
                           End Function}

        Dim save As Func(Of DraftValues, CancellationToken, Task(Of DraftResult)) =
            Async Function(values As DraftValues, ct As CancellationToken) As Task(Of DraftResult)
                If actions Is Nothing Then Return DraftResult.Refused(Localization.T("Не удалось подключиться к ресурсу"))
                If Not state.CanConfirm Then Return DraftResult.Refused(W(ExternalControlKeys.LinkScreen))

                If state.CurrentStep = LinkScreenStep.VerifyCode AndAlso hasSas Then
                    Dim sasErr As String = Await actions.ConfirmSasAsync(ct)
                    If String.IsNullOrEmpty(sasErr) Then Return DraftResult.Applied
                    Return DraftResult.Refused(sasErr)
                End If

                If state.CurrentStep = LinkScreenStep.ConfirmLink Then
                    Dim directParsed As ExchangeKitCircleLinkInput = Nothing
                    If selectedFilePath.Length > 0 Then
                        directParsed = ExchangeKitCircleLinkInput.FromFile(selectedFilePath)
                    ElseIf selectedLinkText.Length > 0 Then
                        directParsed = ExchangeKitCircleLinkInput.FromText(selectedLinkText)
                    End If
                    Using directParsed
                        If directParsed Is Nothing OrElse Not directParsed.IsUsable Then
                            Return DraftResult.Refused(ExchangeEntryText.InputRefusal(If(directParsed?.ReasonToken, String.Empty), String.Empty))
                        End If
                        Dim effectiveOwner As IntPtr = If(ownerHandle <> IntPtr.Zero, ownerHandle, IntPtr.Zero)
                        Dim err As String = Await actions.JoinFromInputAsync(directParsed, effectiveOwner, ct)
                        If String.IsNullOrEmpty(err) Then Return DraftResult.Applied
                        Return DraftResult.Refused(err)
                    End Using
                End If

                Dim typed As String = If(values.Get(Of String)(ExternalControlElementIds.LinkCodeField), String.Empty).Trim()
                If typed.Length = 0 Then
                    If Not state.ShowLinkCodeField Then
                        Return DraftResult.Refused(W(ExternalControlKeys.LinkStepJoinFile))
                    End If
                    Return DraftResult.Refused(W(ExternalControlKeys.LinkCodeField), ExternalControlElementIds.LinkCodeField)
                End If

                Dim parsed As ExchangeKitCircleLinkInput = Nothing
                If typed.StartsWith(ExchangeLinkString.Prefix, StringComparison.OrdinalIgnoreCase) Then
                    parsed = ExchangeKitCircleLinkInput.FromText(typed)
                Else
                    parsed = ExchangeKitCircleLinkInput.FromFile(typed)
                End If
                Using parsed
                    If parsed Is Nothing OrElse Not parsed.IsUsable Then
                        Return DraftResult.Refused(ExchangeEntryText.InputRefusal(If(parsed?.ReasonToken, String.Empty), String.Empty), ExternalControlElementIds.LinkCodeField)
                    End If
                    Dim effectiveOwner As IntPtr = If(ownerHandle <> IntPtr.Zero, ownerHandle, IntPtr.Zero)
                    Dim err As String = Await actions.JoinFromInputAsync(parsed, effectiveOwner, ct)
                    If String.IsNullOrEmpty(err) Then Return DraftResult.Applied
                    Return DraftResult.Refused(err, ExternalControlElementIds.LinkCodeField)
                End Using
            End Function

        Dim groups As SettingGroup()
        If state.IsDirectConfirm Then
            groups = New SettingGroup() {confirmGroup, optInGroup}
        ElseIf joinOnly Then
            groups = New SettingGroup() {optInGroup, joinOpenGroup, joinExchangeGroup, confirmGroup, sasGroup, navGroup}
        Else
            groups = New SettingGroup() {choiceGroup, optInGroup, joinOpenGroup, joinExchangeGroup, confirmGroup, sasGroup, navGroup}
        End If
        dlg = New EditorDialog(ExternalControlElementIds.LinkScreen,
                               W(ExternalControlKeys.LinkScreen),
                               groups,
                               save) With {
            .Width = If(state.IsDirectConfirm, DialogWidth.Medium, DialogWidth.Wide),
            .Flow = GroupFlow.OneColumn,
            .HeaderMark = "exchange-mark",
            .SaveCaption = W(ExternalControlKeys.LinkConfirm),
            .Commands = Array.Empty(Of EditorCommand)(),
            .Draft = draft,
            .Answers = LinkScreenDialogs.AnswersFor(state)}
        Return dlg
    End Function

    ''' <summary>FMSWIN-1560: opens the QR/file invite dialog in one click and displays the result once used.</summary>
    Friend Shared Async Function RunAddDeviceFlowAsync(actions As IViewerLinkScreenActions,
                                                       session As IPageSession,
                                                       ownerHandle As IntPtr,
                                                       ct As CancellationToken) As Task
        If actions Is Nothing OrElse session Is Nothing Then Return
        While Not ct.IsCancellationRequested
            Dim invite As ViewerLinkInviteResult = Await actions.CreateInviteAsync(ct)
            If invite Is Nothing OrElse Not invite.Succeeded Then
                session.Notify(If(Not String.IsNullOrEmpty(invite?.ErrorText), invite.ErrorText, Localization.T("Не удалось подключиться к ресурсу")), Tone.Danger)
                Return
            End If
            Dim currentInvite As ViewerLinkInviteResult = invite
            Dim handedOff As Boolean = False
            Dim usage As LinkInviteUsageOutcome = Nothing
            Dim qrOutcome As DialogOutcome = Nothing
            Try
                Dim qrDialog As HandOverDialog = CreateQrHandOverDialog(
                    currentInvite.LinkText,
                    currentInvite.ExpiresUtc,
                    currentInvite.SaveFile,
                    ownerHandle,
                    actions,
                    onInviteReplaced:=Sub(nextInvite As ViewerLinkInviteResult)
                                          Dim previous As ViewerLinkInviteResult = currentInvite
                                          currentInvite = nextInvite
                                          handedOff = False
                                          If previous IsNot Nothing AndAlso Not Object.ReferenceEquals(previous, nextInvite) Then
                                              previous.DisposeInvite?.Invoke()
                                          End If
                                      End Sub,
                    waitForUsage:=currentInvite.WaitForUsageAsync,
                    onHandedOff:=Sub() handedOff = True)
                qrOutcome = Await session.ShowAsync(qrDialog)
            Finally
                Dim used As Boolean = qrOutcome IsNot Nothing AndAlso LinkInviteUsageOutcome.TryDecode(qrOutcome.Picked, usage)
                If used OrElse Not handedOff Then
                    currentInvite?.DisposeInvite?.Invoke()
                End If
            End Try
            If usage Is Nothing Then Return
            Await session.RefreshAsync()
            Dim resOutcome As DialogOutcome = Await session.ShowAsync(LinkScreenDialogs.LinkUsageResultDialog(usage))
            If usage.Kind = LinkInviteUsageKind.Failed AndAlso
               resOutcome IsNot Nothing AndAlso
               String.Equals(resOutcome.AnswerId, LinkScreenDialogs.MakeNewLinkAnswer, StringComparison.Ordinal) Then
                Continue While
            End If
            Return
        End While
    End Function

    Friend Shared Function CreateQrHandOverDialog(linkText As String,
                                                  expiresUtc As DateTime?,
                                                  saveFile As Func(Of String, HandOffReport),
                                                  ownerHandle As IntPtr,
                                                  actions As IViewerLinkScreenActions,
                                                  Optional onInviteReplaced As Action(Of ViewerLinkInviteResult) = Nothing,
                                                  Optional waitForUsage As Func(Of CancellationToken, Task(Of LinkInviteUsageOutcome)) = Nothing,
                                                  Optional onHandedOff As Action = Nothing) As HandOverDialog
        Dim switchGate As New Object()
        Dim currentLink As String = If(linkText, String.Empty)
        Dim currentExpiresUtc As DateTime? = expiresUtc
        Dim currentSaveFile As Func(Of String, HandOffReport) = saveFile
        Dim currentWaitForUsage As Func(Of CancellationToken, Task(Of LinkInviteUsageOutcome)) = waitForUsage
        Dim usageSwitchCts As New CancellationTokenSource()

        Dim handOff As Func(Of HandOffParts, HandOffReport) =
            Function(parts As HandOffParts) As HandOffReport
                If (parts And HandOffParts.Save) = HandOffParts.Save AndAlso currentSaveFile IsNot Nothing AndAlso actions IsNot Nothing Then
                    Dim path As String = actions.PickSaveLinkFile(ownerHandle, DefaultLinkFileName)
                    If String.IsNullOrEmpty(path) Then Return Nothing
                    Dim report As HandOffReport = currentSaveFile.Invoke(path)
                    If report IsNot Nothing AndAlso report.Tone = Tone.Ok Then onHandedOff?.Invoke()
                    Return report
                End If
                If SecretClipboard.SetSecret(currentLink) Then
                    onHandedOff?.Invoke()
                    Return New HandOffReport(Localization.T("Скопировано. Это ключ доступа: вставьте его только туда, куда нужно."), Tone.Ok)
                End If
                Return New HandOffReport(Localization.T("Буфер обмена занят другой программой. Повторите."), Tone.Danger)
            End Function

        Dim refreshOnExpired As Func(Of CancellationToken, Task(Of String)) = Nothing
        If actions IsNot Nothing Then
            refreshOnExpired =
                Async Function(ct As CancellationToken) As Task(Of String)
                    Dim nextInvite As ViewerLinkInviteResult = Await actions.CreateInviteAsync(ct)
                    If nextInvite Is Nothing OrElse Not nextInvite.Succeeded Then
                        Return If(Not String.IsNullOrEmpty(nextInvite?.ErrorText), nextInvite.ErrorText, Localization.T("Не удалось подключиться к ресурсу"))
                    End If
                    Dim prevCts As CancellationTokenSource = Nothing
                    SyncLock switchGate
                        currentLink = nextInvite.LinkText
                        currentExpiresUtc = nextInvite.ExpiresUtc
                        currentSaveFile = nextInvite.SaveFile
                        currentWaitForUsage = nextInvite.WaitForUsageAsync
                        prevCts = usageSwitchCts
                        usageSwitchCts = New CancellationTokenSource()
                    End SyncLock
                    prevCts?.Cancel()
                    onInviteReplaced?.Invoke(nextInvite)
                    Return Nothing
                End Function
        End If

        Dim receive As Func(Of CancellationToken, Task(Of String)) = Nothing
        If waitForUsage IsNot Nothing Then
            receive =
                Async Function(ct As CancellationToken) As Task(Of String)
                    While Not ct.IsCancellationRequested
                        Dim waiter As Func(Of CancellationToken, Task(Of LinkInviteUsageOutcome)) = Nothing
                        Dim localSwitch As CancellationTokenSource = Nothing
                        SyncLock switchGate
                            waiter = currentWaitForUsage
                            localSwitch = usageSwitchCts
                        End SyncLock
                        If waiter Is Nothing Then Return Nothing
                        Using linked As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct, localSwitch.Token)
                            Dim outcome As LinkInviteUsageOutcome = Nothing
                            Try
                                outcome = Await waiter.Invoke(linked.Token).ConfigureAwait(False)
                            Catch ex As OperationCanceledException
                                If ct.IsCancellationRequested Then Return Nothing
                                localSwitch.Dispose()
                                Continue While
                            End Try
                            If localSwitch.IsCancellationRequested AndAlso Not ct.IsCancellationRequested Then
                                localSwitch.Dispose()
                                Continue While
                            End If
                            If outcome IsNot Nothing AndAlso outcome.Kind <> LinkInviteUsageKind.Pending Then
                                Return outcome.Encode()
                            End If
                        End Using
                        If Not ct.IsCancellationRequested Then Return Nothing
                    End While
                    Return Nothing
                End Function
        End If

        Return New HandOverDialog(ExternalControlElementIds.LinkQr,
                                  ExternalControlWords.Text(ExternalControlKeys.LinkScreen),
                                  LinkScreenDialogs.AddOtherDeviceInstruction(),
                                  Function() currentLink) With {
            .Width = DialogWidth.Medium,
            .HeaderMark = "exchange-mark",
            .IsSecret = True,
            .ShowQr = True,
            .ValueVisible = False,
            .SaveFileName = DefaultLinkFileName,
            .SaveCaption = ExternalControlWords.Text(ExternalControlKeys.LinkFileSave),
            .Description = LinkScreenDialogs.CarryText(),
            .Warning = ExternalControlWords.Text(ExternalControlKeys.LinkOptInNote),
            .ExpiresAt = Function() LinkScreenDialogs.QrExpiry(currentExpiresUtc),
            .ExpiredText = LinkScreenDialogs.QrExpiredText(),
            .RefreshCaption = LinkScreenDialogs.NewCodeCaption(),
            .RefreshOnExpired = refreshOnExpired,
            .Receive = receive,
            .HandOff = handOff}
    End Function

    Friend Shared Function CreateSasPromptQuestion(deviceName As String, sasCode As String) As QuestionDialog
        Dim body As String = ExternalControlWords.TextF(ExternalControlKeys.LinkSasPrompt, deviceName) &
                             Environment.NewLine & Environment.NewLine &
                             ExternalControlWords.TextF(ExternalControlKeys.LinkSasCode, sasCode)
        Return New QuestionDialog(ExternalControlElementIds.LinkSasPrompt,
                                  ExternalControlWords.Text(ExternalControlKeys.LinkScreen),
                                  body) With {
            .Severity = Tone.Info,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", ExternalControlWords.Text(ExternalControlKeys.Cancel), AnswerRole.Cancel) With {.IsDefault = True},
                New DialogAnswer(ExternalControlElementIds.LinkConfirm, ExternalControlWords.Text(ExternalControlKeys.LinkConfirm), AnswerRole.Affirmative)}}
    End Function

End Class
#End If
