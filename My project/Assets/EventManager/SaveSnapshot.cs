using System;
using System.Collections.Generic;

namespace Game
{
    /// <summary>
    /// The scene half of a load (Flax <c>Runtime/SaveSnapshot.cs</c>): the one object the
    /// engine-free runtime cannot touch. <see cref="LoadScene"/> replaces the loaded scenes with
    /// the saved level and answers false when that scene is not there; <see cref="AddScene"/>
    /// puts one additive overlay back on top.
    /// </summary>
    public interface ISaveSceneBridge
    {
        bool LoadScene(string name);
        void AddScene(string name);
    }

    /// <summary>
    /// The parts of a save that 40d fills in: one record per sheet, one record per spawned root
    /// and one per rolled item. Capture asks for a list; restore hands one back, in the order the
    /// load calls them. A hook that is not set leaves its section untouched (and says so once when
    /// the save has something to put back), so 40c works before 40d lands.
    /// </summary>
    public sealed class SaveSnapshotHooks
    {
        /// <summary>One sentence about something the load could not do. Never throws.</summary>
        public Action<string> Warn;

        public Func<List<SaveActor>> CaptureActors;
        public Func<List<SaveSpawned>> CaptureSpawns;
        public Func<List<SaveItemRoll>> CaptureItems;

        public Action<List<SaveSpawned>> RestoreSpawns;
        public Action<List<SaveActor>> RestoreActors;
        public Action<List<SaveItemRoll>> RestoreItems;

        internal void Say(string message)
        {
            if (Warn != null)
                Warn(message);
        }
    }

    /// <summary>
    /// The global, scene, actor and spawned half of a save (Flax task 30 parts B–D, port task 40c):
    /// every global, the scene that was playing, its additive overlays, the level's place in the
    /// run, and — through <see cref="SaveSnapshotHooks"/> — every sheet, every spawned root and
    /// every rolled item.
    ///
    /// The order is the point. Reloading a scene runs that scene's <c>when scene starts</c> code,
    /// which writes globals and resets state. A load therefore reloads every scene first, writes
    /// the saved globals next, recreates the spawned roots, applies the actor records, and
    /// reattaches the rolled items last. Restored first, the globals would be overwritten by the
    /// level that was just reloaded.
    /// </summary>
    /// <summary>
    /// Which level name the runtime holds after a load (62g). A Misty scene load finishes between
    /// frames, so the runtime reloads with <c>LoadSceneAsync</c> and applies the save later; the name
    /// must then be the level that was loaded, or the next save would still name the level the game
    /// came from. A save with no level name reloads nothing, so the current name stays. Engine-free,
    /// so the harness checks it.
    /// </summary>
    public static class SceneNaming
    {
        /// <summary>The name to hold after a load: the saved level when the save named one, else
        /// the name the game already had.</summary>
        public static string AfterLoad(string savedSceneName, string currentSceneName)
        {
            return string.IsNullOrEmpty(savedSceneName) ? currentSceneName ?? "" : savedSceneName;
        }
    }

    public static class SaveSnapshot
    {
        /// <summary>The global a sheet reads as its level's name. Nothing writes it until task 45
        /// lands, so the scene section comes out empty today.</summary>
        public const string LevelNameVariable = "LevelName";

        /// <summary>The global a sheet reads as its level's 1-based number. Also task 45.</summary>
        public const string LevelNumberVariable = "LevelNumber";

        /// <summary>
        /// The save for the running game: the scene section the bridge filled in, every global,
        /// and the sections the hooks answer for. The RNG seed stays empty until the port has a
        /// seeded random.
        /// </summary>
        public static SaveData Capture(EventVariables variables, SaveScene scene, SaveSnapshotHooks hooks = null)
        {
            if (variables == null)
                throw new ArgumentNullException(nameof(variables));
            hooks ??= new SaveSnapshotHooks();

            var data = new SaveData();
            data.Scene = CaptureScene(variables, scene);
            data.Globals.AddRange(CaptureGlobals(variables));
            if (hooks.CaptureSpawns != null)
                AddRange(data.Spawned, hooks.CaptureSpawns());
            if (hooks.CaptureActors != null)
                AddRange(data.Actors, hooks.CaptureActors());
            if (hooks.CaptureItems != null)
                AddRange(data.Items, hooks.CaptureItems());
            data.EnsureSections();
            return data;
        }

        /// <summary>
        /// The scene section: the level that was playing, its overlays once each in load order,
        /// and the run's level name and number read from the globals the sheets read.
        /// </summary>
        public static SaveScene CaptureScene(EventVariables variables, SaveScene scene)
        {
            var saved = new SaveScene { Name = scene?.Name?.Trim() ?? "" };
            if (scene?.Additive != null)
            {
                foreach (string overlay in scene.Additive)
                    AddOverlay(saved, overlay);
            }
            saved.LevelName = ReadText(variables, LevelNameVariable);
            saved.LevelNumber = ReadNumber(variables, LevelNumberVariable);
            return saved;
        }

        /// <summary>Every global as one section, sorted by name so two runs that set the same
        /// globals write byte-identical files. Each value keeps its kind.</summary>
        public static List<SaveVariable> CaptureGlobals(EventVariables variables)
        {
            var saved = new List<SaveVariable>();
            if (variables == null)
                return saved;
            var names = new List<string>(variables.GlobalNames);
            names.Sort(StringComparer.Ordinal);
            foreach (string name in names)
                saved.Add(SaveVariable.FromBox(name, variables.GetGlobal(name)));
            // Global keyed tables (GTA2 language upgrade 1) are saved beside the plain globals.
            var tableNames = new List<string>(variables.GlobalTableNames);
            tableNames.Sort(StringComparer.Ordinal);
            foreach (string name in tableNames)
                saved.Add(SaveVariable.FromTable(name, variables.CopyGlobalTable(name)));
            return saved;
        }

        /// <summary>
        /// Reloads the saved scene, then its overlays, then writes the globals back, then
        /// recreates the spawned roots, then applies the actor records, and finally reattaches the
        /// rolled items. A save whose level is gone is refused **before anything changes** — a
        /// half-loaded save is worse than no load. Returns false and says one sentence when the
        /// load was refused.
        /// </summary>
        public static bool Load(EventVariables variables, ItemAffixes affixes, SaveData data,
            ISaveSceneBridge scene, SaveSnapshotHooks hooks = null, bool sceneAlreadyLoaded = false)
        {
            if (variables == null)
                throw new ArgumentNullException(nameof(variables));
            if (data == null)
                throw new ArgumentNullException(nameof(data));
            hooks ??= new SaveSnapshotHooks();
            data.EnsureSections();

            // A Misty scene load finishes between frames, so the runtime reloads first and calls
            // this again with `sceneAlreadyLoaded: true` once the fresh scene is in place. Then the
            // saved state lands on the new objects, not on the ones the load replaced.
            string sceneName = data.Scene.Name ?? "";
            if (sceneName.Length > 0 && sceneAlreadyLoaded)
            {
                // The runtime already reloaded this level; asking again would wipe the state.
            }
            else if (sceneName.Length > 0)
            {
                if (scene == null || !scene.LoadScene(sceneName))
                {
                    hooks.Say("The save was made in the scene \"" + sceneName +
                        "\", which is not in this project, so the game was not loaded. The current game was left alone.");
                    return false;
                }
            }

            foreach (string overlay in data.Scene.Additive)
            {
                if (string.IsNullOrWhiteSpace(overlay))
                    continue;
                if (scene == null)
                {
                    hooks.Say("The save expects the scene \"" + overlay +
                        "\" on top of its level, but there is no way to add scenes here, so it was left out.");
                    continue;
                }
                scene.AddScene(overlay);
            }

            // After the scene's own start code, or that code would overwrite the restored run.
            RestoreGlobals(variables, data);

            // The reloaded scene brought fresh item actors, so the old registry's records are
            // dead weight — and a stale application would be taken off by the next unequip.
            affixes?.Clear();

            // Spawned roots have to exist before the actor records look them up by name.
            if (data.Spawned.Count > 0 && hooks.RestoreSpawns == null)
                hooks.Say("This build cannot put back the saved spawned objects yet, so they stay as they are.");
            hooks.RestoreSpawns?.Invoke(data.Spawned);

            if (data.Actors.Count > 0 && hooks.RestoreActors == null)
                hooks.Say("This build cannot put back the saved actors yet, so they stay as they are.");
            hooks.RestoreActors?.Invoke(data.Actors);

            // Rolls last: the item actors exist now, and the wearer's saved variables already hold
            // the stats those rolls added, which the restore records without adding again.
            if (data.Items.Count > 0 && hooks.RestoreItems == null)
                hooks.Say("This build cannot put back the saved item rolls yet, so they stay as they are.");
            hooks.RestoreItems?.Invoke(data.Items);
            return true;
        }

        /// <summary>
        /// Hands one restored set of globals to every sheet's store. Each target is **wiped
        /// first**, so a global the save never had is gone everywhere, exactly like the run it came
        /// from — a read that only wrote the names would leave every other sheet's old globals in
        /// place. The source store is skipped: it already holds the restored set.
        /// </summary>
        public static void ShareGlobals(EventVariables source, IEnumerable<EventVariables> targets)
        {
            if (source == null || targets == null)
                return;
            var names = new List<string>(source.GlobalNames);
            var values = new List<ValueBox>(names.Count);
            foreach (string name in names)
                values.Add(ValueBox.Copy(source.GetGlobal(name)));
            var tableNames = new List<string>(source.GlobalTableNames);
            var tableValues = new List<List<KeyValuePair<string, ValueBox>>>(tableNames.Count);
            foreach (string name in tableNames)
                tableValues.Add(source.CopyGlobalTable(name));

            foreach (EventVariables target in targets)
            {
                if (target == null || ReferenceEquals(target, source))
                    continue;
                target.WipeGlobals();
                for (int i = 0; i < names.Count; i++)
                    target.SetGlobal(names[i], values[i]);
                for (int i = 0; i < tableNames.Count; i++)
                    target.SetGlobalTable(tableNames[i], tableValues[i]);
            }
        }

        /// <summary>
        /// Puts the globals back. They are replaced, not merged: a global the save never had is
        /// gone, exactly like the run it came from. The scene section is the save's own record of
        /// the level, so it wins over a hand-edited global; when it has nothing to say, the global
        /// that was just restored is the next best answer.
        /// </summary>
        public static void RestoreGlobals(EventVariables variables, SaveData data)
        {
            if (variables == null)
                throw new ArgumentNullException(nameof(variables));
            if (data == null)
                throw new ArgumentNullException(nameof(data));
            data.EnsureSections();

            variables.WipeGlobals();
            foreach (SaveVariable saved in data.Globals)
            {
                if (saved == null || string.IsNullOrEmpty(saved.Name))
                    continue;
                if (string.Equals((saved.Kind ?? "").Trim(), "table", StringComparison.OrdinalIgnoreCase))
                    variables.SetGlobalTable(saved.Name, saved.ToTableEntries());
                else
                    variables.SetGlobal(saved.Name, saved.ToBox());
            }

            string levelName = data.Scene.LevelName ?? "";
            if (levelName.Length == 0 && variables.HasGlobal(LevelNameVariable))
                levelName = variables.GetGlobal(LevelNameVariable).AsText();
            if (levelName.Length > 0)
                variables.SetGlobal(LevelNameVariable, ValueBox.OfText(levelName));

            int levelNumber = data.Scene.LevelNumber;
            if (levelNumber <= 0 && variables.HasGlobal(LevelNumberVariable))
                levelNumber = (int)Math.Round(variables.GetGlobal(LevelNumberVariable).AsNumber());
            if (levelNumber > 0)
                variables.SetGlobal(LevelNumberVariable, ValueBox.OfNumber(levelNumber));

            // The level clock (Flax's Levels.Resume) waits for task 45, which owns the level run.
        }

        private static void AddOverlay(SaveScene scene, string overlay)
        {
            if (string.IsNullOrWhiteSpace(overlay))
                return;
            string trimmed = overlay.Trim();
            if (string.Equals(trimmed, scene.Name, StringComparison.OrdinalIgnoreCase))
                return;
            foreach (string existing in scene.Additive)
            {
                if (string.Equals(existing, trimmed, StringComparison.OrdinalIgnoreCase))
                    return;
            }
            scene.Additive.Add(trimmed);
        }

        private static string ReadText(EventVariables variables, string name)
        {
            return variables != null && variables.HasGlobal(name) ? variables.GetGlobal(name).AsText() : "";
        }

        private static int ReadNumber(EventVariables variables, string name)
        {
            return variables != null && variables.HasGlobal(name)
                ? (int)Math.Round(variables.GetGlobal(name).AsNumber())
                : 0;
        }

        private static void AddRange<T>(List<T> target, List<T> source)
        {
            if (source == null)
                return;
            foreach (T item in source)
            {
                if (item != null)
                    target.Add(item);
            }
        }
    }
}
