# Share Manager settings inventory

This document is generated from the built settings windows by `tools/Export-ManagerSettingsInventory.ps1`; do not edit it by hand. It holds no profile value.

Every row is a setting the Share Manager settings search finds: its page, its group in the left menu, its caption as written in the English interface, the kind of editor, and the value the editor holds when the window opens on a clean profile. Commands show `none (command)`, a field the program fills in from the computer shows `machine state`, and a secret field shows `masked`. A change to a page, a group, a caption or a default of any setting moves a row here, and the check that compares this file with the windows fails until it is regenerated. The window layout is described in [Sharing settings windows](SHARING_SETTINGS_WINDOWS.md).

## Manager settings window

| Page | Group | Caption | Editor | Default |
| --- | --- | --- | --- | --- |
| General | Autostart and startup | Start at Windows logon | checkbox | machine state |
| General | Autostart and startup | Open the manager window at startup | checkbox | Off |
| General | Theme and language | Theme | list | Same as system |
| General | Theme and language | Interface language | list | English |
| SFTP sharing: Network | Network policy and Wi-Fi | Local network only (no internet access) | checkbox | Off |
| SFTP sharing: Network | Advanced | Max simultaneous connections: | number | 10 |
| SFTP sharing: Network | Advanced | Port: | number | 2222 |
| Exchange account | Basic parameters | Receive tickets from my phone | checkbox | Off |
| Exchange account | Basic parameters | Ticket inbox folder | commands | none (command) |
| Exchange account | External control | Listen to commands from my other devices | checkbox | Off |
| Exchange account | My shares in the exchange account | Publish my shared folders to my exchange account | checkbox | Off |
| Exchange account | My shares in the exchange account | Let other SFTP programs (WinSCP, FileZilla) reach my shares through the server | checkbox | Off |
| Live broadcast | Basic parameters | Allow viewers on my network | checkbox | Off |
| Live broadcast | Advanced | Show the cursor | checkbox | On |
| Scheduled file operations | Operations | Scheduled file operations | link | none (command) |
| Exchange account | External control | Open External control | command | none (command) |

## Local exchange server window

| Page | Group | Caption | Editor | Default |
| --- | --- | --- | --- | --- |
| Media Exchange Server | Basic parameters | Keep the exchange server running when the manager exits | checkbox | Off |
| Media Exchange Server | Invitations and registration | Shared invitation password | checkbox | Off |
| Media Exchange Server | Advanced | Port: | number | 22022 |
| Media Exchange Server | Advanced | Address for clients (host:port): | text | empty |
| Media Exchange Server | Advanced | Ports for third-party programs: | commands | none (command) |
| Media Exchange Server | Advanced | Keep this PC awake while the server runs | checkbox | Off |
| Media Exchange Server | Advanced | Keep logs, days | number | 31 |
| Media Exchange Server | Advanced | Maximum accounts | number | 10 |
| Media Exchange Server | Advanced | Certificate fingerprint: | text | empty |
| Media Exchange Server | Advanced | Keep account passwords on this PC | checkbox | Off |
| Media Exchange Server | Advanced | Turn on remote administration | checkbox | Off |
| Media Exchange Server | Advanced | Allowed addresses (IPs or subnets) | text | empty |
| Media Exchange Server | Advanced | Session lifetime, minutes | number | 15 |
