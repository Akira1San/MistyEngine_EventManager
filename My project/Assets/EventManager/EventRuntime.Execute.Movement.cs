using System;
using Game;
using Misty;

/// <summary>
/// Movement verbs (section 63 follow-up): move, stop, turn, face, goto, warp, jump, stance,
/// pace, push, climb, grab, wander, platform and scale.
/// </summary>
public partial class EventRuntime
{
    private void ExecuteMovement(EventContext context, ActionSpec spec)
    {
        switch (spec.Verb)
        {
            case ActionVerb.Move:
            {
                GameObject go = ResolveActor(context, spec.Thing);
                if (go == null)
                    break;
                Vector3 dir = DirVector(spec.Dir);
                // `Move Relative To Camera` (60d): the four planar words follow the view's heading
                // instead of the body's facing, so A/D strafe. Up/down and other words keep the
                // actor-relative answer.
                Camera view = Camera.main;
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
                    ? ValueEvaluator.Evaluate(spec.AmountNode, context.Resolve).AsNumber()
                    : spec.Number;
                Vector3 stepTo = go.transform.position + dir * (float)pace * speedFactor * Misty.Time.deltaTime;
                // Terrain (22b): a unit never moves onto ground its own type cannot cross, so a
                // shore stops `move` as it stops an order walk.
                if (TerrainBlocksStep(context.Sheet != null ? context.Sheet.Variables : context.Variables, go, stepTo))
                    break;
                go.transform.position = stepTo;
                // A real move ends the wander and the still park (Flax `Wanderer.Clear`).
                ClearWander(context.Sheet);
                break;
            }
            case ActionVerb.StopMoving:
                // A real move ends the wander and the still park (Flax `Wanderer.Clear`).
                ClearWander(context.Sheet);
                break;
            case ActionVerb.Turn:
            {
                GameObject go = ResolveActor(context, spec.Thing);
                if (go == null)
                    break;
                float sign = spec.Dir == "left" ? -1f : 1f;
                go.transform.Rotate(0, sign * (float)spec.Number, 0);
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
                    // single snap too.
                    target = World.GroundPoint();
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
                    context.Sheet.FaceTarget = track && lookTarget != null ? lookTarget : null;
                Vector3 heading = target - me.transform.position;
                heading.y = 0f;
                if (heading.sqrMagnitude > 1e-6f)
                    FaceHeading(me, heading);
                break;
            }
            case ActionVerb.Goto:
            {
                GameObject me = context.Me;
                if (me == null)
                    break;
                Vector3 target;
                GameObject dest = null;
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
                }
                double speed = spec.AmountNode != null
                    ? ValueEvaluator.Evaluate(spec.AmountNode, context.Resolve).AsNumber()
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
                TakeOff(context, TakeOffStrength(context, spec), headingX * WallJumpPush, headingZ * WallJumpPush);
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
            case ActionVerb.Crouch:
                SetCrouch(context, true);
                break;
            case ActionVerb.Stand:
                SetCrouch(context, false);
                break;
            case ActionVerb.ToggleCrouch:
                SetCrouch(context, context.Sheet == null || !context.Sheet.Crouched);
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
                    ? ValueEvaluator.Evaluate(spec.AmountNode, context.Resolve).AsNumber()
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
                    ? ValueEvaluator.Evaluate(spec.AmountNode, context.Resolve).AsNumber()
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
                    ? ValueEvaluator.Evaluate(spec.AmountNode, context.Resolve).AsNumber()
                    : spec.HasNumber ? spec.Number : Wanderer.DefaultSpeed;
                context.Sheet.Wander = Wanderer.Start(speed, spec.Duration);
                // A wander is a real move, so it ends `still` — and it drops any `goto` still in
                // progress, or the agent would keep walking to the old destination under the wander.
                context.Sheet.Still = false;
                context.Sheet.FaceTarget = null;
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
                StopAgent(me, true);
                break;
            }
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
            default:
                break;
        }
    }
}
