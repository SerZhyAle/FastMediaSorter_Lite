Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

''' <summary>
''' Snapshot of the Startup page settings (ticket FMSWIN-0401, slice 12-B; structure sm-settings 2.1).
''' Setting descriptors read only this in-memory snapshot; writes update the underlying store and refresh the snapshot.
''' In fixture mode, writes update only the in-memory fields so UI tests never touch the registry or Startup Approved.
''' </summary>
Friend NotInheritable Class StartupSnapshot

    Friend AutostartOn As Boolean
    Friend OpenWindowOnStart As Boolean
    Friend AppCommandsAllowed As Boolean
    Friend AutostartNote As String = ""
    Friend ViewerPath As String = ""
    Friend Theme As String = ThemeModes.ToSetting(ThemeMode.System)
    Friend Language As String = "ru"
    Private _fixture As Boolean

    Friend Sub Reload()
        If _fixture Then Return
        AutostartOn = AutostartManager.IsEnabled()
        OpenWindowOnStart = StartupPreferences.OpenWindowOnStartup()
        AppCommandsAllowed = AppCommands.AppCommandsSetting.IsAllowed()
        AutostartNote = StartupPreferences.AutostartNote()
        ViewerPath = ViewerLauncher.ExePath()
        Theme = ThemeModes.ToSetting(ThemeService.Mode)
        Language = Localization.CurrentCode
    End Sub

    Friend Function SetAutostart(v As Boolean) As Boolean
        If _fixture Then
            AutostartOn = v
            AutostartNote = ""
            Return True
        End If
        Dim ok As Boolean = StartupPreferences.SetAutostart(v)
        If ok Then
            AutostartOn = v
            AutostartNote = ""
        Else
            AutostartOn = AutostartManager.IsEnabled()
            AutostartNote = StartupPreferences.AutostartNote()
        End If
        Return ok
    End Function

    Friend Function SetOpenWindowOnStartup(v As Boolean) As Boolean
        If _fixture Then
            OpenWindowOnStart = v
            Return True
        End If
        Dim ok As Boolean = StartupPreferences.SetOpenWindowOnStartup(v)
        If ok Then OpenWindowOnStart = v
        Return ok
    End Function

    Friend Sub SetAppCommandsAllowed(v As Boolean)
        If _fixture Then
            AppCommandsAllowed = v
            Return
        End If
        AppCommands.AppCommandsSetting.SetAllowed(v)
        AppCommandsAllowed = AppCommands.AppCommandsSetting.IsAllowed()
        SettingsChangedNotice.Raise()
    End Sub

    Friend Function GetTheme() As String
        Return If(_fixture, Theme, ThemeModes.ToSetting(ThemeService.Mode))
    End Function

    Friend Sub SetTheme(v As String)
        If _fixture Then
            Theme = v
            Return
        End If
        ThemeService.SetMode(ThemeModes.Parse(v))
        Theme = ThemeModes.ToSetting(ThemeService.Mode)
    End Sub

    Friend Function GetLanguage() As String
        Return If(_fixture, Language, Localization.CurrentCode)
    End Function

    Friend Sub SetLanguage(v As String)
        If _fixture Then
            Language = v
            Return
        End If
        If Not String.Equals(v, Localization.CurrentCode, StringComparison.Ordinal) Then
            UiLanguage.Switch(v)
        End If
        Language = Localization.CurrentCode
    End Sub

    Friend Sub UseFixture(data As StartupSnapshot)
        _fixture = True
        If data Is Nothing Then Return
        AutostartOn = data.AutostartOn
        OpenWindowOnStart = data.OpenWindowOnStart
        AppCommandsAllowed = data.AppCommandsAllowed
        AutostartNote = If(data.AutostartNote, "")
        ViewerPath = If(data.ViewerPath, "")
        Theme = If(String.IsNullOrEmpty(data.Theme), ThemeModes.ToSetting(ThemeMode.System), data.Theme)
        Language = If(String.IsNullOrEmpty(data.Language), "ru", data.Language)
    End Sub

End Class
