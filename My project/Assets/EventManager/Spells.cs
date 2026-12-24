using System;
using System.Collections.Generic;

namespace Game
{
    /// <summary>One spell's data (Task 38e, Flax <c>Runtime/Spells.cs</c>): what `cast` spends and
    /// what it sends off.</summary>
    public class SpellStats
    {
        public string Name = "";
        /// <summary>Mana one cast costs (`my Mana`).</summary>
        public double Mana = 10;
        /// <summary>Seconds before the same actor may cast this spell again.</summary>
        public double Cooldown = 1;
        /// <summary>Damage stamped onto the spawned projectile (`my damage`).</summary>
        public double Damage = 10;
        /// <summary>Blast radius in metres for an explosive projectile (`my blast`).</summary>
        public double Blast;
        /// <summary>Damage type the projectile carries (`my Element`): fire, cold, poison, ...</summary>
        public string Element = "";
        /// <summary>Actor template the cast clones. Empty = no projectile, the message branch.</summary>
        public string Bullet = "";
        /// <summary>Projectile speed in metres/second (`my BulletSpeed`) — Flax wrote cm/s.</summary>
        public double Speed = 4;
        /// <summary>Projectile lifetime in seconds (`my Life` / `my TimeLeft`).</summary>
        public double Life = 3;
        /// <summary>Sound played by the caster when the spell goes off.</summary>
        public string Sound = "";
    }

    /// <summary>
    /// Spell definitions (Task 38e), shaped exactly like <see cref="WeaponData"/>.
    ///
    /// The action word is <c>cast "&lt;spell&gt;"</c> / <c>cast "&lt;spell&gt;" at &lt;thing&gt;</c>.
    /// Mana is the caster's own <c>my Mana</c>; the cooldown is the spell's own named timer in
    /// <see cref="Cooldowns"/>, per actor and per spell, so two spells on one sheet cool down
    /// independently.
    ///
    /// Distances and speeds are the port's units: Flax's 400 cm/s is 4 m/s, and a 180 cm blast is
    /// 1.8 m.
    /// </summary>
    public static class SpellData
    {
        /// <summary>The data file's name, like <c>WeaponData.events</c>.</summary>
        public const string FileName = "SpellData";

        /// <summary>Every field a spell has, in a stable order.</summary>
        public static readonly string[] FieldNames =
        {
            "Mana", "Cooldown", "Damage", "Blast", "Element", "Bullet", "Speed", "Life", "Sound",
        };

        private static readonly DataTable Table = new DataTable(FileName, FieldNames);

        /// <summary>
        /// Reads <c>&lt;Spell&gt; &lt;Field&gt;</c> assignments out of a data file, e.g.
        /// <c>when game starts</c> → <c>set Fireball Mana to 10</c>. Called once per load/reload by
        /// the bridge; pass null to forget the previous table.
        /// </summary>
        public static void LoadData(ProgramFile file)
        {
            Table.LoadData(file);
        }

        /// <summary>How many rows the loaded file defines.</summary>
        public static int RowCount => Table.RowCount;

        /// <summary>The spell names the project defines right now, sorted, for help messages.</summary>
        public static string KnownNames()
        {
            return Table.KnownNames();
        }

        /// <summary>
        /// The spelling to store as the spell's name, or null when nothing defines that spell.
        /// A data-file entry wins (any casing); otherwise the spell must have at least one
        /// <c>&lt;Spell&gt; &lt;Field&gt;</c> global.
        /// </summary>
        public static string CanonicalFor(EventVariables variables, string spellName)
        {
            if (string.IsNullOrEmpty(spellName))
                return null;
            return Table.CanonicalFor(variables, spellName);
        }

        /// <summary>True when the named spell exists — what decides whether <c>my &lt;Spell&gt;Cooldown</c>
        /// is a computed readout rather than an ordinary variable.</summary>
        public static bool IsKnown(EventVariables variables, string spellName)
        {
            return CanonicalFor(variables, spellName) != null;
        }

        /// <summary>The spell's full data, or false when nothing defines it.</summary>
        public static bool TryGet(EventVariables variables, string spellName, out SpellStats stats)
        {
            stats = null;
            string canonical = CanonicalFor(variables, spellName);
            if (canonical == null)
                return false;
            var result = new SpellStats { Name = canonical };
            foreach (string field in FieldNames)
                if (Table.TryRead(variables, canonical, field, out ValueBox value))
                    Apply(result, field, value);
            stats = result;
            return true;
        }

        private static void Apply(SpellStats stats, string field, ValueBox value)
        {
            switch (field)
            {
                case "Mana": stats.Mana = value.AsNumber(); break;
                case "Cooldown": stats.Cooldown = value.AsNumber(); break;
                case "Damage": stats.Damage = value.AsNumber(); break;
                case "Blast": stats.Blast = value.AsNumber(); break;
                case "Element": stats.Element = value.AsText(); break;
                case "Bullet": stats.Bullet = value.AsText(); break;
                case "Speed": stats.Speed = value.AsNumber(); break;
                case "Life": stats.Life = value.AsNumber(); break;
                case "Sound": stats.Sound = value.AsText(); break;
            }
        }
    }

    /// <summary>What one `cast` decided to do (Flax <c>CastOutcome</c>).</summary>
    public enum CastOutcome
    {
        /// <summary>The spell exists, its timer is ready and the mana was spent.</summary>
        Cast,

        /// <summary>No <c>SpellData.events</c> entry and no <c>&lt;Spell&gt; &lt;Field&gt;</c> global names it.</summary>
        UnknownSpell,

        /// <summary>A skill node names this spell and the caster has not learned it yet (39c).</summary>
        Locked,

        /// <summary>The caster's own timer for this spell is still running.</summary>
        CoolingDown,

        /// <summary>The caster has no <c>my Mana</c>, or holds less than the spell costs.</summary>
        NoMana,
    }

    /// <summary>The verdict of one `cast`: what was decided, and the spell's data when one was found.</summary>
    public struct CastDecision
    {
        public CastOutcome Outcome;
        /// <summary>The spell's data, or null when nothing defines the spell.</summary>
        public SpellStats Spell;
        /// <summary>True when the spell may go off — mana spent and timer started.</summary>
        public bool Cast => Outcome == CastOutcome.Cast;
    }

    /// <summary>
    /// The rule behind `cast` (Flax <c>SpellCasting.Decide</c>): unknown spell, cooling down, short
    /// mana, or a cast.
    ///
    /// A cast is decided once, here: the mana is spent through the pool's own bounds
    /// (<see cref="HealthManager.TrySpendMana"/>) and the spell's timer started in the shared table
    /// (<see cref="Cooldowns"/>) before this returns, so asking twice in one tick spends once and
    /// the second answer is <see cref="CastOutcome.CoolingDown"/>. The order matters: a cooling
    /// spell is refused before the purse is touched, and a short purse starts no timer.
    ///
    /// A spell locked by a skill node (39c) is refused before the purse is touched, the way Flax
    /// ordered it: `unknown`, `locked`, `cooling down`, `no mana`, `cast`.
    /// </summary>
    public static class SpellCasting
    {
        public static CastDecision Decide(EventVariables variables, Cooldowns cooldowns, object caster, string spellName)
        {
            var decision = new CastDecision { Outcome = CastOutcome.UnknownSpell };
            if (caster == null)
                return decision;

            if (!SpellData.TryGet(variables, spellName ?? "", out SpellStats spell))
                return decision;
            decision.Spell = spell;

            // A spell a skill node names is locked until that node is learned (39c). A spell no
            // skill names is unlocked, so a project without skill trees casts as before.
            if (!SkillTree.IsSpellUnlocked(variables, caster, spell.Name))
            {
                decision.Outcome = CastOutcome.Locked;
                return decision;
            }

            // A refusal is normal play: the spell is cooling on this caster.
            if (cooldowns != null && !cooldowns.Ready(caster, spell.Name))
            {
                decision.Outcome = CastOutcome.CoolingDown;
                return decision;
            }

            // `my Mana` is the purse: no purse, or too little in it, refuses the cast without
            // touching the timer.
            if (!HealthManager.TrySpendMana(variables, caster, spell.Mana))
            {
                decision.Outcome = CastOutcome.NoMana;
                return decision;
            }

            cooldowns?.Start(caster, spell.Name, spell.Cooldown);
            decision.Outcome = CastOutcome.Cast;
            return decision;
        }
    }

    /// <summary>
    /// The feedback half of `cast`: a refused cast is silent on screen, but the caster's own sheet
    /// hears <c>when cast fails "&lt;spell&gt;"</c>, so a HUD can flash the slot.
    /// </summary>
    public static class CastFeedback
    {
        /// <summary>Raises the caster's `when cast fails "&lt;spell&gt;"` for one refused cast —
        /// a cooling timer, a short purse or a spell a skill has not unlocked yet.
        /// The type is qualified because `Game` has a parser-only `EventRuntime` stub.</summary>
        public static void RaiseFailed(global::EventRuntime runtime, object caster, string spell)
        {
            if (runtime == null || caster == null || string.IsNullOrEmpty(spell))
                return;
            runtime.RaisePush(caster, new PushSignal
            {
                Kind = TriggerKind.CastFailed,
                Name = spell,
                Other = caster,
            });
        }
    }
}
