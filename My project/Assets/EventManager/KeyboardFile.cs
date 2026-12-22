using System;
using System.Collections.Generic;
using System.Text;
using Game;
using Misty;

/// <summary>
/// The store for the player's own key bindings (62f, Flax <c>Runtime/KeyboardFile.cs</c>).
///
/// Flax kept a <c>keyboard.ini</c> beside the project. This engine has no writable project folder
/// in a build, so the same text lives in <c>PlayerPrefs</c> (the Misty stand-in), in the Flax
/// shape: <c>[player1]</c> sections of <c>action = key</c>. Pad buttons persist beside them in
/// <c>[player1pad]</c> sections of <c>action = button</c>, in the spellings
/// <c>PlayerInput.ButtonOf</c> reads (<c>DPadUp</c>, <c>RightStickLeft</c>, <c>A</c>), so a pad
/// rebind survives a restart the same way a key one does. Startup order is factory keys and
/// buttons (the <c>Keyboard.events</c> globals) → saved bindings → this store, so the last button
/// a player chose in game wins, and <c>rebind</c> keeps it for the next run.
///
/// Nothing here throws at the caller: a bad line is a message it returns, and a missing store is
/// simply no overrides.
/// </summary>
public static class KeyboardFile
{
    /// <summary>Where the text is kept. The same key <c>save bindings</c> always used, so a
    /// binding saved before this store existed still reads.</summary>
    public const string PrefsKey = "eventmanager.bindings";

    /// <summary>The Flax file name, kept in the messages a player reads.</summary>
    public const string FileName = "keyboard.ini";

    /// <summary>The live store: reads <c>PlayerPrefs</c> and puts every binding into the map.</summary>
    public static List<string> Load(PlayerInput input, EventVariables variables = null)
    {
        if (input == null)
            return new List<string>();
        return Parse(PlayerPrefs.GetString(PrefsKey, ""), input, variables);
    }

    /// <summary>Writes the whole map to the store. Returns "" on success.</summary>
    public static string Save(PlayerInput input)
    {
        if (input == null)
            return "";
        PlayerPrefs.SetString(PrefsKey, Format(input));
        PlayerPrefs.Save();
        return "";
    }

    /// <summary>The text <see cref="Save"/> writes: one section per player, one line an action.</summary>
    public static string Format(PlayerInput input)
    {
        if (input == null)
            return "";
        var text = new StringBuilder();
        text.AppendLine("; Player key bindings (Task 57) — written by `rebind` in game.");
        text.AppendLine("; Each line is `action = key`; clear it to use Keyboard.events again.");
        for (int player = 1; player <= PlayerInput.MaxPlayers; player++)
        {
            text.AppendLine();
            text.AppendLine("[player" + player + "]");
            foreach (InputAction entry in PlayerInput.Actions)
            {
                string key = input.KeyFor(player, entry.Name);
                if (string.IsNullOrEmpty(key))
                    continue;
                text.AppendLine(entry.Name.ToLowerInvariant() + " = " + key);
            }
            text.AppendLine();
            text.AppendLine("[player" + player + "pad]");
            foreach (InputAction entry in PlayerInput.Actions)
            {
                string button = input.ButtonFor(player, entry.Name);
                if (string.IsNullOrEmpty(button))
                    continue;
                text.AppendLine(entry.Name.ToLowerInvariant() + " = " + button);
            }
        }
        return text.ToString();
    }

    /// <summary>
    /// Reads the text into the per-player map and returns one message per line it skipped: an
    /// unknown section, an unknown action, an unknown key (outside the input scan, so it could
    /// never fire), an unknown pad button (a spelling <c>PlayerInput.ButtonOf</c> does not read,
    /// in a <c>[playerNpad]</c> section) or a malformed line.
    ///
    /// A line in the older one-line shape (<c>player 1 shoot=F</c>) is still read, so a binding
    /// saved before the sections existed is not lost.
    ///
    /// When <paramref name="variables"/> is given, each applied key is also written to its
    /// <c>PlayerN &lt;Action&gt;Key</c> global and each applied button to its
    /// <c>PlayerN &lt;Action&gt;Button</c> one, so a later <c>load bindings</c> does not put the
    /// stale saved values back.
    /// </summary>
    public static List<string> Parse(string text, PlayerInput input, EventVariables variables = null)
    {
        var warnings = new List<string>();
        if (input == null || string.IsNullOrEmpty(text))
            return warnings;
        string[] lines = text.Replace("\r", "").Split('\n');
        int player = 0;
        bool pad = false;
        for (int index = 0; index < lines.Length; index++)
        {
            string line = lines[index].Trim();
            if (line.Length == 0 || line[0] == ';' || line[0] == '#')
                continue;
            int lineNumber = index + 1;
            if (line[0] == '[')
            {
                pad = false;
                if (line[line.Length - 1] != ']' || !TryReadPlayer(line.Substring(1, line.Length - 2), out player, out pad))
                {
                    player = 0;
                    warnings.Add(FileName + ", line " + lineNumber + ": I don't know the section \u201C" + line +
                                 "\u201D \u2014 keyboard.ini has [player1], [player2], [player1pad] and [player2pad].");
                }
                continue;
            }
            if (TryReadLegacyLine(line, input, variables))
                continue;
            int equals = line.IndexOf('=');
            if (equals <= 0)
            {
                warnings.Add(FileName + ", line " + lineNumber + ": I expected `action = key`, like `shoot = F`, and skipped it.");
                continue;
            }
            if (player == 0)
            {
                warnings.Add(FileName + ", line " + lineNumber + ": \u201C" + line +
                             "\u201D comes before a [playerN] section, so I skipped it.");
                continue;
            }
            string writtenAction = line.Substring(0, equals).Trim();
            string key = line.Substring(equals + 1).Trim();
            if (key.Length == 0)
            {
                warnings.Add(FileName + ", line " + lineNumber + ": \u201C" + writtenAction +
                             "\u201D has no key after `=`, so I skipped it.");
                continue;
            }
            if (!PlayerInput.TryReadAction(writtenAction, out string action))
            {
                warnings.Add(FileName + ", line " + lineNumber + ": \u201C" + writtenAction +
                             "\u201D is not an action \u2014 the actions are " + PlayerInput.ActionNames() + ".");
                continue;
            }
            if (pad)
            {
                if (PlayerInput.ButtonOf(key) == PadButton.None)
                {
                    warnings.Add(FileName + ", line " + lineNumber + ": \u201C" + key +
                                 "\u201D is not a button the pad scan reads, so it would never fire \u2014 I skipped it.");
                    continue;
                }
                ApplyButton(input, player, action, key, variables);
                continue;
            }
            if (!IsKnownKey(key))
            {
                warnings.Add(FileName + ", line " + lineNumber + ": \u201C" + key +
                             "\u201D is not a key the input scan polls, so it would never fire \u2014 I skipped it.");
                continue;
            }
            Apply(input, player, action, key, variables);
        }
        return warnings;
    }

    /// <summary>
    /// The one-line shape an earlier save wrote: <c>player 2 move forward=W</c>. Returns false
    /// when the line is not that shape, so the sectioned reader gets it.
    /// </summary>
    private static bool TryReadLegacyLine(string line, PlayerInput input, EventVariables variables)
    {
        if (!line.StartsWith("player ", StringComparison.OrdinalIgnoreCase))
            return false;
        int equals = line.IndexOf('=');
        if (equals <= 0)
            return false;
        string target = line.Substring(0, equals).Trim().Substring("player ".Length).Trim();
        string[] parts = target.Split(' ');
        if (parts.Length < 2)
            return false;
        if (!int.TryParse(parts[0], out int player) || player < 1 || player > PlayerInput.MaxPlayers)
            return false;
        string action = target.Substring(parts[0].Length).Trim();
        string key = line.Substring(equals + 1).Trim();
        if (key.Length == 0 || !PlayerInput.TryReadAction(action, out string canonical) || !IsKnownKey(key))
            return false;
        Apply(input, player, canonical, key, variables);
        return true;
    }

    private static void Apply(PlayerInput input, int player, string action, string key, EventVariables variables)
    {
        input.SetBinding(player, action, key);
        if (variables != null)
            variables.SetGlobal(PlayerInput.SettingName(player, action), ValueBox.OfText(key.Trim()));
    }

    /// <summary>One pad row: the button goes into the map and, when variables are given, its
    /// <c>PlayerN &lt;Action&gt;Button</c> global is refreshed the same way a key row's is.</summary>
    private static void ApplyButton(PlayerInput input, int player, string action, string button, EventVariables variables)
    {
        input.SetButton(player, action, button);
        if (variables != null)
            variables.SetGlobal(PlayerInput.ButtonSettingName(player, action), ValueBox.OfText(button.Trim()));
    }

    /// <summary>
    /// Whether the input scan polls this key: a key outside the engine's key table would bind and
    /// never fire, so a typo is warned about and skipped instead. The written digit form
    /// (<c>1</c>) matches the engine's <c>D1</c>.
    /// </summary>
    public static bool IsKnownKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
            return false;
        string wanted = NormalizeKeyName(key.Trim());
        string digit = wanted.Length == 1 && wanted[0] >= '0' && wanted[0] <= '9' ? "d" + wanted : wanted;
        if (KeyNames.TryNormalize(digit, out _))
            return true;
        return KeyNames.TryNormalize(key.Trim(), out _);
    }

    private static string NormalizeKeyName(string key)
    {
        string trimmed = (key ?? "").Trim().ToLowerInvariant();
        if (trimmed.Length == 1 && char.IsDigit(trimmed[0]))
            return "d" + trimmed;
        return trimmed;
    }

    /// <summary>Reads a section header: <c>[playerN]</c> for keys, <c>[playerNpad]</c> for pad
    /// buttons (a trailing <c>pad</c>, with or without the space, marks the button section).</summary>
    private static bool TryReadPlayer(string section, out int player, out bool pad)
    {
        player = 0;
        pad = false;
        string text = section.Trim();
        bool padSection = text.EndsWith("pad", StringComparison.OrdinalIgnoreCase);
        if (padSection)
            text = text.Substring(0, text.Length - "pad".Length).Trim();
        if (text.Equals("player1", StringComparison.OrdinalIgnoreCase) ||
            text.Equals("player 1", StringComparison.OrdinalIgnoreCase))
        {
            player = 1;
            pad = padSection;
            return true;
        }
        if (text.Equals("player2", StringComparison.OrdinalIgnoreCase) ||
            text.Equals("player 2", StringComparison.OrdinalIgnoreCase))
        {
            player = 2;
            pad = padSection;
            return true;
        }
        return false;
    }
}
