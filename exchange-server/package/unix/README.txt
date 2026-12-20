Media Exchange Server for Linux and macOS (fms-exchange-server)
================================================================

WHAT IT IS

Your own exchange server for the Fast Media Sorter apps: your phone, your PCs and the web app sign
in to it and reach each other through it, from home or from outside. The server passes bytes along;
what your devices share stays encrypted between them.

Linux: 64-bit x86 (amd64) or 64-bit ARM (arm64, e.g. Raspberry Pi 4/5 with a 64-bit system), with
systemd. macOS: 12 Monterey or later, Intel (amd64) or Apple silicon (arm64).
Pick the archive whose name ends in your system and processor.


INSTALL (about two minutes)

Linux - in a terminal, in the folder where the archive is:

    tar -xzf fms-exchange-server-*-linux-amd64.tar.gz
    cd fms-exchange-server-*-linux-amd64
    sudo sh install.sh

macOS - in Terminal, in the folder where the archive is (no sudo):

    tar -xzf fms-exchange-server-*-darwin-arm64.tar.gz
    cd fms-exchange-server-*-darwin-arm64
    sh install.sh

install.sh asks for the login of your first account (Enter takes "me"), creates it, and prints
its password ONCE - write it down. It then starts the server and prints its address and the
certificate fingerprint ("SHA256:.."). Options:

    --account <login>       the first account's login, without the question
    --endpoint <host:port>  the address your devices use from outside (a name or your router's
                            public address, port 22022); needed for connection strings
    --web-dir <folder>      a folder with the web app files, served by this server at
                            https://<address>:22022/

Running install.sh again upgrades the program and keeps every account, device and the certificate.

Linux: a service "fms-exchange-server" runs as the system user fms-exchange, starts with the
computer, keeps its data in /var/lib/fms-exchange. macOS: the server runs while you are signed in,
starts at sign-in, keeps its data in ~/.config/fms-exchange, logs to
~/Library/Logs/fms-exchange-server.log.


AFTER INSTALLING

1. Open TCP port 22022 in the firewall of this computer
   (Ubuntu: sudo ufw allow 22022/tcp; on a Mac with its firewall on, allow fms-exchange-server when macOS asks).
2. For devices outside your home network, forward TCP port 22022 on your router to this computer
   and run:  fms-exchange set-endpoint <your-public-name-or-address>:22022
   then restart the server (below).
3. On each device, add the server with its address, port 22022, your login and password, and check
   that the fingerprint it shows is the one install.sh printed (fms-exchange inspect shows it again).
   fms-exchange connection-string prints a text the apps can paste instead of typing.


EVERYDAY COMMANDS

fms-exchange is the helper install.sh puts next to the server (Linux: /usr/local/bin, it asks for
sudo by itself; macOS: ~/.local/bin).

    fms-exchange inspect                      address, port, fingerprint, counts
    fms-exchange account add <login> --generate
    fms-exchange account list
    fms-exchange device list <login>
    fms-exchange --help                       every command

Settings changed with set-endpoint, set-listen or admin set apply at the next start:

    Linux:  sudo systemctl restart fms-exchange-server
            sudo systemctl status fms-exchange-server       journalctl -u fms-exchange-server
    macOS:  launchctl kickstart -k gui/$(id -u)/ua.od.sza.fms-exchange-server


REMOVE

    Linux:  sudo sh uninstall.sh          macOS:  sh uninstall.sh

The data stays unless you add --purge. Deleting it removes every account, and every device has to
be added again, because the server's certificate goes with it.
