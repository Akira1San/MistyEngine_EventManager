using System;
using System.Collections.Generic;
using Game;

/// <summary>One stat an item grants, e.g. FireResist 12.</summary>
public class ItemStat
{
    public string Stat = "";
    public double Value;

    public ItemStat() { }

    public ItemStat(string stat, double value)
    {
        Stat = stat;
        Value = value;
    }
}

/// <summary>
/// The stats one generated item instance rolled (Task 9 E7): its base stats plus one entry per
/// affix. <see cref="DisplayName"/> is the D2-style name (“Fiery Ring of the Fox”).
/// </summary>
public class ItemRoll
{
    public string Base = "";
    public string Rarity = "Common";
    public int ItemLevel = 1;
    public string DisplayName = "";
    /// <summary>Everything the item grants, base stats included — what equip applies.</summary>
    public List<ItemStat> Stats = new List<ItemStat>();
    /// <summary>The affixes that rolled (their data names), for tests and tooltips.</summary>
    public List<string> AffixNames = new List<string>();
}

/// <summary>
/// The stats an affix may write. Generated stats are ordinary `my` variables, so this list is
/// a spelling guard: an affix whose stat is not here is skipped with a warning instead of
/// quietly creating a variable nothing ever reads. Add a name here before using it in data.
///
/// Port deviations from Flax: the F12 depth names (`AllResist`, `FirePierce`, `CritChance`,
/// `LifeLeech`) are listed, and the skill-level channel (`&lt;Skill&gt;Level`, Flax Task 56) is
/// accepted through <see cref="CanonicalSkillLevel"/> — a runeword's `FireballLevel 1` rides the
/// same apply/remove path as any other rolled stat.
/// </summary>
public static class ItemStats
{
    public static readonly string[] Names =
    {
        "damage", "armor",
        "FireResist", "ColdResist", "PoisonResist",
        "Strength", "Dexterity", "Vitality", "Energy",
        "MaxHealth", "MaxMana",
        "AllResist", "FirePierce", "CritChance", "LifeLeech",
    };

    /// <summary>The canonical spelling of a stat, or null when it is not a known stat.</summary>
    public static string Canonical(string stat)
    {
        if (string.IsNullOrEmpty(stat))
            return null;
        foreach (string name in Names)
            if (string.Equals(name, stat, StringComparison.OrdinalIgnoreCase))
                return name;
        return null;
    }

    /// <summary>
    /// A runeword's skill-level stat (Task 56): `FireballLevel` is accepted when `Fireball` is a
    /// skill this project defines, so the affix writes the same `my &lt;Skill&gt;Level` variable a
    /// hand-written `add 1 to my FireballLevel` would. Returns the stat as written, or null.
    /// </summary>
    public static string CanonicalSkillLevel(EventVariables variables, string stat)
    {
        if (string.IsNullOrEmpty(stat) || !stat.EndsWith("Level", StringComparison.OrdinalIgnoreCase))
            return null;
        string skill = stat.Substring(0, stat.Length - "Level".Length).Trim();
        if (skill.Length == 0)
            return null;
        return SkillData.IsKnown(variables, skill) ? stat : null;
    }
}

/// <summary>One affix definition (`Fiery` → +FireResist) from `AffixData.events`.</summary>
public class AffixDef
{
    public string Name = "";
    public string Stat = "";
    public double Min = 1;
    public double Max = 1;
    /// <summary>The lowest item level this affix can roll on.</summary>
    public double ItemLevel = 1;
    /// <summary>The adjective used in the item's name — “Fiery Ring”.</summary>
    public string Word = "";
    /// <summary>Render the word as a suffix (“Ring of the Fox”) instead of a prefix.</summary>
    public bool Suffix;
    /// <summary>
    /// The bases this affix may roll on (Task 37 F12), each a base name (`Sword`) or a base's
    /// slot (`weapon`). Empty means any base.
    /// </summary>
    public List<string> Bases = new List<string>();
}

/// <summary>How many affixes one rarity rolls (`Rare` → 1..3, per Task 9 E7).</summary>
public class RarityDef
{
    public string Name = "";
    public int MinAffixes;
    public int MaxAffixes;
}

/// <summary>
/// The affix pool and the rarity table (Task 9 E7), one data file: `AffixData.events`
/// (ported from Flax `Runtime/Items.cs` for the affix layer slice).
///
/// Rows are ordinary globals:
/// <c>set Fiery Stat to "FireResist"</c>, <c>set Fiery Min to 5</c>, <c>set Fiery Max to 15</c>,
/// <c>set Fiery ItemLevel to 1</c>, <c>set Fiery Word to "Fiery"</c> — and
/// <c>set Rare MinAffixes to 1</c> / <c>set Rare MaxAffixes to 3</c> for a rarity. Built-in
/// rarity counts: Common 0, Magic 1–2, Rare 1–3, Unique 3–4.
/// </summary>
public static class AffixData
{
    public const string FileName = "AffixData";

    // Longest first: `MinAffixes` comes before `Min`, so `Rare MinAffixes` splits on `MinAffixes`.
    public static readonly string[] FieldNames =
    {
        "MinAffixes", "MaxAffixes", "ItemLevel", "Suffix", "Bases", "Stat", "Word", "Min", "Max",
    };

    private static readonly DataTable Table = new DataTable(FileName, FieldNames);

    private static readonly Dictionary<string, RarityDef> BuiltinRarities =
        new Dictionary<string, RarityDef>(StringComparer.OrdinalIgnoreCase)
        {
            { "Common", new RarityDef { Name = "Common", MinAffixes = 0, MaxAffixes = 0 } },
            { "Magic", new RarityDef { Name = "Magic", MinAffixes = 1, MaxAffixes = 2 } },
            { "Rare", new RarityDef { Name = "Rare", MinAffixes = 1, MaxAffixes = 3 } },
            { "Unique", new RarityDef { Name = "Unique", MinAffixes = 3, MaxAffixes = 4 } },
        };

    public static void LoadData(ProgramFile file)
    {
        Table.LoadData(file);
    }

    /// <summary>Every affix the data file defines (rows with a <c>Stat</c>), in name order.</summary>
    public static List<AffixDef> All(EventVariables variables)
    {
        var found = new List<AffixDef>();
        foreach (string row in Table.RowNames)
        {
            AffixDef def = DefOf(variables, row);
            if (def != null)
                found.Add(def);
        }
        found.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        return found;
    }

    /// <summary>One affix by name, or null when nothing defines it / it has no stat.</summary>
    public static AffixDef DefOf(EventVariables variables, string affixName)
    {
        if (!Table.HasRow(affixName))
            return null;
        if (!Table.TryRead(variables, affixName, "Stat", out ValueBox stat))
            return null;
        var def = new AffixDef { Name = CanonicalName(affixName), Stat = stat.AsText() };
        if (Table.TryRead(variables, affixName, "Min", out ValueBox min))
            def.Min = min.AsNumber();
        if (Table.TryRead(variables, affixName, "Max", out ValueBox max))
            def.Max = max.AsNumber();
        if (def.Max < def.Min)
            def.Max = def.Min;
        if (Table.TryRead(variables, affixName, "ItemLevel", out ValueBox level))
            def.ItemLevel = level.AsNumber();
        if (Table.TryRead(variables, affixName, "Word", out ValueBox word))
            def.Word = word.AsText();
        if (string.IsNullOrEmpty(def.Word))
            def.Word = def.Name;
        if (Table.TryRead(variables, affixName, "Suffix", out ValueBox suffix))
            def.Suffix = suffix.AsBoolean();
        if (Table.TryRead(variables, affixName, "Bases", out ValueBox bases))
            def.Bases = SplitList(bases.AsText());
        return def;
    }

    /// <summary>
    /// Splits a `Bases` value (`"weapon"`, `"ring, amulet"`) into its entries, dropping blanks
    /// so a trailing comma is harmless.
    /// </summary>
    private static List<string> SplitList(string text)
    {
        var names = new List<string>();
        if (string.IsNullOrEmpty(text))
            return names;
        foreach (string part in text.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string trimmed = part.Trim();
            if (trimmed.Length > 0)
                names.Add(trimmed);
        }
        return names;
    }

    /// <summary>The rarity row for a name (data file first, then the built-in counts).</summary>
    public static RarityDef RarityFor(EventVariables variables, string rarityName)
    {
        if (string.IsNullOrEmpty(rarityName))
            return null;
        RarityDef result = null;
        if (Table.HasRow(rarityName) &&
            (Table.HasField(rarityName, "MinAffixes") || Table.HasField(rarityName, "MaxAffixes")))
        {
            result = new RarityDef { Name = CanonicalName(rarityName) };
            if (Table.TryRead(variables, rarityName, "MinAffixes", out ValueBox min))
                result.MinAffixes = (int)Math.Round(min.AsNumber());
            if (Table.TryRead(variables, rarityName, "MaxAffixes", out ValueBox max))
                result.MaxAffixes = (int)Math.Round(max.AsNumber());
        }
        else
        {
            foreach (var pair in BuiltinRarities)
                if (string.Equals(pair.Key, rarityName, StringComparison.OrdinalIgnoreCase))
                    result = new RarityDef
                    {
                        Name = pair.Value.Name,
                        MinAffixes = pair.Value.MinAffixes,
                        MaxAffixes = pair.Value.MaxAffixes,
                    };
        }
        if (result == null)
            return null;
        if (result.MaxAffixes < result.MinAffixes)
            result.MaxAffixes = result.MinAffixes;
        if (result.MinAffixes < 0)
            result.MinAffixes = 0;
        return result;
    }

    /// <summary>Every rarity name that exists right now, sorted.</summary>
    public static List<string> RarityNames(EventVariables variables)
    {
        var names = new List<string>(BuiltinRarities.Keys);
        foreach (string row in Table.RowNames)
            if (Table.HasField(row, "MinAffixes") || Table.HasField(row, "MaxAffixes"))
                if (!names.Exists(n => string.Equals(n, row, StringComparison.OrdinalIgnoreCase)))
                    names.Add(row);
        names.Sort(StringComparer.OrdinalIgnoreCase);
        return names;
    }

    /// <summary>Every affix name, sorted, for help messages.</summary>
    public static string KnownNames(EventVariables variables)
    {
        var names = new List<string>();
        foreach (var def in All(variables))
            names.Add(def.Name);
        return string.Join(", ", names);
    }

    private static string CanonicalName(string name)
    {
        return Table.CanonicalRow(name) ?? name;
    }
}

/// <summary>
/// The affix generator (Task 9 E7). Compose an item's stats from a base plus N random affixes,
/// driven by the item level and the rarity: <c>Rare</c> rolls 1–3 affixes, <c>Magic</c> 1–2,
/// <c>Common</c> none. Affix values scale a little with the item level above the affix's own
/// minimum level, so a level-20 ring is worth more than a level-1 one.
///
/// Rolls use <see cref="Rng"/>, so a seed makes a whole loot table replayable in tests.
/// Pure: no engine types, no globals of its own.
/// </summary>
public static class ItemGenerator
{
    /// <summary>Extra value per item level above an affix's minimum level (5% each).</summary>
    public const double LevelGrowth = 0.05;

    /// <summary>
    /// True when an affix may roll on this base (Task 37 F12): an affix with no `Bases` row is
    /// open to every item, one with `Bases` names the bases it belongs on — by base name
    /// (`Sword`) or by the slot the base wants (`weapon`) — so a ring never rolls weapon damage
    /// and an amulet can carry a general resist. Case-insensitive.
    /// </summary>
    public static bool Matches(AffixDef def, ItemBase item)
    {
        if (def == null || item == null)
            return false;
        if (def.Bases.Count == 0)
            return true;
        foreach (string allowed in def.Bases)
        {
            string entry = allowed == null ? "" : allowed.Trim();
            if (entry.Length == 0)
                continue;
            if (string.Equals(entry, item.Name, StringComparison.OrdinalIgnoreCase))
                return true;
            if (!string.IsNullOrEmpty(item.Slot) &&
                string.Equals(entry, item.Slot, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    /// <summary>
    /// The affixes eligible for one base at one item level (Task 37 F12): the level gate, a stat
    /// the spelling guard knows, and a `Bases` row that allows this base (or no row at all).
    /// Public so a help message — or a test — can ask what an item could roll.
    /// </summary>
    public static List<AffixDef> PoolFor(EventVariables variables, ItemBase item, int level)
    {
        var pool = new List<AffixDef>();
        if (item == null)
            return pool;
        foreach (AffixDef def in AffixData.All(variables))
        {
            if (def.ItemLevel > level)
                continue;
            // A named stat, or a runeword's `<Skill>Level` (Task 56).
            if (ItemStats.Canonical(def.Stat) == null &&
                ItemStats.CanonicalSkillLevel(variables, def.Stat) == null)
                continue;
            if (!Matches(def, item))
                continue;
            pool.Add(def);
        }
        return pool;
    }

    /// <summary>
    /// Roll one item. Returns null when the base or the rarity is unknown, so the caller can
    /// warn with the list it knows. Base damage/armor and the affix values all land in
    /// <see cref="ItemRoll.Stats"/>, which is what equip applies.
    /// </summary>
    public static ItemRoll Roll(EventVariables variables, string baseName, string rarityName, double itemLevel)
    {
        if (!ItemData.TryGet(variables, baseName, out ItemBase item))
            return null;
        RarityDef rarity = AffixData.RarityFor(variables, rarityName);
        if (rarity == null)
            return null;
        int level = (int)Math.Round(itemLevel);
        if (level < 1)
            level = 1;

        var roll = new ItemRoll
        {
            Base = item.Name,
            Rarity = rarity.Name,
            ItemLevel = level,
        };
        if (item.Damage > 0)
            roll.Stats.Add(new ItemStat("damage", item.Damage));
        if (item.Armor > 0)
            roll.Stats.Add(new ItemStat("armor", item.Armor));

        List<AffixDef> pool = PoolFor(variables, item, level);

        int count = AffixCount(rarity, pool.Count, Rng.NextDouble());
        var picked = new List<AffixDef>();
        for (int i = 0; i < count; i++)
        {
            AffixDef def = Pick(pool, picked, Rng.NextDouble());
            if (def == null)
                break;
            pool.Remove(def);
            picked.Add(def);
            // A runeword's +1 to a skill never grows with the item level (Task 56): it is the
            // fixed `Min`, so every instance of the word grants exactly what it says.
            double value = ItemStats.CanonicalSkillLevel(variables, def.Stat) != null
                ? Math.Max(1, def.Min)
                : RollValue(def, level, Rng.NextDouble());
            string statName = ItemStats.Canonical(def.Stat) ??
                              ItemStats.CanonicalSkillLevel(variables, def.Stat) ?? def.Stat;
            roll.Stats.Add(new ItemStat(statName, value));
            roll.AffixNames.Add(def.Name);
        }
        roll.DisplayName = ComposeName(item, picked);
        return roll;
    }

    /// <summary>
    /// How many affixes a rarity rolls, given how many are eligible. The count is clamped to
    /// the pool so a small level-gated pool never asks for more affixes than it has.
    /// <paramref name="fraction"/> is the roll in 0..1 (Rng in play, a fixed number in tests).
    /// </summary>
    public static int AffixCount(RarityDef rarity, int poolSize, double fraction)
    {
        if (rarity == null || poolSize <= 0)
            return 0;
        int min = rarity.MinAffixes;
        int max = rarity.MaxAffixes;
        if (max < min)
            max = min;
        if (min > poolSize)
            min = poolSize;
        if (max > poolSize)
            max = poolSize;
        if (max <= min)
            return min;
        int count = min + (int)Math.Floor(fraction * (max - min + 1));
        if (count > max)
            count = max;
        return count;
    }

    /// <summary>
    /// The affix one pick lands on (Task 37 F12): <paramref name="fraction"/> is the roll in
    /// 0..1, and an affix whose stat one of <paramref name="picked"/> already grants is skipped.
    /// A tier ladder gives the same stat more than one row (Fiery, Blazing, Infernal), and one
    /// item may still grant each stat only once — the strongest tier it draws simply wins.
    /// Returns null when every remaining affix repeats a picked stat.
    /// </summary>
    public static AffixDef Pick(List<AffixDef> pool, IList<AffixDef> picked, double fraction)
    {
        if (pool == null || pool.Count == 0)
            return null;
        var candidates = new List<AffixDef>();
        foreach (AffixDef def in pool)
            if (!RepeatsPickedStat(def, picked))
                candidates.Add(def);
        if (candidates.Count == 0)
            return null;
        int index = (int)(fraction * candidates.Count);
        if (index >= candidates.Count)
            index = candidates.Count - 1;
        return candidates[index];
    }

    private static bool RepeatsPickedStat(AffixDef def, IList<AffixDef> picked)
    {
        if (def == null || picked == null)
            return false;
        string stat = ItemStats.Canonical(def.Stat) ?? def.Stat;
        foreach (AffixDef other in picked)
            if (string.Equals(ItemStats.Canonical(other.Stat) ?? other.Stat, stat, StringComparison.Ordinal))
                return true;
        return false;
    }

    /// <summary>
    /// One affix's value: a roll between its min and max, grown by
    /// <see cref="LevelGrowth"/> for each item level above the affix's minimum level.
    /// Whole-number affixes stay whole so a HUD never shows 12.000000001. A fixed affix
    /// (<c>Min</c> equals <c>Max</c>) never grows (Task 56): a runeword's +1 to a skill is +1
    /// on a level-1 ring and on a level-20 one.
    /// </summary>
    public static double RollValue(AffixDef def, double itemLevel, double fraction)
    {
        if (def == null)
            return 0;
        if (Math.Abs(def.Min - def.Max) < 1e-9)
            return Math.Abs(def.Min - Math.Round(def.Min)) < 1e-9
                ? Math.Round(def.Min)
                : Math.Round(def.Min, 1);
        if (fraction < 0)
            fraction = 0;
        if (fraction > 1)
            fraction = 1;
        double baseValue = def.Min + (def.Max - def.Min) * fraction;
        double levelsAbove = itemLevel - def.ItemLevel;
        if (levelsAbove < 0)
            levelsAbove = 0;
        double value = baseValue * (1 + LevelGrowth * levelsAbove);
        bool whole = Math.Abs(def.Min - Math.Round(def.Min)) < 1e-9 &&
                     Math.Abs(def.Max - Math.Round(def.Max)) < 1e-9;
        return whole ? Math.Round(value) : Math.Round(value, 1);
    }

    /// <summary>“Fiery Ring of the Fox” — prefixes in order, suffixes last.</summary>
    public static string ComposeName(ItemBase item, IList<AffixDef> affixes)
    {
        string name = item == null ? "" : item.Name;
        var prefixes = new List<string>();
        var suffixes = new List<string>();
        if (affixes != null)
        {
            foreach (AffixDef def in affixes)
            {
                string word = string.IsNullOrEmpty(def.Word) ? def.Name : def.Word;
                if (def.Suffix)
                    suffixes.Add("of the " + word);
                else
                    prefixes.Add(word);
            }
        }
        string composed = string.Join(" ", prefixes).Trim();
        if (composed.Length > 0)
            composed += " ";
        composed += name;
        if (suffixes.Count > 0)
            composed += " " + string.Join(" ", suffixes);
        return composed.Trim();
    }
}
