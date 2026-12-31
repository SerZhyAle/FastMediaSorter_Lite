Option Strict On
Option Explicit On

Imports System.Collections.Generic
Imports Sza.AppCommandsKit

' The viewer's command table (APP-COMMANDS rules 17 and 18): the ONE place the viewer's verbs are
' declared. docs/cli-commands.json, docs/CLI.md (scripts/Build-CliDocs.ps1) and the output of
' "commands --json" are all rendered from Build(); AppCommandsDocsTests fails when a document
' disagrees with it. Pure - linked into Lite.Tests and compiled by the generator on its own.
Namespace AppCommands

    Friend Module ViewerCommandTable

        Friend Const ExeName As String = "FastMediaSorter_LITE.exe"
        ''' <summary>The viewer's frozen install identity: its winget PackageIdentifier (SIBLING-INVOCATION rule 1).</summary>
        Friend Const ProductId As String = "SerZhyAle.FastMediaSorter"
        ''' <summary>1.9 (FMSWIN-0766, OCR-INVOCATION 1.3 Part 2): adds <c>page status</c> and <c>page open</c> for
        ''' showing a finished converter result in the viewer.
        ''' 1.10 (FMSWIN-0776, REMOTE-CONTROL 0.20): adds optional <c>--lang &lt;tag&gt;</c> to <c>commands</c>.
        ''' 1.11 (FMSWIN-0778, REMOTE-CONTROL 0.21): adds optional <c>--page external-control</c> to <c>show</c>.
        ''' 1.12 (FMSWIN-0802): adds headless one-shot picture commands (<c>picture info</c>, <c>picture crop</c>,
        ''' <c>picture resize</c>, <c>picture sheet</c>, <c>picture compare</c>).
        ''' 1.13 (FMSWIN-0805, REMOTE-CONTROL 0.23 rule 29): adds <c>connected</c>, <c>server</c>, <c>since</c> and
        ''' <c>functions</c> to <c>exchange status</c>.
        ''' 1.14 (FMSWIN-0876): adds local-only <c>exchange sign-in</c>, <c>exchange sign-out</c>, and the five
        ''' <c>setup</c> verbs (<c>allow-commands</c>, <c>listen</c>, <c>grant</c>, <c>revoke</c>, <c>status</c>).
        ''' 1.15 (FMSWIN-1233): adds local-only <c>sort destinations</c>, <c>sort set</c>, and <c>sort history</c>.
        ''' 1.16 (FMSWIN-1272): adds optional <c>--code</c> to <c>exchange sign-in</c> for signing in with a one-time pairing code.
        ''' 1.17 (FMSWIN-1320, REMOTE-CONTROL 0.29 rule 36, APP-COMMANDS 0.15): adds local-only <c>exchange devices</c>,
        ''' <c>exchange device-remove</c>, <c>exchange link</c>, and <c>exchange mode</c>, plus <c>--secret-stdin</c> and
        ''' <c>untrusted-cert</c> on <c>exchange sign-in</c>.
        ''' 1.18 (FMSWIN-1379) reports <c>elevated</c> in <c>setup grant</c> and <c>setup status</c>.
        ''' 1.19 (FMSWIN-1386, DEVICE-EXCHANGE 1.44 item JA, DN-3) adds <c>product</c> to <c>setup status</c> device rows.
        ''' 1.20 (FMSWIN-1452) adds local-only <c>exchange open-files</c>.
        ''' 1.21 (FMSWIN-1469) adds local-only <c>antivirus status</c>, <c>antivirus add</c> and <c>antivirus remove</c>.</summary>
        Friend Const CliVersion As String = "1.21"
        ''' <summary>The <c>cliVersion</c> that added the <c>antivirus *</c> verbs (APP-COMMANDS section 22, FMSWIN-1469).</summary>
        Friend Const AntivirusSince As String = "1.21"
        ''' <summary>The <c>cliVersion</c> that added <c>exchange open-files</c> (FMSWIN-1452).</summary>
        Friend Const OpenFilesSince As String = "1.20"
        '''<summary>The <c>cliVersion</c> that added personal-mode linking/mode verbs and APP-COMMANDS 0.15 alignment (FMSWIN-1320).</summary>
        Friend Const PersonalModeSince As String = "1.17"
        ''' <summary>The <c>cliVersion</c> that added the local sort destination and history verbs (ticket FMSWIN-1233).</summary>
        Friend Const SortSince As String = "1.15"
        ''' <summary>The <c>cliVersion</c> that added the local exchange account and setup verbs (ticket FMSWIN-0876).</summary>
        Friend Const AccountSetupSince As String = "1.14"
        ''' <summary>The <c>cliVersion</c> that added the headless <c>picture *</c> commands (ticket FMSWIN-0802).</summary>
        Friend Const PictureSince As String = "1.12"
        ''' <summary>The <c>cliVersion</c> that added <c>page status</c> and <c>page open</c> (OCR-INVOCATION 1.3 Part 2,
        ''' ticket FMSWIN-0766).</summary>
        Friend Const PageSince As String = "1.9"
        ''' <summary>The <c>cliVersion</c> that added the exchange-function remote verbs (<c>exchange status</c>,
        ''' <c>resource list</c>; REMOTE-CONTROL 0.15 rules 6, 7 and 29, ticket FMSWIN-0726).</summary>
        Friend Const ExchangeSince As String = "1.8"
        ''' <summary>The <c>cliVersion</c> that made the Windows `device *` verbs remote (REMOTE-CONTROL 0.11 rule 19, ticket
        ''' FMSWIN-0625; APP-COMMANDS section 3: new remote verbs are a MINOR of the command set).</summary>
        Friend Const DeviceSince As String = "1.5"
        ''' <summary>The <c>cliVersion</c> that made the program's own window verbs remote (REMOTE-CONTROL 0.12 rule 6, ticket
        ''' FMSWIN-0630): <c>open</c> and the six <c>file</c> verbs (rule 6's path-as-data case) and the two slideshow verbs,
        ''' plus the 0.12 device verbs of the shared rows. A MINOR of the command set.</summary>
        Friend Const NormalSince As String = "1.6"
        ''' <summary>The <c>cliVersion</c> that made the first-slice verbs remote (REMOTE-CONTROL 0.6 rule 7, ticket FMSWIN-0373 P6;
        ''' APP-COMMANDS section 3: making a verb remote is a MINOR of the command set). A later bump never moves it.</summary>
        Friend Const RemoteSince As String = "1.2"
        ''' <summary>The folder under %TEMP% that holds reply files (CommandFiles.ReplyDirectory).</summary>
        Friend Const ReplyFolder As String = "FastMediaSorter-commands"
        ''' <summary>The English label of the setting of rule 13, as docs/CLI.md names it.</summary>
        Friend Const SettingLabelEnglish As String = "Allow commands from other programs"
        Friend Const SettingPlaceEnglish As String = "Settings, General"

        ' exchange sign-in, exchange sign-out: closed outcome tokens.
        Friend Const AccountSignedIn As String = "signed-in"
        Friend Const AccountRegistered As String = "registered"
        Friend Const AccountAlready As String = "already"
        Friend Const AccountUntrusted As String = "untrusted"
        Friend Const AccountSignedOut As String = "signed-out"
        Friend Const AccountNone As String = "none"
        Friend Const AccountDeviceRemoved As String = "device-removed"
        Friend Const AccountLinkWritten As String = "link-written"
        Friend Const AccountLinked As String = "linked"
        Friend Const ModePersonal As String = "personal"
        Friend Const ModeStrict As String = "strict"

        ' setup allow-commands, setup listen, setup grant, setup status: closed state/consent tokens.
        Friend Const SwitchOn As String = "on"
        Friend Const SwitchOff As String = "off"
        Friend Const ConsentAsk As String = "ask"
        Friend Const ConsentAlways As String = "always"
        Friend Const LevelNoAccess As String = "no-access"
        Friend Const ClassMixed As String = "mixed"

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

        Private Function ResultArg() As AppManifestArg
            Return New AppManifestArg With {.Name = "result", .Kind = "path", .Required = False,
                                        .Description = "write the returned data to this file, whole"}
        End Function

        Private Function Ret(name As String, kind As String, description As String) As AppManifestReturn
            Return New AppManifestReturn With {.Name = name, .Kind = kind, .Description = description}
        End Function

        Private Function SetupSpec(name As String, summary As String, synopsis As String) As AppManifestCommand
            Return New AppManifestCommand With {.Name = name, .Summary = summary, .Synopsis = synopsis, .ColdStart = "start",
                                         .Risk = AppCommandRisk.Safe, .TimeoutMs = CommandBounds.ColdStartMs, .Idempotent = True, .Since = AccountSetupSince}
        End Function

        Private Function StateArg() As AppManifestArg
            Return New AppManifestArg With {.Name = "state", .Kind = "enum", .Required = True, .Positional = True, .Values = New List(Of String) From {SwitchOn, SwitchOff},
                                        .Description = "the state to set"}
        End Function

        Private Function DeviceIdArg() As AppManifestArg
            Return New AppManifestArg With {.Name = "device-id", .Kind = "string", .Required = True, .Positional = True,
                                        .Description = "the device's id in the exchange account, as setup status names it"}
        End Function

        Private Function ChangedReturn() As AppManifestReturn
            Return Ret("changed", "bool", "false when it already stood as asked")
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
            Dim m As New AppCommandManifest With {.Product = ProductNames.Compact, .Exe = ExeName, .CliVersion = CliVersion}

            Dim commands As New AppManifestCommand With {
                .Name = "commands", .Summary = "List the commands this program accepts.",
                .Synopsis = "commands [--json] [--developer] [--lang <tag>]", .ColdStart = "oneshot", .TimeoutMs = 5000, .Forward = "never",
                .Idempotent = True, .Since = "1.0", .Remote = AppManifestRemote.Grant(RemoteSince)}
            commands.Args.Add(New AppManifestArg With {.Name = "json", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                                                   .Description = "print the manifest (docs/cli-commands.json) instead of the readable list; it carries every command"})
            commands.Args.Add(New AppManifestArg With {.Name = "developer", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                                                   .Description = "list the developer commands in the readable list too"})
            commands.Args.Add(New AppManifestArg With {.Name = "lang", .Kind = "string", .Required = False,
                                                   .Description = "language tag (such as en, ru, uk) for localized remote command and argument titles; falls back to English"})
            commands.ExitCodes.Add(Ex(0, "printed"))
            commands.ExitCodes.Add(Ex(10, "unknown option"))
            commands.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'commands --json' -RedirectStandardOutput C:\temp\fms-commands.json -Wait",
                "exit 0 and the file equals docs/cli-commands.json"))
            m.Commands.Add(commands)

            Dim version As New AppManifestCommand With {
                .Name = "version", .Summary = "Print the version of this program.",
                .Synopsis = "version [--json]", .ColdStart = "oneshot", .TimeoutMs = 5000, .Forward = "never",
                .Idempotent = True, .Since = "1.0", .Remote = AppManifestRemote.Grant(RemoteSince)}
            version.Args.Add(JsonArg())
            version.Returns.Add(New AppManifestReturn With {.Name = "version", .Kind = "string", .Description = "the program version"})
            version.Returns.Add(New AppManifestReturn With {.Name = "cliVersion", .Kind = "string", .Description = "the version of the command set this manifest describes"})
            version.ExitCodes.Add(Ex(0, "printed"))
            version.ExitCodes.Add(Ex(10, "unknown option"))
            version.Examples.Add(Sample("cmd", "start /wait " & ExeName & " version", "exit 0 and the version on the console"))
            m.Commands.Add(version)

            Dim status As New AppManifestCommand With {
                .Name = "status", .Summary = "Report whether the program is running and ready for commands.",
                .Synopsis = "status [--json] [--result <path>]", .ColdStart = "refuse", .TimeoutMs = 2000,
                .Idempotent = True, .Since = "1.0", .Remote = AppManifestRemote.Grant(RemoteSince)}
            status.Args.Add(JsonArg())
            status.Args.Add(ResultArg())
            status.Returns.Add(New AppManifestReturn With {.Name = "version", .Kind = "string", .Description = "the running program's version"})
            status.Returns.Add(New AppManifestReturn With {.Name = "pid", .Kind = "int", .Description = "its process id"})
            status.Returns.Add(New AppManifestReturn With {.Name = "exe", .Kind = "string", .Description = "its file name"})
            status.Returns.Add(New AppManifestReturn With {.Name = "ready", .Kind = "bool", .Description = "true when no window blocks commands"})
            status.Returns.Add(New AppManifestReturn With {.Name = "acceptsRestrictedCommands", .Kind = "bool",
                                                       .Description = "whether the setting admits commands of a class other than safe"})
            status.Returns.Add(New AppManifestReturn With {.Name = "listening", .Kind = "bool",
                                                       .Description = "whether this program listens to commands from the person's other devices (the switch of REMOTE-CONTROL rule 8)"})
            status.ExitCodes.Add(Ex(0, "running and ready"))
            status.ExitCodes.Add(Ex(11, "not running, or busy"))
            status.Examples.Add(Sample("powershell",
                "(Start-Process .\" & ExeName & " -ArgumentList 'status' -Wait -PassThru).ExitCode",
                "0 while the program runs, 11 otherwise"))
            m.Commands.Add(status)

            Dim show As New AppManifestCommand With {
                .Name = "show", .Summary = "Bring the window to the front, or open the window named by --page, starting the program when it is not running. A start with no arguments is this verb: with the program not running it starts as a plain launch always did; with it running, the window comes to the front, or another window opens when Settings allow several.",
                .Synopsis = "show [--page <page>]", .ColdStart = "start", .TimeoutMs = CommandBounds.ColdStartMs, .Idempotent = True, .Since = "1.0",
                .Remote = AppManifestRemote.Grant(RemoteSince)}
            show.Args.Add(New AppManifestArg With {.Name = "page", .Kind = "enum", .Required = False,
                                               .Values = New List(Of String) From {"external-control"},
                                               .Description = "the surface to open: external-control opens the External control window without changing any setting"})
            ' 0.4 item AA: the plain start, the one spelling that keeps what it shipped, the cold window state included.
            show.Aliases.Add(New AppManifestAlias With {.Spelling = "", .AsObject = True, .Legacy = True, .Answers = False})
            show.Aliases.Add(New AppManifestAlias With {.Spelling = "::fms-show-window::", .AsObject = True, .Legacy = True, .Answers = False})
            show.ExitCodes.Add(Ex(0, "the window is on the screen"))
            show.ExitCodes.Add(Ex(1, "the program could not be started"))
            show.ExitCodes.Add(Ex(2, "not proven: the program this command started was not ready in time and is left running, or the running copy is older and must be restarted"))
            show.ExitCodes.Add(Ex(10, "unknown option or value"))
            show.ExitCodes.Add(Ex(11, "busy"))
            show.Examples.Add(Sample("cmd", "start /wait " & ExeName & " show", "exit 0 and the window in front"))
            show.Examples.Add(Sample("cmd", "start /wait " & ExeName & " show --page external-control", "exit 0 and the External control window is on screen"))
            m.Commands.Add(show)

            Dim quit As New AppManifestCommand With {
                .Name = "quit", .Summary = "Close the running program.",
                .Synopsis = "quit [--stop-jobs]", .ColdStart = "oneshot", .TimeoutMs = 10000, .Idempotent = True, .Since = "1.0",
                .Remote = AppManifestRemote.Grant(RemoteSince)}
            quit.Args.Add(New AppManifestArg With {.Name = "stop-jobs", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                .Description = "Consent to stop file operations that are running: they are told to start nothing further, the one in progress is finished, and the program closes. Without it, quit is refused (busy) while file operations run."})
            quit.ExitCodes.Add(Ex(0, "closed, or nothing was running"))
            quit.ExitCodes.Add(Ex(1, "the window did not close"))
            quit.ExitCodes.Add(Ex(11, "busy: file operations are running and --stop-jobs was not given, or a window is open"))
            quit.Examples.Add(Sample("powershell",
                "(Start-Process .\" & ExeName & " -ArgumentList 'quit' -Wait -PassThru).ExitCode",
                "0, and no viewer process is left"))
            m.Commands.Add(quit)

            AddOpen(m)
            AddPhoneCode(m)
            AddStreamCatalog(m)
            AddNavigation(m)
            AddSlideshow(m)
            AddScreenshot(m)
            AddSettings(m)
            AddExchangeAndResources(m)
            AddExchangeAccount(m)
            Dim classArg As AppManifestArg = Nothing
            Dim verbArg As AppManifestArg = Nothing
            AddSetup(m, classArg, verbArg)
            AddPage(m)
            AddSortCommands(m)
            AddPictureCommands(m)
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

        ''' <summary>The bare launch as a verb (L0317): the spellings that already ship stay what they are - a path, a
        ''' folder, -NoBack before or after - and are listed as aliases of this verb; they never reach the strict parser.</summary>
        Private Sub AddOpen(m As AppCommandManifest)
            Dim open As New AppManifestCommand With {
                .Name = "open",
                .Summary = "Show a file or a folder in the viewer, or hand a resource locator or a document the viewer reads to the dialog that reads it. The bare launch (the verb word left out) is this verb.",
                .Synopsis = "open (<target> | --target-file <path> | --file <path>..) [--start-file <path>] [--no-back] [--json] [--result <path>]", .ColdStart = "start", .TimeoutMs = 60000, .Idempotent = True, .Since = "1.0",
                .DefaultFor = ExeName, .Remote = AppManifestRemote.Grant(NormalSince)}
            ' 0.4 item AC.1: these start the program itself and give no exit code of the command; "open <target>" gives one.
            open.Aliases.Add(New AppManifestAlias With {.Spelling = "<path>", .AsObject = True, .Answers = False})
            open.Aliases.Add(New AppManifestAlias With {.Spelling = "-NoBack <path>", .AsObject = True, .Implies = New List(Of String) From {"--no-back"}, .Answers = False})
            open.Aliases.Add(New AppManifestAlias With {.Spelling = "<path> -NoBack", .AsObject = True, .Implies = New List(Of String) From {"--no-back"}, .Answers = False})
            open.Args.Add(New AppManifestArg With {.Name = "target", .Kind = "string", .Required = False, .Positional = True, .Sensitive = True, .RemoteData = True,
                .Description = "A file, a folder, an archive, a UNC share path, a resource locator (sftp:// or gd://), a Share Manager document (.fmscfg, .fmsexch while the exchange client is offered) or a live broadcast descriptor (a .fmsbcast file or an intent link). An internal ::name:: token is refused. An address may carry a user name and password (smb://user:password@host/share): the value is never written to the log or an answer."})
            open.Args.Add(New AppManifestArg With {.Name = "target-file", .Kind = "path", .Required = False,
                .Description = "Read the target from this file instead of the command line (one line, UTF-8), so an address with a password stays out of the shell history. Give either the target or this option, never --file. A remote request never carries it: the controller never names a file of the target to build its target (REMOTE-CONTROL 0.12)."})
            open.Args.Add(AppCommandsProtocol.MarkLocalOnly(New AppManifestArg With {.Name = "file", .Kind = "path", .Required = False,
                .Description = "A media file in the exact ordered listing to show. Repeat for each file; paths are relative to the caller's working folder."}))
            open.Args.Add(AppCommandsProtocol.MarkLocalOnly(New AppManifestArg With {.Name = "start-file", .Kind = "path", .Required = False,
                .Description = "The file from the repeated --file inputs to display first. Defaults to the first file."}))
            open.OneOf.Add({"target", "target-file", "file"})
            open.Args.Add(New AppManifestArg With {.Name = "no-back", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                .Description = "Keep background tasks off for the session (the shipped -NoBack switch, any letter case, before or after the target)."})
            open.Args.Add(JsonArg())
            open.Args.Add(ResultArg())
            open.Returns.Add(New AppManifestReturn With {.Name = "kind", .Kind = "string",
                .Description = "what the target turned out to be: image, video, audio, document, archive, folder, resource or other"})
            open.Returns.Add(New AppManifestReturn With {.Name = "count", .Kind = "int",
                .Description = "how many files the folder listing holds; no names"})
            open.ExitCodes.Add(Ex(0, "shown, or handed to the dialog that reads it"))
            open.ExitCodes.Add(Ex(1, "the program could not be started"))
            open.ExitCodes.Add(Ex(2, "not proven: the program may still be working"))
            open.ExitCodes.Add(Ex(10, "no target given, target inputs combined, an invalid file list or start file, or --target-file holds no single line"))
            open.ExitCodes.Add(Ex(11, "a target file does not exist, or the viewer is busy"))
            open.ExitCodes.Add(Ex(15, "the network share did not answer"))
            open.Examples.Add(Sample("cmd", "start /wait " & ExeName & " open D:\Photos\2026", "exit 0; the folder is on screen"))
            open.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'open \\nas\media\clip.mp4 --result C:\temp\open.json' -Wait",
                "exit 0; the file holds {""kind"":""video"",""count"":N}"))
            open.Examples.Add(Sample("cmd", "start /wait " & ExeName & " open --target-file C:\temp\nas-address.txt",
                "exit 0; the address in the file is open, and it is in neither the shell history nor the log"))
            m.Commands.Add(open)
        End Sub

        ''' <summary>The verb behind the two window-message spellings. The Share Manager's relay uses those shipped
        ''' spellings (legacy aliases, item F), never a request with a claimed origin; a command line is held by the setting
        ''' of rule 13 (the old spellings stay as they were, never gated by it).</summary>
        Private Sub AddPhoneCode(m As AppCommandManifest)
            Dim receive As New AppManifestCommand With {
                .Name = "phone-code receive",
                .Summary = "Take the connection code a phone showed (relayed by the Share Manager) into the Resources panel's import dialog; nothing is added until the person confirms.",
                .Synopsis = "phone-code receive --secret-file <path>", .Risk = AppCommandRisk.WritesUserData,
                .ColdStart = "start", .TimeoutMs = CommandBounds.ColdStartMs, .Idempotent = False, .Since = "1.0"}
            receive.Aliases.Add(New AppManifestAlias With {.Spelling = "::fms-phone-code::", .AsObject = True, .Legacy = True, .Answers = False})
            receive.Aliases.Add(New AppManifestAlias With {.Spelling = "::fms-phone-code-file::", .AsObject = True, .Legacy = True, .Answers = False})
            receive.Args.Add(New AppManifestArg With {.Name = "secret-file", .Kind = "path", .Required = True,
                .Description = "A UTF-8 file that holds the phone connection code, or the code document the Share Manager opened. The viewer reads it, keeps nothing and never logs it. The shipped ::fms-phone-code:: spelling carries the code itself inside the window message, never on a command line."})
            receive.ExitCodes.Add(Ex(0, "the import dialog is shown"))
            receive.ExitCodes.Add(Ex(1, "the program could not be started"))
            receive.ExitCodes.Add(Ex(2, "not proven: the program may still be working"))
            receive.ExitCodes.Add(Ex(10, "no --secret-file given"))
            receive.ExitCodes.Add(Ex(11, "the file does not exist, or the viewer is busy"))
            receive.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            receive.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'phone-code receive --secret-file C:\temp\code.txt' -Wait -PassThru",
                "exit 0; the import dialog shows what would be added"))
            m.Commands.Add(receive)
        End Sub

        ''' <summary>The catalogue producer and validator (STREAM-BANK) on the shared profile: developer verbs (items D and
        ''' Z), done by the process that received them and not held by the setting of rule 13. They write only the archive and
        ''' the report beside it. The six shipped switch spellings are aliases and keep their behaviour; only their exit codes
        ''' moved to the table of rule 11.</summary>
        Private Sub AddStreamCatalog(m As AppCommandManifest)
            Dim build As New AppManifestCommand With {
                .Name = "stream-catalog build",
                .Summary = "Developer command: build a stream-catalog.zip from an M3U or M3U8 playlist or a folder of playlists, and write a report beside it, named after the archive and ending in -report.txt.",
                .Synopsis = "stream-catalog build <input> [--out <zip>] [--overwrite] [--force] [--json] [--result <path>]", .Risk = AppCommandRisk.WritesUserData,
                .Forward = AppCommandForward.Never, .Audience = AppCommandAudience.Developer,
                .ColdStart = "oneshot", .TimeoutMs = 600000, .Idempotent = True, .Since = "1.0"}
            For Each spelling As String In StreamCatalogBuildSpellings
                build.Aliases.Add(New AppManifestAlias With {.Spelling = spelling, .AsObject = True, .Implies = New List(Of String) From {"--overwrite"}, .Legacy = True})
            Next
            build.Args.Add(New AppManifestArg With {.Name = "input", .Kind = "path", .Required = True, .Positional = True,
                .Description = "The playlist file or the folder that holds playlists."})
            build.Args.Add(New AppManifestArg With {.Name = "out", .Kind = "path", .Required = False, .DefaultValue = AppJsonValue.Text("stream-catalog.zip beside the input"),
                .Description = "The archive to write; stream-catalog.zip in the input folder (or beside the input file) when absent. The shipped option spellings -o, /o, --output and /output are accepted after a shipped verb spelling."})
            build.Args.Add(New AppManifestArg With {.Name = "overwrite", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                .Description = "Replace an existing archive, under the churn guard. The shipped verb spellings imply it, because they always replaced."})
            build.Args.Add(New AppManifestArg With {.Name = "force", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                .Description = "Bypass the churn guard that refuses a replacement losing more than 20 percent of the previous identities. The shipped spellings -f, /f, --force and /force are accepted."})
            build.Args.Add(JsonArg())
            build.Args.Add(ResultArg())
            build.Returns.Add(New AppManifestReturn With {.Name = "rows", .Kind = "int", .Description = "rows written"})
            build.Returns.Add(New AppManifestReturn With {.Name = "passed", .Kind = "bool", .Description = "whether the built archive passed its own checks"})
            build.ExitCodes.Add(Ex(0, "built and checked"))
            build.ExitCodes.Add(Ex(1, "the build failed or the churn guard refused"))
            build.ExitCodes.Add(Ex(10, "usage"))
            build.ExitCodes.Add(Ex(11, "the input does not exist, or the archive exists and --overwrite is absent (reason exists)"))
            build.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'stream-catalog build D:\lists --out D:\lists\stream-catalog.zip --overwrite' -Wait -PassThru",
                "exit 0; the archive exists"))
            m.Commands.Add(build)

            Dim check As New AppManifestCommand With {
                .Name = "stream-catalog check",
                .Summary = "Developer command: run the catalog checks V1 to V12 on an existing stream-catalog.zip and write a report beside it, named after the archive and ending in -report.txt.",
                .Synopsis = "stream-catalog check <archive> [--json] [--result <path>]", .Risk = AppCommandRisk.WritesUserData,
                .Forward = AppCommandForward.Never, .Audience = AppCommandAudience.Developer,
                .ColdStart = "oneshot", .TimeoutMs = 120000, .Idempotent = True, .Since = "1.0"}
            For Each spelling As String In StreamCatalogCheckSpellings
                check.Aliases.Add(New AppManifestAlias With {.Spelling = spelling, .AsObject = True, .Legacy = True})
            Next
            check.Args.Add(New AppManifestArg With {.Name = "archive", .Kind = "path", .Required = True, .Positional = True,
                .Description = "The stream-catalog.zip to check."})
            check.Args.Add(JsonArg())
            check.Args.Add(ResultArg())
            check.Returns.Add(New AppManifestReturn With {.Name = "passed", .Kind = "bool", .Description = "whether every check passed"})
            check.Returns.Add(New AppManifestReturn With {.Name = "failedChecks", .Kind = "int", .Description = "how many checks failed"})
            check.ExitCodes.Add(Ex(0, "every check passed"))
            check.ExitCodes.Add(Ex(1, "a check failed"))
            check.ExitCodes.Add(Ex(10, "usage"))
            check.ExitCodes.Add(Ex(11, "the archive does not exist"))
            check.Examples.Add(Sample("cmd", "start /wait " & ExeName & " stream-catalog check D:\lists\stream-catalog.zip",
                "exit 0 when the archive passes; <stem>-report.txt is beside it"))
            m.Commands.Add(check)
        End Sub

        Private Const BusyOrNothingShown As String = "not running, busy, or nothing is shown"
        Private Const SwitchedOff As String = "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"

        ''' <summary>The six moves of the listing (L0318): each is the arrow key, the Home or End key or the jump-to-number
        ''' box of the window, called through the one implementation the key uses. Mainline only: the older x86 copy answers
        ''' that it is older (exit 2).</summary>
        Private Sub AddNavigation(m As AppCommandManifest)
            Dim current As New AppManifestCommand With {
                .Name = "file current",
                .Summary = "Say which file the viewer shows now.",
                .Synopsis = "file current [--json] [--result <path>]", .Risk = AppCommandRisk.ReadsUserData,
                .ColdStart = "refuse", .TimeoutMs = 2000, .Idempotent = True, .Since = "1.1",
                .Remote = AppManifestRemote.Grant(NormalSince)}
            current.Args.Add(JsonArg())
            current.Args.Add(ResultArg())
            current.Returns.Add(New AppManifestReturn With {.Name = "path", .Kind = "path", .Description = "the full path of the shown file"})
            current.Returns.Add(New AppManifestReturn With {.Name = "index", .Kind = "int", .Description = "its place in the listing, counted from 1"})
            current.Returns.Add(New AppManifestReturn With {.Name = "count", .Kind = "int", .Description = "how many files the listing holds"})
            current.Returns.Add(New AppManifestReturn With {.Name = "kind", .Kind = "string", .Description = "image, video, audio, document, text, archive or other"})
            current.ExitCodes.Add(Ex(0, "answered"))
            current.ExitCodes.Add(Ex(11, BusyOrNothingShown))
            current.ExitCodes.Add(Ex(12, SwitchedOff))
            current.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'file current --result C:\temp\cur.json' -Wait; Get-Content C:\temp\cur.json -Raw | ConvertFrom-Json",
                "an object with path, index, count and kind"))
            m.Commands.Add(current)

            m.Commands.Add(MoveSpec("file next", "Show the next file of the listing, as the right arrow does; on the last file it stays there, where the arrow key wraps to the first.",
                "the new place, counted from 1", "the next file is on screen", False, False, True))
            m.Commands.Add(MoveSpec("file previous", "Show the previous file of the listing; on the first file it stays there.",
                "the new place, counted from 1", "the previous file is on screen", False, False, True))
            m.Commands.Add(MoveSpec("file first", "Show the first file of the listing.",
                "always 1", "the first file is on screen", True, False, False))
            m.Commands.Add(MoveSpec("file last", "Show the last file of the listing.",
                "the last place, the same number as count", "the last file is on screen", True, False, False))

            Dim number As AppManifestCommand = MoveSpec("file goto", "Show the file at a given place of the listing.",
                "the place shown", "file 40 is on screen", True, True, False)
            number.Synopsis = "file goto --number <n> [--json] [--result <path>]"
            number.Args.Insert(0, New AppManifestArg With {.Name = "number", .Kind = "int", .Required = True,
                .Description = "The place, counted from 1."})
            m.Commands.Add(number)
        End Sub

        ''' <summary>The shape the five moves share: they answer with the new place and how many files there are. All six
        ''' listing verbs are remote since 1.6 (REMOTE-CONTROL 0.12 rule 6, FMSWIN-0630): a controller moves through the
        ''' listing of the running viewer.</summary>
        Private Function MoveSpec(name As String, summary As String, indexMeaning As String, onScreen As String,
                                  idempotent As Boolean, hasNumber As Boolean, withKind As Boolean) As AppManifestCommand
            Dim spec As New AppManifestCommand With {
                .Name = name, .Summary = summary,
                .Synopsis = name & " [--json] [--result <path>]", .ColdStart = "refuse", .TimeoutMs = 5000,
                .Idempotent = idempotent, .Since = "1.1", .Remote = AppManifestRemote.Grant(NormalSince)}
            spec.Args.Add(JsonArg())
            spec.Args.Add(ResultArg())
            spec.Returns.Add(New AppManifestReturn With {.Name = "index", .Kind = "int", .Description = indexMeaning})
            spec.Returns.Add(New AppManifestReturn With {.Name = "count", .Kind = "int", .Description = "how many files the listing holds"})
            If withKind Then
                spec.Returns.Add(New AppManifestReturn With {.Name = "kind", .Kind = "string", .Description = "what the new file is: image, video, audio, document, text, archive or other"})
            End If
            spec.ExitCodes.Add(Ex(0, "moved, or already there"))
            If hasNumber Then spec.ExitCodes.Add(Ex(10, "the number is not given, or is outside the listing"))
            spec.ExitCodes.Add(Ex(11, BusyOrNothingShown))
            Dim line As String = "start /wait " & ExeName & " " & name & If(hasNumber, " --number 40", String.Empty)
            spec.Examples.Add(Sample("cmd", line, "exit 0; " & onScreen))
            Return spec
        End Function

        ''' <summary>The slideshow as two verbs (L0318): start is the toolbar button's one implementation, with a pause
        ''' for this run only; stop is the single stop point every key and click already uses.</summary>
        Private Sub AddSlideshow(m As AppCommandManifest)
            Dim start As New AppManifestCommand With {
                .Name = "slideshow start",
                .Summary = "Start the slideshow as the toolbar button does, or at random with --random.",
                .Synopsis = "slideshow start [--random] [--interval-ms <n>] [--json] [--result <path>]",
                .ColdStart = "refuse", .TimeoutMs = 5000, .Idempotent = True, .Since = "1.1",
                .Remote = AppManifestRemote.Grant(NormalSince)}
            start.Args.Add(New AppManifestArg With {.Name = "random", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                .Description = "Start the random slideshow (the random button). Without it the order is the one the setting for the slideshow order gives."})
            start.Args.Add(New AppManifestArg With {.Name = "interval-ms", .Kind = "int", .Required = False,
                .Description = "The pause between files in milliseconds, 1000 to 120000, for this run only; the saved setting does not change."})
            start.Args.Add(JsonArg())
            start.Args.Add(ResultArg())
            start.Returns.Add(New AppManifestReturn With {.Name = "running", .Kind = "bool", .Description = "true once the slideshow runs"})
            start.Returns.Add(New AppManifestReturn With {.Name = "intervalMs", .Kind = "int", .Description = "the pause in use"})
            start.ExitCodes.Add(Ex(0, "running"))
            start.ExitCodes.Add(Ex(10, "the pause is not a whole number from 1000 to 120000"))
            start.ExitCodes.Add(Ex(11, "not running, busy, or nothing to show"))
            start.Examples.Add(Sample("cmd", "start /wait " & ExeName & " slideshow start --random --interval-ms 8000", "exit 0; the slideshow runs"))
            m.Commands.Add(start)

            Dim [stop] As New AppManifestCommand With {
                .Name = "slideshow stop",
                .Summary = "Stop the slideshow.",
                .Synopsis = "slideshow stop", .ColdStart = "refuse", .TimeoutMs = 5000, .Idempotent = True, .Since = "1.1",
                .Remote = AppManifestRemote.Grant(NormalSince)}
            [stop].ExitCodes.Add(Ex(0, "stopped, or was not running"))
            [stop].ExitCodes.Add(Ex(11, "the viewer is not running or is busy"))
            [stop].Examples.Add(Sample("cmd", "start /wait " & ExeName & " slideshow stop", "exit 0"))
            m.Commands.Add([stop])
        End Sub

        ''' <summary>The window as one PNG (L0318, CAPTURE-OUTPUT): what the viewer draws now, the window and nothing else of the screen.</summary>
        Private Sub AddScreenshot(m As AppCommandManifest)
            Dim shot As New AppManifestCommand With {
                .Name = "screenshot window",
                .Summary = "Save what the viewer window shows now as a PNG image.",
                .Synopsis = "screenshot window --out <png> [--overwrite] [--json] [--result <path>]", .Risk = AppCommandRisk.ReadsUserData,
                .ColdStart = "refuse", .TimeoutMs = 10000, .Idempotent = True, .Since = "1.1"}
            shot.Args.Add(New AppManifestArg With {.Name = "out", .Kind = "path", .Required = True,
                .Description = "The PNG file to write, used exactly as given; a folder gets screenshot_<yyMMdd>_<HHmmss>.png inside it. A relative path is relative to the caller. The folder of the file must exist: it is never created (a missing one is refused as target-missing)."})
            shot.Args.Add(New AppManifestArg With {.Name = "overwrite", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                .Description = "Replace the file when it exists."})
            shot.Args.Add(JsonArg())
            shot.Args.Add(ResultArg())
            shot.Returns.Add(New AppManifestReturn With {.Name = "width", .Kind = "int", .Description = "width in pixels"})
            shot.Returns.Add(New AppManifestReturn With {.Name = "height", .Kind = "int", .Description = "height in pixels"})
            shot.ExitCodes.Add(Ex(0, "saved"))
            shot.ExitCodes.Add(Ex(10, "no --out given"))
            shot.ExitCodes.Add(Ex(11, "not running, busy, the folder of --out does not exist, or the file exists and --overwrite is absent (reason exists)"))
            shot.ExitCodes.Add(Ex(12, SwitchedOff))
            shot.ExitCodes.Add(Ex(13, "not enough space for the file"))
            shot.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'screenshot window --out C:\temp\viewer.png --overwrite' -Wait -PassThru",
                "exit 0; C:\temp\viewer.png is the window as drawn"))
            m.Commands.Add(shot)
        End Sub

        ''' <summary>The reverse door of the viewer (FMSWIN-0393 30-B2; field values of structure/v-settings-a.md 1.5): open the
        ''' Settings window on a page. Not remote (REMOTE-CONTROL 0.6 rule 7); safe, so the setting of rule 13 does not hold it.</summary>
        Private Sub AddSettings(m As AppCommandManifest)
            Dim settingsOpen As New AppManifestCommand With {
                .Name = "settings open", .Summary = "Open the Settings window on a page, and on a row of it when one is named.",
                .Synopsis = "settings open <node> [--row <id>] [--json]", .ColdStart = "start", .TimeoutMs = CommandBounds.ColdStartMs,
                .Idempotent = True, .Since = "1.4"}
            settingsOpen.Args.Add(New AppManifestArg With {.Name = "node", .Kind = "string", .Required = True, .Positional = True,
                                                       .Description = "a page id of the Settings window, for example general, files, ocr or translation; an old page or group id lands on its new page; case-insensitive"})
            settingsOpen.Args.Add(New AppManifestArg With {.Name = "row", .Kind = "string", .Required = False,
                                                       .Description = "a row id or a group id of that page"})
            settingsOpen.Args.Add(JsonArg())
            settingsOpen.Returns.Add(New AppManifestReturn With {.Name = "node", .Kind = "string",
                                                             .Description = "the page that opened, after an old id was resolved"})
            settingsOpen.ExitCodes.Add(Ex(0, "opened"))
            settingsOpen.ExitCodes.Add(Ex(1, "the program could not be started"))
            settingsOpen.ExitCodes.Add(Ex(2, "not proven: no answer inside the bound, or the running copy is older and must be restarted"))
            settingsOpen.ExitCodes.Add(Ex(10, "no node given, no page has this id (the reply lists the ids), or the page belongs to a part that is not installed or not enabled"))
            settingsOpen.ExitCodes.Add(Ex(11, "busy: a modal dialog of the viewer is open"))
            settingsOpen.Examples.Add(Sample("cmd", "start /wait " & ExeName & " settings open ocr", "exit 0 and the page ocr on screen"))
            m.Commands.Add(settingsOpen)
        End Sub

        ''' <summary>FMSWIN-0726 (REMOTE-CONTROL 0.15 rules 6, 7 and 29): exchange account state and configured media resources.
        ''' Answers omit logins, passwords, PINs, tokens, fingerprints, device ids and local/remote paths; <c>exchange status</c>
        ''' includes the REMOTE-CONTROL 0.23 rule 29 shared fields (<c>connected</c>, <c>server</c>, <c>since</c>, <c>functions</c>).</summary>
        Private Sub AddExchangeAndResources(m As AppCommandManifest)
            Dim exStatus As New AppManifestCommand With {
                .Name = "exchange status",
                .Summary = "Report whether an exchange account is set up and whether it is connected.",
                .Synopsis = "exchange status [--json] [--result <path>]",
                .Risk = AppCommandRisk.Safe, .ColdStart = "oneshot", .TimeoutMs = 5000,
                .Idempotent = True, .Since = ExchangeSince, .Remote = AppManifestRemote.Grant(ExchangeSince)}
            exStatus.Args.Add(JsonArg())
            exStatus.Args.Add(ResultArg())
            exStatus.Returns.Add(New AppManifestReturn With {.Name = "accountConfigured", .Kind = "bool",
                                                          .Description = "whether at least one exchange account entry is configured in the viewer"})
            exStatus.Returns.Add(New AppManifestReturn With {.Name = "entryCount", .Kind = "int",
                                                          .Description = "how many exchange account entries are configured"})
            exStatus.Returns.Add(New AppManifestReturn With {.Name = "onlineCount", .Kind = "int",
                                                          .Description = "how many configured entries currently hold a live exchange connection"})
            exStatus.Returns.Add(New AppManifestReturn With {.Name = "state", .Kind = "string",
                                                          .Description = "not-configured, online, offline or stopped; no account name, device id, key, token or certificate fingerprint"})
            exStatus.Returns.Add(New AppManifestReturn With {.Name = "listening", .Kind = "bool",
                                                          .Description = "whether this viewer accepts commands from the person's other devices"})
            exStatus.Returns.Add(New AppManifestReturn With {.Name = "connected", .Kind = "bool",
                                                          .Description = "true while a live exchange server control stream is open (welcome received), else false (REMOTE-CONTROL 0.23 rule 29)"})
            exStatus.Returns.Add(New AppManifestReturn With {.Name = "server", .Kind = "string",
                                                          .Description = "server endpoint as <host>:<port> (IPv6 in square brackets); when disconnected, the configured server it would connect to; empty when none"})
            exStatus.Returns.Add(New AppManifestReturn With {.Name = "since", .Kind = "string",
                                                          .Description = "UTC ISO 8601 session start ending in Z; empty while disconnected or unknown"})
            exStatus.Returns.Add(New AppManifestReturn With {.Name = "functions", .Kind = "string",
                                                          .Description = "comma-separated active function tokens without spaces (commands, receive); empty when none"})
            exStatus.ExitCodes.Add(Ex(0, "answered"))
            exStatus.ExitCodes.Add(Ex(10, "unknown option"))
            exStatus.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'exchange status --result C:\temp\ex.json' -Wait; Get-Content C:\temp\ex.json -Raw | ConvertFrom-Json",
                "an object with accountConfigured, entryCount, onlineCount, state, listening, connected, server, since and functions"))
            m.Commands.Add(exStatus)

            Dim resList As New AppManifestCommand With {
                .Name = "resource list",
                .Summary = "List configured media resources (names and types, never passwords or addresses).",
                .Synopsis = "resource list [--json] [--result <path>]",
                .Risk = AppCommandRisk.ReadsUserData, .ColdStart = "oneshot", .TimeoutMs = 5000,
                .Idempotent = True, .Since = ExchangeSince, .Remote = AppManifestRemote.Grant(ExchangeSince)}
            resList.Args.Add(JsonArg())
            resList.Args.Add(ResultArg())
            resList.Returns.Add(New AppManifestReturn With {.Name = "resources", .Kind = "array",
                                                         .Description = "one object per configured resource: id, name, kind (sftp, smb, drive or other), origin (manual, exchange or link) and readOnly (bool); no address, port, login, folder path or credential"})
            resList.ExitCodes.Add(Ex(0, "answered"))
            resList.ExitCodes.Add(Ex(10, "unknown option"))
            resList.ExitCodes.Add(Ex(12, SwitchedOff))
            resList.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'resource list --result C:\temp\res.json' -Wait; (Get-Content C:\temp\res.json -Raw | ConvertFrom-Json).resources.Count",
                "the number of configured media resources"))
            m.Commands.Add(resList)
        End Sub

        ''' <summary>FMSWIN-0876 / FMSWIN-1320: local-only viewer exchange account, linking, and mode verbs.
        ''' Never remote (REMOTE-CONTROL rule 7).</summary>
        Private Sub AddExchangeAccount(m As AppCommandManifest)
            Dim signIn As New AppManifestCommand With {
                .Name = "exchange sign-in",
                .Summary = "Sign this viewer in to an exchange account, or register a new account when the connection string carries an invitation or --invitation-word-file is given. The server's certificate is checked before anything of the account is sent.",
                .Synopsis = "exchange sign-in (--server <host:port> | --connection-file <path>) [--login <name>] (--secret-file <path> | --secret-stdin) [--code | --invitation-word-file <path>] [--fingerprint <SHA256:..>] [--device-name <text>] [--replace] [--json] [--result <path>]",
                .ColdStart = "start", .Risk = AppCommandRisk.LeavesMachine,
                .TimeoutMs = 60000, .Idempotent = True, .Since = AccountSetupSince}
            signIn.Args.Add(New AppManifestArg With {.Name = "server", .Kind = "string", .Required = False,
                                                 .Description = "address of the exchange server, host:port; needs --login"})
            signIn.Args.Add(New AppManifestArg With {.Name = "connection-file", .Kind = "path", .Required = False,
                                                 .Description = "a UTF-8 file with one connection string (FMSEXCH..), as the server or another device gives it; an invitation in it registers a new account"})
            signIn.Args.Add(New AppManifestArg With {.Name = "login", .Kind = "string", .Required = False,
                                                 .Description = "account name; may be left out when the connection string carries it"})
            signIn.Args.Add(New AppManifestArg With {.Name = "secret-file", .Kind = "path", .Required = False,
                                                 .Description = "a UTF-8 file with the account password (the new account's password when registering) or, with --code, the one-time code; read once, never logged and never returned"})
            signIn.Args.Add(New AppManifestArg With {.Name = "secret-stdin", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                                                 .Description = "read the password or one-time code once from redirected standard input (UTF-8, single trailing LF/CRLF trimmed); mutually exclusive with --secret-file"})
            signIn.Args.Add(New AppManifestArg With {.Name = "code", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                                                 .Description = "the secret holds a one-time code shown on another device of the account, not the password"})
            signIn.Args.Add(New AppManifestArg With {.Name = "invitation-word-file", .Kind = "path", .Required = False,
                                                 .Description = "a UTF-8 file with the shared invitation word to register a new account; cannot be combined with --code or a connection string that carries an invitation; read once, never logged and never returned"})
            signIn.Args.Add(New AppManifestArg With {.Name = "fingerprint", .Kind = "string", .Required = False,
                                                 .Description = "the server certificate you expect, SHA256:.. as the server shows it; needed when the certificate is not one the system trusts and the connection string does not name it"})
            signIn.Args.Add(New AppManifestArg With {.Name = "device-name", .Kind = "string", .Required = False,
                                                 .Description = "name of this device in the account; <computer> (FMS Viewer) when left out"})
            signIn.Args.Add(New AppManifestArg With {.Name = "replace", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                                                 .Description = "re-enroll when this viewer already holds an entry for the same server and login"})
            signIn.Args.Add(JsonArg())
            signIn.Args.Add(ResultArg())
            signIn.OneOf.Add({"server", "connection-file"})
            signIn.OneOf.Add({"secret-file", "secret-stdin"})
            signIn.Returns.Add(Ret("outcome", "string", AccountSignedIn & ", " & AccountRegistered & ", " & AccountAlready & " (this viewer already holds that account entry, nothing was sent) or " &
                                                        AccountUntrusted & " (refused: the certificate is not the one named, or none was named)"))
            signIn.Returns.Add(Ret("fingerprint", "string", "only with " & AccountUntrusted & ": the certificate the server presented, for the caller to compare and pass in --fingerprint"))
            signIn.ExitCodes.Add(Ex(0, "signed in, registered, or already in that account"))
            signIn.ExitCodes.Add(Ex(1, "the server refused the sign-in, or the program could not be started"))
            signIn.ExitCodes.Add(Ex(2, "not proven: the program may still be working"))
            signIn.ExitCodes.Add(Ex(10, "invalid or missing option, or untrusted-cert (certificate needs --fingerprint or does not match)"))
            signIn.ExitCodes.Add(Ex(11, "a named file cannot be read, a question or a dialog is open in the running program, or the exchange client is not offered"))
            signIn.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            signIn.ExitCodes.Add(Ex(15, "the server could not be reached"))
            signIn.Examples.Add(Sample("powershell",
                "(Start-Process .\" & ExeName & " -ArgumentList 'exchange sign-in --server media.example.org:443 --login anna --secret-file C:\temp\pass.txt' -Wait -PassThru).ExitCode",
                "0 when this viewer holds an account entry on that server"))
            m.Commands.Add(signIn)

            Dim signOut As New AppManifestCommand With {
                .Name = "exchange sign-out",
                .Summary = "Sign this viewer out of its exchange account entry (or all entries when no filter is given): forgets the local token, entry and keys, and revokes the device on the server when connected.",
                .Synopsis = "exchange sign-out [--server <host:port>] [--login <name>] --yes [--json] [--result <path>]",
                .ColdStart = "start", .Risk = AppCommandRisk.LeavesMachine,
                .TimeoutMs = 60000, .Idempotent = True, .Since = AccountSetupSince}
            signOut.Args.Add(New AppManifestArg With {.Name = "server", .Kind = "string", .Required = False,
                                                  .Description = "address of the exchange server entry to sign out from; omitted signs out all configured entries"})
            signOut.Args.Add(New AppManifestArg With {.Name = "login", .Kind = "string", .Required = False,
                                                  .Description = "account login to match beside --server"})
            signOut.Args.Add(New AppManifestArg With {.Name = "yes", .Kind = "bool", .Required = True,
                                                  .Description = "consent: signing in again needs the password"})
            signOut.Args.Add(JsonArg())
            signOut.Args.Add(ResultArg())
            signOut.Returns.Add(Ret("outcome", "string", AccountSignedOut & " or " & AccountNone & " (no matching account entry was set up)"))
            signOut.Returns.Add(Ret("removedCount", "int", "how many account entries were removed"))
            signOut.Returns.Add(Ret("serverTold", "bool", "false when the server could not be told for at least one removed entry: the device stays in the account's list until another device removes it"))
            signOut.ExitCodes.Add(Ex(0, "no matching account entry is set up in this viewer any more"))
            signOut.ExitCodes.Add(Ex(1, "the program could not be started"))
            signOut.ExitCodes.Add(Ex(2, "not proven: the program may still be working"))
            signOut.ExitCodes.Add(Ex(10, "invalid option or no --yes given"))
            signOut.ExitCodes.Add(Ex(11, "a question or a dialog is open in the running program, or the exchange client is not offered"))
            signOut.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            signOut.Examples.Add(Sample("powershell",
                "(Start-Process .\" & ExeName & " -ArgumentList 'exchange sign-out --yes' -Wait -PassThru).ExitCode",
                "0 when this viewer holds no matching account entry"))
            m.Commands.Add(signOut)

            Dim exchangeDevices As New AppManifestCommand With {
                .Name = "exchange devices",
                .Summary = "List the devices of this viewer's exchange account from what the running viewer already knows, with no extra network call; reports when the control stream is down.",
                .Synopsis = "exchange devices [--json] [--result <path>]",
                .ColdStart = "refuse", .Risk = AppCommandRisk.ReadsUserData,
                .TimeoutMs = 5000, .Idempotent = True, .Since = PersonalModeSince}
            exchangeDevices.Args.Add(JsonArg())
            exchangeDevices.Args.Add(ResultArg())
            exchangeDevices.Returns.Add(Ret("state", "string", "the last known state of the connection: not-configured, connecting, online, reconnecting, sign-in-again, pin-mismatch, update-needed, defect or stopped"))
            exchangeDevices.Returns.Add(Ret("streamOnline", "bool", "true when a live control stream is online and the directory is current"))
            exchangeDevices.Returns.Add(Ret("devices", "array", "one object per device when online: deviceId, name, product, online (bool), lastSeen (ISO 8601 UTC or null), thisDevice (bool), linked (bool) and optional circleEpoch (int when linked); no key, token, secret, server or login"))
            exchangeDevices.ExitCodes.Add(Ex(0, "answered"))
            exchangeDevices.ExitCodes.Add(Ex(10, "unknown option"))
            exchangeDevices.ExitCodes.Add(Ex(11, "not running, no exchange account is set up, or the exchange client is not offered"))
            exchangeDevices.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            exchangeDevices.ExitCodes.Add(Ex(15, "the control stream is down"))
            exchangeDevices.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'exchange devices --json' -Wait",
                "the device list of this account as JSON"))
            m.Commands.Add(exchangeDevices)

            ' Risk safe and local only (FMSWIN-1452): it shows the folder list, and the person chooses there.
            Dim openFiles As New AppManifestCommand With {
                .Name = "exchange open-files",
                .Summary = "Show the folders and drives another device of this exchange account offers; nothing is opened until the person chooses, unless there is only one folder without a PIN.",
                .Synopsis = "exchange open-files --device <name-or-id> [--json] [--result <path>]",
                .ColdStart = "start", .TimeoutMs = CommandBounds.ColdStartMs, .Idempotent = True, .Since = OpenFilesSince}
            openFiles.Args.Add(New AppManifestArg With {.Name = "device", .Kind = "string", .Required = True,
                                                    .Description = "name or device id of another device in this account, as exchange devices lists it"})
            openFiles.Args.Add(JsonArg())
            openFiles.Args.Add(ResultArg())
            openFiles.ExitCodes.Add(Ex(0, "the device is known; its folder list, its folder or the reason nothing can be opened is on screen"))
            openFiles.ExitCodes.Add(Ex(1, "the program could not be started"))
            openFiles.ExitCodes.Add(Ex(2, "not proven: the program may still be working"))
            openFiles.ExitCodes.Add(Ex(10, "no --device given or an unknown option"))
            openFiles.ExitCodes.Add(Ex(11, "no exchange account or the device was not found (a message is on screen), or the viewer is busy"))
            openFiles.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'exchange open-files --device PC-2' -Wait -PassThru",
                "exit 0; the folders of PC-2 are on screen"))
            m.Commands.Add(openFiles)

            Dim deviceRemove As New AppManifestCommand With {
                .Name = "exchange device-remove",
                .Summary = "Remove another device from this viewer's exchange account and, when inside a personal access circle, rotate the circle secret to epoch + 1. Naming this device is refused (use exchange sign-out); an ambiguous device name is refused without guessing.",
                .Synopsis = "exchange device-remove --device <name-or-id> --yes [--json] [--result <path>]",
                .ColdStart = "start", .Risk = AppCommandRisk.LeavesMachine,
                .TimeoutMs = 60000, .Idempotent = True, .Since = PersonalModeSince}
            deviceRemove.Args.Add(New AppManifestArg With {.Name = "device", .Kind = "string", .Required = True,
                                                       .Description = "name or device id of another device in this account, as exchange devices lists it"})
            deviceRemove.Args.Add(New AppManifestArg With {.Name = "yes", .Kind = "bool", .Required = True,
                                                       .Description = "consent: the removed device loses access to the account until it signs in again"})
            deviceRemove.Args.Add(JsonArg())
            deviceRemove.Args.Add(ResultArg())
            deviceRemove.Returns.Add(Ret("outcome", "string", AccountDeviceRemoved))
            deviceRemove.Returns.Add(Ret("deviceId", "string", "id of the removed device"))
            deviceRemove.Returns.Add(Ret("name", "string", "name of the removed device"))
            deviceRemove.Returns.Add(Ret("circleRotated", "bool", "true when a personal access circle secret was rotated after revocation"))
            deviceRemove.Returns.Add(Ret("circleEpoch", "int", "new circle epoch when circleRotated is true"))
            deviceRemove.ExitCodes.Add(Ex(0, "the device was removed from the account"))
            deviceRemove.ExitCodes.Add(Ex(1, "the program could not be started"))
            deviceRemove.ExitCodes.Add(Ex(2, "not proven: the program may still be working"))
            deviceRemove.ExitCodes.Add(Ex(10, "invalid or missing option, no --yes given, this device was named, or the name matches more than one device"))
            deviceRemove.ExitCodes.Add(Ex(11, "no exchange account is set up, the device was not found, a question or a dialog is open in the running program, or the exchange client is not offered"))
            deviceRemove.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            deviceRemove.ExitCodes.Add(Ex(15, "the control stream is down or the server did not accept the removal"))
            deviceRemove.Examples.Add(Sample("powershell",
                "(Start-Process .\" & ExeName & " -ArgumentList 'exchange device-remove --device Phone-1 --yes' -Wait -PassThru).ExitCode",
                "0 when Phone-1 is removed from the account"))
            m.Commands.Add(deviceRemove)

            Dim exchangeLink As New AppManifestCommand With {
                .Name = "exchange link",
                .Summary = "Create a one-time 600 s personal-access link file (--out) or link this viewer into a circle from a link file (--from). The link secret never appears in output, data, events or logs.",
                .Synopsis = "exchange link (--out <file> [--overwrite] | --from <file> [--device-name <text>]) [--json] [--result <path>]",
                .ColdStart = "start", .Risk = AppCommandRisk.LeavesMachine,
                .TimeoutMs = 60000, .Idempotent = False, .Since = PersonalModeSince}
            exchangeLink.Args.Add(New AppManifestArg With {.Name = "out", .Kind = "path", .Required = False,
                                                       .Description = "file to write a one-time FMSLINK1: link to (UTF-8, current-user-only ACL); parent folder must exist and an existing file is refused without --overwrite"})
            exchangeLink.Args.Add(New AppManifestArg With {.Name = "overwrite", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                                                       .Description = "replace the file named by --out when it already exists"})
            exchangeLink.Args.Add(New AppManifestArg With {.Name = "from", .Kind = "path", .Required = False,
                                                       .Description = "UTF-8 .fmslink file (max 4096 bytes) holding one FMSLINK1: invitation to enroll and link this viewer in personal mode"})
            exchangeLink.Args.Add(New AppManifestArg With {.Name = "device-name", .Kind = "string", .Required = False,
                                                       .Description = "visible name of this device when linking with --from; <computer> (FMS Viewer) when left out"})
            exchangeLink.Args.Add(JsonArg())
            exchangeLink.Args.Add(ResultArg())
            exchangeLink.OneOf.Add({"out", "from"})
            exchangeLink.Returns.Add(Ret("outcome", "string", AccountLinkWritten & " or " & AccountLinked))
            exchangeLink.Returns.Add(Ret("expiresAt", "string", "with --out: UTC expiry time of the one-time link"))
            exchangeLink.Returns.Add(Ret("linkIdHash", "string", "first 8 lower-case hex characters of SHA-256(UTF8(linkId))"))
            exchangeLink.Returns.Add(Ret("mode", "string", "with --from: target access mode set after linking (" & ModePersonal & ")"))
            exchangeLink.Returns.Add(Ret("circleEpoch", "int", "with --from: committed circle epoch"))
            exchangeLink.ExitCodes.Add(Ex(0, "link file written or viewer linked into the circle"))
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
                "0 when this viewer joined the circle in personal mode"))
            m.Commands.Add(exchangeLink)

            Dim exchangeMode As New AppManifestCommand With {
                .Name = "exchange mode",
                .Summary = "Switch this viewer's local target access mode between personal and strict. Widening to personal requires --yes; switching to strict restores preserved per-command grants.",
                .Synopsis = "exchange mode personal --yes | strict [--yes] [--json] [--result <path>]",
                .ColdStart = "start", .Risk = AppCommandRisk.LeavesMachine,
                .TimeoutMs = 30000, .Idempotent = True, .Since = PersonalModeSince}
            exchangeMode.Args.Add(New AppManifestArg With {.Name = "mode", .Kind = "enum", .Required = True, .Positional = True,
                                                       .Values = New List(Of String) From {ModePersonal, ModeStrict},
                                                       .Description = "target access mode: personal or strict"})
            exchangeMode.Args.Add(New AppManifestArg With {.Name = "yes", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                                                       .Description = "consent: required when widening to personal mode"})
            exchangeMode.Args.Add(JsonArg())
            exchangeMode.Args.Add(ResultArg())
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
        End Sub

        Private Function ElevatedReturn() As AppManifestReturn
            Return Ret("elevated", "bool", "whether this program runs with administrator rights; it then refuses every command of another device except commands, version and the device verbs without a terminal, whatever is granted")
        End Function

        ''' <summary>FMSWIN-0876 (REMOTE-CONTROL rule 8): local-only viewer setup verbs. Never remote.</summary>
        Private Sub AddSetup(m As AppCommandManifest, ByRef classArg As AppManifestArg, ByRef verbArg As AppManifestArg)
            Dim setupAllow As AppManifestCommand = SetupSpec(
                "setup allow-commands", "Turn the setting that admits commands of every class other than safe on or off, for both programs. The person sees on the screen that it was changed.",
                "setup allow-commands on --yes | off [--json] [--result <path>]")
            setupAllow.Args.Add(StateArg())
            setupAllow.Args.Add(New AppManifestArg With {.Name = "yes", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                                                     .Description = "consent: from now on other programs may ask this program to work with files, the clipboard and the network; needed with on"})
            setupAllow.Args.Add(JsonArg())
            setupAllow.Args.Add(ResultArg())
            setupAllow.Returns.Add(Ret("allowCommands", "bool", "the setting now"))
            setupAllow.Returns.Add(ChangedReturn())
            AddSetupExits(setupAllow, "no --yes given with on", "a question or a dialog is open in the running program")
            setupAllow.Examples.Add(Sample("powershell",
                "(Start-Process .\" & ExeName & " -ArgumentList 'setup allow-commands on --yes' -Wait -PassThru).ExitCode",
                "0 and commands of every class are admitted"))
            m.Commands.Add(setupAllow)

            Dim setupListen As AppManifestCommand = SetupSpec(
                "setup listen", "Turn on or off whether this viewer accepts commands from the person's other devices. The person sees on the screen that it was changed; a device still needs a grant.",
                "setup listen on --yes | off [--json] [--result <path>]")
            setupListen.Args.Add(StateArg())
            setupListen.Args.Add(New AppManifestArg With {.Name = "yes", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                                                      .Description = "consent: devices of the exchange account that hold a grant may ask this viewer for commands; needed with on"})
            setupListen.Args.Add(JsonArg())
            setupListen.Args.Add(ResultArg())
            setupListen.Returns.Add(Ret("listening", "bool", "the switch now"))
            setupListen.Returns.Add(ChangedReturn())
            AddSetupExits(setupListen, "no --yes given with on", "a question or a dialog is open in the running program")
            setupListen.Examples.Add(Sample("powershell",
                "(Start-Process .\" & ExeName & " -ArgumentList 'setup listen on --yes' -Wait -PassThru).ExitCode",
                "0 and this viewer accepts commands from the devices it granted"))
            m.Commands.Add(setupListen)

            Dim setupGrant As AppManifestCommand = SetupSpec(
                "setup grant", "Let one controller device of the exchange account ask this viewer for commands of one class or one verb. One class or one verb in one call; the person sees on the screen what was granted.",
                "setup grant <device-id> (--class <class> | --verb <name>) --consent ask|always --yes [--json] [--result <path>]")
            setupGrant.Args.Add(DeviceIdArg())
            classArg = New AppManifestArg With {.Name = "class", .Kind = "enum", .Required = False,
                                            .Description = "the one class of commands to grant; mutually exclusive with --verb, there is no value for all of them"}
            setupGrant.Args.Add(classArg)
            verbArg = New AppManifestArg With {.Name = "verb", .Kind = "enum", .Required = False,
                                           .Description = "the one remote verb to grant; mutually exclusive with --class"}
            setupGrant.Args.Add(verbArg)
            setupGrant.OneOf.Add({"class", "verb"})
            setupGrant.Args.Add(New AppManifestArg With {.Name = "consent", .Kind = "enum", .Required = True, .Values = New List(Of String) From {ConsentAsk, ConsentAlways},
                                                     .Description = "ask: the person at this device answers every request; always: a request runs without a question (refused for confirm: device verbs)"})
            setupGrant.Args.Add(New AppManifestArg With {.Name = "yes", .Kind = "bool", .Required = True,
                                                     .Description = "consent to the grant"})
            setupGrant.Args.Add(JsonArg())
            setupGrant.Args.Add(ResultArg())
            setupGrant.Returns.Add(Ret("deviceId", "string", "the device"))
            setupGrant.Returns.Add(Ret("class", "string", "the class granted (present when --class was given)"))
            setupGrant.Returns.Add(Ret("verb", "string", "the verb granted (present when --verb was given)"))
            setupGrant.Returns.Add(Ret("consent", "string", ConsentAsk & " or " & ConsentAlways))
            setupGrant.Returns.Add(ChangedReturn())
            setupGrant.Returns.Add(ElevatedReturn())
            AddSetupExits(setupGrant, "invalid or missing option, both or neither of --class and --verb, --consent always for a confirm: device verb, or no --yes given",
                          "no exchange account is configured or connected, no matching device with a trusted key was found, or a question or a dialog is open in the running program")
            setupGrant.Examples.Add(Sample("powershell",
                "(Start-Process .\" & ExeName & " -ArgumentList 'setup grant dev_example --class safe --consent always --yes' -Wait -PassThru).ExitCode",
                "0 and the device may ask for safe commands; setup status names the device ids"))
            m.Commands.Add(setupGrant)

            Dim setupRevoke As AppManifestCommand = SetupSpec(
                "setup revoke", "Take every grant of one device back at once.",
                "setup revoke <device-id> [--json] [--result <path>]")
            setupRevoke.Args.Add(DeviceIdArg())
            setupRevoke.Args.Add(JsonArg())
            setupRevoke.Args.Add(ResultArg())
            setupRevoke.Returns.Add(Ret("deviceId", "string", "the device"))
            setupRevoke.Returns.Add(ChangedReturn())
            AddSetupExits(setupRevoke, "invalid or missing option", "a question or a dialog is open in the running program")
            setupRevoke.Examples.Add(Sample("powershell",
                "(Start-Process .\" & ExeName & " -ArgumentList 'setup revoke dev_example' -Wait -PassThru).ExitCode",
                "0 and the device holds no grant"))
            m.Commands.Add(setupRevoke)

            Dim setupStatus As New AppManifestCommand With {
                .Name = "setup status",
                .Summary = "Say how the switches stand and which controller devices of the viewer's exchange entries hold which grants.",
                .Synopsis = "setup status [--json] [--result <path>]", .ColdStart = "refuse", .Risk = AppCommandRisk.ReadsUserData,
                .TimeoutMs = 5000, .Idempotent = True, .Since = AccountSetupSince}
            setupStatus.Args.Add(JsonArg())
            setupStatus.Args.Add(ResultArg())
            setupStatus.Returns.Add(Ret("allowCommands", "bool", "whether commands of a class other than safe are admitted"))
            setupStatus.Returns.Add(Ret("listening", "bool", "whether this viewer accepts commands from the person's other devices"))
            setupStatus.Returns.Add(Ret("devices", "array", "one object per device that can be granted or holds a grant: deviceId, name, product, online (bool), classes (an object: each class whose commands are not all " &
                                                            LevelNoAccess & ", with " & ConsentAsk & ", " & ConsentAlways & " or " & ClassMixed &
                                                            " when its commands differ) and verbs (an object: each remote verb with " & LevelNoAccess & ", " &
                                                            ConsentAsk & " or " & ConsentAlways & "); no key, server or login"))
            setupStatus.Returns.Add(ElevatedReturn())
            setupStatus.ExitCodes.Add(Ex(0, "answered"))
            setupStatus.ExitCodes.Add(Ex(11, "not running"))
            setupStatus.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            setupStatus.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'setup status --result C:\temp\setup.json' -Wait; Get-Content C:\temp\setup.json -Raw | ConvertFrom-Json",
                "an object with allowCommands, listening and devices"))
            m.Commands.Add(setupStatus)
        End Sub

        ''' <summary>FMSWIN-0766 (OCR-INVOCATION 1.3 Part 2 section 4): query HTML viewer readiness and show a finished
        ''' doc-html-translate output folder in the viewer without modifying the folder.</summary>
        Private Sub AddPage(m As AppCommandManifest)
            Dim pageStatus As New AppManifestCommand With {
                .Name = "page status",
                .Summary = "Report whether the HTML page viewer can show a finished converter result now.",
                .Synopsis = "page status [--json] [--result <path>]",
                .Risk = AppCommandRisk.Safe, .Forward = AppCommandForward.Never,
                .ColdStart = "oneshot", .TimeoutMs = 5000,
                .Idempotent = True, .Since = PageSince}
            pageStatus.Args.Add(JsonArg())
            pageStatus.Args.Add(ResultArg())
            pageStatus.Returns.Add(New AppManifestReturn With {.Name = "available", .Kind = "bool",
                                                           .Description = "true when a converted page can be shown now"})
            pageStatus.Returns.Add(New AppManifestReturn With {.Name = "reason", .Kind = "string",
                                                           .Description = "when available is false: off, runtime-missing or unsupported; absent when true"})
            pageStatus.Returns.Add(New AppManifestReturn With {.Name = "recordSchema", .Kind = "int",
                                                           .Description = "highest converter record schema this viewer reads"})
            pageStatus.ExitCodes.Add(Ex(0, "answered"))
            pageStatus.ExitCodes.Add(Ex(10, "unknown option"))
            pageStatus.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'page status --result C:\temp\page-status.json' -Wait; Get-Content C:\temp\page-status.json -Raw | ConvertFrom-Json",
                "an object with available, recordSchema, and reason when unavailable"))
            m.Commands.Add(pageStatus)

            Dim pageOpen As New AppManifestCommand With {
                .Name = "page open",
                .Summary = "Show a finished doc-html-translate output folder in the viewer.",
                .Synopsis = "page open --in <folder> [--json] [--result <path>]",
                .Risk = AppCommandRisk.Safe,
                .ColdStart = "start", .TimeoutMs = 60000,
                .Idempotent = True, .Since = PageSince}
            pageOpen.Args.Add(New AppManifestArg With {.Name = "in", .Kind = "path", .Required = True,
                                                   .Description = "The converter output folder that holds .doc-html-translate.json (not a page file and not the parent folder)."})
            pageOpen.Args.Add(JsonArg())
            pageOpen.Args.Add(ResultArg())
            pageOpen.Returns.Add(New AppManifestReturn With {.Name = "shown", .Kind = "bool",
                                                         .Description = "true once the page is shown on screen"})
            pageOpen.ExitCodes.Add(Ex(0, "the page is shown"))
            pageOpen.ExitCodes.Add(Ex(1, "the program could not be started"))
            pageOpen.ExitCodes.Add(Ex(2, "not proven: the bound passed"))
            pageOpen.ExitCodes.Add(Ex(10, "no --in given, or the folder value is invalid"))
            pageOpen.ExitCodes.Add(Ex(11, "no finished result in that folder, the page view is off or not ready, or the viewer is busy"))
            pageOpen.Examples.Add(Sample("cmd", "start /wait " & ExeName & " page open --in D:\Converted\book",
                "exit 0; the converted page is on screen"))
            pageOpen.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'page open --in D:\Converted\book --result C:\temp\page-open.json' -Wait",
                "exit 0; the file holds {""shown"":true}"))
            m.Commands.Add(pageOpen)
        End Sub

        ''' <summary>FMSWIN-1233: local-only shared read/write access to the ten sorting destination slots and
        ''' bounded recent sort move/copy history for external programs such as FileDO Commander.</summary>
        Private Sub AddSortCommands(m As AppCommandManifest)
            Dim slotKeys As String() = {"1", "2", "3", "4", "5", "6", "7", "8", "9", "0"}

            Dim destinations As New AppManifestCommand With {
                .Name = "sort destinations",
                .Summary = "List the ten sorting destination slots (keys 1..9 and 0, backed by MoveOn1..MoveOn9 and MoveOn0).",
                .Synopsis = "sort destinations [--json] [--result <path>]",
                .Risk = AppCommandRisk.ReadsUserData, .ColdStart = "oneshot",
                .TimeoutMs = 5000, .Idempotent = True, .Since = SortSince}
            destinations.Args.Add(JsonArg())
            destinations.Args.Add(ResultArg())
            destinations.Returns.Add(Ret("slots", "array", "ten objects in hotkey order 1..9, 0: slot (1..10), key (""1""..""9"" or ""0""), settingKey (MoveOn1..MoveOn9 or MoveOn0), path (string), configured (bool)"))
            destinations.Returns.Add(Ret("configuredCount", "int", "number of non-empty destination slots"))
            destinations.ExitCodes.Add(Ex(0, "answered"))
            destinations.ExitCodes.Add(Ex(2, "not proven: the running copy did not answer in time"))
            destinations.ExitCodes.Add(Ex(10, "unknown option"))
            destinations.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            destinations.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'sort destinations --result C:\temp\sort-slots.json' -Wait; Get-Content C:\temp\sort-slots.json -Raw | ConvertFrom-Json",
                "an object with slots (10 entries) and configuredCount"))
            m.Commands.Add(destinations)

            Dim setSlot As New AppManifestCommand With {
                .Name = "sort set",
                .Summary = "Update or clear one of the ten sorting destination slots safely whether the viewer is running or closed.",
                .Synopsis = "sort set --slot <0-9> (--path <folder> | --clear) [--json] [--result <path>]",
                .Risk = AppCommandRisk.WritesUserData, .ColdStart = "oneshot",
                .TimeoutMs = 5000, .Idempotent = True, .Since = SortSince}
            setSlot.Args.Add(New AppManifestArg With {.Name = "slot", .Kind = "enum", .Required = True, .Values = New List(Of String)(slotKeys),
                                                  .Description = "hotkey digit 1..9 (MoveOn1..MoveOn9) or 0 (slot 10, MoveOn0)"})
            setSlot.Args.Add(New AppManifestArg With {.Name = "path", .Kind = "path", .Required = False,
                                                  .Description = "local/UNC folder path (relative paths resolve against the caller working directory) or saved resource locator; need not exist yet"})
            setSlot.Args.Add(New AppManifestArg With {.Name = "clear", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                                                  .Description = "clear the slot destination"})
            setSlot.OneOf.Add({"path", "clear"})
            setSlot.Args.Add(JsonArg())
            setSlot.Args.Add(ResultArg())
            setSlot.Returns.Add(Ret("slot", "int", "internal slot index 1..10 (10 is key 0)"))
            setSlot.Returns.Add(Ret("key", "string", "hotkey digit ""1""..""9"" or ""0"""))
            setSlot.Returns.Add(Ret("settingKey", "string", "MoveOn1..MoveOn9 or MoveOn0"))
            setSlot.Returns.Add(Ret("path", "string", "normalized destination path or empty string when cleared"))
            setSlot.Returns.Add(Ret("configured", "bool", "true when the slot holds a non-empty destination"))
            setSlot.Returns.Add(Ret("changed", "bool", "false when the slot already held the same value"))
            setSlot.ExitCodes.Add(Ex(0, "updated or already set"))
            setSlot.ExitCodes.Add(Ex(1, "could not save the setting"))
            setSlot.ExitCodes.Add(Ex(2, "not proven: the running copy did not answer in time"))
            setSlot.ExitCodes.Add(Ex(10, "invalid --slot or --path, or both or neither of --path and --clear"))
            setSlot.ExitCodes.Add(Ex(11, "the running viewer is busy with an open dialog or the destination lock timed out"))
            setSlot.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            setSlot.Examples.Add(Sample("powershell",
                "(Start-Process .\" & ExeName & " -ArgumentList 'sort set --slot 1 --path D:\Sorted\Keep' -Wait -PassThru).ExitCode",
                "0 and MoveOn1 points to D:\Sorted\Keep"))
            m.Commands.Add(setSlot)

            Dim history As New AppManifestCommand With {
                .Name = "sort history",
                .Summary = "Return recent completed sort moves and copies newest-first from the bounded local history.",
                .Synopsis = "sort history [--last <n>] [--since <timestamp>] [--json] [--result <path>]",
                .Risk = AppCommandRisk.ReadsUserData, .ColdStart = "oneshot",
                .TimeoutMs = 5000, .Idempotent = True, .Since = SortSince}
            history.Args.Add(New AppManifestArg With {.Name = "last", .Kind = "int", .Required = False, .DefaultValue = AppJsonValue.Number(50),
                                                  .Description = "maximum number of newest entries to return (1 to 200)"})
            history.Args.Add(New AppManifestArg With {.Name = "since", .Kind = "string", .Required = False,
                                                  .Description = "ISO-8601 UTC or offset timestamp; return only entries strictly newer than this instant"})
            history.Args.Add(JsonArg())
            history.Args.Add(ResultArg())
            history.Returns.Add(Ret("entries", "array", "newest-first objects: timestamp (ISO-8601 UTC), operation (move or copy), slot (1..10), key, source, destination, destinationFolder"))
            history.Returns.Add(Ret("count", "int", "number of entries returned"))
            history.Returns.Add(Ret("truncated", "bool", "true when additional matching entries were omitted to stay within the response size limit"))
            history.ExitCodes.Add(Ex(0, "answered"))
            history.ExitCodes.Add(Ex(2, "not proven: the running copy did not answer in time"))
            history.ExitCodes.Add(Ex(10, "invalid --last or --since value"))
            history.ExitCodes.Add(Ex(12, "the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off"))
            history.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'sort history --last 20 --result C:\temp\sort-history.json' -Wait; Get-Content C:\temp\sort-history.json -Raw | ConvertFrom-Json",
                "an object with entries, count and truncated"))
            m.Commands.Add(history)
        End Sub

        ''' <summary>FMSWIN-0802: headless one-shot picture commands that run in the started process without opening the
        ''' viewer or disturbing any running viewer window. Originals are never modified; existing outputs require
        ''' <c>--overwrite</c>.</summary>
        Private Sub AddPictureCommands(m As AppCommandManifest)
            Dim infoFormats As String() = {"png", "jpeg", "jpg", "webp", "gif", "bmp", "tiff", "tif", "avif", "heif", "jxl", "qoi", "tga", "pbm"}
            Dim writableFormats As String() = {"png", "jpg", "jpeg", "webp", "bmp", "tiff"}
            Dim backgrounds As String() = {"white", "black", "gray", "transparent"}

            Dim info As New AppManifestCommand With {
                .Name = "picture info",
                .Summary = "Read dimensions, format, transparency, orientation and file size for one picture or a folder, and optionally check required limits.",
                .Synopsis = "picture info <target> [--recursive] [--width <n>] [--height <n>] [--min-width <n>] [--min-height <n>] [--max-width <n>] [--max-height <n>] [--format <format>] [--no-alpha] [--json] [--result <path>]",
                .Risk = AppCommandRisk.ReadsUserData, .Forward = AppCommandForward.Never,
                .ColdStart = "oneshot", .TimeoutMs = 60000, .Idempotent = True, .Since = PictureSince}
            info.Args.Add(New AppManifestArg With {.Name = "target", .Kind = "path", .Required = True, .Positional = True,
                .Description = "A picture file or a folder of pictures to inspect."})
            info.Args.Add(New AppManifestArg With {.Name = "recursive", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                .Description = "Include pictures in subfolders when target is a folder."})
            info.Args.Add(New AppManifestArg With {.Name = "width", .Kind = "int", .Required = False,
                .Description = "Require exact display width in pixels."})
            info.Args.Add(New AppManifestArg With {.Name = "height", .Kind = "int", .Required = False,
                .Description = "Require exact display height in pixels."})
            info.Args.Add(New AppManifestArg With {.Name = "min-width", .Kind = "int", .Required = False,
                .Description = "Require display width at least this many pixels."})
            info.Args.Add(New AppManifestArg With {.Name = "min-height", .Kind = "int", .Required = False,
                .Description = "Require display height at least this many pixels."})
            info.Args.Add(New AppManifestArg With {.Name = "max-width", .Kind = "int", .Required = False,
                .Description = "Require display width at most this many pixels."})
            info.Args.Add(New AppManifestArg With {.Name = "max-height", .Kind = "int", .Required = False,
                .Description = "Require display height at most this many pixels."})
            info.Args.Add(New AppManifestArg With {.Name = "format", .Kind = "enum", .Required = False, .Values = New List(Of String)(infoFormats),
                .Description = "Require this picture container format."})
            info.Args.Add(New AppManifestArg With {.Name = "no-alpha", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                .Description = "Require pictures without transparency (no alpha channel)."})
            info.Args.Add(JsonArg())
            info.Args.Add(ResultArg())
            info.Returns.Add(New AppManifestReturn With {.Name = "count", .Kind = "int", .Description = "number of pictures inspected"})
            info.Returns.Add(New AppManifestReturn With {.Name = "passed", .Kind = "bool", .Description = "true when every picture was readable and met all given limits"})
            info.Returns.Add(New AppManifestReturn With {.Name = "failedCount", .Kind = "int", .Description = "number of pictures that failed a limit or could not be read"})
            info.Returns.Add(New AppManifestReturn With {.Name = "items", .Kind = "array", .Description = "one object per picture: path, name, readable, width, height, format, hasAlpha, orientation, exifOrientation, bytes, frames, and meetsLimits/violations when limits are given"})
            info.Returns.Add(New AppManifestReturn With {.Name = "failed", .Kind = "array", .Description = "only the pictures that did not meet the limits or could not be read: path, name and violations"})
            info.ExitCodes.Add(Ex(0, "inspected"))
            info.ExitCodes.Add(Ex(1, "inspection failed"))
            info.ExitCodes.Add(Ex(10, "usage or invalid limit"))
            info.ExitCodes.Add(Ex(11, "the target does not exist or contains no pictures"))
            info.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'picture info D:\store-shots --width 1080 --height 1920 --no-alpha --result C:\temp\shots.json' -Wait -PassThru",
                "exit 0; shots.json names any picture that does not meet 1080x1920 without transparency"))
            m.Commands.Add(info)

            Dim crop As New AppManifestCommand With {
                .Name = "picture crop",
                .Summary = "Cut a rectangle out of a picture and write it to a new file, optionally magnified so small details are easier to see.",
                .Synopsis = "picture crop <input> --x <n> --y <n> --width <n> --height <n> --out <path> [--scale <n>] [--quality <n>] [--overwrite] [--json] [--result <path>]",
                .Risk = AppCommandRisk.WritesUserData, .Forward = AppCommandForward.Never,
                .ColdStart = "oneshot", .TimeoutMs = 60000, .Idempotent = True, .Since = PictureSince}
            crop.Args.Add(New AppManifestArg With {.Name = "input", .Kind = "path", .Required = True, .Positional = True,
                .Description = "The source picture file; never modified."})
            crop.Args.Add(New AppManifestArg With {.Name = "x", .Kind = "int", .Required = True,
                .Description = "Left pixel coordinate of the crop rectangle (0 or greater)."})
            crop.Args.Add(New AppManifestArg With {.Name = "y", .Kind = "int", .Required = True,
                .Description = "Top pixel coordinate of the crop rectangle (0 or greater)."})
            crop.Args.Add(New AppManifestArg With {.Name = "width", .Kind = "int", .Required = True,
                .Description = "Width of the crop rectangle in pixels (clamped to the right edge)."})
            crop.Args.Add(New AppManifestArg With {.Name = "height", .Kind = "int", .Required = True,
                .Description = "Height of the crop rectangle in pixels (clamped to the bottom edge)."})
            crop.Args.Add(New AppManifestArg With {.Name = "out", .Kind = "path", .Required = True,
                .Description = "Output picture file (.png, .jpg, .jpeg, .webp, .bmp or .tiff). Must differ from input; its folder must exist."})
            crop.Args.Add(New AppManifestArg With {.Name = "scale", .Kind = "int", .Required = False, .DefaultValue = AppJsonValue.Number(100),
                .Description = "Magnification percentage, 100 to 1000 (for example 200 doubles each side)."})
            crop.Args.Add(New AppManifestArg With {.Name = "quality", .Kind = "int", .Required = False, .DefaultValue = AppJsonValue.Number(92),
                .Description = "Compression quality, 1 to 100, for JPEG or lossy WebP output."})
            crop.Args.Add(New AppManifestArg With {.Name = "overwrite", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                .Description = "Replace an existing output file (never allows replacing the original input)."})
            crop.Args.Add(JsonArg())
            crop.Args.Add(ResultArg())
            crop.Returns.Add(New AppManifestReturn With {.Name = "out", .Kind = "path", .Description = "the output file written"})
            crop.Returns.Add(New AppManifestReturn With {.Name = "width", .Kind = "int", .Description = "output width in pixels"})
            crop.Returns.Add(New AppManifestReturn With {.Name = "height", .Kind = "int", .Description = "output height in pixels"})
            crop.Returns.Add(New AppManifestReturn With {.Name = "format", .Kind = "string", .Description = "output format"})
            crop.Returns.Add(New AppManifestReturn With {.Name = "bytes", .Kind = "int", .Description = "output file size in bytes"})
            crop.ExitCodes.Add(Ex(0, "saved"))
            crop.ExitCodes.Add(Ex(1, "the picture could not be read or written"))
            crop.ExitCodes.Add(Ex(10, "invalid rectangle, scale, quality, output format or --out equals input"))
            crop.ExitCodes.Add(Ex(11, "the input or output folder does not exist, or --out exists without --overwrite (reason exists)"))
            crop.ExitCodes.Add(Ex(13, "not enough space or output exceeds the pixel budget"))
            crop.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'picture crop D:\screen.png --x 100 --y 60 --width 320 --height 180 --scale 200 --out C:\temp\detail.png --overwrite' -Wait -PassThru",
                "exit 0; detail.png is a 640x360 magnified crop and screen.png is unchanged"))
            m.Commands.Add(crop)

            Dim resize As New AppManifestCommand With {
                .Name = "picture resize",
                .Summary = "Resize or convert one picture or a folder of pictures into a new file or folder without changing the originals.",
                .Synopsis = "picture resize <input> --out <path> [--max-side <n>] [--width <n>] [--height <n>] [--format <format>] [--quality <n>] [--allow-upscale] [--recursive] [--overwrite] [--json] [--result <path>]",
                .Risk = AppCommandRisk.WritesUserData, .Forward = AppCommandForward.Never,
                .ColdStart = "oneshot", .TimeoutMs = 300000, .Idempotent = True, .Since = PictureSince}
            resize.Args.Add(New AppManifestArg With {.Name = "input", .Kind = "path", .Required = True, .Positional = True,
                .Description = "A picture file or a folder of pictures; originals are never modified."})
            resize.Args.Add(New AppManifestArg With {.Name = "out", .Kind = "path", .Required = True,
                .Description = "Output picture file (for a single input) or output folder (for a folder input; created if its parent folder exists). Must not overwrite any original."})
            resize.Args.Add(New AppManifestArg With {.Name = "max-side", .Kind = "int", .Required = False,
                .Description = "Fit the longest side to at most this many pixels while keeping aspect ratio."})
            resize.Args.Add(New AppManifestArg With {.Name = "width", .Kind = "int", .Required = False,
                .Description = "Maximum target width in pixels while keeping aspect ratio."})
            resize.Args.Add(New AppManifestArg With {.Name = "height", .Kind = "int", .Required = False,
                .Description = "Maximum target height in pixels while keeping aspect ratio."})
            resize.Args.Add(New AppManifestArg With {.Name = "format", .Kind = "enum", .Required = False, .Values = New List(Of String)(writableFormats),
                .Description = "Output format for conversion (png, jpg, jpeg, webp, bmp or tiff)."})
            resize.Args.Add(New AppManifestArg With {.Name = "quality", .Kind = "int", .Required = False, .DefaultValue = AppJsonValue.Number(92),
                .Description = "Compression quality, 1 to 100, for JPEG or lossy WebP output."})
            resize.Args.Add(New AppManifestArg With {.Name = "allow-upscale", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                .Description = "Allow enlarging pictures that are already smaller than the requested size."})
            resize.Args.Add(New AppManifestArg With {.Name = "recursive", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                .Description = "Include subfolders when input is a folder, mirroring the relative layout under --out."})
            resize.Args.Add(New AppManifestArg With {.Name = "overwrite", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                .Description = "Replace existing output files (never allows replacing any original input)."})
            resize.Args.Add(JsonArg())
            resize.Args.Add(ResultArg())
            resize.Returns.Add(New AppManifestReturn With {.Name = "count", .Kind = "int", .Description = "number of output files written"})
            resize.Returns.Add(New AppManifestReturn With {.Name = "out", .Kind = "path", .Description = "the output file or folder"})
            resize.Returns.Add(New AppManifestReturn With {.Name = "items", .Kind = "array", .Description = "one object per written file: input, out, width, height, format and bytes"})
            resize.ExitCodes.Add(Ex(0, "saved"))
            resize.ExitCodes.Add(Ex(1, "a picture could not be read or written"))
            resize.ExitCodes.Add(Ex(10, "invalid dimensions, quality, format, or an output collides with an original"))
            resize.ExitCodes.Add(Ex(11, "the input or parent folder does not exist, no pictures found, or an output exists without --overwrite (reason exists)"))
            resize.ExitCodes.Add(Ex(13, "not enough space or output exceeds the pixel budget"))
            resize.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'picture resize D:\photos --out D:\photos-small --max-side 1600 --format jpg --quality 88' -Wait -PassThru",
                "exit 0; resized JPEGs appear in D:\photos-small and D:\photos is unchanged"))
            m.Commands.Add(resize)

            Dim sheet As New AppManifestCommand With {
                .Name = "picture sheet",
                .Summary = "Place several pictures side by side on one sheet with each picture's file name captioned below it.",
                .Synopsis = "picture sheet --in <path> [--in <path> ...] --out <path> [--columns <n>] [--cell-width <n>] [--cell-height <n>] [--padding <n>] [--background <color>] [--no-caption] [--overwrite] [--json] [--result <path>]",
                .Risk = AppCommandRisk.WritesUserData, .Forward = AppCommandForward.Never,
                .ColdStart = "oneshot", .TimeoutMs = 120000, .Idempotent = True, .Since = PictureSince}
            sheet.Args.Add(New AppManifestArg With {.Name = "in", .Kind = "path", .Required = True,
                .Description = "A picture file or a folder of pictures; repeat --in to pass several files in order."})
            sheet.Args.Add(New AppManifestArg With {.Name = "out", .Kind = "path", .Required = True,
                .Description = "Output sheet file (.png, .jpg, .jpeg, .webp, .bmp or .tiff). Must differ from every input; its folder must exist."})
            sheet.Args.Add(New AppManifestArg With {.Name = "columns", .Kind = "int", .Required = False,
                .Description = "Number of columns (1 to 64); chosen automatically from the picture count when omitted."})
            sheet.Args.Add(New AppManifestArg With {.Name = "cell-width", .Kind = "int", .Required = False, .DefaultValue = AppJsonValue.Number(480),
                .Description = "Maximum picture width per tile in pixels (32 to 4096)."})
            sheet.Args.Add(New AppManifestArg With {.Name = "cell-height", .Kind = "int", .Required = False, .DefaultValue = AppJsonValue.Number(360),
                .Description = "Maximum picture height per tile in pixels (32 to 4096)."})
            sheet.Args.Add(New AppManifestArg With {.Name = "padding", .Kind = "int", .Required = False, .DefaultValue = AppJsonValue.Number(16),
                .Description = "Spacing around and between tiles in pixels (0 to 256)."})
            sheet.Args.Add(New AppManifestArg With {.Name = "background", .Kind = "enum", .Required = False, .DefaultValue = AppJsonValue.Text("white"), .Values = New List(Of String)(backgrounds),
                .Description = "Sheet background colour: white, black, gray or transparent."})
            sheet.Args.Add(New AppManifestArg With {.Name = "no-caption", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                .Description = "Omit the file name caption below each picture."})
            sheet.Args.Add(New AppManifestArg With {.Name = "overwrite", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                .Description = "Replace an existing output file."})
            sheet.Args.Add(JsonArg())
            sheet.Args.Add(ResultArg())
            sheet.Returns.Add(New AppManifestReturn With {.Name = "out", .Kind = "path", .Description = "the sheet file written"})
            sheet.Returns.Add(New AppManifestReturn With {.Name = "width", .Kind = "int", .Description = "sheet width in pixels"})
            sheet.Returns.Add(New AppManifestReturn With {.Name = "height", .Kind = "int", .Description = "sheet height in pixels"})
            sheet.Returns.Add(New AppManifestReturn With {.Name = "columns", .Kind = "int", .Description = "columns in the grid"})
            sheet.Returns.Add(New AppManifestReturn With {.Name = "rows", .Kind = "int", .Description = "rows in the grid"})
            sheet.Returns.Add(New AppManifestReturn With {.Name = "count", .Kind = "int", .Description = "number of pictures placed on the sheet"})
            sheet.Returns.Add(New AppManifestReturn With {.Name = "captions", .Kind = "array", .Description = "the file names placed under the tiles, in order"})
            sheet.Returns.Add(New AppManifestReturn With {.Name = "bytes", .Kind = "int", .Description = "output file size in bytes"})
            sheet.ExitCodes.Add(Ex(0, "saved"))
            sheet.ExitCodes.Add(Ex(1, "a picture could not be read or the sheet could not be written"))
            sheet.ExitCodes.Add(Ex(10, "invalid grid option, output format, or --out equals an input"))
            sheet.ExitCodes.Add(Ex(11, "an input or the output folder does not exist, no pictures found, or --out exists without --overwrite (reason exists)"))
            sheet.ExitCodes.Add(Ex(13, "not enough space or the sheet exceeds the pixel budget"))
            sheet.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'picture sheet --in D:\screens --out C:\temp\screens-sheet.png --overwrite' -Wait -PassThru",
                "exit 0; one sheet image holds all screens side by side with their file names below"))
            m.Commands.Add(sheet)

            Dim cmp As New AppManifestCommand With {
                .Name = "picture compare",
                .Summary = "Compare two pictures, report whether they are the same or differ, how much area differs and where, and optionally save a marked diff image.",
                .Synopsis = "picture compare <first> <second> [--out <path>] [--tolerance <n>] [--overwrite] [--json] [--result <path>]",
                .Risk = AppCommandRisk.WritesUserData, .Forward = AppCommandForward.Never,
                .ColdStart = "oneshot", .TimeoutMs = 60000, .Idempotent = True, .Since = PictureSince}
            cmp.Args.Add(New AppManifestArg With {.Name = "first", .Kind = "path", .Required = True, .Positional = True,
                .Description = "The first picture file."})
            cmp.Args.Add(New AppManifestArg With {.Name = "second", .Kind = "path", .Required = True, .Positional = True,
                .Description = "The second picture file."})
            cmp.Args.Add(New AppManifestArg With {.Name = "out", .Kind = "path", .Required = False,
                .Description = "Optional output picture (.png, .jpg, .jpeg, .webp, .bmp or .tiff) marking the differing pixels and bounding box. Must differ from both inputs; its folder must exist."})
            cmp.Args.Add(New AppManifestArg With {.Name = "tolerance", .Kind = "int", .Required = False, .DefaultValue = AppJsonValue.Number(0),
                .Description = "Maximum per-channel delta (0 to 255) still treated as equal."})
            cmp.Args.Add(New AppManifestArg With {.Name = "overwrite", .Kind = "bool", .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                .Description = "Replace an existing --out file."})
            cmp.Args.Add(JsonArg())
            cmp.Args.Add(ResultArg())
            cmp.Returns.Add(New AppManifestReturn With {.Name = "same", .Kind = "bool", .Description = "true when both pictures match within tolerance and have the same size"})
            cmp.Returns.Add(New AppManifestReturn With {.Name = "verdict", .Kind = "string", .Description = "same or differ"})
            cmp.Returns.Add(New AppManifestReturn With {.Name = "sameSize", .Kind = "bool", .Description = "true when both pictures have the same upright dimensions"})
            cmp.Returns.Add(New AppManifestReturn With {.Name = "firstWidth", .Kind = "int", .Description = "first picture width in pixels"})
            cmp.Returns.Add(New AppManifestReturn With {.Name = "firstHeight", .Kind = "int", .Description = "first picture height in pixels"})
            cmp.Returns.Add(New AppManifestReturn With {.Name = "secondWidth", .Kind = "int", .Description = "second picture width in pixels"})
            cmp.Returns.Add(New AppManifestReturn With {.Name = "secondHeight", .Kind = "int", .Description = "second picture height in pixels"})
            cmp.Returns.Add(New AppManifestReturn With {.Name = "diffPixels", .Kind = "int", .Description = "number of differing pixels"})
            cmp.Returns.Add(New AppManifestReturn With {.Name = "totalPixels", .Kind = "int", .Description = "total compared pixels across the union canvas"})
            cmp.Returns.Add(New AppManifestReturn With {.Name = "diffPercent", .Kind = "number", .Description = "percentage of area that differs (0 to 100, rounded to 4 decimal places, half to even)"})
            cmp.Returns.Add(New AppManifestReturn With {.Name = "bounds", .Kind = "object", .Description = "bounding box {x, y, width, height} of all differing pixels, or null when same"})
            cmp.Returns.Add(New AppManifestReturn With {.Name = "out", .Kind = "path", .Description = "written diff image path when --out was given"})
            cmp.Returns.Add(New AppManifestReturn With {.Name = "bytes", .Kind = "int", .Description = "written diff image size in bytes when --out was given"})
            cmp.ExitCodes.Add(Ex(0, "compared"))
            cmp.ExitCodes.Add(Ex(1, "a picture could not be read or the diff image could not be written"))
            cmp.ExitCodes.Add(Ex(10, "invalid tolerance, output format, or --out equals an input"))
            cmp.ExitCodes.Add(Ex(11, "an input or the --out folder does not exist, or --out exists without --overwrite (reason exists)"))
            cmp.ExitCodes.Add(Ex(13, "not enough space or picture exceeds the pixel budget"))
            cmp.Examples.Add(Sample("powershell",
                "Start-Process .\" & ExeName & " -ArgumentList 'picture compare D:\before.png D:\after.png --out C:\temp\diff.png --overwrite --result C:\temp\diff.json' -Wait -PassThru",
                "exit 0; diff.json reports same/differ, diffPercent and bounds, and diff.png highlights the change"))
            m.Commands.Add(cmp)
        End Sub

        ''' <summary>FMSWIN-1469, APP-COMMANDS section 22: the program's own Microsoft Defender exclusions. Local only, run
        ''' by the process that received the command, outside the setting of rule 13.</summary>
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
                .Description = "Confirm the change; without it the command is refused with exit 10."})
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
            spec.Args.Add(ResultArg())
            spec.Returns.Add(New AppManifestReturn With {.Name = "state", .Kind = "string", .Description = "excluded, partial, not-excluded or unknown"})
            spec.Returns.Add(New AppManifestReturn With {.Name = "paths", .Kind = "array", .Description = "the path exclusions the answer is about"})
            spec.Returns.Add(New AppManifestReturn With {.Name = "processes", .Kind = "array", .Description = "the process exclusions the answer is about"})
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

        ''' <summary>The six shipped spellings of the build switch (compared without regard to case).</summary>
        Friend ReadOnly StreamCatalogBuildSpellings As String() = {
            "--build-stream-catalog", "-build-stream-catalog", "/build-stream-catalog",
            "--build-catalog", "-build-catalog", "/build-catalog"}

        ''' <summary>The six shipped spellings of the check switch.</summary>
        Friend ReadOnly StreamCatalogCheckSpellings As String() = {
            "--check-stream-catalog", "-check-stream-catalog", "/check-stream-catalog",
            "--check-catalog", "-check-catalog", "/check-catalog"}

        Friend Function ToMarkdown() As String
            Return CommandDocs.ToMarkdown(Build(), SettingLabelEnglish, SettingPlaceEnglish, ReplyFolder)
        End Function

        ''' <summary>The frozen spellings of rule 2 that keep their old transport and behaviour: an empty command
        ''' line and the show-window token. Anything that is not a verb word stays the old path argument.</summary>
        Friend Const LegacyShowToken As String = "::fms-show-window::"

        ''' <summary>
        ''' Whether a command line is a command of this profile (APP-COMMANDS 0.2 item A.1). A first argument is a
        ''' command when it is a reserved word - the first word of a verb or of an alias spelling - and a reserved
        ''' word wins over a file of the same name; the disk is never probed. Any other first word (the frozen
        ''' spellings: empty, the show token, a path, -NoBack, a ".ext" name, a bare file name) keeps being read as
        ''' the path it always was, by the verb that opens a file.
        ''' </summary>
        Friend Function IsCommandLine(args As IList(Of String)) As Boolean
            If args Is Nothing OrElse args.Count = 0 Then Return False
            Return Build().IsReservedFirstWord(args(0))
        End Function

        ''' <summary>The verbs the viewer answers even while a modal window is open (rule 10): read-only status checks and <c>device *</c>.</summary>
        Friend Function IgnoresBusy(verb As String) As Boolean
            Return String.Equals(verb, "status", StringComparison.Ordinal) OrElse
                   String.Equals(verb, "exchange status", StringComparison.Ordinal) OrElse
                   String.Equals(verb, "exchange devices", StringComparison.Ordinal) OrElse
                   String.Equals(verb, "setup status", StringComparison.Ordinal) OrElse
                   String.Equals(verb, "sort destinations", StringComparison.Ordinal) OrElse
                   String.Equals(verb, "sort history", StringComparison.Ordinal) OrElse
                   DeviceVerbRows.IsDeviceVerb(verb)
        End Function

        ''' <summary>Builds the <c>status</c> response from the viewer's live state: exit 0 with <c>ready: true</c> when idle,
        ''' or exit 11 (<c>busy</c>) with <c>ready: false</c> while a modal window, the welcome wizard, or closing blocks commands.</summary>
        Friend Function BuildStatusResponse(requestId As String, version As String, pid As Integer, exe As String,
                                            busy As Boolean, acceptsRestrictedCommands As Boolean, listening As Boolean,
                                            readyMessage As String, busyMessage As String) As AppCommandResponse
            Dim data As AppJsonValue = AppJsonValue.NewObject()
            data.Add("version", AppJsonValue.Text(version))
            data.Add("pid", AppJsonValue.Number(CLng(pid)))
            data.Add("exe", AppJsonValue.Text(exe))
            data.Add("ready", AppJsonValue.Flag(Not busy))
            data.Add("acceptsRestrictedCommands", AppJsonValue.Flag(acceptsRestrictedCommands))
            data.Add("listening", AppJsonValue.Flag(listening))
            If busy Then Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Busy, busyMessage, data)
            Return AppCommandsProtocol.DoneResponse(requestId, readyMessage, data)
        End Function

    End Module

End Namespace
