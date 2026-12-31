Option Strict On
Option Explicit On

Imports System.Collections.Generic
Imports Sza.AppCommandsKit

' The Share Manager's command table (APP-COMMANDS rules 17, 18 and 20): the ONE place its verbs are
' declared. docs/cli-commands.share-manager.json, the Share Manager section of docs/CLI.md
' (scripts/Build-CliDocs.ps1) and the output of "commands --json" are all rendered from Build();
' AppCommandsDocsTests fails when a document disagrees with it. Pure - linked into Lite.Tests and
' compiled by the generator on its own, never reading a window or the registry.
'
' Ticket L0316. Every spelling the Share Manager shipped before this table stays an alias of one
' verb and keeps its old transport and behaviour (rule 2); LegacyForm in the program names which verb
' each alias reaches, and this table lists them so the documents say so.
Namespace AppCommands

    Friend Module ShareManagerCommandTable

        Friend Const ExeName As String = "FastMediaSorterCompanion.exe"
        ''' <summary>The Share Manager has no winget package of its own; its frozen install identity extends the package it ships in (SIBLING-INVOCATION rule 1).</summary>
        Friend Const ProductId As String = "SerZhyAle.FastMediaSorter.ShareManager"
        ''' <summary>1.8 (FMSWIN-0720): the shipped spellings say that they return no answer, the plain start moved from
        ''' <c>start</c> to a legacy alias of <c>show</c>, and the bound of a verb that may start the program covers the
        ''' start. 1.9 (FMSWIN-0746) adds <c>exchange sign-in</c> and <c>exchange sign-out</c>;
        ''' 1.10 (FMSWIN-0747) adds the five <c>setup</c> verbs;
        ''' 1.11 (FMSWIN-0726, REMOTE-CONTROL 0.15) adds <c>share remove</c>, <c>broadcast list</c> and <c>broadcast stop</c>
        ''' and makes the exchange, share and schedule verbs remote;
        ''' 1.12 (FMSWIN-0752) adds <c>--invitation-word-file</c> to <c>exchange sign-in</c>;
        ''' 1.13 (FMSWIN-0753) adds <c>exchange devices</c>, <c>exchange device-remove</c>, <c>exchange password-change</c>,
        ''' <c>exchange account-delete</c> and <c>exchange pairing-code</c>;
        ''' 1.14 (FMSWIN-0754) adds <c>setup ticket-receive</c> and reports <c>ticketReceive</c> in <c>setup status</c>;
        ''' 1.15 (FMSWIN-0760, REMOTE-CONTROL 0.18) extends <c>setup grant</c>, <c>setup revoke</c> and <c>setup status</c>
        ''' to Google Drive controllers with optional <c>--transport server|drive</c>;
        ''' 1.16 (FMSWIN-0775, REMOTE-CONTROL 0.19) adds <c>--verb &lt;name&gt;</c> to <c>setup grant</c> beside <c>--class</c>,
        ''' and reports per-command <c>verbs</c> plus <c>mixed</c> class summaries in <c>setup status</c>;
        ''' 1.17 (FMSWIN-0776, REMOTE-CONTROL 0.20) adds optional <c>--lang &lt;tag&gt;</c> to <c>commands</c>;
        ''' 1.18 (FMSWIN-0808) adds <c>--stop-sharing</c> and <c>foldersOpen</c>/<c>sharingStopped</c> returns to <c>quit</c>;
        ''' 1.19 adds remote <c>share add</c> visibility returns (<c>folder</c>, <c>shared</c>, <c>writable</c>, <c>published</c>, <c>visibility</c>);
        ''' 1.20 (FMSWIN-0829) adds <c>source</c>, <c>destination</c>, <c>startTime</c> and <c>intervalMinutes</c> to <c>schedule list</c> entries;
        ''' 1.21 (FMSWIN-0805, REMOTE-CONTROL 0.23 rule 29) adds <c>connected</c>, <c>server</c>, <c>since</c> and <c>functions</c> to <c>exchange status</c>;
        ''' 1.22 (FMSWIN-0801) adds <c>file send</c>, <c>file queue</c> and <c>file cancel</c> for targeted sealed file transfers;
        ''' 1.23 (FMSWIN-0883) adds <c>listeners</c> and <c>uploadBytesPerSecond</c> to live entries of <c>broadcast list</c>;
        ''' 1.24 (FMSWIN-0887) adds <c>schedule remote-places</c>, <c>schedule remote-list</c>, <c>schedule remote-save</c>, <c>schedule remote-delete</c>, <c>schedule remote-run</c> and <c>schedule remote-history</c>;
        ''' 1.25 (FMSWIN-0803, REMOTE-CONTROL 0.25 rule 30) adds <c>exchange ask</c> and <c>exchange ask-cancel</c>;
        ''' 1.26 (FMSWIN-0914) makes <c>file send</c> remote (<c>confirm: grant</c>, class <c>leaves-machine</c>);
        ''' 1.27 (FMSWIN-0922) adds <c>file received-folder</c>;
        ''' 1.28 (FMSWIN-0971) adds <c>--exclude-dir</c> and <c>--exclude-file</c> to <c>schedule add</c> and reports <c>excludeDirs</c>/<c>excludeFiles</c> in <c>schedule list</c> backup entries;
        ''' 1.29 (FMSWIN-1102) adds <c>setup server-features</c>, <c>setup lan-only</c> and <c>setup lan-viewers</c>, and reports
        ''' <c>serverFeatures</c>, <c>lanOnly</c> and <c>lanViewers</c> in <c>setup status</c>;
        ''' 1.30 (FMSWIN-1158) adds <c>disk list</c> and reports why sharing did not start in <c>status</c> and <c>share list</c>;
        ''' 1.31 (FMSWIN-1320, REMOTE-CONTROL 0.29 rule 36, APP-COMMANDS 0.15) adds local-only <c>exchange link</c> and
        ''' <c>exchange mode</c>, adds <c>linked</c>/<c>circleEpoch</c> to <c>exchange devices</c>, rotates circle secret on
        ''' <c>exchange device-remove</c>, and adds <c>--secret-stdin</c> and <c>untrusted-cert</c> to <c>exchange sign-in</c>;
        ''' 1.32 (FMSWIN-1321) reports <c>elevated</c> in <c>setup grant</c> and <c>setup status</c>;
        ''' 1.33 (FMSWIN-1386, DEVICE-EXCHANGE 1.44 item JA, DN-3) adds <c>product</c> to <c>setup status</c>, <c>exchange ask</c>,
        ''' and <c>exchange ask-cancel</c> device rows;
        ''' 1.34 (FMSWIN-1438, WINDOW.md 0.29 section 4b) adds <c>offered-screen</c> to <c>show --page</c>;
        ''' 1.35 (FMSWIN-1440, DEVICE-EXCHANGE 1.50 item JJ) adds <c>state.haltReason</c> to the remote schedule rows and
        ''' <c>reason</c> to the remote history runs;
        ''' 1.36 (FMSWIN-1474, APP-COMMANDS section 22) adds the local <c>antivirus status</c>, <c>antivirus add</c> and
        ''' <c>antivirus remove</c>;
        ''' 1.37 (FMSWIN-1514, REMOTE-CONTROL 0.38 rule 38, DEVICE-EXCHANGE 1.54 item JU, APP-COMMANDS 0.17 item AQ) adds
        ''' remote-only <c>share peer-copy-start</c>, <c>share peer-copy-status</c> and <c>share peer-copy-cancel</c>.</summary>
        Friend Const CliVersion As String = "1.38"
        ' 1.38 (FMSWIN-1607): share peer-copy-status also returns currentFiles[].
        ''' <summary>The <c>cliVersion</c> that added the three direct peer-copy verbs (FMSWIN-1514, REMOTE-CONTROL 0.38 rule 38).</summary>
        Friend Const PeerCopySince As String = "1.37"
        ''' <summary>The <c>cliVersion</c> that added the three <c>antivirus</c> verbs (FMSWIN-1474).</summary>
        Friend Const AntivirusSince As String = "1.36"
        ''' <summary>The <c>cliVersion</c> that added personal-mode linking/mode verbs and APP-COMMANDS 0.15 alignment (FMSWIN-1320).</summary>
        Friend Const PersonalModeSince As String = "1.31"
        ''' <summary>The <c>cliVersion</c> that added <c>disk list</c> (FMSWIN-1158).</summary>
        Friend Const DiskListSince As String = "1.30"
        ''' <summary>The <c>cliVersion</c> that added the three switch verbs (FMSWIN-1102).</summary>
        Friend Const SwitchSetupSince As String = "1.29"
        ' setup status: who hosts the server ("serverFeatures.host").
        Friend Const HostNone As String = "none"
        Friend Const HostUser As String = "user"
        Friend Const HostService As String = "service"
        ''' <summary>The <c>cliVersion</c> that added <c>file received-folder</c> (FMSWIN-0922).</summary>
        Friend Const ReceivedFolderSince As String = "1.27"
        ''' <summary>The <c>cliVersion</c> that made <c>file send</c> remote (FMSWIN-0914).</summary>
        Friend Const FileSendRemoteSince As String = "1.26"
        ''' <summary>The <c>cliVersion</c> that added <c>exchange ask</c> and <c>exchange ask-cancel</c> (FMSWIN-0803).</summary>
        Friend Const AskSince As String = "1.25"
        ''' <summary>The <c>cliVersion</c> that added the six <c>schedule remote-*</c> verbs (FMSWIN-0887).</summary>
        Friend Const RemoteScheduleSince As String = "1.24"
        ''' <summary>The <c>cliVersion</c> that added <c>file send</c>, <c>file queue</c> and <c>file cancel</c> (FMSWIN-0801).</summary>
        Friend Const FileTransferSince As String = "1.22"
        ''' <summary>The <c>cliVersion</c> that added <c>setup ticket-receive</c> and <c>setup status</c>'s <c>ticketReceive</c> (FMSWIN-0754).</summary>
        Friend Const TicketSetupSince As String = "1.14"
        ''' <summary>The <c>cliVersion</c> that added the remaining exchange account page verbs (FMSWIN-0753).</summary>
        Friend Const AccountPageSince As String = "1.13"
        ''' <summary>The <c>cliVersion</c> that added and promoted the exchange-function remote verbs (FMSWIN-0726).</summary>
        Friend Const ExchangeSince As String = "1.11"
        ''' <summary>The <c>cliVersion</c> that added the setup verbs (FMSWIN-0747).</summary>
        Friend Const SetupSince As String = "1.10"
        ''' <summary>The <c>cliVersion</c> that added the two account verbs (FMSWIN-0746).</summary>
        Friend Const AccountSince As String = "1.9"
        ''' <summary>The <c>cliVersion</c> that made the Windows `device *` verbs remote (REMOTE-CONTROL 0.11 rule 19, ticket
        ''' FMSWIN-0625; APP-COMMANDS section 3: new remote verbs are a MINOR of the command set).</summary>
        Friend Const DeviceSince As String = "1.6"
        ''' <summary>The <c>cliVersion</c> that made the program's own window verb <c>schedule open</c> remote (REMOTE-CONTROL
        ''' 0.12 rule 6, ticket FMSWIN-0630), beside the 0.12 device verbs of the shared rows. A MINOR of the command set.</summary>
        Friend Const NormalSince As String = "1.7"
        ''' <summary>The <c>cliVersion</c> that made the first-slice verbs remote (REMOTE-CONTROL 0.6 rule 7, ticket FMSWIN-0373 P6;
        ''' APP-COMMANDS section 3: making a verb remote is a MINOR of the command set). A later bump never moves it.</summary>
        Friend Const RemoteSince As String = "1.4"
        ''' <summary>The folder under %TEMP% that holds this program's reply files (CommandFiles.ReplyDirectory):
        ''' its own, so a reply path of the viewer is never a valid reply path here.</summary>
        Friend Const ReplyFolder As String = "FastMediaSorter-share-manager-commands"
        ''' <summary>The English label of the setting of rule 13, as docs/CLI.md names it - the one setting both programs read.</summary>
        Friend Const SettingLabelEnglish As String = "Allow commands from other programs"
        Friend Const SettingPlaceEnglish As String = "the viewer's Settings window, Files, Keys and associations; the Share Manager reads the same value"

        ' The closed set of clipboard outcome tokens (the "outcome" the two clipboard verbs return).
        Friend Const OutcomeSent As String = "sent"
        Friend Const OutcomeReceived As String = "received"
        Friend Const OutcomeEmpty As String = "empty"
        Friend Const OutcomeNoAccount As String = "no-account"
        Friend Const OutcomeBusy As String = "busy"
        Friend Const OutcomeTooLarge As String = "too-large"
        Friend Const OutcomeNoRoom As String = "no-room"
        Friend Const OutcomeNoAnswer As String = "no-answer"
        Friend Const OutcomeCancelled As String = "cancelled"
        Friend Const OutcomeFailed As String = "failed"
        ' Additional outcome tokens returned by `file send` (FMSWIN-0801).
        Friend Const OutcomeStored As String = "stored"
        Friend Const OutcomeDelivered As String = "delivered"
        Friend Const OutcomeTimedOut As String = "timed-out"
        ' The closed set of what became of a question `exchange ask` put on another device (FMSWIN-0803, REMOTE-CONTROL rule 30),
        ' beside OutcomeFailed; `exchange ask-cancel` answers AskWithdrawn or AskNothingToWithdraw.
        Friend Const AskAnswered As String = "answered"
        Friend Const AskNoReply As String = "no-reply"
        Friend Const AskUnreachable As String = "unreachable"
        Friend Const AskWithdrawn As String = "withdrawn"
        Friend Const AskNothingToWithdraw As String = "not-found"
        ''' <summary>The longest `exchange ask --timeout`: the device's wait (timeout + 90 s, REMOTE-CONTROL rule 30) and a
        ''' margin stay inside the 600 000 ms completion bound of APP-COMMANDS rule 8.</summary>
        Friend Const AskMaxTimeoutSeconds As Integer = 480
        Friend Const AskMinTimeoutSeconds As Integer = 10
        Friend Const AskDefaultTimeoutSeconds As Integer = 300

        ' The closed set of what became of a folder proposal (the "proposal" share add returns).
        Friend Const ProposalQueued As String = "queued"
        Friend Const ProposalDuplicate As String = "duplicate"
        Friend Const ProposalAlreadyShared As String = "already-shared"
        Friend Const ProposalFull As String = "full"
        ' The closed set of resulting remote share visibility (remote share add returns).
        Friend Const VisibilityPublished As String = "published"
        Friend Const VisibilityLocalOnly As String = "local-only"
        Friend Const VisibilityPublishPending As String = "publish-pending"

        ' The closed sets of the three observe verbs (ticket L0319, rule 12 spirit: a token never carries a name, a path or a
        ' credential). The data builders of the program (ShareManagerObserve) produce exactly these; the documents list them.
        ' share list: the state of a shared folder.
        Friend Const ShareServing As String = "serving"
        Friend Const ShareStopped As String = "stopped"
        ' status and share list: the values of lastStartErrorKind (the StartErrorKinds vocabulary of WORKER-IPC).
        Friend Const StartErrorKindList As String = "in-use, excluded-range (a port range Windows reserves) or other"
        ' schedule list: the action of an operation and how its last run ended.
        Friend Const ActionCopy As String = "copy"
        Friend Const ActionMove As String = "move"
        Friend Const ActionDelete As String = "delete"
        Friend Const ActionArchive As String = "archive"
        Friend Const ActionFillFreeSpace As String = "fill-free-space"
        Friend Const ActionBackup As String = "backup"
        ''' <summary>An action a newer build wrote that this one does not know: said as it is, never guessed.</summary>
        Friend Const ActionUnknown As String = "unknown"
        Friend Const RetentionGenerations As String = "generations"
        Friend Const RetentionKeepDays As String = "keep-days"
        Friend Const RetentionKeepDaysMonthly As String = "keep-days+keep-monthly"
        Friend Const ResultNone As String = "none"
        Friend Const ResultUnknown As String = "unknown"
        Friend Const ResultOk As String = "ok"
        Friend Const ResultFailed As String = "failed"
        Friend Const ResultRefused As String = "refused"
        Friend Const ResultWall As String = "wall"
        Friend Const ResultCancelled As String = "cancelled"
        Friend Const ResultSkipped As String = "skipped"
        ' exchange status: the last known state of the connection of this program's exchange account.
        Friend Const ExchangeNotConfigured As String = "not-configured"
        Friend Const ExchangeConnecting As String = "connecting"
        Friend Const ExchangeOnline As String = "online"
        Friend Const ExchangeReconnecting As String = "reconnecting"
        Friend Const ExchangeSignInAgain As String = "sign-in-again"
        Friend Const ExchangePinMismatch As String = "pin-mismatch"
        Friend Const ExchangeUpdateNeeded As String = "update-needed"
        Friend Const ExchangeDefect As String = "defect"
        Friend Const ExchangeStopped As String = "stopped"

        ' exchange sign-in, exchange sign-out and account page verbs: what became of the account (the "outcome" they return).
        Friend Const AccountSignedIn As String = "signed-in"
        Friend Const AccountRegistered As String = "registered"
        Friend Const AccountAlready As String = "already"
        Friend Const AccountUntrusted As String = "untrusted"
        Friend Const AccountSignedOut As String = "signed-out"
        Friend Const AccountNone As String = "none"
        Friend Const AccountDeviceRemoved As String = "device-removed"
        Friend Const AccountPasswordChanged As String = "password-changed"
        Friend Const AccountDeleted As String = "account-deleted"
        Friend Const AccountCleanupIncomplete As String = "cleanup-incomplete"
        Friend Const AccountPairingCodeWritten As String = "pairing-code-written"
        Friend Const AccountLinkWritten As String = "link-written"
        Friend Const AccountLinked As String = "linked"
        Friend Const ModePersonal As String = "personal"
        Friend Const ModeStrict As String = "strict"

        ' setup allow-commands, setup listen: the two states; setup grant: the two consents of REMOTE-CONTROL rule 10; setup transport tokens.
        Friend Const SwitchOn As String = "on"
        Friend Const SwitchOff As String = "off"
        Friend Const ConsentAsk As String = "ask"
        Friend Const ConsentAlways As String = "always"
        Friend Const LevelNoAccess As String = "no-access"
        Friend Const ClassMixed As String = "mixed"
        Friend Const TransportServer As String = "server"
        Friend Const TransportDrive As String = "drive"
        ' broadcast list: HTTP worker broadcasts vs live broadcasts.
        Friend Const BroadcastSourceHttp As String = "http"
        Friend Const BroadcastSourceLive As String = "live"

        Private Function Ex(code As Integer, meaning As String) As AppManifestExitCode
            Return New AppManifestExitCode With {.Code = code, .Meaning = meaning}
        End Function

        Private Function Sample(shell As String, line As String, expect As String) As AppManifestExample
            Return New AppManifestExample With {.Shell = shell, .Line = line, .Expect = expect}
        End Function

        Private Function JsonArg() As AppManifestArg
            Return New AppManifestArg With {.Name = "json", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                                        .Description = "print the response line instead of a sentence"}
        End Function

        Private Function ResultArg(what As String) As AppManifestArg
            Return New AppManifestArg With {.Name = "result", .Kind = "path", .Required = False,
                                        .Description = what}
        End Function

        Private Function Ret(name As String, kind As String, description As String) As AppManifestReturn
            Return New AppManifestReturn With {.Name = name, .Kind = kind, .Description = description}
        End Function

        Private Function SetupSpec(name As String, summary As String, synopsis As String, Optional since As String = SetupSince) As AppManifestCommand
            Return New AppManifestCommand With {.Name = name, .Summary = summary, .Synopsis = synopsis, .ColdStart = "start",
                                         .Risk = AppCommandRisk.Safe, .TimeoutMs = CommandBounds.ColdStartMs, .Idempotent = True, .Since = since}
        End Function

        Private Function StateArg() As AppManifestArg
            Return New AppManifestArg With {.Name = "state", .Kind = "enum", .Required = True, .Positional = True, .Values = New List(Of String) From {SwitchOn, SwitchOff},
                                        .Description = "the state to set"}
        End Function

        Private Function DeviceIdArg() As AppManifestArg
            Return New AppManifestArg With {.Name = "device-id", .Kind = "string", .Required = True, .Positional = True,
                                        .Description = "the device's id in the exchange account or on Google Drive, as setup status names it"}
        End Function

        Private Function TransportArg() As AppManifestArg
            Return New AppManifestArg With {.Name = "transport", .Kind = "enum", .Required = False, .Values = New List(Of String) From {TransportServer, TransportDrive},
                                        .Description = "which carrier to target when the same device id exists on both (" & TransportServer & " or " & TransportDrive & "); omitted applies to the matching carrier(s)"}
        End Function

        Private Function ChangedReturn() As AppManifestReturn
            Return Ret("changed", "bool", "false when it already stood as asked")
        End Function

        Private Function ElevatedReturn() As AppManifestReturn
            Return Ret("elevated", "bool", "whether this program runs with administrator rights; it then refuses every command of another device except commands, version and the device verbs without a terminal, whatever is granted")
        End Function

        Private Sub AddSetupExits(spec As AppManifestCommand, usage As String, unavailable As String)
            spec.ExitCodes.Add(Ex(0, "set, or already as asked"))
            spec.ExitCodes.Add(Ex(1, "the change could not be saved, or the program could not be started"))
            spec.ExitCodes.Add(Ex(2, "not proven: the program may still be working"))
            spec.ExitCodes.Add(Ex(10, usage & "; also the answer inside a shell that device exec opened, where these commands do not exist"))
            spec.ExitCodes.Add(Ex(11, unavailable))
        End Sub

        ''' <summary>The classes a device can be granted: those of the program's remote verbs, in the order of the vocabulary.</summary>
        Private Function RemoteClasses(m As AppCommandManifest) As String()
            Dim held As New List(Of String)()
            For Each risk As String In {AppCommandRisk.Safe, AppCommandRisk.ReadsUserData, AppCommandRisk.WritesUserData, AppCommandRisk.LeavesMachine,
                                        AppCommandRisk.DevicePower, AppCommandRisk.RunsCode}
                For Each c As AppManifestCommand In m.Commands
                    If c.Remote Is Nothing OrElse Not String.Equals(c.Risk, risk, StringComparison.Ordinal) Then Continue For
                    held.Add(risk)
                    Exit For
                Next
            Next
            Return held.ToArray()
        End Function

        ''' <summary>The remote verb names a device can be granted individually, in manifest order.</summary>
        Private Function RemoteVerbs(m As AppCommandManifest) As String()
            Dim verbs As New List(Of String)()
            For Each c As AppManifestCommand In m.Commands
                If c.Remote IsNot Nothing Then verbs.Add(c.Name)
            Next
            Return verbs.ToArray()
        End Function

        Friend Function Build() As AppCommandManifest
            Dim m As New AppCommandManifest With {.Product = ProductNames.ShareManager, .Exe = ExeName, .CliVersion = CliVersion}

            Dim commands As New AppManifestCommand With {
                .Name = "commands", .Summary = "List the commands this program accepts.",
                .Synopsis = "commands [--json] [--lang <tag>]", .ColdStart = "oneshot", .TimeoutMs = 5000, .Forward = "never",
                .Idempotent = True, .Since = "1.0", .Remote = AppManifestRemote.Grant(RemoteSince)}
            commands.Args.Add(New AppManifestArg With {.Name = "json", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                                                   .Description = "print the manifest (docs/cli-commands.share-manager.json) instead of the readable list"})
            commands.Args.Add(New AppManifestArg With {.Name = "lang", .Kind = "string", .Required = False,
                                                   .Description = "language tag (such as en, ru, uk) for localized remote command and argument titles; falls back to English"})
            commands.ExitCodes.Add(Ex(0, "printed"))
            commands.ExitCodes.Add(Ex(10, "unknown option"))
            commands.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'commands --json' -RedirectStandardOutput C:\temp\fms-sm-commands.json -Wait",
                "exit 0 and the file equals docs/cli-commands.share-manager.json"))
            m.Commands.Add(commands)

            Dim version As New AppManifestCommand With {
                .Name = "version", .Summary = "Print the version of this program.",
                .Synopsis = "version [--json]", .ColdStart = "oneshot", .TimeoutMs = 5000, .Forward = "never",
                .Idempotent = True, .Since = "1.0", .Remote = AppManifestRemote.Grant(RemoteSince)}
            version.Args.Add(JsonArg())
            version.Returns.Add(Ret("version", "string", "the program version"))
            version.Returns.Add(Ret("cliVersion", "string", "the version of the command set this manifest describes"))
            version.ExitCodes.Add(Ex(0, "printed"))
            version.ExitCodes.Add(Ex(10, "unknown option"))
            version.Examples.Add(Sample("cmd", "start /wait " & ExeName & " version", "exit 0 and the version on the console"))
            m.Commands.Add(version)

            Dim status As New AppManifestCommand With {
                .Name = "status", .Summary = "Report whether the Share Manager is running and ready for commands.",
                .Synopsis = "status [--json] [--result <path>]", .ColdStart = "refuse", .TimeoutMs = 2000,
                .Idempotent = True, .Since = "1.0", .Remote = AppManifestRemote.Grant(RemoteSince)}
            status.Args.Add(JsonArg())
            status.Args.Add(ResultArg("write the returned data to this file, whole"))
            status.Returns.Add(Ret("version", "string", "the running program's version"))
            status.Returns.Add(Ret("pid", "int", "its process id"))
            status.Returns.Add(Ret("exe", "string", "its file name"))
            status.Returns.Add(Ret("ready", "bool", "true when no question or dialog blocks commands"))
            status.Returns.Add(Ret("acceptsRestrictedCommands", "bool", "whether the setting admits commands of a class other than safe"))
            status.Returns.Add(Ret("workerAvailable", "bool", "whether the sharing worker payload is installed"))
            status.Returns.Add(Ret("sharing", "bool", "whether sharing is switched on now"))
            status.Returns.Add(Ret("listening", "bool", "whether this program listens to commands from the person's other devices (REMOTE-CONTROL rule 8)"))
            status.Returns.Add(Ret("lastStartErrorKind", "string", "why sharing did not start: " & StartErrorKindList & "; empty while it runs, when nothing failed or when the sharing worker did not answer"))
            status.Returns.Add(Ret("lastStartErrorPort", "int", "the port the failed start was to listen on; 0 when lastStartErrorKind is empty"))
            status.ExitCodes.Add(Ex(0, "running and ready"))
            status.ExitCodes.Add(Ex(11, "not running, or busy"))
            status.Examples.Add(Sample("powershell",
                "(Start-Process .\" & ExeName & " -ArgumentList 'status' -Wait -PassThru).ExitCode",
                "0 while the manager runs and is ready, 11 otherwise"))
            m.Commands.Add(status)

            Dim show As New AppManifestCommand With {
                .Name = "show", .Summary = "Bring the Share Manager window forward, on the page named by --page when one is given, starting the program when it is not running. A start with no arguments is this verb: it opens the window on a cold start and brings it forward when already running.",
                .Synopsis = "show [--page <page>]", .ColdStart = "start", .TimeoutMs = CommandBounds.ColdStartMs, .Idempotent = True, .Since = "1.0",
                .Remote = AppManifestRemote.Grant(RemoteSince)}
            show.Args.Add(New AppManifestArg With {.Name = "page", .Kind = "enum", .Required = False,
                .Values = New List(Of String) From {"overview", "folders", "phone", "internet", "disks", "exchange-account", "exchange-publishing",
                           "exchange-clipboard", "external-control", "offered-screen", "drive", "live", "broadcasts", "startup", "network",
                           "hosting", "help", "scheduled", "scheduled-history", "exchange", "exchange-network",
                           "exchange-accounts", "exchange-devices", "exchange-invitations", "exchange-remote-admin",
                           "remote-exchange", "jump-scheduled", "jump-exchange", "jump-main"},
                .Description = "the page to open: a page of the main window, of the scheduled operations window, of the exchange server window or of a standalone window (external-control, offered-screen); a jump id opens the window it points to"})
            ' 0.4 item AA: the plain start, the one spelling that keeps what it shipped, the cold window state included.
            show.Aliases.Add(New AppManifestAlias With {.Spelling = "", .AsObject = True, .Legacy = True, .Answers = False})
            ' 0.4 item AC.1: a spelling that starts the program itself gives no exit code of the command; the verb gives one.
            show.Aliases.Add(New AppManifestAlias With {.Spelling = "--show", .AsObject = True, .Answers = False})
            show.Aliases.Add(New AppManifestAlias With {.Spelling = "/show", .AsObject = True, .Answers = False})
            show.Aliases.Add(New AppManifestAlias With {.Spelling = "::fms-show-window::", .AsObject = True, .Answers = False})
            show.ExitCodes.Add(Ex(0, "the window is forward, on the page asked for"))
            show.ExitCodes.Add(Ex(1, "the program could not be started"))
            show.ExitCodes.Add(Ex(2, "not proven: the program this command started was not ready in time and is left running, or the running copy is older and must be restarted"))
            show.ExitCodes.Add(Ex(10, "--page names no page of this program"))
            show.ExitCodes.Add(Ex(11, "busy: a question or a dialog is open in the running program, or the page asked for is not available here (reason target-missing)"))
            show.Examples.Add(Sample("cmd", "start /wait " & ExeName & " show", "exit 0 and the window in front"))
            show.Examples.Add(Sample("cmd", "start /wait " & ExeName & " show --page scheduled", "exit 0 and the scheduled operations window in front"))
            m.Commands.Add(show)

            Dim quit As New AppManifestCommand With {
                .Name = "quit", .Summary = "Close the running Share Manager at once, without the question the tray menu Exit asks while a broadcast, a scheduled operation or a clipboard operation runs. Shared folders stay open unless --stop-sharing is given; the answer states whether folders stayed open.",
                .Synopsis = "quit [--stop-sharing] [--json] [--result <path>]", .ColdStart = "oneshot", .TimeoutMs = 10000, .Idempotent = True, .Since = "1.0",
                .Remote = AppManifestRemote.Grant(RemoteSince)}
            quit.Args.Add(New AppManifestArg With {.Name = "stop-sharing", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                                               .Description = "stop sharing folders before exiting so both the local share and the exchange account list show them closed"})
            quit.Args.Add(JsonArg())
            quit.Args.Add(ResultArg("write the returned data to this file, whole"))
            quit.Returns.Add(Ret("foldersOpen", "bool", "true when shared folders remain open on the local network after the Share Manager exits"))
            quit.Returns.Add(Ret("sharingStopped", "bool", "true when --stop-sharing stopped an active share before exiting"))
            quit.ExitCodes.Add(Ex(0, "closed, or was not running"))
            quit.ExitCodes.Add(Ex(11, "busy: a question or a dialog is open in the running program"))
            quit.Examples.Add(Sample("cmd", "start /wait " & ExeName & " quit", "exit 0 and no Share Manager process is left"))
            quit.Examples.Add(Sample("cmd", "start /wait " & ExeName & " quit --stop-sharing", "exit 0, sharing stopped and no Share Manager process is left"))
            m.Commands.Add(quit)

            Dim start As New AppManifestCommand With {
                .Name = "start", .Summary = "Make sure the Share Manager is running and apply its startup option as a plain launch does; with --silent it shows no window and no hint, as the logon autostart does.",
                .Synopsis = "start [--silent] [--json] [--result <path>]", .ColdStart = "start", .TimeoutMs = CommandBounds.ColdStartMs, .Idempotent = True, .Since = "1.0"}
            start.Aliases.Add(New AppManifestAlias With {.Spelling = "--tray", .AsObject = True, .Implies = New List(Of String) From {"--silent"}, .Answers = False})
            start.Aliases.Add(New AppManifestAlias With {.Spelling = "/tray", .AsObject = True, .Implies = New List(Of String) From {"--silent"}, .Answers = False})
            start.Aliases.Add(New AppManifestAlias With {.Spelling = "::fms-plain-start::", .AsObject = True, .Answers = False})
            start.Args.Add(New AppManifestArg With {.Name = "silent", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                                                .Description = "show nothing: no window, no tray hint; the shipped --tray spelling means this"})
            start.Args.Add(JsonArg())
            start.Args.Add(ResultArg("write the returned data to this file, whole"))
            start.ExitCodes.Add(Ex(0, "running"))
            start.ExitCodes.Add(Ex(1, "the program could not be started"))
            start.ExitCodes.Add(Ex(2, "not proven: the program this command started was not ready in time and is left running, or the running copy is older and must be restarted"))
            start.ExitCodes.Add(Ex(11, "busy: a question or a dialog is open in the running program"))
            start.Examples.Add(Sample("cmd", "start /wait " & ExeName & " start --silent", "exit 0; the tray icon is up and no window is shown"))
            m.Commands.Add(start)

            Dim shareAdd As New AppManifestCommand With {
                .Name = "share add", .Summary = "Propose a folder to share; the person answers the proposal in the manager before anything is shared.",
                .Synopsis = "share add <folder> [--json] [--result <path>]", .ColdStart = "start", .Wait = "accepted", .Risk = AppCommandRisk.LeavesMachine,
                .TimeoutMs = CommandBounds.ColdStartMs, .Idempotent = True, .Since = "1.0",
                .Remote = AppManifestRemote.Device(ExchangeSince)}
            shareAdd.Aliases.Add(New AppManifestAlias With {.Spelling = "<folder>", .AsObject = True, .Answers = False})
            shareAdd.Args.Add(New AppManifestArg With {.Name = "folder", .Kind = "path", .Required = True, .Positional = True,
                                                   .Description = "a folder by drive letter or UNC path, no .. segment and no wildcard"})
            shareAdd.Args.Add(JsonArg())
            shareAdd.Args.Add(ResultArg("write the returned data to this file, whole"))
            shareAdd.Returns.Add(Ret("proposal", "string", "queued, duplicate, already-shared or full: what became of the proposal"))
            shareAdd.Returns.Add(Ret("folder", "string", "canonical path of the shared folder when shared directly from a remote request"))
            shareAdd.Returns.Add(Ret("shared", "bool", "true when the folder is shared after a remote request"))
            shareAdd.Returns.Add(Ret("writable", "bool", "true when remote devices may modify files in the shared folder"))
            shareAdd.Returns.Add(Ret("published", "bool", "true when the folder is published to the exchange account"))
            shareAdd.Returns.Add(Ret("visibility", "string", "resulting visibility: published, local-only or publish-pending"))
            shareAdd.ExitCodes.Add(Ex(0, "proposed (queued, duplicate or already shared)"))
            shareAdd.ExitCodes.Add(Ex(1, "the program could not be started"))
            shareAdd.ExitCodes.Add(Ex(2, "not proven: the program may still be working"))
            shareAdd.ExitCodes.Add(Ex(10, "not an acceptable folder spelling or a protected system/profile root folder"))
            shareAdd.ExitCodes.Add(Ex(11, "thirty-two proposals are already waiting, or a question is open"))
            shareAdd.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            shareAdd.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'share add D:\Photos --result C:\temp\p.json' -Wait -PassThru",
                "exit 0 and C:\temp\p.json holds the proposal verdict"))
            m.Commands.Add(shareAdd)

            Dim shareRemove As New AppManifestCommand With {
                .Name = "share remove", .Summary = "Stop sharing a folder and remove it from the Share Manager's list; files on disk are not touched.",
                .Synopsis = "share remove <target> [--json] [--result <path>]", .ColdStart = "start", .Risk = AppCommandRisk.LeavesMachine,
                .TimeoutMs = CommandBounds.ColdStartMs, .Idempotent = True, .Since = ExchangeSince,
                .Remote = AppManifestRemote.Device(ExchangeSince)}
            shareRemove.Args.Add(New AppManifestArg With {.Name = "target", .Kind = "string", .Required = True, .Positional = True,
                                                      .Description = "shared folder name or full path"})
            shareRemove.Args.Add(JsonArg())
            shareRemove.Args.Add(ResultArg("write the returned data to this file, whole"))
            shareRemove.Returns.Add(Ret("folder", "string", "the shared folder path that was removed"))
            shareRemove.Returns.Add(Ret("removed", "bool", "true when removed from the shared list"))
            shareRemove.ExitCodes.Add(Ex(0, "removed from the shared list"))
            shareRemove.ExitCodes.Add(Ex(1, "removal failed or the program could not be started"))
            shareRemove.ExitCodes.Add(Ex(2, "not proven: the program may still be working"))
            shareRemove.ExitCodes.Add(Ex(10, "missing target or ambiguous folder name"))
            shareRemove.ExitCodes.Add(Ex(11, "no shared folder matches, or busy with an open window"))
            shareRemove.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            shareRemove.Examples.Add(Sample("cmd", "start /wait " & ExeName & " share remove Photos", "exit 0 and the folder is no longer shared"))
            m.Commands.Add(shareRemove)

            Dim resourceAdd As New AppManifestCommand With {
                .Name = "resource add", .Summary = "Open the guided flow that adds a resource, with the camera QR scan when --camera is given.",
                .Synopsis = "resource add [--camera]", .ColdStart = "start", .TimeoutMs = CommandBounds.ColdStartMs, .Idempotent = True, .Since = "1.0"}
            resourceAdd.Aliases.Add(New AppManifestAlias With {.Spelling = "--add-resource", .AsObject = True, .Answers = False})
            resourceAdd.Aliases.Add(New AppManifestAlias With {.Spelling = "/add-resource", .AsObject = True, .Answers = False})
            resourceAdd.Aliases.Add(New AppManifestAlias With {.Spelling = "::fms-add-resource::", .AsObject = True, .Answers = False})
            resourceAdd.Aliases.Add(New AppManifestAlias With {.Spelling = "--add-resource-camera", .AsObject = True, .Implies = New List(Of String) From {"--camera"}, .Answers = False})
            resourceAdd.Aliases.Add(New AppManifestAlias With {.Spelling = "/add-resource-camera", .AsObject = True, .Implies = New List(Of String) From {"--camera"}, .Answers = False})
            resourceAdd.Aliases.Add(New AppManifestAlias With {.Spelling = "::fms-add-resource-camera::", .AsObject = True, .Implies = New List(Of String) From {"--camera"}, .Answers = False})
            resourceAdd.Args.Add(New AppManifestArg With {.Name = "camera", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                                                      .Description = "start with the camera QR scan; the shipped add-resource-camera spellings mean this"})
            resourceAdd.ExitCodes.Add(Ex(0, "the flow window is shown"))
            resourceAdd.ExitCodes.Add(Ex(1, "the program could not be started"))
            resourceAdd.ExitCodes.Add(Ex(2, "not proven: the program may still be working"))
            resourceAdd.ExitCodes.Add(Ex(11, "busy: a question or a dialog is open in the running program"))
            resourceAdd.Examples.Add(Sample("cmd", "start /wait " & ExeName & " resource add --camera", "exit 0 and the camera scan on screen"))
            m.Commands.Add(resourceAdd)

            Dim scheduleOpen As New AppManifestCommand With {
                .Name = "schedule open", .Summary = "Open the Scheduled file operations window; a folder pre-fills the source of a new operation that the person still has to save.",
                .Synopsis = "schedule open [--folder <path>]", .ColdStart = "start", .TimeoutMs = CommandBounds.ColdStartMs, .Idempotent = True, .Since = "1.0",
                .Remote = AppManifestRemote.Grant(NormalSince)}
            scheduleOpen.Aliases.Add(New AppManifestAlias With {.Spelling = "::fms-schedule::", .AsObject = True, .Answers = False})
            scheduleOpen.Aliases.Add(New AppManifestAlias With {.Spelling = "::fms-schedule::<folder>", .AsObject = True, .Answers = False})
            scheduleOpen.Args.Add(New AppManifestArg With {.Name = "folder", .Kind = "path", .Required = False,
                                                       .Description = "the pre-filled source folder"})
            scheduleOpen.ExitCodes.Add(Ex(0, "the window is shown"))
            scheduleOpen.ExitCodes.Add(Ex(1, "the program could not be started"))
            scheduleOpen.ExitCodes.Add(Ex(2, "not proven: the program may still be working"))
            scheduleOpen.ExitCodes.Add(Ex(10, "not an acceptable folder spelling"))
            scheduleOpen.ExitCodes.Add(Ex(11, "busy: a question or a dialog is open in the running program"))
            scheduleOpen.Examples.Add(Sample("cmd", "start /wait " & ExeName & " schedule open --folder D:\Photos", "exit 0 and the window open with D:\Photos as the source"))
            m.Commands.Add(scheduleOpen)

            Dim broadcastOpen As New AppManifestCommand With {
                .Name = "broadcast open", .Summary = "Open the broadcasts page of the Share Manager; with --path the create dialog opens with the path preselected.",
                .Synopsis = "broadcast open [--path <path>]", .ColdStart = "start", .TimeoutMs = CommandBounds.ColdStartMs, .Idempotent = True, .Since = "1.0",
                .Remote = AppManifestRemote.Grant(RemoteSince)}
            broadcastOpen.Aliases.Add(New AppManifestAlias With {.Spelling = "::fms-broadcast::<path>", .AsObject = True, .Answers = False})
            broadcastOpen.Args.Add(New AppManifestArg With {.Name = "path", .Kind = "path", .Required = False,
                                                        .Description = "a drive or UNC path the window preselects"})
            broadcastOpen.ExitCodes.Add(Ex(0, "the window is shown"))
            broadcastOpen.ExitCodes.Add(Ex(1, "the program could not be started"))
            broadcastOpen.ExitCodes.Add(Ex(2, "not proven: the program may still be working"))
            broadcastOpen.ExitCodes.Add(Ex(10, "not an acceptable path spelling"))
            broadcastOpen.ExitCodes.Add(Ex(11, "busy: a question or a dialog is open in the running program"))
            broadcastOpen.Examples.Add(Sample("cmd", "start /wait " & ExeName & " broadcast open --path D:\Music", "exit 0 and the broadcast window open"))
            m.Commands.Add(broadcastOpen)

            Dim broadcastList As New AppManifestCommand With {
                .Name = "broadcast list", .Summary = "List active HTTP broadcasts and any running live broadcast without secrets.",
                .Synopsis = "broadcast list [--json] [--result <path>]", .ColdStart = "start",
                .TimeoutMs = CommandBounds.ColdStartMs, .Idempotent = True, .Since = ExchangeSince,
                .Remote = AppManifestRemote.Grant(ExchangeSince)}
            broadcastList.Args.Add(JsonArg())
            broadcastList.Args.Add(ResultArg("write the returned data to this file, whole"))
            broadcastList.Returns.Add(Ret("broadcasts", "array", "one object per active broadcast: id, source (" & BroadcastSourceHttp & " or " & BroadcastSourceLive &
                                                                 "), kind, title, (for HTTP) mediaKind, itemCount, expiresAt and expired, and (for live) running, listeners and uploadBytesPerSecond; no token or host path"))
            broadcastList.ExitCodes.Add(Ex(0, "answered"))
            broadcastList.ExitCodes.Add(Ex(1, "the sharing worker did not answer"))
            broadcastList.ExitCodes.Add(Ex(2, "not proven: the program may still be working"))
            broadcastList.ExitCodes.Add(Ex(10, "unknown option"))
            broadcastList.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'broadcast list --result C:\temp\bc.json' -Wait; (Get-Content C:\temp\bc.json -Raw | ConvertFrom-Json).broadcasts.Count",
                "the number of active broadcasts"))
            m.Commands.Add(broadcastList)

            Dim broadcastStop As New AppManifestCommand With {
                .Name = "broadcast stop", .Summary = "Stop an active HTTP broadcast or live broadcast by id.",
                .Synopsis = "broadcast stop <id> [--json] [--result <path>]", .ColdStart = "start",
                .TimeoutMs = CommandBounds.ColdStartMs, .Idempotent = True, .Since = ExchangeSince,
                .Remote = AppManifestRemote.Grant(ExchangeSince)}
            broadcastStop.Args.Add(New AppManifestArg With {.Name = "id", .Kind = "string", .Required = True, .Positional = True,
                                                        .Description = "broadcast id as broadcast list returns it"})
            broadcastStop.Args.Add(JsonArg())
            broadcastStop.Args.Add(ResultArg("write the returned data to this file, whole"))
            broadcastStop.Returns.Add(Ret("id", "string", "id of the stopped broadcast"))
            broadcastStop.Returns.Add(Ret("source", "string", BroadcastSourceHttp & " or " & BroadcastSourceLive))
            broadcastStop.Returns.Add(Ret("stopped", "bool", "true when the broadcast was stopped"))
            broadcastStop.ExitCodes.Add(Ex(0, "stopped"))
            broadcastStop.ExitCodes.Add(Ex(1, "stopping failed or the program could not be started"))
            broadcastStop.ExitCodes.Add(Ex(2, "not proven: the program may still be working"))
            broadcastStop.ExitCodes.Add(Ex(10, "missing id or unknown option"))
            broadcastStop.ExitCodes.Add(Ex(11, "no active broadcast has this id, or busy with an open window"))
            broadcastStop.Examples.Add(Sample("cmd", "start /wait " & ExeName & " broadcast stop bc-123", "exit 0 and the broadcast is stopped"))
            m.Commands.Add(broadcastStop)

            Dim clipSend As New AppManifestCommand With {
                .Name = "clipboard send", .Summary = "Send the clipboard to the exchange server and say how it went.",
                .Synopsis = "clipboard send [--json] [--result <path>]", .ColdStart = "oneshot", .Risk = AppCommandRisk.LeavesMachine,
                .TimeoutMs = 120000, .Idempotent = False, .Since = "1.0"}
            clipSend.Aliases.Add(New AppManifestAlias("--clipboard-send"))
            clipSend.Aliases.Add(New AppManifestAlias("/clipboard-send"))
            clipSend.Aliases.Add(New AppManifestAlias With {.Spelling = "::fms-clipboard-send::", .AsObject = True, .Answers = False})
            clipSend.Args.Add(JsonArg())
            clipSend.Args.Add(ResultArg("write the returned data to this file, whole"))
            clipSend.Returns.Add(Ret("outcome", "string", "a closed token for the result line: sent, empty, no-account, busy, too-large, no-room, no-answer, cancelled or failed"))
            clipSend.Returns.Add(Ret("bytes", "int", "size sent"))
            clipSend.ExitCodes.Add(Ex(0, "sent"))
            clipSend.ExitCodes.Add(Ex(1, "the operation failed or was cancelled"))
            clipSend.ExitCodes.Add(Ex(2, "not proven: the running program may still be working"))
            clipSend.ExitCodes.Add(Ex(11, "no exchange account, nothing to send, or another clipboard operation is under way"))
            clipSend.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            clipSend.ExitCodes.Add(Ex(13, "the clipboard is larger than the server accepts, or the server has no room"))
            clipSend.ExitCodes.Add(Ex(15, "the server did not answer"))
            clipSend.Examples.Add(Sample("powershell",
                "(Start-Process .\" & ExeName & " -ArgumentList 'clipboard send' -Wait -PassThru).ExitCode",
                "0 when the clipboard reached the server"))
            m.Commands.Add(clipSend)

            Dim clipGet As New AppManifestCommand With {
                .Name = "clipboard get", .Summary = "Fetch the newest clipboard from the exchange server into the local clipboard and say how it went.",
                .Synopsis = "clipboard get [--json] [--result <path>]", .ColdStart = "oneshot", .Risk = AppCommandRisk.WritesUserData,
                .TimeoutMs = 120000, .Idempotent = True, .Since = "1.0"}
            clipGet.Aliases.Add(New AppManifestAlias("--clipboard-get"))
            clipGet.Aliases.Add(New AppManifestAlias("/clipboard-get"))
            clipGet.Aliases.Add(New AppManifestAlias With {.Spelling = "::fms-clipboard-get::", .AsObject = True, .Answers = False})
            clipGet.Args.Add(JsonArg())
            clipGet.Args.Add(ResultArg("write the returned data to this file, whole"))
            clipGet.Returns.Add(Ret("outcome", "string", "a closed token for the result line: received, empty, no-account, busy, no-answer, cancelled or failed"))
            clipGet.Returns.Add(Ret("bytes", "int", "size received"))
            clipGet.ExitCodes.Add(Ex(0, "received"))
            clipGet.ExitCodes.Add(Ex(1, "the operation failed or was cancelled"))
            clipGet.ExitCodes.Add(Ex(2, "not proven: the running program may still be working"))
            clipGet.ExitCodes.Add(Ex(11, "no exchange account, nothing on the server, or another clipboard operation is under way"))
            clipGet.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            clipGet.ExitCodes.Add(Ex(15, "the server did not answer"))
            clipGet.Examples.Add(Sample("powershell",
                "(Start-Process .\" & ExeName & " -ArgumentList 'clipboard get' -Wait -PassThru).ExitCode",
                "0 when the server clipboard is now the local one"))
            m.Commands.Add(clipGet)

            ' --- the observe verbs (ticket L0319, since 1.1; remote since 1.11): read-only, never a window, never a network call ---
            Dim shareList As New AppManifestCommand With {
                .Name = "share list", .Summary = "List the folders the Share Manager shares and the state of each.",
                .Synopsis = "share list [--json] [--result <path>]", .ColdStart = "refuse", .Risk = AppCommandRisk.ReadsUserData,
                .TimeoutMs = 5000, .Idempotent = True, .Since = "1.1", .Remote = AppManifestRemote.Grant(ExchangeSince)}
            shareList.Args.Add(JsonArg())
            shareList.Args.Add(ResultArg("write the returned data to this file, whole"))
            shareList.Returns.Add(Ret("shares", "array", "one object per shared folder: folder (the path), state (" & ShareServing & " or " &
                                                         ShareStopped & ") and writable (true when the folder accepts uploads); no password, PIN, token or address of a peer"))
            shareList.Returns.Add(Ret("lastStartErrorKind", "string", "why sharing did not start: " & StartErrorKindList & "; empty while it runs or when nothing failed"))
            shareList.Returns.Add(Ret("lastStartErrorPort", "int", "the port the failed start was to listen on; 0 when lastStartErrorKind is empty"))
            shareList.Returns.Add(Ret("lastStartError", "string", "the sharing worker's own text of that failure; empty when lastStartErrorKind is empty"))
            shareList.ExitCodes.Add(Ex(0, "answered"))
            shareList.ExitCodes.Add(Ex(1, "the sharing worker did not answer"))
            shareList.ExitCodes.Add(Ex(11, "not running"))
            shareList.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            shareList.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'share list --result C:\temp\shares.json' -Wait; (Get-Content C:\temp\shares.json -Raw | ConvertFrom-Json).shares.Count",
                "the number of shared folders"))
            m.Commands.Add(shareList)

            ' --- direct peer-to-peer SFTP copy (FMSWIN-1514, REMOTE-CONTROL 0.38 rule 38, DEVICE-EXCHANGE 1.54 item JU) ---
            Dim peerCopyStart As New AppManifestCommand With {
                .Name = "share peer-copy-start",
                .Summary = "Start a direct peer-to-peer SFTP copy job between two shared resources without relaying file bytes through the controller.",
                .Synopsis = "share peer-copy-start --job-id <id> --src-resource <id> --dst-resource <id> --items <name> [--direction pull|push] [--src-path <rel>] [--dst-path <rel>] [--collision rename] [--connect-timeout-seconds <3..30>]",
                .ColdStart = "refuse", .Wait = "accepted", .Risk = AppCommandRisk.WritesUserData,
                .TimeoutMs = 35000, .Idempotent = True, .Since = PeerCopySince,
                .Remote = AppManifestRemote.Grant(PeerCopySince)}
            peerCopyStart.Args.Add(New AppManifestArg With {.Name = "job-id", .Kind = "string", .Required = True,
                .Description = "caller-chosen job identifier (1..64 ASCII characters [A-Za-z0-9_-])"})
            peerCopyStart.Args.Add(New AppManifestArg With {.Name = "direction", .Kind = "enum", .Required = False, .DefaultValue = AppJsonValue.Text("pull"),
                .Values = New List(Of String) From {"pull", "push"},
                .Description = "transfer direction: pull (default, destination pulls from source) or push (source pushes to destination)"})
            peerCopyStart.Args.Add(New AppManifestArg With {.Name = "src-resource", .Kind = "string", .Required = True,
                .Description = "source sftp-share resourceId"})
            peerCopyStart.Args.Add(New AppManifestArg With {.Name = "src-path", .Kind = "string", .Required = False, .DefaultValue = AppJsonValue.Text(""),
                .Description = "relative POSIX path inside src-resource (no leading slash, no .., no control characters)"})
            peerCopyStart.Args.Add(New AppManifestArg With {.Name = "dst-resource", .Kind = "string", .Required = True,
                .Description = "destination sftp-share resourceId"})
            peerCopyStart.Args.Add(New AppManifestArg With {.Name = "dst-path", .Kind = "string", .Required = False, .DefaultValue = AppJsonValue.Text(""),
                .Description = "relative POSIX path inside dst-resource (no leading slash, no .., no control characters)"})
            peerCopyStart.Args.Add(New AppManifestArg With {.Name = "items", .Kind = "array", .ItemsKind = "string", .Required = True,
                .Description = "Top-level file or folder names to copy."})
            peerCopyStart.Args.Add(New AppManifestArg With {.Name = "collision", .Kind = "enum", .Required = False, .DefaultValue = AppJsonValue.Text("rename"),
                .Values = New List(Of String) From {"rename"},
                .Description = "collision policy; only non-overwriting rename (name (2).ext) is accepted"})
            peerCopyStart.Args.Add(New AppManifestArg With {.Name = "connect-timeout-seconds", .Kind = "int", .Required = False, .DefaultValue = AppJsonValue.Number(10),
                .Description = "direct SFTP connect and strict host-key verification budget in seconds (3..30)"})
            peerCopyStart.Returns.Add(Ret("jobId", "string", "accepted job identifier"))
            peerCopyStart.Returns.Add(Ret("state", "string", "running"))
            peerCopyStart.Returns.Add(Ret("direction", "string", "pull or push"))
            peerCopyStart.Returns.Add(Ret("transport", "string", "direct"))
            peerCopyStart.ExitCodes.Add(Ex(0, "admitted and started (status accepted)"))
            peerCopyStart.ExitCodes.Add(Ex(1, "direct probe or local path lookup failed (direct-unreachable, resource-not-found, source-not-found, disk-full, copy-failed)"))
            peerCopyStart.ExitCodes.Add(Ex(10, "invalid, duplicate, unknown or secret argument (bad-argument)"))
            peerCopyStart.ExitCodes.Add(Ex(11, "refused (busy, pin-required, protection-unsupported, host-key-mismatch, source-denied, destination-denied)"))
            peerCopyStart.ExitCodes.Add(Ex(12, "not permitted (listening off, missing grant, untrusted peer, or elevated host)"))
            peerCopyStart.Examples.Add(Sample("remote",
                "{""v"":1,""verb"":""share peer-copy-start"",""args"":{""job-id"":""pc-1"",""direction"":""pull"",""src-resource"":""res-a"",""src-path"":""Photos"",""dst-resource"":""res-b"",""dst-path"":""Inbox"",""items"":[""a.jpg""],""collision"":""rename"",""connect-timeout-seconds"":10}}",
                "status accepted, exit 0, transport direct"))
            m.Commands.Add(peerCopyStart)

            Dim peerCopyStatus As New AppManifestCommand With {
                .Name = "share peer-copy-status",
                .Summary = "Report progress, paginated verified completed items, and failures for an owned peer-copy job (out-of-band, sender-owned).",
                .Synopsis = "share peer-copy-status --job-id <id> [--item-offset <n>] [--item-limit <0..100>] [--failure-offset <n>] [--failure-limit <0..100>]",
                .ColdStart = "refuse", .Risk = AppCommandRisk.Safe,
                .TimeoutMs = 5000, .Idempotent = True, .Since = PeerCopySince,
                .Remote = AppManifestRemote.Grant(PeerCopySince)}
            peerCopyStatus.Args.Add(New AppManifestArg With {.Name = "job-id", .Kind = "string", .Required = True,
                .Description = "owned job identifier (1..64 ASCII characters [A-Za-z0-9_-])"})
            peerCopyStatus.Args.Add(New AppManifestArg With {.Name = "item-offset", .Kind = "int", .Required = False, .DefaultValue = AppJsonValue.Number(0),
                .Description = "zero-based offset into completedItems[]"})
            peerCopyStatus.Args.Add(New AppManifestArg With {.Name = "item-limit", .Kind = "int", .Required = False, .DefaultValue = AppJsonValue.Number(50),
                .Description = "maximum completedItems[] entries to return (0..100)"})
            peerCopyStatus.Args.Add(New AppManifestArg With {.Name = "failure-offset", .Kind = "int", .Required = False, .DefaultValue = AppJsonValue.Number(0),
                .Description = "zero-based offset into failures[]"})
            peerCopyStatus.Args.Add(New AppManifestArg With {.Name = "failure-limit", .Kind = "int", .Required = False, .DefaultValue = AppJsonValue.Number(50),
                .Description = "maximum failures[] entries to return (0..100)"})
            peerCopyStatus.Returns.Add(Ret("jobId", "string", "job identifier"))
            peerCopyStatus.Returns.Add(Ret("state", "string", "running, done, partial, failed or cancelled"))
            peerCopyStatus.Returns.Add(Ret("direction", "string", "pull or push"))
            peerCopyStatus.Returns.Add(Ret("transport", "string", "direct"))
            peerCopyStatus.Returns.Add(Ret("filesDone", "int", "files completed and verified so far"))
            peerCopyStatus.Returns.Add(Ret("filesTotal", "int", "total files discovered so far"))
            peerCopyStatus.Returns.Add(Ret("bytesDone", "int", "bytes copied so far"))
            peerCopyStatus.Returns.Add(Ret("bytesTotal", "int", "total bytes discovered so far"))
            peerCopyStatus.Returns.Add(Ret("currentFile", "string", "file currently being transferred, or empty"))
            peerCopyStatus.Returns.Add(Ret("currentFiles", "array", "one entry per file in transfer: {path, bytesDone, bytesTotal}"))
            peerCopyStatus.Returns.Add(Ret("completedCount", "int", "total entries in completedItems[]"))
            peerCopyStatus.Returns.Add(Ret("failedCount", "int", "total entries in failures[]"))
            peerCopyStatus.Returns.Add(Ret("completedItems", "array", "paginated top-level item results: {name, targetName, files, bytes, verified}"))
            peerCopyStatus.Returns.Add(Ret("moreCompleted", "bool", "true when additional completedItems[] entries remain"))
            peerCopyStatus.Returns.Add(Ret("failures", "array", "paginated failure entries: {item, path, reason}"))
            peerCopyStatus.Returns.Add(Ret("moreFailures", "bool", "true when additional failures[] entries remain"))
            peerCopyStatus.Returns.Add(Ret("reason", "string", "terminal or top-level kebab-case reason token, or empty"))
            peerCopyStatus.Returns.Add(Ret("updatedAt", "string", "RFC 3339 UTC timestamp of last progress update"))
            peerCopyStatus.Returns.Add(Ret("doneAt", "string", "RFC 3339 UTC terminal timestamp, or empty while running"))
            peerCopyStatus.ExitCodes.Add(Ex(0, "status returned"))
            peerCopyStatus.ExitCodes.Add(Ex(10, "invalid or unknown argument (bad-argument)"))
            peerCopyStatus.ExitCodes.Add(Ex(11, "unknown or foreign job (not-found)"))
            peerCopyStatus.Examples.Add(Sample("remote",
                "{""v"":1,""verb"":""share peer-copy-status"",""args"":{""job-id"":""pc-1"",""item-offset"":0,""item-limit"":50}}",
                "status done, exit 0, paginated completedItems[] and failures[]"))
            m.Commands.Add(peerCopyStatus)

            Dim peerCopyCancel As New AppManifestCommand With {
                .Name = "share peer-copy-cancel",
                .Summary = "Cancel an owned active peer-copy job, remove incomplete .part files, and release all peer SFTP sessions (out-of-band, sender-owned).",
                .Synopsis = "share peer-copy-cancel --job-id <id>",
                .ColdStart = "refuse", .Risk = AppCommandRisk.Safe,
                .TimeoutMs = 10000, .Idempotent = True, .Since = PeerCopySince,
                .Remote = AppManifestRemote.Grant(PeerCopySince)}
            peerCopyCancel.Args.Add(New AppManifestArg With {.Name = "job-id", .Kind = "string", .Required = True,
                .Description = "owned job identifier (1..64 ASCII characters [A-Za-z0-9_-])"})
            peerCopyCancel.Returns.Add(Ret("jobId", "string", "job identifier"))
            peerCopyCancel.Returns.Add(Ret("cancelled", "bool", "true when an owned active job was cancelled; false for unknown, finished or foreign job"))
            peerCopyCancel.ExitCodes.Add(Ex(0, "answered with cancelled true or false"))
            peerCopyCancel.ExitCodes.Add(Ex(10, "invalid or unknown argument (bad-argument)"))
            peerCopyCancel.ExitCodes.Add(Ex(11, "not running"))
            peerCopyCancel.Examples.Add(Sample("remote",
                "{""v"":1,""verb"":""share peer-copy-cancel"",""args"":{""job-id"":""pc-1""}}",
                "status done, exit 0, cancelled true or false"))
            m.Commands.Add(peerCopyCancel)

            Dim diskList As New AppManifestCommand With {
                .Name = "disk list", .Summary = "Say whether shared FileDO .fdd disks can be served on this PC, why not, and list them.",
                .Synopsis = "disk list [--json] [--result <path>]", .ColdStart = "refuse", .Risk = AppCommandRisk.ReadsUserData,
                .TimeoutMs = 10000, .Idempotent = True, .Since = DiskListSince}
            diskList.Args.Add(JsonArg())
            diskList.Args.Add(ResultArg("write the returned data to this file, whole"))
            diskList.Returns.Add(Ret("available", "bool", "true when the sharing worker can serve .fdd disks now"))
            diskList.Returns.Add(Ret("reason", "string", "why disk sharing is not available, as the sharing worker words it; empty when available"))
            diskList.Returns.Add(Ret("disks", "array", "one object per shared disk: path, name, state, holder, readOnly, autostart and error (empty when the disk has none); no password, PIN or key"))
            diskList.ExitCodes.Add(Ex(0, "answered, disk sharing available or not"))
            diskList.ExitCodes.Add(Ex(1, "the sharing worker did not answer"))
            diskList.ExitCodes.Add(Ex(11, "not running"))
            diskList.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            diskList.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'disk list --result C:\temp\disks.json' -Wait; Get-Content C:\temp\disks.json -Raw | ConvertFrom-Json",
                "an object with available, reason and a disks array"))
            m.Commands.Add(diskList)

            Dim scheduleList As New AppManifestCommand With {
                .Name = "schedule list", .Summary = "List the scheduled file operations with their next run and their last result; with no manager running the program reads the operations, answers and exits, starting no scheduler.",
                .Synopsis = "schedule list [--json] [--result <path>]", .ColdStart = "oneshot", .Risk = AppCommandRisk.ReadsUserData,
                .TimeoutMs = 5000, .Idempotent = True, .Since = "1.1", .Remote = AppManifestRemote.Grant(ExchangeSince)}
            scheduleList.Args.Add(JsonArg())
            scheduleList.Args.Add(ResultArg("write the returned data to this file, whole"))
            scheduleList.Returns.Add(Ret("operations", "array", "one object per scheduled operation: id (a GUID), name, action (" & ActionCopy & ", " & ActionMove & ", " &
                                                                ActionDelete & ", " & ActionArchive & ", " & ActionFillFreeSpace & ", " & ActionBackup & " or " & ActionUnknown &
                                                                "), source (source folder or resource label), destination (destination folder or resource label, empty string when the action has none), enabled (bool), startTime (daily anchor time in 24-hour HH:mm local wall clock), intervalMinutes (int, repeat interval in minutes), nextRun (ISO 8601 with the offset, or null while the operation is off or parked) and lastResult (" &
                                                                ResultNone & ", " & ResultOk & ", " & ResultFailed & ", " & ResultRefused & ", " & ResultWall & ", " & ResultCancelled &
                                                                ", " & ResultSkipped & " or " & ResultUnknown & "); for backup operations, also retention (" & RetentionGenerations & ", " &
                                                                RetentionKeepDays & " or " & RetentionKeepDaysMonthly & "), keep (int, when generations) or keepDays (int, when dated), " &
                                                                "keepMonthly (bool), skipLinks (bool), and excludeDirs/excludeFiles (string, semicolon-separated, when set); no file name, credential or error text"))
            scheduleList.ExitCodes.Add(Ex(0, "answered"))
            scheduleList.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            scheduleList.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'schedule list --result C:\temp\ops.json' -Wait; Get-Content C:\temp\ops.json -Raw | ConvertFrom-Json",
                "an object with an operations array"))
            m.Commands.Add(scheduleList)

            Dim exchangeStatus As New AppManifestCommand With {
                .Name = "exchange status", .Summary = "Say what the exchange client last knew about its server; no network call is made. With no manager running the program reads whether an account is set up, answers (state " & ExchangeStopped & ", no request waiting) and exits.",
                .Synopsis = "exchange status [--json] [--result <path>]", .ColdStart = "oneshot", .TimeoutMs = 5000,
                .Idempotent = True, .Since = "1.1", .Remote = AppManifestRemote.Grant(ExchangeSince)}
            exchangeStatus.Args.Add(JsonArg())
            exchangeStatus.Args.Add(ResultArg("write the returned data to this file, whole"))
            exchangeStatus.Returns.Add(Ret("accountConfigured", "bool", "whether an exchange account is set up on this PC"))
            exchangeStatus.Returns.Add(Ret("state", "string", "the last known state of the connection: " & ExchangeNotConfigured & ", " & ExchangeConnecting & ", " &
                                                              ExchangeOnline & ", " & ExchangeReconnecting & ", " & ExchangeSignInAgain & ", " & ExchangePinMismatch & ", " &
                                                              ExchangeUpdateNeeded & ", " & ExchangeDefect & " or " & ExchangeStopped & "; no account name, device id, key, token or certificate fingerprint"))
            exchangeStatus.Returns.Add(Ret("pendingRequests", "int", "how many requests of other programs to share a folder wait for the person's answer in the manager"))
            exchangeStatus.Returns.Add(Ret("connected", "bool", "true while a live exchange server control stream is open (welcome received), else false (REMOTE-CONTROL 0.23 rule 29)"))
            exchangeStatus.Returns.Add(Ret("server", "string", "server endpoint as <host>:<port> (IPv6 in square brackets); when disconnected, the configured server it would connect to; empty when none"))
            exchangeStatus.Returns.Add(Ret("since", "string", "UTC ISO 8601 session start ending in Z; empty while disconnected or unknown"))
            exchangeStatus.Returns.Add(Ret("functions", "string", "comma-separated active function tokens without spaces (commands, share, broadcast, cast, clipboard, schedules); empty when none"))
            exchangeStatus.ExitCodes.Add(Ex(0, "answered"))
            exchangeStatus.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'exchange status --result C:\temp\ex.json' -Wait; Get-Content C:\temp\ex.json -Raw | ConvertFrom-Json",
                "an object with accountConfigured, state, pendingRequests, connected, server, since and functions"))
            m.Commands.Add(exchangeStatus)

            Dim exchangeDevices As New AppManifestCommand With {
                .Name = "exchange devices", .Summary = "List the devices of this PC's exchange account from what the running manager already knows, with no extra network call; reports when the control stream is down.",
                .Synopsis = "exchange devices [--json] [--result <path>]", .ColdStart = "refuse", .Risk = AppCommandRisk.ReadsUserData,
                .TimeoutMs = 5000, .Idempotent = True, .Since = AccountPageSince}
            exchangeDevices.Args.Add(JsonArg())
            exchangeDevices.Args.Add(ResultArg("write the returned data to this file, whole"))
            exchangeDevices.Returns.Add(Ret("state", "string", "the last known state of the connection: " & ExchangeConnecting & ", " &
                                                               ExchangeOnline & ", " & ExchangeReconnecting & ", " & ExchangeSignInAgain & ", " &
                                                               ExchangePinMismatch & ", " & ExchangeUpdateNeeded & ", " & ExchangeDefect & " or " & ExchangeStopped))
            exchangeDevices.Returns.Add(Ret("streamOnline", "bool", "true when the control stream is online and the directory is current"))
            exchangeDevices.Returns.Add(Ret("devices", "array", "one object per device when online: deviceId, name, product, online (bool), lastSeen (ISO 8601 UTC or null), thisDevice (bool), linked (bool) and optional circleEpoch (int when linked); no key, token, secret, server or login"))
            exchangeDevices.ExitCodes.Add(Ex(0, "answered"))
            exchangeDevices.ExitCodes.Add(Ex(10, "unknown option"))
            exchangeDevices.ExitCodes.Add(Ex(11, "not running, no exchange account is set up, or the exchange is not part of this installation"))
            exchangeDevices.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            exchangeDevices.ExitCodes.Add(Ex(15, "the control stream is down"))
            exchangeDevices.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'exchange devices --json' -Wait",
                "the device list of this account as JSON"))
            m.Commands.Add(exchangeDevices)

            ' --- the exchange account by command (ticket FMSWIN-0746, since 1.9): local only, never remote ---
            Dim signIn As New AppManifestCommand With {
                .Name = "exchange sign-in", .Summary = "Sign this device in to an exchange account, or register a new account when the connection string carries an invitation or --invitation-word-file is given. The server's certificate is checked before anything of the account is sent; the shared folders are not published.",
                .Synopsis = "exchange sign-in (--server <host:port> | --connection-file <path>) [--login <name>] (--secret-file <path> | --secret-stdin) [--code | --invitation-word-file <path>] [--fingerprint <SHA256:..>] [--device-name <text>] [--autostart] [--replace] [--json] [--result <path>]",
                .ColdStart = "start", .Risk = AppCommandRisk.LeavesMachine,
                .TimeoutMs = 60000, .Idempotent = True, .Since = AccountSince}
            signIn.Args.Add(New AppManifestArg With {.Name = "server", .Kind = "string", .Required = False,
                                                 .Description = "address of the exchange server, host:port; needs --login"})
            signIn.Args.Add(New AppManifestArg With {.Name = "connection-file", .Kind = "path", .Required = False,
                                                 .Description = "a UTF-8 file with one connection string (FMSEXCH..), as the server or another device gives it; an invitation in it registers a new account"})
            signIn.Args.Add(New AppManifestArg With {.Name = "login", .Kind = "string", .Required = False,
                                                 .Description = "account name; may be left out when the connection string carries it"})
            signIn.Args.Add(New AppManifestArg With {.Name = "secret-file", .Kind = "path", .Required = False,
                                                 .Description = "a UTF-8 file with the password (the new account's password when registering) or, with --code, the one-time code; read once, never logged and never returned"})
            signIn.Args.Add(New AppManifestArg With {.Name = "secret-stdin", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                                                 .Description = "read the password or one-time code once from redirected standard input (UTF-8, single trailing LF/CRLF trimmed); mutually exclusive with --secret-file"})
            signIn.Args.Add(New AppManifestArg With {.Name = "code", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                                                 .Description = "the secret holds a one-time code shown on another device of the account, not the password"})
            signIn.Args.Add(New AppManifestArg With {.Name = "invitation-word-file", .Kind = "path", .Required = False,
                                                 .Description = "a UTF-8 file with the shared invitation word to register a new account; cannot be combined with --code or a connection string that carries an invitation; read once, never logged and never returned"})
            signIn.Args.Add(New AppManifestArg With {.Name = "fingerprint", .Kind = "string", .Required = False,
                                                 .Description = "the server certificate you expect, SHA256:.. as the server shows it; needed when the certificate is not one the system trusts and the connection string does not name it"})
            signIn.Args.Add(New AppManifestArg With {.Name = "device-name", .Kind = "string", .Required = False,
                                                 .Description = "name of this device in the account; <computer> (FMS Share) when left out"})
            signIn.Args.Add(New AppManifestArg With {.Name = "autostart", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                                                 .Description = "start the Share Manager when the user signs in to Windows, so the device stays connected"})
            signIn.Args.Add(New AppManifestArg With {.Name = "replace", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                                                 .Description = "leave the account this device is signed in to now; without it a different server or login is refused"})
            signIn.Args.Add(JsonArg())
            signIn.Args.Add(ResultArg("write the returned data to this file, whole"))
            signIn.OneOf.Add({"server", "connection-file"})
            signIn.OneOf.Add({"secret-file", "secret-stdin"})
            signIn.Returns.Add(Ret("outcome", "string", AccountSignedIn & ", " & AccountRegistered & ", " & AccountAlready & " (this device is already in that account, nothing was sent) or " &
                                                        AccountUntrusted & " (refused: the certificate is not the one named, or none was named)"))
            signIn.Returns.Add(Ret("fingerprint", "string", "only with " & AccountUntrusted & ": the certificate the server presented, for the caller to compare and pass in --fingerprint"))
            signIn.ExitCodes.Add(Ex(0, "signed in, registered, or already in that account"))
            signIn.ExitCodes.Add(Ex(1, "the server refused the sign-in, or the program could not be started"))
            signIn.ExitCodes.Add(Ex(2, "not proven: the program may still be working"))
            signIn.ExitCodes.Add(Ex(10, "invalid or missing option, untrusted-cert (certificate needs --fingerprint or does not match), or another account needs --replace"))
            signIn.ExitCodes.Add(Ex(11, "a named file cannot be read, a question or a dialog is open in the running program, or the exchange is not part of this installation"))
            signIn.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            signIn.ExitCodes.Add(Ex(15, "the server could not be reached"))
            signIn.Examples.Add(Sample("powershell",
                "(Start-Process .\" & ExeName & " -ArgumentList 'exchange sign-in --server media.example.org:443 --login anna --secret-file C:\temp\pass.txt --autostart' -Wait -PassThru).ExitCode",
                "0 when this device is in the account"))
            m.Commands.Add(signIn)

            Dim signOut As New AppManifestCommand With {
                .Name = "exchange sign-out", .Summary = "Sign this device out of its exchange account: the server forgets the device, this PC forgets the account.",
                .Synopsis = "exchange sign-out --yes [--json] [--result <path>]",
                .ColdStart = "start", .Risk = AppCommandRisk.LeavesMachine,
                .TimeoutMs = 60000, .Idempotent = True, .Since = AccountSince}
            signOut.Args.Add(New AppManifestArg With {.Name = "yes", .Kind = "bool", .Required = True,
                                                  .Description = "consent: signing in again needs the password"})
            signOut.Args.Add(JsonArg())
            signOut.Args.Add(ResultArg("write the returned data to this file, whole"))
            signOut.Returns.Add(Ret("outcome", "string", AccountSignedOut & " or " & AccountNone & " (no account was set up)"))
            signOut.Returns.Add(Ret("serverTold", "bool", "false when the server could not be told: the device stays in the account's list until another device removes it"))
            signOut.ExitCodes.Add(Ex(0, "no account is set up on this PC any more"))
            signOut.ExitCodes.Add(Ex(1, "the program could not be started"))
            signOut.ExitCodes.Add(Ex(2, "not proven: the program may still be working"))
            signOut.ExitCodes.Add(Ex(10, "no --yes given"))
            signOut.ExitCodes.Add(Ex(11, "a question or a dialog is open in the running program, or the exchange is not part of this installation"))
            signOut.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            signOut.Examples.Add(Sample("powershell",
                "(Start-Process .\" & ExeName & " -ArgumentList 'exchange sign-out --yes' -Wait -PassThru).ExitCode",
                "0 when this PC holds no account"))
            m.Commands.Add(signOut)

            ' --- the rest of the exchange account page by command (ticket FMSWIN-0753, since 1.13): local only, never remote ---
            Dim deviceRemove As New AppManifestCommand With {
                .Name = "exchange device-remove", .Summary = "Remove another device from this PC's exchange account and, when inside a personal access circle, rotate the circle secret to epoch + 1. Naming this device is refused (use exchange sign-out); an ambiguous device name is refused without guessing.",
                .Synopsis = "exchange device-remove --device <name-or-id> --yes [--json] [--result <path>]",
                .ColdStart = "start", .Risk = AppCommandRisk.LeavesMachine,
                .TimeoutMs = 60000, .Idempotent = True, .Since = AccountPageSince}
            deviceRemove.Args.Add(New AppManifestArg With {.Name = "device", .Kind = "string", .Required = True,
                                                       .Description = "name or device id of another device in this account, as exchange devices lists it"})
            deviceRemove.Args.Add(New AppManifestArg With {.Name = "yes", .Kind = "bool", .Required = True,
                                                       .Description = "consent: the removed device loses access to the account until it signs in again"})
            deviceRemove.Args.Add(JsonArg())
            deviceRemove.Args.Add(ResultArg("write the returned data to this file, whole"))
            deviceRemove.Returns.Add(Ret("outcome", "string", AccountDeviceRemoved))
            deviceRemove.Returns.Add(Ret("deviceId", "string", "id of the removed device"))
            deviceRemove.Returns.Add(Ret("name", "string", "name of the removed device"))
            deviceRemove.Returns.Add(Ret("circleRotated", "bool", "true when a personal access circle secret was rotated after revocation"))
            deviceRemove.Returns.Add(Ret("circleEpoch", "int", "new circle epoch when circleRotated is true"))
            deviceRemove.ExitCodes.Add(Ex(0, "the device was removed from the account"))
            deviceRemove.ExitCodes.Add(Ex(1, "the program could not be started"))
            deviceRemove.ExitCodes.Add(Ex(2, "not proven: the program may still be working"))
            deviceRemove.ExitCodes.Add(Ex(10, "invalid or missing option, no --yes given, this device was named, or the name matches more than one device"))
            deviceRemove.ExitCodes.Add(Ex(11, "no exchange account is set up, the device was not found, a question or a dialog is open in the running program, or the exchange is not part of this installation"))
            deviceRemove.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            deviceRemove.ExitCodes.Add(Ex(15, "the control stream is down or the server did not accept the removal"))
            deviceRemove.Examples.Add(Sample("powershell",
                "(Start-Process .\" & ExeName & " -ArgumentList 'exchange device-remove --device Phone-1 --yes' -Wait -PassThru).ExitCode",
                "0 when Phone-1 is removed from the account"))
            m.Commands.Add(deviceRemove)

            Dim passwordChange As New AppManifestCommand With {
                .Name = "exchange password-change", .Summary = "Change the exchange account password over this device's live control stream. Password rules are checked before anything is sent; this PC stays signed in and the account's other devices must sign in again.",
                .Synopsis = "exchange password-change --secret-file <path> --new-secret-file <path> --yes [--json] [--result <path>]",
                .ColdStart = "start", .Risk = AppCommandRisk.LeavesMachine,
                .TimeoutMs = 60000, .Idempotent = False, .Since = AccountPageSince}
            passwordChange.Args.Add(New AppManifestArg With {.Name = "secret-file", .Kind = "path", .Required = True,
                                                         .Description = "a UTF-8 file with the current password; read once, never logged and never returned"})
            passwordChange.Args.Add(New AppManifestArg With {.Name = "new-secret-file", .Kind = "path", .Required = True,
                                                         .Description = "a UTF-8 file with the new password; read once, never logged and never returned"})
            passwordChange.Args.Add(New AppManifestArg With {.Name = "yes", .Kind = "bool", .Required = True,
                                                         .Description = "consent: the account's other devices will be signed out and must sign in again"})
            passwordChange.Args.Add(JsonArg())
            passwordChange.Args.Add(ResultArg("write the returned data to this file, whole"))
            passwordChange.Returns.Add(Ret("outcome", "string", AccountPasswordChanged))
            passwordChange.Returns.Add(Ret("otherDevicesSignInAgain", "bool", "true: this PC stays signed in and the account's other devices must sign in again"))
            passwordChange.ExitCodes.Add(Ex(0, "password changed; other devices must sign in again"))
            passwordChange.ExitCodes.Add(Ex(1, "the server refused the password change, or the program could not be started"))
            passwordChange.ExitCodes.Add(Ex(2, "not proven: the program may still be working"))
            passwordChange.ExitCodes.Add(Ex(10, "invalid or missing option, no --yes given, or the new password fails the password policy"))
            passwordChange.ExitCodes.Add(Ex(11, "a named secret file cannot be read, no exchange account is set up, a question or a dialog is open in the running program, or the exchange is not part of this installation"))
            passwordChange.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            passwordChange.ExitCodes.Add(Ex(15, "the control stream is down"))
            passwordChange.Examples.Add(Sample("powershell",
                "(Start-Process .\" & ExeName & " -ArgumentList 'exchange password-change --secret-file C:\temp\old.txt --new-secret-file C:\temp\new.txt --yes' -Wait -PassThru).ExitCode",
                "0 when the password changed"))
            m.Commands.Add(passwordChange)

            Dim accountDelete As New AppManifestCommand With {
                .Name = "exchange account-delete", .Summary = "Permanently delete the exchange account this PC is signed in to and disconnect all its devices. Nothing is cleared locally unless the server confirmed the deletion; local files stay.",
                .Synopsis = "exchange account-delete --secret-file <path> --yes [--json] [--result <path>]",
                .ColdStart = "start", .Risk = AppCommandRisk.LeavesMachine,
                .TimeoutMs = 60000, .Idempotent = False, .Since = AccountPageSince}
            accountDelete.Args.Add(New AppManifestArg With {.Name = "secret-file", .Kind = "path", .Required = True,
                                                        .Description = "a UTF-8 file with the account password; read once, never logged and never returned"})
            accountDelete.Args.Add(New AppManifestArg With {.Name = "yes", .Kind = "bool", .Required = True,
                                                        .Description = "consent: permanently delete the exchange account and disconnect all its devices"})
            accountDelete.Args.Add(JsonArg())
            accountDelete.Args.Add(ResultArg("write the returned data to this file, whole"))
            accountDelete.Returns.Add(Ret("outcome", "string", AccountDeleted & " or " & AccountCleanupIncomplete & " (deleted on the server, local cleanup unfinished)"))
            accountDelete.Returns.Add(Ret("localCleared", "bool", "true when all local account data was cleared after server confirmation"))
            accountDelete.ExitCodes.Add(Ex(0, "the server confirmed account deletion and local account state is cleared"))
            accountDelete.ExitCodes.Add(Ex(1, "the server refused the deletion, local cleanup did not finish after server confirmation, or the program could not be started"))
            accountDelete.ExitCodes.Add(Ex(2, "not proven: the program may still be working"))
            accountDelete.ExitCodes.Add(Ex(10, "invalid or missing option, or no --yes given"))
            accountDelete.ExitCodes.Add(Ex(11, "the secret file cannot be read, no exchange account is set up, a question or a dialog is open in the running program, or the exchange is not part of this installation"))
            accountDelete.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            accountDelete.ExitCodes.Add(Ex(15, "the control stream is down or the server did not confirm deletion; nothing was cleared locally"))
            accountDelete.Examples.Add(Sample("powershell",
                "(Start-Process .\" & ExeName & " -ArgumentList 'exchange account-delete --secret-file C:\temp\pass.txt --yes' -Wait -PassThru).ExitCode",
                "0 when the account is deleted"))
            m.Commands.Add(accountDelete)

            Dim pairingCode As New AppManifestCommand With {
                .Name = "exchange pairing-code", .Summary = "Request a one-time pairing code for another device and write it to the file named by --out only; the code never appears in returned data, logs or screen text. Pass that file to exchange sign-in --code --secret-file on the other device.",
                .Synopsis = "exchange pairing-code --out <path> [--overwrite] [--json] [--result <path>]",
                .ColdStart = "start", .Risk = AppCommandRisk.LeavesMachine,
                .TimeoutMs = 60000, .Idempotent = False, .Since = AccountPageSince}
            pairingCode.Args.Add(New AppManifestArg With {.Name = "out", .Kind = "path", .Required = True,
                                                      .Description = "file to write the one-time code to (UTF-8); its parent folder must already exist and an existing file is kept unless --overwrite is given"})
            pairingCode.Args.Add(New AppManifestArg With {.Name = "overwrite", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                                                      .Description = "replace the file named by --out when it already exists"})
            pairingCode.Args.Add(JsonArg())
            pairingCode.Args.Add(ResultArg("write the returned data to this file, whole"))
            pairingCode.Returns.Add(Ret("outcome", "string", AccountPairingCodeWritten))
            pairingCode.Returns.Add(Ret("expiresAt", "string", "UTC expiry time as the server reported it; never carries the code"))
            pairingCode.ExitCodes.Add(Ex(0, "one-time code written to --out"))
            pairingCode.ExitCodes.Add(Ex(1, "the server refused the request, writing --out failed, or the program could not be started"))
            pairingCode.ExitCodes.Add(Ex(2, "not proven: the program may still be working"))
            pairingCode.ExitCodes.Add(Ex(10, "invalid or missing --out"))
            pairingCode.ExitCodes.Add(Ex(11, "no exchange account is set up, the folder of --out does not exist, the file exists without --overwrite (reason exists), a question or a dialog is open in the running program, or the exchange is not part of this installation"))
            pairingCode.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            pairingCode.ExitCodes.Add(Ex(13, "no space on the target disk"))
            pairingCode.ExitCodes.Add(Ex(15, "the control stream is down or the server did not answer"))
            pairingCode.Examples.Add(Sample("powershell",
                "(Start-Process .\" & ExeName & " -ArgumentList 'exchange pairing-code --out C:\temp\code.txt' -Wait -PassThru).ExitCode",
                "0 and C:\temp\code.txt holds the one-time code"))
            m.Commands.Add(pairingCode)

            ' --- personal access circle linking and local mode (FMSWIN-1320, REMOTE-CONTROL 0.29 rule 36, since 1.31): local only, never remote ---
            Dim exchangeLink As New AppManifestCommand With {
                .Name = "exchange link", .Summary = "Create a one-time 600 s personal-access link file (--out) or link this device into a circle from a link file (--from). The link secret never appears in output, data, events or logs.",
                .Synopsis = "exchange link (--out <file> [--overwrite] | --from <file> [--device-name <text>]) [--json] [--result <path>]",
                .ColdStart = "start", .Risk = AppCommandRisk.LeavesMachine,
                .TimeoutMs = 60000, .Idempotent = False, .Since = PersonalModeSince}
            exchangeLink.Args.Add(New AppManifestArg With {.Name = "out", .Kind = "path", .Required = False,
                                                       .Description = "file to write a one-time FMSLINK1: link to (UTF-8, current-user-only ACL); parent folder must exist and an existing file is refused without --overwrite"})
            exchangeLink.Args.Add(New AppManifestArg With {.Name = "overwrite", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                                                       .Description = "replace the file named by --out when it already exists"})
            exchangeLink.Args.Add(New AppManifestArg With {.Name = "from", .Kind = "path", .Required = False,
                                                       .Description = "UTF-8 .fmslink file (max 4096 bytes) holding one FMSLINK1: invitation to enroll and link this device in personal mode"})
            exchangeLink.Args.Add(New AppManifestArg With {.Name = "device-name", .Kind = "string", .Required = False,
                                                       .Description = "visible name of this device when linking with --from; <computer> (FMS Share) when left out"})
            exchangeLink.Args.Add(JsonArg())
            exchangeLink.Args.Add(ResultArg("write the returned data to this file, whole"))
            exchangeLink.OneOf.Add({"out", "from"})
            exchangeLink.Returns.Add(Ret("outcome", "string", AccountLinkWritten & " or " & AccountLinked))
            exchangeLink.Returns.Add(Ret("expiresAt", "string", "with --out: UTC expiry time of the one-time link"))
            exchangeLink.Returns.Add(Ret("linkIdHash", "string", "first 8 lower-case hex characters of SHA-256(UTF8(linkId))"))
            exchangeLink.Returns.Add(Ret("mode", "string", "with --from: target access mode set after linking (" & ModePersonal & ")"))
            exchangeLink.Returns.Add(Ret("circleEpoch", "int", "with --from: committed circle epoch"))
            exchangeLink.ExitCodes.Add(Ex(0, "link file written or device linked into the circle"))
            exchangeLink.ExitCodes.Add(Ex(1, "linking or writing failed, or the program could not be started"))
            exchangeLink.ExitCodes.Add(Ex(2, "not proven: the program may still be working"))
            exchangeLink.ExitCodes.Add(Ex(10, "invalid, missing or conflicting option, expired or malformed link file, or untrusted-cert"))
            exchangeLink.ExitCodes.Add(Ex(11, "missing input file, missing parent folder of --out, existing file without --overwrite (reason exists), no account set up, busy, or exchange unavailable"))
            exchangeLink.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            exchangeLink.ExitCodes.Add(Ex(13, "no space on the target disk"))
            exchangeLink.ExitCodes.Add(Ex(14, "could not read or write the link file"))
            exchangeLink.ExitCodes.Add(Ex(15, "the exchange server could not be reached or does not offer circle"))
            exchangeLink.Examples.Add(Sample("powershell",
                "(Start-Process .\" & ExeName & " -ArgumentList 'exchange link --out C:\temp\device.fmslink' -Wait -PassThru).ExitCode",
                "0 and C:\temp\device.fmslink holds the one-time link"))
            exchangeLink.Examples.Add(Sample("powershell",
                "(Start-Process .\" & ExeName & " -ArgumentList 'exchange link --from C:\temp\device.fmslink --device-name PC-2' -Wait -PassThru).ExitCode",
                "0 when this device joined the circle in personal mode"))
            m.Commands.Add(exchangeLink)

            Dim exchangeMode As New AppManifestCommand With {
                .Name = "exchange mode", .Summary = "Switch this program's local target access mode between personal and strict. Widening to personal requires --yes; switching to strict restores preserved per-command grants.",
                .Synopsis = "exchange mode personal --yes | strict [--yes] [--json] [--result <path>]",
                .ColdStart = "start", .Risk = AppCommandRisk.LeavesMachine,
                .TimeoutMs = 30000, .Idempotent = True, .Since = PersonalModeSince}
            exchangeMode.Args.Add(New AppManifestArg With {.Name = "mode", .Kind = "enum", .Required = True, .Positional = True,
                                                       .Values = New List(Of String) From {ModePersonal, ModeStrict},
                                                       .Description = "target access mode: personal or strict"})
            exchangeMode.Args.Add(New AppManifestArg With {.Name = "yes", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                                                       .Description = "consent: required when widening to personal mode"})
            exchangeMode.Args.Add(JsonArg())
            exchangeMode.Args.Add(ResultArg("write the returned data to this file, whole"))
            exchangeMode.Returns.Add(Ret("mode", "string", "target access mode now (" & ModePersonal & " or " & ModeStrict & ")"))
            exchangeMode.Returns.Add(Ret("changed", "bool", "true when the stored mode changed"))
            exchangeMode.ExitCodes.Add(Ex(0, "mode applied or already set"))
            exchangeMode.ExitCodes.Add(Ex(1, "the mode could not be stored, or the program could not be started"))
            exchangeMode.ExitCodes.Add(Ex(2, "not proven: the program may still be working"))
            exchangeMode.ExitCodes.Add(Ex(10, "invalid mode or missing --yes when switching to personal"))
            exchangeMode.ExitCodes.Add(Ex(11, "a question or a dialog is open in the running program"))
            exchangeMode.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            exchangeMode.Examples.Add(Sample("powershell",
                "(Start-Process .\" & ExeName & " -ArgumentList 'exchange mode personal --yes' -Wait -PassThru).ExitCode",
                "0 and local access mode is personal"))
            exchangeMode.Examples.Add(Sample("powershell",
                "(Start-Process .\" & ExeName & " -ArgumentList 'exchange mode strict' -Wait -PassThru).ExitCode",
                "0 and local access mode is strict"))
            m.Commands.Add(exchangeMode)

            ' --- targeted sealed file transfer (ticket FMSWIN-0801, DEVICE-EXCHANGE 1.36 items HT-HZ, since 1.22): local only, except
            ' `file send`, which another device may ask since 1.26 (FMSWIN-0914) - `file queue` and `file cancel` stay local ---
            Dim fileSend As New AppManifestCommand With {
                .Name = "file send", .Summary = "Send one or more local files directly and end-to-end sealed to a named device of this exchange account, without touching any shared folder or the clipboard.",
                .Synopsis = "file send --device <name-or-id> --file <path> [--file <path>..] [--wait] [--timeout <seconds>] [--json] [--result <path>]",
                .ColdStart = "refuse", .Risk = AppCommandRisk.LeavesMachine,
                .TimeoutMs = 60000, .Idempotent = False, .Since = FileTransferSince,
                .Remote = AppManifestRemote.Grant(FileSendRemoteSince)}
            fileSend.Args.Add(New AppManifestArg With {.Name = "device", .Kind = "string", .Required = True,
                                                   .Description = "target device ID or display name (case-insensitive exact match or unambiguous substring)"})
            fileSend.Args.Add(New AppManifestArg With {.Name = "file", .Kind = "path", .Required = True,
                                                   .Description = "file on the sending machine (repeat --file for up to 100 files in one transfer; folders are refused; a request from another device names one file by its full path)"})
            fileSend.Args.Add(AppCommandsProtocol.MarkLocalOnly(New AppManifestArg With {.Name = "wait", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                                                   .Description = "wait until the receiving device downloads and acknowledges the transfer, or it is cancelled (local command line only)"}))
            fileSend.Args.Add(AppCommandsProtocol.MarkLocalOnly(New AppManifestArg With {.Name = "timeout", .Kind = "int", .Required = False, .DefaultValue = AppJsonValue.Number(300),
                                                   .Description = "maximum wait time in seconds when --wait is given (1..86400; default 300; local command line only)"}))
            fileSend.Args.Add(JsonArg())
            fileSend.Args.Add(ResultArg("write the returned data to this file, whole"))
            fileSend.Returns.Add(Ret("outcome", "string", OutcomeStored & ", " & OutcomeDelivered & ", " & OutcomeCancelled & " or " & OutcomeTimedOut))
            fileSend.Returns.Add(Ret("transferId", "string", "unique 22-character transfer identifier"))
            fileSend.Returns.Add(Ret("targetDeviceId", "string", "resolved recipient device identifier"))
            fileSend.Returns.Add(Ret("targetDeviceName", "string", "resolved recipient device display name"))
            fileSend.Returns.Add(Ret("fileCount", "int", "number of files sealed into the transfer"))
            fileSend.Returns.Add(Ret("clearBytes", "int", "total plaintext bytes across the sent files"))
            fileSend.Returns.Add(Ret("sealedBytes", "int", "total sealed wire bytes stored on the server"))
            fileSend.Returns.Add(Ret("storedAt", "string", "UTC RFC 3339 timestamp when the server accepted the transfer"))
            fileSend.ExitCodes.Add(Ex(0, "stored on the server (or delivered when --wait is given)"))
            fileSend.ExitCodes.Add(Ex(1, "the server refused the transfer, the receiver is missing the file-inbox role or key, or the transfer was cancelled"))
            fileSend.ExitCodes.Add(Ex(2, "not proven: the program may still be working"))
            fileSend.ExitCodes.Add(Ex(10, "invalid or missing --device, --file or --timeout, or more than 100 files"))
            fileSend.ExitCodes.Add(Ex(11, "not running, no exchange account, target device not found/ambiguous, or source file missing"))
            fileSend.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            fileSend.ExitCodes.Add(Ex(13, "transfer exceeds server size or account quota limits"))
            fileSend.ExitCodes.Add(Ex(15, "the control stream is down, the server does not support file transfers, or the server did not answer"))
            fileSend.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'file send --device Phone --file C:\temp\photo.jpg --wait --json' -Wait",
                "seals and sends photo.jpg to Phone and waits for delivery"))
            m.Commands.Add(fileSend)

            Dim fileQueue As New AppManifestCommand With {
                .Name = "file queue", .Summary = "List outgoing targeted file transfers sent by this device (stored by default, or all stages with --all).",
                .Synopsis = "file queue [--all] [--json] [--result <path>]",
                .ColdStart = "refuse", .Risk = AppCommandRisk.ReadsUserData,
                .TimeoutMs = 15000, .Idempotent = True, .Since = FileTransferSince}
            fileQueue.Args.Add(New AppManifestArg With {.Name = "all", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                                                    .Description = "include delivered and cancelled transfers alongside stored ones"})
            fileQueue.Args.Add(JsonArg())
            fileQueue.Args.Add(ResultArg("write the returned data to this file, whole"))
            fileQueue.Returns.Add(Ret("transfers", "array", "outgoing transfer entries: transferId, targetDeviceId, targetDeviceName, stage, sealedBytes, clearBytes, fileNames, storedAt, updatedAt, expiresAt"))
            fileQueue.ExitCodes.Add(Ex(0, "answered"))
            fileQueue.ExitCodes.Add(Ex(1, "the server refused the request"))
            fileQueue.ExitCodes.Add(Ex(10, "unknown option"))
            fileQueue.ExitCodes.Add(Ex(11, "not running or no exchange account is set up"))
            fileQueue.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            fileQueue.ExitCodes.Add(Ex(15, "the control stream is down or the server does not support file transfers"))
            fileQueue.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'file queue --json' -Wait",
                "lists pending outgoing transfers from this device"))
            m.Commands.Add(fileQueue)

            Dim fileCancel As New AppManifestCommand With {
                .Name = "file cancel", .Summary = "Cancel a queued outgoing file transfer and erase its sealed payload from the exchange server.",
                .Synopsis = "file cancel <transfer-id> [--json] [--result <path>]",
                .ColdStart = "refuse", .Risk = AppCommandRisk.LeavesMachine,
                .TimeoutMs = 15000, .Idempotent = True, .Since = FileTransferSince}
            fileCancel.Args.Add(New AppManifestArg With {.Name = "transfer-id", .Kind = "string", .Required = True, .Positional = True,
                                                     .Description = "22-character transfer identifier reported by file send or file queue"})
            fileCancel.Args.Add(JsonArg())
            fileCancel.Args.Add(ResultArg("write the returned data to this file, whole"))
            fileCancel.Returns.Add(Ret("outcome", "string", OutcomeCancelled))
            fileCancel.Returns.Add(Ret("transferId", "string", "cancelled transfer identifier"))
            fileCancel.ExitCodes.Add(Ex(0, "cancelled on the server"))
            fileCancel.ExitCodes.Add(Ex(1, "not permitted or protocol failure"))
            fileCancel.ExitCodes.Add(Ex(10, "missing or invalid <transfer-id>"))
            fileCancel.ExitCodes.Add(Ex(11, "not running, no exchange account is set up, or transfer was not found"))
            fileCancel.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            fileCancel.ExitCodes.Add(Ex(15, "the control stream is down or the server does not support file transfers"))
            fileCancel.Examples.Add(Sample("powershell",
                "(Start-Process .\" & ExeName & " -ArgumentList 'file cancel AbCdEfGhIjKlMnOpQrStUv --json' -Wait -PassThru).ExitCode",
                "0 when the queued transfer was cancelled and erased"))
            m.Commands.Add(fileCancel)

            ' The folder received files land in (ticket FMSWIN-0922, since 1.27): local only, never remote - it is a path of this PC.
            Dim receivedFolder As New AppManifestCommand With {
                .Name = "file received-folder", .Summary = "Name the folder received files land in: the one chosen on the Clipboard page, else the Downloads folder; with no manager running the program reads the setting, answers and exits.",
                .Synopsis = "file received-folder [--json] [--result <path>]", .ColdStart = "oneshot", .Risk = AppCommandRisk.ReadsUserData,
                .TimeoutMs = 5000, .Idempotent = True, .Since = ReceivedFolderSince}
            receivedFolder.Args.Add(JsonArg())
            receivedFolder.Args.Add(ResultArg("write the returned data to this file, whole"))
            receivedFolder.Returns.Add(Ret("folder", "string", "absolute path of the received-files folder, the Downloads default included; the folder is not checked for existence"))
            receivedFolder.ExitCodes.Add(Ex(0, "answered"))
            receivedFolder.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            receivedFolder.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'file received-folder --result C:\temp\received.json' -Wait; (Get-Content C:\temp\received.json -Raw | ConvertFrom-Json).folder",
                "the absolute folder"))
            m.Commands.Add(receivedFolder)

            ' --- a question with ready answers on another device (ticket FMSWIN-0803, REMOTE-CONTROL 0.25 rule 30, since 1.25):
            ' local only, never remote; the device's `device ask` / `device ask-cancel` verbs carry it ---
            Dim ask As New AppManifestCommand With {
                .Name = "exchange ask", .Summary = "Put a short question with two to four answers on other devices of this exchange account and return the answer pressed there. The device shows a notice with the answers as buttons; with several devices the first answer counts and the question leaves the others. The question travels end-to-end sealed. For yes, no or later only: never for what cannot be undone, a password or a permission.",
                .Synopsis = "exchange ask --device <name-or-id> [--device <name-or-id>..] --question <text> --option <text> --option <text> [--option <text>..] [--timeout <seconds>] [--default <text>] [--question-id <id>] [--stop-file <path>] [--json] [--result <path>]",
                .ColdStart = "refuse", .Risk = AppCommandRisk.LeavesMachine,
                .TimeoutMs = CommandBounds.MaxCompletionMs, .Idempotent = False, .Since = AskSince}
            ask.Args.Add(New AppManifestArg With {.Name = "device", .Kind = "string", .Required = True,
                                              .Description = "a device of this account that takes commands, by device id or name (case-insensitive exact match or unambiguous part of the name); repeat for several devices"})
            ask.Args.Add(New AppManifestArg With {.Name = "question", .Kind = "string", .Required = True,
                                              .Description = "the question, 1 to 200 characters of plain text; never a secret"})
            ask.Args.Add(New AppManifestArg With {.Name = "option", .Kind = "string", .Required = True,
                                              .Description = "one answer shown as a button, 1 to 40 characters; give it two to four times, each answer different"})
            ask.Args.Add(New AppManifestArg With {.Name = "timeout", .Kind = "int", .Required = False, .DefaultValue = AppJsonValue.Number(AskDefaultTimeoutSeconds),
                                              .Description = "how long the question waits for an answer, in seconds (10..480; default 300)"})
            ask.Args.Add(New AppManifestArg With {.Name = "default", .Kind = "string", .Required = False,
                                              .Description = "one of the answers, returned when nobody answers in time (outcome " & AskNoReply & ", defaulted true); the device records no reply"})
            ask.Args.Add(New AppManifestArg With {.Name = "question-id", .Kind = "string", .Required = False,
                                              .Description = "1 to 64 characters of A-Z, a-z, 0-9, _ and -, to withdraw the question with exchange ask-cancel; chosen by the program when left out"})
            ask.Args.Add(New AppManifestArg With {.Name = "stop-file", .Kind = "path", .Required = False,
                                              .Description = "withdraw the question as soon as this file exists"})
            ask.Args.Add(JsonArg())
            ask.Args.Add(ResultArg("write the returned data to this file, whole"))
            ask.Returns.Add(Ret("outcome", "string", AskAnswered & ", " & AskNoReply & " (nobody answered in time), " & AskUnreachable &
                                                     " (no device could be reached), " & AskWithdrawn & " or " & OutcomeFailed))
            ask.Returns.Add(Ret("answer", "string", "the answer pressed, or the --default answer when nobody answered; null otherwise"))
            ask.Returns.Add(Ret("index", "int", "0-based position of answer among the --option values; null when there is no answer"))
            ask.Returns.Add(Ret("defaulted", "bool", "true when answer is the --default answer because nobody answered in time"))
            ask.Returns.Add(Ret("questionId", "string", "the question id, for exchange ask-cancel"))
            ask.Returns.Add(Ret("deviceId", "string", "id of the device that answered; empty when none did"))
            ask.Returns.Add(Ret("deviceName", "string", "name of the device that answered; empty when none did"))
            ask.Returns.Add(Ret("devices", "array", "one object per asked device: deviceId, name, product and outcome (" & AskAnswered & ", " & AskNoReply & ", " &
                                                    AskWithdrawn & ", " & AskUnreachable & " or " & OutcomeFailed & "); no question text"))
            ask.ExitCodes.Add(Ex(0, "an answer was pressed, or nobody answered in time and --default was given"))
            ask.ExitCodes.Add(Ex(1, "the answer of the device could not be read"))
            ask.ExitCodes.Add(Ex(2, "nobody answered in time"))
            ask.ExitCodes.Add(Ex(10, "invalid or missing option: a question or an answer out of bounds, fewer than two or more than four different answers, --default not among them, or --timeout out of range"))
            ask.ExitCodes.Add(Ex(11, "not running, no exchange account, a device not found or ambiguous, or a question with this id is still waiting"))
            ask.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            ask.ExitCodes.Add(Ex(15, "none of the devices could be reached or takes questions"))
            ask.ExitCodes.Add(Ex(16, "the question was withdrawn (exchange ask-cancel or the stop file)"))
            ask.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'exchange ask --device Phone --question ""Which view?"" --option grid --option list --timeout 120 --json' -Wait",
                "the answer pressed on Phone, as JSON"))
            m.Commands.Add(ask)

            Dim askCancel As New AppManifestCommand With {
                .Name = "exchange ask-cancel", .Summary = "Withdraw a question that exchange ask put on other devices: the notice disappears and the waiting exchange ask ends with " & AskWithdrawn & ". With --device the withdrawal is also sent to those devices when this program no longer waits for the question.",
                .Synopsis = "exchange ask-cancel --question-id <id> [--device <name-or-id>..] [--json] [--result <path>]",
                .ColdStart = "refuse", .Risk = AppCommandRisk.LeavesMachine,
                .TimeoutMs = 60000, .Idempotent = True, .Since = AskSince}
            askCancel.Args.Add(New AppManifestArg With {.Name = "question-id", .Kind = "string", .Required = True,
                                                    .Description = "the question id exchange ask returned or was given"})
            askCancel.Args.Add(New AppManifestArg With {.Name = "device", .Kind = "string", .Required = False,
                                                    .Description = "a device to send the withdrawal to, by device id or name; repeat for several devices"})
            askCancel.Args.Add(JsonArg())
            askCancel.Args.Add(ResultArg("write the returned data to this file, whole"))
            askCancel.Returns.Add(Ret("outcome", "string", AskWithdrawn & " or " & AskNothingToWithdraw & " (no waiting question with this id here or on the named devices)"))
            askCancel.Returns.Add(Ret("questionId", "string", "the question id"))
            askCancel.Returns.Add(Ret("devices", "array", "one object per named device: deviceId, name, product and cancelled (bool, true when the device withdrew the question)"))
            askCancel.ExitCodes.Add(Ex(0, "answered: the question was withdrawn, or there was none to withdraw"))
            askCancel.ExitCodes.Add(Ex(10, "invalid or missing --question-id"))
            askCancel.ExitCodes.Add(Ex(11, "not running, no exchange account, or a device not found or ambiguous"))
            askCancel.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            askCancel.Examples.Add(Sample("powershell",
                "(Start-Process .\" & ExeName & " -ArgumentList 'exchange ask-cancel --question-id build-42' -Wait -PassThru).ExitCode",
                "0 when the question build-42 is no longer waiting"))
            m.Commands.Add(askCancel)

            ' --- the person's switches and grants by command (ticket FMSWIN-0747, canon:CANONR-0402, since 1.10): local only,
            ' never remote; every widening call needs --yes and is told on the screen ---
            Dim setupAllow As AppManifestCommand = SetupSpec(
                "setup allow-commands", "Turn the setting that admits commands of every class other than safe on or off, for both programs. The person sees on the screen that it was changed.",
                "setup allow-commands on --yes | off [--json] [--result <path>]")
            setupAllow.Args.Add(StateArg())
            setupAllow.Args.Add(New AppManifestArg With {.Name = "yes", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                                                     .Description = "consent: from now on other programs may ask this program to work with files, the clipboard and the network; needed with on"})
            setupAllow.Args.Add(JsonArg())
            setupAllow.Args.Add(ResultArg("write the returned data to this file, whole"))
            setupAllow.Returns.Add(Ret("allowCommands", "bool", "the setting now"))
            setupAllow.Returns.Add(ChangedReturn())
            AddSetupExits(setupAllow, "no --yes given with on", "a question or a dialog is open in the running program")
            setupAllow.Examples.Add(Sample("powershell",
                "(Start-Process .\" & ExeName & " -ArgumentList 'setup allow-commands on --yes' -Wait -PassThru).ExitCode",
                "0 and commands of every class are admitted"))
            m.Commands.Add(setupAllow)

            Dim setupListen As AppManifestCommand = SetupSpec(
                "setup listen", "Turn on or off whether this program accepts commands from the person's other devices. The person sees on the screen that it was changed; a device still needs a grant.",
                "setup listen on --yes | off [--json] [--result <path>]")
            setupListen.Args.Add(StateArg())
            setupListen.Args.Add(New AppManifestArg With {.Name = "yes", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                                                      .Description = "consent: devices of the exchange account that hold a grant may ask this program for commands; needed with on"})
            setupListen.Args.Add(JsonArg())
            setupListen.Args.Add(ResultArg("write the returned data to this file, whole"))
            setupListen.Returns.Add(Ret("listening", "bool", "the switch now"))
            setupListen.Returns.Add(ChangedReturn())
            AddSetupExits(setupListen, "no --yes given with on", "a question or a dialog is open in the running program")
            setupListen.Examples.Add(Sample("powershell",
                "(Start-Process .\" & ExeName & " -ArgumentList 'setup listen on --yes' -Wait -PassThru).ExitCode",
                "0 and this device accepts commands from the devices it granted"))
            m.Commands.Add(setupListen)

            Dim setupGrant As AppManifestCommand = SetupSpec(
                "setup grant", "Let one controller device of the exchange account or Google Drive ask this program for commands of one class or one verb. One class or one verb in one call; the person sees on the screen what was granted.",
                "setup grant <device-id> [--transport server|drive] (--class <class> | --verb <name>) --consent ask|always --yes [--json] [--result <path>]")
            setupGrant.Args.Add(DeviceIdArg())
            setupGrant.Args.Add(TransportArg())
            Dim classArg As New AppManifestArg With {.Name = "class", .Kind = "enum", .Required = False,
                                                 .Description = "the one class of commands to grant; mutually exclusive with --verb, there is no value for all of them"}
            setupGrant.Args.Add(classArg)
            Dim verbArg As New AppManifestArg With {.Name = "verb", .Kind = "enum", .Required = False,
                                                .Description = "the one remote verb to grant; mutually exclusive with --class"}
            setupGrant.Args.Add(verbArg)
            setupGrant.OneOf.Add({"class", "verb"})
            setupGrant.Args.Add(New AppManifestArg With {.Name = "consent", .Kind = "enum", .Required = True, .Values = New List(Of String) From {ConsentAsk, ConsentAlways},
                                                     .Description = "ask: the person at this device answers every request; always: a request runs without a question (refused for confirm: device verbs)"})
            setupGrant.Args.Add(New AppManifestArg With {.Name = "yes", .Kind = "bool", .Required = True,
                                                     .Description = "consent to the grant"})
            setupGrant.Args.Add(JsonArg())
            setupGrant.Args.Add(ResultArg("write the returned data to this file, whole"))
            setupGrant.Returns.Add(Ret("deviceId", "string", "the device"))
            setupGrant.Returns.Add(Ret("class", "string", "the class granted (present when --class was given)"))
            setupGrant.Returns.Add(Ret("verb", "string", "the verb granted (present when --verb was given)"))
            setupGrant.Returns.Add(Ret("consent", "string", ConsentAsk & " or " & ConsentAlways))
            setupGrant.Returns.Add(Ret("transport", "string", TransportServer & " or " & TransportDrive & " (comma-separated when both carriers matched)"))
            setupGrant.Returns.Add(ChangedReturn())
            setupGrant.Returns.Add(ElevatedReturn())
            AddSetupExits(setupGrant, "invalid or missing option, both or neither of --class and --verb, --consent always for a confirm: device verb, or no --yes given",
                          "neither an exchange account nor Google Drive is connected for the requested carrier, no matching device with a trusted key was found, or a question or a dialog is open in the running program")
            setupGrant.Examples.Add(Sample("powershell",
                "(Start-Process .\" & ExeName & " -ArgumentList 'setup grant dev_example --class safe --consent always --yes' -Wait -PassThru).ExitCode",
                "0 and the device may ask for safe commands; setup status names the device ids"))
            setupGrant.Examples.Add(Sample("powershell",
                "(Start-Process .\" & ExeName & " -ArgumentList 'setup grant dev_example --verb ""share list"" --consent always --yes' -Wait -PassThru).ExitCode",
                "0 and the device may ask for the single verb without affecting other commands"))
            m.Commands.Add(setupGrant)

            Dim setupRevoke As AppManifestCommand = SetupSpec(
                "setup revoke", "Take every grant of one device back at once.",
                "setup revoke <device-id> [--transport server|drive] [--json] [--result <path>]")
            setupRevoke.Args.Add(DeviceIdArg())
            setupRevoke.Args.Add(TransportArg())
            setupRevoke.Args.Add(JsonArg())
            setupRevoke.Args.Add(ResultArg("write the returned data to this file, whole"))
            setupRevoke.Returns.Add(Ret("deviceId", "string", "the device"))
            setupRevoke.Returns.Add(ChangedReturn())
            AddSetupExits(setupRevoke, "invalid or missing option", "a question or a dialog is open in the running program")
            setupRevoke.Examples.Add(Sample("powershell",
                "(Start-Process .\" & ExeName & " -ArgumentList 'setup revoke dev_example' -Wait -PassThru).ExitCode",
                "0 and the device holds no grant"))
            m.Commands.Add(setupRevoke)

            Dim setupTicketReceive As AppManifestCommand = SetupSpec(
                "setup ticket-receive", "Turn receiving sealed tickets from the person's phone on with an inbox folder, or off again. The person sees on the screen that it was changed; the device declares or withdraws the ticket-inbox role when connected.",
                "setup ticket-receive on [--folder <path>] --yes | off [--json] [--result <path>]", TicketSetupSince)
            setupTicketReceive.Args.Add(StateArg())
            setupTicketReceive.Args.Add(New AppManifestArg With {.Name = "folder", .Kind = "path", .Required = False,
                                                             .Description = "existing inbox folder for incoming tickets; required with on when no folder is configured yet, not allowed with off"})
            setupTicketReceive.Args.Add(New AppManifestArg With {.Name = "yes", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                                                             .Description = "consent: this computer will receive sealed tickets from the person's phone into the inbox folder; needed with on"})
            setupTicketReceive.Args.Add(JsonArg())
            setupTicketReceive.Args.Add(ResultArg("write the returned data to this file, whole"))
            setupTicketReceive.Returns.Add(Ret("enabled", "bool", "whether receiving tickets from the phone is switched on now"))
            setupTicketReceive.Returns.Add(Ret("folderExists", "bool", "whether the configured ticket inbox folder exists now"))
            setupTicketReceive.Returns.Add(Ret("roleDeclared", "bool", "whether the last successful enrollment declared the ticket-inbox role to the server"))
            setupTicketReceive.Returns.Add(ChangedReturn())
            AddSetupExits(setupTicketReceive, "no --yes given with on, missing or invalid --folder, or --folder given with off",
                          "the inbox folder does not exist, or a question or a dialog is open in the running program")
            setupTicketReceive.Examples.Add(Sample("powershell",
                "(Start-Process .\" & ExeName & " -ArgumentList 'setup ticket-receive on --folder D:\Tickets\Inbox --yes' -Wait -PassThru).ExitCode",
                "0 and ticket receiving is on for D:\Tickets\Inbox"))
            setupTicketReceive.Examples.Add(Sample("powershell",
                "(Start-Process .\" & ExeName & " -ArgumentList 'setup ticket-receive off' -Wait -PassThru).ExitCode",
                "0 and ticket receiving is off"))
            m.Commands.Add(setupTicketReceive)

            Dim setupServer As AppManifestCommand = SetupSpec(
                "setup server-features", "Turn the sharing server features on or off. Windows asks for administrator confirmation; turning off stops sharing. The person sees on the screen that it was changed.",
                "setup server-features on --yes | off [--json] [--result <path>]", SwitchSetupSince)
            setupServer.Args.Add(StateArg())
            setupServer.Args.Add(New AppManifestArg With {.Name = "yes", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                                                      .Description = "consent: open the Windows Firewall for the sharing server; needed with on"})
            setupServer.Args.Add(JsonArg())
            setupServer.Args.Add(ResultArg("write the returned data to this file, whole"))
            setupServer.Returns.Add(Ret("enabled", "bool", "whether the server features are on now"))
            setupServer.Returns.Add(Ret("host", "string", "who hosts the server: " & HostNone & ", " & HostUser & " or " & HostService))
            setupServer.Returns.Add(ChangedReturn())
            AddSetupExits(setupServer, "no --yes given with on", "a dialog is open, the sharing component is not installed, or the features cannot be turned off here (Windows service or Store package)")
            setupServer.ExitCodes.Add(Ex(16, "the administrator confirmation was declined"))
            setupServer.Examples.Add(Sample("powershell",
                "(Start-Process .\" & ExeName & " -ArgumentList 'setup server-features on --yes' -Wait -PassThru).ExitCode",
                "0 and the server features are on"))
            m.Commands.Add(setupServer)

            Dim setupLanOnly As AppManifestCommand = SetupSpec(
                "setup lan-only", "Turn 'Local network only (no internet access)' on or off. The person sees on the screen that it was changed.",
                "setup lan-only on | off --yes [--json] [--result <path>]", SwitchSetupSince)
            setupLanOnly.Args.Add(StateArg())
            setupLanOnly.Args.Add(New AppManifestArg With {.Name = "yes", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                                                       .Description = "consent: allow access from the internet again; needed with off"})
            setupLanOnly.Args.Add(JsonArg())
            setupLanOnly.Args.Add(ResultArg("write the returned data to this file, whole"))
            setupLanOnly.Returns.Add(Ret("lanOnly", "bool", "the switch now"))
            setupLanOnly.Returns.Add(ChangedReturn())
            AddSetupExits(setupLanOnly, "no --yes given with off", "a question or a dialog is open in the running program")
            setupLanOnly.Examples.Add(Sample("powershell",
                "(Start-Process .\" & ExeName & " -ArgumentList 'setup lan-only on' -Wait -PassThru).ExitCode",
                "0 and shared folders are reachable from the local network only"))
            m.Commands.Add(setupLanOnly)

            Dim setupViewers As AppManifestCommand = SetupSpec(
                "setup lan-viewers", "Turn 'Allow viewers on my network' of the live broadcast on or off, with the port viewers connect to. The person sees on the screen that it was changed.",
                "setup lan-viewers on [--port <number>] --yes | off [--json] [--result <path>]", SwitchSetupSince)
            setupViewers.Args.Add(StateArg())
            setupViewers.Args.Add(New AppManifestArg With {.Name = "port", .Kind = "int", .Required = False,
                                                       .Description = "the port viewers connect to, 1024 to 65535; only with on, and not while a broadcast is on air"})
            setupViewers.Args.Add(New AppManifestArg With {.Name = "yes", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                                                       .Description = "consent: let devices of the local network watch this computer's video; needed with on"})
            setupViewers.Args.Add(JsonArg())
            setupViewers.Args.Add(ResultArg("write the returned data to this file, whole"))
            setupViewers.Returns.Add(Ret("enabled", "bool", "the switch now"))
            setupViewers.Returns.Add(Ret("port", "int", "the port now"))
            setupViewers.Returns.Add(Ret("onAir", "bool", "whether a broadcast is running"))
            setupViewers.Returns.Add(ChangedReturn())
            AddSetupExits(setupViewers, "invalid --port, --port given with off, or no --yes given with on", "a dialog is open, or a broadcast is on air and --port asks for another port")
            setupViewers.Examples.Add(Sample("powershell",
                "(Start-Process .\" & ExeName & " -ArgumentList 'setup lan-viewers on --port 8765 --yes' -Wait -PassThru).ExitCode",
                "0 and viewers on the local network are allowed"))
            m.Commands.Add(setupViewers)

            Dim setupStatus As New AppManifestCommand With {
                .Name = "setup status", .Summary = "Say how the switches, server features and ticket receiving stand and which controller devices of the exchange account or Google Drive hold which grants.",
                .Synopsis = "setup status [--json] [--result <path>]", .ColdStart = "refuse", .Risk = AppCommandRisk.ReadsUserData,
                .TimeoutMs = 5000, .Idempotent = True, .Since = SetupSince}
            setupStatus.Args.Add(JsonArg())
            setupStatus.Args.Add(ResultArg("write the returned data to this file, whole"))
            setupStatus.Returns.Add(ElevatedReturn())
            setupStatus.Returns.Add(Ret("allowCommands", "bool", "whether commands of a class other than safe are admitted"))
            setupStatus.Returns.Add(Ret("listening", "bool", "whether this program accepts commands from the person's other devices"))
            setupStatus.Returns.Add(Ret("ticketReceive", "object", "ticket receiver state: enabled (bool), folderExists (bool, whether the configured inbox folder exists now) and roleDeclared (bool, whether the ticket-inbox role is declared to the server); no folder path"))
            setupStatus.Returns.Add(Ret("serverFeatures", "object", "enabled (bool) and host (" & HostNone & ", " & HostUser & " or " & HostService & ")"))
            setupStatus.Returns.Add(Ret("lanOnly", "bool", "whether sharing is for the local network only"))
            setupStatus.Returns.Add(Ret("lanViewers", "object", "live broadcast viewers on the local network: enabled (bool), port (int) and onAir (bool)"))
            setupStatus.Returns.Add(Ret("devices", "array", "one object per device that can be granted or holds a grant: deviceId, name, product, online (bool), transport (" &
                                                            TransportServer & " or " & TransportDrive & "), classes (an object: each class whose commands are not all " &
                                                            LevelNoAccess & ", with " & ConsentAsk & ", " & ConsentAlways & " or " & ClassMixed &
                                                            " when its commands differ) and verbs (an object: each remote verb with " & LevelNoAccess & ", " &
                                                            ConsentAsk & " or " & ConsentAlways & "); no key, server or login"))
            setupStatus.ExitCodes.Add(Ex(0, "answered"))
            setupStatus.ExitCodes.Add(Ex(11, "not running"))
            setupStatus.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            setupStatus.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'setup status --result C:\temp\setup.json' -Wait; Get-Content C:\temp\setup.json -Raw | ConvertFrom-Json",
                "an object with allowCommands, listening, ticketReceive and devices"))
            m.Commands.Add(setupStatus)

            ' --- scheduled operations management and journal (tickets L0345, L0346, since 1.2) ---
            Dim scheduleAdd As New AppManifestCommand With {
                .Name = "schedule add", .Summary = "Create or update a scheduled backup operation without opening a window.",
                .Synopsis = "schedule add --action backup --source <folder> --destination <folder> --daily <HH:mm> [--keep <1-999> | --keep-days <1-999> [--keep-monthly]] [--skip-links] [--exclude-dir <name>] [--exclude-file <glob>] [--name <text>] [--json] [--result <path>]",
                .ColdStart = "start", .Risk = AppCommandRisk.WritesUserData,
                .TimeoutMs = CommandBounds.ColdStartMs, .Idempotent = True, .Since = "1.2",
                .Remote = AppManifestRemote.Device(ExchangeSince)}
            scheduleAdd.Args.Add(New AppManifestArg With {.Name = "action", .Kind = "enum", .Required = True, .Values = New List(Of String) From {"backup"},
                                                      .Description = "operation action (backup)"})
            scheduleAdd.Args.Add(New AppManifestArg With {.Name = "source", .Kind = "path", .Required = True,
                                                      .Description = "absolute drive or UNC source folder"})
            scheduleAdd.Args.Add(New AppManifestArg With {.Name = "destination", .Kind = "path", .Required = True,
                                                      .Description = "absolute drive or UNC destination folder outside the source"})
            scheduleAdd.Args.Add(New AppManifestArg With {.Name = "daily", .Kind = "string", .Required = True,
                                                      .Description = "daily run time in 24-hour HH:mm form (local wall clock)"})
            scheduleAdd.Args.Add(New AppManifestArg With {.Name = "keep", .Kind = "int", .Required = False, .DefaultValue = AppJsonValue.Number(7),
                                                      .Description = "how many numbered generations to keep (1 to 999; cannot be combined with --keep-days)"})
            scheduleAdd.Args.Add(New AppManifestArg With {.Name = "keep-days", .Kind = "int", .Required = False,
                                                      .Description = "keep dated backups for N days (1 to 999); cannot be combined with --keep"})
            scheduleAdd.Args.Add(New AppManifestArg With {.Name = "keep-monthly", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                                                      .Description = "keep the earliest backup of each calendar month indefinitely (requires --keep-days)"})
            scheduleAdd.Args.Add(New AppManifestArg With {.Name = "skip-links", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                                                      .Description = "skip junctions and symbolic links instead of refusing the backup"})
            scheduleAdd.Args.Add(New AppManifestArg With {.Name = "exclude-dir", .Kind = "string", .Required = False,
                                                      .Description = "directory name or glob to exclude from the backup (repeatable or semicolon-separated; empty clears on update)"})
            scheduleAdd.Args.Add(New AppManifestArg With {.Name = "exclude-file", .Kind = "string", .Required = False,
                                                      .Description = "file name glob to exclude from the backup (repeatable or semicolon-separated; empty clears on update)"})
            scheduleAdd.Args.Add(New AppManifestArg With {.Name = "name", .Kind = "string", .Required = False,
                                                      .Description = "display name for the operation"})
            scheduleAdd.Args.Add(JsonArg())
            scheduleAdd.Args.Add(ResultArg("write the returned data to this file, whole"))
            scheduleAdd.Returns.Add(Ret("id", "string", "operation id (GUID)"))
            scheduleAdd.Returns.Add(Ret("created", "bool", "true when a new operation was created; false when an existing matching operation was updated"))
            scheduleAdd.Returns.Add(Ret("nextRun", "string", "next scheduled run (ISO 8601 with offset)"))
            scheduleAdd.ExitCodes.Add(Ex(0, "saved"))
            scheduleAdd.ExitCodes.Add(Ex(1, "the program could not be started"))
            scheduleAdd.ExitCodes.Add(Ex(2, "not proven: the program may still be working"))
            scheduleAdd.ExitCodes.Add(Ex(10, "invalid option, refused definition or FileDO without the needed backup support"))
            scheduleAdd.ExitCodes.Add(Ex(11, "busy: a question or a dialog is open in the running program"))
            scheduleAdd.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            scheduleAdd.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'schedule add --action backup --source P:\MyProject --destination C:\GD\GIT --daily 13:00 --keep-days 7 --keep-monthly --result C:\temp\add.json' -Wait -PassThru",
                "exit 0 and C:\temp\add.json holds the operation id"))
            m.Commands.Add(scheduleAdd)

            Dim scheduleRemove As New AppManifestCommand With {
                .Name = "schedule remove", .Summary = "Delete a scheduled operation definition without touching any backup files.",
                .Synopsis = "schedule remove <id|name> [--json] [--result <path>]",
                .ColdStart = "start", .Risk = AppCommandRisk.WritesUserData,
                .TimeoutMs = CommandBounds.ColdStartMs, .Idempotent = False, .Since = "1.2",
                .Remote = AppManifestRemote.Device(ExchangeSince)}
            scheduleRemove.Args.Add(New AppManifestArg With {.Name = "target", .Kind = "string", .Required = True, .Positional = True,
                                                         .Description = "operation id or exact operation name"})
            scheduleRemove.Args.Add(JsonArg())
            scheduleRemove.Args.Add(ResultArg("write the returned data to this file, whole"))
            scheduleRemove.Returns.Add(Ret("id", "string", "id of the removed operation"))
            scheduleRemove.Returns.Add(Ret("removed", "bool", "true when the definition was deleted"))
            scheduleRemove.ExitCodes.Add(Ex(0, "removed"))
            scheduleRemove.ExitCodes.Add(Ex(1, "the program could not be started"))
            scheduleRemove.ExitCodes.Add(Ex(2, "not proven: the program may still be working"))
            scheduleRemove.ExitCodes.Add(Ex(10, "unknown option or ambiguous operation name"))
            scheduleRemove.ExitCodes.Add(Ex(11, "operation not found, or busy with an open window"))
            scheduleRemove.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            scheduleRemove.Examples.Add(Sample("cmd",
                "start /wait " & ExeName & " schedule remove ""MyProject""",
                "exit 0 and the operation definition is deleted while backup files remain"))
            m.Commands.Add(scheduleRemove)

            Dim scheduleRun As New AppManifestCommand With {
                .Name = "schedule run", .Summary = "Queue one scheduled operation or all enabled operations for immediate execution on the single lane; with --wait, wait for completion and exit with its outcome.",
                .Synopsis = "schedule run (<id|name> | --all) [--wait] [--json] [--result <path>]",
                .ColdStart = "start", .Wait = "accepted", .Risk = AppCommandRisk.WritesUserData,
                .TimeoutMs = 600000, .Idempotent = False, .Since = "1.2",
                .Remote = AppManifestRemote.Grant(ExchangeSince)}
            scheduleRun.Args.Add(New AppManifestArg With {.Name = "target", .Kind = "string", .Required = False, .Positional = True,
                                                      .Description = "operation id or exact operation name"})
            scheduleRun.Args.Add(New AppManifestArg With {.Name = "all", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                                                      .Description = "queue every enabled operation not already in the lane"})
            scheduleRun.Args.Add(New AppManifestArg With {.Name = "wait", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                                                      .Description = "wait for the queued run(s) to finish and return the run outcome"})
            scheduleRun.Args.Add(JsonArg())
            scheduleRun.Args.Add(ResultArg("write the returned data to this file, whole"))
            scheduleRun.OneOf.Add({"target", "all"})
            scheduleRun.Returns.Add(Ret("queued", "int", "number of operations queued"))
            scheduleRun.Returns.Add(Ret("completed", "bool", "true when --wait waited until every queued run finished"))
            scheduleRun.Returns.Add(Ret("succeeded", "int", "runs that ended ok (when --wait)"))
            scheduleRun.Returns.Add(Ret("failed", "int", "runs that did not end ok (when --wait)"))
            scheduleRun.Returns.Add(Ret("outcome", "string", "queued, or the run outcome token (ok, failed, refused, wall, cancelled, skipped)"))
            scheduleRun.ExitCodes.Add(Ex(0, "queued, or every waited run finished ok"))
            scheduleRun.ExitCodes.Add(Ex(1, "the waited run failed, or the program could not be started"))
            scheduleRun.ExitCodes.Add(Ex(2, "not proven: the wait bound passed while the program or the run may still be working"))
            scheduleRun.ExitCodes.Add(Ex(10, "missing target/--all, unknown option or ambiguous operation name"))
            scheduleRun.ExitCodes.Add(Ex(11, "operation not found, paused, nothing to run, already running, busy or target unreachable"))
            scheduleRun.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            scheduleRun.ExitCodes.Add(Ex(13, "no space on the target disk"))
            scheduleRun.ExitCodes.Add(Ex(15, "network or remote share failure"))
            scheduleRun.ExitCodes.Add(Ex(16, "cancelled"))
            scheduleRun.Examples.Add(Sample("powershell",
                "(Start-Process .\" & ExeName & " -ArgumentList 'schedule run --all --wait' -Wait -PassThru).ExitCode",
                "0 when every enabled operation finished without errors"))
            m.Commands.Add(scheduleRun)

            Dim scheduleHistory As New AppManifestCommand With {
                .Name = "schedule history", .Summary = "Print the scheduled operations journal; with no manager running the program reads the journal, answers and exits.",
                .Synopsis = "schedule history [--operation <id|name>] [--last <n>] [--json] [--result <path>]",
                .ColdStart = "oneshot", .Risk = AppCommandRisk.ReadsUserData,
                .TimeoutMs = 5000, .Idempotent = True, .Since = "1.2",
                .Remote = AppManifestRemote.Grant(ExchangeSince)}
            scheduleHistory.Args.Add(New AppManifestArg With {.Name = "operation", .Kind = "string", .Required = False,
                                                          .Description = "filter by operation id or exact name"})
            scheduleHistory.Args.Add(New AppManifestArg With {.Name = "last", .Kind = "int", .Required = False, .DefaultValue = AppJsonValue.Number(50),
                                                          .Description = "maximum number of newest entries to return (1 to 500)"})
            scheduleHistory.Args.Add(JsonArg())
            scheduleHistory.Args.Add(ResultArg("write the returned data to this file, whole"))
            scheduleHistory.Returns.Add(Ret("entries", "array", "newest-first journal objects: time (ISO 8601 with offset), operationId, operation, kind (run or note), trigger, outcome, files (int), failed (int), bytes (int64), durationMs (int64), generation (int or null), retiredGeneration (int or null), retiredCount (int or null), keptCount (int or null), keepDays (int or null), monthlyKept (int or null), skippedLinks (int or null), detail and leftOut (array of code|path: what an incomplete backup did not take)"))
            scheduleHistory.ExitCodes.Add(Ex(0, "answered"))
            scheduleHistory.ExitCodes.Add(Ex(1, "reading failed or response exceeded 64 KiB (narrow with --last or use --result)"))
            scheduleHistory.ExitCodes.Add(Ex(10, "invalid --last value (must be 1 to 500)"))
            scheduleHistory.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            scheduleHistory.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'schedule history --last 20 --result C:\temp\hist.json' -Wait; Get-Content C:\temp\hist.json -Raw | ConvertFrom-Json",
                "an object with an entries array"))
            m.Commands.Add(scheduleHistory)

            ' --- remote schedule requester (ticket FMSWIN-0887, DEVICE-EXCHANGE 1.15 items FQ-FV, since 1.24): local only ---
            Dim remoteDeviceArg As Func(Of AppManifestArg) =
                Function() New AppManifestArg With {.Name = "device", .Kind = "string", .Required = True,
                                                .Description = "target device id or display name in this exchange account"}
            Dim remoteReqIdArg As Func(Of AppManifestArg) =
                Function() New AppManifestArg With {.Name = "request-id", .Kind = "string", .Required = False,
                                                .Description = "optional 1..64-char [A-Za-z0-9_-] request identifier for idempotency checks"}
            Dim remoteTimeoutArg As Func(Of AppManifestArg) =
                Function() New AppManifestArg With {.Name = "timeout", .Kind = "int", .Required = False, .DefaultValue = AppJsonValue.Number(90),
                                                .Description = "wait timeout in seconds (1..90; default 90)"}

            Dim remotePlaces As New AppManifestCommand With {
                .Name = "schedule remote-places", .Summary = "Ask another device of the exchange account which directory places it offers for scheduled operations.",
                .Synopsis = "schedule remote-places --device <name-or-id> [--request-id <id>] [--timeout <1-90>] [--json] [--result <path>]",
                .ColdStart = "refuse", .Risk = AppCommandRisk.ReadsUserData,
                .TimeoutMs = 100000, .Idempotent = True, .Since = RemoteScheduleSince}
            remotePlaces.Args.Add(remoteDeviceArg())
            remotePlaces.Args.Add(remoteReqIdArg())
            remotePlaces.Args.Add(remoteTimeoutArg())
            remotePlaces.Args.Add(JsonArg())
            remotePlaces.Args.Add(ResultArg("write the returned data to this file, whole"))
            remotePlaces.Returns.Add(Ret("outcome", "string", "ok or refused"))
            remotePlaces.Returns.Add(Ret("places", "array", "offered places: deviceId, resourceId, name, readOnly"))
            remotePlaces.Returns.Add(Ret("truncated", "bool", "true when the target shortened the list for the 64 KiB payload limit"))
            remotePlaces.ExitCodes.Add(Ex(0, "answered ok"))
            remotePlaces.ExitCodes.Add(Ex(1, "the target or server refused the request"))
            remotePlaces.ExitCodes.Add(Ex(2, "not proven: the target did not answer in time"))
            remotePlaces.ExitCodes.Add(Ex(10, "invalid or missing option"))
            remotePlaces.ExitCodes.Add(Ex(11, "not running, no exchange account, or target name ambiguous"))
            remotePlaces.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            remotePlaces.ExitCodes.Add(Ex(15, "the control stream is down, the server does not support remote schedules, or the device is unavailable"))
            remotePlaces.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'schedule remote-places --device Phone --json' -Wait",
                "lists the places Phone allows for schedules"))
            m.Commands.Add(remotePlaces)

            Dim remoteList As New AppManifestCommand With {
                .Name = "schedule remote-list", .Summary = "List scheduled operations configured on another device of this exchange account.",
                .Synopsis = "schedule remote-list --device <name-or-id> [--request-id <id>] [--timeout <1-90>] [--json] [--result <path>]",
                .ColdStart = "refuse", .Risk = AppCommandRisk.ReadsUserData,
                .TimeoutMs = 100000, .Idempotent = True, .Since = RemoteScheduleSince}
            remoteList.Args.Add(remoteDeviceArg())
            remoteList.Args.Add(remoteReqIdArg())
            remoteList.Args.Add(remoteTimeoutArg())
            remoteList.Args.Add(JsonArg())
            remoteList.Args.Add(ResultArg("write the returned data to this file, whole"))
            remoteList.Returns.Add(Ret("outcome", "string", "ok or refused"))
            remoteList.Returns.Add(Ret("operations", "array", "remote operations with operationId, definition and state; state.haltReason names why a halted one stopped, when the target knows it"))
            remoteList.Returns.Add(Ret("truncated", "bool", "true when the target shortened the list"))
            remoteList.ExitCodes.Add(Ex(0, "answered ok"))
            remoteList.ExitCodes.Add(Ex(1, "the target or server refused the request"))
            remoteList.ExitCodes.Add(Ex(2, "not proven: the target did not answer in time"))
            remoteList.ExitCodes.Add(Ex(10, "invalid or missing option"))
            remoteList.ExitCodes.Add(Ex(11, "not running, no exchange account, or target name ambiguous"))
            remoteList.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            remoteList.ExitCodes.Add(Ex(15, "the control stream is down, the server does not support remote schedules, or the device is unavailable"))
            remoteList.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'schedule remote-list --device Phone --json' -Wait",
                "lists scheduled operations on Phone"))
            m.Commands.Add(remoteList)

            Dim remoteSave As New AppManifestCommand With {
                .Name = "schedule remote-save", .Summary = "Create or update a scheduled operation on another device of this exchange account.",
                .Synopsis = "schedule remote-save --device <name-or-id> [--operation-id <id>] (--definition-file <path> | --action <copy|move|delete|archive|backup> --source-resource <id> [--source-device <id>] [--source-path <rel>] [--dest-resource <id>] [--dest-device <id>] [--dest-path <rel>] --at <HH:mm> --interval <min>) [--name <text>] [--enabled true|false] [--conflict skip|overwrite|keep-both] [--verify-before-delete] [--file-types <list>] [--time-filter all|since-last-run|last-hour|last-day] [--name-mask <mask>] [--exclude-mask <mask>] [--include-hidden] [--keep <1-999>] [--request-id <id>] [--timeout <1-90>] [--json] [--result <path>]",
                .ColdStart = "refuse", .Risk = AppCommandRisk.LeavesMachine,
                .TimeoutMs = 100000, .Idempotent = False, .Since = RemoteScheduleSince}
            remoteSave.Args.Add(remoteDeviceArg())
            remoteSave.Args.Add(New AppManifestArg With {.Name = "operation-id", .Kind = "string", .Required = False,
                                                     .Description = "existing operation id to update; omit to create"})
            remoteSave.Args.Add(New AppManifestArg With {.Name = "definition-file", .Kind = "path", .Required = False,
                                                     .Description = "UTF-8 JSON file holding a raw item FS definition object; cannot be combined with --action"})
            remoteSave.Args.Add(New AppManifestArg With {.Name = "action", .Kind = "enum", .Required = False,
                                                     .Values = New List(Of String) From {"copy", "move", "delete", "archive", "backup"},
                                                     .Description = "operation action (required when creating without --definition-file)"})
            remoteSave.Args.Add(New AppManifestArg With {.Name = "source-device", .Kind = "string", .Required = False,
                                                     .Description = "source place deviceId (defaults to target device id)"})
            remoteSave.Args.Add(New AppManifestArg With {.Name = "source-resource", .Kind = "string", .Required = False,
                                                     .Description = "source place resourceId from schedule remote-places"})
            remoteSave.Args.Add(New AppManifestArg With {.Name = "source-path", .Kind = "string", .Required = False,
                                                     .Description = "relative folder inside the source place"})
            remoteSave.Args.Add(New AppManifestArg With {.Name = "dest-device", .Kind = "string", .Required = False,
                                                     .Description = "destination place deviceId (defaults to target device id)"})
            remoteSave.Args.Add(New AppManifestArg With {.Name = "dest-resource", .Kind = "string", .Required = False,
                                                     .Description = "destination place resourceId from schedule remote-places"})
            remoteSave.Args.Add(New AppManifestArg With {.Name = "dest-path", .Kind = "string", .Required = False,
                                                     .Description = "relative folder inside the destination place"})
            remoteSave.Args.Add(New AppManifestArg With {.Name = "at", .Kind = "string", .Required = False,
                                                     .Description = "daily time in 24-hour HH:mm on the target device's wall clock"})
            remoteSave.Args.Add(New AppManifestArg With {.Name = "interval", .Kind = "int", .Required = False,
                                                     .Description = "repeat interval in minutes (15 or more)"})
            remoteSave.Args.Add(New AppManifestArg With {.Name = "name", .Kind = "string", .Required = False,
                                                     .Description = "optional operation name (at most 80 characters)"})
            remoteSave.Args.Add(New AppManifestArg With {.Name = "enabled", .Kind = "enum", .Required = False, .Values = New List(Of String) From {"true", "false"},
                                                     .Description = "whether the schedule is enabled (true or false)"})
            remoteSave.Args.Add(New AppManifestArg With {.Name = "conflict", .Kind = "enum", .Required = False, .Values = New List(Of String) From {"skip", "overwrite", "keep-both"},
                                                     .Description = "conflict rule: skip, overwrite or keep-both"})
            remoteSave.Args.Add(New AppManifestArg With {.Name = "verify-before-delete", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                                                     .Description = "verify archive before deleting originals"})
            remoteSave.Args.Add(New AppManifestArg With {.Name = "file-types", .Kind = "string", .Required = False,
                                                     .Description = "all, or comma-separated subset of images,audio,video,documents"})
            remoteSave.Args.Add(New AppManifestArg With {.Name = "time-filter", .Kind = "enum", .Required = False,
                                                     .Values = New List(Of String) From {"all", "since-last-run", "last-hour", "last-day"},
                                                     .Description = "time filter: all, since-last-run, last-hour or last-day"})
            remoteSave.Args.Add(New AppManifestArg With {.Name = "name-mask", .Kind = "string", .Required = False,
                                                     .Description = "semicolon-separated file name globs"})
            remoteSave.Args.Add(New AppManifestArg With {.Name = "exclude-mask", .Kind = "string", .Required = False,
                                                     .Description = "semicolon-separated exclude file name globs"})
            remoteSave.Args.Add(New AppManifestArg With {.Name = "include-hidden", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                                                     .Description = "include hidden files"})
            remoteSave.Args.Add(New AppManifestArg With {.Name = "keep", .Kind = "int", .Required = False,
                                                     .Description = "numbered backup copies to keep (1..999, for backup)"})
            remoteSave.Args.Add(remoteReqIdArg())
            remoteSave.Args.Add(remoteTimeoutArg())
            remoteSave.Args.Add(JsonArg())
            remoteSave.Args.Add(ResultArg("write the returned data to this file, whole"))
            remoteSave.Returns.Add(Ret("outcome", "string", "ok or refused"))
            remoteSave.Returns.Add(Ret("operationId", "string", "saved remote operation id"))
            remoteSave.Returns.Add(Ret("reason", "string", "canonical refusal reason when outcome is refused"))
            remoteSave.Returns.Add(Ret("member", "string", "offending definition member path when provided by the target"))
            remoteSave.ExitCodes.Add(Ex(0, "saved on the target device"))
            remoteSave.ExitCodes.Add(Ex(1, "the target or server refused the schedule"))
            remoteSave.ExitCodes.Add(Ex(2, "not proven: the target did not answer in time"))
            remoteSave.ExitCodes.Add(Ex(10, "invalid or missing option"))
            remoteSave.ExitCodes.Add(Ex(11, "not running, no exchange account, or target name ambiguous"))
            remoteSave.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            remoteSave.ExitCodes.Add(Ex(15, "the control stream is down, the server does not support remote schedules, or the device is unavailable"))
            remoteSave.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'schedule remote-save --device Phone --action copy --source-resource res1 --dest-resource res2 --at 02:00 --interval 1440 --json' -Wait",
                "saves a plain daily copy on Phone after one prompt"))
            m.Commands.Add(remoteSave)

            Dim remoteDelete As New AppManifestCommand With {
                .Name = "schedule remote-delete", .Summary = "Delete a scheduled operation on another device of this exchange account.",
                .Synopsis = "schedule remote-delete --device <name-or-id> --operation-id <id> [--request-id <id>] [--timeout <1-90>] [--json] [--result <path>]",
                .ColdStart = "refuse", .Risk = AppCommandRisk.LeavesMachine,
                .TimeoutMs = 100000, .Idempotent = True, .Since = RemoteScheduleSince}
            remoteDelete.Args.Add(remoteDeviceArg())
            remoteDelete.Args.Add(New AppManifestArg With {.Name = "operation-id", .Kind = "string", .Required = True,
                                                       .Description = "remote operation id to delete"})
            remoteDelete.Args.Add(remoteReqIdArg())
            remoteDelete.Args.Add(remoteTimeoutArg())
            remoteDelete.Args.Add(JsonArg())
            remoteDelete.Args.Add(ResultArg("write the returned data to this file, whole"))
            remoteDelete.Returns.Add(Ret("outcome", "string", "ok or refused"))
            remoteDelete.Returns.Add(Ret("operationId", "string", "deleted operation id"))
            remoteDelete.ExitCodes.Add(Ex(0, "deleted on the target device"))
            remoteDelete.ExitCodes.Add(Ex(1, "the target or server refused the deletion"))
            remoteDelete.ExitCodes.Add(Ex(2, "not proven: the target did not answer in time"))
            remoteDelete.ExitCodes.Add(Ex(10, "invalid or missing option"))
            remoteDelete.ExitCodes.Add(Ex(11, "not running, no exchange account, or target name ambiguous"))
            remoteDelete.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            remoteDelete.ExitCodes.Add(Ex(15, "the control stream is down, the server does not support remote schedules, or the device is unavailable"))
            remoteDelete.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'schedule remote-delete --device Phone --operation-id 42 --json' -Wait",
                "deletes operation 42 on Phone"))
            m.Commands.Add(remoteDelete)

            Dim remoteRun As New AppManifestCommand With {
                .Name = "schedule remote-run", .Summary = "Ask another device of this exchange account to run one of its scheduled operations now.",
                .Synopsis = "schedule remote-run --device <name-or-id> --operation-id <id> [--request-id <id>] [--timeout <1-90>] [--json] [--result <path>]",
                .ColdStart = "refuse", .Risk = AppCommandRisk.LeavesMachine,
                .TimeoutMs = 100000, .Idempotent = False, .Since = RemoteScheduleSince}
            remoteRun.Args.Add(remoteDeviceArg())
            remoteRun.Args.Add(New AppManifestArg With {.Name = "operation-id", .Kind = "string", .Required = True,
                                                    .Description = "remote operation id to start"})
            remoteRun.Args.Add(remoteReqIdArg())
            remoteRun.Args.Add(remoteTimeoutArg())
            remoteRun.Args.Add(JsonArg())
            remoteRun.Args.Add(ResultArg("write the returned data to this file, whole"))
            remoteRun.Returns.Add(Ret("outcome", "string", "ok or refused"))
            remoteRun.Returns.Add(Ret("started", "bool", "true when started, false when already running"))
            remoteRun.ExitCodes.Add(Ex(0, "run accepted by the target device"))
            remoteRun.ExitCodes.Add(Ex(1, "the target or server refused the run"))
            remoteRun.ExitCodes.Add(Ex(2, "not proven: the target did not answer in time"))
            remoteRun.ExitCodes.Add(Ex(10, "invalid or missing option"))
            remoteRun.ExitCodes.Add(Ex(11, "not running, no exchange account, or target name ambiguous"))
            remoteRun.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            remoteRun.ExitCodes.Add(Ex(15, "the control stream is down, the server does not support remote schedules, or the device is unavailable"))
            remoteRun.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'schedule remote-run --device Phone --operation-id 42 --json' -Wait",
                "starts operation 42 on Phone"))
            m.Commands.Add(remoteRun)

            Dim remoteHistory As New AppManifestCommand With {
                .Name = "schedule remote-history", .Summary = "Read the run history of a scheduled operation on another device of this exchange account.",
                .Synopsis = "schedule remote-history --device <name-or-id> --operation-id <id> [--last <1-50>] [--request-id <id>] [--timeout <1-90>] [--json] [--result <path>]",
                .ColdStart = "refuse", .Risk = AppCommandRisk.ReadsUserData,
                .TimeoutMs = 100000, .Idempotent = True, .Since = RemoteScheduleSince}
            remoteHistory.Args.Add(remoteDeviceArg())
            remoteHistory.Args.Add(New AppManifestArg With {.Name = "operation-id", .Kind = "string", .Required = True,
                                                        .Description = "remote operation id whose history is requested"})
            remoteHistory.Args.Add(New AppManifestArg With {.Name = "last", .Kind = "int", .Required = False, .DefaultValue = AppJsonValue.Number(20),
                                                        .Description = "maximum number of newest runs (1..50; default 20)"})
            remoteHistory.Args.Add(remoteReqIdArg())
            remoteHistory.Args.Add(remoteTimeoutArg())
            remoteHistory.Args.Add(JsonArg())
            remoteHistory.Args.Add(ResultArg("write the returned data to this file, whole"))
            remoteHistory.Returns.Add(Ret("outcome", "string", "ok or refused"))
            remoteHistory.Returns.Add(Ret("runs", "array", "newest-first run entries: startedAt, finishedAt, trigger, outcome, files, failed; reason names why a run did not end ok, when the target knows it"))
            remoteHistory.ExitCodes.Add(Ex(0, "answered ok"))
            remoteHistory.ExitCodes.Add(Ex(1, "the target or server refused the request"))
            remoteHistory.ExitCodes.Add(Ex(2, "not proven: the target did not answer in time"))
            remoteHistory.ExitCodes.Add(Ex(10, "invalid or missing option"))
            remoteHistory.ExitCodes.Add(Ex(11, "not running, no exchange account, or target name ambiguous"))
            remoteHistory.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            remoteHistory.ExitCodes.Add(Ex(15, "the control stream is down, the server does not support remote schedules, or the device is unavailable"))
            remoteHistory.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'schedule remote-history --device Phone --operation-id 42 --json' -Wait",
                "lists recent runs of operation 42 on Phone"))
            m.Commands.Add(remoteHistory)

            AddAntivirusCommands(m)

            ' FMSWIN-0625 (REMOTE-CONTROL 0.11 rule 19) and FMSWIN-0630 (0.12 rules 26 and 27): the 17 Windows `device *`
            ' verbs, the same rows in both tables.
            DeviceVerbRows.AddTo(m, ExeName, DeviceSince)
            classArg.Values = New List(Of String)(RemoteClasses(m))
            verbArg.Values = New List(Of String)(RemoteVerbs(m))

#If REMOTE_CONFORMANCE_BUILD Then
            ' REMOTE-CONTROL 0.6 rule 17 / R13: the two conformance verbs exist only in the test build. The constant is defined in
            ' no shipping project, script or workflow, and no setting, switch, file, argument or variable turns it on.
            RemoteConformanceVerbs.AddTo(m, RemoteSince)
#End If

            Return m
        End Function

        ''' <summary>The manifest as the parser reads it: an array argument is taken as one string.</summary>
        Friend Function BuildForParse() As AppCommandManifest
            Dim m As AppCommandManifest = Build()
            For Each c As AppManifestCommand In m.Commands
                For Each a As AppManifestArg In c.Args
                    If Not String.Equals(a.Kind, AppArgumentKind.Array, StringComparison.Ordinal) Then Continue For
                    a.Kind = AppArgumentKind.String
                    a.ItemsKind = Nothing
                Next
            Next
            Return m
        End Function

        ''' <summary>APP-COMMANDS section 22 (FMSWIN-1474): the viewer's three rows over the same engine, for a Server
        ''' edition that has no viewer. Oneshot and never forwarded, so the manager's receiver never sees them.</summary>
        Private Sub AddAntivirusCommands(m As AppCommandManifest)
            m.Commands.Add(AntivirusVerb("antivirus status",
                "Say whether this program's own files are in the Microsoft Defender exclusions. Windows shows the list to administrators only, so any other caller gets the state unknown.",
                "antivirus status [--json] [--result <path>]", AppCommandRisk.Safe,
                "the state was answered", "Defender's list could not be read", Nothing,
                "exit 0; state is excluded, partial, not-excluded or unknown"))
            Dim add As AppManifestCommand = AntivirusVerb("antivirus add",
                "Add this program's own files, never a path the caller names, to the Microsoft Defender exclusions. Needs an elevated caller; never raises an elevation prompt.",
                "antivirus add --yes [--json] [--result <path>]", AppCommandRisk.WritesUserData,
                "every target is in Defender's list", "reading the list back did not confirm the change", "--yes",
                "exit 0 from an elevated shell; exit 12 with reason needs-person otherwise")
            add.Args.Insert(0, New AppManifestArg With {.Name = "yes", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                .Description = "confirm the change; without it the command is refused with exit 10"})
            m.Commands.Add(add)
            m.Commands.Add(AntivirusVerb("antivirus remove",
                "Remove this program's own files and installation folder from the Microsoft Defender exclusions. Needs an elevated caller; never raises an elevation prompt.",
                "antivirus remove [--json] [--result <path>]", AppCommandRisk.WritesUserData,
                "no target is in Defender's list", "reading the list back did not confirm the change", Nothing,
                "exit 0 from an elevated shell; exit 12 with reason needs-person otherwise"))
        End Sub

        Private Function AntivirusVerb(name As String, summary As String, synopsis As String, risk As String,
                                       done As String, failed As String, requiredOption As String, expect As String) As AppManifestCommand
            Dim spec As New AppManifestCommand With {
                .Name = name, .Summary = summary, .Synopsis = synopsis, .Risk = risk, .Forward = AppCommandForward.Never,
                .ColdStart = "oneshot", .TimeoutMs = 200000, .Idempotent = True, .Since = AntivirusSince}
            spec.Args.Add(JsonArg())
            spec.Args.Add(ResultArg("write the returned data to this file, whole"))
            spec.Returns.Add(Ret("state", "string", "excluded, partial, not-excluded or unknown"))
            spec.Returns.Add(Ret("paths", "array", "the path exclusions the answer is about"))
            spec.Returns.Add(Ret("processes", "array", "the process exclusions the answer is about"))
            spec.ExitCodes.Add(Ex(0, done))
            spec.ExitCodes.Add(Ex(1, failed))
            spec.ExitCodes.Add(Ex(10, If(requiredOption Is Nothing, "usage", "usage, or " & requiredOption & " is missing")))
            spec.ExitCodes.Add(Ex(11, "Microsoft Defender Antivirus is not the active antivirus (reason target-missing)"))
            If risk <> AppCommandRisk.Safe Then spec.ExitCodes.Add(Ex(12, "the caller is not elevated (reason needs-person)"))
            spec.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList '" & name & If(requiredOption Is Nothing, "", " " & requiredOption) & "' -Wait -PassThru",
                expect))
            Return spec
        End Function

        ''' <summary>The Share Manager section of docs/CLI.md, rendered from the manifest and nothing else.</summary>
        Friend Function ToMarkdownSection() As String
            Return CommandDocs.ToMarkdownSection(Build(), SettingLabelEnglish, SettingPlaceEnglish, ReplyFolder, "share-manager-")
        End Function

        ''' <summary>
        ''' Whether a command line is a command of this profile (APP-COMMANDS 0.2 item A.1). A first argument is a
        ''' command when it is a reserved word - the first word of a verb or of an alias spelling - and a reserved
        ''' word wins over a folder of the same name; the disk is never probed. Any other first word (the frozen
        ''' spellings: an empty line, a dash or slash switch, a marker, a drive or UNC path, a bare folder name)
        ''' keeps being read as the folder it always was.
        ''' </summary>
        Friend Function IsCommandLine(args As IList(Of String)) As Boolean
            If args Is Nothing OrElse args.Count = 0 Then Return False
            Return Build().IsReservedFirstWord(args(0))
        End Function

        ''' <summary>The verbs the manager answers even while a modal window is open (rule 10): <c>status</c> reports the
        ''' state without touching any window, <c>share add</c> only stages a PROPOSAL in the queue (a modal question
        ''' waiting for its answer is exactly when a second folder arrives; the queue holds it, as it always did), and the
        ''' three observe verbs of ticket L0319 only READ state (<c>exchange status</c> reports the requests that wait for
        ''' the person, which is exactly the moment a question is open, so a busy refusal there would hide its own subject);
        ''' <c>setup status</c> (FMSWIN-0747) and <c>file received-folder</c> (FMSWIN-0922) read the same way.</summary>
        Friend Function IgnoresBusy(verb As String) As Boolean
            Return String.Equals(verb, "status", StringComparison.Ordinal) OrElse
                   String.Equals(verb, "share add", StringComparison.Ordinal) OrElse
                   String.Equals(verb, "share list", StringComparison.Ordinal) OrElse
                   String.Equals(verb, "share peer-copy-status", StringComparison.Ordinal) OrElse
                   String.Equals(verb, "share peer-copy-cancel", StringComparison.Ordinal) OrElse
                   String.Equals(verb, "disk list", StringComparison.Ordinal) OrElse
                   String.Equals(verb, "broadcast list", StringComparison.Ordinal) OrElse
                   String.Equals(verb, "schedule list", StringComparison.Ordinal) OrElse
                   String.Equals(verb, "schedule history", StringComparison.Ordinal) OrElse
                   String.Equals(verb, "exchange status", StringComparison.Ordinal) OrElse
                   String.Equals(verb, "exchange devices", StringComparison.Ordinal) OrElse
                   String.Equals(verb, "setup status", StringComparison.Ordinal) OrElse
                   String.Equals(verb, "file received-folder", StringComparison.Ordinal) OrElse
                   DeviceVerbRows.IsDeviceVerb(verb) ' FMSWIN-0625: the `device *` verbs run off the window (REMOTE-CONTROL 0.11 rule 19)
        End Function

        ''' <summary>The proposal verdict of the folder queue as the token share add returns.</summary>
        Friend Function ProposalToken(queued As Boolean, duplicate As Boolean, alreadyShared As Boolean) As String
            If alreadyShared Then Return ProposalAlreadyShared
            If duplicate Then Return ProposalDuplicate
            If queued Then Return ProposalQueued
            Return ProposalFull
        End Function

        ''' <summary>Builds the <c>status</c> response from the Share Manager's live state: exit 0 (<c>done</c>) with
        ''' <c>ready: true</c> when idle, or exit 11 (<c>busy</c>) with <c>ready: false</c> while closing or a modal
        ''' dialog/window blocks commands (APP-COMMANDS rule 17).</summary>
        Friend Function BuildStatusResponse(requestId As String, version As String, pid As Integer, exe As String,
                                            busy As Boolean, workerAvailable As Boolean, sharing As Boolean,
                                            lastStartErrorKind As String, lastStartErrorPort As Integer,
                                            acceptsRestrictedCommands As Boolean, listening As Boolean,
                                            readyMessage As String, busyMessage As String) As AppCommandResponse
            Dim data As AppJsonValue = AppJsonValue.NewObject()
            data.Add("version", AppJsonValue.Text(version))
            data.Add("pid", AppJsonValue.Number(CLng(pid)))
            data.Add("exe", AppJsonValue.Text(exe))
            data.Add("ready", AppJsonValue.Flag(Not busy))
            data.Add("workerAvailable", AppJsonValue.Flag(workerAvailable))
            data.Add("sharing", AppJsonValue.Flag(sharing))
            data.Add("lastStartErrorKind", AppJsonValue.Text(If(lastStartErrorKind, String.Empty)))
            data.Add("lastStartErrorPort", AppJsonValue.Number(CLng(Math.Max(0, lastStartErrorPort))))
            data.Add("acceptsRestrictedCommands", AppJsonValue.Flag(acceptsRestrictedCommands))
            data.Add("listening", AppJsonValue.Flag(listening))
            If busy Then Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Busy, busyMessage, data)
            Return AppCommandsProtocol.DoneResponse(requestId, readyMessage, data)
        End Function

    End Module

End Namespace
