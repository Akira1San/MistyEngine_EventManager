using System;
using Game;

/// <summary>
/// Local two-player support (port of Flax <c>Runtime/Players.cs</c>, Task 16 Part F / 13.7f) —
/// TK4's "two players, one PC", with no networking at all. A player is simply an actor named
/// <c>Player1</c> or <c>Player2</c>, and the older single <c>Player</c> still counts as one so
/// single-player sheets keep working unchanged.
///
/// Only the naming rules live here (actor names, the <c>Player1 Score</c> variable shape, the
/// "any player" words) so they are unit-testable without the engine. The live state — who joined,
/// who died, who last hit whom — is the runtime's (<c>EventRuntime.PlayerState</c>).
///
/// <b>Why the counters need this file.</b> <c>Player1 Score</c> is two words that must become one
/// global; without <see cref="TryReadVariableName"/> the parser stopped after <c>Player1</c> and the
/// rest of the line was a parse error, so a sheet could neither read nor write a score. Flax's
/// <c>PlayerWatch</c> (the per-tick score poll) is not ported: the trigger watches the runtime's own
/// counter, which <c>player &lt;n&gt; kills player &lt;m&gt;</c> updates.
/// </summary>
public static class Players
{
    public const int MaxPlayers = 2;

    /// <summary>A bare <c>player</c> means "any player" (the nearest one, in target position).</summary>
    public const string GroupWord = "player";
    public const string NearestGroup = "nearest player";
    public const string AllGroup = "all players";

    /// <summary>The per-player counters kept as globals (e.g. <c>Player1 Score</c>).</summary>
    public static readonly string[] Fields = { "Score", "Lives", "Kills" };

    public static string ActorName(int number)
    {
        return "Player" + number;
    }

    public static string VariableName(int number, string field)
    {
        return ActorName(number) + " " + field;
    }

    public static bool IsValidNumber(int number)
    {
        return number >= 1 && number <= MaxPlayers;
    }

    /// <summary>
    /// Reads a player number from an actor-name-shaped word: <c>Player1</c>,
    /// <c>player 1</c> and <c>Player2</c> all work; a bare <c>Player</c> is not a number.
    /// </summary>
    public static bool TryReadNumber(string text, out int number)
    {
        number = 0;
        if (string.IsNullOrWhiteSpace(text))
            return false;
        string word = text.Trim();
        if (!word.StartsWith("player", StringComparison.OrdinalIgnoreCase))
            return false;
        string digits = word.Substring("player".Length).Replace(" ", "");
        if (digits.Length == 0)
            return false;
        if (!int.TryParse(digits, out int parsed) || !IsValidNumber(parsed))
            return false;
        number = parsed;
        return true;
    }

    /// <summary>
    /// Reads <c>player 1</c> (two words, used by the condition and trigger sheets) or
    /// <c>Player1</c> (one word) at <paramref name="index"/>. <paramref name="used"/> says
    /// how many words the reference spent.
    /// </summary>
    public static bool TryReadReference(string[] words, int index, out int number, out int used)
    {
        number = 0;
        used = 0;
        if (words == null || index >= words.Length)
            return false;
        if (TryReadNumber(words[index], out number))
        {
            used = 1;
            return true;
        }
        if (!string.Equals(words[index], GroupWord, StringComparison.OrdinalIgnoreCase) ||
            index + 1 >= words.Length)
            return false;
        if (!TryReadNumber(GroupWord + words[index + 1], out number))
            return false;
        used = 2;
        return true;
    }

    /// <summary>True for any actor name this system treats as a player: Player, Player1, Player2.</summary>
    public static bool IsPlayerActorName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return false;
        if (TryReadNumber(name, out _))
            return true;
        return string.Equals(name.Trim(), "Player", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>True for the words that mean "whichever player is closest": <c>player</c> and <c>nearest player</c>.</summary>
    public static bool IsNearestReference(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return false;
        string trimmed = name.Trim();
        return string.Equals(trimmed, GroupWord, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(trimmed, NearestGroup, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>True for <c>all players</c> — the broadcast target of <c>send message</c>.</summary>
    public static bool IsAllReference(string name)
    {
        return !string.IsNullOrWhiteSpace(name) &&
               string.Equals(name.Trim(), AllGroup, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Reads the two-word per-player variable: <c>Player1</c> + <c>Score</c> →
    /// "Player1 Score". The second word has to be one of <see cref="Fields"/>, so an
    /// ordinary <c>set Foo Bar</c> is never swallowed.
    /// </summary>
    public static bool TryReadVariableName(string first, string second, out string name)
    {
        name = "";
        if (!TryReadNumber(first, out int number) || string.IsNullOrWhiteSpace(second))
            return false;
        foreach (string field in Fields)
        {
            if (!string.Equals(field, second.Trim(), StringComparison.OrdinalIgnoreCase))
                continue;
            name = VariableName(number, field);
            return true;
        }
        return false;
    }

    /// <summary>Reads the run-together spelling <c>Player1Score</c> as <c>Player1 Score</c>.</summary>
    public static bool TryReadVariableName(string single, out string name)
    {
        name = "";
        if (string.IsNullOrWhiteSpace(single))
            return false;
        foreach (string field in Fields)
        {
            if (single.Length <= field.Length ||
                !single.EndsWith(field, StringComparison.OrdinalIgnoreCase))
                continue;
            return TryReadVariableName(single.Substring(0, single.Length - field.Length), field, out name);
        }
        return false;
    }

    /// <summary>
    /// One counter's value from the store that holds it (<c>Player1 Score</c>), 0 when the
    /// sheet never wrote it. Read and <see cref="Write"/> are the pair the runtime uses to keep
    /// the counters the actions count and the words a sheet reads the same number.
    /// </summary>
    public static double Read(EventVariables variables, int number, string field)
    {
        if (variables == null || !IsValidNumber(number))
            return 0;
        return variables.GetGlobal(VariableName(number, field)).AsNumber();
    }

    /// <summary>Writes one counter, e.g. <c>Player1 Score</c>. The field is checked so a typo
    /// cannot invent a new per-player variable.</summary>
    public static void Write(EventVariables variables, int number, string field, double value)
    {
        if (variables == null || !IsValidNumber(number))
            return;
        foreach (string known in Fields)
        {
            if (!string.Equals(known, field, StringComparison.OrdinalIgnoreCase))
                continue;
            variables.SetGlobal(VariableName(number, known), ValueBox.OfNumber(value));
            return;
        }
    }
}
