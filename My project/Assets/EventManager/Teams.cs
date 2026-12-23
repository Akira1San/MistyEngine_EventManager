using System;
using System.Text;

namespace Game
{
    /// <summary>
    /// Team / faction relations (GTA2 gameplay trigger upgrade): the pure rules behind
    /// `me is allied with &lt;thing&gt;`, `me is hostile to &lt;thing&gt;`,
    /// `player &lt;n&gt; is on team "&lt;name&gt;"` and `when team "&lt;name&gt;" scores`.
    ///
    /// There is no team manager and no per-team C#. An actor's team is the local
    /// <c>my Team</c> it carries (written by <c>set my Team to "Red"</c>), and a team's score is
    /// the ordinary global <c>Team_&lt;Id&gt;_Score</c>, so a save that restores the variables
    /// restores the teams with no extra section. A team id is reduced to lowercase letters and
    /// digits, the same rule objective ids follow, so <c>Red Team</c> and <c>red-team</c> are
    /// one team.
    /// </summary>
    public static class Teams
    {
        /// <summary>The local that holds an actor's team name.</summary>
        public const string Local = "Team";

        /// <summary>The prefix and suffix of every team's score global.</summary>
        public const string ScorePrefix = "Team_";
        public const string ScoreSuffix = "_Score";

        /// <summary>
        /// A team name reduced to lowercase letters and digits, so it can be part of a variable
        /// name and two spellings of one team reach the same score. Returns "" for a name with
        /// no usable character.
        /// </summary>
        public static string Canonical(string name)
        {
            if (string.IsNullOrEmpty(name))
                return "";
            var builder = new StringBuilder(name.Length);
            foreach (char c in name.Trim())
                if (char.IsLetterOrDigit(c))
                    builder.Append(char.ToLowerInvariant(c));
            return builder.ToString();
        }

        /// <summary>True when two names read as the same team (`Red Team` / `red-team`).</summary>
        public static bool SameTeam(string a, string b)
        {
            string left = Canonical(a);
            return left.Length > 0 && string.Equals(left, Canonical(b), StringComparison.Ordinal);
        }

        /// <summary>The global that holds this team's score, or "" for a name with no usable character.</summary>
        public static string ScoreVariable(string team)
        {
            string canonical = Canonical(team);
            return canonical.Length == 0 ? "" : ScorePrefix + canonical + ScoreSuffix;
        }

        /// <summary>An actor's team (`my Team`), trimmed, or "" when it has none. The text keeps
        /// its written case; comparisons go through <see cref="SameTeam"/>.</summary>
        public static string TeamOf(EventVariables variables, object actor)
        {
            if (variables == null || actor == null || !variables.HasLocal(actor, Local))
                return "";
            return variables.GetLocal(actor, Local).AsText().Trim();
        }

        /// <summary>True when the actor has a team and it is the named team.</summary>
        public static bool IsOnTeam(EventVariables variables, object actor, string team)
        {
            return SameTeam(TeamOf(variables, actor), team);
        }

        /// <summary>Allied = both actors have a team and the teams are the same. An actor with no
        /// team is allied with nobody, not even another teamless actor.</summary>
        public static bool Allied(string teamA, string teamB)
        {
            return SameTeam(teamA, teamB);
        }

        /// <summary>Hostile = both actors have a team and the teams differ. An actor with no team
        /// is hostile to nobody.</summary>
        public static bool Hostile(string teamA, string teamB)
        {
            string a = Canonical(teamA);
            string b = Canonical(teamB);
            return a.Length > 0 && b.Length > 0 && !string.Equals(a, b, StringComparison.Ordinal);
        }

        /// <summary>The team's score global, 0 when no sheet wrote it or the name is empty.</summary>
        public static double ScoreOf(EventVariables variables, string team)
        {
            string variable = ScoreVariable(team);
            if (variables == null || variable.Length == 0 || !variables.HasGlobal(variable))
                return 0;
            return variables.GetGlobal(variable).AsNumber();
        }

        /// <summary>
        /// The edge `when team "&lt;name&gt;" scores` follows: fires when the score is higher
        /// than at the last poll. The first poll only records the baseline, so a score restored
        /// by a load does not fire; a drop only moves the baseline, and the next rise fires.
        /// </summary>
        public static bool ScoreRoseEdge(bool hadValue, double last, double now)
        {
            return hadValue && now > last;
        }
    }
}
