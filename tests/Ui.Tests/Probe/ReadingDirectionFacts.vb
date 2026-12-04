Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Windows
Imports System.Windows.Controls
Imports Sza.UiKit.Probe
Imports Xunit

''' <summary>
''' The reading direction F12 compares tab order against is the one of the panel that places two controls side by side,
''' not each control's own FlowDirection (FMSWIN-0486: the port range's two number boxes are pinned left to right inside
''' a right-to-left row; the probe read the pair as reversed in every Arabic scene of that page). Plain elements, no
''' window is shown.
''' </summary>
<Collection("UiSerial")>
<Trait("Kind", "UiKit")>
Public NotInheritable Class ReadingDirectionFacts

    Private Shared Function Pair(rowDirection As FlowDirection, childDirection As FlowDirection,
                                 ByRef a As Border, ByRef b As Border) As StackPanel
        a = New Border With {.FlowDirection = childDirection}
        b = New Border With {.FlowDirection = childDirection}
        Dim row As New StackPanel With {.Orientation = Orientation.Horizontal, .FlowDirection = rowDirection}
        row.Children.Add(a)
        row.Children.Add(b)
        Return row
    End Function

    <StaFact>
    Public Sub Boxes_pinned_left_to_right_in_a_right_to_left_row_read_right_to_left()
        Sta.Run(
            Sub()
                Dim a As Border = Nothing
                Dim b As Border = Nothing
                Pair(FlowDirection.RightToLeft, FlowDirection.LeftToRight, a, b)
                Assert.True(InteractionRules.ArrangingFlowIsRtl(a, b, False))
            End Sub)
    End Sub

    <StaFact>
    Public Sub Boxes_pinned_right_to_left_in_a_left_to_right_row_read_left_to_right()
        Sta.Run(
            Sub()
                Dim a As Border = Nothing
                Dim b As Border = Nothing
                Pair(FlowDirection.LeftToRight, FlowDirection.RightToLeft, a, b)
                Assert.False(InteractionRules.ArrangingFlowIsRtl(a, b, True))
            End Sub)
    End Sub

    <StaFact>
    Public Sub The_nearest_common_ancestor_decides_not_the_outer_window()
        Sta.Run(
            Sub()
                Dim a As Border = Nothing
                Dim b As Border = Nothing
                Dim inner As StackPanel = Pair(FlowDirection.LeftToRight, FlowDirection.RightToLeft, a, b)
                Dim outer As New StackPanel With {.FlowDirection = FlowDirection.RightToLeft}
                outer.Children.Add(inner)
                Assert.False(InteractionRules.ArrangingFlowIsRtl(a, b, True))

                Dim c As New Border()
                outer.Children.Add(c)
                Assert.True(InteractionRules.ArrangingFlowIsRtl(a, c, False))
            End Sub)
    End Sub

    <StaFact>
    Public Sub Controls_with_no_common_ancestor_take_the_window_direction()
        Sta.Run(
            Sub()
                Dim a As New Border With {.FlowDirection = FlowDirection.LeftToRight}
                Dim b As New Border With {.FlowDirection = FlowDirection.LeftToRight}
                Assert.True(InteractionRules.ArrangingFlowIsRtl(a, b, True))
                Assert.False(InteractionRules.ArrangingFlowIsRtl(a, b, False))
            End Sub)
    End Sub

End Class
