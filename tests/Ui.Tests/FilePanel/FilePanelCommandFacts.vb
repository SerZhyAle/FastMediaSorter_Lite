Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports fmsl
Imports Ui.Tests.Fixtures
Imports Xunit

Namespace FilePanel

    ''' <summary>Slice 23-J: the command list, the five menus' contents and the keys of window <c>files</c>.</summary>
    <Collection("UiSerial")>
    Public Class FilePanelCommandFacts

        Private Shared ReadOnly CommandIds As String() = {
            "cmd.back", "cmd.forward", "cmd.up", "cmd.refresh", "cmd.open", "cmd.compare", "cmd.copy", "cmd.cut", "cmd.paste", "cmd.rename",
            "cmd.delete", "cmd.delete_permanently", "cmd.new_folder", "cmd.undo", "cmd.to_other", "cmd.to_folder.move", "cmd.to_folder.copy",
            "cmd.move_to", "cmd.copy_to", "cmd.zip", "cmd.extract", "cmd.reveal", "cmd.properties", "cmd.select_all",
            "cmd.view", "cmd.settings"
        }

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Async Function Every_command_is_declared_once_stays_visible_and_says_why_it_is_disabled() As Task
            Using SceneLanguage.Apply("ru")
                Dim ctx As ViewerPageContext = ViewerFixture.Context("default")
                Await SelectFirstTriageRowAsync(ctx)
                Dim commands As KitCommand() = ctx.Panel.WindowCommands()

                Assert.Equal(CommandIds, commands.Select(Function(c) c.Id).ToArray())
                Dim context As CommandContext = ctx.Panel.ActiveContext()
                For Each command As KitCommand In commands
                    Assert.NotEqual(CType(0, CommandPlace), command.Place)
                    Assert.Null(command.Part)
                    Assert.Null(command.Availability)
                    If command.CanRun IsNot Nothing AndAlso Not command.CanRun.Invoke(context) Then
                        ' History and parent folder have no reason to say inside a place; in the triage list they do.
                        Assert.False(String.IsNullOrWhiteSpace(command.DisabledReason?.Invoke(context)), command.Id)
                    End If
                Next

                Dim emptyArea As KitCommand() = FilePanelWindow.PaneList(ctx, ctx.Panel.PaneA).EmptyAreaCommands
                Assert.Equal({"cmd.paste", "cmd.new_folder", "cmd.refresh", "cmd.select_all", "cmd.view"},
                             emptyArea.Select(Function(c) c.Id).ToArray())
            End Using
        End Function

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Async Function Slot_menus_draw_every_slot_and_keep_unassigned_ones_disabled() As Task
            Using SceneLanguage.Apply("ru")
                Dim ctx As ViewerPageContext = ViewerFixture.Context("default")
                Await SelectFirstTriageRowAsync(ctx)
                Dim byId = ctx.Panel.WindowCommands().ToDictionary(Function(c) c.Id, StringComparer.Ordinal)
                Dim context As CommandContext = ctx.Panel.ActiveContext()

                Dim moveTo As KitCommand() = byId("cmd.move_to").Submenu.Invoke()
                Dim copyTo As KitCommand() = byId("cmd.copy_to").Submenu.Invoke()
                Assert.Equal({"DEL", "1", "2", "3", "4", "5", "6", "7", "8", "9", "0"}, moveTo.Select(Function(c) c.Shortcut).ToArray())
                Assert.Equal(10, copyTo.Length)
                Assert.Equal("Shift+0", copyTo(9).Shortcut)
                Assert.True(moveTo(1).CanRun.Invoke(context))
                Assert.False(moveTo(3).CanRun.Invoke(context))
                Assert.Equal(Localization.T("Не назначено"), moveTo(3).Caption)
                Assert.Equal(Localization.T("Не назначено"), moveTo(3).DisabledReason.Invoke(context))
            End Using
        End Function

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Async Function Digit_keys_move_and_only_shift_with_a_top_row_digit_copies() As Task
            Using SceneLanguage.Apply("ru")
                Dim ctx As ViewerPageContext = ViewerFixture.Context("default")
                Await SelectFirstTriageRowAsync(ctx)
                Dim host = DirectCast(ctx.Files, FakeViewerFileHost)
                Dim session As New FixtureSession()
                Dim pane As PaneModel = ctx.Panel.PaneA

                Assert.True(Await ctx.Panel.HandleSlotKeyAsync(pane, &H31, False, session))
                Assert.Equal(BatchIntent.MoveToSlot, host.BatchCalls(0).Item2)
                Assert.Equal(1, host.BatchCalls(0).Item3)

                Assert.True(Await ctx.Panel.HandleSlotKeyAsync(pane, &H31, True, session))
                Assert.Equal(BatchIntent.CopyToSlot, host.BatchCalls(1).Item2)

                Await ctx.Panel.HandleSlotKeyAsync(pane, &H61, True, session)
                Assert.Equal(1, host.BatchCalls.Where(Function(c) c.Item2 = BatchIntent.CopyToSlot).Count())

                Assert.False(Await ctx.Panel.HandleSlotKeyAsync(pane, &H41, False, session))
            End Using
        End Function

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Async Function A_disabled_command_run_by_key_puts_its_reason_into_the_status_line() As Task
            Using SceneLanguage.Apply("ru")
                Dim ctx As ViewerPageContext = ViewerFixture.Context("default")
                Await SelectFirstTriageRowAsync(ctx)
                Dim host = DirectCast(ctx.Files, FakeViewerFileHost)

                Await ctx.Panel.InvokeAsync("cmd.undo")
                Assert.Equal(Localization.T("Нечего отменять"), ctx.Panel.Status().Text)
                Assert.Equal(0, host.UndoCalls)

                host.CanUndo = True
                Await ctx.Panel.InvokeAsync("cmd.undo")
                Assert.Equal(1, host.UndoCalls)

                Await ctx.Panel.InvokeAsync("cmd.delete")
                Assert.Equal(BatchIntent.Delete, Assert.Single(host.BatchCalls).Item2)
                Assert.Empty(host.ManagerCalls)
            End Using
        End Function

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Async Function Manager_delete_passes_the_viewer_preferences_unchanged() As Task
            Await InTempFolderAsync(
                Async Function(ctx As ViewerPageContext, host As FakeViewerFileHost) As Task
                    Dim prefs As ModernViewerPreferences = host.Preferences()
                    prefs.ConfirmDelete = "never"
                    prefs.DeleteToRecycleBin = False
                    prefs.NameCollisionPolicy = "skip"

                    Await ctx.Panel.InvokeAsync("cmd.delete")

                    Assert.True(host.ManagerCalls.Count = 1, "delete did not reach the door: " & ctx.Panel.Status().Text)
                    Using request As ManagerCommandRequest = Assert.Single(host.ManagerCalls).Item1
                        Assert.Equal(ManagerCommandKind.Delete, request.Kind)
                        Assert.Equal("never", request.ConfirmDelete)
                        Assert.False(request.UseRecycleBin)
                        Assert.Equal("skip", request.CollisionPolicy)
                    End Using
                    Assert.Empty(host.BatchCalls)
                End Function)
        End Function

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Async Function Manager_copy_paste_and_rename_reach_the_one_door() As Task
            Await InTempFolderAsync(
                Async Function(ctx As ViewerPageContext, host As FakeViewerFileHost) As Task
                    Dim pane As PaneModel = ctx.Panel.PaneA
                    Dim byId = ctx.Panel.WindowCommands().ToDictionary(Function(c) c.Id, StringComparer.Ordinal)
                    Dim context As CommandContext = ctx.Panel.ActiveContext()

                    ' The commands that open a dialog are live in a writable folder with a selection.
                    For Each id As String In {"cmd.to_folder.move", "cmd.to_folder.copy", "cmd.rename", "cmd.new_folder", "cmd.zip"}
                        Assert.True(byId(id).CanRun.Invoke(context), id & ": " & byId(id).DisabledReason?.Invoke(context))
                    Next
                    Assert.Equal(Localization.T("Буфер пуст"), byId("cmd.paste").DisabledReason.Invoke(context))

                    Await ctx.Panel.InvokeAsync("cmd.copy")
                    Await ctx.Panel.InvokeAsync("cmd.paste")
                    Assert.True(host.ManagerCalls.Count = 1, "paste did not reach the door: " & ctx.Panel.Status().Text)
                    Using request As ManagerCommandRequest = Assert.Single(host.ManagerCalls).Item1
                        Assert.Equal(ManagerCommandKind.Copy, request.Kind)
                    End Using

                    Dim key As String = pane.ListModel.Display(0).Identity
                    Assert.False(String.IsNullOrWhiteSpace(pane.CheckName("one.jpg", "a\b")))
                    Assert.Null(pane.CheckName("one.jpg", "two.jpg"))
                    Assert.Null(Await ctx.Panel.RenameAsync(pane, key, "two.jpg"))
                    Using request As ManagerCommandRequest = host.ManagerCalls(1).Item1
                        Assert.Equal(ManagerCommandKind.Rename, request.Kind)
                        Assert.Equal("two.jpg", request.LeafName)
                    End Using
                End Function)
        End Function

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Sub With_one_pane_the_commands_into_the_other_pane_run_the_folder_commands()
            Using SceneLanguage.Apply("ru")
                Dim ctx As ViewerPageContext = ViewerFixture.Context("default")
                Assert.False(ctx.Panel.TwoPanes)
                Dim byId = ctx.Panel.WindowCommands().ToDictionary(Function(c) c.Id, StringComparer.Ordinal)
                Dim children = byId("cmd.to_other").Submenu.Invoke().ToDictionary(Function(c) c.Id, StringComparer.Ordinal)

                Assert.Same(byId("cmd.to_folder.move").Run, children("cmd.to_other.move").Run)
                Assert.Same(byId("cmd.to_folder.copy").Run, children("cmd.to_other.copy").Run)
                Assert.Equal("F8", children("cmd.to_other.move").Shortcut)
                Assert.Equal("Shift+F8", children("cmd.to_other.copy").Shortcut)
            End Using
        End Sub

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Async Function With_two_panes_F8_moves_and_Shift_F8_copies_into_the_other_panes_folder() As Task
            Await InTwoPanesAsync(
                Async Function(ctx As ViewerPageContext, host As FakeViewerFileHost) As Task
                    Dim target As String = ctx.Panel.PaneB.CurrentLocation.DirectoryPath
                    Dim children As KitCommand() = ctx.Panel.WindowCommands().
                        Single(Function(c) c.Id = "cmd.to_other").Submenu.Invoke()
                    For Each expected In {Tuple.Create("F8", ManagerCommandKind.Move),
                                          Tuple.Create("Shift+F8", ManagerCommandKind.Copy)}
                        Dim sent As Integer = host.ManagerCalls.Count
                        Await ctx.Panel.InvokeAsync(children.Single(Function(c) c.Shortcut = expected.Item1).Id)
                        Assert.True(host.ManagerCalls.Count = sent + 1, expected.Item1 & ": " & ctx.Panel.Status().Text)
                        Using request As ManagerCommandRequest = host.ManagerCalls(sent).Item1
                            Assert.Equal(expected.Item2, request.Kind)
                            Assert.Equal(target, request.DestinationPath)
                            Assert.Equal("one.jpg", Assert.Single(request.Entries).Name)
                        End Using
                    Next
                End Function)
        End Function

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Async Function Commands_receive_the_selection_of_the_active_pane_only() As Task
            Await InTwoPanesAsync(
                Async Function(ctx As ViewerPageContext, host As FakeViewerFileHost) As Task
                    Dim first As PaneModel = ctx.Panel.PaneA
                    Dim second As PaneModel = ctx.Panel.PaneB
                    ' The second pane's row was selected last, and pane A is still the active one.
                    Assert.Same(first, ctx.Panel.ActivePane)
                    Assert.Equal(first.SelectionKeys, ctx.Panel.ActiveContext().SelectedKeys)
                    Assert.DoesNotContain(Assert.Single(second.SelectionKeys), ctx.Panel.ActiveContext().SelectedKeys)

                    ctx.Panel.SetActive(second)
                    Assert.Equal(second.SelectionKeys, ctx.Panel.ActiveContext().SelectedKeys)
                    Await ctx.Panel.InvokeAsync("cmd.to_other.copy")
                    Assert.True(host.ManagerCalls.Count = 1, "copy did not reach the door: " & ctx.Panel.Status().Text)
                    Using request As ManagerCommandRequest = host.ManagerCalls(0).Item1
                        Assert.Equal("two.jpg", Assert.Single(request.Entries).Name)
                        Assert.Equal(first.CurrentLocation.DirectoryPath, request.DestinationPath)
                    End Using
                End Function)
        End Function

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Sub Both_panes_load_one_column_set_from_the_one_stored_record()
            Dim store As New ScratchKitHost()
            Dim saved As New ListState With {
                .Visible = {"col.name", "col.ext"},
                .Widths = New Dictionary(Of String, Double) From {{"col.name", 240.0R}}
            }

            store.SaveListState("files.pane.a", "files.pane.a.list", saved)

            Assert.Equal({"files_Lists"}, store.Stored.Keys.ToArray())
            For Each paneId As String In {"a", "b"}
                Dim loaded As ListState = store.LoadListState("files.pane." & paneId, "files.pane." & paneId & ".list")
                Assert.NotNull(loaded)
                Assert.Equal(saved.Visible, loaded.Visible)
                Assert.Null(loaded.Widths)
            Next
            ' The list keeps its own object as it was.
            Assert.NotNull(saved.Widths)
        End Sub

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Sub The_viewer_window_never_reads_the_copy_or_move_flag()
            Dim sources As String() = Directory.GetFiles(RepoRoot.Combine("src", "Ui", "Viewer"), "*.vb", SearchOption.AllDirectories)
            Assert.NotEmpty(sources)
            For Each source As String In sources
                Assert.DoesNotContain("Is_Copying_not_Moving", File.ReadAllText(source))
            Next
        End Sub

        Private Shared Async Function SelectFirstTriageRowAsync(ctx As ViewerPageContext) As Task
            Dim pane As PaneModel = ctx.Panel.PaneA
            Dim rows As IReadOnlyList(Of PanelFileRow) = Await pane.LoadAsync(CancellationToken.None)
            ctx.Panel.OnSelectionChanged(pane, {rows(0).Identity}, {CObj(rows(0))})
        End Function

        ''' <summary>A live (non-probe) controller in manager mode on a temporary folder with one selected file.</summary>
        Friend Shared Async Function InTempFolderAsync(body As Func(Of ViewerPageContext, FakeViewerFileHost, Task)) As Task
            Dim folder As String = Path.Combine(Path.GetTempPath(), "fms-panel-" & Guid.NewGuid().ToString("N"))
            Directory.CreateDirectory(folder)
            File.WriteAllText(Path.Combine(folder, "one.jpg"), "1")
            Try
                Using SceneLanguage.Apply("ru")
                    Dim ctx As ViewerPageContext = ViewerFixture.Context("default")
                    ctx.Panel = New FilePanelController(ctx, isProbe:=False)
                    Try
                        Dim resolved As ManagerAddressResult = ManagerAddress.Resolve(folder, New List(Of ResourceDescriptor)())
                        Assert.Equal(ManagerAddressKind.Ok, resolved.Kind)
                        Dim pane As PaneModel = ctx.Panel.PaneA
                        Await pane.NavigateAsync(ManagerIntent.Go, resolved.Location)
                        Assert.True(pane.ListModel.Display.Count = 1, "listing: " & ctx.Panel.Status().Text)
                        Dim row As PanelFileRow = pane.ListModel.Display(0)
                        ctx.Panel.OnSelectionChanged(pane, {row.Identity}, {CObj(row)})
                        Await body.Invoke(ctx, DirectCast(ctx.Files, FakeViewerFileHost))
                    Finally
                        ctx.Panel.EndSession()
                    End Try
                End Using
            Finally
                Directory.Delete(folder, True)
            End Try
        End Function

        ''' <summary>The same controller with two panes: «one.jpg» selected in pane A, which stays active, and
        ''' «two.jpg» in pane B on a second temporary folder.</summary>
        Private Shared Async Function InTwoPanesAsync(body As Func(Of ViewerPageContext, FakeViewerFileHost, Task)) As Task
            Await InTempFolderAsync(
                Async Function(ctx As ViewerPageContext, host As FakeViewerFileHost) As Task
                    Dim folder As String = Path.Combine(Path.GetTempPath(), "fms-panel-b-" & Guid.NewGuid().ToString("N"))
                    Directory.CreateDirectory(folder)
                    File.WriteAllText(Path.Combine(folder, "two.jpg"), "2")
                    Try
                        ctx.Panel.SetTwoPanes(True)
                        Dim resolved As ManagerAddressResult = ManagerAddress.Resolve(folder, New List(Of ResourceDescriptor)())
                        Dim pane As PaneModel = ctx.Panel.PaneB
                        Await pane.NavigateAsync(ManagerIntent.Go, resolved.Location)
                        Dim row As PanelFileRow = Assert.Single(pane.ListModel.Display)
                        ctx.Panel.OnSelectionChanged(pane, {row.Identity}, {CObj(row)})
                        Await body.Invoke(ctx, host)
                    Finally
                        Directory.Delete(folder, True)
                    End Try
                End Function)
        End Function

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Sub A_second_viewer_leaves_the_stored_panel_placement_alone()
            Try
                MultiWindowPolicy.MarkInstanceRole(createdNew:=False)
                Assert.False(ViewerKitHost.MaySavePlacement("PicturePanel"))
                Assert.True(ViewerKitHost.MaySavePlacement("Editor"))
            Finally
                MultiWindowPolicy.MarkInstanceRole(createdNew:=True)
            End Try
            Assert.True(ViewerKitHost.MaySavePlacement("PicturePanel"))
        End Sub

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Async Function Compare_command_requires_two_local_still_images_and_preserves_selection() As Task
            Using SceneLanguage.Apply("ru")
                Dim ctx As ViewerPageContext = ViewerFixture.Context("default")
                Dim pane As PaneModel = ctx.Panel.PaneA
                Dim rows As IReadOnlyList(Of PanelFileRow) = Await pane.LoadAsync(CancellationToken.None)
                Dim host = DirectCast(ctx.Files, FakeViewerFileHost)

                ' Single selection -> disabled with reason.
                ctx.Panel.OnSelectionChanged(pane, {rows(0).Identity}, {CObj(rows(0))})
                Dim cmd As KitCommand = ctx.Panel.WindowCommands().First(Function(c) c.Id = "cmd.compare")
                Assert.False(cmd.CanRun.Invoke(ctx.Panel.ActiveContext()))
                Assert.False(String.IsNullOrWhiteSpace(cmd.DisabledReason.Invoke(ctx.Panel.ActiveContext())))

                ' Two still images -> enabled and passes both paths to host while keeping selection intact.
                ctx.Panel.OnSelectionChanged(pane, {rows(0).Identity, rows(1).Identity}, {CObj(rows(0)), CObj(rows(1))})
                Assert.True(cmd.CanRun.Invoke(ctx.Panel.ActiveContext()))
                Await ctx.Panel.InvokeAsync("cmd.compare")
                Dim callPair = Assert.Single(host.CompareCalls)
                Assert.Equal(rows(0).Path, callPair.Item1)
                Assert.Equal(rows(1).Path, callPair.Item2)
                Assert.Equal({rows(0).Identity, rows(1).Identity}, pane.SelectionKeys)

                ' Image + video -> disabled.
                Dim videoRow As PanelFileRow = rows.First(Function(r) r.Kind = MediaKind.Video)
                ctx.Panel.OnSelectionChanged(pane, {rows(0).Identity, videoRow.Identity}, {CObj(rows(0)), CObj(videoRow)})
                Assert.False(cmd.CanRun.Invoke(ctx.Panel.ActiveContext()))
            End Using
        End Function

        ''' <summary>The application's own state mapping over a store in memory.</summary>
        Private NotInheritable Class ScratchKitHost
            Inherits KitHost

            Friend ReadOnly Property Stored As New Dictionary(Of String, String)(StringComparer.Ordinal)

            Public Overrides ReadOnly Property Profile As KitProfile
                Get
                    Return KitProfile.Compact
                End Get
            End Property

            Public Overrides ReadOnly Property Parts As IInstalledParts
                Get
                    Return Nothing
                End Get
            End Property

            Public Overrides Function OpenAsset(logicalName As String) As Stream
                Return Nothing
            End Function

            Public Overrides Sub PrepareDialog(dialogHwnd As IntPtr, ownerHwnd As IntPtr)
            End Sub

            Protected Overrides Function InterfaceFactor() As Double
                Return 1.0
            End Function

            Protected Overrides Function ReadStoredText(name As String) As String
                Dim value As String = Nothing
                Return If(Stored.TryGetValue(name, value), value, Nothing)
            End Function

            Protected Overrides Sub WriteStoredText(name As String, value As String)
                Stored(name) = value
            End Sub

        End Class

    End Class

End Namespace
