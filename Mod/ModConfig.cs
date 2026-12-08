using StardewModdingAPI;
using StardewModdingAPI.Utilities;

namespace ValleyFinder;

public class ModConfig
{
    public KeybindList OpenMenuKey { get; set; } = KeybindList.Parse("F7");
    public KeybindList StopTrackingKey { get; set; } = KeybindList.Parse("F9");

    // Twitch
    public string TwitchChannel { get; set; } = "";
    public bool RequireTwitch { get; set; } = true;
    public bool ChatCommandsEnabled { get; set; } = true;
    public bool ShowChatCards { get; set; } = true;
    /// <summary>Who can move the on-screen arrow with !track: Everyone, Mods or Off.</summary>
    public string WhoCanTrack { get; set; } = "Mods";
    public int ViewerCooldownSeconds { get; set; } = 20;

    // on screen
    public bool ShowHudButton { get; set; } = true;
    public bool ShowTodayWidget { get; set; } = true;
    public bool ShowPictures { get; set; } = true;

    // Stardew's own interface (hex RRGGBB, empty = leave it as it is)
    public string GameMenuColour { get; set; } = "";
    public string GameHudColour { get; set; } = "";

    // the finder window's colours (hex RRGGBB)
    public string Theme { get; set; } = "Neon Purple";
    public string PanelColour { get; set; } = "1A1230";
    public string AccentColour { get; set; } = "B061FF";
    public string TextColour { get; set; } = "F4EEFF";
}
