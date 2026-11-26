Option Strict On

Imports System.Windows
Imports System.Windows.Controls
Imports Fms.UiKit.Model
Imports Fms.UiKit.Rows
Imports Ui.Tests.Rows
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class FlowFacts

    <Fact>
    Public Sub FlowRule_columns_and_split_match_arithmetic()
        Assert.Equal(2, FlowRule.Columns(744, 300, 24, 6))
        Assert.Equal(1, FlowRule.Columns(744, 520, 24, 6))
        Assert.Equal(3, FlowRule.Columns(1300, 300, 24, 6))
        Assert.Equal(2, FlowRule.Columns(1300, 520, 24, 6))
        Assert.Equal(2, FlowRule.Columns(1300, 300, 24, 2))
        Assert.Equal(New Integer() {3, 2, 2}, FlowRule.Split(7, 3))
    End Sub

    <Fact>
    Public Sub Short_check_rows_flow_in_two_columns_while_long_or_one_column_stay_single()
        Sta.Run(
            Sub()
                Dim makeRows = Function(longFirst As Boolean) As SettingBase()
                                   Dim arr(5) As SettingBase
                                   For i As Integer = 0 To 5
                                       Dim idx As Integer = i
                                       arr(i) = New BoolSetting("b" & (i + 1).ToString(), "Option " & (i + 1).ToString()) With {
                                           .Description = If(longFirst AndAlso idx = 0, New String("w"c, 300), "Short"),
                                           .Read = Function() False,
                                           .Write = Sub(v)
                                                    End Sub
                                       }
                                   Next
                                   Return arr
                               End Function

                ' 6 short check rows at 744 -> 2 columns of 3
                Dim grp As New SettingGroup("g_flow", "Flow") With {
                    .InitiallyOpen = True,
                    .Flow = GroupFlow.Auto,
                    .Rows = makeRows(False)
                }
                Dim bench As RowBench = RowBench.Show(New SettingGroup() {grp}, 768.0)
                Dim panel As FlowRowsPanel = RowBench.Descendants(Of FlowRowsPanel)(bench.Root).First()
                Assert.Equal(2, panel.ComputedColumns)

                Dim r1 As SettingRow = bench.FindSettingRow("b1")
                Dim r4 As SettingRow = bench.FindSettingRow("b4")
                Dim p1 As Point = r1.TranslatePoint(New Point(0, 0), panel)
                Dim p4 As Point = r4.TranslatePoint(New Point(0, 0), panel)
                Dim colW As Double = FlowRule.ColumnWidth(panel.ActualWidth, 2, 24.0)
                Assert.True(Math.Abs(p4.X - (colW + 24.0)) <= 1.0, $"Expected col2 at {colW + 24.0}, got {p4.X}")
                Assert.True(r1.ActualWidth <= colW + 1.0)
                Assert.Equal(New String() {"g_flow", "b1", "b2", "b3", "b4", "b5", "b6"}, bench.TabOrder())

                ' 1 long 300-char description forces 1 column
                Dim grpLong As New SettingGroup("g_long", "Long") With {
                    .InitiallyOpen = True,
                    .Flow = GroupFlow.Auto,
                    .Rows = makeRows(True)
                }
                Dim benchLong As RowBench = RowBench.Show(New SettingGroup() {grpLong}, 768.0)
                Assert.Equal(1, RowBench.Descendants(Of FlowRowsPanel)(benchLong.Root).First().ComputedColumns)

                ' GroupFlow.OneColumn stays 1 column at any width
                Dim grpOne As New SettingGroup("g_one", "One") With {
                    .InitiallyOpen = True,
                    .Flow = GroupFlow.OneColumn,
                    .Rows = makeRows(False)
                }
                Dim benchOne As RowBench = RowBench.Show(New SettingGroup() {grpOne}, 1300.0)
                Assert.Equal(1, RowBench.Descendants(Of FlowRowsPanel)(benchOne.Root).First().ComputedColumns)

                ' RTL places first row in rightmost column
                Dim grpRtl As New SettingGroup("g_rtl", "RTL") With {
                    .InitiallyOpen = True,
                    .Flow = GroupFlow.Auto,
                    .Rows = makeRows(False)
                }
                Dim benchRtl As RowBench = RowBench.Show(New SettingGroup() {grpRtl}, 768.0, rtl:=True, cultureName:="ar")
                Dim screenAxes As New Grid With {.FlowDirection = FlowDirection.LeftToRight}
                screenAxes.Children.Add(benchRtl.Root)
                RowBench.LayoutElement(screenAxes, 768.0, 2000.0)
                Dim rtlPanel As FlowRowsPanel = RowBench.Descendants(Of FlowRowsPanel)(benchRtl.Root).First()
                Assert.Equal(2, rtlPanel.ComputedColumns)
                Dim rtlR1 As SettingRow = benchRtl.FindSettingRow("b1")
                Dim rtlR4 As SettingRow = benchRtl.FindSettingRow("b4")
                Dim pt1 As Point = rtlR1.TranslatePoint(New Point(0, 0), screenAxes)
                Dim pt4 As Point = rtlR4.TranslatePoint(New Point(0, 0), screenAxes)
                Assert.True(pt1.X > pt4.X, $"Expected RTL first row ({pt1.X}) right of fourth row ({pt4.X})")
            End Sub)
    End Sub

End Class
