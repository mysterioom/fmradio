#!/usr/bin/env bash
# Build the standalone GPL decoder without the Qt frontend.
set -euo pipefail
revision=13563f4c022ed515ef0587927ca7d89d77ab5ca2
out=${1:?Supply an output directory}
mkdir -p "$out"
work=$(mktemp -d)
git init -q "$work/source"
git -C "$work/source" fetch --quiet --depth=1 https://github.com/AlbrechtL/welle.io.git "$revision"
git -C "$work/source" checkout --quiet --detach "$revision"

# The radio only connects locally. Do not expose control or audio on the LAN.
socket="$work/source/src/various/Socket.cpp"
sed "1i\\
// Modified by FM Radio on $(date -u +%F) to bind only to localhost.
s/htons(INADDR_ANY)/htonl(INADDR_LOOPBACK)/" "$socket" > "$work/socket.cpp"
grep -q 'htonl(INADDR_LOOPBACK)' "$work/socket.cpp"
mv "$work/socket.cpp" "$socket"

if [[ $(uname) == Darwin ]]; then
    export CMAKE_PREFIX_PATH="$(brew --prefix)"
    export CXXFLAGS="-I$(brew --prefix)/include"
fi

cmake -S "$work/source" -B "$work/build" -DCMAKE_BUILD_TYPE=Release \
    -DBUILD_WELLE_IO=OFF -DBUILD_WELLE_CLI=ON -DWITH_APP_BUNDLE=OFF \
    -DAIRSPY=OFF -DV4L2_SDR=OFF -DRTLSDR=ON -DKISS_FFT=ON \
    -DCMAKE_DISABLE_FIND_PACKAGE_ALSA=ON
cmake --build "$work/build" --target welle-cli --parallel 3
install -m 755 "$work/build/welle-cli" "$out/welle-cli"
# Upstream returns 1 for help. Check the actual output to catch loader failures.
"$out/welle-cli" -h > "$work/help" 2>&1 || test "$?" -eq 1
grep -q 'Usage: welle-cli' "$work/help"

# Include the exact patched source and build instructions with each binary.
cp "$work/source/COPYING" "$out/COPYING-welle.txt"
cp "$0" "$work/source/build-dab.sh"
tar --exclude=.git -czf "$out/welle-source.tar.gz" -C "$work/source" .
