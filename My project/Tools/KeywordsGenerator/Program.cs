// KeywordsGenerator — renders Assets/EventManager/Parser/WordRegistry.cs into the
// HTML keyword reference under doc/ at the repo root: doc/index.html (explanation,
// counts, links) plus one page per registry category (triggers, conditions, actions,
// values, structural words, directives).
//
// Run from the repo root, after changing WordRegistry.cs:
//   dotnet run --project "My project/Tools/KeywordsGenerator"
// An explicit repo root may be passed as the first argument.
//
// The category pages under doc/ are generated — do not edit them by hand. Edit the
// registry rows (each row's caveats live in its AltShape) and re-run this tool.
// doc/examples.html and the physics/dialogue/globals guides are hand-written for the
// Misty port and are preserved: this tool writes only index.html and the category
// pages, and links to them.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Game;

internal static class Program
{
    private sealed class Category
    {
        public string Kind;
        public string File;
        public string Title;
        public string Blurb;
    }

    // Pages in index order; any registry kind not listed here gets its own page too,
    // titled from the kind name, so a new kind never silently drops out of the docs.
    private static readonly Category[] Categories =
    {
        new Category { Kind = "trigger", File = "triggers.html", Title = "Triggers",
            Blurb = "The `when ...` lines that start a block when the event happens. Inside the block, `other` or `there` may name the actor or point the trigger was about." },
        new Category { Kind = "condition", File = "conditions.html", Title = "Conditions",
            Blurb = "Tests used on `if` and `unless` lines (and after `repeat while`). `is not` inverts most `is` conditions; an unset variable reads as none." },
        new Category { Kind = "action", File = "actions.html", Title = "Actions",
            Blurb = "Verbs that run inside a block when its trigger fires and its conditions pass." },
        new Category { Kind = "value", File = "values.html", Title = "Value forms",
            Blurb = "Reads and value forms a sheet line can use on the right side — `my ...` variables, globals, and helper reads." },
        new Category { Kind = "structural", File = "structural.html", Title = "Structural words",
            Blurb = "Block structure: `if` and `otherwise`, named blocks (`== name ==` and `run`), top-of-file declarations (`var` / `const`), and `repeat` loops." },
        new Category { Kind = "directive", File = "directives.html", Title = "Directives",
            Blurb = "File-level `bind ...` lines that wire a UI label to a variable for as long as the sheet runs." },
    };

    private const string RegistryRelativePath =
        "My project/Assets/EventManager/Parser/WordRegistry.cs";

    private static int Main(string[] args)
    {
        string root = args.Length > 0
            ? NormalizeRoot(Path.GetFullPath(args[0]))
            : FindRoot(Directory.GetCurrentDirectory()) ?? FindRoot(AppContext.BaseDirectory);
        if (root == null)
        {
            Console.Error.WriteLine("KeywordsGenerator: no " + RegistryRelativePath +
                                    " found walking up from here (pass the repo root)");
            return 1;
        }
        if (!File.Exists(Path.Combine(root, RegistryRelativePath)))
        {
            Console.Error.WriteLine("KeywordsGenerator: " + Path.Combine(root, RegistryRelativePath) +
                                    " not found (pass the repo root)");
            return 1;
        }

        string docDir = Path.Combine(root, "doc");
        Directory.CreateDirectory(docDir);

        // Group the registry rows by kind, keeping registry order inside each page and
        // category order on the index (unknown kinds last, by name).
        var byKind = new Dictionary<string, List<WordEntry>>(StringComparer.OrdinalIgnoreCase);
        var kindOrder = new List<string>();
        foreach (WordEntry entry in WordRegistry.All)
        {
            string kind = string.IsNullOrEmpty(entry.Kind) ? "value" : entry.Kind;
            if (!byKind.TryGetValue(kind, out List<WordEntry> rows))
            {
                rows = new List<WordEntry>();
                byKind[kind] = rows;
                kindOrder.Add(kind);
            }
            rows.Add(entry);
        }

        var pages = new List<KeyValuePair<Category, List<WordEntry>>>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Category category in Categories)
        {
            if (byKind.TryGetValue(category.Kind, out List<WordEntry> rows))
            {
                pages.Add(new KeyValuePair<Category, List<WordEntry>>(category, rows));
                seen.Add(category.Kind);
            }
        }
        kindOrder.Sort(StringComparer.OrdinalIgnoreCase);
        foreach (string kind in kindOrder)
        {
            if (seen.Contains(kind))
                continue;
            string title = kind.Length > 0
                ? char.ToUpperInvariant(kind[0]) + kind.Substring(1)
                : "Words";
            pages.Add(new KeyValuePair<Category, List<WordEntry>>(
                new Category { Kind = kind, File = kind + ".html", Title = title,
                               Blurb = "Words of the `" + kind + "` kind." },
                byKind[kind]));
        }

        var utf8 = new UTF8Encoding(false);
        File.WriteAllText(Path.Combine(docDir, "index.html"), RenderIndex(pages), utf8);
        foreach (KeyValuePair<Category, List<WordEntry>> page in pages)
        {
            File.WriteAllText(Path.Combine(docDir, page.Key.File),
                              RenderCategory(page.Key, page.Value, pages), utf8);
            Console.WriteLine("  doc/" + page.Key.File + ": " + page.Value.Count + " " + page.Key.Title);
        }
        Console.WriteLine("KeywordsGenerator: wrote doc/index.html + " + pages.Count +
                          " category page(s), " + WordRegistry.All.Length + " words from " +
                          RegistryRelativePath);
        return 0;
    }

    private static string NormalizeRoot(string path)
    {
        if (File.Exists(Path.Combine(path, RegistryRelativePath)))
            return path;
        // A "My project" folder was passed: the repo root is its parent.
        if (File.Exists(Path.Combine(path, "Assets/EventManager/Parser/WordRegistry.cs")))
        {
            DirectoryInfo parent = Directory.GetParent(path);
            return parent != null ? parent.FullName : path;
        }
        return path;
    }

    private static string FindRoot(string start)
    {
        string current = start;
        while (!string.IsNullOrEmpty(current))
        {
            if (File.Exists(Path.Combine(current, RegistryRelativePath)))
                return current;
            DirectoryInfo parent = Directory.GetParent(current);
            current = parent != null ? parent.FullName : "";
        }
        return null;
    }

    // ---- page rendering -----------------------------------------------------

    private static string RenderIndex(List<KeyValuePair<Category, List<WordEntry>>> pages)
    {
        var html = new StringBuilder();
        html.AppendLine("<!DOCTYPE html>");
        html.AppendLine("<html lang=\"en\">");
        html.AppendLine("<head>");
        html.AppendLine("<meta charset=\"UTF-8\">");
        html.AppendLine("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1.0\">");
        html.AppendLine("<title>Event Manager - Keyword Reference (Misty port)</title>");
        html.AppendLine("<style>");
        html.AppendLine(Css);
        html.AppendLine("</style>");
        html.AppendLine("</head>");
        html.AppendLine("<body>");
        AppendNav(html, pages, null);
        html.AppendLine("<div class=\"container\">");
        html.AppendLine("  <header>");
        html.AppendLine("    <h1>Event Manager - Keyword Reference</h1>");
        html.AppendLine("    <div class=\"subtitle\">Misty port | Implemented words only | " +
                        WordRegistry.All.Length + " words, generated from <code>Parser/WordRegistry.cs</code></div>");
        html.AppendLine("  </header>");

        html.AppendLine("  <h2>What is Event Manager?</h2>");
        html.AppendLine("  <p>Event Manager is a data-driven event system: game logic lives in plain-text <code>.events</code> files instead of C# code. Each file is a sheet — a small program of <code>when &#8230;</code> blocks with actions inside — attached to an actor through an <code>EventSheet</code> component (<code>me</code> is that actor). The <code>EventManager</code> on the Game object loads every sheet in the project and runs them every frame: triggers fire blocks, conditions gate them, and actions move actors, spawn and destroy them, play sounds and animation, talk, save, and write variables.</p>");
        html.AppendLine("  <p>This port runs the Flax EventManager vocabulary on Misty — the same sheet language over a Misty runtime — covering movement and combat, RTS orders, items and inventory, dialogue, saves, camera, and minimap. This reference is generated from the parser&#8217;s word registry, the single source for which words exist and exactly what each one does; the category pages below are that full word list, and <a href=\"examples.html\">examples.html</a> shows complete sheets built from them.</p>");

        html.AppendLine("  <div class=\"how-it-works\">");
        html.AppendLine("    <h3>How a sheet works</h3>");
        html.AppendLine("    <ol>");
        html.AppendLine("      <li>An <code>EventSheet</code> component on an actor loads one <code>.events</code> sheet; every line in its blocks runs for that actor (<code>me</code>), with its own variables.</li>");
        html.AppendLine("      <li>A block starts with a <code>when ...</code> trigger. When the event happens, the block&#8217;s <code>if</code> / <code>unless</code> conditions are checked.</li>");
        html.AppendLine("      <li>The <b>actions</b> inside then run in order — move, play, set, spawn, print — until the block ends or a <code>wait</code> pauses it.</li>");
        html.AppendLine("      <li>State lives in <code>my &lt;name&gt;</code> variables (per actor) and bare globals (the whole game); <code>other</code> and <code>there</code> name whoever or whatever the trigger was about.</li>");
        html.AppendLine("      <li>Indentation is structure: an <code>if</code> or <code>repeat</code> owns the lines indented under it, the way the examples in these pages are written.</li>");
        html.AppendLine("    </ol>");
        html.AppendLine("    <pre>when W is pressed\n  move forward speed 5\n\nwhen me arrives at Door\n  print \"arrived\"</pre>");
        html.AppendLine("  </div>");

        html.AppendLine("  <div class=\"counts\">");
        foreach (KeyValuePair<Category, List<WordEntry>> page in pages)
            html.AppendLine("    <div class=\"count-card\"><div class=\"big\">" + page.Value.Count +
                            "</div><div class=\"label\">" + Escape(page.Key.Title) + "</div></div>");
        html.AppendLine("  </div>");

        html.AppendLine("  <h2>Categories</h2>");
        html.AppendLine("  <table>");
        html.AppendLine("    <thead><tr><th style=\"width:22%\">Page</th><th style=\"width:10%\">Words</th><th style=\"width:68%\">What it holds</th></tr></thead>");
        html.AppendLine("    <tbody>");
        foreach (KeyValuePair<Category, List<WordEntry>> page in pages)
        {
            html.AppendLine("      <tr><td><a class=\"kw\" href=\"" + page.Key.File + "\">" +
                            Escape(page.Key.Title) + "</a></td><td>" + page.Value.Count +
                            "</td><td>" + Rich(page.Key.Blurb) + "</td></tr>");
        }
        html.AppendLine("    </tbody>");
        html.AppendLine("  </table>");

        html.AppendLine("  <h2>Worked examples</h2>");
        html.AppendLine("  <p>Complete <code>.events</code> files for common setups — movement, combat, weapons, UI, animation (Animator states and legacy clips), enemies, states, and a full mini-game — live in <a href=\"examples.html\">examples.html</a>. Numbers there are metres and seconds, like the shipped sheets under <code>GameFiles/</code>. Five hand-written guides cover what the word tables cannot: <a href=\"physics.html\">physics.html</a> (how movement words meet bodies), <a href=\"dialogue.html\">dialogue.html</a> (the <code>.dialog</code> file format), <a href=\"globals.html\">globals.html</a> (variable scopes, built-in reads, and the data-file conventions), <a href=\"keys.html\">keys.html</a> (keyboard and mouse key names, mouse forms, and player bindings), and <a href=\"optimizations.html\">optimizations.html</a> (what actually costs time in the sheet runtime and which common tips do not apply).</p>");

        html.AppendLine("  <h2>Regenerating these pages</h2>");
        html.AppendLine("  <p>The category pages under <code>doc/</code> are generated from <code>Parser/WordRegistry.cs</code> — the one row per word, with its caveats in the notes column. Do not edit those pages by hand: fix the registry row, then run <code>dotnet run --project \"My project/Tools/KeywordsGenerator\"</code> from the repo root. (<code>examples.html</code> and the <code>physics.html</code> / <code>dialogue.html</code> / <code>globals.html</code> / <code>keys.html</code> / <code>optimizations.html</code> guides are hand-written and kept as-is.)</p>");
        html.AppendLine("  <div class=\"footnote\">Project docs: <a href=\"../README.md\">README</a> · <a href=\"../misty-eventmanager-porting.md\">Porting notes</a> · <a href=\"../tasks.md\">Task list</a></div>");
        html.AppendLine("</div>");
        html.AppendLine("</body>");
        html.AppendLine("</html>");
        return html.ToString();
    }

    private static string RenderCategory(Category category, List<WordEntry> rows,
                                         List<KeyValuePair<Category, List<WordEntry>>> pages)
    {
        var html = new StringBuilder();
        html.AppendLine("<!DOCTYPE html>");
        html.AppendLine("<html lang=\"en\">");
        html.AppendLine("<head>");
        html.AppendLine("<meta charset=\"UTF-8\">");
        html.AppendLine("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1.0\">");
        html.AppendLine("<title>Event Manager - " + Escape(category.Title) + " (Misty port)</title>");
        html.AppendLine("<style>");
        html.AppendLine(Css);
        html.AppendLine("</style>");
        html.AppendLine("</head>");
        html.AppendLine("<body>");
        AppendNav(html, pages, category.File);
        html.AppendLine("<div class=\"container\">");
        html.AppendLine("  <header>");
        html.AppendLine("    <h1>Event Manager - " + Escape(category.Title) + "</h1>");
        html.AppendLine("    <div class=\"subtitle\">Misty port | " + rows.Count +
                        " words | <a href=\"index.html\">Index</a></div>");
        html.AppendLine("  </header>");
        html.AppendLine("  <p>" + Rich(category.Blurb) + "</p>");
        html.AppendLine("  <table>");
        html.AppendLine("    <thead><tr><th style=\"width:34%\">Keyword shape</th><th style=\"width:22%\">Example</th><th style=\"width:44%\">Notes</th></tr></thead>");
        html.AppendLine("    <tbody>");
        foreach (WordEntry entry in rows)
        {
            html.Append("      <tr><td><span class=\"kw\">").Append(Escape(entry.Word))
                .Append("</span></td><td><span class=\"example\">").Append(Escape(entry.Example))
                .Append("</span></td><td>").Append(Rich(entry.AltShape)).AppendLine("</td></tr>");
        }
        html.AppendLine("    </tbody>");
        html.AppendLine("  </table>");
        html.AppendLine("  <div class=\"footnote\">Generated from <code>Parser/WordRegistry.cs</code> by <code>Tools/KeywordsGenerator</code> — do not edit by hand; edit the registry, then re-run the generator. Back to the <a href=\"index.html\">index</a>.</div>");
        html.AppendLine("</div>");
        html.AppendLine("</body>");
        html.AppendLine("</html>");
        return html.ToString();
    }

    private static void AppendNav(StringBuilder html,
                                  List<KeyValuePair<Category, List<WordEntry>>> pages,
                                  string currentFile)
    {
        html.AppendLine("<nav>");
        html.AppendLine("  <a href=\"index.html\">Index</a>");
        html.AppendLine("  <a href=\"examples.html\">Examples</a>");
        html.AppendLine("  <a href=\"physics.html\">Physics</a>");
        html.AppendLine("  <a href=\"dialogue.html\">Dialogue</a>");
        html.AppendLine("  <a href=\"globals.html\">Globals</a>");
        html.AppendLine("  <a href=\"keys.html\">Keys</a>");
        html.AppendLine("  <a href=\"optimizations.html\">Optimizations</a>");
        foreach (KeyValuePair<Category, List<WordEntry>> page in pages)
        {
            string cls = page.Key.File == currentFile ? " class=\"here\"" : "";
            html.AppendLine("  <a href=\"" + page.Key.File + "\"" + cls + ">" +
                            Escape(page.Key.Title) + "</a>");
        }
        html.AppendLine("</nav>");
    }

    /// <summary>Escapes text for an HTML text node (&amp; first, then the brackets).</summary>
    private static string Escape(string text)
    {
        if (string.IsNullOrEmpty(text))
            return "";
        return text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
    }

    /// <summary>Escaped notes text with `backtick spans` rendered as inline code.</summary>
    private static string Rich(string text)
    {
        if (string.IsNullOrEmpty(text))
            return "";
        string[] parts = text.Split('`');
        var html = new StringBuilder();
        for (int i = 0; i < parts.Length; i++)
        {
            if (i % 2 == 1)
                html.Append("<code>").Append(Escape(parts[i])).Append("</code>");
            else
                html.Append(Escape(parts[i]));
        }
        return html.ToString();
    }

    private const string Css = @"  * { box-sizing: border-box; }
  body {
    font-family: -apple-system, BlinkMacSystemFont, ""Segoe UI"", Roboto, Helvetica, Arial, sans-serif;
    margin: 0; padding: 0; background: #0f172a; color: #e2e8f0;
  }
  .container { max-width: 1100px; margin: 0 auto; padding: 24px; }
  header {
    background: #1e293b; border-bottom: 1px solid #334155; padding: 24px 32px;
    margin-bottom: 24px;
  }
  h1 { margin: 0; font-size: 26px; color: #f8fafc; letter-spacing: -0.5px; }
  h2 { margin: 32px 0 12px; font-size: 20px; color: #cbd5e1; border-bottom: 1px solid #334155; padding-bottom: 6px; }
  p { color: #94a3b8; font-size: 14px; line-height: 1.5; margin: 0 0 16px; }
  .subtitle { color: #94a3b8; font-size: 14px; margin-top: 6px; }
  table { width: 100%; border-collapse: collapse; margin: 12px 0 24px; background: #1e293b; border: 1px solid #334155; border-radius: 8px; overflow: hidden; }
  th { background: #334155; color: #f8fafc; font-size: 13px; text-align: left; padding: 10px 14px; font-weight: 600; text-transform: uppercase; letter-spacing: 0.3px; }
  td { color: #cbd5e1; font-size: 14px; padding: 9px 14px; border-bottom: 1px solid #334155; vertical-align: top; }
  tr:last-child td { border-bottom: none; }
  tr:hover { background: #243447; }
  .kw { font-family: ui-monospace, SFMono-Regular, Menlo, Monaco, Consolas, monospace; color: #818cf8; font-size: 13px; }
  a.kw { text-decoration: none; }
  a.kw:hover { text-decoration: underline; }
  .example { font-family: ui-monospace, SFMono-Regular, Menlo, Monaco, Consolas, monospace; color: #2dd4bf; font-size: 13px; }
  code { font-family: ui-monospace, SFMono-Regular, Menlo, Monaco, Consolas, monospace; font-size: 12px; background: #0f172a; border-radius: 4px; padding: 1px 5px; color: #a5b4fc; }
  pre { font-family: ui-monospace, SFMono-Regular, Menlo, Monaco, Consolas, monospace; font-size: 13px; background: #0f172a; border-radius: 8px; padding: 12px 16px; color: #cbd5e1; overflow-x: auto; }
  .counts { display: flex; gap: 16px; margin-bottom: 24px; flex-wrap: wrap; }
  .count-card { background: #1e293b; border: 1px solid #334155; border-radius: 8px; padding: 16px 20px; min-width: 140px; }
  .count-card .big { font-size: 28px; font-weight: 700; color: #f8fafc; }
  .count-card .label { font-size: 12px; color: #94a3b8; margin-top: 4px; text-transform: uppercase; letter-spacing: 0.5px; }
  .footnote { color: #64748b; font-size: 13px; margin-top: 32px; border-top: 1px solid #334155; padding-top: 16px; line-height: 1.6; }
  .footnote a { color: #818cf8; }
  .how-it-works { background: #1e293b; border: 1px solid #334155; border-radius: 8px; padding: 20px; margin-bottom: 24px; }
  .how-it-works h3 { color: #f8fafc; text-transform: none; font-size: 16px; margin-top: 0; }
  .how-it-works ol { color: #cbd5e1; padding-left: 20px; line-height: 1.8; }
  .how-it-works li { margin-bottom: 6px; }
  nav {
    background: #1e293b; border-bottom: 1px solid #334155; padding: 12px 32px;
  }
  nav a { color: #818cf8; text-decoration: none; margin-right: 16px; font-size: 13px; }
  nav a:hover { text-decoration: underline; color: #a5b4fc; }
  nav a.here { color: #f8fafc; font-weight: 600; }";
}
