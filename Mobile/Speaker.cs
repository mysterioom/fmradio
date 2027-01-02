using Android.Media;

namespace Radio.Mobile;

internal sealed class Speaker(Func<int> volume) : IDisposable
{
    private AudioTrack? track;
    private int level = -1;

    public void Play(short[] pcm, int count, int rate)
    {
        if (count == 0) return;
        if (track?.SampleRate != rate)
        {
            Dispose();
            const ChannelOut channels = ChannelOut.Stereo;
            const Encoding encoding = Encoding.Pcm16bit;
            int minimum = AudioTrack.GetMinBufferSize(rate, channels, encoding);
            if (minimum <= 0) throw new IOException("Unsupported audio sample rate.");
            using var format = new AudioFormat.Builder()!.SetSampleRate(rate)!
                .SetChannelMask(channels)!.SetEncoding(encoding)!.Build();
            track = new AudioTrack.Builder()!.SetAudioFormat(format!)!
                .SetBufferSizeInBytes(Math.Max(minimum, rate))!.Build()!;
            if (track.State != AudioTrackState.Initialized) throw new IOException("Cannot initialize audio.");
            track.Play();
            level = -1;
        }
        int requested = volume();
        if (level != requested)
        {
            track.SetVolume(requested / 100f);
            level = requested;
        }
        for (int offset = 0; offset < count;)
        {
            int written = track.Write(pcm, offset, count - offset);
            if (written <= 0) throw new IOException("Android audio output stopped.");
            offset += written;
        }
    }

    public void Dispose()
    {
        track?.Release();
        track?.Dispose();
        track = null;
    }
}
