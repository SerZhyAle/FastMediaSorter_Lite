Option Strict On

Imports System.Linq
Imports System.Threading.Tasks
Imports fmsl
Imports Sza.UiKit.Model
Imports Ui.Tests.Fixtures
Imports Xunit

' FMSWIN-0393 20-F1: the pages `ocr` and `translation` of the window `settings` (structure/v-settings-a.md sections 11, 12).
' The pages read the disk and the Ollama process through two probes the facts replace, so the class is in the collection that
' serialises the viewer's process state and restores both probes after each fact.
<Trait("Kind", "UiKit")>
<Collection("ViewerProcessState")>
Public NotInheritable Class OcrTranslatePagesTests
    Implements IDisposable

    Private ReadOnly _runtimeProbe As Func(Of Boolean) = OcrPage.RuntimeProbe
    Private ReadOnly _serverProbe As Func(Of (Supported As Boolean, Installed As Boolean, Running As Boolean)) = TranslationPage.ServerProbe

    Public Sub Dispose() Implements IDisposable.Dispose
        OcrPage.RuntimeProbe = _runtimeProbe
        TranslationPage.ServerProbe = _serverProbe
    End Sub

    Private Shared Function BuildOcr(fixture As ViewerFixture) As SettingsPage
        Return CType(OcrPage.Node(fixture.Context()).Content.Invoke(), SettingsPage)
    End Function

    Private Shared Function BuildTranslation(fixture As ViewerFixture) As SettingsPage
        Return CType(TranslationPage.Node(fixture.Context()).Content.Invoke(), SettingsPage)
    End Function

    Private Shared Function RowOf(page As SettingsPage, id As String) As SettingBase
        Return page.Groups.SelectMany(Function(g) g.Rows).First(Function(r) r.Id = id)
    End Function

    Private Shared Function IdsOf(page As SettingsPage, groupId As String) As String()
        Return page.Groups.First(Function(g) g.Id = groupId).Rows.Select(Function(r) r.Id).ToArray()
    End Function

    Private Shared Function Run(command As KitCommand, session As FixtureSession) As Task
        Return command.Run.Invoke(New CommandContext(Nothing, Nothing, session))
    End Function

    ' ---- page ocr ------------------------------------------------------------------------------------------------

    <Fact>
    Public Sub Ocr_Node_And_Group_Follow_Structure_11()
        Dim fixture As New ViewerFixture()
        Dim node As PageNode = OcrPage.Node(fixture.Context())
        Assert.Equal("ocr", node.Id)
        Assert.Equal("action.extract-text", node.Glyph)
        Assert.Equal("settings.ocr", node.HelpId)
        Assert.Equal(Localization.T("Распознавание текста на изображениях: язык, качество и языковые данные."), node.Purpose)
        Dim page As SettingsPage = BuildOcr(fixture)
        Dim group As SettingGroup = Assert.Single(page.Groups)
        Assert.Equal("basic", group.Id)
        Assert.Equal(String.Empty, group.Caption)
        Assert.False(group.Collapsible)
        Assert.True(group.InitiallyOpen)
        Assert.Equal(New String() {"ocr_enabled", "ocr_auto", "ocr_source", "ocr_quality", "ocr_mode", "ocr_download", "ocr_packs"}, IdsOf(page, "basic"))
        Assert.All(group.Rows, Sub(r) Assert.Equal(ApplyMode.AtOnce, r.Apply))
    End Sub

    <Fact>
    Public Sub Ocr_Writes_Go_Through_The_Editor_And_Mark_The_Preferences_Dirty()
        Dim fixture As New ViewerFixture()
        Dim page As SettingsPage = BuildOcr(fixture)
        Dim settings As OcrTranslateSettings = fixture.SettingsHost.OcrSettings

        DirectCast(RowOf(page, "ocr_enabled"), BoolSetting).Write.Invoke(True)
        Assert.True(settings.Enabled)
        Assert.Equal(New String() {"OnOcrSettingsEdited:False,True", "MarkSettingsDirty"}, fixture.SettingsHost.Calls.ToArray())

        fixture.SettingsHost.Calls.Clear()
        DirectCast(RowOf(page, "ocr_quality"), ChoiceSetting).Write.Invoke("best")
        Assert.Equal("best", settings.OcrModelQuality)
        Assert.Equal(New String() {"OnOcrSettingsEdited:True,True", "MarkSettingsDirty"}, fixture.SettingsHost.Calls.ToArray())

        fixture.SettingsHost.Calls.Clear()
        DirectCast(RowOf(page, "ocr_source"), ChoiceSetting).Write.Invoke("de")
        Assert.Equal("de", settings.SourceLang)
        Assert.Equal("de", DirectCast(RowOf(page, "ocr_source"), ChoiceSetting).Read.Invoke())
    End Sub

    <Fact>
    Public Sub Ocr_Rows_Two_To_Five_Are_Greyed_Until_Ocr_Is_On()
        Dim fixture As New ViewerFixture()
        Dim page As SettingsPage = BuildOcr(fixture)
        Dim auto As SettingBase = RowOf(page, "ocr_auto")
        Assert.False(auto.EnabledWhen.Invoke())
        Assert.Equal(auto.Description & " " & Localization.TF("Доступно при включении: {0}.", Localization.T("Включить OCR")), auto.DisabledReason.Invoke())
        For Each id As String In New String() {"ocr_source", "ocr_quality", "ocr_mode"}
            Assert.False(RowOf(page, id).EnabledWhen.Invoke())
        Next
        Assert.Null(RowOf(page, "ocr_enabled").EnabledWhen)
        Assert.Null(RowOf(page, "ocr_download").EnabledWhen)
        fixture.SettingsHost.OcrSettings.Enabled = True
        Assert.True(auto.EnabledWhen.Invoke())
    End Sub

    <Fact>
    Public Sub Ocr_Source_Lists_Auto_First_And_The_Flag_Of_Each_Code()
        Dim row As ChoiceSetting = DirectCast(RowOf(BuildOcr(New ViewerFixture()), "ocr_source"), ChoiceSetting)
        Dim items As ChoiceItem() = row.Choices.Invoke()
        Assert.Equal(36, items.Length)
        Assert.Equal("auto", items(0).Id)
        Assert.Equal(Localization.T("Автоопределение"), items(0).Text)
        Assert.Null(items(0).Image)
        Assert.Equal("flag.de", items.First(Function(i) i.Id = "de").Image)
        Assert.Equal("Deutsch", items.First(Function(i) i.Id = "de").Text)
    End Sub

    <Fact>
    Public Sub Ocr_Mode_Reads_An_Unknown_Code_As_Auto()
        Dim fixture As New ViewerFixture()
        Dim row As ChoiceSetting = DirectCast(RowOf(BuildOcr(fixture), "ocr_mode"), ChoiceSetting)
        fixture.SettingsHost.OcrSettings.OcrPageMode = "bogus"
        Assert.Equal("auto", row.Read.Invoke())
        row.Write.Invoke("vertical")
        Assert.Equal("vertical", row.Read.Invoke())
        Assert.Equal(5, row.Choices.Invoke().Length)
    End Sub

    <Fact>
    Public Async Function Ocr_Download_State_Follows_The_Disk() As Task
        Dim fixture As New ViewerFixture()
        Dim page As SettingsPage = BuildOcr(fixture)
        Dim row As StateSetting = DirectCast(RowOf(page, "ocr_download"), StateSetting)
        Dim tess As String = OcrTranslateSettings.TessLanguages("auto")

        OcrPage.RuntimeProbe = Function() False
        Await page.Refresh.Invoke(Nothing)
        Assert.Equal(PartState.Broken, row.State.Invoke().State)
        Assert.Equal(Localization.T("OCR-движок не установлен."), row.Text.Invoke())
        Assert.Equal("ocr-download", row.State.Invoke().Repair.Id)

        OcrPage.RuntimeProbe = Function() True
        fixture.SettingsHost.MissingPacks.Add("rus")
        Await page.Refresh.Invoke(Nothing)
        Assert.Equal(PartState.Broken, row.State.Invoke().State)
        ' FMSWIN-0629 (OCR-OVERLAY 1.5 A.3): the sentence is followed by the missing sizes and the source host
        Assert.StartsWith(Localization.TF("Не установлено: пакет {0}", tess) & " ", row.Text.Invoke())
        Assert.Equal(Tone.Warning, row.Tone.Invoke())

        fixture.SettingsHost.MissingPacks.Clear()
        Await page.Refresh.Invoke(Nothing)
        Assert.Equal(PartState.Ready, row.State.Invoke().State)
        Assert.Equal(Localization.TF("Уже установлено: пакет {0}", tess), row.Text.Invoke())
        Assert.Equal(Tone.Ok, row.Tone.Invoke())
    End Function

    <Fact>
    Public Async Function Ocr_Download_Success_Says_Done_And_Measures_Again() As Task
        Dim fixture As New ViewerFixture()
        OcrPage.RuntimeProbe = Function() True
        fixture.SettingsHost.MissingPacks.Add("rus")
        Dim page As SettingsPage = BuildOcr(fixture)
        Dim row As StateSetting = DirectCast(RowOf(page, "ocr_download"), StateSetting)
        Await page.Refresh.Invoke(Nothing)
        Dim command As KitCommand = row.State.Invoke().Repair
        Dim tess As String = OcrTranslateSettings.TessLanguages("auto")
        Dim session As New FixtureSession()

        Await Run(command, session)

        Assert.Contains("DownloadOcrPackAsync:" & tess & ",False", fixture.SettingsHost.Calls)
        Dim notice = Assert.Single(session.Notices)
        Assert.Equal(Localization.TF("Готово: пакет {0}", tess), notice.Text)
        Assert.Equal(Tone.Ok, notice.Tone)
        Assert.Equal(1, session.RefreshCount)
        Assert.Single(session.StatusJobs)
        Assert.Equal(PartState.Ready, row.State.Invoke().State)
    End Function

    <Fact>
    Public Async Function Ocr_Download_Of_An_Installed_Pack_Says_So_And_Downloads_Nothing() As Task
        Dim fixture As New ViewerFixture()
        OcrPage.RuntimeProbe = Function() True
        fixture.SettingsHost.MissingPacks.Add("rus")
        Dim page As SettingsPage = BuildOcr(fixture)
        Dim row As StateSetting = DirectCast(RowOf(page, "ocr_download"), StateSetting)
        Await page.Refresh.Invoke(Nothing)
        Dim command As KitCommand = row.State.Invoke().Repair
        fixture.SettingsHost.MissingPacks.Clear()                     ' installed meanwhile
        Dim session As New FixtureSession()

        Await Run(command, session)

        Assert.DoesNotContain(fixture.SettingsHost.Calls, Function(c) c.StartsWith("DownloadOcrPackAsync"))
        Dim notice = Assert.Single(session.Notices)
        Assert.Equal(Localization.TF("Уже установлено: пакет {0}", OcrTranslateSettings.TessLanguages("auto")), notice.Text)
    End Function

    <Fact>
    Public Async Function Ocr_Download_Cancelled_Or_Refused_Says_Nothing() As Task
        Dim fixture As New ViewerFixture()
        OcrPage.RuntimeProbe = Function() True
        fixture.SettingsHost.MissingPacks.Add("rus")
        fixture.SettingsHost.DownloadPackResult = False
        Dim page As SettingsPage = BuildOcr(fixture)
        Await page.Refresh.Invoke(Nothing)
        Dim session As New FixtureSession()
        Await Run(DirectCast(RowOf(page, "ocr_download"), StateSetting).State.Invoke().Repair, session)
        Assert.Empty(session.Notices)
        Assert.Equal(PartState.Broken, DirectCast(RowOf(page, "ocr_download"), StateSetting).State.Invoke().State)
    End Function

    <Fact>
    Public Async Function Ocr_Source_And_Quality_Commits_Measure_The_Pack_Again() As Task
        Dim fixture As New ViewerFixture()
        OcrPage.RuntimeProbe = Function() True
        Dim page As SettingsPage = BuildOcr(fixture)
        Await page.Refresh.Invoke(Nothing)
        Dim row As StateSetting = DirectCast(RowOf(page, "ocr_download"), StateSetting)
        Assert.Equal(PartState.Ready, row.State.Invoke().State)

        fixture.SettingsHost.MissingPacks.Add("deu")
        DirectCast(RowOf(page, "ocr_source"), ChoiceSetting).Write.Invoke("de")
        page.AfterCommit.Invoke("ocr_source")
        Assert.Equal(PartState.Broken, row.State.Invoke().State)
        Assert.StartsWith(Localization.TF("Не установлено: пакет {0}", OcrTranslateSettings.TessLanguages("de")) & " ", row.Text.Invoke())

        fixture.SettingsHost.Calls.Clear()
        page.AfterCommit.Invoke("ocr_enabled")                          ' any other row: no disk read
        Assert.Empty(fixture.SettingsHost.Calls)
    End Function

    ' ---- page translation ----------------------------------------------------------------------------------------

    <Fact>
    Public Sub Translation_Node_And_Groups_Follow_Structure_12()
        Dim fixture As New ViewerFixture()
        Dim node As PageNode = TranslationPage.Node(fixture.Context())
        Assert.Equal("translation", node.Id)
        Assert.Equal("action.translate", node.Glyph)
        Assert.Equal("settings.translation", node.HelpId)
        Assert.Equal(Localization.T("Чем и на какой язык переводить распознанный текст и как показывать перевод поверх изображения."), node.Purpose)
        Dim page As SettingsPage = BuildTranslation(fixture)
        Assert.Equal(New String() {"basic", "provider"}, page.Groups.Select(Function(g) g.Id).ToArray())
        Assert.Equal(New String() {"ocr_target", "ocr_overlay_visible", "ocr_opacity"}, IdsOf(page, "basic"))
        Assert.Equal(New String() {"ocr_provider", "ocr_endpoint", "ocr_server", "ocr_model", "ocr_api"}, IdsOf(page, "provider"))
        Assert.Equal(Localization.T("Язык и панель перевода"), page.Groups(0).Caption)
        Assert.Equal(Localization.T("Сервис перевода"), page.Groups(1).Caption)
        Assert.Equal(Localization.T("Переводчик"), RowOf(page, "ocr_provider").Caption)
        Assert.All(page.Groups, Sub(g) Assert.True(g.InitiallyOpen AndAlso g.Collapsible))
        Assert.All(page.Groups.SelectMany(Function(g) g.Rows), Sub(r) Assert.Equal(ApplyMode.AtOnce, r.Apply))
    End Sub

    <Fact>
    Public Sub Translation_Target_Reads_An_Unlisted_Code_As_English()
        Dim fixture As New ViewerFixture()
        Dim row As ChoiceSetting = DirectCast(RowOf(BuildTranslation(fixture), "ocr_target"), ChoiceSetting)
        Assert.Equal(35, row.Choices.Invoke().Length)
        Assert.DoesNotContain(row.Choices.Invoke(), Function(i) i.Id = "auto")
        fixture.SettingsHost.OcrSettings.TargetLang = "xx"
        Assert.Equal("en", row.Read.Invoke())
        row.Write.Invoke("uk")
        Assert.Equal("uk", fixture.SettingsHost.OcrSettings.TargetLang)
        Assert.Equal(New String() {"OnOcrSettingsEdited:False,True", "MarkSettingsDirty"}, fixture.SettingsHost.Calls.ToArray())
    End Sub

    <Fact>
    Public Sub Translation_Overlay_Switch_Goes_To_The_Overlay_Port_And_Reads_The_Live_Flag()
        Dim fixture As New ViewerFixture()
        Dim row As BoolSetting = DirectCast(RowOf(BuildTranslation(fixture), "ocr_overlay_visible"), BoolSetting)
        Assert.True(row.Read.Invoke())
        row.Write.Invoke(False)
        Assert.Equal(New String() {"SetOcrOverlayVisibility:False", "MarkSettingsDirty"}, fixture.SettingsHost.Calls.ToArray())
        fixture.SettingsHost.OcrSettings.OverlayVisible = False       ' what the host does; the hotkey T does the same
        Assert.False(row.Read.Invoke())
    End Sub

    <Fact>
    Public Sub Translation_Opacity_Is_A_Percent_Slider_Over_The_Alpha_Byte()
        Dim fixture As New ViewerFixture()
        Dim row As SliderSetting = DirectCast(RowOf(BuildTranslation(fixture), "ocr_opacity"), SliderSetting)
        Assert.Equal(30, row.Minimum)
        Assert.Equal(100, row.Maximum)
        Assert.Equal(10, row.TickEvery)
        Assert.Equal(100, row.Read.Invoke())
        Assert.Equal("80 %", row.ValueText.Invoke(80))
        row.Write.Invoke(30)
        Assert.Equal(76, fixture.SettingsHost.OcrSettings.OverlayOpacity)
        Assert.Equal(30, row.Read.Invoke())
        Assert.Equal(New String() {"OnOcrSettingsEdited:False,False", "MarkSettingsDirty"}, fixture.SettingsHost.Calls.ToArray())
        fixture.SettingsHost.OcrSettings.OverlayOpacity = 40          ' a stored alpha below 76 shows 30 %
        Assert.Equal(30, row.Read.Invoke())
    End Sub

    <Fact>
    Public Sub Translation_Provider_Shows_Brand_Names_And_Greys_The_Rows_Of_The_Other_Provider()
        Dim fixture As New ViewerFixture()
        Dim page As SettingsPage = BuildTranslation(fixture)
        Dim provider As ChoiceSetting = DirectCast(RowOf(page, "ocr_provider"), ChoiceSetting)
        Assert.Equal(New String() {"ollama", "libretranslate"}, provider.Choices.Invoke().Select(Function(i) i.Id).ToArray())
        Assert.Equal(New String() {"Ollama", "LibreTranslate"}, provider.Choices.Invoke().Select(Function(i) i.Text).ToArray())
        Assert.Equal("ollama", provider.Read.Invoke())

        Assert.True(RowOf(page, "ocr_server").EnabledWhen.Invoke())
        Assert.True(RowOf(page, "ocr_model").EnabledWhen.Invoke())
        Assert.False(RowOf(page, "ocr_api").EnabledWhen.Invoke())
        Assert.Null(RowOf(page, "ocr_endpoint").EnabledWhen)
        Dim apiReason As String = RowOf(page, "ocr_api").DisabledReason.Invoke()
        Assert.Contains("LibreTranslate", apiReason)

        provider.Write.Invoke("libretranslate")
        Assert.Equal("libretranslate", fixture.SettingsHost.OcrSettings.Provider)
        Assert.False(RowOf(page, "ocr_server").EnabledWhen.Invoke())
        Assert.False(RowOf(page, "ocr_model").EnabledWhen.Invoke())
        Assert.True(RowOf(page, "ocr_api").EnabledWhen.Invoke())
        Assert.Contains("Ollama", RowOf(page, "ocr_server").DisabledReason.Invoke())
    End Sub

    <Fact>
    Public Sub Translation_Endpoint_Refuses_A_Wrong_Address_And_Clears_Results_When_It_Changes()
        Dim fixture As New ViewerFixture()
        Dim row As TextSetting = DirectCast(RowOf(BuildTranslation(fixture), "ocr_endpoint"), TextSetting)
        Assert.True(row.LtrValue)
        Assert.Equal(Localization.T("Укажите полный адрес HTTP или HTTPS."), row.Validate.Invoke("ftp://host"))
        Assert.True(String.IsNullOrEmpty(row.Validate.Invoke("")))
        Assert.True(String.IsNullOrEmpty(row.Validate.Invoke("http://localhost:11434")))
        row.Write.Invoke(" http://localhost:11434 ")
        Assert.Equal("http://localhost:11434", fixture.SettingsHost.OcrSettings.Endpoint)
        Assert.Equal(New String() {"ClearOcrResultCache", "MarkSettingsDirty"}, fixture.SettingsHost.Calls.ToArray())
    End Sub

    <Fact>
    Public Sub Translation_Api_Key_Is_Write_Only()
        Dim fixture As New ViewerFixture()
        Dim row As SecretSetting = DirectCast(RowOf(BuildTranslation(fixture), "ocr_api"), SecretSetting)
        Assert.False(row.HasValue.Invoke())
        row.Write.Invoke("s3cret")
        Assert.True(row.HasValue.Invoke())
        Assert.Equal("s3cret", fixture.SettingsHost.OcrSettings.ApiKey)
        row.Clear.Invoke()
        Assert.False(row.HasValue.Invoke())
        Assert.Equal(String.Empty, fixture.SettingsHost.OcrSettings.ApiKey)
        Assert.Equal(New String() {"ClearOcrResultCache", "MarkSettingsDirty", "ClearOcrResultCache", "MarkSettingsDirty"}, fixture.SettingsHost.Calls.ToArray())
        Assert.Equal(GetType(SecretSetting).GetProperties().Count(Function(p) p.Name = "Read"), 0)     ' no Read: the key never reaches a visual
    End Sub

    <Theory>
    <InlineData(False, False, False, "Ollama требует 64-разрядную Windows 10 или новее - на этом компьютере его не установить.", Nothing)>
    <InlineData(True, False, False, "Ollama не установлен - нажмите «Установить Ollama».", "ocr-ollama-install")>
    <InlineData(True, True, False, "Ollama не запущен - нажмите «Запустить Ollama».", "ocr-ollama-start")>
    Public Async Function Translation_Server_Offers_One_Repair_At_A_Time(supported As Boolean, installed As Boolean, running As Boolean,
                                                                        words As String, repairId As String) As Task
        Dim fixture As New ViewerFixture()
        TranslationPage.ServerProbe = Function() (supported, installed, running)
        Dim page As SettingsPage = BuildTranslation(fixture)
        Await page.Refresh.Invoke(Nothing)
        Dim row As StateSetting = DirectCast(RowOf(page, "ocr_server"), StateSetting)
        Dim state As Availability = row.State.Invoke()
        Assert.Equal(PartState.Broken, state.State)
        Assert.Equal(Localization.T(words), row.Text.Invoke())
        Assert.Equal(Tone.Warning, row.Tone.Invoke())
        If repairId Is Nothing Then
            Assert.Null(state.Repair)
        Else
            Assert.Equal(repairId, state.Repair.Id)
        End If
    End Function

    <Fact>
    Public Async Function Translation_Server_Running_Is_Ready() As Task
        Dim fixture As New ViewerFixture()
        TranslationPage.ServerProbe = Function() (True, True, True)
        Dim page As SettingsPage = BuildTranslation(fixture)
        Await page.Refresh.Invoke(Nothing)
        Dim row As StateSetting = DirectCast(RowOf(page, "ocr_server"), StateSetting)
        Assert.Equal(PartState.Ready, row.State.Invoke().State)
        Assert.Equal(Localization.T("Ollama запущен."), row.Text.Invoke())
        Assert.Equal(Tone.Ok, row.Tone.Invoke())
    End Function

    <Fact>
    Public Async Function Translation_Install_Notifies_The_Answer_And_Measures_Again() As Task
        Dim fixture As New ViewerFixture()
        fixture.SettingsHost.InstallOllamaResult = CommandResult.Ok("started")
        TranslationPage.ServerProbe = Function() (True, False, False)
        Dim page As SettingsPage = BuildTranslation(fixture)
        Await page.Refresh.Invoke(Nothing)
        Dim row As StateSetting = DirectCast(RowOf(page, "ocr_server"), StateSetting)
        Dim install As KitCommand = row.State.Invoke().Repair
        Dim session As New FixtureSession()

        TranslationPage.ServerProbe = Function() (True, True, False)
        Await Run(install, session)

        Assert.Contains("InstallOllamaAsync", fixture.SettingsHost.Calls)
        Dim notice = Assert.Single(session.Notices)
        Assert.Equal("started", notice.Text)
        Assert.Equal(Tone.Ok, notice.Tone)
        Assert.Equal(1, session.RefreshCount)
        Assert.Equal("ocr-ollama-start", row.State.Invoke().Repair.Id)
        Assert.False(row.Busy.Invoke())
    End Function

    <Fact>
    Public Async Function Translation_Install_Declined_Says_Nothing() As Task
        Dim fixture As New ViewerFixture()
        TranslationPage.ServerProbe = Function() (True, False, False)
        Dim page As SettingsPage = BuildTranslation(fixture)
        Await page.Refresh.Invoke(Nothing)
        Dim session As New FixtureSession()
        Await Run(DirectCast(RowOf(page, "ocr_server"), StateSetting).State.Invoke().Repair, session)
        Assert.Empty(session.Notices)
    End Function

    <Fact>
    Public Async Function Translation_Model_Pull_Needs_A_Name_And_Passes_Endpoint_And_Model() As Task
        Dim fixture As New ViewerFixture()
        fixture.SettingsHost.PullModelResult = CommandResult.Ok("pulled")
        Dim row As TextSetting = DirectCast(RowOf(BuildTranslation(fixture), "ocr_model"), TextSetting)
        Dim pull As KitCommand = row.Command
        Dim context As New CommandContext(Nothing, Nothing, New FixtureSession())
        Assert.Equal("ocr-model-pull", pull.Id)
        Assert.Equal("qwen2.5:3b", row.Read.Invoke())
        Assert.True(pull.CanRun.Invoke(context))

        row.Write.Invoke("")
        Assert.False(pull.CanRun.Invoke(context))
        Assert.Equal(Localization.T("Укажите имя модели (например, llama3.2)"), pull.DisabledReason.Invoke(context))

        row.Write.Invoke("  llama3.2 ")
        Assert.Equal("llama3.2", row.Read.Invoke())
        fixture.SettingsHost.OcrSettings.Endpoint = "http://localhost:11434"
        Dim session As New FixtureSession()
        Await Run(pull, session)
        Assert.Contains("PullOllamaModelAsync:http://localhost:11434,llama3.2", fixture.SettingsHost.Calls)
        Assert.Equal("pulled", Assert.Single(session.Notices).Text)
        Assert.Equal(1, session.RefreshCount)

        fixture.SettingsHost.OcrSettings.Provider = "libretranslate"
        Assert.False(pull.CanRun.Invoke(context))
    End Function

    ' ---- shared -------------------------------------------------------------------------------------------------

    <Fact>
    Public Sub Both_Pages_Share_One_Editor_Per_Context_And_Each_Context_Gets_Its_Own()
        Dim first As New ViewerFixture()
        Dim second As New ViewerFixture()
        Dim ctx As ViewerPageContext = first.Context()
        Assert.Same(OcrPage.OcrEditorFor(ctx), OcrPage.OcrEditorFor(ctx))
        Assert.NotSame(OcrPage.OcrEditorFor(ctx), OcrPage.OcrEditorFor(second.Context()))

        ' a write on `ocr` is visible on `translation`: one settings object
        DirectCast(CType(OcrPage.Node(ctx).Content.Invoke(), SettingsPage).Groups(0).Rows(0), BoolSetting).Write.Invoke(True)
        Assert.True(first.SettingsHost.OcrSettings.Enabled)
        Assert.False(second.SettingsHost.OcrSettings.Enabled)
    End Sub

    <Fact>
    Public Sub Tree_Lists_Ocr_And_Translation_Under_Text_On_Images()
        Dim spec As WindowSpec = SettingsWindow.Spec(New ViewerFixture().Context())
        Dim section As NavSection = spec.Tree.Invoke().Sections.First(Function(s) s.Id = "image-text")
        Assert.Equal(New String() {"ocr", "translation"}, section.Entries.OfType(Of PageNode)().Select(Function(n) n.Id).ToArray())
    End Sub
End Class
