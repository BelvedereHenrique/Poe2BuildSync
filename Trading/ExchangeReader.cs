using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Poe2BuildSync.Loot;
using Tesseract;

namespace Poe2BuildSync.Trading;

// One frame per keypress. The game prints "I want : I have", opposite the route direction.
internal sealed record ExchangeOffer(string From,string To,long Give,long Get,long? Stock,long? Gold,
    long? OrderGive=null,long? OrderGet=null)
{
    internal bool DifferentOrder=>OrderGive is long pay && OrderGet is long receive && (Int128)pay*Get!=(Int128)receive*Give;
}

internal static class ExchangeReader
{
    internal readonly record struct Panel(int X,int Y,double Scale)
    {
        internal Rectangle Box(int x,int y,int width,int height) =>
            new(X+(int)Math.Round(x*Scale),Y+(int)Math.Round(y*Scale),
                (int)Math.Round(width*Scale),(int)Math.Round(height*Scale));
    }

    // Find the two equal selector frames by their long top borders above a dark inset.
    // The amount fields between them may be covered by the stock tooltip.
    internal static Panel? Locate(Bitmap frame,CancellationToken cancel)
    {
        if (frame.Width<460 || frame.Height<165) return null;
        var data=frame.LockBits(new(0,0,frame.Width,frame.Height),ImageLockMode.ReadOnly,PixelFormat.Format24bppRgb);
        try
        {
            byte[] row=new byte[frame.Width*3],next=new byte[frame.Width*3];
            Marshal.Copy(data.Scan0,next,0,next.Length);
            List<(int left,int right)> runs=[];
            for(int y=1;y<frame.Height*2/3;y++)
            {
                if ((y&63)==0) cancel.ThrowIfCancellationRequested();
                (row,next)=(next,row);
                Marshal.Copy(data.Scan0+data.Stride*y,next,0,next.Length);
                int start=-1,last=-1;
                runs.Clear();
                for(int x=0;x<frame.Width;x++)
                {
                    if(row[x*3+1]>=100 && next[x*3+1]<55)
                    {
                        if(start<0) start=x;
                        last=x;
                        continue;
                    }
                    if(start<0 || x-last<4) continue;
                    if(last-start>=80)
                    {
                        foreach(var a in runs)
                        {
                            double scale=(last-a.right)/665.0;
                            if(scale is <.43 or >3.5 || Math.Min(a.right-a.left,last-start)<190*scale ||
                               Math.Max(a.right-a.left,last-start)>303*scale) continue;
                            var p=new Panel((int)Math.Round(a.right+191*scale),y-1+(int)Math.Round(27*scale),scale);
                            if (new Rectangle(Point.Empty,frame.Size).Contains(p.Box(-477,-90,954,169))) return p;
                        }
                        runs.Add((start,last));
                    }
                    start=-1;
                }
            }
        }
        finally { frame.UnlockBits(data); }
        return null;
    }

    internal static ExchangeOffer Read(Bitmap frame,string[] names,CancellationToken cancel)
    {
        var panel=Locate(frame,cancel) ?? throw new InvalidOperationException("Show Currency Exchange with both currency names visible.");
        using var engine=RewardReader.Engine();
        string Text(int x,int y,int w,int h,int threshold=130,bool digits=false,bool red=false)
        {
            cancel.ThrowIfCancellationRequested();
            var rect=panel.Box(x,y,w,h);
            if(!new Rectangle(Point.Empty,frame.Size).Contains(rect)) return "";
            using var gray=frame.Clone(rect,PixelFormat.Format24bppRgb);
            int count=0;
            for(int yy=0;yy<gray.Height;yy++)
                for(int xx=0;xx<gray.Width;xx++)
                {
                    var c=gray.GetPixel(xx,yy);
                    bool ink=(red ? c.R : c.G)>threshold;
                    if (ink) count++;
                    gray.SetPixel(xx,yy,ink ? Color.Black : Color.White);
                }
            if(count<4 || count>gray.Width*gray.Height*.56) return "";
            using var scaled=new Bitmap(3*w+32,3*h+32);
            using(var g=Graphics.FromImage(scaled))
            {
                g.Clear(Color.White);
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                g.DrawImage(gray,new Rectangle(16,16,w*3,h*3));
            }
            engine.SetVariable("tessedit_char_whitelist",digits ? "0123456789:,." : "");
            using var pix=Pix.LoadFromMemory(RewardReader.Png(scaled));
            using var page=engine.Process(pix,PageSegMode.SingleLine);
            return page.GetText().Trim();
        }

        string Name(int x)
        {
            static string Fold(string name)=>string.Concat(name.Where(char.IsLetterOrDigit)).ToLowerInvariant();
            foreach(int t in new[]{125,95,160})
            {
                string raw=Fold(Text(x,-17,228,34,t));
                var matches=names.Where(n=>Fold(n)==raw).Distinct().Take(2).ToArray();
                if (matches.Length==1) return matches[0];
            }
            throw new InvalidOperationException("Couldn’t identify both currencies. Close the picker or enter the rate manually.");
        }
        var to=Name(-423);
        var from=Name(242);
        if(to==from) throw new InvalidOperationException("Choose two different currencies.");
        var (give,get)=Ratio(Text(-109,-72,218,25,155,true)) ??
            throw new InvalidOperationException("No clear Market Ratio. Wait for the quote, then scan again.");

        // The tooltip covers the order fields. Use only its first, matching row.
        // Lower price levels and the aggregated final row cannot fill at this price.
        if (Ratio(Text(-120,-5,107,26,191,true)) is {} best)
        {
            long? stock=Count(Text(16,-5,87,26,191,true));
            if (best!=(give,get) || stock==null || stock!=Count(Text(16,-5,87,26,173,true)))
                throw new InvalidOperationException("Stock and ratio unclear. Hover Market Ratio and try again.");
            return new(from,to,give,get,stock,null);
        }

        var want=Count(Text(-168,-14,93,28,125,true,true)) ?? Count(Text(-168,-14,93,28,91,true,true));
        var have=Count(Text(75,-14,92,28,125,true,true)) ?? Count(Text(75,-14,92,28,91,true,true));
        if (Ratio(Text(-109,-72,218,25,133,true))!=(give,get))
            throw new InvalidOperationException("Market Ratio unclear. Hover the ratio to scan available stock.");
        long? total=Count(Text(-16,52,111,25,136,true));
        long? fee=have!=null && total%want==0 && total==Count(Text(-16,52,111,25,156,true)) ? total/want : null;
        return new(from,to,give,get,null,fee,have,want);
    }

    private static long? Count(string text) =>
        Regex.IsMatch(text,@"^(?:[0-9]{1,9}|[0-9]{1,3}(?:,[0-9]{3}){1,2})$") &&
        long.TryParse(text,NumberStyles.AllowThousands,CultureInfo.InvariantCulture,out long n) && n>0 ? n : null;

    internal static (long give,long get)? Ratio(string text)
    {
        var parts=text.Replace(" ","").Split(':');
        if (parts.Length!=2 || !parts.All(p=>Regex.IsMatch(p,@"^[0-9]{1,7}(?:\.[0-9]{1,4})?$"))) return null;
        long Units(string part)=>(long)(decimal.Parse(part,CultureInfo.InvariantCulture)*10000);
        long get=Units(parts[0]),give=Units(parts[1]);
        if(get<=0 || give<=0 || (give!=10000 && get!=10000)) return null;
        long a=get,b=give;
        while (b>0) (a,b)=(b,a%b);
        return give/a<=999999999 && get/a<=999999999 ? (give/a,get/a) : null;
    }
}
