Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports Microsoft.Win32

' The Share Manager's one scheduler (ticket 222, section 0): created lazily, started by the tray host, and
' read by the settings page and the tray menu. Nothing here is a service and nothing runs in the viewer -
' the engine lives and dies with this process, in the signed-in user's session.
'
' Reading <see cref="Engine"/> never starts it: a window opened in a test, or before the tray has run,
' sees an empty list and does no I/O. Only <see cref="Start"/> - called once, by the tray host - loads the
' stored operations and arms them.
Friend Module ScheduledHost

    Private ReadOnly Gate As New Object()
    Private _engine As ScheduledEngine
    Private _wired As Boolean

    ''' <summary>Optional tray balloon callback for operations with ShowBalloonOnError = True.</summary>
    Friend Property NotifyErrorHandler As Action(Of ScheduledOperation, ScheduledRunResult)

    ''' <summary>A test seam: when set, answers <see cref="IsOffered"/> instead of the installed components.</summary>
    Friend Property OfferedOverride As Func(Of Boolean)

    ''' <summary>The old folder the one-time import reads (rule 29); a test points it at a temporary folder.</summary>
    Friend Property LegacyFolder As Func(Of String) = AddressOf ScheduledImport.LegacyFolder

    ''' <summary>A test seam: when set, answers whether this process is a packaged (MSIX) copy.</summary>
    Friend Property PackagedOverride As Func(Of Boolean)

    Private _refusalLogged As Boolean

    ''' <summary>Scheduling is installed and this copy may use its store folder. While it is not, nothing reads, creates,
    ''' opens or imports into the store (rules 1 and 12).</summary>
    Friend Function IsOffered() As Boolean
        Return IsInstalled() AndAlso Not IsFolderRefused()
    End Function

    ''' <summary>Scheduling is installed, but this packaged copy refuses the folder it was given (rule 1), so the caller can
    ''' say why.</summary>
    Friend Function IsStoreRefused() As Boolean
        Return IsInstalled() AndAlso IsFolderRefused()
    End Function

    Private Function IsInstalled() As Boolean
        Dim seam As Func(Of Boolean) = OfferedOverride
        If seam IsNot Nothing Then Return seam()
        Return ScheduledKitHost.Current.FeatureOffered("scheduled")
    End Function

    Private Function IsFolderRefused() As Boolean
        Dim seam As Func(Of Boolean) = PackagedOverride
        Dim packaged As Boolean = If(seam IsNot Nothing, seam(), ScheduledStoreFiles.IsPackagedProcess())
        If Not ScheduledStoreFiles.IsRefusedForPackaged(ScheduledStore.DefaultFolder(), packaged) Then Return False
        If Not _refusalLogged Then
            _refusalLogged = True
            AppFileLogger.WriteLine("Scheduled operations: a packaged copy refuses a store folder under AppData")
        End If
        Return True
    End Function

    ''' <summary>The one-time import of rule 29, run when hosting starts and before the first arm. A failure is logged as a
    ''' code and retried at the next start.</summary>
    Friend Function ImportLegacy() As ScheduledImportOutcome
        If Not IsOffered() Then Return ScheduledImportOutcome.NothingToImport
        Dim outcome As ScheduledImportOutcome = ScheduledImport.Run(LegacyFolder.Invoke(), ScheduledStore.DefaultFolder(),
                                                                    ScheduledSettings.MissedRuns, ScheduledSettings.LegacyPaused)
        If outcome <> ScheduledImportOutcome.NothingToImport Then
            AppFileLogger.WriteLine("Scheduled operations: import " & outcome.ToString())
        End If
        Return outcome
    End Function

    ''' <summary>True when scheduling is offered and at least one stored operation is enabled (pure read, never starts the engine).</summary>
    Friend Function HasEnabledOperations() As Boolean
        If Not IsOffered() Then Return False
        Dim existing As ScheduledEngine
        SyncLock Gate
            existing = _engine
        End SyncLock
        If existing IsNot Nothing Then
            For Each item As ScheduledOperationState In existing.Snapshot()
                If item IsNot Nothing AndAlso item.Operation IsNot Nothing AndAlso item.Operation.Enabled Then Return True
            Next
            Return False
        End If
        Try
            Dim folder As String = ScheduledStore.DefaultFolder()
            If Not System.IO.Directory.Exists(folder) Then Return False
            For Each op As ScheduledOperation In New ScheduledStore(folder).LoadAll()
                If op IsNot Nothing AndAlso op.Enabled Then Return True
            Next
        Catch ex As Exception When TypeOf ex Is System.IO.IOException OrElse TypeOf ex Is UnauthorizedAccessException
        End Try
        Return False
    End Function

    Friend ReadOnly Property Engine As ScheduledEngine
        Get
            SyncLock Gate
                If _engine Is Nothing Then
                    Dim folder As String = ScheduledStore.DefaultFolder()
                    Dim journal As New ScheduledJournal(folder)
                    Dim services As ScheduledServices = ScheduledServices.ForProduct(journal)
                    services.NotifyError = Sub(op, result) NotifyErrorHandler?.Invoke(op, result)
                    _engine = New ScheduledEngine(New ScheduledStore(folder), journal, services)
                End If
                Return _engine
            End SyncLock
        End Get
    End Property

    ''' <summary>Loads the stored operations and arms them. Safe to call twice.</summary>
    Friend Sub Start()
        If Not IsOffered() Then Return
        Try
            ImportLegacy()
            Engine.Start()
            WireSystemEvents()
        Catch ex As Exception
            AppFileLogger.LogException("Scheduled operations: start", ex)
        End Try
    End Sub

    ''' <summary>Stops the timers and cancels what is running. Called when the manager exits.</summary>
    Friend Sub Shutdown()
        Dim engine As ScheduledEngine
        SyncLock Gate
            If _wired Then
                _wired = False
                Try
                    RemoveHandler SystemEvents.PowerModeChanged, AddressOf OnPowerModeChanged
                    RemoveHandler SystemEvents.TimeChanged, AddressOf OnTimeChanged
                Catch
                End Try
            End If
            engine = _engine
        End SyncLock
        If engine IsNot Nothing Then
            Try
                engine.Dispose()
                engine.WhenIdleAsync().GetAwaiter().GetResult()
            Catch ex As Exception
                AppFileLogger.LogException("Scheduled operations: shutdown", ex)
            End Try
        End If
    End Sub

    ''' <summary>A machine that slept through a slot, or a clock that was moved, must not move a run by
    ''' hours: the engine re-reads the clock and runs what is due.</summary>
    Private Sub WireSystemEvents()
        SyncLock Gate
            If _wired Then Return
            _wired = True
            AddHandler SystemEvents.PowerModeChanged, AddressOf OnPowerModeChanged
            AddHandler SystemEvents.TimeChanged, AddressOf OnTimeChanged
        End SyncLock
    End Sub

    Private Sub OnPowerModeChanged(sender As Object, e As PowerModeChangedEventArgs)
        If e.Mode = PowerModes.Resume Then Wake()
    End Sub

    ''' <summary>A clock step or a zone change: <see cref="ScheduledEngine.Wake"/> runs what came due and, when the zone
    ''' differs from the one the slots were armed in, re-arms the grid in the new zone (ticket 231, rule 9).</summary>
    Private Sub OnTimeChanged(sender As Object, e As EventArgs)
        Wake()
    End Sub

    Private Sub Wake()
        Try
            ' TimeZoneInfo.Local is cached for the life of the process: without this a zone change is invisible to the engine.
            TimeZoneInfo.ClearCachedData()
            Dim engine As ScheduledEngine
            SyncLock Gate
                engine = _engine
            End SyncLock
            If engine IsNot Nothing Then engine.Wake()
        Catch ex As Exception
            AppFileLogger.LogException("Scheduled operations: wake", ex)
        End Try
    End Sub

End Module
