using System;
using System.Collections.Generic;

namespace Game
{
    /// <summary>
    /// What the run spawned and still has (Flax <c>MarkSpawnedRoot</c>, port task 40d): the
    /// template each root came from and whether it was a prefab or a clone, so a save never has to
    /// guess whether a name was a prefab, a clone or a scene.
    ///
    /// A root that is destroyed must leave the table. A bullet that hit a wall is not part of the
    /// run any more, and a later save would otherwise recreate it. <see cref="Forget"/> is the
    /// destroy path's call; <see cref="Prune"/> is the safety net for a root that was destroyed
    /// without going through it.
    ///
    /// Engine-free on purpose: the table keys by object and the harness checks it with plain
    /// objects, the same way it checks the rest of the save half.
    /// </summary>
    public sealed class SpawnedRoots
    {
        /// <summary>One root's origin.</summary>
        public sealed class Record
        {
            public string Source = "";
            public string Kind = SaveSpawned.KindClone;
        }

        private readonly Dictionary<object, Record> roots = new Dictionary<object, Record>();

        /// <summary>Records that this root came from that template. Ignores a null root or an
        /// empty source, and keeps the kind when the caller does not know it.</summary>
        public void Mark(object actor, string source, string kind = "")
        {
            if (actor == null || string.IsNullOrEmpty(source))
                return;
            Record existing;
            string knownKind = roots.TryGetValue(actor, out existing) ? existing.Kind : "";
            string chosenKind = string.IsNullOrEmpty(kind) ? knownKind : kind;
            roots[actor] = new Record
            {
                Source = source,
                Kind = string.IsNullOrEmpty(chosenKind) ? SaveSpawned.KindClone : chosenKind,
            };
        }

        /// <summary>Drops a root that no longer exists, so a later save cannot recreate it.</summary>
        public void Forget(object actor)
        {
            if (actor != null)
                roots.Remove(actor);
        }

        public bool Has(object actor)
        {
            return actor != null && roots.ContainsKey(actor);
        }

        /// <summary>The template a spawned root came from, or "" when the run did not spawn it.</summary>
        public string SourceOf(object actor)
        {
            Record record;
            return actor != null && roots.TryGetValue(actor, out record) ? record.Source : "";
        }

        /// <summary>`prefab` or `clone` for a spawned root, or "" for a scene actor.</summary>
        public string KindOf(object actor)
        {
            Record record;
            return actor != null && roots.TryGetValue(actor, out record) ? record.Kind : "";
        }

        /// <summary>Every root still in the table, in no particular order.</summary>
        public List<object> Roots()
        {
            return new List<object>(roots.Keys);
        }

        /// <summary>How many roots there are. Not the same as <see cref="Roots"/> after a prune.</summary>
        public int Count => roots.Count;

        /// <summary>
        /// Drops every root the game answers as not alive, and answers how many were dropped. The
        /// game's own null check knows a destroyed object; the harness passes its own rule.
        /// </summary>
        public int Prune(Func<object, bool> alive)
        {
            if (alive == null)
                return 0;
            var stale = new List<object>();
            foreach (KeyValuePair<object, Record> pair in roots)
            {
                if (pair.Key == null || !alive(pair.Key))
                    stale.Add(pair.Key);
            }
            foreach (object actor in stale)
                roots.Remove(actor);
            return stale.Count;
        }

        /// <summary>Forgets every root, for a new game or a test.</summary>
        public void Clear()
        {
            roots.Clear();
        }
    }
}
