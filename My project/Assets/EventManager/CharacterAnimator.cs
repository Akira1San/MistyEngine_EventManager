using Misty;

/// <summary>
/// Picks a locomotion clip (Idle / Walk / TurnLeft / TurnRight) and crossfades between them, so a
/// walking body that turns does not skate sideways. No blend tree: the four clips are plain states
/// in the actor's Animator Controller and this driver only crossfades.
///
/// Speed is the planar velocity (the NavMeshAgent's when there is one, else a Rigidbody's, else the
/// transform's own position delta — the straight-line `goto` fallback). Turn is the signed angle
/// between the body's forward and that move direction; past <see cref="TurnThreshold"/> it plays a
/// turn-in-place clip instead of the forward walk. The events own `goto` / `set state`; this owns
/// the locomotion animation, so a sheet should not also `play anim` the same clips.
/// </summary>
public class CharacterAnimator : MonoBehaviour
{
    public string IdleState = "Idle";
    public string WalkState = "walk";
    public string TurnLeftState = "TurnLeft";
    public string TurnRightState = "TurnRight";

    /// <summary>Signed heading error (degrees) past which a turn-in-place clip plays.</summary>
    public float TurnThreshold = 35f;

    /// <summary>Planar speed (m/s) at or below which the body reads as idle.</summary>
    public float WalkThreshold = 0.1f;

    /// <summary>Crossfade duration as a fraction of the target clip (0-1 of its length).</summary>
    public float Fade = 0.1f;

    private Animator anim;
    private NavMeshAgent agent;
    private Rigidbody body;
    private string current = "";
    private Vector3 lastPos;
    private bool hasLast;

    void Awake()
    {
        anim = GetComponent<Animator>();
        agent = GetComponent<NavMeshAgent>();
        body = GetComponent<Rigidbody>();
    }

    void LateUpdate()
    {
        if (anim == null)
            return;

        Vector3 velocity = PlanarVelocity();
        float speed = new Vector2(velocity.x, velocity.z).magnitude;

        string want;
        if (speed <= WalkThreshold)
        {
            want = IdleState;
        }
        else
        {
            // Signed angle from forward to the move direction about +Y: positive = to the right.
            float turn = SignedTurn(velocity);
            if (turn > TurnThreshold)
                want = TurnRightState;
            else if (turn < -TurnThreshold)
                want = TurnLeftState;
            else
                want = WalkState;
        }

        if (want == current)
            return;
        current = want;
        anim.CrossFade(want, Fade);
    }

    /// <summary>The body's planar velocity: the agent's when it is on the mesh, else a Rigidbody's,
    /// else the transform's own movement since last tick (the straight-line fallback).</summary>
    private Vector3 PlanarVelocity()
    {
        Vector3 velocity = Vector3.zero;
        if (agent != null && agent.isOnNavMesh)
            velocity = agent.velocity;
        else if (body != null)
            velocity = body.velocity;

        if (velocity.sqrMagnitude < 1e-6f && hasLast)
        {
            Vector3 delta = transform.position - lastPos;
            delta.y = 0f;
            velocity = delta / Mathf.Max(0.0001f, Misty.Time.deltaTime);
        }
        lastPos = transform.position;
        hasLast = true;
        velocity.y = 0f;
        return velocity;
    }

    /// <summary>Signed angle in degrees from <see cref="Transform.forward"/> to the planar move
    /// direction, positive when the move is to the right of where the body faces.</summary>
    private float SignedTurn(Vector3 velocity)
    {
        Vector3 forward = transform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 1e-6f || velocity.sqrMagnitude < 1e-6f)
            return 0f;
        forward.Normalize();
        Vector3 move = velocity;
        move.Normalize();
        float dot = Vector3.Dot(forward, move);
        // y component of forward x move: positive when move is clockwise (to the right) of forward.
        float cross = forward.z * move.x - forward.x * move.z;
        return Mathf.Atan2(cross, dot) * Mathf.Rad2Deg;
    }
}