Option Strict On

Imports System.Diagnostics
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Automation.Peers
Imports System.Windows.Controls
Imports System.Windows.Input
Imports System.Windows.Media
Imports System.Windows.Threading
Imports Sza.UiKit.Controls
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Lists
Imports Xunit

''' <summary>The streaming log view (FMSWIN-0704).</summary>
<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class KitLogViewFacts

    <Fact>
    Public Sub LinesAppendedFromAnotherThreadAppearInOrderInAFixedWidthFont()
        WithView("Output",
            Sub(view, window)
                Task.Run(
                    Sub()
                        view.Append("alpha" & vbCrLf & "beta" & vbLf)
                        view.AppendLines({"gamma", Nothing, "delta" & vbCr & "epsilon"})
                    End Sub).Wait()
                WaitUntil(Function() view.LineCount = 5)
                window.UpdateLayout()

                Dim drawn As String() = Descendants(Of TextBlock)(view).Select(Function(block) block.Text).ToArray()
                Assert.Equal({"alpha", "beta", "gamma", "delta", "epsilon"}, drawn)
                Assert.StartsWith("Consolas", view.ListControl.FontFamily.Source)
            End Sub)
    End Sub

    <Fact>
    Public Sub TenThousandLinesDrawOnlyTheRowsInSight()
        WithView("Output",
            Sub(view, window)
                view.AppendLines(Numbers(0, 10000))
                Settle(view, window)

                Assert.Equal(10000, view.LineCount)
                Assert.InRange(Descendants(Of ListBoxItem)(view).Count(), 1, 199)
            End Sub)
    End Sub

    <Fact>
    Public Sub PastTheLimitTheViewHoldsTheNewestLines()
        WithView("Output",
            Sub(view, window)
                view.MaxLines = 100
                view.AppendLines(Numbers(0, 250))
                Settle(view, window)
                Assert.Equal(100, view.LineCount)
                Assert.Equal(String.Join(Environment.NewLine, Numbers(150, 100)), view.GetAllText())

                view.MaxLines = 10
                Assert.Equal(String.Join(Environment.NewLine, Numbers(240, 10)), view.GetAllText())

                view.Clear()
                Assert.Equal(0, view.LineCount)
                Assert.Equal("", view.GetAllText())
            End Sub)
    End Sub

    <Fact>
    Public Sub TheEndIsFollowedUntilTheUserScrollsUpAndAgainOnceTheyComeBack()
        WithView("Output",
            Sub(view, window)
                view.MaxLines = 1000
                view.AppendLines(Numbers(0, 500))
                Settle(view, window)
                Dim scroller As ScrollViewer = ScrollerOf(view)
                Assert.True(view.FollowsTail)
                AssertAtEnd(scroller)

                view.AppendLines(Numbers(500, 300))
                Settle(view, window)
                AssertAtEnd(scroller)

                ' The user goes up: the same line stays on top while new ones come and old ones go.
                scroller.ScrollToVerticalOffset(500)
                Settle(view, window)
                Assert.False(view.FollowsTail)
                Assert.Equal("500", TopLine(view, scroller))

                view.AppendLines(Numbers(800, 50))      ' nothing dropped, reported line by line
                Settle(view, window)
                Assert.Equal("500", TopLine(view, scroller))

                view.AppendLines(Numbers(850, 250))     ' 100 dropped, reported as a reset
                Settle(view, window)
                Assert.Equal("500", TopLine(view, scroller))

                view.AppendLines(Numbers(1100, 3))      ' 3 dropped, reported line by line
                Settle(view, window)
                Assert.Equal("500", TopLine(view, scroller))
                Assert.False(view.FollowsTail)

                scroller.ScrollToBottom()
                Settle(view, window)
                Assert.True(view.FollowsTail)

                view.AppendLines(Numbers(1103, 20))
                Settle(view, window)
                AssertAtEnd(scroller)

                view.AppendLines(Numbers(1123, 400))
                Settle(view, window)
                AssertAtEnd(scroller)
            End Sub)
    End Sub

    <Fact>
    Public Sub CopyTakesTheSelectedLinesInLogOrderAndCopyAllTakesEveryLine()
        WithView("Output",
            Sub(view, window)
                Dim copied As New List(Of String)()
                Dim before As Func(Of DataObject, Boolean) = KitClipboard.Writer
                ' The owner's clipboard is never touched.
                KitClipboard.Writer =
                    Function(data)
                        copied.Add(DirectCast(data.GetData(DataFormats.UnicodeText), String))
                        Return True
                    End Function
                Try
                    view.AppendLines({"first", "second", "third", "fourth"})
                    Settle(view, window)
                    Dim list As ListBox = view.ListControl
                    Assert.False(ApplicationCommands.Copy.CanExecute(Nothing, view))
                    Assert.False(view.CopySelection())

                    list.SelectedItems.Add(list.Items(2))
                    list.SelectedItems.Add(list.Items(0))
                    Assert.True(ApplicationCommands.Copy.CanExecute(Nothing, view))
                    ApplicationCommands.Copy.Execute(Nothing, view)
                    Assert.Equal("first" & Environment.NewLine & "third", Assert.Single(copied))

                    Dim everything As String = String.Join(Environment.NewLine, {"first", "second", "third", "fourth"})
                    Assert.True(view.CopyAll())
                    Assert.Equal(everything, copied.Last())

                    Dim items As MenuItem() = list.ContextMenu.Items.OfType(Of MenuItem)().ToArray()
                    Assert.Equal({"log.copy", "log.copy-all"},
                                 items.Select(Function(item) AutomationProperties.GetAutomationId(item)).ToArray())
                    items(1).RaiseEvent(New RoutedEventArgs(MenuItem.ClickEvent))
                    Sta.PumpDispatcher()
                    Assert.Equal(3, copied.Count)
                    Assert.Equal(everything, copied.Last())

                    view.SelectAll()
                    Assert.Equal(everything, view.GetSelectedText())
                Finally
                    KitClipboard.Writer = before
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub AssistiveTechnologyReadsTheNameTheProgramGave()
        WithView("Output of the copy run",
            Sub(view, window)
                Dim peer As AutomationPeer = UIElementAutomationPeer.CreatePeerForElement(view.ListControl)
                Assert.Equal("Output of the copy run", peer.GetName())

                AutomationProperties.SetName(view, "Output of the compare run")
                Assert.Equal("Output of the compare run", peer.GetName())
            End Sub)
    End Sub

    <Fact>
    Public Sub AHundredThousandLinesInBatchesLeaveTheWindowAnswering()
        WithView("Output",
            Sub(view, window)
                Dim ui As Dispatcher = window.Dispatcher
                Dim frame As New DispatcherFrame()
                Dim finished As New ManualResetEventSlim(False)
                Dim worst As Double = 0
                Dim answered As Integer = 0
                Dim producer As Task = Task.Run(
                    Sub()
                        Try
                            For batch As Integer = 0 To 19
                                view.AppendLines(Numbers(batch * 5000, 5000))
                                Thread.Sleep(100)
                            Next
                        Finally
                            finished.Set()
                        End Try
                    End Sub)
                ' Asks the UI thread, over and over, for what a key press would ask: a turn at input priority.
                Dim asker As Task = Task.Run(
                    Sub()
                        Try
                            Do
                                Dim clock As Stopwatch = Stopwatch.StartNew()
                                ui.Invoke(Sub() answered += 1, DispatcherPriority.Input)
                                worst = Math.Max(worst, clock.Elapsed.TotalMilliseconds)
                                Thread.Sleep(10)
                            Loop Until finished.IsSet
                        Finally
                            ui.BeginInvoke(DispatcherPriority.Background, New Action(Sub() frame.Continue = False))
                        End Try
                    End Sub)
                Dispatcher.PushFrame(frame)
                Task.WaitAll(producer, asker)
                Settle(view, window)

                Assert.Equal(KitLogView.DefaultMaxLines, view.LineCount)
                Assert.EndsWith("99999", view.GetAllText())
                AssertAtEnd(ScrollerOf(view))
                Assert.InRange(answered, 20, Integer.MaxValue)
                Assert.True(worst < 250, $"The window took {worst:0} ms to answer.")
            End Sub)
    End Sub

    Private Shared Sub WithView(name As String, body As Action(Of KitLogView, Window))
        Sta.Run(
            Sub()
                ListTestHost.EnsureHost()
                Dim view As New KitLogView(name)
                Dim window As Window = ListTestHost.ShowElement(view, 700, 400)
                Try
                    body(view, window)
                Finally
                    window.Close()
                End Try
            End Sub)
    End Sub

    ''' <summary>Takes in what is waiting and lets layout and scrolling finish.</summary>
    Private Shared Sub Settle(view As KitLogView, window As Window)
        view.Flush()
        window.UpdateLayout()
        Sta.PumpDispatcher()
        window.UpdateLayout()
        Sta.PumpDispatcher()
    End Sub

    Private Shared Sub WaitUntil(condition As Func(Of Boolean))
        Dim clock As Stopwatch = Stopwatch.StartNew()
        While Not condition() AndAlso clock.ElapsedMilliseconds < 2000
            Sta.PumpDispatcher()
            Thread.Sleep(10)
        End While
        Assert.True(condition())
    End Sub

    Private Shared Function ScrollerOf(view As KitLogView) As ScrollViewer
        Return DirectCast(view.ListControl.Template.FindName("PART_ScrollViewer", view.ListControl), ScrollViewer)
    End Function

    Private Shared Sub AssertAtEnd(scroller As ScrollViewer)
        Assert.InRange(scroller.ExtentHeight - scroller.ViewportHeight - scroller.VerticalOffset, -0.5, 0.5)
    End Sub

    ' The list scrolls by whole lines, so the offset is the index of the line on top.
    Private Shared Function TopLine(view As KitLogView, scroller As ScrollViewer) As String
        Return DirectCast(view.ListControl.Items(CInt(scroller.VerticalOffset)), LogLine).Whole
    End Function

    Private Shared Function Numbers(start As Integer, count As Integer) As String()
        Return Enumerable.Range(start, count).Select(Function(i) i.ToString()).ToArray()
    End Function

    Private Shared Iterator Function Descendants(Of T As DependencyObject)(root As DependencyObject) As IEnumerable(Of T)
        For i As Integer = 0 To VisualTreeHelper.GetChildrenCount(root) - 1
            Dim child As DependencyObject = VisualTreeHelper.GetChild(root, i)
            If TypeOf child Is T Then Yield DirectCast(child, T)
            For Each deeper As T In Descendants(Of T)(child)
                Yield deeper
            Next
        Next
    End Function

End Class
