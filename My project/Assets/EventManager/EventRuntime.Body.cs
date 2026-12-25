using System;
using Game;
using Misty;

/// <summary>
/// The body verbs (section 63 step 3): push physics, crouch and pace, stamina, climb, grab, warp, nearest/face/wall, wander and still, then the air, jump and landing half with its constants. Moved unchanged from EventRuntime.cs.
/// </summary>
public partial class EventRuntime
{
    /// <summary>
    /// One tick of a push, in the target's own frame (Flax `FlaxActions.Movement.ApplyPush`): a
    /// dynamic body takes an impulse, anything else is stepped along by speed × dt so a `for`
    /// duration keeps moving it.
    /// </summary>
    private static void ApplyPush(GameObject target, string direction, double strength, double deltaTime)
    {
        if (target == null)
            return;
        Vector3 dir = PushDirection(target, direction);
        if (dir.sqrMagnitude < 1e-8f)
            return;
        Rigidbody body = target.GetComponent<Rigidbody>();
        if (body != null)
            body.AddForce(dir * (float)strength, ForceMode.Impulse);
        else
            target.transform.position += dir * (float)(strength * deltaTime);
    }

    /// <summary>An authored direction read against the target's own facing — `push other back`
    /// shoves the victim behind itself, not away from the pusher.</summary>
    private static Vector3 PushDirection(GameObject target, string direction)
    {
        Transform t = target.transform;
        switch (string.IsNullOrEmpty(direction) ? "" : direction.ToLowerInvariant())
        {
            case "forward":
                return t.forward;
            case "back":
            case "backward":
                return -t.forward;
            case "left":
                return -t.right;
            case "right":
                return t.right;
            case "up":
                return Vector3.up;
            case "down":
                return Vector3.down;
            default:
                return Vector3.zero;
        }
    }

    private void TickPushes(double delta)
    {
        if (pushes.Count == 0)
            return;
        for (int i = pushes.Count - 1; i >= 0; i--)
        {
            OngoingPush push = pushes[i];
            if (push.Target == null)
            {
                pushes.RemoveAt(i);
                continue;
            }
            ApplyPush(push.Target, push.Dir, push.Strength, delta);
            push.Remaining -= delta;
            if (push.Remaining <= 0.0)
                pushes.RemoveAt(i);
        }
    }

    /// <summary>Writes one of the mirrored state variables (`my Stance`, `my Sprinting`) onto the
    /// acting actor — the spellings Flax sheets read, so a ported gate keeps working.</summary>
    private static void WriteMirror(EventContext context, string name, ValueBox value)
    {
        if (context == null || context.Me == null || context.Sheet == null || context.Sheet.Variables == null)
            return;
        context.Sheet.Variables.SetLocal(context.Me, name, value);
    }

    /// <summary>`crouch` / `stand` / `toggle crouch`: the sheet's posture, mirrored into `my Stance`
    /// as Flax does. The body itself is <see cref="TickStances"/>: it shortens the actor's own
    /// <c>CharacterController</c> and lowers the camera child, and puts both back on `stand`.</summary>
    private static void SetCrouch(EventContext context, bool crouched)
    {
        if (context.Sheet == null || context.Sheet.Crouched == crouched)
            return;
        // A duct holds the posture (62f): standing up inside a shaft would push the body through the
        // roof, so `stand` warns once and changes nothing until the crawl is over.
        if (!crouched && context.Runtime != null && context.Me is GameObject blockedBody &&
            context.Runtime.IsVentLocked(blockedBody))
        {
            context.Runtime.WarnVentLock(blockedBody);
            return;
        }
        // Headroom (Flax `Stance.CanStand`): a solid lid just over the crouched body would push the
        // head through it, so `stand` warns once and stays down until the body moves clear — the
        // same refusal a duct makes, from the scene itself rather than from a volume.
        if (!crouched && context.Runtime != null && context.Me is GameObject liddedBody &&
            !context.Runtime.HasHeadroom(liddedBody))
        {
            context.Runtime.WarnNoHeadroom(liddedBody);
            return;
        }
        context.Sheet.Crouched = crouched;
        WriteMirror(context, StanceVariable, ValueBox.OfText(crouched ? "crouch" : "stand"));
    }

    /// <summary>`sprint` / `walk` / `toggle sprint` (Flax <c>SetPace</c>): a pace, not a move — every
    /// `move` the sheet writes simply runs faster. `sprint` is refused while `my Stamina` is empty,
    /// and using any pace word is what lets the runtime manage the pool from then on.</summary>
    private static void SetPace(EventContext context, bool sprint)
    {
        if (context.Sheet == null)
            return;
        context.Sheet.UsesPace = true;
        if (sprint && StaminaOf(context, out double stamina) && stamina <= 0.0)
            return;
        if (context.Sheet.Sprinting == sprint)
            return;
        context.Sheet.Sprinting = sprint;
        WriteMirror(context, SprintingVariable, ValueBox.OfNumber(sprint ? 1 : 0));
    }

    /// <summary>The actor's `my Stamina`, when it declared one. False means "no pool" — a sheet
    /// with no stamina variable sprints for free.</summary>
    private static bool StaminaOf(EventContext context, out double stamina)
    {
        stamina = 0.0;
        if (context.Sheet == null || context.Sheet.Variables == null || context.Me == null ||
            !context.Sheet.Variables.HasLocal(context.Me, StaminaVariable))
            return false;
        stamina = context.Sheet.Variables.GetLocal(context.Me, StaminaVariable).AsNumber();
        return true;
    }

    /// <summary>The multiplier a sprint asks for: `my SprintSpeed`, else 2, never below 1 — so a
    /// sheet cannot use a fractional sprint to creep (Flax <c>Sprint.SpeedFactor</c>).</summary>
    private static double SprintSpeedFactor(EventContext context)
    {
        if (context.Sheet == null || context.Sheet.Variables == null || context.Me == null ||
            !context.Sheet.Variables.HasLocal(context.Me, SprintSpeedVariable))
            return SprintDefaultSpeed;
        return SprintFactor(context.ReadMy(SprintSpeedVariable).AsNumber());
    }

    /// <summary>The multiplier an authored `my SprintSpeed` produces — pure, so the floor and the
    /// default can be checked without a scene (Flax <c>Sprint.SpeedFactor</c>).</summary>
    public static double SprintFactor(double authored)
        => Math.Max(SprintMinSpeed, authored > 0.0 ? authored : SprintDefaultSpeed);

    /// <summary>
    /// One tick of a stamina pool (Flax <c>Sprint.Tick</c>): sprinting while the body actually moves
    /// drains, everything else refills, and the result clamps to 0..<paramref name="max"/> (a
    /// non-positive max means the default pool). Pure, so the economy is checkable without a scene.
    /// </summary>
    public static double StaminaTick(double stamina, bool sprinting, bool moving, double max, double delta)
    {
        double ceiling = max > 0.0 ? max : SprintDefaultStamina;
        double value = Math.Max(0.0, Math.Min(ceiling, stamina));
        if (delta <= 0.0)
            return value;
        if (sprinting && moving)
            value -= SprintDrainPerSecond * delta;
        else
            value += SprintRegenPerSecond * delta;
        return Math.Max(0.0, Math.Min(ceiling, value));
    }

    /// <summary>Everything that scales a `move` speed: the stance (a crouch halves it) times the
    /// pace (a sprint multiplies it) times any active aug's own multiplier (Flax
    /// <c>PaceSpeedFactor</c>), so a crouched sprint is 0.5 × 2 and no word can cheat another.</summary>
    private float PaceSpeedFactor(EventContext context, GameObject subject)
    {
        if (context.Sheet == null || subject == null || subject != context.Me)
            return 1f;
        float factor = 1f;
        if (context.Sheet.Crouched)
            factor *= (float)CrouchSpeedFactor;
        if (context.Sheet.Sprinting)
            factor *= (float)SprintSpeedFactor(context);
        factor *= (float)AugSpeedFactor(subject);
        return factor;
    }

    private const string StanceVariable = "Stance";
    private const string SprintingVariable = "Sprinting";
    private const string StaminaVariable = "Stamina";
    private const string SprintSpeedVariable = "SprintSpeed";
    private const string MaxStaminaVariable = "MaxStamina";

    /// <summary>
    /// One tick of every sheet's `my Stamina` pool (Flax `FlaxActions.Body.StepSprint` over
    /// `Sprint.Tick`): sprinting while the body actually moves drains 50/s, everything else refills
    /// 16/s, clamped to `my MaxStamina` (default 100), and an empty pool drops the sheet back to
    /// `walk`. Only a sheet that used a pace word is touched, and only if it declared a pool — an
    /// NPC with no `my Stamina` sprints for free, and a sheet keeping its own counter is left alone.
    /// </summary>
    private void TickStamina(double delta)
    {
        if (delta <= 0.0)
            return;
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (!Alive(sheet) || !sheet.UsesPace || sheet.Variables == null)
                continue;
            GameObject actor = sheet.Actor;
            Vector3 position = actor.transform.position;
            bool moving = sheet.PaceMark.HasValue &&
                          (position - sheet.PaceMark.Value).magnitude > (float)SprintMovedEpsilon;
            sheet.PaceMark = position;
            if (!sheet.Variables.HasLocal(actor, StaminaVariable))
                continue;
            double stamina = sheet.Variables.GetLocal(actor, StaminaVariable).AsNumber();
            double max = sheet.Variables.HasLocal(actor, MaxStaminaVariable)
                ? sheet.Variables.GetLocal(actor, MaxStaminaVariable).AsNumber()
                : SprintDefaultStamina;
            double value = StaminaTick(stamina, sheet.Sprinting, moving, max, delta);
            if (Math.Abs(value - stamina) > 1e-9)
                sheet.Variables.SetLocal(actor, StaminaVariable, ValueBox.OfNumber(value));
            if (sheet.Sprinting && value <= 0.0)
            {
                // Out of breath: back to a walk, so holding the key cannot keep the sprint up on
                // the trickle that refills it.
                sheet.Sprinting = false;
                sheet.Variables.SetLocal(actor, SprintingVariable, ValueBox.OfNumber(0));
            }
        }
    }

    /// <summary>The engine's own liveness test — a destroyed or unloaded object converts to false, so
    /// a ladder or a held crate that leaves the scene ends the hold instead of throwing on the next
    /// transform read.</summary>
    private static bool Present(Misty.Object o) => o;

    /// <summary>One of the acting actor's own variables as a number, or <paramref name="fallback"/> when
    /// the sheet never wrote it — the shape `my LadderHeight` / `my GrabDistance` take.</summary>
    private static double LocalNumber(EventContext context, string name, double fallback)
    {
        if (context == null || context.Sheet == null || context.Sheet.Variables == null || context.Me == null ||
            !context.Sheet.Variables.HasLocal(context.Me, name))
            return fallback;
        return context.Sheet.Variables.GetLocal(context.Me, name).AsNumber();
    }

    /// <summary>
    /// Let go of the ladder (Flax `StopClimb`): forget the climb, and put a dynamic body at rest so the
    /// climb pace cannot carry into the fall. A climber that was not climbing is a quiet no-op, so a
    /// key release can always say `stop climbing`.
    /// </summary>
    private static void StopClimb(SheetInstance sheet)
    {
        if (sheet == null || sheet.Climb == null)
            return;
        sheet.Climb = null;
        GameObject actor = sheet.Actor;
        Rigidbody body = actor != null ? actor.GetComponent<Rigidbody>() : null;
        if (body != null && !body.isKinematic)
            body.velocity = Vector3.zero;
    }

    /// <summary>`stop grabbing` (Flax `StopGrab`): let go, clear `my Grabbed`, and leave the body's
    /// gravity alone so it falls. A holder that grabbed nothing is a quiet no-op.</summary>
    private static void StopGrab(SheetInstance sheet)
    {
        if (sheet == null || sheet.Grab == null)
            return;
        sheet.Grab = null;
        if (sheet.Variables != null && sheet.Actor != null)
            sheet.Variables.SetLocal(sheet.Actor, GrabSpring.Variable, ValueBox.OfText(""));
    }

    /// <summary>The sheet already holding this body, if any — one crate, one pair of hands.</summary>
    private SheetInstance HolderOf(Rigidbody body)
    {
        if (body == null)
            return null;
        for (int s = 0; s < Sheets.Count; s++)
            if (Sheets[s] != null && Sheets[s].Grab != null && ReferenceEquals(Sheets[s].Grab.Body, body))
                return Sheets[s];
        return null;
    }

    /// <summary>
    /// Drops every hold this actor takes part in — as the holder, or as the body itself — because a
    /// warp is one jump a spring cannot follow (Flax `ForgetGrab`).
    /// </summary>
    private void ForgetGrab(GameObject subject)
    {
        if (subject == null)
            return;
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (sheet == null || sheet.Grab == null)
                continue;
            if (ReferenceEquals(sheet.Actor, subject) || ReferenceEquals(sheet.Grab.Target, subject))
                StopGrab(sheet);
        }
    }

    /// <summary>
    /// One tick of every climb (Flax `FlaxActions.Step`'s ladder block): hold the climber on the
    /// ladder's axis and drive its height at the climb pace, then let go at the end it was travelling
    /// toward. Flax moves the CharacterController when the climber has one and writes the position
    /// otherwise; this engine has no CharacterController, so the write is the whole climb.
    /// </summary>
    private void TickClimbs(double delta)
    {
        if (delta <= 0.0)
            return;
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (!Alive(sheet) || sheet.Climb == null)
                continue;
            ClimbState climb = sheet.Climb;
            if (!Present(climb.Ladder))
            {
                StopClimb(sheet);
                continue;
            }
            Transform climber = sheet.Actor.transform;
            double y = Climb.Step(climber.position.y, climb.Bottom, climb.Top, climb.Speed,
                climb.Direction, delta);
            Vector3 ladderSpot = climb.Ladder.transform.position;
            climber.position = new Vector3(ladderSpot.x, (float)y, ladderSpot.z);
            if (Climb.Finished(y, climb.Bottom, climb.Top, climb.Direction))
                StopClimb(sheet);
        }
    }

    /// <summary>
    /// One tick of every hold (Flax `StepGrabs`). The hold point is the holder's position plus its
    /// forward times the grab distance, at the holder's own height; the force is the spring's answer
    /// on each axis (plus the lift that cancels gravity on Y) times the body's mass, through
    /// `AddForce(ForceMode.Force)`. The hold ends here when the body is torn past `my GrabBreak` or
    /// either end of it goes away, and the warning says which, because a crate that silently stopped
    /// following is the one failure a sheet cannot see.
    /// </summary>
    private void TickGrabs(double delta)
    {
        if (delta <= 0.0)
            return;
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (!Alive(sheet) || sheet.Grab == null)
                continue;
            GrabState grab = sheet.Grab;
            if (!Present(grab.Body) || !Present(grab.Target))
            {
                StopGrab(sheet);
                continue;
            }
            Transform holder = sheet.Actor.transform;
            Vector3 holdPoint = holder.position + holder.forward * (float)grab.Distance;
            Vector3 bodyPosition = grab.Body.position;
            Vector3 offset = bodyPosition - holdPoint;
            if (GrabSpring.IsBroken(offset.x, offset.y, offset.z, grab.Break))
            {
                string name = grab.Target != null && grab.Target.name.Length > 0
                    ? grab.Target.name
                    : grab.Body.name;
                if (warnedActions.Add("grabbreak:" + sheet.Actor.name))
                    Debug.Log("EventRuntime: \"" + sheet.Actor.name + "\" let go of \"" + name +
                        "\" — it was torn more than " + grab.Break.ToString("0.##") + " m away.");
                StopGrab(sheet);
                continue;
            }
            Vector3 velocity = grab.Body.velocity;
            double ax = GrabSpring.Acceleration(bodyPosition.x, velocity.x, holdPoint.x, grab.Strength, grab.Damping);
            double az = GrabSpring.Acceleration(bodyPosition.z, velocity.z, holdPoint.z, grab.Strength, grab.Damping);
            double ay = GrabSpring.Acceleration(bodyPosition.y, velocity.y, holdPoint.y, grab.Strength, grab.Damping)
                      + GrabSpring.GravityCompensation(Physics.gravity.y);
            grab.Body.AddForce(new Vector3((float)ax, (float)ay, (float)az) * grab.Body.mass, ForceMode.Force);
        }
    }

    /// <summary>`wander` and `still` are two halves of one mode pair: a real move ends both
    /// (Flax <c>Wanderer.Clear</c>), so a sheet can switch between them freely.</summary>
    private static void ClearWander(SheetInstance sheet)
    {
        if (sheet == null)
            return;
        sheet.Wander = null;
        sheet.Still = false;
        sheet.FaceTarget = null;
        sheet.TurnTarget = null;
        sheet.WalkTarget = null;
        sheet.WalkUsesAgent = false;
        sheet.WalkStarted = false;
    }

    /// <summary>
    /// Drops the walk an actor's NavMeshAgent was already following, which is what `wander` and
    /// `still` both need beyond touching `isStopped`. Without the `ResetPath` an actor caught
    /// mid-`goto` keeps walking toward its old destination while the wander also displaces its
    /// position, so the two orders fight over the body.
    ///
    /// <paramref name="stop"/> then decides what the agent does next: true parks it (`still`), false
    /// clears the stopped flag so the body can be walked again.
    /// </summary>
    private static void StopAgent(GameObject actor, bool stop)
    {
        NavMeshAgent agent = actor != null ? actor.GetComponent<NavMeshAgent>() : null;
        if (agent == null)
            return;
        agent.ResetPath();
        if (stop)
            agent.isStopped = true;
        else if (agent.isStopped)
            agent.isStopped = false;
    }

    /// <summary>
    /// The warp `teleport` and `respawn at` share (Flax `TeleportSubject`). A warp is one jump no
    /// spring or path can follow, so every ongoing move for the body is dropped first: its agent's
    /// path and walk, a climb, a wander, a face tracker, the shoves still pushing it, and anything
    /// it was holding (or a crate it was holding it). Its scripted fall and the `my Jumps` count
    /// are cleared, and a dynamic body is put at rest before the position is written. Health,
    /// state and animation stay the sheet's business, exactly as in Flax.
    /// </summary>
    private void Warp(SheetInstance sheet, GameObject actor, Vector3 position)
    {
        if (actor == null)
            return;
        StopAgent(actor, false);
        for (int i = pushes.Count - 1; i >= 0; i--)
            if (ReferenceEquals(pushes[i].Target, actor))
                pushes.RemoveAt(i);
        if (sheet != null)
        {
            StopClimb(sheet);
            ClearWander(sheet);
            ClearVehicle(sheet);
            sheet.Airborne = false;
            sheet.AirVelocity = 0f;
            sheet.AirDrift = Vector3.zero;
            sheet.AirCarryX = 0f;
            sheet.AirCarryZ = 0f;
            sheet.AirCarryFrame = int.MinValue;
            sheet.FallVelocity = 0f;
            sheet.JumpsSpent = 0;
        }
        ForgetGrab(actor);
        Rigidbody body = actor.GetComponent<Rigidbody>();
        if (body != null && !body.isKinematic)
        {
            body.velocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }
        actor.transform.position = position;
    }

    /// <summary>The nearest actor tagged `Player`, or null — what `still` faces when the sheet names
    /// nobody (Flax resolves `nearest Player`).</summary>
    internal GameObject NearestPlayer(GameObject me)
    {
        if (me == null)
            return null;
        GameObject best = null;
        double bestDistance = double.MaxValue;
        Vector3 here = me.transform.position;
        foreach (object candidate in World.Actors())
        {
            GameObject go = candidate as GameObject;
            if (go == null || go == me || !World.HasTag(go, "Player"))
                continue;
            double distance = (go.transform.position - here).magnitude;
            if (distance >= bestDistance)
                continue;
            bestDistance = distance;
            best = go;
        }
        return best;
    }

    /// <summary>Turn a body to walk along a flat heading, the way `goto ... facing forward` does — a
    /// wanderer that slides sideways reads as a bug.</summary>
    private static void FaceHeading(GameObject actor, Vector3 heading)
    {
        if (actor == null)
            return;
        Vector3 flat = new Vector3(heading.x, 0f, heading.z);
        if (flat.sqrMagnitude < 1e-8f)
            return;
        actor.transform.rotation = Quaternion.LookRotation(flat.normalized);
    }

    /// <summary>The ground point under the middle of the view (plane y = 0), the stable origin
    /// `look at there from camera` measures its heading from. Zero when the scene has no camera.</summary>
    private static Vector3 CameraGroundPoint()
    {
        Camera cam = MistyWorld.PointerCamera != null ? MistyWorld.PointerCamera() : Camera.main;
        if (cam == null)
            return Vector3.zero;
        return CameraGroundPoint(cam.transform.position, cam.transform.forward);
    }

    /// <summary>Where a view ray from <paramref name="position"/> along <paramref name="forward"/>
    /// meets the plane y = 0. Pure, so the `from camera` origin can be checked without a scene.</summary>
    public static Vector3 CameraGroundPoint(Vector3 position, Vector3 forward)
    {
        float t = Math.Abs(forward.y) > 0.0001f ? -position.y / forward.y : 0f;
        if (t < 0f)
            t = 0f;
        return new Vector3(position.x + forward.x * t, 0f, position.z + forward.z * t);
    }

    /// <summary>The flat heading `look at <target>` turns the body along: from <paramref name="fromPoint"/>
    /// when `from` was given (the camera ground point for `from camera`), else from the body itself.
    /// Pure, so the `from` origin can be checked without a scene.</summary>
    public static Vector3 LookAtHeading(Vector3 target, Vector3 actorPosition, bool fromGiven, Vector3 fromPoint)
    {
        Vector3 origin = fromGiven ? fromPoint : actorPosition;
        Vector3 heading = target - origin;
        heading.y = 0f;
        return heading;
    }

    /// <summary>
    /// True when something solid that is not this actor sits within <paramref name="distance"/> along
    /// the heading. A transform move ignores colliders, so a wanderer would otherwise walk into a
    /// wall — and a body inside geometry loses line of sight, which reads as "the guard can't see
    /// me" (Flax's `WanderBlocked`).
    /// </summary>
    private static bool WallAheadOf(GameObject actor, Vector3 heading, float distance)
    {
        if (actor == null || distance <= 0f)
            return false;
        Vector3 flat = new Vector3(heading.x, 0f, heading.z);
        if (flat.sqrMagnitude < 1e-8f)
            return false;
        flat = flat.normalized;
        if (!Physics.Raycast(actor.transform.position, flat, out RaycastHit hit, distance))
            return false;
        Transform hitTransform = hit.transform;
        for (Transform t = hitTransform; t != null; t = t.parent)
            if (t.gameObject == actor)
                return false; // its own collider, or a child's
        return true;
    }

    /// <summary>
    /// One tick of `wander` and `still` (Flax `StepWanderers`): a wandering actor walks its leg's
    /// heading and turns to face it, taking a fresh random heading when the leg runs out or a wall is
    /// in the way; a still actor stands where it is and keeps facing its target.
    /// </summary>
    private void TickWander(double delta)
    {
        if (delta <= 0.0)
            return;
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (!Alive(sheet))
                continue;
            GameObject actor = sheet.Actor;
            if (sheet.Wander != null)
            {
                WanderLeg leg = sheet.Wander;
                // Time the leg first, so an expired one is replaced before this tick's heading is read.
                Wanderer.Advance(leg, delta);
                double step = leg.Speed * delta;
                Vector3 heading = Wanderer.Direction(leg.AngleDegrees);
                if (WallAheadOf(actor, heading, (float)(step + Wanderer.ProbeMargin)))
                {
                    // A wall in front ends the leg instead of walking through it. Turn to face the new
                    // heading only when it is walkable: turning on every blocked tick is what makes a
                    // body pinned to a wall spin in place.
                    leg.AngleDegrees = Wanderer.RandomAngle();
                    heading = Wanderer.Direction(leg.AngleDegrees);
                    if (!WallAheadOf(actor, heading, (float)(step + Wanderer.ProbeMargin)))
                        FaceHeading(actor, heading);
                    continue;
                }
                // The axis freeze is a walking rule, so a wandering body obeys it too (62f): a leg
                // that points only along a frozen axis stands still instead of sliding.
                if (WalkHeading(sheet, heading * (float)step, out Vector3 walked))
                    actor.transform.position += walked;
                FaceHeading(actor, heading);
                continue;
            }
            // `turn toward <thing> [at <deg/s>]` (optional transform task convenience): yaw and pitch
            // step toward the target through the pure TurnToward rule, up to the sheet's rate. One
            // slot with the face tracker, so `turn toward` owns the rotation while it is set.
            if (sheet.TurnTarget != null)
            {
                if (!Present(sheet.TurnTarget))
                {
                    sheet.TurnTarget = null; // the actor it was turning toward left the scene
                    continue;
                }
                Transform body = actor.transform;
                double rate = sheet.TurnRate > 0 ? sheet.TurnRate : TurnToward.DefaultRate;
                Vector3 angles = body.eulerAngles;
                if (TurnToward.Step(body.position, sheet.TurnTarget.transform.position,
                        angles.y, angles.x, rate, delta, out double turnYaw, out double turnPitch))
                    body.eulerAngles = new Vector3((float)turnPitch, (float)turnYaw, angles.z);
                continue;
            }
            // The face tracker is its own thing, the way Flax's ongoing face move is: it runs while
            // the actor stands (after `still`) and after `face <thing>`, whether or not it is still,
            // and whichever word wrote it last owns it.
            if (sheet.FaceTarget != null)
            {
                if (!Present(sheet.FaceTarget))
                {
                    sheet.FaceTarget = null; // the actor it was turning toward left the scene
                    continue;
                }
                Vector3 d = sheet.FaceTarget.transform.position - actor.transform.position;
                d.y = 0f;
                if (d.sqrMagnitude > 1e-6f)
                    FaceHeading(actor, d.normalized);
            }
        }
    }

    // The jump and air numbers each sheet may change with its own `my` variables; the fallbacks
    // are the Flax constants in AirMotion (3.5 m/s take-off, 0.2 floor, 2.2 wall push, 3 m/s carry
    // cap, one-frame carry window, 9.81 m/s² gravity).
    private const string JumpStrengthVariable = "JumpStrength";
    private const string JumpMinVariable = "JumpMin";
    private const string WallJumpPushVariable = "WallJumpPush";
    private const string JumpCarryMaxVariable = "JumpCarryMax";
    private const string JumpCarryWindowVariable = "JumpCarryWindow";
    private const string GravityVariable = "Gravity";

    /// <summary>One `my` number on this actor, or the fallback when it is unset or unusable.</summary>
    private static double ActorSetting(EventContext context, string name, double fallback)
        => Setting(context != null ? context.Sheet : null, context != null ? context.Me : null, name, fallback);

    private static double Setting(SheetInstance sheet, GameObject actor, string name, double fallback)
    {
        if (sheet == null || sheet.Variables == null || actor == null ||
            !sheet.Variables.HasLocal(actor, name))
            return fallback;
        return AirMotion.Setting(sheet.Variables.GetLocal(actor, name).AsNumber(), fallback);
    }

    /// <summary>`my Jumps` when the sheet never set one, and the blast radius when neither the
    /// qualifier nor `my blast` gives one (Flax <c>DefaultJumps</c> / 150 cm).</summary>
    private const int DefaultJumps = 1;
    private const double DefaultBlast = 1.5;

    /// <summary>Default gap at which `when me touches wall` counts as contact (m): just outside the
    /// body, so a projectile registers the wall where it visually meets it. Authored `by &lt;d&gt;`
    /// overrides it.</summary>
    private const double WallContactMargin = 0.15;

    /// <summary>Default reach at which `when me overlaps &lt;thing&gt;` counts as an overlap (m) — the
    /// same clearance the `me is touching` condition uses, but measured in 3-D so a body flying
    /// over another does not overlap it. Authored `by &lt;d&gt;` overrides it.</summary>
    private const double OverlapDistance = 0.5;

    /// <summary>How far ahead `bounce` looks for the surface (m) and how far clear of it the
    /// projectile steps, so the next tick is not still touching it — Flax's 120 cm and 8 cm.</summary>
    private const float BounceProbe = 1.2f;
    private const double BounceStep = 0.08;

    /// <summary>
    /// `me is airborne` — a take-off still in flight, or nothing solid underfoot (Flax's
    /// `Altitude > 0 || !IsOnGround`). `me is on ground` is its negation, so a sheet can never
    /// see both true at once, which the old plain ground ray allowed on a jump's first frames.
    /// </summary>
    public static bool IsAirborne(EventContext context)
    {
        if (context == null || context.Me == null)
            return false;
        if (context.Sheet != null && context.Sheet.Airborne)
            return true;
        return context.Runtime == null || !context.Runtime.World.IsOnGround(context.Me);
    }

    private void TickAir(SheetInstance sheet)
    {
        // Nothing in flight — the common case for every sheet on the ground, and the reason the
        // per-frame body lookup below is only paid by an actor that is actually jumping.
        if (!sheet.Airborne || sheet.Actor == null)
            return;
        Rigidbody body = sheet.Actor.GetComponent<Rigidbody>();
        if (body != null)
        {
            // The body's own gravity does the falling; the flag only says a take-off is in
            // flight. Touching down hands the `my Jumps` back, and nothing else clears it — the
            // same lifetime Flax's jump flag has.
            if (body.velocity.y <= 0.05f && World.IsOnGround(sheet.Actor))
                Land(sheet);
            return;
        }
        CharacterController controller = sheet.Actor.GetComponent<CharacterController>();
        if (controller != null)
        {
            // A controller carries no gravity of its own: step the arc through it, so the rise and
            // the fall stop on a floor or a ceiling instead of passing through them. `AirGroundY`
            // is the safety net for a scene with no collider ground — the body comes back to the
            // height it took off from rather than sinking through the map.
            float move = Misty.Time.deltaTime;
            double gravity = Setting(sheet, sheet.Actor, GravityVariable, AirMotion.Gravity);
            sheet.AirVelocity = (float)AirMotion.VelocityAfter(sheet.AirVelocity, move, gravity);
            // The rise, the fall and the fixed carry travel in one step: a pure sideways step
            // would let the controller snap the body back to the floor and cancel the jump.
            controller.Move(new Vector3(sheet.AirDrift.x * move,
                sheet.AirVelocity * move, sheet.AirDrift.z * move));
            Vector3 at = sheet.Actor.transform.position;
            if (at.y < sheet.AirGroundY)
            {
                at.y = sheet.AirGroundY;
                sheet.Actor.transform.position = at;
                sheet.AirVelocity = 0f;
                Land(sheet);
                return;
            }
            if (AirMotion.TouchesDown(sheet.AirVelocity, controller.isGrounded))
                Land(sheet);
            return;
        }
        float dt = Misty.Time.deltaTime;
        sheet.AirVelocity -= (float)Setting(sheet, sheet.Actor, GravityVariable, AirMotion.Gravity) * dt;
        Vector3 p = sheet.Actor.transform.position;
        p.y += sheet.AirVelocity * dt;
        p += sheet.AirDrift * dt;
        if (sheet.AirVelocity < 0f && p.y <= sheet.AirGroundY)
        {
            p.y = sheet.AirGroundY;
            sheet.AirVelocity = 0f;
            sheet.AirDrift = Vector3.zero;
            sheet.AirCarryX = 0f;
            sheet.AirCarryZ = 0f;
            Land(sheet);
        }
        sheet.Actor.transform.position = p;
    }

    /// <summary>
    /// Moves one body by one displacement: through its <c>CharacterController</c> when it has one,
    /// so a wall stops the step and a floor holds the feet, and by a plain transform write when it
    /// has none (Flax's transform move). A walk that goes into a dynamic body shoves it, because a
    /// controller passes through dynamic bodies. True when the body actually moved.
    /// </summary>
    internal static bool StepBody(GameObject actor, Vector3 step)
    {
        if (actor == null)
            return false;
        CharacterController controller = actor.GetComponent<CharacterController>();
        if (controller == null)
        {
            actor.transform.position += step;
            return true;
        }
        Vector3 before = actor.transform.position;
        controller.Move(step);
        ShoveTouchedBodies(actor, controller, step);
        return (actor.transform.position - before).sqrMagnitude > 1e-10f;
    }

    /// <summary>
    /// The shove a walk gives the dynamic bodies it runs into (see <see cref="BodyPush"/>). Misty's
    /// controller casts skip dynamic bodies, so it walks through a crate and the physics solver
    /// never gets the overlap that pushed the crate. Every non-kinematic body inside the
    /// controller's own capsule takes the walker's pace along the walk, so the crate rides ahead of
    /// the player. Only a body in front of the walk is shoved, so a crate beside or behind the player
    /// is left alone, and a crate already moving that way faster is left alone too.
    /// </summary>
    private static void ShoveTouchedBodies(GameObject actor, CharacterController controller, Vector3 step)
    {
        float delta = Misty.Time.deltaTime;
        if (actor == null || delta <= 0f)
            return;
        double walkSpeed = new Vector3(step.x, 0f, step.z).magnitude / delta;
        if (!BodyPush.CanShove(walkSpeed))
            return;
        float radius = controller.radius > 0.01f ? controller.radius : 0.3f;
        float half = Math.Max(radius, controller.height * 0.5f);
        Vector3 centre = actor.transform.position + controller.center;
        Vector3 lower = centre + Vector3.up * -(half - radius);
        Vector3 upper = centre + Vector3.up * (half - radius);
        Collider[] touched = Physics.OverlapCapsule(lower, upper, radius + BodyPush.Reach);
        for (int i = 0; i < touched.Length; i++)
        {
            Rigidbody body = touched[i].attachedRigidbody;
            if (body == null || body.isKinematic || body.gameObject == actor)
                continue;
            Vector3 offset = body.position - actor.transform.position;
            if (!BodyPush.IsAhead(step.x, step.z, offset.x, offset.z))
                continue;
            Vector3 velocity = body.velocity;
            BodyPush.Shove(step.x, step.z, walkSpeed, velocity.x, velocity.z, out double x, out double z);
            if (Math.Abs(x - velocity.x) < 1e-6 && Math.Abs(z - velocity.z) < 1e-6)
                continue;
            body.velocity = new Vector3((float)x, velocity.y, (float)z);
        }
    }

    /// <summary>
    /// Gravity for the body a <c>CharacterController</c> carries. Misty's controller adds no
    /// gravity of its own and the `move` words only walk the ground plane, so without this tick a
    /// player who steps off a ledge stays in the air. It serves one thing: a controller body that
    /// a take-off, a flight height or physics does not already own. It reads the ground with the
    /// same probe `me is on ground` uses, so the fall and the `jump` gate agree.
    /// </summary>
    private void TickFalls(double delta)
    {
        if (delta <= 0.0)
            return;
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (sheet == null || !Alive(sheet) || sheet.Actor == null)
                continue;
            GameObject actor = sheet.Actor;
            if (sheet.Airborne || actor.GetComponent<Rigidbody>() != null)
                continue;
            CharacterController controller = actor.GetComponent<CharacterController>();
            if (controller == null)
                continue;
            // A body held at a flight height owns its own Y, and so does a sheet that flies.
            if (IsAltitudePinned(actor) || Altitude.HeightOf(sheet.Variables, actor) != null)
                continue;
            // A climb, a duct and a grab each move the body themselves: the climb writes the
            // climber's height on the ladder, the duct clamps the crawling body, and the grab
            // pulls the held body to the hold point. The fall stands down and its speed restarts
            // from rest, so letting go never slams the body with speed it built while a ladder or
            // a duct held it.
            if (AirMotion.MoveOwnsY(sheet.Climb != null, IsInVent(actor), HeldByGrab(actor)))
            {
                sheet.FallVelocity = 0f;
                continue;
            }
            if (World.IsOnGround(actor))
            {
                sheet.FallVelocity = 0f;
                continue;
            }
            double gravity = Setting(sheet, actor, GravityVariable, AirMotion.Gravity);
            sheet.FallVelocity = (float)AirMotion.FallSpeed(sheet.FallVelocity, delta, gravity);
            controller.Move(new Vector3(0f, sheet.FallVelocity * (float)delta, 0f));
        }
    }

    /// <summary>True when another sheet's `grab` drags this body, so a fall must leave its height
    /// to the hold spring.</summary>
    private bool HeldByGrab(GameObject actor)
    {
        if (actor == null)
            return false;
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (sheet == null || sheet.Grab == null)
                continue;
            Rigidbody held = sheet.Grab.Body;
            if (held != null && held.gameObject == actor)
                return true;
        }
        return false;
    }

    /// <summary>Back on solid ground: the take-off ends and `my Jumps` comes back (Flax clears
    /// <c>JumpsSpent</c> on landing and on standing).</summary>
    private static void Land(SheetInstance sheet)
    {
        sheet.Airborne = false;
        sheet.JumpsSpent = 0;
    }

    /// <summary>
    /// The strength for one take-off: the spec's own number or variable, else Flax's default, and
    /// never below the floor. `jump strength <n>` does not store anything for the next jump — it
    /// takes off at <n> (Flax `PhysicsMovement.JumpVelocity`).
    /// </summary>
    private static double TakeOffStrength(EventContext context, ActionSpec spec)
    {
        bool requested = spec.AmountNode != null || spec.HasNumber;
        double strength = spec.AmountNode != null
            ? context.Evaluate(spec.AmountNode).AsNumber()
            : spec.Number;
        return AirMotion.JumpStrength(strength, requested,
            ActorSetting(context, JumpStrengthVariable, AirMotion.DefaultJump),
            ActorSetting(context, JumpMinVariable, AirMotion.MinJump));
    }

    /// <summary>`my Jumps` — take-offs allowed between landings — else Flax's default of one.</summary>
    private static int ConfiguredJumps(EventContext context)
    {
        if (context.Me == null || context.Sheet == null || context.Sheet.Variables == null)
            return DefaultJumps;
        if (!context.Sheet.Variables.HasLocal(context.Me, "Jumps"))
            return DefaultJumps;
        return Math.Max(0, (int)Math.Floor(context.ReadMy("Jumps").AsNumber()));
    }

    /// <summary>
    /// Shared take-off for `jump`, `jump again` and `wall jump`: a dynamic body gets the vertical
    /// speed (and the wall push, when there is one) with its X/Z replaced only for a push; an
    /// actor with no body runs the scripted arc, which owns Y alone — Flax drops the wall push for
    /// a bodyless actor rather than inventing horizontal motion it cannot sweep.
    /// </summary>
    private void TakeOff(EventContext context, double strength, double pushX, double pushZ)
    {
        SheetInstance sheet = context.Sheet;
        bool push = Math.Abs(pushX) > 1e-6 || Math.Abs(pushZ) > 1e-6;
        Rigidbody body = context.Me.GetComponent<Rigidbody>();
        if (body != null)
        {
            Vector3 v = body.velocity;
            body.velocity = new Vector3(push ? (float)pushX : v.x, (float)strength, push ? (float)pushZ : v.z);
        }
        else
        {
            sheet.AirVelocity = (float)strength;
            sheet.AirGroundY = context.Me.transform.position.y;
        }
        // One fixed hop: only a walk the body is doing now (a held key this tick or the tick
        // before) gives the hop its heading, kept for the whole flight so a held key cannot
        // stretch the jump. A walk from a key that came up is stale and carries nothing, so a
        // jump after pressing A and letting go goes straight up; a second take-off in the air
        // keeps the drift the first one already has.
        double authoredWindow = LocalNumber(context, JumpCarryWindowVariable, AirMotion.CarryWindow);
        if (AirMotion.CarryFresh(Misty.Time.frameCount, sheet.AirCarryFrame,
                AirMotion.WindowSetting(authoredWindow, AirMotion.CarryWindow)))
        {
            sheet.AirDrift = new Vector3(sheet.AirCarryX, 0f, sheet.AirCarryZ);
            sheet.AirCarryX = 0f;
            sheet.AirCarryZ = 0f;
            sheet.AirCarryFrame = int.MinValue;
        }
        else if (!sheet.Airborne)
        {
            sheet.AirDrift = Vector3.zero;
        }
        sheet.Airborne = true;
        // A jump owns the body's motion until it lands, so a wander leg would be walking it
        // sideways mid-air — drop it. Flax does not clear a wander on take-off; this is the same
        // rule its moves follow (a real move ends the leg), applied to a launch as well.
        ClearWander(sheet);
    }
}
