namespace Radio;

/// <summary>Stateful FM demodulator. Create a fresh instance when changing stations.</summary>
public sealed class Receiver
{
    public static readonly int[] SupportedInputRates = [912_000, 1_140_000, 1_368_000];
    public int InputRate { get; }
    private readonly int decimation;
    private readonly LowPassFilter inPhase;
    private readonly LowPassFilter quadrature;
    private readonly StereoDecoder decoder = new();
    private readonly RdsDemodulator rds = new();

    public Receiver(int inputRate = 1_140_000)
    {
        if (!SupportedInputRates.Contains(inputRate))
        {
            throw new ArgumentOutOfRangeException(nameof(inputRate));
        }

        InputRate = inputRate;
        decimation = inputRate / 228_000;
        inPhase = new LowPassFilter(61, 100_000, inputRate);
        quadrature = new LowPassFilter(61, 100_000, inputRate);
    }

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
            if (++inputPhase < decimation)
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
