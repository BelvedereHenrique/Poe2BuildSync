using Poe2BuildSync.Trials;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Shapes;
using Button=System.Windows.Controls.Button;
using KeyEventArgs=System.Windows.Input.KeyEventArgs;
using HorizontalAlignment=System.Windows.HorizontalAlignment;
using Point=System.Windows.Point;
using Brushes=System.Windows.Media.Brushes;

namespace Poe2BuildSync;

public partial class TrialsView
{
    private int? _room;
    private bool _preview;
    private string _mode="";
    private void Pin(UIElement child,double x,double y)
    {
        Canvas.SetLeft(child,x);
        Canvas.SetTop(child,y);
        Board.Children.Add(child);
    }
    private void Shape(Floor floor,bool structure=true,bool keepAdding=false)
    {
        DismissPrompt();
        try
        {
            _session.SetMap(floor,structure);
            _mode=keepAdding?"add":"";
            Message("");
            if(Map.Find(_room)==null) _room=null;
            Render();
        }
        catch(InvalidOperationException ex){ Message(ex.Message); }
    }

    private void SetMode(string mode)
    {
        _mode=_mode==mode?"":mode;
        DismissPrompt();
        Message("");
        Render();
    }
    private void BoardClick(object sender,MouseButtonEventArgs e)
    {
        if(e.Handled || _tab!=TrialTab.Floor) return;
        var point=e.GetPosition(Board);
        if(_reader!=null){SampleClick(point);return;}
        if(Map.Locked || _mode is not ("add" or "move")) return;
        var column=Enumerable.Range(0,Room.Centers.Length).MinBy(i=>Math.Abs(Room.Centers[i]-point.X));
        int y=Math.Clamp((int)Math.Round(point.Y/60)*60,60,660);
        var room=_mode=="move"?Map.Find(_room):null;
        room=room is {} existing ? existing with {Column=column,Y=y} :
            new Room(Map.Rooms.Select(r=>r.Id).DefaultIfEmpty().Max()+1,column,y,[],column==0,column==Room.Centers.Length-1);
        try
        {
            var next=Map.Set(room);
            _room=room.Id;
            Shape(next,keepAdding:_mode=="add");
        }
        catch(InvalidOperationException ex){ Message(ex.Message); }
    }

    private void BoardKey(object sender,KeyEventArgs e)
    {
        if(_tab!=TrialTab.Floor || _reader!=null || e.OriginalSource is not Button {Tag:Room here}) return;
        (int dx,int dy)=e.Key switch {Key.Left=>(-1,0),Key.Right=>(1,0),Key.Up=>(0,-1),Key.Down=>(0,1),_=>(0,0)};
        if(dx==0 && dy==0) return;
        e.Handled=true;
        var nearest=Map.Rooms.Where(r=>dx!=0 ? (r.X-here.X)*dx>0 : r.Column==here.Column && (r.Y-here.Y)*dy>0)
            .MinBy(r=>Math.Abs(r.X-here.X)*4+Math.Abs(r.Y-here.Y));
        if(nearest==null) return;
        if(_mode=="") SelectRoom(nearest);
        Board.Children.OfType<Button>().FirstOrDefault(b=>Equals(b.Tag,nearest))?.Focus();
    }

    private void SelectRoom(Room room)
    {
        DismissPrompt();
        Message("");
        if(_mode=="link" && Map.Find(_room) is {} source)
        {
            try{Shape(Map.Connect(source.Id,room.Id));}
            catch(InvalidOperationException ex){Message(ex.Message);}
            return;
        }
        _room=room.Id;
        _mode="";
        DetailsScroll.ScrollToTop();
        Render();
    }

    private void DrawFloor()
    {
        var floor=Map;
        var route=Route.Calculate(floor,_preview);
        bool hasMap=floor.Rooms.Length>0;
        var selected=floor.Find(_room);
        var guesses=floor.Links.Count(e=>e.Provisional);
        if(_trace!=null)
        {
            if(_showTrace) Board.Background=new System.Windows.Media.ImageBrush(_trace){Opacity=.52};
            Tools.Children.Add(ActionButton("Picture",()=>{_showTrace=!_showTrace;Render();},_showTrace));
        }
        var instruction=_mode switch
        {
            "link"=>"Select a room to the right. This adds a link, confirms a dashed one or removes a solid one.",
            "move"=>"Select free space for this room. All links must still point right.",
            "add"=>"Click empty space to place a room. The first and last columns mark entrances and exits.",
            _=>!hasMap?$"Press {_mapKey} with the trial map open, load a screenshot or add rooms by hand.":
            _preview && guesses>0?"Preview includes unconfirmed links. Check each dashed path.":
            !route.HasStart?"Select your current room or mark an entrance.":
            route.Viable.Count==0?"No route through the known links. Check your target, exclusions or missing links.":
            !route.ExitKnown?"Exit unknown. Only reachable rooms are shown.":
            guesses>0?$"{guesses} dashed links still need review. Only confirmed connections are counted.":
            !floor.Locked?"Check the layout and mark all exits before locking.":"Locked layout. You can still change your route."
        };
        string title=floor.Viewport=="example"?"Example floor":$"Floor {Data.Number}";
        string qualifier=_preview && guesses>0?"possible":route.ExitKnown?"on route":"reachable";
        Title.Text=!hasMap?title:$"{title}     {route.Viable.Count} of {floor.Rooms.Length} rooms {qualifier}";
        Caption.Text=instruction;
        Legend.Text=hasMap?"Green paths are viable. Dashed paths need review.":"";
        Help.Text=$"{_mapKey} reads the visible floor.   {_relicKey} copies a hovered relic.   Esc closes the overlay.";
        if(!floor.Locked)
        {
            Tools.Children.Add(ActionButton("Add room",()=>SetMode("add"),_mode=="add"));
            if(selected!=null)
            {
                Tools.Children.Add(ActionButton("Link",()=>SetMode("link"),_mode=="link"));
                Tools.Children.Add(ActionButton("Move",()=>SetMode("move"),_mode=="move"));
                Tools.Children.Add(ActionButton("Remove",()=>Ask("Remove "+selected.Code+" and all its links?","Remove",
                    ()=>Shape(floor.Remove(selected.Id)))));
            }
        }
        if(_preview && guesses==0) _preview=false;
        if(guesses>0)
        {
            Tools.Children.Add(ActionButton("Preview guesses",()=>{_preview=!_preview;Render();},_preview));
            if(!floor.Locked) Tools.Children.Add(ActionButton("Confirm paths",()=>Ask("Have you checked every dashed path on this floor?",
                "Confirm all",()=>Shape(floor with {Links=floor.Links.Select(l=>l with {Provisional=false}).ToArray()}))));
        }
        if(floor.Target!=null || floor.Avoid.Length>0)
            Tools.Children.Add(ActionButton("Clear route",()=>Shape(floor with {Target=null,Avoided=[]},false)));

        for(int i=0;i<Room.Centers.Length;i++)
            Pin(new Line{X1=0,Y1=0,X2=0,Y2=710,Stroke=Ink("Line"),StrokeThickness=1,StrokeDashArray=[4,12],
                IsHitTestVisible=false},Room.Centers[i],5);
        if(!hasMap && _mode=="")
        {
            var intro=new StackPanel{Width=840,IsHitTestVisible=false};
            var diagram=new Canvas{Width=460,Height=185,HorizontalAlignment=HorizontalAlignment.Center};
            foreach(int y in new[]{30,130})
            {
                var colour=Ink(y==30?"Success":"GoldDim");
                diagram.Children.Add(new Polyline{Points=[new(20,80),new(145,y),new(315,y),new(440,80)],
                    Stroke=colour,StrokeThickness=4});
                foreach(int x in new[]{145,315})
                    diagram.Children.Add(new Polygon{Points=[new(x-17,y),new(x,y-17),new(x+17,y),new(x,y+17)],
                        Fill=Ink("Input"),Stroke=colour,StrokeThickness=5});
            }
            foreach(int x in new[]{20,440})
                diagram.Children.Add(new Polygon{Points=[new(x-20,80),new(x,60),new(x+20,80),new(x,100)],
                    Stroke=Ink("Gold"),Fill=Ink("NavActive"),StrokeThickness=6});
            intro.Children.Add(diagram);
            intro.Children.Add(new TextBlock{Text="Plan a path through the trial",FontSize=46,HorizontalAlignment=HorizontalAlignment.Center,
                FontFamily=(System.Windows.Media.FontFamily)FindResource("SerifFont"),Foreground=Ink("Gold")});
            var info=Text("Choose a destination, avoid risky rooms and check which branches still reach the exit.","Muted",29);
            info.TextAlignment=TextAlignment.Center;
            info.Margin=new Thickness(10,22,10,0);
            intro.Children.Add(info);
            Pin(intro,180,176);
            Tools.Children.Add(ActionButton("Try example floor",()=>Shape(Floor.Example())));
        }
        DrawGraph(floor,route,false);
        // Fit a short route to the viewport. Keep physical coordinates for tracing and placement.
        if(hasMap && !_showTrace && _mode is not ("add" or "move"))
        {
            double left=floor.Rooms.Min(r=>r.X),right=floor.Rooms.Max(r=>r.X);
            double top=floor.Rooms.Min(r=>r.Y),bottom=floor.Rooms.Max(r=>r.Y);
            Board.Width=Math.Max(700,right-left+130);
            Board.Height=Math.Max(400,bottom-top+130);
            var offset=new System.Windows.Media.TranslateTransform((Board.Width-right-left)/2,(Board.Height-top-bottom)/2);
            foreach(UIElement child in Board.Children) child.RenderTransform=offset;
        }
        SideTitle.Text=selected==null?"Plan your route":"Room "+selected.Code;
        if(selected==null)
        {
            Side.Children.Add(Text("Select a room to set your location, choose a target or avoid it."));
            Side.Children.Add(Text("The map counts distinct rooms. Two branches that merge share the same destination.","Muted"));
            Side.Children.Add(Text("Each floor is saved separately for this character. Start a new trial when you change runs.","Muted"));
        }
        else DescribeRoom(floor,selected,route);
        var avoided=floor.Rooms.Where(n=>floor.Avoid.Contains(n.Id)).Select(n=>n.Code).ToArray();
        if(avoided.Length>0) Side.Children.Add(Text("Avoiding   "+string.Join(", ",avoided),"Danger"));
        if(route.Required.Count>0) Side.Children.Add(Text("Required on this map   "+string.Join(", ",floor.Rooms
            .Where(n=>route.Required.Contains(n.Id)).OrderBy(n=>n.X).Select(n=>n.Code)),"Success"));
    }

    private void DrawGraph(Floor floor,Route route,bool scanning)
    {
        foreach(var edge in floor.Links)
        {
            var a=floor.Find(edge.From)!;
            var b=floor.Find(edge.To)!;
            var line=new Line{X1=a.X,Y1=a.Y,X2=b.X,Y2=b.Y,StrokeThickness=scanning?4:6,
                Stroke=Ink(edge.Provisional?"Pending":route.Paths.Contains(edge)?"Success":"GoldDim"),
                IsHitTestVisible=false};
            if(edge.Provisional) line.StrokeDashArray=[2,2];
            Board.Children.Add(line);
        }
        foreach(var r in floor.Rooms)
        {
            bool avoid=floor.Avoid.Contains(r.Id);
            bool target=floor.Target==r.Id;
            bool current=floor.Current==r.Id;
            string state=avoid?"Avoid":current?"Current":target?"Target":r.Exit?"Exit":r.Entrance?"Start":"";
            bool viable=route.Viable.Contains(r.Id);
            var border=Ink(avoid?"Danger":target?"Gold":viable?"Success":"GoldDim");
            if(scanning)
            {
                Pin(new Border{Width=92,Height=92,BorderThickness=new Thickness(4),BorderBrush=Ink("Success"),
                    IsHitTestVisible=false},r.X-46,r.Y-46);
                continue;
            }
            var body=new StackPanel();
            void Label(string value,string color,int size)
            {
                var t=Text(value,color,size);
                t.TextAlignment=TextAlignment.Center;
                t.Margin=new Thickness(0);
                body.Children.Add(t);
            }
            Label(state==""?r.Code:state,avoid?"Danger":viable?"Success":"Text",state==""?29:22);
            if(r.Tags.Length>0) Label(r.Tags[0].Split(' ')[0],"Gold",19);
            if(state!="") Label(r.Code,"Muted",20);
            var btn=Rich(body,()=>SelectRoom(r),r.Code+" "+state+" "+string.Join(", ",r.Tags));
            btn.Tag=r;
            btn.Width=btn.Height=92;
            btn.Padding=new Thickness(1);
            btn.BorderBrush=border;
            btn.Background=Ink(_room==r.Id?"NavActive":"Panel");
            string summary=Connections(floor,r.Id,route);
            btn.ToolTip=r.Code+"   "+string.Join(" · ",r.Tags)+"\n"+summary;
            btn.MouseEnter+=(_,_)=>Caption.Text=r.Code+"   ·   "+summary;
            string restore=Caption.Text;
            btn.MouseLeave+=(_,_)=>Caption.Text=restore;
            Pin(btn,r.X-46,r.Y-46);
            if(_room==r.Id || target || current || avoid || viable)
                Pin(new Border{Width=94,Height=94,BorderThickness=new Thickness(_room==r.Id?5:3),
                    BorderBrush=_room==r.Id?Ink("Gold"):border,IsHitTestVisible=false},r.X-47,r.Y-47);
        }
    }

    private static string Connections(Floor floor,int id,Route route)
    {
        int direct=floor.Links.Count(l=>l.From==id && !l.Provisional);
        int reachable=route.Downstream[id].Count;
        return $"{direct} confirmed {(direct==1?"exit":"exits")}   ·   {reachable} reachable {(reachable==1?"room":"rooms")}";
    }

    private void DescribeRoom(Floor floor,Room room,Route route)
    {
        int id=room.Id;
        var active=floor.Current==id;
        var target=floor.Target==id;
        var avoided=floor.Avoid.Contains(id);
        var choices=new WrapPanel();
        void Option(string caption,bool isOn,Floor next,bool allowed)
        {
            var option=ActionButton(caption,()=>Shape(next,false),isOn);
            option.IsEnabled=allowed;
            choices.Children.Add(option);
        }
        Option("Current",active,floor with {Current=active?null:id},!avoided);
        Option("Target",target,floor with {Target=target?null:id},!avoided);
        Option("Avoid",avoided,floor with {Avoided=avoided?floor.Avoid.Where(i=>i!=id).ToArray():[..floor.Avoid,id]},!target&&!active);
        Side.Children.Add(choices);
        Side.Children.Add(Text(Connections(floor,id,route),"Muted",13));
        if(!floor.Locked)
        {
            var edit=new WrapPanel();
            edit.Children.Add(ActionButton("Entrance",()=>Shape(floor.Set(room with {Entrance=!room.Entrance})),room.Entrance));
            edit.Children.Add(ActionButton("Exit",()=>Shape(floor.Set(room with {Exit=!room.Exit})),room.Exit));
            Side.Children.Add(edit);
            foreach(var link in floor.Links.Where(p=>p.From==id))
            {
                var next=floor.Find(link.To)!;
                var row=new WrapPanel();
                if(link.Provisional) row.Children.Add(ActionButton("Confirm "+next.Code,()=>Shape(floor.Connect(id,next.Id))));
                row.Children.Add(ActionButton((link.Provisional?"Reject ":"Unlink ")+next.Code,()=>Shape(floor.Reject(link))));
                Side.Children.Add(row);
            }
        }
        Side.Children.Add(Text("Room details","Gold",16));
        if(room.Tags.Length==0) Side.Children.Add(Text("Unknown. Add only what the map reveals.","Muted"));
        foreach(var tag in room.Tags)
        {
            if(RoomGuide.Find(tag) is not {} info) continue;
            Side.Children.Add(ActionButton(tag+"   ×",()=>TagRoom(room,info)));
            Side.Children.Add(Text(info.Objective));
            Side.Children.Add(Text(info.Caution,"Muted",13));
        }
        Side.Children.Add(ActionButton("Choose room details…",()=>Switch(TrialTab.Reference)));
    }
}
