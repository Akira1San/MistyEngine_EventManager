using System;
using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// The duct half of the runtime (Flax <c>Task_FPS</c> Phase 9 Part A), ported from
/// <c>Bridge/VentVolume.cs</c>. Flax put that code on a scene component; this port has none, so the
/// same work runs from the runtime and is switched on per sheet by the <c>Vent Volume</c> tick box,
/// exactly like <c>First Person</c>, <c>Stealth Aware</c> and <c>Security Camera</c>.
///
/// A duct is the volume actor's own box: its origin is the duct's centre, its local <b>+Z</b> runs
/// down the duct, and the full size comes from the actor's own numbers —
/// <c>my VentWidth</c> (1.1 m), <c>my VentHeight</c> (0.9 m) and <c>my VentLength</c> (5 m), scaled by
/// the actor. <c>my VentForceCrouch</c> (1 by default, so 0 rails movement only) says whether
/// entering also locks the crawl posture.
///
/// Each tick, for every body actor with a collider, it:
/// <list type="bullet">
/// <item>moves the body's position into the duct's own space and asks <see cref="VentCrawl.Inside"/>
/// whether it is in the box;</item>
/// <item>on entering, locks the crawl posture when the duct asks for it, so <c>stand</c> cannot pop
/// the player through the roof — it warns once instead;</item>
/// <item>clamps a body that poked through a wall, the roof or an end back inside by its crawl radius
/// (<c>my CrawlRadius</c>, else the global <c>VentRadius</c>, else 0.25 m);</item>
/// <item>on leaving, unlocks the posture and stands the body again.</item>
/// </list>
///
/// <b>Deviation:</b> the source tested for a CharacterController and used its radius. This port's
/// stance has no capsule to shorten (see <c>crouch</c>), so a body is "crawlable" when it has a
/// collider, and the radius is authored instead of read from a controller.
///
/// Why a volume and not a word: a duct is scene geometry, not a thing the language should name.
/// Entering is walking in, not a verb, so every duct behaves the same way and a sheet only reacts to
/// it (<c>my Stance is "crouch"</c>, <c>when me touches VentMouth</c>).
/// </summary>
public partial class EventRuntime
{
    /// <summary>The duct actor's full width in metres.</summary>
    public const string VentWidthVariable = "VentWidth";
    /// <summary>The duct actor's full height in metres.</summary>
    public const string VentHeightVariable = "VentHeight";
    /// <summary>The duct actor's full length in metres (along its local +Z).</summary>
    public const string VentLengthVariable = "VentLength";
    /// <summary>1 forces the crawl posture inside this duct (the default), 0 rails movement only.</summary>
    public const string VentForceCrouchVariable = "VentForceCrouch";
    /// <summary>A body's crawl radius in metres; the global <c>VentRadius</c> is the fallback.</summary>
    public const string CrawlRadiusVariable = "CrawlRadius";
    /// <summary>The global crawl radius, used when a body never writes <c>my CrawlRadius</c>.</summary>
    public const string VentRadiusVariable = "VentRadius";

    /// <summary>Which bodies each duct holds this tick, so an enter and an exit are one edge each.</summary>
    private readonly Dictionary<GameObject, HashSet<GameObject>> ventInside =
        new Dictionary<GameObject, HashSet<GameObject>>();

    /// <summary>Bodies whose posture a duct holds, and which therefore refuse `stand`.</summary>
    private readonly HashSet<GameObject> ventLocked = new HashSet<GameObject>();

    /// <summary>True while a duct holds this actor's posture.</summary>
    internal bool IsVentLocked(GameObject actor)
    {
        return actor != null && ventLocked.Contains(actor);
    }

    /// <summary>True when the body lies inside any duct, whatever the duct's force-crouch setting.
    /// The duct clamps the body's height, so the fall tick must skip it.</summary>
    internal bool IsInVent(GameObject actor)
    {
        if (actor == null)
            return false;
        foreach (HashSet<GameObject> held in ventInside.Values)
        {
            if (held.Contains(actor))
                return true;
        }
        return false;
    }

    /// <summary>Says once why `stand` did nothing, so a sheet that writes it every tick says it once.</summary>
    internal void WarnVentLock(GameObject actor)
    {
        if (actor == null || !warnedActions.Add("vent-lock:" + actor.name))
            return;
        Debug.Log("Event sheet: \u201C" + actor.name + "\u201D is inside a duct \u2014 it stays crouched " +
            "until it crawls out (Flax Task_FPS Phase 9 Part A).");
    }

    /// <summary>
    /// One tick of every duct: inside, enter, clamp and exit, for every crawlable body. With no
    /// ticked volume it costs one pass over the sheets and stops, so a scene with no ducts pays
    /// almost nothing.
    /// </summary>
    private void TickVents()
    {
        List<SheetInstance> volumes = null;
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (sheet == null || !sheet.VentVolume || VentGone(sheet.Actor))
                continue;
            (volumes ??= new List<SheetInstance>()).Add(sheet);
        }
        if (volumes == null)
        {
            // Nothing to tick, but a duct that was switched off or destroyed still has to lose its
            // table entry, or the next tick would rebuild it around a volume nobody can crawl in.
            ForgetVentBodies();
            return;
        }

        List<SheetInstance> bodies = null;
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (sheet == null || sheet.Actor == null)
                continue;
            if (sheet.Actor.GetComponent<Collider>() == null)
                continue;
            (bodies ??= new List<SheetInstance>()).Add(sheet);
        }

        EventVariables variables = Variables;
        HashSet<GameObject> stillHeld = null;
        foreach (SheetInstance volumeSheet in volumes)
        {
            GameObject volume = volumeSheet.Actor;
            if (VentGone(volume))
                continue;
            if (!ventInside.TryGetValue(volume, out HashSet<GameObject> held))
            {
                held = new HashSet<GameObject>();
                ventInside[volume] = held;
            }

            Vector3 scale = volume.transform.lossyScale;
            float scaleX = Math.Abs(scale.x) > 1e-4f ? Math.Abs(scale.x) : 1f;
            float scaleY = Math.Abs(scale.y) > 1e-4f ? Math.Abs(scale.y) : 1f;
            float scaleZ = Math.Abs(scale.z) > 1e-4f ? Math.Abs(scale.z) : 1f;
            double halfX = VentNumber(variables, volume, VentWidthVariable, VentCrawl.DefaultWidth) * 0.5 * scaleX;
            double halfY = VentNumber(variables, volume, VentHeightVariable, VentCrawl.DefaultHeight) * 0.5 * scaleY;
            double halfZ = VentNumber(variables, volume, VentLengthVariable, VentCrawl.DefaultLength) * 0.5 * scaleZ;
            bool forceCrouch = VentNumber(variables, volume, VentForceCrouchVariable, 1) != 0;

            if (bodies != null)
            {
                foreach (SheetInstance bodySheet in bodies)
                {
                    GameObject body = bodySheet.Actor;
                    if (body == null || ReferenceEquals(body, volume))
                        continue;

                    // The duct's own axes: undo the volume's rotation and scale, do the arithmetic
                    // there, then put the answer back. Every axis is the duct's, never the world's.
                    Vector3 local = volume.transform.InverseTransformPoint(body.transform.position);
                    bool inside = VentCrawl.Inside(local.x, local.y, local.z, halfX, halfY, halfZ);
                    bool tracked = held.Contains(body);

                    if (inside && !tracked)
                    {
                        held.Add(body);
                        if (forceCrouch)
                            LockVent(body, bodySheet);
                    }
                    else if (!inside && tracked)
                    {
                        held.Remove(body);
                    }

                    if (!inside)
                        continue;

                    (stillHeld ??= new HashSet<GameObject>()).Add(body);
                    if (forceCrouch)
                        ventLocked.Add(body);
                    double radius = BodyCrawlRadius(variables, body);
                    if (VentCrawl.Clamp(local.x, local.y, local.z, halfX, halfY, halfZ, radius,
                            out double clampedX, out double clampedY, out double clampedZ))
                    {
                        body.transform.position = volume.transform.TransformPoint(
                            new Vector3((float)clampedX, (float)clampedY, (float)clampedZ));
                    }
                }
            }
        }

        ReleaseVents(stillHeld);
        ForgetVentBodies();
    }

    /// <summary>
    /// True when a duct actor has left the scene: destroyed or switched off. A destroyed engine
    /// object compares equal to null, and an inactive one still has an id, so both would keep a
    /// table entry nobody can ever tick again.
    /// </summary>
    private static bool VentGone(GameObject volume)
    {
        return volume == null || !volume.activeInHierarchy;
    }

    /// <summary>Forces the crawl posture on a body that just entered a duct, once per enter.</summary>
    private void LockVent(GameObject body, SheetInstance sheet)
    {
        ventLocked.Add(body);
        if (sheet == null || sheet.Crouched)
            return;
        sheet.Crouched = true;
        Variables.SetLocal(body, "Stance", ValueBox.OfText("crouch"));
    }

    /// <summary>Stands every body that no longer lies in any duct, once per exit.</summary>
    private void ReleaseVents(HashSet<GameObject> stillHeld)
    {
        if (ventLocked.Count == 0)
            return;
        List<GameObject> free = null;
        foreach (GameObject body in ventLocked)
        {
            if (body == null || (stillHeld != null && stillHeld.Contains(body)))
                continue;
            (free ??= new List<GameObject>()).Add(body);
        }
        if (free == null)
            return;
        foreach (GameObject body in free)
        {
            ventLocked.Remove(body);
            if (body == null)
                continue;
            SheetInstance sheet = FindVentSheet(body);
            if (sheet == null || !sheet.Crouched)
                continue;
            sheet.Crouched = false;
            Variables.SetLocal(body, "Stance", ValueBox.OfText("stand"));
        }
    }

    /// <summary>
    /// Drops ducts that went away, so a removed volume leaves no set behind. The bodies it held are
    /// released too: a body that is no longer in any remaining duct stands again, and one that a
    /// second duct still holds keeps its crawl.
    /// </summary>
    private void ForgetVentBodies()
    {
        if (ventInside.Count == 0)
            return;
        List<GameObject> gone = null;
        foreach (KeyValuePair<GameObject, HashSet<GameObject>> pair in ventInside)
        {
            if (!VentGone(pair.Key))
                continue;
            (gone ??= new List<GameObject>()).Add(pair.Key);
        }
        if (gone == null)
            return;

        List<GameObject> released = null;
        foreach (GameObject volume in gone)
        {
            if (ventInside.TryGetValue(volume, out HashSet<GameObject> held))
                foreach (GameObject body in held)
                    (released ??= new List<GameObject>()).Add(body);
            ventInside.Remove(volume);
        }
        if (released == null)
            return;

        foreach (GameObject body in released)
        {
            if (body == null || !ventLocked.Contains(body) || HeldByAnyDuct(body))
                continue;
            ventLocked.Remove(body);
            SheetInstance sheet = FindVentSheet(body);
            if (sheet == null || !sheet.Crouched)
                continue;
            sheet.Crouched = false;
            Variables.SetLocal(body, "Stance", ValueBox.OfText("stand"));
        }
    }

    /// <summary>True while any remaining duct still holds this body.</summary>
    private bool HeldByAnyDuct(GameObject body)
    {
        foreach (HashSet<GameObject> held in ventInside.Values)
            if (held.Contains(body))
                return true;
        return false;
    }

    /// <summary>The sheet of a body actor, or null when it has none.</summary>
    private SheetInstance FindVentSheet(GameObject actor)
    {
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (sheet != null && ReferenceEquals(sheet.Actor, actor))
                return sheet;
        }
        return null;
    }

    /// <summary>The body's crawl radius: <c>my CrawlRadius</c>, else the <c>VentRadius</c> global,
    /// else 0.25 m.</summary>
    private double BodyCrawlRadius(EventVariables variables, GameObject body)
    {
        if (variables != null && variables.HasLocal(body, CrawlRadiusVariable))
            return variables.GetLocal(body, CrawlRadiusVariable).AsNumber();
        return ReadSetting(VentRadiusVariable, VentCrawl.DefaultRadius);
    }

    /// <summary>One of an actor's numbers, or <paramref name="fallback"/> when it never wrote one.</summary>
    private static double VentNumber(EventVariables variables, GameObject actor, string name,
        double fallback)
    {
        if (variables == null || actor == null || !variables.HasLocal(actor, name))
            return fallback;
        return variables.GetLocal(actor, name).AsNumber();
    }
}
