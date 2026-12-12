using System;

namespace Game
{
    /// <summary>
    /// The slot half of the save words (Flax <c>Runtime/SaveGames.cs</c>, port task 40e):
    /// <c>save game</c>, <c>autosave</c>, <c>load game</c> and <c>delete save</c> as one
    /// engine-free coordinator. It owns slot normalization, the read/write/delete calls into
    /// <see cref="SaveFile"/>, the mapping from a file status to one sentence, and nothing else —
    /// the runtime raises the <c>when game saves</c> / <c>when game loads</c> announcements after a
    /// result says the work is done.
    ///
    /// Every failure comes back as a <see cref="Result"/> with a message a player can act on.
    /// Nothing here throws at a sheet that wrote a slot name with a typo in it.
    /// </summary>
    public static class SaveGames
    {
        /// <summary>
        /// The project folder every slot lives under. Set once at startup by <c>EventManager</c>.
        /// Empty means there is nowhere to keep saves, so the words say so instead of throwing.
        /// </summary>
        public static string ProjectFolder = "";

        /// <summary>What one save, load or delete attempted and how it ended.</summary>
        public enum Outcome
        {
            /// <summary>The slot was written.</summary>
            Saved,
            /// <summary>The slot was read and restored.</summary>
            Loaded,
            /// <summary>The slot file was removed.</summary>
            Deleted,
            /// <summary>That slot has no file on disk. Not a crash — there was nothing to do.</summary>
            Missing,
            /// <summary>The file exists but is not a readable save.</summary>
            Damaged,
            /// <summary>The file was written by a newer build; the running game was left alone.</summary>
            NewerVersion,
            /// <summary>The save is readable but cannot be restored here (its scene is gone).</summary>
            Refused,
            /// <summary>There is no project folder, or the disk itself failed.</summary>
            Failed,
        }

        /// <summary>One attempt: what happened, the normalized slot, and a sentence to show.</summary>
        public class Result
        {
            public Outcome Outcome;
            public string Slot = "";
            public string Message = "";

            /// <summary>True for the three outcomes that did something.</summary>
            public bool Ok => Outcome == Outcome.Saved ||
                              Outcome == Outcome.Loaded ||
                              Outcome == Outcome.Deleted;
        }

        /// <summary>True when that slot has a file — what `save slot exists "…"` asks.</summary>
        public static bool SlotExists(string slot)
        {
            return !string.IsNullOrEmpty(ProjectFolder) && SaveFile.Exists(ProjectFolder, slot);
        }

        /// <summary>
        /// <c>save game</c> / <c>save game to "slot"</c>: captures the whole run and writes it to
        /// the slot. A blank slot means <see cref="SaveFile.DefaultSlot"/>.
        /// </summary>
        public static Result Save(string slot, EventVariables variables, SaveScene scene,
            SaveSnapshotHooks hooks = null, string folder = null, Action<string> warn = null)
        {
            string normalized = SaveFile.NormalizeSlot(slot);
            string root = folder ?? ProjectFolder;
            if (string.IsNullOrEmpty(root))
            {
                return Report(warn, new Result
                {
                    Outcome = Outcome.Failed,
                    Slot = normalized,
                    Message = "I could not find the project folder, so there is nowhere to keep saves. Saving is off for this session.",
                });
            }

            try
            {
                SaveData data = SaveSnapshot.Capture(variables, scene, hooks);
                SaveFile.Write(root, normalized, data);
                return new Result { Outcome = Outcome.Saved, Slot = normalized };
            }
            catch (Exception error)
            {
                return Report(warn, new Result
                {
                    Outcome = Outcome.Failed,
                    Slot = normalized,
                    Message = "I could not save slot \"" + normalized + "\" (" + error.Message + "). The game keeps running.",
                });
            }
        }

        /// <summary><c>autosave</c>: the same capture as <see cref="Save"/>, always into the fixed
        /// slot, so a checkpoint can never overwrite a save the player made on purpose.</summary>
        public static Result Autosave(EventVariables variables, SaveScene scene,
            SaveSnapshotHooks hooks = null, string folder = null, Action<string> warn = null)
        {
            return Save(SaveFile.AutosaveSlot, variables, scene, hooks, folder, warn);
        }

        /// <summary>
        /// The slot's file, read but not applied. The load word needs the saved scene name before it
        /// touches the running game, because a Misty scene reload finishes between frames: the word
        /// reloads first and applies the state afterwards.
        /// </summary>
        public static SaveFileResult Read(string slot, string folder = null)
        {
            string root = folder ?? ProjectFolder;
            string normalized = SaveFile.NormalizeSlot(slot);
            if (string.IsNullOrEmpty(root))
            {
                return new SaveFileResult
                {
                    Status = SaveFileStatus.Missing,
                    Message = "I could not find the project folder, so there is nowhere to read saves from. Loading is off for this session.",
                };
            }
            return SaveFile.TryRead(root, normalized);
        }

        /// <summary>
        /// <c>load game</c> / <c>load game from "slot"</c>: reads the slot first, so a missing,
        /// damaged or newer file never changes the running game, then hands the data to
        /// <see cref="SaveSnapshot.Load"/>. Only a complete restore answers <see cref="Outcome.Loaded"/>.
        /// </summary>
        public static Result Load(string slot, EventVariables variables, ItemAffixes affixes,
            ISaveSceneBridge scene, SaveSnapshotHooks hooks = null, string folder = null,
            Action<string> warn = null)
        {
            string normalized = SaveFile.NormalizeSlot(slot);
            string root = folder ?? ProjectFolder;
            if (string.IsNullOrEmpty(root))
            {
                return Report(warn, new Result
                {
                    Outcome = Outcome.Failed,
                    Slot = normalized,
                    Message = "I could not find the project folder, so there is nowhere to read saves from. Loading is off for this session.",
                });
            }

            SaveFileResult read = SaveFile.TryRead(root, normalized);
            if (!read.Loaded)
            {
                return Report(warn, new Result
                {
                    Outcome = OutcomeOf(read.Status),
                    Slot = normalized,
                    Message = read.Message,
                });
            }

            bool loaded;
            try
            {
                loaded = SaveSnapshot.Load(variables, affixes, read.Data, scene, hooks);
            }
            catch (Exception error)
            {
                return Report(warn, new Result
                {
                    Outcome = Outcome.Failed,
                    Slot = normalized,
                    Message = "I could not load slot \"" + normalized + "\" (" + error.Message +
                        "). The game may be partway through the load.",
                });
            }

            if (!loaded)
            {
                // SaveSnapshot.Load has already said which scene is missing; a second warning
                // would only repeat it.
                return new Result
                {
                    Outcome = Outcome.Refused,
                    Slot = normalized,
                    Message = "The save in slot \"" + normalized +
                        "\" could not be restored, so the current game was left alone.",
                };
            }

            // An older schema still loads; this is the migration warning, not a failure.
            return Report(warn, new Result
            {
                Outcome = Outcome.Loaded,
                Slot = normalized,
                Message = read.HasWarning ? read.Message : "",
            });
        }

        /// <summary><c>delete save "slot"</c>: removes one slot file. A slot that is already gone
        /// says so instead of pretending it deleted something.</summary>
        public static Result Delete(string slot, string folder = null, Action<string> warn = null)
        {
            string normalized = SaveFile.NormalizeSlot(slot);
            string root = folder ?? ProjectFolder;
            if (string.IsNullOrEmpty(root))
            {
                return Report(warn, new Result
                {
                    Outcome = Outcome.Failed,
                    Slot = normalized,
                    Message = "I could not find the project folder, so there is nowhere to delete saves from.",
                });
            }

            try
            {
                if (!SaveFile.Delete(root, normalized))
                {
                    return Report(warn, new Result
                    {
                        Outcome = Outcome.Missing,
                        Slot = normalized,
                        Message = "There is no save in slot \"" + normalized + "\" to delete.",
                    });
                }
                return new Result { Outcome = Outcome.Deleted, Slot = normalized };
            }
            catch (Exception error)
            {
                return Report(warn, new Result
                {
                    Outcome = Outcome.Failed,
                    Slot = normalized,
                    Message = "I could not delete slot \"" + normalized + "\" (" + error.Message + ").",
                });
            }
        }

        private static Outcome OutcomeOf(SaveFileStatus status)
        {
            switch (status)
            {
                case SaveFileStatus.Missing:
                    return Outcome.Missing;
                case SaveFileStatus.Corrupt:
                    return Outcome.Damaged;
                case SaveFileStatus.NewerVersion:
                    return Outcome.NewerVersion;
                default:
                    return Outcome.Failed;
            }
        }

        /// <summary>Raises one warning for any message worth showing, and returns the same result.</summary>
        private static Result Report(Action<string> warn, Result result)
        {
            if (warn != null && !string.IsNullOrEmpty(result.Message))
                warn(result.Message);
            return result;
        }
    }
}
