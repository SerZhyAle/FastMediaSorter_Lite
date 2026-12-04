#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>Page `history` (structure/v-settings-b.md section 10, slice 21-F).</summary>
Friend NotInheritable Class HistoryPage
    Private Sub New()
    End Sub

    ''' <summary>Byte-identical source of content.history (ICON_MAP 6 row 14).</summary>
    Private Const PageGlyph As String = "source.recent"

    Friend Shared Function Node(ctx As ViewerPageContext) As PageNode
        Return New PageNode("history", Localization.T("История"), PageGlyph) With {
            .IdentityInk = "settingsNavFiles",
            .Purpose = Localization.T("Недавние файлы и папки: откройте запись, удалите её или очистите список. Размер списков задаётся выше."),
            .HelpId = "settings.history",
            .Content = Function() Build(ctx)}
    End Function

    Private Shared Function Build(ctx As ViewerPageContext) As ListPage
        Dim repaint As Action = Sub() Return

        Dim filesLimit = PageRows.Number(ctx, "recent_files_limit", Localization.T("Размер истории файлов"), Nothing,
            0, 200, 50, Nothing, Function(p) p.RecentFilesLimit, Sub(p, v) p.RecentFilesLimit = v)
        filesLimit.Key = "RecentFilesLimit"

        Dim foldersLimit = PageRows.Number(ctx, "recent_folders_limit", Localization.T("Размер истории папок"), Nothing,
            0, 200, 100, Nothing, Function(p) p.RecentFoldersLimit, Sub(p, v) p.RecentFoldersLimit = v)
        foldersLimit.Key = "RecentFoldersLimit"

        Dim sizes As New SettingGroup("history", Localization.T("Размер и вид списка")) With {
            .InitiallyOpen = True,
            .Description = Localization.T("0 отключает сохранение новых записей."),
            .Rows = New SettingBase() {filesLimit, foldersLimit}}

        Return New ListPage With {
            .[Shared] = New SettingGroup() {sizes},
            .Views = New ListPageView() {
                View(ctx, folders:=False, notifyChanged:=Sub() repaint()),
                View(ctx, folders:=True, notifyChanged:=Sub() repaint())},
            .Subscribe = Function(changed)
                             repaint = changed
                             Return New Unsubscribe(Sub() repaint = Sub() Return)
                         End Function}
    End Function

    Private Shared Function Snapshot(ctx As ViewerPageContext) As RecentHistoryModel
        Return New RecentHistoryModel(ctx.Host.RecentFilesSnapshot(), ctx.Host.RecentFoldersSnapshot())
    End Function

    Private Shared Function Save(ctx As ViewerPageContext, model As RecentHistoryModel, c As CommandContext) As Task
        ctx.Host.ReplaceRecentHistory(model.Files(), model.Folders())
        Return c.Session.RefreshAsync()
    End Function

    Private Shared Function View(ctx As ViewerPageContext, folders As Boolean, notifyChanged As Action) As ListPageView
        Dim list As New ListSpec(Of HistoryRow)(
            If(folders, "recent-folders", "recent-files"),
            Function(r) r.Path,
            Function(ct)
                Dim rows As IReadOnlyList(Of HistoryRow) = Snapshot(ctx).Rows(folders)
                HistoryProbe.Request(rows.Select(Function(r) r.Path), notifyChanged)
                Return Task.FromResult(rows)
            End Function) With {
            .MultiSelect = False,
            .DefaultCommand = "history-open",
            .Empty = Function()
                         Dim p As ModernViewerPreferences = ctx.Preferences.Invoke()
                         Dim limit As Integer = If(folders, p.RecentFoldersLimit, p.RecentFilesLimit)
                         Dim emptyText As String = If(folders, Localization.T("Недавних папок нет."), Localization.T("Недавних файлов нет."))
                         Dim empty As New EmptyState(emptyText) With {.Glyph = PageGlyph}
                         If limit = 0 Then empty.Detail = Localization.T("Сохранение отключено: размер списка равен 0.")
                         Return empty
                     End Function,
            .Columns = New ListColumn(Of HistoryRow)() {
                New ListColumn(Of HistoryRow)("name", Localization.T("Имя"), Function(r) r.Name) With {
                    .Required = True, .Weight = 2, .MinWidth = 160, .Sortable = False,
                    .Tone = Function(r) If(HistoryProbe.IsMissing(r.Path) = True, Tone.Warning, Tone.Neutral)},
                New ListColumn(Of HistoryRow)("folder", Localization.T("Папка"), Function(r) r.Folder) With {
                    .Weight = 5, .Trim = ColumnTrim.Middle, .LtrValue = True, .Sortable = False}},
            .Commands = New KitCommand() {
                New KitCommand("history-open", Localization.T("Открыть"),
                    Function(c)
                        If c.SelectedKeys.Count > 0 Then ctx.Host.OpenHistoryEntry(c.SelectedKeys(0))
                        Return Task.CompletedTask
                    End Function) With {
                    .NeedsSelection = True, .SingleSelection = True, .Shortcut = "Enter", .Glyph = "nav.open-external",
                    .Place = CommandPlace.Bar Or CommandPlace.RowMenu},
                New KitCommand("history-remove", Localization.T("Удалить"),
                    Function(c)
                        Dim model As RecentHistoryModel = Snapshot(ctx)
                        model.Remove(c.SelectedKeys, folders)
                        Return Save(ctx, model, c)
                    End Function) With {
                    .NeedsSelection = True, .Shortcut = "Delete", .Glyph = "action.delete",
                    .Place = CommandPlace.Bar Or CommandPlace.RowMenu},
                New KitCommand("history-clear", Localization.T("Очистить"),
                    Function(c)
                        Dim model As RecentHistoryModel = Snapshot(ctx)
                        model.Clear(folders)
                        Return Save(ctx, model, c)
                    End Function) With {
                    .Rank = CommandRank.Destructive, .Glyph = "action.clear-all",
                    .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
                    .CanRun = Function(c) Snapshot(ctx).Rows(folders).Count > 0,
                    .Confirm = Function(c) KitAsk.ToQuestion(AskSpecs.ClearRecentList(folders))}}}

        Return New ListPageView(
            If(folders, "folders", "files"),
            If(folders, Localization.T("Папки"), Localization.T("Файлы")),
            list)
    End Function

    Private NotInheritable Class Unsubscribe
        Implements IDisposable
        Private ReadOnly _release As Action

        Friend Sub New(release As Action)
            _release = release
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            If _release IsNot Nothing Then _release.Invoke()
        End Sub
    End Class

End Class
#End If
