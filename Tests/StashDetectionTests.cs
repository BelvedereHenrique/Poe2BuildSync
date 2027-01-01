using System.Drawing;
using System.IO;
using Poe2BuildSync.Loot;
using Xunit;

namespace Poe2BuildSync.Tests;

public class StashDetectionTests
{
    private static Bitmap Stash()
    {
        var frame=new Bitmap(2560,1440);
        using var g=Graphics.FromImage(frame);
        g.Clear(Color.FromArgb(22,18,16));
        g.FillRectangle(Brushes.Cornsilk,290,80,310,25);
        return frame;
    }

    [Theory]
    [InlineData(0,1440)]
    [InlineData(47,1080)]
    [InlineData(0,720)]
    public void DetectsDistinctSlotFramesAndAugmentPages(int offset,int height)
    {
        foreach(string name in LootPack.Data.Tabs.Keys)
        {
            using var frame=Stash();
            var grid=new Placement(name,Top:offset);
            using(var g=Graphics.FromImage(frame))
            {
                foreach(var slot in grid.Slots)
                {
                    var r=grid.Cell(slot,frame.Height);
                    g.FillRectangle(Brushes.BurlyWood,Rectangle.Inflate(r,2,2));
                    g.FillRectangle(Brushes.Black,r);
                    g.FillRectangle(Brushes.MidnightBlue,Rectangle.Inflate(r,-2,-2));
                }
            }
            using var scaled=new Bitmap(frame,height*16/9,height);
            Assert.Equal(grid,Alignment.Detect(scaled,[]));
        }
    }

    [Fact]
    public void OrdinaryGridAndUnrelatedScreensStayUnconfirmed()
    {
        using var frame=Stash();
        using(var g=Graphics.FromImage(frame))
        using(var pen=new Pen(Color.Goldenrod,2))
            for(int y=170;y<1010;y+=70)
            for(int x=20;x<860;x+=70)
                g.DrawRectangle(pen,x,y,70,70);
        Assert.Null(Alignment.Detect(frame,[]));
        using var blank=new Bitmap(1920,1080);
        Assert.Null(Alignment.Detect(blank,[]));
    }

    [Fact]
    public void StampsAreReadRightToLeftWithoutGuessingAnEmptyStamp()
    {
        using var frame=Stash();
        using(var graphics=Graphics.FromImage(frame))
        using(var pen=new Pen(Color.White,2))
        {
            void X(int x)=>Draw(x,4,-4);
            void Draw(int x,int a,int b)
            {
                graphics.DrawLine(pen,x-a,41,x-b,54);
                graphics.DrawLine(pen,x+a,41,x+b,54);
            }
            X(40+51);
            X(40+40);
            Draw(104+33,5,0);
            foreach(var x in new[]{43,49,55}) graphics.DrawLine(pen,104+x,41,104+x,54);
        }
        var panel=new StashPanel(frame);
        Assert.Equal(20,GemReader.ReadLevel(panel,40,0));
        Assert.Equal(8,GemReader.ReadLevel(panel,104,0));
        Assert.Equal(0,GemReader.ReadLevel(panel,168,0));
    }

    internal static Bitmap LocalFrame(string folder,string file)
    {
        var frame=new Bitmap(2560,1440);
        using var panel=new Bitmap(Path.Combine(folder,file));
        using var g=Graphics.FromImage(frame);
        g.DrawImageUnscaled(panel,0,0);
        return frame;
    }

    // Each entry maps a panel image filename to expected counts by full gem name.
    internal static Dictionary<string,Dictionary<string,int>> GemCases(string folder)
    {
        var cases=System.Text.Json.JsonSerializer.Deserialize<Dictionary<string,Dictionary<string,int>>>(
            File.ReadAllText(Path.Combine(folder,"gems.expected.json")))!;
        Assert.NotEmpty(cases);
        return cases;
    }

    [Theory]
    [InlineData(1440)]
    [InlineData(1080)]
    [InlineData(960)]
    [InlineData(900)]
    [InlineData(768)]
    [InlineData(720)]
    public void LocalScrolledGems(int h)
    {
        if(Environment.GetEnvironmentVariable("WAYMARK_TAB_FIXTURES") is not {} folder) return;
        foreach(var (file,counts) in GemCases(folder))
        {
            using var frame=LocalFrame(folder,file);
            using var scaled=new Bitmap(frame,h*16/9,h);
            var grid=Alignment.Detect(scaled,[],out var hits);
            Assert.Equal("Gems",grid?.Tab);
            Assert.Equal(counts.Values.Sum(),hits.Length);
            foreach(var (name,amount) in counts)
                Assert.Equal(amount,hits.Count(g=>g.Name==name));
            foreach(var hit in hits)
            {
                double column=(hit.Center.X*1440d/h-72)/64;
                Assert.InRange(Math.Abs(column-Math.Round(column)),0,.02);
                Assert.InRange(hit.Center.Y*1440d/h,286,968);
            }
        }
    }
}
