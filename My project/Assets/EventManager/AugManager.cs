using System;
using System.Collections.Generic;
using Game;

/// <summary>
/// The energy pool, cooldowns and Praxis behind the augmentations (Flax Task_FPS Phase 2), ported
/// from <c>Runtime/AugManager.cs</c> with its rules intact. Everything is a flat per-actor variable,
/// so a sheet unlocks, switches and gates augs with the words it already has (`set`, `add`,
/// `when <var> changes`) and this class only keeps the pool honest. No engine types live here and
/// no aug name is written in C#: the manager finds its augs by variable name, so `Aug_Cloak`,
/// `Aug_Legs` and `Aug_SomebodyElsesIdea` are all the same thing to it.
///
/// <b>Ported whole:</b> the variable convention (`Aug_<Name>` level, `_Active`, `_Cooldown`,
/// `_Drain`, `_Speed`, `_Hide`; `AugEnergy` / `AugEnergyMax` / `AugEnergyRegen`; `Praxis`), the
/// activation floor, the drain and regen, the exhaustion switch-off, the cooldown tick, the speed
/// product and the Praxis spend. <b>One deviation:</b> the source hid a cloaked body by draw pass
/// (`DrawModes = None`); this engine has no draw passes, so the bridge turns the actor's
/// <c>Renderer</c> components off instead and remembers which were on
/// (<c>EventRuntime.Augs.cs</c>).
///
/// <b>Name trap, kept from the source:</b> the knob suffixes are matched without case, so an aug
/// called <c>Speed</c> (<c>Aug_Speed</c>) ends in <c>_Speed</c> and is read as that knob, never as a
/// level. The same goes for <c>Active</c>, <c>Cooldown</c>, <c>Drain</c> and <c>Hide</c>. Name an aug
/// <c>Haste</c> or <c>Legs</c> instead.
///
/// The tick drains the pool once per active aug, writes `false` into an active flag the moment the
/// pool cannot pay for it, and ticks every cooldown down, so a sheet needs no
/// `when every 0.1 seconds` bookkeeping. It also refuses an active flag its sheet wrote while the
/// aug is locked, still cooling down, or the pool is under the 10-energy activation floor: the
/// rules hold whether or not every `.events` gate was written.
/// </summary>

/// <summary>What one <see cref="AugManager.Tick"/> changed (Task_FPS Phase 2).</summary>
public sealed class AugTickReport
{
    /// <summary>The pool after the tick.</summary>
    public double Energy;

    /// <summary>True when the pool ran out this tick and every active aug was switched off.</summary>
    public bool Depleted;

    /// <summary>True when at least one aug is still on after the tick.</summary>
    public bool AnyActive;

    /// <summary>The augs written off this tick: the pool ran out, or a flag the sheet set
    /// could not be allowed (locked, on cooldown, or below the activation floor).</summary>
    public readonly List<string> Deactivated = new List<string>();

    /// <summary>The augs whose cooldown reached 0 on this tick, so a sheet can say so.</summary>
    public readonly List<string> Ready = new List<string>();
}

/// <summary>
/// The energy pool, cooldowns and Praxis behind the Deus Ex augmentations (Task_FPS Phase 2).
/// Everything is a flat per-actor variable, so a sheet unlocks, switches and gates augs with
/// the words it already has (`set`, `add`, `when &lt;var&gt; changes`, `hide`, `jump`) and this class
/// only keeps the pool honest. No Flax types live here and no aug name is written in C#: the
/// manager finds its augs by variable name, so `Aug_Cloak`, `Aug_Legs` and `Aug_SomebodyElsesIdea`
/// are all the same thing to it.
///
/// Variable convention:
/// <list type="bullet">
/// <item><c>my Praxis</c> — spendable unlock currency.</item>
/// <item><c>my Aug_&lt;Name&gt;</c> — the aug's level; 0 (or unset) is locked.</item>
/// <item><c>my Aug_&lt;Name&gt;_Active</c> — on/off flag, written by the sheet.</item>
/// <item><c>my Aug_&lt;Name&gt;_Cooldown</c> — seconds left before it may start again.</item>
/// <item><c>my Aug_&lt;Name&gt;_Drain</c> — optional energy per second while on (default 10).</item>
/// <item><c>my Aug_&lt;Name&gt;_Speed</c> — optional move-speed multiplier while on.</item>
/// <item><c>my Aug_&lt;Name&gt;_Hide</c> — optional "hide the body" flag while on.</item>
/// <item><c>my AugEnergy</c> / <c>my AugEnergyMax</c> / <c>my AugEnergyRegen</c> — the pool.</item>
/// </list>
///
/// The tick drains the pool once per active aug, writes <c>false</c> into an active flag the
/// moment the pool cannot pay for it, and ticks every cooldown down — so a sheet needs no
/// `when every 0.1 seconds` bookkeeping. It also refuses an active flag its sheet wrote while
/// the aug is locked, still cooling down, or the pool is under the 10-energy activation floor:
/// the rules hold whether or not every `.events` gate was written.
/// </summary>
public sealed class AugManager
{
    /// <summary>The prefix that makes a variable an aug level.</summary>
    public const string Prefix = "Aug_";

    public const string ActiveSuffix = "_Active";
    public const string CooldownSuffix = "_Cooldown";
    public const string DrainSuffix = "_Drain";
    public const string SpeedSuffix = "_Speed";
    public const string HideSuffix = "_Hide";

    /// <summary>The pool the drain and refill are written back to.</summary>
    public const string EnergyVariable = "AugEnergy";

    /// <summary>Optional ceiling for the pool; the default is <see cref="DefaultMaxEnergy"/>.</summary>
    public const string MaxEnergyVariable = "AugEnergyMax";

    /// <summary>Optional refill per second with nothing active; 0 means the pool never refills.</summary>
    public const string RegenVariable = "AugEnergyRegen";

    /// <summary>`my Praxis` — the unlock currency.</summary>
    public const string PraxisVariable = "Praxis";

    public const double DefaultMaxEnergy = 100.0;

    /// <summary>What one active aug costs per second when it sets no `_Drain` of its own.</summary>
    public const double DefaultDrainPerSecond = 10.0;

    /// <summary>A pool with nothing on refills at this rate, so a cloak is not a one-off.</summary>
    public const double DefaultRegenPerSecond = 4.0;

    /// <summary>An aug cannot be switched on with the pool at or below this, so a drain of 1
    /// per second never lets an aug flicker on for a frame at 0.</summary>
    public const double ActivationEnergy = 10.0;

    /// <summary>Bounds on the product of two `_Speed` values, so a typo cannot freeze or
    /// teleport an actor.</summary>
    public const double MinSpeedFactor = 0.1;
    public const double MaxSpeedFactor = 10.0;

    private readonly Func<string, ValueBox> read;
    private readonly Action<string, ValueBox> write;
    private readonly Func<IEnumerable<string>> names;

    /// <summary>The augs that were on last tick, so a flag that appears out of nowhere is
    /// still checked against its cooldown and the activation floor.</summary>
    private readonly HashSet<string> wasActive = new HashSet<string>();

    public AugManager(Func<string, ValueBox> read, Action<string, ValueBox> write,
        Func<IEnumerable<string>> names)
    {
        this.read = read;
        this.write = write;
        this.names = names;
    }

    /// <summary>A manager over one actor's flat variables: `my Aug_*`, `my AugEnergy`,
    /// `my Praxis` are the actor's own.</summary>
    public static AugManager For(EventVariables variables, object host)
    {
        if (variables == null)
            return new AugManager(null, null, null);
        return new AugManager(
            name => variables.HasLocal(host, name) ? variables.GetLocal(host, name) : new ValueBox(),
            (name, value) => variables.SetLocal(host, name, value),
            () => variables.LocalNames(host));
    }

    // --- naming (the whole point: no aug is special) -------------------------------------

    /// <summary>True for an aug level variable: `Aug_` and none of the suffixes that make a
    /// level into a flag, a cooldown or one of the optional knobs.</summary>
    public static bool IsLevelVariable(string name)
    {
        if (string.IsNullOrEmpty(name) || !name.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
            return false;
        return !EndsWith(name, ActiveSuffix) && !EndsWith(name, CooldownSuffix) &&
               !EndsWith(name, DrainSuffix) && !EndsWith(name, SpeedSuffix) &&
               !EndsWith(name, HideSuffix);
    }

    /// <summary>`Cloak` or `Aug_Cloak` → the full level variable.</summary>
    public static string LevelVariable(string name)
    {
        string trimmed = name == null ? "" : name.Trim();
        if (trimmed.Length == 0)
            return "";
        return trimmed.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) ? trimmed : Prefix + trimmed;
    }

    /// <summary>`Aug_Cloak` → `Cloak`, so a report or a warning reads like the sheet.</summary>
    public static string AugName(string levelVariable)
    {
        string trimmed = levelVariable == null ? "" : levelVariable.Trim();
        return trimmed.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)
            ? trimmed.Substring(Prefix.Length)
            : trimmed;
    }

    public static string ActiveVariable(string name) => LevelVariable(name) + ActiveSuffix;
    public static string CooldownVariable(string name) => LevelVariable(name) + CooldownSuffix;
    public static string DrainVariable(string name) => LevelVariable(name) + DrainSuffix;
    public static string SpeedVariable(string name) => LevelVariable(name) + SpeedSuffix;
    public static string HideVariable(string name) => LevelVariable(name) + HideSuffix;

    private static bool EndsWith(string name, string suffix)
        => name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase);

    // --- reads ---------------------------------------------------------------------------

    private ValueBox Read(string name)
    {
        if (read == null || string.IsNullOrEmpty(name))
            return new ValueBox();
        return read(name) ?? new ValueBox();
    }

    private void Write(string name, ValueBox value)
    {
        write?.Invoke(name, value);
    }

    /// <summary>Every aug this actor has a level for, sorted so two runs replay alike.</summary>
    public List<string> AugNames()
    {
        var found = new List<string>();
        if (names == null)
            return found;
        foreach (string name in names() ?? Array.Empty<string>())
            if (IsLevelVariable(name) && !found.Contains(name))
                found.Add(name);
        found.Sort(StringComparer.Ordinal);
        return found;
    }

    public double Level(string name) => Read(LevelVariable(name)).AsNumber();
    public bool IsActive(string name) => Read(ActiveVariable(name)).AsBoolean();
    public double Cooldown(string name) => Math.Max(0.0, Read(CooldownVariable(name)).AsNumber());
    public double Energy() => Math.Max(0.0, Read(EnergyVariable).AsNumber());
    public double Praxis() => Math.Max(0.0, Read(PraxisVariable).AsNumber());

    public double MaxEnergy()
    {
        ValueBox box = Read(MaxEnergyVariable);
        if (box.IsNone())
            return DefaultMaxEnergy;
        double max = box.AsNumber();
        return max > 0.0 ? max : DefaultMaxEnergy;
    }

    public double RegenPerSecond()
    {
        ValueBox box = Read(RegenVariable);
        return box.IsNone() ? DefaultRegenPerSecond : Math.Max(0.0, box.AsNumber());
    }

    public double DrainPerSecond(string name)
    {
        ValueBox box = Read(DrainVariable(name));
        if (box.IsNone())
            return DefaultDrainPerSecond;
        double drain = box.AsNumber();
        return drain >= 0.0 ? drain : DefaultDrainPerSecond;
    }

    /// <summary>
    /// Everything the active augs multiply the move speed by: 1 with nothing on, otherwise the
    /// product of each active aug's `my Aug_&lt;Name&gt;_Speed`, clamped so a typo cannot stop
    /// an actor dead or launch it. A designer who computes `my Pace` in the sheet never needs
    /// this; it is the C#-side alternative the same variables feed.
    /// </summary>
    public double SpeedFactor()
    {
        double factor = 1.0;
        foreach (string name in AugNames())
        {
            if (!IsActive(name))
                continue;
            ValueBox box = Read(SpeedVariable(name));
            if (box.IsNone())
                continue;
            double value = box.AsNumber();
            if (value > 0.0)
                factor *= value;
        }
        return Math.Max(MinSpeedFactor, Math.Min(MaxSpeedFactor, factor));
    }

    /// <summary>True while any active aug asks for its body to be hidden
    /// (`my Aug_&lt;Name&gt;_Hide`), which is how cloak stays visual without a word.</summary>
    public bool HidesBody()
    {
        foreach (string name in AugNames())
            if (IsActive(name) && Read(HideVariable(name)).AsBoolean())
                return true;
        return false;
    }

    // --- Praxis --------------------------------------------------------------------------

    /// <summary>Takes <paramref name="cost"/> out of `my Praxis`; false (and nothing spent)
    /// when the purse is short.</summary>
    public bool TrySpendPraxis(double cost)
    {
        double purse = Praxis();
        double price = Math.Max(0.0, cost);
        if (purse + 1e-9 < price)
            return false;
        Write(PraxisVariable, ValueBox.OfNumber(Math.Max(0.0, purse - price)));
        return true;
    }

    /// <summary>Spends the Praxis and raises that aug's level by one. A refused cost leaves
    /// the level alone, so an unlock can never be half-paid.</summary>
    public bool TryUnlock(string name, double cost)
    {
        if (!TrySpendPraxis(cost))
            return false;
        Write(LevelVariable(name), ValueBox.OfNumber(Level(name) + 1.0));
        return true;
    }

    // --- activation ----------------------------------------------------------------------

    /// <summary>Unlocked, off cooldown, and enough energy in the pool to pay for a while.</summary>
    public bool CanActivate(string name)
        => Level(name) > 0.0 && Cooldown(name) <= 0.0 && Energy() > ActivationEnergy;

    /// <summary>Writes the active flag when the rules allow it; false leaves the aug off.</summary>
    public bool TryActivate(string name)
    {
        if (!CanActivate(name))
            return false;
        Write(ActiveVariable(name), ValueBox.OfBoolean(true));
        wasActive.Add(LevelVariable(name));
        return true;
    }

    /// <summary>Writes the active flag off. The sheet decides whether that also starts a
    /// cooldown (`set my Aug_&lt;Name&gt;_Cooldown to 3`).</summary>
    public void Deactivate(string name)
    {
        Write(ActiveVariable(name), ValueBox.OfBoolean(false));
        wasActive.Remove(LevelVariable(name));
    }

    // --- the tick ------------------------------------------------------------------------

    /// <summary>
    /// One tick of the pool and the cooldowns. Active flags that cannot be paid for, are
    /// locked, are still cooling down or start under the activation floor are written false
    /// first; then each remaining active aug drains its own rate, exhaustion switches every
    /// one of them off, and every cooldown loses the tick's seconds.
    /// </summary>
    public AugTickReport Tick(double deltaTime)
    {
        var report = new AugTickReport();
        List<string> augNames = AugNames();
        double max = MaxEnergy();
        double energy = Math.Min(max, Energy());

        var active = new List<string>();
        foreach (string name in augNames)
        {
            string levelVariable = LevelVariable(name);
            if (!IsActive(levelVariable))
            {
                wasActive.Remove(levelVariable);
                continue;
            }
            bool allowed = Level(levelVariable) > 0.0 &&
                           (wasActive.Contains(levelVariable) ||
                            (Cooldown(levelVariable) <= 0.0 && energy > ActivationEnergy));
            if (!allowed)
            {
                Write(ActiveVariable(levelVariable), ValueBox.OfBoolean(false));
                report.Deactivated.Add(levelVariable);
                wasActive.Remove(levelVariable);
                continue;
            }
            active.Add(levelVariable);
        }

        if (deltaTime > 0.0)
        {
            if (active.Count > 0)
            {
                double drain = 0.0;
                foreach (string name in active)
                    drain += DrainPerSecond(name);
                energy = Math.Max(0.0, energy - drain * deltaTime);
                if (energy <= 0.0)
                {
                    foreach (string name in active)
                    {
                        Write(ActiveVariable(name), ValueBox.OfBoolean(false));
                        report.Deactivated.Add(name);
                    }
                    active.Clear();
                    report.Depleted = true;
                }
            }
            else
            {
                energy = Math.Min(max, energy + RegenPerSecond() * deltaTime);
            }

            foreach (string name in augNames)
            {
                double cooldown = Cooldown(name);
                if (cooldown <= 0.0)
                    continue;
                double next = Math.Max(0.0, cooldown - deltaTime);
                Write(CooldownVariable(name), ValueBox.OfNumber(next));
                if (next <= 0.0)
                    report.Ready.Add(LevelVariable(name));
            }
        }

        if (Math.Abs(Read(EnergyVariable).AsNumber() - energy) > 1e-9)
            Write(EnergyVariable, ValueBox.OfNumber(energy));

        wasActive.Clear();
        foreach (string name in active)
            wasActive.Add(name);

        report.Energy = energy;
        report.AnyActive = active.Count > 0;
        return report;
    }
}
