Option Strict On

Imports System.Collections.Specialized
Imports Sza.UiKit.Lists
Imports Xunit

''' <summary>The bounded line list under KitLogView (FMSWIN-0704).</summary>
<Trait("Kind", "UiKit")>
Public NotInheritable Class LogBufferFacts

    <Fact>
    Public Sub PastTheLimitTheOldestGoAndTheNewestStay()
        Dim buffer As New LogBuffer(5)

        Assert.Equal(0, buffer.Append(Numbers(0, 4)))
        Assert.Equal(2, buffer.Append(Numbers(4, 3)))
        Assert.Equal(Numbers(2, 5), buffer.WholeLines().ToArray())
    End Sub

    <Fact>
    Public Sub ABatchLargerThanTheLimitKeepsOnlyItsEnd()
        Dim buffer As New LogBuffer(3)
        buffer.Append(Numbers(0, 2))

        Assert.Equal(2, buffer.Append(Numbers(2, 10)))
        Assert.Equal(Numbers(9, 3), buffer.WholeLines().ToArray())
    End Sub

    <Fact>
    Public Sub ASmallChangeIsReportedLineByLineAndALargeOneAsOneReset()
        Dim buffer As New LogBuffer(2)
        buffer.Append(Numbers(0, 2))
        Dim seen As New List(Of NotifyCollectionChangedEventArgs)()
        AddHandler buffer.CollectionChanged, Sub(sender, e) seen.Add(e)

        buffer.Append(Numbers(2, 1))
        Assert.Equal(2, seen.Count)
        Assert.Equal(NotifyCollectionChangedAction.Remove, seen(0).Action)
        Assert.Equal(0, seen(0).OldStartingIndex)
        Assert.Equal(NotifyCollectionChangedAction.Add, seen(1).Action)
        Assert.Equal(1, seen(1).NewStartingIndex)

        seen.Clear()
        buffer.SetLimit(1000)
        buffer.Append(Numbers(3, LogBuffer.OneByOneLimit + 1))
        Assert.Equal(NotifyCollectionChangedAction.Reset, Assert.Single(seen).Action)
    End Sub

    <Fact>
    Public Sub AHeldLineIsFoundByItsPlaceAndADroppedOneIsNot()
        Dim buffer As New LogBuffer(100)
        buffer.Append(Numbers(0, 100))
        Dim first As LogLine = buffer.Line(0)

        ' Far enough that the dropped places are cut away more than once.
        For batch As Integer = 0 To 49
            buffer.Append(Numbers(100 + batch * 50, 50))
        Next

        Assert.Equal(-1, buffer.IndexOf(first))
        Assert.Equal("2540", buffer.Line(40).Whole)
        Assert.Equal(40, buffer.IndexOf(buffer.Line(40)))

        buffer.Append({"same", "same"})
        Assert.Equal(99, buffer.IndexOf(buffer.Line(99)))
        Assert.Equal(98, buffer.IndexOf(buffer.Line(98)))
    End Sub

    <Fact>
    Public Sub ALongLineIsDrawnShortAndKeptWhole()
        Dim buffer As New LogBuffer(5)
        Dim whole As New String("x"c, LogLine.DrawnLimit + 10)

        buffer.Append({whole})

        Assert.Equal(whole, buffer.Line(0).Whole)
        Assert.Equal(New String("x"c, LogLine.DrawnLimit) & "..", buffer.Line(0).Text)

        ' A surrogate pair on the cut is never halved.
        Dim before As New String("x"c, LogLine.DrawnLimit - 1)
        buffer.Append({before & Char.ConvertFromUtf32(&H1F600) & "tail"})
        Assert.Equal(before & "..", buffer.Line(1).Text)
    End Sub

    <Fact>
    Public Sub ALowerLimitDropsTheOldestAndClearEmpties()
        Dim buffer As New LogBuffer(10)
        buffer.Append(Numbers(0, 10))

        Assert.Equal(7, buffer.SetLimit(3))
        Assert.Equal(Numbers(7, 3), buffer.WholeLines().ToArray())

        buffer.Clear()
        Assert.Equal(0, buffer.Count)
    End Sub

    Private Shared Function Numbers(start As Integer, count As Integer) As String()
        Return Enumerable.Range(start, count).Select(Function(i) i.ToString()).ToArray()
    End Function

End Class
