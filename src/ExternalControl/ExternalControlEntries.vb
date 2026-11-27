#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic

' FMSWIN-0402 13-C3: the two small immutable values of the External control window's ports (WINDOW.md section 4) - a controller device and
' an account entry - moved here out of ExternalControlPorts.vb unchanged. ExternalControlModel.vb names both since 13-C3 moved the window's
' row and caption logic into it, and Lite.Tests links the pure files of this folder one by one: this file is pure (no WinForms), the ports
' class that names the window's question box and Form stays in ExternalControlPorts.vb.
'
' Whole-file "#If Not NETFRAMEWORK": the feature is not in the x86 fallback, and no net48 project lists this file.

''' <summary>A device of the account that can be a controller, as the window needs it (it holds <c>e2e-v1</c> and a key the entry trusts; this
''' device is never in the list). The same facts both hosts already carry (<c>ExchangeCommandController</c>, <c>RemoteControlCandidate</c>).</summary>
Public NotInheritable Class ExternalControlController

    Public ReadOnly Property DeviceId As String

    ''' <summary>The key the entry trusts for the device: a grant is valid only while it equals this.</summary>
    Public ReadOnly Property KeyId As String

    Public ReadOnly Property DeviceName As String
    Public ReadOnly Property IsOnline As Boolean

    ''' <summary>The directory's last-seen time (an RFC 3339 text), empty when unknown; read only while the device is offline.</summary>
    Public ReadOnly Property LastSeen As String

    ''' <summary>The program the directory names for the device (its <c>product</c>), empty when the record has none.</summary>
    Public ReadOnly Property Program As String

    Public Sub New(deviceId As String, keyId As String, deviceName As String, isOnline As Boolean, lastSeen As String, program As String)
        Me.DeviceId = If(deviceId, String.Empty)
        Me.KeyId = If(keyId, String.Empty)
        Me.DeviceName = If(deviceName, String.Empty)
        Me.IsOnline = isOnline
        Me.LastSeen = If(lastSeen, String.Empty)
        Me.Program = If(program, String.Empty)
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(ExternalControlController)
    End Function

End Class

''' <summary>One exchange account entry of the program (the viewer holds up to 16, the Share Manager one), with the reads and the one writer the
''' window uses on it. Every member is a delegate the host's own call stands behind; they run on a worker thread.</summary>
Public NotInheritable Class ExternalControlEntry

    ''' <summary>The key of the entry in the grants file (rule 9 keeps grants per entry and controller).</summary>
    Public ReadOnly Property Id As String

    ''' <summary>The entry's display name: the server's own name, else its address. A label, never an identity.</summary>
    Public ReadOnly Property DisplayName As String

    ''' <summary>The controllers of the entry's account now; empty while the entry has no stream and no directory.</summary>
    Public ReadOnly Property Controllers As Func(Of IReadOnlyList(Of ExternalControlController))

    ''' <summary>The grants as stored (a pure read).</summary>
    Public ReadOnly Property ReadSettings As Func(Of RemoteControlSettings)

    ''' <summary>The ONE writer of the grants: load, change and save in one step; False when it could not be saved.</summary>
    Public ReadOnly Property UpdateSettings As Func(Of Func(Of RemoteControlSettings, RemoteControlSettings), Boolean)

    ''' <summary>True when the entry must sign in again to declare <c>command-v1</c> (no credential left). Nothing is never.</summary>
    Public ReadOnly Property NeedsSignIn As Func(Of Boolean)

    ''' <summary>True while the entry has a live control stream. Nothing is never.</summary>
    Public ReadOnly Property HasLiveStream As Func(Of Boolean)

    Public Sub New(id As String, displayName As String,
                   controllers As Func(Of IReadOnlyList(Of ExternalControlController)),
                   readSettings As Func(Of RemoteControlSettings),
                   updateSettings As Func(Of Func(Of RemoteControlSettings, RemoteControlSettings), Boolean),
                   Optional needsSignIn As Func(Of Boolean) = Nothing,
                   Optional hasLiveStream As Func(Of Boolean) = Nothing)
        Me.Id = If(id, String.Empty)
        Me.DisplayName = If(displayName, String.Empty)
        Me.Controllers = controllers
        Me.ReadSettings = readSettings
        Me.UpdateSettings = updateSettings
        Me.NeedsSignIn = needsSignIn
        Me.HasLiveStream = hasLiveStream
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(ExternalControlEntry)
    End Function

End Class
#End If
