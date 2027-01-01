using Poe2BuildSync.Trials;
using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Button=System.Windows.Controls.Button;
using Xunit;

namespace Poe2BuildSync.Tests;

public class TrialTests
{
    internal static void CheckControls(Grid shell,Action pump,Action<string> shot)
    {
        var view=new TrialsView { Margin=new Thickness(16) };
        var tour=new Spotlight();
        shell.Children.Insert(0,view);
        shell.Children.Add(tour);
        void Click(Button b)
        {
            Assert.True(b.IsVisible && b.IsEnabled,b.Content?.ToString());
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            pump();
        }
        void Choose(Panel panel,string caption)=>Click(panel.Children.OfType<Button>().Single(b=>Equals(b.Content,caption)));
        void RoomClick(int id)=>Click(view.Board.Children.OfType<Button>().Single(b=>b.Tag is Room r && r.Id==id));
        try
        {
            var session=new TrialSession(Guid.NewGuid(),"Standard");
            view.Open(session,"Monk","F2","F3");
            pump();
            shot("trials-empty");
            view.StartTour(tour,true);
            pump();
            Assert.Equal("Choose your floor",tour.Title.Text);
            Click(tour.Next);
            Assert.Equal("Read the map",tour.Title.Text);
            shot("trials-tour");
            GuidanceTests.FinishTour(tour,pump,4);
            Choose(view.Tools,"Try example floor");
            RoomClick(4);
            var actions=view.Side.Children.OfType<WrapPanel>().First();
            Choose(actions,"Target");
            Assert.Equal(4,session.Data.Map.Target);
            shot("trials-floor");
            Click(view.Lock);
            Assert.False(view.Import.IsEnabled);
            RoomClick(2);
            Choose(view.Side.Children.OfType<WrapPanel>().First(),"Avoid");
            Assert.True(Route.Calculate(session.Data.Map).Required.SetEquals([1,3,4,6]));
            view.GuideTab.IsChecked=true;
            pump();
            shot("trials-reference");
            view.StartTour(tour,true);
            pump();
            GuidanceTests.FinishTour(tour,pump,2);
            view.Search.Text="crystals";
            Assert.Equal("Escape",view.SideTitle.Text);
            view.FloorTab.IsChecked=true;
            Click(view.Lock);
            using var image=Frame();
            session.SetSamples(new FloorReader(image).Viewport,new(Color.Goldenrod.ToArgb(),Color.LightBlue.ToArgb()));
            view.ReadFrame(image);
            pump();
            shot("trials-scan");
            view.StartTour(tour,true);
            pump();
            GuidanceTests.FinishTour(tour,pump,3);
            Choose(view.Tools,"Use detected map");
            Assert.Equal(6,session.Data.Map.Rooms.Length);
            view.FloorNumber.SelectedIndex=1;
            pump();
            Assert.False(view.Confirm.IsVisible);
            Choose(view.Tools,"Use detected map");
            Click(view.Confirm);
            Assert.Equal(5,session.Data.Map.Rooms.Length);
            Assert.Equal(6,session.Data.Floors[0].Rooms.Length);
            Click(view.Undo);
            Assert.Empty(session.Data.Map.Rooms);
            view.RelicsTab.IsChecked=true;
            view.Receive(Copy("Coffer","+10% to Honour Resistance"),null);
            pump();
            Click(view.Board.Children.OfType<Button>().First());
            Choose(view.Side,"Place relic");
            Assert.Equal(10,Assert.Single(session.Data.Board.Totals()).Value);
            shot("trials-relics");
            view.StartTour(tour,true);
            pump();
            GuidanceTests.FinishTour(tour,pump,4);
            view.Receive(Copy("Urn","+5% to Honour Resistance\nBosses take 8% increased Damage"),2);
            pump();
            Choose(view.Side,"Place relic");
            Assert.Equal(15,session.Data.Board.Totals()[0].Value);
            Click(view.Side.Children.OfType<Button>().First());
            Click(view.Side.Children.OfType<Button>().Last());
            Choose(view.Tools,"Both");
            Assert.Contains("1 matching",view.Legend.Text);
            shot("trials-locator");
            view.Receive(Copy("Seal","+3% to Honour Resistance"),null);
            pump();
            Click(view.Board.Children.OfType<Button>().ElementAt(1));
            Choose(view.Side,"Review replacement");
            Assert.Equal(2,session.Data.Board.Items.Length);
            shot("trials-conflict");
            Assert.True(view.Escape());
            Assert.True(view.Escape());
            Assert.Equal(2,session.Data.Board.Items.Length);
            Click(view.Undo);
            Click(view.Undo);
            Assert.Empty(session.Data.Board.Items);
        }
        finally
        {
            tour.Stop();
            view.End();
            shell.Children.Remove(view);
            shell.Children.Remove(tour);
        }

        // Exercise the overlay's scaled host in the off-screen WPF harness without a game or input.
        var overlay=new TrialsWindow(IntPtr.Zero,new Rectangle(0,0,2560,1440));
        var host=Assert.IsType<Border>(overlay.Content);
        overlay.Content=null;
        shell.Children.Insert(0,host);
        try
        {
            var session=new TrialSession(Guid.NewGuid(),"Standard");
            session.SetMap(Floor.Example() with {Target=4,Locked=true});
            overlay.View.ScanGame=()=>throw new InvalidOperationException();
            overlay.View.Open(session,"Monk","F2","F3",TrialTab.Floor,true);
            pump();
            Assert.True(overlay.View.CloseButton.IsVisible);
            Assert.False(overlay.View.Import.IsEnabled);
            Assert.True(overlay.View.ActualWidth>1100);
            shot("trials-overlay");
            overlay.View.StartTour(overlay.Guide,true);
            pump();
            Assert.True(overlay.Guide.Active);
            shot("trials-overlay-guide");
            GuidanceTests.FinishTour(overlay.Guide,pump,5);
        }
        finally
        {
            shell.Children.Remove(host);
            overlay.Close();
        }
    }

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
    [InlineData(1280,720,198)]
    [InlineData(1920,1080,350)]
    [InlineData(2560,1440,504)]
    [InlineData(3440,1440,350)]
    public void SevenVisibleColumnsLeadToAnExit(int width,int height,int first)
    {
        using var image=new Bitmap(width,height);
        using(var g=Graphics.FromImage(image))
        {
            g.Clear(Color.Black);
            float scale=height/1440f;
            g.TranslateTransform((width-1200*scale)/2,300*scale);
            g.ScaleTransform(scale,scale);
            using var border=new Pen(Color.Goldenrod,5);
            using var line=new Pen(Color.Wheat,5);
            int[] x=[48,216,370,523,677,830,984];
            for(int i=1;i<x.Length;i++)
                g.DrawLine(line,x[i-1],i==1?first:360,x[i],360);
            foreach(int center in x)
            {
                var area=new Rectangle(center-46,(center==48?first:360)-46,92,92);
                g.FillRectangle(Brushes.Black,area);
                g.DrawRectangle(border,area);
            }
        }
        var result=new FloorReader(image).Scan(new(),first==350?1:2);
        Assert.Equal(7,result.Rooms.Length);
        Assert.Equal(6,result.Links.Length);
        Assert.True(result.Rooms.Last().Exit);
        Assert.Equal(7,Route.Calculate(result,true).Viable.Count);
        Assert.Empty(Route.Calculate(result).Viable);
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
        var corrected=result.Reconcile(merged.Reject(merged.Links.Single(l=>l.From==1 && l.To==3)));
        Assert.DoesNotContain(corrected.Links,l=>l.From==1 && l.To==3);
        Assert.True(corrected.Valid());
        var restored=corrected.Connect(1,3);
        Assert.Empty(restored.Rejected!);
        Assert.True(restored.Valid());
        Assert.Empty(corrected.Remove(3).Rejected!);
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
