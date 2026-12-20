#!/bin/sh
# Installs the Media Exchange Server (fms-exchange-server) from this unpacked folder.
#
#   Linux:  sudo sh install.sh [--account <login>] [--endpoint <host:port>] [--web-dir <dir>]
#           a systemd service "fms-exchange-server" under the system user fms-exchange,
#           data in /var/lib/fms-exchange, the helper command "fms-exchange" for administration.
#   macOS:  sh install.sh [--account <login>] [--endpoint <host:port>] [--web-dir <dir>]
#           (no sudo) a LaunchAgent of the signed-in user, data in ~/.config/fms-exchange,
#           the helper command ~/.local/bin/fms-exchange.
#
# Running it again upgrades the program and keeps the data, the accounts and the certificate.
# Exit codes: 0 installed; 1 a step failed; 2 usage.
set -eu

HERE=$(cd "$(dirname "$0")" && pwd)
PROG=fms-exchange-server
LABEL=ua.od.sza.fms-exchange-server
ACCOUNT=""
ENDPOINT=""
WEBDIR=""

fail() { echo "install: $*" >&2; exit 1; }
usage() { echo "usage: sh install.sh [--account <login>] [--endpoint <host:port>] [--web-dir <dir>]" >&2; exit 2; }

while [ $# -gt 0 ]; do
    case "$1" in
        --account)  [ $# -ge 2 ] || usage; ACCOUNT=$2; shift 2 ;;
        --endpoint) [ $# -ge 2 ] || usage; ENDPOINT=$2; shift 2 ;;
        --web-dir)  [ $# -ge 2 ] || usage; WEBDIR=$2; shift 2 ;;
        -h|--help)  usage ;;
        *) echo "install: unknown option $1" >&2; usage ;;
    esac
done

[ -f "$HERE/$PROG" ] || fail "$PROG is not next to install.sh - unpack the whole archive first"

if [ -n "$WEBDIR" ]; then
    [ -d "$WEBDIR" ] || fail "--web-dir $WEBDIR is not a folder"
    WEBDIR=$(cd "$WEBDIR" && pwd)
fi

# First account: the server refuses to start without one. Ask for a login when none was given.
pick_account() {
    if [ -z "$ACCOUNT" ]; then
        if [ -t 0 ]; then
            printf 'Login of your first account [me]: '
            read -r ACCOUNT || ACCOUNT=""
        fi
        [ -n "$ACCOUNT" ] || ACCOUNT=me
    fi
}

# Everything after the program is in place: config, certificate, account, settings. $1 = helper command.
configure() {
    adm=$1
    "$adm" inspect --init >/dev/null || fail "could not create the configuration"
    if [ "$("$adm" account list --json | tr -d ' \n\r\t')" = "[]" ]; then
        pick_account
        echo
        echo "Creating the account \"$ACCOUNT\". Write the password down - it is shown only now:"
        "$adm" account add "$ACCOUNT" --generate || fail "could not create the account $ACCOUNT"
        echo
    fi
    if [ -n "$ENDPOINT" ]; then
        "$adm" set-endpoint "$ENDPOINT" >/dev/null || fail "could not set the public address $ENDPOINT"
    fi
    if [ -n "$WEBDIR" ]; then
        "$adm" admin set --web-dir "$WEBDIR" >/dev/null || fail "could not set the web folder $WEBDIR"
    fi
}

summary() {
    adm=$1
    echo
    echo "The Media Exchange Server is running."
    "$adm" inspect | grep -E '"(dataDir|fingerprint|listen|publicEndpoint)"' || true
    echo
    echo "Next: open port 22022 (TCP) in the firewall, then connect your devices."
    echo "  $adm connection-string     the text a device pastes to join (needs set-endpoint first)"
    echo "  $adm account add <login>   another account"
    echo "  $adm --help                every command"
}

install_linux() {
    [ "$(id -u)" -eq 0 ] || fail "run it with sudo: sudo sh install.sh"
    command -v systemctl >/dev/null 2>&1 || fail "systemd is not found; run $PROG serve by hand (see README.txt)"
    DATA=/var/lib/fms-exchange
    BIN=/usr/local/bin/$PROG
    ADM=/usr/local/bin/fms-exchange
    UNIT=/etc/systemd/system/$PROG.service

    if systemctl is-active --quiet "$PROG" 2>/dev/null; then
        systemctl stop "$PROG"
    fi
    install -m 0755 "$HERE/$PROG" "$BIN"

    if ! id fms-exchange >/dev/null 2>&1; then
        if command -v useradd >/dev/null 2>&1; then
            useradd --system --home-dir "$DATA" --no-create-home --shell /usr/sbin/nologin fms-exchange
        elif command -v adduser >/dev/null 2>&1; then
            adduser -S -D -H -h "$DATA" -s /sbin/nologin fms-exchange
        else
            fail "cannot create the system user fms-exchange (no useradd or adduser)"
        fi
    fi
    install -d -m 0700 -o fms-exchange -g "$(id -gn fms-exchange)" "$DATA"

    install -m 0755 "$HERE/fms-exchange" "$ADM"
    install -m 0644 "$HERE/$PROG.service" "$UNIT"
    systemctl daemon-reload

    configure "$ADM"

    systemctl enable "$PROG" >/dev/null 2>&1
    systemctl start "$PROG" || fail "the service did not start: journalctl -u $PROG"
    summary fms-exchange
}

install_macos() {
    [ "$(id -u)" -ne 0 ] || fail "run it without sudo: the server runs as your own user on macOS"
    BINDIR=$HOME/.local/bin
    BIN=$BINDIR/$PROG
    ADM=$BINDIR/fms-exchange
    AGENTS=$HOME/Library/LaunchAgents
    PLIST=$AGENTS/$LABEL.plist
    LOGS=$HOME/Library/Logs
    DOMAIN=gui/$(id -u)

    launchctl bootout "$DOMAIN/$LABEL" >/dev/null 2>&1 || true
    mkdir -p "$BINDIR" "$AGENTS" "$LOGS"
    install -m 0755 "$HERE/$PROG" "$BIN"
    # The archive is not notarized: a copy downloaded by a browser carries the quarantine mark,
    # which would stop launchd from starting it. This removes the mark from the installed copy only.
    xattr -d com.apple.quarantine "$BIN" >/dev/null 2>&1 || true

    sed "s|@BIN@|$BIN|" "$HERE/fms-exchange.macos" > "$ADM"
    chmod 0755 "$ADM"
    sed -e "s|@BIN@|$BIN|g" -e "s|@LOGS@|$LOGS|g" -e "s|@LABEL@|$LABEL|g" "$HERE/$LABEL.plist" > "$PLIST"

    configure "$ADM"

    launchctl bootstrap "$DOMAIN" "$PLIST" || launchctl load -w "$PLIST" || fail "launchctl could not start $PLIST"
    summary "$ADM"
    case ":$PATH:" in *":$BINDIR:"*) ;; *) echo "  ($BINDIR is not on your PATH: type the full path, or add it)";; esac
}

case "$(uname -s)" in
    Linux)  install_linux ;;
    Darwin) install_macos ;;
    *) fail "unsupported system $(uname -s)" ;;
esac
