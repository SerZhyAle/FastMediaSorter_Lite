# Command line of FastMediaSorter_LITE.exe

<!-- Generated from the command table in code (scripts/Build-CliDocs.ps1); never edit by hand. -->

Fast Media Sorter & Sharing, command set 1.21, contract `APP-COMMANDS` 0.1. The same list in machine form is `docs/cli-commands.json` and the output of `FastMediaSorter_LITE.exe commands --json`.

A command is handed to the copy that is already running; that copy does the work and answers, and the program you started exits with the answer's code. The program is a window program: from `cmd` use `start /wait`, from PowerShell `Start-Process -Wait -PassThru`, and read the exit code. Text is printed to the console the program was started from; `--json` prints the response line itself, and `--result <path>` writes the returned data to a file. When standard output is redirected to a pipe or file, the program writes UTF-8 (no BOM); in PowerShell on a Windows OEM console (such as cp866), set `[Console]::OutputEncoding = [System.Text.Encoding]::UTF8` before piping.

The running copy writes its answer file into one folder only, `%TEMP%\FastMediaSorter-commands` of your account (a `TEMP` redirected in your shell does not move it; the running copy's own `%TEMP%` is accepted too): a request that names a reply path anywhere else is not run, nothing is written for it, and the program notes it in its log.

## Commands

| Command | What it does | Risk | With nothing running | Bound |
| --- | --- | --- | --- | --- |
| [`commands`](#commands) | List the commands this program accepts. | `safe` | answers by itself, starts no window | 5000 ms |
| [`version`](#version) | Print the version of this program. | `safe` | answers by itself, starts no window | 5000 ms |
| [`status`](#status) | Report whether the program is running and ready for commands. | `safe` | exit 11, not running | 2000 ms |
| [`show`](#show) | Bring the window to the front, or open the window named by --page, starting the program when it is not running. A start with no arguments is this verb: with the program not running it starts as a plain launch always did; with it running, the window comes to the front, or another window opens when Settings allow several. | `safe` | starts the program | 30000 ms |
| [`quit`](#quit) | Close the running program. | `safe` | answers by itself, starts no window | 10000 ms |
| [`open`](#open) | Show a file or a folder in the viewer, or hand a resource locator or a document the viewer reads to the dialog that reads it. The bare launch (the verb word left out) is this verb. | `safe` | starts the program | 60000 ms |
| [`phone-code receive`](#phone-code-receive) | Take the connection code a phone showed (relayed by the Share Manager) into the Resources panel's import dialog; nothing is added until the person confirms. | `writes-user-data` | starts the program | 30000 ms |
| [`file current`](#file-current) | Say which file the viewer shows now. | `reads-user-data` | exit 11, not running | 2000 ms |
| [`file next`](#file-next) | Show the next file of the listing, as the right arrow does; on the last file it stays there, where the arrow key wraps to the first. | `safe` | exit 11, not running | 5000 ms |
| [`file previous`](#file-previous) | Show the previous file of the listing; on the first file it stays there. | `safe` | exit 11, not running | 5000 ms |
| [`file first`](#file-first) | Show the first file of the listing. | `safe` | exit 11, not running | 5000 ms |
| [`file last`](#file-last) | Show the last file of the listing. | `safe` | exit 11, not running | 5000 ms |
| [`file goto`](#file-goto) | Show the file at a given place of the listing. | `safe` | exit 11, not running | 5000 ms |
| [`slideshow start`](#slideshow-start) | Start the slideshow as the toolbar button does, or at random with --random. | `safe` | exit 11, not running | 5000 ms |
| [`slideshow stop`](#slideshow-stop) | Stop the slideshow. | `safe` | exit 11, not running | 5000 ms |
| [`screenshot window`](#screenshot-window) | Save what the viewer window shows now as a PNG image. | `reads-user-data` | exit 11, not running | 10000 ms |
| [`settings open`](#settings-open) | Open the Settings window on a page, and on a row of it when one is named. | `safe` | starts the program | 30000 ms |
| [`exchange status`](#exchange-status) | Report whether an exchange account is set up and whether it is connected. | `safe` | answers by itself, starts no window | 5000 ms |
| [`resource list`](#resource-list) | List configured media resources (names and types, never passwords or addresses). | `reads-user-data` | answers by itself, starts no window | 5000 ms |
| [`exchange sign-in`](#exchange-sign-in) | Sign this viewer in to an exchange account, or register a new account when the connection string carries an invitation or --invitation-word-file is given. The server's certificate is checked before anything of the account is sent. | `leaves-machine` | starts the program | 60000 ms |
| [`exchange sign-out`](#exchange-sign-out) | Sign this viewer out of its exchange account entry (or all entries when no filter is given): forgets the local token, entry and keys, and revokes the device on the server when connected. | `leaves-machine` | starts the program | 60000 ms |
| [`exchange devices`](#exchange-devices) | List the devices of this viewer's exchange account from what the running viewer already knows, with no extra network call; reports when the control stream is down. | `reads-user-data` | exit 11, not running | 5000 ms |
| [`exchange open-files`](#exchange-open-files) | Show the folders and drives another device of this exchange account offers; nothing is opened until the person chooses, unless there is only one folder without a PIN. | `safe` | starts the program | 30000 ms |
| [`exchange device-remove`](#exchange-device-remove) | Remove another device from this viewer's exchange account and, when inside a personal access circle, rotate the circle secret to epoch + 1. Naming this device is refused (use exchange sign-out); an ambiguous device name is refused without guessing. | `leaves-machine` | starts the program | 60000 ms |
| [`exchange link`](#exchange-link) | Create a one-time 600 s personal-access link file (--out) or link this viewer into a circle from a link file (--from). The link secret never appears in output, data, events or logs. | `leaves-machine` | starts the program | 60000 ms |
| [`exchange mode`](#exchange-mode) | Switch this viewer's local target access mode between personal and strict. Widening to personal requires --yes; switching to strict restores preserved per-command grants. | `leaves-machine` | starts the program | 30000 ms |
| [`setup allow-commands`](#setup-allow-commands) | Turn the setting that admits commands of every class other than safe on or off, for both programs. The person sees on the screen that it was changed. | `safe` | starts the program | 30000 ms |
| [`setup listen`](#setup-listen) | Turn on or off whether this viewer accepts commands from the person's other devices. The person sees on the screen that it was changed; a device still needs a grant. | `safe` | starts the program | 30000 ms |
| [`setup grant`](#setup-grant) | Let one controller device of the exchange account ask this viewer for commands of one class or one verb. One class or one verb in one call; the person sees on the screen what was granted. | `safe` | starts the program | 30000 ms |
| [`setup revoke`](#setup-revoke) | Take every grant of one device back at once. | `safe` | starts the program | 30000 ms |
| [`setup status`](#setup-status) | Say how the switches stand and which controller devices of the viewer's exchange entries hold which grants. | `reads-user-data` | exit 11, not running | 5000 ms |
| [`page status`](#page-status) | Report whether the HTML page viewer can show a finished converter result now. | `safe` | answers by itself, starts no window | 5000 ms |
| [`page open`](#page-open) | Show a finished doc-html-translate output folder in the viewer. | `safe` | starts the program | 60000 ms |
| [`sort destinations`](#sort-destinations) | List the ten sorting destination slots (keys 1..9 and 0, backed by MoveOn1..MoveOn9 and MoveOn0). | `reads-user-data` | answers by itself, starts no window | 5000 ms |
| [`sort set`](#sort-set) | Update or clear one of the ten sorting destination slots safely whether the viewer is running or closed. | `writes-user-data` | answers by itself, starts no window | 5000 ms |
| [`sort history`](#sort-history) | Return recent completed sort moves and copies newest-first from the bounded local history. | `reads-user-data` | answers by itself, starts no window | 5000 ms |
| [`picture info`](#picture-info) | Read dimensions, format, transparency, orientation and file size for one picture or a folder, and optionally check required limits. | `reads-user-data` | answers by itself, starts no window | 60000 ms |
| [`picture crop`](#picture-crop) | Cut a rectangle out of a picture and write it to a new file, optionally magnified so small details are easier to see. | `writes-user-data` | answers by itself, starts no window | 60000 ms |
| [`picture resize`](#picture-resize) | Resize or convert one picture or a folder of pictures into a new file or folder without changing the originals. | `writes-user-data` | answers by itself, starts no window | 300000 ms |
| [`picture sheet`](#picture-sheet) | Place several pictures side by side on one sheet with each picture's file name captioned below it. | `writes-user-data` | answers by itself, starts no window | 120000 ms |
| [`picture compare`](#picture-compare) | Compare two pictures, report whether they are the same or differ, how much area differs and where, and optionally save a marked diff image. | `writes-user-data` | answers by itself, starts no window | 60000 ms |
| [`antivirus status`](#antivirus-status) | Say whether this program's own files are in the Microsoft Defender exclusions. Windows shows the list to administrators only, so any other caller gets the state unknown. | `safe` | answers by itself, starts no window | 200000 ms |
| [`antivirus add`](#antivirus-add) | Add this program's own files, never a path the caller names, to the Microsoft Defender exclusions. Needs an elevated caller; never raises an elevation prompt. | `writes-user-data` | answers by itself, starts no window | 200000 ms |
| [`antivirus remove`](#antivirus-remove) | Remove this program's own files and installation folder from the Microsoft Defender exclusions. Needs an elevated caller; never raises an elevation prompt. | `writes-user-data` | answers by itself, starts no window | 200000 ms |
| [`device status`](#device-status) | Report the state of this device: power, screen, volume and lock. | `safe` | exit 11, not running | 5000 ms |
| [`device volume-get`](#device-volume-get) | Say the device's master volume. | `safe` | exit 11, not running | 5000 ms |
| [`device volume-set`](#device-volume-set) | Set the device's master volume, change it by a delta, or mute it. | `safe` | exit 11, not running | 5000 ms |
| [`device media-control`](#device-media-control) | Control media playback: play or pause, next, previous, stop. | `safe` | exit 11, not running | 5000 ms |
| [`device lock`](#device-lock) | Lock this device after a countdown of 15 seconds. | `device-power` | exit 11, not running | 30000 ms |
| [`device screen-off`](#device-screen-off) | Turn the device's screens off after a countdown of 15 seconds. | `device-power` | exit 11, not running | 30000 ms |
| [`device keep-awake`](#device-keep-awake) | Keep the device awake while this program runs, or let it sleep again. | `safe` | exit 11, not running | 5000 ms |
| [`device brightness-set`](#device-brightness-set) | Set the screens' brightness over DDC-CI, where a screen answers it. | `safe` | exit 11, not running | 10000 ms |
| [`device notify`](#device-notify) | Show a notification on this device, in this program's own news surface. | `safe` | exit 11, not running | 10000 ms |
| [`device ring`](#device-ring) | Play a chime on this device to find it. | `safe` | exit 11, not running | 5000 ms |
| [`device screenshot`](#device-screenshot) | Capture the whole screen of this device once and save it as one PNG into the received-files folder. | `reads-user-data` | exit 11, not running | 10000 ms |
| [`device sleep`](#device-sleep) | Put this device to sleep. | `device-power` | exit 11, not running | 600000 ms |
| [`device hibernate`](#device-hibernate) | Hibernate this device. | `device-power` | exit 11, not running | 600000 ms |
| [`device power-cancel`](#device-power-cancel) | Cancel a pending power action on this device (REMOTE-CONTROL rule 22). | `safe` | exit 11, not running | 5000 ms |
| [`device restart`](#device-restart) | Restart this device, closing nothing by force. | `device-power` | exit 11, not running | 600000 ms |
| [`device shutdown`](#device-shutdown) | Shut this device down, closing nothing by force. | `device-power` | exit 11, not running | 600000 ms |
| [`device exec`](#device-exec) | Run one command in the Windows terminal (cmd.exe) as this program's own user, never elevated, and answer with its exit code and its output. | `runs-code` | exit 11, not running | 600000 ms |

## Exit codes

| Code | Meaning |
| --- | --- |
| 0 | done |
| 1 | the command ran and the operation failed |
| 2 | not proven: no answer inside the bound, or the running copy is older and must be restarted |
| 10 | usage: unknown command, unknown option, bad value, request too large |
| 11 | not ready: nothing running, or busy with an open window |
| 12 | permission: the setting below is off, or the running copy is elevated and the caller is not |
| 13 | resources: too large, or no room |
| 15 | network: the server did not answer |
| 16 | stopped by the person |

## Risk classes and the setting

A `safe` command is always accepted. A command of any other class (`reads-user-data`, `writes-user-data`, `leaves-machine`) is refused with exit 12 while the setting **Allow commands from other programs** (Settings, General) is off. It is off until the person turns it on, there or with the Share Manager's command `setup allow-commands on --yes` typed on this computer; no other device can change it. A command marked `forward: never` runs in the started process with the caller's own rights and reaches nothing a running copy holds, so this setting does not hold it (contract `APP-COMMANDS` item C.4).

## Remote commands

A command marked **Remote** may also be asked from another device of the same exchange account, but only while the person has turned on listening in this program's own window, and only by a device the person ticked there (contract `REMOTE-CONTROL`). `confirm: grant` lets the grants and the consent chosen there decide; `confirm: device` asks the person on this machine for every request. The setting above never applies to a remote request, and no remote request changes it. A remote request names the command and one member of `args` per option; the options `--json` and `--result` belong to a console and a file, so a remote request has neither, and the remote answer to `commands` lists only the Remote commands.

## commands

List the commands this program accepts.

```
commands [--json] [--developer] [--lang <tag>]
```

- Risk: `safe`; with nothing running: answers by itself, starts no window; forward: `never` (runs in the started process); answer: `done` within 5000 ms; idempotent: yes; since 1.0.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.2.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the manifest (docs/cli-commands.json) instead of the readable list; it carries every command |
| `--developer` | bool | no | list the developer commands in the readable list too |
| `--lang` | string | no | language tag (such as en, ru, uk) for localized remote command and argument titles; falls back to English |

| Exit | Meaning |
| --- | --- |
| 0 | printed |
| 10 | unknown option |

```powershell
Start-Process .\FastMediaSorter_LITE.exe -ArgumentList 'commands --json' -RedirectStandardOutput C:\temp\fms-commands.json -Wait
```

Expect: exit 0 and the file equals docs/cli-commands.json.

## version

Print the version of this program.

```
version [--json]
```

- Risk: `safe`; with nothing running: answers by itself, starts no window; forward: `never` (runs in the started process); answer: `done` within 5000 ms; idempotent: yes; since 1.0.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.2.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the response line instead of a sentence |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `version` | string | the program version |
| `cliVersion` | string | the version of the command set this manifest describes |

| Exit | Meaning |
| --- | --- |
| 0 | printed |
| 10 | unknown option |

```bat
start /wait FastMediaSorter_LITE.exe version
```

Expect: exit 0 and the version on the console.

## status

Report whether the program is running and ready for commands.

```
status [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: exit 11, not running; answer: `done` within 2000 ms; idempotent: yes; since 1.0.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.2.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `version` | string | the running program's version |
| `pid` | int | its process id |
| `exe` | string | its file name |
| `ready` | bool | true when no window blocks commands |
| `acceptsRestrictedCommands` | bool | whether the setting admits commands of a class other than safe |
| `listening` | bool | whether this program listens to commands from the person's other devices (the switch of REMOTE-CONTROL rule 8) |

| Exit | Meaning |
| --- | --- |
| 0 | running and ready |
| 11 | not running, or busy |

```powershell
(Start-Process .\FastMediaSorter_LITE.exe -ArgumentList 'status' -Wait -PassThru).ExitCode
```

Expect: 0 while the program runs, 11 otherwise.

## show

Bring the window to the front, or open the window named by --page, starting the program when it is not running. A start with no arguments is this verb: with the program not running it starts as a plain launch always did; with it running, the window comes to the front, or another window opens when Settings allow several.

```
show [--page <page>]
```

- Risk: `safe`; with nothing running: starts the program; answer: `done` within 30000 ms; idempotent: yes; since 1.0.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.2.
- Also reached by: (no arguments), `::fms-show-window::`.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--page` | enum | no | the surface to open: external-control opens the External control window without changing any setting |

| Exit | Meaning |
| --- | --- |
| 0 | the window is on the screen |
| 1 | the program could not be started |
| 2 | not proven: the program this command started was not ready in time and is left running, or the running copy is older and must be restarted |
| 10 | unknown option or value |
| 11 | busy |

```bat
start /wait FastMediaSorter_LITE.exe show
```

Expect: exit 0 and the window in front.

```bat
start /wait FastMediaSorter_LITE.exe show --page external-control
```

Expect: exit 0 and the External control window is on screen.

## quit

Close the running program.

```
quit [--stop-jobs]
```

- Risk: `safe`; with nothing running: answers by itself, starts no window; answer: `done` within 10000 ms; idempotent: yes; since 1.0.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.2.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--stop-jobs` | bool | no | Consent to stop file operations that are running: they are told to start nothing further, the one in progress is finished, and the program closes. Without it, quit is refused (busy) while file operations run. |

| Exit | Meaning |
| --- | --- |
| 0 | closed, or nothing was running |
| 1 | the window did not close |
| 11 | busy: file operations are running and --stop-jobs was not given, or a window is open |

```powershell
(Start-Process .\FastMediaSorter_LITE.exe -ArgumentList 'quit' -Wait -PassThru).ExitCode
```

Expect: 0, and no viewer process is left.

## open

Show a file or a folder in the viewer, or hand a resource locator or a document the viewer reads to the dialog that reads it. The bare launch (the verb word left out) is this verb.

```
open (<target> | --target-file <path> | --file <path>..) [--start-file <path>] [--no-back] [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: starts the program; answer: `done` within 60000 ms; idempotent: yes; since 1.0.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.6.
- Also reached by: `<path>`, `-NoBack <path>`, `<path> -NoBack`.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `<target>` | string, sensitive | no | A file, a folder, an archive, a UNC share path, a resource locator (sftp:// or gd://), a Share Manager document (.fmscfg, .fmsexch while the exchange client is offered) or a live broadcast descriptor (a .fmsbcast file or an intent link). An internal ::name:: token is refused. An address may carry a user name and password (smb://user:password@host/share): the value is never written to the log or an answer. |
| `--target-file` | path | no | Read the target from this file instead of the command line (one line, UTF-8), so an address with a password stays out of the shell history. Give either the target or this option, never --file. A remote request never carries it: the controller never names a file of the target to build its target (REMOTE-CONTROL 0.12). |
| `--file` | path | no | A media file in the exact ordered listing to show. Repeat for each file; paths are relative to the caller's working folder. |
| `--start-file` | path | no | The file from the repeated --file inputs to display first. Defaults to the first file. |
| `--no-back` | bool | no | Keep background tasks off for the session (the shipped -NoBack switch, any letter case, before or after the target). |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

Exactly one of `<target>`, `--target-file`, `--file` is given.

| Returned | Kind | Meaning |
| --- | --- | --- |
| `kind` | string | what the target turned out to be: image, video, audio, document, archive, folder, resource or other |
| `count` | int | how many files the folder listing holds; no names |

| Exit | Meaning |
| --- | --- |
| 0 | shown, or handed to the dialog that reads it |
| 1 | the program could not be started |
| 2 | not proven: the program may still be working |
| 10 | no target given, target inputs combined, an invalid file list or start file, or --target-file holds no single line |
| 11 | a target file does not exist, or the viewer is busy |
| 15 | the network share did not answer |

```bat
start /wait FastMediaSorter_LITE.exe open D:\Photos\2026
```

Expect: exit 0; the folder is on screen.

```powershell
Start-Process .\FastMediaSorter_LITE.exe -ArgumentList 'open \\nas\media\clip.mp4 --result C:\temp\open.json' -Wait
```

Expect: exit 0; the file holds {"kind":"video","count":N}.

```bat
start /wait FastMediaSorter_LITE.exe open --target-file C:\temp\nas-address.txt
```

Expect: exit 0; the address in the file is open, and it is in neither the shell history nor the log.

## phone-code receive

Take the connection code a phone showed (relayed by the Share Manager) into the Resources panel's import dialog; nothing is added until the person confirms.

```
phone-code receive --secret-file <path>
```

- Risk: `writes-user-data`; with nothing running: starts the program; answer: `done` within 30000 ms; idempotent: no; since 1.0.
- Also reached by: `::fms-phone-code::`, `::fms-phone-code-file::`.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--secret-file` | path | yes | A UTF-8 file that holds the phone connection code, or the code document the Share Manager opened. The viewer reads it, keeps nothing and never logs it. The shipped ::fms-phone-code:: spelling carries the code itself inside the window message, never on a command line. |

| Exit | Meaning |
| --- | --- |
| 0 | the import dialog is shown |
| 1 | the program could not be started |
| 2 | not proven: the program may still be working |
| 10 | no --secret-file given |
| 11 | the file does not exist, or the viewer is busy |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |

```powershell
Start-Process .\FastMediaSorter_LITE.exe -ArgumentList 'phone-code receive --secret-file C:\temp\code.txt' -Wait -PassThru
```

Expect: exit 0; the import dialog shows what would be added.

## file current

Say which file the viewer shows now.

```
file current [--json] [--result <path>]
```

- Risk: `reads-user-data`; with nothing running: exit 11, not running; answer: `done` within 2000 ms; idempotent: yes; since 1.1.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.6.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `path` | path | the full path of the shown file |
| `index` | int | its place in the listing, counted from 1 |
| `count` | int | how many files the listing holds |
| `kind` | string | image, video, audio, document, text, archive or other |

| Exit | Meaning |
| --- | --- |
| 0 | answered |
| 11 | not running, busy, or nothing is shown |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |

```powershell
Start-Process .\FastMediaSorter_LITE.exe -ArgumentList 'file current --result C:\temp\cur.json' -Wait; Get-Content C:\temp\cur.json -Raw | ConvertFrom-Json
```

Expect: an object with path, index, count and kind.

## file next

Show the next file of the listing, as the right arrow does; on the last file it stays there, where the arrow key wraps to the first.

```
file next [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: exit 11, not running; answer: `done` within 5000 ms; idempotent: no; since 1.1.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.6.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `index` | int | the new place, counted from 1 |
| `count` | int | how many files the listing holds |
| `kind` | string | what the new file is: image, video, audio, document, text, archive or other |

| Exit | Meaning |
| --- | --- |
| 0 | moved, or already there |
| 11 | not running, busy, or nothing is shown |

```bat
start /wait FastMediaSorter_LITE.exe file next
```

Expect: exit 0; the next file is on screen.

## file previous

Show the previous file of the listing; on the first file it stays there.

```
file previous [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: exit 11, not running; answer: `done` within 5000 ms; idempotent: no; since 1.1.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.6.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `index` | int | the new place, counted from 1 |
| `count` | int | how many files the listing holds |
| `kind` | string | what the new file is: image, video, audio, document, text, archive or other |

| Exit | Meaning |
| --- | --- |
| 0 | moved, or already there |
| 11 | not running, busy, or nothing is shown |

```bat
start /wait FastMediaSorter_LITE.exe file previous
```

Expect: exit 0; the previous file is on screen.

## file first

Show the first file of the listing.

```
file first [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: exit 11, not running; answer: `done` within 5000 ms; idempotent: yes; since 1.1.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.6.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `index` | int | always 1 |
| `count` | int | how many files the listing holds |

| Exit | Meaning |
| --- | --- |
| 0 | moved, or already there |
| 11 | not running, busy, or nothing is shown |

```bat
start /wait FastMediaSorter_LITE.exe file first
```

Expect: exit 0; the first file is on screen.

## file last

Show the last file of the listing.

```
file last [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: exit 11, not running; answer: `done` within 5000 ms; idempotent: yes; since 1.1.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.6.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `index` | int | the last place, the same number as count |
| `count` | int | how many files the listing holds |

| Exit | Meaning |
| --- | --- |
| 0 | moved, or already there |
| 11 | not running, busy, or nothing is shown |

```bat
start /wait FastMediaSorter_LITE.exe file last
```

Expect: exit 0; the last file is on screen.

## file goto

Show the file at a given place of the listing.

```
file goto --number <n> [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: exit 11, not running; answer: `done` within 5000 ms; idempotent: yes; since 1.1.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.6.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--number` | int | yes | The place, counted from 1. |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `index` | int | the place shown |
| `count` | int | how many files the listing holds |

| Exit | Meaning |
| --- | --- |
| 0 | moved, or already there |
| 10 | the number is not given, or is outside the listing |
| 11 | not running, busy, or nothing is shown |

```bat
start /wait FastMediaSorter_LITE.exe file goto --number 40
```

Expect: exit 0; file 40 is on screen.

## slideshow start

Start the slideshow as the toolbar button does, or at random with --random.

```
slideshow start [--random] [--interval-ms <n>] [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: exit 11, not running; answer: `done` within 5000 ms; idempotent: yes; since 1.1.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.6.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--random` | bool | no | Start the random slideshow (the random button). Without it the order is the one the setting for the slideshow order gives. |
| `--interval-ms` | int | no | The pause between files in milliseconds, 1000 to 120000, for this run only; the saved setting does not change. |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `running` | bool | true once the slideshow runs |
| `intervalMs` | int | the pause in use |

| Exit | Meaning |
| --- | --- |
| 0 | running |
| 10 | the pause is not a whole number from 1000 to 120000 |
| 11 | not running, busy, or nothing to show |

```bat
start /wait FastMediaSorter_LITE.exe slideshow start --random --interval-ms 8000
```

Expect: exit 0; the slideshow runs.

## slideshow stop

Stop the slideshow.

```
slideshow stop
```

- Risk: `safe`; with nothing running: exit 11, not running; answer: `done` within 5000 ms; idempotent: yes; since 1.1.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.6.

| Exit | Meaning |
| --- | --- |
| 0 | stopped, or was not running |
| 11 | the viewer is not running or is busy |

```bat
start /wait FastMediaSorter_LITE.exe slideshow stop
```

Expect: exit 0.

## screenshot window

Save what the viewer window shows now as a PNG image.

```
screenshot window --out <png> [--overwrite] [--json] [--result <path>]
```

- Risk: `reads-user-data`; with nothing running: exit 11, not running; answer: `done` within 10000 ms; idempotent: yes; since 1.1.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--out` | path | yes | The PNG file to write, used exactly as given; a folder gets screenshot_<yyMMdd>_<HHmmss>.png inside it. A relative path is relative to the caller. The folder of the file must exist: it is never created (a missing one is refused as target-missing). |
| `--overwrite` | bool | no | Replace the file when it exists. |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `width` | int | width in pixels |
| `height` | int | height in pixels |

| Exit | Meaning |
| --- | --- |
| 0 | saved |
| 10 | no --out given |
| 11 | not running, busy, the folder of --out does not exist, or the file exists and --overwrite is absent (reason exists) |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |
| 13 | not enough space for the file |

```powershell
Start-Process .\FastMediaSorter_LITE.exe -ArgumentList 'screenshot window --out C:\temp\viewer.png --overwrite' -Wait -PassThru
```

Expect: exit 0; C:\temp\viewer.png is the window as drawn.

## settings open

Open the Settings window on a page, and on a row of it when one is named.

```
settings open <node> [--row <id>] [--json]
```

- Risk: `safe`; with nothing running: starts the program; answer: `done` within 30000 ms; idempotent: yes; since 1.4.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `<node>` | string | yes | a page id of the Settings window, for example general, files, ocr or translation; an old page or group id lands on its new page; case-insensitive |
| `--row` | string | no | a row id or a group id of that page |
| `--json` | bool | no | print the response line instead of a sentence |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `node` | string | the page that opened, after an old id was resolved |

| Exit | Meaning |
| --- | --- |
| 0 | opened |
| 1 | the program could not be started |
| 2 | not proven: no answer inside the bound, or the running copy is older and must be restarted |
| 10 | no node given, no page has this id (the reply lists the ids), or the page belongs to a part that is not installed or not enabled |
| 11 | busy: a modal dialog of the viewer is open |

```bat
start /wait FastMediaSorter_LITE.exe settings open ocr
```

Expect: exit 0 and the page ocr on screen.

## exchange status

Report whether an exchange account is set up and whether it is connected.

```
exchange status [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: answers by itself, starts no window; answer: `done` within 5000 ms; idempotent: yes; since 1.8.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.8.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `accountConfigured` | bool | whether at least one exchange account entry is configured in the viewer |
| `entryCount` | int | how many exchange account entries are configured |
| `onlineCount` | int | how many configured entries currently hold a live exchange connection |
| `state` | string | not-configured, online, offline or stopped; no account name, device id, key, token or certificate fingerprint |
| `listening` | bool | whether this viewer accepts commands from the person's other devices |
| `connected` | bool | true while a live exchange server control stream is open (welcome received), else false (REMOTE-CONTROL 0.23 rule 29) |
| `server` | string | server endpoint as <host>:<port> (IPv6 in square brackets); when disconnected, the configured server it would connect to; empty when none |
| `since` | string | UTC ISO 8601 session start ending in Z; empty while disconnected or unknown |
| `functions` | string | comma-separated active function tokens without spaces (commands, receive); empty when none |

| Exit | Meaning |
| --- | --- |
| 0 | answered |
| 10 | unknown option |

```powershell
Start-Process .\FastMediaSorter_LITE.exe -ArgumentList 'exchange status --result C:\temp\ex.json' -Wait; Get-Content C:\temp\ex.json -Raw | ConvertFrom-Json
```

Expect: an object with accountConfigured, entryCount, onlineCount, state, listening, connected, server, since and functions.

## resource list

List configured media resources (names and types, never passwords or addresses).

```
resource list [--json] [--result <path>]
```

- Risk: `reads-user-data`; with nothing running: answers by itself, starts no window; answer: `done` within 5000 ms; idempotent: yes; since 1.8.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.8.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `resources` | array | one object per configured resource: id, name, kind (sftp, smb, drive or other), origin (manual, exchange or link) and readOnly (bool); no address, port, login, folder path or credential |

| Exit | Meaning |
| --- | --- |
| 0 | answered |
| 10 | unknown option |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |

```powershell
Start-Process .\FastMediaSorter_LITE.exe -ArgumentList 'resource list --result C:\temp\res.json' -Wait; (Get-Content C:\temp\res.json -Raw | ConvertFrom-Json).resources.Count
```

Expect: the number of configured media resources.

## exchange sign-in

Sign this viewer in to an exchange account, or register a new account when the connection string carries an invitation or --invitation-word-file is given. The server's certificate is checked before anything of the account is sent.

```
exchange sign-in (--server <host:port> | --connection-file <path>) [--login <name>] (--secret-file <path> | --secret-stdin) [--code | --invitation-word-file <path>] [--fingerprint <SHA256:..>] [--device-name <text>] [--replace] [--json] [--result <path>]
```

- Risk: `leaves-machine`; with nothing running: starts the program; answer: `done` within 60000 ms; idempotent: yes; since 1.14.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--server` | string | no | address of the exchange server, host:port; needs --login |
| `--connection-file` | path | no | a UTF-8 file with one connection string (FMSEXCH..), as the server or another device gives it; an invitation in it registers a new account |
| `--login` | string | no | account name; may be left out when the connection string carries it |
| `--secret-file` | path | no | a UTF-8 file with the account password (the new account's password when registering) or, with --code, the one-time code; read once, never logged and never returned |
| `--secret-stdin` | bool | no | read the password or one-time code once from redirected standard input (UTF-8, single trailing LF/CRLF trimmed); mutually exclusive with --secret-file |
| `--code` | bool | no | the secret holds a one-time code shown on another device of the account, not the password |
| `--invitation-word-file` | path | no | a UTF-8 file with the shared invitation word to register a new account; cannot be combined with --code or a connection string that carries an invitation; read once, never logged and never returned |
| `--fingerprint` | string | no | the server certificate you expect, SHA256:.. as the server shows it; needed when the certificate is not one the system trusts and the connection string does not name it |
| `--device-name` | string | no | name of this device in the account; <computer> (FMS Viewer) when left out |
| `--replace` | bool | no | re-enroll when this viewer already holds an entry for the same server and login |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

Exactly one of `--server`, `--connection-file` is given.

Exactly one of `--secret-file`, `--secret-stdin` is given.

| Returned | Kind | Meaning |
| --- | --- | --- |
| `outcome` | string | signed-in, registered, already (this viewer already holds that account entry, nothing was sent) or untrusted (refused: the certificate is not the one named, or none was named) |
| `fingerprint` | string | only with untrusted: the certificate the server presented, for the caller to compare and pass in --fingerprint |

| Exit | Meaning |
| --- | --- |
| 0 | signed in, registered, or already in that account |
| 1 | the server refused the sign-in, or the program could not be started |
| 2 | not proven: the program may still be working |
| 10 | invalid or missing option, or untrusted-cert (certificate needs --fingerprint or does not match) |
| 11 | a named file cannot be read, a question or a dialog is open in the running program, or the exchange client is not offered |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |
| 15 | the server could not be reached |

```powershell
(Start-Process .\FastMediaSorter_LITE.exe -ArgumentList 'exchange sign-in --server media.example.org:443 --login anna --secret-file C:\temp\pass.txt' -Wait -PassThru).ExitCode
```

Expect: 0 when this viewer holds an account entry on that server.

## exchange sign-out

Sign this viewer out of its exchange account entry (or all entries when no filter is given): forgets the local token, entry and keys, and revokes the device on the server when connected.

```
exchange sign-out [--server <host:port>] [--login <name>] --yes [--json] [--result <path>]
```

- Risk: `leaves-machine`; with nothing running: starts the program; answer: `done` within 60000 ms; idempotent: yes; since 1.14.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--server` | string | no | address of the exchange server entry to sign out from; omitted signs out all configured entries |
| `--login` | string | no | account login to match beside --server |
| `--yes` | bool | yes | consent: signing in again needs the password |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `outcome` | string | signed-out or none (no matching account entry was set up) |
| `removedCount` | int | how many account entries were removed |
| `serverTold` | bool | false when the server could not be told for at least one removed entry: the device stays in the account's list until another device removes it |

| Exit | Meaning |
| --- | --- |
| 0 | no matching account entry is set up in this viewer any more |
| 1 | the program could not be started |
| 2 | not proven: the program may still be working |
| 10 | invalid option or no --yes given |
| 11 | a question or a dialog is open in the running program, or the exchange client is not offered |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |

```powershell
(Start-Process .\FastMediaSorter_LITE.exe -ArgumentList 'exchange sign-out --yes' -Wait -PassThru).ExitCode
```

Expect: 0 when this viewer holds no matching account entry.

## exchange devices

List the devices of this viewer's exchange account from what the running viewer already knows, with no extra network call; reports when the control stream is down.

```
exchange devices [--json] [--result <path>]
```

- Risk: `reads-user-data`; with nothing running: exit 11, not running; answer: `done` within 5000 ms; idempotent: yes; since 1.17.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `state` | string | the last known state of the connection: not-configured, connecting, online, reconnecting, sign-in-again, pin-mismatch, update-needed, defect or stopped |
| `streamOnline` | bool | true when a live control stream is online and the directory is current |
| `devices` | array | one object per device when online: deviceId, name, product, online (bool), lastSeen (ISO 8601 UTC or null), thisDevice (bool), linked (bool) and optional circleEpoch (int when linked); no key, token, secret, server or login |

| Exit | Meaning |
| --- | --- |
| 0 | answered |
| 10 | unknown option |
| 11 | not running, no exchange account is set up, or the exchange client is not offered |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |
| 15 | the control stream is down |

```powershell
Start-Process .\FastMediaSorter_LITE.exe -ArgumentList 'exchange devices --json' -Wait
```

Expect: the device list of this account as JSON.

## exchange open-files

Show the folders and drives another device of this exchange account offers; nothing is opened until the person chooses, unless there is only one folder without a PIN.

```
exchange open-files --device <name-or-id> [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: starts the program; answer: `done` within 30000 ms; idempotent: yes; since 1.20.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--device` | string | yes | name or device id of another device in this account, as exchange devices lists it |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Exit | Meaning |
| --- | --- |
| 0 | the device is known; its folder list, its folder or the reason nothing can be opened is on screen |
| 1 | the program could not be started |
| 2 | not proven: the program may still be working |
| 10 | no --device given or an unknown option |
| 11 | no exchange account or the device was not found (a message is on screen), or the viewer is busy |

```powershell
Start-Process .\FastMediaSorter_LITE.exe -ArgumentList 'exchange open-files --device PC-2' -Wait -PassThru
```

Expect: exit 0; the folders of PC-2 are on screen.

## exchange device-remove

Remove another device from this viewer's exchange account and, when inside a personal access circle, rotate the circle secret to epoch + 1. Naming this device is refused (use exchange sign-out); an ambiguous device name is refused without guessing.

```
exchange device-remove --device <name-or-id> --yes [--json] [--result <path>]
```

- Risk: `leaves-machine`; with nothing running: starts the program; answer: `done` within 60000 ms; idempotent: yes; since 1.17.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--device` | string | yes | name or device id of another device in this account, as exchange devices lists it |
| `--yes` | bool | yes | consent: the removed device loses access to the account until it signs in again |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `outcome` | string | device-removed |
| `deviceId` | string | id of the removed device |
| `name` | string | name of the removed device |
| `circleRotated` | bool | true when a personal access circle secret was rotated after revocation |
| `circleEpoch` | int | new circle epoch when circleRotated is true |

| Exit | Meaning |
| --- | --- |
| 0 | the device was removed from the account |
| 1 | the program could not be started |
| 2 | not proven: the program may still be working |
| 10 | invalid or missing option, no --yes given, this device was named, or the name matches more than one device |
| 11 | no exchange account is set up, the device was not found, a question or a dialog is open in the running program, or the exchange client is not offered |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |
| 15 | the control stream is down or the server did not accept the removal |

```powershell
(Start-Process .\FastMediaSorter_LITE.exe -ArgumentList 'exchange device-remove --device Phone-1 --yes' -Wait -PassThru).ExitCode
```

Expect: 0 when Phone-1 is removed from the account.

## exchange link

Create a one-time 600 s personal-access link file (--out) or link this viewer into a circle from a link file (--from). The link secret never appears in output, data, events or logs.

```
exchange link (--out <file> [--overwrite] | --from <file> [--device-name <text>]) [--json] [--result <path>]
```

- Risk: `leaves-machine`; with nothing running: starts the program; answer: `done` within 60000 ms; idempotent: no; since 1.17.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--out` | path | no | file to write a one-time FMSLINK1: link to (UTF-8, current-user-only ACL); parent folder must exist and an existing file is refused without --overwrite |
| `--overwrite` | bool | no | replace the file named by --out when it already exists |
| `--from` | path | no | UTF-8 .fmslink file (max 4096 bytes) holding one FMSLINK1: invitation to enroll and link this viewer in personal mode |
| `--device-name` | string | no | visible name of this device when linking with --from; <computer> (FMS Viewer) when left out |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

Exactly one of `--out`, `--from` is given.

| Returned | Kind | Meaning |
| --- | --- | --- |
| `outcome` | string | link-written or linked |
| `expiresAt` | string | with --out: UTC expiry time of the one-time link |
| `linkIdHash` | string | first 8 lower-case hex characters of SHA-256(UTF8(linkId)) |
| `mode` | string | with --from: target access mode set after linking (personal) |
| `circleEpoch` | int | with --from: committed circle epoch |

| Exit | Meaning |
| --- | --- |
| 0 | link file written or viewer linked into the circle |
| 1 | linking or writing failed, or the program could not be started |
| 2 | not proven: the program may still be working |
| 10 | invalid, missing or conflicting option, expired or malformed link file, or untrusted-cert |
| 11 | missing input file, missing parent folder of --out, existing file without --overwrite (reason exists), no account set up, busy, or exchange unavailable |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |
| 13 | no space on the target disk |
| 14 | could not read or write the link file |
| 15 | the exchange server could not be reached or does not offer circle |

```powershell
(Start-Process .\FastMediaSorter_LITE.exe -ArgumentList 'exchange link --out C:\temp\device.fmslink' -Wait -PassThru).ExitCode
```

Expect: 0 and C:\temp\device.fmslink holds the one-time link.

```powershell
(Start-Process .\FastMediaSorter_LITE.exe -ArgumentList 'exchange link --from C:\temp\device.fmslink --device-name PC-2' -Wait -PassThru).ExitCode
```

Expect: 0 when this viewer joined the circle in personal mode.

## exchange mode

Switch this viewer's local target access mode between personal and strict. Widening to personal requires --yes; switching to strict restores preserved per-command grants.

```
exchange mode personal --yes | strict [--yes] [--json] [--result <path>]
```

- Risk: `leaves-machine`; with nothing running: starts the program; answer: `done` within 30000 ms; idempotent: yes; since 1.17.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `<mode>` | enum | yes | target access mode: personal or strict |
| `--yes` | bool | no | consent: required when widening to personal mode |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `mode` | string | target access mode now (personal or strict) |
| `changed` | bool | true when the stored mode changed |

| Exit | Meaning |
| --- | --- |
| 0 | mode applied or already set |
| 1 | the mode could not be stored, or the program could not be started |
| 2 | not proven: the program may still be working |
| 10 | invalid mode or missing --yes when switching to personal |
| 11 | a question or a dialog is open in the running program |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |

```powershell
(Start-Process .\FastMediaSorter_LITE.exe -ArgumentList 'exchange mode personal --yes' -Wait -PassThru).ExitCode
```

Expect: 0 and local access mode is personal.

```powershell
(Start-Process .\FastMediaSorter_LITE.exe -ArgumentList 'exchange mode strict' -Wait -PassThru).ExitCode
```

Expect: 0 and local access mode is strict.

## setup allow-commands

Turn the setting that admits commands of every class other than safe on or off, for both programs. The person sees on the screen that it was changed.

```
setup allow-commands on --yes | off [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: starts the program; answer: `done` within 30000 ms; idempotent: yes; since 1.14.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `<state>` | enum | yes | the state to set |
| `--yes` | bool | no | consent: from now on other programs may ask this program to work with files, the clipboard and the network; needed with on |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `allowCommands` | bool | the setting now |
| `changed` | bool | false when it already stood as asked |

| Exit | Meaning |
| --- | --- |
| 0 | set, or already as asked |
| 1 | the change could not be saved, or the program could not be started |
| 2 | not proven: the program may still be working |
| 10 | no --yes given with on; also the answer inside a shell that device exec opened, where these commands do not exist |
| 11 | a question or a dialog is open in the running program |

```powershell
(Start-Process .\FastMediaSorter_LITE.exe -ArgumentList 'setup allow-commands on --yes' -Wait -PassThru).ExitCode
```

Expect: 0 and commands of every class are admitted.

## setup listen

Turn on or off whether this viewer accepts commands from the person's other devices. The person sees on the screen that it was changed; a device still needs a grant.

```
setup listen on --yes | off [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: starts the program; answer: `done` within 30000 ms; idempotent: yes; since 1.14.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `<state>` | enum | yes | the state to set |
| `--yes` | bool | no | consent: devices of the exchange account that hold a grant may ask this viewer for commands; needed with on |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `listening` | bool | the switch now |
| `changed` | bool | false when it already stood as asked |

| Exit | Meaning |
| --- | --- |
| 0 | set, or already as asked |
| 1 | the change could not be saved, or the program could not be started |
| 2 | not proven: the program may still be working |
| 10 | no --yes given with on; also the answer inside a shell that device exec opened, where these commands do not exist |
| 11 | a question or a dialog is open in the running program |

```powershell
(Start-Process .\FastMediaSorter_LITE.exe -ArgumentList 'setup listen on --yes' -Wait -PassThru).ExitCode
```

Expect: 0 and this viewer accepts commands from the devices it granted.

## setup grant

Let one controller device of the exchange account ask this viewer for commands of one class or one verb. One class or one verb in one call; the person sees on the screen what was granted.

```
setup grant <device-id> (--class <class> | --verb <name>) --consent ask|always --yes [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: starts the program; answer: `done` within 30000 ms; idempotent: yes; since 1.14.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `<device-id>` | string | yes | the device's id in the exchange account, as setup status names it |
| `--class` | enum | no | the one class of commands to grant; mutually exclusive with --verb, there is no value for all of them |
| `--verb` | enum | no | the one remote verb to grant; mutually exclusive with --class |
| `--consent` | enum | yes | ask: the person at this device answers every request; always: a request runs without a question (refused for confirm: device verbs) |
| `--yes` | bool | yes | consent to the grant |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

Exactly one of `--class`, `--verb` is given.

| Returned | Kind | Meaning |
| --- | --- | --- |
| `deviceId` | string | the device |
| `class` | string | the class granted (present when --class was given) |
| `verb` | string | the verb granted (present when --verb was given) |
| `consent` | string | ask or always |
| `changed` | bool | false when it already stood as asked |
| `elevated` | bool | whether this program runs with administrator rights; it then refuses every command of another device except commands, version and the device verbs without a terminal, whatever is granted |

| Exit | Meaning |
| --- | --- |
| 0 | set, or already as asked |
| 1 | the change could not be saved, or the program could not be started |
| 2 | not proven: the program may still be working |
| 10 | invalid or missing option, both or neither of --class and --verb, --consent always for a confirm: device verb, or no --yes given; also the answer inside a shell that device exec opened, where these commands do not exist |
| 11 | no exchange account is configured or connected, no matching device with a trusted key was found, or a question or a dialog is open in the running program |

```powershell
(Start-Process .\FastMediaSorter_LITE.exe -ArgumentList 'setup grant dev_example --class safe --consent always --yes' -Wait -PassThru).ExitCode
```

Expect: 0 and the device may ask for safe commands; setup status names the device ids.

## setup revoke

Take every grant of one device back at once.

```
setup revoke <device-id> [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: starts the program; answer: `done` within 30000 ms; idempotent: yes; since 1.14.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `<device-id>` | string | yes | the device's id in the exchange account, as setup status names it |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `deviceId` | string | the device |
| `changed` | bool | false when it already stood as asked |

| Exit | Meaning |
| --- | --- |
| 0 | set, or already as asked |
| 1 | the change could not be saved, or the program could not be started |
| 2 | not proven: the program may still be working |
| 10 | invalid or missing option; also the answer inside a shell that device exec opened, where these commands do not exist |
| 11 | a question or a dialog is open in the running program |

```powershell
(Start-Process .\FastMediaSorter_LITE.exe -ArgumentList 'setup revoke dev_example' -Wait -PassThru).ExitCode
```

Expect: 0 and the device holds no grant.

## setup status

Say how the switches stand and which controller devices of the viewer's exchange entries hold which grants.

```
setup status [--json] [--result <path>]
```

- Risk: `reads-user-data`; with nothing running: exit 11, not running; answer: `done` within 5000 ms; idempotent: yes; since 1.14.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `allowCommands` | bool | whether commands of a class other than safe are admitted |
| `listening` | bool | whether this viewer accepts commands from the person's other devices |
| `devices` | array | one object per device that can be granted or holds a grant: deviceId, name, product, online (bool), classes (an object: each class whose commands are not all no-access, with ask, always or mixed when its commands differ) and verbs (an object: each remote verb with no-access, ask or always); no key, server or login |
| `elevated` | bool | whether this program runs with administrator rights; it then refuses every command of another device except commands, version and the device verbs without a terminal, whatever is granted |

| Exit | Meaning |
| --- | --- |
| 0 | answered |
| 11 | not running |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |

```powershell
Start-Process .\FastMediaSorter_LITE.exe -ArgumentList 'setup status --result C:\temp\setup.json' -Wait; Get-Content C:\temp\setup.json -Raw | ConvertFrom-Json
```

Expect: an object with allowCommands, listening and devices.

## page status

Report whether the HTML page viewer can show a finished converter result now.

```
page status [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: answers by itself, starts no window; forward: `never` (runs in the started process); answer: `done` within 5000 ms; idempotent: yes; since 1.9.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `available` | bool | true when a converted page can be shown now |
| `reason` | string | when available is false: off, runtime-missing or unsupported; absent when true |
| `recordSchema` | int | highest converter record schema this viewer reads |

| Exit | Meaning |
| --- | --- |
| 0 | answered |
| 10 | unknown option |

```powershell
Start-Process .\FastMediaSorter_LITE.exe -ArgumentList 'page status --result C:\temp\page-status.json' -Wait; Get-Content C:\temp\page-status.json -Raw | ConvertFrom-Json
```

Expect: an object with available, recordSchema, and reason when unavailable.

## page open

Show a finished doc-html-translate output folder in the viewer.

```
page open --in <folder> [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: starts the program; answer: `done` within 60000 ms; idempotent: yes; since 1.9.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--in` | path | yes | The converter output folder that holds .doc-html-translate.json (not a page file and not the parent folder). |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `shown` | bool | true once the page is shown on screen |

| Exit | Meaning |
| --- | --- |
| 0 | the page is shown |
| 1 | the program could not be started |
| 2 | not proven: the bound passed |
| 10 | no --in given, or the folder value is invalid |
| 11 | no finished result in that folder, the page view is off or not ready, or the viewer is busy |

```bat
start /wait FastMediaSorter_LITE.exe page open --in D:\Converted\book
```

Expect: exit 0; the converted page is on screen.

```powershell
Start-Process .\FastMediaSorter_LITE.exe -ArgumentList 'page open --in D:\Converted\book --result C:\temp\page-open.json' -Wait
```

Expect: exit 0; the file holds {"shown":true}.

## sort destinations

List the ten sorting destination slots (keys 1..9 and 0, backed by MoveOn1..MoveOn9 and MoveOn0).

```
sort destinations [--json] [--result <path>]
```

- Risk: `reads-user-data`; with nothing running: answers by itself, starts no window; answer: `done` within 5000 ms; idempotent: yes; since 1.15.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `slots` | array | ten objects in hotkey order 1..9, 0: slot (1..10), key ("1".."9" or "0"), settingKey (MoveOn1..MoveOn9 or MoveOn0), path (string), configured (bool) |
| `configuredCount` | int | number of non-empty destination slots |

| Exit | Meaning |
| --- | --- |
| 0 | answered |
| 2 | not proven: the running copy did not answer in time |
| 10 | unknown option |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |

```powershell
Start-Process .\FastMediaSorter_LITE.exe -ArgumentList 'sort destinations --result C:\temp\sort-slots.json' -Wait; Get-Content C:\temp\sort-slots.json -Raw | ConvertFrom-Json
```

Expect: an object with slots (10 entries) and configuredCount.

## sort set

Update or clear one of the ten sorting destination slots safely whether the viewer is running or closed.

```
sort set --slot <0-9> (--path <folder> | --clear) [--json] [--result <path>]
```

- Risk: `writes-user-data`; with nothing running: answers by itself, starts no window; answer: `done` within 5000 ms; idempotent: yes; since 1.15.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--slot` | enum | yes | hotkey digit 1..9 (MoveOn1..MoveOn9) or 0 (slot 10, MoveOn0) |
| `--path` | path | no | local/UNC folder path (relative paths resolve against the caller working directory) or saved resource locator; need not exist yet |
| `--clear` | bool | no | clear the slot destination |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

Exactly one of `--path`, `--clear` is given.

| Returned | Kind | Meaning |
| --- | --- | --- |
| `slot` | int | internal slot index 1..10 (10 is key 0) |
| `key` | string | hotkey digit "1".."9" or "0" |
| `settingKey` | string | MoveOn1..MoveOn9 or MoveOn0 |
| `path` | string | normalized destination path or empty string when cleared |
| `configured` | bool | true when the slot holds a non-empty destination |
| `changed` | bool | false when the slot already held the same value |

| Exit | Meaning |
| --- | --- |
| 0 | updated or already set |
| 1 | could not save the setting |
| 2 | not proven: the running copy did not answer in time |
| 10 | invalid --slot or --path, or both or neither of --path and --clear |
| 11 | the running viewer is busy with an open dialog or the destination lock timed out |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |

```powershell
(Start-Process .\FastMediaSorter_LITE.exe -ArgumentList 'sort set --slot 1 --path D:\Sorted\Keep' -Wait -PassThru).ExitCode
```

Expect: 0 and MoveOn1 points to D:\Sorted\Keep.

## sort history

Return recent completed sort moves and copies newest-first from the bounded local history.

```
sort history [--last <n>] [--since <timestamp>] [--json] [--result <path>]
```

- Risk: `reads-user-data`; with nothing running: answers by itself, starts no window; answer: `done` within 5000 ms; idempotent: yes; since 1.15.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--last` | int | no | maximum number of newest entries to return (1 to 200) |
| `--since` | string | no | ISO-8601 UTC or offset timestamp; return only entries strictly newer than this instant |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `entries` | array | newest-first objects: timestamp (ISO-8601 UTC), operation (move or copy), slot (1..10), key, source, destination, destinationFolder |
| `count` | int | number of entries returned |
| `truncated` | bool | true when additional matching entries were omitted to stay within the response size limit |

| Exit | Meaning |
| --- | --- |
| 0 | answered |
| 2 | not proven: the running copy did not answer in time |
| 10 | invalid --last or --since value |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |

```powershell
Start-Process .\FastMediaSorter_LITE.exe -ArgumentList 'sort history --last 20 --result C:\temp\sort-history.json' -Wait; Get-Content C:\temp\sort-history.json -Raw | ConvertFrom-Json
```

Expect: an object with entries, count and truncated.

## picture info

Read dimensions, format, transparency, orientation and file size for one picture or a folder, and optionally check required limits.

```
picture info <target> [--recursive] [--width <n>] [--height <n>] [--min-width <n>] [--min-height <n>] [--max-width <n>] [--max-height <n>] [--format <format>] [--no-alpha] [--json] [--result <path>]
```

- Risk: `reads-user-data`; with nothing running: answers by itself, starts no window; forward: `never` (runs in the started process; not held by the setting above); answer: `done` within 60000 ms; idempotent: yes; since 1.12.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `<target>` | path | yes | A picture file or a folder of pictures to inspect. |
| `--recursive` | bool | no | Include pictures in subfolders when target is a folder. |
| `--width` | int | no | Require exact display width in pixels. |
| `--height` | int | no | Require exact display height in pixels. |
| `--min-width` | int | no | Require display width at least this many pixels. |
| `--min-height` | int | no | Require display height at least this many pixels. |
| `--max-width` | int | no | Require display width at most this many pixels. |
| `--max-height` | int | no | Require display height at most this many pixels. |
| `--format` | enum | no | Require this picture container format. |
| `--no-alpha` | bool | no | Require pictures without transparency (no alpha channel). |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `count` | int | number of pictures inspected |
| `passed` | bool | true when every picture was readable and met all given limits |
| `failedCount` | int | number of pictures that failed a limit or could not be read |
| `items` | array | one object per picture: path, name, readable, width, height, format, hasAlpha, orientation, exifOrientation, bytes, frames, and meetsLimits/violations when limits are given |
| `failed` | array | only the pictures that did not meet the limits or could not be read: path, name and violations |

| Exit | Meaning |
| --- | --- |
| 0 | inspected |
| 1 | inspection failed |
| 10 | usage or invalid limit |
| 11 | the target does not exist or contains no pictures |

```powershell
Start-Process .\FastMediaSorter_LITE.exe -ArgumentList 'picture info D:\store-shots --width 1080 --height 1920 --no-alpha --result C:\temp\shots.json' -Wait -PassThru
```

Expect: exit 0; shots.json names any picture that does not meet 1080x1920 without transparency.

## picture crop

Cut a rectangle out of a picture and write it to a new file, optionally magnified so small details are easier to see.

```
picture crop <input> --x <n> --y <n> --width <n> --height <n> --out <path> [--scale <n>] [--quality <n>] [--overwrite] [--json] [--result <path>]
```

- Risk: `writes-user-data`; with nothing running: answers by itself, starts no window; forward: `never` (runs in the started process; not held by the setting above); answer: `done` within 60000 ms; idempotent: yes; since 1.12.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `<input>` | path | yes | The source picture file; never modified. |
| `--x` | int | yes | Left pixel coordinate of the crop rectangle (0 or greater). |
| `--y` | int | yes | Top pixel coordinate of the crop rectangle (0 or greater). |
| `--width` | int | yes | Width of the crop rectangle in pixels (clamped to the right edge). |
| `--height` | int | yes | Height of the crop rectangle in pixels (clamped to the bottom edge). |
| `--out` | path | yes | Output picture file (.png, .jpg, .jpeg, .webp, .bmp or .tiff). Must differ from input; its folder must exist. |
| `--scale` | int | no | Magnification percentage, 100 to 1000 (for example 200 doubles each side). |
| `--quality` | int | no | Compression quality, 1 to 100, for JPEG or lossy WebP output. |
| `--overwrite` | bool | no | Replace an existing output file (never allows replacing the original input). |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `out` | path | the output file written |
| `width` | int | output width in pixels |
| `height` | int | output height in pixels |
| `format` | string | output format |
| `bytes` | int | output file size in bytes |

| Exit | Meaning |
| --- | --- |
| 0 | saved |
| 1 | the picture could not be read or written |
| 10 | invalid rectangle, scale, quality, output format or --out equals input |
| 11 | the input or output folder does not exist, or --out exists without --overwrite (reason exists) |
| 13 | not enough space or output exceeds the pixel budget |

```powershell
Start-Process .\FastMediaSorter_LITE.exe -ArgumentList 'picture crop D:\screen.png --x 100 --y 60 --width 320 --height 180 --scale 200 --out C:\temp\detail.png --overwrite' -Wait -PassThru
```

Expect: exit 0; detail.png is a 640x360 magnified crop and screen.png is unchanged.

## picture resize

Resize or convert one picture or a folder of pictures into a new file or folder without changing the originals.

```
picture resize <input> --out <path> [--max-side <n>] [--width <n>] [--height <n>] [--format <format>] [--quality <n>] [--allow-upscale] [--recursive] [--overwrite] [--json] [--result <path>]
```

- Risk: `writes-user-data`; with nothing running: answers by itself, starts no window; forward: `never` (runs in the started process; not held by the setting above); answer: `done` within 300000 ms; idempotent: yes; since 1.12.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `<input>` | path | yes | A picture file or a folder of pictures; originals are never modified. |
| `--out` | path | yes | Output picture file (for a single input) or output folder (for a folder input; created if its parent folder exists). Must not overwrite any original. |
| `--max-side` | int | no | Fit the longest side to at most this many pixels while keeping aspect ratio. |
| `--width` | int | no | Maximum target width in pixels while keeping aspect ratio. |
| `--height` | int | no | Maximum target height in pixels while keeping aspect ratio. |
| `--format` | enum | no | Output format for conversion (png, jpg, jpeg, webp, bmp or tiff). |
| `--quality` | int | no | Compression quality, 1 to 100, for JPEG or lossy WebP output. |
| `--allow-upscale` | bool | no | Allow enlarging pictures that are already smaller than the requested size. |
| `--recursive` | bool | no | Include subfolders when input is a folder, mirroring the relative layout under --out. |
| `--overwrite` | bool | no | Replace existing output files (never allows replacing any original input). |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `count` | int | number of output files written |
| `out` | path | the output file or folder |
| `items` | array | one object per written file: input, out, width, height, format and bytes |

| Exit | Meaning |
| --- | --- |
| 0 | saved |
| 1 | a picture could not be read or written |
| 10 | invalid dimensions, quality, format, or an output collides with an original |
| 11 | the input or parent folder does not exist, no pictures found, or an output exists without --overwrite (reason exists) |
| 13 | not enough space or output exceeds the pixel budget |

```powershell
Start-Process .\FastMediaSorter_LITE.exe -ArgumentList 'picture resize D:\photos --out D:\photos-small --max-side 1600 --format jpg --quality 88' -Wait -PassThru
```

Expect: exit 0; resized JPEGs appear in D:\photos-small and D:\photos is unchanged.

## picture sheet

Place several pictures side by side on one sheet with each picture's file name captioned below it.

```
picture sheet --in <path> [--in <path> ...] --out <path> [--columns <n>] [--cell-width <n>] [--cell-height <n>] [--padding <n>] [--background <color>] [--no-caption] [--overwrite] [--json] [--result <path>]
```

- Risk: `writes-user-data`; with nothing running: answers by itself, starts no window; forward: `never` (runs in the started process; not held by the setting above); answer: `done` within 120000 ms; idempotent: yes; since 1.12.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--in` | path | yes | A picture file or a folder of pictures; repeat --in to pass several files in order. |
| `--out` | path | yes | Output sheet file (.png, .jpg, .jpeg, .webp, .bmp or .tiff). Must differ from every input; its folder must exist. |
| `--columns` | int | no | Number of columns (1 to 64); chosen automatically from the picture count when omitted. |
| `--cell-width` | int | no | Maximum picture width per tile in pixels (32 to 4096). |
| `--cell-height` | int | no | Maximum picture height per tile in pixels (32 to 4096). |
| `--padding` | int | no | Spacing around and between tiles in pixels (0 to 256). |
| `--background` | enum | no | Sheet background colour: white, black, gray or transparent. |
| `--no-caption` | bool | no | Omit the file name caption below each picture. |
| `--overwrite` | bool | no | Replace an existing output file. |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `out` | path | the sheet file written |
| `width` | int | sheet width in pixels |
| `height` | int | sheet height in pixels |
| `columns` | int | columns in the grid |
| `rows` | int | rows in the grid |
| `count` | int | number of pictures placed on the sheet |
| `captions` | array | the file names placed under the tiles, in order |
| `bytes` | int | output file size in bytes |

| Exit | Meaning |
| --- | --- |
| 0 | saved |
| 1 | a picture could not be read or the sheet could not be written |
| 10 | invalid grid option, output format, or --out equals an input |
| 11 | an input or the output folder does not exist, no pictures found, or --out exists without --overwrite (reason exists) |
| 13 | not enough space or the sheet exceeds the pixel budget |

```powershell
Start-Process .\FastMediaSorter_LITE.exe -ArgumentList 'picture sheet --in D:\screens --out C:\temp\screens-sheet.png --overwrite' -Wait -PassThru
```

Expect: exit 0; one sheet image holds all screens side by side with their file names below.

## picture compare

Compare two pictures, report whether they are the same or differ, how much area differs and where, and optionally save a marked diff image.

```
picture compare <first> <second> [--out <path>] [--tolerance <n>] [--overwrite] [--json] [--result <path>]
```

- Risk: `writes-user-data`; with nothing running: answers by itself, starts no window; forward: `never` (runs in the started process; not held by the setting above); answer: `done` within 60000 ms; idempotent: yes; since 1.12.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `<first>` | path | yes | The first picture file. |
| `<second>` | path | yes | The second picture file. |
| `--out` | path | no | Optional output picture (.png, .jpg, .jpeg, .webp, .bmp or .tiff) marking the differing pixels and bounding box. Must differ from both inputs; its folder must exist. |
| `--tolerance` | int | no | Maximum per-channel delta (0 to 255) still treated as equal. |
| `--overwrite` | bool | no | Replace an existing --out file. |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `same` | bool | true when both pictures match within tolerance and have the same size |
| `verdict` | string | same or differ |
| `sameSize` | bool | true when both pictures have the same upright dimensions |
| `firstWidth` | int | first picture width in pixels |
| `firstHeight` | int | first picture height in pixels |
| `secondWidth` | int | second picture width in pixels |
| `secondHeight` | int | second picture height in pixels |
| `diffPixels` | int | number of differing pixels |
| `totalPixels` | int | total compared pixels across the union canvas |
| `diffPercent` | number | percentage of area that differs (0 to 100, rounded to 4 decimal places, half to even) |
| `bounds` | object | bounding box {x, y, width, height} of all differing pixels, or null when same |
| `out` | path | written diff image path when --out was given |
| `bytes` | int | written diff image size in bytes when --out was given |

| Exit | Meaning |
| --- | --- |
| 0 | compared |
| 1 | a picture could not be read or the diff image could not be written |
| 10 | invalid tolerance, output format, or --out equals an input |
| 11 | an input or the --out folder does not exist, or --out exists without --overwrite (reason exists) |
| 13 | not enough space or picture exceeds the pixel budget |

```powershell
Start-Process .\FastMediaSorter_LITE.exe -ArgumentList 'picture compare D:\before.png D:\after.png --out C:\temp\diff.png --overwrite --result C:\temp\diff.json' -Wait -PassThru
```

Expect: exit 0; diff.json reports same/differ, diffPercent and bounds, and diff.png highlights the change.

## antivirus status

Say whether this program's own files are in the Microsoft Defender exclusions. Windows shows the list to administrators only, so any other caller gets the state unknown.

```
antivirus status [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: answers by itself, starts no window; forward: `never` (runs in the started process); answer: `done` within 200000 ms; idempotent: yes; since 1.21.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `state` | string | excluded, partial, not-excluded or unknown |
| `paths` | array | the path exclusions the answer is about |
| `processes` | array | the process exclusions the answer is about |

| Exit | Meaning |
| --- | --- |
| 0 | the state was answered |
| 1 | Defender's list could not be read |
| 10 | usage |
| 11 | Microsoft Defender Antivirus is not the active antivirus (reason target-missing) |

```powershell
Start-Process .\FastMediaSorter_LITE.exe -ArgumentList 'antivirus status' -Wait -PassThru
```

Expect: exit 0; state is excluded, partial, not-excluded or unknown.

## antivirus add

Add this program's own files, never a path the caller names, to the Microsoft Defender exclusions. Needs an elevated caller; never raises an elevation prompt.

```
antivirus add --yes [--json] [--result <path>]
```

- Risk: `writes-user-data`; with nothing running: answers by itself, starts no window; forward: `never` (runs in the started process; not held by the setting above); answer: `done` within 200000 ms; idempotent: yes; since 1.21.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--yes` | bool | no | Confirm the change; without it the command is refused with exit 10. |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `state` | string | excluded, partial, not-excluded or unknown |
| `paths` | array | the path exclusions the answer is about |
| `processes` | array | the process exclusions the answer is about |

| Exit | Meaning |
| --- | --- |
| 0 | every target is in Defender's list |
| 1 | reading the list back did not confirm the change |
| 10 | usage, or --yes is missing |
| 11 | Microsoft Defender Antivirus is not the active antivirus (reason target-missing) |
| 12 | the caller is not elevated (reason needs-person) |

```powershell
Start-Process .\FastMediaSorter_LITE.exe -ArgumentList 'antivirus add --yes' -Wait -PassThru
```

Expect: exit 0 from an elevated shell; exit 12 with reason needs-person otherwise.

## antivirus remove

Remove this program's own files and installation folder from the Microsoft Defender exclusions. Needs an elevated caller; never raises an elevation prompt.

```
antivirus remove [--json] [--result <path>]
```

- Risk: `writes-user-data`; with nothing running: answers by itself, starts no window; forward: `never` (runs in the started process; not held by the setting above); answer: `done` within 200000 ms; idempotent: yes; since 1.21.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `state` | string | excluded, partial, not-excluded or unknown |
| `paths` | array | the path exclusions the answer is about |
| `processes` | array | the process exclusions the answer is about |

| Exit | Meaning |
| --- | --- |
| 0 | no target is in Defender's list |
| 1 | reading the list back did not confirm the change |
| 10 | usage |
| 11 | Microsoft Defender Antivirus is not the active antivirus (reason target-missing) |
| 12 | the caller is not elevated (reason needs-person) |

```powershell
Start-Process .\FastMediaSorter_LITE.exe -ArgumentList 'antivirus remove' -Wait -PassThru
```

Expect: exit 0 from an elevated shell; exit 12 with reason needs-person otherwise.

## device status

Report the state of this device: power, screen, volume and lock.

```
device status [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: exit 11, not running; answer: `done` within 5000 ms; idempotent: yes; since 1.5.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.5.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `onBattery` | bool | whether the device runs on battery |
| `batteryPercent` | int | the battery charge, 0 to 100; -1 when the device has none |
| `charging` | bool | whether the battery is charging |
| `uptimeSeconds` | int | how long the device has been on |
| `idleSeconds` | int | how long since the last input of a person |
| `screenOn` | bool | whether the screen is on |
| `locked` | bool | whether the desktop is locked |
| `volumePercent` | int | the master volume, 0 to 100; -1 when it cannot be read |
| `muted` | bool | whether the master volume is muted |
| `keepAwake` | bool | whether this program keeps the device awake |

| Exit | Meaning |
| --- | --- |
| 0 | done |
| 1 | the OS refused the action |
| 10 | a value is missing or outside its range |

```bat
start /wait FastMediaSorter_LITE.exe device status
```

Expect: exit 0 and the state of this device.

## device volume-get

Say the device's master volume.

```
device volume-get [--stream <master>] [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: exit 11, not running; answer: `done` within 5000 ms; idempotent: yes; since 1.5.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.5.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--stream` | string | no | The volume to read; Windows answers its one master volume, whatever stream is named (the arg exists for the platforms that have several). |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `level` | int | the master volume, 0 to 100; -1 when it cannot be read |
| `muted` | bool | whether the master volume is muted |

| Exit | Meaning |
| --- | --- |
| 0 | done |
| 1 | the OS refused the action |
| 10 | a value is missing or outside its range |

```bat
start /wait FastMediaSorter_LITE.exe device volume-get
```

Expect: exit 0 and the master volume level and mute state.

## device volume-set

Set the device's master volume, change it by a delta, or mute it.

```
device volume-set (--level <0..100> | --delta=<-100..100> | --mute=true|false) [--stream <master>] [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: exit 11, not running; answer: `done` within 5000 ms; idempotent: yes; since 1.5.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.5.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--level` | int | no | The master volume to set, 0 to 100. |
| `--delta` | int | no | Change the master volume by this many points, -100 to 100; a negative value needs the = spelling (--delta=-10). |
| `--mute` | bool | no | Mute (true) or unmute (false) the master volume. Give exactly one of level, delta and mute. |
| `--stream` | string | no | Windows answers its one master volume, whatever stream is named. |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

Exactly one of `--level`, `--delta`, `--mute` is given.

| Returned | Kind | Meaning |
| --- | --- | --- |
| `level` | int | the master volume now, 0 to 100; -1 when it cannot be read |
| `muted` | bool | whether the master volume is muted now |

| Exit | Meaning |
| --- | --- |
| 0 | done |
| 1 | the OS refused the action |
| 10 | a value is missing or outside its range |

```bat
start /wait FastMediaSorter_LITE.exe device volume-set --level 50
```

Expect: exit 0 and the master volume set to 50.

## device media-control

Control media playback: play or pause, next, previous, stop.

```
device media-control --action play-pause|next|previous|stop [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: exit 11, not running; answer: `done` within 5000 ms; idempotent: no; since 1.5.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.5.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--action` | string | yes | play-pause, next, previous or stop - the media keys of the keyboard. |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Exit | Meaning |
| --- | --- |
| 0 | done |
| 1 | the OS refused the action |
| 10 | a value is missing or outside its range |

```bat
start /wait FastMediaSorter_LITE.exe device media-control --action next
```

Expect: exit 0 and the next track of what plays.

## device lock

Lock this device after a countdown of 15 seconds.

```
device lock [--json] [--result <path>]
```

- Risk: `device-power`; with nothing running: exit 11, not running; answer: `done` within 30000 ms; idempotent: yes; since 1.5.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.5.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Exit | Meaning |
| --- | --- |
| 0 | done |
| 1 | the OS refused the action |
| 10 | a value is missing or outside its range |
| 16 | a person at the device or device power-cancel stopped it during its countdown; nothing ran |

```bat
start /wait FastMediaSorter_LITE.exe device lock
```

Expect: exit 0 and the desktop locked.

## device screen-off

Turn the device's screens off after a countdown of 15 seconds.

```
device screen-off [--json] [--result <path>]
```

- Risk: `device-power`; with nothing running: exit 11, not running; answer: `done` within 30000 ms; idempotent: yes; since 1.5.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.5.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Exit | Meaning |
| --- | --- |
| 0 | done |
| 1 | the OS refused the action |
| 10 | a value is missing or outside its range |
| 16 | a person at the device or device power-cancel stopped it during its countdown; nothing ran |

```bat
start /wait FastMediaSorter_LITE.exe device screen-off
```

Expect: exit 0 and the screens turned off.

## device keep-awake

Keep the device awake while this program runs, or let it sleep again.

```
device keep-awake [--enabled] [--minutes <n>] [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: exit 11, not running; answer: `done` within 5000 ms; idempotent: yes; since 1.5.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.5.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--enabled` | bool | no | Keep the device awake (true) or end the keep-awake of this program (false or absent). |
| `--minutes` | int | no | How long to keep the device awake, 1 to 1440 minutes (requires --enabled); absent means until turned off or the program ends. |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `keepAwake` | bool | whether this program keeps the device awake now |

| Exit | Meaning |
| --- | --- |
| 0 | done |
| 1 | the OS refused the action |
| 10 | a value is missing or outside its range |

```bat
start /wait FastMediaSorter_LITE.exe device keep-awake --enabled --minutes 30
```

Expect: exit 0 and the device kept awake for 30 minutes.

## device brightness-set

Set the screens' brightness over DDC-CI, where a screen answers it.

```
device brightness-set --level <0..100> [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: exit 11, not running; answer: `done` within 10000 ms; idempotent: yes; since 1.5.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.5.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--level` | int | yes | The brightness, 0 to 100. A screen that does not answer DDC-CI is skipped; the verb fails when no screen took the value. |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Exit | Meaning |
| --- | --- |
| 0 | done |
| 1 | the OS refused the action |
| 10 | a value is missing or outside its range |

```bat
start /wait FastMediaSorter_LITE.exe device brightness-set --level 70
```

Expect: exit 0 and supported screens set to 70 percent brightness.

## device notify

Show a notification on this device, in this program's own news surface.

```
device notify --title <text> [--text <text>] [--sound] [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: exit 11, not running; answer: `done` within 10000 ms; idempotent: no; since 1.5.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.5.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--title` | string | yes | The title of the notice, at most 200 characters. |
| `--text` | string | no | The text of the notice, at most 500 characters. |
| `--sound` | bool | no | Play the notice sound with it. |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Exit | Meaning |
| --- | --- |
| 0 | done |
| 1 | the OS refused the action |
| 10 | a value is missing or outside its range |

```bat
start /wait FastMediaSorter_LITE.exe device notify --title "Backup done"
```

Expect: exit 0 and the notice shown on this device.

## device ring

Play a chime on this device to find it.

```
device ring [--seconds <5..60>] [--stop] [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: exit 11, not running; answer: `done` within 5000 ms; idempotent: no; since 1.5.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.5.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--seconds` | int | no | How long the chime plays, 5 to 60 seconds; 5 when absent. |
| `--stop` | bool | no | Stop the chime that is playing. |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Exit | Meaning |
| --- | --- |
| 0 | done |
| 1 | the OS refused the action |
| 10 | a value is missing or outside its range |

```bat
start /wait FastMediaSorter_LITE.exe device ring --seconds 10
```

Expect: exit 0 and the chime playing for 10 seconds.

## device screenshot

Capture the whole screen of this device once and save it as one PNG into the received-files folder.

```
device screenshot [--json] [--result <path>]
```

- Risk: `reads-user-data`; with nothing running: exit 11, not running; answer: `done` within 10000 ms; idempotent: yes; since 1.5.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.5.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `path` | path | the absolute path of the saved PNG on this device; the image itself never travels inside the answer |

| Exit | Meaning |
| --- | --- |
| 0 | done |
| 1 | the OS refused the action |
| 10 | a value is missing or outside its range |

```bat
start /wait FastMediaSorter_LITE.exe device screenshot
```

Expect: exit 0 and the PNG path in the answer.

## device sleep

Put this device to sleep.

```
device sleep [--delay-seconds <0..600>] [--json] [--result <path>]
```

- Risk: `device-power`; with nothing running: exit 11, not running; answer: `accepted` within 600000 ms; idempotent: no; since 1.5.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.5.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--delay-seconds` | int | no | Wait this many seconds (0 to 600) before the action. The wait is never shorter than 15 seconds: its last 15 are a countdown on the screen, and a person at the device or device power-cancel can stop the action all the time it waits. |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Exit | Meaning |
| --- | --- |
| 0 | done |
| 1 | the OS refused the action |
| 10 | a value is missing or outside its range |
| 16 | a person at the device or device power-cancel stopped it during its countdown; nothing ran |

```bat
start /wait FastMediaSorter_LITE.exe device sleep --delay-seconds 30
```

Expect: exit 0 and the device entering sleep after the delay and countdown.

## device hibernate

Hibernate this device.

```
device hibernate [--delay-seconds <0..600>] [--json] [--result <path>]
```

- Risk: `device-power`; with nothing running: exit 11, not running; answer: `accepted` within 600000 ms; idempotent: no; since 1.5.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.5.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--delay-seconds` | int | no | Wait this many seconds (0 to 600) before the action. The wait is never shorter than 15 seconds: its last 15 are a countdown on the screen, and a person at the device or device power-cancel can stop the action all the time it waits. |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Exit | Meaning |
| --- | --- |
| 0 | done |
| 1 | the OS refused the action |
| 10 | a value is missing or outside its range |
| 16 | a person at the device or device power-cancel stopped it during its countdown; nothing ran |

```bat
start /wait FastMediaSorter_LITE.exe device hibernate --delay-seconds 30
```

Expect: exit 0 and the device hibernating after the delay and countdown.

## device power-cancel

Cancel a pending power action on this device (REMOTE-CONTROL rule 22).

```
device power-cancel [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: exit 11, not running; answer: `done` within 5000 ms; idempotent: yes; since 1.5.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.5.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `cancelled` | bool | true when a power countdown stood and was cancelled; false when nothing stood |

| Exit | Meaning |
| --- | --- |
| 0 | done |
| 1 | the OS refused the action |
| 10 | a value is missing or outside its range |

```bat
start /wait FastMediaSorter_LITE.exe device power-cancel
```

Expect: exit 0 and any pending power countdown cancelled.

## device restart

Restart this device, closing nothing by force.

```
device restart [--delay-seconds <0..600>] [--json] [--result <path>]
```

- Risk: `device-power`; with nothing running: exit 11, not running; answer: `accepted` within 600000 ms; idempotent: no; since 1.5.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.5.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--delay-seconds` | int | no | Wait this many seconds (0 to 600) before the action. The wait is never shorter than 15 seconds: its last 15 are a countdown on the screen, and a person at the device or device power-cancel can stop the action all the time it waits. |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `returns` | string | by-itself when Windows will sign the user in again without a person and bring this program back; after-sign-in when someone must sign in on the device first |

| Exit | Meaning |
| --- | --- |
| 0 | done |
| 1 | the OS refused the action |
| 10 | a value is missing or outside its range |
| 16 | a person at the device or device power-cancel stopped it during its countdown; nothing ran |

```bat
start /wait FastMediaSorter_LITE.exe device restart --delay-seconds 30
```

Expect: exit 0 and the system restarting after the delay and countdown; a program with unsaved work still stops it.

## device shutdown

Shut this device down, closing nothing by force.

```
device shutdown [--delay-seconds <0..600>] [--json] [--result <path>]
```

- Risk: `device-power`; with nothing running: exit 11, not running; answer: `accepted` within 600000 ms; idempotent: no; since 1.5.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.5.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--delay-seconds` | int | no | Wait this many seconds (0 to 600) before the action. The wait is never shorter than 15 seconds: its last 15 are a countdown on the screen, and a person at the device or device power-cancel can stop the action all the time it waits. |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Exit | Meaning |
| --- | --- |
| 0 | done |
| 1 | the OS refused the action |
| 10 | a value is missing or outside its range |
| 16 | a person at the device or device power-cancel stopped it during its countdown; nothing ran |

```bat
start /wait FastMediaSorter_LITE.exe device shutdown
```

Expect: exit 0 and the system shutting down; a program with unsaved work still stops it.

## device exec

Run one command in the Windows terminal (cmd.exe) as this program's own user, never elevated, and answer with its exit code and its output.

```
device exec --command <text> [--timeout <10..600>] [--json] [--result <path>]
```

- Risk: `runs-code`; with nothing running: exit 11, not running; answer: `done` within 600000 ms; idempotent: no; since 1.5.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.5.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--command` | string | yes | The command line the Windows shell runs, at most 8192 bytes of UTF-8. A command that needs elevation fails with its own exit; nothing is elevated. The Share Manager's own setup commands are refused. |
| `--timeout` | int | no | How long the command may run, 10 to 600 seconds; 120 when absent. Past it the command is stopped and the verb fails (reason timeout). |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `exit` | int | the exit code the command itself answered |
| `output` | string | the command's stdout and stderr combined, cut to the 65536-byte answer bound with truncated true when it was longer |

| Exit | Meaning |
| --- | --- |
| 0 | done |
| 1 | the OS refused the action |
| 10 | a value is missing or outside its range |
| 2 | the command did not finish within --timeout; it was stopped |

```bat
start /wait FastMediaSorter_LITE.exe device exec --command "echo ok"
```

Expect: exit 0 and {"exit":0,"output":"ok"} in the answer.

## Developer commands

These are for whoever builds the data the product reads. The program you start does the work itself and hands nothing to a running copy, so the setting above does not hold them. The readable list shows them with `commands --developer`; `commands --json` always carries them.

| Command | What it does | Risk | With nothing running | Bound |
| --- | --- | --- | --- | --- |
| [`stream-catalog build`](#stream-catalog-build) | Developer command: build a stream-catalog.zip from an M3U or M3U8 playlist or a folder of playlists, and write a report beside it, named after the archive and ending in -report.txt. | `writes-user-data` | answers by itself, starts no window | 600000 ms |
| [`stream-catalog check`](#stream-catalog-check) | Developer command: run the catalog checks V1 to V12 on an existing stream-catalog.zip and write a report beside it, named after the archive and ending in -report.txt. | `writes-user-data` | answers by itself, starts no window | 120000 ms |

### stream-catalog build

Developer command: build a stream-catalog.zip from an M3U or M3U8 playlist or a folder of playlists, and write a report beside it, named after the archive and ending in -report.txt.

```
stream-catalog build <input> [--out <zip>] [--overwrite] [--force] [--json] [--result <path>]
```

- Risk: `writes-user-data`; with nothing running: answers by itself, starts no window; forward: `never` (runs in the started process; not held by the setting above); answer: `done` within 600000 ms; idempotent: yes; since 1.0.
- Also reached by: `--build-stream-catalog`, `-build-stream-catalog`, `/build-stream-catalog`, `--build-catalog`, `-build-catalog`, `/build-catalog`.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `<input>` | path | yes | The playlist file or the folder that holds playlists. |
| `--out` | path | no | The archive to write; stream-catalog.zip in the input folder (or beside the input file) when absent. The shipped option spellings -o, /o, --output and /output are accepted after a shipped verb spelling. |
| `--overwrite` | bool | no | Replace an existing archive, under the churn guard. The shipped verb spellings imply it, because they always replaced. |
| `--force` | bool | no | Bypass the churn guard that refuses a replacement losing more than 20 percent of the previous identities. The shipped spellings -f, /f, --force and /force are accepted. |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `rows` | int | rows written |
| `passed` | bool | whether the built archive passed its own checks |

| Exit | Meaning |
| --- | --- |
| 0 | built and checked |
| 1 | the build failed or the churn guard refused |
| 10 | usage |
| 11 | the input does not exist, or the archive exists and --overwrite is absent (reason exists) |

```powershell
Start-Process .\FastMediaSorter_LITE.exe -ArgumentList 'stream-catalog build D:\lists --out D:\lists\stream-catalog.zip --overwrite' -Wait -PassThru
```

Expect: exit 0; the archive exists.

### stream-catalog check

Developer command: run the catalog checks V1 to V12 on an existing stream-catalog.zip and write a report beside it, named after the archive and ending in -report.txt.

```
stream-catalog check <archive> [--json] [--result <path>]
```

- Risk: `writes-user-data`; with nothing running: answers by itself, starts no window; forward: `never` (runs in the started process; not held by the setting above); answer: `done` within 120000 ms; idempotent: yes; since 1.0.
- Also reached by: `--check-stream-catalog`, `-check-stream-catalog`, `/check-stream-catalog`, `--check-catalog`, `-check-catalog`, `/check-catalog`.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `<archive>` | path | yes | The stream-catalog.zip to check. |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `passed` | bool | whether every check passed |
| `failedChecks` | int | how many checks failed |

| Exit | Meaning |
| --- | --- |
| 0 | every check passed |
| 1 | a check failed |
| 10 | usage |
| 11 | the archive does not exist |

```bat
start /wait FastMediaSorter_LITE.exe stream-catalog check D:\lists\stream-catalog.zip
```

Expect: exit 0 when the archive passes; <stem>-report.txt is beside it.

## Command line of FastMediaSorterCompanion.exe

<!-- Generated from the command table in code (scripts/Build-CliDocs.ps1); never edit by hand. -->

Share Manager - Fast Media Sorter & Sharing, command set 1.38, contract `APP-COMMANDS` 0.1. The same list in machine form is `docs/cli-commands.json` and the output of `FastMediaSorterCompanion.exe commands --json`.

A command is handed to the copy that is already running; that copy does the work and answers, and the program you started exits with the answer's code. The program is a window program: from `cmd` use `start /wait`, from PowerShell `Start-Process -Wait -PassThru`, and read the exit code. Text is printed to the console the program was started from; `--json` prints the response line itself, and `--result <path>` writes the returned data to a file. When standard output is redirected to a pipe or file, the program writes UTF-8 (no BOM); in PowerShell on a Windows OEM console (such as cp866), set `[Console]::OutputEncoding = [System.Text.Encoding]::UTF8` before piping.

The running copy writes its answer file into one folder only, `%TEMP%\FastMediaSorter-share-manager-commands` of your account (a `TEMP` redirected in your shell does not move it; the running copy's own `%TEMP%` is accepted too): a request that names a reply path anywhere else is not run, nothing is written for it, and the program notes it in its log.

### Commands

| Command | What it does | Risk | With nothing running | Bound |
| --- | --- | --- | --- | --- |
| [`commands`](#share-manager-commands) | List the commands this program accepts. | `safe` | answers by itself, starts no window | 5000 ms |
| [`version`](#share-manager-version) | Print the version of this program. | `safe` | answers by itself, starts no window | 5000 ms |
| [`status`](#share-manager-status) | Report whether the Share Manager is running and ready for commands. | `safe` | exit 11, not running | 2000 ms |
| [`show`](#share-manager-show) | Bring the Share Manager window forward, on the page named by --page when one is given, starting the program when it is not running. A start with no arguments is this verb: it opens the window on a cold start and brings it forward when already running. | `safe` | starts the program | 30000 ms |
| [`quit`](#share-manager-quit) | Close the running Share Manager at once, without the question the tray menu Exit asks while a broadcast, a scheduled operation or a clipboard operation runs. Shared folders stay open unless --stop-sharing is given; the answer states whether folders stayed open. | `safe` | answers by itself, starts no window | 10000 ms |
| [`start`](#share-manager-start) | Make sure the Share Manager is running and apply its startup option as a plain launch does; with --silent it shows no window and no hint, as the logon autostart does. | `safe` | starts the program | 30000 ms |
| [`share add`](#share-manager-share-add) | Propose a folder to share; the person answers the proposal in the manager before anything is shared. | `leaves-machine` | starts the program | 30000 ms |
| [`share remove`](#share-manager-share-remove) | Stop sharing a folder and remove it from the Share Manager's list; files on disk are not touched. | `leaves-machine` | starts the program | 30000 ms |
| [`resource add`](#share-manager-resource-add) | Open the guided flow that adds a resource, with the camera QR scan when --camera is given. | `safe` | starts the program | 30000 ms |
| [`schedule open`](#share-manager-schedule-open) | Open the Scheduled file operations window; a folder pre-fills the source of a new operation that the person still has to save. | `safe` | starts the program | 30000 ms |
| [`broadcast open`](#share-manager-broadcast-open) | Open the broadcasts page of the Share Manager; with --path the create dialog opens with the path preselected. | `safe` | starts the program | 30000 ms |
| [`broadcast list`](#share-manager-broadcast-list) | List active HTTP broadcasts and any running live broadcast without secrets. | `safe` | starts the program | 30000 ms |
| [`broadcast stop`](#share-manager-broadcast-stop) | Stop an active HTTP broadcast or live broadcast by id. | `safe` | starts the program | 30000 ms |
| [`clipboard send`](#share-manager-clipboard-send) | Send the clipboard to the exchange server and say how it went. | `leaves-machine` | answers by itself, starts no window | 120000 ms |
| [`clipboard get`](#share-manager-clipboard-get) | Fetch the newest clipboard from the exchange server into the local clipboard and say how it went. | `writes-user-data` | answers by itself, starts no window | 120000 ms |
| [`share list`](#share-manager-share-list) | List the folders the Share Manager shares and the state of each. | `reads-user-data` | exit 11, not running | 5000 ms |
| [`share peer-copy-start`](#share-manager-share-peer-copy-start) | Start a direct peer-to-peer SFTP copy job between two shared resources without relaying file bytes through the controller. | `writes-user-data` | exit 11, not running | 35000 ms |
| [`share peer-copy-status`](#share-manager-share-peer-copy-status) | Report progress, paginated verified completed items, and failures for an owned peer-copy job (out-of-band, sender-owned). | `safe` | exit 11, not running | 5000 ms |
| [`share peer-copy-cancel`](#share-manager-share-peer-copy-cancel) | Cancel an owned active peer-copy job, remove incomplete .part files, and release all peer SFTP sessions (out-of-band, sender-owned). | `safe` | exit 11, not running | 10000 ms |
| [`disk list`](#share-manager-disk-list) | Say whether shared FileDO .fdd disks can be served on this PC, why not, and list them. | `reads-user-data` | exit 11, not running | 10000 ms |
| [`schedule list`](#share-manager-schedule-list) | List the scheduled file operations with their next run and their last result; with no manager running the program reads the operations, answers and exits, starting no scheduler. | `reads-user-data` | answers by itself, starts no window | 5000 ms |
| [`exchange status`](#share-manager-exchange-status) | Say what the exchange client last knew about its server; no network call is made. With no manager running the program reads whether an account is set up, answers (state stopped, no request waiting) and exits. | `safe` | answers by itself, starts no window | 5000 ms |
| [`exchange devices`](#share-manager-exchange-devices) | List the devices of this PC's exchange account from what the running manager already knows, with no extra network call; reports when the control stream is down. | `reads-user-data` | exit 11, not running | 5000 ms |
| [`exchange sign-in`](#share-manager-exchange-sign-in) | Sign this device in to an exchange account, or register a new account when the connection string carries an invitation or --invitation-word-file is given. The server's certificate is checked before anything of the account is sent; the shared folders are not published. | `leaves-machine` | starts the program | 60000 ms |
| [`exchange sign-out`](#share-manager-exchange-sign-out) | Sign this device out of its exchange account: the server forgets the device, this PC forgets the account. | `leaves-machine` | starts the program | 60000 ms |
| [`exchange device-remove`](#share-manager-exchange-device-remove) | Remove another device from this PC's exchange account and, when inside a personal access circle, rotate the circle secret to epoch + 1. Naming this device is refused (use exchange sign-out); an ambiguous device name is refused without guessing. | `leaves-machine` | starts the program | 60000 ms |
| [`exchange password-change`](#share-manager-exchange-password-change) | Change the exchange account password over this device's live control stream. Password rules are checked before anything is sent; this PC stays signed in and the account's other devices must sign in again. | `leaves-machine` | starts the program | 60000 ms |
| [`exchange account-delete`](#share-manager-exchange-account-delete) | Permanently delete the exchange account this PC is signed in to and disconnect all its devices. Nothing is cleared locally unless the server confirmed the deletion; local files stay. | `leaves-machine` | starts the program | 60000 ms |
| [`exchange pairing-code`](#share-manager-exchange-pairing-code) | Request a one-time pairing code for another device and write it to the file named by --out only; the code never appears in returned data, logs or screen text. Pass that file to exchange sign-in --code --secret-file on the other device. | `leaves-machine` | starts the program | 60000 ms |
| [`exchange link`](#share-manager-exchange-link) | Create a one-time 600 s personal-access link file (--out) or link this device into a circle from a link file (--from). The link secret never appears in output, data, events or logs. | `leaves-machine` | starts the program | 60000 ms |
| [`exchange mode`](#share-manager-exchange-mode) | Switch this program's local target access mode between personal and strict. Widening to personal requires --yes; switching to strict restores preserved per-command grants. | `leaves-machine` | starts the program | 30000 ms |
| [`file send`](#share-manager-file-send) | Send one or more local files directly and end-to-end sealed to a named device of this exchange account, without touching any shared folder or the clipboard. | `leaves-machine` | exit 11, not running | 60000 ms |
| [`file queue`](#share-manager-file-queue) | List outgoing targeted file transfers sent by this device (stored by default, or all stages with --all). | `reads-user-data` | exit 11, not running | 15000 ms |
| [`file cancel`](#share-manager-file-cancel) | Cancel a queued outgoing file transfer and erase its sealed payload from the exchange server. | `leaves-machine` | exit 11, not running | 15000 ms |
| [`file received-folder`](#share-manager-file-received-folder) | Name the folder received files land in: the one chosen on the Clipboard page, else the Downloads folder; with no manager running the program reads the setting, answers and exits. | `reads-user-data` | answers by itself, starts no window | 5000 ms |
| [`exchange ask`](#share-manager-exchange-ask) | Put a short question with two to four answers on other devices of this exchange account and return the answer pressed there. The device shows a notice with the answers as buttons; with several devices the first answer counts and the question leaves the others. The question travels end-to-end sealed. For yes, no or later only: never for what cannot be undone, a password or a permission. | `leaves-machine` | exit 11, not running | 600000 ms |
| [`exchange ask-cancel`](#share-manager-exchange-ask-cancel) | Withdraw a question that exchange ask put on other devices: the notice disappears and the waiting exchange ask ends with withdrawn. With --device the withdrawal is also sent to those devices when this program no longer waits for the question. | `leaves-machine` | exit 11, not running | 60000 ms |
| [`setup allow-commands`](#share-manager-setup-allow-commands) | Turn the setting that admits commands of every class other than safe on or off, for both programs. The person sees on the screen that it was changed. | `safe` | starts the program | 30000 ms |
| [`setup listen`](#share-manager-setup-listen) | Turn on or off whether this program accepts commands from the person's other devices. The person sees on the screen that it was changed; a device still needs a grant. | `safe` | starts the program | 30000 ms |
| [`setup grant`](#share-manager-setup-grant) | Let one controller device of the exchange account or Google Drive ask this program for commands of one class or one verb. One class or one verb in one call; the person sees on the screen what was granted. | `safe` | starts the program | 30000 ms |
| [`setup revoke`](#share-manager-setup-revoke) | Take every grant of one device back at once. | `safe` | starts the program | 30000 ms |
| [`setup ticket-receive`](#share-manager-setup-ticket-receive) | Turn receiving sealed tickets from the person's phone on with an inbox folder, or off again. The person sees on the screen that it was changed; the device declares or withdraws the ticket-inbox role when connected. | `safe` | starts the program | 30000 ms |
| [`setup server-features`](#share-manager-setup-server-features) | Turn the sharing server features on or off. Windows asks for administrator confirmation; turning off stops sharing. The person sees on the screen that it was changed. | `safe` | starts the program | 30000 ms |
| [`setup lan-only`](#share-manager-setup-lan-only) | Turn 'Local network only (no internet access)' on or off. The person sees on the screen that it was changed. | `safe` | starts the program | 30000 ms |
| [`setup lan-viewers`](#share-manager-setup-lan-viewers) | Turn 'Allow viewers on my network' of the live broadcast on or off, with the port viewers connect to. The person sees on the screen that it was changed. | `safe` | starts the program | 30000 ms |
| [`setup status`](#share-manager-setup-status) | Say how the switches, server features and ticket receiving stand and which controller devices of the exchange account or Google Drive hold which grants. | `reads-user-data` | exit 11, not running | 5000 ms |
| [`schedule add`](#share-manager-schedule-add) | Create or update a scheduled backup operation without opening a window. | `writes-user-data` | starts the program | 30000 ms |
| [`schedule remove`](#share-manager-schedule-remove) | Delete a scheduled operation definition without touching any backup files. | `writes-user-data` | starts the program | 30000 ms |
| [`schedule run`](#share-manager-schedule-run) | Queue one scheduled operation or all enabled operations for immediate execution on the single lane; with --wait, wait for completion and exit with its outcome. | `writes-user-data` | starts the program | 600000 ms |
| [`schedule history`](#share-manager-schedule-history) | Print the scheduled operations journal; with no manager running the program reads the journal, answers and exits. | `reads-user-data` | answers by itself, starts no window | 5000 ms |
| [`schedule remote-places`](#share-manager-schedule-remote-places) | Ask another device of the exchange account which directory places it offers for scheduled operations. | `reads-user-data` | exit 11, not running | 100000 ms |
| [`schedule remote-list`](#share-manager-schedule-remote-list) | List scheduled operations configured on another device of this exchange account. | `reads-user-data` | exit 11, not running | 100000 ms |
| [`schedule remote-save`](#share-manager-schedule-remote-save) | Create or update a scheduled operation on another device of this exchange account. | `leaves-machine` | exit 11, not running | 100000 ms |
| [`schedule remote-delete`](#share-manager-schedule-remote-delete) | Delete a scheduled operation on another device of this exchange account. | `leaves-machine` | exit 11, not running | 100000 ms |
| [`schedule remote-run`](#share-manager-schedule-remote-run) | Ask another device of this exchange account to run one of its scheduled operations now. | `leaves-machine` | exit 11, not running | 100000 ms |
| [`schedule remote-history`](#share-manager-schedule-remote-history) | Read the run history of a scheduled operation on another device of this exchange account. | `reads-user-data` | exit 11, not running | 100000 ms |
| [`antivirus status`](#share-manager-antivirus-status) | Say whether this program's own files are in the Microsoft Defender exclusions. Windows shows the list to administrators only, so any other caller gets the state unknown. | `safe` | answers by itself, starts no window | 200000 ms |
| [`antivirus add`](#share-manager-antivirus-add) | Add this program's own files, never a path the caller names, to the Microsoft Defender exclusions. Needs an elevated caller; never raises an elevation prompt. | `writes-user-data` | answers by itself, starts no window | 200000 ms |
| [`antivirus remove`](#share-manager-antivirus-remove) | Remove this program's own files and installation folder from the Microsoft Defender exclusions. Needs an elevated caller; never raises an elevation prompt. | `writes-user-data` | answers by itself, starts no window | 200000 ms |
| [`device status`](#share-manager-device-status) | Report the state of this device: power, screen, volume and lock. | `safe` | exit 11, not running | 5000 ms |
| [`device volume-get`](#share-manager-device-volume-get) | Say the device's master volume. | `safe` | exit 11, not running | 5000 ms |
| [`device volume-set`](#share-manager-device-volume-set) | Set the device's master volume, change it by a delta, or mute it. | `safe` | exit 11, not running | 5000 ms |
| [`device media-control`](#share-manager-device-media-control) | Control media playback: play or pause, next, previous, stop. | `safe` | exit 11, not running | 5000 ms |
| [`device lock`](#share-manager-device-lock) | Lock this device after a countdown of 15 seconds. | `device-power` | exit 11, not running | 30000 ms |
| [`device screen-off`](#share-manager-device-screen-off) | Turn the device's screens off after a countdown of 15 seconds. | `device-power` | exit 11, not running | 30000 ms |
| [`device keep-awake`](#share-manager-device-keep-awake) | Keep the device awake while this program runs, or let it sleep again. | `safe` | exit 11, not running | 5000 ms |
| [`device brightness-set`](#share-manager-device-brightness-set) | Set the screens' brightness over DDC-CI, where a screen answers it. | `safe` | exit 11, not running | 10000 ms |
| [`device notify`](#share-manager-device-notify) | Show a notification on this device, in this program's own news surface. | `safe` | exit 11, not running | 10000 ms |
| [`device ring`](#share-manager-device-ring) | Play a chime on this device to find it. | `safe` | exit 11, not running | 5000 ms |
| [`device screenshot`](#share-manager-device-screenshot) | Capture the whole screen of this device once and save it as one PNG into the received-files folder. | `reads-user-data` | exit 11, not running | 10000 ms |
| [`device sleep`](#share-manager-device-sleep) | Put this device to sleep. | `device-power` | exit 11, not running | 600000 ms |
| [`device hibernate`](#share-manager-device-hibernate) | Hibernate this device. | `device-power` | exit 11, not running | 600000 ms |
| [`device power-cancel`](#share-manager-device-power-cancel) | Cancel a pending power action on this device (REMOTE-CONTROL rule 22). | `safe` | exit 11, not running | 5000 ms |
| [`device restart`](#share-manager-device-restart) | Restart this device, closing nothing by force. | `device-power` | exit 11, not running | 600000 ms |
| [`device shutdown`](#share-manager-device-shutdown) | Shut this device down, closing nothing by force. | `device-power` | exit 11, not running | 600000 ms |
| [`device exec`](#share-manager-device-exec) | Run one command in the Windows terminal (cmd.exe) as this program's own user, never elevated, and answer with its exit code and its output. | `runs-code` | exit 11, not running | 600000 ms |

### Exit codes

| Code | Meaning |
| --- | --- |
| 0 | done |
| 1 | the command ran and the operation failed |
| 2 | not proven: no answer inside the bound, or the running copy is older and must be restarted |
| 10 | usage: unknown command, unknown option, bad value, request too large |
| 11 | not ready: nothing running, or busy with an open window |
| 12 | permission: the setting below is off, or the running copy is elevated and the caller is not |
| 13 | resources: too large, or no room |
| 15 | network: the server did not answer |
| 16 | stopped by the person |

### Risk classes and the setting

A `safe` command is always accepted. A command of any other class (`reads-user-data`, `writes-user-data`, `leaves-machine`) is refused with exit 12 while the setting **Allow commands from other programs** (the viewer's Settings window, Files, Keys and associations; the Share Manager reads the same value) is off. It is off until the person turns it on, there or with the Share Manager's command `setup allow-commands on --yes` typed on this computer; no other device can change it. A command marked `forward: never` runs in the started process with the caller's own rights and reaches nothing a running copy holds, so this setting does not hold it (contract `APP-COMMANDS` item C.4).

### Remote commands

A command marked **Remote** may also be asked from another device of the same exchange account, but only while the person has turned on listening in this program's own window, and only by a device the person ticked there (contract `REMOTE-CONTROL`). `confirm: grant` lets the grants and the consent chosen there decide; `confirm: device` asks the person on this machine for every request. The setting above never applies to a remote request, and no remote request changes it. A remote request names the command and one member of `args` per option; the options `--json` and `--result` belong to a console and a file, so a remote request has neither, and the remote answer to `commands` lists only the Remote commands.

<a id="share-manager-commands"></a>

### commands

List the commands this program accepts.

```
commands [--json] [--lang <tag>]
```

- Risk: `safe`; with nothing running: answers by itself, starts no window; forward: `never` (runs in the started process); answer: `done` within 5000 ms; idempotent: yes; since 1.0.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.4.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the manifest (docs/cli-commands.share-manager.json) instead of the readable list |
| `--lang` | string | no | language tag (such as en, ru, uk) for localized remote command and argument titles; falls back to English |

| Exit | Meaning |
| --- | --- |
| 0 | printed |
| 10 | unknown option |

```powershell
Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'commands --json' -RedirectStandardOutput C:\temp\fms-sm-commands.json -Wait
```

Expect: exit 0 and the file equals docs/cli-commands.share-manager.json.

<a id="share-manager-version"></a>

### version

Print the version of this program.

```
version [--json]
```

- Risk: `safe`; with nothing running: answers by itself, starts no window; forward: `never` (runs in the started process); answer: `done` within 5000 ms; idempotent: yes; since 1.0.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.4.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the response line instead of a sentence |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `version` | string | the program version |
| `cliVersion` | string | the version of the command set this manifest describes |

| Exit | Meaning |
| --- | --- |
| 0 | printed |
| 10 | unknown option |

```bat
start /wait FastMediaSorterCompanion.exe version
```

Expect: exit 0 and the version on the console.

<a id="share-manager-status"></a>

### status

Report whether the Share Manager is running and ready for commands.

```
status [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: exit 11, not running; answer: `done` within 2000 ms; idempotent: yes; since 1.0.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.4.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `version` | string | the running program's version |
| `pid` | int | its process id |
| `exe` | string | its file name |
| `ready` | bool | true when no question or dialog blocks commands |
| `acceptsRestrictedCommands` | bool | whether the setting admits commands of a class other than safe |
| `workerAvailable` | bool | whether the sharing worker payload is installed |
| `sharing` | bool | whether sharing is switched on now |
| `listening` | bool | whether this program listens to commands from the person's other devices (REMOTE-CONTROL rule 8) |
| `lastStartErrorKind` | string | why sharing did not start: in-use, excluded-range (a port range Windows reserves) or other; empty while it runs, when nothing failed or when the sharing worker did not answer |
| `lastStartErrorPort` | int | the port the failed start was to listen on; 0 when lastStartErrorKind is empty |

| Exit | Meaning |
| --- | --- |
| 0 | running and ready |
| 11 | not running, or busy |

```powershell
(Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'status' -Wait -PassThru).ExitCode
```

Expect: 0 while the manager runs and is ready, 11 otherwise.

<a id="share-manager-show"></a>

### show

Bring the Share Manager window forward, on the page named by --page when one is given, starting the program when it is not running. A start with no arguments is this verb: it opens the window on a cold start and brings it forward when already running.

```
show [--page <page>]
```

- Risk: `safe`; with nothing running: starts the program; answer: `done` within 30000 ms; idempotent: yes; since 1.0.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.4.
- Also reached by: (no arguments), `--show`, `/show`, `::fms-show-window::`.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--page` | enum | no | the page to open: a page of the main window, of the scheduled operations window, of the exchange server window or of a standalone window (external-control, offered-screen); a jump id opens the window it points to |

| Exit | Meaning |
| --- | --- |
| 0 | the window is forward, on the page asked for |
| 1 | the program could not be started |
| 2 | not proven: the program this command started was not ready in time and is left running, or the running copy is older and must be restarted |
| 10 | --page names no page of this program |
| 11 | busy: a question or a dialog is open in the running program, or the page asked for is not available here (reason target-missing) |

```bat
start /wait FastMediaSorterCompanion.exe show
```

Expect: exit 0 and the window in front.

```bat
start /wait FastMediaSorterCompanion.exe show --page scheduled
```

Expect: exit 0 and the scheduled operations window in front.

<a id="share-manager-quit"></a>

### quit

Close the running Share Manager at once, without the question the tray menu Exit asks while a broadcast, a scheduled operation or a clipboard operation runs. Shared folders stay open unless --stop-sharing is given; the answer states whether folders stayed open.

```
quit [--stop-sharing] [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: answers by itself, starts no window; answer: `done` within 10000 ms; idempotent: yes; since 1.0.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.4.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--stop-sharing` | bool | no | stop sharing folders before exiting so both the local share and the exchange account list show them closed |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `foldersOpen` | bool | true when shared folders remain open on the local network after the Share Manager exits |
| `sharingStopped` | bool | true when --stop-sharing stopped an active share before exiting |

| Exit | Meaning |
| --- | --- |
| 0 | closed, or was not running |
| 11 | busy: a question or a dialog is open in the running program |

```bat
start /wait FastMediaSorterCompanion.exe quit
```

Expect: exit 0 and no Share Manager process is left.

```bat
start /wait FastMediaSorterCompanion.exe quit --stop-sharing
```

Expect: exit 0, sharing stopped and no Share Manager process is left.

<a id="share-manager-start"></a>

### start

Make sure the Share Manager is running and apply its startup option as a plain launch does; with --silent it shows no window and no hint, as the logon autostart does.

```
start [--silent] [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: starts the program; answer: `done` within 30000 ms; idempotent: yes; since 1.0.
- Also reached by: `--tray`, `/tray`, `::fms-plain-start::`.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--silent` | bool | no | show nothing: no window, no tray hint; the shipped --tray spelling means this |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Exit | Meaning |
| --- | --- |
| 0 | running |
| 1 | the program could not be started |
| 2 | not proven: the program this command started was not ready in time and is left running, or the running copy is older and must be restarted |
| 11 | busy: a question or a dialog is open in the running program |

```bat
start /wait FastMediaSorterCompanion.exe start --silent
```

Expect: exit 0; the tray icon is up and no window is shown.

<a id="share-manager-share-add"></a>

### share add

Propose a folder to share; the person answers the proposal in the manager before anything is shared.

```
share add <folder> [--json] [--result <path>]
```

- Risk: `leaves-machine`; with nothing running: starts the program; answer: `accepted` within 30000 ms; idempotent: yes; since 1.0.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `device`; since 1.11.
- Also reached by: `<folder>`.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `<folder>` | path | yes | a folder by drive letter or UNC path, no .. segment and no wildcard |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `proposal` | string | queued, duplicate, already-shared or full: what became of the proposal |
| `folder` | string | canonical path of the shared folder when shared directly from a remote request |
| `shared` | bool | true when the folder is shared after a remote request |
| `writable` | bool | true when remote devices may modify files in the shared folder |
| `published` | bool | true when the folder is published to the exchange account |
| `visibility` | string | resulting visibility: published, local-only or publish-pending |

| Exit | Meaning |
| --- | --- |
| 0 | proposed (queued, duplicate or already shared) |
| 1 | the program could not be started |
| 2 | not proven: the program may still be working |
| 10 | not an acceptable folder spelling or a protected system/profile root folder |
| 11 | thirty-two proposals are already waiting, or a question is open |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |

```powershell
Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'share add D:\Photos --result C:\temp\p.json' -Wait -PassThru
```

Expect: exit 0 and C:\temp\p.json holds the proposal verdict.

<a id="share-manager-share-remove"></a>

### share remove

Stop sharing a folder and remove it from the Share Manager's list; files on disk are not touched.

```
share remove <target> [--json] [--result <path>]
```

- Risk: `leaves-machine`; with nothing running: starts the program; answer: `done` within 30000 ms; idempotent: yes; since 1.11.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `device`; since 1.11.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `<target>` | string | yes | shared folder name or full path |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `folder` | string | the shared folder path that was removed |
| `removed` | bool | true when removed from the shared list |

| Exit | Meaning |
| --- | --- |
| 0 | removed from the shared list |
| 1 | removal failed or the program could not be started |
| 2 | not proven: the program may still be working |
| 10 | missing target or ambiguous folder name |
| 11 | no shared folder matches, or busy with an open window |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |

```bat
start /wait FastMediaSorterCompanion.exe share remove Photos
```

Expect: exit 0 and the folder is no longer shared.

<a id="share-manager-resource-add"></a>

### resource add

Open the guided flow that adds a resource, with the camera QR scan when --camera is given.

```
resource add [--camera]
```

- Risk: `safe`; with nothing running: starts the program; answer: `done` within 30000 ms; idempotent: yes; since 1.0.
- Also reached by: `--add-resource`, `/add-resource`, `::fms-add-resource::`, `--add-resource-camera`, `/add-resource-camera`, `::fms-add-resource-camera::`.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--camera` | bool | no | start with the camera QR scan; the shipped add-resource-camera spellings mean this |

| Exit | Meaning |
| --- | --- |
| 0 | the flow window is shown |
| 1 | the program could not be started |
| 2 | not proven: the program may still be working |
| 11 | busy: a question or a dialog is open in the running program |

```bat
start /wait FastMediaSorterCompanion.exe resource add --camera
```

Expect: exit 0 and the camera scan on screen.

<a id="share-manager-schedule-open"></a>

### schedule open

Open the Scheduled file operations window; a folder pre-fills the source of a new operation that the person still has to save.

```
schedule open [--folder <path>]
```

- Risk: `safe`; with nothing running: starts the program; answer: `done` within 30000 ms; idempotent: yes; since 1.0.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.7.
- Also reached by: `::fms-schedule::`, `::fms-schedule::<folder>`.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--folder` | path | no | the pre-filled source folder |

| Exit | Meaning |
| --- | --- |
| 0 | the window is shown |
| 1 | the program could not be started |
| 2 | not proven: the program may still be working |
| 10 | not an acceptable folder spelling |
| 11 | busy: a question or a dialog is open in the running program |

```bat
start /wait FastMediaSorterCompanion.exe schedule open --folder D:\Photos
```

Expect: exit 0 and the window open with D:\Photos as the source.

<a id="share-manager-broadcast-open"></a>

### broadcast open

Open the broadcasts page of the Share Manager; with --path the create dialog opens with the path preselected.

```
broadcast open [--path <path>]
```

- Risk: `safe`; with nothing running: starts the program; answer: `done` within 30000 ms; idempotent: yes; since 1.0.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.4.
- Also reached by: `::fms-broadcast::<path>`.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--path` | path | no | a drive or UNC path the window preselects |

| Exit | Meaning |
| --- | --- |
| 0 | the window is shown |
| 1 | the program could not be started |
| 2 | not proven: the program may still be working |
| 10 | not an acceptable path spelling |
| 11 | busy: a question or a dialog is open in the running program |

```bat
start /wait FastMediaSorterCompanion.exe broadcast open --path D:\Music
```

Expect: exit 0 and the broadcast window open.

<a id="share-manager-broadcast-list"></a>

### broadcast list

List active HTTP broadcasts and any running live broadcast without secrets.

```
broadcast list [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: starts the program; answer: `done` within 30000 ms; idempotent: yes; since 1.11.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.11.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `broadcasts` | array | one object per active broadcast: id, source (http or live), kind, title, (for HTTP) mediaKind, itemCount, expiresAt and expired, and (for live) running, listeners and uploadBytesPerSecond; no token or host path |

| Exit | Meaning |
| --- | --- |
| 0 | answered |
| 1 | the sharing worker did not answer |
| 2 | not proven: the program may still be working |
| 10 | unknown option |

```powershell
Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'broadcast list --result C:\temp\bc.json' -Wait; (Get-Content C:\temp\bc.json -Raw | ConvertFrom-Json).broadcasts.Count
```

Expect: the number of active broadcasts.

<a id="share-manager-broadcast-stop"></a>

### broadcast stop

Stop an active HTTP broadcast or live broadcast by id.

```
broadcast stop <id> [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: starts the program; answer: `done` within 30000 ms; idempotent: yes; since 1.11.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.11.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `<id>` | string | yes | broadcast id as broadcast list returns it |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `id` | string | id of the stopped broadcast |
| `source` | string | http or live |
| `stopped` | bool | true when the broadcast was stopped |

| Exit | Meaning |
| --- | --- |
| 0 | stopped |
| 1 | stopping failed or the program could not be started |
| 2 | not proven: the program may still be working |
| 10 | missing id or unknown option |
| 11 | no active broadcast has this id, or busy with an open window |

```bat
start /wait FastMediaSorterCompanion.exe broadcast stop bc-123
```

Expect: exit 0 and the broadcast is stopped.

<a id="share-manager-clipboard-send"></a>

### clipboard send

Send the clipboard to the exchange server and say how it went.

```
clipboard send [--json] [--result <path>]
```

- Risk: `leaves-machine`; with nothing running: answers by itself, starts no window; answer: `done` within 120000 ms; idempotent: no; since 1.0.
- Also reached by: `--clipboard-send`, `/clipboard-send`, `::fms-clipboard-send::`.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `outcome` | string | a closed token for the result line: sent, empty, no-account, busy, too-large, no-room, no-answer, cancelled or failed |
| `bytes` | int | size sent |

| Exit | Meaning |
| --- | --- |
| 0 | sent |
| 1 | the operation failed or was cancelled |
| 2 | not proven: the running program may still be working |
| 11 | no exchange account, nothing to send, or another clipboard operation is under way |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |
| 13 | the clipboard is larger than the server accepts, or the server has no room |
| 15 | the server did not answer |

```powershell
(Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'clipboard send' -Wait -PassThru).ExitCode
```

Expect: 0 when the clipboard reached the server.

<a id="share-manager-clipboard-get"></a>

### clipboard get

Fetch the newest clipboard from the exchange server into the local clipboard and say how it went.

```
clipboard get [--json] [--result <path>]
```

- Risk: `writes-user-data`; with nothing running: answers by itself, starts no window; answer: `done` within 120000 ms; idempotent: yes; since 1.0.
- Also reached by: `--clipboard-get`, `/clipboard-get`, `::fms-clipboard-get::`.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `outcome` | string | a closed token for the result line: received, empty, no-account, busy, no-answer, cancelled or failed |
| `bytes` | int | size received |

| Exit | Meaning |
| --- | --- |
| 0 | received |
| 1 | the operation failed or was cancelled |
| 2 | not proven: the running program may still be working |
| 11 | no exchange account, nothing on the server, or another clipboard operation is under way |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |
| 15 | the server did not answer |

```powershell
(Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'clipboard get' -Wait -PassThru).ExitCode
```

Expect: 0 when the server clipboard is now the local one.

<a id="share-manager-share-list"></a>

### share list

List the folders the Share Manager shares and the state of each.

```
share list [--json] [--result <path>]
```

- Risk: `reads-user-data`; with nothing running: exit 11, not running; answer: `done` within 5000 ms; idempotent: yes; since 1.1.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.11.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `shares` | array | one object per shared folder: folder (the path), state (serving or stopped) and writable (true when the folder accepts uploads); no password, PIN, token or address of a peer |
| `lastStartErrorKind` | string | why sharing did not start: in-use, excluded-range (a port range Windows reserves) or other; empty while it runs or when nothing failed |
| `lastStartErrorPort` | int | the port the failed start was to listen on; 0 when lastStartErrorKind is empty |
| `lastStartError` | string | the sharing worker's own text of that failure; empty when lastStartErrorKind is empty |

| Exit | Meaning |
| --- | --- |
| 0 | answered |
| 1 | the sharing worker did not answer |
| 11 | not running |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |

```powershell
Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'share list --result C:\temp\shares.json' -Wait; (Get-Content C:\temp\shares.json -Raw | ConvertFrom-Json).shares.Count
```

Expect: the number of shared folders.

<a id="share-manager-share-peer-copy-start"></a>

### share peer-copy-start

Start a direct peer-to-peer SFTP copy job between two shared resources without relaying file bytes through the controller.

```
share peer-copy-start --job-id <id> --src-resource <id> --dst-resource <id> --items <name> [--direction pull|push] [--src-path <rel>] [--dst-path <rel>] [--collision rename] [--connect-timeout-seconds <3..30>]
```

- Risk: `writes-user-data`; with nothing running: exit 11, not running; answer: `accepted` within 35000 ms; idempotent: yes; since 1.37.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.37.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--job-id` | string | yes | caller-chosen job identifier (1..64 ASCII characters [A-Za-z0-9_-]) |
| `--direction` | enum | no | transfer direction: pull (default, destination pulls from source) or push (source pushes to destination) |
| `--src-resource` | string | yes | source sftp-share resourceId |
| `--src-path` | string | no | relative POSIX path inside src-resource (no leading slash, no .., no control characters) |
| `--dst-resource` | string | yes | destination sftp-share resourceId |
| `--dst-path` | string | no | relative POSIX path inside dst-resource (no leading slash, no .., no control characters) |
| `--items` | array | yes | Top-level file or folder names to copy. |
| `--collision` | enum | no | collision policy; only non-overwriting rename (name (2).ext) is accepted |
| `--connect-timeout-seconds` | int | no | direct SFTP connect and strict host-key verification budget in seconds (3..30) |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `jobId` | string | accepted job identifier |
| `state` | string | running |
| `direction` | string | pull or push |
| `transport` | string | direct |

| Exit | Meaning |
| --- | --- |
| 0 | admitted and started (status accepted) |
| 1 | direct probe or local path lookup failed (direct-unreachable, resource-not-found, source-not-found, disk-full, copy-failed) |
| 10 | invalid, duplicate, unknown or secret argument (bad-argument) |
| 11 | refused (busy, pin-required, protection-unsupported, host-key-mismatch, source-denied, destination-denied) |
| 12 | not permitted (listening off, missing grant, untrusted peer, or elevated host) |

```bat
{"v":1,"verb":"share peer-copy-start","args":{"job-id":"pc-1","direction":"pull","src-resource":"res-a","src-path":"Photos","dst-resource":"res-b","dst-path":"Inbox","items":["a.jpg"],"collision":"rename","connect-timeout-seconds":10}}
```

Expect: status accepted, exit 0, transport direct.

<a id="share-manager-share-peer-copy-status"></a>

### share peer-copy-status

Report progress, paginated verified completed items, and failures for an owned peer-copy job (out-of-band, sender-owned).

```
share peer-copy-status --job-id <id> [--item-offset <n>] [--item-limit <0..100>] [--failure-offset <n>] [--failure-limit <0..100>]
```

- Risk: `safe`; with nothing running: exit 11, not running; answer: `done` within 5000 ms; idempotent: yes; since 1.37.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.37.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--job-id` | string | yes | owned job identifier (1..64 ASCII characters [A-Za-z0-9_-]) |
| `--item-offset` | int | no | zero-based offset into completedItems[] |
| `--item-limit` | int | no | maximum completedItems[] entries to return (0..100) |
| `--failure-offset` | int | no | zero-based offset into failures[] |
| `--failure-limit` | int | no | maximum failures[] entries to return (0..100) |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `jobId` | string | job identifier |
| `state` | string | running, done, partial, failed or cancelled |
| `direction` | string | pull or push |
| `transport` | string | direct |
| `filesDone` | int | files completed and verified so far |
| `filesTotal` | int | total files discovered so far |
| `bytesDone` | int | bytes copied so far |
| `bytesTotal` | int | total bytes discovered so far |
| `currentFile` | string | file currently being transferred, or empty |
| `currentFiles` | array | one entry per file in transfer: {path, bytesDone, bytesTotal} |
| `completedCount` | int | total entries in completedItems[] |
| `failedCount` | int | total entries in failures[] |
| `completedItems` | array | paginated top-level item results: {name, targetName, files, bytes, verified} |
| `moreCompleted` | bool | true when additional completedItems[] entries remain |
| `failures` | array | paginated failure entries: {item, path, reason} |
| `moreFailures` | bool | true when additional failures[] entries remain |
| `reason` | string | terminal or top-level kebab-case reason token, or empty |
| `updatedAt` | string | RFC 3339 UTC timestamp of last progress update |
| `doneAt` | string | RFC 3339 UTC terminal timestamp, or empty while running |

| Exit | Meaning |
| --- | --- |
| 0 | status returned |
| 10 | invalid or unknown argument (bad-argument) |
| 11 | unknown or foreign job (not-found) |

```bat
{"v":1,"verb":"share peer-copy-status","args":{"job-id":"pc-1","item-offset":0,"item-limit":50}}
```

Expect: status done, exit 0, paginated completedItems[] and failures[].

<a id="share-manager-share-peer-copy-cancel"></a>

### share peer-copy-cancel

Cancel an owned active peer-copy job, remove incomplete .part files, and release all peer SFTP sessions (out-of-band, sender-owned).

```
share peer-copy-cancel --job-id <id>
```

- Risk: `safe`; with nothing running: exit 11, not running; answer: `done` within 10000 ms; idempotent: yes; since 1.37.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.37.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--job-id` | string | yes | owned job identifier (1..64 ASCII characters [A-Za-z0-9_-]) |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `jobId` | string | job identifier |
| `cancelled` | bool | true when an owned active job was cancelled; false for unknown, finished or foreign job |

| Exit | Meaning |
| --- | --- |
| 0 | answered with cancelled true or false |
| 10 | invalid or unknown argument (bad-argument) |
| 11 | not running |

```bat
{"v":1,"verb":"share peer-copy-cancel","args":{"job-id":"pc-1"}}
```

Expect: status done, exit 0, cancelled true or false.

<a id="share-manager-disk-list"></a>

### disk list

Say whether shared FileDO .fdd disks can be served on this PC, why not, and list them.

```
disk list [--json] [--result <path>]
```

- Risk: `reads-user-data`; with nothing running: exit 11, not running; answer: `done` within 10000 ms; idempotent: yes; since 1.30.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `available` | bool | true when the sharing worker can serve .fdd disks now |
| `reason` | string | why disk sharing is not available, as the sharing worker words it; empty when available |
| `disks` | array | one object per shared disk: path, name, state, holder, readOnly, autostart and error (empty when the disk has none); no password, PIN or key |

| Exit | Meaning |
| --- | --- |
| 0 | answered, disk sharing available or not |
| 1 | the sharing worker did not answer |
| 11 | not running |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |

```powershell
Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'disk list --result C:\temp\disks.json' -Wait; Get-Content C:\temp\disks.json -Raw | ConvertFrom-Json
```

Expect: an object with available, reason and a disks array.

<a id="share-manager-schedule-list"></a>

### schedule list

List the scheduled file operations with their next run and their last result; with no manager running the program reads the operations, answers and exits, starting no scheduler.

```
schedule list [--json] [--result <path>]
```

- Risk: `reads-user-data`; with nothing running: answers by itself, starts no window; answer: `done` within 5000 ms; idempotent: yes; since 1.1.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.11.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `operations` | array | one object per scheduled operation: id (a GUID), name, action (copy, move, delete, archive, fill-free-space, backup or unknown), source (source folder or resource label), destination (destination folder or resource label, empty string when the action has none), enabled (bool), startTime (daily anchor time in 24-hour HH:mm local wall clock), intervalMinutes (int, repeat interval in minutes), nextRun (ISO 8601 with the offset, or null while the operation is off or parked) and lastResult (none, ok, failed, refused, wall, cancelled, skipped or unknown); for backup operations, also retention (generations, keep-days or keep-days+keep-monthly), keep (int, when generations) or keepDays (int, when dated), keepMonthly (bool), skipLinks (bool), and excludeDirs/excludeFiles (string, semicolon-separated, when set); no file name, credential or error text |

| Exit | Meaning |
| --- | --- |
| 0 | answered |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |

```powershell
Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'schedule list --result C:\temp\ops.json' -Wait; Get-Content C:\temp\ops.json -Raw | ConvertFrom-Json
```

Expect: an object with an operations array.

<a id="share-manager-exchange-status"></a>

### exchange status

Say what the exchange client last knew about its server; no network call is made. With no manager running the program reads whether an account is set up, answers (state stopped, no request waiting) and exits.

```
exchange status [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: answers by itself, starts no window; answer: `done` within 5000 ms; idempotent: yes; since 1.1.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.11.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `accountConfigured` | bool | whether an exchange account is set up on this PC |
| `state` | string | the last known state of the connection: not-configured, connecting, online, reconnecting, sign-in-again, pin-mismatch, update-needed, defect or stopped; no account name, device id, key, token or certificate fingerprint |
| `pendingRequests` | int | how many requests of other programs to share a folder wait for the person's answer in the manager |
| `connected` | bool | true while a live exchange server control stream is open (welcome received), else false (REMOTE-CONTROL 0.23 rule 29) |
| `server` | string | server endpoint as <host>:<port> (IPv6 in square brackets); when disconnected, the configured server it would connect to; empty when none |
| `since` | string | UTC ISO 8601 session start ending in Z; empty while disconnected or unknown |
| `functions` | string | comma-separated active function tokens without spaces (commands, share, broadcast, cast, clipboard, schedules); empty when none |

| Exit | Meaning |
| --- | --- |
| 0 | answered |

```powershell
Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'exchange status --result C:\temp\ex.json' -Wait; Get-Content C:\temp\ex.json -Raw | ConvertFrom-Json
```

Expect: an object with accountConfigured, state, pendingRequests, connected, server, since and functions.

<a id="share-manager-exchange-devices"></a>

### exchange devices

List the devices of this PC's exchange account from what the running manager already knows, with no extra network call; reports when the control stream is down.

```
exchange devices [--json] [--result <path>]
```

- Risk: `reads-user-data`; with nothing running: exit 11, not running; answer: `done` within 5000 ms; idempotent: yes; since 1.13.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `state` | string | the last known state of the connection: connecting, online, reconnecting, sign-in-again, pin-mismatch, update-needed, defect or stopped |
| `streamOnline` | bool | true when the control stream is online and the directory is current |
| `devices` | array | one object per device when online: deviceId, name, product, online (bool), lastSeen (ISO 8601 UTC or null), thisDevice (bool), linked (bool) and optional circleEpoch (int when linked); no key, token, secret, server or login |

| Exit | Meaning |
| --- | --- |
| 0 | answered |
| 10 | unknown option |
| 11 | not running, no exchange account is set up, or the exchange is not part of this installation |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |
| 15 | the control stream is down |

```powershell
Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'exchange devices --json' -Wait
```

Expect: the device list of this account as JSON.

<a id="share-manager-exchange-sign-in"></a>

### exchange sign-in

Sign this device in to an exchange account, or register a new account when the connection string carries an invitation or --invitation-word-file is given. The server's certificate is checked before anything of the account is sent; the shared folders are not published.

```
exchange sign-in (--server <host:port> | --connection-file <path>) [--login <name>] (--secret-file <path> | --secret-stdin) [--code | --invitation-word-file <path>] [--fingerprint <SHA256:..>] [--device-name <text>] [--autostart] [--replace] [--json] [--result <path>]
```

- Risk: `leaves-machine`; with nothing running: starts the program; answer: `done` within 60000 ms; idempotent: yes; since 1.9.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--server` | string | no | address of the exchange server, host:port; needs --login |
| `--connection-file` | path | no | a UTF-8 file with one connection string (FMSEXCH..), as the server or another device gives it; an invitation in it registers a new account |
| `--login` | string | no | account name; may be left out when the connection string carries it |
| `--secret-file` | path | no | a UTF-8 file with the password (the new account's password when registering) or, with --code, the one-time code; read once, never logged and never returned |
| `--secret-stdin` | bool | no | read the password or one-time code once from redirected standard input (UTF-8, single trailing LF/CRLF trimmed); mutually exclusive with --secret-file |
| `--code` | bool | no | the secret holds a one-time code shown on another device of the account, not the password |
| `--invitation-word-file` | path | no | a UTF-8 file with the shared invitation word to register a new account; cannot be combined with --code or a connection string that carries an invitation; read once, never logged and never returned |
| `--fingerprint` | string | no | the server certificate you expect, SHA256:.. as the server shows it; needed when the certificate is not one the system trusts and the connection string does not name it |
| `--device-name` | string | no | name of this device in the account; <computer> (FMS Share) when left out |
| `--autostart` | bool | no | start the Share Manager when the user signs in to Windows, so the device stays connected |
| `--replace` | bool | no | leave the account this device is signed in to now; without it a different server or login is refused |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

Exactly one of `--server`, `--connection-file` is given.

Exactly one of `--secret-file`, `--secret-stdin` is given.

| Returned | Kind | Meaning |
| --- | --- | --- |
| `outcome` | string | signed-in, registered, already (this device is already in that account, nothing was sent) or untrusted (refused: the certificate is not the one named, or none was named) |
| `fingerprint` | string | only with untrusted: the certificate the server presented, for the caller to compare and pass in --fingerprint |

| Exit | Meaning |
| --- | --- |
| 0 | signed in, registered, or already in that account |
| 1 | the server refused the sign-in, or the program could not be started |
| 2 | not proven: the program may still be working |
| 10 | invalid or missing option, untrusted-cert (certificate needs --fingerprint or does not match), or another account needs --replace |
| 11 | a named file cannot be read, a question or a dialog is open in the running program, or the exchange is not part of this installation |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |
| 15 | the server could not be reached |

```powershell
(Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'exchange sign-in --server media.example.org:443 --login anna --secret-file C:\temp\pass.txt --autostart' -Wait -PassThru).ExitCode
```

Expect: 0 when this device is in the account.

<a id="share-manager-exchange-sign-out"></a>

### exchange sign-out

Sign this device out of its exchange account: the server forgets the device, this PC forgets the account.

```
exchange sign-out --yes [--json] [--result <path>]
```

- Risk: `leaves-machine`; with nothing running: starts the program; answer: `done` within 60000 ms; idempotent: yes; since 1.9.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--yes` | bool | yes | consent: signing in again needs the password |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `outcome` | string | signed-out or none (no account was set up) |
| `serverTold` | bool | false when the server could not be told: the device stays in the account's list until another device removes it |

| Exit | Meaning |
| --- | --- |
| 0 | no account is set up on this PC any more |
| 1 | the program could not be started |
| 2 | not proven: the program may still be working |
| 10 | no --yes given |
| 11 | a question or a dialog is open in the running program, or the exchange is not part of this installation |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |

```powershell
(Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'exchange sign-out --yes' -Wait -PassThru).ExitCode
```

Expect: 0 when this PC holds no account.

<a id="share-manager-exchange-device-remove"></a>

### exchange device-remove

Remove another device from this PC's exchange account and, when inside a personal access circle, rotate the circle secret to epoch + 1. Naming this device is refused (use exchange sign-out); an ambiguous device name is refused without guessing.

```
exchange device-remove --device <name-or-id> --yes [--json] [--result <path>]
```

- Risk: `leaves-machine`; with nothing running: starts the program; answer: `done` within 60000 ms; idempotent: yes; since 1.13.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--device` | string | yes | name or device id of another device in this account, as exchange devices lists it |
| `--yes` | bool | yes | consent: the removed device loses access to the account until it signs in again |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `outcome` | string | device-removed |
| `deviceId` | string | id of the removed device |
| `name` | string | name of the removed device |
| `circleRotated` | bool | true when a personal access circle secret was rotated after revocation |
| `circleEpoch` | int | new circle epoch when circleRotated is true |

| Exit | Meaning |
| --- | --- |
| 0 | the device was removed from the account |
| 1 | the program could not be started |
| 2 | not proven: the program may still be working |
| 10 | invalid or missing option, no --yes given, this device was named, or the name matches more than one device |
| 11 | no exchange account is set up, the device was not found, a question or a dialog is open in the running program, or the exchange is not part of this installation |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |
| 15 | the control stream is down or the server did not accept the removal |

```powershell
(Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'exchange device-remove --device Phone-1 --yes' -Wait -PassThru).ExitCode
```

Expect: 0 when Phone-1 is removed from the account.

<a id="share-manager-exchange-password-change"></a>

### exchange password-change

Change the exchange account password over this device's live control stream. Password rules are checked before anything is sent; this PC stays signed in and the account's other devices must sign in again.

```
exchange password-change --secret-file <path> --new-secret-file <path> --yes [--json] [--result <path>]
```

- Risk: `leaves-machine`; with nothing running: starts the program; answer: `done` within 60000 ms; idempotent: no; since 1.13.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--secret-file` | path | yes | a UTF-8 file with the current password; read once, never logged and never returned |
| `--new-secret-file` | path | yes | a UTF-8 file with the new password; read once, never logged and never returned |
| `--yes` | bool | yes | consent: the account's other devices will be signed out and must sign in again |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `outcome` | string | password-changed |
| `otherDevicesSignInAgain` | bool | true: this PC stays signed in and the account's other devices must sign in again |

| Exit | Meaning |
| --- | --- |
| 0 | password changed; other devices must sign in again |
| 1 | the server refused the password change, or the program could not be started |
| 2 | not proven: the program may still be working |
| 10 | invalid or missing option, no --yes given, or the new password fails the password policy |
| 11 | a named secret file cannot be read, no exchange account is set up, a question or a dialog is open in the running program, or the exchange is not part of this installation |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |
| 15 | the control stream is down |

```powershell
(Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'exchange password-change --secret-file C:\temp\old.txt --new-secret-file C:\temp\new.txt --yes' -Wait -PassThru).ExitCode
```

Expect: 0 when the password changed.

<a id="share-manager-exchange-account-delete"></a>

### exchange account-delete

Permanently delete the exchange account this PC is signed in to and disconnect all its devices. Nothing is cleared locally unless the server confirmed the deletion; local files stay.

```
exchange account-delete --secret-file <path> --yes [--json] [--result <path>]
```

- Risk: `leaves-machine`; with nothing running: starts the program; answer: `done` within 60000 ms; idempotent: no; since 1.13.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--secret-file` | path | yes | a UTF-8 file with the account password; read once, never logged and never returned |
| `--yes` | bool | yes | consent: permanently delete the exchange account and disconnect all its devices |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `outcome` | string | account-deleted or cleanup-incomplete (deleted on the server, local cleanup unfinished) |
| `localCleared` | bool | true when all local account data was cleared after server confirmation |

| Exit | Meaning |
| --- | --- |
| 0 | the server confirmed account deletion and local account state is cleared |
| 1 | the server refused the deletion, local cleanup did not finish after server confirmation, or the program could not be started |
| 2 | not proven: the program may still be working |
| 10 | invalid or missing option, or no --yes given |
| 11 | the secret file cannot be read, no exchange account is set up, a question or a dialog is open in the running program, or the exchange is not part of this installation |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |
| 15 | the control stream is down or the server did not confirm deletion; nothing was cleared locally |

```powershell
(Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'exchange account-delete --secret-file C:\temp\pass.txt --yes' -Wait -PassThru).ExitCode
```

Expect: 0 when the account is deleted.

<a id="share-manager-exchange-pairing-code"></a>

### exchange pairing-code

Request a one-time pairing code for another device and write it to the file named by --out only; the code never appears in returned data, logs or screen text. Pass that file to exchange sign-in --code --secret-file on the other device.

```
exchange pairing-code --out <path> [--overwrite] [--json] [--result <path>]
```

- Risk: `leaves-machine`; with nothing running: starts the program; answer: `done` within 60000 ms; idempotent: no; since 1.13.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--out` | path | yes | file to write the one-time code to (UTF-8); its parent folder must already exist and an existing file is kept unless --overwrite is given |
| `--overwrite` | bool | no | replace the file named by --out when it already exists |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `outcome` | string | pairing-code-written |
| `expiresAt` | string | UTC expiry time as the server reported it; never carries the code |

| Exit | Meaning |
| --- | --- |
| 0 | one-time code written to --out |
| 1 | the server refused the request, writing --out failed, or the program could not be started |
| 2 | not proven: the program may still be working |
| 10 | invalid or missing --out |
| 11 | no exchange account is set up, the folder of --out does not exist, the file exists without --overwrite (reason exists), a question or a dialog is open in the running program, or the exchange is not part of this installation |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |
| 13 | no space on the target disk |
| 15 | the control stream is down or the server did not answer |

```powershell
(Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'exchange pairing-code --out C:\temp\code.txt' -Wait -PassThru).ExitCode
```

Expect: 0 and C:\temp\code.txt holds the one-time code.

<a id="share-manager-exchange-link"></a>

### exchange link

Create a one-time 600 s personal-access link file (--out) or link this device into a circle from a link file (--from). The link secret never appears in output, data, events or logs.

```
exchange link (--out <file> [--overwrite] | --from <file> [--device-name <text>]) [--json] [--result <path>]
```

- Risk: `leaves-machine`; with nothing running: starts the program; answer: `done` within 60000 ms; idempotent: no; since 1.31.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--out` | path | no | file to write a one-time FMSLINK1: link to (UTF-8, current-user-only ACL); parent folder must exist and an existing file is refused without --overwrite |
| `--overwrite` | bool | no | replace the file named by --out when it already exists |
| `--from` | path | no | UTF-8 .fmslink file (max 4096 bytes) holding one FMSLINK1: invitation to enroll and link this device in personal mode |
| `--device-name` | string | no | visible name of this device when linking with --from; <computer> (FMS Share) when left out |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

Exactly one of `--out`, `--from` is given.

| Returned | Kind | Meaning |
| --- | --- | --- |
| `outcome` | string | link-written or linked |
| `expiresAt` | string | with --out: UTC expiry time of the one-time link |
| `linkIdHash` | string | first 8 lower-case hex characters of SHA-256(UTF8(linkId)) |
| `mode` | string | with --from: target access mode set after linking (personal) |
| `circleEpoch` | int | with --from: committed circle epoch |

| Exit | Meaning |
| --- | --- |
| 0 | link file written or device linked into the circle |
| 1 | linking or writing failed, or the program could not be started |
| 2 | not proven: the program may still be working |
| 10 | invalid, missing or conflicting option, expired or malformed link file, or untrusted-cert |
| 11 | missing input file, missing parent folder of --out, existing file without --overwrite (reason exists), no account set up, busy, or exchange unavailable |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |
| 13 | no space on the target disk |
| 14 | could not read or write the link file |
| 15 | the exchange server could not be reached or does not offer circle |

```powershell
(Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'exchange link --out C:\temp\device.fmslink' -Wait -PassThru).ExitCode
```

Expect: 0 and C:\temp\device.fmslink holds the one-time link.

```powershell
(Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'exchange link --from C:\temp\device.fmslink --device-name PC-2' -Wait -PassThru).ExitCode
```

Expect: 0 when this device joined the circle in personal mode.

<a id="share-manager-exchange-mode"></a>

### exchange mode

Switch this program's local target access mode between personal and strict. Widening to personal requires --yes; switching to strict restores preserved per-command grants.

```
exchange mode personal --yes | strict [--yes] [--json] [--result <path>]
```

- Risk: `leaves-machine`; with nothing running: starts the program; answer: `done` within 30000 ms; idempotent: yes; since 1.31.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `<mode>` | enum | yes | target access mode: personal or strict |
| `--yes` | bool | no | consent: required when widening to personal mode |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `mode` | string | target access mode now (personal or strict) |
| `changed` | bool | true when the stored mode changed |

| Exit | Meaning |
| --- | --- |
| 0 | mode applied or already set |
| 1 | the mode could not be stored, or the program could not be started |
| 2 | not proven: the program may still be working |
| 10 | invalid mode or missing --yes when switching to personal |
| 11 | a question or a dialog is open in the running program |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |

```powershell
(Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'exchange mode personal --yes' -Wait -PassThru).ExitCode
```

Expect: 0 and local access mode is personal.

```powershell
(Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'exchange mode strict' -Wait -PassThru).ExitCode
```

Expect: 0 and local access mode is strict.

<a id="share-manager-file-send"></a>

### file send

Send one or more local files directly and end-to-end sealed to a named device of this exchange account, without touching any shared folder or the clipboard.

```
file send --device <name-or-id> --file <path> [--file <path>..] [--wait] [--timeout <seconds>] [--json] [--result <path>]
```

- Risk: `leaves-machine`; with nothing running: exit 11, not running; answer: `done` within 60000 ms; idempotent: no; since 1.22.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.26.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--device` | string | yes | target device ID or display name (case-insensitive exact match or unambiguous substring) |
| `--file` | path | yes | file on the sending machine (repeat --file for up to 100 files in one transfer; folders are refused; a request from another device names one file by its full path) |
| `--wait` | bool | no | wait until the receiving device downloads and acknowledges the transfer, or it is cancelled (local command line only) |
| `--timeout` | int | no | maximum wait time in seconds when --wait is given (1..86400; default 300; local command line only) |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `outcome` | string | stored, delivered, cancelled or timed-out |
| `transferId` | string | unique 22-character transfer identifier |
| `targetDeviceId` | string | resolved recipient device identifier |
| `targetDeviceName` | string | resolved recipient device display name |
| `fileCount` | int | number of files sealed into the transfer |
| `clearBytes` | int | total plaintext bytes across the sent files |
| `sealedBytes` | int | total sealed wire bytes stored on the server |
| `storedAt` | string | UTC RFC 3339 timestamp when the server accepted the transfer |

| Exit | Meaning |
| --- | --- |
| 0 | stored on the server (or delivered when --wait is given) |
| 1 | the server refused the transfer, the receiver is missing the file-inbox role or key, or the transfer was cancelled |
| 2 | not proven: the program may still be working |
| 10 | invalid or missing --device, --file or --timeout, or more than 100 files |
| 11 | not running, no exchange account, target device not found/ambiguous, or source file missing |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |
| 13 | transfer exceeds server size or account quota limits |
| 15 | the control stream is down, the server does not support file transfers, or the server did not answer |

```powershell
Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'file send --device Phone --file C:\temp\photo.jpg --wait --json' -Wait
```

Expect: seals and sends photo.jpg to Phone and waits for delivery.

<a id="share-manager-file-queue"></a>

### file queue

List outgoing targeted file transfers sent by this device (stored by default, or all stages with --all).

```
file queue [--all] [--json] [--result <path>]
```

- Risk: `reads-user-data`; with nothing running: exit 11, not running; answer: `done` within 15000 ms; idempotent: yes; since 1.22.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--all` | bool | no | include delivered and cancelled transfers alongside stored ones |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `transfers` | array | outgoing transfer entries: transferId, targetDeviceId, targetDeviceName, stage, sealedBytes, clearBytes, fileNames, storedAt, updatedAt, expiresAt |

| Exit | Meaning |
| --- | --- |
| 0 | answered |
| 1 | the server refused the request |
| 10 | unknown option |
| 11 | not running or no exchange account is set up |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |
| 15 | the control stream is down or the server does not support file transfers |

```powershell
Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'file queue --json' -Wait
```

Expect: lists pending outgoing transfers from this device.

<a id="share-manager-file-cancel"></a>

### file cancel

Cancel a queued outgoing file transfer and erase its sealed payload from the exchange server.

```
file cancel <transfer-id> [--json] [--result <path>]
```

- Risk: `leaves-machine`; with nothing running: exit 11, not running; answer: `done` within 15000 ms; idempotent: yes; since 1.22.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `<transfer-id>` | string | yes | 22-character transfer identifier reported by file send or file queue |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `outcome` | string | cancelled |
| `transferId` | string | cancelled transfer identifier |

| Exit | Meaning |
| --- | --- |
| 0 | cancelled on the server |
| 1 | not permitted or protocol failure |
| 10 | missing or invalid <transfer-id> |
| 11 | not running, no exchange account is set up, or transfer was not found |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |
| 15 | the control stream is down or the server does not support file transfers |

```powershell
(Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'file cancel AbCdEfGhIjKlMnOpQrStUv --json' -Wait -PassThru).ExitCode
```

Expect: 0 when the queued transfer was cancelled and erased.

<a id="share-manager-file-received-folder"></a>

### file received-folder

Name the folder received files land in: the one chosen on the Clipboard page, else the Downloads folder; with no manager running the program reads the setting, answers and exits.

```
file received-folder [--json] [--result <path>]
```

- Risk: `reads-user-data`; with nothing running: answers by itself, starts no window; answer: `done` within 5000 ms; idempotent: yes; since 1.27.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `folder` | string | absolute path of the received-files folder, the Downloads default included; the folder is not checked for existence |

| Exit | Meaning |
| --- | --- |
| 0 | answered |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |

```powershell
Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'file received-folder --result C:\temp\received.json' -Wait; (Get-Content C:\temp\received.json -Raw | ConvertFrom-Json).folder
```

Expect: the absolute folder.

<a id="share-manager-exchange-ask"></a>

### exchange ask

Put a short question with two to four answers on other devices of this exchange account and return the answer pressed there. The device shows a notice with the answers as buttons; with several devices the first answer counts and the question leaves the others. The question travels end-to-end sealed. For yes, no or later only: never for what cannot be undone, a password or a permission.

```
exchange ask --device <name-or-id> [--device <name-or-id>..] --question <text> --option <text> --option <text> [--option <text>..] [--timeout <seconds>] [--default <text>] [--question-id <id>] [--stop-file <path>] [--json] [--result <path>]
```

- Risk: `leaves-machine`; with nothing running: exit 11, not running; answer: `done` within 600000 ms; idempotent: no; since 1.25.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--device` | string | yes | a device of this account that takes commands, by device id or name (case-insensitive exact match or unambiguous part of the name); repeat for several devices |
| `--question` | string | yes | the question, 1 to 200 characters of plain text; never a secret |
| `--option` | string | yes | one answer shown as a button, 1 to 40 characters; give it two to four times, each answer different |
| `--timeout` | int | no | how long the question waits for an answer, in seconds (10..480; default 300) |
| `--default` | string | no | one of the answers, returned when nobody answers in time (outcome no-reply, defaulted true); the device records no reply |
| `--question-id` | string | no | 1 to 64 characters of A-Z, a-z, 0-9, _ and -, to withdraw the question with exchange ask-cancel; chosen by the program when left out |
| `--stop-file` | path | no | withdraw the question as soon as this file exists |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `outcome` | string | answered, no-reply (nobody answered in time), unreachable (no device could be reached), withdrawn or failed |
| `answer` | string | the answer pressed, or the --default answer when nobody answered; null otherwise |
| `index` | int | 0-based position of answer among the --option values; null when there is no answer |
| `defaulted` | bool | true when answer is the --default answer because nobody answered in time |
| `questionId` | string | the question id, for exchange ask-cancel |
| `deviceId` | string | id of the device that answered; empty when none did |
| `deviceName` | string | name of the device that answered; empty when none did |
| `devices` | array | one object per asked device: deviceId, name, product and outcome (answered, no-reply, withdrawn, unreachable or failed); no question text |

| Exit | Meaning |
| --- | --- |
| 0 | an answer was pressed, or nobody answered in time and --default was given |
| 1 | the answer of the device could not be read |
| 2 | nobody answered in time |
| 10 | invalid or missing option: a question or an answer out of bounds, fewer than two or more than four different answers, --default not among them, or --timeout out of range |
| 11 | not running, no exchange account, a device not found or ambiguous, or a question with this id is still waiting |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |
| 15 | none of the devices could be reached or takes questions |
| 16 | the question was withdrawn (exchange ask-cancel or the stop file) |

```powershell
Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'exchange ask --device Phone --question "Which view?" --option grid --option list --timeout 120 --json' -Wait
```

Expect: the answer pressed on Phone, as JSON.

<a id="share-manager-exchange-ask-cancel"></a>

### exchange ask-cancel

Withdraw a question that exchange ask put on other devices: the notice disappears and the waiting exchange ask ends with withdrawn. With --device the withdrawal is also sent to those devices when this program no longer waits for the question.

```
exchange ask-cancel --question-id <id> [--device <name-or-id>..] [--json] [--result <path>]
```

- Risk: `leaves-machine`; with nothing running: exit 11, not running; answer: `done` within 60000 ms; idempotent: yes; since 1.25.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--question-id` | string | yes | the question id exchange ask returned or was given |
| `--device` | string | no | a device to send the withdrawal to, by device id or name; repeat for several devices |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `outcome` | string | withdrawn or not-found (no waiting question with this id here or on the named devices) |
| `questionId` | string | the question id |
| `devices` | array | one object per named device: deviceId, name, product and cancelled (bool, true when the device withdrew the question) |

| Exit | Meaning |
| --- | --- |
| 0 | answered: the question was withdrawn, or there was none to withdraw |
| 10 | invalid or missing --question-id |
| 11 | not running, no exchange account, or a device not found or ambiguous |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |

```powershell
(Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'exchange ask-cancel --question-id build-42' -Wait -PassThru).ExitCode
```

Expect: 0 when the question build-42 is no longer waiting.

<a id="share-manager-setup-allow-commands"></a>

### setup allow-commands

Turn the setting that admits commands of every class other than safe on or off, for both programs. The person sees on the screen that it was changed.

```
setup allow-commands on --yes | off [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: starts the program; answer: `done` within 30000 ms; idempotent: yes; since 1.10.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `<state>` | enum | yes | the state to set |
| `--yes` | bool | no | consent: from now on other programs may ask this program to work with files, the clipboard and the network; needed with on |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `allowCommands` | bool | the setting now |
| `changed` | bool | false when it already stood as asked |

| Exit | Meaning |
| --- | --- |
| 0 | set, or already as asked |
| 1 | the change could not be saved, or the program could not be started |
| 2 | not proven: the program may still be working |
| 10 | no --yes given with on; also the answer inside a shell that device exec opened, where these commands do not exist |
| 11 | a question or a dialog is open in the running program |

```powershell
(Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'setup allow-commands on --yes' -Wait -PassThru).ExitCode
```

Expect: 0 and commands of every class are admitted.

<a id="share-manager-setup-listen"></a>

### setup listen

Turn on or off whether this program accepts commands from the person's other devices. The person sees on the screen that it was changed; a device still needs a grant.

```
setup listen on --yes | off [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: starts the program; answer: `done` within 30000 ms; idempotent: yes; since 1.10.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `<state>` | enum | yes | the state to set |
| `--yes` | bool | no | consent: devices of the exchange account that hold a grant may ask this program for commands; needed with on |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `listening` | bool | the switch now |
| `changed` | bool | false when it already stood as asked |

| Exit | Meaning |
| --- | --- |
| 0 | set, or already as asked |
| 1 | the change could not be saved, or the program could not be started |
| 2 | not proven: the program may still be working |
| 10 | no --yes given with on; also the answer inside a shell that device exec opened, where these commands do not exist |
| 11 | a question or a dialog is open in the running program |

```powershell
(Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'setup listen on --yes' -Wait -PassThru).ExitCode
```

Expect: 0 and this device accepts commands from the devices it granted.

<a id="share-manager-setup-grant"></a>

### setup grant

Let one controller device of the exchange account or Google Drive ask this program for commands of one class or one verb. One class or one verb in one call; the person sees on the screen what was granted.

```
setup grant <device-id> [--transport server|drive] (--class <class> | --verb <name>) --consent ask|always --yes [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: starts the program; answer: `done` within 30000 ms; idempotent: yes; since 1.10.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `<device-id>` | string | yes | the device's id in the exchange account or on Google Drive, as setup status names it |
| `--transport` | enum | no | which carrier to target when the same device id exists on both (server or drive); omitted applies to the matching carrier(s) |
| `--class` | enum | no | the one class of commands to grant; mutually exclusive with --verb, there is no value for all of them |
| `--verb` | enum | no | the one remote verb to grant; mutually exclusive with --class |
| `--consent` | enum | yes | ask: the person at this device answers every request; always: a request runs without a question (refused for confirm: device verbs) |
| `--yes` | bool | yes | consent to the grant |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

Exactly one of `--class`, `--verb` is given.

| Returned | Kind | Meaning |
| --- | --- | --- |
| `deviceId` | string | the device |
| `class` | string | the class granted (present when --class was given) |
| `verb` | string | the verb granted (present when --verb was given) |
| `consent` | string | ask or always |
| `transport` | string | server or drive (comma-separated when both carriers matched) |
| `changed` | bool | false when it already stood as asked |
| `elevated` | bool | whether this program runs with administrator rights; it then refuses every command of another device except commands, version and the device verbs without a terminal, whatever is granted |

| Exit | Meaning |
| --- | --- |
| 0 | set, or already as asked |
| 1 | the change could not be saved, or the program could not be started |
| 2 | not proven: the program may still be working |
| 10 | invalid or missing option, both or neither of --class and --verb, --consent always for a confirm: device verb, or no --yes given; also the answer inside a shell that device exec opened, where these commands do not exist |
| 11 | neither an exchange account nor Google Drive is connected for the requested carrier, no matching device with a trusted key was found, or a question or a dialog is open in the running program |

```powershell
(Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'setup grant dev_example --class safe --consent always --yes' -Wait -PassThru).ExitCode
```

Expect: 0 and the device may ask for safe commands; setup status names the device ids.

```powershell
(Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'setup grant dev_example --verb "share list" --consent always --yes' -Wait -PassThru).ExitCode
```

Expect: 0 and the device may ask for the single verb without affecting other commands.

<a id="share-manager-setup-revoke"></a>

### setup revoke

Take every grant of one device back at once.

```
setup revoke <device-id> [--transport server|drive] [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: starts the program; answer: `done` within 30000 ms; idempotent: yes; since 1.10.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `<device-id>` | string | yes | the device's id in the exchange account or on Google Drive, as setup status names it |
| `--transport` | enum | no | which carrier to target when the same device id exists on both (server or drive); omitted applies to the matching carrier(s) |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `deviceId` | string | the device |
| `changed` | bool | false when it already stood as asked |

| Exit | Meaning |
| --- | --- |
| 0 | set, or already as asked |
| 1 | the change could not be saved, or the program could not be started |
| 2 | not proven: the program may still be working |
| 10 | invalid or missing option; also the answer inside a shell that device exec opened, where these commands do not exist |
| 11 | a question or a dialog is open in the running program |

```powershell
(Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'setup revoke dev_example' -Wait -PassThru).ExitCode
```

Expect: 0 and the device holds no grant.

<a id="share-manager-setup-ticket-receive"></a>

### setup ticket-receive

Turn receiving sealed tickets from the person's phone on with an inbox folder, or off again. The person sees on the screen that it was changed; the device declares or withdraws the ticket-inbox role when connected.

```
setup ticket-receive on [--folder <path>] --yes | off [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: starts the program; answer: `done` within 30000 ms; idempotent: yes; since 1.14.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `<state>` | enum | yes | the state to set |
| `--folder` | path | no | existing inbox folder for incoming tickets; required with on when no folder is configured yet, not allowed with off |
| `--yes` | bool | no | consent: this computer will receive sealed tickets from the person's phone into the inbox folder; needed with on |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `enabled` | bool | whether receiving tickets from the phone is switched on now |
| `folderExists` | bool | whether the configured ticket inbox folder exists now |
| `roleDeclared` | bool | whether the last successful enrollment declared the ticket-inbox role to the server |
| `changed` | bool | false when it already stood as asked |

| Exit | Meaning |
| --- | --- |
| 0 | set, or already as asked |
| 1 | the change could not be saved, or the program could not be started |
| 2 | not proven: the program may still be working |
| 10 | no --yes given with on, missing or invalid --folder, or --folder given with off; also the answer inside a shell that device exec opened, where these commands do not exist |
| 11 | the inbox folder does not exist, or a question or a dialog is open in the running program |

```powershell
(Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'setup ticket-receive on --folder D:\Tickets\Inbox --yes' -Wait -PassThru).ExitCode
```

Expect: 0 and ticket receiving is on for D:\Tickets\Inbox.

```powershell
(Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'setup ticket-receive off' -Wait -PassThru).ExitCode
```

Expect: 0 and ticket receiving is off.

<a id="share-manager-setup-server-features"></a>

### setup server-features

Turn the sharing server features on or off. Windows asks for administrator confirmation; turning off stops sharing. The person sees on the screen that it was changed.

```
setup server-features on --yes | off [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: starts the program; answer: `done` within 30000 ms; idempotent: yes; since 1.29.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `<state>` | enum | yes | the state to set |
| `--yes` | bool | no | consent: open the Windows Firewall for the sharing server; needed with on |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `enabled` | bool | whether the server features are on now |
| `host` | string | who hosts the server: none, user or service |
| `changed` | bool | false when it already stood as asked |

| Exit | Meaning |
| --- | --- |
| 0 | set, or already as asked |
| 1 | the change could not be saved, or the program could not be started |
| 2 | not proven: the program may still be working |
| 10 | no --yes given with on; also the answer inside a shell that device exec opened, where these commands do not exist |
| 11 | a dialog is open, the sharing component is not installed, or the features cannot be turned off here (Windows service or Store package) |
| 16 | the administrator confirmation was declined |

```powershell
(Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'setup server-features on --yes' -Wait -PassThru).ExitCode
```

Expect: 0 and the server features are on.

<a id="share-manager-setup-lan-only"></a>

### setup lan-only

Turn 'Local network only (no internet access)' on or off. The person sees on the screen that it was changed.

```
setup lan-only on | off --yes [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: starts the program; answer: `done` within 30000 ms; idempotent: yes; since 1.29.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `<state>` | enum | yes | the state to set |
| `--yes` | bool | no | consent: allow access from the internet again; needed with off |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `lanOnly` | bool | the switch now |
| `changed` | bool | false when it already stood as asked |

| Exit | Meaning |
| --- | --- |
| 0 | set, or already as asked |
| 1 | the change could not be saved, or the program could not be started |
| 2 | not proven: the program may still be working |
| 10 | no --yes given with off; also the answer inside a shell that device exec opened, where these commands do not exist |
| 11 | a question or a dialog is open in the running program |

```powershell
(Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'setup lan-only on' -Wait -PassThru).ExitCode
```

Expect: 0 and shared folders are reachable from the local network only.

<a id="share-manager-setup-lan-viewers"></a>

### setup lan-viewers

Turn 'Allow viewers on my network' of the live broadcast on or off, with the port viewers connect to. The person sees on the screen that it was changed.

```
setup lan-viewers on [--port <number>] --yes | off [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: starts the program; answer: `done` within 30000 ms; idempotent: yes; since 1.29.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `<state>` | enum | yes | the state to set |
| `--port` | int | no | the port viewers connect to, 1024 to 65535; only with on, and not while a broadcast is on air |
| `--yes` | bool | no | consent: let devices of the local network watch this computer's video; needed with on |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `enabled` | bool | the switch now |
| `port` | int | the port now |
| `onAir` | bool | whether a broadcast is running |
| `changed` | bool | false when it already stood as asked |

| Exit | Meaning |
| --- | --- |
| 0 | set, or already as asked |
| 1 | the change could not be saved, or the program could not be started |
| 2 | not proven: the program may still be working |
| 10 | invalid --port, --port given with off, or no --yes given with on; also the answer inside a shell that device exec opened, where these commands do not exist |
| 11 | a dialog is open, or a broadcast is on air and --port asks for another port |

```powershell
(Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'setup lan-viewers on --port 8765 --yes' -Wait -PassThru).ExitCode
```

Expect: 0 and viewers on the local network are allowed.

<a id="share-manager-setup-status"></a>

### setup status

Say how the switches, server features and ticket receiving stand and which controller devices of the exchange account or Google Drive hold which grants.

```
setup status [--json] [--result <path>]
```

- Risk: `reads-user-data`; with nothing running: exit 11, not running; answer: `done` within 5000 ms; idempotent: yes; since 1.10.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `elevated` | bool | whether this program runs with administrator rights; it then refuses every command of another device except commands, version and the device verbs without a terminal, whatever is granted |
| `allowCommands` | bool | whether commands of a class other than safe are admitted |
| `listening` | bool | whether this program accepts commands from the person's other devices |
| `ticketReceive` | object | ticket receiver state: enabled (bool), folderExists (bool, whether the configured inbox folder exists now) and roleDeclared (bool, whether the ticket-inbox role is declared to the server); no folder path |
| `serverFeatures` | object | enabled (bool) and host (none, user or service) |
| `lanOnly` | bool | whether sharing is for the local network only |
| `lanViewers` | object | live broadcast viewers on the local network: enabled (bool), port (int) and onAir (bool) |
| `devices` | array | one object per device that can be granted or holds a grant: deviceId, name, product, online (bool), transport (server or drive), classes (an object: each class whose commands are not all no-access, with ask, always or mixed when its commands differ) and verbs (an object: each remote verb with no-access, ask or always); no key, server or login |

| Exit | Meaning |
| --- | --- |
| 0 | answered |
| 11 | not running |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |

```powershell
Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'setup status --result C:\temp\setup.json' -Wait; Get-Content C:\temp\setup.json -Raw | ConvertFrom-Json
```

Expect: an object with allowCommands, listening, ticketReceive and devices.

<a id="share-manager-schedule-add"></a>

### schedule add

Create or update a scheduled backup operation without opening a window.

```
schedule add --action backup --source <folder> --destination <folder> --daily <HH:mm> [--keep <1-999> | --keep-days <1-999> [--keep-monthly]] [--skip-links] [--exclude-dir <name>] [--exclude-file <glob>] [--name <text>] [--json] [--result <path>]
```

- Risk: `writes-user-data`; with nothing running: starts the program; answer: `done` within 30000 ms; idempotent: yes; since 1.2.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `device`; since 1.11.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--action` | enum | yes | operation action (backup) |
| `--source` | path | yes | absolute drive or UNC source folder |
| `--destination` | path | yes | absolute drive or UNC destination folder outside the source |
| `--daily` | string | yes | daily run time in 24-hour HH:mm form (local wall clock) |
| `--keep` | int | no | how many numbered generations to keep (1 to 999; cannot be combined with --keep-days) |
| `--keep-days` | int | no | keep dated backups for N days (1 to 999); cannot be combined with --keep |
| `--keep-monthly` | bool | no | keep the earliest backup of each calendar month indefinitely (requires --keep-days) |
| `--skip-links` | bool | no | skip junctions and symbolic links instead of refusing the backup |
| `--exclude-dir` | string | no | directory name or glob to exclude from the backup (repeatable or semicolon-separated; empty clears on update) |
| `--exclude-file` | string | no | file name glob to exclude from the backup (repeatable or semicolon-separated; empty clears on update) |
| `--name` | string | no | display name for the operation |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `id` | string | operation id (GUID) |
| `created` | bool | true when a new operation was created; false when an existing matching operation was updated |
| `nextRun` | string | next scheduled run (ISO 8601 with offset) |

| Exit | Meaning |
| --- | --- |
| 0 | saved |
| 1 | the program could not be started |
| 2 | not proven: the program may still be working |
| 10 | invalid option, refused definition or FileDO without the needed backup support |
| 11 | busy: a question or a dialog is open in the running program |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |

```powershell
Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'schedule add --action backup --source P:\MyProject --destination C:\GD\GIT --daily 13:00 --keep-days 7 --keep-monthly --result C:\temp\add.json' -Wait -PassThru
```

Expect: exit 0 and C:\temp\add.json holds the operation id.

<a id="share-manager-schedule-remove"></a>

### schedule remove

Delete a scheduled operation definition without touching any backup files.

```
schedule remove <id|name> [--json] [--result <path>]
```

- Risk: `writes-user-data`; with nothing running: starts the program; answer: `done` within 30000 ms; idempotent: no; since 1.2.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `device`; since 1.11.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `<target>` | string | yes | operation id or exact operation name |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `id` | string | id of the removed operation |
| `removed` | bool | true when the definition was deleted |

| Exit | Meaning |
| --- | --- |
| 0 | removed |
| 1 | the program could not be started |
| 2 | not proven: the program may still be working |
| 10 | unknown option or ambiguous operation name |
| 11 | operation not found, or busy with an open window |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |

```bat
start /wait FastMediaSorterCompanion.exe schedule remove "MyProject"
```

Expect: exit 0 and the operation definition is deleted while backup files remain.

<a id="share-manager-schedule-run"></a>

### schedule run

Queue one scheduled operation or all enabled operations for immediate execution on the single lane; with --wait, wait for completion and exit with its outcome.

```
schedule run (<id|name> | --all) [--wait] [--json] [--result <path>]
```

- Risk: `writes-user-data`; with nothing running: starts the program; answer: `accepted` within 600000 ms; idempotent: no; since 1.2.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.11.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `<target>` | string | no | operation id or exact operation name |
| `--all` | bool | no | queue every enabled operation not already in the lane |
| `--wait` | bool | no | wait for the queued run(s) to finish and return the run outcome |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

Exactly one of `<target>`, `--all` is given.

| Returned | Kind | Meaning |
| --- | --- | --- |
| `queued` | int | number of operations queued |
| `completed` | bool | true when --wait waited until every queued run finished |
| `succeeded` | int | runs that ended ok (when --wait) |
| `failed` | int | runs that did not end ok (when --wait) |
| `outcome` | string | queued, or the run outcome token (ok, failed, refused, wall, cancelled, skipped) |

| Exit | Meaning |
| --- | --- |
| 0 | queued, or every waited run finished ok |
| 1 | the waited run failed, or the program could not be started |
| 2 | not proven: the wait bound passed while the program or the run may still be working |
| 10 | missing target/--all, unknown option or ambiguous operation name |
| 11 | operation not found, paused, nothing to run, already running, busy or target unreachable |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |
| 13 | no space on the target disk |
| 15 | network or remote share failure |
| 16 | cancelled |

```powershell
(Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'schedule run --all --wait' -Wait -PassThru).ExitCode
```

Expect: 0 when every enabled operation finished without errors.

<a id="share-manager-schedule-history"></a>

### schedule history

Print the scheduled operations journal; with no manager running the program reads the journal, answers and exits.

```
schedule history [--operation <id|name>] [--last <n>] [--json] [--result <path>]
```

- Risk: `reads-user-data`; with nothing running: answers by itself, starts no window; answer: `done` within 5000 ms; idempotent: yes; since 1.2.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.11.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--operation` | string | no | filter by operation id or exact name |
| `--last` | int | no | maximum number of newest entries to return (1 to 500) |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `entries` | array | newest-first journal objects: time (ISO 8601 with offset), operationId, operation, kind (run or note), trigger, outcome, files (int), failed (int), bytes (int64), durationMs (int64), generation (int or null), retiredGeneration (int or null), retiredCount (int or null), keptCount (int or null), keepDays (int or null), monthlyKept (int or null), skippedLinks (int or null), detail and leftOut (array of code\|path: what an incomplete backup did not take) |

| Exit | Meaning |
| --- | --- |
| 0 | answered |
| 1 | reading failed or response exceeded 64 KiB (narrow with --last or use --result) |
| 10 | invalid --last value (must be 1 to 500) |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |

```powershell
Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'schedule history --last 20 --result C:\temp\hist.json' -Wait; Get-Content C:\temp\hist.json -Raw | ConvertFrom-Json
```

Expect: an object with an entries array.

<a id="share-manager-schedule-remote-places"></a>

### schedule remote-places

Ask another device of the exchange account which directory places it offers for scheduled operations.

```
schedule remote-places --device <name-or-id> [--request-id <id>] [--timeout <1-90>] [--json] [--result <path>]
```

- Risk: `reads-user-data`; with nothing running: exit 11, not running; answer: `done` within 100000 ms; idempotent: yes; since 1.24.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--device` | string | yes | target device id or display name in this exchange account |
| `--request-id` | string | no | optional 1..64-char [A-Za-z0-9_-] request identifier for idempotency checks |
| `--timeout` | int | no | wait timeout in seconds (1..90; default 90) |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `outcome` | string | ok or refused |
| `places` | array | offered places: deviceId, resourceId, name, readOnly |
| `truncated` | bool | true when the target shortened the list for the 64 KiB payload limit |

| Exit | Meaning |
| --- | --- |
| 0 | answered ok |
| 1 | the target or server refused the request |
| 2 | not proven: the target did not answer in time |
| 10 | invalid or missing option |
| 11 | not running, no exchange account, or target name ambiguous |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |
| 15 | the control stream is down, the server does not support remote schedules, or the device is unavailable |

```powershell
Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'schedule remote-places --device Phone --json' -Wait
```

Expect: lists the places Phone allows for schedules.

<a id="share-manager-schedule-remote-list"></a>

### schedule remote-list

List scheduled operations configured on another device of this exchange account.

```
schedule remote-list --device <name-or-id> [--request-id <id>] [--timeout <1-90>] [--json] [--result <path>]
```

- Risk: `reads-user-data`; with nothing running: exit 11, not running; answer: `done` within 100000 ms; idempotent: yes; since 1.24.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--device` | string | yes | target device id or display name in this exchange account |
| `--request-id` | string | no | optional 1..64-char [A-Za-z0-9_-] request identifier for idempotency checks |
| `--timeout` | int | no | wait timeout in seconds (1..90; default 90) |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `outcome` | string | ok or refused |
| `operations` | array | remote operations with operationId, definition and state; state.haltReason names why a halted one stopped, when the target knows it |
| `truncated` | bool | true when the target shortened the list |

| Exit | Meaning |
| --- | --- |
| 0 | answered ok |
| 1 | the target or server refused the request |
| 2 | not proven: the target did not answer in time |
| 10 | invalid or missing option |
| 11 | not running, no exchange account, or target name ambiguous |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |
| 15 | the control stream is down, the server does not support remote schedules, or the device is unavailable |

```powershell
Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'schedule remote-list --device Phone --json' -Wait
```

Expect: lists scheduled operations on Phone.

<a id="share-manager-schedule-remote-save"></a>

### schedule remote-save

Create or update a scheduled operation on another device of this exchange account.

```
schedule remote-save --device <name-or-id> [--operation-id <id>] (--definition-file <path> | --action <copy|move|delete|archive|backup> --source-resource <id> [--source-device <id>] [--source-path <rel>] [--dest-resource <id>] [--dest-device <id>] [--dest-path <rel>] --at <HH:mm> --interval <min>) [--name <text>] [--enabled true|false] [--conflict skip|overwrite|keep-both] [--verify-before-delete] [--file-types <list>] [--time-filter all|since-last-run|last-hour|last-day] [--name-mask <mask>] [--exclude-mask <mask>] [--include-hidden] [--keep <1-999>] [--request-id <id>] [--timeout <1-90>] [--json] [--result <path>]
```

- Risk: `leaves-machine`; with nothing running: exit 11, not running; answer: `done` within 100000 ms; idempotent: no; since 1.24.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--device` | string | yes | target device id or display name in this exchange account |
| `--operation-id` | string | no | existing operation id to update; omit to create |
| `--definition-file` | path | no | UTF-8 JSON file holding a raw item FS definition object; cannot be combined with --action |
| `--action` | enum | no | operation action (required when creating without --definition-file) |
| `--source-device` | string | no | source place deviceId (defaults to target device id) |
| `--source-resource` | string | no | source place resourceId from schedule remote-places |
| `--source-path` | string | no | relative folder inside the source place |
| `--dest-device` | string | no | destination place deviceId (defaults to target device id) |
| `--dest-resource` | string | no | destination place resourceId from schedule remote-places |
| `--dest-path` | string | no | relative folder inside the destination place |
| `--at` | string | no | daily time in 24-hour HH:mm on the target device's wall clock |
| `--interval` | int | no | repeat interval in minutes (15 or more) |
| `--name` | string | no | optional operation name (at most 80 characters) |
| `--enabled` | enum | no | whether the schedule is enabled (true or false) |
| `--conflict` | enum | no | conflict rule: skip, overwrite or keep-both |
| `--verify-before-delete` | bool | no | verify archive before deleting originals |
| `--file-types` | string | no | all, or comma-separated subset of images,audio,video,documents |
| `--time-filter` | enum | no | time filter: all, since-last-run, last-hour or last-day |
| `--name-mask` | string | no | semicolon-separated file name globs |
| `--exclude-mask` | string | no | semicolon-separated exclude file name globs |
| `--include-hidden` | bool | no | include hidden files |
| `--keep` | int | no | numbered backup copies to keep (1..999, for backup) |
| `--request-id` | string | no | optional 1..64-char [A-Za-z0-9_-] request identifier for idempotency checks |
| `--timeout` | int | no | wait timeout in seconds (1..90; default 90) |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `outcome` | string | ok or refused |
| `operationId` | string | saved remote operation id |
| `reason` | string | canonical refusal reason when outcome is refused |
| `member` | string | offending definition member path when provided by the target |

| Exit | Meaning |
| --- | --- |
| 0 | saved on the target device |
| 1 | the target or server refused the schedule |
| 2 | not proven: the target did not answer in time |
| 10 | invalid or missing option |
| 11 | not running, no exchange account, or target name ambiguous |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |
| 15 | the control stream is down, the server does not support remote schedules, or the device is unavailable |

```powershell
Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'schedule remote-save --device Phone --action copy --source-resource res1 --dest-resource res2 --at 02:00 --interval 1440 --json' -Wait
```

Expect: saves a plain daily copy on Phone after one prompt.

<a id="share-manager-schedule-remote-delete"></a>

### schedule remote-delete

Delete a scheduled operation on another device of this exchange account.

```
schedule remote-delete --device <name-or-id> --operation-id <id> [--request-id <id>] [--timeout <1-90>] [--json] [--result <path>]
```

- Risk: `leaves-machine`; with nothing running: exit 11, not running; answer: `done` within 100000 ms; idempotent: yes; since 1.24.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--device` | string | yes | target device id or display name in this exchange account |
| `--operation-id` | string | yes | remote operation id to delete |
| `--request-id` | string | no | optional 1..64-char [A-Za-z0-9_-] request identifier for idempotency checks |
| `--timeout` | int | no | wait timeout in seconds (1..90; default 90) |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `outcome` | string | ok or refused |
| `operationId` | string | deleted operation id |

| Exit | Meaning |
| --- | --- |
| 0 | deleted on the target device |
| 1 | the target or server refused the deletion |
| 2 | not proven: the target did not answer in time |
| 10 | invalid or missing option |
| 11 | not running, no exchange account, or target name ambiguous |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |
| 15 | the control stream is down, the server does not support remote schedules, or the device is unavailable |

```powershell
Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'schedule remote-delete --device Phone --operation-id 42 --json' -Wait
```

Expect: deletes operation 42 on Phone.

<a id="share-manager-schedule-remote-run"></a>

### schedule remote-run

Ask another device of this exchange account to run one of its scheduled operations now.

```
schedule remote-run --device <name-or-id> --operation-id <id> [--request-id <id>] [--timeout <1-90>] [--json] [--result <path>]
```

- Risk: `leaves-machine`; with nothing running: exit 11, not running; answer: `done` within 100000 ms; idempotent: no; since 1.24.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--device` | string | yes | target device id or display name in this exchange account |
| `--operation-id` | string | yes | remote operation id to start |
| `--request-id` | string | no | optional 1..64-char [A-Za-z0-9_-] request identifier for idempotency checks |
| `--timeout` | int | no | wait timeout in seconds (1..90; default 90) |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `outcome` | string | ok or refused |
| `started` | bool | true when started, false when already running |

| Exit | Meaning |
| --- | --- |
| 0 | run accepted by the target device |
| 1 | the target or server refused the run |
| 2 | not proven: the target did not answer in time |
| 10 | invalid or missing option |
| 11 | not running, no exchange account, or target name ambiguous |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |
| 15 | the control stream is down, the server does not support remote schedules, or the device is unavailable |

```powershell
Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'schedule remote-run --device Phone --operation-id 42 --json' -Wait
```

Expect: starts operation 42 on Phone.

<a id="share-manager-schedule-remote-history"></a>

### schedule remote-history

Read the run history of a scheduled operation on another device of this exchange account.

```
schedule remote-history --device <name-or-id> --operation-id <id> [--last <1-50>] [--request-id <id>] [--timeout <1-90>] [--json] [--result <path>]
```

- Risk: `reads-user-data`; with nothing running: exit 11, not running; answer: `done` within 100000 ms; idempotent: yes; since 1.24.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--device` | string | yes | target device id or display name in this exchange account |
| `--operation-id` | string | yes | remote operation id whose history is requested |
| `--last` | int | no | maximum number of newest runs (1..50; default 20) |
| `--request-id` | string | no | optional 1..64-char [A-Za-z0-9_-] request identifier for idempotency checks |
| `--timeout` | int | no | wait timeout in seconds (1..90; default 90) |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `outcome` | string | ok or refused |
| `runs` | array | newest-first run entries: startedAt, finishedAt, trigger, outcome, files, failed; reason names why a run did not end ok, when the target knows it |

| Exit | Meaning |
| --- | --- |
| 0 | answered ok |
| 1 | the target or server refused the request |
| 2 | not proven: the target did not answer in time |
| 10 | invalid or missing option |
| 11 | not running, no exchange account, or target name ambiguous |
| 12 | the setting that lets other programs ask this app to work with files, screen, clipboard or the network is off |
| 15 | the control stream is down, the server does not support remote schedules, or the device is unavailable |

```powershell
Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'schedule remote-history --device Phone --operation-id 42 --json' -Wait
```

Expect: lists recent runs of operation 42 on Phone.

<a id="share-manager-antivirus-status"></a>

### antivirus status

Say whether this program's own files are in the Microsoft Defender exclusions. Windows shows the list to administrators only, so any other caller gets the state unknown.

```
antivirus status [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: answers by itself, starts no window; forward: `never` (runs in the started process); answer: `done` within 200000 ms; idempotent: yes; since 1.36.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `state` | string | excluded, partial, not-excluded or unknown |
| `paths` | array | the path exclusions the answer is about |
| `processes` | array | the process exclusions the answer is about |

| Exit | Meaning |
| --- | --- |
| 0 | the state was answered |
| 1 | Defender's list could not be read |
| 10 | usage |
| 11 | Microsoft Defender Antivirus is not the active antivirus (reason target-missing) |

```powershell
Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'antivirus status' -Wait -PassThru
```

Expect: exit 0; state is excluded, partial, not-excluded or unknown.

<a id="share-manager-antivirus-add"></a>

### antivirus add

Add this program's own files, never a path the caller names, to the Microsoft Defender exclusions. Needs an elevated caller; never raises an elevation prompt.

```
antivirus add --yes [--json] [--result <path>]
```

- Risk: `writes-user-data`; with nothing running: answers by itself, starts no window; forward: `never` (runs in the started process; not held by the setting above); answer: `done` within 200000 ms; idempotent: yes; since 1.36.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--yes` | bool | no | confirm the change; without it the command is refused with exit 10 |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `state` | string | excluded, partial, not-excluded or unknown |
| `paths` | array | the path exclusions the answer is about |
| `processes` | array | the process exclusions the answer is about |

| Exit | Meaning |
| --- | --- |
| 0 | every target is in Defender's list |
| 1 | reading the list back did not confirm the change |
| 10 | usage, or --yes is missing |
| 11 | Microsoft Defender Antivirus is not the active antivirus (reason target-missing) |
| 12 | the caller is not elevated (reason needs-person) |

```powershell
Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'antivirus add --yes' -Wait -PassThru
```

Expect: exit 0 from an elevated shell; exit 12 with reason needs-person otherwise.

<a id="share-manager-antivirus-remove"></a>

### antivirus remove

Remove this program's own files and installation folder from the Microsoft Defender exclusions. Needs an elevated caller; never raises an elevation prompt.

```
antivirus remove [--json] [--result <path>]
```

- Risk: `writes-user-data`; with nothing running: answers by itself, starts no window; forward: `never` (runs in the started process; not held by the setting above); answer: `done` within 200000 ms; idempotent: yes; since 1.36.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `state` | string | excluded, partial, not-excluded or unknown |
| `paths` | array | the path exclusions the answer is about |
| `processes` | array | the process exclusions the answer is about |

| Exit | Meaning |
| --- | --- |
| 0 | no target is in Defender's list |
| 1 | reading the list back did not confirm the change |
| 10 | usage |
| 11 | Microsoft Defender Antivirus is not the active antivirus (reason target-missing) |
| 12 | the caller is not elevated (reason needs-person) |

```powershell
Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'antivirus remove' -Wait -PassThru
```

Expect: exit 0 from an elevated shell; exit 12 with reason needs-person otherwise.

<a id="share-manager-device-status"></a>

### device status

Report the state of this device: power, screen, volume and lock.

```
device status [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: exit 11, not running; answer: `done` within 5000 ms; idempotent: yes; since 1.6.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.6.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `onBattery` | bool | whether the device runs on battery |
| `batteryPercent` | int | the battery charge, 0 to 100; -1 when the device has none |
| `charging` | bool | whether the battery is charging |
| `uptimeSeconds` | int | how long the device has been on |
| `idleSeconds` | int | how long since the last input of a person |
| `screenOn` | bool | whether the screen is on |
| `locked` | bool | whether the desktop is locked |
| `volumePercent` | int | the master volume, 0 to 100; -1 when it cannot be read |
| `muted` | bool | whether the master volume is muted |
| `keepAwake` | bool | whether this program keeps the device awake |

| Exit | Meaning |
| --- | --- |
| 0 | done |
| 1 | the OS refused the action |
| 10 | a value is missing or outside its range |

```bat
start /wait FastMediaSorterCompanion.exe device status
```

Expect: exit 0 and the state of this device.

<a id="share-manager-device-volume-get"></a>

### device volume-get

Say the device's master volume.

```
device volume-get [--stream <master>] [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: exit 11, not running; answer: `done` within 5000 ms; idempotent: yes; since 1.6.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.6.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--stream` | string | no | The volume to read; Windows answers its one master volume, whatever stream is named (the arg exists for the platforms that have several). |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `level` | int | the master volume, 0 to 100; -1 when it cannot be read |
| `muted` | bool | whether the master volume is muted |

| Exit | Meaning |
| --- | --- |
| 0 | done |
| 1 | the OS refused the action |
| 10 | a value is missing or outside its range |

```bat
start /wait FastMediaSorterCompanion.exe device volume-get
```

Expect: exit 0 and the master volume level and mute state.

<a id="share-manager-device-volume-set"></a>

### device volume-set

Set the device's master volume, change it by a delta, or mute it.

```
device volume-set (--level <0..100> | --delta=<-100..100> | --mute=true|false) [--stream <master>] [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: exit 11, not running; answer: `done` within 5000 ms; idempotent: yes; since 1.6.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.6.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--level` | int | no | The master volume to set, 0 to 100. |
| `--delta` | int | no | Change the master volume by this many points, -100 to 100; a negative value needs the = spelling (--delta=-10). |
| `--mute` | bool | no | Mute (true) or unmute (false) the master volume. Give exactly one of level, delta and mute. |
| `--stream` | string | no | Windows answers its one master volume, whatever stream is named. |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

Exactly one of `--level`, `--delta`, `--mute` is given.

| Returned | Kind | Meaning |
| --- | --- | --- |
| `level` | int | the master volume now, 0 to 100; -1 when it cannot be read |
| `muted` | bool | whether the master volume is muted now |

| Exit | Meaning |
| --- | --- |
| 0 | done |
| 1 | the OS refused the action |
| 10 | a value is missing or outside its range |

```bat
start /wait FastMediaSorterCompanion.exe device volume-set --level 50
```

Expect: exit 0 and the master volume set to 50.

<a id="share-manager-device-media-control"></a>

### device media-control

Control media playback: play or pause, next, previous, stop.

```
device media-control --action play-pause|next|previous|stop [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: exit 11, not running; answer: `done` within 5000 ms; idempotent: no; since 1.6.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.6.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--action` | string | yes | play-pause, next, previous or stop - the media keys of the keyboard. |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Exit | Meaning |
| --- | --- |
| 0 | done |
| 1 | the OS refused the action |
| 10 | a value is missing or outside its range |

```bat
start /wait FastMediaSorterCompanion.exe device media-control --action next
```

Expect: exit 0 and the next track of what plays.

<a id="share-manager-device-lock"></a>

### device lock

Lock this device after a countdown of 15 seconds.

```
device lock [--json] [--result <path>]
```

- Risk: `device-power`; with nothing running: exit 11, not running; answer: `done` within 30000 ms; idempotent: yes; since 1.6.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.6.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Exit | Meaning |
| --- | --- |
| 0 | done |
| 1 | the OS refused the action |
| 10 | a value is missing or outside its range |
| 16 | a person at the device or device power-cancel stopped it during its countdown; nothing ran |

```bat
start /wait FastMediaSorterCompanion.exe device lock
```

Expect: exit 0 and the desktop locked.

<a id="share-manager-device-screen-off"></a>

### device screen-off

Turn the device's screens off after a countdown of 15 seconds.

```
device screen-off [--json] [--result <path>]
```

- Risk: `device-power`; with nothing running: exit 11, not running; answer: `done` within 30000 ms; idempotent: yes; since 1.6.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.6.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Exit | Meaning |
| --- | --- |
| 0 | done |
| 1 | the OS refused the action |
| 10 | a value is missing or outside its range |
| 16 | a person at the device or device power-cancel stopped it during its countdown; nothing ran |

```bat
start /wait FastMediaSorterCompanion.exe device screen-off
```

Expect: exit 0 and the screens turned off.

<a id="share-manager-device-keep-awake"></a>

### device keep-awake

Keep the device awake while this program runs, or let it sleep again.

```
device keep-awake [--enabled] [--minutes <n>] [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: exit 11, not running; answer: `done` within 5000 ms; idempotent: yes; since 1.6.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.6.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--enabled` | bool | no | Keep the device awake (true) or end the keep-awake of this program (false or absent). |
| `--minutes` | int | no | How long to keep the device awake, 1 to 1440 minutes (requires --enabled); absent means until turned off or the program ends. |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `keepAwake` | bool | whether this program keeps the device awake now |

| Exit | Meaning |
| --- | --- |
| 0 | done |
| 1 | the OS refused the action |
| 10 | a value is missing or outside its range |

```bat
start /wait FastMediaSorterCompanion.exe device keep-awake --enabled --minutes 30
```

Expect: exit 0 and the device kept awake for 30 minutes.

<a id="share-manager-device-brightness-set"></a>

### device brightness-set

Set the screens' brightness over DDC-CI, where a screen answers it.

```
device brightness-set --level <0..100> [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: exit 11, not running; answer: `done` within 10000 ms; idempotent: yes; since 1.6.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.6.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--level` | int | yes | The brightness, 0 to 100. A screen that does not answer DDC-CI is skipped; the verb fails when no screen took the value. |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Exit | Meaning |
| --- | --- |
| 0 | done |
| 1 | the OS refused the action |
| 10 | a value is missing or outside its range |

```bat
start /wait FastMediaSorterCompanion.exe device brightness-set --level 70
```

Expect: exit 0 and supported screens set to 70 percent brightness.

<a id="share-manager-device-notify"></a>

### device notify

Show a notification on this device, in this program's own news surface.

```
device notify --title <text> [--text <text>] [--sound] [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: exit 11, not running; answer: `done` within 10000 ms; idempotent: no; since 1.6.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.6.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--title` | string | yes | The title of the notice, at most 200 characters. |
| `--text` | string | no | The text of the notice, at most 500 characters. |
| `--sound` | bool | no | Play the notice sound with it. |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Exit | Meaning |
| --- | --- |
| 0 | done |
| 1 | the OS refused the action |
| 10 | a value is missing or outside its range |

```bat
start /wait FastMediaSorterCompanion.exe device notify --title "Backup done"
```

Expect: exit 0 and the notice shown on this device.

<a id="share-manager-device-ring"></a>

### device ring

Play a chime on this device to find it.

```
device ring [--seconds <5..60>] [--stop] [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: exit 11, not running; answer: `done` within 5000 ms; idempotent: no; since 1.6.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.6.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--seconds` | int | no | How long the chime plays, 5 to 60 seconds; 5 when absent. |
| `--stop` | bool | no | Stop the chime that is playing. |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Exit | Meaning |
| --- | --- |
| 0 | done |
| 1 | the OS refused the action |
| 10 | a value is missing or outside its range |

```bat
start /wait FastMediaSorterCompanion.exe device ring --seconds 10
```

Expect: exit 0 and the chime playing for 10 seconds.

<a id="share-manager-device-screenshot"></a>

### device screenshot

Capture the whole screen of this device once and save it as one PNG into the received-files folder.

```
device screenshot [--json] [--result <path>]
```

- Risk: `reads-user-data`; with nothing running: exit 11, not running; answer: `done` within 10000 ms; idempotent: yes; since 1.6.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.6.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `path` | path | the absolute path of the saved PNG on this device; the image itself never travels inside the answer |

| Exit | Meaning |
| --- | --- |
| 0 | done |
| 1 | the OS refused the action |
| 10 | a value is missing or outside its range |

```bat
start /wait FastMediaSorterCompanion.exe device screenshot
```

Expect: exit 0 and the PNG path in the answer.

<a id="share-manager-device-sleep"></a>

### device sleep

Put this device to sleep.

```
device sleep [--delay-seconds <0..600>] [--json] [--result <path>]
```

- Risk: `device-power`; with nothing running: exit 11, not running; answer: `accepted` within 600000 ms; idempotent: no; since 1.6.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.6.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--delay-seconds` | int | no | Wait this many seconds (0 to 600) before the action. The wait is never shorter than 15 seconds: its last 15 are a countdown on the screen, and a person at the device or device power-cancel can stop the action all the time it waits. |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Exit | Meaning |
| --- | --- |
| 0 | done |
| 1 | the OS refused the action |
| 10 | a value is missing or outside its range |
| 16 | a person at the device or device power-cancel stopped it during its countdown; nothing ran |

```bat
start /wait FastMediaSorterCompanion.exe device sleep --delay-seconds 30
```

Expect: exit 0 and the device entering sleep after the delay and countdown.

<a id="share-manager-device-hibernate"></a>

### device hibernate

Hibernate this device.

```
device hibernate [--delay-seconds <0..600>] [--json] [--result <path>]
```

- Risk: `device-power`; with nothing running: exit 11, not running; answer: `accepted` within 600000 ms; idempotent: no; since 1.6.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.6.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--delay-seconds` | int | no | Wait this many seconds (0 to 600) before the action. The wait is never shorter than 15 seconds: its last 15 are a countdown on the screen, and a person at the device or device power-cancel can stop the action all the time it waits. |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Exit | Meaning |
| --- | --- |
| 0 | done |
| 1 | the OS refused the action |
| 10 | a value is missing or outside its range |
| 16 | a person at the device or device power-cancel stopped it during its countdown; nothing ran |

```bat
start /wait FastMediaSorterCompanion.exe device hibernate --delay-seconds 30
```

Expect: exit 0 and the device hibernating after the delay and countdown.

<a id="share-manager-device-power-cancel"></a>

### device power-cancel

Cancel a pending power action on this device (REMOTE-CONTROL rule 22).

```
device power-cancel [--json] [--result <path>]
```

- Risk: `safe`; with nothing running: exit 11, not running; answer: `done` within 5000 ms; idempotent: yes; since 1.6.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.6.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `cancelled` | bool | true when a power countdown stood and was cancelled; false when nothing stood |

| Exit | Meaning |
| --- | --- |
| 0 | done |
| 1 | the OS refused the action |
| 10 | a value is missing or outside its range |

```bat
start /wait FastMediaSorterCompanion.exe device power-cancel
```

Expect: exit 0 and any pending power countdown cancelled.

<a id="share-manager-device-restart"></a>

### device restart

Restart this device, closing nothing by force.

```
device restart [--delay-seconds <0..600>] [--json] [--result <path>]
```

- Risk: `device-power`; with nothing running: exit 11, not running; answer: `accepted` within 600000 ms; idempotent: no; since 1.6.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.6.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--delay-seconds` | int | no | Wait this many seconds (0 to 600) before the action. The wait is never shorter than 15 seconds: its last 15 are a countdown on the screen, and a person at the device or device power-cancel can stop the action all the time it waits. |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `returns` | string | by-itself when Windows will sign the user in again without a person and bring this program back; after-sign-in when someone must sign in on the device first |

| Exit | Meaning |
| --- | --- |
| 0 | done |
| 1 | the OS refused the action |
| 10 | a value is missing or outside its range |
| 16 | a person at the device or device power-cancel stopped it during its countdown; nothing ran |

```bat
start /wait FastMediaSorterCompanion.exe device restart --delay-seconds 30
```

Expect: exit 0 and the system restarting after the delay and countdown; a program with unsaved work still stops it.

<a id="share-manager-device-shutdown"></a>

### device shutdown

Shut this device down, closing nothing by force.

```
device shutdown [--delay-seconds <0..600>] [--json] [--result <path>]
```

- Risk: `device-power`; with nothing running: exit 11, not running; answer: `accepted` within 600000 ms; idempotent: no; since 1.6.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.6.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--delay-seconds` | int | no | Wait this many seconds (0 to 600) before the action. The wait is never shorter than 15 seconds: its last 15 are a countdown on the screen, and a person at the device or device power-cancel can stop the action all the time it waits. |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Exit | Meaning |
| --- | --- |
| 0 | done |
| 1 | the OS refused the action |
| 10 | a value is missing or outside its range |
| 16 | a person at the device or device power-cancel stopped it during its countdown; nothing ran |

```bat
start /wait FastMediaSorterCompanion.exe device shutdown
```

Expect: exit 0 and the system shutting down; a program with unsaved work still stops it.

<a id="share-manager-device-exec"></a>

### device exec

Run one command in the Windows terminal (cmd.exe) as this program's own user, never elevated, and answer with its exit code and its output.

```
device exec --command <text> [--timeout <10..600>] [--json] [--result <path>]
```

- Risk: `runs-code`; with nothing running: exit 11, not running; answer: `done` within 600000 ms; idempotent: no; since 1.6.
- Remote: may be asked from another device of the same account (contract `REMOTE-CONTROL`); confirm: `grant`; since 1.6.

| Option | Kind | Required | Meaning |
| --- | --- | --- | --- |
| `--command` | string | yes | The command line the Windows shell runs, at most 8192 bytes of UTF-8. A command that needs elevation fails with its own exit; nothing is elevated. The Share Manager's own setup commands are refused. |
| `--timeout` | int | no | How long the command may run, 10 to 600 seconds; 120 when absent. Past it the command is stopped and the verb fails (reason timeout). |
| `--json` | bool | no | print the response line instead of a sentence |
| `--result` | path | no | write the returned data to this file, whole |

| Returned | Kind | Meaning |
| --- | --- | --- |
| `exit` | int | the exit code the command itself answered |
| `output` | string | the command's stdout and stderr combined, cut to the 65536-byte answer bound with truncated true when it was longer |

| Exit | Meaning |
| --- | --- |
| 0 | done |
| 1 | the OS refused the action |
| 10 | a value is missing or outside its range |
| 2 | the command did not finish within --timeout; it was stopped |

```bat
start /wait FastMediaSorterCompanion.exe device exec --command "echo ok"
```

Expect: exit 0 and {"exit":0,"output":"ok"} in the answer.
