using System.Windows;
using System.Text.Json;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Poe2BuildSync.Models;
using Poe2BuildSync.Services;
using Brush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using Image = System.Windows.Controls.Image;
using UserControl = System.Windows.Controls.UserControl;

namespace Poe2BuildSync;

public partial class GearDashboardView : UserControl
{
    private static readonly ItemIconService Icons = new();
    private static readonly Brush Green = FrozenBrush(0x68, 0xDB, 0xAC);
    private static readonly Brush Yellow = FrozenBrush(0xFF, 0xD3, 0x63);
    private static readonly Brush Red = FrozenBrush(0xFF, 0x81, 0x8A);
    private static readonly Brush Grey = FrozenBrush(0xAA, 0xAE, 0xBF);
    private IReadOnlyDictionary<string, SavedItem> _saved = new Dictionary<string, SavedItem>();
    private CancellationTokenSource? _artwork;
    private string? _selectedSlot;
    private bool _updating;
    private bool _renamingProfile;
    private Guid? _profileId;
    private (Guid? Build, string? Variant) _activeVariant;
    private string? _gearError;
    internal event Action<Guid>? ProfileSelected;
    internal event Action<string, bool>? ProfileSaved;
    internal event Action<Guid, string>? VariantSelected;
    internal event Action<Crafting.GuideSnapshot>? CraftRequested;

    private void Craft_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: Card card } && Builds.SelectedItem is BuildRegistration build &&
            Variants.SelectedItem is BuildVariant variant && variant.ReferenceGear.Contains(card.Item))
            CraftRequested?.Invoke(Crafting.GuideSnapshot.From(build, variant, card.Item, Sets.SelectedIndex + 1));
    }

    private static readonly (string Slot, int Column, int Row, int Height)[] Layout =
    [
        ("Weapon", 0, 0, 3), ("Helm", 2, 0, 1), ("Offhand", 4, 0, 3), ("Amulet", 3, 1, 1),
        ("Ring1", 1, 2, 1), ("Ring2", 3, 2, 1), ("BodyArmour", 2, 1, 2),
        ("Gloves", 1, 3, 1), ("Belt", 2, 3, 1), ("Boots", 3, 3, 1)
    ];

    private sealed record Row(string Attribute, string Actual, string Target, Brush Color, string Detail,
        bool Informational);
    private sealed class Card(GuideEquipment guide, SavedItem? saved)
    {
        public GuideEquipment Item { get; } = guide;
        public Visibility CraftVisibility { get; } = Poe2BuildSync.Crafting.Armour.GuideSlot(guide.Slot) != null ? Visibility.Visible : Visibility.Collapsed;
        public string Slot { get; } = EquippedGear.Label(guide.Slot);
        public string Guide { get; } = guide.Name;
        public string Equipped { get; } = saved is null ? "Your item · Uninspected" : $"Your item · {saved.Item.Name}";
        public ImageSource? Image { get; set; }
        public Row[] Rows { get; } = ItemAnalysis.CompareSlot(saved?.Item, guide).Select(priority =>
        {
            var (mark, color) = priority.Informational ? ("", Grey) : saved is null ? ("○ ", Grey)
                : !priority.IsMatch ? ("× ", Red) : priority.Below ? ("↓ ", Yellow) : ("✓ ", Green);
            return new Row(mark + (priority.Attribute ?? priority.Label),
                saved is null || !priority.IsMatch ? "—" : priority.Actual ?? priority.Evidence,
                priority.Target ?? (priority.IsMatch || !priority.Informational ? "Yes" : "—"),
                color, saved is null ? priority.Label : $"{priority.Label} · {priority.Evidence}",
                priority.Informational);
        }).ToArray();
    }

    public GearDashboardView()
    {
        InitializeComponent();
        Sets.ItemsSource = new[] { "Set 1", "Set 2" };
        Sets.SelectedIndex = 0;
        IsVisibleChanged += (_, _) => Render();
    }

    internal void Update(IEnumerable<BuildRegistration> builds, AppSettings settings, EquippedGear equipment)
    {
        _gearError = null;
        try { _saved = equipment.Read(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _saved = new Dictionary<string, SavedItem>();
            _gearError = "Could not read the saved equipment for this character.";
        }
        var profile = settings.Profiles.First(p => p.Id == settings.ActiveProfileId);
        var switched = _profileId != profile.Id;
        var buildId = (switched ? null : (Builds.SelectedItem as BuildRegistration)?.Id) ?? profile.BuildId;
        var variantId = (switched ? null : (Variants.SelectedItem as BuildVariant)?.Id) ?? profile.VariantId;
        _profileId = profile.Id;
        _activeVariant = (profile.BuildId, profile.VariantId);
        var choices = builds.Where(build => build.Variants.Count > 0).ToArray();
        _updating = true;
        try
        {
            Profiles.ItemsSource = settings.Profiles.ToArray();
            Profiles.SelectedItem = profile;
            if (switched)
            {
                CloseProfileEditor();
                Sets.SelectedIndex = 0;
                _selectedSlot = null;
            }
            Builds.ItemsSource = choices;
            Builds.SelectedItem = choices.FirstOrDefault(b => b.Id == buildId) ?? choices.FirstOrDefault();
            SetVariants(variantId);
        }
        finally { _updating = false; }
        Render();
    }

    private void Profile_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_updating || Profiles.SelectedItem is not CharacterProfile profile || profile.Id == _profileId) return;
        ProfileSelected?.Invoke(profile.Id);
    }

    private void NewProfile_Click(object sender, RoutedEventArgs e) => EditProfile(rename: false);
    private void RenameProfile_Click(object sender, RoutedEventArgs e) => EditProfile(rename: true);

    private void EditProfile(bool rename)
    {
        if (Profiles.SelectedItem is not CharacterProfile profile) return;
        _renamingProfile = rename;
        ProfileStatus.Text = "";
        ProfileName.Text = rename ? profile.Name : "";
        ProfileEditor.Visibility = Visibility.Visible;
        ProfileName.Focus();
        ProfileName.SelectAll();
    }

    private void SaveProfile_Click(object sender, RoutedEventArgs e) =>
        ProfileSaved?.Invoke(ProfileName.Text, _renamingProfile);

    private void CancelProfile_Click(object sender, RoutedEventArgs e) => CloseProfileEditor();

    internal void CloseProfileEditor()
    {
        ProfileEditor.Visibility = Visibility.Collapsed;
        ProfileStatus.Text = "";
    }

    internal void ShowProfileStatus(string message) => ProfileStatus.Text = message;

    private void UseVariant_Click(object sender, RoutedEventArgs e)
    {
        if (Builds.SelectedItem is BuildRegistration build && Variants.SelectedItem is BuildVariant variant)
            VariantSelected?.Invoke(build.Id, variant.Id);
    }

    private void SetVariants(string? variantId)
    {
        var variants = (Builds.SelectedItem as BuildRegistration)?.Variants ?? [];
        Variants.ItemsSource = variants;
        Variants.SelectedItem = variants.FirstOrDefault(v => v.Id == variantId) ?? variants.FirstOrDefault();
    }

    private void Build_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_updating) return;
        SetVariants(null);
    }

    private void View_Changed(object sender, RoutedEventArgs e) => Render();

    private void Render()
    {
        if (_updating || GearScroll is null) return;
        _artwork?.Cancel();
        _artwork?.Dispose();
        _artwork = null;
        if (!IsVisible) return;

        var isActive = Builds.SelectedItem is BuildRegistration build &&
            Variants.SelectedItem is BuildVariant variant && _activeVariant == (build.Id, variant.Id);
        UseVariant.IsEnabled = Variants.SelectedItem is BuildVariant && !isActive;
        UseVariant.Content = isActive ? "Active in item overlay" : "Use in item overlay";
        var set = Sets.SelectedIndex + 1;
        var gear = (Variants.SelectedItem as BuildVariant)?.ReferenceGear
            .Where(item => !item.WeaponSet.HasValue || item.WeaponSet == set).ToArray() ?? [];
        var all = All.IsChecked == true;
        Status.Text = _gearError ??
            (gear.Length > 0 ? "" : "No gear for this selection. Choose another variant or resync the guide.");
        InspectorPanel.Visibility = gear.Length > 0 && !all ? Visibility.Visible : Visibility.Collapsed;
        Cards.Visibility = gear.Length > 0 && all ? Visibility.Visible : Visibility.Collapsed;
        Board.Children.Clear();
        Board.RowDefinitions.Clear();
        Board.ColumnDefinitions.Clear();
        SelectedCard.Content = null;
        Cards.ItemsSource = null;
        if (gear.Length == 0) return;

        var cards = gear.ToDictionary(item => item.Slot, item => new Card(item, _saved.GetValueOrDefault(item.Slot)));
        var images = new Dictionary<string, Image>();
        if (all) Cards.ItemsSource = cards.Values;
        else
        {
            for (var i = 0; i < 5; i++) Board.ColumnDefinitions.Add(new ColumnDefinition());
            for (var i = 0; i < 4; i++)
                Board.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto, MinHeight = 76 });
            var buttons = new Dictionary<string, Button>();
            void Select(string slot)
            {
                _selectedSlot = slot;
                SelectedCard.Content = null;
                SelectedCard.Content = cards[slot];
                foreach (var (key, button) in buttons)
                    button.BorderBrush = (Brush)FindResource(key == slot ? "GoldBrush" : "GoldDimBrush");
            }
            foreach (var (slot, column, row, height) in Layout)
            {
                var key = slot.EndsWith('1') || slot.EndsWith('2') ? slot
                    : slot + (slot is "Weapon" or "Offhand" ? set : 1);
                var card = cards.GetValueOrDefault(key);
                var image = new Image { Height = height == 3 ? 140 : 32 };
                var label = new TextBlock { Text = EquippedGear.Label(key), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
                var content = new StackPanel();
                content.Children.Add(image);
                if (card is not null)
                {
                    var dots = new WrapPanel { HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                        Margin = new Thickness(0, 3, 0, 2) };
                    foreach (var attribute in card.Rows.Where(row => !row.Informational))
                    {
                        dots.Children.Add(new Ellipse { Width = 6, Height = 6, Fill = attribute.Color,
                            Margin = new Thickness(1.5, 1, 1.5, 1) });
                    }
                    if (dots.Children.Count > 0) content.Children.Add(dots);
                }
                content.Children.Add(label);
                var button = new Button { Content = content, IsEnabled = card is not null, ToolTip = card?.Guide,
                    Margin = new Thickness(2), Padding = new Thickness(2), Style = (Style)FindResource("RichContentButton") };
                System.Windows.Automation.AutomationProperties.SetName(button, label.Text);
                Grid.SetColumn(button, column);
                Grid.SetRow(button, row);
                Grid.SetRowSpan(button, height);
                Board.Children.Add(button);
                if (card is null) continue;
                buttons[key] = button;
                images[key] = image;
                button.Click += (_, _) => Select(key);
            }
            var selected = _selectedSlot is { } current && cards.ContainsKey(current) ? current : gear[0].Slot;
            Select(selected);
        }
        _artwork = new CancellationTokenSource();
        _ = LoadArtworkAsync(gear, cards, images, _artwork.Token);
    }

    private async Task LoadArtworkAsync(IEnumerable<GuideEquipment> gear, Dictionary<string, Card> cards,
        Dictionary<string, Image> images, CancellationToken token)
    {
        try
        {
            await Task.WhenAll(gear.Select(async item =>
            {
                var image = await Icons.GetAsync(item.IsUnique ? null : item.Name, item.IsUnique ? item.Name : null, token);
                cards[item.Slot].Image = image;
                if (images.TryGetValue(item.Slot, out var slot)) slot.Source = image;
            }));
            token.ThrowIfCancellationRequested();
            if (Cards.ItemsSource is not null) Cards.Items.Refresh();
            if (SelectedCard.Content is { } selected)
            {
                SelectedCard.Content = null;
                SelectedCard.Content = selected;
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    private static Brush FrozenBrush(byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromRgb(red, green, blue));
        brush.Freeze();
        return brush;
    }
}
