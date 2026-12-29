using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using ComboBox = System.Windows.Controls.ComboBox;
using Color = System.Windows.Media.Color;

namespace Poe2BuildSync;

public partial class MainWindow
{
    private readonly List<ComboBox> _slotEditors = [];
    private ToolPage[] _launcherDraft = ToolWheel.ResolveOrder(null);
    private bool _updatingSlots;

    private void InitializeLauncherEditor()
    {
        string[] directions = ["↑  Top","↗  Top right","→  Right","↘  Bottom right",
            "↓  Bottom","↙  Bottom left","←  Left","↖  Top left"];
        var choices = ToolWheel.Tools.Select(t => new { t.Title, t.Page }).ToArray();
        foreach (var direction in directions)
        {
            int index = _slotEditors.Count;
            var slot = new StackPanel { Width = 152, Margin = new Thickness(0,0,12,10) };
            slot.Children.Add(new TextBlock { Text=direction, Margin=new Thickness(0,0,0,4) });
            var picker = new ComboBox
            {
                Style = (Style)FindResource("VariantPicker"), ItemsSource=choices,
                DisplayMemberPath="Title", SelectedValuePath="Page"
            };
            AutomationProperties.SetName(picker, "Launcher · " + direction);
            picker.SelectionChanged += (_,_) =>
            {
                if (_updatingSlots || picker.SelectedValue is not ToolPage page) return;
                ToolWheel.Assign(_launcherDraft,index,page);
                SyncLauncherSlots();
                LauncherFeedback.Text="Positions swapped. Apply to save.";
            };
            _slotEditors.Add(picker);
            slot.Children.Add(picker);
            LauncherSlots.Children.Add(slot);
        }
        ListLauncher.Checked += (_,_) => HoldLauncher.IsEnabled=false;
        ListLauncher.Unchecked += (_,_) => HoldLauncher.IsEnabled=true;
        Wheel.Previewed += page => LauncherFeedback.Text = $"Preview selected {ToolWheel.Definition(page).Title}.";
        AccentPicker.ItemsSource=Accents.Select(a=>a.Name).ToArray();
        AccentPicker.SelectionChanged += (_,_) => UpdateDisplayPreview();
        OpacityPicker.ValueChanged += (_,_) => UpdateDisplayPreview();
        foreach (var option in new[] { Compact, Contrast })
        {
            option.Checked += (_,_) => UpdateDisplayPreview();
            option.Unchecked += (_,_) => UpdateDisplayPreview();
        }
    }

    private void SetLauncherOrder(IEnumerable<string>? order)
    {
        _launcherDraft=ToolWheel.ResolveOrder(order);
        SyncLauncherSlots();
        LauncherFeedback.Text="";
    }

    private void SyncLauncherSlots()
    {
        _updatingSlots=true;
        try
        {
            for (int i=0;i<_slotEditors.Count;i++) _slotEditors[i].SelectedValue=_launcherDraft[i];
        }
        finally { _updatingSlots=false; }
    }

    private string[] EditedOrder() => _launcherDraft.Select(p=>p.ToString()).ToArray();

    private void ResetOrder_Click(object sender,RoutedEventArgs e)
    {
        SetLauncherOrder(null);
        LauncherFeedback.Text="Default order restored. Apply to save.";
    }

    private void PreviewLauncher_Click(object sender,RoutedEventArgs e)
    {
        Guide.Stop();
        Wheel.Open(ListLauncher.IsChecked==true, order:EditedOrder(), preview:true);
    }

    internal sealed record AccentColors(string Name,Color Bright,Color Dim,Color Active,Color Highlight);
    private static readonly AccentColors[] Accents =
    [
        new("Sanctum",Color.FromRgb(239,196,132),Color.FromRgb(128,98,64),Color.FromRgb(57,49,38),Color.FromRgb(255,223,172)),
        new("Jade",Color.FromRgb(135,221,191),Color.FromRgb(64,126,107),Color.FromRgb(29,60,54),Color.FromRgb(184,246,224)),
        new("Moonstone",Color.FromRgb(163,202,255),Color.FromRgb(82,104,144),Color.FromRgb(38,49,69),Color.FromRgb(207,227,255))
    ];

    internal static AccentColors Palette(string? name) => Accents.FirstOrDefault(a=>a.Name==name) ?? Accents[0];
    private AccentColors SelectedAccent => Palette(AccentPicker.SelectedItem as string);

    private static void ApplyAccent(ResourceDictionary resources,AccentColors accent)
    {
        resources["WaymarkAccent"]=accent.Bright;
        resources["WaymarkAccentDim"]=accent.Dim;
        resources["WaymarkActive"]=accent.Active;
        resources["WaymarkHighlight"]=accent.Highlight;
    }

    private void UpdateDisplayPreview()
    {
        var accent=SelectedAccent;
        bool contrast=Contrast.IsChecked==true;
        DisplaySample.Background=new SolidColorBrush(contrast ? Color.FromRgb(5,5,5) : Color.FromRgb(21,21,20));
        DisplaySample.BorderBrush=new SolidColorBrush(contrast ? accent.Bright : accent.Dim);
        DisplaySample.Opacity=OpacityPicker.Value/100d;
        SampleTitle.Foreground=SampleAction.BorderBrush=SampleAction.Background=new SolidColorBrush(accent.Bright);
        SampleRoll.Foreground=new SolidColorBrush(contrast ? Colors.White : Color.FromRgb(240,236,229));
        SampleAction.Padding=Compact.IsChecked==true ? new Thickness(10,4,10,4) : new Thickness(16,7,16,7);
    }
}
