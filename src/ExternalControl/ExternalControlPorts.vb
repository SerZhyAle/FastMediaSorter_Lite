#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Windows.Forms

' FMSWIN-0387 P2: everything the External control window takes from the program that opens it (WINDOW.md section 4), as plain delegates and
' small immutable values. The window file names neither the viewer's host nor the Share Manager's agent, neither the viewer's dialog layer
' nor the Share Manager's question box, neither registry: each program fills one ExternalControlPorts and calls ExternalControlForm.ShowOrActivate.
' The viewer fills it in src\ExternalControlViewerHost.vb, the Share Manager in Forms\ExternalControlLauncher.vb.
'
' Whole-file "#If Not NETFRAMEWORK": the feature is not in the x86 fallback, and no net48 project lists this file.
'
' The open requests of T2 (ExternalControlPendingRequest, IExternalControlPending) and their registry live in ExternalControlPendingList.vb
' (phase P3): that file is pure, so the facts of Lite.Tests link it without this one.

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

''' <summary>The ports of <see cref="ExternalControlForm"/>. Required: <see cref="Switch"/>, <see cref="Entries"/>, <see cref="ReadLog"/>. Every other
''' member may stay Nothing and the part of the window that needs it is simply absent (no action button, no T2, no T4 lines, bounds not kept).</summary>
Friend NotInheritable Class ExternalControlPorts

    ''' <summary>The program's own switch (rule 8). The window writes it only through <c>SetByPerson</c> and listens to <c>Changed</c>.</summary>
    Public Property Switch As ExchangeRegistryCommandSwitch

    ''' <summary>The entries of the program now, in the order they were added. Called on a worker thread.</summary>
    Public Property Entries As Func(Of IReadOnlyList(Of ExternalControlEntry))

    ''' <summary>The program's remote verbs (the entries of its manifest that carry <c>remote</c>, rule 7), for T3's class rows and T4.</summary>
    Public Property Verbs As Func(Of IReadOnlyList(Of RemoteControlVerbInfo))

    ''' <summary>A verb's summary in the product's words (<c>RemoteConsentPrompt.VerbWords</c>); Nothing shows the verb name.</summary>
    Public Property VerbSummary As Func(Of String, String)

    ''' <summary>At most the last <c>count</c> lines of the person's log across the entries, oldest first (fewer when the log is shorter). The window asks for 200 lines
    ''' for the recent-commands group and up to 5000 for the log window; a host never has to return more than the count it was given.</summary>
    Public Property ReadLog As Func(Of Integer, IReadOnlyList(Of String))

    ''' <summary>T1 action <c>open-exchange</c>: opens the program's Settings page that holds the exchange connection. Nothing hides the button.</summary>
    Public Property OpenExchangeSettings As Action

    ''' <summary>T1 action <c>sign-in</c>: leads the person to signing in again. Nothing hides the button.</summary>
    Public Property SignIn As Action

    ''' <summary>The open requests for T2 (phase P3). Nothing: T2 never shows.</summary>
    Public Property Pending As IExternalControlPending

    ''' <summary>The remembered rectangle as text (the window writes and reads its own format); empty or Nothing when there is none.</summary>
    Public Property LoadBounds As Func(Of String)

    ''' <summary>Keeps the rectangle text the window hands over.</summary>
    Public Property SaveBounds As Action(Of String)

    ''' <summary>The program's question window: shows the spec over the owner and returns the index of the answer (Escape gives the spec's
    ''' cancel index). Required for choosing <c>always</c>; without it that choice is refused.</summary>
    Public Property Ask As Func(Of IWin32Window, AskSpec, Integer)

    ''' <summary>How the program shows a non-modal window (the viewer goes through its dialog layer so that the window opens in the viewer's
    ''' band). Nothing: <c>Show(owner)</c>.</summary>
    Public Property ShowWindow As Action(Of Form, IWin32Window)

    Public Overrides Function ToString() As String
        Return NameOf(ExternalControlPorts)
    End Function

End Class
#End If
