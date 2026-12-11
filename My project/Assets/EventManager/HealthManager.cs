using System;
using System.Collections.Generic;
using Game;

/// <summary>The outcome of one <see cref="HealthManager.Damage"/> call.</summary>
public struct DamageResult
{
    /// <summary>The damage left after armor: what the shield and health then absorb.</summary>
    public double Mitigated;
    /// <summary>How much the shield soaked up.</summary>
    public double AbsorbedByShield;
    /// <summary>How much came off <c>my Health</c>.</summary>
    public double HealthLost;
    /// <summary>True when this hit took health from above 0 to 0.</summary>
    public bool Died;
}

/// <summary>
/// Per-unit health (port of Flax <c>Runtime/HealthManager.cs</c>, Task 18 Part G / 13.7f).
/// <c>my Health</c>, <c>my MaxHealth</c>, <c>my Shield</c>, <c>my MaxShield</c> and
/// <c>my Armor</c> are ordinary per-actor variables, but writes made with <c>set</c> / <c>add</c> /
/// <c>deduct</c> go through here so they stay inside their bounds:
/// <list type="bullet">
/// <item><c>set Health to &lt;n&gt;</c> clamps to 0..MaxHealth.</item>
/// <item><c>set Shield to &lt;n&gt;</c> clamps to 0..MaxShield.</item>
/// <item><c>add -&lt;n&gt; to Health</c> (and <c>deduct n from Health</c>) is the damage path:
/// <c>my Armor</c> is subtracted first, <c>my Shield</c> absorbs what is left, and only the
/// remainder comes off <c>my Health</c> — which never goes below 0, so
/// <c>when my Health becomes 0</c> fires exactly once.</item>
/// <item><c>add &lt;n&gt; to Health</c> heals, clamped at MaxHealth.</item>
/// </list>
/// <c>my Mana</c> / <c>my MaxMana</c> are the same kind of stat (Flax Task 37 F4), minus the body:
/// a write clamps to 0..MaxMana and <c>MaxMana</c> applies its ceiling. Flax's <c>cast</c> is what
/// spends through <see cref="TrySpendMana"/>; that verb is not ported yet, so only the bounds are
/// live here.
///
/// An actor whose sheet never set any of these keeps the historical behaviour (plain arithmetic,
/// no clamping, no warnings), so existing .events files are unchanged.
/// </summary>
public static class HealthManager
{
    public const string Health = "Health";
    public const string MaxHealth = "MaxHealth";
    public const string Shield = "Shield";
    public const string MaxShield = "MaxShield";
    public const string Armor = "Armor";
    public const string Mana = "Mana";
    public const string MaxMana = "MaxMana";

    private static readonly Dictionary<string, string> Aliases = BuildAliases();

    /// <summary>Every spelling a sheet may have stored a stat under, in read order. A sheet
    /// that writes `my Max Health` keeps that spelling; the stat is still the same value.</summary>
    private static readonly Dictionary<string, string[]> Spellings = BuildSpellings();

    private static Dictionary<string, string> BuildAliases()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        Add(map, Health, "Health", "HP", "Hit Points", "HitPoints");
        Add(map, MaxHealth, "MaxHealth", "Max Health", "Max HP", "MaxHP", "Max Hit Points");
        Add(map, Shield, "Shield", "Shields");
        Add(map, MaxShield, "MaxShield", "Max Shield", "Max Shields");
        Add(map, Armor, "Armor", "Armour");
        Add(map, Mana, "Mana", "MP", "Mana Points", "ManaPoints");
        Add(map, MaxMana, "MaxMana", "Max Mana", "Max MP", "MaxMP", "Max Mana Points");
        return map;
    }

    private static void Add(Dictionary<string, string> map, string stat, params string[] names)
    {
        foreach (string name in names)
            map[Normalize(name)] = stat;
    }

    private static Dictionary<string, string[]> BuildSpellings()
    {
        return new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            [Health] = new[] { "Health", "health", "HP", "hp", "Hit Points", "hit points" },
            [MaxHealth] = new[]
            {
                "MaxHealth", "maxhealth", "Max Health", "max health",
                "MaxHP", "maxhp", "Max HP", "max hp", "Max Hit Points", "max hit points",
            },
            [Shield] = new[] { "Shield", "shield", "Shields", "shields" },
            [MaxShield] = new[]
            {
                "MaxShield", "maxshield", "Max Shield", "max shield", "Max Shields", "max shields",
            },
            [Armor] = new[] { "Armor", "armor", "Armour", "armour" },
            [Mana] = new[] { "Mana", "mana", "MP", "mp", "Mana Points", "mana points" },
            [MaxMana] = new[]
            {
                "MaxMana", "maxmana", "Max Mana", "max mana",
                "MaxMP", "maxmp", "Max MP", "max mp", "Max Mana Points", "max mana points",
            },
        };
    }

    /// <summary>Trims, collapses whitespace and lowercases a written name for lookup.</summary>
    private static string Normalize(string name)
    {
        if (string.IsNullOrEmpty(name))
            return "";
        var parts = name.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        return string.Join(" ", parts).ToLowerInvariant();
    }

    /// <summary>True when <paramref name="name"/> spells a health stat; returns its
    /// canonical spelling (<c>Health</c>, <c>MaxHealth</c>, <c>Shield</c>,
    /// <c>MaxShield</c>, <c>Armor</c>, <c>Mana</c> or <c>MaxMana</c>).</summary>
    public static bool TryStat(string name, out string stat)
    {
        return Aliases.TryGetValue(Normalize(name), out stat);
    }

    public static bool IsStat(string name)
    {
        return TryStat(name, out _);
    }

    /// <summary>True when the actor already holds this stat under any spelling (`Health`,
    /// `health`, `Max Health`) — what a buff asks before it captures a base (38c).</summary>
    public static bool Exists(EventVariables variables, object actor, string stat)
    {
        if (variables == null || actor == null)
            return false;
        return HasAny(variables, actor, Candidate(TryStat(stat, out string canonical) ? canonical : stat));
    }

    /// <summary>The spelling the sheet already uses for this stat, else
    /// <paramref name="fallback"/> — so a buff writes `my Max Health` back where the sheet wrote it.</summary>
    public static string ExistingSpelling(EventVariables variables, object actor, string stat, string fallback)
    {
        return ExistingName(variables, actor, TryStat(stat, out string canonical) ? canonical : stat, fallback);
    }

    /// <summary>The stat's current value, read from whichever spelling the sheet used
    /// (<c>my Health</c> or <c>my health</c>). Never warns; a missing stat is 0.</summary>
    public static double Read(EventVariables variables, object actor, string stat)
    {
        return TryReadLocal(variables, actor, Candidate(stat), out ValueBox value) ? value.AsNumber() : 0;
    }

    /// <summary>
    /// Assigns a stat, keeping it in range. Health and Shield clamp to their maximum
    /// when the sheet declared one, and never go below 0. Setting a maximum also pulls
    /// the current value down into it. An actor with none of these variables yet keeps
    /// the plain assignment behaviour.
    /// </summary>
    /// <remarks>
    /// Returns <see cref="TookLastPoint"/>'s edge: true when this write took the actor's health
    /// from above 0 to 0, so a building killed by `set Health to 0` raises the same
    /// `when &lt;building&gt; is destroyed` push a `damage` hit does. Every other write answers
    /// false, and callers that only wanted the write may ignore it.
    /// </remarks>
    public static bool Set(EventVariables variables, object actor, string name, double value)
    {
        if (variables == null || actor == null)
            return false;
        double before = Read(variables, actor, Health);
        SetCore(variables, actor, name, value);
        return TookLastPoint(before, Read(variables, actor, Health));
    }

    /// <summary>
    /// The death edge one write answers: health was above 0 and is now 0 (or below, for a
    /// legacy value). A write on an actor already at 0 is not a death, so a second
    /// `set Health to 0` raises nothing.
    /// </summary>
    public static bool TookLastPoint(double before, double after)
    {
        return before > 0 && after <= 0;
    }

    private static void SetCore(EventVariables variables, object actor, string name, double value)
    {
        if (variables == null || actor == null)
            return;
        if (!TryStat(name, out string stat))
        {
            variables.SetLocal(actor, name, ValueBox.OfNumber(value));
            return;
        }

        // A maximum always applies its ceiling, even the first time it is written.
        if (stat == MaxHealth)
        {
            double ceiling = Math.Max(0, value);
            Write(variables, actor, stat, name, ceiling);
            string healthName = ExistingName(variables, actor, Health, name);
            if (TryReadLocal(variables, actor, healthName, out ValueBox health) && health.AsNumber() > ceiling)
                variables.SetLocal(actor, healthName, ValueBox.OfNumber(ceiling));
            return;
        }
        if (stat == MaxShield)
        {
            double ceiling = Math.Max(0, value);
            Write(variables, actor, stat, name, ceiling);
            string shieldName = ExistingName(variables, actor, Shield, name);
            if (TryReadLocal(variables, actor, shieldName, out ValueBox shield) && shield.AsNumber() > ceiling)
                variables.SetLocal(actor, shieldName, ValueBox.OfNumber(ceiling));
            return;
        }
        if (stat == MaxMana)
        {
            double ceiling = Math.Max(0, value);
            Write(variables, actor, stat, name, ceiling);
            string manaName = ExistingName(variables, actor, Mana, name);
            if (TryReadLocal(variables, actor, manaName, out ValueBox mana) && mana.AsNumber() > ceiling)
                variables.SetLocal(actor, manaName, ValueBox.OfNumber(ceiling));
            return;
        }

        if (!IsTracked(variables, actor, stat))
        {
            // None of the actor's health variables exist yet: plain assignment, so a
            // sheet that only ever used `my health` behaves exactly as before.
            variables.SetLocal(actor, name, ValueBox.OfNumber(value));
            return;
        }

        double upper = stat == Health ? MaxOf(variables, actor, MaxHealth)
                     : stat == Shield ? MaxOf(variables, actor, MaxShield)
                     : stat == Mana ? MaxOf(variables, actor, MaxMana)
                     : double.MaxValue;
        double clamped = Math.Max(0, upper == double.MaxValue ? value : Math.Min(value, upper));
        Write(variables, actor, stat, name, clamped);
    }

    /// <summary>
    /// Adds to a stat. A negative amount on <c>Health</c> is damage and goes through
    /// <see cref="Damage"/> (armor, then shield, then health); anything else is a plain
    /// add that clamps like <see cref="Set"/>.
    /// </summary>
    /// <remarks>The same death edge as <see cref="Set"/>: `add -30 to Health` that lands on 0
    /// answers true, so the building's `is destroyed` push does not depend on the verb.</remarks>
    public static bool Add(EventVariables variables, object actor, string name, double delta)
    {
        if (variables == null || actor == null)
            return false;
        double before = Read(variables, actor, Health);
        AddCore(variables, actor, name, delta);
        return TookLastPoint(before, Read(variables, actor, Health));
    }

    private static void AddCore(EventVariables variables, object actor, string name, double delta)
    {
        if (variables == null || actor == null)
            return;
        if (!TryStat(name, out string stat))
        {
            double legacy = TryReadLocal(variables, actor, name, out ValueBox box) ? box.AsNumber() : 0;
            variables.SetLocal(actor, name, ValueBox.OfNumber(legacy + delta));
            return;
        }
        if (stat == MaxHealth || stat == MaxShield || stat == MaxMana)
        {
            // `add 20 to MaxHealth` raises the ceiling and keeps the current value below it.
            Set(variables, actor, name, Read(variables, actor, stat) + delta);
            return;
        }
        if (!IsTracked(variables, actor, stat))
        {
            double legacy = TryReadLocal(variables, actor, name, out ValueBox box) ? box.AsNumber() : 0;
            variables.SetLocal(actor, name, ValueBox.OfNumber(legacy + delta));
            return;
        }
        if (stat == Health && delta < 0)
        {
            Damage(variables, actor, -delta);
            return;
        }
        Set(variables, actor, name, Read(variables, actor, stat) + delta);
    }

    /// <summary>
    /// Takes a hit: <c>my Armor</c> reduces the amount, <c>my Shield</c> absorbs what is
    /// left, and the remainder comes off <c>my Health</c>, which clamps at 0. A stat that
    /// was never set counts as 0, so an actor with no health variables is left alone by
    /// this path (it is only reached through the tracked branch of <see cref="Add"/>).
    /// </summary>
    public static DamageResult Damage(EventVariables variables, object actor, double amount)
    {
        var result = new DamageResult();
        if (variables == null || actor == null || amount <= 0)
            return result;

        // A unit already at 0 (or below, a legacy negative left by the old arithmetic)
        // is dead: further hits change nothing, so `when my Health becomes 0` cannot fire
        // again from walking further down.
        double before = Read(variables, actor, Health);
        if (IsTracked(variables, actor, Health) && before <= 0)
            return result;

        double armor = Math.Max(0, Read(variables, actor, Armor));
        result.Mitigated = Math.Max(0, amount - armor);

        double shield = Read(variables, actor, Shield);
        double absorbed = Math.Min(shield, result.Mitigated);
        if (absorbed > 0)
        {
            string shieldName = ExistingName(variables, actor, Shield, Shield);
            variables.SetLocal(actor, shieldName, ValueBox.OfNumber(shield - absorbed));
            result.AbsorbedByShield = absorbed;
        }

        double remaining = result.Mitigated - absorbed;
        double after = Math.Max(0, before - remaining);
        if (after != before)
        {
            string healthName = ExistingName(variables, actor, Health, Health);
            variables.SetLocal(actor, healthName, ValueBox.OfNumber(after));
            result.HealthLost = before - after;
            result.Died = before > 0 && after <= 0;
        }
        return result;
    }

    /// <summary>True when the sheet has declared this stat (or its maximum), which is
    /// what opts an actor into clamping. Uses whichever spelling it wrote.</summary>
    private static bool IsTracked(EventVariables variables, object actor, string stat)
    {
        if (variables == null || actor == null)
            return false;
        if (HasAny(variables, actor, Candidate(stat)))
            return true;
        if (stat == Health && HasAny(variables, actor, Candidate(MaxHealth)))
            return true;
        if (stat == Shield && HasAny(variables, actor, Candidate(MaxShield)))
            return true;
        if (stat == Mana && HasAny(variables, actor, Candidate(MaxMana)))
            return true;
        return false;
    }

    /// <summary>
    /// Spends from an actor's own mana pool: false when the actor never declared
    /// <c>my Mana</c> (no purse, so nothing to spend) or holds less than
    /// <paramref name="cost"/>. A successful spend goes through
    /// <see cref="Add(EventVariables, object, string, double)"/>, so it keeps the same
    /// 0..MaxMana bounds as every other write. A zero cost spends nothing and succeeds.
    /// </summary>
    public static bool TrySpendMana(EventVariables variables, object actor, double cost)
    {
        if (cost <= 0)
            return true;
        if (variables == null || actor == null || !HasAny(variables, actor, Candidate(Mana)))
            return false;
        if (Read(variables, actor, Mana) < cost)
            return false;
        Add(variables, actor, Mana, -cost);
        return true;
    }

    private static double MaxOf(EventVariables variables, object actor, string stat)
    {
        return TryReadLocal(variables, actor, Candidate(stat), out ValueBox value)
            ? Math.Max(0, value.AsNumber())
            : double.MaxValue;
    }

    /// <summary>The spellings a canonical stat can have been stored under.</summary>
    private static string[] Candidate(string stat)
    {
        return Spellings.TryGetValue(stat, out string[] names) ? names : new[] { stat };
    }

    private static bool HasAny(EventVariables variables, object actor, string[] names)
    {
        foreach (string name in names)
            if (variables.HasLocal(actor, name))
                return true;
        return false;
    }

    private static bool TryReadLocal(EventVariables variables, object actor, string name, out ValueBox value)
    {
        return TryReadLocal(variables, actor, new[] { name }, out value);
    }

    private static bool TryReadLocal(EventVariables variables, object actor, string[] names, out ValueBox value)
    {
        value = new ValueBox();
        if (variables == null || actor == null)
            return false;
        foreach (string name in names)
        {
            if (!variables.HasLocal(actor, name))
                continue;
            value = variables.GetLocal(actor, name);
            return true;
        }
        return false;
    }

    /// <summary>Writes under the canonical stat name, unless the sheet already used the
    /// written spelling (so <c>my health</c> and <c>my Health</c> never fork).</summary>
    private static void Write(EventVariables variables, object actor, string stat, string written, double value)
    {
        variables.SetLocal(actor, ExistingName(variables, actor, stat, written), ValueBox.OfNumber(value));
    }

    /// <summary>The spelling the sheet already uses for this stat, else
    /// <paramref name="fallback"/>.</summary>
    private static string ExistingName(EventVariables variables, object actor, string stat, string fallback)
    {
        if (variables == null || actor == null)
            return fallback;
        foreach (string name in Candidate(stat))
            if (variables.HasLocal(actor, name))
                return name;
        return fallback;
    }
}
