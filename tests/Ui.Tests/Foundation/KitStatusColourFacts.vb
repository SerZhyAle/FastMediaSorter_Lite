Option Strict On

Imports System.Windows.Media
Imports Sza.UiKit.Host
Imports Xunit

''' <summary>The APP-STYLE 0.13 status-colour gates of FMSWIN-0628: contrast arithmetic over the built
''' palettes in the light, dark and contrast themes, and the high-contrast resolution of the state roles
''' through the pure KitPalette.HighContrastBase helper the host bridge applies.</summary>
<Trait("Kind", "UiKit")>
Public NotInheritable Class KitStatusColourFacts

    ''' <summary>The surfaces a status ink can be drawn on - the family KitPalette measures its ink
    ''' roles against (rows, notes, captions and every status fill the kit draws).</summary>
    Private Shared ReadOnly TextSurfaceRoles As String() = {
        "SurfaceWindow",
        "SurfaceRaised",
        "SurfaceSunken",
        "Control",
        "Band",
        "RowAlternate",
        "InfoTint",
        "SuccessTint",
        "WarningTint",
        "DangerTint",
        "LockTint",
        "StatusUnknownFill"
    }

    Private Shared ReadOnly StatusInkRoles As String() = {
        "SuccessInk",
        "InfoInk",
        "WarningInk",
        "DangerInk",
        "StatusInk"
    }

    ''' <summary>The status fills of APP-STYLE 0.13: the tints the state strip, the notices and the
    ''' draft bar draw text on, plus the unknown fill.</summary>
    Private Shared ReadOnly StatusFillRoles As String() = {
        "InfoTint",
        "SuccessTint",
        "WarningTint",
        "DangerTint",
        "StatusUnknownFill"
    }

    ''' <summary>The neutral surfaces a tone glyph can be drawn on - the family KitPalette measures the
    ''' warning glyph tone against (FMSWIN-0634): the plain, alternate, hovered and band rows of the lists
    ''' and the status band of the window. The selected row's fill is not part of the family.</summary>
    Private Shared ReadOnly GlyphSurfaceRoles As String() = {
        "SurfaceWindow",
        "SurfaceRaised",
        "SurfaceSunken",
        "Control",
        "ControlHover",
        "Band",
        "RowAlternate"
    }

    ''' <summary>A contrast-theme base table the way the host bridge carries it: the surfaces flatten to
    ''' the system window colour, the text roles are the system window-text colour, and the four state
    ''' roles still hold the product literals of the light table (ThemePalette keeps them under high
    ''' contrast) - HighContrastBase replaces them at the bridge.</summary>
    Private Shared Function ContrastBaseColors(window As Color, windowText As Color) As Dictionary(Of String, Color)
        Return New Dictionary(Of String, Color)(StringComparer.Ordinal) From {
            {"SurfaceWindow", window},
            {"SurfaceRaised", window},
            {"SurfaceSunken", window},
            {"SurfaceSelected", window},
            {"Control", window},
            {"ControlHover", window},
            {"ControlPressed", window},
            {"Border", windowText},
            {"TextPrimary", windowText},
            {"TextMuted", windowText},
            {"TextDisabled", windowText},
            {"Accent", windowText},
            {"AccentInk", window},
            {"Link", windowText},
            {"Info", Color.FromRgb(&H0, &H66, &HCC)},
            {"Success", Color.FromRgb(&H22, &H8B, &H22)},
            {"Warning", Color.FromRgb(&HEF, &H6C, &H0)},
            {"Danger", Color.FromRgb(&HB2, &H22, &H22)}
        }
    End Function

    ''' <summary>The system table shapes of the Windows contrast themes: black/white (HC #1 and HC Black),
    ''' white/black (HC White) and black/yellow (HC #2).</summary>
    Private Shared ReadOnly ContrastShapes As Tuple(Of Color, Color, String)() = {
        Tuple.Create(Color.FromRgb(&H0, &H0, &H0), Color.FromRgb(&HFF, &HFF, &HFF), "black/white"),
        Tuple.Create(Color.FromRgb(&HFF, &HFF, &HFF), Color.FromRgb(&H0, &H0, &H0), "white/black"),
        Tuple.Create(Color.FromRgb(&H0, &H0, &H0), Color.FromRgb(&HFF, &HFF, &H0), "black/yellow")
    }

    Private Shared Function BuiltPalettes() As List(Of Tuple(Of String, KitPalette))
        Dim palettes As New List(Of Tuple(Of String, KitPalette))
        palettes.Add(Tuple.Create("dark", New KitPalette(True, False, HostTypeFacts.DarkBaseColors())))
        palettes.Add(Tuple.Create("light", New KitPalette(False, False, HostTypeFacts.LightBaseColors())))
        For Each shape As Tuple(Of Color, Color, String) In ContrastShapes
            Dim bridgeBase = KitPalette.HighContrastBase(ContrastBaseColors(shape.Item1, shape.Item2))
            palettes.Add(Tuple.Create("contrast " & shape.Item3, New KitPalette(False, True, bridgeBase)))
        Next
        Return palettes
    End Function

    <Fact>
    Public Sub Every_status_ink_reads_4_5_to_1_on_every_text_surface()
        For Each entry As Tuple(Of String, KitPalette) In BuiltPalettes()
            For Each inkRole As String In StatusInkRoles
                For Each surfaceRole As String In TextSurfaceRoles
                    Dim ratio As Double = KitPalette.Contrast(entry.Item2.ColorOf(inkRole), entry.Item2.ColorOf(surfaceRole))
                    Assert.True(ratio >= 4.5, $"{entry.Item1}: {inkRole} on {surfaceRole} reads {ratio:0.00}:1")
                Next
            Next
        Next
    End Sub

    <Fact>
    Public Sub Status_ink_reads_4_5_to_1_on_every_status_fill()
        For Each entry As Tuple(Of String, KitPalette) In BuiltPalettes()
            For Each fillRole As String In StatusFillRoles
                Dim ratio As Double = KitPalette.Contrast(entry.Item2.ColorOf("StatusInk"), entry.Item2.ColorOf(fillRole))
                Assert.True(ratio >= 4.5, $"{entry.Item1}: StatusInk on {fillRole} reads {ratio:0.00}:1")
            Next
        Next
    End Sub

    <Fact>
    Public Sub HighContrastBase_hands_the_system_window_text_to_the_state_roles()
        Dim baseTable = HostTypeFacts.LightBaseColors()
        Dim productDanger As Color = baseTable("Danger")
        Dim adjusted = KitPalette.HighContrastBase(baseTable)

        For Each stateRole As String In {"Success", "Info", "Warning", "Danger"}
            Assert.Equal(baseTable("TextPrimary"), adjusted(stateRole))
        Next

        ' A pure helper: the input table keeps its literals and every other role passes through unchanged.
        Assert.Equal(productDanger, baseTable("Danger"))
        Assert.Equal(baseTable.Count, adjusted.Count)
        For Each pair As KeyValuePair(Of String, Color) In baseTable
            If Array.IndexOf({"Success", "Info", "Warning", "Danger"}, pair.Key) < 0 Then
                Assert.Equal(pair.Value, adjusted(pair.Key))
            End If
        Next

        Dim missing = HostTypeFacts.LightBaseColors()
        missing.Remove("TextPrimary")
        Assert.Throws(Of ArgumentException)(Function() KitPalette.HighContrastBase(missing))
        Assert.Throws(Of ArgumentNullException)(Function() KitPalette.HighContrastBase(Nothing))
    End Sub

    <Fact>
    Public Sub Contrast_themes_resolve_the_status_roles_from_system_colours_only()
        Dim lightTable = HostTypeFacts.LightBaseColors()
        For Each shape As Tuple(Of Color, Color, String) In ContrastShapes
            Dim pal As New KitPalette(False, True, KitPalette.HighContrastBase(ContrastBaseColors(shape.Item1, shape.Item2)))
            Assert.True(pal.IsHighContrast)

            For Each stateRole As String In {"Success", "Info", "Warning", "Danger"}
                Assert.Equal(shape.Item2, pal.ColorOf(stateRole))
            Next
            For Each inkRole As String In StatusInkRoles
                Assert.Equal(shape.Item2, pal.ColorOf(inkRole))
            Next
            Assert.Equal(shape.Item1, pal.ColorOf("StatusUnknownFill"))

            ' No product status literal reaches a contrast theme (FMSWIN-0628 finding F4).
            Assert.NotEqual(lightTable("Danger"), pal.ColorOf("Danger"))
            Assert.NotEqual(lightTable("Warning"), pal.ColorOf("Warning"))
        Next
    End Sub

    <Fact>
    Public Sub Light_warning_keeps_the_pinned_day_tone_and_gains_a_readable_ink()
        Dim pal As New KitPalette(False, False, HostTypeFacts.LightBaseColors())

        ' ICON-RENDER 0.14 section 10 D pins the day tone of state.warning: the base role is the
        ' mark and fill tone everywhere (FMSWIN-0628 assumed decision 2 - no second warning value).
        Assert.Equal(Color.FromRgb(&HEF, &H6C, &H0), pal.ColorOf("Warning"))

        ' The pinned tone does not read as text on its own tint (about 2.3:1 at these values),
        ' so the text ink is the interpolated role and never the base tone.
        Assert.True(KitPalette.Contrast(pal.ColorOf("Warning"), pal.ColorOf("WarningTint")) < 4.5)
        Assert.True(pal.ColorOf("WarningInk") <> pal.ColorOf("Warning"))
    End Sub

    ''' <summary>FMSWIN-0634: the warning glyph tone holds the ICON-RENDER rule 3 glyph floor of 3:1 on
    ''' every glyph surface of every built palette shape.</summary>
    <Fact>
    Public Sub Warning_glyph_reads_3_to_1_on_every_glyph_surface()
        For Each entry As Tuple(Of String, KitPalette) In BuiltPalettes()
            For Each surfaceRole As String In GlyphSurfaceRoles
                Dim ratio As Double = KitPalette.Contrast(entry.Item2.ColorOf("WarningGlyph"), entry.Item2.ColorOf(surfaceRole))
                Assert.True(ratio >= 3.0, $"{entry.Item1}: WarningGlyph on {surfaceRole} reads {ratio:0.00}:1")
            Next
        Next
    End Sub

    ''' <summary>FMSWIN-0634: only the warning tone needs the glyph role - the base success, info and
    ''' danger tones hold the 3:1 glyph floor on the same family, in every non-contrast palette shape.</summary>
    <Fact>
    Public Sub The_other_tones_hold_the_glyph_floor_on_their_base_roles()
        For Each entry As Tuple(Of String, KitPalette) In BuiltPalettes()
            If entry.Item2.IsHighContrast Then Continue For
            For Each toneRole As String In {"Success", "Info", "Danger"}
                For Each surfaceRole As String In GlyphSurfaceRoles
                    Dim ratio As Double = KitPalette.Contrast(entry.Item2.ColorOf(toneRole), entry.Item2.ColorOf(surfaceRole))
                    Assert.True(ratio >= 3.0, $"{entry.Item1}: {toneRole} on {surfaceRole} reads {ratio:0.00}:1")
                Next
            Next
        Next
    End Sub

    ''' <summary>FMSWIN-0634: the light glyph tone is the hue-kept interpolation of the pinned day tone
    ''' (EF6C00 fails the family, darkest surface first), and the dark theme keeps the base tone - the
    ''' recipe returns the tone where it already holds the floor.</summary>
    <Fact>
    Public Sub Warning_glyph_interpolates_only_where_the_pinned_tone_fails()
        Dim light As New KitPalette(False, False, HostTypeFacts.LightBaseColors())
        Assert.True(light.ColorOf("WarningGlyph") <> light.ColorOf("Warning"))

        Dim dark As New KitPalette(True, False, HostTypeFacts.DarkBaseColors())
        Assert.Equal(dark.ColorOf("Warning"), dark.ColorOf("WarningGlyph"))
    End Sub

    ''' <summary>FMSWIN-0634: a contrast theme resolves the warning glyph from system colours only, like
    ''' every status role.</summary>
    <Fact>
    Public Sub Contrast_themes_resolve_the_warning_glyph_from_system_colours()
        Dim lightTable = HostTypeFacts.LightBaseColors()
        For Each shape As Tuple(Of Color, Color, String) In ContrastShapes
            Dim pal As New KitPalette(False, True, KitPalette.HighContrastBase(ContrastBaseColors(shape.Item1, shape.Item2)))
            Assert.Equal(shape.Item2, pal.ColorOf("WarningGlyph"))
            Assert.NotEqual(lightTable("Warning"), pal.ColorOf("WarningGlyph"))
        Next
    End Sub

    ''' <summary>FMSWIN-1166: a disabled frame is the disabled-text colour in a contrast theme and keeps the
    ''' ordinary frame tones outside one.</summary>
    <Fact>
    Public Sub Disabled_frames_are_grey_text_only_in_contrast_themes()
        For Each shape As Tuple(Of Color, Color, String) In ContrastShapes
            Dim pal As New KitPalette(False, True, KitPalette.HighContrastBase(ContrastBaseColors(shape.Item1, shape.Item2)))
            Assert.Equal(pal.ColorOf("TextDisabled"), pal.ColorOf("DisabledFrame"))
            Assert.Equal(pal.ColorOf("TextDisabled"), pal.ColorOf("DisabledHairline"))
        Next

        For Each pal As KitPalette In {New KitPalette(False, False, HostTypeFacts.LightBaseColors()),
                                       New KitPalette(True, False, HostTypeFacts.DarkBaseColors())}
            Assert.Equal(pal.ColorOf("BorderDim"), pal.ColorOf("DisabledFrame"))
            Assert.Equal(pal.ColorOf("Hairline"), pal.ColorOf("DisabledHairline"))
        Next
    End Sub

End Class
