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
    public double AnchorTime;
    public string CurrentState = "";
    public bool Airborne;
    public float AirVelocity;
    public float AirGroundY;
    public Vector3 AirDrift;
    public float JumpStrength = 5f;
    public float WallJumpStrength = 6f;
    public bool Crouched;
    public bool Sprinting;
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