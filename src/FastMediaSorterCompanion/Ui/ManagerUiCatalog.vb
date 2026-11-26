Option Strict On

Imports Fms.UiKit.Model

Friend NotInheritable Class ManagerUiCatalog

    Private Sub New()
    End Sub

    Friend Shared Function Catalog(ctx As ManagerPageContext) As KitCatalog
        Return New KitCatalog("manager", New WindowSpec() {ScheduledManager(ctx)}, Array.Empty(Of DialogScene)())
    End Function

    Friend Shared Function ScheduledManager(ctx As ManagerPageContext) As WindowSpec
        SpikeScheduled.Register(ctx)
        Return New WindowSpec("scheduled-manager", Function() Localization.T("Операции по расписанию"), Nothing) With {
            .Kind = WindowKind.Shell,
            .Modal = False,
            .FirstPage = "scheduled",
            .PlacementKey = "Share_KitScheduledBounds",
            .ContextKey = "Share_KitScheduledContext",
            .HelpSurface = "scheduled-manager",
            .Searchable = False
        }
    End Function

End Class
