using System.Drawing;

namespace Poe2BuildSync.Loot;

internal sealed record GemHit(Point Center,string Name);

internal static class GemReader
{
    // At 1440p the twelve columns stay fixed. Row positions vary continuously
    // with scrolling, and the level headings can be clipped or misleading.
    internal static bool IsOpen(StashPanel panel,int shift)
    {
        // The four filter buttons each have a light symbol and a dark inset.
        foreach(int x in new[]{83,283,484,683})
        {
            int light=0,dark=0;
            for(int i=-6;i<=6;i+=2)
            for(int j=-6;j<=6;j+=2)
            {
                if(panel.Green(x+i,211+j+shift)>150) light++;
                if(panel.Green(x+i+24,199+j+shift)<85) dark++;
            }
            if(light<32 || dark<30) return false;
        }
        return true;
    }

    // Mean green channel of 8x8 blocks above the numeral. The three
    // silhouettes are distinct even though their palettes are similar.
    private static readonly (string Family,byte[] Blocks)[] Icons=
    [
        ("Skill", [
            12,11,25,52,82,60,97,15, 11,86,53,121,151,193,179,13,
            88,96,54,112,169,166,127,29, 115,176,79,174,192,130,63,53,
            86,149,97,109,144,105,79,24]),
        ("Spirit", [
            12,12,30,55,43,59,73,22, 12,62,93,106,124,143,184,42,
            33,132,167,188,184,192,146,16, 57,159,202,223,165,188,112,25,
            49,136,181,166,113,79,49,21]),
        ("Support", [
            16,10,22,71,108,82,80,20, 17,44,172,163,114,81,78,54,
            21,140,243,202,140,79,113,44, 34,199,191,150,119,73,122,55,
            54,119,219,195,101,83,107,31])
    ];

    internal static GemHit[] Read(StashPanel panel,int shift,double scale)
    {
        List<GemHit> hits=[];
        const int start=255,end=999;
        int[] sums=new int[(end-start+1)*8];
        for(int x=40;x<808;x+=64)
        {
            // Column-wise prefix sums let every possible row share the
            // same block averages, including rows between level headings.
            for(int y=0;y<end-start;y++)
            for(int block=0;block<8;block++)
            {
                int index=y*8+block, sum=sums[index];
                for(int i=0;i<8;i++) sum+=panel.Green(x+block*8+i,y+start+shift);
                sums[index+8]=sum;
            }
            int best=int.MaxValue,top=0;
            string? family=null;
            for(int y=0;y<=end-start-64;y++)
            {
                foreach(var icon in Icons)
                {
                    int error=0;
                    for(int i=0;i<icon.Blocks.Length;i++)
                    {
                        int index=y*8+(i/8)*64+i%8;
                        error+=Math.Abs((sums[index+64]-sums[index])/64-icon.Blocks[i]);
                        if(error>=best) break;
                    }
                    if(error<best && error<icon.Blocks.Length*15)
                        (best,top,family)=(error,y,icon.Family);
                }
                // Refine to a local minimum before advancing past this cell.
                if(family==null || (y<top+6 && y<end-start-64)) continue;
                int row=top+start+shift;
                int level=ReadLevel(panel,x,row);
                if(StashGem.GemName(family,level) is {} name)
                    hits.Add(new(new((int)Math.Round((x+32)*scale),(int)Math.Round((row+32)*scale)),name));
                y=top+56;
                family=null;
                best=int.MaxValue;
            }
        }
        return hits.ToArray();
    }

    private static readonly string[] Numerals=["","I","II","III","IV","V","VI","VII","VIII","IX","X",
        "XI","XII","XIII","XIV","XV","XVI","XVII","XVIII","XIX","XX"];

    // Read the right-aligned stamp independently of the heading. In particular,
    // support tiers I through V can all occur within the same Level 1 group.
    internal static int ReadLevel(StashPanel panel,int x,int y)
    {
        int winner=0,best=0;
        for(int dy=-2;dy<=2;dy++)
        for(int level=1;level<Numerals.Length;level++)
        {
            string digits=Numerals[level];
            int right=x+57,total=0,weakest=255,strongest=0;
            for(int i=digits.Length-1;i>=0;i--)
            {
                char digit=digits[i];
                int width=digit=='I'?6:digit=='V'?13:11;
                int contrast=0;
                for(int dx=-2;dx<=1;dx++)
                    contrast=Math.Max(contrast,Stroke(panel,right-width/2+dx,y+40+dy,digit));
                weakest=Math.Min(weakest,contrast);
                strongest=Math.Max(strongest,contrast);
                total+=contrast-50;
                right-=width;
            }
            // A longer valid reading beats its suffix (XVIII vs VIII), but a
            // faint streak in the artwork must not count as a leading digit.
            if(weakest>=58 && weakest*5>=strongest*2 && total>best)
                (best,winner)=(total,level);
        }
        return winner;
    }

    // Sample along the white strokes and just outside their black outline.
    private static int Stroke(StashPanel panel,int cx,int y,char digit)
    {
        int sum=0;
        for(int i=1;i<=12;i++)
        {
            int d=digit switch
            {
                'I'=>0,
                'V'=>5-(i*4+5)/10,
                _=>(Math.Abs(2*i-13)*3+5)/10
            };
            int left=cx-d,right=cx+d;
            sum+=panel.Green(left,y+i)+panel.Green(right,y+i)
                -panel.Green(left-3,y+i)-panel.Green(right+3,y+i);
        }
        return sum/24;
    }
}
