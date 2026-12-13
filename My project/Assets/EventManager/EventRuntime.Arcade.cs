using System;
using Game;
using Misty;

/// <summary>
/// Tile movement (section 64a): `step &lt;n&gt; cells …` and `snap to grid` for arcade sheets
/// (Pacman, Snake) that hop cell to cell instead of walking continuously. Port-native — Flax
/// has no tile-step verb; the cell maths reuses the building grid's centring
/// (<see cref="ConstructionManager.SnapToGrid"/>) but the cell size resolves separately
/// (<see cref="ArcadeCellSize"/>) so building placement keeps its own `BuildGridSize` default.
/// </summary>
public partial class EventRuntime
{
    /// <summary>The arcade cell size in metres: this actor's `my CellSize` local, then the
    /// `GridSize` global, then the building grid's `BuildGridSize` global, then 1 m. A
    /// non-positive value at any level falls through to the next. Kept apart from
    /// `ConstructionManager.ResolveGridSize` so arcade tiles default to whole metres without
    /// moving the RTS building grid's 0.64 m default.</summary>
    public static double ArcadeCellSize(EventVariables variables, object actor)
    {
        if (variables != null && actor != null && variables.HasLocal(actor, "CellSize"))
        {
            double local = variables.GetLocal(actor, "CellSize").AsNumber();
            if (local > 0)
                return local;
        }
        if (variables != null && variables.HasGlobal("GridSize"))
        {
            double grid = variables.GetGlobal("GridSize").AsNumber();
            if (grid > 0)
                return grid;
        }
        if (variables != null && variables.HasGlobal(ConstructionManager.GridSizeVariable))
        {
            double built = variables.GetGlobal(ConstructionManager.GridSizeVariable).AsNumber();
            if (built > 0)
                return built;
        }
        return 1.0;
    }

    /// <summary>The grid cell a coordinate sits in: cells run (-inf,-1], [0,1), [1,2) … in
    /// units of the cell size, matching `SnapToGrid`'s centring.</summary>
    public static long CellIndexOf(double value, double size)
    {
        return size > 0 ? (long)Math.Floor(value / size) : 0;
    }

    private static double CellCenterOf(long cell, double size)
    {
        return (cell + 0.5) * size;
    }

    /// <summary>`step &lt;n&gt; cells [forward|back|left|right]` (64a): hop onto the centre of
    /// the cell `n` steps away in the facing-relative direction, and face that way. A
    /// `wall`-tagged actor on the target cell refuses the step (warned once) — the actor
    /// neither moves nor turns. Only the target cell is checked; a multi-cell step jumps.</summary>
    private void StepCells(EventContext context, ActionSpec spec)
    {
        GameObject go = context.Me;
        if (go == null)
            return;
        int cells = (int)Math.Round(spec.Number);
        if (cells <= 0)
            return;
        double size = ArcadeCellSize(context.Variables, go);

        // Facing quantized to its dominant axis, so a diagonal-facing actor still steps
        // cardinally; left/right are that facing's own left and right.
        Vector3 fwd = go.transform.forward;
        double fx = fwd.x;
        double fz = fwd.z;
        long faceX;
        long faceZ;
        if (Math.Abs(fz) >= Math.Abs(fx))
        {
            faceX = 0;
            faceZ = fz < 0 ? -1 : 1;
        }
        else
        {
            faceX = fx < 0 ? -1 : 1;
            faceZ = 0;
        }
        long rightX = faceZ;
        long rightZ = -faceX;
        long moveX;
        long moveZ;
        switch (spec.Dir)
        {
            case "back":
                moveX = -faceX;
                moveZ = -faceZ;
                break;
            case "left":
                moveX = -rightX;
                moveZ = -rightZ;
                break;
            case "right":
                moveX = rightX;
                moveZ = rightZ;
                break;
            default:
                moveX = faceX;
                moveZ = faceZ;
                break;
        }

        Vector3 pos = go.transform.position;
        long targetX = CellIndexOf(pos.x, size) + moveX * cells;
        long targetZ = CellIndexOf(pos.z, size) + moveZ * cells;
        foreach (object actor in World.Actors())
        {
            GameObject other = actor as GameObject;
            if (other == null || other == go || !World.HasTag(other, "wall"))
                continue;
            Vector3 wallPos = other.transform.position;
            if (CellIndexOf(wallPos.x, size) == targetX && CellIndexOf(wallPos.z, size) == targetZ)
            {
                WarnOnce("step-wall", "`step` refused — a `wall` actor already occupies that cell");
                return;
            }
        }

        go.transform.position = new Vector3(
            (float)CellCenterOf(targetX, size), pos.y, (float)CellCenterOf(targetZ, size));
        double yaw = Math.Atan2(moveX, moveZ) * 180.0 / Math.PI;
        go.transform.rotation = Quaternion.Euler(0f, (float)yaw, 0f);
        ClearWander(context.Sheet);
    }

    /// <summary>`snap to grid` (64a): settle this actor onto the centre of the cell it already
    /// stands in. No wall check and no facing change — a settle, not a step.</summary>
    private void SnapToGrid(EventContext context)
    {
        GameObject go = context.Me;
        if (go == null)
            return;
        double size = ArcadeCellSize(context.Variables, go);
        Vector3 pos = go.transform.position;
        go.transform.position = new Vector3(
            (float)ConstructionManager.SnapToGrid(pos.x, size), pos.y,
            (float)ConstructionManager.SnapToGrid(pos.z, size));
    }

    /// <summary>`explode cross &lt;n&gt;` (Bomberman blast): flame cells in the four grid
    /// directions from this actor's cell, &lt;c&gt;n&lt;/c&gt; cells each way (the qualifier counts
    /// cells, not metres). A `wall`-tagged actor stops a direction untouched; a crate (tag
    /// `crate`, or an actor named `Crate…`) takes the flame and stops it there; anyone else
    /// standing in a flame cell takes the `damage` message stamped with 1 — the plain radius
    /// blast stamps nothing, so `other's damage` reads the attacker's `damage` variable there,
    /// while here the number is the blast's own. The `Explosion` template clones once per flame
    /// cell, and the bomb removes itself at the end like the radius blast. Projectile sheets
    /// (`BulletSpeed`) are skipped, as the radius blast skips them.</summary>
    private void ExecuteBomberBlast(EventContext context, GameObject me, double blast)
    {
        int cells = (int)Math.Round(blast);
        if (cells <= 0)
            cells = 1;
        double size = ArcadeCellSize(context.Variables, me);
        Vector3 pos = me.transform.position;
        long cx = CellIndexOf(pos.x, size);
        long cz = CellIndexOf(pos.z, size);

        var walls = new System.Collections.Generic.HashSet<(long, long)>();
        var crates = new System.Collections.Generic.HashSet<(long, long)>();
        foreach (object actor in World.Actors())
        {
            GameObject go = actor as GameObject;
            if (go == null || go == me)
                continue;
            Vector3 p = go.transform.position;
            var cell = (CellIndexOf(p.x, size), CellIndexOf(p.z, size));
            if (World.HasTag(go, "wall"))
                walls.Add(cell);
            else if (World.HasTag(go, "crate") || NameMatchesThing(World.NameOf(go), "Crate"))
                crates.Add(cell);
        }

        var flame = new System.Collections.Generic.List<(long, long)> { (cx, cz) };
        var flameSet = new System.Collections.Generic.HashSet<(long, long)> { (cx, cz) };
        long[][] dirs = { new[] { 1L, 0L }, new[] { -1L, 0L }, new[] { 0L, 1L }, new[] { 0L, -1L } };
        foreach (long[] dir in dirs)
        {
            for (int step = 1; step <= cells; step++)
            {
                var cell = (cx + dir[0] * step, cz + dir[1] * step);
                if (walls.Contains(cell))
                    break;
                flame.Add(cell);
                flameSet.Add(cell);
                if (crates.Contains(cell))
                    break;
            }
        }

        GameObject template = GameObject.Find("Explosion");
        if (template != null)
        {
            foreach ((long fx, long fz) in flame)
            {
                var at = new Vector3((float)CellCenterOf(fx, size), pos.y, (float)CellCenterOf(fz, size));
                GameObject blastClone = Misty.Object.Instantiate(template, at, me.transform.rotation);
                MarkSpawnedRoot(blastClone, "Explosion", SaveSpawned.KindClone);
            }
        }
        EmitShotSound("explosion", pos);

        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance other = Sheets[s];
            if (!Alive(other) || other.Actor == null || other.Actor == me)
                continue;
            if (context.Sheet.Variables != null &&
                context.Sheet.Variables.HasLocal(other.Actor, "BulletSpeed"))
                continue;
            Vector3 p = other.Actor.transform.position;
            if (!flameSet.Contains((CellIndexOf(p.x, size), CellIndexOf(p.z, size))))
                continue;
            other.PushQueue.Enqueue(new PushSignal
            {
                Kind = TriggerKind.MessageArrives,
                Name = "damage",
                Other = me,
                DamageApplied = true,
                CarriedDamage = 1,
            });
        }

        Misty.Object.Destroy(me);
        spawnedRoots.Forget(me);
    }
}
