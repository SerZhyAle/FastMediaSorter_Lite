#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>The command list of window <c>files</c> (slice 23-J). One list per pane: the command bar, the row menu and
''' the empty-area menu are built from it. Every command stays visible; a disabled one says why
''' (FilePanelController rules).</summary>
Friend NotInheritable Class FilePanelCommands

    Friend Const PropertiesDialogId As String = "properties"
    Private Const BarAndMenu As CommandPlace = CommandPlace.Bar Or CommandPlace.RowMenu

    Private Shared ReadOnly EmptyAreaIds As String() = {"cmd.paste", "cmd.new_folder", "cmd.refresh", "cmd.select_all", "cmd.view"}

    Private Sub New()
    End Sub

    Friend Shared Function Window(ctx As ViewerPageContext) As KitCommand()
        If ctx Is Nothing Then Throw New ArgumentNullException(NameOf(ctx))
        Return Pane(ctx, ctx.Panel.ActivePane)
    End Function

    ''' <summary>The menu of the empty area below the last row: the same command objects.</summary>
    Friend Shared Function EmptyArea(commands As KitCommand()) As KitCommand()
        Return EmptyAreaIds.Select(Function(id) commands.First(Function(c) String.Equals(c.Id, id, StringComparison.Ordinal))).ToArray()
    End Function

    Friend Shared Function Pane(ctx As ViewerPageContext, target As PaneModel) As KitCommand()
        If ctx Is Nothing Then Throw New ArgumentNullException(NameOf(ctx))
        If target Is Nothing Then Throw New ArgumentNullException(NameOf(target))
        Return Build(target)
    End Function

    Private Shared Function Build(pane As PaneModel) As KitCommand()
        Dim panel As FilePanelController = pane.Controller

        Dim back = Ruled("cmd.back", Localization.T("Назад"), "nav.back", "Alt+Left",
                         Function() If(pane.CanGoBack(), Nothing, panel.PlaceRefusal(pane)),
                         Function(c) panel.RunBackAsync(pane))
        back.CanRun = Function(c) pane.CanGoBack()
        Dim forward = Ruled("cmd.forward", Localization.T("Вперёд"), "nav.forward", "Alt+Right",
                            Function() If(pane.CanGoForward(), Nothing, panel.PlaceRefusal(pane)),
                            Function(c) panel.RunForwardAsync(pane))
        forward.CanRun = Function(c) pane.CanGoForward()
        Dim up = Ruled("cmd.up", Localization.T("Вверх"), "nav.scroll-top", "Alt+Up",
                       Function() If(pane.CanGoUp(), Nothing, panel.PlaceRefusal(pane)),
                       Function(c) panel.RunUpAsync(pane))
        up.CanRun = Function(c) pane.CanGoUp()
        Dim refresh As New KitCommand("cmd.refresh", Localization.T("Обновить"), Function(c) panel.RunRefreshAsync(pane)) With {
            .Glyph = "action.refresh", .Shortcut = "F5", .CanRun = Function(c) pane.CanRefresh()}
        Dim open As New KitCommand("cmd.open", Localization.T("Открыть"), Function(c) panel.RunOpenAsync(pane, c)) With {
            .Place = CommandPlace.RowMenu, .Shortcut = "Enter", .SingleSelection = True,
            .CanRun = Function(c) FilePanelController.OpenRefusal(c) Is Nothing,
            .DisabledReason = Function(c) FilePanelController.OpenRefusal(c)}
        Dim compare = Ruled("cmd.compare", Localization.T("Сравнить"), "action.swap", Nothing,
                            Function() panel.CompareRefusal(pane),
                            Function(c) Done(Sub() panel.RunCompare(pane, SessionOf(panel, c))))
        compare.Place = BarAndMenu

        Dim copy = Ruled("cmd.copy", Localization.T("Копировать"), "action.copy", "Ctrl+C",
                         Function() panel.KindRefusal(pane, ManagerCommandKind.Copy),
                         Function(c) panel.CaptureSelectionAsync(pane, cut:=False))
        copy.Place = BarAndMenu
        Dim cut = Ruled("cmd.cut", Localization.T("Вырезать"), "action.move", "Ctrl+X",
                        Function() panel.KindRefusal(pane, ManagerCommandKind.Move),
                        Function(c) panel.CaptureSelectionAsync(pane, cut:=True))
        cut.Place = BarAndMenu
        Dim paste = Ruled("cmd.paste", Localization.T("Вставить"), "action.paste", "Ctrl+V",
                          Function() panel.PasteRefusal(pane),
                          Function(c) panel.PasteAsync(pane, SessionOf(panel, c)))
        paste.Place = BarAndMenu
        Dim rename = Ruled("cmd.rename", Localization.T("Переименовать"), "action.rename", "F2",
                           Function() panel.KindRefusal(pane, ManagerCommandKind.Rename, exactlyOne:=True),
                           Function(c) panel.BeginRenameAsync(pane, SessionOf(panel, c)))
        rename.Place = BarAndMenu
        Dim delete = Ruled("cmd.delete", Localization.T("Удалить"), "action.delete", "Delete",
                           Function() panel.DeleteRefusal(pane),
                           Function(c) panel.DeleteAsync(pane, permanent:=False, session:=SessionOf(panel, c)))
        delete.Place = BarAndMenu
        Dim deleteForever = Ruled("cmd.delete_permanently", Localization.T("Удалить безвозвратно"), "action.delete", "Shift+Delete",
                                  Function() panel.KindRefusal(pane, ManagerCommandKind.DeletePermanently),
                                  Function(c) panel.DeleteAsync(pane, permanent:=True, session:=SessionOf(panel, c)))
        deleteForever.Place = CommandPlace.RowMenu
        deleteForever.Rank = CommandRank.Destructive

        Dim newFolder = Ruled("cmd.new_folder", Localization.T("Новая папка"), "action.add", "Ctrl+Shift+N",
                              Function() panel.NewFolderRefusal(pane),
                              Function(c) panel.AskNameAsync(pane, ManagerCommandKind.CreateDirectory, SessionOf(panel, c)))
        Dim undo = Ruled("cmd.undo", Localization.T("Отменить"), "action.undo", "Ctrl+Z",
                         Function() panel.UndoRefusal(),
                         Function(c) Done(Sub() panel.UndoLast()))

        Dim moveToFolder = Ruled("cmd.to_folder.move", Localization.T("Переместить в папку"), "action.move", Nothing,
                                 Function() panel.ToFolderRefusal(pane, ManagerCommandKind.Move),
                                 Function(c) panel.ChooseDestinationAsync(pane, ManagerCommandKind.Move, SessionOf(panel, c)))
        moveToFolder.Place = BarAndMenu
        Dim copyToFolder = Ruled("cmd.to_folder.copy", Localization.T("Копировать в папку"), "action.copy", Nothing,
                                 Function() panel.ToFolderRefusal(pane, ManagerCommandKind.Copy),
                                 Function(c) panel.ChooseDestinationAsync(pane, ManagerCommandKind.Copy, SessionOf(panel, c)))
        copyToFolder.Place = BarAndMenu
        Dim toOther = ToOtherPane(panel, pane, moveToFolder, copyToFolder)
        Dim moveTo = SlotParent("cmd.move_to", Localization.T("Переместить в"), "action.move", panel, pane, copy:=False, delete:=delete)
        Dim copyTo = SlotParent("cmd.copy_to", Localization.T("Копировать в"), "action.copy", panel, pane, copy:=True, delete:=Nothing)

        Dim zip = Ruled("cmd.zip", Localization.T("Создать ZIP"), "content.disk-container", Nothing,
                        Function() panel.ZipRefusal(pane),
                        Function(c) panel.AskArchiveAsync(pane, SessionOf(panel, c)))
        zip.Place = BarAndMenu
        zip.StartsGroup = True
        Dim extract = Ruled("cmd.extract", Localization.T("Распаковать здесь"), "action.unarchive", Nothing,
                            Function() panel.ExtractRefusal(pane),
                            Function(c) panel.ExtractAsync(pane, SessionOf(panel, c)))
        extract.Place = BarAndMenu

        Dim reveal = Ruled("cmd.reveal", Localization.T("Показать в проводнике"), "nav.open-external", Nothing,
                           Function() panel.RevealRefusal(pane),
                           Function(c) Done(Sub() panel.Reveal(pane)))
        reveal.Place = CommandPlace.RowMenu
        reveal.StartsGroup = True
        Dim properties = Ruled("cmd.properties", Localization.T("Свойства"), "app.info", "Alt+Enter",
                               Function() panel.PropertiesRefusal(pane),
                               Function(c) panel.PropertiesAsync(pane, SessionOf(panel, c)))
        properties.Place = CommandPlace.RowMenu

        Dim selectAll = Ruled("cmd.select_all", Localization.T("Выбрать всё"), Nothing, "Ctrl+A",
                              Function() panel.SelectAllRefusal(pane),
                              Function(c) Done(Sub() pane.SelectAll()))
        selectAll.Place = CommandPlace.More
        ' The second pane and the other view options are rows of this menu.
        Dim view As New KitCommand("cmd.view", Localization.T("Вид"), Function(c) Task.CompletedTask) With {
            .Glyph = "view.grid",
            .Submenu = Function() FilePanelView.Menu(panel.Context, pane)}
        Dim settings = Ruled("cmd.settings", Localization.T("Настройки.."), "app.settings", Nothing,
                             Function() If(panel.Host Is Nothing, FilePanelController.NotHereText(), Nothing),
                             Function(c) Done(Sub() panel.OpenSettings()))

        Return New KitCommand() {back, forward, up, refresh, open, compare, copy, cut, paste, rename, delete, deleteForever,
                                 newFolder, undo, toOther, moveToFolder, copyToFolder, moveTo, copyTo, zip, extract, reveal,
                                 properties, selectAll, view, settings}
    End Function

    ''' <summary>«В другую панель» (slice 23-Q), a menu parent over the move and the copy. With one pane its children
    ''' are the folder commands under their own ids: same runner, same rule. The arrangement is read when the children
    ''' are asked for.</summary>
    Private Shared Function ToOtherPane(panel As FilePanelController, pane As PaneModel, moveToFolder As KitCommand,
                                        copyToFolder As KitCommand) As KitCommand
        Dim parent = Ruled("cmd.to_other", Localization.T("В другую панель"), "action.move", Nothing,
                           Function() panel.ToOtherRefusal(pane, ManagerCommandKind.Copy),
                           Function(c) Task.CompletedTask)
        parent.Place = BarAndMenu
        parent.StartsGroup = True
        parent.Submenu =
            Function() As KitCommand()
                If Not panel.TwoPanes Then
                    Return New KitCommand() {
                        SameAs(moveToFolder, "cmd.to_other.move", Localization.T("Переместить"), "F8"),
                        SameAs(copyToFolder, "cmd.to_other.copy", Localization.T("Копировать"), "Shift+F8")}
                End If
                Return New KitCommand() {
                    Ruled("cmd.to_other.move", Localization.T("Переместить"), "action.move", "F8",
                          Function() panel.ToOtherMoveRefusal(pane),
                          Function(c) panel.RunToOtherAsync(pane, ManagerCommandKind.Move, SessionOf(panel, c))),
                    Ruled("cmd.to_other.copy", Localization.T("Копировать"), "action.copy", "Shift+F8",
                          Function() panel.ToOtherRefusal(pane, ManagerCommandKind.Copy),
                          Function(c) panel.RunToOtherAsync(pane, ManagerCommandKind.Copy, SessionOf(panel, c)))}
            End Function
        Return parent
    End Function

    Private Shared Function SameAs(source As KitCommand, id As String, caption As String, shortcut As String) As KitCommand
        Return New KitCommand(id, caption, source.Run) With {
            .Glyph = source.Glyph,
            .Shortcut = shortcut,
            .CanRun = source.CanRun,
            .DisabledReason = source.DisabledReason
        }
    End Function

    ''' <summary>The folder's or the remote file's facts; a local file opens the viewer's file details instead.</summary>
    Friend Shared Function PropertiesDialog(name As String, fullPath As String, length As Long,
                                            modifiedLocal As DateTime) As QuestionDialog
        Dim size As String = If(length < 0, Localization.T("Неизвестно"), PanelText.FormatSize(length))
        Dim facts As String = Localization.LtrValue(fullPath) & Environment.NewLine & size & Environment.NewLine &
            PanelText.FormatDate(modifiedLocal, True)
        Return New QuestionDialog(PropertiesDialogId, Localization.T("Свойства"),
                                  Localization.TF("{0}: {1}", Localization.LtrValue(name), facts)) With {
            .Severity = Tone.Neutral,
            .HelpSurface = FilePanelWindow.HelpSurfaceId,
            .Answers = New DialogAnswer() {
                New DialogAnswer("ok", Localization.T("ОК"), AnswerRole.Affirmative) With {.IsDefault = True}
            }
        }
    End Function

    ''' <summary>A command whose rule returns Nothing when it may run, else the reason shown.</summary>
    Private Shared Function Ruled(id As String, caption As String, glyph As String, shortcut As String,
                                  refusal As Func(Of String), run As Func(Of CommandContext, Task)) As KitCommand
        Return New KitCommand(id, caption, run) With {
            .Glyph = glyph,
            .Shortcut = shortcut,
            .CanRun = Function(c) refusal.Invoke() Is Nothing,
            .DisabledReason = Function(c) refusal.Invoke()
        }
    End Function

    ''' <summary>«Переместить в» / «Копировать в»: the slot folders DEL (move only), 1..9, 0. An unassigned slot is drawn
    ''' disabled, never left out.</summary>
    Private Shared Function SlotParent(id As String, caption As String, glyph As String, panel As FilePanelController,
                                       pane As PaneModel, copy As Boolean, delete As KitCommand) As KitCommand
        Dim parent = Ruled(id, caption, glyph, Nothing,
                           Function() panel.SlotParentRefusal(pane),
                           Function(c) Task.CompletedTask)
        parent.Place = CommandPlace.RowMenu
        parent.Submenu =
            Function() As KitCommand()
                Dim children As New List(Of KitCommand)()
                If delete IsNot Nothing Then
                    children.Add(New KitCommand(id & ".del", delete.Caption,
                                                Function(c) panel.InvokeAsync(delete.Id, pane)) With {
                        .Glyph = delete.Glyph,
                        .Shortcut = "DEL",
                        .CanRun = delete.CanRun,
                        .DisabledReason = delete.DisabledReason
                    })
                End If
                For slot As Integer = 1 To 10
                    children.Add(SlotChild(id, panel, pane, slot, copy))
                Next
                Return children.ToArray()
            End Function
        Return parent
    End Function

    Private Shared Function SlotChild(parentId As String, panel As FilePanelController, pane As PaneModel,
                                      slot As Integer, copy As Boolean) As KitCommand
        Dim host As IViewerFileHost = panel.Host
        Dim destination As String = If(host Is Nothing, "", host.SlotDestination(slot))
        Dim assigned As Boolean = Not String.IsNullOrWhiteSpace(destination)
        Dim label As String = If(host Is Nothing, "", host.SlotKeyLabel(slot))
        Dim caption As String = Localization.T("Не назначено")
        If assigned Then
            Dim named As String = host.SlotCaption(slot)
            ' A single ampersand marks a mnemonic in a kit caption; a folder name has none.
            caption = If(String.IsNullOrWhiteSpace(named), destination, named).Replace("&", "&&")
        End If
        Dim digit As Integer = If(slot = 10, 0, slot)
        Return New KitCommand(parentId & "." & digit.ToString(Globalization.CultureInfo.InvariantCulture), caption,
                              Function(c) panel.RunSlotAsync(pane, slot, copy, SessionOf(panel, c))) With {
            .Shortcut = If(copy, "Shift+" & label, label),
            .CanRun = Function(c) assigned AndAlso panel.SlotParentRefusal(pane) Is Nothing,
            .DisabledReason = Function(c) If(assigned, panel.SlotParentRefusal(pane), Localization.T("Не назначено"))
        }
    End Function

    Private Shared Function SessionOf(panel As FilePanelController, context As CommandContext) As Sza.UiKit.Model.IPageSession
        Return If(context?.Session, panel.Session)
    End Function

    Private Shared Function Done(action As Action) As Task
        action.Invoke()
        Return Task.CompletedTask
    End Function

End Class
#End If
