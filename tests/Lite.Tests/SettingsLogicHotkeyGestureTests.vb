#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Windows.Forms
Imports fmsl.Gestures
Imports Xunit

''' <summary>
''' The shortcut and gesture decisions moved out of <c>Hotkeys_Form</c> and <c>Gestures_Form</c> into
''' <c>HotkeyBindings</c> and <c>GestureBindings</c> (FMSWIN-0393 specs/21 slice 21-A1), which the kit pages and the
''' old dialogs share. Modern-only like the classes: on the net48 leg this file compiles to nothing.
''' </summary>
Public Class SettingsLogicHotkeyGestureTests

    <Fact>
    Public Sub Every_catalogue_action_has_an_area_of_the_page()
        Dim areas As String() = HotkeyBindings.AreaIds()
        For Each action As HotkeyAction In CustomHotkeys.Catalog
            Dim area As String = HotkeyBindings.AreaOf(action.Id)
            Assert.True(areas.Contains(area), "no area for " & action.Id)
        Next
    End Sub

    <Fact>
    Public Sub The_page_has_seven_areas_with_the_counts_of_the_structure()
        Dim areas As String() = HotkeyBindings.AreaIds()
        Assert.Equal(7, areas.Length)
        Dim counts As Integer() = areas.Select(
            Function(area) CustomHotkeys.Catalog.Count(Function(action) HotkeyBindings.AreaOf(action.Id) = area)).ToArray()
        Assert.Equal(New Integer() {13, 6, 8, 5, 18, 10, 10}, counts)
        Assert.Equal(70, CustomHotkeys.Catalog.Length)
    End Sub

    <Fact>
    Public Sub Reset_all_returns_the_catalogue_and_keeps_a_foreign_id()
        Dim bindings As New HotkeyBindings(New Dictionary(Of String, String)(StringComparer.Ordinal) From {
            {"randomFile", "X"}, {"slideshow", CustomHotkeys.NoShortcut}, {"futureAction", "Ctrl+Q"}})
        bindings.ResetAll()
        Assert.False(bindings.Map.ContainsKey("randomFile"))
        Assert.False(bindings.Map.ContainsKey("slideshow"))
        Assert.Equal("Ctrl+Q", bindings.Map("futureAction"))
    End Sub

    <Fact>
    Public Sub Alt_F4_is_refused_as_reserved()
        Dim bindings As New HotkeyBindings(Nothing)
        Assert.Equal(HotkeyRefusal.Reserved, bindings.Refusal(Keys.Alt Or Keys.F4))
        Assert.Equal(HotkeyRefusal.None, bindings.Refusal(Keys.Control Or Keys.Shift Or Keys.F5))
    End Sub

    <Fact>
    Public Sub The_owner_of_a_factory_combo_is_its_default_action()
        Dim bindings As New HotkeyBindings(Nothing)
        Assert.Equal("nextFile", bindings.OwnerOf("Right", ""))
        Assert.Equal("nextFile", bindings.OwnerOf("Space", "prevFile"))
        Assert.Equal("", bindings.OwnerOf("Right", "nextFile"))
    End Sub

    <Fact>
    Public Sub Clear_stores_the_no_shortcut_marker()
        Dim bindings As New HotkeyBindings(Nothing)
        bindings.Clear("randomFile")
        Assert.Equal("-", bindings.Map("randomFile"))
        Assert.Equal("", bindings.ComboOf("randomFile"))
        bindings.ResetOne("randomFile")
        Assert.False(bindings.Map.ContainsKey("randomFile"))
        Assert.Equal("Y", bindings.ComboOf("randomFile"))
    End Sub

    <Fact>
    Public Sub Taking_a_combo_another_action_owns_clears_that_action()
        Dim bindings As New HotkeyBindings(Nothing)
        bindings.Take("randomFile", "S")
        Assert.Equal("-", bindings.Map("slideshow"))
        Assert.Equal("S", bindings.Map("randomFile"))
        Assert.Equal("S", bindings.ComboOf("randomFile"))
    End Sub

    <Theory>
    <InlineData("")>
    <InlineData("NotAKey+++")>
    Public Sub Taking_a_text_that_binds_no_key_changes_nothing(combo As String)
        Dim bindings As New HotkeyBindings(Nothing)
        bindings.Take("randomFile", combo)
        Assert.Empty(bindings.Map)
    End Sub

    <Fact>
    Public Sub The_slot_rows_carry_the_two_slot_captions()
        Assert.Equal(Localization.TF("Переместить в папку {0}", "1"), HotkeyBindings.CaptionOf(CustomHotkeys.Find("recipient1")))
        Assert.Equal(Localization.TF("Копировать в папку {0}", "1"), HotkeyBindings.CaptionOf(CustomHotkeys.Find("copySlot1")))
        Assert.Equal(Localization.TF("Переместить в папку {0}", "0"), HotkeyBindings.CaptionOf(CustomHotkeys.Find("recipient10")))
    End Sub

    <Fact>
    Public Sub The_json_round_trip_keeps_the_overrides()
        Dim bindings As HotkeyBindings = HotkeyBindings.FromJson("{""randomFile"":""X"",""futureAction"":""Ctrl+Q""}")
        Dim again As HotkeyBindings = HotkeyBindings.FromJson(bindings.ToJson())
        Assert.Equal("X", again.ComboOf("randomFile"))
        Assert.Equal("Ctrl+Q", again.Map("futureAction"))
    End Sub

    <Fact>
    Public Sub There_are_sixteen_gestures()
        Dim rows As MouseGesture() = GestureBindings.Rows()
        Assert.Equal(16, rows.Length)
        Assert.Equal({"R", "L", "U", "D"}, rows.Take(4).Select(Function(g) g.Code).ToArray())
    End Sub

    <Fact>
    Public Sub The_gesture_defaults_equal_the_structure()
        Dim expected As New Dictionary(Of String, String) From {
            {"R", "NextFile"}, {"L", "PreviousFile"}, {"U", "ShowProperties"}, {"D", "DeleteToRecycleBin"},
            {"UD", "ZoomFit"}, {"UL", "None"}, {"UR", "None"}, {"DU", "ToggleSlideshow"}, {"DL", "None"},
            {"DR", "None"}, {"LU", "ToggleFullScreen"}, {"LD", "OpenContainingFolder"}, {"LR", "None"},
            {"RU", "OpenWithDefaultApp"}, {"RD", "CopyPathToClipboard"}, {"RL", "None"}}
        Dim defaults As Dictionary(Of String, String) = GestureBindings.Defaults()
        For Each gesture As MouseGesture In GestureBindings.Rows()
            Assert.Equal(expected(gesture.Code), GestureBindings.ActionOf(defaults, gesture.Code))
        Next
    End Sub

    <Fact>
    Public Sub A_pick_returns_a_full_copy_and_leaves_the_map_alone()
        Dim defaults As Dictionary(Of String, String) = GestureBindings.Defaults()
        Dim picked As Dictionary(Of String, String) = GestureBindings.WithAction(defaults, "RL", "ReloadFile")
        Assert.Equal("ReloadFile", GestureBindings.ActionOf(picked, "RL"))
        Assert.Equal("None", GestureBindings.ActionOf(defaults, "RL"))
        Assert.Equal("NextFile", GestureBindings.ActionOf(picked, "R"))
    End Sub

End Class
#End If
