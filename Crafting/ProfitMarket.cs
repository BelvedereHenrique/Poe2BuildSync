using System.Globalization;
using System.Text.Json;

namespace Poe2BuildSync.Crafting;

internal sealed record SaleSample(MarketCheck Check,decimal[] Prices)
{
    internal decimal? Estimate => Prices.Length<3 ? null :
        (Prices[(Prices.Length-1)/2]+Prices[Prices.Length/2])/2;
}

// Both sides use exactly the same base, level bounds and retained stats.
// Only the finished item's rarity and new stat differ. Cross-currency prices
// and all material costs use a single exchange snapshot.
internal sealed record ProfitMarket(ItemSnapshot Item,string Base,int MinimumLevel,int MaximumLevel,
    PriceFilter[] Retained, SaleFamily? Target,int Minimum)
{
    internal PriceFilter[] Filters(bool finished)
    {
        if (string.IsNullOrWhiteSpace(Base) || MinimumLevel is <1 or >100 ||
            MaximumLevel<MinimumLevel || MaximumLevel>100)
            throw new ArgumentException("Choose a known base and an item level range from 1 to 100.");
        var market=Item.Item.Filters;
        var rarity=finished ? "rare" : Item.Rarity.ToLowerInvariant();
        List<PriceFilter> selected=[
            new(Base,"identity","type",Base),
            new(rarity,"type_filters","rarity",new PriceOption(rarity)),
            new("Item level","type_filters","ilvl",new PriceRange(MinimumLevel,MaximumLevel))];
        selected.AddRange(market.Where(f=>f.Group=="identity" && f.Field=="name" ||
            f.Group=="misc_filters" && (f.Field is "corrupted" or "identified" ||
                f.Value is PriceOption { Option:"true" })));
        selected.AddRange(Retained);
        if (finished && Target!=null)
        {
            var text=Target.Text.Replace("#",Minimum.ToString(CultureInfo.InvariantCulture));
            var shape=TradeMarket.Normalize(text);
            var category=market.FirstOrDefault(f=>f.TradeCategory!=null)?.TradeCategory;
            if (category==null && market.FirstOrDefault(f=>f.Field=="category")?.Value is {} value)
                category=JsonSerializer.SerializeToElement(value).GetProperty("option").GetString();
            if (Retained.Any(f=>f.Field==shape))
                throw new NotSupportedException("Trade combines those stats. Choose another target or clear the overlapping filter.");
            selected.Add(new PriceFilter(text,"stat:explicit",shape,new PriceRange(Minimum))
            {
                TradeCategory=category,Numeric=true,RolledText=text,AffixSide=Target.Side,Source="Explicit",
                KnownTradeId=VerifiedTradeStats.EquipmentSpiritId("explicit",shape,category),
                Scope=PriceItem.ScopeFor(shape,category,Item.Raw.Split("Item Level:",2)[0].Split('\n'))
            });
        }
        return selected.ToArray();
    }

    internal SaleSample Summarize(MarketCheck check,bool finished,ExchangeHour? rates,int count)
    {
        if (count is <3 or >10) throw new ArgumentOutOfRangeException(nameof(count));
        var rarity=finished ? "Rare" : Item.Rarity;
        string Kind(MarketListing l) => l.Rarity ?? (l.FrameType switch
            { 0=>"Normal", 1=>"Magic", 2=>"Rare", 3=>"Unique", _=>"" });
        var prices=check.Listings.Where(l=>l.Quantity==1 && l.Amount>0 && !string.IsNullOrWhiteSpace(l.Seller) &&
                l.Level>=MinimumLevel && l.Level<=MaximumLevel && Kind(l).Equals(rarity,StringComparison.OrdinalIgnoreCase) &&
                string.Equals(l.BaseType ?? l.Base,Base,StringComparison.OrdinalIgnoreCase) &&
                (Item.Item.UniqueName==null || l.Name==Item.Item.UniqueName))
            .Select(l=>(l.Seller,Amount:l.Amount*Quote.Rate(rates?.Current==true ? rates : null,
                check.League,l.CurrencyName,"Exalted Orb")))
            .Where(x=>x.Amount>0).GroupBy(x=>x.Seller,StringComparer.OrdinalIgnoreCase)
            .Select(g=>g.Min(x=>x.Amount!.Value)).Order().Take(count).ToArray();
        return new(check,prices);
    }
}
