using System.Collections.Generic;
using Game;
using Misty;

public class SheetInstance
{
    public GameObject Actor;
    public string ActorName = "";
    public string Source = "";
    public ProgramFile Program;
    public EventVariables Variables = new EventVariables();
    public List<TriggerDescriptor> Triggers = new List<TriggerDescriptor>();
    public Queue<PushSignal> PushQueue = new Queue<PushSignal>();
    public List<PendingRun> Waiting = new List<PendingRun>();
    public List<TypingState> Typing = new List<TypingState>();
    public bool[] FiredThisTick;
    public double[] LastFire;
    public WatchState[] Watch;
    /// <summary>`when reload completes`: the reload timer's completion count this event has
    /// already answered, so each finished reload fires it once.</summary>
    public int[] ReloadSeen;
    public double AnchorTime;
    public string CurrentState = "";
    public bool Airborne;
    public float AirVelocity;
    public float AirGroundY;
    public Vector3 AirDrift;
    /// <summary>
    /// Take-offs spent since the last landing — what `my Jumps` counts down (Flax
    /// <c>PhysicsMovement.JumpsSpent</c>). Only `jump again` spends one; a plain `jump` uses the
    /// ground gate instead.
    /// </summary>
    public int JumpsSpent;
    public bool Crouched;
    public bool Sprinting;

    /// <summary>Set once the sheet has used a pace word (`sprint` / `walk` / `toggle sprint`): only
    /// then does the runtime own its `my Stamina` pool, so a sheet that keeps its own counter is
    /// never drained or topped up behind its back (Flax <c>SheetInstance.UsesPace</c>).</summary>
    public bool UsesPace;

    /// <summary>Where the actor stood at the last stamina tick, so "moving" is measured from the
    /// body instead of assumed from a `move` line (Flax <c>SprintMarks</c>). Null until the first
    /// tick.</summary>
    public Vector3? PaceMark;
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