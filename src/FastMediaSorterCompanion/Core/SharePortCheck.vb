Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Globalization
Imports System.IO
Imports System.Net
Imports System.Net.Sockets
Imports System.Runtime.InteropServices

''' <summary>What the sharing port's self-check found (ticket FMSWIN-0372).</summary>
Public Enum PortVerdict
    ''' <summary>No answer for this port yet (the check has not run, or ran for another port).</summary>
    NotChecked = 0
    ''' <summary>The port accepts a local connection and the firewall lets inbound connections to the
    ''' listening program in on every active network profile.</summary>
    Open = 1
    ''' <summary>The Windows Firewall drops inbound connections to the listening program on at least
    ''' one active network profile.</summary>
    Blocked = 2
    ''' <summary>The firewall policy could not be read, or another policy decides it (group policy):
    ''' reachability is not proven either way.</summary>
    Unknown = 3
    ''' <summary>Nothing on this PC accepts a connection on the port.</summary>
    NotListening = 4
End Enum

''' <summary>One firewall rule, as far as the verdict needs it. Pure data.</summary>
Friend Structure FirewallRuleFacts
    Public Name As String
    Public Program As String
    Public ServiceName As String
    Public Enabled As Boolean
    Public Inbound As Boolean
    Public Allow As Boolean
    ''' <summary>NET_FW_PROFILE_TYPE2 mask: 1 domain, 2 private, 4 public.</summary>
    Public Profiles As Integer
    ''' <summary>IANA protocol number; 256 = any.</summary>
    Public Protocol As Integer
    Public LocalPorts As String
    ''' <summary>The SOURCE ports of the connecting side. A phone connects from an ephemeral port nobody
    ''' can name, so a rule limited to remote ports (192.168.1.112, 2026-11-20: an "any program, any
    ''' local port" allow rule with RemotePorts 42092) counts for neither side.</summary>
    Public RemotePorts As String
    Public RemoteAddresses As String
    ''' <summary>INetFwRule3.LocalAppPackageId: a packaged (Store) app's rule is scoped to that package's
    ''' SID, not to a path, and never covers a desktop program even though it names none.</summary>
    Public PackageId As String
    ''' <summary>INetFwRule3.LocalUserOwner: set on app-container rules (the Store, Teams, Xbox ..: "any
    ''' program, any port" as written, yet scoped to the owner's app containers). Read on the workstation
    ''' 2026-11-20: 26 of 429 inbound rules carry an owner, none of them names a program, none applies
    ''' to a desktop program like the worker.</summary>
    Public Owner As String
End Structure

''' <summary>One firewall profile's switches. Pure data.</summary>
Friend Structure FirewallProfileFacts
    Public Mask As Integer
    Public Enabled As Boolean
    Public DefaultInboundAllow As Boolean
    Public BlockAllInbound As Boolean
End Structure

''' <summary>The firewall policy as read from the local policy object. Pure data.</summary>
Friend NotInheritable Class FirewallPolicyFacts
    ''' <summary>NET_FW_PROFILE_TYPE2 mask of the profiles in force right now.</summary>
    Public ActiveProfiles As Integer
    ''' <summary>NET_FW_MODIFY_STATE: 0 ok, 1 group policy overrides the local policy, 2 inbound blocked.</summary>
    Public LocalPolicyModifyState As Integer
    Public Profiles As New List(Of FirewallProfileFacts)()
    Public Rules As New List(Of FirewallRuleFacts)()
End Class

''' <summary>The answer of one check, with what it was asked about.</summary>
Public NotInheritable Class PortCheckResult
    Public Property Verdict As PortVerdict
    Public Property Port As Integer
    Public Property ProgramPath As String = ""
    Public Property CheckedUtc As DateTime
End Class

''' <summary>
''' The sharing port's self-check (ticket FMSWIN-0372). The status used to say "sharing works" from the
''' worker's own answer alone while the Windows Firewall dropped every connection from the network: the
''' firewall opening is one program-scoped rule per copy of the worker, and a rule for the per-user copy
''' does not cover the staged copy the Windows service runs. This reads - without elevation - the local
''' firewall policy for the program that actually listens and the port it listens on, and checks that the
''' port accepts a local connection. It never changes anything: the repair is a separate, confirmed,
''' elevated step.
'''
''' What it cannot see is said, not guessed: group-policy rules are not in the local policy object, so a
''' policy that overrides the local one gives <see cref="PortVerdict.Unknown"/>; a rule limited to named
''' remote addresses is ignored (it may or may not cover the phone); a router or another filter between
''' the phone and this PC is not tested at all.
''' </summary>
Public Module SharePortCheck

    Private Const ProfileDomain As Integer = 1
    Private Const ProfilePrivate As Integer = 2
    Private Const ProfilePublic As Integer = 4
    Private Const ProtocolTcp As Integer = 6
    Private Const ProtocolUdp As Integer = 17
    Private Const ProtocolAny As Integer = 256
    Private Const ModifyStateGroupPolicyOverride As Integer = 1
    Private Const ModifyStateInboundBlocked As Integer = 2

    ''' <summary>How long an answer stands for the export and the access line.</summary>
    Friend ReadOnly AnswerLifetime As TimeSpan = TimeSpan.FromMinutes(2)

    Private Const ListenerProbeMs As Integer = 1500

    Private ReadOnly Gate As New Object()
    Private _last As PortCheckResult
    Private _lastBlockCheck As (Found As Boolean, ProgramPath As String, CheckedUtc As DateTime)?

    ' --- the pure verdict --------------------------------------------------------------------------

    ''' <summary>
    ''' Pure: may an inbound TCP connection reach <paramref name="programPath"/> on <paramref name="port"/>
    ''' under <paramref name="policy"/>? Blocked when ANY active profile blocks it (the rule the repair
    ''' writes covers all three, so the repair fixes it either way). Per profile: the firewall off =
    ''' open; "block all inbound" = blocked; a matching enabled block rule = blocked (a block rule wins
    ''' over an allow); a matching enabled allow rule = open; otherwise the profile's default inbound
    ''' action decides.
    ''' </summary>
    Friend Function Judge(policy As FirewallPolicyFacts, programPath As String, port As Integer,
                          serviceName As String) As PortVerdict
        If policy Is Nothing OrElse port <= 0 OrElse String.IsNullOrWhiteSpace(programPath) Then Return PortVerdict.Unknown
        If policy.ActiveProfiles = 0 Then Return PortVerdict.Unknown
        If policy.LocalPolicyModifyState = ModifyStateInboundBlocked Then Return PortVerdict.Blocked
        If policy.LocalPolicyModifyState = ModifyStateGroupPolicyOverride Then Return PortVerdict.Unknown
        Dim wanted As String = NormalizeProgram(programPath)
        For Each mask As Integer In {ProfileDomain, ProfilePrivate, ProfilePublic}
            If (policy.ActiveProfiles And mask) = 0 Then Continue For
            Dim found As Boolean = False
            Dim profile As FirewallProfileFacts = Nothing
            For Each p As FirewallProfileFacts In policy.Profiles
                If p.Mask = mask Then profile = p : found = True : Exit For
            Next
            If Not found Then Return PortVerdict.Unknown
            If Not ProfileLetsIn(profile, policy.Rules, wanted, port, serviceName) Then Return PortVerdict.Blocked
        Next
        Return PortVerdict.Open
    End Function

    Private Function ProfileLetsIn(profile As FirewallProfileFacts, rules As List(Of FirewallRuleFacts),
                                   wanted As String, port As Integer, serviceName As String) As Boolean
        If Not profile.Enabled Then Return True
        If profile.BlockAllInbound Then Return False
        Dim allowed As Boolean = False
        If rules IsNot Nothing Then
            For Each rule As FirewallRuleFacts In rules
                If Not RuleApplies(rule, profile.Mask, wanted, port, serviceName) Then Continue For
                If Not rule.Allow Then Return False
                allowed = True
            Next
        End If
        Return allowed OrElse profile.DefaultInboundAllow
    End Function

    ''' <summary>Pure: the rule is enabled, inbound, in force on this profile, for TCP, for this port,
    ''' for this program (or every program), for this service (or every one) and for connections from
    ''' the local network.</summary>
    Friend Function RuleApplies(rule As FirewallRuleFacts, profileMask As Integer, wantedProgram As String,
                                port As Integer, serviceName As String) As Boolean
        If Not rule.Enabled OrElse Not rule.Inbound Then Return False
        If Not String.IsNullOrWhiteSpace(rule.PackageId) OrElse Not String.IsNullOrWhiteSpace(rule.Owner) Then Return False
        If (rule.Profiles And profileMask) = 0 Then Return False
        If rule.Protocol <> ProtocolTcp AndAlso rule.Protocol <> ProtocolAny Then Return False
        If Not PortMatches(rule.LocalPorts, port) Then Return False
        If Not AnyPort(rule.RemotePorts) Then Return False
        If Not ProgramMatches(rule.Program, wantedProgram) Then Return False
        If Not ServiceMatches(rule.ServiceName, serviceName) Then Return False
        Return RemoteCoversLan(rule.RemoteAddresses)
    End Function

    ''' <summary>Pure: "*" or nothing = every port; otherwise a comma list of numbers and ranges. A
    ''' keyword (RPC, IPHTTPS, ..) never names the sharing port.</summary>
    Friend Function PortMatches(localPorts As String, port As Integer) As Boolean
        Dim text As String = If(localPorts, "").Trim()
        If text.Length = 0 OrElse text = "*" Then Return True
        For Each raw As String In text.Split(","c)
            Dim token As String = raw.Trim()
            If token.Length = 0 Then Continue For
            Dim dash As Integer = token.IndexOf("-"c)
            If dash > 0 Then
                Dim lo, hi As Integer
                If Integer.TryParse(token.Substring(0, dash).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, lo) AndAlso
                   Integer.TryParse(token.Substring(dash + 1).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, hi) AndAlso
                   port >= lo AndAlso port <= hi Then Return True
            Else
                Dim one As Integer
                If Integer.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, one) AndAlso one = port Then Return True
            End If
        Next
        Return False
    End Function

    ''' <summary>Pure: "*" or nothing - the rule does not narrow the ports.</summary>
    Friend Function AnyPort(ports As String) As Boolean
        Dim text As String = If(ports, "").Trim()
        Return text.Length = 0 OrElse text = "*"
    End Function

    ''' <summary>Pure: a rule with no program applies to every program; otherwise the same file.</summary>
    Friend Function ProgramMatches(ruleProgram As String, wantedNormalized As String) As Boolean
        Dim text As String = If(ruleProgram, "").Trim()
        If text.Length = 0 OrElse text = "*" OrElse String.Equals(text, "Any", StringComparison.OrdinalIgnoreCase) Then Return True
        Return String.Equals(NormalizeProgram(text), wantedNormalized, StringComparison.OrdinalIgnoreCase)
    End Function

    Private Function ServiceMatches(ruleService As String, serviceName As String) As Boolean
        Dim text As String = If(ruleService, "").Trim()
        If text.Length = 0 OrElse text = "*" Then Return True
        Return Not String.IsNullOrEmpty(serviceName) AndAlso String.Equals(text, serviceName, StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>Pure: "*" or nothing = from anywhere; a list naming LocalSubnet covers the phone on the
    ''' same network. A list of named addresses may or may not, so such a rule counts for neither side.</summary>
    Friend Function RemoteCoversLan(remoteAddresses As String) As Boolean
        Dim text As String = If(remoteAddresses, "").Trim()
        If text.Length = 0 OrElse text = "*" Then Return True
        For Each raw As String In text.Split(","c)
            If String.Equals(raw.Trim(), "LocalSubnet", StringComparison.OrdinalIgnoreCase) Then Return True
        Next
        Return False
    End Function

    Friend Function NormalizeProgram(programPath As String) As String
        Try
            Return Path.GetFullPath(Environment.ExpandEnvironmentVariables(If(programPath, "").Trim()))
        Catch
            Return If(programPath, "").Trim()
        End Try
    End Function

    ''' <summary>Pure: the program a service command line starts (its first token, quoted or not).</summary>
    Friend Function ProgramOfCommandLine(commandLine As String) As String
        If String.IsNullOrWhiteSpace(commandLine) Then Return ""
        Dim text As String = commandLine.Trim()
        If text.StartsWith("""", StringComparison.Ordinal) Then
            Dim close As Integer = text.IndexOf(""""c, 1)
            Return If(close < 0, "", text.Substring(1, close - 1))
        End If
        Dim space As Integer = text.IndexOf(" "c)
        Return If(space < 0, text, text.Substring(0, space))
    End Function

    ' --- the live check (off the UI thread) ------------------------------------------------------

    ''' <summary>The program that listens in the current hosting mode: the Windows service's registered
    ''' image when the service hosts the worker, the bundled worker otherwise.</summary>
    Friend Function ListeningProgram(ByRef serviceName As String) As String
        serviceName = ""
        Try
            If ServerFeatures.IsSystemServiceHost() Then
                Dim staged As String = ProgramOfCommandLine(ServiceControl.RegisteredImagePath())
                If staged.Length > 0 Then
                    serviceName = ServiceControl.ServiceName
                    Return staged
                End If
            End If
        Catch
        End Try
        Return WorkerProcess.WorkerExePath()
    End Function

    ''' <summary>Pure: may an inbound TCP connection reach <paramref name="programPath"/> on any port
    ''' (program-scoped rule, as prepared by the installer per REMOTE-CONTROL 0.29 rule 34) under
    ''' <paramref name="policy"/>? Unlike <see cref="Judge"/>, this never requires a specific port
    ''' to be listening and never matches port-narrowed rules.</summary>
    Friend Function JudgeFirewallPrepared(policy As FirewallPolicyFacts, programPath As String,
                                          Optional serviceName As String = "") As PortVerdict
        If policy Is Nothing OrElse String.IsNullOrWhiteSpace(programPath) Then Return PortVerdict.Unknown
        If policy.ActiveProfiles = 0 Then Return PortVerdict.Unknown
        If policy.LocalPolicyModifyState = ModifyStateInboundBlocked Then Return PortVerdict.Blocked
        If policy.LocalPolicyModifyState = ModifyStateGroupPolicyOverride Then Return PortVerdict.Unknown
        Dim wanted As String = NormalizeProgram(programPath)
        For Each mask As Integer In {ProfileDomain, ProfilePrivate, ProfilePublic}
            If (policy.ActiveProfiles And mask) = 0 Then Continue For
            Dim found As Boolean = False
            Dim profile As FirewallProfileFacts = Nothing
            For Each p As FirewallProfileFacts In policy.Profiles
                If p.Mask = mask Then profile = p : found = True : Exit For
            Next
            If Not found Then Return PortVerdict.Unknown
            If Not ProfilePreparedForProgram(profile, policy.Rules, wanted, serviceName) Then Return PortVerdict.Blocked
        Next
        Return PortVerdict.Open
    End Function

    Private Function ProfilePreparedForProgram(profile As FirewallProfileFacts, rules As List(Of FirewallRuleFacts),
                                               wanted As String, serviceName As String) As Boolean
        If Not profile.Enabled Then Return True
        If profile.BlockAllInbound Then Return False
        Dim allowed As Boolean = False
        If rules IsNot Nothing Then
            For Each rule As FirewallRuleFacts In rules
                If Not RuleAppliesForPreparedProgram(rule, profile.Mask, wanted, serviceName) Then Continue For
                If Not rule.Allow Then Return False
                allowed = True
            Next
        End If
        Return allowed OrElse profile.DefaultInboundAllow
    End Function

    ''' <summary>Pure: the rule is enabled, inbound, in force on this profile, for TCP (or any),
    ''' unrestricted on local and remote ports (program-scoped), for this program (or every program),
    ''' for this service (or every one), and covers connections from the local network.</summary>
    Friend Function RuleAppliesForPreparedProgram(rule As FirewallRuleFacts, profileMask As Integer,
                                                  wantedProgram As String, serviceName As String) As Boolean
        If Not rule.Enabled OrElse Not rule.Inbound Then Return False
        If Not String.IsNullOrWhiteSpace(rule.PackageId) OrElse Not String.IsNullOrWhiteSpace(rule.Owner) Then Return False
        If (rule.Profiles And profileMask) = 0 Then Return False
        If rule.Protocol <> ProtocolTcp AndAlso rule.Protocol <> ProtocolAny Then Return False
        If Not AnyPort(rule.LocalPorts) Then Return False
        If Not AnyPort(rule.RemotePorts) Then Return False
        If Not ProgramMatches(rule.Program, wantedProgram) Then Return False
        If Not ServiceMatches(rule.ServiceName, serviceName) Then Return False
        Return RemoteCoversLan(rule.RemoteAddresses)
    End Function

    ''' <summary>Pure: decides whether the program-scoped firewall rule is ready for direct LAN
    ''' activation in personal mode without UAC. A live Blocked policy overrides any stale marker
    ''' so callers fall back transparently to relay.</summary>
    Friend Function ResolveFirewallPrepared(policyVerdict As PortVerdict, hasPreparedMarker As Boolean,
                                            isPackaged As Boolean, isServiceHost As Boolean) As Boolean
        If isPackaged OrElse isServiceHost Then Return True
        If policyVerdict = PortVerdict.Open Then Return True
        If policyVerdict = PortVerdict.Blocked Then Return False
        Return hasPreparedMarker
    End Function

    ''' <summary>Non-elevated check of whether a program-scoped inbound firewall rule is prepared
    ''' for the listening worker. Never opens a socket, never starts the worker, and never elevates.</summary>
    Public Function CheckFirewallPrepared() As PortVerdict
        Try
            Dim service As String = ""
            Dim program As String = ListeningProgram(service)
            Dim policy As FirewallPolicyFacts = ReadPolicy()
            Return JudgeFirewallPrepared(policy, program, service)
        Catch ex As Exception
            AppFileLogger.LogStamped("Port check: firewall preparedness could not be read (" & ex.GetType().Name & ")")
            Return PortVerdict.Unknown
        End Try
    End Function

    ''' <summary>Runs the check for <paramref name="port"/> (blocking: the policy read and a local
    ''' connect, up to a couple of seconds - call it off the UI thread) and keeps the answer.</summary>
    Public Function Run(port As Integer, Optional lanAddress As String = "") As PortCheckResult
        Dim service As String = ""
        Dim program As String = ListeningProgram(service)
        Dim verdict As PortVerdict
        If port <= 0 Then
            verdict = PortVerdict.Unknown
        ElseIf Not AcceptsLocalConnection(port, lanAddress) Then
            verdict = PortVerdict.NotListening
        Else
            Dim policy As FirewallPolicyFacts = Nothing
            Try
                policy = ReadPolicy()
            Catch ex As Exception
                AppFileLogger.LogStamped("Port check: the firewall policy could not be read (" & ex.GetType().Name & ")")
            End Try
            verdict = Judge(policy, program, port, service)
        End If
        Dim result As New PortCheckResult With {
            .Verdict = verdict, .Port = port, .ProgramPath = If(program, ""), .CheckedUtc = DateTime.UtcNow}
        Dim previous As PortCheckResult
        SyncLock Gate
            previous = _last
            _last = result
        End SyncLock
        If previous Is Nothing OrElse previous.Verdict <> verdict OrElse previous.Port <> port Then
            AppFileLogger.LogStamped("Port check: port " & port.ToString(CultureInfo.InvariantCulture) & " -> " & verdict.ToString())
        End If
        Return result
    End Function

    ''' <summary>The last answer for <paramref name="port"/> while it is fresh, else NotChecked. The
    ''' export note and the access line read this, so a stale answer never travels.</summary>
    Public Function VerdictFor(port As Integer) As PortVerdict
        SyncLock Gate
            If _last Is Nothing OrElse port <= 0 OrElse _last.Port <> port Then Return PortVerdict.NotChecked
            If DateTime.UtcNow - _last.CheckedUtc > AnswerLifetime Then Return PortVerdict.NotChecked
            Return _last.Verdict
        End SyncLock
    End Function

    ''' <summary>Pure: true when any active, enabled firewall profile holds an explicit inbound block
    ''' rule naming the concrete <paramref name="programPath"/> (for TCP, UDP, or Any protocol), such
    ''' as the blocking rules Windows writes when a user presses Cancel on the firewall prompt
    ''' (FMSWIN-1594). App-container and wildcard rules are ignored.</summary>
    Friend Function HasExplicitBlockRule(policy As FirewallPolicyFacts, programPath As String,
                                          Optional serviceName As String = "") As Boolean
        If policy Is Nothing OrElse String.IsNullOrWhiteSpace(programPath) Then Return False
        If policy.ActiveProfiles = 0 OrElse policy.Rules Is Nothing Then Return False
        Dim wanted As String = NormalizeProgram(programPath)
        For Each mask As Integer In {ProfileDomain, ProfilePrivate, ProfilePublic}
            If (policy.ActiveProfiles And mask) = 0 Then Continue For
            Dim found As Boolean = False
            Dim profile As FirewallProfileFacts = Nothing
            For Each p As FirewallProfileFacts In policy.Profiles
                If p.Mask = mask Then profile = p : found = True : Exit For
            Next
            If Not found OrElse Not profile.Enabled Then Continue For
            For Each rule As FirewallRuleFacts In policy.Rules
                If Not rule.Enabled OrElse Not rule.Inbound OrElse rule.Allow Then Continue For
                If Not String.IsNullOrWhiteSpace(rule.PackageId) OrElse Not String.IsNullOrWhiteSpace(rule.Owner) Then Continue For
                If (rule.Profiles And mask) = 0 Then Continue For
                If rule.Protocol <> ProtocolTcp AndAlso rule.Protocol <> ProtocolUdp AndAlso rule.Protocol <> ProtocolAny Then Continue For
                Dim prog As String = If(rule.Program, "").Trim()
                If prog.Length = 0 OrElse prog = "*" OrElse String.Equals(prog, "Any", StringComparison.OrdinalIgnoreCase) Then Continue For
                If Not String.Equals(NormalizeProgram(prog), wanted, StringComparison.OrdinalIgnoreCase) Then Continue For
                If Not ServiceMatches(rule.ServiceName, serviceName) Then Continue For
                Return True
            Next
        Next
        Return False
    End Function

    ''' <summary>Cached non-elevated check for explicit inbound block rules targeting the worker exe
    ''' (FMSWIN-1594). Cleared by <see cref="Invalidate"/>.</summary>
    Public Function CheckExplicitBlockRule() As Boolean
        Try
            Dim service As String = ""
            Dim program As String = ListeningProgram(service)
            If String.IsNullOrWhiteSpace(program) Then Return False
            Dim nowUtc As DateTime = DateTime.UtcNow
            SyncLock Gate
                If _lastBlockCheck.HasValue AndAlso
                   String.Equals(_lastBlockCheck.Value.ProgramPath, program, StringComparison.OrdinalIgnoreCase) AndAlso
                   nowUtc - _lastBlockCheck.Value.CheckedUtc <= AnswerLifetime Then
                    Return _lastBlockCheck.Value.Found
                End If
            End SyncLock
            Dim policy As FirewallPolicyFacts = ReadPolicy()
            Dim found As Boolean = HasExplicitBlockRule(policy, program, service)
            SyncLock Gate
                _lastBlockCheck = (found, program, nowUtc)
            End SyncLock
            Return found
        Catch ex As Exception
            AppFileLogger.LogStamped("Port check: explicit block rule check could not be read (" & ex.GetType().Name & ")")
            Return False
        End Try
    End Function

    ''' <summary>Forgets the last answer (after a repair, a hosting change or a stop).</summary>
    Public Sub Invalidate()
        SyncLock Gate
            _last = Nothing
            _lastBlockCheck = Nothing
        End SyncLock
    End Sub

    Friend Function AcceptsLocalConnection(port As Integer, lanAddress As String) As Boolean
        Dim targets As New List(Of IPAddress) From {IPAddress.Loopback, IPAddress.IPv6Loopback}
        Dim lan As IPAddress = Nothing
        If Not String.IsNullOrWhiteSpace(lanAddress) AndAlso IPAddress.TryParse(lanAddress.Trim(), lan) Then targets.Add(lan)
        For Each address As IPAddress In targets
            Try
                Using client As New TcpClient(address.AddressFamily)
                    Dim connect As Task = client.ConnectAsync(address, port)
                    If connect.Wait(ListenerProbeMs) AndAlso client.Connected Then Return True
                End Using
            Catch
                ' refused or unreachable on this address: try the next one
            End Try
        Next
        Return False
    End Function

    ''' <summary>The local firewall policy through its COM object (readable without elevation). Late
    ''' bound, like the hosting report's read: there is no interop assembly to ship for one read.
    ''' Throws when the object is unavailable.</summary>
    Friend Function ReadPolicy() As FirewallPolicyFacts
        Dim type As Type = Type.GetTypeFromProgID("HNetCfg.FwPolicy2")
        If type Is Nothing Then Throw New InvalidOperationException("the firewall policy object is not registered")
        Dim policy As Object = Activator.CreateInstance(type)
        Try
            Dim facts As New FirewallPolicyFacts()
            facts.ActiveProfiles = ToInt(CallByName(policy, "CurrentProfileTypes", CallType.Get))
            facts.LocalPolicyModifyState = ToInt(CallByName(policy, "LocalPolicyModifyState", CallType.Get))
            For Each mask As Integer In {ProfileDomain, ProfilePrivate, ProfilePublic}
                facts.Profiles.Add(New FirewallProfileFacts With {
                    .Mask = mask,
                    .Enabled = ToBool(CallByName(policy, "FirewallEnabled", CallType.Get, mask)),
                    .DefaultInboundAllow = ToInt(CallByName(policy, "DefaultInboundAction", CallType.Get, mask)) = 1,
                    .BlockAllInbound = ToBool(CallByName(policy, "BlockAllInboundTraffic", CallType.Get, mask))})
            Next
            Dim rules As System.Collections.IEnumerable = TryCast(CallByName(policy, "Rules", CallType.Get), System.Collections.IEnumerable)
            If rules Is Nothing Then Throw New InvalidOperationException("the firewall rules cannot be enumerated")
            For Each rule As Object In rules
                Try
                    Dim direction As Integer = ToInt(CallByName(rule, "Direction", CallType.Get))
                    If direction <> 1 Then Continue For
                    Dim package As String = ""
                    Dim owner As String = ""
                    Try
                        package = ToText(CallByName(rule, "LocalAppPackageId", CallType.Get))
                        owner = ToText(CallByName(rule, "LocalUserOwner", CallType.Get))
                    Catch
                        ' INetFwRule3 is missing only on systems with no packaged apps at all.
                    End Try
                    facts.Rules.Add(New FirewallRuleFacts With {
                        .PackageId = package, .Owner = owner,
                        .Name = ToText(CallByName(rule, "Name", CallType.Get)),
                        .Program = ToText(CallByName(rule, "ApplicationName", CallType.Get)),
                        .ServiceName = ToText(CallByName(rule, "ServiceName", CallType.Get)),
                        .Enabled = ToBool(CallByName(rule, "Enabled", CallType.Get)),
                        .Inbound = True,
                        .Allow = ToInt(CallByName(rule, "Action", CallType.Get)) = 1,
                        .Profiles = ToInt(CallByName(rule, "Profiles", CallType.Get)),
                        .Protocol = ToInt(CallByName(rule, "Protocol", CallType.Get)),
                        .LocalPorts = ToText(CallByName(rule, "LocalPorts", CallType.Get)),
                        .RemotePorts = ToText(CallByName(rule, "RemotePorts", CallType.Get)),
                        .RemoteAddresses = ToText(CallByName(rule, "RemoteAddresses", CallType.Get))})
                Catch
                    ' One unreadable rule is not a reason to lose the others.
                End Try
            Next
            Return facts
        Finally
            Try
                If Marshal.IsComObject(policy) Then Marshal.FinalReleaseComObject(policy)
            Catch
            End Try
        End Try
    End Function

    Private Function ToInt(value As Object) As Integer
        If value Is Nothing Then Return 0
        Return Convert.ToInt32(value, CultureInfo.InvariantCulture)
    End Function

    Private Function ToBool(value As Object) As Boolean
        If value Is Nothing Then Return False
        Return Convert.ToBoolean(value, CultureInfo.InvariantCulture)
    End Function

    Private Function ToText(value As Object) As String
        If value Is Nothing Then Return ""
        Return Convert.ToString(value, CultureInfo.InvariantCulture)
    End Function

End Module
