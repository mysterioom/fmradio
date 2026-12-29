using System.Buffers.Binary;
using System.Threading.Channels;

namespace Radio.Application;

/// <summary>Routes one tuner stream to playback and an optional pre-volume recorder.</summary>
public sealed class RadioSession(ITuner tuner, IAudioFactory audio)
{
    private volatile int volume = 50;
    public int SampleRate
    {
        get => tuner.InputRate;
        set => tuner.InputRate = value;
    }
    public string OutputDevice
    {
        get => audio.OutputDevice;
        set => audio.OutputDevice = value;
    }
    public int Volume
    {
        get => volume;
        set => volume = Math.Clamp(value, 0, 100);
    }

    // Only publish the requested path across threads. The audio worker owns the encoder.
    private volatile string? recordingPath;
    public string? RecordingPath
    {
        get => recordingPath;
        set => recordingPath = value;
    }

    public async Task Scan(IEnumerable<string> channels, IProgress<string> progress,
        IProgress<IReadOnlyList<Programme>> results, CancellationToken token)
    {
        foreach (var channel in channels)
        {
            token.ThrowIfCancellationRequested();
            progress.Report(channel);
            results.Report(await tuner.Scan(channel, token));
        }
    }

    public Task Play(Station station, IProgress<Reception> display, CancellationToken token) =>
        Play(station, null, display, token);

    /// <summary>Keeps one audio output alive while switching the tuner between FM frequencies.</summary>
    public async Task Play(Station station, ChannelReader<Station>? retunes,
        IProgress<Reception> display, CancellationToken token)
    {
        await using var player = audio.OpenPlayer();
        IAudioSink? encoder = null;
        string? activeRecording = null;
        byte[] scaled = [];
        Task<bool>? pendingRetune = null;
        Station currentStation = station;
        try
        {
            while (true)
            {
                using var stationStop = CancellationTokenSource.CreateLinkedTokenSource(token);
                await using var samples = tuner.Receive(currentStation, display, stationStop.Token).GetAsyncEnumerator();
                bool switched = false;

                while (true)
                {
                    Task<bool> nextSample = samples.MoveNextAsync().AsTask();
                    if (retunes is not null)
                    {
                        pendingRetune ??= retunes.WaitToReadAsync(token).AsTask();
                        Task completed = await Task.WhenAny(nextSample, pendingRetune);
                        if (completed == pendingRetune)
                        {
                            bool hasRetune;
                            try
                            {
                                hasRetune = await pendingRetune;
                            }
                            catch (OperationCanceledException) when (token.IsCancellationRequested)
                            {
                                stationStop.Cancel();
                                try { await nextSample; }
                                catch (OperationCanceledException) when (token.IsCancellationRequested) { }
                                throw;
                            }

                            if (!hasRetune)
                            {
                                pendingRetune = null;
                            }
                            else
                            {
                            // Collapse rapid knob movement to the most recent frequency.
                            while (retunes.TryRead(out Station? requested))
                            {
                                currentStation = requested;
                            }
                            pendingRetune = null;
                            stationStop.Cancel();
                            try
                            {
                                await nextSample;
                            }
                            catch (OperationCanceledException) when (stationStop.IsCancellationRequested)
                            {
                                // The tuner read is expected to stop while releasing the SDR device.
                            }
                            switched = true;
                            break;
                            }
                        }
                    }

                    if (!await nextSample)
                    {
                        token.ThrowIfCancellationRequested();
                        throw new IOException("Receiver stopped producing audio.");
                    }

                    ReadOnlyMemory<byte> pcm = samples.Current;
                    string? requestedRecording = RecordingPath;
                    if (requestedRecording != activeRecording)
                    {
                        var previous = encoder;
                        encoder = null;
                        if (previous != null)
                        {
                            await previous.DisposeAsync();
                        }
                        encoder = requestedRecording == null ? null : audio.OpenRecorder(requestedRecording);
                        activeRecording = requestedRecording;
                    }

                    if (encoder != null)
                    {
                        await encoder.Write(pcm, CancellationToken.None);
                    }

                    int gain = Volume;
                    if (gain == 100)
                    {
                        await player.Write(pcm, token);
                        continue;
                    }

                    if (scaled.Length < pcm.Length)
                    {
                        scaled = new byte[pcm.Length];
                    }
                    Scale(pcm.Span, scaled, gain);
                    await player.Write(scaled.AsMemory(0, pcm.Length), token);
                }

                if (!switched)
                {
                    token.ThrowIfCancellationRequested();
                    throw new IOException("Receiver stopped producing audio.");
                }
            }
        }
        catch (IOException) when (token.IsCancellationRequested)
        {
            // Killing a native input process interrupts its pending pipe read.
            throw new OperationCanceledException(token);
        }
        finally
        {
            RecordingPath = null;
            if (encoder != null)
            {
                await encoder.DisposeAsync();
            }
        }
    }

    private static void Scale(ReadOnlySpan<byte> input, Span<byte> output, int volume)
    {
        for (int i = 0; i < input.Length; i += 2)
        {
            var sample = BinaryPrimitives.ReadInt16LittleEndian(input[i..]);
            BinaryPrimitives.WriteInt16LittleEndian(output[i..], (short)(sample * volume / 100));
        }
    }
}
