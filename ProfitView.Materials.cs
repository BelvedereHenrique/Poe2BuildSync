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
        public string Detail=>Action.Process==ForgeProcess.Mark ? (Action.Floor>0 ? $"Mod level {Action.Floor}+  ·  " : "")+Price :
            Secondary!=null ? Secondary+"  ·  "+Price :
            Action.Grants==null && Action.Floor>0 ? $"{Price}  ·  Prefers mod level {Action.Floor}+" : Price;
        public string Summary=>Action.Label+"   ·   "+Price;
        public string Label=>Primary+"   ·   "+Tier+Effect+"   ·   "+Detail;
    }

    private void MaterialColumns_Changed(object sender,SizeChangedEventArgs e) =>
        ((UniformGrid)sender).Columns=e.NewSize.Width<440 ? 1 : 2;

    private RadioButton Category(CraftMethod m)=>m.Process switch
    {
        ForgeProcess.Mark or ForgeProcess.Reforge=>Forgemark,
        ForgeProcess.Desecrate or ForgeProcess.Reveal or ForgeProcess.Echoes or ForgeProcess.Light=>Desecrate,
        ForgeProcess.Standard=>m.Omen!=null ? Omens : m.Grants!=null ? Essences : Orbs,
        _=>Corrupt
    };

    private CraftMethod? WithoutOmen(CraftMethod? selected)=>selected?.Omen==null ? null :
        _choices.FirstOrDefault(c=>c.Omen==null && c.Currency==selected.Currency &&
            (c.Process==selected.Process || selected.Process==ForgeProcess.Light));

    private void RemoveOmen_Click(object sender,RoutedEventArgs e)
    {
        if (WithoutOmen(Method.SelectedValue as CraftMethod) is {} plain) SelectMaterial(plain.Label);
    }

    private void ShowChoices(CraftMethod[] choices,CraftMethod? selected)
    {
        _choices=choices;
        void SetTab(RadioButton tab,string name)
        {
            int count=choices.Count(m=>Category(m)==tab);
            tab.Content=$"{name}   {count}";
            tab.IsEnabled=count>0;
            tab.ToolTip=count>0 ? null : (tab==Forgemark || tab==Desecrate) && _tree?.Item.Rarity!="Rare"
                ? "Upgrade to rare first." : "No available options for this item right now.";
        }
        SetTab(Orbs,"Orbs");
        SetTab(Essences,"Essences");
        SetTab(Omens,"Omen pairs");
        SetTab(Forgemark,"Forgemark");
        SetTab(Desecrate,"Desecrate");
        SetTab(Corrupt,"Corrupt");
        Categories.Visibility=Show(choices.Length>0);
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
        var tab=Categories.Children.OfType<RadioButton>().FirstOrDefault(t=>t.IsChecked==true) ?? Orbs;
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
            var group=_choices.Where(m=>Category(m)==tab);
            if (tab==Orbs || tab==Essences || tab==Omens)
                group=group.OrderBy(m=>m.Removes)
                    .ThenBy(m=>m.Omen!=null ? m.Currency : m.Grants!=null ? "" : m.Currency.Replace("Greater ","").Replace("Perfect ",""))
                    .ThenBy(m=>m.Floor);
            Method.ItemsSource=group.Select(Option).ToArray();
            Method.SelectedValue=selected;
        }
        finally { _changingChoices=false; }
    }

    private static string RollEffect(CraftMethod method)
    {
        string side=method.Side ?? "modifier";
        switch (method.Process)
        {
            case ForgeProcess.Mark: return method.Mark!;
            case ForgeProcess.Desecrate: return (method.Removes ? "Replace a random " : "Add a ")+side;
            case ForgeProcess.Light: return "Remove the desecrated modifier";
            case ForgeProcess.Echoes: return "Reroll all choices once";
            case ForgeProcess.Standard: break;
            default: return method.Hint!;
        }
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
        if (choice.Omen=="Omen of Corruption") title=choice.Omen;
        if (choice.Process is ForgeProcess.Mark or ForgeProcess.Reveal)
            title+=(choice.Side=="prefix" ? "  ·  Prefix" : "  ·  Suffix");
        string cost=Cost(choice) switch {0=>"Free",decimal price=>Format(price)+" Ex",_=>"Unpriced"};
        var preview=_base?.Sandbox?.PreviewGrant(choice);
        var rank=choice.Process switch
        {
            ForgeProcess.Mark=>_tree?.Item.Mods.First(x=>x.Id==choice.MarkedId).Tier,
            ForgeProcess.Reveal=>_tree?.Item.Offers.First(x=>x.Id==choice.MarkedId).Tier,
            _=>preview?.Tier.Rank
        };
        ImageSource Art(string name)
        {
            if (!_symbols.TryGetValue(name,out var icon))
                _symbols[name]=icon=MaterialSymbols.Draw(name);
            return icon;
        }
        return new(choice,title,preview?.Text ?? RollEffect(choice),cost,Ink(choice.Removes ? "DangerBrush":"TextBrush"),
            Art(choice.Omen ?? choice.Currency),choice.Omen==null ? null : Art(choice.Currency),
            rank,TierInk(rank));
    }

    private async void MaterialArt_Loaded(object sender,RoutedEventArgs e)
    {
        if (_sample || sender is not Image {IsVisible:true,Tag:string name} image ||
            name is "Well of Souls" or "Reforging Bench") return;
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
