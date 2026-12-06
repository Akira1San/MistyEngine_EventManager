using System;

namespace Game
{
    /// <summary>
    /// RTS unit types (port of Flax <c>Runtime/UnitTypes.cs</c>, Task 22 Part A): what a unit
    /// moves over — <c>land</c>, <c>air</c> or <c>sea</c>.
    ///
    /// The type is an ordinary per-unit variable, so a sheet writes it once
    /// (<c>set my unit type to "air"</c>) and reads it back with <c>me is air</c>; nothing is
    /// remembered anywhere else. A unit that never wrote one — every sheet written before this
    /// word existed — is a land unit, which keeps the old behaviour.
    ///
    /// <b>Not ported:</b> Flax's <c>Ground</c> / <c>GroundFrom</c> / <c>CanCross</c> belong to the
    /// terrain map (Task 22 Part B), which this port has no equivalent of; a unit's type only
    /// reaches combat here (the matchup table), not movement. The type also names itself in
    /// <c>Matchups</c> and <c>AirTargeting</c>, so those read one spelling.
    /// </summary>
    public static class UnitTypes
    {
        /// <summary>The per-unit variable holding the type (`my unit type`).</summary>
        public const string Variable = "unit type";

        public const string Land = "land";
        public const string Air = "air";
        public const string Sea = "sea";

        /// <summary>Every type, in the order the help text lists them.</summary>
        public static readonly string[] All = { Land, Air, Sea };

        /// <summary>The type a unit has before its sheet writes one.</summary>
        public const string Default = Land;

        /// <summary>Both spellings the language accepts for the variable.</summary>
        private static readonly string[] VariableNames = { "unit type", "UnitType" };

        /// <summary>
        /// The canonical spelling of a written type, or null when it is not one. <c>ground</c> is
        /// deliberately absent — that alias belongs to the attack gate
        /// (<see cref="AirTargeting.Canonical"/>), not to a unit's own type.
        /// </summary>
        public static string Canonical(string written)
        {
            if (string.IsNullOrWhiteSpace(written))
                return null;
            string trimmed = written.Trim();
            foreach (string type in All)
                if (string.Equals(type, trimmed, StringComparison.OrdinalIgnoreCase))
                    return type;
            return null;
        }

        public static bool IsKnown(string written)
        {
            return Canonical(written) != null;
        }

        /// <summary>Every known type, comma-separated, for warning messages.</summary>
        public static string KnownNames()
        {
            return string.Join(", ", All);
        }

        /// <summary>True for the two spellings of the per-unit variable (<c>unit type</c>).</summary>
        public static bool IsVariableName(string name)
        {
            foreach (string candidate in VariableNames)
                if (string.Equals(candidate, name, StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        /// <summary>
        /// The unit's own <c>my unit type</c>, canonically spelled. A sheet that never wrote one
        /// (or wrote something that is not a type) reads as a land unit.
        /// </summary>
        public static string TypeOf(EventVariables variables, object unit)
        {
            if (variables == null || unit == null)
                return Default;
            foreach (string name in VariableNames)
            {
                if (!variables.HasLocal(unit, name))
                    continue;
                string canonical = Canonical(variables.GetLocal(unit, name).AsText());
                if (canonical != null)
                    return canonical;
            }
            return Default;
        }

        /// <summary>`me is land` / `me is air` / `me is sea` — the acting actor's own type.</summary>
        public static bool Is(EventContext context, string type)
        {
            string wanted = Canonical(type);
            if (context == null || wanted == null)
                return false;
            EventVariables variables = context.Sheet != null ? context.Sheet.Variables : null;
            return string.Equals(TypeOf(variables, context.Me), wanted,
                StringComparison.OrdinalIgnoreCase);
        }
    }
}
