using Poe2BuildSync.Models;
using Poe2BuildSync.Services;
using System.Windows;
using System.Windows.Input;

namespace Poe2BuildSync;

public partial class WelcomeTour : System.Windows.Controls.UserControl
{
    internal Func<OverlayAction,string> Shortcut { get; set; } = action=>OverlayShortcut.Defaults[action];
    private static readonly (string Title, string Text, OverlayAction Action, string Hint)[] Steps =
    [
        ("Welcome to Waymark 2.0",
         "PoE2 Build Sync is now Waymark. Your saved builds and characters stay with you. Run PoE2 in Windowed or Windowed Fullscreen to use the overlay.",
         OverlayAction.Launcher, "Open Tools in game. Choose Replay tour on any tool for a walkthrough."),
        ("Inspect a drop",
         "Hover over an item in PoE2. Inspect shows its rolls, tiers and open slots. Choose Price Check for similar listings or Profit to explore upgrades.",
         OverlayAction.Inspect, "Inspect the item under your pointer. Pin it to compare the next roll."),
        ("Try a craft",
         "Start with an example or paste your item. Compare Conservative and Gamble, choose a currency and simulate a roll. Your item stays unchanged.",
         OverlayAction.Crafting, "Open Crafting. After crafting in PoE2, use Paste upgrade to check the next step."),
        ("Compare your gear",
         "In Build Sync, add a Mobalytics guide. Choose a variant in Compare, then hover over a drop in PoE2 to see how it fits.",
         OverlayAction.Analyze, "Compare the item with your build. Choose Save as equipped to update your character’s Gear.")
    ];

    private int _step;
    public event EventHandler? Dismissed;
    public event Action<int>? SizeChosen;
    internal event Action? SkipAll;
    private void SkipAll_Click(object sender, RoutedEventArgs e)
    {
        SkipAll?.Invoke();
        Dismiss_Click(sender, e);
    }

    public WelcomeTour()
    {
        InitializeComponent();
        SizeChoice.ItemsSource = AppSettings.InterfaceSizes.Select(n => $"{n}%").ToArray();
    }

    internal void Start(int size)
    {
        SizeChoice.SelectedItem = $"{size}%";
        Visibility = Visibility.Visible;
        ShowStep(0);
    }

    private void ShowStep(int index)
    {
        _step = index;
        var step = Steps[index];
        Progress.Text = $"QUICK START    /    {index + 1} of {Steps.Length}";
        Heading.Text = step.Title;
        Body.Text = step.Text;
        Keycap.Text = Shortcut(step.Action);
        Hint.Text = step.Hint;
        Back.Visibility = index == 0 ? Visibility.Hidden : Visibility.Visible;
        Next.Content = index == Steps.Length - 1 ? "Finish" : "Next";
        Next.Focus();
    }

    private void SizeChoice_Changed(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (SizeChoice.SelectedIndex < 0) return;
        var size = AppSettings.InterfaceSizes[SizeChoice.SelectedIndex];
        Card.LayoutTransform = new System.Windows.Media.ScaleTransform(size / 100d, size / 100d);
        SizeChosen?.Invoke(size);
    }

    private void Next_Click(object sender, RoutedEventArgs e)
    {
        if (_step == Steps.Length - 1) Dismiss_Click(sender, e);
        else ShowStep(_step + 1);
    }

    private void Back_Click(object sender, RoutedEventArgs e)
    {
        if (_step > 0) ShowStep(_step - 1);
    }

    private void Tour_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != Key.Escape || SizeChoice.IsDropDownOpen) return;
        e.Handled = true;
        Dismiss_Click(sender, e);
    }

    private void Dismiss_Click(object sender, RoutedEventArgs e)
    {
        Visibility = Visibility.Collapsed;
        Dismissed?.Invoke(this, EventArgs.Empty);
    }
}
