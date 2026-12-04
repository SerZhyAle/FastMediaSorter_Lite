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
        {("settings", "history"), New String()() {New String() {"src", "Ui", "Viewer", "Pages", "HistoryPage.vb"}}},
        {("share-main", "folders"), New String()() {
            New String() {"src", "FastMediaSorterCompanion", "Ui", "Pages", "FoldersPage.vb"},
            New String() {"src", "FastMediaSorterCompanion", "Ui", "Pages", "FoldersGate.vb"}}},
        {("share-main", "phone"), New String()() {New String() {"src", "FastMediaSorterCompanion", "Ui", "Pages", "PhonePage.vb"}}},
        {("share-main", "internet"), New String()() {New String() {"src", "FastMediaSorterCompanion", "Ui", "Pages", "InternetPage.vb"}}},
        {("share-main", "disks"), New String()() {New String() {"src", "FastMediaSorterCompanion", "Ui", "Pages", "DisksPage.vb"}}},
        {("share-main", "broadcasts"), New String()() {New String() {"src", "FastMediaSorterCompanion", "Ui", "Pages", "BroadcastsPage.vb"}}},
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
        {("exchange-server", "remote-exchange"), New String()() {New String() {"src", "FastMediaSorterCompanion", "Ui", "Pages", "Server", "RemoteExchangePage.vb"}}},
        {("exchange-server", "exchange-remote-admin"), New String()() {New String() {"src", "FastMediaSorterCompanion", "Ui", "Pages", "Server", "ExchangeRemoteAdminPage.vb"}}}}

    <Fact>
    Public Sub Every_route_names_a_dialog_declared_by_its_landing_program()
        Dim viewer = Catalogs.Build(Catalogs.Viewer, "default")
        Dim manager = Catalogs.Build(Catalogs.Manager, "default")
        For Each route As ProductRoute In ProductRoute.All()
            Select Case route.TargetKind
                Case ProductRoute.RouteTargetKind.Dialog, ProductRoute.RouteTargetKind.DialogState
                    Dim catalog = If(route.HostWindow = "settings", viewer, manager)
                    Assert.Contains(catalog.Dialogs,
                                    Function(scene) scene IsNot Nothing AndAlso scene.WindowId = route.Window AndAlso scene.Id = route.DialogId)
                Case ProductRoute.RouteTargetKind.PageOverlay
                    Dim catalog = If(route.HostWindow = "settings", viewer, manager)
                    Dim spec = catalog.Find(route.Window)
                    Assert.NotNull(spec)
                    Dim pages = Fms.UiKit.Model.ModelWalk.Pages(spec.Tree?.Invoke())
                    Assert.Contains(pages, Function(p) p IsNot Nothing AndAlso String.Equals(p.Id, route.DialogId, StringComparison.Ordinal))
                Case ProductRoute.RouteTargetKind.Window
                    Dim spec = viewer.Find(route.Window)
                    Assert.NotNull(spec)
                    Dim pages = Fms.UiKit.Model.ModelWalk.Pages(spec.Tree?.Invoke())
                    Assert.Contains(pages, Function(p) p IsNot Nothing AndAlso String.Equals(p.Id, route.DialogId, StringComparison.Ordinal))
                Case ProductRoute.RouteTargetKind.ViewerSurface
                    Assert.Equal("viewer", route.Window)
                    Assert.Equal("Main_Form", route.HostWindow)
            End Select
        Next
    End Sub

    <Fact>
    Public Sub No_dialog_has_two_routes()
        Dim keys As String() = ProductRoute.All().
            Select(Function(r) $"{r.Window}/{r.DialogId}/{r.State}/{CInt(r.TargetKind)}").
            ToArray()
        Assert.Equal(keys.Length, keys.Distinct(StringComparer.Ordinal).Count())
    End Sub

    <Fact>
    Public Sub Every_route_lands_by_a_product_command_and_ends_at_a_press()
        Assert.NotEmpty(ProductRoute.All())
        For Each route As ProductRoute In ProductRoute.All()
            Dim label As String = $"{route.Window}/{route.DialogId} ({route.State})"
            Assert.False(String.IsNullOrEmpty(route.HostWindow), label & ": the host window is named")
            Select Case route.TargetKind
                Case ProductRoute.RouteTargetKind.Dialog, ProductRoute.RouteTargetKind.DialogState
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
                    If route.TargetKind = ProductRoute.RouteTargetKind.DialogState Then
                        Assert.NotEmpty(route.PostSteps)
                    End If
                Case ProductRoute.RouteTargetKind.PageOverlay
                    Assert.True(route.Arguments.Length >= 3, label & ": page overlay landing requires a CLI command")
                    Assert.Empty(route.Steps)
                    Assert.NotEmpty(route.PostSteps)
                    Assert.NotEqual(ProductRoute.OverlayPopupKind.None, route.OverlayKind)
                Case ProductRoute.RouteTargetKind.Window
                    Assert.Equal(New String() {"open", ProductRoute.SampleImageToken}, route.Arguments)
                    Assert.Equal("Main_Form", route.HostWindow)
                    Assert.True(route.NeedsViewerChrome, label & ": viewer window routes require NeedsViewerChrome")
                    Assert.False(String.IsNullOrEmpty(route.ChromePanel), label & ": ChromePanel must be named")
                    Assert.False(String.IsNullOrEmpty(route.ChromeButtonKey), label & ": ChromeButtonKey must be named")
                Case ProductRoute.RouteTargetKind.ViewerSurface
                    Assert.Equal(New String() {"open", ProductRoute.SampleImageToken}, route.Arguments)
                    Assert.Equal("Main_Form", route.HostWindow)
                    Assert.True(route.NeedsViewerChrome, label & ": viewer surface route requires NeedsViewerChrome")
            End Select
        Next
    End Sub

    ''' <summary>A step is checked against the page shown at that moment: the landing page, or the page a SelectPage step
    ''' moved to (whose own source must build a page node of that id).</summary>
    <Fact>
    Public Sub Every_step_names_a_control_the_landing_page_builds()
        Dim commandBarSource As String = File.ReadAllText(RepoRoot.Combine("src", "UiKit", "Lists", "KitCommandBar.vb"))
        Dim pageHeaderSource As String = File.ReadAllText(RepoRoot.Combine("src", "UiKit", "Shell", "PageHeader.vb"))
        Dim answerRulesSource As String = File.ReadAllText(RepoRoot.Combine("src", "UiKit", "Dialogs", "AnswerRules.vb"))
        Dim mainChromeSource As String = File.ReadAllText(RepoRoot.Combine("src", "Main_Form.Chrome.vb"))
        Dim overflowSource As String = File.ReadAllText(RepoRoot.Combine("src", "Main_Form.ToolbarOverflow.vb"))

        For Each route As ProductRoute In ProductRoute.All()
            If route.TargetKind = ProductRoute.RouteTargetKind.Window Then
                Assert.True(mainChromeSource.Contains("""" & route.ChromePanel & """", StringComparison.Ordinal),
                            $"route {route.Window}: Main_Form.Chrome builds no panel {route.ChromePanel}")
                Assert.True(overflowSource.Contains("""" & route.ChromeButtonKey & """", StringComparison.Ordinal),
                            $"route {route.Window}: ToolbarOverflow has no button key {route.ChromeButtonKey}")
                Continue For
            End If
            If route.TargetKind = ProductRoute.RouteTargetKind.ViewerSurface Then Continue For

            Dim source = LandingPageSource(route)
            For Each routeStep As ProductRoute.RouteStep In route.Steps
                If routeStep.Kind = ProductRoute.StepKind.SelectPage Then
                    source = PageSource(route, routeStep.AutomationId)
                    Assert.True(source.Contains("New PageNode(""" & routeStep.AutomationId & """", StringComparison.Ordinal),
                                $"route {route.DialogId}: page source builds no page node {routeStep.AutomationId}")
                ElseIf routeStep.AutomationId = "@more" Then
                    Assert.True(commandBarSource.Contains("""@more""", StringComparison.Ordinal),
                                $"route {route.DialogId}: KitCommandBar builds no @more control")
                Else
                    Assert.True(source.Contains("""" & routeStep.AutomationId & """", StringComparison.Ordinal),
                                $"route {route.DialogId}: landing page builds no control {routeStep.AutomationId}")
                End If
            Next

            For Each postStep As ProductRoute.RouteStep In route.PostSteps
                If postStep.AutomationId = "@more" Then
                    Assert.True(commandBarSource.Contains("""@more""", StringComparison.Ordinal),
                                $"route {route.DialogId}: KitCommandBar builds no @more control")
                ElseIf postStep.AutomationId = "@collapse-all" Then
                    Assert.True(pageHeaderSource.Contains("""@collapse-all""", StringComparison.Ordinal),
                                $"route {route.DialogId}: PageHeader builds no @collapse-all control")
                ElseIf route.TargetKind = ProductRoute.RouteTargetKind.DialogState Then
                    Assert.True(answerRulesSource.Contains("""" & postStep.AutomationId & """", StringComparison.Ordinal),
                                $"route {route.DialogId}: AnswerRules builds no answer {postStep.AutomationId}")
                Else
                    Assert.True(source.Contains("""" & postStep.AutomationId & """", StringComparison.Ordinal),
                                $"route {route.DialogId}: landing page builds no control {postStep.AutomationId}")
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
        Return PageSource(route, route.Arguments(2))
    End Function

    Private Shared Function PageSource(route As ProductRoute, pageId As String) As String
        Dim sourcePaths As String()() = Nothing
        Assert.True(LandingSources.TryGetValue((route.HostWindow, pageId), sourcePaths),
                    $"route {route.DialogId}: source of page {pageId} is unknown")
        Return String.Join(Environment.NewLine, sourcePaths.Select(Function(parts) File.ReadAllText(RepoRoot.Combine(parts))))
    End Function

End Class
