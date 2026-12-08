using System;
using Game;
using Misty;

/// <summary>
/// The runtime half of the terrain gate (Flax Task 22 Part B): owns the one <see cref="TerrainMap"/>
/// a session marks, runs the `mark &lt;kind&gt; at &lt;spot&gt;` / `mark &lt;kind&gt; around &lt;spot&gt;
/// by &lt;n&gt;` verb, and answers the three gates — `place` (a building only stands on ground its own
/// type crosses), `land` (a lifted building only comes down on ground it can stand on) and the
/// straight-line walkers (a unit stops at the shoreline).
///
/// <b>One difference from Flax:</b> Flax checked every move step because it steered bodies itself.
/// This port hands a ground unit's walk to a NavMesh agent, so there is no per-step hook: the gate
/// runs when the order starts (a destination on impassable ground is refused) and on every
/// straight-line step (`StepOrderWalk`, `move`, `goto` with no agent). A NavMesh unit ordered
/// across water still walks to the far bank.
///
/// A scene that never marks terrain answers "passable" everywhere, so nothing changes for it.
/// </summary>
public partial class EventRuntime
{
    private TerrainMap terrainMap;

    /// <summary>The terrain grid, created on first use.</summary>
    public TerrainMap Terrain
    {
        get
        {
            if (terrainMap == null)
                terrainMap = new TerrainMap();
            return terrainMap;
        }
    }

    /// <summary>Whether the grid has any water or open-air cell — what a HUD or a test asks.</summary>
    public bool HasMarkedTerrain => terrainMap != null && terrainMap.MarkedCells > 0;

    /// <summary>
    /// `mark water around Mouse by 3` / `mark land at Mouse` (22b): paints the terrain grid that the
    /// movement and placement gates read. Distances are metres, so Flax's `by 300` is `by 3`.
    /// </summary>
    private void ExecuteMarkTerrain(EventContext context, ActionSpec spec)
    {
        UnitTypes.Ground? ground = UnitTypes.GroundFrom(spec.Thing);
        if (ground == null)
        {
            if (warnedActions.Add("mark-kind:" + spec.Thing))
                Debug.Log("EventRuntime: I don't know the terrain \"" + spec.Thing +
                          "\" \u2014 it is land, water or air, like `mark water around Mouse by 3`.");
            return;
        }
        if (string.IsNullOrEmpty(spec.To))
        {
            if (warnedActions.Add("mark-none"))
                Debug.Log("EventRuntime: `mark` needs a place \u2014 like `mark water around Mouse by 3` or `mark water at Mouse`.");
            return;
        }

        Vector3 point;
        if (string.Equals(spec.To, "Mouse", StringComparison.OrdinalIgnoreCase))
        {
            if (!World.TryGroundPoint(out point))
            {
                if (warnedActions.Add("mark-mouse"))
                    Debug.Log("EventRuntime: I couldn't work out where the mouse is pointing, so no terrain was marked.");
                return;
            }
        }
        else
        {
            GameObject at = ResolveActor(context, spec.To);
            if (at == null)
            {
                if (warnedActions.Add("mark-at:" + spec.To))
                    Debug.Log("EventRuntime: I couldn't find \"" + spec.To + "\" to mark the terrain at.");
                return;
            }
            point = at.transform.position;
        }

        double radius = spec.HasNumber ? Math.Max(0, spec.Number) : 0;
        EventVariables variables = context.Sheet != null ? context.Sheet.Variables : context.Variables;
        Terrain.ResolveCellSize(variables);
        int cells = Terrain.MarkArea(point.x, point.z, radius, ground.Value);
        if (cells <= 0 && warnedActions.Add("mark-empty"))
            Debug.Log("EventRuntime: that terrain mark covered no cells \u2014 check the spot.");
    }

    /// <summary>
    /// Whether this actor (read through the store its sheet writes) may stand at the point. An
    /// unmarked map answers true, so a scene without terrain is untouched.
    /// </summary>
    public bool IsGroundPassable(EventVariables variables, GameObject actor, Vector3 at)
    {
        if (actor == null || terrainMap == null || !terrainMap.Enabled)
            return true;
        terrainMap.ResolveCellSize(variables);
        return terrainMap.IsPassableFor(actor, variables, at.x, at.z);
    }

    /// <summary>
    /// Whether the unit's own type may take the step from where it stands to <paramref name="next"/>.
    /// The escape rule is Flax's: ground the unit already stands on never traps it.
    /// </summary>
    public bool TerrainBlocksStep(EventVariables variables, GameObject actor, Vector3 next)
    {
        if (actor == null || terrainMap == null || !terrainMap.Enabled)
            return false;
        terrainMap.ResolveCellSize(variables);
        Vector3 now = actor.transform.position;
        return !terrainMap.CanStep(UnitTypes.TypeOf(variables, actor), now.x, now.z, next.x, next.z);
    }
}
