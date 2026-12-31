using System.Windows;
using Poe2BuildSync.Crafting;

namespace Poe2BuildSync;

public partial class ProfitView
{
    private (ItemSnapshot Item,SaleBase Basis)? _update;
    private decimal _confirmedSpend;

    private bool ReviewUpgrade(ItemSnapshot next,SaleBase basis,bool expectUpgrade)
    {
        if (_item==null || _tree==null || _base==null || _sample) return false;
        bool same=next.ItemClass==_item.ItemClass && next.Level==_item.Level && _base.Name==basis.Name &&
            basis.Name.Length>0 && next.Rarity!="Unique";
        if (!same && expectUpgrade)
            throw new ArgumentException("Different base or item level. Use New item to start another craft.");
        if (!same) return false;
        if (_item.Raw==next.Raw)
        {
            if (expectUpgrade) throw new ArgumentException("No change detected. Copy the upgraded item with Ctrl+Alt+C.");
            return false;
        }
        var changes=ItemSnapshot.Changes(_item,next);
        _update=(next,basis);
        ReviewTitle.Text=$"Continue {_item.Name} with this copy?   ·   {next.Name}   ·   iLvl {next.Level}";
        Changes.Text=changes.Length>0 ? string.Join("   ·   ",changes) : "Same base and level. Check the item before continuing.";
        var estimate=_tree.Cursor<0 ? (SelectedPlan ?? _forecast?.Best)?.FirstCost : null;
        RealCost.Text=estimate is {} amount ? Format(amount) : "";
        Review.Visibility=Visibility.Visible;
        Status.Text="Confirm the actual step cost. Your previous draft stays available.";
        return true;
    }

    private void CloseReview()
    {
        _update=null;
        Review.Visibility=Visibility.Collapsed;
    }

    private void KeepItem_Click(object sender,RoutedEventArgs e)
    {
        CloseReview();
        RefreshControls();
        Status.Text="Kept the current item.";
    }

    private async void ConfirmUpgrade_Click(object sender,RoutedEventArgs e)=>await AcceptUpgrade(true);
    private async void Separate_Click(object sender,RoutedEventArgs e)=>await AcceptUpgrade(false);

    internal Task AcceptUpgrade(bool continuing)=>Run(async token=>
    {
        if (_update is not {} update) return;
        ForgeDraft? next=null;
        bool wider=continuing && MoreResearch.IsChecked==true;
        if (continuing)
        {
            var paid=Read(RealCost,"actual step cost in Ex");
            string cap=string.IsNullOrWhiteSpace(Budget.Text) ? "" :
                Format(Math.Max(0,Read(Budget,"remaining budget")-paid));
            var target=update.Basis.Pool?.Targets.FirstOrDefault(x=>x.Id==Goal?.Id && x.Tiers.Any(t=>t.Low==Minimum));
            next=new(Guid.NewGuid(),update.Item.Raw,[],-1,target?.Id,target==null ? null : Minimum,cap)
            {
                Gamble=IsGamble,AutoPick=target==null || AutoPick.IsChecked==true,
                ConfirmedSpend=_confirmedSpend+paid,RiskPercent=RiskPercent
            };
        }
        Bind(update.Item,update.Basis,false,next);
        MoreResearch.IsChecked=wider;
        if (_league.Length>0 && update.Basis.Name.Length>0) await Research(token,false);
    });
}
