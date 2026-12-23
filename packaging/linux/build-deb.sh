#!/usr/bin/env bash
# Builds the Debian package.
# Usage: build-deb.sh <directory with the published programs> <version> <output directory>
set -euo pipefail

programs=$1
version=$2
output=$3
here=$(cd "$(dirname "$0")" && pwd)
# "1.0.0-beta" comes before "1.0.0", which Debian writes with a tilde.
debian_version=${version/-/\~}
package=$(mktemp -d)
trap 'rm -rf "$package"' EXIT
umask 022

install -d "$package"/{DEBIAN,etc/secuvara,usr/bin,usr/lib/secuvara,usr/lib/systemd/system,usr/share/doc/secuvara}
cp -r --no-preserve=mode "$programs/." "$package/usr/lib/secuvara"
chmod 755 "$package"/usr/lib/secuvara/{secuvara,secuvara-server,secuvara-sensor}
ln -s ../lib/secuvara/secuvara "$package/usr/bin/secuvara"
install -m 644 "$here"/*.service "$package/usr/lib/systemd/system"
install -m 644 "$here/../../LICENSE" "$package/usr/share/doc/secuvara/copyright"

size=$(du -sk --exclude=DEBIAN "$package" | cut -f1)
sed -e "s/@VERSION@/$debian_version/" -e "s/@SIZE@/$size/" "$here/debian/control" > "$package/DEBIAN/control"
install -m 644 "$here/debian/templates" "$package/DEBIAN/templates"
install -m 755 "$here"/debian/{postinst,prerm,postrm} "$package/DEBIAN"

mkdir -p "$output"
dpkg-deb --root-owner-group -Zxz --build "$package" "$output/secuvara_${debian_version}_amd64.deb"
