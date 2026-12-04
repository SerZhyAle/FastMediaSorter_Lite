Option Strict On

Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports fmsl
Imports Sza.UiKit.Model
Imports Ui.Tests.Fixtures
Imports Xunit

' FMSWIN-0393 20-C3: the page `images` of the window `settings` (structure/v-settings-a.md section 4).
' The rows write Common_Module flags (process-wide), so the class is in the collection that serialises the viewer's
' process state, and each fact that writes a flag restores it.
<Trait("Kind", "UiKit")>
<Collection("ViewerProcessState")>
Public NotInheritable Class ImagesPageTests

    ''' <summary>The module flags the page writes, put back after a fact.</summary>
    Private NotInheritable Class Flags
        Implements IDisposable

        Private ReadOnly _exif As Boolean = Is_Exif_AutoRotate
        Private ReadOnly _wheel As Boolean = Zoom_Wheel_Zooms
        Private ReadOnly _hq As Boolean = Is_HighQuality_Scaling
        Private ReadOnly _overlay As Boolean = Is_Show_Info_Overlay
        Private ReadOnly _persp As Boolean = Is_Pespective
        Private ReadOnly _dynamic As Boolean = Is_Dynamic_Perspective
        Private ReadOnly _animated As Boolean = Is_Animated_Perspective
        Private ReadOnly _speed As HaloAnimationSpeed = Halo_Animation_Speed
        Private ReadOnly _colour As Integer = Form_Color_Scheme
        Private ReadOnly _interval As Integer = Slideshow_Base_Interval_Ms
        Private ReadOnly _probe As Func(Of Boolean) = ImagesPage.FfmpegProbe
        Private ReadOnly _install As Func(Of IntPtr, Task(Of Boolean)) = ImagesPage.FfmpegInstall

        Public Sub Dispose() Implements IDisposable.Dispose
            Is_Exif_AutoRotate = _exif
            Zoom_Wheel_Zooms = _wheel
            Is_HighQuality_Scaling = _hq
            Is_Show_Info_Overlay = _overlay
            Is_Pespective = _persp
            Is_Dynamic_Perspective = _dynamic
            Is_Animated_Perspective = _animated
            Halo_Animation_Speed = _speed
            Form_Color_Scheme = _colour
            Slideshow_Base_Interval_Ms = _interval
            ImagesPage.FfmpegProbe = _probe
            ImagesPage.FfmpegInstall = _install
        End Sub
    End Class

    Private Shared Function Build(fixture As ViewerFixture) As SettingsPage
        Return CType(ImagesPage.Node(fixture.Context()).Content.Invoke(), SettingsPage)
    End Function

    Private Shared Function RowOf(page As SettingsPage, id As String) As SettingBase
        Return page.Groups.SelectMany(Function(g) g.Rows).First(Function(r) r.Id = id)
    End Function

    Private Shared Function GroupOf(page As SettingsPage, id As String) As SettingGroup
        Return page.Groups.First(Function(g) g.Id = id)
    End Function

    Private Shared Function IdsOf(group As SettingGroup) As String()
        Return group.Rows.Select(Function(r) r.Id).ToArray()
    End Function

    <Fact>
    Public Sub Node_Is_Images_With_Purpose_And_Help()
        Dim node As PageNode = ImagesPage.Node(New ViewerFixture().Context())
        Assert.Equal("images", node.Id)
        Assert.Equal("view.screen", node.Glyph)
        Assert.Equal("settings.images", node.HelpId)
        Assert.Equal(Localization.T("Как показывается изображение, что рисуется вокруг него и как идёт слайд-шоу."), node.Purpose)
        Assert.NotNull(node.Content)
    End Sub

    <Fact>
    Public Sub Page_Has_Four_Groups_With_The_Rows_Of_Structure_4()
        Dim page As SettingsPage = Build(New ViewerFixture())
        Assert.Equal(New String() {"basic", "info", "background", "slideshow"}, page.Groups.Select(Function(g) g.Id).ToArray())
        Assert.Equal(New Boolean() {True, True, False, True}, page.Groups.Select(Function(g) g.InitiallyOpen).ToArray())
        ' basic: 5 rows + the state row of the K6 fallback (structure 4.2, row 5)
        Assert.Equal(New String() {"new_image_scale", "exif_rotate", "wheel_zooms", "hq_scaling", "animated_via_video",
                                   "animated_via_video_ffmpeg"}, IdsOf(GroupOf(page, "basic")))
        Assert.Equal(New String() {"show_info_overlay", "show_picture_size", "show_file_size", "show_file_date"}, IdsOf(GroupOf(page, "info")))
        Assert.Equal(New String() {"background_color", "perspective", "dynamic_perspective", "animated_perspective", "halo_speed"},
                     IdsOf(GroupOf(page, "background")))
        Assert.Equal(New String() {"slideshow_interval", "slideshow_random_order", "stop_slideshow_manual", "slideshow_ui"},
                     IdsOf(GroupOf(page, "slideshow")))
        Assert.All(page.Groups.SelectMany(Function(g) g.Rows), Sub(r) Assert.Equal(ApplyMode.AtOnce, r.Apply))
    End Sub

    <Fact>
    Public Sub Groups_Carry_Captions_And_The_Info_Description()
        Dim page As SettingsPage = Build(New ViewerFixture())
        Assert.Equal(Localization.T("Показ"), GroupOf(page, "basic").Caption)
        Dim info As SettingGroup = GroupOf(page, "info")
        Assert.Equal(Localization.T("Сведения о файле"), info.Caption)
        Assert.Equal(GroupFlow.Auto, info.Flow)
        Assert.Equal(Localization.T("Имя и позиция файла могут рисоваться поверх изображения; размеры, размер и дата добавляются в информационную строку с именем файла."),
                     info.Description)
        Assert.Equal(Localization.T("Фон изображения"), GroupOf(page, "background").Caption)
        Assert.Equal(Localization.T("Поведение слайд-шоу"), GroupOf(page, "slideshow").Caption)
    End Sub

    <Fact>
    Public Sub NewImageScale_Reads_An_Unknown_Value_As_Fit_And_Stores_And_Applies()
        Dim fixture As New ViewerFixture()
        Dim row As ChoiceSetting = DirectCast(RowOf(Build(fixture), "new_image_scale"), ChoiceSetting)
        fixture.Preferences.NewImageScaleMode = "bogus"
        Assert.Equal("fit", row.Read.Invoke())
        Assert.Equal("fit", row.DefaultValue.Invoke())
        Assert.Equal(New String() {"fit", "actual", "perFolder"}, row.Choices.Invoke().Select(Function(c) c.Id).ToArray())
        row.Write.Invoke("perFolder")
        Assert.Equal("perFolder", fixture.Preferences.NewImageScaleMode)
        Assert.Equal(1, fixture.AppliedCount)
    End Sub

    <Fact>
    Public Sub ModuleFlag_Rows_Write_The_Flag_And_Save_At_Once()
        Using New Flags()
            Dim fixture As New ViewerFixture()
            Dim page As SettingsPage = Build(fixture)
            DirectCast(RowOf(page, "exif_rotate"), BoolSetting).Write.Invoke(False)
            Assert.False(Is_Exif_AutoRotate)
            DirectCast(RowOf(page, "wheel_zooms"), BoolSetting).Write.Invoke(True)
            Assert.True(Zoom_Wheel_Zooms)
            Assert.Equal(New String() {"SaveSettingsNow", "SaveSettingsNow"}, fixture.SettingsHost.Calls.ToArray())
            Assert.Equal(0, fixture.AppliedCount)             ' a module flag is not a preference: nothing to apply
        End Using
    End Sub

    <Fact>
    Public Sub HqScaling_And_InfoOverlay_Repaint_Before_The_Save()
        Using New Flags()
            Dim fixture As New ViewerFixture()
            Dim page As SettingsPage = Build(fixture)
            DirectCast(RowOf(page, "hq_scaling"), BoolSetting).Write.Invoke(False)
            Assert.False(Is_HighQuality_Scaling)
            DirectCast(RowOf(page, "show_info_overlay"), BoolSetting).Write.Invoke(True)
            Assert.True(Is_Show_Info_Overlay)
            Assert.Equal(New String() {"RepaintMedia", "SaveSettingsNow", "RepaintMedia", "SaveSettingsNow"}, fixture.SettingsHost.Calls.ToArray())
        End Using
    End Sub

    <Fact>
    Public Sub InfoFlag_Rows_Go_Through_The_Host_And_Save()
        Dim fixture As New ViewerFixture()
        Dim page As SettingsPage = Build(fixture)
        Dim row As BoolSetting = DirectCast(RowOf(page, "show_file_date"), BoolSetting)
        Assert.True(row.Read.Invoke())
        Assert.True(row.DefaultValue.Invoke())
        row.Write.Invoke(False)
        Assert.False(row.Read.Invoke())
        Assert.Equal(New String() {"SetInfoFlag:show_file_date=False", "SaveSettingsNow"}, fixture.SettingsHost.Calls.ToArray())
        DirectCast(RowOf(page, "show_picture_size"), BoolSetting).Write.Invoke(False)
        DirectCast(RowOf(page, "show_file_size"), BoolSetting).Write.Invoke(False)
        Assert.False(fixture.SettingsHost.InfoFlag("show_picture_size"))
        Assert.False(fixture.SettingsHost.InfoFlag("show_file_size"))
    End Sub

    <Fact>
    Public Sub AnimatedViaVideo_Purges_The_Store_Only_When_Switched_Off()
        Dim fixture As New ViewerFixture()
        Dim row As BoolSetting = DirectCast(RowOf(Build(fixture), "animated_via_video"), BoolSetting)
        row.Write.Invoke(True)
        Assert.DoesNotContain("PurgeAnimationVideoStore", fixture.SettingsHost.Calls)
        row.Write.Invoke(False)
        Assert.False(fixture.Preferences.AnimatedViaVideo)
        Assert.Contains("PurgeAnimationVideoStore", fixture.SettingsHost.Calls)
        Assert.Equal(2, fixture.AppliedCount)
    End Sub

    <Fact>
    Public Sub Background_Chain_Is_Greyed_By_The_Row_Above_And_Names_The_First_Parent_That_Is_Off()
        Using New Flags()
            Dim page As SettingsPage = Build(New ViewerFixture())
            Dim dynamic As SettingBase = RowOf(page, "dynamic_perspective")
            Dim animated As SettingBase = RowOf(page, "animated_perspective")
            Dim speed As SettingBase = RowOf(page, "halo_speed")
            Dim reasonPerspective As String = Localization.T("Сначала включите перспективный фон.")
            Dim reasonDynamic As String = Localization.T("Сначала включите динамический ореол.")
            Dim reasonAnimated As String = Localization.T("Сначала включите анимацию ореола.")

            Is_Pespective = False : Is_Dynamic_Perspective = True : Is_Animated_Perspective = True
            Assert.False(dynamic.EnabledWhen.Invoke())
            Assert.False(animated.EnabledWhen.Invoke())
            Assert.False(speed.EnabledWhen.Invoke())
            Assert.Equal(reasonPerspective, dynamic.DisabledReason.Invoke())
            Assert.Equal(reasonPerspective, animated.DisabledReason.Invoke())
            Assert.Equal(reasonPerspective, speed.DisabledReason.Invoke())

            Is_Pespective = True : Is_Dynamic_Perspective = False
            Assert.True(dynamic.EnabledWhen.Invoke())
            Assert.False(animated.EnabledWhen.Invoke())
            Assert.Equal(reasonDynamic, animated.DisabledReason.Invoke())
            Assert.Equal(reasonDynamic, speed.DisabledReason.Invoke())

            Is_Dynamic_Perspective = True : Is_Animated_Perspective = False
            Assert.True(animated.EnabledWhen.Invoke())
            Assert.False(speed.EnabledWhen.Invoke())
            Assert.Equal(reasonAnimated, speed.DisabledReason.Invoke())

            Is_Animated_Perspective = True
            Assert.True(speed.EnabledWhen.Invoke())
            ' greying never resets a value
            Is_Pespective = False
            Assert.True(Is_Dynamic_Perspective)
            Assert.True(Is_Animated_Perspective)
        End Using
    End Sub

    <Fact>
    Public Sub Background_Rows_Write_The_Flags_Refresh_The_Bars_And_Save()
        Using New Flags()
            Dim fixture As New ViewerFixture()
            Dim page As SettingsPage = Build(fixture)
            DirectCast(RowOf(page, "perspective"), BoolSetting).Write.Invoke(False)
            Assert.False(Is_Pespective)
            DirectCast(RowOf(page, "dynamic_perspective"), BoolSetting).Write.Invoke(True)
            Assert.True(Is_Dynamic_Perspective)
            DirectCast(RowOf(page, "animated_perspective"), BoolSetting).Write.Invoke(False)
            Assert.False(Is_Animated_Perspective)
            DirectCast(RowOf(page, "halo_speed"), ChoiceSetting).Write.Invoke("fast")
            Assert.Equal(HaloAnimationSpeed.Fast, Halo_Animation_Speed)
            Assert.Equal(New String() {"RefreshPerspective", "SaveSettingsNow", "RefreshPerspective", "SaveSettingsNow",
                                       "RefreshPerspective", "SaveSettingsNow", "RefreshPerspective", "SaveSettingsNow"},
                         fixture.SettingsHost.Calls.ToArray())
        End Using
    End Sub

    <Fact>
    Public Sub HaloSpeed_Reads_Unknown_As_Medium_And_Describes_All_Three_In_One_Key()
        Using New Flags()
            Dim row As ChoiceSetting = DirectCast(RowOf(Build(New ViewerFixture()), "halo_speed"), ChoiceSetting)
            Halo_Animation_Speed = CType(7, HaloAnimationSpeed)
            Assert.Equal("medium", row.Read.Invoke())
            Halo_Animation_Speed = HaloAnimationSpeed.Slow
            Assert.Equal("slow", row.Read.Invoke())
            Assert.Equal("medium", row.DefaultValue.Invoke())
            Assert.Equal(New String() {"slow", "medium", "fast"}, row.Choices.Invoke().Select(Function(c) c.Id).ToArray())
            Assert.Equal(Localization.T("Медленная: 350 ms; Средняя: 175 ms; Быстрая: 88 ms."), row.Description)
        End Using
    End Sub

    <Fact>
    Public Sub BackgroundColor_Has_Six_Modes_Reads_Out_Of_Range_As_Black_And_Does_Not_Repaint()
        Using New Flags()
            Dim fixture As New ViewerFixture()
            Dim row As ChoiceSetting = DirectCast(RowOf(Build(fixture), "background_color"), ChoiceSetting)
            Assert.Equal(New String() {"0", "1", "2", "3", "4", "5"}, row.Choices.Invoke().Select(Function(c) c.Id).ToArray())
            Form_Color_Scheme = 9
            Assert.Equal("1", row.Read.Invoke())
            Assert.Equal("1", row.DefaultValue.Invoke())
            row.Write.Invoke("4")
            Assert.Equal(4, Form_Color_Scheme)
            Assert.Equal("4", row.Read.Invoke())
            Assert.Equal(New String() {"SaveSettingsNow"}, fixture.SettingsHost.Calls.ToArray())   ' no repaint call (structure 4.4)
        End Using
    End Sub

    <Fact>
    Public Sub Background_Group_Declares_No_Summary()
        Assert.Null(GroupOf(Build(New ViewerFixture()), "background").Summary)
    End Sub

    <Fact>
    Public Sub SlideshowInterval_Is_Seconds_Over_Milliseconds_And_Keeps_The_Old_Spelling_As_A_Keyword()
        Using New Flags()
            Dim fixture As New ViewerFixture()
            Dim row As DecimalSetting = DirectCast(RowOf(Build(fixture), "slideshow_interval"), DecimalSetting)
            Assert.Equal(Localization.T("Интервал слайд-шоу"), row.Caption)
            Assert.Contains(Localization.T("Интервал слайдшоу"), row.Keywords)
            Assert.Equal(1D, row.Minimum)
            Assert.Equal(120D, row.Maximum)
            Assert.Equal(0.1D, row.Increment)
            Assert.Equal(1, row.Decimals)
            Assert.Equal(10D, row.DefaultValue.Invoke())
            Slideshow_Base_Interval_Ms = 1234                  ' an older stored value is read whole, shown with one decimal
            Assert.Equal(1.234D, row.Read.Invoke())
            row.Write.Invoke(2.5D)
            Assert.Equal(2500, Slideshow_Base_Interval_Ms)
            Assert.Equal(New String() {"SaveSettingsNow"}, fixture.SettingsHost.Calls.ToArray())
        End Using
    End Sub

    <Fact>
    Public Sub RandomOrder_Reads_A_Stored_Random_As_ShuffleCycle()
        Dim fixture As New ViewerFixture()
        Dim page As SettingsPage = Build(fixture)
        Dim row As ChoiceSetting = DirectCast(RowOf(page, "slideshow_random_order"), ChoiceSetting)
        fixture.Preferences.SlideshowRandomOrder = "random"
        Assert.Equal("shuffleCycle", row.Read.Invoke())
        Assert.Equal("natural", row.DefaultValue.Invoke())
        Assert.Equal(New String() {"natural", "shuffleCycle"}, row.Choices.Invoke().Select(Function(c) c.Id).ToArray())
        row.Write.Invoke("natural")
        Assert.Equal("natural", fixture.Preferences.SlideshowRandomOrder)
        Dim stopRow As BoolSetting = DirectCast(RowOf(page, "stop_slideshow_manual"), BoolSetting)
        stopRow.Write.Invoke(True)
        Assert.True(fixture.Preferences.StopSlideshowOnManualNavigation)
        Dim uiRow As ChoiceSetting = DirectCast(RowOf(page, "slideshow_ui"), ChoiceSetting)
        Assert.Equal(New String() {"none", "toolbar", "toolbarAndStatus"}, uiRow.Choices.Invoke().Select(Function(c) c.Id).ToArray())
        uiRow.Write.Invoke("toolbar")
        Assert.Equal("toolbar", fixture.Preferences.SlideshowUiMode)
        Assert.Equal(3, fixture.AppliedCount)
    End Sub

    <Fact>
    Public Async Function Ffmpeg_Command_Is_Drawn_Only_While_The_Runtime_Is_Missing() As Task
        Using New Flags()
            ImagesPage.FfmpegProbe = Function() False
            Dim page As SettingsPage = Build(New ViewerFixture())
            Dim row As InfoSetting = DirectCast(RowOf(page, "animated_via_video_ffmpeg"), InfoSetting)
            Dim command As KitCommand = row.Command
            Assert.Equal("ffmpeg_download", command.Id)
            Assert.Equal(Localization.T("Загрузить.."), command.Caption)
            Assert.Equal("action.download", command.Glyph)

            Await page.Refresh.Invoke(CancellationToken.None)         ' the cached state is filled off the UI thread
            Assert.Equal(PartState.Ready, command.Availability.Invoke().State)
            Assert.Equal(Localization.T("FFmpeg: не установлен"), row.Value.Invoke())
            Assert.Equal(Tone.Warning, row.Tone.Invoke())

            ImagesPage.FfmpegProbe = Function() True
            Await page.Refresh.Invoke(CancellationToken.None)
            Assert.Equal(PartState.Absent, command.Availability.Invoke().State)
            Assert.Equal(Localization.T("FFmpeg: установлен"), row.Value.Invoke())
        End Using
    End Function

    <Fact>
    Public Async Function Ffmpeg_Download_Runs_The_Flow_Then_Reads_The_State_Again_And_Refreshes_The_Page() As Task
        Using New Flags()
            Dim installed As Boolean = False
            Dim calls As Integer = 0
            ImagesPage.FfmpegProbe = Function() installed
            ImagesPage.FfmpegInstall = Function(owner)
                                           calls += 1
                                           installed = True
                                           Return Task.FromResult(True)
                                       End Function
            Dim page As SettingsPage = Build(New ViewerFixture())
            Dim row As InfoSetting = DirectCast(RowOf(page, "animated_via_video_ffmpeg"), InfoSetting)
            Await page.Refresh.Invoke(CancellationToken.None)
            Assert.Equal(PartState.Ready, row.Command.Availability.Invoke().State)

            Dim session As New FixtureSession()
            Await row.Command.Run.Invoke(New CommandContext(Nothing, Nothing, session))
            Assert.Equal(1, calls)
            Assert.Equal(1, session.RefreshCount)
            Assert.Equal(PartState.Absent, row.Command.Availability.Invoke().State)
            Assert.True(row.Command.CanRun.Invoke(Nothing))
        End Using
    End Function

    <Fact>
    Public Async Function Ffmpeg_Download_Failure_Is_Logged_And_Leaves_The_Command_Usable() As Task
        Using New Flags()
            ImagesPage.FfmpegProbe = Function() False
            ImagesPage.FfmpegInstall = Function(owner) Task.FromException(Of Boolean)(New InvalidOperationException("offline"))
            Dim page As SettingsPage = Build(New ViewerFixture())
            Dim row As InfoSetting = DirectCast(RowOf(page, "animated_via_video_ffmpeg"), InfoSetting)
            Dim session As New FixtureSession()
            Await row.Command.Run.Invoke(New CommandContext(Nothing, Nothing, session))
            Assert.Equal(1, session.RefreshCount)
            Assert.Equal(PartState.Ready, row.Command.Availability.Invoke().State)
            Assert.True(row.Command.CanRun.Invoke(Nothing))
        End Using
    End Function

End Class
