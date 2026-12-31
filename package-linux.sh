#!/usr/bin/env bash
# Build the Linux installer you can double-click (Ubuntu, Debian, Mint): publish/installer/copybara_<version>_amd64.deb
# Your pile is in your own data folder, so installing, updating or removing the package never touches it.
set -euo pipefail
umask 022
cd "$(dirname "$0")"
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' src/CopyBara/CopyBara.csproj)
./build-linux.sh
root=publish/deb
rm -rf "$root" && mkdir -p "$root/DEBIAN" publish/installer
install -Dm755 publish/linux-x64/CopyBara "$root/usr/bin/copybara"
install -Dm644 icon.svg "$root/usr/share/icons/hicolor/scalable/apps/copybara.svg"
install -Dm644 src/CopyBara/icon.png "$root/usr/share/icons/hicolor/256x256/apps/copybara.png"
install -d "$root/usr/share/applications"
printf '[Desktop Entry]\nType=Application\nName=CopyBara\nComment=Keeps what you want to paste later\nExec=/usr/bin/copybara\nIcon=copybara\nCategories=Utility;\nStartupWMClass=CopyBara\n' > "$root/usr/share/applications/copybara.desktop"
cat > "$root/DEBIAN/control" <<CONTROL
Package: copybara
Version: $version
Section: utils
Priority: optional
Architecture: amd64
Maintainer: itsyBIT <noreply@itsybit.se>
Installed-Size: $(du -sk "$root/usr" | cut -f1)
Depends: libc6, libstdc++6, libx11-6, libxext6, libice6, libsm6, libfontconfig1, libicu78 | libicu76 | libicu74 | libicu72 | libicu70
Homepage: https://apps.itsybit.se/copybara/
Description: Keeps what you want to paste later
 A capybara in the corner of your screen that keeps texts and pictures until
 you need them. It only keeps what you give it, and nothing leaves the computer.
CONTROL
dpkg-deb --root-owner-group --build "$root" "publish/installer/copybara_${version}_amd64.deb"
