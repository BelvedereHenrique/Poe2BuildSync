using Poe2BuildSync.Trials;
using System.Drawing;
using System.IO;
using Xunit;

namespace Poe2BuildSync.Tests;

public class TrialTests
{
    internal static Bitmap Frame(bool obscured=false)
    {
        var image=new Bitmap(2560,1440);
        using var g=Graphics.FromImage(image);
        g.Clear(Color.Black);
        g.TranslateTransform(680,300);
        using var border=new Pen(Color.Goldenrod,4);
        using var line=new Pen(Color.LightBlue,4);
        void Link(int column,int y,int dest)=>g.DrawLine(line,Room.Centers[column],y,Room.Centers[column+1],dest);
        Link(0,350,240);
        Link(0,350,480);
        Link(1,240,480);
        if(!obscured) Link(1,480,240);
        for(int i=0;i<3;i++)
            foreach(int y in i==0?new[]{350}:new[]{240,480})
            {
                var area=new Rectangle(Room.Centers[i]-46,y-46,92,92);
                g.FillRectangle(Brushes.Black,area);
                g.DrawRectangle(border,area);
            }
        return image;
    }

    [Theory]
    [InlineData(1,false)]
    [InlineData(2,true)]
    [InlineData(3,false)]
    [InlineData(4,true)]
    public void ScanCrossingsAndPartialMaps(int number,bool hidden)
    {
        var samples=new Colors(Color.Goldenrod.ToArgb(),Color.LightBlue.ToArgb());
        using var image=Frame(hidden);
        var scan=new FloorReader(image);
        var result=scan.Scan(samples,number);
        Assert.Equal(5,result.Rooms.Length);
        Assert.Equal(hidden?3:4,result.Links.Length);
        Assert.All(result.Links,l=>Assert.True(l.Provisional));
        Assert.False(Route.Calculate(result,true).ExitKnown);
        Assert.True(result.Valid());
        var edited=result.Set(result.Rooms[1] with {Tags=["Gauntlet"]}).Connect(1,2);
        var merged=result.Reconcile(edited);
        Assert.False(Assert.Single(merged.Links,p=>p.From==1 && p.To==2).Provisional);
        Assert.Equal("Gauntlet",merged.Find(2)!.Tags[0]);
        using var blank=new Bitmap(1280,720);
        Assert.Empty(new FloorReader(blank).Scan(new(),1).Rooms);
    }

    [Fact]
    public void OtherGamePanelsDoNotLookLikeACompleteFloor()
    {
        foreach(string key in new[]{"WAYMARK_REWARD_FILE","WAYMARK_STASH_FILE"})
        {
            if(Environment.GetEnvironmentVariable(key) is not {} path) continue;
            using var image=new Bitmap(path);
            var result=new FloorReader(image).Scan(new(),1);
            Assert.False(result.Rooms.Length>=3 && result.Links.Length>=2);
        }
    }
    internal static string Copy(string relic,string stat)=>$"Item Class: Relics\nRarity: Magic\nRugged {relic} Relic of Honour\n--------\nItem Level: 80\n--------\n{{ Prefix Modifier (Tier: 1) }}\n{stat}\n--------\nPlace this item on the Relic Altar at the start of the Trial of the Sekhemas";
    internal static Relic Piece(string type,string stat)=>Relic.Parse(Copy(type,stat))!;

    [Fact]
    public void FootprintsHaveNoWrapAndOwnersCountOnce()
    {
        foreach(var (name,(w,h)) in Relic.Sizes)
        {
            var owner=Piece(name,"+5% to Honour Resistance");
            int last=20-w-5*(h-1);
            Assert.Equal(w*h,new Placed(owner,last).Cells().Length);
            Assert.Empty(new Placed(owner,last+1).Cells());
            var b=Altar.Empty.Put(new(owner,last));
            Assert.Equal(owner,b.At(19)!.Item);
            Assert.Equal(5,Assert.Single(b.Totals()).Value);
        }
        var coffer=Piece("Coffer","+10(8-12)% to Honour Resistance");
        var urn=Piece("Urn","+5% to Honour Resistance");
        var board=Altar.Empty.Put(new(coffer,0)).Put(new(urn,2));
        Assert.Equal(15,board.Totals()[0].Value);
        Assert.Equal(15,board.Put(new(coffer,10)).Totals()[0].Value);
        Assert.Throws<InvalidOperationException>(()=>board.Put(new(urn,1)));
        Assert.Single(board.Put(new(urn,1),true).Items);
        Assert.False((Altar.Empty with {Locked=[6]}).Fits(new(coffer,0)));
        Assert.Empty(board.Remove(board.At(6)!.Item.Id).At(0)?.Cells()??[]);
        Assert.Null(Relic.Parse("Rarity: Magic\nLeather Belt\n--------\n+5% to Honour Resistance"));
        Assert.Null(Relic.Parse(null));
        Assert.Equal(35,Relic.Effects.Length);
    }

    [Fact]
    public void ConditionalEffectsAndLocator()
    {
        var a=Piece("Urn","Bosses take 8% increased Damage\n+0,3(0,2-0,4) metres to Dodge Roll Distance\nUnusual effect");
        var b=Piece("Amphora","Bosses take 6% increased Damage\nMonsters take 2% increased Damage");
        var c=Piece("Tapestry","Monsters take 3% increased Damage\nAn additional Room is revealed on the Trial Map");
        var altar=Altar.Empty.Put(new(a,0)).Put(new(b,1)).Put(new(c,2));
        Assert.Single(a.Unknown);
        Assert.Equal(.3m,a.Rolls[1].Value);
        Assert.Equal(1,c.Rolls[1].Value);
        var filters=b.Rolls.Select(r=>r.Pattern).ToArray();
        Assert.Equal(3,altar.Locate(filters,false).Count);
        Assert.Equal(b.Id,Assert.Single(altar.Locate(filters,true)));
        Assert.Empty(altar.Remove(b.Id).Locate(filters,true));
        Assert.Equal(14,altar.Totals().Single(t=>t.Effect.Pattern==filters[0]).Value);
        Assert.Single(Altar.Empty.Anchors(a,19));
        Assert.Equal(0,Altar.Hover(2560,1440,1570,536,false));
        Assert.Null(Altar.Hover(2560,1440,0,0,false));
    }

    [Fact]
    public void PlanUsesOnlyPathsThatPassThroughTheTarget()
    {
        var floor=Floor.Example() with {Locked=true};
        var route=Route.Calculate(floor);
        Assert.Equal(5,route.Downstream[1].Count);
        Assert.Equal(2,route.Paths.Count(l=>l.From==1));
        Assert.True(route.Required.SetEquals([1,6]));
        floor=floor.Connect(2,6) with {Target=4};
        route=Route.Calculate(floor);
        Assert.DoesNotContain(5,route.Viable);
        Assert.DoesNotContain(new Passage(2,6),route.Paths);
        Assert.True(Route.Calculate(floor with {Avoided=[3]}).Required.SetEquals([1,2,4,6]));
        Assert.Empty(Route.Calculate(floor with {Avoided=[2,3]}).Viable);
        Assert.Throws<InvalidOperationException>(()=>floor.Connect(6,1));
        Assert.False((floor with {Avoided=[4]}).Valid());
        var partial=floor.Set(floor.Find(6)! with {Exit=false});
        Assert.False(Route.Calculate(partial).ExitKnown);
        Assert.Empty(Route.Calculate(partial).Required);
        var unsure=floor with {Links=floor.Links.Select(l=>l.From==4?l with {Provisional=true}:l).ToArray()};
        Assert.Empty(Route.Calculate(unsure).Viable);
        Assert.NotEmpty(Route.Calculate(unsure,true).Viable);
        Assert.Empty(Route.Calculate(unsure,true).Required);
        Assert.False(Route.Calculate(floor.Set(floor.Find(1)! with {Entrance=false})).HasStart);
    }

    [Fact]
    public void FloorAndAltarHistoryAreIndependentAndScoped()
    {
        var profile=Guid.NewGuid();
        var dir=Directory.CreateTempSubdirectory();
        try
        {
            var session=new TrialSession(profile,"A",dir.FullName);
            session.SetBoard(Altar.Empty.Put(new(Piece("Urn","5% increased maximum Honour"),0)));
            session.SetMap(Floor.Example() with {Locked=true,Target=4});
            Assert.Throws<InvalidOperationException>(()=>session.SetMap(Floor.Empty));
            session.ChooseFloor(2);
            Assert.Empty(session.Data.Map.Rooms);
            session.SetMap(Floor.Example());
            session.Undo(false);
            Assert.Empty(session.Data.Map.Rooms);
            session.ChooseFloor(1);
            var reopened=new TrialSession(profile,"A",dir.FullName);
            Assert.Equal(4,reopened.Data.Map.Target);
            Assert.True(reopened.Data.Map.Locked);
            Assert.Single(reopened.Data.Board.Totals());
            Assert.Empty(new TrialSession(Guid.NewGuid(),"A",dir.FullName).Data.Board.Items);
            Assert.Empty(new TrialSession(profile,"B",dir.FullName).Data.Map.Rooms);
            reopened.NewRun();
            Assert.NotEqual(session.Data.Run,reopened.Data.Run);
            Assert.Empty(reopened.Data.Map.Rooms);
            Assert.Single(reopened.Data.Board.Items);
        }
        finally {dir.Delete(true);}
    }
}
