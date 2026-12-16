Imports Sza.UiKit.Host
Imports Sza.UiKit.Lists
Imports Xunit

''' <summary>The room rules of the border between a list and its details pane (compact profile, factor 1: the
''' pane keeps one 28-unit line below the list and 192 units beside it; the list keeps 112 units of height or
''' 320 of width).</summary>
Public Class DetailsHandleFacts

    <Theory>
    <InlineData(500.0, 400.0, False, 288.0)>
    <InlineData(1.0, 400.0, False, 28.0)>
    <InlineData(500.0, 0.0, False, 500.0)>
    <InlineData(500.0, 50.0, False, 28.0)>
    <InlineData(900.0, 1000.0, True, 680.0)>
    <InlineData(10.0, 1000.0, True, 192.0)>
    Public Sub SizeIsHeldToTheRoom(size As Double, room As Double, beside As Boolean, expected As Double)
        Dim m = KitMetrics.ForProfile(KitProfile.Compact, 1.0)

        Assert.Equal(expected, DetailsHandle.Clamp(size, room, beside, m))
    End Sub

End Class
