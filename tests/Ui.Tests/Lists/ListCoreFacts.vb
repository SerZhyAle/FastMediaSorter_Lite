Option Strict On

Imports System.Globalization
Imports System.Threading
Imports System.Threading.Tasks
Imports Fms.UiKit.Lists
Imports Fms.UiKit.Model
Imports Xunit

<Trait("Kind", "UiKit")>
Public NotInheritable Class ListCoreFacts

    <Fact>
    Public Async Function Two_refreshes_during_active_load_trigger_exactly_one_rerun() As Task
        Dim loadCount As Integer = 0
        Dim gate As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
        Dim spec As New ListSpec(Of FixtureOperation)(
            "core-coalesce",
            Function(r) r.Id,
            Async Function(cancel)
                Dim n As Integer = Interlocked.Increment(loadCount)
                If n = 1 Then Await gate.Task
                Return ListFixtures.Rows(n)
            End Function) With {
            .Columns = {New ListColumn(Of FixtureOperation)("name", "Name", Function(r) r.Name) With {.Required = True}}
        }

        Dim core As New ListCore(spec.CreateSource(), Function() CultureInfo.InvariantCulture)
        Dim first = core.RefreshAsync(CancellationToken.None)
        Dim second = core.RefreshAsync(CancellationToken.None)
        Dim third = core.RefreshAsync(CancellationToken.None)

        gate.SetResult(True)
        Await Task.WhenAll(first, second, third)

        Assert.Equal(2, loadCount)
        Assert.Equal(2, core.LoadedCount)
        Assert.Equal(ListLoadState.Ready, core.State)
    End Function

    <Fact>
    Public Async Function Unchanged_refresh_leaves_counts_zero_and_raises_no_rows_changed() As Task
        Dim data = ListFixtures.Rows(5)
        Dim ran As New List(Of String)()
        Dim spec = ListFixtures.Operations(data, ran)
        Dim core As New ListCore(spec.CreateSource(), Function() CultureInfo.InvariantCulture)

        Await core.RefreshAsync(CancellationToken.None)
        Assert.Equal(5, core.Rows.Count)

        Dim raised As Integer = 0
        AddHandler core.RowsChanged, Sub(s, e) raised += 1

        Await core.RefreshAsync(CancellationToken.None)

        Assert.Equal(0, raised)
        Assert.Equal(0, core.LastCounts.Added)
        Assert.Equal(0, core.LastCounts.Removed)
        Assert.Equal(0, core.LastCounts.Moved)
        Assert.Equal(0, core.LastCounts.Changed)
    End Function

    <Fact>
    Public Async Function Throwing_load_sets_failed_and_keeps_existing_rows() As Task
        Dim shouldFail As Boolean = False
        Dim data = ListFixtures.Rows(4)
        Dim spec As New ListSpec(Of FixtureOperation)(
            "core-fail",
            Function(r) r.Id,
            Function(cancel)
                If shouldFail Then Throw New InvalidOperationException("boom")
                Return Task.FromResult(Of IReadOnlyList(Of FixtureOperation))(data.ToArray())
            End Function) With {
            .Columns = {New ListColumn(Of FixtureOperation)("name", "Name", Function(r) r.Name) With {.Required = True}}
        }

        Dim core As New ListCore(spec.CreateSource(), Function() CultureInfo.InvariantCulture)
        Await core.RefreshAsync(CancellationToken.None)
        Assert.Equal(4, core.Rows.Count)

        shouldFail = True
        Await core.RefreshAsync(CancellationToken.None)

        Assert.Equal(ListLoadState.Failed, core.State)
        Assert.Equal(4, core.Rows.Count)
    End Function

    <Fact>
    Public Async Function Failed_load_then_successful_refresh_completes_and_recovers() As Task
        Dim shouldFail As Boolean = True
        Dim data = ListFixtures.Rows(3)
        Dim spec As New ListSpec(Of FixtureOperation)(
            "core-recover",
            Function(r) r.Id,
            Function(cancel)
                If shouldFail Then Throw New InvalidOperationException("boom")
                Return Task.FromResult(Of IReadOnlyList(Of FixtureOperation))(data.ToArray())
            End Function) With {
            .Columns = {New ListColumn(Of FixtureOperation)("name", "Name", Function(r) r.Name) With {.Required = True}}
        }

        Dim core As New ListCore(spec.CreateSource(), Function() CultureInfo.InvariantCulture)
        Await core.RefreshAsync(CancellationToken.None)
        Assert.Equal(ListLoadState.Failed, core.State)

        shouldFail = False
        Dim retry = core.RefreshAsync(CancellationToken.None)
        Dim finished = Await Task.WhenAny(retry, Task.Delay(TimeSpan.FromSeconds(5)))
        Assert.Same(retry, finished)
        Await retry

        Assert.Equal(ListLoadState.Ready, core.State)
        Assert.Equal(3, core.Rows.Count)
    End Function

    <Fact>
    Public Async Function Empty_load_sets_empty_state() As Task
        Dim spec As New ListSpec(Of FixtureOperation)(
            "core-empty",
            Function(r) r.Id,
            Function(cancel) Task.FromResult(Of IReadOnlyList(Of FixtureOperation))(Array.Empty(Of FixtureOperation)())) With {
            .Columns = {New ListColumn(Of FixtureOperation)("name", "Name", Function(r) r.Name) With {.Required = True}}
        }

        Dim core As New ListCore(spec.CreateSource(), Function() CultureInfo.InvariantCulture)
        Await core.RefreshAsync(CancellationToken.None)

        Assert.Equal(ListLoadState.Empty, core.State)
        Assert.Empty(core.Rows)
    End Function

    <Fact>
    Public Sub ForceState_Loading_raises_StateChanged()
        Dim spec As New ListSpec(Of FixtureOperation)(
            "core-force",
            Function(r) r.Id,
            Function(cancel) Task.FromResult(Of IReadOnlyList(Of FixtureOperation))(Array.Empty(Of FixtureOperation)())) With {
            .Columns = {New ListColumn(Of FixtureOperation)("name", "Name", Function(r) r.Name) With {.Required = True}}
        }

        Dim core As New ListCore(spec.CreateSource(), Function() CultureInfo.InvariantCulture)
        Dim raised As Integer = 0
        AddHandler core.StateChanged, Sub(s, e) raised += 1

        core.ForceState(ListLoadState.Loading)

        Assert.Equal(ListLoadState.Loading, core.State)
        Assert.Equal(1, raised)
    End Sub

End Class
