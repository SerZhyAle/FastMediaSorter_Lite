Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model
Imports fmsl
Imports Ui.Tests.Fixtures
Imports Xunit

Namespace FilePanel

    ''' <summary>Slice 23-M: the dialogs <c>dest</c>, <c>zip</c>, <c>name</c>, <c>pin</c> of window <c>files</c> and the
    ''' commands that open them.</summary>
    <Collection("UiSerial")>
    Public Class FilePanelDialogFacts

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Sub Every_dialog_scene_builds_and_a_stated_answer_set_has_one_safe_default()
            Using SceneLanguage.Apply("ru")
                Dim scenes As DialogScene() = FilePanelDialogs.Scenes()
                Assert.Equal({"dest", "zip", "name", "pin"}, scenes.Select(Function(s) s.Id).ToArray())
                For Each scene As DialogScene In scenes
                    For Each state As String In scene.States
                        Dim dialog As DialogSpec = scene.Build.Invoke(state)
                        Assert.Equal(scene.Id, dialog.Id)
                        If dialog.Answers Is Nothing Then Continue For
                        Dim chosen As DialogAnswer = Assert.Single(dialog.Answers.Where(Function(a) a.IsDefault))
                        Assert.NotEqual(AnswerRole.Destructive, chosen.Role)
                    Next
                Next
            End Using
        End Sub

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Sub Single_group_editors_omit_repeating_bands()
            Using SceneLanguage.Apply("ru")
                Dim scenes As DialogScene() = FilePanelDialogs.Scenes()
                For Each id As String In {"zip", "name"}
                    Dim scene As DialogScene = scenes.Single(Function(candidate) candidate.Id = id)
                    Dim editor As EditorDialog = Assert.IsType(Of EditorDialog)(scene.Build.Invoke("default"))
                    Dim group As SettingGroup = Assert.Single(editor.Groups)
                    Assert.False(group.Collapsible)
                    Assert.True(String.IsNullOrEmpty(group.Caption))
                    Assert.True(group.HeaderCommands Is Nothing OrElse group.HeaderCommands.Count = 0)
                Next
            End Using
        End Sub

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Sub Destination_names_the_act_and_resolves_one_allowed_place_only()
            Using SceneLanguage.Apply("ru")
                Dim places As ManagerPlace() = {ManagerPlace.ForDrive("C:\", "C:"), ManagerPlace.ForDrive("D:\", "D:"),
                                                Server("res-one", "One"), Server("res-two", "Two")}
                Dim current As ManagerLocation = ManagerLocation.AtRoot(places(1))
                For Each expected In {Tuple.Create(ManagerCommandKind.Move, "Переместить сюда"),
                                      Tuple.Create(ManagerCommandKind.Copy, "Копировать сюда")}
                    Dim dialog As PickerDialog = FilePanelDialogs.Destination(places, current, expected.Item1)
                    Dim accept As DialogAnswer = Assert.Single(dialog.Answers.Where(Function(a) a.IsDefault))
                    Assert.Equal("act", accept.Id)
                    Assert.Equal(Localization.T(expected.Item2), accept.Caption)
                    Assert.Null(dialog.Validate.Invoke(dialog.Initial))
                    Assert.NotNull(dialog.Validate.Invoke("relative\folder"))
                Next

                Assert.Equal("D:", FilePanelDialogs.ResolveDestination(places, "D:\Photos").Place.Title)
                ' Two servers share the root: a bare path names neither, the title in front names one.
                Assert.Null(FilePanelDialogs.ResolveDestination(places, "/photos"))
                Dim second As ManagerLocation = ManagerLocation.AtRoot(places(3))
                Dim typed As String = FilePanelDialogs.TypedPath(places, second)
                Assert.NotEqual(second.DirectoryPath, typed)
                Assert.Equal("res-two", FilePanelDialogs.ResolveDestination(places, typed).Place.ResourceId)
            End Using
        End Sub

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Async Function Archive_keeps_the_originals_unless_asked_and_never_deletes_where_it_may_not() As Task
            Using SceneLanguage.Apply("ru")
                Dim places As ManagerPlace() = {ManagerPlace.ForDrive("D:\", "D:")}
                Dim target As ManagerLocation = ManagerLocation.AtRoot(places(0))
                For Each canDelete As Boolean In {True, False}
                    Dim chosen As FilePanelDialogs.ArchiveChoice = Nothing
                    Dim dialog As EditorDialog = FilePanelDialogs.Archive(
                        places, target, "a.zip", ResourceKind.Local, canDelete, FilePanelDialogs.ArchivePickers(places),
                        Sub(choice) chosen = choice)
                    Dim rows As SettingBase() = dialog.Groups(0).Rows
                    Dim folder = DirectCast(rows.Single(Function(r) r.Id = "zip.destination"), PickSetting(Of ManagerLocation))
                    Dim delete = DirectCast(rows.Single(Function(r) r.Id = "zip.delete"), BoolSetting)
                    Assert.False(delete.Read.Invoke())
                    Assert.Equal(canDelete, delete.EnabledWhen.Invoke())
                    Assert.Equal(canDelete, delete.DisabledReason.Invoke() Is Nothing)
                    Assert.NotNull(folder.Validate.Invoke(folder.Parse.Invoke("nowhere")))

                    Dim draft As New DraftValues()
                    draft.SetValue("zip.destination", folder.Parse.Invoke("nowhere"))
                    draft.SetValue("zip.name", "a.zip")
                    draft.SetValue("zip.delete", True)
                    Assert.NotEqual(DraftResult.Applied, Await dialog.Save.Invoke(draft, CancellationToken.None))
                    draft.SetValue("zip.destination", target)
                    draft.SetValue("zip.name", "CON")
                    Assert.NotEqual(DraftResult.Applied, Await dialog.Save.Invoke(draft, CancellationToken.None))
                    Assert.Null(chosen)

                    draft.SetValue("zip.name", "b.zip")
                    Await dialog.Save.Invoke(draft, CancellationToken.None)
                    Assert.Equal("b.zip", chosen.FileName)
                    Assert.Equal(canDelete, chosen.DeleteOriginals)
                Next
            End Using
        End Function

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Sub Name_dialog_refuses_reserved_and_trailing_names_with_the_planners_sentence()
            Using SceneLanguage.Apply("ru")
                Dim dialog As EditorDialog = FilePanelDialogs.LeafName(
                    ManagerCommandKind.CreateDirectory, "", ResourceKind.Local, Sub(typed) Return)
                Dim leaf = DirectCast(dialog.Groups(0).Rows(0), TextSetting)
                For Each bad As String In {"", "CON", "a.", "a ", "a\b"}
                    Assert.Equal(ManagerCommandPlanner.ReasonText(ManagerFailure.InvalidName), leaf.Validate.Invoke(bad))
                Next
                Assert.Null(leaf.Validate.Invoke("Photos"))
                Assert.Equal(Localization.T("Создать"), dialog.SaveCaption)
                Dim rename As EditorDialog = FilePanelDialogs.LeafName(
                    ManagerCommandKind.Rename, "a.jpg", ResourceKind.Local, Sub(typed) Return)
                Assert.True(rename.SelectAllOnFocus)
                Assert.Equal(Localization.T("Переименовать"), rename.SaveCaption)
            End Using
        End Sub

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Async Function An_empty_PIN_never_attaches_and_a_typed_one_goes_to_the_attach_only() As Task
            Using SceneLanguage.Apply("ru")
                Dim received As New List(Of String)()
                Dim dialog As SecretDialog = FilePanelDialogs.DevicePin("Camera",
                    Function(pin, ct)
                        received.Add(pin)
                        Return Task.FromResult("refused")
                    End Function)
                Assert.NotNull(Await dialog.Check.Invoke("", CancellationToken.None))
                Assert.Empty(received)
                Assert.Equal("refused", Await dialog.Check.Invoke("1234", CancellationToken.None))
                Assert.Equal({"1234"}, received.ToArray())
                Assert.False(dialog.Confirm)
                Assert.Null(dialog.Remember)
            End Using
        End Function

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Async Function A_cancelled_dialog_sends_nothing() As Task
            Await FilePanelCommandFacts.InTempFolderAsync(
                Async Function(ctx As ViewerPageContext, host As FakeViewerFileHost) As Task
                    Dim pane As PaneModel = ctx.Panel.PaneA
                    Dim session As New FixtureSession()
                    Await ctx.Panel.ChooseDestinationAsync(pane, ManagerCommandKind.Move, session)
                    Await ctx.Panel.AskArchiveAsync(pane, session)
                    Await ctx.Panel.AskNameAsync(pane, ManagerCommandKind.CreateDirectory, session)
                    Assert.Equal({"dest", "zip", "name"}, session.Dialogs.Select(Function(d) d.Id).ToArray())
                    Assert.Empty(host.ManagerCalls)
                End Function)
        End Function

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Async Function An_accepted_destination_sends_one_move_into_the_picked_folder() As Task
            Await FilePanelCommandFacts.InTempFolderAsync(
                Async Function(ctx As ViewerPageContext, host As FakeViewerFileHost) As Task
                    Dim pane As PaneModel = ctx.Panel.PaneA
                    Dim into As String = Path.Combine(pane.CurrentLocation.DirectoryPath, "into")
                    Directory.CreateDirectory(into)
                    Dim session As New FixtureSession With {
                        .Responder = Function(d) Task.FromResult(
                            New DialogOutcome("act", AnswerRole.Affirmative, False, Nothing, into))}

                    Await ctx.Panel.ChooseDestinationAsync(pane, ManagerCommandKind.Move, session)

                    Assert.True(host.ManagerCalls.Count = 1, "move did not reach the door: " & ctx.Panel.Status().Text)
                    Using request As ManagerCommandRequest = host.ManagerCalls(0).Item1
                        Assert.Equal(ManagerCommandKind.Move, request.Kind)
                        Assert.Equal(into, request.DestinationPath)
                        Assert.Equal("one.jpg", Assert.Single(request.Entries).Name)
                    End Using
                End Function)
        End Function

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Async Function An_accepted_archive_sends_its_name_and_options() As Task
            Await FilePanelCommandFacts.InTempFolderAsync(
                Async Function(ctx As ViewerPageContext, host As FakeViewerFileHost) As Task
                    Dim pane As PaneModel = ctx.Panel.PaneA
                    Dim session As New FixtureSession With {
                        .Responder = Async Function(d)
                                         Dim editor = DirectCast(d, EditorDialog)
                                         Dim folder = DirectCast(editor.Groups(0).Rows(0), PickSetting(Of ManagerLocation))
                                         Dim draft As New DraftValues()
                                         draft.SetValue("zip.destination", folder.Read.Invoke())
                                         draft.SetValue("zip.name", "pack.zip")
                                         draft.SetValue("zip.delete", False)
                                         Await editor.Save.Invoke(draft, CancellationToken.None)
                                         Return New DialogOutcome("save", AnswerRole.Affirmative, False, draft, Nothing)
                                     End Function}

                    Await ctx.Panel.AskArchiveAsync(pane, session)

                    Assert.True(host.ManagerCalls.Count = 1, "zip did not reach the door: " & ctx.Panel.Status().Text)
                    Dim options As ManagerArchiveOptions = host.ManagerCalls(0).Item2
                    Assert.False(options.Extract)
                    Assert.False(options.DeleteOriginals)
                    Using request As ManagerCommandRequest = host.ManagerCalls(0).Item1
                        Assert.Equal(ManagerCommandKind.Copy, request.Kind)
                        Assert.Equal("pack.zip", request.LeafName)
                        Assert.Equal(pane.CurrentLocation.DirectoryPath, request.DestinationPath)
                    End Using
                End Function)
        End Function

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Async Function New_folder_and_a_rename_outside_the_table_ask_in_the_name_dialog() As Task
            Await FilePanelCommandFacts.InTempFolderAsync(
                Async Function(ctx As ViewerPageContext, host As FakeViewerFileHost) As Task
                    Dim pane As PaneModel = ctx.Panel.PaneA
                    Dim typed As String = "Fresh"
                    Dim session As New FixtureSession With {
                        .Responder = Async Function(d)
                                         Dim editor = DirectCast(d, EditorDialog)
                                         Dim draft As New DraftValues()
                                         draft.SetValue("name.leaf", typed)
                                         Await editor.Save.Invoke(draft, CancellationToken.None)
                                         Return New DialogOutcome("save", AnswerRole.Affirmative, False, draft, Nothing)
                                     End Function}

                    Await ctx.Panel.AskNameAsync(pane, ManagerCommandKind.CreateDirectory, session)

                    Assert.True(host.ManagerCalls.Count = 1, "new folder did not reach the door: " & ctx.Panel.Status().Text)
                    Using request As ManagerCommandRequest = host.ManagerCalls(0).Item1
                        Assert.Equal(ManagerCommandKind.CreateDirectory, request.Kind)
                        Assert.Equal("Fresh", request.LeafName)
                    End Using

                    pane.ViewMode = FilePanelView.Thumbnails
                    typed = "renamed.jpg"
                    Await ctx.Panel.BeginRenameAsync(pane, session)

                    Assert.True(host.ManagerCalls.Count = 2, "rename did not reach the door: " & ctx.Panel.Status().Text)
                    Using request As ManagerCommandRequest = host.ManagerCalls(1).Item1
                        Assert.Equal(ManagerCommandKind.Rename, request.Kind)
                        Assert.Equal("renamed.jpg", request.LeafName)
                    End Using
                End Function)
        End Function

        Private Shared Function Server(id As String, title As String) As ManagerPlace
            Return ManagerPlace.ForResource(New ResourceDescriptor With {
                .Id = id, .Kind = ResourceKind.Sftp, .DisplayName = title, .Host = id & ".local", .Port = 22,
                .UserName = "alex", .RootPath = "/photos"})
        End Function

    End Class

End Namespace
