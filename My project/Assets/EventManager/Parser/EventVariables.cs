using System;
using System.Collections.Generic;

namespace Game
{
    public class EventVariables
    {
        public Action<string> OnWarning = message => { };

        private readonly Dictionary<string, ValueBox> globals = new Dictionary<string, ValueBox>();
        private readonly Dictionary<object, Dictionary<string, ValueBox>> locals = new Dictionary<object, Dictionary<string, ValueBox>>();
        // GTA2 language upgrade 1: keyed tables (arrays / dictionaries). A global table is
        // `Respect` with keys "Zaibatsu", "Loonies"; a local table is `my Inventory`. Tables
        // live beside the plain variables and share their names: writing a key to a name that
        // held a plain value turns it into a table.
        private readonly Dictionary<string, Dictionary<string, ValueBox>> globalTables = new Dictionary<string, Dictionary<string, ValueBox>>();
        private readonly Dictionary<object, Dictionary<string, Dictionary<string, ValueBox>>> localTables =
            new Dictionary<object, Dictionary<string, Dictionary<string, ValueBox>>>();
        private readonly HashSet<string> warnedGlobalNames = new HashSet<string>();
        private readonly HashSet<string> warnedLocalKeys = new HashSet<string>();
        private readonly HashSet<string> warnedGlobalTableKeys = new HashSet<string>();
        private readonly HashSet<string> warnedLocalTableKeys = new HashSet<string>();
        /// <summary>The checkpoint written by <c>save stats</c> (Task 16 Part G).</summary>
        private Dictionary<string, ValueBox> savedStats;
        private Dictionary<string, Dictionary<string, ValueBox>> savedStatsTables;

        public ValueBox GetGlobal(string name)
        {
            ValueBox value;
            if (globals.TryGetValue(name, out value))
                return value;
            WarnOnce(warnedGlobalNames, name, name, "a plain global");
            return new ValueBox();
        }

        public void SetGlobal(string name, ValueBox value)
        {
            globals[name] = ValueBox.Copy(value);
            lowerGlobalNames = null;
        }

        /// <summary>Every global name written so far, for the data lookup's row/field discovery.</summary>
        public IEnumerable<string> GlobalNames { get { return globals.Keys; } }

        /// <summary>Every global table written so far (GTA2 language upgrade 1).</summary>
        public IEnumerable<string> GlobalTableNames { get { return globalTables.Keys; } }

        private Dictionary<string, string> lowerGlobalNames;

        /// <summary>
        /// The global that holds a data field (Task 29 Part C), matched exactly first and then
        /// case-insensitively, so <c>field "damage" of "sword"</c> still reaches <c>Sword Damage</c>.
        /// Returns null when no global carries that name. The lowercase index is built on demand and
        /// dropped whenever a new global is written.
        /// </summary>
        public string FindGlobalName(string name)
        {
            if (string.IsNullOrEmpty(name))
                return null;
            if (globals.ContainsKey(name))
                return name;
            if (lowerGlobalNames == null)
            {
                lowerGlobalNames = new Dictionary<string, string>();
                foreach (var key in globals.Keys)
                {
                    string lower = key.ToLowerInvariant();
                    if (!lowerGlobalNames.ContainsKey(lower))
                        lowerGlobalNames[lower] = key;
                }
            }
            string actual;
            return lowerGlobalNames.TryGetValue(name.ToLowerInvariant(), out actual) ? actual : null;
        }

        public bool HasGlobal(string name)
        {
            return globals.ContainsKey(name);
        }

        // ---- keyed tables (GTA2 language upgrade 1) ----

        /// <summary>True when that name holds a global table.</summary>
        public bool HasGlobalTable(string name)
        {
            return globalTables.ContainsKey(name);
        }

        /// <summary>True when a plain global (not a table) has that name.</summary>
        public bool HasGlobalScalar(string name)
        {
            return globals.ContainsKey(name);
        }

        /// <summary>The table's keys and values, copied and sorted by key for a save.</summary>
        public List<KeyValuePair<string, ValueBox>> CopyGlobalTable(string name)
        {
            var copy = new List<KeyValuePair<string, ValueBox>>();
            Dictionary<string, ValueBox> table;
            if (!globalTables.TryGetValue(name, out table))
                return copy;
            var keys = new List<string>(table.Keys);
            keys.Sort(StringComparer.Ordinal);
            foreach (string key in keys)
                copy.Add(new KeyValuePair<string, ValueBox>(key, ValueBox.Copy(table[key])));
            return copy;
        }

        public void SetGlobalTable(string name, IEnumerable<KeyValuePair<string, ValueBox>> entries)
        {
            var table = new Dictionary<string, ValueBox>();
            if (entries != null)
            {
                foreach (var pair in entries)
                    table[pair.Key] = ValueBox.Copy(pair.Value);
            }
            globalTables[name] = table;
            globals.Remove(name);
            lowerGlobalNames = null;
        }

        public void SetGlobalKey(string name, string key, ValueBox value)
        {
            Dictionary<string, ValueBox> table;
            if (!globalTables.TryGetValue(name, out table))
            {
                table = new Dictionary<string, ValueBox>();
                globalTables[name] = table;
            }
            globals.Remove(name);
            table[key ?? ""] = ValueBox.Copy(value);
            lowerGlobalNames = null;
        }

        public bool TryGetGlobalKey(string name, string key, out ValueBox value)
        {
            value = new ValueBox();
            Dictionary<string, ValueBox> table;
            if (!globalTables.TryGetValue(name, out table))
                return false;
            ValueBox stored;
            if (!table.TryGetValue(key ?? "", out stored))
                return false;
            value = stored;
            return true;
        }

        public bool HasGlobalKey(string name, string key)
        {
            Dictionary<string, ValueBox> table;
            return globalTables.TryGetValue(name, out table) && table.ContainsKey(key ?? "");
        }

        /// <summary>One table key, or 0 / "" / false with a one-time warning when it was never set.</summary>
        public ValueBox GetGlobalKey(string name, string key)
        {
            ValueBox value;
            if (TryGetGlobalKey(name, key, out value))
                return value;
            WarnOnce(warnedGlobalTableKeys, name + " :: " + key, key, "table " + name);
            return new ValueBox();
        }

        public void RemoveGlobalKey(string name, string key)
        {
            Dictionary<string, ValueBox> table;
            if (globalTables.TryGetValue(name, out table))
                table.Remove(key ?? "");
        }

        /// <summary><c>clear Respect</c>: drops every key of a global table.</summary>
        public void ClearGlobalTable(string name)
        {
            globalTables.Remove(name);
        }

        public int GlobalKeyCount(string name)
        {
            Dictionary<string, ValueBox> table;
            return globalTables.TryGetValue(name, out table) ? table.Count : 0;
        }

        // ---- per-actor keyed tables ----

        public bool HasLocalTable(object host, string name)
        {
            Dictionary<string, Dictionary<string, ValueBox>> tables;
            return localTables.TryGetValue(host, out tables) && tables.ContainsKey(name);
        }

        public bool HasLocalScalar(object host, string name)
        {
            Dictionary<string, ValueBox> bucket;
            return locals.TryGetValue(host, out bucket) && bucket.ContainsKey(name);
        }

        public List<KeyValuePair<string, ValueBox>> CopyLocalTable(object host, string name)
        {
            var copy = new List<KeyValuePair<string, ValueBox>>();
            Dictionary<string, Dictionary<string, ValueBox>> tables;
            Dictionary<string, ValueBox> table;
            if (!localTables.TryGetValue(host, out tables) || !tables.TryGetValue(name, out table))
                return copy;
            var keys = new List<string>(table.Keys);
            keys.Sort(StringComparer.Ordinal);
            foreach (string key in keys)
                copy.Add(new KeyValuePair<string, ValueBox>(key, ValueBox.Copy(table[key])));
            return copy;
        }

        public void SetLocalTable(object host, string name, IEnumerable<KeyValuePair<string, ValueBox>> entries)
        {
            var table = new Dictionary<string, ValueBox>();
            if (entries != null)
            {
                foreach (var pair in entries)
                    table[pair.Key] = ValueBox.Copy(pair.Value);
            }
            FindLocalTables(host)[name] = table;
            Dictionary<string, ValueBox> bucket;
            if (locals.TryGetValue(host, out bucket))
                bucket.Remove(name);
        }

        public void SetLocalKey(object host, string tableName, string key, ValueBox value)
        {
            var tables = FindLocalTables(host);
            Dictionary<string, ValueBox> table;
            if (!tables.TryGetValue(tableName, out table))
            {
                table = new Dictionary<string, ValueBox>();
                tables[tableName] = table;
            }
            Dictionary<string, ValueBox> bucket;
            if (locals.TryGetValue(host, out bucket))
                bucket.Remove(tableName);
            table[key ?? ""] = ValueBox.Copy(value);
        }

        public bool TryGetLocalKey(object host, string tableName, string key, out ValueBox value)
        {
            value = new ValueBox();
            Dictionary<string, Dictionary<string, ValueBox>> tables;
            Dictionary<string, ValueBox> table;
            if (!localTables.TryGetValue(host, out tables) || !tables.TryGetValue(tableName, out table))
                return false;
            ValueBox stored;
            if (!table.TryGetValue(key ?? "", out stored))
                return false;
            value = stored;
            return true;
        }

        public bool HasLocalKey(object host, string tableName, string key)
        {
            Dictionary<string, Dictionary<string, ValueBox>> tables;
            Dictionary<string, ValueBox> table;
            return localTables.TryGetValue(host, out tables) && tables.TryGetValue(tableName, out table) &&
                   table.ContainsKey(key ?? "");
        }

        /// <summary>One local table key, or 0 / "" / false with a one-time warning when it was never set.</summary>
        public ValueBox GetLocalKey(object host, string tableName, string key)
        {
            ValueBox value;
            if (TryGetLocalKey(host, tableName, key, out value))
                return value;
            WarnOnce(warnedLocalTableKeys, LocalKey(host, tableName) + " :: " + key, key,
                DescribeHost(host) + " table " + tableName);
            return new ValueBox();
        }

        public void RemoveLocalKey(object host, string tableName, string key)
        {
            Dictionary<string, Dictionary<string, ValueBox>> tables;
            Dictionary<string, ValueBox> table;
            if (localTables.TryGetValue(host, out tables) && tables.TryGetValue(tableName, out table))
                table.Remove(key ?? "");
        }

        /// <summary><c>clear my Respect</c>: drops every key of one actor's local table.</summary>
        public void ClearLocalTable(object host, string tableName)
        {
            Dictionary<string, Dictionary<string, ValueBox>> tables;
            if (localTables.TryGetValue(host, out tables))
                tables.Remove(tableName);
        }

        public int LocalKeyCount(object host, string tableName)
        {
            Dictionary<string, Dictionary<string, ValueBox>> tables;
            Dictionary<string, ValueBox> table;
            return localTables.TryGetValue(host, out tables) && tables.TryGetValue(tableName, out table)
                ? table.Count
                : 0;
        }

        /// <summary><c>save stats</c>: keeps a copy of every global, so a later
        /// <c>load stats</c> can put the run back the way it was.</summary>
        public void SaveStats()
        {
            savedStats = new Dictionary<string, ValueBox>();
            foreach (var pair in globals)
                savedStats[pair.Key] = ValueBox.Copy(pair.Value);
            savedStatsTables = new Dictionary<string, Dictionary<string, ValueBox>>();
            foreach (var table in globalTables)
            {
                var copy = new Dictionary<string, ValueBox>();
                foreach (var pair in table.Value)
                    copy[pair.Key] = ValueBox.Copy(pair.Value);
                savedStatsTables[table.Key] = copy;
            }
        }

        /// <summary><c>load stats</c>: replaces the globals with the last saved checkpoint.
        /// Returns false when nothing has been saved yet.</summary>
        public bool LoadStats()
        {
            if (savedStats == null)
                return false;
            globals.Clear();
            foreach (var pair in savedStats)
                globals[pair.Key] = ValueBox.Copy(pair.Value);
            globalTables.Clear();
            if (savedStatsTables != null)
            {
                foreach (var table in savedStatsTables)
                {
                    var copy = new Dictionary<string, ValueBox>();
                    foreach (var pair in table.Value)
                        copy[pair.Key] = ValueBox.Copy(pair.Value);
                    globalTables[table.Key] = copy;
                }
            }
            warnedGlobalNames.Clear();
            warnedGlobalTableKeys.Clear();
            lowerGlobalNames = null;
            return true;
        }

        /// <summary><c>wipe game variables</c>: forgets every global, for a new game.</summary>
        public void WipeGlobals()
        {
            globals.Clear();
            globalTables.Clear();
            warnedGlobalNames.Clear();
            warnedGlobalTableKeys.Clear();
            lowerGlobalNames = null;
        }

        public ValueBox GetLocal(object host, string name)
        {
            var bucket = FindLocals(host);
            ValueBox value;
            if (bucket.TryGetValue(name, out value))
                return value;
            WarnOnce(warnedLocalKeys, LocalKey(host, name), name, DescribeHost(host));
            return new ValueBox();
        }

        public void SetLocal(object host, string name, ValueBox value)
        {
            FindLocals(host)[name] = ValueBox.Copy(value);
        }

        /// <summary>
        /// Every per-object variable written for this host, sorted by name (Task 30 Part C).
        /// A save copies these so a reloaded scene keeps its counters and health; the sorted
        /// order keeps two runs with the same values writing the same file. Table names are
        /// included, so a save copies keyed tables too (GTA2 language upgrade 1).
        /// </summary>
        public IEnumerable<string> LocalNames(object host)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            Dictionary<string, ValueBox> bucket;
            if (locals.TryGetValue(host, out bucket))
            {
                foreach (string name in bucket.Keys)
                    names.Add(name);
            }
            Dictionary<string, Dictionary<string, ValueBox>> tables;
            if (localTables.TryGetValue(host, out tables))
            {
                foreach (string name in tables.Keys)
                    names.Add(name);
            }
            if (names.Count == 0)
                return Array.Empty<string>();
            var sorted = new List<string>(names);
            sorted.Sort(StringComparer.Ordinal);
            return sorted;
        }

        /// <summary>Removes one per-object variable (used when construction state ends).</summary>
        public void RemoveLocal(object host, string name)
        {
            if (locals.TryGetValue(host, out var bucket))
                bucket.Remove(name);
        }

        public bool HasLocal(object host, string name)
        {
            Dictionary<string, ValueBox> bucket;
            return locals.TryGetValue(host, out bucket) && bucket.ContainsKey(name);
        }

        public EventVariables CarryValuesFrom(EventVariables previous, Func<string, bool> nameSurvives)
        {
            foreach (var pair in previous.globals)
            {
                if (nameSurvives(pair.Key))
                    globals[pair.Key] = ValueBox.Copy(pair.Value);
            }
            foreach (var table in previous.globalTables)
            {
                if (!nameSurvives(table.Key))
                    continue;
                var copy = new Dictionary<string, ValueBox>();
                foreach (var pair in table.Value)
                    copy[pair.Key] = ValueBox.Copy(pair.Value);
                globalTables[table.Key] = copy;
            }
            foreach (var pair in previous.locals)
            {
                foreach (var nameValue in pair.Value)
                {
                    if (nameSurvives(nameValue.Key))
                        FindLocals(pair.Key)[nameValue.Key] = ValueBox.Copy(nameValue.Value);
                }
            }
            foreach (var hostTables in previous.localTables)
            {
                foreach (var table in hostTables.Value)
                {
                    if (!nameSurvives(table.Key))
                        continue;
                    var copy = new Dictionary<string, ValueBox>();
                    foreach (var pair in table.Value)
                        copy[pair.Key] = ValueBox.Copy(pair.Value);
                    FindLocalTables(hostTables.Key)[table.Key] = copy;
                }
            }
            foreach (var name in previous.warnedGlobalNames)
                warnedGlobalNames.Add(name);
            foreach (var key in previous.warnedLocalKeys)
                warnedLocalKeys.Add(key);
            foreach (var key in previous.warnedGlobalTableKeys)
                warnedGlobalTableKeys.Add(key);
            foreach (var key in previous.warnedLocalTableKeys)
                warnedLocalTableKeys.Add(key);
            return this;
        }

        private Dictionary<string, ValueBox> FindLocals(object host)
        {
            Dictionary<string, ValueBox> bucket;
            if (!locals.TryGetValue(host, out bucket))
            {
                bucket = new Dictionary<string, ValueBox>();
                locals[host] = bucket;
            }
            return bucket;
        }

        private Dictionary<string, Dictionary<string, ValueBox>> FindLocalTables(object host)
        {
            Dictionary<string, Dictionary<string, ValueBox>> tables;
            if (!localTables.TryGetValue(host, out tables))
            {
                tables = new Dictionary<string, Dictionary<string, ValueBox>>();
                localTables[host] = tables;
            }
            return tables;
        }

        private static string LocalKey(object host, string name)
        {
            return DescribeHost(host) + " :: " + name;
        }

        private static string DescribeHost(object host)
        {
            string described = host == null ? "an unknown actor" : host.ToString();
            return described + "'s";
        }

        private void WarnOnce(HashSet<string> seen, string key, string name, string where)
        {
            if (seen.Contains(key))
                return;
            seen.Add(key);
            OnWarning($"the variable \u201C{name}\u201D was read before it was ever set (\u201C{where}\u201D) — it counts as 0 / \"\" / false");
        }
    }
}
