using System;
using System.Collections.Generic;
using System.IO;

namespace Game
{
    /// <summary>One <c>.dialog</c> file the loader read: its conversation name, where it lives,
    /// the parsed tree, and the friendly error when it has a problem (Task 50 Part B).</summary>
    public class DialogueFileResult
    {
        public string Name;
        public string Path;
        public DialogueProgram Program;
        public string Error = "";
    }

    /// <summary>
    /// Reads the project's dialogue files (Task 50 Part B). A conversation is one
    /// <c>.dialog</c> file anywhere under GameFiles — a <c>Dialogue/</c> subfolder is fine — and
    /// the file's name without the extension is the name <c>talk to</c> takes, exactly the way a
    /// <c>.events</c> file's name is the name a component points at.
    ///
    /// Flax-free, so the suite can read the shipped conversations and a test can hand in a
    /// folder of its own.
    /// </summary>
    public static class DialogueFiles
    {
        public const string Extension = ".dialog";

        /// <summary>Every conversation under <paramref name="folder"/>, recursively, in a stable
        /// order. A folder that does not exist is simply empty.</summary>
        public static List<DialogueFileResult> LoadAll(string folder)
        {
            var results = new List<DialogueFileResult>();
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
                return results;
            string[] files;
            try
            {
                files = Directory.GetFiles(folder, "*" + Extension, SearchOption.AllDirectories);
            }
            catch (Exception)
            {
                return results;
            }
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            foreach (string path in files)
                results.Add(LoadOne(path));
            return results;
        }

        /// <summary>Reads one file; a broken conversation comes back with
        /// <see cref="DialogueFileResult.Error"/> set instead of throwing.</summary>
        public static DialogueFileResult LoadOne(string path)
        {
            var result = new DialogueFileResult
            {
                Name = Path.GetFileNameWithoutExtension(path),
                Path = path,
            };
            try
            {
                string source = File.ReadAllText(path);
                result.Program = new DialogueFileParser().Parse(source, Path.GetFileName(path));
            }
            catch (DialogueParseException error)
            {
                result.Error = error.Message;
            }
            catch (Exception error)
            {
                result.Error = $"Line 0: I couldn't read this dialogue file — {error.Message}";
            }
            return result;
        }

        /// <summary>Parses one embedded conversation text (GameFilesEmbedded); the twin of
        /// <see cref="LoadOne"/> for a build with no GameFiles folder on disk. A broken
        /// conversation comes back with <see cref="DialogueFileResult.Error"/> set instead of
        /// throwing, exactly like a broken file.</summary>
        public static DialogueFileResult LoadEmbeddedText(string name, string source)
        {
            var result = new DialogueFileResult
            {
                Name = name,
                Path = name + Extension + " (embedded in the build)",
            };
            try
            {
                result.Program = new DialogueFileParser().Parse(source, name + Extension);
            }
            catch (DialogueParseException error)
            {
                result.Error = error.Message;
            }
            catch (Exception error)
            {
                result.Error = $"Line 0: I couldn't read this dialogue file — {error.Message}";
            }
            return result;
        }

        /// <summary>Every conversation file's last-write time, keyed by full path, so the scene's
        /// watcher can notice a save without re-reading the trees (Task 50 Part B).</summary>
        public static Dictionary<string, string> Signatures(string folder)
        {
            var signatures = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
                return signatures;
            string[] files;
            try
            {
                files = Directory.GetFiles(folder, "*" + Extension, SearchOption.AllDirectories);
            }
            catch (Exception)
            {
                return signatures;
            }
            foreach (string path in files)
            {
                try
                {
                    signatures[path] = File.GetLastWriteTimeUtc(path).Ticks.ToString();
                }
                catch (Exception)
                {
                    signatures[path] = "";
                }
            }
            return signatures;
        }
    }
}
