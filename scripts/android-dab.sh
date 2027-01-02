#!/usr/bin/env bash
set -euo pipefail
work=$(mktemp -d)
src="$work/source"
git init -q "$src"
git -C "$src" fetch --quiet --depth=1 https://github.com/AlbrechtL/welle.io.git 13563f4c022ed515ef0587927ca7d89d77ab5ca2
git -C "$src" checkout --quiet --detach FETCH_HEAD
bash Mobile/Native/configure.sh "$src"
cmake -S "$src" -B "$work/build" -DCMAKE_BUILD_TYPE=Release \
    -DCMAKE_TOOLCHAIN_FILE="$ANDROID_NDK_HOME/build/cmake/android.toolchain.cmake" \
    -DANDROID_ABI=arm64-v8a -DANDROID_PLATFORM=android-26 -DANDROID_STL=c++_static \
    -DBUILD_WELLE_IO=OFF -DBUILD_WELLE_CLI=OFF -DRTLSDR=OFF -DAIRSPY=OFF \
    -DV4L2_SDR=OFF -DCMAKE_DISABLE_FIND_PACKAGE_ALSA=ON
cmake --build "$work/build" --target fm_dab --parallel 3
mkdir -p Mobile/obj/arm64-v8a
install -m755 "$work/build/fm_dab" Mobile/obj/arm64-v8a/libfm_dab.so
cp "$0" "$src/android-dab.sh"
tar --exclude=.git -czf "$PWD/android-dab-source.tar.gz" -C "$src" .
