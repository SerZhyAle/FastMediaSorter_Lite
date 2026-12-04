#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>The dialogs of window files (slice 23-M; structure/v-filepanel.md 5.1-5.4). Each is a declaration over
''' facts taken before it opens; none opens another dialog and none starts an operation.</summary>
Friend NotInheritable Class FilePanelDialogs

    Friend Const DestinationId As String = "dest"
    Friend Const ArchiveId As String = "zip"
    Friend Const NameId As String = "name"
    Friend Const PinId As String = "pin"
    Friend Const ArchiveFolderRow As String = "zip.destination"
    Friend Const ArchiveNameRow As String = "zip.name"
    Friend Const ArchiveDeleteRow As String = "zip.delete"
    Friend Const LeafRow As String = "name.leaf"

    Private Const PlaceSeparator As String = ": "

    ' Typed text that names no allowed place stays in its row under this place, so saving is refused instead of
    ' falling back to the folder shown before.
    Private Shared ReadOnly NoPlace As New ManagerPlace("", "", ResourceKind.Local, "")

    ''' <summary>What the archive editor answers: the folder and name of the ZIP and whether the originals go after
    ''' it is proven.</summary>
    Friend NotInheritable Class ArchiveChoice
        Friend Sub New(target As ManagerLocation, fileName As String, deleteOriginals As Boolean)
            Me.Target = target
            Me.FileName = fileName
            Me.DeleteOriginals = deleteOriginals
        End Sub

        Friend ReadOnly Property Target As ManagerLocation
        Friend ReadOnly Property FileName As String
        Friend ReadOnly Property DeleteOriginals As Boolean
    End Class

    Private Sub New()
    End Sub

    Friend Shared Function UnwritableText() As String
        Return Localization.T("Сюда записать нельзя: выберите другую папку")
    End Function

    ' ---- destinations ----

    ''' <summary>The one allowed place the text means, else Nothing. «place: path» names the place; a bare path counts
    ''' only while exactly one place accepts it, so two servers with the same root are never confused.</summary>
    Friend Shared Function ResolveDestination(places As IReadOnlyList(Of ManagerPlace), typed As String) As ManagerLocation
        Dim text As String = If(typed, "").Trim()
        If text.Length = 0 Then Return Nothing
        Dim found As List(Of ManagerLocation) = places.
            Where(Function(p) text.StartsWith(p.Title & PlaceSeparator, StringComparison.Ordinal)).
            Select(Function(p) Accepted(p, text.Substring(p.Title.Length + PlaceSeparator.Length))).
            Where(Function(l) l IsNot Nothing).ToList()
        If found.Count = 0 Then
            found = places.Select(Function(p) Accepted(p, text)).Where(Function(l) l IsNot Nothing).ToList()
        End If
        Return If(found.Count = 1, found(0), Nothing)
    End Function

    ''' <summary>The text that stands for a location and resolves back to it: the path, with the place's title in
    ''' front while another allowed place accepts the same path.</summary>
    Friend Shared Function TypedPath(places As IReadOnlyList(Of ManagerPlace), location As ManagerLocation) As String
        If location Is Nothing Then Return ""
        Dim path As String = location.DirectoryPath
        Dim own As ManagerPlace = places.FirstOrDefault(Function(p) String.Equals(p.Id, location.Place.Id, StringComparison.Ordinal))
        If own Is Nothing OrElse Not places.Where(Function(p) Accepted(p, path) IsNot Nothing).Skip(1).Any() Then Return path
        Return own.Title & PlaceSeparator & path
    End Function

    Private Shared Function Accepted(place As ManagerPlace, path As String) As ManagerLocation
        Dim normalized As String = Nothing
        If ManagerDestinationRules.Validate(place, path, normalized) IsNot Nothing Then Return Nothing
        Return New ManagerLocation(place, normalized)
    End Function

    Private Shared Function RuleRefusal(place As ManagerPlace, typed As String) As String
        Dim normalized As String = Nothing
        Return ManagerDestinationRules.Validate(place, typed, normalized)
    End Function

    ' Nothing when the text means exactly one allowed place; the path rule's sentence when no place accepts it.
    Private Shared Function DestinationRefusal(places As IReadOnlyList(Of ManagerPlace), typed As String) As String
        If ResolveDestination(places, typed) IsNot Nothing Then Return Nothing
        Dim reasons As List(Of String) = places.Select(Function(p) RuleRefusal(p, typed)).ToList()
        Return If(reasons.Count > 0 AndAlso reasons.All(Function(r) r IsNot Nothing), reasons(0), UnwritableText())
    End Function

    Friend Shared Function Destination(places As IReadOnlyList(Of ManagerPlace), current As ManagerLocation,
                                       kind As ManagerCommandKind) As PickerDialog
        Dim accept As String = If(kind = ManagerCommandKind.Move,
                                  Localization.T("Переместить сюда"), Localization.T("Копировать сюда"))
        Return New PickerDialog(DestinationId, Localization.T("Папка назначения"), PickerKind.Path) With {
            .HelpSurface = "manager-destination",
            .Width = DialogWidth.Wide,
            .PathKind = PathKind.Folder,
            .Initial = TypedPath(places, current),
            .KnownPlaces = Function() places.Select(
                Function(p) New ChoiceItem(TypedPath(places, ManagerLocation.AtRoot(p)), p.Title)).ToArray(),
            .Validate = Function(typed) DestinationRefusal(places, typed),
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel),
                New DialogAnswer("act", accept, AnswerRole.Affirmative) With {.IsDefault = True}}}
    End Function

    ' ---- archive ----

    ''' <summary>«Обзор..» (the system folder dialog, local places only), then one picker per allowed place.</summary>
    Friend Shared Function ArchivePickers(places As IReadOnlyList(Of ManagerPlace)) As ValuePicker(Of ManagerLocation)()
        Dim disks As ManagerPlace() = places.Where(Function(p) p.Kind = ResourceKind.Local).ToArray()
        Dim pickers As New List(Of ValuePicker(Of ManagerLocation)) From {
            New ValuePicker(Of ManagerLocation)("zip.pick.browse", Localization.T("Обзор.."),
                Function(session, current) Task.FromResult(BrowseFolder(disks, session.OwnerHandle))) With {
                .DisabledReason = Function() If(disks.Length = 0, UnwritableText(), Nothing)}}
        For index As Integer = 0 To places.Count - 1
            Dim place As ManagerPlace = places(index)
            pickers.Add(New ValuePicker(Of ManagerLocation)("zip.pick." & index.ToString(CultureInfo.InvariantCulture), place.Title,
                Function(session, current) Task.FromResult(ManagerLocation.AtRoot(place))))
        Next
        Return pickers.ToArray()
    End Function

    ' Nothing = cancelled. A folder outside the allowed disks is kept as typed text, so the row says why not.
    Private Shared Function BrowseFolder(disks As IReadOnlyList(Of ManagerPlace), owner As IntPtr) As ManagerLocation
        Dim picker As New Microsoft.Win32.OpenFolderDialog()
        Dim window As System.Windows.Window = Nothing
        If owner <> IntPtr.Zero Then
            window = TryCast(System.Windows.Interop.HwndSource.FromHwnd(owner)?.RootVisual, System.Windows.Window)
        End If
        Dim accepted As Boolean? = If(window Is Nothing, picker.ShowDialog(), picker.ShowDialog(window))
        If Not accepted.GetValueOrDefault() OrElse String.IsNullOrEmpty(picker.FolderName) Then Return Nothing
        Return If(ResolveDestination(disks, picker.FolderName), New ManagerLocation(NoPlace, picker.FolderName))
    End Function

    ''' <summary>The verified ZIP editor. Delete-originals is off, and disabled with its reason where the source place
    ''' does not delete. <paramref name="choose"/> receives the checked answer; the operation starts after the frame
    ''' closes.</summary>
    Friend Shared Function Archive(places As IReadOnlyList(Of ManagerPlace), target As ManagerLocation, defaultName As String,
                                   sourceKind As ResourceKind, canDelete As Boolean,
                                   pickers As ValuePicker(Of ManagerLocation)(),
                                   choose As Action(Of ArchiveChoice)) As EditorDialog
        Dim folder As New PickSetting(Of ManagerLocation)(ArchiveFolderRow, Localization.T("Папка назначения")) With {
            .Read = Function() target,
            .Display = Function(l) TypedPath(places, l),
            .Parse = Function(text) If(ResolveDestination(places, text), New ManagerLocation(NoPlace, text)),
            .Validate = Function(l) If(l Is Nothing OrElse l.Place Is NoPlace, UnwritableText(), Nothing),
            .Pickers = pickers}
        Dim fileName As New TextSetting(ArchiveNameRow, Localization.T("Введите имя:")) With {
            .Read = Function() defaultName,
            .Validate = Function(text) ManagerArchiveRules.ValidName(sourceKind, text),
            .LtrValue = True}
        Dim deleteAfter As New BoolSetting(ArchiveDeleteRow, Localization.T("Удалить оригиналы после проверки архива")) With {
            .Read = Function() False,
            .Description = Localization.T("Оригиналы удаляются только после того, как архив записан и прочитан обратно; по одному, не рекурсивно"),
            .EnabledWhen = Function() canDelete,
            .DisabledReason = Function() If(canDelete, Nothing, ManagerCommandPlanner.ReasonText(ManagerFailure.Permission))}
        Dim save As Func(Of DraftValues, CancellationToken, Task(Of DraftResult)) =
            Function(values, ct)
                Dim into As ManagerLocation = values.Get(Of ManagerLocation)(ArchiveFolderRow)
                If into Is Nothing OrElse into.Place Is NoPlace Then
                    Return Task.FromResult(DraftResult.Refused(UnwritableText(), ArchiveFolderRow))
                End If
                ' The name is judged again by the rules of the place chosen, which may differ from the source's.
                Dim leaf As String = values.Get(Of String)(ArchiveNameRow)
                Dim refusal As String = ManagerArchiveRules.ValidName(into.Place.Kind, leaf)
                If refusal IsNot Nothing Then Return Task.FromResult(DraftResult.Refused(refusal, ArchiveNameRow))
                choose.Invoke(New ArchiveChoice(into, leaf, canDelete AndAlso values.Get(Of Boolean)(ArchiveDeleteRow)))
                Return Task.FromResult(DraftResult.Applied)
            End Function
        Dim group As New SettingGroup("zip", String.Empty) With {
            .Collapsible = False,
            .Rows = New SettingBase() {folder, fileName, deleteAfter}}
        Return New EditorDialog(ArchiveId, Localization.T("Создать ZIP"), New SettingGroup() {group}, save) With {
            .HelpSurface = "manager-archive",
            .Width = DialogWidth.Wide,
            .Resizable = True,
            .SaveCaption = Localization.T("Создать ZIP"),
            .InitialFocus = ArchiveNameRow}
    End Function

    ' ---- name and PIN ----

    ''' <summary>The name of a new folder, or a new name where the list has no cell editor.</summary>
    Friend Shared Function LeafName(kind As ManagerCommandKind, initial As String, placeKind As ResourceKind,
                                    choose As Action(Of String)) As EditorDialog
        Dim isRename As Boolean = kind = ManagerCommandKind.Rename
        Dim title As String = If(isRename, Localization.T("Переименовать"), Localization.T("Новая папка"))
        Dim leaf As New TextSetting(LeafRow, Localization.T("Введите имя:")) With {
            .Read = Function() initial,
            .Validate = Function(text) If(ManagerCommandPlanner.ValidLeaf(placeKind, text), Nothing,
                                          ManagerCommandPlanner.ReasonText(ManagerFailure.InvalidName))}
        Dim save As Func(Of DraftValues, CancellationToken, Task(Of DraftResult)) =
            Function(values, ct)
                choose.Invoke(values.Get(Of String)(LeafRow))
                Return Task.FromResult(DraftResult.Applied)
            End Function
        Dim group As New SettingGroup("name", String.Empty) With {
            .Collapsible = False,
            .Rows = New SettingBase() {leaf}}
        Return New EditorDialog(NameId, title, New SettingGroup() {group}, save) With {
            .HelpSurface = FilePanelWindow.HelpSurfaceId,
            .SaveCaption = If(isRename, Localization.T("Переименовать"), Localization.T("Создать")),
            .InitialFocus = LeafRow,
            .SelectAllOnFocus = True}
    End Function

    ''' <summary>The PIN of a locked device folder: masked, no reveal control, nothing kept. The PIN goes to
    ''' <paramref name="attach"/>, which returns Nothing when the folder is attached, else the sentence to show.</summary>
    Friend Shared Function DevicePin(folderTitle As String,
                                     attach As Func(Of String, CancellationToken, Task(Of String))) As SecretDialog
        Dim check As Func(Of String, CancellationToken, Task(Of String)) =
            Function(secret, ct)
                Dim refusal As String = ResourceCredentialRules.Check(secret, pinMode:=True)
                Return If(refusal Is Nothing, attach.Invoke(secret, ct), Task.FromResult(refusal))
            End Function
        Return New SecretDialog(PinId, Localization.T("PIN-код ресурса"),
                                Localization.TF("Введите PIN-код для «{0}»", folderTitle), check) With {
            .Width = DialogWidth.Medium,
            .FieldCaption = Localization.T("PIN-код:"),
            .MinLength = 0,
            .AcceptCaption = Localization.T("Подключиться"),
            .HelpSurface = FilePanelWindow.HelpSurfaceId}
    End Function

    ' ---- probe scenes ----

    ''' <summary>The catalog scenes over fixed sample facts: a scene never reads the machine's places.</summary>
    Friend Shared Function Scenes() As DialogScene()
        Return New DialogScene() {
            New DialogScene(DestinationId, FilePanelWindow.WindowId,
                            Function(state) SampleDestination(state)) With {.States = {"default", "invalid"}},
            New DialogScene(ArchiveId, FilePanelWindow.WindowId,
                            Function(state) SampleArchive(state)) With {.States = {"default", "invalid", "nodelete"}},
            New DialogScene(NameId, FilePanelWindow.WindowId,
                            Function(state) LeafName(ManagerCommandKind.Rename, If(Invalid(state), "CON", "IMG_0001.jpg"),
                                                     ResourceKind.Local, Sub(leaf) Return)) With {.States = {"default", "invalid"}},
            New DialogScene(PinId, FilePanelWindow.WindowId,
                            Function(state) SamplePin(state)) With {.States = {"default", "invalid"}}}
    End Function

    Private Shared Function Invalid(state As String) As Boolean
        Return String.Equals(state, "invalid", StringComparison.Ordinal)
    End Function

    Private Shared Function SamplePlaces() As ManagerPlace()
        Dim server As New ResourceDescriptor With {
            .Id = "res-nas", .Kind = ResourceKind.Sftp, .DisplayName = "NAS Photos", .Host = "nas.local", .Port = 22,
            .UserName = "alex", .RootPath = "/photos"}
        Return New ManagerPlace() {ManagerPlace.ForDrive("C:\", "C:"), ManagerPlace.ForDrive("D:\", "D:"),
                                   ManagerPlace.ForResource(server)}
    End Function

    Private Shared Function SampleLocation(places As ManagerPlace(), state As String) As ManagerLocation
        If Invalid(state) Then Return New ManagerLocation(NoPlace, "\\other\share\folder")
        Return New ManagerLocation(places(1), "D:\Photos\2026")
    End Function

    Private Shared Function SampleDestination(state As String) As PickerDialog
        Dim places As ManagerPlace() = SamplePlaces()
        Return Destination(places, SampleLocation(places, state), ManagerCommandKind.Move)
    End Function

    Private Shared Function SampleArchive(state As String) As EditorDialog
        Dim places As ManagerPlace() = SamplePlaces()
        Return Archive(places, SampleLocation(places, state), If(Invalid(state), "photos?.zip", "Archive-20261201-101112.zip"),
                       ResourceKind.Local, Not String.Equals(state, "nodelete", StringComparison.Ordinal),
                       ArchivePickers(places), Sub(choice) Return)
    End Function

    Private Shared Function SamplePin(state As String) As SecretDialog
        Dim dialog As SecretDialog = DevicePin("Camera", Function(secret, ct) Task.FromResult(Of String)(Nothing))
        If Invalid(state) Then dialog.InitialMessage = ExchangeResourceText.AttachFailure(ExchangeAttachOutcome.AgentUnavailable)
        Return dialog
    End Function

End Class
#End If
