Imports System.Collections.ObjectModel
Imports System.Globalization
Imports System.Threading
Imports System.Threading.Tasks

Namespace Lists

    Friend Enum ListLoadState
        Loading = 0
        Ready = 1
        Empty = 2
        NoMatch = 3
        Failed = 4
    End Enum

    Friend NotInheritable Class ListCore

        Private ReadOnly _source As IListSource
        Private ReadOnly _culture As Func(Of CultureInfo)
        Private ReadOnly _rows As New ObservableCollection(Of KitRow)()
        Private ReadOnly _query As New ListQuery()
        Private ReadOnly _gate As New Object()

        Private _loaded As List(Of KitRow) = New List(Of KitRow)()
        Private _byKey As Dictionary(Of String, KitRow) = New Dictionary(Of String, KitRow)(StringComparer.Ordinal)
        Private _state As ListLoadState = ListLoadState.Loading
        Private _wasStateForced As Boolean
        Private _hasLoadedOnce As Boolean
        Private _matchedCount As Integer
        Private _lastCounts As SyncCounts

        Private _runningTask As Task
        Private _again As Boolean
        Private _waitingTcs As TaskCompletionSource(Of Boolean)
        Private _activeCancel As CancellationToken
        Private _waitingCancel As CancellationToken
        Private ReadOnly _uiFallback As SynchronizationContext

        Friend Sub New(source As IListSource, culture As Func(Of CultureInfo))
            If source Is Nothing Then Throw New ArgumentNullException(NameOf(source))
            _source = source
            _uiFallback = If(SynchronizationContext.Current, LazyValues.DispatcherContextOrNothing())
            _culture = If(culture, Function() CultureInfo.CurrentUICulture)
            _query.SortColumn = source.Spec.DefaultSort
            _query.SortDescending = source.Spec.DefaultSortDescending
            _query.Facets = New Dictionary(Of String, String)(StringComparer.Ordinal)
            _query.CollapsedGroups = New HashSet(Of String)(StringComparer.Ordinal)
        End Sub

        Friend ReadOnly Property Source As IListSource
            Get
                Return _source
            End Get
        End Property

        Friend ReadOnly Property Rows As ObservableCollection(Of KitRow)
            Get
                Return _rows
            End Get
        End Property

        Friend ReadOnly Property Query As ListQuery
            Get
                Return _query
            End Get
        End Property

        Friend ReadOnly Property State As ListLoadState
            Get
                Return _state
            End Get
        End Property

        Friend ReadOnly Property WasStateForced As Boolean
            Get
                Return _wasStateForced
            End Get
        End Property

        Friend ReadOnly Property LoadedCount As Integer
            Get
                Return _loaded.Count
            End Get
        End Property

        Friend ReadOnly Property MatchedCount As Integer
            Get
                Return _matchedCount
            End Get
        End Property

        Friend ReadOnly Property LastCounts As SyncCounts
            Get
                Return _lastCounts
            End Get
        End Property

        Friend Event StateChanged As EventHandler
        Friend Event RowsChanging As EventHandler
        Friend Event RowsChanged As EventHandler

        ''' <summary>One Load in flight and at most one waiting: a call while one runs marks "again" and returns
        ''' the task of the run that will see the newest data.</summary>
        Friend Function RefreshAsync(cancel As CancellationToken) As Task
            Dim uiContext As SynchronizationContext = If(SynchronizationContext.Current, _uiFallback)
            SyncLock _gate
                If _runningTask IsNot Nothing Then
                    _again = True
                    _waitingCancel = cancel
                    If _waitingTcs Is Nothing Then
                        _waitingTcs = New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
                    End If
                    Return _waitingTcs.Task
                End If
                _activeCancel = cancel
                _runningTask = RunLoopAsync(uiContext)
                Return _runningTask
            End SyncLock
        End Function

        Friend Sub Reproject()
            Dim matched As Integer = 0
            Dim projected = ListOrder.Project(_source, _loaded, _query, SafeCulture(), matched)
            _matchedCount = matched
            ApplyProjected(projected, 0)
            If _hasLoadedOnce Then
                SetState(ComputeReadyState())
            End If
        End Sub

        Friend Sub ForceState(state As ListLoadState)
            If state = ListLoadState.Empty Then
                _loaded.Clear()
                _byKey.Clear()
                _matchedCount = 0
                If _rows.Count > 0 Then
                    RaiseEvent RowsChanging(Me, EventArgs.Empty)
                    _rows.Clear()
                    RaiseEvent RowsChanged(Me, EventArgs.Empty)
                End If
            End If
            _state = state
            _wasStateForced = True
            RaiseEvent StateChanged(Me, EventArgs.Empty)
        End Sub

        ''' <summary>Repeats loaded rows to targetCount for the probe state rows:&lt;n&gt; (spec 04 4.0.8).</summary>
        Friend Sub RepeatRowsForProbe(targetCount As Integer)
            If targetCount <= 0 OrElse _loaded.Count = 0 Then Return
            Dim seed = _loaded.ToArray()
            Dim nextLoaded As New List(Of KitRow)(targetCount)
            Dim nextMap As New Dictionary(Of String, KitRow)(targetCount, StringComparer.Ordinal)
            For i As Integer = 0 To targetCount - 1
                Dim src = seed(i Mod seed.Length)
                Dim key As String = If(i < seed.Length, src.Key, src.Key & "#" & i.ToString(CultureInfo.InvariantCulture))
                Dim row As KitRow = If(i < seed.Length, src,
                    New KitRow(key, src.Cells, src.Tone, src.IsChecked, src.Source))
                nextLoaded.Add(row)
                nextMap(key) = row
            Next
            _loaded = nextLoaded
            _byKey = nextMap
            _hasLoadedOnce = True
            Reproject()
        End Sub

        Private Async Function RunLoopAsync(uiContext As SynchronizationContext) As Task
            Dim currentCancel As CancellationToken
            Dim currentWaiter As TaskCompletionSource(Of Boolean) = Nothing
            Dim finished As Boolean = False

            SyncLock _gate
                currentCancel = _activeCancel
            End SyncLock

            Try
                While True
                    Dim loadFailed As Boolean = False
                    Try
                        Await ExecuteOneLoadAsync(currentCancel, uiContext).ConfigureAwait(False)
                    Catch ex As Exception
                        Diagnostics.Trace.TraceError("List {0}: apply failed: {1}: {2}", _source.Spec.Id, ex.GetType().Name, ex.Message)
                        loadFailed = True
                    Finally
                        If currentWaiter IsNot Nothing Then
                            currentWaiter.TrySetResult(True)
                        End If
                    End Try

                    If loadFailed Then
                        Try
                            Await RunOnUiAsync(uiContext, Sub()
                                                              _hasLoadedOnce = True
                                                              SetState(ListLoadState.Failed)
                                                          End Sub).ConfigureAwait(False)
                        Catch ex As Exception
                            Diagnostics.Trace.TraceError("List {0}: Failed state not applied: {1}", _source.Spec.Id, ex.Message)
                        End Try
                    End If

                    SyncLock _gate
                        If _again Then
                            _again = False
                            currentCancel = _waitingCancel
                            currentWaiter = _waitingTcs
                            _waitingTcs = Nothing
                        Else
                            _runningTask = Nothing
                            finished = True
                            Return
                        End If
                    End SyncLock
                End While
            Finally
                ' Whatever escaped above, the next RefreshAsync must be able to start and no waiter may hang.
                If Not finished Then
                    SyncLock _gate
                        _runningTask = Nothing
                        _again = False
                        If _waitingTcs IsNot Nothing Then
                            _waitingTcs.TrySetResult(True)
                            _waitingTcs = Nothing
                        End If
                    End SyncLock
                End If
            End Try
        End Function

        Private Async Function ExecuteOneLoadAsync(cancel As CancellationToken, uiContext As SynchronizationContext) As Task
            Dim fresh As IReadOnlyList(Of KitRow) = Nothing
            Dim failed As Boolean = False

            Try
                fresh = Await _source.LoadAsync(cancel).ConfigureAwait(False)
            Catch ex As OperationCanceledException When cancel.IsCancellationRequested
                Return
            Catch ex As Exception
                Diagnostics.Trace.TraceError("List {0}: {1}: {2}", _source.Spec.Id, ex.GetType().Name, ex.Message)
                failed = True
            End Try

            If failed Then
                Await RunOnUiAsync(uiContext, Sub()
                                                  _hasLoadedOnce = True
                                                  SetState(ListLoadState.Failed)
                                              End Sub).ConfigureAwait(False)
                Return
            End If

            Dim freshList = If(fresh, Array.Empty(Of KitRow)())
            Await RunOnUiAsync(uiContext, Sub() ApplyLoadedRows(freshList)).ConfigureAwait(False)
        End Function

        Private Sub ApplyLoadedRows(fresh As IReadOnlyList(Of KitRow))
            Dim nextLoaded As New List(Of KitRow)(fresh.Count)
            Dim nextByKey As New Dictionary(Of String, KitRow)(fresh.Count, StringComparer.Ordinal)
            Dim changed As Integer = 0

            For Each item As KitRow In fresh
                Dim existing As KitRow = Nothing
                If _byKey.TryGetValue(item.Key, existing) Then
                    Dim same As Boolean = _source.SameRow(existing, item)
                    If same AndAlso Object.ReferenceEquals(existing.Source, item.Source) Then
                        same = SameRowContent(existing, item)
                    End If
                    If Not same Then
                        existing.CopyFrom(item)
                        changed += 1
                    End If
                    nextLoaded.Add(existing)
                    nextByKey(existing.Key) = existing
                Else
                    nextLoaded.Add(item)
                    nextByKey(item.Key) = item
                End If
            Next

            _loaded = nextLoaded
            _byKey = nextByKey
            _hasLoadedOnce = True

            Dim matched As Integer = 0
            Dim projected = ListOrder.Project(_source, _loaded, _query, SafeCulture(), matched)
            _matchedCount = matched
            ApplyProjected(projected, changed)
            SetState(ComputeReadyState())
        End Sub

        Private Sub ApplyProjected(projected As List(Of KitRow), inPlaceChanged As Integer)
            If inPlaceChanged = 0 AndAlso SameSequence(_rows, projected) Then
                _lastCounts = New SyncCounts()
                Return
            End If

            RaiseEvent RowsChanging(Me, EventArgs.Empty)
            Dim counts = KeyedSync.Apply(_rows, projected,
                                         Function(r) r.Key,
                                         Function(a, b) SameRenderedRow(a, b))
            counts.Changed += inPlaceChanged
            _lastCounts = counts
            If counts.Added + counts.Removed + counts.Moved + counts.Changed > 0 Then
                RaiseEvent RowsChanged(Me, EventArgs.Empty)
            End If
        End Sub

        Private Shared Function SameSequence(current As ObservableCollection(Of KitRow), projected As List(Of KitRow)) As Boolean
            If current.Count <> projected.Count Then Return False
            For i As Integer = 0 To current.Count - 1
                If Not SameRenderedRow(current(i), projected(i)) Then Return False
            Next
            Return True
        End Function

        Private Shared Function SameRowContent(a As KitRow, b As KitRow) As Boolean
            If a.Tone <> b.Tone OrElse Not Nullable.Equals(a.IsChecked, b.IsChecked) Then Return False
            If a.Cells.Count <> b.Cells.Count Then Return False
            For i As Integer = 0 To a.Cells.Count - 1
                Dim ca = a.Cells(i)
                Dim cb = b.Cells(i)
                If Not String.Equals(ca.Text, cb.Text, StringComparison.Ordinal) OrElse
                   Not String.Equals(ca.Secondary, cb.Secondary, StringComparison.Ordinal) OrElse
                   Not String.Equals(ca.Glyph, cb.Glyph, StringComparison.Ordinal) OrElse
                   ca.Tone <> cb.Tone Then
                    Return False
                End If
            Next
            Return True
        End Function

        Private Shared Function SameRenderedRow(a As KitRow, b As KitRow) As Boolean
            If Object.ReferenceEquals(a, b) Then Return True
            If a Is Nothing OrElse b Is Nothing Then Return False
            If a.IsGroup AndAlso b.IsGroup Then
                Return String.Equals(a.Key, b.Key, StringComparison.Ordinal) AndAlso
                       String.Equals(a.GroupCaption, b.GroupCaption, StringComparison.Ordinal) AndAlso
                       a.GroupCount = b.GroupCount AndAlso
                       a.IsCollapsed = b.IsCollapsed AndAlso
                       Nullable.Equals(a.IsChecked, b.IsChecked)
            End If
            Return False
        End Function

        Private Function ComputeReadyState() As ListLoadState
            If _loaded.Count = 0 Then Return ListLoadState.Empty
            If _matchedCount = 0 Then Return ListLoadState.NoMatch
            Return ListLoadState.Ready
        End Function

        Private Sub SetState(nextState As ListLoadState)
            If _state = nextState AndAlso Not _wasStateForced Then Return
            _state = nextState
            _wasStateForced = False
            RaiseEvent StateChanged(Me, EventArgs.Empty)
        End Sub

        Private Function SafeCulture() As CultureInfo
            Dim c = _culture.Invoke()
            Return If(c, CultureInfo.CurrentUICulture)
        End Function

        Private Shared Function RunOnUiAsync(uiContext As SynchronizationContext, action As Action) As Task
            If uiContext Is Nothing OrElse Object.ReferenceEquals(SynchronizationContext.Current, uiContext) Then
                action.Invoke()
                Return Task.CompletedTask
            End If
            Dim tcs As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
            uiContext.Post(Sub(unused)
                               Try
                                   action.Invoke()
                                   tcs.TrySetResult(True)
                               Catch ex As Exception
                                   tcs.TrySetException(ex)
                               End Try
                           End Sub, Nothing)
            Return tcs.Task
        End Function

    End Class

End Namespace
