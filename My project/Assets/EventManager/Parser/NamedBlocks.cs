using System;
using System.Collections.Generic;
using System.Linq;

namespace Game
{
    /// <summary>
    /// The `run` graph audit (round 2 §9.4, modelled on <see cref="DialogueAudit"/>): which
    /// named blocks can reach themselves (`a -&gt; b -&gt; a` — the runtime depth cap stops the
    /// hang, this names the loop at load), and which defined blocks nothing reachable from an
    /// event ever `run`s. Pure: reads the parsed program only. It also validates the parameter
    /// rules (GTA2 language upgrade 5): `return` only inside a named block, and each call's
    /// argument count matches the block header.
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

        /// <summary>
        /// Load-time checks for parameterized blocks (GTA2 language upgrade 5): `return` only
        /// inside a named block, and every `run` call that names a block in this file passes
        /// exactly as many values as the block header declares. Throws <see cref="ParseException"/>
        /// on the first problem. A call to a block this file does not define is left to the
        /// runtime warning, as before.
        /// </summary>
        public static void Validate(ProgramFile program)
        {
            if (program == null)
                return;
            foreach (EventNode ev in program.Events)
                ValidateBody(program, ev.Body, insideBlock: false);
            foreach (NamedBlock block in program.NamedBlocks.Values)
                ValidateBody(program, block.Body, insideBlock: true);
        }

        private static void ValidateBody(ProgramFile program, List<BodyLineNode> body, bool insideBlock)
        {
            if (body == null)
                return;
            foreach (BodyLineNode line in body)
            {
                if (!insideBlock && line.Statement is ReturnNode)
                    throw new ParseException("`return` only works inside a named block — an event ends with `stop this event`", line.Line);
                if (line.Words != null)
                {
                    for (int i = 0; i < line.Words.Count; i++)
                    {
                        if (line.Words[i].Type != TokenType.Word || line.Words[i].Text != "run")
                            continue;
                        if (!RunValues.TryParseCall(line.Words, i, line.Words.Count, out string target,
                                out List<ValueNode> args, out _))
                            continue;
                        if (!program.NamedBlocks.TryGetValue(target, out NamedBlock block))
                            continue;
                        if (args.Count == block.Parameters.Count)
                            continue;
                        string takes = block.Parameters.Count == 0
                            ? "takes no values"
                            : "takes " + block.Parameters.Count + " value" + (block.Parameters.Count == 1 ? "" : "s") +
                              " (" + string.Join(" and ", block.Parameters) + ")";
                        throw new ParseException(
                            "this `run \"" + target + "\"` passes " + args.Count + " value" + (args.Count == 1 ? "" : "s") +
                            ", but the block `" + block.Name + "` " + takes, line.Line);
                    }
                }
                ValidateBody(program, line.Body, insideBlock);
            }
        }

        /// <summary>The blocks one named block's body `run`s, in first-mention order.</summary>
        private static List<string> TargetsOf(ProgramFile program, string name)
        {
            var targets = new List<string>();
            if (program.NamedBlocks.TryGetValue(name, out NamedBlock block))
                CollectRunTargets(block.Body, targets);
            return targets;
        }

        /// <summary>Collects every block name a body `run`s — both statement `run` lines and
        /// value-form calls like `set X to run "name"` — in first-mention order.</summary>
        private static void CollectRunTargets(List<BodyLineNode> body, List<string> into)
        {
            if (body == null)
                return;
            foreach (BodyLineNode line in body)
            {
                if (line.Words != null)
                {
                    for (int i = 0; i < line.Words.Count; i++)
                    {
                        if (line.Words[i].Type != TokenType.Word || line.Words[i].Text != "run")
                            continue;
                        if (RunValues.TryParseCall(line.Words, i, line.Words.Count, out string target,
                                out _, out _) &&
                            !into.Exists(t => string.Equals(t, target, StringComparison.OrdinalIgnoreCase)))
                            into.Add(target);
                    }
                }
                CollectRunTargets(line.Body, into);
            }
        }
    }
}
