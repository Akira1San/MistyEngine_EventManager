using System;
using System.Collections.Generic;
using Game;

/// <summary>
/// One recipe from `RecipeData.events` (Task_FPS Phase 6 Part E), keyed by the item a sheet
/// combines first: <c>Ring With</c> is the other ingredient, <c>Ring Output</c> what the pair
/// makes, and the optional <c>Ring Count</c> / <c>Ring Output Count</c> how many of each.
/// </summary>
public class RecipeRow
{
    /// <summary>The first ingredient: the row's own name.</summary>
    public string Name = "";
    /// <summary>The second ingredient (`&lt;Row&gt; With`); empty when the row names none, which
    /// no pair can match.</summary>
    public string With = "";
    /// <summary>How many of the row's own item one combine uses; 1 when left out.</summary>
    public int Count = 1;
    /// <summary>What one combine makes (`&lt;Row&gt; Output`); empty means the row is unusable.</summary>
    public string Output = "";
    /// <summary>How many it makes; 1 when left out.</summary>
    public int OutputCount = 1;
}

/// <summary>
/// The crafting table (Task 59d Part E; ported from Flax `Runtime/RecipeData.cs`), shaped like
/// <see cref="ItemData"/> and <see cref="VendorData"/>: a global named
/// <c>&lt;Item&gt; &lt;Field&gt;</c> in `RecipeData.events` defines a row, and the row is named by
/// its first ingredient. So a recipe is data — `combine Ring with Amulet` reads this file and
/// the sheet carries no numbers. Deviation from Flax (which is data-only): when the file names
/// no row for a pair, <see cref="TryFind"/> falls back to the pre-Part-E built-in table
/// (<see cref="Recipes"/>), so shipped demo sheets combining Blade with Hilt keep working.
/// </summary>
public static class RecipeData
{
    public const string FileName = "RecipeData";

    // Longest first, the way every data table here reads its fields: `OutputCount` before
    // `Output` and `Output` before `Count`, so `Ring Output Count` is not read as an
    // `Output` with a `Count` suffix.
    public static readonly string[] FieldNames = { "OutputCount", "Output", "Count", "With" };

    private static readonly DataTable Table = new DataTable(FileName, FieldNames);

    public static void LoadData(ProgramFile file)
    {
        Table.LoadData(file);
    }

    public static List<string> AllNames()
    {
        return Table.SortedRowNames();
    }

    public static string KnownNames()
    {
        return Table.KnownNames();
    }

    /// <summary>The recipe row for one first ingredient, or false when the file has none.</summary>
    public static bool TryGet(EventVariables variables, string first, out RecipeRow row)
    {
        row = null;
        if (string.IsNullOrEmpty(first) || !Table.HasRow(first))
            return false;
        string canonical = Table.CanonicalRow(first) ?? first;
        row = new RecipeRow { Name = canonical };
        if (Table.TryRead(variables, canonical, "With", out ValueBox with))
            row.With = with.AsText();
        if (Table.TryRead(variables, canonical, "Output", out ValueBox output))
            row.Output = output.AsText();
        if (Table.TryRead(variables, canonical, "Count", out ValueBox count))
            row.Count = Math.Max(1, (int)Math.Round(count.AsNumber()));
        if (Table.TryRead(variables, canonical, "OutputCount", out ValueBox made))
            row.OutputCount = Math.Max(1, (int)Math.Round(made.AsNumber()));
        return true;
    }

    /// <summary>The recipe for exactly this pair, whichever way the two names are cased. A row
    /// names its ingredients in one order, so `combine Amulet with Ring` is not the same recipe:
    /// one pair, one spelling. Falls back to the built-in table when the file names no row.</summary>
    public static bool TryFind(EventVariables variables, string first, string second,
        out RecipeRow row)
    {
        if (TryGet(variables, first, out row) && !string.IsNullOrEmpty(row.With) &&
            string.Equals(row.With, second, StringComparison.OrdinalIgnoreCase))
            return true;
        if (Recipes.TryFind(first, second, out Recipe builtIn))
        {
            row = new RecipeRow
            {
                Name = builtIn.First,
                With = builtIn.Second,
                Count = builtIn.Count,
                Output = builtIn.Output,
                OutputCount = builtIn.OutputCount,
            };
            return true;
        }
        row = null;
        return false;
    }

    /// <summary>Why a pair is not a recipe, in the author's words: the partner the row does want,
    /// or which rows the file lists at all, so a typo has somewhere to go.</summary>
    public static string DescribeMissing(EventVariables variables, string first, string second)
    {
        if (TryGet(variables, first, out RecipeRow row))
        {
            if (string.IsNullOrEmpty(row.With))
                return row.Name + " has no `" + row.Name + "With` in `" + FileName + ".events`.";
            return row.Name + " combines with " + row.With + ", not " + second + ".";
        }
        string known = KnownNames();
        return string.IsNullOrEmpty(known)
            ? "`" + FileName + ".events` lists no recipes."
            : "`" + FileName + ".events` has no `" + first + "With` row (it lists " + known + ").";
    }
}
