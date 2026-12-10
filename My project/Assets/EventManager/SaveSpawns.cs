using System;
using System.Collections.Generic;

namespace Game
{
    /// <summary>
    /// One spawned root as a save reads it (Flax <c>Runtime/SaveSpawns.cs</c>, port task 40d). Only
    /// a root is recorded: a prefab or clone brings its own children back, and a scene that was
    /// added is already part of the scene section.
    /// </summary>
    public sealed class SaveSpawnedView
    {
        /// <summary><c>prefab</c>, <c>scene</c> or <c>clone</c>.</summary>
        public string Kind = SaveSpawned.KindPrefab;
        /// <summary>The template or asset name the spawn word wrote.</summary>
        public string Source = "";
        public string Name = "";
        /// <summary>The parent actor's name, or empty at the scene root.</summary>
        public string Parent = "";
        public SaveTransform Transform = new SaveTransform();
        public bool Active = true;
    }

    /// <summary>
    /// The spawned-actor half of a save (Flax task 30 part D, port task 40d): the prefab and clone
    /// roots the run created, so a load can recreate them **before** the per-actor records put
    /// their sheets back.
    ///
    /// The runtime remembers the kind when a spawn happens
    /// (<c>EventRuntime.MarkSpawnedRoot</c>), so capture never guesses whether a name was a prefab
    /// asset, a clone template or a scene. A load recreates prefabs first and clones second, then
    /// parents every root (once all of them exist), and only then writes the saved transforms and
    /// active flags — a parent can move a child, and the saved world transform is what matters.
    /// </summary>
    public static class SaveSpawns
    {
        /// <summary>What a restore did: roots recreated, roots the save could not provide, and
        /// records deliberately left to another section.</summary>
        public class Result
        {
            public int Recreated;
            public List<string> Failed = new List<string>();
            public List<string> Skipped = new List<string>();
        }

        /// <summary>Every spawned root as one record, sorted by name then source, so two runs with
        /// the same spawns write byte-identical files.</summary>
        public static List<SaveSpawned> Capture(IEnumerable<SaveSpawnedView> views)
        {
            var saved = new List<SaveSpawned>();
            if (views == null)
                return saved;

            var roots = new List<SaveSpawnedView>();
            foreach (SaveSpawnedView view in views)
            {
                if (view != null && !string.IsNullOrEmpty(view.Kind) && !string.IsNullOrEmpty(view.Source))
                    roots.Add(view);
            }
            roots.Sort((left, right) =>
            {
                int byName = string.CompareOrdinal(left.Name ?? "", right.Name ?? "");
                return byName != 0 ? byName : string.CompareOrdinal(left.Source ?? "", right.Source ?? "");
            });

            foreach (SaveSpawnedView view in roots)
            {
                saved.Add(new SaveSpawned
                {
                    Kind = view.Kind,
                    Source = view.Source,
                    Name = view.Name ?? "",
                    Parent = view.Parent ?? "",
                    Active = view.Active,
                    Transform = CopyTransform(view.Transform),
                });
            }
            return saved;
        }

        /// <summary>
        /// Recreates the save's prefab and clone roots.
        ///
        /// <paramref name="create"/> is the bridge's engine half: it loads a prefab asset or clones
        /// a template and returns the new root, or null when the source is gone.
        /// <paramref name="markSpawnedRoot"/> records what the root is, so a second save of the same
        /// run still knows. <paramref name="finish"/> names the root and attaches its sheet,
        /// because both need the engine object. Scene-kind records are skipped: the scene section
        /// already re-adds those scenes with their trees.
        /// </summary>
        public static Result Restore(SaveData data,
            Func<SaveSpawned, object> create,
            Action<object, SaveSpawned> finish = null,
            Action<object, object> setParent = null,
            Action<object, SaveTransform> applyTransform = null,
            Action<object, bool> applyActive = null,
            Func<string, object> findActor = null,
            Action<object, SaveSpawned> markSpawnedRoot = null,
            Action<string> warn = null)
        {
            if (data == null)
                throw new ArgumentNullException(nameof(data));
            data.EnsureSections();
            if (warn == null)
                warn = _ => { };
            var result = new Result();
            if (create == null)
            {
                if (data.Spawned.Count > 0)
                    warn("The save has " + data.Spawned.Count +
                        " spawned actor(s), but there is no way to recreate them here, so they were left out.");
                return result;
            }

            var created = new List<KeyValuePair<SaveSpawned, object>>();
            // Prefabs first: a clone's template may be a prefab root this same load creates, so the
            // clone must be able to find it.
            AddCreated(data, SaveSpawned.KindPrefab, create, finish, markSpawnedRoot, warn, result, created);
            AddCreated(data, SaveSpawned.KindClone, create, finish, markSpawnedRoot, warn, result, created);

            foreach (SaveSpawned saved in data.Spawned)
            {
                if (saved == null)
                    continue;
                string kind = (saved.Kind ?? "").Trim().ToLowerInvariant();
                if (kind == SaveSpawned.KindScene)
                    result.Skipped.Add(saved.Name ?? "");
                else if (kind != SaveSpawned.KindPrefab && kind != SaveSpawned.KindClone)
                {
                    warn("The save says \"" + saved.Name + "\" was spawned as \"" + saved.Kind +
                        "\", which this build does not know how to recreate, so it was skipped.");
                    result.Skipped.Add(saved.Name ?? "");
                }
            }

            // Parents after every root exists, so a child can name a root created later.
            foreach (KeyValuePair<SaveSpawned, object> entry in created)
            {
                string parentName = entry.Key.Parent ?? "";
                if (parentName.Length == 0)
                    continue;
                object parent = findActor == null ? null : findActor(parentName);
                if (parent == null)
                {
                    warn("The save's spawned \"" + entry.Key.Name + "\" was parented to \"" + parentName +
                        "\", which is not here, so it stays at the scene root.");
                    continue;
                }
                if (setParent != null)
                    setParent(entry.Value, parent);
            }

            // Transforms last: setting a parent can move a child.
            foreach (KeyValuePair<SaveSpawned, object> entry in created)
            {
                if (applyTransform != null)
                    applyTransform(entry.Value, entry.Key.Transform ?? new SaveTransform());
                if (applyActive != null)
                    applyActive(entry.Value, entry.Key.Active);
            }

            result.Recreated = created.Count;
            return result;
        }

        private static void AddCreated(SaveData data, string kind, Func<SaveSpawned, object> create,
            Action<object, SaveSpawned> finish, Action<object, SaveSpawned> markSpawnedRoot,
            Action<string> warn, Result result, List<KeyValuePair<SaveSpawned, object>> created)
        {
            foreach (SaveSpawned saved in data.Spawned)
            {
                if (saved == null)
                    continue;
                if (!string.Equals((saved.Kind ?? "").Trim(), kind, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (string.IsNullOrEmpty(saved.Source))
                {
                    warn("The save's spawned \"" + saved.Name + "\" has no source to recreate it from, so it was skipped.");
                    result.Failed.Add(saved.Name ?? "");
                    continue;
                }

                object actor = create(saved);
                if (actor == null)
                {
                    warn("The save's spawned \"" + saved.Name + "\" from \"" + saved.Source +
                        "\" could not be recreated, so it was skipped.");
                    result.Failed.Add(saved.Name ?? "");
                    continue;
                }

                if (markSpawnedRoot != null)
                    markSpawnedRoot(actor, saved);
                if (finish != null)
                    finish(actor, saved);
                created.Add(new KeyValuePair<SaveSpawned, object>(saved, actor));
            }
        }

        private static SaveTransform CopyTransform(SaveTransform transform)
        {
            if (transform == null)
                return new SaveTransform();
            return new SaveTransform
            {
                Position = new SaveVector
                {
                    X = transform.Position?.X ?? 0,
                    Y = transform.Position?.Y ?? 0,
                    Z = transform.Position?.Z ?? 0,
                },
                Orientation = new SaveQuaternion
                {
                    X = transform.Orientation?.X ?? 0,
                    Y = transform.Orientation?.Y ?? 0,
                    Z = transform.Orientation?.Z ?? 0,
                    W = transform.Orientation?.W ?? 1,
                },
                Scale = new SaveVector
                {
                    X = transform.Scale?.X ?? 1,
                    Y = transform.Scale?.Y ?? 1,
                    Z = transform.Scale?.Z ?? 1,
                },
            };
        }
    }
}
