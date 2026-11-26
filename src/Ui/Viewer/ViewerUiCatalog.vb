#If Not NETFRAMEWORK Then
Option Strict On

Imports Fms.UiKit.Model

Friend NotInheritable Class ViewerUiCatalog

    Private Sub New()
    End Sub

    Friend Shared Function Catalog(ctx As ViewerPageContext) As KitCatalog
        Return New KitCatalog("viewer", New WindowSpec() {Hotkeys(ctx), SpikeTextWindow(ctx)}, Array.Empty(Of DialogScene)())
    End Function

    Friend Shared Function Hotkeys(ctx As ViewerPageContext) As WindowSpec
        SpikeHotkeys.Register(ctx)
        Return New WindowSpec("hotkeys", Function() Localization.T("Сочетания клавиш"), Nothing) With {
            .Kind = WindowKind.SinglePage,
            .Modal = True,
            .DefaultWidth = 720,
            .DefaultHeight = 560,
            .PlacementKey = "",
            .ContextKey = "KitHotkeysContext",
            .HelpSurface = "hotkeys",
            .Searchable = False
        }
    End Function

    Friend Shared Function SpikeTextWindow(ctx As ViewerPageContext) As WindowSpec
        SpikeText.Register(ctx)
        Return New WindowSpec("spike-text", Function() Localization.T("Текстовые файлы"), Nothing) With {
            .Kind = WindowKind.SinglePage,
            .Modal = False,
            .PlacementKey = "",
            .ContextKey = "KitSpikeTextContext",
            .HelpSurface = "",
            .Searchable = False
        }
    End Function

End Class
#End If
