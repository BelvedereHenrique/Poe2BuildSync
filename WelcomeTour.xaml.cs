using Poe2BuildSync.Models;
using System.Windows;
using System.Windows.Input;

namespace Poe2BuildSync;

public partial class WelcomeTour : System.Windows.Controls.UserControl
{
    internal void SetKeys(string gear, string analyze, string craft)
    {
        Steps[0].Key = gear;
        Steps[1].Key = analyze;
        Steps[2].Key = craft;
    }
    private readonly (string Title, string Text, string Key, string Hint)[] Steps =
    [
        ("Welcome to Waymark",
         "In Build Sync, give your build a name and paste its Mobalytics link. Choose Add Build to sync it, then select your active variant in Compare.",
         "F11", "Open the gear dashboard in game. Choose a character profile to keep each character’s gear separate."),
        ("Compare an item",
         "Run PoE2 in Windowed or Windowed Fullscreen. Hover over an item and use the shortcut below to compare it with your active build.",
         "Ctrl + Shift + D", "Use Save as equipped to update your dashboard. Press Space to close the overlay when you’re done."),
        ("Plan an armour craft",
         "Choose body armour, a helmet, gloves or boots, then add exact prefixes and suffixes. Change the item level to see which bases match. Projects save automatically.",
         "F10", "Choose your goals, compare routes and scan after each roll. Check the rules before spending.")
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
        Keycap.Text = step.Key;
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

    private void Back_Click(object sender, RoutedEventArgs e) => ShowStep(_step - 1);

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
