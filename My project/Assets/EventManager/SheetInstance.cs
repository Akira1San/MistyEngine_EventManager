using System.Collections.Generic;
using Game;
using Misty;

public class SheetInstance
{
    public GameObject Actor;
    public string ActorName = "";
    public string Source = "";
    /// <summary>Copied from the actor's <see cref="EventSheet.FirstPerson"/> flag: this sheet's
    /// actor is a first-person player, so its camera child is the view and the mouse aims it
    /// (Flax <c>Task_FPS</c> Phase 1, 62f).</summary>
    public bool FirstPerson;
    /// <summary>Copied from the actor's <see cref="EventSheet.StealthAware"/> flag: this sheet is a
    /// stealth guard, so the runtime reads its `my mode` / `my Zone` and narrows its
    /// `my SightDistance` by the shadow zones (62f).</summary>
    public bool StealthAware;
    /// <summary>Copied from the actor's <see cref="EventSheet.SecurityCamera"/> flag: this sheet's
    /// actor is a security camera, so the runtime measures its cone and fills its meter (62f).</summary>
    public bool SecurityCamera;
    /// <summary>Copied from the actor's <see cref="EventSheet.VentVolume"/> flag: this sheet's actor
    /// is a duct, so the runtime rails crawlers to its box and holds their crawl posture (62f).</summary>
    public bool VentVolume;
    /// <summary>Copied from the actor's <see cref="EventSheet.AlwaysActive"/> flag: the camera gate
    /// (optimization task 2) never skips this sheet.</summary>
    public bool AlwaysActive;
    /// <summary>Copied from the actor's <see cref="EventSheet.GateDistance"/>: metres in front of
    /// the camera before the camera gate skips this sheet; 0 uses the global setting.</summary>
    public float GateDistance;
    /// <summary>Runtime-only: this sheet was skipped by the camera gate on the last tick.</summary>
    public bool CameraGated;
    /// <summary>Runtime-only cache for the gate: 0 = not checked yet, 1 = actor subtree has a
    /// Renderer, 2 = it has none (a logic actor, never gated).</summary>
    public int HasRendererState;
    public ProgramFile Program;
    public EventVariables Variables = new EventVariables();
    public List<TriggerDescriptor> Triggers = new List<TriggerDescriptor>();
    public Queue<PushSignal> PushQueue = new Queue<PushSignal>();
    public List<PendingRun> Waiting = new List<PendingRun>();
    /// <summary>`stop repeating` (65.2 follow-up): set by the verb, consumed by the innermost
    /// loop that sees it. On the sheet (not the run context) so it survives a `wait` taken
    /// later in the same pass; a fresh loop entry clears any stale flag.</summary>
    public bool RepeatStop;
    /// <summary>How many `repeat` bodies this sheet is currently inside (0 outside loops);
    /// `stop repeating` only unwinds when this is above zero.</summary>
    public int RepeatDepth;
    /// <summary>`run "block"` nesting depth (round 2 §9.4): capped so a `run` cycle stops
    /// with a warning instead of recursing forever.</summary>
    public int RunBlockDepth;
    /// <summary>`watch &lt;value&gt;` (round 2 §11.3): the last value each watched expression
    /// read, keyed by its written words, so unchanged reads stay silent.</summary>
    public Dictionary<string, ValueBox> WatchLast = new Dictionary<string, ValueBox>();
    public List<TypingState> Typing = new List<TypingState>();
    public bool[] FiredThisTick;
    public double[] LastFire;
    public WatchState[] Watch;
    /// <summary>`when reload completes`: the reload timer's completion count this event has
    /// already answered, so each finished reload fires it once.</summary>
    public int[] ReloadSeen;
    /// <summary>`when "&lt;name&gt;" is ready` (38d): the timer's completion count this event has
    /// already answered, so each expiry fires it once rather than every ready tick.</summary>
    public int[] CooldownSeen;
    public double AnchorTime;
    public string CurrentState = "";
    /// <summary>The state this sheet was in before the last `set state` that changed it, read as
    /// `my old state` / `my previous state` (GTA2 gameplay trigger upgrade). Runtime-only.</summary>
    public string PreviousState = "";
    /// <summary>The runtime time the current state was entered (`set state` or a load); -1 before
    /// any state was entered, so `my state time` reads 0 then.</summary>
    public double StateSince = -1;
    public bool Airborne;
    public float AirVelocity;
    /// <summary>The fall speed of a body whose CharacterController carries it (m/s, zero or
    /// negative). A take-off uses <see cref="AirVelocity"/> instead; this one only ever falls.</summary>
    public float FallVelocity;
    public float AirGroundY;
    public Vector3 AirDrift;
    /// <summary>
    /// The forward carry the last walk left ready for a take-off (m/s, see
    /// <see cref="AirMotion.Carry"/>). A jump keeps this fixed, so a held key cannot lengthen it.
    /// </summary>
    public float AirCarryX;
    public float AirCarryZ;
    /// <summary>The frame the walk that set <see cref="AirCarryX"/> / <see cref="AirCarryZ"/> ran
    /// (<c>int.MinValue</c> = none). A take-off uses the carry only while it is fresh (see
    /// <see cref="AirMotion.CarryFresh"/>), so a released key leaves no drift behind.</summary>
    public int AirCarryFrame = int.MinValue;
    /// <summary>
    /// Take-offs spent since the last landing — what `my Jumps` counts down (Flax
    /// <c>PhysicsMovement.JumpsSpent</c>). Only `jump again` spends one; a plain `jump` uses the
    /// ground gate instead.
    /// </summary>
    public int JumpsSpent;
    public bool Crouched;
    public bool Sprinting;
    /// <summary>`fall &lt;n&gt; cells [speed &lt;n&gt;]` (Task 65.4): a paced cell-by-cell descent is
    /// running — cells still to drop, cells per second, and the fractional-cell carry.
    /// `lock to grid` clears all four.</summary>
    public bool Falling;
    public int FallCellsLeft;
    public double FallSpeed;
    public double FallAccum;

    /// <summary>Set once the sheet has used a pace word (`sprint` / `walk` / `toggle sprint`): only
    /// then does the runtime own its `my Stamina` pool, so a sheet that keeps its own counter is
    /// never drained or topped up behind its back (Flax <c>SheetInstance.UsesPace</c>).</summary>
    public bool UsesPace;

    /// <summary>Where the actor stood at the last stamina tick, so "moving" is measured from the
    /// body instead of assumed from a `move` line (Flax <c>SprintMarks</c>). Null until the first
    /// tick.</summary>
    public Vector3? PaceMark;

    /// <summary>The ladder this actor is holding, or null — what `me is climbing` reads and what the
    /// climb tick drives (Flax <c>FlaxActions.Climbs</c>, kept on the sheet instead of a dictionary).</summary>
    public ClimbState Climb;

    /// <summary>The body this actor holds, or null (Flax <c>FlaxActions.Grabs</c>).</summary>
    public GrabState Grab;

    /// <summary>The leg this actor is wandering along, or null — what `me is wandering` reads
    /// (Flax <c>Wanderer.legs</c>, kept on the sheet instead of a table).</summary>
    public WanderLeg Wander;

    /// <summary>The vehicle motion this actor is driving, or null — created by the first `drive`
    /// or `steer` line (Task 67); `TickVehicle` steps it and `my current speed` / `my turn speed`
    /// read it.</summary>
    public VehicleState Vehicle;

    /// <summary>`still` — parked, facing <see cref="FaceTarget"/> when there is one.</summary>
    public bool Still;

    /// <summary>
    /// What the actor keeps turning toward, every tick, without moving (Flax's ongoing move with
    /// `FaceTarget`): `face &lt;thing&gt;` sets it to that actor, `still` sets it to the nearest
    /// Player, and a real move or a `look at` clears it. A second `face` replaces the first — the
    /// tracker is one slot, not a queue, so a later `face` is not undone by an earlier `still`.
    /// </summary>
    public GameObject FaceTarget;

    /// <summary>
    /// `turn toward &lt;thing&gt; [at &lt;deg/s&gt;]` — the actor this sheet keeps rotating toward every
    /// tick, yaw and pitch together, or null. One slot with <see cref="FaceTarget"/>: `turn toward`
    /// clears the face tracker and `face`, `look at`, `still`, `wander` and a real move clear this
    /// one. <see cref="TurnRate"/> is the cap in degrees per second.
    /// </summary>
    public GameObject TurnTarget;

    /// <summary>Degrees per second cap for `turn toward`; <see cref="TurnToward.DefaultRate"/>
    /// when the line wrote no `at`.</summary>
    public double TurnRate = TurnToward.DefaultRate;


    /// <summary>The actor the last `goto &lt;thing&gt;` walked to, or null — the target `when me
    /// arrives at &lt;thing&gt;` measures against, so a bare waypoint the engine cannot enumerate
    /// still reports its arrival.</summary>
    public GameObject WalkTarget;

    /// <summary>
    /// True when the current `goto` was accepted by a NavMeshAgent, so the agent finishing its walk
    /// counts as arrival even when a collider parked the body short of the waypoint. Spent once the
    /// arrival is reported, so leaving and re-entering the radius does not fire it again.
    /// </summary>
    public bool WalkUsesAgent;

    /// <summary>
    /// True once the agent has actually had a path for the current `goto`. Without it a walk that
    /// never started (a destination the mesh refuses, a path not yet resolved) would read as
    /// "arrived" on its first tick, because an agent with no path also has no distance left.
    /// </summary>
    public bool WalkStarted;

    /// <summary>The clicked point the last `goto there` walked to — what `when me arrives at there`
    /// reads, since a point is not an actor to measure against.</summary>
    public Vector3 ArrivalPoint;
    public bool ArrivalPointSet;

    /// <summary>True once this sheet has already answered the current `goto there` arrival, so the
    /// event fires on the edge and not every tick the body stands there.</summary>
    public bool ArrivedAtPoint;

    /// <summary>
    /// The RTS order whose walk this sheet is currently walking (13.7c-2): the order the
    /// per-tick poll completes when the body arrives. Null when no order owns a walk.
    /// </summary>
    public UnitOrder WalkOrder;

    /// <summary>True while <see cref="WalkOrder"/>'s walk is still owed an arrival, so the order
    /// completes once. Cleared by `stop`, `hold position` and `clear orders`.</summary>
    public bool WalkCompletesOrder;

    /// <summary>
    /// The order this sheet has already begun (or deliberately begun without a walk, like an
    /// `attack` on a target already in range). The per-tick poll only starts a walk for an order
    /// that is not this one, so a promoted queue item walks once and an in-range attack is not
    /// walked into on the next tick.
    /// </summary>
    public UnitOrder OrderHandled;

    /// <summary>
    /// Forgets the walk an order owned, so nothing can complete an order against a destination it
    /// never walked to: a new order starts by forgetting its predecessor's walk, a hand-issued
    /// `goto` takes the body over the same way, and `stop` / `hold position` / `clear orders` call it
    /// because the order that owned the walk is about to disappear. Clears <see cref="OrderHandled"/>,
    /// which is what lets the per-tick poll walk the next order.
    /// </summary>
    public void ForgetOrderWalk()
    {
        WalkOrder = null;
        WalkCompletesOrder = false;
        WalkTarget = null;
        ArrivalPointSet = false;
        OrderHandled = null;
    }

    /// <summary>One contact set per `when me arrives at <thing>` trigger: the actors already
    /// arrived at, so standing inside the slack fires once and leaving it re-arms (Flax's
    /// per-event contact set).</summary>
    public HashSet<object>[] ArrivalContacts;

    /// <summary>One contact set per trigger index for trigger-volume events and `overlaps any
    /// &lt;tag&gt;`: the actors currently inside. An enter trigger fires on the first member and
    /// an exit trigger only when the last member leaves, with the actor that entered or left as
    /// `other` (runtime-only, not saved).</summary>
    public HashSet<object>[] ContactSets;

    /// <summary>The `play anim` / `loop anim` clips this sheet has started and not yet finished,
    /// so `when anim "<name>" ends` / `reaches <n>%` / `hits "<marker>"` can follow the latest
    /// play. A new play of the same name replaces the old one (Flax's per-actor anim poll).</summary>
    public List<AnimPlayState> AnimPlays = new List<AnimPlayState>();

    /// <summary>`expect`-carrying blocks on this sheet, by event index, so a `pass`/`expect`
    /// closes the case the body belongs to (Task 51 / 47).</summary>
    public Dictionary<int, CaseRecord> CasesByEvent = new Dictionary<int, CaseRecord>();

    /// <summary>The case whose body is running, or null outside a case.</summary>
    public CaseRecord CurrentCase;
}

/// <summary>
/// One `play anim` / `loop anim` still running on a sheet: the played name (an Animator state
/// or a legacy Animation clip), which backend started it and on which actor, its length in
/// seconds (the sheet's `length <s>`, or the Animator state's reported length once seen), how
/// far it has played on the sheet timer and in engine normalized time, and the per-trigger
/// edges already answered so `ends` / `reaches <n>%` / `hits` fire once per play.
/// </summary>
public class AnimPlayState
{
    public string Name = "";
    public AnimBackend Backend = AnimBackend.Unknown;
    public GameObject Target;
    /// <summary>The Animator layer the state was last seen on (-1 until seen; plays search all
    /// layers, like `Animator.Play` with layer -1).</summary>
    public int Layer = -1;
    public double Length;
    public double Elapsed;
    public bool EndFired;
    /// <summary>True once `stop anim` halted this play; stopped plays never answer triggers.</summary>
    public bool Stopped;
    /// <summary>Engine progress mirrors: the last seen normalized time / loop flag for an
    /// Animator state (or `Animation.time / Length` for a clip), whether the name was seen
    /// playing, and which loop it reached. -1 normalized time means not seen yet.</summary>
    public double LastNormalized = -1;
    public bool LastLooping;
    public bool WasPlaying;
    public int LastLoop = -1;
    /// <summary>`hits "&lt;marker&gt;" at &lt;n&gt;%` on the play that started this one: the marker
    /// and its time in the clip. Empty / −1 when the play wrote none, so a `hits` trigger warns
    /// once instead of guessing the moment (Misty exposes no Animation Events).</summary>
    public string Marker = "";
    public double MarkerPercent = -1;
    public readonly HashSet<int> EndTriggers = new HashSet<int>();
    public readonly HashSet<int> ReachedTriggers = new HashSet<int>();
    public readonly HashSet<int> HitTriggers = new HashSet<int>();
}

/// <summary>
/// An in-progress <c>climb</c>: the ladder it holds, the ladder's span, the pace and the direction
/// (+1 up, −1 down) — the fields of Flax's <c>OngoingClimb</c>.
/// </summary>
public class ClimbState
{
    public GameObject Ladder;
    public double Speed = Climb.DefaultSpeed;
    public int Direction = 1;
    public double Bottom;
    public double Top;
}

/// <summary>
/// A body held by <c>grab</c>: the body itself and the spring's tune (Flax's <c>OngoingGrab</c>). The
/// holder is the sheet this state hangs off.
/// </summary>
public class GrabState
{
    public GameObject Target;
    public Rigidbody Body;
    /// <summary>How far in front of the holder the body is held, in metres.</summary>
    public double Distance = GrabSpring.DefaultDistance;
    public double Strength = GrabSpring.DefaultStrength;
    public double Damping = GrabSpring.DefaultDamping;
    /// <summary>How far it may be torn away before the hold ends, in metres.</summary>
    public double Break = GrabSpring.DefaultBreak;
}

public class TypingState
{
    public string FullText = "";
    public string TargetName = "";
    public int Revealed;
    public Text Target;
    public double CharsPerSecond;
    public double Accumulator;
    public double LastUpdate;
}