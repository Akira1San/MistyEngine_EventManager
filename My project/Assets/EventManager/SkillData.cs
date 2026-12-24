using System;
using System.Collections.Generic;

namespace Game
{
    /// <summary>One skill tree node's data (Task 39a, Flax `Runtime/SkillData.cs`): what learning
    /// it costs and what it grants.</summary>
    public class SkillStats
    {
        public string Name = "";
        /// <summary>Skill points one level of this skill costs.</summary>
        public double Cost = 1;
        /// <summary>Highest level the skill can reach.</summary>
        public double MaxLevel = 5;
        /// <summary>Another skill that must be learned first (empty = none).</summary>
        public string Prereq = "";
        /// <summary>That prerequisite skill's required level.</summary>
        public double PrereqLevel = 0;
        /// <summary>Buff applied when the node is learned (empty = none).</summary>
        public string Buff = "";
        /// <summary>Buff magnitude per level.</summary>
        public double BuffAmount = 1;
        /// <summary>Permanent stat raised by one per level (empty = none), e.g. <c>FireDamage</c>.</summary>
        public string Stat = "";
        /// <summary>Spell unlocked when the node is learned (empty = none).</summary>
        public string Spell = "";
    }

    /// <summary>
    /// Skill tree definitions (Task 39a), shaped exactly like <see cref="WeaponData"/> and
    /// <see cref="SpellData"/>.
    ///
    /// A skill is a row of fields authored as <c>&lt;Skill&gt; &lt;Field&gt;</c> globals in
    /// <c>SkillTree.events</c> — for example <c>FireMastery Cost</c>. Every field the file does not
    /// set keeps the built-in default above, so a sheet can author just the fields it cares about.
    /// A skill that exists only as such live globals is a valid skill too.
    /// </summary>
    public static class SkillData
    {
        /// <summary>
        /// The data file's name. It is <c>SkillTree</c> rather than <c>SkillData</c> because the
        /// shipped tree in <c>SkillTree.events</c> is the only copy: a second table file would
        /// drift from the worked example it was copied from.
        /// </summary>
        public const string FileName = "SkillTree";

        /// <summary>Every field a skill has, longest first so no field masks a longer one.</summary>
        public static readonly string[] FieldNames =
        {
            "Cost", "MaxLevel", "Prereq", "PrereqLevel", "Buff", "BuffAmount", "Stat", "Spell",
        };

        private static readonly DataTable Table = new DataTable(FileName, FieldNames);

        /// <summary>
        /// Reads <c>&lt;Skill&gt; &lt;Field&gt;</c> assignments out of a data file, e.g.
        /// <c>when game starts</c> → <c>set FireMastery Cost to 1</c>. Called once per load/reload
        /// by the bridge; pass null to forget the previous table.
        /// </summary>
        public static void LoadData(ProgramFile file)
        {
            Table.LoadData(file);
        }

        /// <summary>How many rows the loaded file defines.</summary>
        public static int RowCount => Table.RowCount;

        /// <summary>The skill names the project defines right now, sorted, for help messages.</summary>
        public static string KnownNames(EventVariables variables)
        {
            return string.Join(", ", KnownSkills(variables));
        }

        /// <summary>
        /// Every skill the project defines right now: the loaded rows plus any skill that exists
        /// only as live <c>&lt;Skill&gt; &lt;Field&gt;</c> globals (the same rule
        /// <see cref="CanonicalFor"/> uses), sorted and without duplicates.
        /// </summary>
        public static List<string> KnownSkills(EventVariables variables)
        {
            var names = Table.SortedRowNames();
            if (variables != null)
            {
                foreach (string global in variables.GlobalNames)
                {
                    if (!Table.TrySplit(global, out string row, out _))
                        continue;
                    bool exists = false;
                    foreach (string known in names)
                        if (string.Equals(known, row, StringComparison.OrdinalIgnoreCase))
                        {
                            exists = true;
                            break;
                        }
                    if (!exists)
                        names.Add(row);
                }
                names.Sort(StringComparer.OrdinalIgnoreCase);
            }
            return names;
        }

        /// <summary>
        /// The spelling to store as the skill's name, or null when nothing defines that skill.
        /// A data-file entry wins (any casing); otherwise the skill must have at least one
        /// <c>&lt;Skill&gt; &lt;Field&gt;</c> global.
        /// </summary>
        public static string CanonicalFor(EventVariables variables, string skillName)
        {
            if (string.IsNullOrEmpty(skillName))
                return null;
            return Table.CanonicalFor(variables, skillName);
        }

        /// <summary>True when the named skill exists.</summary>
        public static bool IsKnown(EventVariables variables, string skillName)
        {
            return CanonicalFor(variables, skillName) != null;
        }

        /// <summary>The skill's full data, or false when nothing defines it.</summary>
        public static bool TryGet(EventVariables variables, string skillName, out SkillStats stats)
        {
            stats = null;
            string canonical = CanonicalFor(variables, skillName);
            if (canonical == null)
                return false;
            var result = new SkillStats { Name = canonical };
            foreach (string field in FieldNames)
                if (Table.TryRead(variables, canonical, field, out ValueBox value))
                    Apply(result, field, value);
            stats = result;
            return true;
        }

        private static void Apply(SkillStats stats, string field, ValueBox value)
        {
            switch (field)
            {
                case "Cost": stats.Cost = value.AsNumber(); break;
                case "MaxLevel": stats.MaxLevel = value.AsNumber(); break;
                case "Prereq": stats.Prereq = value.AsText(); break;
                case "PrereqLevel": stats.PrereqLevel = value.AsNumber(); break;
                case "Buff": stats.Buff = value.AsText(); break;
                case "BuffAmount": stats.BuffAmount = value.AsNumber(); break;
                case "Stat": stats.Stat = value.AsText(); break;
                case "Spell": stats.Spell = value.AsText(); break;
            }
        }
    }
}
