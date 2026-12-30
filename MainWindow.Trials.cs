using Poe2BuildSync.Services;
using Poe2BuildSync.Trading;
using Poe2BuildSync.Trials;
using System.Windows.Interop;

namespace Poe2BuildSync;

public partial class MainWindow
{
    private TrialsWindow? _trialWindow;
    private TrialSession? _trialSession;
    private int _trialRequest;

    private TrialSession TrialsForCharacter()
    {
        var league=_settings.EffectiveLeague;
        if(_trialSession==null || _trialSession.Data.Profile!=ActiveProfile.Id || _trialSession.Data.League!=league)
            _trialSession=new TrialSession(ActiveProfile.Id,league,System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Poe2BuildSync","Trials"));
        return _trialSession;
    }

    private void OpenDesktopTrials()=>DesktopTrials.Open(TrialsForCharacter(),ActiveProfile.Name,
        Shortcut(OverlayAction.TrialRelic),Shortcut(OverlayAction.TrialMap),DesktopTrials.CurrentTab);

    private void ResetTrials()
    {
        CloseTrials();
        DesktopTrials.End();
        _trialSession=null;
        if(NavTrials.IsChecked==true) OpenDesktopTrials();
    }

    private void CloseTrials()
    {
        _trialRequest++;
        _trialWindow?.Close();
    }

    private async void ShowTrials(IntPtr foreground,bool relic)
    {
        if (_capturingItem || _exiting || _changingProfile || !ItemAnalysisHotkey.IsForeground(foreground)) return;
        var previous=_trialWindow;
        bool own=previous?.Owns(foreground)==true;
        bool overlay=_analysisOverlay?.OwnsWindow(foreground)==true;
        var game=own ? previous!.Game : overlay ? _analysisOverlay!.ResolveGameWindow() : foreground;
        if(!ItemAnalysisHotkey.IsGameWindow(game)) return;
        int request=++_trialRequest;
        var token=_overlayLifetime.Token;
        bool Stale()=>request!=_trialRequest || _exiting || _changingProfile || !ItemAnalysisHotkey.IsForeground(game);
        try
        {
            var mouse=System.Windows.Forms.Cursor.Position;
            if ((own || overlay) && !await ItemAnalysisHotkey.FocusGameAsync(foreground,game,token)) return;
            if(Stale()) return;
            bool needDelay=previous!=null || _loot!=null || _analysisOverlay?.IsVisible==true;
            previous?.Close();
            CloseLoot();
            if(_analysisOverlay is {IsVisible:true} active)
            {
                active.Guide.Stop();
                active.Dismiss();
            }
            if(needDelay) await Task.Delay(100,token);
            if(Stale()) return;
            var area=ItemAnalysisOverlay.ClientArea(game);
            if(area.Height<480 || area.Width<area.Height)
                throw new InvalidOperationException("Keep the full game panel visible.");
            var session=TrialsForCharacter();
            string? raw=null;
            if(relic)
            {
                _capturingItem=true;
                try { raw=await ItemAnalysisHotkey.CopyItemTextAsync(game,token,advanced:true); }
                finally { _capturingItem=false; }
            }
            if(Stale() || ItemAnalysisOverlay.ClientArea(game)!=area) return;
            using var frame=relic || session.Data.Map.Locked ? null : TradePanels.Capture(area);
            if(Stale() || ItemAnalysisOverlay.ClientArea(game)!=area) return;
            var window=new TrialsWindow(game,area,_settings);
            _trialWindow=window;
            ConnectPanelToolbar(window.Toolbar,window,game);
            window.Closed+=(_,_)=>{
                if(_trialWindow!=window) return;
                _trialWindow=null;
                if(!_exiting && !_changingProfile && NavTrials.IsChecked==true) OpenDesktopTrials();
            };
            window.Guide.SkipAll+=DisableGuidance;
            void Tour()=>window.View.StartTour(window.Guide,_settings.ReduceMotion);
            window.View.ReplayRequested+=Tour;
            window.View.PageChanged+=()=>{if(window.IsVisible && !_settings.ToursDisabled) Tour();};
            window.View.ScanGame=()=>ShowTrials(new WindowInteropHelper(window).Handle,false);
            window.View.Open(session,ActiveProfile.Name,Shortcut(OverlayAction.TrialRelic),Shortcut(OverlayAction.TrialMap),
                relic?TrialTab.Relics:TrialTab.Floor,true);
            if(relic) window.View.Receive(raw,Altar.Hover(area.Width,area.Height,mouse.X-area.X,mouse.Y-area.Y,session.Data.Inventory));
            else if(frame!=null) window.View.ReadFrame(frame);
            window.Present();
            if(!_settings.ToursDisabled) Tour();
        }
        catch(OperationCanceledException) when(token.IsCancellationRequested){}
        catch(Exception ex)
        {
            if(request!=_trialRequest) return;
            CloseTrials();
            Loot.LootFiles.Log("Opening Sekhemas "+ex.GetType().Name);
            SetStatus("Couldn’t open the trial overlay. Try a copied relic or screenshot in Sekhemas.");
        }
    }
}
