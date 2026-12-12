using System;
using System.Collections.Generic;
using System.Text;

namespace Game
{
    /// <summary>
    /// The load-time audit of a conversation (Task 50 Part D): the problems that are a writer's
    /// leftover rather than a crash — a node nothing can reach, a jump that goes round in a circle
    /// — plus the <c>my</c> values its gates read, so the suite can catch a typo'd variable the way
    /// it catches a typo'd word. Pure: no Flax types and no file access, so it is tested from
    /// strings and <see cref="DialogueLibrary"/> is the only thing that calls it at play time.
    /// </summary>
    public static class DialogueAudit
    {
        /// <summary>
        /// Everything wrong with a conversation that is worth a warning and nothing more. The
        /// entry node is always reachable; a node no jump and no choice leads to is reported, and a
        /// jump-only circle is reported once (a chain of jumps cannot show a line, so a player
        /// would only ever see the runner's 16-hop stop).
        /// </summary>
        public static List<string> Warnings(DialogueProgram program)
        {
            var warnings = new List<string>();
            if (program == null || program.Entry == null)
                return warnings;

            foreach (DialogueNodeDef unreachable in Unreachable(program))
                warnings.Add($"node `{unreachable.Name}` can never be reached — no node jumps to it and no choice leads to it, so it is a leftover (it stays in the file, and a writer can delete it)");

            foreach (string cycle in JumpCycles(program))
                warnings.Add($"the jumps make a circle ({cycle}), so the player would never see a line — the runner stops after 16 hops and closes the conversation instead of hanging");

            return warnings;
        }

        /// <summary>The nodes no path from the entry node reaches, in file order.</summary>
        public static List<DialogueNodeDef> Unreachable(DialogueProgram program)
        {
            var unreachable = new List<DialogueNodeDef>();
            if (program == null || program.Entry == null)
                return unreachable;

            var reached = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var queue = new Queue<DialogueNodeDef>();
            queue.Enqueue(program.Entry);
            reached.Add(program.Entry.Name);
            while (queue.Count > 0)
            {
                DialogueNodeDef current = queue.Dequeue();
                foreach (DialogueNodeDef next in Exits(program, current))
                {
                    if (reached.Add(next.Name))
                        queue.Enqueue(next);
                }
            }

            foreach (DialogueNodeDef each in program.Nodes)
                if (!reached.Contains(each.Name))
                    unreachable.Add(each);
            return unreachable;
        }

        /// <summary>
        /// Every jump-only circle, each reported once as <c>a -&gt; b -&gt; a</c>. Choices are not
        /// followed: a choice is a player's pick, so a choice back to a node it already visited is
        /// how a conversation loops on purpose.
        /// </summary>
        public static List<string> JumpCycles(DialogueProgram program)
        {
            var cycles = new List<string>();
            if (program == null)
                return cycles;

            var reported = new HashSet<string>(StringComparer.Ordinal);
            foreach (DialogueNodeDef start in program.Nodes)
            {
                var chain = new List<DialogueNodeDef>();
                var at = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                DialogueNodeDef current = start;
                while (current != null && !current.EndsConversation)
                {
                    if (at.TryGetValue(current.Name, out int seenAt))
                    {
                        var loop = chain.GetRange(seenAt, chain.Count - seenAt);
                        string key = string.Join("|", NamesOf(loop, sorted: true));
                        if (reported.Add(key))
                            cycles.Add(Describe(loop));
                        break;
                    }
                    at[current.Name] = chain.Count;
                    chain.Add(current);
                    current = current.Jump.Length > 0 ? program.Find(current.Jump) : null;
                }
            }
            return cycles;
        }

        /// <summary>
        /// The <c>my</c> values the conversation's <c>@if</c> gates and gated choices read, in the
        /// order they appear and without repeats — the names the suite compares against what the
        /// shipped sheets actually set.
        /// </summary>
        public static List<string> GateVariables(DialogueProgram program)
        {
            var names = new List<string>();
            if (program == null)
                return names;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (DialogueNodeDef node in program.Nodes)
            {
                foreach (DialogueLine line in node.Lines)
                    AddGateName(line.Gate, names, seen);
                foreach (DialogueChoice choice in node.Choices)
                    AddGateName(choice.Gate, names, seen);
            }
            return names;
        }

        /// <summary>The gate values that <paramref name="known"/> does not set — the likely typo
        /// list. A null set changes nothing, so the caller can ask without a project.</summary>
        public static List<string> UnknownGateVariables(DialogueProgram program, ICollection<string> known)
        {
            var unknown = new List<string>();
            if (known == null)
                return unknown;
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string name in known)
                set.Add(name);
            foreach (string name in GateVariables(program))
                if (!set.Contains(name))
                    unknown.Add(name);
            return unknown;
        }

        private static void AddGateName(ConditionNode gate, List<string> names, HashSet<string> seen)
        {
            // Misty's ConditionNode carries the variable as Target (Owner/Name), where Flax's
            // carried Owner/Name directly — same gate, one level down.
            if (gate == null || gate.Target == null || gate.Target.Owner != "my" || string.IsNullOrEmpty(gate.Target.Name))
                return;
            if (seen.Add(gate.Target.Name))
                names.Add(gate.Target.Name);
        }

        private static IEnumerable<DialogueNodeDef> Exits(DialogueProgram program, DialogueNodeDef node)
        {
            if (node.Jump.Length > 0)
            {
                DialogueNodeDef jumped = program.Find(node.Jump);
                if (jumped != null)
                    yield return jumped;
            }
            foreach (DialogueChoice choice in node.Choices)
            {
                DialogueNodeDef picked = program.Find(choice.Target);
                if (picked != null)
                    yield return picked;
            }
        }

        private static List<string> NamesOf(List<DialogueNodeDef> nodes, bool sorted)
        {
            var names = new List<string>();
            foreach (DialogueNodeDef node in nodes)
                names.Add(node.Name.ToLowerInvariant());
            if (sorted)
                names.Sort(StringComparer.Ordinal);
            return names;
        }

        private static string Describe(List<DialogueNodeDef> loop)
        {
            var text = new StringBuilder();
            foreach (DialogueNodeDef node in loop)
            {
                if (text.Length > 0)
                    text.Append(" -> ");
                text.Append(node.Name);
            }
            text.Append(" -> ").Append(loop[0].Name);
            return text.ToString();
        }
    }
}
