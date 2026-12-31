#!/usr/bin/env bash
# Linux: put CopyBara in your app menu (building it first when run from the source). No sudo. ./install.sh --remove takes it away.
set -euo pipefail
cd "$(dirname "$0")"
bin="$HOME/.local/bin/copybara"
data="${XDG_DATA_HOME:-$HOME/.local/share}"
menu="$data/applications/copybara.desktop"
icon="$data/icons/hicolor/scalable/apps/copybara.svg"
if [ "${1:-}" = "--remove" ]; then
  rm -f "$bin" "$menu" "$icon" "${XDG_CONFIG_HOME:-$HOME/.config}/autostart/copybara.desktop"
  echo "Removed. Your pile is still in $data/CopyBara"
  exit
fi
if [ -f CopyBara ]; then built=CopyBara; else ./build-linux.sh; built=publish/linux-x64/CopyBara; fi
install -D "$built" "$bin.new" && mv "$bin.new" "$bin"
install -Dm644 icon.svg "$icon"
mkdir -p "$(dirname "$menu")"
printf '[Desktop Entry]\nType=Application\nName=CopyBara\nComment=Keeps what you want to paste later\nExec="%s"\nIcon=copybara\nCategories=Utility;\nStartupWMClass=CopyBara\n' "$bin" > "$menu"
echo "Installed. Open \"CopyBara\" from your app menu, or run: $bin"
