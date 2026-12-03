Option Strict On
Option Explicit On

Imports System
Imports System.IO
Imports System.Text.RegularExpressions
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>FMSWIN-0521: cold-start and WM_COPYDATA routing for the Exchange Server window wake intent.</summary>
Public Class ExchangeLauncherTests

    Private Shared Function AllInstalledFacts() As LandingFacts
        Dim facts As New LandingFacts With {.LocalServer = True}
        For Each part As String In {ShareLanding.PartSharing, ShareLanding.PartFileDo, ShareLanding.PartService,
                                    ShareLanding.PartScheduling, ShareLanding.PartExchangeAccount}
            facts.Installed.Add(part)
        Next
        Return facts
    End Function

    <Fact>
    Public Sub Parse_and_LaunchArguments_recognize_exchange_server_wake_and_flags()
        Dim cmd As CompanionCommand = CompanionCommand.Parse(CompanionCommand.ExchangeCommand)
        Assert.Equal(CompanionCommandKind.ExchangeServer, cmd.Kind)
        Assert.Equal("", cmd.TargetPath)

        For Each arg As String In {CompanionCommand.ExchangeCommand, Program.ExchangeServerFlag, "/exchange-server"}
            Dim plan As LaunchPlan = LaunchArguments.Classify(New String() {arg})
            Assert.True(plan.WindowRequested, arg)
            Assert.True(plan.ExchangeServerRequested, arg)
            Assert.Equal(CompanionCommand.ExchangeCommand, plan.ForwardPayload())
        Next
    End Sub

    <Fact>
    Public Sub CompatiblePayload_gates_exchange_marker_by_MinExchangeWindowVersion()
        Dim older As New Version(ShareActivationPolicy.MinExchangeWindowVersion.Major,
                                 ShareActivationPolicy.MinExchangeWindowVersion.Minor,
                                 ShareActivationPolicy.MinExchangeWindowVersion.Build,
                                 Math.Max(0, ShareActivationPolicy.MinExchangeWindowVersion.Revision - 1))
        Assert.Equal(Program.ShowWindowCommand, Program.CompatiblePayload(CompanionCommand.ExchangeCommand, Nothing))
        Assert.Equal(Program.ShowWindowCommand, Program.CompatiblePayload(CompanionCommand.ExchangeCommand, older))
        Assert.Equal(CompanionCommand.ExchangeCommand, Program.CompatiblePayload(CompanionCommand.ExchangeCommand, ShareActivationPolicy.MinExchangeWindowVersion))
        Assert.True(ShareActivationPolicy.IsExchangeWindowCapable(ShareActivationPolicy.MinExchangeWindowVersion))
        Assert.False(ShareActivationPolicy.IsExchangeWindowCapable(older))
    End Sub

    <Fact>
    Public Sub ShareLanding_routes_exchange_marker_and_cold_start_to_W3()
        Dim coldReq As LandingRequest = ShareLanding.ColdStartRequest(New LaunchPlan With {.WindowRequested = True, .ExchangeServerRequested = True})
        Assert.Equal(LandingIntent.Exchange, coldReq.Intent)
        Assert.Equal(LandingSource.ColdStart, coldReq.Source)

        Dim markerReq As LandingRequest = ShareLanding.FromCompanionCommand(CompanionCommand.Parse(CompanionCommand.ExchangeCommand))
        Assert.Equal(LandingIntent.Exchange, markerReq.Intent)
        Assert.Equal(LandingSource.Marker, markerReq.Source)

        Dim landing As Landing = ShareLanding.Resolve(coldReq, AllInstalledFacts())
        Assert.Equal(LandingWindow.W3, landing.Window)
        Assert.Equal("exchange", landing.NodeId)
    End Sub

    <Fact>
    Public Sub Viewer_launcher_marker_matches_Companion_constant()
        Dim dir As New DirectoryInfo(AppContext.BaseDirectory)
        While dir IsNot Nothing AndAlso Not File.Exists(Path.Combine(dir.FullName, "src", "Main_Form.ShareLauncher.vb"))
            dir = dir.Parent
        End While
        Assert.NotNull(dir)
        Dim launcher As String = File.ReadAllText(Path.Combine(dir.FullName, "src", "Main_Form.ShareLauncher.vb"))
        Dim m As Match = Regex.Match(launcher, "CompanionExchangeCommand As String = ""([^""]+)""")
        Assert.True(m.Success)
        Assert.Equal(CompanionCommand.ExchangeCommand, m.Groups(1).Value)
    End Sub

End Class
