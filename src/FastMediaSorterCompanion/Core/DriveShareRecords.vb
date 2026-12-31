Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Text.Json.Nodes

' Specification 203 section 5.11: the PURE half of what this PC writes into the Drive appDataFolder - the device record and one
' resource record per shared folder - and the plan that says which folders those are. No I/O, no clock of its own, no text: the
' publisher applies the plan, the tests pin it.
'
'   - A Drive resource record carries NO `access` (DEVICE-EXCHANGE item X: `access` reaches Drive only by the person's explicit
'     opt-in, off by default, worded with Google's name; this version has no such opt-in, so it never writes one). The record lists
'     the folder - name, ids, the host key fingerprint and the root, which are the resource's identity (item BA) and not secrets.
'     A reader lists it and says it cannot attach it (item X); the folder is reached through the packet queue (item CO).
'   - The resource ids are the ones the exchange publisher keeps (`ExchangeProducerStore`), so a PC on both channels presents ONE
'     resource whichever channel a reader sees it on (item BC). A PC without an exchange-server account creates the ids itself;
'     with one, the server publisher is the only writer of that file and this plan only reads (no lost update between the two).
'   - A folder whose root is locked by a PIN is listed only when the worker can carry the lock (`protection`, schemaVersion 2);
'     otherwise it is left out (the server plan stops the whole publication there; a Drive record exposes nothing, so only that
'     folder is left out).

''' <summary>One folder this PC lists on Drive.</summary>
Friend NotInheritable Class DrivePlannedResource

    Public ReadOnly Name As String
    Public ReadOnly ResourceId As String
    ''' <summary>The record body (compact JSON, no `access`).</summary>
    Public ReadOnly Json As String
    ''' <summary>What a rewrite would change: the id, the name, the fingerprint, the lock. Equal signatures need no new write.</summary>
    Public ReadOnly Signature As String
    ''' <summary>The folder on this PC, for the answers to REQUEST packets (ticket 269 P3.1); never written into the record.</summary>
    Public ReadOnly HostPath As String
    ''' <summary>The root carries a PIN lock: a request is answered `pin-required` (item CO).</summary>
    Public ReadOnly Locked As Boolean

    Public Sub New(name As String, resourceId As String, json As String, signature As String, Optional hostPath As String = "", Optional locked As Boolean = False)
        Me.Name = name
        Me.ResourceId = resourceId
        Me.Json = json
        Me.Signature = signature
        Me.HostPath = If(hostPath, "")
        Me.Locked = locked
    End Sub

    Public Overrides Function ToString() As String
        Return "DrivePlannedResource"
    End Function

End Class

Friend NotInheritable Class DriveSharePlan

    Public ReadOnly Resources As IReadOnlyList(Of DrivePlannedResource)
    ''' <summary>The kept ids with the ones created for folders seen for the first time (only when the plan may create them).</summary>
    Public ReadOnly State As ExchangeProducerState
    ''' <summary>True when <see cref="State"/> holds an id the store does not have yet: the publisher saves it before writing.</summary>
    Public ReadOnly StateChanged As Boolean
    ''' <summary>Folders left out because their id does not exist yet and this PC may not create it (the server publisher will).</summary>
    Public ReadOnly WaitingForIds As Integer

    Public Shared ReadOnly Empty As New DriveSharePlan(New List(Of DrivePlannedResource), ExchangeProducerState.Empty, False, 0)

    Public Sub New(resources As IReadOnlyList(Of DrivePlannedResource), state As ExchangeProducerState, stateChanged As Boolean, waitingForIds As Integer)
        Me.Resources = resources
        Me.State = state
        Me.StateChanged = stateChanged
        Me.WaitingForIds = waitingForIds
    End Sub

    Public Overrides Function ToString() As String
        Return "DriveSharePlan"
    End Function

End Class

Friend NotInheritable Class DriveShareRecords

    Private Sub New()
    End Sub

    ''' <summary>The device record (6.1): who this PC is, what it can do, and `presence` = `online` while the channel runs. `lastSeen` is
    ''' the reader's to derive from Drive's clock (item C), so it is not written. Nothing when an id is out of its form. FMSWIN-0625
    ''' (DEVICE-EXCHANGE 1.30 item HI): the record also carries `e2eKey` - `{v, kem}` exactly as item DF defines it for the server's
    ''' device record - while this device holds its e2e key, and `capabilities` while it holds one; a reader that does not know either
    ''' member ignores it.</summary>
    Public Shared Function BuildDevice(deviceId As String, deviceName As String, productVersion As String, platform As String,
                                       roles As IEnumerable(Of String), Optional e2eKem As String = "",
                                       Optional capabilities As IEnumerable(Of String) = Nothing) As String
        If Not ExchangeIds.IsValidId(deviceId) Then Return ""
        Dim name As String = ExchangeDeviceDescription.Clip(deviceName, 64)
        If name.Length = 0 Then name = "Windows PC"
        Dim o As New JsonObject()
        o("deviceId") = deviceId
        o("deviceName") = name
        o("product") = ExchangeWire.ProductWindows
        o("productVersion") = ExchangeDeviceDescription.Clip(productVersion, 64)
        o("platform") = ExchangeDeviceDescription.Clip(platform, 32)
        Dim list As New JsonArray()
        For Each role As String In If(roles, Array.Empty(Of String)())
            If Not String.IsNullOrEmpty(role) Then list.Add(role)
        Next
        o("roles") = list
        o("presence") = ExchangeWire.PresenceOnline
        ' FMSWIN-0625, item HI: public values the server already holds for the same device; nothing secret travels in a Drive record
        Dim point As Byte() = Nothing
        If e2eKem IsNot Nothing AndAlso ExchangeDeviceKey.TryParseKem(e2eKem, point) Then
            Dim key As New JsonObject()
            key("v") = ExchangeDeviceKey.E2eKeyVersion
            key("kem") = e2eKem
            o("e2eKey") = key
        End If
        If capabilities IsNot Nothing Then
            Dim declared As New JsonArray()
            For Each capability As String In capabilities
                If Not String.IsNullOrEmpty(capability) Then declared.Add(capability)
            Next
            If declared.Count > 0 Then o("capabilities") = declared
        End If
        Return o.ToJsonString()
    End Function

    ''' <summary>FMSWIN-0625, item HI: the `capabilities` of the Drive device record - `e2e-v1` while the device holds its key,
    ''' `command-v1` while it also takes commands over Drive (REMOTE-CONTROL rule 1's opt-in policy, read from the Drive record exactly
    ''' as from the server's). Empty while the device holds no key: a record without an `e2eKey` is never a recipient of a command packet.</summary>
    Public Shared Function CommandCapabilities(e2eKem As String, commandSwitch As IExchangeCommandSwitch) As IReadOnlyList(Of String)
        Dim list As New List(Of String)
        Dim point As Byte() = Nothing
        If e2eKem Is Nothing OrElse Not ExchangeDeviceKey.TryParseKem(e2eKem, point) Then Return list
        list.Add(ExchangeSealedNames.CapabilityE2e)
        If commandSwitch IsNot Nothing AndAlso commandSwitch.IsOn Then list.Add(ExchangeCommandDeclaration.Capability)
        Return list
    End Function

    ''' <summary>The folders to list: one per root of the worker that is running, with the ids kept for this device.</summary>
    ''' <param name="status">The worker's status; Nothing or not running lists nothing.</param>
    ''' <param name="state">What the producer store holds for this device id.</param>
    ''' <param name="mayCreateIds">True on a PC without an exchange-server account: the plan then creates the id of a folder it sees
    ''' for the first time. False: it only reads, and such a folder waits for the server publisher.</param>
    Public Shared Function Plan(status As WorkerStatus, state As ExchangeProducerState, deviceId As String, mayCreateIds As Boolean,
                                newId As Func(Of String), hasPin As Func(Of String, Boolean), nowUtc As DateTime,
                                Optional labelFor As Func(Of String, String) = Nothing,
                                Optional driveFor As Func(Of String, ExchangeResourceDrive) = Nothing) As DriveSharePlan
        Dim kept As ExchangeProducerState = If(state, ExchangeProducerState.Empty)
        If Not ExchangeIds.IsValidId(deviceId) OrElse status Is Nothing OrElse Not status.Running OrElse status.Roots Is Nothing Then
            Return New DriveSharePlan(New List(Of DrivePlannedResource), kept, False, 0)
        End If

        Dim fingerprint As String = If(ExchangeTrust.IsFingerprint(status.Fingerprint), status.Fingerprint, "")
        Dim current As ExchangeProducerState = kept
        Dim changed As Boolean = False
        Dim waiting As Integer = 0
        Dim planned As New List(Of DrivePlannedResource)
        Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
        For Each root As ShareFolder In status.Roots
            If root Is Nothing OrElse String.IsNullOrEmpty(root.name) OrElse Not seen.Add(root.name) Then Continue For

            ' a PIN-locked root: listed only when the lock can be declared in the record
            Dim locked As Boolean = (If(hasPin Is Nothing, False, hasPin.Invoke(If(root.hostPath, ""))) OrElse root.pinProtected)
            If locked AndAlso (Not status.ResourcePinSupported OrElse Not root.pinProtected) Then Continue For

            Dim entry As ExchangeProducerEntry = current.Get(root.name)
            If entry Is Nothing Then
                If Not mayCreateIds Then
                    waiting += 1
                    Continue For
                End If
                entry = New ExchangeProducerEntry(If(newId Is Nothing, ExchangeIds.NewId(), newId.Invoke()), "")
                current = current.WithEntry(root.name, entry)
                changed = True
            End If

            Dim rawLabel As String = If(labelFor Is Nothing, "", If(labelFor.Invoke(If(root.hostPath, "")), "")).Trim()
            Dim displayName As String = If(rawLabel.Length > 0, rawLabel, root.name)
            Dim normHost As String = PersonalOfferedPathGuard.NormalizePath(If(root.hostPath, ""))
            Dim drive As ExchangeResourceDrive = If(driveFor IsNot Nothing AndAlso PersonalOfferedPathGuard.IsDriveRoot(normHost),
                                                    driveFor.Invoke(normHost),
                                                    Nothing)
            Dim json As String = Nothing
            ' no `access`, no shareId, no port request: the record is a listing (item X)
            If Not ExchangeResourceRecordBuilder.TryBuild(entry.ResourceId, deviceId, displayName, "", "", Nothing, nowUtc, json, root.pinProtected,
                                                          "", fingerprint, ExchangeResourceAccess.FallbackRoot(root.name),
                                                          ExchangeWire.PresenceOnline, drive:=drive) Then Continue For
            planned.Add(New DrivePlannedResource(displayName, entry.ResourceId, json, SignatureOf(entry.ResourceId, displayName, fingerprint, root.pinProtected, drive),
                                                 If(root.hostPath, ""), locked))
        Next
        Return New DriveSharePlan(planned, current, changed, waiting)
    End Function

    ''' <summary>Non-space signature for Drive records: excludes `drive.freeBytes` so Drive records are never rewritten solely for space drift (item JV / section 8).</summary>
    Private Shared Function SignatureOf(resourceId As String, name As String, fingerprint As String, pinProtected As Boolean,
                                        Optional drive As ExchangeResourceDrive = Nothing) As String
        Dim baseSig As String = resourceId & "|" & name & "|" & fingerprint & "|" & If(pinProtected, "pin", "")
        If drive Is Nothing Then Return baseSig
        Return baseSig & "|drive|" & drive.Letter & "|" & drive.VolumeLabel & "|" & drive.DriveType & "|" &
               If(drive.TotalBytes.HasValue, drive.TotalBytes.Value.ToString(Globalization.CultureInfo.InvariantCulture), "")
    End Function

End Class
