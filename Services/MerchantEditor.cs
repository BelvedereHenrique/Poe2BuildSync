using System.Runtime.InteropServices;
using System.Windows.Threading;
using Poe2BuildSync.Trading;
using Point=System.Drawing.Point;

namespace Poe2BuildSync.Services;

internal enum PriceResult { Canceled, Filled, Submitted }

// One freshly copied listing, one price click and an optional separate currency click.
// A saved listing or a manually entered price never gets an editor.
internal sealed class MerchantEditor(Ask original,Func<Task<bool>> focus,Func<bool> ready,
    Func<string,bool> replace,Func<bool> confirm,Action? detach=null,Func<ushort,bool>? navigate=null,
    Func<string,bool>? highlighted=null) : IDisposable
{
    internal const string SubmissionEvidence="Submitted via the PoE2 price editor. Acceptance was not verified.";
    private bool _used;
    private bool _closed;
    private readonly long _started=Environment.TickCount64;
    internal bool Active=>!_closed && Environment.TickCount64-_started<30000;
    internal bool Available=>!_used && Active;
    internal event Action? Invalidated;
    internal Suggestion? CurrencyChoice {get;private set;}
    private bool _switchStarted;

    // Zero-based rows in the PoE2 merchant selector. Greater and Perfect orbs
    // occupy their own rows. Navigate relative to the copied price, never a screen position.
    internal static int? CurrencySteps(string from,string to)
    {
        static int? Row(string unit)=>unit switch
        {
            "Ex"=>0, "Div"=>3, "Chaos"=>4, "Alch"=>7, "Annul"=>8, "Regal"=>9, "Vaal"=>19,
            _=>null
        };
        return from==to ? null : Row(to)-Row(from);
    }

    internal static bool Eligible(TradePanel mode,bool held,bool live,Ask? price)=>
        live && !held && mode==TradePanel.Sell && price is {Valid:true,Lot:1};

    internal async Task<PriceResult> ApplyAsync(Suggestion choice)
    {
        if (!Available) return PriceResult.Canceled;
        _used=true;
        var next=choice.Price;
        bool same=next.Unit==original.Unit;
        bool Current()=>Active && choice.Quote is not {Current:false} && ready();
        if (!next.Valid || next.Lot!=1 || original.Lot!=1 || next.Negotiable!=original.Negotiable ||
            decimal.Truncate(next.Amount)!=next.Amount || choice.Equivalent>=original.Amount ||
            (same ? choice.Quote!=null || next.Amount>=original.Amount :
                choice.Quote==null || choice.Quote.From!=original.Unit || choice.Quote.To!=next.Unit))
            return PriceResult.Canceled;
        if (!await focus() || !Current() || !replace(next.AmountText)) return PriceResult.Canceled;
        if (!same)
        {
            if (navigate!=null && CurrencySteps(original.Unit,next.Unit)!=null && Current()) CurrencyChoice=choice;
            return PriceResult.Filled;
        }
        // Allow the game's text box to process the replacement before accepting it.
        await Task.Delay(65);
        return Current() && confirm() ? PriceResult.Submitted : PriceResult.Filled;
    }

    // Invoked only by the explicit Switch button. Tab may fail to reach the list.
    // Accept one highlighted row only. A second Enter would submit the listing.
    internal async Task<bool> SwitchCurrencyAsync()
    {
        if (_switchStarted || !Active || navigate==null || CurrencyChoice is not {} choice ||
            CurrencySteps(original.Unit,choice.Price.Unit) is not int steps) return false;
        _switchStarted=true;
        bool Current()=>Active && choice.Quote is {Current:true} && ready();
        if (choice.Quote is not {Current:true} || !await focus() || !Current() || !navigate(0x09)) return false;
        // PoE2 takes a moment to transfer keyboard focus to the list.
        await Task.Delay(600);
        ushort arrow=steps<0 ? (ushort)0x26 : (ushort)0x28;
        for (int i=0;i<Math.Abs(steps);i++)
        {
            if (i!=0) await Task.Delay(100);
            if (!Current() || !navigate(arrow)) return false;
        }
        await Task.Delay(150);
        if (!Current() || highlighted?.Invoke(choice.Price.Unit)!=true) return false;
        // Let pending user input invalidate the edit before sending the final key.
        await Task.Yield();
        return Current() && navigate(0x0D);
    }

    internal void Invalidate()
    {
        if (_closed) return;
        Dispose();
        Invalidated?.Invoke();
    }
    public void Dispose()
    {
        if (_closed) return;
        _closed=true;
        detach?.Invoke();
    }
}

internal sealed partial class ItemAnalysisHotkey
{
    private static readonly IntPtr PriceClickTag=new(0x574D5052);
    [StructLayout(LayoutKind.Sequential)]
    private struct PriceMouseEvent
    {
        public Point Point;
        public uint MouseData,Flags,Time;
        public IntPtr ExtraInfo;
    }

    private MerchantEditor? _priceWatch;
    private IntPtr _priceOverlay;
    private IntPtr _mouseHandle;
    private KeyboardHook? _mouseCallback;
    private DispatcherTimer? _priceExpiry;
    private bool _interrupted;

    // Observe only while the price popup is live. A click outside Waymark could
    // change the currency, close the dialog or select another item. Never block input.
    private IntPtr PriceMouse(int code,IntPtr message,IntPtr data)
    {
        if (code==0 && _priceWatch!=null && message.ToInt32() is 0x201 or 0x204 or 0x207 or 0x20A or 0x20B or 0x20E)
        {
            var input=Marshal.PtrToStructure<PriceMouseEvent>(data);
            if (input.ExtraInfo!=PriceClickTag)
            {
                var target=WindowFromPoint(input.Point);
                if (target!=_priceOverlay && GetAncestor(target,3)!=_priceOverlay) InvalidatePriceWatch();
            }
        }
        return CallNextHookEx(IntPtr.Zero,code,message,data);
    }
    private void InvalidatePriceWatch()
    {
        if (_interrupted || _priceWatch is not {} watch) return;
        _interrupted=true;
        dispatcher.BeginInvoke(watch.Invalidate);
    }
    private void EndPriceWatch()
    {
        _priceExpiry?.Stop();
        _priceExpiry=null;
        _priceWatch=null;
        _priceOverlay=IntPtr.Zero;
        if (_mouseHandle!=IntPtr.Zero && UnhookWindowsHookEx(_mouseHandle)) _mouseHandle=IntPtr.Zero;
    }

    internal static bool OverGame(IntPtr game,Point point)=>
        game!=IntPtr.Zero && GetAncestor(WindowFromPoint(point),2)==game;

    internal MerchantEditor? OpenMerchantEditor(IntPtr game,IntPtr overlay,Point point,Ask price,
        Func<bool> current,CancellationToken token)
    {
        if (_hook==IntPtr.Zero || game==IntPtr.Zero || overlay==IntPtr.Zero || price is not {Valid:true,Lot:1} ||
            token.IsCancellationRequested || !TradeReady(game) || !HasGameExecutable(game,false)) return null;
        _priceWatch?.Invalidate();
        _mouseCallback??=PriceMouse;
        if (_mouseHandle==IntPtr.Zero)
            _mouseHandle=SetWindowsHookEx(14,_mouseCallback,GetModuleHandle(null),0);
        if (_mouseHandle==IntPtr.Zero) return null;
        // Never move the pointer back to a remembered coordinate or click through another window.
        if (System.Windows.Forms.Cursor.Position!=point || !OverGame(game,point) ||
            IsDown(1) || IsDown(2) || IsDown(4) || !TradeReady(game))
        { EndPriceWatch(); return null; }
        Input[] click=[new(){Data=new(){Mouse=new(){Flags=0x0008,ExtraInfo=PriceClickTag}}},
                       new(){Data=new(){Mouse=new(){Flags=0x0010,ExtraInfo=PriceClickTag}}}];
        if (SendInput(2,click,Marshal.SizeOf<Input>())!=2) {EndPriceWatch();return null;}

        _priceOverlay=overlay;
        _interrupted=false;
        uint clipboard=0;
        bool Valid()=>!token.IsCancellationRequested && !_interrupted && current() &&
            game!=IntPtr.Zero && (clipboard==0 || ClipboardVersion==clipboard);
        async Task<bool> Focus()
        {
            if (!Valid() || !IsGameWindow(game)) return false;
            if (!IsForeground(game) && !await FocusGameAsync(overlay,game,token)) return false;
            await Task.Delay(100,token);
            return Valid();
        }
        bool Ready()=>Valid() && TradeReady(game) && !IsDown(1) && !IsDown(2);
        bool Replace(string amount)
        {
            try
            {
                System.Windows.Clipboard.SetText(amount);
                clipboard=ClipboardVersion;
                return clipboard!=0 && Ready() && SendControlKeys("AV");
            }
            catch (ExternalException) { return false; }
        }
        bool Press(ushort key)
        {
            Input[] keys=[KeyInput(key),KeyInput(key,up:true)];
            return Ready() && SendInput(2,keys,Marshal.SizeOf<Input>())==2;
        }
        bool Highlighted(string unit)
        {
            var area=ItemAnalysisOverlay.ClientArea(game);
            try
            {
                // One transient frame for this Switch click. No polling, storage or retry.
                using var frame=TradePanels.Capture(area);
                return MerchantCurrencyMenu.Matches(frame,unit) && area==ItemAnalysisOverlay.ClientArea(game);
            }
            catch (Exception ex) when (ex is ExternalException or System.ComponentModel.Win32Exception or
                InvalidOperationException or ArgumentException or UnauthorizedAccessException)
            { return false; }
        }
        var editor=new MerchantEditor(price,Focus,Ready,Replace,()=>Press(0x0D),EndPriceWatch,Press,Highlighted);
        _priceWatch=editor;
        _priceExpiry=new DispatcherTimer {Interval=TimeSpan.FromSeconds(30)};
        _priceExpiry.Tick+=(_,_)=>editor.Invalidate();
        _priceExpiry.Start();
        return editor;
    }

    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr handle,uint flag);
}
