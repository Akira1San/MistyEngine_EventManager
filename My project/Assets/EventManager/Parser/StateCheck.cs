using System;
using System.Collections.Generic;

namespace Game
{
    /// <summary>
    /// A sheet's state gates against the states it writes. `set state &lt;name&gt;` is the only
    /// writer of `SheetInstance.CurrentState`, and it starts as `""`, so a `when state is &lt;name&gt;`
    /// or a `state &lt;name&gt;` modifier naming a state the same program never sets can never fire
    /// — and nothing in the pipeline said so (Task 57b).
    ///
    /// Run it on the program the runtime will execute: after <see cref="ProgramIncludes.Expand"/>
    /// has spliced includes in, so a `set state` inside an included library counts for the sheet
    /// that includes it. The runtime's program is the unit either way: a state is per sheet.
    /// </summary>
    public static class StateCheck
    {
        /// <summary>One gate on a state the program never sets. One entry per state name, at the
        /// line of its first gate, so a sheet repeating `state chase` across ten events still
        /// produces one warning rather than ten.</summary>
        public sealed class Finding
        {
            public int Line;
            public string State = "";
            /// <summary>A state the program does write within two edits of the gate, or empty.
            /// The same near-miss rule the parser uses for file and word names.</summary>
            public string Closest = "";
        }

        public static List<Finding> Unset(ProgramFile program)
        {
            var findings = new List<Finding>();
            if (program == null || program.Events == null)
                return findings;

            var written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < program.Events.Count; i++)
                CollectSet(program.Events[i].Body, written);

            var reported = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < program.Events.Count; i++)
            {
                EventNode ev = program.Events[i];
                // An `include "…"` placeholder owns no body of its own; its events only exist
                // after expansion, and then they are checked as part of this program.
                if (!string.IsNullOrEmpty(ev.IncludeName))
                    continue;
                Report(findings, written, reported, ev.Line, ev.RequiredState);
                TriggerDescriptor trigger = TriggerClassifier.Classify(ev.Trigger);
                if (trigger.Kind == TriggerKind.StateIs || trigger.Kind == TriggerKind.StateLeaves ||
                    trigger.Kind == TriggerKind.StateIsFor)
                    Report(findings, written, reported, ev.Line, trigger.RequireName);
            }
            return findings;
        }

        /// <summary>Every state the program writes, walking the lines nested under
        /// `if` / `otherwise` / `wait` blocks as well as the top-level body.</summary>
        private static void CollectSet(List<BodyLineNode> body, HashSet<string> written)
        {
            if (body == null)
                return;
            for (int i = 0; i < body.Count; i++)
            {
                BodyLineNode line = body[i];
                if (line.Statement is SetStateNode node && !string.IsNullOrEmpty(node.State))
                    written.Add(node.State);
                CollectSet(line.Body, written);
            }
        }

        private static void Report(List<Finding> findings, HashSet<string> written,
            HashSet<string> reported, int line, string state)
        {
            if (string.IsNullOrEmpty(state) || written.Contains(state) || !reported.Add(state))
                return;
            findings.Add(new Finding { Line = line, State = state, Closest = Closest(written, state) });
        }

        private static string Closest(HashSet<string> written, string state)
        {
            string best = "";
            int bestDistance = int.MaxValue;
            foreach (string name in written)
            {
                int distance = WordDistance.Between(state, name);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = name;
                }
            }
            return bestDistance <= 2 ? best : "";
        }
    }
}
