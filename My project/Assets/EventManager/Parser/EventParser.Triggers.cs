using System;
using System.Collections.Generic;

namespace Game
{
    /// <summary>Trigger shape matching and validation: shapes built from WordRegistry plus the extra forms in BuildTriggerShapes, checked by ValidateTrigger.</summary>
    public partial class EventParser
    {
        private static readonly string[][] TriggerShapes = BuildTriggerShapes();

        private static string[][] BuildTriggerShapes()
        {
            var shapes = new List<string[]>();
            foreach (var entry in WordRegistry.All)
            {
                if (entry.Kind != "trigger")
                    continue;
                shapes.Add(SplitShape(entry.Word));
                if (entry.AltShape.Length > 0)
                    shapes.Add(SplitShape(entry.AltShape));
            }
            // `when my "<name>" is ready` is the same ready edge as the quoted form (Task 37 F5);
            // one registry row names both instead of listing the word twice.
            shapes.Add(SplitShape("when my \"<name>\" is ready"));
            // `when my cast fails "<name>"` is the caster-only form of the same refusal (Task 37
            // F7); one registry row names both.
            shapes.Add(SplitShape("when my cast fails \"<name>\""));
            // `when my skills reset` is the actor's own tree, the same edge as the bare form
            // (Task 54 Part D); one registry row names both.
            shapes.Add(SplitShape("when my skills reset"));
            // `when objective "<id>" is completed` / `... is failed` name their id in quotes, and
            // `when my objective ...` is the same edge (Task_FPS Phase 7). The shape matcher
            // spells a quoted string `<name>`, while the registry rows spell it `<id>` for the
            // reader.
            shapes.Add(SplitShape("when objective \"<name>\" is completed"));
            shapes.Add(SplitShape("when my objective \"<name>\" is completed"));
            shapes.Add(SplitShape("when objective \"<name>\" is failed"));
            shapes.Add(SplitShape("when my objective \"<name>\" is failed"));
            shapes.Add(SplitShape("when objective \"<name>\" is staged"));
            shapes.Add(SplitShape("when my objective \"<name>\" is staged"));
            // `when team "<name>" scores` (GTA2 gameplay trigger upgrade, team / faction
            // relations): the quoted team name is spelled `<name>` in the shape matcher, as
            // with the objective shapes.
            shapes.Add(SplitShape("when team \"<name>\" scores"));
            // `when <thing> is hovered` (raycast hover) and `when "<name>" is done` (a named
            // AudioSource stopping) are runtime triggers the registry does not list.
            shapes.Add(SplitShape("when <thing> is hovered"));
            shapes.Add(SplitShape("when ground is clicked"));
            shapes.Add(SplitShape("when my bag changes"));
            shapes.Add(SplitShape("when slot <n> of grid <thing> is clicked"));
            shapes.Add(SplitShape("when choice picked"));
            shapes.Add(SplitShape("when dialogue ends"));
            shapes.Add(SplitShape("when \"<name>\" is done"));
            shapes.Add(SplitShape("when level complete"));
            // `when every my Tick seconds` (64d): the interval is a value, not a number, so the
            // registry's `<n>` shape (number-only) does not cover it; `<thing>` takes the words.
            shapes.Add(SplitShape("when every <thing> seconds"));
            // `when all <thing> are gone` / `when no <thing> is left` (64c): the two spellings of
            // the one all-gone edge; one registry row carries the prose for both.
            shapes.Add(SplitShape("when all <thing> are gone"));
            shapes.Add(SplitShape("when no <thing> is left"));
            // `when me sees Player by my SightDistance` / `by Range` (task 16): a `by` reach can be
            // a variable, which is two words after `by`, so the registry's number-only `<dist>`
            // shape does not cover it. The same two spellings serve `stops seeing`, `hears` and
            // `is near`, the other distance triggers.
            shapes.Add(SplitShape("when me sees <thing> by my <thing>"));
            shapes.Add(SplitShape("when me sees <thing> by <thing>"));
            shapes.Add(SplitShape("when me stops seeing <thing> by my <thing>"));
            shapes.Add(SplitShape("when me stops seeing <thing> by <thing>"));
            shapes.Add(SplitShape("when me hears \"<name>\" by my <thing>"));
            shapes.Add(SplitShape("when me hears \"<name>\" by <thing>"));
            shapes.Add(SplitShape("when me is near <thing> by my <thing>"));
            shapes.Add(SplitShape("when me is near <thing> by <thing>"));
            // `when me leaves any <tag>` is the alias of `when me stops touching any <tag>`
            // (GTA2 gameplay trigger upgrade); one registry row carries the prose for both.
            shapes.Add(SplitShape("when me leaves any <tag>"));
            return shapes.ToArray();
        }

        private static string[] SplitShape(string template)
        {
            var parts = new List<string>();
            int index = 0;
            while (index < template.Length)
            {
                while (index < template.Length && template[index] == ' ')
                    index++;
                int start = index;
                while (index < template.Length && template[index] != ' ')
                    index++;
                if (index > start)
                    parts.Add(template.Substring(start, index - start));
            }
            return parts.ToArray();
        }

        /// <summary>True for a percentage operand like <c>60%</c> — the lexer keeps it one word token,
        /// the same shape the numeric helpers read.</summary>
        private static bool IsPercentToken(string text)
        {
            return text.Length > 1 && text.EndsWith("%", StringComparison.Ordinal) &&
                   double.TryParse(text.Substring(0, text.Length - 1),
                                   System.Globalization.NumberStyles.Float,
                                   System.Globalization.CultureInfo.InvariantCulture,
                                   out _);
        }

        private static bool TryMatchShape(string[] shape, int si, List<Token> trigger, int ti)
        {
            if (si >= shape.Length)
                return ti == trigger.Count;
            string part = shape[si];
            if (part.Contains("<"))
            {
                // `<n>%` — a percentage written as one token, like `60%` (Task 33 Part B).
                bool percent = part.EndsWith("%", StringComparison.Ordinal);
                string name = part.Replace("\"", "").Replace("<", "").Replace(">", "");
                if (percent)
                    name = name.Substring(0, name.Length - 1);
                if (name == "value")
                {
                    return ti < trigger.Count && si == shape.Length - 1;
                }
                if (percent)
                    return ti < trigger.Count && trigger[ti].Type == TokenType.Word &&
                           IsPercentToken(trigger[ti].Text) &&
                           TryMatchShape(shape, si + 1, trigger, ti + 1);
                if (name == "n" || name == "dist")
                {
                    return ti < trigger.Count && trigger[ti].Type == TokenType.Number &&
                           TryMatchShape(shape, si + 1, trigger, ti + 1);
                }
                // `<name>` is a quoted string; `<marker>` is one too (a clip's authored marker,
                // Task 33 Part B), so both match a Str token.
                if (name == "name" || name == "marker")
                {
                    return ti < trigger.Count && trigger[ti].Type == TokenType.Str &&
                           TryMatchShape(shape, si + 1, trigger, ti + 1);
                }
            for (int take = 1; ti + take - 1 < trigger.Count; take++)
            {
                var tt = trigger[ti + take - 1];
                if (tt.Type != TokenType.Word && tt.Type != TokenType.Number)
                    break;
                if (TryMatchShape(shape, si + 1, trigger, ti + take))
                    return true;
            }
            return false;
            }
            return ti < trigger.Count && trigger[ti].Type == TokenType.Word && trigger[ti].Text == part &&
                   TryMatchShape(shape, si + 1, trigger, ti + 1);
        }

        private void ValidateTrigger(Token whenToken, List<Token> trigger)
        {
            var full = new List<Token> { whenToken };
            full.AddRange(trigger);
            // Dwell triggers (GTA2 gameplay trigger upgrade, dwell): checked first, before the
            // `and` split, because a condition dwell may carry `and`/`or` inside its condition.
            if (TriggerClassifier.TryReadDwell(full, 1, full.Count,
                    out _, out string dwellError, out List<Token> dwellCondition))
            {
                if (dwellError != null)
                    throw new ParseException(dwellError, whenToken.Line);
                if (dwellCondition != null)
                    Conditions.ValidateGrouping(dwellCondition);
                return;
            }
            var basePart = full;
            int extraFrom = -1;
            for (int i = 1; i < full.Count; i++)
            {
                if (full[i].Type == TokenType.Word && full[i].Text == "and")
                {
                    if (i == full.Count - 1)
                        throw new ParseException("`and` joins conditions — it needs something after it, like `when me overlaps Enemy and other is a Player`", full[i].Line);
                    basePart = full.GetRange(0, i);
                    extraFrom = i + 1;
                    break;
                }
            }
            foreach (var shape in TriggerShapes)
            {
                if (TryMatchShape(shape, 0, basePart, 0))
                {
                    // `when message "killed <gang:text> <amount>" arrives` (GTA2 language
                    // upgrade 4): check each slot's type suffix at load, so `<gang:word>` is
                    // a load error and not a template that silently never fires.
                    if (basePart.Count >= 3 && basePart[1].Type == TokenType.Word && basePart[1].Text == "message" &&
                        basePart[2].Type == TokenType.Str)
                        MessagePattern.Validate(basePart[2].Text, basePart[2].Line);
                    // Threshold-crossing bounds (`rises above`, `falls below`, `crosses`) are
                    // parsed here too, so a malformed percent bound fails at load (GTA2
                    // gameplay trigger upgrade).
                    if (TriggerClassifier.TryReadThreshold(basePart, 1, basePart.Count,
                            out _, out _, out _, out _, out _, out string thresholdError) &&
                        thresholdError != null)
                        throw new ParseException(thresholdError, whenToken.Line);
                    // State dwell (`when state is <name> for <n> seconds`) takes a plain number
                    // of seconds (GTA2 gameplay trigger upgrade); anything else after `for`
                    // fails at load instead of becoming part of the state name.
                    if (basePart.Count >= 6 &&
                        basePart[1].Type == TokenType.Word && basePart[1].Text == "state" &&
                        basePart[2].Type == TokenType.Word && basePart[2].Text == "is" &&
                        basePart[basePart.Count - 1].Type == TokenType.Word &&
                        basePart[basePart.Count - 1].Text == "seconds")
                    {
                        int forIndex = -1;
                        for (int i = 3; i < basePart.Count - 2; i++)
                            if (basePart[i].Type == TokenType.Word && basePart[i].Text == "for")
                                forIndex = i;
                        if (forIndex >= 0 && (basePart.Count - forIndex != 3 ||
                                              basePart[forIndex + 1].Type != TokenType.Number))
                            throw new ParseException("a state dwell needs a number of seconds \u2014 like `when state is chase for 4 seconds`", whenToken.Line);
                    }
                    // Extra trigger conditions take `and`/`or`/parentheses (GTA2 language upgrade 2):
                    // validate their grouping at load, like an `if` line.
                    if (extraFrom >= 0)
                        Conditions.ValidateGrouping(full, extraFrom, full.Count);
                    return;
                }
            }
            var text = new System.Text.StringBuilder();
            for (int i = 0; i < full.Count; i++)
            {
                if (i > 0)
                    text.Append(' ');
                text.Append(full[i].Type == TokenType.Str ? "\"" + full[i].Text + "\"" : full[i].Text);
            }
            throw new ParseException($"I don't know this trigger — \u201C{text}\u201D isn't a `when` line I recognize. Triggers look like \u201Cwhen game starts\u201D or \u201Cwhen W is pressed\u201D.", whenToken.Line);
        }
    }
}
