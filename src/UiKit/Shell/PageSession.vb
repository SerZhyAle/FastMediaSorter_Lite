Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Interop
Imports System.Windows.Threading
Imports Fms.UiKit.Host
Imports Fms.UiKit.Model

Namespace Shell

    Friend NotInheritable Class PageSession
        Implements IPageSession

        Private ReadOnly _window As KitWindow
        Private ReadOnly _host As IKitHost
        Private ReadOnly _cts As New CancellationTokenSource()
        Private ReadOnly _noticeTimer As DispatcherTimer
        Private ReadOnly _runLock As New SemaphoreSlim(1, 1)
        Private _notice As StatusLine
        Private _pageStatus As StatusLine
        Private _running As StatusLine
        Private _runningDetail As String
        Private _noticeLife As TimeSpan = TimeSpan.FromSeconds(6)

        Friend Sub New(window As KitWindow, host As IKitHost)
            If window Is Nothing Then Throw New ArgumentNullException(NameOf(window))
            If host Is Nothing Then Throw New ArgumentNullException(NameOf(host))
            _window = window
            _host = host
            _noticeTimer = New DispatcherTimer With {.Interval = _noticeLife}
            AddHandler _noticeTimer.Tick, AddressOf OnNoticeTimerTick
        End Sub

        Friend Property NoticeLife As TimeSpan
            Get
                Return _noticeLife
            End Get
            Set(value As TimeSpan)
                _noticeLife = If(value < TimeSpan.Zero, TimeSpan.Zero, value)
                _noticeTimer.Interval = _noticeLife
            End Set
        End Property

        Friend ReadOnly Property Notice As StatusLine
            Get
                Return _notice
            End Get
        End Property

        Friend ReadOnly Property PageStatus As StatusLine
            Get
                Return _pageStatus
            End Get
        End Property

        Friend ReadOnly Property Running As StatusLine
            Get
                Return _running
            End Get
        End Property

        Friend ReadOnly Property RunningDetail As String
            Get
                Return _runningDetail
            End Get
        End Property

        Friend Event StatusChanged As EventHandler

        Friend Function NewContext() As CommandContext
            Return New CommandContext(Nothing, Nothing, Me)
        End Function

        Friend Sub Close()
            _noticeTimer.Stop()
            If Not _cts.IsCancellationRequested Then
                Try
                    _cts.Cancel()
                Catch
                End Try
            End If
        End Sub

        Public ReadOnly Property OwnerHandle As IntPtr Implements IPageSession.OwnerHandle
            Get
                Return New WindowInteropHelper(_window).Handle
            End Get
        End Property

        Public ReadOnly Property Cancel As CancellationToken Implements IPageSession.Cancel
            Get
                Return _cts.Token
            End Get
        End Property

        Public Async Function RefreshAsync() As Task Implements IPageSession.RefreshAsync
            If _window.Pages IsNot Nothing AndAlso _window.Pages.CurrentBody IsNot Nothing Then
                Await _window.Pages.CurrentBody.RefreshInPlace()
            End If
            _window.RebuildRail()
            _window.RefreshStatus()
        End Function

        Public Sub Notify(text As String, Optional tone As Tone = Tone.Neutral) Implements IPageSession.Notify
            Dim apply As Action =
                Sub()
                    _noticeTimer.Stop()
                    If String.IsNullOrEmpty(text) Then
                        _notice = Nothing
                    Else
                        _notice = New StatusLine With {.Text = text, .Tone = tone}
                        _noticeTimer.Interval = _noticeLife
                        _noticeTimer.Start()
                    End If
                    RaiseEvent StatusChanged(Me, EventArgs.Empty)
                End Sub
            If _window.Dispatcher.CheckAccess() Then
                apply()
            Else
                _window.Dispatcher.BeginInvoke(apply)
            End If
        End Sub

        Public Sub Navigate(pageId As String, Optional rowId As String = Nothing) Implements IPageSession.Navigate
            _window.UserNavigate(pageId, rowId)
        End Sub

        Public Sub OpenWindow(windowId As String, Optional pageId As String = Nothing) Implements IPageSession.OpenWindow
            Dim cat As KitCatalog = KitApp.Catalog
            If cat Is Nothing Then Return
            Dim spec As WindowSpec = cat.Find(windowId)
            If spec Is Nothing Then Return
            KitApp.OpenWindow(spec, _window.OwnerHandle, pageId)
        End Sub

        Public Function ShowAsync(dialog As DialogSpec) As Task(Of DialogOutcome) Implements IPageSession.ShowAsync
            Return Global.Fms.UiKit.Dialogs.KitDialogs.ShowAsync(_window, dialog)
        End Function

        Public Function RunAsync(job As ProgressDialog) As Task(Of DialogOutcome) Implements IPageSession.RunAsync
            Return Global.Fms.UiKit.Dialogs.KitDialogs.ShowAsync(_window, job)
        End Function

        Public Sub CloseWindow(Optional result As Object = Nothing) Implements IPageSession.CloseWindow
            _window.ModalResult = result
            _window.Close()
        End Sub

        Public Async Function RunInStatusAsync(caption As String,
                                               work As Func(Of IProgressSink, CancellationToken, Task)) As Task Implements IPageSession.RunInStatusAsync
            If work Is Nothing Then Throw New ArgumentNullException(NameOf(work))

            Await _runLock.WaitAsync()
            Try
                Using linkedCts As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token)
                    Dim cancelCaption As String = If(_host.Strings IsNot Nothing, _host.Strings.Cancel, "Cancel")
                    Dim cancelCmd As New KitCommand("@cancel", cancelCaption,
                                                    Function(ctx)
                                                        Try
                                                            linkedCts.Cancel()
                                                        Catch
                                                        End Try
                                                        Return Task.CompletedTask
                                                    End Function)

                    _runningDetail = Nothing
                    _running = New StatusLine With {
                        .Text = If(caption, ""),
                        .Tone = Tone.Info,
                        .Fraction = -1.0,
                        .Command = cancelCmd
                    }
                    RaiseStatusChangedOnUi()

                    Dim sink As New StatusProgressSink(Me, _window.Dispatcher)
                    Try
                        Await work.Invoke(sink, linkedCts.Token)
                    Catch ex As OperationCanceledException
                        ' Swallowed per spec 02-H.
                    Finally
                        sink.Dispose()
                        _running = Nothing
                        _runningDetail = Nothing
                        RaiseStatusChangedOnUi()
                    End Try
                End Using
            Finally
                _runLock.Release()
            End Try
        End Function

        Public Sub SetTitleDetail(text As String) Implements IPageSession.SetTitleDetail
            _window.SetTitleDetail(text)
        End Sub

        Public Sub SetStatus(text As String, Optional tone As Tone = Tone.Neutral) Implements IPageSession.SetStatus
            Dim apply As Action =
                Sub()
                    If String.IsNullOrEmpty(text) Then
                        _pageStatus = Nothing
                    Else
                        _pageStatus = New StatusLine With {.Text = text, .Tone = tone}
                    End If
                    RaiseEvent StatusChanged(Me, EventArgs.Empty)
                End Sub
            If _window.Dispatcher.CheckAccess() Then
                apply()
            Else
                _window.Dispatcher.BeginInvoke(apply)
            End If
        End Sub

        Friend Sub ApplyProgress(fraction As Double?, detail As String)
            If _running Is Nothing Then Return
            _running.Fraction = If(fraction.HasValue, fraction.Value, -1.0)
            _runningDetail = If(String.IsNullOrEmpty(detail), Nothing, detail)
            RaiseEvent StatusChanged(Me, EventArgs.Empty)
        End Sub

        Private Sub RaiseStatusChangedOnUi()
            If _window.Dispatcher.CheckAccess() Then
                RaiseEvent StatusChanged(Me, EventArgs.Empty)
            Else
                _window.Dispatcher.BeginInvoke(New Action(Sub() RaiseEvent StatusChanged(Me, EventArgs.Empty)))
            End If
        End Sub

        Private Sub OnNoticeTimerTick(sender As Object, e As EventArgs)
            _noticeTimer.Stop()
            _notice = Nothing
            RaiseEvent StatusChanged(Me, EventArgs.Empty)
        End Sub

        Private NotInheritable Class StatusProgressSink
            Implements IProgressSink
            Implements IDisposable

            Private ReadOnly _session As PageSession
            Private ReadOnly _dispatcher As Dispatcher
            Private ReadOnly _sync As New Object()
            Private _lastTickMs As Long = -1000L
            Private _hasPending As Boolean
            Private _pendingFraction As Double?
            Private _pendingDetail As String
            Private _flushScheduled As Boolean
            Private _disposed As Boolean

            Public Sub New(session As PageSession, dispatcher As Dispatcher)
                _session = session
                _dispatcher = dispatcher
            End Sub

            Public Sub Stage(index As Integer) Implements IProgressSink.Stage
                ' Ignored in a status line per spec 02-H.
            End Sub

            Public Sub Committed() Implements IProgressSink.Committed
                ' Status-bar progress has no cancel button to disable.
            End Sub

            Public Sub Report(fraction As Double?, detail As String) Implements IProgressSink.Report
                Dim shouldDispatchNow As Boolean = False
                Dim shouldScheduleDelayed As Boolean = False

                SyncLock _sync
                    If _disposed Then Return
                    _pendingFraction = fraction
                    _pendingDetail = detail
                    _hasPending = True

                    Dim nowMs As Long = Environment.TickCount64
                    If nowMs - _lastTickMs >= 100L Then
                        _lastTickMs = nowMs
                        If Not _flushScheduled Then
                            _flushScheduled = True
                            shouldDispatchNow = True
                        End If
                    ElseIf Not _flushScheduled Then
                        _flushScheduled = True
                        shouldScheduleDelayed = True
                    End If
                End SyncLock

                If shouldDispatchNow Then
                    _dispatcher.BeginInvoke(New Action(AddressOf FlushLatest))
                ElseIf shouldScheduleDelayed Then
                    Dim t = Task.Delay(100).ContinueWith(
                        Sub(unused)
                            _dispatcher.BeginInvoke(New Action(AddressOf FlushLatest))
                        End Sub,
                        TaskScheduler.Default)
                End If
            End Sub

            Private Sub FlushLatest()
                Dim f As Double? = Nothing
                Dim d As String = Nothing
                Dim apply As Boolean = False
                SyncLock _sync
                    _flushScheduled = False
                    If Not _disposed AndAlso _hasPending Then
                        f = _pendingFraction
                        d = _pendingDetail
                        _hasPending = False
                        _lastTickMs = Environment.TickCount64
                        apply = True
                    End If
                End SyncLock
                If apply Then
                    _session.ApplyProgress(f, d)
                End If
            End Sub

            Public Sub Dispose() Implements IDisposable.Dispose
                SyncLock _sync
                    _disposed = True
                    _hasPending = False
                End SyncLock
            End Sub
        End Class

    End Class

End Namespace
