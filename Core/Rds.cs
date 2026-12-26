namespace Radio;

public sealed class Rds
{
    // EN 50067 basic character set, bytes 80..FF
    const string Extended =
        "áàéèíìóòúùÑÇŞβ¡Ĳ" + "âäêëîïôöûüñçşğıĳ" +
        "ªα©‰Ğěňőπ€£$←↑→↓" + "º¹²³±İńűµ¿÷°¼½¾§" +
        "ÁÀÉÈÍÌÓÒÚÙŘČŠŽĐĿ" + "ÂÄÊËÎÏÔÖÛÜřčšžđŀ" +
        "ÃÅÆŒŷÝÕØÞŊŔĆŚŹŤð" + "ãåæœŵýõøþŋŕćśźťħ";

    static char Decode(int b) => b switch {
        >=128 => Extended[b-128], 13 => '\r', <32 or 127 => ' ',
        36=>'¤', 94=>'―', 96=>'‖', 126=>'¯', _=>(char)b
    };
    readonly char[] ps = new char[8], rt = new char[64];
    readonly SortedSet<int> af = [];
    readonly string?[] groups = new string?[32];
    int pi=-1, pty, textMode=-1, flags, di;
    string clock="";
    readonly char[] ptyName=new char[8];
    int ptyFlag=-1, plusGroup=-1;
    string tags="", network="", ecc="";
    string Tag(int type,int start,int length)
    {
        if(type==0 || start+length>rt.Length)return "";
        string value=new(rt,start,length);
        if(value.Contains('\0')||value.Contains('\r'))return "";
        return (type switch {1=>"Title",2=>"Album",4=>"Artist",_=>$"Tag {type}"})+" "+value+"  ";
    }
    public string Tags=>tags;
    public int Count { get; private set; }

    static void Pair(char[] dest,int pos,int word)
    {
        dest[pos]=Decode(word>>8);
        dest[pos+1]=Decode(word&255);
    }

    void Frequency(int code)
    {
        if(code is >0 and <=204) af.Add(875+code);
    }

    public void Accept(int a,int b,int c,int d)
    {
        if(pi!=a)
        {
            Array.Clear(ps); Array.Clear(rt); Array.Clear(groups);
            af.Clear(); flags=di=0; clock=""; pi=a; textMode=-1;
            Array.Clear(ptyName); plusGroup=ptyFlag=-1; tags=network=ecc="";
        }
        Count++;
        int type=b>>11, pos=b&3;
        groups[type]=$"{type/2}{((type&1)==0?'A':'B')}   {a:X4} {b:X4} {c:X4} {d:X4}";
        pty=(b>>5)&31;
        flags=(flags&~1024)|(b&1024);
        if(type==plusGroup)
        {
            tags=(b&8)==0 ? "" : Tag(((b&7)<<3)|(c>>13),(c>>7)&63,((c>>1)&63)+1)
                +Tag(((c&1)<<5)|(d>>11),(d>>5)&63,(d&31)+1);
        }
        switch(type)
        {
            case 0: case 1:
                Pair(ps,pos*2,d);
                flags=(flags&1024)|(b&24);
                int mask=8>>pos;
                di=(di&~mask)|((b&4)!=0?mask:0);
                if(type==0){ Frequency(c>>8); Frequency(c&255); }
                break;
            case 2 when (c&0x7000)==0: ecc=$"ECC {c&255:X2}"; break;
            case 6 when d==0x4bd7: plusGroup=b&31; break;
            case 20:
                if(ptyFlag!=(b&16)){ Array.Clear(ptyName); ptyFlag=b&16; }
                Pair(ptyName,(b&1)*4,c); Pair(ptyName,(b&1)*4+2,d);
                break;
            case 28: case 29:
                network=$"EON PI {d:X4} TP {(b>>4)&1}";
                break;
            case 4: case 5:
                int mode=b&0x810;
                if(mode!=textMode){ Array.Clear(rt); tags=""; textMode=mode; }
                int index=(b&15)*(type==4?4:2);
                if(type==4) Pair(rt,index,c);
                Pair(rt,index+(type==4?2:0),d);
                break;
            case 8:
                int mjd=((b&3)<<15)|(c>>1), hour=((c&1)<<4)|(d>>12), minute=(d>>6)&63;
                if(hour<24 && minute<60)
                    clock=new DateTime(1858,11,17).AddDays(mjd).AddHours(hour)
                        .AddMinutes(minute+((d&32)==0?30:-30)*(d&31)).ToString("yyyy-MM-dd HH:mm");
                break;
            case 31: flags=(flags&~16)|(b&16); break;
        }
    }

    public string Name => new string(ps).Replace('\0',' ').Trim();
    public string Text => new string(rt).Split('\r')[0].Replace('\0',' ').Trim();
    public string Status => pi<0 ? "Searching for RDS…" :
        $"PI {pi:X4}    PTY {pty:D2}    TP {On(1024)}    TA {On(16)}    AF {af.Count}    {clock}";
    string On(int bit)=>(flags&bit)!=0?"●":"○";
    public string Details => $"PTYN {new string(ptyName).Replace('\0',' ')}   {ecc}   {network}\r\nRT+ {tags}\r\n"+$"AF MHz   {string.Join(", ",af.Select(x=>(x/10.0).ToString("F1")))}\r\n"+
        $"DI {di:X}    M/S {((flags&8)!=0?"Music":"Speech")}    Groups {Count}\r\n"+
        string.Join("\r\n",groups.Where(x=>x!=null));
}
