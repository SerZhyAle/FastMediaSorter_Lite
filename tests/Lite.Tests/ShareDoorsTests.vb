Option Strict On

Imports System.IO
Imports System.Linq
Imports System.Text.RegularExpressions
Imports Xunit

Public Class ShareDoorsTests

    <Fact>
    Public Sub Video_broadcast_menu_requires_the_sharing_component()
        Dim menu As String = File.ReadAllText(Path.Combine(SourceDirectory(), "Main_Form.VideoMenu.vb"))
        Assert.Matches("(?m)^\s*Dim companion As InstallComponentSelection = CompanionInstallSelection\(\)\s+" &
                       "If companion IsNot Nothing AndAlso companion\.Sharing Then\s+" &
                       "AddMenuItem\([^\r\n]+\s+Sub\(\) ActivateBroadcastEntryPoint\(current_Loaded_File_Name\)\)\s+End If", menu)
    End Sub

    <Fact>
    Public Sub Schedule_launcher_refuses_an_omitted_component_before_waking_the_manager()
        Dim source As String = File.ReadAllText(Path.Combine(SourceDirectory(), "Main_Form.ShareLauncher.vb"))
        Dim launcher As String = Regex.Match(source, "(?ms)^    Private Async Function ActivateScheduleEntryPointAsync\b.*?^    End Function").Value
        Assert.Matches("(?m)^\s*Dim companion As InstallComponentSelection = CompanionInstallSelection\(\)\s+" &
                       "If companion Is Nothing OrElse Not companion\.Scheduling Then\s+" &
                       "AppFileLogger\.WriteLine\([^\r\n]+\)\s+OfferShareComponentDownload\(\)\s+Return\s+End If\s+" &
                       "Dim running As Boolean\? = ProbeCompanionMutex\(\)", launcher)
    End Sub

    <Fact>
    Public Sub Viewer_doors_keep_the_existing_wake_protocol()
        Dim source As String = SourceDirectory()
        For Each sourceFile As String In Directory.GetFiles(source, "Main_Form*.vb")
            Assert.DoesNotContain("--page", File.ReadAllText(sourceFile))
        Next

        Dim policy As String = File.ReadAllText(Path.Combine(source, "ShareActivationPolicy.vb"))
        Dim minimums As String() = Regex.Matches(policy, "(?m)^    Friend ReadOnly (Min\w+Version) As New Version\(").
            Cast(Of Match)().Select(Function(declaration) declaration.Groups(1).Value).ToArray()
        Assert.Equal({"MinConsentVersion", "MinAddResourceVersion", "MinScheduleVersion",
                      "MinPhoneCodeVersion", "MinClipboardVersion", "MinExchangeWindowVersion",
                      "MinScheduleBackupVersion", "MinViewerShareVersion",
                      "MinCircleSignOutVersion"}, minimums)
    End Sub

    <Fact>
    Public Sub Exchange_server_launcher_never_offers_download_when_missing()
        Dim source As String = File.ReadAllText(Path.Combine(SourceDirectory(), "Main_Form.ShareLauncher.vb"))
        Dim launcher As String = Regex.Match(source, "(?ms)^    Private Async Function ActivateExchangeServerEntryPointAsync\b.*?^    End Function").Value
        Assert.Contains("ExchangeServerComponentInstalled()", launcher)
        Assert.DoesNotContain("OfferShareComponentDownload", launcher)
        Assert.DoesNotContain("ExchangeProcess", source)
    End Sub

    Private Shared Function SourceDirectory() As String
        Dim root As New DirectoryInfo(AppContext.BaseDirectory)
        While root IsNot Nothing AndAlso Not File.Exists(Path.Combine(root.FullName, "src", "Main_Form.vb"))
            root = root.Parent
        End While
        Assert.NotNull(root)
        Return Path.Combine(root.FullName, "src")
    End Function
End Class
