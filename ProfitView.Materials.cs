using Poe2BuildSync.Crafting;
using System.Windows;
using System.Windows.Controls;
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

    private sealed record MaterialOption(CraftMethod Action,string Title,string Detail,Brush Tone,
        ImageSource Artwork,ImageSource? SecondArtwork,string? Grant)
    {
        public string Primary=>Action.Omen ?? Action.Currency;
        public string? Secondary=>Action.Omen==null ? null : Action.Currency;
        public Visibility Paired=>Secondary==null ? Visibility.Collapsed : Visibility.Visible;
        public string Label=>Action.Label+"   ·   "+(Grant ?? Detail);
    }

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

    private MaterialOption Option(CraftMethod choice)
    {
        var title=choice.Omen?.Replace("Omen of ","") ?? choice.Currency;
        string cost=Cost(choice) is decimal price ? Format(price)+" Ex" : "Unpriced";
        string info=choice.Omen!=null ? choice.Currency+"  ·  "+cost :
            choice.Replaces ? cost+"  ·  Replaces" : choice.Removes ? cost+"  ·  Removes" : cost;
        string? grant=null;
        if (_base?.Sandbox?.PreviewGrant(choice) is {} preview)
        {
            if (preview.Tier.Rank is int rank) info+=$"  ·  T{rank}";
            grant=info+"  ·  "+preview.Text;
            if (preview.Tier.Interval is {} interval) info+="  ·  "+interval;
        }
        ImageSource Art(string name)
        {
            if (!_symbols.TryGetValue(name,out var icon))
                _symbols[name]=icon=MaterialSymbols.Draw(name);
            return icon;
        }
        return new(choice,title,info,Ink(choice.Removes ? "DangerBrush":"MutedBrush"),
            Art(choice.Omen ?? choice.Currency),choice.Omen==null ? null : Art(choice.Currency),grant);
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
