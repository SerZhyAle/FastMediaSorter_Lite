# Sharing settings windows

The modern Share Manager has two settings windows: Manager settings, which also holds the local SFTP sharing pages while that component is installed, and the settings of the local exchange server. Product names follow [PRODUCT_NAMING](PRODUCT_NAMING.md); component and channel availability follows [POSITIONING](POSITIONING.md) and the actual installed payload. These instructions describe builds with the two windows. Earlier builds show SFTP sharing in a window of its own, and the earliest keep every page together under Manager settings.

## Choose the task

| Task | Open | Scope |
| --- | --- | --- |
| Change startup, theme or language | Manager settings, General | The signed-in manager and its interface |
| Change SFTP port, connection limit or LAN-only policy | Manager settings, SFTP sharing, Network | Local SFTP folder sharing |
| Inspect or maintain SFTP interactive/service hosting | Manager settings, SFTP sharing, Hosting | The local SFTP worker and its existing service helper |
| Manage scheduled file operations | The Scheduled operations window - from the tray menu, from the viewer's folder items and command, or through its link on the Manager settings page "Scheduled file operations" | The signed-in manager, independent of either local server; the queue and its settings are managed in the one window, every other place only opens it |
| Allow viewers on the local network for a live broadcast, show the cursor in it | Manager settings, Live broadcast (the live broadcast window links to it) | The signed-in manager; a running broadcast takes the viewers choice at once, the cursor from the next broadcast |
| Sign in to a remote server, publish resources, manage this PC's account or clipboard | Manager settings, Exchange account | The selected remote account, without installing a local exchange server |
| Allow another device of your exchange account to send commands | Manager settings, Exchange account, Commands from my other devices | This Share Manager, with a separate choice for each device |
| Change local exchange listener, public endpoint, certificate, accounts, devices or invitations | Exchange server settings | The exchange server installed on this PC |
| Inspect exchange service, keep-awake, log retention, remote administration or audit | Exchange server settings, relevant group | The local exchange server, with existing permissions and confirmations |

## Open and switch

Open the Share Manager overview from the first item in its notification-area menu, **Open Share Manager**. In the 64-bit viewer, open **Settings**, choose **Server and resources**, and select **Sharing, scheduling and exchange..**. The viewer's **Share this folder with Android..** and **Schedule an operation for this folder..** commands open their own task with the selected folder.

Below **Open Share Manager**, the tray groups folder sharing, broadcasts and clipboard commands, then scheduled file operations, then the installed local exchange server. Manager settings, help and app commands follow.

The tray and the manager toolbar open Manager settings. The exchange-server item and server setup open local exchange settings. Account publishing requests open the client page. From settings, Scheduled file operations, Live broadcast or Broadcasts for StreamsPlayer, choose **Overview** in the header to return to Share Manager. When you reopen a modeless settings window, it retains its page and pending edits.

The line under the title shows the current part, page and group, for example **Local sharing › Phone folders (SFTP) › Network**. Settings search results use the same path. In Manager settings the SFTP pages sit in the **SFTP sharing** group, between **General** and **Scheduled file operations**. The group appears when the SFTP sharing component is installed. A request for a Network or Hosting page while the component is missing displays the component-unavailable message.

A page with groups shows one group card at a time (owner decision 2026-10-26). Choosing a group's item in the left menu shows that card alone, opened and scrolled to its top, and hides the page's other cards. Choosing the page row returns to the page's selected item; on the first visit that is the group of the saved viewport anchor, else the page's first group. The menu marks exactly one row as selected: the chosen item, or the page row while its items are folded.

Each settings window has a link at the lower left to the other one. The exchange link appears only while its payload is installed. Stopped or disabled does not mean uninstalled. Repeated requests activate the existing window instead of creating another one. A targeted request selects its page even if the window is already open.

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
