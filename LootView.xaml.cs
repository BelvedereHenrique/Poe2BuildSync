using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Poe2BuildSync.Loot;
using Bitmap=System.Drawing.Bitmap;
using Button=System.Windows.Controls.Button;
using Brush=System.Windows.Media.Brush;
using UserControl=System.Windows.Controls.UserControl;
using HorizontalAlignment=System.Windows.HorizontalAlignment;

namespace Poe2BuildSync;

public partial class LootView : UserControl
{
    private readonly LootPreferences _prefs;
    private readonly RewardReview _review;
    private PriceBook _book=new(null,"","Exalted Orb");
    private CancellationTokenSource? _prices,_read;
    private string _league="",_stashKey="F4",_rewardKey="F5";
    private bool _compact,_busy,_setting,_confirmed,_inMemory;
    private Bitmap? _frame;
    private Placement _grid=new();
    private int _edit;
    private Button? _firstEdit;
    private bool _rewards;
    private readonly System.Windows.Threading.DispatcherTimer _aging=new(){Interval=TimeSpan.FromSeconds(15)};
    internal event Action? Changed,ReplayRequested,TabChanged,CloseRequested;
    internal bool IsRewards=>_rewards;
    internal PriceBook Book=>_book;
    internal Reward[] Stacks=>_review.Rows;
    internal Placement GridLayout=>_grid;
    internal bool Confirmed=>_confirmed;
    private Brush Ink(string key)=>(Brush)FindResource(key+"Brush");
    private static Visibility Show(bool on)=>on ? Visibility.Visible : Visibility.Collapsed;

    public LootView():this(LootPreferences.Local) {}
    internal LootView(LootPreferences prefs)
    {
        _prefs=prefs;
        _review=new(prefs);
        InitializeComponent();
        _aging.Tick+=(_,_)=>{
            if(_book.Snapshot is {Current:false} && _prices==null)
            {
                _aging.Stop();
                Render();
            }
        };
        Units.ItemsSource=new[]{"Ex","Chaos","Div"};
        InputMode.ItemsSource=new[]{"Keyboard","Controller"};
        Layouts.ItemsSource=StashTabs.Names;
        AugmentPage.ItemsSource=StashTabs.Augments;
        AugmentPage.SelectedIndex=0;
        PasteStash.Click+=(_,_)=>PasteStashItem();
        ClearStash.Click+=(_,_)=>{ClearChecks(cancelOnly:LookingUp);Render();};
        ClosePanel.Click+=(_,_)=>CloseRequested?.Invoke();
        Replay.Click+=(_,_)=>ReplayRequested?.Invoke();
        Refresh.Click+=(_,_)=>Fetch();
        LoadImage.Click+=(_,_)=>OpenImage();
        StashTab.Click+=(_,_)=>Switch(false);
        RewardTab.Click+=(_,_)=>Switch(true);
        Units.SelectionChanged+=(_,_)=>{
            if(_setting) return;
            _prefs.Unit=Units.SelectedIndex switch{1=>"Chaos Orb",2=>"Divine Orb",_=>"Exalted Orb"};
            _book=_book with {Unit=_prefs.Unit};
            Save();
            Render();
        };
        InputMode.SelectionChanged+=(_,_)=>{
            if(_setting) return;
            _prefs.Controller=InputMode.SelectedIndex==1;
            ClearInput();
            Save();
            Render();
            Message($"Layout changed. Press {_rewardKey} in PoE2 to read the visible choices again.");
        };
        Layouts.SelectionChanged+=(_,_)=>ChangeLayout();
        AugmentPage.SelectionChanged+=(_,_)=>ChangeLayout();
        Adjust.Click+=(_,_)=>{
            Adjustments.Visibility=Show(!Adjustments.IsVisible);
            if(Adjustments.IsVisible) _confirmed=false;
            Render();
        };
        Confirm.Click+=(_,_)=>RememberGrid();
        Filter.TextChanged+=(_,_)=>{ if(!_setting) RenderList(); };
        TypeRows.Click+=(_,_)=>{ Editor(Manual,"Enter rewards"); Lines.Focus(); };
        Back.Click+=(_,_)=>CloseEditor();
        Calculate.Click+=(_,_)=>{
            var input=Lines.Text.Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
            if(input.Length is <1 or >50 || input.Any(x=>x.Length>240))
            { Message("Enter between 1 and 50 stacks, one per line."); return; }
            ClearInput();
            _review.Read(input.Select(l=>new Reading(l,0,0)).ToArray());
            Render();
        };
        Rules.Click+=(_,_)=>ShowRules();
        ItemName.TextChanged+=(_,_)=>PreviewChange();
        Count.TextChanged+=(_,_)=>PreviewChange();
        SaveRow.Click+=(_,_)=>Apply();
    }

    internal void Open(string league,string stashKey,string rewardKey,bool compact=false,bool rewards=false,PriceBook? offline=null,
        string priceKey="Ctrl+D")
    {
        ClearInput();
        (_league,_stashKey,_rewardKey,_compact,_inMemory)=(league,stashKey,rewardKey,compact,offline!=null);
        _priceKey=priceKey;
        _book=offline ?? new(null,league,_prefs.Unit);
        _setting=true;
        Units.SelectedItem=_book.Currency;
        InputMode.SelectedIndex=_prefs.Controller?1:0;
        _grid=new(_prefs.Tab);
        SelectLayout();
        Modes.Visibility=Show(!compact);
        ClosePanel.Visibility=Show(compact);
        PageTitle.FontSize=compact?22:24;
        Filter.Clear();
        _setting=false;
        _rewards=rewards;
        Render();
        if(!_inMemory) Fetch();
    }
    internal void End()
    {
        _aging.Stop();
        _prices?.Cancel();
        _prices=null;
        ClearInput();
        Rows.Children.Clear();
        Map.Children.Clear();
        Map.Background=null;
        _cells.Clear();
        _focus=null;
        _firstEdit=null;
    }
    private void ClearInput()
    {
        ClearChecks();
        _read?.Cancel();
        _read=null;
        _busy=false;
        _frame?.Dispose();
        _frame=null;
        Map.Background=null;
        _confirmed=false;
        _review.Read([]);
        Lines.Clear();
        Adjustments.Visibility=Visibility.Collapsed;
        CloseEditor();
        Message("");
    }
    internal void Switch(bool rewards)
    {
        if(_rewards==rewards) return;
        ClearInput();
        _rewards=rewards;
        Filter.Clear();
        Render();
        TabChanged?.Invoke();
    }
    private void Save()
    {
        if(_inMemory) return;
        try {LootFiles.Save("preferences",_prefs);}
        catch(Exception ex) when (LootFiles.Invalid(ex)) {Message("Couldn’t save preferences. Changes apply for this session.");}
    }
    private void Message(string text)
    {
        Status.Text=text;
        Status.Visibility=Show(text!="");
    }
    private async void Fetch()
    {
        if(_inMemory) return;
        _prices?.Cancel();
        using var request=new CancellationTokenSource();
        _prices=request;
        Refresh.IsEnabled=false;
        Stamp.Text="Loading the latest exchange hour…";
        var unit=_book.Unit;
        var league=_league;
        PriceBook? book=null;
        try { book=await Task.Run(()=>LootMarket.Load(league,unit,request.Token)).ConfigureAwait(false); }
        catch(OperationCanceledException) when(request.IsCancellationRequested){return;}
        catch(Exception ex) { LootFiles.Log("Exchange load "+ex.GetType().Name); }
        await Dispatcher.InvokeAsync(()=>
        {
            if(request!=_prices) return;
            _prices=null;
            Refresh.IsEnabled=true;
            _book=book!=null ? book with {Unit=_book.Unit} : _book with {Issue="Exchange unavailable. Try Refresh later."};
            LootFiles.Log($"prices fresh={_book.Fresh} hour={_book.Snapshot?.Hour} issue={_book.Issue}");
            Render();
        });
    }

    private void OpenImage()
    {
        var dialog=new Microsoft.Win32.OpenFileDialog { Filter="Full game screenshots|*.jpg;*.jpeg;*.png;*.bmp" };
        if(dialog.ShowDialog()!=true) return;
        try
        {
            using var image=new Bitmap(dialog.FileName);
            if((long)image.Width*image.Height>40000000 || image.Height<480 || image.Width<image.Height)
            {Message("Use a full landscape game screenshot.");return;}
            Accept(new Bitmap(image));
        }
        catch(Exception ex) when(ex is IOException or ArgumentException or OutOfMemoryException or UnauthorizedAccessException)
        { Message("Couldn’t open that screenshot. Try a PNG or JPEG."); }
    }
    // Takes ownership of exactly one frame. OCR runs off the dispatcher.
    internal async void Accept(Bitmap image)
    {
        ClearInput();
        if(!_rewards)
        {
            _frame=image;
            var auto=Alignment.Detect(image,_prefs.Alignments);
            _grid=auto ?? new(_prefs.Tab);
            _confirmed=auto!=null;
            if(!_inMemory) LootFiles.Log($"stash {image.Width}x{image.Height} match={auto?.Tab??"unconfirmed"}");
            _setting=true;
            SelectLayout();
            Filter.Clear();
            _setting=false;
            Render();
            return;
        }
        using(image)
        using(var request=new CancellationTokenSource())
        {
            _read=request;
            _busy=true;
            Render();
            var controller=_prefs.Controller;
            Reading[]? values=null;
            try { values=await Task.Run(()=>new RewardReader().Read(image,controller,request.Token)).ConfigureAwait(false); }
            catch(OperationCanceledException) when(request.IsCancellationRequested){return;}
            catch(Exception ex)
            {
                if(!_inMemory) LootFiles.Log("Reward reader "+ex.GetType().Name);
            }
            await Dispatcher.InvokeAsync(()=>
            {
                if(request!=_read) return;
                _read=null;
                _busy=false;
                _review.Read(values??[]);
                if(!_inMemory) LootFiles.Log($"rewards {image.Width}x{image.Height} controller={controller} rows={Stacks.Length} verified={Stacks.Count(r=>r.Name!=null && r.Count!=null)}");
                if(values==null) Message("The offline reader couldn’t run. Use Enter rewards to compare stacks.");
                else if(values.Length==0) Message("No complete choices found. Move the tooltip away and scan again, or enter rewards.");
                Render();
            });
        }
    }

    private void Nudge(object sender,RoutedEventArgs args)
    {
        switch(((Button)sender).Tag)
        {
            case "reset":
                _prefs.Alignments.RemoveAll(a=>a.Grid.Tab==_grid.Tab && a.Width==_frame?.Width && a.Height==_frame?.Height);
                _grid=new(_grid.Tab);
                Save();
                break;
            case "folder": _grid=_grid with {Top=_grid.Top==47?0:47}; break;
            case "left": _grid=_grid with {Left=_grid.Left-2}; break;
            case "right": _grid=_grid with {Left=_grid.Left+2}; break;
            case "up": _grid=_grid with {Top=_grid.Top-2}; break;
            case "down": _grid=_grid with {Top=_grid.Top+2}; break;
            case "grow": _grid=_grid with {Scale=Math.Min(140,_grid.Scale+1)}; break;
            case "shrink": _grid=_grid with {Scale=Math.Max(65,_grid.Scale-1)}; break;
        }
        _confirmed=false;
        Render();
    }
    private void RememberGrid()
    {
        if(_frame==null || Alignment.Learn(_frame,_grid) is not {} saved)
        { Message("The slot edges are unclear. Check the layout and scan again.");return; }
        _prefs.Alignments.RemoveAll(a=>a.Height==saved.Height && a.Width==saved.Width &&
            (a.Grid.Tab==_grid.Tab || a.Matches(_frame)));
        _prefs.Alignments.Add(saved);
        _prefs.Tab=_grid.Tab;
        _confirmed=true;
        Adjustments.Visibility=Visibility.Collapsed;
        Message("");
        Save();
        Render();
    }

    internal void Render()
    {
        if(_book.Fresh) _aging.Start();
        PageTitle.Text=!_compact?"Stash & rewards":_rewards?"Runic Remnants":"Stash prices";
        StashTab.BorderBrush=Ink(_rewards?"Line":"Gold");
        RewardTab.BorderBrush=Ink(_rewards?"Gold":"Line");
        var fixedSlots=!_rewards && !IsGems;
        ShortcutHint.Text=_rewards
            ? $"{_rewardKey} in PoE2 reads visible English rewards once. Scroll and press again for more."
            : IsGems ? _compact ? $"Press {_priceKey} over a gem to mark its price. Clear before scrolling or sorting."
                : $"Open your gem stash in PoE2. Press {_stashKey}, then {_priceKey} over a gem to mark its price."
            : $"Tap {_stashKey} in PoE2 to show or hide prices. Hold for a quick look. Reopen after switching tabs.";
        RewardTools.Visibility=Show(_rewards);
        StashTools.Visibility=Show(!_rewards);
        FindSlot.Visibility=Show(fixedSlots);
        MapPane.Visibility=Show(fixedSlots && !_compact);
        GemPane.Visibility=Show(IsGems && !_compact);
        PreviewWidth.Width=new GridLength(_compact||_rewards?0:IsGems?1.35:1,GridUnitType.Star);
        PasteStash.Visibility=ClearStash.Visibility=Show(IsGems);
        PasteStash.IsEnabled=_checking==null;
        ClearStash.IsEnabled=_checks.Count!=0 || _checking!=null;
        ClearStash.Content=_checking==null?"Clear":"Cancel";
        LoadImage.Visibility=Show(!IsGems);
        AugmentTools.Visibility=Show(fixedSlots && Layouts.SelectedItem as string=="Augments");
        Adjust.Visibility=Show(fixedSlots && _frame!=null);
        Confirm.Visibility=Show(fixedSlots && _frame!=null && !_confirmed);
        Confirm.IsEnabled=fixedSlots && _frame!=null && _grid.Fits(_frame.Size);
        PositionHint.Visibility=Show(!IsGems);
        PositionHint.Text=
            _frame==null ? "Unit prices · quantities unknown. Empty slots also show prices." :
            !_confirmed ? "Unit prices · quantities unknown. Match the tab and check the outlines before confirming." :
            "Unit prices · quantities unknown. Choose Align if the labels are off.";
        LeagueName.Text=string.IsNullOrEmpty(_book.League)?"Active league":_book.League;
        Stamp.Text=_prices==null?_book.Source:"Loading the latest exchange hour…";
        Stamp.Foreground=Ink(_book.Fresh?"Muted":"Pending");
        FeedIssue.Text=_book.Issue;
        FeedIssue.Visibility=Show(_book.Issue!="");
        if(fixedSlots && !_compact) DrawDiagram();
        RenderList();
        if(Correction.IsVisible) PreviewChange();
        Changed?.Invoke();
    }

    private void RenderList()
    {
        Rows.Children.Clear();
        GemLevels.Children.Clear();
        _firstEdit=null;
        if(_rewards) { RenderStacks(); return; }
        if(IsGems) { RenderChecks(); return; }
        var entries=_grid.Slots.Where(s=>s.Name.Contains(Filter.Text.Trim(),StringComparison.OrdinalIgnoreCase)).ToArray();
        Summary.Text=$"{entries.Count(s=>_book.Price(s.Name)!=null)} of {entries.Length} priced   ·   {_book.Currency} per item";
        foreach(var slot in entries)
        {
            decimal? price=_book.Price(slot.Name);
            var row=Line(slot.Name,PriceBook.Short(price),false);
            row.ToolTip=slot.Name+" · "+Detail(price);
            row.MouseEnter+=(_,_)=>SelectSlot(slot);
            Rows.Children.Add(row);
        }
        if(entries.Length==0) Rows.Children.Add(Note("No matching slots in "+_grid.Tab+"."));
    }

    private string Detail(decimal? amount)=>amount is null ? "No exchange price" : $"{amount:0.######} {_book.Currency}";
    private TextBlock Note(string text)=>new(){Text=text,Style=(Style)FindResource("Hint")};
    private Border Line(string name,string value,bool best)
    {
        var dock=new DockPanel();
        var amount=new TextBlock {Text=value,FontWeight=FontWeights.SemiBold,Foreground=Ink(best?"Success":"Gold"),
            VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(10,0,0,0)};
        DockPanel.SetDock(amount,Dock.Right);
        dock.Children.Add(amount);
        dock.Children.Add(new TextBlock{Text=name,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center});
        return new Border {Child=dock,Padding=new Thickness(10,7,10,7),Background=Ink(best?"NavActive":"Panel"),
            BorderThickness=new Thickness(best?3:0,0,0,0),BorderBrush=Ink("Success"),Margin=new Thickness(0,0,0,2)};
    }

    private readonly Dictionary<Slot,Border> _cells=[];
    private Border? _focus;
    private void SelectSlot(Slot slot)
    {
        if(!_cells.TryGetValue(slot,out var cell)) return;
        if(_focus!=null) _focus.BorderBrush=Ink("Line");
        _focus=cell;
        cell.BorderBrush=Ink("Gold");
        SlotDescription.Text=slot.Name+"   ·   "+Detail(_book.Price(slot.Name));
    }
    private void DrawDiagram()
    {
        Map.Children.Clear();
        _cells.Clear();
        MapCaption.Text=_grid.Tab+"   ·   "+_book.Currency;
        SlotDescription.Text="Hover a slot or an item in the list to see its price.";
        int h=_frame?.Height??1440;
        double unit=h/1440d;
        Map.Width=898*unit;
        Map.Height=1080*unit;
        Map.Background=null;
        if(_frame!=null)
        {
            using var cropped=_frame.Clone(new System.Drawing.Rectangle(0,0,(int)Map.Width,(int)Map.Height),System.Drawing.Imaging.PixelFormat.Format24bppRgb);
            using var stream=new MemoryStream();
            cropped.Save(stream,System.Drawing.Imaging.ImageFormat.Png);
            Map.Background=new System.Windows.Media.ImageBrush(ImageFrom(stream.ToArray()));
        }
        var cells=_grid.Slots.Select(s=>_grid.Cell(s,h)).ToArray();
        double top=_frame==null ? cells.Min(c=>c.Y)-4 : 0;
        if(_frame==null) Map.Height=cells.Max(c=>c.Bottom)-top+6;
        foreach(var slot in _grid.Slots)
        {
            var c=_grid.Cell(slot,h);
            var amount=_book.Price(slot.Name);
            var label=Badges.StashCell(c.Width,amount,_frame==null || _confirmed,_frame==null,_book.Fresh);
            label.ToolTip=slot.Name+" · "+Detail(amount);
            label.MouseEnter+=(_,_)=>SelectSlot(slot);
            Canvas.SetLeft(label,c.Left);
            Canvas.SetTop(label,c.Top-top);
            Map.Children.Add(label);
            _cells[slot]=label;
        }
    }
    private static BitmapImage ImageFrom(byte[] data)
    {
        using var stream=new MemoryStream(data);
        var image=new BitmapImage();
        image.BeginInit();
        image.CacheOption=BitmapCacheOption.OnLoad;
        image.StreamSource=stream;
        image.EndInit();
        image.Freeze();
        return image;
    }
}
