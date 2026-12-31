Option Strict On

Imports System.IO
Imports System.Windows.Forms

''' <summary>
''' The opt-in gate for the Android Folder Share "server features" - the bundled
''' SFTP worker plus the one Windows Firewall exception that actually makes a
''' shared folder reachable. See SPECIFICATION_SHARE_SERVER_OPTIN_INSTALL.md.
'''
''' Exposing folders over SFTP and punching a firewall hole is a deliberate,
''' admin-level action, so the WHOLE Share surface (toolbar-button action, the
''' Settings "Поделиться" tab body, the tray indicator, Shift+S, and - crucially -
''' spawning the worker) is gated behind <see cref="IsEnabled"/>. Until the user
''' consents, the Share surface stays hidden, the media and file manager works
''' on its own and the worker process is never started.
'''
''' <see cref="IsEnabled"/> is true when ANY of:
'''   * a machine marker file exists (written by the elevated installer when the
'''     new "Install server features" checkbox is ticked). Hive-independent, so it
'''     dodges the "elevated install runs under the admin's profile, HKCU write
'''     lands in the wrong hive" hazard that the same worker's autostart already
'''     documents; it also enables the feature for every user of a (usually
'''     single-user) dedicated server, matching the machine-global firewall rule;
'''   * the per-user flag HKCU ...\SZA\FastMediaSorter\Share_ServerFeaturesEnabled=1
'''     is set (written by the deferred runtime opt-in, which already runs as the
'''     real logged-in user, so HKCU is the correct hive there);
'''   * the process is packaged (Store MSIX) - the manifest already grants the
'''     firewall rule + StartupTask, so a packaged build is always "available";
'''   * a validated Server edition service is registered (the installer did the
'''     privileged work already, so consent is a matter of machine state - see
'''     <see cref="HostMode"/> and SPECIFICATION_SHARE_SYSTEM_SERVICE.md §5).
''' </summary>
Public Module ServerFeatures

    ''' <summary>
    ''' Who hosts the SFTP worker. Not a preference - an observation, and the one
    ''' the whole Share Manager branches on:
    '''   * <c>None</c> - the feature is not enabled at all;
    '''   * <c>UserSession</c> - the Share Manager owns the worker process and
    '''     starts/stops it in the interactive session (the default edition);
    '''   * <c>SystemService</c> - the Windows SCM owns it. The Share Manager is
    '''     then a management console: it connects, it never spawns or kills, and
    '''     closing it has no effect on availability.
    ''' </summary>
    Public Enum ServerHostMode
        None
        UserSession
        SystemService
    End Enum

    ''' <summary>Which listening path personal mode can use once linked (REMOTE-CONTROL 0.29 rule 34,
    ''' canon invariant 11). Always <see cref="Dormant"/> before linking.</summary>
    Public Enum PersonalListeningPath
        Dormant = 0
        DirectLan = 1
        RelayFallback = 2
    End Enum

    Private Const MarkerFileName As String = "server-features.enabled"

    ''' <summary>Marker written when the installer prepared the program-scoped firewall rule without
    ''' opening any listening port or enabling strict-mode server features (REMOTE-CONTROL 0.29 rule 34,
    ''' canon invariant 11). NEVER enables <see cref="IsEnabled"/> on its own.</summary>
    Friend Const FirewallPreparedMarkerFileName As String = "firewall-prepared.marker"

    ''' <summary>HKCU value name of the per-user consent flag. Owned/written here;
    ''' ShareSettings only mirrors it read-only (see ShareSettings.Save).</summary>
    Friend Const EnabledRegValue As String = "Share_ServerFeaturesEnabled"

    ''' <summary>The single firewall rule name, shared by the installer, the runtime
    ''' helper and the uninstaller so every path adds/removes the same rule.</summary>
    Public Const FirewallRuleName As String = "FastMediaSorter Companion SFTP"

    ''' <summary>Bundled elevated helper (installed next to the exe by the Inno
    ''' installer). Runtime opt-in prefers it; falls back to direct netsh if absent.</summary>
    Private Const HelperScriptName As String = "enable-share-server.ps1"

    ' Cheap to compute (a File.Exists + one registry read), but read during layout,
    ' so cache the strict-mode flag separately so linking/unlinking in personal mode
    ' takes effect immediately even if Refresh() was not called.
    Private _cachedStrictEnabled As Boolean?
    Private _cachedHostMode As ServerHostMode?

    Sub New()
        ' Constructing ExchangeAccessModes.ShareManager reads and writes nothing (dormant).
        AddHandler ExchangeAccessModes.ShareManager.Changed, Sub(sender, e) Refresh()
    End Sub

    ''' <summary>Pure: strict/explicit opt-in or active personal circle enables sharing while the
    ''' Share component is installed. <c>firewall-prepared.marker</c> is intentionally NOT an input
    ''' (canon invariant 11).</summary>
    Friend Function EvaluateEnabled(sharingSelected As Boolean, isPackaged As Boolean, isServiceHost As Boolean,
                                    hasStrictMarker As Boolean, hasStrictUserFlag As Boolean,
                                    personalCircleActive As Boolean) As Boolean
        Return sharingSelected AndAlso (isPackaged OrElse isServiceHost OrElse hasStrictMarker OrElse hasStrictUserFlag OrElse personalCircleActive)
    End Function

    ''' <summary>Pure: evaluates host mode without side effects.</summary>
    Friend Function EvaluateHostMode(isServiceHost As Boolean, isPackaged As Boolean,
                                     hasStrictMarker As Boolean, hasStrictUserFlag As Boolean,
                                     personalCircleActive As Boolean) As ServerHostMode
        If isServiceHost Then Return ServerHostMode.SystemService
        If isPackaged OrElse hasStrictMarker OrElse hasStrictUserFlag OrElse personalCircleActive Then Return ServerHostMode.UserSession
        Return ServerHostMode.None
    End Function

    ''' <summary>Pure: only explicit strict-mode user-session opt-in can be withdrawn through the
    ''' firewall-rule withdrawal prompt.</summary>
    Friend Function EvaluateCanWithdraw(isPackaged As Boolean, isServiceHost As Boolean,
                                        hasStrictMarker As Boolean, hasStrictUserFlag As Boolean) As Boolean
        Return Not isPackaged AndAlso Not isServiceHost AndAlso (hasStrictMarker OrElse hasStrictUserFlag)
    End Function

    ''' <summary>Pure: personal circle is active only in Personal mode on a non-guest account with
    ''' valid circle state.</summary>
    Friend Function EvaluatePersonalCircleActive(accessMode As RemoteControlAccessMode, isGuestAccount As Boolean,
                                                 hasValidCircleState As Boolean) As Boolean
        Return accessMode = RemoteControlAccessMode.Personal AndAlso Not isGuestAccount AndAlso hasValidCircleState
    End Function

    ''' <summary>Pure: chooses Dormant, DirectLan, or RelayFallback for personal mode.</summary>
    Friend Function EvaluatePersonalListeningPath(sharingInstalled As Boolean, workerAvailable As Boolean,
                                                  personalCircleActive As Boolean, firewallPrepared As Boolean) As PersonalListeningPath
        If Not sharingInstalled OrElse Not workerAvailable OrElse Not personalCircleActive Then Return PersonalListeningPath.Dormant
        Return If(firewallPrepared, PersonalListeningPath.DirectLan, PersonalListeningPath.RelayFallback)
    End Function

    ''' <summary>True only when the person or installer explicitly turned on local sharing server features
    ''' (packaged, system service, machine marker, or per-user consent flag), independent of personal mode.</summary>
    Public Function IsStrictEnabled() As Boolean
        If Not InstallComponentSelection.Current.Sharing Then Return False
        If _cachedStrictEnabled.HasValue Then Return _cachedStrictEnabled.Value
        Dim strictOn As Boolean = ComputeStrictEnabled()
        _cachedStrictEnabled = strictOn
        Return strictOn
    End Function

    ''' <summary>The one gate the whole Share UI reads. Strict-mode state is cached per process;
    ''' personal-mode link state is checked live so linking/unlinking applies immediately.</summary>
    Public Function IsEnabled() As Boolean
        If Not InstallComponentSelection.Current.Sharing Then Return False
        Dim strictOn As Boolean = IsStrictEnabled()
        Return EvaluateEnabled(True, False, False, strictOn, False, If(strictOn, False, IsPersonalCircleActive()))
    End Function

    Private Function ComputeStrictEnabled() As Boolean
        Try
            If AutostartManager.IsPackaged() Then Return True
        Catch
        End Try
        ' A registered Server edition service IS the consent: an administrator ran an
        ' elevated installer that created the service, the machine data directory and
        ' the firewall rule. Checked before the per-user flag because a Server machine
        ' commonly has several accounts and none of them needs to opt in again.
        Try
            If IsSystemServiceRegistrationPresent() Then Return True
        Catch
        End Try
        Return HasStrictMarker() OrElse HasStrictUserFlag()
    End Function

    Private Function IsSystemServiceRegistrationPresent() As Boolean
        Return ServiceControl.QueryState() <> ServiceControl.ServiceState.NotInstalled AndAlso
               ServiceControl.IsOurRegistration()
    End Function

    Private Function HasStrictMarker() As Boolean
        Try
            Dim marker As String = MarkerPath()
            Return marker.Length > 0 AndAlso File.Exists(marker)
        Catch
            Return False
        End Try
    End Function

    Private Function HasStrictUserFlag() As Boolean
        Try
            Return GetSetting(App_name, Second_App_Name, EnabledRegValue, "0") = "1"
        Catch
            Return False
        End Try
    End Function

    ''' <summary>True when local access mode is Personal, the account is not a guest, and valid
    ''' circle state exists. Pure dormant read when no agent is active.</summary>
    Public Function IsPersonalCircleActive() As Boolean
        Try
            Dim currentAgent As ExchangeDeviceAgent = ExchangeDeviceHost.Current
            If currentAgent IsNot Nothing Then Return currentAgent.IsPersonalCircleActive()
            If ExchangeAccessModes.ShareManager.Mode <> RemoteControlAccessMode.Personal Then Return False
            Dim account As ExchangeAccount = ExchangeAccountStore.CreateDefault().Load()
            Dim isGuest As Boolean = account IsNot Nothing AndAlso String.Equals(account.AccountKind, "guest", StringComparison.Ordinal)
            If isGuest Then Return False
            Dim store As ExchangeCircleStore = ExchangeCircleStore.CreateDefault()
            If Not store.Exists() Then Return False
            Dim state As ExchangeCircleState = Nothing
            If Not store.TryLoad(state) OrElse state Is Nothing Then Return False
            state.Dispose()
            Return EvaluatePersonalCircleActive(RemoteControlAccessMode.Personal, False, True)
        Catch
            Return False
        End Try
    End Function

    ''' <summary>Clears the cached gate so the next <see cref="IsEnabled"/> re-reads
    ''' the marker + flag. Call after enabling at runtime.</summary>
    Public Sub Refresh()
        _cachedStrictEnabled = Nothing
        _cachedHostMode = Nothing
    End Sub

    ' --- hosting mode (SPECIFICATION_SHARE_SYSTEM_SERVICE.md §5) ------------------

    ''' <summary>
    ''' Which host owns the worker. Authoritative for <c>SystemService</c>: it takes
    ''' the LIVE SCM answer and additionally validates that the registration is our
    ''' Server edition worker, so neither a stale HKLM key nor a per-user flag can
    ''' claim a service that is not there. An unelevated call is enough for both.
    '''
    ''' Deliberately NOT symmetric with <see cref="IsEnabled"/>: a machine can have
    ''' the service while this user has no HKCU flag, and that still means Server.
    ''' </summary>
    Public Function HostMode() As ServerHostMode
        If _cachedHostMode.HasValue Then Return _cachedHostMode.Value
        Dim v As ServerHostMode = ComputeHostMode()
        If v <> ServerHostMode.None Then
            _cachedHostMode = v
            Return v
        End If
        ' Re-check personal circle state live when strict host mode is None so linking
        ' takes effect immediately without requiring a process restart.
        Return EvaluateHostMode(False, False, False, False, IsPersonalCircleActive())
    End Function

    Private Function ComputeHostMode() As ServerHostMode
        Dim isService As Boolean = False
        Try
            isService = IsSystemServiceRegistrationPresent()
        Catch
        End Try
        Dim isPackaged As Boolean = False
        Try
            isPackaged = AutostartManager.IsPackaged()
        Catch
        End Try
        Return EvaluateHostMode(isService, isPackaged, HasStrictMarker(), HasStrictUserFlag(), False)
    End Function

    ''' <summary>Convenience for the many call sites that only ask "am I a console?"
    ''' - the answer that decides whether the worker may be spawned or killed.</summary>
    Public Function IsSystemServiceHost() As Boolean
        Return HostMode() = ServerHostMode.SystemService
    End Function

    ''' <summary>Re-reads the SCM state only (after an elevated install/remove), so a
    ''' management action shows in the UI without restarting the console.</summary>
    Public Sub RefreshHostMode()
        _cachedHostMode = Nothing
        _cachedStrictEnabled = Nothing
    End Sub

    ''' <summary>Worker payload present -> there is actually something to enable. A
    ''' viewer-only distribution with no bundled worker cannot offer the feature.</summary>
    Public Function CanEnable() As Boolean
        Return WorkerProcess.IsAvailable()
    End Function

    ''' <summary>The machine-side consent marker, next to the worker exe:
    ''' &lt;app dir&gt;\companion\server-features.enabled. "" if the path is unknown.</summary>
    Public Function MarkerPath() As String
        Try
            Dim baseDir As String = Path.GetDirectoryName(Application.ExecutablePath)
            If String.IsNullOrEmpty(baseDir) Then Return ""
            Return Path.Combine(baseDir, "companion", MarkerFileName)
        Catch
            Return ""
        End Try
    End Function

    ''' <summary>Path of the installer-written firewall-prepared marker, next to the worker exe:
    ''' &lt;app dir&gt;\companion\firewall-prepared.marker. "" if the path is unknown.</summary>
    Public Function FirewallPreparedMarkerPath() As String
        Try
            Dim baseDir As String = Path.GetDirectoryName(Application.ExecutablePath)
            If String.IsNullOrEmpty(baseDir) Then Return ""
            Return Path.Combine(baseDir, "companion", FirewallPreparedMarkerFileName)
        Catch
            Return ""
        End Try
    End Function

    ''' <summary>True when the installer-written firewall-prepared marker exists on disk.</summary>
    Friend Function HasFirewallPreparedMarker() As Boolean
        Return HasFirewallPreparedMarker(FirewallPreparedMarkerPath())
    End Function

    ''' <summary>Pure/path-injectable marker check.</summary>
    Friend Function HasFirewallPreparedMarker(markerPath As String) As Boolean
        Try
            Return Not String.IsNullOrEmpty(markerPath) AndAlso File.Exists(markerPath)
        Catch
            Return False
        End Try
    End Function

    ''' <summary>True when the program-scoped firewall rule is prepared for direct LAN activation
    ''' in personal mode without UAC. Does not enable sharing on its own.</summary>
    Public Function IsFirewallPrepared(Optional policyVerdict As PortVerdict = PortVerdict.NotChecked) As Boolean
        Return IsFirewallPreparedForPersonalMode(policyVerdict)
    End Function

    Friend Function IsFirewallPreparedForPersonalMode(policyVerdict As PortVerdict) As Boolean
        Dim verdict As PortVerdict = If(policyVerdict = PortVerdict.NotChecked, SharePortCheck.CheckFirewallPrepared(), policyVerdict)
        Dim isPackaged As Boolean = False
        Try
            isPackaged = AutostartManager.IsPackaged()
        Catch
        End Try
        Dim isService As Boolean = False
        Try
            isService = IsSystemServiceRegistrationPresent()
        Catch
        End Try
        Return SharePortCheck.ResolveFirewallPrepared(verdict, HasFirewallPreparedMarker(), isPackaged, isService)
    End Function

    ''' <summary>Resolves which listening path personal mode may use. Short-circuits to
    ''' <see cref="PersonalListeningPath.Dormant"/> before reading firewall policy when sharing
    ''' is unavailable or the device is not linked in personal mode.</summary>
    Public Function ResolvePersonalListeningPath(Optional policyVerdict As PortVerdict = PortVerdict.NotChecked) As PersonalListeningPath
        If Not InstallComponentSelection.Current.Sharing OrElse Not WorkerProcess.IsAvailable() OrElse Not IsPersonalCircleActive() Then
            Return PersonalListeningPath.Dormant
        End If
        Return EvaluatePersonalListeningPath(True, True, True, IsFirewallPrepared(policyVerdict))
    End Function

    ''' <summary>Records this user's consent (HKCU flag) and refreshes the gate. The
    ''' runtime opt-in path runs as the real user, so HKCU is the correct hive here;
    ''' the installer uses the marker file instead to dodge the elevated-hive hazard.</summary>
    Public Sub RecordEnabledForThisUser()
        Try
            SaveSetting(App_name, Second_App_Name, EnabledRegValue, "1")
        Catch
        End Try
        Refresh()
    End Sub

    ''' <summary>APP-BEHAVIOUR rule 3: a short helper behind the consent prompt is written to end inside ten seconds,
    ''' and the program stops waiting for it at that same ceiling. The firewall helpers of both servers share it.</summary>
    Friend Const FirewallHelperCeilingMs As Integer = 10000

    ''' <summary>The answer for a helper that had not ended at the ceiling. It is left running (never stopped
    ''' half-way) and counts as a failure.</summary>
    Friend Const HelperNotEnded As Integer = Integer.MinValue

    ''' <summary>The exit code of an elevated helper, waited for at most <paramref name="ceilingMs"/>
    ''' (<see cref="Threading.Timeout.Infinite"/> for a helper that is not a short one).</summary>
    Friend Function ExitCodeWithin(helper As Process, ceilingMs As Integer) As Integer
        If Not helper.WaitForExit(ceilingMs) Then
            AppFileLogger.WriteLine("Elevated helper: not ended within " & ceilingMs.ToString(Globalization.CultureInfo.InvariantCulture) &
                                    " ms - left running and counted as failed")
            Return HelperNotEnded
        End If
        Return helper.ExitCode
    End Function

    ''' <summary>Outcome of the elevated enable attempt.</summary>
    Public Enum EnableResult
        Enabled       ' firewall rule added (or already present), consent recorded
        Declined      ' the user dismissed the UAC prompt
        Failed        ' the helper ran but returned a non-zero exit code / errored
        Unavailable   ' worker payload missing - nothing to enable
    End Enum

    ''' <summary>
    ''' Performs the single privileged step that makes a shared folder reachable:
    ''' adds the program-scoped inbound firewall allow for the worker exe, via one
    ''' elevated (UAC) helper. On success records this user's consent and refreshes
    ''' the gate. The app itself stays non-elevated - only the short-lived helper
    ''' elevates. Blocks on the UAC prompt and then on the helper for at most
    ''' <see cref="FirewallHelperCeilingMs"/>; call it from a modal so the wait reads.
    ''' </summary>
    Public Function EnableViaElevation() As EnableResult
        If Not CanEnable() Then Return EnableResult.Unavailable
        Dim worker As String = WorkerProcess.WorkerExePath()
        Dim rc As Integer
        Try
            rc = RunElevatedFirewall(worker, disable:=False)
        Catch ex As System.ComponentModel.Win32Exception
            ' 1223 = ERROR_CANCELLED: the user said No to the UAC prompt.
            If ex.NativeErrorCode = 1223 Then Return EnableResult.Declined
            AppFileLogger.LogException("Server features: enable", ex)
            Return EnableResult.Failed
        Catch ex As Exception
            AppFileLogger.LogException("Server features: enable", ex)
            Return EnableResult.Failed
        End Try
        If rc <> 0 Then AppFileLogger.WriteLine("Server features: enable - firewall helper exit code " & rc.ToString())
        If rc <> 0 Then Return EnableResult.Failed
        RecordEnabledForThisUser()
        Return EnableResult.Enabled
    End Function

    ''' <summary>
    ''' Repairs or prepares the program-scoped inbound TCP+UDP allow rules for the worker exe
    ''' via one elevated prompt without enabling strict-mode server features. Used when repairing
    ''' a blocking rule left by "Cancel" in personal mode (FMSWIN-1594).
    ''' </summary>
    Public Function PrepareFirewallViaElevation() As EnableResult
        If Not CanEnable() Then Return EnableResult.Unavailable
        Dim worker As String = WorkerProcess.WorkerExePath()
        Dim rc As Integer
        Try
            rc = RunElevatedFirewall(worker, disable:=False, prepareOnly:=True)
        Catch ex As System.ComponentModel.Win32Exception
            If ex.NativeErrorCode = 1223 Then Return EnableResult.Declined
            AppFileLogger.LogException("Server features: prepare firewall", ex)
            Return EnableResult.Failed
        Catch ex As Exception
            AppFileLogger.LogException("Server features: prepare firewall", ex)
            Return EnableResult.Failed
        End Try
        If rc <> 0 Then AppFileLogger.WriteLine("Server features: prepare firewall - helper exit code " & rc.ToString())
        Return If(rc = 0, EnableResult.Enabled, EnableResult.Failed)
    End Function

    ''' <summary>Outcome of withdrawing the opt-in.</summary>
    Public Enum WithdrawResult
        Withdrawn                  ' firewall rule removed, consent flag cleared, gate closed
        Declined                   ' the user dismissed the UAC prompt - nothing changed
        Failed                     ' the helper ran and failed - nothing changed
        StillEnabledByInstaller    ' rule removed and flag cleared, but a machine marker keeps the gate open
    End Enum

    ''' <summary>
    ''' Whether this user can take the opt-in back from inside the app (ticket 028 Ф-6,
    ''' APP-BEHAVIOUR rule 4: a standing consent is revocable in one action). Not for a
    ''' Store build, whose firewall rule belongs to the package manifest, and not for the
    ''' Server edition, whose service has its own "Remove server role".
    ''' </summary>
    Public Function CanWithdraw() As Boolean
        Try
            Return EvaluateCanWithdraw(AutostartManager.IsPackaged(), IsSystemServiceHost(), HasStrictMarker(), HasStrictUserFlag())
        Catch
            Return False
        End Try
    End Function

    ''' <summary>
    ''' The reverse of <see cref="EnableViaElevation"/>: one UAC prompt removes the firewall
    ''' rule (and the installer's machine marker, through the bundled helper), then this
    ''' user's consent flag is cleared. The flag goes only after the elevated step succeeds,
    ''' so a declined prompt leaves everything exactly as it was. The caller stops sharing
    ''' first - a running worker must not outlive the consent it ran under.
    ''' </summary>
    Public Function WithdrawViaElevation() As WithdrawResult
        Dim rc As Integer
        Try
            rc = RunElevatedFirewall(WorkerProcess.WorkerExePath(), disable:=True)
        Catch ex As System.ComponentModel.Win32Exception
            If ex.NativeErrorCode = 1223 Then Return WithdrawResult.Declined
            AppFileLogger.LogException("Server features: withdraw", ex)
            Return WithdrawResult.Failed
        Catch ex As Exception
            AppFileLogger.LogException("Server features: withdraw", ex)
            Return WithdrawResult.Failed
        End Try
        If rc <> 0 Then
            AppFileLogger.WriteLine("Server features: withdraw - firewall helper exit code " & rc.ToString())
            Return WithdrawResult.Failed
        End If
        Try
            SaveSetting(App_name, Second_App_Name, EnabledRegValue, "0")
        Catch ex As Exception
            AppFileLogger.LogException("Server features: clearing the consent flag", ex)
        End Try
        Refresh()
        If IsEnabled() Then Return WithdrawResult.StillEnabledByInstaller
        Return WithdrawResult.Withdrawn
    End Function

    ''' <summary>Runs the elevated firewall helper and returns its exit code. Prefers
    ''' the bundled enable-share-server.ps1 (auditable, carries the -Disable path);
    ''' falls back to a direct elevated netsh when the script is not present (a bare
    ''' portable copy). Throws Win32Exception(1223) when the UAC prompt is declined -
    ''' the caller maps that to <see cref="EnableResult.Declined"/>.</summary>
    Private Function RunElevatedFirewall(workerExe As String, disable As Boolean,
                                         Optional prepareOnly As Boolean = False) As Integer
        Dim script As String = HelperScriptPath()
        Dim psi As ProcessStartInfo
        If script.Length > 0 AndAlso File.Exists(script) Then
            Dim args As String = "-NoProfile -ExecutionPolicy Bypass -File """ & script & """ -ExePath """ & workerExe & """"
            If disable Then
                args &= " -Disable"
            ElseIf prepareOnly Then
                args &= " -PrepareOnly"
            End If
            psi = New ProcessStartInfo("powershell.exe", args)
        Else
            ' No bundled script (dev/portable): drive netsh directly. Program-scoped
            ' inbound allow so the rule survives the worker's dynamic listen port. The
            ' withdrawal deletes by PROGRAM, never by name, exactly like the script: the
            ' name is shared with the Server edition's rule, which points at another copy
            ' of the worker and is not this installation's to remove (ticket 037 Ф-3).
            If disable Then
                psi = New ProcessStartInfo("netsh", "advfirewall firewall delete rule name=all program=""" & workerExe & """")
            Else
                Dim cmd As String = "/c ""netsh advfirewall firewall delete rule name=all program=\""" & workerExe & "\"" >nul 2>&1" &
                                    " & netsh advfirewall firewall add rule name=\""" & FirewallRuleName & "\"" dir=in action=allow program=\""" & workerExe & "\"" protocol=TCP profile=domain,private,public enable=yes" &
                                    " && netsh advfirewall firewall add rule name=\""" & FirewallRuleName & "\"" dir=in action=allow program=\""" & workerExe & "\"" protocol=UDP profile=domain,private,public enable=yes"""
                psi = New ProcessStartInfo("cmd.exe", cmd)
            End If
        End If
        psi.UseShellExecute = True         ' required for Verb = runas
        psi.Verb = "runas"                 ' the single UAC prompt
        psi.WindowStyle = ProcessWindowStyle.Hidden
        Using p As Process = Process.Start(psi)
            If p Is Nothing Then Return -1
            Return ExitCodeWithin(p, FirewallHelperCeilingMs)
        End Using
    End Function

    Private Function HelperScriptPath() As String
        Try
            Dim baseDir As String = Path.GetDirectoryName(Application.ExecutablePath)
            If String.IsNullOrEmpty(baseDir) Then Return ""
            Return Path.Combine(baseDir, HelperScriptName)
        Catch
            Return ""
        End Try
    End Function

End Module
