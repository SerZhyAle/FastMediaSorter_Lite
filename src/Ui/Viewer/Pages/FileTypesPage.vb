#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>Page `file-types` (structure/v-settings-b.md section 9, slice 21-E).</summary>
Friend NotInheritable Class FileTypesPage
    Private Sub New()
    End Sub

    ''' <summary>Stand-in for content.file-types (ICON_MAP 6 row 13, not yet vendored in assets/glyphs).</summary>
    Private Const PageGlyph As String = "action.choose-file"

    Friend Shared Function Node(ctx As ViewerPageContext) As PageNode
        Return New PageNode("file-types", Localization.T("Типы файлов"), PageGlyph) With {
            .IdentityInk = "settingsNavFiles",
            .Purpose = Localization.T("Какие файлы показывает папка и какие файлы Windows открывает в этой программе. Отметьте форматы в списке: если отмечено всё, показываются все поддерживаемые."),
            .HelpId = "settings.file-types",
            .Content = Function() Build(ctx)}
    End Function

    Private Shared Function CurrentExtensionFilter(p As ModernViewerPreferences) As List(Of String)
        Return p.IncludedExtensionsForEditing().
            Split(";"c).
            Select(Function(item) item.Trim()).
            Where(Function(item) item.Length > 0).
            ToList()
    End Function

    Private Shared Function Build(ctx As ViewerPageContext) As ListPage
        Dim model As New ExtensionListModel(ctx.Host.SupportedExtensionGroups())
        Dim ticked As HashSet(Of String) = model.TickedOnOpen(CurrentExtensionFilter(ctx.Preferences.Invoke()))
        Dim liveRegistered As Boolean = ctx.Host.IsLiveBroadcastOpenWithRegistered()
        Dim refused As Func(Of String) = Function() Localization.T("Хотя бы один тип должен остаться отмеченным.")

        Dim storeTicks As Action =
            Sub()
                PageRows.Store(ctx, Sub(p) p.SetIncludedExtensionsFromEditing(model.StoredValue(ticked)))
                ctx.Host.ApplyMediaKindNavigation()
            End Sub

        Dim told As Func(Of CommandContext, Task) =
            Function(c)
                c.Session.Notify(Localization.TF("Отмечено {0} из {1}.", ticked.Count, model.Rows().Count), Tone.Neutral)
                Return c.Session.RefreshAsync()
            End Function

        Dim target As Func(Of CommandContext, IEnumerable(Of String)) =
            Function(c) If(c IsNot Nothing AndAlso c.SelectedKeys IsNot Nothing AndAlso c.SelectedKeys.Count > 0,
                           c.SelectedKeys,
                           model.Rows().Select(Function(r) r.Extension))

        Dim list As New ListSpec(Of ExtensionRow)(
            "extensions",
            Function(r) r.Extension,
            Function(ct) Task.FromResult(Of IReadOnlyList(Of ExtensionRow))(model.Rows())) With {
            .Filter = True,
            .MultiSelect = True,
            .Checked = Function(r) ticked.Contains(r.Extension),
            .SetChecked = Sub(r, value)
                              If value Then
                                  ticked.Add(r.Extension)
                              ElseIf ticked.Count = 1 AndAlso ticked.Contains(r.Extension) Then
                                  Return
                              Else
                                  ticked.Remove(r.Extension)
                              End If
                              storeTicks()
                          End Sub,
            .Facets = New ListFacet(Of ExtensionRow)() {
                New ListFacet(Of ExtensionRow)("kind", Localization.T("Вид"),
                    Function() New ChoiceItem() {New ChoiceItem(String.Empty, Localization.T("Все виды"))}.Concat(
                        model.KindIds().Select(Function(k) New ChoiceItem(k, Localization.T(k)))).ToArray(),
                    Function(r, kind) String.IsNullOrEmpty(kind) OrElse String.Equals(r.Kind, kind, StringComparison.Ordinal))},
            .Columns = New ListColumn(Of ExtensionRow)() {
                New ListColumn(Of ExtensionRow)("extension", Localization.T("Расширение"), Function(r) r.Extension) With {
                    .Required = True, .Weight = 1, .MinWidth = 100, .LtrValue = True},
                New ListColumn(Of ExtensionRow)("kind", Localization.T("Вид"), Function(r) Localization.T(r.Kind)) With {
                    .Weight = 2, .MinWidth = 140, .Priority = 1}},
            .Commands = New KitCommand() {
                New KitCommand("extensions-select-all", Localization.T("Отметить все"),
                    Function(c)
                        For Each e As String In target(c).ToArray()
                            ticked.Add(e)
                        Next
                        storeTicks()
                        Return told(c)
                    End Function) With {
                    .Place = CommandPlace.Bar,
                    .CanRun = Function(c) target(c).Any(Function(e) Not ticked.Contains(e))},
                New KitCommand("extensions-select-none", Localization.T("Снять все"),
                    Function(c)
                        For Each e As String In target(c).ToArray()
                            ticked.Remove(e)
                        Next
                        storeTicks()
                        Return told(c)
                    End Function) With {
                    .Place = CommandPlace.Bar,
                    .CanRun = Function(c) ticked.Except(target(c)).Any(),
                    .DisabledReason = Function(c) refused()}}}

        Return New ListPage With {
            .Above = New SettingGroup() {ContentGroup(ctx), AssociationsGroup(ctx, Function() liveRegistered, Sub(v) liveRegistered = v)},
            .List = list,
            .Refresh = Function(ct) Task.Run(Sub() liveRegistered = ctx.Host.IsLiveBroadcastOpenWithRegistered())}
    End Function

    Private Shared Function ContentGroup(ctx As ViewerPageContext) As SettingGroup
        Dim extHint As String = Localization.T("Расширения через пробел или точку с запятой, например .pdf;.txt. Без масок.")
        Dim check As Func(Of String, String) = Function(v) If(FileTypeRules.IsExtensionList(v), Nothing, extHint)

        Dim subfolders = PageRows.Bool(ctx, "include_subfolders", Localization.T("Просматривать вложенные папки"),
            Localization.T("Добавляет подходящие файлы из всех вложенных папок."),
            Function(p) p.IncludeSubfolders, Sub(p, v) p.IncludeSubfolders = v)
        subfolders.Key = "IncludeSubfolders"
        subfolders.DefaultValue = Function() False

        Dim docsNav = PageRows.Bool(ctx, "include_document_navigation", Localization.T("Сортировать документы"),
            Localization.T("Вместо картинки - имя, размер и дата. Клавиши сортировки работают как обычно."),
            Function(p) p.IncludeDocumentInNavigation,
            Sub(p, v)
                p.IncludeDocumentInNavigation = v
                ctx.Host.ApplyMediaKindNavigation()
            End Sub)
        docsNav.Key = "IncludeDocumentInNavigation"
        docsNav.DefaultValue = Function() False

        Dim docExts As New TextSetting("document_extensions", Localization.T("Расширения документов")) With {
            .Description = extHint,
            .Key = "DocumentExtensions",
            .LtrValue = True,
            .Lines = 2,
            .MaxLength = 1024,
            .Validate = check,
            .Read = Function() ctx.Preferences.Invoke().DocumentExtensions,
            .Write = Sub(v)
                         PageRows.Store(ctx, Sub(p) p.DocumentExtensions = v)
                         ctx.Host.ApplyMediaKindNavigation()
                     End Sub}

        Dim textMax = PageRows.Number(ctx, "text_preview_max_kb", Localization.T("Размер просмотра текста, КБ"),
            Localization.T("Читается только начало файла. Enter открывает файл целиком во внешнем редакторе."),
            ModernViewerPreferences.TextPreviewMaxKbMin, ModernViewerPreferences.TextPreviewMaxKbMax, 2048,
            Localization.T("КБ"), Function(p) p.TextPreviewMaxKb, Sub(p, v) p.TextPreviewMaxKb = v)
        textMax.Key = "TextPreviewMaxKb"

        Dim otherNav = PageRows.Bool(ctx, "sort_other_files", Localization.T("Сортировать другие файлы"),
            Localization.T("Включает прочие файлы в список папки для сортировки по клавишам."),
            Function(p) p.SortOtherFiles,
            Sub(p, v)
                p.SortOtherFiles = v
                ctx.Host.ApplyMediaKindNavigation()
            End Sub)
        otherNav.Key = "SortOtherFiles"
        otherNav.DefaultValue = Function() False

        Dim otherExts As New TextSetting("other_extensions", Localization.T("Расширения других файлов")) With {
            .Description = Localization.T("Список расширений прочих файлов в том же формате, без масок."),
            .Key = "OtherExtensions",
            .LtrValue = True,
            .Lines = 2,
            .MaxLength = 1024,
            .Validate = check,
            .Read = Function() ctx.Preferences.Invoke().OtherExtensions,
            .Write = Sub(v)
                         PageRows.Store(ctx, Sub(p) p.OtherExtensions = v)
                         ctx.Host.ApplyMediaKindNavigation()
                     End Sub}

        Return New SettingGroup("content", Localization.T("Что показывать в папке")) With {
            .InitiallyOpen = False,
            .Rows = New SettingBase() {subfolders, docsNav, docExts, textMax, otherNav, otherExts}}
    End Function

    Private Shared Function AssociationsGroup(ctx As ViewerPageContext,
                                              isLiveRegistered As Func(Of Boolean),
                                              setLiveRegistered As Action(Of Boolean)) As SettingGroup
        Dim mode As AssociationMode = AssociationUx.ModeFor(ctx.Host.IsPackagedApp())
        Dim associate As Func(Of String, Action, KitCommand) =
            Function(id As String, run As Action) New KitCommand(id, AssociationUx.Caption(mode),
                Function(c)
                    run()
                    Return Task.CompletedTask
                End Function) With {.Glyph = If(mode = AssociationMode.OpenWindowsSettings, "nav.open-external", "action.install")}

        Dim liveCommand As New KitCommand("live-open-with", Localization.T("Добавить в «Открыть с помощью»"),
            Function(c)
                Dim targetState As Boolean = Not isLiveRegistered()
                Dim ok As Boolean = ctx.Host.SetLiveBroadcastOpenWith(targetState)
                If ok Then
                    setLiveRegistered(targetState)
                Else
                    c.Session.Notify(Localization.T("Не удалось изменить запись в реестре"), Tone.Warning)
                End If
                Return c.Session.RefreshAsync()
            End Function) With {
            .LiveCaption = Function() If(isLiveRegistered(),
                                         Localization.T("Убрать из «Открыть с помощью»"),
                                         Localization.T("Добавить в «Открыть с помощью»"))}

        Return New SettingGroup("associations", Localization.T("Windows открывает в этой программе")) With {
            .InitiallyOpen = False,
            .Rows = New SettingBase() {
                New ActionSetting("image_associations", Localization.T("Форматы изображений")) With {
                    .Description = AssociationText(mode, video:=False),
                    .Commands = New KitCommand() {associate("associate-images", Sub() ctx.Host.AssociateAllImageFormats())}},
                New ActionSetting("video_associations", Localization.T("Форматы видео")) With {
                    .Description = AssociationText(mode, video:=True),
                    .Commands = New KitCommand() {associate("associate-video", Sub() ctx.Host.AssociateAllVideoFormats())}},
                New ActionSetting("live_open_with", Localization.T("Файлы .fmsbcast (live-трансляции)")) With {
                    .Description = Localization.T("Файлы .fmsbcast присылают телефон и часы, когда вещают звук. Если у них ещё нет программы по умолчанию, их будет открывать эта; чужую запись она не заменяет, а только появляется в меню «Открыть с помощью»."),
                    .Commands = New KitCommand() {liveCommand}},
                New BoolSetting("live_auto_cast", Localization.T("Принимать трансляции автоматически")) With {
                    .Description = Localization.T("Входящая трансляция с вашего устройства открывается без вопроса. Если выключено, перед началом воспроизведения программа спрашивает, принять ли её."),
                    .Key = "AutoAcceptLiveCast",
                    .DefaultValue = Function() False,
                    .VisibleWhen = Function() ExchangeFeatures.IsEnabled(),
                    .Read = Function() ctx.Preferences.Invoke().AutoAcceptLiveCast,
                    .Write = Sub(v) PageRows.Store(ctx, Sub(p) p.AutoAcceptLiveCast = v)}}}
    End Function

    Friend Shared Function AssociationText(mode As AssociationMode, video As Boolean) As String
        If mode = AssociationMode.OpenWindowsSettings Then
            If video Then
                Return Localization.T("Открывает параметры Windows, где эту программу можно выбрать для видео и аудио.")
            End If
            Return Localization.T("Открывает параметры Windows, где эту программу можно выбрать для изображений.")
        End If
        If video Then
            Return Localization.T("Регистрирует программу для открытия видео и аудио у текущего пользователя, без прав администратора.")
        End If
        Return Localization.T("Регистрирует программу для открытия изображений у текущего пользователя, без прав администратора.")
    End Function

End Class
#End If
