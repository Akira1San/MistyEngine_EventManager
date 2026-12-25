using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// Collider-event triggers (section 64b and optimization 1): the runtime half of
/// `ColliderRelay`. Solid contacts raise `when me collides with &lt;thing&gt;` /
/// `when me stops colliding with &lt;thing&gt;`; trigger-volume callbacks raise
/// `when me enters trigger &lt;thing|any tag&gt;` / `when me exits trigger …` through a
/// per-trigger contact set on the sheet (first member in, last member out). Both are pushed,
/// never polled — Flax's `touches` is a poll and stays one, so existing sheets keep their
/// meaning.
/// </summary>
public partial class EventRuntime
{
    /// <summary>One engine contact on `owner` with `other`, solid family (kept for callers of the
    /// original 64b signature): pushes the enter or exit collide edge on the owner's sheet.</summary>
    public void RaiseColliderContact(GameObject owner, GameObject other, bool entered)
    {
        RaiseColliderContact(owner, other, entered, false);
    }

    /// <summary>One engine contact on `owner` with `other`: a trigger callback (from
    /// `OnTriggerEnter/Exit`, 3-D or 2-D) feeds the trigger kinds through the contact set, and a
    /// solid callback (from `OnCollisionEnter/Exit`) pushes the collide edge as before.</summary>
    public void RaiseColliderContact(GameObject owner, GameObject other, bool entered, bool trigger)
    {
        if (owner == null)
            return;
        if (trigger)
        {
            RaiseTriggerContact(owner, other, entered);
            return;
        }
        RaisePush(owner, new PushSignal
        {
            Kind = entered ? TriggerKind.Collides : TriggerKind.StopsColliding,
            Name = other != null ? World.NameOf(other) : "",
            Other = other,
        });
    }

    /// <summary>Updates each trigger-volume trigger on the owner's sheet from one engine trigger
    /// callback. Every matching index keeps a contact set updated on both enter and exit, so an
    /// enter trigger fires on the first member and re-arms when the set empties, and an exit
    /// trigger fires only when the last member leaves. The edge rule lives in
    /// <see cref="UpdateTriggerContact"/>, which also keeps a callback from firing the wrong
    /// trigger kind and ignores duplicate callbacks.</summary>
    private void RaiseTriggerContact(GameObject owner, GameObject other, bool entered)
    {
        if (other == null)
            return;
        SheetInstance sheet = SheetForActor(owner);
        if (sheet == null || sheet.Triggers == null)
            return;
        object member = other;
        for (int i = 0; i < sheet.Triggers.Count; i++)
        {
            TriggerDescriptor trigger = sheet.Triggers[i];
            if (trigger.Kind != TriggerKind.EntersTrigger && trigger.Kind != TriggerKind.ExitsTrigger)
                continue;
            if (!ContactMatches(World, trigger, other))
                continue;
            HashSet<object> set = sheet.ContactSets != null && i < sheet.ContactSets.Length
                ? sheet.ContactSets[i]
                : null;
            TriggerKind? edge = UpdateTriggerContact(trigger.Kind, entered, member, set);
            if (edge == null)
                continue;
            RaisePush(owner, new PushSignal
            {
                Kind = edge.Value,
                Name = World.NameOf(other),
                Other = other,
            });
        }
    }

    /// <summary>The boundary rule for one trigger-volume callback, independent of storage: the
    /// callback kind must match the trigger kind (an enter callback never fires an exit trigger,
    /// and an exit callback never fires an enter trigger), an enter trigger fires on the first
    /// member (count 1 after the add) and an exit trigger on the last member leaving (count 0
    /// after the remove). Kept here so the harness can test the rule directly.</summary>
    public static bool TriggerContactEdge(TriggerKind triggerKind, bool entered, int countAfter)
    {
        bool isExit = triggerKind == TriggerKind.ExitsTrigger;
        if (triggerKind != TriggerKind.EntersTrigger && !isExit)
            return false;
        if (entered == isExit)
            return false;
        return entered ? countAfter == 1 : countAfter == 0;
    }

    /// <summary>Applies one engine trigger callback to a trigger's contact set and returns the
    /// trigger kind it raises, or null when nothing fires. The set is kept accurate for both
    /// callback kinds so the occupancy is real for the next edge, while only a callback that
    /// matches the trigger kind can raise its edge: an enter callback never fires `exits
    /// trigger`, an exit callback never fires `enters trigger`. A duplicate callback (for
    /// example overlapping zones re-reporting the same actor, or a relay on both the collider
    /// and a Rigidbody on one object) changes nothing, so the enter edge cannot fire twice.</summary>
    public static TriggerKind? UpdateTriggerContact(TriggerKind triggerKind, bool entered, object member, HashSet<object> set)
    {
        if (set == null || member == null)
            return null;
        bool isExit = triggerKind == TriggerKind.ExitsTrigger;
        if (triggerKind != TriggerKind.EntersTrigger && !isExit)
            return null;
        bool changed = entered ? set.Add(member) : set.Remove(member);
        if (!changed)
            return null;
        if (!TriggerContactEdge(triggerKind, entered, set.Count))
            return null;
        return entered ? TriggerKind.EntersTrigger : TriggerKind.ExitsTrigger;
    }

    /// <summary>The result of one `overlaps any &lt;tag&gt;` poll: the trigger kind it raises (null
    /// for none) and the actor to report as `other`.</summary>
    public struct OverlapContactEdge
    {
        public TriggerKind? Kind;
        public object Other;
    }

    /// <summary>Applies one poll of `when me overlaps any &lt;tag&gt;` / `when me stops
    /// overlapping any &lt;tag&gt;` to its contact set. The set becomes the actors now inside; the
    /// returned edge is the enter kind on the first member and the exit kind only when the last
    /// member leaves. <paramref name="lastMember"/> remembers an actor currently inside, so when
    /// one member leaves while another remains the memory moves to the remaining member, and a
    /// later exit still reports the actor that actually left last as `other` instead of the one
    /// that left earlier.</summary>
    public static OverlapContactEdge UpdateOverlapTag(TriggerKind triggerKind, IReadOnlyCollection<object> inside,
        HashSet<object> set, ref object lastMember)
    {
        var result = new OverlapContactEdge();
        if (set == null)
            return result;
        bool isExit = triggerKind == TriggerKind.StopsOverlapping;
        bool isEnter = triggerKind == TriggerKind.Overlaps;
        if (!isEnter && !isExit)
            return result;
        int before = set.Count;
        object leaving = lastMember;
        set.Clear();
        if (inside != null)
        {
            foreach (object member in inside)
            {
                if (member != null)
                    set.Add(member);
            }
        }
        int after = set.Count;
        // Keep the remembered member only while it is still inside. When it has left while
        // another member remains, move the memory to a remaining member so the eventual exit
        // names the actor that left last.
        if (after == 0)
            lastMember = null;
        else if (lastMember == null || !set.Contains(lastMember))
            lastMember = FirstContactOf(set);
        if (isEnter && before == 0 && after > 0)
        {
            result.Kind = TriggerKind.Overlaps;
            result.Other = FirstContactOf(set);
        }
        else if (isExit && before > 0 && after == 0)
        {
            result.Kind = TriggerKind.StopsOverlapping;
            result.Other = leaving ?? FirstContactOf(set);
        }
        return result;
    }

    /// <summary>One member of a non-empty contact set (null for an empty one).</summary>
    private static object FirstContactOf(HashSet<object> set)
    {
        if (set == null)
            return null;
        foreach (object item in set)
            return item;
        return null;
    }

    /// <summary>Whether one engine contact's other object answers a contact trigger: `any`
    /// (empty filter) takes every contact, a tag filter matches the other actor's tag, and a
    /// name filter matches its name or — when a material name is set — the other collider's
    /// physics material. `wall` matches the `wall` tag or an actor actually named that. Shared by
    /// the collide, trigger and overlap `any &lt;tag&gt;` forms so the three agree.</summary>
    public static bool ContactMatches(IEventWorld world, TriggerDescriptor trigger, object other)
    {
        if (trigger == null || world == null)
            return false;
        if (trigger.RequireWall)
            return world.HasTag(other, "wall") ||
                   string.Equals(trigger.RequireName, world.NameOf(other), System.StringComparison.OrdinalIgnoreCase);
        if (!string.IsNullOrEmpty(trigger.RequireTag))
            return world.HasTag(other, trigger.RequireTag);
        bool anyName = string.IsNullOrEmpty(trigger.RequireName);
        if (anyName)
            return string.IsNullOrEmpty(trigger.RequireMaterial);
        if (string.Equals(trigger.RequireName, world.NameOf(other), System.StringComparison.OrdinalIgnoreCase))
            return true;
        if (string.Equals(trigger.RequireName, "wall", System.StringComparison.OrdinalIgnoreCase) &&
            world.HasTag(other, "wall"))
            return true;
        if (!string.IsNullOrEmpty(trigger.RequireMaterial) &&
            string.Equals(trigger.RequireMaterial, world.MaterialOf(other), System.StringComparison.OrdinalIgnoreCase))
            return true;
        return false;
    }

    /// <summary>Attaches the contact relay for a registering sheet, but only when the sheet
    /// actually uses a collide or trigger trigger — scenes without those words never gain the
    /// component and see no behavior change. The relay goes on every collider object in the
    /// actor's subtree (the actor itself included), because Unity sends a contact callback to
    /// the collider's own GameObject, not to its parent; each relay names the sheet actor so the
    /// push still lands on this sheet. A sheet that uses trigger words with no collider anywhere
    /// in its subtree warns once, because no trigger callback can reach it.</summary>
    private void AttachColliderRelay(SheetInstance sheet)
    {
        if (sheet == null || sheet.Actor == null || sheet.Triggers == null)
            return;
        bool needsCollides = false;
        bool needsTrigger = false;
        foreach (TriggerDescriptor trigger in sheet.Triggers)
        {
            if (trigger.Kind == TriggerKind.Collides || trigger.Kind == TriggerKind.StopsColliding)
                needsCollides = true;
            else if (trigger.Kind == TriggerKind.EntersTrigger || trigger.Kind == TriggerKind.ExitsTrigger)
                needsTrigger = true;
        }
        if (!needsCollides && !needsTrigger)
            return;
        bool attached = false;
        var pending = new Stack<Transform>();
        pending.Push(sheet.Actor.transform);
        while (pending.Count > 0)
        {
            Transform t = pending.Pop();
            if (t == null)
                continue;
            GameObject go = t.gameObject;
            if (go != null && (go.GetComponent<Collider>() != null || go.GetComponent<Collider2D>() != null))
            {
                ColliderRelay relay = go.GetComponent<ColliderRelay>();
                if (relay == null)
                    relay = go.AddComponent<ColliderRelay>();
                relay.SheetActor = sheet.Actor;
                attached = true;
            }
            int children = t.childCount;
            for (int i = 0; i < children; i++)
                pending.Push(t.GetChild(i));
        }
        if (!attached)
        {
            if (needsTrigger && warnedActions.Add("trigger-no-collider:" + sheet.ActorName))
                Debug.Log("EventRuntime: the sheet on \"" + sheet.ActorName + "\" uses `enters trigger` / " +
                          "`exits trigger`, but the actor has no Collider in its subtree, so no trigger callback " +
                          "can fire. Give the actor (or the trigger zone, plus a Rigidbody or CharacterController " +
                          "on one side) a collider.");
            // Solid-only sheets keep the old attachment on the actor root.
            if (needsCollides && !sheet.Actor.TryGetComponent<ColliderRelay>(out ColliderRelay _))
                sheet.Actor.AddComponent<ColliderRelay>();
        }
    }
}
