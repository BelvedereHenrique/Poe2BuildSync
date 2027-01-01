using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Security.Cryptography;
using Tesseract;

namespace Poe2BuildSync.Loot;

internal interface IRewardTextReader
{
    Reading[] Read(Bitmap frame,bool controller,CancellationToken cancel);
}

internal sealed class RewardReader : IRewardTextReader
{
    // Geometry is relative to the rendered height. Only complete parchment bands
    // are eligible. Text is below the runes on a tall row, beside them on a short one.
    internal static Rectangle[] Lines(Bitmap frame,bool controller)
    {
        int S(double n)=>(int)Math.Round(n*frame.Height/1440);
        int x=S(controller?228:70),end=S(724),top=S(controller?345:202),bottom=S(controller?1094:920);
        if (frame.Width<=end || frame.Height<480) return [];
        bool Paper(int y)
        {
            int light=0;
            for (int i=0;i<48;i++)
            {
                var c=frame.GetPixel(x+(end-x)*(i+1)/49,y);
                if (c.R>=164 && c.G>=143 && c.B>=103 && c.R>=c.B+6) light++;
            }
            return light>=29;
        }
        List<Rectangle> lines=[];
        int start=-1,last=-1;
        for (int y=top;y<=bottom;y++)
        {
            if (y<bottom && Paper(y))
            {
                if (start<0) start=y;
                last=y;
                continue;
            }
            if (start<0 || y-last<=S(7) && y<bottom) continue;
            int height=last+1-start;
            bool tall=height>=S(86);
            if ((tall ? height<=S(110) : height>=S(48) && height<=S(68)) && last<bottom-S(4))
            {
                int left=tall ? x : S(220);
                int lineTop=tall ? last-S(38) : start+S(5);
                lines.Add(Rectangle.FromLTRB(left,lineTop,end-S(5),last-S(3)));
            }
            start=-1;
        }
        return lines.ToArray();
    }
    private static readonly object ReadingLock=new();
    internal static TesseractEngine Engine()
    {
        var folder=Path.Combine(AppContext.BaseDirectory,"Loot","ocr");
        using var data=File.OpenRead(Path.Combine(folder,"eng.traineddata"));
        if(Convert.ToHexString(SHA256.HashData(data))!="7D4322BD2A7749724879683FC3912CB542F19906C83BCC1A52132556427170B2")
            throw new InvalidDataException("Unexpected recognition model.");
        return new TesseractEngine(folder,"eng",EngineMode.LstmOnly);
    }

    internal static byte[] Png(Bitmap bitmap)
    {
        using var buffer=new MemoryStream();
        bitmap.Save(buffer,System.Drawing.Imaging.ImageFormat.Png);
        return buffer.ToArray();
    }
    private static Reading Recognize(TesseractEngine engine,Bitmap frame,Rectangle line,CancellationToken cancel)
    {
        using var crop=frame.Clone(line,PixelFormat.Format24bppRgb);
        var original=Png(crop);
        int threshold=124;
        Reading? best=null;
        foreach (var t in new[]{threshold,90,151,73,170})
        {
            cancel.ThrowIfCancellationRequested();
            using var gray=frame.Clone(line,PixelFormat.Format24bppRgb);
            for (int y=0;y<gray.Height;y++)
                for(int x=0;x<gray.Width;x++)
                    gray.SetPixel(x,y,gray.GetPixel(x,y).G<t ? Color.Black : Color.White);
            var factor=2880d/frame.Height;
            using var large=new Bitmap((int)(crop.Width*factor)+32,(int)(crop.Height*factor)+32);
            using (var g=Graphics.FromImage(large))
            {
                g.Clear(Color.White);
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                g.DrawImage(gray,new Rectangle(16,16,large.Width-32,large.Height-32));
            }
            using var pix=Pix.LoadFromMemory(Png(large));
            using var page=engine.Process(pix,PageSegMode.SingleLine);
            var text=page.GetText().Trim();
            var reading=new Reading(text,line.Y,line.Height,original,page.GetMeanConfidence()<.52f);
            var result=Rewards.Parse(reading,"",[]);
            if (result.Name!=null && result.Count!=null) return reading;
            if (best==null || result.Name!=null || best.Raw=="") best=reading;
        }
        return best!;
    }
    public Reading[] Read(Bitmap frame,bool controller,CancellationToken cancel)
    {
        var areas=Lines(frame,controller);
        if (areas.Length==0) return [];
        lock(ReadingLock)
        {
            cancel.ThrowIfCancellationRequested();
            using var engine=Engine();
            var rows=areas.Select(r=>Recognize(engine,frame,r,cancel)).ToArray();
            // Require a relevant stack or catalog entry, never return text from an unrelated screen.
            return rows.Any(r=>Rewards.Parse(r,"",[]) is {Name:not null} or {Count:not null}) ? rows : [];
        }
    }
}
