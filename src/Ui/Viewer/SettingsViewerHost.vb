#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Threading.Tasks
Imports System.Windows.Forms

''' <summary>
''' The one door through which a page of the kit window `settings` reaches the viewer without naming a form
''' (FMSWIN-0393 20-B1). A page slice adds the members its rows name and nothing else; a test sets a fake.
''' </summary>
Friend Interface ISettingsViewerHost

    Sub SetUiLanguage(code As String)
    Function ResetChromePanelPlaces() As Boolean
    Sub ShowWelcome()
    ''' <summary>Marks the reset and posts the viewer's close (the old window made the second call when Table_Form closed).</summary>
    Sub RequestResetClose()
    ''' <summary>The system save dialog of the settings export, owned by <paramref name="owner"/>; Nothing on cancel.</summary>
    Function PickSettingsExportPath(owner As IntPtr) As String
    ''' <summary>The system open dialog of the settings import, owned by <paramref name="owner"/>; Nothing on cancel.</summary>
    Function PickSettingsImportPath(owner As IntPtr) As String
    Function ApplyPreferences() As Boolean
    ''' <summary>20-C1: puts an imported or default profile into the live preferences object, reloads the custom hotkeys and writes
    ''' at once (what Table_Form.ApplyImportedPreferencesWithBackup did); True when the write reached the registry.</summary>
    Function ReplacePreferences(incoming As ModernViewerPreferences) As Boolean
    ''' <summary>20-C3: writes the module flags to the registry at once (<c>Main_Form.SaveSettingsNow</c>); a page that sets a
    ''' <c>Common_Module</c> flag calls it after the write. 20-C2 uses the same member (Grep before adding).</summary>
    Sub SaveSettingsNow()
    ''' <summary>20-C3: repaints the picture on screen (<c>Main_Form.RepaintMedia</c>).</summary>
    Sub RepaintMedia()
    ''' <summary>20-C3: drops the stored animation videos (<c>Main_Form.PurgeAnimationVideoStore</c>).</summary>
    Sub PurgeAnimationVideoStore()
    ''' <summary>20-C3: draws or clears the perspective bars now (<c>Main_Form.RefreshPerspective</c>).</summary>
    Sub RefreshPerspective()
    ''' <summary>20-C3: one of the three file-information flags, which are public fields of Main_Form and not of the module.
    ''' Ids: show_picture_size, show_file_size, show_file_date.</summary>
    Function InfoFlag(id As String) As Boolean
    Sub SetInfoFlag(id As String, value As Boolean)
    ''' <summary>20-D1: reloads the folder list after include_video_navigation or include_audio_navigation changed
    ''' (<c>Main_Form.ApplyMediaKindNavigationPreferenceChange</c>).</summary>
    Sub ApplyMediaKindNavigation()
    ''' <summary>20-D1: the common default video and audio volume as a percent, 0..100 (<c>Main_Form.CurrentVideoVolumePercent</c>).</summary>
    Function VideoVolumePercent() As Integer
    ''' <summary>20-D1: whether playback starts muted (<c>Main_Form.CurrentVideoMuted</c>).</summary>
    Function VideoMuted() As Boolean
    ''' <summary>20-D1: sets the common volume (percent 0..100) and the mute flag at once
    ''' (<c>Main_Form.SetVideoAudioState(percent / 100.0, muted)</c>; the volume there is a fraction).</summary>
    Sub SetVideoAudio(percent As Integer, muted As Boolean)
    ''' <summary>20-D2: whether the viewer is listed in «Открыть с помощью» for .fd-sec containers
    ''' (<c>Main_Form.IsSecureContainerOpenWithRegistered</c>; reads the registry, so never inside a lambda of a row).</summary>
    Function SecureOpenWithRegistered() As Boolean
    ''' <summary>20-D2: adds (<paramref name="register"/> True) or removes the per-user .fd-sec «Открыть с помощью» entry
    ''' (<c>Main_Form.RegisterSecureContainerOpenWith</c> / <c>UnregisterSecureContainerOpenWith</c>); False when the registry
    ''' write failed.</summary>
    Function SetSecureOpenWith(register As Boolean) As Boolean
    ''' <summary>20-F1: the live OCR and translation settings object (<c>Main_Form.EnsureOcrSettings</c>).</summary>
    Function EnsureOcrSettings() As OcrTranslateSettings
    ''' <summary>20-F1: pushes an edit of the OCR rows into the viewer (<c>Main_Form.OnOcrSettingsEditedFromSettingsWindow</c>).</summary>
    Sub OnOcrSettingsEdited(rebuildEngine As Boolean, maybeAutoRun As Boolean)
    ''' <summary>20-F1: drops the cached recognition results (<c>Main_Form.ClearOcrResultCache</c>).</summary>
    Sub ClearOcrResultCache()
    ''' <summary>20-F1: shows or hides the translation overlay (<c>Main_Form.SetOcrOverlayVisibility</c>).</summary>
    Sub SetOcrOverlayVisibility(visible As Boolean)
    ''' <summary>20-F1: marks the preferences changed so the viewer's flush timer saves them (<c>Main_Form.MarkSettingsDirty</c>).</summary>
    Sub MarkSettingsDirty()
    ''' <summary>20-F1: the OCR engine questions and the language pack download of <c>Table_Form.Ocr.vb</c> :847-889, owned by
    ''' the Settings window. True when the pack is now present; False when the engine was refused, the download was cancelled
    ''' or the person declined to retry (each of those has already said its own words).</summary>
    Function DownloadOcrPackAsync(owner As IntPtr, tessLangs As String, preferBest As Boolean) As Task(Of Boolean)
    ''' <summary>20-F1: the Tesseract language codes of <paramref name="tessLangs"/> that are not on disk (reads the disk).</summary>
    Function MissingOcrPacks(tessLangs As String, preferBest As Boolean) As IReadOnlyList(Of String)
    ''' <summary>FMSWIN-0629 (OCR-OVERLAY 1.5 A.1): whether a recognition run is in flight
    ''' (<c>Main_Form.OcrRecognitionRunning</c>) - the removal control refuses while one runs, so a
    ''' pack is never removed mid-run.</summary>
    Function OcrRecognitionRunning() As Boolean
    ''' <summary>FMSWIN-0629 (OCR-OVERLAY 1.5 A.1): removes one installed downloaded pack - the
    ''' <paramref name="code"/>.traineddata file of the tier's per-user directory - and returns the
    ''' verdict to show. Refuses while a recognition runs; the language preference, the captured
    ''' files, the recognized text, the translations and the OCR cache are untouched.</summary>
    Function RemoveOcrPack(code As String, preferBest As Boolean) As CommandResult
    ''' <summary>20-F1: the Ollama install flow of <c>Table_Form.Ocr.vb</c> :700-765; Nothing when the person declined or
    ''' cancelled (a cancel has its own note).</summary>
    Function InstallOllamaAsync(owner As IntPtr) As Task(Of CommandResult)
    ''' <summary>20-F1: the model pull flow of <c>Table_Form.Ocr.vb</c> :797-845; Nothing when declined or cancelled.</summary>
    Function PullOllamaModelAsync(owner As IntPtr, endpoint As String, model As String) As Task(Of CommandResult)
    ''' <summary>20-F2: the ports of the send-logs hand-off filled from the viewer (owner window, version, the pin of the
    ''' main window, the clipboard), as <c>Table_Form.SendLogs.vb</c> fills them.</summary>
    Function LogPackagePortsFor(owner As IntPtr) As LogPackagePorts
    ''' <summary>20-F2: deletes the stored recognition results on disk (<c>Main_Form.ClearOcrResultCacheOnDisk</c>).</summary>
    Function ClearOcrDiskCache() As CacheCleanupResult
    ''' <summary>20-F2: drops the in-memory recognition results only (<c>Main_Form.ClearOcrResultCache(memoryOnly:=True)</c>).</summary>
    Sub ClearOcrMemoryCache()
    ''' <summary>20-C2: applies recipients overlay visibility and appearance (<c>Main_Form.ApplyRecipientsOverlay</c>).</summary>
    Sub ApplyRecipientsOverlay()
    ''' <summary>20-C2: resets the recipients overlay to its chosen corner (<c>Main_Form.ResetRecipientsOverlayPosition</c>).</summary>
    Sub ResetRecipientsOverlayPosition()
    ''' <summary>20-C2: moves the current file to <paramref name="slot"/> or deletes on slot 0 (<c>Main_Form.DoKey</c>).</summary>
    Sub DoKey(slot As Integer)
    ''' <summary>20-C2: copies the current file to <paramref name="slot"/> (<c>Main_Form.DoKeyAsCopy</c>).</summary>
    Sub DoKeyAsCopy(slot As Integer)
    ''' <summary>20-C2: live key label of destination slot 1..10 (<c>Main_Form.SlotKeyLabel</c>).</summary>
    Function SlotKeyLabel(slot As Integer) As String
    ''' <summary>20-C2: live key label of the delete row (<c>Main_Form.DeleteKeyLabel</c>).</summary>
    Function DeleteKeyLabel() As String
    ''' <summary>20-C2: cached slot health verdict without probing (<c>Main_Form.CachedSlotVerdict</c>).</summary>
    Function CachedSlotVerdict(destination As String) As SlotVerdict
    ''' <summary>20-C2: triggers a background probe of <paramref name="destination"/> (<c>Main_Form.RefreshSlotHealth</c>).</summary>
    Sub RefreshSlotHealth(destination As String, onDone As Action)
    ''' <summary>20-C2: localized health note for a slot verdict (<c>Main_Form.SlotHealthNote</c>).</summary>
    Function SlotHealthNote(verdict As SlotVerdict) As String
    ''' <summary>20-C2: system folder dialog for recipient <paramref name="slot"/>, owned by <paramref name="owner"/>; Nothing on cancel.</summary>
    Function PickSlotFolder(owner As IntPtr, slot As Integer, start As String) As String
    ''' <summary>20-C2: registered resources and local shares for slot destination picking (<c>WorkerShares.Catalog</c>).</summary>
    Function ResourceCatalog() As IReadOnlyList(Of ResourceDescriptor)
    ''' <summary>FMSWIN-0476: system folder dialog for saved video frames, owned by <paramref name="owner"/>; Nothing on cancel.</summary>
    Function PickVideoFramesFolder(owner As IntPtr, start As String) As String
    ''' <summary>21-D1: reloads the active custom hotkey map (<c>Main_Form.ReloadCustomHotkeys</c>).</summary>
    Sub ReloadCustomHotkeys()
    ''' <summary>21-E: supported extension groups by kind (<c>Main_Form.SupportedExtensionGroups</c>).</summary>
    Function SupportedExtensionGroups() As List(Of KeyValuePair(Of String, String()))
    ''' <summary>21-E: whether the viewer runs as an MSIX-packaged app (<c>Main_Form.IsPackagedApp</c>).</summary>
    Function IsPackagedApp() As Boolean
    ''' <summary>21-E: registers image associations or opens Windows Settings (<c>Main_Form.AssociateAllImageFormatsWithThisApp</c>).</summary>
    Sub AssociateAllImageFormats()
    ''' <summary>21-E: registers video/audio associations or opens Windows Settings (<c>Main_Form.AssociateAllVideoFormatsWithThisApp</c>).</summary>
    Sub AssociateAllVideoFormats()
    ''' <summary>21-E: whether .fmsbcast is registered in Open with (<c>Main_Form.IsLiveBroadcastOpenWithRegistered</c>).</summary>
    Function IsLiveBroadcastOpenWithRegistered() As Boolean
    ''' <summary>21-E: registers or unregisters .fmsbcast in Open with; False on registry failure.</summary>
    Function SetLiveBroadcastOpenWith(register As Boolean) As Boolean
    ''' <summary>FMSWIN-0518: writes or removes Explorer context menu entries for the active preferences.</summary>
    Function SyncExplorerContextMenu() As Boolean
    ''' <summary>FMSWIN-0518: removes all Explorer context menu entries registered by this product.</summary>
    Function RemoveExplorerContextMenu() As Boolean
    ''' <summary>21-F: copy of the recent files list in stored order (<c>Main_Form.RecentFilesSnapshot</c>).</summary>
    Function RecentFilesSnapshot() As List(Of String)
    ''' <summary>21-F: copy of the recent folders list in stored order (<c>Main_Form.RecentFoldersSnapshot</c>).</summary>
    Function RecentFoldersSnapshot() As List(Of String)
    ''' <summary>21-F: persists the edited recent lists (<c>Main_Form.ReplaceRecentHistory</c>).</summary>
    Sub ReplaceRecentHistory(files As List(Of String), folders As List(Of String))
    ''' <summary>21-F: opens a recent file or folder in the viewer (<c>Main_Form.OpenHistoryEntry</c>).</summary>
    Sub OpenHistoryEntry(entry As String)
    ''' <summary>21-C2: whether the EPUB reader host is available on this runtime (<c>Main_Form.EpubReaderHostAvailable</c>).</summary>
    Function EpubReaderHostAvailable() As Boolean
    ''' <summary>21-C3: deletes completed doc-html-translate result folders (<c>Main_Form.ClearDocumentResultsAsync</c>).</summary>
    Function ClearDocumentResultsAsync() As Task(Of (Removed As Integer, Kept As Integer))

    ''' <summary>21-G1: whether the Share Manager executable is installed beside the viewer (<c>Main_Form.ShareComponentInstalled</c>).</summary>
    Function ShareComponentInstalled() As Boolean
    ''' <summary>21-G1: whether the folder-sharing component is installed (<c>InstallComponentSelection.Current.Sharing</c>).</summary>
    Function SharingComponentInstalled() As Boolean
    ''' <summary>21-G1: whether the scheduled-operations component is installed (<c>InstallComponentSelection.Current.Scheduling</c>).</summary>
    Function SchedulingComponentInstalled() As Boolean
    ''' <summary>21-G1: count of local shares published by this PC (<c>WorkerShares.Load().Count</c>).</summary>
    Function LocalShareCount() As Integer
    ''' <summary>21-G1: whether a local camera is available for QR scanning (<c>CameraPresence.IsCameraPresent</c>).</summary>
    Function CameraPresent() As Boolean
    ''' <summary>21-G1: opens the Share Manager main window (<c>Main_Form.OpenShareManagerWindow</c>).</summary>
    Sub OpenShareManagerWindow()
    ''' <summary>FMSWIN-0521: whether the Media Exchange Server payload is installed (<c>Main_Form.ExchangeServerComponentInstalled</c>).</summary>
    Function ExchangeServerComponentInstalled() As Boolean
    ''' <summary>FMSWIN-0521: opens the Scheduled file operations window (<c>Main_Form.ActivateScheduleWindowEntryPoint</c>).</summary>
    Sub OpenScheduledOperationsWindow()
    ''' <summary>FMSWIN-0521: opens the Media Exchange Server window (<c>Main_Form.ActivateExchangeServerEntryPoint</c>).</summary>
    Sub OpenExchangeServerWindow()
    ''' <summary>21-G1: opens a saved resource in the viewer (<c>Main_Form.ConnectAndEnterResource</c>).</summary>
    Sub ConnectAndEnterResource(descriptor As ResourceDescriptor, Optional notifyFailure As Action(Of String) = Nothing,
                                Optional onOpened As Action = Nothing)
    ''' <summary>21-G1 / 21-H: tells the viewer that resources changed or were removed (<c>Main_Form.ApplyResourceChanges</c>).</summary>
    Sub ApplyResourceChanges(removedIds As IReadOnlyList(Of String))
    ''' <summary>21-G1: launches Share Manager camera QR scan (<c>Main_Form.ActivateShareEntryPoint</c>).</summary>
    Sub ActivateShareScanCamera()
    ''' <summary>21-G1: creates the resource list source (live in the viewer, in-memory in fixtures/tests).</summary>
    Function CreateResourceListSource() As ResourceListSource
    ''' <summary>21-G1: shows the resource export dialog owned by <paramref name="owner"/>.</summary>
    Sub ShowResourceExport(owner As IntPtr, descriptor As ResourceDescriptor, secrets As IResourceSecretStore)
    ''' <summary>21-G1: opens the system file picker for .fmscfg / QR image import; Nothing on cancel.</summary>
    Function PickResourceImportFile(owner As IntPtr) As String
    ''' <summary>21-G1: shows the phone-code intake dialog; Nothing when cancelled or no code received.</summary>
    Function ShowResourcePhoneCode(owner As IntPtr) As String
    ''' <summary>21-G1 / 20-E1: runs and displays the connection diagnosis flow.</summary>
    Function RunConnectionDiagnosisAsync(owner As IntPtr, context As ConnectionDiagnosisContext) As Task

    ''' <summary>20-E1: whether the exchange client feature gate is open (<c>ExchangeFeatures.IsEnabled</c>).</summary>
    Function IsExchangeEnabled() As Boolean
    ''' <summary>20-E1: creates the backend for the `devices` page (live in the viewer, in-memory in fixtures/tests).</summary>
    Function CreateDevicesBackend() As IDevicesPageBackend
    ''' <summary>20-E2: creates the ports for the `external-control` window (live in the viewer, in-memory in fixtures/tests).</summary>
    Function CreateExternalControlPorts() As ExternalControlPorts

    ''' <summary>FMSWIN-0778: opens the standalone External control kit window (single instance, 720x600).</summary>
    Sub OpenExternalControlWindow(openedFromSwitchOn As Boolean)

    ''' <summary>FMSWIN-1318: opens External control focused on C2 for the specified linked device.</summary>
    Sub OpenExternalControlForDevice(deviceId As String)

    ''' <summary>FMSWIN-1457: opens External control at the top "My devices" section.</summary>
    Sub OpenMyDevices()

    ''' <summary>FMSWIN-0778: opens the Viewer Settings window on the Devices (exchange accounts) page.</summary>
    Sub OpenDevicesSettings()

End Interface

''' <summary>Backend for the `devices` Settings page (20-E1, structure/v-settings-a.md section 9).
''' Live implementation runs in src/Resources/ExchangeDevicesPageBackend.vb; tests/fixtures supply an in-memory one.</summary>
Friend Interface IDevicesPageBackend
    Function LoadRows() As IReadOnlyList(Of DeviceListRow)
    Function GroupOrder() As String()
    Function GroupCaption(groupKey As String) As String
    Function EntryOf(entryId As String) As ExchangeEntry
    Function AgentStateOf(entryId As String) As ExchangeAgentState
    Function AgentLastReasonOf(entryId As String) As String
    Function MovedAddressOf(entryId As String) As String
    Function NeedsPinEnrollment(entryId As String) As Boolean
    Function OffersSettings(entryId As String) As Boolean
    Function SoleEntryId() As String
    Function Subscribe(onChanged As Action) As IDisposable
    Function ToggleRowAsync(row As DeviceListRow, wanted As Boolean, session As Sza.UiKit.Model.IPageSession) As Task
    Function AddAccountAsync(session As Sza.UiKit.Model.IPageSession) As Task
    Function SignInAgainAsync(entryId As String, session As Sza.UiKit.Model.IPageSession) As Task
    Function AttachAllAsync(entryId As String, session As Sza.UiKit.Model.IPageSession) As Task
    Function DiagnoseAsync(entryId As String, session As Sza.UiKit.Model.IPageSession) As Task
    Function UpdateAddressAsync(entryId As String, session As Sza.UiKit.Model.IPageSession) As Task
    Sub HandOn(entryId As String, session As Sza.UiKit.Model.IPageSession)
    Function ChangePasswordAsync(entryId As String, session As Sza.UiKit.Model.IPageSession) As Task
    Function SaveStandardAsync(entryId As String, session As Sza.UiKit.Model.IPageSession) As Task
    Function ReadStandardAsync(entryId As String, session As Sza.UiKit.Model.IPageSession) As Task
    Function SignOutAsync(entryId As String, session As Sza.UiKit.Model.IPageSession) As Task
    ''' <summary>FMSWIN-1540: signs out of "My devices" on this PC, optionally across all programs on this PC.</summary>
    Function SignOutThisDeviceAsync(session As Sza.UiKit.Model.IPageSession) As Task
    Function SetAutoAttachAsync(entryId As String, enabled As Boolean, session As Sza.UiKit.Model.IPageSession) As Task
    Function GetMyDevicesSnapshot() As ViewerMyDevicesSnapshot
    Function GetAccessMode() As RemoteControlAccessMode
    Function SetAccessMode(mode As RemoteControlAccessMode) As Boolean
    Function OpenLinkScreenAsync(session As Sza.UiKit.Model.IPageSession) As Task
    Function OpenPeerFilesAsync(entryId As String, deviceId As String, session As Sza.UiKit.Model.IPageSession) As Task
    Sub OpenPeerControl(deviceId As String)
    Function RemoveCircleMemberAsync(entryId As String, deviceId As String, session As Sza.UiKit.Model.IPageSession, Optional deviceName As String = Nothing) As Task
    Function RemoveCircleMembersAsync(targets As IReadOnlyList(Of KeyValuePair(Of String, String)), session As Sza.UiKit.Model.IPageSession, Optional computerName As String = Nothing) As Task
    Function RemoveAccountDeviceAsync(entryId As String, deviceId As String, session As Sza.UiKit.Model.IPageSession, Optional deviceName As String = Nothing) As Task
    Function RemoveLongOfflineUnlinkedAsync(targets As IReadOnlyList(Of KeyValuePair(Of String, String)), session As Sza.UiKit.Model.IPageSession) As Task
    Function SwitchShareManagerToMyDevicesAsync(session As Sza.UiKit.Model.IPageSession) As Task
    Function SubscribeCircle(onChanged As Action) As IDisposable
End Interface
#End If
