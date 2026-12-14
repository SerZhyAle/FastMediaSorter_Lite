#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.IO
Imports System.Threading

' Ticket FMSWIN-0756: wakes the Share Manager's ticket receiver within ~150 ms when the local inbox reader
' places a verdict in `done/<id>/result.json` or `failed/<id>/reason.json` (either by moving a finished
' folder from `processing/<id>` or by writing/renaming the file directly). Armed only while
' TicketAgentState.Pending holds at least one owed verdict; disarmed as soon as Pending drains or the
' session/agent stops, so no OS directory handles stay open while idle. Any watcher creation or runtime
' error falls back quietly to the agent's 60 s tick without throwing.

Friend NotInheritable Class TicketInboxWatcher
    Implements IDisposable

    ''' <summary>Coalescing delay before waking the ticket loop so burst events and partial writes collapse into one pass.</summary>
    Friend Const DefaultDebounceMs As Integer = 150

    Private ReadOnly _gate As New Object()
    Private ReadOnly _onWake As Action
    Private ReadOnly _onFallback As Action(Of String)
    Private ReadOnly _debounceMs As Integer
    Private _disposed As Boolean
    Private _active As Boolean
    Private _inboxRoot As String = ""
    Private _doneWatcher As FileSystemWatcher
    Private _failedWatcher As FileSystemWatcher
    Private _rootWatcher As FileSystemWatcher
    Private _needsRebuild As Boolean
    Private _wakeTimer As Timer
    Private _wakePending As Boolean

    ''' <param name="onWake">Invoked outside the watcher's lock when a verdict change is detected.</param>
    ''' <param name="debounceMs">Leading-schedule coalescing delay in milliseconds.</param>
    ''' <param name="onFallback">Optional callback receiving only an exception/error type name (never a path or message) when watching falls back to the tick.</param>
    Public Sub New(onWake As Action, Optional debounceMs As Integer = DefaultDebounceMs, Optional onFallback As Action(Of String) = Nothing)
        If onWake Is Nothing Then Throw New ArgumentNullException(NameOf(onWake))
        _onWake = onWake
        _debounceMs = Math.Max(0, debounceMs)
        _onFallback = onFallback
    End Sub

    Friend ReadOnly Property IsArmed As Boolean
        Get
            SyncLock _gate
                Return _active AndAlso Not _disposed
            End SyncLock
        End Get
    End Property

    Friend ReadOnly Property WatchingDone As Boolean
        Get
            SyncLock _gate
                Return _doneWatcher IsNot Nothing
            End SyncLock
        End Get
    End Property

    Friend ReadOnly Property WatchingFailed As Boolean
        Get
            SyncLock _gate
                Return _failedWatcher IsNot Nothing
            End SyncLock
        End Get
    End Property

    Friend ReadOnly Property WatchingRoot As Boolean
        Get
            SyncLock _gate
                Return _rootWatcher IsNot Nothing
            End SyncLock
        End Get
    End Property

    Public Overrides Function ToString() As String
        Return NameOf(TicketInboxWatcher)
    End Function

    ''' <summary>Aligns the active file watchers with whether pending verdicts exist for <paramref name="inboxRoot"/>.
    ''' While active, watches <c>done/</c> and <c>failed/</c> recursively (capturing both directory moves from
    ''' <c>processing/</c> and direct file writes/renames), plus <paramref name="inboxRoot"/> non-recursively
    ''' when either stage directory does not yet exist. Disarms and closes all handles when <paramref name="hasPending"/> is False.</summary>
    Public Sub Sync(inboxRoot As String, hasPending As Boolean)
        If Not hasPending Then
            Disarm()
            Return
        End If
        Dim root As String = NormalizeRoot(inboxRoot)
        If root.Length = 0 Then
            Disarm()
            Return
        End If

        Dim donePath As String = Path.Combine(root, TicketReceiver.DoneFolder)
        Dim failedPath As String = Path.Combine(root, TicketReceiver.FailedFolder)
        Dim doneExists As Boolean = DirectoryExistsSafe(donePath)
        Dim failedExists As Boolean = DirectoryExistsSafe(failedPath)
        Dim rootExists As Boolean = DirectoryExistsSafe(root)

        Dim toDispose As List(Of FileSystemWatcher) = Nothing
        Dim fallbackErrors As List(Of String) = Nothing

        SyncLock _gate
            If _disposed Then Return
            Dim sameRoot As Boolean = _active AndAlso String.Equals(_inboxRoot, root, StringComparison.OrdinalIgnoreCase)
            Dim doneMatches As Boolean = (doneExists = (_doneWatcher IsNot Nothing))
            Dim failedMatches As Boolean = (failedExists = (_failedWatcher IsNot Nothing))
            Dim wantRoot As Boolean = rootExists AndAlso (Not doneExists OrElse Not failedExists)
            Dim rootMatches As Boolean = (wantRoot = (_rootWatcher IsNot Nothing))
            If sameRoot AndAlso Not _needsRebuild AndAlso doneMatches AndAlso failedMatches AndAlso rootMatches Then Return

            toDispose = DetachWatchersLocked()
            _active = True
            _inboxRoot = root
            _needsRebuild = False

            If doneExists Then
                Dim errKind As String = Nothing
                _doneWatcher = TryCreateSubdirWatcher(donePath, errKind)
                If errKind IsNot Nothing Then AddError(fallbackErrors, errKind)
            End If
            If failedExists Then
                Dim errKind As String = Nothing
                _failedWatcher = TryCreateSubdirWatcher(failedPath, errKind)
                If errKind IsNot Nothing Then AddError(fallbackErrors, errKind)
            End If
            If rootExists AndAlso (_doneWatcher Is Nothing OrElse _failedWatcher Is Nothing) Then
                Dim errKind As String = Nothing
                _rootWatcher = TryCreateRootWatcher(root, errKind)
                If errKind IsNot Nothing Then AddError(fallbackErrors, errKind)
            End If
        End SyncLock

        DisposeWatchers(toDispose)
        ReportFallbacks(fallbackErrors)
    End Sub

    ''' <summary>Stops watching and closes all directory handles synchronously while keeping this instance reusable.</summary>
    Public Sub Disarm()
        Dim toDispose As List(Of FileSystemWatcher) = Nothing
        SyncLock _gate
            _active = False
            _inboxRoot = ""
            _needsRebuild = False
            _wakePending = False
            If _wakeTimer IsNot Nothing Then
                Try
                    _wakeTimer.Change(Timeout.Infinite, Timeout.Infinite)
                Catch ex As ObjectDisposedException
                End Try
            End If
            toDispose = DetachWatchersLocked()
        End SyncLock
        DisposeWatchers(toDispose)
    End Sub

    ''' <summary>Permanently stops watching and disposes all directory handles and the coalescing timer synchronously.</summary>
    Public Sub Dispose() Implements IDisposable.Dispose
        Dim toDispose As List(Of FileSystemWatcher) = Nothing
        Dim timerToDispose As Timer = Nothing
        SyncLock _gate
            If _disposed Then Return
            _disposed = True
            _active = False
            _inboxRoot = ""
            _needsRebuild = False
            _wakePending = False
            timerToDispose = _wakeTimer
            _wakeTimer = Nothing
            toDispose = DetachWatchersLocked()
        End SyncLock
        If timerToDispose IsNot Nothing Then
            Try
                timerToDispose.Dispose()
            Catch ex As ObjectDisposedException
            End Try
        End If
        DisposeWatchers(toDispose)
    End Sub

    ' ---------------------------------------------------------------------------------------------- watcher setup

    Private Function TryCreateSubdirWatcher(folder As String, ByRef errorKind As String) As FileSystemWatcher
        Dim watcher As FileSystemWatcher = Nothing
        Try
            watcher = New FileSystemWatcher(folder) With {
                .Filter = "*",
                .IncludeSubdirectories = True,
                .NotifyFilter = NotifyFilters.DirectoryName Or NotifyFilters.FileName Or NotifyFilters.LastWrite
            }
            AddHandler watcher.Created, AddressOf OnSubdirChanged
            AddHandler watcher.Changed, AddressOf OnSubdirChanged
            AddHandler watcher.Renamed, AddressOf OnSubdirRenamed
            AddHandler watcher.Error, AddressOf OnWatcherError
            watcher.EnableRaisingEvents = True
            Return watcher
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is ArgumentException OrElse TypeOf ex Is PlatformNotSupportedException
            errorKind = ex.GetType().Name
            DisposeWatcherSafe(watcher)
            Return Nothing
        End Try
    End Function

    Private Function TryCreateRootWatcher(folder As String, ByRef errorKind As String) As FileSystemWatcher
        Dim watcher As FileSystemWatcher = Nothing
        Try
            watcher = New FileSystemWatcher(folder) With {
                .Filter = "*",
                .IncludeSubdirectories = False,
                .NotifyFilter = NotifyFilters.DirectoryName
            }
            AddHandler watcher.Created, AddressOf OnRootCreated
            AddHandler watcher.Renamed, AddressOf OnRootRenamed
            AddHandler watcher.Error, AddressOf OnWatcherError
            watcher.EnableRaisingEvents = True
            Return watcher
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is ArgumentException OrElse TypeOf ex Is PlatformNotSupportedException
            errorKind = ex.GetType().Name
            DisposeWatcherSafe(watcher)
            Return Nothing
        End Try
    End Function

    Private Function DetachWatchersLocked() As List(Of FileSystemWatcher)
        Dim list As List(Of FileSystemWatcher) = Nothing
        If _doneWatcher IsNot Nothing Then
            list = If(list, New List(Of FileSystemWatcher)(3))
            list.Add(_doneWatcher)
            _doneWatcher = Nothing
        End If
        If _failedWatcher IsNot Nothing Then
            list = If(list, New List(Of FileSystemWatcher)(3))
            list.Add(_failedWatcher)
            _failedWatcher = Nothing
        End If
        If _rootWatcher IsNot Nothing Then
            list = If(list, New List(Of FileSystemWatcher)(3))
            list.Add(_rootWatcher)
            _rootWatcher = Nothing
        End If
        Return list
    End Function

    Private Sub DisposeWatchers(watchers As List(Of FileSystemWatcher))
        If watchers Is Nothing Then Return
        For Each w As FileSystemWatcher In watchers
            DisposeWatcherSafe(w)
        Next
    End Sub

    Private Sub DisposeWatcherSafe(watcher As FileSystemWatcher)
        If watcher Is Nothing Then Return
        Try
            watcher.EnableRaisingEvents = False
        Catch ex As Exception When TypeOf ex Is ObjectDisposedException OrElse TypeOf ex Is IOException OrElse TypeOf ex Is PlatformNotSupportedException
        End Try
        RemoveHandler watcher.Created, AddressOf OnSubdirChanged
        RemoveHandler watcher.Changed, AddressOf OnSubdirChanged
        RemoveHandler watcher.Renamed, AddressOf OnSubdirRenamed
        RemoveHandler watcher.Created, AddressOf OnRootCreated
        RemoveHandler watcher.Renamed, AddressOf OnRootRenamed
        RemoveHandler watcher.Error, AddressOf OnWatcherError
        Try
            watcher.Dispose()
        Catch ex As Exception When TypeOf ex Is ObjectDisposedException OrElse TypeOf ex Is IOException
        End Try
    End Sub

    ' ---------------------------------------------------------------------------------------------- callbacks

    Private Sub OnSubdirChanged(sender As Object, e As FileSystemEventArgs)
        SyncLock _gate
            If _disposed OrElse Not _active Then Return
            If Not ReferenceEquals(sender, _doneWatcher) AndAlso Not ReferenceEquals(sender, _failedWatcher) Then Return
            ScheduleWakeLocked()
        End SyncLock
    End Sub

    Private Sub OnSubdirRenamed(sender As Object, e As RenamedEventArgs)
        SyncLock _gate
            If _disposed OrElse Not _active Then Return
            If Not ReferenceEquals(sender, _doneWatcher) AndAlso Not ReferenceEquals(sender, _failedWatcher) Then Return
            ScheduleWakeLocked()
        End SyncLock
    End Sub

    Private Sub OnRootCreated(sender As Object, e As FileSystemEventArgs)
        If e Is Nothing OrElse Not IsVerdictStageName(e.Name) Then Return
        SyncLock _gate
            If _disposed OrElse Not _active OrElse Not ReferenceEquals(sender, _rootWatcher) Then Return
            _needsRebuild = True
            ScheduleWakeLocked()
        End SyncLock
    End Sub

    Private Sub OnRootRenamed(sender As Object, e As RenamedEventArgs)
        If e Is Nothing OrElse Not IsVerdictStageName(e.Name) Then Return
        SyncLock _gate
            If _disposed OrElse Not _active OrElse Not ReferenceEquals(sender, _rootWatcher) Then Return
            _needsRebuild = True
            ScheduleWakeLocked()
        End SyncLock
    End Sub

    Private Sub OnWatcherError(sender As Object, e As ErrorEventArgs)
        Dim report As String = Nothing
        SyncLock _gate
            If _disposed OrElse Not _active Then Return
            If Not ReferenceEquals(sender, _doneWatcher) AndAlso Not ReferenceEquals(sender, _failedWatcher) AndAlso Not ReferenceEquals(sender, _rootWatcher) Then Return
            _needsRebuild = True
            ScheduleWakeLocked()
            Dim ex As Exception = If(e IsNot Nothing, e.GetException(), Nothing)
            report = If(ex IsNot Nothing, ex.GetType().Name, "WatcherError")
        End SyncLock
        If report IsNot Nothing AndAlso _onFallback IsNot Nothing Then _onFallback.Invoke(report)
    End Sub

    ''' <summary>Leading-schedule coalescing timer: absorbs burst FS events without starving under steady writes.</summary>
    Private Sub ScheduleWakeLocked()
        If _disposed OrElse Not _active OrElse _wakePending Then Return
        _wakePending = True
        If _wakeTimer Is Nothing Then
            _wakeTimer = New Timer(AddressOf OnWakeTimer, Nothing, _debounceMs, Timeout.Infinite)
        Else
            Try
                _wakeTimer.Change(_debounceMs, Timeout.Infinite)
            Catch ex As ObjectDisposedException
                _wakePending = False
            End Try
        End If
    End Sub

    Private Sub OnWakeTimer(state As Object)
        SyncLock _gate
            If _disposed OrElse Not _active OrElse Not _wakePending Then Return
            _wakePending = False
        End SyncLock
        _onWake.Invoke()
    End Sub

    ' ---------------------------------------------------------------------------------------------- small helpers

    Private Shared Function IsVerdictStageName(name As String) As Boolean
        If String.IsNullOrEmpty(name) Then Return False
        Return String.Equals(name, TicketReceiver.DoneFolder, StringComparison.OrdinalIgnoreCase) OrElse
               String.Equals(name, TicketReceiver.FailedFolder, StringComparison.OrdinalIgnoreCase)
    End Function

    Private Shared Function NormalizeRoot(inboxRoot As String) As String
        Dim trimmed As String = If(inboxRoot, "").Trim()
        If trimmed.Length = 0 OrElse Not Path.IsPathFullyQualified(trimmed) Then Return ""
        Try
            Return Path.TrimEndingDirectorySeparator(Path.GetFullPath(trimmed))
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is PathTooLongException OrElse TypeOf ex Is NotSupportedException
            Return ""
        End Try
    End Function

    Private Shared Function DirectoryExistsSafe(path As String) As Boolean
        Try
            Return Directory.Exists(path)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is ArgumentException
            Return False
        End Try
    End Function

    Private Shared Sub AddError(ByRef list As List(Of String), kind As String)
        list = If(list, New List(Of String)(2))
        list.Add(kind)
    End Sub

    Private Sub ReportFallbacks(errors As List(Of String))
        If errors Is Nothing OrElse _onFallback Is Nothing Then Return
        For Each kind As String In errors
            _onFallback.Invoke(kind)
        Next
    End Sub

End Class
#End If
