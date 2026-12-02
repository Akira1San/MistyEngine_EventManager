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
    public bool[] FiredThisTick;
    public double[] LastFire;
    public WatchState[] Watch;
    public double AnchorTime;
    public string CurrentState = "";
}