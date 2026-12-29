using System.Windows;
using System.Windows.Controls;
using Poe2BuildSync.Crafting;

namespace Poe2BuildSync;

public partial class InspectView
{
    private bool? DefaultDirection(InspectAffix a) =>
        _session.Current?.Rarity=="Unique" && a.Source=="Explicit" ? UniqueRollSummary.Lower(a) : false;
    private bool? Direction(InspectAffix a) =>
        _directions.TryGetValue(a.Family,out var lower) ? lower : DefaultDirection(a);

    private void RenderUnique(ItemSnapshot item)
    {
        UniquePanel.Visibility=When(item.Rarity=="Unique");
        if (item.Rarity!="Unique") return;
        var data=InspectData.Current;
        var drop=data.Drop(item);
        var summary=UniqueRollSummary.Measure(item.Affixes,Direction);
        string coverage=$"{summary.Scored}/{summary.Variable} scored";
        string rolls=summary.Score is {} score ? $"Rolls {score:0.#%}   ·   {coverage}" :
            summary.Variable>0 ? coverage : summary.Unknown>0 || !item.Affixes.Any(a=>a.Source=="Explicit") ?
            "Rolls unknown" : "Fixed rolls";
        UniqueLabel.Text=$"{drop?.Label ?? "Drop source unknown"}   ·   {rolls}";
        DropInfo.Text=(drop?.Description ?? "No single match for this name and base.")+
            $"   ·   {data.DropRevision}\nDrop labels do not predict price or drop probability.";
        UniquePanel.ToolTip=DropInfo.Text;
        RollInfo.Text="Each variable explicit modifier has equal weight. Its variable rolls are averaged first. Fixed effects are excluded."+
            (summary.Unknown>0 ? $" Missing or invalid ranges on {summary.Unknown} modifier(s). Use Ctrl+Alt+C." : "")+
            (summary.Variable>summary.Scored ? " Unscored rolls need a verified range and direction. Click a Position bar for lower, higher, then undecided." : "");
    }

    private bool _settingGrade;
    private void RenderEquipment(ItemSnapshot? item)
    {
        BasisPanel.Visibility=ProjectionPanel.Visibility=Visibility.Collapsed;
        Metrics.Children.Clear();
        if (item==null) return;
        var data=InspectData.Current;
        var basis=data.BaseOf(item);
        var metrics=basis?.Compare(data.Equipment) ?? [];
        bool equipment=basis!=null || item.Item.Defences().Any() || item.Item.Filters.Any(f=>f.Field=="aps");
        if (!equipment) return;
        BasisPanel.Visibility=Visibility.Visible;
        BasisLabel.Text="Base comparison   ·   "+(metrics.Length==0 ? "Unavailable" : string.Join("   ·   ",
            metrics.Where(m=>basis?.Weapon!=true || m.Name=="Physical DPS").Select(m=>$"{m.Name} {m.Fraction:0.#%}")));
        BasisScope.Text=basis==null || metrics.Length==0 ? "No comparable unmodified base in the local data." :
            $"{basis.Name}   ·   Requires level {basis.Level}\n{basis.Class}   ·   All levels   ·   0% quality   ·   No modifiers or runes"+
            (basis.Weapon ? "" : "\nOnly bases with the same defence types.")+$"   ·   RePoE {data.Revision}";
        foreach (var m in metrics)
        {
            var row=new DockPanel { Margin=new Thickness(0,7,0,0) };
            var values=new TextBlock { Text=$"{m.Value:0.##} / {m.Max:0.##}    {m.Fraction:0.#%}",
                Foreground=Ink(m.Value==m.Max ? "SuccessBrush" : "GoldBrush"),FontSize=13 };
            DockPanel.SetDock(values,Dock.Right);
            row.Children.Add(values);
            row.Children.Add(new TextBlock { Text=m.Name,TextWrapping=TextWrapping.Wrap,FontSize=13,Foreground=Ink("TextBrush") });
            Metrics.Children.Add(row);
            Metrics.Children.Add(new TextBlock { Text="Best   "+string.Join(", ",m.Leaders),FontSize=12,
                TextWrapping=TextWrapping.Wrap,Foreground=Ink("MutedBrush") });
        }
        _settingGrade=true;
        try
        {
            int previous=RuneGrade.SelectedIndex;
            RuneGrade.ItemsSource=data.Iron.Select(r=>$"{r.Name}   +{(basis?.Weapon==true ? r.Weapon : r.Armour)}%").ToArray();
            RuneGrade.SelectedIndex=previous>=0 ? previous : Array.FindIndex(data.Iron,r=>r.Name=="Greater Iron Rune");
        }
        finally { _settingGrade=false; }
        RenderProjection(item,basis);
    }

    private void Grade_Changed(object sender,SelectionChangedEventArgs e)
    {
        if (!_settingGrade && _session.Current is {} item) RenderProjection(item,InspectData.Current.BaseOf(item));
    }

    private void RenderProjection(ItemSnapshot item,EquipmentBase? basis)
    {
        if (RuneGrade.SelectedIndex<0) return;
        var data=InspectData.Current;
        var preview=InspectProjection.Create(item,basis,data.Iron[RuneGrade.SelectedIndex]);
        ProjectionPanel.Visibility=When(preview!=null && item.Rarity!="Unique");
        if (preview==null) return;
        bool rune=preview.Action!=null;
        ProjectionLabel.Text=preview.Rows.Length==0 ? "Quality   ·   Unavailable" : $"Quality {preview.Target}%   ·   "+
            string.Join("   ·   ",preview.Rows.Select(r=>$"{r.Name} ≈{r.Quality:0.##}"))+(rune ? "   ·   Iron Rune" : "");
        RuneGrade.Visibility=When(rune);
        RuneAction.Text=preview.Action ?? preview.Reason;
        ProjectionNote.Text=$"RePoE {data.Revision}   ·   Live patch unverified."+
            (preview.Rows.Length==0 ? "" : " Approximate values. Change is measured from Now."+
                (rune ? " With rune includes target quality." : ""));
        ProjectionTable.Children.Clear();
        ProjectionTable.RowDefinitions.Clear();
        ProjectionTable.Visibility=When(preview.Rows.Length>0);
        ProjectionTable.ColumnDefinitions[3].Width=rune ? new GridLength(1,GridUnitType.Star) : new GridLength(0);
        void Line(string[] cells,decimal? change=null)
        {
            int row=ProjectionTable.RowDefinitions.Count;
            ProjectionTable.RowDefinitions.Add(new RowDefinition { Height=GridLength.Auto });
            for (int i=0;i<cells.Length;i++)
            {
                if (!rune && i==3) continue;
                string brush=row==0 ? "MutedBrush" : i==4 && change>0 ? "SuccessBrush" :
                    i==4 && change<0 ? "PendingBrush" : "TextBrush";
                var cell=new TextBlock { Text=cells[i],FontSize=row==0 ? 12 : 13,Foreground=Ink(brush),
                    TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,4),
                    TextAlignment=i==0 ? TextAlignment.Left : TextAlignment.Right };
                Grid.SetColumn(cell,i);
                Grid.SetRow(cell,row);
                ProjectionTable.Children.Add(cell);
            }
        }
        Line(["Stat","Now",$"{preview.Target}% quality","With rune","Change"]);
        foreach (var r in preview.Rows)
        {
            decimal delta=(r.WithRune ?? r.Quality)-r.Now;
            Line([r.Name,$"{r.Now:0.##}",$"{r.Quality:0.##}",$"{r.WithRune:0.##}",$"{delta:+0.##;-0.##;0}"],delta);
        }
    }
}
