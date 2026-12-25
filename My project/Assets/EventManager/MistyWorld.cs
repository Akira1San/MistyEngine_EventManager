using System;
using System.Collections.Generic;
using Misty;

public class MistyWorld : IEventWorld
{
    private static readonly HashSet<string> warnedKeys = new HashSet<string>();
    private static readonly HashSet<string> warnedTags = new HashSet<string>();

    private static GameObject Go(object actor)
    {
        return actor as GameObject;
    }

    public bool IsKeyHeld(string key)
    {
        KeyCode code;
        if (!KeyNames.TryNormalize(key, out code))
        {
            if (warnedKeys.Add(key))
                Debug.LogWarning("MistyWorld: unknown key name \"" + key + "\"");
            return false;
        }
        return Input.GetKey(code);
    }

    public double Distance(object from, object to)
    {
        var a = Go(from);
        var b = Go(to);
        if (a == null || b == null)
            return double.MaxValue;
        return Vector3.Distance(a.transform.position, b.transform.position);
    }

    public double Distance2D(object from, object to)
    {
        var a = Go(from);
        var b = Go(to);
        if (a == null || b == null)
            return double.MaxValue;
        Vector3 pa = a.transform.position;
        Vector3 pb = b.transform.position;
        double dx = pa.x - pb.x;
        double dz = pa.z - pb.z;
        return Math.Sqrt(dx * dx + dz * dz);
    }

    public bool HasTag(object target, string tag)
    {
        var go = Go(target);
        return go != null && go.CompareTag(tag);
    }

    public string MaterialOf(object actor)
    {
        var go = Go(actor);
        if (go == null)
            return "";
        Collider[] colliders = CollectColliders(go);
        for (int i = 0; i < colliders.Length; i++)
        {
            if (colliders[i] == null)
                continue;
            PhysicMaterial material = colliders[i].sharedPhysicMaterial;
            if (material != null && !string.IsNullOrEmpty(material.name))
                return material.name;
        }
        return "";
    }

    public IReadOnlyList<object> ActorsNear(object actor, double radius)
    {
        var go = Go(actor);
        if (go == null || radius <= 0.0)
            return noActors;
        Collider[] hits = Physics.OverlapSphere(go.transform.position, (float)radius);
        var seen = new HashSet<GameObject>();
        var result = new List<object>();
        for (int i = 0; i < hits.Length; i++)
        {
            if (hits[i] == null)
                continue;
            GameObject hitGo = hits[i].gameObject;
            if (hitGo != null && seen.Add(hitGo))
                result.Add(hitGo);
        }
        return result;
    }

    public string NameOf(object actor)
    {
        var go = Go(actor);
        return go == null ? "" : go.name;
    }

    public bool IsTouching(object a, object b)
    {
        var ga = Go(a);
        var gb = Go(b);
        if (ga == null || gb == null)
            return false;
        Vector3 pa = ga.transform.position;
        // Centre distance misses every large target: a player standing anywhere on an
        // 8 m ground plane is metres from the plane actor's centre, so `touches` by
        // name or tag never fires except near the exact middle. When the target has
        // colliders, measure surface to surface in 3-D instead (the same surface idea
        // the `touches wall` probes use): a body 2 m above the plane is not touching
        // it, wherever it stands. No colliders anywhere in the subtree keeps the
        // centre-distance test, which is what collider-less logic actors rely on.
        bool hasSurface = false;
        if (TouchingSurface(pa, ga, gb, ref hasSurface))
            return true;
        if (hasSurface)
            return false;
        Vector3 pb = gb.transform.position;
        double dx = pa.x - pb.x;
        double dz = pa.z - pb.z;
        return Math.Sqrt(dx * dx + dz * dz) < 0.5;
    }

    /// <summary>True when the subject's surface comes within the 0.5 m touch reach of any
    /// collider in the target's subtree. Two-sided in 3-D: the target point nearest the
    /// subject's origin, or the subject's own nearest surface point to it — either
    /// origin convention (feet or centre) reads as contact when the bodies truly meet,
    /// and a body hovering metres above the surface reads as apart. Sets
    /// <paramref name="hasSurface"/> when the target subtree has any collider at all,
    /// so the caller can fall back to centre distance only for collider-less targets.
    /// Walks the subtree because colliders commonly ride on children.</summary>
    private static bool TouchingSurface(Vector3 subjectPos, GameObject subject, GameObject target,
                                        ref bool hasSurface)
    {
        Collider[] subjectColliders = CollectColliders(subject);
        var pending = new Stack<Transform>();
        pending.Push(target.transform);
        while (pending.Count > 0)
        {
            Transform t = pending.Pop();
            if (t == null)
                continue;
            GameObject go = t.gameObject;
            if (go != null)
            {
                Collider[] colliders = go.GetComponents<Collider>();
                for (int i = 0; i < colliders.Length; i++)
                {
                    hasSurface = true;
                    Vector3 nearest = colliders[i].ClosestPoint(subjectPos);
                    if ((nearest - subjectPos).magnitude < 0.5f)
                        return true;
                    for (int s = 0; s < subjectColliders.Length; s++)
                    {
                        Vector3 mine = subjectColliders[s].ClosestPoint(nearest);
                        if ((mine - nearest).magnitude < 0.5f)
                            return true;
                    }
                }
            }
            int children = t.childCount;
            for (int i = 0; i < children; i++)
                pending.Push(t.GetChild(i));
        }
        return false;
    }

    /// <summary>Every collider in one actor's subtree (its own first).</summary>
    private static Collider[] CollectColliders(GameObject root)
    {
        var found = new List<Collider>();
        var pending = new Stack<Transform>();
        pending.Push(root.transform);
        while (pending.Count > 0)
        {
            Transform t = pending.Pop();
            if (t == null)
                continue;
            GameObject go = t.gameObject;
            if (go != null)
                found.AddRange(go.GetComponents<Collider>());
            int children = t.childCount;
            for (int i = 0; i < children; i++)
                pending.Push(t.GetChild(i));
        }
        return found.ToArray();
    }

    public bool CanSee(object from, object to)
    {
        var a = Go(from);
        var b = Go(to);
        if (a == null || b == null)
            return false;
        Vector3 pa = a.transform.position;
        Vector3 pb = b.transform.position;
        Vector3 dir = pb - pa;
        double dist = dir.magnitude;
        if (dist < 0.001)
            return true;
        dir = dir / (float)dist;
        RaycastHit hit;
        if (Physics.Raycast(pa, dir, out hit, (float)dist))
        {
            var hitGo = hit.collider.gameObject;
            return hitGo == b || hitGo.transform.IsChildOf(b.transform) || b.transform.IsChildOf(hitGo.transform);
        }
        return true;
    }

    public bool SetDestination(object actor, Vector3 target, double speed, double stopDistance)
    {
        var go = Go(actor);
        if (go == null)
            return false;
        var agent = go.GetComponent<NavMeshAgent>();
        if (agent == null)
            return false;
        agent.speed = (float)speed;
        agent.stoppingDistance = (float)stopDistance;
        return agent.SetDestination(target);
    }

    public bool PathBlocked(object actor)
    {
        var go = Go(actor);
        if (go == null)
            return false;
        var agent = go.GetComponent<NavMeshAgent>();
        return agent != null && agent.pathStatus == NavMeshPathStatus.PathInvalid;
    }

    public Vector3 GroundPoint()
    {
        return TryGroundPoint(out Vector3 point) ? point : Vector3.zero;
    }

    /// <summary>The camera the pointer's ground point reads: the runtime's view under the pointer
    /// while split camera is on. Null means Camera.main.</summary>
    public static Func<Camera> PointerCamera;

    public bool TryGroundPoint(out Vector3 point)
    {
        point = Vector3.zero;
        var cam = PointerCamera != null ? PointerCamera() : Camera.main;
        if (cam == null)
            return false;
        Ray ray = cam.ScreenPointToRay(Input.mousePosition);
        RaycastHit hit;
        if (Physics.Raycast(ray.origin, ray.direction, out hit, 1000f))
        {
            point = hit.point;
            return true;
        }
        return false;
    }

    // Per-actor recent positions for IsMoving's displacement check. Keyed by the actor
    // wrapper the sheets hold (context.Me is that same instance), so a clone's entry never
    // answers for its sibling. Entries for destroyed actors linger until the world does.
    private sealed class MoveTrack
    {
        public readonly List<KeyValuePair<int, Vector3>> Samples = new List<KeyValuePair<int, Vector3>>();
        public int LastFrame = -1;
        public bool Result;
    }

    private readonly Dictionary<GameObject, MoveTrack> moveTracks = new Dictionary<GameObject, MoveTrack>();

    public bool IsMoving(object actor)
    {
        var go = Go(actor);
        if (go == null)
            return false;
        var body = go.GetComponent<Rigidbody>();
        if (body != null && body.velocity.magnitude > 0.01f)
            return true;
        // A CharacterController walk never sets a Rigidbody's velocity, and the controller's
        // own velocity is only its LAST move's displacement — it goes stale the moment the
        // walk stops, which read as moving forever. The tracked result (sampled every tick
        // by TickMoveTracks) measures sustained displacement instead: a landed controller's
        // per-frame gravity settle jitters millimetres and nets to ~0 over the window,
        // while real walking keeps its pace. Sampling only here would starve the window —
        // conditions ask at poll ticks ~21 frames apart, pruning every older sample.
        if (!moveTracks.TryGetValue(go, out MoveTrack track))
        {
            track = new MoveTrack();
            moveTracks[go] = track;
        }
        return track.Result;
    }

    public void TickMoveTracks()
    {
        if (moveTracks.Count == 0)
            return;
        int frame = Time.frameCount;
        float dt = Math.Max(Time.deltaTime, 0.0001f);
        List<GameObject> dead = null;
        foreach (KeyValuePair<GameObject, MoveTrack> entry in moveTracks)
        {
            GameObject go = entry.Key;
            MoveTrack track = entry.Value;
            if (go == null)
            {
                if (dead == null)
                    dead = new List<GameObject>();
                dead.Add(go);
                continue;
            }
            if (track.LastFrame == frame)
                continue;
            track.LastFrame = frame;
            Vector3 pos = go.transform.position;
            track.Samples.Add(new KeyValuePair<int, Vector3>(frame, pos));
            while (track.Samples.Count > 0 && frame - track.Samples[0].Key > 6)
                track.Samples.RemoveAt(0);
            bool moving = false;
            if (track.Samples.Count > 1)
            {
                KeyValuePair<int, Vector3> oldest = track.Samples[0];
                int spanFrames = frame - oldest.Key;
                if (spanFrames > 0)
                    moving = (pos - oldest.Value).magnitude / (spanFrames * dt) > 0.05f;
            }
            track.Result = moving;
        }
        if (dead != null)
        {
            for (int i = 0; i < dead.Count; i++)
                moveTracks.Remove(dead[i]);
        }
    }

    public bool IsOnGround(object actor)
    {
        var go = Go(actor);
        if (go == null)
            return true;
        Vector3 pos = go.transform.position;
        // A CharacterController body is measured from its own centre: half its height plus a small
        // margin reaches the floor under its feet whatever the pivot is. The ray starts inside the
        // controller, so the controller itself is never the hit.
        CharacterController controller = go.GetComponent<CharacterController>();
        if (controller != null && controller.height > 0f)
        {
            Vector3 centre = pos + Vector3.up * controller.center.y;
            float reach = (float)AirMotion.ProbeLength(controller.height, AirMotion.GroundMargin);
            if (Physics.Raycast(centre, Vector3.down, out _, reach))
                return true;
        }
        return Physics.Raycast(pos, Vector3.down, out RaycastHit hit, 0.1f);
    }

    /// <summary>How far past the actor's axis a wall still counts as "in reach" (m) — Flax's
    /// 60 cm probe added to a default 50 cm capsule radius.</summary>
    private const float WallReach = 1.1f;

    /// <summary>
    /// The half-width a side probe starts from (m) — Flax's 50 cm fallback for an actor with no
    /// CharacterController to ask (Misty's colliders carry no size, so this is always the
    /// fallback). A ray that started at the actor's centre would hit its own collider on the very
    /// first step and report no wall at any distance, which is why the probes begin here instead.
    /// </summary>
    private const float WallRadius = 0.5f;

    /// <summary>Clearance past that half-width, so the probe starts just off the surface instead
    /// of exactly on it (a ray that begins on a face can hit it at distance zero).</summary>
    private const float WallSkin = 0.02f;

    /// <summary>
    /// The four side probes behind `wall jump` and `me is touching wall` (Flax
    /// <c>FlaxActions.Movement.IsTouchingWall</c>): rays out along the actor's forward and right
    /// axes at chest height, ignoring its own colliders. The heading reported is the opposite of
    /// the probe that found the wall — the way to spring away from it — so a wall jump cannot push
    /// the actor into the surface it is touching.
    ///
    /// This is the humanoid answer — Flax's 50 cm capsule plus a 60 cm reach — and it is what the
    /// condition and `wall jump` mean by "touching a wall". <see cref="IsTouchingWallWithin"/> is
    /// the size-aware variant a projectile's `when me touches wall` trigger uses instead.
    /// </summary>
    public bool IsTouchingWall(object actor, out double headingX, out double headingZ)
    {
        var go = Go(actor);
        if (go == null)
        {
            headingX = 0.0;
            headingZ = 0.0;
            return false;
        }
        // Start just outside the assumed capsule and stop WallReach from the axis — the same
        // measurement Flax makes from its CharacterController radius.
        return ProbeSides(go, WallRadius + WallSkin, WallReach - WallRadius - WallSkin,
            double.MaxValue, out headingX, out headingZ);
    }

    /// <summary>
    /// `when me touches wall` for a body of any size: a wall counts when it is within
    /// <paramref name="margin"/> metres of the actor's **own surface**, measured from whatever its
    /// colliders reach out to, rather than from a fixed capsule radius. A bullet is a few
    /// centimetres wide, so the humanoid reach would have it bounce a metre short of the wall;
    /// this gives it contact where it visually touches. An actor with no collider of its own
    /// (nothing to measure) falls back to the humanoid probe.
    /// </summary>
    public bool IsTouchingWallWithin(object actor, double margin, out double headingX, out double headingZ)
    {
        var go = Go(actor);
        if (go == null)
        {
            headingX = 0.0;
            headingZ = 0.0;
            return false;
        }
        // From the centre, stepped past the actor's own colliders: whatever the body reaches out to
        // is its surface, so the gap is measured from there and a wide crate reads the same way a
        // pellet does.
        return ProbeSides(go, 0f, WallReach, Math.Max(0.0, margin), out headingX, out headingZ);
    }

    /// <summary>
    /// Shared four-side scan. <paramref name="startOffset"/> is how far from the actor's axis each
    /// ray begins (0 = the centre, stepped past the actor's own colliders), <paramref name="travel"/>
    /// is how far it may run, and <paramref name="surfaceGap"/> is the largest gap allowed between
    /// the actor's own body and the wall it found — a wall farther than that from the body is not
    /// "touching" it. <see cref="double.MaxValue"/> means "any wall the ray reaches", which is the
    /// humanoid measurement.
    /// </summary>
    private bool ProbeSides(GameObject go, float startOffset, float travel, double surfaceGap,
        out double headingX, out double headingZ)
    {
        headingX = 0.0;
        headingZ = 0.0;
        Vector3 origin = go.transform.position + new Vector3(0f, 0.5f, 0f);
        Vector3 forward = go.transform.forward;
        Vector3 right = go.transform.right;
        var sides = new[]
        {
            new Vector3(forward.x, 0f, forward.z),
            new Vector3(-forward.x, 0f, -forward.z),
            new Vector3(right.x, 0f, right.z),
            new Vector3(-right.x, 0f, -right.z),
        };
        double best = double.MaxValue;
        for (int i = 0; i < sides.Length; i++)
        {
            Vector3 dir = sides[i];
            float dirLength = dir.magnitude;
            if (dirLength < 1e-4f)
                continue;
            dir = dir / dirLength;
            if (!ScanSide(go, origin, dir, startOffset, travel,
                    out double wallDistance, out double bodyExtent))
                continue;
            if (wallDistance - bodyExtent > surfaceGap)
                continue;
            if (wallDistance >= best)
                continue;
            best = wallDistance;
            headingX = -dir.x;
            headingZ = -dir.z;
        }
        return best < double.MaxValue;
    }

    /// <summary>
    /// One side: walk outward from <paramref name="startOffset"/>, stepping past the actor's own
    /// colliders (recording how far the body reached) until something else is hit or the budget
    /// runs out. Distances are measured from the actor's axis, not from the ray start.
    /// </summary>
    private bool ScanSide(GameObject go, Vector3 origin, Vector3 dir, float startOffset, float travel,
        out double wallDistance, out double bodyExtent)
    {
        wallDistance = 0.0;
        bodyExtent = 0.0;
        float travelled = Math.Max(0f, startOffset);
        float left = travel;
        Vector3 start = origin + dir * travelled;
        // A body wider than the assumed half-width is stepped through rather than mistaken for the
        // wall, which keeps the probe working for a scaled-up actor.
        for (int attempt = 0; attempt < 3 && left > 0f; attempt++)
        {
            if (!Physics.Raycast(start, dir, out RaycastHit hit, left))
                return false;
            Transform hitTransform = hit.transform;
            if (hitTransform != null &&
                (hitTransform.gameObject == go || IsDescendantOf(hitTransform.gameObject, go)))
            {
                bodyExtent = travelled + hit.distance;
                float step = hit.distance + WallSkin;
                start += dir * step;
                travelled += step;
                left -= step;
                continue;
            }
            wallDistance = travelled + hit.distance;
            return true;
        }
        return false;
    }

    public double Height(object actor)
    {
        var go = Go(actor);
        return go == null ? 0.0 : go.transform.position.y;
    }

    public bool TryPose(object actor, out double x, out double y, out double z, out double yaw)
    {
        x = 0.0;
        y = 0.0;
        z = 0.0;
        yaw = 0.0;
        var go = Go(actor);
        if (go == null || !go.activeInHierarchy)
            return false;
        Vector3 position = go.transform.position;
        x = position.x;
        y = position.y;
        z = position.z;
        yaw = go.transform.eulerAngles.y;
        return true;
    }

    public double HeightAboveGround(object actor)
    {
        var go = Go(actor);
        if (go == null)
            return 0.0;
        Vector3 position = go.transform.position;
        // A downward probe from the actor; hits on the actor itself or its own child parts are
        // skipped, so a CharacterController capsule does not report itself as the floor. With no
        // floor below, the y = 0 plane is the ground, so the height is the actor's own Y.
        RaycastHit[] hits = Physics.RaycastAll(position, Vector3.down, 10000f);
        float best = float.MaxValue;
        for (int i = 0; i < hits.Length; i++)
        {
            Transform hitTransform = hits[i].transform;
            if (hitTransform == null)
                continue;
            GameObject hitObject = hitTransform.gameObject;
            if (hitObject == go || IsDescendantOf(hitObject, go))
                continue;
            if (hits[i].distance < best)
                best = hits[i].distance;
        }
        if (best == float.MaxValue)
            return position.y;
        return best;
    }

    public object FindActor(string name)
    {
        return GameObject.Find(name);
    }

    public IReadOnlyList<object> Actors()
    {
        var behaviours = Misty.Object.FindObjectsOfType<MonoBehaviour>();
        var seen = new HashSet<GameObject>();
        var result = new List<object>();
        foreach (var behaviour in behaviours)
        {
            var go = behaviour.gameObject;
            if (go != null && seen.Add(go))
                result.Add(go);
        }
        return result;
    }

    // Every sheet polls its own `touches any <tag>` trigger once a frame, and a fight holds
    // dozens of bullets, so the same tag was scanned once per bullet: the engine's
    // FindGameObjectsWithTag walks the whole scene and allocates a 256-entry buffer per call
    // (~2 KB each). One scan per tag per frame is enough — the cache below holds the answer
    // until Time.frameCount moves on. One slot is plenty: a scene uses a tag or two, and a miss
    // just costs the next find.
    private static string cachedTag;
    private static int cachedFrame = -1;
    private static IReadOnlyList<object> cachedTagged;

    public IReadOnlyList<object> ActorsWithTag(string tag)
    {
        int frame = Time.frameCount;
        if (cachedTagged != null && frame == cachedFrame && string.Equals(tag, cachedTag, StringComparison.Ordinal))
            return cachedTagged;

        // The tag has to be registered in Project Settings > Tags and Layers: the engine throws
        // ArgumentException for anything else, and a sheet is polled every frame, so a misspelt
        // tag used to throw from Update forever. Report it once and match nothing instead.
        IReadOnlyList<object> result;
        try
        {
            GameObject[] tagged = GameObject.FindGameObjectsWithTag(tag);
            var actors = new List<object>(tagged.Length);
            foreach (var go in tagged)
                actors.Add(go);
            result = actors;
        }
        catch (ArgumentException)
        {
            if (warnedTags.Add(tag))
                Debug.LogWarning("MistyWorld: no tag \"" + tag + "\" in Project Settings > Tags and Layers, " +
                                 "so `touches any " + tag + "` matches nothing");
            result = noActors;
        }
        cachedTag = tag;
        cachedFrame = frame;
        cachedTagged = result;
        return result;
    }

    private static readonly object[] noActors = new object[0];

    public bool IsDescendantOf(object child, object root)
    {
        var gc = Go(child);
        var gr = Go(root);
        if (gc == null || gr == null)
            return ReferenceEquals(child, root);
        Transform t = gc.transform;
        while (t != null)
        {
            if (t.gameObject == gr)
                return true;
            t = t.parent;
        }
        return false;
    }

    public object ParentOf(object actor)
    {
        var go = Go(actor);
        if (go == null || go.transform.parent == null)
            return null;
        return go.transform.parent.gameObject;
    }
}

public class NullEventWorld : IEventWorld
{
    public bool IsKeyHeld(string key)
    {
        return false;
    }

    public double Distance(object from, object to)
    {
        return double.MaxValue;
    }

    public double Distance2D(object from, object to)
    {
        return double.MaxValue;
    }

    public bool HasTag(object target, string tag)
    {
        return false;
    }

    public string MaterialOf(object actor)
    {
        return "";
    }

    public IReadOnlyList<object> ActorsNear(object actor, double radius)
    {
        return new object[0];
    }

    public string NameOf(object actor)
    {
        return actor == null ? "" : actor.ToString();
    }

    public bool IsTouching(object a, object b)
    {
        return false;
    }

    public bool CanSee(object from, object to)
    {
        return false;
    }

    public bool SetDestination(object actor, Vector3 target, double speed, double stopDistance)
    {
        return false;
    }

    public bool PathBlocked(object actor)
    {
        return false;
    }

    public Vector3 GroundPoint()
    {
        return Vector3.zero;
    }

    public bool TryGroundPoint(out Vector3 point)
    {
        point = Vector3.zero;
        return false;
    }

    public bool IsMoving(object actor)
    {
        return false;
    }

    public void TickMoveTracks()
    {
    }

    public bool IsOnGround(object actor)
    {
        return true;
    }

    public bool IsTouchingWall(object actor, out double headingX, out double headingZ)
    {
        headingX = 0.0;
        headingZ = 0.0;
        return false;
    }

    public bool IsTouchingWallWithin(object actor, double margin, out double headingX, out double headingZ)
    {
        headingX = 0.0;
        headingZ = 0.0;
        return false;
    }

    public double Height(object actor)
    {
        return 0.0;
    }

    public bool TryPose(object actor, out double x, out double y, out double z, out double yaw)
    {
        x = 0.0;
        y = 0.0;
        z = 0.0;
        yaw = 0.0;
        return false;
    }

    public double HeightAboveGround(object actor)
    {
        return 0.0;
    }

    public object FindActor(string name)
    {
        return null;
    }

    public IReadOnlyList<object> Actors()
    {
        return new object[0];
    }

    public IReadOnlyList<object> ActorsWithTag(string tag)
    {
        return new object[0];
    }

    public bool IsDescendantOf(object child, object root)
    {
        return ReferenceEquals(child, root);
    }

    public object ParentOf(object actor)
    {
        return null;
    }
}

public static class KeyNames
{
    private static readonly Dictionary<string, KeyCode> named = new Dictionary<string, KeyCode>
    {
        { "left shift", KeyCode.LeftShift },
        { "right shift", KeyCode.RightShift },
        { "shift", KeyCode.LeftShift },
        { "left ctrl", KeyCode.LeftControl },
        { "left control", KeyCode.LeftControl },
        { "right ctrl", KeyCode.RightControl },
        { "right control", KeyCode.RightControl },
        { "ctrl", KeyCode.LeftControl },
        { "left alt", KeyCode.LeftAlt },
        { "right alt", KeyCode.RightAlt },
        { "alt", KeyCode.LeftAlt },
        { "space", KeyCode.Space },
        { "space bar", KeyCode.Space },
        { "enter", KeyCode.Return },
        { "return", KeyCode.Return },
        { "escape", KeyCode.Escape },
        { "esc", KeyCode.Escape },
        { "tab", KeyCode.Tab },
        { "backspace", KeyCode.Backspace },
        { "up", KeyCode.UpArrow },
        { "up arrow", KeyCode.UpArrow },
        { "down", KeyCode.DownArrow },
        { "down arrow", KeyCode.DownArrow },
        { "left", KeyCode.LeftArrow },
        { "left arrow", KeyCode.LeftArrow },
        { "right", KeyCode.RightArrow },
        { "right arrow", KeyCode.RightArrow },
        // The number row as Flax names it ("D1"), which is how control groups are written:
        // `when control group 1 is pressed` and `set my control group to 1` both land here.
        { "d0", KeyCode.Alpha0 },
        { "d1", KeyCode.Alpha1 },
        { "d2", KeyCode.Alpha2 },
        { "d3", KeyCode.Alpha3 },
        { "d4", KeyCode.Alpha4 },
        { "d5", KeyCode.Alpha5 },
        { "d6", KeyCode.Alpha6 },
        { "d7", KeyCode.Alpha7 },
        { "d8", KeyCode.Alpha8 },
        { "d9", KeyCode.Alpha9 },
        { "mouse 0", KeyCode.Mouse0 },
        { "mouse 1", KeyCode.Mouse1 },
        { "mouse 2", KeyCode.Mouse2 },
    };

    public static bool TryNormalize(string key, out KeyCode code)
    {
        code = KeyCode.None;
        if (string.IsNullOrEmpty(key))
            return false;
        string normalized = key.Trim().ToLowerInvariant();
        KeyCode mapped;
        if (named.TryGetValue(normalized, out mapped))
        {
            code = mapped;
            return true;
        }
        if (normalized.Length == 1)
        {
            char c = normalized[0];
            if (c >= 'a' && c <= 'z')
            {
                code = (KeyCode)Enum.Parse(typeof(KeyCode), c.ToString().ToUpperInvariant());
                return true;
            }
            if (c >= '0' && c <= '9')
            {
                code = (KeyCode)Enum.Parse(typeof(KeyCode), "Alpha" + c);
                return true;
            }
        }
        return false;
    }
}