using System.Numerics;

namespace Radio;

/// <summary>A streaming FIR filter. Push every sample, evaluate only at the output rate.</summary>
internal sealed class LowPassFilter
{
    private readonly float[] coefficients;
    private readonly float[] history;
    private int start;

    public LowPassFilter(int length, double cutoffHz, double sampleRate)
    {
        coefficients = new float[length];
        history = new float[2 * length];

        // Windowing the ideal low-pass response reduces ringing at the cutoff.
        double cutoff = cutoffHz / sampleRate;
        for (int i = 0; i < length; i++)
        {
            double angle = Math.PI * (i - length / 2);
            double sinc = angle == 0 ? 2 * cutoff : Math.Sin(2 * cutoff * angle) / angle;
            double hamming = 0.54 - 0.46 * Math.Cos(2 * Math.PI * i / (length - 1));
            coefficients[i] = (float)(sinc * hamming);
        }
    }

    public void Push(float sample)
    {
        // Mirroring the ring makes every read contiguous, including across wraparound.
        start = start == 0 ? coefficients.Length - 1 : start - 1;
        history[start] = history[start + coefficients.Length] = sample;
    }

    public float Read()
    {
        var samples = history.AsSpan(start, coefficients.Length);
        int i = 0;
        float sum = 0;

        if (Vector.IsHardwareAccelerated)
        {
            int width = Vector<float>.Count;
            var partial = Vector<float>.Zero;
            for (; i <= coefficients.Length - width; i += width)
            {
                partial += new Vector<float>(coefficients, i) * new Vector<float>(samples[i..]);
            }

            sum = Vector.Sum(partial);
        }

        // Odd-length filters always have a tail. This is also the scalar fallback.
        for (; i < coefficients.Length; i++)
        {
            sum += coefficients[i] * samples[i];
        }

        return sum;
    }
}
