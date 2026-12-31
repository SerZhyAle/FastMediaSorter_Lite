Option Strict On
Option Explicit On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports Sza.AppCommandsKit

' FMSWIN-0625 Phase 2 (REMOTE-CONTROL 0.11 rule 19): the manifest rows of the OS-level `device *` verbs of the Windows
' platform, separate from the runner (src\AppCommands\DeviceVerbs.vb) because these rows are what the command tables and
' scripts\Build-CliDocs.ps1 read: no Localization call, no interop, no UI - pure manifest building. One shared file
' linked into the viewer (by the modern glob) and the Share Manager (by its <Compile Include> row); both command tables
' carry the same rows (<see cref="AddTo"/>), so a controller offers the same words for this target whatever program answers.
'
' The 17 verbs the Windows platform runs - `flashlight` and `dnd-set` are omitted (rule 20), and 0.12 adds `device screenshot`
' (rule 26) and `device exec` (rule 27, FMSWIN-0630). The verbs are real local CLI verbs: what the manifest lists, the program
' runs through the shared runner.

Namespace AppCommands

    Friend Module DeviceVerbRows

        ''' <summary>The 17 Windows verbs of REMOTE-CONTROL rules 19, 26 and 27, in the contract's tier order. No `flashlight`,
        ''' no `dnd-set` (rule 20).</summary>
        Friend ReadOnly Verbs As String() = {
            "device status", "device volume-get", "device volume-set", "device media-control",
            "device lock", "device screen-off", "device keep-awake", "device brightness-set", "device notify", "device ring",
            "device screenshot",
            "device sleep", "device hibernate", "device power-cancel", "device restart", "device shutdown", "device exec"}

        ''' <summary>The verbs of the risk class `device-power` (rule 21): they open the countdown of rule 22 before they run.</summary>
        Private ReadOnly PowerVerbs As String() = {"device lock", "device screen-off", "device sleep", "device hibernate", "device restart", "device shutdown"}

        Friend Function IsDeviceVerb(name As String) As Boolean
            If String.IsNullOrEmpty(name) Then Return False
            Return Array.IndexOf(Verbs, name) >= 0
        End Function

        Friend Function IsPowerVerb(name As String) As Boolean
            Return Array.IndexOf(PowerVerbs, name) >= 0
        End Function

        ''' <summary>Adds the 17 device verb rows to a command table. One builder for both programs: the verb set, the
        ''' args and the classes are the contract's, only the examples name the exe, and <paramref name="since"/> is
        ''' each program's own command-set version.</summary>
        Friend Sub AddTo(m As AppCommandManifest, exeName As String, since As String)
            Dim remote As AppManifestRemote = AppManifestRemote.Grant(since)

            Dim status As AppManifestCommand = Spec("device status", "Report the state of this device: power, screen, volume and lock.",
                "device status", AppCommandRisk.Safe, remote, since, 5000, True)
            status.Returns.Add(New AppManifestReturn With {.Name = "onBattery", .Kind = AppArgumentKind.Bool, .Description = "whether the device runs on battery"})
            status.Returns.Add(New AppManifestReturn With {.Name = "batteryPercent", .Kind = AppArgumentKind.Int, .Description = "the battery charge, 0 to 100; -1 when the device has none"})
            status.Returns.Add(New AppManifestReturn With {.Name = "charging", .Kind = AppArgumentKind.Bool, .Description = "whether the battery is charging"})
            status.Returns.Add(New AppManifestReturn With {.Name = "uptimeSeconds", .Kind = AppArgumentKind.Int, .Description = "how long the device has been on"})
            status.Returns.Add(New AppManifestReturn With {.Name = "idleSeconds", .Kind = AppArgumentKind.Int, .Description = "how long since the last input of a person"})
            status.Returns.Add(New AppManifestReturn With {.Name = "screenOn", .Kind = AppArgumentKind.Bool, .Description = "whether the screen is on"})
            status.Returns.Add(New AppManifestReturn With {.Name = "locked", .Kind = AppArgumentKind.Bool, .Description = "whether the desktop is locked"})
            status.Returns.Add(New AppManifestReturn With {.Name = "volumePercent", .Kind = AppArgumentKind.Int, .Description = "the master volume, 0 to 100; -1 when it cannot be read"})
            status.Returns.Add(New AppManifestReturn With {.Name = "muted", .Kind = AppArgumentKind.Bool, .Description = "whether the master volume is muted"})
            status.Returns.Add(New AppManifestReturn With {.Name = "keepAwake", .Kind = AppArgumentKind.Bool, .Description = "whether this program keeps the device awake"})
            status.Examples.Add(Sample(exeName, "device status", "exit 0 and the state of this device"))
            m.Commands.Add(status)

            Dim volumeGet As AppManifestCommand = Spec("device volume-get", "Say the device's master volume.",
                "device volume-get [--stream <master>]", AppCommandRisk.Safe, remote, since, 5000, True)
            volumeGet.Args.Add(New AppManifestArg With {.Name = "stream", .Kind = AppArgumentKind.String, .Required = False,
                .Description = "The volume to read; Windows answers its one master volume, whatever stream is named (the arg exists for the platforms that have several)."})
            volumeGet.Returns.Add(New AppManifestReturn With {.Name = "level", .Kind = AppArgumentKind.Int, .Description = "the master volume, 0 to 100; -1 when it cannot be read"})
            volumeGet.Returns.Add(New AppManifestReturn With {.Name = "muted", .Kind = AppArgumentKind.Bool, .Description = "whether the master volume is muted"})
            volumeGet.Examples.Add(Sample(exeName, "device volume-get", "exit 0 and the master volume level and mute state"))
            m.Commands.Add(volumeGet)

            Dim volumeSet As AppManifestCommand = Spec("device volume-set", "Set the device's master volume, change it by a delta, or mute it.",
                "device volume-set (--level <0..100> | --delta=<-100..100> | --mute=true|false) [--stream <master>]",
                AppCommandRisk.Safe, remote, since, 5000, True)
            volumeSet.Args.Add(New AppManifestArg With {.Name = "level", .Kind = AppArgumentKind.Int, .Required = False,
                .Description = "The master volume to set, 0 to 100."})
            volumeSet.Args.Add(New AppManifestArg With {.Name = "delta", .Kind = AppArgumentKind.Int, .Required = False,
                .Description = "Change the master volume by this many points, -100 to 100; a negative value needs the = spelling (--delta=-10)."})
            volumeSet.Args.Add(New AppManifestArg With {.Name = "mute", .Kind = AppArgumentKind.Bool, .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                .Description = "Mute (true) or unmute (false) the master volume. Give exactly one of level, delta and mute."})
            volumeSet.Args.Add(New AppManifestArg With {.Name = "stream", .Kind = AppArgumentKind.String, .Required = False,
                .Description = "Windows answers its one master volume, whatever stream is named."})
            volumeSet.OneOf.Add({"level", "delta", "mute"})
            volumeSet.Returns.Add(New AppManifestReturn With {.Name = "level", .Kind = AppArgumentKind.Int, .Description = "the master volume now, 0 to 100; -1 when it cannot be read"})
            volumeSet.Returns.Add(New AppManifestReturn With {.Name = "muted", .Kind = AppArgumentKind.Bool, .Description = "whether the master volume is muted now"})
            volumeSet.Examples.Add(Sample(exeName, "device volume-set --level 50", "exit 0 and the master volume set to 50"))
            m.Commands.Add(volumeSet)

            Dim media As AppManifestCommand = Spec("device media-control", "Control media playback: play or pause, next, previous, stop.",
                "device media-control --action play-pause|next|previous|stop", AppCommandRisk.Safe, remote, since, 5000, False)
            media.Args.Add(New AppManifestArg With {.Name = "action", .Kind = AppArgumentKind.String, .Required = True,
                .Description = "play-pause, next, previous or stop - the media keys of the keyboard."})
            media.Examples.Add(Sample(exeName, "device media-control --action next", "exit 0 and the next track of what plays"))
            m.Commands.Add(media)

            Dim lockSpec As AppManifestCommand = PowerSpec("device lock", "Lock this device after a countdown of 15 seconds.",
                "device lock", remote, since, CountdownTimeoutMs, True, endsSession:=False)
            lockSpec.Examples.Add(Sample(exeName, "device lock", "exit 0 and the desktop locked"))
            m.Commands.Add(lockSpec)

            Dim screenOff As AppManifestCommand = PowerSpec("device screen-off", "Turn the device's screens off after a countdown of 15 seconds.",
                "device screen-off", remote, since, CountdownTimeoutMs, True, endsSession:=False)
            screenOff.Examples.Add(Sample(exeName, "device screen-off", "exit 0 and the screens turned off"))
            m.Commands.Add(screenOff)

            Dim keepAwake As AppManifestCommand = Spec("device keep-awake", "Keep the device awake while this program runs, or let it sleep again.",
                "device keep-awake [--enabled] [--minutes <n>]", AppCommandRisk.Safe, remote, since, 5000, True)
            keepAwake.Args.Add(New AppManifestArg With {.Name = "enabled", .Kind = AppArgumentKind.Bool, .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                .Description = "Keep the device awake (true) or end the keep-awake of this program (false or absent)."})
            keepAwake.Args.Add(New AppManifestArg With {.Name = "minutes", .Kind = AppArgumentKind.Int, .Required = False,
                .Description = "How long to keep the device awake, 1 to 1440 minutes (requires --enabled); absent means until turned off or the program ends."})
            keepAwake.Returns.Add(New AppManifestReturn With {.Name = "keepAwake", .Kind = AppArgumentKind.Bool, .Description = "whether this program keeps the device awake now"})
            keepAwake.Examples.Add(Sample(exeName, "device keep-awake --enabled --minutes 30", "exit 0 and the device kept awake for 30 minutes"))
            m.Commands.Add(keepAwake)

            Dim brightness As AppManifestCommand = Spec("device brightness-set", "Set the screens' brightness over DDC-CI, where a screen answers it.",
                "device brightness-set --level <0..100>", AppCommandRisk.Safe, remote, since, 10000, True)
            brightness.Args.Add(New AppManifestArg With {.Name = "level", .Kind = AppArgumentKind.Int, .Required = True,
                .Description = "The brightness, 0 to 100. A screen that does not answer DDC-CI is skipped; the verb fails when no screen took the value."})
            brightness.Examples.Add(Sample(exeName, "device brightness-set --level 70", "exit 0 and supported screens set to 70 percent brightness"))
            m.Commands.Add(brightness)

            Dim notify As AppManifestCommand = Spec("device notify", "Show a notification on this device, in this program's own news surface.",
                "device notify --title <text> [--text <text>] [--sound]", AppCommandRisk.Safe, remote, since, 10000, False)
            notify.Args.Add(New AppManifestArg With {.Name = "title", .Kind = AppArgumentKind.String, .Required = True,
                .Description = "The title of the notice, at most 200 characters."})
            notify.Args.Add(New AppManifestArg With {.Name = "text", .Kind = AppArgumentKind.String, .Required = False,
                .Description = "The text of the notice, at most 500 characters."})
            notify.Args.Add(New AppManifestArg With {.Name = "sound", .Kind = AppArgumentKind.Bool, .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                .Description = "Play the notice sound with it."})
            notify.Examples.Add(Sample(exeName, "device notify --title ""Backup done""", "exit 0 and the notice shown on this device"))
            m.Commands.Add(notify)

            Dim ring As AppManifestCommand = Spec("device ring", "Play a chime on this device to find it.",
                "device ring [--seconds <5..60>] [--stop]", AppCommandRisk.Safe, remote, since, 5000, False)
            ring.Args.Add(New AppManifestArg With {.Name = "seconds", .Kind = AppArgumentKind.Int, .Required = False,
                .Description = "How long the chime plays, 5 to 60 seconds; 5 when absent."})
            ring.Args.Add(New AppManifestArg With {.Name = "stop", .Kind = AppArgumentKind.Bool, .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                .Description = "Stop the chime that is playing."})
            ring.Examples.Add(Sample(exeName, "device ring --seconds 10", "exit 0 and the chime playing for 10 seconds"))
            m.Commands.Add(ring)

            Dim screenshot As AppManifestCommand = Spec("device screenshot", "Capture the whole screen of this device once and save it as one PNG into the received-files folder.",
                "device screenshot", AppCommandRisk.ReadsUserData, remote, since, 10000, True)
            screenshot.Returns.Add(New AppManifestReturn With {.Name = "path", .Kind = AppArgumentKind.Path,
                .Description = "the absolute path of the saved PNG on this device; the image itself never travels inside the answer"})
            screenshot.Examples.Add(Sample(exeName, "device screenshot", "exit 0 and the PNG path in the answer"))
            m.Commands.Add(screenshot)

            Dim sleepSpec As AppManifestCommand = PowerSpec("device sleep", "Put this device to sleep.",
                "device sleep [--delay-seconds <0..600>]", remote, since, 600000, False, endsSession:=True)
            sleepSpec.Args.Add(DelayArg())
            sleepSpec.Examples.Add(Sample(exeName, "device sleep --delay-seconds 30", "exit 0 and the device entering sleep after the delay and countdown"))
            m.Commands.Add(sleepSpec)

            Dim hibernate As AppManifestCommand = PowerSpec("device hibernate", "Hibernate this device.",
                "device hibernate [--delay-seconds <0..600>]", remote, since, 600000, False, endsSession:=True)
            hibernate.Args.Add(DelayArg())
            hibernate.Examples.Add(Sample(exeName, "device hibernate --delay-seconds 30", "exit 0 and the device hibernating after the delay and countdown"))
            m.Commands.Add(hibernate)

            Dim powerCancel As AppManifestCommand = Spec("device power-cancel", "Cancel a pending power action on this device (REMOTE-CONTROL rule 22).",
                "device power-cancel", AppCommandRisk.Safe, remote, since, 5000, True)
            powerCancel.Returns.Add(New AppManifestReturn With {.Name = "cancelled", .Kind = AppArgumentKind.Bool,
                .Description = "true when a power countdown stood and was cancelled; false when nothing stood"})
            powerCancel.Examples.Add(Sample(exeName, "device power-cancel", "exit 0 and any pending power countdown cancelled"))
            m.Commands.Add(powerCancel)

            Dim restart As AppManifestCommand = PowerSpec("device restart", "Restart this device, closing nothing by force.",
                "device restart [--delay-seconds <0..600>]", remote, since, 600000, False, endsSession:=True)
            restart.Args.Add(DelayArg())
            restart.Returns.Add(New AppManifestReturn With {.Name = "returns", .Kind = AppArgumentKind.String,
                .Description = "by-itself when Windows will sign the user in again without a person and bring this program back; after-sign-in when someone must sign in on the device first"})
            restart.Examples.Add(Sample(exeName, "device restart --delay-seconds 30", "exit 0 and the system restarting after the delay and countdown; a program with unsaved work still stops it"))
            m.Commands.Add(restart)

            Dim shutdown As AppManifestCommand = PowerSpec("device shutdown", "Shut this device down, closing nothing by force.",
                "device shutdown [--delay-seconds <0..600>]", remote, since, 600000, False, endsSession:=True)
            shutdown.Args.Add(DelayArg())
            shutdown.Examples.Add(Sample(exeName, "device shutdown", "exit 0 and the system shutting down; a program with unsaved work still stops it"))
            m.Commands.Add(shutdown)

            Dim exec As AppManifestCommand = Spec("device exec", "Run one command in the Windows terminal (cmd.exe) as this program's own user, never elevated, and answer with its exit code and its output.",
                "device exec --command <text> [--timeout <10..600>]", AppCommandRisk.RunsCode, remote, since, 600000, False)
            exec.Args.Add(New AppManifestArg With {.Name = "command", .Kind = AppArgumentKind.String, .Required = True,
                .Description = "The command line the Windows shell runs, at most 8192 bytes of UTF-8. A command that needs elevation fails with its own exit; nothing is elevated. The Share Manager's own setup commands are refused."})
            exec.Args.Add(New AppManifestArg With {.Name = "timeout", .Kind = AppArgumentKind.Int, .Required = False, .DefaultValue = AppJsonValue.Number(120L),
                .Description = "How long the command may run, 10 to 600 seconds; 120 when absent. Past it the command is stopped and the verb fails (reason timeout)."})

            exec.Returns.Add(New AppManifestReturn With {.Name = "exit", .Kind = AppArgumentKind.Int,
                .Description = "the exit code the command itself answered"})
            exec.Returns.Add(New AppManifestReturn With {.Name = "output", .Kind = AppArgumentKind.String,
                .Description = "the command's stdout and stderr combined, cut to the 65536-byte answer bound with truncated true when it was longer"})
            exec.ExitCodes.Add(New AppManifestExitCode With {.Code = 2, .Meaning = "the command did not finish within --timeout; it was stopped"})
            exec.Examples.Add(Sample(exeName, "device exec --command ""echo ok""", "exit 0 and {""exit"":0,""output"":""ok""} in the answer"))
            m.Commands.Add(exec)

            For Each entry As AppManifestCommand In m.Commands
                If Not IsDeviceVerb(entry.Name) Then Continue For
                entry.Synopsis = entry.Synopsis & " [--json] [--result <path>]"
                entry.Args.Add(AppCommandsProtocol.MarkLocalOnly(New AppManifestArg With {.Name = "json", .Kind = AppArgumentKind.Bool, .Required = False, .DefaultValue = AppJsonValue.Flag(False),
                                                    .Description = "print the response line instead of a sentence"}))
                entry.Args.Add(AppCommandsProtocol.MarkLocalOnly(New AppManifestArg With {.Name = "result", .Kind = AppArgumentKind.Path, .Required = False,
                                                    .Description = "write the returned data to this file, whole"}))
            Next
        End Sub

        Private Function Spec(name As String, summary As String, synopsis As String, risk As String,
                              remote As AppManifestRemote, since As String, timeoutMs As Integer, idempotent As Boolean) As AppManifestCommand
            Dim entry As New AppManifestCommand With {
                .Name = name, .Summary = summary, .Synopsis = synopsis, .Risk = risk,
                .ColdStart = AppColdStart.Refuse, .TimeoutMs = timeoutMs, .Idempotent = idempotent, .Since = since, .Remote = remote}
            entry.ExitCodes.Add(New AppManifestExitCode With {.Code = 0, .Meaning = "done"})
            entry.ExitCodes.Add(New AppManifestExitCode With {.Code = 1, .Meaning = "the OS refused the action"})
            entry.ExitCodes.Add(New AppManifestExitCode With {.Code = 10, .Meaning = "a value is missing or outside its range"})
            Return entry
        End Function

        ''' <summary>A verb of the class `device-power`: its countdown can be stopped (REMOTE-CONTROL rule 22), and one that ends the
        ''' session answers that Windows took the request, never that it happened.</summary>
        Private Function PowerSpec(name As String, summary As String, synopsis As String, remote As AppManifestRemote, since As String,
                                   timeoutMs As Integer, idempotent As Boolean, endsSession As Boolean) As AppManifestCommand
            Dim entry As AppManifestCommand = Spec(name, summary, synopsis, AppCommandRisk.DevicePower, remote, since, timeoutMs, idempotent)
            If endsSession Then entry.Wait = AppCommandWait.Accepted
            entry.ExitCodes.Add(New AppManifestExitCode With {.Code = 16, .Meaning = "a person at the device or device power-cancel stopped it during its countdown; nothing ran"})
            Return entry
        End Function

        ''' <summary>How long a verb that only counts down its 15 seconds and then calls Windows may take.</summary>
        Private Const CountdownTimeoutMs As Integer = 30000

        Private Function DelayArg() As AppManifestArg
            Return New AppManifestArg With {.Name = "delay-seconds", .Kind = AppArgumentKind.Int, .Required = False,
                .Description = "Wait this many seconds (0 to 600) before the action. The wait is never shorter than 15 seconds: its last 15 are a countdown on the screen, and a person at the device or device power-cancel can stop the action all the time it waits."}
        End Function

        Private Function Sample(exeName As String, line As String, expect As String) As AppManifestExample
            Return New AppManifestExample With {.Shell = "cmd", .Line = "start /wait " & exeName & " " & line, .Expect = expect}
        End Function

    End Module

    ''' <summary>The closed return-state tokens of <c>device restart</c> (REMOTE-CONTROL 0.17 rules 7 and 22, FMSWIN-0759).</summary>
    Friend Module DeviceRestartReturn

        Friend Const ByItself As String = "by-itself"
        Friend Const AfterSignIn As String = "after-sign-in"

        Friend Function IsKnown(value As String) As Boolean
            Return String.Equals(value, ByItself, StringComparison.Ordinal) OrElse
                   String.Equals(value, AfterSignIn, StringComparison.Ordinal)
        End Function

    End Module

    ''' <summary>The pure model of the two 0.12 verbs (rules 26 and 27, FMSWIN-0630): the screenshot's file name and path
    ''' and the exec's argument bounds and output cut. No interop, no registry, no Localization call - the runner
    ''' (DeviceVerbs.vb) hands it the values, and the tests pin the bounds.</summary>
    Friend Module DeviceVerbModel

        ''' <summary>Rule 27: --command is at most 8192 bytes of UTF-8.</summary>
        Friend Const ExecCommandMaxBytes As Integer = 8192

        ''' <summary>Rule 27: --timeout is 10 to 600 seconds, 120 when absent.</summary>
        Friend Const ExecTimeoutMinSeconds As Integer = 10
        Friend Const ExecTimeoutMaxSeconds As Integer = 600
        Friend Const ExecTimeoutDefaultSeconds As Integer = 120

        ''' <summary>Rule 26: the PNG of a capture is named after the capture time, the product's own
        ''' <c>screenshot_&lt;time&gt;.png</c> convention of the viewer's window screenshot.</summary>
        Friend Function ScreenshotFileName(now As Date) As String
            Return "screenshot_" & now.ToString("yyMMdd_HHmmss", System.Globalization.CultureInfo.InvariantCulture) & ".png"
        End Function

        ''' <summary>Rule 26: one PNG inside <paramref name="folder"/> under the capture-time name.</summary>
        Friend Function ScreenshotPath(folder As String, now As Date) As String
            Dim clean As String = If(folder, String.Empty).Trim()
            If clean.Length = 0 Then Return ScreenshotFileName(now)
            Return System.IO.Path.Combine(clean, ScreenshotFileName(now))
        End Function

        ''' <summary>Rule 27: --command is required and at most 8192 bytes of UTF-8; an oversize command is bad-argument
        ''' and runs nothing.</summary>
        Friend Function TryReadExecCommand(text As String, ByRef command As String) As Boolean
            command = If(text, String.Empty)
            If command.Length = 0 Then Return False
            Return System.Text.Encoding.UTF8.GetByteCount(command) <= ExecCommandMaxBytes
        End Function

        ''' <summary>The environment variable the shell of <c>device exec</c> carries, so every program started in it knows that another
        ''' device asked (FMSWIN-0747): the Share Manager's <c>setup</c> verbs do not exist there.</summary>
        Friend Const ExecMarkVariable As String = "FMS_REMOTE_EXEC"

        ''' <summary>One of this product's programs followed by its <c>setup</c> or local-only personal-mode verbs
        ''' (<c>exchange link</c>, <c>exchange device-remove</c>, <c>exchange mode</c>), in the spellings cmd.exe and PowerShell take.</summary>
        Private ReadOnly OwnSetup As New System.Text.RegularExpressions.Regex(
            "(?:^|[\\/\s(&|])(?:FastMediaSorterCompanion|FastMediaSorter_LITE)(?:\.exe)?\s+(?:(?:-[A-Za-z]+|--%)\s+)*@?\(?\s*(?:setup|exchange\s+(?:link|device-remove|mode))(?:\s|$)",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase Or System.Text.RegularExpressions.RegexOptions.CultureInvariant)

        ''' <summary>Whether a command line for <c>device exec</c> calls this product's own <c>setup</c> verbs or local-only
        ''' <c>exchange link</c>, <c>exchange device-remove</c>, or <c>exchange mode</c> verbs (FMSWIN-0747, canon:CANONR-0402,
        ''' REMOTE-CONTROL 0.29 rule 36 / P11): a controller would widen its own rights with them, so the request is refused
        ''' before a shell starts. A line that hides the call in a script or a variable is met by <see cref="ExecMarkVariable"/>.</summary>
        Friend Function StartsOwnSetup(command As String) As Boolean
            If String.IsNullOrEmpty(command) Then Return False
            Dim plain As New System.Text.StringBuilder(command.Length)
            For Each c As Char In command
                Select Case c
                    Case "^"c, """"c, "'"c, "`"c ' quoting and escapes: they change nothing in the words themselves
                    Case ","c, ";"c, "="c : plain.Append(" "c) ' cmd.exe reads them as separators, PowerShell as a list
                    Case Else : plain.Append(c)
                End Select
            Next
            Return OwnSetup.IsMatch(plain.ToString())
        End Function

        ''' <summary>Rule 27: --timeout is 10 to 600 whole seconds, the default when absent.</summary>
        Friend Function TryReadExecTimeout(text As String, ByRef seconds As Integer) As Boolean
            seconds = ExecTimeoutDefaultSeconds
            If String.IsNullOrEmpty(text) Then Return True
            If Not Integer.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, seconds) Then Return False
            Return seconds >= ExecTimeoutMinSeconds AndAlso seconds <= ExecTimeoutMaxSeconds
        End Function

        ''' <summary>Rule 27 with rule 5's bound: the combined stdout and stderr are cut to <paramref name="maxBytes"/> of
        ''' UTF-8 so the answer fits the payload bound whole; True when the text was cut (the answer carries
        ''' <c>truncated: true</c>). The cut walks back over a partial multi-byte sequence, so it never splits a
        ''' character or a surrogate pair.</summary>
        Friend Function CutToBytes(text As String, maxBytes As Integer, ByRef cut As String) As Boolean
            Dim source As String = If(text, String.Empty)
            If System.Text.Encoding.UTF8.GetByteCount(source) <= maxBytes Then
                cut = source
                Return False
            End If
            If maxBytes <= 0 Then
                cut = String.Empty
                Return True
            End If
            Dim bytes As Byte() = System.Text.Encoding.UTF8.GetBytes(source)
            Dim [end] As Integer = Math.Min(maxBytes, bytes.Length)
            ' When the first DROPPED byte is a continuation byte, the multi-byte sequence it belongs to starts
            ' inside the kept range and is cut: walk back over that sequence to its lead byte and drop it whole,
            ' so the cut never keeps a partial sequence (which would decode as one replacement character).
            ' A complete sequence at the boundary is kept: its first dropped byte is a lead or an ASCII byte.
            Do While [end] > 0 AndAlso [end] < bytes.Length AndAlso (CInt(bytes([end])) And &HC0) = &H80
                [end] -= 1
            Loop
            cut = System.Text.Encoding.UTF8.GetString(bytes, 0, [end])
            Return True
        End Function

    End Module

End Namespace
