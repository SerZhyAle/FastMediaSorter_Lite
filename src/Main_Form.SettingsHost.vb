#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model

' The viewer's side of the Settings window (FMSWIN-0441, source scan S3): the adapter behind ISettingsViewerHost
' (src/Ui/Viewer/SettingsViewerHost.vb), the preferences source of ViewerPageContext.Current and OpenSettings. They live
' beside Main_Form, not in the declaration folder src/Ui, so the declarations name no form type.

''' <summary>The opener of the window `settings` (structure 1.4, KIT 8.2). A Module, so that Main_Form and the command
''' line (specification 30) call OpenSettings unqualified; the window's state stays in SettingsWindowOpener.</summary>
Friend Module SettingsWindowViewerOpener

    ''' <summary>nodeId Nothing = the remembered page, else WindowSpec.FirstPage. rowId may be a row or a group id;
    ''' retired page and moved-row ids resolve through SettingsWindow.Aliases and SettingsRoute.ResolveKitTarget.
    ''' A second call activates the open window.</summary>
    Friend Sub OpenSettings(nodeId As String, Optional rowId As String = Nothing)
        Dim viewer As Main_Form = Main_Form                  ' the VB default instance, as ViewerPageContext.Current
        If viewer.InvokeRequired Then
            viewer.BeginInvoke(New MethodInvoker(Sub() OpenSettings(nodeId, rowId)))
            Return
        End If
        Dim spec As WindowSpec = ViewerUiCatalog.Settings(SettingsWindowOpener.SettingsContext())
        Dim targetPage As String = nodeId
        Dim targetRow As String = rowId
        If Not String.IsNullOrEmpty(nodeId) Then
            Dim resolved As KitSettingsTarget = SettingsRoute.ResolveKitTarget(spec, KitHost.Current.Parts, nodeId, rowId)
            If resolved IsNot Nothing Then
                targetPage = resolved.PageId
                targetRow = resolved.RowId
            End If
        End If
        If Main_Form.SyncKitTopMost Is Nothing Then
            Main_Form.SyncKitTopMost = AddressOf KitWindows.SyncTopMost
        End If
        Dim wasOpen As Boolean = SettingsWindowOpener.IsOpen
        Dim opened As Sza.UiKit.Shell.KitWindow = KitWindows.Open(viewer, spec, targetPage, targetRow)
        If opened Is Nothing Then Return
        ' "Поверх всех окон" is off while Settings is open: what Settings starts would open behind the pinned viewer.
        viewer.HoldAlwaysOnTop()
        If Not wasOpen Then AddHandler opened.Closed, Sub() viewer.ReleaseAlwaysOnTop()
    End Sub

    ''' <summary>FMSWIN-1488: opens the standalone My devices window (one instance, 720x600 default, 560x480 minimum).</summary>
    Friend Sub OpenMyDevicesWindow()
        Dim viewer As Main_Form = Main_Form
        If viewer.InvokeRequired Then
            viewer.BeginInvoke(New MethodInvoker(Sub() OpenMyDevicesWindow()))
            Return
        End If
        Dim spec As WindowSpec = ViewerUiCatalog.MyDevices(SettingsWindowOpener.SettingsContext())
        If Main_Form.SyncKitTopMost Is Nothing Then
            Main_Form.SyncKitTopMost = AddressOf KitWindows.SyncTopMost
        End If
        Dim wasOpen As Boolean = KitWindows.Find(MyDevicesPage.WindowId) IsNot Nothing
        Dim opened As Sza.UiKit.Shell.KitWindow = KitWindows.Open(viewer, spec, MyDevicesPage.WindowId, Nothing)
        If opened Is Nothing Then Return
        viewer.HoldAlwaysOnTop()
        If Not wasOpen Then AddHandler opened.Closed, Sub() viewer.ReleaseAlwaysOnTop()
    End Sub

    ''' <summary>FMSWIN-0778 (REMOTE-CONTROL 0.21, WINDOW.md section 3): opens the standalone External control window
    ''' (one instance, 720x600 default, 560x480 minimum). Turning the switch on from Settings opens it on view-this at T3.</summary>
    Friend Sub OpenExternalControl(Optional openedFromSwitchOn As Boolean = False, Optional targetRow As String = Nothing)
        Dim viewer As Main_Form = Main_Form
        If viewer.InvokeRequired Then
            viewer.BeginInvoke(New MethodInvoker(Sub() OpenExternalControl(openedFromSwitchOn, targetRow)))
            Return
        End If
        If openedFromSwitchOn Then ExternalControlViewerHost.MarkOpenedFromSwitchOn()
        Dim spec As WindowSpec = ViewerUiCatalog.ExternalControl(SettingsWindowOpener.SettingsContext())
        If Main_Form.SyncKitTopMost Is Nothing Then
            Main_Form.SyncKitTopMost = AddressOf KitWindows.SyncTopMost
        End If
        Dim wasOpen As Boolean = KitWindows.Find(ExternalControlPage.WindowId) IsNot Nothing
        Dim resolvedTarget As String = If(String.IsNullOrEmpty(targetRow),
                                          If(openedFromSwitchOn, ExternalControlKeys.T3, Nothing),
                                          targetRow)
        Dim opened As Sza.UiKit.Shell.KitWindow = KitWindows.Open(viewer, spec, ExternalControlPage.WindowId, resolvedTarget)
        If opened Is Nothing Then Return
        viewer.HoldAlwaysOnTop()
        If Not wasOpen Then AddHandler opened.Closed, Sub() viewer.ReleaseAlwaysOnTop()
    End Sub

End Module

''' <summary>The viewer's own host: every member is one call on the viewer's default instance.</summary>
Friend NotInheritable Class MainFormSettingsHost
    Implements ISettingsViewerHost

    ''' <summary>The preferences source of ViewerPageContext.Current.</summary>
    Friend Shared Function CurrentPreferences() As ModernViewerPreferences
        Return Main_Form.GetModernPreferences()
    End Function

    Private NotInheritable Class OwnerHandle
        Implements IWin32Window

        Private ReadOnly _handle As IntPtr

        Friend Sub New(handle As IntPtr)
            _handle = handle
        End Sub

        Public ReadOnly Property Handle As IntPtr Implements IWin32Window.Handle
            Get
                Return _handle
            End Get
        End Property
    End Class

    Private Shared Function OwnerOf(handle As IntPtr) As IWin32Window
        Return If(handle = IntPtr.Zero, Nothing, New OwnerHandle(handle))
    End Function

    Public Sub SetUiLanguage(code As String) Implements ISettingsViewerHost.SetUiLanguage
        Main_Form.SetUiLanguage(code)
    End Sub

    Public Function ResetChromePanelPlaces() As Boolean Implements ISettingsViewerHost.ResetChromePanelPlaces
        Return Main_Form.ResetChromePanelPlaces()
    End Function

    Public Sub ShowWelcome() Implements ISettingsViewerHost.ShowWelcome
        Main_Form.ShowWelcome()
    End Sub

    Public Sub RequestResetClose() Implements ISettingsViewerHost.RequestResetClose
        Main_Form.RequestResetClose()
        Main_Form.HandleResetCloseIfRequested()
    End Sub

    Public Function PickSettingsExportPath(owner As IntPtr) As String Implements ISettingsViewerHost.PickSettingsExportPath
        Using dialog As New SaveFileDialog With {
            .Filter = Localization.TF("{0} - настройки|*.fms-settings.json", ProductNames.Compact),
            .DefaultExt = "fms-settings.json",
            .AddExtension = True}
            Return If(dialog.ShowDialog(OwnerOf(owner)) = DialogResult.OK, dialog.FileName, Nothing)
        End Using
    End Function

    Public Function PickSettingsImportPath(owner As IntPtr) As String Implements ISettingsViewerHost.PickSettingsImportPath
        Using dialog As New OpenFileDialog With {
            .Filter = Localization.TF("{0} - настройки (*.fms-settings.json;*.json)|*.fms-settings.json;*.json", ProductNames.Compact)}
            Return If(dialog.ShowDialog(OwnerOf(owner)) = DialogResult.OK, dialog.FileName, Nothing)
        End Using
    End Function

    Public Function ApplyPreferences() As Boolean Implements ISettingsViewerHost.ApplyPreferences
        Return Main_Form.ApplyModernPreferencesFromSettings()
    End Function

    Public Function ReplacePreferences(incoming As ModernViewerPreferences) As Boolean Implements ISettingsViewerHost.ReplacePreferences
        Dim persisted As Boolean = Main_Form.ReplaceModernPreferences(incoming)
        Main_Form.ReloadCustomHotkeys()
        Return persisted
    End Function

    Public Sub SaveSettingsNow() Implements ISettingsViewerHost.SaveSettingsNow
        Main_Form.SaveSettingsNow()
    End Sub

    Public Sub RepaintMedia() Implements ISettingsViewerHost.RepaintMedia
        Main_Form.RepaintMedia()
    End Sub

    Public Sub PurgeAnimationVideoStore() Implements ISettingsViewerHost.PurgeAnimationVideoStore
        Main_Form.PurgeAnimationVideoStore()
    End Sub

    Public Sub RefreshPerspective() Implements ISettingsViewerHost.RefreshPerspective
        Main_Form.RefreshPerspective()
    End Sub

    Public Function InfoFlag(id As String) As Boolean Implements ISettingsViewerHost.InfoFlag
        Select Case id
            Case "show_picture_size" : Return Main_Form.Is_to_show_picture_sizes
            Case "show_file_size" : Return Main_Form.Is_to_show_file_sizes
            Case "show_file_date" : Return Main_Form.Is_to_show_file_datetime
            Case Else : Throw New ArgumentException("Unknown info flag: " & id, NameOf(id))
        End Select
    End Function

    Public Sub SetInfoFlag(id As String, value As Boolean) Implements ISettingsViewerHost.SetInfoFlag
        Select Case id
            Case "show_picture_size" : Main_Form.Is_to_show_picture_sizes = value
            Case "show_file_size" : Main_Form.Is_to_show_file_sizes = value
            Case "show_file_date" : Main_Form.Is_to_show_file_datetime = value
            Case Else : Throw New ArgumentException("Unknown info flag: " & id, NameOf(id))
        End Select
    End Sub

    Public Sub ApplyMediaKindNavigation() Implements ISettingsViewerHost.ApplyMediaKindNavigation
        Main_Form.ApplyMediaKindNavigationPreferenceChange()
    End Sub

    Public Function VideoVolumePercent() As Integer Implements ISettingsViewerHost.VideoVolumePercent
        Return Main_Form.CurrentVideoVolumePercent
    End Function

    Public Function VideoMuted() As Boolean Implements ISettingsViewerHost.VideoMuted
        Return Main_Form.CurrentVideoMuted
    End Function

    Public Sub SetVideoAudio(percent As Integer, muted As Boolean) Implements ISettingsViewerHost.SetVideoAudio
        Main_Form.SetVideoAudioState(percent / 100.0, muted)
    End Sub

    Public Function SecureOpenWithRegistered() As Boolean Implements ISettingsViewerHost.SecureOpenWithRegistered
        Return Main_Form.IsSecureContainerOpenWithRegistered()
    End Function

    Public Function SetSecureOpenWith(register As Boolean) As Boolean Implements ISettingsViewerHost.SetSecureOpenWith
        Return If(register, Main_Form.RegisterSecureContainerOpenWith(), Main_Form.UnregisterSecureContainerOpenWith())
    End Function

    ''' <summary>A brand, the same word in every language - a constant, not a literal (as Table_Form.Ocr.vb :698).</summary>
    Private Const OllamaProductName As String = "Ollama"

    Public Function EnsureOcrSettings() As OcrTranslateSettings Implements ISettingsViewerHost.EnsureOcrSettings
        Return Main_Form.EnsureOcrSettings()
    End Function

    Public Sub OnOcrSettingsEdited(rebuildEngine As Boolean, maybeAutoRun As Boolean) Implements ISettingsViewerHost.OnOcrSettingsEdited
        Main_Form.OnOcrSettingsEditedFromSettingsWindow(rebuildEngine, maybeAutoRun)
    End Sub

    Public Sub ClearOcrResultCache() Implements ISettingsViewerHost.ClearOcrResultCache
        Main_Form.ClearOcrResultCache()
    End Sub

    Public Sub SetOcrOverlayVisibility(visible As Boolean) Implements ISettingsViewerHost.SetOcrOverlayVisibility
        Main_Form.SetOcrOverlayVisibility(visible)
    End Sub

    Public Sub MarkSettingsDirty() Implements ISettingsViewerHost.MarkSettingsDirty
        Main_Form.MarkSettingsDirty()
    End Sub

    Public Function MissingOcrPacks(tessLangs As String, preferBest As Boolean) As IReadOnlyList(Of String) Implements ISettingsViewerHost.MissingOcrPacks
        Return TesseractOcrEngine.MissingLanguageCodes(TesseractOcrEngine.DownloadLanguageCodes(tessLangs), preferBest)
    End Function

    ''' <summary>FMSWIN-0629 (OCR-OVERLAY 1.5 A.1): the honest in-use signal of a recognition - the
    ''' removal control refuses while one runs, so a pack is never removed mid-run.</summary>
    Public Function OcrRecognitionRunning() As Boolean Implements ISettingsViewerHost.OcrRecognitionRunning
        Return Main_Form.OcrRecognitionRunning
    End Function

    ''' <summary>FMSWIN-0629 (OCR-OVERLAY 1.5 A.1): removes the one pack file of <paramref name="code"/> in the
    ''' tier's per-user directory. Nothing else is written: the language preference, the captured files, the
    ''' recognized text, the translations and the OCR cache are untouched; the readiness state is recomputed by
    ''' the page that re-measures after this returns.</summary>
    Public Function RemoveOcrPack(code As String, preferBest As Boolean) As CommandResult Implements ISettingsViewerHost.RemoveOcrPack
        If Main_Form.OcrRecognitionRunning Then
            Return CommandResult.Danger(Localization.T("Идёт распознавание - пакет не удалён. Повторите после завершения."))
        End If
        Dim name As String = OcrLanguageCatalog.NameFor(If(code, String.Empty))
        If String.IsNullOrWhiteSpace(code) OrElse code.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0 Then
            Return CommandResult.Danger(Localization.TF("Не удалось удалить пакет {0}.", name))
        End If
        Dim dest As String = System.IO.Path.Combine(If(preferBest, OcrPaths.UserBestTessDataDir(), OcrPaths.UserTessDataDir()),
                                                    code & ".traineddata")
        Try
            System.IO.File.Delete(dest)
        Catch ex As Exception
            AppFileLogger.LogException("Settings: OCR language pack removal", ex)
            Return CommandResult.Danger(Localization.TF("Не удалось удалить пакет {0}.", name))
        End Try
        Return CommandResult.Ok(Localization.TF("Пакет {0} удалён.", name))
    End Function

    Public Async Function DownloadOcrPackAsync(owner As IntPtr, tessLangs As String, preferBest As Boolean) As Task(Of Boolean) Implements ISettingsViewerHost.DownloadOcrPackAsync
        Dim window As New OwnerWindow(owner)
        If Not Await OptionalRuntimeManager.EnsureOcrRuntimeInteractiveAsync(window) Then Return False

        ' The button is the request; the dialog is progress and Cancel. A pack already on disk is not downloaded again.
        Dim missing As List(Of String) = TesseractOcrEngine.MissingLanguageCodes(TesseractOcrEngine.DownloadLanguageCodes(tessLangs), preferBest)
        If missing.Count = 0 Then Return True
        Return Await OptionalRuntimeManager.DownloadWithDialogAsync(
            window, Localization.T("Языковые пакеты OCR"),
            Function(p, t) TesseractOcrEngine.DownloadLanguagesAsync(missing, preferBest, p, t))
    End Function

    Public Async Function InstallOllamaAsync(owner As IntPtr) As Task(Of CommandResult) Implements ISettingsViewerHost.InstallOllamaAsync
        Dim precheck As CommandResult = OllamaSetup.InstallPrecheck()
        If precheck IsNot Nothing Then Return precheck

        Dim window As New OwnerWindow(owner)
        Dim confirm As String = Localization.T("Скачать и установить Ollama? Это несколько сотен МБ, загрузка может занять время.")
        If ViewerBox.Show(window, confirm, Localization.T("Настройки"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) <> DialogResult.Yes Then Return Nothing

        ' Behind the download dialog: progress, a Cancel that removes the partial installer.
        Dim run As DownloadRun(Of String) = Await Download_Progress_Form.RunAsync(Of String)(
            window, OllamaProductName, Localization.TF("Загрузка: {0}", OllamaProductName),
            Function(p, t) OllamaManager.DownloadInstallerAsync(New Progress(Of String)(Sub(s) p.Report(New DownloadReport With {.Detail = s})), t))
        If run.Cancelled Then
            DownloadMessages.ShowCancelled(window, OllamaProductName)
            Return Nothing
        End If
        If run.Failure IsNot Nothing Then AppFileLogger.LogException("OCR settings: Ollama installer download", run.Failure)
        Return OllamaSetup.InstallerVerdict(If(run.Value, String.Empty))
    End Function

    Public Async Function PullOllamaModelAsync(owner As IntPtr, endpoint As String, model As String) As Task(Of CommandResult) Implements ISettingsViewerHost.PullOllamaModelAsync
        Dim modelName As String = If(model, String.Empty).Trim()
        Dim address As String = If(endpoint, String.Empty).Trim()
        Dim window As New OwnerWindow(owner)

        ' A model is gigabytes: asked first, then pulled behind the download dialog with its own Cancel. Ollama reports the
        ' size only once the pull has started, so the question states the range honestly.
        If ViewerBox.Show(window, Localization.TF("Скачать модель «{0}» через Ollama? Модели занимают от сотен МБ до десятков ГБ; загрузку можно отменить.", modelName),
                          Localization.T("Настройки"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) <> DialogResult.Yes Then Return Nothing
        Dim run As DownloadRun(Of Boolean) = Await Download_Progress_Form.RunAsync(Of Boolean)(
            window, OllamaProductName, Localization.TF("Загрузка: {0}", modelName),
            Function(p, t) New OllamaTranslator(address, modelName).PullModelAsync(
                modelName, New Progress(Of String)(Sub(s) p.Report(New DownloadReport With {.Detail = s})), t))
        If run.Cancelled Then
            DownloadMessages.ShowCancelled(window, modelName)
            Return Nothing
        End If
        If run.Failure IsNot Nothing Then AppFileLogger.LogException("OCR settings: Ollama model pull", run.Failure)
        Return OllamaSetup.PullAnswer(run.Succeeded AndAlso run.Value, modelName)
    End Function

    Public Function LogPackagePortsFor(owner As IntPtr) As LogPackagePorts Implements ISettingsViewerHost.LogPackagePortsFor
        Return New LogPackagePorts With {
            .OwnerHandle = owner,
            .Version = Application.ProductVersion,
            .ViewerIsTopMost = AddressOf MainWindowIsTopMost,
            .SuspendTopMost = Function() Main_Form.SuspendAlwaysOnTop(),
            .ResumeTopMost = Sub(wasPinned As Boolean)
                                 If Main_Form IsNot Nothing AndAlso Not Main_Form.IsDisposed Then Main_Form.ResumeAlwaysOnTop(wasPinned)
                             End Sub,
            .CopyFile = Sub(path As String)
                            Try
                                Clipboard.SetFileDropList(New System.Collections.Specialized.StringCollection() From {path})
                            Catch ex As Exception
                                AppFileLogger.LogException("Settings send-logs clipboard", ex)
                            End Try
                        End Sub}
    End Function

    ''' <summary>Reads the pinned-viewer state defensively: the viewer may be closing while the archive build completes.</summary>
    Private Shared Function MainWindowIsTopMost() As Boolean
        Try
            Return Main_Form IsNot Nothing AndAlso Not Main_Form.IsDisposed AndAlso Main_Form.TopMost
        Catch ex As Exception
            AppFileLogger.LogException("Settings send-logs topmost", ex)
            Return False
        End Try
    End Function

    ''' <summary>The viewer window, taken on the thread that built this host (the UI thread). The two clears below run inside
    ''' Task.Run, where the VB default instance <c>Main_Form</c> would be a new, different form of that thread. So do the members a list loader calls (SlotKeyLabel, DeleteKeyLabel, CachedSlotVerdict, RecentFilesSnapshot, RecentFoldersSnapshot): they go through this field, never through the default instance.</summary>
    Private ReadOnly _viewer As Main_Form = Main_Form

    ''' <summary>Runs off the UI thread (the clear of the page `storage` runs in Task.Run); the disk delete needs no window.</summary>
    Public Function ClearOcrDiskCache() As CacheCleanupResult Implements ISettingsViewerHost.ClearOcrDiskCache
        If _viewer Is Nothing Then Return CacheCleanupResult.Empty
        Return _viewer.ClearOcrResultCacheOnDisk()
    End Function

    ''' <summary>The in-memory results belong to the viewer window: marshalled to its thread (structure 13.3, "on the UI thread").</summary>
    Public Sub ClearOcrMemoryCache() Implements ISettingsViewerHost.ClearOcrMemoryCache
        Dim viewer As Main_Form = _viewer
        If viewer Is Nothing OrElse viewer.IsDisposed Then Return
        If viewer.InvokeRequired Then
            viewer.Invoke(Sub() viewer.ClearOcrResultCache(memoryOnly:=True))
        Else
            viewer.ClearOcrResultCache(memoryOnly:=True)
        End If
    End Sub

    Public Sub ApplyRecipientsOverlay() Implements ISettingsViewerHost.ApplyRecipientsOverlay
        Main_Form.ApplyRecipientsOverlay()
    End Sub

    Public Sub ResetRecipientsOverlayPosition() Implements ISettingsViewerHost.ResetRecipientsOverlayPosition
        Main_Form.ResetRecipientsOverlayPosition()
    End Sub

    Public Sub DoKey(slot As Integer) Implements ISettingsViewerHost.DoKey
        Main_Form.DoKey(slot)
    End Sub

    Public Sub DoKeyAsCopy(slot As Integer) Implements ISettingsViewerHost.DoKeyAsCopy
        Main_Form.DoKeyAsCopy(slot)
    End Sub

    Public Function SlotKeyLabel(slot As Integer) As String Implements ISettingsViewerHost.SlotKeyLabel
        Return _viewer.SlotKeyLabel(slot)
    End Function

    Public Function DeleteKeyLabel() As String Implements ISettingsViewerHost.DeleteKeyLabel
        Return _viewer.DeleteKeyLabel()
    End Function

    Public Function CachedSlotVerdict(destination As String) As SlotVerdict Implements ISettingsViewerHost.CachedSlotVerdict
        Return _viewer.CachedSlotVerdict(destination)
    End Function

    Public Sub RefreshSlotHealth(destination As String, onDone As Action) Implements ISettingsViewerHost.RefreshSlotHealth
        Main_Form.RefreshSlotHealth(destination, onDone)
    End Sub

    Public Function SlotHealthNote(verdict As SlotVerdict) As String Implements ISettingsViewerHost.SlotHealthNote
        Return Main_Form.SlotHealthNote(verdict)
    End Function

    Public Function PickSlotFolder(owner As IntPtr, slot As Integer, start As String) As String Implements ISettingsViewerHost.PickSlotFolder
        Dim key As String = If(slot = RecipientSlotStore.LastSlot, "0", slot.ToString(System.Globalization.CultureInfo.InvariantCulture))
        Using dialog As New FolderBrowserDialog With {
            .Description = Localization.TF("Укажите каталог переноса/копирования для клавиши {0}", key),
            .UseDescriptionForTitle = True}
            If Not String.IsNullOrEmpty(start) AndAlso System.IO.Directory.Exists(start) Then
                dialog.SelectedPath = start
            End If
            If dialog.ShowDialog(OwnerOf(owner)) <> DialogResult.OK Then Return Nothing
            Return RecipientSlotStore.Normalize(dialog.SelectedPath)
        End Using
    End Function

    Public Function ResourceCatalog() As IReadOnlyList(Of ResourceDescriptor) Implements ISettingsViewerHost.ResourceCatalog
        Return WorkerShares.Catalog()
    End Function

    Public Function PickVideoFramesFolder(owner As IntPtr, start As String) As String Implements ISettingsViewerHost.PickVideoFramesFolder
        Using dialog As New FolderBrowserDialog With {
            .Description = Localization.T("Папка для сохранённых кадров"),
            .UseDescriptionForTitle = True}
            If Not String.IsNullOrEmpty(start) AndAlso System.IO.Directory.Exists(start) Then
                dialog.SelectedPath = start
            End If
            If dialog.ShowDialog(OwnerOf(owner)) <> DialogResult.OK Then Return Nothing
            Return dialog.SelectedPath
        End Using
    End Function

    Public Sub ReloadCustomHotkeys() Implements ISettingsViewerHost.ReloadCustomHotkeys
        Main_Form.ReloadCustomHotkeys()
    End Sub

    Public Function SupportedExtensionGroups() As List(Of KeyValuePair(Of String, String())) Implements ISettingsViewerHost.SupportedExtensionGroups
        Return Main_Form.SupportedExtensionGroups()
    End Function

    Public Function IsPackagedApp() As Boolean Implements ISettingsViewerHost.IsPackagedApp
        Return Main_Form.IsPackagedApp()
    End Function

    Public Sub AssociateAllImageFormats() Implements ISettingsViewerHost.AssociateAllImageFormats
        Main_Form.AssociateAllImageFormatsWithThisApp()
    End Sub

    Public Sub AssociateAllVideoFormats() Implements ISettingsViewerHost.AssociateAllVideoFormats
        Main_Form.AssociateAllVideoFormatsWithThisApp()
    End Sub

    Public Function IsLiveBroadcastOpenWithRegistered() As Boolean Implements ISettingsViewerHost.IsLiveBroadcastOpenWithRegistered
        Return Main_Form.IsLiveBroadcastOpenWithRegistered()
    End Function

    Public Function SetLiveBroadcastOpenWith(register As Boolean) As Boolean Implements ISettingsViewerHost.SetLiveBroadcastOpenWith
        Return If(register, Main_Form.RegisterLiveBroadcastOpenWith(), Main_Form.UnregisterLiveBroadcastOpenWith())
    End Function

    Public Function RecentFilesSnapshot() As List(Of String) Implements ISettingsViewerHost.RecentFilesSnapshot
        Return _viewer.RecentFilesSnapshot()
    End Function

    Public Function RecentFoldersSnapshot() As List(Of String) Implements ISettingsViewerHost.RecentFoldersSnapshot
        Return _viewer.RecentFoldersSnapshot()
    End Function

    Public Sub ReplaceRecentHistory(files As List(Of String), folders As List(Of String)) Implements ISettingsViewerHost.ReplaceRecentHistory
        Main_Form.ReplaceRecentHistory(files, folders)
    End Sub

    Public Sub OpenHistoryEntry(entry As String) Implements ISettingsViewerHost.OpenHistoryEntry
        Main_Form.OpenHistoryEntry(entry)
    End Sub

    Public Function EpubReaderHostAvailable() As Boolean Implements ISettingsViewerHost.EpubReaderHostAvailable
        Return Main_Form.EpubReaderHostAvailable
    End Function

    Public Function ClearDocumentResultsAsync() As Task(Of (Removed As Integer, Kept As Integer)) Implements ISettingsViewerHost.ClearDocumentResultsAsync
        Return Main_Form.ClearDocumentResultsAsync()
    End Function

    Public Function ShareComponentInstalled() As Boolean Implements ISettingsViewerHost.ShareComponentInstalled
        Return Main_Form.ShareComponentInstalled()
    End Function

    Public Function SharingComponentInstalled() As Boolean Implements ISettingsViewerHost.SharingComponentInstalled
        Return InstallComponentSelection.Current.Sharing
    End Function

    Public Function SchedulingComponentInstalled() As Boolean Implements ISettingsViewerHost.SchedulingComponentInstalled
        Return InstallComponentSelection.Current.Scheduling
    End Function

    Public Function LocalShareCount() As Integer Implements ISettingsViewerHost.LocalShareCount
        Return WorkerShares.Load().Count
    End Function

    Public Function CameraPresent() As Boolean Implements ISettingsViewerHost.CameraPresent
        Return CameraPresence.IsCameraPresent()
    End Function

    Public Sub OpenShareManagerWindow() Implements ISettingsViewerHost.OpenShareManagerWindow
        Main_Form.OpenShareManagerWindow()
    End Sub

    Public Function ExchangeServerComponentInstalled() As Boolean Implements ISettingsViewerHost.ExchangeServerComponentInstalled
        Return Main_Form.ExchangeServerComponentInstalled()
    End Function

    Public Sub OpenScheduledOperationsWindow() Implements ISettingsViewerHost.OpenScheduledOperationsWindow
        Main_Form.ActivateScheduleWindowEntryPoint()
    End Sub

    Public Sub OpenExchangeServerWindow() Implements ISettingsViewerHost.OpenExchangeServerWindow
        Main_Form.ActivateExchangeServerEntryPoint()
    End Sub

    Public Sub ConnectAndEnterResource(descriptor As ResourceDescriptor, Optional notifyFailure As Action(Of String) = Nothing,
                                       Optional onOpened As Action = Nothing) Implements ISettingsViewerHost.ConnectAndEnterResource
        Main_Form.ConnectAndEnterResource(descriptor, String.Empty, notifyFailure, onOpened:=onOpened)
    End Sub

    Public Sub ApplyResourceChanges(removedIds As IReadOnlyList(Of String)) Implements ISettingsViewerHost.ApplyResourceChanges
        Main_Form.ApplyResourceChanges(removedIds)
    End Sub

    Public Sub ActivateShareScanCamera() Implements ISettingsViewerHost.ActivateShareScanCamera
        Main_Form.ActivateShareEntryPoint(managerOnly:=True, addResource:=True, addResourceCamera:=True)
    End Sub

    Public Function CreateResourceListSource() As ResourceListSource Implements ISettingsViewerHost.CreateResourceListSource
        Return ResourceListSource.Live()
    End Function

    Public Sub ShowResourceExport(owner As IntPtr, descriptor As ResourceDescriptor, secrets As IResourceSecretStore) Implements ISettingsViewerHost.ShowResourceExport
        ViewerDialogDoors.Export(OwnerOf(owner), descriptor, secrets)
    End Sub

    Public Function PickResourceImportFile(owner As IntPtr) As String Implements ISettingsViewerHost.PickResourceImportFile
        Using dialog As New OpenFileDialog With {
            .Title = Localization.T("Импорт ресурса"),
            .Filter = Localization.T("Файлы настроек и изображений QR (*.fmscfg;*.json;*.txt;*.png;*.jpg;*.jpeg;*.bmp;*.webp)|*.fmscfg;*.json;*.txt;*.png;*.jpg;*.jpeg;*.bmp;*.webp|Файлы настроек (*.fmscfg;*.json;*.txt)|*.fmscfg;*.json;*.txt|Изображения с QR-кодом (*.png;*.jpg;*.jpeg;*.bmp;*.webp)|*.png;*.jpg;*.jpeg;*.bmp;*.webp|Все файлы (*.*)|*.*"),
            .CheckFileExists = True}
            Return If(dialog.ShowDialog(OwnerOf(owner)) = DialogResult.OK, dialog.FileName, Nothing)
        End Using
    End Function

    Public Function ShowResourcePhoneCode(owner As IntPtr) As String Implements ISettingsViewerHost.ShowResourcePhoneCode
        Return ViewerDialogDoors.ReceivePhoneCode(OwnerOf(owner))
    End Function

    Public Function RunConnectionDiagnosisAsync(owner As IntPtr, context As ConnectionDiagnosisContext) As Task Implements ISettingsViewerHost.RunConnectionDiagnosisAsync
        Return Connection_Diagnosis_Dialog.RunAndShowAsync(OwnerOf(owner), context)
    End Function

    Public Function IsExchangeEnabled() As Boolean Implements ISettingsViewerHost.IsExchangeEnabled
        Return ExchangeFeatures.IsEnabled()
    End Function

    Public Function CreateDevicesBackend() As IDevicesPageBackend Implements ISettingsViewerHost.CreateDevicesBackend
        Return New LiveDevicesPageBackend()
    End Function

    Public Function CreateExternalControlPorts() As ExternalControlPorts Implements ISettingsViewerHost.CreateExternalControlPorts
        Return ExternalControlViewerHost.CreatePorts(Nothing)
    End Function

    Public Sub OpenExternalControlWindow(openedFromSwitchOn As Boolean) Implements ISettingsViewerHost.OpenExternalControlWindow
        OpenExternalControl(openedFromSwitchOn)
    End Sub

    Public Sub OpenExternalControlForDevice(deviceId As String) Implements ISettingsViewerHost.OpenExternalControlForDevice
        ExternalControlViewerHost.SelectDeviceForControl(deviceId)
        OpenExternalControl(openedFromSwitchOn:=False)
    End Sub

    Public Sub OpenMyDevices() Implements ISettingsViewerHost.OpenMyDevices
        OpenMyDevicesWindow()
    End Sub

    Public Sub OpenDevicesSettings() Implements ISettingsViewerHost.OpenDevicesSettings
        OpenSettings("devices")
    End Sub

    Public Function SyncExplorerContextMenu() As Boolean Implements ISettingsViewerHost.SyncExplorerContextMenu
        Return Main_Form.SyncExplorerContextMenu()
    End Function

    Public Function RemoveExplorerContextMenu() As Boolean Implements ISettingsViewerHost.RemoveExplorerContextMenu
        Return Main_Form.RemoveExplorerContextMenu()
    End Function

End Class
#End If
