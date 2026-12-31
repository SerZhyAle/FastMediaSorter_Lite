Option Strict On
Option Explicit On

Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.Globalization
Imports System.IO
Imports System.Text
Imports Sza.AppCommandsKit

' The APP-COMMANDS request-response profile (contract APP-COMMANDS 0.1, rules 1 to 20), as one pure
' library: no window, no registry access of its own (the one read is the account's TEMP, through Environment),
' no localization, no runtime-specific API. The viewer links it today;
' the Share Manager links the same file (ticket L0316) and supplies its own command table. Everything a
' person reads is produced by the caller from the reason tokens here, in the product's language.
Namespace AppCommands

    ''' <summary>The closed reason tokens of rule 12 and the status and exit each one carries.</summary>
    Friend Module CommandReasons
        ''' <summary>REMOTE-CONTROL 0.11 rule 22: a person at the device stopped a granted power action (FMSWIN-0625).</summary>
        Friend Const PowerCancelled As String = AppCommandsProtocol.PowerCancelledReason

        Friend ReadOnly All As String() = {
            AppCommandReason.UnknownVerb, AppCommandReason.BadArgument, AppCommandReason.TooLarge, AppCommandReason.Schema,
            AppCommandReason.SwitchOff, AppCommandReason.Elevation, AppCommandReason.Busy, AppCommandReason.NotRunning,
            AppCommandReason.TargetMissing, AppCommandReason.Timeout, AppCommandReason.Cancelled, AppCommandReason.[Error],
            AppCommandReason.NoSpace, AppCommandReason.IoError, AppCommandReason.Network, AppCommandReason.ResponseTooLarge,
            AppCommandReason.Exists, AppCommandReason.UntrustedCert, AppCommandReason.NeedsPerson}
    End Module

    ''' <summary>Where a request comes from (rule 7 <c>origin</c>). Informational only: a window message cannot prove
    ''' its sender (APP-COMMANDS 0.2 item T.1), so whatever the line says, a receiver reads every request as <c>cli</c>
    ''' and the setting of rule 13 never looks at it. There is no <c>sibling</c> origin: a message of the product's own
    ''' other program is a shipped spelling and is covered by item F (<c>legacy</c>).</summary>
    Friend Module CommandOrigin
        Friend Const Cli As String = "cli"
    End Module

    Friend Module CommandBounds
        ''' <summary>Rule 3: a whole request as UTF-8.</summary>
        Friend Const MaxRequestBytes As Integer = AppCommandBounds.MaxLineBytes
        ''' <summary>Item L: a whole response line as UTF-8, the same bound as a request.</summary>
        Friend Const MaxResponseBytes As Integer = AppCommandBounds.MaxLineBytes
        ''' <summary>Rule 3: one argument as UTF-8.</summary>
        Friend Const MaxArgumentBytes As Integer = AppCommandBounds.MaxArgumentBytes
        ''' <summary>Rule 8: the delivery bound.</summary>
        Friend Const DeliveryMs As Integer = 1000
        ''' <summary>Item Y.1: the window-message answer of a receiver whose window thread took a request after the delivery
        ''' bound: the command is not run and the sender reads no answer, never an older copy (0 and 1 keep their meaning).</summary>
        Friend Const LateAnswer As Integer = 2
        ''' <summary>Rule 8: completion when a verb states none, and the most any verb may state.</summary>
        Friend Const DefaultCompletionMs As Integer = AppManifestDefaults.DefaultTimeoutMs
        Friend Const MaxCompletionMs As Integer = AppManifestDefaults.MaxTimeoutMs
        ''' <summary>The least completion bound of a verb of cold start <c>start</c>: 0.4 item AC.3 makes one bound cover the
        ''' start of the program, the wait until it listens and the command.</summary>
        Friend Const ColdStartMs As Integer = 30000
        ''' <summary>The largest secret a <c>--secret-file</c> may hold.</summary>
        Friend Const MaxSecretBytes As Integer = 32 * 1024
    End Module

    ' ---------------------------------------------------------------------------------------------
    ' Files (rules 5, 9, 14)
    ' ---------------------------------------------------------------------------------------------

    Friend Module CommandFiles

        ' The reply folder, the reply path check and the whole-file write of an answer are the library's
        ' AppReplyFile (FMSWIN-1360); the names stay here so both programs keep one door to them.

        ''' <summary>The folder a second process makes its reply files in and a first instance writes them into: the
        ''' product's own folder under the ACCOUNT's temporary folder. Not under <c>Path.GetTempPath()</c>: a shell, a job
        ''' or an agent may start a process with a redirected TEMP, and two processes that disagree here never talk
        ''' (FMSWIN-1124).</summary>
        Friend Function ReplyDirectory(productFolder As String) As String
            Return AppReplyFile.GetReplyDirectory(productFolder)
        End Function

        ''' <summary>The temporary folder the signed-in account declares (HKCU\Environment), whatever this process was
        ''' started with.</summary>
        Friend Function AccountTempPath() As String
            Return AppReplyFile.GetAccountTempPath()
        End Function

        Friend Function ReplyPathFor(productFolder As String, requestId As String) As String
            Return AppReplyFile.GetReplyPath(productFolder, requestId)
        End Function

        ''' <summary>A request can never make the first instance write anywhere but the product's reply folder, under
        ''' the account's temporary folder or the receiver's own.</summary>
        Friend Function IsValidReplyPath(productFolder As String, request As AppCommandRequest) As Boolean
            Return AppReplyFile.IsValidReplyPath(productFolder, request)
        End Function

        ''' <summary>The same check for a line whose <c>requestId</c> cannot be trusted (item I.3).</summary>
        Friend Function IsValidReplyFile(productFolder As String, replyPath As String) As Boolean
            Return AppReplyFile.IsValidReplyFile(productFolder, replyPath)
        End Function

        ''' <summary>Writes one answer line and its LF, whole, into a reply file already checked. Throws
        ''' <see cref="IOException"/> naming the kind of failure, for the caller's log.</summary>
        Friend Sub WriteReplyLine(replyPath As String, line As String)
            Dim outcome As AppReplyFileWriteOutcome = AppReplyFile.TryWriteLine(replyPath, line)
            If outcome.Failed Then Throw New IOException("reply file not written: " & outcome.ErrorKind)
        End Sub

        ''' <summary>Rule 9: a file appears whole or not at all - written beside the target, then moved over it. A folder
        ''' the product owns (the reply folder) is created; a folder a caller named is not
        ''' (<paramref name="createFolder"/> False, CAPTURE-OUTPUT 0.8 section 5): it must exist, or this throws
        ''' <see cref="DirectoryNotFoundException"/> before anything is written.</summary>
        Friend Sub WriteWhole(target As String, bytes As Byte(), Optional createFolder As Boolean = True)
            Dim full As String = Path.GetFullPath(target)
            Dim folder As String = Path.GetDirectoryName(full)
            If Not String.IsNullOrEmpty(folder) Then
                If createFolder Then
                    Directory.CreateDirectory(folder)
                ElseIf Not Directory.Exists(folder) Then
                    Throw New DirectoryNotFoundException()
                End If
            End If
            Sza.AtomicFile.AtomicFile.WriteAllBytes(full, bytes)
        End Sub

        Friend Sub WriteWholeText(target As String, text As String)
            WriteWhole(target, New UTF8Encoding(False).GetBytes(text))
        End Sub

        ''' <summary>Rule 9: <c>--result</c> holds the response <c>data</c> as one JSON file (an empty object when
        ''' the verb returns nothing).</summary>
        Friend Sub WriteResult(target As String, data As AppJsonValue)
            WriteWholeText(target, AppCommandsProtocol.ToJsonIndented(If(data, AppJsonValue.NewObject())))
        End Sub

        ''' <summary>Rule 14: an <c>--out</c> target is written only where named, and an existing file is kept
        ''' unless <c>--overwrite</c> was given. Returns False (nothing written) when the file exists. The folder a
        ''' caller named is never created (CAPTURE-OUTPUT 0.8 section 5): a missing one throws
        ''' <see cref="DirectoryNotFoundException"/> and nothing is written.</summary>
        Friend Function TryWriteOut(target As String, bytes As Byte(), overwrite As Boolean) As Boolean
            If Not overwrite AndAlso File.Exists(target) Then Return False
            WriteWhole(target, bytes, False)
            Return True
        End Function

        ''' <summary>Rule 5: a secret comes from a file the caller names, UTF-8, one trailing line end dropped,
        ''' at most <see cref="CommandBounds.MaxSecretBytes"/>. False when it cannot be read whole.</summary>
        Friend Function TryReadSecret(path As String, ByRef secret As String) As Boolean
            secret = Nothing
            Try
                Dim info As New FileInfo(path)
                If Not info.Exists OrElse info.Length > CommandBounds.MaxSecretBytes Then Return False
                Dim text As String = New UTF8Encoding(False, True).GetString(File.ReadAllBytes(path))
                If text.Length > 0 AndAlso text(0) = ChrW(&HFEFF) Then text = text.Substring(1)
                If text.EndsWith(ControlChars.CrLf, StringComparison.Ordinal) Then
                    text = text.Substring(0, text.Length - 2)
                ElseIf text.EndsWith(ControlChars.Lf, StringComparison.Ordinal) Then
                    text = text.Substring(0, text.Length - 1)
                End If
                secret = text
                Return True
            Catch ex As IOException
                Return False
            Catch ex As UnauthorizedAccessException
                Return False
            Catch ex As ArgumentException
                ' DecoderFallbackException (not UTF-8) is an ArgumentException too.
                Return False
            Catch ex As NotSupportedException
                Return False
            End Try
        End Function

        ''' <summary>APP-COMMANDS 0.15 item AO.5: parses a secret already read into memory, bounded by
        ''' <see cref="CommandBounds.MaxSecretBytes"/>, stripping an optional leading BOM and at most one trailing LF or CRLF.</summary>
        Friend Function TryReadSecretFromText(raw As String, ByRef secret As String) As Boolean
            secret = Nothing
            If raw Is Nothing Then Return False
            Dim utf8 As New UTF8Encoding(False, True)
            If utf8.GetByteCount(raw) > CommandBounds.MaxSecretBytes Then Return False
            Dim text As String = raw
            If text.Length > 0 AndAlso text(0) = ChrW(&HFEFF) Then text = text.Substring(1)
            If text.EndsWith(ControlChars.CrLf, StringComparison.Ordinal) Then
                text = text.Substring(0, text.Length - 2)
            ElseIf text.EndsWith(ControlChars.Lf, StringComparison.Ordinal) Then
                text = text.Substring(0, text.Length - 1)
            End If
            secret = text
            Return True
        End Function

        ''' <summary>APP-COMMANDS 0.15 item AO.5: reads a UTF-8 secret once from redirected standard input (bounded to
        ''' <see cref="CommandBounds.MaxSecretBytes"/> bytes, single trailing LF/CRLF trimmed). Returns False when stdin is
        ''' not redirected, exceeds the bound, or is invalid UTF-8.</summary>
        Friend Function TryReadSecretFromStdin(ByRef secret As String, Optional reader As Func(Of TextReader) = Nothing) As Boolean
            secret = Nothing
            If reader IsNot Nothing Then
                Try
                    Dim textReader As TextReader = reader.Invoke()
                    If textReader Is Nothing Then Return False
                    Return TryReadSecretFromText(textReader.ReadToEnd(), secret)
                Catch ex As IOException
                    Return False
                Catch ex As ObjectDisposedException
                    Return False
                Catch ex As ArgumentException
                    Return False
                End Try
            End If
            Dim buffer(CommandBounds.MaxSecretBytes) As Byte
            Dim total As Integer = 0
            Try
                If Not Console.IsInputRedirected Then Return False
                Using input As Stream = Console.OpenStandardInput()
                    While total < buffer.Length
                        Dim read As Integer = input.Read(buffer, total, buffer.Length - total)
                        If read <= 0 Then Exit While
                        total += read
                    End While
                End Using
                If total > CommandBounds.MaxSecretBytes Then Return False
                Dim text As String = New UTF8Encoding(False, True).GetString(buffer, 0, total)
                Return TryReadSecretFromText(text, secret)
            Catch ex As IOException
                Return False
            Catch ex As InvalidOperationException
                Return False
            Catch ex As ArgumentException
                Return False
            Catch ex As NotSupportedException
                Return False
            Finally
                Array.Clear(buffer, 0, buffer.Length)
            End Try
        End Function
    End Module

    ' ---------------------------------------------------------------------------------------------
    ' docs/CLI.md (rule 20)
    ' ---------------------------------------------------------------------------------------------

    Friend Module CommandDocs

        ''' <summary>docs/CLI.md, rendered from the manifest and nothing else. <paramref name="settingLabel"/> is
        ''' the English text of the setting of rule 13, as the Settings window shows it. <paramref name="replyFolder"/>
        ''' is the one folder under the temporary folder a reply path may name (item Y.2).</summary>
        Friend Function ToMarkdown(manifest As AppCommandManifest, settingLabel As String, settingPlace As String,
                                   replyFolder As String) As String
            Return Render(manifest, settingLabel, settingPlace, replyFolder, 0, String.Empty)
        End Function

        ''' <summary>The same document as a section of a larger one (docs/CLI.md holds one per program): every heading
        ''' one level lower and every command anchored under <paramref name="anchorPrefix"/>, so two programs' verbs
        ''' of one name never share an anchor. The text of the first program's document is unchanged by this.</summary>
        Friend Function ToMarkdownSection(manifest As AppCommandManifest, settingLabel As String, settingPlace As String,
                                          replyFolder As String, anchorPrefix As String) As String
            Return Render(manifest, settingLabel, settingPlace, replyFolder, 1, anchorPrefix)
        End Function

        Private Function Render(manifest As AppCommandManifest, settingLabel As String, settingPlace As String,
                                replyFolder As String, extraLevel As Integer, anchorPrefix As String) As String
            Dim lf As String = ControlChars.Lf
            Dim sb As New StringBuilder()
            Dim h1 As String = New String("#"c, 1 + extraLevel)
            Dim h2 As String = New String("#"c, 2 + extraLevel)
            sb.Append(h1).Append(" Command line of ").Append(manifest.Exe).Append(lf).Append(lf)
            sb.Append("<!-- Generated from the command table in code (scripts/Build-CliDocs.ps1); never edit by hand. -->").Append(lf).Append(lf)
            sb.Append(manifest.Product).Append(", command set ").Append(manifest.CliVersion)
            sb.Append(", contract `APP-COMMANDS` 0.1. The same list in machine form is `docs/cli-commands.json` and the output of `")
            sb.Append(manifest.Exe).Append(" commands --json`.").Append(lf).Append(lf)
            sb.Append("A command is handed to the copy that is already running; that copy does the work and answers, and the program you started exits with the answer's code. ")
            sb.Append("The program is a window program: from `cmd` use `start /wait`, from PowerShell `Start-Process -Wait -PassThru`, and read the exit code. ")
            sb.Append("Text is printed to the console the program was started from; `--json` prints the response line itself, and `--result <path>` writes the returned data to a file. ")
            sb.Append("When standard output is redirected to a pipe or file, the program writes UTF-8 (no BOM); in PowerShell on a Windows OEM console (such as cp866), set `[Console]::OutputEncoding = [System.Text.Encoding]::UTF8` before piping.").Append(lf).Append(lf)
            sb.Append("The running copy writes its answer file into one folder only, `%TEMP%\").Append(replyFolder)
            sb.Append("` of your account (a `TEMP` redirected in your shell does not move it; the running copy's own `%TEMP%` is accepted too): a request that names a reply path anywhere else is not run, nothing is written for it, and the program notes it in its log.").Append(lf).Append(lf)

            ' Item D: developer verbs are listed apart from the ones a person is offered.
            Dim offered As New List(Of AppManifestCommand)()
            Dim forDeveloper As New List(Of AppManifestCommand)()
            For Each c As AppManifestCommand In manifest.Commands
                If c.IsForDeveloper Then
                    forDeveloper.Add(c)
                Else
                    offered.Add(c)
                End If
            Next

            sb.Append(h2).Append(" Commands").Append(lf).Append(lf)
            AppendCommandTable(sb, offered, anchorPrefix)

            sb.Append(h2).Append(" Exit codes").Append(lf).Append(lf)
            sb.Append("| Code | Meaning |").Append(lf).Append("| --- | --- |").Append(lf)
            sb.Append("| 0 | done |").Append(lf)
            sb.Append("| 1 | the command ran and the operation failed |").Append(lf)
            sb.Append("| 2 | not proven: no answer inside the bound, or the running copy is older and must be restarted |").Append(lf)
            sb.Append("| 10 | usage: unknown command, unknown option, bad value, request too large |").Append(lf)
            sb.Append("| 11 | not ready: nothing running, or busy with an open window |").Append(lf)
            sb.Append("| 12 | permission: the setting below is off, or the running copy is elevated and the caller is not |").Append(lf)
            If UsesExit(manifest, AppExitCode.Resources) Then
                sb.Append("| 13 | resources: too large, or no room |").Append(lf)
            End If
            If UsesExit(manifest, AppExitCode.Network) Then
                sb.Append("| 15 | network: the server did not answer |").Append(lf)
            End If
            sb.Append("| 16 | stopped by the person |").Append(lf).Append(lf)

            sb.Append(h2).Append(" Risk classes and the setting").Append(lf).Append(lf)
            sb.Append("A `safe` command is always accepted. A command of any other class (`reads-user-data`, `writes-user-data`, `leaves-machine`) ")
            sb.Append("is refused with exit 12 while the setting **").Append(settingLabel).Append("** (").Append(settingPlace)
            sb.Append(") is off. It is off until the person turns it on, there or with the Share Manager's command `setup allow-commands on --yes` typed on this computer; no other device can change it. ")
            sb.Append("A command marked `forward: never` runs in the started process with the caller's own rights and reaches nothing a running copy holds, so this setting does not hold it (contract `APP-COMMANDS` item C.4).").Append(lf).Append(lf)

            Dim anyRemote As Boolean = False
            For Each c As AppManifestCommand In manifest.Commands
                If c.Remote IsNot Nothing Then anyRemote = True
            Next
            If anyRemote Then
                sb.Append(h2).Append(" Remote commands").Append(lf).Append(lf)
                sb.Append("A command marked **Remote** may also be asked from another device of the same exchange account, but only while the person has turned on ")
                sb.Append("listening in this program's own window, and only by a device the person ticked there (contract `REMOTE-CONTROL`). ")
                sb.Append("`confirm: grant` lets the grants and the consent chosen there decide; `confirm: device` asks the person on this machine for every request. ")
                sb.Append("The setting above never applies to a remote request, and no remote request changes it. ")
                sb.Append("A remote request names the command and one member of `args` per option; the options `--json` and `--result` belong to a console and a file, so a remote request has neither, and the remote answer to `commands` lists only the Remote commands.").Append(lf).Append(lf)
            End If

            For Each c As AppManifestCommand In offered
                AppendCommand(sb, c, h2, anchorPrefix)
            Next

            If forDeveloper.Count > 0 Then
                sb.Append(h2).Append(" Developer commands").Append(lf).Append(lf)
                sb.Append("These are for whoever builds the data the product reads. The program you start does the work itself and hands nothing to a running copy, ")
                sb.Append("so the setting above does not hold them. The readable list shows them with `commands --developer`; `commands --json` always carries them.").Append(lf).Append(lf)
                AppendCommandTable(sb, forDeveloper, anchorPrefix)
                For Each c As AppManifestCommand In forDeveloper
                    AppendCommand(sb, c, h2 & "#", anchorPrefix)
                Next
            End If
            Return sb.ToString().TrimEnd(ControlChars.Lf) & lf
        End Function

        Private Sub AppendCommandTable(sb As StringBuilder, commands As List(Of AppManifestCommand), anchorPrefix As String)
            Dim lf As String = ControlChars.Lf
            sb.Append("| Command | What it does | Risk | With nothing running | Bound |").Append(lf)
            sb.Append("| --- | --- | --- | --- | --- |").Append(lf)
            For Each c As AppManifestCommand In commands
                sb.Append("| [`").Append(c.Name).Append("`](#").Append(anchorPrefix).Append(c.Name.Replace(" "c, "-"c)).Append(") | ").Append(Cell(c.Summary)).Append(" | `")
                sb.Append(c.Risk).Append("` | ").Append(ColdStartText(c.ColdStart)).Append(" | ")
                sb.Append(c.EffectiveTimeoutMs.ToString(CultureInfo.InvariantCulture)).Append(" ms |").Append(lf)
            Next
            sb.Append(lf)
        End Sub

        Private Sub AppendCommand(sb As StringBuilder, c As AppManifestCommand, heading As String, anchorPrefix As String)
            Dim lf As String = ControlChars.Lf
            If anchorPrefix.Length > 0 Then
                sb.Append("<a id=""").Append(anchorPrefix).Append(c.Name.Replace(" "c, "-"c)).Append("""></a>").Append(lf).Append(lf)
            End If
            sb.Append(heading).Append(" ").Append(c.Name).Append(lf).Append(lf)
            sb.Append(c.Summary).Append(lf).Append(lf)
            sb.Append("```").Append(lf).Append(c.Synopsis).Append(lf).Append("```").Append(lf).Append(lf)
            sb.Append("- Risk: `").Append(c.Risk).Append("`; with nothing running: ").Append(ColdStartText(c.ColdStart))
            If c.IsNeverForwarded Then
                sb.Append("; forward: `never` (")
                sb.Append(If(String.Equals(c.Risk, AppCommandRisk.Safe, StringComparison.Ordinal),
                             "runs in the started process",
                             "runs in the started process; not held by the setting above"))
                sb.Append(")")
            End If
            sb.Append("; answer: `").Append(c.Wait).Append("` within ").Append(c.EffectiveTimeoutMs.ToString(CultureInfo.InvariantCulture)).Append(" ms")
            sb.Append("; idempotent: ").Append(If(c.Idempotent, "yes", "no")).Append("; since ").Append(c.Since).Append(".").Append(lf)
            If c.Remote IsNot Nothing Then
                sb.Append("- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `").Append(c.Remote.Confirm).Append("`")
                If Not String.IsNullOrEmpty(c.Remote.Since) Then sb.Append("; since ").Append(c.Remote.Since)
                sb.Append(".").Append(lf)
            End If
            If c.Aliases.Count > 0 Then
                Dim shown As New List(Of String)()
                For Each a As AppManifestAlias In c.Aliases
                    Dim spelling As String = If(a.Spelling, String.Empty)
                    shown.Add(If(spelling.Length = 0, "(no arguments)", "`" & spelling & "`"))
                Next
                sb.Append("- Also reached by: ").Append(String.Join(", ", shown.ToArray())).Append(".").Append(lf)
            End If
            If c.Args.Count > 0 Then
                sb.Append(lf).Append("| Option | Kind | Required | Meaning |").Append(lf).Append("| --- | --- | --- | --- |").Append(lf)
                For Each a As AppManifestArg In c.Args
                    sb.Append("| `").Append(If(a.Positional, "<" & a.Name & ">", "--" & a.Name)).Append("` | ").Append(a.Kind)
                    If a.Sensitive Then sb.Append(", sensitive")
                    sb.Append(" | ").Append(If(a.Required, "yes", "no")).Append(" | ").Append(Cell(a.Description)).Append(" |").Append(lf)
                Next
                For Each g As IReadOnlyList(Of String) In c.OneOf
                    Dim names As New List(Of String)()
                    For Each n As String In g
                        names.Add("`" & ArgLabel(c, n) & "`")
                    Next
                    sb.Append(lf).Append("Exactly one of ").Append(String.Join(", ", names)).Append(" is given.").Append(lf)
                Next
            End If
            If c.Returns.Count > 0 Then
                sb.Append(lf).Append("| Returned | Kind | Meaning |").Append(lf).Append("| --- | --- | --- |").Append(lf)
                For Each r As AppManifestReturn In c.Returns
                    sb.Append("| `").Append(r.Name).Append("` | ").Append(r.Kind).Append(" | ").Append(Cell(r.Description)).Append(" |").Append(lf)
                Next
            End If
            sb.Append(lf).Append("| Exit | Meaning |").Append(lf).Append("| --- | --- |").Append(lf)
            For Each e As AppManifestExitCode In c.ExitCodes
                sb.Append("| ").Append(e.Code.ToString(CultureInfo.InvariantCulture)).Append(" | ").Append(Cell(e.Meaning)).Append(" |").Append(lf)
            Next
            For Each x As AppManifestExample In c.Examples
                sb.Append(lf).Append("```").Append(If(x.Shell = "powershell", "powershell", "bat")).Append(lf).Append(x.Line).Append(lf).Append("```").Append(lf)
                sb.Append(lf).Append("Expect: ").Append(x.Expect).Append(".").Append(lf)
            Next
            sb.Append(lf)
        End Sub

        Private Function UsesExit(manifest As AppCommandManifest, code As Integer) As Boolean
            For Each c As AppManifestCommand In manifest.Commands
                For Each e As AppManifestExitCode In c.ExitCodes
                    If e.Code = code Then Return True
                Next
            Next
            Return False
        End Function

        Private Function Cell(text As String) As String
            Return If(text, String.Empty).Replace("|", "\|")
        End Function

        Private Function ArgLabel(c As AppManifestCommand, name As String) As String
            For Each a As AppManifestArg In c.Args
                If String.Equals(a.Name, name, StringComparison.Ordinal) Then Return If(a.Positional, "<" & a.Name & ">", "--" & a.Name)
            Next
            Return name
        End Function

        Private Function ColdStartText(coldStart As String) As String
            Select Case coldStart
                Case "start" : Return "starts the program"
                Case "oneshot" : Return "answers by itself, starts no window"
                Case "refuse" : Return "exit 11, not running"
                Case Else : Return coldStart
            End Select
        End Function
    End Module

End Namespace
