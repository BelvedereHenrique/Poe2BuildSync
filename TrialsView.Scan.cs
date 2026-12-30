using Poe2BuildSync.Trials;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Point=System.Windows.Point;
using Colors=Poe2BuildSync.Trials.Colors;
using Image=System.Windows.Controls.Image;

namespace Poe2BuildSync;

public partial class TrialsView
{
    private FloorReader? _reader;
    private Floor _suggested=Floor.Empty;
    private Colors _samples=new();
    private ImageSource? _trace,_header;
    private int _mask;
    private bool _showTrace;

    private void ImportMap()
    {
        if(ScanGame!=null){ScanGame();return;}
        var dialog=new Microsoft.Win32.OpenFileDialog{Filter="Full game screenshots|*.jpg;*.jpeg;*.png;*.bmp"};
        if(dialog.ShowDialog()!=true)return;
        try
        {
            using var frame=new Bitmap(dialog.FileName);
            ReadFrame(frame);
        }
        catch(Exception ex) when(ex is IOException or ArgumentException or OutOfMemoryException or InvalidDataException or UnauthorizedAccessException)
        {Message("Choose a full, landscape screenshot of the trial map.");}
    }
    internal void ReadFrame(Bitmap frame)
    {
        if(Map.Locked){Message("Your map is locked. Unlock this floor before scanning.");return;}
        var source=new FloorReader(frame);
        ResetSelection();
        _tab=TrialTab.Floor;
        _reader=source;
        _samples=Data.Samples?.GetValueOrDefault(source.Viewport)??new();
        int w=(int)(frame.Height*5d/6);
        using var title=frame.Clone(new Rectangle((frame.Width-w)/2,0,w,(int)(frame.Height*5d/24)),System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        using var buffer=new MemoryStream();
        title.Save(buffer,System.Drawing.Imaging.ImageFormat.Png);
        buffer.Position=0;
        _header=BitmapFrame.Create(buffer,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
        Recognize();
        PageChanged?.Invoke();
    }
    private void Recognize()
    {
        _suggested=_reader!.Scan(_samples,Data.Number);
        Render();
    }
    private ImageSource FrameImage(int mask)=>BitmapSource.Create(FloorReader.Width,FloorReader.Height,96,96,
        PixelFormats.Bgr32,null,_reader!.View(_samples,mask),FloorReader.Width*4);

    private void DrawScan()
    {
        var detected=_suggested;
        int n=detected.Rooms.Length,m=detected.Links.Length;
        bool useful=n>=2 && m>0;
        Title.Text=$"Review floor {Data.Number}";
        Caption.Text=_mode switch
        {
            "room"=>"Click a bright part of a room border in the picture.",
            "path"=>"Click a narrow path between two rooms in the picture.",
            _=>useful?$"{n} possible rooms   ·   {m} possible paths. Compare the outlines with the screenshot.":
                "No reliable path found. Sample a room and a path, or trace the picture manually."
        };
        Help.Text="One frozen image. Only confirmed corrections and alignment colours are saved.";
        Legend.Text=_mask==0?"Green outlines mark detected rooms. Dashed links need review.":"Highlighted pixels match the selected sample.";
        Board.Background=new ImageBrush(FrameImage(_mask));
        if(_mode=="" && _mask==0) DrawGraph(detected,Route.Calculate(detected,true),true);
        SideTitle.Text="Check the map";
        if(_header!=null) Side.Children.Add(new Image{Source=_header,MaxHeight=80,Margin=new Thickness(0,0,0,10)});
        Side.Children.Add(Text("Verify the trial header and floor number. Cancel if a different screen is visible.","Muted",13));
        void SampleControls(bool room)
        {
            var name=room?"room":"path";
            int mask=room?1:2;
            var panel=new System.Windows.Controls.WrapPanel();
            panel.Children.Add(ActionButton("Pick "+name,()=>{
                _mask=0;
                SetMode(name);
            },_mode==name));
            panel.Children.Add(ActionButton("Mask",()=>{DismissPrompt();_mask=_mask==mask?0:mask;_mode="";Render();},_mask==mask));
            panel.Children.Add(ActionButton("Reset",()=>{
                DismissPrompt();
                _samples=room?_samples with {Room=null}:_samples with {Path=null};
                _mode="";
                _mask=0;
                Recognize();
            }));
            Side.Children.Add(panel);
            var pixel=room?_samples.Room:_samples.Path;
            Side.Children.Add(Text(pixel==null?"Automatic colour":$"Sample   #{pixel.Value & 0xFFFFFF:X6}","Muted",13));
        }
        SampleControls(true);
        SampleControls(false);
        Side.Children.Add(Text("Check your saved floor before replacing it. Undo can restore the previous map.","Muted",13));
        if(useful) Tools.Children.Add(ActionButton("Use detected map",()=>ApplyCapture(false),true));
        Tools.Children.Add(ActionButton("Trace manually",()=>ApplyCapture(true)));
        Tools.Children.Add(ActionButton("Cancel scan",()=>{ResetSelection();Render();}));
    }

    private void SampleClick(Point point)
    {
        if(_mode is not ("path" or "room")) return;
        int rgb=_reader!.Sample((int)point.X,(int)point.Y);
        _samples=_mode=="room"?_samples with {Room=rgb}:_samples with {Path=rgb};
        _mode="";
        _mask=0;
        DismissPrompt();
        Recognize();
    }

    private void ApplyCapture(bool manual)
    {
        Floor next=manual ? Floor.Empty with {Viewport=_reader!.Viewport} : _suggested.Reconcile(Map);
        void Apply()
        {
            _session.SetSamples(_reader!.Viewport,_samples);
            var image=FrameImage(0);
            ResetSelection();
            _trace=image;
            _showTrace=true;
            _mode=manual?"add":"";
            _session.SetMap(next);
            _preview=!manual;
            Render();
            PageChanged?.Invoke();
        }
        string action=Map.Rooms.Length==0?"Use this picture":next.Rooms.Length>0 && next.Rooms==Map.Rooms?
            "Update paths on the matching saved layout":"Replace the saved map and its route";
        Ask(action+$" for floor {Data.Number}? Check the trial header above.","Confirm floor",Apply);
    }
}
