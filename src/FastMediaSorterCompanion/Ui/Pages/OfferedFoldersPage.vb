Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Threading
Imports Sza.UiKit.Model

''' <summary>
''' Local-only kit screen "What is open to my devices" (WINDOW.md 0.29 section 4b, REMOTE-CONTROL 0.29
''' rule 33 P10a). Immediate apply: no Save, OK, Apply, or Refresh buttons. Opening changes nothing.
''' Uses declarative Sza.UiKit.Model descriptors only (Theme.* palette roles).
''' </summary>
Friend NotInheritable Class OfferedFoldersPage

    Friend Const WindowId As String = ExternalControlElementIds.OfferedScreen
    Private Const AddDriveDialogId As String = ExternalControlElementIds.OfferedAddDrive
    Private Const AddFolderDialogId As String = ExternalControlElementIds.OfferedAddFolder
    Private Const RenameDialogId As String = ExternalControlKeys.OfferedRename
    Private Const RowDriveId As String = "offered.drive"
    Private Const RowNameId As String = "offered.name"

    Private Sub New()
    End Sub

    Private Shared Function W(key As String) As String
        Return ExternalControlWords.Text(key)
    End Function

    ''' <summary>Standalone single-page kit window for managing personal-mode offered drives and folders.</summary>
    Friend Shared Function Window(ctx As ManagerPageContext) As WindowSpec
        Return New WindowSpec(WindowId, Function() W(ExternalControlKeys.OfferedScreen),
                              Function() NavTree.[Single](Node(ctx))) With {
            .Kind = WindowKind.SinglePage,
            .Modal = False,
            .CloseOnEscape = True,
            .DefaultWidth = 720,
            .DefaultHeight = 560,
            .MinWidth = 560,
            .MinHeight = 420,
            .PlacementKey = "Share_OfferedWindowBounds",
            .HelpSurface = "share-main",
            .Searchable = False,
            .FirstPage = WindowId}
    End Function

    Friend Shared Function Node(ctx As ManagerPageContext) As PageNode
        Return New PageNode(WindowId, W(ExternalControlKeys.OfferedScreen), "content.folder") With {
            .IdentityInk = "settingsNavResources",
            .Purpose = W(ExternalControlKeys.OfferedList),
            .Part = "sharing",
            .HelpId = "share-main.folders",
            .Content = Function() Build(ctx)}
    End Function

    Friend Shared Function Build(ctx As ManagerPageContext) As SettingsPage
        Dim model As PersonalOfferedManager = ManagerOf(ctx)

        Dim newDriveGroup As New SettingGroup(ExternalControlElementIds.OfferedNewDriveOffer, String.Empty) With {
            .Collapsible = False,
            .ShowHeader = False,
            .ShowRowCount = False,
            .HideWhenEmpty = True,
            .VisibleWhen = Function() model.PendingNewDrives().Count > 0,
            .DynamicRows = Function() PendingDriveRows(model)}

        Dim listGroup As New SettingGroup(ExternalControlElementIds.OfferedList, W(ExternalControlKeys.OfferedList)) With {
            .Collapsible = False,
            .InitiallyOpen = True,
            .DynamicRows = Function() EntryRows(model),
            .Commands = New KitCommand() {
                New KitCommand(ExternalControlElementIds.OfferedAddDrive, W(ExternalControlKeys.OfferedAddDrive),
                               Function(c) OpenAddDriveAsync(c.Session, model)) With {
                    .Glyph = "action.add",
                    .Rank = CommandRank.Primary},
                New KitCommand(ExternalControlElementIds.OfferedAddFolder, W(ExternalControlKeys.OfferedAddFolder),
                               Function(c) OpenAddFolderAsync(c.Session, model)) With {
                    .Glyph = "content.folder"},
                New KitCommand(ExternalControlElementIds.OfferedAddAllDrives, W(ExternalControlKeys.OfferedAddAllDrives),
                               Async Function(c)
                                   Dim res As PersonalOfferedEditResult = Await model.AddAllDrivesAsync()
                                   If Not res.Ok AndAlso res.ErrorText.Length > 0 Then c.Session?.Notify(res.ErrorText, Tone.Warning)
                                   If c.Session IsNot Nothing Then Await c.Session.RefreshAsync()
                               End Function) With {
                    .Glyph = "action.add",
                    .Visible = Function() model.CanAddAllDrives()},
                New KitCommand(ExternalControlElementIds.OfferedShowAllDrives, W(ExternalControlKeys.OfferedShowAllDrives),
                               Async Function(c)
                                   Dim res As PersonalOfferedEditResult = Await model.ShowAllDrivesAgainAsync()
                                   If Not res.Ok AndAlso res.ErrorText.Length > 0 Then c.Session?.Notify(res.ErrorText, Tone.Warning)
                                   If c.Session IsNot Nothing Then Await c.Session.RefreshAsync()
                               End Function) With {
                    .Glyph = "action.refresh",
                    .Visible = Function() model.EffectiveStateKind() = PersonalOfferedStateKind.Edited}}}

        Return New SettingsPage With {
            .ShowRowCounts = False,
            .RefreshEvery = TimeSpan.FromSeconds(5),
            .Subscribe = Function(changed) Subscribe(model, changed),
            .Commands = New KitCommand() {
                New KitCommand(ExternalControlKeys.Close, W(ExternalControlKeys.Close),
                               Function(c)
                                   c.Session?.CloseWindow(Nothing)
                                   Return Task.CompletedTask
                               End Function) With {.Glyph = "action.cancel"}},
            .Groups = New SettingGroup() {newDriveGroup, listGroup}}
    End Function

    ' --- dynamic rows (read-only: never mutate model or store) ----------------------------------------------

    Private Shared Function PendingDriveRows(model As PersonalOfferedManager) As SettingBase()
        Dim pending As IReadOnlyList(Of PersonalOfferedDrive) = model.PendingNewDrives()
        If pending.Count = 0 Then Return Array.Empty(Of SettingBase)()
        Dim rows As New List(Of SettingBase)(pending.Count)
        For i As Integer = 0 To pending.Count - 1
            Dim drive As PersonalOfferedDrive = pending(i)
            Dim driveRoot As String = drive.RootPath
            Dim prompt As String = ExternalControlWords.TextF(ExternalControlKeys.OfferedNewDriveOffer, Localization.LtrValue(driveRoot))
            If drive.IsCloud Then prompt &= " - " & W(ExternalControlKeys.OfferedCloudMark)
            Dim suffix As String = (i + 1).ToString(Globalization.CultureInfo.InvariantCulture)
            rows.Add(New ActionSetting(ExternalControlElementIds.OfferedNewDriveOffer & "." & suffix, prompt) With {
                .Commands = New KitCommand() {
                    New KitCommand(ExternalControlElementIds.OfferedNewDriveOffer & ".add." & suffix, Localization.T("Добавить"),
                                   Async Function(c)
                                       Dim res As PersonalOfferedEditResult = Await model.AddDriveAsync(driveRoot)
                                       If Not res.Ok AndAlso res.ErrorText.Length > 0 Then c.Session?.Notify(res.ErrorText, Tone.Warning)
                                       If c.Session IsNot Nothing Then Await c.Session.RefreshAsync()
                                   End Function) With {.Glyph = "action.add"},
                    New KitCommand(ExternalControlElementIds.OfferedNewDriveOffer & ".dismiss." & suffix, Localization.T("Не сейчас"),
                                   Function(c)
                                       model.DismissNewDriveOffer(driveRoot)
                                       Return If(c.Session Is Nothing, Task.CompletedTask, c.Session.RefreshAsync())
                                   End Function) With {.Glyph = "action.cancel"}}})
        Next
        Return rows.ToArray()
    End Function

    Private Shared Function EntryRows(model As PersonalOfferedManager) As SettingBase()
        Dim entries As IReadOnlyList(Of PersonalOfferedEntry) = model.ResolveEntries()
        If entries.Count = 0 Then
            Return New SettingBase() {
                New InfoSetting(ExternalControlElementIds.OfferedEmpty, String.Empty) With {
                    .Value = Function() W(ExternalControlKeys.OfferedEmpty)}}
        End If
        Dim rows As New List(Of SettingBase)(entries.Count)
        For i As Integer = 0 To entries.Count - 1
            Dim entry As PersonalOfferedEntry = entries(i)
            Dim oneBased As Integer = i + 1
            Dim hostPath As String = entry.HostPath
            Dim caption As String = entry.DisplayCaption()
            Dim description As String = If(String.Equals(caption, hostPath, StringComparison.OrdinalIgnoreCase),
                                           Nothing,
                                           Localization.LtrValue(hostPath))
            ' The state is said in words too: a tinted button alone does not tell which drive is read-only.
            If entry.IsReadOnly Then
                Dim state As String = W(ExternalControlKeys.OfferedReadOnly)
                description = If(description Is Nothing, state, description & " - " & state)
            End If
            Dim rowEntry As PersonalOfferedEntry = entry.Clone()
            rows.Add(New ActionSetting(ExternalControlElementIds.OfferedEntry(oneBased), caption) With {
                .Description = description,
                .Commands = New KitCommand() {
                    New KitCommand(ExternalControlElementIds.OfferedEntryReadOnly(oneBased), W(ExternalControlKeys.OfferedReadOnly),
                                   Async Function(c)
                                       Dim res As PersonalOfferedEditResult = Await model.SetReadOnlyAsync(hostPath, Not IsEntryReadOnly(model, hostPath))
                                       If Not res.Ok AndAlso res.ErrorText.Length > 0 Then c.Session?.Notify(res.ErrorText, Tone.Warning)
                                       If c.Session IsNot Nothing Then Await c.Session.RefreshAsync()
                                   End Function) With {
                        .Glyph = "status.locked",
                        .Checked = Function() IsEntryReadOnly(model, hostPath)},
                    New KitCommand(ExternalControlElementIds.OfferedEntryRename(oneBased), W(ExternalControlKeys.OfferedRename),
                                   Function(c) OpenRenameAsync(c.Session, model, rowEntry)) With {
                        .Glyph = "action.edit"},
                    New KitCommand(ExternalControlElementIds.OfferedEntryRemove(oneBased), W(ExternalControlKeys.OfferedRemove),
                                   Async Function(c)
                                       Dim res As PersonalOfferedEditResult = Await model.RemoveAsync(hostPath)
                                       If Not res.Ok AndAlso res.ErrorText.Length > 0 Then c.Session?.Notify(res.ErrorText, Tone.Warning)
                                       If c.Session IsNot Nothing Then Await c.Session.RefreshAsync()
                                   End Function) With {
                        .Glyph = "action.delete",
                        .Rank = CommandRank.Destructive}}})
            If model.CloudDriveAt(hostPath) IsNot Nothing Then AddCloudRows(rows, model, hostPath, oneBased)
        Next
        Return rows.ToArray()
    End Function

    ''' <summary>Its cloud mark stays; the note and the allow button go after the agreement.</summary>
    Private Shared Sub AddCloudRows(rows As List(Of SettingBase), model As PersonalOfferedManager, hostPath As String, oneBased As Integer)
        rows.Add(New InfoSetting(ExternalControlElementIds.OfferedEntryCloud(oneBased), String.Empty) With {
            .Value = Function() W(ExternalControlKeys.OfferedCloudMark)})
        If Not model.IsCloudClosed(hostPath) Then Return
        rows.Add(New ActionSetting(ExternalControlElementIds.OfferedEntryCloudNote(oneBased), W(ExternalControlKeys.OfferedCloudNote)) With {
            .Commands = New KitCommand() {
                New KitCommand(ExternalControlElementIds.OfferedEntryCloudAllow(oneBased), W(ExternalControlKeys.OfferedCloudAllow),
                               Async Function(c)
                                   Dim res As PersonalOfferedEditResult = Await model.AllowCloudAsync(hostPath)
                                   If Not res.Ok AndAlso res.ErrorText.Length > 0 Then c.Session?.Notify(res.ErrorText, Tone.Warning)
                                   If c.Session IsNot Nothing Then Await c.Session.RefreshAsync()
                               End Function) With {.Glyph = "action.add"}}})
    End Sub

    ''' <summary>Read at each use: a drawn row outlives the click that changed its entry.</summary>
    Private Shared Function IsEntryReadOnly(model As PersonalOfferedManager, hostPath As String) As Boolean
        Return model.ResolveEntries().Any(Function(e) e.IsReadOnly AndAlso String.Equals(e.HostPath, hostPath, StringComparison.OrdinalIgnoreCase))
    End Function

    ' --- dialogs (Friend factories registered in FolderDialogScenes for M23) --------------------------------

    Friend Shared Function AddDriveDialog(model As PersonalOfferedManager) As EditorDialog
        Dim available As IReadOnlyList(Of PersonalOfferedDrive) = model.AvailableDrivesToAdd()
        Dim selectedRoot As String = If(available.Count > 0, available(0).RootPath, "")
        Dim draft As New DraftValues()
        Dim driveChoices As Func(Of ChoiceItem()) =
            Function() available.Select(Function(d) New ChoiceItem(d.RootPath,
                If(d.IsCloud, d.DisplayLabel() & " - " & W(ExternalControlKeys.OfferedCloudMark), d.DisplayLabel()))).ToArray()

        Dim grp As New SettingGroup("options", String.Empty) With {
            .Collapsible = False,
            .Rows = New SettingBase() {
                New ChoiceSetting(RowDriveId, Localization.T("Диск")) With {
                    .Style = ChoiceStyle.DropDown,
                    .Choices = driveChoices,
                    .Read = Function() selectedRoot,
                    .Write = Sub(v) selectedRoot = If(v, "")}}}

        Return New EditorDialog(AddDriveDialogId, W(ExternalControlKeys.OfferedAddDrive), New SettingGroup() {grp},
                                Async Function(values, ct)
                                    Dim target As String = If(values IsNot Nothing AndAlso values.IsChanged(RowDriveId),
                                                              values.Get(Of String)(RowDriveId),
                                                              selectedRoot)
                                    Dim res As PersonalOfferedEditResult = Await model.AddDriveAsync(target)
                                    If Not res.Ok Then Return DraftResult.Refused(res.ErrorText, RowDriveId)
                                    Return DraftResult.Applied
                                End Function) With {
            .SaveCaption = Localization.T("Добавить"),
            .Width = DialogWidth.Narrow,
            .Draft = draft,
            .InitialFocus = RowDriveId}
    End Function

    Friend Shared Function AddFolderDialog(model As PersonalOfferedManager) As PickerDialog
        Return New PickerDialog(AddFolderDialogId, W(ExternalControlKeys.OfferedAddFolder), PickerKind.Path) With {
            .PathKind = PathKind.Folder,
            .Validate = Function(picked)
                            Dim canonical As String = ""
                            Dim refusal As PersonalOfferedPathRefusal = PersonalOfferedPathRefusal.None
                            If Not PersonalOfferedPathGuard.ValidateOfferedRoot(picked, canonical, refusal) Then
                                Return PersonalOfferedManager.RefusalMessage(refusal)
                            End If
                            Return Nothing
                        End Function}
    End Function

    Friend Shared Function RenameDialog(model As PersonalOfferedManager, entry As PersonalOfferedEntry) As EditorDialog
        Dim hostPath As String = If(entry Is Nothing, "", entry.HostPath)
        Dim currentName As String = If(entry Is Nothing, "", entry.DisplayCaption())
        Dim draft As New DraftValues()

        Dim grp As New SettingGroup("options", String.Empty) With {
            .Collapsible = False,
            .Rows = New SettingBase() {
                New TextSetting(RowNameId, Localization.T("Новое имя")) With {
                    .Description = Localization.T("Имя, которое увидят ваши связанные устройства. Пусто = имя папки или диска."),
                    .Read = Function() currentName,
                    .Write = Sub(v) currentName = If(v, "")}}}

        Return New EditorDialog(RenameDialogId, W(ExternalControlKeys.OfferedRename), New SettingGroup() {grp},
                                Async Function(values, ct)
                                    Dim nextName As String = If(values IsNot Nothing AndAlso values.IsChanged(RowNameId),
                                                                values.Get(Of String)(RowNameId),
                                                                currentName)
                                    Dim res As PersonalOfferedEditResult = Await model.RenameAsync(hostPath, nextName)
                                    If Not res.Ok Then Return DraftResult.Refused(res.ErrorText, RowNameId)
                                    Return DraftResult.Applied
                                End Function) With {
            .SaveCaption = W(ExternalControlKeys.OfferedRename),
            .Width = DialogWidth.Narrow,
            .Draft = draft,
            .InitialFocus = RowNameId,
            .SelectAllOnFocus = True}
    End Function

    Private Shared Async Function OpenAddDriveAsync(session As IPageSession, model As PersonalOfferedManager) As Task
        If session Is Nothing Then Return
        If model.AvailableDrivesToAdd().Count = 0 Then
            session.Notify(Localization.T("Все подключённые диски уже есть в списке."))
            Return
        End If
        Dim outcome As DialogOutcome = Await session.ShowAsync(AddDriveDialog(model))
        If outcome IsNot Nothing AndAlso outcome.IsAffirmative Then Await session.RefreshAsync()
    End Function

    Private Shared Async Function OpenAddFolderAsync(session As IPageSession, model As PersonalOfferedManager) As Task
        If session Is Nothing Then Return
        Dim outcome As DialogOutcome = Await session.ShowAsync(AddFolderDialog(model))
        If outcome Is Nothing OrElse Not outcome.IsAffirmative OrElse String.IsNullOrWhiteSpace(outcome.Picked) Then Return
        Dim res As PersonalOfferedEditResult = Await model.AddFolderAsync(outcome.Picked)
        If Not res.Ok AndAlso res.ErrorText.Length > 0 Then session.Notify(res.ErrorText, Tone.Warning)
        Await session.RefreshAsync()
    End Function

    Private Shared Async Function OpenRenameAsync(session As IPageSession, model As PersonalOfferedManager, entry As PersonalOfferedEntry) As Task
        If session Is Nothing OrElse entry Is Nothing Then Return
        Dim outcome As DialogOutcome = Await session.ShowAsync(RenameDialog(model, entry))
        If outcome IsNot Nothing AndAlso outcome.IsAffirmative Then Await session.RefreshAsync()
    End Function

    ' --- helpers --------------------------------------------------------------------------------------------

    Private Shared Function ManagerOf(ctx As ManagerPageContext) As PersonalOfferedManager
        If ctx IsNot Nothing AndAlso ctx.OfferedFolders IsNot Nothing Then Return ctx.OfferedFolders
        If ctx IsNot Nothing AndAlso ctx.IsFixture Then
            Return New PersonalOfferedManager(
                New PersonalOfferedStore(New EmptyFixtureSettingsPort()),
                Function() Array.Empty(Of PersonalOfferedDrive)(),
                Function() Array.Empty(Of String)(),
                Function(p) New ShareRootParams(),
                Function(p, v) True,
                Function(f, b) Task.CompletedTask,
                Function() False)
        End If
        Return PersonalOfferedManager.Current
    End Function

    Private Shared Function Subscribe(model As PersonalOfferedManager, changed As Action) As IDisposable
        If changed Is Nothing Then Return Nothing
        Dim dispatcher As Dispatcher = Dispatcher.CurrentDispatcher
        Dim handler As EventHandler = Sub(s, e) dispatcher.BeginInvoke(changed)
        AddHandler model.Changed, handler
        Return New Unsubscribe(Sub() RemoveHandler model.Changed, handler)
    End Function

    Private NotInheritable Class EmptyFixtureSettingsPort
        Implements IExchangeSettingsPort
        Public Function GetValue(name As String) As String Implements IExchangeSettingsPort.GetValue
            Return ""
        End Function
        Public Sub SetValue(name As String, value As String) Implements IExchangeSettingsPort.SetValue
        End Sub
        Public Sub DeleteValue(name As String) Implements IExchangeSettingsPort.DeleteValue
        End Sub
    End Class

    Private NotInheritable Class Unsubscribe
        Implements IDisposable
        Private _undo As Action
        Friend Sub New(undo As Action)
            _undo = undo
        End Sub
        Public Sub Dispose() Implements IDisposable.Dispose
            Interlocked.Exchange(_undo, Nothing)?.Invoke()
        End Sub
    End Class

End Class
