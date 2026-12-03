Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.IO
Imports Xunit

''' <summary>
''' The declared routes to dialogs of the built programs (FMSWIN-0486, phase 2): each route names a dialog a program
''' catalog declares and controls the landing page builds, ends at a press (never at a bare tick), and no
''' dialog has two routes. Pure data; no window is shown and no program is started.
''' </summary>
<Trait("Kind", "UiKit")>
Public NotInheritable Class ProductRouteFacts

    Private Shared ReadOnly LandingSources As New Dictionary(Of (Host As String, Page As String), String()()) From {
        {("settings", "general"), New String()() {New String() {"src", "Ui", "Viewer", "Pages", "GeneralPage.vb"}}},
        {("settings", "resources"), New String()() {New String() {"src", "Ui", "Viewer", "Pages", "ResourcesPage.vb"}}},
        {("settings", "about"), New String()() {New String() {"src", "Ui", "Viewer", "Pages", "AboutPage.vb"}}},
        {("settings", "hotkeys"), New String()() {New String() {"src", "Ui", "Viewer", "Pages", "HotkeysPage.vb"}}},
        {("settings", "gestures"), New String()() {New String() {"src", "Ui", "Viewer", "Pages", "GesturesPage.vb"}}},
        {("settings", "documents"), New String()() {New String() {"src", "Ui", "Viewer", "Pages", "DocumentsPage.vb"}}},
        {("settings", "documents-pdf"), New String()() {New String() {"src", "Ui", "Viewer", "Pages", "DocumentsPdfPage.vb"}}},
        {("settings", "documents-epub"), New String()() {New String() {"src", "Ui", "Viewer", "Pages", "DocumentsEpubPage.vb"}}},
        {("settings", "documents-text"), New String()() {New String() {"src", "Ui", "Viewer", "Pages", "DocumentsTextPage.vb"}}},
        {("settings", "documents-html"), New String()() {New String() {"src", "Ui", "Viewer", "Pages", "DocumentsHtmlPage.vb"}}},
        {("settings", "documents-converter"), New String()() {New String() {"src", "Ui", "Viewer", "Pages", "DocumentsConverterPage.vb"}}},
        {("settings", "devices"), New String()() {New String() {"src", "Ui", "Viewer", "Pages", "DevicesPage.vb"}}},
        {("share-main", "exchange-account"), New String()() {New String() {"src", "FastMediaSorterCompanion", "Ui", "Pages", "ExchangeAccountPage.vb"}}},
        {("exchange-server", "exchange"), New String()() {New String() {"src", "FastMediaSorterCompanion", "Ui", "Pages", "Server", "ExchangePage.vb"}}},
        {("share-main", "help"), New String()() {New String() {"src", "FastMediaSorterCompanion", "Ui", "Pages", "HelpPage.vb"}}},
        {("share-main", "external-control"), New String()() {New String() {"src", "FastMediaSorterCompanion", "Ui", "Pages", "ExternalControlPage.vb"}}},
        {("share-main", "network"), New String()() {New String() {"src", "FastMediaSorterCompanion", "Ui", "Pages", "NetworkPage.vb"}}},
        {("share-main", "hosting"), New String()() {
            New String() {"src", "FastMediaSorterCompanion", "Ui", "Pages", "HostingPage.vb"},
            New String() {"src", "FastMediaSorterCompanion", "Ui", "Pages", "ServiceCommands.vb"}}},
        {("share-main", "overview"), New String()() {New String() {"src", "FastMediaSorterCompanion", "Ui", "Pages", "OverviewPage.vb"}}},
        {("scheduled-manager", "scheduled"), New String()() {New String() {"src", "FastMediaSorterCompanion", "Ui", "Pages", "ScheduledPage.vb"}}},
        {("scheduled-history", "scheduled-history"), New String()() {New String() {"src", "FastMediaSorterCompanion", "Ui", "Pages", "ScheduledHistoryPage.vb"}}},
        {("exchange-server", "exchange-accounts"), New String()() {New String() {"src", "FastMediaSorterCompanion", "Ui", "Pages", "Server", "ExchangeAccountsPage.vb"}}},
        {("exchange-server", "exchange-invitations"), New String()() {New String() {"src", "FastMediaSorterCompanion", "Ui", "Pages", "Server", "ExchangeInvitationsPage.vb"}}},
        {("exchange-server", "exchange-network"), New String()() {New String() {"src", "FastMediaSorterCompanion", "Ui", "Pages", "Server", "ExchangeNetworkPage.vb"}}},
        {("exchange-server", "remote-exchange"), New String()() {New String() {"src", "FastMediaSorterCompanion", "Ui", "Pages", "Server", "RemoteExchangePage.vb"}}}}

    <Fact>
    Public Sub Every_route_names_a_dialog_declared_by_its_landing_program()
        Dim viewer = Catalogs.Build(Catalogs.Viewer, "default")
        Dim manager = Catalogs.Build(Catalogs.Manager, "default")
        For Each route As ProductRoute In ProductRoute.All()
            Dim catalog = If(route.HostWindow = "settings", viewer, manager)
            Assert.Contains(catalog.Dialogs,
                            Function(scene) scene IsNot Nothing AndAlso scene.WindowId = route.Window AndAlso scene.Id = route.DialogId)
        Next
    End Sub

    <Fact>
    Public Sub No_dialog_has_two_routes()
        Dim keys As String() = ProductRoute.All().Select(Function(r) r.Window & "/" & r.DialogId).ToArray()
        Assert.Equal(keys.Length, keys.Distinct(StringComparer.Ordinal).Count())
    End Sub

    <Fact>
    Public Sub Every_route_lands_by_a_product_command_and_ends_at_a_press()
        Assert.NotEmpty(ProductRoute.All())
        For Each route As ProductRoute In ProductRoute.All()
            Dim label As String = route.Window & "/" & route.DialogId
            Assert.True(route.Arguments.Length >= 3, label & ": the landing is a product command with its arguments")
            If route.HostWindow = "settings" Then
                Assert.Equal("settings", route.Arguments(0))
                Assert.Equal("open", route.Arguments(1))
            Else
                Assert.Equal("show", route.Arguments(0))
                Assert.Equal("--page", route.Arguments(1))
            End If
            Assert.NotEmpty(route.Steps)
            Dim lastKind As ProductRoute.StepKind = route.Steps(route.Steps.Count - 1).Kind
            Assert.True(lastKind = ProductRoute.StepKind.Invoke OrElse lastKind = ProductRoute.StepKind.InvokeMenu,
                        label & ": final step must invoke a button or menu item")
            For i As Integer = 0 To route.Steps.Count - 1
                If route.Steps(i).Kind = ProductRoute.StepKind.InvokeMenu Then
                    Assert.True(i > 0 AndAlso
                                route.Steps(i - 1).Kind = ProductRoute.StepKind.Invoke AndAlso
                                route.Steps(i - 1).AutomationId = "@more",
                                label & ": InvokeMenu step must follow Invoke(""@more"")")
                End If
            Next
            Assert.False(String.IsNullOrEmpty(route.HostWindow), label & ": the host window is named")
        Next
    End Sub

    <Fact>
    Public Sub Every_step_names_a_control_the_landing_page_builds()
        Dim commandBarSource As String = File.ReadAllText(RepoRoot.Combine("src", "UiKit", "Lists", "KitCommandBar.vb"))
        For Each route As ProductRoute In ProductRoute.All()
            Dim source = LandingPageSource(route)
            For Each routeStep As ProductRoute.RouteStep In route.Steps
                If routeStep.AutomationId = "@more" Then
                    Assert.True(commandBarSource.Contains("""@more""", StringComparison.Ordinal),
                                $"route {route.DialogId}: KitCommandBar builds no @more control")
                Else
                    Assert.True(source.Contains("""" & routeStep.AutomationId & """", StringComparison.Ordinal),
                                $"route {route.DialogId}: landing page builds no control {routeStep.AutomationId}")
                End If
            Next
        Next
    End Sub

    <Fact>
    Public Sub A_landing_row_is_a_row_the_landing_page_builds()
        For Each route As ProductRoute In ProductRoute.All()
            Dim at As Integer = Array.IndexOf(route.Arguments, "--row")
            If at < 0 Then Continue For
            Dim row As String = route.Arguments(at + 1)
            Assert.True(LandingPageSource(route).Contains("""" & row & """", StringComparison.Ordinal),
                        $"route {route.DialogId}: landing page builds no row {row}")
        Next
    End Sub

    Private Shared Function LandingPageSource(route As ProductRoute) As String
        Dim sourcePaths As String()() = Nothing
        Assert.True(LandingSources.TryGetValue((route.HostWindow, route.Arguments(2)), sourcePaths),
                    $"route {route.DialogId}: landing page source is unknown")
        Return String.Join(Environment.NewLine, sourcePaths.Select(Function(parts) File.ReadAllText(RepoRoot.Combine(parts))))
    End Function

End Class
