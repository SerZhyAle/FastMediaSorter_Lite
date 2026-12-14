#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Globalization

''' <summary>Fixtures of the REMOTE-CONTROL decision core tests (FMSWIN-0373 P3): a clock, a catalogue, a ticked controller and a
''' request builder, so each fact reads as the case of the contract it names.</summary>
''' <remarks>A Module member is visible by its bare name everywhere in the project, so every member here must carry a
''' name no undeclared loop variable could take (FMSWIN-0432: `Entry` shadowed `For Each entry` across the suite).</remarks>
Friend Module RemoteControlTestKit

    Friend ReadOnly Now0 As New DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero)

    Friend Const KitEntryId As String = "entry-1"
    Friend Const ControllerId As String = "dev-ctl-1"
    Friend Const ControllerKey As String = "key-1"
    Friend Const ControllerName As String = "Phone of the person"

    ''' <summary>safe status and go (with two options), a reads-user-data verb, a safe verb that always asks (rule 17),
    ''' and device exec (0.12 rule 27: runs-code with command and timeout).</summary>
    Friend Function Catalogue() As IRemoteControlVerbCatalogue
        Return New RemoteControlVerbCatalogue(New RemoteControlVerbInfo() {
            New RemoteControlVerbInfo("status", RemoteControlRisk.Safe, RemoteControlConfirm.Grant, Nothing),
            New RemoteControlVerbInfo("go", RemoteControlRisk.Safe, RemoteControlConfirm.Grant, New String() {"target", "mode"}),
            New RemoteControlVerbInfo("conformance read", RemoteControlRisk.ReadsUserData, RemoteControlConfirm.Grant, Nothing),
            New RemoteControlVerbInfo("conformance confirm", RemoteControlRisk.Safe, RemoteControlConfirm.Device, Nothing),
            New RemoteControlVerbInfo("device exec", RemoteControlRisk.RunsCode, RemoteControlConfirm.Grant, New String() {"command", "timeout"})})
    End Function

    ''' <summary>The switch on and one controller ticked: safe with consent always, nothing else (rules 8 to 10).</summary>
    Friend Function Ticked() As RemoteControlSettings
        Return RemoteControlSettings.Off.WithListening(True).TickController(KitEntryId, ControllerId, ControllerKey, ControllerName)
    End Function

    Friend Function Instant(moment As DateTimeOffset) As String
        Return moment.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)
    End Function

    ''' <summary>The clear payload of a request. args is the JSON text of the object.</summary>
    Friend Function Json(verb As String, Optional args As String = "{}", Optional issuedAt As DateTimeOffset? = Nothing, Optional ttl As Integer = 120) As String
        Dim at As DateTimeOffset = If(issuedAt.HasValue, issuedAt.Value, Now0)
        Return "{""v"":1,""verb"":""" & verb & """,""args"":" & args & ",""issuedAt"":""" & Instant(at) & """,""ttlSeconds"":" & ttl.ToString(CultureInfo.InvariantCulture) & "}"
    End Function

    Friend Function Inbound(json As String, Optional requestId As String = "req-1", Optional controllerId As String = ControllerId, Optional keyId As String = ControllerKey) As RemoteControlInbound
        Return New RemoteControlInbound(KitEntryId, New RemoteControlControllerRef(controllerId, keyId), requestId, RemoteControlRequestParser.Parse(json))
    End Function

    Friend Function Judge(settings As RemoteControlSettings, inbound As RemoteControlInbound, Optional now As DateTimeOffset? = Nothing, Optional ring As IRemoteControlRingReader = Nothing, Optional consentGiven As Boolean = False) As RemoteControlDecision
        Return RemoteControlJudge.Judge(settings, inbound, If(now.HasValue, now.Value, Now0), Catalogue(), ring, consentGiven)
    End Function

    ''' <summary>The directory as the account lists it after the controller was revoked: only another device.</summary>
    Friend Function DirectoryWithoutController() As IEnumerable(Of RemoteControlDirectoryDevice)
        Return New RemoteControlDirectoryDevice() {New RemoteControlDirectoryDevice("dev-other", "key-other", True)}
    End Function

End Module
#End If
