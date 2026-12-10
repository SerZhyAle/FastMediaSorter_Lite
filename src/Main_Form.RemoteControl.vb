#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports fmsl.AppCommands
' FMSWIN-0625: the `device *` verbs (REMOTE-CONTROL 0.11 rules 19 to 22) run in the viewer through the shared runner
' (src\AppCommands\DeviceVerbs.vb) with this file's host binding: the notice surface below and the power guard.

Partial Public Class Main_Form

    Private Sub StartRemoteCommands(sender As Object, e As EventArgs) Handles MyBase.Shown
        If Not ExchangeFeatures.IsEnabled() Then Return
        Dim manifest As CommandManifest = ViewerCommandTable.Build()
        ExchangeViewerCommands.Start(RemoteVerbCatalogue.Build(manifest), New ViewerRemoteCommandRunner(Me, manifest),
            New RemoteConsentPrompt(ProductNames.Compact, AddressOf PostRemoteCommand, Function() Me),
            Sub(line) AppFileLogger.WriteLine(line))
        ' FMSWIN-0625: the device verbs' host - the program's notice surface and the power guard of rule 22.
        ' FMSWIN-0630: the received-files folder of `device screenshot` (rule 26), read at the moment the verb runs.
        _deviceVerbHost = New DeviceVerbHost(ProductNames.Compact, AddressOf PostRemoteCommand,
                                             New ViewerDeviceVerbSurface(), New RemotePowerGuard(AddressOf PostRemoteCommand),
                                             AddressOf DeviceVerbs.ReceivedFilesFolder)
        DeviceVerbHosts.Register(_deviceVerbHost)
    End Sub

    Private _deviceVerbHost As DeviceVerbHost

    Private Sub StopDeviceVerbs(sender As Object, e As FormClosedEventArgs) Handles MyBase.FormClosed
        DeviceVerbHosts.Unregister(_deviceVerbHost)
    End Sub

    Private Sub StopRemoteCommands(sender As Object, e As FormClosedEventArgs) Handles MyBase.FormClosed
        ExchangeViewerCommands.Stop()
    End Sub

    Private Function RemoteControlListening() As Boolean
        Dim host As ExchangeCommandHost = ExchangeViewerCommands.Current()
        Return host IsNot Nothing AndAlso host.IsListening
    End Function

    Private Sub PostRemoteCommand(action As Action)
        If IsDisposed OrElse Disposing OrElse Not IsHandleCreated Then Return
        Try
            BeginInvoke(action)
        Catch ex As InvalidOperationException
            AppFileLogger.WriteLine("Remote command: the viewer window closed before a UI callback was posted")
        End Try
    End Sub

    Private Sub CloseAfterRemoteQuit()
        If AppCommandBusy() OrElse BatchIsRunning OrElse
            (file_Op_Queue IsNot Nothing AndAlso file_Op_Queue.PendingCount > 0) Then Return
        Close()
    End Sub

    Private NotInheritable Class ViewerRemoteCommandRunner
        Implements IRemoteControlVerbRunner, IRemoteControlAfterAnswer

        Private ReadOnly _window As Main_Form
        Private ReadOnly _manifest As CommandManifest

        Friend Sub New(window As Main_Form, manifest As CommandManifest)
            _window = window
            _manifest = manifest
        End Sub

        Public Async Function RunAsync(verb As String, argsJson As String, controller As RemoteControlControllerRef,
                                       ct As CancellationToken) As Task(Of RemoteControlAnswer) Implements IRemoteControlVerbRunner.RunAsync
            ct.ThrowIfCancellationRequested()
#If REMOTE_CONFORMANCE_BUILD Then
            Dim conformance As RemoteControlAnswer = Nothing
            If RemoteConformanceVerbs.TryAnswer(verb, conformance) Then Return conformance
#End If
            Select Case verb
                Case "commands", "version", "status", "show", "quit"
                Case "open", "file current", "file next", "file previous", "file first", "file last", "file goto",
                     "slideshow start", "slideshow stop"
                    ' FMSWIN-0630 (REMOTE-CONTROL 0.12 rule 6): the viewer's own normal verbs marked remote - control of
                    ' the running window (the listing moves), playback (the slideshow) and opening - run through the
                    ' window executor below, on the window thread with the busy answer, as the first slice does.
                Case Else
                    ' FMSWIN-0625: the 17 Windows `device *` verbs run off the window thread (a power verb waits out its
                    ' countdown; 0.12's `device screenshot` and `device exec` are two of them); anything else is unknown
                    ' (rule 13).
                    If Not DeviceVerbRows.IsDeviceVerb(verb) Then Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.UnknownVerb)
            End Select
            Dim words As New List(Of String) From {verb}
            If Not RemoteCommandAnswers.TryArgWords(argsJson, words) Then Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.BadArgument)
            Dim parsed As ParsedCommand = Nothing
            Dim refusal As ParseRefusal = CommandLineParser.Parse(words, _manifest, parsed)
            If refusal IsNot Nothing Then Return RemoteCommandAnswers.FromReason(refusal.Reason)

            Select Case verb
                Case "commands"
                    Return RemoteVerbCatalogue.CommandsAnswer(_manifest)
                Case "version"
                    Dim data As New fmsl.AppCommands.JsonObject()
                    data.Add("version", Application.ProductVersion)
                    data.Add("cliVersion", _manifest.CliVersion)
                    Return RemoteControlAnswer.Done(CommandJson.ToLine(data))
                Case Else
                    If DeviceVerbRows.IsDeviceVerb(verb) Then
                        Dim response As CommandResponse = Await DeviceVerbs.RunAsync(parsed, controller.DeviceName, ct).ConfigureAwait(False)
                        Return RemoteCommandAnswers.FromResponse(response)
                    End If
            End Select

            If SingleInstanceProtocol.IsProcessElevated() Then Return RemoteCommandAnswers.FromReason(CommandReasons.Elevation)
            If Not _window.IsHandleCreated OrElse _window.IsDisposed Then Return RemoteCommandAnswers.FromReason(CommandReasons.NotRunning)
            Dim answer As CommandResponse = Await _window.InvokeAsync(Of CommandResponse)(Function() RunWindowVerb(parsed), ct).ConfigureAwait(False)
            Return RemoteCommandAnswers.FromResponse(answer)
        End Function

        Private Function RunWindowVerb(parsed As ParsedCommand) As CommandResponse
            Dim request As New CommandRequest With {.Command = parsed.Spec.Name, .RequestId = "remote"}
            If _window.AppCommandBusy() Then Return CommandResponse.ForReason(request.RequestId, CommandReasons.Busy, String.Empty)
            Dim closeAfter As Boolean
            Return _window.ExecuteAppCommand(request, parsed, closeAfter, Nothing)
        End Function

        Private Sub AfterAnswer(verb As String) Implements IRemoteControlAfterAnswer.AfterAnswer
            If String.Equals(verb, "quit", StringComparison.Ordinal) Then _window.PostRemoteCommand(AddressOf _window.CloseAfterRemoteQuit)
        End Sub
    End Class

    ''' <summary>FMSWIN-0625: the viewer's side of the device verbs' host - `device notify` in the viewer's own news
    ''' surface, `device ring` as the audible chime. Never the Windows Action Center (the assumption of the ticket).</summary>
    Private NotInheritable Class ViewerDeviceVerbSurface
        Implements IDeviceVerbSurface

        Public Sub Notify(title As String, text As String, sound As Boolean) Implements IDeviceVerbSurface.Notify
            Dim joined As String = title
            If Not String.IsNullOrEmpty(text) Then joined &= Environment.NewLine & text
            Sza.UiKit.Dialogs.KitNotices.Show(New Sza.UiKit.Model.NoticeSpec("device-notify", Sza.UiKit.Model.NoticeKind.Toast,
                                                                             Function() joined) With {.Timeout = TimeSpan.FromSeconds(10)})
            If sound Then System.Media.SystemSounds.Asterisk.Play()
        End Sub

        Public Sub Ring(seconds As Integer, stopIt As Boolean) Implements IDeviceVerbSurface.Ring
            DeviceChime.StopAll()
            If stopIt Then Return
            DeviceChime.Play(TimeSpan.FromSeconds(seconds))
        End Sub

    End Class
End Class
#End If
