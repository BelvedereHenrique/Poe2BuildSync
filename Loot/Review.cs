namespace Poe2BuildSync.Loot;

internal sealed class LootPreferences
{
    internal static LootPreferences Local { get; }=Load();
    public string Tab {get;set;}="Currency";
    public string Unit {get;set;}="Exalted Orb";
    public bool Controller {get;set;}
    public List<Alignment> Alignments {get;set;}=[];
    public List<Correction> Rules {get;set;}=[];
    internal string Layout=>Controller ? "en/controller/1" : "en/keyboard/1";

    private static LootPreferences Load()
    {
        try
        {
            var value=LootFiles.Read<LootPreferences>("preferences");
            if (value is {Tab:not null, Rules:not null, Alignments:not null} &&
                (LootPack.Data.Tabs.ContainsKey(value.Tab) || value.Tab=="Gems") && Crafting.ExchangeHour.Units.Contains(value.Unit))
            {
                value.Alignments.RemoveAll(a=>a?.Grid?.Tab==null || a.Sample==null);
                value.Rules.RemoveAll(r=>r?.Input==null || r.Replacement==null || r.Version!=1 ||
                    (r.Kind=="item" ? !LootPack.Data.Market.ContainsKey(r.Replacement) :
                     r.Kind!="count" || Rewards.Quantity(r.Replacement)==null));
                return value;
            }
        }
        catch (Exception ex) when (LootFiles.Invalid(ex)) { }
        return new();
    }
}

// One review owns its own corrections and undo state. No crops go to disk.
internal sealed class RewardReview(LootPreferences preferences)
{
    internal Reward[] Rows {get;private set;}=[];
    internal string Layout {get;private set;}="";
    internal int UndoIndex {get;private set;}=-1;
    private readonly Dictionary<int,Reward> _once=[];
    private (List<Correction> Old,List<Correction> New,Reward? Once)? _undo;
    internal void Read(Reading[] input)
    {
        _once.Clear();
        Layout=preferences.Layout;
        UndoIndex=-1;
        _undo=null;
        Rows=input.Select(r=>Rewards.Parse(r,Layout,preferences.Rules)).ToArray();
    }
    internal void Reapply()
    {
        for(int i=0;i<Rows.Length;i++)
            Rows[i]=_once.GetValueOrDefault(i) ?? Rewards.Parse(Rows[i].Source,Layout,preferences.Rules);
    }
    internal void Edit(int index,Reward corrected,bool save)
    {
        var old=preferences.Rules;
        var once=_once.GetValueOrDefault(index);
        if(save)
        {
            var original=Rewards.Parse(Rows[index].Source,Layout,old);
            preferences.Rules=Rewards.Replace(old,Layout,original,corrected);
            _once.Remove(index);
        }
        else _once[index]=corrected with {Changed=true};
        _undo=(old,preferences.Rules,once);
        UndoIndex=index;
        Reapply();
    }
    internal bool Undo()
    {
        if (_undo is not {} state || preferences.Rules!=state.New) return false;
        preferences.Rules=state.Old;
        if (state.Once!=null) _once[UndoIndex]=state.Once;
        else _once.Remove(UndoIndex);
        UndoIndex=-1;
        _undo=null;
        Reapply();
        return true;
    }
}
