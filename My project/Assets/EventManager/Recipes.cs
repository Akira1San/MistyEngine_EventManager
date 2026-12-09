using System;
using System.Collections.Generic;

/// <summary>One crafting recipe: <c>First</c> + <c>Second</c> → <c>Output</c> (Task 48 Part D, MVP).</summary>
public class Recipe
{
    public string First = "";
    public string Second = "";
    public string Output = "";
    public int Count = 1;
    public int OutputCount = 1;

    public string Key
    {
        get { return First + "+" + Second; }
    }
}

/// <summary>
/// The combine/use recipe table (Task 48 Part D, MVP). A recipe is data — <c>combine Blade with
/// Hilt into Sword</c> reads this table and the sheet carries no numbers. The table is a single
/// place to extend: <see cref="Add"/> is called at startup with the built-in examples, and a
/// future <c>RecipeData.events</c> loader can add more rows the same way. (Part E landed that
/// loader: `RecipeData.events` rows now win in `RecipeData.TryFind`, and this table remains the
/// fallback for pairs the file does not name.)
/// </summary>
public static class Recipes
{
    private static readonly Dictionary<string, Recipe> table =
        new Dictionary<string, Recipe>(StringComparer.OrdinalIgnoreCase);

    static Recipes()
    {
        Add("Blade", "Hilt", "Sword");
        Add("Stick", "Stone", "Axe");
        Add("Herb", "Water", "Potion");
        Add("Wood", "Nail", "Crate");
    }

    /// <summary>Adds or replaces one recipe (a data file, or a test).</summary>
    public static void Add(string first, string second, string output, int count = 1, int outputCount = 1)
    {
        if (string.IsNullOrEmpty(first) || string.IsNullOrEmpty(second) || string.IsNullOrEmpty(output))
            return;
        var recipe = new Recipe
        {
            First = first,
            Second = second,
            Output = output,
            Count = Math.Max(1, count),
            OutputCount = Math.Max(1, outputCount),
        };
        table[recipe.Key] = recipe;
    }

    /// <summary>The recipe for exactly this pair, whichever way the two names are cased.</summary>
    public static bool TryFind(string first, string second, out Recipe recipe)
    {
        recipe = null;
        if (string.IsNullOrEmpty(first) || string.IsNullOrEmpty(second))
            return false;
        return table.TryGetValue(first + "+" + second, out recipe);
    }

    /// <summary>Every recipe's first ingredient, for the "I can't find it" warning.</summary>
    public static string KnownNames()
    {
        var names = new List<string>();
        foreach (var pair in table)
            names.Add(pair.Value.First + " + " + pair.Value.Second + " -> " + pair.Value.Output);
        return string.Join(", ", names);
    }

    /// <summary>Forgets every recipe (a test's fresh start).</summary>
    public static void Clear()
    {
        table.Clear();
    }
}