#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.IO
Imports System.Threading
Imports System.Threading.Tasks

' FMSWIN-0373 P5 (REMOTE-CONTROL 0.6). The Share Manager's binding of the command target to its ONE account stream. The decisions are the
' target's (ExchangeCommandTarget: the judge, the ring, the consent, the sealed answer); what is here is how THIS host holds it:
'
'   * DORMANT. With no runner in the ports (a test that hands in nothing, a build that never wires one) the agent creates no target, reads no
'     file and answers no `command-request`. With a runner the target is created LAZILY - by the first request that arrives (a request that
'     reaches a switched-off Share Manager is answered `not-permitted` by the target itself, case R1b), by a change of the directory while
'     the switch is on, or by the person's own act in the settings window. Constructing it reads and writes nothing; nothing here starts a stream.
'   * ONE STREAM. The agent is already the session hooks of its control stream, so a `command-request` is routed from OnMessage (one line
'     beside the schedule case) and the answer is sealed and sent on the same stream. No lease is involved: the stream is the agent's own.
'   * REAL STORAGE beside the device token, key and kept keys: the folder of ports.Credentials (the same folder the account's other exchange files
'     use, ExchangeCredentialStore.FolderPath). The grants file never carries the switch; the switch is the program's own IExchangeCommandSwitch.
'   * The declaration of `command-v1` (IsCommandDeclarationDue / RefreshDeclarationAsync) is ExchangeDeviceAgent.CommandDeclaration.vb and
'     is not repeated here.
'
' The surface for the Settings window (slice P8) is the "settings surface" block at the end: a snapshot, the one writer of the grants, the
' person's log, and the account's controllers that can be ticked. Nothing in it writes the switch.

Partial Friend NotInheritable Class ExchangeDeviceAgent

    ''' <summary>The entry id of the Share Manager's one account in its grants file and in the judge (the viewer has one per exchange entry).</summary>
    Friend Const CommandEntryId As String = "share-manager"

    ''' <summary>The command target of this agent, Nothing until something needs it. Guarded by <c>_gate</c>.</summary>
    Private _commandTarget As ExchangeCommandTarget

    ''' <summary>True when the program wired a verb runner: only then does the agent take part in remote commands at all.</summary>
    Friend Function TakesRemoteCommands() As Boolean
        Return _ports.CommandRunner IsNot Nothing
    End Function

    Private Function CommandFolder() As String
        Return _ports.Credentials.FolderPath
    End Function

    ''' <summary>The target, created on first use; Nothing when no runner is wired or the agent is disposed. Creating it reads and writes nothing.</summary>
    Private Function EnsureCommandTarget() As ExchangeCommandTarget
        If _ports.CommandRunner Is Nothing Then Return Nothing
        SyncLock _gate
            If _disposed Then Return Nothing
            If _commandTarget Is Nothing Then _commandTarget = CreateCommandTarget()
            Return _commandTarget
        End SyncLock
    End Function

    Private Function CreateCommandTarget() As ExchangeCommandTarget
        Dim folder As String = CommandFolder()
        Dim ports As New ExchangeCommandPorts With {
            .Store = New ExchangeCommandSettingsStore(folder),
            .Ring = New RemoteControlRing(New ExchangeCommandRingFile(folder)),
            .PersonLog = New ExchangeCommandLogFile(folder),
            .Catalogue = ShareManagerRemoteTable.Catalogue,
            .Switch = If(_ports.CommandSwitch, ExchangeCommandSwitches.Off),
            .Runner = _ports.CommandRunner,
            .Prompt = _ports.CommandPrompt,
            .Log = _ports.Log}
        Return New ExchangeCommandTarget(CommandEntryId, ports)
    End Function

    Private Function ExistingCommandTarget() As ExchangeCommandTarget
        SyncLock _gate
            Return _commandTarget
        End SyncLock
    End Function

    ''' <summary>OnMessage: a `command-request` of the stream. Queued by the target, which answers on its own task and never throws into the reader.</summary>
    Private Sub RouteCommandRequest(session As ExchangeControlSession, message As ExchangeEnvelope)
        If session Is Nothing Then Return
        Dim pending As Task = HandleCommandRequestAsync(New ExchangeSessionCommandChannel(session), message, CancellationToken.None)
    End Sub

    ''' <summary>The routing decision with the channel handed in (a test passes a memory channel; production passes the session's). With no
    ''' runner wired nothing answers and the task is already complete. The task ends when the request has been handled.</summary>
    Friend Function HandleCommandRequestAsync(channel As IExchangeCommandChannel, message As ExchangeEnvelope, ct As CancellationToken) As Task
        If channel Is Nothing OrElse message Is Nothing Then Return Task.CompletedTask
        Dim target As ExchangeCommandTarget = EnsureCommandTarget()
        If target Is Nothing Then Return Task.CompletedTask
        Return target.HandleRequestAsync(channel, message, ct)
    End Function

    ''' <summary>The directory moved (rule 9): a controller that left the account, lost `e2e-v1` or changed its key drops out of the grants. With the
    ''' switch off and no target yet nothing is created for a feature nobody uses; a target that exists keeps reconciling.</summary>
    Private Sub ReconcileCommandGrants(session As ExchangeControlSession)
        If session Is Nothing OrElse _ports.CommandRunner Is Nothing Then Return
        Dim target As ExchangeCommandTarget = ExistingCommandTarget()
        If target Is Nothing Then
            Dim commandSwitch As IExchangeCommandSwitch = _ports.CommandSwitch
            If commandSwitch Is Nothing OrElse Not commandSwitch.IsOn Then Return
            target = EnsureCommandTarget()
            If target Is Nothing Then Return
        End If
        Try
            target.OnDirectoryChanged(session)
        Catch ex As Exception When TypeOf ex Is ObjectDisposedException OrElse TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            _ports.Log.Invoke("Exchange agent: the remote command grants could not follow the directory: " & ex.GetType().Name)
        End Try
    End Sub

    Private Sub DisposeCommandTarget()
        Dim target As ExchangeCommandTarget
        SyncLock _gate
            target = _commandTarget
            _commandTarget = Nothing
        End SyncLock
        If target IsNot Nothing Then
            Try : target.Dispose() : Catch : End Try
        End If
    End Sub

    ''' <summary>The account was left: the controllers the person ticked and the ring of handled requests go with it (the grants name devices of that
    ''' account). The person's own log of what ran on this PC stays: it holds no secret and is the one record the person may still want. Deletes only
    ''' what exists; nothing is created.</summary>
    Private Sub ForgetCommandFiles()
        DisposeCommandTarget()
        Dim folder As String = CommandFolder()
        For Each name As String In {ExchangeCommandFiles.SettingsFileName, ExchangeCommandFiles.RingFileName}
            Try
                Dim path As String = System.IO.Path.Combine(folder, name)
                If File.Exists(path) Then File.Delete(path)
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                _ports.Log.Invoke("Exchange agent: a remote command file could not be removed: " & ex.GetType().Name)
            End Try
        Next
    End Sub

    ' ---- the settings surface (slice P8) ---------------------------------------------------------------------

    ''' <summary>The grants as stored, with the switch as it stands now. Reads the file; creates no target, no folder and no file.</summary>
    Friend Function CommandSnapshot() As RemoteControlSettings
        Dim target As ExchangeCommandTarget = ExistingCommandTarget()
        If target IsNot Nothing Then Return target.Snapshot()
        Dim commandSwitch As IExchangeCommandSwitch = If(_ports.CommandSwitch, ExchangeCommandSwitches.Off)
        Return New ExchangeCommandSettingsStore(CommandFolder()).Load().WithListening(commandSwitch.IsOn)
    End Function

    ''' <summary>The ONE writer of the grants (a tick, a class, a consent): load, change and save in one step under the target's lock, so the
    ''' window and a reconcile never overwrite each other. False when no runner is wired or the file could not be written. Never touches the switch.</summary>
    Friend Function UpdateCommandSettings(change As Func(Of RemoteControlSettings, RemoteControlSettings)) As Boolean
        If change Is Nothing Then Throw New ArgumentNullException(NameOf(change))
        Dim target As ExchangeCommandTarget = EnsureCommandTarget()
        If target Is Nothing Then Return False
        Return target.UpdateSettings(change)
    End Function

    ''' <summary>The last lines of the person's log of rule 11, oldest first. A pure read: nothing is created.</summary>
    Friend Function CommandLogLines(count As Integer) As IReadOnlyList(Of String)
        If count <= 0 Then Return Array.Empty(Of String)()
        Return New ExchangeCommandLogFile(CommandFolder()).Tail(count)
    End Function

    ''' <summary>The devices of the account the person may tick as controllers: they hold `e2e-v1` and a trusted key (state Ready), this device
    ''' excluded, each with the name the directory lists. Empty while no stream runs or the directory has not been read.</summary>
    Friend Function CommandControllerCandidates() As IReadOnlyList(Of RemoteControlCandidate)
        Dim session As ExchangeControlSession
        SyncLock _gate
            session = _session
        End SyncLock
        Dim list As New List(Of RemoteControlCandidate)()
        If session Is Nothing OrElse Not session.Model.HasSnapshot Then Return list.AsReadOnly()
        Dim names As New Dictionary(Of String, ExchangeDeviceRecord)(StringComparer.Ordinal)
        For Each record As ExchangeDeviceRecord In session.Model.Snapshot().Devices
            names(record.DeviceId) = record
        Next
        Dim ownId As String = session.Sealed.OwnDeviceId
        For Each device As ExchangeSealedDevice In session.Sealed.Devices()
            If device.State <> ExchangeSealState.Ready OrElse String.Equals(device.DeviceId, ownId, StringComparison.Ordinal) Then Continue For
            Dim record As ExchangeDeviceRecord = Nothing
            names.TryGetValue(device.DeviceId, record)
            list.Add(New RemoteControlCandidate(device.DeviceId, device.Kem, If(record Is Nothing, "", record.DeviceName), record IsNot Nothing AndAlso record.IsOnline,
                                                If(record Is Nothing, "", record.LastSeen), If(record Is Nothing, "", record.Product)))
        Next
        Return list.AsReadOnly()
    End Function

End Class

''' <summary>A device of the account the person may tick as a controller (<see cref="ExchangeDeviceAgent.CommandControllerCandidates"/>). To tick it:
''' <c>settings.TickController(ExchangeDeviceAgent.CommandEntryId, DeviceId, KeyId, DeviceName)</c> through <c>UpdateCommandSettings</c>.</summary>
Friend NotInheritable Class RemoteControlCandidate

    Public ReadOnly Property DeviceId As String
    ''' <summary>The key the account trusts for the device (its `kem`): a grant is valid only while it equals the trusted key.</summary>
    Public ReadOnly Property KeyId As String
    Public ReadOnly Property DeviceName As String
    Public ReadOnly Property IsOnline As Boolean
    ''' <summary>FMSWIN-0387 P1 (WINDOW.md T3): the directory's `lastSeen` (an RFC 3339 text), "" when it has none; shown only while offline.</summary>
    Public ReadOnly Property LastSeen As String
    ''' <summary>FMSWIN-0387 P1: the directory record's `product`, "" when the record has none.</summary>
    Public ReadOnly Property Program As String

    Public Sub New(deviceId As String, keyId As String, deviceName As String, isOnline As Boolean, Optional lastSeen As String = "", Optional program As String = "")
        Me.DeviceId = If(deviceId, "")
        Me.KeyId = If(keyId, "")
        Me.DeviceName = If(deviceName, "")
        Me.IsOnline = isOnline
        Me.LastSeen = If(lastSeen, "")
        Me.Program = If(program, "")
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(RemoteControlCandidate)
    End Function

End Class
#End If
