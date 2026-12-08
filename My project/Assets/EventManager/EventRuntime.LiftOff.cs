using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// `lift off` / `land` for buildings (27c-4, the production-pause half): a lifted building rises
/// to `my LiftHeight` (or the `LiftOffHeight` global) and holds both of its queues — the training
/// queue and the research queue keep their orders and their elapsed time, and start again exactly
/// where they stopped when the building lands. Flax paused the two queues in
/// <c>Runtime/LiftOff.cs</c>; that is the part this port takes, because everything else it does
/// (the grid dry run on landing, the terrain gate, the fog re-reveal) needs tasks that do not
/// exist here yet.
///
/// Nothing walks the building: the transform is raised by the height, so a scene sees it move, and
/// the mirrors `my altitude` and `my lifted` are what a sheet reads. `27c-4`'s air gate reads
/// `my unit type` today, so a lifted building still counts as land for `attack` until that part is
/// ported; the comment in <see cref="AirTargeting.EffectiveTypeOf"/> names it.
/// </summary>
public partial class EventRuntime
{
    /// <summary>Global that sets the rise height when the sheet wrote neither `by <n>` nor `my LiftHeight`.</summary>
    public const string LiftHeightVariable = "LiftOffHeight";

    /// <summary>Default rise height in metres — clearly off the ground, still on screen.</summary>
    public const double DefaultLiftHeight = 2.0;

    /// <summary>The mirrored local `lift off` sets, read back as `my altitude`.</summary>
    public const string AltitudeVariable = "altitude";

    /// <summary>The mirrored local `lift off` sets, read back as `my lifted`.</summary>
    public const string LiftedVariable = "lifted";

    private class LiftState
    {
        public double Height;
        public float GroundY;
    }

    private readonly Dictionary<GameObject, LiftState> liftStates = new Dictionary<GameObject, LiftState>();

    /// <summary>True while a `lift off` has not been undone by `land`.</summary>
    public bool IsLifted(GameObject actor)
    {
        return actor != null && liftStates.ContainsKey(actor);
    }

    /// <summary>
    /// The height `lift off` rises to: the written `by &lt;n&gt;`, then that building's
    /// `my LiftHeight`, then the <c>LiftOffHeight</c> global, then <see cref="DefaultLiftHeight"/>.
    /// </summary>
    public static double ResolveLiftHeight(EventVariables variables, GameObject actor, double requested)
    {
        if (requested > 0)
            return requested;
        if (variables != null && actor != null && variables.HasLocal(actor, "LiftHeight"))
        {
            double local = variables.GetLocal(actor, "LiftHeight").AsNumber();
            if (local > 0)
                return local;
        }
        if (variables != null && variables.HasGlobal(LiftHeightVariable))
        {
            double global = variables.GetGlobal(LiftHeightVariable).AsNumber();
            if (global > 0)
                return global;
        }
        return DefaultLiftHeight;
    }

    /// <summary>
    /// `lift off [by &lt;n&gt;]` (27c-4): raise the acting building and hold both of its queues.
    /// A sheet runs this on the building's own sheet, or through `selected buildings lift off`.
    /// </summary>
    private void ExecuteLiftOff(EventContext context, ActionSpec spec)
    {
        GameObject building = context.Me;
        if (building == null)
        {
            if (warnedActions.Add("lift-none"))
                Debug.Log("EventRuntime: `lift off` needs a building \u2014 run it on the building's sheet.");
            return;
        }
        if (IsLifted(building))
        {
            if (warnedActions.Add("lift-already:" + building.name))
                Debug.Log("EventRuntime: \"" + building.name + "\" is already lifted off.");
            return;
        }

        EventVariables variables = context.Sheet != null ? context.Sheet.Variables : context.Variables;
        double height = ResolveLiftHeight(variables, building, spec.HasNumber ? spec.Number : 0);
        float groundY = building.transform.position.y;
        liftStates[building] = new LiftState { Height = height, GroundY = groundY };
        building.transform.position = new Vector3(
            building.transform.position.x, groundY + (float)height, building.transform.position.z);

        if (variables != null)
        {
            variables.SetLocal(building, AltitudeVariable, ValueBox.OfNumber(height));
            variables.SetLocal(building, LiftedVariable, ValueBox.OfNumber(1));
        }
        // The whole point of the verb: work already queued waits, and the time it had already
        // spent stays spent, so landing resumes instead of restarting.
        Production.SetPaused(building, true);
        Research.SetPaused(building, true);
    }

    /// <summary>
    /// `land` (27c-4): put the building back on the ground it left and resume both queues where
    /// they stopped. Landing on someone else's footprint and the terrain gate are the rest of
    /// 27c-4 and are not ported, so this always lands.
    /// </summary>
    private void ExecuteLand(EventContext context, ActionSpec spec)
    {
        GameObject building = context.Me;
        if (building == null)
        {
            if (warnedActions.Add("land-none"))
                Debug.Log("EventRuntime: `land` needs a building \u2014 run it on the building's sheet.");
            return;
        }
        if (!liftStates.TryGetValue(building, out LiftState state))
        {
            if (warnedActions.Add("land-ground:" + building.name))
                Debug.Log("EventRuntime: \"" + building.name + "\" is not lifted off, so there is nothing to land.");
            return;
        }

        liftStates.Remove(building);
        building.transform.position = new Vector3(
            building.transform.position.x, state.GroundY, building.transform.position.z);

        EventVariables variables = context.Sheet != null ? context.Sheet.Variables : context.Variables;
        if (variables != null)
        {
            variables.SetLocal(building, AltitudeVariable, ValueBox.OfNumber(0));
            variables.SetLocal(building, LiftedVariable, ValueBox.OfNumber(0));
        }
        Production.SetPaused(building, false);
        Research.SetPaused(building, false);
    }
}
