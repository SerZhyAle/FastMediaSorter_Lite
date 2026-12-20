#!/bin/sh
# Removes the Media Exchange Server installed by install.sh.
#   Linux:  sudo sh uninstall.sh [--purge]
#   macOS:  sh uninstall.sh [--purge]
# Without --purge the data folder (accounts, devices, the certificate your devices pinned) stays,
# so a later install.sh brings the same server back. --purge deletes it for good.
# Exit codes: 0 removed; 1 a step failed; 2 usage.
set -eu

PROG=fms-exchange-server
LABEL=ua.od.sza.fms-exchange-server
PURGE=0
case "${1:-}" in
    "") ;;
    --purge) PURGE=1 ;;
    *) echo "usage: sh uninstall.sh [--purge]" >&2; exit 2 ;;
esac

fail() { echo "uninstall: $*" >&2; exit 1; }

case "$(uname -s)" in
    Linux)
        [ "$(id -u)" -eq 0 ] || fail "run it with sudo: sudo sh uninstall.sh"
        if command -v systemctl >/dev/null 2>&1; then
            systemctl disable --now "$PROG" >/dev/null 2>&1 || true
            rm -f "/etc/systemd/system/$PROG.service"
            systemctl daemon-reload
        fi
        rm -f "/usr/local/bin/$PROG" /usr/local/bin/fms-exchange
        if [ "$PURGE" -eq 1 ]; then
            rm -rf /var/lib/fms-exchange
            if id fms-exchange >/dev/null 2>&1; then
                userdel fms-exchange 2>/dev/null || deluser fms-exchange 2>/dev/null || true
            fi
            echo "Removed, data deleted."
        else
            echo "Removed. The data stays in /var/lib/fms-exchange (sudo sh uninstall.sh --purge deletes it)."
        fi
        ;;
    Darwin)
        [ "$(id -u)" -ne 0 ] || fail "run it without sudo"
        launchctl bootout "gui/$(id -u)/$LABEL" >/dev/null 2>&1 || launchctl unload "$HOME/Library/LaunchAgents/$LABEL.plist" >/dev/null 2>&1 || true
        rm -f "$HOME/Library/LaunchAgents/$LABEL.plist" "$HOME/.local/bin/$PROG" "$HOME/.local/bin/fms-exchange"
        if [ "$PURGE" -eq 1 ]; then
            rm -rf "$HOME/.config/fms-exchange"
            echo "Removed, data deleted."
        else
            echo "Removed. The data stays in ~/.config/fms-exchange (sh uninstall.sh --purge deletes it)."
        fi
        ;;
    *) fail "unsupported system $(uname -s)" ;;
esac
