Option Strict On

Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Lists
Imports Sza.UiKit.Model
Imports Xunit

<Trait("Kind", "UiKit")>
Public NotInheritable Class LazyValuesFacts

    <Fact>
    Public Async Function Caps_concurrency_at_four_cancels_on_release_and_clears_cache() As Task
        Dim active As Integer = 0
        Dim maxObserved As Integer = 0
        Dim cancelledCount As Integer = 0
        Dim callCount As Integer = 0
        Dim gates As New List(Of TaskCompletionSource(Of String))()
        Dim gateLock As New Object()

        Dim data = ListFixtures.Rows(10)
        Dim spec As New ListSpec(Of FixtureOperation)(
            "lazy-test",
            Function(r) r.Id,
            Function(c) Task.FromResult(Of IReadOnlyList(Of FixtureOperation))(data.ToArray())) With {
            .Columns = {
                New ListColumn(Of FixtureOperation)("name", "Name", Function(r) r.Name) With {
                    .Required = True,
                    .LazyText = Async Function(row, cancel)
                                    Interlocked.Increment(callCount)
                                    Dim cur = Interlocked.Increment(active)
                                    While True
                                        Dim prev = Volatile.Read(maxObserved)
                                        If cur <= prev OrElse Interlocked.CompareExchange(maxObserved, cur, prev) = prev Then Exit While
                                    End While
                                    Dim tcs As New TaskCompletionSource(Of String)(TaskCreationOptions.RunContinuationsAsynchronously)
                                    SyncLock gateLock
                                        gates.Add(tcs)
                                    End SyncLock
                                    Using cancel.Register(Sub()
                                                              Interlocked.Increment(cancelledCount)
                                                              tcs.TrySetCanceled(cancel)
                                                          End Sub)
                                        Try
                                            Return Await tcs.Task
                                        Finally
                                            Interlocked.Decrement(active)
                                        End Try
                                    End Using
                                End Function
                }
            }
        }

        Dim source = spec.CreateSource()
        Dim rows = Await source.LoadAsync(CancellationToken.None)
        Dim lazy As New LazyValues(source)

        For i As Integer = 0 To 7
            lazy.Request(rows(i), "name")
        Next
        Await Task.Delay(50)

        Assert.True(maxObserved <= 4, $"Observed {maxObserved} concurrent requests (> 4)")
        Assert.Equal(4, Volatile.Read(active))

        ' Release first row -> cancels its in-flight request
        lazy.Release(rows(0))
        Await Task.Delay(50)
        Assert.True(Volatile.Read(cancelledCount) >= 1)

        ' Complete all gates
        For stepIdx As Integer = 0 To 5
            Dim snapshot As List(Of TaskCompletionSource(Of String))
            SyncLock gateLock
                snapshot = gates.ToList()
            End SyncLock
            For Each g As TaskCompletionSource(Of String) In snapshot
                g.TrySetResult("resolved")
            Next
            Await Task.Delay(30)
        Next

        Assert.Equal("resolved", rows(1).Cell("name").Text)

        Dim beforeCachedCall As Integer = Volatile.Read(callCount)
        lazy.Request(rows(1), "name")
        Assert.Equal(beforeCachedCall, Volatile.Read(callCount))

        ' Clear drops cache so requesting again invokes LazyText
        lazy.Clear()
        lazy.Request(rows(1), "name")
        Await Task.Delay(40)
        Assert.True(Volatile.Read(callCount) > beforeCachedCall)
        lazy.Clear()
    End Function

End Class
