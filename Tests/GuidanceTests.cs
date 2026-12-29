using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Text.Json;
using System.IO;
using Poe2BuildSync.Models;
using Poe2BuildSync.Services;
using Xunit;

namespace Poe2BuildSync.Tests;

public class GuidanceTests
{
    [Fact]
    public void PreferencesAndCharacterLeaguesAreIndependent()
    {
        var settings=JsonSerializer.Deserialize<AppSettings>("""{"WelcomeDismissed":true,"PriceCheckLeagueOverride":"Standard"}""")!;
        Assert.False(settings.ToursDisabled);
        var id=Guid.NewGuid();
        settings.Profiles=[new(Guid.Empty,"Old"),new(id,"Alt"){TradeLeague="League"}];
        Assert.Equal("Standard",settings.EffectiveLeague);
        settings.ToursDisabled=true;
        settings.ActiveProfileId=id;
        settings=JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(settings))!;
        Assert.Equal("League",settings.EffectiveLeague);
        Assert.True(settings.ToursDisabled);
        settings.Profiles[1].TradeLeague="";
        Assert.Equal("",settings.EffectiveLeague);
        Assert.False(OverlayShortcut.TryBuild(new Dictionary<OverlayAction,string>{{OverlayAction.Launcher,"Ctrl+D"}},out _,out _));
    }

    [Fact]
    public void WheelHasStableDirectionsAndNeutralCenter()
    {
        Assert.Equal(-1,ToolWheel.Sector(0,0));
        Assert.Equal(-1,ToolWheel.Sector(500,0));
        for (int i=0;i<8;i++)
            Assert.Equal(i,ToolWheel.Sector(150*Math.Sin(i*Math.PI/4),-150*Math.Cos(i*Math.PI/4)));
    }

    [Fact]
    public void SpotlightFitsNearEachCorner()
    {
        var host=new Size(810,600);
        var card=new Size(368,242);
        foreach (var x in new[]{10,680})
        foreach (var y in new[]{10,550})
        {
            var hole=new Rect(x,y,120,40);
            var position=new Rect(Spotlight.CardPosition(host,card,hole),card);
            Assert.True(new Rect(host).Contains(position));
            Assert.False(position.IntersectsWith(hole));
        }
    }

    internal static void CheckWorkflow(App app)
    {
        var mode=app.ShutdownMode;
        app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
        var price=new PriceCheckView();
        var layer=new Spotlight();
        var wheel=new ToolWheel();
        var shell=new Grid { Background=(Brush)app.FindResource("ContentBrush"), Children={price,layer,wheel} };
        var window=new Window{WindowStyle=WindowStyle.None, ShowActivated=false,ShowInTaskbar=false,
            Width=1100,Height=650,Left=-8000,Top=-8000,Content=shell};
        void Pump()=>window.Dispatcher.Invoke(()=>window.UpdateLayout(),DispatcherPriority.ApplicationIdle);
        void Shot(string name)
        {
            if(Environment.GetEnvironmentVariable("WAYMARK_GUIDE_RENDER") is not {Length:>0} folder) return;
            Directory.CreateDirectory(folder);
            var image=new RenderTargetBitmap(1100,650,96,96,PixelFormats.Pbgra32);
            image.Render(shell);
            var encoder=new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using var stream=File.Create(Path.Combine(folder,name+".png"));
            encoder.Save(stream);
        }
        try
        {
            Assert.True(price.BindItem(InspectionTests.Boots,"Standard"));
            window.Show();
            Pump();
            var steps=new List<GuideStep>();
            MainWindow.AddPriceSteps(steps,price);
            layer.Start(steps,true);
            Pump();
            Assert.True(layer.IsVisible);
            Assert.Equal("Check the item",layer.Title.Text);
            layer.Advance(); layer.Advance();
            Pump();
            Assert.Equal("Choose matching modifiers",layer.Title.Text);
            Shot("filters");
            layer.Advance(); Pump();
            layer.Advance(); Pump();
            Assert.Equal("Search the market",layer.Title.Text);
            layer.Advance(); Pump();
            Assert.False(layer.Next.IsEnabled);
            int calls=0;
            price.SearchAsync((league,filters,seller,currency,token)=>{
                calls++;
                return Task.FromResult(new Crafting.MarketCheck(league,"","",0,[],DateTimeOffset.UtcNow));
            }).GetAwaiter().GetResult();
            layer.Advance(); Pump();
            Assert.Equal("Read the results",layer.Title.Text);
            layer.Back.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Pump();
            Assert.Equal("Search the market",layer.Title.Text);
            Assert.Equal(1,calls);
            layer.Stop();
            Assert.False(layer.IsVisible);
            wheel.Open(false); Pump(); Shot("wheel");
            wheel.Hide();
        }
        finally {window.Close(); app.ShutdownMode=mode;}
    }
}
