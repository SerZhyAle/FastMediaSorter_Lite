Option Strict On

Imports System.Windows.Media
Imports Sza.UiKit.Host
Imports Xunit

''' <summary>The FMSWIN-0649 selection-surface gates: on a selected kit list row, the tone/marked/muted
''' text inks (Kit.RowText.* styles) and the marked/tile-placeholder glyph inks (Kit.ToneGlyph.Marked,
''' Kit.TilePlaceholderGlyph) follow the row's own foreground instead of keeping their fixed day inks.
''' The inks they land on must hold the APP-STYLE section 10 4.5:1 text floor on both selection fills in
''' every built palette shape, and the replaced fixed inks must fail their floors on the focused fill -
''' the documented reason the triggers exist.</summary>
<Trait("Kind", "UiKit")>
Public NotInheritable Class KitSelectionTextFacts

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

    ''' <summary>The focused selected row paints its text in SelectionInk on SelectionFill (FMSWIN-0649):
    ''' the ink the trigger lands on holds the 4.5:1 text floor in every built shape.</summary>
    <Fact>
    Public Sub The_selection_ink_holds_the_text_floor_on_the_focused_selection_fill()
        For Each entry As Tuple(Of String, KitPalette) In BuiltPalettes()
            Dim ratio As Double = KitPalette.Contrast(entry.Item2.ColorOf("SelectionInk"), entry.Item2.ColorOf("SelectionFill"))
            Assert.True(ratio >= 4.5, $"{entry.Item1}: SelectionInk on SelectionFill reads {ratio:0.00}:1")
        Next
    End Sub

    ''' <summary>The unfocused selected row paints its text in TextPrimary on SurfaceSelected (FMSWIN-0649):
    ''' the ink the trigger lands on holds the 4.5:1 text floor in every built shape.</summary>
    <Fact>
    Public Sub The_primary_ink_holds_the_text_floor_on_the_unfocused_selection_surface()
        For Each entry As Tuple(Of String, KitPalette) In BuiltPalettes()
            Dim ratio As Double = KitPalette.Contrast(entry.Item2.ColorOf("TextPrimary"), entry.Item2.ColorOf("SurfaceSelected"))
            Assert.True(ratio >= 4.5, $"{entry.Item1}: TextPrimary on SurfaceSelected reads {ratio:0.00}:1")
        Next
    End Sub

    ''' <summary>The fixed text inks the triggers replace (tone inks, Link, TextMuted) fail the 4.5:1 text
    ''' floor on the focused selection fill in both ordinary themes - the defect FMSWIN-0649 removes.</summary>
    <Fact>
    Public Sub The_tone_and_marked_text_inks_fail_the_text_floor_on_the_focused_selection_fill()
        For Each entry As Tuple(Of String, KitPalette) In BuiltPalettes()
            If entry.Item2.IsHighContrast Then Continue For
            For Each role As String In {"SuccessInk", "InfoInk", "WarningInk", "DangerInk", "Link", "TextMuted"}
                Dim ratio As Double = KitPalette.Contrast(entry.Item2.ColorOf(role), entry.Item2.ColorOf("SelectionFill"))
                Assert.True(ratio < 4.5, $"{entry.Item1}: {role} still reads {ratio:0.00}:1 on SelectionFill - the selected-row trigger no longer has a reason to exist")
            Next
        Next
    End Sub

    ''' <summary>The marked and tile-placeholder glyph inks (Link, TextMuted) fail the 3:1 glyph floor on
    ''' the focused selection fill in both ordinary themes - the defect FMSWIN-0649 removes.</summary>
    <Fact>
    Public Sub The_marked_and_muted_glyph_inks_fail_the_glyph_floor_on_the_focused_selection_fill()
        For Each entry As Tuple(Of String, KitPalette) In BuiltPalettes()
            If entry.Item2.IsHighContrast Then Continue For
            For Each role As String In {"Link", "TextMuted"}
                Dim ratio As Double = KitPalette.Contrast(entry.Item2.ColorOf(role), entry.Item2.ColorOf("SelectionFill"))
                Assert.True(ratio < 3.0, $"{entry.Item1}: {role} glyph still reads {ratio:0.00}:1 on SelectionFill - the selected-row trigger no longer has a reason to exist")
            Next
        Next
    End Sub

End Class
