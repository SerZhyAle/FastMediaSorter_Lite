#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Strict On

Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks

' FMSWIN-0373 P5. REMOTE-CONTROL 0.6 rule 1: discovery is opt-in. A device advertises `command-v1` only at an `enroll` made while its
' switch is on, and only when it holds the e2e key (the capability is meaningless without the sealed scheme: `hello` carries none, and
' the target answers only an envelope sealed to its key). The server keeps what the last `enroll` declared.
'
' So a change of the switch has no wire effect by itself: the device presents its new declaration by an `enroll` under the SAME device
' id (DEVICE-EXCHANGE 1.18 item AG; the key is kept and the token rotates, item DF) with a pairing code asked from its own live stream -
' the road a first key takes (ExchangeKeyUpgrade). This file holds the two decisions of that refresh and the small non-secret value it
' keeps:
'
'   - WANTED   = the switch is on AND the device holds its key;
'   - DECLARED = what the last SUCCESSFUL `enroll` of this device id carried (one value per program, a list of device ids);
'   - DUE      = WANTED differs from DECLARED.
'
' The local switch applies at once, whatever the wire says: the target reads the switch itself (rule 8). A refresh that fails or cannot
' run (offline, a server without pairing, a stream that carries a broadcast) leaves the switch as the person set it and is asked again at
' the next session start or change of the directory, paced by ExchangeKeyUpgradeGate - never a retry storm.
'
' The test build of rule 17 (compile constant REMOTE_CONFORMANCE_BUILD, defined by no shipping project) holds the refresh back when the
' switch has been turned OFF, so the stale advertisement of case R1b (a request reaches a switched-off target) is produced on demand
' and not waited for. Nothing else differs in that build.
'
' Nothing here is secret: the value is a list of device ids the server already holds. It is kept out of LogPackage.SafeSettingNames
' like the other Exchange_ values, and out of every settings export (it is not a member of ModernViewerPreferences).

''' <summary>The decisions of the declaration of `command-v1`.</summary>
Friend NotInheritable Class ExchangeCommandDeclaration

    Private Sub New()
    End Sub

    ''' <summary>The capability string on the wire (REMOTE-CONTROL 0.6 rule 1). Declared next to `e2e-v1`, never alone.</summary>
    Friend Const Capability As String = "command-v1"

    ''' <summary>True when this device should be advertising `command-v1`: its switch is on and it holds the key.</summary>
    Friend Shared Function Wanted(commandSwitch As IExchangeCommandSwitch, hasKey As Boolean) As Boolean
        Return hasKey AndAlso commandSwitch IsNot Nothing AndAlso commandSwitch.IsOn
    End Function

    ''' <summary>True when this device should advertise `command-v1`: either personal circle mode is active or the strict switch is on, with a device key.</summary>
    Friend Shared Function Wanted(commandSwitch As IExchangeCommandSwitch, hasKey As Boolean, personalActive As Boolean) As Boolean
        Return hasKey AndAlso (personalActive OrElse (commandSwitch IsNot Nothing AndAlso commandSwitch.IsOn))
    End Function

    ''' <summary>True when the server's copy of the declaration differs from the wanted one and an `enroll` should present the new one.</summary>
    Friend Shared Function IsDue(wanted As Boolean, declared As Boolean) As Boolean
        If wanted = declared Then Return False
#If REMOTE_CONFORMANCE_BUILD Then
        ' R1b is produced, not waited for: after the switch goes off this build keeps the advertisement, so a request can reach the target
        If declared AndAlso Not wanted Then Return False
#End If
        Return True
    End Function

End Class

''' <summary>What the last successful `enroll` of a device id declared. Injectable; reading creates nothing.</summary>
Friend Interface IExchangeCommandDeclaredStore
    ''' <summary>True when the last successful `enroll` of this id carried `command-v1`; False when it did not or none is recorded.</summary>
    Function IsDeclared(deviceId As String) As Boolean
    ''' <summary>Records what a successful `enroll` of this id carried.</summary>
    Sub Record(deviceId As String, declared As Boolean)
    ''' <summary>The id is gone (the entry or the account was removed): nothing about it is kept.</summary>
    Sub Forget(deviceId As String)
End Interface

''' <summary>A store that holds nothing and records nothing: the default of a port nobody wired.</summary>
Friend NotInheritable Class ExchangeNoCommandDeclaredStore
    Implements IExchangeCommandDeclaredStore

    Public Function IsDeclared(deviceId As String) As Boolean Implements IExchangeCommandDeclaredStore.IsDeclared
        Return False
    End Function

    Public Sub Record(deviceId As String, declared As Boolean) Implements IExchangeCommandDeclaredStore.Record
    End Sub

    Public Sub Forget(deviceId As String) Implements IExchangeCommandDeclaredStore.Forget
    End Sub

End Class

''' <summary>A store that can also keep the capability set the last accepted `enroll` of a device id carried.</summary>
Friend Interface IExchangeDeclaredSetStore
    Function AcceptedSet(deviceId As String) As String
    Sub RecordAcceptedSet(deviceId As String, capabilitySet As String)
End Interface

' DEVICE-EXCHANGE 1.51 item JM (FMSWIN-1445): a declaration stays current. The server reads what the last `enroll` declared, so a program
' updated in place compares that with what it can declare now and, when they differ, enrolls again under the same id - the same road as
' the declaration of `command-v1` above, which keeps owning that one capability and is left out of the comparison.

''' <summary>The decisions of keeping a device's declared capabilities current.</summary>
Friend NotInheritable Class ExchangeCapabilityDeclaration

    ''' <summary>How long a link waits for the server to list the refreshed declaration.</summary>
    Friend Const LinkWaitMs As Integer = 15000

    Private _memoryId As String = ""
    Private _memorySet As String = ""
    Private ReadOnly _store As IExchangeDeclaredSetStore

    Friend Sub New(store As IExchangeCommandDeclaredStore)
        _store = TryCast(store, IExchangeDeclaredSetStore)
    End Sub

    ''' <summary>What a device declares besides `command-v1`: `pin-v1` for a resource consumer, and only beside a key `e2e-v1`,
    ''' `schedule-v1` and `circle-v1`. The one list `enroll`, `register` and the comparison share.</summary>
    Friend Shared Function Declarable(isResourceConsumer As Boolean, hasKey As Boolean) As List(Of String)
        Dim list As New List(Of String)
        If isResourceConsumer Then list.Add("pin-v1")
        If hasKey Then
            list.Add(ExchangeSealedNames.CapabilityE2e)
            list.Add(ExchangeWire.CapabilitySchedule)
            ' DEVICE-EXCHANGE 1.43 item IS: circle-v1 is declared only alongside e2e-v1 and widens no access before an explicit link.
            list.Add(ExchangeWire.CapabilityCircle)
        End If
        Return list
    End Function

    ''' <summary>A capability list as one comparable word, `command-v1` left out.</summary>
    Friend Shared Function SetOf(capabilities As IEnumerable(Of String)) As String
        Return String.Join("|", capabilities.Where(Function(c) Not String.Equals(c, ExchangeCommandDeclaration.Capability, StringComparison.Ordinal)).
                           Distinct(StringComparer.Ordinal).OrderBy(Function(c) c, StringComparer.Ordinal))
    End Function

    ''' <summary>True when the server's record of this device names another set than this program can declare now, and that set was not
    ''' already accepted: a server that keeps the old record is not asked again until the set changes. A record without a key belongs to
    ''' the first-key upgrade, never to this.</summary>
    Friend Function IsDue(own As ExchangeDeviceRecord, isResourceConsumer As Boolean) As Boolean
        If own Is Nothing OrElse own.E2eKem.Length = 0 Then Return False
        Dim wanted As String = SetOf(Declarable(isResourceConsumer, True))
        If String.Equals(wanted, SetOf(own.Capabilities), StringComparison.Ordinal) Then Return False
        ' DEVICE-EXCHANGE 1.57 item JZ: when an older build ran and left the stored circle record in place without circle-v1,
        ' bypass the stale persisted AcceptedSet from before the downgrade (still suppress loops within one process run).
        If own.Circle IsNot Nothing AndAlso Not own.HasCapability(ExchangeWire.CapabilityCircle) Then
            Return Not (String.Equals(_memoryId, own.DeviceId, StringComparison.Ordinal) AndAlso
                        String.Equals(wanted, _memorySet, StringComparison.Ordinal))
        End If
        Return Not String.Equals(wanted, Accepted(own.DeviceId), StringComparison.Ordinal)
    End Function

    Private Function Accepted(deviceId As String) As String
        If String.Equals(_memoryId, deviceId, StringComparison.Ordinal) Then Return _memorySet
        Return If(_store Is Nothing, "", _store.AcceptedSet(deviceId))
    End Function

    ''' <summary>After an accepted refresh: what it carried is not presented a second time.</summary>
    Friend Sub RecordAccepted(deviceId As String, capabilities As IEnumerable(Of String))
        _memorySet = SetOf(capabilities)
        _memoryId = deviceId
        If _store IsNot Nothing Then _store.RecordAcceptedSet(deviceId, _memorySet)
    End Sub

    ''' <summary>Before a link is handed out: the server refuses a join to a device it does not list with `circle-v1`, so a stale record
    ''' is refreshed first and waited for (the refresh swaps the stream, so for a moment there is no session at all). False when a stale
    ''' record was seen and the server still does not list the capability; True when it does, or when no directory says otherwise.</summary>
    Friend Shared Async Function EnsureLinkableAsync(current As Func(Of ExchangeControlSession), refresh As Func(Of Task), ct As CancellationToken) As Task(Of Boolean)
        Dim deadline As Long = ExchangeCompat.TickCount64 + LinkWaitMs
        Dim seenStale As Boolean = False
        Do
            Dim session As ExchangeControlSession = current()
            Dim own As ExchangeDeviceRecord = ExchangeKeyUpgrade.OwnRecordOf(session)
            If own IsNot Nothing Then
                If own.HasCapability(ExchangeWire.CapabilityCircle) Then Return True
                If Not seenStale Then
                    seenStale = True
                    Await refresh().ConfigureAwait(False)
                    Continue Do
                End If
            ElseIf session IsNot Nothing AndAlso session.Model.HasSnapshot Then
                Return True     ' a directory that does not list this device says nothing about it
            End If
            If ExchangeCompat.TickCount64 >= deadline Then Return Not seenStale
            Await Task.Delay(200, ct).ConfigureAwait(False)
        Loop
    End Function

End Class

''' <summary>The declared flags of one program as ONE registry value: the device ids that declared `command-v1`, separated by commas.
''' The viewer has up to 16 devices (one per entry), the Share Manager one; the list is capped so a stale value cannot grow.</summary>
Friend NotInheritable Class ExchangeCommandDeclaredStore
    Implements IExchangeCommandDeclaredStore, IExchangeDeclaredSetStore

    Friend Const ViewerName As String = "Exchange_CommandDeclaredViewer"
    Friend Const ShareManagerName As String = "Exchange_CommandDeclaredShareManager"
    Friend Const MaxIds As Integer = 64
    ''' <summary>The second value of a program: the capability set each device id last had accepted (DEVICE-EXCHANGE 1.51 item JM).</summary>
    Friend Const SetSuffix As String = "Set"

    ''' <summary>Every value name, so a test can assert that a dormant run wrote none.</summary>
    Friend Shared ReadOnly AllNames As String() = {ViewerName, ShareManagerName, ViewerName & SetSuffix, ShareManagerName & SetSuffix}

    Private ReadOnly _port As IExchangeSettingsPort
    Private ReadOnly _name As String
    Private ReadOnly _gate As New Object()

    Friend Sub New(program As ExchangeCommandProgram, Optional port As IExchangeSettingsPort = Nothing)
        _name = If(program = ExchangeCommandProgram.ShareManager, ShareManagerName, ViewerName)
        _port = If(port, New ExchangeRegistrySettings())
    End Sub

    Private Shared Function Usable(deviceId As String) As Boolean
        Return Not String.IsNullOrEmpty(deviceId) AndAlso deviceId.IndexOf(","c) < 0
    End Function

    Private Function Read() As List(Of String)
        Dim raw As String = _port.GetValue(_name)
        Dim list As New List(Of String)
        If String.IsNullOrEmpty(raw) Then Return list
        For Each part As String In raw.Split(","c)
            If part.Length > 0 AndAlso Not list.Contains(part) Then list.Add(part)
        Next
        Return list
    End Function

    Public Function IsDeclared(deviceId As String) As Boolean Implements IExchangeCommandDeclaredStore.IsDeclared
        If Not Usable(deviceId) Then Return False
        SyncLock _gate
            Return Read().Contains(deviceId)
        End SyncLock
    End Function

    Public Sub Record(deviceId As String, declared As Boolean) Implements IExchangeCommandDeclaredStore.Record
        If Not Usable(deviceId) Then Return
        SyncLock _gate
            Dim list As List(Of String) = Read()
            Dim has As Boolean = list.Contains(deviceId)
            If declared = has Then Return
            If declared Then
                list.Add(deviceId)
                While list.Count > MaxIds
                    list.RemoveAt(0)
                End While
            Else
                list.Remove(deviceId)
            End If
            Write(list)
        End SyncLock
    End Sub

    Public Sub Forget(deviceId As String) Implements IExchangeCommandDeclaredStore.Forget
        Record(deviceId, False)
        RecordAcceptedSet(deviceId, "")
    End Sub

    Private Function ReadSets() As List(Of String)
        Dim raw As String = _port.GetValue(_name & SetSuffix)
        If String.IsNullOrEmpty(raw) Then Return New List(Of String)
        Return raw.Split({";"c}, StringSplitOptions.RemoveEmptyEntries).ToList()
    End Function

    Public Function AcceptedSet(deviceId As String) As String Implements IExchangeDeclaredSetStore.AcceptedSet
        If Not Usable(deviceId) Then Return ""
        SyncLock _gate
            Dim found As String = ReadSets().FirstOrDefault(Function(e) e.StartsWith(deviceId & "=", StringComparison.Ordinal))
            Return If(found Is Nothing, "", found.Substring(deviceId.Length + 1))
        End SyncLock
    End Function

    Public Sub RecordAcceptedSet(deviceId As String, capabilitySet As String) Implements IExchangeDeclaredSetStore.RecordAcceptedSet
        If Not Usable(deviceId) Then Return
        SyncLock _gate
            Dim list As List(Of String) = ReadSets()
            Dim removed As Integer = list.RemoveAll(Function(e) e.StartsWith(deviceId & "=", StringComparison.Ordinal))
            If String.IsNullOrEmpty(capabilitySet) Then
                If removed = 0 Then Return
            Else
                list.Add(deviceId & "=" & capabilitySet)
                While list.Count > MaxIds
                    list.RemoveAt(0)
                End While
            End If
            Try
                If list.Count = 0 Then
                    _port.DeleteValue(_name & SetSuffix)
                Else
                    _port.SetValue(_name & SetSuffix, String.Join(";", list))
                End If
            Catch ex As Exception When TypeOf ex Is System.Security.SecurityException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is IO.IOException
                ' a set that could not be kept costs one more `enroll` at the next start
            End Try
        End SyncLock
    End Sub

    Private Sub Write(list As List(Of String))
        Try
            If list.Count = 0 Then
                _port.DeleteValue(_name)
            Else
                _port.SetValue(_name, String.Join(",", list))
            End If
        Catch ex As Exception When TypeOf ex Is System.Security.SecurityException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is IO.IOException
            ' a value that could not be kept is asked again at the next session start: the refresh is idempotent
        End Try
    End Sub

End Class
#End If
