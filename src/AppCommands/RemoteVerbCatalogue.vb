#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports Sza.AppCommandsKit

' REMOTE-CONTROL 0.6 rules 6, 7 and 13 (ticket FMSWIN-0373 P6): the bridge from a program's APP-COMMANDS table to what a target
' may be asked from another device of the account.
'
'   Build(manifest)          the IRemoteControlVerbCatalogue the judge reads: class, confirm and option names of every entry that
'                            carries the member remote - and nothing for any other verb (rule 13: a verb that is in the manifest
'                            but not remote is unknown-verb, exactly like a verb that is in no manifest, so a controller cannot
'                            list hidden verbs).
'   CommandsAnswer(manifest) the answer to a REMOTE "commands" request (rule 7: the base verb answered remotely lists only the
'                            entries that carry remote): the object "commands --json" prints, with commands[] cut to the same
'                            entries the catalogue admits - one filter, so what is listed is exactly what TryGet answers.
'
' The filter is fail-closed. An entry that carries remote is admitted only when its remote.confirm is grant or device, its risk is a
' class of APP-COMMANDS rule 13, it is not interactive with no answer a controller can read, it takes no credential
' (a sensitive argument), and its name is declared once. Anything else is left out of BOTH outputs and named by Violations, which
' the tests hold empty for the shipping tables (rule 7: never remote for a verb that takes a credential or is interactive with no
' readable answer; R12). A setting of rule 13, the switch of rule 8 and a grant of rule 9 are changed by no verb of the shipping
' tables at all, so no entry can name them; the test of the first slice pins the exact set of remote verbs.
'
' Two arguments are never part of a remote request. --json chooses how the LOCAL process prints its line, and --result names a file
' on THIS machine that the local process writes the answer to: a controller must not be able to make a target write a file at a path
' it names (rule 6), and the answer already travels as data. They are left out of the catalogue's option names (a remote args
' member that names one is bad-argument, R5) and out of the entries the remote "commands" answer lists, so what a controller is
' offered is what the judge accepts. REMOTE-CONTROL 0.12 (FMSWIN-0630) adds --target-file to that set: it names a file of the
' TARGET that the target reads to build its own argument, which gives a controller nothing the direct value does not - the rule 6
' path-as-data case is `open`'s `target`, admitted by its explicit RemoteData marker, never by weakening the credential filter.
'
' Pure: no window, no registry, no file. A binding builds the catalogue ONCE per program (the table is immutable) and hands it to
' RemoteControlJudge; this file knows neither program's table, so it links into the Share Manager, which does not compile the
' viewer's table.

Namespace AppCommands

    Friend Module RemoteVerbCatalogue

        ''' <summary>The options of the local command line that no remote request carries (see the header).</summary>
        Friend ReadOnly LocalOnlyArgs As String() = {"json", "result", "stop-jobs", "path", "developer", "target-file"}

        ''' <summary>False for the options that stay on the local command line: <c>json</c>, <c>result</c> and <c>developer</c>
        ''' shape or redirect the local process's output, <c>stop-jobs</c> ends running file operations (rule 7: work with data loss is never asked for
        ''' under a grant - a remote quit answers busy while they run, which is the clean quit rule 10 wants), <c>path</c>
        ''' names a location on this machine (rule 6: the controller never names a path of the target), and <c>target-file</c>
        ''' names a file of the target the target reads to build its own argument (0.12, FMSWIN-0630).</summary>
        Friend Function IsRemoteArg(argName As String) As Boolean
            If String.IsNullOrEmpty(argName) Then Return False
            For Each local As String In LocalOnlyArgs
                If String.Equals(local, argName, StringComparison.Ordinal) Then Return False
            Next
            Return True
        End Function

        ''' <summary>The entries of the manifest that carry <c>remote</c> and pass the fail-closed filter, in manifest order.</summary>
        Friend Function RemoteEntries(manifest As AppCommandManifest) As List(Of AppManifestCommand)
            Dim admitted As New List(Of AppManifestCommand)()
            Scan(manifest, admitted, Nothing, Nothing)
            Return admitted
        End Function

        ''' <summary>One line per entry that carries <c>remote</c> and was left out, with the reason; empty when every remote entry is
        ''' admitted. A verb without <c>remote</c> is not a violation, it is simply not remote.</summary>
        Friend Function Violations(manifest As AppCommandManifest) As List(Of String)
            Dim problems As New List(Of String)()
            Scan(manifest, Nothing, Nothing, problems)
            Return problems
        End Function

        ''' <summary>The catalogue the decision core reads: one <see cref="RemoteControlVerbInfo"/> per admitted entry, with its
        ''' risk, its confirm and the names of all its args (an args member outside that set is bad-argument, rule R5).</summary>
        Friend Function Build(manifest As AppCommandManifest) As RemoteControlVerbCatalogue
            Dim infos As New List(Of RemoteControlVerbInfo)()
            Scan(manifest, Nothing, infos, Nothing)
            Return New RemoteControlVerbCatalogue(infos)
        End Function

        ''' <summary>The manifest as a controller may see it: the same product, exe and cliVersion, and only the admitted entries.
        ''' When <paramref name="restartReturns"/> is a known REMOTE-CONTROL 0.17 return token, the copied <c>device restart</c>
        ''' entry gains <c>remote.returns</c> without mutating the source manifest or top-level <c>returns[]</c>.
        ''' REMOTE-CONTROL 0.20 rule 7 optionally attaches localized <c>remote.title</c>, argument <c>title</c>, and live
        ''' per-controller <c>remote.access</c>.</summary>
        Friend Function RemoteManifest(manifest As AppCommandManifest,
                                       Optional restartReturns As String = Nothing,
                                       Optional langTag As String = Nothing,
                                       Optional titleOf As Func(Of String, String, String) = Nothing,
                                       Optional argTitleOf As Func(Of String, String, String, String) = Nothing,
                                       Optional accessOf As Func(Of String, String) = Nothing) As AppCommandManifest
            Dim view As New AppCommandManifest()
            If manifest IsNot Nothing Then
                view.SchemaVersion = manifest.SchemaVersion
                view.Product = manifest.Product
                view.Exe = manifest.Exe
                view.CliVersion = manifest.CliVersion
                For Each spec As AppManifestCommand In RemoteEntries(manifest)
                    Dim copy As AppManifestCommand = RemoteEntry(spec, langTag, argTitleOf)
                    If copy.Remote IsNot Nothing Then
                        Dim returnsVal As String = copy.Remote.Returns
                        If String.Equals(spec.Name, "device restart", StringComparison.Ordinal) AndAlso
                           DeviceRestartReturn.IsKnown(restartReturns) Then
                            returnsVal = restartReturns
                        End If
                        Dim titleVal As String = If(titleOf Is Nothing, copy.Remote.Title, TrimTitle(titleOf.Invoke(spec.Name, langTag), 40))
                        Dim accessVal As String = NormalizeAccessToken(If(accessOf Is Nothing, copy.Remote.Access, accessOf.Invoke(spec.Name)))
                        copy.Remote = New AppManifestRemote With {
                            .Confirm = copy.Remote.Confirm,
                            .Since = copy.Remote.Since,
                            .Returns = returnsVal,
                            .Title = titleVal,
                            .Access = accessVal,
                            .Extra = copy.Remote.Extra
                        }
                    End If
                    view.Commands.Add(copy)
                Next
            End If
            Return view
        End Function

        Private Function TrimTitle(value As String, maxLen As Integer) As String
            If String.IsNullOrWhiteSpace(value) Then Return Nothing
            Dim trimmed As String = value.Trim()
            If trimmed.Length <= maxLen Then Return trimmed
            Return trimmed.Substring(0, maxLen).TrimEnd()
        End Function

        Private Function NormalizeAccessToken(token As String) As String
            Select Case token
                Case "no-access", "ask", "always" : Return token
                Case Else : Return Nothing
            End Select
        End Function

        ''' <summary>One admitted entry as a controller sees it: every member of the manifest entry, with the local-only options
        ''' removed from args[], from oneOf[] and from the synopsis. The entry in the table is not changed.</summary>
        Friend Function RemoteEntry(spec As AppManifestCommand,
                                    Optional langTag As String = Nothing,
                                    Optional argTitleOf As Func(Of String, String, String, String) = Nothing) As AppManifestCommand
            Dim copy As New AppManifestCommand With {
                .Name = spec.Name, .Forward = spec.Forward, .Audience = spec.Audience, .DefaultFor = spec.DefaultFor, .Summary = spec.Summary,
                .Synopsis = LocalOptionTokens.Replace(If(spec.Synopsis, String.Empty), String.Empty),
                .Risk = spec.Risk, .ColdStart = spec.ColdStart, .Wait = spec.Wait, .TimeoutMs = spec.TimeoutMs,
                .Interactive = spec.Interactive, .Idempotent = spec.Idempotent, .Since = spec.Since,
                .Remote = If(spec.Remote Is Nothing, Nothing, New AppManifestRemote With {
                    .Confirm = spec.Remote.Confirm,
                    .Since = spec.Remote.Since,
                    .Returns = spec.Remote.Returns,
                    .Title = spec.Remote.Title,
                    .Access = spec.Remote.Access,
                    .Extra = spec.Remote.Extra
                })}
            copy.Synopsis = System.Text.RegularExpressions.Regex.Replace(copy.Synopsis,
                "\s*\|\s*--(target-file|file)\s+<path>(\.\.)?", String.Empty)
            copy.Aliases.AddRange(spec.Aliases)
            For Each arg As AppManifestArg In spec.Args
                If AppCommandsProtocol.IsLocalOnly(arg) Then
                    copy.Synopsis = System.Text.RegularExpressions.Regex.Replace(copy.Synopsis,
                        "\s*\[--" & System.Text.RegularExpressions.Regex.Escape(arg.Name) & "(\s+<[^>]*>)?\]", String.Empty)
                ElseIf IsRemoteArg(arg.Name) Then
                    Dim argTitle As String = If(argTitleOf Is Nothing, Nothing, TrimTitle(argTitleOf.Invoke(spec.Name, arg.Name, langTag), 40))
                    If String.IsNullOrEmpty(argTitle) Then
                        copy.Args.Add(arg)
                    Else
                        Dim argCopy As New AppManifestArg With {
                            .Name = arg.Name,
                            .Kind = arg.Kind,
                            .Required = arg.Required,
                            .DefaultValue = arg.DefaultValue,
                            .Values = If(arg.Values Is Nothing, New List(Of String)(), New List(Of String)(arg.Values)),
                            .Aliases = If(arg.Aliases Is Nothing, New List(Of String)(), New List(Of String)(arg.Aliases)),
                            .Positional = arg.Positional,
                            .Sensitive = arg.Sensitive,
                            .RemoteData = arg.RemoteData,
                            .Title = argTitle,
                            .Description = arg.Description
                        }
                        AppCommandsProtocol.SetArrayItemsKind(argCopy, arg.ItemsKind)
                        AppCommandsProtocol.MarkLocalOnly(argCopy, AppCommandsProtocol.IsLocalOnly(arg))
                        copy.Args.Add(argCopy)
                    End If
                End If
            Next
            For Each oneGroup As IReadOnlyList(Of String) In spec.OneOf
                Dim kept As New List(Of String)()
                For Each argName As String In oneGroup
                    Dim localOnly As Boolean = False
                    For Each arg As AppManifestArg In spec.Args
                        If String.Equals(arg.Name, argName, StringComparison.Ordinal) Then
                            localOnly = AppCommandsProtocol.IsLocalOnly(arg)
                            Exit For
                        End If
                    Next
                    If IsRemoteArg(argName) AndAlso Not localOnly Then kept.Add(argName)
                Next
                If kept.Count > 0 Then copy.OneOf.Add(kept)
            Next
            copy.Returns.AddRange(spec.Returns)
            copy.ExitCodes.AddRange(spec.ExitCodes)
            copy.Examples.AddRange(spec.Examples)
            Return copy
        End Function

        Private ReadOnly LocalOptionTokens As New System.Text.RegularExpressions.Regex("\s*\[--(json|result|stop-jobs|path|developer|target-file|file|start-file)(\s+<[^>]*>)?\]", System.Text.RegularExpressions.RegexOptions.CultureInvariant)

        ''' <summary>The compact JSON text of <see cref="RemoteManifest"/>: the data member of the answer to a remote
        ''' <c>commands</c> request.</summary>
        Friend Function CommandsDataJson(manifest As AppCommandManifest,
                                         Optional restartReturns As String = Nothing,
                                         Optional langTag As String = Nothing,
                                         Optional titleOf As Func(Of String, String, String) = Nothing,
                                         Optional argTitleOf As Func(Of String, String, String, String) = Nothing,
                                         Optional accessOf As Func(Of String, String) = Nothing) As String
            Return AppCommandsProtocol.ToJsonLine(
                RemoteManifest(manifest, restartReturns, langTag, titleOf, argTitleOf, accessOf).ToJsonValue(AppManifestWriteOptions.Default))
        End Function

        ''' <summary>The answer to a remote <c>commands</c> request: status done, exit 0, and the remote view of the manifest as data
        ''' (REMOTE-CONTROL 0.6 rule 7; case R4 and R13: no verb that is not remote, and no test verb of a shipping build).</summary>
        Friend Function CommandsAnswer(manifest As AppCommandManifest,
                                       Optional restartReturns As String = Nothing,
                                       Optional langTag As String = Nothing,
                                       Optional titleOf As Func(Of String, String, String) = Nothing,
                                       Optional argTitleOf As Func(Of String, String, String, String) = Nothing,
                                       Optional accessOf As Func(Of String, String) = Nothing) As RemoteControlAnswer
            Return RemoteControlAnswer.Done(CommandsDataJson(manifest, restartReturns, langTag, titleOf, argTitleOf, accessOf))
        End Function

        Private Sub Scan(manifest As AppCommandManifest, admitted As List(Of AppManifestCommand), infos As List(Of RemoteControlVerbInfo), problems As List(Of String))
            If manifest Is Nothing Then Return
            Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
            For Each spec As AppManifestCommand In manifest.Commands
                If spec Is Nothing OrElse spec.Remote Is Nothing Then Continue For
                Dim name As String = If(spec.Name, String.Empty)
                Dim info As RemoteControlVerbInfo = Nothing
                Dim problem As String = Nothing
                If Not seen.Add(name) Then
                    problem = name & ": declared twice"
                Else
                    TryAdmit(spec, name, info, problem)
                End If
                If problem IsNot Nothing Then
                    If problems IsNot Nothing Then problems.Add(problem)
                    Continue For
                End If
                If admitted IsNot Nothing Then admitted.Add(spec)
                If infos IsNot Nothing Then infos.Add(info)
            Next
        End Sub

        Private Function TryAdmit(spec As AppManifestCommand, name As String, ByRef info As RemoteControlVerbInfo, ByRef problem As String) As Boolean
            info = Nothing
            problem = Nothing
            If String.IsNullOrWhiteSpace(name) Then
                problem = "(unnamed): a remote entry has no name"
                Return False
            End If
            Dim confirm As RemoteControlConfirm
            Select Case spec.Remote.Confirm
                Case AppManifestRemote.ConfirmGrant
                    confirm = RemoteControlConfirm.Grant
                Case AppManifestRemote.ConfirmDevice
                    confirm = RemoteControlConfirm.Device
                Case Else
                    problem = name & ": remote.confirm '" & If(spec.Remote.Confirm, String.Empty) & "' is neither grant nor device (rule 7)"
                    Return False
            End Select
            Dim risk As RemoteControlRisk
            If Not RemoteControlRisks.TryParse(spec.Risk, risk) Then
                problem = name & ": risk '" & If(spec.Risk, String.Empty) & "' is not a class of APP-COMMANDS rule 13"
                Return False
            End If
            If spec.Interactive AndAlso spec.Returns.Count = 0 Then
                problem = name & ": interactive with no answer a controller can read is never remote (rule 7)"
                Return False
            End If
            Dim argNames As New List(Of String)()
            For Each arg As AppManifestArg In spec.Args
                If arg Is Nothing Then Continue For
                If arg.Sensitive AndAlso Not arg.RemoteData Then
                    problem = name & ": takes a credential (--" & If(arg.Name, String.Empty) & ") and is never remote (rule 7)"
                    Return False
                End If
                ' 0.12 rule 6: a Sensitive argument that carries the explicit RemoteData marker (`open`'s target) is the
                ' path-as-data case - the one credential-shaped argument a remote request may carry.
                If Not AppCommandsProtocol.IsLocalOnly(arg) AndAlso IsRemoteArg(arg.Name) Then argNames.Add(arg.Name)
            Next
            info = New RemoteControlVerbInfo(name, risk, confirm, argNames)
            Return True
        End Function

    End Module

End Namespace
#End If
