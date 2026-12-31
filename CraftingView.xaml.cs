using Poe2BuildSync.Crafting;
using Poe2BuildSync.Models;
using System.Windows;
using System.Windows.Automation;

namespace Poe2BuildSync;

public partial class CraftingView : System.Windows.Controls.UserControl
{
    private readonly ProjectStore _store;
    private Guid _profile;
    private string _league = "";
    private string _shortcut = "";

    public CraftingView() : this(ProjectStore.Tablets) { }

    internal CraftingView(ProjectStore store)
    {
        _store = store;
        InitializeComponent();
        Profit.ScanRequested += () => ScanRequested?.Invoke();
    }

    internal event Action? ScanRequested;
    internal event Action<bool>? SectionChanged;
    internal ScanSession Session => new(_profile, _league, Profit.CurrentDraft, Tablets.Visibility == Visibility.Visible);

    internal void SetShortcuts(string scan, string cancel)
    {
        _shortcut = scan;
        Profit.Scan.Content = $"Scan  ·  {scan}";
        Profit.Scan.ToolTip = $"Hover over an item in PoE2 and press {scan} within 45 seconds. {cancel} cancels.";
        AutomationProperties.SetAcceleratorKey(Profit.Scan, scan);
    }

    internal void Open(CharacterProfile profile, string league = "")
    {
        _profile = profile.Id;
        _league = league;
        SelectSection(false);
    }

    internal void SelectSection(bool tablets)
    {
        bool changed = tablets != (Tablets.Visibility == Visibility.Visible);
        if (!tablets)
        {
            if (changed) Tablets.Leave();
            Profit.Configure(_profile, _league, _store, _shortcut);
        }
        if (!changed) return;
        Profit.Visibility = tablets ? Visibility.Collapsed : Visibility.Visible;
        Tablets.Visibility = tablets ? Visibility.Visible : Visibility.Collapsed;
        if (tablets) OpenTablets();
        SectionChanged?.Invoke(tablets);
    }

    private void OpenTablets()
    {
        if (_store == ProjectStore.Tablets) Tablets.Open(_league);
        else Tablets.Open(_league, _store, new TabletAnalysis(_store));
    }

    internal void UpdateTradeLeague(string? league)
    {
        league ??= "";
        if (_league == league) return;
        _league = league;
        Profit.Configure(_profile, _league, _store, _shortcut);
        if (Tablets.Visibility == Visibility.Visible) OpenTablets();
    }
}
