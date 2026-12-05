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
/// Exit code 0 means every line is readable; 1 means at least one is not (or a file did not parse).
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
            foreach (EventNode ev in program.Events)
                Walk(name, ev.Body, findings, ref actions, ref conditions);
        }

        foreach (Finding finding in findings)
        {
            string where = finding.Line > 0 ? finding.File + ":" + finding.Line : finding.File;
            string what = finding.Kind == "until" || finding.Kind == "parse"
                ? finding.Kind
                : finding.Kind + " \"" + finding.Text + "\"";
            Console.WriteLine("  " + where + "  " + what + " -> " + finding.Why);
        }

        Console.WriteLine(sheets + " sheets, " + actions + " action lines, " + conditions + " conditions, " +
                          findings.Count + " unreadable");
        return findings.Count == 0 ? 0 : 1;
    }

    private static void Walk(string file, List<BodyLineNode> body, List<Finding> findings,
        ref int actions, ref int conditions)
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

            }
            Walk(file, line.Body, findings, ref actions, ref conditions);
        }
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
