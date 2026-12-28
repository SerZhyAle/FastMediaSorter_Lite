Option Strict On

Imports System.Threading.Tasks
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell
Imports Xunit

''' <summary>FMSWIN-0895: "Reset this page" - which rows take part, the write, the way back, and the two header commands.</summary>
<Trait("Kind", "UiKit")>
Public NotInheritable Class PageResetFacts

    Private NotInheritable Class AllParts
        Implements IInstalledParts

        Private ReadOnly _parts As HashSet(Of String)

        Public Sub New(ParamArray parts As String())
            _parts = New HashSet(Of String)(parts, StringComparer.Ordinal)
        End Sub

        Public ReadOnly Property SetId As String Implements IInstalledParts.SetId
            Get
                Return "test"
            End Get
        End Property

        Public Function Has(partId As String) As Boolean Implements IInstalledParts.Has
            Return _parts.Contains(partId)
        End Function
    End Class

    ''' <summary>A page with the rows the reset must tell apart; the state lives in the fields.</summary>
    Private NotInheritable Class Fixture
        Public Flag As Boolean = True                 ' default False
        Public Name As String = "custom"              ' default "factory"
        Public Level As Integer = 7                   ' default 3, shown as "7 px"
        Public Mode As String = "fast"                ' default "safe", shown by its choice text
        Public Kept As Integer = 9                    ' no default stated
        Public AtDefault As Boolean = True            ' already at its default
        Public Pending As String = "draft-now"        ' a draft row with a default
        Public Locked As Boolean = True               ' disabled, default False
        Public Hidden As Boolean = True               ' in a hidden group, default False
        Public Remote As Boolean = True               ' needs a part that is not installed, default False
        Public Committed As New List(Of String)()

        Public Function Page() As SettingsPage
            Return New SettingsPage With {
                .ResetThisPage = True,
                .AfterCommit = Sub(id) Committed.Add(id),
                .Groups = New SettingGroup() {
                    New SettingGroup("main", "Main") With {
                        .Rows = New SettingBase() {
                            New BoolSetting("flag", "Flag") With {
                                .Read = Function() Flag, .Write = Sub(v) Flag = v, .DefaultValue = Function() False},
                            New TextSetting("name", "Name") With {
                                .Read = Function() Name, .Write = Sub(v) Name = v, .DefaultValue = Function() "factory"},
                            New SliderSetting("level", "Level") With {
                                .Read = Function() Level, .Write = Sub(v) Level = v, .DefaultValue = Function() 3,
                                .ValueText = Function(v) v & " px"},
                            New ChoiceSetting("mode", "Mode") With {
                                .Read = Function() Mode, .Write = Sub(v) Mode = v, .DefaultValue = Function() "safe",
                                .Choices = Function() New ChoiceItem() {New ChoiceItem("safe", "Safe mode"), New ChoiceItem("fast", "Fast mode")}},
                            New NumberSetting("kept", "Kept") With {
                                .Read = Function() Kept, .Write = Sub(v) Kept = v},
                            New BoolSetting("at-default", "At default") With {
                                .Read = Function() AtDefault, .Write = Sub(v) AtDefault = v, .DefaultValue = Function() True},
                            New TextSetting("pending", "Pending") With {
                                .Apply = ApplyMode.Draft, .DraftSet = "set",
                                .Read = Function() Pending, .Write = Sub(v) Pending = v, .DefaultValue = Function() "draft-default"},
                            New BoolSetting("locked", "Locked") With {
                                .EnabledWhen = Function() False,
                                .Read = Function() Locked, .Write = Sub(v) Locked = v, .DefaultValue = Function() False},
                            New BoolSetting("remote", "Remote") With {
                                .Part = "sharing",
                                .Read = Function() Remote, .Write = Sub(v) Remote = v, .DefaultValue = Function() False}
                        }
                    },
                    New SettingGroup("hidden", "Hidden") With {
                        .VisibleWhen = Function() False,
                        .Rows = New SettingBase() {
                            New BoolSetting("hidden-flag", "Hidden flag") With {
                                .Read = Function() Hidden, .Write = Sub(v) Hidden = v, .DefaultValue = Function() False}
                        }
                    }
                }
            }
        End Function
    End Class

    Private Shared ReadOnly Viewer As IInstalledParts = New AllParts("viewer")
    Private Shared ReadOnly NoStrings As Func(Of IKitStrings) = Function() Nothing

    <Fact>
    Public Sub Plan_lists_only_the_shown_enabled_at_once_rows_that_differ_from_a_stated_default()
        Dim f As New Fixture()
        Dim ids As String() = PageReset.Plan(f.Page(), Viewer).Select(Function(e) e.RowId).ToArray()

        Assert.Equal(New String() {"flag", "name", "level", "mode"}, ids)
    End Sub

    <Fact>
    Public Sub Plan_shows_each_value_in_the_words_of_its_row()
        Dim f As New Fixture()
        Dim byId As Dictionary(Of String, PageResetEntry) = PageReset.Plan(f.Page(), Viewer).ToDictionary(Function(e) e.RowId)

        Assert.Equal("On", byId("flag").CurrentText)
        Assert.Equal("Off", byId("flag").DefaultText)
        Assert.Equal("custom", byId("name").CurrentText)
        Assert.Equal("factory", byId("name").DefaultText)
        Assert.Equal("7 px", byId("level").CurrentText)
        Assert.Equal("3 px", byId("level").DefaultText)
        Assert.Equal("Fast mode", byId("mode").CurrentText)
        Assert.Equal("Safe mode", byId("mode").DefaultText)
    End Sub

    <Fact>
    Public Sub Plan_names_an_empty_text_and_treats_nothing_as_empty()
        Dim text As String = Nothing
        Dim page As New SettingsPage With {
            .ResetThisPage = True,
            .Groups = New SettingGroup() {New SettingGroup("g", "G") With {.Rows = New SettingBase() {
                New TextSetting("t", "T") With {.Read = Function() text, .Write = Sub(v) text = v, .DefaultValue = Function() ""},
                New TextSetting("u", "U") With {.Read = Function() "x", .Write = Sub(v) text = v, .DefaultValue = Function() ""}}}}
        }

        Dim entries As IReadOnlyList(Of PageResetEntry) = PageReset.Plan(page, Viewer)

        Assert.Equal(1, entries.Count)
        Assert.Equal("u", entries(0).RowId)
        Assert.Equal("(empty)", entries(0).DefaultText)
    End Sub

    <Fact>
    Public Sub Plan_is_empty_for_a_page_that_is_off()
        Dim f As New Fixture()
        Dim page As SettingsPage = f.Page()
        page.State = Function() Availability.Off("The feature is off.", Nothing)

        Assert.Empty(PageReset.Plan(page, Viewer))
    End Sub

    <Fact>
    Public Sub Plan_includes_a_row_of_an_installed_part()
        Dim f As New Fixture()
        Dim ids As String() = PageReset.Plan(f.Page(), New AllParts("viewer", "sharing")).Select(Function(e) e.RowId).ToArray()

        Assert.Contains("remote", ids)
    End Sub

    <Fact>
    Public Sub Apply_writes_every_default_and_reports_each_commit()
        Dim f As New Fixture()
        Dim page As SettingsPage = f.Page()

        Dim undo As PageResetUndo = PageReset.Apply(page, PageReset.Plan(page, Viewer))

        Assert.False(f.Flag)
        Assert.Equal("factory", f.Name)
        Assert.Equal(3, f.Level)
        Assert.Equal("safe", f.Mode)
        Assert.Equal(9, f.Kept)
        Assert.Equal("draft-now", f.Pending)
        Assert.True(f.Locked)
        Assert.True(f.Hidden)
        Assert.Equal(4, undo.Entries.Count)
        Assert.Equal(0, undo.FailedCount)
        Assert.Equal(New String() {"flag", "name", "level", "mode"}, f.Committed.ToArray())
        Assert.Empty(PageReset.Plan(page, Viewer))
    End Sub

    <Fact>
    Public Sub Undo_writes_every_row_back_once()
        Dim f As New Fixture()
        Dim page As SettingsPage = f.Page()
        Dim undo As PageResetUndo = PageReset.Apply(page, PageReset.Plan(page, Viewer))
        f.Committed.Clear()

        Assert.Equal(4, undo.Undo())

        Assert.True(f.Flag)
        Assert.Equal("custom", f.Name)
        Assert.Equal(7, f.Level)
        Assert.Equal("fast", f.Mode)
        Assert.Equal(New String() {"mode", "level", "name", "flag"}, f.Committed.ToArray())
        Assert.True(undo.IsUsed)
        Assert.Equal(0, undo.Undo())
    End Sub

    <Fact>
    Public Sub Undo_leaves_a_row_the_person_changed_since_the_reset()
        Dim f As New Fixture()
        Dim page As SettingsPage = f.Page()
        Dim undo As PageResetUndo = PageReset.Apply(page, PageReset.Plan(page, Viewer))
        f.Name = "typed after the reset"

        Assert.Equal(3, undo.Undo())

        Assert.Equal("typed after the reset", f.Name)
        Assert.True(f.Flag)
    End Sub

    <Fact>
    Public Sub A_refused_write_is_counted_and_the_other_rows_still_reset()
        Dim name As String = "custom"
        Dim flag As Boolean = True
        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {New SettingGroup("g", "G") With {.Rows = New SettingBase() {
                New TextSetting("name", "Name") With {
                    .Read = Function() name, .Write = Sub(v) Throw New InvalidOperationException("refused"),
                    .DefaultValue = Function() "factory"},
                New BoolSetting("flag", "Flag") With {
                    .Read = Function() flag, .Write = Sub(v) flag = v, .DefaultValue = Function() False}}}}
        }

        Dim undo As PageResetUndo = PageReset.Apply(page, PageReset.Plan(page, Viewer))

        Assert.Equal(1, undo.FailedCount)
        Assert.Equal(1, undo.Entries.Count)
        Assert.Equal("custom", name)
        Assert.False(flag)
        Assert.Equal(1, undo.Undo())
        Assert.True(flag)
    End Sub

    <Fact>
    Public Sub A_page_that_does_not_ask_for_the_reset_keeps_its_own_commands()
        Dim own As New KitCommand("own", "Own", Function(c) Task.CompletedTask)
        Dim page As New SettingsPage With {.Commands = New KitCommand() {own}}

            Dim commands As KitCommand() = PageResetController.CommandsOf(page, NoStrings, Function() Viewer)

            Assert.Equal(New String() {"own"}, commands.Select(Function(c) c.Id).ToArray())
    End Sub

    <Fact>
    Public Sub The_header_gets_reset_and_a_hidden_undo_after_the_pages_own_commands_and_keeps_them()
        Dim f As New Fixture()
        Dim own As New KitCommand("own", "Own", Function(c) Task.CompletedTask)
        Dim page As SettingsPage = f.Page()
        page.Commands = New KitCommand() {own}

            Dim first As KitCommand() = PageResetController.CommandsOf(page, NoStrings, Function() Viewer)
            Dim second As KitCommand() = PageResetController.CommandsOf(page, NoStrings, Function() Viewer)

            Assert.Equal(New String() {"own", PageResetController.ResetId, PageResetController.UndoId}, first.Select(Function(c) c.Id).ToArray())
            Assert.Same(first(1), second(1))
            Assert.False(first(2).Visible.Invoke())
    End Sub

    <Fact>
    Public Async Function Reset_asks_once_with_the_list_then_resets_and_offers_the_undo() As Task
        Dim f As New Fixture()
        Dim page As SettingsPage = f.Page()
        Dim session As New FixtureSession()
        Dim context As New CommandContext(Nothing, Nothing, session)

            Dim commands As KitCommand() = PageResetController.CommandsOf(page, NoStrings, Function() Viewer)
            Dim reset As KitCommand = commands(0)
            Dim undo As KitCommand = commands(1)

            Assert.True(reset.CanRun.Invoke(context))
            Dim question As QuestionDialog = reset.Confirm.Invoke(context)
            Assert.Equal("Reset this page", question.Title)
            Assert.Equal("4 settings on this page will return to their defaults.", question.Message)
            Assert.Equal(New String() {
                "Flag: On -> Off", "Name: custom -> factory", "Level: 7 px -> 3 px", "Mode: Fast mode -> Safe mode"},
                question.Details.Invoke().ToArray())
            Assert.NotNull(question.Answers)
            Assert.Equal(2, question.Answers.Length)
            Assert.Equal("cancel", question.Answers(0).Id)
            Assert.Equal("Cancel", question.Answers(0).Caption)
            Assert.Equal(AnswerRole.Cancel, question.Answers(0).Role)
            Assert.True(question.Answers(0).IsDefault)
            Assert.Equal("ok", question.Answers(1).Id)
            Assert.Equal("OK", question.Answers(1).Caption)
            Assert.Equal(AnswerRole.Affirmative, question.Answers(1).Role)
            Assert.False(question.Answers(1).IsDefault)

            Await reset.Run.Invoke(context)

            Assert.False(f.Flag)
            Assert.Equal(1, session.RefreshCount)
            Assert.Equal("4 settings were reset.", session.Notices.Last().Text)
            Assert.True(undo.Visible.Invoke())
            Assert.False(reset.CanRun.Invoke(context))
            Assert.Equal("Every setting on this page already has its default.", reset.DisabledReason.Invoke(context))

            Await undo.Run.Invoke(context)

            Assert.True(f.Flag)
            Assert.Equal("fast", f.Mode)
            Assert.Equal(2, session.RefreshCount)
            Assert.Equal("4 settings are back as they were.", session.Notices.Last().Text)
            Assert.False(undo.Visible.Invoke())
            Assert.True(reset.CanRun.Invoke(context))
    End Function

    <Fact>
    Public Async Function The_undo_says_when_a_row_was_changed_since_the_reset() As Task
        Dim f As New Fixture()
        Dim page As SettingsPage = f.Page()
        Dim session As New FixtureSession()
        Dim context As New CommandContext(Nothing, Nothing, session)

            Dim commands As KitCommand() = PageResetController.CommandsOf(page, NoStrings, Function() Viewer)
            Await commands(0).Run.Invoke(context)
            f.Level = 5

            Await commands(1).Run.Invoke(context)

            Assert.Equal(5, f.Level)
            Assert.Equal(Tone.Warning, session.Notices.Last().Tone)
            Assert.StartsWith("3 of 4 settings are back as they were", session.Notices.Last().Text)
    End Function

    <Fact>
    Public Sub No_host_strings_give_the_English_reset_words()
        Assert.Same(KitResetWords.Instance, KitResetWords.For(Nothing))
    End Sub
End Class
