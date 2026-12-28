#If Not NETFRAMEWORK Then
Imports System.Collections.Generic
Imports System.IO
Imports Xunit

Public Class TempFolderSettingTests

    <Theory>
    <InlineData("D:\Fast")>
    <InlineData("D:\")>
    <InlineData("c:/Fast/Temp")>
    Public Sub A_full_path_on_a_drive_is_accepted(path As String)
        Assert.True(TempFolderSetting.IsUsablePath(path))
    End Sub

    <Theory>
    <InlineData(Nothing)>
    <InlineData("")>
    <InlineData("   ")>
    <InlineData("Fast")>
    <InlineData("\Fast")>
    <InlineData("D:Fast")>
    <InlineData("\\server\share")>
    <InlineData("\\?\D:\Fast")>
    <InlineData("D:\Fa""st")>
    Public Sub Any_other_shape_is_refused(path As String)
        Assert.False(TempFolderSetting.IsUsablePath(path))
    End Sub

    <Fact>
    Public Sub A_mapped_or_substituted_drive_is_refused()
        Assert.False(TempFolderSetting.IsUsablePath("Z:\Fast", Function(letter) letter = "Z"c))
        Assert.True(TempFolderSetting.IsUsablePath("D:\Fast", Function(letter) letter = "Z"c))
    End Sub

    <Fact>
    Public Sub A_control_character_is_refused()
        Assert.False(TempFolderSetting.IsUsablePath("D:\Fa" & ChrW(10) & "st"))
    End Sub

    <Fact>
    Public Sub A_writable_folder_takes_both_variables()
        Dim chosen As String = Path.Combine(Path.GetTempPath(), "fms-temp-setting-" & Guid.NewGuid().ToString("N"))
        Dim variables As New Dictionary(Of String, String)()
        Try
            Assert.Equal("", TempFolderSetting.ApplyFolder(chosen, Sub(n, v) variables(n) = v))
            Dim expected As String = Path.Combine(chosen, TempFolderSetting.SubfolderName)
            Assert.Equal(expected, variables("TMP"))
            Assert.Equal(expected, variables("TEMP"))
            Assert.Empty(Directory.GetFileSystemEntries(expected))
        Finally
            If Directory.Exists(chosen) Then Directory.Delete(chosen, recursive:=True)
        End Try
    End Sub

    <Fact>
    Public Sub An_unusable_folder_leaves_the_variables_alone()
        ' A file where the folder should be: the subfolder cannot be created.
        Dim blocker As String = Path.GetTempFileName()
        Dim variables As New Dictionary(Of String, String)()
        Try
            Assert.NotEqual("", TempFolderSetting.ApplyFolder(blocker, Sub(n, v) variables(n) = v))
            Assert.NotEqual("", TempFolderSetting.ApplyFolder("\\server\share", Sub(n, v) variables(n) = v))
            Assert.Equal("", TempFolderSetting.ApplyFolder("", Sub(n, v) variables(n) = v))
            Assert.Empty(variables)
        Finally
            File.Delete(blocker)
        End Try
    End Sub

End Class
#End If
