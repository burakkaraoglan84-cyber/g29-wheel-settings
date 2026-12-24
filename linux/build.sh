#!/bin/sh
# Builds the .deb (Ubuntu, Mint, Debian) and .tar.gz (other distributions) into build/.
set -e
cd "$(dirname "$0")"
version="${1:-1.2.0}"
out=../build
root="$out/deb"
rm -rf "$root" "$out/g29-wheel-settings-$version"
install -Dm755 g29_wheel_settings.py "$root/usr/bin/g29-wheel-settings"
install -Dm644 g29-wheel-settings.desktop "$root/usr/share/applications/g29-wheel-settings.desktop"
install -Dm644 g29-wheel-settings.svg "$root/usr/share/icons/hicolor/scalable/apps/g29-wheel-settings.svg"
install -Dm644 70-g29-wheel-settings.rules "$root/lib/udev/rules.d/70-g29-wheel-settings.rules"
install -Dm644 ../LICENSE "$root/usr/share/doc/g29-wheel-settings/copyright"
mkdir -p "$root/DEBIAN"
cat > "$root/DEBIAN/control" <<C
Package: g29-wheel-settings
Version: $version
Architecture: all
Maintainer: burakkaraoglan84-cyber <281276804+burakkaraoglan84-cyber@users.noreply.github.com>
Depends: python3 (>= 3.8), python3-gi, python3-gi-cairo, gir1.2-gtk-3.0, udev
Section: utils
Priority: optional
Homepage: https://github.com/burakkaraoglan84-cyber/g29-wheel-settings
Description: Settings app for the Logitech G29 racing wheel
 Adjusts centering stiffness, damping, friction and rotation range,
 with saved profiles, in English and Turkish. Unofficial.
C
cat > "$root/DEBIAN/postinst" <<'C'
#!/bin/sh
set -e
if [ "$1" = configure ] && [ -d /run/udev ]; then
    udevadm control --reload || true
    udevadm trigger --action=add --subsystem-match=hidraw || true
fi
C
chmod 755 "$root/DEBIAN/postinst"
dpkg-deb --root-owner-group -Zxz --build "$root" "$out/g29-wheel-settings_${version}_all.deb"
dir="$out/g29-wheel-settings-$version"
mkdir -p "$dir"
cp g29_wheel_settings.py g29-wheel-settings.desktop g29-wheel-settings.svg install.sh ../LICENSE "$dir/"
chmod 755 "$dir/install.sh" "$dir/g29_wheel_settings.py"
tar -C "$out" --owner=0 --group=0 -czf "$out/g29-wheel-settings-$version-linux.tar.gz" "g29-wheel-settings-$version"
