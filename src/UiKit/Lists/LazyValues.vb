Imports System.Threading
Imports System.Threading.Tasks

Namespace Lists

    ''' <summary>Loads LazyText cells when rows enter view, with at most four concurrent requests,
    ''' cancellation on recycle, and a per-load cache.</summary>
    Friend NotInheritable Class LazyValues

        Private Const MaxConcurrency As Integer = 4

        Private NotInheritable Class WorkItem
            Friend ReadOnly CacheKey As String
            Friend ReadOnly Row As KitRow
            Friend ReadOnly ColumnId As String
            Friend ReadOnly Cts As CancellationTokenSource

            Friend Sub New(cacheKey As String, row As KitRow, columnId As String)
                Me.CacheKey = cacheKey
                Me.Row = row
                Me.ColumnId = columnId
                Me.Cts = New CancellationTokenSource()
            End Sub
        End Class

        Private ReadOnly _source As IListSource
        Private ReadOnly _uiContext As SynchronizationContext
        Private ReadOnly _gate As New Object()
        Private ReadOnly _cache As New Dictionary(Of String, String)(StringComparer.Ordinal)
        Private ReadOnly _inFlight As New Dictionary(Of String, WorkItem)(StringComparer.Ordinal)
        Private ReadOnly _pending As New Queue(Of WorkItem)()
        Private _runningCount As Integer
        Private _generation As Integer

        Friend Sub New(source As IListSource, Optional uiContext As SynchronizationContext = Nothing)
            If source Is Nothing Then Throw New ArgumentNullException(NameOf(source))
            _source = source
            _uiContext = If(uiContext, If(SynchronizationContext.Current, DispatcherContextOrNothing()))
        End Sub

        ''' <summary>Context of the current thread's WPF dispatcher when it already has one (a UI thread before its
        ''' first dispatcher operation has no SynchronizationContext yet); Nothing on a plain thread, so a non-UI
        ''' caller keeps running inline instead of posting to a dispatcher nobody pumps.</summary>
        Friend Shared Function DispatcherContextOrNothing() As SynchronizationContext
            Dim dispatcher = System.Windows.Threading.Dispatcher.FromThread(Thread.CurrentThread)
            If dispatcher Is Nothing Then Return Nothing
            Return New System.Windows.Threading.DispatcherSynchronizationContext(dispatcher)
        End Function

        Friend Sub Request(row As KitRow, columnId As String)
            If row Is Nothing OrElse row.IsGroup OrElse String.IsNullOrEmpty(columnId) Then Return
            Dim key As String = MakeKey(row.Key, columnId)
            Dim cached As String = Nothing
            Dim item As WorkItem = Nothing

            SyncLock _gate
                If _cache.TryGetValue(key, cached) Then
                    ApplyText(row, columnId, cached)
                    Return
                End If
                If _inFlight.ContainsKey(key) Then Return
                item = New WorkItem(key, row, columnId)
                _inFlight(key) = item
                _pending.Enqueue(item)
            End SyncLock

            PumpQueue()
        End Sub

        Friend Sub Release(row As KitRow)
            If row Is Nothing Then Return
            Dim prefix As String = row.Key & "|"
            Dim toCancel As New List(Of WorkItem)()

            SyncLock _gate
                For Each kv As KeyValuePair(Of String, WorkItem) In _inFlight
                    If kv.Key.StartsWith(prefix, StringComparison.Ordinal) Then
                        toCancel.Add(kv.Value)
                    End If
                Next
                For Each item As WorkItem In toCancel
                    _inFlight.Remove(item.CacheKey)
                Next
            End SyncLock

            For Each item As WorkItem In toCancel
                Try
                    item.Cts.Cancel()
                    item.Cts.Dispose()
                Catch
                End Try
            Next
        End Sub

        Friend Sub Clear()
            Dim toCancel As List(Of WorkItem)
            SyncLock _gate
                _generation += 1
                _cache.Clear()
                _pending.Clear()
                toCancel = _inFlight.Values.ToList()
                _inFlight.Clear()
            End SyncLock

            For Each item As WorkItem In toCancel
                Try
                    item.Cts.Cancel()
                    item.Cts.Dispose()
                Catch
                End Try
            Next
        End Sub

        Private Sub PumpQueue()
            While True
                Dim nextItem As WorkItem = Nothing
                Dim gen As Integer = 0

                SyncLock _gate
                    If _runningCount >= MaxConcurrency Then Return
                    While _pending.Count > 0
                        Dim candidate = _pending.Dequeue()
                        If _inFlight.ContainsKey(candidate.CacheKey) AndAlso Not candidate.Cts.IsCancellationRequested Then
                            nextItem = candidate
                            Exit While
                        End If
                    End While
                    If nextItem Is Nothing Then Return
                    _runningCount += 1
                    gen = _generation
                End SyncLock

                Dim unused = RunItemAsync(nextItem, gen)
            End While
        End Sub

        Private Async Function RunItemAsync(item As WorkItem, generation As Integer) As Task
            Dim value As String = Nothing
            Dim succeeded As Boolean = False
            Try
                value = Await _source.LazyTextAsync(item.Row, item.ColumnId, item.Cts.Token).ConfigureAwait(False)
                succeeded = Not item.Cts.IsCancellationRequested
            Catch ex As OperationCanceledException
                succeeded = False
            Catch ex As Exception
                System.Diagnostics.Trace.TraceError("LazyValues {0}/{1}: {2}", _source.Spec.Id, item.ColumnId, ex.GetType().Name)
                succeeded = False
            Finally
                SyncLock _gate
                    _runningCount = Math.Max(0, _runningCount - 1)
                    Dim cur As WorkItem = Nothing
                    If _inFlight.TryGetValue(item.CacheKey, cur) AndAlso Object.ReferenceEquals(cur, item) Then
                        _inFlight.Remove(item.CacheKey)
                    End If
                    If succeeded AndAlso generation = _generation AndAlso value IsNot Nothing Then
                        _cache(item.CacheKey) = value
                    End If
                End SyncLock
                Try
                    item.Cts.Dispose()
                Catch
                End Try
            End Try

            If succeeded AndAlso value IsNot Nothing Then
                Dim stillSameGen As Boolean
                SyncLock _gate
                    stillSameGen = (generation = _generation)
                End SyncLock
                If stillSameGen Then
                    ApplyText(item.Row, item.ColumnId, value)
                End If
            End If

            PumpQueue()
        End Function

        Private Sub ApplyText(row As KitRow, columnId As String, text As String)
            Dim apply As Action =
                Sub()
                    Dim cell = row.Cell(columnId)
                    If cell IsNot Nothing Then cell.SetText(text)
                End Sub
            If _uiContext Is Nothing OrElse Object.ReferenceEquals(SynchronizationContext.Current, _uiContext) Then
                apply()
            Else
                _uiContext.Post(Sub(unused) apply(), Nothing)
            End If
        End Sub

        Private Shared Function MakeKey(rowKey As String, columnId As String) As String
            Return rowKey & "|" & columnId
        End Function

    End Class

End Namespace
