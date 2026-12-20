Option Strict On

Imports System.IO
Imports Xunit

''' <summary>
''' The service-mode row of the scheduled page (ticket FMSWIN-0931, spec 222 7.7): the status-to-row mapping, which copy
''' an uninstaller may strip of its service, and the Store manifest that declares none. No test asks the system.
''' </summary>
Public Class ScheduledServiceRowTests

    <Theory>
    <InlineData(ScheduledServicePageState.Gone, "Off")>
    <InlineData(ScheduledServicePageState.Running, "Running")>
    <InlineData(ScheduledServicePageState.Starting, "Starting")>
    <InlineData(ScheduledServicePageState.Stopped, "Stopped")>
    <InlineData(ScheduledServicePageState.Stopping, "Stopped")>
    <InlineData(ScheduledServicePageState.CannotLogOn, "PasswordOutOfDate")>
    <InlineData(ScheduledServicePageState.OtherProgram, "OtherProgram")>
    <InlineData(ScheduledServicePageState.Unknown, "Unreadable")>
    Public Sub StateMapsToRow(state As ScheduledServicePageState, expected As String)
        Assert.Equal(expected, ScheduledPage.ServiceRowKind(True, False, True, state).ToString())
    End Sub

    <Fact>
    Public Sub OnlyAnOfferingX64HostShowsTheRow_AndAStoreCopyHasNoSwitch()
        Dim running = ScheduledServicePageState.Running
        Assert.Equal(ScheduledServiceRowKind.Hidden, ScheduledPage.ServiceRowKind(False, False, True, running))
        Assert.Equal(ScheduledServiceRowKind.Hidden, ScheduledPage.ServiceRowKind(True, False, False, running))
        Assert.Equal(ScheduledServiceRowKind.StoreCopy, ScheduledPage.ServiceRowKind(True, True, True, running))
        Assert.False(ScheduledPage.ServiceCanBeRemoved(ScheduledServiceRowKind.StoreCopy))
        Assert.False(ScheduledPage.ServiceCanBeRemoved(ScheduledServiceRowKind.OtherProgram))
        Assert.False(ScheduledPage.ServiceCanBeRemoved(ScheduledServiceRowKind.Off))
        Assert.True(ScheduledPage.ServiceCanBeRemoved(ScheduledServiceRowKind.PasswordOutOfDate))
    End Sub

    <Fact>
    Public Sub UninstallTakesOnlyTheServiceThisCopyRegistered()
        Const exe As String = "C:\Apps\FMS\FastMediaSorterCompanion.exe"
        Assert.True(ScheduledServiceRegistration.RegisteredByCopy("fms", exe.ToUpperInvariant(), "fms", exe))
        Assert.False(ScheduledServiceRegistration.RegisteredByCopy("cyrflip", exe, "fms", exe))
        Assert.False(ScheduledServiceRegistration.RegisteredByCopy("fms", "D:\Portable\FastMediaSorterCompanion.exe", "fms", exe))
        Assert.False(ScheduledServiceRegistration.RegisteredByCopy("fms", "", "fms", exe))
    End Sub

    <Fact>
    Public Sub StoreManifestDeclaresNoService()
        Dim text = File.ReadAllText(Path.Combine(ExchangeTestSupport.RepoRoot(), "publishing", "msix", "AppxManifest.xml"))
        Assert.DoesNotContain("windows.service", text, StringComparison.OrdinalIgnoreCase)
    End Sub
End Class
