#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text.RegularExpressions
Imports Xunit

''' <summary>
''' The About page of the viewer (ticket 243 T-6, SETTINGS-NAVIGATION 2.0 section 3 rules 3 and 4): the thirteen required
''' items (the author block among them, ABOUT-PAGE 1.1) each have a row in the builder, building the page contacts nothing (only a click may start a process or open an
''' address), and the link table and the opener behind the links answer for every language. The viewer window itself is
''' not built here - it needs the whole viewer - so the inventory reads the builder's source, as DialogGlueTests does.
''' The Share Manager's half is Companion.Tests/AboutPageTests.vb.
''' </summary>
<Collection("AppFileLogger")>
Public Class AboutPageTests

    Private Shared Function SourceDir() As String
        Dim dir As New DirectoryInfo(AppContext.BaseDirectory)
        While dir IsNot Nothing
            Dim candidate As String = Path.Combine(dir.FullName, "src")
            If Directory.Exists(candidate) AndAlso File.Exists(Path.Combine(candidate, "Main_Form.vb")) Then Return candidate
            dir = dir.Parent
        End While
        Throw New DirectoryNotFoundException("src/ not found above " & AppContext.BaseDirectory)
    End Function

    Private Shared Function Source(fileName As String) As String
        Return File.ReadAllText(Path.Combine(SourceDir(), fileName))
    End Function

    ''' <summary>The source without its whole-line comments, so a sentence that says "no Process.Start here" is not a finding.</summary>
    Private Shared Function CodeOnly(text As String) As String
        Return String.Join(vbLf, text.Split({vbCrLf, vbLf}, StringSplitOptions.None).
            Where(Function(line) Not line.TrimStart().StartsWith("'", StringComparison.Ordinal)))
    End Function

    ''' <summary>One method, by its declaration up to its own End Sub / End Function.</summary>
    Private Shared Function MethodBody(text As String, declaration As String) As String
        Dim start As Integer = text.IndexOf(declaration, StringComparison.Ordinal)
        Assert.True(start >= 0, declaration & " not found")
        Dim endMark As String = If(declaration.Contains(" Function "), "End Function", "End Sub")
        Dim finish As Integer = text.IndexOf(endMark, start, StringComparison.Ordinal)
        Assert.True(finish > start, "no " & endMark & " after " & declaration)
        Return CodeOnly(text.Substring(start, finish - start))
    End Function

    Private Const NetworkTokens As String = "Process\.Start|HttpClient|WebClient|WebRequest|HttpWebRequest|TcpClient|\bSocket\b|\bDns\.|\bPing\b"

    ' --- the inventory -----------------------------------------------------------------------------------

    <Fact>
    Public Sub TheThirteenRequiredItemsAreDistinctAndEachNamesAViewerRowAndAManagerControl()
        Assert.Equal(13, AboutItems.Required.Length)
        Assert.Equal(13, AboutItems.Required.Distinct().Count())
        For Each item As String In AboutItems.Required
            Assert.False(String.IsNullOrEmpty(AboutItems.ViewerRow(item)), "no viewer row for " & item)
            Assert.StartsWith("manager", AboutItems.ManagerControl(item))
        Next
        ' Both programs name one distinct id per required item.
        Assert.Equal(13, AboutItems.Required.Select(Function(item) AboutItems.ManagerControl(item)).Distinct().Count())
        Assert.Equal(13, AboutItems.Required.Select(Function(item) AboutItems.ViewerRow(item)).Distinct().Count())
        Assert.Equal("", AboutItems.ViewerRow("no-such-item"))
        Assert.Equal("", AboutItems.ManagerControl("no-such-item"))
    End Sub

    <Fact>
    Public Sub TheViewerAboutBuilderCarriesARowForEveryRequiredItem()
        Dim about As String = Source("Ui\Viewer\Pages\AboutPage.vb")
        For Each item As String In AboutItems.Required
            Dim row As String = AboutItems.ViewerRow(item)
            Assert.Contains("""" & row & """", about)
        Next
    End Sub

    <Fact>
    Public Sub TheViewerRowsOfTheLinkTableAreAllOnThePage()
        Dim about As String = Source("Ui\Viewer\Pages\AboutPage.vb")
        For Each row As String In {"project_help", "project_site", "project_github", "project_releases", "project_privacy", "project_license",
                                   "project_notices", "project_trust", "project_email", "doc_html_site", "related_android", "related_portal"}
            Assert.Contains("""" & row & """", about)
        Next
    End Sub

    ' --- rule 3.4: opening About contacts nothing ----------------------------------------------------------

    <Fact>
    Public Sub NoAboutOrResourcesBuilderStartsAProcessOrTouchesTheNetwork()
        For Each pageFile As String In {"Ui\Viewer\Pages\AboutPage.vb", "Ui\Viewer\Pages\ResourcesPage.vb"}
            Dim body As String = CodeOnly(Source(pageFile))
            Assert.False(Regex.IsMatch(body, NetworkTokens), pageFile & " reaches for a process or the network")
        Next
    End Sub

    <Fact>
    Public Sub OnlyTheClickHandlerOpensAnAddressAndItGoesThroughAboutResources()
        Dim about As String = Source("Ui\Viewer\Pages\AboutPage.vb")
        Assert.Contains("AddressOf AboutLinks.Open", about)
        Assert.DoesNotContain("Process.Start", about)
        ' The handler goes through AboutLinks (shared with the kit pages), which hands the address to AboutResources.
        Dim rows As String = Source("Support\AboutLinks.vb")
        Assert.Contains("AboutResources.Open(", MethodBody(rows, "Friend Shared Function Open("))
        Assert.False(Regex.IsMatch(CodeOnly(rows), NetworkTokens), "AboutLinks must not start a process or touch the network itself")
        ' ProductLinks is pure string building; AboutResources is the one class that starts anything.
        Dim links As String = CodeOnly(Source("Support\SitePages.vb"))
        Assert.False(Regex.IsMatch(links, NetworkTokens), "SitePages.vb (ProductLinks) must not start a process or touch the network")
        Dim opener As String = CodeOnly(Source("Support\AboutResources.vb"))
        Assert.False(Regex.IsMatch(opener, "HttpClient|WebClient|WebRequest|HttpWebRequest|TcpClient|\bSocket\b|\bDns\.|\bPing\b"), "AboutResources opens things, it never probes them")
    End Sub

    ' --- ProductLinks -------------------------------------------------------------------------------------

    Private Shared Function AllLinkKeys() As IEnumerable(Of String)
        Return ProductLinks.AboutKeys.Concat(ProductLinks.RelatedKeys).Concat(ProductLinks.ResourceKeys).Distinct()
    End Function

    <Fact>
    Public Sub EveryLinkKeyResolvesToAnAddressInEveryLanguage()
        Dim kinds As String() = {"https://", "mailto:", ProductLinks.LocalScheme, ProductLinks.HelpScheme}
        For Each code As String In Localization.Codes
            For Each key As String In AllLinkKeys()
                Dim address As String = ProductLinks.Url(key, code)
                Assert.False(String.IsNullOrEmpty(address), key & " / " & code)
                Assert.Contains(kinds, Function(kind) address.StartsWith(kind, StringComparison.Ordinal))
            Next
        Next
        Assert.Equal("", ProductLinks.Url("no-such-key", "en"))
    End Sub

    <Fact>
    Public Sub TheRequiredAboutLinksAreAllInTheAboutTable()
        For Each key As String In {ProductLinks.Help, ProductLinks.Site, ProductLinks.Repository, ProductLinks.Releases, ProductLinks.Privacy,
                                   ProductLinks.License, ProductLinks.Notices, ProductLinks.Contact}
            Assert.Contains(key, ProductLinks.AboutKeys)
        Next
        Assert.Equal(3, ProductLinks.RelatedKeys.Length)
    End Sub

    <Fact>
    Public Sub TheAuthorLinkIsThePersonalPageInEveryLanguage()
        For Each code As String In Localization.Codes
            Assert.Equal(AboutAuthor.SiteUrl, ProductLinks.Url(ProductLinks.Author, code))
        Next
    End Sub

    <Fact>
    Public Sub TheLicenceAndTheNoticesAreBundledFilesAndTheHelpIsTheShippedHelp()
        Assert.Equal(ProductLinks.LocalScheme & "LICENSE", ProductLinks.Url(ProductLinks.License, "en"))
        Assert.Equal(ProductLinks.LocalScheme & "THIRD-PARTY-NOTICES.txt", ProductLinks.Url(ProductLinks.Notices, "en"))
        Assert.Equal(ProductLinks.HelpScheme & "index", ProductLinks.Url(ProductLinks.Help, "en"))
        Assert.Equal(ProductLinks.HelpScheme & "share-settings.help", ProductLinks.Url(ProductLinks.Help, "en", "share-settings.help"))
        Assert.Equal(ProductLinks.HelpScheme & "index", ProductLinks.Url(ProductLinks.Help, "en", "  "))
    End Sub

    <Fact>
    Public Sub TheContactIsAMailtoWithTheProductAsTheSubject()
        Dim address As String = ProductLinks.Url(ProductLinks.Contact, "de")
        Assert.StartsWith("mailto:" & MailSender.AuthorAddress & "?subject=", address)
        Assert.DoesNotContain(" ", address)
    End Sub

    <Fact>
    Public Sub OnlineForAnswersAnHttpsPageForABundledFileAndForTheHelp()
        Assert.Equal(ProductLinks.LicenseOnlineUrl, ProductLinks.OnlineFor(ProductLinks.Url(ProductLinks.License, "en"), "en"))
        Assert.Equal(ProductLinks.NoticesOnlineUrl, ProductLinks.OnlineFor(ProductLinks.Url(ProductLinks.Notices, "ru"), "ru"))
        For Each code As String In Localization.Codes
            Dim help As String = ProductLinks.OnlineFor(ProductLinks.Url(ProductLinks.Help, code), code)
            Assert.StartsWith("https://", help)
            Assert.Equal(ProductLinks.HelpOnline(code), help)
        Next
        Assert.StartsWith("https://", ProductLinks.LicenseOnlineUrl)
        Assert.StartsWith("https://", ProductLinks.NoticesOnlineUrl)
    End Sub

    <Fact>
    Public Sub OnlineForLeavesAnyOtherAddressAloneAndAnUnknownBundledFileHasNoPage()
        Assert.Equal("https://example.org/a", ProductLinks.OnlineFor("https://example.org/a", "ru"))
        Assert.Equal("mailto:x@example.org", ProductLinks.OnlineFor("mailto:x@example.org", "en"))
        Assert.Equal("", ProductLinks.OnlineFor("", "en"))
        Assert.Equal("", ProductLinks.OnlineFor(ProductLinks.LocalScheme & "unknown.txt", "en"))
    End Sub

    ' --- AboutResources -----------------------------------------------------------------------------------

    ''' <summary>Runs <paramref name="body"/> with the process starts replaced by recorders and the search folder pointed at
    ''' <paramref name="folder"/>, and puts everything back.</summary>
    Private Shared Sub WithSeams(folder As String, body As Action(Of List(Of String), List(Of String)))
        Dim launched As New List(Of String)()
        Dim files As New List(Of String)()
        Dim oldLaunch As Action(Of String) = AboutResources.Launch
        Dim oldFile As Action(Of String) = AboutResources.LaunchFile
        Dim oldFrom As String = AboutResources.SearchFrom
        Try
            AboutResources.Launch = Sub(address) launched.Add(address)
            AboutResources.LaunchFile = Sub(path) files.Add(path)
            AboutResources.SearchFrom = folder
            body(launched, files)
        Finally
            AboutResources.Launch = oldLaunch
            AboutResources.LaunchFile = oldFile
            AboutResources.SearchFrom = oldFrom
        End Try
    End Sub

    Private Shared Function NewFolder() As String
        Dim folder As String = Path.Combine(Path.GetTempPath(), "fms-about-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(folder)
        Return folder
    End Function

    <Fact>
    Public Sub ABundledFileBesideTheProgramOpensFromDiskAndStartsNoBrowser()
        Dim folder As String = NewFolder()
        Try
            File.WriteAllText(Path.Combine(folder, "LICENSE"), "MIT License")
            File.WriteAllText(Path.Combine(folder, "THIRD-PARTY-NOTICES.txt"), "notices")
            WithSeams(folder,
                Sub(launched, files)
                    Dim opened As String = AboutResources.Open(ProductLinks.Url(ProductLinks.License, "en"), "en")
                    Assert.Equal(Path.GetFullPath(Path.Combine(folder, "LICENSE")), opened)
                    AboutResources.Open(ProductLinks.Url(ProductLinks.Notices, "en"), "en")
                    Assert.Equal(2, files.Count)
                    Assert.EndsWith("THIRD-PARTY-NOTICES.txt", files(1))
                    Assert.Empty(launched)
                End Sub)
        Finally
            Directory.Delete(folder, True)
        End Try
    End Sub

    <Fact>
    Public Sub AMissingBundledFileFallsBackToItsWebPage()
        Dim folder As String = NewFolder()
        Try
            WithSeams(folder,
                Sub(launched, files)
                    Assert.Equal(ProductLinks.LicenseOnlineUrl, AboutResources.Open(ProductLinks.Url(ProductLinks.License, "en"), "en"))
                    Assert.Equal(ProductLinks.NoticesOnlineUrl, AboutResources.Open(ProductLinks.Url(ProductLinks.Notices, "ru"), "ru"))
                    Assert.Equal({ProductLinks.LicenseOnlineUrl, ProductLinks.NoticesOnlineUrl}, launched.ToArray())
                    Assert.Empty(files)
                End Sub)
        Finally
            Directory.Delete(folder, True)
        End Try
    End Sub

    <Fact>
    Public Sub ABundledFileThatCannotBeStartedFallsBackToItsWebPage()
        Dim folder As String = NewFolder()
        Try
            File.WriteAllText(Path.Combine(folder, "LICENSE"), "MIT License")
            WithSeams(folder,
                Sub(launched, files)
                    AboutResources.LaunchFile = Sub(path) Throw New InvalidOperationException("no editor")
                    Assert.Equal(ProductLinks.LicenseOnlineUrl, AboutResources.Open(ProductLinks.Url(ProductLinks.License, "en"), "en"))
                    Assert.Equal({ProductLinks.LicenseOnlineUrl}, launched.ToArray())
                End Sub)
        Finally
            Directory.Delete(folder, True)
        End Try
    End Sub

    <Fact>
    Public Sub AnyOtherAddressIsHandedToWindowsAsItIs()
        WithSeams(Path.GetTempPath(),
            Sub(launched, files)
                Assert.Equal("https://example.org/x", AboutResources.Open("https://example.org/x", "de"))
                Dim mail As String = ProductLinks.Url(ProductLinks.Contact, "en")
                Assert.Equal(mail, AboutResources.Open(mail, "en"))
                Assert.Equal({"https://example.org/x", mail}, launched.ToArray())
                Assert.Empty(files)
            End Sub)
    End Sub

    <Fact>
    Public Sub AHelpSurfaceThatIsNotShippedOpensTheTopicsPage()
        WithSeams(Path.GetTempPath(),
            Sub(launched, files)
                Dim opened As String = AboutResources.Open(ProductLinks.HelpScheme & "no-such-surface-zz", "ru")
                Assert.Equal(ProductLinks.HelpOnline("ru"), opened)
                Assert.Equal({ProductLinks.HelpOnline("ru")}, launched.ToArray())
            End Sub)
    End Sub

    <Fact>
    Public Sub NothingIsStartedForAnEmptyAddressOrAnUnknownBundledName()
        Dim folder As String = NewFolder()
        Try
            WithSeams(folder,
                Sub(launched, files)
                    Assert.Equal("", AboutResources.Open("", "en"))
                    Assert.Equal("", AboutResources.Open(ProductLinks.LocalScheme & "NO-SUCH-FILE.txt", "en"))
                    Assert.Empty(launched)
                    Assert.Empty(files)
                End Sub)
        Finally
            Directory.Delete(folder, True)
        End Try
    End Sub

    <Fact>
    Public Sub LocateAnswersEmptyForAMissingNameAndTheFullPathForAPresentOne()
        Dim folder As String = NewFolder()
        Try
            File.WriteAllText(Path.Combine(folder, "LICENSE"), "x")
            Assert.Equal("", AboutResources.Locate("", folder))
            Assert.Equal("", AboutResources.Locate("NO-SUCH-FILE.txt", folder))
            Assert.Equal(Path.GetFullPath(Path.Combine(folder, "LICENSE")), AboutResources.Locate("LICENSE", folder))
        Finally
            Directory.Delete(folder, True)
        End Try
    End Sub

    <Fact>
    Public Sub TheManualAddressIsTheWebPageTheReaderCanOpenByHand()
        Assert.Equal(ProductLinks.LicenseOnlineUrl, AboutResources.ManualAddress(ProductLinks.Url(ProductLinks.License, "en"), "en"))
        Assert.Equal(ProductLinks.HelpOnline("uk"), AboutResources.ManualAddress(ProductLinks.Url(ProductLinks.Help, "uk"), "uk"))
        Assert.Equal(ProductLinks.RepositoryUrl, AboutResources.ManualAddress(ProductLinks.Url(ProductLinks.Repository, "en"), "en"))
    End Sub

    ' --- animated wallpaper action row (FMSWIN-1087) -----------------------------------------------------

    <Fact>
    Public Sub TheViewerAboutWallpaperRowUsesTestableDelegatesAndReportsStatus()
        Dim about As String = Source("Ui\Viewer\Pages\AboutPage.vb")
        Dim code As String = CodeOnly(about)
        Assert.Contains("New ActionSetting(""about_wallpaper""", code)
        Assert.Contains("New KitCommand(""about_wallpaper""", code)
        Assert.Contains("AddressOf WallpaperAutostart.IsHostRunning", code)
        Assert.Contains("AddressOf WallpaperAutostart.StartCli", code)
        Assert.Contains("WallpaperAutostart.AboutButtonFlag(", code)
        Assert.Contains("InvokeWallpaper()", code)
        Assert.Contains("c.Session.Notify(", code)
        Assert.DoesNotMatch(NetworkTokens, code)
        Assert.Equal(WallpaperCli.FlagInstall, WallpaperAutostart.AboutButtonFlag(False))
        Assert.Equal(WallpaperCli.FlagSettings, WallpaperAutostart.AboutButtonFlag(True))
        Assert.False(WallpaperAutostart.StartCli(""))
        Assert.False(WallpaperAutostart.StartCli("--not-a-wallpaper-flag"))
    End Sub

    <Fact>
    Public Sub TheViewerAboutWallpaperRowDoesNotProbeHostStateWhileBuilding()
        Dim about As String = Source("Ui\Viewer\Pages\AboutPage.vb")
        Dim rowBody As String = MethodBody(about, "Private Shared Function WallpaperRow() As ActionSetting")
        Dim invokeIdx As Integer = rowBody.IndexOf("InvokeWallpaper()", StringComparison.Ordinal)
        Dim commandLambdaIdx As Integer = rowBody.IndexOf("Function(c)", StringComparison.Ordinal)
        Assert.True(commandLambdaIdx >= 0 AndAlso invokeIdx > commandLambdaIdx, "InvokeWallpaper must run only inside the command click handler")
        Assert.DoesNotContain("IsWallpaperRunning", rowBody)
        Assert.DoesNotContain("LaunchWallpaper", rowBody)
    End Sub

    ' --- Windows Defender exclusion action row (FMSWIN-1178) ---------------------------------------------

    Private Shared Sub WithDefenderSeams(body As Action)
        Dim oldBase As Func(Of String) = DefenderExclusion.ResolveBaseDirectory
        Dim oldDir As Func(Of String, Boolean) = DefenderExclusion.DirectoryExists
        Dim oldFile As Func(Of String, Boolean) = DefenderExclusion.FileExists
        Dim oldPs As Func(Of String) = DefenderExclusion.ResolvePowerShellPath
        Dim oldRun As Func(Of String, String, Integer) = DefenderExclusion.RunElevatedProcess
        Try
            body()
        Finally
            DefenderExclusion.ResolveBaseDirectory = oldBase
            DefenderExclusion.DirectoryExists = oldDir
            DefenderExclusion.FileExists = oldFile
            DefenderExclusion.ResolvePowerShellPath = oldPs
            DefenderExclusion.RunElevatedProcess = oldRun
        End Try
    End Sub

    <Fact>
    Public Sub DefenderExclusionNormalizesValidFolderAndRejectsUnsafePaths()
        Assert.Equal("C:\Program Files\FastMediaSorter", DefenderExclusion.NormalizeProgramFolder("C:\Program Files\FastMediaSorter\"))
        Assert.Equal("C:\Apps\O'Brien's Tools", DefenderExclusion.NormalizeProgramFolder("  C:\Apps\O'Brien's Tools\\  "))
        Assert.Equal("", DefenderExclusion.NormalizeProgramFolder(""))
        Assert.Equal("", DefenderExclusion.NormalizeProgramFolder("relative\folder"))
        Assert.Equal("", DefenderExclusion.NormalizeProgramFolder("C:\"))
        Assert.Equal("", DefenderExclusion.NormalizeProgramFolder("C:"))
        Assert.Equal("", DefenderExclusion.NormalizeProgramFolder("\\server\share"))
        Assert.Equal("", DefenderExclusion.NormalizeProgramFolder("C:\Apps\Bad""Quote"))
        Assert.Equal("", DefenderExclusion.NormalizeProgramFolder("C:\Apps\Bad" & vbLf & "Line"))
    End Sub

    <Fact>
    Public Sub DefenderExclusionEscapesSingleQuotesInPowerShellArguments()
        Dim args As String = DefenderExclusion.BuildPowerShellArguments("C:\Apps\O'Brien & Co\FMS\")
        Assert.Equal("-NoProfile -NonInteractive -WindowStyle Hidden -Command ""Add-MpPreference -ExclusionPath 'C:\Apps\O''Brien & Co\FMS' -ErrorAction Stop""", args)
        Assert.Throws(Of ArgumentException)(Function() DefenderExclusion.BuildPowerShellArguments("C:\"))

        For Each code As Integer In New Integer() {&H2018, &H2019, &H201A, &H201B}
            Dim quote As String = ChrW(code).ToString()
            Assert.Contains("'C:\Apps\a" & quote & quote & "b'", DefenderExclusion.BuildPowerShellArguments("C:\Apps\a" & quote & "b"))
        Next
        Assert.Equal("", DefenderExclusion.NormalizeProgramFolder("\Apps\NoDrive"))
    End Sub

    <Fact>
    Public Sub DefenderExclusionHandlesAddedCancelledMissingPowerShellInvalidFolderAndFailure()
        WithDefenderSeams(
            Sub()
                Dim capturedExe As String = ""
                Dim capturedArgs As String = ""
                DefenderExclusion.DirectoryExists = Function(p) True
                DefenderExclusion.FileExists = Function(p) True
                DefenderExclusion.ResolvePowerShellPath = Function() "C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe"
                DefenderExclusion.RunElevatedProcess = Function(exe, args)
                                                           capturedExe = exe
                                                           capturedArgs = args
                                                           Return 0
                                                       End Function

                Dim okResult As DefenderExclusionResult = DefenderExclusion.AddFolder("C:\Apps\FastMediaSorter\")
                Assert.Equal(DefenderExclusionOutcome.Added, okResult.Outcome)
                Assert.Equal("C:\Apps\FastMediaSorter", okResult.FolderPath)
                Assert.Equal("C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe", capturedExe)
                Assert.Contains("Add-MpPreference -ExclusionPath 'C:\Apps\FastMediaSorter' -ErrorAction Stop", capturedArgs)
                Assert.Equal(CommandResult.ToneOk, okResult.ToCommandResult().Tone)

                DefenderExclusion.RunElevatedProcess = Function(exe, args)
                                                           Throw New System.ComponentModel.Win32Exception(1223)
                                                       End Function
                Dim cancelled As DefenderExclusionResult = DefenderExclusion.AddFolder("C:\Apps\FastMediaSorter")
                Assert.Equal(DefenderExclusionOutcome.Cancelled, cancelled.Outcome)
                Assert.Equal(CommandResult.ToneWarning, cancelled.ToCommandResult().Tone)

                DefenderExclusion.RunElevatedProcess = Function(exe, args) 1
                Dim failed As DefenderExclusionResult = DefenderExclusion.AddFolder("C:\Apps\FastMediaSorter")
                Assert.Equal(DefenderExclusionOutcome.Failed, failed.Outcome)
                Assert.Equal(1, failed.ExitCode)
                Assert.Equal(CommandResult.ToneWarning, failed.ToCommandResult().Tone)

                DefenderExclusion.FileExists = Function(p) False
                Dim noPs As DefenderExclusionResult = DefenderExclusion.AddFolder("C:\Apps\FastMediaSorter")
                Assert.Equal(DefenderExclusionOutcome.PowerShellMissing, noPs.Outcome)
                Assert.Equal(CommandResult.ToneWarning, noPs.ToCommandResult().Tone)

                DefenderExclusion.FileExists = Function(p) True
                DefenderExclusion.DirectoryExists = Function(p) False
                Dim missingDir As DefenderExclusionResult = DefenderExclusion.AddFolder("C:\Apps\FastMediaSorter")
                Assert.Equal(DefenderExclusionOutcome.InvalidFolder, missingDir.Outcome)
            End Sub)
    End Sub

    <Fact>
    Public Sub TheViewerAboutDefenderExclusionRowUsesTestableDelegatesAndDoesNotProbeOnBuild()
        Dim about As String = Source("Ui\Viewer\Pages\AboutPage.vb")
        Dim code As String = CodeOnly(about)
        Assert.Contains("New ActionSetting(""support_defender_exclusion""", code)
        Assert.Contains("New KitCommand(""support_defender_exclusion""", code)
        Assert.Contains("AddressOf DefenderExclusion.CurrentProgramFolder", code)
        Assert.Contains("AddressOf DefenderExclusion.AddCurrentProgramFolder", code)
        Assert.Contains("DefenderExclusionQuestion(", code)
        Assert.Contains("RunDefenderExclusion(", code)
        Assert.DoesNotMatch(NetworkTokens, code)

        Dim rowBody As String = MethodBody(about, "Private Shared Function DefenderExclusionRow() As ActionSetting")
        Dim confirmIdx As Integer = rowBody.IndexOf(".Confirm = Function(c)", StringComparison.Ordinal)
        Dim resolveIdx As Integer = rowBody.IndexOf("ResolveDefenderFolder.Invoke()", StringComparison.Ordinal)
        Assert.True(confirmIdx >= 0 AndAlso resolveIdx > confirmIdx, "ResolveDefenderFolder must run only inside the Confirm click lambda")
        Assert.DoesNotContain("AddDefenderExclusion", rowBody)
    End Sub

End Class
#End If
