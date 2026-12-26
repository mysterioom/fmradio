# FM Radio

A small Windows x64 FM stereo receiver for RTL2832U dongles with an FM-capable tuner (e.g. R820T2). European band, 87.5–108 MHz in 100 kHz steps, 50 µs de-emphasis. Experimental. The synthetic tests do not establish performance over the air.

## Install on Windows

1. Install the x64 **.NET Desktop Runtime 10** from https://dotnet.microsoft.com/download/dotnet/10.0 and extract the application ZIP to a writable folder, or build it below.
2. Connect an antenna and dongle. If SDR software already works with it, keep the current driver. Otherwise use https://zadig.akeo.ie/ as administrator, choose Options → List All Devices and select **only the dongle's Bulk-In, Interface 0**. Verify the USB ID before installing WinUSB. Replacing the DVB-T driver may stop TV software working until you restore it in Device Manager.
3. Get the Windows RTL-SDR command-line tools from https://osmocom.org/projects/rtl-sdr/wiki/Rtl-sdr or the hardware vendor (use V4-compatible tools for RTL-SDR Blog V4). Copy rtl_sdr.exe and its accompanying DLLs, including librtlsdr/rtlsdr and libusb, from the same distribution beside FMRadio.exe. These tools are not bundled. Close other SDR applications.
4. Start FMRadio.exe. Choose a strong local station, start with low volume and press PLAY. The default device must support 1,140,000 complex samples per second. For USB errors, try rtl_test.exe -s 1140000 in PowerShell with the app closed (prefix the command with .\). Stop the test with Ctrl+C.
5. Right-click a preset to store or replace it, click to recall, Shift + right-click to clear. The 20 frequencies live in %LOCALAPPDATA%\FMRadio\stations.txt. To uninstall, delete the extracted folder and optionally that settings folder.

## Build and test

Install the .NET 10 SDK. From the repository root run

    dotnet run --project Tests -c Release
    dotnet publish App/FMRadio.csproj -c Release -r win-x64 --self-contained false -o release

Copy the RTL tools into release as above. The test executable exits nonzero on failure. It runs portable unit checks and a synthetic IQ-to-PCM and RDS integration test, including left and right channel isolation and loss of pilot. There is no automated Windows UI or hardware test.

For a hardware smoke test check stereo on a known station, wait for PS and scrolling station content, check RDS / INFO, retune while playing, save a preset, restart and recall it. Check STOP releases the dongle. Measure both FMRadio and rtl_sdr working sets in Task Manager.

## Signal path and coverage

rtl_sdr streams unsigned byte IQ to a managed FIR decimator and FM discriminator at 228 kHz. A 19 kHz pilot estimate reconstructs the stereo difference carrier. Weak pilot blends to mono. Receiver.Process returns the number of interleaved signed 16-bit samples at 48 kHz (L, R), before playback volume. A future recorder can copy those samples into a bounded queue feeding a WAV writer or a lossy encoder. Recording is not included.

RDS uses differential biphase detection and CRC offset checks for all four blocks. The display includes PS, PI, PTY, TP, TA, FM AF codes and clock time when received. Info shows DI bits, M/S, PTYN, ECC, the latest EON network ID/TP, RT+ tags announced via 3A and the latest valid raw group of each type. RadioText supports 2A/2B and A/B changes. Text uses the basic RDS character table and Segoe UI. Character availability depends on broadcast encoding.

Partial RDS support. No error correction, automatic AF switching, complete AF list semantics, complete EON, TMC, arbitrary ODA decoding or enhanced Unicode RadioText. AF accumulates observed FM codes per PI. Flags start clear until received. Weak reception can leave stale data. No squelch. Timing and filters need field testing.

Core and Tests target portable .NET 10. The GUI and WinMM output are Windows-specific. DAB+ could use the same compatible SDR driver with different tuning and sample rate, a separate OFDM and service decoder and HE-AAC audio. Simultaneous FM and Band III reception generally requires two independent tuners.
