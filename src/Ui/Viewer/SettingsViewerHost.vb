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
    ''' <summary>20-F1: the Ollama install flow of <c>Table_Form.Ocr.vb</c> :700-765; Nothing when the person declined or
    ''' cancelled (a cancel has its own note).</summary>
    Function InstallOllamaAsync(owner As IntPtr) As Task(Of CommandResult)
    ''' <summary>20-F1: the model pull flow of <c>Table_Form.Ocr.vb</c> :797-845; Nothing when declined or cancelled.</summary>
    Function PullOllamaModelAsync(owner As IntPtr, endpoint As String, model As String) As Task(Of CommandResult)
    ''' <summary>20-F2: the ports of the send-logs hand-off filled from the viewer (owner window, version, the pin of the
    ''' main window, the clipboard), as <c>Table_Form.SendLogs.vb</c> fills them.</summary>
    Function LogPackagePortsFor(owner As IntPtr) As LogPackagePorts
    ''' <summary>20-F2: deletes the stored recognition results on disk (<c>Main_Form.ClearOcrResultCacheOnDisk</c>).</summary>
    Sub ClearOcrDiskCache()
    ''' <summary>20-F2: drops the in-memory recognition results only (<c>Main_Form.ClearOcrResultCache(memoryOnly:=True)</c>).</summary>
    Sub ClearOcrMemoryCache()

End Interface

''' <summary>The viewer's own host: every member is one call on the viewer's default instance.</summary>
Friend NotInheritable Class MainFormSettingsHost
    Implements ISettingsViewerHost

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
            .Filter = Localization.TF("{0} - настройки|*.fms-settings.json", ProductNames.Compact)}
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
    ''' Task.Run, where the VB default instance <c>Main_Form</c> would be a new, different form of that thread.</summary>
    Private ReadOnly _viewer As Main_Form = Main_Form

    ''' <summary>Runs off the UI thread (the clear of the page `storage` runs in Task.Run); the disk delete needs no window.</summary>
    Public Sub ClearOcrDiskCache() Implements ISettingsViewerHost.ClearOcrDiskCache
        If _viewer IsNot Nothing Then _viewer.ClearOcrResultCacheOnDisk()
    End Sub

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

End Class
#End If
