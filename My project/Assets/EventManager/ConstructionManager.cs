using System;
using System.Collections.Generic;

namespace Game
{
    /// <summary>
    /// RTS construction state (13.7d, port of Flax <c>Runtime/ConstructionManager.cs</c>): one
    /// building's construction progress, mirrored as <c>my build progress</c> so a sheet reads the
    /// same number the manager stores.
    ///
    /// Ported here: progress, the 100% completion mark, and the mirror every build statement writes.
    /// Left for the placement slice of 13.7d: <c>place … on grid</c> — the cell map, the
    /// <c>&lt;Building&gt;GridWidth</c> / <c>GridDepth</c> footprint and <c>BuildGridSize</c> — and
    /// the completion edge's trigger. Pure logic with no engine types, so the harness drives it.
    /// </summary>
    public class ConstructionManager
    {
        /// <summary>Progress at which a building counts as finished.</summary>
        public const double CompleteAt = 100.0;

        /// <summary>
        /// The mirrored local every build statement writes, spelled the way a sheet says it
        /// (`my build progress`), so the condition and the read-back need no second name. Flax
        /// mirrored `BuildProgress`; this port uses the words the language already documents.
        /// </summary>
        public const string ProgressVariable = "build progress";

        private sealed class BuildState
        {
            /// <summary>The template some future <c>place</c> recorded, or "" for a scene building.</summary>
            public string Building = "";
            public double Progress;
        }

        private readonly Dictionary<object, BuildState> _builds = new Dictionary<object, BuildState>();

        /// <summary>
        /// Starts construction on a freshly placed actor: progress 0 and the mirror written. The
        /// placement verb that calls it is not ported yet; a scene building gets its state from the
        /// first <see cref="SetProgress"/> instead.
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
        /// `set build progress to &lt;n&gt;`: clamps at 0 (and at <see cref="CompleteAt"/>, so a
        /// sheet cannot report 120% built) and mirrors the number.
        /// </summary>
        public void SetProgress(EventVariables variables, object actor, double value)
        {
            if (actor == null)
                return;
            value = Math.Max(0, Math.Min(CompleteAt, value));
            EnsureState(actor).Progress = value;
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

        /// <summary>Forgets a destroyed actor's progress and its mirror.</summary>
        public void Destroyed(EventVariables variables, object actor)
        {
            if (actor == null)
                return;
            _builds.Remove(actor);
            variables?.RemoveLocal(actor, ProgressVariable);
        }

        /// <summary>Clears all construction state for a scene restart / new session.</summary>
        public void Reset()
        {
            _builds.Clear();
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
    }
}
