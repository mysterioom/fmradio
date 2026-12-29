using Radio.Application;
using static SDL2.SDL;

namespace Radio.Infrastructure;

/// <summary>One queued PCM output per playback session, independent of tuner lifetime.</summary>
internal sealed class SdlAudioSink : IAudioSink
{
    private const int BytesPerSecond = 48_000 * 2 * sizeof(short);
    private const int Prebuffer = BytesPerSecond / 10;
    private const int QueueLimit = BytesPerSecond / 4;
    private readonly uint device;
    private bool playing;

    public static void Initialize()
    {
        if (SDL_WasInit(SDL_INIT_AUDIO) == 0 && SDL_InitSubSystem(SDL_INIT_AUDIO) != 0)
        {
            throw new IOException(SDL_GetError());
        }
    }

    public static string[] ListOutputs()
    {
        Initialize();
        int count = SDL_GetNumAudioDevices(0);
        return Enumerable.Range(0, Math.Max(0, count))
            .Select(index => SDL_GetAudioDeviceName(index, 0))
            .Where(name => !string.IsNullOrEmpty(name))
            .Distinct().ToArray();
    }

    public SdlAudioSink(string output)
    {
        Initialize();
        var format = new SDL_AudioSpec
        {
            freq = 48_000, channels = 2, format = AUDIO_S16LSB, samples = 1024
        };
        bool useDefault = string.IsNullOrWhiteSpace(output);
        device = SDL_OpenAudioDevice(useDefault ? null : output, 0, ref format, out _, 0);
        if (device == 0)
        {
            throw new IOException($"Cannot open audio output. {SDL_GetError()} Check Settings.");
        }
        FileLog.Info($"Opened SDL audio output '{(useDefault ? "system default" : output)}'.");
    }

    public async ValueTask Write(ReadOnlyMemory<byte> pcm, CancellationToken token)
    {
        // SDL copies the block. Bound latency and memory if the output clock stalls.
        long start = Environment.TickCount64;
        while (SDL_GetQueuedAudioSize(device) >= QueueLimit)
        {
            if (Environment.TickCount64 - start > 3000)
            {
                throw new IOException("Audio output stalled. Check the device in Settings.");
            }
            await Task.Delay(5, token).ConfigureAwait(false);
        }

        token.ThrowIfCancellationRequested();
        Queue(pcm.Span);
        if (!playing && SDL_GetQueuedAudioSize(device) >= Prebuffer)
        {
            SDL_PauseAudioDevice(device, 0);
            playing = true;
        }
    }

    private unsafe void Queue(ReadOnlySpan<byte> block)
    {
        fixed (byte* data = block)
        {
            if (SDL_QueueAudio(device, (IntPtr)data, (uint)block.Length) != 0)
            {
                throw new IOException(SDL_GetError());
            }
        }
    }

    public ValueTask DisposeAsync()
    {
        SDL_CloseAudioDevice(device);
        return ValueTask.CompletedTask;
    }
}
