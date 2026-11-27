#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Linq
Imports Xunit

''' <summary>
''' The choices behind the language, theme and scale rows (FMSWIN-0393 specs/20 slice 20-A1): the six scale items,
''' the read-only legacy item, the two values a chosen scale stores, and the language list in the order of
''' <c>Localization.Codes</c>.
''' </summary>
Public Class InterfaceChoicesTests

    <Fact>
    Public Sub ScaleItems_has_six_items_by_default()
        Dim prefs As New ModernViewerPreferences()
        Dim items = InterfaceChoices.ScaleItems(prefs)
        Assert.Equal(6, items.Length)
        Assert.Equal({"0", "90", "100", "110", "125", "150"}, items.Select(Function(item) item.Id).ToArray())
        Assert.Equal("0", InterfaceChoices.ScaleId(prefs))
    End Sub

    <Fact>
    Public Sub ScaleItems_adds_the_legacy_item_for_an_absolute_percent_with_relative_zero()
        Dim prefs As New ModernViewerPreferences() With {.InterfaceScalePercent = 120, .InterfaceScaleRelativePercent = 0}
        Dim items = InterfaceChoices.ScaleItems(prefs)
        Assert.Equal(7, items.Length)
        Assert.Equal("legacy", items(6).Id)
        Assert.Contains("120", items(6).Text)
        Assert.Equal("legacy", InterfaceChoices.ScaleId(prefs))
    End Sub

    <Fact>
    Public Sub ScaleItems_has_no_legacy_item_when_a_relative_percent_is_set()
        Dim prefs As New ModernViewerPreferences() With {.InterfaceScalePercent = 120, .InterfaceScaleRelativePercent = 110}
        Assert.Equal(6, InterfaceChoices.ScaleItems(prefs).Length)
        Assert.Equal("110", InterfaceChoices.ScaleId(prefs))
    End Sub

    <Fact>
    Public Sub WriteScale_legacy_changes_nothing()
        Dim prefs As New ModernViewerPreferences() With {.InterfaceScalePercent = 120, .InterfaceScaleRelativePercent = 0}
        InterfaceChoices.WriteScale(prefs, "legacy")
        Assert.Equal(120, prefs.InterfaceScalePercent)
        Assert.Equal(0, prefs.InterfaceScaleRelativePercent)
    End Sub

    <Fact>
    Public Sub WriteScale_sets_the_relative_percent_and_clears_the_absolute_one()
        Dim prefs As New ModernViewerPreferences() With {.InterfaceScalePercent = 120, .InterfaceScaleRelativePercent = 0}
        InterfaceChoices.WriteScale(prefs, "125")
        Assert.Equal(125, prefs.InterfaceScaleRelativePercent)
        Assert.Equal(0, prefs.InterfaceScalePercent)
        InterfaceChoices.WriteScale(prefs, "0")
        Assert.Equal(0, prefs.InterfaceScaleRelativePercent)
        Assert.Equal("0", InterfaceChoices.ScaleId(prefs))
    End Sub

    <Fact>
    Public Sub Languages_follow_the_order_of_Localization_Codes()
        Dim languages = InterfaceChoices.Languages()
        Assert.Equal(Localization.Codes.Length, languages.Length)
        Assert.Equal(13, languages.Length)
        For index As Integer = 0 To languages.Length - 1
            Assert.Equal(Localization.Codes(index), languages(index).Code)
            Assert.Equal(Localization.Names(index), languages(index).Endonym)
            Assert.Equal("flag." & Localization.Codes(index), languages(index).Image)
        Next
    End Sub

    <Fact>
    Public Sub Themes_are_system_light_dark()
        Assert.Equal({"system", "light", "dark"}, InterfaceChoices.Themes().Select(Function(item) item.Id).ToArray())
    End Sub

End Class
#End If
