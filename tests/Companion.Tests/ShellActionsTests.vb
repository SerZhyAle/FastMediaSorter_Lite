Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>Pure facts for slice 10-A2 (<see cref="ShellActions"/> and <see cref="IShellSession"/> routing).</summary>
Public Class ShellActionsTests

    Private NotInheritable Class RecordingSession
        Implements IShellSession

        Friend ReadOnly Navigations As New List(Of (Page As String, Row As String))()
        Friend ReadOnly Windows As New List(Of (Window As String, Page As String))()
        Friend ReadOnly Notices As New List(Of (Text As String, Warning As Boolean))()

        Public Sub Navigate(pageId As String, rowId As String) Implements IShellSession.Navigate
            Navigations.Add((pageId, rowId))
        End Sub

        Public Sub OpenWindow(windowId As String, pageId As String) Implements IShellSession.OpenWindow
            Windows.Add((windowId, pageId))
        End Sub

        Public Sub Notify(text As String, warning As Boolean) Implements IShellSession.Notify
            Notices.Add((text, warning))
        End Sub

        Public ReadOnly Property OwnerHandle As IntPtr Implements IShellSession.OwnerHandle
            Get
                Return IntPtr.Zero
            End Get
        End Property
    End Class

    <Fact>
    Public Sub From_maps_every_DiagnosticAction_uniquely_to_a_ShellAction()
        Dim seen As New HashSet(Of ShellAction)()
        For Each diag As DiagnosticAction In [Enum].GetValues(GetType(DiagnosticAction))
            Dim mapped As ShellAction = ShellActions.From(diag)
            If diag = DiagnosticAction.None Then
                Assert.Equal(ShellAction.None, mapped)
            Else
                Assert.NotEqual(ShellAction.None, mapped)
                Assert.True(seen.Add(mapped), "Duplicate mapping for " & diag.ToString())
            End If
        Next
    End Sub

    <Fact>
    Public Sub Only_EnableServerFeatures_and_RepairPort_are_elevated()
        For Each action As ShellAction In [Enum].GetValues(GetType(ShellAction))
            Dim expected As Boolean = action = ShellAction.EnableServerFeatures OrElse action = ShellAction.RepairPort
            Assert.Equal(expected, ShellActions.IsElevated(action))
        Next
    End Sub

    <Fact>
    Public Sub CanRun_refuses_autostart_in_store_package_and_sharing_steps_when_gate_shut()
        Assert.False(ShellActions.CanRun(ShellAction.EnableAutostart, isPackaged:=True, serverFeaturesOn:=True))
        Assert.NotEmpty(ShellActions.DisabledReason(ShellAction.EnableAutostart, isPackaged:=True, serverFeaturesOn:=True))
        Assert.True(ShellActions.CanRun(ShellAction.EnableAutostart, isPackaged:=False, serverFeaturesOn:=False))
        Assert.Equal("", ShellActions.DisabledReason(ShellAction.EnableAutostart, isPackaged:=False, serverFeaturesOn:=False))

        Assert.False(ShellActions.CanRun(ShellAction.AddFolder, isPackaged:=False, serverFeaturesOn:=False))
        Assert.False(ShellActions.CanRun(ShellAction.ConnectPhone, isPackaged:=False, serverFeaturesOn:=False))
        Assert.NotEmpty(ShellActions.DisabledReason(ShellAction.AddFolder, isPackaged:=False, serverFeaturesOn:=False))
        Assert.True(ShellActions.CanRun(ShellAction.AddFolder, isPackaged:=False, serverFeaturesOn:=True))
        Assert.True(ShellActions.CanRun(ShellAction.ConnectPhone, isPackaged:=False, serverFeaturesOn:=True))
    End Sub

    <Fact>
    Public Async Function Run_routes_navigation_and_window_actions_to_the_expected_targets() As Task
        Dim session As New RecordingSession()

        Await ShellActions.Run(ShellAction.WorkerDetails, session)
        Await ShellActions.Run(ShellAction.ShowNetworkSettings, session)
        Await ShellActions.Run(ShellAction.ShowInternetInstructions, session)
        Await ShellActions.Run(ShellAction.ShowAccount, session)
        Await ShellActions.Run(ShellAction.SignIn, session)
        Await ShellActions.Run(ShellAction.OpenFolders, session)
        Await ShellActions.Run(ShellAction.OpenLive, session)
        Await ShellActions.Run(ShellAction.OpenBroadcasts, session)
        Await ShellActions.Run(ShellAction.ShowFirstSteps, session)

        Assert.Equal(("overview", "check.worker"), session.Navigations(0))
        Assert.Equal(("network", "access"), session.Navigations(1))
        Assert.Equal(("internet", "router"), session.Navigations(2))
        Assert.Equal(("exchange-account", DirectCast(Nothing, String)), session.Navigations(3))
        Assert.Equal(("exchange-account", "sign-in"), session.Navigations(4))
        Assert.Equal(("folders", DirectCast(Nothing, String)), session.Navigations(5))
        Assert.Equal(("live", DirectCast(Nothing, String)), session.Navigations(6))
        Assert.Equal(("broadcasts", DirectCast(Nothing, String)), session.Navigations(7))
        Assert.Equal(("overview", "first-steps"), session.Navigations(8))

        Await ShellActions.Run(ShellAction.ShowExchangeService, session)
        Await ShellActions.Run(ShellAction.OpenScheduled, session)
        Await ShellActions.Run(ShellAction.ScheduledJournal, session)
        Await ShellActions.Run(ShellAction.AddScheduledOperation, session)
        Await ShellActions.Run(ShellAction.SetUpExchangeServer, session)

        Assert.Equal(("exchange-server", "exchange-network"), session.Windows(0))
        Assert.Equal(("scheduled-manager", "scheduled"), session.Windows(1))
        Assert.Equal(("scheduled-history", "scheduled-history"), session.Windows(2))
        Assert.Equal(("scheduled-manager", "scheduled:add"), session.Windows(3))
        Assert.Equal(("exchange-server", "setup"), session.Windows(4))
    End Function

    <Fact>
    Public Sub SeedContextOnce_copies_SftpContextKey_once_and_never_modifies_the_seed()
        Dim store As New Dictionary(Of String, String)(StringComparer.Ordinal) From {
            {SettingsRoutes.SftpContextKey, "page=network"},
            {SettingsRoutes.LegacyContextKey, "page=startup"}
        }
        Dim target As String = SettingsRoutes.ContextKey(SettingsDestination.Manager)
        Dim read As Func(Of String, String) = Function(k) If(store.ContainsKey(k), store(k), "")
        Dim write As Action(Of String, String) = Sub(k, v) store(k) = v

        ManagerPageContext.SeedContextOnce(target, read, write, SettingsRoutes.SftpContextKey, SettingsRoutes.LegacyContextKey)
        Assert.Equal("page=network", store(target))
        Assert.Equal("page=network", store(SettingsRoutes.SftpContextKey))

        ' Second open after user moved to another page leaves both target and seeds untouched.
        store(target) = "page=overview"
        ManagerPageContext.SeedContextOnce(target, read, write, SettingsRoutes.SftpContextKey, SettingsRoutes.LegacyContextKey)
        Assert.Equal("page=overview", store(target))
        Assert.Equal("page=network", store(SettingsRoutes.SftpContextKey))
    End Sub

    <Fact>
    Public Sub FirewallRepair_QuestionFor_supports_portless_block_rule_repair_and_TrayContext_wires_confirm()
        Dim userQ = FirewallRepair.QuestionFor(serviceHost:=False, port:=0)
        Assert.False(String.IsNullOrWhiteSpace(userQ.Title))
        Assert.False(String.IsNullOrWhiteSpace(userQ.Prompt))
        Assert.DoesNotContain("{0}", userQ.Prompt)

        Dim svcQ = FirewallRepair.QuestionFor(serviceHost:=True, port:=0)
        Assert.False(String.IsNullOrWhiteSpace(svcQ.Title))
        Assert.False(String.IsNullOrWhiteSpace(svcQ.Prompt))
        Assert.DoesNotContain("{0}", svcQ.Prompt)

        Dim trayCode As String = ExchangeTestSupport.ReadSource("TrayContext.vb")
        Assert.Contains("ShellActions.ConfirmPortRepair = AddressOf ConfirmPortRepairPrompt", trayCode)
    End Sub

End Class
