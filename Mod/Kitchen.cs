using HarmonyLib;
using StardewValley;
using StardewValley.Inventories;
using SObject = StardewValley.Object;

namespace ValleyFinder;

/// <summary>Cook anything: any recipe from anywhere, and dishes of your own that give powers for the day.</summary>
public class Kitchen
{
    public const string DishKey = "GazzaUK.ValleyFinder/Dish";

    public static readonly string[] Looks =
    {
        "(O)195", "(O)196", "(O)206", "(O)220", "(O)221", "(O)223", "(O)224", "(O)228", "(O)233", "(O)608", "(O)197", "(O)200",
        "(O)202", "(O)214", "(O)225", "(O)232", "(O)243", "(O)244", "(O)727", "(O)731"
    };

    static Relics _relics;

    public Kitchen(string modId, Relics relics, Action<string> warn)
    {
        _relics = relics;
        try
        {
            new Harmony(modId).Patch(AccessTools.Method(typeof(Farmer), nameof(Farmer.doneEating)),
                prefix: new HarmonyMethod(typeof(Kitchen), nameof(Eaten)));
        }
        catch (Exception ex) { warn("Invented dishes won't give their powers: " + ex.Message); }
    }

    public static List<string> Recipes()
        => CraftingRecipe.cookingRecipes.Keys.OrderBy(k => new CraftingRecipe(k, true).DisplayName).ToList();

    /// <summary>Make a recipe. With ingredients: uses them from the backpack. Returns a message.</summary>
    public string Cook(string recipeName, bool useIngredients, out bool worked)
    {
        worked = false;
        var recipe = new CraftingRecipe(recipeName, true);
        var food = recipe.createItem();
        if (!Game1.player.couldInventoryAcceptThisItem(food)) return "Your backpack is full.";
        if (useIngredients)
        {
            if (!recipe.doesFarmerHaveIngredientsInInventory()) return $"You haven't got the ingredients for {recipe.DisplayName}.";
            recipe.consumeIngredients(new List<IInventory>());
        }
        Game1.player.addItemToInventory(food);
        worked = true;
        return $"Cooked {recipe.DisplayName}.";
    }

    public int LearnAll() => CraftingRecipe.cookingRecipes.Keys.Count(name => Game1.player.cookingRecipes.TryAdd(name, 0));

    static string Clean(string name) => new string((name ?? "").Where(c => c is not ('[' or ']' or '%')).ToArray()).Trim();

    public static SObject Invent(string name, string look, IEnumerable<string> powers)
    {
        var dish = ItemRegistry.Create<SObject>(look);
        name = Clean(name);
        if (name == "") name = "Magic " + dish.DisplayName;
        dish.displayNameFormat = name;
        // a name of its own, so it never merges into a stack of ordinary ones
        dish.Name = $"{name} {Guid.NewGuid():N}";
        dish.modData[DishKey] = string.Join(",", powers);
        return dish;
    }

    static void Eaten(Farmer __instance)
    {
        if (__instance.IsLocalPlayer && __instance.itemToEat is Item food && food.modData.TryGetValue(DishKey, out var powers))
            _relics.Feed(powers.Split(',', StringSplitOptions.RemoveEmptyEntries));
    }
}
