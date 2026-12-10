using System;
using System.Collections.Generic;

namespace Game
{
    /// <summary>
    /// The rolled-item half of a save (Flax task 37 F14, port task 40d). <see cref="ItemAffixes"/>
    /// keys its rolls by the item actor, which a save cannot write, so this section names each
    /// instance instead and rebuilds the roll on load.
    ///
    /// The order is the point: it runs after the scene reloads, after the spawned roots are
    /// recreated, and after the actor records put the wearer's variables, bag and equipment back —
    /// so the item actors exist before a roll is attached, and the affix stats already saved in the
    /// wearer's variables are never added twice.
    /// </summary>
    public static class SaveItems
    {
        /// <summary>What a restore did: rolls attached to live item actors, worn applications
        /// recorded, and the saved item names this scene lacks.</summary>
        public class Result
        {
            public int Restored;
            public int Worn;
            public List<string> Missing = new List<string>();
        }

        /// <summary>
        /// Every roll currently stamped on an item actor, sorted by actor name so two runs with the
        /// same items write byte-identical files. A worn item also records its wearer and the bag
        /// name it went on under.
        /// </summary>
        public static List<SaveItemRoll> Capture(ItemAffixes affixes, Func<object, string> nameOf)
        {
            var saved = new List<SaveItemRoll>();
            if (affixes == null || nameOf == null)
                return saved;

            foreach (KeyValuePair<object, ItemRoll> pair in affixes.AllRolls())
            {
                object item = pair.Key;
                ItemRoll roll = pair.Value;
                if (item == null || roll == null)
                    continue;
                string actor = nameOf(item) ?? "";
                if (actor.Length == 0)
                    continue;

                SaveItemRoll entry = SaveItemRoll.FromRoll(actor, roll);
                object wearer = affixes.WearerOf(item);
                if (wearer != null)
                {
                    entry.WornBy = nameOf(wearer) ?? "";
                    entry.WornName = affixes.WornNameOf(item);
                }
                saved.Add(entry);
            }

            saved.Sort((left, right) => string.CompareOrdinal(left.Actor ?? "", right.Actor ?? ""));
            return saved;
        }

        /// <summary>
        /// Attaches each saved roll to its live item actor and, for a worn one, records the
        /// application without writing its stats again — the wearer's variables came back with
        /// them. An item actor this scene cannot provide is warned about and skipped.
        /// </summary>
        public static Result Restore(ItemAffixes affixes, SaveData data,
            Func<string, object> findActor = null, Action<string> warn = null)
        {
            if (affixes == null)
                throw new ArgumentNullException(nameof(affixes));
            if (data == null)
                throw new ArgumentNullException(nameof(data));
            data.EnsureSections();
            if (warn == null)
                warn = _ => { };
            var result = new Result();

            foreach (SaveItemRoll saved in data.Items)
            {
                if (saved == null || string.IsNullOrEmpty(saved.Actor))
                    continue;
                object item = findActor == null ? null : findActor(saved.Actor);
                if (item == null)
                {
                    warn("The save has a rolled item called \"" + saved.Actor +
                        "\", but this scene has no actor by that name, so its stats were not restored.");
                    result.Missing.Add(saved.Actor);
                    continue;
                }

                affixes.Stamp(item, saved.ToRoll());
                result.Restored++;

                if (string.IsNullOrEmpty(saved.WornBy))
                    continue;
                object wearer = findActor.Invoke(saved.WornBy);
                if (wearer == null)
                {
                    warn("The save says \"" + saved.Actor + "\" was worn by \"" + saved.WornBy +
                        "\", who is not in this scene, so only its roll was restored.");
                    continue;
                }
                if (affixes.RestoreApplication(wearer, saved.WornName, item))
                    result.Worn++;
            }

            return result;
        }
    }
}
