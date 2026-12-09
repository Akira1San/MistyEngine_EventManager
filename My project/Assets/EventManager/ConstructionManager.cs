using System;
using System.Collections.Generic;
using Game;

namespace Game
{
    /// <summary>
    /// RTS construction state (13.7d, port of Flax <c>Runtime/ConstructionManager.cs</c>): one
    /// building's construction progress, the grid its footprint reserves, and the completion edge.
    ///
    /// Progress is mirrored as <c>my build progress</c> so a sheet reads the same number the manager
    /// stores. Distances are metres: Flax's 64 cm grid cell is 0.64 m here.
    ///
    /// Left out with a name rather than a stub: Flax's terrain check (`TerrainMap.IsPassable`, which
    /// needs 22b's terrain map) and its per-building construction animation.
    /// </summary>
    public class ConstructionManager
    {
        /// <summary>Progress at which a building counts as finished.</summary>
        public const double CompleteAt = 100.0;

        /// <summary>
        /// The mirrored local every build statement writes, spelled the way a sheet says it
        /// (`my build progress`), so the condition and the read-back need no second name.
        /// </summary>
        public const string ProgressVariable = "build progress";

        /// <summary>Global that sets the world units per grid cell.</summary>
        public const string GridSizeVariable = "BuildGridSize";

        /// <summary>Cell size when nothing overrides it — Flax's 64 cm as 0.64 m.</summary>
        public const double DefaultGridSize = 0.64;

        private sealed class BuildState
        {
            /// <summary>The template that was placed, or "" for a scene building.</summary>
            public string Building = "";
            public double Progress;
            public bool CompletionRaised;
        }

        private readonly Dictionary<object, BuildState> _builds = new Dictionary<object, BuildState>();
        /// <summary>Occupied cell → the building actor that reserved it.</summary>
        private readonly Dictionary<(int X, int Z), object> _cells = new Dictionary<(int X, int Z), object>();

        /// <summary>The cell size each actor's cells were reserved with (survives a release).</summary>
        private readonly Dictionary<object, double> _sizes = new Dictionary<object, double>();

        /// <summary>
        /// Starts construction of <paramref name="building"/> on a freshly placed actor: progress 0,
        /// mirrored, no edge raised (the placement itself raises <c>BuildingPlaced</c>).
        /// </summary>
        public void RegisterPlaced(object actor, string building, EventVariables variables)
        {
            if (actor == null)
                return;
            _builds[actor] = new BuildState { Building = building ?? "", Progress = 0 };
            Mirror(variables, actor, 0);
        }

        /// <summary>True while the actor has progress state and has not reached
        /// <see cref="CompleteAt"/>.</summary>
        public bool IsUnderConstruction(object actor)
        {
            return actor != null && _builds.TryGetValue(actor, out BuildState state) &&
                   state.Progress < CompleteAt;
        }

        /// <summary>True for any actor the construction layer knows, finished or not.</summary>
        public bool IsBuilding(object actor)
        {
            return actor != null && _builds.ContainsKey(actor);
        }

        /// <summary>The template name stored when the building was placed, or "" when unknown.</summary>
        public string BuildingOf(object actor)
        {
            return actor != null && _builds.TryGetValue(actor, out BuildState state) ? state.Building : "";
        }

        public double ProgressOf(object actor)
        {
            return actor != null && _builds.TryGetValue(actor, out BuildState state) ? state.Progress : 0;
        }

        /// <summary>
        /// `set build progress to &lt;n&gt;`: clamps to 0–<see cref="CompleteAt"/> and mirrors the
        /// number. Lowering a finished building's progress below 100 lets it complete again, so a
        /// repaired or re-grown building can raise the edge a second time.
        /// </summary>
        public void SetProgress(EventVariables variables, object actor, double value)
        {
            if (actor == null)
                return;
            value = Math.Max(0, Math.Min(CompleteAt, value));
            BuildState state = EnsureState(actor);
            if (value < CompleteAt)
                state.CompletionRaised = false;
            state.Progress = value;
            Mirror(variables, actor, value);
        }

        /// <summary>
        /// `add &lt;n&gt; to build progress`: advances the stored progress. Flax only kept state for
        /// a building its own <c>place</c> had registered, so on a scene-authored building its
        /// `add` wrote the mirror and then started from 0 again next time; this port keeps a state
        /// from the first write, so a hand-authored building's progress really accumulates.
        /// </summary>
        public void AddProgress(EventVariables variables, object actor, double delta)
        {
            if (actor == null)
                return;
            SetProgress(variables, actor, ProgressOf(actor) + delta);
        }

        /// <summary>
        /// Stops construction on <paramref name="actor"/> and frees its grid footprint. Returns true
        /// when it was actually known. This raises nothing; `cancel build` destroys the actor
        /// silently, so "cancelled" and "destroyed" stay distinct events.
        /// </summary>
        public bool Cancel(EventVariables variables, object actor)
        {
            if (actor == null || !_builds.Remove(actor))
                return false;
            variables?.RemoveLocal(actor, ProgressVariable);
            ReleaseCells(actor);
            return true;
        }

        /// <summary>Forgets a destroyed actor's progress, its mirror and its footprint.</summary>
        public void Destroyed(EventVariables variables, object actor)
        {
            if (actor == null)
                return;
            _builds.Remove(actor);
            variables?.RemoveLocal(actor, ProgressVariable);
            ReleaseCells(actor);
        }

        /// <summary>Clears all construction state for a scene restart / new session.</summary>
        public void Reset()
        {
            _builds.Clear();
            _cells.Clear();
        }

        /// <summary>
        /// Raises <c>ConstructionCompleted</c> once per building when its progress reaches
        /// <see cref="CompleteAt"/>. Called from the runtime's tick, before the pushes are drained,
        /// so a sheet answers it the same frame the last `add` landed.
        /// </summary>
        public void Tick(global::EventRuntime runtime)
        {
            if (runtime == null)
                return;
            List<object> completed = null;
            foreach (KeyValuePair<object, BuildState> pair in _builds)
            {
                BuildState state = pair.Value;
                if (state.CompletionRaised || state.Progress < CompleteAt)
                    continue;
                state.CompletionRaised = true;
                if (completed == null)
                    completed = new List<object>();
                completed.Add(pair.Key);
            }
            if (completed == null)
                return;
            for (int i = 0; i < completed.Count; i++)
            {
                object actor = completed[i];
                string building = _builds.TryGetValue(actor, out BuildState state) ? state.Building : "";
                runtime.RaisePush(new PushSignal
                {
                    Kind = TriggerKind.ConstructionCompleted,
                    Name = building,
                    Material = building,
                    Other = actor,
                });
            }
        }

        /// <summary>Centre of the cell containing <paramref name="value"/> (no snap when size ≤ 0).</summary>
        public static double SnapToGrid(double value, double size)
        {
            if (size <= 0)
                return value;
            return (Math.Floor(value / size) + 0.5) * size;
        }

        /// <summary>
        /// The cell size for an <c>on grid</c> placement: an explicit <c>by &lt;n&gt;</c> wins, then
        /// the <see cref="GridSizeVariable"/> global, then <see cref="DefaultGridSize"/>. A
        /// missing/invalid global never silently disables snapping.
        /// </summary>
        public static double ResolveGridSize(EventVariables variables, bool hasGridSize, double gridSize)
        {
            if (hasGridSize && gridSize > 0)
                return gridSize;
            if (variables != null && variables.HasGlobal(GridSizeVariable))
            {
                double global = variables.GetGlobal(GridSizeVariable).AsNumber();
                if (global > 0)
                    return global;
            }
            return DefaultGridSize;
        }

        /// <summary>The cell coordinate that contains a world position (no snap when size ≤ 0).</summary>
        public static (int X, int Z) CellOf(double x, double z, double size)
        {
            if (size <= 0)
                return (0, 0);
            return ((int)Math.Floor(x / size), (int)Math.Floor(z / size));
        }

        /// <summary>
        /// Reserves the building's footprint, anchored at the cell containing (<paramref name="x"/>,
        /// <paramref name="z"/>). Reads <c>&lt;Building&gt;GridWidth</c> and
        /// <c>&lt;Building&gt;GridDepth</c> (default 1, minimum 1). Returns false without reserving
        /// anything when any of those cells is held by another actor.
        /// </summary>
        public bool TryReserveCells(object actor, string building, EventVariables variables,
                                    double x, double z, double size)
        {
            if (actor == null || size <= 0)
                return false;
            if (!CanReserveCells(actor, building, variables, x, z, size))
                return false; // atomic: reserve nothing on failure

            int width = Footprint(variables, building + "GridWidth");
            int depth = Footprint(variables, building + "GridDepth");
            (int anchorX, int anchorZ) = CellOf(x, z, size);
            for (int dx = 0; dx < width; dx++)
            {
                for (int dz = 0; dz < depth; dz++)
                    _cells[(anchorX + dx, anchorZ + dz)] = actor;
            }
            // Remember the size these cells were reserved with: `on grid by 2` is not the
            // scene's default, and a lift-off has to land the building on the same footprint.
            _sizes[actor] = size;
            return true;
        }

        /// <summary>Whether <see cref="TryReserveCells"/> would succeed, without reserving
        /// anything. Cells the actor already holds count as free.</summary>
        public bool CanReserveCells(object actor, string building, EventVariables variables,
                                    double x, double z, double size)
        {
            if (actor == null || size <= 0)
                return false;
            int width = Footprint(variables, building + "GridWidth");
            int depth = Footprint(variables, building + "GridDepth");
            (int anchorX, int anchorZ) = CellOf(x, z, size);
            for (int dx = 0; dx < width; dx++)
            {
                for (int dz = 0; dz < depth; dz++)
                {
                    if (_cells.TryGetValue((anchorX + dx, anchorZ + dz), out object owner) &&
                        !ReferenceEquals(owner, actor))
                        return false;
                }
            }
            return true;
        }

        /// <summary>True when <paramref name="actor"/> currently holds grid cells.</summary>
        public bool OwnsCells(object actor)
        {
            if (actor == null)
                return false;
            foreach (KeyValuePair<(int X, int Z), object> pair in _cells)
                if (ReferenceEquals(pair.Value, actor))
                    return true;
            return false;
        }

        /// <summary>
        /// The cell size <paramref name="actor"/>'s cells were reserved with, or 0 when it never
        /// held any. Survives <see cref="ReleaseCells"/>, because a lifted building has to be
        /// checked and re-reserved against the size it actually stood on.
        /// </summary>
        public double GridSizeOf(object actor)
        {
            if (actor == null)
                return 0;
            return _sizes.TryGetValue(actor, out double size) ? size : 0;
        }

        /// <summary>
        /// The landing dry run for a building that flew (27c-4): release the cells it claimed while
        /// it was up, refuse when someone else holds the ground it is coming down on, else reserve
        /// that ground. A refused landing puts the old claim back, so the building is exactly as it
        /// was — still up, still holding what it held. Pure (no engine types), so the harness drives
        /// it. A building that never claimed anything simply asks and takes the new ground.
        /// </summary>
        public bool TryLandFlight(object actor, string building, EventVariables variables,
                                  double x, double z, double size)
        {
            if (actor == null || size <= 0)
                return false;

            // Remember the claim so a refusal can undo the release below.
            var claimed = new List<(int X, int Z)>();
            foreach (KeyValuePair<(int X, int Z), object> pair in _cells)
                if (ReferenceEquals(pair.Value, actor))
                    claimed.Add(pair.Key);
            double previousSize = GridSizeOf(actor);

            ReleaseCells(actor);
            if (CanReserveCells(actor, building, variables, x, z, size))
            {
                TryReserveCells(actor, building, variables, x, z, size);
                return true;
            }

            for (int i = 0; i < claimed.Count; i++)
                _cells[claimed[i]] = actor;
            if (previousSize > 0)
                _sizes[actor] = previousSize;
            return false;
        }

        /// <summary>Removes every cell owned by <paramref name="actor"/>.</summary>
        public void ReleaseCells(object actor)
        {
            if (actor == null)
                return;
            var owned = new List<(int X, int Z)>();
            foreach (KeyValuePair<(int X, int Z), object> pair in _cells)
            {
                if (ReferenceEquals(pair.Value, actor))
                    owned.Add(pair.Key);
            }
            for (int i = 0; i < owned.Count; i++)
                _cells.Remove(owned[i]);
        }

        private BuildState EnsureState(object actor)
        {
            if (!_builds.TryGetValue(actor, out BuildState state))
            {
                state = new BuildState();
                _builds[actor] = state;
            }
            return state;
        }

        private static void Mirror(EventVariables variables, object actor, double value)
        {
            variables?.SetLocal(actor, ProgressVariable, ValueBox.OfNumber(value));
        }

        private static int Footprint(EventVariables variables, string name)
        {
            if (variables == null || !variables.HasGlobal(name))
                return 1;
            double value = variables.GetGlobal(name).AsNumber();
            return value >= 1 ? (int)value : 1;
        }
    }
}
