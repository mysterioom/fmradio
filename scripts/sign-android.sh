#!/usr/bin/env bash
set -euo pipefail
umask 077
tools=$(find "$ANDROID_HOME/build-tools" -name apksigner | sort -V | tail -1)
key="$RUNNER_TEMP/fmradio.p12"
apk="FMRadio-${GITHUB_REF_NAME#android-}-android-arm64.apk"
mkdir -p android-release
cp android-dab-source.tar.gz android-release/
cd android-release
cat >Android.txt <<'NOTES'
Android preview for ARM64 phones (Android 8+). Install the APK and [SDR Driver](https://play.google.com/store/apps/details?id=marto.rtl_tcp_andro), connect an RTL-SDR via USB OTG and allow USB access. FM stereo, RDS, presets and manual DAB+ channel scan are supported. Keep the app in the foreground. Physical tuner testing is pending.
NOTES
if [[ -z $SIGNING_STORE && -z $SIGNING_PASSWORD ]]; then
    # Never commit signing material. Isolated preview certificates cannot update one another.
    export SIGNING_PASSWORD=$(openssl rand -hex 32)
    keytool -genkeypair -storetype PKCS12 -keystore "$key" -storepass:env SIGNING_PASSWORD \
        -alias fmradio -keyalg RSA -keysize 3072 -validity 3650 -dname 'CN=FM Radio Preview'
    echo -e '\nThis preview uses a one-off signing certificate. Uninstall it before installing another build. Uninstalling clears saved stations.' >>Android.txt
else
    test -n "$SIGNING_PASSWORD" && test -n "$SIGNING_STORE"
    printf '%s' "$SIGNING_STORE" | base64 -d > "$key"
fi
input=$(find "$RUNNER_TEMP/package" -iname '*-signed.apk' -print -quit)
test -s "$input"
"$tools" sign --ks "$key" --ks-key-alias fmradio --ks-pass env:SIGNING_PASSWORD --out "$apk" "$input"
"$tools" verify --verbose --print-certs "$apk"
unzip -tq "$apk"
unzip -p "$apk" lib/arm64-v8a/libfm_dab.so > "$RUNNER_TEMP/dab"
readelf -h "$RUNNER_TEMP/dab" | grep AArch64
sha256sum "$apk" android-dab-source.tar.gz > SHA256SUMS-android.txt
