Option Strict On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Runtime.ExceptionServices
Imports System.Text
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks

' FMSWIN-0919. The remote-command half of the public surface (REMOTE-CONTROL over the exchange server): asking another device
' of the account to run one of its commands, and declaring the host's own commands. The decisions stay where they are
' (src/RemoteControl and ExchangeCommandTarget); this file only binds them to a package consumer. A command with device-power
' risk cannot be declared: rule 22 asks the target for a countdown this surface does not offer.

''' <summary>The risk class of a command; a controller asks its own person before a writing, leaving, power or code one.</summary>
Public Enum ExchangeKitCommandRisk
    Safe = RemoteControlRisk.Safe
    ReadsUserData = RemoteControlRisk.ReadsUserData
    WritesUserData = RemoteControlRisk.WritesUserData
    LeavesMachine = RemoteControlRisk.LeavesMachine
    DevicePower = RemoteControlRisk.DevicePower
    RunsCode = RemoteControlRisk.RunsCode
End Enum

Public Enum ExchangeKitCommandStatus
    Done = RemoteControlStatus.Done
    Accepted = RemoteControlStatus.Accepted
    Refused = RemoteControlStatus.Refused
    Busy = RemoteControlStatus.Busy
    Failed = RemoteControlStatus.Failed
End Enum

''' <summary>What one controller may do with one command of this host.</summary>
Public Enum ExchangeKitCommandAccess
    NoAccess = RemoteControlGrantLevel.NoAccess
    ''' <summary>The person confirms every request.</summary>
    Ask = RemoteControlGrantLevel.Ask
    Always = RemoteControlGrantLevel.Always
End Enum

''' <summary>One argument of a command.</summary>
Public NotInheritable Class ExchangeKitCommandArg
    Public Property Name As String = ""
    Public Property Kind As String = "string"
    Public Property Required As Boolean
    Public Property Title As String = ""
    ''' <summary>The allowed values of an enum argument, else empty.</summary>
    Public Property Values As IReadOnlyList(Of String) = Array.Empty(Of String)()
    Public Property DefaultValue As String = ""
End Class

''' <summary>A device of the account that takes remote commands.</summary>
Public NotInheritable Class ExchangeKitCommandTarget
    Public ReadOnly Property DeviceId As String
    Public ReadOnly Property Name As String
    Public ReadOnly Property Product As String
    Public ReadOnly Property IsOnline As Boolean
    Public ReadOnly Property LastSeen As String
    ''' <summary>False for a device without an end-to-end key: nothing can be sealed to it.</summary>
    Public ReadOnly Property CanAsk As Boolean

    Friend Sub New(device As RemoteControlTargetDevice)
        DeviceId = device.DeviceId
        Name = device.DeviceName
        Product = device.ProgramName
        IsOnline = device.IsOnline
        LastSeen = device.LastSeen
        CanAsk = device.CanSeal
    End Sub
End Class

''' <summary>One command another device offers.</summary>
Public NotInheritable Class ExchangeKitRemoteCommand
    Public ReadOnly Property Name As String
    ''' <summary>A short caption in the asked language, "" when the device sent none.</summary>
    Public ReadOnly Property Title As String
    Public ReadOnly Property Summary As String
    Public ReadOnly Property Risk As ExchangeKitCommandRisk
    Public ReadOnly Property Args As IReadOnlyList(Of ExchangeKitCommandArg)
    Public ReadOnly Property TimeoutMs As Integer
    ''' <summary>False when the device says this controller has no access to it.</summary>
    Public ReadOnly Property IsAllowed As Boolean

    Friend Sub New(verb As RemoteControlOfferedVerb)
        Name = verb.Name
        Title = verb.RemoteTitle
        Summary = verb.Summary
        Risk = CType(verb.Risk, ExchangeKitCommandRisk)
        Args = verb.Args.Select(Function(a) New ExchangeKitCommandArg With {.Name = a.Name, .Kind = a.Kind, .Required = a.Required,
            .Title = a.Title, .Values = a.Values, .DefaultValue = a.DefaultValue}).ToList().AsReadOnly()
        TimeoutMs = verb.TimeoutMs
        IsAllowed = verb.IsAllowedHere
    End Sub
End Class

''' <summary>What one command ended in. <see cref="DataJson"/> holds the other device's data: never log it.</summary>
Public NotInheritable Class ExchangeKitCommandResult
    Public ReadOnly Property Status As ExchangeKitCommandStatus
    Public ReadOnly Property ExitCode As Integer
    ''' <summary>A reason token (not-permitted, declined, expired, unavailable, unsupported, timeout, ..), else "".</summary>
    Public ReadOnly Property Reason As String
    ''' <summary>One JSON object, else "".</summary>
    Public ReadOnly Property DataJson As String
    Public ReadOnly Property Truncated As Boolean

    Friend Sub New(answer As RemoteControlAnswer)
        Status = CType(answer.Status, ExchangeKitCommandStatus)
        ExitCode = answer.ExitCode
        Reason = If(answer.Reason, "")
        DataJson = If(answer.DataJson, "")
        Truncated = answer.Truncated
    End Sub

    Public Overrides Function ToString() As String
        Return "ExchangeKitCommandResult " & Status.ToString()
    End Function
End Class

''' <summary>One request another device made for a command of this host.</summary>
Public NotInheritable Class ExchangeKitCommandCall
    Private ReadOnly _stillPermitted As Func(Of Boolean)

    Public ReadOnly Property Command As String
    ''' <summary>The arguments as one JSON object. Only declared names arrive; types and required ones are the host's to check.</summary>
    Public ReadOnly Property ArgsJson As String
    Public ReadOnly Property ControllerDeviceId As String
    Public ReadOnly Property ControllerName As String

    Friend Sub New(command As String, argsJson As String, controller As RemoteControlControllerRef, stillPermitted As Func(Of Boolean))
        Me.Command = command
        Me.ArgsJson = argsJson
        ControllerDeviceId = controller.DeviceId
        ControllerName = controller.DeviceName
        _stillPermitted = stillPermitted
    End Sub

    ''' <summary>A handler that waited before acting asks this right before the action.</summary>
    Public Function IsStillPermitted() As Boolean
        Return _stillPermitted Is Nothing OrElse _stillPermitted.Invoke()
    End Function
End Class

''' <summary>A handler's answer.</summary>
Public NotInheritable Class ExchangeKitCommandReply
    Friend ReadOnly Answer As RemoteControlAnswer

    Private Sub New(answer As RemoteControlAnswer)
        Me.Answer = answer
    End Sub

    ''' <param name="dataJson">One JSON object, or nothing.</param>
    Public Shared Function Done(Optional dataJson As String = Nothing) As ExchangeKitCommandReply
        Return New ExchangeKitCommandReply(RemoteControlAnswer.Done(dataJson))
    End Function

    ''' <summary>Started, finishes later.</summary>
    Public Shared Function Accepted(Optional dataJson As String = Nothing) As ExchangeKitCommandReply
        Return New ExchangeKitCommandReply(RemoteControlAnswer.Accepted(dataJson))
    End Function

    Public Shared Function Failed(reason As String, message As String, Optional exitCode As Integer = 1) As ExchangeKitCommandReply
        Return New ExchangeKitCommandReply(RemoteControlAnswer.Failed(reason, message, exitCode))
    End Function

    ''' <summary>The handler found the permission gone (<see cref="ExchangeKitCommandCall.IsStillPermitted"/>).</summary>
    Public Shared Function NotPermitted() As ExchangeKitCommandReply
        Return New ExchangeKitCommandReply(RemoteControlAnswer.FromRefusal(RemoteControlRefusal.NotPermitted))
    End Function
End Class

''' <summary>A command the host declares. Names are lower-case words ("panel open"); "commands" and "device power-cancel" are
''' the kit's own.</summary>
Public NotInheritable Class ExchangeKitHostCommand
    Public Property Name As String = ""
    Public Property Summary As String = ""
    Public Property Title As String = ""
    Public Property Risk As ExchangeKitCommandRisk = ExchangeKitCommandRisk.Safe
    ''' <summary>True: the person confirms on this device every time, whatever the access says.</summary>
    Public Property ConfirmOnDevice As Boolean
    Public Property Args As IReadOnlyList(Of ExchangeKitCommandArg) = Array.Empty(Of ExchangeKitCommandArg)()
    ''' <summary>How long a controller should wait; 0 is the default of 30 seconds.</summary>
    Public Property TimeoutMs As Integer
    Public Property Run As Func(Of ExchangeKitCommandCall, CancellationToken, Task(Of ExchangeKitCommandReply))
End Class

''' <summary>A question for the person on this device. The host words it.</summary>
Public NotInheritable Class ExchangeKitCommandConsent
    Public ReadOnly Property ControllerDeviceId As String
    Public ReadOnly Property ControllerName As String
    Public ReadOnly Property Command As String
    Public ReadOnly Property ArgsJson As String
    Public ReadOnly Property Risk As ExchangeKitCommandRisk

    Friend Sub New(request As RemoteControlConsentRequest)
        ControllerDeviceId = request.ControllerDeviceId
        ControllerName = request.ControllerDeviceName
        Command = request.Verb
        ArgsJson = request.ArgsJson
        Risk = CType(request.Risk, ExchangeKitCommandRisk)
    End Sub
End Class

''' <summary>What the host listens with.</summary>
Public NotInheritable Class ExchangeKitListenerOptions
    Public Property Commands As IReadOnlyList(Of ExchangeKitHostCommand) = Array.Empty(Of ExchangeKitHostCommand)()
    ''' <summary>Asks the person; True runs. Nothing declines every question. The token is cancelled after 60 seconds.</summary>
    Public Property Confirm As Func(Of ExchangeKitCommandConsent, CancellationToken, Task(Of Boolean))
    ''' <summary>The host's version, told to a controller that lists the commands.</summary>
    Public Property Version As String = ""
End Class

''' <summary>A device of the account that may be given access to this host's commands.</summary>
Public NotInheritable Class ExchangeKitController
    Public ReadOnly Property DeviceId As String
    Public ReadOnly Property Name As String
    Public ReadOnly Property IsAllowed As Boolean
    ''' <summary>The access to each declared command, by name.</summary>
    Public ReadOnly Property Access As IReadOnlyDictionary(Of String, ExchangeKitCommandAccess)

    Friend Sub New(deviceId As String, name As String, isAllowed As Boolean, access As IReadOnlyDictionary(Of String, ExchangeKitCommandAccess))
        Me.DeviceId = deviceId
        Me.Name = name
        Me.IsAllowed = isAllowed
        Me.Access = access
    End Sub
End Class

''' <summary>This host takes commands until disposed. Nobody may ask anything until <see cref="Allow"/> names them.</summary>
Public NotInheritable Class ExchangeKitCommandListener
    Implements IDisposable

    Private ReadOnly _client As ExchangeKitClient
    Private ReadOnly _held As ExchangeKitClient.SessionUse
    Friend ReadOnly Target As ExchangeCommandTarget
    Private ReadOnly _catalogue As RemoteControlVerbCatalogue
    Private _closed As Integer

    Friend Sub New(client As ExchangeKitClient, held As ExchangeKitClient.SessionUse, target As ExchangeCommandTarget,
                   catalogue As RemoteControlVerbCatalogue)
        _client = client
        _held = held
        Me.Target = target
        _catalogue = catalogue
    End Sub

    ''' <summary>True when the server was told that this device takes commands. False (offline, a server without pairing) is
    ''' tried again by the session.</summary>
    Public ReadOnly Property IsDeclared As Boolean
        Get
            Return Not _held.Session.IsCommandDeclarationDue()
        End Get
    End Property

    ''' <summary>The other devices of the account that hold a key; empty while the server is not reached.</summary>
    Public Function ListControllers() As IReadOnlyList(Of ExchangeKitController)
        Dim settings As RemoteControlSettings = Target.Snapshot()
        Dim verbs As IReadOnlyList(Of RemoteControlVerbInfo) = _catalogue.Verbs()
        Return Devices().Select(Function(d)
                                    Dim grant As RemoteControlGrant = settings.Controller(Target.EntryId, d.DeviceId)
                                    If grant IsNot Nothing AndAlso Not String.Equals(grant.KeyId, d.KeyId, StringComparison.Ordinal) Then grant = Nothing
                                    Dim access As New Dictionary(Of String, ExchangeKitCommandAccess)(StringComparer.Ordinal)
                                    For Each verb As RemoteControlVerbInfo In verbs
                                        access(verb.Name) = If(grant Is Nothing, ExchangeKitCommandAccess.NoAccess,
                                                               CType(grant.LevelFor(verb, verbs), ExchangeKitCommandAccess))
                                    Next
                                    Return New ExchangeKitController(d.DeviceId, d.DeviceName, grant IsNot Nothing, access)
                                End Function).ToList().AsReadOnly()
    End Function

    ''' <summary>The person's act: this device may ask. Its safe commands run at once, every other one has no access until
    ''' <see cref="SetAccess"/> gives it. False when the device is not listed or the choice could not be stored.</summary>
    Public Function Allow(deviceId As String) As Boolean
        Dim device As RemoteControlDirectoryDevice = Devices().FirstOrDefault(Function(d) String.Equals(d.DeviceId, deviceId, StringComparison.Ordinal))
        If device Is Nothing Then Return False
        Return Target.UpdateSettings(Function(s) s.WithControllerOrDrop(Target.EntryId,
            RemoteControlGrant.NewController(device.DeviceId, device.KeyId, device.DeviceName, _catalogue.Verbs())))
    End Function

    ''' <summary>Changes one command's access for an allowed device.</summary>
    Public Function SetAccess(deviceId As String, command As String, access As ExchangeKitCommandAccess) As Boolean
        Dim verb As RemoteControlVerbInfo = _catalogue.TryGet(command)
        If verb Is Nothing OrElse Target.Snapshot().Controller(Target.EntryId, deviceId) Is Nothing Then Return False
        Return Target.UpdateSettings(Function(s)
                                         Dim grant As RemoteControlGrant = s.Controller(Target.EntryId, deviceId)
                                         If grant Is Nothing Then Return s
                                         Return s.WithControllerOrDrop(Target.EntryId,
                                             grant.WithVerb(verb, CType(access, RemoteControlGrantLevel), _catalogue.Verbs()))
                                     End Function)
    End Function

    ''' <summary>Takes the device's access away.</summary>
    Public Function Remove(deviceId As String) As Boolean
        Return Target.UpdateSettings(Function(s) s.WithoutController(Target.EntryId, deviceId))
    End Function

    Private Function Devices() As IReadOnlyList(Of RemoteControlDirectoryDevice)
        Dim live As ExchangeControlSession = _held.Session.LiveControlSession()
        If live Is Nothing Then Return Array.Empty(Of RemoteControlDirectoryDevice)()
        Dim channel As New ExchangeSessionCommandChannel(live)
        Dim listed As IReadOnlyList(Of RemoteControlDirectoryDevice) = channel.DirectoryDevices()
        If listed Is Nothing Then Return Array.Empty(Of RemoteControlDirectoryDevice)()
        Return listed.Where(Function(d) d.HoldsE2e AndAlso d.KeyId.Length > 0 AndAlso
                                 Not String.Equals(d.DeviceId, channel.OwnDeviceId, StringComparison.Ordinal)).ToList().AsReadOnly()
    End Function

    ''' <summary>The person turned listening off: the declaration is withdrawn from the server, then the listener closes.</summary>
    Public Async Function StopAsync(Optional ct As CancellationToken = Nothing) As Task
        If Volatile.Read(_closed) <> 0 Then Return
        Dim failure As ExceptionDispatchInfo = Nothing
        Try
            _client.SetListening(False)
            Await _held.Session.RefreshDeclarationAsync(ct).ConfigureAwait(False)
        Catch ex As Exception
            failure = ExceptionDispatchInfo.Capture(ex)
        End Try
        Try
            Await CloseAsync().ConfigureAwait(False)
        Catch When failure IsNot Nothing
            ' Keep the original declaration error or cancellation.
        End Try
        failure?.Throw()
    End Function

    ''' <summary>Stops taking commands and waits for shutdown if this listener is the last session user.</summary>
    Public Sub Dispose() Implements IDisposable.Dispose
        CloseAsync().GetAwaiter().GetResult()
    End Sub

    Friend Async Function CloseAsync() As Task
        If Interlocked.Exchange(_closed, 1) <> 0 Then Return
        Dim failure As ExceptionDispatchInfo = Nothing
        Try
            _client.ClearListener(Me)
            Target.Dispose()
        Catch ex As Exception
            failure = ExceptionDispatchInfo.Capture(ex)
        End Try
        Try
            Await _held.CloseAsync().ConfigureAwait(False)
        Catch When failure IsNot Nothing
            ' Keep the original listener shutdown error.
        End Try
        failure?.Throw()
    End Function
End Class

Partial Public NotInheritable Class ExchangeKitClient

    Private ReadOnly _sessionGate As New Object()
    Private ReadOnly _sessions As New Dictionary(Of String, SharedSession)(StringComparer.Ordinal)
    Private ReadOnly _hooks As New Dictionary(Of String, KitSessionHooks)(StringComparer.Ordinal)
    Private ReadOnly _commandSwitch As New KitCommandSwitch()
    Private _listener As ExchangeKitCommandListener
    Private _starting As Boolean

    Private Sub WireCommands()
        _ports.CommandSwitch = _commandSwitch
        _ports.CommandDeclared = New KitDeclaredStore(_commandSwitch)
        _ports.SessionHooks = Function(entry) HooksFor(entry.Id)
    End Sub

    ' ---- one control stream per device: every call and the listener share the entry's session ------------------

    Private NotInheritable Class SharedSession
        Public Session As ExchangeEntrySession
        Public Lease As IDisposable
        Public Users As Integer
        Public Closing As TaskCompletionSource
    End Class

    Friend NotInheritable Class SessionUse
        Private _release As Func(Of Task)
        Friend ReadOnly Session As ExchangeEntrySession

        Friend Sub New(session As ExchangeEntrySession, release As Func(Of Task))
            Me.Session = session
            _release = release
        End Sub

        Friend Function CloseAsync() As Task
            Dim release As Func(Of Task) = Interlocked.Exchange(_release, Nothing)
            Return If(release Is Nothing, Task.CompletedTask, release.Invoke())
        End Function
    End Class

    Private Async Function AcquireAsync(entry As ExchangeEntry, ct As CancellationToken) As Task(Of SessionUse)
        Do
            Dim closing As Task
            SyncLock _sessionGate
                Dim held As SharedSession = Nothing
                If Not _sessions.TryGetValue(entry.Id, held) Then
                    held = New SharedSession With {.Session = New ExchangeEntrySession(entry, _ports)}
                    held.Lease = held.Session.Lease()
                    _sessions(entry.Id) = held
                End If
                If held.Closing Is Nothing Then
                    held.Users += 1
                    Return New SessionUse(held.Session, Function() ReleaseAsync(entry.Id, held))
                End If
                closing = held.Closing.Task
            End SyncLock
            Await closing.WaitAsync(ct).ConfigureAwait(False)
        Loop
    End Function

    Private Async Function ReleaseAsync(entryId As String, held As SharedSession) As Task
        SyncLock _sessionGate
            held.Users -= 1
            If held.Users > 0 Then Return
            held.Closing = New TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)
        End SyncLock
        Try
            Await held.Session.CloseAsync(held.Lease).ConfigureAwait(False)
        Finally
            SyncLock _sessionGate
                _sessions.Remove(entryId)
            End SyncLock
            held.Closing.TrySetResult()
        End Try
    End Function

    Private Async Function WithSessionAsync(Of TResult)(entry As ExchangeEntry, ct As CancellationToken,
                                                         operation As Func(Of ExchangeEntrySession, Task(Of TResult))) As Task(Of TResult)
        Dim held As SessionUse = Await AcquireAsync(entry, ct).ConfigureAwait(False)
        Dim result As TResult = Nothing
        Dim failure As ExceptionDispatchInfo = Nothing
        Try
            result = Await operation.Invoke(held.Session).ConfigureAwait(False)
        Catch ex As Exception
            failure = ExceptionDispatchInfo.Capture(ex)
        End Try
        Try
            Await held.CloseAsync().ConfigureAwait(False)
        Catch When failure IsNot Nothing
            ' Preserve the operation error or cancellation after cleanup.
        End Try
        failure?.Throw()
        Return result
    End Function

    Private Function HooksFor(entryId As String) As KitSessionHooks
        SyncLock _hooks
            Dim hooks As KitSessionHooks = Nothing
            If Not _hooks.TryGetValue(entryId, hooks) Then
                hooks = New KitSessionHooks(Me, entryId)
                _hooks(entryId) = hooks
            End If
            Return hooks
        End SyncLock
    End Function

    ''' <summary>Routes the two command frames of one entry's sessions.</summary>
    Private NotInheritable Class KitSessionHooks
        Implements IExchangeSessionHooks

        Private ReadOnly _client As ExchangeKitClient
        Private ReadOnly _entryId As String
        Private ReadOnly _gate As New Object()
        Private _session As ExchangeControlSession
        Private _carrier As ExchangeSessionCommandCarrier

        Friend Sub New(client As ExchangeKitClient, entryId As String)
            _client = client
            _entryId = entryId
        End Sub

        ''' <summary>The carrier of this live session; the one of an earlier session ends its waits.</summary>
        Friend Function CarrierFor(session As ExchangeControlSession) As ExchangeSessionCommandCarrier
            SyncLock _gate
                If Not Object.ReferenceEquals(session, _session) Then
                    _carrier?.Dispose()
                    _session = session
                    _carrier = New ExchangeSessionCommandCarrier(session, log:=Sub(line) ExchangeHost.Current.Log(line))
                End If
                Return _carrier
            End SyncLock
        End Function

        Public Async Function OnWelcomeAsync(session As ExchangeControlSession, ct As CancellationToken) As Task Implements IExchangeSessionHooks.OnWelcomeAsync
            If session IsNot Nothing Then
                RemoveHandler session.DirectoryChanged, AddressOf OnDirectoryChanged
                AddHandler session.DirectoryChanged, AddressOf OnDirectoryChanged
            End If
            Await _client.OnPublishWelcomeAsync(_entryId, session, ct).ConfigureAwait(False)
        End Function

        Public Sub OnMessage(session As ExchangeControlSession, message As ExchangeEnvelope) Implements IExchangeSessionHooks.OnMessage
            If session Is Nothing OrElse message Is Nothing Then Return
            If message.Is(ExchangeEnvelopeTypes.CommandResult) Then
                Dim carrier As ExchangeSessionCommandCarrier
                SyncLock _gate
                    carrier = _carrier
                End SyncLock
                carrier?.HandleResult(message)
            ElseIf message.Is(ExchangeEnvelopeTypes.CommandRequest) Then
                Dim listener As ExchangeKitCommandListener = _client.ListenerOf(_entryId)
                ' queued; the target answers on its own task
                If listener IsNot Nothing Then listener.Target.HandleRequestAsync(session, message, CancellationToken.None)
            ElseIf message.Is(ExchangeEnvelopeTypes.FileArrived) Then
                ' FMSWIN-0938: the wake signal of the kit's file receive
                _client.RaiseFilesArriving(_entryId)
            ElseIf message.Is(ExchangeEnvelopeTypes.Open) Then
                ' FMSWIN-0957: splice an incoming resource tunnel to the host's worker
                _client.HandleOpen(_entryId, session, message)
            End If
        End Sub

        Private Sub OnDirectoryChanged(sender As Object, e As EventArgs)
            Dim session As ExchangeControlSession = TryCast(sender, ExchangeControlSession)
            Dim listener As ExchangeKitCommandListener = _client.ListenerOf(_entryId)
            If session IsNot Nothing AndAlso listener IsNot Nothing Then listener.Target.OnDirectoryChanged(session)
        End Sub
    End Class

    ' ---- asking another device ----------------------------------------------------------------------------------

    ''' <summary>The account's other devices that take remote commands.</summary>
    Public Async Function ListCommandTargetsAsync(entryId As String, timeoutMs As Integer,
                                                  Optional ct As CancellationToken = Nothing) As Task(Of IReadOnlyList(Of ExchangeKitCommandTarget))
        Dim entry As ExchangeEntry = EntryOf(entryId)
        Return Await WithSessionAsync(Of IReadOnlyList(Of ExchangeKitCommandTarget))(entry, ct, Async Function(session)
            Dim live As ExchangeControlSession = Await LiveAsync(session, timeoutMs, ct).ConfigureAwait(False)
            If live Is Nothing Then Throw New InvalidOperationException("no device list: the server was not reached")
            Return TargetsOf(live).Select(Function(d) New ExchangeKitCommandTarget(d)).ToList().AsReadOnly()
        End Function).ConfigureAwait(False)
    End Function

    ''' <summary>What one device offers to be asked. Throws <see cref="InvalidOperationException"/> with the reason token when
    ''' the device did not give the list.</summary>
    ''' <param name="language">The language of the captions ("uk"), "" for the device's own choice. A device that does not take
    ''' the option answers bad-argument, so it is sent only when given.</param>
    Public Async Function GetRemoteCommandsAsync(entryId As String, targetDeviceId As String, timeoutMs As Integer,
                                                 Optional language As String = "",
                                                 Optional ct As CancellationToken = Nothing) As Task(Of IReadOnlyList(Of ExchangeKitRemoteCommand))
        Dim args As String = If(String.IsNullOrEmpty(language), "", "{""lang"":""" & JsonEncodedText.Encode(language).ToString() & """}")
        Dim result As ExchangeKitCommandResult = Await RunCommandAsync(entryId, targetDeviceId, "commands", args, timeoutMs, Nothing, ct).ConfigureAwait(False)
        If result.Status <> ExchangeKitCommandStatus.Done Then Throw New InvalidOperationException("no command list: " & result.Status.ToString() & " " & result.Reason)
        Dim manifest As RemoteControlOfferedManifest = RemoteControlOfferedManifest.Parse(result.DataJson)
        If manifest Is Nothing Then Throw New InvalidOperationException("no command list: unreadable answer")
        Return manifest.Verbs.Select(Function(v) New ExchangeKitRemoteCommand(v)).ToList().AsReadOnly()
    End Function

    ''' <summary>Asks one device to run one command and waits for its answer, its person's confirmation included. Before a
    ''' command whose risk is above reads-user-data the host asks its own person. No answer in time is
    ''' <see cref="ExchangeKitCommandStatus.Failed"/> with reason `timeout`: the outcome is not proven.</summary>
    ''' <param name="argsJson">One JSON object, or "".</param>
    ''' <param name="timeoutMs">The longest the wait for the account's directory takes.</param>
    ''' <param name="command">The entry of <see cref="GetRemoteCommandsAsync"/>, for the wait its own time limit needs.</param>
    Public Async Function RunCommandAsync(entryId As String, targetDeviceId As String, commandName As String, argsJson As String,
                                          timeoutMs As Integer, Optional command As ExchangeKitRemoteCommand = Nothing,
                                          Optional ct As CancellationToken = Nothing) As Task(Of ExchangeKitCommandResult)
        If String.IsNullOrWhiteSpace(commandName) Then Throw New ArgumentException("a command is required", NameOf(commandName))
        Dim args As List(Of RemoteControlArg) = ArgsOf(argsJson)
        Dim entry As ExchangeEntry = EntryOf(entryId)
        Return Await WithSessionAsync(Of ExchangeKitCommandResult)(entry, ct, Async Function(session)
            Dim live As ExchangeControlSession = Await LiveAsync(session, timeoutMs, ct).ConfigureAwait(False)
            If live Is Nothing Then Return New ExchangeKitCommandResult(RemoteControlAnswer.Failed("unavailable", Nothing))
            Dim target As RemoteControlTargetDevice = TargetsOf(live).FirstOrDefault(Function(d) String.Equals(d.DeviceId, targetDeviceId, StringComparison.Ordinal))
            If target Is Nothing Then Throw New ArgumentException("no such command target", NameOf(targetDeviceId))

            Dim isPower As Boolean = command IsNot Nothing AndAlso command.Risk = ExchangeKitCommandRisk.DevicePower
            Dim delaySeconds As Integer = 0
            Dim delay As RemoteControlArg = args.FirstOrDefault(Function(a) a.Name = "delay-seconds")
            If isPower AndAlso delay IsNot Nothing Then Integer.TryParse(delay.RawJson.Trim(""""c), delaySeconds)
            Dim verbTimeoutMs As Integer = If(command Is Nothing, 0, command.TimeoutMs)
            Dim ask As New RemoteControlAsk(target, commandName, args, ExchangeIds.NewId(), DateTimeOffset.UtcNow,
                                            RemoteControlLimits.TtlDefaultSeconds, verbTimeoutMs, isPower, delaySeconds)
            Dim sent As RemoteControlSendOutcome = Await RemoteControlController.SendAsync(
                HooksFor(entry.Id).CarrierFor(live), ask,
                RemoteControlWaits.ServerWaitMs(verbTimeoutMs, isPower, delaySeconds), DateTimeOffset.UtcNow, ct).ConfigureAwait(False)
            Return New ExchangeKitCommandResult(sent.Answer)
        End Function).ConfigureAwait(False)
    End Function

    Private Async Function LiveAsync(session As ExchangeEntrySession, timeoutMs As Integer, ct As CancellationToken) As Task(Of ExchangeControlSession)
        Await DirectoryOfAsync(session, timeoutMs, ct).ConfigureAwait(False)
        Dim live As ExchangeControlSession = session.LiveControlSession()
        If live Is Nothing OrElse Not live.Model.HasSnapshot Then Return Nothing
        Return live
    End Function

    Private Shared Function TargetsOf(live As ExchangeControlSession) As IEnumerable(Of RemoteControlTargetDevice)
        Dim ownId As String = live.Sealed.OwnDeviceId
        Dim facts As IReadOnlyList(Of RemoteControlTargetFact) = ExchangeSessionCommandCarrier.TargetFactsOf(live)
        Return RemoteControlControllerDevices.List(facts, Nothing).Where(Function(d) Not String.Equals(d.DeviceId, ownId, StringComparison.Ordinal))
    End Function

    Private Shared Function ArgsOf(argsJson As String) As List(Of RemoteControlArg)
        Dim args As New List(Of RemoteControlArg)()
        If String.IsNullOrWhiteSpace(argsJson) Then Return args
        Try
            Using doc As JsonDocument = JsonDocument.Parse(argsJson)
                If doc.RootElement.ValueKind <> JsonValueKind.Object Then Throw New ArgumentException("one JSON object is required", NameOf(argsJson))
                For Each member As JsonProperty In doc.RootElement.EnumerateObject()
                    args.Add(New RemoteControlArg(member.Name, member.Value.GetRawText()))
                Next
            End Using
        Catch ex As JsonException
            Throw New ArgumentException("not JSON", NameOf(argsJson))
        End Try
        Return args
    End Function

    ' ---- the host's own commands --------------------------------------------------------------------------------

    ''' <summary>Starts taking the host's commands from the account's other devices and tells the server so. Call it only while
    ''' the person's own switch for this is on (it is off until they turn it on). One listener per client. What each device may
    ''' ask is kept beside the entry's token.</summary>
    Public Async Function StartListeningAsync(entryId As String, options As ExchangeKitListenerOptions, timeoutMs As Integer,
                                              Optional ct As CancellationToken = Nothing) As Task(Of ExchangeKitCommandListener)
        If options Is Nothing Then Throw New ArgumentNullException(NameOf(options))
        Dim commands As List(Of ExchangeKitHostCommand) = Checked(options.Commands)
        Dim entry As ExchangeEntry = EntryOf(entryId)
        SyncLock _sessionGate
            If _starting OrElse _listener IsNot Nothing Then Throw New InvalidOperationException("already listening")
            _starting = True
        End SyncLock
        Dim held As SessionUse = Nothing
        Dim listener As ExchangeKitCommandListener = Nothing
        Dim pendingFailure As ExceptionDispatchInfo = Nothing
        Dim pendingClose As Task = Nothing
        Try
            Dim infos As New List(Of RemoteControlVerbInfo) From {
                New RemoteControlVerbInfo("commands", RemoteControlRisk.Safe, RemoteControlConfirm.Grant, {"lang"})}
            infos.AddRange(commands.Select(Function(c) New RemoteControlVerbInfo(c.Name, CType(c.Risk, RemoteControlRisk),
                If(c.ConfirmOnDevice, RemoteControlConfirm.Device, RemoteControlConfirm.Grant), c.Args.Select(Function(a) a.Name))))
            Dim catalogue As New RemoteControlVerbCatalogue(infos)

            held = Await AcquireAsync(entry, ct).ConfigureAwait(False)
            Dim live As ExchangeControlSession = Await LiveAsync(held.Session, timeoutMs, ct).ConfigureAwait(False)
            If live Is Nothing Then Throw New InvalidOperationException("the server was not reached")

            Dim folder As String = Path.Combine(ExchangeCredentialStore.DefaultDirectory(), "entries", entry.Id)
            Dim runner As New KitRunner(commands, options.Version)
            Dim target As New ExchangeCommandTarget(entry.Id, New ExchangeCommandPorts With {
                .Store = New ExchangeCommandSettingsStore(folder),
                .Ring = New RemoteControlRing(New ExchangeCommandRingFile(folder)),
                .PersonLog = New ExchangeCommandLogFile(folder),
                .Catalogue = catalogue,
                .Switch = _commandSwitch,
                .Runner = runner,
                .Prompt = If(options.Confirm Is Nothing, Nothing, New KitPrompt(options.Confirm)),
                .Log = _ports.Log})
            listener = New ExchangeKitCommandListener(Me, held, target, catalogue)
            SyncLock _sessionGate
                _listener = listener
            End SyncLock
            SetListening(True)
            target.OnDirectoryChanged(live)
            Await held.Session.RefreshDeclarationAsync(ct).ConfigureAwait(False)
            Return listener
        Catch ex As Exception
            pendingFailure = ExceptionDispatchInfo.Capture(ex)
            pendingClose = If(listener IsNot Nothing, listener.CloseAsync(), held?.CloseAsync())
        Finally
            SyncLock _sessionGate
                _starting = False
            End SyncLock
        End Try
        If pendingClose IsNot Nothing Then
            Try
                Await pendingClose.ConfigureAwait(False)
            Catch
                ' Preserve the listener startup error or cancellation.
            End Try
        End If
        pendingFailure.Throw()
        Return Nothing
    End Function

    Private Shared Function Checked(commands As IReadOnlyList(Of ExchangeKitHostCommand)) As List(Of ExchangeKitHostCommand)
        Dim list As List(Of ExchangeKitHostCommand) = If(commands, Array.Empty(Of ExchangeKitHostCommand)()).ToList()
        Dim seen As New HashSet(Of String)({"commands", "device power-cancel"}, StringComparer.Ordinal)
        For Each c As ExchangeKitHostCommand In list
            If c Is Nothing OrElse String.IsNullOrWhiteSpace(c.Name) OrElse c.Name.Length > RemoteControlLimits.MaxVerbLength OrElse c.Run Is Nothing Then
                Throw New ArgumentException("a command needs a name and a handler", NameOf(commands))
            End If
            If Not seen.Add(c.Name) Then Throw New ArgumentException("the command name is taken: " & c.Name, NameOf(commands))
            If c.Risk = ExchangeKitCommandRisk.DevicePower Then Throw New ArgumentException("a power command cannot be declared: " & c.Name, NameOf(commands))
            If c.Args Is Nothing OrElse c.Args.Any(Function(a) a Is Nothing OrElse String.IsNullOrWhiteSpace(a.Name)) Then
                Throw New ArgumentException("every argument needs a name: " & c.Name, NameOf(commands))
            End If
        Next
        Return list
    End Function

    Friend Sub SetListening(isOn As Boolean)
        _commandSwitch.Set(isOn)
    End Sub

    Friend Sub ClearListener(listener As ExchangeKitCommandListener)
        SyncLock _sessionGate
            If Not Object.ReferenceEquals(_listener, listener) Then Return
            _listener = Nothing
        End SyncLock
        SetListening(False)
    End Sub

    Private Function ListenerOf(entryId As String) As ExchangeKitCommandListener
        SyncLock _sessionGate
            If _listener Is Nothing OrElse Not String.Equals(_listener.Target.EntryId, entryId, StringComparison.Ordinal) Then Return Nothing
            Return _listener
        End SyncLock
    End Function

    ''' <summary>The switch as the listener leaves it. Untouched (no listener yet in this run) it changes no declaration.</summary>
    Private NotInheritable Class KitCommandSwitch
        Implements IExchangeCommandSwitch

        Private _state As Integer   ' 0 untouched, 1 on, 2 off

        Public Event Changed As EventHandler Implements IExchangeCommandSwitch.Changed

        Public ReadOnly Property IsOn As Boolean Implements IExchangeCommandSwitch.IsOn
            Get
                Return Volatile.Read(_state) = 1
            End Get
        End Property

        Friend ReadOnly Property IsSet As Boolean
            Get
                Return Volatile.Read(_state) <> 0
            End Get
        End Property

        Friend Sub [Set](isOn As Boolean)
            Dim state As Integer = If(isOn, 1, 2)
            If Interlocked.Exchange(_state, state) <> state Then RaiseEvent Changed(Me, EventArgs.Empty)
        End Sub
    End Class

    ''' <summary>The devices that declared `command-v1`, one value in the host's registry key.</summary>
    Private NotInheritable Class KitDeclaredStore
        Implements IExchangeCommandDeclaredStore

        Private Const ValueName As String = "Exchange_CommandDeclaredKit"

        Private ReadOnly _switch As KitCommandSwitch
        Private ReadOnly _port As IExchangeSettingsPort = New ExchangeRegistrySettings()
        Private ReadOnly _gate As New Object()

        Friend Sub New(commandSwitch As KitCommandSwitch)
            _switch = commandSwitch
        End Sub

        Private Function Read() As List(Of String)
            Return If(_port.GetValue(ValueName), "").Split({","c}, StringSplitOptions.RemoveEmptyEntries).ToList()
        End Function

        Public Function IsDeclared(deviceId As String) As Boolean Implements IExchangeCommandDeclaredStore.IsDeclared
            If Not _switch.IsSet Then Return False
            SyncLock _gate
                Return Read().Contains(deviceId)
            End SyncLock
        End Function

        Public Sub Record(deviceId As String, declared As Boolean) Implements IExchangeCommandDeclaredStore.Record
            If String.IsNullOrEmpty(deviceId) Then Return
            SyncLock _gate
                Dim list As List(Of String) = Read()
                If list.Contains(deviceId) = declared Then Return
                If declared Then list.Add(deviceId) Else list.Remove(deviceId)
                Try
                    If list.Count = 0 Then _port.DeleteValue(ValueName) Else _port.SetValue(ValueName, String.Join(",", list))
                Catch ex As Exception When TypeOf ex Is System.Security.SecurityException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is IOException
                    ' asked again at the next session start: the refresh is idempotent
                End Try
            End SyncLock
        End Sub

        Public Sub Forget(deviceId As String) Implements IExchangeCommandDeclaredStore.Forget
            Record(deviceId, False)
        End Sub
    End Class

    Private NotInheritable Class KitPrompt
        Implements IRemoteControlConsentPrompt

        Private ReadOnly _confirm As Func(Of ExchangeKitCommandConsent, CancellationToken, Task(Of Boolean))

        Friend Sub New(confirm As Func(Of ExchangeKitCommandConsent, CancellationToken, Task(Of Boolean)))
            _confirm = confirm
        End Sub

        Public Function AskAsync(request As RemoteControlConsentRequest, ct As CancellationToken) As Task(Of Boolean) Implements IRemoteControlConsentPrompt.AskAsync
            Return _confirm.Invoke(New ExchangeKitCommandConsent(request), ct)
        End Function
    End Class

    ''' <summary>Runs the host's handlers and answers `commands` with what the host declared.</summary>
    Private NotInheritable Class KitRunner
        Implements IRemoteControlVerbRunner, IRemoteControlCommandsWithAccess

        Private ReadOnly _commands As Dictionary(Of String, ExchangeKitHostCommand)
        Private ReadOnly _ordered As List(Of ExchangeKitHostCommand)
        Private ReadOnly _version As String

        Friend Sub New(commands As List(Of ExchangeKitHostCommand), version As String)
            _ordered = commands
            _commands = commands.ToDictionary(Function(c) c.Name, StringComparer.Ordinal)
            _version = If(version, "")
        End Sub

        Public Async Function RunAsync(verb As String, argsJson As String, controller As RemoteControlControllerRef, ct As CancellationToken,
                                       Optional stillPermitted As Func(Of Boolean) = Nothing) As Task(Of RemoteControlAnswer) Implements IRemoteControlVerbRunner.RunAsync
            Dim command As ExchangeKitHostCommand = Nothing
            If Not _commands.TryGetValue(verb, command) Then Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.UnknownVerb)
            Dim reply As ExchangeKitCommandReply = Await command.Run.Invoke(
                New ExchangeKitCommandCall(verb, argsJson, controller, stillPermitted), ct).ConfigureAwait(False)
            ' Nothing is answered as failed by the target
            Return reply?.Answer
        End Function

        Public Function RunCommandsAsync(argsJson As String, controller As RemoteControlControllerRef, accessOf As Func(Of String, String),
                                         ct As CancellationToken) As Task(Of RemoteControlAnswer) Implements IRemoteControlCommandsWithAccess.RunCommandsAsync
            Using stream As New MemoryStream()
                Using writer As New Utf8JsonWriter(stream)
                    writer.WriteStartObject()
                    writer.WriteString("product", ExchangeHost.Current.Product)
                    writer.WriteString("cliVersion", _version)
                    writer.WriteStartArray("commands")
                    WriteCommand(writer, New ExchangeKitHostCommand With {.Name = "commands",
                        .Args = {New ExchangeKitCommandArg With {.Name = "lang"}}}, accessOf)
                    For Each command As ExchangeKitHostCommand In _ordered
                        WriteCommand(writer, command, accessOf)
                    Next
                    writer.WriteEndArray()
                    writer.WriteEndObject()
                End Using
                Return Task.FromResult(RemoteControlAnswer.Done(Encoding.UTF8.GetString(stream.ToArray())))
            End Using
        End Function

        Private Shared Sub WriteCommand(writer As Utf8JsonWriter, command As ExchangeKitHostCommand, accessOf As Func(Of String, String))
            writer.WriteStartObject()
            writer.WriteString("name", command.Name)
            writer.WriteString("summary", If(command.Summary, ""))
            writer.WriteString("risk", RemoteControlRisks.Token(CType(command.Risk, RemoteControlRisk)))
            writer.WriteNumber("timeoutMs", command.TimeoutMs)
            writer.WriteStartObject("remote")
            writer.WriteString("confirm", If(command.ConfirmOnDevice, "device", "grant"))
            If Not String.IsNullOrEmpty(command.Title) Then writer.WriteString("title", command.Title)
            writer.WriteString("access", accessOf.Invoke(command.Name))
            writer.WriteEndObject()
            writer.WriteStartArray("args")
            For Each arg As ExchangeKitCommandArg In command.Args
                writer.WriteStartObject()
                writer.WriteString("name", arg.Name)
                writer.WriteString("kind", If(arg.Kind, "string"))
                writer.WriteBoolean("required", arg.Required)
                If Not String.IsNullOrEmpty(arg.Title) Then writer.WriteString("title", arg.Title)
                If arg.Values IsNot Nothing AndAlso arg.Values.Count > 0 Then
                    writer.WriteStartArray("values")
                    For Each value As String In arg.Values
                        writer.WriteStringValue(value)
                    Next
                    writer.WriteEndArray()
                End If
                If Not String.IsNullOrEmpty(arg.DefaultValue) Then writer.WriteString("default", arg.DefaultValue)
                writer.WriteEndObject()
            Next
            writer.WriteEndArray()
            writer.WriteEndObject()
        End Sub
    End Class

End Class
