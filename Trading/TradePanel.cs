using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text.Json;

namespace Poe2BuildSync.Trading;

internal enum TradePanel { Sell, Buy, Exchange }
internal enum TradeRead { Open, Learn, Receipt }

// Sample a fixed part of the title bar once on request. Only the small luminance
// signature and its position are persisted. Different client sizes have separate profiles.
internal sealed record PanelMark(TradePanel Panel,int X,int Y,byte[] Values)
{
    internal const int Width=160,Height=36;
    internal static byte[] Sample(Bitmap frame,int x,int y)
    {
        if (x<0 || y<0 || x>frame.Width-Width || y>frame.Height-Height) return [];
        var pixels=new byte[Width*Height/4];
        int i=0;
        for (int dy=0;dy<Height;dy+=2)
            for (int dx=0;dx<Width;dx+=2)
            {
                var c=frame.GetPixel(x+dx,y+dy);
                pixels[i++]=(byte)((c.R*3+c.G*6+c.B)/10);
            }
        return pixels;
    }
    internal static PanelMark Learn(TradePanel panel,Bitmap frame,Point point)
    {
        int x=point.X-Width/2,y=point.Y-Height/2;
        var pixels=Sample(frame,x,y);
        if (pixels.Length==0 || pixels.Count(p=>p>100)<25 || pixels.Max()-pixels.Min()<70)
            throw new InvalidOperationException("Point to a bright, distinctive panel heading inside PoE2 and try again.");
        return new(panel,x,y,pixels);
    }
    internal static TradePanel? Recognize(IEnumerable<PanelMark> marks,Bitmap frame)
    {
        var matches=new HashSet<TradePanel>();
        foreach (var m in marks)
        {
            var sample=Sample(frame,m.X,m.Y);
            if (sample.Length==0 || m.Values?.Length!=sample.Length) continue;
            // Flat black artwork must not outweigh missing text.
            int ink=0,difference=0;
            for (int i=0;i<sample.Length;i++)
                if (Math.Max(m.Values[i],sample[i])>75)
                {
                    difference+=Math.Abs(m.Values[i]-sample[i]);
                    ink++;
                }
            if (ink>=25 && difference<ink*22) matches.Add(m.Panel);
        }
        return matches.Count==1 ? matches.Single() : null;
    }
}
internal sealed class TradePanels(string folder)
{
    internal static readonly TradePanels Local=new(Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData),"Poe2BuildSync","TradePanels"));
    private string FileName(Size size)=>Path.Combine(folder,$"{size.Width}x{size.Height}.json");
    internal bool Configured(Size size)=>File.Exists(FileName(size));
    private List<PanelMark> Read(Size size)=>Configured(size) ?
        JsonSerializer.Deserialize<List<PanelMark>>(File.ReadAllText(FileName(size))) ?? [] : [];
    internal void Reset(Size size)=>File.Delete(FileName(size));
    internal TradePanel? Check(Bitmap frame)=>PanelMark.Recognize(Read(frame.Size),frame);
    internal void Register(TradePanel panel,Bitmap frame,Point point)
    {
        var mark=PanelMark.Learn(panel,frame,point);
        var marks=Read(frame.Size);
        marks.RemoveAll(m=>m.Panel==panel && Math.Abs((long)m.X-mark.X)<PanelMark.Width);
        if (PanelMark.Recognize(marks.Append(mark),frame)!=panel)
            throw new InvalidOperationException("Two panels match. Choose a title or tab unique to this screen.");
        // Keep a second position for the exchange with inventory open.
        if (marks.Count(m=>m.Panel==panel)>=2) marks.Remove(marks.First(m=>m.Panel==panel));
        marks.Add(mark);
        Directory.CreateDirectory(folder);
        var path=FileName(frame.Size);
        File.WriteAllText(path+".tmp",JsonSerializer.Serialize(marks));
        File.Move(path+".tmp",path,true);
    }
    internal static Bitmap Capture(Rectangle area)
    {
        if (area.Width<160 || area.Height<36 || (long)area.Width*area.Height>40000000 ||
            !System.Windows.Forms.SystemInformation.VirtualScreen.Contains(area))
            throw new InvalidOperationException("Keep the full PoE2 window on screen and try again.");
        var bitmap=new Bitmap(area.Width,area.Height,PixelFormat.Format24bppRgb);
        try
        {
            using var g=Graphics.FromImage(bitmap);
            g.CopyFromScreen(area.Location,Point.Empty,area.Size);
            return bitmap;
        }
        catch { bitmap.Dispose(); throw; }
    }
    internal static string Receipt(Bitmap frame,Point point)
    {
        var area=Rectangle.Intersect(new(Point.Empty,frame.Size),new(point.X-300,point.Y-60,600,120));
        if (area.Width<160 || area.Height<36) throw new InvalidOperationException("Point at the order in PoE2.");
        using var crop=frame.Clone(area,PixelFormat.Format24bppRgb);
        using var data=new MemoryStream();
        crop.Save(data,ImageFormat.Png);
        return Convert.ToBase64String(data.ToArray());
    }
}

internal readonly record struct TradeRatio(int Pay,int Receive)
{
    internal static bool Read(string left,string right,out TradeRatio ratio)
    {
        ratio=default;
        if (!int.TryParse(left,out int a) || !int.TryParse(right,out int b) ||
            a is <1 or >1000000000 || b is <1 or >1000000000) return false;
        ratio=new(a,b);
        return true;
    }
    internal TradeRatio Reduced
    {
        get
        {
            int a=Pay,b=Receive;
            while (b>0) (a,b)=(b,a%b);
            return new(Pay/a,Receive/a);
        }
    }
    internal TradeRatio Step(int direction)
    {
        var unit=Reduced;
        int n=Math.Clamp(Pay/unit.Pay+Math.Sign(direction),1,1000000000/Math.Max(unit.Pay,unit.Receive));
        return new(n*unit.Pay,n*unit.Receive);
    }
}
