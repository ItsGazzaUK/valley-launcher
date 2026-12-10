using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;

namespace ValleyFinder;

/// <summary>
/// The look and feel settings from the Customise tab. Each one is applied while the game runs and the
/// original is put back when it is switched off, so none of them changes the game's files.
/// </summary>
public class Customise
{
    static readonly Color OriginalText = new(34, 17, 34);

    public static readonly (string Name, string Hex)[] TextColours =
    {
        ("Original", ""), ("Purple", "4B1F7A"), ("Pink", "9C1F5A"), ("Blue", "17407A"),
        ("Green", "1F5B2A"), ("Red", "7A1F1F"), ("White", "FFF8EE")
    };

    public static readonly (string Name, string Hex)[] WaterColours =
    {
        ("Original", ""), ("Pink", "FF78C8"), ("Purple", "9B5CFF"), ("Green", "3FD07A"),
        ("Red", "E04848"), ("Gold", "E8B830"), ("Dark", "202848")
    };

    public static readonly (string Name, Color Wash)[] Filters =
    {
        ("None", Color.Transparent), ("Sunset", new Color(255, 120, 40) * 0.16f), ("Pink dream", new Color(255, 105, 180) * 0.16f),
        ("Midnight", new Color(20, 30, 90) * 0.35f), ("Forest", new Color(40, 140, 70) * 0.15f), ("Frost", new Color(150, 210, 255) * 0.18f),
        ("Old film", new Color(120, 90, 40) * 0.25f)
    };

    public static readonly (string Name, float Speed)[] DaySpeeds = { ("Half speed", 0.5f), ("Normal", 1f), ("Double speed", 2f), ("Very slow", 0.25f) };

    public static readonly (string Name, string Value)[] Weathers = { ("Sunny", "Sun"), ("Rain", "Rain"), ("Storm", "Storm"), ("Windy", "Wind"), ("Snow", "Snow") };

    public static readonly (string Name, string Cue)[] Songs =
    {
        ("Spring", "spring1"), ("Summer", "summer1"), ("Fall", "fall1"), ("Winter", "winter1"), ("Saloon", "Saloon1"),
        ("Flower dance", "FlowerDance"), ("Wizard", "WizardSong"), ("Main theme", "MainTheme"), ("Silence", "none")
    };

    readonly Func<ModConfig> _config;
    bool _hidHud, _tintedText;
    GameLocation _watered;
    Color _waterBefore;

    public Customise(Func<ModConfig> config) => _config = config;

    /// <summary>Called every tick while a save is loaded.</summary>
    public void Update(int elapsedMilliseconds)
    {
        var config = _config();
        ApplyText(config);
        ApplyWater(config);

        if (config.HideHud)
        {
            Game1.displayHUD = false;
            _hidHud = true;
        }
        else if (_hidHud)
        {
            Game1.displayHUD = true;
            _hidHud = false;
        }

        // the clock counts milliseconds up to the next ten minutes, so add or take away from that
        var speed = DaySpeeds[Math.Clamp(config.DaySpeed, 0, DaySpeeds.Length - 1)].Speed;
        if (speed != 1f && Game1.shouldTimePass() && Game1.IsMasterGame && Game1.gameTimeInterval > 0)
            Game1.gameTimeInterval = Math.Max(0, Game1.gameTimeInterval + (int)((speed - 1f) * elapsedMilliseconds));
    }

    void ApplyText(ModConfig config)
    {
        if (config.GameTextColour != "")
        {
            Game1.textColor = Theme.Parse(config.GameTextColour, OriginalText);
            _tintedText = true;
        }
        else if (_tintedText)
        {
            Game1.textColor = OriginalText;
            _tintedText = false;
        }
    }

    void ApplyWater(ModConfig config)
    {
        var location = Game1.currentLocation;
        if (location == null) return;
        // leaving a place, or switching it off, puts its own water back
        if (_watered != null && (_watered != location || config.WaterColour == "")) RestoreWater();
        if (config.WaterColour == "") return;
        if (_watered == null)
        {
            _watered = location;
            _waterBefore = location.waterColor.Value;
        }
        var wanted = Theme.Parse(config.WaterColour, _waterBefore) * 0.7f;
        if (location.waterColor.Value != wanted) location.waterColor.Value = wanted;
    }

    /// <summary>Also used before saving.</summary>
    public void RestoreWater()
    {
        if (_watered != null) _watered.waterColor.Value = _waterBefore;
        _watered = null;
    }

    public void DrawFilter(SpriteBatch b)
    {
        var wash = Filters[Math.Clamp(_config().ScreenFilter, 0, Filters.Length - 1)].Wash;
        if (wash != Color.Transparent) b.Draw(Game1.staminaRect, new Rectangle(0, 0, Game1.viewport.Width, Game1.viewport.Height), wash);
    }

    public static void SetWeather(string weather)
    {
        Game1.weatherForTomorrow = weather;
        Game1.netWorldState.Value.WeatherForTomorrow = weather;
        Game1.netWorldState.Value.GetWeatherForLocation("Default").WeatherForTomorrow = weather;
    }

    public static void Zoom(float by)
    {
        Game1.options.desiredBaseZoomLevel = (float)Math.Round(Math.Clamp(Game1.options.desiredBaseZoomLevel + by, 0.75f, 2f), 2);
    }

    public static void ScaleInterface(float by)
    {
        Game1.options.desiredUIScale = (float)Math.Round(Math.Clamp(Game1.options.desiredUIScale + by, 0.75f, 1.5f), 2);
    }

    public void Reset()
    {
        _watered = null;
        _hidHud = _tintedText = false;
    }
}
