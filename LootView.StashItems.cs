using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using Poe2BuildSync.Crafting;
using Poe2BuildSync.Loot;
using Point=System.Drawing.Point;
using Clipboard=System.Windows.Clipboard;

namespace Poe2BuildSync;

public partial class LootView
{
    private string _priceKey="Ctrl+D";
    private CancellationTokenSource? _checking;
    private readonly List<StashQuote> _checks=[];
    internal bool IsGems=>!_rewards && _grid.Tab=="Gems";
    internal IReadOnlyList<StashQuote> Checks=>_checks;
    internal GemHit[] VisibleGems { get; private set; }=[];
    internal bool LookingUp=>_checking!=null;

    private void SelectLayout()
    {
        Layouts.SelectedItem=StashTabs.Name(_grid.Tab);
        if(StashTabs.Augments.Contains(_grid.Tab)) AugmentPage.SelectedItem=_grid.Tab;
    }

    private void ChangeLayout()
    {
        if(_setting || Layouts.SelectedItem is not string tab || AugmentPage.SelectedItem is not string page) return;
        ClearChecks();
        _grid=new(StashTabs.Key(tab,page));
        _confirmed=false;
        Adjustments.Visibility=Visibility.Collapsed;
        Filter.Clear();
        Scroller.ScrollToHome();
        if(_frame==null || IsGems) { _prefs.Tab=_grid.Tab; Save(); }
        Render();
    }

    private void ClearChecks(bool cancelOnly=false)
    {
        _checking?.Cancel();
        _checking=null;
        if(!cancelOnly)
        {
            _checks.Clear();
            VisibleGems=[];
        }
        Message("");
    }

    private async void PasteStashItem()
    {
        try { await CheckStashItem(Clipboard.GetText(),null); }
        catch(ExternalException) { Message("Clipboard busy. Copy the item and try again."); }
    }

    internal void StashMessage(string text)=>Message(text);

    internal async Task CheckStashItem(string? raw,Point? point,
        Func<string,PriceFilter[],CancellationToken,Task<MarketCheck>>? search=null)
    {
        if(!IsGems || _checking!=null) return;
        using var request=new CancellationTokenSource();
        _checking=request;
        try
        {
            if(StashGem.Parse(raw) is not {} item)
            {
                Message("Copy a gem in English. Include the level for skill and uncut gems.");
                return;
            }
            if(point!=null && (_frame==null || !StashQuote.InStash(point.Value,_frame.Height))) return;
            MarketCheck? trade=null;
            if(item.Filters.Length>0 && _book.Price(item.ExchangeName)==null)
            {
                if(string.IsNullOrWhiteSpace(_book.League)) { Message("Set your league in Settings before checking trade."); return; }
                if(_inMemory && search==null) { Message("No trade data in this preview."); return; }
                Message($"Checking {item.Type}…");
                Render();
                var league=_book.League;
                var token=request.Token;
                trade=search!=null ? await search(league,item.Filters,token) :
                    await TradeMarket.CheckItem(league,item.Filters,"available",null,token);
                if(_checking!=request || token.IsCancellationRequested || trade.League!=_book.League) return;
            }
            if(point is {} at)
            {
                var match=VisibleGems.FirstOrDefault(g=>Math.Abs(g.Center.X-at.X)<=_frame!.Height/45d &&
                    Math.Abs(g.Center.Y-at.Y)<=_frame.Height/45d);
                var anchor=match?.Center ?? at;
                _checks.RemoveAll(q=>q.Anchor is {} old && StashQuote.SameSpot(old,anchor,_frame!.Height));
                point=anchor;
            }
            else _checks.RemoveAll(q=>q.Anchor==null && q.Gem.Type==item.Type && q.Gem.Basis==item.Basis);
            _checks.Insert(0,new(item,point,trade));
            if(_checks.Count>100) _checks.RemoveAt(_checks.Count-1);
            Scroller.ScrollToHome();
            Message("");
            if(!_inMemory) LootFiles.Log($"stash tab=Gems source={(trade==null?"exchange":"trade")} priced={_checks[0].Value(_book).Price!=null}");
        }
        catch(OperationCanceledException) when(request.IsCancellationRequested) { }
        catch(Exception ex)
        {
            if(_checking!=request) return;
            if(!_inMemory) LootFiles.Log("stash item "+ex.GetType().Name);
            Message(ex switch
            {
                MarketDelay delay => $"Trade is busy. Try again after {delay.Retry.ToLocalTime():HH:mm:ss}.",
                TradeQueryRejected => "Trade rejected this item. Check the league or use Price Check to adjust filters.",
                _ => "Couldn’t load the asking prices. Try this item again."
            });
        }
        finally
        {
            if(_checking==request)
            {
                _checking=null;
                Render();
            }
        }
    }

    private string GemHint()
    {
        if(_frame==null) return $"Open Gems in PoE2 and press {_stashKey} to price visible uncut gems by level.";
        int priced=VisibleGems.GroupBy(g=>g.Name).Where(g=>_book.Price(g.Key)!=null).Sum(g=>g.Count());
        string found=VisibleGems.Length==0 ? "No uncut gems marked." :
            _prices!=null ? $"{VisibleGems.Length} uncut gems detected." : $"{priced} of {VisibleGems.Length} uncut gems priced.";
        return _compact ? $"{found} Reopen with {_stashKey} after scrolling. Use {_priceKey} on a cut or missed gem."
            : $"{found} Prices are per gem. Paste a cut gem to check trade.";
    }

    private void RenderChecks()
    {
        GemHeader.Text=$"Uncut gems   ·   {_book.Currency} per gem";
        Summary.Text=_compact ? _checks.Count==0 ? GemHeader.Text : "Last check" : "Checked gems";
        if(!_compact && _checks.Count==0 && VisibleGems.Length==0)
        {
            Rows.Children.Add(Note("Copy a gem in PoE2 with Ctrl+Alt+C, then choose Paste gem."));
            var hint=Note("Cut skills use the lowest asking price found at the same level. Uncut gems use the exchange table.");
            hint.Margin=new Thickness(0,10,0,0);
            Rows.Children.Add(hint);
        }
        foreach(var quote in _checks.Take(_compact ? 1 : _checks.Count))
        {
            var (price,detail)=quote.Value(_book);
            var row=new DockPanel {LastChildFill=true};
            if(quote.Trade is {} trade)
            {
                var open=ActionButton("Trade",()=>TradeMarket.Open(trade.Link));
                open.ToolTip="Open these listings on the trade site";
                open.VerticalAlignment=VerticalAlignment.Center;
                DockPanel.SetDock(open,Dock.Right);
                row.Children.Add(open);
            }
            var info=new StackPanel();
            var line=Line(quote.Gem.Type,price==null?"—":PriceBook.Short(price)+" "+_book.Currency,false);
            line.ToolTip=price==null?detail:$"{price:0.######} {_book.Currency}";
            info.Children.Add(line);
            var meta=Note(string.Join("   ·   ",new[]{quote.Gem.Basis,detail}.Where(t=>t.Length>0)));
            meta.Margin=new Thickness(10,0,6,9);
            info.Children.Add(meta);
            row.Children.Add(info);
            Rows.Children.Add(row);
        }
        if(!_compact && VisibleGems.Length>0)
        {
            Summary.Text=$"Visible gems   ·   {_book.Currency} each";
            foreach(var group in VisibleGems.OrderBy(g=>g.Center.Y).ThenBy(g=>g.Center.X).GroupBy(g=>g.Name))
            {
                var price=_book.Price(group.Key);
                var line=Line($"{group.Count()} × {group.Key}",PriceBook.Short(price),false);
                line.ToolTip=Detail(price);
                Rows.Children.Add(line);
            }
        }
        if(_compact && _checks.Count>0) Rows.Children.Add(new TextBlock{Text=GemHeader.Text,Foreground=Ink("Gold"),
            FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,2,0,6)});
        RenderGemLevels();
    }

    private void RenderGemLevels()
    {
        var highlight=_checks.FirstOrDefault()?.Gem.ExchangeName;
        var visible=VisibleGems.Select(g=>g.Name).ToHashSet();
        var host=_compact ? Rows : GemLevels;
        var table=new Grid { Background=Ink("Panel") };
        void Cell(int row,int column,string text,string ink,string? tip=null,bool marked=false)
        {
            if(table.RowDefinitions.Count<=row) table.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            var label=new TextBlock {Text=text,Foreground=Ink(ink),FontWeight=marked?FontWeights.Bold:FontWeights.Normal,
                FontSize=_compact?13:14,Padding=new Thickness(1,_compact?2:4,1,_compact?2:4),TextAlignment=TextAlignment.Center,ToolTip=tip,
                Background=Ink(marked?"NavActive":row%2==0?"Panel":"Input")};
            Grid.SetRow(label,row);
            Grid.SetColumn(label,column);
            table.Children.Add(label);
        }
        void Price(int row,int column,string family,int level)
        {
            if(StashGem.GemName(family,level) is not {} name) return;
            var amount=_book.Price(name);
            bool marked=name==highlight || highlight==null && visible.Contains(name);
            Cell(row,column,PriceBook.Short(amount),amount==null?"Muted":!_book.Fresh?"Pending":marked?"Success":"Text",
                name+" · "+Detail(amount),marked);
        }
        for(int i=0;i<6;i++) table.ColumnDefinitions.Add(new ColumnDefinition());
        Cell(0,0,"Support","Gold");
        Cell(1,0,_book.Currency,"Muted");
        for(int i=0;i<5;i++)
        {
            Cell(0,i+1,$"Lv {i+1}","Muted");
            Price(1,i+1,"Support",i+1);
        }
        host.Children.Add(table);
        table=new Grid{Margin=new Thickness(0,8,0,6)};
        for(int side=0;side<2;side++)
        {
            if(side==1) table.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(8)});
            table.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(0.65,GridUnitType.Star)});
            table.ColumnDefinitions.Add(new ColumnDefinition());
            table.ColumnDefinitions.Add(new ColumnDefinition());
            int col=side*4;
            Cell(0,col,"Lv","Muted");
            Cell(0,col+1,"Skill","Gold");
            Cell(0,col+2,"Spirit","Gold");
            for(int row=1;row<=10;row++)
            {
                int level=21-row-10*side;
                Cell(row,col,level.ToString(),"Muted");
                Price(row,col+1,"Skill",level);
                Price(row,col+2,"Spirit",level);
            }
        }
        host.Children.Add(table);
        host.Children.Add(Note("—  No exchange price. Blank levels are unavailable."));
    }
}
