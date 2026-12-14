#If Not NETFRAMEWORK Then
Option Strict On

Imports Microsoft.VisualBasic
Imports Xunit

''' <summary>
''' The stored half of the setting "PreloadVideoDriver" (FMSWIN-0782): on until it is switched off, read the same way by
''' the start of the program and by the preferences object, reset with the profile, named in the send-logs allow-list, and
''' never exchanged between devices. The single profile value is written by hand and put back (see AnimatedViaVideoSettingTests).
''' </summary>
Public Class PreloadVideoDriverSettingTests

    Private Const Key As String = "PreloadVideoDriver"

    <Fact>
    Public Sub It_is_on_until_it_is_switched_off()
        Assert.True(New ModernViewerPreferences().PreloadVideoDriver)
        Dim previous As String = Interaction.GetSetting(App_name, Second_App_Name, Key, "")
        Try
            DeleteKey()
            AssertStored(True)
            Interaction.SaveSetting(App_name, Second_App_Name, Key, "0")
            AssertStored(False)
            Interaction.SaveSetting(App_name, Second_App_Name, Key, "1")
            AssertStored(True)
        Finally
            DeleteKey()
            If previous.Length > 0 Then Interaction.SaveSetting(App_name, Second_App_Name, Key, previous)
        End Try
    End Sub

    <Fact>
    Public Sub It_is_reset_with_the_profile_and_named_in_the_report()
        Assert.Equal("Reset", ProfileResetScope.Classify(Key))
        Assert.Contains(Key, LogPackage.SafeSettingNames)
    End Sub

    <Fact>
    Public Sub It_describes_this_computer_and_is_not_exchanged()
        Assert.False(ExchangeSettingsStandard.IsExchangeable(Key))
    End Sub

    Private Shared Sub AssertStored(expected As Boolean)
        Assert.Equal(expected, ModernViewerPreferences.StoredPreloadVideoDriver())
        Assert.Equal(expected, ModernViewerPreferences.Load().PreloadVideoDriver)
    End Sub

    Private Shared Sub DeleteKey()
        Try
            Interaction.DeleteSetting(App_name, Second_App_Name, Key)
        Catch ex As ArgumentException
            ' Already absent.
        End Try
    End Sub
End Class
#End If
