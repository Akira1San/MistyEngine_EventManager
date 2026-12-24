using System;
using System.Collections.Generic;
using Game;

/// <summary>One item base (`Ring`, `Amulet`, …) from `ItemData.events` (Task 59a; port of
/// Flax `Runtime/Items.cs`, Task_FPS Phase 6 Part A).</summary>
public class ItemBase
{
    public string Name = "";
    /// <summary>Which equip slot it wants — `ring` becomes the wearer's `my RingSlot`.</summary>
    public string Slot = "";
    public double Damage;
    public double Armor;
    /// <summary>The item level it is meant for; informational for a base.</summary>
    public double ItemLevel = 1;
    /// <summary>
    /// How many cells wide a grid inventory draws this base: 1 when the row authors no
    /// <c>&lt;Base&gt; Width&lt;/c&gt;, so a base written before the grid still fits, and so does a
    /// hand-authored item with no base row at all.
    /// </summary>
    public int Width = 1;
    /// <summary>How many cells tall it is — <c>&lt;Base&gt; Height&lt;/c&gt;, 1 when left out.</summary>
    public int Height = 1;
    /// <summary>
    /// How many of this base one grid cell may hold — <c>&lt;Base&gt; MaxStack&lt;/c&gt;, 1 (no
    /// stacking) when left out. A sword or a ring wants 1; a potion wants 20.
    /// </summary>
    public int MaxStack = 1;
    /// <summary>
    /// What the base is worth — <c>&lt;Base&gt; Value&lt;/c&gt;: the default price a vendor uses when
    /// its own row names neither buy nor sell (vendors are unported; the field is data here).
    /// </summary>
    public double Value;
    /// <summary>The inspect text for this base — <c>&lt;Base&gt; Description&lt;/c&gt; (Task 59b);
    /// empty when the row authors none, which is what `description of &lt;thing&gt;` then reads.
    /// (Flax has no such field; this port adds it for the adventure inventory.)</summary>
    public string Description = "";
}

/// <summary>
/// Item bases (Task 59a), shaped like <see cref="EnemyTypes"/>: a global named
/// <c>&lt;Base&gt; &lt;Field&gt;</c> — <c>Ring Slot</c>, <c>Ring Armor</c> — in
/// <c>ItemData.events</c> defines a base, read through the shared <see cref="DataTable"/>
/// (a live global of the same name beats the file). No built-ins: an item base is authored,
/// so nothing answers for a name nobody wrote. This is the data layer only — descriptions
/// are Task 59b, grid placement Task 59d, and Flax's affix generation (Task 9 E7) is not
/// part of this port.
/// </summary>
public static class ItemData
{
    /// <summary>The data file's name, like <c>WeaponData.events</c>.</summary>
    public const string FileName = "ItemData";

    /// <summary>Every field a base row has, in matching order. `Description` (Task 59b) is
    /// this port's addition — Flax's list ends at `MaxStack`.</summary>
    public static readonly string[] FieldNames =
    {
        "Slot", "Damage", "Armor", "ItemLevel", "Value", "Width", "Height", "MaxStack", "Description",
    };

    /// <summary>Stats authored in `ItemData.events`, keyed by base then field. Read at load
    /// time (and on hot reload) by the bridge, before any sheet runs.</summary>
    private static readonly DataTable Table = new DataTable(FileName, FieldNames);

    /// <summary>Reads <c>&lt;Base&gt; &lt;Field&gt;</c> assignments out of a data file, e.g.
    /// <c>when game starts</c> → <c>set Sword Damage to 12</c>. Called once per load/reload by
    /// the bridge; pass null to forget the previous table.</summary>
    public static void LoadData(ProgramFile file)
    {
        Table.LoadData(file);
    }

    /// <summary>Every loaded base name, sorted, for warning messages.</summary>
    public static List<string> AllNames()
    {
        return Table.SortedRowNames();
    }

    /// <summary>Every loaded base as one sorted, comma-separated line, for warning messages.</summary>
    public static string KnownNames()
    {
        return Table.KnownNames();
    }

    /// <summary>The spelling the data defines for <paramref name="itemName"/>, or null when
    /// neither the file nor a live <c>&lt;Base&gt; &lt;Field&gt;</c> global defines it.</summary>
    public static string CanonicalFor(EventVariables variables, string itemName)
    {
        return Table.CanonicalFor(variables, itemName);
    }

    /// <summary>The base <paramref name="itemName"/> names (its canonical spelling decides
    /// the row), or false when no base row and no live field global defines it.</summary>
    public static bool TryGet(EventVariables variables, string itemName, out ItemBase item)
    {
        item = null;
        string canonical = CanonicalFor(variables, itemName);
        if (canonical == null)
            return false;
        var result = new ItemBase { Name = canonical };
        foreach (string field in FieldNames)
            if (Table.TryRead(variables, canonical, field, out ValueBox value))
                Apply(result, field, value);
        item = result;
        return true;
    }

    /// <summary>
    /// The three grid numbers a placement needs: the footprint and the stack depth from
    /// <c>&lt;Base&gt; Width&lt;/c&gt; / <c>&lt;Base&gt; Height&lt;/c&gt; / <c>&lt;Base&gt; MaxStack&lt;/c&gt;.
    /// An item with no base row — a hand-authored prop — is 1x1 and does not stack, which is
    /// exactly what <see cref="ItemBase"/>'s defaults say.
    /// </summary>
    public static void Footprint(EventVariables variables, string itemName,
        out int width, out int height, out int maxStack)
    {
        width = 1;
        height = 1;
        maxStack = 1;
        if (!TryGet(variables, itemName, out ItemBase item))
            return;
        width = item.Width;
        height = item.Height;
        maxStack = item.MaxStack;
    }

    private static void Apply(ItemBase item, string field, ValueBox value)
    {
        switch (field)
        {
            case "Slot": item.Slot = value.AsText(); break;
            case "Damage": item.Damage = value.AsNumber(); break;
            case "Armor": item.Armor = value.AsNumber(); break;
            case "ItemLevel": item.ItemLevel = value.AsNumber(); break;
            // A footprint below one cell would make an item undrawable, so the three grid
            // fields clamp at 1 instead of trusting the row (Task_FPS Phase 6 Part A).
            case "Width": item.Width = Math.Max(1, (int)Math.Round(value.AsNumber())); break;
            case "Height": item.Height = Math.Max(1, (int)Math.Round(value.AsNumber())); break;
            case "MaxStack": item.MaxStack = Math.Max(1, (int)Math.Round(value.AsNumber())); break;
            // A negative price would pay the buyer, so it clamps at zero like the grid fields.
            case "Value": item.Value = Math.Max(0, value.AsNumber()); break;
            case "Description": item.Description = value.AsText(); break;
        }
    }
}
