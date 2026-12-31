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
Imports Sza.AppCommandsKit
' FMSWIN-0625: the `device *` verbs (REMOTE-CONTROL 0.11 rules 19 to 22) run in the viewer through the shared runner
' (src\AppCommands\DeviceVerbs.vb) with this file's host binding: the notice surface below and the power guard.

Partial Public Class Main_Form

    Private Sub StartRemoteCommands(sender As Object, e As EventArgs) Handles MyBase.Shown
        If Not ExchangeFeatures.IsEnabled() Then Return
        Dim manifest As AppCommandManifest = ViewerCommandTable.Build()
        Dim catalogue As RemoteControlVerbCatalogue = RemoteVerbCatalogue.Build(manifest)
        _remoteVerbCatalogue = catalogue
        ExchangeViewerCommands.Start(catalogue, New ViewerRemoteCommandRunner(Me, manifest),
            New RemoteConsentPrompt(ProductNames.Compact, AddressOf PostRemoteCommand, Function() Me),
            Sub(line) AppFileLogger.WriteLine(line),
            onNewDevices:=AddressOf OnNewRemoteCommandDevices,
            onInheritedDevices:=AddressOf OnInheritedRemoteCommandDevices)
        ' FMSWIN-0625: the device verbs' host - the program's notice surface and the power guard of rule 22.
        ' FMSWIN-0630: the received-files folder of `device screenshot` (rule 26), read at the moment the verb runs.
        _deviceVerbHost = New DeviceVerbHost(ProductNames.Compact, AddressOf PostRemoteCommand,
                                             New ViewerDeviceVerbSurface(), New RemotePowerGuard(AddressOf PostRemoteCommand),
                                             AddressOf DeviceVerbs.ReceivedFilesFolder)
        DeviceVerbHosts.Register(_deviceVerbHost)
        StartViewerCircleRuntime()
    End Sub

    Private _deviceVerbHost As DeviceVerbHost
    Private _remoteVerbCatalogue As RemoteControlVerbCatalogue
    Private _circleStartupCts As CancellationTokenSource

    Private Sub StartViewerCircleRuntime()
        ViewerCircleRuntime.Current.InstallHubHooks()
        AddHandler ViewerCircleRuntime.Current.NoticeRaised, AddressOf OnViewerCircleNoticeRaised
        AddHandler ViewerCircleRuntime.Current.FoldersChanged, AddressOf OnViewerCircleFoldersChanged
        _circleStartupCts = New CancellationTokenSource()
        Dim ct As CancellationToken = _circleStartupCts.Token
        Dim unused As Task = Task.Run(Function() ViewerCircleRuntime.Current.StartOnViewerShownAsync(ct))
    End Sub

    Private Sub StopViewerCircleRuntime()
        RemoveHandler ViewerCircleRuntime.Current.NoticeRaised, AddressOf OnViewerCircleNoticeRaised
        RemoveHandler ViewerCircleRuntime.Current.FoldersChanged, AddressOf OnViewerCircleFoldersChanged
        ViewerCircleRuntime.Current.Shutdown()
        Dim cts As CancellationTokenSource = Interlocked.Exchange(_circleStartupCts, Nothing)
        If cts IsNot Nothing Then
            Try : cts.Cancel() : Catch : End Try
            Try : cts.Dispose() : Catch : End Try
        End If
    End Sub

    Private Sub OnViewerCircleFoldersChanged(sender As Object, e As EventArgs)
        PostRemoteCommand(Sub() ApplyResourceChanges(Array.Empty(Of String)()))
    End Sub

    Private Sub OnViewerCircleNoticeRaised(sender As Object, notice As ViewerJoinNotice)
        If notice Is Nothing Then Return
        PostRemoteCommand(
            Sub()
                If IsDisposed OrElse Disposing Then Return
                Dim cmds As Sza.UiKit.Model.KitCommand() = Array.Empty(Of Sza.UiKit.Model.KitCommand)()
                If notice.ActionElementId.Length > 0 AndAlso notice.ActionCaption.Length > 0 Then
                    Dim captured As ViewerJoinNotice = notice
                    cmds = New Sza.UiKit.Model.KitCommand() {
                        New Sza.UiKit.Model.KitCommand(captured.ActionElementId, captured.ActionCaption,
                            Async Function(c)
                                If captured.IsSamePc Then
                                    Await ViewerCircleRuntime.Current.UndoSamePcJoinAsync(captured.EntryId, CancellationToken.None)
                                ElseIf String.Equals(captured.ActionElementId, ExternalControlElementIds.NoticeDevicesAddedShow, StringComparison.Ordinal) Then
                                    OpenMyDevicesWindow()
                                ElseIf String.Equals(captured.ActionElementId, ExternalControlElementIds.NoticeDeviceAddedRemove, StringComparison.Ordinal) AndAlso
                                       captured.TargetDeviceId.Length > 0 Then
                                    Dim removeName As String = ExternalControlDialogs.DeviceNameForRemove(captured.TargetDeviceName, String.Empty)
                                    Dim outcome As Sza.UiKit.Model.DialogOutcome = KitDialogHost.Show(
                                        Me, ExternalControlDialogs.RemoveMyDeviceQuestion(removeName))
                                    If outcome Is Nothing OrElse Not String.Equals(outcome.AnswerId, ExternalControlKeys.MyDevicesRemove, StringComparison.Ordinal) Then Return
                                    Dim res As ExchangeKitCircleRotationResult = Await ViewerCircleRuntime.Current.RemoveCircleMemberAsync(captured.EntryId, captured.TargetDeviceId, CancellationToken.None)
                                    If res IsNot Nothing AndAlso res.Succeeded Then
                                        KitWindows.EnsureApp()
                                        Sza.UiKit.Dialogs.KitNotices.Show(New Sza.UiKit.Model.NoticeSpec(
                                            ExternalControlElementIds.MyDevicesRemovedDone, Sza.UiKit.Model.NoticeKind.Toast,
                                            Function() ExternalControlDialogs.RemovedMyDeviceNotice(removeName)) With {
                                            .Tone = Sza.UiKit.Model.Tone.Ok,
                                            .Timeout = TimeSpan.FromSeconds(10)})
                                    End If
                                End If
                            End Function)}
                End If
                KitWindows.EnsureApp()
                Sza.UiKit.Dialogs.KitNotices.Show(New Sza.UiKit.Model.NoticeSpec(
                    notice.ElementId, Sza.UiKit.Model.NoticeKind.Toast, Function() notice.Text) With {
                    .Commands = cmds,
                    .Timeout = TimeSpan.FromSeconds(12)})
            End Sub)
    End Sub

    Private Sub StopDeviceVerbs(sender As Object, e As FormClosedEventArgs) Handles MyBase.FormClosed
        DeviceVerbHosts.Unregister(_deviceVerbHost)
    End Sub

    Private Sub StopRemoteCommands(sender As Object, e As FormClosedEventArgs) Handles MyBase.FormClosed
        StopViewerCircleRuntime()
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

    Private Sub OnNewRemoteCommandDevices(entryId As String, devices As IReadOnlyList(Of ExternalControlController))
        If devices Is Nothing OrElse devices.Count = 0 Then Return
        PostRemoteCommand(
            Sub()
                Dim host As ExchangeCommandHost = ExchangeViewerCommands.Current()
                If host Is Nothing OrElse IsDisposed OrElse Disposing Then Return
                For Each device As ExternalControlController In devices
                    If IsDisposed OrElse Disposing Then Return
                    Dim outcome As Sza.UiKit.Model.DialogOutcome = KitDialogHost.Show(
                        Me, ExternalControlDialogs.NewDeviceJoinedQuestion(device.DeviceName))
                    Dim accepted As Boolean = outcome IsNot Nothing AndAlso String.Equals(outcome.AnswerId, "yes", StringComparison.Ordinal)
                    ExternalControlFirstSignIn.ApplyNewDeviceAnswer(accepted, Function(edit) host.UpdateSettings(entryId, edit), entryId, device)
                Next
            End Sub)
    End Sub

    Private Sub OnInheritedRemoteCommandDevices(entryId As String, grants As IReadOnlyList(Of RemoteControlGrant))
        If grants Is Nothing OrElse grants.Count = 0 Then Return
        Dim verbs As IReadOnlyList(Of RemoteControlVerbInfo) = If(_remoteVerbCatalogue Is Nothing, Array.Empty(Of RemoteControlVerbInfo)(), _remoteVerbCatalogue.Verbs())
        PostRemoteCommand(
            Sub()
                If IsDisposed OrElse Disposing Then Return
                KitWindows.EnsureApp()
                For Each grant As RemoteControlGrant In grants
                    If grant Is Nothing Then Continue For
                    Dim summary As ExternalControlDeviceSummary = ExternalControlAccessModel.SummarizeDevice(grant, verbs)
                    Dim text As String = ExternalControlWords.InheritedNoticeText(grant.DeviceName, summary)
                    Sza.UiKit.Dialogs.KitNotices.Show(New Sza.UiKit.Model.NoticeSpec("ec-new-device-inherited", Sza.UiKit.Model.NoticeKind.Toast,
                                                                                     Function() text) With {.Timeout = TimeSpan.FromSeconds(10)})
                Next
            End Sub)
    End Sub

    Private Sub CloseAfterRemoteQuit()
        If AppCommandBusy() OrElse BatchIsRunning OrElse
            (file_Op_Queue IsNot Nothing AndAlso file_Op_Queue.PendingCount > 0) Then Return
        Close()
    End Sub

    Private NotInheritable Class ViewerRemoteCommandRunner
        Implements IRemoteControlVerbRunner, IRemoteControlAfterAnswer, IRemoteControlCommandsWithAccess, IRemoteControlEntryAwareRunner

        Private ReadOnly _window As Main_Form
        Private ReadOnly _manifest As AppCommandManifest
        Private Shared ReadOnly RemoteParseOptions As AppCommandParseOptions = AppCommandsProtocol.CreateParseOptions(allowRemoteArrayKind:=True)

        Friend Sub New(window As Main_Form, manifest As AppCommandManifest)
            _window = window
            _manifest = manifest
        End Sub

        Public Function RunCommandsAsync(argsJson As String, controller As RemoteControlControllerRef,
                                         accessOf As Func(Of String, String), ct As CancellationToken) As Task(Of RemoteControlAnswer) Implements IRemoteControlCommandsWithAccess.RunCommandsAsync
            ct.ThrowIfCancellationRequested()
            Dim words As New List(Of String)({"commands"})
            If Not RemoteCommandAnswers.TryArgWords(argsJson, _manifest.Find("commands"), words) Then
                Return Task.FromResult(RemoteControlAnswer.FromRefusal(RemoteControlRefusal.BadArgument))
            End If
            Dim parseResult As AppCommandParseResult = AppCommandParser.Parse(_manifest, words, RemoteParseOptions)
            If parseResult.IsRefused Then Return Task.FromResult(RemoteCommandAnswers.FromReason(parseResult.Refusal.Reason))
            If Not parseResult.IsParsed Then Return Task.FromResult(RemoteCommandAnswers.FromReason(AppCommandReason.UnknownVerb))
            Return Task.FromResult(BuildCommandsAnswer(parseResult.Parsed.Value("lang"),
                                                       RemoteCommandAnswers.ApplyElevationPolicy(accessOf, SingleInstanceProtocol.IsProcessElevated())))
        End Function

        Private Function BuildCommandsAnswer(langTag As String, accessOf As Func(Of String, String)) As RemoteControlAnswer
            Return RemoteVerbCatalogue.CommandsAnswer(
                _manifest, DeviceVerbs.CurrentRestartReturnToken(), langTag,
                AddressOf ExternalControlWords.TargetVerbTitle,
                AddressOf ExternalControlWords.TargetArgTitle,
                accessOf)
        End Function

        Public Function RunAsync(verb As String, argsJson As String, controller As RemoteControlControllerRef, ct As CancellationToken,
                                 Optional stillPermitted As Func(Of Boolean) = Nothing) As Task(Of RemoteControlAnswer) Implements IRemoteControlVerbRunner.RunAsync
            Return RunForEntryAsync(Nothing, verb, argsJson, controller, ct, stillPermitted)
        End Function

        Public Async Function RunForEntryAsync(entryId As String, verb As String, argsJson As String, controller As RemoteControlControllerRef, ct As CancellationToken,
                                               Optional stillPermitted As Func(Of Boolean) = Nothing) As Task(Of RemoteControlAnswer) Implements IRemoteControlEntryAwareRunner.RunForEntryAsync
            ct.ThrowIfCancellationRequested()
#If REMOTE_CONFORMANCE_BUILD Then
            Dim conformance As RemoteControlAnswer = Nothing
            If RemoteConformanceVerbs.TryAnswer(verb, conformance) Then Return conformance
#End If
            Select Case verb
                Case "commands", "version", "status", "show", "quit", "exchange status", "resource list"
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
            Dim words As New List(Of String)(verb.Split(New Char() {" "c}, StringSplitOptions.RemoveEmptyEntries))
            If Not RemoteCommandAnswers.TryArgWords(argsJson, _manifest.Find(verb), words) Then Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.BadArgument)
            Dim parseResult As AppCommandParseResult = AppCommandParser.Parse(_manifest, words, RemoteParseOptions)
            If parseResult.IsRefused Then Return RemoteCommandAnswers.FromReason(parseResult.Refusal.Reason)
            If Not parseResult.IsParsed Then Return RemoteCommandAnswers.FromReason(AppCommandReason.UnknownVerb)
            Dim parsed As AppParsedCommand = parseResult.Parsed

            Select Case verb
                Case "commands"
                    Return BuildCommandsAnswer(parsed.Value("lang"), Nothing)
                Case "version"
                    Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
                    data.Add("version", AppJsonValue.Text(Application.ProductVersion))
                    data.Add("cliVersion", AppJsonValue.Text(_manifest.CliVersion))
                    Return RemoteControlAnswer.Done(AppCommandsProtocol.ToJsonLine(data))
                Case Else
                    If DeviceVerbRows.IsDeviceVerb(verb) Then
                        Dim response As AppCommandResponse = Await DeviceVerbs.RunAsync(parsed, "remote", controller.DeviceName, ct, stillPermitted).ConfigureAwait(False)
                        Return RemoteCommandAnswers.FromResponse(response)
                    End If
            End Select

            If SingleInstanceProtocol.IsProcessElevated() Then Return RemoteCommandAnswers.FromReason(AppCommandReason.Elevation)
            If Not _window.IsHandleCreated OrElse _window.IsDisposed Then Return RemoteCommandAnswers.FromReason(AppCommandReason.NotRunning)
            Dim answer As AppCommandResponse = Await _window.InvokeAsync(Of AppCommandResponse)(Function() RunWindowVerb(parsed, entryId), ct).ConfigureAwait(False)
            Return RemoteCommandAnswers.FromResponse(answer)
        End Function

        Private Function RunWindowVerb(parsed As AppParsedCommand, entryId As String) As AppCommandResponse
            Dim request As New AppCommandRequest With {.SchemaVersion = AppCommandLines.SchemaVersion, .Command = parsed.Command.Name, .RequestId = "remote"}
            If _window.AppCommandBusy() Then Return AppCommandsProtocol.ReasonResponse(request.RequestId, AppCommandReason.Busy, String.Empty)
            If String.Equals(parsed.Command.Name, "exchange status", StringComparison.Ordinal) Then
                Return ViewerExchangeObserve.ExchangeStatusResponse(request.RequestId, running:=True, preferredEntryId:=entryId,
                                                                    receivingBroadcast:=_window.IsLiveBroadcastRunning())
            End If
            Dim closeAfter As Boolean
            Return _window.ExecuteAppCommand(request, parsed, closeAfter, Nothing)
        End Function

        Private Sub AfterAnswer(verb As String) Implements IRemoteControlAfterAnswer.AfterAnswer
            If DeviceVerbRows.IsDeviceVerb(verb) Then DeviceVerbs.AfterAnswer()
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
            KitWindows.EnsureApp()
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
