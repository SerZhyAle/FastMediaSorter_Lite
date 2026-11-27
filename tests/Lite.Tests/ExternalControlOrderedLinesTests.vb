#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Linq
Imports Xunit

''' <summary>
''' FMSWIN-0393 specs/20 slice 20-A4: <see cref="ExternalControlModel.OrderedLines"/>, the rows behind the window's newest-first log.
''' The facts of <see cref="ExternalControlModel.RecentLines"/> stay in ExternalControlModelTests and prove that the text list did not move.
''' </summary>
Public Class ExternalControlOrderedLinesTests

    Private Shared Function LineOf(at As DateTimeOffset, verb As String) As String
        Dim parsed As RemoteControlParseOutcome = RemoteControlRequestParser.Parse(RemoteControlTestKit.Json(verb, "{}"))
        Assert.True(parsed.IsOk)
        Return RemoteControlLogWriter.Describe(RemoteControlLogWriter.ForRequest(at, RemoteControlTestKit.ControllerName, RemoteControlTestKit.ControllerId, parsed.Request, RemoteControlTestKit.Catalogue().TryGet(verb), RemoteControlAnswer.Done()))
    End Function

    <Fact>
    Public Sub ThreeLinesOfOneSecond_KeepTheLaterWrittenFirst()
        Dim t0 As DateTimeOffset = RemoteControlTestKit.Now0
        Dim first As String = LineOf(t0, "status")
        Dim second As String = LineOf(t0, "go")
        Dim third As String = LineOf(t0, "status")
        Dim rows As IReadOnlyList(Of ExternalControlLogRow) = ExternalControlModel.OrderedLines({first, second, third}, New ExternalControlLineWords())
        Assert.Equal(3, rows.Count)
        Assert.Equal({"status", "go", "status"}, rows.Select(Function(r) r.Line.Verb).ToArray())
        Assert.Equal({0, 1, 2}, rows.Select(Function(r) r.Rank).ToArray())
        Assert.Equal(3, rows.Select(Function(r) r.RowKey).Distinct().Count())
        ' The later-written line has the higher occurrence of its second, so its key ends in -2 and the first one in -0.
        Assert.EndsWith("-2", rows(0).RowKey, StringComparison.Ordinal)
        Assert.EndsWith("-0", rows(2).RowKey, StringComparison.Ordinal)
    End Sub

    <Fact>
    Public Sub TheKeyOfALineStaysTheSame_WhenANewerLineArrives()
        Dim t0 As DateTimeOffset = RemoteControlTestKit.Now0
        Dim a As String = LineOf(t0, "status")
        Dim b As String = LineOf(t0, "go")
        Dim before As IReadOnlyList(Of ExternalControlLogRow) = ExternalControlModel.OrderedLines({a, b}, Nothing)
        Dim after As IReadOnlyList(Of ExternalControlLogRow) = ExternalControlModel.OrderedLines({a, b, LineOf(t0.AddMinutes(1), "status")}, Nothing)
        Assert.Equal(before(0).RowKey, after(1).RowKey)
        Assert.Equal(before(1).RowKey, after(2).RowKey)
        Assert.Equal(ExternalControlLogRow.Key(before(0).Line, 1), before(0).RowKey)
    End Sub

    <Fact>
    Public Sub AMalformedLine_IsSkipped_AndDoesNotCountTowardsTheMaximum()
        Dim t0 As DateTimeOffset = RemoteControlTestKit.Now0
        Dim rows As IReadOnlyList(Of ExternalControlLogRow) = ExternalControlModel.OrderedLines(
            {"garbage", LineOf(t0, "status"), "", Nothing, LineOf(t0.AddMinutes(1), "go")}, Nothing, 2)
        Assert.Equal(2, rows.Count)
        Assert.Equal("go", rows(0).Line.Verb)
        Assert.Equal("status", rows(1).Line.Verb)
    End Sub

    <Fact>
    Public Sub TheListStopsAtTheMaximum_AndTheDefaultIsTwenty()
        Dim all As New List(Of String)()
        For minute As Integer = 0 To 29
            all.Add(LineOf(RemoteControlTestKit.Now0.AddMinutes(minute), "status"))
        Next
        Assert.Equal(ExternalControlModel.RecentLineLimit, ExternalControlModel.OrderedLines(all, Nothing).Count)
        Assert.Equal(3, ExternalControlModel.OrderedLines(all, Nothing, 3).Count)
        Assert.Empty(ExternalControlModel.OrderedLines(all, Nothing, 0))
        Assert.Empty(ExternalControlModel.OrderedLines(Nothing, Nothing))
    End Sub

    <Fact>
    Public Sub RecentLines_IsTheFormattedTextOfTheOrderedRows()
        Dim t0 As DateTimeOffset = RemoteControlTestKit.Now0
        Dim lines As String() = {LineOf(t0, "status"), LineOf(t0.AddMinutes(3), "go"), LineOf(t0.AddMinutes(3), "status"), "garbage"}
        Dim words As New ExternalControlLineWords()
        Dim expected As String() = ExternalControlModel.OrderedLines(lines, words).Select(Function(r) ExternalControlModel.FormatLine(r.Line, words)).ToArray()
        Assert.Equal(expected, ExternalControlModel.RecentLines(lines, words).ToArray())
    End Sub

End Class
#End If
