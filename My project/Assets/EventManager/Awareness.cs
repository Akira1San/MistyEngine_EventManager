using System;
using System.Collections.Generic;

/// <summary>
/// The pure half of the stealth system (Flax <c>Task_FPS</c> Phase 3 Part A), ported from
/// <c>Runtime/AwarenessRegistry.cs</c>: the one piece of shared state the event language cannot keep —
/// the Last Known Player Position (LKP) every guard can investigate, and the alert level of each
/// authored zone.
///
/// Alert state itself is NOT here. Each guard owns its own <c>my mode</c> (<c>normal</c> /
/// <c>suspicious</c> / <c>alarmed</c> / <c>hostile</c>, plus <c>down</c> for a body), and
/// <c>when &lt;var&gt; changes</c> is how its sheet reacts. A C# copy keyed by enemy name would be a
/// second source of truth that could disagree with the sheet, so this class only answers "where was
/// the player last seen, how long ago, and how hot is each zone".
///
/// <c>EventRuntime.Stealth.cs</c> is the thin half: it reads the opt-in sheets' modes and zones,
/// reports a sighting while any guard is alarmed or hostile, writes the numbers into ordinary
/// globals, and moves the designer's beacon actor to the LKP so a guard can simply say
/// <c>goto LastKnown</c> (no coordinate word exists).
/// </summary>
public sealed class Awareness
{
    // ---- mode ranks: the four alert states, plus a downed body ----------------------------
    public const int DownRank = -1;
    public const int NormalRank = 0;
    public const int SuspiciousRank = 1;
    public const int AlarmedRank = 2;
    public const int HostileRank = 3;

    /// <summary>How long a sighting stays meaningful without a fresh one, in seconds.</summary>
    public const double DefaultMemorySeconds = 30.0;

    // ---- the globals the runtime writes (they are ordinary variables to a sheet) ----------
    public const string PositionXVariable = "LastKnownPlayerX";
    public const string PositionYVariable = "LastKnownPlayerY";
    public const string PositionZVariable = "LastKnownPlayerZ";
    public const string AgeVariable = "LastKnownPlayerAge";
    public const string ZoneAlertVariable = "ZoneAlert";
    /// <summary>A per-zone global is this prefix plus the zone name: <c>ZoneAlert_Atrium</c>.</summary>
    public const string ZonePrefix = "ZoneAlert_";

    private double seenAt = double.NegativeInfinity;

    /// <summary>The place the player was last reported, in world units.</summary>
    public double X { get; private set; }
    public double Y { get; private set; }
    public double Z { get; private set; }

    /// <summary>Seconds since the last sighting; 0 when there has never been one.</summary>
    public double Age { get; private set; }

    /// <summary>True while the last sighting is still inside the memory window.</summary>
    public bool HasSighting { get; private set; }

    private readonly Dictionary<string, int> zones =
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The rank behind a <c>my mode</c> value. Unknown text (a sheet that has not set one yet) is
    /// <see cref="DownRank"/> so it can never raise an alarm or a zone by accident.
    /// </summary>
    public static int RankOf(string mode)
    {
        string value = (mode ?? "").Trim();
        if (value.Length == 0)
            return DownRank;
        if (string.Equals(value, "normal", StringComparison.OrdinalIgnoreCase))
            return NormalRank;
        if (string.Equals(value, "suspicious", StringComparison.OrdinalIgnoreCase))
            return SuspiciousRank;
        if (string.Equals(value, "alarmed", StringComparison.OrdinalIgnoreCase))
            return AlarmedRank;
        if (string.Equals(value, "hostile", StringComparison.OrdinalIgnoreCase))
            return HostileRank;
        return DownRank;
    }

    /// <summary>The <c>my mode</c> text behind a rank, so a runtime and a test speak the same words.</summary>
    public static string ModeOf(int rank)
    {
        switch (rank)
        {
            case NormalRank: return "normal";
            case SuspiciousRank: return "suspicious";
            case AlarmedRank: return "alarmed";
            case HostileRank: return "hostile";
            default: return "down";
        }
    }

    /// <summary>Records a fresh sighting: the place, and the clock reading it happened at.</summary>
    public void ReportSighting(double x, double y, double z, double now)
    {
        X = x;
        Y = y;
        Z = z;
        seenAt = now;
        Age = 0;
        HasSighting = true;
    }

    /// <summary>
    /// Ages the sighting. Past <paramref name="memorySeconds"/> the position is forgotten
    /// (<see cref="HasSighting"/> goes false) but the coordinates stay readable — a guard may still
    /// walk to where the player was, it just stops counting as current information. A memory of zero
    /// or less means "keep it forever", which is what a designer gets by leaving the global at 0.
    /// </summary>
    public void Tick(double now, double memorySeconds = DefaultMemorySeconds)
    {
        if (!HasSighting)
        {
            Age = 0;
            return;
        }
        double age = now - seenAt;
        if (age < 0)
            age = 0;
        if (memorySeconds > 0 && age > memorySeconds)
        {
            HasSighting = false;
            Age = 0;
            return;
        }
        Age = age;
    }

    /// <summary>Forgets a sighting outright (a new level, a death).</summary>
    public void Forget()
    {
        HasSighting = false;
        Age = 0;
        seenAt = double.NegativeInfinity;
    }

    /// <summary>Raises a zone to <paramref name="rank"/>; a lower report never lowers it.</summary>
    public void RaiseZone(string zone, int rank)
    {
        string name = (zone ?? "").Trim();
        if (name.Length == 0 || rank < NormalRank)
            return;
        if (zones.TryGetValue(name, out int current) && current >= rank)
            return;
        zones[name] = rank;
    }

    /// <summary>The level a zone reached this pass, or <see cref="DownRank"/> when nobody is in it.</summary>
    public int ZoneLevel(string zone)
    {
        string name = (zone ?? "").Trim();
        if (name.Length == 0)
            return DownRank;
        return zones.TryGetValue(name, out int level) ? level : DownRank;
    }

    /// <summary>Empties the zone table; the runtime rebuilds it from the sheets every tick.</summary>
    public void ClearZones()
    {
        zones.Clear();
    }

    /// <summary>The zones that reported at least a normal level this pass.</summary>
    public IEnumerable<string> Zones => zones.Keys;
}
