using System.Windows;
using System.Windows.Controls;
using Poe2BuildSync.Loot;
using Button=System.Windows.Controls.Button;
using HorizontalAlignment=System.Windows.HorizontalAlignment;

namespace Poe2BuildSync;

public partial class LootView
{
    private Button ActionButton(string caption,Action action)
    {
        var b=new Button{Content=caption,Style=(Style)FindResource("Tool")};
        b.Click+=(_,_)=>action();
        return b;
    }

    private void RenderStacks()
    {
        TypeRows.IsEnabled=Rules.IsEnabled=!_busy;
        Rules.Content=_prefs.Rules.Count==0?"Corrections":$"Corrections ({_prefs.Rules.Count})";
        if(_busy) {Summary.Text="Reading the visible rows…";return;}
        if(Stacks.Length==0)
        {
            Summary.Text="Compare reward stacks";
            Rows.Children.Add(Note($"Open the Runic Remnant book, move away from the reward text and press {_rewardKey}. Only fully visible choices are compared."));
            var example=ActionButton("Try an example",()=>{
                _review.Read([new("3x Orb of Annulment",0,0),new("3x Perfect Orb of Augmentation",0,0),
                    new("1x Thaumaturgic Flux (Level 20)",0,0),new("2x Orb of Chance",0,0)]);
                Message("Example rewards · press "+_rewardKey+" in PoE2 to replace them.");
                Render();
            });
            example.HorizontalAlignment=HorizontalAlignment.Left;
            example.Margin=new Thickness(0,12,0,0);
            Rows.Children.Add(example);
            return;
        }
        var best=Rewards.Best(Stacks,_book);
        int priced=Stacks.Count(r=>r.Total(_book)!=null);
        Summary.Text=$"{priced} of {Stacks.Length} priced   ·   "+(best==null?"No current winner":
            (priced==Stacks.Length?"Highest stack ":"Highest known stack ")+PriceBook.Short(best)+" "+_book.Currency);
        for(int i=0;i<Stacks.Length;i++)
        {
            int index=i;
            var row=Stacks[i];
            var total=row.Total(_book);
            bool high=best!=null && total==best;
            var name=row.Name??(row.Label==""?"Unrecognized reward":row.Label);
            var border=Line($"{row.Count?.ToString()??"?"}×  {name}",PriceBook.Short(total)+" "+_book.Currency,high);
            var body=new DockPanel();
            var edit=ActionButton("Review",()=>Review(index));
            edit.VerticalAlignment=VerticalAlignment.Center;
            edit.Margin=new Thickness(12,0,0,0);
            _firstEdit??=edit;
            DockPanel.SetDock(edit,Dock.Right);
            body.Children.Add(edit);
            var stack=new StackPanel();
            var title=border.Child;
            border.Child=null;
            stack.Children.Add(title);
            var detail=Note((high?"◆ Highest   ·   ":"")+(row.Changed?"Corrected   ·   ":"")+
                (row.Problem(_book)??Detail(_book.Price(row.Name))+" each"));
            detail.Foreground=Ink(high?"Success":row.Problem(_book)!=null?"Pending":"Muted");
            detail.Margin=new Thickness(0,3,0,0);
            stack.Children.Add(detail);
            body.Children.Add(stack);
            border.Child=body;
            Rows.Children.Add(border);
        }
        if(_review.UndoIndex>=0)
        {
            var undo=ActionButton("Undo last correction",()=>{
                if(_review.Undo()) {Save();Message("");Render();}
                else Message("Corrections changed in another window. Check saved corrections.");
            });
            undo.HorizontalAlignment=HorizontalAlignment.Left;
            Rows.Children.Add(undo);
        }
    }

    private void Editor(FrameworkElement part,string title)
    {
        EditTitle.Text=title;
        EditPane.Visibility=Visibility.Visible;
        Manual.Visibility=Show(part==Manual);
        Correction.Visibility=Show(part==Correction);
        RuleList.Visibility=Show(part==RuleList);
        Results.Visibility=Visibility.Collapsed;
        MapPane.Visibility=Visibility.Collapsed;
    }
    private void CloseEditor()
    {
        EditPane.Visibility=Visibility.Collapsed;
        Evidence.Source=null;
        Original.Text="";
        RuleList.Children.Clear();
        Results.Visibility=Visibility.Visible;
        MapPane.Visibility=Show(!_rewards && !_compact);
    }

    private void Review(int index)
    {
        _edit=index;
        var row=Stacks[index];
        _setting=true;
        Evidence.Source=row.Source.Crop is {} png ? ImageFrom(png) : null;
        Original.Text=$"Read   ·   {row.Source.Raw}\nParsed   ·   {row.Token}  {row.Label}\n"+
            (row.Problem(_book)??"Total   ·   "+Detail(row.Total(_book)));
        Count.Text=row.Count?.ToString()??"";
        ItemName.Text=row.Name??row.Label;
        Remember.IsChecked=false;
        _setting=false;
        Editor(Correction,"Review reward");
        PreviewChange();
    }
    private void PreviewChange()
    {
        if(_setting || EditPane.Visibility!=Visibility.Visible || Correction.Visibility!=Visibility.Visible ||
            _edit>=Stacks.Length) return;
        var row=Stacks[_edit];
        var name=Rewards.Known(ItemName.Text);
        var count=Rewards.Quantity(Count.Text.Trim());
        Choices.Children.Clear();
        if(name==null)
        {
            foreach(var suggestion in Rewards.Suggestions(ItemName.Text))
            {
                var choice=ActionButton(suggestion,()=>ItemName.Text=suggestion);
                choice.Margin=new Thickness(0,2,4,0);
                Choices.Children.Add(choice);
            }
        }
        After.Text=count==null?"Check the stack count.":name==null?"Choose or type an exact item name.":
            $"{Detail(row.Total(_book))}   →   {Detail(count*_book.Price(name))}";
        SaveRow.IsEnabled=count!=null && name!=null;
        Remember.IsEnabled=(count==row.Count || row.Token!="") && (name==row.Name || row.Label!="") &&
            row.Source.Y!=0 && (count!=row.Count || name!=row.Name);
        if(!Remember.IsEnabled) Remember.IsChecked=false;
        Remember.ToolTip="Remember only the changed name or exact stack token for this English input layout. Manual rows are temporary.";
    }
    private void Apply()
    {
        if(_edit>=Stacks.Length || Rewards.Known(ItemName.Text) is not {} name ||
            Rewards.Quantity(Count.Text.Trim()) is not {} count) return;
        var row=Stacks[_edit];
        var corrected=row with {Count=count,Name=name};
        var remember=Remember.IsChecked==true && Remember.IsEnabled;
        _review.Edit(_edit,corrected,remember);
        Message((remember?"Saved for this layout":"Updated this row")+"   ·   "+
            Detail(row.Total(_book))+"   →   "+Detail(corrected.Total(_book)));
        if(remember) Save();
        CloseEditor();
        Render();
    }
    private void ShowRules()
    {
        Editor(RuleList,"Saved corrections");
        RuleList.Children.Clear();
        RuleList.Children.Add(Note(_prefs.Rules.Count==0?
            "No saved corrections. Review a scanned reward and choose Remember for this layout to reuse an exact fix.":
            "Only matching text in this tool and input layout is changed. Turning off a rule restores the original reading."));
        foreach(var rule in _prefs.Rules.OrderByDescending(r=>r.Created))
        {
            string? target=rule.Kind=="count"?rule.Replacement+"×":LootPack.Data.Market.GetValueOrDefault(rule.Replacement);
            RuleList.Children.Add(new TextBlock{Text=rule.Input+"   →   "+target,Margin=new Thickness(0,12,0,4),TextWrapping=TextWrapping.Wrap});
            var controls=new WrapPanel();
            controls.Children.Add(ActionButton(rule.Enabled?"Disable":"Enable",()=>UpdateRule(rule,false)));
            controls.Children.Add(ActionButton("Delete",()=>UpdateRule(rule,true)));
            controls.Children.Add(Note(rule.Layout.Contains("controller")?"Controller · EN":"Keyboard · EN"));
            RuleList.Children.Add(controls);
        }
    }
    private void UpdateRule(Correction rule,bool remove)
    {
        _prefs.Rules=_prefs.Rules.Where(r=>r!=rule).ToList();
        if(!remove) _prefs.Rules.Add(rule with {Enabled=!rule.Enabled});
        _review.Reapply();
        Message("");
        Save();
        Render();
        ShowRules();
    }

    internal void StartTour(Spotlight guide,bool reduce)
    {
        guide.Stop();
        CloseEditor();
        List<GuideStep> steps=[];
        if(_rewards)
        {
            steps.Add(new(()=>ShortcutHint,"Read the reward book",$"Show the choices in PoE2 and press {_rewardKey} once. The reader works locally. Scroll down and press again to replace the current rows."));
            steps.Add(new(()=>RewardTools,"Choose your controls","Match Keyboard or Controller to the game before reading. Enter rewards also accepts pasted stacks, one per line."));
            steps.Add(new(()=>Summary,"Compare whole stacks","The green diamond marks the highest known total, including ties. Unknown and stale prices cannot win. Rows stay in the same order as the book."));
            if(Stacks.Length>0 || _busy)
            {
                steps.Add(new(()=>_firstEdit,"Check a reading","Next opens the first row for review. Review any uncertain name, stack or level before choosing a reward.",Enter:CloseEditor));
                void First() { if(Stacks.Length>0) Review(0); }
                steps.Add(new(()=>ItemName,"Correct the name and count","Compare the text against the original crop. Pick a suggested name or type the full name including any level. The total updates before you apply.",Enter:First));
                steps.Add(new(()=>Remember,"Reuse an exact fix","Scans can remember a changed name or stack token for this layout. Leave this off for a one-time fix. Next closes this example without applying changes.",Enter:First));
            }
            steps.Add(new(()=>Rules,"Manage corrections","Disable or delete a saved correction here. Undo last correction restores the previous comparison.",Enter:CloseEditor));
        }
        else if(IsGems)
        {
            steps.Add(new(()=>_compact ? Summary : GemHeader,"Compare gem levels","Read the price of one uncut gem at its exact level. Support levels run across the top. Skill and Spirit levels run down the table. A dash means no exchange price."));
            steps.Add(new(()=>ShortcutHint,"Price visible gems",$"Press {_stashKey} with Gems open. Waymark reads the icon and numeral on each visible uncut gem. For a cut or missed gem, hover it and press {_priceKey}."));
            steps.Add(new(()=>PasteStash,"Check a copied gem","Copy a gem in English with Ctrl+Alt+C, then paste it here. Cut skills use the lowest comparable asking price at that level. Paste adds no label to the game."));
            steps.Add(new(()=>LayoutBar,"Refresh after scrolling",$"Labels stay in place until you close the overlay. Hide it with {_stashKey}, scroll or sort, then press {_stashKey} again. Clear removes all labels."));
        }
        else
        {
            steps.Add(new(()=>ShortcutHint,"Check a stash tab",$"Open a supported stash tab in PoE2 and move off any tooltip. Tap {_stashKey} to detect the layout or hold for a quick look. Reopen after changing tabs."));
            steps.Add(new(()=>LayoutBar,"Check the layout","If you see outlines, select your tab and Augments page if needed. Use Align to fit the outlines, then confirm. Gems reads visible uncut gems by level automatically."));
            steps.Add(new(()=>Summary,"Read a single unit","Each label is the price of one item, even on empty slots. The search box filters this list. A dash means no verified price."));
        }
        steps.Add(new(()=>QuoteBar,"Check the exchange hour","Choose Ex, Chaos or Div. Refresh checks the latest completed exchange hour for your league. All prices are estimates."));
        guide.Start(steps,reduce,this);
    }
}
