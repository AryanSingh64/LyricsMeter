#!/usr/bin/env sh
set -eu

SCRIPT_DIR="$(CDPATH='' cd -- "$(dirname -- "$0")" && pwd)"
cd "$SCRIPT_DIR"

USER_INSTALL=0
PREFIX="/usr/local"

for arg in "$@"; do
    case "$arg" in
        --user)
            USER_INSTALL=1
            PREFIX="$HOME/.local"
            ;;
        -h|--help)
            cat <<EOF
LyricsMeter Linux Installer

Usage: ./install.sh [--user]
  --user    Install to ~/.local/bin and ~/.local/share/applications (no sudo)
EOF
            exit 0
            ;;
        *)
            echo "Unknown option: $arg" >&2
            exit 1
            ;;
    esac
done

if [ -f lyricsmeter.c ]; then
    make
fi
install_files() {
    "$@" install -Dm755 lyricsmeter "$PREFIX/bin/lyricsmeter"
    "$@" install -Dm755 lyricsmeter-media "$PREFIX/bin/lyricsmeter-media"
    "$@" install -Dm644 lyricsmeter.desktop "$PREFIX/share/applications/lyricsmeter.desktop"
}
if [ "$USER_INSTALL" -eq 1 ] || [ "$(id -u)" -eq 0 ]; then
    install_files
else
    install_files sudo
fi

echo ""
echo "Installed: $PREFIX/bin/lyricsmeter"
echo "Run 'lyricsmeter --tui' for live terminal monitor, or 'lyricsmeter --waybar' for Waybar."
