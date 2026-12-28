#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Windows.Forms
Imports Xunit

''' <summary>
''' Unified WinForms chrome and overlay tooltip tests (FMSWIN-0533, STYLE_FINAL 8.13, UI-33):
''' metrics, theme roles (dark, light, high contrast), RTL flags, bounded wrapping measurement,
''' painted surface/border pixels, and call-site seam checks.
''' </summary>
Public Class ChromeToolTipTests

    <Fact>
    Public Sub Tooltip_metrics_match_design_system()
        Assert.Equal(480, ChromeMetrics.TooltipWidth)
        Assert.Equal(6, ChromeMetrics.TooltipPaddingX)
        Assert.Equal(2, ChromeMetrics.TooltipPaddingY)
        Assert.Equal(1, ChromeMetrics.TooltipBorderWidth)
    End Sub

    <Fact>
    Public Sub ColorsFor_uses_palette_raised_surface_border_and_primary_ink()
        For Each palette As ThemePalette In {ThemePalette.Dark, ThemePalette.Light}
            Dim colors As ChromeToolTipColors = ChromeToolTip.ColorsFor(palette, highContrast:=False)
            Assert.Equal(palette.SurfaceRaised, colors.Surface)
            Assert.Equal(palette.Border, colors.Border)
            Assert.Equal(palette.TextPrimary, colors.Ink)
            Assert.True(ChromeTheme.ContrastRatio(colors.Ink, colors.Surface) >= 4.5R)
        Next

        Dim hc As ChromeToolTipColors = ChromeToolTip.ColorsFor(ThemePalette.Dark, highContrast:=True)
        Assert.Equal(SystemColors.Window, hc.Surface)
        Assert.Equal(SystemColors.WindowText, hc.Border)
        Assert.Equal(SystemColors.WindowText, hc.Ink)
    End Sub

    <Fact>
    Public Sub ResolvePalette_prefers_host_provider_and_falls_back_to_panel_tone()
        Dim previous As Func(Of ThemePalette) = ChromeToolTip.PaletteProvider
        Try
            ChromeToolTip.PaletteProvider = Nothing
            Dim darkTheme As ChromeTheme = ChromeTheme.FromScheme(Color.Black, Color.White, False)
            Dim lightTheme As ChromeTheme = ChromeTheme.FromScheme(Color.White, Color.Black, False)
            Assert.Same(ThemePalette.Dark, ChromeToolTip.ResolvePalette(darkTheme))
            Assert.Same(ThemePalette.Light, ChromeToolTip.ResolvePalette(lightTheme))

            ChromeToolTip.PaletteProvider = Function() ThemePalette.Light
            Assert.Same(ThemePalette.Light, ChromeToolTip.ResolvePalette(darkTheme))
        Finally
            ChromeToolTip.PaletteProvider = previous
        End Try
    End Sub

    <Fact>
    Public Sub TextFlags_enable_word_break_no_prefix_and_rtl_alignment()
        Dim ltr As TextFormatFlags = ChromeToolTip.TextFlags(False)
        Assert.True((ltr And TextFormatFlags.WordBreak) = TextFormatFlags.WordBreak)
        Assert.True((ltr And TextFormatFlags.NoPrefix) = TextFormatFlags.NoPrefix)
        Assert.True((ltr And TextFormatFlags.TextBoxControl) = TextFormatFlags.TextBoxControl)
        Assert.False((ltr And TextFormatFlags.RightToLeft) = TextFormatFlags.RightToLeft)

        Dim rtl As TextFormatFlags = ChromeToolTip.TextFlags(True)
        Assert.True((rtl And TextFormatFlags.RightToLeft) = TextFormatFlags.RightToLeft)
        Assert.True((rtl And TextFormatFlags.Right) = TextFormatFlags.Right)
    End Sub

    <Fact>
    Public Sub MeasureBounds_caps_width_at_scaled_480_and_wraps_long_text()
        Using font As New Font("Segoe UI", 12.0F, FontStyle.Regular, GraphicsUnit.Pixel)
            Dim shortSize As Size = ChromeToolTip.MeasureBounds("Open", font, 1.0F, False)
            Dim longText As String = String.Join(" ", Enumerable.Repeat("FastMediaSorterTooltipSegment", 16))
            Dim longSize As Size = ChromeToolTip.MeasureBounds(longText, font, 1.0F, False)

            Assert.True(shortSize.Width > 0 AndAlso shortSize.Height > 0)
            Assert.True(shortSize.Width <= 480)
            Assert.True(longSize.Width <= 480)
            Assert.True(longSize.Height > shortSize.Height)

            Dim scaledMax As Integer = UiScale.Px(ChromeMetrics.TooltipWidth, 1.5F)
            Dim scaledLong As Size = ChromeToolTip.MeasureBounds(longText, font, 1.5F, False)
            Assert.True(scaledLong.Width <= scaledMax)

            Dim area As Rectangle = ChromeToolTip.TextArea(New Rectangle(0, 0, 200, 40), 1.0F)
            Assert.Equal(New Rectangle(7, 3, 186, 34), area)
        End Using
    End Sub

    <Fact>
    Public Sub Paint_draws_raised_surface_and_border_frame()
        Dim colors As ChromeToolTipColors = ChromeToolTip.ColorsFor(ThemePalette.Dark, highContrast:=False)
        Using bmp As New Bitmap(120, 32)
            Using g As Graphics = Graphics.FromImage(bmp)
                Using font As New Font("Segoe UI", 12.0F, FontStyle.Regular, GraphicsUnit.Pixel)
                    ChromeToolTip.Paint(g, New Rectangle(0, 0, 120, 32), "Tip", font, 1.0F, False, colors)
                End Using
            End Using
            Assert.Equal(colors.Border.ToArgb(), bmp.GetPixel(0, 0).ToArgb())
            Assert.Equal(colors.Border.ToArgb(), bmp.GetPixel(119, 31).ToArgb())
            Assert.Equal(colors.Surface.ToArgb(), bmp.GetPixel(118, 30).ToArgb())
        End Using
    End Sub

    <Fact>
    Public Sub Mainline_chrome_pathbox_overlay_and_lifecycle_attach_ChromeToolTip()
        Dim root As New DirectoryInfo(AppContext.BaseDirectory)
        While root IsNot Nothing AndAlso Not File.Exists(Path.Combine(root.FullName, "src", "Main_Form.vb"))
            root = root.Parent
        End While
        Assert.NotNull(root)

        Dim surface As String = File.ReadAllText(Path.Combine(root.FullName, "src", "Chrome", "ChromeSurface.vb"))
        Assert.Contains("ChromeToolTip.Attach(toolTip,", surface)
        Assert.DoesNotContain("args.Graphics.Clear(chromeTheme.PanelFill)", surface)

        Dim pathBox As String = File.ReadAllText(Path.Combine(root.FullName, "src", "Chrome", "ChromePathBox.vb"))
        Assert.Contains("ChromeToolTip.Attach(tooltip,", pathBox)

        Dim chrome As String = File.ReadAllText(Path.Combine(root.FullName, "src", "Main_Form.Chrome.vb"))
        Assert.Contains("ChromeToolTip.PaletteProvider = Function() ThemeService.Palette", chrome)

        Dim overlay As String = File.ReadAllText(Path.Combine(root.FullName, "src", "Main_Form.RecipientsOverlay.vb"))
        Assert.Contains("ChromeToolTip.Attach(recipients_ToolTip,", overlay)

        Dim lifecycle As String = File.ReadAllText(Path.Combine(root.FullName, "src", "Main_Form.Lifecycle.vb"))
        Assert.Contains("ChromeToolTip.Attach(toolTip,", lifecycle)
    End Sub

    <Fact>
    Public Sub ShouldSuppressPopup_blocks_non_menu_tooltips_while_menu_is_open()
        Assert.False(ChromeToolTip.ShouldSuppressPopup(menuVisible:=False, associatedInMenu:=False))
        Assert.False(ChromeToolTip.ShouldSuppressPopup(menuVisible:=False, associatedInMenu:=True))
        Assert.True(ChromeToolTip.ShouldSuppressPopup(menuVisible:=True, associatedInMenu:=False))
        Assert.False(ChromeToolTip.ShouldSuppressPopup(menuVisible:=True, associatedInMenu:=True))
    End Sub

    <Fact>
    Public Sub ChromeMenu_and_pathbox_dismiss_active_tooltips_when_opening_menus()
        Dim root As New DirectoryInfo(AppContext.BaseDirectory)
        While root IsNot Nothing AndAlso Not File.Exists(Path.Combine(root.FullName, "src", "Main_Form.vb"))
            root = root.Parent
        End While
        Assert.NotNull(root)

        Dim menu As String = File.ReadAllText(Path.Combine(root.FullName, "src", "Chrome", "ChromeMenu.vb"))
        Assert.Contains("ChromeToolTip.DismissAll()", menu)

        Dim tip As String = File.ReadAllText(Path.Combine(root.FullName, "src", "Chrome", "ChromeToolTip.vb"))
        Assert.Contains("ShouldSuppressPopup(ChromeMenu.PopupVisible, IsInsideChromeMenu(control))", tip)
        Assert.Contains("Public Shared Sub DismissAll()", tip)

        Dim pathBox As String = File.ReadAllText(Path.Combine(root.FullName, "src", "Chrome", "ChromePathBox.vb"))
        Assert.Contains("Public Sub HideTooltip()", pathBox)
        Assert.Contains("HideTooltip()", pathBox)
    End Sub

End Class
#End If
