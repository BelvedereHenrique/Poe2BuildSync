using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Poe2BuildSync.Models;
using Poe2BuildSync.Services;
using Button = System.Windows.Controls.Button;

namespace Poe2BuildSync;

public partial class OverlayToolbar : Border
{
    private readonly Dictionary<ToolPage,(Button Button, TextBlock Label)> _tools = [];
    internal Button this[ToolPage page] => _tools[page].Button;
    internal event Action<ToolPage>? Selected;
    internal ToolPage? ActivePage { get; private set; }

    public OverlayToolbar()
    {
        InitializeComponent();
        foreach (var (page, name, icon) in ToolWheel.Tools)
        {
            var title = page switch
            {
                ToolPage.Tablets => "Tablet Analysis",
                ToolPage.Builds or ToolPage.Settings => name + " ↗",
                _ => name
            };
            var label = new TextBlock { Text = title, FontSize = 13, Margin = new Thickness(5,0,0,0),
                VerticalAlignment = VerticalAlignment.Center };
            var button = new Button { Tag = page, ToolTip = title, Content = new StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                Children =
                {
                    new TextBlock { Text = icon, FontFamily = (System.Windows.Media.FontFamily)FindResource("IconFont"),
                        FontSize = 17, VerticalAlignment = VerticalAlignment.Center },
                    label
                }
            }};
            AutomationProperties.SetAutomationId(button, "Overlay" + page);
            AutomationProperties.SetName(button, title);
            button.Click += (_,_) => Selected?.Invoke(page);
            _tools.Add(page,(button,label));
        }
        this[ToolPage.Builds].ToolTip = "Open Build Sync on desktop";
        this[ToolPage.Settings].ToolTip = "Open Settings on desktop";
    }

    internal void SetShortcuts(Func<OverlayAction,string> key)
    {
        OpenLauncher.ToolTip = $"Open tool launcher ({key(OverlayAction.Launcher)})";
        this[ToolPage.Price].ToolTip = $"Price Check ({key(OverlayAction.PriceCheck)})";
        this[ToolPage.Inspect].ToolTip = $"Inspect ({key(OverlayAction.Inspect)})";
        this[ToolPage.Trading].ToolTip = $"Trading · Merchant sidebar ({key(OverlayAction.TradePanel)})";
        this[ToolPage.Loot].ToolTip = $"Stash prices   {key(OverlayAction.Stash)}";
        this[ToolPage.Rewards].ToolTip = $"Runic Remnants   {key(OverlayAction.Rewards)}";
        this[ToolPage.Trials].ToolTip = $"Sekhemas floor   {key(OverlayAction.TrialMap)}";
        this[ToolPage.Campaign].ToolTip = $"Campaign   {key(OverlayAction.Campaign)}";
        this[ToolPage.Analysis].ToolTip = $"Compare · Hover over an item in PoE2 and press {key(OverlayAction.Analyze)}.";
        this[ToolPage.Gear].ToolTip = $"Gear dashboard ({key(OverlayAction.Gear)})";
        this[ToolPage.Crafting].ToolTip = $"Crafting ({key(OverlayAction.Crafting)})";
    }

    internal void Configure(AppSettings preferences)
    {
        // Keep the eight wheel slots first and append the remaining Inspect toolbar commands.
        var order = ToolWheel.ResolveOrder(preferences.LauncherOrder).Union(new[]
        {
            ToolPage.Home, ToolPage.Price, ToolPage.Inspect, ToolPage.Trading, ToolPage.Analysis,
            ToolPage.Gear, ToolPage.Crafting, ToolPage.Tablets, ToolPage.Builds, ToolPage.Settings
        });
        foreach (var tool in _tools.Values) NavigationBar.Children.Remove(tool.Button);
        foreach (var page in order)
        {
            var (button,label) = _tools[page];
            label.Visibility = preferences.ShowToolbarLabels ? Visibility.Visible : Visibility.Collapsed;
            NavigationBar.Children.Insert(NavigationBar.Children.IndexOf(BackToItem),button);
        }
    }

    internal void Highlight(ToolPage page)
    {
        if (ActivePage is {} previous)
        {
            this[previous].ClearValue(Button.BackgroundProperty);
            this[previous].ClearValue(Button.BorderBrushProperty);
        }
        ActivePage = page;
        this[page].SetResourceReference(Button.BackgroundProperty,"NavActiveBrush");
        this[page].SetResourceReference(Button.BorderBrushProperty,"GoldBrush");
    }

    // Only the interactive panel gets a toolbar. Keep screen-aligned labels at native resolution.
    internal void Mount(Window window, FrameworkElement view, Spotlight guide, AppSettings preferences, ToolPage page)
    {
        Configure(preferences);
        Highlight(page);
        var inset = view.Margin;
        Margin = new Thickness(inset.Left, inset.Top, inset.Right, Margin.Bottom);
        view.Margin = new Thickness(inset.Left,0,inset.Right,inset.Bottom);
        Measure(new System.Windows.Size(window.Width, double.PositiveInfinity));
        window.Height += DesiredSize.Height - inset.Top;
        DockPanel.SetDock(this, Dock.Top);
        var content = new DockPanel { Children = { this, view } };
        window.Content = new Border
        {
            BorderBrush = (System.Windows.Media.Brush)FindResource("GoldDimBrush"), BorderThickness = new Thickness(1),
            Child = new Viewbox { Child = new Grid { Width = window.Width, Height = window.Height, Children = { content, guide } } }
        };
    }
}
