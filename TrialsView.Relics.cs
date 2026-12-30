using Poe2BuildSync.Trials;
using System.Windows;
using System.Windows.Controls;
using HorizontalAlignment=System.Windows.HorizontalAlignment;
using Path=System.Windows.Shapes.Path;
using Geometry=System.Windows.Media.Geometry;

namespace Poe2BuildSync;

public partial class TrialsView
{
    private Relic? _incoming;
    private int? _ghost,_chosen;
    private readonly List<string> _filters=[];
    private string? _pendingFilter;
    private bool _both;

    internal void Receive(string? raw,int? hover)
    {
        if(Relic.Parse(raw) is not {} item)
        {
            Message("No English relic with visible modifiers found. Hover a relic and try again, or paste its item text.");
            return;
        }
        ResetSelection();
        _tab=TrialTab.Relics;
        _incoming=item;
        if(hover is {} h)
        {
            var possible=AltarBoard.Anchors(item,h);
            if(possible.Length==1) _ghost=possible[0];
            else if(AltarBoard.At(h) is {} prior && prior.Item.Base==item.Base) _ghost=prior.Cell;
        }
        Render();
    }
    private void PickCell(int cell)
    {
        DismissPrompt();
        Message("");
        var b=AltarBoard;
        if(LockCells.IsChecked==true)
        {
            if(b.At(cell)!=null){Message("Move or remove the relic before locking this cell.");return;}
            _session.SetBoard(b with {Locked=b.Locked.Contains(cell)?b.Locked.Where(x=>x!=cell).ToArray():[..b.Locked,cell]});
        }
        else if(_incoming!=null)
        {
            if(!b.Fits(new(_incoming,cell))) {Message("Choose a top-left cell where the full relic fits.");return;}
            _ghost=cell;
        }
        else _chosen=b.At(cell)?.Cell==_chosen?null:b.At(cell)?.Cell;
        Render();
    }
    private void Place(Placed placement)
    {
        var conflicts=AltarBoard.Conflicts(placement);
        void Apply()
        {
            _session.SetBoard(AltarBoard.Put(placement,true));
            ResetSelection();
            _chosen=placement.Cell;
            Render();
        }
        if(conflicts.Length==0) Apply();
        else Ask("Replace "+string.Join(", ",conflicts.Select(c=>c.Item.Name))+"?","Replace",Apply);
    }
    private void Toggle(string pattern)
    {
        DismissPrompt();
        _pendingFilter=null;
        if(!_filters.Remove(pattern))
        {
            if(_filters.Count==2) _pendingFilter=pattern;
            else _filters.Add(pattern);
        }
        Render();
    }
    private string Mark(Guid id,Total[] totals)=>string.Join(" + ",_filters
        .Select((f,i)=>totals.Any(t=>t.Effect.Pattern==f && t.Owners.ContainsKey(id))?(i==0?"A":"B"):"")
        .Where(m=>m!=""));

    private void DrawAltar()
    {
        var board=AltarBoard;
        var totals=board.Totals();
        _filters.RemoveAll(f=>totals.All(t=>t.Effect.Pattern!=f));
        var marked=board.Locate(_filters.ToArray(),_both);
        var selected=_chosen==null?null:board.At(_chosen.Value);
        var pending=_ghost is {} top && _incoming!=null ? new Placed(_incoming,top):null;
        int free=20-board.Locked.Length-board.Items.Sum(p=>p.Cells().Length);
        Title.Text=LockCells.IsChecked==true?"Mark unavailable spaces":_incoming!=null?"Place "+_incoming.Base+" Relic":"Relic altar";
        Caption.Text=_incoming==null?$"{board.Items.Length} {(board.Items.Length==1?"relic":"relics")}   ·   {free} uninspected {(free==1?"cell":"cells")}   ·   {board.Locked.Length} locked":
            "Select the top-left cell. Check the footprint before applying.";
        Legend.Text=_filters.Count==0?"Select a relic to inspect, move or remove it.":$"{marked.Count} matching {(marked.Count==1?"relic":"relics")}   ·   {(_both && _filters.Count==2?"Both effects":"Any selected effect")}";
        Help.Text=$"Hover a relic in PoE2 and press {_relicKey}. Each listed total counts a relic once, before caps.";
        Board.Width=750;
        Board.Height=600;
        for(int i=0;i<20;i++)
        {
            int cell=i;
            var owner=board.At(i);
            bool locked=board.Locked.Contains(i);
            bool ghost=pending?.Cells().Contains(i)==true;
            string mark=owner==null?"":Mark(owner.Item.Id,totals);
            bool match=owner!=null && _filters.Count!=0 && marked.Contains(owner.Item.Id);
            bool focus=owner!=null && selected==owner;
            string accent=ghost ? owner!=null && owner.Item.Id!=pending?.Item.Id?"Danger":"Success":
                match?mark=="B"?"Success":mark=="A"?"Pending":"Text":focus?"Gold":owner!=null?"GoldDim":"Line";
            var btn=ActionButton(locked?"Locked":"",()=>PickCell(cell));
            btn.Width=btn.Height=142;
            btn.Margin=new Thickness(0);
            btn.FontSize=22;
            btn.Foreground=Ink("Muted");
            btn.Background=Ink(ghost || match || focus?"NavActive":owner!=null?"Panel":"Input");
            btn.BorderBrush=Ink(accent);
            btn.ToolTip=owner==null?locked?"Unavailable":$"Row {i/5+1}, column {i%5+1}":owner.Item.Name+"\n"+string.Join("\n",owner.Item.Lines);
            System.Windows.Automation.AutomationProperties.SetName(btn,$"Row {i/5+1}, column {i%5+1}, "+(owner?.Item.Name??(locked?"Locked":"Empty")));
            Pin(btn,i%5*150+4,i/5*150+4);
        }
        foreach(var placed in board.Items)
        {
            var (width,height)=Relic.Sizes[placed.Item.Base];
            string mark=marked.Contains(placed.Item.Id)?Mark(placed.Item.Id,totals):"";
            bool muted=_filters.Count>0 && mark=="";
            string rim=mark switch {"A"=>"Pending","B"=>"Success","A + B"=>"Text",
                _=>selected==placed?"Gold":"GoldDim"};
            var center=new StackPanel{VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
            var icon=new Path{Data=Geometry.Parse(RelicPath(placed.Item.Base)),Stroke=Ink(mark=="B"?"Success":"Gold"),
                StrokeThickness=3,Width=58,Height=58,Stretch=System.Windows.Media.Stretch.Uniform};
            center.Children.Add(icon);
            var label=Text(placed.Item.Base+(mark==""?"":"  "+mark),"Text",20);
            label.HorizontalAlignment=HorizontalAlignment.Center;
            center.Children.Add(label);
            center.Opacity=muted?.55:1;
            Pin(new Border {Width=150*width-8,Height=150*height-8,Child=center,IsHitTestVisible=false,
                BorderThickness=new Thickness(mark!="" || selected==placed?3:1.5),BorderBrush=Ink(rim),
                Background=Ink(mark!=""?"NavActive":"Panel")},
                placed.Cell%5*150+4,placed.Cell/5*150+4);
        }
        // Show the entire proposed footprint above existing owners, even on collisions.
        if(pending!=null)
        {
            var (width,height)=Relic.Sizes[pending.Item.Base];
            var rim=Ink(board.Conflicts(pending).Length>0?"Danger":"Success");
            Pin(new Border {Width=width*150-8,Height=height*150-8,BorderThickness=new Thickness(5),
                BorderBrush=rim,IsHitTestVisible=false,Child=new Border{Background=rim,Opacity=.14}},
                pending.Cell%5*150+4,pending.Cell/5*150+4);
        }
        if(_incoming!=null)
        {
            SideTitle.Text=_incoming.Name;
            ShowRelic(_incoming);
            if(pending!=null)
            {
                var conflicts=board.Conflicts(pending);
                if(conflicts.Length>0) Side.Children.Add(Text("Overlaps "+string.Join(", ",conflicts.Select(p=>p.Item.Name)),"Danger"));
                var apply=ActionButton(conflicts.Length>0?"Review replacement":"Place relic",()=>Place(pending),true);
                Side.Children.Add(apply);
            }
            else Side.Children.Add(Text("Choose a position on the altar.","Gold"));
            Side.Children.Add(ActionButton("Cancel placement",()=>{ResetSelection();Render();}));
            return;
        }
        if(selected!=null)
        {
            SideTitle.Text=selected.Item.Name;
            ShowRelic(selected.Item);
            var controls=new WrapPanel();
            controls.Children.Add(ActionButton("Move",()=>{DismissPrompt();_incoming=selected.Item;_ghost=null;Render();}));
            controls.Children.Add(ActionButton("Remove",()=>Ask("Remove "+selected.Item.Name+"?","Remove",()=>{
                _session.SetBoard(board.Remove(selected.Item.Id));ResetSelection();Render();
            })));
            controls.Children.Add(ActionButton("All effects",()=>{_chosen=null;Render();}));
            Side.Children.Add(controls);
        }
        else SideTitle.Text="Listed effects";
        if(totals.Length==0) Side.Children.Add(Text(board.Items.Length==0?
            "Hover a relic and press "+_relicKey+", or copy it and choose Paste relic. Its shape appears on the altar before you place it.":
            "Select a relic to see modifiers that couldn’t be combined.","Muted"));
        if(_pendingFilter is {} filter)
        {
            Side.Children.Add(Text("Replace a filter with "+Relic.Effects.First(e=>e.Pattern==filter).Title+"?","Gold"));
            var replace=new WrapPanel();
            foreach(int i in new[]{0,1})
                replace.Children.Add(ActionButton(i==0?"Replace A":"Replace B",()=>{_filters[i]=filter;_pendingFilter=null;Render();}));
            replace.Children.Add(ActionButton("Cancel",()=>{_pendingFilter=null;Render();}));
            Side.Children.Add(replace);
        }
        foreach(var total in totals)
        {
            int index=_filters.IndexOf(total.Effect.Pattern);
            var body=new DockPanel{Width=Math.Max(196,SideWidth.Width.Value-70)};
            var amount=Text(total.Effect.Show(total.Value),index==1?"Success":"Gold",15);
            amount.Margin=new Thickness(7,0,0,0);
            DockPanel.SetDock(amount,Dock.Right);
            body.Children.Add(amount);
            var title=Text((index<0?"":index==0?"A   ":"B   ")+total.Effect.Title);
            title.Margin=new Thickness(0);
            body.Children.Add(title);
            var button=Rich(body,()=>Toggle(total.Effect.Pattern),total.Effect.Title,index>=0);
            button.ToolTip=string.Join("\n",board.Items.Where(p=>total.Owners.ContainsKey(p.Item.Id))
                .Select(p=>p.Item.Name+"   "+total.Effect.Show(total.Owners[p.Item.Id])));
            Side.Children.Add(button);
        }
        int unknown=board.Items.Sum(p=>p.Item.Unknown.Length);
        if(unknown>0) Side.Children.Add(Text($"{unknown} lines shown separately on their relics.","Pending",13));
        if(totals.Length>0) Side.Children.Add(Text("Select up to two bonuses to find their relics.","Muted",13));
        if(_filters.Count>0)
        {
            if(_filters.Count==2)
            {
                Tools.Children.Add(ActionButton("Any",()=>{_both=false;Render();},!_both));
                Tools.Children.Add(ActionButton("Both",()=>{_both=true;Render();},_both));
            }
            Tools.Children.Add(ActionButton("Clear filters",()=>{_filters.Clear();_pendingFilter=null;Render();}));
            foreach(string key in _filters)
            {
                string phrase=Relic.Effects.First(e=>e.Pattern==key).Phrase;
                var copy=ActionButton("Copy   “"+phrase+"”",()=>{
                    try{System.Windows.Clipboard.SetText(phrase);Message("Copied for the English relic locker. Paste into its search field.");}
                    catch(System.Runtime.InteropServices.ExternalException){Message("Clipboard busy. Try copying the phrase again.");}
                });
                copy.ToolTip="English locker search. Check partial matches against the full modifier.";
                Tools.Children.Add(copy);
            }
        }
    }

    private void ShowRelic(Relic item)
    {
        var (w,h)=Relic.Sizes[item.Base];
        Side.Children.Add(Text($"{item.Base} Relic   ·   {w} × {h}","Gold"));
        foreach(var line in item.Lines) Side.Children.Add(Text(line,item.Unknown.Contains(line)?"Pending":"Text"));
        if(item.Unknown.Length>0) Side.Children.Add(Text("Amber lines are shown individually and excluded from totals.","Muted",13));
    }
    private static string RelicPath(string kind)=>kind switch
    {
        "Coffer"=>"M4,24 L10,13 54,13 60,24 60,52 4,52 Z M4,26 H60 M26,23 V34 H38 V23 M13,27 V52 M51,27 V52",
        "Incense"=>"M3,36 L16,51 48,51 61,36 Z M16,59 H48 M26,30 C8,17 41,17 21,3 M42,30 C25,15 55,16 40,3",
        "Tapestry"=>"M4,8 H60 M11,8 V43 L32,60 53,43 V8 M32,18 L43,30 32,42 21,30 Z",
        "Seal"=>"M32,3 L56,18 56,45 32,61 8,45 8,18 Z M32,14 L45,32 32,50 19,32 Z M21,32 H43",
        "Vase"=>"M17,4 H47 L39,12 V22 C66,40 38,50 46,59 H18 C26,50 -2,40 25,22 V12 Z M21,31 H43 M20,37 H44",
        "Amphora"=>"M20,4 H44 L40,20 Q57,32 32,60 Q7,32 24,20 Z M22,13 Q0,6 18,34 M42,13 Q64,6 46,34 M22,26 H42",
        _=>"M13,14 H51 L45,23 Q61,37 40,52 L44,59 H20 L24,52 Q3,37 19,23 Z M18,8 H46 M24,3 H40 M16,32 H48 M16,39 H48"
    };
}
