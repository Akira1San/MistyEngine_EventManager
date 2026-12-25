using System;
using System.Collections.Generic;
using Game;

/// <summary>
/// Shared actor-reference resolution and tag-candidate scanning (task: shared actor reference
/// resolution helper). Every `.events` actor reference — `me`, `other`, scratch block actors,
/// `player &lt;n&gt;` / `Player&lt;n&gt;`, `player` / `nearest player`, `nearest &lt;thing&gt;`,
/// `random &lt;thing&gt;`, name lookup and tag fallback — goes through here, and every tag scan
/// (self/descendant exclusion, name-or-tag matching) uses <see cref="TagCandidates"/> and
/// <see cref="MatchesThingOrTag"/>.
///
/// The rules take only an <see cref="IEventWorld"/> and plain actor objects, so they work
/// headlessly. Runtime-specific parts (the player slot table, the 3D nearest-player pick and
/// the console warnings) come in as delegates from the caller, and the explicit entry points
/// keep the current differences between roles: <see cref="ResolveSubject"/> (condition and
/// trigger subject), <see cref="ResolveTarget"/> (action target), <see cref="ResolveThing"/>
/// (`nearest`/`random` pick with tag fallback) and <see cref="ExitTarget"/> (leave-an-edge
/// `other`).
/// </summary>
public static class ActorRefs
{
    /// <summary>True for the words `nearest &lt;thing&gt;` and `random &lt;thing&gt;`.</summary>
    public static bool IsNearestOrRandom(string name)
    {
        return !string.IsNullOrEmpty(name) &&
               (name.StartsWith("nearest ", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("random ", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The subject side: `me` (also empty), `other`, a scratch block actor holding an actor
    /// (`run ... with target`) and then a plain scene actor name. It does not resolve players,
    /// `nearest`/`random` or tags — the current condition and trigger subject rule.
    /// </summary>
    /// <param name="scratch">Looks up one scratch slot; null when this role has no scratch
    /// table (trigger subjects), or when the run has none.</param>
    public static object ResolveSubject(IEventWorld world, object me, object other, string name,
        Func<string, ValueBox> scratch)
    {
        if (string.IsNullOrEmpty(name) || name == "me")
            return me;
        if (name == "other")
            return other;
        if (scratch != null)
        {
            ValueBox bound = scratch(name);
            if (bound != null && bound.Kind == ValueKind.Actor)
                return bound.Actor;
        }
        return world != null ? world.FindActor(name) : null;
    }

    /// <summary>
    /// The condition target side (`me is near/touching/in range of/sees &lt;thing&gt;`):
    /// `nearest`/`random &lt;thing&gt;` through <see cref="ResolveThing"/>, else the subject
    /// rule (<see cref="ResolveSubject"/>). Players are not resolved here, matching today.
    /// </summary>
    public static object ResolveConditionTarget(IEventWorld world, object me, object other, string thing,
        Func<string, ValueBox> scratch, Func<object, object> nearestPlayer, Action<string, bool> warnNoThing)
    {
        if (thing != null && IsNearestOrRandom(thing))
            return ResolveThing(world, me, thing, null, nearestPlayer, warnNoThing, other, scratch);
        return ResolveSubject(world, me, other, thing, scratch);
    }

    /// <summary>
    /// The action-target rule: `me`, `other`, a scratch block actor, `nearest player`,
    /// `player &lt;n&gt;` / `Player&lt;n&gt;` (the slot's body first, so a scene object named
    /// like a player cannot win), `nearest`/`random &lt;thing&gt;`, then `FindActor`.
    /// </summary>
    public static object ResolveTarget(IEventWorld world, object me, object other, string name,
        Func<string, ValueBox> scratch, Func<int, object> playerSlot, Func<object, object> nearestPlayer,
        Action<string, bool> warnNoThing)
    {
        if (string.IsNullOrEmpty(name) || name == "me")
            return me;
        if (name == "other")
            return other;
        if (scratch != null)
        {
            ValueBox bound = scratch(name);
            if (bound != null && bound.Kind == ValueKind.Actor)
                return bound.Actor;
        }
        if (IsNearestPlayer(name))
            return nearestPlayer != null ? nearestPlayer(me) : null;
        if (Players.TargetKind(name, out int playerNumber) == PlayerTargetKind.Player)
        {
            object player = playerSlot != null ? playerSlot(playerNumber) : null;
            if (player != null)
                return player;
        }
        if (IsNearestOrRandom(name))
            return ResolveThing(world, me, name, playerSlot, nearestPlayer, warnNoThing, other, scratch);
        return world != null ? world.FindActor(name) : null;
    }

    private static bool IsNearestPlayer(string name)
    {
        return name != null &&
               name.StartsWith("nearest ", StringComparison.OrdinalIgnoreCase) &&
               string.Equals(name.Substring("nearest ".Length), "player", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// `nearest &lt;thing&gt;` and `random &lt;thing&gt;`: name scan over <see cref="IEventWorld.Actors"/>
    /// first (exact name; `nearest` skips the acting actor, `random` does not), then the tag
    /// fallback over <see cref="TagCandidates"/> (skips the acting actor), then
    /// <see cref="IEventWorld.FindActor"/>. `nearest player` goes to the runtime's nearest-player
    /// pick. Anything else resolves as an action target (<see cref="ResolveTarget"/>).
    /// </summary>
    public static object ResolveThing(IEventWorld world, object me, string name,
        Func<int, object> playerSlot, Func<object, object> nearestPlayer, Action<string, bool> warnNoThing,
        object other = null, Func<string, ValueBox> scratch = null)
    {
        if (string.IsNullOrEmpty(name))
            return null;
        if (name.StartsWith("nearest ", StringComparison.OrdinalIgnoreCase))
        {
            string thing = name.Substring("nearest ".Length);
            if (string.Equals(thing, "player", StringComparison.OrdinalIgnoreCase))
                return nearestPlayer != null ? nearestPlayer(me) : null;
            object best = null;
            double bestDistance = double.MaxValue;
            if (world != null)
            {
                foreach (object candidate in world.Actors())
                {
                    if (candidate == null || ReferenceEquals(candidate, me) || !NameIs(world, candidate, thing))
                        continue;
                    double distance = world.Distance2D(me, candidate);
                    if (distance >= bestDistance)
                        continue;
                    bestDistance = distance;
                    best = candidate;
                }
                // No actor has that name: try the tag (`face nearest blocks_to_destroy`). Tags reach
                // actors with no script, which `World.Actors()` never lists.
                if (best == null)
                {
                    List<object> tagged = TagCandidates(world, thing, me, false);
                    for (int i = 0; i < tagged.Count; i++)
                    {
                        double distance = world.Distance2D(me, tagged[i]);
                        if (distance >= bestDistance)
                            continue;
                        bestDistance = distance;
                        best = tagged[i];
                    }
                }
                // A single named actor the engine cannot enumerate (a bare waypoint has no
                // MonoBehaviour) is still reachable by name, so `nearest Waypoint` degrades to it.
                if (best == null)
                    best = world.FindActor(thing);
            }
            if (best == null && warnNoThing != null)
                warnNoThing(name, false);
            return best;
        }
        if (name.StartsWith("random ", StringComparison.OrdinalIgnoreCase))
        {
            string thing = name.Substring("random ".Length);
            var matches = new List<object>();
            if (world != null)
            {
                foreach (object candidate in world.Actors())
                {
                    if (candidate != null && NameIs(world, candidate, thing))
                        matches.Add(candidate);
                }
                if (matches.Count == 0)
                {
                    // No actor has that name: try the tag (`random blocks_to_destroy`).
                    matches = TagCandidates(world, thing, me, false);
                }
            }
            if (matches.Count == 0)
            {
                // Only one of that name is reachable (the engine finds actors by name), so it is
                // the pick instead of a warning.
                object only = world != null ? world.FindActor(thing) : null;
                if (only != null)
                    return only;
                if (warnNoThing != null)
                    warnNoThing(name, true);
                return null;
            }
            return matches[Misty.Random.Range(0, matches.Count)];
        }
        return ResolveTarget(world, me, other, name, scratch, playerSlot, nearestPlayer, warnNoThing);
    }

    private static bool NameIs(IEventWorld world, object actor, string name)
    {
        return string.Equals(world.NameOf(actor), name, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The actors carrying <paramref name="tag"/>, with an optional self/descendant exclusion.
    /// Pass <paramref name="excludeSelf"/> null to keep every tagged actor (a UI group scan).
    /// </summary>
    public static List<object> TagCandidates(IEventWorld world, string tag, object excludeSelf,
        bool excludeDescendants)
    {
        var result = new List<object>();
        if (world == null || string.IsNullOrEmpty(tag))
            return result;
        IReadOnlyList<object> tagged = world.ActorsWithTag(tag);
        if (tagged == null)
            return result;
        for (int i = 0; i < tagged.Count; i++)
        {
            object candidate = tagged[i];
            if (candidate == null)
                continue;
            if (excludeSelf != null &&
                (ReferenceEquals(candidate, excludeSelf) ||
                 (excludeDescendants && world.IsDescendantOf(candidate, excludeSelf))))
                continue;
            result.Add(candidate);
        }
        return result;
    }

    /// <summary>
    /// The first actor carrying <paramref name="tag"/> that passes <paramref name="isContact"/>,
    /// skipping the subject and its descendants (a prefab may tag its own child parts).
    /// </summary>
    public static bool TryTagContact(IEventWorld world, string tag, object subject,
        Func<object, bool> isContact, out object touched)
    {
        touched = null;
        if (world == null || subject == null || isContact == null)
            return false;
        List<object> candidates = TagCandidates(world, tag, subject, true);
        for (int i = 0; i < candidates.Count; i++)
        {
            if (!isContact(candidates[i]))
                continue;
            touched = candidates[i];
            return true;
        }
        return false;
    }

    /// <summary>The first other actor touching <paramref name="me"/> for `when other touches me`:
    /// walks the world's actors, skips the actor itself and its descendants (a prefab may touch
    /// itself through its own child parts), and returns the first one that passes
    /// <paramref name="isContact"/>; null when none. Kept here so the harness can test the scan
    /// headlessly.</summary>
    public static object FirstOtherTouching(IEventWorld world, object me, Func<object, bool> isContact)
    {
        if (world == null || me == null || isContact == null)
            return null;
        IReadOnlyList<object> actors = world.Actors();
        if (actors == null)
            return null;
        for (int i = 0; i < actors.Count; i++)
        {
            object candidate = actors[i];
            if (candidate == null || ReferenceEquals(candidate, me) || world.IsDescendantOf(candidate, me))
                continue;
            if (isContact(candidate))
                return candidate;
        }
        return null;
    }

    /// <summary>Finds a collider near <paramref name="subject"/> whose physics material matches
    /// <paramref name="material"/>, for `when me touches &lt;material&gt;` and `me is touching
    /// &lt;material&gt;`. Scans colliders near the subject because the world's actor list holds
    /// scripted actors only, so a bare ground plane carrying a material would never be seen.
    /// Skips the subject itself and its child parts; returns the first match as `touched`.</summary>
    public static bool TryMaterialContact(IEventWorld world, object subject, string material, double radius,
        Func<object, bool> isContact, out object touched)
    {
        touched = null;
        if (world == null || subject == null || string.IsNullOrEmpty(material) || isContact == null)
            return false;
        IReadOnlyList<object> near = world.ActorsNear(subject, radius);
        if (near == null)
            return false;
        for (int c = 0; c < near.Count; c++)
        {
            object candidate = near[c];
            if (candidate == null || ReferenceEquals(candidate, subject) || world.IsDescendantOf(candidate, subject))
                continue;
            string found = world.MaterialOf(candidate);
            if (string.IsNullOrEmpty(found) ||
                !string.Equals(found, material, StringComparison.OrdinalIgnoreCase))
                continue;
            if (!isContact(candidate))
                continue;
            touched = candidate;
            return true;
        }
        return false;
    }

    /// <summary>The actor an exit edge reports as `other`: the named target if it is still in
    /// the scene, else the actor remembered from the last contact, when still valid. A wall or
    /// tag exit names nobody new.</summary>
    public static object ExitTarget(IEventWorld world, bool wall, string tag, string name, object previous)
    {
        if (wall)
            return null;
        object target = string.IsNullOrEmpty(tag) && world != null ? world.FindActor(name) : null;
        object actor = target ?? previous;
        if (actor != null && (world == null || string.IsNullOrEmpty(world.NameOf(actor))))
            actor = null;
        return actor;
    }

    /// <summary>An actor answers to `&lt;thing&gt;` when its name is that name, or that name plus
    /// a numbered-clone suffix (`Pellet 2`) — the name `spawn` gives a second copy.</summary>
    public static bool NameMatchesThing(string actorName, string thing)
    {
        if (string.IsNullOrEmpty(actorName) || string.IsNullOrEmpty(thing))
            return false;
        if (string.Equals(actorName, thing, StringComparison.OrdinalIgnoreCase))
            return true;
        return actorName.Length > thing.Length + 1 &&
               actorName.StartsWith(thing, StringComparison.OrdinalIgnoreCase) &&
               actorName[thing.Length] == ' ';
    }

    /// <summary>Whether an actor answers to `&lt;thing&gt;` in a list or grid query: its name
    /// (numbered clones included) or its tag, the same rule `repeat for each` uses.</summary>
    public static bool MatchesThingOrTag(IEventWorld world, object actor, string thing)
    {
        if (world == null || actor == null || string.IsNullOrEmpty(thing))
            return false;
        if (NameMatchesThing(world.NameOf(actor), thing))
            return true;
        return world.HasTag(actor, thing);
    }
}
