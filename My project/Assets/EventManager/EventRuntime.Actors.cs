using System;
using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// Spawned-root bookkeeping and actor reads (section 63 step 2): `MarkSpawnedRoot` and the roots a save replays, plus `SheetForActor`, `ResolveThing`/`ResolveActor`, light and particle reads. Moved unchanged from EventRuntime.cs.
/// </summary>
public partial class EventRuntime
{
    /// <summary>Records what a freshly spawned root came from (task 40d). A clone keeps the name
    /// the engine gave it: no sheet asks for a renamed spawn, so `SpawnNames` stays an unused rule
    /// rather than a change to every name lookup in the runtime.</summary>
    public void MarkSpawnedRoot(GameObject actor, string source, string kind)
    {
        spawnedRoots.Mark(actor, source, kind);
    }

    /// <summary>Records a spawned root from a save, keeping the kind when it is already known.</summary>
    public void MarkSpawned(GameObject actor, string source, string kind = "")
    {
        if (actor != null)
            spawnedRoots.Mark(actor, source, kind);
    }

    /// <summary>Drops a destroyed root, so it is neither saved again nor patched later.</summary>
    public void ForgetSpawned(GameObject actor)
    {
        spawnedRoots.Forget(actor);
    }

    /// <summary>The template a spawned root came from, or "" when the run did not spawn it.</summary>
    public string SpawnedFrom(GameObject actor)
    {
        return spawnedRoots.SourceOf(actor);
    }

    /// <summary>`prefab` or `clone` for a spawned root, or "" for a scene actor.</summary>
    public string SpawnKindOf(GameObject actor)
    {
        return spawnedRoots.KindOf(actor);
    }

    /// <summary>Every root this run spawned and still has, for a save (task 40d). A root the
    /// engine reports as gone is dropped here, so a missed destroy call cannot resurrect it.</summary>
    public List<GameObject> SpawnedRoots()
    {
        spawnedRoots.Prune(actor => actor != null);
        var roots = new List<GameObject>();
        foreach (object actor in spawnedRoots.Roots())
        {
            GameObject body = actor as GameObject;
            if (body != null)
                roots.Add(body);
        }
        return roots;
    }

    /// <summary>The sheet driving an actor, or null when it has none — used for cross-sheet reads
    /// like `other's damage` on a victim's sheet (Task 38g).</summary>
    public SheetInstance SheetForActor(GameObject actor)
    {
        return actor != null ? SheetFor(actor) : null;
    }

    /// <summary>
    /// Names a target the way Flax's <c>ResolveThing</c> does: `nearest &lt;thing&gt;` and
    /// `random &lt;thing&gt;` pick among the actors carrying that name (a level stages several
    /// `Waypoint`s), and `nearest player` is the closest actor tagged Player. When no actor has
    /// that name, the word is read as a tag (`nearest blocks_to_destroy`) and the pick is made
    /// among the actors carrying it. Anything else is an ordinary actor name.
    /// </summary>
    internal static GameObject ResolveThing(EventContext context, string name)
    {
        if (context == null)
            return null;
        EventRuntime runtime = context.Runtime;
        IEventWorld world = runtime != null ? runtime.World : null;
        object resolved = ActorRefs.ResolveThing(world, context.Me, name,
            number => PlayerActor(number),
            owner => runtime != null ? runtime.NearestPlayer(owner as GameObject) : null,
            (resolvedName, random) => WarnNoThing(runtime, resolvedName, random),
            context.Other, scratchName => ScratchActorBox(context, scratchName));
        return resolved as GameObject;
    }

    /// <summary>Logs once per unresolved `nearest`/`random` name (`noname:&lt;name&gt;`).</summary>
    internal static void WarnNoThing(EventRuntime runtime, string name, bool random)
    {
        if (runtime == null || !runtime.warnedActions.Add("noname:" + name))
            return;
        string thing = random ? name.Substring("random ".Length) : name.Substring("nearest ".Length);
        string message = "EventRuntime: no \"" + thing + "\" in the scene to pick " +
                         (random ? "a random one of" : "the nearest of");
        if (runtime.CapturedWarnings != null)
            runtime.CapturedWarnings.Add(message);
        else
            Debug.Log(message);
    }

    /// <summary>`run ... with other` binds an actor in a block parameter's scratch slot:
    /// true with that actor when <paramref name="name"/> names such a slot (GTA2 language
    /// upgrade 5), so action targets and conditions can use the parameter as an actor.</summary>
    internal static bool TryScratchActor(EventContext context, string name, out object actor)
    {
        actor = null;
        if (context == null || context.Scratch == null || string.IsNullOrEmpty(name))
            return false;
        if (!context.Scratch.TryGetValue(EventContext.ScratchKey(name), out ValueBox bound) ||
            bound == null || bound.Kind != ValueKind.Actor)
            return false;
        actor = bound.Actor;
        return true;
    }

    private static GameObject ResolveActor(EventContext context, string name)
    {
        if (context == null)
            return null;
        EventRuntime runtime = context.Runtime;
        IEventWorld world = runtime != null ? runtime.World : null;
        object resolved = ActorRefs.ResolveTarget(world, context.Me, context.Other, name,
            scratchName => ScratchActorBox(context, scratchName),
            number => PlayerActor(number),
            owner => runtime != null ? runtime.NearestPlayer(owner as GameObject) : null,
            (resolvedName, random) => WarnNoThing(runtime, resolvedName, random));
        return resolved as GameObject;
    }

    /// <summary>The scratch slot's value box when it holds an actor (`run ... with target`), else null.</summary>
    internal static ValueBox ScratchActorBox(EventContext context, string name)
    {
        if (context == null || context.Scratch == null || string.IsNullOrEmpty(name))
            return null;
        return context.Scratch.TryGetValue(EventContext.ScratchKey(name), out ValueBox bound) ? bound : null;
    }

    private static Light FindLight(GameObject actor)
    {
        if (actor == null)
            return null;
        Light own = actor.GetComponent<Light>();
        return own != null ? own : actor.GetComponentInChildren<Light>();
    }

    /// <summary>`particle "&lt;name&gt;" is playing` (62c) — the same find `play particle` and
    /// `when particle … ends` use, read as a state instead of an edge.</summary>
    internal static bool ParticlePlaying(EventContext context, string name)
    {
        ParticleSystem ps = FindParticle(context, name);
        return ps != null && ps.isPlaying;
    }

    private static ParticleSystem FindParticle(EventContext context, string name)
    {
        GameObject me = context != null ? context.Me : null;
        if (!string.IsNullOrEmpty(name))
        {
            if (me != null)
            {
                ParticleSystem match = FindParticleByName(me.transform, name);
                if (match != null)
                    return match;
            }
            GameObject go = GameObject.Find(name);
            if (go != null)
            {
                ParticleSystem ps = go.GetComponent<ParticleSystem>();
                if (ps != null)
                    return ps;
            }
        }
        if (me != null)
        {
            ParticleSystem own = me.GetComponent<ParticleSystem>();
            if (own != null)
                return own;
            return me.GetComponentInChildren<ParticleSystem>();
        }
        return null;
    }

    private static ParticleSystem FindParticleByName(Transform root, string name)
    {
        if (root == null)
            return null;
        ParticleSystem own = root.gameObject.GetComponent<ParticleSystem>();
        if (own != null && string.Equals(root.gameObject.name, name, System.StringComparison.OrdinalIgnoreCase))
            return own;
        for (int i = 0; i < root.childCount; i++)
        {
            ParticleSystem found = FindParticleByName(root.GetChild(i), name);
            if (found != null)
                return found;
        }
        return null;
    }
}
