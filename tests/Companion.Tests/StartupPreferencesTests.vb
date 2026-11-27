Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>Slice 12-A1 of ticket FMSWIN-0401: the startup-page logic outside the window. No registry, no Run value.</summary>
Public Class StartupPreferencesTests

    Private Const VetoText As String = "Этот пункт автозагрузки отключён в Windows (Диспетчер задач - Автозагрузка приложений), поэтому значок не появляется при входе. Поставьте галочку заново, чтобы включить его."
    Private Const MissingText As String = "Автозапуск указывает на удалённый файл - значок не появится при входе. Поставьте галочку заново, чтобы вернуть его."

    <Fact>
    Public Sub VetoWinsOverMissingTarget()
        Assert.Equal(Localization.T(VetoText), StartupPreferences.AutostartNote(AutostartState.BlockedByShell, False))
        Assert.Equal(Localization.T(VetoText), StartupPreferences.AutostartNote(AutostartState.BlockedByShell, True))
    End Sub

    <Fact>
    Public Sub MissingTargetHasItsLine()
        Assert.Equal(Localization.T(MissingText), StartupPreferences.AutostartNote(AutostartState.Active, True))
    End Sub

    <Fact>
    Public Sub OtherwiseNoLine()
        Assert.Equal("", StartupPreferences.AutostartNote(AutostartState.Active, False))
        Assert.Equal("", StartupPreferences.AutostartNote(AutostartState.NotRegistered, False))
    End Sub

    <Fact>
    Public Sub ViewerPathIsEmptyOrAViewerExe()
        Dim p As String = ViewerLauncher.ExePath()
        Assert.True(p = "" OrElse p.EndsWith("FastMediaSorter_LITE.exe", StringComparison.OrdinalIgnoreCase) OrElse
                    p.EndsWith("FastMediaSorter_x86.exe", StringComparison.OrdinalIgnoreCase), p)
    End Sub

    <Fact>
    Public Sub ThrowingSubscriberDoesNotEscape()
        Dim h As EventHandler = Sub(s, e) Throw New InvalidOperationException("subscriber")
        AddHandler SettingsChangedNotice.Raised, h
        Try
            SettingsChangedNotice.Raise()
        Finally
            RemoveHandler SettingsChangedNotice.Raised, h
        End Try
    End Sub

End Class
