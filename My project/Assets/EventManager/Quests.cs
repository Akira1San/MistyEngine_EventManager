using System;
using System.Collections.Generic;
using System.Text;

namespace Game
{
    /// <summary>
    /// Mission objectives and their state (port task 41, Flax <c>Runtime/Quests.cs</c>). There is
    /// no manager object and no per-objective C#: the state is ordinary globals, so `when &lt;var&gt;
    /// changes`, a HUD <c>bind</c>, <c>save game</c> (task 40) and a reloaded scene all see it with
    /// no save section and nothing to rebuild.
    ///
    /// The two variables an objective owns, both written lazily:
    /// <list type="bullet">
    /// <item><c>Objective_&lt;Id&gt;_Text</c> — the line the tracker paints.</item>
    /// <item><c>Objective_&lt;Id&gt;_State</c> — 0 pending, 1 complete, 2 failed.</item>
    /// </list>
    ///
    /// An id is matched ignoring case, spaces and punctuation, so `reach lab`, `reach-lab` and
    /// `ReachLab` are one objective. A sheet never writes the two variables itself:
    /// <c>set objective</c>, <c>complete objective</c> and <c>fail objective</c> own them.
    ///
    /// Complete and failed are both terminal: completing a failed objective (or failing a
    /// completed one) changes nothing. Setting an objective's text again keeps its state, so a
    /// scene's <c>when scene starts</c> can re-stage the same objectives after a load without
    /// resetting what the run already did.
    /// </summary>
    public static class Quests
    {
        /// <summary>The prefix of every variable an objective owns.</summary>
        public const string Prefix = "Objective_";

        public const string TextSuffix = "_Text";
        public const string StateSuffix = "_State";

        public const int StatePending = 0;
        public const int StateComplete = 1;
        public const int StateFailed = 2;

        /// <summary>
        /// The runtime list the tracker is painted from. It holds the pending objectives' text in
        /// id order, so a completed or failed objective leaves the tracker on its own.
        /// </summary>
        public const string TrackerList = "ObjectiveList";

        /// <summary>
        /// An id reduced to lowercase letters and digits, so it can be part of a variable name and
        /// two spellings of one id reach the same variables. Returns "" for an id with no usable
        /// character.
        /// </summary>
        public static string Canonical(string id)
        {
            if (string.IsNullOrEmpty(id))
                return "";
            var builder = new StringBuilder(id.Length);
            foreach (char c in id.Trim())
                if (char.IsLetterOrDigit(c))
                    builder.Append(char.ToLowerInvariant(c));
            return builder.ToString();
        }

        /// <summary>True when two ids name the same objective (`reach lab` / `reach_lab`).</summary>
        public static bool SameId(string a, string b)
        {
            return string.Equals(Canonical(a), Canonical(b), StringComparison.OrdinalIgnoreCase);
        }

        public static string TextVariable(string id)
        {
            return Prefix + Canonical(id) + TextSuffix;
        }

        public static string StateVariable(string id)
        {
            return Prefix + Canonical(id) + StateSuffix;
        }

        /// <summary>True when the objective was ever staged with <c>set objective</c>.</summary>
        public static bool Exists(EventVariables variables, string id)
        {
            string canonical = Canonical(id);
            if (canonical.Length == 0 || variables == null)
                return false;
            return variables.HasGlobal(TextVariable(canonical)) ||
                   variables.HasGlobal(StateVariable(canonical));
        }

        /// <summary>The tracker line, or "" for an objective nobody staged.</summary>
        public static string TextOf(EventVariables variables, string id)
        {
            return Exists(variables, id) ? variables.GetGlobal(TextVariable(id)).AsText() : "";
        }

        /// <summary><see cref="StatePending"/> (0), <see cref="StateComplete"/> (1) or <see cref="StateFailed"/> (2).</summary>
        public static int StateOf(EventVariables variables, string id)
        {
            if (!Exists(variables, id))
                return StatePending;
            string variable = StateVariable(id);
            if (!variables.HasGlobal(variable))
                return StatePending;
            return (int)Math.Round(variables.GetGlobal(variable).AsNumber());
        }

        /// <summary>True for a real objective that is still pending (the tracker shows it).</summary>
        public static bool IsPending(EventVariables variables, string id)
        {
            return Exists(variables, id) && StateOf(variables, id) == StatePending;
        }

        /// <summary>
        /// <c>set objective "&lt;id&gt;" to "&lt;text&gt;"</c>: stages the objective, or updates its
        /// text. A completed or failed objective keeps its state, so re-staging after a load never
        /// resets the run.
        /// </summary>
        public static void Set(EventVariables variables, string id, string text)
        {
            string canonical = Canonical(id);
            if (canonical.Length == 0 || variables == null)
                return;
            variables.SetGlobal(TextVariable(canonical), ValueBox.OfText(text ?? ""));
            if (!variables.HasGlobal(StateVariable(canonical)))
                variables.SetGlobal(StateVariable(canonical), ValueBox.OfNumber(StatePending));
        }

        /// <summary><c>complete objective "&lt;id&gt;"</c>. Returns true only for the transition.</summary>
        public static bool Complete(EventVariables variables, string id)
        {
            return Transition(variables, id, StateComplete);
        }

        /// <summary><c>fail objective "&lt;id&gt;"</c>. Returns true only for the transition.</summary>
        public static bool Fail(EventVariables variables, string id)
        {
            return Transition(variables, id, StateFailed);
        }

        private static bool Transition(EventVariables variables, string id, int state)
        {
            if (!Exists(variables, id) || StateOf(variables, id) != StatePending)
                return false;
            variables.SetGlobal(StateVariable(id), ValueBox.OfNumber(state));
            return true;
        }

        /// <summary>Every staged objective's id, sorted so the tracker order is stable.</summary>
        public static List<string> Ids(EventVariables variables)
        {
            var ids = new List<string>();
            if (variables == null)
                return ids;
            foreach (string name in variables.GlobalNames)
            {
                string id = IdOf(name);
                if (id.Length == 0)
                    continue;
                bool known = false;
                foreach (string existing in ids)
                    if (string.Equals(existing, id, StringComparison.OrdinalIgnoreCase))
                    {
                        known = true;
                        break;
                    }
                if (!known)
                    ids.Add(id);
            }
            ids.Sort(StringComparer.OrdinalIgnoreCase);
            return ids;
        }

        /// <summary>
        /// The id inside an `Objective_&lt;Id&gt;_Text` / `_State` variable name, or "" for any
        /// other global. Ids are discovered from the globals rather than kept in C#, so a
        /// `load game` that restored them is all the rebuild a tracker needs.
        /// </summary>
        private static string IdOf(string name)
        {
            if (string.IsNullOrEmpty(name) || !name.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
                return "";
            int suffix = 0;
            if (name.EndsWith(TextSuffix, StringComparison.OrdinalIgnoreCase))
                suffix = TextSuffix.Length;
            else if (name.EndsWith(StateSuffix, StringComparison.OrdinalIgnoreCase))
                suffix = StateSuffix.Length;
            else
                return "";
            int start = Prefix.Length;
            int end = name.Length - suffix;
            return end > start ? name.Substring(start, end - start) : "";
        }

        /// <summary>The pending objectives' ids, in tracker order.</summary>
        public static List<string> PendingIds(EventVariables variables)
        {
            var pending = new List<string>();
            foreach (string id in Ids(variables))
                if (StateOf(variables, id) == StatePending)
                    pending.Add(id);
            return pending;
        }

        /// <summary>
        /// The tracker's rows: each pending objective's text, in id order. A blank text is skipped,
        /// so an objective staged with no line yet takes no row.
        /// </summary>
        public static List<string> PendingTexts(EventVariables variables)
        {
            var rows = new List<string>();
            foreach (string id in PendingIds(variables))
            {
                string text = TextOf(variables, id);
                if (!string.IsNullOrEmpty(text))
                    rows.Add(text);
            }
            return rows;
        }

        /// <summary>
        /// True when at least one objective is staged and every one of them is complete. A failed
        /// objective blocks this on purpose: "all objectives are completed" is a success gate, and
        /// a mission with a failure in it is not successful whatever the rest did.
        /// </summary>
        public static bool AllCompleted(EventVariables variables)
        {
            var ids = Ids(variables);
            if (ids.Count == 0)
                return false;
            foreach (string id in ids)
                if (StateOf(variables, id) != StateComplete)
                    return false;
            return true;
        }
    }
}
