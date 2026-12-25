using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Game;
using Misty;

/// <summary>
/// The action switch (section 63 step 4): `Execute` runs one action the statements hand it. Moved unchanged from EventRuntime.cs; a later task may split it by verb family.
/// </summary>
public partial class EventRuntime
{
    /// <summary>`parent` makes a held Rigidbody kinematic so it does not fall out of the hand
    /// (66d). The body's own `isKinematic` before the grab is kept here, so `unparent` can put
    /// it back instead of forcing every body dynamic.</summary>
    private sealed class ParentedKinematic
    {
        public bool WasKinematic;
    }

    private static readonly ConditionalWeakTable<GameObject, ParentedKinematic> parentedKinematics =
        new ConditionalWeakTable<GameObject, ParentedKinematic>();

    private void Execute(EventContext context, ActionSpec spec)
    {
        switch (spec.Verb)
        {
            case ActionVerb.Move:
            {
                GameObject go = ResolveActor(context, spec.Thing);
                if (go == null)
                    break;
                // `set my control "vehicle"` (GTA2 §7, Part F): the seated actor does not walk inside the car.
                if (context.Runtime != null && context.Runtime.ControlsVehicle(go))
                    break;
                SheetInstance walker = SheetForActor(go);
                // A take-off owns the body until it lands: the controller snaps a sideways step back
                // down to the floor, so a walk while airborne cancels the jump — and a held key
                // would otherwise make the hop as long as the key stays down. The jump's own fixed
                // carry (AirMotion.Carry) does the forward part.
                if (walker != null && walker.Airborne)
                    break;
                Vector3 dir = ActorDir(go, spec.Dir);
                // `Move Relative To Camera` (60d): the four planar words follow the view's heading
                // instead of the body's facing, so A/D strafe. Up/down and other words keep the
                // actor-relative answer from ActorDir.
                Camera view = CameraFor(context);
                if (view != null && MoveRelative(context, go))
                {
                    Vector3 forward = view.transform.forward;
                    if (CameraRelative.TryHeading(forward.x, forward.y, forward.z,
                            out double headingX, out double headingZ) &&
                        CameraRelative.TryResolve(spec.Dir, headingX, headingZ,
                            out double relativeX, out double relativeZ))
                        dir = new Vector3((float)relativeX, 0f, (float)relativeZ);
                }
                // Stance × pace: a crouch halves the pace, a sprint multiplies it (Flax
                // PaceSpeedFactor), so a crouched sprint is 0.5 × 2 and neither word cheats.
                float speedFactor = PaceSpeedFactor(context, go);
                // The pace may be a literal or a value: `move forward speed my BulletSpeed` lets one
                // sheet drive every projectile at the speed its weapon stamped on it (Task 38g).
                double pace = spec.AmountNode != null
                    ? context.Evaluate(spec.AmountNode).AsNumber()
                    : spec.Number;
                Vector3 from = go.transform.position;
                Vector3 stepTo = from + dir * (float)pace * speedFactor * Misty.Time.deltaTime;
                // Terrain (22b): a unit never moves onto ground its own type cannot cross, so a
                // shore stops `move` as it stops an order walk.
                if (TerrainBlocksStep(context.Sheet != null ? context.Sheet.Variables : context.Variables, go, stepTo))
                    break;
                // Axis freeze (62f, Flax `AxisConstraint`): the walking body's own `my ConstraintX`
                // / `Y` / `Z` drop that part of the step, and a step that pointed only along a
                // frozen axis leaves nothing to walk — stand still rather than slide.
                if (WalkHeading(walker, stepTo - from, out Vector3 walkedStep))
                {
                    // A body with a CharacterController walks through it, so a wall stops the step
                    // and the floor keeps the feet; a body without one keeps the plain transform
                    // write.
                    StepBody(go, walkedStep);
                    // Remember the pace a take-off would keep, so the next `jump` flies the walk's
                    // own heading over one fixed hop.
                    if (walker != null)
                    {
                        AirMotion.Carry(dir.x, dir.z, pace * speedFactor,
                            LocalNumber(context, JumpCarryMaxVariable, AirMotion.CarryMax),
                            out double carryX, out double carryZ);
                        walker.AirCarryX = (float)carryX;
                        walker.AirCarryZ = (float)carryZ;
                        walker.AirCarryFrame = Misty.Time.frameCount;
                    }
                }
                // A real move ends the wander and the still park (Flax `Wanderer.Clear`).
                ClearWander(context.Sheet);
                break;
            }
            case ActionVerb.MoveToward:
                ChaseToward(context, spec);
                break;
            case ActionVerb.Step:
                StepCells(context, spec);
                break;
            case ActionVerb.MoveToCell:
                MoveActorToCell(context, spec);
                break;
            case ActionVerb.Fall:
                ExecuteFall(context, spec);
                break;
            case ActionVerb.LockToGrid:
                ExecuteLockToGrid(context);
                break;
            case ActionVerb.SnapToGrid:
                SnapToGrid(context);
                break;
            case ActionVerb.StopMoving:
                // A real move ends the wander and the still park (Flax `Wanderer.Clear`).
                ClearWander(context.Sheet);
                ClearVehicle(context.Sheet);
                break;
            case ActionVerb.EnterVehicle:
            {
                // `enter <thing>` (GTA2 gameplay trigger upgrade, item 7): bind this actor as an
                // occupant of the named vehicle.
                GameObject vehicle = ResolveActor(context, spec.Thing);
                if (vehicle == null)
                {
                    if (warnedActions.Add("enter:" + spec.Thing))
                        Debug.Log("EventRuntime: I couldn't find \"" + spec.Thing + "\" to enter.");
                    break;
                }
                EnterVehicle(context.Me, vehicle);
                break;
            }
            case ActionVerb.ExitVehicle:
                ExitVehicle(context.Me);
                break;
            case ActionVerb.Respray:
            {
                // `respray me` / `respray <thing>` (GTA2 §7, Part A).
                GameObject target = ResolveActor(context, spec.Thing);
                if (target == null)
                {
                    if (warnedActions.Add("respray:" + spec.Thing))
                        Debug.Log("EventRuntime: I couldn't find \"" + spec.Thing + "\" to respray.");
                    break;
                }
                Respray(target, SheetForActor(target));
                break;
            }
            case ActionVerb.Drive:
                ExecuteDrive(context, spec);
                break;
            case ActionVerb.Steer:
                ExecuteSteer(context, spec);
                break;
            case ActionVerb.Coast:
                ExecuteCoast(context);
                break;
            case ActionVerb.Brake:
                ExecuteBrake(context);
                break;
            case ActionVerb.Select:
                ExecuteSelect(context, spec);
                break;
            case ActionVerb.Deselect:
                ExecuteDeselect(context, spec);
                break;
            case ActionVerb.Selected:
                ExecuteOnSelection(context, spec);
                break;
            case ActionVerb.AttackMove:
                StartAttackMoveOrder(context, spec);
                break;
            case ActionVerb.Attack:
                StartAttackOrder(context, spec);
                break;
            case ActionVerb.Gather:
                StartGatherOrder(context, spec);
                break;
            case ActionVerb.Repair:
                StartRepairOrder(context, spec);
                break;
            case ActionVerb.StopOrder:
                StopOrderVerb(context);
                break;
            case ActionVerb.HoldPosition:
                HoldPositionOrder(context);
                break;
            case ActionVerb.AddOrderToQueue:
                AddOrderToQueueVerb(context);
                break;
            case ActionVerb.ClearOrders:
                ClearOrdersVerb(context);
                break;
            case ActionVerb.SetRallyPoint:
                SetRallyPointVerb(context, spec);
                break;
            case ActionVerb.Place:
                ExecutePlace(context, spec);
                break;
            case ActionVerb.Train:
                ExecuteTrain(context, spec);
                break;
            case ActionVerb.CancelBuild:
                ExecuteCancelBuild(context, spec);
                break;
            case ActionVerb.CancelTraining:
                ExecuteCancelTraining(context, spec);
                break;
            case ActionVerb.Research:
                ExecuteResearch(context, spec);
                break;
            case ActionVerb.CancelResearch:
                ExecuteCancelResearch(context, spec);
                break;
            case ActionVerb.LiftOff:
                ExecuteLiftOff(context, spec);
                break;
            case ActionVerb.Land:
                ExecuteLand(context, spec);
                break;
            case ActionVerb.Fly:
                ExecuteFly(context, spec);
                break;
            case ActionVerb.MarkTerrain:
                ExecuteMarkTerrain(context, spec);
                break;
            case ActionVerb.RevealArea:
                ExecuteRevealArea(context, spec);
                break;
            case ActionVerb.HideArea:
                ExecuteHideArea(context, spec);
                break;
            case ActionVerb.SetVisibility:
                ExecuteSetVisibility(context, spec);
                break;
            case ActionVerb.Turn:
            {
                // `turn by <degrees> [on grid]` (Task 65.3): the piece turn; `on grid` adds
                // the quarter-turn yaw and the per-child cell snap.
                if (spec.Dir == "by")
                {
                    if (spec.OnGrid)
                        TurnOnGrid(context, spec);
                    else
                    {
                        GameObject turned = ResolveActor(context, spec.Thing);
                        if (turned != null)
                            turned.transform.Rotate(0, (float)spec.Number, 0);
                    }
                    break;
                }
                GameObject go = ResolveActor(context, spec.Thing);
                if (go == null)
                    break;
                float sign = spec.Dir == "left" ? -1f : 1f;
                double turnDeg = spec.AmountNode != null
                    ? context.Evaluate(spec.AmountNode).AsNumber()
                    : spec.Number;
                go.transform.Rotate(0, sign * (float)turnDeg, 0);
                break;
            }
            case ActionVerb.LookAt:
            case ActionVerb.Face:
            {
                // `look at <thing>` is a one-shot rotation snap; `face <thing>` is the continuous
                // tracker Flax keeps as an ongoing move with `FaceTarget` — the body turns toward
                // the actor every tick, so a `face` replaces whatever `still` was aiming at instead
                // of being overwritten by it. Both flatten the heading, as Flax does: an unflattened
                // LookAt pitches the model over when the target stands at nearly the same height.
                GameObject me = context.Me;
                if (me == null)
                    break;
                bool track = spec.Verb == ActionVerb.Face;
                GameObject lookTarget = null;
                Vector3 target;
                if (string.Equals(spec.Thing, "there", System.StringComparison.OrdinalIgnoreCase))
                {
                    // A clicked point is not something to keep turning toward, so `face there` is a
                    // single snap too. A pointer over nothing keeps the current facing instead of
                    // turning toward the world origin.
                    if (!World.TryGroundPoint(out target))
                        break;
                }
                else
                {
                    lookTarget = ResolveActor(context, spec.Thing);
                    if (lookTarget == null)
                    {
                        if (warnedActions.Add("lookat:" + spec.Thing))
                            Debug.Log("EventRuntime: look at target not found: \"" + spec.Thing + "\"");
                        break;
                    }
                    target = lookTarget.transform.position;
                }
                // The tracker is one slot, not a queue: the word that ran last owns it. A one-shot
                // snap ends it rather than letting an older `face` or `still` turn the body back on
                // the next tick.
                if (context.Sheet != null)
                {
                    context.Sheet.FaceTarget = track && lookTarget != null ? lookTarget : null;
                    context.Sheet.TurnTarget = null;
                }
                // `look at there from camera` / `from <actor>` measures the heading from that stable
                // point, not from the actor, so moving the actor does not swing the aim.
                Vector3 actorPosition = me.transform.position;
                Vector3 origin = actorPosition;
                bool fromGiven = !string.IsNullOrEmpty(spec.To);
                if (fromGiven)
                {
                    if (string.Equals(spec.To, "camera", System.StringComparison.OrdinalIgnoreCase))
                        origin = CameraGroundPoint();
                    else
                    {
                        GameObject fromActor = ResolveActor(context, spec.To);
                        if (fromActor == null)
                        {
                            if (warnedActions.Add("lookat-from:" + spec.To))
                                Debug.Log("EventRuntime: look at from target not found: \"" + spec.To + "\"");
                            break;
                        }
                        origin = fromActor.transform.position;
                    }
                }
                Vector3 heading = LookAtHeading(target, actorPosition, fromGiven, origin);
                if (heading.sqrMagnitude > 1e-6f)
                    FaceHeading(me, heading);
                break;
            }
            case ActionVerb.TurnToward:
            {
                // `turn toward <thing> [at <deg/s>]` (optional transform task convenience): record the
                // target and the rate; TickWander steps yaw and pitch each tick through TurnToward.
                // It takes the one rotation-tracking slot, so an older `face` stops turning the body.
                GameObject me = context.Me;
                if (me == null || context.Sheet == null)
                    break;
                GameObject turnTarget = ResolveActor(context, spec.Thing);
                if (turnTarget == null)
                {
                    if (warnedActions.Add("turntoward:" + spec.Thing))
                        Debug.Log("EventRuntime: turn toward target not found: \"" + spec.Thing + "\"");
                    break;
                }
                double rate = TurnToward.DefaultRate;
                if (spec.AmountNode != null)
                    rate = context.Evaluate(spec.AmountNode).AsNumber();
                else if (spec.HasNumber)
                    rate = spec.Number;
                context.Sheet.TurnTarget = turnTarget;
                context.Sheet.TurnRate = rate > 0 ? rate : 0;
                context.Sheet.FaceTarget = null;
                break;
            }
            case ActionVerb.Goto:
            {
                GameObject me = context.Me;
                if (me == null)
                    break;
                Vector3 target;
                GameObject dest = null;
                if (context.Runtime != null && context.Runtime.ControlsVehicle(me))
                    break;
                bool walkThere = string.Equals(spec.Thing, "there", System.StringComparison.OrdinalIgnoreCase);
                if (walkThere)
                {
                    target = World.GroundPoint();
                }
                else
                {
                    // `goto random Waypoint` picks one of the actors with that name and `goto
                    // nearest player` the closest Player — Flax's ThingAt + ResolveThing.
                    dest = ResolveThing(context, spec.Thing);
                    if (dest == null)
                    {
                        if (warnedActions.Add("goto:" + spec.Thing))
                            Debug.Log("EventRuntime: goto target not found: \"" + spec.Thing + "\"");
                        break;
                    }
                    target = dest.transform.position;
                    // Fight spacing (66g): a sheet with `my Spacing` walks to its own slot
                    // around the target, so several attackers fan out instead of stacking.
                    ApplyFightSlot(context, me, dest, ref target);
                }
                double speed = spec.AmountNode != null
                    ? context.Evaluate(spec.AmountNode).AsNumber()
                    : spec.HasNumber ? spec.Number
                    : context.Read(new VariableValue { Owner = "my", Name = "Speed" }).AsNumber();
                if (speed <= 0)
                    speed = 1.0;
                double stop = spec.HasStop ? spec.StopDistance : 0.0;
                // A real move ends the wander and the still park (Flax `Wanderer.Clear`), before the
                // walk is issued so an agent re-enabled below can take the order.
                ClearWander(context.Sheet);
                // A hand-issued `goto` takes the body over from the order queue: the sheet's own
                // script is driving this unit now, so a current order — and anything queued behind
                // it — is dropped rather than reissued next tick, which would walk the body back to
                // the order's destination and complete it on arrival. The order verbs are what keep
                // an order alive while moving; a sheet that wants the queue to survive a walk uses
                // `attack-move`/`gather`/`repair` instead of `goto`.
                ClearOrderWalk(context.Sheet);
                if (Orders.HasOrders(me))
                    Orders.Clear(context.Variables, me);
                StopAgent(me, false);
                SheetInstance walkSheet = context.Sheet;
                if (walkSheet != null)
                {
                    // This walk owns the arrival edge: `when me arrives at there` follows the new
                    // clicked point, and a waypoint the body already stands on is re-armed so
                    // `goto random Waypoint` can arrive there again (Flax's `Remember`).
                    walkSheet.WalkTarget = walkThere ? null : dest;
                    walkSheet.WalkStarted = false;
                    if (walkThere)
                    {
                        walkSheet.ArrivalPoint = target;
                        walkSheet.ArrivalPointSet = true;
                        walkSheet.ArrivedAtPoint = false;
                    }
                    else
                        ClearArrivalContact(walkSheet, dest);
                }
                // `facing forward`: turn onto the heading the walk starts on, now. From here the
                // body's own NavMeshAgent keeps turning it along the path (its `angularSpeed` and
                // `desiredVelocity` are exactly that job) — a per-frame snap from this script was
                // a second writer of the same rotation, so the engine smoothed onto the heading it
                // was steering for while the script snapped onto the lagging travelled one, and
                // the two visibly disagreed through every corner. A body without an agent walks
                // the straight line this verb steps it along, so this one snap is its whole turn.
                if (spec.Facing)
                {
                    Vector3 heading = target - me.transform.position;
                    heading.y = 0f;
                    FaceHeading(me, heading);
                }
                bool walked = World.SetDestination(me, target, speed, stop);
                if (walkSheet != null)
                    walkSheet.WalkUsesAgent = walked;
                if (!walked)
                {
                    if (warnedActions.Add("goto-noagent"))
                        Debug.Log("EventRuntime: goto needs a NavMeshAgent + baked nav mesh on \"" + me.name + "\" — falling back to a straight-line step");
                    Vector3 d = target - me.transform.position;
                    d.y = 0;
                    if (d.magnitude > 0.001f)
                        me.transform.position += d.normalized * (float)speed * Misty.Time.deltaTime;
                }
                break;
            }
            case ActionVerb.Teleport:
            {
                GameObject target = ResolveActor(context, spec.Thing);
                GameObject dest = ResolveActor(context, spec.To);
                if (target != null && dest != null)
                    Warp(SheetForActor(target), target, dest.transform.position);
                break;
            }
            case ActionVerb.Respawn:
            {
                // `respawn at <thing>` (40a, Flax `ActionVerb.Respawn`): the same warp as
                // `teleport`, to the named actor's own place. It does not read the four checkpoint
                // variables — in Flax it never did, and a sheet that wants those reads them itself.
                if (context.Me == null)
                {
                    if (warnedActions.Add("respawn:nome"))
                        Debug.Log("EventRuntime: `respawn` needs to run on an actor's sheet — the global Game sheet has no body to move.");
                    break;
                }
                GameObject at = ResolveActor(context, spec.To);
                if (at == null)
                {
                    if (warnedActions.Add("respawn:" + spec.To))
                        Debug.Log("EventRuntime: I couldn't find \"" + spec.To + "\" to respawn at.");
                    break;
                }
                Warp(context.Sheet, context.Me, at.transform.position);
                wrecked.Remove(context.Me);
                break;
            }
            case ActionVerb.SaveGame:
            case ActionVerb.Autosave:
                SaveGameWord(spec, context);
                break;
            case ActionVerb.LoadGame:
                LoadGameWord(spec, context);
                break;
            case ActionVerb.DeleteSave:
                DeleteSaveWord(spec);
                break;
            case ActionVerb.SaveCheckpoint:
            {
                // `save checkpoint` (40a, Flax `SaveCheckpoint`): the runtime cannot read a
                // transform, so the bridge takes the pose here and the engine-free half writes it
                // as four per-actor variables. The global Game sheet has no body to remember.
                if (context.Me == null || context.Sheet == null)
                {
                    if (warnedActions.Add("checkpoint:nome"))
                        Debug.Log("EventRuntime: `save checkpoint` needs to run on an actor's sheet — the global Game sheet has no body to remember.");
                    break;
                }
                Vector3 position = context.Me.transform.position;
                Quaternion rotation = context.Me.transform.rotation;
                var pose = new CheckpointPose
                {
                    X = position.x,
                    Y = position.y,
                    Z = position.z,
                    Yaw = Checkpoints.YawOf(rotation.x, rotation.y, rotation.z, rotation.w),
                };
                Checkpoints.Save(context.Sheet.Variables, context.Me, pose);
                break;
            }
            case ActionVerb.Scale:
            {
                GameObject go = ResolveActor(context, spec.Thing);
                if (go == null)
                {
                    if (warnedActions.Add("scale:" + spec.Thing))
                        Debug.Log("EventRuntime: scale target not found: \"" + spec.Thing + "\"");
                    break;
                }
                if (!spec.HasNumber)
                {
                    if (warnedActions.Add("scale-non"))
                        Debug.Log("EventRuntime: scale needs a number — like \"scale 2\" or \"scale Box to 2\"");
                    break;
                }
                go.transform.localScale = Vector3.one * (float)spec.Number;
                break;
            }
            case ActionVerb.Parent:
            {
                GameObject child = ResolveActor(context, spec.Thing);
                GameObject parent = ResolveActor(context, spec.To);
                if (child == null || parent == null)
                {
                    if (warnedActions.Add("parent:" + spec.Thing + "->" + spec.To))
                        Debug.Log("EventRuntime: parent target not found: \"" + spec.Thing + "\" to \"" + spec.To + "\"");
                    break;
                }
                // A held physics body is kinematic while parented, so gravity does not pull it
                // out of the hand (66d). Remember whether it was already kinematic before this
                // parent, so unparent restores that state instead of forcing it dynamic.
                Rigidbody heldBody = child.GetComponent<Rigidbody>();
                if (heldBody != null)
                {
                    if (!parentedKinematics.TryGetValue(child, out ParentedKinematic memory))
                    {
                        memory = new ParentedKinematic { WasKinematic = heldBody.isKinematic };
                        parentedKinematics.Add(child, memory);
                    }
                    heldBody.isKinematic = true;
                }
                child.transform.parent = parent.transform;
                break;
            }
            case ActionVerb.Unparent:
            {
                GameObject child = ResolveActor(context, spec.Thing);
                if (child == null)
                {
                    if (warnedActions.Add("unparent:" + spec.Thing))
                        Debug.Log("EventRuntime: unparent target not found: \"" + spec.Thing + "\"");
                    break;
                }
                child.transform.parent = null;
                Rigidbody freedBody = child.GetComponent<Rigidbody>();
                if (freedBody != null && parentedKinematics.TryGetValue(child, out ParentedKinematic memory))
                {
                    freedBody.isKinematic = memory.WasKinematic;
                    parentedKinematics.Remove(child);
                }
                break;
            }
            case ActionVerb.Throw:
            {
                // `throw <dir> <force> on <thing>` (66d): the direction is read in the thrower's
                // own frame, so `forward` is where the thrower faces. The target needs a
                // non-kinematic Rigidbody; a missing body or a kinematic one warns once.
                GameObject thrown = ResolveActor(context, spec.Thing);
                if (thrown == null)
                {
                    if (warnedActions.Add("throw:" + spec.Thing))
                        Debug.Log("EventRuntime: throw target not found: \"" + spec.Thing + "\"");
                    break;
                }
                Rigidbody body = thrown.GetComponent<Rigidbody>();
                if (body == null || body.isKinematic)
                {
                    if (warnedActions.Add("throw-body:" + thrown.name))
                        Debug.Log("EventRuntime: \"" + thrown.name + "\" needs a non-kinematic Rigidbody to be thrown.");
                    break;
                }
                double force = spec.AmountNode != null
                    ? context.Evaluate(spec.AmountNode).AsNumber()
                    : spec.Number;
                Transform frame = context.Me != null ? context.Me.transform : null;
                Vector3 dir;
                switch (spec.Dir)
                {
                    case "back":
                    case "backward":
                        dir = frame != null ? frame.forward * -1f : Vector3.back;
                        break;
                    case "left":
                        dir = frame != null ? frame.right * -1f : Vector3.left;
                        break;
                    case "right":
                        dir = frame != null ? frame.right : Vector3.right;
                        break;
                    case "up":
                        dir = Vector3.up;
                        break;
                    case "down":
                        dir = Vector3.down;
                        break;
                    default:
                        dir = frame != null ? frame.forward : Vector3.forward;
                        break;
                }
                body.WakeUp();
                body.AddForce(dir * (float)force, ForceMode.Impulse);
                break;
            }
            case ActionVerb.SetLookSensitivity:
            {
                // `set look sensitivity to <n>` (FPS Phase 1, 62f): degrees of turn per pixel. A
                // zero or negative number falls back to the default, so the look never freezes.
                double written = spec.AmountNode != null
                    ? context.Evaluate(spec.AmountNode).AsNumber()
                    : spec.Number;
                WriteLookGlobal(context, MouseLook.SensitivityVariable,
                    ValueBox.OfNumber(MouseLook.Sensitivity(written)));
                break;
            }
            case ActionVerb.SetLookInvert:
            {
                string variable = spec.Dir == "y" ? MouseLook.InvertYVariable : MouseLook.InvertXVariable;
                bool on = spec.HasBool ? spec.BoolValue : true;
                WriteLookGlobal(context, variable, ValueBox.OfNumber(on ? 1 : 0));
                break;
            }
            case ActionVerb.SetTimeScale:
            {
                if (!spec.HasNumber)
                {
                    if (warnedActions.Add("timescale-non"))
                        Debug.Log("EventRuntime: set time scale needs a number — like \"set time scale to 0\" (pause) or \"set time scale to 1\" (resume)");
                    break;
                }
                TimeScale = spec.Number;
                if (TimeScale < 0)
                    TimeScale = 0;
                break;
            }
            case ActionVerb.Spawn:
                SpawnAction(context, spec);
                break;
            case ActionVerb.Destroy:
            {
                GameObject go = ResolveActor(context, spec.Thing);
                if (go != null)
                {
                    string goneName = World.NameOf(go);
                    Misty.Object.Destroy(go);
                    spawnedRoots.Forget(go);
                    // 64c: `when <thing> is destroyed` (single-word names classify as the
                    // BuildingDestroyed push) hears any actor this verb removes — a pellet
                    // eaten by `destroy` reads exactly like a building killed by damage.
                    // `cancel build` does not pass through here, so it stays silent.
                    RaisePushAll(new PushSignal { Kind = TriggerKind.BuildingDestroyed, Name = goneName, Other = go });
                }
                break;
            }
            case ActionVerb.SendMessage:
                // A target that names one player with no body is nobody: a private message must
                // not turn into a broadcast (13.7g).
                if (TryResolveMessageTarget(context, spec.To, out string messageTarget))
                    SendMessage(spec.Thing, messageTarget, context.Me);
                break;
            case ActionVerb.SendEvent:
            {
                // `send event "respect" to player 1 with gang "Loonies" and amount 5`
                // (GTA2 language upgrade 4, typed form). Each field value is read now.
                if (!TryResolveMessageTarget(context, spec.To, out string eventTarget))
                    break;
                List<KeyValuePair<string, ValueBox>> eventFields = null;
                if (spec.EventFields != null && spec.EventFields.Count > 0)
                {
                    eventFields = new List<KeyValuePair<string, ValueBox>>(spec.EventFields.Count);
                    for (int i = 0; i < spec.EventFields.Count; i++)
                        eventFields.Add(new KeyValuePair<string, ValueBox>(
                            spec.EventFields[i].Key, context.Evaluate(spec.EventFields[i].Value)));
                }
                SendEvent(spec.Thing, eventTarget, eventFields, context.Me);
                break;
            }
            case ActionVerb.PlaySound:
            {
                bool positional = !string.IsNullOrEmpty(spec.To);
                GameObject target;
                if (positional)
                {
                    target = ResolveActor(context, spec.To);
                    if (target == null)
                        target = context.Me;
                }
                else if (!string.IsNullOrEmpty(spec.Thing))
                {
                    target = FindNamedActor(spec.Thing);
                    if (target == null)
                        target = context.Me;
                }
                else
                    target = context.Me;
                Vector3 position = target != null ? target.transform.position : World.GroundPoint();
                // Misty 0.5.4 AudioClip API: the clip is loaded from its file at run time, so no
                // prepared Audio Source is needed. `at <actor>` is a 3D one-shot at that actor;
                // a plain play sound stays 2D through a bank/target AudioSource with PlayOneShot
                // when one exists, else plays at the target's spot.
                AudioClip clip = !string.IsNullOrEmpty(spec.Thing) ? LoadClip(spec.Thing) : null;
                if (clip != null)
                {
                    bool played = false;
                    if (!positional)
                    {
                        GameObject bank = FindNamedActor(spec.Thing);
                        AudioSource source = bank != null ? bank.GetComponent<AudioSource>() : null;
                        if (source == null && target != null)
                            source = target.GetComponent<AudioSource>();
                        if (source != null)
                        {
                            source.volume = (float)Audio.EffectiveSoundVolume;
                            played = source.PlayOneShot(clip, 1f);
                        }
                    }
                    if (!played)
                        played = AudioSource.PlayClipAtPoint(clip.path, position,
                            (float)Audio.EffectiveSoundVolume, 1f);
                    RecordSound(AssetNames.Key(spec.Thing ?? ""), position, target,
                        target != null ? target.name : "");
                    break;
                }
                if (target == null)
                    break;
                // No clip file under Assets: keep the old sound-bank actor rule.
                AudioSource fallback = target.GetComponent<AudioSource>();
                if (fallback != null)
                {
                    fallback.volume = (float)Audio.EffectiveSoundVolume;
                    fallback.Play();
                }
                else if (warnedActions.Add("audio:" + spec.Thing))
                    Debug.Log("EventRuntime: no clip file named \"" + spec.Thing + "\" and no AudioSource on \"" + target.name + "\" for play sound — add an audio file under Assets or a sound-bank object named after the clip");
                RecordSound(spec.Thing, position, target, target.name);
                break;
            }
            case ActionVerb.Rebind:
                capturing = true;
                captureTarget = NormalizeBinding(spec.Thing);
                break;
            case ActionVerb.Bind:
            {
                string target = NormalizeBinding(spec.Thing);
                string boundKey = (spec.To ?? "").Trim();
                // A player action goes into the per-player map (62f); anything else stays a loose
                // binding, so a scene's own `bind <thing> to <key>` behaves as it did. A value
                // that is not a key spelling but is a pad-button one (`RightStickLeft`, `DPadUp`)
                // is stored as that action's captured button, so a bind line can lay out a pad
                // exactly as it lays out a keyboard.
                if (TryParseBindingTarget(target, out int bindPlayer, out string bindAction))
                {
                    if (boundKey.Length > 0 && !KeyboardFile.IsKnownKey(boundKey) &&
                        PlayerInput.ButtonOf(boundKey) != PadButton.None)
                        playerInput.SetButton(bindPlayer, bindAction, boundKey);
                    else
                        playerInput.SetBinding(bindPlayer, bindAction, boundKey);
                }
                else
                    looseBindings[target] = boundKey;
                if (capturing && string.Equals(captureTarget, target, StringComparison.OrdinalIgnoreCase))
                    capturing = false;
                bindingsVersion++;
                break;
            }
            case ActionVerb.SaveBindings:
            {
                // The player bindings are the keyboard store's job (62f `KeyboardFile`), in its
                // sectioned shape; the loose `bind <thing> to <key>` rows keep their own text.
                string error = KeyboardFile.Save(playerInput);
                if (error.Length > 0 && warnedActions.Add("bindings-save"))
                    Debug.Log("EventRuntime: " + error);
                var sb = new System.Text.StringBuilder();
                foreach (var kv in looseBindings)
                {
                    if (sb.Length > 0)
                        sb.Append('\n');
                    sb.Append(kv.Key).Append('=').Append(kv.Value);
                }
                PlayerPrefs.SetString("eventmanager.loosebindings", sb.ToString());
                PlayerPrefs.Save();
                break;
            }
            case ActionVerb.LoadBindings:
            {
                playerInput.Reset();
                looseBindings.Clear();
                // The globals the factory sheet (or a previous `save bindings`) wrote first, then
                // the player's own store over them — the startup order (62f).
                if (context.Sheet != null)
                    playerInput.LoadFrom(context.Sheet.Variables);
                var keyboardWarnings = KeyboardFile.Load(playerInput,
                    context.Sheet != null ? context.Sheet.Variables : null);
                for (int w = 0; w < keyboardWarnings.Count; w++)
                    if (warnedActions.Add("keyboard:" + keyboardWarnings[w]))
                        Debug.Log("EventRuntime: " + keyboardWarnings[w]);
                string raw = PlayerPrefs.GetString("eventmanager.loosebindings", "");
                foreach (string line in raw.Split('\n'))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0)
                        continue;
                    string target = line.Substring(0, eq);
                    string key = line.Substring(eq + 1);
                    if (TryParseBindingTarget(target, out int loadPlayer, out string loadAction))
                        playerInput.SetBinding(loadPlayer, loadAction, key);
                    else
                        looseBindings[target] = key;
                }
                if (looseBindings.Count > 0 || playerInput.KeyFor(1, "Shoot").Length > 0)
                    bindingsVersion++;
                break;
            }
            case ActionVerb.EnemyType:
            {
                string typeName = (string.IsNullOrEmpty(spec.Thing) || spec.Thing == "my")
                    ? (context.Me != null ? context.Me.name : "")
                    : spec.Thing;
                // The type copies its stats onto the actor (`my Speed`, `my Health`, `my Hostile` …)
                // and writes canonical `my Type` (Flax EnemyTypes.Apply). An unknown type writes
                // nothing, as in Flax, and says which names do exist.
                if (!EnemyTypes.Apply(context, typeName) && warnedEnemyTypes.Add(typeName))
                {
                    Debug.Log("EventRuntime: no enemy type \"" + typeName +
                              "\" — known types: " + EnemyTypes.KnownTypeNames() + " (nothing was written)");
                }
                break;
            }
            case ActionVerb.NextLevel:
                levelCompletedVersion++;
                // The next scene comes from the level order, which this engine cannot read (no
                // build-settings list), so a run with no order says why instead of going nowhere.
                if (levels.NextName() == null && warnedActions.Add("next-level-order"))
                    Debug.Log("EventRuntime: `next level` needs a level order, and this engine has no scene list; use `load scene \"<name>\"` instead.");
                break;
            case ActionVerb.SetLevel:
                ExecuteSetLevel(context, spec);
                break;
            case ActionVerb.PlayerJoins:
            {
                PlayerState ps = Player((int)spec.Number);
                // The sheet that declares a join is that player's body when the scene has no
                // actor named `Player<n>` (13.7g).
                if (ps.Actor == null && context.Me != null)
                    ps.Actor = context.Me;
                if (!ps.Joined || ps.Left)
                {
                    ps.Left = false;
                    ps.Dead = false;
                    ps.Joined = true;
                    ps.JoinVersion++;
                }
                break;
            }
            case ActionVerb.PlayerLeaves:
            {
                // Leaving ends the slot's participation: it stops counting as joined (so
                // `all players dead` ignores it) and its body is unbound until it joins again.
                PlayerState ps = Player((int)spec.Number);
                if (!ps.Left && (ps.Joined || ps.Actor != null))
                {
                    ps.Joined = false;
                    ps.Dead = false;
                    ps.Actor = null;
                    ps.Left = true;
                    ps.LeaveVersion++;
                }
                break;
            }
            case ActionVerb.PlayerDies:
            {
                PlayerState ps = Player((int)spec.Number);
                if (!ps.Dead)
                {
                    ps.Dead = true;
                    ps.DeathVersion++;
                }
                if (AllJoinedPlayersDead())
                    allPlayersDeadVersion++;
                break;
            }
            case ActionVerb.PlayerUses:
            {
                if (PlayerInput.TryReadDevice(spec.Thing, out PlayerDevice device))
                    playerInput.SetDevice((int)spec.Number, device);
                break;
            }
            case ActionVerb.PlayerKills:
            {
                PlayerState killer = Player((int)spec.Number);
                int victimId;
                if (int.TryParse(spec.To, out victimId))
                {
                    PlayerState victim = Player(victimId);
                    if (!victim.Dead)
                    {
                        victim.Dead = true;
                        victim.DeathVersion++;
                    }
                }
                killer.KillVersion++;
                killer.Score++;
                // `Player1 Score` / `Player1 Kills` read back what this action just counted
                // (13.7f): the number a sheet reads is the one the counter holds.
                EventVariables playerVariables = context.Sheet != null ? context.Sheet.Variables : null;
                Players.Write(playerVariables, killer.Id, "Score", killer.Score);
                Players.Write(playerVariables, killer.Id, "Kills",
                    Players.Read(playerVariables, killer.Id, "Kills") + 1);
                if (AllJoinedPlayersDead())
                    allPlayersDeadVersion++;
                break;
            }
            case ActionVerb.PlayMusic:
            case ActionVerb.LoopMusic:
            {
                string name = spec.Random ? PickRandom(spec.Thing) : spec.Thing;
                if (string.IsNullOrEmpty(name))
                {
                    if (warnedActions.Add("music-noname"))
                        Debug.Log("EventRuntime: play music needs a clip name — like \"play music \\\"theme\\\"\"");
                    break;
                }
                GameObject go = FindNamedActor(name);
                AudioSource source = go != null ? go.GetComponent<AudioSource>() : null;
                if (source == null)
                {
                    if (warnedActions.Add("music:" + name))
                        Debug.Log("EventRuntime: no AudioSource on \"" + name + "\" for play music — add a music-bank object named after the clip with an AudioSource (its clip is loaded at run time when a sound file of that name exists)");
                    break;
                }
                if (currentMusic != null && currentMusic != source)
                    currentMusic.Stop();
                // Misty 0.5.4 AudioSource.clip: a sound file of that name replaces the source's
                // authored clip; a bare bank actor keeps its own clip.
                AudioClip musicClip = LoadClip(name);
                if (musicClip != null)
                    source.clip = musicClip;
                source.loop = true;
                // The mix owns the level: a new track returns it to `set music volume`'s number, fading
                // in from a faded-out level (62g, the source's crossfade).
                Audio.StartMusic(name, true);
                source.volume = (float)Audio.EffectiveMusicVolume;
                source.Play();
                currentMusic = source;
                break;
            }
            case ActionVerb.StopSound:
            {
                GameObject go = GameObject.Find(spec.Thing);
                AudioSource src = go != null ? go.GetComponent<AudioSource>() : null;
                if (src != null)
                    src.Stop();
                break;
            }
            case ActionVerb.StopMusic:
                if (currentMusic != null)
                {
                    currentMusic.Stop();
                    currentMusic = null;
                }
                Audio.StopMusic();
                break;
            case ActionVerb.FadeMusic:
                // A fade moves the mix, so it works even before a track starts (the next track then
                // comes in at the faded level) and keeps the setting after a fade to 0.
                Audio.FadeMusicTo(spec.HasNumber ? spec.Number : 0, spec.Duration);
                break;
            case ActionVerb.DuckMusic:
                Audio.DuckMusic(spec.HasNumber ? spec.Number : 0, spec.Duration);
                break;
            case ActionVerb.SetVolume:
                if (spec.Thing == "music")
                    Audio.SetMusicVolume(spec.HasNumber ? spec.Number : 1);
                else if (spec.Thing == "sound")
                    Audio.SetSoundVolume(spec.HasNumber ? spec.Number : 1);
                else
                    Audio.SetMasterVolume(spec.HasNumber ? spec.Number : 1);
                break;
            case ActionVerb.SetAnimParam:
                // `set anim float|bool|integer|trigger "<name>" …` (58a): a controller parameter on
                // this sheet's own actor. The write names the kind; when the controller declares
                // the name with another kind, WriteAnimParam warns once instead of writing it.
                WriteAnimParam(context, spec);
                break;
            case ActionVerb.Focus:
                SetUiFocus(context, spec.Thing, true);
                break;
            case ActionVerb.Unfocus:
                SetUiFocus(context, spec.Thing, false);
                break;
            case ActionVerb.Navigate:
                // `navigate down` (32a-3): one step through the scene's focusable controls. The
                // step itself warns when there is no camera or nothing focusable.
                NavigateUiFocus(spec.Dir);
                break;
            case ActionVerb.Jump:
            {
                if (context.Me == null)
                    break;
                // Refused while a take-off is already in flight — that is what keeps a held key
                // from chaining jumps. `jump again` is the counted exception: it passes only
                // while the actor's `my Jumps` still has one left (Flax PhysicsMovement.CanJump).
                SheetInstance sheet = context.Sheet;
                bool grounded = !IsAirborne(context);
                if (grounded)
                    sheet.JumpsSpent = 0;
                int jumpsLeft = Math.Max(0, ConfiguredJumps(context) - sheet.JumpsSpent);
                if (!grounded && !(spec.Again && jumpsLeft > 0))
                    break;
                sheet.JumpsSpent++;
                TakeOff(context, TakeOffStrength(context, spec), 0.0, 0.0);
                break;
            }
            case ActionVerb.WallJump:
            {
                if (context.Me == null)
                    break;
                double headingX, headingZ;
                bool wall = World.IsTouchingWall(context.Me, out headingX, out headingZ);
                // Flax `PhysicsMovement.CanWallJump`: refused on the ground (that is a plain
                // `jump`) and refused with no wall in reach — it is the spring back off a wall
                // the actor is falling past, pushing away from it rather than into it.
                if (!wall || !IsAirborne(context))
                    break;
                double push = ActorSetting(context, WallJumpPushVariable, AirMotion.WallJumpPush);
                TakeOff(context, TakeOffStrength(context, spec), headingX * push, headingZ * push);
                break;
            }
            case ActionVerb.Bounce:
            {
                // Flax `BounceProjectile`: reflect the heading off whatever is just ahead and keep
                // flying. A `my Bounce` bullet calls this on contact; nothing here gates on air.
                if (context.Me == null)
                    break;
                GameObject me = context.Me;
                Vector3 forward = me.transform.forward;
                double dirX = forward.x, dirZ = forward.z;
                double length = Math.Sqrt(dirX * dirX + dirZ * dirZ);
                if (length < 1e-6)
                {
                    dirX = 0.0;
                    dirZ = 1.0;
                    length = 1.0;
                }
                dirX /= length;
                dirZ /= length;
                double normalX = -dirX, normalZ = -dirZ;
                if (Physics.Raycast(me.transform.position, new Vector3((float)dirX, 0f, (float)dirZ),
                        out RaycastHit hit, BounceProbe))
                {
                    Transform hitTransform = hit.transform;
                    if (hitTransform == null || hitTransform.gameObject != me)
                    {
                        normalX = hit.normal.x;
                        normalZ = hit.normal.z;
                    }
                }
                BulletMath.Reflect(dirX, dirZ, normalX, normalZ, out double outX, out double outZ);
                double yaw = Math.Atan2(outX, outZ) * 180.0 / Math.PI;
                me.transform.eulerAngles = new Vector3(0f, (float)yaw, 0f);
                me.transform.position += new Vector3((float)(outX * BounceStep), 0f, (float)(outZ * BounceStep));
                break;
            }
            case ActionVerb.Explode:
            {
                // Flax `ExplodeProjectile`: the blast where this projectile stopped. The Explosion
                // actor shows it, the sound bus carries it, every sheet in the radius takes a
                // "damage" message whose sender is the projectile (so `other's damage` reads the
                // real number), and the projectile removes itself.
                if (context.Me == null)
                    break;
                GameObject me = context.Me;
                double blast = spec.AmountNode != null
                    ? context.Evaluate(spec.AmountNode).AsNumber()
                    : spec.HasNumber ? spec.Number : context.ReadMy("blast").AsNumber();
                if (blast <= 0)
                    blast = DefaultBlast;
                // `explode cross <n>`: the Bomberman grid blast — cell flames stopped by walls
                // and crates (EventRuntime.Arcade). The plain radius form below is unchanged.
                if (spec.CrossBlast)
                {
                    ExecuteBomberBlast(context, me, blast);
                    break;
                }
                Vector3 at = me.transform.position;
                GameObject template = GameObject.Find("Explosion");
                if (template != null)
                {
                    GameObject blastClone = Misty.Object.Instantiate(template, at, me.transform.rotation);
                    MarkSpawnedRoot(blastClone, "Explosion", SaveSpawned.KindClone);
                }
                EmitShotSound("explosion", at);
                for (int s = 0; s < Sheets.Count; s++)
                {
                    SheetInstance other = Sheets[s];
                    if (!Alive(other) || other.Actor == null || other.Actor == me)
                        continue;
                    // Don't chain-react through the rest of a spread or other projectiles.
                    if (context.Sheet.Variables != null &&
                        context.Sheet.Variables.HasLocal(other.Actor, "BulletSpeed"))
                        continue;
                    if (World.Distance(me, other.Actor) > blast)
                        continue;
                    other.PushQueue.Enqueue(new PushSignal
                    {
                        Kind = TriggerKind.MessageArrives,
                        Name = "damage",
                        Other = me,
                    });
                }
                Misty.Object.Destroy(me);
                spawnedRoots.Forget(me);
                break;
            }
            case ActionVerb.Crouch:
                SetCrouch(context, true);
                break;
            case ActionVerb.Stand:
                SetCrouch(context, false);
                break;
            case ActionVerb.ToggleCrouch:
                SetCrouch(context, context.Sheet == null || !context.Sheet.Crouched);
                break;
            case ActionVerb.AimDownSights:
                SetAiming(context, true);
                break;
            case ActionVerb.StopAiming:
                SetAiming(context, false);
                break;
            case ActionVerb.Sprint:
                SetPace(context, true);
                break;
            case ActionVerb.Walk:
                SetPace(context, false);
                break;
            case ActionVerb.ToggleSprint:
                SetPace(context, context.Sheet == null || !context.Sheet.Sprinting);
                break;
            case ActionVerb.Push:
            {
                // `push <thing> <direction> [strength <value>] [for <s> seconds]` — the direction is
                // the target's, the strength defaults to Flax's nudge, and `for` keeps the shove
                // going so a knockback is visible instead of a single frame.
                GameObject target = ResolveActor(context, spec.Thing);
                if (target == null)
                {
                    if (warnedActions.Add("push:" + spec.Thing))
                        Debug.Log("EventRuntime: I couldn't find \"" + spec.Thing + "\" to push.");
                    break;
                }
                double strength = spec.AmountNode != null
                    ? context.Evaluate(spec.AmountNode).AsNumber()
                    : spec.HasNumber ? spec.Number : PushDefaultStrength;
                ApplyPush(target, spec.Dir, strength, Misty.Time.deltaTime);
                if (spec.Duration > 0.0)
                {
                    // A second push on the same body replaces the first, so re-triggering a hit
                    // cannot stack two shoves.
                    for (int i = pushes.Count - 1; i >= 0; i--)
                        if (ReferenceEquals(pushes[i].Target, target))
                            pushes.RemoveAt(i);
                    pushes.Add(new OngoingPush
                    {
                        Target = target,
                        Dir = spec.Dir,
                        Strength = strength,
                        Remaining = spec.Duration,
                    });
                }
                break;
            }
            case ActionVerb.Climb:
            {
                // `climb <thing>` / `climb down <thing>` (Flax `StartClimb`): take hold of a ladder
                // and own the body — X/Z pinned to it, Y driven — until `stop climbing` or the end of
                // the ladder's span. A second `climb` replaces the first, as Flax's table does.
                if (context.Sheet == null || context.Me == null)
                {
                    if (warnedActions.Add("climb:nome"))
                        Debug.Log("EventRuntime: climb needs to run on an actor's sheet — the global Game sheet has nothing to climb with.");
                    break;
                }
                GameObject ladder = ResolveActor(context, spec.Thing);
                if (ladder == null)
                {
                    if (warnedActions.Add("climb:" + spec.Thing))
                        Debug.Log("EventRuntime: I couldn't find the ladder \"" + spec.Thing + "\" to climb.");
                    break;
                }
                double climbSpeed = spec.AmountNode != null
                    ? context.Evaluate(spec.AmountNode).AsNumber()
                    : spec.HasNumber ? spec.Number : Climb.DefaultSpeed;
                float ladderY = ladder.transform.position.y;
                context.Sheet.Climb = new ClimbState
                {
                    Ladder = ladder,
                    Speed = Climb.Pace(climbSpeed),
                    Direction = spec.Dir == "down" ? -1 : 1,
                    Bottom = ladderY,
                    Top = ladderY + Climb.Height(LocalNumber(context, Climb.HeightVariable, 0.0)),
                };
                // The climb owns X/Z and drives Y, so a wander leg would fight it for the body.
                ClearWander(context.Sheet);
                break;
            }
            case ActionVerb.StopClimbing:
                StopClimb(context.Sheet);
                break;
            case ActionVerb.Grab:
            {
                // `grab <thing>` (Flax `PhysicsGrab.Grab`): hold a dynamic body in front of the acting
                // actor until `stop grabbing`, until it is torn past `my GrabBreak`, or until one of
                // the pair leaves the scene. Every refusal warns once and changes nothing.
                if (context.Sheet == null || context.Me == null)
                {
                    if (warnedActions.Add("grab:nome"))
                        Debug.Log("EventRuntime: grab needs to run on an actor's sheet — the global Game sheet has no body to hold with.");
                    break;
                }
                GameObject held = ResolveActor(context, spec.Thing);
                if (held == null)
                {
                    if (warnedActions.Add("grab:" + spec.Thing))
                        Debug.Log("EventRuntime: I couldn't find \"" + spec.Thing + "\" to grab.");
                    break;
                }
                if (ReferenceEquals(held, context.Me))
                {
                    if (warnedActions.Add("grab:self"))
                        Debug.Log("EventRuntime: \"" + context.Me.name + "\" can't grab itself.");
                    break;
                }
                Rigidbody body = held.GetComponent<Rigidbody>();
                if (body == null)
                {
                    if (warnedActions.Add("grab:nobody:" + held.name))
                        Debug.Log("EventRuntime: \"" + held.name + "\" isn't a physics body — grab a crate, not a wall (it needs a Rigidbody).");
                    break;
                }
                if (body.isKinematic)
                {
                    if (warnedActions.Add("grab:kinematic:" + held.name))
                        Debug.Log("EventRuntime: \"" + held.name + "\" is kinematic, so no force moves it — clear Is Kinematic on its Rigidbody to grab it.");
                    break;
                }
                SheetInstance holder = HolderOf(body);
                if (holder != null && holder.Actor != context.Me)
                {
                    string who = holder.Actor != null ? holder.Actor.name : "another actor";
                    if (warnedActions.Add("grab:taken:" + held.name))
                        Debug.Log("EventRuntime: \"" + held.name + "\" is already held by \"" + who + "\".");
                    break;
                }
                // One body at a time, the way Flax replaces a hold: the old one is released first.
                StopGrab(context.Sheet);
                context.Sheet.Grab = new GrabState
                {
                    Target = held,
                    Body = body,
                    Distance = GrabSpring.PositiveOr(
                        LocalNumber(context, GrabSpring.DistanceVariable, 0.0), GrabSpring.DefaultDistance),
                    Break = GrabSpring.PositiveOr(
                        LocalNumber(context, GrabSpring.BreakVariable, 0.0), GrabSpring.DefaultBreak),
                    Strength = GrabSpring.DefaultStrength,
                    Damping = GrabSpring.DefaultDamping,
                };
                WriteMirror(context, GrabSpring.Variable, ValueBox.OfText(held.name));
                // A held body is the actor's business now: a wander leg would walk it out of reach.
                ClearWander(context.Sheet);
                break;
            }
            case ActionVerb.StopGrab:
                StopGrab(context.Sheet);
                break;
            case ActionVerb.Wander:
            {
                // `wander speed <n> [duration <s>]` (Flax `ActionVerb.Wander`): start a leg; the
                // walking is one tick at a time in TickWander.
                GameObject me = context.Me;
                if (me == null || context.Sheet == null)
                {
                    if (warnedActions.Add("wander:nome"))
                        Debug.Log("EventRuntime: wander needs to run on an actor's sheet — the global Game sheet has no body to walk.");
                    break;
                }
                double speed = spec.AmountNode != null
                    ? context.Evaluate(spec.AmountNode).AsNumber()
                    : spec.HasNumber ? spec.Number : Wanderer.DefaultSpeed;
                context.Sheet.Wander = Wanderer.Start(speed, spec.Duration);
                // A wander is a real move, so it ends `still` — and it drops any `goto` still in
                // progress, or the agent would keep walking to the old destination under the wander.
                context.Sheet.Still = false;
                context.Sheet.FaceTarget = null;
                context.Sheet.TurnTarget = null;
                StopAgent(me, false);
                break;
            }
            case ActionVerb.Still:
            {
                // `still` (Flax `ActionVerb.Still`): stop wandering, halt any walk, and keep facing the
                // nearest Player — an explicit `face Player` later just replaces this tracker.
                GameObject me = context.Me;
                if (me == null || context.Sheet == null)
                {
                    if (warnedActions.Add("still:nome"))
                        Debug.Log("EventRuntime: still needs to run on an actor's sheet — the global Game sheet has no body to park.");
                    break;
                }
                context.Sheet.Wander = null;
                context.Sheet.Still = true;
                context.Sheet.FaceTarget = NearestPlayer(me);
                context.Sheet.TurnTarget = null;
                StopAgent(me, true);
                ClearVehicle(context.Sheet);
                break;
            }
            case ActionVerb.PlayAnimation:
                // `play anim "<name>"` / `loop anim "<name>"`: an Animator state when the
                // target has an Animator, else the named legacy Animation clip. The play is
                // recorded with its backend so `when anim ...` polls read the right engine.
                ExecutePlayAnimation(context, spec);
                break;
            case ActionVerb.StopAnimation:
                ExecuteStopAnimation(context, spec);
                break;
            case ActionVerb.SetAnimSpeed:
                ExecuteSetAnimSpeed(context, spec);
                break;
            case ActionVerb.SetRootMotion:
                ExecuteSetRootMotion(context, spec);
                break;
            case ActionVerb.PlayParticle:
            {
                ParticleSystem ps = FindParticle(context, spec.Thing);
                if (ps != null)
                    ps.Play();
                else if (warnedActions.Add("particle:" + spec.Thing))
                    Debug.Log("EventRuntime: no ParticleSystem for play particle \"" + spec.Thing + "\" — add a ParticleSystem named \"" + spec.Thing + "\" under this actor (or a scene actor of that name)");
                break;
            }
            case ActionVerb.StopParticle:
            {
                ParticleSystem ps = FindParticle(context, spec.Thing);
                if (ps != null)
                    ps.Stop();
                else if (warnedActions.Add("particle-stop:" + spec.Thing))
                    Debug.Log("EventRuntime: no ParticleSystem for stop particle \"" + spec.Thing + "\"");
                break;
            }
            case ActionVerb.SetLightIntensity:
            {
                Light light = FindLight(context.Me);
                if (light == null)
                {
                    if (warnedActions.Add("light-intensity"))
                        Debug.Log("EventRuntime: no Light on \"" + (context.Me != null ? context.Me.name : "?") + "\" for set light intensity — add a Light on this actor or a child");
                    break;
                }
                if (!spec.HasNumber)
                {
                    if (warnedActions.Add("light-intensity-non"))
                        Debug.Log("EventRuntime: set light intensity needs a number — like \"set light intensity to 2\"");
                    break;
                }
                light.intensity = (float)spec.Number;
                break;
            }
            case ActionVerb.SetLightRange:
            {
                Light light = FindLight(context.Me);
                if (light == null)
                {
                    if (warnedActions.Add("light-range"))
                        Debug.Log("EventRuntime: no Light on \"" + (context.Me != null ? context.Me.name : "?") + "\" for set light range");
                    break;
                }
                if (!spec.HasNumber)
                {
                    if (warnedActions.Add("light-range-non"))
                        Debug.Log("EventRuntime: set light range needs a number — like \"set light range to 10\"");
                    break;
                }
                light.range = (float)spec.Number;
                break;
            }
            case ActionVerb.SetLightColor:
            {
                Light light = FindLight(context.Me);
                if (light == null)
                {
                    if (warnedActions.Add("light-color"))
                        Debug.Log("EventRuntime: no Light on \"" + (context.Me != null ? context.Me.name : "?") + "\" for set light color");
                    break;
                }
                if (!TryParseColor(spec.Thing, out Color parsed))
                {
                    if (warnedActions.Add("light-color-parse:" + spec.Thing))
                        Debug.Log("EventRuntime: couldn't parse \"" + spec.Thing + "\" as a light color — use \"r g b\" or \"r g b a\" with 0-1 floats");
                    break;
                }
                light.color = parsed;
                break;
            }
            case ActionVerb.EnableLight:
            case ActionVerb.DisableLight:
            case ActionVerb.ToggleLight:
            {
                Light light = FindLight(context.Me);
                if (light == null)
                {
                    if (warnedActions.Add("light-toggle"))
                        Debug.Log("EventRuntime: no Light on \"" + (context.Me != null ? context.Me.name : "?") + "\" for " + spec.Verb.ToString().ToLowerInvariant());
                    break;
                }
                if (spec.Verb == ActionVerb.EnableLight)
                    light.enabled = true;
                else if (spec.Verb == ActionVerb.DisableLight)
                    light.enabled = false;
                else
                    light.enabled = !light.enabled;
                break;
            }
            case ActionVerb.Hide:
            case ActionVerb.Show:
            {
                GameObject go = ResolveActor(context, spec.Thing);
                if (go != null)
                    go.SetActive(spec.Verb == ActionVerb.Show);
                break;
            }
            case ActionVerb.ShowGroup:
            case ActionVerb.HideGroup:
                SetGroupVisible(spec.Thing, spec.Verb == ActionVerb.ShowGroup);
                break;
            case ActionVerb.Toggle:
            {
                GameObject go = ResolveActor(context, spec.Thing);
                if (go == null)
                    break;
                Text text = go.GetComponent<Text>();
                if (text != null)
                {
                    text.enabled = !text.enabled;
                    break;
                }
                go.SetActive(!go.activeSelf);
                break;
            }
            case ActionVerb.ShowText:
            {
                GameObject label = FindGameText(context);
                if (label == null)
                {
                    if (warnedActions.Add("showtext"))
                        Debug.Log("EventRuntime: \"show text\" needs an actor named \"GameText\" with a Text component (or a Text on this sheet's actor)");
                    break;
                }
                Text text = label.GetComponent<Text>();
                if (text != null)
                {
                    if (!label.activeSelf)
                        label.SetActive(true);
                    text.enabled = true;
                    if (!string.IsNullOrEmpty(spec.Thing))
                        text.text = spec.Thing;
                }
                break;
            }
            case ActionVerb.HideText:
            {
                GameObject label = FindGameText(context);
                if (label == null)
                {
                    if (warnedActions.Add("hidetext"))
                        Debug.Log("EventRuntime: \"hide text\" needs an actor named \"GameText\" with a Text component");
                    break;
                }
                Text text = label.GetComponent<Text>();
                if (text != null)
                    text.enabled = false;
                break;
            }
            case ActionVerb.Set:
            case ActionVerb.Add:
                break;
            case ActionVerb.Print:
                if (spec.PrintParts != null)
                {
                    // `print "Score " + my Score`: each part read live, concatenated as text.
                    var text = new System.Text.StringBuilder();
                    foreach (ValueNode part in spec.PrintParts)
                        text.Append(context.Evaluate(part).AsText());
                    Debug.Log(text.ToString());
                }
                else
                {
                    Debug.Log(spec.Thing);
                }
                break;
            case ActionVerb.Watch:
            {
                // `watch <value>`: log only on change (first sight announces the starting
                // value). The change table lives on the sheet, keyed by the written words,
                // so identical watch lines share one entry — they read the same value anyway.
                ValueBox value = spec.AmountNode != null
                    ? context.Evaluate(spec.AmountNode)
                    : ValueBox.OfNumber(spec.Number);
                Dictionary<string, ValueBox> seen = context.Sheet != null ? context.Sheet.WatchLast : null;
                bool changed = seen == null || !seen.TryGetValue(spec.Thing, out ValueBox previous) ||
                               !ValueBox.Same(previous, value);
                if (seen != null)
                    seen[spec.Thing] = ValueBox.Copy(value);
                if (changed)
                    Debug.Log("watch " + spec.Thing + " = " + value.AsText());
                break;
            }
            case ActionVerb.SetBestScore:
            {
                // `set best score to <var>`: the `BestScore` global only rises, so the first
                // write always records (unset best reads as no best yet) and later writes
                // need to beat it. `when new high score` polls the rise.
                ValueBox candidate = spec.AmountNode != null
                    ? context.Evaluate(spec.AmountNode)
                    : ValueBox.OfNumber(spec.Number);
                EventVariables vars = context.Sheet != null ? context.Sheet.Variables : null;
                if (vars != null)
                {
                    double best = vars.HasGlobal("BestScore")
                        ? vars.GetGlobal("BestScore").AsNumber()
                        : double.MinValue;
                    double score = candidate.AsNumber();
                    if (score > best)
                        vars.SetGlobal("BestScore", ValueBox.OfNumber(score));
                }
                break;
            }
            case ActionVerb.SetLocal:
            {
                // `set local <name> to <value>`: this run's scratch table only — never the
                // sheet store, so nothing leaks into locals/globals or the save.
                ValueBox value = spec.AmountNode != null
                    ? context.Evaluate(spec.AmountNode)
                    : ValueBox.OfNumber(spec.Number);
                if (context.Scratch == null)
                    context.Scratch = new Dictionary<string, ValueBox>();
                context.Scratch[EventContext.ScratchKey(spec.Thing)] = ValueBox.Copy(value);
                break;
            }
            case ActionVerb.DebugSight:
                // `debug sight ...` / `debug post ...`: the editor-play overlay. It records what
                // the sheet asked for; the tick draws it (EventRuntime.Sight.cs).
                SetSightDebug(context, spec);
                break;
            case ActionVerb.DebugOff:
                if (context.Me != null)
                    Sight.Clear(context.Me);
                break;
            case ActionVerb.Use:
                DoUse(context, spec);
                break;
            case ActionVerb.LoadScene:
                SceneManager.LoadScene(spec.Thing);
                break;
            case ActionVerb.RestartScene:
                if (string.IsNullOrEmpty(SceneName))
                {
                    if (warnedActions.Add("restart-noname"))
                        Debug.Log("EventRuntime: restart scene needs EventManager.SceneName set in the Inspector");
                }
                else
                    SceneManager.LoadScene(SceneName);
                break;
            case ActionVerb.Quit:
                Misty.Application.Quit();
                break;
            case ActionVerb.SpawnScene:
            case ActionVerb.AddScene:
                if (!string.IsNullOrEmpty(spec.Thing))
                {
                    // A loaded scene keeps its authored layout: Misty's SceneManager hands back no
                    // scene object, so there is nothing here to slide along a forward axis.
                    if (spec.HasSpawnOffset && spec.AmountNode == null && spec.SpawnOffset != 0 &&
                        warnedActions.Add("spawnscene-offset:" + spec.Thing))
                        Debug.Log("EventRuntime: `spawn scene` loads a scene where it was authored — an `offset` has no single body to move, so it is ignored");
                    SceneManager.LoadScene(spec.Thing, LoadSceneMode.Additive);
                }
                else if (warnedActions.Add("spawnscene-noname"))
                    Debug.Log("EventRuntime: spawn/add scene needs a name — like \"add scene \\\"HUD\\\"\"");
                break;
            case ActionVerb.UnloadScene:
                if (!string.IsNullOrEmpty(spec.Thing))
                    SceneManager.UnloadSceneAsync(spec.Thing);
                else if (warnedActions.Add("unloadscene-noname"))
                    Debug.Log("EventRuntime: unload scene needs a name — like \"unload scene \\\"HUD\\\"\"");
                break;
            case ActionVerb.MovePlatform:
            {
                GameObject go = ResolveActor(context, spec.Thing);
                if (go == null)
                {
                    if (warnedActions.Add("moveplatform:" + spec.Thing))
                        Debug.Log("EventRuntime: moveplatform target not found: \"" + spec.Thing + "\"");
                    break;
                }
                if (!spec.HasNumber || spec.Duration <= 0)
                {
                    if (warnedActions.Add("moveplatform-non"))
                        Debug.Log("EventRuntime: moveplatform needs a distance and a positive time — like \"moveplatform Plat1 x 200 in 2\"");
                    break;
                }
                for (int i = platforms.Count - 1; i >= 0; i--)
                    if (ReferenceEquals(platforms[i].Subject, go))
                        platforms.RemoveAt(i);
                platforms.Add(new PlatformState
                {
                    Subject = go,
                    Axis = string.IsNullOrEmpty(spec.Dir) ? "x" : spec.Dir.ToLowerInvariant(),
                    Distance = spec.Number,
                    Duration = spec.Duration,
                    Easing = string.IsNullOrEmpty(spec.Easing) ? "linear" : spec.Easing,
                    Start = go.transform.position,
                    Phase = 0.0,
                });
                break;
            }
            case ActionVerb.Animate:
            {
                GameObject go = ResolveActor(context, spec.Thing);
                if (go == null)
                {
                    if (warnedActions.Add("animate:" + spec.Thing))
                        Debug.Log("EventRuntime: animate target not found: \"" + spec.Thing + "\"");
                    break;
                }
                if (!spec.HasNumber || spec.Duration <= 0)
                {
                    if (warnedActions.Add("animate-non"))
                        Debug.Log("EventRuntime: animate needs a value and a positive time — like \"animate Door rotate y 90 over 1\"");
                    break;
                }
                for (int i = animStates.Count - 1; i >= 0; i--)
                    if (ReferenceEquals(animStates[i].Subject, go))
                        animStates.RemoveAt(i);
                animStates.Add(new AnimState
                {
                    Subject = go,
                    Rotate = string.Equals(spec.To, "rotate", System.StringComparison.OrdinalIgnoreCase),
                    Axis = string.IsNullOrEmpty(spec.Dir) ? "y" : spec.Dir.ToLowerInvariant(),
                    Value = spec.Number,
                    Duration = spec.Duration,
                    Easing = string.IsNullOrEmpty(spec.Easing) ? "linear" : spec.Easing,
                    StartPos = go.transform.position,
                    Elapsed = 0.0,
                    PrevEased = 0.0,
                });
                break;
            }
            case ActionVerb.CameraFollow:
            {
                // `camera follows <thing>` (60d): the offset is the shot the scene authored, captured
                // now, and the tick eases the camera into it. Following releases the snap and the
                // aim, and gives the camera back from free-pan mode. While split camera is on, a
                // Player1 / Player2 sheet's verb drives that player's own view.
                GameObject target = ResolveActor(context, spec.Thing);
                Camera cam = CameraFor(context);
                CameraState owners = OwnersFor(context);
                if (target != null)
                {
                    CameraPoint offset = spec.HasOffset
                        ? new CameraPoint(spec.OffsetX, spec.OffsetY, spec.OffsetZ)
                        : cam != null
                            ? new CameraPoint(cam.transform.position.x - target.transform.position.x,
                                cam.transform.position.y - target.transform.position.y,
                                cam.transform.position.z - target.transform.position.z)
                            : CameraPoint.Zero;
                    // `at height <n>` / `depth <n>` (round 2 §10.5): each named axis replaces
                    // its component of the offset above; depth is metres behind the target.
                    if (spec.HasFollowHeight)
                        offset.Y = spec.FollowHeight;
                    if (spec.HasFollowDepth)
                        offset.Z = -spec.FollowDepth;
                    owners.Follow(target, offset);
                    DisarmFreeCamera(context);
                }
                break;
            }
            case ActionVerb.CameraLooksAt:
            {
                GameObject target = ResolveActor(context, spec.Thing);
                Camera cam = CameraFor(context);
                if (target != null)
                {
                    // The aim keeps tracking each tick and releases a follow; it also stops free pan.
                    OwnersFor(context).LookAt(target);
                    if (cam != null)
                        cam.transform.LookAt(target.transform.position);
                    DisarmFreeCamera(context);
                }
                break;
            }
            case ActionVerb.CameraAt:
            {
                // `camera at <thing>` keeps a live aim next to the snap, and uses the authored top-down
                // offset and pitch so a snapped shot matches the follow framing (the source's rule).
                GameObject target = ResolveActor(context, spec.Thing);
                Camera cam = CameraFor(context);
                if (target != null)
                {
                    EventVariables globals = sheetsControllerVariables;
                    double height = CameraRig.ReadGlobal(globals, CameraFraming.HeightVariable, 0);
                    double depth = CameraRig.ReadGlobal(globals, CameraFraming.DepthVariable, 0);
                    double pitch = CameraFraming.ClampPitch(
                        CameraRig.ReadGlobal(globals, CameraFraming.PitchVariable, CameraFraming.DefaultPitch));
                    OwnersFor(context).SnapTo(target, new CameraPoint(0, height, depth));
                    if (cam != null)
                        cam.transform.rotation = Quaternion.Euler((float)pitch, 0f, 0f);
                    DisarmFreeCamera(context);
                }
                break;
            }
            case ActionVerb.CameraSwitch:
            {
                // Single-view switch: split camera is turned off first so the switched camera
                // owns the whole screen.
                EndSplitCamera(true);
                GameObject target = ResolveActor(context, spec.Thing);
                Camera next = target != null ? target.GetComponent<Camera>() : null;
                if (next != null)
                {
                    Camera cur = Camera.main;
                    if (cur != null && cur != next)
                        cur.enabled = false;
                    next.enabled = true;
                    // The switched camera is fully in control: every target goes (source rule).
                    CameraOwners.Release();
                }
                break;
            }
            case ActionVerb.CameraFree:
                // `camera free` releases every target and arms the rig: height and depth from now on.
                // The RTS free camera is one view, so it turns split camera off first.
                EndSplitCamera(true);
                CameraOwners.Release();
                ArmCameraRig();
                break;
            case ActionVerb.CameraSplit:
                SetupSplitCamera(context, spec.Dir != "horizontal");
                break;
            case ActionVerb.CameraSplitOff:
                EndSplitCamera(true);
                break;
            case ActionVerb.ZoomCamera:
            {
                if (freeCameraArmed)
                {
                    // Armed, zoom scales the camera's height and depth, never the field of view.
                    // Positive moves closer; `camera zoom in` / `out` step by ZoomStep.
                    double zoom = freeZoom;
                    if (spec.HasNumber)
                        zoom = CameraRig.ZoomBy(zoom, spec.Number);
                    else if (spec.Dir == "out")
                        zoom = CameraRig.ZoomedOut(zoom);
                    else
                        zoom = CameraRig.ZoomedIn(zoom);
                    freeZoom = zoom;
                    break;
                }
                Camera cam = CameraFor(context);
                if (cam != null)
                {
                    if (spec.Dir == "in")
                        cam.fieldOfView -= 5f;
                    else if (spec.Dir == "out")
                        cam.fieldOfView += 5f;
                    else if (spec.HasNumber)
                        cam.fieldOfView -= (float)spec.Number;
                    if (cam.fieldOfView < 10f) cam.fieldOfView = 10f;
                    if (cam.fieldOfView > 120f) cam.fieldOfView = 120f;
                }
                break;
            }
            case ActionVerb.PanCamera:
            {
                if (freeCameraArmed)
                {
                    // Armed, a pan moves the rig's focus, or the rig would undo it next tick. A bare
                    // `pan camera left` moves a tenth of a second's worth, as the source does.
                    if (!CameraRig.TryDirection(spec.Dir, out double dirX, out double dirZ))
                        break;
                    double distance = spec.HasNumber ? spec.Number : CameraRig.DefaultPanSpeed / 10.0;
                    CameraRig.Step(freePanX, freePanZ, dirX, dirZ, distance,
                        out double x, out double z);
                    freePanX = x;
                    freePanZ = z;
                    break;
                }
                Camera cam = CameraFor(context);
                if (cam != null)
                {
                    Vector3 d = spec.Dir == "left" ? Vector3.left : spec.Dir == "right" ? Vector3.right : spec.Dir == "forward" ? Vector3.forward : Vector3.back;
                    double amount = spec.HasNumber ? spec.Number : 1.0;
                    cam.transform.position += d * (float)amount;
                }
                break;
            }
            case ActionVerb.Damage:
                ExecuteDamage(context, spec);
                break;
            case ActionVerb.DamageArea:
                ExecuteDamageArea(context, spec);
                break;
            case ActionVerb.Aim:
                ExecuteAim(context, spec);
                break;
            case ActionVerb.CancelAim:
                ExecuteCancelAim(context);
                break;
            case ActionVerb.SpawnLoot:
                ExecuteLoot(context, spec, false);
                break;
            case ActionVerb.RollLoot:
                ExecuteLoot(context, spec, true);
                break;
            case ActionVerb.Tween:
                StartTween(context, spec);
                break;
            case ActionVerb.Cast:
                ExecuteCast(context, spec);
                break;
            case ActionVerb.SpendSkillPoint:
                ExecuteSpendSkillPoint(context, spec);
                break;
            case ActionVerb.ResetSkills:
                ExecuteResetSkills(context);
                break;
            case ActionVerb.PutOnCooldown:
            {
                // `put "stim" on cooldown for 10 seconds` (38d): one shared named timer, the
                // same table `cast` and `reload` use. A body is needed, so a global sheet is told
                // once instead of silently timing nothing.
                if (string.IsNullOrEmpty(spec.Thing))
                    break;
                if (context.Me == null)
                {
                    if (warnedActions.Add("put cooldown"))
                        Debug.Log("EventRuntime: `put … on cooldown` needs an actor — run it on the unit's own sheet.");
                    break;
                }
                double seconds = spec.AmountNode != null
                    ? context.Evaluate(spec.AmountNode).AsNumber()
                    : spec.HasNumber ? spec.Number : 0;
                if (seconds < 0)
                    seconds = 0;
                Timers.Start(context.Me, spec.Thing, seconds);
                break;
            }
            case ActionVerb.ShakeCamera:
                StartCameraShake(context, spec);
                break;
            default:
                if (warnedActions.Add(spec.Leftover))
                    Debug.Log("EventRuntime: action not supported yet: " + spec.Leftover);
                break;
        }
    }
}
