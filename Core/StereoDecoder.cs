namespace Radio;

internal sealed class StereoDecoder
{
    private const int MultiplexRate = 228_000;
    private const int PilotPeriod = MultiplexRate / 19_000;
    private const float DeEmphasis = 0.084f; // 50 µs at 228 kHz
    private const float Gain = 13_500;
    private static readonly float[] Sine = Enumerable.Range(0, PilotPeriod)
        .Select(index => MathF.Sin(index * MathF.PI / 6))
        .ToArray();

    private readonly LowPassFilter sumFilter = new(121, 15_500, MultiplexRate);
    private readonly LowPassFilter differenceFilter = new(121, 15_500, MultiplexRate);

    private int pilotPhase;
    private float pilotI;
    private float pilotQ;
    private float blend;
    private float dc;
    private float sum;
    private float difference;

    private int outputPhase;
    private float previousSum;
    private float previousDifference;

    public bool Stereo => blend > 0.5f;

    public int Process(float multiplex, Span<short> output)
    {
        dc += 0.0007f * (multiplex - dc);
        sum += DeEmphasis * (multiplex - dc - sum);
        difference += DeEmphasis * (RecoverDifference(multiplex) - difference);
        sumFilter.Push(sum);
        differenceFilter.Push(difference);
        return Resample(output);
    }

    private float RecoverDifference(float multiplex)
    {
        // A quarter-cycle offset gives the cosine without a second lookup table.
        float sin = Sine[pilotPhase];
        float cos = Sine[(pilotPhase + PilotPeriod / 4) % PilotPeriod];
        pilotPhase = (pilotPhase + 1) % PilotPeriod;
        pilotI += 0.00055f * (multiplex * sin - pilotI);
        pilotQ += 0.00055f * (multiplex * cos - pilotQ);

        // A weak pilot gradually narrows the stereo image instead of switching abruptly.
        float power = pilotI * pilotI + pilotQ * pilotQ;
        float targetBlend = Math.Clamp((power - 0.001f) * 300, 0, 1);
        blend += 0.0002f * (targetBlend - blend);

        // Double the pilot phase to recover the suppressed 38 kHz L-R carrier.
        float inPhase = sin * pilotI + cos * pilotQ;
        float quadrature = cos * pilotI - sin * pilotQ;
        return 4 * multiplex * inPhase * quadrature / Math.Max(power, 0.0001f) * blend;
    }

    private int Resample(Span<short> output)
    {
        // 48/228 = 4/19. Only the two input samples bracketing an output
        // instant need a convolution. Keep the fractional phase across USB reads.
        const int step = 4;
        const int period = 19;
        outputPhase += step;
        if (outputPhase < period - step)
        {
            return 0;
        }

        float mid = sumFilter.Read();
        float side = differenceFilter.Read();
        if (outputPhase < period)
        {
            previousSum = mid;
            previousDifference = side;
            return 0;
        }

        outputPhase -= period;
        float fraction = (float)outputPhase / step;
        mid += (previousSum - mid) * fraction;
        side += (previousDifference - side) * fraction;
        output[0] = ToPcm(mid + side);
        output[1] = ToPcm(mid - side);
        return 2;
    }

    private static short ToPcm(float value) =>
        (short)Math.Clamp(Gain * value, short.MinValue, short.MaxValue);
}
