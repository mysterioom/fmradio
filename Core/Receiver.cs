namespace Radio;

// Unsigned 8-bit interleaved I/Q, 1.14 MS/s. Keep filter history across USB reads.
public sealed class Receiver
{
    readonly Fir i=new(61,100000d/1140000), q=new(61,100000d/1140000);
    readonly Fir audio=new(121,15500d/228000);
    readonly Subcarrier data=new();
    public Rds Station { get; }=new();
    readonly Fir difference=new(121,15500d/228000);
    static readonly float[] Sin=Enumerable.Range(0,12).Select(j=>MathF.Sin(j*MathF.PI/6)).ToArray();
    float lastI,lastQ,level,dc,previous,prevDiff,diff,pilotI,pilotQ,blend;
    int pilot;
    public bool Stereo=>blend>0.5f;
    int phase,rate;
    public int Process(ReadOnlySpan<byte> iq, Span<short> pcm)
    {
        if(iq.Length%2!=0) throw new ArgumentException("Incomplete IQ pair");
        int n=0;
        for(int p=0;p<iq.Length;p+=2)
        {
            i.Push(iq[p]-127.5f); q.Push(iq[p+1]-127.5f);
            if(++phase!=5) continue;
            phase=0;
            float x=i.Read(), y=q.Read();
            float m=MathF.Atan2(y*lastI-x*lastQ,x*lastI+y*lastQ);
            lastI=x; lastQ=y;
            data.Push(m,Station);
            dc+=0.0007f*(m-dc);
            level+=0.084f*(m-dc-level); // 50 microsecond de-emphasis
            audio.Push(level);
            // Recover sin(2*phase) from the complex 19 kHz pilot.
            float sn=Sin[pilot], cs=Sin[(pilot+3)%12];
            pilot=(pilot+1)%12;
            pilotI+=0.00055f*(m*sn-pilotI);
            pilotQ+=0.00055f*(m*cs-pilotQ);
            float power=pilotI*pilotI+pilotQ*pilotQ;
            blend+=0.0002f*(Math.Clamp((power-0.001f)*300,0,1)-blend);
            float a=sn*pilotI+cs*pilotQ, b=cs*pilotI-sn*pilotQ;
            diff+=0.084f*(4*m*a*b/Math.Max(power,0.0001f)*blend-diff);
            difference.Push(diff);
            // 228 -> 48 kHz, interpolate adjacent low-pass samples.
            rate+=4;
            if(rate is >=15 and <19) {previous=audio.Read(); prevDiff=difference.Read();}
            if(rate<19) continue;
            rate-=19;
            float value=audio.Read();
            float side=difference.Read();
            value+=(previous-value)*rate/4f;
            side+=(prevDiff-side)*rate/4f;
            pcm[n++]=(short)Math.Clamp(13500*(value+side),-32768,32767);
            pcm[n++]=(short)Math.Clamp(13500*(value-side),-32768,32767);
        }
        return n;
    }

    sealed class Fir
    {
        readonly float[] taps,history;
        int offset;
        public Fir(int count,double cutoff)
        {
            history=new float[count*2]; taps=new float[count];
            for(int j=0;j<count;j++)
            {
                double k=Math.PI*(j-count/2);
                taps[j]=(float)((k==0?2*cutoff:Math.Sin(2*cutoff*k)/k)*
                    (0.54-0.46*Math.Cos(2*Math.PI*j/(count-1))));
            }
        }
        public void Push(float v)
        {
            if(--offset<0) offset=taps.Length-1;
            history[offset]=history[offset+taps.Length]=v;
        }
        public float Read() { float sum=0; for(int j=0;j<taps.Length;j++) sum+=history[offset+j]*taps[j]; return sum; }
    }
}

// At 228 kHz the 57 kHz carrier is exactly four samples per cycle.
// Twelve staggered biphase windows tolerate unknown symbol timing and drift.
sealed class Subcarrier
{
    readonly float[] xs=new float[12], ys=new float[12];
    readonly Framer[] lanes=Enumerable.Range(0,12).Select(_=>new Framer()).ToArray();
    float x,y;
    int tick,slot;
    long samples,last=-1000;
    public void Push(float v,Rds station)
    {
        switch(tick&3){case 0:x+=v;break; case 1:y+=v;break;case 2:x-=v;break;default:y-=v;break;}
        if(++tick!=16)return;
        tick=0; samples++;
        xs[slot]=x; ys[slot]=y; x=y=0;
        float u=0,w=0;
        for(int j=0;j<12;j++)
        {
            int k=(slot+12-j)%12;
            int sign=j<6?1:-1;
            u+=sign*xs[k]; w+=sign*ys[k];
        }
        var lane=lanes[slot];
        slot=(slot+1)%12;
        if(lane.Symbol(u,w) && samples-last>24)
        {
            last=samples;
            station.Accept(lane.A,lane.B,lane.C,lane.D);
        }
    }
}

sealed class Framer
{
    float x,y;
    int window,remaining,block;
    public int A,B,C,D;
    public bool Symbol(float u,float v)
    {
        int bit=x*u+y*v<0?1:0;
        x=u; y=v;
        window=((window<<1)|bit)&0x3ffffff;
        if(remaining>0 && --remaining>0)return false;
        int crc=window;
        for(int i=25;i>=10;i--)
            if((crc&(1<<i))!=0)crc^=0x5b9<<(i-10);
        int word=window>>10;
        switch(block)
        {
            case 1 when crc==0x198: B=word; break;
            case 2 when crc==((B&2048)==0?0x168:0x350): C=word; break;
            case 3 when crc==0x1b4: D=word; block=0; return true;
            default:
                block=0;
                if(crc!=0xfc)return false;
                A=word; break;
        }
        block++; remaining=26;
        return false;
    }
}
