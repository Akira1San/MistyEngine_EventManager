using System;

namespace Game
{
    /// <summary>
    /// Typed damage (port of Flax <c>Runtime/DamageTypes.cs</c>, Task 38a). One place that turns a
    /// written damage type (`fire`, `cold`, `poison`, `steel`, …) into the resistance stat it meets
    /// (`FireResist`, …) and spends a hit through the existing
    /// <see cref="HealthManager.Damage"/> pipeline: <c>&lt;Type&gt;Resist</c> takes its percentage
    /// off first, then <c>my Armor</c>, <c>my Shield</c> and <c>my Health</c>.
    ///
    /// Every type has a stat name; only the ones an actor carries do anything, so `steel` against an
    /// actor with <c>my FireResist 50</c> deals its full number. A resistance is a percentage
    /// clamped to 0..100, so <c>my FireResist 999</c> reads as immunity rather than healing the
    /// victim. <c>my AllResist</c> is added to the type's own resist before the clamp.
    ///
    /// Pure logic with no engine types, so the event runtime and the harness drive it directly; the
    /// words that reach it are <c>damage &lt;target&gt; by &lt;n&gt; [&lt;type&gt;]</c> and
    /// <c>damage area around &lt;spot&gt; by &lt;n&gt; [&lt;type&gt;] [for radius &lt;r&gt;]</c>.
    /// </summary>
    public static class DamageTypes
    {
        /// <summary>The general resistance every typed hit meets on top of its own
        /// <c>&lt;Type&gt;Resist</c>: `my AllResist` is spent here, so a rolled amulet's general
        /// resist works without a word of its own.</summary>
        public const string AllResist = "AllResist";

        /// <summary>The resistance stat a type meets: <c>fire</c> → <c>FireResist</c>,
        /// <c>cold</c> → <c>ColdResist</c>. An empty type has no stat.</summary>
        public static string ResistStat(string type)
        {
            if (string.IsNullOrWhiteSpace(type))
                return "";
            string trimmed = type.Trim();
            string first = trimmed.Substring(0, 1).ToUpperInvariant();
            string rest = trimmed.Length > 1 ? trimmed.Substring(1).ToLowerInvariant() : "";
            return first + rest + "Resist";
        }

        /// <summary>The penetration stat a type meets: <c>fire</c> → <c>FirePierce</c>. It is flat
        /// points taken off the victim's own <c>&lt;Type&gt;Resist</c> before <c>my AllResist</c> is
        /// added, so general resist stays a general defence. An empty type has no stat.</summary>
        public static string PierceStat(string type)
        {
            if (string.IsNullOrWhiteSpace(type))
                return "";
            string trimmed = type.Trim();
            string first = trimmed.Substring(0, 1).ToUpperInvariant();
            string rest = trimmed.Length > 1 ? trimmed.Substring(1).ToLowerInvariant() : "";
            return first + rest + "Pierce";
        }

        /// <summary>How much of <paramref name="type"/> the victim resists, as a percentage: its
        /// own <c>&lt;Type&gt;Resist</c> plus `my AllResist`, clamped together to 0..100. A stat the
        /// victim never set is 0, and untyped damage meets no resistance at all.</summary>
        public static double ResistOf(EventVariables variables, object victim, string type)
        {
            return ResistOf(variables, victim, type, 0);
        }

        /// <summary>The same resistance after the attacker's penetration: <paramref name="pierce"/>
        /// flat points come off the victim's own <c>&lt;Type&gt;Resist</c> (never off
        /// <c>my AllResist</c>), the remainder is added to the general resist and the sum is clamped
        /// to 0..100, so pierce can shave a resist down to nothing but cannot make a hit heal.</summary>
        public static double ResistOf(EventVariables variables, object victim, string type, double pierce)
        {
            string stat = ResistStat(type);
            if (variables == null || victim == null || stat.Length == 0)
                return 0;
            double own = 0;
            if (variables.HasLocal(victim, stat))
                own = variables.GetLocal(victim, stat).AsNumber();
            own = Math.Max(0, own - Math.Max(0, pierce));
            double general = 0;
            if (variables.HasLocal(victim, AllResist))
                general = variables.GetLocal(victim, AllResist).AsNumber();
            return Math.Max(0, Math.Min(100, own + general));
        }

        /// <summary>The number that reaches armor once the victim's resistance has taken its share:
        /// 30 fire against <c>my FireResist 50</c> is 15.</summary>
        public static double Mitigate(EventVariables variables, object victim, double amount, string type)
        {
            return Mitigate(variables, victim, amount, type, 0);
        }

        /// <summary>Resistance after the attacker's penetration, then the remaining share.</summary>
        public static double Mitigate(EventVariables variables, object victim, double amount, string type, double pierce)
        {
            if (amount <= 0)
                return 0;
            return amount * (100 - ResistOf(variables, victim, type, pierce)) / 100;
        }

        /// <summary>Resists the hit, then spends it through armor → shield → health, exactly the
        /// path <c>add -&lt;n&gt; to Health</c> uses. A sheet that never declared health is left
        /// alone, as <see cref="HealthManager.Damage"/> already promises.</summary>
        public static DamageResult Apply(EventVariables variables, object victim, double amount, string type)
        {
            return Apply(variables, victim, amount, type, 0);
        }

        /// <summary>The same hit with the attacker's penetration already resolved.</summary>
        public static DamageResult Apply(EventVariables variables, object victim, double amount, string type, double pierce)
        {
            return HealthManager.Damage(variables, victim, Mitigate(variables, victim, amount, type, pierce));
        }
    }
}
