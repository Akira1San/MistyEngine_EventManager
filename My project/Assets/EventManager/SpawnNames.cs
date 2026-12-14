using System;

/// <summary>
/// Names for spawned instances (62f, Flax <c>Runtime/SpawnNames.cs</c>). A template starts with
/// the asset's actor name, so a second spawn would collide with the first and a name lookup could
/// only ever find one of them. Spawned copies get a numbered name instead
/// ("Hero", "Hero 2", "Hero 3", …).
///
/// The rule is ported and checked but <b>nothing calls it yet</b>: renaming every fresh clone would
/// change how every name lookup in the runtime finds an actor, and no sheet asked for it. A task
/// that wants numbered spawns wires it where that sheet needs the distinction.
/// </summary>
public static class SpawnNames
{
    /// <summary>
    /// First free name starting from <paramref name="desired"/>: the name itself, then
    /// "&lt;name&gt; 2", "&lt;name&gt; 3", … <paramref name="taken"/> decides whether a name is
    /// already in use. An empty desired name becomes "Spawned".
    /// </summary>
    public static string Unique(string desired, Func<string, bool> taken)
    {
        string first = string.IsNullOrEmpty(desired) ? "Spawned" : desired.Trim();
        if (first.Length == 0)
            first = "Spawned";
        if (taken == null || !taken(first))
            return first;
        for (int i = 2; i < 1000; i++)
        {
            string candidate = first + " " + i;
            if (!taken(candidate))
                return candidate;
        }
        return first + " " + Guid.NewGuid().ToString("N").Substring(0, 6);
    }
}
