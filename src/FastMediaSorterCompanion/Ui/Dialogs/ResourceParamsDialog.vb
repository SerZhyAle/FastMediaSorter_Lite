Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Security
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

Friend Enum ResourceParamsMode
    Add
    Edit
End Enum

''' <summary>D5 `resource-params`: one shared folder, added or edited (structure/sm-folders.md section 5).
''' Every row is a draft row; nothing is written before the save.</summary>
Friend NotInheritable Class ResourceParamsDialog

    Private ReadOnly _ctx As ManagerPageContext
    Private ReadOnly _row As FolderRow                 ' Nothing when a folder is added
    Private ReadOnly _initial As ShareRootParams
    Private ReadOnly _initialPath As String
    Private ReadOnly _draft As New DraftValues()
    Private _pinCleared As Boolean
    Private _typedPin As String = ""
    Private _result As FolderCommandResult
    Private _savedPath As String = ""

    Private Sub New(ctx As ManagerPageContext, row As FolderRow, mode As ResourceParamsMode, prefill As String)
        _ctx = ctx
        _row = If(mode = ResourceParamsMode.Edit, row, Nothing)
        _initialPath = If(_row Is Nothing, FolderPageSource.Normalize(prefill), _row.HostPath)
        _initial = If(_row Is Nothing OrElse _row.Params Is Nothing, ctx.DefaultParamsFor(_initialPath), _row.Params)
    End Sub

    ''' <summary>Shows the editor and, after a save, reports what happened and selects the folder.</summary>
    Friend Shared Async Function OpenAsync(session As IPageSession, ctx As ManagerPageContext, row As FolderRow,
                                           mode As ResourceParamsMode, Optional prefill As String = "") As Task
        If session Is Nothing Then Return
        If mode = ResourceParamsMode.Edit AndAlso row Is Nothing Then Return
        Dim editor As New ResourceParamsDialog(ctx, row, mode, prefill)
        Dim outcome As DialogOutcome = Await session.ShowAsync(editor.Build())
        Dim result As FolderCommandResult = editor._result
        If outcome Is Nothing OrElse Not outcome.IsAffirmative OrElse result Is Nothing Then Return
        If result.NetworkFolder Then Await session.ShowAsync(NetworkNotice())
        Await ctx.ShowFolderResultAsync(session, result)
        ' A failed apply or a refused folder was just told above: the success line would replace it.
        If mode = ResourceParamsMode.Add AndAlso Not result.ApplyFailed AndAlso
           (result.Outcome Is Nothing OrElse result.Outcome.Refused.Length = 0) Then
            session.Notify(Localization.TF("Папка «{0}» добавлена.", Localization.LtrValue(editor._savedPath)), Tone.Ok)
        End If
        Await ctx.SelectFolderAsync(session, editor._savedPath)
    End Function

    ''' <summary>The dialog alone, for the probe scenes; saving goes through the context's folder commands.</summary>
    Friend Shared Function Create(ctx As ManagerPageContext, row As FolderRow, mode As ResourceParamsMode,
                                  Optional prefill As String = "") As EditorDialog
        Return New ResourceParamsDialog(ctx, row, mode, prefill).Build()
    End Function

    ''' <summary>Told once when a network folder was added that the service cannot read.</summary>
    Friend Shared Function NetworkNotice() As QuestionDialog
        Return New QuestionDialog("folders-network-notice", Localization.T("Папка недоступна службе"),
                                  HostingText.FolderNoAccessTip()) With {
            .Severity = Tone.Warning,
            .Answers = New DialogAnswer() {
                New DialogAnswer("close", Localization.T("Закрыть"), AnswerRole.Cancel) With {.IsDefault = True}}}
    End Function

    Private Function Build() As EditorDialog
        Dim adding As Boolean = _row Is Nothing
        Dim title As String = If(adding, Localization.T("Добавление ресурса"),
            Localization.TF("Параметры ресурса - {0}",
                            If(String.IsNullOrEmpty(_row?.Name), FolderText.DisplayName(_initialPath), _row?.Name)))
        Return New EditorDialog("resource-params", title,
                                New SettingGroup() {MainGroup(), ScanGroup(), AccessGroup(), MediaGroup()},
                                Function(values, cancel) SaveAsync(values)) With {
            .SaveCaption = If(adding, Localization.T("Добавить"), Localization.T("Сохранить")),
            .Width = DialogWidth.Wide,
            .HelpSurface = "share-root-params",
            .InitialFocus = If(adding, "resource.path", "resource.label"),
            .Draft = _draft}
    End Function

    Private Function MainGroup() As SettingGroup
        Dim pathRow As SettingBase
        If _row Is Nothing Then
            pathRow = New PathSetting("resource.path", Localization.T("Папка на этом ПК")) With {
                .PathKind = PathKind.Folder, .MustExist = True,
                .Description = Localization.T("Папка, которую увидит телефон."),
                .Read = Function() _initialPath,
                .Write = Sub(v)
                         End Sub,
                .Validate = Function(v) If(_ctx.Folders.Contains(v), Localization.T("Эта папка уже в списке."), Nothing)}
        Else
            pathRow = New InfoSetting("resource.path", Localization.T("Папка на этом ПК")) With {
                .Description = Localization.T("Путь нельзя изменить: чтобы раздать другую папку, добавьте её и уберите эту."),
                .Value = Function() Localization.LtrValue(_initialPath), .IsData = True}
        End If

        Dim name As String = If(_initialPath.Length = 0, "", FolderText.DisplayName(_initialPath))
        Return New SettingGroup("main", Localization.T("Ресурс")) With {
            .Collapsible = False,
            .Rows = New SettingBase() {
                pathRow,
                Line("resource.label", Localization.T("Название на телефоне"),
                     Localization.T("Как ресурс называется в приложении. Пусто = имя папки."),
                     ResourceParamsDraft.DisplayLabel(_initial, name)),
                Pick("resource.profile", Localization.T("Тип ресурса"),
                     Localization.T("Как приложение покажет папку и какие файлы возьмёт (напр. «Видеотека» - только видео)."),
                     ChoiceStyle.DropDown, ResourceParamsDraft.ProfileTokens(ResourceParamsDraft.ProfileIndex(_initial)),
                     Function() ProfileChoices()),
                Line("resource.comment", Localization.T("Комментарий"),
                     Localization.T("Заметка к ресурсу; уходит телефону в коде подключения и в файле .fmscfg."),
                     _initial.Comment)}}
    End Function

    Private Function ScanGroup() As SettingGroup
        Dim subItems As BoolSetting = Flag("resource.subitems", Localization.T("Показывать подпапки как элементы"),
            Localization.T("Вложенные папки показываются отдельными элементами списка."), _initial.ShowSubfoldersAsItems)
        subItems.EnabledWhen = Function() Drafted("resource.scansub", _initial.ScanSubdirectories)
        Return New SettingGroup("scan", Localization.T("Что показывать")) With {
            .Collapsible = False,
            .Rows = New SettingBase() {
                Flag("resource.scansub", Localization.T("Сканировать подпапки"),
                     Localization.T("Телефон видит файлы и во вложенных папках."), _initial.ScanSubdirectories),
                subItems,
                Flag("resource.hidden", Localization.T("Показывать скрытые файлы"),
                     Localization.T("Файлы с атрибутом «скрытый» тоже видны телефону."), _initial.ShowHiddenFiles),
                Flag("resource.allfiles", Localization.T("Все файлы (не только медиа)"),
                     Localization.T("Телефон видит любые файлы папки, а не только изображения, видео и другие медиа."), _initial.AllFiles),
                New NumberSetting("resource.slide", Localization.T("Слайд-шоу, секунд")) With {
                    .Description = Localization.T("Как часто листать фото в слайд-шоу на телефоне."),
                    .Minimum = 1, .Maximum = 3600,
                    .Read = Function() Math.Max(1, Math.Min(3600, _initial.SlideshowInterval)),
                    .Write = Sub(v)
                             End Sub}}}
    End Function

    Private Function AccessGroup() As SettingGroup
        Dim softRo As BoolSetting = Flag("resource.softro",
            Localization.T("Публиковать как «только чтение» - подсказка приложению (сервер не блокирует)"),
            Localization.T("Приложение спрячет кнопки изменения, но сервер запись не запрещает. На папку-получатель не действует."),
            _initial.SoftReadOnly)
        softRo.EnabledWhen = Function() Drafted("resource.access", ResourceParamsDraft.AccessChoice(_initial)) <>
                                        ResourceParamsDraft.AccessDestination
        Return New SettingGroup("access", Localization.T("Доступ")) With {
            .Collapsible = False,
            .Description = Localization.T("По умолчанию телефон может добавлять, переименовывать и удалять файлы в папке."),
            .Rows = New SettingBase() {
                Pick("resource.access", Localization.T("Доступ телефона к папке"), Nothing, ChoiceStyle.Radio,
                     ResourceParamsDraft.AccessChoice(_initial), Function() AccessChoices()),
                softRo,
                New SecretSetting("resource.pin", Localization.T("PIN для ресурса")) With {
                    .Description = PinDescription(),
                    .ClearCaption = Localization.T("Снять PIN"),
                    .HasValue = Function() Not _pinCleared AndAlso Not String.IsNullOrEmpty(_initial.AccessPin),
                    .Write = Sub(v)
                             End Sub,
                    .Clear = Sub() _pinCleared = True}}}
    End Function

    ''' <summary>The explanation shown beside the resource PIN field.</summary>
    Friend Shared Function PinDescription() As String
        Return Localization.T("Если задан PIN, другие устройства попросят его перед открытием папки.")
    End Function

    Private Function MediaGroup() As SettingGroup
        Dim rows As New List(Of SettingBase)()
        For Each each_token As String In ResourceParamsDraft.MediaTokens
            Dim token As String = each_token
            rows.Add(Flag("resource.media." & token, MediaCaption(token), Nothing, _initial.MediaTypes.Contains(token)))
        Next
        Return New SettingGroup("media", Localization.T("Точный набор типов")) With {
            .InitiallyOpen = False,
            .Description = Localization.T("Необязательно. Пусто = решает тип."),
            .Summary = Function() MediaWords(ChosenMedia()),
            .Rows = rows.ToArray()}
    End Function

    Private Async Function SaveAsync(values As DraftValues) As Task(Of DraftResult)
        Dim path As String = If(_row Is Nothing,
                                FolderPageSource.Normalize(Drafted("resource.path", _initialPath)), _row.HostPath)
        If path.Length = 0 Then Return DraftResult.Refused(Localization.T("Укажите папку."), "resource.path")
        If _row Is Nothing AndAlso _ctx.Folders.Contains(path) Then
            Return DraftResult.Refused(Localization.T("Эта папка уже в списке."), "resource.path")
        End If
        Dim commands As FolderCommands = _ctx.Folders.Commands
        If commands Is Nothing OrElse (_row Is Nothing AndAlso Not _ctx.CanChangeFolders) Then
            Return DraftResult.Refused(Localization.T("Не удалось связаться с компаньоном."))
        End If

        ' A taken secret is gone from the draft: keep it for a second try after a refusal.
        Using secret As SecureString = values.TakeSecret("resource.pin")
            If secret IsNot Nothing AndAlso secret.Length > 0 Then
                _typedPin = New System.Net.NetworkCredential(String.Empty, secret).Password
            End If
        End Using
        Dim pin As String = If(_typedPin.Length > 0, _typedPin,
                               If(_pinCleared, "", If(_initial.AccessPin, "")))

        Dim after As ShareRootParams = ResourceParamsDraft.Apply(
            _initial.Clone(),
            Drafted("resource.access", ResourceParamsDraft.AccessChoice(_initial)),
            Drafted("resource.softro", _initial.SoftReadOnly),
            Drafted("resource.label", ResourceParamsDraft.DisplayLabel(_initial, FolderText.DisplayName(path))),
            FolderText.DisplayName(path),
            Drafted("resource.profile", ResourceParamsDraft.ProfileTokens(ResourceParamsDraft.ProfileIndex(_initial))),
            ChosenMedia(),
            Drafted("resource.scansub", _initial.ScanSubdirectories),
            Drafted("resource.subitems", _initial.ShowSubfoldersAsItems),
            Drafted("resource.hidden", _initial.ShowHiddenFiles),
            Drafted("resource.allfiles", _initial.AllFiles),
            Drafted("resource.comment", _initial.Comment),
            pin,
            Drafted("resource.slide", _initial.SlideshowInterval))

        Dim result As FolderCommandResult
        If _row Is Nothing Then
            result = Await commands.AddAsync(path, after, _ctx.ServerFeaturesOn)
        Else
            result = Await commands.SaveParamsAsync(path, _initial, after)
        End If
        If Not String.IsNullOrEmpty(result.Refusal) Then Return DraftResult.Refused(result.Refusal, "resource.path")
        If Not result.Done Then Return DraftResult.Refused(Localization.T("Не удалось сохранить ресурс."))
        _result = result
        _savedPath = path
        Return DraftResult.Applied
    End Function

    ' The value the user left in a row: the draft's when the row was edited, else the one it started with.
    Private Function Drafted(Of T)(rowId As String, initial As T) As T
        Return If(_draft.IsChanged(rowId), _draft.Get(Of T)(rowId), initial)
    End Function

    Private Function ChosenMedia() As List(Of String)
        Return ResourceParamsDraft.MediaTokens.
            Where(Function(token) Drafted("resource.media." & token, _initial.MediaTypes.Contains(token))).ToList()
    End Function

    ''' <summary>The chosen media types in words, or «по типу» when the profile decides.</summary>
    Friend Shared Function MediaWords(types As IEnumerable(Of String)) As String
        Dim words As List(Of String) = ResourceParamsDraft.MediaTokens.
            Where(Function(token) types IsNot Nothing AndAlso types.Contains(token)).
            Select(Function(token) MediaCaption(token)).ToList()
        Return If(words.Count = 0, Localization.T("по типу"), String.Join(", ", words))
    End Function

    Private Shared Function MediaCaption(token As String) As String
        Select Case token
            Case "image" : Return Localization.T("Изображения")
            Case "video" : Return Localization.T("Видео")
            Case "audio" : Return Localization.T("Аудио")
            Case "gif" : Return "GIF"
            Case "text" : Return Localization.T("Текст")
            Case "pdf" : Return "PDF"
            Case "epub" : Return "EPUB"
            Case "office" : Return "Office"
            Case Else : Return token
        End Select
    End Function

    ' In the order of ResourceParamsDraft.ProfileTokens.
    Private Shared Function ProfileChoices() As ChoiceItem()
        Dim captions As String() = {
            Localization.T("Обычная папка"), Localization.T("Аудиотека"), Localization.T("Видеотека"),
            Localization.T("Фотохранилище"), Localization.T("Документы"), Localization.T("Все файлы")}
        Return ResourceParamsDraft.ProfileTokens.Select(Function(token, i) New ChoiceItem(token, captions(i))).ToArray()
    End Function

    Private Shared Function AccessChoices() As ChoiceItem()
        Return New ChoiceItem() {
            New ChoiceItem(ResourceParamsDraft.AccessReadWrite, Localization.T("Чтение и запись")) With {
                .Description = Localization.T("Телефон может добавлять, переименовывать и удалять файлы.")},
            New ChoiceItem(ResourceParamsDraft.AccessReadOnly, Localization.T("Только чтение - сервер запрещает изменения")) With {
                .Description = Localization.T("Настоящий запрет: сервер физически не даёт телефону менять файлы.")},
            New ChoiceItem(ResourceParamsDraft.AccessDestination, Localization.T("Папка-получатель")) With {
                .Description = Localization.T("В неё можно копировать и переносить с телефона. Папка станет доступна на запись; ресурс попадёт в список получателей. Цвет метки выберет приложение.")}}
    End Function

    Private Shared Function Flag(id As String, caption As String, description As String, initial As Boolean) As BoolSetting
        Return New BoolSetting(id, caption) With {
            .Description = description,
            .Read = Function() initial,
            .Write = Sub(v)
                     End Sub}
    End Function

    Private Shared Function Line(id As String, caption As String, description As String, initial As String) As TextSetting
        Dim text As String = If(initial, "")
        Return New TextSetting(id, caption) With {
            .Description = description,
            .Read = Function() text,
            .Write = Sub(v)
                     End Sub}
    End Function

    Private Shared Function Pick(id As String, caption As String, description As String, style As ChoiceStyle,
                                 initial As String, choices As Func(Of ChoiceItem())) As ChoiceSetting
        Return New ChoiceSetting(id, caption) With {
            .Description = description,
            .Style = style,
            .Choices = choices,
            .Read = Function() initial,
            .Write = Sub(v)
                     End Sub}
    End Function

End Class
