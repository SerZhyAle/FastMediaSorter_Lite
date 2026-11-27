#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq

' FMSWIN-0402 13-C3 (row N-5): the members of the model that read the window's ports (ExternalControlController, ExternalControlEntry of
' ExternalControlPorts.vb) and its words. They live in this partial file, not in ExternalControlModel.vb, because tests/Lite.Tests links
' the pure model file alone and the ports file is not linked there (it names WinForms types). The Share Manager links the folder by a
' wildcard and the modern viewer by its glob, so both compile this file; the net48 project lists no external-control file.
' Whole-file "#If Not NETFRAMEWORK": the feature is not in the x86 fallback.

Partial Public NotInheritable Class ExternalControlModel

    ''' <summary>The device is still in the account's list with the key the window showed (a device that left, or whose key changed, is never ticked).
    ''' Nothing for the list is "not listed".</summary>
    Friend Shared Function StillListed(controllers As IReadOnlyList(Of ExternalControlController), deviceId As String, keyId As String) As Boolean
        If controllers Is Nothing Then Return False
        Return controllers.Any(Function(d) String.Equals(d.DeviceId, deviceId, StringComparison.Ordinal) AndAlso
                                           String.Equals(d.KeyId, keyId, StringComparison.Ordinal))
    End Function

    ''' <summary>The name of a device the window shows: its own name, else the first 8 characters of its id cut with <c>..</c>.</summary>
    Friend Shared Function DeviceDisplayName(controller As ExternalControlController) As String
        Return If(String.IsNullOrWhiteSpace(controller.DeviceName), CutWithDots(controller.DeviceId, 8), controller.DeviceName)
    End Function

    ''' <summary>The header of a device row: its name, its program name and its presence (online, or offline since the last time it was seen).</summary>
    Friend Shared Function DeviceCaption(controller As ExternalControlController) As String
        Dim parts As New List(Of String) From {DeviceDisplayName(controller)}
        If controller.Program.Length > 0 Then parts.Add(controller.Program)
        Dim presence As ExternalControlPresence = PresenceOf(controller.IsOnline, controller.LastSeen)
        If presence.IsOnline Then
            parts.Add(ExternalControlWords.Text(ExternalControlKeys.Online))
        ElseIf presence.OfflineSince.HasValue Then
            parts.Add(ExternalControlWords.TextF(ExternalControlKeys.OfflineSince, presence.OfflineSince.Value.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)))
        End If
        Return String.Join(CaptionSeparator, parts)
    End Function

    ''' <summary>Writes a class choice of a ticked device through the entry's one writer. False when the entry has no writer, the switch is not on
    ''' (<paramref name="listeningOn"/>, rule 8) or the device is no longer listed with the key the window showed; otherwise what the writer says.</summary>
    Friend Shared Function SaveChoice(entry As ExternalControlEntry, listeningOn As Boolean, controller As ExternalControlController, risk As RemoteControlRisk, choice As ExternalControlChoice) As Boolean
        If entry.UpdateSettings Is Nothing OrElse Not listeningOn OrElse Not StillListed(If(entry.Controllers Is Nothing, Nothing, entry.Controllers.Invoke()), controller.DeviceId, controller.KeyId) Then Return False
        Return entry.UpdateSettings.Invoke(Function(settings) ApplyChoice(settings, entry.Id, controller.DeviceId, risk, choice))
    End Function

End Class
#End If
