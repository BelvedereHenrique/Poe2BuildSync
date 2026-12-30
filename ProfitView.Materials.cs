using Poe2BuildSync.Crafting;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Brush=System.Windows.Media.Brush;
using Image=System.Windows.Controls.Image;
using RadioButton=System.Windows.Controls.RadioButton;

namespace Poe2BuildSync;

public partial class ProfitView
{
    private CraftMethod[] _choices=[];
    private bool _changingChoices;
    private readonly Dictionary<string,ImageSource> _symbols=new();
    private readonly SemaphoreSlim _artSlots=new(4);

    private sealed record MaterialOption(CraftMethod Action,string Title,string Effect,string Price,Brush Tone,
        ImageSource Artwork,ImageSource? SecondArtwork,int? Rank,Brush TierTone)
    {
        public string Primary=>Action.Omen ?? Action.Currency;
        public string? Secondary=>Action.Omen==null ? null : Action.Currency;
        public Visibility Paired=>Secondary==null ? Visibility.Collapsed : Visibility.Visible;
        public string Tier=>Rank is int n ? $"T{n}  " : "";
        public string Detail=>Secondary!=null ? Secondary+"  ·  "+Price :
            Action.Grants==null && Action.Floor>0 ? $"{Price}  ·  Prefers mod level {Action.Floor}+" : Price;
        public string Summary=>Action.Label+"   ·   "+Price;
        public string Label=>Primary+"   ·   "+Tier+Effect+"   ·   "+Detail;
    }

    private void MaterialColumns_Changed(object sender,SizeChangedEventArgs e) =>
        ((UniformGrid)sender).Columns=e.NewSize.Width<440 ? 1 : 2;

    private RadioButton Category(CraftMethod m)=>m.Omen!=null ? Omens : m.Grants!=null ? Essences : Orbs;

    private void ShowChoices(CraftMethod[] choices,CraftMethod? selected)
    {
        _choices=choices;
        void SetTab(RadioButton tab,string name)
        {
            int count=choices.Count(m=>Category(m)==tab);
            tab.Content=$"{name}   {count}";
            tab.IsEnabled=count>0;
            tab.ToolTip=count==0 ? "No verified options in this group for the current item." : null;
        }
        SetTab(Orbs,"Orbs");
        SetTab(Essences,"Essences");
        SetTab(Omens,"Omen pairs");
        var first=selected ?? choices.FirstOrDefault();
        ShowCategory(first==null ? Orbs : Category(first),selected);
        BenchScroll.ScrollToTop();
    }

    private void Category_Changed(object sender,RoutedEventArgs e)
    {
        if (_changingChoices || sender is not RadioButton tab) return;
        var options=_choices.Where(m=>Category(m)==tab).ToArray();
        var recommended=_tree?.Cursor<0 ? _forecast?.Best?.Action : null;
        ShowCategory(tab,options.FirstOrDefault(m=>m.Label==recommended) ?? options.FirstOrDefault());
        UpdateForecast();
    }

    private void RefreshMaterials()
    {
        if (_binding || _tree==null || _choices.Length==0) return;
        var tab=Essences.IsChecked==true ? Essences : Omens.IsChecked==true ? Omens : Orbs;
        ShowCategory(tab,Method.SelectedValue as CraftMethod);
    }

    private void SelectMaterial(string label)
    {
        if (_choices.FirstOrDefault(m=>m.Label==label) is not {} choice) return;
        ShowCategory(Category(choice),choice);
        UpdateForecast();
        BenchScroll.ScrollToTop();
    }

    private void ShowCategory(RadioButton tab,CraftMethod? selected)
    {
        _changingChoices=true;
        try
        {
            tab.IsChecked=true;
            Trials.Children.Clear();
            Method.ItemsSource=_choices.Where(m=>Category(m)==tab)
                .OrderBy(m=>m.Removes)
                .ThenBy(m=>m.Omen!=null ? m.Currency : m.Grants!=null ? "" : m.Currency.Replace("Greater ","").Replace("Perfect ",""))
                .ThenBy(m=>m.Floor).Select(Option).ToArray();
            Method.SelectedValue=selected;
        }
        finally { _changingChoices=false; }
    }

    private static string RollEffect(CraftMethod method)
    {
        string side=method.Side ?? "modifier";
        if (method.Replaces)
            return method.Side==null ? "Replaces a random modifier" : $"Removes a random {side}, then rolls a new modifier";
        if (method.Removes)
            return method.Draws>1 ? $"Removes {method.Draws} random modifiers" : $"Removes a random {side}";
        string addition=method.Draws>1 ? $"Adds {method.Draws} modifiers" : $"Adds a {side}";
        return method.From==method.To ? addition : $"{addition} · {method.From} → {method.To}";
    }

    private MaterialOption Option(CraftMethod choice)
    {
        var title=choice.Omen?.Replace("Omen of ","") ?? choice.Currency;
        string cost=Cost(choice) is decimal price ? Format(price)+" Ex" : "Unpriced";
        var preview=_base?.Sandbox?.PreviewGrant(choice);
        ImageSource Art(string name)
        {
            if (!_symbols.TryGetValue(name,out var icon))
                _symbols[name]=icon=MaterialSymbols.Draw(name);
            return icon;
        }
        return new(choice,title,preview?.Text ?? RollEffect(choice),cost,Ink(choice.Removes ? "DangerBrush":"TextBrush"),
            Art(choice.Omen ?? choice.Currency),choice.Omen==null ? null : Art(choice.Currency),
            preview?.Tier.Rank,TierInk(preview?.Tier.Rank));
    }

    private async void MaterialArt_Loaded(object sender,RoutedEventArgs e)
    {
        if (_sample || sender is not Image {IsVisible:true,Tag:string name} image) return;
        var entry=image.DataContext;
        await _artSlots.WaitAsync();
        try
        {
            if (!image.IsVisible || !ReferenceEquals(image.DataContext,entry)) return;
            var art=await _icons.GetAsync(name,null,CancellationToken.None);
            if (art!=null && ReferenceEquals(image.DataContext,entry))
                image.SetCurrentValue(Image.SourceProperty,art);
        }
        finally { _artSlots.Release(); }
    }
}
