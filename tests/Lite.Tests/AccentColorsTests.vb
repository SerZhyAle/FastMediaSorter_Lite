#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Drawing
Imports Xunit

''' <summary>Ticket 124 UX-215 (Q124-4): one accent source for the chrome and the dark palette - read from Windows, with
''' the colour each consumer used before as its fallback.</summary>
Public Class AccentColorsTests

    Private Shared Function Abgr(value As UInteger) As Integer
        Return BitConverter.ToInt32(BitConverter.GetBytes(value), 0)
    End Function

    ''' <summary>Windows 11's default blue is stored as 0xFFD77800 (alpha, blue, green, red).</summary>
    <Fact>
    Public Sub The_stored_value_is_read_as_alpha_blue_green_red()
        Dim accent As Color? = AccentColors.FromDwmAccent(Abgr(&HFFD77800UI))
        Assert.True(accent.HasValue)
        Assert.Equal(Color.FromArgb(255, 0, 120, 215), accent.Value)
    End Sub

    <Fact>
    Public Sub A_missing_value_is_nothing_and_the_fallback_wins()
        Assert.False(AccentColors.FromDwmAccent(Nothing).HasValue)
        Assert.Equal(Color.Firebrick, AccentColors.Resolve(Nothing, Color.Firebrick))
    End Sub

    <Fact>
    Public Sub A_stored_value_wins_over_the_fallback_and_is_opaque()
        Dim accent As Color = AccentColors.Resolve(Abgr(&H00403020UI), Color.Firebrick)
        Assert.Equal(255, accent.A)
        Assert.Equal(Color.FromArgb(255, &H20, &H30, &H40), accent)
    End Sub

    ''' <summary>The dark palette writes white on the accent: a user accent too light for that is darkened until it
    ''' reads, and one that already reads is left alone.</summary>
    <Theory>
    <InlineData(255, 235, 59)>
    <InlineData(255, 255, 0)>
    <InlineData(200, 200, 200)>
    <InlineData(0, 103, 192)>
    <InlineData(30, 30, 30)>
    Public Sub White_ink_always_reads_on_the_darkened_accent(r As Integer, g As Integer, b As Integer)
        Dim accent As Color = AccentColors.Darkened(Color.FromArgb(r, g, b))
        Assert.True(ChromeTheme.ContrastRatio(Color.White, accent) >= 4.5, accent.ToString())
    End Sub

    <Fact>
    Public Sub An_accent_that_already_reads_is_not_changed()
        Dim blue As Color = Color.FromArgb(0, 103, 192)
        Assert.Equal(blue, AccentColors.Darkened(blue))
    End Sub

    ''' <summary>Whatever this machine's accent is, the two consumers resolve it through one source and the dark
    ''' palette's ink still reads on it.</summary>
    <Fact>
    Public Sub The_dark_palette_accent_keeps_its_ink_readable_on_this_machine()
        Dim p As ThemePalette = ThemePalette.Dark
        Assert.True(ChromeTheme.ContrastRatio(p.AccentInk, p.Accent) >= 4.5)
    End Sub

    <Fact>
    Public Sub The_chrome_accent_is_the_systems_accent_not_a_second_blue()
        Dim theme As ChromeTheme = ChromeTheme.FromScheme(Color.Black, Color.White, highContrast:=False)
        Dim expected As Color = Color.FromArgb(255, AccentColors.ForChrome(SystemColors.Highlight))
        Assert.Equal(expected, theme.Accent)
    End Sub

    <Theory>
    <InlineData(19, 54, 98)>
    <InlineData(0, 0, 0)>
    <InlineData(0, 103, 192)>
    <InlineData(255, 255, 0)>
    <InlineData(255, 255, 255)>
    Public Sub For_line_holds_three_to_one_on_dark_and_light_surfaces(r As Integer, g As Integer, b As Integer)
        Dim accent As Color = Color.FromArgb(r, g, b)
        Dim darkSurfaces As Color() = {
            Color.FromArgb(32, 32, 32),
            Color.FromArgb(43, 43, 43),
            Color.FromArgb(55, 55, 55)
        }
        Dim darkRing As Color = AccentColors.ForLine(accent, darkSurfaces)
        For Each surface As Color In darkSurfaces
            Assert.True(AccentColors.Contrast(darkRing, surface) >= 3.0R, $"dark {accent} -> {darkRing} on {surface}")
        Next

        Dim lightSurfaces As Color() = {
            Color.FromArgb(240, 240, 240),
            Color.FromArgb(255, 255, 255)
        }
        Dim lightRing As Color = AccentColors.ForLine(accent, lightSurfaces)
        For Each surface As Color In lightSurfaces
            Assert.True(AccentColors.Contrast(lightRing, surface) >= 3.0R, $"light {accent} -> {lightRing} on {surface}")
        Next
    End Sub

    <Fact>
    Public Sub For_line_leaves_an_accent_that_already_reads_unchanged()
        Dim bright As Color = Color.FromArgb(120, 190, 255)
        Dim surface As Color = Color.FromArgb(32, 32, 32)
        Assert.Equal(bright, AccentColors.ForLine(bright, surface))
    End Sub

    <Fact>
    Public Sub Dark_palette_accent_ring_holds_three_to_one_while_accent_ink_keeps_four_point_five()
        Dim p As ThemePalette = ThemePalette.Dark
        For Each surface As Color In {p.SurfaceWindow, p.SurfaceRaised, p.ControlFace}
            Assert.True(AccentColors.Contrast(p.AccentRing, surface) >= 3.0R, $"AccentRing on {surface}")
        Next
        Assert.True(AccentColors.Contrast(p.AccentInk, p.Accent) >= 4.5R)
    End Sub

    <Fact>
    Public Sub Chrome_focus_ring_reads_on_panel_and_hover_surfaces()
        Dim theme As ChromeTheme = ChromeTheme.FromScheme(Color.FromArgb(32, 32, 32), Color.FromArgb(240, 240, 240), highContrast:=False)
        Assert.True(ChromeTheme.ContrastRatio(theme.FocusRing, theme.PanelFill) >= 3.0R)
        Assert.True(ChromeTheme.ContrastRatio(theme.FocusRing, theme.ItemHover) >= 3.0R)
    End Sub

End Class
#End If
