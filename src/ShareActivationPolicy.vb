#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.Runtime.InteropServices

''' <summary>What the viewer's "share this folder" does about the Share Manager it found.</summary>
Friend Enum ActivationPlan
    ''' <summary>No folder was asked for (or none exists): just raise the manager window.</summary>
    WakeOnly = 0
    ''' <summary>The Share Manager can put the folder to the user first: send it.</summary>
    SendFolder = 1
    ''' <summary>The Share Manager may share a received folder without asking (or cannot be
    ''' shown to do otherwise): raise the window only and tell the user to add the folder there.</summary>
    WakeAndAdvise = 2
End Enum

''' <summary>
''' The version-pair decision of 108 Q108-1, as a function. A Share Manager from before the
''' consent gate shares a folder it receives over WM_COPYDATA at once; sending it one would be
''' exactly the unattended publication the gate exists to prevent. The reply "handled" (ack 1)
''' proves receipt, NOT consent support, and there is no safe probe command an old receiver
''' would ignore (it would take any string for a folder). So the decision rests on the Share
''' Manager's own file version.
'''
''' <see cref="MinConsentVersion"/> is the first build that stages a received folder and asks:
''' builds are stamped YY.M.D.HHmm, and the gate landed on 2026-10-02. It is a written decision
''' awaiting the owner's confirmation (Q108-1), not a measurement - changing it is one edit here.
''' </summary>
Friend Module ShareActivationPolicy

    Friend ReadOnly MinConsentVersion As New Version(26, 10, 2, 0)

    ''' <summary>
    ''' The first build that understands the add-resource intent (spec 215: <c>::fms-add-resource::</c> over the wake, or
    ''' <c>--add-resource</c> on a cold start). The same written-decision shape as <see cref="MinConsentVersion"/>: builds
    ''' are stamped YY.M.D.HHmm and the intent landed on 2026-10-13. An older receiver gets the plain wake - it would
    ''' refuse the unknown payload (a pre-gate one could take any string for a folder), so the intent never travels to it.
    ''' </summary>
    Friend ReadOnly MinAddResourceVersion As New Version(26, 10, 13, 0)

    ''' <summary>
    ''' The first build that understands the schedule intent (ticket 222: <c>::fms-schedule::</c> plus a folder over the
    ''' wake) - a written decision of the same shape as the two above, not a measurement. An older receiver would refuse
    ''' the unknown payload, so the viewer sends it the plain wake instead and the user opens the page by hand.
    ''' </summary>
    Friend ReadOnly MinScheduleVersion As New Version(26, 10, 13, 2000)

    ''' <summary>
    ''' The first build whose viewer understands the phone-code hand-back (spec 227 T-3:
    ''' <c>::fms-phone-code::</c> / <c>::fms-phone-code-file::</c> over the mirror-image wake, the Share Manager sending
    ''' the code its camera or intake door read). The same written-decision shape. An older receiver would take the
    ''' payload for a file path and put the code on the screen in a "file not found" box - exactly what must never
    ''' happen to a secret holder - so the code never travels to it; the clipboard fallback covers that case.
    ''' </summary>
    Friend ReadOnly MinPhoneCodeVersion As New Version(26, 10, 15, 0)

    ''' <summary>
    ''' The first build that understands the clipboard intents (spec 230: <c>::fms-clipboard-send::</c> and
    ''' <c>::fms-clipboard-get::</c> over the wake, or <c>--clipboard-send</c> / <c>--clipboard-get</c> on a cold start).
    ''' The same written-decision shape. An older receiver would refuse the unknown payload (a pre-gate one could take
    ''' any string for a folder), so the intent never travels to it: the plain wake raises its window instead.
    ''' </summary>
    Friend ReadOnly MinClipboardVersion As New Version(26, 10, 16, 0)

    ''' <summary>
    ''' The first build that understands the exchange-server window intent (FMSWIN-0521: <c>::fms-exchange::</c> over the
    ''' wake, or <c>--exchange-server</c> on a cold start). An older receiver gets the plain wake instead.
    ''' </summary>
    Friend ReadOnly MinExchangeWindowVersion As New Version(26, 12, 2, 0)

    ''' <summary>
    ''' The first build that understands the scheduled-backup prefill intent (FMSWIN-0518: <c>::fms-schedule-backup::</c>
    ''' plus a folder). An older receiver falls back to <see cref="MinScheduleVersion"/> or the plain wake.
    ''' </summary>
    Friend ReadOnly MinScheduleBackupVersion As New Version(26, 12, 2, 0)

    ''' <summary>
    ''' The first build that understands the viewer-originated folder share prefix (FMSWIN-1140:
    ''' <c>::fms-viewer-share::</c> plus a folder). An older consent-capable receiver gets the bare folder path.
    ''' </summary>
    Friend ReadOnly MinViewerShareVersion As New Version(26, 12, 23, 0)

    ''' <summary>FMSWIN-1540: first build supporting coordinated silent sign-out across viewer and Share Manager.</summary>
    Friend ReadOnly MinCircleSignOutVersion As New Version(26, 12, 29, 0)

    ''' <summary>Spec 227 T-3: phone connection code command prefix.</summary>
    Friend Const PhoneCodeCommandPrefix As String = "::fms-phone-code::"
    ''' <summary>Spec 227 T-3: phone connection code file command prefix.</summary>
    Friend Const PhoneCodeFileCommandPrefix As String = "::fms-phone-code-file::"
    ''' <summary>FMSWIN-1540: silent sign-out marker forwarded between Share Manager and viewer on the same PC.</summary>
    Friend Const CircleSignOutCommand As String = "::fms-circle-sign-out::"

    Friend Function IsConsentCapable(companionVersion As Version) As Boolean
        Return companionVersion IsNot Nothing AndAlso companionVersion >= MinConsentVersion
    End Function

    ''' <summary>The add-resource intent travels only to a Share Manager proven to know it; an unknown version is not proof
    ''' (the plain wake is the fallback, never an error).</summary>
    Friend Function IsAddResourceCapable(companionVersion As Version) As Boolean
        Return companionVersion IsNot Nothing AndAlso companionVersion >= MinAddResourceVersion
    End Function

    ''' <summary>The schedule intent travels only to a Share Manager proven to know it (ticket 222); an unknown
    ''' version is not proof - the plain wake is the fallback, never an error.</summary>
    Friend Function IsScheduleCapable(companionVersion As Version) As Boolean
        Return companionVersion IsNot Nothing AndAlso companionVersion >= MinScheduleVersion
    End Function

    ''' <summary>The clipboard intents travel only to a Share Manager proven to know them (spec 230); an unknown version
    ''' is not proof - the plain wake is the fallback, never an error.</summary>
    Friend Function IsClipboardCapable(companionVersion As Version) As Boolean
        Return companionVersion IsNot Nothing AndAlso companionVersion >= MinClipboardVersion
    End Function

    ''' <summary>The exchange-server window intent travels only to a Share Manager proven to know it (FMSWIN-0521); an unknown
    ''' version is not proof - the plain wake is the fallback, never an error.</summary>
    Friend Function IsExchangeWindowCapable(companionVersion As Version) As Boolean
        Return companionVersion IsNot Nothing AndAlso companionVersion >= MinExchangeWindowVersion
    End Function

    ''' <summary>The scheduled-backup prefill intent travels only to a Share Manager proven to know it (FMSWIN-0518); an
    ''' unknown version falls back to the general schedule intent or plain wake.</summary>
    Friend Function IsScheduleBackupCapable(companionVersion As Version) As Boolean
        Return companionVersion IsNot Nothing AndAlso companionVersion >= MinScheduleBackupVersion
    End Function

    ''' <summary>The viewer-originated folder share prefix travels only to a Share Manager proven to know it (FMSWIN-1140);
    ''' an older consent-capable receiver gets the bare folder path.</summary>
    Friend Function IsViewerShareCapable(companionVersion As Version) As Boolean
        Return companionVersion IsNot Nothing AndAlso companionVersion >= MinViewerShareVersion
    End Function

    ''' <summary>The phone code travels only to a viewer proven to know it (spec 227); an unknown version is not
    ''' proof - the clipboard fallback answers instead, never a payload an old receiver would show as a path.</summary>
    Friend Function IsPhoneCodeCapable(viewerVersion As Version) As Boolean
        Return viewerVersion IsNot Nothing AndAlso viewerVersion >= MinPhoneCodeVersion
    End Function

    ''' <summary>FMSWIN-1540: silent sign-out travels only to a viewer/manager build known to handle it.</summary>
    Friend Function IsCircleSignOutCapable(peerVersion As Version) As Boolean
        Return peerVersion IsNot Nothing AndAlso peerVersion >= MinCircleSignOutVersion
    End Function

    ''' <summary>A folder travels only to a Share Manager proven to ask first; an unknown version
    ''' is not proof.</summary>
    Friend Function PlanFor(folder As String, companionVersion As Version) As ActivationPlan
        If String.IsNullOrEmpty(folder) Then Return ActivationPlan.WakeOnly
        Return If(IsConsentCapable(companionVersion), ActivationPlan.SendFolder, ActivationPlan.WakeAndAdvise)
    End Function

    ''' <summary>
    ''' "Does a Share Manager already own the mutex?" from what the probe did. Opened = yes.
    ''' Access denied = yes (an elevated owner's DACL excludes this token) - never "no", and never
    ''' permission to start a second manager. Any other failure is UNKNOWN (Nothing).
    ''' </summary>
    Friend Function ExistingInstanceHint(opened As Boolean, failure As Exception) As Boolean?
        If failure Is Nothing Then Return opened
        If TypeOf failure Is UnauthorizedAccessException Then Return True
        Return Nothing
    End Function

    ''' <summary>The four-part version of a file, or Nothing when it has none.</summary>
    Friend Function VersionOf(fileMajor As Integer, fileMinor As Integer, fileBuild As Integer, filePrivate As Integer) As Version
        If fileMajor = 0 AndAlso fileMinor = 0 AndAlso fileBuild = 0 AndAlso filePrivate = 0 Then Return Nothing
        Return New Version(fileMajor, fileMinor, fileBuild, filePrivate)
    End Function

End Module

''' <summary>
''' FMSWIN-0980: the same-user guard against a second Share Manager in another Windows session.
''' The single-instance mutex has no Global prefix, so it is per session: a second logon session
''' (console or RDP plus a lab or service session) claims its own mutex and starts a second manager
''' with the same device identity, and the two connections flap the account between online and
''' reconnecting. Window-message forwarding cannot cross sessions, so a cross-session second copy
''' can only be refused, never merged. The check is process presence by session user name (WTS):
''' same-user sessions share the profile and the device identity, other users do not.
''' </summary>
Friend Module CrossSessionGuard

    ''' <summary>One candidate process of our own exe name: who it runs as, or "" when unknown.</summary>
    Friend Structure SessionPeer
        Public Pid As Integer
        Public SessionId As Integer
        Public UserName As String
    End Structure

    ''' <summary>
    ''' The pure decision: does a same-user copy run in another session? Peers of this session and
    ''' this process never count. An unknown own user fails closed (any other-session peer counts -
    ''' a wrongly refused start is retried, a wrongly started duplicate flaps the account); an
    ''' unknown peer user is not proof (a multi-user host must keep serving other users).
    ''' </summary>
    Friend Function OtherSessionPeerExists(peers As IEnumerable(Of SessionPeer),
                                           currentPid As Integer,
                                           currentSession As Integer,
                                           currentUser As String) As Boolean
        If peers Is Nothing Then Return False
        Dim wantUser As String = If(currentUser, "")
        For Each peer As SessionPeer In peers
            If peer.Pid = currentPid Then Continue For
            If peer.SessionId = currentSession Then Continue For
            Dim peerUser As String = If(peer.UserName, "")
            If wantUser.Length = 0 Then Return True
            If peerUser.Length = 0 Then Continue For
            If String.Equals(peerUser, wantUser, StringComparison.OrdinalIgnoreCase) Then Return True
        Next
        Return False
    End Function

    Private Const WtsUserNameClass As Integer = 5

    <DllImport("wtsapi32.dll", EntryPoint:="WTSQuerySessionInformationW", ExactSpelling:=True, CharSet:=CharSet.Unicode, SetLastError:=True)>
    Private Function WTSQuerySessionInformation(server As IntPtr, sessionId As Integer, infoClass As Integer,
                                                ByRef buffer As IntPtr, ByRef bytes As Integer) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    <DllImport("wtsapi32.dll", EntryPoint:="WTSFreeMemory", ExactSpelling:=True, SetLastError:=True)>
    Private Sub WTSFreeMemory(memory As IntPtr)
    End Sub

    ''' <summary>The logon name of a Terminal-Services session, or "" when it cannot be read.
    ''' A session query needs no handle to the peer process, so an elevated copy in another
    ''' session reads the same as a non-elevated one.</summary>
    Friend Function SessionUserName(sessionId As Integer) As String
        Dim buffer As IntPtr = IntPtr.Zero
        Dim bytes As Integer = 0
        Try
            If Not WTSQuerySessionInformation(IntPtr.Zero, sessionId, WtsUserNameClass, buffer, bytes) Then Return ""
            If buffer = IntPtr.Zero Then Return ""
            Return If(Marshal.PtrToStringUni(buffer), "")
        Catch
            Return ""
        Finally
            If buffer <> IntPtr.Zero Then
                Try : WTSFreeMemory(buffer) : Catch : End Try
            End If
        End Try
    End Function

    ''' <summary>
    ''' True when a process of <paramref name="processName"/> (our own exe by default) runs as the
    ''' same session user in another Windows session. Never throws; unknown answers fail as
    ''' <see cref="OtherSessionPeerExists"/> documents.
    ''' </summary>
    Friend Function SameUserCopyInOtherSession(Optional processName As String = Nothing) As Boolean
        Try
            Using current As Process = Process.GetCurrentProcess()
                Dim selfName As String = If(String.IsNullOrEmpty(processName), current.ProcessName, processName)
                Dim selfPid As Integer = current.Id
                Dim selfSession As Integer = -1
                Try
                    selfSession = current.SessionId
                Catch
                    Return False
                End Try
                Dim selfUser As String = SessionUserName(selfSession)
                Dim found() As Process = Nothing
                Try
                    found = Process.GetProcessesByName(selfName)
                Catch
                    Return False
                End Try
                Try
                    Dim peers As New List(Of SessionPeer)()
                    For Each proc As Process In found
                        Try
                            Dim pid As Integer = proc.Id
                            If pid = selfPid Then Continue For
                            Dim session As Integer = proc.SessionId
                            If session = selfSession Then Continue For
                            peers.Add(New SessionPeer With {.Pid = pid, .SessionId = session,
                                                            .UserName = SessionUserName(session)})
                        Catch
                            ' A candidate that exited under us costs only itself.
                        End Try
                    Next
                    Return OtherSessionPeerExists(peers, selfPid, selfSession, selfUser)
                Finally
                    If found IsNot Nothing Then
                        For Each proc As Process In found
                            Try : proc.Dispose() : Catch : End Try
                        Next
                    End If
                End Try
            End Using
        Catch
            Return False
        End Try
    End Function

End Module
#End If
