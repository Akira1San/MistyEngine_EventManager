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
        if (string.IsNullOrEmpty(name))
            return null;
        if (name.StartsWith("nearest ", StringComparison.OrdinalIgnoreCase))
        {
            string thing = name.Substring("nearest ".Length);
            if (string.Equals(thing, "player", StringComparison.OrdinalIgnoreCase))
                return context.Runtime.NearestPlayer(context.Me);
            GameObject best = null;
            double bestDistance = double.MaxValue;
            foreach (object candidate in context.Runtime.World.Actors())
            {
                GameObject go = candidate as GameObject;
                if (go == null || go == context.Me || !NameIs(go, thing))
                    continue;
                double distance = context.Runtime.World.Distance2D(context.Me, go);
                if (distance >= bestDistance)
                    continue;
                bestDistance = distance;
                best = go;
            }
            // No actor has that name: try the tag (`face nearest blocks_to_destroy`). Tags reach
            // actors with no script, which `World.Actors()` never lists.
            if (best == null)
            {
                foreach (object candidate in context.Runtime.World.ActorsWithTag(thing))
                {
                    GameObject go = candidate as GameObject;
                    if (go == null || go == context.Me)
                        continue;
                    double distance = context.Runtime.World.Distance2D(context.Me, go);
                    if (distance >= bestDistance)
                        continue;
                    bestDistance = distance;
                    best = go;
                }
            }
            // A single named actor the engine cannot enumerate (a bare waypoint has no
            // MonoBehaviour) is still reachable by name, so `nearest Waypoint` degrades to it.
            if (best == null)
                best = context.Runtime.World.FindActor(thing) as GameObject;
            if (best == null && context.Runtime.warnedActions.Add("noname:" + name))
                Debug.Log("EventRuntime: no \"" + thing + "\" in the scene to pick the nearest of");
            return best;
        }
        if (name.StartsWith("random ", StringComparison.OrdinalIgnoreCase))
        {
            string thing = name.Substring("random ".Length);
            var matches = new List<GameObject>();
            foreach (object candidate in context.Runtime.World.Actors())
            {
                GameObject go = candidate as GameObject;
                if (go != null && NameIs(go, thing))
                    matches.Add(go);
            }
            if (matches.Count == 0)
            {
                // No actor has that name: try the tag (`random blocks_to_destroy`).
                foreach (object candidate in context.Runtime.World.ActorsWithTag(thing))
                {
                    GameObject go = candidate as GameObject;
                    if (go != null && go != context.Me)
                        matches.Add(go);
                }
            }
            if (matches.Count == 0)
            {
                // Only one of that name is reachable (the engine finds actors by name), so it is
                // the pick instead of a warning.
                GameObject only = context.Runtime.World.FindActor(thing) as GameObject;
                if (only != null)
                    return only;
                if (context.Runtime.warnedActions.Add("noname:" + name))
                    Debug.Log("EventRuntime: no \"" + thing + "\" in the scene to pick a random one of");
                return null;
            }
            return matches[Misty.Random.Range(0, matches.Count)];
        }
        return ResolveActor(context, name);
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

    private static bool NameIs(GameObject go, string name)
    {
        return string.Equals(go.name, name, StringComparison.OrdinalIgnoreCase);
    }

    private static GameObject ResolveActor(EventContext context, string name)
    {
        if (string.IsNullOrEmpty(name) || name == "me")
            return context.Me;
        if (name == "other")
            return context.Other as GameObject;
        // `run "clear block" with target` binds an actor in the scratch table, so
        // `face target` / `damage target by 1` resolve that parameter as the actor.
        if (TryScratchActor(context, name, out object boundActor))
            return boundActor as GameObject;
        // `spawn Gib at nearest player` — the parser keeps the qualifier with its word, so the
        // spot resolves to the closest actor tagged Player instead of an actor called "nearest".
        if (name.StartsWith("nearest ", System.StringComparison.OrdinalIgnoreCase) &&
            string.Equals(name.Substring("nearest ".Length), "player", System.StringComparison.OrdinalIgnoreCase))
            return context.Runtime.NearestPlayer(context.Me);
        // `spawn Gib at player 2` — the slot's body (13.7g), resolved before the scene lookup so a
        // scene object that happens to be called "player 2" cannot win.
        if (Players.TargetKind(name, out int playerNumber) == PlayerTargetKind.Player)
        {
            GameObject player = PlayerActor(playerNumber);
            if (player != null)
                return player;
        }
        // `damage nearest Enemy by 2` / `face nearest Enemy` / `nearest Waypoint` (66c): the
        // same `nearest` / `random` pick `goto` and `play anim ... on` already use.
        if (name.StartsWith("nearest ", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("random ", StringComparison.OrdinalIgnoreCase))
            return ResolveThing(context, name);
        return context.Runtime.World.FindActor(name) as GameObject;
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
