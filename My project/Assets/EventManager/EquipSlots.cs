using System;
using Game;

/// <summary>
/// Equip slots (Task 37 F9 / Task_FPS Phase 6 Part F; ported from Flax `Runtime/EquipSlots.cs`):
/// the one rule that turns an item base's <c>&lt;Base&gt; Slot</c> data into the wearer variable
/// holding what is worn there. `ItemData.events` says a ring's slot is <c>ring</c>; that becomes
/// `my RingSlot`, so two rings cannot both be worn and any sheet or HUD can read the slot like
/// an ordinary variable.
///
/// Pure: no engine types, no globals of its own. A name with no base row (a hand-authored item)
/// has no slot, which is exactly the behaviour every shipped sheet had before F9.
/// </summary>
public static class EquipSlots
{
    /// <summary>The suffix every slot variable carries (`RingSlot`, `WeaponSlot`).</summary>
    public const string Suffix = "Slot";

    /// <summary>
    /// The wearer variable an item asks for, or "" when the item has no base (so `equip` keeps
    /// its old behaviour: no gate, no slot written).
    /// </summary>
    public static string VariableFor(EventVariables variables, string itemName)
    {
        if (string.IsNullOrEmpty(itemName) || variables == null)
            return "";
        if (!ItemData.TryGet(variables, itemName, out ItemBase item))
            return "";
        return VariableForSlot(item.Slot);
    }

    /// <summary>
    /// `ring` → `RingSlot`, `off hand` → `OffHandSlot`. A row that already spells the variable
    /// (`RingSlot`) is accepted as it is, so data can be explicit without doubling the suffix.
    /// </summary>
    public static string VariableForSlot(string slot)
    {
        if (string.IsNullOrEmpty(slot))
            return "";
        string trimmed = slot.Trim();
        if (trimmed.Length == 0)
            return "";
        if (trimmed.EndsWith(Suffix, StringComparison.OrdinalIgnoreCase))
            return Capitalize(trimmed);
        var letters = new System.Text.StringBuilder();
        bool capNext = true;
        foreach (char c in trimmed)
        {
            if (char.IsLetterOrDigit(c))
            {
                letters.Append(capNext ? char.ToUpperInvariant(c) : c);
                capNext = false;
            }
            else
            {
                capNext = true;
            }
        }
        if (letters.Length == 0)
            return "";
        return letters.ToString() + Suffix;
    }

    private static string Capitalize(string text)
    {
        return char.ToUpperInvariant(text[0]) + text.Substring(1);
    }
}
