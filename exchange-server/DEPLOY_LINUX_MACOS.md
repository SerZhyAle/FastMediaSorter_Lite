# Run your own Media Exchange Server on Linux or macOS

Step-by-step guide (text only, no pictures yet). Not published: the server's shipping gate is shut
(FMSWIN-0903). The archives come from `package-unix.ps1`; their short version is `package/unix/README.txt`.

What you get: your own server that your phone, your PCs and the web app sign in to, so they reach
each other from home or from outside. What your devices share stays encrypted between them.

## 1. Check your computer

- **Linux:** 64-bit x86 (`amd64`) or 64-bit ARM (`arm64`, e.g. Raspberry Pi 4/5 with a 64-bit
  system), with systemd (Ubuntu, Debian, Fedora, Raspberry Pi OS and most others). Run `uname -m`:
  `x86_64` means amd64, `aarch64` means arm64.
- **macOS:** 12 Monterey or later. Apple menu - About This Mac: "Apple M.." means arm64,
  "Intel" means amd64.

## 2. Download the archive

Take the file whose name ends in your system and processor:

| System | Archive |
| --- | --- |
| Linux, x86 | `fms-exchange-server-<version>-linux-amd64.tar.gz` |
| Linux, ARM | `fms-exchange-server-<version>-linux-arm64.tar.gz` |
| Mac, Apple silicon | `fms-exchange-server-<version>-darwin-arm64.tar.gz` |
| Mac, Intel | `fms-exchange-server-<version>-darwin-amd64.tar.gz` |

Optional check: `sha256sum <archive>` (macOS: `shasum -a 256 <archive>`) must print the same text as
the `.sha256` file next to it.

## 3. Install

Open a terminal in the folder with the archive.

Linux:

    tar -xzf fms-exchange-server-*-linux-amd64.tar.gz
    cd fms-exchange-server-*-linux-amd64
    sudo sh install.sh

macOS (Terminal, no sudo):

    tar -xzf fms-exchange-server-*-darwin-arm64.tar.gz
    cd fms-exchange-server-*-darwin-arm64
    sh install.sh

The installer:

1. asks for the login of your first account (Enter takes `me`);
2. prints that account's password **once** - write it down;
3. starts the server and prints its address and the certificate fingerprint (`SHA256:..`).

Useful options: `--account <login>` (no question), `--endpoint <host:port>` (the address devices use
from outside), `--web-dir <folder>` (serve the web app, step 6).

Where things go:

| | Linux | macOS |
| --- | --- | --- |
| Runs as | service `fms-exchange-server`, user `fms-exchange`, starts with the computer | runs while you are signed in, starts at sign-in |
| Data | `/var/lib/fms-exchange` | `~/.config/fms-exchange` |
| Helper | `/usr/local/bin/fms-exchange` | `~/.local/bin/fms-exchange` |
| Log | `journalctl -u fms-exchange-server` | `~/Library/Logs/fms-exchange-server.log` |

## 4. Check that it runs

- Linux: `systemctl is-active fms-exchange-server` prints `active`.
- macOS: `launchctl print gui/$(id -u)/ua.od.sza.fms-exchange-server` shows `state = running`.
- Both: `fms-exchange inspect` prints the address, port 22022 and the fingerprint.

## 5. Let your devices reach it

1. Open TCP port 22022 in this computer's firewall (Ubuntu: `sudo ufw allow 22022/tcp`; a Mac with
   its firewall on asks - allow `fms-exchange-server`).
2. From outside your home network: forward TCP port 22022 on your router to this computer, then
   `fms-exchange set-endpoint <your-public-name-or-address>:22022` and restart the server (step 7).
3. On each device add the server: address, port 22022, login and password. Compare the fingerprint
   the device shows with the one from `fms-exchange inspect` - they must be the same.
   `fms-exchange connection-string` prints a text the apps accept instead of typing.

## 6. Serve the web app from your server

Put the web app files in a folder the server can read, then:

    fms-exchange admin set --web-dir <folder>

and restart (step 7). Open `https://<address>:22022/` in a browser. The browser warns about the
certificate the first time: the server signs its own; check the fingerprint and accept it.

## 7. Everyday commands

    fms-exchange account add <login> --generate     another account
    fms-exchange account list
    fms-exchange device list <login>
    fms-exchange --help                             every command

Settings apply at the next start:

- Linux: `sudo systemctl restart fms-exchange-server`
- macOS: `launchctl kickstart -k gui/$(id -u)/ua.od.sza.fms-exchange-server`

## 8. Upgrade and remove

- Upgrade: unpack the new archive and run `install.sh` again - accounts, devices and the certificate stay.
- Remove: `sudo sh uninstall.sh` (Linux) or `sh uninstall.sh` (macOS). Data stays unless you add
  `--purge`; then every device must be added again, because the certificate goes too.

## 9. If something goes wrong

- "command not found: fms-exchange" on a Mac: open a new Terminal, or add `~/.local/bin` to `PATH`.
- macOS says the program cannot be opened: run `install.sh` again - it clears the download mark of
  the installed copy (the archive is not notarized).
- A device cannot connect: check the port in the firewall and on the router, and that the device
  uses the address from `set-endpoint`.
- The server does not start: read the log (table in step 3).
