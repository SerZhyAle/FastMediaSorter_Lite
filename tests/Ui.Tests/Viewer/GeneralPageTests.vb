Option Strict On

Imports System.IO
Imports System.Linq
Imports System.Threading.Tasks
Imports fmsl
Imports Sza.UiKit.Model
Imports Ui.Tests.Fixtures
Imports Xunit

' FMSWIN-0393 20-C1: the page `general` of the window `settings` (structure/v-settings-a.md section 2).
' The class runs in UiSerial, which excludes every parallel fact: it reads MultiWindowPolicy, and its export and
' import rows read the language, the theme and the slideshow interval - process-wide values other collections change.
<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class GeneralPageTests

    Private Shared Function Build(fixture As ViewerFixture) As SettingsPage
        Return CType(GeneralPage.Node(fixture.Context()).Content.Invoke(), SettingsPage)
    End Function

    Private Shared Function RowOf(page As SettingsPage, id As String) As SettingBase
        Return page.Groups.SelectMany(Function(g) g.Rows).First(Function(r) r.Id = id)
    End Function

    Private Shared Function GroupOf(page As SettingsPage, id As String) As SettingGroup
        Return page.Groups.First(Function(g) g.Id = id)
    End Function

    Private Shared Function RunCommand(command As KitCommand, session As FixtureSession) As Task
        Return command.Run.Invoke(New CommandContext(Nothing, Nothing, session))
    End Function

    <Fact>
    Public Sub Node_Is_General_With_Purpose_And_Help()
        Dim node As PageNode = GeneralPage.Node(New ViewerFixture().Context())
        Assert.Equal("general", node.Id)
        Assert.Equal("app.settings", node.Glyph)
        Assert.Equal("settings.general", node.HelpId)
        Assert.Equal(Localization.T("Язык, оформление, запуск программы и перенос настроек целиком."), node.Purpose)
        Assert.NotNull(node.Content)
    End Sub

    <Fact>
    Public Sub Page_Has_Four_Groups_With_The_Rows_Of_Structure_2()
        Dim page As SettingsPage = Build(New ViewerFixture())
        Assert.Equal(New String() {"secondary_instance_warning", "basic", "interface", "startup", "advanced"}, page.Groups.Select(Function(g) g.Id).ToArray())
        Assert.Equal(New Boolean() {True, True, True, True, False}, page.Groups.Select(Function(g) g.InitiallyOpen).ToArray())
        Assert.Equal(New String() {"interface_language", "ui_theme", "interface_scale", "reduce_motion"},
                     GroupOf(page, "basic").Rows.Select(Function(r) r.Id).ToArray())
        Assert.Equal(New String() {"chrome_pinned", "chrome_size", "chrome_scale", "chrome_opacity", "chrome_corners", "chrome_reset_places"},
                     GroupOf(page, "interface").Rows.Select(Function(r) r.Id).ToArray())
        Assert.Equal(New String() {"startup_open", "resume_last_playback", "background_preload", "background_preload_buffer_size",
                                   "allow_new_windows", "app_commands", "welcome_replay"},
                     GroupOf(page, "startup").Rows.Select(Function(r) r.Id).ToArray())
        Assert.Equal(New String() {"settings_export_personal", "settings_transfer", "profile_reset_all"},
                     GroupOf(page, "advanced").Rows.Select(Function(r) r.Id).ToArray())
        Assert.All(page.Groups.SelectMany(Function(g) g.Rows), Sub(r) Assert.Equal(ApplyMode.AtOnce, r.Apply))
    End Sub

    <Fact>
    Public Sub Groups_Carry_Captions_Commands_And_Summary()
        Dim page As SettingsPage = Build(New ViewerFixture())
        Assert.Equal(Localization.T("Язык и оформление"), GroupOf(page, "basic").Caption)
        Dim panels As SettingGroup = GroupOf(page, "interface")
        Assert.Equal(Localization.T("Плавающие панели"), panels.Caption)
        Assert.Equal("chrome_reset_places", Assert.Single(DirectCast(RowOf(page, "chrome_reset_places"), ActionSetting).Commands).Id)
        Dim advanced As SettingGroup = GroupOf(page, "advanced")
        Assert.Equal(Localization.T("Перенос и сброс настроек"), advanced.Caption)
        Assert.Equal(Localization.T("Экспорт, импорт, возврат к умолчаниям"), advanced.Summary.Invoke())
        Assert.Equal(New String() {"settings_export", "settings_import", "settings_defaults"},
                     DirectCast(RowOf(page, "settings_transfer"), ActionSetting).Commands.Select(Function(c) c.Id).ToArray())
    End Sub

    <Fact>
    Public Sub SecondaryInstanceWarning_Is_Hidden_In_The_First_Window_And_Shown_In_A_Second()
        Dim group As SettingGroup = GroupOf(Build(New ViewerFixture()), "secondary_instance_warning")
        Try
            MultiWindowPolicy.MarkInstanceRole(createdNew:=True)
            Assert.False(group.VisibleWhen.Invoke())
            Assert.Equal(PartState.Ready, group.Availability.Invoke().State)
            MultiWindowPolicy.MarkInstanceRole(createdNew:=False)
            Assert.True(group.VisibleWhen.Invoke())
            Assert.Equal(PartState.Off, group.Availability.Invoke().State)
        Finally
            MultiWindowPolicy.MarkInstanceRole(createdNew:=True)
        End Try
    End Sub

    <Fact>
    Public Sub ProfileReset_Is_Disabled_In_A_Second_Window()
        Dim row As ActionSetting = DirectCast(RowOf(Build(New ViewerFixture()), "profile_reset_all"), ActionSetting)
        Try
            MultiWindowPolicy.MarkInstanceRole(createdNew:=False)
            Assert.False(row.EnabledWhen.Invoke())
            Assert.Equal(Localization.T("Сброс настроек выполняется из первого окна программы. Закройте это окно и откройте настройки там."),
                         row.DisabledReason.Invoke())
        Finally
            MultiWindowPolicy.MarkInstanceRole(createdNew:=True)
        End Try
        Assert.True(row.EnabledWhen.Invoke())
        Assert.Equal(CommandRank.Destructive, Assert.Single(row.Commands).Rank)
    End Sub

    <Fact>
    Public Sub ChromeCorners_Write_Stores_And_Applies_Once()
        Dim fixture As New ViewerFixture()
        Dim row As NumberSetting = DirectCast(RowOf(Build(fixture), "chrome_corners"), NumberSetting)
        row.Write.Invoke(10)
        Assert.Equal(10, fixture.Preferences.ChromeCornerRadius)
        Assert.Equal(1, fixture.AppliedCount)
        Assert.Equal(10, row.Read.Invoke())
        Assert.Equal(6, row.DefaultValue.Invoke())
    End Sub

    <Fact>
    Public Sub BackgroundPreload_Rows_Follow_Defaults_And_Enablement()
        Dim fixture As New ViewerFixture()
        Dim page As SettingsPage = Build(fixture)
        Dim preloadRow As BoolSetting = DirectCast(RowOf(page, "background_preload"), BoolSetting)
        Dim bufferRow As NumberSetting = DirectCast(RowOf(page, "background_preload_buffer_size"), NumberSetting)

        Assert.Equal("BackgroundPreload", preloadRow.Key)
        Assert.True(CBool(preloadRow.DefaultValue.Invoke()))
        Assert.True(preloadRow.Read.Invoke())

        Assert.Equal("BackgroundPreloadBufferSize", bufferRow.Key)
        Assert.Equal(1, bufferRow.Minimum)
        Assert.Equal(20, bufferRow.Maximum)
        Assert.Equal(6, bufferRow.DefaultValue.Invoke())
        Assert.Equal(6, bufferRow.Read.Invoke())
        Assert.True(bufferRow.EnabledWhen.Invoke())

        bufferRow.Write.Invoke(12)
        Assert.Equal(12, fixture.Preferences.BackgroundPreloadBufferSize)
        Assert.Equal(1, fixture.AppliedCount)

        preloadRow.Write.Invoke(False)
        Assert.False(fixture.Preferences.BackgroundPreload)
        Assert.Equal(2, fixture.AppliedCount)
        Assert.False(bufferRow.EnabledWhen.Invoke())
        Assert.Equal(Localization.T("Сначала включите фоновую подгрузку."), bufferRow.DisabledReason.Invoke())
    End Sub

    <Fact>
    Public Sub ChromeScale_Is_Live_Slider_From_30_To_300_And_Applies_At_Once()
        Dim fixture As New ViewerFixture()
        Dim row As SliderSetting = DirectCast(RowOf(Build(fixture), "chrome_scale"), SliderSetting)
        Assert.Equal(30, row.Minimum)
        Assert.Equal(300, row.Maximum)
        Assert.Equal(100, row.DefaultValue.Invoke())
        Assert.True(row.Live)
        Assert.Equal(100, row.Read.Invoke())
        row.Write.Invoke(180)
        Assert.Equal(180, fixture.Preferences.ChromeScalePercent)
        Assert.Equal(1, fixture.AppliedCount)
        Assert.Equal(180, row.Read.Invoke())
    End Sub

    <Fact>
    Public Sub InterfaceScale_Legacy_Stores_Nothing()
        Dim fixture As New ViewerFixture()
        fixture.Preferences.InterfaceScaleRelativePercent = 0
        fixture.Preferences.InterfaceScalePercent = 125
        Dim row As ChoiceSetting = DirectCast(RowOf(Build(fixture), "interface_scale"), ChoiceSetting)
        Assert.Equal("legacy", row.Read.Invoke())
        Assert.Contains(row.Choices.Invoke(), Function(i) i.Id = "legacy")
        row.Write.Invoke("legacy")
        Assert.Equal(0, fixture.Preferences.InterfaceScaleRelativePercent)
        Assert.Equal(125, fixture.Preferences.InterfaceScalePercent)
        row.Write.Invoke("110")
        Assert.Equal(110, fixture.Preferences.InterfaceScaleRelativePercent)
        Assert.Equal(0, fixture.Preferences.InterfaceScalePercent)
    End Sub

    <Fact>
    Public Sub InterfaceLanguage_Write_Goes_To_The_Host_And_Lists_Every_Code()
        Dim fixture As New ViewerFixture()
        Dim row As ChoiceSetting = DirectCast(RowOf(Build(fixture), "interface_language"), ChoiceSetting)
        row.Write.Invoke("de")
        Assert.Contains("SetUiLanguage:de", fixture.SettingsHost.Calls)
        Dim items As ChoiceItem() = row.Choices.Invoke()
        Assert.Equal(Localization.Codes.Length, items.Length)
        Assert.All(items, Sub(i) Assert.Equal("flag." & i.Id, i.Image))
    End Sub

    <Fact>
    Public Async Function ResetPlaces_Command_Calls_The_Host() As Task
        Dim fixture As New ViewerFixture()
        Dim command As KitCommand = DirectCast(RowOf(Build(fixture), "chrome_reset_places"), ActionSetting).Commands(0)
        Await RunCommand(command, New FixtureSession())
        Assert.Contains("ResetChromePanelPlaces", fixture.SettingsHost.Calls)
    End Function

    <Fact>
    Public Sub Export_Asks_Only_When_Personal_Data_Is_Ticked()
        Dim page As SettingsPage = Build(New ViewerFixture())
        Dim export As KitCommand = DirectCast(RowOf(page, "settings_transfer"), ActionSetting).Commands(0)
        Dim context As New CommandContext(Nothing, Nothing, New FixtureSession())
        Assert.Null(export.Confirm.Invoke(context))
        DirectCast(RowOf(page, "settings_export_personal"), BoolSetting).Write.Invoke(True)
        Dim question As QuestionDialog = export.Confirm.Invoke(context)
        Assert.NotNull(question)
        Assert.Equal("q.settings-export-personal", question.Id)
        Assert.False(question.Answers.Single(Function(a) a.Id = "yes").Role = AnswerRole.Destructive)
        ' the field is False again each time the page is built (structure 2.5)
        Dim rebuilt As SettingsPage = Build(New ViewerFixture())
        Assert.False(DirectCast(RowOf(rebuilt, "settings_export_personal"), BoolSetting).Read.Invoke())
        Assert.Null(DirectCast(RowOf(rebuilt, "settings_transfer"), ActionSetting).Commands(0).Confirm.Invoke(context))
    End Sub

    <Fact>
    Public Sub Defaults_Has_No_Destructive_Default_Answer()
        Dim defaults As KitCommand = DirectCast(RowOf(Build(New ViewerFixture()), "settings_transfer"), ActionSetting).Commands(2)
        Assert.Equal(CommandRank.Destructive, defaults.Rank)
        Dim question As QuestionDialog = defaults.Confirm.Invoke(New CommandContext(Nothing, Nothing, New FixtureSession()))
        Assert.Equal("q.settings-defaults", question.Id)
        Assert.Contains(question.Answers, Function(a) a.Role = AnswerRole.Destructive)
        Assert.DoesNotContain(question.Answers, Function(a) a.Role = AnswerRole.Destructive AndAlso a.IsDefault)
        Assert.Equal("cancel", question.Answers.Single(Function(a) a.IsDefault).Id)
    End Sub

    <Fact>
    Public Sub ExportPersonalQuestion_Default_Is_The_Affirmative_Answer()
        Dim question As QuestionDialog = GeneralPage.ExportPersonalQuestion()
        Assert.Equal("yes", question.Answers.Single(Function(a) a.IsDefault).Id)
        Assert.Equal(AnswerRole.Cancel, question.Answers.Single(Function(a) a.Id = "cancel").Role)
    End Sub

    <Fact>
    Public Async Function Export_Writes_The_File_And_Says_So() As Task
        Dim fixture As New ViewerFixture()
        Dim path As String = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "fms-general-export-" & Guid.NewGuid().ToString("N") & ".fms-settings.json")
        fixture.SettingsHost.ExportPath = path
        Dim session As New FixtureSession()
        Try
            Await RunCommand(DirectCast(RowOf(Build(fixture), "settings_transfer"), ActionSetting).Commands(0), session)
            Assert.True(File.Exists(path))
            Dim notice = Assert.Single(session.Notices)
            Assert.Equal(Localization.T("Настройки экспортированы."), notice.Text)
            Assert.Equal(Tone.Ok, notice.Tone)
        Finally
            If File.Exists(path) Then File.Delete(path)
        End Try
    End Function

    <Fact>
    Public Async Function Export_Cancelled_Picker_Does_Nothing() As Task
        Dim fixture As New ViewerFixture()
        Dim session As New FixtureSession()
        Await RunCommand(DirectCast(RowOf(Build(fixture), "settings_transfer"), ActionSetting).Commands(0), session)
        Assert.Empty(session.Notices)
        Assert.Contains("PickSettingsExportPath", fixture.SettingsHost.Calls)
    End Function

    <Fact>
    Public Async Function Import_Of_The_Live_Profile_Says_No_Difference_And_Replaces_Nothing() As Task
        Dim fixture As New ViewerFixture()
        Dim path As String = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "fms-general-import-" & Guid.NewGuid().ToString("N") & ".fms-settings.json")
        ' The page compares the file against the live host state, so the file carries that state, whatever it is.
        Dim live As New SettingsHostState With {
            .UiLanguage = Localization.CurrentCode,
            .UiTheme = ThemeModes.ToSetting(ThemeService.Mode),
            .SlideshowIntervalSec = SettingsHostState.FromIntervalMs(Slideshow_Base_Interval_Ms)}
        File.WriteAllText(path, SettingsTransfer.ExportText(fixture.Preferences, False, live))
        fixture.SettingsHost.ImportPath = path
        Dim session As New FixtureSession()
        Try
            Await RunCommand(DirectCast(RowOf(Build(fixture), "settings_transfer"), ActionSetting).Commands(1), session)
            Assert.Equal(Localization.T("Файл прочитан. Отличий от текущих настроек нет."), Assert.Single(session.Notices).Text)
            Assert.Empty(session.Dialogs)
            Assert.DoesNotContain("ReplacePreferences", fixture.SettingsHost.Calls)
        Finally
            If File.Exists(path) Then File.Delete(path)
        End Try
    End Function

    <Fact>
    Public Async Function Import_Of_An_Unreadable_File_Says_So_In_Danger_Tone() As Task
        Dim fixture As New ViewerFixture()
        Dim path As String = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "fms-general-bad-" & Guid.NewGuid().ToString("N") & ".fms-settings.json")
        File.WriteAllText(path, "this is not json")
        fixture.SettingsHost.ImportPath = path
        Dim session As New FixtureSession()
        Try
            Await RunCommand(DirectCast(RowOf(Build(fixture), "settings_transfer"), ActionSetting).Commands(1), session)
            Assert.Equal(Tone.Danger, Assert.Single(session.Notices).Tone)
            Assert.Empty(session.Dialogs)
        Finally
            If File.Exists(path) Then File.Delete(path)
        End Try
    End Function

    <Fact>
    Public Sub SceneFrames_Of_The_Page_Are_Registered_In_The_Catalog()
        Dim ids As String() = ViewerUiCatalog.Scenes().Select(Function(s) s.Id).ToArray()
        For Each id In New String() {"q.settings-export-personal", "q.settings-defaults", "q.settings-write-failed",
                                     "q.profile-reset-nothing", "q.profile-reset-failed"}
            Assert.Contains(id, ids)
        Next
        Assert.All(ViewerUiCatalog.Scenes(), Sub(s) Assert.Equal(s.Id, s.Build.Invoke("default").Id))
    End Sub

    <Fact>
    Public Sub Ask_Conversion_Maps_Replace_To_Destructive_And_Merge_To_Affirmative()
        Dim question As QuestionDialog = PageRows.ToQuestion(AskSpecs.SettingsImport("x"))
        Assert.Equal(AnswerRole.Destructive, question.Answers(0).Role)
        Assert.Equal(AnswerRole.Affirmative, question.Answers(1).Role)
        Assert.Equal(AnswerRole.Cancel, question.Answers(2).Role)
        Assert.Equal("a2", question.Answers.Single(Function(a) a.IsDefault).Id)
    End Sub

End Class
