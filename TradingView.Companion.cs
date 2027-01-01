using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using Poe2BuildSync.Trading;
using Poe2BuildSync.Services;
using Listing=Poe2BuildSync.Trading.Listing;
using Button=System.Windows.Controls.Button;
using TextBox=System.Windows.Controls.TextBox;

namespace Poe2BuildSync;

public partial class TradingView
{
    internal event Action? Resized;
    internal event Action<TradeInput>? SendToGame;
    internal event Action? ForgetMarks;
    internal bool Scanning=>FlipPage.Visibility==Visibility.Visible && FlipPage.Scanning;
    internal bool Compact=>Companion.Visibility==Visibility.Visible || Scanning;
    internal bool PointerCard=>Compact && Card.Visibility==Visibility.Visible;
    internal TradePanel Mode {get;private set;}
    internal TradeRead NextRead {get;private set;}
    internal string PanelKey="F6",ItemKey="F7";
    internal bool InGame;
    private Action? _whenReady;
    private MerchantItem? _hovered;
    private Listing? _matched;
    private RateQuote? _quickQuote;
    private MerchantEditor? _liveEditor;
    private int _sort;
    private bool _ascending;
    private bool _updatingCard;
    private string? _receipt;
    private Guid _orderId;

    private void InitializeCompanion()
    {
        IsVisibleChanged+=(_,_)=>{ if (!IsVisible) _liveEditor?.Invalidate(); };
        QuickCut.ItemsSource=Cut.ItemsSource;
        QuickCut.SelectedIndex=1;
        JournalFilter.ItemsSource=new[]{"All trades","Sales","Purchases","Exchange"};
        JournalFilter.SelectedIndex=0;
        PayUnit.ItemsSource=GetUnit.ItemsSource=Ask.Units.Keys.ToArray();
        PayUnit.SelectedItem="Ex";
        GetUnit.SelectedItem="Div";
        _orderId=Guid.NewGuid();
    }
    private void ClearCompanion()
    {
        _whenReady=null;
        Mode=TradePanel.Sell;
        ResetCard();
        ClearOrder();
        JournalQuery.Clear();
        JournalFilter.SelectedIndex=0;
        JournalRows.Children.Clear();
        SideRows.Children.Clear();
        Orders.Children.Clear();
        SetupBlock.Visibility=Companion.Visibility=Visibility.Collapsed;
        DeskHeader.Visibility=Visibility.Visible;
    }
    internal void OnReady(Action action)
    {
        _whenReady=action;
        if (_scope!=null) RunWhenReady();
    }
    private void RunWhenReady()
    {
        var ready=_whenReady;
        _whenReady=null;
        ready?.Invoke();
    }
    internal void LeaveSide()
    {
        _whenReady=null;
        NextRead=TradeRead.Open;
        if (Compact) SetPage(false,flip:Scanning);
    }

    internal event Action? ValidationRequested;
    internal void BeginValidation()
    {
        if (_scope==null) return;
        SetPage(false,flip:true);
        Mode=TradePanel.Exchange;
        DeskHeader.Visibility=Visibility.Collapsed;
        FlipPage.BeginScan(PanelKey);
        Resized?.Invoke();
    }
    internal TradeRead TakeRequest()
    {
        var request=NextRead;
        NextRead=TradeRead.Open;
        CaptureOrder.Content=_receipt==null ? "Attach screenshot" : "Remove screenshot";
        return request;
    }
    private void SyncListing()
    {
        if (_selected!=null && Listings().FirstOrDefault(l=>l.Last.Id==_selected.Last.Id) is {} match)
            SelectListing(match);
        else ListListings();
    }
    private void Companion_Click(object sender,RoutedEventArgs e)
    {
        if (_scope==null) return;
        OpenSide(Mode);
        GuideRequested?.Invoke();
    }
    private void Mode_Click(object sender,RoutedEventArgs e)
    {
        OpenSide(sender==ExchangeMode ? TradePanel.Exchange : sender==BuyMode ? TradePanel.Buy : TradePanel.Sell);
        GuideRequested?.Invoke();
    }
    internal void OpenSide(TradePanel mode,string message="")
    {
        if (_scope==null) return;
        if (Scanning) FlipPage.EndScan();
        if (Mode!=mode) { _sort=0; _ascending=false; }
        Mode=mode;
        DeskHeader.Visibility=ListingsPage.Visibility=JournalPage.Visibility=BalancePage.Visibility=FlipPage.Visibility=Visibility.Collapsed;
        Companion.Visibility=Visibility.Visible;
        ResetCard();
        SideContext.Text=ContextLabel.Text;
        SideTitle.Text=mode==TradePanel.Exchange ? "Currency Exchange" : "Merchant";
        foreach (var b in new[]{SellMode,BuyMode,ExchangeMode})
            b.BorderBrush=b==(mode==TradePanel.Exchange ? ExchangeMode : mode==TradePanel.Buy ? BuyMode : SellMode)
                ? Ink("Gold") : System.Windows.Media.Brushes.Transparent;
        SideTips.Text=mode switch
        {
            TradePanel.Sell=>$"Hover a listing. Tap {ItemKey} to open its price editor or hold to track. "+
                (InGame ? "Click a name to fill merchant search." : "Click a name to copy it."),
            TradePanel.Buy=>$"Hover an offer and tap {ItemKey}. Confirm the amount only after you buy it.",
            _=>$"Select a number in PoE2. Tap {ItemKey} for I pay or hold for I receive."
        };
        if (!InGame) SideTips.Text=$"Press {PanelKey} in PoE2 to open the sidebar. "+SideTips.Text;
        else SideTips.Text+=" Hold Alt in game to hide.";
        SideTips.Visibility=Visibility.Visible;
        SetupHint.Text=$"Choose a tab above. Click Learn title, then point to a unique, static heading in PoE2 and press {PanelKey}. Repeat for each screen. Once set up, {PanelKey} checks one game frame per press. Only small title samples are saved locally.";
        SetupBlock.Visibility=Visibility.Collapsed;
        SideList.Visibility=Show(mode!=TradePanel.Exchange);
        Calculator.Visibility=Show(mode==TradePanel.Exchange);
        if (mode==TradePanel.Exchange) RenderOrder();
        else RenderSideList();
        Notice(message);
        SideScroll.ScrollToHome();
        Resized?.Invoke();
    }
    private void Setup_Click(object sender,RoutedEventArgs e)
    {
        TakeRequest();
        Notice();
        SetupBlock.Visibility=Show(SetupBlock.Visibility!=Visibility.Visible);
        SideScroll.ScrollToHome();
    }
    private void Learn_Click(object sender,RoutedEventArgs e)
    {
        NextRead=TradeRead.Learn;
        Notice($"Learning {Mode}. Point at its heading in PoE2 and press {PanelKey}. Switch tabs to cancel.");
    }
    private void ResetMarks_Click(object sender,RoutedEventArgs e)
    {
        NextRead=TradeRead.Open;
        ForgetMarks?.Invoke();
    }
    internal void PanelMessage(string text)=>Notice(text);
    private void Back_Click(object sender,RoutedEventArgs e)=>OpenSide(Mode);
    private void ResetCard()
    {
        ReleaseEditor();
        TakeRequest();
        _hovered=null;
        _matched=null;
        _quickQuote=null;
        Card.Visibility=QuickPrices.Visibility=CurrencyStep.Visibility=Visibility.Collapsed;
        SideTips.Visibility=Visibility.Visible;
        CardActions.Children.Clear();
        Trail.Children.Clear();
        Cuts.Children.Clear();
    }
    private void SideTick()
    {
        if (PointerCard)
        {
            if (_quickQuote is {Current:false}) DrawCuts();
        }
        else if (Mode!=TradePanel.Exchange && !SideList.IsMouseOver) RenderSideList();
    }
    private void Sort_Click(object sender,RoutedEventArgs e)
    {
        int sort=sender==SortTime ? 0 : sender==SortPriceAge ? 1 : 2;
        _ascending=sort==_sort && !_ascending;
        _sort=sort;
        RenderSideList();
    }
    private void RenderSideList()
    {
        bool buying=Mode==TradePanel.Buy;
        string Arrow(int index)=>index!=_sort ? "" : _ascending ? " ↑" : " ↓";
        SortTime.Content=(buying ? "Purchased" : "Total age")+Arrow(0);
        SortPriceAge.Visibility=Show(!buying);
        SortPriceAge.Content="Price age"+Arrow(1);
        SortAmount.Content="Price"+Arrow(2);
        SortAmount.ToolTip="Grouped by currency";
        SideRows.Children.Clear();
        var now=DateTimeOffset.UtcNow;
        var rows=buying ? TradeEntry.LatestMovements(_history)
            .Where(e=>e.Kind==EntryKind.Purchase && e.Status==FlowStatus.Confirmed)
            .Select(e=>new Listing([e])) : Listings().Where(l=>l.Active);
        decimal Key(Listing l)=>_sort switch
        {
            2=>l.Last.Price.Amount,
            1=>(now-l.Since).Ticks,
            _=>buying ? l.Last.At.UtcTicks : (now-l.Started).Ticks
        };
        foreach (var l in rows.OrderBy(l=>_sort==2 ? l.Last.Price.Unit : "").ThenBy(l=>_ascending ? Key(l) : -Key(l)))
        {
            var last=l.Last;
            var panel=new StackPanel();
            var row=new DockPanel();
            var price=ActionButton(last.Price.Label.Replace("  ·  negotiable",""),()=>OpenCard(last, buying ? null : l));
            price.Foreground=Ink("Gold");
            price.ToolTip=buying ? "Review purchase" : "Quick repricing and history";
            DockPanel.SetDock(price,Dock.Right);
            row.Children.Add(price);
            var find=ActionButton("",()=>FindItem(last.Name));
            find.Content=Label(last.Name,"Text",15);
            find.ToolTip=InGame ? "Copy the name and replace the search in your open PoE2 merchant tab." : "Copy this item name.";
            find.HorizontalContentAlignment=System.Windows.HorizontalAlignment.Left;
            find.Padding=new Thickness(0,4,0,4);
            find.Margin=new Thickness(0);
            find.BorderThickness=new Thickness(0);
            if (!buying)
            {
                find.ToolTip+=" Hold left for Sold or right to stop tracking.";
                long down=0;
                find.PreviewMouseLeftButtonDown+=(_,_)=>down=Environment.TickCount64;
                find.PreviewMouseLeftButtonUp+=(_,e)=>
                {
                    if (down==0 || Environment.TickCount64-down<500 || !find.IsMouseOver) return;
                    e.Handled=true;
                    find.ReleaseMouseCapture();
                    SaleCard(l);
                };
                find.PreviewMouseRightButtonDown+=(_,_)=>down=Environment.TickCount64;
                find.PreviewMouseRightButtonUp+=(_,e)=>
                {
                    if (down==0 || Environment.TickCount64-down<500) return;
                    e.Handled=true;
                    OpenCard(last,l);
                    StopCard(l);
                };
            }
            row.Children.Add(find);
            panel.Children.Add(row);
            var actions=new DockPanel();
            if (!buying)
            {
                var sold=ActionButton("Sold…",()=>SaleCard(l));
                DockPanel.SetDock(sold,Dock.Right);
                actions.Children.Add(sold);
            }
            var info=buying ? $"{Listing.Age(last.At,now)} ago" :
                $"{Listing.Age(l.Started,now)} total   ·   {Listing.Age(l.Since,now)} at price";
            actions.Children.Add(Label($"{last.Base}   #{last.Code}\n{info}".Trim(),"Muted",12));
            panel.Children.Add(actions);
            SideRows.Children.Add(new Border{Background=Ink("Panel"),Padding=new Thickness(10,6,8,7),
                Margin=new Thickness(0,0,0,4),Child=panel});
        }
        if (SideRows.Children.Count==0)
            SideRows.Children.Add(new Border{Padding=new Thickness(12),Background=Ink("Panel"),
                Child=Label(buying ? "No purchases logged yet." : $"No active listings. Hold {ItemKey} for half a second over an item with a price note.")});
    }
    private void FindItem(string name)
    {
        if (!CopyValue(name)) return;
        if (!InGame) { Notice("Name copied. Paste it in the merchant search field."); return; }
        Notice();
        SendToGame?.Invoke(TradeInput.FindItem);
    }
    private bool CopyValue(string text)
    {
        try { _copyText(text); return true; }
        catch (ExternalException) { Notice("Clipboard busy. Try again."); return false; }
    }
    private void Transfer(string value,string label,bool paste)
    {
        if (!CopyValue(value)) return;
        Notice($"Copied {label}. Check the currency and confirm in PoE2.");
        if (paste && InGame) SendToGame?.Invoke(TradeInput.PasteAmount);
    }

    internal void Hover(string? raw,bool held,Func<Ask,MerchantEditor?>? openEditor=null)
    {
        if (_scope==null) return;
        if (Mode==TradePanel.Exchange)
        {
            OpenSide(Mode);
            if (!int.TryParse(raw,out int quantity) || quantity is <1 or >1000000000)
            { Notice("Select a whole number in the game field before copying."); return; }
            (held ? Receive : Pay).Text=quantity.ToString();
            return;
        }
        if (raw==null || MerchantItem.Parse(raw) is not {} item)
        { OpenSide(Mode,"No English item was copied. Hover the item in PoE2 and try again.");return; }
        OpenSide(Mode);
        var matches=Listings().Where(l=>l.Active && l.Last.Fingerprint==item.Fingerprint).ToArray();
        if (Mode==TradePanel.Sell && held && item.Price!=null && matches.Length==0)
        { TrackItem(item);return; }
        var same=matches.Where(l=>l.Last.Price==item.Price).ToArray();
        var selected=matches.Length==1 ? matches[0] : same.Length==1 ? same[0] : null;
        ShowCard(item,Mode==TradePanel.Buy ? [] : matches,selected);
        if (openEditor==null || !MerchantEditor.Eligible(Mode,held,InGame,item.Price) ||
            QuickPrices.Visibility!=Visibility.Visible) return;
        _liveEditor=openEditor(item.Price!);
        if (_liveEditor==null)
        {
            Notice($"Preview only. Keep the pointer over the listing and tap {ItemKey} again from Selling.");
            return;
        }
        _liveEditor.Invalidated+=EditorInvalidated;
        DrawCuts();
    }

    private void ReleaseEditor()
    {
        if (_liveEditor==null) return;
        _liveEditor.Invalidated-=EditorInvalidated;
        _liveEditor.Dispose();
        _liveEditor=null;
        Cuts.IsEnabled=true;
    }
    private void EditorInvalidated()
    {
        if (_liveEditor?.CurrencyChoice is {} choice && CurrencyStep.Visibility==Visibility.Visible)
        {
            FinishCurrencyStep(choice,false);
            return;
        }
        ReleaseEditor();
        DrawCuts();
        Notice("Live controls closed. Check the price in PoE2.");
    }
    private static TradeEntry Create(MerchantItem item,EntryKind kind)=>new(Guid.NewGuid(),1,kind,
        DateTimeOffset.UtcNow,item.Price!,item.Name,item.Base,item.Fingerprint,Zone:TimeZoneInfo.Local.Id);
    private void TrackItem(MerchantItem item)
    {
        var entry=Create(item,EntryKind.Start);
        if (!Save(entry,entry.Id)) return;
        SelectListing(Listings().First(l=>l.Last.Id==entry.Id));
        OpenSide(Mode,$"Tracking {item.Name}   ·   {item.Price!.Label}");
    }
    private void OpenCard(TradeEntry last,Listing? listing)
    {
        if (listing==null) { SetPage(false,true); JournalFilter.SelectedIndex=2; JournalQuery.Text=last.Name;return; }
        ShowCard(new(last.Name,last.Base,last.Fingerprint,last.Price),[listing],listing);
    }
    private void ShowCard(MerchantItem item,Listing[] matches,Listing? selected)
    {
        ResetCard();
        Notice();
        _hovered=item;
        _matched=selected;
        SetupBlock.Visibility=SideList.Visibility=Visibility.Collapsed;
        SideTips.Visibility=Visibility.Collapsed;
        Card.Visibility=Visibility.Visible;
        CardTitle.Text=item.Name;
        CardPrice.Text=string.Join("   ·   ",new[]{item.Base,item.Price?.Label}.Where(s=>!string.IsNullOrEmpty(s)));
        SideScroll.ScrollToHome();
        if (item.Price==null)
        {
            CardActions.Children.Add(Label("No supported price note. Enter the amount and currency for this item."));
            PriceEditor(new(1,"Ex"),"Use price",price=>ShowCard(item with {Price=price},matches,selected),true);
        }
        else if (Mode==TradePanel.Buy)
        {
            CardActions.Children.Add(Label("Only record a completed purchase. This amount will be deducted from Balance."));
            if (TradeEntry.LatestMovements(_history).Any(e=>e.Kind==EntryKind.Purchase && e.Status==FlowStatus.Confirmed &&
                e.Fingerprint==item.Fingerprint && e.Price==item.Price))
                CardActions.Children.Add(Label("An identical purchase is already in your log.","Pending"));
            PriceEditor(item.Price,"Confirm purchase",price=>
            {
                var entry=Create(item with {Price=price},EntryKind.Purchase);
                if (Save(entry,entry.Id)) OpenSide(TradePanel.Buy,$"Purchased {item.Name}   ·   {price.Label}");
            });
        }
        else if (matches.Length>1 && selected==null)
        {
            CardActions.Children.Add(Label("Identical items. Choose the correct listing or track another copy.","Pending"));
            foreach (var l in matches)
                CardActions.Children.Add(ActionButton($"#{l.Last.Code}    {l.Last.Price.Label}    {l.Started.ToLocalTime():dd MMM HH:mm}",
                    ()=>ShowCard(item,[l],l)));
            CardActions.Children.Add(ActionButton("Track separately",()=>TrackItem(item)));
        }
        else
        {
            var buttons=new WrapPanel();
            CardActions.Children.Add(buttons);
            if (selected==null) buttons.Children.Add(ActionButton("Track listing",()=>TrackItem(item)));
            else
            {
                var last=selected.Last;
                CardPrice.Text+=$"   ·   #{last.Code}";
                if (last.Price!=item.Price)
                {
                    CardActions.Children.Add(Label($"Tracked at {last.Price.Label}. Save the price copied from PoE2?","Pending"));
                    buttons.Children.Add(ActionButton("Save price",()=>UpdateListing(selected,item.Price)));
                }
                else buttons.Children.Add(ActionButton("Sold…",()=>SaleCard(selected)));
                buttons.Children.Add(ActionButton("Stop…",()=>StopCard(selected)));
                if (!string.IsNullOrEmpty(item.Fingerprint))
                    buttons.Children.Add(ActionButton("Track separately",()=>TrackItem(item)));
                Trail.Children.Add(Label("Price history","Gold",15));
                var until=DateTimeOffset.UtcNow;
                foreach (var entry in selected.Events.Reverse().Where(e=>e.Kind!=EntryKind.Seen))
                {
                    var from=entry.Listed!=null && entry.Revision==1 ? entry.Listed.Value : entry.At;
                    Trail.Children.Add(Label($"{from.ToLocalTime():dd MMM HH:mm}    {entry.Price.Label}    ·    {Listing.Age(from,until)}"));
                    until=from;
                }
            }
            _updatingCard=true;
            QuickPrices.Visibility=Visibility.Visible;
            QuickCut.SelectedIndex=Cut.SelectedIndex;
            QuickOther.ItemsSource=new[]{"Ex","Chaos","Div","Alch","Annul","Regal","Vaal"}.Where(u=>u!=item.Price.Unit).ToArray();
            QuickOther.SelectedIndex=0;
            QuickFloorLabel.Text="Floor "+item.Price.Unit;
            QuickFloor.Text=selected?.Last.Id==_selected?.Last.Id && selected!=null && selected.Last.Price.Unit==item.Price.Unit ? Floor.Text : "0";
            QuickRate.Clear();
            _updatingCard=false;
            DrawCuts();
        }
        Resized?.Invoke();
    }
    private void PriceEditor(Ask initial,string label,Action<Ask> accept,bool empty=false)
    {
        var row=new WrapPanel{Margin=new Thickness(0,8,0,5)};
        var amount=new TextBox{Text=empty ? "" : initial.AmountText,Width=90,MaxLength=18};
        var unit=new System.Windows.Controls.ComboBox{ItemsSource=Ask.Units.Keys.ToArray(),SelectedItem=initial.Unit,Width=100,Margin=new Thickness(6,0,0,0)};
        row.Children.Add(amount);
        row.Children.Add(unit);
        row.Children.Add(ActionButton(label,()=>
        {
            if (!Ask.Number(amount.Text,out var n) || unit.SelectedItem is not string u ||
                !(initial with {Amount=n,Unit=u}).Valid) {Notice("Enter a valid amount.");return;}
            accept(initial with {Amount=n,Unit=u});
        }));
        CardActions.Children.Add(row);
    }
    private void StopCard(Listing listing)
    {
        ReleaseEditor();
        CardActions.Children.Clear();
        QuickPrices.Visibility=Visibility.Collapsed;
        CardActions.Children.Add(ActionButton("Stop tracking without a sale",()=>UpdateListing(listing,listing.Last.Price,true)));
    }
    private void SaleCard(Listing l)
    {
        ResetCard();
        SideList.Visibility=SideTips.Visibility=Visibility.Collapsed;
        Card.Visibility=Visibility.Visible;
        CardTitle.Text=l.Last.Name;
        CardPrice.Text=$"#{l.Last.Code}   ·   Asked {l.Last.Price.Label}";
        CardActions.Children.Add(Label("Confirm proceeds for this lot to close the listing and add the sale to Balance."));
        PriceEditor(l.Last.Price,"Confirm sale",price=>
        {
            if (!Save(l.Sold(price,DateTimeOffset.UtcNow),Guid.NewGuid())) return;
            SyncListing();
            OpenSide(Mode,$"Sold {l.Last.Name}   ·   {price.Label}");
        });
        SideScroll.ScrollToHome();
        Resized?.Invoke();
    }
    private void UpdateListing(Listing l,Ask price,bool stop=false)
    {
        if (!Save(l.Next(price,DateTimeOffset.UtcNow,stop),Guid.NewGuid())) return;
        SyncListing();
        OpenSide(Mode,stop ? "Tracking stopped. No sale recorded." : $"Updated {l.Last.Name}   ·   {price.Label}");
    }
    private void Quick_Changed(object sender,RoutedEventArgs e)
    {
        if (_updatingCard || _binding) return;
        if (sender==QuickOther) QuickRate.Clear();
        if (sender==QuickCut) Cut.SelectedIndex=QuickCut.SelectedIndex;
        DrawCuts();
    }
    private void DrawCuts()
    {
        if (_hovered?.Price is not {} price || _scope==null || QuickPrices.Visibility!=Visibility.Visible ||
            QuickOther.SelectedItem is not string other) return;
        Cuts.Children.Clear();
        // The isolated tour shows live labels without attaching a game editor.
        bool live=_liveEditor is {Available:true} || _ledger==null;
        PriceHint.Text=live ? $"Check that PoE2 shows {price.Label}. Set confirms immediately. For another currency, use Fill, then Switch." :
            InGame ? $"Preview only. Click to copy. For live prices, go Back, hover the listing in PoE2 and tap {ItemKey}." :
            "Click a price to copy its amount. Confirm the price in PoE2.";
        PriceHint.Foreground=Ink(live ? "Gold" : "Muted");
        _quickQuote=null;
        QuickRateLabel.Text=$"{other} / {price.Unit}";
        decimal floor=0;
        if (QuickFloor.Text.Trim() is not ("" or "0") && !Ask.Number(QuickFloor.Text,out floor))
        { QuickSource.Text="Enter a positive floor or zero.";return; }
        if (string.IsNullOrWhiteSpace(QuickRate.Text))
            _quickQuote=RateQuote.For(_snapshot,_scope.League,price.Unit,other);
        else if (Ask.Number(QuickRate.Text,out var rate))
            _quickQuote=new(price.Unit,other,rate,"Manual rate",1,null);
        else {QuickSource.Text="Enter a positive rate or leave the field blank.";return;}
        QuickSource.Text=_quickQuote==null ? "Refresh Rates or enter a rate for other currencies." :
            $"1 {price.Unit} ≈ {_quickQuote.Rate:0.######} {other}   ·   {_quickQuote.Evidence.Split('\n')[0]}";
        var options=Suggestion.Ladder(price,(QuickCut.SelectedIndex+1)*5,floor,_quickQuote);
        if (options.Length==0) QuickSource.Text+=" No lower whole price available.";
        foreach (var s in options)
        {
            var editor=_liveEditor;
            bool instant=live && s.Price.Unit==price.Unit;
            var button=ActionButton("",()=>ChooseCut(s,false,editor));
            var content=new StackPanel();
            var verb=live ? instant ? "Set " : "Fill " : "";
            content.Children.Add(Label($"{verb}{s.Price.AmountText} {s.Price.Unit}","Gold",15));
            content.Children.Add(Label($"−{s.Cut:0.##}%",s.Distorted ? "Pending" : "Muted",12));
            button.Content=content;
            if (Cuts.Children.Count==0)
            {
                button.Background=Ink("NavActive");
                button.BorderBrush=Ink("Gold");
            }
            button.Margin=new Thickness(0,0,4,4);
            button.Tag=s;
            button.ToolTip=instant ? $"Submit {s.Price.Label} in PoE2 now. Right-click to copy only." :
                live ? $"Fill {s.Price.AmountText}, then switch to {Ask.Units[s.Price.Unit]}. Confirm in PoE2. Right-click to copy only." :
                $"Copy {s.Price.Label}   ·   Target −{s.Target}%\nRight-click to paste into a selected field.";
            button.PreviewMouseRightButtonUp+=(_,e)=>{e.Handled=true;ChooseCut(s,true,editor);};
            Cuts.Children.Add(button);
        }
    }
    private async void ChooseCut(Suggestion s,bool rightClick,MerchantEditor? editor)
    {
        if (editor!=_liveEditor || !Cuts.IsEnabled || !Cuts.Children.OfType<Button>().Any(b=>ReferenceEquals(b.Tag,s))) return;
        if (s.Quote is {Current:false}) {DrawCuts();Notice("Rate expired. Refresh and review the price.");return;}
        if (editor!=null)
        {
            if (rightClick)
            {
                if (CopyValue(s.Price.AmountText)) Notice($"Copied {s.Price.Label}. No price submitted.");
                return;
            }
            if (!editor.Available || !InGame || Mode!=TradePanel.Sell || !PointerCard) {EditorInvalidated();return;}
            Cuts.IsEnabled=false;
            PriceResult result;
            try { result=await editor.ApplyAsync(s); }
            catch (OperationCanceledException) { result=PriceResult.Canceled; }
            if (_liveEditor!=editor) return;
            if (result==PriceResult.Filled && editor.CurrencyChoice is {} choice)
            {
                ShowCurrencyStep(choice);
                return;
            }
            ReleaseEditor();
            if (result==PriceResult.Submitted)
            {
                var itemName=_hovered!.Name;
                if (_matched is {} match)
                {
                    var change=match.Next(s.Price,DateTimeOffset.UtcNow) with {Evidence=MerchantEditor.SubmissionEvidence};
                    if (!Save(change,Guid.NewGuid()))
                    {
                        DrawCuts();
                        Notice($"Submitted {s.Price.Label}. Could not update local history. Check PoE2 before retrying.");
                        return;
                    }
                    SyncListing();
                }
                OpenSide(TradePanel.Sell,$"Submitted {s.Price.Label} for {itemName}. Check the listing in PoE2.");
                return;
            }
            DrawCuts();
            if (result==PriceResult.Canceled)
            {
                Notice("No price submitted. Check the editor in PoE2 and try again.");
                return;
            }
            Notice($"Amount entered. Check {s.Price.Unit} and confirm in PoE2 yourself.");
        }
        else Transfer(s.Price.AmountText,s.Price.Label,rightClick);
        OfferHistoryUpdate(s);
    }

    private void ShowCurrencyStep(Suggestion choice)
    {
        var price=choice.Price;
        var original=_hovered!.Price!;
        Notice();
        CardActions.Children.Clear();
        QuickPrices.Visibility=Visibility.Collapsed;
        CurrencyTarget.Text=$"{original.AmountText} {original.Unit}  →  {price.AmountText} {price.Unit}";
        CurrencyHelp.Text=$"Check that PoE2 shows {price.AmountText} and {Ask.Units[original.Unit]}. Leave the dropdown closed. Switch checks the menu once before accepting the orb.";
        SwitchCurrency.Content=$"Switch to {Ask.Units[price.Unit]}";
        SwitchCurrency.ToolTip="Waymark checks one game screenshot before pressing Enter to accept the orb. You confirm the listing in PoE2.";
        SwitchCurrency.Visibility=CurrencyStep.Visibility=Visibility.Visible;
        SwitchCurrency.IsEnabled=true;
        SideScroll.ScrollToHome();
    }

    private async void SwitchCurrency_Click(object sender,RoutedEventArgs e)
    {
        if (!SwitchCurrency.IsEnabled || _liveEditor is not {} editor || editor.CurrencyChoice is not {} choice ||
            !InGame || !PointerCard || Mode!=TradePanel.Sell || CurrencyStep.Visibility!=Visibility.Visible) return;
        SwitchCurrency.IsEnabled=false;
        CurrencyHelp.Text="Moving through the currency list…";
        bool moved;
        try { moved=await editor.SwitchCurrencyAsync(); }
        catch (OperationCanceledException) { moved=false; }
        if (_liveEditor==editor) FinishCurrencyStep(choice,moved);
    }

    private void FinishCurrencyStep(Suggestion choice,bool moved)
    {
        ReleaseEditor();
        SwitchCurrency.Visibility=Visibility.Collapsed;
        var price=choice.Price;
        CurrencyHelp.Text=moved ? $"Check that the closed dropdown shows {Ask.Units[price.Unit]}. Choose List Item in PoE2 only if you want to list for {price.AmountText} {price.Unit}." :
            $"Currency switch stopped. Select {Ask.Units[price.Unit]} manually and check the amount before listing in PoE2.";
        OfferHistoryUpdate(choice);
    }
    private void OfferHistoryUpdate(Suggestion s)
    {
        if (_matched is {} l)
        {
            CardActions.Children.Clear();
            CardActions.Children.Add(ActionButton($"Record {s.Price.AmountText} {s.Price.Unit} in history",()=>UpdateListing(l,s.Price)));
        }
    }
}
