# Share Manager settings inventory

This document is generated from the kit model of the Share Manager windows by `scripts/Export-ManagerSettingsInventory.ps1`; do not edit it by hand. It holds no profile value and no secret.

Every line is a row the two searchable windows of the Share Manager declare: its page, its group, its row, the kind of editor, its caption as written in the English interface, the stored value name, whether the value applies at once or waits in its draft set, the installed part that gates it, and the default the model declares. A row with no stored value shows `-` in Key; a default the model does not state shows `not stated`; a secret field never shows a value: a secret is not loaded into a visual, so no default is stated for it. A change to a page, a group, a row, a caption or a default moves a line here, and the check that compares this file with the windows fails until it is regenerated. The window layout is described in [Sharing settings windows](SHARING_SETTINGS_WINDOWS.md).

## Share Manager window (share-main)

| Page | Group | Row | Kind | Caption | Key | Apply | Part | Default |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| overview | counters | counters.state | State | Sharing | - | AtOnce | sharing | not stated |
| overview | counters | counters.last-connection | State | Last connection | - | AtOnce | sharing | not stated |
| overview | counters | counters.connections | State | Connections | - | AtOnce | sharing | not stated |
| overview | counters | counters.files | State | Files served | - | AtOnce | sharing | not stated |
| overview | counters | counters.first-use | State | In use since | - | AtOnce | sharing | not stated |
| overview | first-steps | step.server-features | Step | Enable server features | - | AtOnce | - | not stated |
| overview | first-steps | step.first-folder | Step | Add the first folder | - | AtOnce | - | not stated |
| overview | first-steps | step.connect-phone | Step | Connect a phone | - | AtOnce | - | not stated |
| overview | first-steps | step.autostart | Step | Start at Windows logon | - | AtOnce | - | not stated |
| overview | first-steps | step.first-operation | Step | Create the first scheduled operation | - | AtOnce | - | not stated |
| overview | first-steps | step.exchange-account | Step | Link to my devices | - | AtOnce | - | not stated |
| overview | first-steps | step.exchange-server | Step | Set up the exchange server on this PC | - | AtOnce | - | not stated |
| folders | head | folders.head.state | State | Sharing | - | AtOnce | sharing | not stated |
| folders | head | folders.head.serve | Bool | Sharing on | - | AtOnce | sharing | not stated |
| disks | head | disks.head.state | State | FileDO Disks | - | AtOnce | filedo | not stated |
| disks | head | disks.head.note | Info | How it works | - | AtOnce | filedo | not stated |
| phone | access | phone.access.internet | Info | Over the internet | - | AtOnce | sharing | not stated |
| phone | access | phone.access.lan | Info | At home (Wi-Fi) | - | AtOnce | sharing | not stated |
| phone | access | phone.access.ipv6 | Info | IPv6 | - | AtOnce | sharing | not stated |
| phone | access | phone.access.fingerprint | Info | Host key | - | AtOnce | sharing | not stated |
| phone | access | phone.access.login | Info | Login | - | AtOnce | sharing | not stated |
| phone | access | phone.access.password | Info | Password | - | AtOnce | sharing | not stated |
| phone | code | phone.code.folders | Info | Folders in the code | - | AtOnce | sharing | not stated |
| phone | code | phone.code.lanonly | Bool | Leave the internet address out of this code | - | AtOnce | sharing | not stated |
| phone | code | phone.code.nopassword | Bool | Keep the password out of the file/QR | - | AtOnce | sharing | not stated |
| phone | code | phone.code.create.row | Action | Connection code | - | AtOnce | sharing | not stated |
| phone | code | phone.code.qr | CustomValue | QR code | - | AtOnce | sharing | not stated |
| phone | code | phone.code.file | Action | .fmscfg file | - | AtOnce | sharing | not stated |
| phone | code | phone.code.mail | Action | Email delivery | - | AtOnce | sharing | not stated |
| phone | intake | phone.intake.code | Secret | Connection code | - | AtOnce | sharing | not stated |
| phone | intake | phone.intake.file | Action | Open file.. | - | AtOnce | sharing | not stated |
| phone | intake | phone.intake.clipboard | Action | From the clipboard.. | - | AtOnce | sharing | not stated |
| phone | intake | phone.intake.camera | Action | Scan with camera.. | - | AtOnce | sharing | not stated |
| phone | intake | phone.intake.state | State | State | - | AtOnce | sharing | not stated |
| internet | state | internet.state.summary | State | Phone access | - | AtOnce | sharing | not stated |
| internet | state | internet.state.address | Info | Internet address | - | AtOnce | sharing | not stated |
| internet | state | internet.state.port | Info | Port and forwarding method | - | AtOnce | sharing | not stated |
| internet | state | internet.state.firewall | State | Windows Firewall | - | AtOnce | sharing | not stated |
| internet | state | internet.state.probe | State | Last test | - | AtOnce | sharing | not stated |
| internet | router | internet.router.model | Info | Router | - | AtOnce | sharing | not stated |
| internet | router | internet.router.steps | Info | What to do on the router | - | AtOnce | sharing | not stated |
| internet | router | internet.router.security | Info | About security | - | AtOnce | sharing | not stated |
| internet | router | internet.router.guide | Action | Detailed guide | - | AtOnce | sharing | not stated |
| internet | router | internet.router.portal | Action | Portal | - | AtOnce | sharing | not stated |
| network | access | chkLanOnly | Bool | Local network only (no internet access) | - | Draft | sharing | False |
| network | access | numPort | Number | Port | - | Draft | sharing | 2222 |
| network | access | numMaxConns | Number | Maximum simultaneous connections | - | Draft | sharing | 10 |
| network | access | networkReachNote | Info | Access | - | AtOnce | sharing | not stated |
| network | access | withdrawServer | Action | Switch off server features.. | - | AtOnce | sharing | not stated |
| hosting | status | hostMode | Info |  | - | AtOnce | sharing | not stated |
| hosting | status | hostIntro | Info | Hosting | - | AtOnce | sharing | not stated |
| hosting | status | liveHost | State |  | - | AtOnce | sharing | not stated |
| hosting | status | serviceState | State |  | - | AtOnce | sharing | not stated |
| hosting | status | serving | State |  | - | AtOnce | sharing | not stated |
| hosting | status | stateStore | Info | Folder | - | AtOnce | sharing | not stated |
| hosting | service | manageUnavailable | Info | Details | - | AtOnce | sharing | not stated |
| hosting | service | switchToService | Action | Switch sharing to service mode | - | AtOnce | sharing | not stated |
| hosting | service | returnToUser | Action | Return sharing to the program | - | AtOnce | sharing | not stated |
| hosting | service | returnToUserPage | Action | Return sharing to the program | - | AtOnce | sharing | not stated |
| hosting | service | startService | Action | Start service | - | AtOnce | sharing | not stated |
| hosting | service | stopService | Action | Stop service | - | AtOnce | sharing | not stated |
| hosting | service | restartService | Action | Restart service | - | AtOnce | sharing | not stated |
| hosting | service | repairService | Action | Repair service registration | - | AtOnce | sharing | not stated |
| hosting | service | grantRoots | Action | Service access to folders | - | AtOnce | sharing | not stated |
| hosting | service | removeRole | Action | Remove server role | - | AtOnce | sharing | not stated |
| exchange-account | account | acc-state | State | Link to the server | - | AtOnce | exchange-account | not stated |
| exchange-account | account | acc-state-reason | Info | Reason | - | AtOnce | exchange-account | not stated |
| exchange-account | account | acc-moved | Info | The server reported a new address | - | AtOnce | exchange-account | not stated |
| exchange-account | account | acc-server | Info | Server address | - | AtOnce | exchange-account | not stated |
| exchange-account | account | acc-login | Info | Login | - | AtOnce | exchange-account | not stated |
| exchange-account | account | acc-device-name | Info | Name of this device | - | AtOnce | exchange-account | not stated |
| exchange-account | account | acc-fingerprint | Info | Server verification code | - | AtOnce | exchange-account | not stated |
| exchange-account | account | acc-join-note | Info | How to connect | - | AtOnce | exchange-account | not stated |
| exchange-account | account | acc-gives-publish | Info | Publishing | - | AtOnce | exchange-account | not stated |
| exchange-account | account | acc-gives-clipboard | Info | Clipboard | - | AtOnce | exchange-account | not stated |
| exchange-account | account | acc-gives-control | Info | External control | - | AtOnce | exchange-account | not stated |
| exchange-account | account | acc-commands-note | Info |  | - | AtOnce | exchange-account | not stated |
| exchange-account | devices | acc-devices | List | Devices | - | AtOnce | exchange-account | not stated |
| exchange-account | devices | acc-devices-offline | Info |  | - | AtOnce | exchange-account | not stated |
| exchange-account | devices | acc-add-device-note | Info |  | - | AtOnce | exchange-account | not stated |
| exchange-account | name | switch | Bool | Listen to commands from my other devices | Exchange_CommandSwitchShareManager | AtOnce | exchange-account | False |
| exchange-account | name | ec-personal | Info |  | - | AtOnce | exchange-account | not stated |
| exchange-account | name | ec-open-row | Action | Open External control | - | AtOnce | exchange-account | not stated |
| exchange-account | name | acc-no-grants-note | Info |  | - | AtOnce | exchange-account | not stated |
| exchange-account | access-mode-advanced | access-mode | Choice | Access mode | Exchange_AccessModeShareManager | AtOnce | exchange-account | strict |
| exchange-publishing | publishing | px-publish | Bool | Publish my shared folders to my exchange account | - | AtOnce | exchange-account | not stated |
| exchange-publishing | publishing | px-state | State | Publishing status | - | AtOnce | exchange-account | not stated |
| exchange-publishing | publishing | px-third | Bool | Let other SFTP programs (WinSCP, FileZilla) reach my shares through the server | - | AtOnce | exchange-account | not stated |
| exchange-publishing | publishing | px-endpoint | Info | Address for WinSCP and FileZilla | - | AtOnce | exchange-account | not stated |
| exchange-publishing | publishing | px-shares | List | Folders | - | AtOnce | exchange-account | not stated |
| exchange-publishing | outside | ou-state | State | Folder links | - | AtOnce | exchange-account | not stated |
| exchange-publishing | outside | ou-note | Info | What a link does | - | AtOnce | exchange-account | not stated |
| exchange-publishing | outside | ou-links | List | Links | - | AtOnce | exchange-account | not stated |
| exchange-publishing | guests | gu-reason | State | Guest access to folders | - | AtOnce | exchange-account | not stated |
| exchange-publishing | guests | gu-target | Choice | Resource | - | AtOnce | exchange-account | not stated |
| exchange-publishing | guests | gu-login | Text | Guest account | - | AtOnce | exchange-account | not stated |
| exchange-publishing | guests | gu-invitations | List | Guest invitations | - | AtOnce | exchange-server | not stated |
| exchange-publishing | guests | gu-invite-note | Info | Guest invitation | - | AtOnce | exchange-server | not stated |
| exchange-clipboard | clipboard | clip-where | Info | Where the clipboard goes | - | AtOnce | exchange-account | not stated |
| exchange-clipboard | clipboard | clip-guard | Info | What is sent | - | AtOnce | exchange-account | not stated |
| exchange-clipboard | clipboard | clip-formats | Info | In what form | - | AtOnce | exchange-account | not stated |
| exchange-clipboard | clipboard | clip-drive-note | Info | Google Drive | - | AtOnce | exchange-account | not stated |
| exchange-clipboard | clipboard | clip-size | Info | Clipboard size | - | AtOnce | exchange-account | not stated |
| exchange-clipboard | clipboard | clip-last | Info | Last transfer | - | AtOnce | exchange-account | not stated |
| exchange-clipboard | received | rcv-folder | Path | Folder for received files | Share_ClipboardReceivedFolder | AtOnce | exchange-account | not stated |
| exchange-clipboard | received | rcv-note | Info | What arrives without asking | - | AtOnce | exchange-account | not stated |
| exchange-clipboard | received | rcv-shortcuts | Action | Desktop shortcuts | - | AtOnce | exchange-account | not stated |
| exchange-clipboard | received | rcv-ticket-folder | Path | Ticket inbox folder | Share_TicketInboxFolder | AtOnce | exchange-account | not stated |
| exchange-clipboard | received | rcv-ticket-enabled | Bool | Receive tickets from my phone | Share_TicketReceiveEnabled | AtOnce | exchange-account | False |
| drive | account | drv-state | State | Google Drive link | - | AtOnce | exchange-account | not stated |
| drive | account | drv-detail | Info | Details | - | AtOnce | exchange-account | not stated |
| drive | account | drv-result | Info | Last operation result | - | AtOnce | exchange-account | not stated |
| drive | account | drv-access | Info | What sign-in needs | - | AtOnce | exchange-account | not stated |
| drive | account | drv-scope | Info | What the app sees | - | AtOnce | exchange-account | not stated |
| drive | account | drv-privacy | Info | Where data is kept | - | AtOnce | exchange-account | not stated |
| drive | account | drv-portal | Action | Cloud storage (portal) | - | AtOnce | exchange-account | not stated |
| drive | device | drv-device-name | Info | Name of this PC on Google Drive | - | AtOnce | exchange-account | not stated |
| drive | device | drv-device-id | Info | Identifier | - | AtOnce | exchange-account | not stated |
| drive | device | drv-queue | List | Queue on Google Drive | - | AtOnce | exchange-account | not stated |
| drive | device | drv-queue-extra | Info | Not shown in the list | - | AtOnce | exchange-account | not stated |
| live | air | air_own_devices | Info |  | - | AtOnce | sharing | not stated |
| live | air | air_state | State | State | - | AtOnce | sharing | not stated |
| live | air | air_server | Info | Exchange server | - | AtOnce | sharing | not stated |
| live | air | air_source | Info | What to broadcast | - | AtOnce | sharing | not stated |
| live | air | air_time | Info | Time on air | - | AtOnce | sharing | not stated |
| live | air | air_listeners | Info | Listeners | - | AtOnce | sharing | not stated |
| live | air | air_upload_rate | Info | Upload rate | - | AtOnce | sharing | not stated |
| live | air | air_level | LevelMeter | Sound level | - | AtOnce | sharing | not stated |
| live | air | air_last | Info | Last attempt | - | AtOnce | sharing | not stated |
| live | source | source_kind | Choice | What to broadcast | - | AtOnce | sharing | not stated |
| live | source | source_title | Text | Name | Live_Title | AtOnce | sharing | not stated |
| live | source | source_bitrate | Number | Bitrate, kbit/s | Live_AudioBitrateKbps | AtOnce | sharing | 128 |
| live | source | source_gain | Slider | Microphone gain | Live_MicrophoneGain | AtOnce | sharing | 10 |
| live | source | source_monitor | Choice | Screen | Live_ScreenMonitorIndex | AtOnce | sharing | not stated |
| live | source | source_window | Choice | Window | Live_ScreenWindowTitle | AtOnce | sharing | not stated |
| live | source | source_camera | Choice | Camera | Live_CameraDeviceIndex | AtOnce | sharing | not stated |
| live | source | source_mode | Choice | Mode | Live_CameraModeIndex | AtOnce | sharing | not stated |
| live | source | source_sound | Choice | Sound | - | AtOnce | sharing | not stated |
| live | source | source_system_note | Info |  | - | AtOnce | sharing | not stated |
| live | handover | handover_note | Info |  | - | AtOnce | sharing | not stated |
| live | handover | handover_link | Action | Copy the broadcast link | - | AtOnce | sharing | not stated |
| live | handover | handover_code | Action | Copy the import code | - | AtOnce | sharing | not stated |
| live | handover | handover_file | Action | Save the import file | - | AtOnce | sharing | not stated |
| live | handover | handover_qr | Action | Show the QR code | - | AtOnce | sharing | not stated |
| live | handover | handover_password_copy | Action | Copy the link password | - | AtOnce | sharing | not stated |
| live | handover | handover_password_new | Action | New link password | - | AtOnce | sharing | not stated |
| live | handover | handover_cast | Action | Play on another device.. | - | AtOnce | sharing | not stated |
| live | options | options_port | Number | Connection number | Live_AudioPort | Draft | sharing | 8768 |
| live | options | options_password | Secret | Link password | - | AtOnce | sharing | not stated |
| live | options | options_no_password | Bool | No password | - | AtOnce | sharing | not stated |
| live | options | options_max_listeners | Number | Viewers through the server (0 - no limit) | Live_MaxListeners | AtOnce | sharing | 0 |
| live | options | options_lan_viewers | Bool | Allow viewers on my network | Live_AllowLanVideoViewers | Draft | sharing | False |
| live | options | options_cursor | Bool | Show the cursor | Live_ScreenCursor | AtOnce | sharing | True |
| live | options | options_chip | Bool | «On air» mark on the screen | Live_OnAirChip | AtOnce | sharing | True |
| broadcasts | gateway | gateway_enabled | Bool | Enable HTTP broadcast gateway | - | AtOnce | sharing | not stated |
| broadcasts | gateway | gateway_state | State | State | - | AtOnce | sharing | not stated |
| startup | startup | chkAutostart | Bool | Start at Windows logon | - | AtOnce | - | False |
| startup | startup | autostartState | State |  | - | AtOnce | - | not stated |
| startup | startup | chkOpenOnStart | Bool | Open the manager window at startup | Share_OpenWindowOnStartup | AtOnce | - | False |
| startup | startup | openViewer | Action | Viewer | - | AtOnce | viewer | not stated |
| startup | startup | appCommands | Bool | Allow commands from other programs | AllowAppCommands | AtOnce | - | False |
| startup | startup | cmbTheme | Choice | Theme | UiTheme | AtOnce | - | system |
| startup | startup | cmbLanguage | Choice | Interface language | UiLanguage | AtOnce | - | not stated |
| help | about | managerDescription | Info | Fast Media Sorter & Sharing for Windows | - | AtOnce | - | not stated |
| help | about | partsNotInstalled | Info | Details | - | AtOnce | - | not stated |
| help | about | managerVersion | Info | Version | - | AtOnce | - | not stated |
| help | about | managerAuthor | Action | Author | - | AtOnce | - | not stated |
| help | about | managerUpdates | Action | Releases | - | AtOnce | - | not stated |
| help | about | managerSupportBundle | Action | Export logs for analysis | - | AtOnce | - | not stated |
| help | about | managerDefenderExclusion | Action | Windows Defender exclusions | - | AtOnce | - | not stated |
| help | about | managerSite | Action | Project website | - | AtOnce | - | not stated |
| help | about | managerRepository | Action | GitHub | - | AtOnce | - | not stated |
| help | about | managerLicenseText | Info | License | - | AtOnce | - | not stated |
| help | about | managerNotices | Action | Third-party components and licenses | - | AtOnce | - | not stated |
| help | about | managerPrivacy | Action | Privacy policy | - | AtOnce | - | not stated |
| help | about | managerContact | Action | Contact the author | - | AtOnce | - | not stated |
| help | documentation | managerWelcomeReplay | Link | First steps | - | AtOnce | - | not stated |
| help | documentation | managerHelp | Action | Program help | - | AtOnce | - | not stated |
| help | documentation | publishGuide | Action | How to publish folders (website) | - | AtOnce | sharing | not stated |
| help | documentation | routerGuide | Action | Guide for my router model | - | AtOnce | sharing | not stated |
| help | documentation | installServer | Action | Install the Server edition.. | - | AtOnce | - | not stated |
| help | documentation | installServerStore | Action | Install the Server edition.. | - | AtOnce | - | not stated |
| help | documentation | portalServers | Action | A PC as an always-on server (portal) | - | AtOnce | - | not stated |
| help | documentation | portalEditions | Action | Product editions (portal) | - | AtOnce | - | not stated |
| help | managerRelated | managerRelatedAndroid | Action | Android app | - | AtOnce | - | not stated |
| help | managerRelated | managerRelatedDocHtml | Action | Doc HTML Translate website | - | AtOnce | - | not stated |
| help | managerRelated | managerRelatedPortal | Action | Media exchange portal | - | AtOnce | - | not stated |

## Local exchange server window (exchange-server)

| Page | Group | Row | Kind | Caption | Key | Apply | Part | Default |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| exchange | server | exchange.server.state | State |  | - | AtOnce | exchange-server | not stated |
| exchange | server | exchange.server.reach | Info |  | - | AtOnce | exchange-server | not stated |
| exchange | server | exchange.server.wins | Info |  | - | AtOnce | exchange-server | not stated |
| exchange | server | exchange.server.portal | Action | How the exchange server works (portal) | - | AtOnce | exchange-server | not stated |
| exchange | server | exchange.server.setup | Action | Initial server setup | - | AtOnce | exchange-server | not stated |
| exchange | server | exchange.server.keep | Bool | Keep the exchange server running when the manager exits | Exchange_KeepRunningOnExit | AtOnce | exchange-server | False |
| exchange | server | exchange.server.awake | Bool | Keep this PC awake while the server runs | - | Draft | exchange-server | not stated |
| exchange | server | exchange.server.logdays | Number | Keep logs, days | - | Draft | exchange-server | 31 |
| exchange | server | exchange.server.maxacc | Number | Most accounts | - | Draft | exchange-server | 10 |
| exchange | server | exchange.server.connstring | Action | Connection string | - | AtOnce | exchange-server | not stated |
| exchange | server | exchange.server.addresource | Action | Resource to publish | - | AtOnce | exchange-server | not stated |
| exchange | server | exchange.server.welcome | Action | Initial server setup | - | AtOnce | exchange-server | not stated |
| exchange | server | exchange.server.result | Info |  | - | AtOnce | exchange-server | not stated |
| exchange-network | ports | exchange.ports.port | Number | Port | Exchange_ListenPort | Draft | exchange-server | 22022 |
| exchange-network | ports | exchange.ports.endpoint | Text | Address for other devices | - | Draft | exchange-server | not stated |
| exchange-network | ports | exchange.ports.endpoint.suggest | Action | Fill in address | - | AtOnce | exchange-server | not stated |
| exchange-network | ports | exchange.ports.range | NumberRange | Ports for third-party programs: | - | Draft | exchange-server | 40000-40100 |
| exchange-network | ports | exchange.ports.check | Action | Is my server visible from outside | - | AtOnce | exchange-server | not stated |
| exchange-network | ports | exchange.ports.check.result | Info |  | - | AtOnce | exchange-server | not stated |
| exchange-network | ports | exchange.ports.diagnose | Action | Why doesn't it connect?.. | - | AtOnce | exchange-server | not stated |
| exchange-network | ports | exchange.ports.result | Info |  | - | AtOnce | exchange-server | not stated |
| exchange-network | certificate | exchange.cert.fingerprint | Info | Certificate fingerprint: | - | AtOnce | exchange-server | not stated |
| exchange-network | certificate | exchange.cert.renew | Action | Renew certificate with the same key | - | AtOnce | exchange-server | not stated |
| exchange-network | certificate | exchange.cert.import | Action | Import a certificate and key.. | - | AtOnce | exchange-server | not stated |
| exchange-network | certificate | exchange.cert.replace | Action | Replace with a new self-signed certificate.. | - | AtOnce | exchange-server | not stated |
| exchange-network | certificate | exchange.cert.service-note | Info |  | - | AtOnce | exchange-server | not stated |
| exchange-network | service | exchange.service.fw.state | State |  | - | AtOnce | exchange-server | not stated |
| exchange-network | service | exchange.service.fw | Action |  | - | AtOnce | exchange-server | not stated |
| exchange-network | service | exchange.service.state | State |  | - | AtOnce | exchange-server | not stated |
| exchange-network | service | exchange.service.control | Action |  | - | AtOnce | exchange-server | not stated |
| exchange-network | service | exchange.service.trust | Action | What administrator rights are used for, and how to take them back | - | AtOnce | exchange-server | not stated |
| exchange-network | service | exchange.service.keeppw | Bool | Keep account passwords on this PC | - | AtOnce | exchange-server | False |
| exchange-network | service | exchange.service.log.open | Action | Open server log in text editor | - | AtOnce | exchange-server | not stated |
| exchange-network | service | exchange.service.log.folder | Action | Server logs folder.. | - | AtOnce | exchange-server | not stated |
| exchange-network | service | exchange.service.result | Info |  | - | AtOnce | exchange-server | not stated |
| exchange-accounts | accounts.notes | exchange.accounts.result | Info |  | - | AtOnce | exchange-server | not stated |
| exchange-accounts | audit | exchange.audit.sessions | List | Active administration sessions | - | AtOnce | exchange-server | not stated |
| exchange-accounts | audit | exchange.audit.events | List | Operation log (last 100 events) | - | AtOnce | exchange-server | not stated |
| exchange-accounts | audit | exchange.audit.openfile | Action | Open the audit log file | - | AtOnce | exchange-server | not stated |
| exchange-devices | filter | exchange.devices.filter | Info |  | - | AtOnce | exchange-server | not stated |
| exchange-devices | filter | exchange.devices.allaccounts | Action | Show all accounts | - | AtOnce | exchange-server | not stated |
| exchange-devices | devices.result | exchange.devices.result | Info |  | - | AtOnce | exchange-server | not stated |
| exchange-invitations | registration | exchange.reg.shared | State | Shared invitation password | - | AtOnce | exchange-server | not stated |
| exchange-invitations | registration | exchange.reg.shared.set | Action | Set shared password.. | - | AtOnce | exchange-server | not stated |
| exchange-invitations | registration | exchange.inv.result | Info |  | - | AtOnce | exchange-server | not stated |
| exchange-invitations | statement | exchange.reg.statement | Info |  | - | AtOnce | exchange-server | not stated |
