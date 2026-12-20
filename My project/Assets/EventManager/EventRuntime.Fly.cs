using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// `fly to &lt;place&gt; at &lt;n&gt;` (27c-4's last verb, Flax Task 28 Part B): set `my altitude` to
/// that height and send the actor in one straight line to the named spot or actor. Flax's
/// <c>FlyTo</c> (<c>Bridge/FlaxActions/FlaxActions.Navigation.cs:244</c>) wrote the altitude and
/// then remembered a direct move — no NavMesh, no terrain gate, no `when path blocked` — so this
/// is the altitude plus the move, and everything else waits for 22b/13.7e.
///
/// `at 0` puts the actor back on the ground: the altitude drops to 0, so every attack gate reads it
/// as land again (<see cref="AirTargeting.EffectiveTypeOf(EventVariables, object)"/>), and the move
/// still runs, which is how one word both lands and moves. An altitude written this way is not a
/// `lift off` — there is no paused queue behind it and `land` refuses it — which is exactly the
/// distinction Flax drew between the two words.
///
/// The height the word writes is the height the body holds: <see cref="EventRuntime.TickAltitude"/>
/// (Flax's Part A) pins a body with an altitude to its ground plus that number every tick, and
/// `at 0` puts it down on the ground it was flying over.
/// </summary>
public partial class EventRuntime
{
    /// <summary>The footprint a flying building claimed, so its landing can be checked (27c-4).</summary>
    private class FlightFootprint
    {
        public string Building = "";
        public double Size;
    }

    private readonly Dictionary<GameObject, FlightFootprint> flightFootprints =
        new Dictionary<GameObject, FlightFootprint>();

    /// <summary>
    /// The height `fly … at &lt;n&gt;` ends at: the written number, or the variable it names read
    /// when the word runs, clamped at 0 so a negative altitude lands rather than sinking the actor.
    /// </summary>
    public static double ResolveFlyHeight(ActionSpec spec, VariableResolver read)
    {
        double height = spec.AmountNode != null
            ? ValueEvaluator.Evaluate(spec.AmountNode, read).AsNumber()
            : spec.HasNumber ? spec.Number : 0;
        return height < 0 ? 0 : height;
    }

    /// <summary>
    /// The same height read for a sheet context, so a `field` lookup works in `fly ... at <value>`
    /// (Task 29 Part C fix).
    /// </summary>
    public static double ResolveFlyHeight(ActionSpec spec, EventContext context)
    {
        double height = spec.AmountNode != null
            ? context.Evaluate(spec.AmountNode).AsNumber()
            : spec.HasNumber ? spec.Number : 0;
        return height < 0 ? 0 : height;
    }

    /// <summary>
    /// `fly to &lt;place&gt; at &lt;n&gt;`: raise the acting actor and fly the straight line to the
    /// named spot (`there` is the pointer's ground point) or actor.
    /// </summary>
    private void ExecuteFly(EventContext context, ActionSpec spec)
    {
        GameObject me = context.Me;
        if (me == null)
        {
            if (warnedActions.Add("fly-none"))
                Debug.Log("EventRuntime: `fly` needs an actor \u2014 run it on that actor's sheet.");
            return;
        }

        Vector3 spot;
        GameObject dest = null;
        bool flyThere = IsThere(spec.Thing);
        if (flyThere)
        {
            // Where `goto there` walks: the ground under the pointer. A pointer over nothing must
            // not become a flight to the world origin, so it warns and changes nothing.
            if (!TryTherePoint(World, out spot))
            {
                if (warnedActions.Add("fly-there"))
                    Debug.Log("EventRuntime: `fly to there` needs ground under the pointer \u2014 nothing was there, so it did not fly.");
                return;
            }
        }
        else
        {
            dest = ResolveThing(context, spec.Thing);
            if (dest == null)
            {
                if (warnedActions.Add("fly-target:" + spec.Thing))
                    Debug.Log("EventRuntime: I couldn't find \"" + spec.Thing + "\" to fly to.");
                return;
            }
            spot = dest.transform.position;
        }

        EventVariables variables = context.Sheet != null ? context.Sheet.Variables : context.Variables;
        double height = ResolveFlyHeight(spec, context);

        // A building that flies claims and checks its footprint (27c-4's last piece). Going up, it
        // claims the ground it is over, so a site placed under it is refused; coming down (`at 0`)
        // it runs `TryLandFlight` at the spot it is landing on, and a spot another building already
        // holds refuses the landing — it stays up and raises `when path blocked` with the name
        // `land`, the same edge a lifted building's refused landing raises.
        if (IsBuildingActor(me))
        {
            if (height > 0)
            {
                if (!flightFootprints.ContainsKey(me))
                {
                    EventVariables claimVars = variables;
                    double recorded = Construction.GridSizeOf(me);
                    double size = recorded > 0
                        ? recorded
                        : ConstructionManager.ResolveGridSize(claimVars, false, 0);
                    Construction.TryReserveCells(me, BuildingNameOf(me), claimVars,
                        me.transform.position.x, me.transform.position.z, size);
                    flightFootprints[me] = new FlightFootprint
                    {
                        Building = BuildingNameOf(me),
                        Size = size,
                    };
                }
            }
            else if (flightFootprints.TryGetValue(me, out FlightFootprint footprint))
            {
                if (!Construction.TryLandFlight(me, footprint.Building, variables, spot.x, spot.z, footprint.Size))
                {
                    RaisePush(me, new PushSignal
                    {
                        Kind = TriggerKind.PathBlocked,
                        Name = "land",
                        Other = me,
                    });
                    if (warnedActions.Add("fly-land-taken:" + me.name))
                        Debug.Log("EventRuntime: \"" + me.name + "\" cannot land there \u2014 another building holds that ground, so it stays up.");
                    return;
                }
                flightFootprints.Remove(me);
            }
        }

        if (variables != null)
        {
            variables.SetLocal(me, AltitudeVariable, ValueBox.OfNumber(height));
            // Only `lift off` owns `my lifted`; `at 0` still clears it so a sheet that asks after a
            // flight-then-landing does not read the building as up.
            if (height <= 0)
                variables.SetLocal(me, LiftedVariable, ValueBox.OfNumber(0));
        }

        // Flax flew the line itself (`RememberDirectMove`, which drops whatever path was charted),
        // so this takes the body over the way `goto` does rather than leaving a queued order to
        // walk it back next tick.
        ClearWander(context.Sheet);
        ClearOrderWalk(context.Sheet);
        if (Orders.HasOrders(me))
            Orders.Clear(context.Variables, me);
        StopAgent(me, false);

        double speed = context.Read(new VariableValue { Owner = "my", Name = "Speed" }).AsNumber();
        if (speed <= 0)
            speed = 1.0;
        Vector3 line = spot;
        line.y = me.transform.position.y;
        if (!World.SetDestination(me, line, speed, 0))
        {
            if (warnedActions.Add("fly-noagent:" + me.name))
                Debug.Log("EventRuntime: `fly` found no NavMeshAgent to steer \"" + me.name +
                          "\" \u2014 it holds the altitude, so `goto " + (flyThere ? "there" : dest.name) +
                          "` finishes the move along the straight line.");
        }
    }
}
