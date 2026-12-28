Option Strict On

Imports System.Reflection
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Controls
Imports Sza.UiKit.Model
Imports Sza.UiKit.Rows
Imports Ui.Tests.Fixtures
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class RowCommandStripFacts

    ''' <summary>FMSWIN-1210: a width shaved by layout rounding (150% scale) must not wrap the measured line.</summary>
    <Theory>
    <InlineData(0.0)>
    <InlineData(0.0000000001)>
    <InlineData(0.34)>
    Public Sub Arrange_keeps_the_measured_line_when_rounding_shaves_the_width(shortfall As Double)
        Sta.Run(
            Sub()
                Dim strip As New RowCommandStrip(New KitCommand() {
                    New KitCommand("choose", "Choose folder..", Function(c) Task.CompletedTask),
                    New KitCommand("open", "Open folder", Function(c) Task.CompletedTask)
                }, Nothing, Nothing)

                strip.Measure(New Size(700.0, Double.PositiveInfinity))
                Dim measured As Size = strip.DesiredSize
                ' Called directly: the public Arrange never hands a panel less than it measured.
                Dim arrange As MethodInfo = GetType(RowCommandStrip).GetMethod("ArrangeOverride", BindingFlags.Instance Or BindingFlags.NonPublic)
                arrange.Invoke(strip, New Object() {New Size(measured.Width - shortfall, measured.Height)})

                For Each button As Button In strip.Buttons
                    Dim slot As Rect = System.Windows.Controls.Primitives.LayoutInformation.GetLayoutSlot(button)
                    Assert.True(slot.Bottom <= measured.Height + 0.001,
                                "button bottom " & slot.Bottom.ToString() & " outside " & measured.Height.ToString())
                Next
            End Sub)
    End Sub

End Class
