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

Partial Public Class Main_Form

    Private Sub StartRemoteCommands(sender As Object, e As EventArgs) Handles MyBase.Shown
        If Not ExchangeFeatures.IsEnabled() Then Return
        Dim manifest As CommandManifest = ViewerCommandTable.Build()
        ExchangeViewerCommands.Start(RemoteVerbCatalogue.Build(manifest), New ViewerRemoteCommandRunner(Me, manifest),
            New RemoteConsentPrompt(ProductNames.Compact, AddressOf PostRemoteCommand,
                Sub(dialog) DialogLayer.ShowViewerDialog(dialog, Me)),
            Sub(line) AppFileLogger.WriteLine(line))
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
                Case Else
                    Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.UnknownVerb)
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
End Class
#End If
