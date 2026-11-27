#If Not NETFRAMEWORK Then
Option Strict On

Imports Fms.UiKit.Model

Friend NotInheritable Class ViewerUiCatalog

    Private Sub New()
    End Sub

    Friend Shared Function Catalog(ctx As ViewerPageContext) As KitCatalog
        Return New KitCatalog("viewer", New WindowSpec() {Hotkeys(ctx), Settings(ctx), SpikeTextWindow(ctx)}, Scenes())
    End Function

    ''' <summary>The D1 frames the pages name (probe scenes, KIT 8.2). Each page slice adds its rows here.</summary>
    Friend Shared Function Scenes() As DialogScene()
        Dim pageScenes As DialogScene() = {
            New DialogScene("q.settings-export-personal", SettingsWindow.Id, Function(state) GeneralPage.ExportPersonalQuestion()),
            New DialogScene("q.settings-defaults", SettingsWindow.Id, Function(state) GeneralPage.DefaultsQuestion()),
            New DialogScene("q.settings-write-failed", SettingsWindow.Id,
                            Function(state) GeneralPage.WriteFailedQuestion(
                                Localization.TF("Настройки применены, но записать их не удалось. Повторная попытка будет сделана автоматически. Резервная копия: {0}",
                                                Localization.LtrValue("C:\Users\user\AppData\Local\FastMediaSorter\backup.json")))),
            New DialogScene("q.profile-reset-nothing", SettingsWindow.Id, Function(state) GeneralPage.ResetNothingQuestion()),
            New DialogScene("q.profile-reset-failed", SettingsWindow.Id,
                            Function(state) GeneralPage.ResetFailedQuestion("Access denied"))}
        Dim ask As DialogScene() = AskScenes.All()
        Dim all(pageScenes.Length + ask.Length - 1) As DialogScene
        Array.Copy(pageScenes, 0, all, 0, pageScenes.Length)
        Array.Copy(ask, 0, all, pageScenes.Length, ask.Length)
        Return all
    End Function

    ''' <summary>FMSWIN-0393 20-B1: the Settings window of the mainline viewer (the tree grows page by page).</summary>
    Friend Shared Function Settings(ctx As ViewerPageContext) As WindowSpec
        Return SettingsWindow.Spec(ctx)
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
