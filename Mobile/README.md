# FM Radio for Android

This is an experimental foreground receiver for **ARM64 phones running Android 8 (API 26) or newer** with USB host support. The APK includes .NET, the FM/RDS decoder and a standalone DAB/DAB+ receiver. It does not need a computer, Wi-Fi network or root access.

## Install and listen

1. Download the Android APK from [GitHub Releases](https://github.com/mysterioom/fmradio/releases). Verify its SHA-256 against the Android checksums. Install the APK, allowing installation from your browser or file manager only if needed. You can turn that permission off afterwards.
2. Install [SDR Driver](https://play.google.com/store/apps/details?id=marto.rtl_tcp_andro). Connect an RTL2832U receiver with an FM/Band III capable tuner and antenna using a USB OTG adapter. Consider a powered USB hub if the receiver disconnects.
3. Select **FM**, tap the frequency to enter MHz or step by 0.1 MHz with −/+. Press **Play**, choose the receiver and grant USB access in SDR Driver. Start at low volume. Hold one of 20 preset keys to save the current frequency. Tap to recall.
4. Stop before changing bands. Choose **DAB+**, tap the block to select a local multiplex, then press **Scan**. Allow several seconds for the station list to populate. Tap a service name to listen. Stop before scanning another block.

The app keeps the screen awake while listening. Leaving the app stops playback. This preview has no background service, AAC recording, full-band auto scan, DAB presets or transmitter lookup. Physical reception and phone compatibility need field testing. Preview builds signed with different keys require uninstalling the previous app, which clears preferences.

## Architecture and testing

The external [SDR Driver](https://github.com/martinmarinov/rtl_tcp_andro-) handles Android USB permissions and hardware access. FM Radio requests an ephemeral loopback port using the iqsrc intent. INTERNET permission is required for the local rtl_tcp connection. FM at 1.14 MS/s uses the same Core receiver as desktop, streaming 48 kHz stereo to AudioTrack. The DAB receiver runs as a separate process, uses 2.048 MS/s and exchanges service selections, labels and stereo PCM over pipes. The APK does not use desktop FFmpeg, FFplay or welle-cli.

Run `dotnet run --project Tests -c Release` to test the FM driver protocol with a simulated loopback dongle. For hardware testing confirm USB permission handling, two minutes of stereo playback, repeated retunes without reopening USB, RDS text, saving a preset, DAB service switching, unplugging and reconnecting.

## Build and publish

On Linux install .NET 10 SDK, JDK 17 or 21, CMake, Android SDK with API 36 and build tools, and the Android NDK. Set ANDROID_HOME and ANDROID_NDK_HOME to the SDK and NDK directories.

    dotnet workload install android
    bash scripts/android-dab.sh
    dotnet publish Mobile/Mobile.csproj -c Release -o release/android

Use the [Android workflow](../.github/workflows/android.yml) for manual test builds. Push a tag such as `android-v0.1.1-alpha` for a standalone GitHub prerelease. Regular desktop release tags also include the APK. Each release includes checksums and the corresponding native receiver source.

For upgradeable builds configure two Actions secrets before tagging. ANDROID_KEYSTORE_BASE64 is the base64 encoding of a private PKCS12 keystore with alias fmradio. ANDROID_KEYSTORE_PASSWORD is its password, also used for the key. Keep a secure backup outside the repository. Never commit signing material. With both secrets absent the workflow generates a one-off preview certificate on the disposable runner.

## DAB receiver license

The standalone receiver is based on [welle.io](https://github.com/AlbrechtL/welle.io/tree/13563f4c022ed515ef0587927ca7d89d77ab5ca2) under GPL-2.0-or-later. The archive android-dab-source.tar.gz includes the patched build files, receiver.cpp, COPYRIGHT and license notices in the source files, COPYING and bundled codec sources. To rebuild from the archive use the CMake invocation in android-dab.sh with the extracted directory as the source, skipping the initial Git checkout and configure.sh modification.
