using System;

/// <summary>
/// Names for spawned instances (62f, Flax <c>Runtime/SpawnNames.cs</c>). A template starts with
/// the asset's actor name, so a second spawn would collide with the first and a name lookup could
/// only ever find one of them. Spawned copies get a numbered name instead
/// ("Hero", "Hero 2", "Hero 3", …).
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

    /// <summary>
    /// Whether an actor is the named thing: its own name, or the name plus the number a spawn gave
    /// it, so "Bullet 2" answers `nearest Bullet`.
    /// </summary>
    public static bool Matches(string actorName, string wanted)
    {
        if (string.IsNullOrEmpty(actorName) || string.IsNullOrEmpty(wanted))
            return false;
        if (string.Equals(actorName.Trim(), wanted.Trim(), StringComparison.OrdinalIgnoreCase))
            return true;
        string prefix = wanted.Trim() + " ";
        string name = actorName.Trim();
        if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || name.Length <= prefix.Length)
            return false;
        for (int i = prefix.Length; i < name.Length; i++)
            if (name[i] < '0' || name[i] > '9')
                return false;
        return true;
    }
}
