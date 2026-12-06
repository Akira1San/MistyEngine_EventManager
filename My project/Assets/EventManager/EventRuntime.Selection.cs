using System;
using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// The RTS selection half of the runtime (13.7a): the selection set, its control groups, the
/// <c>select</c> / <c>deselect</c> verbs and the <c>set my control group</c> statement. Kept in its
/// own partial file so the unit/event runtime is not one long switch. The engine-facing click and
/// drag layer lives beside it (13.7a part B).
/// </summary>
public partial class EventRuntime
{
    private global::Selection selectionSet;

    /// <summary>
    /// The scene's selection. Created on first use so a scene with no RTS content pays nothing,
    /// and kept per runtime instance so re-playing a scene starts empty.
    /// </summary>
    public global::Selection Selection
    {
        get
        {
            if (selectionSet == null)
                selectionSet = new global::Selection(this);
            return selectionSet;
        }
    }

    /// <summary>
    /// Enqueues a push signal for every live sheet — how the selection set announces
    /// <c>when me is selected</c>, <c>when selection changes</c> and the control group keys
    /// without knowing which sheets exist.
    /// </summary>
    public void RaisePush(PushSignal signal)
    {
        if (signal == null)
            return;
        for (int s = 0; s < Sheets.Count; s++)
        {
            if (Alive(Sheets[s]))
                Sheets[s].PushQueue.Enqueue(signal);
        }
    }

    public void SelectActor(object actor)
    {
        Selection.Select(actor);
    }

    public void DeselectActor(object actor)
    {
        Selection.Deselect(actor);
    }

    /// <summary>Drops a destroyed actor out of the selection and every control group without
    /// raising events for the dead object.</summary>
    public void ForgetSelection(object actor)
    {
        selectionSet?.Forget(actor);
    }

    /// <summary>
    /// One tick of the key side of the selection: keys 1-0 recall or (with Shift) assign a control
    /// group. The click and drag polls join this in 13.7a part B.
    /// </summary>
    private void TickSelection(double delta)
    {
        Selection.PollControlGroupKeys(World);
    }

    /// <summary>
    /// <c>select me</c> / <c>select &lt;thing&gt;</c> adds one actor; <c>select all &lt;name&gt;</c>
    /// replaces the selection with every actor of that name; <c>select units near me by &lt;n&gt;</c>
    /// replaces it with everything within that radius (Flax
    /// <c>FlaxActions.Selection.ExecuteSelect</c>).
    /// </summary>
    private void ExecuteSelect(EventContext context, ActionSpec spec)
    {
        if (spec.All)
        {
            var matches = new List<object>();
            foreach (object other in World.Actors())
            {
                if (other == null)
                    continue;
                if (string.Equals(World.NameOf(other), spec.Thing, StringComparison.OrdinalIgnoreCase))
                    matches.Add(other);
            }
            if (matches.Count == 0 && warnedActions.Add("select all:" + spec.Thing))
                Debug.Log("EventRuntime: I couldn't find any \"" + spec.Thing + "\" to select.");
            Selection.ReplaceSelection(matches);
            return;
        }
        if (spec.Near)
        {
            GameObject anchor = ResolveActor(context, spec.Thing);
            if (anchor == null)
            {
                if (warnedActions.Add("select near:" + spec.Thing))
                    Debug.Log("EventRuntime: I couldn't find \"" + spec.Thing + "\" to select units near.");
                return;
            }
            double radius = spec.HasNumber ? spec.Number : 5.0;
            var matches = new List<object>();
            foreach (object other in World.Actors())
            {
                if (other == null || ReferenceEquals(other, anchor))
                    continue;
                if (World.Distance2D(anchor, other) <= radius)
                    matches.Add(other);
            }
            Selection.ReplaceSelection(matches);
            return;
        }
        GameObject target = ResolveActor(context, spec.Thing);
        if (target == null)
        {
            if (warnedActions.Add("select:" + spec.Thing))
                Debug.Log("EventRuntime: I couldn't find \"" + spec.Thing + "\" to select.");
            return;
        }
        Selection.Select(target);
    }

    /// <summary><c>deselect me</c> / <c>deselect &lt;thing&gt;</c> / <c>deselect all</c>.</summary>
    private void ExecuteDeselect(EventContext context, ActionSpec spec)
    {
        if (spec.All)
        {
            Selection.Clear();
            return;
        }
        GameObject target = ResolveActor(context, spec.Thing);
        if (target == null)
        {
            if (warnedActions.Add("deselect:" + spec.Thing))
                Debug.Log("EventRuntime: I couldn't find \"" + spec.Thing + "\" to deselect.");
            return;
        }
        Selection.Deselect(target);
    }

    /// <summary>
    /// <c>set my control group to &lt;n&gt;</c>. Flax read it two ways: on a unit's own sheet the
    /// unit joined alone, on the global sheet the current selection became the group (it could
    /// tell them apart through its <c>GlobalHost</c>). Misty has no global host, so the rule is the
    /// selection itself: something selected means those actors become the group — which is what a
    /// global sheet and a selected unit's own sheet both mean — and an empty selection means the
    /// acting actor joins alone.
    /// </summary>
    private void ExecuteSetControlGroup(EventContext context, SetControlGroupNode node)
    {
        if (!global::Selection.IsValidGroup(node.Group))
            return;
        if (Selection.Count > 0)
            Selection.SetControlGroup(node.Group, Selection.Selected);
        else
            Selection.AddToControlGroup(node.Group, context.Me);
    }
}
