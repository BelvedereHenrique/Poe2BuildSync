using Poe2BuildSync.Services;
using Poe2BuildSync.Trading;

namespace Poe2BuildSync;

public partial class MainWindow
{
    private LootWindow? _loot;
    private int _lootRequest;
    private bool _openingStash;

    private void CloseLoot()
    {
        _lootRequest++;
        _openingStash=false;
        _loot?.Close();
    }

    private async void ShowLoot(IntPtr foreground,bool rewards)
    {
        if (_capturingItem || _exiting || _changingProfile || !ItemAnalysisHotkey.IsForeground(foreground)) return;
        var previous=_loot;
        bool own=previous?.Owns(foreground)==true;
        bool overlay=_analysisOverlay?.OwnsWindow(foreground)==true;
        var game=own ? previous!.Game : overlay ? _analysisOverlay!.ResolveGameWindow() : foreground;
        if(!ItemAnalysisHotkey.IsGameWindow(game)) return;
        int request=++_lootRequest;
        _openingStash=!rewards;
        var token=_overlayLifetime.Token;
        try
        {
            if ((own || overlay) && !await ItemAnalysisHotkey.FocusGameAsync(foreground,game,token)) return;
            if(request!=_lootRequest) return;
            var hideOnly=!rewards && previous?.View.IsRewards==false;
            previous?.Close();
            if(hideOnly) return;
            bool needDelay=previous!=null || _analysisOverlay?.IsVisible==true;
            if(_analysisOverlay is {IsVisible:true} active)
            {
                active.Guide.Stop();
                active.Dismiss();
            }
            if(needDelay) await Task.Delay(85,token);
            if(request!=_lootRequest || _exiting || _changingProfile || !ItemAnalysisHotkey.IsForeground(game)) return;
            var area=ItemAnalysisOverlay.ClientArea(game);
            if(area.Height<480 || area.Width<area.Height)
                throw new InvalidOperationException("Keep the full game panel visible.");
            using var frame=TradePanels.Capture(area);
            if(!ItemAnalysisHotkey.IsForeground(game) || ItemAnalysisOverlay.ClientArea(game)!=area) return;
            var window=new LootWindow(game,area,_settings);
            _loot=window;
            ConnectPanelToolbar(window.Toolbar,window,game);
            window.Closed+=(_,_)=>{if(_loot==window)_loot=null;};
            window.Guide.SkipAll+=DisableGuidance;
            window.View.Open(_settings.EffectiveLeague,Shortcut(OverlayAction.Stash),Shortcut(OverlayAction.Rewards),true,rewards);
            window.Toolbar.Highlight(rewards ? ToolPage.Rewards : ToolPage.Loot);
            window.View.Accept(new Bitmap(frame));
            window.Present();
            if(!_settings.ToursDisabled)
                window.View.StartTour(window.Guide,_settings.ReduceMotion);
        }
        catch(OperationCanceledException) when(token.IsCancellationRequested){}
        catch(Exception ex)
        {
            if(request!=_lootRequest) return;
            CloseLoot();
            Loot.LootFiles.Log("Opening stash or rewards "+ex.GetType().Name);
            SetStatus("Couldn’t read the game panel. Try a full screenshot in Stash & rewards.");
        }
        finally { if(request==_lootRequest) _openingStash=false; }
    }
}
