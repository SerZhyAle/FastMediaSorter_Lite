#If Not NETFRAMEWORK Then
Option Strict On

Imports System.IO
Imports System.Linq
Imports System.Text.RegularExpressions
Imports Xunit

''' <summary>
''' The packaging of the Media Exchange Server (specification 133, ticket 141), read from the
''' files that ship: the packagers, release.yml, both Inno scripts, the MSIX builder and the
''' notices. The shipping gate is the point - nothing from the exchange module may reach a
''' RELEASED package before rung 2 freezes the wire - so the tests hold both halves of it: the
''' gate is shut, and with it shut nothing of the component is compiled or staged. Net10 only:
''' these read repository files, and the runtime they run under changes nothing.
''' </summary>
Public Class ExchangePackagingTests

    ' --- the gate ------------------------------------------------------------------------

    <Fact>
    Public Sub TheShippingGateIsShutInTheReleaseWorkflow()
        ' Owner rule (133 section 8): shut until rung 2 freezes the wire. Flipping it is a deliberate
        ' act - this assertion is changed in the same commit, never worked around.
        Dim yml As String = ReadText(".github", "workflows", "release.yml")
        Assert.Matches("(?m)^\s{0,2}INCLUDE_EXCHANGE:\s*'false'\s*(#.*)?$", yml)
        Assert.DoesNotMatch("(?m)^\s*INCLUDE_EXCHANGE:\s*'true'", yml)
    End Sub

    <Fact>
    Public Sub EveryPackagerHasTheGateSwitchOffByDefault()
        ' build.ps1 is not a packager of the release: it carries the exchange server by default (see below).
        For Each rel As String() In {
                New String() {"scripts", "Build-Installer.ps1"},
                New String() {"scripts", "Build-ServerInstaller.ps1"},
                New String() {"scripts", "Build-OfflineRelease.ps1"}}
            Dim text As String = ReadText(rel)
            Assert.True(Regex.IsMatch(text, "\[switch\]\$IncludeExchange\b"),
                        $"{String.Join("/", rel)} has no [switch]$IncludeExchange (a switch is off unless given)")
        Next
    End Sub

    <Fact>
    Public Sub WithTheGateShutIsccGetsNoExchangeAndTheStageIsProvenEmptyOfIt()
        For Each name As String In {"Build-Installer.ps1", "Build-ServerInstaller.ps1", "Build-OfflineRelease.ps1"}
            Dim text As String = ReadText("scripts", name)
            Assert.Contains("/DNoExchange", text)
            Assert.Contains("Stage-ExchangePayload.ps1", text)
            Assert.Contains("-IncludeExchange", text)
        Next
        ' The wildcard copies of bin\Release never carry the tree by luck, gate or no gate.
        ' The standalone installer delegates the copy filter to the shared selection function.
        Assert.Contains("Test-InstallerStageFile -RelativePath $relative", ReadText("scripts", "Build-Installer.ps1"))
        Assert.Contains("'exchange\*'", ReadText("scripts", "lib", "InstallerPayloadSelection.ps1"))
        Assert.Contains("Test-InstallerStageFile -RelativePath $relative", ReadText("scripts", "Build-OfflineRelease.ps1"))
        Assert.Contains("exchange\*", ReadText(".github", "workflows", "release.yml"))
    End Sub

    <Fact>
    Public Sub TheServerViewerComponentNeverCarriesTheExchangeTree()
        ' The Server .iss installs viewer\* with the viewer component alone. A User stage built with -IncludeExchange holds
        ' exchange\, so without this exclusion ticking only "viewer" would write the exchange tree past its own component.
        ' Since L0307 the exclusion is the component map: the exchange row claims the exchange\ tree, the viewer row takes
        ' only what no other row claims, and the Server staging copies nothing but the viewer and its offline support.
        Assert.Matches("""id"":\s*""exchange""[^}]*""stage"":\s*\[\s*""exchange""\s*\]", ReadText("scripts", "installer-components.json"))
        Assert.Contains("[string]$_.id -ne 'viewer'", ReadText("scripts", "lib", "InstallerPayloadSelection.ps1"))
        Assert.Contains("$capability.server.component -ne 'viewer' -and $root -ne [string]$map.serverSupportRoot", ReadText("scripts", "Stage-ServerViewerPayload.ps1"))
    End Sub

    <Fact>
    Public Sub TheRootBuildIncludesTheExchangeServerUnlessToldNotTo()
        ' A local build carries the exchange server by default; -SkipExchange is the only way out, and a
        ' machine without a 64-bit Go stops rather than packaging setups without it. This is NOT the
        ' shipping gate - release.yml and Build-OfflineRelease.ps1 are held shut by the tests above.
        Dim text As String = ReadText("build.ps1")
        Assert.Contains("$IncludeExchange = -not $SkipExchange", text)
        Assert.DoesNotMatch("\[switch\]\$IncludeExchange\b", text)
        Assert.Contains("$installerArgs.IncludeExchange", text)
        Assert.Contains("$serverArgs.IncludeExchange", text)
        Assert.Contains("build without the exchange server with -SkipExchange", text)
    End Sub

    <Fact>
    Public Sub TheWorkflowGatesGoAndPinsTheActionToACommit()
        Dim yml As String = ReadText(".github", "workflows", "release.yml")
        Dim m As Match = Regex.Match(yml, "uses:\s*actions/setup-go@([^\s#]+)")
        Assert.True(m.Success, "release.yml has no actions/setup-go step")
        Assert.Matches("^[0-9a-f]{40}$", m.Groups(1).Value)   ' a commit SHA, never a tag (ticket 109 section 3)
        Assert.Contains("go-version-file: exchange-server/go.mod", yml)
        Assert.Contains("go test ./...", yml)
        Assert.Contains("exchange-server\build.ps1", yml)
        ' Every Go step is behind the gate.
        Assert.Equal(2, Regex.Matches(yml, "if:\s*env\.INCLUDE_EXCHANGE == 'true'").Count)
    End Sub

    ' --- the stage tree ------------------------------------------------------------------

    <Fact>
    Public Sub TheStagedTreeIsExactlyTheFiveFilesOfThePackageContract()
        Dim text As String = ReadText("scripts", "Stage-ExchangePayload.ps1")
        For Each name As String In {"fms-exchange-server.exe", "enable-exchange-server.ps1", "install-exchange-service.ps1", "README.txt"}
            Assert.Contains(name, text)
        Next
        Assert.Contains(".sha256", text)
        Assert.Contains("throw", text)   ' a missing file stops the build; nothing is skipped quietly
    End Sub

    ' --- both installers -----------------------------------------------------------------

    <Fact>
    Public Sub TheCoreWildcardNeverInstallsTheExchangeTree()
        ' Trap 1 (R3): the exclusion is NOT governed by the gate - it must be on the core line itself,
        ' outside any #ifndef NoExchange, so the unchecked component can never be written by core.
        Dim lines As String() = ReadText("publishing", "installer", "FastMediaSorter.iss").Split(vbLf(0))
        Dim coreLine As String = lines.Single(Function(l) l.StartsWith("Source: ""{#SourceDir}\*""", StringComparison.Ordinal))
        Assert.Contains("exchange\*", coreLine)
        Assert.Contains("Components: core", coreLine)
    End Sub

    <Fact>
    Public Sub TheUserComponentHasNoTypesSoEvenFullLeavesItOff()
        Dim iss As String = ReadText("publishing", "installer", "FastMediaSorter.iss")
        Dim comp As String = ComponentLine(iss, "share\exchange")
        Assert.DoesNotContain("Types:", comp)           ' no Types: unchecked even in `full`, which silent winget installs take
        Assert.Contains("dontinheritcheck", comp)
        Assert.Contains("MinVersion: 10.0.14393", comp)
        AssertInsideNoExchangeGuard(iss, "Name: ""share\exchange""")
    End Sub

    <Fact>
    Public Sub TheUserExchangeComponentIsAChildOfShareSoItNeverInstallsWithoutTheShareManager()
        ' Specification 251 T-1: the exchange server is started by the Share Manager, so the User installer
        ' offers it as share\exchange. Inno Setup then ticks `share` with it, also for /COMPONENTS=..share\exchange.
        ' A flat `exchange` component would put the tree on a machine that has no Share Manager.
        Dim iss As String = ReadText("publishing", "installer", "FastMediaSorter.iss")
        Assert.DoesNotMatch("(?m)^Name: ""exchange"";", iss)
        Dim lines As String() = iss.Split(vbLf(0))
        Dim share As Integer = Array.FindIndex(lines, Function(l) l.StartsWith("Name: ""share"";", StringComparison.Ordinal))
        Dim child As Integer = Array.FindIndex(lines, Function(l) l.StartsWith("Name: ""share\exchange"";", StringComparison.Ordinal))
        Assert.True(share >= 0 AndAlso child > share, "the child component must be declared after its parent")
        ' Its payload belongs to that component and to no other.
        Dim src As String = lines.Single(Function(l) l.StartsWith("Source: ""{#SourceDir}\exchange\*""", StringComparison.Ordinal))
        Assert.Contains("Components: share\exchange", src)
    End Sub

    <Fact>
    Public Sub TheServerComponentHasNoTypesAndTheServiceTaskIsUnchecked()
        Dim iss As String = ReadText("publishing", "installer", "FastMediaSorterServer.iss")
        Assert.DoesNotContain("Types:", ComponentLine(iss, "exchange"))
        Dim task As String = iss.Split(vbLf(0)).Single(Function(l) l.StartsWith("Name: ""exchangeservice""", StringComparison.Ordinal))
        Assert.Contains("Components: exchange", task)
        Assert.Contains("Flags: unchecked", task)
        AssertInsideNoExchangeGuard(iss, "Name: ""exchangeservice""")
        AssertInsideNoExchangeGuard(iss, "Name: ""exchange""")
    End Sub

    <Fact>
    Public Sub TheComponentFilesMessagesAndUninstallCodeCompileOutWithTheGateShut()
        For Each name As String In {"FastMediaSorter.iss", "FastMediaSorterServer.iss"}
            Dim iss As String = ReadText("publishing", "installer", name)
            AssertInsideNoExchangeGuard(iss, "Source: ""{#SourceDir}\exchange\*""")
            AssertInsideNoExchangeGuard(iss, "english.CompExchange=")
            AssertInsideNoExchangeGuard(iss, "russian.CompExchange=")
            AssertInsideNoExchangeGuard(iss, "ukrainian.CompExchange=")
            AssertInsideNoExchangeGuard(iss, "Type: filesandordirs; Name: ""{app}\exchange""")
            ' The component skips no missing source: a setup that claims it carries it.
            Dim src As String = iss.Split(vbLf(0)).Single(Function(l) l.StartsWith("Source: ""{#SourceDir}\exchange\*""", StringComparison.Ordinal))
            Assert.DoesNotContain("skipifsourcedoesntexist", src)
            ' The name comes from the define, never a literal in a message, and the stop mechanism is never AppMutex.
            Assert.Contains("#define ExchangeServerName ""Media Exchange Server""", iss)
            Assert.DoesNotMatch("(?mi)^AppMutex=.*Exchange", iss)
        Next
    End Sub

    <Fact>
    Public Sub UninstallRemovesTheRuleByProgramPathAndNeverByName()
        Dim user As String = ReadText("publishing", "installer", "FastMediaSorter.iss")
        Assert.Contains("RemoveExchangeFirewallRule;", user)
        Assert.Contains("name=all program=", user)
        Dim server As String = ReadText("publishing", "installer", "FastMediaSorterServer.iss")
        Assert.Contains("RemoveExchangeServiceAndRule;", server)
        Assert.Contains("'remove'", server)                 ' the service helper's remove verb; the data directory is kept
        Assert.DoesNotContain("DelTree", server.Substring(server.IndexOf("procedure RemoveExchangeServiceAndRule", StringComparison.Ordinal)))
    End Sub

    <Fact>
    Public Sub TheServiceIsRegisteredOnlyForTheTickedTaskOrRepairedWhenItExists()
        Dim server As String = ReadText("publishing", "installer", "FastMediaSorterServer.iss")
        Dim start As Integer = server.IndexOf("procedure ApplyExchangeService", StringComparison.Ordinal)
        Assert.True(start > 0)
        Dim body As String = server.Substring(start, server.IndexOf("procedure RemoveExchangeServiceAndRule", start, StringComparison.Ordinal) - start)
        Assert.Contains("RunExchangeHelper('repair'", body)
        Assert.Contains("WizardIsTaskSelected('exchangeservice')", body)
        Assert.Contains("RunExchangeHelper('install'", body)
        Assert.Contains("RunExchangeHelper('migrate-to-service'", body)
        ' install/migrate sit AFTER the task test: never on an upgrade where the task was not ticked.
        Assert.True(body.IndexOf("WizardIsTaskSelected", StringComparison.Ordinal) < body.IndexOf("RunExchangeHelper('install'", StringComparison.Ordinal))
    End Sub

    <Fact>
    Public Sub TheStopScriptStopsOnlyACopyRunningFromTheInstallationAndNeverAServiceInstance()
        Dim text As String = ReadText("publishing", "installer", "stop-companion.ps1")
        Assert.Contains("fms-exchange-server", text)
        Assert.Contains("FastMediaSorterExchangeServer", text)
        Assert.Contains("'exchange\'", text)
        Assert.Contains("$exchangeServicePid", text)
    End Sub

    <Fact>
    Public Sub GateShutSetupsPreserveRecordedExchangeSelectionInArp()
        For Each name As String In {"FastMediaSorterServer.iss", "FastMediaSorter.iss"}
            Dim iss As String = ReadText("publishing", "installer", name)
            AssertInsideIfdefNoExchangeGuard(iss, "procedure CapturePreviousExchangeSelection;")
            AssertInsideIfdefNoExchangeGuard(iss, "procedure RestorePreviousExchangeSelection;")
            AssertInsideIfdefNoExchangeGuard(iss, "function ExchangeNotIncludedNoticeText: String;")
            AssertInsideIfdefNoExchangeGuard(iss, "CapturePreviousExchangeSelection;")
            AssertInsideIfdefNoExchangeGuard(iss, "RestorePreviousExchangeSelection;")
            Assert.Contains("if CurStep = ssInstall then", iss)
            Assert.Contains("if not WizardSilent then", iss)
            Assert.Contains("CsvListHasToken(", iss)
            Assert.Contains("CsvListEnsureToken(", iss)
        Next

        Dim server As String = ReadText("publishing", "installer", "FastMediaSorterServer.iss")
        Assert.Contains("CsvListEnsureToken(CurrentValue, 'exchange')", server)
        Assert.Contains("CsvListEnsureToken(CurrentValue, 'exchangeservice')", server)
        Dim serverStep As String = server.Substring(server.IndexOf("procedure CurStepChanged(CurStep: TSetupStep);", StringComparison.Ordinal))
        Assert.True(serverStep.IndexOf("CapturePreviousExchangeSelection;", StringComparison.Ordinal) > 0 AndAlso
                    serverStep.IndexOf("CapturePreviousExchangeSelection;", StringComparison.Ordinal) <
                    serverStep.IndexOf("RestorePreviousExchangeSelection;", StringComparison.Ordinal) AndAlso
                    serverStep.IndexOf("RestorePreviousExchangeSelection;", StringComparison.Ordinal) <
                    serverStep.IndexOf("RelaunchShareManagerToTray;", StringComparison.Ordinal),
                    "Server CurStepChanged must capture in ssInstall, restore in ssPostInstall, and do both before relaunching Share Manager")

        Dim user As String = ReadText("publishing", "installer", "FastMediaSorter.iss")
        Assert.Contains("CsvListEnsureToken(CurrentValue, 'share\exchange')", user)
        Assert.Contains("WizardIsComponentSelected('share')", user)
        Assert.Contains("IsAdminInstallMode", user)
        Dim userStep As String = user.Substring(user.IndexOf("procedure CurStepChanged(CurStep: TSetupStep);", StringComparison.Ordinal))
        Assert.True(userStep.IndexOf("CapturePreviousExchangeSelection;", StringComparison.Ordinal) > 0 AndAlso
                    userStep.IndexOf("CapturePreviousExchangeSelection;", StringComparison.Ordinal) <
                    userStep.IndexOf("RestorePreviousExchangeSelection;", StringComparison.Ordinal) AndAlso
                    userStep.IndexOf("RestorePreviousExchangeSelection;", StringComparison.Ordinal) <
                    userStep.IndexOf("RelaunchShareManagerToTray;", StringComparison.Ordinal),
                    "User CurStepChanged must capture in ssInstall, restore in ssPostInstall, and do both before relaunching Share Manager")
    End Sub

    ' --- the Store package ---------------------------------------------------------------

    <Fact>
    Public Sub TheMsixStageNeverCarriesTheExchangeTree()
        Dim text As String = ReadText("publishing", "msix", "build-msix.ps1")
        ' Excluded by name from the bin\Release copy: the exchange tree (FileDO ships in every package since FMSWIN-0975).
        Assert.Contains("@('exchange\')", text)
        ' ..and proven on the stage after the copy, gate or no gate.
        Assert.Contains("Join-Path $Stage 'exchange'", text)
        Assert.Contains("Join-Path $Stage 'filedo\filedo.exe'", text)
        Assert.Contains("fms-exchange-server*", text)
    End Sub

    ' --- notices -------------------------------------------------------------------------

    <Fact>
    Public Sub TheNoticesCreditTheModulesTheBinaryLinks()
        Dim text As String = ReadText("THIRD-PARTY-NOTICES.txt")
        Dim start As Integer = text.IndexOf("Media Exchange Server (fms-exchange-server.exe)", StringComparison.Ordinal)
        Assert.True(start > 0, "THIRD-PARTY-NOTICES.txt has no Media Exchange Server section")
        Dim finish As Integer = text.IndexOf("6. License texts", start, StringComparison.Ordinal)
        Assert.True(finish > start, "the section must come before the license texts")
        Dim section As String = text.Substring(start, finish - start)
        For Each credited As String In {"Go standard library", "golang.org/x/crypto", "golang.org/x/sys"}
            Assert.Contains(credited, section)
        Next
        ' It comes after the worker's section.
        Assert.True(start > text.IndexOf("Folder Share worker (fms-share-worker.exe)", StringComparison.Ordinal))
        ' Every module the notice names is one go.mod actually requires.
        Dim gomod As String = ReadText("exchange-server", "go.mod")
        Assert.Contains("golang.org/x/crypto", gomod)
        Assert.Contains("golang.org/x/sys", gomod)
    End Sub

    ' --- helpers -------------------------------------------------------------------------

    ''' <summary>The [Components] line of a component, found by its name.</summary>
    Private Shared Function ComponentLine(iss As String, name As String) As String
        Return iss.Split(vbLf(0)).Single(Function(l) l.StartsWith("Name: """ & name & """;", StringComparison.Ordinal)).TrimEnd(vbCr(0))
    End Function

    ''' <summary>
    ''' The line starting with <paramref name="prefix"/> sits between a '#ifndef NoExchange' and its
    ''' '#endif' - the guard that compiles it out when the shipping gate is shut.
    ''' </summary>
    Private Shared Sub AssertInsideNoExchangeGuard(iss As String, prefix As String)
        Dim lines As String() = iss.Split(vbLf(0)).Select(Function(l) l.TrimEnd(vbCr(0))).ToArray()
        Dim index As Integer = Array.FindIndex(lines, Function(l) l.StartsWith(prefix, StringComparison.Ordinal))
        Assert.True(index >= 0, $"no line starts with {prefix}")
        Dim depth As Integer = 0
        For i As Integer = 0 To index
            Dim t As String = lines(i).Trim()
            If t.StartsWith("#ifndef NoExchange", StringComparison.Ordinal) Then depth += 1
            If t.StartsWith("#endif", StringComparison.Ordinal) AndAlso depth > 0 Then depth -= 1
        Next
        Assert.True(depth > 0, $"{prefix} is not inside '#ifndef NoExchange'")
    End Sub

    Private Shared Sub AssertInsideIfdefNoExchangeGuard(iss As String, needle As String)
        Dim lines As String() = iss.Split(vbLf(0)).Select(Function(l) l.TrimEnd(vbCr(0))).ToArray()
        Dim index As Integer = Array.FindIndex(lines, Function(l) l.Trim().Equals(needle, StringComparison.Ordinal))
        Assert.True(index >= 0, $"no line equals {needle}")
        Dim ifdefDepth As Integer = 0
        Dim ifndefDepth As Integer = 0
        For i As Integer = 0 To index
            Dim t As String = lines(i).Trim()
            If t.StartsWith("#ifdef NoExchange", StringComparison.Ordinal) Then
                ifdefDepth += 1
            ElseIf t.StartsWith("#ifndef NoExchange", StringComparison.Ordinal) Then
                ifndefDepth += 1
            ElseIf t.StartsWith("#endif", StringComparison.Ordinal) Then
                If ifdefDepth > 0 Then
                    ifdefDepth -= 1
                ElseIf ifndefDepth > 0 Then
                    ifndefDepth -= 1
                End If
            End If
        Next
        Assert.True(ifdefDepth > 0 AndAlso ifndefDepth = 0, $"{needle} must sit inside '#ifdef NoExchange' outside '#ifndef NoExchange'")
    End Sub

    ''' <summary>FMSWIN-1489: "double-click it there" is true only when the installer and the Store package claim the link file.</summary>
    <Fact>
    Public Sub A_double_click_on_a_link_file_opens_the_viewer_after_an_install()
        Dim iss As String = ReadText("publishing", "installer", "FastMediaSorter.iss")
        Assert.Contains("    RegisterImageAssociation('.fmslink', 'FastMediaSorter.fmslink',", iss)
        Assert.Contains("  if CurStep = ssPostInstall then" & vbLf & "    RegisterLinkFileAssociation;", iss.Replace(vbCrLf, vbLf))
        Assert.Contains("  RemoveImageAssociation('.fmslink', 'FastMediaSorter.fmslink');", iss)
        Assert.Contains(">.fmslink</uap:FileType>", ReadText("publishing", "msix", "AppxManifest.xml"))
    End Sub

    Private Shared Function ReadText(ParamArray parts As String()) As String
        Return File.ReadAllText(Path.Combine({RepoRoot()}.Concat(parts).ToArray()))
    End Function

    Private Shared Function RepoRoot() As String
        Dim dir = New DirectoryInfo(AppContext.BaseDirectory)
        While dir IsNot Nothing
            If File.Exists(Path.Combine(dir.FullName, "FastMediaSorter.sln")) Then Return dir.FullName
            dir = dir.Parent
        End While
        Throw New InvalidOperationException("repository root not found above " & AppContext.BaseDirectory)
    End Function

End Class
#End If
