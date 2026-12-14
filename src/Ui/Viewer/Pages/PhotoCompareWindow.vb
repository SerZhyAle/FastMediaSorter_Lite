#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>Declaration of the modal side-by-side photo comparison window (<c>photo-compare</c>, FMSWIN-0823).</summary>
Friend NotInheritable Class PhotoCompareWindow

    Friend Const Id As String = "photo-compare"
    Friend Const PageId As String = "photo-compare-body"
    Friend Const HelpSurfaceId As String = "photo-compare"

    Private Sub New()
    End Sub

    Friend Shared Function Window(ctx As ViewerPageContext, Optional document As PhotoCompareDocument = Nothing) As WindowSpec
        Dim effectiveDoc As PhotoCompareDocument = If(document, PhotoCompareDocument.Probe())
        Dim page As New PageNode(PageId, Localization.T("Сравнение фотографий"), "action.swap") With {
            .Purpose = Localization.T("Просмотр двух локальных фотографий рядом с синхронным масштабированием и прокруткой"),
            .Content = Function() New CustomPage With {
                .Create = Function(session)
                              Dim model As New PhotoCompareModel(effectiveDoc)
                              Return New PhotoCompareBody(model, session)
                          End Function,
                .Scenes = PhotoCompareScenes.All()
            }
        }

        Return New WindowSpec(Id, Function() Localization.T("Сравнение фотографий"),
                              Function() NavTree.[Single](page)) With {
            .Kind = WindowKind.Canvas,
            .Modal = True,
            .Searchable = False,
            .CloseOnEscape = True,
            .DefaultWidth = 1200,
            .DefaultHeight = 760,
            .MinWidth = 760,
            .MinHeight = 480,
            .PlacementKey = "PhotoCompare",
            .ContextKey = "photo-compare",
            .HelpSurface = HelpSurfaceId
        }
    End Function

    Friend Shared Function Commands(model As PhotoCompareModel) As KitCommand()
        If model Is Nothing Then Throw New ArgumentNullException(NameOf(model))

        Return New KitCommand() {
            New KitCommand("cmd.back", Localization.T("Назад"),
                           Function(c)
                               c?.Session?.CloseWindow(Nothing)
                               Return Task.CompletedTask
                           End Function) With {
                .Glyph = "nav.back",
                .Shortcut = "Esc",
                .Hint = Localization.T("Назад") & " (Esc)"
            },
            New KitCommand("cmd.link_zoom", Localization.T("Связать масштаб"),
                           Function(c)
                               model.ToggleLinkZoom()
                               Return Task.CompletedTask
                           End Function) With {
                .Glyph = "action.pin",
                .Shortcut = "L",
                .Hint = Localization.T("Масштабировать и перетаскивать обе фотографии синхронно"),
                .Checked = Function() model.LinkZoom
            },
            New KitCommand("cmd.reset_zoom", Localization.T("Сбросить масштаб"),
                           Function(c)
                               model.ResetZoom()
                               Return Task.CompletedTask
                           End Function) With {
                .Glyph = "action.reset",
                .Shortcut = "/",
                .Hint = Localization.T("Вернуть обе фотографии к размеру окна"),
                .CanRun = Function(c) model.CanResetZoom(),
                .DisabledReason = Function(c) model.ResetDisabledReason()
            }
        }
    End Function

End Class
#End If
