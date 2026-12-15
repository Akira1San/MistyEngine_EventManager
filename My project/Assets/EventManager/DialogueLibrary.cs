using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Game
{
    /// <summary>
    /// The conversations a project has, by name (Task 50 Part B): the in-memory half of the
    /// <c>.dialog</c> file index, the twin of the folder <see cref="DialogueFiles"/> reads. A
    /// conversation's name is its file's name without the extension, matched ignoring case, so
    /// <c>talk to "Innkeeper"</c> and <c>Innkeeper.dialog</c> are the same thing.
    ///
    /// A broken file keeps the tree that was playing (the loader stores the error instead), so a
    /// typo mid-play does not end a conversation — the same rule <c>.events</c> hot reload uses.
    /// Flax-free and file-free, so the index, the near-miss and the replacement rule are tested
    /// from strings.
    /// </summary>
    public class DialogueLibrary
    {
        /// <summary>Where a conversation file belongs, for the "I can't find it" warning.</summary>
        public const string DefaultFolderHint = "Source/Game/GameFiles (a Dialogue/ subfolder is fine)";

        /// <summary>The folder the last <see cref="Load"/> read; empty when the index was filled
        /// by hand (a test) or the project has no GameFiles folder.</summary>
        public string Folder = "";

        private readonly Dictionary<string, DialogueProgram> programs =
            new Dictionary<string, DialogueProgram>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> errors =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Every conversation's name, in the order the files were read.</summary>
        public IEnumerable<string> Names => programs.Keys;

        /// <summary>How many conversations the project has.</summary>
        public int Count => programs.Count;

        /// <summary>The tree for that conversation, or null when this project has no such file.</summary>
        public DialogueProgram Find(string name)
        {
            if (string.IsNullOrEmpty(name))
                return null;
            return programs.TryGetValue(name.Trim(), out DialogueProgram program) ? program : null;
        }

        /// <summary>The parse error a broken file left behind, or empty when it read cleanly.</summary>
        public string ErrorFor(string name)
        {
            if (string.IsNullOrEmpty(name))
                return "";
            return errors.TryGetValue(name.Trim(), out string error) ? error : "";
        }

        /// <summary>Adds or replaces one conversation (tests, and a file that just parsed).</summary>
        public void Set(string name, DialogueProgram program)
        {
            if (string.IsNullOrEmpty(name) || program == null)
                return;
            programs[name.Trim()] = program;
            errors.Remove(name.Trim());
        }

        /// <summary>Records that this conversation's file did not parse, keeping the last tree
        /// that did (<paramref name="program"/> may be null when it never parsed).</summary>
        public void SetError(string name, string error, DialogueProgram program = null)
        {
            if (string.IsNullOrEmpty(name))
                return;
            string key = name.Trim();
            if (program != null)
                programs[key] = program;
            errors[key] = error ?? "";
        }

        /// <summary>Forgets one conversation (its file was deleted).</summary>
        public void Remove(string name)
        {
            if (string.IsNullOrEmpty(name))
                return;
            programs.Remove(name.Trim());
            errors.Remove(name.Trim());
        }

        /// <summary>
        /// Reads every <c>.dialog</c> file under <paramref name="folder"/> and replaces the index
        /// with what is there now. A file that does not parse keeps the tree the index already had
        /// and records its error, so a conversation that is playing carries on. Returns the
        /// warnings the load wants shown (a broken file, two files with one name).
        /// </summary>
        public List<string> Load(string folder)
        {
            Folder = folder ?? "";
            var warnings = new List<string>();
            var fresh = new Dictionary<string, DialogueProgram>(StringComparer.OrdinalIgnoreCase);
            var freshErrors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            // No folder on disk (a built exe): the conversations embedded by
            // GameFilesEmbedder. The folder, when there is one, stays authoritative.
            List<DialogueFileResult> loaded = Directory.Exists(Folder)
                ? DialogueFiles.LoadAll(Folder)
                : LoadEmbeddedDialogues();
            foreach (DialogueFileResult result in loaded)
            {
                if (string.IsNullOrEmpty(result.Name))
                    continue;
                if (paths.TryGetValue(result.Name, out string first))
                {
                    warnings.Add($"Two conversation files are both called \u201C{result.Name}\u201D \u2014 {result.Path} replaces {first}, so `talk to \"{result.Name}\"` plays the newer one.");
                }
                paths[result.Name] = result.Path;
                if (string.IsNullOrEmpty(result.Error))
                {
                    fresh[result.Name] = result.Program;
                    // A file that parses can still have a leftover node or a jump circle; those
                    // warn at load and play anyway (Task 50 Part D).
                    foreach (string note in DialogueAudit.Warnings(result.Program))
                        warnings.Add($"Dialogue file {result.Name}.dialog: {note}");
                    continue;
                }
                // A broken edit keeps what was playing, exactly like a broken `.events` file.
                DialogueProgram previous = programs.TryGetValue(result.Name, out DialogueProgram known) ? known : null;
                if (previous != null)
                    fresh[result.Name] = previous;
                freshErrors[result.Name] = result.Error;
                warnings.Add($"Dialogue file {result.Name}.dialog has a problem, so {(previous != null ? "the old conversation keeps playing" : "it can't be talked to yet")}:\n    {result.Error}");
            }

            programs.Clear();
            errors.Clear();
            foreach (var pair in fresh)
                programs[pair.Key] = pair.Value;
            foreach (var pair in freshErrors)
                errors[pair.Key] = pair.Value;
            return warnings;
        }

        /// <summary>The conversations GameFilesEmbedded carries, parsed the way the folder loader
        /// parses files; empty in a project that was never embedded.</summary>
        private List<DialogueFileResult> LoadEmbeddedDialogues()
        {
            var results = new List<DialogueFileResult>();
            foreach (var entry in GameFilesEmbedded.DialogueEntries)
                results.Add(DialogueFiles.LoadEmbeddedText(entry.Name, entry.Text));
            return results;
        }

        /// <summary>Forgets every conversation (a test's fresh start).</summary>
        public void Clear()
        {
            programs.Clear();
            errors.Clear();
        }

        /// <summary>
        /// The closest conversation name to what was written, or null when nothing is near (the
        /// same near-miss rule the rest of the language uses: distance at most 2, so
        /// "Inkeeper" suggests "Innkeeper").
        /// </summary>
        public string Suggest(string wanted)
        {
            if (string.IsNullOrEmpty(wanted))
                return null;
            string best = null;
            int bestDistance = int.MaxValue;
            foreach (string name in programs.Keys)
            {
                int distance = WordDistance.Between(wanted, name);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = name;
                }
            }
            return bestDistance <= 2 ? best : null;
        }

        /// <summary>
        /// The one warning a missing <c>talk to</c> raises: the near-miss, or the parse error the
        /// file already has, and where the file belongs.
        /// </summary>
        public string MissingMessage(string wanted)
        {
            string name = (wanted ?? "").Trim();
            string error = ErrorFor(name);
            if (error.Length > 0)
                return $"`talk to \"{name}\"` can't run that conversation \u2014 {name}.dialog has a problem:\n    {error}";
            string near = Suggest(name);
            string hint = string.IsNullOrEmpty(near) ? "" : $" (did you mean \u201C{near}\u201D?)";
            string where = string.IsNullOrEmpty(Folder) ? DefaultFolderHint : Folder;
            string has = DescribeNames();
            return $"`talk to \"{name}\"` can't find that conversation{hint} \u2014 a conversation is a .dialog file in {where}. {has}";
        }

        private string DescribeNames()
        {
            if (programs.Count == 0)
                return "This project has no .dialog files yet.";
            var text = new StringBuilder("This project has ");
            int index = 0;
            foreach (string name in programs.Keys)
            {
                if (index > 0)
                    text.Append(index == programs.Count - 1 ? " and " : ", ");
                text.Append('`').Append(name).Append('`');
                index++;
            }
            text.Append('.');
            return text.ToString();
        }
    }
}
