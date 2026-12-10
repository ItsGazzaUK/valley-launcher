using StardewValley;
using StardewValley.Buffs;
using StardewValley.Objects;
using StardewValley.TerrainFeatures;

namespace ValleyFinder;

/// <summary>
/// The helpers that change the farmer or the farm. Nothing here happens until the player turns boosts on.
/// Bigger numbers, items and money are kept when the game saves; the on/off abilities are not.
/// </summary>
public class Boosts
{
    public const int EnergyStep = 50, EnergyLimit = 500, HealthStep = 25, HealthLimit = 300, Bags = 3;
    // what has been added is remembered in the save, so it can be taken off again exactly
    const string EnergyKey = "GazzaUK.ValleyFinder/Energy", HealthKey = "GazzaUK.ValleyFinder/Health";
    const string SpeedBuff = "GazzaUK.ValleyFinder_Speed", MagnetBuff = "GazzaUK.ValleyFinder_Magnet",
        LuckBuff = "GazzaUK.ValleyFinder_Luck", FightBuff = "GazzaUK.ValleyFinder_Fight";

    public static readonly string[] SkillNames = { "Farming", "Fishing", "Foraging", "Mining", "Combat" };

    readonly Func<ModConfig> _config;

    public Boosts(Func<ModConfig> config) => _config = config;

    static Farmer Me => Game1.player;

    // ---------------------------------------------------------------- energy and health

    static int Added(string key) => Me.modData.TryGetValue(key, out var text) && int.TryParse(text, out int n) ? n : 0;

    public int AddedEnergy => Added(EnergyKey);
    public int AddedHealth => Added(HealthKey);

    public bool MoreEnergy()
    {
        if (AddedEnergy >= EnergyLimit) return false;
        Me.maxStamina.Value += EnergyStep;
        Me.modData[EnergyKey] = (AddedEnergy + EnergyStep).ToString();
        Me.Stamina = Me.MaxStamina;
        return true;
    }

    public bool MoreHealth()
    {
        if (AddedHealth >= HealthLimit) return false;
        Me.maxHealth += HealthStep;
        Me.modData[HealthKey] = (AddedHealth + HealthStep).ToString();
        Me.health = Me.maxHealth;
        return true;
    }

    /// <summary>Takes off only what was added here, so anything earned in the game stays.</summary>
    public void UndoExtra()
    {
        Me.maxStamina.Value -= AddedEnergy;
        Me.maxHealth -= AddedHealth;
        Me.modData.Remove(EnergyKey);
        Me.modData.Remove(HealthKey);
        Me.Stamina = Math.Min(Me.Stamina, Me.MaxStamina);
        Me.health = Math.Min(Me.health, Me.maxHealth);
    }

    public void Refill()
    {
        Me.Stamina = Me.MaxStamina;
        Me.health = Me.maxHealth;
        Me.exhausted.Value = false;
    }

    // ---------------------------------------------------------------- backpack

    /// <summary>The real backpack, up to the game's own limit of 36.</summary>
    public bool BiggerBackpack()
    {
        if (Me.MaxItems >= 36) return false;
        Me.increaseBackpackSize(Math.Min(12, 36 - Me.MaxItems));
        return true;
    }

    // one set per farmer, so co-op players don't share them
    static string BagId(int number) => $"GazzaUK.ValleyFinder_Bag{number}_{Me.UniqueMultiplayerID}";

    /// <summary>What's in a bag. Looking never creates one, so searching leaves the save untouched.</summary>
    public static IEnumerable<Item> BagItems(int number)
        => Me.team.globalInventories.TryGetValue(BagId(number), out var inventory)
            ? inventory.Where(i => i != null)
            : Enumerable.Empty<Item>();

    public static int BagCount(int number) => BagItems(number).Count();

    /// <summary>
    /// An extra chest you carry with you. Its contents are stored in the save like any other items,
    /// so they stay there even while the mod is switched off.
    /// </summary>
    public void OpenBag(int number)
    {
        var chest = new Chest(true) { GlobalInventoryId = BagId(number) };
        chest.ShowMenu();
    }

    // ---------------------------------------------------------------- skills

    public static int SkillLevel(int skill) => Me.GetUnmodifiedSkillLevel(skill);

    /// <summary>
    /// Gives just enough experience for the next level, so the game does the rest: recipes and
    /// the profession choice arrive when you next sleep.
    /// </summary>
    public bool LevelUp(int skill)
    {
        int level = SkillLevel(skill);
        if (level >= 10) return false;
        int needed = Farmer.getBaseExperienceForLevel(level + 1) - Me.experiencePoints[skill];
        Me.gainExperience(skill, Math.Max(1, needed));
        return SkillLevel(skill) > level;
    }

    // ---------------------------------------------------------------- one-off helpers

    public const int MoneyLimit = 99_999_999;

    public void AddMoney(int amount) => Me.Money = (int)Math.Clamp((long)Me.Money + amount, 0, MoneyLimit);

    public int WaterCrops()
    {
        int count = 0;
        void Water(HoeDirt dirt)
        {
            if (dirt?.crop == null || dirt.state.Value == HoeDirt.watered) return;
            dirt.state.Value = HoeDirt.watered;
            count++;
        }
        foreach (var location in Finder.Locations())
        {
            foreach (var feature in location.terrainFeatures.Values) Water(feature as HoeDirt);
            foreach (var pot in location.Objects.Values.OfType<IndoorPot>()) Water(pot.hoeDirt.Value);
        }
        return count;
    }

    public int PetAnimals()
    {
        int count = 0;
        var seen = new HashSet<long>();
        foreach (var location in Finder.Locations())
            foreach (var animal in location.animals.Values.ToList())
                if (seen.Add(animal.myID.Value) && !animal.wasPet.Value && !animal.wasAutoPet.Value)
                {
                    animal.pet(Me, true);
                    count++;
                }
        return count;
    }

    public void GoHome()
    {
        var house = Utility.getHomeOfFarmer(Me);
        var door = house.getEntryLocation();
        Game1.warpFarmer(house.NameOrUniqueName, door.X, door.Y, 0);
    }

    // ---------------------------------------------------------------- abilities that stay on

    /// <summary>Call often while a save is loaded.</summary>
    public void Update()
    {
        var config = _config();
        bool on = config.BoostsEnabled;
        if (on && config.EndlessEnergy && Me.Stamina < Me.MaxStamina)
        {
            Me.Stamina = Me.MaxStamina;
            Me.exhausted.Value = false;
        }
        if (on && config.NoDamage && Me.health < Me.maxHealth) Me.health = Me.maxHealth;
        if (on && config.FreezeTime) Game1.gameTimeInterval = 0;

        Keep(SpeedBuff, on && config.FastFeet, "Fast feet", e => e.Speed.Value = 2);
        Keep(MagnetBuff, on && config.BigMagnet, "Big magnet", e => e.MagneticRadius.Value = 320);
        Keep(LuckBuff, on && config.LuckyCharm, "Lucky charm", e => e.LuckLevel.Value = 5);
        Keep(FightBuff, on && config.Fighter, "Fighter", // the game works out weapon damage from the multiplier, not the flat attack number
            e => { e.AttackMultiplier.Value = 0.5f; e.Defense.Value = 10; });
    }

    internal static void Keep(string id, bool wanted, string name, Action<BuffEffects> set)
    {
        bool has = Me.buffs.IsApplied(id);
        if (!wanted)
        {
            if (has) Me.buffs.Remove(id);
            return;
        }
        if (has) return;
        var effects = new BuffEffects();
        set(effects);
        Me.applyBuff(new Buff(id, "Valley Finder", "Valley Finder", Buff.ENDLESS, Game1.buffsIcons, 9, effects, false, name));
    }
}
