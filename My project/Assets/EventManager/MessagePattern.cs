using System;
using System.Collections.Generic;
using System.Globalization;

namespace Game
{
    /// <summary>
    /// <c>when message "damage &lt;amount&gt;" arrives</c> — a message trigger whose quoted
    /// text carries one or more <c>&lt;slot&gt;</c> placeholders (Task 18 Part G, GTA2 language
    /// upgrade 4). A plain <c>&lt;name&gt;</c> and <c>&lt;name:number&gt;</c> capture one number;
    /// <c>&lt;name:text&gt;</c> captures one word as text, so a single message can carry a name
    /// and a number (<c>"killed &lt;gang:text&gt; &lt;amount&gt;"</c>). Literal words compare
    /// case-insensitively; a slot-less text stays an exact name match, so existing sheets that
    /// send and listen for a bare message are unchanged.
    /// </summary>
    public static class MessagePattern
    {
        /// <summary>What a <c>&lt;slot&gt;</c> captures: a number (the default) or one text word.</summary>
        public enum SlotKind
        {
            Number,
            Text,
        }

        /// <summary>True when the quoted text is a template (it has a <c>&lt;slot&gt;</c>).</summary>
        public static bool IsPattern(string text)
        {
            if (string.IsNullOrEmpty(text))
                return false;
            int open = text.IndexOf('<');
            return open >= 0 && text.IndexOf('>', open + 1) > open + 1;
        }

        /// <summary>
        /// Checks every slot's type suffix. A slot must be <c>&lt;name&gt;</c> or
        /// <c>&lt;name:number&gt;</c> (a number) or <c>&lt;name:text&gt;</c> (one word of text);
        /// anything else, like <c>&lt;name:word&gt;</c>, is a load error.
        /// </summary>
        public static void Validate(string pattern, int line)
        {
            string[] parts = Split(pattern);
            for (int i = 0; i < parts.Length; i++)
            {
                if (!IsSlotWord(parts[i]))
                    continue;
                if (TryReadSlot(parts[i], out _, out _))
                    continue;
                throw new ParseException(
                    "message slot \"" + parts[i] + "\" has no type I know — write <name> or <name:number> for a number, or <name:text> for one word of text",
                    line);
            }
        }

        /// <summary>
        /// Matches <paramref name="message"/> against <paramref name="pattern"/>. Literal words
        /// compare case-insensitively; a number slot takes one number and fails on any other
        /// word; a text slot takes one word as text. A slot with an unknown type never matches
        /// (the parser rejects it at load).
        /// </summary>
        public static bool TryMatch(string pattern, string message, out List<KeyValuePair<string, ValueBox>> captures)
        {
            captures = new List<KeyValuePair<string, ValueBox>>();
            string[] patternParts = Split(pattern);
            string[] messageParts = Split(message);
            if (patternParts.Length == 0 || patternParts.Length != messageParts.Length)
                return false;

            for (int i = 0; i < patternParts.Length; i++)
            {
                if (IsSlotWord(patternParts[i]))
                {
                    if (!TryReadSlot(patternParts[i], out string slot, out SlotKind kind))
                        return false;
                    if (kind == SlotKind.Number)
                    {
                        if (!double.TryParse(messageParts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
                            return false;
                        captures.Add(new KeyValuePair<string, ValueBox>(slot, ValueBox.OfNumber(number)));
                    }
                    else
                    {
                        captures.Add(new KeyValuePair<string, ValueBox>(slot, ValueBox.OfText(messageParts[i])));
                    }
                }
                else if (!string.Equals(patternParts[i], messageParts[i], StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>True when the word is written like a slot: <c>&lt;...&gt;</c>.</summary>
        private static bool IsSlotWord(string word)
        {
            return word.Length >= 3 && word[0] == '<' && word[word.Length - 1] == '>';
        }

        /// <summary>
        /// Reads a slot word (<c>&lt;name&gt;</c>, <c>&lt;name:number&gt;</c> or
        /// <c>&lt;name:text&gt;</c>). Returns false for a missing name or an unknown type.
        /// </summary>
        private static bool TryReadSlot(string word, out string slot, out SlotKind kind)
        {
            slot = "";
            kind = SlotKind.Number;
            if (!IsSlotWord(word))
                return false;
            string inner = word.Substring(1, word.Length - 2).Trim();
            int colon = inner.IndexOf(':');
            string name = colon < 0 ? inner : inner.Substring(0, colon).Trim();
            if (name.Length == 0)
                return false;
            if (colon >= 0)
            {
                string type = inner.Substring(colon + 1).Trim();
                if (string.Equals(type, "number", StringComparison.OrdinalIgnoreCase))
                    kind = SlotKind.Number;
                else if (string.Equals(type, "text", StringComparison.OrdinalIgnoreCase))
                    kind = SlotKind.Text;
                else
                    return false;
            }
            slot = name;
            return true;
        }

        private static string[] Split(string text)
        {
            if (string.IsNullOrEmpty(text))
                return Array.Empty<string>();
            return text.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        }
    }
}
