using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Poe2BuildSync.Trading;
using Button=System.Windows.Controls.Button;
using Listing=Poe2BuildSync.Trading.Listing;

namespace Poe2BuildSync;

public partial class TradingView
{
    internal event Action? ReplayRequested;
    private Spotlight? _tourHost;
    internal bool Touring=>_tourHost!=null;

    private void ReplayTrading_Click(object sender,RoutedEventArgs e)=>ReplayRequested?.Invoke();

    internal void StartTradingTour(Spotlight guide,bool reduceMotion)
    {
        if (!IsVisible || _ledger==null || Touring) return;
        if (FlipPage.IsVisible) { FlipPage.Guide(guide,reduceMotion); return; }
        guide.Stop();
        var previousFocus=Keyboard.FocusedElement as UIElement;
        // Never resume a previous live price action after the tour.
        _liveEditor?.Invalidate();
        var demo=new TradingView(null,_=>{})
        {
            PanelKey=PanelKey,ItemKey=ItemKey,InGame=true,IsHitTestVisible=false,
            _scope=new(Guid.NewGuid(),"Sample league")
        };
        KeyboardNavigation.SetTabNavigation(demo,KeyboardNavigationMode.None);
        demo.ContextLabel.Text="Practice  ·  Sample trades";
        demo.Workspace.Visibility=Visibility.Visible;
        var steps=demo.TradingSteps(ActualWidth>0 ? ActualWidth<710 : Compact && InGame);
        string label=guide.GuideLabel.Text;
        void Restore()
        {
            guide.Ended-=Restore;
            _tourHost=null;
            guide.GuideLabel.Text=label;
            TradingRoot.Children.Remove(demo);
            LiveContent.Visibility=Visibility.Visible;
            if (previousFocus is {IsVisible:true} && LiveContent.IsAncestorOf(previousFocus) &&
                Window.GetWindow(this)?.IsActive==true) previousFocus.Focus();
        }
        // Keep the real view mounted, including drafts, scroll positions and receipts.
        _tourHost=guide;
        guide.Ended+=Restore;
        guide.GuideLabel.Text="◇   TRADING TOUR   ·   SAMPLE";
        LiveContent.Visibility=Visibility.Hidden;
        TradingRoot.Children.Add(demo);
        guide.Start(steps,reduceMotion,this);
    }

    private IReadOnlyList<GuideStep> TradingSteps(bool narrow)
    {
        var now=DateTimeOffset.UtcNow;
        var wand=new MerchantItem("Ember Echo","Ashen Wand","demo-wand",new(10,"Chaos"));
        var start=Create(wand,EntryKind.Start) with {At=now.AddHours(-2)};
        var initial=new Listing([start]);
        var change=initial.Next(new(180,"Ex"),now.AddMinutes(-15));
        var repriced=new Listing([start,change]);
        // Keep the three movements in the same candle even just after midnight.
        var sale=repriced.Sold(change.Price,now);
        var ring=new MerchantItem("Soul Spiral","Sapphire Ring","demo-ring",new(40,"Ex"));
        var purchase=Create(ring,EntryKind.Purchase) with {At=now,Sequence=2};
        var exchange=new TradeEntry(Guid.NewGuid(),1,EntryKind.Exchange,now,new(3,"Chaos"),
            "Currency Exchange",Status:FlowStatus.Pending,Zone:TimeZoneInfo.Local.Id,Paid:new(60,"Ex")) {Sequence=3};
        TradeEntry[] settled=[start,change,sale,purchase,exchange with {Status=FlowStatus.Confirmed}];

        if (narrow)
        {
            ListingsPage.ColumnDefinitions[0].Width=new GridLength(0);
            DockPanel.SetDock(PeriodRow.Children[0],Dock.Top);
            JournalQuery.Width=150;
        }
        void Desk(string title,bool journal=false,bool balance=false)
        {
            SetPage(balance,journal);
            if (!narrow) return;
            DeskHeader.Visibility=Visibility.Collapsed;
            Notice(title);
        }
        void StartListing()
        {
            _history=[];
            Desk("My listings   ·   Track a listing");
            NewListing();
            NameBox.Text=wand.Name;
            BaseLabel.Text=wand.Base;
            InitialAmount.Text="10";
            InitialUnit.SelectedItem="Chaos";
        }
        void Selling()
        {
            _history=[start];
            OpenSide(TradePanel.Sell);
        }
        void Prices()
        {
            Selling();
            ShowCard(wand,[initial],initial);
            QuickFloor.Text="8";
            QuickRate.Text="20";
        }
        Button Price(string unit)=>Cuts.Children.OfType<Button>().First(b=>b.Tag is Suggestion s && s.Price.Unit==unit);
        void Switch()
        {
            Prices();
            ShowCurrencyStep((Suggestion)Price("Ex").Tag);
        }
        void HistoryView()
        {
            _history=[start,change];
            Desk($"My listings   ·   {wand.Name}");
            SelectListing(repriced);
        }
        void Buy()
        {
            _history=[start,change,sale];
            OpenSide(TradePanel.Buy);
        }
        void Order(bool pending=false)
        {
            _history=pending ? [start,change,sale,purchase,exchange] : [start,change,sale,purchase];
            OpenSide(TradePanel.Exchange);
            PayUnit.SelectedItem="Ex";
            GetUnit.SelectedItem="Chaos";
            if (pending) ClearOrder();
            else { Pay.Text="60"; Receive.Text="3"; }
            RenderOrder();
        }
        void Journal()
        {
            _history=settled;
            Desk("Trade log",journal:true);
        }
        void Balance()
        {
            _history=settled;
            Currency.SelectedItem="Ex";
            Desk("Balance",balance:true);
            PeriodRow.Visibility=Summary.Visibility=Visibility.Visible;
        }
        // Each destination can be rendered independently, including on Back.
        // No real commands, clipboard reads, game input, market calls or ledger writes.
        return
        [
            new(()=>Modes,"Follow a sample trade",
                $"Open Merchant with {PanelKey} to track prices and see what you earned. Use Next to follow a sample sale, purchase and exchange. Your game and records stay unchanged.",Enter:Selling),
            new(()=>LearnTitle,"Recognize your shop",
                $"To recognize a screen, choose Learn title in Screen setup. Point to a fixed heading in PoE2 and press {PanelKey}. You can also choose tabs manually.",
                Enter:()=>{Selling();SetupBlock.Visibility=Visibility.Visible;}),
            new(()=>SideTips,"Track a priced item",
                $"In Selling, hover an item in your own merchant tab. Hold {ItemKey} for half a second to track it. A quick tap opens its price editor instead.",Enter:Selling),
            new(()=>InitialAmount,"Check the asking price",
                "On desktop, use My listings → Track listing. Paste the item there. If its price is missing, enter the whole lot’s price. This wand costs 10 Chaos.",Enter:StartListing),
            new(()=>StartTracking,"Start the listing clock",
                "Start tracking saves a local record. Enter the original listing time if you know it. Otherwise the clock starts when you save.",Enter:StartListing),
            new(()=>SideRows,$"Find {wand.Name}",
                $"Click the name to fill merchant search in PoE2. The price opens a preview. For live repricing, hover the actual wand in your shop and tap {ItemKey}.",Enter:Selling),
            new(()=>QuickCut,"Set a discount and a floor",
                "A 10% cut takes 10 Chaos to 9. A floor of 8 Chaos keeps lower prices out of the suggestions. Check the actual discount after rounding.",Enter:Prices),
            new(()=>Price("Chaos"),"Stay in the same currency",
                "Set 9 Chaos would change the amount and submit it immediately. Right-click a live price to copy only. For this example we’ll switch currencies instead.",Enter:Prices),
            new(()=>QuickRate,"Compare currencies",
                "Choose Ex and use Rates for the last completed exchange hour, or enter a rate. Here we use a sample rate of 20 Ex per Chaos.",Enter:Prices),
            new(()=>Price("Ex"),"Fill 180 Ex",
                "At this rate 9 Chaos equals 180 Ex. Fill enters the number only. Leave the currency dropdown closed until the next step.",Enter:Prices),
            new(()=>SwitchCurrency,"Switch the orb",
                "Switch moves to Exalted Orb and checks the highlighted row before accepting it. Verify the closed dropdown and amount, then choose List Item in PoE2.",Enter:Switch),
            new(()=>CardActions,"Save the new price",
                "After confirming in PoE2, record 180 Ex in Waymark. This button updates history only. If the game rejected the change, leave the old price in place.",
                Enter:()=>{Switch();FinishCurrencyStep((Suggestion)Price("Ex").Tag,true);}),
            new(()=>Clocks,"Read both clocks",
                "The wand has been tracked for two hours and priced at 180 Ex for 15 minutes. A price change resets only the second clock.",Enter:HistoryView),
            new(()=>History,"Review price history",
                "Sold records income. Stop tracking only closes the listing. In My listings, turn on Include inactive to find both kinds of closed listings.",Enter:HistoryView),
            new(()=>CardActions,"Record the sale",
                $"{wand.Name} sold for 180 Ex. Check the actual proceeds before confirming. This closes the listing and adds 180 Ex to Balance.",
                Enter:()=>{_history=[start,change];OpenSide(TradePanel.Sell);SaleCard(repriced);}),
            new(()=>BuyMode,"Log a purchase",
                $"Choose Buying and tap {ItemKey} over an offer. This reads the offer for your records. You still buy the item in PoE2.",Enter:Buy),
            new(()=>CardActions,"Check what you paid",
                "The ring cost 40 Ex. Confirm purchase only after buying it. The sample balance is now 140 Ex.",
                Enter:()=>{Buy();ShowCard(ring,[],null);}),
            new(()=>Pair,"Set up an exchange",
                $"Select an amount in PoE2. Tap {ItemKey} for I pay or hold for I receive.",Enter:()=>Order()),
            new(()=>FlipActions,"Find a flip",
                "Market Flip compares whole trades using hourly prices. Validate in game optionally checks stock.",Enter:()=>Order()),
            new(()=>RatioBox,"Scale the order",
                "Scroll the ratio to add or remove a whole lot of 20 Ex for 1 Chaos. Click Copy to copy one amount or right-click it to paste into a selected field.",Enter:()=>Order()),
            new(()=>LogOrder,"Record a pending order",
                "Place the order in PoE2 first. You can attach a screenshot as a receipt. A pending order leaves both balances unchanged.",Enter:()=>Order()),
            new(()=>Orders,"Mark the order filled",
                "Once the exchange settles, choose Filled. This subtracts 60 Ex and adds 3 Chaos together. Cancel unfilled orders instead.",Enter:()=>Order(true)),
            new(()=>JournalFilter,"Review the trade log",
                "Filter sales, purchases and exchanges or search by item or currency. Reverse entry removes an incorrect transaction from Balance and keeps its history.",Enter:Journal),
            new(()=>Net,"Check your net balance",
                "The sale added 180 Ex. The ring cost 40 Ex and the exchange used 60 Ex, leaving +80 Ex. Choose Chaos to see the other side of the exchange.",Enter:Balance),
            new(()=>Chart,"Read the candles",
                "Each candle shows the opening and closing balances. The wick marks the high and low. Select a candle to see its entries.",
                Enter:()=>{Balance();if (narrow) PeriodRow.Visibility=Summary.Visibility=Visibility.Collapsed;}),
            new(()=>Contributors,"Trace the numbers",
                "These three entries explain the balance. Use + Movement for other income or expenses. Finish returns to your screen. Replay tour is beside Trade log.",Enter:Balance)
        ];
    }
}
