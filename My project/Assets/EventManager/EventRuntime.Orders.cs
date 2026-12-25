using System;
using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// The RTS order verbs (13.7c-2): `attack-move to …`, `attack …`, `gather …`, `repair …`,
/// `stop`, `hold position`, `add order to queue` and `clear orders` — the port of Flax
/// <c>Bridge/FlaxActions/FlaxActions.Orders.cs</c>. The queue itself is
/// <see cref="OrderManager"/>; this half resolves a target, starts the order and turns it into
/// one walk, and completes the order when the body gets there.
///
/// One walk path (<see cref="BeginOrderMove"/>) so an order behaves like a `goto` the runtime
/// already knew: NavMeshAgent + baked mesh when the scene has one, the straight-line step when it
/// does not, and `when path blocked` is the sheet's business (Misty has no route answer to query,
/// so a walk the engine refuses walks straight, exactly as `goto` does).
/// </summary>
public partial class EventRuntime
{
    /// <summary>`attack-move to &lt;target|there&gt;` — walk toward the thing, ready to engage
    /// whatever is met on the way. The order completes on arrival.</summary>
    private void StartAttackMoveOrder(EventContext context, ActionSpec spec)
    {
        StartMovementOrder(context, spec, UnitOrderKind.AttackMove, "attack-move");
    }

    /// <summary>
    /// `attack &lt;target|there&gt;` — close to the edge of this unit's own attack range and stop
    /// there; a target already in range is not walked into. The order stays current so the
    /// sheet's own `me is in range of …` block decides when to swing.
    /// </summary>
    private void StartAttackOrder(EventContext context, ActionSpec spec)
    {
        GameObject me = context.Me;
        if (me == null)
        {
            WarnNoOrderBody("attack", "to close on a target");
            return;
        }
        if (!TryResolveOrderTarget(context, spec.Thing, out GameObject target, out string targetName,
                out bool isPosition, out Vector3 point))
            return;
        // A pair the matchup table forbids is refused here instead of walking the unit across the
        // map to swing at something it cannot reach (Flax `AirTargeting.Refusal`). Only `attack`
        // is gated this way; `attack-move` still travels and lets the sheet decide.
        string refusal = AirTargeting.Refusal(context, target);
        if (refusal != null)
        {
            if (warnedActions.Add("order-refusal:" + refusal))
                Debug.Log("EventRuntime: " + refusal);
            return;
        }
        UnitOrder order = NewOrder(UnitOrderKind.Attack, "attack", target, targetName, isPosition, point);
        BeginNewOrder(context, me, order);
        double range = OrderManager.StopDistanceFor(context);
        // Already inside the reach: no walk at all, but the order is still current and still
        // "handled", so the per-tick queue poll does not start one behind our back.
        if (range > 0 && target != null && World.Distance2D(me, target) <= range)
        {
            // The previous order's walk is halted as well as forgotten: the unit is already where
            // this order wants it, so nothing should carry it on toward a destination nobody asked
            // for any more.
            StopAgent(me, false);
            if (context.Sheet != null)
                context.Sheet.OrderHandled = order;
            return;
        }
        BeginOrderMove(context, order, OrderManager.MoveSpeedOf(context.Variables, me));
    }

    /// <summary>
    /// `gather &lt;node&gt;` — walk a worker to a resource node and stop beside it. The economy
    /// stays authored, so the word is the order and not the mining: on arrival the sheet's own
    /// line ticks the income. A target that never declared itself a node gets one warning.
    /// </summary>
    private void StartGatherOrder(EventContext context, ActionSpec spec)
    {
        StartMovementOrder(context, spec, UnitOrderKind.Gather, "gather", IsResourceNode,
            "\u201C{0}\u201D isn't tagged as a resource node \u2014 give it `set my NodeAmount to 1500` before gathering from it.");
    }

    /// <summary>
    /// `repair &lt;target&gt;` — walk to a damaged friendly and stop beside it, where the sheet's
    /// own `me is near …` block heals it. The repair itself stays authored, so an undamaged ally
    /// gets a warning but is still walked to.
    /// </summary>
    private void StartRepairOrder(EventContext context, ActionSpec spec)
    {
        StartMovementOrder(context, spec, UnitOrderKind.Repair, "repair", IsDamaged,
            "\u201C{0}\u201D isn't damaged \u2014 nothing to repair yet.");
    }

    /// <summary>The shared start of `attack-move`, `gather` and `repair`: target, order, walk.</summary>
    private void StartMovementOrder(EventContext context, ActionSpec spec, UnitOrderKind kind,
        string name, Func<GameObject, bool> check = null, string warning = null)
    {
        GameObject me = context.Me;
        if (me == null)
        {
            WarnNoOrderBody(name, "to move");
            return;
        }
        if (!TryResolveOrderTarget(context, spec.Thing, out GameObject target, out string targetName,
                out bool isPosition, out Vector3 point))
            return;
        if (check != null && target != null && !check(target) && warning != null &&
            warnedActions.Add(name + ":" + targetName))
            Debug.Log("EventRuntime: " + string.Format(warning, targetName));
        UnitOrder order = NewOrder(kind, name, target, targetName, isPosition, point);
        BeginNewOrder(context, me, order);
        BeginOrderMove(context, order, OrderManager.MoveSpeedOf(context.Variables, me));
    }

    /// <summary>
    /// A new order takes the body over: the wander and still modes end, and the walk the previous
    /// order owned is forgotten *before* the queue is replaced — otherwise the per-tick poll would
    /// still hold that walk's arrival, and could complete this order the moment the unit reached the
    /// previous destination. Forgetting it also clears `OrderHandled`, which is what makes the poll
    /// start this order's walk on the next tick.
    /// </summary>
    private void BeginNewOrder(EventContext context, GameObject me, UnitOrder order)
    {
        ClearWander(context.Sheet);
        ClearOrderWalk(context.Sheet);
        Orders.StartOrder(context.Variables, this, me, order);
    }

    /// <summary>
    /// `stop` — cancel the current and queued orders and leave the unit idle. It halts the walk
    /// first, because the order that owned it is about to disappear.
    /// </summary>
    private void StopOrderVerb(EventContext context)
    {
        GameObject me = context.Me;
        if (me == null)
        {
            WarnNoOrderBody("stop", "to stop");
            return;
        }
        StopAgent(me, false);
        ClearWander(context.Sheet);
        ClearOrderWalk(context.Sheet);
        Orders.Stop(context.Variables, me);
    }

    /// <summary>
    /// `hold position` — drop queued orders and freeze in place. This is the one order verb that
    /// parks the body instead of moving it, which is what `still` is for: the unit keeps its
    /// ground and keeps facing the nearest player.
    /// </summary>
    private void HoldPositionOrder(EventContext context)
    {
        GameObject me = context.Me;
        if (me == null)
        {
            WarnNoOrderBody("hold position", "to hold");
            return;
        }
        StopAgent(me, true);
        ClearWander(context.Sheet);
        ClearOrderWalk(context.Sheet);
        if (context.Sheet != null)
        {
            context.Sheet.Wander = null;
            context.Sheet.Still = true;
        }
        Orders.Hold(context.Variables, me);
    }

    /// <summary>`add order to queue` — append a copy of the current order behind it.</summary>
    private void AddOrderToQueueVerb(EventContext context)
    {
        GameObject me = context.Me;
        UnitOrder current = me != null ? Orders.CurrentOrderOf(me) : null;
        if (current == null)
        {
            if (warnedActions.Add("add-order-none"))
                Debug.Log("EventRuntime: `add order to queue` needs an active order to copy \u2014 issue a move or attack first.");
            return;
        }
        var copy = new UnitOrder
        {
            Kind = current.Kind,
            Name = current.Name,
            Target = current.Target,
            TargetName = current.TargetName,
            HasPositionTarget = current.HasPositionTarget,
        };
        // The copy keeps the point the original was given, so a queued repeat walks to the same
        // spot rather than to wherever the mouse is when it finally starts.
        if (current.HasPoint)
            copy.SetPoint(current.PointX, current.PointY, current.PointZ);
        Orders.AddOrder(context.Variables, this, me, copy);
    }

    /// <summary>`clear orders` — silently drop the current and queued orders.</summary>
    private void ClearOrdersVerb(EventContext context)
    {
        GameObject me = context.Me;
        if (me == null)
            return;
        StopAgent(me, false);
        ClearWander(context.Sheet);
        ClearOrderWalk(context.Sheet);
        Orders.Clear(context.Variables, me);
    }

    /// <summary>
    /// `set rally point to &lt;target|there&gt;` (13.7c-5) — where a production building's newly
    /// trained units walk. The target resolves exactly as an order's does (an actor name,
    /// `nearest …`, or `there`), and `there` captures the ground point at the moment the line runs,
    /// so a unit trained later walks to that spot instead of to wherever the mouse is then.
    ///
    /// Only the state is set here: the walking half — a trained unit taking the order — is 13.7d.
    /// The verb is not gated on `my Building` (Flax stored it on any actor), but a sheet that never
    /// declared the flag is told once that a rally point means nothing on it.
    /// </summary>
    private void SetRallyPointVerb(EventContext context, ActionSpec spec)
    {
        GameObject me = context.Me;
        if (me == null)
        {
            WarnNoOrderBody("set rally point", "to set one on");
            return;
        }
        GameObject target = null;
        string targetName = spec.Thing;
        bool isPosition = false;
        Vector3 point;
        if (IsThere(spec.Thing))
        {
            // `there` is the pointer's own ground point, and a pointer over nothing must not become
            // a rally at the world origin: Flax warned and refused, and a unit walking to (0,0,0)
            // nobody asked for is the kind of surprise a rally point exists to avoid.
            if (!TryTherePoint(World, out point))
            {
                if (warnedActions.Add("rally-there"))
                    Debug.Log("EventRuntime: `set rally point to there` needs ground under the pointer \u2014 nothing was there, so the rally point did not change.");
                return;
            }
            isPosition = true;
            targetName = "there";
        }
        else if (!TryResolveOrderTarget(context, spec.Thing, out target, out targetName,
                     out isPosition, out point))
            return;
        if (!IsBuildingActor(me) && warnedActions.Add("rally-notbuilding"))
            Debug.Log("EventRuntime: `set rally point` belongs on a building \u2014 \"" + me.name +
                      "\" never wrote `set my Building to 1`, so nothing will walk to it.");
        Orders.SetRallyPoint(me, target, isPosition ? "there" : targetName,
            isPosition, point.x, point.y, point.z, context.Sheet != null ? context.Sheet.Variables : null);
    }

    /// <summary>Whether a written thing is the pointer's own spot (`there`).</summary>
    private static bool IsThere(string thing)
    {
        return string.Equals(thing, "there", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// <summary>
    /// After a spawn, send the new unit to its spawn point's rally point — Flax's `ApplyRally`
    /// (`Bridge/FlaxActions/FlaxActions.Prefabs.cs:10`, called from `FlaxActions.Spawn.cs:163`),
    /// which is how a trained unit leaves the barracks walking. Silent when the spot has no rally,
    /// so the thousands of bullet spawns cost one dictionary miss. The order is started on the
    /// clone's own queue and walked through the same `BeginOrderMove` every other order uses.
    /// </summary>
    private void ApplySpawnRally(EventContext context, GameObject spawnAt, GameObject clone)
    {
        if (spawnAt == null || clone == null)
            return;
        UnitOrder order = Orders.RallyOrderOf(spawnAt);
        if (order == null)
            return;
        SheetInstance cloneSheet = SheetFor(clone);
        EventVariables variables = cloneSheet != null
            ? cloneSheet.Variables
            : context != null && context.Sheet != null ? context.Sheet.Variables : null;
        Orders.StartOrder(variables, this, clone, order);
        var orderContext = new EventContext
        {
            Me = clone,
            Runtime = this,
            Sheet = cloneSheet != null ? cloneSheet : context != null ? context.Sheet : null,
            Other = order.Target,
        };
        BeginOrderMove(orderContext, order, OrderManager.MoveSpeedOf(variables, clone));
    }

    /// The ground point under the pointer, or false when the pointer is over nothing. The rally verb
    /// refuses that case instead of storing an origin nobody chose, which is what
    /// <see cref="IEventWorld.GroundPoint"/> cannot say on its own.
    /// </summary>
    public static bool TryTherePoint(IEventWorld world, out Vector3 point)
    {
        point = Vector3.zero;
        return world != null && world.TryGroundPoint(out point);
    }

    /// <summary>One order object, with the clicked point captured when it was written.</summary>
    private static UnitOrder NewOrder(UnitOrderKind kind, string name, GameObject target, string targetName,
        bool isPosition, Vector3 point)
    {
        var order = new UnitOrder
        {
            Kind = kind,
            Name = name,
            Target = target,
            TargetName = targetName,
            HasPositionTarget = isPosition,
        };
        if (isPosition)
            order.SetPoint(point.x, point.y, point.z);
        return order;
    }

    /// <summary>
    /// An order's target: an actor by name (including `nearest`/`random`), or `there` for the
    /// ground under the pointer. Flax kept the last clicked position and warned when there was
    /// none; Misty's world answers <see cref="IEventWorld.GroundPoint"/> live, so `there` is the
    /// point under the pointer when the order runs.
    /// </summary>
    private bool TryResolveOrderTarget(EventContext context, string thing, out GameObject target,
        out string targetName, out bool isPosition, out Vector3 point)
    {
        target = null;
        targetName = thing != null ? thing : "";
        isPosition = false;
        point = Vector3.zero;
        if (string.IsNullOrEmpty(thing))
        {
            if (warnedActions.Add("order-notarget"))
                Debug.Log("EventRuntime: an order needs a target, like `attack-move to Enemy`.");
            return false;
        }
        if (string.Equals(thing, "there", StringComparison.OrdinalIgnoreCase))
        {
            isPosition = true;
            point = World.GroundPoint();
            return true;
        }
        target = ResolveThing(context, thing);
        if (target == null)
        {
            if (warnedActions.Add("order-target:" + thing))
                Debug.Log("EventRuntime: I couldn't find \"" + thing + "\" to order.");
            return false;
        }
        return true;
    }

    private void WarnNoOrderBody(string verb, string tail)
    {
        if (warnedActions.Add("order-nobody:" + verb))
            Debug.Log("EventRuntime: `" + verb + "` needs to run on a unit's sheet \u2014 a shared sheet has no body " + tail + ".");
    }

    /// <summary>`my NodeAmount` / `my ResourceNode` on the target's own sheet, through the one rule
    /// the right click also uses (<see cref="RightClickOrders.IsResourceNode"/>).</summary>
    private bool IsResourceNode(GameObject node)
    {
        SheetInstance sheet = SheetForActor(node);
        return sheet != null && RightClickOrders.IsResourceNode(sheet.Variables, node);
    }

    /// <summary>Whether the target's sheet says it has lost health (`Health` below `MaxHealth`),
    /// through <see cref="RightClickOrders.IsDamaged"/> so `repair` and the right click agree.</summary>
    private bool IsDamaged(GameObject target)
    {
        SheetInstance sheet = SheetForActor(target);
        return sheet != null && RightClickOrders.IsDamaged(sheet.Variables, target);
    }

    /// <summary>The reach an order walks to: an attack stops at the unit's range, a gather or a
    /// repair at the interaction reach, a plain move walks onto the point.</summary>
    private static double OrderStopDistance(EventContext context, UnitOrder order)
    {
        switch (order.Kind)
        {
            case UnitOrderKind.Attack:
                return OrderManager.StopDistanceFor(context);
            case UnitOrderKind.Gather:
            case UnitOrderKind.Repair:
                return OrderManager.DefaultInteractionRange;
            default:
                return 0;
        }
    }

    /// <summary>
    /// One walk for an order. An actor target is walked onto, or stopped one reach short of it
    /// when <see cref="OrderStopDistance"/> asks for that; a position target uses the point the
    /// order captured. The walk is remembered on the sheet so the per-tick poll can complete the
    /// order on arrival.
    /// </summary>
    private void BeginOrderMove(EventContext context, UnitOrder order, double speed)
    {
        GameObject me = context.Me;
        if (me == null || order == null)
            return;
        SheetInstance sheet = context.Sheet;
        // Whatever walk this body was on belonged to an order that is no longer current (or to the
        // order the poll just promoted past), so its arrival edge must not survive this one.
        ClearOrderWalk(sheet);
        double stopDistance = OrderStopDistance(context, order);
        GameObject targetActor = order.Target as GameObject;
        Vector3 destination;
        bool walksToActor = false;
        if (targetActor != null)
        {
            Vector3 theirs = targetActor.transform.position;
            destination = theirs;
            if (stopDistance > 0)
            {
                Vector3 mine = me.transform.position;
                OrderManager.ApproachPoint(mine.x, mine.z, theirs.x, theirs.z, stopDistance,
                    out double stopX, out double stopZ);
                destination = new Vector3((float)stopX, theirs.y, (float)stopZ);
            }
            else
                walksToActor = true;
        }
        else if (order.HasPositionTarget)
        {
            destination = order.HasPoint
                ? new Vector3((float)order.PointX, (float)order.PointY, (float)order.PointZ)
                : World.GroundPoint();
            // A group's ground order spreads over formation slots so the units don't stack on one
            // point (13.7c-4). Actor targets keep converging on the actor.
            destination = FormationSlot(sheet, me, destination);
        }
        else
            return;

        if (speed <= 0)
            speed = OrderManager.DefaultMoveSpeed;

        // A flyer ignores the NavMesh and the terrain map (Flax's flyer branch, 13.7c-4's second
        // seam now that 27c-4 exists): it is given one waypoint at its own ground level — the
        // altitude tick holds it up — and it never raises `when path blocked`, because it has no
        // route to lose. An air chase climbs to the target's altitude first.
        EventVariables moverVariables = sheet != null ? sheet.Variables : context.Variables;
        bool flying = AirPath.IsFlying(moverVariables, me);
        if (flying)
        {
            if (targetActor != null)
                ChaseAltitude(sheet, me, targetActor);
            destination = new Vector3(destination.x, me.transform.position.y, destination.z);
        }

        // Terrain gate at order time (22b): a ground unit is not sent onto ground its own type
        // cannot cross. Flax checked every step because it steered the body; this engine gives the
        // walk to a NavMesh agent, so the order start and `StepOrderWalk` are the two places a
        // refusal can happen. One warning and one `when path blocked` per actor, not one per tick.
        if (!flying && terrainMap != null &&
            !IsGroundPassable(moverVariables, me, destination))
        {
            if (warnedActions.Add("order-terrain:" + me.name))
            {
                Debug.Log("EventRuntime: \"" + me.name + "\" is a " +
                          UnitTypes.TypeOf(moverVariables, me) + " unit and that spot is " +
                          UnitTypes.GroundName(Terrain.KindAt(destination.x, destination.z)) +
                          ", so the order could not be walked.");
                Orders.ReportPathBlocked(this, me);
            }
            return;
        }

        ClearWander(sheet);
        StopAgent(me, false);
        // A flyer's walk is the straight-line step the tick already knows how to take, so the
        // engine is never asked for a route it would have to walk around something.
        bool walked = !flying && World.SetDestination(me, destination, speed, stopDistance);
        if (sheet != null)
        {
            sheet.OrderHandled = order;
            sheet.WalkOrder = order;
            sheet.WalkCompletesOrder = true;
            sheet.WalkUsesAgent = walked;
            sheet.WalkStarted = false;
            if (walksToActor)
            {
                sheet.WalkTarget = targetActor;
                sheet.ArrivalPointSet = false;
                ClearArrivalContact(sheet, targetActor);
            }
            else
            {
                sheet.WalkTarget = null;
                sheet.ArrivalPoint = destination;
                sheet.ArrivalPointSet = true;
                sheet.ArrivedAtPoint = false;
            }
        }
        if (!walked && !flying && warnedActions.Add("goto-noagent"))
            Debug.Log("EventRuntime: an order needs a NavMeshAgent + baked nav mesh on \"" + me.name +
                      "\" \u2014 falling back to a straight-line walk");
    }

    /// <summary>
    /// A selected unit's own slot around a group destination (13.7c-4). A unit that is alone, not
    /// selected, or one whose shape/spacing rounds to nothing keeps the point unchanged, so a
    /// single-unit command behaves exactly as it did.
    /// </summary>
    private Vector3 FormationSlot(SheetInstance sheet, GameObject me, Vector3 destination)
    {
        IReadOnlyList<object> selected = Selection.Selected;
        int count = selected != null ? selected.Count : 0;
        if (count <= 1)
            return destination;
        int index = -1;
        for (int i = 0; i < count; i++)
        {
            if (ReferenceEquals(selected[i], me))
            {
                index = i;
                break;
            }
        }
        if (index < 0)
            return destination;
        Vector3 at = me.transform.position;
        EventVariables variables = sheet != null ? sheet.Variables : null;
        Formations.Slot(Formations.KindFrom(variables, me), index, count,
            Formations.SpacingFrom(variables, me),
            destination.x - at.x, destination.z - at.z,
            out double offsetX, out double offsetZ);
        if (offsetX == 0 && offsetZ == 0)
            return destination;
        return new Vector3(destination.x + (float)offsetX, destination.y,
            destination.z + (float)offsetZ);
    }

    /// <summary>
    /// The right click (13.7c-4): what the cursor is over decides one default order for the whole
    /// selection, and each selected actor takes its own copy of it — so a drag-selected group all
    /// moves (spread over formation slots), all attacks, or a building sets its rally point. Shift
    /// appends to each queue instead of replacing it, and a click the table answers with no order
    /// leaves the selection alone.
    ///
    /// Two branches of Flax's classifier are left out with a comment rather than ported as stubs:
    /// fog's <c>HiddenFromPlayer</c> is 13.7e, and the flyer half of <c>Resolve</c> (a lifted
    /// building taking the unit rules) is 27c-4. Until those land nothing is hidden and no building
    /// is airborne, which is what the two constants below say.
    /// </summary>
    public int IssueDefaultOrder(GameObject target, bool hasPoint, Vector3 point, bool append)
    {
        IReadOnlyList<object> picked = Selection.Selected;
        if (picked == null || picked.Count == 0)
            return 0;
        var selected = new List<object>(picked);
        SheetInstance targetSheet = target != null ? SheetForActor(target) : null;
        string targetName = target != null ? World.NameOf(target) : "there";
        int issued = 0;
        // One warning for the whole click, not one per selected unit.
        bool warnedRefusal = false;
        for (int s = 0; s < selected.Count; s++)
        {
            GameObject me = selected[s] as GameObject;
            if (me == null)
                continue;
            SheetInstance sheet = SheetForActor(me);
            if (sheet == null)
                continue;

            bool samePlayer = RightClickOrders.SamePlayerAs(sheet.Variables, me,
                targetSheet != null ? targetSheet.Variables : null, target);
            RightClickTarget hit = RightClickOrders.Classify(
                target != null, hasPoint,
                IsBuildingActor(target),
                samePlayer,
                targetSheet != null && RightClickOrders.IsResourceNode(targetSheet.Variables, target),
                targetSheet != null && RightClickOrders.IsDeclaredEnemy(sheet.Variables, me,
                    targetSheet.Variables, target),
                hidden: target != null && IsFogHidden(me, target, samePlayer));
            DefaultOrderKind order = RightClickOrders.Resolve(
                true, IsBuildingSheet(sheet), liftedBuilding: IsLifted(me), target: hit,
                targetDamaged: targetSheet == null ||
                    RightClickOrders.IsDamaged(targetSheet.Variables, target));
            if (order == DefaultOrderKind.None)
                continue;

            var context = new EventContext
            {
                Me = me,
                Other = target,
                Runtime = this,
                Sheet = sheet,
            };

            if (order == DefaultOrderKind.Rally)
            {
                // A standing building does not take the order itself: what comes out of it walks
                // to the spot, and the clicked point is kept for that walk (13.7d reads it).
                Orders.SetRallyPoint(me, target, targetName, hasPoint, point.x, point.y, point.z,
                    sheet.Variables);
                issued++;
                continue;
            }

            if (order == DefaultOrderKind.Attack)
            {
                // The same matchup gate an authored `attack` uses, so a ground unit is not walked
                // over to swing at the sky.
                string refusal = AirTargeting.Refusal(context, target);
                if (refusal != null)
                {
                    if (!warnedRefusal)
                    {
                        Debug.Log("EventRuntime: " + refusal);
                        warnedRefusal = true;
                    }
                    continue;
                }
            }

            bool hadOrders = Orders.HasOrders(me);
            var unitOrder = new UnitOrder
            {
                Kind = KindOfDefaultOrder(order),
                Name = RightClickOrders.OrderName(order),
                Target = target,
                TargetName = targetName,
                HasPositionTarget = target == null && hasPoint,
            };
            // The click's own point is captured, so a queued or appended copy walks to this spot
            // rather than to wherever the pointer is when it finally starts.
            if (target == null && hasPoint)
                unitOrder.SetPoint(point.x, point.y, point.z);
            if (append)
            {
                ClearWander(sheet);
                Orders.AddOrder(sheet.Variables, this, me, unitOrder);
            }
            else
                BeginNewOrder(context, me, unitOrder);
            issued++;
            // Appended behind a running order, it waits for the per-tick poll; a replacing order
            // always walks, so a second click retargets a unit that is already moving.
            if (!RightClickOrders.StartsWalkNow(append, hadOrders))
                continue;
            BeginOrderMove(context, unitOrder, OrderManager.MoveSpeedOf(sheet.Variables, me));
        }
        return issued;
    }

    /// <summary>The order kind a table decision writes, so `gather`/`repair` read back as themselves.</summary>
    private static UnitOrderKind KindOfDefaultOrder(DefaultOrderKind order)
    {
        switch (order)
        {
            case DefaultOrderKind.Attack:
                return UnitOrderKind.Attack;
            case DefaultOrderKind.Gather:
                return UnitOrderKind.Gather;
            case DefaultOrderKind.Repair:
                return UnitOrderKind.Repair;
            default:
                return UnitOrderKind.Move;
        }
    }

    /// <summary>
    /// The right click's input: one ray under the pointer, the actor it hits (if any) and the
    /// point, then <see cref="IssueDefaultOrder"/>. Flax polled the same click in its bridge; here
    /// it sits beside the left click that selects.<br/>
    /// A click that hits scenery (nobody's sheet) is bare ground, exactly as it is for selection.
    /// </summary>
    private void TickOrderRightClick()
    {
        if (!Input.GetMouseButtonDown(1))
            return;
        // A right click on the minimap panel pans the camera (61c); it does not order the ground
        // hidden behind the panel. A right click while aiming cancels the aim instead (38a).
        if (minimapAtePointer || aimAtePointer || inventoryDragAtePointer)
            return;
        Camera cam = PointerCamera();
        if (cam == null)
            return;
        Ray ray = cam.ScreenPointToRay(Input.mousePosition);
        RaycastHit hit;
        bool hasHit = Physics.Raycast(ray.origin, ray.direction, out hit, 1000f);
        Vector3 point = hasHit ? hit.point : Vector3.zero;
        GameObject target = hasHit ? SheetActorOf(hit.collider.gameObject) : null;
        bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        IssueDefaultOrder(target, hasHit, point, shift);
    }

    private static void ClearOrderWalk(SheetInstance sheet)
    {
        if (sheet != null)
            sheet.ForgetOrderWalk();
    }

    /// <summary>
    /// The order layer's per-tick half: completes the current order when its walk arrives, and
    /// starts the walk of an order that became current without one — the order promoted out of a
    /// queue by <see cref="OrderManager.Complete"/>. A body with no NavMeshAgent is stepped along
    /// the straight line here, since `World.SetDestination` cannot move it.
    /// </summary>
    private void TickOrderWalks(List<SheetInstance> sheets, double delta)
    {
        for (int s = 0; s < sheets.Count; s++)
        {
            SheetInstance sheet = sheets[s];
            GameObject actor = sheet != null ? sheet.Actor : null;
            if (actor == null)
                continue;
            UnitOrder order = Orders.CurrentOrderOf(actor);
            if (order == null)
            {
                if (sheet.WalkCompletesOrder)
                    ClearOrderWalk(sheet);
                sheet.OrderHandled = null;
                continue;
            }
            if (ReferenceEquals(sheet.OrderHandled, order))
            {
                if (!sheet.WalkCompletesOrder)
                    continue;
                if (OrderWalkArrived(sheet))
                {
                    ClearOrderWalk(sheet);
                    Orders.Complete(sheet.Variables, this, actor);
                    continue;
                }
                if (!sheet.WalkUsesAgent)
                    StepOrderWalk(sheet, actor, delta);
                continue;
            }
            var context = new EventContext
            {
                Me = actor,
                Runtime = this,
                Sheet = sheet,
                Other = order.Target,
            };
            BeginOrderMove(context, order, OrderManager.MoveSpeedOf(sheet.Variables, actor));
        }
    }

    /// <summary>The straight-line step for a body the engine will not path.</summary>
    private void StepOrderWalk(SheetInstance sheet, GameObject actor, double delta)
    {
        UnitOrder order = sheet.WalkOrder;
        if (order == null)
            return;
        Vector3 destination = sheet.WalkTarget != null
            ? sheet.WalkTarget.transform.position
            : sheet.ArrivalPoint;
        Vector3 position = actor.transform.position;
        Vector3 d = destination - position;
        d.y = 0f;
        if (d.magnitude <= 0.0001f)
            return;
        double speed = OrderManager.MoveSpeedOf(sheet.Variables, actor);
        if (speed <= 0)
            speed = OrderManager.DefaultMoveSpeed;
        Vector3 stepTo = position + d.normalized * (float)speed * (float)delta;
        // Terrain (22b): the straight-line walk stops at the shoreline instead of crossing it.
        if (TerrainBlocksStep(sheet.Variables, actor, stepTo))
            return;
        actor.transform.position = stepTo;
    }

    /// <summary>Whether the walk an order started has arrived: standing inside the slack, or the
    /// agent finishing the path it was given.</summary>
    private bool OrderWalkArrived(SheetInstance sheet)
    {
        if (sheet == null || sheet.Actor == null)
            return false;
        if (sheet.WalkUsesAgent && !sheet.WalkStarted && AgentHasPath(sheet.Actor))
            sheet.WalkStarted = true;
        if (sheet.WalkTarget != null)
        {
            return World.Distance2D(sheet.Actor, sheet.WalkTarget) <= ArrivalSlack ||
                   (sheet.WalkUsesAgent && sheet.WalkStarted && AgentFinishedWalk(sheet.Actor));
        }
        if (!sheet.ArrivalPointSet)
            return true;
        Vector3 at = sheet.Actor.transform.position;
        Vector3 point = sheet.ArrivalPoint;
        double dx = at.x - point.x;
        double dz = at.z - point.z;
        return Math.Sqrt(dx * dx + dz * dz) <= ArrivalSlack ||
               (sheet.WalkUsesAgent && sheet.WalkStarted && AgentFinishedWalk(sheet.Actor));
    }
}
