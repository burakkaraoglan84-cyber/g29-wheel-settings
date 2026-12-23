#!/bin/sh
# Uygulamayı yalnızca bu kullanıcı için kurar / Installs for this user only.
# Kaldırmak / uninstall: ./install.sh --uninstall
set -e
cd "$(dirname "$0")"
data="${XDG_DATA_HOME:-$HOME/.local/share}"
app="$data/g29-wheel-settings/g29_wheel_settings.py"
desktop="$data/applications/g29-wheel-settings.desktop"
icon="$data/icons/hicolor/scalable/apps/g29-wheel-settings.svg"
if [ "$1" = "--uninstall" ]; then
    rm -f "$app" "$desktop" "$icon"
    rmdir "$(dirname "$app")" 2>/dev/null || true
    echo "Kaldırıldı / Uninstalled"
    exit 0
fi
if ! python3 -c 'import gi; gi.require_version("Gtk", "3.0"); from gi.repository import Gtk' 2>/dev/null; then
    echo "Önce şunu kur / Install this first:"
    echo "  Fedora:               sudo dnf install python3-gobject gtk3"
    echo "  Arch:                 sudo pacman -S python-gobject python-cairo gtk3"
    echo "  Ubuntu, Mint, Debian: sudo apt install python3-gi python3-gi-cairo gir1.2-gtk-3.0"
    exit 1
fi
mkdir -p "$(dirname "$app")" "$(dirname "$desktop")" "$(dirname "$icon")"
cp g29_wheel_settings.py "$app"
chmod 755 "$app"
cp g29-wheel-settings.svg "$icon"
sed "s|^Exec=.*|Exec=python3 \"$app\"|" g29-wheel-settings.desktop > "$desktop"
echo "Kuruldu / Installed: G29 Wheel Settings"
