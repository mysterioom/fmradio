namespace Radio;

/// <summary>Stateful FM demodulator. Create a fresh instance when changing stations.</summary>
public sealed class Receiver
{
    public const int InputRate = 1_140_000;
    private const int Decimation = 5;
    private readonly LowPassFilter inPhase = new(61, 100_000, InputRate);
    private readonly LowPassFilter quadrature = new(61, 100_000, InputRate);
    private readonly StereoDecoder decoder = new();
    private readonly RdsDemodulator rds = new();

    private int inputPhase;
    private float previousI;
    private float previousQ;

    public Rds Station { get; } = new();
    public bool Stereo => decoder.Stereo;

    /// <summary>
    /// Convert unsigned I/Q pairs to interleaved 48 kHz stereo.
    /// Returns the number of shorts written, including both channels.
    /// </summary>
    public int Process(ReadOnlySpan<byte> iq, Span<short> pcm)
    {
        if (iq.Length % 2 != 0)
        {
            throw new ArgumentException("Incomplete IQ pair.", nameof(iq));
        }

        int written = 0;
        for (int i = 0; i < iq.Length; i += 2)
        {
            inPhase.Push(iq[i] - 127.5f);
            quadrature.Push(iq[i + 1] - 127.5f);
            if (++inputPhase < Decimation)
            {
                continue;
            }

            inputPhase = 0;
            float multiplex = Demodulate(inPhase.Read(), quadrature.Read());
            rds.Push(multiplex, Station);
            written += decoder.Process(multiplex, pcm[written..]);
        }

        return written;
    }

    private float Demodulate(float i, float q)
    {
        // The phase of current * conjugate(previous) is the FM frequency deviation.
        float imaginary = q * previousI - i * previousQ;
        float real = i * previousI + q * previousQ;
        previousI = i;
        previousQ = q;
        return MathF.Atan2(imaginary, real);
    }
}
