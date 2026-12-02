Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Reflection
Imports System.Windows.Forms
Imports FastMediaSorterCompanion
Imports Xunit

<Collection(UiLanguageCollection.Name)>
Public Class SettingsDestinationTests
    Private Const Flags As BindingFlags = BindingFlags.NonPublic Or BindingFlags.Instance

    <Theory>
    <InlineData("network", SettingsDestination.Manager)>
    <InlineData("hosting", SettingsDestination.Manager)>
    <InlineData("exchange", SettingsDestination.ExchangeServer)>
    <InlineData("remote-exchange", SettingsDestination.RemoteExchange)>
    <InlineData("exchange-account", SettingsDestination.Manager)>
    <InlineData("scheduled", SettingsDestination.Manager)>
    <InlineData("", SettingsDestination.Manager)>
    Public Sub Legacy_routes_keep_client_and_schedule_independent(page As String, destination As SettingsDestination)
        Assert.Equal(destination, SettingsRoutes.Destination(page))
    End Sub

    <Fact>
    Public Sub Installed_components_are_independent_and_manager_is_always_available()
        Assert.True(SettingsRoutes.Available(SettingsDestination.Manager, False))
        Assert.True(SettingsRoutes.Available(SettingsDestination.Manager, True))
        Assert.False(SettingsRoutes.Available(SettingsDestination.ExchangeServer, False))
        Assert.True(SettingsRoutes.Available(SettingsDestination.ExchangeServer, True))
        ' Two windows own pages (253 R-1) and a third exists while its gate is open (L0278): three records, three sets of bounds.
        Assert.Equal(3, [Enum].GetValues(Of SettingsDestination)().Length)
        Assert.Equal(3, [Enum].GetValues(Of SettingsDestination)().Select(Function(d) SettingsRoutes.ContextKey(d)).Distinct().Count())
        Assert.Equal(3, [Enum].GetValues(Of SettingsDestination)().Select(Function(d) SettingsRoutes.BoundsKey(d)).Distinct().Count())
    End Sub

    ''' <summary>The remote administration window follows its own gate and nothing else: a PC that administers a server elsewhere
    ''' has no local server component, and a machine with one gets no remote window while the gate is shut (L0278 5.1, Q278-13).</summary>
    <Fact>
    Public Sub The_remote_window_follows_its_gate_and_not_the_local_component()
        Dim expected = ExchangeRemoteAdminFeatures.IsEnabled()
        Assert.Equal(expected, SettingsRoutes.Available(SettingsDestination.RemoteExchange, False))
        Assert.Equal(expected, SettingsRoutes.Available(SettingsDestination.RemoteExchange, True))
        Assert.Equal(expected, SettingsRoutes.PageAvailable("remote-exchange", False, False))
        Assert.Equal("Share_RemoteExchangeSettingsContext", SettingsRoutes.ContextKey(SettingsDestination.RemoteExchange))
        Assert.Equal("Share_RemoteExchangeSettingsBounds", SettingsRoutes.BoundsKey(SettingsDestination.RemoteExchange))
    End Sub

    ''' <summary>A page is available by the component that owns it, not by the window that holds it (253 R-4): the SFTP pages
    ''' need the worker payload, the exchange page the local exchange server, the exchange account neither.</summary>
    <Theory>
    <InlineData("network", True, False, True)>
    <InlineData("hosting", True, False, True)>
    <InlineData("network", False, True, False)>
    <InlineData("hosting", False, True, False)>
    <InlineData("exchange", True, False, False)>
    <InlineData("exchange", False, True, True)>
    <InlineData("exchange-account", False, False, True)>
    <InlineData("scheduled", False, False, True)>
    <InlineData("startup", False, False, True)>
    <InlineData("", False, False, True)>
    Public Sub A_page_is_available_by_the_component_that_owns_it(page As String, sftp As Boolean, exchange As Boolean, expected As Boolean)
        Assert.Equal(expected, SettingsRoutes.PageAvailable(page, sftp, exchange))
    End Sub

    <Fact>
    Public Sub Only_the_two_sftp_pages_are_sftp_pages()
        Assert.True(SettingsRoutes.IsSftpPage("network"))
        Assert.True(SettingsRoutes.IsSftpPage("hosting"))
        For Each page In {"startup", "exchange", "scheduled", "exchange-account", "help", ""}
            Assert.False(SettingsRoutes.IsSftpPage(page), page)
        Next
    End Sub

    <Fact>
    Public Sub Omitted_scheduling_does_not_remove_the_client_or_installed_sharing()
        Assert.False(SettingsRoutes.PageAvailable("scheduled", True, False, schedulingInstalled:=False))
        Assert.True(SettingsRoutes.PageAvailable("network", True, False, schedulingInstalled:=False))
        Assert.True(SettingsRoutes.PageAvailable("exchange-account", False, False, schedulingInstalled:=False))
        Assert.True(SettingsRoutes.PageAvailable("scheduled", False, False, schedulingInstalled:=True))
    End Sub

    ''' <summary>The tray has one entry for the manager settings and one for the exchange server (253 R-6); the SFTP window and its
    ''' route are gone from the code, not hidden.</summary>
    <Fact>
    Public Sub The_tray_menu_has_one_manager_settings_entry_and_the_sftp_destination_is_gone()
        Dim tray = ExchangeTestSupport.CodeOnly(ExchangeTestSupport.ReadSource("TrayContext.vb"))
        Assert.DoesNotContain("SettingsDestination.Sftp", tray)
        Assert.DoesNotContain("Настройки общего доступа SFTP", tray)
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(tray, "ToolStripMenuItem\(Localization\.T\(""Настройки менеджера""\)\)").Cast(Of Object)())
        ' The exchange server landing opens the kit W3 window by default (FMSWIN-0474).
        Assert.Contains("ShowExchangeServerKit(landing.NodeId)", tray)
        Assert.Equal(SettingsDestination.ExchangeServer, OldWindowRoutes.SettingsFor("exchange").Destination)
        Assert.DoesNotContain("Sftp", [Enum].GetNames(GetType(SettingsDestination)))
    End Sub

End Class
