using System;
using System.Collections.Generic;
using System.IO;

namespace Game
{
    /// <summary>
    /// Checks the animator parameter names a sheet writes and reads against the names the
    /// project's <c>.controller</c> assets declare (Task 58c).
    ///
    /// Why it is project-wide rather than per actor: the C# <c>Animator</c> has no parameter
    /// enumeration and no way to name its controller asset, so nothing at run time can say which
    /// controller an actor uses. The cheapest honest check is therefore the union of every
    /// controller in <c>Assets/anim</c>: a name passes when some controller declares it. That
    /// catches a typo and a name nothing declares; it cannot catch a name that belongs to a
    /// different actor's controller.
    ///
    /// The controller half is a tolerant text scan, not a JSON parser: the file is an editor asset
    /// and its parameter entries are not authored by hand. A parameter is a <c>"name"</c> value
    /// inside the <c>"parameters"</c> array, or a bare string in that array when the entries are
    /// written as plain names.
    /// </summary>
    public static class AnimParamCheck
    {
        /// <summary>One parameter name a sheet names, at the line of its first use.</summary>
        public sealed class Use
        {
            public int Line;
            public string Name = "";
        }

        /// <summary>A name no controller declares. <see cref="Closest"/> is a declared name
        /// within two edits of it, or empty — the same near-miss rule the parser uses.</summary>
        public sealed class Finding
        {
            public int Line;
            public string Name = "";
            public string Closest = "";
        }

        /// <summary>
        /// Every animator parameter a program writes (`set anim …`) or reads
        /// (`<actor> anim "…" is …`), walking the blocks nested under `if` / `otherwise` / `wait`
        /// as well as the top-level body. One entry per name, at its first line, so a sheet that
        /// drives the same parameter in six places yields one warning.
        /// </summary>
        public static List<Use> Uses(ProgramFile program)
        {
            var uses = new List<Use>();
            if (program == null || program.Events == null)
                return uses;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < program.Events.Count; i++)
            {
                EventNode ev = program.Events[i];
                if (!string.IsNullOrEmpty(ev.IncludeName))
                    continue;
                Collect(ev.Body, uses, seen);
            }
            return uses;
        }

        private static void Collect(List<BodyLineNode> body, List<Use> uses, HashSet<string> seen)
        {
            if (body == null)
                return;
            for (int i = 0; i < body.Count; i++)
            {
                BodyLineNode line = body[i];
                string name = null;
                if (line.IsCondition)
                {
                    ConditionNode node = Conditions.Parse(line.Words);
                    Conditions.ForEachLeaf(node, leaf =>
                    {
                        if (leaf.Kind == ConditionKind.AnimIs)
                            name = leaf.Thing;
                    });
                }
                else if (line.Statement is RawActionNode raw)
                {
                    ActionSpec spec = Actions.Parse(raw.Words);
                    if (spec.Verb == ActionVerb.SetAnimParam)
                        name = spec.Thing;
                }
                if (!string.IsNullOrEmpty(name) && seen.Add(name))
                    uses.Add(new Use { Line = line.Line, Name = name });
                Collect(line.Body, uses, seen);
            }
        }

        /// <summary>What one folder of controller assets declares, and how many files were
        /// found — the count lets a caller say "2 controller(s) declare nothing".</summary>
        public sealed class Controllers
        {
            public readonly HashSet<string> Parameters = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public int Count;
        }

        /// <summary>
        /// Reads every `.controller` in a folder and returns the parameter names they declare.
        /// This is the one place the folder is scanned, so the runtime and the sweep always agree;
        /// a missing folder, a missing file or an unreadable asset is skipped, not fatal.
        /// </summary>
        public static Controllers LoadControllers(string animFolder)
        {
            var result = new Controllers();
            if (string.IsNullOrEmpty(animFolder) || !Directory.Exists(animFolder))
                return result;
            string[] files;
            try
            {
                files = Directory.GetFiles(animFolder, "*.controller");
            }
            catch
            {
                return result;
            }
            result.Count = files.Length;
            var texts = new List<string>();
            for (int i = 0; i < files.Length; i++)
            {
                try
                {
                    texts.Add(File.ReadAllText(files[i]));
                }
                catch
                {
                    // An unreadable asset is the editor's problem, not the sheet's; skip it.
                }
            }
            HashSet<string> declared = Declared(texts);
            foreach (string name in declared)
                result.Parameters.Add(name);
            return result;
        }

        /// <summary>Every parameter name the given controller files declare. A controller with
        /// no parameters adds nothing, which is the state of the older shipped assets.</summary>
        public static HashSet<string> Declared(IEnumerable<string> controllerJson)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (controllerJson == null)
                return names;
            foreach (string json in controllerJson)
                AddDeclared(json, names);
            return names;
        }

        private static void AddDeclared(string json, HashSet<string> names)
        {
            if (string.IsNullOrEmpty(json))
                return;
            int key = json.IndexOf("\"parameters\"", StringComparison.Ordinal);
            if (key < 0)
                return;
            int open = json.IndexOf('[', key);
            if (open < 0)
                return;
            int close = MatchingBracket(json, open);
            if (close < 0)
                close = json.Length;
            string body = json.Substring(open + 1, close - open - 1);

            int found = 0;
            int at = 0;
            while ((at = body.IndexOf("\"name\"", at, StringComparison.Ordinal)) >= 0)
            {
                string value = ValueAfterColon(body, at + "\"name\"".Length);
                if (!string.IsNullOrEmpty(value) && names.Add(value))
                    found++;
                at += "\"name\"".Length;
            }
            // A controller written with plain names (`"parameters": ["Speed"]`) has no `"name"`
            // keys, so the quoted words of the array are the parameters.
            if (found > 0)
                return;
            int i = 0;
            while (i < body.Length)
            {
                if (body[i] != '"')
                {
                    i++;
                    continue;
                }
                int end = body.IndexOf('"', i + 1);
                if (end < 0)
                    break;
                string bare = body.Substring(i + 1, end - i - 1);
                if (bare.Length > 0)
                    names.Add(bare);
                i = end + 1;
            }
        }

        /// <summary>The quoted value that follows the next `:`, or empty.</summary>
        private static string ValueAfterColon(string text, int from)
        {
            int colon = text.IndexOf(':', from);
            if (colon < 0)
                return "";
            int quote = text.IndexOf('"', colon + 1);
            if (quote < 0)
                return "";
            int end = text.IndexOf('"', quote + 1);
            return end < 0 ? "" : text.Substring(quote + 1, end - quote - 1);
        }

        /// <summary>The index of the `]` that closes the `[` at <paramref name="open"/>, or -1.
        /// Strings are skipped so a bracket inside a name cannot close the array early.</summary>
        private static int MatchingBracket(string text, int open)
        {
            int depth = 0;
            for (int i = open; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '"')
                {
                    int end = text.IndexOf('"', i + 1);
                    if (end < 0)
                        return -1;
                    i = end;
                    continue;
                }
                if (c == '[')
                    depth++;
                else if (c == ']')
                {
                    depth--;
                    if (depth == 0)
                        return i;
                }
            }
            return -1;
        }

        /// <summary>The uses no controller declares, with the nearest declared name when it is
        /// within two edits (so a misspelt `"Speedy"` points at `"Speed"`).</summary>
        public static List<Finding> Missing(ProgramFile program, ICollection<string> declared)
        {
            var findings = new List<Finding>();
            List<Use> uses = Uses(program);
            if (uses.Count == 0 || declared == null || declared.Count == 0)
                return findings;
            for (int i = 0; i < uses.Count; i++)
            {
                if (Contains(declared, uses[i].Name))
                    continue;
                findings.Add(new Finding
                {
                    Line = uses[i].Line,
                    Name = uses[i].Name,
                    Closest = Closest(declared, uses[i].Name),
                });
            }
            return findings;
        }

        private static bool Contains(ICollection<string> declared, string name)
        {
            foreach (string known in declared)
            {
                if (string.Equals(known, name, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static string Closest(ICollection<string> declared, string name)
        {
            string best = "";
            int bestDistance = int.MaxValue;
            foreach (string known in declared)
            {
                int distance = WordDistance.Between(name, known);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = known;
                }
            }
            return bestDistance <= 2 ? best : "";
        }
    }
}
