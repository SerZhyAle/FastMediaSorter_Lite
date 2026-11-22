#If Not NETFRAMEWORK Then
Option Strict On

Imports Xunit

''' <summary>
''' The arithmetic behind the grip under the Settings "Resources" table and the Share Manager folder list
''' (<c>ListHeightMath</c>): the stored value is a logical size where 0 means "the rows' own height", a value is
''' bounded on read, the layout figure stays between the floor and the room, and a size survives a dpi change.
''' Whole-file "#If Not NETFRAMEWORK" like the code under test; pure, no control is created.
''' </summary>
Public Class ListHeightMathTests

    <Fact>
    Public Sub Nothing_stored_means_automatic()
        Assert.Equal(ListHeightMath.Automatic, ListHeightMath.ClampStored(0))
        Assert.Equal(ListHeightMath.Automatic, ListHeightMath.ClampStored(-5))
        Assert.Equal(0, ListHeightMath.ToDevice(0, 1.75F))
        Assert.Equal(0, ListHeightMath.ToLogical(0, 1.75F))
    End Sub

    <Fact>
    Public Sub A_hand_edited_value_is_bounded()
        Assert.Equal(ListHeightMath.MaximumStoredLogical, ListHeightMath.ClampStored(Integer.MaxValue))
        Assert.Equal(240, ListHeightMath.ClampStored(240))
    End Sub

    <Fact>
    Public Sub Automatic_height_is_used_when_nothing_is_stored_and_is_kept_in_range()
        Assert.Equal(300, ListHeightMath.Resolve(0, 300, 100, 500))
        Assert.Equal(100, ListHeightMath.Resolve(0, 40, 100, 500))   ' below the floor: the floor
        Assert.Equal(500, ListHeightMath.Resolve(0, 900, 100, 500))  ' above the room: the room
    End Sub

    <Fact>
    Public Sub A_stored_height_replaces_the_automatic_one_inside_the_bounds()
        Assert.Equal(420, ListHeightMath.Resolve(420, 300, 100, 500))
        Assert.Equal(100, ListHeightMath.Resolve(20, 300, 100, 500))
        Assert.Equal(500, ListHeightMath.Resolve(2000, 300, 100, 500))
    End Sub

    <Fact>
    Public Sub The_floor_wins_when_the_room_is_smaller_than_the_floor()
        Assert.Equal(100, ListHeightMath.Resolve(420, 300, 100, 60))
        Assert.Equal(100, ListHeightMath.Resolve(0, 300, 100, 60))
    End Sub

    <Fact>
    Public Sub A_pulled_size_survives_a_dpi_change()
        ' Pulled to 350 device px at 175 %: stored as 200 logical px, 300 device px at 150 %, 200 at 100 %.
        Dim stored As Integer = ListHeightMath.ToLogical(350, 1.75F)
        Assert.Equal(200, stored)
        Assert.Equal(300, ListHeightMath.ToDevice(stored, 1.5F))
        Assert.Equal(200, ListHeightMath.ToDevice(stored, 1.0F))
    End Sub

    <Fact>
    Public Sub A_garbage_scale_factor_is_one()
        For Each factor As Single In {Single.NaN, 0.0F, -2.0F, Single.PositiveInfinity}
            Assert.Equal(120, ListHeightMath.ToDevice(120, factor))
            Assert.Equal(120, ListHeightMath.ToLogical(120, factor))
        Next
    End Sub

    <Fact>
    Public Sub A_positive_size_is_never_rounded_down_to_automatic()
        Assert.Equal(1, ListHeightMath.ToLogical(1, 8.0F))
        Assert.Equal(1, ListHeightMath.ToDevice(1, 0.1F))
    End Sub

    <Fact>
    Public Sub The_strong_ink_follows_the_background()
        Assert.True(ListHeightGrip.StrongInk(System.Drawing.Color.White).R < 100)
        Assert.True(ListHeightGrip.StrongInk(System.Drawing.Color.FromArgb(32, 32, 32)).R > 200)
    End Sub
End Class
#End If
