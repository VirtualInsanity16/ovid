#!/usr/bin/env bash
# Builds dist/ovid_<version>_<arch>.deb. Needs the .NET 10 SDK and dpkg-deb.
# Usage: scripts/build-deb.sh [amd64|arm64]   (default: amd64)
set -euo pipefail
cd "$(dirname "$0")/.."

ARCH="${1:-amd64}"
case "$ARCH" in
  amd64) RID=linux-x64 ;;
  arm64) RID=linux-arm64 ;;
  *) echo "Unknown architecture $ARCH (use amd64 or arm64)"; exit 1 ;;
esac
VERSION=$(sed -n 's|.*<Version>\(.*\)</Version>.*|\1|p' src/Ovid/Ovid.csproj)

dotnet test tests/Ovid.Tests

STAGE="dist/deb/ovid_${VERSION}_${ARCH}"
rm -rf "$STAGE"
dotnet publish src/Ovid/Ovid.csproj -c Release -r "$RID" -o "dist/publish-$RID"

install -Dm755 "dist/publish-$RID/ovid" "$STAGE/usr/lib/ovid/ovid"
mkdir -p "$STAGE/usr/bin"
ln -s ../lib/ovid/ovid "$STAGE/usr/bin/ovid"
install -Dm644 packaging/ovid.desktop "$STAGE/usr/share/applications/ovid.desktop"
install -Dm644 packaging/ovid.svg "$STAGE/usr/share/icons/hicolor/scalable/apps/ovid.svg"
for d in packaging/icons/*/; do
  size=$(basename "$d")
  install -Dm644 "$d/ovid.png" "$STAGE/usr/share/icons/hicolor/$size/apps/ovid.png"
done
install -Dm644 README.md "$STAGE/usr/share/doc/ovid/README.md"
for f in src/Ovid/Fonts/*.txt; do install -Dm644 "$f" "$STAGE/usr/share/doc/ovid/fonts/$(basename "$f")"; done
cat > "$STAGE/usr/share/doc/ovid/copyright" <<COPYRIGHT
Format: https://www.debian.org/doc/packaging-manuals/copyright-format/1.0/
Upstream-Name: Ovid

Files: usr/lib/ovid/ovid
Comment: Self-contained .NET application. Bundled fonts: Courier Prime, VT323 and Liberation Serif,
 all under the SIL Open Font License 1.1 (texts in /usr/share/doc/ovid/fonts/).
COPYRIGHT

SIZE_KB=$(du -sk "$STAGE" | cut -f1)
mkdir -p "$STAGE/DEBIAN"
cat > "$STAGE/DEBIAN/control" <<CONTROL
Package: ovid
Version: $VERSION
Section: editors
Priority: optional
Architecture: $ARCH
Installed-Size: $SIZE_KB
Depends: libgtk-3-0t64 | libgtk-3-0, libfontconfig1, libc6, libstdc++6, libgcc-s1
Maintainer: VirtualInsanity16 <98051455+VirtualInsanity16@users.noreply.github.com>
Homepage: https://github.com/VirtualInsanity16/ovid
Description: distraction-free, full-screen green-terminal writing app
 Ovid fills the whole screen with an old green-phosphor terminal look and
 nothing else: a blinking block cursor, three fonts, bold, italic and
 underline. Documents are saved as RTF in ~/Documents/Ovid (the folder can
 be changed), with autosave every 5 minutes. Press Ctrl+Q to quit.
CONTROL

# Refresh the menu and icon caches after install/removal (both are optional tools).
for script in postinst postrm; do
  cat > "$STAGE/DEBIAN/$script" <<'HOOK'
#!/bin/sh
set -e
if command -v update-desktop-database >/dev/null 2>&1; then update-desktop-database -q /usr/share/applications || true; fi
if command -v gtk-update-icon-cache >/dev/null 2>&1; then gtk-update-icon-cache -q -t -f /usr/share/icons/hicolor || true; fi
exit 0
HOOK
  chmod 755 "$STAGE/DEBIAN/$script"
done

DEB="dist/ovid_${VERSION}_${ARCH}.deb"
dpkg-deb --root-owner-group -Zxz --build "$STAGE" "$DEB"
echo "Built $DEB"
