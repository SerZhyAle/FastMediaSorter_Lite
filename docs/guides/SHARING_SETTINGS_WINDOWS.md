# Sharing settings windows

Use **Manager settings** for common preferences and **Exchange account** to connect to a server elsewhere. The Manager shows the **Folders for the phone (SFTP)** pages and the **Scheduled file operations** page when their components are installed. The local exchange component has its own window, **Exchange server on this PC**. See [product naming](PRODUCT_NAMING.md) and the [component and channel matrix](POSITIONING.md).

## Choose the task

| Task | Open | Scope |
| --- | --- | --- |
| Change startup, theme or language | Manager settings, Startup | The signed-in manager and its interface |
| Change SFTP port, connection limit or LAN-only policy | Manager settings, Sharing, Folders for the phone (SFTP), Network; the port and the connection limit are in its Advanced group | Local SFTP folder sharing |
| Inspect or maintain SFTP interactive/service hosting | Manager settings, Sharing, Folders for the phone (SFTP), Hosting; switching to the service and its management are in its Advanced group | The local SFTP worker and its existing service helper |
| Manage scheduled file operations | The Scheduled operations window - from the tray menu, from the viewer's folder items and command, or through its link on the Manager settings page "Scheduled file operations" | The signed-in manager, independent of either local server; the queue and its settings are managed in the one window, every other place only opens it |
| Allow viewers on the local network for a live broadcast, show the cursor in it | Manager settings, Live broadcast; the cursor option is in its Advanced group (the live broadcast window links to the page) | The signed-in manager; a running broadcast takes the viewers choice at once, the cursor from the next broadcast |
| Sign in to a remote server, publish resources, manage this PC's account or clipboard | Manager settings, Exchange account | The selected remote account, without installing a local exchange server |
| Allow another device of your exchange account to send commands | Manager settings, Exchange account, Commands from my other devices | This Share Manager, with a separate choice for each device |
| Change local exchange listener, public endpoint, certificate, accounts, devices or invitations | Exchange server settings (the **Exchange server on this PC ↗** row of Manager settings); the listener, endpoint and certificate are in its Advanced group | The exchange server installed on this PC |
| Inspect exchange service, keep-awake, log retention, remote administration or audit | Exchange server settings, Advanced | The local exchange server, with existing permissions and confirmations |

## Open and switch

Open the Share Manager overview from the first item in its notification-area menu, **Open Share Manager**. In the 64-bit viewer, open **Settings**, choose **Server and resources**, and select **Open the manager**. The viewer's **Share this folder with Android..** and **Schedule an operation for this folder..** commands appear for their installed components and open the task with the selected folder.

Below **Open Share Manager**, the tray groups folder sharing, broadcasts and clipboard commands, then scheduled file operations, then the installed local exchange server. Manager settings, help and app commands follow.

The tray and the manager toolbar open Manager settings. The exchange-server item and server setup open local exchange settings. Account publishing requests open the client page. From settings, Scheduled file operations, Live broadcast or Broadcasts for StreamsPlayer, choose **Overview** in the header to return to Share Manager. When you reopen a modeless settings window, it retains its page and pending edits.

The line under the title shows the current part, page and group, for example **Sharing › Folders for the phone (SFTP) › Network**. Settings search results use the same path. The left menu of Manager settings follows the [POSITIONING](POSITIONING.md) order of the components (FMSWIN-0378): the Startup page, the **Sharing** heading with the SFTP pages under the **Folders for the phone (SFTP)** sub-heading and the other sharing pages after them, the **Scheduled operations** heading, then the **Exchange server on this PC ↗** row and Help after separators. The SFTP sub-heading and its pages appear when the SFTP sharing component is installed; a heading none of whose pages is installed is not drawn. A request for a Network or Hosting page while the component is missing displays the component-unavailable message.

A page with groups shows one group card at a time (owner decision 2026-10-26). Choosing a group's item in the left menu shows that card alone, opened and scrolled to its top, and hides the page's other cards. Choosing the page row returns to the page's selected item; on the first visit that is the group of the saved viewport anchor, else the page's first group. The menu marks exactly one row as selected: the chosen item, or the page row while its items are folded.

A page with rarely needed rows ends in an **Advanced** group: the SFTP port and connection limit, switching hosting to a service and its management, the device table of the exchange account, the Google Drive queue (under its own sub-heading) and this PC's name in the channel, the broadcast cursor, the welcome replay, and the exchange server's network, configuration, remote administration, service and password-retention blocks. The rows keep their captions, editors, storage and search entries. A saved selection, fold or link that names a retired group id (network connections, hosting service, exchange configuration, remote administration and service, the Drive queue) lands on Advanced.

A menu row marked ↗ opens the other settings window: **Exchange server on this PC ↗** in Manager settings, **Manager settings ↗** in the exchange window; it replaces the lower-left link of earlier builds. The exchange row appears when the local component is installed, even while its server is stopped. A mouse click leaves the focus where it was; the keyboard and accessibility tools keep it on the row. Every window, a new one too, comes to the monitor the request came from. Repeated requests activate the existing window. A targeted request selects its page even if the window is already open.

For Inno installations, the Manager uses the setup choices recorded for its own installation directory. Select a component in Setup to make its pages and commands available. Earlier installers that bundled scheduling with sharing retain the scheduling page. Portable and Store copies use their bundled components. Scheduled operation files remain available when you select the scheduling component again.

The two windows can stay open beside each other. Closing an editor does not stop a server, disconnect a remote account, stop scheduled work or exit the tray host. Each window has its own size, last page, group folds and scroll context. The SFTP pages take their place in the Manager window: the page last used in the earlier SFTP window is offered the first time, and the earlier records are retained, never rewritten or deleted.

## SFTP changes

Network owns the listen port, maximum connections and LAN-only policy. The port field is a draft until Apply. Switching to another settings window or another page retains that draft. Closing with a pending port asks whether to apply, discard or continue editing; a failed apply keeps the editor and draft available. A port change affects previously issued connection codes and router forwarding, so follow the existing warning and replace those codes/rules.

Connection-limit changes retain their existing save/commit behavior. LAN-only retains its live policy push and existing disruptive-change confirmation. Opening settings does not start a worker or create a listener. If sharing is disabled, use the explicit enable button; administrator approval and firewall changes remain in the established enable flow.

Hosting shows the interactive or service mode and its current status. Existing maintenance commands remain explicit. Running as a Windows service and permissions still depend on the installed distribution; merging the windows grants no new Store or installation capability.

## Exchange changes

The exchange window controls the local installation. Its listener/public endpoint, third-party port range, certificate controls, accounts, invitations, devices, host settings, remote-administration readiness and audit retain their existing validation and explicit apply/actions. A local service and a console process remain different hosting states. A stopped service is still installed and can be inspected.

Client sign-in and publishing remain in Manager settings, Exchange account. That page can use a server on another machine. Its existing authorized remote-administration dialogs retain their target; opening a local-server window does not change that target to localhost. Never substitute the SFTP port for the exchange port during diagnosis.

In the 64-bit viewer, open **Settings**, **Server and resources**, **My devices**, and **Commands from my other devices**. In Share Manager, find the same dialog under **Manager settings**, **Exchange account**. Sign in to the same exchange account on both devices and turn on **Listen to commands from my other devices**. Select a device, allow control and choose which kinds of commands it can run and which ones you want to confirm locally. Listening starts off. The dialog also shows recent commands and their outcomes on this PC.

## Shared preferences, help and troubleshooting

Theme and language have one editor in Manager settings. Their existing propagation applies across open windows. Preference writes reload current persisted values so independently open editors do not save stale copies of unrelated preferences.

Use F1 or the help button for the active page. The shipped offline corpus is also the website help corpus: [manager and SFTP sharing](../help/en/share-settings.html), [SFTP sharing in detail](../help/en/sftp-settings.html), [local exchange server](../help/en/exchange-server-settings.html). F1 on a Network or Hosting page opens the SFTP topic at that page. Localized variants live in the same help tree. Old combined-window network, hosting and exchange anchors link to the corresponding topic.

If a component link disappears, check installation before enabling or restarting anything. If a component is installed but stopped, disabled, inaccessible or outdated, use the status and existing repair instructions for that component. A remote client does not need the local exchange payload. For the connection model see [Network architecture](NETWORK_ARCHITECTURE_AND_SCHEMES.md).
