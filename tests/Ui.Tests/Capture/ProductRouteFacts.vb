Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.IO
Imports Xunit

''' <summary>
''' The declared routes to dialogs of the built program (FMSWIN-0486, phase 2): each route names a dialog the viewer
''' catalog really declares and controls the Settings page really builds, ends at a press (never at a bare tick), and no
''' dialog has two routes. Pure data; no window is shown and no program is started.
''' </summary>
<Trait("Kind", "UiKit")>
Public NotInheritable Class ProductRouteFacts

    Private Shared ReadOnly GeneralPageSource As String =
        File.ReadAllText(RepoRoot.Combine("src", "Ui", "Viewer", "Pages", "GeneralPage.vb"))

    <Fact>
    Public Sub Every_route_names_a_dialog_the_viewer_catalog_declares()
        Dim declared As KitDialogRows = KitDialogRows.OfViewer()
        For Each route As ProductRoute In ProductRoute.All()
            Assert.True(declared.Has(route.Window, route.DialogId),
                        $"route {route.Window}/{route.DialogId} names no dialog of the viewer catalog")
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
            Assert.Equal("settings", route.Arguments(0))
            Assert.Equal("open", route.Arguments(1))
            Assert.NotEmpty(route.Steps)
            Assert.Equal(ProductRoute.StepKind.Invoke, route.Steps(route.Steps.Count - 1).Kind)
            Assert.False(String.IsNullOrEmpty(route.HostWindow), label & ": the host window is named")
        Next
    End Sub

    <Fact>
    Public Sub Every_step_names_a_control_the_general_page_builds()
        For Each route As ProductRoute In ProductRoute.All()
            For Each routeStep As ProductRoute.RouteStep In route.Steps
                Assert.True(GeneralPageSource.Contains("""" & routeStep.AutomationId & """", StringComparison.Ordinal),
                            $"route {route.DialogId}: GeneralPage.vb builds no control {routeStep.AutomationId}")
            Next
        Next
    End Sub

    <Fact>
    Public Sub A_landing_row_is_a_row_the_general_page_builds()
        For Each route As ProductRoute In ProductRoute.All()
            Dim at As Integer = Array.IndexOf(route.Arguments, "--row")
            If at < 0 Then Continue For
            Dim row As String = route.Arguments(at + 1)
            Assert.True(GeneralPageSource.Contains("""" & row & """", StringComparison.Ordinal),
                        $"route {route.DialogId}: GeneralPage.vb builds no row {row}")
        Next
    End Sub

    ''' <summary>The dialog scenes of the viewer catalog as (window, id) pairs.</summary>
    Private NotInheritable Class KitDialogRows
        Private ReadOnly _pairs As HashSet(Of String)

        Private Sub New(pairs As HashSet(Of String))
            _pairs = pairs
        End Sub

        Friend Shared Function OfViewer() As KitDialogRows
            Dim catalog = Catalogs.Build(Catalogs.Viewer, "default")
            Dim pairs As New HashSet(Of String)(StringComparer.Ordinal)
            For Each scene In catalog.Dialogs
                If scene IsNot Nothing Then pairs.Add(scene.WindowId & "/" & scene.Id)
            Next
            Return New KitDialogRows(pairs)
        End Function

        Friend Function Has(windowId As String, dialogId As String) As Boolean
            Return _pairs.Contains(windowId & "/" & dialogId)
        End Function
    End Class

End Class
