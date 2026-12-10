#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks
Imports Xunit

''' <summary>
''' FMSWIN-0625 P4 - the Drive command carrier's target half (DEVICE-EXCHANGE 1.30 items HH to HJ of DRIVE-COMMAND-2026-12-04), over the
''' real sealed boxes and a real <see cref="ExchangeCommandTarget"/>: a sealed COMMAND_REQUEST runs its verb and is answered by a
''' COMMAND_RESULT packet addressed to the controller the box named (never the request manifest's sender); a box that does not open is
''' refused `sealed-failed`, nothing runs and the packet stays for its expiry; the target deletes a request once it has written its answer;
''' trust on first use pins the `e2eKey` of a Drive device record that declares `e2e-v1`, and a changed key never replaces the pin.
''' </summary>
Public Class ExchangeDriveCommandChannelTests

    Private Const TargetId As String = "AAAAAAAAAAAAAAAAAAAAAA"
    Private Const ControllerId As String = "BBBBBBBBBBBBBBBBBBBBBA"
    Private Const ThirdId As String = "CCCCCCCCCCCCCCCCCCCCCA"

        ''' <summary>The target program: a real command target over memory ports, the controller ticked with its real key.</summary>
    Private NotInheritable Class TargetProgram

        Public ReadOnly TargetKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
        Public ReadOnly ControllerKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
        Public ReadOnly Runner As New CountingRunner()
        Public ReadOnly PersonLog As New MemoryRemoteControlLogSink()
        Public ReadOnly ExchangeLog As New List(Of String)()
        Public ReadOnly Trust As New ExchangeMemorySealedTrustStore()
        Public ReadOnly Target As ExchangeCommandTarget

        Public Sub New()
            Dim scalar As Byte() = TargetKey.ExportPrivateScalar()
            Dim store As New MemoryRemoteControlStore()
            store.Save(RemoteControlSettings.Off.WithListening(True).TickController(RemoteControlTestKit.KitEntryId, ControllerId, ControllerKey.Kem, "Phone"))
            Dim ports As New ExchangeCommandPorts() With {
                .Store = store,
                .Ring = New RemoteControlRing(New MemoryRemoteControlRingStorage()),
                .PersonLog = PersonLog,
                .Catalogue = RemoteControlTestKit.Catalogue(),
                .Switch = New ExchangeMemoryCommandSwitch(True),
                .Runner = Runner,
                .Prompt = New ScriptedPrompt(),
                .Clock = Function() RemoteControlTestKit.Now0,
                .Log = Sub(line As String) ExchangeLog.Add(line)}
            Target = New ExchangeCommandTarget(RemoteControlTestKit.KitEntryId, ports)
            LoadKey = Function() ExchangeDeviceKey.FromPrivateScalar(scalar)
        End Sub

        ''' <summary>This device's key for one use, a fresh object each call (the caller disposes it).</summary>
        Public ReadOnly LoadKey As Func(Of ExchangeDeviceKey)

        ''' <summary>The `command-request` box a controller would send: sealed to the target with the context command:&lt;requestId&gt;.</summary>
        Public Function Box(clearJson As String, requestId As String, Optional senderId As String = ControllerId,
                           Optional senderKey As ExchangeDeviceKey = Nothing, Optional recipientKey As ExchangeDeviceKey = Nothing) As String
            Dim recipients As New List(Of ExchangeSealedRecipient) From {New ExchangeSealedRecipient(TargetId, If(recipientKey, TargetKey).Kem)}
            Dim sealedResult As ExchangeSealResult = ExchangeSealedBoxes.Seal(Encoding.UTF8.GetBytes(clearJson), ExchangeSealedContext.Command(requestId),
                                                                             senderId, If(senderKey, ControllerKey), recipients)
            Assert.True(sealedResult.Succeeded)
            Return sealedResult.Box.ToJson()
        End Function

    End Class

    ''' <summary>The host over one queue: the target program behind the handle delegate, exactly the way the Share Manager wires it.</summary>
    Private Shared Function HostOf(queue As ExchangeDriveQueue, program As TargetProgram, devices As IReadOnlyList(Of RemoteControlDirectoryDevice)) As ExchangeDriveCommandTargetHost
        Return New ExchangeDriveCommandTargetHost(queue, TargetId, program.LoadKey, Function() program.Trust,
            Function(channel As ExchangeDriveCommandChannel, message As ExchangeEnvelope, ct As CancellationToken) program.Target.HandleRequestAsync(channel, message, ct))
    End Function

    Private Shared Async Function PollOf(client As ExchangeDriveClient, queue As ExchangeDriveQueue) As Task(Of ExchangeDriveQueuePoll)
        Dim listing As ExchangeDriveListing = Await client.ListAllAsync(CancellationToken.None)
        Return Await queue.PollAsync(listing, CancellationToken.None)
    End Function

    ''' <summary>A committed COMMAND_REQUEST written by hand, the way a non-conforming or foreign writer's packet would stand on Drive.</summary>
    Private Shared Function SeedCommand(rig As DriveRig, manifest As ExchangeDrivePacketManifest) As FakeDriveFile
        Dim queueRoot As FakeDriveFile = rig.Drive.Find(ExchangeDrivePackets.QueueFolderName)
        If queueRoot Is Nothing Then queueRoot = rig.Drive.AddFolder(ExchangeDrivePackets.QueueFolderName)
        Dim folder As FakeDriveFile = rig.Drive.AddFolder(manifest.PacketId, queueRoot.Id)
        rig.Drive.AddFile(ExchangeDrivePackets.ManifestFileName, ExchangeDrivePackets.Encode(manifest), folder.Id)
        Return folder
    End Function

    <Fact>
    Public Async Function A_sealed_command_request_runs_its_verb_and_is_answered_over_Drive() As Task
        Using rig As New DriveRig()
            Dim program As New TargetProgram()
            Dim controllerClient As ExchangeDriveClient = rig.NewClient(New FakeDriveTokens())
            Dim controllerQueue As New ExchangeDriveQueue(controllerClient, ControllerId, "Phone", New ExchangeDriveMemoryHandledStore())
            Dim pcClient As ExchangeDriveClient = rig.NewClient(New FakeDriveTokens())
            Dim pcQueue As New ExchangeDriveQueue(pcClient, TargetId, "Office PC", New ExchangeDriveMemoryHandledStore())

            ' the controller sends: the box is the only authority, the request id is the packet id (item HH)
            Dim requestId As String = ExchangeDrivePackets.NewPacketId()
            Dim boxJson As String = program.Box(RemoteControlTestKit.Json("status"), requestId)
            Dim sent As ExchangeDriveSendResult = Await controllerQueue.SendCommandRequestAsync(requestId, boxJson, TargetId, "Office PC", CancellationToken.None)
            Assert.True(sent.Succeeded)

            ' the target's poll sees exactly one command, and the host answers it through the real target
            Dim poll As ExchangeDriveQueuePoll = Await PollOf(pcClient, pcQueue)
            Dim devices As RemoteControlDirectoryDevice() = {New RemoteControlDirectoryDevice(ControllerId, program.ControllerKey.Kem, True, "Phone")}
            Dim host As ExchangeDriveCommandTargetHost = HostOf(pcQueue, program, devices)
            Assert.Equal(1, Await host.AnswerAsync(poll, devices, CancellationToken.None))

            ' the verb ran once, and the controller's key was pinned at its first sight (item HI, trust on first use)
            Assert.Equal({"status"}, program.Runner.Runs.ToArray())
            Assert.Equal(program.ControllerKey.Kem, program.Trust.TryGet(TargetId, ControllerId))

            ' item HJ: the request folder is gone once the answer was written
            Assert.Empty(pcQueue.CommandsForThisDevice(Await PollOf(pcClient, pcQueue)))

            ' the answer is a COMMAND_RESULT packet addressed to the controller the box named, sealed with command-result:<requestId>
            Dim controllerPoll As ExchangeDriveQueuePoll = Await PollOf(controllerClient, controllerQueue)
            Dim result As ExchangeDrivePacket = Assert.Single(controllerPoll.Packets.Where(
                Function(p As ExchangeDrivePacket) p.Manifest.PayloadKind = ExchangeDrivePayloadKind.CommandResult).ToList())
            Assert.Equal(requestId, result.Manifest.InReplyTo)
            Assert.Equal(ControllerId, result.Manifest.TargetDeviceId)

            Dim box As ExchangeSealedBox = Nothing
            Assert.True(ExchangeSealedBox.TryParse(result.Manifest.ResultJson, box))
            Dim opened As ExchangeSealedOpenResult = ExchangeSealedBoxes.Open(box, ControllerId, program.ControllerKey,
                ExchangeSealedContext.CommandResult(requestId), Function(id As String) If(id = TargetId, program.TargetKey.Kem, ""))
            Assert.True(opened.Succeeded)
            Dim answer As RemoteControlAnswer = Nothing
            Assert.True(RemoteControlAnswer.TryParse(Encoding.UTF8.GetString(opened.Payload), answer))
            Assert.Equal(RemoteControlStatus.Done, answer.Status)
            opened.Wipe()

            ' the controller deletes the result on receipt (item HJ) and the queue is clean
            Await controllerQueue.DeletePacketAsync(result, CancellationToken.None)
            Assert.Empty((Await PollOf(controllerClient, controllerQueue)).Packets)
        End Using
    End Function

    <Fact>
    Public Async Function A_box_that_does_not_open_is_sealed_failed_nothing_runs_and_the_packet_stays() As Task
        Using rig As New DriveRig()
            Dim program As New TargetProgram()
            Dim controllerClient As ExchangeDriveClient = rig.NewClient(New FakeDriveTokens())
            Dim controllerQueue As New ExchangeDriveQueue(controllerClient, ControllerId, "Phone", New ExchangeDriveMemoryHandledStore())
            Dim pcClient As ExchangeDriveClient = rig.NewClient(New FakeDriveTokens())
            Dim pcQueue As New ExchangeDriveQueue(pcClient, TargetId, "Office PC", New ExchangeDriveMemoryHandledStore())

            ' a box sealed to another device's key: the target opens nothing (rule 23, item HH), a refusal the target cannot even address
            Dim requestId As String = ExchangeDrivePackets.NewPacketId()
            Dim wrongKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Dim boxJson As String = program.Box(RemoteControlTestKit.Json("status"), requestId, recipientKey:=wrongKey)
            Assert.True((Await controllerQueue.SendCommandRequestAsync(requestId, boxJson, TargetId, "Office PC", CancellationToken.None)).Succeeded)

            Dim poll As ExchangeDriveQueuePoll = Await PollOf(pcClient, pcQueue)
            Dim devices As RemoteControlDirectoryDevice() = {New RemoteControlDirectoryDevice(ControllerId, program.ControllerKey.Kem, True, "Phone")}
            Dim host As ExchangeDriveCommandTargetHost = HostOf(pcQueue, program, devices)
            Assert.Equal(1, Await host.AnswerAsync(poll, devices, CancellationToken.None))

            ' nothing ran, the person's log says sealed-failed once, and no result packet was written (the request itself
            ' stays in the queue until its expiry, so the controller's poll still lists it - only the answer must be absent)
            Assert.Empty(program.Runner.Runs)
            Dim line As String = Assert.Single(program.PersonLog.Tail(10))
            Assert.Contains("outcome=sealed-failed", line)
            Assert.Empty((Await PollOf(controllerClient, controllerQueue)).Packets.Where(
                Function(p As ExchangeDrivePacket) p.Manifest.PayloadKind = ExchangeDrivePayloadKind.CommandResult).ToList())

            ' the packet is left to its expiry, never deleted by the target (item HH), and not re-judged by a later poll
            Dim stillHere As ExchangeDriveQueuePoll = Await PollOf(pcClient, pcQueue)
            Assert.Single(pcQueue.CommandsForThisDevice(stillHere))
            Assert.Equal(0, Await host.AnswerAsync(stillHere, devices, CancellationToken.None))
            Assert.Single(program.PersonLog.Tail(10))
        End Using
    End Function

    <Fact>
    Public Async Function The_controller_is_the_box_not_the_request_manifest() As Task
        Using rig As New DriveRig()
            Dim program As New TargetProgram()
            Dim controllerClient As ExchangeDriveClient = rig.NewClient(New FakeDriveTokens())
            Dim controllerQueue As New ExchangeDriveQueue(controllerClient, ControllerId, "Phone", New ExchangeDriveMemoryHandledStore())
            Dim pcClient As ExchangeDriveClient = rig.NewClient(New FakeDriveTokens())
            Dim pcQueue As New ExchangeDriveQueue(pcClient, TargetId, "Office PC", New ExchangeDriveMemoryHandledStore())

            ' a manifest that names a third device as its sender while the box is the controller's: addressing and display only (item HH)
            Dim requestId As String = ExchangeDrivePackets.NewPacketId()
            Dim manifest As New ExchangeDrivePacketManifest() With {
                .PacketId = requestId, .SenderDeviceId = ThirdId, .SenderDeviceName = "Someone else",
                .TargetDeviceId = TargetId, .TargetDeviceName = "Office PC",
                .PayloadKind = ExchangeDrivePayloadKind.CommandRequest,
                .CommandJson = program.Box(RemoteControlTestKit.Json("status"), requestId),
                .TtlSeconds = 900}
            SeedCommand(rig, manifest)

            Dim poll As ExchangeDriveQueuePoll = Await PollOf(pcClient, pcQueue)
            Dim devices As RemoteControlDirectoryDevice() = {New RemoteControlDirectoryDevice(ControllerId, program.ControllerKey.Kem, True, "Phone")}
            Dim host As ExchangeDriveCommandTargetHost = HostOf(pcQueue, program, devices)
            Assert.Equal(1, Await host.AnswerAsync(poll, devices, CancellationToken.None))

            ' the verb ran and the trust pinned the box's sender, not the manifest's
            Assert.Equal({"status"}, program.Runner.Runs.ToArray())
            Assert.Equal(program.ControllerKey.Kem, program.Trust.TryGet(TargetId, ControllerId))
            Assert.Equal("", program.Trust.TryGet(TargetId, ThirdId))

            ' the answer is addressed to the controller alone; the manifest's "sender" receives nothing
            Dim controllerPoll As ExchangeDriveQueuePoll = Await PollOf(controllerClient, controllerQueue)
            Dim result As ExchangeDrivePacket = Assert.Single(controllerPoll.Packets.Where(
                Function(p As ExchangeDrivePacket) p.Manifest.PayloadKind = ExchangeDrivePayloadKind.CommandResult).ToList())
            Assert.Equal(ControllerId, result.Manifest.TargetDeviceId)
        End Using
    End Function

    <Fact>
    Public Sub First_sight_trust_pins_a_declaring_device_and_a_changed_key_never_replaces_it()
        Using rig As New DriveRig()
            Dim program As New TargetProgram()
            Dim queue As New ExchangeDriveQueue(rig.NewClient(New FakeDriveTokens()), TargetId, "Office PC", New ExchangeDriveMemoryHandledStore())
            Dim otherKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()

            ' a device that does not declare e2e-v1 pins nothing (item HI: the key is written by a device that holds e2e-v1)
            Dim channel As New ExchangeDriveCommandChannel(queue, TargetId, program.LoadKey, program.Trust,
                New RemoteControlDirectoryDevice() {New RemoteControlDirectoryDevice(ControllerId, program.ControllerKey.Kem, False, "Phone")})
            Assert.Equal("", channel.TrustedKeyOf(ControllerId))
            Assert.Equal("", program.Trust.TryGet(TargetId, ControllerId))

            ' first sight pins the record's key (item DG, on the Drive record's e2eKey)
            Dim pinned As New ExchangeDriveCommandChannel(queue, TargetId, program.LoadKey, program.Trust,
                New RemoteControlDirectoryDevice() {New RemoteControlDirectoryDevice(ControllerId, program.ControllerKey.Kem, True, "Phone")})
            Assert.Equal(program.ControllerKey.Kem, pinned.TrustedKeyOf(ControllerId))
            Assert.Equal(program.ControllerKey.Kem, program.Trust.TryGet(TargetId, ControllerId))

            ' a later record whose key differs never replaces the pin: the box sealed with it will not open (key-changed, sealed nothing)
            Dim changed As New ExchangeDriveCommandChannel(queue, TargetId, program.LoadKey, program.Trust,
                New RemoteControlDirectoryDevice() {New RemoteControlDirectoryDevice(ControllerId, otherKey.Kem, True, "Phone")})
            Assert.Equal(program.ControllerKey.Kem, changed.TrustedKeyOf(ControllerId))

            ' this device itself, an unknown device and a directory that was not read yet trust nothing (the pin above is the
            ' store's, so the unread case takes a fresh one: a kept key never moves, the directory is for first sight only)
            Assert.Equal("", pinned.TrustedKeyOf(TargetId))
            Assert.Equal("", pinned.TrustedKeyOf(ThirdId))
            Dim unread As New ExchangeDriveCommandChannel(queue, TargetId, program.LoadKey, New ExchangeMemorySealedTrustStore(), Nothing)
            Assert.Equal("", unread.TrustedKeyOf(ControllerId))
        End Using
    End Sub

    <Fact>
    Public Async Function A_directory_that_was_not_read_yet_holds_no_devices() As Task
        Assert.Null(ExchangeDriveCommandTargetHost.DevicesOf(Nothing))
        Using rig As New DriveRig()
            Dim pcClient As ExchangeDriveClient = rig.NewClient(New FakeDriveTokens())
            Dim pcQueue As New ExchangeDriveQueue(pcClient, TargetId, "Office PC", New ExchangeDriveMemoryHandledStore())
            Dim update As New ExchangeDriveUpdate(Nothing, Await PollOf(pcClient, pcQueue))
            Assert.Null(ExchangeDriveCommandTargetHost.DevicesOf(update))
        End Using
    End Function

End Class
#End If
