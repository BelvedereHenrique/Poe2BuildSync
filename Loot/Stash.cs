using System.Drawing;

namespace Poe2BuildSync.Loot;

// Bounds of a cell in physical client pixels, with an optional offset for tab folders.
internal sealed record Placement(string Tab="Currency",int Left=0,int Top=0,int Scale=100)
{
    internal Slot[] Slots=>LootPack.Data.Tabs.GetValueOrDefault(Tab,[]);
    internal Rectangle Cell(Slot slot,int height)
    {
        double f=height/1440d;
        int Edge(int offset,int v)=>(int)Math.Round(f*(offset+v*Scale/100d));
        int size=(int)Math.Round(f*slot.Size*Scale/100d);
        return new(Edge(Left,slot.X),Edge(Top,slot.Y),size,size);
    }
    internal bool Fits(Size size)=>LootPack.Data.Tabs.ContainsKey(Tab) && Scale is >=65 and <=140 &&
        Slots.All(s=>new Rectangle(Point.Empty,size).Contains(Cell(s,size.Height)));
}

internal sealed record Alignment(int Width,int Height,Placement Grid,byte[] Sample,int Revision=1)
{
    internal bool Matches(Bitmap frame)
    {
        if (Revision!=1 || frame.Width!=Width || frame.Height!=Height || Grid?.Tab==null || Sample==null || !Grid.Fits(frame.Size)) return false;
        var observed=Fingerprint(frame,Grid);
        if (Sample.Length!=observed.Length || Sample.Length<60) return false;
        int count=Sample.Length/3;
        for(int i=0;i<3;i++)
        {
            int error=0;
            for(int j=i*count;j<(i+1)*count;j++) error+=Math.Min(64,Math.Abs(Sample[j]-observed[j]));
            if (error>count*11) return false;
        }
        return true;
    }

    // Three distributed groups of edge points, well clear of stack text.
    // These are brightness samples, never a saved game frame.
    internal static byte[] Fingerprint(Bitmap frame,Placement grid)
    {
        var slots=grid.Slots.OrderBy(s=>s.Y).ThenBy(s=>s.X).ToArray();
        var values=new List<byte>();
        for(int i=0;i<18;i++)
        {
            var c=grid.Cell(slots[i*(slots.Length-1)/17],frame.Height);
            for(int j=1;j<=6;j++)
            {
                int x=c.Left+c.Width*j/7;
                int y=c.Top+c.Height*j/7;
                values.Add(frame.GetPixel(x,c.Bottom-1).G);
                values.Add(frame.GetPixel(c.Right-1,y).G);
                values.Add(frame.GetPixel(x,c.Bottom-c.Height/5).G);
                values.Add(frame.GetPixel(c.Left+c.Width/2,y).G);
            }
        }
        return values.ToArray();
    }
    internal static Alignment? Learn(Bitmap frame,Placement grid)
    {
        if (!grid.Fits(frame.Size)) return null;
        var sample=Fingerprint(frame,grid);
        if(sample.Max()-sample.Min()<42) return null;
        return new(frame.Width,frame.Height,grid,sample);
    }

    internal static Placement? Detect(Bitmap frame,IEnumerable<Alignment> known)
        =>Detect(frame,known,out _);

    internal static Placement? Detect(Bitmap frame,IEnumerable<Alignment> known,out GemHit[] gems)
    {
        gems=[];
        if(frame.Height<480 || frame.Width<frame.Height) return null;
        var matches=known.Where(k=>k.Matches(frame)).Select(k=>k.Grid).Distinct().Take(2).ToArray();
        if(matches.Length>0) return matches.Length==1 ? matches[0] : null;
        // Currency has a distinctive empty vertical well between two columns of
        // small slots. Require its inset, the bright stash title and slot borders.
        double z=frame.Height/1440d;
        int Green(int x,int y)=>frame.GetPixel((int)Math.Round(x*z),(int)Math.Round(y*z)).G;
        if (Enumerable.Range(0,40).Count(i=>Green(304+i*7,89)>175)<23) return null;
        var panel=new StashPanel(frame);
        foreach(int shift in new[]{0,47})
        {
            if(!GemReader.IsOpen(panel,shift)) continue;
            gems=GemReader.Read(panel,shift,z);
            return new("Gems",Top:shift);
        }
        foreach(int shift in new[]{0,47})
        {
            int dark=0,edge=0;
            for(int y=506;y<=680;y+=8)
            {
                if (Green(398,y+shift)<44 && Green(485,y+shift)<44) dark++;
                if (Enumerable.Range(0,7).Any(i=>Green(385+i,y+shift)>66)) edge++;
            }
            if (dark<18 || edge<12) continue;
            var grid=new Placement(Top:shift);
            int hits=0;
            foreach(var slot in grid.Slots)
            {
                int y=slot.Y+shift;
                var stripe=Enumerable.Range(-6,12).Select(i=>Enumerable.Range(1,7)
                    .Average(j=>Green(slot.X+j*9,y+i))).ToArray();
                if (stripe.Max()-stripe.Min()>36 && stripe.Min()<55) hits++;
            }
            if(hits>=24) return grid;
        }
        return panel.MatchSlots();
    }
}
