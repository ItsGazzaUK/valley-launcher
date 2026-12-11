using StardewModdingAPI;
using StardewModdingAPI.Utilities;

namespace ValleyFinder;

public class ModConfig
{
    public KeybindList OpenMenuKey { get; set; } = KeybindList.Parse("F7");
    public KeybindList StopTrackingKey { get; set; } = KeybindList.Parse("F9");

    // Place anywhere
    public KeybindList PlaceAnywhereKey { get; set; } = KeybindList.Parse("F6");
    public KeybindList TakeBackKey { get; set; } = KeybindList.Parse("MouseMiddle, Delete");

    // Customise tab (empty or 0 = as the game has it)
    public KeybindList PainterKey { get; set; } = KeybindList.Parse("F8");
    public string GameTextColour { get; set; } = "";
    public string WaterColour { get; set; } = "";
    public int ScreenFilter { get; set; }
    public bool HideHud { get; set; }
    /// <summary>0 half, 1 normal, 2 double, 3 quarter.</summary>
    public int DaySpeed { get; set; } = 1;
    public bool StopClock { get; set; }

    public KeybindList ThrowKey { get; set; } = KeybindList.Parse("G");
    public KeybindList SitKey { get; set; } = KeybindList.Parse("H");

    /// <summary>Hold to open the quick wheel.</summary>
    public KeybindList WheelKey { get; set; } = KeybindList.Parse("R");
    public List<string> WheelSlots { get; set; } = new() { "place", "ride", "sit", "home", "water", "butlers", "fish", "menu" };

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

    // boosts (off until turned on in the Boosts tab)
    public bool BoostsEnabled { get; set; }
    public bool EndlessEnergy { get; set; }
    public bool NoDamage { get; set; }
    public bool FreezeTime { get; set; }
    public bool FastFeet { get; set; }
    public bool BigMagnet { get; set; }
    public bool LuckyCharm { get; set; }
    public bool Fighter { get; set; }

    // Stardew's own interface (hex RRGGBB, empty = leave it as it is)
    public string GameMenuColour { get; set; } = "";
    public string GameHudColour { get; set; } = "";

    // the finder window's colours (hex RRGGBB)
    public string Theme { get; set; } = "Neon Purple";
    public string PanelColour { get; set; } = "1A1230";
    public string AccentColour { get; set; } = "B061FF";
    public string TextColour { get; set; } = "F4EEFF";
}
