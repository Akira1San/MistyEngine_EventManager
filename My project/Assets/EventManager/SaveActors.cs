using System;
using System.Collections.Generic;

namespace Game
{
    /// <summary>
    /// One live sheet as a save reads it (Flax <c>Runtime/SaveActors.cs</c>, port task 40d). The
    /// engine-free half cannot read a transform or an active flag, so the bridge fills this view
    /// from the actor before the save copies it.
    /// </summary>
    public sealed class SaveActorView
    {
        /// <summary>The key the per-object variables are stored under.</summary>
        public object Host;
        /// <summary>The <c>.events</c> source name, so a scene reload can rebuild the sheet.</summary>
        public string Source = "";
        public string Actor = "";
        public int Player;
        public bool Physics;
        public bool Active = true;
        public SaveTransform Transform = new SaveTransform();
        /// <summary>The sheet's <c>CurrentState</c>; empty when it never set one.</summary>
        public string State = "";
        /// <summary>The prefab/template this actor came from, or empty.</summary>
        public string SpawnedFrom = "";
        /// <summary>The vehicle actor this actor rides in (GTA2 §7, Part E), or empty.</summary>
        public string Vehicle = "";
        /// <summary>True when the actor drives that vehicle.</summary>
        public bool Driver;
        public List<SaveBagEntry> Bag = new List<SaveBagEntry>();
        public List<string> Equipped = new List<string>();
    }

    /// <summary>
    /// What a load needs from the running game, and the only part of the actor half the port
    /// cannot do on its own: the engine transform, the active flag, the bag store and a rebuilt
    /// sheet. The Misty bridge implements it in <c>EventRuntime.Save.cs</c>; the harness implements
    /// it with plain objects.
    /// </summary>
    public interface ISaveActorWorld
    {
        /// <summary>Every real sheet — never the global Game host.</summary>
        IEnumerable<SaveActorView> Actors();

        /// <summary>The live actor with that name, or null.</summary>
        object FindActor(string name);

        /// <summary>Writes the saved transform, active flag and spawned-from mark.</summary>
        void Place(object actor, SaveActor saved);

        /// <summary>
        /// Puts the saved sheet fields on the actor: player, physics flag and state. The pushes and
        /// waits the reload started are dropped, and the state is written to both current and
        /// previous state so a load is a moment in the run, not a new actor arriving. False when
        /// the actor has no sheet.
        /// </summary>
        bool WriteSheet(object actor, SaveActor saved);

        /// <summary>Builds the actor's sheet from a saved source. False when that source is gone.</summary>
        bool RebuildSheet(object actor, string source);

        /// <summary>Empties the actor's bag, then fills it from the saved entries: replaced, not merged.</summary>
        void ReplaceBag(object actor, List<SaveBagEntry> bag);

        /// <summary>Replaces the actor's equipment. The port keeps equipment in per-actor
        /// variables, so the bridge may do nothing here and let the variables do the work.</summary>
        void ReplaceEquipment(object actor, List<string> equipped);
    }

    /// <summary>
    /// One save's worth of per-actor state (Flax task 30 part C, port task 40d): every real
    /// sheet's source, identity, place in the world, per-object variables, bag, equipment and
    /// current state.
    ///
    /// A load runs after the scene has reloaded, so every scene actor is a fresh object whose
    /// sheet has just run its authored defaults and its <c>when scene starts</c> code. The save is
    /// applied over that fresh sheet: per-object variables are merged (a saved value wins, an
    /// authored default the save never wrote stays), while the bag and the equipment are
    /// replaced, because "what the actor carried at save time" is not something to merge.
    ///
    /// A saved actor this scene cannot provide is collected in <see cref="Result.Missing"/> and
    /// reported once.
    /// </summary>
    public static class SaveActors
    {
        /// <summary>What a restore did: actors put back, sheets rebuilt, and the saved names this
        /// scene could not provide.</summary>
        public class Result
        {
            public int Restored;
            public int Rebuilt;
            public List<string> Missing = new List<string>();
        }

        /// <summary>
        /// Every real sheet as one record, sorted by actor name then source, so two runs with the
        /// same actors write byte-identical files.
        /// </summary>
        public static List<SaveActor> Capture(EventVariables variables, IEnumerable<SaveActorView> views)
        {
            var saved = new List<SaveActor>();
            if (views == null)
                return saved;

            var real = new List<SaveActorView>();
            foreach (SaveActorView view in views)
            {
                if (view != null)
                    real.Add(view);
            }
            real.Sort((left, right) =>
            {
                int byName = string.CompareOrdinal(left.Actor ?? "", right.Actor ?? "");
                return byName != 0 ? byName : string.CompareOrdinal(left.Source ?? "", right.Source ?? "");
            });

            foreach (SaveActorView view in real)
                saved.Add(CaptureOne(variables, view));
            return saved;
        }

        /// <summary>One sheet's record. Public so a later part can save an actor on its own.</summary>
        public static SaveActor CaptureOne(EventVariables variables, SaveActorView view)
        {
            if (view == null)
                return new SaveActor();
            var saved = new SaveActor
            {
                Source = view.Source ?? "",
                Actor = view.Actor ?? "",
                Player = view.Player,
                Physics = view.Physics,
                Active = view.Active,
                Transform = CopyTransform(view.Transform),
                State = string.IsNullOrEmpty(view.State) ? "default" : view.State,
                SpawnedFrom = view.SpawnedFrom ?? "",
                Vehicle = view.Vehicle ?? "",
                Driver = view.Driver,
            };

            if (variables != null && view.Host != null)
            {
                foreach (string name in variables.LocalNames(view.Host))
                {
                    if (variables.HasLocalTable(view.Host, name))
                        saved.Variables.Add(SaveVariable.FromTable(name, variables.CopyLocalTable(view.Host, name)));
                    else
                        saved.Variables.Add(SaveVariable.FromBox(name, variables.GetLocal(view.Host, name)));
                }
            }

            if (view.Bag != null)
            {
                foreach (SaveBagEntry entry in view.Bag)
                {
                    if (entry == null || string.IsNullOrEmpty(entry.Thing))
                        continue;
                    var copied = new SaveBagEntry { Thing = entry.Thing, Count = entry.Count };
                    if (entry.Instances != null)
                        copied.Instances.AddRange(entry.Instances);
                    saved.Bag.Add(copied);
                }
            }

            if (view.Equipped != null)
            {
                foreach (string thing in view.Equipped)
                {
                    if (!string.IsNullOrEmpty(thing))
                        saved.Equipped.Add(thing);
                }
            }
            return saved;
        }

        /// <summary>
        /// Applies a save's actor records after the scene has reloaded. Music world supplies the
        /// engine half; this method owns the merge rules, the rebuild and the missing report.
        /// </summary>
        public static Result Restore(EventVariables variables, SaveData data, ISaveActorWorld world,
            Action<string> warn = null)
        {
            if (variables == null)
                throw new ArgumentNullException(nameof(variables));
            if (data == null)
                throw new ArgumentNullException(nameof(data));
            data.EnsureSections();
            if (warn == null)
                warn = _ => { };
            var result = new Result();

            foreach (SaveActor saved in data.Actors)
            {
                if (saved == null)
                    continue;
                string name = saved.Actor ?? "";
                if (name.Length == 0)
                {
                    warn("The save has an actor record with no name, so it was skipped.");
                    result.Missing.Add("");
                    continue;
                }

                object actor = world == null ? null : world.FindActor(name);
                if (actor == null)
                {
                    warn("The save has a sheet for \"" + name +
                        "\", but this scene has no actor by that name, so it was skipped.");
                    result.Missing.Add(name);
                    continue;
                }

                world.Place(actor, saved);

                // The variables are merged over the reloaded sheet: the save's value wins, an
                // authored default it never wrote stays.
                foreach (SaveVariable variable in saved.Variables)
                {
                    if (variable == null || string.IsNullOrEmpty(variable.Name))
                        continue;
                    if (string.Equals((variable.Kind ?? "").Trim(), "table", StringComparison.OrdinalIgnoreCase))
                        variables.SetLocalTable(actor, variable.Name, variable.ToTableEntries());
                    else
                        variables.SetLocal(actor, variable.Name, variable.ToBox());
                }

                // The bag and the equipment are replaced: what the actor carried is not merged.
                world.ReplaceBag(actor, saved.Bag);
                world.ReplaceEquipment(actor, saved.Equipped);

                bool hasSheet = world.WriteSheet(actor, saved);
                if (!hasSheet && !string.IsNullOrEmpty(saved.Source) && world.RebuildSheet(actor, saved.Source))
                {
                    hasSheet = world.WriteSheet(actor, saved);
                    if (hasSheet)
                        result.Rebuilt++;
                }
                if (!hasSheet && !string.IsNullOrEmpty(saved.Source))
                {
                    warn("The save has a sheet for \"" + name + "\" from \"" + saved.Source +
                        "\", but there is no sheet to put its state back on.");
                }

                result.Restored++;
            }

            return result;
        }

        /// <summary>A copy, so a save never aliases the bridge's own transform object.</summary>
        private static SaveTransform CopyTransform(SaveTransform transform)
        {
            if (transform == null)
                return new SaveTransform();
            return new SaveTransform
            {
                Position = new SaveVector
                {
                    X = transform.Position?.X ?? 0,
                    Y = transform.Position?.Y ?? 0,
                    Z = transform.Position?.Z ?? 0,
                },
                Orientation = new SaveQuaternion
                {
                    X = transform.Orientation?.X ?? 0,
                    Y = transform.Orientation?.Y ?? 0,
                    Z = transform.Orientation?.Z ?? 0,
                    W = transform.Orientation?.W ?? 1,
                },
                Scale = new SaveVector
                {
                    X = transform.Scale?.X ?? 1,
                    Y = transform.Scale?.Y ?? 1,
                    Z = transform.Scale?.Z ?? 1,
                },
            };
        }
    }
}
