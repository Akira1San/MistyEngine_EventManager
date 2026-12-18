using System;
using System.Collections.Generic;

/// <summary>
/// Persistent contact strength (task 66g): each observer remembers how strongly it knows
/// each target. Seeing a target reports full strength, hearing a sound reports half.
/// <see cref="Tick"/> decays every strength linearly to zero over six seconds and drops
/// the target when it reaches zero. The current target stays until another one is stronger
/// by more than a quarter, so a weak sighting cannot pull an attacker off its target.
/// </summary>
public sealed class ContactTable
{
    public const double DefaultDecaySeconds = 6.0;
    public const double DefaultSwitchMargin = 0.25;
    public const double SightStrength = 1.0;
    public const double HearStrength = 0.5;

    private sealed class Contact
    {
        public object Observer;
        public object Target;
        public double Strength;
    }

    private readonly List<Contact> entries = new List<Contact>();
    private readonly List<KeyValuePair<object, object>> current = new List<KeyValuePair<object, object>>();

    private static bool Same(object a, object b)
    {
        if (ReferenceEquals(a, b))
            return true;
        string sa = a as string;
        string sb = b as string;
        return sa != null && sb != null && string.Equals(sa, sb, StringComparison.OrdinalIgnoreCase);
    }

    private Contact Find(object observer, object target)
    {
        for (int i = 0; i < entries.Count; i++)
            if (Same(entries[i].Observer, observer) && Same(entries[i].Target, target))
                return entries[i];
        return null;
    }

    /// <summary>Records contact with a target; a weaker report never lowers a stronger one.</summary>
    public void Report(object observer, object target, double strength)
    {
        if (observer == null || target == null || strength <= 0)
            return;
        Contact entry = Find(observer, target);
        if (entry == null)
        {
            entry = new Contact { Observer = observer, Target = target };
            entries.Add(entry);
        }
        if (strength > entry.Strength)
            entry.Strength = Math.Min(strength, 1.0);
    }

    /// <summary>Ages every contact by <paramref name="elapsed"/> seconds and drops what reaches zero.</summary>
    public void Tick(double elapsed)
    {
        if (elapsed <= 0)
            return;
        double factor = Math.Max(0, 1.0 - elapsed / DefaultDecaySeconds);
        for (int i = entries.Count - 1; i >= 0; i--)
        {
            entries[i].Strength *= factor;
            if (entries[i].Strength <= 1e-9)
                entries.RemoveAt(i);
        }
    }

    /// <summary>The strength of one observer's contact with one target; 0 when unknown.</summary>
    public double StrengthOf(object observer, object target)
    {
        Contact entry = Find(observer, target);
        return entry == null ? 0 : entry.Strength;
    }

    /// <summary>The observer's current target: the strongest contact, kept while no other beats it by the margin.</summary>
    public object Strongest(object observer)
    {
        Contact best = null;
        for (int i = 0; i < entries.Count; i++)
            if (Same(entries[i].Observer, observer) && (best == null || entries[i].Strength > best.Strength))
                best = entries[i];

        object target = best == null ? null : best.Target;
        for (int i = 0; i < current.Count; i++)
        {
            if (!Same(current[i].Key, observer))
                continue;
            Contact held = Find(observer, current[i].Value);
            if (held != null && (best == null || best.Strength <= held.Strength + DefaultSwitchMargin))
                target = held.Target;
            current[i] = new KeyValuePair<object, object>(observer, target);
            return target;
        }
        if (target != null)
            current.Add(new KeyValuePair<object, object>(observer, target));
        return target;
    }

    /// <summary>Drops every contact of one observer.</summary>
    public void Forget(object observer)
    {
        entries.RemoveAll(e => Same(e.Observer, observer));
        current.RemoveAll(c => Same(c.Key, observer));
    }
}
