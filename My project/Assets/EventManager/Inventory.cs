using System;
using System.Collections.Generic;
using Game;

/// <summary>
/// A per-actor inventory (Task 48 Part B, MVP): a bag of item-name → count stacks, plus an
/// optional 2-D grid that is a view of the bag. The bag is the source of truth; the grid is
/// rebuilt from it on demand (<see cref="FillGrid"/>), so the two can never disagree.
///
/// Names match case-insensitively, like every other item word: `add Sword to my bag`,
/// `my bag has sword`, `my bag count of sword` and `remove sword from my bag` all mean the
/// same `Sword` stack. The first spelling a stack was added under is the one <see cref="BagText"/>
/// shows.
/// </summary>
public class Inventory
{
    private readonly Dictionary<string, int> bag =
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

    /// <summary>The 2-D grid view: slot index (row-major, 0-based) → item name. Rebuilt by
    /// <see cref="FillGrid"/>; empty until a sheet fills it.</summary>
    public readonly Dictionary<int, string> Grid = new Dictionary<int, string>();

    /// <summary>
    /// The 2-D footprint grid behind `add … to my inventory` (Task 59d; Task_FPS Phase 6
    /// Part B). The bag above stays the truth and this is its view: the runtime keeps the two
    /// in step at the BagAdd/TakeBagItem seam. Null until the runtime creates it (once, at the
    /// `InventoryWidth`×`InventoryHeight` globals or the 8×5 default) — an actor nobody gave
    /// items to never pays for one. Deviation from Flax: the port creates it on the first bag
    /// write for any actor (Flax only for grid painters/players), which is invisible and cheap.
    /// </summary>
    public GridInventory GridModel;

    /// <summary>The authored block name this actor's 2-D grid paints — the `InventoryGrid`
    /// global at grid creation (default `InventoryGrid`), captured with the size.</summary>
    public string GridBlockName;

    /// <summary>How many distinct stacks the bag holds (count &gt; 0).</summary>
    public int Count
    {
        get
        {
            int n = 0;
            foreach (var pair in bag)
                if (pair.Value > 0)
                    n++;
            return n;
        }
    }

    /// <summary>True when the bag holds at least one <paramref name="thing"/>.</summary>
    public bool Has(string thing)
    {
        return !string.IsNullOrEmpty(thing) && bag.TryGetValue(thing, out int count) && count > 0;
    }

    /// <summary>How many of <paramref name="thing"/> the bag holds (0 when none).</summary>
    public int CountOf(string thing)
    {
        return !string.IsNullOrEmpty(thing) && bag.TryGetValue(thing, out int count) ? count : 0;
    }

    /// <summary>Adds one of <paramref name="thing"/> to the bag.</summary>
    public void Add(string thing)
    {
        if (string.IsNullOrEmpty(thing))
            return;
        bag.TryGetValue(thing, out int count);
        bag[thing] = count + 1;
    }

    /// <summary>Removes one of <paramref name="thing"/> from the bag. A stack at 0 is dropped.</summary>
    public bool Remove(string thing)
    {
        if (string.IsNullOrEmpty(thing) || !bag.TryGetValue(thing, out int count) || count <= 0)
            return false;
        count--;
        if (count <= 0)
            bag.Remove(thing);
        else
            bag[thing] = count;
        return true;
    }

    /// <summary>The item names with a positive count, in the order they were first added.</summary>
    public List<string> Names()
    {
        var names = new List<string>();
        foreach (var pair in bag)
            if (pair.Value > 0)
                names.Add(pair.Key);
        return names;
    }

    /// <summary>A one-line bag readout: `Sword x2, Potion` (stacks with count &gt; 1 as `xN`).</summary>
    public string BagText()
    {
        var parts = new List<string>();
        foreach (var pair in bag)
        {
            if (pair.Value <= 0)
                continue;
            parts.Add(pair.Value > 1 ? pair.Key + " x" + pair.Value : pair.Key);
        }
        return string.Join(", ", parts);
    }

    /// <summary>Rebuilds the grid view from the bag: one slot per item, a count when more than one.</summary>
    public void FillGrid()
    {
        Grid.Clear();
        int slot = 0;
        foreach (var pair in bag)
        {
            if (pair.Value <= 0)
                continue;
            Grid[slot] = pair.Value > 1 ? pair.Key + " x" + pair.Value : pair.Key;
            slot++;
        }
    }

    /// <summary>Writes one grid slot directly (1-based index, like the sheet word).</summary>
    public void SetSlot(int oneBasedIndex, string value)
    {
        Grid[oneBasedIndex - 1] = value ?? "";
    }

    /// <summary>Clears one grid slot (1-based index).</summary>
    public void ClearSlot(int oneBasedIndex)
    {
        Grid.Remove(oneBasedIndex - 1);
    }

    /// <summary>The grid value at a 1-based slot, or "" when empty.</summary>
    public string SlotText(int oneBasedIndex)
    {
        return Grid.TryGetValue(oneBasedIndex - 1, out string value) ? value : "";
    }

    /// <summary>Empties the bag, both grids, and the footprint model.</summary>
    public void Clear()
    {
        bag.Clear();
        Grid.Clear();
        if (GridModel != null)
            GridModel.Clear();
    }
}