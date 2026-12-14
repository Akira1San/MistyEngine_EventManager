using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Game;

/// <summary>
/// Headless check over every shipped <c>.events</c> file: it parses each sheet the way the game
/// does, then asks the same parsers the runtime asks about every action line and every condition.
/// Anything that comes back <c>Unknown</c> is reported with its file and line and the run fails, so
/// a word nothing implements is caught here instead of only when play reaches the line (or, for a
/// condition, when the gate is first evaluated).
///
///     dotnet run --project "My project/Tools/SheetSweep/SheetSweep.csproj"
///
/// Actions are read from <see cref="RawActionNode"/>, which is exactly the node the runtime hands to
/// <c>Actions.Parse</c>, so the sweep sees what play will see and does not mistake the parser's own
/// statement shapes (<c>set</c>, <c>add</c>, UI lines) for action words. Only an <c>Unknown</c> verb
/// counts: a spec's <c>Leftover</c> is not a junk tail, since several verbs (a bare <c>print</c>, a
/// <c>goto</c>) keep the words they read there on purpose.
///
/// An optional argument names the folder to sweep; by default the shipped
/// <c>Assets/EventManager/GameFiles</c> is found by walking up from the working directory.
///
/// One lint check rides along (round 2 §11.1): a `when &lt;var&gt; changes` watch (including every
/// `bind`, which expands into one) on a variable no sheet in the folder ever writes can never
/// fire. (A duplicate-global-write check was tried and dropped: multi-writer globals are the
/// normal state pattern — resetting at start and bumping from events is not shadowing.)
///
/// Exit code 0 means every line is readable; 1 means at least one is not (or a file did not parse).
/// A `when state is <name>` / `state <name>` gate naming a state the sheet never sets counts as a
/// finding too: the state starts empty and only `set state` writes it, so the event can never run
/// (Task 57b). So does `enemy type "<name>"` naming a type `EnemyTypes` does not define: the runtime
/// writes nothing for an unknown type, so `my Type` stays unset and `when all enemies dead` (and
/// `my type is <name>`) misread the actor. The table is read from the folder's own
/// `EnemyTypes.events`, so a folder without that file knows only the built-in Zombie and Turret;
/// `enemy type my name` is the actor's own name and is not checked here. Every shipped `.dialog`
/// conversation is audited the same way `DialogueLibrary.Load` audits it at play time (62j): a node
/// nothing reaches or a jump-only circle is a finding, and a conversation that does not parse is one
/// too — the runner's hop guard stops a circle from hanging, but the leftover is the writer's to fix.
/// A gate reading a `my` value no shipped sheet (or `@flag`) ever sets is a finding as well.
/// </summary>
public static class Program
{
    private sealed class Finding
    {
        public string File;
        public int Line;
        public string Kind;
        public string Text;
        public string Why;
    }

    public static int Main(string[] args)
    {
        string gameFiles = args.Length > 0 ? Resolve(args[0]) : FindGameFiles();
        if (gameFiles == null || !Directory.Exists(gameFiles))
        {
            Console.WriteLine("SheetSweep: no GameFiles folder found — pass one as the first argument, " +
                              "like \"My project/Assets/EventManager/GameFiles\".");
            Console.WriteLine("  asked for: " + (args.Length > 0 ? args[0] : "(none — looked for the shipped folder)"));
            Console.WriteLine("  run from:  " + Directory.GetCurrentDirectory());
            Console.WriteLine("  built at:  " + AppContext.BaseDirectory);
            foreach (DirectoryInfo root in Roots())
                Console.WriteLine("  looked in: " + root.FullName);
            return 1;
        }
        Console.WriteLine("SheetSweep: " + gameFiles);

        var findings = new List<Finding>();
        int sheets = 0;
        int actions = 0;
        int conditions = 0;
        int states = 0;
        int types = 0;
        int dialogues = 0;
        int dialogueFindings = 0;
        int animParams = 0;
        int animParamUses = 0;
        int animControllers = 0;
        int unsetWatches = 0;
        int runFindings = 0;
        // Round 2 §11.1 lint state: every (owner, name) any sheet in the folder writes, and
        // every `when <var> changes` watch (binds expand into those), judged after the walk.
        var writtenVars = new HashSet<string>(StringComparer.Ordinal);
        var watches = new List<(string file, int line, string owner, string name)>();

        // 58c: the animator parameter names the project's controllers declare. The check is
        // project-wide — nothing links a sheet to its actor's controller (the C# Animator has no
        // parameter list and no controller path) — so it catches a typo or a name nothing
        // declares, not a name that belongs to another actor's controller.
        HashSet<string> declaredAnimParams = LoadAnimControllers(gameFiles, out animControllers);

        // `enemy type` is validated against the table, so the table has to exist before the first
        // sheet is walked — and the file that fills it is one of the sheets being walked.
        EnemyTypes.LoadData(LoadEnemyTypes(gameFiles));

        foreach (string path in Directory.GetFiles(gameFiles, "*.events").OrderBy(p => p, StringComparer.Ordinal))
        {
            string name = Path.GetFileName(path);
            ProgramFile program;
            try
            {
                program = new EventParser().Parse(File.ReadAllText(path));
            }
            catch (Exception ex)
            {
                findings.Add(new Finding { File = name, Line = 0, Kind = "parse", Text = "", Why = ex.Message });
                continue;
            }
            sheets++;
            foreach (StateCheck.Finding unset in StateCheck.Unset(program))
            {
                states++;
                findings.Add(new Finding
                {
                    File = name,
                    Line = unset.Line,
                    Kind = "state",
                    Text = unset.State,
                    Why = string.IsNullOrEmpty(unset.Closest)
                        ? "gated on but never set"
                        : "gated on but never set (did you mean \"" + unset.Closest + "\"?)",
                });
            }
            animParamUses += AnimParamCheck.Uses(program).Count;
            foreach (AnimParamCheck.Finding unknownParam in AnimParamCheck.Missing(program, declaredAnimParams))
            {
                animParams++;
                findings.Add(new Finding
                {
                    File = name,
                    Line = unknownParam.Line,
                    Kind = "anim parameter",
                    Text = unknownParam.Name,
                    Why = string.IsNullOrEmpty(unknownParam.Closest)
                        ? "in no controller under Assets/anim"
                        : "in no controller under Assets/anim (did you mean \"" + unknownParam.Closest + "\"?)",
                });
            }
            foreach (EventNode ev in program.Events)
                Walk(name, ev.Body, findings, ref actions, ref conditions, ref types);

            // Round 2 §11.1 lint: a watched variable nothing writes can never fire (binds
            // expand into watches, so bind-to-unset lands here too). A duplicate-global-write
            // check was tried and dropped the same day: multi-writer globals are the normal
            // state pattern (a counter reset at start, bumped by events) — the sweep flagged
            // 12 shipped sheets, every one benign.
            for (int e = 0; e < program.Events.Count; e++)
            {
                CollectWrites(program.Events[e].Body, writtenVars);
                TriggerDescriptor watched = TriggerClassifier.Classify(program.Events[e].Trigger);
                if (watched.Kind == TriggerKind.VarChanges)
                    watches.Add((name, program.Events[e].Line, watched.WatchOwner ?? "", watched.WatchName ?? ""));
            }
            foreach (Declaration declaration in program.Declarations)
                writtenVars.Add(LintKey(declaration.IsConst ? "" : "my", declaration.Name));

            // Round 2 §9.4: the `run` graph audit — cycles (the runtime depth cap stops the
            // hang; the sweep names the loop) and blocks nothing reachable ever runs.
            foreach (string cycle in NamedBlockAudit.Cycles(program))
            {
                runFindings++;
                findings.Add(new Finding
                {
                    File = name,
                    Line = 0,
                    Kind = "run cycle",
                    Text = cycle,
                    Why = "blocks that run each other — add an exit condition, or the depth cap stops them at play",
                });
            }
            foreach (string orphan in NamedBlockAudit.Unreachable(program))
            {
                runFindings++;
                findings.Add(new Finding
                {
                    File = name,
                    Line = 0,
                    Kind = "unreachable block",
                    Text = orphan,
                    Why = "defined but no event (or reachable block) ever runs it",
                });
            }
        }

        var reportedWatches = new HashSet<string>(StringComparer.Ordinal);
        foreach ((string file, int line, string owner, string name) watch in watches)
        {
            string key = LintKey(watch.owner, watch.name);
            if (writtenVars.Contains(key) || !reportedWatches.Add(watch.file + "|" + key))
                continue;
            unsetWatches++;
            findings.Add(new Finding
            {
                File = watch.file,
                Line = watch.line,
                Kind = "unset watch",
                Text = (watch.owner == "my" ? "my " : "") + watch.name,
                Why = "watched (or bound) but no sheet in this folder ever writes it — the trigger can never fire",
            });
        }

        // The shipped conversations, audited exactly as DialogueLibrary.Load audits them at play
        // time (62j): the same loader, the same warnings — here they fail the run instead of
        // logging once, so a leftover node or a jump circle is caught before play reaches it. A
        // gate over a `my` value no shipped sheet sets is a finding too (the typo'd-variable
        // check): what the sheets set is every `set my … to …` line plus every `@flag` the
        // conversations themselves write, the same collection the Flax shipped tests use.
        List<DialogueFileResult> shippedDialogs = DialogueFiles.LoadAll(gameFiles);
        var setMyNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string sheetPath in Directory.GetFiles(gameFiles, "*.events", SearchOption.AllDirectories))
        {
            foreach (string line in File.ReadAllLines(sheetPath))
            {
                int at = line.IndexOf("set my ", StringComparison.Ordinal);
                if (at < 0)
                    continue;
                string rest = line.Substring(at + "set my ".Length).Trim();
                int to = rest.LastIndexOf(" to ", StringComparison.Ordinal);
                if (to > 0)
                    setMyNames.Add(rest.Substring(0, to).Trim());
            }
        }
        foreach (DialogueFileResult shipped in shippedDialogs)
        {
            if (shipped.Program == null)
                continue;
            foreach (DialogueNodeDef node in shipped.Program.Nodes)
                foreach (string flag in node.Flags)
                    setMyNames.Add(flag);
        }
        foreach (DialogueFileResult result in shippedDialogs)
        {
            dialogues++;
            string fileName = string.IsNullOrEmpty(result.Name) ? "dialogue" : result.Name + ".dialog";
            if (!string.IsNullOrEmpty(result.Error))
            {
                dialogueFindings++;
                findings.Add(new Finding { File = fileName, Line = 0, Kind = "dialogue", Text = result.Name ?? "", Why = result.Error });
                continue;
            }
            foreach (string note in DialogueAudit.Warnings(result.Program))
            {
                dialogueFindings++;
                findings.Add(new Finding { File = fileName, Line = 0, Kind = "dialogue", Text = result.Name ?? "", Why = note });
            }
            foreach (string gate in DialogueAudit.UnknownGateVariables(result.Program, setMyNames))
            {
                dialogueFindings++;
                findings.Add(new Finding
                {
                    File = fileName,
                    Line = 0,
                    Kind = "dialogue gate",
                    Text = "my " + gate,
                    Why = "gated on by this conversation but no shipped sheet sets it — likely a typo'd variable",
                });
            }
        }

        // Nothing can be checked when no controller declares a parameter; say so once rather than
        // skip silently (58c).
        if (animParamUses > 0 && declaredAnimParams.Count == 0)
            Console.WriteLine("  note: " + animControllers + " controller(s) under Assets/anim declare no animator parameter, " +
                              "so the " + animParamUses + " parameter name(s) the sheets use were not checked (58c)");

        foreach (Finding finding in findings)
        {
            string where = finding.Line > 0 ? finding.File + ":" + finding.Line : finding.File;
            string what = finding.Kind == "until" || finding.Kind == "parse"
                ? finding.Kind
                : finding.Kind + " \"" + finding.Text + "\"";
            Console.WriteLine("  " + where + "  " + what + " -> " + finding.Why);
        }

        Console.WriteLine(sheets + " sheets, " + actions + " action lines, " + conditions + " conditions, " +
                          states + " unset states, " + types + " unknown enemy types, " +
                          animParams + " unknown anim params, " +
                          unsetWatches + " unset watches, " + runFindings + " run findings, " +
                          dialogues + " dialogues, " + dialogueFindings + " dialogue findings, " +
                          (findings.Count - states - types - animParams - unsetWatches - runFindings - dialogueFindings) + " unreadable");
        return findings.Count == 0 ? 0 : 1;
    }

    /// <summary>
    /// Every parameter name declared by a `.controller` under `<project>/Assets/anim`. The folder
    /// scan and the parameter scan are `AnimParamCheck.LoadControllers`, the same call the runtime
    /// makes, so the two checks cannot drift.
    /// </summary>
    private static HashSet<string> LoadAnimControllers(string gameFiles, out int count)
    {
        string root;
        try
        {
            root = Path.GetFullPath(Path.Combine(gameFiles, "..", "..", ".."));
        }
        catch
        {
            count = 0;
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }
        AnimParamCheck.Controllers controllers = AnimParamCheck.LoadControllers(
            Path.Combine(root, "Assets", "anim"));
        count = controllers.Count;
        return controllers.Parameters;
    }

    private static void Walk(string file, List<BodyLineNode> body, List<Finding> findings,
        ref int actions, ref int conditions, ref int types)
    {
        if (body == null)
            return;
        foreach (BodyLineNode line in body)
        {
            if (line.IsCondition)
            {
                conditions++;
                ConditionNode node = Conditions.Parse(line.Words);
                if (node.Kind == ConditionKind.Unknown)
                    findings.Add(new Finding
                    {
                        File = file,
                        Line = line.Line,
                        Kind = "condition",
                        Text = Join(line.Words),
                        Why = "Unknown",
                    });
            }
            else if (line.Statement is RawActionNode raw)
            {
                actions++;
                ActionSpec spec = Actions.Parse(raw.Words);
                if (spec.Verb == ActionVerb.Unknown)
                    findings.Add(new Finding
                    {
                        File = file,
                        Line = line.Line,
                        Kind = "action",
                        Text = Join(raw.Words),
                        Why = "Unknown",
                    });

                if (spec.Verb == ActionVerb.EnemyType)
                    CheckEnemyType(file, line.Line, spec.Thing, findings, ref types);
            }
            Walk(file, line.Body, findings, ref actions, ref conditions, ref types);
        }
    }

    /// <summary>One lint identity for a variable: owner plus name, spaceless and lowercased
    /// like the runtime's scratch keys, so `Star Count`, `StarCount` and `star count` meet.</summary>
    private static string LintKey(string owner, string name)
    {
        return (owner ?? "") + "|" + (name ?? "").Replace(" ", "").ToLowerInvariant();
    }

    /// <summary>Every `set`/`add`/`deduct` target in a body (nested blocks included) into the
    /// folder-wide written set the unset-watch lint judges against.</summary>
    private static void CollectWrites(List<BodyLineNode> body, HashSet<string> writtenVars)
    {
        if (body == null)
            return;
        foreach (BodyLineNode line in body)
        {
            VariableValue target = null;
            if (line.Statement is SetNode set)
                target = set.Target;
            else if (line.Statement is AddNode add)
                target = add.Target;
            else if (line.Statement is DeductNode deduct)
                target = deduct.Target;
            if (target != null)
                writtenVars.Add(LintKey(target.Owner, target.Name));
            CollectWrites(line.Body, writtenVars);
        }
    }

    /// <summary>
    /// Reads the folder's `EnemyTypes.events`, or null when it has none. A parse error there is not
    /// swallowed: the sheet loop parses the same file and reports it, and until then only the
    /// built-in types are known — which is exactly what the runtime would have.
    /// </summary>
    private static ProgramFile LoadEnemyTypes(string folder)
    {
        foreach (string path in Directory.GetFiles(folder, "*.events"))
        {
            if (!string.Equals(Path.GetFileName(path), "EnemyTypes.events", StringComparison.OrdinalIgnoreCase))
                continue;
            try
            {
                return new EventParser().Parse(File.ReadAllText(path));
            }
            catch (Exception)
            {
                return null;
            }
        }
        return null;
    }

    /// <summary>
    /// One `enemy type` name against the table: the canonical name, or a clone's name that starts
    /// with a known type (`Pistolboy 2`), which is what the runtime resolves. Anything else is a
    /// finding, with the nearest known type when it is within two edits.
    /// </summary>
    private static void CheckEnemyType(string file, int line, string name, List<Finding> findings,
        ref int types)
    {
        if (string.IsNullOrEmpty(name) || string.Equals(name, "my", StringComparison.OrdinalIgnoreCase))
            return;
        if (EnemyTypes.CanonicalFor(null, name) != null || EnemyTypes.TypeForActorName(null, name) != null)
            return;
        types++;
        string closest = ClosestType(name);
        findings.Add(new Finding
        {
            File = file,
            Line = line,
            Kind = "enemy type",
            Text = name,
            Why = closest.Length == 0
                ? "not defined by EnemyTypes — the actor's `my Type` stays unset"
                : "not defined by EnemyTypes (did you mean \"" + closest + "\"?)",
        });
    }

    private static string ClosestType(string name)
    {
        string best = "";
        int bestDistance = int.MaxValue;
        foreach (string known in EnemyTypes.AllTypeNames())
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

    private static string Join(List<Token> words)
    {
        string text = "";
        for (int i = 0; i < words.Count; i++)
            text += (i == 0 ? "" : " ") + words[i].Text;
        return text;
    }

    /// <summary>
    /// The directories a path is resolved against: where the tool was run and where it was built, and
    /// every parent of both. `dotnet run` does not promise a working directory, so a relative path
    /// has to be read from the repository root rather than from wherever the run started.
    /// </summary>
    private static List<DirectoryInfo> Roots()
    {
        var roots = new List<DirectoryInfo>();
        foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            DirectoryInfo dir = new DirectoryInfo(start);
            for (int depth = 0; dir != null && depth < 8; depth++, dir = dir.Parent)
                roots.Add(dir);
        }
        return roots;
    }

    /// <summary>A folder argument, read as written or against any of the roots.</summary>
    private static string Resolve(string path)
    {
        if (Path.IsPathRooted(path) && Directory.Exists(path))
            return path;
        foreach (DirectoryInfo root in Roots())
        {
            string candidate = Path.Combine(root.FullName, path);
            if (Directory.Exists(candidate))
                return candidate;
        }
        return path;
    }

    /// <summary>The shipped GameFiles folder, found by walking up from where the tool was run.</summary>
    private static string FindGameFiles()
    {
        string[] relative =
        {
            Path.Combine("My project", "Assets", "EventManager", "GameFiles"),
            Path.Combine("Assets", "EventManager", "GameFiles"),
        };
        foreach (DirectoryInfo root in Roots())
            foreach (string candidate in relative)
            {
                string path = Path.Combine(root.FullName, candidate);
                if (Directory.Exists(path))
                    return path;
            }
        return null;
    }
}
