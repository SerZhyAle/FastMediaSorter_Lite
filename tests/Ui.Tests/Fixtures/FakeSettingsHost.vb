Option Strict On

Imports System.Threading.Tasks
Imports fmsl

Namespace Fixtures

    ''' <summary>FMSWIN-0393 20-B1: the test double of <c>ISettingsViewerHost</c>; records each call, touches no form.</summary>
    Friend NotInheritable Class FakeSettingsHost
        Implements ISettingsViewerHost

        Friend ReadOnly Calls As New List(Of String)()
        Friend ExportPath As String
        Friend ImportPath As String
        Friend ResetPlacesResult As Boolean = True
        Friend ApplyResult As Boolean = True

        Public Sub SetUiLanguage(code As String) Implements ISettingsViewerHost.SetUiLanguage
            Calls.Add("SetUiLanguage:" & code)
            ' FMSWIN-0441: the real host switches the language, so the row reads back what it wrote (M17).
            Localization.CurrentCode = code
        End Sub

        Public Function ResetChromePanelPlaces() As Boolean Implements ISettingsViewerHost.ResetChromePanelPlaces
            Calls.Add("ResetChromePanelPlaces")
            Return ResetPlacesResult
        End Function

        Public Sub ShowWelcome() Implements ISettingsViewerHost.ShowWelcome
            Calls.Add("ShowWelcome")
        End Sub

        Public Sub RequestResetClose() Implements ISettingsViewerHost.RequestResetClose
            Calls.Add("RequestResetClose")
        End Sub

        Public Function PickSettingsExportPath(owner As IntPtr) As String Implements ISettingsViewerHost.PickSettingsExportPath
            Calls.Add("PickSettingsExportPath")
            Return ExportPath
        End Function

        Public Function PickSettingsImportPath(owner As IntPtr) As String Implements ISettingsViewerHost.PickSettingsImportPath
            Calls.Add("PickSettingsImportPath")
            Return ImportPath
        End Function

        Public Function ApplyPreferences() As Boolean Implements ISettingsViewerHost.ApplyPreferences
            Calls.Add("ApplyPreferences")
            Return ApplyResult
        End Function

        Friend ReplaceResult As Boolean = True
        Friend Replaced As ModernViewerPreferences

        Public Function ReplacePreferences(incoming As ModernViewerPreferences) As Boolean Implements ISettingsViewerHost.ReplacePreferences
            Calls.Add("ReplacePreferences")
            Replaced = incoming
            Return ReplaceResult
        End Function

        Public Sub SaveSettingsNow() Implements ISettingsViewerHost.SaveSettingsNow
            Calls.Add("SaveSettingsNow")
        End Sub

        Public Sub RepaintMedia() Implements ISettingsViewerHost.RepaintMedia
            Calls.Add("RepaintMedia")
        End Sub

        Public Sub PurgeAnimationVideoStore() Implements ISettingsViewerHost.PurgeAnimationVideoStore
            Calls.Add("PurgeAnimationVideoStore")
        End Sub

        Public Sub RefreshPerspective() Implements ISettingsViewerHost.RefreshPerspective
            Calls.Add("RefreshPerspective")
        End Sub

        ''' <summary>20-C3: the three file-information flags (show_picture_size, show_file_size, show_file_date).</summary>
        Friend ReadOnly InfoFlags As New Dictionary(Of String, Boolean)() From {
            {"show_picture_size", True}, {"show_file_size", True}, {"show_file_date", True}}

        Public Function InfoFlag(id As String) As Boolean Implements ISettingsViewerHost.InfoFlag
            Return InfoFlags(id)
        End Function

        Public Sub SetInfoFlag(id As String, value As Boolean) Implements ISettingsViewerHost.SetInfoFlag
            Calls.Add("SetInfoFlag:" & id & "=" & value.ToString())
            InfoFlags(id) = value
        End Sub

        ''' <summary>20-D1: the common sound state the pages `video` and `audio` read and write.</summary>
        Friend VolumePercent As Integer = 100
        Friend Muted As Boolean

        Public Sub ApplyMediaKindNavigation() Implements ISettingsViewerHost.ApplyMediaKindNavigation
            Calls.Add("ApplyMediaKindNavigation")
        End Sub

        Public Function VideoVolumePercent() As Integer Implements ISettingsViewerHost.VideoVolumePercent
            Return VolumePercent
        End Function

        Public Function VideoMuted() As Boolean Implements ISettingsViewerHost.VideoMuted
            Return Muted
        End Function

        Public Sub SetVideoAudio(percent As Integer, muted As Boolean) Implements ISettingsViewerHost.SetVideoAudio
            Calls.Add("SetVideoAudio:" & percent.ToString() & "," & muted.ToString())
            VolumePercent = percent
            Me.Muted = muted
        End Sub

        ''' <summary>20-D2: the .fd-sec «Открыть с помощью» entry; a set call succeeds unless <c>SecureWriteResult</c> is False.</summary>
        Friend SecureRegistered As Boolean
        Friend SecureWriteResult As Boolean = True

        Public Function SecureOpenWithRegistered() As Boolean Implements ISettingsViewerHost.SecureOpenWithRegistered
            Calls.Add("SecureOpenWithRegistered")
            Return SecureRegistered
        End Function

        Public Function SetSecureOpenWith(register As Boolean) As Boolean Implements ISettingsViewerHost.SetSecureOpenWith
            Calls.Add("SetSecureOpenWith:" & register.ToString())
            If SecureWriteResult Then SecureRegistered = register
            Return SecureWriteResult
        End Function

        Friend ExplorerMenuRegistered As Boolean
        Friend ExplorerMenuWriteResult As Boolean = True

        Public Function SyncExplorerContextMenu() As Boolean Implements ISettingsViewerHost.SyncExplorerContextMenu
            Calls.Add("SyncExplorerContextMenu")
            Return ExplorerMenuWriteResult
        End Function

        Public Function RemoveExplorerContextMenu() As Boolean Implements ISettingsViewerHost.RemoveExplorerContextMenu
            Calls.Add("RemoveExplorerContextMenu")
            If ExplorerMenuWriteResult Then ExplorerMenuRegistered = False
            Return ExplorerMenuWriteResult
        End Function

        ''' <summary>20-F1: the live OCR settings object the pages `ocr` and `translation` edit (never loaded from the registry).</summary>
        Friend ReadOnly OcrSettings As New OcrTranslateSettings()
        ''' <summary>20-F1: the language codes the fake reports as missing from disk; the pack download clears them.</summary>
        Friend MissingPacks As New List(Of String)()
        Friend DownloadPackResult As Boolean = True
        Friend InstallOllamaResult As CommandResult
        Friend PullModelResult As CommandResult

        Public Function EnsureOcrSettings() As OcrTranslateSettings Implements ISettingsViewerHost.EnsureOcrSettings
            Return OcrSettings
        End Function

        Public Sub OnOcrSettingsEdited(rebuildEngine As Boolean, maybeAutoRun As Boolean) Implements ISettingsViewerHost.OnOcrSettingsEdited
            Calls.Add("OnOcrSettingsEdited:" & rebuildEngine.ToString() & "," & maybeAutoRun.ToString())
        End Sub

        Public Sub ClearOcrResultCache() Implements ISettingsViewerHost.ClearOcrResultCache
            Calls.Add("ClearOcrResultCache")
        End Sub

        Public Sub SetOcrOverlayVisibility(visible As Boolean) Implements ISettingsViewerHost.SetOcrOverlayVisibility
            Calls.Add("SetOcrOverlayVisibility:" & visible.ToString())
            OcrSettings.OverlayVisible = visible
        End Sub

        Public Sub MarkSettingsDirty() Implements ISettingsViewerHost.MarkSettingsDirty
            Calls.Add("MarkSettingsDirty")
        End Sub

        Public Function MissingOcrPacks(tessLangs As String, preferBest As Boolean) As IReadOnlyList(Of String) Implements ISettingsViewerHost.MissingOcrPacks
            Calls.Add("MissingOcrPacks:" & tessLangs & "," & preferBest.ToString())
            Return MissingPacks.ToArray()
        End Function

        Public Function DownloadOcrPackAsync(owner As IntPtr, tessLangs As String, preferBest As Boolean) As Task(Of Boolean) Implements ISettingsViewerHost.DownloadOcrPackAsync
            Calls.Add("DownloadOcrPackAsync:" & tessLangs & "," & preferBest.ToString())
            If DownloadPackResult Then MissingPacks.Clear()
            Return Task.FromResult(DownloadPackResult)
        End Function

        ''' <summary>FMSWIN-0629 (OCR-OVERLAY 1.5 A.1): the fake's recognition-in-flight flag; False keeps the pack removal enabled.</summary>
        Friend RecognitionRunning As Boolean
        ''' <summary>FMSWIN-0629 (OCR-OVERLAY 1.5 A.1): the verdict RemoveOcrPack returns; Nothing shows no words.</summary>
        Friend RemovePackResult As CommandResult

        Public Function OcrRecognitionRunning() As Boolean Implements ISettingsViewerHost.OcrRecognitionRunning
            Return RecognitionRunning
        End Function

        Public Function RemoveOcrPack(code As String, preferBest As Boolean) As CommandResult Implements ISettingsViewerHost.RemoveOcrPack
            Calls.Add("RemoveOcrPack:" & code & "," & preferBest.ToString())
            Return RemovePackResult
        End Function

        Public Function InstallOllamaAsync(owner As IntPtr) As Task(Of CommandResult) Implements ISettingsViewerHost.InstallOllamaAsync
            Calls.Add("InstallOllamaAsync")
            Return Task.FromResult(InstallOllamaResult)
        End Function

        Public Function PullOllamaModelAsync(owner As IntPtr, endpoint As String, model As String) As Task(Of CommandResult) Implements ISettingsViewerHost.PullOllamaModelAsync
            Calls.Add("PullOllamaModelAsync:" & endpoint & "," & model)
            Return Task.FromResult(PullModelResult)
        End Function

        ''' <summary>20-F2: the ports the fake hands to the send-logs flow (a recognisable version, no window).</summary>
        Public Function LogPackagePortsFor(owner As IntPtr) As LogPackagePorts Implements ISettingsViewerHost.LogPackagePortsFor
            Calls.Add("LogPackagePortsFor")
            Return New LogPackagePorts With {.OwnerHandle = owner, .Version = "0.0.0.0-fake"}
        End Function

        Friend OcrDiskClearResult As CacheCleanupResult = CacheCleanupResult.Empty

        Public Function ClearOcrDiskCache() As CacheCleanupResult Implements ISettingsViewerHost.ClearOcrDiskCache
            SyncLock Calls
                Calls.Add("ClearOcrDiskCache")
            End SyncLock
            Return OcrDiskClearResult
        End Function

        Public Sub ClearOcrMemoryCache() Implements ISettingsViewerHost.ClearOcrMemoryCache
            SyncLock Calls
                Calls.Add("ClearOcrMemoryCache")
            End SyncLock
        End Sub

        ''' <summary>20-C2: recipients state, slot verdicts, resource catalog and picked folders.</summary>
        Friend ReadOnly SlotVerdicts As New Dictionary(Of String, SlotVerdict)(StringComparer.OrdinalIgnoreCase)
        Friend ReadOnly SlotLabels As New Dictionary(Of Integer, String)()
        Friend DeleteLabel As String = "DEL"
        Friend PickedSlotFolder As String
        Friend Resources As New List(Of ResourceDescriptor)()
        Friend ThrowOnResourceCatalog As Boolean
        Friend PickedVideoFramesFolder As String

        Public Sub ApplyRecipientsOverlay() Implements ISettingsViewerHost.ApplyRecipientsOverlay
            Calls.Add("ApplyRecipientsOverlay")
        End Sub

        Public Sub ResetRecipientsOverlayPosition() Implements ISettingsViewerHost.ResetRecipientsOverlayPosition
            Calls.Add("ResetRecipientsOverlayPosition")
        End Sub

        Public Sub DoKey(slot As Integer) Implements ISettingsViewerHost.DoKey
            Calls.Add("DoKey:" & slot.ToString())
        End Sub

        Public Sub DoKeyAsCopy(slot As Integer) Implements ISettingsViewerHost.DoKeyAsCopy
            Calls.Add("DoKeyAsCopy:" & slot.ToString())
        End Sub

        Public Function SlotKeyLabel(slot As Integer) As String Implements ISettingsViewerHost.SlotKeyLabel
            Dim label As String = Nothing
            If SlotLabels.TryGetValue(slot, label) Then Return label
            Return If(slot = RecipientSlotStore.LastSlot, "0", slot.ToString())
        End Function

        Public Function DeleteKeyLabel() As String Implements ISettingsViewerHost.DeleteKeyLabel
            Return DeleteLabel
        End Function

        Public Function CachedSlotVerdict(destination As String) As SlotVerdict Implements ISettingsViewerHost.CachedSlotVerdict
            If String.IsNullOrEmpty(destination) Then Return Nothing
            Dim verdict As SlotVerdict = Nothing
            SlotVerdicts.TryGetValue(destination, verdict)
            Return verdict
        End Function

        Public Sub RefreshSlotHealth(destination As String, onDone As Action) Implements ISettingsViewerHost.RefreshSlotHealth
            Calls.Add("RefreshSlotHealth:" & If(destination, ""))
            If onDone IsNot Nothing Then onDone.Invoke()
        End Sub

        Public Function SlotHealthNote(verdict As SlotVerdict) As String Implements ISettingsViewerHost.SlotHealthNote
            If verdict Is Nothing Then Return String.Empty
            Select Case verdict.State
                Case SlotState.WillBeCreated : Return Localization.T("будет создан")
                Case SlotState.Missing : Return Localization.T("не найден")
                Case SlotState.Denied : Return Localization.T("нет доступа")
                Case SlotState.Invalid : Return Localization.T("недопустимый путь")
                Case SlotState.Unreachable : Return Localization.T("нет связи")
                Case Else : Return String.Empty
            End Select
        End Function

        Public Function PickSlotFolder(owner As IntPtr, slot As Integer, start As String) As String Implements ISettingsViewerHost.PickSlotFolder
            Calls.Add("PickSlotFolder:" & slot.ToString())
            Return PickedSlotFolder
        End Function

        Public Function ResourceCatalog() As IReadOnlyList(Of ResourceDescriptor) Implements ISettingsViewerHost.ResourceCatalog
            If ThrowOnResourceCatalog Then Throw New InvalidOperationException("catalog read failed")
            Return Resources.ToArray()
        End Function

        Public Function PickVideoFramesFolder(owner As IntPtr, start As String) As String Implements ISettingsViewerHost.PickVideoFramesFolder
            Calls.Add("PickVideoFramesFolder:" & If(start, ""))
            Return PickedVideoFramesFolder
        End Function

        Public Sub ReloadCustomHotkeys() Implements ISettingsViewerHost.ReloadCustomHotkeys
            Calls.Add("ReloadCustomHotkeys")
        End Sub

        ''' <summary>21-E: extension groups, packaged mode and .fmsbcast Open With registration.</summary>
        Friend ExtensionGroups As List(Of KeyValuePair(Of String, String())) = DefaultExtensionGroups()
        Friend PackagedApp As Boolean
        Friend LiveOpenWithRegistered As Boolean
        Friend LiveOpenWithWriteResult As Boolean = True

        Friend Shared Function DefaultExtensionGroups() As List(Of KeyValuePair(Of String, String()))
            Return New List(Of KeyValuePair(Of String, String())) From {
                New KeyValuePair(Of String, String())("Изображения", New String() {".jpg", ".jpeg", ".png", ".webp", ".bmp", ".gif"}),
                New KeyValuePair(Of String, String())("Видео", New String() {".mp4", ".mkv", ".mov", ".avi", ".webm"}),
                New KeyValuePair(Of String, String())("Аудио", New String() {".mp3", ".wav", ".flac", ".ogg", ".m4a"}),
                New KeyValuePair(Of String, String())("Документы", New String() {".pdf", ".epub", ".txt", ".md"}),
                New KeyValuePair(Of String, String())("Архивы", New String() {".zip", ".cbz", ".rar"})}
        End Function

        Public Function SupportedExtensionGroups() As List(Of KeyValuePair(Of String, String())) Implements ISettingsViewerHost.SupportedExtensionGroups
            Return ExtensionGroups
        End Function

        Public Function IsPackagedApp() As Boolean Implements ISettingsViewerHost.IsPackagedApp
            Return PackagedApp
        End Function

        Public Sub AssociateAllImageFormats() Implements ISettingsViewerHost.AssociateAllImageFormats
            Calls.Add("AssociateAllImageFormats")
        End Sub

        Public Sub AssociateAllVideoFormats() Implements ISettingsViewerHost.AssociateAllVideoFormats
            Calls.Add("AssociateAllVideoFormats")
        End Sub

        Public Function IsLiveBroadcastOpenWithRegistered() As Boolean Implements ISettingsViewerHost.IsLiveBroadcastOpenWithRegistered
            Calls.Add("IsLiveBroadcastOpenWithRegistered")
            Return LiveOpenWithRegistered
        End Function

        Public Function SetLiveBroadcastOpenWith(register As Boolean) As Boolean Implements ISettingsViewerHost.SetLiveBroadcastOpenWith
            Calls.Add("SetLiveBroadcastOpenWith:" & register.ToString())
            If LiveOpenWithWriteResult Then LiveOpenWithRegistered = register
            Return LiveOpenWithWriteResult
        End Function

        ''' <summary>21-F: recent files (newest last) and folders (newest first).</summary>
        Friend RecentFiles As New List(Of String) From {"C:\Photos\2025\trip.jpg", "C:\Photos\2026\portrait.png"}
        Friend RecentFolders As New List(Of String) From {"C:\Photos\2026", "D:\Archive\Videos"}

        Public Function RecentFilesSnapshot() As List(Of String) Implements ISettingsViewerHost.RecentFilesSnapshot
            Return New List(Of String)(RecentFiles)
        End Function

        Public Function RecentFoldersSnapshot() As List(Of String) Implements ISettingsViewerHost.RecentFoldersSnapshot
            Return New List(Of String)(RecentFolders)
        End Function

        Public Sub ReplaceRecentHistory(files As List(Of String), folders As List(Of String)) Implements ISettingsViewerHost.ReplaceRecentHistory
            Calls.Add("ReplaceRecentHistory:" & If(files, New List(Of String)()).Count.ToString() & "," & If(folders, New List(Of String)()).Count.ToString())
            RecentFiles = New List(Of String)(If(files, New List(Of String)()))
            RecentFolders = New List(Of String)(If(folders, New List(Of String)()))
        End Sub

        Public Sub OpenHistoryEntry(entry As String) Implements ISettingsViewerHost.OpenHistoryEntry
            Calls.Add("OpenHistoryEntry:" & If(entry, ""))
        End Sub

        ''' <summary>21-C2 / 21-C3: EPUB host availability and doc-html-translate clear results.</summary>
        Friend EpubHostAvailable As Boolean = True
        Friend ClearDocumentResultsResult As (Removed As Integer, Kept As Integer) = (0, 0)

        Public Function EpubReaderHostAvailable() As Boolean Implements ISettingsViewerHost.EpubReaderHostAvailable
            Return EpubHostAvailable
        End Function

        Public Function ClearDocumentResultsAsync() As Task(Of (Removed As Integer, Kept As Integer)) Implements ISettingsViewerHost.ClearDocumentResultsAsync
            Calls.Add("ClearDocumentResultsAsync")
            Return Task.FromResult(ClearDocumentResultsResult)
        End Function

        ''' <summary>21-G1 / 20-E1 / 20-E2: resources, devices and external control fixtures (zero network/disk/registry).</summary>
        Friend ShareInstalled As Boolean = True
        Friend SharingInstalled As Boolean = True
        Friend SchedulingInstalled As Boolean = True
        Friend ExchangeServerInstalled As Boolean = True
        Friend ShareCount As Integer = 1
        Friend HasCamera As Boolean = False
        Friend ExchangeEnabled As Boolean = True
        Friend CustomResourceSource As ResourceListSource
        Friend CustomDevicesBackend As IDevicesPageBackend
        Friend CustomExternalControlPorts As ExternalControlPorts
        Friend PickImportFileResult As String
        Friend PhoneCodeResult As String

        Public Function ShareComponentInstalled() As Boolean Implements ISettingsViewerHost.ShareComponentInstalled
            Return ShareInstalled
        End Function

        Public Function SharingComponentInstalled() As Boolean Implements ISettingsViewerHost.SharingComponentInstalled
            Return SharingInstalled
        End Function

        Public Function SchedulingComponentInstalled() As Boolean Implements ISettingsViewerHost.SchedulingComponentInstalled
            Return SchedulingInstalled
        End Function

        Public Function LocalShareCount() As Integer Implements ISettingsViewerHost.LocalShareCount
            Return ShareCount
        End Function

        Public Function CameraPresent() As Boolean Implements ISettingsViewerHost.CameraPresent
            Return HasCamera
        End Function

        Public Sub OpenShareManagerWindow() Implements ISettingsViewerHost.OpenShareManagerWindow
            Calls.Add("OpenShareManagerWindow")
        End Sub

        Public Function ExchangeServerComponentInstalled() As Boolean Implements ISettingsViewerHost.ExchangeServerComponentInstalled
            Return ExchangeServerInstalled
        End Function

        Public Sub OpenScheduledOperationsWindow() Implements ISettingsViewerHost.OpenScheduledOperationsWindow
            Calls.Add("OpenScheduledOperationsWindow")
        End Sub

        Public Sub OpenExchangeServerWindow() Implements ISettingsViewerHost.OpenExchangeServerWindow
            Calls.Add("OpenExchangeServerWindow")
        End Sub

        Public Sub ConnectAndEnterResource(descriptor As ResourceDescriptor, Optional notifyFailure As Action(Of String) = Nothing,
                                           Optional onOpened As Action = Nothing) Implements ISettingsViewerHost.ConnectAndEnterResource
            Calls.Add("ConnectAndEnterResource:" & If(descriptor?.Id, ""))
        End Sub

        Public Sub ApplyResourceChanges(removedIds As IReadOnlyList(Of String)) Implements ISettingsViewerHost.ApplyResourceChanges
            Calls.Add("ApplyResourceChanges:" & If(removedIds Is Nothing, 0, removedIds.Count).ToString())
        End Sub

        Public Sub ActivateShareScanCamera() Implements ISettingsViewerHost.ActivateShareScanCamera
            Calls.Add("ActivateShareScanCamera")
        End Sub

        Public Function CreateResourceListSource() As ResourceListSource Implements ISettingsViewerHost.CreateResourceListSource
            If CustomResourceSource IsNot Nothing Then Return CustomResourceSource
            Dim stored As String = ResourceRegistry.Serialize(New List(Of ResourceDescriptor) From {
                New ResourceDescriptor With {
                    .Id = "res-sftp-1", .Kind = ResourceKind.Sftp, .DisplayName = "NAS Photos",
                    .Host = "nas.local", .Port = 22, .UserName = "alex", .RootPath = "/photos",
                    .SecretHandle = "sec-1", .LastUsedUtc = New DateTime(2026, 11, 20, 10, 30, 0, DateTimeKind.Utc)},
                New ResourceDescriptor With {
                    .Id = "res-smb-1", .Kind = ResourceKind.Smb, .DisplayName = "Family Share",
                    .RootPath = "\\server\family", .UserName = "guest", .ReadOnlyHint = True}})
            Dim store As String = stored
            Return New ResourceListSource(
                readValue:=Function(k) store,
                writeValue:=Sub(k, v) store = v,
                managedShares:=Function() If(ShareInstalled AndAlso SharingInstalled,
                    New ResourceDescriptor() {
                        New ResourceDescriptor With {
                            .Id = WorkerShares.ManagedIdPrefix & "local-1",
                            .Kind = ResourceKind.Local,
                            .DisplayName = "Shared Pictures",
                            .RootPath = "C:\Shared\Pictures"}},
                    Array.Empty(Of ResourceDescriptor)()),
                shareInstalledProbe:=Function() ShareInstalled)
        End Function

        Public Sub ShowResourceExport(owner As IntPtr, descriptor As ResourceDescriptor, secrets As IResourceSecretStore) Implements ISettingsViewerHost.ShowResourceExport
            Calls.Add("ShowResourceExport:" & If(descriptor?.Id, ""))
        End Sub

        Public Function PickResourceImportFile(owner As IntPtr) As String Implements ISettingsViewerHost.PickResourceImportFile
            Calls.Add("PickResourceImportFile")
            Return PickImportFileResult
        End Function

        Public Function ShowResourcePhoneCode(owner As IntPtr) As String Implements ISettingsViewerHost.ShowResourcePhoneCode
            Calls.Add("ShowResourcePhoneCode")
            Return PhoneCodeResult
        End Function

        Public Function RunConnectionDiagnosisAsync(owner As IntPtr, context As ConnectionDiagnosisContext) As Task Implements ISettingsViewerHost.RunConnectionDiagnosisAsync
            Calls.Add("RunConnectionDiagnosisAsync:" & If(context?.Host, ""))
            Return Task.CompletedTask
        End Function

        Public Function IsExchangeEnabled() As Boolean Implements ISettingsViewerHost.IsExchangeEnabled
            Return ExchangeEnabled
        End Function

        Public Function CreateDevicesBackend() As IDevicesPageBackend Implements ISettingsViewerHost.CreateDevicesBackend
            If CustomDevicesBackend IsNot Nothing Then Return CustomDevicesBackend
            Return New FixtureDevicesBackend(empty:=False)
        End Function

        Public Function CreateExternalControlPorts() As ExternalControlPorts Implements ISettingsViewerHost.CreateExternalControlPorts
            If CustomExternalControlPorts IsNot Nothing Then Return CustomExternalControlPorts
            Return New ExternalControlPorts With {
                .Switch = New ExchangeRegistryCommandSwitch(ExchangeCommandProgram.Viewer, New InMemoryExchangeSettingsPort("1")),
                .Entries = Function() Array.Empty(Of ExternalControlEntry)(),
                .Verbs = Function() New RemoteControlVerbInfo() {
                    New RemoteControlVerbInfo("status", RemoteControlRisk.Safe, RemoteControlConfirm.Grant, Array.Empty(Of String)()),
                    New RemoteControlVerbInfo("show", RemoteControlRisk.Safe, RemoteControlConfirm.Grant, Array.Empty(Of String)())},
                .VerbSummary = AddressOf RemoteConsentPrompt.VerbWords,
                .ReadLog = Function(n) New String() {
                    RemoteControlLogWriter.Describe(New RemoteControlLogEntry(
                        New DateTimeOffset(2026, 11, 28, 10, 15, 0, TimeSpan.Zero),
                        "Phone", "dev-1", True, "show", "safe", Array.Empty(Of String)(), 0, 0, "done", Nothing, 0))},
                .Pending = New ExternalControlPendingList()}
        End Function

        Public Sub OpenExternalControlWindow(openedFromSwitchOn As Boolean) Implements ISettingsViewerHost.OpenExternalControlWindow
            Calls.Add("OpenExternalControlWindow:" & openedFromSwitchOn.ToString())
        End Sub

        Public Sub OpenExternalControlForDevice(deviceId As String) Implements ISettingsViewerHost.OpenExternalControlForDevice
            Calls.Add("OpenExternalControlForDevice:" & If(deviceId, ""))
        End Sub

        Public Sub OpenMyDevices() Implements ISettingsViewerHost.OpenMyDevices
            Calls.Add("OpenMyDevices")
        End Sub

        Public Sub OpenDevicesSettings() Implements ISettingsViewerHost.OpenDevicesSettings
            Calls.Add("OpenDevicesSettings")
        End Sub

    End Class

    Friend NotInheritable Class InMemoryExchangeSettingsPort
        Implements IExchangeSettingsPort

        Private _value As String

        Friend Sub New(Optional initial As String = "")
            _value = If(initial, "")
        End Sub

        Public Function GetValue(name As String) As String Implements IExchangeSettingsPort.GetValue
            Return _value
        End Function

        Public Sub SetValue(name As String, value As String) Implements IExchangeSettingsPort.SetValue
            _value = If(value, "")
        End Sub

        Public Sub DeleteValue(name As String) Implements IExchangeSettingsPort.DeleteValue
            _value = ""
        End Sub
    End Class

    Friend NotInheritable Class FixtureDevicesBackend
        Implements IDevicesPageBackend

        Private ReadOnly _empty As Boolean
        Private _autoAttach As Boolean
        Friend CustomMyDevicesSnapshot As ViewerMyDevicesSnapshot
        Friend AccessModeValue As RemoteControlAccessMode = RemoteControlAccessMode.Strict
        Friend ReadOnly Actions As New List(Of String)()
        Private ReadOnly _entry As New ExchangeEntry(
            "entry-1", "exchange.example.org:443", "alex", "", ExchangeCertificateKind.CaSigned,
            "pc-1", "Desktop", "Home Exchange", False)

        Friend Sub New(empty As Boolean)
            _empty = empty
        End Sub

        Public Function LoadRows() As IReadOnlyList(Of DeviceListRow) Implements IDevicesPageBackend.LoadRows
            If _empty Then Return Array.Empty(Of DeviceListRow)()
            Dim folder As New ExchangeDeviceRow(
                "r-1", "Camera", "folder", True, True, True, ExchangeResourceState.Available)
            Dim dev As New ExchangeDeviceGroup("phone-1", "Phone", True, New ExchangeDeviceRow() {folder})
            Return New DeviceListRow() {
                New DeviceListRow(DeviceRowKind.Folder, _entry.Id, dev, folder, Nothing, False,
                                  _entry.Id & "|" & folder.ResourceId, folder.Name, dev.Name, String.Empty, False)}
        End Function

        Public Function GroupOrder() As String() Implements IDevicesPageBackend.GroupOrder
            Return If(_empty, Array.Empty(Of String)(), New String() {_entry.Id})
        End Function

        Public Function GroupCaption(groupKey As String) As String Implements IDevicesPageBackend.GroupCaption
            Return ExchangeEntryText.EntryHeader(_entry.DisplayName, _entry.Login, ExchangeEntryText.StateText(ExchangeAgentState.Online))
        End Function

        Public Function EntryOf(entryId As String) As ExchangeEntry Implements IDevicesPageBackend.EntryOf
            If _empty OrElse Not String.Equals(entryId, _entry.Id, StringComparison.Ordinal) Then Return Nothing
            Return _entry.WithAutoAttach(_autoAttach)
        End Function

        Public Function AgentStateOf(entryId As String) As ExchangeAgentState Implements IDevicesPageBackend.AgentStateOf
            Return If(_empty, ExchangeAgentState.NotConfigured, ExchangeAgentState.Online)
        End Function

        Public Function AgentLastReasonOf(entryId As String) As String Implements IDevicesPageBackend.AgentLastReasonOf
            Return String.Empty
        End Function

        Public Function MovedAddressOf(entryId As String) As String Implements IDevicesPageBackend.MovedAddressOf
            Return String.Empty
        End Function

        Public Function NeedsPinEnrollment(entryId As String) As Boolean Implements IDevicesPageBackend.NeedsPinEnrollment
            Return False
        End Function

        Public Function OffersSettings(entryId As String) As Boolean Implements IDevicesPageBackend.OffersSettings
            Return Not _empty
        End Function

        Public Function SoleEntryId() As String Implements IDevicesPageBackend.SoleEntryId
            Return If(_empty, Nothing, _entry.Id)
        End Function

        Public Function Subscribe(onChanged As Action) As IDisposable Implements IDevicesPageBackend.Subscribe
            Return Nothing
        End Function

        Public Function ToggleRowAsync(row As DeviceListRow, wanted As Boolean, session As Sza.UiKit.Model.IPageSession) As Task Implements IDevicesPageBackend.ToggleRowAsync
            Return Task.CompletedTask
        End Function

        Public Function AddAccountAsync(session As Sza.UiKit.Model.IPageSession) As Task Implements IDevicesPageBackend.AddAccountAsync
            Return Task.CompletedTask
        End Function

        Public Function SignInAgainAsync(entryId As String, session As Sza.UiKit.Model.IPageSession) As Task Implements IDevicesPageBackend.SignInAgainAsync
            Return Task.CompletedTask
        End Function

        Public Function AttachAllAsync(entryId As String, session As Sza.UiKit.Model.IPageSession) As Task Implements IDevicesPageBackend.AttachAllAsync
            Return Task.CompletedTask
        End Function

        Public Function DiagnoseAsync(entryId As String, session As Sza.UiKit.Model.IPageSession) As Task Implements IDevicesPageBackend.DiagnoseAsync
            Return Task.CompletedTask
        End Function

        Public Function UpdateAddressAsync(entryId As String, session As Sza.UiKit.Model.IPageSession) As Task Implements IDevicesPageBackend.UpdateAddressAsync
            Return Task.CompletedTask
        End Function

        Public Sub HandOn(entryId As String, session As Sza.UiKit.Model.IPageSession) Implements IDevicesPageBackend.HandOn
        End Sub

        Public Function ChangePasswordAsync(entryId As String, session As Sza.UiKit.Model.IPageSession) As Task Implements IDevicesPageBackend.ChangePasswordAsync
            Return Task.CompletedTask
        End Function

        Public Function SaveStandardAsync(entryId As String, session As Sza.UiKit.Model.IPageSession) As Task Implements IDevicesPageBackend.SaveStandardAsync
            Return Task.CompletedTask
        End Function

        Public Function ReadStandardAsync(entryId As String, session As Sza.UiKit.Model.IPageSession) As Task Implements IDevicesPageBackend.ReadStandardAsync
            Return Task.CompletedTask
        End Function

        Public Function SignOutAsync(entryId As String, session As Sza.UiKit.Model.IPageSession) As Task Implements IDevicesPageBackend.SignOutAsync
            Return Task.CompletedTask
        End Function

        Public Function SignOutThisDeviceAsync(session As Sza.UiKit.Model.IPageSession) As Task Implements IDevicesPageBackend.SignOutThisDeviceAsync
            Actions.Add("SignOutThisDevice")
            Return Task.CompletedTask
        End Function

        Public Function SetAutoAttachAsync(entryId As String, enabled As Boolean, session As Sza.UiKit.Model.IPageSession) As Task Implements IDevicesPageBackend.SetAutoAttachAsync
            _autoAttach = enabled
            Return If(session Is Nothing, Task.CompletedTask, session.RefreshAsync())
        End Function

        Public Function GetMyDevicesSnapshot() As ViewerMyDevicesSnapshot Implements IDevicesPageBackend.GetMyDevicesSnapshot
            If CustomMyDevicesSnapshot IsNot Nothing Then Return CustomMyDevicesSnapshot
            Return New ViewerMyDevicesSnapshot(
                If(_empty, 0, 1), False, AccessModeValue, False, False,
                Array.Empty(Of ViewerMyDeviceItem)(), Array.Empty(Of ViewerMyDeviceItem)(),
                If(_empty, String.Empty, _entry.Id))
        End Function

        Public Function GetAccessMode() As RemoteControlAccessMode Implements IDevicesPageBackend.GetAccessMode
            Return AccessModeValue
        End Function

        Public Function SetAccessMode(mode As RemoteControlAccessMode) As Boolean Implements IDevicesPageBackend.SetAccessMode
            AccessModeValue = mode
            Actions.Add("SetAccessMode:" & RemoteControlAccessModes.Token(mode))
            Return True
        End Function

        Public Function OpenLinkScreenAsync(session As Sza.UiKit.Model.IPageSession) As Task Implements IDevicesPageBackend.OpenLinkScreenAsync
            Actions.Add("OpenLinkScreen")
            Return Task.CompletedTask
        End Function

        Public Function OpenPeerFilesAsync(entryId As String, deviceId As String, session As Sza.UiKit.Model.IPageSession) As Task Implements IDevicesPageBackend.OpenPeerFilesAsync
            Actions.Add("OpenPeerFiles:" & entryId & ":" & deviceId)
            Return Task.CompletedTask
        End Function

        Public Sub OpenPeerControl(deviceId As String) Implements IDevicesPageBackend.OpenPeerControl
            Actions.Add("OpenPeerControl:" & deviceId)
        End Sub

        Public Function RemoveCircleMemberAsync(entryId As String, deviceId As String, session As Sza.UiKit.Model.IPageSession, Optional deviceName As String = Nothing) As Task Implements IDevicesPageBackend.RemoveCircleMemberAsync
            Actions.Add("RemoveCircleMember:" & entryId & ":" & deviceId)
            If session IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(deviceName) Then
                session.Notify(ExternalControlDialogs.RemovedMyDeviceNotice(deviceName), Sza.UiKit.Model.Tone.Ok)
            End If
            Return Task.CompletedTask
        End Function

        Public Function RemoveCircleMembersAsync(targets As IReadOnlyList(Of KeyValuePair(Of String, String)), session As Sza.UiKit.Model.IPageSession, Optional computerName As String = Nothing) As Task Implements IDevicesPageBackend.RemoveCircleMembersAsync
            Dim list As IReadOnlyList(Of KeyValuePair(Of String, String)) = If(targets, Array.Empty(Of KeyValuePair(Of String, String))())
            Actions.Add("RemoveCircleMembers:" & String.Join(",", list.Select(Function(t) t.Key & ":" & t.Value)))
            If session IsNot Nothing AndAlso list.Count > 0 AndAlso Not String.IsNullOrWhiteSpace(computerName) Then
                session.Notify(ExternalControlDialogs.RemovedMyDeviceNotice(computerName), Sza.UiKit.Model.Tone.Ok)
            End If
            Return Task.CompletedTask
        End Function

        Public Function RemoveAccountDeviceAsync(entryId As String, deviceId As String, session As Sza.UiKit.Model.IPageSession, Optional deviceName As String = Nothing) As Task Implements IDevicesPageBackend.RemoveAccountDeviceAsync
            Actions.Add("RemoveAccountDevice:" & entryId & ":" & deviceId)
            If session IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(deviceName) Then
                session.Notify(ExternalControlDialogs.RemovedMyDeviceNotice(deviceName), Sza.UiKit.Model.Tone.Ok)
            End If
            Return Task.CompletedTask
        End Function

        Public Function RemoveLongOfflineUnlinkedAsync(targets As IReadOnlyList(Of KeyValuePair(Of String, String)), session As Sza.UiKit.Model.IPageSession) As Task Implements IDevicesPageBackend.RemoveLongOfflineUnlinkedAsync
            Dim list As IReadOnlyList(Of KeyValuePair(Of String, String)) = If(targets, Array.Empty(Of KeyValuePair(Of String, String))())
            Actions.Add("RemoveLongOfflineUnlinked:" & String.Join(",", list.Select(Function(t) t.Key & ":" & t.Value)))
            If session IsNot Nothing AndAlso list.Count > 0 Then
                session.Notify(ExternalControlDialogs.CleanedOldUnlinkedNotice(list.Count), Sza.UiKit.Model.Tone.Ok)
            End If
            Return Task.CompletedTask
        End Function

        Public Function SwitchShareManagerToMyDevicesAsync(session As Sza.UiKit.Model.IPageSession) As Task Implements IDevicesPageBackend.SwitchShareManagerToMyDevicesAsync
            Actions.Add("SwitchShareManagerToMyDevices")
            Return Task.CompletedTask
        End Function

        Public Function SubscribeCircle(onChanged As Action) As IDisposable Implements IDevicesPageBackend.SubscribeCircle
            Return Nothing
        End Function
    End Class

    ''' <summary>
    ''' The viewer-side fixture of the kit pages (specification 05 owns the full one; 20-B1 adds the member it
    ''' needs): a page context that carries the fake host instead of the viewer window.
    ''' </summary>
    Partial Friend NotInheritable Class ViewerFixture

        Friend ReadOnly SettingsHost As New FakeSettingsHost()
        ''' <summary>20-C1: the live preferences the rows of a page read and write (a fresh default object).</summary>
        Friend ReadOnly Preferences As New ModernViewerPreferences()
        ''' <summary>20-C1: how many times a row's write called <c>ctx.Applied</c>.</summary>
        Friend AppliedCount As Integer

        Friend Function Context() As ViewerPageContext
            Return New ViewerPageContext With {
                .Host = SettingsHost,
                .Preferences = Function() Preferences,
                .Applied = Sub() AppliedCount += 1}
        End Function

    End Class

End Namespace
