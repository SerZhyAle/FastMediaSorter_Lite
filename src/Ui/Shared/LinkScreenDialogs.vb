#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>FMSWIN-1489: one linked computer as the "Done" window names it; <c>StorageMember</c> is the program on it that
''' offers folders.</summary>
Friend NotInheritable Class LinkedComputer(Of T)

    Friend Sub New(name As String, presence As String, offersStorage As Boolean, storageMember As T,
                   Optional foldersOnlyCount As Integer = 0,
                   Optional offeredDriveCount As Integer = 0,
                   Optional offeredFolderCount As Integer = 0,
                   Optional isOnline As Boolean = False,
                   Optional members As IReadOnlyList(Of T) = Nothing,
                   Optional isPendingOffline As Boolean = False)
        Me.Name = If(name, String.Empty)
        Me.Presence = If(presence, String.Empty)
        Me.OffersStorage = offersStorage
        Me.StorageMember = storageMember
        Me.FoldersOnlyCount = Math.Max(0, foldersOnlyCount)
        Me.OfferedDriveCount = Math.Max(0, offeredDriveCount)
        Me.OfferedFolderCount = Math.Max(0, offeredFolderCount)
        Me.IsOnline = isOnline
        Me.Members = If(members, Array.Empty(Of T)())
        Me.IsPendingOffline = isPendingOffline
    End Sub

    Friend ReadOnly Property Name As String
    Friend ReadOnly Property Presence As String
    Friend ReadOnly Property OffersStorage As Boolean
    Friend ReadOnly Property StorageMember As T
    ''' <summary>FMSWIN-1493: folder count when this Windows computer shares only folders with no open drives, else 0.</summary>
    Friend ReadOnly Property FoldersOnlyCount As Integer
    ''' <summary>FMSWIN-1540: total count of offered whole-drive resources across this computer's programs.</summary>
    Friend ReadOnly Property OfferedDriveCount As Integer
    ''' <summary>FMSWIN-1540: total count of offered non-drive folder resources across this computer's programs.</summary>
    Friend ReadOnly Property OfferedFolderCount As Integer
    ''' <summary>FMSWIN-1540: true when any linked program on this computer is currently online.</summary>
    Friend ReadOnly Property IsOnline As Boolean
    ''' <summary>FMSWIN-1540: all linked program records grouped under this computer.</summary>
    Friend ReadOnly Property Members As IReadOnlyList(Of T)
    ''' <summary>FMSWIN-1540: true when every member on this computer is offline awaiting secret rotation.</summary>
    Friend ReadOnly Property IsPendingOffline As Boolean

    ''' <summary>FMSWIN-1493 / FMSWIN-1540: presence line with drive/folder count or no-open-files hint.</summary>
    Friend Function RowSummaryText() As String
        Return ExternalControlWords.ComputerSummaryText(Presence, OffersStorage, OfferedDriveCount, OfferedFolderCount, FoldersOnlyCount, IsPendingOffline)
    End Function

End Class

''' <summary>FMSWIN-1538: non-secret summary of a parsed link invitation shown in the confirmation dialog.</summary>
Friend NotInheritable Class LinkPreviewInfo

    Friend Sub New(isValid As Boolean, login As String, server As String, isDrive As Boolean, errorReason As String)
        Me.IsValid = isValid
        Me.Login = If(login, String.Empty)
        Me.Server = If(server, String.Empty)
        Me.IsDrive = isDrive
        Me.ErrorReason = If(errorReason, String.Empty)
    End Sub

    Friend ReadOnly Property IsValid As Boolean
    Friend ReadOnly Property Login As String
    Friend ReadOnly Property Server As String
    Friend ReadOnly Property IsDrive As Boolean
    Friend ReadOnly Property ErrorReason As String

    Friend Function QuestionText() As String
        Dim account As String = Login.Trim()
        If account.Length > 0 Then
            Return Localization.TF("Связать это устройство с устройствами {0}?", Localization.LtrValue(account))
        End If
        Return Localization.T("Связать это устройство с вашими устройствами?")
    End Function

    Friend Function ServerText() As String
        Dim endpoint As String = Server.Trim()
        If endpoint.Length > 0 Then Return Localization.LtrValue(endpoint)
        If IsDrive Then Return "Google Drive"
        Return String.Empty
    End Function

    Public Overrides Function ToString() As String
        Return "LinkPreviewInfo " & If(IsValid, "Valid", ErrorReason)
    End Function

End Class

''' <summary>FMSWIN-1560: outcome observed while an invite QR/file link is open.</summary>
Friend Enum LinkInviteUsageKind
    Pending = 0
    Added = 1
    Failed = 2
End Enum

''' <summary>FMSWIN-1560: typed result of using a single-use device link invitation.</summary>
Friend NotInheritable Class LinkInviteUsageOutcome

    Private Const AddedPrefix As String = "added:"
    Private Const FailedToken As String = "failed"

    Private Sub New(kind As LinkInviteUsageKind, deviceName As String)
        Me.Kind = kind
        Me.DeviceName = If(deviceName, String.Empty)
    End Sub

    Friend ReadOnly Property Kind As LinkInviteUsageKind
    Friend ReadOnly Property DeviceName As String

    Friend Shared Function Added(deviceName As String) As LinkInviteUsageOutcome
        Return New LinkInviteUsageOutcome(LinkInviteUsageKind.Added, MyDevicesListModel.ComputerName(If(deviceName, String.Empty).Trim()))
    End Function

    Friend Shared Function Failed() As LinkInviteUsageOutcome
        Return New LinkInviteUsageOutcome(LinkInviteUsageKind.Failed, String.Empty)
    End Function

    Friend Function Encode() As String
        Select Case Kind
            Case LinkInviteUsageKind.Added : Return AddedPrefix & DeviceName
            Case LinkInviteUsageKind.Failed : Return FailedToken
            Case Else : Return String.Empty
        End Select
    End Function

    Friend Shared Function TryDecode(picked As String, ByRef outcome As LinkInviteUsageOutcome) As Boolean
        outcome = Nothing
        If String.IsNullOrEmpty(picked) Then Return False
        If String.Equals(picked, FailedToken, StringComparison.Ordinal) Then
            outcome = Failed()
            Return True
        End If
        If picked.StartsWith(AddedPrefix, StringComparison.Ordinal) Then
            outcome = Added(picked.Substring(AddedPrefix.Length))
            Return True
        End If
        Return False
    End Function

End Class

''' <summary>FMSWIN-1489: what the link windows of the viewer and of the Share Manager have in common - the answers of each step,
''' the words around the sealed step sentences, and the "Done" window after a successful link.</summary>
Friend NotInheritable Class LinkScreenDialogs

    Private Sub New()
    End Sub

    Friend Const CarryRowId As String = "link-file-carry"
    Friend Const ConfirmQuestionRowId As String = "link-confirm-question"
    Friend Const ConfirmServerRowId As String = "link-confirm-server"
    Friend Const PasteCodeRowId As String = "link-paste-code-row"
    Friend Const PasteCodeCommandId As String = "link-paste-code"
    Friend Const InvalidLinkDialogId As String = "link-invalid"
    Friend Const LinkUsageResultDialogId As String = "link-usage-result"
    Friend Const MakeNewLinkAnswer As String = "link-make-new"
    Friend Const DoneId As String = "link-done"
    Friend Const ChooseComputerId As String = "link-done-open"
    Friend Const OpenFilesAnswer As String = "open-files"
    Friend Const OpenOwnDrivesAnswer As String = "open-own-drives"
    Friend Const NotNowAnswer As String = "not-now"
    Friend Const UseHereTooAnswer As String = ExternalControlElementIds.MyDevicesUseHereToo
    Private Const ComputerRowId As String = "link-done-computer"

    Friend Shared Function OpenOwnDrivesQuestion() As String
        Return Localization.T("Разрешить другим моим устройствам открывать диски этого компьютера?")
    End Function

    Friend Shared Function FirewallPromptNoticeBeforeOpenDrives() As String
        Return Localization.T("После нажатия «Да» Windows может спросить, разрешить ли программе fms-share-worker доступ к сети - нажмите «Разрешить», чтобы другие ваши устройства могли подключаться напрямую.")
    End Function

    Friend Shared Function OpenOtherComputersCaption() As String
        Return Localization.T("Открыть файлы других моих компьютеров")
    End Function

    ''' <summary>A draft value no row reads: a dialog re-reads its answers when its draft changes, and a step is not a row.</summary>
    Private Const StepDraftId As String = "link-screen-step"

    ''' <summary>FMSWIN-1538: reads only account/server/transport metadata from a link file or text and immediately wipes the secret.</summary>
    Friend Shared Function InspectInput(linkText As String, linkFilePath As String) As LinkPreviewInfo
        Dim filePath As String = If(linkFilePath, String.Empty).Trim()
        Dim text As String = If(linkText, String.Empty).Trim()
        Dim parsed As ExchangeKitCircleLinkInput = Nothing
        If filePath.Length > 0 Then
            parsed = ExchangeKitCircleLinkInput.FromFile(filePath)
        ElseIf text.Length > 0 Then
            parsed = ExchangeKitCircleLinkInput.FromText(text)
        Else
            Return New LinkPreviewInfo(False, String.Empty, String.Empty, False, ExchangeLinkStringReason.NotALink)
        End If
        Using parsed
            If parsed Is Nothing OrElse Not parsed.IsUsable OrElse parsed.LinkValue Is Nothing Then
                Return New LinkPreviewInfo(False, String.Empty, String.Empty, False,
                                           If(parsed?.ReasonToken, ExchangeLinkStringReason.NotALink))
            End If
            Return New LinkPreviewInfo(True,
                                       parsed.LinkValue.Login,
                                       parsed.LinkValue.Endpoint,
                                       parsed.LinkValue.Transport = ExchangeLinkTransport.Drive,
                                       String.Empty)
        End Using
    End Function

    Friend Shared Function PasteCodeCaption() As String
        Return Localization.T("Вставить код")
    End Function

    Friend Shared Function ServerCaption() As String
        Return Localization.T("Сервер")
    End Function

    ''' <summary>FMSWIN-1538: plain refusal dialog shown when an external .fmslink file or link string cannot be parsed.</summary>
    Friend Shared Function InvalidLinkDialog(message As String) As ReportDialog
        Return New ReportDialog(InvalidLinkDialogId,
                                ExternalControlWords.Text(ExternalControlKeys.LinkScreen),
                                If(message, String.Empty)) With {
            .Width = DialogWidth.Medium,
            .Severity = Tone.Danger,
            .HeaderMark = "exchange-mark",
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", ExternalControlWords.Text(ExternalControlKeys.Close), AnswerRole.Cancel) With {.IsDefault = True}}}
    End Function

    ''' <summary>The confirm answer exists only on a step that links; every other step can only be closed.</summary>
    Friend Shared Function AnswersFor(state As LinkScreenState) As DialogAnswer()
        If state IsNot Nothing AndAlso state.CanConfirm Then
            Return New DialogAnswer() {
                New DialogAnswer("cancel", ExternalControlWords.Text(ExternalControlKeys.Cancel), AnswerRole.Cancel),
                New DialogAnswer(ExternalControlElementIds.LinkConfirm, ExternalControlWords.Text(ExternalControlKeys.LinkConfirm), AnswerRole.Affirmative) With {.IsDefault = True}}
        End If
        Return New DialogAnswer() {
            New DialogAnswer("cancel", ExternalControlWords.Text(ExternalControlKeys.Close), AnswerRole.Cancel)}
    End Function

    ''' <summary>Gives the open dialog the answers of <paramref name="state"/>.</summary>
    Friend Shared Sub ShowStep(dialog As EditorDialog, draft As DraftValues, state As LinkScreenState)
        If dialog Is Nothing OrElse draft Is Nothing OrElse state Is Nothing Then Return
        dialog.Answers = AnswersFor(state)
        draft.SetValue(StepDraftId, state.Choice.ToString() & "/" & state.CurrentStep.ToString())
    End Sub

    ''' <summary>The first of two ways of one step: it alone carries the step number.</summary>
    Friend Shared Function FirstWay(stepNumber As Integer, sentence As String) As String
        Return LinkScreenState.NumberedStepText(stepNumber, ExternalControlWords.TextF(ExternalControlKeys.LinkWayFirst, sentence))
    End Function

    Friend Shared Function SecondWay(sentence As String) As String
        Return ExternalControlWords.TextF(ExternalControlKeys.LinkWaySecond, sentence)
    End Function

    Friend Shared Function CarryText() As String
        Return ExternalControlWords.Text(ExternalControlKeys.LinkFileCarry)
    End Function

    ''' <summary>FMSWIN-1485: normalizes an invite's UTC expiry to DateTimeKind.Utc so HandOverView compares it against UTC
    ''' regardless of the machine's timezone.</summary>
    Friend Shared Function QrExpiry(expiresUtc As DateTime?) As DateTime?
        If Not expiresUtc.HasValue Then Return Nothing
        Dim value As DateTime = expiresUtc.Value
        If value.Kind = DateTimeKind.Local Then Return value.ToUniversalTime()
        Return DateTime.SpecifyKind(value, DateTimeKind.Utc)
    End Function

    Friend Shared Function QrExpiredText() As String
        Return Localization.T("Срок действия этого кода истёк. Создайте новый код, чтобы связать устройство.")
    End Function

    Friend Shared Function NewCodeCaption() As String
        Return Localization.T("Новый код")
    End Function

    ''' <summary>FMSWIN-1560: instruction shown on the QR/file page using the Android page's words.</summary>
    Friend Shared Function AddOtherDeviceInstruction() As String
        Return Localization.T("На другом устройстве откройте «Мои устройства» и выберите «Сканировать QR-код» или «Открыть файл связки».")
    End Function

    ''' <summary>FMSWIN-1560: sentence shown when a link succeeds in adding a device.</summary>
    Friend Shared Function LinkAddedText(deviceName As String) As String
        Dim clean As String = MyDevicesListModel.ComputerName(If(deviceName, String.Empty).Trim())
        If clean.Length > 0 Then
            Return Localization.TF("Устройство {0} добавлено.", Localization.LtrValue(clean))
        End If
        Return Localization.T("Устройство добавлено.")
    End Function

    ''' <summary>FMSWIN-1560: sentence shown when a device tried a link but failed to join.</summary>
    Friend Shared Function LinkFailedText() As String
        Return Localization.T("Устройство попыталось использовать эту связку, но не было добавлено - создайте новую.")
    End Function

    ''' <summary>FMSWIN-1560: localized SaveFileDialog filter for `.fmslink` files.</summary>
    Friend Shared Function SaveLinkFileFilter() As String
        Return Localization.T("Файл связки (*.fmslink)|*.fmslink|Все файлы (*.*)|*.*")
    End Function

    ''' <summary>FMSWIN-1560: localized OpenFileDialog filter for `.fmslink` files and QR images.</summary>
    Friend Shared Function OpenLinkFileFilter() As String
        Return Localization.T("Файл связки (*.fmslink;*.png;*.jpg)|*.fmslink;*.png;*.jpg|Все файлы (*.*)|*.*")
    End Function

    ''' <summary>FMSWIN-1560: result dialog displayed once a link invitation succeeds or fails.</summary>
    Friend Shared Function LinkUsageResultDialog(usage As LinkInviteUsageOutcome) As ReportDialog
        If usage IsNot Nothing AndAlso usage.Kind = LinkInviteUsageKind.Added Then
            Return New ReportDialog(LinkUsageResultDialogId,
                                    ExternalControlWords.Text(ExternalControlKeys.LinkScreen),
                                    LinkAddedText(usage.DeviceName)) With {
                .Width = DialogWidth.Medium,
                .Severity = Tone.Ok,
                .HeaderMark = "exchange-mark",
                .Answers = New DialogAnswer() {
                    New DialogAnswer("cancel", ExternalControlWords.Text(ExternalControlKeys.Close), AnswerRole.Cancel) With {.IsDefault = True}}}
        End If
        Return New ReportDialog(LinkUsageResultDialogId,
                                ExternalControlWords.Text(ExternalControlKeys.LinkScreen),
                                LinkFailedText()) With {
            .Width = DialogWidth.Medium,
            .Severity = Tone.Warning,
            .HeaderMark = "exchange-mark",
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", ExternalControlWords.Text(ExternalControlKeys.Close), AnswerRole.Cancel),
                New DialogAnswer(MakeNewLinkAnswer, NewCodeCaption(), AnswerRole.Affirmative) With {.Glyph = "action.refresh", .IsDefault = True}}}
    End Function

    ''' <summary>FMSWIN-1560: waits until the directory confirms <paramref name="joinerDeviceId"/> carries <paramref name="expectedCircleId"/>.</summary>
    Friend Shared Async Function WaitForCircleDeviceConfirmAsync(session As ExchangeControlSession,
                                                                 joinerDeviceId As String,
                                                                 expectedCircleId As String,
                                                                 fallbackName As String,
                                                                 isAborted As Func(Of Boolean),
                                                                 Optional timeoutMs As Integer = 12000) As Task(Of LinkInviteUsageOutcome)
        Dim deadline As Long = Environment.TickCount64 + Math.Max(150, timeoutMs)
        While True
            If isAborted IsNot Nothing AndAlso isAborted.Invoke() Then Return LinkInviteUsageOutcome.Failed()
            If session IsNot Nothing Then
                Dim snap As ExchangeDirectorySnapshot = session.Model.Snapshot()
                If snap IsNot Nothing AndAlso snap.Devices IsNot Nothing Then
                    Dim dev As ExchangeDeviceRecord = snap.Devices.FirstOrDefault(
                        Function(d) d IsNot Nothing AndAlso String.Equals(d.DeviceId, joinerDeviceId, StringComparison.Ordinal))
                    If dev IsNot Nothing AndAlso dev.Circle IsNot Nothing AndAlso
                       (String.IsNullOrEmpty(expectedCircleId) OrElse String.Equals(dev.Circle.Id, expectedCircleId, StringComparison.Ordinal)) Then
                        Dim name As String = If(Not String.IsNullOrWhiteSpace(dev.DeviceName), dev.DeviceName, fallbackName)
                        Return LinkInviteUsageOutcome.Added(name)
                    End If
                End If
            End If
            If Environment.TickCount64 >= deadline Then Return LinkInviteUsageOutcome.Failed()
            Await Task.Delay(150, CancellationToken.None).ConfigureAwait(False)
        End While
    End Function

    ''' <summary>FMSWIN-1560: waits for an explicit invite usage outcome or detects a brand-new enrollment that joined or stalled.</summary>
    Friend Shared Async Function WaitForInviteUsageAsync(usageTask As Task(Of LinkInviteUsageOutcome),
                                                         hasJoinRequest As Func(Of Boolean),
                                                         session As ExchangeControlSession,
                                                         ownDeviceId As String,
                                                         expectedCircleId As String,
                                                         baselineDeviceIds As ISet(Of String),
                                                         ct As CancellationToken,
                                                         Optional unlinkedGraceMs As Integer = 15000) As Task(Of LinkInviteUsageOutcome)
        Dim wake As New SemaphoreSlim(0, 1)
        Dim onDirChanged As EventHandler =
            Sub(s, e)
                Try
                    If wake.CurrentCount = 0 Then wake.Release()
                Catch
                End Try
            End Sub
        If session IsNot Nothing Then
            AddHandler session.DirectoryChanged, onDirChanged
        End If
        Dim unlinkedSince As New Dictionary(Of String, Long)(StringComparer.Ordinal)
        Dim baseline As ISet(Of String) = If(baselineDeviceIds, New HashSet(Of String)(StringComparer.Ordinal))
        Try
            While Not ct.IsCancellationRequested
                If usageTask IsNot Nothing AndAlso usageTask.IsCompleted Then
                    Return Await usageTask.ConfigureAwait(False)
                End If
                If session IsNot Nothing AndAlso (hasJoinRequest Is Nothing OrElse Not hasJoinRequest.Invoke()) Then
                    Dim snap As ExchangeDirectorySnapshot = session.Model.Snapshot()
                    If snap IsNot Nothing AndAlso snap.Devices IsNot Nothing Then
                        Dim nowTick As Long = Environment.TickCount64
                        For Each d As ExchangeDeviceRecord In snap.Devices
                            If d Is Nothing OrElse String.IsNullOrEmpty(d.DeviceId) Then Continue For
                            If String.Equals(d.DeviceId, ownDeviceId, StringComparison.Ordinal) Then Continue For
                            If baseline.Contains(d.DeviceId) Then Continue For
                            If d.Circle IsNot Nothing AndAlso
                               (String.IsNullOrEmpty(expectedCircleId) OrElse String.Equals(d.Circle.Id, expectedCircleId, StringComparison.Ordinal)) Then
                                Return LinkInviteUsageOutcome.Added(d.DeviceName)
                            End If
                            If d.Circle Is Nothing Then
                                Dim firstSeen As Long = 0L
                                If Not unlinkedSince.TryGetValue(d.DeviceId, firstSeen) Then
                                    unlinkedSince(d.DeviceId) = nowTick
                                ElseIf nowTick - firstSeen >= unlinkedGraceMs Then
                                    Return LinkInviteUsageOutcome.Failed()
                                End If
                            End If
                        Next
                    End If
                End If
                Dim delayTask As Task = wake.WaitAsync(500, ct)
                If usageTask IsNot Nothing Then
                    Await Task.WhenAny(usageTask, delayTask).ConfigureAwait(False)
                Else
                    Await delayTask.ConfigureAwait(False)
                End If
            End While
            Return Nothing
        Catch ex As OperationCanceledException
            Return Nothing
        Finally
            If session IsNot Nothing Then
                RemoveHandler session.DirectoryChanged, onDirChanged
            End If
            wake.Dispose()
        End Try
    End Function

    ''' <summary>The answer after the link file was written, from the button of the step and from the QR window alike.</summary>
    Friend Shared Function SavedReport(path As String, expiresUtc As DateTime?) As HandOffReport
        Dim shownPath As String = Localization.LtrValue(path)
        If Not expiresUtc.HasValue Then
            Return New HandOffReport(Localization.TF("Файл сохранён: {0}. Откройте его на другом устройстве: он сработает один раз.", shownPath), Tone.Ok)
        End If
        Return New HandOffReport(
            Localization.TF("Файл сохранён: {0}. Откройте его на другом устройстве до {1}: он сработает один раз.",
                            shownPath, expiresUtc.Value.ToLocalTime().ToString("t", CultureInfo.CurrentCulture)), Tone.Ok)
    End Function

    ''' <summary>The other linked computers in the order of "My devices"; this computer is left out.</summary>
    Friend Shared Function OtherComputers(Of T)(devices As MyDevicesList(Of T),
                                               label As Func(Of T, String),
                                               presence As Func(Of T, String),
                                               isOnline As Func(Of T, Boolean),
                                               offersStorage As Func(Of T, Boolean),
                                               Optional foldersOnlyCount As Func(Of T, Integer) = Nothing,
                                               Optional hasOpenDrive As Func(Of T, Boolean) = Nothing,
                                               Optional offeredDriveCount As Func(Of T, Integer) = Nothing,
                                               Optional offeredFolderCount As Func(Of T, Integer) = Nothing,
                                               Optional isPendingOffline As Func(Of T, Boolean) = Nothing) As IReadOnlyList(Of LinkedComputer(Of T))
        Dim result As New List(Of LinkedComputer(Of T))()
        If devices Is Nothing Then Return result
        For Each computer As MyDevicesGroup(Of T) In devices.Groups
            If computer.IsThisComputer OrElse computer.Members.Count = 0 Then Continue For
            ' A computer is online when any program on it is; the same for its folders.
            Dim shown As T = computer.Members(0)
            Dim storage As T = Nothing
            Dim hasStorage As Boolean = False
            Dim onlineFound As Boolean = False
            Dim anyOpenDrive As Boolean = False
            Dim sumFoldersOnly As Integer = 0
            Dim sumDrives As Integer = 0
            Dim sumFolders As Integer = 0
            Dim allPendingOffline As Boolean = (isPendingOffline IsNot Nothing)
            For Each member As T In computer.Members
                Dim memberOnline As Boolean = isOnline(member)
                If Not onlineFound AndAlso memberOnline Then
                    shown = member
                    onlineFound = True
                End If
                If offersStorage(member) AndAlso (Not hasStorage OrElse (memberOnline AndAlso Not isOnline(storage))) Then
                    storage = member
                    hasStorage = True
                End If
                If hasOpenDrive IsNot Nothing AndAlso hasOpenDrive(member) Then anyOpenDrive = True
                If foldersOnlyCount IsNot Nothing Then sumFoldersOnly += Math.Max(0, foldersOnlyCount(member))
                If offeredDriveCount IsNot Nothing Then
                    Dim dCount As Integer = Math.Max(0, offeredDriveCount(member))
                    sumDrives += dCount
                    If dCount > 0 Then anyOpenDrive = True
                End If
                If offeredFolderCount IsNot Nothing Then sumFolders += Math.Max(0, offeredFolderCount(member))
                If isPendingOffline IsNot Nothing AndAlso Not isPendingOffline(member) Then allPendingOffline = False
            Next
            result.Add(New LinkedComputer(Of T)(If(computer.Title.Length > 0, computer.Title, label(computer.Members(0))),
                                                presence(shown), hasStorage, storage,
                                                foldersOnlyCount:=If(anyOpenDrive, 0, sumFoldersOnly),
                                                offeredDriveCount:=sumDrives,
                                                offeredFolderCount:=sumFolders,
                                                isOnline:=onlineFound,
                                                members:=computer.Members,
                                                isPendingOffline:=allPendingOffline))
        Next
        Return result
    End Function

    ''' <summary>"Done": the name of this computer, the devices it can now see, an optional one-question offer to open
    ''' this computer's drives, and "Open files" when another computer offers folders (or the list has not arrived yet).</summary>
    Friend Shared Function Done(Of T)(thisComputer As String,
                                      computers As IReadOnlyList(Of LinkedComputer(Of T)),
                                      Optional accountMismatch As Boolean = False,
                                      Optional offerOwnDrives As Boolean = False,
                                      Optional explainFirewallPrompt As Boolean = False) As ReportDialog
        Dim others As IReadOnlyList(Of LinkedComputer(Of T)) = If(computers, Array.Empty(Of LinkedComputer(Of T))())
        Dim canOpen As Boolean = others.Any(Function(c) c.OffersStorage)
        Dim showDrivesOffer As Boolean = offerOwnDrives AndAlso Not accountMismatch
        Dim devicesTitle As String = ExternalControlWords.Text(ExternalControlKeys.MyDevices)
        Dim openCaption As String = ExternalControlWords.Text(ExternalControlKeys.MyDevicesOpenFiles)

        Dim sentences As New List(Of String) From {
            ExternalControlWords.TextF(ExternalControlKeys.LinkDoneName, MyDevicesListModel.ComputerName(thisComputer))}
        If others.Count = 0 Then
            sentences.Add(Localization.TF("Остальные устройства появятся в разделе «{0}», как только сервер передаст их список.", devicesTitle))
        ElseIf Not canOpen Then
            sentences.Add(Localization.TF("Открывать пока нечего: ни одно из этих устройств не разрешило доступ к своим папкам. Когда разрешит, в разделе «{0}» появится кнопка «{1}».", devicesTitle, openCaption))
        End If
        If accountMismatch Then
            sentences.Add(ExternalControlWords.Text(ExternalControlKeys.MyDevicesAccountMismatchNote))
        End If
        If showDrivesOffer Then
            sentences.Add(String.Empty)
            sentences.Add(OpenOwnDrivesQuestion())
            If explainFirewallPrompt Then
                sentences.Add(FirewallPromptNoticeBeforeOpenDrives())
            End If
        End If

        Dim answers As New List(Of DialogAnswer)()
        If showDrivesOffer Then
            If canOpen OrElse others.Count = 0 Then
                answers.Add(New DialogAnswer(OpenFilesAnswer, OpenOtherComputersCaption(), AnswerRole.Other) With {.Glyph = "content.folder"})
            End If
            answers.Add(New DialogAnswer(NotNowAnswer, Localization.T("Не сейчас"), AnswerRole.Cancel))
            answers.Add(New DialogAnswer(OpenOwnDrivesAnswer, Localization.T("Да"), AnswerRole.Affirmative) With {.IsDefault = True})
        Else
            answers.Add(New DialogAnswer("cancel", ExternalControlWords.Text(ExternalControlKeys.Close), AnswerRole.Cancel) With {.IsDefault = Not (canOpen OrElse accountMismatch)})
            If accountMismatch Then
                If canOpen Then
                    answers.Add(New DialogAnswer(OpenFilesAnswer, openCaption, AnswerRole.Other))
                End If
                answers.Add(New DialogAnswer(UseHereTooAnswer, ExternalControlWords.Text(ExternalControlKeys.MyDevicesUseHereToo), AnswerRole.Affirmative) With {.IsDefault = True})
            ElseIf canOpen Then
                answers.Add(New DialogAnswer(OpenFilesAnswer, openCaption, AnswerRole.Affirmative) With {.IsDefault = True})
            End If
        End If

        Dim sections As New List(Of ReportSection)()
        If others.Count > 0 Then
            sections.Add(New ReportSection(ExternalControlWords.Text(ExternalControlKeys.LinkDoneOthers),
                                           others.Select(Function(c) New ReportLine(c.Name, c.RowSummaryText())).ToArray()))
        End If

        Return New ReportDialog(DoneId, ExternalControlWords.Text(ExternalControlKeys.LinkDone), String.Join(Environment.NewLine, sentences)) With {
            .Width = DialogWidth.Medium,
            .Severity = If(accountMismatch, Tone.Warning, Tone.Ok),
            .HeaderMark = "exchange-mark",
            .Sections = sections.ToArray(),
            .Answers = answers.ToArray()}
    End Function

    ''' <summary>The computer whose files to open: the only one that offers folders, or the one the person picks. Nothing when there
    ''' is none or the person gave up.</summary>
    Friend Shared Function ChooseComputerDialog(Of T)(offered As IReadOnlyList(Of LinkedComputer(Of T)),
                                                      Optional onPicked As Action(Of String) = Nothing) As EditorDialog
        Dim list As IReadOnlyList(Of LinkedComputer(Of T)) = If(offered, Array.Empty(Of LinkedComputer(Of T))())
        Dim picked As String = "0"
        Dim choice As New ChoiceSetting(ComputerRowId, String.Empty) With {
            .Style = ChoiceStyle.Radio,
            .Choices = Function() list.Select(
                Function(c, n) New ChoiceItem(n.ToString(CultureInfo.InvariantCulture), c.Name) With {.Description = c.RowSummaryText()}).ToArray(),
            .Read = Function() picked}
        Dim group As New SettingGroup("link-done-computers", String.Empty) With {
            .Collapsible = False,
            .Flow = GroupFlow.OneColumn,
            .Rows = New SettingBase() {choice}}
        Dim openCaption As String = ExternalControlWords.Text(ExternalControlKeys.MyDevicesOpenFiles)
        Return New EditorDialog(ChooseComputerId, Localization.T("Чьи файлы открыть?"), New SettingGroup() {group},
            Function(values As DraftValues, token As CancellationToken) As Task(Of DraftResult)
                Dim value As String = values.Get(Of String)(ComputerRowId)
                If Not String.IsNullOrEmpty(value) Then
                    picked = value
                    onPicked?.Invoke(value)
                End If
                Return Task.FromResult(DraftResult.Applied)
            End Function) With {
            .Width = DialogWidth.Medium,
            .Draft = New DraftValues(),
            .SaveCaption = openCaption,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", ExternalControlWords.Text(ExternalControlKeys.Cancel), AnswerRole.Cancel),
                New DialogAnswer(OpenFilesAnswer, openCaption, AnswerRole.Affirmative) With {.IsDefault = True}}}
    End Function

    Friend Shared Function SampleChooseComputerDialog() As EditorDialog
        Dim online As String = ExternalControlWords.Text(ExternalControlKeys.Online)
        Return ChooseComputerDialog(New LinkedComputer(Of String)() {
            New LinkedComputer(Of String)("Home PC", online, offersStorage:=True, storageMember:="home"),
            New LinkedComputer(Of String)("Work Laptop", online, offersStorage:=True, storageMember:="work")})
    End Function

    ''' <summary>The computer whose files to open: the only one that offers folders, or the one the person picks. Nothing when there
    ''' is none or the person gave up.</summary>
    Friend Shared Async Function ChooseComputerAsync(Of T)(computers As IReadOnlyList(Of LinkedComputer(Of T)),
                                                           show As Func(Of DialogSpec, Task(Of DialogOutcome))) As Task(Of LinkedComputer(Of T))
        Dim offered As LinkedComputer(Of T)() = If(computers, Array.Empty(Of LinkedComputer(Of T))()).Where(Function(c) c.OffersStorage).ToArray()
        If offered.Length <= 1 Then Return offered.FirstOrDefault()

        Dim picked As String = "0"
        Dim dialog As EditorDialog = ChooseComputerDialog(offered, Sub(value) picked = value)
        Dim outcome As DialogOutcome = Await show(dialog)
        If outcome Is Nothing OrElse Not outcome.IsAffirmative Then Return Nothing
        Return offered(Integer.Parse(picked, CultureInfo.InvariantCulture))
    End Function

End Class
#End If
