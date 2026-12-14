using System;
using System.Collections.Generic;
using System.Linq;

namespace Game
{
    /// <summary>
    /// The `run` graph audit (round 2 §9.4, modelled on <see cref="DialogueAudit"/>): which
    /// named blocks can reach themselves (`a -&gt; b -&gt; a` — the runtime depth cap stops the
    /// hang, this names the loop at load), and which defined blocks nothing reachable from an
    /// event ever `run`s. Pure: reads the parsed program only.
    /// </summary>
    public static class NamedBlockAudit
    {
        /// <summary>Every `run` cycle in the block graph, each once, as `a -&gt; b -&gt; a`.</summary>
        public static List<string> Cycles(ProgramFile program)
        {
            var cycles = new List<string>();
            if (program == null || program.NamedBlocks.Count == 0)
                return cycles;
            var reported = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var marks = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var stack = new List<string>();
            foreach (string name in program.NamedBlocks.Keys)
            {
                if (!marks.ContainsKey(name))
                    Visit(name, program, marks, stack, cycles, reported);
            }
            return cycles;
        }

        private static void Visit(string name, ProgramFile program,
            Dictionary<string, int> marks, List<string> stack,
            List<string> cycles, HashSet<string> reported)
        {
            marks[name] = 1;
            stack.Add(name);
            foreach (string target in TargetsOf(program, name))
            {
                if (!program.NamedBlocks.ContainsKey(target))
                    continue;
                int mark = marks.TryGetValue(target, out int m) ? m : 0;
                if (mark == 1)
                {
                    int at = stack.FindIndex(s => string.Equals(s, target, StringComparison.OrdinalIgnoreCase));
                    string cycle = string.Join(" -> ", stack.Skip(at).Concat(new[] { stack[at] }));
                    if (reported.Add(cycle))
                        cycles.Add(cycle);
                }
                else if (mark == 0)
                {
                    Visit(target, program, marks, stack, cycles, reported);
                }
            }
            stack.RemoveAt(stack.Count - 1);
            marks[name] = 2;
        }

        /// <summary>Defined blocks no path from an event reaches: never `run`, directly or
        /// through another block. Listed in definition order.</summary>
        public static List<string> Unreachable(ProgramFile program)
        {
            var unreachable = new List<string>();
            if (program == null || program.NamedBlocks.Count == 0)
                return unreachable;
            var reached = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var queue = new Queue<string>();
            foreach (EventNode ev in program.Events)
            {
                var targets = new List<string>();
                CollectRunTargets(ev.Body, targets);
                foreach (string target in targets)
                    if (reached.Add(target))
                        queue.Enqueue(target);
            }
            while (queue.Count > 0)
            {
                string current = queue.Dequeue();
                foreach (string target in TargetsOf(program, current))
                    if (reached.Add(target))
                        queue.Enqueue(target);
            }
            foreach (string name in program.NamedBlocks.Keys)
                if (!reached.Contains(name))
                    unreachable.Add(name);
            return unreachable;
        }

        /// <summary>The blocks one named block's body `run`s, in first-mention order.</summary>
        private static List<string> TargetsOf(ProgramFile program, string name)
        {
            var targets = new List<string>();
            if (program.NamedBlocks.TryGetValue(name, out List<BodyLineNode> body))
                CollectRunTargets(body, targets);
            return targets;
        }

        private static void CollectRunTargets(List<BodyLineNode> body, List<string> into)
        {
            if (body == null)
                return;
            foreach (BodyLineNode line in body)
            {
                if (line.Statement is RunBlockNode run &&
                    !into.Exists(t => string.Equals(t, run.Name, StringComparison.OrdinalIgnoreCase)))
                    into.Add(run.Name);
                CollectRunTargets(line.Body, into);
            }
        }
    }
}
