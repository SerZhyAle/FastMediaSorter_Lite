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

        Public Sub ClearOcrDiskCache() Implements ISettingsViewerHost.ClearOcrDiskCache
            SyncLock Calls
                Calls.Add("ClearOcrDiskCache")
            End SyncLock
        End Sub

        Public Sub ClearOcrMemoryCache() Implements ISettingsViewerHost.ClearOcrMemoryCache
            SyncLock Calls
                Calls.Add("ClearOcrMemoryCache")
            End SyncLock
        End Sub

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
