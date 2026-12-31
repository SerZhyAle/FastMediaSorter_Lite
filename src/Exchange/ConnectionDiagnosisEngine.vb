#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Strict On

Imports System.Collections
Imports System.Collections.Generic
Imports System.Net
Imports System.Net.NetworkInformation
Imports System.Net.Sockets
Imports System.Reflection
Imports System.Runtime.InteropServices
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>
''' Target of the connection check.
''' </summary>
Public Enum ConnectionDiagnosisTarget
    Server = 1
    Device = 2
End Enum

''' <summary>
''' Outcome of an individual check step probe (Spec 232 rule 1).
''' </summary>
Public Enum ProbeOutcome
    Passed = 1
    Failed = 2
    CouldNotCheck = 3
End Enum

''' <summary>
''' Context information supplied to the diagnosis engine.
''' </summary>
Public Class ConnectionDiagnosisContext
    Public Property Host As String = String.Empty
    Public Property Port As Integer = 0
    Public Property Target As ConnectionDiagnosisTarget = ConnectionDiagnosisTarget.Server
    Public Property InitialMessage As ConnectionDiagnosisMessage = Nothing
    Public Property IsTls As Boolean = True
    Public Property VpnActiveOverride As Nullable(Of Boolean) = Nothing
    Public Property CertificateTimeInvalid As Boolean = False
    Public Property PlatformValid As Nullable(Of Boolean) = Nothing
    ''' <summary>
    ''' When False, omits the Invitation step (step 13) from walked diagnosis for sign-in-only consumers that never register.
    ''' Defaults to True to preserve existing behavior.
    ''' </summary>
    Public Property IncludeInvitationStep As Boolean = True

    Public Sub New()
    End Sub

    Public Sub New(host As String, port As Integer, Optional target As ConnectionDiagnosisTarget = ConnectionDiagnosisTarget.Server, Optional initialMessage As ConnectionDiagnosisMessage = Nothing)
        Me.Host = If(host, String.Empty).Trim()
        Me.Port = port
        Me.Target = target
        Me.InitialMessage = If(initialMessage, ConnectionDiagnosisMessages.UnreachableServer)
    End Sub
End Class

''' <summary>
''' Result of running the step-by-step diagnosis.
''' </summary>
Public Class ConnectionDiagnosisResult
    Public Property InitialMessage As ConnectionDiagnosisMessage
    Public Property Target As ConnectionDiagnosisTarget
    Public Property Route As ConnectionDiagnosisApplies
    Public Property FirstFailedStep As Nullable(Of ConnectionDiagnosisStep)
    Public Property StepOutcomes As New Dictionary(Of ConnectionDiagnosisStep, ProbeOutcome)()
    Public Property WalkedSteps As New List(Of ConnectionDiagnosisStep)()

    Public Sub New(message As ConnectionDiagnosisMessage, target As ConnectionDiagnosisTarget, route As ConnectionDiagnosisApplies)
        Me.InitialMessage = message
        Me.Target = target
        Me.Route = route
    End Sub

    ''' <summary>
    ''' Returns FirstFailedStep only when its recorded outcome (if present) is Failed.
    ''' Prevents reporting a passed or unchecked step as failed.
    ''' </summary>
    Friend Function ConfirmedFailedStep() As Nullable(Of ConnectionDiagnosisStep)
        If Not FirstFailedStep.HasValue Then Return Nothing
        Dim outcome As ProbeOutcome = Nothing
        If StepOutcomes IsNot Nothing AndAlso StepOutcomes.TryGetValue(FirstFailedStep.Value, outcome) Then
            If outcome <> ProbeOutcome.Failed Then Return Nothing
        End If
        Return FirstFailedStep
    End Function

    ''' <summary>
    ''' Returns the step(s) relevant to show under "what to try" (DEVICE-EXCHANGE items CY and DA):
    ''' the first failed step, else the first step that could not be checked, else the fixed step of
    ''' a non-walked message, else (for an unprobed manual result) the first walked step.
    ''' </summary>
    Friend Function RelevantSteps() As List(Of ConnectionDiagnosisStep)
        Dim list As New List(Of ConnectionDiagnosisStep)()
        Dim failed As Nullable(Of ConnectionDiagnosisStep) = ConfirmedFailedStep()
        If failed.HasValue Then
            list.Add(failed.Value)
            Return list
        End If

        If WalkedSteps IsNot Nothing AndAlso WalkedSteps.Count > 0 AndAlso StepOutcomes IsNot Nothing AndAlso StepOutcomes.Count > 0 Then
            For Each st As ConnectionDiagnosisStep In WalkedSteps
                Dim outcome As ProbeOutcome = Nothing
                If StepOutcomes.TryGetValue(st, outcome) AndAlso outcome = ProbeOutcome.Failed Then
                    list.Add(st)
                    Return list
                End If
            Next
            For Each st As ConnectionDiagnosisStep In WalkedSteps
                Dim outcome As ProbeOutcome = Nothing
                If StepOutcomes.TryGetValue(st, outcome) AndAlso outcome = ProbeOutcome.CouldNotCheck Then
                    list.Add(st)
                    Return list
                End If
            Next
        End If

        If InitialMessage IsNot Nothing AndAlso Not InitialMessage.IsWalked AndAlso InitialMessage.StepValue.HasValue Then
            list.Add(InitialMessage.StepValue.Value)
            Return list
        End If

        If WalkedSteps IsNot Nothing AndAlso WalkedSteps.Count > 0 AndAlso (StepOutcomes Is Nothing OrElse StepOutcomes.Count = 0) Then
            list.Add(WalkedSteps(0))
        End If
        Return list
    End Function

    ''' <summary>
    ''' Spec 232 rule 6: Support bundle diagnostic code serialization.
    ''' Contains step and message codes only; NEVER contains an address, login, password or fingerprint.
    ''' </summary>
    Public Function ToRedactedDiagnosticString() As String
        Dim sb As New System.Text.StringBuilder()
        sb.Append("msg=").Append(If(InitialMessage?.Code, "unknown"))
        sb.Append(";target=").Append(If(Target = ConnectionDiagnosisTarget.Server, "server", "device"))
        sb.Append(";route=").Append(If(Route = ConnectionDiagnosisApplies.Network, "network", "internet"))
        Dim confirmedFail As Nullable(Of ConnectionDiagnosisStep) = ConfirmedFailedStep()
        If confirmedFail.HasValue Then
            sb.Append(";fail=").Append(ConnectionDiagnosisStepInfo.IdOf(confirmedFail.Value))
        Else
            sb.Append(";fail=none")
        End If
        sb.Append(";walk=")
        Dim first As Boolean = True
        If WalkedSteps IsNot Nothing Then
            For Each st As ConnectionDiagnosisStep In WalkedSteps
                If Not first Then sb.Append(",")
                first = False
                sb.Append(ConnectionDiagnosisStepInfo.IdOf(st))
                Dim outcome As ProbeOutcome = Nothing
                If StepOutcomes IsNot Nothing AndAlso StepOutcomes.TryGetValue(st, outcome) Then
                    sb.Append(":").Append(outcome.ToString().ToLowerInvariant())
                End If
            Next
        End If
        Return sb.ToString()
    End Function

    Public Overrides Function ToString() As String
        Return ToRedactedDiagnosticString()
    End Function
End Class

''' <summary>
''' Probe provider seam for testing.
''' </summary>
Public Interface IConnectionDiagnosisProbeProvider
    Function ProbeAsync(stepValue As ConnectionDiagnosisStep, context As ConnectionDiagnosisContext, ct As CancellationToken) As Task(Of ProbeOutcome)
End Interface

''' <summary>
''' Spec 232 rules 1, 2, 4: Read-only diagnosis engine for connection failures.
''' Runs only on explicit user request; changes no system settings; stops at first failure.
''' </summary>
Public Class ConnectionDiagnosisEngine

    Private Shared _lastRedactedSummary As String = ""

    ''' <summary>
    ''' Spec 232 rule 6: Redacted step codes of the last diagnosis for the support bundle (never an address, login, fingerprint or server name).
    ''' </summary>
    Public Shared Property LastRedactedSummary As String
        Get
            Return Volatile.Read(_lastRedactedSummary)
        End Get
        Set(value As String)
            Volatile.Write(_lastRedactedSummary, If(value, ""))
        End Set
    End Property

    Private ReadOnly _probeProvider As IConnectionDiagnosisProbeProvider

    Public Sub New(Optional probeProvider As IConnectionDiagnosisProbeProvider = Nothing)
        _probeProvider = If(probeProvider, New DefaultConnectionDiagnosisProbeProvider())
    End Sub

    ''' <summary>
    ''' Normalizes a host or literal IP string by trimming whitespace, surrounding IPv6 brackets, and trailing DNS dots.
    ''' </summary>
    Friend Shared Function NormalizeHost(host As String) As String
        If String.IsNullOrWhiteSpace(host) Then Return String.Empty
        Dim clean As String = host.Trim().TrimEnd("."c).Trim("["c, "]"c).TrimEnd("."c)
        Return clean.Trim()
    End Function

    ''' <summary>
    ''' Classifies whether a host belongs to the local network or the internet (item CY).
    ''' </summary>
    Public Shared Function RouteOf(host As String) As ConnectionDiagnosisApplies
        If String.IsNullOrWhiteSpace(host) Then Return ConnectionDiagnosisApplies.Network
        Dim clean As String = NormalizeHost(host)
        If String.IsNullOrEmpty(clean) Then Return ConnectionDiagnosisApplies.Network

        ' Loopback and localhost
        If String.Equals(clean, "localhost", StringComparison.OrdinalIgnoreCase) Then Return ConnectionDiagnosisApplies.Network
        If clean = "127.0.0.1" OrElse clean = "::1" Then Return ConnectionDiagnosisApplies.Network

        Dim ip As IPAddress = Nothing
        If IPAddress.TryParse(clean, ip) Then
            If ip.IsIPv4MappedToIPv6 Then
                ip = ip.MapToIPv4()
            End If
            If IPAddress.IsLoopback(ip) Then Return ConnectionDiagnosisApplies.Network
            If ip.IsIPv6LinkLocal OrElse ip.IsIPv6SiteLocal Then Return ConnectionDiagnosisApplies.Network

            Dim bytes As Byte() = ip.GetAddressBytes()
            If ip.AddressFamily = AddressFamily.InterNetwork Then
                ' RFC 1918 10.0.0.0/8
                If bytes(0) = 10 Then Return ConnectionDiagnosisApplies.Network
                ' RFC 1918 172.16.0.0/12
                If bytes(0) = 172 AndAlso (bytes(1) >= 16 AndAlso bytes(1) <= 31) Then Return ConnectionDiagnosisApplies.Network
                ' RFC 1918 192.168.0.0/16
                If bytes(0) = 192 AndAlso bytes(1) = 168 Then Return ConnectionDiagnosisApplies.Network
                ' Link-local 169.254.0.0/16
                If bytes(0) = 169 AndAlso bytes(1) = 254 Then Return ConnectionDiagnosisApplies.Network
                ' CGNAT 100.64.0.0/10
                If bytes(0) = 100 AndAlso (bytes(1) >= 64 AndAlso bytes(1) <= 127) Then Return ConnectionDiagnosisApplies.Network
            ElseIf ip.AddressFamily = AddressFamily.InterNetworkV6 Then
                ' fc00::/7 (Unique local)
                If (bytes(0) And &HFE) = &HFC Then Return ConnectionDiagnosisApplies.Network
                ' fe80::/10 (Link-local)
                If bytes(0) = &HFE AndAlso (bytes(1) And &HC0) = &H80 Then Return ConnectionDiagnosisApplies.Network
            End If
            Return ConnectionDiagnosisApplies.Internet
        End If

        ' Hostnames without dot: local machine name
        If Not clean.Contains("."c) Then Return ConnectionDiagnosisApplies.Network

        ' Standard LAN domain suffixes
        Dim lower As String = clean.ToLowerInvariant()
        If lower.EndsWith(".local", StringComparison.Ordinal) OrElse
           lower.EndsWith(".lan", StringComparison.Ordinal) OrElse
           lower.EndsWith(".home", StringComparison.Ordinal) OrElse
           lower.EndsWith(".internal", StringComparison.Ordinal) OrElse
           lower.EndsWith(".home.arpa", StringComparison.Ordinal) Then
            Return ConnectionDiagnosisApplies.Network
        End If

        Return ConnectionDiagnosisApplies.Internet
    End Function

    ''' <summary>
    ''' Detects address family of a literal IP host. Returns Nothing if host is a domain name.
    ''' </summary>
    Public Shared Function FamilyOf(host As String) As Nullable(Of AddressFamily)
        If String.IsNullOrWhiteSpace(host) Then Return Nothing
        Dim clean As String = NormalizeHost(host)
        If String.IsNullOrEmpty(clean) Then Return Nothing
        Dim ip As IPAddress = Nothing
        If IPAddress.TryParse(clean, ip) Then
            Return ip.AddressFamily
        End If
        Return Nothing
    End Function

    ''' <summary>
    ''' Computes the ordered list of applicable check steps for the message and context.
    ''' </summary>
    Public Shared Function ApplicableSteps(message As ConnectionDiagnosisMessage, target As ConnectionDiagnosisTarget, route As ConnectionDiagnosisApplies) As List(Of ConnectionDiagnosisStep)
        Return ApplicableSteps(message, target, route, True)
    End Function

    ''' <summary>
    ''' Computes the ordered list of applicable check steps, optionally omitting the Invitation step for sign-in-only consumers.
    ''' </summary>
    Public Shared Function ApplicableSteps(message As ConnectionDiagnosisMessage, target As ConnectionDiagnosisTarget, route As ConnectionDiagnosisApplies, includeInvitationStep As Boolean) As List(Of ConnectionDiagnosisStep)
        Dim list As New List(Of ConnectionDiagnosisStep)()
        If message Is Nothing OrElse Not message.StepValue.HasValue Then Return list

        If Not message.IsWalked Then
            ' Single step defined by table row
            Dim s As ConnectionDiagnosisStep = message.StepValue.Value
            If IsStepApplicable(s, target, route) Then
                list.Add(s)
            End If
            Return list
        End If

        ' Walked message: walk from message.StepValue onwards to the end of the 15 steps
        Dim startStep As ConnectionDiagnosisStep = message.StepValue.Value
        For i As Integer = CInt(startStep) To 15
            Dim s As ConnectionDiagnosisStep = CType(i, ConnectionDiagnosisStep)
            If s = ConnectionDiagnosisStep.Invitation AndAlso Not includeInvitationStep Then
                Continue For
            End If
            If IsStepApplicable(s, target, route) Then
                list.Add(s)
            End If
        Next
        Return list
    End Function

    Private Shared Function IsStepApplicable(stepVal As ConnectionDiagnosisStep, target As ConnectionDiagnosisTarget, route As ConnectionDiagnosisApplies) As Boolean
        Dim stepApplies As ConnectionDiagnosisApplies = ConnectionDiagnosisStepInfo.AppliesOf(stepVal)
        If stepApplies = ConnectionDiagnosisApplies.Network AndAlso route <> ConnectionDiagnosisApplies.Network Then
            Return False
        End If
        If stepApplies = ConnectionDiagnosisApplies.Internet AndAlso route <> ConnectionDiagnosisApplies.Internet Then
            Return False
        End If
        ' windows-public-network applies only to server targets
        If ConnectionDiagnosisStepInfo.IsWindowsOnly(stepVal) AndAlso target <> ConnectionDiagnosisTarget.Server Then
            Return False
        End If
        Return True
    End Function

    ''' <summary>
    ''' Runs the step-by-step diagnosis asynchronously until the first failure or completion.
    ''' </summary>
    Public Async Function DiagnoseAsync(context As ConnectionDiagnosisContext, ct As CancellationToken) As Task(Of ConnectionDiagnosisResult)
        If context Is Nothing Then context = New ConnectionDiagnosisContext()
        Dim msg As ConnectionDiagnosisMessage = If(context.InitialMessage, ConnectionDiagnosisMessages.UnreachableServer)
        Dim route As ConnectionDiagnosisApplies = RouteOf(context.Host)
        Dim result As New ConnectionDiagnosisResult(msg, context.Target, route)

        Dim steps As List(Of ConnectionDiagnosisStep) = ApplicableSteps(msg, context.Target, route, context.IncludeInvitationStep)
        Dim firstCouldNotCheckIndex As Integer = -1

        ' Non-walked wire refusal rows already name the failed step from the server response; do not call probes.
        If Not msg.IsWalked AndAlso msg.Kind = ConnectionDiagnosisKind.Wire Then
            For Each s As ConnectionDiagnosisStep In steps
                ct.ThrowIfCancellationRequested()
                result.StepOutcomes(s) = ProbeOutcome.Failed
                result.WalkedSteps.Add(s)
                result.FirstFailedStep = s
                Exit For
            Next
        Else
            For Each s As ConnectionDiagnosisStep In steps
                ct.ThrowIfCancellationRequested()
                Dim outcome As ProbeOutcome = Await _probeProvider.ProbeAsync(s, context, ct).ConfigureAwait(False)
                result.StepOutcomes(s) = outcome
                result.WalkedSteps.Add(s)

                If outcome = ProbeOutcome.Failed Then
                    result.FirstFailedStep = s
                    ' Stop at the first failure (Spec 232 rule 1)
                    Exit For
                End If
                If outcome = ProbeOutcome.CouldNotCheck AndAlso firstCouldNotCheckIndex < 0 Then
                    firstCouldNotCheckIndex = result.WalkedSteps.Count - 1
                End If
                ' CouldNotCheck or Passed: engine proceeds to find a concrete failure
            Next
        End If

        ' Never mark a passed or unchecked step as failed when no probe failed.
        ' Trim trailing steps after the first inconclusive step so WalkedSteps is not a wall.
        If Not result.FirstFailedStep.HasValue AndAlso firstCouldNotCheckIndex >= 0 Then
            result.WalkedSteps.RemoveRange(firstCouldNotCheckIndex + 1, result.WalkedSteps.Count - firstCouldNotCheckIndex - 1)
        End If

        LastRedactedSummary = result.ToRedactedDiagnosticString()
        Return result
    End Function

End Class

''' <summary>
''' Default read-only probes for Windows desktop.
''' Changes no settings, makes no background queries.
''' </summary>
Public Class DefaultConnectionDiagnosisProbeProvider
    Implements IConnectionDiagnosisProbeProvider

    Private Const PcAsleepTimeoutMs As Integer = 3000
    Private Const ServerInternetTimeoutMs As Integer = 2000
    Private Const AddressLanConnectTimeoutMs As Integer = 3000
    Private Const DnsResolveTimeoutMs As Integer = 2000

    Private Shared ReadOnly TunTokenRegex As New Regex("(^|[^a-z0-9])u?tun\d*([^a-z0-9]|$)", RegexOptions.IgnoreCase Or RegexOptions.CultureInvariant)

    Public Async Function ProbeAsync(stepValue As ConnectionDiagnosisStep, context As ConnectionDiagnosisContext, ct As CancellationToken) As Task(Of ProbeOutcome) Implements IConnectionDiagnosisProbeProvider.ProbeAsync
        Try
            Select Case stepValue
                Case ConnectionDiagnosisStep.PcAsleep
                    Return Await ProbeTcpConnectAsync(context.Host, context.Port, PcAsleepTimeoutMs, treatRefusedAsPassed:=True, ct).ConfigureAwait(False)

                Case ConnectionDiagnosisStep.AddressLan
                    Return Await ProbeAddressLanAsync(context, ct).ConfigureAwait(False)

                Case ConnectionDiagnosisStep.GuestNetwork
                    ' Read-only: Cannot query router AP isolation directly from desktop without router credentials
                    Return ProbeOutcome.CouldNotCheck

                Case ConnectionDiagnosisStep.Vpn
                    If context.VpnActiveOverride.HasValue Then
                        Return If(context.VpnActiveOverride.Value, ProbeOutcome.Failed, ProbeOutcome.Passed)
                    End If
                    Dim vpnActive As Boolean = CheckVpnActive()
                    Return If(vpnActive, ProbeOutcome.Failed, ProbeOutcome.Passed)

                Case ConnectionDiagnosisStep.WindowsPublicNetwork
                    Dim isPublic As Nullable(Of Boolean) = CheckNetworkIsPublic()
                    If Not isPublic.HasValue Then Return ProbeOutcome.CouldNotCheck
                    Return If(isPublic.Value, ProbeOutcome.Failed, ProbeOutcome.Passed)

                Case ConnectionDiagnosisStep.IpFamily
                    Return Await ProbeIpFamilyAsync(context.Host, ct).ConfigureAwait(False)

                Case ConnectionDiagnosisStep.ServerInternet
                    Return Await ProbeTcpConnectAsync(context.Host, context.Port, ServerInternetTimeoutMs, treatRefusedAsPassed:=False, ct).ConfigureAwait(False)

                Case ConnectionDiagnosisStep.PortForward
                    ' From client side, external port forwarding failure is evidenced by connect timeout/refusal from outside
                    Return ProbeOutcome.CouldNotCheck

                Case ConnectionDiagnosisStep.DeviceClock
                    If context.CertificateTimeInvalid Then Return ProbeOutcome.Failed
                    Return ProbeOutcome.Passed

                Case ConnectionDiagnosisStep.Certificate
                    If Not context.PlatformValid.HasValue Then Return ProbeOutcome.CouldNotCheck
                    Return If(context.PlatformValid.Value, ProbeOutcome.Passed, ProbeOutcome.Failed)

                Case ConnectionDiagnosisStep.Credentials
                    If context.InitialMessage Is ConnectionDiagnosisMessages.BadCredentials OrElse
                       context.InitialMessage Is ConnectionDiagnosisMessages.BadCredentialsCode OrElse
                       context.InitialMessage Is ConnectionDiagnosisMessages.SignedOut Then
                        Return ProbeOutcome.Failed
                    End If
                    Return ProbeOutcome.CouldNotCheck

                Case ConnectionDiagnosisStep.SignInRate
                    If context.InitialMessage Is ConnectionDiagnosisMessages.RateLimited Then
                        Return ProbeOutcome.Failed
                    End If
                    Return ProbeOutcome.CouldNotCheck

                Case ConnectionDiagnosisStep.Invitation
                    If context.InitialMessage Is ConnectionDiagnosisMessages.InvitationInvalid OrElse
                       context.InitialMessage Is ConnectionDiagnosisMessages.CertificateNotNamed Then
                        Return ProbeOutcome.Failed
                    End If
                    Return ProbeOutcome.CouldNotCheck

                Case ConnectionDiagnosisStep.DeviceRemoved
                    If context.InitialMessage Is ConnectionDiagnosisMessages.DeviceRevoked Then
                        Return ProbeOutcome.Failed
                    End If
                    Return ProbeOutcome.CouldNotCheck

                Case ConnectionDiagnosisStep.Operator
                    Return ProbeOutcome.CouldNotCheck

                Case Else
                    Return ProbeOutcome.CouldNotCheck
            End Select
        Catch ex As OperationCanceledException
            Return ProbeOutcome.CouldNotCheck
        Catch ex As Exception
            Return ProbeOutcome.CouldNotCheck
        End Try
    End Function

    Private Enum TcpProbeStatus
        Connected = 1
        Refused = 2
        Failed = 3
        TimedOut = 4
        CouldNotCheck = 5
    End Enum

    Private Enum DnsResolveStatus
        Ok = 1
        Failed = 2
        TimedOut = 3
    End Enum

    Private Shared Sub ObserveFaulted(t As Task)
        If t Is Nothing Then Return
        t.ContinueWith(Sub(faulted As Task)
                           Dim unused As Exception = faulted.Exception
                       End Sub,
                       CancellationToken.None,
                       TaskContinuationOptions.OnlyOnFaulted Or TaskContinuationOptions.ExecuteSynchronously,
                       TaskScheduler.Default)
    End Sub

    Private Shared Async Function ProbeTcpConnectAsync(host As String, port As Integer, timeoutMs As Integer, treatRefusedAsPassed As Boolean, ct As CancellationToken) As Task(Of ProbeOutcome)
        Dim clean As String = ConnectionDiagnosisEngine.NormalizeHost(host)
        Dim status As TcpProbeStatus = Await ProbeTcpConnectStatusAsync(clean, port, timeoutMs, ct).ConfigureAwait(False)
        Select Case status
            Case TcpProbeStatus.Connected
                Return ProbeOutcome.Passed
            Case TcpProbeStatus.Refused
                Return If(treatRefusedAsPassed, ProbeOutcome.Passed, ProbeOutcome.Failed)
            Case TcpProbeStatus.CouldNotCheck
                Return ProbeOutcome.CouldNotCheck
            Case Else
                Return ProbeOutcome.Failed
        End Select
    End Function

    Private Shared Async Function ProbeTcpConnectStatusAsync(cleanHost As String, port As Integer, timeoutMs As Integer, ct As CancellationToken) As Task(Of TcpProbeStatus)
        If String.IsNullOrEmpty(cleanHost) OrElse port <= 0 OrElse port > 65535 Then
            Return TcpProbeStatus.CouldNotCheck
        End If
        Try
            Using client As New TcpClient()
                Dim connectTask As Task = client.ConnectAsync(cleanHost, port)
                Dim finished As Task = Await Task.WhenAny(connectTask, Task.Delay(timeoutMs, ct)).ConfigureAwait(False)
                If ct.IsCancellationRequested Then
                    ObserveFaulted(connectTask)
                    Return TcpProbeStatus.CouldNotCheck
                End If
                If finished IsNot connectTask Then
                    ObserveFaulted(connectTask)
                    Return TcpProbeStatus.TimedOut
                End If
                Await connectTask.ConfigureAwait(False)
                If client.Connected Then Return TcpProbeStatus.Connected
                Return TcpProbeStatus.Failed
            End Using
        Catch ex As SocketException
            If ex.SocketErrorCode = SocketError.ConnectionRefused Then
                Return TcpProbeStatus.Refused
            End If
            Return TcpProbeStatus.Failed
        Catch ex As Exception
            Return TcpProbeStatus.Failed
        End Try
    End Function

    Private Shared Async Function ResolveAddressesAsync(cleanHost As String, timeoutMs As Integer, ct As CancellationToken) As Task(Of Tuple(Of DnsResolveStatus, IPAddress()))
        Try
            Dim dnsTask As Task(Of IPAddress()) = Dns.GetHostAddressesAsync(cleanHost)
            Dim finished As Task = Await Task.WhenAny(dnsTask, Task.Delay(timeoutMs, ct)).ConfigureAwait(False)
            If ct.IsCancellationRequested OrElse finished IsNot dnsTask Then
                ObserveFaulted(dnsTask)
                Return Tuple.Create(DnsResolveStatus.TimedOut, Array.Empty(Of IPAddress)())
            End If
            Dim addrs As IPAddress() = Await dnsTask.ConfigureAwait(False)
            If addrs Is Nothing OrElse addrs.Length = 0 Then
                Return Tuple.Create(DnsResolveStatus.Failed, Array.Empty(Of IPAddress)())
            End If
            Return Tuple.Create(DnsResolveStatus.Ok, addrs)
        Catch ex As OperationCanceledException
            Return Tuple.Create(DnsResolveStatus.TimedOut, Array.Empty(Of IPAddress)())
        Catch ex As SocketException
            Return Tuple.Create(DnsResolveStatus.Failed, Array.Empty(Of IPAddress)())
        Catch ex As Exception
            Return Tuple.Create(DnsResolveStatus.Failed, Array.Empty(Of IPAddress)())
        End Try
    End Function

    Private Shared Async Function ProbeAddressLanAsync(context As ConnectionDiagnosisContext, ct As CancellationToken) As Task(Of ProbeOutcome)
        If context Is Nothing OrElse String.IsNullOrWhiteSpace(context.Host) Then Return ProbeOutcome.Failed
        If Not NetworkInterface.GetIsNetworkAvailable() Then Return ProbeOutcome.Failed

        Dim clean As String = ConnectionDiagnosisEngine.NormalizeHost(context.Host)
        If String.IsNullOrEmpty(clean) Then Return ProbeOutcome.Failed

        Dim targetIps As IPAddress() = Nothing
        Dim parsedIp As IPAddress = Nothing
        If IPAddress.TryParse(clean, parsedIp) Then
            targetIps = New IPAddress() {parsedIp}
        ElseIf String.Equals(clean, "localhost", StringComparison.OrdinalIgnoreCase) Then
            targetIps = New IPAddress() {IPAddress.Loopback}
        Else
            Dim resolved As Tuple(Of DnsResolveStatus, IPAddress()) = Await ResolveAddressesAsync(clean, DnsResolveTimeoutMs, ct).ConfigureAwait(False)
            If resolved.Item1 = DnsResolveStatus.Failed Then Return ProbeOutcome.Failed
            If resolved.Item1 = DnsResolveStatus.TimedOut Then Return ProbeOutcome.CouldNotCheck
            targetIps = resolved.Item2
        End If

        Dim tcpStatus As TcpProbeStatus = Await ProbeTcpConnectStatusAsync(clean, context.Port, AddressLanConnectTimeoutMs, ct).ConfigureAwait(False)
        If tcpStatus = TcpProbeStatus.Connected Then Return ProbeOutcome.Passed
        If tcpStatus = TcpProbeStatus.Refused Then Return ProbeOutcome.Failed

        If targetIps IsNot Nothing AndAlso targetIps.Length > 0 Then
            Dim localPairs As List(Of Tuple(Of IPAddress, IPAddress)) = GetLocalIpv4AddressesWithMasks()
            Dim sawPrivate As Boolean = False
            Dim anyMatchOrUnknown As Boolean = False
            For Each targetIp As IPAddress In targetIps
                Dim unwrapped As IPAddress = If(targetIp.IsIPv4MappedToIPv6, targetIp.MapToIPv4(), targetIp)
                If IsPrivateIpv4(unwrapped) Then
                    sawPrivate = True
                    Dim onSubnet As Nullable(Of Boolean) = IsOnAnyLocalIpv4Subnet(unwrapped, localPairs)
                    If Not onSubnet.HasValue OrElse onSubnet.Value Then
                        anyMatchOrUnknown = True
                    End If
                Else
                    anyMatchOrUnknown = True
                End If
            Next
            If sawPrivate AndAlso Not anyMatchOrUnknown Then
                Return ProbeOutcome.Failed
            End If
        End If

        Return ProbeOutcome.Passed
    End Function

    Private Shared Async Function ProbeIpFamilyAsync(host As String, ct As CancellationToken) As Task(Of ProbeOutcome)
        Dim clean As String = ConnectionDiagnosisEngine.NormalizeHost(host)
        If String.IsNullOrEmpty(clean) Then Return ProbeOutcome.CouldNotCheck

        Dim ip As IPAddress = Nothing
        If IPAddress.TryParse(clean, ip) Then
            If IPAddress.IsLoopback(ip) Then Return ProbeOutcome.Passed
            Dim fam As AddressFamily = If(ip.IsIPv4MappedToIPv6, AddressFamily.InterNetwork, ip.AddressFamily)
            Return If(CheckLocalHasFamily(fam), ProbeOutcome.Passed, ProbeOutcome.Failed)
        End If

        If String.Equals(clean, "localhost", StringComparison.OrdinalIgnoreCase) Then
            Return ProbeOutcome.Passed
        End If

        Dim resolved As Tuple(Of DnsResolveStatus, IPAddress()) = Await ResolveAddressesAsync(clean, DnsResolveTimeoutMs, ct).ConfigureAwait(False)
        If resolved.Item1 <> DnsResolveStatus.Ok OrElse resolved.Item2.Length = 0 Then
            Return ProbeOutcome.CouldNotCheck
        End If

        Dim checkedFamilies As New HashSet(Of AddressFamily)()
        For Each addr As IPAddress In resolved.Item2
            If IPAddress.IsLoopback(addr) Then Return ProbeOutcome.Passed
            Dim fam As AddressFamily = If(addr.IsIPv4MappedToIPv6, AddressFamily.InterNetwork, addr.AddressFamily)
            If checkedFamilies.Add(fam) AndAlso CheckLocalHasFamily(fam) Then
                Return ProbeOutcome.Passed
            End If
        Next
        If checkedFamilies.Count = 0 Then Return ProbeOutcome.CouldNotCheck
        Return ProbeOutcome.Failed
    End Function

    Friend Shared Function IsVpnAdapter(nicType As NetworkInterfaceType, name As String, description As String) As Boolean
        If nicType = NetworkInterfaceType.Ppp Then Return True

        Dim n As String = If(name, String.Empty).ToLowerInvariant()
        Dim d As String = If(description, String.Empty).ToLowerInvariant()

        ' Ignore Windows IPv6 transition tunnels and OS pseudo-interfaces
        If d.Contains("teredo") OrElse d.Contains("6to4") OrElse d.Contains("isatap") OrElse
           d.Contains("pseudo-interface") OrElse d.Contains("ip-https") OrElse d.Contains("iphttps") OrElse
           n.Contains("teredo") OrElse n.Contains("6to4") OrElse n.Contains("isatap") OrElse
           n.Contains("pseudo-interface") OrElse n.Contains("ip-https") OrElse n.Contains("iphttps") Then
            Return False
        End If

        If d.Contains("vpn") OrElse d.Contains("wireguard") OrElse d.Contains("wintun") OrElse
           d.Contains("openvpn") OrElse d.Contains("tailscale") OrElse d.Contains("zerotier") OrElse
           d.Contains("nordlynx") OrElse d.Contains("tap-") OrElse
           n.Contains("vpn") OrElse n.Contains("wireguard") OrElse n.Contains("wintun") OrElse
           n.Contains("openvpn") OrElse n.Contains("tailscale") OrElse n.Contains("zerotier") OrElse
           n.Contains("nordlynx") OrElse n.Contains("tap-") Then
            Return True
        End If

        Return TunTokenRegex.IsMatch(n) OrElse TunTokenRegex.IsMatch(d)
    End Function

    Private Shared Function CheckVpnActive() As Boolean
        Try
            For Each nic As NetworkInterface In NetworkInterface.GetAllNetworkInterfaces()
                If nic.OperationalStatus = OperationalStatus.Up Then
                    If IsVpnAdapter(nic.NetworkInterfaceType, nic.Name, nic.Description) Then
                        Return True
                    End If
                End If
            Next
        Catch
        End Try
        Return False
    End Function

    Private Shared Function CheckNetworkIsPublic() As Nullable(Of Boolean)
        Dim manager As Object = Nothing
        Dim networksObj As Object = Nothing
        Try
            Dim nlmType As Type = Type.GetTypeFromCLSID(New Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B"))
            If nlmType Is Nothing Then Return Nothing
            manager = Activator.CreateInstance(nlmType)
            If manager Is Nothing Then Return Nothing
            ' NLM_ENUM_NETWORK_CONNECTED = 1; NLM_NETWORK_CATEGORY_PUBLIC = 0
            networksObj = manager.GetType().InvokeMember("GetNetworks", BindingFlags.InvokeMethod, Nothing, manager, New Object() {1})
            Dim networks As IEnumerable = TryCast(networksObj, IEnumerable)
            If networks Is Nothing Then Return Nothing
            Dim seenCount As Integer = 0
            Dim foundPublic As Boolean = False
            For Each netObj As Object In networks
                If netObj Is Nothing Then Continue For
                Try
                    Dim catObj As Object = netObj.GetType().InvokeMember("GetCategory", BindingFlags.InvokeMethod, Nothing, netObj, Nothing)
                    If catObj IsNot Nothing Then
                        seenCount += 1
                        If Convert.ToInt32(catObj, System.Globalization.CultureInfo.InvariantCulture) = 0 Then
                            foundPublic = True
                        End If
                    End If
                Finally
                    If Marshal.IsComObject(netObj) Then
                        Marshal.ReleaseComObject(netObj)
                    End If
                End Try
            Next
            If seenCount = 0 Then Return Nothing
            Return foundPublic
        Catch
            Return Nothing
        Finally
            If networksObj IsNot Nothing AndAlso Marshal.IsComObject(networksObj) Then
                Marshal.ReleaseComObject(networksObj)
            End If
            If manager IsNot Nothing AndAlso Marshal.IsComObject(manager) Then
                Marshal.ReleaseComObject(manager)
            End If
        End Try
    End Function

    Friend Shared Function IsUsableLocalAddress(addr As IPAddress) As Boolean
        If addr Is Nothing OrElse IPAddress.IsLoopback(addr) Then Return False
        If addr.AddressFamily = AddressFamily.InterNetwork Then
            Dim b As Byte() = addr.GetAddressBytes()
            ' Exclude APIPA link-local 169.254.0.0/16 and unspecified 0.0.0.0
            If b(0) = 169 AndAlso b(1) = 254 Then Return False
            If b(0) = 0 AndAlso b(1) = 0 AndAlso b(2) = 0 AndAlso b(3) = 0 Then Return False
            Return True
        End If
        If addr.AddressFamily = AddressFamily.InterNetworkV6 Then
            If addr.IsIPv6LinkLocal OrElse addr.IsIPv6Multicast OrElse addr.Equals(IPAddress.IPv6Any) Then Return False
            Dim b As Byte() = addr.GetAddressBytes()
            If b(0) = &HFE AndAlso (b(1) And &HC0) = &H80 Then Return False
            Return True
        End If
        Return False
    End Function

    Friend Shared Function IsPrivateIpv4(addr As IPAddress) As Boolean
        If addr Is Nothing OrElse addr.AddressFamily <> AddressFamily.InterNetwork Then Return False
        Dim b As Byte() = addr.GetAddressBytes()
        If b(0) = 10 Then Return True
        If b(0) = 172 AndAlso b(1) >= 16 AndAlso b(1) <= 31 Then Return True
        If b(0) = 192 AndAlso b(1) = 168 Then Return True
        Return False
    End Function

    Friend Shared Function IsOnAnyLocalIpv4Subnet(target As IPAddress, localAddresses As IEnumerable(Of Tuple(Of IPAddress, IPAddress))) As Nullable(Of Boolean)
        If target Is Nothing Then Return Nothing
        Dim ip As IPAddress = If(target.IsIPv4MappedToIPv6, target.MapToIPv4(), target)
        If Not IsPrivateIpv4(ip) Then Return Nothing
        If localAddresses Is Nothing Then Return Nothing

        Dim targetBytes As Byte() = ip.GetAddressBytes()
        Dim sawValidMask As Boolean = False
        For Each pair As Tuple(Of IPAddress, IPAddress) In localAddresses
            If pair Is Nothing OrElse pair.Item1 Is Nothing OrElse pair.Item2 Is Nothing Then Continue For
            If pair.Item1.AddressFamily <> AddressFamily.InterNetwork OrElse pair.Item2.AddressFamily <> AddressFamily.InterNetwork Then Continue For
            If Not IsUsableLocalAddress(pair.Item1) Then Continue For
            Dim maskBytes As Byte() = pair.Item2.GetAddressBytes()
            If (CInt(maskBytes(0)) Or CInt(maskBytes(1)) Or CInt(maskBytes(2)) Or CInt(maskBytes(3))) = 0 Then Continue For
            sawValidMask = True
            Dim localBytes As Byte() = pair.Item1.GetAddressBytes()
            Dim same As Boolean = True
            For i As Integer = 0 To 3
                If (targetBytes(i) And maskBytes(i)) <> (localBytes(i) And maskBytes(i)) Then
                    same = False
                    Exit For
                End If
            Next
            If same Then Return True
        Next
        If Not sawValidMask Then Return Nothing
        Return False
    End Function

    Private Shared Function GetLocalIpv4AddressesWithMasks() As List(Of Tuple(Of IPAddress, IPAddress))
        Dim result As New List(Of Tuple(Of IPAddress, IPAddress))()
        Try
            For Each nic As NetworkInterface In NetworkInterface.GetAllNetworkInterfaces()
                If nic.OperationalStatus = OperationalStatus.Up AndAlso nic.NetworkInterfaceType <> NetworkInterfaceType.Loopback Then
                    Dim ipProps As IPInterfaceProperties = nic.GetIPProperties()
                    For Each addr As UnicastIPAddressInformation In ipProps.UnicastAddresses
                        If addr.Address.AddressFamily = AddressFamily.InterNetwork AndAlso IsUsableLocalAddress(addr.Address) Then
                            result.Add(Tuple.Create(addr.Address, addr.IPv4Mask))
                        End If
                    Next
                End If
            Next
        Catch
        End Try
        Return result
    End Function

    Private Shared Function CheckLocalHasFamily(family As AddressFamily) As Boolean
        Try
            For Each nic As NetworkInterface In NetworkInterface.GetAllNetworkInterfaces()
                If nic.OperationalStatus = OperationalStatus.Up AndAlso nic.NetworkInterfaceType <> NetworkInterfaceType.Loopback Then
                    Dim ipProps As IPInterfaceProperties = nic.GetIPProperties()
                    For Each addr As UnicastIPAddressInformation In ipProps.UnicastAddresses
                        If addr.Address.AddressFamily = family AndAlso IsUsableLocalAddress(addr.Address) Then
                            Return True
                        End If
                    Next
                End If
            Next
        Catch
        End Try
        Return False
    End Function

End Class
#End If
