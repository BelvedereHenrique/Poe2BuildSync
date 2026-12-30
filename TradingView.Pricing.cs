using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Poe2BuildSync.Crafting;
using Poe2BuildSync.Trading;
using Clipboard=System.Windows.Clipboard;

namespace Poe2BuildSync;

public partial class TradingView
{
    private ExchangeHour? _snapshot;
    private RateQuote? _rate;
    private Suggestion? _chosen;
    private Suggestion? _confirming;
    private DateTimeOffset _retry;
    private void SetupPricing(Ask price)
    {
        _binding=true;
        FloorLabel.Text=$"Floor ({price.Unit})";
        Floor.Text="0";
        Alternate.ItemsSource=new[]{"Ex","Chaos","Div"}.Where(u=>u!=price.Unit).ToArray();
        Alternate.SelectedIndex=0;
        ManualRate.Clear();
        _binding=false;
        Reprice();
    }
    private void Rates_Changed(object sender,RoutedEventArgs e)
    {
        if (!_binding) Reprice();
    }
    private void Alternate_Changed(object sender,SelectionChangedEventArgs e)
    {
        if (_binding) return;
        ManualRate.Clear();
        Reprice();
    }
    private void Reprice()
    {
        if (_binding || _scope==null || _selected is not {Active:true} listing ||
            Alternate.SelectedItem is not string other) return;
        var price=listing.Last.Price;
        _rate=null;
        _chosen=null;
        CopyAmount.IsEnabled=false;
        Options.Children.Clear();
        RateLabel.Text=$"{other} per {price.Unit}";
        if (ManualRate.Text.Trim().Length>0)
        {
            if (Ask.Number(ManualRate.Text,out var ratio))
                _rate=new(price.Unit,other,ratio,"Manual rate · This preview only",1,null);
            else RateInfo.Text="Enter a positive rate or clear this field to use exchange data.";
        }
        else
        {
            _rate=RateQuote.For(_snapshot,_scope.League,price.Unit,other);
            RateInfo.Text=_snapshot switch
            {
                null=>"Enter a manual rate or refresh last hour’s exchange data.",
                {Current:false}=>$"Expired · {_snapshot.Stamp}. Refresh or enter a manual rate.",
                _=>$"No verified {price.Unit} to {other} rate for this league and hour. Enter a manual rate."
            };
        }
        if (_rate!=null) RateInfo.Text=$"1 {price.Unit} ≈ {_rate.Rate:0.######} {other}   ·   {_rate.Evidence}";
        decimal floor=0;
        if (Floor.Text.Trim() is not ("" or "0") && !Ask.Number(Floor.Text,out floor))
        {
            Preview.Text="Use a positive floor or 0 for no floor.";
            return;
        }
        var suggestions=Suggestion.Ladder(price,(Cut.SelectedIndex+1)*5,floor,_rate)
            .OrderBy(s=>s.Distorted).ThenBy(s=>s.Target).ToArray();
        foreach (var s in suggestions)
        {
            var button=ActionButton("",()=>Choose(s));
            var content=new StackPanel();
            content.Children.Add(Label(s.Price.Label.Replace("  ·  negotiable",""),"Gold",14));
            content.Children.Add(Label($"{s.Cut:0.##}% off"+(s.Distorted ? "  !" : ""),s.Distorted ? "Pending" : "Muted",12));
            if (s.Quote!=null) content.Children.Add(Label($"≈ {s.Equivalent:0.####} {price.Unit}","Muted",12));
            button.Content=content;
            button.Tag=s;
            button.MinWidth=104;
            button.MinHeight=64;
            button.Margin=new Thickness(0,0,6,6);
            button.ToolTip=$"Target {s.Target}% off · {s.Cut:0.##}% after rounding";
            System.Windows.Automation.AutomationProperties.SetName(button,$"{s.Price.Label}, {s.Cut:0.##}% off");
            Options.Children.Add(button);
        }
        Preview.Text=suggestions.Length==0 ? "No lower whole price fits. Try another currency or a lower floor." :
            suggestions.Any(s=>s.Distorted) ? "! Whole units differ from the target by more than five percentage points." :
            "Choose a price to preview. Copying leaves history unchanged.";
    }
    private void Choose(Suggestion option)
    {
        if (option.Quote is {Current:false}) {Reprice();return;}
        _chosen=option;
        foreach (System.Windows.Controls.Button b in Options.Children)
        {
            b.BorderBrush=Ink(Equals(b.Tag,option) ? "Gold" : "Line");
            b.Background=Ink(Equals(b.Tag,option) ? "NavActive" : "Panel");
        }
        Preview.Text=$"{option.Price.Label}   ·   {option.Cut:0.##}% off"+
            (option.Distorted ? $"   ·   Caution, your target was {option.Target}% off." : "");
        CopyAmount.IsEnabled=true;
    }
    private void Copy_Click(object sender,RoutedEventArgs e)
    {
        if (_chosen==null) return;
        if (_chosen.Quote is {Current:false}) {Reprice();return;}
        try
        {
            Clipboard.SetText(_chosen.Price.AmountText);
            Notice($"Copied {_chosen.Price.AmountText}. Select {_chosen.Price.Unit} in game. Record the change only after setting the price.");
        }
        catch (ExternalException) { Notice("Clipboard busy. Try again."); }
    }
    private async void Refresh_Click(object sender,RoutedEventArgs e)
    {
        if (_scope==null) return;
        if (_snapshot?.Current==true && _snapshot.Markets.ContainsKey(_scope.League))
        { Notice("Already using the latest completed hour."); return; }
        if (DateTimeOffset.UtcNow<_retry) {Notice($"Refresh available at {_retry.ToLocalTime():HH:mm:ss}.");return;}
        var generation=_generation;
        RefreshRates.IsEnabled=SideRefresh.IsEnabled=false;
        Notice("Checking the last completed exchange hour…");
        try
        {
            var snapshot=await Task.Run(()=>ExchangeHour.Download(new BootCatalog().Rules.MarketIds,CancellationToken.None));
            if (generation!=_generation || _scope==null) return;
            if (!snapshot.Current || !snapshot.Markets.TryGetValue(_scope.League,out var pairs) || pairs.Count==0)
            { Notice("No current data for this league. You can still enter a rate."); return; }
            _snapshot=snapshot;
            Reprice();
            DrawCuts();
            Notice("Rates refreshed. Clear the manual rate to use the exchange.");
            ProjectStore.Tablets.Cache(snapshot);
        }
        catch (ExchangeDelay ex)
        {
            _retry=ex.Retry;
            if (generation==_generation) Notice($"Exchange busy. Retry after {_retry.ToLocalTime():HH:mm:ss}.");
        }
        catch (Exception ex) when (StoreError(ex) || ex is HttpRequestException or OperationCanceledException or KeyNotFoundException or FormatException)
        {
            _retry=DateTimeOffset.UtcNow.AddMinutes(1);
            if (generation==_generation) Notice("Could not refresh or cache these rates. Manual entry remains available.");
        }
        finally { RefreshRates.IsEnabled=SideRefresh.IsEnabled=true; }
    }

    private void Stop_Click(object sender,RoutedEventArgs e)=>BeginConfirmation(EntryKind.Stop);
    private void Sale_Click(object sender,RoutedEventArgs e)=>BeginConfirmation(EntryKind.Sale);
    private void Relist_Click(object sender,RoutedEventArgs e)=>BeginConfirmation(EntryKind.Relist);
    private void Edit_Click(object sender,RoutedEventArgs e)=>BeginConfirmation(EntryKind.Change);
    private void Cancel_Click(object sender,RoutedEventArgs e)
    {
        Confirmation.Visibility=Visibility.Collapsed;
        TimelineHeading.IsEnabled=Pricing.IsEnabled=true;
        Notice();
    }
    private void BeginConfirmation(EntryKind action)
    {
        if (_selected==null) return;
        if (action==EntryKind.Change && _chosen?.Quote is {Current:false}) {Reprice();return;}
        _action=action;
        _confirming=action==EntryKind.Change ? _chosen : null;
        _operation=Guid.NewGuid();
        var price=(action==EntryKind.Change ? _chosen?.Price : null) ?? _selected.Last.Price;
        Amount.Text=price.AmountText;
        Unit.SelectedItem=price.Unit;
        Lot.Text=$"for {price.Lot}";
        Negotiable.IsChecked=price.Negotiable;
        ConfirmTitle.Text=action switch
        {
            EntryKind.Stop=>"Keep this history as inactive? This will not record a sale.",
            EntryKind.Sale=>"Enter the actual proceeds for this lot. This closes the listing and adds the sale to Balance.",
            EntryKind.Relist=>"Confirm the price you set in game to start a new linked listing.",
            _=>"Confirm the current price in game. An unchanged price records a recheck."
        };
        Record.Content=action switch {EntryKind.Stop=>"Stop tracking",EntryKind.Sale=>"Confirm sale",EntryKind.Relist=>"Start relist",_=>"Record change"};
        Confirmation.Visibility=Visibility.Visible;
        FinalPrice.Visibility=Show(action!=EntryKind.Stop);
        TimelineHeading.IsEnabled=Pricing.IsEnabled=false;
        Confirmation.UpdateLayout();
        Confirmation.BringIntoView();
        Record.Focus();
    }
    private void Record_Click(object sender,RoutedEventArgs e)
    {
        if (_selected is not {} listing || Confirmation.Visibility!=Visibility.Visible) return;
        if (!Ask.Number(Amount.Text,out var value) || Unit.SelectedItem is not string unit)
        { Notice("Enter the price set in game."); return; }
        var price=new Ask(value,unit,listing.Last.Price.Lot,Negotiable.IsChecked==true);
        if (!price.Valid) { Notice("Bulk lots require a whole price.");return; }
        var now=DateTimeOffset.UtcNow;
        var entry=_action==EntryKind.Relist ? listing.Relist(price,now) with {Id=_operation} :
            _action==EntryKind.Sale ? listing.Sold(price,now) :
            listing.Next(price,now,_action==EntryKind.Stop);
        if (_action==EntryKind.Change && _confirming is {Quote:{} quote} && _confirming.Price==price)
        {
            if (!quote.Current) {Cancel_Click(sender,e); Reprice(); Notice("Rate expired. Review the price again."); return;}
            entry=entry with {Evidence=$"{quote.Evidence} · 1 {quote.From} ≈ {quote.Rate} {quote.To}"};
        }
        if (!Save(entry,_operation)) return;
        if (_action is EntryKind.Stop or EntryKind.Sale) ShowClosed.IsChecked=true;
        SelectListing(Listings().First(l=>l.Last.Id==entry.Id));
        Notice(entry.Kind switch { EntryKind.Stop=>"Tracking stopped. No sale recorded.",
            EntryKind.Seen=>"Rechecked. The price clock is unchanged.",_=>"Listing history updated." });
    }
}
