using System;
using System.Collections.Generic;
using Game;

/// <summary>
/// Per-instance generated items (Task 9 E7; ported from Flax `Runtime/Items.cs` for the
/// affix slice): which actor carries which roll, and what an equip actually added to a
/// wearer so unequipping can take back exactly that — recorded, never recomputed, so no
/// drift.
///
/// Hand-authored items keep their own <c>when me gets equipped</c> sheets; a generated item
/// additionally has a roll here, and both apply.
///
/// Port scope: the save/restore records (Flax F14 `RestoreApplication`/`AllRolls`) and the
/// skill-level subtraction clamp are omitted — rolls are not persisted yet, and there is no
/// `SkillData` whose level variable could be driven negative.
/// </summary>
public class ItemAffixes
{
    private sealed class WornItem
    {
        public object Item;
        public object Wearer;
        public string Name = "";
        public List<ItemStat> Stats = new List<ItemStat>();
    }

    private readonly Dictionary<object, ItemRoll> rolls = new Dictionary<object, ItemRoll>();
    private readonly List<WornItem> applied = new List<WornItem>();

    /// <summary>Remember that this item actor carries a rolled item.</summary>
    public void Stamp(object item, ItemRoll roll)
    {
        if (item == null || roll == null)
            return;
        rolls[item] = roll;
    }

    public bool HasRoll(object item)
    {
        return item != null && rolls.ContainsKey(item);
    }

    public ItemRoll RollFor(object item)
    {
        return item != null && rolls.TryGetValue(item, out ItemRoll roll) ? roll : null;
    }

    /// <summary>
    /// Apply the item's rolled stats to the wearer. Returns false (and changes nothing) when
    /// that item carries no roll — a hand-authored item's sheet does its own work.
    ///
    /// Idempotent for the same wearer, and a different wearer never double-stacks one instance:
    /// the previous application is taken back first.
    /// </summary>
    public bool Apply(EventVariables variables, object wearer, string name, object item)
    {
        if (variables == null || wearer == null || item == null)
            return false;
        if (!rolls.TryGetValue(item, out ItemRoll roll))
            return false;

        WornItem existing = FindByItem(item);
        if (existing != null)
        {
            if (ReferenceEquals(existing.Wearer, wearer))
                return true; // this instance is already on this wearer
            Subtract(variables, existing);
            applied.Remove(existing);
        }

        var record = new WornItem { Item = item, Wearer = wearer, Name = name ?? "" };
        record.Stats = RollStatsOf(roll);
        foreach (ItemStat stat in record.Stats)
        {
            double current = variables.GetLocal(wearer, stat.Stat).AsNumber();
            variables.SetLocal(wearer, stat.Stat, ValueBox.OfNumber(current + stat.Value));
        }
        applied.Add(record);
        return true;
    }

    /// <summary>
    /// Take back exactly what <see cref="Apply"/> added for one worn item. `unequip` only knows
    /// the wearer and the bag name, so this removes the first (oldest) record with that pair —
    /// one call, one item, however many items share the name.
    /// </summary>
    public bool Remove(EventVariables variables, object wearer, string name)
    {
        if (variables == null || wearer == null)
            return false;
        WornItem record = FindByWearerAndName(wearer, name);
        if (record == null)
            return false;
        Subtract(variables, record);
        applied.Remove(record);
        return true;
    }

    /// <summary>
    /// Forget a destroyed item actor: its roll, and — when it was worn — the stats it added,
    /// handed back to the wearer so a destroyed ring cannot leave a permanent bonus behind.
    /// </summary>
    public void Forget(EventVariables variables, object item)
    {
        if (item == null)
            return;
        WornItem record = FindByItem(item);
        if (record != null)
        {
            if (variables != null)
                Subtract(variables, record);
            applied.Remove(record);
        }
        rolls.Remove(item);
    }

    /// <summary>Forget everything a destroyed wearer was wearing (its own variables are gone).</summary>
    public void ForgetWearer(object wearer)
    {
        if (wearer == null)
            return;
        for (int i = applied.Count - 1; i >= 0; i--)
            if (ReferenceEquals(applied[i].Wearer, wearer))
                applied.RemoveAt(i);
    }

    /// <summary>
    /// Forget every roll and every application, for a load that replaced the run (task 40c).
    /// Nothing is handed back: the actors those records named are gone with the old scene, and
    /// their restored variables already hold what the rolls added.
    /// </summary>
    public void Clear()
    {
        applied.Clear();
        rolls.Clear();
    }

    /// <summary>
    /// Registers that this item is worn **without** putting its stats on the wearer again (task
    /// 40d). A loaded save already restored the per-object variables, which carry the affix stats
    /// the item added before the save; writing them a second time would double every affix, so the
    /// record is rebuilt from the roll and the numbers are left alone. An unequip after the load
    /// then subtracts exactly what the roll says, once.
    /// </summary>
    public bool RestoreApplication(object wearer, string name, object item)
    {
        if (wearer == null || item == null)
            return false;
        if (!rolls.TryGetValue(item, out ItemRoll roll))
            return false;

        WornItem existing = FindByItem(item);
        if (existing != null)
        {
            if (ReferenceEquals(existing.Wearer, wearer))
                return true;
            applied.Remove(existing);
        }

        var record = new WornItem { Item = item, Wearer = wearer, Name = name ?? "" };
        record.Stats = RollStatsOf(roll);
        applied.Add(record);
        return true;
    }

    /// <summary>The item actor a roll is stamped on, in stamp order — what a save copies.</summary>
    public List<KeyValuePair<object, ItemRoll>> AllRolls()
    {
        return new List<KeyValuePair<object, ItemRoll>>(rolls);
    }

    /// <summary>The actor wearing this item now, or null when it is not worn.</summary>
    public object WearerOf(object item)
    {
        WornItem record = FindByItem(item);
        return record == null ? null : record.Wearer;
    }

    /// <summary>The bag name a worn item was put on under, or "" — the name `unequip` matches.</summary>
    public string WornNameOf(object item)
    {
        WornItem record = FindByItem(item);
        return record == null ? "" : record.Name;
    }

    /// <summary>
    /// The name a carried instance shows the player (Task 37 F11): the roll's display name
    /// (`Fiery Ring`) when it has one, otherwise the bag name it was carried under. This is what
    /// `my bag items` lists, while `my bag` keeps the stack name (`Ring x2`).
    /// </summary>
    public string DisplayName(string name, object item)
    {
        ItemRoll roll = RollFor(item);
        if (roll != null && !string.IsNullOrEmpty(roll.DisplayName))
            return roll.DisplayName;
        return name ?? "";
    }

    private WornItem FindByItem(object item)
    {
        foreach (WornItem record in applied)
            if (ReferenceEquals(record.Item, item))
                return record;
        return null;
    }

    private WornItem FindByWearerAndName(object wearer, string name)
    {
        string wanted = name ?? "";
        foreach (WornItem record in applied)
            if (ReferenceEquals(record.Wearer, wearer) &&
                string.Equals(record.Name, wanted, StringComparison.OrdinalIgnoreCase))
                return record;
        return null;
    }

    private static List<ItemStat> RollStatsOf(ItemRoll roll)
    {
        var stats = new List<ItemStat>();
        if (roll == null)
            return stats;
        foreach (ItemStat stat in roll.Stats)
        {
            if (string.IsNullOrEmpty(stat.Stat) || stat.Value == 0)
                continue;
            stats.Add(new ItemStat(stat.Stat, stat.Value));
        }
        return stats;
    }

    private static void Subtract(EventVariables variables, WornItem record)
    {
        foreach (ItemStat stat in record.Stats)
        {
            double current = variables.GetLocal(record.Wearer, stat.Stat).AsNumber();
            double next = current - stat.Value;
            variables.SetLocal(record.Wearer, stat.Stat, ValueBox.OfNumber(next));
        }
    }
}
