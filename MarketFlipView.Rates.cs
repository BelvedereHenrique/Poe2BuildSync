using System.Windows;
using System.Windows.Controls;
using Poe2BuildSync.Trading;
using Button=System.Windows.Controls.Button;

namespace Poe2BuildSync;

public partial class MarketFlipView
{
    private FlipLeg? _checking;

    private void ToggleExample()
    {
        _download?.Cancel();
        _download=null;
        CloseRates();
        if (!_sample)
        {
            _before=Query(out _)??new("Divine Orb",3,Turnover:5,CrossCheck:true);
            _sample=true;
            Configure(new("Divine Orb",3,Via:"Masterwork Rune"));
        }
        else
        {
            _sample=false;
            Configure(_before!);
            _before=null;
        }
        Activate();
    }

    private void CloseRates()
    {
        _checking=null;
        Editor.Visibility=Visibility.Collapsed;
        Detail.Visibility=Visibility.Visible;
    }

    private void Edit(FlipLeg? leg=null)
    {
        Detail.Visibility=Visibility.Collapsed;
        Editor.Visibility=Visibility.Visible;
        _binding=true;
        From.ItemsSource=To.ItemsSource=Unit.ItemsSource;
        From.SelectedItem=leg?.Rate.From??Unit.SelectedItem;
        To.SelectedItem=leg?.Rate.To??(From.SelectedItem as string=="Exalted Orb" ? "Divine Orb":"Exalted Orb");
        _binding=false;
        PairChanged();
        if (leg!=null && !leg.Rate.Lot)
        {
            // Leave payment blank so Apply cannot mistake an estimate for a checked quote.
            _checking=leg;
            Get.Text=leg.Get.ToString();
        }
        Editor.ScrollToTop();
        var first=leg==null ? Get : Give;
        first.Focus();
        first.SelectAll();
        ListEdits();
    }

    private void PairChanged()
    {
        if (_binding || From.SelectedItem is not string a || To.SelectedItem is not string b) return;
        _checking=null;
        LotCheck.Visibility=Visibility.Collapsed;
        _manual.TryGetValue((a,b),out var current);
        Give.Text=current?.Give.ToString()??"";
        Get.Text=current?.Get.ToString()??"";
        Fee.Text=current?.GoldPerUnit?.ToString()??"";
        FeeLabel.Text="Gold per item received   ·   "+(ExchangeItems.Fee(b) is long fee ? $"blank uses {N(fee)}":"blank leaves it unknown");
        Error.Text="";
        RateHint();
    }

    private void CheckLot()
    {
        if (_checking is not {} leg) return;
        var r=leg.Rate;
        LotCheck.Visibility=Visibility.Visible;
        LotCheck.Foreground=Ink("Gold");
        LotCheck.Text=$"This step needs {Amount(leg.Get,r.To)}. You have {Amount(leg.Available,r.From)}.";
        if (!Whole(Give.Text,out var give) || !Whole(Get.Text,out var get)) return;
        var offer=new FlipRate(r.From,r.To,give,get,FlipSource.Manual);
        long cost=offer.Needed(leg.Get);
        bool fits=cost<=leg.Available;
        LotCheck.Foreground=Ink(fits?"Success":"Pending");
        LotCheck.Text=$"For {N(leg.Get)} you need {Amount(cost,r.From)}   ·   "+
            (fits ? "Within budget" : $"{Amount(cost-leg.Available,r.From)} short");
    }

    private void RateHint()
    {
        if (From.SelectedItem is not string a || To.SelectedItem is not string b) return;
        var rate=_market.Quotes([]).FirstOrDefault(r=>r.From==a && r.To==b);
        Reference.Foreground=Ink(rate?.Excluded!=null ? "Pending":"Muted");
        Reference.Text=rate==null ? "No recorded pair." :
            rate.Excluded is string reason ? $"Excluded · {reason}. Enter the offer shown in PoE2." :
            "Historical average"+
            (rate.Give<=rate.Get ? $"   ·   1 {UnitName(a)} ≈ {(decimal)rate.Get/rate.Give:0.####} {UnitName(b)}"
            : $"   ·   {(decimal)rate.Give/rate.Get:0.####} {UnitName(a)} ≈ 1 {UnitName(b)}");
    }

    private void Apply()
    {
        if (From.SelectedItem is not string a || To.SelectedItem is not string b || a==b)
        { Error.Text="Choose two different items.";return; }
        if (!Whole(Give.Text,out var give) || !Whole(Get.Text,out var get))
        { Error.Text="Enter positive whole amounts for both sides.";return; }
        long? fee=null;
        if (!string.IsNullOrWhiteSpace(Fee.Text))
        {
            if (!Whole(Fee.Text,out var g)) { Error.Text="Enter a whole gold fee or leave it blank.";return; }
            fee=g;
        }
        _checks.Remove(a,b);
        _manual[(a,b)]=new(a,b,give,get,FlipSource.Manual,fee);
        ReloadEdits();
        CloseRates();
    }

    private void ReloadEdits()
    {
        RebuildRates();
        Status();
        Changed();
        if (Editor.IsVisible) ListEdits();
    }

    private void ListEdits()
    {
        Edits.Children.Clear();
        foreach (var scan in _checks.Rates) Edits.Children.Add(ScanLine(scan));
        foreach(var (key,rate) in _manual)
        {
            var line=new DockPanel{Margin=new Thickness(0,4,0,0)};
            var remove=new Button{Content="Remove",Padding=new Thickness(10,4,10,4)};
            DockPanel.SetDock(remove,Dock.Right);
            remove.Click+=(_,_)=>{
                _manual.Remove(key);
                ReloadEdits();
                ListEdits();
                PairChanged();
            };
            line.Children.Add(remove);
            var pair=new Button{Content=new TextBlock{Text=$"{Amount(rate.Give,key.Item1)} → {Amount(rate.Get,key.Item2)}",
                TextWrapping=TextWrapping.Wrap},HorizontalContentAlignment=System.Windows.HorizontalAlignment.Left,
                Padding=new Thickness(8,5,8,5),Margin=new Thickness(0,0,6,0)};
            pair.Click+=(_,_)=>{
                From.SelectedItem=rate.From;
                To.SelectedItem=rate.To;
                PairChanged();
                Editor.ScrollToTop();
            };
            line.Children.Add(pair);
            Edits.Children.Add(line);
        }
    }
}
