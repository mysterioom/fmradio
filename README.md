# FM Radio

**Android** · [Download APK builds](https://github.com/mysterioom/fmradio/releases) · [USB setup, listening and build guide](Mobile/README.md)

A .NET 10 desktop radio for Windows, Linux and macOS. Use a single RTL2832U receiver with an FM and Band III capable tuner such as the R820T2. Switch between European stereo FM and DAB+ and record either source as AAC.

[FM interface](docs/receiver.png) · [DAB+ interface](docs/dab.png) · [FM transmitters](docs/transmitters.png)

[![FM Radio with sample Polish station metadata](docs/receiver.png)](docs/receiver.png)

The screenshots use the real Avalonia controls with sample data. This is an experimental build. Reception and resource usage still need verification on physical hardware.

## Install

1. Download the archive for your platform from [Releases](https://github.com/mysterioom/fmradio/releases) and extract it. Run `FMRadio.exe` on Windows or `./FMRadio` on Linux and macOS. Release archives include .NET 10. Only framework-dependent builds require a separate [.NET runtime](https://dotnet.microsoft.com/download/dotnet/10.0).
2. Install the external programs listed below. Keep their support libraries with them. Use trusted builds. Add the programs to PATH or place them beside FMRadio.dll. On macOS, launch from a terminal if Finder does not inherit the Homebrew path.
3. Attach an antenna, connect the receiver and close other applications using it. Test device access with `rtl_test -s 1140000`, then stop the test with Ctrl+C before starting the radio.

| Feature | External dependency |
| --- | --- |
| Playback | SDL2 is bundled. FFplay is no longer required. |
| FM | [rtl_sdr](https://osmocom.org/projects/rtl-sdr/wiki/Rtl-sdr) with matching librtlsdr and libusb. Use the vendor distribution for RTL-SDR Blog V4. |
| DAB+ | FFmpeg and the platform libraries below. macOS and Linux release archives include the [welle-cli](https://github.com/AlbrechtL/welle.io) helper. Windows requires a separate build with RTL-SDR and MP3 web output. |
| Recording | FFmpeg with the built-in AAC encoder. FFprobe is only used by tests. |

- **Windows** — If the dongle already works with SDR software, keep the current driver. Otherwise use [Zadig](https://zadig.akeo.ie/) as administrator. Choose Options → List All Devices, verify the USB ID and install WinUSB only on the dongle’s Bulk-In Interface 0. This can disable DVB-T software until the previous driver is restored.
- **Linux** — Install the distribution’s rtl-sdr and libusb packages, USB access rules and an X11 or XWayland desktop. If the kernel DVB driver has claimed the device, follow the distribution’s RTL-SDR setup guide.
- **macOS** — Use `brew install librtlsdr` for FM. For DAB+ add `brew install mpg123 lame ffmpeg` using native Homebrew for your CPU. The packaged macOS decoder statically links FAAD2. Its source archive and license are included in `welle-source.tar.gz`. No Zadig driver is required.

On Ubuntu 24.04 add `sudo apt install ffmpeg libfaad2 libmpg123-0t64 libmp3lame0 librtlsdr0` for DAB+. Other Linux distributions need compatible shared libraries. Run `./welle-cli -h` from the extracted directory to check the loader. On Windows and in plain .NET builds put welle-cli beside the launcher or on PATH. Block incoming connections to external builds, which can listen on all interfaces.

The bundled helper runs as a separate process and binds only to localhost. Its GPL license and patched source are in `COPYING-welle.txt` and `welle-source.tar.gz`. To build locally on Linux or macOS, install the development dependencies listed in [.github/workflows/release.yml](.github/workflows/release.yml) and run `bash scripts/build-dab.sh path/to/publish-directory`.

## Listen and record

The 654 × 268 panel keeps tuning and volume on the right, with station information on the left.

- **Volume** — Drag the slider or focus it and use the arrow keys. MUTE silences playback and preserves the previous level. Moving the slider restores sound. Recording levels are independent.
- **Tuning** — Use − and + to step by 0.1 MHz or one DAB channel. In FM mode type a frequency with a dot or comma and press Enter or leave the field to apply. Escape cancels the edit. The up and down arrows step through frequencies. In DAB+ mode choose a channel from the drop-down list.
- **FM** — Tune 87.5–108 MHz in 100 kHz steps, then press PLAY. You can retune during playback unless you are recording. The decoder uses 50 µs de-emphasis and blends to mono when the stereo pilot is weak. Start with low volume. RDS opens a snapshot of decoded fields.
- **DAB+** — Select a channel such as 11B and press SCAN, or use AUTO for the 38 standard blocks from 5A through 13F. Allow roughly four minutes for a full sweep. Stop cancels the sweep and keeps the services found so far. Press LIST to choose a service, then PLAY. Weak multiplexes may require a repeat scan.
- **Favorites** — BANK cycles through sets of five keys. Press SAVE or CLEAR, then the desired key. Press the same action again to cancel. A saved key starts playback when idle. There are 20 FM and 10 independent DAB+ slots. Each digital favorite stores the channel, service ID and label. Settings live in the platform’s LocalApplicationData/FMRadio directory. The old Windows stations.txt file remains readable.
- **Recording** — During playback press Rec, choose a new .aac file, then press Rec again or Stop to finish. Files contain AAC-LC in ADTS, stereo 48 kHz at a target 192 kb/s, about 86 MB per hour. Playback volume does not affect the recording. DAB+ audio goes through welle-cli’s MP3 stream and is re-encoded. This is not a bit-perfect copy of the original broadcast.
- **Switching** — Stop before changing bands or switching DAB+ services. Finish recording before retuning. A single dongle cannot receive both bands at once.

## FM transmitters in Poland

Select **TX INFO** in FM mode. The local SQLite register works offline, including before RDS locks. The list shows valid permits on the tuned frequency and refreshes when the Programme Service (PS) name changes. Normalized name matches come first. Several transmitters can share a programme. A scrolling PS or a regional programme name can also prevent a match. UKE does not publish RDS PI in this register.

Stop playback and open Settings to optionally enter the receiver latitude and longitude in decimal degrees. Clear both to remove them. They stay in local settings and enable distance and true bearing calculations. Sites in the historical 1942 datum are approximate. **OpenStreetMap** opens the transmitter coordinates in your browser. The receiver position is never sent.

**Update from UKE** checks for a newer edition online. A failed import keeps the previous edition. ERP is the permitted effective radiated power, not a live power reading. H, V and M indicate horizontal, vertical and mixed polarization. Terrain, antenna patterns and propagation can make a more distant site audible.

Source: [Urząd Komunikacji Elektronicznej, Stacje radiofoniczne](https://bip.uke.gov.pl/pozwolenia-radiowe/wykaz-pozwolen-radiowych-tresci/stacje-radiofoniczne,4.html), UKF_R edition 2026-12-13, retrieved 2026-12-30. FM Radio selected 12 fields, converted coordinates, filtered permits by validity and ranked sites. Updated editions display both dates in the dialog. [UKE reuse conditions](https://bip.uke.gov.pl/informacja-publiczna/ponowne-wykorzystanie-informacji/).

## Build and test

Install the .NET 10 SDK. From the repository root run

    dotnet run --project Desktop
    dotnet run --project Tests -c Release
    dotnet run --project Tests -c Release -- --audio
    dotnet run --project Preview
    dotnet publish Desktop -c Release -r win-x64 --self-contained false -o release/windows
    dotnet publish Desktop -c Release -p:UseAppHost=false -o release/portable

For a native launcher on other platforms replace win-x64 with linux-x64, osx-x64 or osx-arm64 and use a separate output directory. External programs are installed separately. The legacy App project is the original FM-only WinForms client.

Tests include synthetic IQ through stereo PCM and RDS, service playlist parsing, and storage round trips. Set `SDL_AUDIODRIVER=dummy` with `--audio` to exercise queued playback on both default and named virtual devices. The optional --audio test writes a real recording from synthetic silence and inspects it with ffprobe. Preview renders both screens with Avalonia Headless and checks band switching and preset paging. For a hardware smoke test tune a known FM station, confirm stereo and RDS, scan a known DAB+ multiplex, recall favorites after restart and play back recordings from both bands.

## Architecture

- Core contains station and preset models, a vectorized FIR filter with a scalar fallback, the FM discriminator, the stereo decoder and RDS demodulation and parsing.
- Application owns scanning, playback and recording orchestration. Its interfaces define the tuner, audio outputs and preset storage.
- Infrastructure implements those interfaces with external tools and local files. Samples are shared for one processing iteration. Only the monitor path applies gain.
- Desktop separates the Avalonia layout (Dashboard.axaml), audio controls, dialogs and preset handling. Program.cs wires the adapters into the application layer. The core and application layers have no GUI, process or third-party package dependencies.

The repository's .editorconfig defines C# and project file formatting. Keep comments in English. To check whitespace from the root with a POSIX shell, run

    dotnet format whitespace --folder --include */*.cs --verify-no-changes

## RDS coverage

RDS uses differential biphase detection and CRC offset checks for all four blocks. The display includes PS, PI, PTY, TP, TA, FM AF codes and clock time when received. Info shows DI bits, M/S, PTYN, ECC, the latest EON network ID/TP, RT+ tags announced via 3A and the latest valid raw group of each type. RadioText supports 2A/2B and A/B changes. Text uses the basic RDS character table and Segoe UI. Character availability depends on broadcast encoding.

Partial RDS support. No error correction, automatic AF switching, complete AF list semantics, complete EON, TMC, arbitrary ODA decoding or enhanced Unicode RadioText. AF accumulates observed FM codes per PI. Flags start clear until received. Weak reception can leave stale data. No squelch. Timing and filters need field testing.


## Audio settings and last station

The last tuned station, RTL-SDR sample rate and audio output name are stored in the per-user `FMRadio/settings.json` file. Stop playback first. On macOS open **FM Radio → Settings…** (⌘,) or use the radio icon in the menu bar. On Windows and Linux use **SET** in FM mode. Choose 912, 1140 or 1368 kHz and select a detected playback device. Leave the device set to **Default system output** to follow the operating system. FM sample-rate choices all decimate cleanly to the 228 kHz internal FM/RDS rate.

The desktop app is named **FM Radio** in Avalonia's application metadata. On macOS this sets the process name used by the native desktop integration. The published macOS archive is still a command-line app bundle rather than a signed `.app`, so Finder/Dock presentation can depend on how the executable is launched.

Application and native-tool errors are written to `FMRadio/logs/fmradio.log` under the operating system's per-user application data directory. The active log is capped at about 1 MiB and the previous log is kept as `fmradio.log.1`. If the directory is not writable, logging is skipped and radio playback continues.
