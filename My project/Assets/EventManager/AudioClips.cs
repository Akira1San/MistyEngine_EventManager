using System;
using System.Collections.Generic;
using System.IO;

namespace Game
{
    /// <summary>
    /// Run-time audio clips (Misty 0.5.4 AudioClip API): list splitting, random picking without
    /// a repeat, small pitch/volume changes for footsteps, and a loose asset-name index over
    /// <c>Assets/</c>. Pure helpers plus the index scan; <c>EventRuntime.Audio.cs</c> owns the
    /// engine calls (<c>Resources.LoadAudioClip</c>, <c>PlayClipAtPoint</c>, <c>PlayOneShot</c>).
    /// </summary>
    public static class AudioClips
    {
        /// <summary>Each footstep's pitch (playback speed) varies by up to this share.</summary>
        public const double PitchVariation = 0.06;
        /// <summary>Each footstep's volume varies by up to this share.</summary>
        public const double VolumeVariation = 0.15;

        private static readonly string[] AudioExtensions =
        {
            ".wav", ".mp3", ".ogg", ".flac", ".aiff", ".aif", ".wma", ".m4a",
        };

        private static Dictionary<string, string> clipIndex;

        public static bool IsAudioFile(string path)
        {
            if (string.IsNullOrEmpty(path))
                return false;
            string clean = path.Trim();
            for (int i = 0; i < AudioExtensions.Length; i++)
                if (clean.EndsWith(AudioExtensions[i], StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        /// <summary>
        /// A comma- or semicolon-separated clip list, trimmed and without empty parts:
        /// <c>"a.wav, b.wav;c.wav"</c> gives three names. One name gives one choice.
        /// </summary>
        public static List<string> Split(string list)
        {
            var choices = new List<string>();
            if (string.IsNullOrEmpty(list))
                return choices;
            foreach (string part in list.Split(',', ';'))
            {
                string name = part.Trim();
                if (name.Length > 0)
                    choices.Add(name);
            }
            return choices;
        }

        /// <summary>
        /// Picks a 0-based index among <paramref name="count"/> choices and never repeats
        /// <paramref name="last"/> when there is more than one choice (the Lua footstep rule).
        /// <paramref name="roll"/> is 0..1 (the shared runtime RNG in play, a fixed value in tests).
        /// Returns -1 for an empty list.
        /// </summary>
        public static int Pick(int count, int last, double roll)
        {
            if (count <= 0)
                return -1;
            if (count == 1)
                return 0;
            if (double.IsNaN(roll) || roll < 0)
                roll = 0;
            if (roll >= 1)
                roll = 0.999999999;
            if (last < 0 || last >= count)
                return Math.Min(count - 1, (int)(roll * count));
            int index = Math.Min(count - 2, (int)(roll * (count - 1)));
            if (index >= last)
                index++;
            return index;
        }

        /// <summary>Playback speed around 1 (±<see cref="PitchVariation"/>), from a 0..1 roll.</summary>
        public static double Pitch(double roll)
        {
            if (double.IsNaN(roll) || roll < 0)
                roll = 0;
            if (roll > 1)
                roll = 1;
            return 1.0 + (roll * 2.0 - 1.0) * PitchVariation;
        }

        /// <summary>Volume around <paramref name="volume"/> (±<see cref="VolumeVariation"/>), clamped 0..1.</summary>
        public static double VaryVolume(double volume, double roll)
        {
            if (double.IsNaN(roll) || roll < 0)
                roll = 0;
            if (roll > 1)
                roll = 1;
            double varied = volume * (1.0 + (roll * 2.0 - 1.0) * VolumeVariation);
            return AudioMix.Clamp01(varied);
        }

        /// <summary>
        /// Finds a clip path in a key → path index. The loose key ignores folder and extension
        /// (<c>sounds/hurt.wav</c> → <c>hurt</c>), then tries each space-boundary suffix of it.
        /// Returns null when nothing matches.
        /// </summary>
        public static string MatchKey(IReadOnlyDictionary<string, string> index, string written)
        {
            if (index == null || string.IsNullOrWhiteSpace(written))
                return null;
            string key = AssetNames.Key(written);
            if (key.Length == 0)
                return null;
            string found;
            if (index.TryGetValue(key, out found))
                return found;
            foreach (string suffix in AssetNames.Suffixes(key))
                if (index.TryGetValue(suffix, out found))
                    return found;
            return null;
        }

        /// <summary>Scans every audio file under an <c>Assets</c> folder and maps its loose key to
        /// its project path (<c>Assets/sounds/Footsteps/step.wav</c>). First name wins.</summary>
        public static Dictionary<string, string> BuildIndex(string assetsFolder)
        {
            var index = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(assetsFolder) || !Directory.Exists(assetsFolder))
                return index;
            string[] files;
            try
            {
                files = Directory.GetFiles(assetsFolder, "*", SearchOption.AllDirectories);
            }
            catch
            {
                return index;
            }
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            string root = Path.GetFullPath(assetsFolder).TrimEnd('/', '\\');
            for (int i = 0; i < files.Length; i++)
            {
                if (!IsAudioFile(files[i]))
                    continue;
                string relative = files[i].Substring(root.Length).TrimStart('/', '\\').Replace('\\', '/');
                string key = AssetNames.Key(relative);
                if (key.Length == 0 || index.ContainsKey(key))
                    continue;
                index[key] = "Assets/" + relative;
            }
            return index;
        }

        /// <summary>The project's <c>Assets</c> folder, found by walking up from the project root
        /// (when set), the executable, the working folder or this assembly. Null in a built game
        /// with no project beside it.</summary>
        public static string FindAssetsFolder()
        {
            var bases = new List<string>();
            if (!string.IsNullOrEmpty(SaveGames.ProjectFolder))
                bases.Add(SaveGames.ProjectFolder);
            try { bases.Add(AppContext.BaseDirectory); } catch { }
            try { bases.Add(Directory.GetCurrentDirectory()); } catch { }
            try
            {
                string location = typeof(AudioClips).Assembly.Location;
                if (!string.IsNullOrEmpty(location))
                    bases.Add(Path.GetDirectoryName(location));
            }
            catch { }
            for (int i = 0; i < bases.Count; i++)
            {
                string current = bases[i];
                while (!string.IsNullOrEmpty(current))
                {
                    string candidate = Path.Combine(current, "Assets");
                    if (Directory.Exists(candidate) &&
                        Directory.Exists(Path.Combine(candidate, "EventManager")))
                        return candidate;
                    DirectoryInfo parent = Directory.GetParent(current);
                    if (parent == null)
                        break;
                    current = parent.FullName;
                }
            }
            return null;
        }

        /// <summary>The loose clip index, built once from <see cref="FindAssetsFolder"/>.</summary>
        public static IReadOnlyDictionary<string, string> Index
        {
            get
            {
                if (clipIndex == null)
                    clipIndex = BuildIndex(FindAssetsFolder());
                return clipIndex;
            }
        }

        /// <summary>Drops the cached index (tests change the project folder).</summary>
        public static void ResetIndex()
        {
            clipIndex = null;
        }

        /// <summary>
        /// Project paths to try with <c>Resources.LoadAudioClip</c>, in order: an explicit
        /// <c>Assets/…</c> path itself, then the indexed path for a loose name, then the name
        /// with an <c>Assets/</c> prefix and the raw text. Empty entries are dropped.
        /// </summary>
        public static List<string> CandidatePaths(string written)
        {
            var paths = new List<string>();
            if (string.IsNullOrWhiteSpace(written))
                return paths;
            string name = written.Trim().Replace('\\', '/');
            if (name.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase) && IsAudioFile(name))
                Add(paths, name);
            string indexed = MatchKey(Index, name);
            if (!string.IsNullOrEmpty(indexed))
                Add(paths, indexed);
            if (!name.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
                Add(paths, "Assets/" + name);
            Add(paths, name);
            return paths;
        }

        private static void Add(List<string> paths, string path)
        {
            if (string.IsNullOrEmpty(path))
                return;
            for (int i = 0; i < paths.Count; i++)
                if (string.Equals(paths[i], path, StringComparison.OrdinalIgnoreCase))
                    return;
            paths.Add(path);
        }
    }
}
