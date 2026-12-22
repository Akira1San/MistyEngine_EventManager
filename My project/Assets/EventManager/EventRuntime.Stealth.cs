using System;
using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// The stealth half of the runtime (Flax <c>Task_FPS</c> Phase 3 Parts A and C), ported from
/// <c>Bridge/AwarenessRegistry.cs</c>. Flax put that code on a scene component; this port has no such
/// component, so the same work runs from the runtime and is switched on per sheet by the
/// <c>StealthAware</c> tick box, exactly like <c>First Person</c>.
///
/// Every tick it:
/// <list type="bullet">
/// <item>reads each opted-in guard's <c>my mode</c> and <c>my Zone</c> (no enemy name in C# — the
/// tick box is the contract);</item>
/// <item>reports the player's position while any guard is <c>alarmed</c> or <c>hostile</c>, and ages
/// that sighting into <see cref="Awareness"/>;</item>
/// <item>writes the ordinary globals <c>LastKnownPlayerX/Y/Z</c>, <c>LastKnownPlayerAge</c>,
/// <c>ZoneAlert</c> and one <c>ZoneAlert_&lt;Zone&gt;</c> per authored zone;</item>
/// <item>moves the beacon actor named by the <c>StealthPoint</c> global (default <c>LastKnown</c>) to
/// the last known position, so a guard's sheet can say <c>goto LastKnown</c>;</item>
/// <item>asks <see cref="StealthSystem"/> about the tagged shadow zones and writes the player's
/// <c>my InShadow</c> and each guard's <c>my SightDistance</c> (from a base cached at the first tick —
/// never re-read from the value it wrote).</item>
/// </list>
///
/// A guard whose sheet does not tick <c>Stealth Aware</c> keeps its typed <c>my SightDistance</c>
/// untouched: a missing <c>my SightDistance</c> reads as infinite range in the sight poll, so
/// silently switching a guard to a variable nobody wrote would blind the wrong way.
///
/// <b>Settings are globals</b>, not component fields, so a sheet authors them like everything else:
/// <c>StealthMemorySeconds</c> (30; 0 keeps a sighting forever), <c>StealthShadowTag</c>
/// (<c>shadow</c>), <c>StealthShadowFactor</c> (0.35), <c>StealthCrouchFactor</c> (0.7),
/// <c>StealthShadowRadius</c> (1.5 m), <c>StealthDefaultSight</c> (9 m) and <c>StealthPoint</c>
/// (<c>LastKnown</c>).
/// </summary>
public partial class EventRuntime
{
    /// <summary>The shared memory the guards investigate, kept for the whole run.</summary>
    private readonly Awareness awareness = new Awareness();

    /// <summary>Each guard's authored sight distance, cached at the first tick it is watched, so the
    /// narrowed value this runtime writes never becomes next tick's base.</summary>
    private readonly Dictionary<GameObject, double> stealthBaseSight =
        new Dictionary<GameObject, double>();

    private const string StealthModeVariable = "mode";
    private const string StealthZoneVariable = "Zone";
    private const string StealthInShadowVariable = "InShadow";
    private const string StealthShadowRadiusVariable = "ShadowRadius";
    private const string StealthSightVariable = "SightDistance";
    private const string StealthBaseSightVariable = "BaseSightDistance";
    private const string StealthStanceVariable = "Stance";

    public const string StealthPointVariable = "StealthPoint";
    public const string StealthMemoryVariable = "StealthMemorySeconds";
    public const string StealthShadowTagVariable = "StealthShadowTag";
    public const string StealthShadowFactorVariable = "StealthShadowFactor";
    public const string StealthCrouchFactorVariable = "StealthCrouchFactor";
    public const string StealthShadowRadiusVariableName = "StealthShadowRadius";
    public const string StealthDefaultSightVariable = "StealthDefaultSight";

    /// <summary>The last known player position, for tests and HUDs.</summary>
    public Awareness StealthAwareness => awareness;

    /// <summary>
    /// One tick of the stealth system: the shared sighting, the zone levels, the beacon and the
    /// shadow-narrowed sight. With no opted-in sheet it costs one pass over the sheets and stops, so a
    /// scene without stealth pays almost nothing.
    /// </summary>
    private void TickStealth()
    {
        var watchers = new List<SheetInstance>();
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (sheet != null && sheet.StealthAware && sheet.Actor != null)
                watchers.Add(sheet);
        }
        if (watchers.Count == 0)
            return;

        EventVariables variables = Variables;
        double now = Time;

        awareness.ClearZones();
        bool hunting = false;
        foreach (SheetInstance sheet in watchers)
        {
            CacheStealthBase(sheet.Actor);
            int rank = Awareness.RankOf(LocalText(variables, sheet.Actor, StealthModeVariable));
            if (rank >= Awareness.AlarmedRank)
                hunting = true;
            string zone = LocalText(variables, sheet.Actor, StealthZoneVariable);
            if (zone.Length > 0)
                awareness.RaiseZone(zone, rank);
        }

        GameObject player = NearestPlayer(null);
        bool playerAlive = player != null;
        if (hunting && playerAlive)
        {
            Vector3 at = player.transform.position;
            awareness.ReportSighting(at.x, at.y, at.z, now);
        }
        awareness.Tick(now, ReadSetting(StealthMemoryVariable, Awareness.DefaultMemorySeconds));

        WriteStealthGlobals(variables);
        MoveStealthBeacon(variables);

        bool inShadow = ApplyStealthShadow(variables, player);
        bool crouched = playerAlive &&
                        string.Equals(LocalText(variables, player, StealthStanceVariable), "crouch",
                            StringComparison.OrdinalIgnoreCase);
        double shadowFactor = ReadSetting(StealthShadowFactorVariable, StealthSystem.DefaultShadowFactor);
        double crouchFactor = ReadSetting(StealthCrouchFactorVariable, StealthSystem.DefaultCrouchFactor);
        foreach (SheetInstance sheet in watchers)
        {
            GameObject guard = sheet.Actor;
            if (!stealthBaseSight.TryGetValue(guard, out double baseSight))
                continue;
            double sight = StealthSystem.SightRadius(baseSight, inShadow, crouched,
                shadowFactor, crouchFactor);
            variables.SetLocal(guard, StealthSightVariable, ValueBox.OfNumber(sight));
        }

        // A destroyed guard must not keep a base distance in the table.
        List<GameObject> gone = null;
        foreach (KeyValuePair<GameObject, double> pair in stealthBaseSight)
        {
            if (pair.Key == null)
            {
                gone ??= new List<GameObject>();
                gone.Add(pair.Key);
            }
        }
        if (gone != null)
            foreach (GameObject guard in gone)
                stealthBaseSight.Remove(guard);
    }

    /// <summary>
    /// Caches a guard's authored sight distance the first time it is watched — <c>my
    /// BaseSightDistance</c>, else <c>my SightDistance</c>, else the <c>StealthDefaultSight</c>
    /// global, and never the value this runtime wrote.
    /// </summary>
    private void CacheStealthBase(GameObject guard)
    {
        if (stealthBaseSight.ContainsKey(guard))
            return;
        EventVariables variables = Variables;
        double baseSight = 0;
        if (variables.HasLocal(guard, StealthBaseSightVariable))
            baseSight = variables.GetLocal(guard, StealthBaseSightVariable).AsNumber();
        if (!(baseSight > 0) && variables.HasLocal(guard, StealthSightVariable))
            baseSight = variables.GetLocal(guard, StealthSightVariable).AsNumber();
        if (!(baseSight > 0))
            baseSight = ReadSetting(StealthDefaultSightVariable, 9);
        stealthBaseSight[guard] = baseSight;
    }

    /// <summary>Writes the LKP, its age and the zone levels as ordinary globals.</summary>
    private void WriteStealthGlobals(EventVariables variables)
    {
        if (variables == null)
            return;
        variables.SetGlobal(Awareness.PositionXVariable, ValueBox.OfNumber(awareness.X));
        variables.SetGlobal(Awareness.PositionYVariable, ValueBox.OfNumber(awareness.Y));
        variables.SetGlobal(Awareness.PositionZVariable, ValueBox.OfNumber(awareness.Z));
        variables.SetGlobal(Awareness.AgeVariable, ValueBox.OfNumber(awareness.Age));
        int highest = Awareness.DownRank;
        foreach (string zone in awareness.Zones)
        {
            int level = awareness.ZoneLevel(zone);
            variables.SetGlobal(Awareness.ZonePrefix + zone, ValueBox.OfNumber(level));
            if (level > highest)
                highest = level;
        }
        variables.SetGlobal(Awareness.ZoneAlertVariable, ValueBox.OfNumber(highest));
    }

    /// <summary>Moves the beacon actor to the last known position, so a guard can `goto` it by name.</summary>
    private void MoveStealthBeacon(EventVariables variables)
    {
        if (!awareness.HasSighting)
            return;
        string name = LocalText(variables, null, StealthPointVariable);
        if (name.Length == 0)
            name = "LastKnown";
        GameObject beacon = GameObject.Find(name);
        if (beacon == null)
            return;
        beacon.transform.position = new Vector3((float)awareness.X, (float)awareness.Y, (float)awareness.Z);
    }

    /// <summary>
    /// Marks the player in shadow and returns the answer. The zones are actors with the
    /// <c>StealthShadowTag</c> tag (default <c>shadow</c>); each reads its own <c>my ShadowRadius</c>,
    /// and the union is a plain OR over <see cref="StealthSystem.InShadow"/> — two overlapping zones
    /// are still one shadow.
    /// </summary>
    private bool ApplyStealthShadow(EventVariables variables, GameObject player)
    {
        if (player == null)
            return false;
        bool inShadow = InShadowZone(player);
        variables.SetLocal(player, StealthInShadowVariable, ValueBox.OfNumber(inShadow ? 1 : 0));
        return inShadow;
    }

    /// <summary>True when <paramref name="actor"/> stands inside any actor tagged with the
    /// `StealthShadowTag` global (default <c>shadow</c>), using that zone's `my ShadowRadius`
    /// or the `StealthShadowRadius` global.</summary>
    private bool InShadowZone(GameObject actor)
    {
        if (actor == null || World == null)
            return false;
        EventVariables variables = Variables;
        if (variables == null)
            return false;
        string tag = LocalText(variables, null, StealthShadowTagVariable);
        if (tag.Length == 0)
            tag = "shadow";
        double fallbackRadius = ReadSetting(StealthShadowRadiusVariableName,
            StealthSystem.DefaultShadowRadius);
        Vector3 at = actor.transform.position;
        IReadOnlyList<object> actors = World.Actors();
        for (int i = 0; i < actors.Count; i++)
        {
            GameObject zone = actors[i] as GameObject;
            if (zone == null || !World.HasTag(zone, tag))
                continue;
            double radius = fallbackRadius;
            if (variables.HasLocal(zone, StealthShadowRadiusVariable))
                radius = variables.GetLocal(zone, StealthShadowRadiusVariable).AsNumber();
            Vector3 centre = zone.transform.position;
            if (StealthSystem.InShadow(at.x, at.z, centre.x, centre.z, radius))
                return true;
        }
        return false;
    }

    /// <summary>
    /// The shadow state `if me is in shadow` and `when me is in shadow` read (GTA2 gameplay
    /// trigger upgrade): inside a tagged shadow zone, or the actor's own `my InShadow` written by
    /// the stealth tick (or by a sheet) is more than 0. Never writes, so polling it cannot stick.
    /// </summary>
    internal bool ActorInShadow(GameObject actor)
    {
        if (actor == null)
            return false;
        if (InShadowZone(actor))
            return true;
        EventVariables variables = Variables;
        return variables != null && variables.HasLocal(actor, StealthInShadowVariable) &&
               variables.GetLocal(actor, StealthInShadowVariable).AsNumber() > 0;
    }

    /// <summary>A number global, or <paramref name="fallback"/> when the sheet never wrote it.</summary>
    private double ReadSetting(string name, double fallback)
    {
        if (!Variables.HasGlobal(name))
            return fallback;
        return Variables.GetGlobal(name).AsNumber();
    }

    /// <summary>A per-actor text variable, or "" when the sheet has not written it yet. A null actor
    /// reads the global of that name instead.</summary>
    private static string LocalText(EventVariables variables, object actor, string name)
    {
        if (variables == null)
            return "";
        ValueBox value;
        if (actor == null)
        {
            if (!variables.HasGlobal(name))
                return "";
            value = variables.GetGlobal(name);
        }
        else
        {
            if (!variables.HasLocal(actor, name))
                return "";
            value = variables.GetLocal(actor, name);
        }
        return value.AsText();
    }
}
