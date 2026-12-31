#!/usr/bin/env bash
# Build the downloads and the page into publish/site. With --upload, put them on https://apps.itsybit.se/copybara/
set -euo pipefail
cd "$(dirname "$0")"
out=publish/site
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' src/CopyBara/CopyBara.csproj)
deb="copybara_${version}_amd64.deb"; tar=copybara-linux-x64.tar.gz
rm -rf shots
SHOTS=$PWD/shots dotnet test --nologo -v quiet
./package-linux.sh
rm -rf "$out" publish/copybara && mkdir -p "$out" publish/copybara
cp publish/linux-x64/CopyBara install.sh icon.svg publish/copybara/
tar -C publish --owner=0 --group=0 --numeric-owner -czf "$out/$tar" copybara
cp "publish/installer/$deb" icon.svg site/web.config "$out/"
# The bubble over the pile, as it is on a screen: both end at the right edge.
ffmpeg -loglevel error -y -i shots/page-bubble.png -i shots/page-pile.png \
  -filter_complex "[1]pad=720:ih:120:0:0xD3E9DF[pile];[0][pile]vstack" -frames:v 1 "$out/pile.png"
height=$(ffprobe -v error -show_entries stream=height -of csv=p=0 "$out/pile.png")
mb() { echo $(( ($(stat -c %s "$1") + 500000) / 1000000 )); }
sum() { sha256sum "$1" | cut -d' ' -f1; }
sed -e "s/@VERSION@/$version/g" -e "s/@PILEHEIGHT@/$height/" \
  -e "s/@DEBSIZE@/$(mb "$out/$deb")/" -e "s/@TARSIZE@/$(mb "$out/$tar")/" \
  -e "s/@DEBSUM@/$(sum "$out/$deb")/" -e "s/@TARSUM@/$(sum "$out/$tar")/" \
  site/index.html > "$out/index.html"
ls -lh "$out"
[ "${1:-}" = "--upload" ] || exit 0

# The page goes last, so it never names files that aren't there yet.
set -a; . ~/.secrets/ftp.env; set +a
up() { printf 'user = "%s:%s"\n' "$FTP_USERNAME" "$FTP_PASSWORD" |
  curl -sS --ssl --ftp-create-dirs -K - -T "$out/$1" "ftp://${FTP_SERVER#ftp://}/apps/copybara/$1" && echo "uploaded $1"; }
up web.config
up icon.svg
up "$deb" & a=$!
up "$tar" & b=$!
up pile.png
wait $a; wait $b
up index.html
