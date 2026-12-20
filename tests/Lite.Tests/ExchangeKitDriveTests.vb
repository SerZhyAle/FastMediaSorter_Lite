#If Not NETFRAMEWORK Then
Option Strict On

Imports System.IO
Imports System.Reflection
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.Json
Imports System.Threading
Imports Xunit

''' <summary>The catalog's drive-packets-v1 vectors, found through FMS_CONTRACTS_ROOT / SZA_CONTRACTS_ROOT; skipped by name without a catalog.</summary>
Public NotInheritable Class DrivePacketVectorsFactAttribute
    Inherits FactAttribute

    Public Sub New()
        If ExchangeKitDriveTests.VectorsPath().Length = 0 Then Skip = "the contract catalog is not known (set FMS_CONTRACTS_ROOT); device-exchange/vectors/drive-packets-v1.json is read from it"
    End Sub
End Class

''' <summary>
''' FMSWIN-0962: the package's public Drive surface - the manifest reader against the contract's drive-packets-v1 vectors, and
''' records and FILES packets both ways over the in-memory store, with no Google credentials. Also: nothing public leaks a token,
''' an HTTP type or an internal Drive type.
''' </summary>
Public Class ExchangeKitDriveTests

    Private Const DeviceA As String = "dev-A_0123456789abcdew"
    Private Const DeviceB As String = "dev-B_0123456789abcdew"
    Private Const DeviceC As String = "dev-C_0123456789abcdew"

    Friend Shared Function VectorsPath() As String
        For Each name As String In {"FMS_CONTRACTS_ROOT", "SZA_CONTRACTS_ROOT"}
            Dim root As String = If(Environment.GetEnvironmentVariable(name), Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User))
            If String.IsNullOrEmpty(root) Then Continue For
            Dim path As String = System.IO.Path.Combine(root, "device-exchange", "vectors", "drive-packets-v1.json")
            If File.Exists(path) Then Return path
        Next
        Return ""
    End Function

    <DrivePacketVectorsFact>
    Public Sub The_catalog_manifest_vectors_read_or_skip_through_the_public_decode()
        Using document As JsonDocument = JsonDocument.Parse(File.ReadAllBytes(VectorsPath()))
            Dim count As Integer = 0
            For Each item As JsonElement In document.RootElement.GetProperty("cases").EnumerateArray()
                Dim id As String = item.GetProperty("id").GetString()
                Dim body As Byte() = Encoding.UTF8.GetBytes(item.GetProperty("manifest").GetRawText())
                Dim decoded As ExchangeKitDriveManifest = ExchangeKitDriveManifest.Decode(body)
                Dim expectRead As Boolean = item.GetProperty("expect").GetString() = "read"
                Assert.True(expectRead = decoded.IsRead, id & ": expected " & item.GetProperty("expect").GetString() & ", skip=" & decoded.Skip.ToString())
                count += 1
                Dim fields As JsonElement = Nothing
                If Not expectRead OrElse Not item.TryGetProperty("fields", fields) Then Continue For
                For Each field As JsonProperty In fields.EnumerateObject()
                    Assert.True(FieldMatches(decoded, field.Name, field.Value), id & ": field " & field.Name)
                Next
            Next
            Assert.True(count >= 20, "the vector file holds the cases")
        End Using
    End Sub

    Private Shared Function FieldMatches(m As ExchangeKitDriveManifest, name As String, expected As JsonElement) As Boolean
        Dim text As String = If(expected.ValueKind = JsonValueKind.String, expected.GetString(), If(expected.ValueKind = JsonValueKind.Null, "", Nothing))
        Select Case name
            Case "payloadKind" : Return m.PayloadKind = text
            Case "schemaVersion" : Return m.SchemaVersion = expected.GetInt32()
            Case "targetDeviceName" : Return m.TargetDeviceName = text
            Case "targetDeviceId" : Return m.TargetDeviceId = text
            Case "status" : Return m.Status = text
            Case "ttlDays" : Return m.LifetimeSeconds = expected.GetInt64() * 86400L OrElse m.TtlDays = expected.GetInt32()
            Case "ttlSeconds" : Return m.TtlSeconds = expected.GetInt32()
            Case "filesCount" : Return m.Files.Count = expected.GetInt32()
            Case "inReplyTo" : Return m.InReplyTo = text
            Case "outcome" : Return m.Outcome = text
            Case "reason" : Return m.Reason = text
            Case "final" : Return m.Final = expected.GetBoolean()
            Case "clipKind" : Return m.ClipKind = text
            Case "action", "pathsCount", "modifiedAfter"
                If m.RequestJson.Length = 0 Then Return False
                Using request As JsonDocument = JsonDocument.Parse(m.RequestJson)
                    Select Case name
                        Case "action" : Return request.RootElement.GetProperty("action").GetString() = text
                        Case "pathsCount" : Return request.RootElement.GetProperty("paths").GetArrayLength() = expected.GetInt32()
                        Case Else : Return request.RootElement.GetProperty("modifiedAfter").GetString() = text
                    End Select
                End Using
            Case Else
                Throw New Xunit.Sdk.XunitException("a vector field this test does not know: " & name)
        End Select
    End Function

    <Fact>
    Public Sub A_broken_manifest_is_skipped_not_thrown()
        Assert.Equal(ExchangeKitDriveManifestSkip.Malformed, ExchangeKitDriveManifest.Decode(Encoding.UTF8.GetBytes("not json")).Skip)
        Assert.Equal(ExchangeKitDriveManifestSkip.Malformed, ExchangeKitDriveManifest.Decode(Nothing).Skip)
        Dim noVersion As ExchangeKitDriveManifest = ExchangeKitDriveManifest.Decode(Encoding.UTF8.GetBytes(
            "{""packetId"":""p1"",""createdAtEpochMs"":1,""senderDeviceName"":""x"",""payloadKind"":""FILES"",""fileNames"":[""a.jpg""],""totalSizeBytes"":1}"))
        Assert.False(noVersion.IsRead)
        Assert.Equal(ExchangeKitDriveManifestSkip.KindNeedsSchemaVersion2, noVersion.Skip)
    End Sub

    <Fact>
    Public Sub ClipKind_of_the_files_entry_is_read_and_disagreeing_files_are_skipped()
        Dim head As String = "{""packetId"":""p1"",""schemaVersion"":2,""payloadKind"":""CLIPBOARD"",""fileNames"":[""clipboard.txt""],"
        Dim read As ExchangeKitDriveManifest = ExchangeKitDriveManifest.Decode(Encoding.UTF8.GetBytes(
            head & """files"":[{""name"":""clipboard.txt"",""size"":1,""clipKind"":""text""}]}"))
        Assert.True(read.IsRead)
        Assert.Equal("text", read.ClipKind)
        Dim skipped As ExchangeKitDriveManifest = ExchangeKitDriveManifest.Decode(Encoding.UTF8.GetBytes(
            head & """files"":[{""name"":""b.txt"",""size"":1}]}"))
        Assert.Equal(ExchangeKitDriveManifestSkip.Malformed, skipped.Skip)
    End Sub

    <Fact>
    Public Async Function Advancing_the_store_clock_makes_a_refresh_due() As Task
        Dim store As ExchangeKitDriveStore = ExchangeKitDriveStore.CreateInMemory()
        Dim a As New ExchangeKitDriveChannel(store, DeviceA, "PC A")
        Await a.PublishOwnDeviceAsync(Record("PC A"))
        Assert.Equal(0, Await a.RefreshAsync())
        store.AdvanceClock(TimeSpan.FromSeconds(ExchangeKitDriveChannel.RefreshIntervalSeconds))
        Assert.Equal(1, Await a.RefreshAsync())
    End Function

    Private Shared Function Record(name As String) As ExchangeKitDriveDeviceRecord
        Return New ExchangeKitDriveDeviceRecord() With {.DeviceName = name, .Product = "filedo", .ProductVersion = "1.0", .Platform = "windows", .Roles = {"file-inbox"}}
    End Function

    <Fact>
    Public Async Function Records_publish_read_and_expire_on_the_store_clock() As Task
        Dim store As ExchangeKitDriveStore = ExchangeKitDriveStore.CreateInMemory()
        Dim a As New ExchangeKitDriveChannel(store, DeviceA, "PC A")
        Dim b As New ExchangeKitDriveChannel(store, DeviceB, "PC B")
        Assert.Equal(0, Await a.CleanUpOnStartAsync())
        Await a.PublishOwnDeviceAsync(Record("PC A"))

        Dim seen As ExchangeKitDriveDevices = Await b.ReadDevicesAsync()
        Dim device As ExchangeKitDriveDevice = Assert.Single(seen.Devices)
        Assert.Equal(DeviceA, device.DeviceId)
        Assert.Equal("filedo", device.Product)
        Assert.True(device.IsOnline)
        Assert.Empty((Await a.ReadDevicesAsync()).Devices)   ' its own record is left out

        store.AdvanceClock(TimeSpan.FromSeconds(ExchangeKitDriveChannel.DeviceTtlSeconds + 1))
        Assert.False(Assert.Single((Await b.ReadDevicesAsync()).Devices).IsOnline)

        ' a later start of the same device sweeps its stale record
        Dim again As New ExchangeKitDriveChannel(store, DeviceA, "PC A")
        Assert.Equal(1, Await again.CleanUpOnStartAsync())
        Assert.Empty((Await b.ReadDevicesAsync()).Devices)
        Assert.Equal(ExchangeKitDriveChannel.DeviceTtlSeconds \ 3, ExchangeKitDriveChannel.RefreshIntervalSeconds)
    End Function

    Private Shared Function TempFolder() As String
        Dim path As String = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "fmswin-0962-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(path)
        Return path
    End Function

    <Fact>
    Public Async Function A_targeted_packet_arrives_whole_with_a_suffix_and_is_deleted_after_receipt() As Task
        Dim store As ExchangeKitDriveStore = ExchangeKitDriveStore.CreateInMemory()
        Dim a As New ExchangeKitDriveChannel(store, DeviceA, "PC A")
        Dim b As New ExchangeKitDriveChannel(store, DeviceB, "PC B")
        Dim c As New ExchangeKitDriveChannel(store, DeviceC, "PC C")
        Dim source As String = TempFolder()
        Dim target As String = TempFolder()
        Try
            Dim big As Byte() = New Byte(6 * 1024 * 1024 - 1) {}   ' above the resumable threshold
            Call New Random(7).NextBytes(big)
            File.WriteAllBytes(Path.Combine(source, "big.bin"), big)
            File.WriteAllText(Path.Combine(source, "note.txt"), "hello")
            File.WriteAllText(Path.Combine(target, "note.txt"), "already here")

            Dim reports As New List(Of ExchangeKitDriveProgress)
            Dim sent As ExchangeKitDriveSendResult = Await a.SendFilesAsync({Path.Combine(source, "big.bin"), Path.Combine(source, "note.txt")}, DeviceB, "PC B",
                                                                           New SyncProgress(reports))
            Assert.Equal(ExchangeKitDriveSendOutcome.Sent, sent.Outcome)
            Assert.NotEmpty(reports)

            Assert.Empty(Await c.PollAsync())            ' addressed to another device
            Dim waiting As ExchangeKitDrivePacket = Assert.Single(Await b.PollAsync())
            Assert.True(waiting.IsTargeted)
            Assert.Equal(sent.PacketId, waiting.PacketId)
            Assert.Equal(2, waiting.Files.Count)

            Dim got As ExchangeKitDriveReceiveResult = Await b.ReceiveAsync(waiting.PacketId, target)
            Assert.Equal(ExchangeKitDriveReceiveOutcome.Received, got.Outcome)
            Assert.True(got.PacketDeleted)
            Assert.Equal(big, File.ReadAllBytes(Path.Combine(target, "big.bin")))
            Assert.Equal("already here", File.ReadAllText(Path.Combine(target, "note.txt")))
            Assert.Contains(got.SavedPaths, Function(p) Path.GetFileName(p) <> "note.txt" AndAlso File.ReadAllText(p) = "hello")
            Assert.Empty(Await b.PollAsync())
        Finally
            Directory.Delete(source, True)
            Directory.Delete(target, True)
        End Try
    End Function

    <Fact>
    Public Async Function An_untargeted_packet_is_offered_until_taken_and_a_waiting_one_can_be_deleted() As Task
        Dim store As ExchangeKitDriveStore = ExchangeKitDriveStore.CreateInMemory()
        Dim a As New ExchangeKitDriveChannel(store, DeviceA, "PC A")
        Dim b As New ExchangeKitDriveChannel(store, DeviceB, "PC B")
        Dim folder As String = TempFolder()
        Try
            File.WriteAllText(Path.Combine(folder, "a.txt"), "one")
            Assert.True((Await a.SendFilesAsync({Path.Combine(folder, "a.txt")})).Succeeded)
            Assert.Empty(Await a.PollAsync())            ' its own packet
            Dim offered As ExchangeKitDrivePacket = Assert.Single(Await b.PollAsync())
            Assert.False(offered.IsTargeted)
            Dim got As ExchangeKitDriveReceiveResult = Await b.ReceiveAsync(offered.PacketId, Path.Combine(folder, "in"))
            Assert.True(got.Succeeded)
            Assert.False(got.PacketDeleted)
            Assert.Empty(Await b.PollAsync())            ' taken once

            Assert.True((Await a.SendFilesAsync({Path.Combine(folder, "a.txt")}, DeviceB, "PC B")).Succeeded)
            Dim second As ExchangeKitDrivePacket = Assert.Single(Await b.PollAsync())
            Assert.True(Await b.DeletePacketAsync(second.PacketId))
            Assert.Empty(Await b.PollAsync())
            Assert.Equal(ExchangeKitDriveReceiveOutcome.NotFound, (Await b.ReceiveAsync(second.PacketId, folder)).Outcome)
        Finally
            Directory.Delete(folder, True)
        End Try
    End Function

    <Fact>
    Public Async Function A_send_answers_typed_outcomes_for_quota_missing_files_and_cancel() As Task
        Dim store As ExchangeKitDriveStore = ExchangeKitDriveStore.CreateInMemory()
        Dim a As New ExchangeKitDriveChannel(store, DeviceA, "PC A")
        Dim folder As String = TempFolder()
        Try
            Dim file1 As String = Path.Combine(folder, "a.bin")
            File.WriteAllBytes(file1, New Byte(1023) {})
            Assert.Equal(ExchangeKitDriveSendOutcome.FileUnreadable, (Await a.SendFilesAsync({Path.Combine(folder, "missing.bin")})).Outcome)
            Assert.Equal(ExchangeKitDriveSendOutcome.BadPacket, (Await a.SendFilesAsync(Array.Empty(Of String)())).Outcome)
            Using cancel As New CancellationTokenSource()
                cancel.Cancel()
                Assert.Equal(ExchangeKitDriveSendOutcome.Cancelled, (Await a.SendFilesAsync({file1}, ct:=cancel.Token)).Outcome)
            End Using
            store.SetQuota(1000)
            Assert.Equal(ExchangeKitDriveSendOutcome.DriveFull, (Await a.SendFilesAsync({file1})).Outcome)
            Assert.Equal(0, store.FileCount)
        Finally
            Directory.Delete(folder, True)
        End Try
    End Function

    <Fact>
    Public Sub No_public_member_carries_a_token_a_transport_or_an_internal_drive_type()
        Dim kit As Assembly = GetType(ExchangeKitDriveChannel).Assembly
        Dim bad As New List(Of String)
        For Each type As Type In kit.GetExportedTypes()
            For Each member As MemberInfo In type.GetMembers(BindingFlags.Public Or BindingFlags.Instance Or BindingFlags.Static Or BindingFlags.DeclaredOnly)
                For Each used As Type In TypesOf(member)
                    Dim t As Type = If(used.IsByRef OrElse used.IsArray, used.GetElementType(), used)
                    Dim all As New List(Of Type) From {t}
                    If t.IsGenericType Then all.AddRange(t.GetGenericArguments())
                    For Each x As Type In all
                        If x.Namespace IsNot Nothing AndAlso x.Namespace.StartsWith("System.Net.Http", StringComparison.Ordinal) Then bad.Add(type.Name & "." & member.Name)
                        If x.Assembly Is kit AndAlso Not x.IsPublic AndAlso Not x.IsNestedPublic AndAlso Not x.IsGenericParameter Then bad.Add(type.Name & "." & member.Name)
                    Next
                Next
                If type.Name.StartsWith("ExchangeKitDrive", StringComparison.Ordinal) AndAlso
                   Not (type Is GetType(ExchangeKitDriveSignInOutcome) AndAlso member.Name = "TokenRefused") AndAlso
                   member.Name.IndexOf("Token", StringComparison.OrdinalIgnoreCase) >= 0 Then bad.Add(type.Name & "." & member.Name)
            Next
        Next
        Assert.Empty(bad)
    End Sub

    Private Shared Iterator Function TypesOf(member As MemberInfo) As IEnumerable(Of Type)
        Select Case True
            Case TypeOf member Is PropertyInfo : Yield DirectCast(member, PropertyInfo).PropertyType
            Case TypeOf member Is FieldInfo : Yield DirectCast(member, FieldInfo).FieldType
            Case TypeOf member Is MethodBase
                Dim method As MethodBase = DirectCast(member, MethodBase)
                If TypeOf method Is MethodInfo Then Yield DirectCast(method, MethodInfo).ReturnType
                For Each p As ParameterInfo In method.GetParameters()
                    Yield p.ParameterType
                Next
        End Select
    End Function

    ''' <summary>IProgress without a synchronisation context hop, so the reports are in the list when the send returns.</summary>
    Private NotInheritable Class SyncProgress
        Implements IProgress(Of ExchangeKitDriveProgress)

        Private ReadOnly _into As List(Of ExchangeKitDriveProgress)

        Public Sub New(into As List(Of ExchangeKitDriveProgress))
            _into = into
        End Sub

        Public Sub Report(value As ExchangeKitDriveProgress) Implements IProgress(Of ExchangeKitDriveProgress).Report
            SyncLock _into
                _into.Add(value)
            End SyncLock
        End Sub
    End Class
End Class
#End If
