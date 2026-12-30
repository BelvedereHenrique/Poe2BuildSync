namespace Poe2BuildSync.Trials;

// English qualitative hints only. The client tooltip takes precedence over patch-dependent values.
internal sealed record RoomGuide(string Name,string Type,string Objective,string Caution,string Aliases="")
{
    internal const string Source="https://allthings.how/path-of-exile-2-trial-of-the-sekhemas/";
    internal const string Wiki="https://www.poe2wiki.net/wiki/Trial_of_the_Sekhemas";
    internal static readonly RoomGuide[] Entries=[
        new("Escape","Challenge","Deactivate each Death Crystal before the timer expires.",
            "Find the next crystal as you move. Fighting every pack costs time.","crystals timed"),
        new("Ritual","Challenge","Close the portals by defeating their ritual casters.",
            "Focus on the casters. New enemies can keep emerging while the portals are open.","portal"),
        new("Hourglass","Challenge","Activate the sand hourglass and survive the countdown.",
            "Leave space to move away from new waves.","survival timer"),
        new("Chalice","Challenge","Defeat the rare monsters to fill the chalice.",
            "Check rare modifiers before engaging. You can take your time.","rares"),
        new("Gauntlet","Challenge","Navigate the traps and open the way to the exit.",
            "Watch a trap cycle before crossing. Check side passages for switches.","levers"),
        new("Boss","Challenge","Defeat the floor guardian to finish this floor.",
            "Check your Honour and active afflictions before committing. Mark the exit separately.","guardian exit"),
        new("Sacred Water","Fountain","Collect Sacred Water for merchants and shrines.",
            "A large fountain offers more water. It does not refill Honour directly.","grand fountain"),
        new("Honour shrine","Shrine","Spend Sacred Water to restore Honour.",
            "Read the offer first. Some shrines add a boon or an affliction.","honor tabana"),
        new("Honour Orbala","Shrine","Restore Honour and receive a random boon.",
            "Check the Sacred Water cost and your missing Honour.","honor"),
        new("Honour Ahkeli","Shrine","Trade a new minor affliction for a larger Honour recovery.",
            "The extra affliction can affect later rooms.","honor"),
        new("Honour Galai","Shrine","Look for the wind blessing that restores Honour and changes your modifiers.",
            "The boon and the removed affliction are random.","honor wind"),
        new("Merchant","Vendor","Visit Balbala to spend Sacred Water on available offers.",
            "Leave enough water for any shrine you plan to use.","balbala shop vendor"),
        new("Key","Reward","Collect a key for a matching reward cache.",
            "The key type matters. A key and a cache are different rewards.","bronze silver gold"),
        new("Cache","Reward","Open a reward chest with the matching key.",
            "Check the reward type before using a scarce key.","chest"),
        new("Pledge","Reward","Review the offered changes to the trial.",
            "Check all trade-offs before accepting.","kochai"),
        new("Boon","Boon","Review the benefit shown in the tooltip.",
            "Check whether its benefit is conditional or limited in duration.","blessing"),
        new("Affliction","Affliction","Check the penalty applied on this branch.",
            "Mark the room Avoid if that penalty conflicts with your build.","minor major penalty")
    ];

    internal bool Matches(string query)=>string.Join(" ",Name,Type,Aliases,Objective,Caution)
        .Contains(query.Trim(),StringComparison.OrdinalIgnoreCase);
    internal static RoomGuide? Find(string key)=>Entries.FirstOrDefault(e=>e.Name==key);
}
