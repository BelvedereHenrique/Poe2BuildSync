using System.IO;
using System.Windows;
using System.Windows.Controls;
using Poe2BuildSync.Crafting;
using Poe2BuildSync.Services;
using Poe2BuildSync.Trading;
using Listing=Poe2BuildSync.Trading.Listing;
using Xunit;

namespace Poe2BuildSync.Tests;

public class TradingTests : IDisposable
{
    private readonly string _file=Path.Combine(Path.GetTempPath(),$"waymark-{Guid.NewGuid():N}.db");
    private readonly TradeScope _scope=new(Guid.NewGuid(),"Test");
    private static readonly DateTimeOffset Start=new(2026,1,1,9,0,0,TimeSpan.Zero);
    public void Dispose()=>File.Delete(_file);

    internal static void CheckControls(Grid shell,string folder,Action pump,Action<string> shot)
    {
        CheckMarketRefresh(shell,pump);
        var db=new TradeLedger(Path.Combine(folder,"merchant.db"));
        var copies=new List<string>();
        var commands=new List<TradeInput>();
        var desk=new TradingView(db,copies.Add){Margin=new Thickness(16)};
        desk.SendToGame+=commands.Add;
        shell.Children.Insert(0,desk);
        var flip=desk.FlipPage;
        void WaitForFlip()
        {
            pump();
            var watch=System.Diagnostics.Stopwatch.StartNew();
            while(flip.IsVisible && flip.Summary.Text.StartsWith("Ranking") && watch.ElapsedMilliseconds<8000)
            {
                Thread.Sleep(10);
                pump();
            }
            if(flip.IsVisible) Assert.False(flip.Summary.Text.StartsWith("Ranking"),"Market Flip search timed out");
        }
        void Click(Button b) { b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); WaitForFlip(); }
        var id=Guid.NewGuid();
        desk.Open(id,"Monk","Standard");
        Click(desk.FlipTab);
        Assert.True(flip.IsVisible);
        Click(flip.Example);
        Assert.Contains("33.33%",flip.Heading.Text);
        Assert.Contains("116,960",flip.Breakdown.Text);
        Assert.Equal(3,flip.Steps.Children.Count);
        shot("flip-example");
        var guide=new Spotlight();
        shell.Children.Add(guide);
        void CheckGuide(int total,string label)
        {
            desk.StartTradingTour(guide,true);
            pump();
            for(int i=1;i<=total;i++)
            {
                Assert.True(guide.Active);
                Assert.Equal($"{i}  /  {total}",guide.Count.Text);
                shot($"{label}-{i}");
                Rect Area(FrameworkElement e)=>new(new Point(Canvas.GetLeft(e),Canvas.GetTop(e)),e.RenderSize);
                Assert.False(Area(guide.Card).IntersectsWith(Area(guide.Ring)),guide.Title.Text);
                Click(guide.Next);
            }
            Assert.False(guide.Active);
        }
        CheckGuide(4,"flip-example-guide");
        Click(flip.Example);
        CheckGuide(8,"flip-guide");
        flip.Budget.Text="";
        flip.Unit.SelectedItem="Chaos Orb";
        Click(flip.Example);
        Click(flip.Example);
        Assert.Equal("",flip.Budget.Text);
        Assert.Equal("Chaos Orb",flip.Unit.SelectedItem);
        flip.Budget.Text="3";
        flip.Unit.SelectedItem="Divine Orb";
        foreach (var rate in FlipMarket.Sample)
        {
            Click(flip.Rates);
            flip.From.SelectedItem=rate.From;
            flip.To.SelectedItem=rate.To;
            flip.Give.Text="0.85";
            flip.Get.Text=rate.Get.ToString();
            Click(flip.Save);
            Assert.Contains("whole",flip.Error.Text);
            flip.Give.Text=rate.Give.ToString();
            Assert.Empty(flip.Error.Text);
            if (rate.Get==4)
            {
                shot("flip-rates");
                CheckGuide(4,"flip-rate-guide");
                Assert.Equal("36",flip.Give.Text);
                shell.Children.Remove(guide);
            }
            Click(flip.Save);
        }
        Assert.Contains("33.33%",flip.Heading.Text);
        Click(flip.Rates);
        flip.From.SelectedItem="Exalted Orb";
        flip.To.SelectedItem="Divine Orb";
        flip.Give.Text="900";
        flip.Get.Text="5";
        Click(flip.Save);
        Assert.Equal(2,flip.Routes.Items.Count);
        Assert.Equal(1,flip.Routes.SelectedIndex);
        flip.LoadMarket(FlipMarket.Empty);
        WaitForFlip();
        Assert.Equal(1,flip.Routes.SelectedIndex);
        Assert.Contains("33.33%",flip.Heading.Text);
        Assert.Equal(3,flip.Steps.Children.Count);
        flip.IncludeGold.IsChecked=true;
        flip.GoldMode.SelectedIndex=1;
        WaitForFlip();
        Assert.Contains("100k",flip.Breakdown.Text);
        shot("flip-gold");
        desk.Open(id,"Monk","Other");
        Click(desk.FlipTab);
        Assert.Empty(flip.Routes.Items);
        Assert.Equal("Edit rates",flip.Rates.Content);
        flip.LoadMarket(MarketFlipTests.VariableMarket());
        Click(flip.Rates);
        flip.Give.Text="3";
        flip.Get.Text="925";
        Click(flip.Save);
        Assert.Contains("0 ranked",flip.Summary.Text);
        Assert.Contains("Check prices",flip.Heading.Text);
        Assert.Equal(3,flip.Steps.Children.Count);
        var step=(StackPanel)((Border)flip.Steps.Children[1]).Child;
        var warning=step.Children.OfType<TextBlock>().Last().Text;
        Assert.Contains("1,152 Ex",warning);
        Assert.Contains("57",warning);
        shot("flip-check-price");
        Click(((DockPanel)step.Children[0]).Children.OfType<Button>().Single());
        Assert.Equal("Orb of Annulment",flip.To.SelectedItem);
        Assert.Equal("Exalted Orb",flip.From.SelectedItem);
        Assert.Equal("72",flip.Get.Text);
        Assert.Empty(flip.Give.Text);
        Assert.Contains("925 Ex",flip.LotCheck.Text);
        flip.Give.Text="1152";
        Assert.Contains("227 Ex short",flip.LotCheck.Text);
        pump();
        shot("flip-check-price-edit");
        flip.Get.Text="1";
        flip.Give.Text="10";
        Assert.Contains("Within budget",flip.LotCheck.Text);
        flip.Give.Text="16";
        Assert.Contains("227 Ex short",flip.LotCheck.Text);
        Click(flip.Save);
        Assert.Empty(flip.Routes.Items);
        Assert.Empty(flip.Steps.Children);
        desk.Open(id,"Monk","Check stock");
        Click(desk.FlipTab);
        desk.ValidationRequested+=desk.BeginValidation;
        desk.PanelKey="F6";
        desk.InGame=true;
        Click(flip.ValidateGame);
        Assert.True(desk.Compact && desk.Scanning);
        Assert.False(desk.DeskHeader.IsVisible);
        desk.Width=395;
        pump();
        foreach (var rate in FlipMarket.Sample)
        {
            flip.ReadOffer(new(rate.From,rate.To,rate.Give,rate.Get,rate.Get,null),DateTimeOffset.UtcNow);
            WaitForFlip();
        }
        Assert.Contains("1 verified",flip.ScanStatus.Text);
        shot("flip-scanner-verified");
        Click(flip.ShowFlips);
        desk.Width=double.NaN;
        pump();
        Assert.False(desk.Compact);
        Assert.Contains("Verified",flip.Heading.Text);
        shot("flip-verified");
        Click(flip.Rates);
        Assert.Equal("900",flip.Get.Text);
        Assert.Equal("3",flip.Give.Text);
        Assert.Equal("Replace scan",flip.Save.Content);
        Click(flip.Save);
        Assert.DoesNotContain("Verified",flip.Heading.Text);
        Assert.Equal("Edit rates (3)",flip.Rates.Content);
        Click(flip.ValidateGame);
        flip.ReadOffer(new("Divine Orb","Exalted Orb",3,900,900,null),DateTimeOffset.UtcNow);
        Click(flip.ShowFlips);
        Assert.Equal("Edit rates (3)",flip.Rates.Content);
        Assert.Contains("Verified",flip.Heading.Text);
        Click(flip.Rates);
        shot("flip-scan-override");
        Assert.False(((DockPanel)flip.Edits.Children[3]).Children[1].IsEnabled);
        Click(flip.CloseEditor);
        desk.Open(id,"Monk","Exchange");
        desk.OpenSide(TradePanel.Exchange);
        desk.Width=395;
        Click(desk.SideValidate);
        Assert.True(desk.Scanning);
        Assert.Empty(flip.Routes.Items);
        flip.LoadMarket(MarketFlipTests.VariableMarket());
        WaitForFlip();
        flip.ReadOffer(new("Divine Orb","Exalted Orb",3,925,925,null),DateTimeOffset.UtcNow);
        WaitForFlip();
        Assert.Contains("Orb of Annulment",flip.Wanted.Text);
        shot("flip-scanner");
        var scannerGuide=new Spotlight();
        var stage=new Grid { Width=desk.Width+desk.Margin.Left+desk.Margin.Right,Height=604,Background=shell.Background };
        shell.Children.Remove(desk);
        stage.Children.Add(desk);
        stage.Children.Add(scannerGuide);
        shell.Children.Insert(0,stage);
        pump();
        desk.StartTradingTour(scannerGuide,true);
        pump();
        Assert.True(flip.ShowFlips.TranslatePoint(new Point(flip.ShowFlips.ActualWidth,0),stage).X<=stage.ActualWidth);
        for(int i=1;i<=4;i++)
        {
            Assert.True(scannerGuide.Active);
            Assert.Equal($"{i}  /  4",scannerGuide.Count.Text);
            shot($"flip-scanner-guide-{i}");
            Click(scannerGuide.Next);
        }
        Assert.False(scannerGuide.Active);
        stage.Children.Remove(desk);
        shell.Children.Remove(stage);
        shell.Children.Insert(0,desk);
        pump();
        flip.ReadOffer(new("Regal Orb","Divine Orb",24,1,3,null),DateTimeOffset.UtcNow);
        pump();
        Assert.True(flip.UseOther.IsVisible);
        Assert.Single(flip.Routes.Items);
        Click(flip.UseOther);
        Assert.False(flip.UseOther.IsVisible);
        flip.ReadOffer(new("Exalted Orb","Orb of Annulment",16,1,null,1000,1152,72),DateTimeOffset.UtcNow);
        WaitForFlip();
        Assert.Empty(flip.Routes.Items);
        Assert.Contains("Only 57 of 72",flip.ScanFeedback.Text);
        shot("flip-scanner-short");
        Click(flip.ShowFlips);
        desk.Width=double.NaN;
        desk.InGame=false;
        desk.Open(id,"Monk","Captured");
        Click(desk.FlipTab);
        if (MarketFlipTests.Recorded(Environment.GetEnvironmentVariable("WAYMARK_GUIDE_RENDER")) is {} capture)
        {
            flip.LoadMarket(capture);
            WaitForFlip();
            shot("flip-captured");
            Click(flip.Rates);
            var excluded=capture.Quotes([]).FirstOrDefault(rate=>rate.Excluded!=null);
            if (excluded!=null)
            {
                flip.From.SelectedItem=excluded.From;
                flip.To.SelectedItem=excluded.To;
                pump();
                Assert.Contains("Excluded",flip.Reference.Text);
                shot("flip-excluded");
            }
        }
        desk.Open(id,"Monk","Standard");
        desk.LoadItem(InspectDataTests.Quill+"\nNote: ~price 2 divine");
        pump();
        shot("trade-start");
        Assert.Equal("2",desk.InitialAmount.Text);
        Click(desk.StartTracking);
        Assert.Single(desk.Events);
        desk.ManualRate.Text="100";
        pump();
        Assert.Equal("Ex",desk.Alternate.SelectedItem);
        Click((Button)desk.Options.Children[0]);
        Assert.Contains("180 Ex",desk.Preview.Text);
        Assert.Single(desk.Events);
        shot("trade-preview");
        Click(desk.Confirm);
        Assert.Single(desk.Events);
        Assert.Equal("180",desk.Amount.Text);
        desk.Amount.Text="179";
        Click(desk.Record);
        Click(desk.Record);
        Assert.Equal(2,desk.Events.Length);
        Assert.Equal(179m,desk.Events.Last().Price.Amount);
        Click(desk.Track);
        desk.LoadItem(InspectDataTests.Quill+"\nNote: ~price 20 exalted");
        pump();
        Assert.Equal("Track separately",desk.StartTracking.Content);
        Click(desk.StartTracking);
        Assert.Equal(2,desk.ListingList.Children.Count);
        shot("trade-list");
        Click(desk.BalanceTab);
        foreach (var n in new[]{10,-4,2})
        {
            Click(desk.AddMovement);
            desk.Quantity.Text=Math.Abs(n).ToString();
            desk.Direction.SelectedIndex=n<0 ? 1 : 0;
            Click(desk.SaveMovement);
        }
        Assert.Contains("+8 Ex",desk.Net.Text);
        Assert.Equal(3,desk.Entries.Children.Count);
        Assert.Equal(8,desk.Chart.Children.Count);
        shot("trade-balance");
        Click(desk.Earlier);
        Assert.StartsWith("0 Ex",desk.Net.Text);
        Assert.StartsWith("No entries",Assert.Single(desk.Entries.Children.OfType<TextBlock>()).Text);
        Assert.Empty(desk.Entries.Children.OfType<DockPanel>());
        Click(desk.Later);
        Assert.Equal(3,desk.Entries.Children.Count);
        desk.Period.SelectedIndex=1;
        pump();
        Assert.Equal(31,desk.Chart.Children.Count);
        desk.Period.SelectedIndex=3;
        pump();
        Assert.Equal(25,desk.Chart.Children.Count);
        Assert.Contains("+8 Ex",desk.Net.Text);
        Click(desk.ListingsTab);
        Click(desk.StopTracking);
        Click(desk.Record);
        Assert.True(desk.Relist.IsVisible);
        Click(desk.Relist);
        Click(desk.Record);
        Assert.Equal(3,desk.ListingList.Children.Count);
        desk.Open(id,"Monk","Other");
        Assert.Empty(desk.Events);
        Assert.Empty(desk.Entries.Children);
        desk.Open(id,"Monk","Standard");
        Assert.Equal(8,desk.Events.Length);
        desk.Width=386;
        Click(desk.CompanionTab);
        Assert.True(desk.Compact);
        var offer=InspectDataTests.Quill+"\nNote: ~price 2 divine";
        desk.Hover(offer,true);
        pump();
        // A separate identical copy already exists. Don't auto-merge it.
        Assert.Equal(8,desk.Events.Length);
        Assert.True(desk.PointerCard);
        Assert.Equal(3,desk.CardActions.Children.OfType<Button>().Count());
        Click(desk.CardActions.Children.OfType<Button>().First());
        desk.QuickRate.Text="100";
        pump();
        Assert.Equal(180m,Assert.IsType<Suggestion>(((Button)desk.Cuts.Children[0]).Tag).Price.Amount);
        shot("merchant-offer");
        Click(desk.BackToList);
        Assert.Equal(2,desk.SideRows.Children.Count);
        shot("merchant-side");
        Button ListingName()
        {
            var panel=(StackPanel)((Border)desk.SideRows.Children[0]).Child;
            return ((DockPanel)panel.Children[0]).Children.OfType<Button>().Single(b=>b.Content is TextBlock);
        }
        Click(ListingName());
        Assert.Equal("Quill Rain",Assert.Single(copies));
        Assert.Empty(commands);
        desk.InGame=true;
        desk.OpenSide(TradePanel.Sell);
        Click(ListingName());
        Assert.Equal(2,copies.Count);
        Assert.Equal("Quill Rain",copies.Last());
        Assert.Equal(TradeInput.FindItem,Assert.Single(commands));
        Assert.Equal(8,desk.Events.Length);
        desk.InGame=false;
        Click(desk.BuyMode);
        desk.Hover(offer,false);
        pump();
        var buy=desk.CardActions.Children.OfType<WrapPanel>().Single().Children.OfType<Button>().Single();
        Click(buy);
        Assert.Equal(EntryKind.Purchase,desk.Events.Last().Kind);
        Click(desk.ExchangeMode);
        desk.Hover("200",false);
        desk.Hover("2",true);
        Assert.Contains("100 Ex",desk.Ratio.Text);
        Click(desk.CaptureOrder);
        Assert.Equal(TradeRead.Receipt,desk.TakeRequest());
        Assert.Equal(TradeRead.Open,desk.TakeRequest());
        using (var frame=new System.Drawing.Bitmap(720,240))
            desk.ReviewReceipt(TradePanels.Receipt(frame,new(350,100)));
        Assert.NotNull(desk.ReceiptImage.Source);
        Click(desk.LogOrder);
        Assert.NotNull(desk.Events.Last().Receipt);
        Assert.Null(desk.ReceiptImage.Source);
        Assert.Single(desk.Orders.Children.OfType<Border>());
        Assert.Empty(desk.Pay.Text);
        desk.Pay.Text="130";
        desk.Receive.Text="1";
        pump();
        shot("merchant-exchange");
        desk.Width=double.NaN;
        Click(desk.FullDesk);
        Assert.False(desk.Compact);
        Assert.Equal(2,desk.JournalRows.Children.Count);
        Click(desk.ListingsTab);
        Click(desk.MarkSale);
        Click(desk.Record);
        Assert.Equal(EntryKind.Sale,desk.Events.Last().Kind);
        Assert.False(desk.Relist.IsVisible);
        Click(desk.JournalTab);
        Assert.Equal(3,desk.JournalRows.Children.Count);
        shot("merchant-log");
        desk.Open(id,"Monk","Other");
        desk.OpenSide(TradePanel.Sell);
        desk.Hover(offer,true);
        Assert.Equal(EntryKind.Start,Assert.Single(desk.Events).Kind);
        desk.Hover(offer,true);
        Assert.Single(desk.Events);
        Assert.True(desk.PointerCard);
        desk.InGame=true;
        var sent=new List<string>();
        var navigation=new List<ushort>();
        MerchantEditor Fake(Ask price)=>new(price,()=>Task.FromResult(true),()=>true,
            n=>{sent.Add(n);return true;},()=>{sent.Add("Enter");return true;},
            navigate:key=>{navigation.Add(key);return true;},highlighted:unit=>unit=="Ex");
        desk.OpenSide(TradePanel.Sell);
        desk.Hover(offer,false,Fake);
        desk.QuickRate.Text="100";
        pump();
        shot("merchant-live-editor");
        Button Option(string unit)=>desk.Cuts.Children.OfType<Button>().First(b=>((Suggestion)b.Tag).Price.Unit==unit);
        Click(Option("Ex"));
        Assert.Equal(new[]{"180"},sent);
        Assert.Single(desk.Events);
        Assert.Empty(navigation);
        Assert.True(desk.SwitchCurrency.IsVisible);
        Assert.Equal("Switch to Exalted Orb",desk.SwitchCurrency.Content);
        Assert.False(desk.QuickPrices.IsVisible);
        shot("merchant-switch-currency");
        void DoubleClick(Button target,Func<bool> busy)
        {
            // Dispatch through WPF so the asynchronous handler resumes on the UI thread.
            var clicks=target.Dispatcher.InvokeAsync(()=>
            {
                target.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                target.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            });
            var wait=System.Diagnostics.Stopwatch.StartNew();
            while (busy() && wait.ElapsedMilliseconds<4000) { Thread.Sleep(10);pump(); }
            Assert.True(clicks.Task.IsCompletedSuccessfully);
            Assert.False(busy());
        }
        DoubleClick(desk.SwitchCurrency,()=>desk.SwitchCurrency.IsVisible);
        Assert.Equal(new ushort[]{9,38,38,38,13},navigation);
        Assert.Equal(new[]{"180"},sent);
        Assert.Single(desk.Events);
        Assert.Contains("Exalted Orb",desk.CurrencyHelp.Text);
        Assert.Contains("180 Ex",desk.CurrencyHelp.Text);
        Assert.Contains("Record 180 Ex in history",desk.CardActions.Children.OfType<Button>().Select(b=>b.Content));
        shot("merchant-switch-review");
        desk.OpenSide(TradePanel.Sell);
        Assert.False(desk.CurrencyStep.IsVisible);
        MerchantEditor? interrupted=null;
        desk.Hover(offer,false,p=>interrupted=Fake(p));
        desk.QuickOther.SelectedItem="Chaos";
        desk.QuickRate.Text="20";
        Click(Option("Chaos"));
        Assert.Equal("Switch to Chaos Orb",desk.SwitchCurrency.Content);
        interrupted!.Invalidate();
        Assert.False(desk.SwitchCurrency.IsVisible);
        Assert.Contains("stopped",desk.CurrencyHelp.Text);
        Assert.Single(desk.Events);
        Assert.Equal(5,navigation.Count);
        Assert.Equal(new[]{"180","36"},sent);
        sent.Clear();
        desk.OpenSide(TradePanel.Sell);
        desk.Hover(offer,false,Fake);
        DoubleClick(Option("Div"),()=>desk.PointerCard);
        Assert.Equal(new[]{"1","Enter"},sent);
        Assert.Equal(5,navigation.Count);
        Assert.False(desk.PointerCard);
        Assert.Equal(2,desk.Events.Length);
        Assert.Equal(new Ask(1,"Div"),desk.Events.Last().Price);
        Assert.Contains("Submitted",desk.Events.Last().Evidence);
        Assert.Contains("Submitted",desk.Feedback.Text);
        desk.Hover(offer,false);
        Click(Option("Div"));
        Assert.Equal("1",copies.Last());
        Assert.Equal(2,sent.Count);
        Assert.False(desk.SwitchCurrency.IsVisible);
        desk.OpenSide(TradePanel.Buy);
        desk.Hover(offer,false,_=>throw new Exception("Purchases must not open the editor"));
        desk.OpenSide(TradePanel.Sell);
        desk.Hover(offer,true,_=>throw new Exception("Holding F7 must only track"));
        desk.Hover(InspectDataTests.Quill,false,_=>throw new Exception("No price note"));
        shell.Children.Remove(desk);
        CheckTradingTour(shell,folder,pump,shot);
    }

    private static void CheckMarketRefresh(Grid shell,Action pump)
    {
        int calls=0;
        var view=new MarketFlipView(async (_,token)=>{
            if (Interlocked.Increment(ref calls)==1)
                await Task.Delay(Timeout.Infinite,token);
            return FlipMarket.Empty with {Notice="Updated successfully."};
        });
        void WaitFor(Func<bool> ready)
        {
            var watch=System.Diagnostics.Stopwatch.StartNew();
            while (!ready() && watch.ElapsedMilliseconds<5000) { Thread.Sleep(10);pump(); }
            Assert.True(ready(),"Refresh did not complete");
        }
        shell.Children.Insert(0,view);
        pump();
        view.Open(new(Guid.NewGuid(),"Refresh test"),true);
        WaitFor(()=>Volatile.Read(ref calls)==1);
        Assert.Equal("Cancel",view.Refresh.Content);
        view.Refresh.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        WaitFor(()=>Equals(view.Refresh.Content,"Refresh"));
        Assert.Contains("canceled",view.Warning.Text);
        view.Visibility=Visibility.Collapsed;
        view.Visibility=Visibility.Visible;
        pump();
        Assert.Equal("Refresh",view.Refresh.Content);
        Assert.Equal(1,Volatile.Read(ref calls));
        view.Refresh.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        WaitFor(()=>view.Warning.Text.Contains("Updated successfully."));
        Assert.Equal(2,Volatile.Read(ref calls));
        shell.Children.Remove(view);
        view.Reset();
    }

    private static void CheckTradingTour(Grid shell,string folder,Action pump,Action<string> shot)
    {
        var overlaps=new List<string>();
        static Rect Bounds(FrameworkElement element)=>
            new(new Point(Canvas.GetLeft(element),Canvas.GetTop(element)),element.RenderSize);
        foreach (bool compact in new[]{false,true})
        {
            string layout=compact?"overlay":"desktop";
            var ledger=new TradeLedger(Path.Combine(folder,$"tour-{layout}.db"));
            int calls=0;
            var desk=new TradingView(ledger,_=>calls++){Margin=compact?new Thickness(18,30,18,18):new Thickness(10)};
            desk.SendToGame+=_=>calls++;
            var guide=new Spotlight();
            var stage=new Grid { Width=compact?435:1060,Height=compact?610:640,Background=shell.Background };
            stage.Children.Add(desk);
            stage.Children.Add(guide);
            shell.Children.Insert(0,stage);
            void Click(Button b) { b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); pump(); }
            desk.Open(Guid.NewGuid(),"Trader","Standard");
            if (compact)
            {
                desk.InGame=true;
                desk.OpenSide(TradePanel.Exchange);
                desk.Pay.Text="73";
            }
            else
            {
                Click(desk.Track);
                desk.NameBox.Text="My draft";
            }
            desk.ReplayRequested+=()=>desk.StartTradingTour(guide,true);
            bool skipped=false;
            guide.SkipAll+=()=>skipped=true;
            pump();
            var replay=compact?desk.SideTour:desk.DeskTour;
            Assert.True(replay.IsVisible);
            shot($"tour-{layout}-replay");
            Click(replay);
            Click(guide.SkipAllButton);
            Assert.True(skipped);
            Assert.False(desk.Touring);
            Click(replay);
            const int tourSteps=26;
            for (int step=1;step<=tourSteps;step++)
            {
                Assert.True(desk.Touring && guide.Active);
                Assert.Equal($"{step}  /  {tourSteps}",guide.Count.Text);
                var sample=Assert.Single(desk.TradingRoot.Children.OfType<TradingView>());
                Assert.False(sample.IsHitTestVisible);
                Assert.False(desk.LiveContent.IsVisible);
                bool overlap=Bounds(guide.Card).IntersectsWith(Bounds(guide.Ring));
                if (overlap) overlaps.Add($"{layout} {step} {guide.Title.Text}");
                if (overlap || step is 1 or 8 or 11 or 18 or 19 or 24 or 25 or 26) shot($"tour-{layout}-{step}");
                Assert.True(guide.Ring.ActualWidth>0 && guide.Ring.ActualHeight>0,$"{layout} {guide.Title.Text}");
                if (step==11) Assert.Equal("Switch the orb",guide.Title.Text);
                if (step==24) Assert.Contains("+80 Ex",sample.Net.Text);
                if (step==tourSteps) Assert.Equal("Finish",guide.Next.Content);
                Click(guide.Next);
            }
            Assert.False(guide.Active);
            Assert.True(desk.LiveContent.IsVisible);
            Assert.False(desk.Touring);
            Click(replay);
            for (int step=1;step<tourSteps;step++) Click(guide.Next);
            for (int step=tourSteps-1;step>=1;step--)
            {
                Click(guide.Back);
                Assert.Equal($"{step}  /  {tourSteps}",guide.Count.Text);
                Assert.True(guide.Ring.ActualWidth>0 && guide.Ring.ActualHeight>0,guide.Title.Text);
                if (Bounds(guide.Card).IntersectsWith(Bounds(guide.Ring))) overlaps.Add($"{layout} Back {step}");
            }
            guide.Stop();
            pump();
            Assert.False(desk.Touring);
            Assert.Empty(desk.TradingRoot.Children.OfType<TradingView>());
            Assert.True(desk.LiveContent.IsVisible);
            Assert.Equal(compact?"73":"My draft",compact?desk.Pay.Text:desk.NameBox.Text);
            Assert.Empty(desk.Events);
            Assert.Equal(0,calls);
            shell.Children.Remove(stage);
        }
        Assert.True(overlaps.Count==0,string.Join(", ",overlaps));
    }

    [Fact]
    public void CurrencyStepsCountInterveningVariantsAndIgnoreViewportScroll()
    {
        string[] order=["Ex","Greater Ex","Perfect Ex","Div","Chaos","Greater Chaos","Perfect Chaos",
            "Alch","Annul","Regal","Greater Regal","Perfect Regal","Trans","Greater Trans","Perfect Trans",
            "Aug","Greater Aug","Perfect Aug","Chance","Vaal","Artificer","Fracturing","Mirror","Wisdom"];
        foreach (var from in Ask.Units.Keys)
        foreach (var to in Ask.Units.Keys)
        {
            if (from==to) Assert.Null(MerchantEditor.CurrencySteps(from,to));
            else Assert.Equal(Array.IndexOf(order,to)-Array.IndexOf(order,from),MerchantEditor.CurrencySteps(from,to));
        }
        Assert.Null(MerchantEditor.CurrencySteps("Div","unknown"));
        Assert.Null(MerchantEditor.CurrencySteps("unknown","Ex"));
    }

    [Fact]
    public async Task SwitchAcceptsTheHighlightedOrbOnceWithoutSubmittingTheListing()
    {
        var original=new Ask(338,"Ex",Negotiable:true);
        var target=Suggestion.Ladder(original,10,0,new("Ex","Chaos",0.033m,"Test",1,null)).First(s=>s.Price.Unit=="Chaos");
        Assert.Equal(10,target.Price.Amount);
        var keys=new List<ushort>();
        var checks=new List<string>();
        using var editor=new MerchantEditor(original,()=>Task.FromResult(true),()=>true,_=>true,
            ()=>throw new Exception("Currency change must not submit"),navigate:k=>{keys.Add(k);return true;},
            highlighted:unit=>{checks.Add(unit);return keys.Count==5;});
        Assert.False(await editor.SwitchCurrencyAsync());
        Assert.Equal(PriceResult.Filled,await editor.ApplyAsync(target));
        Assert.Empty(keys);
        var switching=editor.SwitchCurrencyAsync();
        Assert.False(await editor.SwitchCurrencyAsync());
        Assert.True(await switching);
        Assert.Equal(new ushort[]{9,40,40,40,40,13},keys);
        Assert.Equal("Chaos",Assert.Single(checks));
        Assert.False(await editor.SwitchCurrencyAsync());
    }

    [Theory]
    [InlineData(false,true)]
    [InlineData(true,false)]
    public async Task UnverifiedMenuOrLostFocusBeforeAcceptanceSuppressesEnter(bool matched,bool focused)
    {
        var original=new Ask(2,"Div");
        var target=Suggestion.Ladder(original,10,0,new("Div","Chaos",20,"Test",1,null)).First(s=>s.Price.Unit=="Chaos");
        var keys=new List<ushort>();
        bool ready=true;
        using var editor=new MerchantEditor(original,()=>Task.FromResult(true),()=>ready,_=>true,
            ()=>throw new Exception("Unexpected submit"),navigate:k=>{keys.Add(k);return true;},
            highlighted:_=>{ready=focused;return matched;});
        Assert.Equal(PriceResult.Filled,await editor.ApplyAsync(target));
        Assert.False(await editor.SwitchCurrencyAsync());
        Assert.Equal(new ushort[]{9,40},keys);
    }

    [Theory]
    [InlineData(320,35)]
    [InlineData(240,26)]
    [InlineData(480,53)]
    public void OpenCurrencyListRequiresAUniqueHighlightedRowAndNeighbour(int width,int height)
    {
        using var frame=new System.Drawing.Bitmap(2*width+33,4*height);
        using var g=System.Drawing.Graphics.FromImage(frame);
        using var selection=new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(55,49,42));
        void Row(int left,int index,int labelEnd,bool selected=false)
        {
            int top=index*height;
            g.FillRectangle(selected ? selection : System.Drawing.Brushes.Black,left,top,width,height);
            g.FillRectangle(System.Drawing.Brushes.PaleGoldenrod,left+width/40,top+height/4,width/12,height/2);
            g.FillRectangle(System.Drawing.Brushes.Wheat,left+width/8,top+height/4,(labelEnd-40)*width/320,height/2);
        }
        Assert.False(MerchantCurrencyMenu.Matches(frame,"Chaos"));
        Row(7,2,155,true);
        Assert.False(MerchantCurrencyMenu.Matches(frame,"Chaos"));
        Row(7,1,158);
        Row(7,3,246);
        Assert.True(MerchantCurrencyMenu.Matches(frame,"Chaos"));
        Assert.False(MerchantCurrencyMenu.Matches(frame,"Div"));
        Assert.False(MerchantCurrencyMenu.Matches(frame,"Ex"));
        Assert.False(MerchantCurrencyMenu.Matches(frame,"unknown"));
        Row(width+25,1,158);
        Row(width+25,2,155,true);
        Assert.False(MerchantCurrencyMenu.Matches(frame,"Chaos"));
    }

    [Fact]
    public async Task CurrencySwitchStopsOnFocusLossOrInterruption()
    {
        var original=new Ask(1,"Div");
        var target=Suggestion.Ladder(original,10,0,new("Div","Ex",300,"Test",1,null)).First();
        bool ready=true;
        var keys=new List<ushort>();
        MerchantEditor Editor()=>new(original,()=>Task.FromResult(true),()=>ready,_=>true,
            ()=>throw new Exception("Unexpected Enter"),navigate:k=>{keys.Add(k);return true;});
        using var lost=Editor();
        Assert.Equal(PriceResult.Filled,await lost.ApplyAsync(target));
        ready=false;
        Assert.False(await lost.SwitchCurrencyAsync());
        Assert.Empty(keys);
        ready=true;
        using var interrupted=Editor();
        Assert.Equal(PriceResult.Filled,await interrupted.ApplyAsync(target));
        var operation=interrupted.SwitchCurrencyAsync();
        interrupted.Invalidate();
        Assert.False(await operation);
        Assert.Equal(new ushort[]{9},keys);
    }

    [Fact]
    public async Task RepriceUsesLiveCurrencyAndSendsEnterOnlyOnce()
    {
        var original=new Ask(5,"Chaos",Negotiable:true);
        Assert.True(MerchantEditor.Eligible(TradePanel.Sell,false,true,original));
        Assert.False(MerchantEditor.Eligible(TradePanel.Exchange,false,true,original));
        Assert.False(MerchantEditor.Eligible(TradePanel.Sell,false,false,original));
        Assert.False(MerchantEditor.Eligible(TradePanel.Sell,false,true,original with {Lot=3}));
        var price=Suggestion.Ladder(original,10,0).First();
        var calls=new List<string>();
        MerchantEditor Editor()=>new(original,()=>Task.FromResult(true),()=>true,
            amount=>{calls.Add(amount);return true;},()=>{calls.Add("Enter");return true;});
        using var editor=Editor();
        var first=editor.ApplyAsync(price);
        Assert.Equal(PriceResult.Canceled,await editor.ApplyAsync(price));
        Assert.Equal(PriceResult.Submitted,await first);
        Assert.Equal(new[]{"4","Enter"},calls);
        calls.Clear();
        using var cross=Editor();
        var ex=Suggestion.Ladder(original,10,0,new("Chaos","Ex",10,"Test",1,null)).First();
        Assert.Equal(PriceResult.Filled,await cross.ApplyAsync(ex));
        Assert.Equal(new[]{"45"},calls);
        calls.Clear();
        using var expired=Editor();
        Assert.Equal(PriceResult.Canceled,await expired.ApplyAsync(ex with {Quote=ex.Quote! with {Hour=0}}));
        Assert.Empty(calls);
    }

    [Fact]
    public async Task NeverConfirmWhenThePriceDialogIsStaleOrInputFailed()
    {
        var original=new Ask(20,"Ex");
        var choice=Suggestion.Ladder(original,10,0).First();
        bool Unexpected()=>throw new Exception("Unexpected Enter");
        using var blocked=new MerchantEditor(original,()=>Task.FromResult(false),()=>true,_=>Unexpected(),Unexpected);
        Assert.Equal(PriceResult.Canceled,await blocked.ApplyAsync(choice));
        using var noPaste=new MerchantEditor(original,()=>Task.FromResult(true),()=>true,_=>false,Unexpected);
        Assert.Equal(PriceResult.Canceled,await noPaste.ApplyAsync(choice));
        bool valid=true;
        using var changed=new MerchantEditor(original,()=>Task.FromResult(true),()=>valid,_=>{valid=false;return true;},Unexpected);
        Assert.Equal(PriceResult.Filled,await changed.ApplyAsync(choice));
        using var closed=new MerchantEditor(original,()=>Task.FromResult(true),()=>true,_=>true,Unexpected);
        var pending=closed.ApplyAsync(choice);
        closed.Invalidate();
        Assert.Equal(PriceResult.Filled,await pending);
    }

    [Fact]
    public void SalePurchaseAndTwoCurrencyFillPersistAndReverseTogether()
    {
        var ledger=new TradeLedger(_file);
        void Write(TradeEntry e)=>ledger.Append(_scope,e,Guid.NewGuid());
        decimal NetOf(string currency)=>Candle.Build(ledger.Read(_scope),currency,TimeZoneInfo.Utc,new(2026,1,1),1,1).Single().Close;
        var first=new TradeEntry(Guid.NewGuid(),1,EntryKind.Start,Start,new(23,"Ex"),"Test");
        Write(first);
        var sold=new Listing([first]).Sold(new(20,"Ex"),Start.AddMinutes(2));
        Write(sold);
        Assert.Throws<InvalidOperationException>(()=>Write(sold));
        Assert.False(new Listing(ledger.Read(_scope)).Active);
        Write(new(Guid.NewGuid(),1,EntryKind.Purchase,Start,new(5,"Ex"),"Bought"));
        var order=new TradeEntry(Guid.NewGuid(),1,EntryKind.Exchange,Start,new(2,"Div"),Paid:new(150,"Ex"),Status:FlowStatus.Pending);
        Assert.Throws<ArgumentException>(()=>Write(order with {Paid=new(20,"Div")}));
        Write(order);
        Assert.Equal(15,NetOf("Ex"));
        Assert.Equal(0,NetOf("Div"));
        var hours=Candle.Build(ledger.Read(_scope),"Ex",TimeZoneInfo.Utc,new(2026,1,1),24,1,true);
        Assert.Equal(0,hours[8].Close);
        Assert.Equal(15,hours[9].Close);
        Assert.Equal(15,hours[23].Close);
        Assert.Equal(0,Candle.Build(ledger.Read(_scope),"Ex",TimeZoneInfo.Utc,new(2026,1,2),24,1,true)[0].Close);
        Assert.Throws<InvalidOperationException>(()=>Write(order with {Revision=2,Status=FlowStatus.Confirmed,Paid=new(120,"Ex")}));
        Write(order with {Revision=2,Status=FlowStatus.Confirmed});
        Assert.Equal(-135,NetOf("Ex"));
        Assert.Equal(2,NetOf("Div"));
        Write(order with {Revision=3,Status=FlowStatus.Corrected});
        Assert.Equal(15,NetOf("Ex"));
        Assert.Equal(0,NetOf("Div"));
        Assert.Empty(ledger.Read(_scope with {League="Next"}));
    }

    [Fact]
    public void ScreenChecksAreSizeSpecificAndRejectBlankOrAmbiguousSamples()
    {
        var folder=_file+".titles";
        var panels=new TradePanels(folder);
        var point=new System.Drawing.Point(200,100);
        using var frame=new System.Drawing.Bitmap(440,200);
        Assert.Throws<InvalidOperationException>(()=>panels.Register(TradePanel.Sell,frame,point));
        using (var g=System.Drawing.Graphics.FromImage(frame))
            for (int i=0;i<8;i++) g.FillRectangle(System.Drawing.Brushes.Gold,134+i*16,90,6,18);
        panels.Register(TradePanel.Sell,frame,point);
        try
        {
            Assert.Equal(TradePanel.Sell,new TradePanels(folder).Check(frame));
            Assert.False(panels.Configured(new(880,400)));
            Assert.Throws<InvalidOperationException>(()=>panels.Register(TradePanel.Buy,frame,point));
            var crop=TradePanels.Receipt(frame,point);
            using var preview=new System.Drawing.Bitmap(new MemoryStream(Convert.FromBase64String(crop)));
            Assert.Equal(120,preview.Height);
            using (var g=System.Drawing.Graphics.FromImage(frame)) g.Clear(System.Drawing.Color.Black);
            Assert.Null(panels.Check(frame));
        }
        finally { panels.Reset(frame.Size); Directory.Delete(folder); }
    }

    [Fact]
    public void RatioScalesByWholeLotsWithoutChangingTheRate()
    {
        Assert.True(TradeRatio.Read("250","4",out var r));
        Assert.Equal(new TradeRatio(125,2),r.Reduced);
        Assert.Equal(new TradeRatio(375,6),r.Step(1));
        Assert.Equal(r.Reduced,r.Step(-1).Step(-1));
        Assert.False(TradeRatio.Read("1.2","3",out _));
        Assert.False(TradeRatio.Read("1","0",out _));
    }

    [Fact]
    public void NotesAndWhitespaceNeverIdentifyAnItemByPrice()
    {
        var a=MerchantItem.Parse(InspectDataTests.Quill+"\n--------\nNote: ~price 20/10 exalted")!;
        var b=MerchantItem.Parse(InspectDataTests.Quill.Replace("\n","\r\n")+"\nNote: ~b/o 1.50 divine")!;
        Assert.Equal(a.Fingerprint,b.Fingerprint);
        Assert.NotEqual(a.Fingerprint,MerchantItem.Parse(InspectDataTests.Quill.Replace("75(","76("))!.Fingerprint);
        Assert.Equal(new Ask(20,"Ex",10),a.Price);
        Assert.Equal(new Ask(1.50m,"Div",1,true),b.Price);
        Assert.Equal("1.50",b.Price!.AmountText);
        Assert.Null(MerchantItem.Parse(InspectDataTests.Quill+"\n~price 1 chaos\n~price 2 chaos")!.Price);
        foreach (var s in new[]{"0","-1","1/0","1.5/2","1.2.3"}) Assert.Null(Ask.ParseNote($"~price {s} chaos"));
    }

    [Fact]
    public async Task MerchantNameClickOpensAndReplacesSearchButAmountOnlyPastes()
    {
        var sent=new List<string>();
        bool Send(string keys){sent.Add(keys);return true;}
        Assert.True(await ItemAnalysisHotkey.FillTradeFieldAsync(TradeInput.FindItem,()=>true,Send,default));
        Assert.Equal(new[]{"F","AV"},sent);
        sent.Clear();
        Assert.True(await ItemAnalysisHotkey.FillTradeFieldAsync(TradeInput.PasteAmount,()=>true,Send,default));
        Assert.Equal(new[]{"V"},sent);
    }

    [Fact]
    public async Task MerchantCancelsStaleOrFailedSearchBeforePasting()
    {
        var sent=new List<string>();
        bool Send(string keys){sent.Add(keys);return true;}
        Assert.False(await ItemAnalysisHotkey.FillTradeFieldAsync(TradeInput.FindItem,()=>false,Send,default));
        Assert.Empty(sent);
        Assert.False(await ItemAnalysisHotkey.FillTradeFieldAsync(TradeInput.FindItem,()=>sent.Count==0,Send,default));
        Assert.Equal(new[]{"F"},sent);
        sent.Clear();
        Assert.False(await ItemAnalysisHotkey.FillTradeFieldAsync(TradeInput.FindItem,()=>true,keys=>{sent.Add(keys);return false;},default));
        Assert.Equal(new[]{"F"},sent);
    }

    [Fact]
    public void FirstSuggestionFollowsRequestedDiscountEvenIfWholePricesRoundPoorly()
    {
        var suggestions=Suggestion.Ladder(new Ask(5,"Chaos"),10,0);
        Assert.Equal(new decimal[]{4,3},suggestions.Select(s=>s.Price.Amount));
        Assert.True(suggestions[0].Distorted);
        Assert.Equal(20m,suggestions[0].Cut);
        var rate=new RateQuote("Div","Ex",100m,"Test",1,null);
        var mixed=Suggestion.Ladder(new Ask(2,"Div"),10,0,rate);
        Assert.Equal(new Ask(180,"Ex"),mixed[0].Price);
        Assert.Equal(new Ask(170,"Ex"),mixed[1].Price);
        Assert.Equal(50m,mixed[^1].Cut);
    }

    [Fact]
    public void WholeUnitsRespectLotFloorTiesAndWarnings()
    {
        var ladder=Suggestion.Ladder(new Ask(20,"Ex",10),10,16).ToArray();
        Assert.Equal(new decimal[]{18,17,16},ladder.Select(p=>p.Price.Amount));
        Assert.All(ladder,p=>Assert.Equal(10,p.Price.Lot));
        var distorted=Assert.Single(Suggestion.Ladder(new Ask(2,"Div"),10,0));
        Assert.True(distorted.Distorted);
        Assert.Equal(50m,distorted.Cut);
        Assert.Empty(Suggestion.Ladder(new Ask(1,"Ex"),10,0));
        Assert.Equal(9m,Suggestion.Ladder(new Ask(10,"Ex"),15,0).First().Price.Amount);
    }

    [Fact]
    public void ConversionUsesOneHourAndOneLeagueAndHonorsBothOrientations()
    {
        var pairs=new List<PairVolume>{new("Exalted Orb","Divine Orb",1200,12),new("Chaos Orb","Exalted Orb",5,60)};
        var book=new ExchangeHour(ExchangeHour.LastHour,new(){{"Test",pairs}});
        RateQuote? Quote(string a,string b)=>RateQuote.For(book,"Test",a,b);
        Assert.Equal(100m,Quote("Div","Ex")!.Rate);
        Assert.Equal(.01m,Quote("Ex","Div")!.Rate);
        Assert.Equal(2,Quote("Div","Chaos")!.Legs);
        Assert.Equal(180m,Suggestion.Ladder(new Ask(2,"Div"),10,0,Quote("Div","Ex")).First().Price.Amount);
        Assert.Equal(3m,Suggestion.Ladder(new Ask(40,"Ex"),10,0,Quote("Ex","Chaos")).First(p=>p.Price.Unit=="Chaos").Price.Amount);
        Assert.Null(RateQuote.For(book,"Other","Div","Ex"));
        Assert.Null(RateQuote.For(book with {Hour=0},"Test","Div","Ex"));
        pairs[0]=new("Divine Orb","Exalted Orb",3,300);
        Assert.Equal(100m,Quote("Div","Ex")!.Rate);
        pairs.Add(new("Divine Orb","Exalted Orb",4,600));
        Assert.Null(Quote("Div","Ex"));
        pairs[1]=new("Chaos Orb","Exalted Orb",1,12);
        Assert.Null(Quote("Ex","Chaos"));
        Assert.DoesNotContain(Suggestion.Ladder(new Ask(10,"Ex"),10,0,new("Ex","Div",.1m,"manual",1,null)),p=>p.Price.Unit=="Div");
    }

    [Fact]
    public void IdenticalListingsNeverMergeAndRelistsHaveIndependentClocks()
    {
        var store=new TradeLedger(_file);
        var original=new TradeEntry(Guid.NewGuid(),1,EntryKind.Start,Start,new(20,"Ex"),"Twin","Emerald","same");
        var twin=original with {Id=Guid.NewGuid()};
        var op=Guid.NewGuid();
        Assert.True(store.Append(_scope,original,op));
        Assert.False(store.Append(_scope,original,op));
        store.Append(_scope,twin,Guid.NewGuid());
        Listing Load()=>new(new TradeLedger(_file).Read(_scope).Where(e=>e.Id==original.Id).ToArray());
        var change=Load().Next(new(18,"Ex"),Start.AddHours(3));
        store.Append(_scope,change,Guid.NewGuid());
        Assert.Throws<InvalidOperationException>(()=>store.Append(_scope,change,Guid.NewGuid()));
        var now=Start.AddHours(4.25);
        store.Append(_scope,Load().Next(change.Price,now),Guid.NewGuid());
        Assert.Equal("4h 15m",Listing.Age(Load().First.At,now));
        Assert.Equal("1h 15m",Listing.Age(Load().Since,now));
        Assert.Equal("Check clock",Listing.Age(now,Start));
        Assert.Empty(store.Read(_scope with {League="Next"}));
        Assert.Empty(store.Read(_scope with {Profile=Guid.NewGuid()}));
        Assert.Equal(20m,store.Read(_scope).Single(e=>e.Id==twin.Id).Price.Amount);
        store.Append(_scope,Load().Next(change.Price,now,true),Guid.NewGuid());
        Assert.False(Load().Active);
        var relist=Load().Relist(change.Price,now);
        store.Append(_scope,relist,Guid.NewGuid());
        Assert.Throws<InvalidOperationException>(()=>store.Append(_scope,Load().Relist(change.Price,now),Guid.NewGuid()));
        Assert.Equal(original.Id,store.Read(_scope).Last().Previous);
        Assert.False(Load().Active);
    }

    [Fact]
    public void ManualFlowsRebuildOfflineAndIgnorePendingAndCorrections()
    {
        var store=new TradeLedger(_file);
        void Write(TradeEntry e)=>store.Append(_scope,e,Guid.NewGuid());
        TradeEntry Move(int signed)=>new(Guid.NewGuid(),1,signed>0 ? EntryKind.Received : EntryKind.Spent,
            Start,new(Math.Abs(signed),"Ex"));
        Write(Move(10)); Write(Move(-4)); Write(Move(2));
        var pending=Move(-12) with {Status=FlowStatus.Pending};
        Write(pending);
        Candle[] Chart()=>Candle.Build(new TradeLedger(_file).Read(_scope),"Ex",TimeZoneInfo.Utc,new(2026,1,1),2,1);
        var bars=Chart();
        Assert.Equal((0m,10m,0m,8m),(bars[0].Open,bars[0].High,bars[0].Low,bars[0].Close));
        Assert.Equal(8m,bars[1].Open);
        Assert.Equal(8m,bars[1].Close);
        Assert.Empty(bars[1].Entries);
        Write(pending with {Revision=2,Status=FlowStatus.Confirmed});
        Assert.Equal(-4m,Chart()[0].Low);
        Write(pending with {Revision=3,Status=FlowStatus.Corrected});
        Assert.Equal(8m,Chart()[1].Close);
    }

    [Fact]
    public void ConfirmingAnOlderPendingMovementPreservesOrderWithinTheMinute()
    {
        var first=new TradeEntry(Guid.NewGuid(),1,EntryKind.Received,Start,new(5,"Ex"),Status:FlowStatus.Pending){Sequence=1};
        var second=new TradeEntry(Guid.NewGuid(),1,EntryKind.Spent,Start,new(3,"Ex")){Sequence=2};
        var confirmed=first with {Revision=2,Status=FlowStatus.Confirmed,Sequence=3};
        var candle=Candle.Build([first,second,confirmed],"Ex",TimeZoneInfo.Utc,new(2026,1,1),1,1).Single();
        Assert.Equal(0m,candle.Low);
        Assert.Equal(5m,candle.High);
        Assert.Equal(2m,candle.Close);
    }

    [Fact]
    public void LocalMidnightAndRepeatedFallBackHourUseAbsoluteOrder()
    {
        var zone=TimeZoneInfo.FindSystemTimeZoneById("Eastern Standard Time");
        TradeEntry At(int hour,int signed)=>new(Guid.NewGuid(),1,signed>0 ? EntryKind.Received : EntryKind.Spent,
            new DateTimeOffset(2026,11,1,hour,15,0,TimeSpan.Zero),new(Math.Abs(signed),"Ex"));
        TradeEntry[] items=[At(6,-2),At(5,3),At(3,1)];
        var bars=Candle.Build(items,"Ex",zone,new(2026,10,31),2,1);
        Assert.Equal(1m,bars[0].Close);
        Assert.Equal(4m,bars[1].High);
        Assert.Equal(2m,bars[1].Close);
        Assert.Equal(2m,Candle.Build(items,"Ex",zone,new(2026,10,31),1,7)[0].Close);
    }
}
