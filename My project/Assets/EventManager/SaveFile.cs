using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Game
{
    /// <summary>
    /// The on-disk save format (Flax <c>Runtime/SaveFile.cs</c>, port task 40b). One save is one
    /// pretty-printed JSON file under <c>&lt;project root&gt;/Saves/</c>, named after its slot. The
    /// layout is a marker string, a schema version, and the sections later parts fill in: the scene,
    /// the globals, one record per sheet, the spawned roots, the rolled items and the RNG seed.
    ///
    /// The words are the contract, not this layout. A file with no <c>format</c> marker or no
    /// <c>version</c> is damaged; a newer schema is refused without touching the running game; an
    /// older one loads with a warning, so a future migration has a place to live. Nothing here
    /// throws at a damaged file — a read answers a status and one sentence.
    ///
    /// Engine-free on purpose: the harness drives it over a temporary folder.
    /// </summary>
    public static class SaveFile
    {
        /// <summary>What every save says it is, so an unrelated JSON file is never half-loaded.</summary>
        public const string FormatName = "event-manager-save";

        /// <summary>The only schema this build writes. Bump only when the layout really changes.</summary>
        public const int SchemaVersion = 1;

        /// <summary>The slot used by <c>save game</c> and when a blank slot name is given.</summary>
        public const string DefaultSlot = "default";

        /// <summary>
        /// The fixed slot <c>autosave</c> writes, so a checkpoint save never overwrites a save the
        /// player made on purpose. <c>load game from "autosave"</c> resumes it.
        /// </summary>
        public const string AutosaveSlot = "autosave";

        /// <summary>The folder under the project root, not under Assets (saves are not assets).</summary>
        public const string FolderName = "Saves";

        /// <summary>The extension every slot file gets.</summary>
        public const string Extension = ".json";

        /// <summary>The save folder for a project: <c>&lt;projectFolder&gt;/Saves</c>.</summary>
        public static string SaveFolder(string projectFolder)
        {
            if (string.IsNullOrWhiteSpace(projectFolder))
                throw new ArgumentException("A project folder is needed to find the save folder.", nameof(projectFolder));
            return Path.Combine(projectFolder, FolderName);
        }

        /// <summary>
        /// The file one slot writes to. A blank slot name means <see cref="DefaultSlot"/>, and every
        /// character that could leave the folder (separators, dots, colons, wildcards) is replaced,
        /// so <c>"../slot1"</c> still lands inside <c>Saves/</c>.
        /// </summary>
        public static string PathFor(string projectFolder, string slot)
        {
            return Path.Combine(SaveFolder(projectFolder), FileNameFor(slot));
        }

        /// <summary>The file name for a slot, with the extension and safe characters only.</summary>
        public static string FileNameFor(string slot)
        {
            return NormalizeSlot(slot) + Extension;
        }

        /// <summary>
        /// The slot name as it appears in a file name: trimmed, lowercased, with letters and digits
        /// kept and every run of anything else turned into one <c>-</c>. So <c>"My Slot!"</c> is
        /// <c>my-slot</c>, and two spellings of one slot never make two files. An empty result
        /// falls back to <see cref="DefaultSlot"/>.
        /// </summary>
        public static string NormalizeSlot(string slot)
        {
            if (string.IsNullOrWhiteSpace(slot))
                return DefaultSlot;
            string trimmed = slot.Trim();
            var safe = new StringBuilder(trimmed.Length);
            bool lastWasDash = false;
            foreach (char c in trimmed)
            {
                if (char.IsLetterOrDigit(c))
                {
                    safe.Append(char.ToLowerInvariant(c));
                    lastWasDash = false;
                    continue;
                }
                if (!lastWasDash)
                {
                    safe.Append('-');
                    lastWasDash = true;
                }
            }
            string name = safe.ToString().Trim('-');
            return name.Length == 0 ? DefaultSlot : name;
        }

        /// <summary>True when that slot has a file on disk.</summary>
        public static bool Exists(string projectFolder, string slot)
        {
            return File.Exists(PathFor(projectFolder, slot));
        }

        /// <summary>
        /// Removes a slot. Returns false when there was no file, so <c>delete save</c> can tell
        /// "already gone" from "deleted".
        /// </summary>
        public static bool Delete(string projectFolder, string slot)
        {
            string path = PathFor(projectFolder, slot);
            if (!File.Exists(path))
                return false;
            File.Delete(path);
            return true;
        }

        /// <summary>
        /// The save as text, with the format marker and schema version stamped so a caller cannot
        /// write a file this build will not read back. Globals are sorted by name, so two runs that
        /// set the same globals write the same bytes.
        /// </summary>
        public static string Serialize(SaveData data)
        {
            if (data == null)
                throw new ArgumentNullException(nameof(data));
            data.Format = FormatName;
            data.Version = SchemaVersion;
            data.EnsureSections();
            SortGlobals(data);
            return MiniJson.Write(ToJson(data), true) + "\n";
        }

        /// <summary>
        /// Writes a slot. The slot name and save time are stamped here, and the text goes through a
        /// temporary file that replaces the slot in one move, so a crash mid-save cannot leave a
        /// half-written file that later reads as damaged.
        /// </summary>
        public static void Write(string projectFolder, string slot, SaveData data)
        {
            if (data == null)
                throw new ArgumentNullException(nameof(data));
            data.Slot = NormalizeSlot(slot);
            data.SavedAt = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            WritePath(PathFor(projectFolder, slot), data);
        }

        /// <summary>Writes a save to an explicit path (tests and tools use this form).</summary>
        public static void WritePath(string path, SaveData data)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("A save path is needed.", nameof(path));
            string folder = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(folder))
                Directory.CreateDirectory(folder);
            string json = Serialize(data);
            string temporary = path + ".tmp";
            File.WriteAllText(temporary, json, new UTF8Encoding(false));
            if (File.Exists(path))
                File.Delete(path);
            File.Move(temporary, path);
        }

        /// <summary>Reads a slot. The caller decides what to do with the status and message.</summary>
        public static SaveFileResult TryRead(string projectFolder, string slot)
        {
            return TryReadPath(PathFor(projectFolder, slot));
        }

        /// <summary>Reads an explicit path, returning a friendly status instead of throwing.</summary>
        public static SaveFileResult TryReadPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                return new SaveFileResult
                {
                    Status = SaveFileStatus.Missing,
                    Path = path ?? "",
                    Message = string.IsNullOrWhiteSpace(path)
                        ? "There is no save file path to read."
                        : "There is no save in \"" + Path.GetFileName(path) + "\".",
                };
            }

            string json;
            try
            {
                json = File.ReadAllText(path);
            }
            catch (Exception error)
            {
                return Corrupt(path, "\"" + FileNameOf(path) + "\" could not be opened (" + error.Message + "). The current game was left alone.");
            }

            return Parse(path, json);
        }

        private static SaveFileResult Parse(string path, string json)
        {
            if (!MiniJson.TryParse(json, out JsonValue root, out _))
                return Corrupt(path, "\"" + FileNameOf(path) + "\" is damaged — it is not valid save JSON. The current game was left alone.");

            if (root.Kind != JsonKind.Object)
                return Corrupt(path, "\"" + FileNameOf(path) + "\" is not an Event Manager save. The current game was left alone.");

            JsonValue format = root.At("format");
            if (format.Kind != JsonKind.String || !string.Equals(format.Text, FormatName, StringComparison.Ordinal))
                return Corrupt(path, "\"" + FileNameOf(path) + "\" is not an Event Manager save (the format marker is missing). The current game was left alone.");

            JsonValue versionValue = root.At("version");
            if (!versionValue.IsNumber)
                return Corrupt(path, "\"" + FileNameOf(path) + "\" has no schema version, so this build cannot tell how to read it. The current game was left alone.");
            int version = versionValue.AsInt(-1);
            if (version < 0)
                return Corrupt(path, "\"" + FileNameOf(path) + "\" has a schema version that is not a whole number. The current game was left alone.");

            if (version > SchemaVersion)
            {
                return new SaveFileResult
                {
                    Status = SaveFileStatus.NewerVersion,
                    Path = path,
                    Message = "\"" + FileNameOf(path) + "\" was written by a newer version of Event Manager (schema " +
                        version.ToString(CultureInfo.InvariantCulture) + "; this build reads up to " +
                        SchemaVersion.ToString(CultureInfo.InvariantCulture) + "). It was not loaded, so the current game keeps running.",
                };
            }

            SaveData data = FromJson(root);
            if (version < SchemaVersion)
            {
                return new SaveFileResult
                {
                    Status = SaveFileStatus.OlderVersion,
                    Data = data,
                    Path = path,
                    Message = "\"" + FileNameOf(path) + "\" uses schema " + version.ToString(CultureInfo.InvariantCulture) +
                        ", which is older than this build's " + SchemaVersion.ToString(CultureInfo.InvariantCulture) +
                        ". Loading what it has; a future migration can fill in the rest.",
                };
            }

            return new SaveFileResult
            {
                Status = SaveFileStatus.Ok,
                Data = data,
                Path = path,
            };
        }

        private static SaveFileResult Corrupt(string path, string message)
        {
            return new SaveFileResult
            {
                Status = SaveFileStatus.Corrupt,
                Path = path,
                Message = message,
            };
        }

        private static string FileNameOf(string path)
        {
            try
            {
                return Path.GetFileName(path);
            }
            catch (ArgumentException)
            {
                return path;
            }
        }

        /// <summary>Globals in name order, so the same globals always make the same file.</summary>
        private static void SortGlobals(SaveData data)
        {
            if (data.Globals == null || data.Globals.Count < 2)
                return;
            var sorted = new List<SaveVariable>(data.Globals);
            sorted.Sort((left, right) =>
            {
                int byCase = string.Compare(left?.Name ?? "", right?.Name ?? "", StringComparison.OrdinalIgnoreCase);
                return byCase != 0 ? byCase : string.Compare(left?.Name ?? "", right?.Name ?? "", StringComparison.Ordinal);
            });
            data.Globals = sorted;
        }

        // ---- the file's shape (writers) ----

        private static JsonValue ToJson(SaveData data)
        {
            var root = JsonValue.NewObject();
            root.Set("format", JsonValue.Of(FormatName));
            root.Set("version", JsonValue.Of(SchemaVersion));
            root.Set("slot", JsonValue.Of(data.Slot));
            root.Set("savedAt", JsonValue.Of(data.SavedAt));

            var scene = JsonValue.NewObject();
            scene.Set("name", JsonValue.Of(data.Scene.Name));
            var additive = JsonValue.NewArray();
            foreach (string name in data.Scene.Additive)
                additive.Add(JsonValue.Of(name));
            scene.Set("additive", additive);
            scene.Set("levelName", JsonValue.Of(data.Scene.LevelName));
            scene.Set("levelNumber", JsonValue.Of(data.Scene.LevelNumber));
            root.Set("scene", scene);

            var globals = JsonValue.NewArray();
            foreach (SaveVariable variable in data.Globals)
                globals.Add(VariableToJson(variable));
            root.Set("globals", globals);

            var actors = JsonValue.NewArray();
            foreach (SaveActor actor in data.Actors)
                actors.Add(ActorToJson(actor));
            root.Set("actors", actors);

            var spawned = JsonValue.NewArray();
            foreach (SaveSpawned record in data.Spawned)
                spawned.Add(SpawnedToJson(record));
            root.Set("spawned", spawned);

            var items = JsonValue.NewArray();
            foreach (SaveItemRoll item in data.Items)
                items.Add(ItemToJson(item));
            root.Set("items", items);

            var rng = JsonValue.NewObject();
            rng.Set("seed", JsonValue.Of(data.Rng.Seed));
            root.Set("rng", rng);

            return root;
        }

        private static JsonValue VariableToJson(SaveVariable variable)
        {
            var value = JsonValue.NewObject();
            value.Set("name", JsonValue.Of(variable.Name));
            value.Set("kind", JsonValue.Of(variable.Kind));
            value.Set("number", JsonValue.Of(variable.Number));
            value.Set("text", JsonValue.Of(variable.Text));
            value.Set("boolean", JsonValue.Of(variable.Boolean));
            // Only keyed tables write `entries`, so every older save keeps its exact bytes.
            if (string.Equals(variable.Kind, "table", StringComparison.OrdinalIgnoreCase))
            {
                var entries = JsonValue.NewArray();
                if (variable.Entries != null)
                {
                    foreach (SaveVariable entry in variable.Entries)
                    {
                        if (entry != null)
                            entries.Add(VariableToJson(entry));
                    }
                }
                value.Set("entries", entries);
            }
            return value;
        }

        private static JsonValue TransformToJson(SaveTransform transform)
        {
            var value = JsonValue.NewObject();
            var position = JsonValue.NewObject();
            position.Set("x", JsonValue.Of(transform.Position.X));
            position.Set("y", JsonValue.Of(transform.Position.Y));
            position.Set("z", JsonValue.Of(transform.Position.Z));
            value.Set("position", position);

            var orientation = JsonValue.NewObject();
            orientation.Set("x", JsonValue.Of(transform.Orientation.X));
            orientation.Set("y", JsonValue.Of(transform.Orientation.Y));
            orientation.Set("z", JsonValue.Of(transform.Orientation.Z));
            orientation.Set("w", JsonValue.Of(transform.Orientation.W));
            value.Set("orientation", orientation);

            var scale = JsonValue.NewObject();
            scale.Set("x", JsonValue.Of(transform.Scale.X));
            scale.Set("y", JsonValue.Of(transform.Scale.Y));
            scale.Set("z", JsonValue.Of(transform.Scale.Z));
            value.Set("scale", scale);
            return value;
        }

        private static JsonValue ActorToJson(SaveActor actor)
        {
            var value = JsonValue.NewObject();
            value.Set("source", JsonValue.Of(actor.Source));
            value.Set("actor", JsonValue.Of(actor.Actor));
            value.Set("player", JsonValue.Of(actor.Player));
            value.Set("physics", JsonValue.Of(actor.Physics));
            value.Set("active", JsonValue.Of(actor.Active));
            value.Set("transform", TransformToJson(actor.Transform));

            var variables = JsonValue.NewArray();
            foreach (SaveVariable variable in actor.Variables)
                variables.Add(VariableToJson(variable));
            value.Set("variables", variables);

            var bag = JsonValue.NewArray();
            foreach (SaveBagEntry entry in actor.Bag)
            {
                var saved = JsonValue.NewObject();
                saved.Set("thing", JsonValue.Of(entry.Thing));
                saved.Set("count", JsonValue.Of(entry.Count));
                var instances = JsonValue.NewArray();
                foreach (string instance in entry.Instances)
                    instances.Add(JsonValue.Of(instance));
                saved.Set("instances", instances);
                bag.Add(saved);
            }
            value.Set("bag", bag);

            var equipped = JsonValue.NewArray();
            foreach (string name in actor.Equipped)
                equipped.Add(JsonValue.Of(name));
            value.Set("equipped", equipped);

            value.Set("state", JsonValue.Of(actor.State));
            value.Set("spawnedFrom", JsonValue.Of(actor.SpawnedFrom));
            // GTA2 §7 Part E: written only for an occupant, so saves of actors on foot keep their bytes.
            if (!string.IsNullOrEmpty(actor.Vehicle))
            {
                value.Set("vehicle", JsonValue.Of(actor.Vehicle));
                value.Set("driver", JsonValue.Of(actor.Driver));
            }
            return value;
        }

        private static JsonValue SpawnedToJson(SaveSpawned record)
        {
            var value = JsonValue.NewObject();
            value.Set("kind", JsonValue.Of(record.Kind));
            value.Set("source", JsonValue.Of(record.Source));
            value.Set("name", JsonValue.Of(record.Name));
            value.Set("parent", JsonValue.Of(record.Parent));
            value.Set("transform", TransformToJson(record.Transform));
            value.Set("active", JsonValue.Of(record.Active));
            return value;
        }

        private static JsonValue ItemToJson(SaveItemRoll item)
        {
            var value = JsonValue.NewObject();
            value.Set("actor", JsonValue.Of(item.Actor));
            value.Set("base", JsonValue.Of(item.Base));
            value.Set("rarity", JsonValue.Of(item.Rarity));
            value.Set("itemLevel", JsonValue.Of(item.ItemLevel));
            value.Set("displayName", JsonValue.Of(item.DisplayName));

            var stats = JsonValue.NewArray();
            foreach (SaveItemStat stat in item.Stats)
            {
                var saved = JsonValue.NewObject();
                saved.Set("stat", JsonValue.Of(stat.Stat));
                saved.Set("value", JsonValue.Of(stat.Value));
                stats.Add(saved);
            }
            value.Set("stats", stats);

            var affixes = JsonValue.NewArray();
            foreach (string affix in item.Affixes)
                affixes.Add(JsonValue.Of(affix));
            value.Set("affixes", affixes);

            value.Set("wornBy", JsonValue.Of(item.WornBy));
            value.Set("wornName", JsonValue.Of(item.WornName));
            return value;
        }

        // ---- the file's shape (readers) ----

        /// <summary>
        /// Builds the data from the tree. Every section is optional and repaired, so a hand-edited
        /// or partial file reads as far as it goes instead of failing a null check.
        /// </summary>
        private static SaveData FromJson(JsonValue root)
        {
            var data = new SaveData
            {
                Format = Text(root.At("format"), FormatName),
                Version = Integer(root.At("version"), SchemaVersion),
                Slot = Text(root.At("slot")),
                SavedAt = Text(root.At("savedAt")),
            };

            JsonValue scene = root.At("scene");
            data.Scene.Name = Text(scene.At("name"));
            data.Scene.LevelName = Text(scene.At("levelName"));
            data.Scene.LevelNumber = Integer(scene.At("levelNumber"));
            JsonValue additive = scene.At("additive");
            foreach (JsonValue name in additive.Items)
            {
                string text = name.AsText();
                if (text.Length > 0)
                    data.Scene.Additive.Add(text);
            }

            foreach (JsonValue item in root.At("globals").Items)
                data.Globals.Add(VariableFromJson(item));

            foreach (JsonValue item in root.At("actors").Items)
            {
                var actor = new SaveActor
                {
                    Source = Text(item.At("source")),
                    Actor = Text(item.At("actor")),
                    Player = Integer(item.At("player")),
                    Physics = Boolean(item.At("physics")),
                    Active = Boolean(item.At("active"), true),
                    State = Text(item.At("state"), "default"),
                    SpawnedFrom = Text(item.At("spawnedFrom")),
                    Vehicle = Text(item.At("vehicle")),
                    Driver = Boolean(item.At("driver")),
                };
                actor.Transform = TransformFromJson(item.At("transform"));
                foreach (JsonValue variable in item.At("variables").Items)
                    actor.Variables.Add(VariableFromJson(variable));
                foreach (JsonValue entry in item.At("bag").Items)
                {
                    var saved = new SaveBagEntry
                    {
                        Thing = Text(entry.At("thing")),
                        Count = Integer(entry.At("count")),
                    };
                    foreach (JsonValue instance in entry.At("instances").Items)
                    {
                        string name = instance.AsText();
                        if (name.Length > 0)
                            saved.Instances.Add(name);
                    }
                    actor.Bag.Add(saved);
                }
                foreach (JsonValue equipped in item.At("equipped").Items)
                {
                    string name = equipped.AsText();
                    if (name.Length > 0)
                        actor.Equipped.Add(name);
                }
                data.Actors.Add(actor);
            }

            foreach (JsonValue item in root.At("spawned").Items)
            {
                var record = new SaveSpawned
                {
                    Kind = Text(item.At("kind"), SaveSpawned.KindPrefab),
                    Source = Text(item.At("source")),
                    Name = Text(item.At("name")),
                    Parent = Text(item.At("parent")),
                    Active = Boolean(item.At("active"), true),
                };
                record.Transform = TransformFromJson(item.At("transform"));
                data.Spawned.Add(record);
            }

            foreach (JsonValue item in root.At("items").Items)
            {
                var roll = new SaveItemRoll
                {
                    Actor = Text(item.At("actor")),
                    Base = Text(item.At("base")),
                    Rarity = Text(item.At("rarity"), "Common"),
                    ItemLevel = Integer(item.At("itemLevel"), 1),
                    DisplayName = Text(item.At("displayName")),
                    WornBy = Text(item.At("wornBy")),
                    WornName = Text(item.At("wornName")),
                };
                foreach (JsonValue stat in item.At("stats").Items)
                {
                    roll.Stats.Add(new SaveItemStat
                    {
                        Stat = Text(stat.At("stat")),
                        Value = stat.At("value").AsNumber(),
                    });
                }
                foreach (JsonValue affix in item.At("affixes").Items)
                {
                    string name = affix.AsText();
                    if (name.Length > 0)
                        roll.Affixes.Add(name);
                }
                data.Items.Add(roll);
            }

            data.Rng.Seed = Integer(root.At("rng").At("seed"));
            data.EnsureSections();
            return data;
        }

        private static SaveVariable VariableFromJson(JsonValue value)
        {
            var saved = new SaveVariable
            {
                Name = Text(value.At("name")),
                Kind = Text(value.At("kind"), "none"),
                Number = value.At("number").AsNumber(),
                Text = Text(value.At("text")),
                Boolean = Boolean(value.At("boolean")),
            };
            foreach (JsonValue entry in value.At("entries").Items)
                saved.Entries.Add(VariableFromJson(entry));
            saved.EnsureSections();
            return saved;
        }

        private static SaveTransform TransformFromJson(JsonValue value)
        {
            var transform = new SaveTransform();
            JsonValue position = value.At("position");
            transform.Position = new SaveVector
            {
                X = position.At("x").AsNumber(),
                Y = position.At("y").AsNumber(),
                Z = position.At("z").AsNumber(),
            };
            JsonValue orientation = value.At("orientation");
            transform.Orientation = new SaveQuaternion
            {
                X = orientation.At("x").AsNumber(),
                Y = orientation.At("y").AsNumber(),
                Z = orientation.At("z").AsNumber(),
                W = orientation.At("w").AsNumber(1),
            };
            JsonValue scale = value.At("scale");
            transform.Scale = new SaveVector
            {
                X = scale.At("x").AsNumber(1),
                Y = scale.At("y").AsNumber(1),
                Z = scale.At("z").AsNumber(1),
            };
            return transform;
        }

        private static string Text(JsonValue value, string fallback = "")
        {
            return value.AsText(fallback);
        }

        private static int Integer(JsonValue value, int fallback = 0)
        {
            return value.AsInt(fallback);
        }

        private static bool Boolean(JsonValue value, bool fallback = false)
        {
            return value.AsBoolean(fallback);
        }
    }

    public enum SaveFileStatus
    {
        /// <summary>The file parsed and its schema version is this build's.</summary>
        Ok,
        /// <summary>No file at that slot. Not an error.</summary>
        Missing,
        /// <summary>The file is not valid save JSON, is not an Event Manager save, or has no version.</summary>
        Corrupt,
        /// <summary>The file is from a newer schema; it was not loaded.</summary>
        NewerVersion,
        /// <summary>The file is from an older schema; it was loaded with a warning.</summary>
        OlderVersion,
    }

    /// <summary>One read attempt: the status, the data when it could be read, and one sentence.</summary>
    public class SaveFileResult
    {
        public SaveFileStatus Status;
        public SaveData Data;
        public string Path = "";
        public string Message = "";

        /// <summary>True when <see cref="Data"/> is usable (an older schema still loads).</summary>
        public bool Loaded => Status == SaveFileStatus.Ok || Status == SaveFileStatus.OlderVersion;

        /// <summary>True when the save loaded but the caller should warn about it.</summary>
        public bool HasWarning => Status == SaveFileStatus.OlderVersion;
    }

    /// <summary>
    /// The save file's root. The sections are the save's whole vocabulary: the scene it came from,
    /// every global, one entry per sheet/actor, records for spawned prefabs and clones, the rolled
    /// items, and the RNG seed the run continues from. Task 40c fills and restores them; 40b fixes
    /// their shape and the file around them.
    /// </summary>
    public class SaveData
    {
        public string Format = "";
        /// <summary>0 until <see cref="SaveFile.Serialize"/> stamps it, so a reader can tell "no
        /// version at all" from "version 0".</summary>
        public int Version;
        public string Slot = "";
        public string SavedAt = "";
        public SaveScene Scene = new SaveScene();
        public List<SaveVariable> Globals = new List<SaveVariable>();
        public List<SaveActor> Actors = new List<SaveActor>();
        public List<SaveSpawned> Spawned = new List<SaveSpawned>();
        /// <summary>Every rolled item instance and its roll. Additive: a save that predates this
        /// section simply carries no rolls, so the schema stays at 1.</summary>
        public List<SaveItemRoll> Items = new List<SaveItemRoll>();
        public SaveRng Rng = new SaveRng();

        /// <summary>Repairs missing sections after a hand-edited or partial file, so a reader
        /// never has to null-check every list.</summary>
        public void EnsureSections()
        {
            if (Scene == null)
                Scene = new SaveScene();
            if (Scene.Additive == null)
                Scene.Additive = new List<string>();
            if (Globals == null)
                Globals = new List<SaveVariable>();
            if (Actors == null)
                Actors = new List<SaveActor>();
            if (Spawned == null)
                Spawned = new List<SaveSpawned>();
            if (Items == null)
                Items = new List<SaveItemRoll>();
            if (Rng == null)
                Rng = new SaveRng();
            foreach (SaveActor actor in Actors)
                actor?.EnsureSections();
            foreach (SaveSpawned spawned in Spawned)
                spawned?.EnsureSections();
            foreach (SaveItemRoll item in Items)
                item?.EnsureSections();
        }
    }

    /// <summary>The level and its additive overlays (HUDs, menus) at save time.</summary>
    public class SaveScene
    {
        /// <summary>The scene/level that was loaded when the game was saved.</summary>
        public string Name = "";
        /// <summary>Scenes added on top of it, in load order.</summary>
        public List<string> Additive = new List<string>();
        /// <summary>The run's <c>LevelName</c> global, kept beside the scene so a save still knows
        /// its place after the scene reloads. Empty until task 45 lands.</summary>
        public string LevelName = "";
        /// <summary>The run's 1-based <c>LevelNumber</c>; 0 until task 45 lands.</summary>
        public int LevelNumber;
    }

    /// <summary>One global or per-object variable. <see cref="Kind"/> keeps a number a number and
    /// a text a text through the round trip: <c>number</c>, <c>text</c>, <c>boolean</c> or
    /// <c>none</c> (never set).</summary>
    public class SaveVariable
    {
        public string Name = "";
        public string Kind = "number";
        public double Number;
        public string Text = "";
        public bool Boolean;
        /// <summary>For <c>kind = "table"</c> (GTA2 language upgrade 1): one record per key,
        /// with the key in <see cref="Name"/> and the value in the usual fields. Sorted by key
        /// so the file is stable.</summary>
        public List<SaveVariable> Entries = new List<SaveVariable>();

        /// <summary>One keyed table as a save record: <c>kind = "table"</c> plus its keys.</summary>
        public static SaveVariable FromTable(string name, IEnumerable<KeyValuePair<string, ValueBox>> entries)
        {
            var saved = new SaveVariable { Name = name ?? "", Kind = "table" };
            var sorted = new List<KeyValuePair<string, ValueBox>>();
            if (entries != null)
            {
                foreach (var pair in entries)
                    sorted.Add(pair);
            }
            sorted.Sort((left, right) => string.CompareOrdinal(left.Key ?? "", right.Key ?? ""));
            foreach (var pair in sorted)
            {
                SaveVariable entry = FromBox(pair.Key ?? "", pair.Value);
                saved.Entries.Add(entry);
            }
            return saved;
        }

        /// <summary>The table's keys and values, for restoring it into a sheet's store.</summary>
        public List<KeyValuePair<string, ValueBox>> ToTableEntries()
        {
            var entries = new List<KeyValuePair<string, ValueBox>>();
            if (Entries == null)
                return entries;
            foreach (SaveVariable entry in Entries)
            {
                if (entry == null || entry.Name == null)
                    continue;
                entries.Add(new KeyValuePair<string, ValueBox>(entry.Name, entry.ToBox()));
            }
            return entries;
        }

        public static SaveVariable FromBox(string name, ValueBox value)
        {
            var saved = new SaveVariable { Name = name ?? "" };
            if (value == null)
            {
                saved.Kind = "none";
                return saved;
            }
            switch (value.Kind)
            {
                case ValueKind.Number:
                    saved.Kind = "number";
                    saved.Number = value.Number;
                    break;
                case ValueKind.Text:
                    saved.Kind = "text";
                    saved.Text = value.Text ?? "";
                    break;
                case ValueKind.Boolean:
                    saved.Kind = "boolean";
                    saved.Boolean = value.Boolean;
                    break;
                default:
                    saved.Kind = "none";
                    break;
            }
            return saved;
        }

        public ValueBox ToBox()
        {
            switch ((Kind ?? "").Trim().ToLowerInvariant())
            {
                case "number":
                    return ValueBox.OfNumber(Number);
                case "text":
                    return ValueBox.OfText(Text ?? "");
                case "boolean":
                    return ValueBox.OfBoolean(Boolean);
                default:
                    return new ValueBox();
            }
        }

        public void EnsureSections()
        {
            if (Text == null)
                Text = "";
            if (Kind == null)
                Kind = "none";
            if (Entries == null)
                Entries = new List<SaveVariable>();
            foreach (SaveVariable entry in Entries)
                entry?.EnsureSections();
        }
    }

    /// <summary>One sheet/actor in the save: which script drove it, where it stood, what it carried
    /// and which state it was in.</summary>
    public class SaveActor
    {
        /// <summary>The <c>.events</c> source name, so a scene reload can rebuild the sheet.</summary>
        public string Source = "";
        /// <summary>The actor's real name (the runtime's identity, never <c>ToString()</c>).</summary>
        public string Actor = "";
        /// <summary>Local player 1 or 2, or 0 for a non-player sheet.</summary>
        public int Player;
        /// <summary>The sheet's opt-in physics movement flag.</summary>
        public bool Physics;
        public bool Active = true;
        public SaveTransform Transform = new SaveTransform();
        /// <summary>Every per-object variable, including health, quest flags and counters.</summary>
        public List<SaveVariable> Variables = new List<SaveVariable>();
        public List<SaveBagEntry> Bag = new List<SaveBagEntry>();
        /// <summary>The item names currently equipped, in no particular order.</summary>
        public List<string> Equipped = new List<string>();
        /// <summary>The sheet's <c>CurrentState</c> (default <c>default</c>).</summary>
        public string State = "default";
        /// <summary>The prefab/scene/template this actor came from, or empty.</summary>
        public string SpawnedFrom = "";
        /// <summary>The vehicle actor this actor rides in (GTA2 §7, Part E), or empty for on foot.</summary>
        public string Vehicle = "";
        /// <summary>True when the actor is the driver of <see cref="Vehicle"/>.</summary>
        public bool Driver;

        public void EnsureSections()
        {
            if (Source == null)
                Source = "";
            if (Actor == null)
                Actor = "";
            if (Transform == null)
                Transform = new SaveTransform();
            Transform.EnsureSections();
            if (Variables == null)
                Variables = new List<SaveVariable>();
            if (Bag == null)
                Bag = new List<SaveBagEntry>();
            if (Equipped == null)
                Equipped = new List<string>();
            if (State == null)
                State = "default";
            if (Vehicle == null)
                Vehicle = "";
            if (SpawnedFrom == null)
                SpawnedFrom = "";
            foreach (SaveVariable variable in Variables)
                variable?.EnsureSections();
            foreach (SaveBagEntry entry in Bag)
                entry?.EnsureSections();
        }
    }

    /// <summary>One item stack in a bag: the name the bag counts by, how many are held, and the
    /// carried instances' actor names in pickup order, so a rolled ring in the bag is the same
    /// instance after a load.</summary>
    public class SaveBagEntry
    {
        public string Thing = "";
        public int Count;
        public List<string> Instances = new List<string>();

        public void EnsureSections()
        {
            if (Thing == null)
                Thing = "";
            if (Instances == null)
                Instances = new List<string>();
        }
    }

    /// <summary>A prefab, scene or clone that has to be recreated before its sheet state can be
    /// applied (task 40d).</summary>
    public class SaveSpawned
    {
        public const string KindPrefab = "prefab";
        public const string KindScene = "scene";
        public const string KindClone = "clone";

        /// <summary><c>prefab</c>, <c>scene</c> or <c>clone</c>.</summary>
        public string Kind = KindPrefab;
        /// <summary>The source asset or template name, as the spawn word wrote it.</summary>
        public string Source = "";
        /// <summary>The spawned root's actor name, including the existing spawn suffix.</summary>
        public string Name = "";
        /// <summary>The parent actor's name, or empty when it sits at the scene root.</summary>
        public string Parent = "";
        public SaveTransform Transform = new SaveTransform();
        public bool Active = true;

        public void EnsureSections()
        {
            if (Kind == null)
                Kind = KindPrefab;
            if (Source == null)
                Source = "";
            if (Name == null)
                Name = "";
            if (Parent == null)
                Parent = "";
            if (Transform == null)
                Transform = new SaveTransform();
            Transform.EnsureSections();
        }
    }

    /// <summary>Where an actor stood and how it was turned, in the port's metres.</summary>
    public class SaveTransform
    {
        public SaveVector Position = new SaveVector();
        public SaveQuaternion Orientation = new SaveQuaternion();
        public SaveVector Scale = SaveVector.One;

        public void EnsureSections()
        {
            if (Position == null)
                Position = new SaveVector();
            if (Orientation == null)
                Orientation = new SaveQuaternion();
            if (Scale == null)
                Scale = SaveVector.One;
        }
    }

    /// <summary>A position or scale. Doubles keep the JSON simple and the tests exact.</summary>
    public class SaveVector
    {
        public double X;
        public double Y;
        public double Z;

        public static SaveVector One => new SaveVector { X = 1, Y = 1, Z = 1 };
    }

    /// <summary>A rotation. The identity is (0, 0, 0, 1).</summary>
    public class SaveQuaternion
    {
        public double X;
        public double Y;
        public double Z;
        public double W = 1;
    }

    /// <summary>The RNG seed to continue from (deterministic continuation).</summary>
    public class SaveRng
    {
        public int Seed;
    }

    /// <summary>One rolled item as a save keeps it: the instance's actor name, the roll's own
    /// numbers and name, and — when it was worn — which actor wore it under which bag name.</summary>
    public class SaveItemRoll
    {
        /// <summary>The item actor's name, the same identity the spawned/actor records use.</summary>
        public string Actor = "";
        public string Base = "";
        public string Rarity = "Common";
        public int ItemLevel = 1;
        public string DisplayName = "";
        public List<SaveItemStat> Stats = new List<SaveItemStat>();
        /// <summary>The affixes that rolled, by their data names.</summary>
        public List<string> Affixes = new List<string>();
        /// <summary>The wearer's actor name, or empty when the item was not worn.</summary>
        public string WornBy = "";
        /// <summary>The bag name it was worn under — what `unequip` matches.</summary>
        public string WornName = "";

        /// <summary>The in-memory roll this record stands for.</summary>
        public ItemRoll ToRoll()
        {
            var roll = new ItemRoll
            {
                Base = Base ?? "",
                Rarity = string.IsNullOrEmpty(Rarity) ? "Common" : Rarity,
                ItemLevel = ItemLevel,
                DisplayName = DisplayName ?? "",
            };
            foreach (SaveItemStat stat in Stats)
            {
                if (stat == null || string.IsNullOrEmpty(stat.Stat))
                    continue;
                roll.Stats.Add(new ItemStat(stat.Stat, stat.Value));
            }
            foreach (string affix in Affixes)
            {
                if (!string.IsNullOrEmpty(affix))
                    roll.AffixNames.Add(affix);
            }
            return roll;
        }

        public static SaveItemRoll FromRoll(string actorName, ItemRoll roll)
        {
            var saved = new SaveItemRoll
            {
                Actor = actorName ?? "",
                Base = roll?.Base ?? "",
                Rarity = roll?.Rarity ?? "Common",
                ItemLevel = roll?.ItemLevel ?? 1,
                DisplayName = roll?.DisplayName ?? "",
            };
            if (roll != null)
            {
                foreach (ItemStat stat in roll.Stats)
                {
                    if (stat == null || string.IsNullOrEmpty(stat.Stat))
                        continue;
                    saved.Stats.Add(new SaveItemStat { Stat = stat.Stat, Value = stat.Value });
                }
                foreach (string affix in roll.AffixNames)
                {
                    if (!string.IsNullOrEmpty(affix))
                        saved.Affixes.Add(affix);
                }
            }
            return saved;
        }

        public void EnsureSections()
        {
            if (Actor == null)
                Actor = "";
            if (Base == null)
                Base = "";
            if (Rarity == null)
                Rarity = "Common";
            if (DisplayName == null)
                DisplayName = "";
            if (Stats == null)
                Stats = new List<SaveItemStat>();
            if (Affixes == null)
                Affixes = new List<string>();
            if (WornBy == null)
                WornBy = "";
            if (WornName == null)
                WornName = "";
            foreach (SaveItemStat stat in Stats)
                stat?.EnsureSections();
        }
    }

    /// <summary>One stat a saved roll grants.</summary>
    public class SaveItemStat
    {
        public string Stat = "";
        public double Value;

        public void EnsureSections()
        {
            if (Stat == null)
                Stat = "";
        }
    }
}
