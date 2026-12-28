namespace Radio;

/// <summary>Extract differentially encoded RDS symbols from the FM multiplex.</summary>
internal sealed class RdsDemodulator
{
    // One symbol spans 192 samples. Stagger the windows to tolerate timing drift.
    private const int WindowCount = 12;
    private const int SamplesPerWindow = 16;
    private readonly float[] inPhase = new float[WindowCount];
    private readonly float[] quadrature = new float[WindowCount];
    private readonly GroupReader[] readers = Enumerable.Range(0, WindowCount)
        .Select(_ => new GroupReader()).ToArray();

    private float real;
    private float imaginary;
    private int tick;
    private int slot;
    private long windows;
    private long lastGroup = -1000;

    public void Push(float sample, Rds station)
    {
        // At 228 kHz the 57 kHz carrier is exactly four samples per cycle.
        switch (tick % 4)
        {
            case 0:
                real += sample;
                break;
            case 1:
                imaginary += sample;
                break;
            case 2:
                real -= sample;
                break;
            case 3:
                imaginary -= sample;
                break;
        }

        if (++tick < SamplesPerWindow)
        {
            return;
        }

        tick = 0;
        windows++;
        inPhase[slot] = real;
        quadrature[slot] = imaginary;
        real = imaginary = 0;
        ReadSymbol(station);
        slot = (slot + 1) % WindowCount;
    }

    private void ReadSymbol(Rds station)
    {
        // Opposite signs on the two halves match the biphase pulse shape.
        float x = 0;
        float y = 0;
        for (int i = 0; i < WindowCount; i++)
        {
            int index = (slot + WindowCount - i) % WindowCount;
            int sign = i < WindowCount / 2 ? 1 : -1;
            x += sign * inPhase[index];
            y += sign * quadrature[index];
        }

        // Adjacent timing windows can decode the same group a few samples apart.
        if (readers[slot].TryRead(x, y, out var group) && windows - lastGroup > 2 * WindowCount)
        {
            lastGroup = windows;
            station.Accept(group.A, group.B, group.C, group.D);
        }
    }

    private readonly record struct Group(int A, int B, int C, int D);

    private sealed class GroupReader
    {
        private const int BlockBits = 26;
        private const int CheckBits = 10;
        private const int Generator = 0x5B9;
        private float previousX;
        private float previousY;
        private int window;
        private int remaining;
        private int block;
        private int a;
        private int b;
        private int c;

        public bool TryRead(float x, float y, out Group group)
        {
            group = default;
            int bit = previousX * x + previousY * y < 0 ? 1 : 0;
            previousX = x;
            previousY = y;
            window = ((window << 1) | bit) & ((1 << BlockBits) - 1);
            if (remaining > 0 && --remaining > 0)
            {
                return false;
            }

            // Offset words identify blocks A, B, C (or C' for version B), and D.
            int syndrome = Syndrome(window);
            int word = window >> CheckBits;
            switch (block)
            {
                case 1 when syndrome == 0x198:
                    b = word;
                    break;
                case 2 when syndrome == ((b & 0x800) == 0 ? 0x168 : 0x350):
                    c = word;
                    break;
                case 3 when syndrome == 0x1B4:
                    group = new Group(a, b, c, word);
                    block = 0;
                    return true;
                default:
                    // After losing sync, search one bit at a time for the next A.
                    block = 0;
                    if (syndrome != 0x0FC)
                    {
                        return false;
                    }
                    a = word;
                    break;
            }

            block++;
            remaining = BlockBits;
            return false;
        }

        private static int Syndrome(int value)
        {
            for (int bit = BlockBits - 1; bit >= CheckBits; bit--)
            {
                if ((value & (1 << bit)) != 0)
                {
                    value ^= Generator << (bit - CheckBits);
                }
            }

            return value;
        }
    }
}
