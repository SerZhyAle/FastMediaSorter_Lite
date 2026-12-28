Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Windows.Media
Imports System.Windows.Media.Imaging
Imports Xunit

''' <summary>
''' The attestation half of the built-program capture (FMSWIN-0486): which account may write the programs' settings
''' hive, what a picture must look like to be called light or dark, and that a refused configuration writes nothing.
''' Pure functions of <see cref="ShownCapture"/>; no window is shown and no hive is written.
''' </summary>
<Trait("Kind", "UiKit")>
Public NotInheritable Class CaptureAttestationFacts

    <Theory>
    <InlineData("fmscap", "fmscap")>
    <InlineData("FMSCAP-2", "FMSCAP-2")>
    <InlineData("fmscap01", "fmscap01")>
    <InlineData("WDAGUtilityAccount", "WDAGUtilityAccount")>
    <InlineData("wdagutilityaccount", "wdagutilityaccount")>
    Public Sub A_disposable_account_is_named_by_its_name(user As String, expected As String)
        Assert.Equal(expected, ShownCapture.DisposableAccountName(user))
    End Sub

    <Theory>
    <InlineData("serzh")>
    <InlineData("sza")>
    <InlineData("Administrator")>
    <InlineData("myfmscap")>
    <InlineData("capture")>
    <InlineData("")>
    <InlineData(Nothing)>
    Public Sub Any_other_account_is_not_disposable(user As String)
        Assert.Equal("", ShownCapture.DisposableAccountName(user))
    End Sub

    <Theory>
    <InlineData("light", 0.95, True)>
    <InlineData("light", 0.5, True)>
    <InlineData("light", 0.49, False)>
    <InlineData("light", 0.1, False)>
    <InlineData("dark", 0.05, True)>
    <InlineData("dark", 0.4, True)>
    <InlineData("dark", 0.41, False)>
    <InlineData("dark", 0.9, False)>
    <InlineData("contrast", 0.0, True)>
    <InlineData("contrast", 1.0, True)>
    Public Sub A_picture_must_look_like_the_theme_it_is_attested_as(theme As String, luminance As Double, accepted As Boolean)
        Dim refusal As String = ShownCapture.ThemeRenderRefusal(theme, luminance)
        If accepted Then
            Assert.Null(refusal)
        Else
            Assert.NotNull(refusal)
            Assert.Contains(theme, refusal)
        End If
    End Sub

    <Theory>
    <InlineData(96UI, 100)>
    <InlineData(120UI, 125)>
    <InlineData(144UI, 150)>
    <InlineData(168UI, 175)>
    <InlineData(192UI, 200)>
    <InlineData(216UI, 225)>
    Public Sub A_dpi_value_is_the_display_scale_in_percent(dpi As UInteger, expected As Integer)
        Assert.Equal(expected, ShownCapture.ScaleOfDpi(dpi))
    End Sub

    <Fact>
    Public Sub Mean_luminance_tells_a_white_picture_from_a_black_one_and_a_grey_one_between()
        Assert.InRange(ShownCapture.MeanLuminance(Solid(255)), 0.99, 1.0)
        Assert.InRange(ShownCapture.MeanLuminance(Solid(0)), 0.0, 0.01)
        Assert.InRange(ShownCapture.MeanLuminance(Solid(128)), 0.45, 0.55)
    End Sub

    <Fact>
    Public Sub A_picture_the_program_drew_in_the_other_theme_is_refused()
        Assert.NotNull(ShownCapture.ThemeRenderRefusal("light", ShownCapture.MeanLuminance(Solid(20))))
        Assert.NotNull(ShownCapture.ThemeRenderRefusal("dark", ShownCapture.MeanLuminance(Solid(240))))
        Assert.Null(ShownCapture.ThemeRenderRefusal("light", ShownCapture.MeanLuminance(Solid(240))))
        Assert.Null(ShownCapture.ThemeRenderRefusal("dark", ShownCapture.MeanLuminance(Solid(20))))
    End Sub

    <Theory>
    <InlineData("xx", "dark")>
    <InlineData("", "light")>
    <InlineData("RU", "light")>
    Public Sub An_unknown_language_is_refused_before_anything_is_written(language As String, theme As String)
        Dim refusal As String = ShownCapture.ConfigureDisposableProfile(language, theme)
        Assert.NotNull(refusal)
        Assert.Contains("UI language", refusal)
    End Sub

    <Theory>
    <InlineData("pink")>
    <InlineData("")>
    <InlineData("Dark")>
    Public Sub An_unknown_theme_is_refused_before_anything_is_written(theme As String)
        Dim refusal As String = ShownCapture.ConfigureDisposableProfile("ru", theme)
        Assert.NotNull(refusal)
        Assert.Contains("theme", refusal)
    End Sub

    ''' <summary>
    ''' Outside a disposable account the configuration refuses and the owner's own hive keeps its values. Skipped
    ''' (passes) when the suite itself runs in a disposable account, where writing is the intended behaviour.
    ''' </summary>
    <Fact>
    Public Sub The_machines_own_profile_is_never_written()
        If ShownCapture.DisposableProfileName().Length > 0 Then Return
        Const app As String = "SZA"
        Const section As String = "FastMediaSorter"
        Dim before As String = Microsoft.VisualBasic.Interaction.GetSetting(app, section, "UiLanguage", "<none>")
        Dim beforeTheme As String = Microsoft.VisualBasic.Interaction.GetSetting(app, section, "UiTheme", "<none>")

        Dim refusal As String = ShownCapture.ConfigureDisposableProfile("de", "dark")

        Assert.NotNull(refusal)
        Assert.Contains("disposable", refusal)
        Assert.Equal(before, Microsoft.VisualBasic.Interaction.GetSetting(app, section, "UiLanguage", "<none>"))
        Assert.Equal(beforeTheme, Microsoft.VisualBasic.Interaction.GetSetting(app, section, "UiTheme", "<none>"))
    End Sub

    ''' <summary>
    ''' The own-account route (owner decision of 2026-12-02): what the snapshot saved comes back exactly, and a value
    ''' that was not there is deleted again. Runs against a scratch settings application name, never the programs' hive.
    ''' </summary>
    <Fact>
    Public Sub A_snapshot_puts_the_saved_values_back_and_deletes_the_ones_that_were_absent()
        Dim app As String = "FmsCaptureFacts_" & Guid.NewGuid().ToString("N")
        Const section As String = "FastMediaSorter"
        Try
            Microsoft.VisualBasic.Interaction.SaveSetting(app, section, "UiLanguage", "ru")
            Microsoft.VisualBasic.Interaction.SaveSetting(app, section, "UiTheme", "system")
            Dim snapshot As Dictionary(Of String, String) = ShownCapture.SnapshotValues(app, section)

            Assert.Null(ShownCapture.WriteSceneValues(app, section, "ar", "dark"))
            Assert.Equal("ar", Microsoft.VisualBasic.Interaction.GetSetting(app, section, "UiLanguage", "<none>"))
            Assert.Equal("dark", Microsoft.VisualBasic.Interaction.GetSetting(app, section, "UiTheme", "<none>"))
            Assert.Equal("1", Microsoft.VisualBasic.Interaction.GetSetting(app, section, "WelcomeDone", "<none>"))

            ShownCapture.RestoreValues(app, section, snapshot)

            Assert.Equal("ru", Microsoft.VisualBasic.Interaction.GetSetting(app, section, "UiLanguage", "<none>"))
            Assert.Equal("system", Microsoft.VisualBasic.Interaction.GetSetting(app, section, "UiTheme", "<none>"))
            Assert.Equal("<none>", Microsoft.VisualBasic.Interaction.GetSetting(app, section, "WelcomeDone", "<none>"))
            Assert.Equal("<none>", Microsoft.VisualBasic.Interaction.GetSetting(app, section, "Welcome_ManagerDone", "<none>"))
            Assert.Equal("<none>", Microsoft.VisualBasic.Interaction.GetSetting(app, section, "Is_Russian_Language", "<none>"))
        Finally
            Try
                Microsoft.VisualBasic.Interaction.DeleteSetting(app)
            Catch ex As ArgumentException
            End Try
        End Try
    End Sub

    <Fact>
    Public Sub A_snapshot_survives_the_backup_file()
        Dim folder As String = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "fms-capture-facts-" & Guid.NewGuid().ToString("N"))
        Dim file As String = System.IO.Path.Combine(folder, "backup.json")
        Try
            Dim values As New Dictionary(Of String, String) From {{"UiLanguage", "ru"}, {"UiTheme", "<absent>"}}
            ShownCapture.SaveSnapshot(file, values)

            Dim loaded As Dictionary(Of String, String) = ShownCapture.LoadSnapshot(file)

            Assert.Equal(2, loaded.Count)
            Assert.Equal("ru", loaded("UiLanguage"))
            Assert.Equal("<absent>", loaded("UiTheme"))
            Assert.Null(ShownCapture.LoadSnapshot(System.IO.Path.Combine(folder, "none.json")))
        Finally
            If System.IO.Directory.Exists(folder) Then System.IO.Directory.Delete(folder, True)
        End Try
    End Sub

    ''' <summary>Without the explicit opt-in the own-account route refuses, saves nothing and writes nothing.</summary>
    <Fact>
    Public Sub The_own_account_route_writes_nothing_without_the_opt_in()
        If ShownCapture.OwnProfileRequested() Then Return
        Const app As String = "SZA"
        Const section As String = "FastMediaSorter"
        Dim before As String = Microsoft.VisualBasic.Interaction.GetSetting(app, section, "UiLanguage", "<none>")
        Dim beforeTheme As String = Microsoft.VisualBasic.Interaction.GetSetting(app, section, "UiTheme", "<none>")
        Dim snapshot As Dictionary(Of String, String) = Nothing

        Dim refusal As String = ShownCapture.ConfigureOwnProfile("de", "dark", snapshot)

        Assert.NotNull(refusal)
        Assert.Contains(ShownCapture.OwnProfileVariable, refusal)
        Assert.Null(snapshot)
        Assert.Equal(before, Microsoft.VisualBasic.Interaction.GetSetting(app, section, "UiLanguage", "<none>"))
        Assert.Equal(beforeTheme, Microsoft.VisualBasic.Interaction.GetSetting(app, section, "UiTheme", "<none>"))
    End Sub

    <Fact>
    Public Sub The_own_account_route_refuses_an_unknown_language_or_theme_first()
        Dim snapshot As Dictionary(Of String, String) = Nothing
        Assert.Contains("UI language", ShownCapture.ConfigureOwnProfile("xx", "dark", snapshot))
        Assert.Contains("theme", ShownCapture.ConfigureOwnProfile("ru", "pink", snapshot))
        Assert.Null(snapshot)
    End Sub

    <Fact>
    Public Sub Read_exe_build_number_returns_empty_for_missing_path()
        Assert.Equal("", ShownCapture.ReadExeBuildNumber(Nothing))
        Assert.Equal("", ShownCapture.ReadExeBuildNumber(""))
        Dim missingPath As String = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "nonexistent-" & Guid.NewGuid().ToString("N") & ".exe")
        Assert.Equal("", ShownCapture.ReadExeBuildNumber(missingPath))
    End Sub

    <Fact>
    Public Sub Read_exe_build_number_reads_version_from_an_existing_assembly()
        Dim buildNumber As String = ShownCapture.ReadExeBuildNumber(GetType(ShownCapture).Assembly.Location)
        Assert.False(String.IsNullOrWhiteSpace(buildNumber))
        Assert.Contains(".", buildNumber)
    End Sub

    <Fact>
    Public Sub Editor_theme_uses_the_header_and_capture_requires_a_drawn_body()
        Const width As Integer = 16
        Const height As Integer = 40
        Const stripRows As Integer = 6 ' 15% of 40 = 6
        Dim lightChromePixels(width * height * 4 - 1) As Byte
        Dim darkChromePixels(width * height * 4 - 1) As Byte
        For y As Integer = 0 To height - 1
            Dim inStrip As Boolean = (y < stripRows)
            Dim lightLevel As Byte = If(inStrip, CByte(240), CByte(32))
            Dim darkLevel As Byte = If(inStrip, CByte(32), CByte(240))
            For x As Integer = 0 To width - 1
                Dim idx As Integer = (y * width + x) * 4
                lightChromePixels(idx) = lightLevel
                lightChromePixels(idx + 1) = lightLevel
                lightChromePixels(idx + 2) = lightLevel
                lightChromePixels(idx + 3) = 255
                darkChromePixels(idx) = darkLevel
                darkChromePixels(idx + 1) = darkLevel
                darkChromePixels(idx + 2) = darkLevel
                darkChromePixels(idx + 3) = 255
            Next
        Next
        Dim lightEditor = System.Windows.Media.Imaging.BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, Nothing, lightChromePixels, width * 4)
        Dim darkEditor = System.Windows.Media.Imaging.BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, Nothing, darkChromePixels, width * 4)
        lightEditor.Freeze()
        darkEditor.Freeze()

        Assert.Null(ShownCapture.ThemeRenderRefusal("light", ShownCapture.ThemeLuminance(lightEditor, "editor")))
        Assert.NotNull(ShownCapture.ThemeRenderRefusal("dark", ShownCapture.ThemeLuminance(lightEditor, "editor")))
        Assert.Null(ShownCapture.ThemeRenderRefusal("dark", ShownCapture.ThemeLuminance(darkEditor, "editor")))
        Assert.NotNull(ShownCapture.ThemeRenderRefusal("light", ShownCapture.ThemeLuminance(darkEditor, "editor")))
        Dim lightRefusal As String = ShownCapture.ProductRenderRefusal(lightEditor, "editor")
        Dim darkRefusal As String = ShownCapture.ProductRenderRefusal(darkEditor, "editor")
        Assert.NotNull(lightRefusal)
        Assert.Contains("software rendering", lightRefusal)
        Assert.NotNull(darkRefusal)
        Assert.Contains("software rendering", darkRefusal)

        For y As Integer = stripRows + 8 To stripRows + 15
            For x As Integer = 4 To 11
                lightChromePixels((y * width + x) * 4) = 160
            Next
        Next
        Dim editorWithImage = System.Windows.Media.Imaging.BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, Nothing, lightChromePixels, width * 4)
        editorWithImage.Freeze()
        Assert.Null(ShownCapture.ProductRenderRefusal(editorWithImage, "editor"))
    End Sub

    <Theory>
    <InlineData("settings", True)>
    <InlineData("files", True)>
    <InlineData("share-main", True)>
    <InlineData("", True)>
    <InlineData("settings", False)>
    <InlineData("files", False)>
    <InlineData("share-main", False)>
    <InlineData("", False)>
    Public Sub Blank_client_body_is_refused_for_every_window_with_software_rendering_hint(windowId As String, lightBody As Boolean)
        Dim headerLevel As Byte = If(lightBody, CByte(40), CByte(235))
        Dim bodyLevel As Byte = If(lightBody, CByte(255), CByte(32))
        Dim frame As BitmapSource = FrameWithBody(100, 100, headerLevel, bodyLevel)
        Dim refusal As String = ShownCapture.ProductRenderRefusal(frame, windowId)
        Assert.NotNull(refusal)
        Assert.Contains("blank client area", refusal)
        Assert.Contains("software rendering", refusal)
    End Sub

    <Fact>
    Public Sub Near_flat_client_body_with_window_border_is_refused()
        Const w As Integer = 100
        Const h As Integer = 100
        Const stripRows As Integer = 15
        Dim pixels(w * h * 4 - 1) As Byte
        For y As Integer = 0 To h - 1
            For x As Integer = 0 To w - 1
                Dim idx As Integer = (y * w + x) * 4
                Dim isBorder As Boolean = (y < stripRows) OrElse x = 0 OrElse x = w - 1 OrElse y = h - 1
                Dim level As Byte = If(isBorder, CByte(45), If((x + y) Mod 5 = 0, CByte(253), CByte(255)))
                pixels(idx) = level
                pixels(idx + 1) = level
                pixels(idx + 2) = level
                pixels(idx + 3) = 255
            Next
        Next
        Dim frame As BitmapSource = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, Nothing, pixels, w * 4)
        frame.Freeze()

        Dim refusal As String = ShownCapture.ProductRenderRefusal(frame, "settings")
        Assert.NotNull(refusal)
        Assert.Contains("software rendering", refusal)
    End Sub

    <Fact>
    Public Sub Solid_frame_refusal_names_software_rendering()
        Dim whiteRefusal As String = ShownCapture.ProductRenderRefusal(Solid(255), "settings")
        Dim blackRefusal As String = ShownCapture.ProductRenderRefusal(Solid(0), "settings")
        Assert.NotNull(whiteRefusal)
        Assert.Contains("software rendering", whiteRefusal)
        Assert.NotNull(blackRefusal)
        Assert.Contains("software rendering", blackRefusal)
    End Sub

    <Theory>
    <InlineData("settings")>
    <InlineData("files")>
    Public Sub Drawn_client_body_is_accepted_for_non_editor_windows(windowId As String)
        Const w As Integer = 100
        Const h As Integer = 100
        Const stripRows As Integer = 15
        Dim pixels(w * h * 4 - 1) As Byte
        For y As Integer = 0 To h - 1
            For x As Integer = 0 To w - 1
                Dim idx As Integer = (y * w + x) * 4
                Dim inHeader As Boolean = (y < stripRows)
                Dim inControl As Boolean = (y >= 24 AndAlso y <= 60 AndAlso x >= 20 AndAlso x <= 75)
                Dim b As Byte = If(inHeader, CByte(40), If(inControl, CByte(210), CByte(255)))
                Dim g As Byte = If(inHeader, CByte(40), If(inControl, CByte(120), CByte(255)))
                Dim r As Byte = If(inHeader, CByte(40), If(inControl, CByte(45), CByte(255)))
                pixels(idx) = b
                pixels(idx + 1) = g
                pixels(idx + 2) = r
                pixels(idx + 3) = 255
            Next
        Next
        Dim frame As BitmapSource = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, Nothing, pixels, w * 4)
        frame.Freeze()

        Assert.Null(ShownCapture.ProductRenderRefusal(frame, windowId))
    End Sub

    Private Shared Function FrameWithBody(w As Integer, h As Integer, headerLevel As Byte, bodyLevel As Byte) As BitmapSource
        Dim stripRows As Integer = Math.Max(1, CInt(Math.Floor(h * 0.15)))
        Dim pixels(w * h * 4 - 1) As Byte
        For y As Integer = 0 To h - 1
            Dim level As Byte = If(y < stripRows, headerLevel, bodyLevel)
            For x As Integer = 0 To w - 1
                Dim idx As Integer = (y * w + x) * 4
                pixels(idx) = level
                pixels(idx + 1) = level
                pixels(idx + 2) = level
                pixels(idx + 3) = 255
            Next
        Next
        Dim frame As BitmapSource = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, Nothing, pixels, w * 4)
        frame.Freeze()
        Return frame
    End Function

    <Theory>
    <InlineData(False)>
    <InlineData(True)>
    Public Sub Snapshot_with_viewer_chrome_overrides_restores_or_deletes_viewer_keys(compact As Boolean)
        Dim app As String = "FmsCaptureChromeFacts_" & Guid.NewGuid().ToString("N")
        Const section As String = "FastMediaSorter"
        Dim mode As ShownCapture.ViewerChromeMode =
            If(compact, ShownCapture.ViewerChromeMode.Compact, ShownCapture.ViewerChromeMode.Pinned)
        Try
            Microsoft.VisualBasic.Interaction.SaveSetting(app, section, "ChromePinned", "0")
            Microsoft.VisualBasic.Interaction.SaveSetting(app, section, "ChromeOpacityPercent", "86")
            Microsoft.VisualBasic.Interaction.SaveSetting(app, section, "TableOpened", "1")
            Microsoft.VisualBasic.Interaction.SaveSetting(app, section, "ImageFolder", "D:\OwnerPhotos")
            Microsoft.VisualBasic.Interaction.SaveSetting(app, section, "ChromeScalePercent", "121")
            Microsoft.VisualBasic.Interaction.SaveSetting(app, section, "NoRequestBeforeFileOperation", "1")
            Microsoft.VisualBasic.Interaction.SaveSetting(app, section, "FilesShowTree", "0")
            Microsoft.VisualBasic.Interaction.SaveSetting(app, section, "FileManagerShowLocalPlaces", "0")
            Dim snapshot As Dictionary(Of String, String) = ShownCapture.SnapshotValues(app, section, mode)

            Assert.Null(ShownCapture.WriteSceneValues(app, section, "ar", "dark", mode))
            Assert.Equal("1", Microsoft.VisualBasic.Interaction.GetSetting(app, section, "ChromePinned", "<none>"))
            Assert.Equal("100", Microsoft.VisualBasic.Interaction.GetSetting(app, section, "ChromeOpacityPercent", "<none>"))
            Assert.Equal("0", Microsoft.VisualBasic.Interaction.GetSetting(app, section, "TableOpened", "<none>"))
            Assert.Equal("Normal", Microsoft.VisualBasic.Interaction.GetSetting(app, section, "AppWindowState", "<none>"))
            Assert.Equal("0", Microsoft.VisualBasic.Interaction.GetSetting(app, section, "AppSuperFullScreen", "<none>"))
            Assert.Equal(If(compact, "small", "<none>"), Microsoft.VisualBasic.Interaction.GetSetting(app, section, "ChromeSize", "<none>"))
            Assert.Equal(If(compact, "75", "121"), Microsoft.VisualBasic.Interaction.GetSetting(app, section, "ChromeScalePercent", "<none>"))
            Assert.Equal(If(compact, "0", "1"), Microsoft.VisualBasic.Interaction.GetSetting(app, section, "NoRequestBeforeFileOperation", "<none>"))
            Assert.Equal(If(compact, "1", "0"), Microsoft.VisualBasic.Interaction.GetSetting(app, section, "FilesShowTree", "<none>"))
            Assert.Equal(If(compact, "1", "0"), Microsoft.VisualBasic.Interaction.GetSetting(app, section, "FileManagerShowLocalPlaces", "<none>"))

            ShownCapture.RestoreValues(app, section, snapshot)

            Assert.Equal("0", Microsoft.VisualBasic.Interaction.GetSetting(app, section, "ChromePinned", "<none>"))
            Assert.Equal("86", Microsoft.VisualBasic.Interaction.GetSetting(app, section, "ChromeOpacityPercent", "<none>"))
            Assert.Equal("1", Microsoft.VisualBasic.Interaction.GetSetting(app, section, "TableOpened", "<none>"))
            Assert.Equal("D:\OwnerPhotos", Microsoft.VisualBasic.Interaction.GetSetting(app, section, "ImageFolder", "<none>"))
            Assert.Equal("<none>", Microsoft.VisualBasic.Interaction.GetSetting(app, section, "AppWindowState", "<none>"))
            Assert.Equal("<none>", Microsoft.VisualBasic.Interaction.GetSetting(app, section, "AppSuperFullScreen", "<none>"))
            Assert.Equal("<none>", Microsoft.VisualBasic.Interaction.GetSetting(app, section, "ChromeSize", "<none>"))
            Assert.Equal("121", Microsoft.VisualBasic.Interaction.GetSetting(app, section, "ChromeScalePercent", "<none>"))
            Assert.Equal("1", Microsoft.VisualBasic.Interaction.GetSetting(app, section, "NoRequestBeforeFileOperation", "<none>"))
            Assert.Equal("0", Microsoft.VisualBasic.Interaction.GetSetting(app, section, "FilesShowTree", "<none>"))
            Assert.Equal("0", Microsoft.VisualBasic.Interaction.GetSetting(app, section, "FileManagerShowLocalPlaces", "<none>"))
        Finally
            Try
                Microsoft.VisualBasic.Interaction.DeleteSetting(app)
            Catch ex As ArgumentException
            End Try
        End Try
    End Sub

    <Fact>
    Public Sub Snapshot_with_manager_context_reset_restores_or_deletes_manager_context_and_bounds_keys()
        Dim app As String = "FmsCaptureManagerFacts_" & Guid.NewGuid().ToString("N")
        Const section As String = "FastMediaSorter"
        Try
            Microsoft.VisualBasic.Interaction.SaveSetting(app, section, "Share_ManagerSettingsContext", "{""LastPageId"":""live""}")
            Microsoft.VisualBasic.Interaction.SaveSetting(app, section, "Share_Window", "10,20,800,600,0,normal")
            Dim snapshot As Dictionary(Of String, String) = ShownCapture.SnapshotValues(app, section, resetManagerContext:=True)

            Assert.Null(ShownCapture.WriteSceneValues(app, section, "en", "light", resetManagerContext:=True))
            Assert.Contains("""Pages"":{}", Microsoft.VisualBasic.Interaction.GetSetting(app, section, "Share_ManagerSettingsContext", "<none>"))
            Assert.Contains("""Pages"":{}", Microsoft.VisualBasic.Interaction.GetSetting(app, section, "Share_ExchangeSettingsContext", "<none>"))

            Microsoft.VisualBasic.Interaction.SaveSetting(app, section, "Share_Window", "99,99,900,700,0,normal")
            Microsoft.VisualBasic.Interaction.SaveSetting(app, section, "Share_ExchangeSettingsBounds", "[1,2,3,4]")
            ShownCapture.RestoreValues(app, section, snapshot)

            Assert.Equal("{""LastPageId"":""live""}", Microsoft.VisualBasic.Interaction.GetSetting(app, section, "Share_ManagerSettingsContext", "<none>"))
            Assert.Equal("10,20,800,600,0,normal", Microsoft.VisualBasic.Interaction.GetSetting(app, section, "Share_Window", "<none>"))
            Assert.Equal("<none>", Microsoft.VisualBasic.Interaction.GetSetting(app, section, "Share_ExchangeSettingsContext", "<none>"))
            Assert.Equal("<none>", Microsoft.VisualBasic.Interaction.GetSetting(app, section, "Share_ExchangeSettingsBounds", "<none>"))
            Assert.Equal("<none>", Microsoft.VisualBasic.Interaction.GetSetting(app, section, "Share_ScheduledSettingsContext", "<none>"))
            Assert.Equal("<none>", Microsoft.VisualBasic.Interaction.GetSetting(app, section, "Share_ScheduledJournalBounds", "<none>"))
        Finally
            Try
                Microsoft.VisualBasic.Interaction.DeleteSetting(app)
            Catch ex As ArgumentException
            End Try
        End Try
    End Sub

    <Fact>
    Public Sub Ensure_sample_image_writes_two_deterministic_png_files()
        Dim folder As String = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "fms-capture-sample-facts-" & Guid.NewGuid().ToString("N"))
        Try
            Dim primary As String = ShownCapture.EnsureSampleImage(folder)
            Dim secondary As String = System.IO.Path.Combine(folder, "sample-2.png")
            Assert.True(System.IO.File.Exists(primary))
            Assert.True(System.IO.File.Exists(secondary))
            Assert.True(New System.IO.FileInfo(primary).Length > 100)
            Assert.True(New System.IO.FileInfo(secondary).Length > 100)
        Finally
            If System.IO.Directory.Exists(folder) Then System.IO.Directory.Delete(folder, True)
        End Try
    End Sub

    <Fact>
    Public Sub Ensure_sample_jpeg_writes_a_deterministic_jpg_file()
        Dim folder As String = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "fms-capture-sample-jpeg-facts-" & Guid.NewGuid().ToString("N"))
        Try
            Dim primary As String = ShownCapture.EnsureSampleJpeg(folder)
            Assert.True(System.IO.File.Exists(primary))
            Assert.EndsWith(".jpg", primary, StringComparison.OrdinalIgnoreCase)
            Assert.True(New System.IO.FileInfo(primary).Length > 100)
        Finally
            If System.IO.Directory.Exists(folder) Then System.IO.Directory.Delete(folder, True)
        End Try
    End Sub

    <Fact>
    Public Sub Find_unknown_entries_reports_missing_page_or_dialog_beside_valid_ones()
        Dim req As New CaptureRequest With {
            .Window = "share-main",
            .Pages = {"overview", "missing-page", "all"},
            .Dialogs = {"about", "missing-dlg"}
        }
        Dim resolved As New List(Of Tuple(Of Boolean, String, String)) From {
            Tuple.Create(False, "overview", "manager"),
            Tuple.Create(True, "about", "manager")
        }

        Dim unknown As List(Of String) = ReviewCapture.FindUnknownEntries(req, resolved)

        Assert.Equal(New String() {"page 'missing-page'", "dialog 'missing-dlg'"}, unknown.ToArray())
    End Sub

    <Fact>
    Public Sub Find_unknown_entries_returns_empty_when_all_ids_resolve()
        Dim req As New CaptureRequest With {
            .Window = "settings",
            .Pages = {"general"},
            .Dialogs = {"about"}
        }
        Dim resolved As New List(Of Tuple(Of Boolean, String, String)) From {
            Tuple.Create(False, "general", "viewer"),
            Tuple.Create(True, "about", "viewer")
        }

        Assert.Empty(ReviewCapture.FindUnknownEntries(req, resolved))
    End Sub

    <Fact>
    Public Sub Find_unknown_entries_distinguishes_page_and_dialog_kinds_and_dedupes()
        Dim req As New CaptureRequest With {
            .Window = "ask",
            .Pages = {"about", "about"},
            .Dialogs = {"general"}
        }
        Dim resolved As New List(Of Tuple(Of Boolean, String, String)) From {
            Tuple.Create(True, "about", "viewer"),
            Tuple.Create(False, "general", "viewer")
        }

        Dim unknown As List(Of String) = ReviewCapture.FindUnknownEntries(req, resolved)

        Assert.Equal(New String() {"page 'about'", "dialog 'general'"}, unknown.ToArray())
    End Sub

    Private Shared Function Solid(level As Byte) As BitmapSource
        Const side As Integer = 16
        Dim pixels(side * side * 4 - 1) As Byte
        For i As Integer = 0 To pixels.Length - 1 Step 4
            pixels(i) = level
            pixels(i + 1) = level
            pixels(i + 2) = level
            pixels(i + 3) = 255
        Next
        Dim picture As BitmapSource = BitmapSource.Create(side, side, 96, 96, PixelFormats.Bgra32, Nothing, pixels, side * 4)
        picture.Freeze()
        Return picture
    End Function

End Class
