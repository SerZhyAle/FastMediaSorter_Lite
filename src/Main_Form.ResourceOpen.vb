#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

' How a configured resource is opened from the viewer (007 §3): an address typed or restored, a saved
' resource picked from the list, a document imported. Main_Form.Resource.vb owns what a resource IS once it
' is open (the session, the file list, the refusal point); this partial owns getting there - the password
' when none is stored, the trust prompt for a new server, and what is said when it does not work.
'
' The connection itself is ResourceConnect, with no form in it. What stays here is exactly the part that
' needs a person: three prompts and one status line.
'
' Modern-only.
Partial Public Class Main_Form

    ''' <summary>The connect in flight, cancelled by any change of context (LeaveResource).</summary>
    Private resource_Connect_Cancel As CancellationTokenSource

    ''' <summary>Passwords typed with "remember" off. This run only, by resource id, never written anywhere.</summary>
    Private ReadOnly resource_Session_Passwords As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)

    Private ReadOnly resource_Secrets As IResourceSecretStore = New RegistryResourceSecretStore()

    Private Const Resource_Menu_Recent_Count As Integer = 5

    ' --------------------------------------------------------------------- entry points ----

    ''' <summary>
    ''' A typed, picked or restored folder that is really a resource address. True means it was taken (the
    ''' open continues on its own and the caller must not read a folder); False leaves it a plain path.
    ''' </summary>
    Friend Function TryOpenAsResourceLocator(text As String) As Boolean
        If ExchangeFeatures.IsEnabled() AndAlso text IsNot Nothing AndAlso text.Trim().StartsWith(ExchangeLinkString.Prefix, StringComparison.OrdinalIgnoreCase) Then
            OpenLinkDeviceFromExternal(text.Trim(), isFile:=False)
            Return True
        End If
        ' ticket 187: a pasted connection string in the folder box opens the add dialog, FILLED and stopped - nothing is sent until Connect
        If ExchangeFeatures.IsEnabled() AndAlso ExchangeConnectInput.LooksLikeConnectionString(text) Then
            OpenExchangeConnect(text)
            Return True
        End If
        If Not ResourceLocator.IsLocator(text) Then Return False
        OpenResourceFromLocator(text.Trim())
        Return True
    End Function

    ''' <summary>The viewer's own handling of an argument that is not a path: an address to open, or a
    ''' Share Manager document to import. True when it was taken.</summary>
    Private Function TryHandleResourceArgument(argument As String) As Boolean
        If ExchangeFeatures.IsEnabled() AndAlso String.Equals(Path.GetExtension(argument), ".fmslink", StringComparison.OrdinalIgnoreCase) Then
            OpenLinkDeviceFromExternal(argument, isFile:=True)
            Return True
        End If
        ' ticket 187: a dropped or forwarded .fmsexch file opens the add dialog with its line in the field (the features must be offered)
        If ExchangeFeatures.IsEnabled() AndAlso String.Equals(Path.GetExtension(argument), ".fmsexch", StringComparison.OrdinalIgnoreCase) Then
            Dim bytes As Byte() = ExchangeConsumerPortsFactory.ReadBounded(argument)
            OpenExchangeConnect(System.Text.Encoding.UTF8.GetString(bytes))
            Return True
        End If
        If TryOpenAsResourceLocator(argument) Then Return True
        If Not ResourceImportFlow.IsImportFile(argument) OrElse
           Not String.Equals(Path.GetExtension(argument), ".fmscfg", StringComparison.OrdinalIgnoreCase) Then Return False
        ImportResourceFile(argument)
        Return True
    End Function

    ''' <summary>The "Add from an exchange server.." dialog, opened with text that arrived from outside (a dropped file, a pasted line). The
    ''' text FILLS the form and stops (grammar proposal rule 13): no connection is made until the person pressed Connect. After an add the
    ''' manager is shown, where the account's folders are ticked.</summary>
    Friend Sub OpenExchangeConnect(initialText As String)
        SlideShowStop()
        Dim added As ExchangeEntry = ExchangeConnectFlowUi.Run(Me, initialText, Nothing)
        If added Is Nothing Then Return
        lbl_Status.Text = ExchangeEntryText.Added(added.DisplayName)
        If ExchangeViewerCommands.ShouldAskFirstSignIn(added.Id) Then
            Dim qOutcome As Sza.UiKit.Model.DialogOutcome = KitDialogHost.Show(Me, ExternalControlDialogs.FirstSignInQuestion())
            ExchangeViewerCommands.ApplyFirstSignInChoice(added.Id, qOutcome IsNot Nothing AndAlso String.Equals(qOutcome.AnswerId, "yes", StringComparison.Ordinal))
        End If
        ShowResourceManager()
    End Sub

    Friend Sub OpenLinkDeviceFromExternal(input As String, Optional isFile As Boolean = False)
        SlideShowStop()
        Dim backend As New LiveDevicesPageBackend()
        Dim rawInput As String = If(input, String.Empty).Trim()
        Dim filePath As String = If(isFile, rawInput, String.Empty)
        Dim linkText As String = If(isFile, String.Empty, rawInput)
        If filePath.Length > 0 OrElse linkText.Length > 0 Then
            Dim preview As LinkPreviewInfo = LinkScreenDialogs.InspectInput(linkText, filePath)
            If Not preview.IsValid Then
                KitDialogHost.Show(Me, LinkScreenDialogs.InvalidLinkDialog(ExchangeEntryText.InputRefusal(preview.ErrorReason, String.Empty)))
                Return
            End If
        End If
        Dim isBehind As Boolean = ViewerCircleRuntime.Current.BuildMyDevicesSnapshot().IsFallenOut
        Dim actions As New ExternalLinkScreenActions(Me, backend)
        Dim dlg As Sza.UiKit.Model.EditorDialog = ViewerLinkDeviceDialog.CreateDialog(actions, initialLinkText:=linkText, ownerHandle:=Me.Handle, joinOnly:=isBehind, initialLinkFilePath:=filePath)
        Dim outcome As Sza.UiKit.Model.DialogOutcome = KitDialogHost.Show(Me, dlg)
        If outcome IsNot Nothing AndAlso outcome.IsAffirmative Then
            ApplyResourceChanges(Array.Empty(Of String)())
            ShowLinkDone()
        End If
    End Sub

    ''' <summary>FMSWIN-1489: the "Done" window after a link that came from outside (a .fmslink file or a pasted link).</summary>
    Private Async Sub ShowLinkDone()
        Try
            Await ViewerLinkDeviceDialog.ShowDoneAsync(Me.Handle,
                Function(spec) Task.FromResult(KitDialogHost.Show(Me, spec)),
                Sub() RestoreMainWindow(),
                CancellationToken.None)
        Catch ex As Exception
            AppFileLogger.LogException("Viewer circle: the window after a link failed", ex)
        End Try
    End Sub

    Private NotInheritable Class ExternalLinkScreenActions
        Implements IViewerLinkScreenActions

        Private ReadOnly _owner As Main_Form
        Private ReadOnly _backend As LiveDevicesPageBackend

        Friend Sub New(owner As Main_Form, backend As LiveDevicesPageBackend)
            _owner = owner
            _backend = backend
        End Sub

        Public Function CreateInviteAsync(ct As CancellationToken) As Task(Of ViewerLinkInviteResult) Implements IViewerLinkScreenActions.CreateInviteAsync
            Return Task.FromResult(New ViewerLinkInviteResult(String.Empty, Nothing, Nothing, Localization.T("Не удалось подключиться к ресурсу")))
        End Function

        Public Async Function JoinFromInputAsync(input As ExchangeKitCircleLinkInput, ownerHandle As IntPtr, ct As CancellationToken) As Task(Of String) Implements IViewerLinkScreenActions.JoinFromInputAsync
            Dim confirmTrust As Func(Of String, String, Boolean) =
                Function(hostPort As String, fingerprint As String) As Boolean
                    Return ViewerDialogDoors.ConfirmConnectTrust(ownerHandle, hostPort, fingerprint)
                End Function
            Dim res As ExchangeKitCircleJoinResult = Await ViewerCircleRuntime.Current.JoinByLinkInputAsync(input, confirmTrust, ct).ConfigureAwait(False)
            If res.Succeeded Then Return String.Empty
            Dim why As String = LinkJoinFailureText.Text(res)
            If why.Length > 0 Then Return why
            If res.Outcome = ExchangeKitCircleOutcome.Expired Then
                Return ExchangeEntryText.InputRefusal(ExchangeLinkStringReason.BadExpiry, String.Empty)
            End If
            Return Localization.T("Не удалось подключиться к ресурсу")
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

    ''' <summary>Imports a dropped or forwarded document. One resource stored opens at once - it is what the
    ''' drop was for; several are left in the manager, where the user picks.</summary>
    Private Sub ImportResourceFile(path As String)
        SlideShowStop()
        FinishResourceImport(Function() ResourceImportFlow.ReadFile(path))
    End Sub

    ''' <summary>The tail every import that arrives from outside shares: one stored resource opens at once
    ''' (that is what the drop, the pasted line or the scanned code was for), several are left in the
    ''' manager, nothing stored says nothing further. Spec 227's relayed phone code comes here too.</summary>
    Friend Sub FinishResourceImport(read As Func(Of FmsConfigReadResult))
        Dim stored As IReadOnlyList(Of String) = ResourceImportFlow.Run(Me, read())
        If stored.Count = 0 Then Return
        RefreshResourceButton()
        If stored.Count = 1 Then
            Dim imported As ResourceDescriptor = ResourceRegistry.Load().FirstOrDefault(Function(r) String.Equals(r.Id, stored(0), StringComparison.OrdinalIgnoreCase))
            If imported IsNot Nothing Then
                ConnectAndEnterResource(imported, "")
                Return
            End If
        End If
        lbl_Status.Text = Localization.TF("Добавлено или обновлено ресурсов: {0}", stored.Count)
        ShowResourceManager()
    End Sub

    ''' <summary>The "Resources.." dialog. What it returns to open is opened here; what was removed while
    ''' it was up is closed here if it is the one on screen. The dialog's managed-share handover is this
    ''' form's own Share entry point - a managed row's Edit/Remove in the dialog wakes the Share Manager
    ''' the same way the Settings window's panel does.</summary>
    Friend Sub ShowResourceManager(Optional draft As ResourceDescriptor = Nothing)
        SlideShowStop()
        If draft IsNot Nothing Then PendingResourceDraft.Hold(draft)
        OpenSettings("resources")
    End Sub

    ''' <summary>What every host of a resource editor says back to the viewer when it closes and the
    ''' registry may have changed (ticket 118 13.4): the active resource that was removed is closed,
    ''' the slots that name a resource are dialled afresh, and the toolbar button follows the count.
    ''' One implementation for the manager dialog AND the Settings window, so the two cannot drift.</summary>
    Friend Sub ApplyResourceChanges(removedIds As IReadOnlyList(Of String))
        Dim active As ResourceSession = ActiveResourceSession()
        If active IsNot Nothing AndAlso (removedIds.Any(Function(id) String.Equals(id, active.Resource.Id, StringComparison.OrdinalIgnoreCase)) OrElse
            (active.Resource.PinRequired AndAlso ResourcePinMemory.GetPin(active.Resource) Is Nothing)) Then
            LeaveResource()
            lbl_Status.Text = Localization.T("Ресурс удалён")
        End If
        ' Whatever was edited - an address, a key, a password, a removal - the slots that name a
        ' resource are dialled and asked afresh (007 §4.2).
        ResetRemoteSlots()
        RefreshResourceButton()
    End Sub

    ''' <summary>The resources used most recently, newest first - what the folder menu offers for one click.</summary>
    Friend Function RecentResources() As List(Of ResourceDescriptor)
        Return ResourceRegistry.Load().
            Where(Function(r) r.LastUsedUtc.HasValue).
            OrderByDescending(Function(r) r.LastUsedUtc.Value).
            Take(Resource_Menu_Recent_Count).ToList()
    End Function

    ''' <summary>The entries of the shared resource popup (ticket 118 Ф-2, Q118-7): saved resources in
    ''' the manager's order (last-used first, then name), capped like the folder menu, then «Управление
    ''' ресурсами..». One builder for the folder menu AND the «Ресурс» button, so the two cannot drift.
    ''' The button lists never-opened resources too (Q118-14); the folder menu keeps its recent rule.</summary>
    Friend Function BuildResourceMenuEntries(Optional includeNeverUsed As Boolean = False) As List(Of ChromeMenuItem)
        Dim entries As New List(Of ChromeMenuItem)()
        ' The registered resources AND the local server's shares (the mirror) - one list,
        ' because both are "what this viewer can open".
        Dim all As List(Of ResourceDescriptor) = WorkerShares.Catalog()
        Dim ordered As IEnumerable(Of ResourceDescriptor) = If(includeNeverUsed, all, all.Where(Function(r) r.LastUsedUtc.HasValue))
        For Each r As ResourceDescriptor In ordered.
                OrderByDescending(Function(x) If(x.LastUsedUtc, DateTime.MinValue)).
                ThenBy(Function(x) x.DisplayName, StringComparer.CurrentCultureIgnoreCase).
                Take(Resource_Menu_Recent_Count)
            Dim chosen As ResourceDescriptor = r
            entries.Add(New ChromeMenuItem("resource_" & r.Id) With {.Caption = r.DisplayName, .Tooltip = ResourceMessages.DisplayAddress(r), .Action = Sub() ConnectAndEnterResource(chosen, "")})
        Next
        If ExchangeFeatures.IsEnabled() Then
            entries.Add(New ChromeMenuItem("resource_my_devices") With {.Caption = ExternalControlWords.Text(ExternalControlKeys.MyDevices), .Action = Sub() OpenMyDevicesWindow()})
        End If
        entries.Add(New ChromeMenuItem("resource_manage") With {.Caption = Localization.T("Управление ресурсами.."), .Action = Sub() ShowResourceManager()})
        Return entries
    End Function

    ''' <summary>
    ''' "RE" inside a resource: ask the server for the folder again, then show it. The listing is replaced
    ''' only when the new one arrived whole - a link that drops mid-way leaves the old list and says so,
    ''' because a failed read must never empty the folder on screen (007 §2.2).
    ''' </summary>
    Friend Async Sub RefreshActiveResource(Optional preserveCurrent As Boolean = False)
        Dim session As ResourceSession = ActiveResourceSession()
        If session Is Nothing Then Return
        Dim generation As Integer = resource_Open_Generation
        Dim logicalPaths As Dictionary(Of String, String) = If(preserveCurrent,
            session.Entries.ToDictionary(Function(entry) entry.LocalPath, Function(entry) entry.FullPath, StringComparer.OrdinalIgnoreCase), Nothing)
        lbl_Status.Text = Localization.TF("Обновление списка «{0}»..", session.Resource.DisplayName)
        Try
            Await Task.Run(
                Sub()
                    If session.IncludedSubfolders Then
                        session.LoadListing(session.CurrentDirectory, True, session.Cancellation)
                    Else
                        session.LoadListing(session.CurrentDirectory, session.Cancellation)
                    End If
                End Sub)
            If generation <> resource_Open_Generation OrElse IsDisposed Then Return
            If preserveCurrent Then
                Dim logicalPath As String = Nothing
                logicalPaths.TryGetValue(Current_File_Name, logicalPath)
                If Not LoadFiles() Then Return
                Dim retained As ResourceEntry = session.Entries.FirstOrDefault(Function(entry) String.Equals(entry.FullPath, logicalPath, StringComparison.Ordinal))
                If retained IsNot Nothing Then current_File_Index = IndexOfFileInList(retained.LocalPath)
                ReadShowMediaFile(Mode_SetFile)
            Else
                ReadShowMediaFile(Mode_FolderAndFile)
            End If
            ShowResourceListingLimit(session)
        Catch ex As Exception
            If generation <> resource_Open_Generation OrElse IsDisposed Then Return
            AppFileLogger.LogException("Resource: refreshing the listing", ex)
            lbl_Status.Text = Localization.TF("«{0}»: {1}", session.Resource.DisplayName, ResourceMessages.ForFailure(ResourceFailure.FromException(ex)))
        End Try
    End Sub

    ' --------------------------------------------------------------------- an address ----

    Private Sub OpenResourceFromLocator(locator As String)
        If ResourceLocator.IsDriveLocator(locator) Then
            OpenDriveLocator(locator)
            Return
        End If
        Dim user As String = "", host As String = "", port As Integer = 0, remotePath As String = "/"
        If Not ResourceLocator.TryParse(locator, user, host, port, remotePath) Then
            lbl_Status.Text = Localization.T("Адрес ресурса не распознан")
            Return
        End If
        Dim saved As ResourceDescriptor = ResourceMatching.FindForAddress(ResourceRegistry.Load(), host, port, user, remotePath)
        If saved IsNot Nothing Then
            ConnectAndEnterResource(saved, remotePath)
            Return
        End If
        If ResourceAddressNames.IsStandIn(host) Then
            ' The name of a folder that had no address and is not in the list any more: there is nothing to fill a new resource with.
            lbl_Status.Text = Localization.T("Адрес ресурса не распознан")
            Return
        End If
        ' An address nobody has set up: the form for a new resource opens with it filled in, because a
        ' password has to come from somewhere and a typed address cannot carry one.
        ShowResourceManager(New ResourceDescriptor With {
            .Kind = ResourceKind.Sftp, .Host = host, .Port = If(port > 0, port, 22), .UserName = user,
            .RootPath = remotePath, .DisplayName = host})
    End Sub

    ''' <summary>An address of a folder through Google Drive (the last folder of a previous run, a recent entry). It names a resource by its
    ''' id and opens the record bound to that id: the live record when there is one, whose own connection comes first (item BB), and its paths
    ''' are not the address's, so it opens at its root.</summary>
    Private Sub OpenDriveLocator(locator As String)
        Dim resourceId As String = "", remotePath As String = "/"
        If Not ExchangeFeatures.IsEnabled() OrElse Not ResourceLocator.TryParseDrive(locator, resourceId, remotePath) Then
            lbl_Status.Text = Localization.T("Адрес ресурса не распознан")
            Return
        End If
        Dim bound As List(Of ResourceDescriptor) = ResourceRegistry.Load().Where(Function(r) ResourceOrigin.IsExchange(r) AndAlso String.Equals(r.ExchangeResourceId, resourceId, StringComparison.Ordinal)).ToList()
        Dim live As ResourceDescriptor = bound.FirstOrDefault(Function(r) r.Kind <> ResourceKind.Drive)
        If live IsNot Nothing Then
            ConnectAndEnterResource(live, "")
            Return
        End If
        Dim viaDrive As ResourceDescriptor = bound.FirstOrDefault()
        If viaDrive Is Nothing Then
            lbl_Status.Text = Localization.T("Адрес ресурса не распознан")
            Return
        End If
        ConnectAndEnterResource(viaDrive, remotePath)
    End Sub

    ' --------------------------------------------------------------------- connecting ----

    ''' <summary>
    ''' Connects to <paramref name="descriptor"/> and shows it as the current folder. Everything here is off
    ''' the UI thread except the three prompts, which are marshalled back; any change of context cancels it.
    ''' </summary>
    ''' <param name="startPath">The folder to open when it is not the resource's own root (an address that
    ''' pointed into it); empty for the root.</param>
    ''' <param name="selectRemotePath">Optional remote file path inside <paramref name="startPath"/> to
    ''' display first after listing (for example, a file chosen in the F3 File Manager).</param>
    ''' <param name="holdFirstFile">FMSWIN-1453: list and describe the folder, show nothing until the person asks
    ''' (the "Open files" road of another computer).</param>
    Friend Async Sub ConnectAndEnterResource(descriptor As ResourceDescriptor, startPath As String,
                                              Optional notifyFailure As Action(Of String) = Nothing,
                                              Optional selectRemotePath As String = Nothing,
                                              Optional onOpened As Action = Nothing,
                                              Optional holdFirstFile As Boolean = False,
                                              Optional includeSubfolders As Boolean? = Nothing)
        If descriptor Is Nothing Then Return
        Dim wasLoading As Boolean = IsRemoteFolderLoading()
        LeaveArchive()
        LeaveResource(preserveRemoteLoading:=wasLoading)
        SlideShowStop()

        ' A share of the local SFTP server is a folder of this machine: it opens the plain
        ' local way - no credential, no dial - and the server's own read-only rule keeps
        ' living on its phone side, in the Share Manager.
        If WorkerShares.IsManaged(descriptor) AndAlso Not descriptor.PinRequired Then
            ClearRemoteFolderLoading(restoreStartIfEmpty:=False)
            OpenManagedShareFolder(descriptor, notifyFailure, onOpened, holdFirstFile, startPath)
            Return
        End If

        ' A folder attached through Google Drive has no connection to make: it has no address and no credential, and the first listing is
        ' what asks the other device (ticket 269 P3.3).
        If descriptor.Kind = ResourceKind.Drive Then
            BeginRemoteFolderLoading(RemoteFolderLoadingRules.TargetName(descriptor), Sub() LeaveResource(), keepElapsed:=wasLoading)
            EnterResource(CloneForOpen(descriptor, startPath), New DriveProvider(New ExchangeAgentDriveChannel(), descriptor.ExchangeResourceId, descriptor.ExchangeDeviceName), notifyFailure, selectRemotePath, onOpened, holdFirstFile, startPath:=startPath, includeSubfolders:=includeSubfolders)
            Return
        End If

        Dim cancel As New CancellationTokenSource()
        resource_Connect_Cancel = cancel
        Dim loadingId As Integer = BeginRemoteFolderLoading(RemoteFolderLoadingRules.TargetName(descriptor), Sub() CancelResourceConnect(), keepElapsed:=wasLoading)
        Dim handedToEnter As Boolean = False
        Try
            ' Says how to stop it: a dial to a server can wait a long time, and Esc reads as "close the program" (124 UX-211).
            lbl_Status.Text = Localization.TF("Подключение к «{0}».. Esc - отмена", descriptor.DisplayName)

            ' Ticket 171 rule 4: a resource attached from "My devices" follows its producer - the agent is asked for the current access first, and
            ' when it differs the kept one is replaced and the user told once. Without the agent the kept access simply stays and the resource opens
            ' by its direct addresses as before (rule 8). Nothing happens for a resource of any other origin, nor while the features are not offered.
            If ResourceOrigin.IsExchange(descriptor) AndAlso ExchangeFeatures.IsEnabled() Then
                ' ticket 187: through the resource's own entry (the viewer's own session, no Share Manager); Nothing when the entry is gone
                Dim followSync As ExchangeSync = ExchangeFollowSync.For(descriptor)
                If followSync IsNot Nothing Then
                    Dim followed As ExchangeFollowOutcome = Await followSync.FollowOneAsync(descriptor, descriptor.ExchangeDeviceName, cancel.Token)
                    If cancel.IsCancellationRequested OrElse IsDisposed Then Return
                    descriptor = followed.Descriptor
                    If followed.Changed Then
                        ClearExchangeNotice(descriptor)
                        Notify(ExchangeResourceText.NoticeLine(descriptor.DisplayName), NotifyLevel.Info)
                    End If
                End If
            End If

            Dim password As String = StoredPassword(descriptor)
            Dim typed As Boolean
            Dim remember As Boolean
            Dim retry As Boolean
            Dim outcome As ConnectOutcome = Nothing
            Do
                If password Is Nothing Then
                    Dim answer As SecretAnswer = ViewerDialogDoors.AskPassword(Me, descriptor.DisplayName, descriptor.UserName, retry, showRemember:=True)
                    If answer Is Nothing Then
                        If resource_Connect_Cancel Is cancel Then lbl_Status.Text = Localization.T("Подключение отменено")
                        Return
                    End If
                    password = answer.Secret
                    remember = answer.Remember
                    typed = True
                End If
                If cancel.IsCancellationRequested OrElse IsDisposed Then Return

                Dim chosen As ResourceDescriptor = descriptor
                Dim resourcePin As String = ResourcePinMemory.GetPin(chosen)
                If chosen.PinRequired AndAlso Not chosen.ProtectionUnsupported AndAlso resourcePin Is Nothing Then
                    If Not String.IsNullOrEmpty(chosen.PinSecretHandle) AndAlso Not chosen.PinChanged Then
                        Dim pinRead As CredentialReadResult = ResourceCommit.ReadPin(chosen, resource_Secrets)
                        If pinRead.Outcome = CredentialReadOutcome.Ok Then
                            resourcePin = pinRead.Secret
                        End If
                    End If
                    If resourcePin Is Nothing Then
                        resourcePin = ResourcePinPromptUi.Ask(Me, chosen.DisplayName, retry)
                        If resourcePin Is Nothing Then Return
                    End If
                End If
                ' Ticket 171 rule 6: the tunnel is one more candidate of the race, last; Nothing for a resource of any other origin or while the
                ' exchange client features are not offered
                Dim tunnel As IExchangeTunnelSource = ExchangeTunnelSources.For(chosen, resource_Secrets,
                    Function(fingerprint As String, ct As CancellationToken) AskExchangeTrust(chosen, fingerprint),
                    Function(fingerprint As String) PersistTunnelPin(chosen, fingerprint))
                outcome = Await ResourceConnect.ConnectAsync(chosen, password,
                    Function(fingerprint As String, ct As CancellationToken) AskTrust(chosen, fingerprint),
                    Function(fingerprint As String) ResourcePins.Persist(chosen, fingerprint, AddressOf ResourceRegistry.HiveRead, AddressOf ResourceRegistry.HiveWrite),
                    Function() If(includeSubfolders.HasValue, includeSubfolders.Value, If(chosen.IncludeSubfolders.HasValue, chosen.IncludeSubfolders.Value, modern_Preferences IsNot Nothing AndAlso modern_Preferences.IncludeSubfolders)),
                    cancel.Token, Nothing, tunnel, resourcePin)
                If cancel.IsCancellationRequested OrElse IsDisposed Then
                    DirectCast(outcome.Provider, IDisposable)?.Dispose()
                    Return
                End If
                If outcome.Succeeded Then
                    If descriptor.PinRequired AndAlso Not String.IsNullOrEmpty(resourcePin) Then
                        ResourceCommit.SavePin(descriptor, resourcePin, AddressOf ResourceRegistry.HiveRead, AddressOf ResourceRegistry.HiveWrite, resource_Secrets)
                    End If
                    Exit Do
                End If

                ' A refused password is asked for again - once per answer, never in a loop of its own.
                ' A sign-in the exchange server refused is not the folder's password: asking for that one again would not cure it.
                If outcome.Failure.Kind = ResourceFailureKind.Auth AndAlso Not ExchangeTunnelRules.NeedsSignIn(outcome.Failure) Then
                    If descriptor.PinRequired Then
                        ResourcePinMemory.Forget(descriptor)
                        If Not String.IsNullOrEmpty(descriptor.PinSecretHandle) Then
                            ResourceCommit.MarkPinChanged(descriptor, AddressOf ResourceRegistry.HiveRead, AddressOf ResourceRegistry.HiveWrite)
                        End If
                        retry = True
                        Continue Do
                    End If
                    password = Nothing
                    retry = True
                    resource_Session_Passwords.Remove(descriptor.Id)
                    Continue Do
                End If
                If Await TryOpenThroughDrive(descriptor, outcome.Failure, cancel, notifyFailure, onOpened, holdFirstFile, startPath, includeSubfolders) Then
                    handedToEnter = True
                    Return
                End If
                ReportConnectFailure(descriptor, outcome, notifyFailure)
                Return
            Loop

            RememberAfterSuccess(descriptor, password, typed, remember)
            ' The connect is over: from here a cancel belongs to the session, not to the attempt.
            If resource_Connect_Cancel Is cancel Then resource_Connect_Cancel = Nothing

            Dim opened As ResourceDescriptor = CloneForOpen(descriptor, startPath)
            handedToEnter = True
            EnterResource(opened, outcome.Provider, notifyFailure, selectRemotePath, onOpened, holdFirstFile, startPath:=startPath, includeSubfolders:=includeSubfolders)
        Catch ex As Exception
            AppFileLogger.LogException("Resource: connecting to " & descriptor.DisplayName, ex)
            If resource_Connect_Cancel Is cancel AndAlso Not cancel.IsCancellationRequested AndAlso Not IsDisposed Then
                lbl_Status.Text = Localization.T("Не удалось открыть ресурс")
                Dim message As String = Localization.TF("«{0}»: {1}", descriptor.DisplayName, FailureText.Describe(ex))
                ResourceUiRules.NotifySettingsOpenFailure(notifyFailure, message, ResourceFailure.FromException(ex))
            End If
        Finally
            If resource_Connect_Cancel Is cancel Then resource_Connect_Cancel = Nothing
            If Not handedToEnter Then EndRemoteFolderLoading(loadingId, restoreStartIfEmpty:=True)
            cancel.Dispose()
        End Try
    End Sub

    ''' <summary>Opens a temporary browse connection for the remote peer folder browser dialog (FMSWIN-1502)
    ''' without changing the viewer's active resource session or status bar.</summary>
    Friend Async Function ConnectResourceForBrowseAsync(descriptor As ResourceDescriptor,
                                                        ct As CancellationToken) As Task(Of RemotePeerBrowseConnection)
        If descriptor Is Nothing Then
            Return RemotePeerBrowseConnection.Failed(ResourceMessages.ForFailure(New ResourceFailure(ResourceFailureKind.Unsupported)))
        End If

        If WorkerShares.IsManaged(descriptor) AndAlso Not descriptor.PinRequired Then
            Dim path As String = If(descriptor.RootPath, "").Trim()
            Select Case WorkerShares.ClassifyFolder(path)
                Case WorkerShares.FolderPresence.Present
                    Return RemotePeerBrowseConnection.FromDirectoryProvider(
                        descriptor, New LocalProvider(Function() False), ResourceKind.Local, path, Nothing)
                Case WorkerShares.FolderPresence.Denied
                    Return RemotePeerBrowseConnection.Failed(
                        Localization.TF("«{0}»: нет доступа к папке на этом компьютере - она смонтирована службой. Проверьте общую папку в Share Manager", descriptor.DisplayName))
                Case Else
                    Return RemotePeerBrowseConnection.Failed(
                        Localization.TF("«{0}»: папки нет на диске - проверьте общую папку в Share Manager", descriptor.DisplayName))
            End Select
        End If

        If descriptor.Kind = ResourceKind.Drive Then
            Dim drive As New DriveProvider(New ExchangeAgentDriveChannel(), descriptor.ExchangeResourceId, descriptor.ExchangeDeviceName)
            Return RemotePeerBrowseConnection.FromDriveProvider(descriptor, drive, "/")
        End If

        Try
            If ResourceOrigin.IsExchange(descriptor) AndAlso ExchangeFeatures.IsEnabled() Then
                Dim followSync As ExchangeSync = ExchangeFollowSync.For(descriptor)
                If followSync IsNot Nothing Then
                    Dim followed As ExchangeFollowOutcome = Await followSync.FollowOneAsync(descriptor, descriptor.ExchangeDeviceName, ct)
                    If ct.IsCancellationRequested OrElse IsDisposed Then
                        Return RemotePeerBrowseConnection.Failed(ResourceMessages.ForFailure(New ResourceFailure(ResourceFailureKind.Cancelled)))
                    End If
                    descriptor = followed.Descriptor
                End If
            End If

            Dim password As String = StoredPassword(descriptor)
            Dim typed As Boolean
            Dim remember As Boolean
            Dim retry As Boolean
            Dim outcome As ConnectOutcome = Nothing
            Do
                If password Is Nothing Then
                    Dim answer As SecretAnswer = ViewerDialogDoors.AskPassword(Me, descriptor.DisplayName, descriptor.UserName, retry, showRemember:=True)
                    If answer Is Nothing Then
                        Return RemotePeerBrowseConnection.Failed(ResourceMessages.ForFailure(New ResourceFailure(ResourceFailureKind.Cancelled)))
                    End If
                    password = answer.Secret
                    remember = answer.Remember
                    typed = True
                End If
                If ct.IsCancellationRequested OrElse IsDisposed Then
                    Return RemotePeerBrowseConnection.Failed(ResourceMessages.ForFailure(New ResourceFailure(ResourceFailureKind.Cancelled)))
                End If

                Dim chosen As ResourceDescriptor = descriptor
                Dim resourcePin As String = ResourcePinMemory.GetPin(chosen)
                If chosen.PinRequired AndAlso Not chosen.ProtectionUnsupported AndAlso resourcePin Is Nothing Then
                    If Not String.IsNullOrEmpty(chosen.PinSecretHandle) AndAlso Not chosen.PinChanged Then
                        Dim pinRead As CredentialReadResult = ResourceCommit.ReadPin(chosen, resource_Secrets)
                        If pinRead.Outcome = CredentialReadOutcome.Ok Then
                            resourcePin = pinRead.Secret
                        End If
                    End If
                    If resourcePin Is Nothing Then
                        resourcePin = ResourcePinPromptUi.Ask(Me, chosen.DisplayName, retry)
                        If resourcePin Is Nothing Then
                            Return RemotePeerBrowseConnection.Failed(ResourceMessages.ForFailure(New ResourceFailure(ResourceFailureKind.Cancelled)))
                        End If
                    End If
                End If

                Dim tunnel As IExchangeTunnelSource = ExchangeTunnelSources.For(chosen, resource_Secrets,
                    Function(fingerprint As String, token As CancellationToken) AskExchangeTrust(chosen, fingerprint),
                    Function(fingerprint As String) PersistTunnelPin(chosen, fingerprint))
                outcome = Await ResourceConnect.ConnectAsync(chosen, password,
                    Function(fingerprint As String, token As CancellationToken) AskTrust(chosen, fingerprint),
                    Function(fingerprint As String) ResourcePins.Persist(chosen, fingerprint, AddressOf ResourceRegistry.HiveRead, AddressOf ResourceRegistry.HiveWrite),
                    Function() False,
                    ct, Nothing, tunnel, resourcePin)
                If ct.IsCancellationRequested OrElse IsDisposed Then
                    TryCast(outcome.Provider, IDisposable)?.Dispose()
                    Return RemotePeerBrowseConnection.Failed(ResourceMessages.ForFailure(New ResourceFailure(ResourceFailureKind.Cancelled)))
                End If
                If outcome.Succeeded Then
                    If descriptor.PinRequired AndAlso Not String.IsNullOrEmpty(resourcePin) Then
                        ResourceCommit.SavePin(descriptor, resourcePin, AddressOf ResourceRegistry.HiveRead, AddressOf ResourceRegistry.HiveWrite, resource_Secrets)
                    End If
                    Exit Do
                End If

                If outcome.Failure.Kind = ResourceFailureKind.Auth AndAlso Not ExchangeTunnelRules.NeedsSignIn(outcome.Failure) Then
                    If descriptor.PinRequired Then
                        ResourcePinMemory.Forget(descriptor)
                        If Not String.IsNullOrEmpty(descriptor.PinSecretHandle) Then
                            ResourceCommit.MarkPinChanged(descriptor, AddressOf ResourceRegistry.HiveRead, AddressOf ResourceRegistry.HiveWrite)
                        End If
                        retry = True
                        Continue Do
                    End If
                    password = Nothing
                    retry = True
                    resource_Session_Passwords.Remove(descriptor.Id)
                    Continue Do
                End If

                If ResourceOrigin.IsExchange(descriptor) AndAlso Not descriptor.PinRequired AndAlso ExchangeFeatures.IsEnabled() AndAlso
                   outcome.Failure IsNot Nothing AndAlso outcome.Failure.IsRetryable AndAlso Not String.IsNullOrEmpty(descriptor.ExchangeResourceId) Then
                    Dim fallbackDrive As New DriveProvider(New ExchangeAgentDriveChannel(), descriptor.ExchangeResourceId, descriptor.ExchangeDeviceName)
                    If Await Task.Run(Function() fallbackDrive.TryStartListing("/", ct), ct) Then
                        Return RemotePeerBrowseConnection.FromDriveProvider(descriptor, fallbackDrive, "/")
                    End If
                End If

                Return RemotePeerBrowseConnection.Failed(ResourceMessages.ForFailure(outcome.Failure))
            Loop

            RememberAfterSuccess(descriptor, password, typed, remember)
            Dim dirProvider As IManagerDirectoryProvider = TryCast(outcome.Provider, IManagerDirectoryProvider)
            If dirProvider Is Nothing Then
                TryCast(outcome.Provider, IDisposable)?.Dispose()
                Return RemotePeerBrowseConnection.Failed(ResourceMessages.ForFailure(New ResourceFailure(ResourceFailureKind.Unsupported)))
            End If
            Dim rootPath As String = RemotePeerBrowserModel.EffectiveRoot(outcome.Provider.Kind, descriptor.RootPath)
            Return RemotePeerBrowseConnection.FromDirectoryProvider(
                descriptor, dirProvider, outcome.Provider.Kind, rootPath, TryCast(outcome.Provider, IDisposable))
        Catch ex As OperationCanceledException
            Return RemotePeerBrowseConnection.Failed(ResourceMessages.ForFailure(New ResourceFailure(ResourceFailureKind.Cancelled)))
        Catch ex As Exception
            AppFileLogger.LogException("Resource: browse-connecting to " & descriptor.DisplayName, ex)
            Return RemotePeerBrowseConnection.Failed(Localization.TF("«{0}»: {1}", descriptor.DisplayName, FailureText.Describe(ex)))
        End Try
    End Function

    ''' <summary>A managed share opens like the folder it is: the path goes into the folder
    ''' box and the ordinary local scan reads it - the same triple the typed-folder path
    ''' runs (Main_Form.KeyboardInput). Nothing is stored about it here; the mirror row
    ''' itself stays the Share Manager's. "Not there" and "not for this user" are said
    ''' apart - a service-held FileDO disk is mounted with FileDO's private SYSTEM-only
    ''' DACL, which is a refusal, not an absence.</summary>
    Private Sub OpenManagedShareFolder(descriptor As ResourceDescriptor, notifyFailure As Action(Of String),
                                       Optional onOpened As Action = Nothing, Optional holdFirstFile As Boolean = False,
                                       Optional startPath As String = Nothing)
        Dim rootPath As String = If(descriptor.RootPath, "").Trim()
        Dim path As String = rootPath
        If Not String.IsNullOrWhiteSpace(startPath) AndAlso
           RemotePeerBrowserModel.Contains(ResourceKind.Local, rootPath, startPath) Then
            path = RemotePeerBrowserModel.NormalizePath(ResourceKind.Local, startPath)
        End If
        Dim message As String
        Select Case WorkerShares.ClassifyFolder(path)
            Case WorkerShares.FolderPresence.Present
                Current_Folder_Path = path
                cmbox_Media_Folder.Text = path
                If holdFirstFile Then
                    EnterHeldFolder(descriptor)
                Else
                    ReadShowMediaFile(Mode_FolderAndFile)
                End If
                RecordResourceLastUsed(descriptor.Id)
                ResourceUiRules.NotifySettingsOpened(onOpened)
                Return
            Case WorkerShares.FolderPresence.Denied
                message = Localization.TF("«{0}»: нет доступа к папке на этом компьютере - она смонтирована службой. Проверьте общую папку в Share Manager", descriptor.DisplayName)
            Case Else
                message = Localization.TF("«{0}»: папки нет на диске - проверьте общую папку в Share Manager", descriptor.DisplayName)
        End Select
        lbl_Status.Text = message
        notifyFailure?.Invoke(message)
    End Sub

    ''' <summary>Esc while a connection is being dialled: the attempt is cancelled and the window stays (the
    ''' ladder's CancelConnect rung). The awaiting code sees the cancelled token and unwinds by itself.</summary>
    Private Sub CancelResourceConnect()
        Dim attempt As CancellationTokenSource = resource_Connect_Cancel
        If attempt Is Nothing Then Return
        Try
            attempt.Cancel()
        Catch ex As ObjectDisposedException
            ' The attempt finished a moment ago; nothing is left to cancel.
            Return
        End Try
        Notify(Localization.T("Подключение отменено"), NotifyLevel.Info)
    End Sub

    ''' <summary>The stored credential, the one typed earlier this run, or Nothing when the user must be asked.</summary>
    Private Function StoredPassword(descriptor As ResourceDescriptor) As String
        Dim read As CredentialReadResult = ResourceCommit.ReadCredential(descriptor, resource_Secrets)
        If read.Outcome = CredentialReadOutcome.Ok Then Return read.Secret
        Dim remembered As String = Nothing
        If resource_Session_Passwords.TryGetValue(descriptor.Id, remembered) Then Return remembered
        Return Nothing
    End Function

    ''' <summary>After a connection that worked: a typed password is stored through DPAPI (or kept for this
    ''' run). Last-used is stamped later in <c>EnterResource</c> / <c>OpenManagedShareFolder</c> once the folder
    ''' actually opens. Best effort - a registry that will not take it must never undo a connection that is
    ''' already open.</summary>
    Private Sub RememberAfterSuccess(descriptor As ResourceDescriptor, password As String, typed As Boolean, remember As Boolean)
        If Not typed Then Return
        Try
            Dim current As List(Of ResourceDescriptor) = ResourceRegistry.Load()
            Dim saved As ResourceDescriptor = current.FirstOrDefault(Function(r) String.Equals(r.Id, descriptor.Id, StringComparison.OrdinalIgnoreCase))
            ' A slot that names the same resource (007 §4.2) uses the proved password this run
            ' too, instead of asking for it a second time.
            RemoteSlotConnections.Current?.RememberCredential(descriptor.Id, password)
            If remember AndAlso saved IsNot Nothing Then
                ResourceCommit.Commit(saved, password, AddressOf ResourceRegistry.HiveRead, AddressOf ResourceRegistry.HiveWrite, resource_Secrets)
            Else
                resource_Session_Passwords(descriptor.Id) = password
            End If
        Catch ex As Exception
            AppFileLogger.WriteLine("Resource: could not record a successful open - " & ex.GetType().Name)
        End Try
    End Sub

    ''' <summary>Best-effort persistence of <see cref="ResourceDescriptor.LastUsedUtc"/> after a saved resource
    ''' actually opens (SFTP, SMB, Drive, Drive fallback, or a stored managed share).</summary>
    Private Shared Sub RecordResourceLastUsed(resourceId As String)
        Try
            ResourceRegistry.RecordLastUsed(resourceId)
        Catch ex As Exception
            AppFileLogger.WriteLine("Resource: could not record last-used timestamp - " & ex.GetType().Name)
        End Try
    End Sub

    ''' <summary>The descriptor the session is opened with: the resource, rooted where the address pointed.
    ''' The registry entry is untouched - a path typed once is not a new root.</summary>
    Private Shared Function CloneForOpen(descriptor As ResourceDescriptor, startPath As String) As ResourceDescriptor
        Dim opened As ResourceDescriptor = System.Text.Json.JsonSerializer.Deserialize(Of ResourceDescriptor)(System.Text.Json.JsonSerializer.Serialize(descriptor))
        If Not String.IsNullOrEmpty(startPath) AndAlso
           (descriptor.Kind = ResourceKind.Sftp OrElse descriptor.Kind = ResourceKind.Smb OrElse descriptor.Kind = ResourceKind.Drive) AndAlso
           Not RemotePeerBrowserModel.Contains(descriptor.Kind, descriptor.RootPath, startPath) Then
            opened.RootPath = startPath
        End If
        Return opened
    End Function

    ''' <summary>Item BB: Drive is the last road. When every live channel of a folder of the account failed - and only then, a refusal being an
    ''' answer and not a dead road - the same folder is asked for through Drive and opens read-only for this visit. The stored record stays as
    ''' it is, so the next open tries the live roads again; a typed password was not proved and is not remembered. False leaves the failure of
    ''' the live roads as the one to report: the folder is not listed on Drive, or nobody is signed in there.</summary>
    Private Async Function TryOpenThroughDrive(descriptor As ResourceDescriptor, failure As ResourceFailure, cancel As CancellationTokenSource,
                                               notifyFailure As Action(Of String), Optional onOpened As Action = Nothing,
                                               Optional holdFirstFile As Boolean = False,
                                               Optional startPath As String = "",
                                               Optional includeSubfolders As Boolean? = Nothing) As Task(Of Boolean)
        If Not ResourceOrigin.IsExchange(descriptor) OrElse descriptor.PinRequired OrElse Not ExchangeFeatures.IsEnabled() Then Return False
        If failure Is Nothing OrElse Not failure.IsRetryable OrElse String.IsNullOrEmpty(descriptor.ExchangeResourceId) Then Return False
        Dim provider As New DriveProvider(New ExchangeAgentDriveChannel(), descriptor.ExchangeResourceId, descriptor.ExchangeDeviceName)
        Dim token As CancellationToken = cancel.Token
        If Not Await Task.Run(Function() provider.TryStartListing("/", token)) Then Return False
        If resource_Connect_Cancel Is cancel Then resource_Connect_Cancel = Nothing
        Dim opened As ResourceDescriptor = CloneForOpen(descriptor, "")
        opened.Kind = ResourceKind.Drive
        opened.RootPath = "/"
        opened.ReadOnlyHint = True
        Dim driveStart As String = If(Not String.IsNullOrEmpty(startPath) AndAlso RemotePeerBrowserModel.Contains(ResourceKind.Drive, "/", startPath), startPath, "/")
        EnterResource(opened, provider, notifyFailure, onOpened:=onOpened, holdFirstFile:=holdFirstFile, startPath:=driveStart, includeSubfolders:=includeSubfolders)
        Return True
    End Function

    ' ------------------------------------------------------------------------ prompts ----

    ''' <summary>The trust prompt for a server not seen before. Runs on the pool thread that is dialling and
    ''' marshals to the UI thread; Cancel is the default, and anything but an explicit Yes is a No.</summary>
    Private Function AskTrust(descriptor As ResourceDescriptor, fingerprint As String) As Boolean
        If IsDisposed OrElse Not IsHandleCreated Then Return False
        Dim answer As Object = Me.Invoke(New Func(Of Object)(
            Function() CObj(AskDialogs.Choose(Me, AskSpecs.TrustNewServer(descriptor.DisplayName, fingerprint)))))
        Return CInt(answer) = AskSpecs.TrustAccept
    End Function

    ''' <summary>The trust prompt for the EXCHANGE server of an outsider link (ticket 171 C4, DEVICE-EXCHANGE item D): asked only for a certificate the
    ''' platform does not trust, with its fingerprint; Cancel is the default and anything but an explicit Yes is a No. Runs on the pool thread that is
    ''' dialling and marshals to the UI thread.</summary>
    Private Function AskExchangeTrust(descriptor As ResourceDescriptor, fingerprint As String) As Boolean
        If IsDisposed OrElse Not IsHandleCreated Then Return False
        Dim answer As Object = Me.Invoke(New Func(Of Object)(
            Function() CObj(ViewerDialogDoors.ConfirmTrust(Me, ExchangeResourceText.CertificateTitle(),
                                                           ExchangeResourceText.CertificateQuestion(If(descriptor.TunnelHost, ""), fingerprint),
                                                           fingerprint, "q.resource-cert"))))
        Return CBool(answer)
    End Function

    ''' <summary>Stores the exchange certificate the user accepted for this link, BEFORE the tunnel connects. False means it was not stored, and the
    ''' tunnel does not open - there is no "accept any certificate".</summary>
    Private Shared Function PersistTunnelPin(descriptor As ResourceDescriptor, fingerprint As String) As Boolean
        If descriptor Is Nothing OrElse Not ExchangeTrust.IsFingerprint(fingerprint) Then Return False
        Try
            Dim all As List(Of ResourceDescriptor) = ResourceRegistry.Load()
            Dim saved As ResourceDescriptor = all.FirstOrDefault(Function(r) String.Equals(r.Id, descriptor.Id, StringComparison.OrdinalIgnoreCase))
            If saved Is Nothing Then Return False
            saved.TunnelPin = fingerprint
            ResourceRegistry.Save(all)
            descriptor.TunnelPin = fingerprint
            Return True
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is InvalidOperationException
            Return False
        End Try
    End Function

    ''' <summary>The notice that an attached resource's access was updated has been said (in the status line), so the flag goes: told once.</summary>
    Private Shared Sub ClearExchangeNotice(descriptor As ResourceDescriptor)
        Try
            Dim all As List(Of ResourceDescriptor) = ResourceRegistry.Load()
            Dim saved As ResourceDescriptor = all.FirstOrDefault(Function(r) String.Equals(r.Id, descriptor.Id, StringComparison.OrdinalIgnoreCase))
            If saved Is Nothing OrElse saved.ExchangeNotice Is Nothing Then Return
            saved.ExchangeNotice = Nothing
            ResourceRegistry.Save(all)
            descriptor.ExchangeNotice = Nothing
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is InvalidOperationException
            AppFileLogger.WriteLine("Resource: a notice could not be cleared - " & ex.GetType().Name)
        End Try
    End Sub

    ''' <summary>Says why it did not open. A host key that is not the pinned one gets a dialog with BOTH
    ''' fingerprints - it is the one failure that may be an attack and must not scroll past in a status line;
    ''' everything else is one sentence in the status line.</summary>
    Private Sub ReportConnectFailure(descriptor As ResourceDescriptor, outcome As ConnectOutcome,
                                    Optional notifyFailure As Action(Of String) = Nothing)
        Dim refusal As HostKeyDecision = outcome.HostKeyRefusal
        If outcome.Failure.Kind = ResourceFailureKind.KeyMismatch AndAlso refusal IsNot Nothing Then
            lbl_Status.Text = ResourceMessages.ForFailure(outcome.Failure)
            ViewerBox.ShowNamed(Me, "AS-OK", "q.resource-pin-mismatch",
                Localization.TF("Ключ сервера «{0}» не совпал с запомненным.{1}Запомнен: {2}{1}Предложен: {3}{1}{1}Это может быть переустановка сервера - а может быть подмена. Подключение отменено. Если вы уверены в сервере, откройте «Изменить..» в списке ресурсов и забудьте его ключ.",
                                descriptor.DisplayName, vbLf, refusal.Expected, refusal.Received),
                Localization.T("Ключ сервера изменился"), MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Return
        End If
        If outcome.Failure.Kind = ResourceFailureKind.Cancelled Then
            ' Declining the trust prompt is the user's answer, not a failure to report.
            lbl_Status.Text = Localization.T("Подключение отменено")
            Return
        End If
        Dim message As String = Localization.TF("«{0}»: {1}", descriptor.DisplayName, ResourceMessages.ForFailure(outcome.Failure))
        lbl_Status.Text = message
        ResourceUiRules.NotifySettingsOpenFailure(notifyFailure, message, outcome.Failure)

        ' Spec 232 T-2: launch connection diagnosis on connection failure
        Dim msg As ConnectionDiagnosisMessage = ConnectionDiagnosisMessages.UnreachableServer
        If outcome.Failure.Kind = ResourceFailureKind.Auth Then
            msg = ConnectionDiagnosisMessages.BadCredentials
        ElseIf outcome.Failure.Kind = ResourceFailureKind.KeyMismatch Then
            msg = ConnectionDiagnosisMessages.CertificateChanged
        End If
        Dim host As String = If(descriptor IsNot Nothing, descriptor.Host, "")
        Dim port As Integer = If(descriptor IsNot Nothing, descriptor.Port, 0)
        If descriptor IsNot Nothing AndAlso descriptor.NoDirectAddress Then
            ' The folder has no address of its own now; the only server on its way is the exchange server.
            Dim server As ExchangeServerAddress = ExchangeTunnelSources.ServerOf(descriptor)
            If server Is Nothing Then Return
            host = server.Host
            port = server.Port
        End If
        Dim ctx As New ConnectionDiagnosisContext(host, port, ConnectionDiagnosisTarget.Server, msg)
        Dim ignoredTask = Connection_Diagnosis_Dialog.RunAndShowAsync(Me, ctx)
    End Sub

End Class
#End If
