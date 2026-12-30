using System.Drawing;

namespace Poe2BuildSync.Trading;

// Safety check for the single Enter that accepts an open currency dropdown.
// The English selector has a brown selection band, a column of icons and gold
// labels on black. Compare the selected label and at least one adjacent label.
// End positions are measured relative to a 320-wide row, including its icon.
internal static class MerchantCurrencyMenu
{
    internal static bool Matches(Bitmap frame,string unit)
    {
        (int above,int selected,int below) = unit switch
        {
            "Ex"    => (0,168,259),
            "Div"   => (254,158,155),
            "Chaos" => (158,155,246),
            "Alch"  => (241,213,243),
            "Annul" => (213,243,147),
            "Regal" => (243,147,238),
            "Vaal"  => (199,136,195),
            _       => (0,0,0)
        };
        if (selected==0) return false;
        Rectangle? match=null;
        // Sample the empty right end of the band. The menu may scroll, open
        // above the selector or appear anywhere on a multi-monitor desktop.
        for (int y=0;y<frame.Height;y+=10)
        for (int x=0;x<frame.Width;x+=16)
        {
            if (match?.Contains(x,y)==true || !Brown(frame.GetPixel(x,y))) continue;
            int top=y,bottom=y+1;
            while (top>0 && y-top<80 && Brown(frame.GetPixel(x,top-1))) top--;
            while (bottom<frame.Height && bottom-top<80 && Brown(frame.GetPixel(x,bottom))) bottom++;
            int height=bottom-top;
            if (height is <16 or >=80) continue;
            int left=x,right=x+1;
            while (left>0 && x-left<10*height && Brown(frame.GetPixel(left-1,top))) left--;
            while (right<frame.Width && right-left<10*height && Brown(frame.GetPixel(right,top))) right++;
            int width=right-left;
            if (Math.Abs(height-width*35d/320)>2 || x-left<width*0.8) continue;
            var band=new Rectangle(left,top,width,height);
            if (!LabelMatches(frame,band,selected,true)) continue;
            var prev=band with {Y=top-height};
            var next=band with {Y=bottom};
            if (!(above>0 && LabelMatches(frame,prev,above,false)) && !LabelMatches(frame,next,below,false)) continue;
            if (match!=null) return false;
            match=band;
        }
        return match!=null;
    }

    private static bool Brown(Color c)=>Math.Abs(c.R-55)<=6 && Math.Abs(c.G-49)<=6 && Math.Abs(c.B-42)<=6;

    private static bool LabelMatches(Bitmap frame,Rectangle row,int expectedEnd,bool highlighted)
    {
        if (row.Top<0 || row.Bottom>frame.Height) return false;
        int Scale(int n)=>(int)Math.Round(n*row.Width/320d);
        // Both margins are clear of the icon and label.
        for (int y=row.Top+row.Height/4;y<row.Bottom-row.Height/4;y+=3)
        foreach (int x in new[]{row.Left+Scale(3),row.Right-Scale(10)})
        {
            var c=frame.GetPixel(x,y);
            if (highlighted ? !Brown(c) : Math.Max(c.R,Math.Max(c.G,c.B))>32) return false;
        }
        int icon=0,ink=0,end=0;
        for (int y=row.Top+2;y<row.Bottom-2;y+=2)
        for (int x=row.Left+Scale(5);x<row.Right;x++)
        {
            var c=frame.GetPixel(x,y);
            if (c.R<143 || c.G<124 || c.B<84) continue;
            if (x<row.Left+Scale(39)) icon++;
            else { ink++;end=Math.Max(end,x-row.Left+1); }
        }
        return icon>row.Height*row.Height/60 && ink>row.Height*row.Height/10 &&
            Math.Abs(end-Scale(expectedEnd))<=Math.Max(3,Scale(5));
    }
}
