using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Interop;
using Poe2BuildSync.Services;
using Poe2BuildSync.Trading;
using Forms=System.Windows.Forms;

namespace Poe2BuildSync;

public partial class MainWindow
{
    private void SetTradingKeys(TradingView trading)
    {
        trading.PanelKey=Shortcut(OverlayAction.TradePanel);
        trading.FlipPage.ScanKey.Text=trading.PanelKey;
        trading.ItemKey=Shortcut(OverlayAction.TradeItem);
        trading.CompanionTab.ToolTip=$"Press {trading.PanelKey} in PoE2 to open the trading sidebar.";
    }
    private void ConnectTrading(ItemAnalysisOverlay overlay)
    {
        var trading=overlay.Trading;
        SetTradingKeys(trading);
        trading.Resized+=overlay.ReflowTrading;
        trading.ValidationRequested+=async ()=>
        {
            if (_exiting || _changingProfile || trading.Touring || !trading.IsVisible) return;
            var game=overlay.ResolveGameWindow();
            if (game==IntPtr.Zero)
            {
                trading.PanelMessage("Bring PoE2 on screen, then choose Validate in game.");
                return;
            }
            var source=new WindowInteropHelper(DesktopHost.Children.Contains(trading)?this:overlay).Handle;
            overlay.PresentTrading(ActiveProfile.Id,ActiveProfile.Name,_settings.EffectiveLeague,game,
                trading.BeginValidation,tour:false);
            try
            {
                await ItemAnalysisHotkey.FocusGameAsync(source,game,_overlayLifetime.Token);
                if (!_settings.ToursDisabled && trading.IsVisible && trading.Scanning && !overlay.Guide.Active)
                    GuideTrading(overlay.Guide,trading);
            }
            catch(OperationCanceledException) { }
        };
        trading.ForgetMarks+=()=>
        {
            var game=overlay.ResolveGameWindow();
            if (game==IntPtr.Zero) {trading.PanelMessage("Open PoE2 to reset checks for its window size.");return;}
            try
            {
                var size=ItemAnalysisOverlay.ClientArea(game).Size;
                if (TradePanels.Local.Configured(size)) TradePanels.Local.Reset(size);
                trading.PanelMessage("Screen checks removed for this window size.");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {trading.PanelMessage("Could not remove the saved screen checks.");}
        };
        int transfer=0;
        trading.IsVisibleChanged+=(_,_)=>transfer++;
        trading.SendToGame+=async action=>
        {
            if (_exiting || !overlay.IsVisible || !trading.IsVisible || !trading.InGame || !trading.Compact) return;
            int request=++transfer;
            var clipboard=ItemAnalysisHotkey.ClipboardVersion;
            var game=overlay.DashboardAnchor;
            var mode=trading.Mode;
            var source=new WindowInteropHelper(overlay).Handle;
            bool Current()=>request==transfer && !_exiting && !_changingProfile && overlay==_analysisOverlay &&
                overlay.IsVisible && trading.IsVisible && trading.InGame && trading.Compact && trading.Mode==mode &&
                overlay.DashboardAnchor==game && clipboard!=0 && clipboard==ItemAnalysisHotkey.ClipboardVersion;
            try
            {
                if (Current() && ItemAnalysisHotkey.IsGameWindow(game) &&
                    (ItemAnalysisHotkey.IsForeground(game) ||
                     await ItemAnalysisHotkey.FocusGameAsync(source,game,_overlayLifetime.Token)) &&
                    await ItemAnalysisHotkey.SendTradeInputAsync(game,action,Current,_overlayLifetime.Token)) return;
                if (request==transfer && trading.Mode==mode)
                    trading.PanelMessage(clipboard!=ItemAnalysisHotkey.ClipboardVersion
                        ? "Clipboard changed. Click the item or amount again."
                        : "Copied only. Focus PoE2 and paste manually.");
            }
            catch (OperationCanceledException) { }
        };
    }

    private async void OpenTradeShortcut(IntPtr foreground,bool item,bool held)
    {
        if (_capturingItem || _exiting || _changingProfile || !ItemAnalysisHotkey.IsForeground(foreground)) return;
        var overlay=GetOverlay();
        bool own=overlay.OwnsWindow(foreground);
        var game=own ? overlay.ResolveGameWindow() : foreground;
        if (!ItemAnalysisHotkey.IsGameWindow(game)) return;
        var trading=overlay.Trading;
        if (trading.Touring) return;
        if (trading.IsVisible && trading.InGame && trading.Scanning)
        {
            if (!item && !overlay.Guide.Active && !overlay.Wheel.IsVisible && overlay.DashboardAnchor==game)
                await ReadExchange(overlay,game,foreground);
            return;
        }
        var profile=ActiveProfile;
        var league=_settings.EffectiveLeague;
        var request=trading.TakeRequest();
        var mode=trading.Mode;
        bool current=trading.IsVisible && trading.Compact;
        var pointer=Forms.Cursor.Position;
        bool pricing=item && current && trading.InGame && overlay.DashboardAnchor==game && !trading.PointerCard &&
            mode==TradePanel.Sell && !held && !overlay.Guide.Active && !overlay.Wheel.IsVisible &&
            ItemAnalysisHotkey.OverGame(game,pointer);
        _capturingItem=true;
        _scan.Cancel();
        try
        {
            var token=_overlayLifetime.Token;
            if (own && !await ItemAnalysisHotkey.FocusGameAsync(foreground,game,token)) return;
            if (overlay.IsVisible)
            {
                overlay.Guide.Stop();
                overlay.Dismiss();
                await Task.Delay(60,token);
            }
            bool Ready()=>!_exiting && !_changingProfile && _analysisOverlay==overlay && !overlay.IsVisible &&
                profile.Id==_settings.ActiveProfileId && league==_settings.EffectiveLeague &&
                ItemAnalysisHotkey.IsForeground(game) && ItemAnalysisHotkey.IsGameWindow(game);
            if (!Ready()) return;
            Action show;
            if (item)
            {
                var raw=await ItemAnalysisHotkey.CopyItemTextAsync(game,token);
                var copiedAt=Environment.TickCount64;
                var version=ItemAnalysisHotkey.ClipboardVersion;
                MerchantEditor? OpenEditor(Ask original)
                {
                    if (!Ready() || Environment.TickCount64-copiedAt>1000 || version==0 ||
                        version!=ItemAnalysisHotkey.ClipboardVersion || !ItemAnalysisOverlay.ClientArea(game).Contains(pointer))
                        return null;
                    bool Live()=>!_exiting && !_changingProfile && _analysisOverlay==overlay &&
                        overlay.IsVisible && overlay.DashboardAnchor==game && profile.Id==_settings.ActiveProfileId &&
                        league==_settings.EffectiveLeague && trading.IsVisible && trading.InGame && trading.PointerCard &&
                        trading.Mode==TradePanel.Sell && !overlay.Guide.Active && !overlay.Wheel.IsVisible;
                    return _analysisHotkey?.OpenMerchantEditor(game,new WindowInteropHelper(overlay).Handle,
                        pointer,original,Live,token);
                }
                show=()=>trading.Hover(raw,held,pricing ? OpenEditor : null);
            }
            else
            {
                try {show=CheckTradePanel(trading,game,mode,request);}
                catch (Exception ex) when (ex is IOException or InvalidOperationException or JsonException or
                    UnauthorizedAccessException or ExternalException or ArgumentException)
                {
                    var error=ex is InvalidOperationException ? ex.Message : "Screen check unavailable. Choose the tab manually.";
                    show=()=>trading.OpenSide(mode,error);
                }
            }
            if (!Ready()) return;
            overlay.PresentTrading(profile.Id,profile.Name,league,game,show,
                tour:!item && request==TradeRead.Open && !current);
        }
        catch (OperationCanceledException) { }
        finally { _capturingItem=false; }
    }

    private async Task ReadExchange(ItemAnalysisOverlay overlay,IntPtr game,IntPtr source)
    {
        var view=overlay.Trading.FlipPage;
        int session=view.ScanSession;
        bool Current()=>!_exiting && !_changingProfile && overlay==_analysisOverlay && overlay.IsVisible &&
            view.IsVisible && view.Scanning && view.ScanSession==session && overlay.DashboardAnchor==game;
        var token=_overlayLifetime.Token;
        _capturingItem=true;
        bool reading=false;
        try
        {
            if (source!=game && !await ItemAnalysisHotkey.FocusGameAsync(source,game,token)) return;
            if (!Current() || !ItemAnalysisHotkey.IsForeground(game)) return;
            var area=ItemAnalysisOverlay.ClientArea(game);
            view.ScanMessage("Reading Currency Exchange…");
            reading=true;
            var names=view.ScanNames();
            var opacity=overlay.Opacity;
            System.Drawing.Bitmap frame;
            try
            {
                overlay.Opacity=0;
                await Task.Delay(70,token);
                if (!Current() || !ItemAnalysisHotkey.IsForeground(game) || !ItemAnalysisHotkey.IsGameWindow(game) ||
                    area!=ItemAnalysisOverlay.ClientArea(game)) return;
                frame=TradePanels.Capture(area);
            }
            finally { overlay.Opacity=opacity; }
            using (frame)
            {
                if (!Current() || !ItemAnalysisHotkey.IsForeground(game) || area!=ItemAnalysisOverlay.ClientArea(game)) return;
                var at=DateTimeOffset.UtcNow;
                var offer=await Task.Run(()=>ExchangeReader.Read(frame,names,token),token);
                if (Current() && ItemAnalysisHotkey.IsForeground(game) && area==ItemAnalysisOverlay.ClientArea(game))
                {
                    reading=false;
                    view.ReadOffer(offer,at);
                }
            }
        }
        catch(OperationCanceledException) { }
        catch(InvalidOperationException ex) { reading=false; if (Current()) view.ScanMessage(ex.Message); }
        catch(Exception ex) when (ex is IOException or UnauthorizedAccessException or ExternalException or
            ArgumentException or Tesseract.TesseractException or DllNotFoundException or InvalidDataException)
        {
            reading=false;
            if (Current()) view.ScanMessage("Can’t read the exchange. Keep PoE2 visible or enter the price under View routes.");
        }
        finally
        {
            _capturingItem=false;
            if (Current() && reading)
                view.ScanMessage("Screen changed. Focus Currency Exchange and scan again.");
        }
    }

    private static Action CheckTradePanel(TradingView trading,IntPtr game,TradePanel mode,TradeRead request)
    {
        var bounds=ItemAnalysisOverlay.ClientArea(game);
        var checks=TradePanels.Local;
        if (request==TradeRead.Open && !checks.Configured(bounds.Size))
            return ()=>trading.OpenSide(mode,"Choose a tab or use Screen setup to recognize it next time.");
        var point=Forms.Cursor.Position;
        point.Offset(-bounds.Left,-bounds.Top);
        if (!ItemAnalysisHotkey.IsForeground(game)) throw new InvalidOperationException("Focus PoE2 and try again.");
        using var frame=TradePanels.Capture(bounds);
        if (!ItemAnalysisHotkey.IsForeground(game) || bounds!=ItemAnalysisOverlay.ClientArea(game))
            throw new InvalidOperationException("The game window moved. Try again.");
        if (request==TradeRead.Learn)
        {
            checks.Register(mode,frame,point);
            return ()=>trading.OpenSide(mode,$"{mode} title saved. Press {trading.PanelKey} to check the panel.");
        }
        if (request==TradeRead.Receipt)
        {
            var receipt=TradePanels.Receipt(frame,point);
            return ()=>trading.ReviewReceipt(receipt);
        }
        return checks.Check(frame) is {} match
            ? ()=>trading.OpenSide(match)
            : ()=>trading.OpenSide(mode,"No unique screen match. Check the selected tab or learn the heading again.");
    }
}
