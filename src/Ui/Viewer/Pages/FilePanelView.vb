#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>The view menu of window <c>files</c> (slice 23-K): the rows that read and write the view, and the menu
''' of <c>cmd.view</c> that shows them.</summary>
Friend NotInheritable Class FilePanelView

    Friend Const Details As String = "details"
    Friend Const ListMode As String = "list"
    Friend Const Thumbnails As String = "thumbs"

    Private Sub New()
    End Sub

    ''' <summary>The mode a list shows for a stored value; a value nobody knows shows as the table.</summary>
    Friend Shared Function ShownMode(stored As String) As String
        If String.Equals(stored, ListMode, StringComparison.Ordinal) Then Return ListMode
        If String.Equals(stored, Thumbnails, StringComparison.Ordinal) Then Return Thumbnails
        Return Details
    End Function

    Friend Shared Function PresentationOf(stored As String) As ListPresentation
        Select Case ShownMode(stored)
            Case ListMode : Return ListPresentation.Compact
            Case Thumbnails : Return ListPresentation.Tiles
            Case Else : Return ListPresentation.Details
        End Select
    End Function

    ''' <summary>The options of the view menu. The view mode belongs to the pane, the rest to the window.</summary>
    Friend Shared Function Rows(ctx As ViewerPageContext, pane As PaneModel) As SettingBase()
        If ctx Is Nothing Then Throw New ArgumentNullException(NameOf(ctx))
        If pane Is Nothing Then Throw New ArgumentNullException(NameOf(pane))
        Dim panel As FilePanelController = pane.Controller

        Dim mode As New ChoiceSetting("view.mode", Localization.T("Режим отображения")) With {
            .Description = Localization.T("Как показывать файлы в этой панели"),
            .Key = If(String.Equals(pane.Id, "b", StringComparison.Ordinal), "FilesPaneModeB", "FilesPaneModeA"),
            .Style = ChoiceStyle.Radio,
            .Choices = Function() New ChoiceItem() {
                New ChoiceItem(Details, Localization.T("Таблица")),
                New ChoiceItem(ListMode, Localization.T("Список")),
                New ChoiceItem(Thumbnails, Localization.T("Миниатюры"))},
            .Read = Function() ShownMode(pane.ViewMode),
            .Write = Sub(value) panel.SetMode(pane, value),
            .DefaultValue = Function() Details}

        Dim thumbSize As New ChoiceSetting("view.thumb_size", Localization.T("Размер миниатюр")) With {
            .Description = Localization.T("Размер карточек в панели предварительного просмотра"),
            .Key = "PanelThumbnailSize",
            .Style = ChoiceStyle.Radio,
            .Choices = Function() ModernViewerPreferences.PanelThumbnailTiers.Select(
                Function(tier) New ChoiceItem(TierId(tier), TierId(tier))).ToArray(),
            .Read = Function() TierId(panel.ThumbnailTier()),
            .Write = Sub(value) panel.SetThumbnailSize(value),
            .DefaultValue = Function() TierId(FilePanelThumbnails.ResolveSize(New ModernViewerPreferences()))}

        Dim twoPanes As New BoolSetting("view.two_panes", Localization.T("Две панели")) With {
            .Description = Localization.T("Вторая панель для копирования и переноса между местами"),
            .Key = "FilesTwoPanes",
            .Read = Function() panel.TwoPanes,
            .Write = Sub(value) panel.SetTwoPanes(value),
            .DefaultValue = Function() False}

        Dim tree As New BoolSetting("view.tree", Localization.T("Дерево мест")) With {
            .Description = Localization.T("Список мест слева; без него переходить можно через строку пути и Alt+Up"),
            .Key = "FilesShowTree",
            .Read = Function() panel.ShowTree,
            .Write = Sub(value) panel.SetShowTree(value),
            .DefaultValue = Function() True}

        Dim hidden As New BoolSetting("view.hidden", Localization.T("Показывать скрытые и системные файлы")) With {
            .Description = Localization.T("Скрытые и системные файлы в списке"),
            .Key = "FileManagerShowHiddenFiles",
            .Read = Function() pane.ShowsHidden(),
            .Write = Sub(value) panel.SetShowHidden(pane, value),
            .DefaultValue = Function() False,
            .EnabledWhen = Function() pane.IsManagerMode,
            .DisabledReason = Function() NotInTriageText()}

        Dim content As New ChoiceSetting("view.content", Localization.T("Содержимое")) With {
            .Description = Localization.T("Какие файлы показывать в списке"),
            .Key = "FileManagerContentMode",
            .Style = ChoiceStyle.Radio,
            .Choices = Function() New ChoiceItem() {
                New ChoiceItem("media", Localization.T("Медиафайлы")),
                New ChoiceItem("documents", Localization.T("Медиа и документы")),
                New ChoiceItem("all", Localization.T("Все файлы"))},
            .Read = Function() ManagerContentPolicy.ModeToString(pane.ContentModeShown()),
            .Write = Sub(value) panel.SetContentMode(pane, value),
            .DefaultValue = Function() "media",
            .EnabledWhen = Function() pane.IsManagerMode,
            .DisabledReason = Function() NotInTriageText()}

        Return New SettingBase() {mode, twoPanes, tree, hidden, content, thumbSize}
    End Function

    Private Shared Function TierId(tier As Integer) As String
        Return tier.ToString(CultureInfo.InvariantCulture)
    End Function

    ''' <summary>The children of <c>cmd.view</c>: every row as a checkable menu row, and the three actions of the
    ''' view that store no option of their own.</summary>
    Friend Shared Function Menu(ctx As ViewerPageContext, pane As PaneModel) As KitCommand()
        Dim options As SettingBase() = Rows(ctx, pane)
        Dim panel As FilePanelController = pane.Controller

        Dim cycle As New KitCommand("view.cycle", Localization.T("Сменить вид"),
                                    Function(c) Done(Sub() panel.CycleView(pane))) With {
            .Shortcut = "Ctrl+L", .Hint = Localization.T("Переключить вид (Ctrl+L)")}

        Dim twoPanes As KitCommand = Switch(DirectCast(options(1), BoolSetting))
        twoPanes.Shortcut = "F9"
        twoPanes.StartsGroup = True

        Dim columns As New KitCommand("view.columns", Localization.T("Столбцы.."), Function(c) Task.CompletedTask) With {
            .Description = Localization.T("Какие столбцы показывать"),
            .Submenu = Function() FilePanelWindow.Columns(pane, False).Select(
                Function(column) ColumnSwitch(panel, pane, column)).ToArray()}

        Dim order As New KitCommand("view.order", Localization.T("Порядок просмотра"),
                                    Function(c) Done(Sub() pane.ShowListUnsorted())) With {
            .Description = Localization.T("Порядок файлов как в главном окне")}

        Dim hidden As KitCommand = Switch(DirectCast(options(3), BoolSetting))
        hidden.StartsGroup = True

        Return New KitCommand() {Choice(DirectCast(options(0), ChoiceSetting)), cycle, twoPanes,
                                 Switch(DirectCast(options(2), BoolSetting)), columns, order,
                                 Choice(DirectCast(options(5), ChoiceSetting)), hidden,
                                 Choice(DirectCast(options(4), ChoiceSetting))}
    End Function

    Private Shared Function NotInTriageText() As String
        Return Localization.T("Доступно в местах, а не в списке просмотра")
    End Function

    Private Shared Function Switch(row As BoolSetting) As KitCommand
        Dim command As New KitCommand(row.Id, row.Caption, Function(c) Done(Sub() row.Write.Invoke(Not row.Read.Invoke()))) With {
            .Description = row.Description,
            .Checked = Function() row.Read.Invoke()}
        Gate(command, row)
        Return command
    End Function

    Private Shared Function Choice(row As ChoiceSetting) As KitCommand
        Dim parent As New KitCommand(row.Id, row.Caption, Function(c) Task.CompletedTask) With {
            .Description = row.Description,
            .Submenu = Function() row.Choices.Invoke().Select(Function(item) Radio(row, item)).ToArray()}
        Gate(parent, row)
        Return parent
    End Function

    Private Shared Function Radio(row As ChoiceSetting, item As ChoiceItem) As KitCommand
        Dim command As New KitCommand(row.Id & "." & item.Id, item.Text,
                                      Function(c) Done(Sub() row.Write.Invoke(item.Id))) With {
            .Checked = Function() String.Equals(row.Read.Invoke(), item.Id, StringComparison.Ordinal)}
        Gate(command, row)
        Return command
    End Function

    Private Shared Function ColumnSwitch(panel As FilePanelController, pane As PaneModel,
                                         column As ListColumn(Of PanelFileRow)) As KitCommand
        Return New KitCommand("view.columns." & column.Id, column.Header,
                              Function(c) Done(Sub() panel.SetColumnVisible(
                                  column.Id, Not pane.IsColumnVisible(column.Id, column.DefaultVisible)))) With {
            .Checked = Function() pane.IsColumnVisible(column.Id, column.DefaultVisible),
            .CanRun = Function(c) Not column.Required,
            .DisabledReason = Function(c) If(column.Required, Localization.T("Этот столбец показывается всегда"), Nothing)}
    End Function

    Private Shared Sub Gate(command As KitCommand, row As SettingBase)
        If row.EnabledWhen Is Nothing Then Return
        command.CanRun = Function(c) row.EnabledWhen.Invoke()
        command.DisabledReason = Function(c) If(row.EnabledWhen.Invoke(), Nothing, row.DisabledReason?.Invoke())
    End Sub

    Private Shared Function Done(action As Action) As Task
        action.Invoke()
        Return Task.CompletedTask
    End Function

End Class

''' <summary>Slice 23-K: the options of the view, written to the preferences and shown at once.</summary>
Partial Friend NotInheritable Class FilePanelController

    ''' <summary>Writes the pane's mode and the nearest of the two older view values, which the x86 exe reads.</summary>
    Friend Sub SetMode(pane As PaneModel, mode As String)
        If pane Is Nothing Then Return
        If mode <> FilePanelView.Details AndAlso mode <> FilePanelView.ListMode AndAlso
           mode <> FilePanelView.Thumbnails Then Return
        pane.ViewMode = mode
        If Not _isProbe Then
            Dim prefs As ModernViewerPreferences = Preferences()
            If String.Equals(pane.Id, "b", StringComparison.Ordinal) Then
                prefs.FilesPaneModeB = mode
            Else
                prefs.FilesPaneModeA = mode
            End If
            Dim older As String = If(mode = FilePanelView.Thumbnails, "grid", "list")
            prefs.PanelViewMode = older
            prefs.FileManagerViewMode = older
        End If
        pane.ApplyViewMode()
        RaiseStateChanged()
    End Sub

    ''' <summary>Table, list, thumbnails and the table again.</summary>
    Friend Sub CycleView(pane As PaneModel)
        If pane Is Nothing Then Return
        Select Case FilePanelView.ShownMode(pane.ViewMode)
            Case FilePanelView.Details : SetMode(pane, FilePanelView.ListMode)
            Case FilePanelView.ListMode : SetMode(pane, FilePanelView.Thumbnails)
            Case Else : SetMode(pane, FilePanelView.Details)
        End Select
    End Sub

    ''' <summary>The size is one for the window; the tiles on screen ask for their pictures again.</summary>
    Friend Sub SetThumbnailSize(value As String)
        Dim tier As Integer
        If Not Integer.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, tier) Then Return
        tier = ModernViewerPreferences.SnapPanelThumbnailSize(tier)
        If tier <= 0 Then Return
        If _isProbe Then
            _probeThumbnailSize = tier
        Else
            Preferences().PanelThumbnailSize = tier
        End If
        _paneA.ReloadPictures()
        _paneB.ReloadPictures()
        RaiseStateChanged()
    End Sub

    Friend Sub SetShowTree(value As Boolean)
        If ShowTree = value Then Return
        If Not _isProbe Then Preferences().FilesShowTree = value
        ShowTree = value
        RaiseStateChanged()
    End Sub

    ''' <summary>The choice wins over a resource's own setting for the folder on screen in this pane; the other pane
    ''' goes back to what its place says.</summary>
    Friend Sub SetShowHidden(pane As PaneModel, value As Boolean)
        If pane Is Nothing Then Return
        If Not _isProbe Then Preferences().FileManagerShowHiddenFiles = value
        pane.HiddenOverride = value
        OtherPane(pane).HiddenOverride = Nothing
        RefilterPanes()
    End Sub

    Friend Sub SetContentMode(pane As PaneModel, value As String)
        If pane Is Nothing Then Return
        Dim mode As ManagerContentMode = ManagerContentPolicy.ParseMode(value)
        If Not _isProbe Then Preferences().FileManagerContentMode = ManagerContentPolicy.ModeToString(mode)
        pane.ContentOverride = mode
        OtherPane(pane).ContentOverride = Nothing
        RefilterPanes()
    End Sub

    ''' <summary>The two panes keep one column set.</summary>
    Friend Sub SetColumnVisible(columnId As String, visible As Boolean)
        _paneA.SetColumnVisible(columnId, visible)
        _paneB.SetColumnVisible(columnId, visible)
        RaiseStateChanged()
    End Sub

    Private Sub RefilterPanes()
        Dim first As Task = _paneA.RefilterAsync()
        Dim second As Task = _paneB.RefilterAsync()
        RaiseStateChanged()
    End Sub

End Class

''' <summary>Slice 23-K: what one pane keeps for its view.</summary>
Partial Friend NotInheritable Class PaneModel

    Private _viewMode As String
    Private _unfiltered As IReadOnlyList(Of ManagerEntry)
    Private _modeChanged As Action
    Private _columnShown As Func(Of String, Boolean)
    Private _showColumn As Action(Of String, Boolean)
    Private _showUnsorted As Action
    Private _reloadPictures As Action

    Friend Property ViewMode As String
        Get
            If _viewMode Is Nothing Then
                If _controller.IsProbe Then
                    _viewMode = FilePanelView.Details
                Else
                    Dim prefs As ModernViewerPreferences = _controller.Preferences()
                    _viewMode = If(String.Equals(_id, "b", StringComparison.Ordinal),
                                   prefs.FilesPaneModeB, prefs.FilesPaneModeA)
                End If
            End If
            Return _viewMode
        End Get
        Set(value As String)
            _viewMode = value
        End Set
    End Property

    ''' <summary>Set by the view menu for the folder on screen; a move to another folder drops it.</summary>
    Friend Property HiddenOverride As Boolean?

    Friend Property ContentOverride As ManagerContentMode?

    Friend Function ShowsHidden() As Boolean
        Return ManagerViewState.ShowHidden(HiddenOverride, _nav.Current?.Place, _controller.Resources,
                                           _controller.Preferences().FileManagerShowHiddenFiles)
    End Function

    Friend Function ContentModeShown() As ManagerContentMode
        Return ManagerViewState.ContentMode(ContentOverride, _nav.Current?.Place, _controller.Resources,
                                            _controller.Preferences().FileManagerContentMode)
    End Function

    ''' <summary>Binds the list on screen: its presentation, its columns and its pictures.</summary>
    Friend Sub BindView(modeChanged As Action, columnShown As Func(Of String, Boolean),
                        showColumn As Action(Of String, Boolean), showUnsorted As Action, reloadPictures As Action)
        _modeChanged = modeChanged
        _columnShown = columnShown
        _showColumn = showColumn
        _showUnsorted = showUnsorted
        _reloadPictures = reloadPictures
    End Sub

    Friend Sub ApplyViewMode()
        _modeChanged?.Invoke()
    End Sub

    ''' <summary>The old panel read the stored view each time it entered a place, so a change made in Settings
    ''' meanwhile shows without opening the window again.</summary>
    Private Sub ReadStoredViewMode()
        Dim shown As String = _viewMode
        If shown Is Nothing Then Return
        _viewMode = Nothing
        If Not String.Equals(shown, ViewMode, StringComparison.Ordinal) Then ApplyViewMode()
    End Sub

    Friend Sub ReloadPictures()
        _reloadPictures?.Invoke()
    End Sub

    Friend Function IsColumnVisible(columnId As String, declared As Boolean) As Boolean
        Return If(_columnShown Is Nothing, declared, _columnShown.Invoke(columnId))
    End Function

    Friend Sub SetColumnVisible(columnId As String, visible As Boolean)
        _showColumn?.Invoke(columnId, visible)
    End Sub

    Friend Sub ShowListUnsorted()
        If _showUnsorted Is Nothing Then
            ShowViewingOrder()
        Else
            _showUnsorted.Invoke()
        End If
    End Sub

    ''' <summary>Filters the folder on screen again, without reading it a second time.</summary>
    Friend Async Function RefilterAsync() As Task
        If Not _isManagerMode OrElse _unfiltered Is Nothing OrElse _nav.Current Is Nothing Then Return
        ShowEntries()
        If _refreshListAsync IsNot Nothing Then Await _refreshListAsync.Invoke()
        UpdateStatusText(_selectedCount)
        _controller.RaiseStateChanged()
    End Function

    Private Sub ShowEntries()
        Dim filtered As List(Of ManagerEntry) = ManagerContentPolicy.Filter(_unfiltered, ContentModeShown(), ShowsHidden())
        Dim fresh As List(Of PanelFileRow) = ManagerEntry.RowsOf(filtered)
        _entryByIdentity.Clear()
        For i As Integer = 0 To fresh.Count - 1
            _entryByIdentity(fresh(i).Identity) = filtered(i)
        Next
        _listModel.Load(fresh)
    End Sub

End Class
#End If
