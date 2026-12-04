Option Strict On

Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Controls.Primitives
Imports Sza.UiKit.Controls
Imports Sza.UiKit.Lists
Imports Sza.UiKit.Model
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class ListStatesFacts

    <Fact>
    Public Sub Loading_waits_150ms_before_showing_text()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim gate As New TaskCompletionSource(Of IReadOnlyList(Of FixtureOperation))(TaskCreationOptions.RunContinuationsAsynchronously)
                Dim spec As New ListSpec(Of FixtureOperation)(
                    "state-loading",
                    Function(r) r.Id,
                    Function(cancel) gate.Task) With {
                    .Columns = {New ListColumn(Of FixtureOperation)("name", "Name", Function(r) r.Name) With {.Required = True}}
                }
                Dim list As New KitList(spec, New FixtureSession(), Nothing, host)
                Dim win = ListTestHost.Show(list, 800, 400)
                Try
                    Dim refreshTask = list.RefreshAsync()
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.Equal("", list.StateMessageText)
                    Assert.Null(list.LoadingProgressBar)

                    ListTestHost.WaitFor(Task.Delay(220), win.Dispatcher)
                    Assert.Equal(host.Strings.Loading, list.StateMessageText)
                    Assert.NotNull(list.LoadingProgressBar)
                    Assert.True(list.LoadingProgressBar.IsIndeterminate)
                    Assert.Equal(Visibility.Visible, list.LoadingProgressBar.Visibility)

                    gate.SetResult(ListFixtures.Rows(2))
                    ListTestHost.WaitFor(refreshTask, win.Dispatcher)
                    Assert.Equal(ListLoadState.Ready, list.Core.State)
                    Assert.Equal("", list.StateMessageText)
                    Assert.Null(list.LoadingProgressBar)
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Empty_list_shows_empty_state_with_compact_height_and_working_command()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim data As New List(Of FixtureOperation)()
                Dim ran As New List(Of String)()
                Dim spec = ListFixtures.Operations(data, ran)
                spec.Filter = False
                Dim list As New KitList(spec, New FixtureSession(), Nothing, host) With {
                    .VerticalAlignment = VerticalAlignment.Top
                }
                Dim win = ListTestHost.Show(list, 800, 600)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    win.UpdateLayout()

                    Assert.Equal(ListLoadState.Empty, list.Core.State)
                    Assert.NotNull(list.EmptyStateControl)
                    Assert.Equal("Операций пока нет.", list.EmptyStateControl.State.Text)
                    Assert.True(list.ActualHeight < (3.0 * host.Metrics().RowHeight) + 120.0,
                                $"Empty list height too tall: {list.ActualHeight}")

                    Dim btn = list.EmptyStateControl.FindActionButton()
                    Assert.NotNull(btn)
                    btn.RaiseEvent(New RoutedEventArgs(ButtonBase.ClickEvent))
                    ListTestHost.Pump(win.Dispatcher)
                    Assert.Contains("create", ran)
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Failed_refresh_keeps_rows_shows_strip_and_retry_clears_it()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim data = ListFixtures.Rows(100)
                Dim shouldFail As Boolean = False
                Dim spec As New ListSpec(Of FixtureOperation)(
                    "state-failed",
                    Function(r) r.Id,
                    Function(cancel)
                        If shouldFail Then Throw New InvalidOperationException("network down")
                        Return Task.FromResult(Of IReadOnlyList(Of FixtureOperation))(data.ToArray())
                    End Function) With {
                    .Columns = {New ListColumn(Of FixtureOperation)("name", "Name", Function(r) r.Name) With {.Required = True}}
                }
                Dim list As New KitList(spec, New FixtureSession(), Nothing, host)
                Dim win = ListTestHost.Show(list, 800, 400)
                Try
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    Assert.Equal(100, list.Core.Rows.Count)

                    shouldFail = True
                    ListTestHost.WaitFor(list.RefreshAsync(), win.Dispatcher)
                    Assert.Equal(ListLoadState.Failed, list.Core.State)
                    Assert.Equal(100, list.Core.Rows.Count)
                    Assert.NotNull(list.FailedStripControl)
                    Assert.Equal(Visibility.Visible, list.FailedStripControl.Visibility)

                    shouldFail = False
                    Dim retryBtn = KitListBox.FindVisualChild(Of Button)(list.FailedStripControl)
                    Assert.NotNull(retryBtn)
                    retryBtn.RaiseEvent(New RoutedEventArgs(ButtonBase.ClickEvent))
                    ListTestHost.WaitFor(Task.Delay(150), win.Dispatcher)
                    Assert.Equal(ListLoadState.Ready, list.Core.State)
                    Assert.Null(list.FailedStripControl)
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

End Class
