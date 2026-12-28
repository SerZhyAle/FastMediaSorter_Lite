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

    ''' <summary>Combines a device display name and its program label without hiding the program when the name contains parentheses (DEVICE-EXCHANGE item JA, DN-3).</summary>
    Friend Shared Function DeviceWithProgram(name As String, program As String) As String
        Dim cleanName As String = If(name, String.Empty).Trim()
        Dim cleanProgram As String = If(program, String.Empty).Trim()
        If cleanProgram.Length = 0 Then Return cleanName
        If cleanName.Length = 0 Then Return cleanProgram
        Return cleanName & " - " & cleanProgram
    End Function

    ''' <summary>The name of a device the window shows: its own name, else the first 8 characters of its id cut with <c>..</c>.</summary>
    Friend Shared Function DeviceDisplayName(controller As ExternalControlController) As String
        Return If(String.IsNullOrWhiteSpace(controller.DeviceName), CutWithDots(controller.DeviceId, 8), controller.DeviceName)
    End Function

    ''' <summary>The header of a device row: its name, its program name, its presence (online, or offline since the last time it was seen) and, when known, its transport.</summary>
    Friend Shared Function DeviceCaption(controller As ExternalControlController) As String
        Dim parts As New List(Of String) From {DeviceDisplayName(controller)}
        Dim programLabel As String = ExternalControlWords.ProgramDisplayName(controller.Program)
        If programLabel.Length > 0 Then parts.Add(programLabel)
        Dim presence As ExternalControlPresence = PresenceOf(controller.IsOnline, controller.LastSeen)
        If presence.IsOnline Then
            parts.Add(ExternalControlWords.Text(ExternalControlKeys.Online))
        ElseIf presence.OfflineSince.HasValue Then
            Dim offlineKey As String = If(controller.DeclaresCommand, ExternalControlKeys.OfflineSince, ExternalControlKeys.LastSeen)
            parts.Add(ExternalControlWords.TextF(offlineKey, presence.OfflineSince.Value.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)))
        End If
        If controller.Transport.HasValue Then
            parts.Add(ExternalControlWords.Text(If(controller.Transport.Value = RemoteControlTransportKind.Drive,
                                                   ExternalControlKeys.TransportViaGd, ExternalControlKeys.TransportServer)))
        End If
        Return String.Join(CaptionSeparator, parts)
    End Function

    ''' <summary>Writes a class choice of a ticked device through the entry's one writer. False when the entry has no writer, the switch is not on
    ''' (<paramref name="listeningOn"/>, rule 8) or the device is no longer listed with the key the window showed; otherwise what the writer says.</summary>
    Friend Shared Function SaveChoice(entry As ExternalControlEntry, listeningOn As Boolean, controller As ExternalControlController, risk As RemoteControlRisk, choice As ExternalControlChoice) As Boolean
        If entry.UpdateSettings Is Nothing OrElse Not listeningOn OrElse Not StillListed(If(entry.Controllers Is Nothing, Nothing, entry.Controllers.Invoke()), controller.DeviceId, controller.KeyId) Then Return False
        Return entry.UpdateSettings.Invoke(Function(settings) ApplyChoice(settings, entry.Id, controller.DeviceId, risk, choice))
    End Function

    ''' <summary>FMSWIN-0625 (WINDOW.md C1, REMOTE-CONTROL 0.11 rule 14): the header of a C1 device row - the device's own name
    ''' (else its id cut to eight characters with <c>..</c>), its program name, its presence (online, or offline since the last
    ''' time it was seen) and the transport that reaches it. The transport is always shown: it is the fact a person picks by.</summary>
    Friend Shared Function TargetDeviceCaption(device As RemoteControlTargetDevice) As String
        If device Is Nothing Then Return String.Empty
        Dim parts As New List(Of String) From {
            If(String.IsNullOrWhiteSpace(device.DeviceName), CutWithDots(device.DeviceId, 8), device.DeviceName)}
        Dim programLabel As String = ExternalControlWords.ProgramDisplayName(device.ProgramName)
        If programLabel.Length > 0 Then parts.Add(programLabel)
        Dim presence As ExternalControlPresence = PresenceOf(device.IsOnline, device.LastSeen)
        If presence.IsOnline Then
            parts.Add(ExternalControlWords.Text(ExternalControlKeys.Online))
        ElseIf presence.OfflineSince.HasValue Then
            parts.Add(ExternalControlWords.TextF(ExternalControlKeys.OfflineSince,
                presence.OfflineSince.Value.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)))
        End If
        parts.Add(ExternalControlWords.Text(If(device.Transport = RemoteControlTransportKind.Drive,
                                               ExternalControlKeys.TransportViaGd, ExternalControlKeys.TransportServer)))
        Return String.Join(CaptionSeparator, parts)
    End Function

    ''' <summary>The name of a C1 device row: its own name, else its id cut to eight characters with <c>..</c>.</summary>
    Friend Shared Function TargetDeviceName(device As RemoteControlTargetDevice) As String
        If device Is Nothing Then Return String.Empty
        Return If(String.IsNullOrWhiteSpace(device.DeviceName), CutWithDots(device.DeviceId, 8), device.DeviceName)
    End Function

    ''' <summary>FMSWIN-0625 (WINDOW.md C2, REMOTE-CONTROL 0.11 rule 13): the line the window shows under a verb for the outcome of
    ''' the last ask of the chosen device - the refusal sentence of the answer's DEVICE-EXCHANGE 1.18 item GE row with its next
    ''' step, the data of a done answer as the one «key: value» line, else the outcome word of the answer's status. Never the
    ''' answer's <c>message</c>.</summary>
    Friend Shared Function AnswerText(outcome As RemoteControlSendOutcome) As String
        If outcome Is Nothing OrElse outcome.Answer Is Nothing Then Return String.Empty
        Dim refusal As String = ExternalControlWords.RefusalRowText(outcome.Row)
        If Not String.IsNullOrEmpty(refusal) Then Return refusal
        ' the pressed answer of a `device ask`, or why the question was not sent
        If outcome.Sent IsNot Nothing AndAlso outcome.Sent.Detail.Length > 0 Then Return outcome.Sent.Detail
        If outcome.Answer.Status = RemoteControlStatus.Done Then
            Dim data As String = ExternalControlWords.DataLine(outcome.Answer.DataJson)
            If data.Length > 0 Then Return data
        End If
        If outcome.Answer.Status = RemoteControlStatus.Accepted Then
            Dim restartText As String = ExternalControlWords.AcceptedRestartText(
                ExternalControlWords.RestartReturnToken(outcome.Answer.DataJson))
            If Not String.IsNullOrEmpty(restartText) Then Return restartText
        End If
        Return ExternalControlWords.OutcomeWord(outcome.Sent.OutcomeToken)
    End Function

End Class
#End If
