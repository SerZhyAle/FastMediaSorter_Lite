Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.IO
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>Where the old windows take over from the new ones, and when the FileDO part is present
''' (ticket FMSWIN-0466).</summary>
Public Class OldWindowRoutesTests

    <Theory>
    <InlineData("exchange-publishing", SettingsDestination.Manager, "exchange-account", "publishing", "")>
    <InlineData("exchange-clipboard", SettingsDestination.Manager, "exchange-account", "clipboard", "")>
    <InlineData("external-control", SettingsDestination.Manager, "exchange-account", "external-control", "")>
    <InlineData("drive", SettingsDestination.Manager, "drive", "", "")>
    <InlineData("remote-exchange", SettingsDestination.RemoteExchange, "remote-exchange", "", "")>
    <InlineData("exchange-network", SettingsDestination.ExchangeServer, "exchange", "", "exchangeServiceTitle")>
    <InlineData("exchange-remote-admin", SettingsDestination.ExchangeServer, "exchange", "remote-admin", "")>
    <InlineData("exchange-devices", SettingsDestination.ExchangeServer, "exchange", "", "")>
    <InlineData("", SettingsDestination.ExchangeServer, "exchange", "", "")>
    Public Sub A_page_not_written_yet_maps_to_a_page_the_old_window_owns(pageId As String, destination As SettingsDestination,
                                                                         page As String, groupId As String, rowName As String)
        Dim route = OldWindowRoutes.SettingsFor(pageId)

        Assert.Equal(destination, route.Destination)
        Assert.Equal(page, route.Page)
        Assert.Equal(groupId, route.Group)
        Assert.Equal(rowName, route.Row)
        Assert.True(SettingsRoutes.Owns(route.Destination, route.Page))
    End Sub

    <Fact>
    Public Sub FileDo_is_present_when_either_of_its_programs_is_found()
        Dim nothingFound As Func(Of String) = Function() Nothing

        Assert.True(ManagerInstalledParts.FileDoInstalled(Function() "C:\tools\filedo.exe", nothingFound))
        Assert.True(ManagerInstalledParts.FileDoInstalled(nothingFound, Function() "C:\tools\filedo_win.exe"))
        Assert.False(ManagerInstalledParts.FileDoInstalled(nothingFound, Function() ""))
        Assert.False(ManagerInstalledParts.FileDoInstalled(Function() As String
                                                               Throw New IOException("unreadable")
                                                           End Function, nothingFound))
    End Sub

End Class
