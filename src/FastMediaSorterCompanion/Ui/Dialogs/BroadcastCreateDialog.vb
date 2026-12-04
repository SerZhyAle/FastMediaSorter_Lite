Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Globalization
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>D5 «Создать трансляцию» (FMSWIN-0393 stage 16-C; structure/sm-broadcasts.md section 4).</summary>
Friend NotInheritable Class BroadcastCreateDialog

    Private Sub New()
    End Sub

    ''' <summary>created receives the new broadcast before the dialog closes (DialogOutcome carries no object, KIT_API 5.1).</summary>
    Friend Shared Function Create(ctx As ManagerPageContext,
                                  path As String,
                                  created As Action(Of WorkerBroadcast),
                                  Optional isFolderOverride As Boolean? = Nothing,
                                  Optional lanOnlyOverride As Boolean? = Nothing) As EditorDialog
        Dim isFolder As Boolean = If(isFolderOverride.HasValue, isFolderOverride.Value, BroadcastCreateRequest.IsFolderTarget(path))
        Dim lanOnly As Boolean = If(lanOnlyOverride.HasValue, lanOnlyOverride.Value,
                                    If(ctx IsNot Nothing AndAlso ctx.BroadcastLanOnlyDefault IsNot Nothing,
                                       ctx.BroadcastLanOnlyDefault.Invoke(),
                                       BroadcastCreateRequest.LanOnlyDefault()))
        Dim defaultTitle As String = BroadcastCreateRequest.DefaultTitle(path, isFolder)
        Dim defaultLifetime As String = CStr(If(lanOnly, BroadcastCreateRequest.Ttl24h, BroadcastCreateRequest.Ttl1h))
        Dim defaultExternal As Boolean = Not lanOnly

        Dim d As New DraftValues()
        Dim external As Func(Of Boolean) =
            Function() If(d.IsChanged("bc_external"), d.Get(Of Boolean)("bc_external"), defaultExternal)

        Dim main As New SettingGroup("main", "") With {
            .Collapsible = False,
            .Rows = New SettingBase() {
                New InfoSetting("bc_target_folder", Localization.T("Папка")) With {
                    .Value = Function() Localization.LtrValue(path), .IsData = True,
                    .VisibleWhen = Function() isFolder},
                New InfoSetting("bc_target_file", Localization.T("Файл")) With {
                    .Value = Function() Localization.LtrValue(path), .IsData = True,
                    .VisibleWhen = Function() Not isFolder},
                New TextSetting("bc_title", Localization.T("Название канала")) With {
                    .Read = Function() defaultTitle,
                    .MaxLength = 200},
                New ChoiceSetting("bc_lifetime", Localization.T("Срок действия")) With {
                    .Style = ChoiceStyle.DropDown,
                    .Choices = Function() New ChoiceItem() {
                        New ChoiceItem(CStr(BroadcastCreateRequest.Ttl24h), Localization.T("24 часа")),
                        New ChoiceItem(CStr(BroadcastCreateRequest.Ttl1h), Localization.T("1 час")),
                        New ChoiceItem(CStr(BroadcastCreateRequest.Ttl7d), Localization.T("7 дней")),
                        New ChoiceItem(CStr(BroadcastCreateRequest.TtlUntilRevoked), Localization.T("До отзыва"))},
                    .Read = Function() defaultLifetime},
                New InfoSetting("bc_lifetime_hint", "") With {
                    .Value = Function() Localization.T("Через интернет лучше выбирать короткий срок: 1 час."),
                    .VisibleWhen = external},
                New BoolSetting("bc_recursive", Localization.T("Включая подпапки")) With {
                    .Description = Localization.T("В трансляцию войдут файлы подпапок."),
                    .Read = Function() False,
                    .VisibleWhen = Function() isFolder},
                New BoolSetting("bc_external", Localization.T("Также через интернет")) With {
                    .Description = Localization.T("Ссылка будет работать и за пределами вашей сети."),
                    .Read = Function() defaultExternal},
                New InfoSetting("bc_external_warning", "") With {
                    .Value = Function() Localization.T("Внимание: HTTP-трафик не шифруется. Содержимое и токен трансляции будут передаваться в открытом виде."),
                    .Tone = Function() Tone.Danger,
                    .VisibleWhen = external}}}

        Return New EditorDialog("broadcast_create", Localization.T("Создать трансляцию"), New SettingGroup() {main},
            Async Function(values As DraftValues, ct As CancellationToken) As Task(Of DraftResult)
                Dim rawTitle As String = If(values.IsChanged("bc_title"), values.Get(Of String)("bc_title"), defaultTitle)
                Dim title As String = If(rawTitle, "").Trim()
                Dim rawLifetime As String = If(values.IsChanged("bc_lifetime"), values.Get(Of String)("bc_lifetime"), defaultLifetime)
                Dim ttl As Long = BroadcastCreateRequest.Ttl24h
                Long.TryParse(rawLifetime, NumberStyles.Integer, CultureInfo.InvariantCulture, ttl)
                Dim recursive As Boolean = isFolder AndAlso If(values.IsChanged("bc_recursive"), values.Get(Of Boolean)("bc_recursive"), False)
                Dim incExternal As Boolean = If(values.IsChanged("bc_external"), values.Get(Of Boolean)("bc_external"), defaultExternal)

                Dim request As New BroadcastCreateRequest With {
                    .TargetPath = path,
                    .IsFolder = isFolder,
                    .Title = If(title.Length = 0, defaultTitle, title),
                    .TtlSeconds = ttl,
                    .Recursive = recursive,
                    .IncludeExternal = incExternal}

                Dim runner As Func(Of BroadcastCreateRequest, WorkerStatus, CancellationToken, Task(Of BroadcastCreateOutcome)) =
                    If(ctx IsNot Nothing AndAlso ctx.BroadcastCreateRunAsync IsNot Nothing,
                       ctx.BroadcastCreateRunAsync,
                       AddressOf BroadcastCreateFlow.RunAsync)
                Dim status As WorkerStatus = If(ctx IsNot Nothing, ctx.Broadcasts.Status, Nothing)
                Dim outcome As BroadcastCreateOutcome = Await runner(request, status, ct)
                If Not outcome.Ok Then Return DraftResult.Refused(outcome.Refusal)
                created?.Invoke(outcome.Broadcast)
                Return DraftResult.Applied
            End Function) With {
            .SaveCaption = Localization.T("Транслировать"),
            .HelpSurface = "share-broadcast-create",
            .Width = DialogWidth.Medium,
            .Draft = d,
            .InitialFocus = "bc_title",
            .SelectAllOnFocus = True,
            .SaveIsDestructive = Function(v) False,
            .Resizable = False}
    End Function

End Class
