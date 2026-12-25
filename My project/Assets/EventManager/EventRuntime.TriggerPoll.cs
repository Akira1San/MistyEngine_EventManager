using System;
using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// Trigger polling (section 63 step 3): the slot and row button wiring, `PollTriggers` and its per-kind helpers, arrival, resource changes, `PollWatch`, `BecomesFires`, and the key edge poll. Moved unchanged from EventRuntime.cs.
/// </summary>
public partial class EventRuntime
{
    private void WireSlotButtons(SheetInstance sheet)
    {
        for (int i = 0; i < sheet.Triggers.Count; i++)
        {
            TriggerDescriptor trigger = sheet.Triggers[i];
            if (trigger.Kind != TriggerKind.GridSlotClicked)
                continue;
            // Slot 0 is the wildcard (`when any slot ...`): wire every authored cell.
            int firstSlot = trigger.Slot == 0 ? 1 : trigger.Slot;
            int lastSlot = trigger.Slot == 0 ? MaxCells : trigger.Slot;
            for (int wanted = firstSlot; wanted <= lastSlot; wanted++)
            {
            GameObject go = FindSlotActor(trigger.Grid, wanted);
            Button button = go != null ? go.GetComponent<Button>() : null;
            if (button == null && go != null)
                button = go.GetComponentInChildren<Button>();
            if (button == null)
                continue;
            int slot = wanted;
            string grid = trigger.Grid;
            bool twoD = string.Equals(grid, InventoryBlockName(sheet.Variables), StringComparison.OrdinalIgnoreCase);
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(delegate
            {
                // A drag on the 2-D grid already moved (or cancelled) the item; its release must
                // not push a second click for the same gesture.
                if (InventoryDragAteClick)
                    return;
                // An empty slot answers no click (Flax's CellClickMatches), so the body can trust
                // `my ClickedSlot` to be a real item — with one exception: on the authored 2-D
                // block a BLANK cell answers while an item is held, because the blank cell is
                // where a click-then-click move lands (Flax's CellsAuthored rule, Part C). The
                // flat list keeps the strict rule. `my ClickedSlot` then reads empty.
                Inventory bag = InventoryOf(sheet.Actor);
                if (bag == null)
                    return;
                if (twoD)
                {
                    bool holding = heldCells.TryGetValue(sheet.Actor, out int heldSlot) && heldSlot > 0;
                    if (bag.GridModel == null || (bag.GridModel.ItemAt(slot - 1) == null && !holding))
                        return;
                }
                else if (string.IsNullOrEmpty(bag.SlotText(slot)))
                    return;
                sheet.PushQueue.Enqueue(new PushSignal
                {
                    Kind = TriggerKind.GridSlotClicked,
                    Grid = grid,
                    Slot = slot,
                });
            });
            }
        }
    }

    /// <summary>
    /// Wire the authored list rows named by `when row &lt;n&gt; of list &lt;thing&gt; is clicked`
    /// (Task 32c-3). A row answers only when the runtime list actually holds that row, so a blank
    /// tail left by `clear list` never fires. The row actor needs an authored Button (or a child
    /// Button), the same way a grid slot does.
    /// </summary>
    private void WireRowButtons(SheetInstance sheet)
    {
        for (int i = 0; i < sheet.Triggers.Count; i++)
        {
            TriggerDescriptor trigger = sheet.Triggers[i];
            if (trigger.Kind != TriggerKind.RowClicked)
                continue;
            GameObject go = FindRowActor(trigger.List, trigger.Row);
            Button button = go != null ? go.GetComponent<Button>() : null;
            if (button == null && go != null)
                button = go.GetComponentInChildren<Button>();
            if (button == null)
                continue;
            int row = trigger.Row;
            string list = trigger.List;
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(delegate
            {
                // A blank row answers no click (Flax's CellClickMatches), so the body can trust
                // `my ClickedRow` to be a real row.
                List<string> rows = ListOf(list);
                if (row < 1 || row > rows.Count || string.IsNullOrEmpty(rows[row - 1]))
                    return;
                sheet.PushQueue.Enqueue(new PushSignal
                {
                    Kind = TriggerKind.RowClicked,
                    List = list,
                    Row = row,
                });
            });
        }
    }

    /// <summary>
    /// Wire the UI buttons named by `when &lt;thing&gt; is clicked/pressed/released`
    /// (Task 32c-2). Misty exposes only `Button.onClick` — no pressed state — so one completed
    /// click raises ButtonPressed, then Clicked, then ButtonReleased into every sheet's push
    /// queue and `Matches` filters by name, the way Flax broadcasts a click. A disabled button
    /// never fires onClick, so it stays silent. An actor with no Button keeps the 3D raycast
    /// path in `PollTriggers`. The click is broadcast rather than queued only on this sheet, so
    /// rewiring the same button from another sheet (RemoveAllListeners) still reaches everyone.
    /// </summary>
    private void WireButtonTriggers(SheetInstance sheet)
    {
        var wired = new HashSet<Button>();
        for (int i = 0; i < sheet.Triggers.Count; i++)
        {
            TriggerDescriptor trigger = sheet.Triggers[i];
            if (trigger.Kind != TriggerKind.Clicked &&
                trigger.Kind != TriggerKind.ButtonPressed &&
                trigger.Kind != TriggerKind.ButtonReleased)
                continue;
            bool mine = string.Equals(trigger.RequireName, "me", System.StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(trigger.RequireName, "my", System.StringComparison.OrdinalIgnoreCase);
            GameObject go = mine ? sheet.Actor : World.FindActor(trigger.RequireName) as GameObject;
            Button button = go != null ? go.GetComponent<Button>() : null;
            if (button == null && go != null)
                button = go.GetComponentInChildren<Button>();
            if (button == null || !wired.Add(button))
                continue;
            string buttonName = go.name;
            GameObject captured = go;
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(delegate { BroadcastButtonClick(buttonName, captured, button); });
        }
    }

    /// <summary>Raises one completed UI click (Task 32c-2) on every sheet: pressed, then
    /// clicked, then released. `Matches` decides whose trigger it is; `other` in a matched
    /// body is the button's actor.</summary>
    private void BroadcastButtonClick(string name, GameObject actor, Button button)
    {
        // The down state the pressed/released conditions read (62c): one frame per click.
        UiPresses.MarkDown(button, Misty.Time.frameCount);
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance target = Sheets[s];
            if (!Alive(target) || target.PushQueue == null)
                continue;
            target.PushQueue.Enqueue(new PushSignal { Kind = TriggerKind.ButtonPressed, Name = name, Other = actor });
            target.PushQueue.Enqueue(new PushSignal { Kind = TriggerKind.Clicked, Name = name, Other = actor });
            target.PushQueue.Enqueue(new PushSignal { Kind = TriggerKind.ButtonReleased, Name = name, Other = actor });
        }
    }

    /// <summary>
    /// The player a player-input trigger answers for: the one it names, or — for
    /// `when shoot is pressed`, which names none — the sheet's own slot from its actor name, player
    /// 1 when the actor has no number. So one `Player2` sheet fires its own sign-off key.
    /// </summary>
    private static int PlayerOfTrigger(SheetInstance sheet, TriggerDescriptor trigger)
    {
        if (trigger.PlayerId > 0)
            return trigger.PlayerId;
        if (sheet != null && Players.TryReadNumber(sheet.ActorName, out int own))
            return own;
        return 1;
    }

    /// <summary>The think rate used when no usable `ThinkRate` is set (optimization task 4).</summary>
    public const double DefaultThinkRate = 0.2;

    /// <summary>The seconds between two `when think` fires: `ThinkRate` from the actor local,
    /// else the global `ThinkRate`, when it is a number above 0; else
    /// <see cref="DefaultThinkRate"/>. An unset value never reads 0 as "every poll" here.</summary>
    public static double ThinkInterval(EventVariables variables, object actor)
    {
        if (variables == null)
            return DefaultThinkRate;
        ValueBox box;
        if (actor != null && variables.HasLocal(actor, "ThinkRate"))
            box = variables.GetLocal(actor, "ThinkRate");
        else if (variables.HasGlobal("ThinkRate"))
            box = variables.GetGlobal("ThinkRate");
        else
            return DefaultThinkRate;
        double rate = box.AsNumber();
        if (double.IsNaN(rate) || double.IsInfinity(rate) || rate <= 0)
            return DefaultThinkRate;
        return rate;
    }

    private void PollTriggers(SheetInstance sheet)
    {
        // Hidden sheets do not poll (Task 32a-1 decision, above DrainPushes).
        if (sheet.Actor != null && !sheet.Actor.activeInHierarchy)
            return;
        // A camera-gated sheet keeps its watch baselines and contact sets and polls again on the
        // first visible tick (optimization task 2).
        if (sheet.CameraGated)
            return;
        var context = new EventContext
        {
            Me = sheet.Actor,
            Other = null,
            Runtime = this,
            Sheet = sheet,
        };
        for (int i = 0; i < sheet.Triggers.Count; i++)
        {
            if (sheet.FiredThisTick[i])
                continue;
            TriggerDescriptor trigger = sheet.Triggers[i];
            bool fired = false;
            // The actor a poll trigger matched this tick (a touch), handed to the event as `other`.
            object firedOther = null;
            switch (trigger.Kind)
            {
                case TriggerKind.KeyHeld:
                    fired = World.IsKeyHeld(trigger.Key);
                    break;
                case TriggerKind.ControlGroupHeld:
                {
                    int group;
                    fired = int.TryParse(trigger.RequireName, out group) &&
                            World.IsKeyHeld(global::Selection.KeyForGroup(group));
                    break;
                }
                case TriggerKind.EverySeconds:
                {
                    // 64d: a variable interval (`every my Tick seconds`) re-reads on every poll, so
                    // shrinking it fires sooner and growing it delays the next tick; the literal
                    // form keeps its classify-time Seconds. An unset variable reads 0, which —
                    // like `every 0 seconds` — fires on every poll.
                    double interval = trigger.WatchTarget != null
                        ? context.Evaluate(trigger.WatchTarget).AsNumber()
                        : trigger.Seconds;
                    if (Time - sheet.LastFire[i] >= interval)
                    {
                        sheet.LastFire[i] = Time;
                        fired = true;
                    }
                    break;
                }
                case TriggerKind.Think:
                {
                    // Optimization task 4: the think timer reads `my ThinkRate` (actor local, then
                    // the global `ThinkRate`) on every poll and falls back to the safe default
                    // rate when it is missing, 0, negative, NaN or infinite.
                    if (Time - sheet.LastFire[i] >= ThinkInterval(sheet.Variables, sheet.Actor))
                    {
                        sheet.LastFire[i] = Time;
                        fired = true;
                    }
                    break;
                }
                case TriggerKind.VarBecomes:
                case TriggerKind.VarBecomesNot:
                case TriggerKind.VarChanges:
                case TriggerKind.RisesAbove:
                case TriggerKind.FallsBelow:
                case TriggerKind.Crosses:
                    fired = PollWatch(sheet, i, trigger, context);
                    break;
                case TriggerKind.StateIsFor:
                    fired = PollStateIsFor(sheet, i, trigger);
                    break;
                case TriggerKind.StaysNear:
                case TriggerKind.StaysAwayFrom:
                    fired = PollNearDwell(sheet, i, trigger, context);
                    break;
                case TriggerKind.ConditionStays:
                    fired = PollConditionDwell(sheet, i, trigger, context);
                    break;
                case TriggerKind.ObjectiveStaged:
                    fired = PollObjectiveStaged(sheet, i, trigger);
                    break;
                case TriggerKind.TeamScores:
                    fired = PollTeamScores(sheet, i, trigger);
                    break;
                case TriggerKind.ResourceChanges:
                    fired = PollResourceChanges(sheet, i);
                    break;
                case TriggerKind.SliderChanged:
                {
                    double value = PollSliderValue(trigger.RequireName);
                    if (double.IsNaN(value))
                        break;
                    WatchState state = sheet.Watch[i];
                    fired = state.HasValue && value != state.LastValue;
                    state.LastValue = value;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.TextChanged:
                {
                    InputField field = FindInputField(trigger.RequireName);
                    if (field == null)
                        break;
                    string text = field.text ?? "";
                    WatchState state = sheet.Watch[i];
                    fired = state.HasValue && !string.Equals(state.LastText ?? "", text, StringComparison.Ordinal);
                    state.LastText = text;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.FieldFocused:
                case TriggerKind.FieldLostFocus:
                {
                    // The focus is the logical name `focus <thing>` wrote, else the engine's
                    // selection on the actor or a control under it — no longer only an Input
                    // Field, so `focus PausePanel` fires this too (Task 32a-2).
                    bool focused = UiFocusIs(trigger.RequireName);
                    WatchState state = sheet.Watch[i];
                    bool was = state.HasValue && state.LastValue > 0;
                    fired = trigger.Kind == TriggerKind.FieldFocused ? focused && !was : was && !focused;
                    state.LastValue = focused ? 1 : 0;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.FieldSubmitted:
                {
                    // `onEndEdit` also fires when the field merely loses focus, so submit is the
                    // key itself: Enter while this field holds the UI selection (Task 32c-4).
                    InputField field = FindInputField(trigger.RequireName);
                    if (field == null || !IsUiSelected(field.gameObject))
                        break;
                    fired = Input.GetKeyDown(KeyCode.Return);
                    break;
                }
                case TriggerKind.Near:
                case TriggerKind.NoLongerNear:
                {
                    object subject = ResolveTriggerSubject(trigger, context);
                    object target = World.FindActor(trigger.RequireName);
                    double dist = trigger.HasDistance ? TriggerDistance(trigger, sheet) : 2.0;
                    bool near = World.Distance2D(subject, target) <= dist;
                    WatchState state = sheet.Watch[i];
                    bool wasNear = state.HasValue && state.LastValue > 0;
                    fired = trigger.Kind == TriggerKind.Near
                        ? near && !wasNear
                        : ExitEdgeFires(wasNear, near);
                    state.LastValue = near ? 1 : 0;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.Sees:
                case TriggerKind.StopsSeeing:
                {
                    object subject = ResolveTriggerSubject(trigger, context);
                    // `when Guard sees me` names this sheet's own actor as the watched target.
                    object target = string.Equals(trigger.RequireName, "me", System.StringComparison.OrdinalIgnoreCase) ||
                                    string.Equals(trigger.RequireName, "my", System.StringComparison.OrdinalIgnoreCase)
                        ? sheet.Actor
                        : World.FindActor(trigger.RequireName);
                    double dist = trigger.HasDistance ? TriggerDistance(trigger, sheet) : 8.0;
                    bool sees = subject != null && target != null &&
                                World.Distance2D(subject, target) <= dist &&
                                WithinSightFieldOfView(sheet.Variables, subject, target) &&
                                World.CanSee(subject, target);
                    WatchState state = sheet.Watch[i];
                    bool wasSees = state.HasValue && state.LastValue > 0;
                    // One watch slot serves both kinds: `Sees` is the rising edge, `StopsSeeing`
                    // the falling one. A sight that was never true has not just been lost, so the
                    // first tick (no value yet) never fires the loss.
                    fired = trigger.Kind == TriggerKind.Sees ? sees && !wasSees : !sees && wasSees;
                    state.LastValue = sees ? 1 : 0;
                    state.HasValue = true;
                    // Contact strength (66g): a seen target is a full contact.
                    if (sees && subject != null && target != null)
                        contacts.Report(sheet.Actor, target, ContactTable.SightStrength);
                    break;
                }
                case TriggerKind.SeenBy:
                {
                    // `when me is seen by <thing>` (GTA2 gameplay trigger upgrade): the same
                    // distance + line-of-sight test as `sees`, asked the other way round, with
                    // the observer riding along as `other`.
                    object observer = World.FindActor(trigger.RequireName);
                    object seenMe = sheet.Actor;
                    double dist = trigger.HasDistance ? TriggerDistance(trigger, sheet) : 8.0;
                    bool seen = observer != null && seenMe != null &&
                                World.Distance2D(observer, seenMe) <= dist &&
                                WithinSightFieldOfView(sheet.Variables, observer, seenMe) &&
                                World.CanSee(observer, seenMe);
                    WatchState state = sheet.Watch[i];
                    bool wasSeen = state.HasValue && state.LastValue > 0;
                    fired = seen && !wasSeen;
                    if (fired)
                    {
                        firedOther = observer;
                        contacts.Report(sheet.Actor, observer, ContactTable.SightStrength);
                    }
                    state.LastValue = seen ? 1 : 0;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.MeHears:
                {
                    if (context.Me == null)
                        break;
                    float dist = trigger.HasDistance ? (float)TriggerDistance(trigger, sheet) : float.MaxValue;
                    object source = null;
                    fired = HeardNew(sheet, trigger.RequireName, context.Me.transform.position, dist,
                        trigger.RequireSource, out source);
                    // Contact strength (66g): a heard sound is a weaker contact, named after
                    // the sound (a sheet without a seen target still knows something is there).
                    if (fired)
                    {
                        if (source != null)
                            firedOther = source;
                        contacts.Report(sheet.Actor, trigger.RequireName, ContactTable.HearStrength);
                    }
                    break;
                }
                case TriggerKind.VehicleDestroyed:
                {
                    // `when my vehicle is destroyed` (GTA2 gameplay trigger upgrade, item 7): the
                    // vehicle this actor was bound to went away or became inactive. Fires once,
                    // and the occupant is dropped from it.
                    WatchState state = sheet.Watch[i];
                    object bound = VehicleOf(sheet.Actor);
                    if (bound != null && VehicleAlive(bound))
                    {
                        state.LastOther = null;
                        state.LastValue = 0;
                        state.HasValue = true;
                        break;
                    }
                    if (bound != null && !ReferenceEquals(state.LastOther, bound))
                    {
                        LeaveVehicleFor(sheet.Actor);
                        fired = true;
                        state.LastOther = bound;
                        state.LastValue = 1;
                        state.HasValue = true;
                        break;
                    }
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.DriverIs:
                {
                    // `when driver is <actor>` (GTA2 gameplay trigger upgrade, item 7): polled on
                    // the vehicle's own sheet; fires once when its driver becomes the named actor.
                    object vehicle = sheet.Actor;
                    object driver = vehicle != null ? DriverOf(vehicle) : null;
                    bool matches = false;
                    if (driver != null)
                    {
                        string wanted = trigger.RequireName ?? "";
                        if (string.Equals(wanted, "me", System.StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(wanted, "my", System.StringComparison.OrdinalIgnoreCase))
                            matches = ReferenceEquals(driver, vehicle);
                        else
                            matches = string.Equals(NameOfActor(driver), wanted,
                                System.StringComparison.OrdinalIgnoreCase);
                    }
                    WatchState state = sheet.Watch[i];
                    bool wasDriver = state.HasValue && state.LastValue > 0;
                    fired = matches && !wasDriver;
                    if (fired)
                        firedOther = driver;
                    state.LastValue = matches ? 1 : 0;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.MakesNoise:
                {
                    // `when me makes noise` (GTA2 gameplay trigger upgrade): polled rising edge of
                    // this actor's `my noise level`, so 0 → above 0 fires once.
                    double level = 0;
                    if (sheet.Variables != null && sheet.Actor != null &&
                        sheet.Variables.HasLocal(sheet.Actor, "noise level"))
                        level = sheet.Variables.GetLocal(sheet.Actor, "noise level").AsNumber();
                    WatchState state = sheet.Watch[i];
                    bool wasNoisy = state.HasValue && state.LastValue > 0;
                    bool noisy = level > 0;
                    fired = noisy && !wasNoisy;
                    state.LastValue = noisy ? 1 : 0;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.InShadow:
                case TriggerKind.InLight:
                {
                    // `when me is in shadow` / `when me is in light`: the enter edges of the
                    // shadow state the `me is in shadow` condition reads.
                    bool shadow = ActorInShadow(sheet.Actor);
                    bool target = trigger.Kind == TriggerKind.InShadow ? shadow : !shadow;
                    WatchState state = sheet.Watch[i];
                    bool was = state.HasValue && state.LastValue > 0;
                    fired = target && !was;
                    state.LastValue = target ? 1 : 0;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.ReloadComplete:
                {
                    // `reload` is a named timer, so its completion count is the edge.
                    if (sheet.ReloadSeen == null || i >= sheet.ReloadSeen.Length)
                        break;
                    int completed = cooldowns.Completion(sheet.Actor, Cooldowns.ReloadTimer);
                    if (completed <= sheet.ReloadSeen[i])
                        break;
                    sheet.ReloadSeen[i] = completed;
                    fired = true;
                    break;
                }
                case TriggerKind.CooldownReady:
                {
                    // The completion count is the edge: `when "stim" is ready` answers once per
                    // timer that ran out, not every tick it sits ready (38d).
                    if (sheet.CooldownSeen == null || i >= sheet.CooldownSeen.Length)
                        break;
                    int done = cooldowns.Completion(sheet.Actor, trigger.RequireName);
                    if (done <= sheet.CooldownSeen[i])
                        break;
                    sheet.CooldownSeen[i] = done;
                    fired = true;
                    break;
                }
                case TriggerKind.Touches:
                case TriggerKind.StopsTouching:
                {
                    // `when me touches ...` is the enter edge and `when me stops touching ...` /
                    // `when me leaves any <tag>` the exit edge (GTA2 gameplay trigger upgrade).
                    // Contact is the same distance `me is touching` uses. A tag matches every
                    // actor carrying it, and the actor touched (or left) rides along as `other`.
                    object subject = ResolveTriggerSubject(trigger, context);
                    bool touching = PollTouchContact(subject, trigger, context, out object touched);
                    WatchState state = sheet.Watch[i];
                    bool wasTouching = state.HasValue && state.LastValue > 0;
                    if (trigger.Kind == TriggerKind.Touches)
                    {
                        fired = touching && !wasTouching;
                        if (fired)
                            firedOther = touched;
                    }
                    else
                    {
                        fired = ExitEdgeFires(wasTouching, touching);
                        if (fired)
                        {
                            firedOther = ExitOther(trigger, state.LastOther);
                            state.LastOther = null;
                        }
                    }
                    if (touching && touched != null)
                        state.LastOther = touched;
                    state.LastValue = touching ? 1 : 0;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.OtherTouchesMe:
                {
                    // `when other touches me`: the mirror of `when me touches <thing>` on a sheet
                    // that belongs to the thing touched (GTA_Token.events). Any other actor in
                    // contact fires it once and the toucher rides along as `other`; the edge
                    // re-arms when no actor touches this one any more.
                    object touchedMe = sheet.Actor;
                    object toucher = ActorRefs.FirstOtherTouching(World, touchedMe,
                        candidate => IsTouch(candidate, touchedMe, trigger));
                    WatchState state = sheet.Watch[i];
                    bool wasTouched = state.HasValue && state.LastValue > 0;
                    fired = toucher != null && !wasTouched;
                    if (fired)
                        firedOther = toucher;
                    if (toucher != null)
                        state.LastOther = toucher;
                    state.LastValue = toucher != null ? 1 : 0;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.Overlaps:
                case TriggerKind.StopsOverlapping:
                {
                    // `when me overlaps <thing>` is the 3-D enter edge and `stops overlapping`
                    // its exit edge. `touches` reads the 2-D distance on purpose; this one does
                    // not, so a unit under a flying body is not "overlapped" by it. The
                    // `any <tag>` form uses the same first-in / last-out contact-set rule as the
                    // trigger-volume events, over tagged actors within the 3-D reach.
                    object subject = ResolveTriggerSubject(trigger, context);
                    if (!string.IsNullOrEmpty(trigger.RequireTag))
                    {
                        fired = PollOverlapTag(sheet, i, trigger, subject, out firedOther);
                        break;
                    }
                    object overlapped = subject != null ? World.FindActor(trigger.RequireName) : null;
                    double reach = trigger.HasDistance ? trigger.Distance : OverlapDistance;
                    bool inside = overlapped != null && World.Distance(subject, overlapped) <= reach;
                    WatchState state = sheet.Watch[i];
                    bool wasInside = state.HasValue && state.LastValue > 0;
                    if (trigger.Kind == TriggerKind.Overlaps)
                    {
                        fired = inside && !wasInside;
                        if (fired)
                            firedOther = overlapped;
                    }
                    else
                    {
                        fired = ExitEdgeFires(wasInside, inside);
                        if (fired)
                        {
                            firedOther = ExitOther(trigger, state.LastOther);
                            state.LastOther = null;
                        }
                    }
                    if (inside && overlapped != null)
                        state.LastOther = overlapped;
                    state.LastValue = inside ? 1 : 0;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.HealthLow:
                    fired = PollHealthLow(sheet, i, trigger);
                    break;
                case TriggerKind.PathBlocked:
                    fired = World.PathBlocked(context.Me);
                    break;
                case TriggerKind.ArrivesAt:
                    fired = PollArrival(sheet, i, trigger, out firedOther);
                    break;
                case TriggerKind.SoundDone:
                {
                    GameObject go = GameObject.Find(trigger.RequireName);
                    AudioSource src = go != null ? go.GetComponent<AudioSource>() : null;
                    bool playing = src != null && src.isPlaying;
                    WatchState state = sheet.Watch[i];
                    fired = state.HasValue && state.LastValue > 0 && !playing;
                    state.LastValue = playing ? 1 : 0;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.MusicEnd:
                {
                    AudioSource src = currentMusic;
                    if (!string.IsNullOrEmpty(trigger.RequireName))
                    {
                        GameObject go = GameObject.Find(trigger.RequireName);
                        AudioSource named = go != null ? go.GetComponent<AudioSource>() : null;
                        if (named != null)
                            src = named;
                    }
                    bool playing = src != null && src.isPlaying;
                    WatchState state = sheet.Watch[i];
                    fired = state.HasValue && state.LastValue > 0 && !playing;
                    state.LastValue = playing ? 1 : 0;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.ParticleEnd:
                {
                    ParticleSystem ps = FindParticle(context, trigger.RequireName);
                    bool playing = ps != null && ps.isPlaying;
                    WatchState state = sheet.Watch[i];
                    fired = state.HasValue && state.LastValue > 0 && !playing;
                    state.LastValue = playing ? 1 : 0;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.AnimStarts:
                    // Raised as a push when the clip is played (see PlayAnimation); nothing to poll.
                    break;
                case TriggerKind.LiftOff:
                case TriggerKind.Lands:
                case TriggerKind.BuildingDestroyed:
                    // Pushed by the verbs and by a killed building; nothing to poll.
                    break;
                case TriggerKind.Collides:
                case TriggerKind.StopsColliding:
                case TriggerKind.EntersTrigger:
                case TriggerKind.ExitsTrigger:
                    // Pushed by ColliderRelay from the engine's contact callbacks (64b);
                    // the trigger kinds go through the per-trigger contact set.
                    break;
                case TriggerKind.AnimEnds:
                    fired = PollAnimEnd(sheet, i, trigger);
                    break;
                case TriggerKind.AnimReaches:
                    fired = PollAnimReaches(sheet, i, trigger);
                    break;
                case TriggerKind.AnimHits:
                    fired = PollAnimHits(sheet, i, trigger);
                    break;
            case TriggerKind.Clicked:
                    fired = Input.GetKeyDown(KeyCode.Mouse0) && PickMatches(sheet, trigger.RequireName);
                    break;
                case TriggerKind.RightClicked:
                    fired = Input.GetKeyDown(KeyCode.Mouse1) && PickMatches(sheet, trigger.RequireName);
                    break;
                // `when <thing> is middle-clicked` (62b) — the third button, the same pick test.
                case TriggerKind.MiddleClicked:
                    fired = Input.GetKeyDown(KeyCode.Mouse2) && PickMatches(sheet, trigger.RequireName);
                    break;
                case TriggerKind.BindingsChanged:
                {
                    WatchState state = sheet.Watch[i];
                    fired = state.HasValue && state.LastValue != BindingsVersion;
                    state.LastValue = BindingsVersion;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.LevelComplete:
                {
                    WatchState state = sheet.Watch[i];
                    fired = state.HasValue && state.LastValue != levelCompletedVersion;
                    state.LastValue = levelCompletedVersion;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.AllEnemiesDead:
                {
                    string myType = sheet.Variables.GetLocal(sheet.Actor, "Type").AsText();
                    int alive = 0;
                    if (!string.IsNullOrEmpty(myType))
                    {
                        for (int s = 0; s < Sheets.Count; s++)
                        {
                            SheetInstance other = Sheets[s];
                            if (other == null || other == sheet || !Alive(other))
                                continue;
                            string t = other.Variables.GetLocal(other.Actor, "Type").AsText();
                            if (string.Equals(t, myType, StringComparison.OrdinalIgnoreCase))
                                alive++;
                        }
                    }
                    WatchState state = sheet.Watch[i];
                    bool wasDead = state.HasValue && state.LastValue > 0;
                    fired = !string.IsNullOrEmpty(myType) && alive == 0 && !wasDead;
                    state.LastValue = alive == 0 ? 1 : 0;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.ThingDestroyed:
                    fired = PollThingDestroyed(sheet, i, trigger);
                    break;
                case TriggerKind.AllGone:
                    fired = PollAllGone(sheet, i, trigger);
                    break;
                case TriggerKind.PlayerJoins:
                {
                    PlayerState ps;
                    bool has = players.TryGetValue(trigger.PlayerId, out ps);
                    WatchState state = sheet.Watch[i];
                    fired = has && state.HasValue && state.LastValue != ps.JoinVersion;
                    if (has)
                        state.LastValue = ps.JoinVersion;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.PlayerDies:
                {
                    PlayerState ps;
                    bool has = players.TryGetValue(trigger.PlayerId, out ps);
                    WatchState state = sheet.Watch[i];
                    fired = has && state.HasValue && state.LastValue != ps.DeathVersion;
                    if (has)
                        state.LastValue = ps.DeathVersion;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.PlayerLeaves:
                {
                    PlayerState ps;
                    bool has = players.TryGetValue(trigger.PlayerId, out ps);
                    WatchState state = sheet.Watch[i];
                    fired = has && PlayerLeaveEdgeFires(state.HasValue, (int)state.LastValue, ps.LeaveVersion);
                    if (has)
                        state.LastValue = ps.LeaveVersion;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.PlayerKills:
                {
                    PlayerState ps;
                    bool has = players.TryGetValue(trigger.PlayerId, out ps);
                    WatchState state = sheet.Watch[i];
                    fired = has && state.HasValue && state.LastValue != ps.KillVersion;
                    if (has)
                        state.LastValue = ps.KillVersion;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.PlayerScoreChanges:
                {
                    PlayerState ps;
                    bool has = players.TryGetValue(trigger.PlayerId, out ps);
                    WatchState state = sheet.Watch[i];
                    fired = has && state.HasValue && state.LastValue != ps.Score;
                    if (has)
                        state.LastValue = ps.Score;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.NewHighScore:
                {
                    // `when new high score` (round 2 §10.3): the `BestScore` global rose since
                    // the last poll. The first poll only sets the baseline, as with
                    // PlayerScoreChanges above, so a standing record does not fire on load.
                    WatchState state = sheet.Watch[i];
                    double best = sheet.Variables.HasGlobal("BestScore")
                        ? sheet.Variables.GetGlobal("BestScore").AsNumber()
                        : double.MinValue;
                    fired = state.HasValue && best > state.LastValue;
                    state.LastValue = best;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.AllPlayersDead:
                {
                    WatchState state = sheet.Watch[i];
                    fired = state.HasValue && state.LastValue != allPlayersDeadVersion;
                    state.LastValue = allPlayersDeadVersion;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.PlayerPressed:
                    fired = EventRuntime.PlayerActionDown(PlayerOfTrigger(sheet, trigger), trigger.RequireName);
                    break;
                case TriggerKind.PlayerHeld:
                    fired = EventRuntime.PlayerActionHeld(PlayerOfTrigger(sheet, trigger), trigger.RequireName);
                    break;
                case TriggerKind.DoubleClicked:
                {
                    if (Input.GetKeyDown(KeyCode.Mouse0) && PickMatches(sheet, trigger.RequireName))
                    {
                        float now = Misty.Time.time;
                        WatchState state = sheet.Watch[i];
                        bool isDouble = state.HasValue && (now - state.LastValue) <= 0.3;
                        state.LastValue = now;
                        state.HasValue = true;
                        fired = isDouble;
                    }
                    break;
                }
                case TriggerKind.GroundClicked:
                    fired = Input.GetKeyDown(KeyCode.Mouse0) && PickActor() != null;
                    break;
                // `when wheel scrolls up/down` (62b): the same delta the free camera zooms with,
                // polled so a notch fires once. A wheel at rest reads 0, so nothing fires.
                case TriggerKind.WheelScrollUp:
                    fired = Input.mouseScrollDelta.y > 0.0001f;
                    break;
                case TriggerKind.WheelScrollDown:
                    fired = Input.mouseScrollDelta.y < -0.0001f;
                    break;
                // `when mouse moves` (input / session extras): fires on each tick the pointer
                // moved, from the same Input.mouseDelta the mouse delta values read.
                case TriggerKind.MouseMoved:
                {
                    Vector2 pointerDelta = Input.mouseDelta;
                    fired = MouseInput.Moved(MouseInput.DeltaX(pointerDelta.x), MouseInput.DeltaY(pointerDelta.y));
                    break;
                }
                // `when game pauses` / `when game resumes` (input / session extras): polled on
                // the runtime's TimeScale, the value `set time scale` writes.
                case TriggerKind.GamePauses:
                case TriggerKind.GameResumes:
                {
                    WatchState state = sheet.Watch[i];
                    double scale = TimeScale;
                    fired = GamePauseEdgeFires(trigger.Kind, state.HasValue, state.LastValue, scale);
                    state.LastValue = scale;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.Hovered:
                {
                    bool hover = PickMatches(sheet, trigger.RequireName);
                    WatchState state = sheet.Watch[i];
                    fired = hover && !(state.HasValue && state.LastValue > 0);
                    state.LastValue = hover ? 1 : 0;
                    state.HasValue = true;
                    break;
                }
            }
            if (fired && ExtraConditionsPass(trigger, context))
                RunEvent(sheet, i, firedOther != null ? new PushSignal { Kind = trigger.Kind, Other = firedOther } : null);
        }
    }

    /// <summary>Polls `when me overlaps any &lt;tag&gt;` / `when me stops overlapping any &lt;tag&gt;`
    /// (optimization 1): the actors carrying the tag within the 3-D reach are the contact set,
    /// and the edge rule lives in <see cref="UpdateOverlapTag"/>: the enter edge fires on the
    /// first member and the exit edge only when the last leaves, with the actor that entered or
    /// left last as `other`.</summary>
    private bool PollOverlapTag(SheetInstance sheet, int index, TriggerDescriptor trigger, object subject, out object firedOther)
    {
        firedOther = null;
        WatchState state = sheet.Watch[index];
        HashSet<object> set = sheet.ContactSets != null && index < sheet.ContactSets.Length
            ? sheet.ContactSets[index]
            : null;
        if (set == null)
            return false;
        var inside = new List<object>();
        if (subject != null)
        {
            double reach = trigger.HasDistance ? trigger.Distance : OverlapDistance;
            IReadOnlyList<object> tagged = World.ActorsWithTag(trigger.RequireTag);
            for (int c = 0; c < tagged.Count; c++)
            {
                object candidate = tagged[c];
                if (candidate == null || ReferenceEquals(candidate, subject) || World.IsDescendantOf(candidate, subject))
                    continue;
                if (World.Distance(subject, candidate) <= reach)
                    inside.Add(candidate);
            }
        }
        OverlapContactEdge edge = UpdateOverlapTag(trigger.Kind, inside, set, ref state.LastOther);
        state.LastValue = set.Count > 0 ? 1 : 0;
        state.HasValue = true;
        if (edge.Kind == null)
            return false;
        firedOther = edge.Other;
        return true;
    }

    private bool IsTouch(object subject, object target, TriggerDescriptor trigger)
    {
        return trigger.HasDistance
            ? World.Distance2D(subject, target) <= trigger.Distance
            : World.IsTouching(subject, target);
    }

    /// <summary>
    /// One touch test shared by `Touches` and `StopsTouching`: wall, tag, named target and
    /// physics-material forms.
    /// <paramref name="touched"/> is the actor in contact, or null for wall contact.
    /// </summary>
    private bool PollTouchContact(object subject, TriggerDescriptor trigger, EventContext context, out object touched)
    {
        touched = null;
        if (subject == null)
            return false;
        if (trigger.RequireWall)
        {
            // The same four side probes, but measured from this body's own surface rather than
            // the humanoid capsule, so a bullet bounces where it visually touches the wall.
            double headingX, headingZ;
            double margin = trigger.HasDistance ? trigger.Distance : WallContactMargin;
            return World.IsTouchingWallWithin(subject, margin, out headingX, out headingZ);
        }
        if (!string.IsNullOrEmpty(trigger.RequireTag))
        {
            // My own body parts carry the tag too when a prefab tags its children, and touching
            // yourself is not a hit.
            return ActorRefs.TryTagContact(World, trigger.RequireTag, subject,
                candidate => IsTouch(subject, candidate, trigger), out touched);
        }
        // Named targets read `other`, `me`, `nearest`/`random` and tags like an action target.
        object target = context != null
            ? ResolveThing(context, trigger.RequireName)
            : World.FindActor(trigger.RequireName);
        if (target != null && IsTouch(subject, target, trigger))
        {
            touched = target;
            return true;
        }
        // `when me touches <material>`: the same trigger also matches a collider whose physics
        // material carries that name (Misty 0.5.4), even when no actor is named it. The scan
        // lives in ActorRefs so `me is touching <material>` uses the same rule.
        if (!string.IsNullOrEmpty(trigger.RequireMaterial))
        {
            double radius = (trigger.HasDistance ? trigger.Distance : 0.5) + 2.0;
            return ActorRefs.TryMaterialContact(World, subject, trigger.RequireMaterial, radius,
                candidate => IsTouch(subject, candidate, trigger), out touched);
        }
        return false;
    }

    /// <summary>The actor an exit edge reports as `other`: the named target if it is still in
    /// the scene, else the actor remembered from the last contact, when still valid.</summary>
    private object ExitOther(TriggerDescriptor trigger, object previous)
    {
        return ActorRefs.ExitTarget(World, trigger.RequireWall, trigger.RequireTag,
            trigger.RequireName, previous);
    }

    /// <summary>An exit edge fires only when the state was true on the last poll and is false now;
    /// the first poll records the baseline and never fires. Kept here so the harness can test the
    /// rule.</summary>
    public static bool ExitEdgeFires(bool wasInside, bool insideNow)
    {
        return wasInside && !insideNow;
    }

    private static bool PickMatches(SheetInstance sheet, string name)
    {
        GameObject hit = PickActor();
        if (hit == null)
            return false;
        if (string.Equals(name, "me", System.StringComparison.OrdinalIgnoreCase) ||
            string.Equals(name, "my", System.StringComparison.OrdinalIgnoreCase))
        {
            Transform t = hit.transform;
            while (t != null)
            {
                if (sheet.Actor != null && t.gameObject == sheet.Actor)
                    return true;
                t = t.parent;
            }
            return false;
        }
        Transform cur = hit.transform;
        while (cur != null)
        {
            if (string.Equals(cur.name, name, System.StringComparison.OrdinalIgnoreCase))
                return true;
            cur = cur.parent;
        }
        return false;
    }

    private static GameObject PickActor()
    {
        Camera cam = MistyWorld.PointerCamera != null ? MistyWorld.PointerCamera() : Camera.main;
        if (cam == null)
            return null;
        Ray ray = cam.ScreenPointToRay(Input.mousePosition);
        RaycastHit hit;
        if (Physics.Raycast(ray.origin, ray.direction, out hit, 1000f))
            return hit.collider.gameObject;
        return null;
    }

    /// <summary>
    /// The live reach of a trigger's `by …` qualifier: a literal stored at parse time, or the
    /// variable named by `by my X` / `by X` read on every poll, the same rule conditions use.
    /// </summary>
    private double TriggerDistance(TriggerDescriptor trigger, SheetInstance sheet)
    {
        if (!string.IsNullOrEmpty(trigger.DistanceOwner))
            return DistanceValue.Resolve(trigger.DistanceOwner, trigger.DistanceName,
                sheet != null ? sheet.Variables : Variables, sheet != null ? sheet.Actor : null);
        return trigger.Distance;
    }

    private static object ResolveTriggerSubject(TriggerDescriptor trigger, EventContext context)
    {
        return ActorRefs.ResolveSubject(context.Runtime != null ? context.Runtime.World : null,
            context.Me, context.Other, trigger.Subject, null);
    }

    private static string PickRandom(string csv)
    {
        if (string.IsNullOrEmpty(csv))
            return "";
        string[] parts = csv.Split(',');
        int index = (int)(Rng.NextDouble() * parts.Length);
        if (index >= parts.Length)
            index = parts.Length - 1;
        return parts[index].Trim();
    }

    /// <summary>How near counts as arrived, in metres — Flax's <c>ArrivalSlack</c> (50 cm).</summary>
    private const double ArrivalSlack = 0.5;

    /// <summary>
    /// `when me arrives at &lt;thing&gt;` / `… at there`: the entering edge of arriving at the thing
    /// walked to, re-armed after leaving it (Flax's <c>PollArrival</c>). Arrival is standing within
    /// <see cref="ArrivalSlack"/> **or** the NavMeshAgent finishing the walk it was given — a
    /// waypoint's collider parks the body short of its pivot, and raw distance alone would leave
    /// that patrol waiting forever. `there` reads the point the last `goto there` walked to, since
    /// a clicked spot is not an actor to measure against. The matched actor rides along as `other`.
    /// </summary>
    private bool PollArrival(SheetInstance sheet, int index, TriggerDescriptor trigger, out object other)
    {
        other = null;
        if (sheet == null || sheet.Actor == null || string.IsNullOrEmpty(trigger.RequireName))
            return false;
        // A walk only counts once the agent has really had a path for it. An agent with no path
        // also has no distance left, so without this the trigger fired on the very tick the `goto`
        // was issued — before the body had moved, or when the mesh refused the destination.
        if (sheet.WalkUsesAgent && !sheet.WalkStarted && AgentHasPath(sheet.Actor))
            sheet.WalkStarted = true;
        if (string.Equals(trigger.RequireName, "there", StringComparison.OrdinalIgnoreCase))
        {
            if (!sheet.ArrivalPointSet || sheet.ArrivedAtPoint)
                return false;
            Vector3 at = sheet.Actor.transform.position;
            Vector3 point = sheet.ArrivalPoint;
            double dx = at.x - point.x;
            double dz = at.z - point.z;
            // A collider can park the body short of the clicked point too, so the agent finishing
            // the walk it was given counts the same as standing within the slack.
            bool reached = Math.Sqrt(dx * dx + dz * dz) <= ArrivalSlack ||
                           (sheet.WalkUsesAgent && sheet.WalkStarted && AgentFinishedWalk(sheet.Actor));
            if (!reached)
                return false;
            sheet.ArrivedAtPoint = true;
            sheet.WalkUsesAgent = false;
            sheet.WalkStarted = false;
            return true;
        }
        HashSet<object> contacts = ArrivalContactsOf(sheet, index);
        var arriving = new List<object>();
        // The actor this sheet actually walked to comes first: a bare waypoint carries no
        // MonoBehaviour, so `World.Actors()` cannot list it, and the walk knows where it went.
        // Standing within the slack is an arrival, and so is the agent finishing the walk it was
        // given — a waypoint with a collider stops the body short of its pivot, which raw distance
        // alone would never accept and the patrol would stall.
        if (sheet.WalkTarget != null && ArrivalMatches(trigger.RequireName, sheet.WalkTarget) &&
            (World.Distance2D(sheet.Actor, sheet.WalkTarget) <= ArrivalSlack ||
             (sheet.WalkUsesAgent && sheet.WalkStarted && AgentFinishedWalk(sheet.Actor))))
            arriving.Add(sheet.WalkTarget);
        foreach (object candidate in World.Actors())
        {
            if (candidate == null || ReferenceEquals(candidate, sheet.Actor))
                continue;
            if (!ArrivalMatches(trigger.RequireName, candidate))
                continue;
            if (World.Distance2D(sheet.Actor, candidate) <= ArrivalSlack)
                arriving.Add(candidate);
        }
        contacts.RemoveWhere(known => !arriving.Contains(known));
        for (int i = 0; i < arriving.Count; i++)
        {
            if (contacts.Contains(arriving[i]))
                continue; // already arrived and still there — no refire
            contacts.Add(arriving[i]);
            other = arriving[i];
            // The walk's own arrival is spent once reported; the contact set re-arms by distance.
            if (ReferenceEquals(arriving[i], sheet.WalkTarget))
            {
                sheet.WalkUsesAgent = false;
                sheet.WalkStarted = false;
            }
            return true;
        }
        return false;
    }

    private static HashSet<object> ArrivalContactsOf(SheetInstance sheet, int index)
    {
        int count = sheet.Triggers.Count;
        if (sheet.ArrivalContacts == null || sheet.ArrivalContacts.Length < count)
            sheet.ArrivalContacts = new HashSet<object>[count];
        if (sheet.ArrivalContacts[index] == null)
            sheet.ArrivalContacts[index] = new HashSet<object>();
        return sheet.ArrivalContacts[index];
    }

    /// <summary>
    /// True once the actor's NavMeshAgent has finished the walk it was given: the path has
    /// resolved and nothing is left to travel beyond the agent's own stopping distance. This is
    /// what lets `when me arrives at &lt;thing&gt;` fire when a collider (or a `by &lt;n&gt;`
    /// stand-off) parked the body short of the waypoint's pivot, where raw distance never would.
    /// </summary>
    private static bool AgentHasPath(GameObject actor)
    {
        NavMeshAgent agent = actor != null ? actor.GetComponent<NavMeshAgent>() : null;
        return agent != null && agent.hasPath;
    }

    private static bool AgentFinishedWalk(GameObject actor)
    {
        NavMeshAgent agent = actor != null ? actor.GetComponent<NavMeshAgent>() : null;
        if (agent == null)
            return false;
        // A route the mesh refutes never walked anywhere, so it is `when path blocked`, not arrival.
        if (agent.pathStatus == NavMeshPathStatus.PathInvalid)
            return false;
        if (agent.pathPending)
            return false;
        if (!agent.hasPath)
            return true;
        return agent.remainingDistance <= Math.Max(agent.stoppingDistance, 0.05f);
    }

    /// <summary>The names `when me arrives at …` matches: the actor's own name, or any actor
    /// tagged Player for `nearest player` / `player` (Flax's <c>NameMatches</c>).</summary>
    private bool ArrivalMatches(string name, object candidate)
    {
        if (string.Equals(name, "nearest player", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(name, "player", StringComparison.OrdinalIgnoreCase))
            return World.HasTag(candidate, "Player");
        return string.Equals(name, World.NameOf(candidate), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Drops the arrival contact for a target the body already stands on, so a new `goto` to the
    /// same waypoint fires `when me arrives at …` again (Flax's <c>ClearArrivalContact</c>).
    /// </summary>
    private static void ClearArrivalContact(SheetInstance sheet, GameObject target)
    {
        if (sheet == null || target == null || sheet.Actor == null || sheet.ArrivalContacts == null)
            return;
        Vector3 a = sheet.Actor.transform.position;
        Vector3 b = target.transform.position;
        double dx = a.x - b.x;
        double dz = a.z - b.z;
        if (Math.Sqrt(dx * dx + dz * dz) > ArrivalSlack)
            return;
        for (int i = 0; i < sheet.ArrivalContacts.Length; i++)
            sheet.ArrivalContacts[i]?.Remove(target);
    }

    /// <summary>
    /// `when resources change` (13.7b): one comparison per tick over the signature of every
    /// declared resource, so a tick in which two of them moved fires the event once. The first
    /// tick only records the baseline, exactly as Flax's <c>TickResourceChanges</c> does — loading
    /// a scene with a stockpile already set is not a change.
    /// </summary>
    private bool PollResourceChanges(SheetInstance sheet, int index)
    {
        string signature = ResourceManager.Snapshot(sheet.Variables);
        WatchState state = sheet.Watch[index];
        bool fired = state.HasValue && !string.Equals(state.LastText, signature, StringComparison.Ordinal);
        state.LastText = signature;
        state.HasValue = true;
        return fired;
    }

    /// <summary>`when state is <name> for <s> seconds` (GTA2 gameplay trigger upgrade): fires once
    /// when the sheet has stayed in the named state for at least <c>Seconds</c>. A state re-entry
    /// (`set state` moves <see cref="SheetInstance.StateSince"/>) re-arms it, and leaving the state
    /// re-arms it too.
    /// </summary>
    private bool PollStateIsFor(SheetInstance sheet, int index, TriggerDescriptor trigger)
    {
        WatchState state = sheet.Watch[index];
        bool inState = string.Equals(sheet.CurrentState ?? "", trigger.RequireName ?? "",
            StringComparison.OrdinalIgnoreCase);
        if (!inState)
        {
            state.HasValue = false;
            return false;
        }
        if (state.LastValue != sheet.StateSince)
        {
            state.LastValue = sheet.StateSince;
            state.HasValue = false;
        }
        double elapsed = sheet.StateSince < 0 || Time < sheet.StateSince ? 0 : Time - sheet.StateSince;
        if (!StateDwellFires(sheet.CurrentState, trigger.RequireName, elapsed, trigger.Seconds, state.HasValue))
            return false;
        state.HasValue = true;
        return true;
    }

    /// <summary>The dwell rule `when state is <name> for <s> seconds` follows: the current state
    /// must match (ignoring case), the time in it must reach the duration, and the event must not
    /// have fired yet on this entry. Kept here so the harness can test the rule.</summary>
    public static bool StateDwellFires(string currentState, string wantedState, double elapsed,
        double seconds, bool firedThisVisit)
    {
        return !firedThisVisit &&
               string.Equals(currentState ?? "", wantedState ?? "", StringComparison.OrdinalIgnoreCase) &&
               elapsed >= seconds;
    }

    /// <summary>`when me stays near <thing> [by <dist>] for <s> seconds` and the away variant
    /// (GTA2 gameplay trigger upgrade, dwell): polled like `is near`, with the shared dwell rule.
    /// The away variant holds while the distance is past the reach.</summary>
    private bool PollNearDwell(SheetInstance sheet, int index, TriggerDescriptor trigger, EventContext context)
    {
        object subject = ResolveTriggerSubject(trigger, context);
        object target = World.FindActor(trigger.RequireName);
        double dist = trigger.HasDistance ? TriggerDistance(trigger, sheet) : 2.0;
        bool near = World.Distance2D(subject, target) <= dist;
        bool holds = trigger.Kind == TriggerKind.StaysNear ? near : !near;
        WatchState state = sheet.Watch[index];
        bool fired = DwellFires(holds, Time, trigger.Seconds, state.Since, state.HasValue,
            out double since, out bool firedThisVisit);
        state.Since = since;
        state.HasValue = firedThisVisit;
        return fired;
    }

    /// <summary>`when <condition> [stays true] for <s> seconds` (GTA2 gameplay trigger upgrade,
    /// dwell): evaluates the condition every poll and fires once when it has held without a
    /// break for at least <c>Seconds</c>.</summary>
    private bool PollConditionDwell(SheetInstance sheet, int index, TriggerDescriptor trigger, EventContext context)
    {
        bool holds = trigger.DwellCondition != null && Conditions.Evaluate(trigger.DwellCondition, context);
        WatchState state = sheet.Watch[index];
        bool fired = DwellFires(holds, Time, trigger.Seconds, state.Since, state.HasValue,
            out double since, out bool firedThisVisit);
        state.Since = since;
        state.HasValue = firedThisVisit;
        return fired;
    }

    /// <summary>The dwell rule every dwell trigger follows: while the condition holds, the clock
    /// starts at the first poll it holds and fires once when the time reaches <paramref name="seconds"/>;
    /// the trigger fires once per hold, and it re-arms when the condition turns false. Kept here
    /// so the harness can test the rule.</summary>
    public static bool DwellFires(bool holds, double now, double seconds, double since,
        bool firedThisVisit, out double newSince, out bool newFired)
    {
        if (!holds)
        {
            newSince = -1;
            newFired = false;
            return false;
        }
        if (since < 0)
            since = now;
        newSince = since;
        double elapsed = now - since;
        if (elapsed < 0)
            elapsed = 0;
        newFired = firedThisVisit || elapsed >= seconds;
        return !firedThisVisit && elapsed >= seconds;
    }

    /// <summary>`when objective "<id>" is staged` (GTA2 gameplay trigger upgrade, objective
    /// sugar): polled rising edge of a staged objective — the same `Objective_<id>_State` /
    /// `_Text` globals `set objective` writes. The first tick only records the baseline, so an
    /// objective already staged (or restored by a load) does not fire.</summary>
    private bool PollObjectiveStaged(SheetInstance sheet, int index, TriggerDescriptor trigger)
    {
        bool staged = Quests.Exists(sheet.Variables, trigger.RequireName);
        WatchState state = sheet.Watch[index];
        bool fired = ObjectiveStagedEdgeFires(state.HasValue, state.LastValue > 0, staged);
        state.LastValue = staged ? 1 : 0;
        state.HasValue = true;
        return fired;
    }

    /// <summary>The edge `when objective "<id>" is staged` follows: fires when the objective
    /// became staged since the last poll, and re-arms if it disappears and is staged again. Kept
    /// here so the harness can test the rule.</summary>
    public static bool ObjectiveStagedEdgeFires(bool hadValue, bool wasStaged, bool stagedNow)
    {
        return hadValue && stagedNow && !wasStaged;
    }

    /// <summary>`when team "<name>" scores` (GTA2 gameplay trigger upgrade, team / faction
    /// relations): polled rising edge of the `Team_<id>_Score` global. The first tick only records
    /// the baseline, so a loaded score does not fire.</summary>
    private bool PollTeamScores(SheetInstance sheet, int index, TriggerDescriptor trigger)
    {
        double score = Teams.ScoreOf(sheet.Variables, trigger.RequireName);
        WatchState state = sheet.Watch[index];
        bool fired = TeamScoreEdgeFires(state.HasValue, state.LastValue, score);
        state.LastValue = score;
        state.HasValue = true;
        return fired;
    }

    /// <summary>The edge `when team "<name>" scores` follows: fires when the team's score is
    /// higher than at the last poll. Kept here so the harness can test the rule.</summary>
    public static bool TeamScoreEdgeFires(bool hadValue, double last, double now)
    {
        return Teams.ScoreRoseEdge(hadValue, last, now);
    }

    /// <summary>The edge `when player "&lt;n&gt;" leaves` follows: fires when the slot's leave
    /// version moved since the last poll. The first poll only records the baseline. Kept here so
    /// the harness can test the rule.</summary>
    public static bool PlayerLeaveEdgeFires(bool hadValue, int lastVersion, int version)
    {
        return hadValue && lastVersion != version;
    }

    /// <summary>The edges `when game pauses` / `when game resumes` follow: pause fires when
    /// `set time scale` takes the runtime from above 0 to 0, resume when it takes it from 0 to
    /// above 0. A change like 1 to 0.5 is neither. The first poll only records the baseline.
    /// Kept here so the harness can test the rule.</summary>
    public static bool GamePauseEdgeFires(TriggerKind kind, bool hadValue, double last, double now)
    {
        if (!hadValue)
            return false;
        if (kind == TriggerKind.GamePauses)
            return last > 0 && now == 0;
        if (kind == TriggerKind.GameResumes)
            return last == 0 && now > 0;
        return false;
    }

    private bool PollWatch(SheetInstance sheet, int index, TriggerDescriptor trigger, EventContext context)
    {
        ValueBox current = context.Read(new VariableValue { Owner = trigger.WatchOwner, Name = trigger.WatchName });
        double value = current.AsNumber();
        WatchState state = sheet.Watch[index];
        bool fired;
        if (trigger.Kind == TriggerKind.RisesAbove || trigger.Kind == TriggerKind.FallsBelow ||
            trigger.Kind == TriggerKind.Crosses)
        {
            double bound = trigger.WatchTarget != null
                ? context.Evaluate(trigger.WatchTarget).AsNumber()
                : trigger.Threshold;
            fired = ThresholdEdgeFires(trigger.Kind, state.HasValue, state.LastValue, value, bound);
            state.LastValue = value;
            state.HasValue = true;
            return fired;
        }
        if (trigger.Kind == TriggerKind.VarBecomes || trigger.Kind == TriggerKind.VarBecomesNot)
        {
            fired = BecomesFires(trigger.Kind == TriggerKind.VarBecomesNot,
                state.HasValue, state.LastValue, value, trigger.Threshold);
        }
        else
        {
            fired = state.HasValue && value != state.LastValue;
        }
        state.LastValue = value;
        state.HasValue = true;
        return fired;
    }

    /// <summary>`when &lt;thing&gt; is destroyed` (64c, multiword names): the poll edge, kept here
    /// so the harness can test the rule. Fires once when an actor namesake that existed is gone;
    /// respawning re-arms it. Single-word names take the `BuildingDestroyed` push instead.</summary>
    public static bool DestroyedEdgeFires(bool existed, bool existsNow)
    {
        return existed && !existsNow;
    }

    private bool PollThingDestroyed(SheetInstance sheet, int index, TriggerDescriptor trigger)
    {
        bool exists = World.FindActor(trigger.RequireName) != null;
        WatchState state = sheet.Watch[index];
        bool fired = DestroyedEdgeFires(state.HasValue, exists);
        // Re-arm only by seeing the actor again, so one loss fires once.
        state.HasValue = exists;
        return fired;
    }

    /// <summary>`when all &lt;thing&gt; are gone` / `when no &lt;thing&gt; is left` (64c): kept here
    /// so the harness can test the rule. Fires once when the count reaches zero after having
    /// been above it — a scene that starts with none does not fire until some have existed.</summary>
    public static bool AllGoneEdgeFires(bool wasPresent, int count)
    {
        return wasPresent && count == 0;
    }

    private bool PollAllGone(SheetInstance sheet, int index, TriggerDescriptor trigger)
    {
        int count = 0;
        foreach (object actor in World.Actors())
        {
            string name = actor != null ? World.NameOf(actor) : null;
            if (ActorRefs.NameMatchesThing(name, trigger.RequireName))
                count++;
        }
        WatchState state = sheet.Watch[index];
        bool fired = AllGoneEdgeFires(state.HasValue, count);
        state.HasValue = count > 0;
        return fired;
    }

    /// <summary>
    /// The two `becomes` edges, kept in one place so the harness can test the rule. `becomes
    /// &lt;v&gt;` fires on the tick the value arrives at v — the first tick counts, so a flag that is
    /// already set when the scene loads still fires once, as Flax's poll does. `becomes not
    /// &lt;v&gt;` is the mirror: it fires on the tick the value leaves v, and a first tick that is
    /// already away from v only records the baseline.
    /// </summary>
    public static bool BecomesFires(bool not, bool hasValue, double last, double value, double target)
    {
        if (not)
            return hasValue && last == target && value != target;
        return value == target && (!hasValue || last != target);
    }

    /// <summary>
    /// Threshold-crossing edges (GTA2 gameplay trigger upgrade), kept in one place so the
    /// harness can test the rule. The first poll only records the baseline. `rises above` fires
    /// from at-or-below to above; `falls below` from at-or-above to below; `crosses` on either
    /// direction.
    /// </summary>
    public static bool ThresholdEdgeFires(TriggerKind kind, bool hasValue, double last, double value, double bound)
    {
        if (!hasValue)
            return false;
        switch (kind)
        {
            case TriggerKind.RisesAbove:
                return last <= bound && value > bound;
            case TriggerKind.FallsBelow:
                return last >= bound && value < bound;
            case TriggerKind.Crosses:
                return (last <= bound && value > bound) || (last >= bound && value < bound);
            default:
                return false;
        }
    }

    /// <summary>Keys seen down on the last poll, for <see cref="PollKeyEdges"/>'s own edge
    /// detection: Misty's native down-edge can span more than one poll (event-boundary
    /// timing), which enqueued a key trigger twice for one physical press — two random
    /// items from one Space tap. Tracking the transition here makes one press one event,
    /// whatever the native edge does.</summary>
    private readonly HashSet<string> keysDown = new HashSet<string>();

    public void PollKeyEdges()
    {
        var keys = new HashSet<string>();
        for (int s = 0; s < Sheets.Count; s++)
        {
            if (!Alive(Sheets[s]))
                continue;
            var triggers = Sheets[s].Triggers;
            for (int i = 0; i < triggers.Count; i++)
            {
                if (triggers[i].Kind == TriggerKind.KeyPressed || triggers[i].Kind == TriggerKind.KeyReleased)
                    keys.Add(triggers[i].Key);
            }
        }
        foreach (string key in keys)
        {
            KeyCode code;
            if (!KeyNames.TryNormalize(key, out code))
                continue;
            bool down = Input.GetKey(code);
            bool wasDown = keysDown.Contains(key);
            if (down && !wasDown)
                EnqueueKey(key, TriggerKind.KeyPressed);
            else if (!down && wasDown)
                EnqueueKey(key, TriggerKind.KeyReleased);
            if (down)
                keysDown.Add(key);
            else
                keysDown.Remove(key);
        }
        // A key whose last trigger sheet hid or died mid-hold must not stick in keysDown:
        // a later sheet binding the same key would otherwise miss its first press edge.
        keysDown.IntersectWith(keys);
    }

    private void EnqueueKey(string key, TriggerKind kind)
    {
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (!Alive(sheet))
                continue;
            var triggers = sheet.Triggers;
            for (int i = 0; i < triggers.Count; i++)
            {
                if (triggers[i].Kind == kind && string.Equals(triggers[i].Key, key, System.StringComparison.OrdinalIgnoreCase))
                {
                    sheet.PushQueue.Enqueue(new PushSignal { Kind = kind, Name = key });
                    break;
                }
            }
        }
    }
}
