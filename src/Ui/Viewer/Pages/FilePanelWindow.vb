#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Threading.Tasks
Imports Fms.UiKit.Model

''' <summary>The window «Файлы» (id files): the triage list and the file manager, one pane and places tree
''' (slices 23-H and 23-I; structure/v-filepanel.md 1.1, 1.2, 2).</summary>
Friend NotInheritable Class FilePanelWindow

    Friend Const WindowId As String = "files"
    Friend Const PageId As String = "files-body"
    Friend Const HelpSurfaceId As String = "thumbnail-panel"
    Friend Const ExchangeAttachDialogId As String = "q.exchange_attach"

    Private Sub New()
    End Sub

    Friend Shared Function Window(ctx As ViewerPageContext) As WindowSpec
        If ctx Is Nothing Then Throw New ArgumentNullException(NameOf(ctx))
        If ctx.Panel Is Nothing Then
            ctx.Panel = New FilePanelController(ctx)
        End If
        Dim body As New PageNode(PageId, Localization.T("Файлы"), "content.folder") With {
            .Purpose = Localization.T("Список просмотра и файловый менеджер: места слева, файлы справа, получатели внизу"),
            .Content = Function() New CustomPage With {
                .Create = Function(session) New FilePanelBody(ctx, session),
                .Scenes = FilePanelScenes.All()
            }
        }
        Return New WindowSpec(WindowId, Function() Localization.T("Файлы"), Function() NavTree.[Single](body)) With {
            .Kind = WindowKind.Canvas,
            .Modal = True,
            .Searchable = False,
            .DefaultWidth = 1100,
            .DefaultHeight = 720,
            .MinWidth = 720,
            .MinHeight = 440,
            .HelpSurface = HelpSurfaceId,
            .PlacementKey = "PicturePanel",
            .ContextKey = "files",
            .StatusLine = Function() ctx.Panel.Status(),
            .MayClose = Function() ctx.Panel.MayClose()
        }
    End Function

    ''' <summary>The list of one pane (structure 2.2). Optional columns are offered in the chooser and are not sortable.</summary>
    Friend Shared Function PaneList(ctx As ViewerPageContext, pane As PaneModel,
                                    Optional allColumnsVisible As Boolean = False) As ListSpec(Of PanelFileRow)
        If ctx Is Nothing Then Throw New ArgumentNullException(NameOf(ctx))
        If pane Is Nothing Then Throw New ArgumentNullException(NameOf(pane))
        Dim commands As KitCommand() = ctx.Panel.Commands(pane)
        Return New ListSpec(Of PanelFileRow)("files.pane." & pane.Id & ".list",
                                             Function(r) r.Identity,
                                             Function(ct) pane.LoadAsync(ct)) With {
            .MultiSelect = True,
            .MarkMode = True,
            .RubberBand = True,
            .Filter = False,
            .Sizing = ColumnSizing.Computed,
            .Presentations = ListPresentation.Details Or ListPresentation.Compact Or ListPresentation.Tiles,
            .DefaultPresentation = FilePanelView.PresentationOf(pane.ViewMode),
            .PresentationSwitch = False,
            .Image = Function(r, edge, ct) If(r.AllowThumbnail, ctx.Panel.Thumbnails.ImageAsync(r, edge, ct),
                                              Task.FromResult(Of System.Windows.Media.ImageSource)(Nothing)),
            .TileCaption = Function(r) r.Name,
            .TileEdge = Function() ctx.Panel.ThumbnailTier(),
            .ExternalSort = Function(column, descending) pane.Comparer(column, descending),
            .SortChosen = Sub(column, descending) pane.ChooseSort(column, descending),
            .DefaultCommand = "cmd.open",
            .Commands = commands,
            .EmptyAreaCommands = FilePanelCommands.EmptyArea(commands),
            .UnsortedCaption = Localization.T("Порядок просмотра"),
            .Unsorted = Sub() pane.ShowViewingOrder(),
            .Empty = Function() pane.EmptyState(),
            .DragOut = Function(rows) ctx.Panel.BeginDrag(pane, rows),
            .DragEffects = System.Windows.DragDropEffects.Copy,
            .DropOn = Function(row, data) OfferOf(ctx.Panel.RowDrop(pane, row, data)),
            .Columns = Columns(pane, allColumnsVisible)
        }
    End Function

    ''' <summary>The columns of a pane's list; the view menu offers the same ones.</summary>
    Friend Shared Function Columns(pane As PaneModel, allColumnsVisible As Boolean) As ListColumn(Of PanelFileRow)()
        Return New ListColumn(Of PanelFileRow)() {
            New ListColumn(Of PanelFileRow)("col.name", Localization.T("Имя"), Function(r) r.Name) With {
                .Required = True, .Weight = 3, .MinWidth = 120, .Glyph = Function(r) pane.GlyphOf(r),
                .SortKey = Function(r) pane.SortKey(PanelSortColumn.Name, r),
                .Editor = NameEditor(pane)},
            New ListColumn(Of PanelFileRow)("col.kind", Localization.T("Тип"), Function(r) PanelText.KindName(r)) With {
                .Weight = 0, .MinWidth = 60, .Priority = 3},
            New ListColumn(Of PanelFileRow)("col.size", Localization.T("Размер"),
                                            Function(r) If(r.IsDirectory OrElse r.SizeBytes < 0, "", PanelText.FormatSize(r.SizeBytes))) With {
                .Weight = 0, .MinWidth = 60, .Align = ColumnAlign.End, .Priority = 2},
            New ListColumn(Of PanelFileRow)("col.modified", Localization.T("Изменён"),
                                            Function(r) PanelText.FormatDate(r.Modified, r.HasMetadata)) With {
                .Weight = 0, .MinWidth = 80, .Align = ColumnAlign.End, .Priority = 1},
            New ListColumn(Of PanelFileRow)("col.ext", Localization.T("Расширение"), Function(r) pane.ExtensionOf(r)) With {
                .Weight = 0, .MinWidth = 56, .DefaultVisible = allColumnsVisible, .Sortable = False, .Priority = 4},
            New ListColumn(Of PanelFileRow)("col.folder", Localization.T("Папка"), Function(r) pane.FolderOf(r)) With {
                .Weight = 1, .MinWidth = 80, .DefaultVisible = allColumnsVisible, .Sortable = False, .Trim = ColumnTrim.Middle,
                .LtrValue = True, .Priority = 5}
        }
    End Function

    Private Shared Function OfferOf(plan As PanelDropPlan) As DropOffer
        Return If(plan Is Nothing, DropOffer.Refuse, DropOffer.Accept(plan.Caption, plan.Run))
    End Function

    ''' <summary>Rename in the name cell (slice 23-J): the same rule as the command, the queue does the work.</summary>
    Private Shared Function NameEditor(pane As PaneModel) As TextCellEditor(Of PanelFileRow)
        Dim panel As FilePanelController = pane.Controller
        Return New TextCellEditor(Of PanelFileRow) With {
            .CanEdit = Function(r) pane.OnUiThread AndAlso r IsNot Nothing AndAlso pane.EntryOf(r.Identity) IsNot Nothing AndAlso
                                   panel.Allows(pane, ManagerCommandKind.Rename, New ManagerEntry() {pane.EntryOf(r.Identity)}),
            .DisabledReason = Function(r) panel.KindRefusal(pane, ManagerCommandKind.Rename, exactlyOne:=True),
            .Initial = Function(r) r.Name,
            .SelectStem = True,
            .Check = Function(r, text) pane.CheckName(r.Name, text),
            .Commit = Function(r, text) panel.RenameAsync(pane, r.Identity, text)
        }
    End Function

    ''' <summary>D1 consent dialog asked before attaching an Exchange device folder (slice 23-I / 23-M).</summary>
    Friend Shared Function ExchangeAttachQuestion(folderTitle As String) As QuestionDialog
        Return New QuestionDialog(ExchangeAttachDialogId,
                                  Localization.T("Ресурсы"),
                                  Localization.TF("Подключить папку «{0}»?", If(folderTitle, ""))) With {
            .Severity = Tone.Neutral,
            .HelpSurface = HelpSurfaceId,
            .Answers = New DialogAnswer() {
                New DialogAnswer("no", Localization.T("Нет"), AnswerRole.Cancel) With {
                    .Glyph = "nav.close",
                    .IsDefault = True
                },
                New DialogAnswer("yes", Localization.T("Да"), AnswerRole.Affirmative) With {
                    .Glyph = "action.confirm"
                }
            }
        }
    End Function

End Class
#End If
