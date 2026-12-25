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
    public virtual void RaisePush(PushSignal signal)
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
    /// One tick of the selection's own input: keys 1-0 recall or (with Shift) assign a control
    /// group, and the mouse picks, adds and drags (13.7a part B).
    /// </summary>
    private void TickSelection(double delta)
    {
        Selection.PollControlGroupKeys(World);
        TickSelectionMouse();
        // The right click is the order half of the same mouse (13.7c-4): it reads the selection the
        // left click just changed, so a click-and-order in one frame orders the new selection.
        TickOrderRightClick();
    }

    private bool selectionPressed;
    private bool selectionDragging;
    /// <summary>Where the button went down, in the marquee's own space (top-left origin).</summary>
    private double selectionPressX;
    private double selectionPressY;

    /// <summary>
    /// The mouse half of click and drag selection: a press records the point, a press that travels
    /// past <see cref="BoxSelect.DragThreshold"/> becomes a marquee, and the release resolves it as
    /// a drag (box) or as a plain click. Shift is the add/remove modifier in both cases, and a plain
    /// click on bare ground clears the selection.
    /// </summary>
    private void TickSelectionMouse()
    {
        // A click that landed on the minimap panel belongs to the map (61c): it pans the camera, and
        // must not select the panel or clear the selection behind it. An aim (38a) uses up its own
        // click the same way.
        if (minimapAtePointer || aimAtePointer || inventoryDragAtePointer)
            return;
        Camera cam = PointerCamera();
        if (cam == null)
            return;
        Vector3 mouse = Input.mousePosition;
        // Input.mousePosition is pixels from the bottom-left; the marquee math is top-left.
        double x = mouse.x;
        double y = cam.pixelHeight - mouse.y;

        if (Input.GetMouseButtonDown(0))
        {
            selectionPressed = true;
            selectionDragging = false;
            selectionPressX = x;
            selectionPressY = y;
        }
        if (selectionPressed && Input.GetMouseButton(0) &&
            BoxSelect.IsDrag(selectionPressX, selectionPressY, x, y))
            selectionDragging = true;
        if (!selectionPressed || !Input.GetMouseButtonUp(0))
            return;

        selectionPressed = false;
        bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        if (selectionDragging)
        {
            selectionDragging = false;
            ApplyBoxSelect(cam, BoxScreenRect.FromCorners(selectionPressX, selectionPressY, x, y), shift);
            return;
        }
        ApplyClickSelect(cam, shift);
    }

    /// <summary>
    /// One click: what is under the pointer, whether its sheet allows being selected, and then the
    /// plain/Shift decision <see cref="ClickSelect.Resolve"/> makes. Clicking an actor with no sheet
    /// (the ground, a prop) is the same answer as clicking nothing, so a plain click clears.
    /// </summary>
    private void ApplyClickSelect(Camera cam, bool shift)
    {
        GameObject picked = null;
        Ray ray = cam.ScreenPointToRay(Input.mousePosition);
        RaycastHit hit;
        if (Physics.Raycast(ray.origin, ray.direction, out hit, 1000f))
            picked = hit.collider.gameObject;

        GameObject actor = picked != null ? SheetActorOf(picked) : null;
        SheetInstance sheet = actor != null ? SheetForActor(actor) : null;
        bool hasSheet = sheet != null;
        bool selectable = ClickSelect.IsSelectable(sheet != null ? sheet.Variables : null, actor, hasSheet);
        bool selected = actor != null && Selection.IsSelected(actor);

        switch (ClickSelect.Resolve(hasSheet, selectable, selected, shift))
        {
            case ClickSelectMode.Replace:
                Selection.ReplaceSelection(new object[] { actor });
                break;
            case ClickSelectMode.Add:
                Selection.Select(actor);
                break;
            case ClickSelectMode.Remove:
                Selection.Deselect(actor);
                break;
            default:
                if (ClickSelect.ClearsOnGround(shift))
                    Selection.Clear();
                break;
        }
    }

    /// <summary>
    /// A released marquee: every live sheet's actor is projected, filtered (selectable, in front of
    /// the camera, inside the viewport, friendly under fog) and handed to
    /// <see cref="BoxSelect.Resolve"/> with the current selection kept under Shift. The friendly
    /// filter is <see cref="BoxSelect.IsFriendly"/> fed from the fog grid — the local player's own
    /// visible actors only, Flax's <c>MarqueeView.TryProject</c>; teams (13.7g) remain unported,
    /// and `my Player` is the team answer fog already reads.
    /// </summary>
    private void ApplyBoxSelect(Camera cam, BoxScreenRect marquee, bool shift)
    {
        var candidates = new List<BoxSelectCandidate>();
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (!Alive(sheet))
                continue;
            if (TryProjectActor(cam, sheet.Actor, out BoxSelectCandidate candidate))
                candidates.Add(candidate);
        }

        List<object> keep = shift ? new List<object>(Selection.Selected) : null;
        Selection.ReplaceSelection(BoxSelect.Resolve(marquee, candidates, keep));
    }

    /// <summary>
    /// One actor as the marquee and the selection boxes see it: projected, filtered (selectable, in
    /// front of the camera, inside the viewport, friendly under fog), with a building's bounds
    /// measured. The drag selection and the drawn boxes share this, so a box and a drag test can
    /// never disagree about where a unit is.
    /// </summary>
    private bool TryProjectActor(Camera cam, GameObject actor, out BoxSelectCandidate candidate)
    {
        candidate = new BoxSelectCandidate();
        if (!ProjectActor(cam, actor, candidate))
        {
            candidate = null;
            return false;
        }
        return true;
    }

    /// <summary>
    /// The same projection into a candidate the caller owns, so a once-a-frame view can reuse one
    /// object instead of allocating one per selected actor per frame. Every field is reset first,
    /// so a reused candidate never carries the last actor's bounds.
    /// </summary>
    private bool ProjectActor(Camera cam, GameObject actor, BoxSelectCandidate candidate)
    {
        if (candidate == null)
            return false;
        candidate.Actor = null;
        candidate.X = 0;
        candidate.Y = 0;
        candidate.Bounds = default;
        candidate.HasBounds = false;
        candidate.Building = false;
        candidate.Selectable = false;
        candidate.OnScreen = false;
        candidate.Friendly = false;

        if (actor == null)
            return false;
        SheetInstance sheet = SheetForActor(actor);
        if (!ClickSelect.IsSelectable(sheet != null ? sheet.Variables : null, actor, sheet != null))
            return false;

        Vector3 screen = cam.WorldToScreenPoint(actor.transform.position);
        if (screen.z < 0f)
            return false;
        double x = screen.x;
        double y = cam.pixelHeight - screen.y;
        if (x < 0.0 || y < 0.0 || x > cam.pixelWidth || y > cam.pixelHeight)
            return false;

        int localPlayer = Fog.LocalPlayer;
        candidate.Actor = actor;
        candidate.X = x;
        candidate.Y = y;
        candidate.Selectable = true;
        candidate.OnScreen = true;
        candidate.Friendly = BoxSelect.IsFriendly(Fog.Enabled, localPlayer,
            Fog.PlayerOf(actor), Fog.IsVisibleTo(localPlayer, actor));
        candidate.Building = IsBuildingSheet(sheet);
        if (candidate.Building)
            AddBuildingBounds(cam, actor, candidate);
        return true;
    }

    /// <summary>
    /// Projects the eight corners of the actor's own scale box, which is the closest the engine has
    /// to Flax's actor bounds (its colliders carry no size, and a renderer exposes no bounds), so a
    /// barracks is boxed by the shape it is rather than as a point at its feet.
    /// </summary>
    private static void AddBuildingBounds(Camera cam, GameObject actor, BoxSelectCandidate candidate)
    {
        Vector3 centre = actor.transform.position;
        Vector3 half = actor.transform.localScale * 0.5f;
        for (int corner = 0; corner < 8; corner++)
        {
            Vector3 point = centre + new Vector3(
                (corner & 1) == 0 ? -half.x : half.x,
                (corner & 2) == 0 ? -half.y : half.y,
                (corner & 4) == 0 ? -half.z : half.z);
            Vector3 screen = cam.WorldToScreenPoint(point);
            candidate.AddCorner(screen.x, cam.pixelHeight - screen.y);
        }
    }

    /// <summary>
    /// The nearest ancestor of a picked collider that has an event sheet, or null. A model is often
    /// a child of the actor that carries the sheet, so the pick walks up rather than demanding the
    /// sheet sit on the collider's own object.
    /// </summary>
    private GameObject SheetActorOf(GameObject picked)
    {
        Transform t = picked.transform;
        while (t != null)
        {
            GameObject candidate = t.gameObject;
            if (SheetForActor(candidate) != null)
                return candidate;
            t = t.parent;
        }
        return null;
    }

    /// <summary>A building is whatever its sheet marked with <c>my Building</c> (the flag 13.7d's
    /// construction sets and 13.7c-4's right click reads).</summary>
    private static bool IsBuildingSheet(SheetInstance sheet)
    {
        if (sheet == null || sheet.Actor == null)
            return false;
        return ClickSelect.IsSelectableFlag(sheet.Variables, sheet.Actor, "Building");
    }

    /// <summary>The same test for a selected actor, which is the shape <see cref="SelectionInfo"/>
    /// and the selection conditions ask for.</summary>
    public bool IsBuildingActor(object actor)
    {
        GameObject go = actor as GameObject;
        return go != null && IsBuildingSheet(SheetForActor(go));
    }

    /// <summary>
    /// An actor's kind for <c>selection is all Marine</c> and <c>my selected kind</c>: the
    /// <c>.events</c> file that drives it, without its extension, so every Marine instance answers
    /// Marine however it is named in the scene.
    /// </summary>
    public string KindOfActor(object actor)
    {
        GameObject go = actor as GameObject;
        SheetInstance sheet = go != null ? SheetForActor(go) : null;
        return sheet != null ? SelectionInfo.NormalizeKind(sheet.Source) : "";
    }

    /// <summary>
    /// <c>selected units goto there</c> / <c>selected buildings stop</c> / <c>selected face Player</c>
    /// (13.7a part C): the order is parsed once, the actors are taken from the live selection in
    /// selection order, and each one runs it as if the line were on its own sheet — so `me`, its
    /// own variables and its own warnings all behave exactly as they do there. 
    /// </summary>
    private void ExecuteOnSelection(EventContext context, ActionSpec spec)
    {
        if (spec.OrderWords == null || spec.OrderWords.Count == 0)
        {
            if (warnedActions.Add("selected:none"))
                Debug.Log("EventRuntime: `selected` needs an order after it — `selected units goto there`.");
            return;
        }
        ActionSpec order = Actions.Parse(spec.OrderWords);
        if (order.Verb == ActionVerb.Unknown || !SelectionInfo.AllowsOrderScope(order.Verb))
        {
            if (warnedActions.Add("selected:" + order.Leftover))
                Debug.Log("EventRuntime: `selected " + order.Leftover + "` is not an order this port runs.");
            return;
        }

        List<object> targets = SelectionInfo.ForScope(Selection.Selected, spec.Scope, IsBuildingActor);
        if (targets.Count == 0)
        {
            if (warnedActions.Add("selected:empty" + spec.Scope))
                Debug.Log("EventRuntime: `selected " + (spec.Scope == SelectionOrderScope.Units
                    ? "units" : spec.Scope == SelectionOrderScope.Buildings ? "buildings" : "")
                    + "` needs something selected — nothing was ordered.");
            return;
        }

        for (int i = 0; i < targets.Count; i++)
        {
            GameObject actor = targets[i] as GameObject;
            if (actor == null)
                continue;
            var perActor = new EventContext
            {
                Me = actor,
                Other = context.Other,
                Runtime = this,
                Sheet = SheetForActor(actor) ?? context.Sheet,
            };
            Execute(perActor, order);
        }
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
