using System.Collections.Generic;
using Game;
using Misty;

public class SheetInstance
{
    public ProgramFile Program;
    public EventVariables Variables = new EventVariables();
    public GameObject Actor;
    public string Source = "";
    public List<TriggerState> Triggers = new List<TriggerState>();

    public void Tick(double time) { }
}

public class TriggerState
{
    public int EventIndex;
    public double LastFire;
    public bool FiredThisTick;
}