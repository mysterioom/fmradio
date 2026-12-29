#!/usr/bin/env bash
set -euo pipefail

version=${1:?Supply a version tag such as v0.3.0-alpha}
[[ $version =~ ^v[0-9]+\.[0-9]+\.[0-9]+(-[a-zA-Z0-9.-]+)?$ ]] || exit 2
out="$PWD/release/$version"
mkdir -p "$out"
work=$(mktemp -d)
for rid in win-x64 linux-x64 osx-x64 osx-arm64; do
    name="FMRadio-$version-$rid"
    dir="$work/$rid"
    dotnet publish Desktop -m:1 -c Release -r "$rid" --self-contained true \
        -p:Version="${version#v}" -p:DebugType=None -o "$dir"
    cp -R README.md NOTICE.txt docs "$dir/"
    if [[ $rid == win-* ]]; then
        test -s "$dir/FMRadio.exe"
    else
        chmod +x "$dir/FMRadio"
        if [[ -n ${DAB_DIR:-} ]]; then
            cp "$DAB_DIR/dab-$rid/"{welle-cli,COPYING-welle.txt,welle-source.tar.gz} "$dir/"
            chmod +x "$dir/welle-cli"
        fi
    fi
    if [[ $rid == linux-* ]]; then
        tar -czf "$out/$name.tar.gz" -C "$dir" .
    else
        (cd "$dir" && zip -qr "$work/$name.zip" .)
        mv "$work/$name.zip" "$out/"
    fi
done
cd "$out"
sha256sum FMRadio-"$version"-*.zip FMRadio-"$version"-*.tar.gz > SHA256SUMS.txt
sha256sum -c SHA256SUMS.txt
