Option Strict On

Imports System.Windows.Media
Imports Sza.UiKit.Host
Imports Xunit

''' <summary>The FMSWIN-0643 selection-surface gates: on a selected kit row the tone glyph follows the
''' row's own ink (the keyed Kit.ToneGlyph styles clear the glyph ink so it falls back to the inherited
''' foreground), so the inks it lands on must hold the ICON-RENDER rule 3 glyph floor on both selection
''' fills in every built palette shape, and the base tone inks the trigger replaces must fail that
''' floor on the focused fill - the documented reason the mechanism exists.</summary>
<Trait("Kind", "UiKit")>
Public NotInheritable Class KitSelectionGlyphFacts

    ''' <summary>A contrast-theme base table the way the host bridge carries it: the surfaces flatten to
    ''' the system window colour, the text roles are the system window-text colour, and the four state
    ''' roles still hold the product literals of the light table - HighContrastBase replaces them at
    ''' the bridge.</summary>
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

    ''' <summary>The focused selected row paints its tone glyphs in SelectionInk on SelectionFill
    ''' (FMSWIN-0643): the ink the trigger lands on holds the glyph floor in every built shape.</summary>
    <Fact>
    Public Sub The_selection_ink_holds_the_glyph_floor_on_the_focused_selection_fill()
        For Each entry As Tuple(Of String, KitPalette) In BuiltPalettes()
            Dim ratio As Double = KitPalette.Contrast(entry.Item2.ColorOf("SelectionInk"), entry.Item2.ColorOf("SelectionFill"))
            Assert.True(ratio >= 3.0, $"{entry.Item1}: SelectionInk on SelectionFill reads {ratio:0.00}:1")
        Next
    End Sub

    ''' <summary>The unfocused selected row paints its tone glyphs in TextPrimary on SurfaceSelected
    ''' (FMSWIN-0643): the ink the trigger lands on holds the glyph floor in every built shape.</summary>
    <Fact>
    Public Sub The_primary_ink_holds_the_glyph_floor_on_the_unfocused_selection_surface()
        For Each entry As Tuple(Of String, KitPalette) In BuiltPalettes()
            Dim ratio As Double = KitPalette.Contrast(entry.Item2.ColorOf("TextPrimary"), entry.Item2.ColorOf("SurfaceSelected"))
            Assert.True(ratio >= 3.0, $"{entry.Item1}: TextPrimary on SurfaceSelected reads {ratio:0.00}:1")
        Next
    End Sub

    ''' <summary>The base tone inks the trigger replaces fail the glyph floor on the focused selection
    ''' fill in both ordinary themes (light 1.04-1.47:1, dark 2.02-2.52:1 over the built tables) - the
    ''' defect FMSWIN-0643 removes. A contrast theme is excluded: it conveys state by glyph and
    ''' accessible word over the system pair, which is the row's own documented exception.</summary>
    <Fact>
    Public Sub The_tone_inks_fail_the_glyph_floor_on_the_focused_selection_fill()
        For Each entry As Tuple(Of String, KitPalette) In BuiltPalettes()
            If entry.Item2.IsHighContrast Then Continue For
            For Each toneRole As String In {"Success", "Info", "WarningGlyph", "Danger"}
                Dim ratio As Double = KitPalette.Contrast(entry.Item2.ColorOf(toneRole), entry.Item2.ColorOf("SelectionFill"))
                Assert.True(ratio < 3.0, $"{entry.Item1}: {toneRole} still reads {ratio:0.00}:1 on SelectionFill - the selected-row trigger no longer has a reason to exist")
            Next
        Next
    End Sub

End Class
