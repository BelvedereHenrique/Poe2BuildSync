using System.Windows;

namespace Poe2BuildSync;

public partial class CampaignView
{
    internal void StartTour(Spotlight guide, bool reduce)
    {
        if (_session == null || _confirm != null) return;
        guide.Stop();
        List<GuideStep> steps = [];
        void Tip(FrameworkElement element, string title, string body) => steps.Add(new(() => element, title, body));
        if (_tab == TrackingTab)
        {
            Tip(Identity, "Choose your character", "Enter your exact PoE2 name. Switch or add keeps a separate run. Rename keeps this one. Set a level here to see estimated XP.");
            Tip(LogOptions, "Follow new areas", "Choose logs\\Client.txt and confirm your current character. Only new entries count. Reconnect after switching characters. Disconnect and forget returns to manual controls.");
            Tip(Preferences, "Choose your detours", "Repeat run hides loot and league tasks. Review brings hidden objectives back into view. A shared group links confirmed league rewards across profiles in one PC league.");
            Tip(Return, "Check your next step", "Back to route shows your current objective. If you already passed it, use Sync and choose the correct visit.");
        }
        else if (_tab == GuideTab)
        {
            Tip(GuideFiles, "Edit a working copy", "Your draft starts as a copy of the active route. Reset it or import a Waymark JSON guide. Export shares the guide without your run or log.");
            if (Data.Draft != null)
            {
                Tip(DraftScroll, "Choose a stop", "Select an area, move steps up or down, or add a new visit. Keep the acts in order.");
                Tip(StepEditor, "Write the objective", "The next step sets the destination. Required tasks block Next until checked. Choose manual confirmation for a quest you need to verify.");
                Tip(Activate, "Check the checkpoint", "Review the proposed starting point. Activation archives the old run and starts fresh. If the current step is gone, your selected step becomes the proposed start.");
            }
            else Tip(DraftInfo, "Protect your run", "Copy active route after this tour. You can edit steps and see a preview before deciding to switch. Tracking waits while the editor is open.");
        }
        else if (_tab == SplitsTab)
        {
            Tip(Timing, "Time an attempt", "Start now, or connect the log and arm the first area. Hiding Campaign keeps timing. Pause to adjust missing seconds.");
            Tip(ActTable, "Read your splits", "Moving into the next act closes a split. Jumps leave missing acts blank. Best times use comparable finished runs.");
            Tip(New, "Keep your history", "New run archives this attempt. Finish the last route step first to record a complete run.");
            Tip(Csv, "Export your runs", "Save this character’s runs as CSV with UTC dates and active milliseconds.");
        }
        else
        {
            Tip(Directions, "Follow the next objective", $"Read the current area, task and destination. {_key} toggles this guide in PoE2. Required checkboxes can be completed in any order.");
            if (!_compact) Tip(Itinerary, "Preview the route", "Browse an area or switch acts. Return to current step restores the live view. Previewing never changes progress.");
            Tip(Actions, "Move at your pace", "Next confirms a step. Back previews the previous one. Sync lets you choose the correct visit to a repeated area and undo a jump.");
            Tip(ClockBar, "Time only when you want", "Start the timer to record act splits. Hiding keeps the clock running. Pause it before a break.");
            Tip(_compact ? CompactXp : Experience, "Check level efficiency", "Set a character level in desktop Tracking. The XP estimate uses a reference formula. The guide’s suggested level is a separate target.");
            if (!_compact) Tip(Setup, "Enable automatic progress", "Connect Client.txt in Tracking to advance on expected area entries. Optional rewards always need your confirmation. You can stay in manual mode.");
        }
        _isTouring = Session.Touring = true;
        void Ended()
        {
            guide.Ended -= Ended;
            if (_session == null) return;
            _isTouring = Session.Touring = false;
            Refresh();
        }
        guide.Ended += Ended;
        guide.Start(steps, reduce, this);
    }
}
