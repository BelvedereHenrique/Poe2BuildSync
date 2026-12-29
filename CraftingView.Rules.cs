using Poe2BuildSync.Crafting;
using System.Net.Http;
using System.Security.Cryptography;
using System.Windows;

namespace Poe2BuildSync;

public partial class CraftingView
{
    private string? _ruleError;
    private string? ActiveRuleError => _catalog.Slot == ArmourSlot.Boots ? _ruleError : null;
    private byte[]? _pendingBundle;
    private int _ruleRequest;
    private static readonly HttpClient RuleClient = new()
    {
        MaxResponseContentBufferSize = SignedRules.Limit, Timeout = TimeSpan.FromSeconds(20)
    };

    internal static bool RuleFailure(Exception ex) => IsStorageError(ex) ||
        ex is InvalidDataException or CryptographicException or FormatException or HttpRequestException or OperationCanceledException;

    private void RuleLabel(CraftProject? project)
    {
        var changed = project != null && project.Target.Version != _catalog.Version;
        Coverage.Text = ActiveRuleError != null ? "Cannot verify active rules. Open Rules to recover." :
            changed ? "Rules changed. Open Rules to revalidate this project." :
            $"{_catalog.Slot.Name()} · RePoE {_catalog.Version} · Live patch unverified · Partial coverage";
        BundleHint.Visibility = BundleActions.Visibility = When(_catalog.Slot == ArmourSlot.Boots);
        Revalidate.Visibility = changed && ActiveRuleError == null ? Visibility.Visible : Visibility.Collapsed;
    }

    private static string Describe(BootCatalog catalog)
    {
        if (catalog.Changes is not { } c) return $"Offline baseline · RePoE {catalog.Version} · standard {catalog.Slot.Name()}";
        return $"RePoE {catalog.Version} · {c.Reviewed:yyyy-MM-dd}\n{c.Note}\n" +
            string.Join("\n", c.MinimumLevels.Select(p=>$"{p.Key} · minimum level {p.Value}")
                .Concat(c.Disabled.Select(n=>"Disabled · " + n))) + $"\n{c.Evidence}";
    }

    private void Rules_Click(object sender,RoutedEventArgs e)
    {
        _prepared = null;
        Ready.IsChecked = false;
        Instruction.Text = "";
        RuleSummary.Text = ActiveRuleError ?? Describe(_catalog);
        if (_catalog.Slot != ArmourSlot.Boots)
            RuleSummary.Text += "\nStandard defence bases. Replacements can destroy rolls. Forgemark results are permanent. Exclusive Abyss choices have unknown odds.";
        RuleStatus.Text = _project == null ? "" : $"Project · {_project.Name} · {_project.Target.Version}";
        ProjectContent.IsEnabled = false;
        RulesPanel.Visibility = Visibility.Visible;
        if (_catalog.Slot == ArmourSlot.Boots) CheckRules.Focus();
    }

    private void CloseRulePanel()
    {
        _ruleRequest++;
        _pendingBundle = null;
        ApplyRules.Visibility = RulesPanel.Visibility = Visibility.Collapsed;
        ProjectContent.IsEnabled = true;
        CheckRules.IsEnabled = true;
    }

    private void CloseRules_Click(object sender,RoutedEventArgs e) => CloseRulePanel();

    private void StageRules(byte[] bytes)
    {
        var candidate = SignedRules.Verify(bytes);
        _pendingBundle = bytes;
        RuleStatus.Text = "Verified update · " + Describe(candidate);
        ApplyRules.Visibility = Visibility.Visible;
    }

    private async void DownloadRules_Click(object sender,RoutedEventArgs e)
    {
        var request = ++_ruleRequest;
        _pendingBundle = null;
        ApplyRules.Visibility = Visibility.Collapsed;
        CheckRules.IsEnabled = false;
        RuleStatus.Text = "Checking the latest release…";
        try
        {
            using var response = await RuleClient.GetAsync("https://github.com/BelvedereHenrique/Poe2BuildSync/releases/latest/download/boots.rules.json");
            if (request != _ruleRequest) return;
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                RuleStatus.Text = "No rule bundle published on the latest release.";
                return;
            }
            response.EnsureSuccessStatusCode();
            var bytes = await response.Content.ReadAsByteArrayAsync();
            if (request == _ruleRequest) StageRules(bytes);
        }
        catch (Exception ex) when (RuleFailure(ex)) { if (request == _ruleRequest) RuleStatus.Text = ex.Message; }
        finally { if (request == _ruleRequest) CheckRules.IsEnabled = true; }
    }

    private void ImportRules_Click(object sender,RoutedEventArgs e)
    {
        ++_ruleRequest;
        CheckRules.IsEnabled = true;
        _pendingBundle = null;
        ApplyRules.Visibility = Visibility.Collapsed;
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter="Signed rule bundle|*.rules.json" };
        if (dialog.ShowDialog() != true) return;
        try
        {
            using var file = File.OpenRead(dialog.FileName);
            if (file.Length > SignedRules.Limit) throw new InvalidDataException("Rule bundle too large.");
            var bytes = new byte[file.Length];
            file.ReadExactly(bytes);
            StageRules(bytes);
        }
        catch (Exception ex) when (RuleFailure(ex)) { RuleStatus.Text = ex.Message; }
    }

    private void ApplyRules_Click(object sender,RoutedEventArgs e)
    {
        if (_pendingBundle != null) SwitchBundle(_pendingBundle);
    }

    private void RollbackRules_Click(object sender,RoutedEventArgs e) => SwitchBundle(null);

    private void SwitchBundle(byte[]? bundle)
    {
        try
        {
            _boots = _store.SwitchRules(bundle,_ruleError != null ? _store.ActiveRevision() : _catalog.Changes?.Revision ?? 0);
            _ruleError = null;
            CloseRulePanel();
            ReloadProjects();
            Rules_Click(this,new RoutedEventArgs());
        }
        catch (Exception ex) when (RuleFailure(ex)) { RuleStatus.Text = ex.Message; }
    }

    private void Revalidate_Click(object sender,RoutedEventArgs e)
    {
        if (_project == null || ActiveRuleError != null) return;
        var revised = _project with
        {
            Target = _project.Target with { Version = _catalog.Version },
            Details = _project.Details with { Strategy = null, AllowRemoval = false, LastOutcome = null }
        };
        var plan = new RoutePlanner(_catalog).Plan(revised);
        if (!Save(revised)) { RuleStatus.Text = Message.Text; return; }
        CloseRulePanel();
        Message.Text = plan.Status;
    }
}
