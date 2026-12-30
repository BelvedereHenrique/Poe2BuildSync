using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Poe2BuildSync.Trials;

// Normalized physical coordinates for the centered 5:3 panel in the PoE2 reference.
// No fixed topology is filled in. Every suggested room and passage needs pixel evidence.
internal sealed class FloorReader
{
    internal const int Width=1200, Height=720;
    internal string Viewport {get;}
    private readonly int[] _pixels=new int[Width*Height];
    internal FloorReader(Bitmap frame)
    {
        if(frame.Width<frame.Height || frame.Height<480 || (long)frame.Width*frame.Height>40000000)
            throw new InvalidDataException("Use a full landscape game screenshot.");
        Viewport=$"keyboard/1/{frame.Width}x{frame.Height}";
        int w=(int)Math.Round(frame.Height*5d/6);
        var source=new Rectangle((frame.Width-w)/2,(int)Math.Round(frame.Height*5d/24),w,frame.Height/2);
        using var normalized=new Bitmap(Width,Height,PixelFormat.Format32bppArgb);
        using(var g=Graphics.FromImage(normalized))
            g.DrawImage(frame,new Rectangle(0,0,Width,Height),source,GraphicsUnit.Pixel);
        var data=normalized.LockBits(new(0,0,Width,Height),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        try { Marshal.Copy(data.Scan0,_pixels,0,_pixels.Length); }
        finally { normalized.UnlockBits(data); }
    }

    internal int Sample(int x,int y)=>_pixels[Math.Clamp(y,0,Height-1)*Width+Math.Clamp(x,0,Width-1)];
    internal int[] View(Colors colors,int mask)
    {
        if(mask==0) return _pixels;
        var output=new int[_pixels.Length];
        for(int i=0;i<output.Length;i++)
            output[i]=Match(_pixels[i],mask==1?colors.Room:colors.Path,mask==1)?
                (mask==1?Color.Wheat:Color.Aquamarine).ToArgb():Color.FromArgb(21,21,20).ToArgb();
        return output;
    }

    private static bool Match(int pixel,int? sample,bool room)
    {
        int r=pixel>>16&255,g=pixel>>8&255,b=pixel&255;
        if(sample is {} s)
        {
            int dr=r-(s>>16&255),dg=g-(s>>8&255),db=b-(s&255);
            return dr*dr+dg*dg+db*db<=39*39;
        }
        // Uncalibrated warm metal or bright neutral strokes. The geometric
        // checks below still have to pass before presenting a suggestion.
        return room ? r>135 && g>80 && r>b+28 && r>=g :
            r>140 && g>105 && b>48 && r+22>=g;
    }
    private double FrameScore(int x,int y,int? color)
    {
        // Merge small holes in a room's border within each of four bands.
        int sides=0,total=0;
        for(int side=0;side<4;side++)
        {
            int hits=0;
            for(int i=-27;i<=27;i+=3)
            {
                for(int d=35;d<=51;d++)
                {
                    int u=x+(side<2?i:side==2?-d:d);
                    int v=y+(side>=2?i:side==0?-d:d);
                    if(Match(Sample(u,v),color,true)) {hits++;break;}
                }
            }
            if(hits>=6) sides++;
            total+=hits;
        }
        if(sides<3 || total<32) return 0;
        // Reject flat areas, including a bad colour picked in empty space.
        int interior=0;
        for(int dx=-20;dx<=20;dx+=5)
            for(int dy=-20;dy<=20;dy+=5)
                if(Match(Sample(x+dx,y+dy),color,true)) interior++;
        return interior>57?0:total-interior*.35;
    }

    private bool PathFits(Room from,Room to,int? sample)
    {
        double slope=(double)(to.Y-from.Y)/(to.X-from.X);
        int start=from.X+50,end=to.X-50;
        List<(double X,double Y)> points=[];
        for(int x=start;x<=end;x++)
        {
            double expected=from.Y+(x-from.X)*slope;
            int y=(int)Math.Round(expected);
            // Keep the closest inlier at each x. A crossing contributes a
            // single sample to each hypothesis, never an intermediate node.
            for(int d=0;d<=9;d++)
            {
                int next=y+(d%2==0?d/2:-(d+1)/2);
                if(!Match(Sample(x,next),sample,false)) continue;
                if(!Match(Sample(x,next+10),sample,false) || !Match(Sample(x,next-10),sample,false))
                    points.Add((x,next));
                break;
            }
        }
        if(points.Count<12 || points.Count<.55*(end-start) || points[0].X>start+12 || points[^1].X<end-12)
            return false;
        double mx=points.Average(p=>p.X),my=points.Average(p=>p.Y);
        var variance=points.Sum(p=>(p.X-mx)*(p.X-mx));
        if(variance<1) return false;
        double gradient=points.Sum(p=>(p.X-mx)*(p.Y-my))/variance;
        double Predict(double x)=>my+(x-mx)*gradient;
        return Math.Abs(Predict(from.X)-from.Y)<15 && Math.Abs(Predict(to.X)-to.Y)<15 &&
            points.Average(p=>Math.Abs(Predict(p.X)-p.Y))<3;
    }

    internal Floor Scan(Colors colors,int floor)
    {
        List<Room> rooms=[];
        for(int c=0;c<Room.Centers.Length;c++)
        {
            var seeds=Enumerable.Range(1,11).Select(i=>i*60);
            if(c==0) seeds=floor==1?[350,360,198,504]:[198,350,504,360];
            var candidates=seeds.SelectMany(y=>Enumerable.Range(-3,7).Select(k=>y+k*4))
                .Select(y=>(Y:y,Score:FrameScore(Room.Centers[c],y,colors.Room)))
                .Where(p=>p.Score>0).OrderByDescending(p=>p.Score);
            List<int> found=[];
            foreach(var p in candidates)
                if(found.All(y=>Math.Abs(y-p.Y)>=90)) found.Add(p.Y);
            if(found.Count>6) return Floor.Empty;
            foreach(int y in found.Order())
                rooms.Add(new(rooms.Count+1,c,y,[],c==0,c==Room.Centers.Length-1));
        }
        var links=(from a in rooms from b in rooms where b.Column==a.Column+1 &&
            PathFits(a,b,colors.Path) select new Passage(a.Id,b.Id,true)).ToArray();
        if(rooms.Count==0 || rooms.Count>48) return Floor.Empty;
        return new(rooms.ToArray(),links,Viewport:Viewport);
    }
}
