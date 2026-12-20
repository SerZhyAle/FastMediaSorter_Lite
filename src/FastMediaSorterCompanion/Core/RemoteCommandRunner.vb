#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion.AppCommands

' FMSWIN-0373 P5 (REMOTE-CONTROL 0.6 rules 6, 7, 10, 13). The Share Manager's verb runner: what a request from another device of the account
' does AFTER the decision core let it through (judge, ring, consent are ExchangeCommandTarget's).
'
'   * The first-slice verbs and the Windows `device *` verbs (FMSWIN-0625, REMOTE-CONTROL 0.11 rule 19): commands, version, status, show, quit, broadcast
'     open, the Share Manager's own normal verb `schedule open` (FMSWIN-0630, 0.12 rule 6) and the 17 device verbs. The catalogue the judge reads is built from the manifest ONCE (ShareManagerRemoteTable); a verb it does not list
'     never gets here, and the runner refuses anything outside its sets again. A device verb runs through the shared runner
'     (src\AppCommands\DeviceVerbs.vb) off the UI thread - a power verb waits out its countdown there - with the program's DeviceVerbHost bound by the
'     tray context (the notice surface and the power guard); the rest goes to the executor of TrayContext.AppCommands.vb.
'   * The SAME code as the local command line. `commands` and `version` answer as the one-shot client does; every other verb goes to the executor of
'     TrayContext.AppCommands.vb (ExecuteAppCommandAsync) through IRemoteCommandHost, which runs it on the UI thread. The arguments of the request are
'     turned into command-line words and parsed by the strict shared parser, so an option the verb does not have is bad-argument here too.
'   * A remote request is NOT subject to the setting "Allow commands from other programs" (APP-COMMANDS rule 13: that setting is about other programs on
'     this PC; the person's grant and consent are the remote rules), but it IS subject to busy (a question or a dialog is open) and an elevated
'     Share Manager refuses it (a remote controller is never elevated, rule 12).
'   * The answer is mapped to the pairs of APP-COMMANDS rule 11 (RemoteCommandAnswers) and carries only the members the manifest publishes in
'     returns[]: the data of the executor's reply, never its message (the local message is in the person's language and may hold a path).
'   * `quit` answers first and closes afterwards: IRemoteCommandHost.ScheduleQuit closes the program a moment AFTER the sealed answer has left.

''' <summary>The part of the Share Manager process the runner and the consent prompt need: the tray context in production, a fake in a test.</summary>
Friend Interface IRemoteCommandHost

    ''' <summary>Runs one parsed verb with the executor the local command line uses, on the UI thread. Answers busy at once when a question or a dialog is
    ''' open (unless the verb ignores busy), and never throws.</summary>
    Function ExecuteAsync(request As CommandRequest, parsed As ParsedCommand) As Task(Of CommandResponse)

    ''' <summary>True when this process runs elevated.</summary>
    Function IsElevated() As Boolean

    ''' <summary>Runs <paramref name="action"/> on the UI thread (posted; the caller does not wait).</summary>
    Sub PostToUi(action As Action)

    ''' <summary>Closes the program shortly after the answer of a remote quit has been sent.</summary>
    Sub ScheduleQuit()

End Interface

''' <summary>Optional direct host for remote <c>share add</c> (executes once approved without queueing a second confirmation).</summary>
Friend Interface IRemoteShareAddHost
    Function ExecuteShareAddAsync(request As CommandRequest, folder As String, publishThisFolder As Boolean, ct As CancellationToken) As Task(Of CommandResponse)
End Interface

''' <summary>The one registered host of this process (set by the tray context before the agent starts, cleared when it ends). A runner reads it at the
''' moment of a request, so the order of registration and of the agent's start does not matter.</summary>
Friend NotInheritable Class RemoteCommandHosts

    Private Sub New()
    End Sub

    Private Shared ReadOnly Gate As New Object()
    Private Shared _current As IRemoteCommandHost

    Friend Shared Function Current() As IRemoteCommandHost
        SyncLock Gate
            Return _current
        End SyncLock
    End Function

    Friend Shared Sub Register(host As IRemoteCommandHost)
        SyncLock Gate
            _current = host
        End SyncLock
    End Sub

    ''' <summary>Clears the registration only when it is still <paramref name="host"/>.</summary>
    Friend Shared Sub Unregister(host As IRemoteCommandHost)
        SyncLock Gate
            If Object.ReferenceEquals(_current, host) Then _current = Nothing
        End SyncLock
    End Sub

End Class

''' <summary>The manifest of this program and the catalogue of its remote verbs, built once.</summary>
Friend NotInheritable Class ShareManagerRemoteTable

    Private Sub New()
    End Sub

    Private Shared ReadOnly ManifestSource As New Lazy(Of CommandManifest)(Function() ShareManagerCommandTable.Build())
    Private Shared ReadOnly CatalogueSource As New Lazy(Of RemoteControlVerbCatalogue)(Function() RemoteVerbCatalogue.Build(ManifestSource.Value))

    Friend Shared ReadOnly Property Manifest As CommandManifest
        Get
            Return ManifestSource.Value
        End Get
    End Property

    Friend Shared ReadOnly Property Catalogue As RemoteControlVerbCatalogue
        Get
            Return CatalogueSource.Value
        End Get
    End Property

End Class

''' <summary>Runs the remote verbs of the Share Manager (see the header).</summary>
Friend NotInheritable Class RemoteCommandRunner
    Implements IRemoteControlVerbRunner
    Implements IRemoteControlAfterAnswer
    Implements IRemoteControlCommandsWithAccess
    Implements IRemoteControlPreValidator
    Implements IRemoteControlConsentAwareRunner

    ''' <summary>The remote verbs of the Share Manager (REMOTE-CONTROL 0.6/0.12/0.15): first slice, normal verbs, and
    ''' exchange/share/broadcast/schedule verbs; the Windows <c>device *</c> verbs are judged by <see cref="DeviceVerbRows.IsDeviceVerb"/>
    ''' beside this list.</summary>
    Friend Shared ReadOnly Verbs As String() = {
        "commands", "version", "status", "show", "quit",
        "broadcast open", "schedule open",
        "exchange status", "share list", "share add", "share remove",
        "broadcast list", "broadcast stop",
        "schedule list", "schedule add", "schedule remove", "schedule run", "schedule history",
        ShareManagerFileCli.SendVerb}

    Private ReadOnly _hostSource As Func(Of IRemoteCommandHost)
    Private ReadOnly _manifest As CommandManifest
    Private ReadOnly _protection As ProtectedFolders

    ''' <param name="hostSource">Where the host is read at the moment of a request (production: <see cref="RemoteCommandHosts.Current"/>).</param>
    ''' <param name="manifest">The program's manifest; Nothing takes <see cref="ShareManagerRemoteTable.Manifest"/> at the first request.</param>
    ''' <param name="protection">Optional protected-folder policy; Nothing uses <see cref="ProtectedFolders.ForThisMachine"/>.</param>
    Friend Sub New(hostSource As Func(Of IRemoteCommandHost), Optional manifest As CommandManifest = Nothing,
                   Optional protection As ProtectedFolders = Nothing)
        _hostSource = hostSource
        _manifest = manifest
        _protection = protection
    End Sub

    Public Function ValidateBeforeConsent(verb As String, argsJson As String) As RemoteControlAnswer Implements IRemoteControlPreValidator.ValidateBeforeConsent
        If String.Equals(verb, "share add", StringComparison.Ordinal) Then
            Return RemoteShareAdd.ValidateFolder(RemoteShareAdd.ExtractFolderArg(argsJson), _protection)
        End If
        ' FMSWIN-0914: a relative path would be read against this process's working folder, which the controller cannot know
        ' and the person asked could not judge.
        If String.Equals(verb, ShareManagerFileCli.SendVerb, StringComparison.Ordinal) AndAlso Not NamesFullPath(argsJson, "file") Then
            Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.BadArgument)
        End If
        Return Nothing
    End Function

    Private Shared Function NamesFullPath(argsJson As String, argName As String) As Boolean
        If String.IsNullOrWhiteSpace(argsJson) Then Return False
        Try
            Using doc As System.Text.Json.JsonDocument = System.Text.Json.JsonDocument.Parse(argsJson)
                If doc.RootElement.ValueKind <> System.Text.Json.JsonValueKind.Object Then Return False
                ' Every member of the name, not only the last one: each of them becomes a --file word.
                Dim found As Boolean = False
                For Each member As System.Text.Json.JsonProperty In doc.RootElement.EnumerateObject()
                    If Not String.Equals(member.Name, argName, StringComparison.OrdinalIgnoreCase) Then Continue For
                    If member.Value.ValueKind <> System.Text.Json.JsonValueKind.String OrElse
                       Not System.IO.Path.IsPathFullyQualified(member.Value.GetString()) Then Return False
                    found = True
                Next
                Return found
            End Using
        Catch ex As System.Text.Json.JsonException
            Return False
        End Try
    End Function

    Public Function RunCommandsAsync(argsJson As String, controller As RemoteControlControllerRef,
                                     accessOf As Func(Of String, String), ct As CancellationToken) As Task(Of RemoteControlAnswer) Implements IRemoteControlCommandsWithAccess.RunCommandsAsync
        ct.ThrowIfCancellationRequested()
        Dim manifest As CommandManifest = If(_manifest, ShareManagerRemoteTable.Manifest)
        Dim words As New List(Of String)({"commands"})
        If Not RemoteCommandAnswers.TryArgWords(argsJson, manifest.Find("commands"), words) Then
            Return Task.FromResult(RemoteControlAnswer.FromRefusal(RemoteControlRefusal.BadArgument))
        End If
        Dim parsed As ParsedCommand = Nothing
        Dim refusal As ParseRefusal = CommandLineParser.Parse(words, manifest, parsed)
        If refusal IsNot Nothing Then Return Task.FromResult(RemoteCommandAnswers.FromReason(refusal.Reason))
        Dim host As IRemoteCommandHost = If(_hostSource Is Nothing, Nothing, _hostSource.Invoke())
        Dim elevated As Boolean = host IsNot Nothing AndAlso host.IsElevated()
        Return Task.FromResult(BuildCommandsAnswer(manifest, parsed.Value("lang"), RemoteCommandAnswers.ApplyElevationPolicy(accessOf, elevated)))
    End Function

    Private Shared Function BuildCommandsAnswer(manifest As CommandManifest, langTag As String, accessOf As Func(Of String, String)) As RemoteControlAnswer
        Return RemoteVerbCatalogue.CommandsAnswer(
            manifest, DeviceVerbs.CurrentRestartReturnToken(), langTag,
            AddressOf ExternalControlWords.TargetVerbTitle,
            AddressOf ExternalControlWords.TargetArgTitle,
            accessOf)
    End Function

    Public Function RunAsync(verb As String, argsJson As String, controller As RemoteControlControllerRef, ct As CancellationToken,
                             Optional stillPermitted As Func(Of Boolean) = Nothing) As Task(Of RemoteControlAnswer) Implements IRemoteControlVerbRunner.RunAsync
        Return RunWithConsentAsync(verb, argsJson, controller, RemoteControlConsentOutcome.Allow, ct, stillPermitted)
    End Function

    Public Async Function RunWithConsentAsync(verb As String, argsJson As String, controller As RemoteControlControllerRef,
                                              consent As RemoteControlConsentOutcome, ct As CancellationToken,
                                              Optional stillPermitted As Func(Of Boolean) = Nothing) As Task(Of RemoteControlAnswer) Implements IRemoteControlConsentAwareRunner.RunWithConsentAsync
        ct.ThrowIfCancellationRequested()
#If REMOTE_CONFORMANCE_BUILD Then
        Dim conformance As RemoteControlAnswer = Nothing
        If RemoteConformanceVerbs.TryAnswer(verb, conformance) Then Return conformance
#End If
        If String.IsNullOrEmpty(verb) OrElse (Array.IndexOf(Verbs, verb) < 0 AndAlso Not DeviceVerbRows.IsDeviceVerb(verb)) Then Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.UnknownVerb)
        Dim manifest As CommandManifest = If(_manifest, ShareManagerRemoteTable.Manifest)
        Dim words As New List(Of String)(verb.Split(" "c))
        If Not RemoteCommandAnswers.TryArgWords(argsJson, manifest.Find(verb), words) Then Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.BadArgument)
        Dim parsed As ParsedCommand = Nothing
        Dim refusal As ParseRefusal = CommandLineParser.Parse(words, manifest, parsed)
        If refusal IsNot Nothing Then Return RemoteCommandAnswers.FromReason(refusal.Reason)

        Select Case parsed.Spec.Name
            Case "commands"
                Return BuildCommandsAnswer(manifest, parsed.Value("lang"), Nothing)
            Case "version"
                Dim data As New JsonObject()
                data.Add("version", System.Windows.Forms.Application.ProductVersion)
                data.Add("cliVersion", manifest.CliVersion)
                Return RemoteControlAnswer.Done(CommandJson.ToLine(data))
            Case Else
                ' FMSWIN-0625 (REMOTE-CONTROL 0.11 rule 19): a `device *` verb runs through the shared runner off the UI
                ' thread (a power verb waits out its rule 22 countdown there); the controller's name asks the power title.
                If DeviceVerbRows.IsDeviceVerb(parsed.Spec.Name) Then
                    If RemoteCommandAnswers.IsBlockedWhenElevated(parsed.Spec.Name) Then
                        Dim execHost As IRemoteCommandHost = If(_hostSource Is Nothing, Nothing, _hostSource.Invoke())
                        If execHost IsNot Nothing AndAlso execHost.IsElevated() Then
                            Return RemoteCommandAnswers.FromReason(CommandReasons.Elevation)
                        End If
                    End If
                    Dim deviceResponse As CommandResponse = Await DeviceVerbs.RunAsync(parsed, "remote", controller.DeviceName, ct, stillPermitted).ConfigureAwait(False)
                    Return RemoteCommandAnswers.FromResponse(deviceResponse)
                End If
        End Select

        ' The judge already refused what the catalogue does not offer; the runner asks again, as it does for the verb.
        For Each arg As CommandArg In parsed.Spec.Args
            If arg.LocalOnly AndAlso parsed.Has(arg.Name) Then Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.BadArgument)
        Next
        Dim preRefusal As RemoteControlAnswer = ValidateBeforeConsent(parsed.Spec.Name, argsJson)
        If preRefusal IsNot Nothing Then Return preRefusal

        Dim host As IRemoteCommandHost = If(_hostSource Is Nothing, Nothing, _hostSource.Invoke())
        If host Is Nothing Then Return RemoteCommandAnswers.FromReason(CommandReasons.NotRunning)
        If host.IsElevated() Then Return RemoteCommandAnswers.FromReason(CommandReasons.Elevation)
        Dim request As New CommandRequest With {.Command = parsed.Spec.Name, .RequestId = "remote", .WorkingDir = String.Empty}
        If String.Equals(parsed.Spec.Name, "share add", StringComparison.Ordinal) Then
            Dim shareHost As IRemoteShareAddHost = TryCast(host, IRemoteShareAddHost)
            If shareHost IsNot Nothing Then
                Dim folderArg As String = If(parsed.Positionals.Count > 0, parsed.Positionals(0), String.Empty)
                Dim shareResponse As CommandResponse = Await shareHost.ExecuteShareAddAsync(
                    request, folderArg, consent = RemoteControlConsentOutcome.AllowAndPublish, ct).ConfigureAwait(False)
                Return RemoteCommandAnswers.FromResponse(shareResponse)
            End If
        End If
        Dim response As CommandResponse = Await host.ExecuteAsync(request, parsed).ConfigureAwait(False)
        Return RemoteCommandAnswers.FromResponse(response)
    End Function

    Private Sub AfterAnswer(verb As String) Implements IRemoteControlAfterAnswer.AfterAnswer
        If DeviceVerbRows.IsDeviceVerb(verb) Then DeviceVerbs.AfterAnswer()
        If Not String.Equals(verb, "quit", StringComparison.Ordinal) OrElse _hostSource Is Nothing Then Return
        Dim host As IRemoteCommandHost = _hostSource.Invoke()
        If host IsNot Nothing Then host.ScheduleQuit()
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(RemoteCommandRunner)
    End Function

End Class
#End If
