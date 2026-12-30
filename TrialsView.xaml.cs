using Poe2BuildSync.Trials;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Brush=System.Windows.Media.Brush;
using Button=System.Windows.Controls.Button;
using HorizontalAlignment=System.Windows.HorizontalAlignment;
using UserControl=System.Windows.Controls.UserControl;
using Clipboard=System.Windows.Clipboard;

namespace Poe2BuildSync;

internal enum TrialTab { Relics, Floor, Reference }

public partial class TrialsView : UserControl
{
    private TrialSession _session=null!;
    private TrialData Data=>_session.Data;
    private Floor Map=>Data.Map;
    private Altar AltarBoard=>Data.Board;
    private TrialTab _tab;
    private string _relicKey="F2",_mapKey="F3";
    private Action? _confirm;
    private bool _sync;
    private RoomGuide _topic=RoomGuide.Entries[0];
    internal event Action? ReplayRequested,PageChanged,CloseRequested;
    internal Action? ScanGame;
    internal TrialTab CurrentTab=>_tab;
    internal bool Pending=>_confirm!=null || _reader!=null || _incoming!=null;
    private static Visibility Show(bool visible)=>visible?Visibility.Visible:Visibility.Collapsed;
    private Brush Ink(string name)=>(Brush)FindResource(name+"Brush");

    public TrialsView()
    {
        InitializeComponent();
        FloorNumber.ItemsSource=Enumerable.Range(1,4).Select(n=>"Floor "+n).ToArray();
        AltarMode.ItemsSource=new[]{"Altar","Inventory open"};
        FloorNumber.SelectionChanged+=(_,_)=>{
            if(_sync || FloorNumber.SelectedIndex<0) return;
            if(_reader!=null && Data.Floors[FloorNumber.SelectedIndex].Locked)
            {
                _sync=true;
                FloorNumber.SelectedIndex=Data.Number-1;
                _sync=false;
                Message("That floor is locked. Cancel the scan and unlock it first.");
                return;
            }
            _session.ChooseFloor(FloorNumber.SelectedIndex+1);
            if(_reader!=null)
            {
                DismissPrompt();
                Message("");
                Recognize();
                return;
            }
            ResetSelection();
            Render();
        };
        AltarMode.SelectionChanged+=(_,_)=>{
            if(_sync || AltarMode.SelectedIndex<0) return;
            _session.SetInventory(AltarMode.SelectedIndex==1);
        };
        FloorTab.Checked+=(_,_)=>Switch(TrialTab.Floor);
        RelicsTab.Checked+=(_,_)=>Switch(TrialTab.Relics);
        GuideTab.Checked+=(_,_)=>Switch(TrialTab.Reference);
        Search.TextChanged+=(_,_)=>{if(!_sync && _tab==TrialTab.Reference) RenderIndex();};
        Import.Click+=(_,_)=>ImportMap();
        Lock.Click+=(_,_)=>Shape(Map with {Locked=!Map.Locked},false);
        Fresh.Click+=(_,_)=>Ask("Start a new trial and clear all four floors? Your relic setup stays in place.","New trial",()=>{
            _session.NewRun();
            ResetSelection();
            Render();
        });
        Confirm.Click+=(_,_)=>{var next=_confirm;DismissPrompt();next?.Invoke();};
        Cancel.Click+=(_,_)=>{DismissPrompt();_pendingFilter=null;Render();};
        Undo.Click+=(_,_)=>{
            _session.Undo(_tab==TrialTab.Relics);
            ResetSelection();
            Render();
        };
        ClearPage.Click+=(_,_)=>{
            bool altar=_tab==TrialTab.Relics;
            Ask(altar?"Remove the relics and keep locked cells?":$"Clear rooms and routes on floor {Data.Number}?",
                "Clear",()=>{
                    if(altar) _session.SetBoard(AltarBoard with { Items=[] });
                    else _session.SetMap(Floor.Empty);
                    ResetSelection();
                    Render();
                });
        };
        LockCells.Click+=(_,_)=>{_chosen=null;_incoming=null;DismissPrompt();Render();};
        Paste.Click+=(_,_)=>{
            try {Receive(Clipboard.GetText(),null);}
            catch(System.Runtime.InteropServices.ExternalException){Message("Clipboard busy. Copy the relic and try again.");}
        };
        Board.MouseLeftButtonDown+=BoardClick;
        Board.PreviewKeyDown+=BoardKey;
        Replay.Click+=(_,_)=>ReplayRequested?.Invoke();
        CloseButton.Click+=(_,_)=>CloseRequested?.Invoke();
        SizeChanged+=(_,_)=>SideWidth.Width=new GridLength(Math.Clamp(ActualWidth*.34,285,390));
    }

    internal void Open(TrialSession session,string character,string relicKey,string mapKey,
        TrialTab tab=TrialTab.Floor,bool overlay=false)
    {
        End();
        _session=session;
        _relicKey=relicKey;
        _mapKey=mapKey;
        _tab=tab;
        Context.Text=character+"   ·   "+(Data.League.Length==0?"Auto league":Data.League);
        CloseButton.Visibility=Show(overlay);
        Import.Content=ScanGame!=null?"Scan map   "+mapKey:"Open screenshot…";
        Paste.Content="Paste relic";
        Render();
    }

    internal void End()
    {
        ResetSelection();
        _filters.Clear();
        _both=false;
        _sync=true;
        Search.Text="";
        _sync=false;
        Board.Children.Clear();
        Board.Background=null;
        Side.Children.Clear();
        Tools.Children.Clear();
        IndexRows.Children.Clear();
    }

    private void ResetSelection()
    {
        _reader=null;
        _header=_trace=null;
        _showTrace=false;
        _suggested=Floor.Empty;
        _incoming=null;
        _ghost=_chosen=_room=null;
        _pendingFilter=null;
        _mode="";
        LockCells.IsChecked=false;
        _preview=false;
        _mask=0;
        DismissPrompt();
        DetailsScroll.ScrollToTop();
        Message("");
    }
    private void Switch(TrialTab tab)
    {
        if(_sync || _tab==tab) return;
        var selected=_room;
        ResetSelection();
        _room=selected;
        _tab=tab;
        Render();
        PageChanged?.Invoke();
    }
    private void Message(string text)
    {
        Notice.Text=text;
        Notice.Visibility=Show(text!="");
    }
    private void Ask(string question,string verb,Action action)
    {
        _confirm=action;
        Question.Text=question;
        Confirm.Content=verb;
        Prompt.Visibility=Visibility.Visible;
    }
    private void DismissPrompt()
    {
        _confirm=null;
        Prompt.Visibility=Visibility.Collapsed;
    }
    internal bool Escape()
    {
        if(_confirm!=null){DismissPrompt();return true;}
        if(_pendingFilter!=null){_pendingFilter=null;Render();return true;}
        if(!Pending && _mode=="") return false;
        ResetSelection();
        Render();
        return true;
    }

    private TextBlock Text(string text,string color="Text",double size=14)=>new(){
        Text=text,Foreground=Ink(color),FontSize=size,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,7)};
    private Button ActionButton(string caption,Action action,bool selected=false)
    {
        var b=new Button{Content=caption};
        if(selected){b.BorderBrush=Ink("Gold");b.Foreground=Ink("Gold");b.Background=Ink("NavActive");}
        b.Click+=(_,_)=>action();
        return b;
    }
    private Button Rich(UIElement content,Action action,string name,bool selected=false)
    {
        var b=ActionButton(name,action,selected);
        ButtonPresentation.SetRichContent(b,true);
        b.Content=content;
        System.Windows.Automation.AutomationProperties.SetName(b,name);
        b.Padding=new Thickness(8,6,8,6);
        b.Margin=new Thickness(0,0,0,5);
        b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        return b;
    }

    private void Render()
    {
        _sync=true;
        var board=_tab==TrialTab.Relics;
        var floor=_tab==TrialTab.Floor;
        var guide=!board && !floor;
        bool scanning=floor && _reader!=null;
        AltarBar.Visibility=Show(board);
        MapBar.Visibility=Show(floor);
        GuideBar.Visibility=IndexScroll.Visibility=Show(guide);
        WorkArea.Visibility=Show(!guide);
        History.Visibility=Show(!guide && !scanning);
        RelicsTab.IsChecked=board;
        FloorTab.IsChecked=floor;
        GuideTab.IsChecked=guide;
        FloorNumber.SelectedIndex=Data.Number-1;
        AltarMode.SelectedIndex=Data.Inventory?1:0;
        Lock.Content=Map.Locked?"Unlock floor":"Lock floor";
        Lock.IsEnabled=!scanning && Map.Rooms.Length>0;
        Fresh.IsEnabled=!scanning;
        Import.IsEnabled=!Map.Locked && !scanning;
        ClearPage.IsEnabled=board ? AltarBoard.Items.Length>0 : Map.Rooms.Length>0 && !Map.Locked;
        Undo.IsEnabled=board?_session.CanUndoBoard:_session.CanUndoFloor;
        _sync=false;
        Board.Children.Clear();
        Board.Background=Ink("Input");
        Board.Width=1200;
        Board.Height=720;
        Side.Children.Clear();
        Tools.Children.Clear();
        if(board) DrawAltar();
        else if(guide) RenderIndex();
        else if(scanning) DrawScan();
        else DrawFloor();
        if(_session.Error!=null) Message(_session.Error);
    }

    private void RenderIndex()
    {
        Title.Text="Room reference";
        Caption.Text="English guide. In-game tooltips take precedence.";
        Help.Text="PoE2 guide   ·   Qualitative effects only. Check costs and modifiers in game.";
        Legend.Text="";
        IndexRows.Children.Clear();
        var filtered=RoomGuide.Entries.Where(e=>e.Matches(Search.Text)).ToArray();
        if(!filtered.Contains(_topic) && filtered.Length>0) _topic=filtered[0];
        foreach(var group in filtered.GroupBy(e=>e.Type))
        {
            IndexRows.Children.Add(Text(group.Key,"Gold",15));
            var choices=new WrapPanel{Margin=new Thickness(0,0,0,10)};
            foreach(var entry in group)
                choices.Children.Add(ActionButton(entry.Name,()=>{_topic=entry;RenderIndex();},_topic==entry));
            IndexRows.Children.Add(choices);
        }
        Side.Children.Clear();
        if(filtered.Length==0)
        {
            IndexRows.Children.Add(Text("No matches. Try a challenge, reward or effect."));
            SideTitle.Text="No results";
            return;
        }
        SideTitle.Text=_topic.Name;
        Side.Children.Add(Text(_topic.Type,"Gold",13));
        Side.Children.Add(Text(_topic.Objective));
        Side.Children.Add(Text(_topic.Caution,"Muted"));
        if(Map.Find(_room) is {} room)
        {
            bool set=room.Tags.Contains(_topic.Name);
            Side.Children.Add(ActionButton((set?"Remove from ":"Add to ")+room.Code,()=>TagRoom(room,_topic)));
            Side.Children.Add(ActionButton("Back to floor",()=>Switch(TrialTab.Floor)));
        }
        else Side.Children.Add(Text("Select a room on the floor to attach this information.","Muted",13));
        Side.Children.Add(Text("Sources","Gold",14));
        foreach(var link in new[]{("Trial guide",RoomGuide.Source),("PoE2 Wiki",RoomGuide.Wiki)})
            Side.Children.Add(ActionButton(link.Item1,()=>{
                try {System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(link.Item2){UseShellExecute=true});}
                catch(System.ComponentModel.Win32Exception){Message("Couldn’t open the reference in your browser.");}
            }));
    }
    private void TagRoom(Room room,RoomGuide entry)
    {
        string[] tags=room.Tags.Contains(entry.Name)?room.Tags.Where(t=>t!=entry.Name).ToArray():[..room.Tags,entry.Name];
        Shape(Map.Set(room with {Tags=tags}),false);
    }

    internal void StartTour(Spotlight guide,bool reduce)
    {
        guide.Stop();
        List<GuideStep> steps=[];
        void Add(FrameworkElement target,string title,string hint)=>steps.Add(new(()=>target,title,hint));
        if(_tab==TrialTab.Relics)
        {
            Add(AltarBar,"Inspect one relic",$"Choose the altar position, then hover a relic in game and press {_relicKey}. You can also paste copied item text here.");
            Add(WorkArea,"Place its footprint","Choose the top-left cell and check the outline before placing. Select any occupied cell to move or remove the whole relic. Use Edit locked cells for unavailable spaces.");
            Add(DetailsScroll,"Find a bonus","Select up to two listed effects to mark their sources A and B. Use Both for relics that give you both bonuses. Copy a search phrase to find similar relics in the locker.");
            Add(History,"Change your setup","Undo reverses one board edit. Clear asks first and keeps locked cells. Your character keeps this board across floors.");
        }
        else if(_tab==TrialTab.Reference)
        {
            Add(GuideBar,"Find a room","Search for a challenge or reward. Terms like crystals or traps also work.");
            Add(IndexScroll,"Read the objective","Choose a name for the goal and a caution. Select a room on the floor first to attach several known facts to it.");
        }
        else if(_reader!=null)
        {
            Add(WorkArea,"Check the frozen map","Only this one frame is used. Confirm it shows your trial floor and the outlines line up.");
            Add(DetailsScroll,"Tune recognition","If the outlines miss, pick a room border or path colour in the image. Preview each mask separately.");
            Add(Tools,"Review before saving","Use the detected rooms or trace them manually. Dashed links are guesses. Confirm only connections you recognize.");
        }
        else
        {
            Add(FloorNumber,"Choose your floor","Each floor keeps a separate route. New trial clears all four maps after confirmation and preserves your relics.");
            Add(Import,"Read the map",$"With the map visible in game, press {_mapKey}. On desktop, open a full screenshot. Check the preview before replacing a floor.");
            Add(WorkArea,"Choose a route","Select a room to mark your current location, a target or an exclusion. Green links show viable paths. Dashed links need review.");
            Add(Tools,"Correct the map","Use Add room on empty space. Select a room and choose Link to connect it to the next room. Select an existing link to confirm or remove it.");
            Add(Lock,"Lock the layout","Once you have checked the paths, lock the floor to protect the layout. You can still change your route, add room facts or unlock it later.");
        }
        guide.Start(steps,reduce,this);
    }
}
