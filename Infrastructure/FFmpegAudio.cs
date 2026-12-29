using Radio.Application;

namespace Radio.Infrastructure;

public sealed class FFmpegAudio : IAudioFactory
{
    public string OutputDevice { get; set; } = "";

    private static readonly string[] Format =
    [
        "-v", "error", "-f", "s16le", "-ar", "48000", "-ch_layout", "stereo", "-i", "pipe:0"
    ];

    public IAudioSink OpenPlayer()
    {
        var player = new Tool("ffplay", true, OutputDevice,
            ["-nodisp", "-autoexit", "-probesize", "32", "-analyzeduration", "1", .. Format]);
        return new Sink(player, flushOnClose: false);
    }

    public IAudioSink OpenRecorder(string path)
    {
        var encoder = new Tool("ffmpeg", true, null,
            ["-n", .. Format, "-c:a", "aac", "-b:a", "192k", "-f", "adts", Path.GetFullPath(path)]);
        return new Sink(encoder, flushOnClose: true);
    }

    private sealed class Sink : IAudioSink
    {
        private readonly Tool tool;
        private readonly bool flushOnClose;
        private readonly CancellationTokenSource timeout = new();

        public Sink(Tool tool, bool flushOnClose)
        {
            this.tool = tool;
            this.flushOnClose = flushOnClose;
            timeout.Token.Register(tool.Kill);
        }

        public async ValueTask Write(ReadOnlyMemory<byte> pcm, CancellationToken token)
        {
            // The session writes serially, so a single watchdog can guard every
            // block. Killing the reader also releases pipes that ignore cancellation.
            tool.Check();
            using var registration = token.UnsafeRegister(static state => ((Tool)state!).Kill(), tool);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            try
            {
                await tool.Input.WriteAsync(pcm, token);
            }
            finally
            {
                timeout.CancelAfter(Timeout.Infinite);
            }
        }

        public async ValueTask DisposeAsync()
        {
            timeout.Dispose();
            try
            {
                // FFmpeg needs EOF to emit the final AAC frame. Playback can stop immediately.
                if (flushOnClose)
                {
                    await tool.Finish();
                }
            }
            finally
            {
                tool.Dispose();
            }
        }
    }
}
