# Exchange lab - bootstrap memo

What a person has to do on each device before the lab can drive it (FMSWIN-0724 D5). Only three things cannot be
remote, by design (`REMOTE-CONTROL` rule 8): **install the program, join the lab account, allow control.** Everything
after them runs through the exchange.

Do it the way a person who is not technical would: no settings hunting beyond what the screen offers. **Every time you
have to stop and think, note it** - one line in `<lab>\bootstrap-notes.txt` on MARK (or say it in the chat): the device,
the step, what made you stop. Those lines are findings, exactly like a failed check.

Use lab exchange accounts. Section 4 covers the owner's Google account and the attended Drive sign-out checks.

## 0. Once, before the devices

1. On the live server (W25, over RDP): in the server settings make the lab accounts `lab-main` and `lab-guest`, each
   with an invitation. Put each password into its own file on MARK, `<lab>\secrets\<account>.txt`, and nothing else.
2. On MARK: copy `scripts\exchange-lab\nodes.example.json` to `<lab>\nodes.json` and fill the `<..>` values (addresses,
   logins, AVD names, repository roots). `Test-ExchangeLab.ps1 -NodeMap <lab>\nodes.json` checks it.
3. SSH for the agent, on W25 and SZAMEDIA: in an elevated PowerShell run
   `Grant-LabSshKey.ps1 -PublicKey <the lab's .pub file>` (it adds that one key and nothing else). It needs a running
   `sshd`: where there is none, first add the Windows feature `OpenSSH.Server`, start the service and limit its
   firewall rule to the local network. The key gives full administrator rights; removing its line takes them back.

`<lab>` is `%LOCALAPPDATA%\SZA\ExchangeLab` on MARK unless `FMS_EXCHANGE_LAB` says otherwise.

## The short way for a Windows PC (a build of 26.12.11.2235 or later, SSH from section 0)

On MARK, with nobody at that PC (someone has to be signed in to Windows there):

```powershell
pwsh -NoProfile -File scripts\exchange-lab\Invoke-LabWindowsNode.ps1 -Node SZAMEDIA -Action Install -SetupFile <setup.exe>
pwsh -NoProfile -File scripts\exchange-lab\Invoke-LabWindowsNode.ps1 -Node SZAMEDIA -Action Prepare
pwsh -NoProfile -File scripts\exchange-lab\Invoke-LabWindowsNode.ps1 -Node SZAMEDIA -Action Grant -Grant 'lab agent|safe|always,lab agent|reads-user-data|always'
```

`Install` handles both User-edition and Server-edition (`*-server-setup.exe`) setups: on Server upgrades it omits `/ALLUSERS`, preserves the ARP `Selected Components` / `Selected Tasks` via `/COMPONENTS=` / `/TASKS=`, refuses when a User-edition key `{7371E7F1-..}_is1` exists instead of migrating silently, restores remembered desktop sessions (`FastMediaSorterCompanion.exe --tray` and viewer) via one-shot interactive scheduled tasks, and prints before/after versions, service states (`FastMediaSorterExchangeServer`, `FastMediaSorterCompanionSFTP`) and process start times. `Prepare` turns on the two switches and signs the Share Manager (and the viewer when the node lists `fms-win-viewer`, on builds with `FMSWIN-0876`) in to `lab-main`; `Grant` gives one device one class per row on each selected program (`-Program Auto|Both|ShareManager|Viewer`). Sections 1 and 2 are the same by hand, for the runs that measure what a person goes through, and for older builds of the viewer that lack these commands.

## 1. SZAMEDIA - the novice's other computer (RDP)

| Step | Do | Done when |
| --- | --- | --- |
| Install | keep the released build that is there; if missing, install it from the Store or winget, as anyone would | the program opens |
| Join | open the `lab-main` invitation (paste the string or open the `.fmsexch` file) | the lab account shows its devices |
| Allow | in **External control**, turn on **Listen to commands from my other devices**; for the lab agent choose **Always allow** when it first asks | the lab agent appears as allowed |
| Folder | make one empty lab folder; the lab writes nowhere else on SZAMEDIA | its path is in the node map |

## 2. W25 - the test host (RDP)

| Step | Do | Done when |
| --- | --- | --- |
| Install | the local build MARK made (the server, the Share Manager, the viewer) | the server runs, the programs open |
| Join | the viewer and the Share Manager join `lab-main` like SZAMEDIA | both show in the lab account |
| Allow | the same switch as on SZAMEDIA in each program | the lab agent is allowed |
| Folder | one lab folder, as on SZAMEDIA | its path is in the node map |

## 3. Phone and watch

| Step | Do | Done when |
| --- | --- | --- |
| Connect | phone: Settings - About - tap the build number 7 times; Developer options - **Wireless debugging** - **Pair with code**; tell the agent the code and the address it shows. Watch: the same through its Developer options (**Wireless debugging** / **Debug over Wi-Fi**) | `adb devices` on MARK lists both |
| Install | nothing by hand: the agent installs the `.debug` builds beside the Play builds | the `.debug` apps are on the device |
| Join | phone: My devices - **Add server**, paste the server string (address and certificate, never a password), then the `lab-main` password; watch: on the phone, My devices - the server - **Connect watch** (the watch must be paired with that phone; an emulator pair needs a Google sign-in on the phone emulator) | both show in the lab account |
| Allow | on the phone, in each app's **External control** screen turn on **Listen to commands from my other devices** and tick **Allow this device** under the lab agent. The FastMediaSorter watch (`fms-a-watch`) has no External control screen: keep `"target"` out of `watch` and `avd-watch` `roles` in `<lab>\nodes.json` (add `"target"` only when `streams-mob-watch` is enrolled) and record the paired watch serial in `watch.adbSerial` | the lab agent is allowed on the phone; `watch.adbSerial` is recorded in `<lab>\nodes.json` |
| Keep awake | leave both on the charger; the agent keeps the screen awake during a run | - |

The Play builds and their data stay untouched; the lab only ever uses the `.debug` ones.

**Loopback `adb reverse` and atomic connection-string intake (`lab-spare` / `fault-fixture`):** `fms-a` opens ordinary unbound TLS sockets (`ExchangeConnector`), so `adb -s <serial> reverse tcp:24443 tcp:24443` reaches the loopback listener identically on the physical phone and emulator with no LAN listener or firewall rule. Never feed an `FMSEXCH1:` string into `etExchangeSignInIntake` via `adb shell input text`: `&` acts as a shell separator and character-by-character input triggers premature intake on the first port digit (filed as `fms-a:FMSAND-5671`). Deliver the whole string atomically by launching `ExchangeSignInActivity` with a single-quoted shell extra:

```powershell
& adb -s $serial shell "am start -n com.sza.fastmediasorter.debug/com.sza.fastmediasorter.ui.exchange.ExchangeSignInActivity -a com.sza.fastmediasorter.action.EXCHANGE_SIGN_IN --es extra_connection_string '$connString'"
```

or via clipboard paste (`btnExchangeSignInPaste`) / `.fmsexch` file (`<lab>\fault-fixture\connection-string.fmsexch` via `btnExchangeSignInFile`). Before tapping Sign in, confirm from the UI dump that `textExchangeSignInServer` shows the full `:24443` port and `btnExchangeSignInPinDetails` is visible (pinned fingerprint taken).

## 4. Drive scenarios only (F13)

After FMSWIN-0827 is done, the owner signs in to their Google account on the lab phone, the required PCs and the lab
Chrome profile on MARK, then starts the attended run. The watch gets Drive files through the phone
(`DEVICE-EXCHANGE` items CU and CE).

Record each lab program's exact Drive device ID in its node's `driveDeviceIds` in the private `nodes.json`. Verify
the identity on the node itself. Omit IDs shared with ordinary personal traffic, and record COULD NOT VERIFY for
any leg that requires an unverified lab identity. Pass a configured lab ID as `-TargetId` for crafted packets.
Run one scenario at a time. `Invoke-LabDriveProbe.ps1 -Action CleanQueue` lists preserved folders and reports
`no lab packets`. Keep that output private.

Leave `lab.driveQuotaTestAccount` unset for this run. The owner handles the full-storage legs. Record
COULD NOT VERIFY until owner evidence is available. The Drive clipboard is account-wide. On this account, record
live clipboard write and replacement legs as COULD NOT VERIFY.

Removing Google app access or clicking Sign out can also sign out the owner's other devices. Run either step
only while the owner is present and consents, including during cleanup.

## 5. Check

On MARK, first confirm target selection offline with `pwsh -NoProfile -File scripts\exchange-lab\Invoke-LabSmoke.ps1 -SelfTest`, then run `pwsh -NoProfile -File scripts\exchange-lab\Invoke-LabSmoke.ps1 -Enroll`. The lab agent joins `lab-main` with a device name of its own and asks every expected External-control target for its status, while observing non-target `adb` nodes (such as the FastMediaSorter watch) through `adb`. PASS means the lab is alive; COULD NOT VERIFY names the targets that did not answer (or an explicitly requested `adb`-observed watch that is not attached). While only part of the lab is set up, `-Nodes SZAMEDIA,phone,watch` or `-Nodes avd-phone,avd-watch` checks those External-control targets through the exchange and the watch through `adb`; the verdict line names the other expected targets as not checked.
