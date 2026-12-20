Imports System.Collections.Generic
Imports System.Collections.Concurrent
Imports System.IO
Imports System.Text.Json
Imports System.Threading
Imports Sza.ScheduledKit
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Probe
Imports Sza.UiKit.Shell

''' <summary>The stub scheduled host: English, settings in memory, the feature offered, nothing else.</summary>
Friend NotInheritable Class StubScheduledHost
    Inherits DefaultScheduledKitHost

    Private ReadOnly _settings As New ConcurrentDictionary(Of String, String)(StringComparer.Ordinal)
    Private ReadOnly _trayStates As New ConcurrentDictionary(Of ScheduledTrayState, Byte)()

    Public Overrides Sub Log(line As String)
        Console.WriteLine("  log: " & line)
    End Sub

    Public Overrides ReadOnly Property UiLanguage As String
        Get
            Return "en"
        End Get
    End Property

    Public Overrides ReadOnly Property ProductName As String
        Get
            Return "ScheduledKit sample"
        End Get
    End Property

    Public Overrides Function ReadSetting(name As String) As String
        Dim value As String = Nothing
        _settings.TryGetValue(name, value)
        Return value
    End Function

    Public Overrides Sub WriteSetting(name As String, value As String)
        _settings(name) = value
    End Sub

    Public Overrides Function FeatureOffered(feature As String) As Boolean
        Return String.Equals(feature, "scheduled", StringComparison.Ordinal)
    End Function

    Public Overrides Sub TrayStateChanged(state As ScheduledTrayState)
        _trayStates.TryAdd(state, 0)
    End Sub

    Friend Function SawTrayState(state As ScheduledTrayState) As Boolean
        Return _trayStates.ContainsKey(state)
    End Function
End Class

Friend Module Program

    Private Const OperationName As String = "Sample copy"
    Private Const ProductId As String = "Sza.ScheduledKit.SampleHost"
    Private Const SampleText As String = "ScheduledKit copy sample"

    ''' <summary>Arguments: a work folder (created by the caller, removed by the caller) and optional --quick.
    ''' The quick check runs a copy directly, avoiding the offscreen renderer and the store poll intervals.</summary>
    <STAThread>
    Function Main(args As String()) As Integer
        Dim quick As Boolean = args.Length = 2 AndAlso args(1) = "--quick"
        Dim commands As Boolean = args.Length = 2 AndAlso args(1) = "--commands"
        If args.Length <> 1 AndAlso Not quick AndAlso Not commands Then
            Console.WriteLine("usage: ScheduledKit.SampleHost <work folder> [--quick | --commands]")
            Return 1
        End If
        Try
            Dim store As String = Path.Combine(args(0), "store")
            ' The shared store of this user is never touched, whatever path asks for the default.
            Dim unusedDefault As String = Path.Combine(args(0), "unused-default-store")
            Environment.SetEnvironmentVariable("SZA_SCHEDULED_OPERATIONS_DIR", unusedDefault)
            SeedStore(store, args(0))
            ScheduledKitHost.Install(New DefaultScheduledKitHost())
            Dim disabledStore As String = Path.Combine(args(0), "disabled-store")
            Using disabled As New ScheduledKitSession(disabledStore)
                Require(Not disabled.Start() AndAlso disabled.ListOperations().Count = 0, "off component stays dormant")
            End Using
            Require(Not Directory.Exists(disabledStore), "off component creates no store")

            Dim host As New StubScheduledHost()
            ScheduledKitHost.Install(host, ProductId)

            If commands Then
                CommandSurface.Verify(store, args(0), OperationName)
                Require(Not Directory.Exists(unusedDefault), "the run never creates the default store")
                Return 0
            End If

            ' The service status query (FMSWIN-0956): a store with no service.json reports no service and asks the system
            ' about none; the query changes nothing.
            Dim service As ScheduledServiceInfo = ScheduledServiceRegistration.QueryStatus(store)
            Require(service.State = ScheduledServicePageState.Gone AndAlso service.Product.Length = 0 AndAlso service.ErrorCode = 0,
                    "a store with no registration reports no service")

            Using session As New ScheduledKitSession(store)
                Dim operations As IReadOnlyList(Of ScheduledOperationSummary) = session.ListOperations()
                For Each item As ScheduledOperationSummary In operations
                    Console.WriteLine("operation: " & item.Name)
                Next
                Require(operations.Count = 1 AndAlso operations(0).Name = OperationName, "the temp store lists its one operation")

                If Not quick Then RenderWindow(session, args(0))

                Require(Not session.IsStarted AndAlso Not File.Exists(Path.Combine(store, "host.json")), "the session stays dormant before explicit start")
                Require(session.Start() AndAlso session.Start() AndAlso session.IsHosting, "idempotent start wins election")
                Require(session.HostProduct = ProductId, "the host identifies its product")
                Dim operationId As String = operations(0).Id
                Require(HistoryContains(store, "note", "missed", operationId), "the engine handles the past slot at start")
                If quick Then
                    Using observer As New ScheduledKitSession(store)
                        Require(observer.Start() AndAlso observer.IsWaitingForHost AndAlso observer.HostProduct = ProductId,
                                "a second session observes the elected host")
                    End Using
                    Require(session.IsHosting, "disposing a non-host leaves the election with its holder")
                    Require(session.TrySetPaused(True) AndAlso session.Paused, "the host pauses the shared store")
                    Require(session.RunAllNow() = TriggerOutcome.Paused, "Run all is refused while paused")
                    Require(session.RunNow(operationId) = TriggerOutcome.Started, "Run now starts immediately while paused")
                    VerifyCopy(host, store, args(0), operationId, TimeSpan.FromSeconds(2))
                    session.Dispose()
                    Using replacement As New ScheduledKitSession(store)
                        Require(replacement.Start() AndAlso replacement.IsHosting, "disposal releases the election")
                        Require(replacement.TrySetPaused(False), "the new host resumes the shared schedule")
                        replacement.Wake()
                    End Using
                Else
                    VerifyHandover(session, host, store, args(0), operationId)
                End If
            End Using
            Require(Not Directory.Exists(unusedDefault), "the run never creates the default store")
            Return 0
        Catch ex As Exception
            Console.WriteLine("FAIL: " & ex.ToString())
            Return 1
        End Try
    End Function

    Private Sub RenderWindow(session As ScheduledKitSession, work As String)
        Dim kit As New StubKitHost()
        Dim manager As WindowSpec = session.ManagerWindow()
        KitApp.Ensure(kit, New KitCatalog("scheduled-sample",
                                          New WindowSpec() {manager, session.JournalWindow()},
                                          Array.Empty(Of DialogScene)()))
        Dim picture As String = Path.Combine(work, "scheduled-manager.png")
        PageRenderer.SavePng(manager, "scheduled",
                             New ProbeScene With {.Language = "en", .Profile = KitProfile.Ordinary}, kit, picture)
        Console.WriteLine("list window rendered offscreen: " & New FileInfo(picture).Length & " bytes")
    End Sub

    Private Sub VerifyHandover(session As ScheduledKitSession, host As StubScheduledHost, store As String, work As String, operationId As String)
        Using contender As New ScheduledKitSession(store)
            Require(contender.Start() AndAlso contender.IsWaitingForHost AndAlso Not contender.IsHosting, "the second session observes the election")
            Require(contender.HostProduct = ProductId, "the waiting session knows the elected product")
            Require(contender.TrySetPaused(True) AndAlso contender.Paused, "the waiting session writes shared pause")
            Require(SpinWait.SpinUntil(Function() session.Paused, TimeSpan.FromSeconds(12)), "the host observes shared pause")
            Require(contender.RunAllNow() = TriggerOutcome.Paused, "Run all is refused while paused")
            Require(contender.RunNow(operationId) = TriggerOutcome.Requested, "Run now forwards to the host while paused")
            VerifyCopy(host, store, work, operationId, TimeSpan.FromSeconds(15))

            session.Dispose()
            Require(Not session.IsStarted AndAlso Not session.IsHosting, "disposing ends hosting")
            Require(SpinWait.SpinUntil(Function() contender.IsHosting, TimeSpan.FromSeconds(12)), "the waiting session takes over")
            Require(contender.TrySetPaused(False) AndAlso Not contender.Paused, "the new host resumes the shared schedule")
            contender.Wake()
        End Using
    End Sub

    Private Sub VerifyCopy(host As StubScheduledHost, store As String, work As String, operationId As String, timeout As TimeSpan)
        Dim copied As String = Path.Combine(work, "destination", "sample.txt")
        Require(SpinWait.SpinUntil(Function() File.Exists(copied) AndAlso HistoryContains(store, "run", "ok", operationId), timeout),
                "the elected host copies the file and journals success")
        Require(File.ReadAllText(copied) = SampleText AndAlso host.SawTrayState(ScheduledTrayState.Running) AndAlso
                host.SawTrayState(ScheduledTrayState.Paused), "copy contents and tray notifications")
    End Sub

    Private Sub Require(condition As Boolean, description As String)
        If Not condition Then Throw New InvalidOperationException(description)
        Console.WriteLine("PASS: " & description)
    End Sub

    Private Function HistoryContains(store As String, kind As String, code As String, operationId As String) As Boolean
        Dim history As String = Path.Combine(store, "history.log")
        Try
            Return File.Exists(history) AndAlso File.ReadLines(history).Any(Function(line) line.Contains(vbTab & kind & vbTab & code & vbTab & operationId & vbTab, StringComparison.Ordinal))
        Catch ex As IOException
            Return False
        End Try
    End Function

    ''' <summary>One copy operation with a past slot and missed-run recovery disabled.</summary>
    Private Sub SeedStore(store As String, work As String)
        Dim source As String = Path.Combine(work, "source")
        Dim destination As String = Path.Combine(work, "destination")
        Directory.CreateDirectory(store)
        Directory.CreateDirectory(source)
        Directory.CreateDirectory(destination)
        File.WriteAllText(Path.Combine(source, "sample.txt"), SampleText)
        Dim id As String = Guid.NewGuid().ToString("N")
        Dim definition As New Dictionary(Of String, Object) From {
            {"version", 1},
            {"id", id},
            {"name", OperationName},
            {"enabled", True},
            {"action", "copy"},
            {"source", New Dictionary(Of String, Object) From {{"kind", "path"}, {"path", source}}},
            {"destination", New Dictionary(Of String, Object) From {{"kind", "path"}, {"path", destination}}},
            {"intervalMinutes", 60},
            {"retryMissedRunsAtStart", False},
            {"record", New Dictionary(Of String, Object) From {{"nextRunAt", "2026-01-01T10:00:00"}}},
            {"createdAt", "2026-01-01T10:00:00"}}
        File.WriteAllText(Path.Combine(store, id & ".json"), JsonSerializer.Serialize(definition))
    End Sub

End Module
