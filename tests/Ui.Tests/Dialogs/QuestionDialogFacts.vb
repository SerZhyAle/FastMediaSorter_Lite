Option Strict On

Imports System.Windows
Imports System.Windows.Controls
Imports Fms.UiKit.Dialogs
Imports Fms.UiKit.Model
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class QuestionDialogFacts

    <Fact>
    Public Sub Question_heading_is_semibold_and_detail_has_its_own_text_block()
        Sta.Run(
            Sub()
                Dim spec As New QuestionDialog("question", "Confirmation", "Continue?") With {
                    .Severity = Tone.Warning,
                    .Detail = "This changes the current selection."}
                Dim view As New QuestionView(spec, ListTestHost.EnsureHost(dark:=False, factor:=1.0))
                Dim body = Assert.IsType(Of StackPanel)(view.Content)
                Dim header = Assert.IsType(Of Grid)(body.Children(0))
                Dim text = Assert.IsType(Of StackPanel)(header.Children(1))
                Dim heading = Assert.IsType(Of TextBlock)(text.Children(0))
                Dim detail = Assert.IsType(Of TextBlock)(text.Children(1))

                Assert.Equal(spec.Message, heading.Text)
                Assert.Equal(600, heading.FontWeight.ToOpenTypeWeight())
                Assert.Equal(spec.Detail, detail.Text)
                Assert.Equal(FontWeights.Normal, detail.FontWeight)
            End Sub)
    End Sub

    <Fact>
    Public Sub DeleteFiles_dialog_lays_out_width_details_height_default_and_skip_rules()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost(dark:=False, factor:=1.0)
                DialogFixtures.SkipDelete = False
                Dim names = Enumerable.Range(1, 30).Select(Function(i) $"photo_{i:D3}.jpg").ToArray()
                Dim spec = DialogFixtures.DeleteFiles(names)
                Dim dlg = KitDialogs.Build(spec, host)
                dlg.Left = -20000
                dlg.Top = -20000
                dlg.ShowActivated = False
                dlg.Show()
                Try
                    ListTestHost.Pump(dlg.Dispatcher)
                    dlg.UpdateLayout()

                    Assert.True(Math.Abs(dlg.ActualWidth - host.Metrics().DialogNarrow) <= 2.0,
                                $"Dialog width={dlg.ActualWidth}, expected={host.Metrics().DialogNarrow}")

                    Dim cancelBtn = dlg.Bar.ButtonFor("cancel")
                    Dim deleteBtn = dlg.Bar.ButtonFor("delete")
                    Assert.NotNull(cancelBtn)
                    Assert.NotNull(deleteBtn)
                    Assert.Same(cancelBtn, dlg.Bar.DefaultButton)
                    Assert.False(deleteBtn.IsKeyboardFocused)

                    Dim qView = Assert.IsType(Of QuestionView)(dlg.View)
                    Assert.NotNull(qView.DetailsListBox)
                    Dim expectedH As Double = 8.0 * host.Metrics().RowHeight + (2.0 * host.Metrics().Border)
                    Assert.True(Math.Abs(qView.DetailsListBox.Height - expectedH) <= 1.0)

                    ' The list carries the question's name and its lines are full targets.
                    Assert.Equal(spec.Title, System.Windows.Automation.AutomationProperties.GetName(qView.DetailsListBox))
                    Dim firstLine = Assert.IsAssignableFrom(Of FrameworkElement)(
                        qView.DetailsListBox.ItemContainerGenerator.ContainerFromIndex(0))
                    Assert.True(firstLine.ActualHeight >= host.Metrics().TargetMin - 0.5,
                                $"Line height={firstLine.ActualHeight}, target={host.Metrics().TargetMin}")

                    ' Answer row stands at bottom of window
                    Dim barTop = dlg.Bar.TransformToAncestor(dlg).Transform(New Point(0, 0)).Y
                    Assert.True(barTop + dlg.Bar.ActualHeight <= dlg.ActualHeight + 2.0)
                Finally
                    dlg.Close()
                End Try

                ' SkipWhen returns delete without building a window
                DialogFixtures.SkipDelete = True
                Try
                    Dim skipped = KitDialogs.TryResolveSkipped(spec, host)
                    Assert.NotNull(skipped)
                    Assert.Equal("delete", skipped.AnswerId)
                    Assert.False(skipped.OptionChecked)

                    spec.SkippedAnswer = "missing-id"
                    Assert.Throws(Of InvalidOperationException)(Function() KitDialogs.TryResolveSkipped(spec, host))
                Finally
                    DialogFixtures.SkipDelete = False
                End Try
            End Sub)
    End Sub

    ' The test project has no StaFact attribute (no Xunit.StaFact package): Fact + Sta.Run is the STA form used here.
    <Fact>
    <Trait("Kind", "UiKit")>
    Public Sub BuildBody_IsTheClientAreaOfTheFrame()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost(dark:=False, factor:=1.75)
                DialogFixtures.SkipDelete = False
                Dim spec = DialogFixtures.DeleteFiles({"a.jpg", "b.jpg"})
                Dim body = KitDialogs.BuildBody(spec, host)

                Assert.NotNull(body)
                Assert.Null(body.Parent)
                Assert.Equal(400.0 * host.Metrics().Factor, body.Width, 3)
                Assert.True(Double.IsNaN(body.Height))

                Dim bar = FindVisual(Of AnswerBar)(body)
                Assert.NotNull(bar)
                Dim cancelBtn = bar.ButtonFor("cancel")
                Assert.NotNull(cancelBtn)
                Assert.Equal("cancel", System.Windows.Automation.AutomationProperties.GetAutomationId(cancelBtn))
                Assert.Equal("delete", System.Windows.Automation.AutomationProperties.GetAutomationId(bar.ButtonFor("delete")))
            End Sub)
    End Sub

    Private Shared Function FindVisual(Of T As DependencyObject)(root As DependencyObject) As T
        If root Is Nothing Then Return Nothing
        If TypeOf root Is T Then Return DirectCast(root, T)
        For Each child In LogicalTreeHelper.GetChildren(root).OfType(Of DependencyObject)()
            Dim hit = FindVisual(Of T)(child)
            If hit IsNot Nothing Then Return hit
        Next
        Return Nothing
    End Function

    <Theory>
    <InlineData(1.0)>
    <InlineData(1.75)>
    <InlineData(2.25)>
    Public Sub Answer_bar_stays_at_bottom_across_scales(factor As Double)
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost(dark:=True, factor:=factor)
                Dim dlg = KitDialogs.Build(DialogFixtures.Notice(), host)
                dlg.Left = -20000
                dlg.Top = -20000
                dlg.ShowActivated = False
                dlg.Show()
                Try
                    ListTestHost.Pump(dlg.Dispatcher)
                    dlg.UpdateLayout()
                    Assert.True(dlg.Bar.ActualHeight >= host.Metrics().AnswerRowHeight - 1.0)
                    Assert.True(Math.Abs(dlg.Width - host.Metrics().DialogNarrow) <= 1.0)
                Finally
                    dlg.Close()
                End Try
            End Sub)
    End Sub

End Class
