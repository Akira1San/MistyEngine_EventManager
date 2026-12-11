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
/// the mirrors `my altitude` and `my lifted` are what a sheet reads. While a building is up it
/// counts as air in every attack gate (<see cref="AirTargeting.EffectiveTypeOf(global::EventRuntime, EventVariables, object)"/>),
/// exactly as Flax's altitude check did, so a land unit cannot shoot a lifted barracks.
///
/// The take-off frees the building's grid cells and remembers the footprint, so `land` refuses when
/// someone else took that ground meanwhile — Flax's grid dry run at <c>LiftOff.cs:196</c>, which
/// keeps the building up and raises `when path blocked` with the name `land`. The terrain gate and
/// the fog re-reveal are the only parts of 27c-4 still out.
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
        /// <summary>True when it held grid cells at take-off, so landing re-reserves them.</summary>
        public bool Reserved;
        /// <summary>The template it lifted under, which is what the footprint is read from.</summary>
        public string Building = "";
        public double GridSize;
        public float X;
        public float Z;
    }

    private readonly Dictionary<GameObject, LiftState> liftStates = new Dictionary<GameObject, LiftState>();

    /// <summary>Drops a lifted building's remembered ground without landing it — a building that
    /// dies while up has no ground left to come back to (62b).</summary>
    internal void RemoveLiftState(GameObject actor)
    {
        if (actor != null)
            liftStates.Remove(actor);
    }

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
        // Land with the footprint it was placed with — `on grid by 2` is not the scene default,
        // and recomputing it here would let a two-metre building land as a smaller one and
        // overlap a site that took its ground meanwhile.
        double recordedSize = Construction.GridSizeOf(building);
        liftStates[building] = new LiftState
        {
            Height = height,
            GroundY = groundY,
            Reserved = Construction.OwnsCells(building),
            Building = BuildingNameOf(building),
            GridSize = recordedSize > 0
                ? recordedSize
                : ConstructionManager.ResolveGridSize(variables, false, 0),
            X = building.transform.position.x,
            Z = building.transform.position.z,
        };
        // The ground it stood on is free while it is up: another site may take it, which is
        // exactly what `land` has to check for.
        Construction.ReleaseCells(building);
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
        // `when <building> lifts off` (62b): news for the whole scene, like a placement, because
        // the sheet reading it is usually a HUD or a rival and not the building itself.
        RaisePushAll(new PushSignal
        {
            Kind = TriggerKind.LiftOff,
            Name = BuildingNameOf(building),
            Other = building,
        });
    }

    /// <summary>
    /// `land` (27c-4): put the building back on the ground it left and resume both queues where
    /// they stopped. The grid dry run refuses a footprint someone else took; the terrain gate is
    /// the rest of 27c-4 and is not ported, so a building that owns no cells always lands.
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

        EventVariables landingVariables = context.Sheet != null ? context.Sheet.Variables : context.Variables;
        // Terrain gate (22b, Flax `LandBuilding`): `IsPassable`, not `CanStep` — the escape rule
        // would wave a land building standing over water through, which is exactly the landing this
        // word must refuse. A refused landing keeps the building up and reports `when path blocked`
        // with the name `land`, the same edge the grid refusal raises.
        if (terrainMap != null)
        {
            Terrain.ResolveCellSize(landingVariables);
            string landingType = UnitTypes.TypeOf(landingVariables, building);
            if (!Terrain.IsPassable(landingType, state.X, state.Z))
            {
                RaisePush(building, new PushSignal
                {
                    Kind = TriggerKind.PathBlocked,
                    Name = "land",
                    Other = building,
                });
                if (warnedActions.Add("land-terrain:" + building.name))
                    Debug.Log("EventRuntime: \"" + building.name + "\" is a " + landingType +
                              " building and that spot is " +
                              UnitTypes.GroundName(Terrain.KindAt(state.X, state.Z)) +
                              ", so it stays up.");
                return;
            }
        }

        // Flax's grid dry run: if the ground it left belongs to someone else now, stay up and say
        // so through `when path blocked` (Name = "land"), so a sheet can react instead of watching
        // a building land on top of another.
        if (state.Reserved &&
            !Construction.CanReserveCells(building, state.Building, landingVariables, state.X, state.Z, state.GridSize))
        {
            RaisePush(building, new PushSignal
            {
                Kind = TriggerKind.PathBlocked,
                Name = "land",
                Other = building,
            });
            if (warnedActions.Add("land-grid:" + building.name))
                Debug.Log("EventRuntime: there is no room for \"" + building.name +
                          "\" to land \u2014 something else is on the ground it left.");
            return;
        }
        if (state.Reserved)
            Construction.TryReserveCells(building, state.Building, landingVariables, state.X, state.Z, state.GridSize);

        liftStates.Remove(building);
        building.transform.position = new Vector3(
            building.transform.position.x, state.GroundY, building.transform.position.z);

        if (landingVariables != null)
        {
            landingVariables.SetLocal(building, AltitudeVariable, ValueBox.OfNumber(0));
            landingVariables.SetLocal(building, LiftedVariable, ValueBox.OfNumber(0));
        }
        Production.SetPaused(building, false);
        Research.SetPaused(building, false);
        RaisePushAll(new PushSignal
        {
            Kind = TriggerKind.Lands,
            Name = BuildingNameOf(building),
            Other = building,
        });
    }
}
