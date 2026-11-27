Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

''' <summary>The decisions and writes of the startup page (ticket FMSWIN-0401, slice 12-A1; structure sm-settings 8.4.1).
''' No window type: the old settings window and the kit page both call it.</summary>
Friend Module StartupPreferences

    ''' <summary>Registers or removes the logon entry and records the result. False when packaged or on failure.</summary>
    Friend Function SetAutostart(enabled As Boolean) As Boolean
        If AutostartManager.IsPackaged() Then Return False
        Try
            AutostartManager.SetEnabled(enabled)
            Dim s As New ShareSettings()
            s.Load()
            s.AutostartEnabled = AutostartManager.IsEnabled()
            s.Save()
            Return True
        Catch ex As Exception
            AppFileLogger.LogException("Autostart: change", ex)
            Return False
        End Try
    End Function

    Friend Function OpenWindowOnStartup() As Boolean
        Dim s As New ShareSettings()
        s.Load()
        Return s.OpenWindowOnStartup
    End Function

    Friend Function SetOpenWindowOnStartup(value As Boolean) As Boolean
        Try
            Dim s As New ShareSettings()
            s.Load()
            s.OpenWindowOnStartup = value
            s.Save()
            Return True
        Catch ex As Exception
            AppFileLogger.LogException("Autostart: open window option", ex)
            Return False
        End Try
    End Function

    ''' <summary>The line under the autostart box: only for a shell veto or an entry whose exe is gone, else "".</summary>
    Friend Function AutostartNote(state As AutostartState, targetMissing As Boolean) As String
        If state = AutostartState.BlockedByShell Then
            Return Localization.T("Этот пункт автозагрузки отключён в Windows (Диспетчер задач - Автозагрузка приложений), поэтому значок не появляется при входе. Поставьте галочку заново, чтобы включить его.")
        End If
        If targetMissing Then
            Return Localization.T("Автозапуск указывает на удалённый файл - значок не появится при входе. Поставьте галочку заново, чтобы вернуть его.")
        End If
        Return ""
    End Function

    Friend Function AutostartNote() As String
        Return AutostartNote(AutostartManager.State(), AutostartManager.IsTargetMissing())
    End Function

End Module
