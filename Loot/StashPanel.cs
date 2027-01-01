using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Poe2BuildSync.Loot;

// Work in the same 1440-high coordinate space as Slots.json. Read the left
// panel only, once, regardless of the aspect ratio or Windows display scale.
internal sealed class StashPanel
{
    private const int Width=900, Height=1150;
    private readonly int[] _pixels=new int[Width*Height];
    internal int Green(int x,int y)=>(_pixels[y*Width+x]>>8)&255;

    internal StashPanel(Bitmap frame)
    {
        using var sample=new Bitmap(Width,Height,PixelFormat.Format32bppArgb);
        using(var g=Graphics.FromImage(sample))
        {
            if(frame.Height==1440) g.DrawImageUnscaled(frame,0,0);
            else
            {
                float scale=frame.Height/1440f;
                g.InterpolationMode=InterpolationMode.HighQualityBilinear;
                g.PixelOffsetMode=PixelOffsetMode.Half;
                g.DrawImage(frame,new Rectangle(0,0,Width,Height),0f,0f,Width*scale,Height*scale,GraphicsUnit.Pixel);
            }
        }
        var bits=sample.LockBits(new(0,0,Width,Height),ImageLockMode.ReadOnly,sample.PixelFormat);
        try { Marshal.Copy(bits.Scan0,_pixels,0,_pixels.Length); }
        finally { sample.UnlockBits(bits); }
    }

    // Each slot has a thin bright rim beside a black inset. Look for that
    // pair along all four sides, allowing small rounding errors. Requiring
    // both axes keeps shared rows (especially the two Rune pages) distinct.
    private bool Rim(int x,int y,int size,bool vertical,int inward)
    {
        int peak=0;
        for(int offset=-5;offset<=3;offset++)
        {
            int sum=0;
            for(int i=2;i<=10;i++)
            {
                int t=size*i/12, d=inward*offset;
                sum+=vertical ? Green(x+d,y+t) : Green(x+t,y+d);
            }
            if(offset>=-2 && sum<9*49 && peak-sum>9*36) return true;
            peak=Math.Max(peak,sum);
        }
        return false;
    }

    internal Placement? MatchSlots()
    {
        double best=0,second=0;
        Placement? match=null;
        foreach(var (name,slots) in LootPack.Data.Tabs)
        foreach(int shift in new[]{0,47})
        {
            int hits=0;
            foreach(var s in slots)
            {
                int x=s.X,y=s.Y+shift,w=s.Size;
                if(x<6 || y<6 || x+w+6>=Width || y+w+6>=Height) continue;
                int sides=(Rim(x,y,w,false,1)?1:0)+(Rim(x,y+w-1,w,false,-1)?1:0)
                    +(Rim(x,y,w,true,1)?1:0)+(Rim(x+w-1,y,w,true,-1)?1:0);
                if(sides>=3) hits+=sides;
            }
            double score=hits/(4d*slots.Length);
            if(score>best)
            {
                second=best;
                best=score;
                match=new(name,Top:shift);
            }
            else second=Math.Max(second,score);
        }
        return best>=.62 && best-second>=.14 ? match : null;
    }
}
