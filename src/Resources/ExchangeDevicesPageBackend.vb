#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Model

''' <summary>Live backend for the `devices` Settings page (20-E1, structure/v-settings-a.md section 9).
''' Holds per-account feeds and session leases only while subscribed (page on screen); routes all dialogs through
''' ViewerDialogDoors, ResourcePinPromptUi and Connection_Diagnosis_Dialog.</summary>
Friend NotInheritable Class LiveDevicesPageBackend
    Implements IDevicesPageBackend

    Private Const DriveFeedRetryMs As Integer = 15000

    Private NotInheritable Class ServerSource
        Friend Entry As ExchangeEntry
        Friend Session As ExchangeEntrySession
        Friend Feed As ExchangeDevicesFeed
        Friend Sync As ExchangeSync
        Friend Lease As IDisposable
        Friend Cts As CancellationTokenSource
        Friend LastFollowedRevision As Long = -1
        Friend Handler As EventHandler
        Friend Moved As String = String.Empty
    End Class

    Private ReadOnly _hub As ExchangeEntryHub
    Private ReadOnly _entries As ExchangeEntryStore
    Private ReadOnly _sources As New List(Of ServerSource)()
    Private ReadOnly _driveFeed As ExchangeDevicesFeed
    Private _driveCts As CancellationTokenSource
    Private _driveHandler As EventHandler
    Private _running As Boolean
    Private _notifyUi As Action

    Friend Sub New()
        _hub = ExchangeViewerHub.Instance()
        _entries = ExchangeEntryStore.CreateDefault()
        _driveFeed = ExchangeDevicesFeed.CreateDefault()
        _driveFeed.RetryMs = DriveFeedRetryMs
        RebuildSources()
    End Sub

    Public Function LoadRows() As IReadOnlyList(Of DeviceListRow) Implements IDevicesPageBackend.LoadRows
        If Not ExchangeFeatures.IsEnabled() Then Return Array.Empty(Of DeviceListRow)()
        RebuildSourcesIfNeeded()
        Dim listSources As New List(Of DeviceListSource)(_sources.Count)
        For Each src As ServerSource In _sources
            Dim st As ExchangeDevicesState = src.Feed.Current
            src.Moved = ExchangeEntryMove.Announced(src.Entry.Server, src.Session.PublicEndpoint)
            listSources.Add(New DeviceListSource(src.Entry.Id, st, src.Moved))
        Next
        Dim ownDeviceId As String = If(_sources.Count > 0, _sources(0).Entry.DeviceId, String.Empty)
        Return ExchangeDevicesList.Load(listSources, AddressOf SafeResources, ownDeviceId, DriveFeedState())
    End Function

    Public Function GroupOrder() As String() Implements IDevicesPageBackend.GroupOrder
        Dim ids As New List(Of String)(_sources.Count + 1)
        For Each src As ServerSource In _sources
            ids.Add(src.Entry.Id)
        Next
        ids.Add(ExchangeDevicesList.DriveKey)
        Return ids.ToArray()
    End Function

    Public Function GroupCaption(groupKey As String) As String Implements IDevicesPageBackend.GroupCaption
        If String.Equals(groupKey, ExchangeDevicesList.DriveKey, StringComparison.Ordinal) Then
            Return Localization.T("через Google Drive")
        End If
        Dim src As ServerSource = FindSource(groupKey)
        If src Is Nothing Then Return If(groupKey, String.Empty)
        Dim agentState As ExchangeAgentState = ExchangeDevicesList.AccountState(src.Feed.Current)
        Dim lastReason As String = ExchangeDevicesList.AccountLastReason(src.Feed.Current)
        Return ExchangeEntryText.EntryHeader(src.Entry.DisplayName, src.Entry.Login, ExchangeEntryText.StateText(agentState, lastReason))
    End Function

    Public Function EntryOf(entryId As String) As ExchangeEntry Implements IDevicesPageBackend.EntryOf
        Return FindSource(entryId)?.Entry
    End Function

    Public Function AgentStateOf(entryId As String) As ExchangeAgentState Implements IDevicesPageBackend.AgentStateOf
        Dim src As ServerSource = FindSource(entryId)
        If src Is Nothing Then Return ExchangeAgentState.NotConfigured
        Return ExchangeDevicesList.AccountState(src.Feed.Current)
    End Function

    Public Function AgentLastReasonOf(entryId As String) As String Implements IDevicesPageBackend.AgentLastReasonOf
        Dim src As ServerSource = FindSource(entryId)
        If src Is Nothing Then Return String.Empty
        Return ExchangeDevicesList.AccountLastReason(src.Feed.Current)
    End Function

    Public Function MovedAddressOf(entryId As String) As String Implements IDevicesPageBackend.MovedAddressOf
        Dim src As ServerSource = FindSource(entryId)
        If src Is Nothing Then Return String.Empty
        src.Moved = ExchangeEntryMove.Announced(src.Entry.Server, src.Session.PublicEndpoint)
        Return src.Moved
    End Function

    Public Function NeedsPinEnrollment(entryId As String) As Boolean Implements IDevicesPageBackend.NeedsPinEnrollment
        Dim src As ServerSource = FindSource(entryId)
        If src Is Nothing Then Return False
        Dim snap As ExchangeDirectorySnapshot = src.Feed.Current.Snapshot
        Return snap IsNot Nothing AndAlso
               snap.Resources.Any(Function(r) ExchangeAttach.NeedsPinEnrollment(r)) AndAlso
               src.Session.SignInCuresMissingAccess
    End Function

    Public Function OffersSettings(entryId As String) As Boolean Implements IDevicesPageBackend.OffersSettings
        Dim src As ServerSource = FindSource(entryId)
        If src Is Nothing Then Return False
        Return ExchangeDevicesList.AccountState(src.Feed.Current) = ExchangeAgentState.Online AndAlso
               ExchangeSettingsPort.IsConnected AndAlso
               src.Session.OffersSettings()
    End Function

    Public Function SoleEntryId() As String Implements IDevicesPageBackend.SoleEntryId
        Return If(_sources.Count = 1, _sources(0).Entry.Id, Nothing)
    End Function

    Public Function Subscribe(onChanged As Action) As IDisposable Implements IDevicesPageBackend.Subscribe
        Dim dispatcher As System.Windows.Threading.Dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher
        _notifyUi = Sub()
                        If onChanged Is Nothing Then Return
                        Try
                            dispatcher.BeginInvoke(onChanged)
                        Catch
                        End Try
                    End Sub
        StartLoop()
        Return New Subscription(Sub()
                                    _notifyUi = Nothing
                                    StopLoop()
                                End Sub)
    End Function

    Public Async Function ToggleRowAsync(row As DeviceListRow, wanted As Boolean, session As IPageSession) As Task Implements IDevicesPageBackend.ToggleRowAsync
        If row Is Nothing OrElse row.Kind <> DeviceRowKind.Folder OrElse row.Row Is Nothing Then Return
        Dim effectiveSession As IPageSession = If(session, New FallbackDevicesSession(Sub() _notifyUi?.Invoke()))
        If row.ViaDrive Then
            Await ToggleViaDriveAsync(row, wanted, effectiveSession)
            Return
        End If
        Dim src As ServerSource = FindSource(row.EntryId)
        If src Is Nothing Then Return
        If Not wanted OrElse row.Row.Attached Then
            Dim resource As ResourceDescriptor = ResourceOrigin.FindByExchangeId(SafeResources(), row.Row.ResourceId, src.Entry.Id)
            If resource Is Nothing Then
                Await effectiveSession.RefreshAsync()
                Return
            End If
            Dim q As QuestionDialog = KitAskConvert.ToQuestion(AskSpecs.RemoveResource(resource.DisplayName))
            Dim answer As DialogOutcome = Await effectiveSession.ShowAsync(q)
            If Not answer.IsAffirmative Then
                Await effectiveSession.RefreshAsync()
                Return
            End If
            RemoveRegisteredResource(resource, effectiveSession)
            Await effectiveSession.RefreshAsync()
            Return
        End If

        If Not row.Row.Supported Then
            effectiveSession.Notify(ExchangeResourceText.AttachFailure(ExchangeAttachOutcome.Unusable), Tone.Warning)
            Await effectiveSession.RefreshAsync()
            Return
        End If
        If Not row.Row.DeviceOnline Then
            effectiveSession.Notify(If(row.Row.State = ExchangeResourceState.SharePaused, ExchangeResourceText.SharePaused(),
                                       ExchangeResourceText.AttachFailure(ExchangeAttachOutcome.NoAccess)), Tone.Warning)
            Await effectiveSession.RefreshAsync()
            Return
        End If
        If row.Record IsNot Nothing AndAlso ExchangeAttach.NeedsPinEnrollment(row.Record) AndAlso src.Session.SignInCuresMissingAccess Then
            effectiveSession.Notify(ExchangeResourceText.AttachFailure(ExchangeAttachOutcome.SignInAgain), Tone.Warning)
            Await effectiveSession.RefreshAsync()
            Return
        End If

        Try
            Dim token As CancellationToken = If(src.Cts IsNot Nothing, src.Cts.Token, effectiveSession.Cancel)
            Dim failure As ResourceFailure = Nothing
            Dim outcome As ExchangeAttachOutcome
            If row.Record IsNot Nothing AndAlso row.Record.IsProtected Then
                Dim resource As New ResourceDescriptor With {.ExchangeEntryId = src.Entry.Id, .ExchangeResourceId = row.Row.ResourceId}
                Dim pin As String = ResourcePinMemory.GetPin(resource)
                If pin IsNot Nothing Then
                    outcome = Await src.Sync.AttachAsync(row.Record, row.Group.Name, token, pin, Sub(f) failure = f)
                    If ExchangeSync.ShouldRetryPin(row.Record.IsProtected, outcome, failure) Then
                        ResourcePinMemory.Forget(resource)
                        pin = Nothing
                    End If
                Else
                    outcome = ExchangeAttachOutcome.ConnectionFailed
                End If

                If pin Is Nothing Then
                    Dim check As Func(Of String, CancellationToken, Task(Of String)) =
                        Async Function(candidate As String, promptToken As CancellationToken) As Task(Of String)
                            Dim pinFailure As ResourceFailure = Nothing
                            Dim pinOutcome As ExchangeAttachOutcome
                            Using linked As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(token, promptToken)
                                pinOutcome = Await src.Sync.AttachAsync(row.Record, row.Group.Name, linked.Token, candidate,
                                                                       Sub(f) pinFailure = f).ConfigureAwait(False)
                            End Using
                            failure = pinFailure
                            outcome = pinOutcome
                            If pinOutcome = ExchangeAttachOutcome.Attached OrElse pinOutcome = ExchangeAttachOutcome.AlreadyAttached Then
                                outcome = ExchangeAttachOutcome.Attached
                                ResourcePinMemory.SetPin(resource, candidate)
                                Return Nothing
                            End If
                            If ExchangeSync.ShouldRetryPin(row.Record.IsProtected, pinOutcome, pinFailure) Then
                                ResourcePinMemory.Forget(resource)
                            End If
                            Return ExchangeResourceText.AttachFailure(row.Record.IsProtected, pinOutcome, pinFailure)
                        End Function
                    pin = ResourcePinPromptUi.AskWithCheck(New OwnerWindow(effectiveSession.OwnerHandle), row.Row.Name, check)
                    If pin Is Nothing Then
                        Await effectiveSession.RefreshAsync()
                        Return
                    End If
                End If
            Else
                outcome = Await src.Sync.AttachAsync(row.Record, row.Group.Name, token, Nothing, Sub(f) failure = f)
            End If
            If outcome = ExchangeAttachOutcome.Attached Then
                effectiveSession.Notify(ExchangeResourceText.Attached(row.Row.Name), Tone.Ok)
                Main_Form.ApplyResourceChanges(Array.Empty(Of String)())
            Else
                Dim msg As String = ExchangeResourceText.AttachFailure(row.Record IsNot Nothing AndAlso row.Record.IsProtected, outcome, failure)
                effectiveSession.Notify(msg, Tone.Warning)
            End If
        Catch ex As OperationCanceledException
        End Try
        Await effectiveSession.RefreshAsync()
    End Function

    Private Async Function ToggleViaDriveAsync(row As DeviceListRow, wanted As Boolean, session As IPageSession) As Task
        If Not wanted OrElse row.Row.Attached Then
            Dim resource As ResourceDescriptor = SafeResources().FirstOrDefault(
                Function(r) r.Kind = ResourceKind.Drive AndAlso String.Equals(r.ExchangeResourceId, row.Row.ResourceId, StringComparison.Ordinal))
            If resource Is Nothing Then
                Await session.RefreshAsync()
                Return
            End If
            Dim q As QuestionDialog = KitAskConvert.ToQuestion(AskSpecs.RemoveResource(resource.DisplayName))
            Dim answer As DialogOutcome = Await session.ShowAsync(q)
            If Not answer.IsAffirmative Then
                Await session.RefreshAsync()
                Return
            End If
            RemoveRegisteredResource(resource, session)
            Await session.RefreshAsync()
            Return
        End If
        If row.Row.PinProtected Then
            session.Notify(ExchangeResourceText.DriveFailure(ExchangeDriveRequests.ReasonPinRequired), Tone.Warning)
            Await session.RefreshAsync()
            Return
        End If
        If Not row.Row.Supported Then
            session.Notify(ExchangeResourceText.AttachFailure(ExchangeAttachOutcome.Unusable), Tone.Warning)
            Await session.RefreshAsync()
            Return
        End If
        Dim descriptor As ResourceDescriptor = ExchangeAttach.DriveDescriptor(row.Row.ResourceId, row.Row.Name, row.Group.DeviceId, ExchangeDevicesList.GroupDeviceText(row.Group), AddressOf ResourceImport.NewResourceId)
        Dim committed As ResourceCommitResult = ResourceCommit.Commit(descriptor, Nothing, AddressOf ResourceRegistry.HiveRead, AddressOf ResourceRegistry.HiveWrite, Nothing)
        If committed.Succeeded Then
            session.Notify(ExchangeResourceText.Attached(row.Row.Name), Tone.Ok)
            Main_Form.ApplyResourceChanges(Array.Empty(Of String)())
        Else
            session.Notify(ExchangeResourceText.AttachFailure(ExchangeAttachOutcome.NotStored), Tone.Danger)
        End If
        Await session.RefreshAsync()
    End Function

    Public Async Function AddAccountAsync(session As IPageSession) As Task Implements IDevicesPageBackend.AddAccountAsync
        ' FMSWIN-1460: a linked viewer in personal mode already has the folders - show them, not a sign-in form.
        If ViewerReachPolicy.AddCommandShowsFolders(ExchangeAccessModes.Viewer.Mode, ViewerCircleRuntime.Current.HasAnyActiveCircle()) Then
            Dim wantsOtherServer As Boolean = Await ViewerPeerFilesDialog.RunLinkedAsync(session.OwnerHandle,
                Function(spec) session.ShowAsync(spec), Sub() session.CloseWindow(), session.Cancel)
            If Not wantsOtherServer Then Return
        End If
        Dim added As ExchangeEntry = ExchangeConnectFlowUi.Run(New OwnerWindow(session.OwnerHandle), String.Empty, Nothing)
        If added Is Nothing Then Return
        _hub.Forget(added.Id)
        RebuildSources()
        session.Notify(ExchangeEntryText.Added(added.DisplayName), Tone.Ok)
        Main_Form.ApplyResourceChanges(Array.Empty(Of String)())
        If ExchangeViewerCommands.ShouldAskFirstSignIn(added.Id) Then
            Dim qOutcome As DialogOutcome = Await session.ShowAsync(ExternalControlDialogs.FirstSignInQuestion())
            ExchangeViewerCommands.ApplyFirstSignInChoice(added.Id, qOutcome IsNot Nothing AndAlso String.Equals(qOutcome.AnswerId, "yes", StringComparison.Ordinal))
        End If
        Await session.RefreshAsync()
    End Function

    Public Async Function SignInAgainAsync(entryId As String, session As IPageSession) As Task Implements IDevicesPageBackend.SignInAgainAsync
        Dim src As ServerSource = FindSource(entryId)
        If src Is Nothing Then Return
        Dim added As ExchangeEntry = ExchangeConnectFlowUi.Run(New OwnerWindow(session.OwnerHandle), String.Empty, src.Entry)
        If added Is Nothing Then Return
        _hub.Forget(added.Id)
        RebuildSources()
        session.Notify(ExchangeEntryText.Added(added.DisplayName), Tone.Ok)
        Main_Form.ApplyResourceChanges(Array.Empty(Of String)())
        If ExchangeViewerCommands.ShouldAskFirstSignIn(added.Id) Then
            Dim qOutcome As DialogOutcome = Await session.ShowAsync(ExternalControlDialogs.FirstSignInQuestion())
            ExchangeViewerCommands.ApplyFirstSignInChoice(added.Id, qOutcome IsNot Nothing AndAlso String.Equals(qOutcome.AnswerId, "yes", StringComparison.Ordinal))
        End If
        Await session.RefreshAsync()
    End Function

    Public Async Function AttachAllAsync(entryId As String, session As IPageSession) As Task Implements IDevicesPageBackend.AttachAllAsync
        Dim src As ServerSource = FindSource(entryId)
        If src Is Nothing Then Return
        Try
            Dim token As CancellationToken = If(src.Cts IsNot Nothing, src.Cts.Token, session.Cancel)
            Dim result As ExchangeAttachAllResult = Await src.Sync.AttachListedAsync(src.Feed.Current, Nothing, token)
            If result.Attached > 0 Then Main_Form.ApplyResourceChanges(Array.Empty(Of String)())
            If result.Skipped.Count > 0 Then
                Await session.ShowAsync(DevicesPage.AttachAllReport(result))
            Else
                session.Notify(ExchangeEntryText.AttachAllLine(result), If(result.Attached > 0, Tone.Ok, If(result.ListKnown, Tone.Info, Tone.Warning)))
            End If
        Catch ex As OperationCanceledException
        End Try
        Await session.RefreshAsync()
    End Function

    Public Function DiagnoseAsync(entryId As String, session As IPageSession) As Task Implements IDevicesPageBackend.DiagnoseAsync
        Dim src As ServerSource = FindSource(entryId)
        If src Is Nothing OrElse src.Entry Is Nothing Then Return Task.CompletedTask
        Dim host As String = src.Entry.Server
        Dim port As Integer = 443
        If host.Contains(":"c) Then
            Dim parts = host.Split(":"c)
            host = parts(0)
            Integer.TryParse(parts(1), port)
        End If
        Dim msg As ConnectionDiagnosisMessage = ConnectionDiagnosisMessages.UnreachableServer
        Dim st As ExchangeAgentState = ExchangeDevicesList.AccountState(src.Feed.Current)
        Select Case st
            Case ExchangeAgentState.SignInAgain : msg = ConnectionDiagnosisMessages.BadCredentials
            Case ExchangeAgentState.PinMismatch : msg = ConnectionDiagnosisMessages.CertificateChanged
            Case Else : msg = ConnectionDiagnosisMessages.UnreachableServer
        End Select
        Dim diagCtx As New ConnectionDiagnosisContext(host, port, ConnectionDiagnosisTarget.Server, msg)
        Return Connection_Diagnosis_Dialog.RunAndShowAsync(New OwnerWindow(session.OwnerHandle), diagCtx)
    End Function

    Public Async Function UpdateAddressAsync(entryId As String, session As IPageSession) As Task Implements IDevicesPageBackend.UpdateAddressAsync
        Dim src As ServerSource = FindSource(entryId)
        If src Is Nothing Then Return
        Dim moved As String = ExchangeEntryMove.Announced(src.Entry.Server, src.Session.PublicEndpoint)
        If moved.Length = 0 Then Return
        If _entries.FindByIdentity(moved, src.Entry.Login) IsNot Nothing Then
            session.Notify(ExchangeEntryText.AddressAlreadyAdded(), Tone.Warning)
            Return
        End If
        Dim name As String = src.Entry.DisplayName
        If Not _entries.Upsert(src.Entry.WithAddress(moved)) Then
            session.Notify(ExchangeEntryText.AddressAlreadyAdded(), Tone.Warning)
            Return
        End If
        _hub.Forget(src.Entry.Id)
        RebuildSources()
        session.Notify(ExchangeEntryText.AddressUpdated(name), Tone.Ok)
        Main_Form.ApplyResourceChanges(Array.Empty(Of String)())
        Await session.RefreshAsync()
    End Function

    Public Sub HandOn(entryId As String, session As IPageSession) Implements IDevicesPageBackend.HandOn
        Dim src As ServerSource = FindSource(entryId)
        If src Is Nothing Then Return
        Dim text As String = ExchangeEntryMove.HandOn(src.Entry, src.Session.PublicEndpoint)
        If text.Length = 0 Then
            session.Notify(ExchangeEntryText.HandOnNoEndpoint(), Tone.Warning)
            Return
        End If
        Try
            Clipboard.SetText(text)
            session.Notify(ExchangeEntryText.HandOnCopied(), Tone.Ok)
        Catch ex As Exception When TypeOf ex Is System.Runtime.InteropServices.ExternalException OrElse TypeOf ex Is InvalidOperationException
            session.Notify(ExchangeEntryText.HandOnCopyFailed(), Tone.Danger)
        End Try
    End Sub

    Public Async Function ChangePasswordAsync(entryId As String, session As IPageSession) As Task Implements IDevicesPageBackend.ChangePasswordAsync
        Dim src As ServerSource = FindSource(entryId)
        If src Is Nothing Then Return
        Dim entry As ExchangeEntry = src.Entry
        Dim answer As ExchangePasswordChangeAnswer = ViewerDialogDoors.ChangePassword(
            New OwnerWindow(session.OwnerHandle), entry.DisplayName & " (" & entry.Login & ")")
        If answer Is Nothing OrElse answer.NewPassword.Length = 0 Then Return
        Try
            Dim token As CancellationToken = If(src.Cts IsNot Nothing, src.Cts.Token, session.Cancel)
            Dim result As ExchangePasswordChangeResult = Await src.Session.ChangePasswordAsync(answer.OldPassword, answer.NewPassword, token)
            Select Case result.Outcome
                Case ExchangePasswordChangeOutcome.Changed
                    StopSource(src)
                    _hub.Forget(entry.Id)
                    RebuildSources()
                    session.Notify(ExchangeEntryText.PasswordChanged(), Tone.Ok)
                Case ExchangePasswordChangeOutcome.Refused
                    session.Notify(ExchangeEntryText.ChangePasswordFailure(result.Refusal), Tone.Danger)
                Case Else
                    session.Notify(ExchangeEntryText.ChangePasswordNoStream(), Tone.Danger)
            End Select
        Catch ex As OperationCanceledException
        End Try
        Await session.RefreshAsync()
    End Function

    Public Function SaveStandardAsync(entryId As String, session As IPageSession) As Task Implements IDevicesPageBackend.SaveStandardAsync
        Dim src As ServerSource = FindSource(entryId)
        If src Is Nothing OrElse Not ExchangeSettingsPort.IsConnected Then Return Task.CompletedTask
        Dim sealedMode As Boolean = src.Session.OffersSealedSettings()
        Dim savedText As String = String.Empty
        Dim execute As Func(Of IReadOnlyList(Of String), CancellationToken, Task(Of String)) =
            Async Function(chosen As IReadOnlyList(Of String), dialogToken As CancellationToken) As Task(Of String)
                Dim formatVersion As Integer = ExchangeSettingsStandard.FormatVersion
                Dim payload As String = String.Empty
                If sealedMode Then
                    Dim dir As IExchangeSealedDirectory = src.Session.SealedDirectory()
                    Dim devices As IReadOnlyList(Of ExchangeSealedDevice) = If(dir Is Nothing, Array.Empty(Of ExchangeSealedDevice)(), dir.Devices())
                    Using ownKey As ExchangeDeviceKey = src.Session.LoadOwnDeviceKey()
                        If ownKey Is Nothing Then
                            Return ExchangeEntryText.TableText(ConnectionDiagnosisMessages.E2eMissing)
                        End If
                        Dim recipients As IReadOnlyList(Of ExchangeSealedRecipient) = ExchangeSettingsStandard.SelectSealedRecipients(
                            src.Entry.DeviceId, ownKey, devices, ExchangeSettingsStandard.Product)
                        Dim sealedResult As ExchangeSettingsSealResult = ExchangeSettingsStandard.SerializeSealed(
                            ExchangeSettingsPort.Current.Invoke(), chosen, src.Entry.DeviceId, ownKey, recipients, ExchangeSettingsStandard.AppId)
                        Select Case sealedResult.Outcome
                            Case ExchangeSettingsSealOutcome.Sealed
                                formatVersion = ExchangeSettingsStandard.FormatVersionSealed
                                payload = sealedResult.Payload
                            Case ExchangeSettingsSealOutcome.TooLarge
                                Return ConnectionDiagnosisLocalization.GetMessageText(ConnectionDiagnosisMessages.InvalidPayload.Code, Localization.CurrentCode)
                            Case ExchangeSettingsSealOutcome.E2eMissing
                                Return ExchangeEntryText.TableText(ConnectionDiagnosisMessages.E2eMissing)
                            Case Else
                                Return ExchangeEntryText.TableText(ConnectionDiagnosisMessages.SealedFailed)
                        End Select
                    End Using
                Else
                    payload = ExchangeSettingsStandard.Serialize(ExchangeSettingsPort.Current.Invoke(), chosen)
                    If Encoding.UTF8.GetByteCount(payload) > ExchangeSettingsStandard.MaxPayloadBytes Then
                        Return ConnectionDiagnosisLocalization.GetMessageText(ConnectionDiagnosisMessages.InvalidPayload.Code, Localization.CurrentCode)
                    End If
                End If
                Dim baseToken As CancellationToken = If(src.Cts IsNot Nothing, src.Cts.Token, session.Cancel)
                Using linked As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(baseToken, dialogToken)
                    Try
                        Dim result As ExchangeSettingsRequestResult = Await src.Session.SaveSettingsStandardAsync(
                            ExchangeSettingsStandard.AppId, formatVersion, payload,
                            ExchangeSettingsStandard.TimestampOf(DateTime.UtcNow), linked.Token)
                        Select Case result.Outcome
                            Case ExchangeSettingsRequestOutcome.Answered
                                savedText = ExchangeEntryText.StandardSaved(result.Version, result.UpdatedAt)
                                Return Nothing
                            Case ExchangeSettingsRequestOutcome.Refused
                                Return ExchangeEntryText.StandardRefusal(result.Refusal)
                            Case ExchangeSettingsRequestOutcome.NotOffered
                                Return ExchangeEntryText.StandardNotOffered()
                            Case ExchangeSettingsRequestOutcome.Protocol
                                Return ExchangeEntryText.StandardProtocol()
                            Case Else
                                Return ExchangeEntryText.SaveStandardNoAnswer()
                        End Select
                    Catch ex As OperationCanceledException
                        If dialogToken.IsCancellationRequested Then Throw
                        Return ExchangeEntryText.SaveStandardNoAnswer()
                    End Try
                End Using
            End Function
        Dim ok As Boolean = ViewerDialogDoors.Standard(New OwnerWindow(session.OwnerHandle), save:=True, src.Entry.DisplayName, sealedMode, execute)
        If ok AndAlso savedText.Length > 0 Then
            Dim noticeText As String = savedText
            KitNotices.Show(New NoticeSpec("devices-standard-saved", NoticeKind.Toast, Function() noticeText) With {
                .Tone = Tone.Ok,
                .Timeout = TimeSpan.FromSeconds(12),
                .OwnerHandle = session.OwnerHandle})
            session.Notify(savedText, Tone.Ok)
        End If
        Return Task.CompletedTask
    End Function

    Public Async Function ReadStandardAsync(entryId As String, session As IPageSession) As Task Implements IDevicesPageBackend.ReadStandardAsync
        Dim src As ServerSource = FindSource(entryId)
        If src Is Nothing OrElse Not ExchangeSettingsPort.IsConnected Then Return
        Dim sealedMode As Boolean = src.Session.OffersSealedSettings()
        Dim applied As Boolean = False
        Dim appliedText As String = String.Empty
        Dim appliedStored As Boolean = False
        Dim execute As Func(Of IReadOnlyList(Of String), CancellationToken, Task(Of String)) =
            Async Function(chosen As IReadOnlyList(Of String), dialogToken As CancellationToken) As Task(Of String)
                Dim baseToken As CancellationToken = If(src.Cts IsNot Nothing, src.Cts.Token, session.Cancel)
                Using linked As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(baseToken, dialogToken)
                    Try
                        Dim result As ExchangeSettingsRequestResult = Await src.Session.GetSettingsStandardAsync(ExchangeSettingsStandard.AppId, linked.Token)
                        Select Case result.Outcome
                            Case ExchangeSettingsRequestOutcome.Answered
                                Dim read As ExchangeSettingsReadResult
                                If result.FormatVersion = ExchangeSettingsStandard.FormatVersionSealed Then
                                    Dim dir As IExchangeSealedDirectory = src.Session.SealedDirectory()
                                    Dim devices As IReadOnlyList(Of ExchangeSealedDevice) = If(dir Is Nothing, Array.Empty(Of ExchangeSealedDevice)(), dir.Devices())
                                    Using ownKey As ExchangeDeviceKey = src.Session.LoadOwnDeviceKey()
                                        read = ExchangeSettingsStandard.Read(ExchangeSettingsPort.Current.Invoke(),
                                                                             result.FormatVersion,
                                                                             result.SettingsPayload, chosen,
                                                                             src.Entry.DeviceId, ownKey,
                                                                             src.Session.SealedTrustStore(), devices,
                                                                             ExchangeSettingsStandard.AppId)
                                    End Using
                                Else
                                    read = ExchangeSettingsStandard.Read(ExchangeSettingsPort.Current.Invoke(),
                                                                         result.FormatVersion,
                                                                         result.SettingsPayload, chosen)
                                End If
                                Select Case read.Outcome
                                    Case ExchangeSettingsReadOutcome.Applied
                                        applied = True
                                        appliedStored = ExchangeSettingsPort.Apply.Invoke(read.Preferences)
                                        appliedText = If(appliedStored, ExchangeEntryText.StandardRead(result.UpdatedAt, read.AppliedCount), ExchangeEntryText.StandardReadNotStored())
                                        Return Nothing
                                    Case ExchangeSettingsReadOutcome.FormatUnsupported
                                        Return ConnectionDiagnosisLocalization.FormatUnsupportedText()
                                    Case ExchangeSettingsReadOutcome.NotAddressed
                                        Return ExchangeEntryText.TableText(ConnectionDiagnosisMessages.SettingsNotAddressed)
                                    Case ExchangeSettingsReadOutcome.KeyChanged
                                        Return ExchangeEntryText.TableText(ConnectionDiagnosisMessages.KeyChanged)
                                    Case ExchangeSettingsReadOutcome.SealedFailed
                                        Return ExchangeEntryText.TableText(ConnectionDiagnosisMessages.SealedFailed)
                                    Case ExchangeSettingsReadOutcome.E2eMissing
                                        Return ExchangeEntryText.TableText(ConnectionDiagnosisMessages.E2eMissing)
                                    Case Else
                                        Return ExchangeEntryText.StandardDamaged()
                                End Select
                            Case ExchangeSettingsRequestOutcome.Refused
                                Return ExchangeEntryText.StandardRefusal(result.Refusal)
                            Case ExchangeSettingsRequestOutcome.NotOffered
                                Return ExchangeEntryText.StandardNotOffered()
                            Case ExchangeSettingsRequestOutcome.Protocol
                                Return ExchangeEntryText.StandardProtocol()
                            Case Else
                                Return ExchangeEntryText.ReadStandardNoAnswer()
                        End Select
                    Catch ex As OperationCanceledException
                        If dialogToken.IsCancellationRequested Then Throw
                        Return ExchangeEntryText.ReadStandardNoAnswer()
                    End Try
                End Using
            End Function
        Dim ok As Boolean = ViewerDialogDoors.Standard(New OwnerWindow(session.OwnerHandle), save:=False, src.Entry.DisplayName, sealedMode, execute)
        If Not ok OrElse Not applied Then Return
        Dim noticeText As String = appliedText
        Dim noticeTone As Tone = If(appliedStored, Tone.Ok, Tone.Warning)
        KitNotices.Show(New NoticeSpec("devices-standard-read", NoticeKind.Toast, Function() noticeText) With {
            .Tone = noticeTone,
            .Timeout = TimeSpan.FromSeconds(12),
            .OwnerHandle = session.OwnerHandle})
        session.Notify(appliedText, noticeTone)
        Await session.RefreshAsync()
    End Function

    Public Async Function SignOutAsync(entryId As String, session As IPageSession) As Task Implements IDevicesPageBackend.SignOutAsync
        Dim src As ServerSource = FindSource(entryId)
        If src Is Nothing Then Return
        Dim name As String = src.Entry.DisplayName
        StopSource(src)
        _hub.Forget(src.Entry.Id)
        ResourcePinMemory.ForgetEntry(src.Entry.Id)
        ExternalControlOnboardingFile.DeleteIfExists(_entries.TokenStoreFor(src.Entry.Id).FolderPath)
        _entries.Remove(src.Entry.Id)
        ViewerCircleRuntime.Current.OnEntryRemoved(src.Entry.Id)
        RebuildSources()
        session.Notify(ExchangeEntryText.SignedOut(name), Tone.Ok)
        Main_Form.ApplyResourceChanges(Array.Empty(Of String)())
        Await session.RefreshAsync()
    End Function

    Public Async Function SignOutThisDeviceAsync(session As IPageSession) As Task Implements IDevicesPageBackend.SignOutThisDeviceAsync
        Dim effectiveSession As IPageSession = If(session, New FallbackDevicesSession(Sub() _notifyUi?.Invoke()))
        Dim hasShareManager As Boolean = ExchangeAccountStore.CreateDefault().IsConfigured()
        Dim outcome As DialogOutcome = Await effectiveSession.ShowAsync(ExternalControlDialogs.SignOutThisDeviceQuestion(hasShareManager))
        If outcome Is Nothing Then Return
        Dim allPrograms As Boolean = String.Equals(outcome.AnswerId, ExternalControlDialogs.SignOutAllProgramsAnswer, StringComparison.Ordinal)
        Dim thisOnly As Boolean = String.Equals(outcome.AnswerId, ExternalControlDialogs.SignOutThisOnlyAnswer, StringComparison.Ordinal)
        If Not allPrograms AndAlso Not thisOnly Then Return

        For Each src As ServerSource In _sources.ToArray()
            If src Is Nothing Then Continue For
            StopSource(src)
            _hub.Forget(src.Entry.Id)
            ResourcePinMemory.ForgetEntry(src.Entry.Id)
            ExternalControlOnboardingFile.DeleteIfExists(_entries.TokenStoreFor(src.Entry.Id).FolderPath)
            _entries.Remove(src.Entry.Id)
            ViewerCircleRuntime.Current.OnEntryRemoved(src.Entry.Id)
        Next
        For Each entry As ExchangeEntry In _entries.Load()
            If entry Is Nothing Then Continue For
            _hub.Forget(entry.Id)
            ResourcePinMemory.ForgetEntry(entry.Id)
            ExternalControlOnboardingFile.DeleteIfExists(_entries.TokenStoreFor(entry.Id).FolderPath)
            _entries.Remove(entry.Id)
            ViewerCircleRuntime.Current.OnEntryRemoved(entry.Id)
        Next
        ViewerCircleRuntime.Current.MarkSignedOutLocally()
        RebuildSources()
        If allPrograms Then
            Await ViewerCircleRuntime.Current.SignOutShareManagerAsync(effectiveSession.Cancel)
        End If
        effectiveSession.Notify(ExternalControlWords.SignedOutThisDeviceNotice(allPrograms), Tone.Ok)
        Main_Form.ApplyResourceChanges(Array.Empty(Of String)())
        Await effectiveSession.RefreshAsync()
    End Function

    Public Async Function SetAutoAttachAsync(entryId As String, enabled As Boolean, session As IPageSession) As Task Implements IDevicesPageBackend.SetAutoAttachAsync
        Dim src As ServerSource = FindSource(entryId)
        If src Is Nothing Then Return
        Dim updated As ExchangeEntry = src.Entry.WithAutoAttach(enabled)
        If enabled Then
            Dim snapshot As ExchangeDirectorySnapshot = src.Feed.Current.Snapshot
            updated = updated.WithSeen(If(snapshot Is Nothing, Array.Empty(Of String)(), snapshot.Resources.Select(Function(r) r.ResourceId)))
        Else
            updated = updated.WithSeen(Array.Empty(Of String)())
        End If
        If _entries.Upsert(updated) Then src.Entry = updated
        Await session.RefreshAsync()
    End Function

    Public Function GetMyDevicesSnapshot() As ViewerMyDevicesSnapshot Implements IDevicesPageBackend.GetMyDevicesSnapshot
        Return ViewerCircleRuntime.Current.BuildMyDevicesSnapshot()
    End Function

    Public Function GetAccessMode() As RemoteControlAccessMode Implements IDevicesPageBackend.GetAccessMode
        Return ExchangeAccessModes.Viewer.Mode
    End Function

    Public Function SetAccessMode(mode As RemoteControlAccessMode) As Boolean Implements IDevicesPageBackend.SetAccessMode
        Dim changed As Boolean = ExchangeAccessModes.Viewer.Mode <> mode
        Dim saved As Boolean = ExchangeAccessModes.Viewer.SetLocally(mode)
        If saved AndAlso changed Then ViewerCircleRuntime.Current.RememberModeChosenByPerson(mode)
        If saved Then _notifyUi?.Invoke()
        Return saved
    End Function

    Public Async Function OpenLinkScreenAsync(session As IPageSession) As Task Implements IDevicesPageBackend.OpenLinkScreenAsync
        Dim effectiveSession As IPageSession = If(session, New FallbackDevicesSession(Sub() _notifyUi?.Invoke()))
        Dim snap As ViewerMyDevicesSnapshot = GetMyDevicesSnapshot()
        Dim isBehind As Boolean = snap.IsFallenOut
        Dim isLinked As Boolean = snap.AnyCircleActive AndAlso Not isBehind
        Dim actions As New LiveLinkScreenActions(Me, effectiveSession)
        If isLinked Then
            Await ViewerLinkDeviceDialog.RunAddDeviceFlowAsync(actions, effectiveSession, effectiveSession.OwnerHandle, effectiveSession.Cancel)
            Return
        End If
        Dim dlg As EditorDialog = ViewerLinkDeviceDialog.CreateDialog(actions, ownerHandle:=effectiveSession.OwnerHandle, joinOnly:=isBehind)
        Dim outcome As DialogOutcome = Await effectiveSession.ShowAsync(dlg)
        If outcome IsNot Nothing AndAlso outcome.IsAffirmative Then
            Main_Form.ApplyResourceChanges(Array.Empty(Of String)())
            Await effectiveSession.RefreshAsync()
            Await ViewerLinkDeviceDialog.ShowDoneAsync(effectiveSession.OwnerHandle,
                Function(spec) effectiveSession.ShowAsync(spec),
                Sub() effectiveSession.CloseWindow(),
                effectiveSession.Cancel)
            Await effectiveSession.RefreshAsync()
        End If
    End Function

    Public Async Function OpenPeerFilesAsync(entryId As String, deviceId As String, session As IPageSession) As Task Implements IDevicesPageBackend.OpenPeerFilesAsync
        Dim effectiveSession As IPageSession = If(session, New FallbackDevicesSession(Sub() _notifyUi?.Invoke()))
        Await ViewerPeerFilesDialog.RunAsync(entryId, deviceId, effectiveSession.OwnerHandle,
            Function(spec) effectiveSession.ShowAsync(spec),
            Sub() effectiveSession.CloseWindow(),
            effectiveSession.Cancel)
    End Function

    Public Sub OpenPeerControl(deviceId As String) Implements IDevicesPageBackend.OpenPeerControl
        ExternalControlViewerHost.SelectDeviceForControl(deviceId)
        OpenExternalControl(openedFromSwitchOn:=False)
    End Sub

    Public Async Function RemoveCircleMemberAsync(entryId As String, deviceId As String, session As IPageSession, Optional deviceName As String = Nothing) As Task Implements IDevicesPageBackend.RemoveCircleMemberAsync
        Dim effectiveSession As IPageSession = If(session, New FallbackDevicesSession(Sub() _notifyUi?.Invoke()))
        Dim result As ExchangeKitCircleRotationResult = Await ViewerCircleRuntime.Current.RemoveCircleMemberAsync(entryId, deviceId, effectiveSession.Cancel)
        If result.Succeeded Then
            Main_Form.ApplyResourceChanges(Array.Empty(Of String)())
            Await effectiveSession.RefreshAsync()
            If Not String.IsNullOrWhiteSpace(deviceName) Then
                effectiveSession.Notify(ExternalControlDialogs.RemovedMyDeviceNotice(deviceName), Tone.Ok)
            End If
        Else
            effectiveSession.Notify(Localization.T("Не удалось удалить ресурс"), Tone.Danger)
        End If
    End Function

    ''' <summary>FMSWIN-1595: removes every program record of one computer in one batch (at most one circle rotation per entry).</summary>
    Public Async Function RemoveCircleMembersAsync(targets As IReadOnlyList(Of KeyValuePair(Of String, String)), session As IPageSession, Optional computerName As String = Nothing) As Task Implements IDevicesPageBackend.RemoveCircleMembersAsync
        Dim effectiveSession As IPageSession = If(session, New FallbackDevicesSession(Sub() _notifyUi?.Invoke()))
        Dim removed As Integer = Await ViewerCircleRuntime.Current.RemoveAccountDevicesBatchAsync(targets, effectiveSession.Cancel)
        If removed > 0 Then
            Main_Form.ApplyResourceChanges(Array.Empty(Of String)())
            Await effectiveSession.RefreshAsync()
            If Not String.IsNullOrWhiteSpace(computerName) Then
                effectiveSession.Notify(ExternalControlDialogs.RemovedMyDeviceNotice(computerName), Tone.Ok)
            End If
        Else
            effectiveSession.Notify(Localization.T("Не удалось удалить ресурс"), Tone.Danger)
        End If
    End Function

    Public Async Function RemoveAccountDeviceAsync(entryId As String, deviceId As String, session As IPageSession, Optional deviceName As String = Nothing) As Task Implements IDevicesPageBackend.RemoveAccountDeviceAsync
        Dim effectiveSession As IPageSession = If(session, New FallbackDevicesSession(Sub() _notifyUi?.Invoke()))
        Dim removed As Boolean = Await ViewerCircleRuntime.Current.RemoveAccountDeviceAsync(entryId, deviceId, effectiveSession.Cancel)
        If removed Then
            Main_Form.ApplyResourceChanges(Array.Empty(Of String)())
            Await effectiveSession.RefreshAsync()
            If Not String.IsNullOrWhiteSpace(deviceName) Then
                effectiveSession.Notify(ExternalControlDialogs.RemovedMyDeviceNotice(deviceName), Tone.Ok)
            End If
        Else
            effectiveSession.Notify(Localization.T("Не удалось удалить ресурс"), Tone.Danger)
        End If
    End Function

    Public Async Function RemoveLongOfflineUnlinkedAsync(targets As IReadOnlyList(Of KeyValuePair(Of String, String)), session As IPageSession) As Task Implements IDevicesPageBackend.RemoveLongOfflineUnlinkedAsync
        Dim effectiveSession As IPageSession = If(session, New FallbackDevicesSession(Sub() _notifyUi?.Invoke()))
        Dim removed As Integer = Await ViewerCircleRuntime.Current.RemoveAccountDevicesBatchAsync(targets, effectiveSession.Cancel)
        If removed > 0 Then
            Main_Form.ApplyResourceChanges(Array.Empty(Of String)())
            Await effectiveSession.RefreshAsync()
            effectiveSession.Notify(ExternalControlDialogs.CleanedOldUnlinkedNotice(removed), Tone.Ok)
        Else
            effectiveSession.Notify(Localization.T("Не удалось удалить ресурс"), Tone.Danger)
        End If
    End Function

    Public Async Function SwitchShareManagerToMyDevicesAsync(session As IPageSession) As Task Implements IDevicesPageBackend.SwitchShareManagerToMyDevicesAsync
        Dim effectiveSession As IPageSession = If(session, New FallbackDevicesSession(Sub() _notifyUi?.Invoke()))
        Dim switched As Boolean = Await ViewerCircleRuntime.Current.SwitchShareManagerToMyDevicesAsync(effectiveSession.Cancel)
        If switched Then
            Main_Form.ApplyResourceChanges(Array.Empty(Of String)())
            effectiveSession.Notify(ExternalControlWords.TextF(ExternalControlKeys.NoticeSamePcJoined, ProductNames.ShareManager), Tone.Ok)
        Else
            effectiveSession.Notify(Localization.T("Не удалось подключиться к ресурсу"), Tone.Warning)
        End If
        Await effectiveSession.RefreshAsync()
    End Function

    Public Function SubscribeCircle(onChanged As Action) As IDisposable Implements IDevicesPageBackend.SubscribeCircle
        Return ViewerCircleRuntime.Current.SubscribeChanged(onChanged)
    End Function

    Private NotInheritable Class LiveLinkScreenActions
        Implements IViewerLinkScreenActions

        Private ReadOnly _owner As LiveDevicesPageBackend
        Private ReadOnly _session As IPageSession

        Friend Sub New(owner As LiveDevicesPageBackend, session As IPageSession)
            _owner = owner
            _session = session
        End Sub

        Public Async Function CreateInviteAsync(ct As CancellationToken) As Task(Of ViewerLinkInviteResult) Implements IViewerLinkScreenActions.CreateInviteAsync
            Try
                If ViewerCircleRuntime.Current.BuildMyDevicesSnapshot().IsFallenOut Then
                    Return New ViewerLinkInviteResult(String.Empty, Nothing, Nothing, ExternalControlWords.Text(ExternalControlKeys.MyDevicesRelinkNote))
                End If
                Dim entryId As String = _owner.SoleEntryId()
                Dim invite As ViewerLinkInviteSession = Await ViewerCircleRuntime.Current.CreateLinkInviteAsync(entryId, ct).ConfigureAwait(False)
                Dim saveFn As Func(Of String, HandOffReport) =
                    Function(targetPath As String) As HandOffReport
                        If invite.WriteToFile(targetPath) Then
                            Return LinkScreenDialogs.SavedReport(targetPath, invite.ExpiresUtc)
                        End If
                        Return New HandOffReport(Localization.T("Не удалось сохранить файл. Ничего не потеряно: прежний файл остался как был."), Tone.Danger)
                    End Function
                Return New ViewerLinkInviteResult(
                    invite.LinkText,
                    invite.ExpiresUtc,
                    saveFn,
                    String.Empty,
                    Sub() ViewerCircleRuntime.Current.DisposeLinkInvite(invite),
                    AddressOf invite.WaitForUsageAsync)
            Catch ex As ExchangeCircleNotDeclaredException
                AppFileLogger.WriteLine("Viewer circle: create invite refused - the server does not list this device as linkable")
                Return New ViewerLinkInviteResult(String.Empty, Nothing, Nothing, ExchangeCircleNotDeclaredException.UserText())
            Catch ex As Exception
                AppFileLogger.WriteLine("Viewer circle: create invite failed - " & ex.GetType().Name)
                Return New ViewerLinkInviteResult(String.Empty, Nothing, Nothing, Localization.T("Не удалось подключиться к ресурсу"))
            End Try
        End Function

        Public Async Function JoinFromInputAsync(input As ExchangeKitCircleLinkInput, ownerHandle As IntPtr, ct As CancellationToken) As Task(Of String) Implements IViewerLinkScreenActions.JoinFromInputAsync
            Dim confirmTrust As Func(Of String, String, Boolean) =
                Function(hostPort As String, fingerprint As String) As Boolean
                    Return ViewerDialogDoors.ConfirmConnectTrust(ownerHandle, hostPort, fingerprint)
                End Function
            Dim res As ExchangeKitCircleJoinResult = Await ViewerCircleRuntime.Current.JoinByLinkInputAsync(input, confirmTrust, ct).ConfigureAwait(False)
            If res.Succeeded Then Return String.Empty
            Dim why As String = LinkJoinFailureText.Text(res)
            Return If(why.Length > 0, why, Localization.T("Не удалось подключиться к ресурсу"))
        End Function

        Public Function PickLinkFile(ownerHandle As IntPtr) As String Implements IViewerLinkScreenActions.PickLinkFile
            Return ViewerDialogDoors.PickOpenFile(ownerHandle, ExternalControlWords.Text(ExternalControlKeys.LinkFileOpen),
                                                  LinkScreenDialogs.OpenLinkFileFilter())
        End Function

        Public Function PickSaveLinkFile(ownerHandle As IntPtr, defaultFileName As String) As String Implements IViewerLinkScreenActions.PickSaveLinkFile
            Return ViewerDialogDoors.PickSaveFile(ownerHandle, ExternalControlWords.Text(ExternalControlKeys.LinkFileSave),
                                                  defaultFileName, LinkScreenDialogs.SaveLinkFileFilter(), ".fmslink")
        End Function

        Public Function ConfirmSasAsync(ct As CancellationToken) As Task(Of String) Implements IViewerLinkScreenActions.ConfirmSasAsync
            Return Task.FromResult(String.Empty)
        End Function

    End Class

    ' ---- internal source lifecycle -------------------------------------------------------------------------

    Private Function FindSource(entryId As String) As ServerSource
        If String.IsNullOrEmpty(entryId) Then Return Nothing
        Return _sources.FirstOrDefault(Function(s) String.Equals(s.Entry.Id, entryId, StringComparison.Ordinal))
    End Function

    Private Sub RebuildSourcesIfNeeded()
        Dim stored As List(Of ExchangeEntry) = If(ExchangeFeatures.IsEnabled(), _entries.Load(), New List(Of ExchangeEntry)())
        If stored.Count <> _sources.Count Then
            RebuildSources()
            Return
        End If
        For i As Integer = 0 To stored.Count - 1
            If Not String.Equals(stored(i).Id, _sources(i).Entry.Id, StringComparison.Ordinal) OrElse
               Not String.Equals(stored(i).Server, _sources(i).Entry.Server, StringComparison.Ordinal) OrElse
               Not String.Equals(stored(i).Pin, _sources(i).Entry.Pin, StringComparison.Ordinal) Then
                RebuildSources()
                Return
            End If
            _sources(i).Entry = stored(i)
        Next
    End Sub

    Private Sub RebuildSources()
        Dim stored As List(Of ExchangeEntry) = If(ExchangeFeatures.IsEnabled(), _entries.Load(), New List(Of ExchangeEntry)())
        For i As Integer = _sources.Count - 1 To 0 Step -1
            Dim src As ServerSource = _sources(i)
            Dim keep As ExchangeEntry = stored.FirstOrDefault(Function(e) String.Equals(e.Id, src.Entry.Id, StringComparison.Ordinal))
            If keep Is Nothing OrElse Not String.Equals(keep.Server, src.Entry.Server, StringComparison.Ordinal) OrElse
               Not String.Equals(keep.Pin, src.Entry.Pin, StringComparison.Ordinal) OrElse
               Not Object.ReferenceEquals(src.Session, _hub.SessionFor(keep)) Then
                StopSource(src)
                If src.Handler IsNot Nothing Then RemoveHandler src.Feed.Changed, src.Handler
                _sources.RemoveAt(i)
            Else
                src.Entry = keep
            End If
        Next
        For Each e As ExchangeEntry In stored
            Dim have As ExchangeEntry = e
            If _sources.Any(Function(s) String.Equals(s.Entry.Id, have.Id, StringComparison.Ordinal)) Then Continue For
            Dim session As ExchangeEntrySession = _hub.SessionFor(e)
            Dim src As New ServerSource With {.Entry = e, .Session = session}
            src.Feed = New ExchangeDevicesFeed(New ExchangeEntryApi(session), AddressOf ExchangeFeatures.IsEnabled, Function() True)
            src.Sync = ExchangeSync.CreateFor(e, New ExchangeEntryApi(session))
            src.Handler = Sub(s, args) OnFeedChanged(src)
            AddHandler src.Feed.Changed, src.Handler
            _sources.Add(src)
            If _running Then StartSource(src)
        Next
    End Sub

    Private Sub StartLoop()
        If _running Then Return
        _running = True
        RebuildSources()
        For Each src As ServerSource In _sources.ToList()
            StartSource(src)
        Next
        If _driveFeed IsNot Nothing AndAlso _driveCts Is Nothing AndAlso _driveFeed.IsOffered() Then
            _driveHandler = Sub(s, args) _notifyUi?.Invoke()
            AddHandler _driveFeed.Changed, _driveHandler
            _driveCts = New CancellationTokenSource()
            Dim token As CancellationToken = _driveCts.Token
            Dim feed As ExchangeDevicesFeed = _driveFeed
            Dim unused As Task = Task.Run(Function() feed.RunAsync(token))
        End If
    End Sub

    Private Sub StopLoop()
        _running = False
        For Each src As ServerSource In _sources.ToList()
            StopSource(src)
        Next
        If _driveFeed IsNot Nothing AndAlso _driveHandler IsNot Nothing Then
            RemoveHandler _driveFeed.Changed, _driveHandler
            _driveHandler = Nothing
        End If
        Dim c As CancellationTokenSource = _driveCts
        _driveCts = Nothing
        If c IsNot Nothing Then
            Try : c.Cancel() : Catch : End Try
            Try : c.Dispose() : Catch : End Try
        End If
    End Sub

    Private Sub StartSource(src As ServerSource)
        If src.Cts IsNot Nothing Then Return
        src.Lease = src.Session.Lease()
        src.Cts = New CancellationTokenSource()
        Dim token As CancellationToken = src.Cts.Token
        Dim feed As ExchangeDevicesFeed = src.Feed
        Dim unused As Task = Task.Run(Function() feed.RunAsync(token))
    End Sub

    Private Sub StopSource(src As ServerSource)
        Dim c As CancellationTokenSource = src.Cts
        src.Cts = Nothing
        If c IsNot Nothing Then
            Try : c.Cancel() : Catch : End Try
            Try : c.Dispose() : Catch : End Try
        End If
        Dim l As IDisposable = src.Lease
        src.Lease = Nothing
        If l IsNot Nothing Then l.Dispose()
    End Sub

    Private Sub OnFeedChanged(src As ServerSource)
        FollowWhenNew(src)
        _notifyUi?.Invoke()
    End Sub

    Private Sub FollowWhenNew(src As ServerSource)
        Dim st As ExchangeDevicesState = src.Feed.Current
        If st.Snapshot Is Nothing OrElse st.Snapshot.Revision = src.LastFollowedRevision Then Return
        src.LastFollowedRevision = st.Snapshot.Revision
        Dim token As CancellationToken = If(src.Cts IsNot Nothing, src.Cts.Token, CancellationToken.None)
        Dim entry As ExchangeEntry = src.Entry
        Dim sync As ExchangeSync = src.Sync
        Dim unused As Task = Task.Run(
            Async Function()
                Dim changed As List(Of String) = Await sync.FollowAllAsync(st, token).ConfigureAwait(False)
                Dim attached As Integer = 0
                Dim circleState As ExchangeCircleState = Nothing
                _entries.CircleStoreFor(entry.Id).TryLoad(circleState)
                Dim hasActiveCircle As Boolean = (circleState IsNot Nothing)
                Try
                    If ViewerCircleFolderPolicy.ShouldAutoAttachInPersonalMode(ExchangeAccessModes.Viewer.Mode, hasActiveCircle, entry.AutoAttach) Then
                        If hasActiveCircle AndAlso ExchangeAccessModes.Viewer.Mode = RemoteControlAccessMode.Personal Then
                            Dim scopeBytes As Byte() = Nothing
                            Dim live As ExchangeControlSession = src.Session.LiveControlSession()
                            If live IsNot Nothing AndAlso live.TryBuildCurrentCircleScope(scopeBytes) Then
                                Dim circleIds As HashSet(Of String) = ViewerCircleFolderPolicy.SelectAutoAttachResourceIds(
                                    st.Snapshot, entry.DeviceId, circleState, scopeBytes, _entries.TrustStoreFor(entry.Id))
                                If circleIds.Count > 0 Then
                                    attached = (Await sync.AttachListedAsync(st, circleIds, token).ConfigureAwait(False)).Attached
                                End If
                            End If
                        ElseIf entry.AutoAttach Then
                            Dim ids As List(Of String) = st.Snapshot.Resources.Select(Function(r) r.ResourceId).ToList()
                            Dim fresh As New HashSet(Of String)(ids.Where(Function(id) Not entry.Seen.Contains(id)), StringComparer.Ordinal)
                            If fresh.Count > 0 AndAlso entry.Seen.Count > 0 Then
                                attached = (Await sync.AttachListedAsync(st, fresh, token).ConfigureAwait(False)).Attached
                            End If
                            _entries.Upsert(entry.WithSeen(ids))
                        End If
                    End If
                Finally
                    circleState?.Dispose()
                End Try
                If changed.Count > 0 OrElse attached > 0 Then
                    Main_Form.ApplyResourceChanges(Array.Empty(Of String)())
                    _notifyUi?.Invoke()
                End If
            End Function)
    End Sub

    Private Function DriveFeedState() As ExchangeDevicesState
        Return If(_driveFeed Is Nothing, ExchangeDevicesState.Hidden, _driveFeed.Current)
    End Function

    Private Shared Function SafeResources() As IReadOnlyList(Of ResourceDescriptor)
        Try
            Return ResourceRegistry.Load()
        Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is IOException
            Return New List(Of ResourceDescriptor)()
        End Try
    End Function

    Private Shared Sub RemoveRegisteredResource(resource As ResourceDescriptor, session As IPageSession)
        Dim source As ResourceListSource = ResourceListSource.Live()
        If source.Remove(resource.Id) Then
            Main_Form.ApplyResourceChanges(New String() {resource.Id})
        Else
            session.Notify(Localization.T("Не удалось удалить ресурс"), Tone.Danger)
        End If
    End Sub

    Private NotInheritable Class Subscription
        Implements IDisposable

        Private _undo As Action

        Friend Sub New(undo As Action)
            _undo = undo
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            Interlocked.Exchange(_undo, Nothing)?.Invoke()
        End Sub
    End Class

    Private NotInheritable Class FallbackDevicesSession
        Implements IPageSession

        Private ReadOnly _refresh As Action

        Friend Sub New(refresh As Action)
            _refresh = refresh
        End Sub

        Public ReadOnly Property OwnerHandle As IntPtr Implements IPageSession.OwnerHandle
            Get
                Dim win = KitWindows.Find(SettingsWindow.Id)
                If win Is Nothing Then Return IntPtr.Zero
                Return New System.Windows.Interop.WindowInteropHelper(win).Handle
            End Get
        End Property

        Public ReadOnly Property Cancel As CancellationToken Implements IPageSession.Cancel
            Get
                Return CancellationToken.None
            End Get
        End Property

        Public Sub Notify(text As String, Optional tone As Tone = Tone.Neutral) Implements IPageSession.Notify
            If String.IsNullOrEmpty(text) Then Return
            Dim capturedText As String = text
            KitNotices.Show(New NoticeSpec("devices-toggle-note", NoticeKind.Toast, Function() capturedText) With {.Tone = tone})
        End Sub

        Public Function RefreshAsync() As Task Implements IPageSession.RefreshAsync
            _refresh?.Invoke()
            Return Task.CompletedTask
        End Function

        Public Function ShowAsync(dialog As DialogSpec) As Task(Of DialogOutcome) Implements IPageSession.ShowAsync
            Return Task.FromResult(KitDialogs.Show(OwnerHandle, dialog))
        End Function

        Public Function RunAsync(progress As ProgressDialog) As Task(Of DialogOutcome) Implements IPageSession.RunAsync
            Return Task.FromResult(KitDialogs.Show(OwnerHandle, progress))
        End Function

        Public Sub Navigate(pageId As String, Optional rowId As String = Nothing) Implements IPageSession.Navigate
        End Sub

        Public Sub OpenWindow(windowId As String, Optional pageId As String = Nothing) Implements IPageSession.OpenWindow
        End Sub

        Public Sub CloseWindow(Optional result As Object = Nothing) Implements IPageSession.CloseWindow
        End Sub

        Public Function RunInStatusAsync(caption As String, work As Func(Of IProgressSink, CancellationToken, Task)) As Task Implements IPageSession.RunInStatusAsync
            Return Task.CompletedTask
        End Function

        Public Sub SetTitleDetail(detail As String) Implements IPageSession.SetTitleDetail
        End Sub

        Public Sub SetStatus(text As String, Optional tone As Tone = Tone.Neutral) Implements IPageSession.SetStatus
        End Sub
    End Class

End Class
#End If
