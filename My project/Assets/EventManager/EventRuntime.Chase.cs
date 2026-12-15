using System;
using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// `move toward &lt;thing&gt; [speed &lt;n&gt;] [around walls] [facing forward]` (62f): the chase step
/// the word registry promised, and the caller of the two rules it was ported for
/// (<see cref="Separation"/> and <see cref="WallSteering"/>).
///
/// <b>Why a verb of its own:</b> `move` is one fixed step along a direction word, and a chase is
/// the opposite — the heading is recomputed from where the target stands this tick, the body is
/// probed for walls and for other bodies, and the step may bend around a corner. Reading
/// `toward` as a direction word is what made `move toward Player` walk the actor forward.
///
/// <b>What it does each tick:</b> takes the bearing to the target, optionally probes ahead and
/// asks <see cref="WallSteering"/> for a heading around the wall, bends that heading away from
/// any walking body it would stack on (<see cref="Separation"/>), then steps the body through
/// the same gate a `move` uses: the stance and sprint pace, the terrain marks, the axis freeze,
/// and the <c>CharacterController</c> that a wall stops. The walk ends one <i>ChaseArrive</i>
/// gap short of the target and never pushes into it, and a take-off owns the body, exactly as it
/// does for `move`.
///
/// <b>Not an order:</b> nothing is queued, no arrival trigger fires, and the chase lasts only as
/// long as the sheet keeps writing the line. A sheet that stops writing it leaves the body where
/// it stands, which is the same contract `move forward` has.
/// </summary>
public partial class EventRuntime
{
    /// <summary>Pace when neither `speed` nor `my Speed` gives one, m/s — the walk's own fallback.</summary>
    private const double ChaseDefaultSpeed = 1.0;

    /// <summary>How close counts as arrived, m: the chase stops stepping inside this gap.</summary>
    private const double ChaseArriveDistance = 0.05;

    /// <summary>How far around the chaser other bodies are looked for, beyond its own radius, m.</summary>
    private const float ChaseNeighbourReach = 0.6f;

    /// <summary>Half-width of a body with no controller to measure, m (the shove's own fallback).</summary>
    private const float ChaseBodyRadius = 0.3f;

    /// <summary>The chase's own wall memory, one state per actor (see <see cref="WallSteering"/>).</summary>
    private readonly WallSteering chaseSteering = new WallSteering();

    private void ChaseToward(EventContext context, ActionSpec spec)
    {
        GameObject me = context.Me;
        if (me == null)
        {
            if (warnedActions.Add("chase:nome"))
                Debug.Log("EventRuntime: `move toward` needs to run on an actor's sheet — the global Game sheet has no body to move.");
            return;
        }
        GameObject target = ResolveActor(context, spec.Thing);
        if (target == null)
        {
            if (warnedActions.Add("chase:" + spec.Thing))
                Debug.Log("EventRuntime: I couldn't find \"" + spec.Thing + "\" to walk toward.");
            return;
        }
        if (target == me)
            return;
        SheetInstance sheet = context.Sheet;
        // A take-off owns the body until it lands (the same rule `move` follows): a sideways step
        // mid-jump would be snapped back to the floor.
        if (sheet != null && sheet.Airborne)
            return;
        // A real move ends the wander and the still park (Flax `Wanderer.Clear`).
        ClearWander(sheet);

        Vector3 here = me.transform.position;
        Vector3 delta = target.transform.position - here;
        delta.y = 0f;
        float distance = delta.magnitude;
        if (distance <= (float)ChaseArriveDistance)
        {
            chaseSteering.Clear(me);
            return;
        }
        Vector3 bearing = delta / distance;

        double speed = spec.AmountNode != null
            ? ValueEvaluator.Evaluate(spec.AmountNode, context.Resolve).AsNumber()
            : spec.HasNumber ? spec.Number
            : context.Read(new VariableValue { Owner = "my", Name = "Speed" }).AsNumber();
        if (speed <= 0.0)
            speed = ChaseDefaultSpeed;
        // The stance and the sprint scale a chase exactly as they scale a walk (Flax
        // PaceSpeedFactor), so neither word cheats the other.
        double pace = speed * PaceSpeedFactor(context, me);
        float radius = BodyRadius(me);

        Vector3 heading = bearing;
        if (spec.AroundWalls)
        {
            Vector3 forward = new Vector3(me.transform.forward.x, 0f, me.transform.forward.z);
            if (forward.sqrMagnitude < 1e-8f)
                forward = bearing; // a body looking straight up has no flat facing to break a tie
            float probe = Math.Min(distance, (float)WallSteering.Probe + radius);
            bool directClear = !ChaseBlocked(me, target, bearing, probe, out Vector3 normal);
            var query = new SteerQuery
            {
                Actor = me,
                DeltaTime = Misty.Time.deltaTime,
                X = here.x,
                Z = here.z,
                ForwardX = forward.x,
                ForwardZ = forward.z,
                BearingX = bearing.x,
                BearingZ = bearing.z,
                DirectClear = directClear,
                HasHitNormal = !directClear,
                HitNormalX = normal.x,
                HitNormalZ = normal.z,
                // A fan ray is the same probe at the fan's own lookahead, so the corner is judged
                // by exactly what the straight probe judges.
                IsClear = deviation => !ChaseBlocked(me, target, RotateHeading(bearing, deviation),
                    (float)WallSteering.Lookahead + radius, out _),
                // "Stuck" means moving less than a quarter of what this pace should cover, so a
                // slow chaser is not called stuck just because its steps are short.
                MinStep = Math.Max(0.001, Math.Abs(pace) * Misty.Time.deltaTime * 0.25),
            };
            SteerChoice choice = chaseSteering.Step(query);
            if (choice.Steer)
                heading = new Vector3((float)choice.HeadingX, 0f, (float)choice.HeadingZ);
        }
        else
        {
            // A plain chase keeps no wall memory, so a later `around walls` starts fresh.
            chaseSteering.Clear(me);
        }

        // Two chasers that come close push each other sideways instead of stacking on one spot.
        // The push only bends the heading, so the chase still closes on the target.
        if (ChaseNeighbours(me, target, radius, out List<SeparationNeighbour> neighbours) &&
            Separation.Push(here.x, here.z, radius, neighbours, heading.x, heading.z,
                out double pushX, out double pushZ, out double weight))
        {
            Separation.BlendHeading(heading.x, heading.z, pushX, pushZ, weight,
                out double blendedX, out double blendedZ);
            heading = new Vector3((float)blendedX, 0f, (float)blendedZ);
        }

        Vector3 stepTo = here + heading * (float)pace * Misty.Time.deltaTime;
        // Terrain marks refuse the step as they refuse a walk, and the axis freeze drops it when
        // the heading points only along a frozen axis.
        if (TerrainBlocksStep(sheet != null ? sheet.Variables : context.Variables, me, stepTo))
            return;
        if (!WalkHeading(sheet, stepTo - here, out Vector3 walked))
            return;
        StepBody(me, walked);
        if (spec.Facing)
            FaceHeading(me, heading);
    }

    /// <summary>
    /// The chaser's own half-width, m: the controller's radius when it has one, so a box stops at
    /// a wall with its face instead of sinking half of itself in.
    /// </summary>
    private static float BodyRadius(GameObject actor)
    {
        CharacterController controller = actor != null ? actor.GetComponent<CharacterController>() : null;
        return controller != null && controller.radius > 0.01f ? controller.radius : ChaseBodyRadius;
    }

    /// <summary>A ground heading turned by a signed deviation in degrees (positive = right).</summary>
    private static Vector3 RotateHeading(Vector3 heading, double degrees)
    {
        Vector3 turned = Quaternion.Euler(0f, (float)degrees, 0f) * heading;
        turned.y = 0f;
        return turned;
    }

    /// <summary>
    /// True when world geometry sits along the heading within the distance. The chaser's own
    /// colliders, the target and every other walking body are passed over: the first is the body
    /// itself, the second is not a wall, and the third is what <see cref="Separation"/> handles.
    /// <paramref name="normal"/> is the face that blocked it, for the wall-tangent fallback.
    /// </summary>
    private static bool ChaseBlocked(GameObject me, GameObject target, Vector3 heading, float distance,
        out Vector3 normal)
    {
        normal = Vector3.up;
        if (me == null || distance <= 0f)
            return false;
        Vector3 flat = new Vector3(heading.x, 0f, heading.z);
        if (flat.sqrMagnitude < 1e-8f)
            return false;
        flat = flat.normalized;
        RaycastHit[] hits = Physics.RaycastAll(me.transform.position, flat, distance);
        for (int i = 0; i < hits.Length; i++)
        {
            Collider collider = hits[i].collider;
            if (collider == null)
                continue;
            GameObject body = collider.gameObject;
            if (IsUnder(body, me))
                continue;
            if (target != null && IsUnder(body, target))
                continue;
            if (collider.GetComponentInParent<CharacterController>() != null)
                continue;
            normal = hits[i].normal;
            return true;
        }
        return false;
    }

    /// <summary>True when <paramref name="body"/> is that actor or sits under it.</summary>
    private static bool IsUnder(GameObject body, GameObject root)
    {
        if (body == null || root == null)
            return false;
        for (Transform t = body.transform; t != null; t = t.parent)
            if (t.gameObject == root)
                return true;
        return false;
    }

    /// <summary>
    /// The walking bodies around the chaser, as the flat neighbours <see cref="Separation"/> reads.
    /// False when there are none, so a lone chaser allocates nothing. The target is not a
    /// neighbour: a chase must close on it, not step around it.
    /// </summary>
    private static bool ChaseNeighbours(GameObject me, GameObject target, float radius,
        out List<SeparationNeighbour> neighbours)
    {
        neighbours = null;
        if (me == null)
            return false;
        Collider[] around = Physics.OverlapSphere(me.transform.position, radius + ChaseNeighbourReach);
        for (int i = 0; i < around.Length; i++)
        {
            Collider collider = around[i];
            if (collider == null)
                continue;
            CharacterController other = collider.GetComponentInParent<CharacterController>();
            if (other == null || other.gameObject == me)
                continue;
            if (target != null && other.gameObject == target)
                continue;
            if (neighbours == null)
                neighbours = new List<SeparationNeighbour>();
            neighbours.Add(new SeparationNeighbour
            {
                X = other.transform.position.x,
                Z = other.transform.position.z,
                Radius = other.radius,
            });
        }
        return neighbours != null;
    }
}
