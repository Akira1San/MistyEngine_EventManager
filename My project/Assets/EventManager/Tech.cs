using System;

namespace Game
{
    /// <summary>
    /// Per-player tech (port of the level half of Flax <c>Runtime/Tech.cs</c>, Task 27 Part B):
    /// one global per player and upgrade, spelled <c>Player2 StimPack</c>, so an upgrade one side
    /// researched never raises the other's level.
    ///
    /// The parser reads that two-word spelling through
    /// <see cref="TryReadVariableName(string, string, out string)"/>, research raises it through
    /// <see cref="SetLevel"/>, and a sheet reads it back with a plain `Player2 StimPack` — the same
    /// global, so `is higher than 0` needs no special condition.
    /// </summary>
    public static class Tech
    {
        /// <summary>The actor variable the acting unit's player falls back to (<c>my Player</c>).</summary>
        public const string PlayerVariable = FogOfWarManager.PlayerVariable;

        /// <summary>Suffix that turns <c>PistolDamage</c> into <c>PistolDamageBonusMultiplier</c>.</summary>
        public const string MultiplierSuffix = "BonusMultiplier";

        /// <summary>A weapon field's bonus global (<c>Player2 PistolDamage</c>).</summary>
        public static string WeaponBonusName(int playerIndex, string weapon, string field)
        {
            return VariableName(playerIndex, (weapon ?? "") + (field ?? ""));
        }

        /// <summary>A weapon field's multiplier global (<c>Player2 PistolDamageBonusMultiplier</c>).</summary>
        public static string WeaponMultiplierName(int playerIndex, string weapon, string field)
        {
            return VariableName(playerIndex, (weapon ?? "") + (field ?? "") + MultiplierSuffix);
        }

        /// <summary>
        /// The player the acting unit belongs to: the fog grid first, then <c>my Player</c>, then 0
        /// — the same rule the minimap uses, so a unit's tech never depends on who is reading it.
        /// </summary>
        public static int PlayerIndexOf(EventContext context)
        {
            if (context == null || context.Me == null)
                return 0;
            if (context.Runtime != null && context.Runtime.Fog.TryGetActor(context.Me, out FogActor info))
                return info.Player < 0 ? 0 : info.Player;
            if (context.Variables != null && context.Variables.HasLocal(context.Me, PlayerVariable))
            {
                int fromVariable = (int)context.Variables.GetLocal(context.Me, PlayerVariable).AsNumber();
                return fromVariable < 0 ? 0 : fromVariable;
            }
            return 0;
        }

        /// <summary>
        /// One weapon number with a player's tech on top: <c>base × multiplier + bonus</c>, where a
        /// missing multiplier is 1 and a missing bonus is 0 — so a player with no upgrades reads
        /// exactly the base number. <paramref name="name"/> is the weapon and field without a space,
        /// like <c>PistolDamage</c>.
        /// </summary>
        public static double Scale(EventVariables variables, int playerIndex, string name, double baseValue)
        {
            double multiplier = 1;
            string multiplierName = FindGlobal(variables, VariableName(playerIndex, (name ?? "") + MultiplierSuffix));
            if (multiplierName != null)
                multiplier = variables.GetGlobal(multiplierName).AsNumber();

            double bonus = 0;
            string bonusName = FindGlobal(variables, VariableName(playerIndex, name));
            if (bonusName != null)
                bonus = variables.GetGlobal(bonusName).AsNumber();

            return baseValue * multiplier + bonus;
        }

        /// <summary>A per-player value that replaces a field outright (text and flags: `Player2 PistolBullet`).</summary>
        public static bool TryOverride(EventVariables variables, int playerIndex, string name, out ValueBox value)
        {
            value = new ValueBox();
            string actual = FindGlobal(variables, VariableName(playerIndex, name));
            if (actual == null)
                return false;
            value = ValueBox.Copy(variables.GetGlobal(actual));
            return true;
        }

        /// <summary>The global actually carrying a name, matched case-insensitively, or null.</summary>
        private static string FindGlobal(EventVariables variables, string name)
        {
            if (variables == null || string.IsNullOrEmpty(name))
                return null;
            return variables.FindGlobalName(name);
        }

        /// <summary>The word form of a player index: 0 → <c>Player1</c>, 1 → <c>Player2</c>.</summary>
        public static string PlayerPrefix(int playerIndex)
        {
            return Players.ActorName((playerIndex < 0 ? 0 : playerIndex) + 1);
        }

        /// <summary>One per-player global: <c>VariableName(1, "StimPack")</c> → <c>"Player2 StimPack"</c>.</summary>
        public static string VariableName(int playerIndex, string name)
        {
            return PlayerPrefix(playerIndex) + " " + (name ?? "");
        }

        /// <summary>
        /// <c>Player2 StimPack</c> read as a number. A level nobody wrote is 0, and a negative
        /// level (a penalty or a typo) reads as 0 — research only ever goes up.
        /// </summary>
        public static double LevelOf(EventVariables variables, int playerIndex, string upgrade)
        {
            if (variables == null || string.IsNullOrEmpty(upgrade))
                return 0;
            string name = VariableName(playerIndex, upgrade);
            if (!variables.HasGlobal(name))
                return 0;
            double level = variables.GetGlobal(name).AsNumber();
            return level < 0 ? 0 : level;
        }

        /// <summary><c>set Player2 StimPack to 1</c>: raises (or lowers) one player's level.</summary>
        public static void SetLevel(EventVariables variables, int playerIndex, string upgrade, double level)
        {
            if (variables == null || string.IsNullOrEmpty(upgrade))
                return;
            variables.SetGlobal(VariableName(playerIndex, upgrade), ValueBox.OfNumber(level < 0 ? 0 : level));
        }

        /// <summary>
        /// Reads <c>Player2 StimPack</c> as one global. The second word has to start with a capital
        /// letter, and the counters <see cref="Players"/> already owns (<c>Player1 Score</c>) are
        /// left to it.
        /// </summary>
        public static bool TryReadVariableName(string first, string second, out string name)
        {
            name = "";
            if (string.IsNullOrWhiteSpace(second))
                return false;
            if (!Players.TryReadNumber(first, out int number))
                return false;
            string trimmed = second.Trim();
            if (trimmed.Length == 0 || !char.IsUpper(trimmed[0]))
                return false;
            if (Players.TryReadVariableName(first, trimmed, out _))
                return false;
            name = VariableName(number - 1, trimmed);
            return true;
        }

        /// <summary>
        /// Reads the run-together spelling <c>Player2StimPack</c> as <c>Player2 StimPack</c>.
        /// Anything that is not a player name followed by a capitalised word is refused, so
        /// <c>Player2</c> on its own stays an actor name.
        /// </summary>
        public static bool TryReadVariableName(string single, out string name)
        {
            name = "";
            if (string.IsNullOrWhiteSpace(single))
                return false;
            string trimmed = single.Trim();
            const string prefix = "Player";
            if (!trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return false;
            int digitsEnd = prefix.Length;
            while (digitsEnd < trimmed.Length && char.IsDigit(trimmed[digitsEnd]))
                digitsEnd++;
            if (digitsEnd == prefix.Length || digitsEnd >= trimmed.Length)
                return false;
            if (!Players.TryReadNumber(trimmed.Substring(0, digitsEnd), out int number))
                return false;
            string field = trimmed.Substring(digitsEnd);
            if (!char.IsUpper(field[0]))
                return false;
            name = VariableName(number - 1, field);
            return true;
        }
    }
}
