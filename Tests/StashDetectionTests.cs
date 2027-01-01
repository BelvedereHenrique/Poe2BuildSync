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
        using var panel=new Bitmap(Path.Combine(folder,file+".bmp"));
        using var g=Graphics.FromImage(frame);
        g.DrawImageUnscaled(panel,0,0);
        return frame;
    }

    // Optional private captures. No game screenshots are distributed.
    [Theory]
    [InlineData("2652","K19:1 P19:3 K18:31 P18:5 K17:27 P17:6")]
    [InlineData("2654","K17:27 P17:8 K16:11 K15:10 K14:19 P14:2")]
    [InlineData("2656","K14:19 P14:2 K13:17 P13:2 K12:21 P12:5 K11:11 P11:1")]
    [InlineData("2700","K10:4 P10:2 K9:8 K7:3 K6:12 P6:1 K5:5 P5:2 P4:1")]
    [InlineData("2704","K5:5 P5:2 P4:1 K3:10 K2:10 K1:1 U1:2")]
    [InlineData("2705","K1:1 U1:15 U2:12 U4:3 U5:45")]
    public void LocalScrolledGems(string file,string expected)
    {
        if(Environment.GetEnvironmentVariable("WAYMARK_TAB_FIXTURES") is not {} folder) return;
        var counts=expected.Split(' ').ToDictionary(s=>StashGem.GemName(s[0] switch
            {'K'=>"Skill",'P'=>"Spirit",_=>"Support"},int.Parse(s[1..s.IndexOf(':')]))!,s=>int.Parse(s.Split(':')[1]));
        using var frame=LocalFrame(folder,file);
        foreach(int h in new[]{1440,1080,960,900,768,720})
        {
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
