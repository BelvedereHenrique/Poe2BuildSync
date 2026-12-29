using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Poe2BuildSync.Crafting;
using Button=System.Windows.Controls.Button;
using Brushes=System.Windows.Media.Brushes;
using KeyEventArgs=System.Windows.Input.KeyEventArgs;

namespace Poe2BuildSync;

public partial class InspectView
{
    private bool _updatingPreferences;
    private string[] _scopes=[];
    private InspectPriorities Preferences => _session.Priorities;
    private InspectAffix? SelectedAffix => PriorityMod.SelectedIndex is var index && index>=0 &&
        _session.Current is {} item && index<item.Affixes.Length ? item.Affixes[index] : null;
    private string? SelectedScope => _scopes.ElementAtOrDefault(PriorityScope.SelectedIndex);

    private void InitializePriorities()
    {
        ThresholdKind.ItemsSource=new[]{"At least","At most"};
        ThresholdKind.SelectedIndex=0;
    }

    private void RefreshPriorities()
    {
        if (!IsVisible || _session.Current is not {} item) return;
        // A preset switch is entirely local. Do not reload art, touch the clipboard or move the scroll view.
        RenderPriorities(item);
        RenderRows(item);
    }

    private void RenderPriorities(ItemSnapshot? item)
    {
        PriorityPanel.Visibility=When(Pinned && item is { Affixes.Length:>0 });
        if (PriorityPanel.Visibility!=Visibility.Visible)
        {
            PriorityPanel.IsExpanded=false;
            PresetForm.Visibility=Visibility.Collapsed;
            PresetName.Clear();
            return;
        }
        PriorityPanel.IsEnabled=_session.Pending==null && Preferences.Compatible;
        PriorityPanel.Header=Preferences.Compatible ? $"Priorities  ·  {Preferences.Active}" : "Priorities need a newer rules version";
        if (!Preferences.Compatible || item==null) return;
        _updatingPreferences=true;
        try
        {
            Presets.ItemsSource=Preferences.Names;
            Presets.SelectedItem=Preferences.Active;
            var old=PriorityMod.SelectedItem;
            PriorityMod.ItemsSource=item.Affixes.Select(a=>
                $"{a.Side ?? a.Source} · {a.Text.ReplaceLineEndings(" · ")}").ToArray();
            PriorityMod.SelectedItem=old;
            if (PriorityMod.SelectedIndex<0) PriorityMod.SelectedIndex=0;
            var scope=SelectedScope;
            _scopes=item.PriorityBase==null ? ["Class","All"] : ["Base","Class","All"];
            PriorityScope.ItemsSource=_scopes.Select(s=>s switch
            {
                "Base"=>$"This base · {item.PriorityBase}",
                "Class"=>item.ItemClass,
                _=>"All items"
            }).ToArray();
            PriorityScope.SelectedIndex=Math.Max(0,Array.IndexOf(_scopes,scope));
            UndoPriority.IsEnabled=Preferences.CanUndo;
        }
        finally { _updatingPreferences=false; }
        ShowRule();
    }

    private void Preset_Changed(object sender,SelectionChangedEventArgs e)
    {
        if (!_updatingPreferences && Presets.SelectedItem is string name) Preferences.Select(name);
    }

    private void NewPreset_Click(object sender,RoutedEventArgs e)
    {
        PresetForm.Visibility=When(!PresetForm.IsVisible);
        if (PresetForm.IsVisible) PresetName.Focus();
    }

    private void PresetName_KeyDown(object sender,KeyEventArgs e)
    {
        if (e.Key!=Key.Enter) return;
        e.Handled=true;
        CreatePreset_Click(sender,e);
    }

    private void CreatePreset_Click(object sender,RoutedEventArgs e)
    {
        if (!Preferences.AddPreset(PresetName.Text))
        {
            PriorityInfo.Text="Enter a new, distinct preset name.";
            return;
        }
        PresetName.Clear();
        PresetForm.Visibility=Visibility.Collapsed;
        PriorityMod.Focus();
    }

    private void PrioritySelection_Changed(object sender,SelectionChangedEventArgs e)
    {
        if (!_updatingPreferences) ShowRule();
    }

    private void ShowRule()
    {
        if (_session.Current is not {} item || SelectedAffix is not {} a || SelectedScope is not {} scope) return;
        PriorityMod.ToolTip=PriorityMod.SelectedItem;
        PriorityScope.ToolTip=PriorityScope.SelectedItem;
        var direct=Preferences.Direct(item,a,scope);
        var match=Preferences.Match(item,a);
        bool variable=InspectPriorities.Roll(a)!=null;
        ThresholdPanel.Visibility=When(variable);
        ThresholdKind.SelectedIndex=direct?.AtMost==true ? 1 : 0;
        Threshold.Text=direct?.Threshold?.ToString(CultureInfo.CurrentCulture) ?? "";
        var status=match==null ? "No priority set." : $"Effective rule · {match.Description}";
        if (variable && direct?.Threshold==null) status+=" Leave the value empty for all rolls.";
        if (Preferences.HasUnknownRules) status+=" Some saved rules are unrecognized and were skipped.";
        PriorityInfo.Text=status;
    }

    private void Priority_Click(object sender,RoutedEventArgs e)
    {
        if (_session.Current is not {} item || SelectedAffix is not {} a || SelectedScope is not {} scope ||
            sender is not Button { Content:string choice }) return;
        decimal? limit=null;
        if (choice is "Avoid" or "Prefer" && ThresholdPanel.IsVisible && !string.IsNullOrWhiteSpace(Threshold.Text))
        {
            const NumberStyles style=NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint;
            var input=Threshold.Text.Trim();
            if (!decimal.TryParse(input,style,CultureInfo.CurrentCulture,out var parsed) &&
                !decimal.TryParse(input,style,CultureInfo.InvariantCulture,out parsed))
            {
                PriorityInfo.Text="Use a number or leave the value empty.";
                return;
            }
            limit=parsed;
        }
        if (!Preferences.Set(item,a,scope,choice,limit,ThresholdKind.SelectedIndex==1)) ShowRule();
    }

    private void UndoPriority_Click(object sender,RoutedEventArgs e) => Preferences.Undo();

    private void MarkPriority(Border row,ItemSnapshot item,InspectAffix a)
    {
        if (Preferences.Match(item,a) is not { Active:true } match || match.Rule.Choice=="Neutral") return;
        var ink=match.Rule.Choice=="Prefer" ? Ink("SuccessBrush") : Brushes.LightCoral;
        row.BorderBrush=ink;
        row.BorderThickness=new Thickness(3,0,0,0);
        row.Padding=new Thickness(7,6,10,6);
        var content=row.Child;
        var panel=new DockPanel();
        var marker=new TextBlock { Text=match.Rule.Choice, Foreground=ink, FontSize=12,
            Margin=new Thickness(8,1,0,0), ToolTip=$"{Preferences.Active} · {match.Description}" };
        DockPanel.SetDock(marker,Dock.Right);
        row.Child=panel;
        panel.Children.Add(marker);
        panel.Children.Add(content);
    }
}
