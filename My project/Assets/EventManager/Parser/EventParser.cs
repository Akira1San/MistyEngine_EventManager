using System;
using System.Collections.Generic;

namespace Game
{
    public class EventParser
    {
        private static readonly string[] MathOps = { "+", "-", "*", "/" };

        /// <summary>How many operators one `set` value may carry (Task 29 Part A).</summary>
        private const int MaxSetOperators = 3;

        private List<Token> tokens = new List<Token>();
        private int pos;

        public ProgramFile Parse(string source)
            => Parse(new EventLexer().Tokenize(source));

        public ProgramFile Parse(List<Token> tokenList)
        {
            tokens = tokenList;
            pos = 0;
            var file = new ProgramFile();
            while (pos < tokens.Count)
            {
                var t = tokens[pos];
                if (t.Type == TokenType.NewLine)
                {
                    pos++;
                    continue;
                }
                if (t.Type == TokenType.EndOfFile)
                    break;
                if (t.Type == TokenType.Word && (t.Text == "var" || t.Text == "const"))
                {
                    // `var <name> = <value>` / `const <name> = <value>` (round 2 §12.1):
                    // top-of-file declarations, applied when a sheet registers (see
                    // EventRuntime.ApplyDeclarations).
                    file.Declarations.Add(ParseDeclaration());
                    continue;
                }
                if (t.Type == TokenType.Word && t.Text == "==")
                {
                    // `== name ==` (round 2 §9.4): a named block `run "<name>"` jumps to.
                    ParseNamedBlock(file);
                    continue;
                }
                if (t.Type == TokenType.Word && t.Text == "when")
                {
                    file.Events.Add(ParseEvent());
                    continue;
                }
                if (t.Type == TokenType.Word && t.Text == "include")
                {
                    // `include "Controls"` leaves a placeholder here; the included file's events
                    // are spliced in at this position once every file has parsed (ProgramIncludes).
                    file.Events.Add(new EventNode { Line = t.Line, IncludeName = ParseInclude() });
                    continue;
                }
                if (t.Type == TokenType.Word && t.Text == "bind")
                {
                    // `bind` is sugar: it expands into ordinary `when <var> changes` events here.
                    file.Events.AddRange(ParseBind());
                    continue;
                }
                if (t.Type == TokenType.Indent || t.Type == TokenType.Dedent)
                    throw new ParseException("this line is indented, but nothing above it was a `when` to belong to", t.Line);
                if (t.Type == TokenType.Number)
                    throw new ParseException($"a line can't start with the number {t.Text} — lines start with a word, and events start with `when`", t.Line);
                if (t.Type == TokenType.Str)
                    throw new ParseException("a line can't start with quoted text — lines start with a word, and events start with `when`", t.Line);
                throw UnknownWord(t);
            }
            NamedBlockAudit.Validate(file);
            return file;
        }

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

        private EventNode ParseEvent()
        {
            var whenToken = tokens[pos];
            var ev = new EventNode { Line = whenToken.Line };
            pos++;
            while (pos < tokens.Count &&
                   (tokens[pos].Type == TokenType.Word || tokens[pos].Type == TokenType.Number || tokens[pos].Type == TokenType.Str))
                ev.Trigger.Add(tokens[pos++]);
            if (ev.Trigger.Count == 0)
                throw new ParseException("a `when` needs something after it — like `when game starts`", whenToken.Line);
            // `state <name>` is a trigger modifier: gates this event on the sheet's current state.
            // `when state is <name>` / `when state changes` / `when state leaves <name>` are the
            // state triggers themselves — don't extract a modifier from them.
            bool isStateIsTrigger = ev.Trigger.Count >= 2 &&
                ev.Trigger[0].Type == TokenType.Word && ev.Trigger[0].Text == "state" &&
                ev.Trigger[1].Type == TokenType.Word &&
                (ev.Trigger[1].Text == "is" || ev.Trigger[1].Text == "changes" || ev.Trigger[1].Text == "leaves");
            if (!isStateIsTrigger)
            {
                for (int i = 0; i < ev.Trigger.Count - 1; i++)
                {
                    if (ev.Trigger[i].Type == TokenType.Word && ev.Trigger[i].Text == "state" &&
                        ev.Trigger[i + 1].Type == TokenType.Word)
                    {
                        ev.RequiredState = ev.Trigger[i + 1].Text;
                        ev.Trigger.RemoveAt(i);
                        ev.Trigger.RemoveAt(i);
                        break;
                    }
                }
            }
            ValidateTrigger(whenToken, ev.Trigger);
            if (pos < tokens.Count && tokens[pos].Type == TokenType.NewLine)
                pos++;
            if (pos >= tokens.Count || tokens[pos].Type != TokenType.Indent)
            {
                int anchorLine = pos < tokens.Count ? tokens[pos].Line : whenToken.Line;
                throw new ParseException("this `when` line has nothing indented under it — an event needs at least one line (indented 2 spaces) saying what happens", anchorLine);
            }
            pos++;
            ParseBody(ev.Body);
            return ev;
        }

        /// <summary>Parses one body level (2-space indent). A deeper <see cref="TokenType.Indent"/> attaches a
        /// nested block to the preceding <c>if</c>/<c>unless</c>/<c>elif</c>/<c>otherwise</c>/<c>repeat</c>/
        /// <c>case</c> line; a <see cref="TokenType.Dedent"/> ends this level. A <c>switch</c> line is
        /// expanded in place into an <c>if</c>/<c>elif</c>/<c>otherwise</c> chain, so the runtime
        /// never sees a switch.</summary>
        private void ParseBody(List<BodyLineNode> body, bool switchBody = false)
        {
            while (true)
            {
                if (pos >= tokens.Count)
                    break;
                var t = tokens[pos];
                if (t.Type == TokenType.Dedent)
                {
                    pos++;
                    break;
                }
                if (t.Type == TokenType.EndOfFile)
                    break;
                if (t.Type == TokenType.NewLine)
                {
                    pos++;
                    continue;
                }
                if (t.Type == TokenType.Indent)
                {
                    pos++;
                    if (body.Count == 0)
                        throw new ParseException("this indented block needs an `if`/`unless`/`otherwise` line right above it", t.Line);
                    BodyLineNode parent = body[body.Count - 1];
                    if (!parent.IsCondition && !parent.IsOtherwise && !parent.IsRepeat &&
                        !parent.IsCase && !parent.IsSwitch)
                        throw new ParseException("this indented block needs an `if`/`unless`/`otherwise`/`repeat` line right above it", t.Line);
                    parent.Body = new List<BodyLineNode>();
                    if (parent.IsSwitch)
                    {
                        // The switch body holds only `case` and `otherwise` lines; it is lowered to
                        // an `if`/`elif`/`otherwise` chain and replaces the switch line in place.
                        ParseBody(parent.Body, true);
                        ExpandSwitch(body, parent);
                        continue;
                    }
                    ParseBody(parent.Body);
                    continue;
                }
                body.Add(ParseBodyLine(body, switchBody));
            }
            if (switchBody)
                return;
            for (int i = 0; i < body.Count; i++)
            {
                if (body[i].IsSwitch)
                    throw new ParseException("a `switch` needs its `case` lines indented under it", body[i].Line);
            }
        }

        private ParseException TooDeep(Token indentToken)
        {
            int look = pos + 1;
            while (look < tokens.Count && tokens[look].Type == TokenType.NewLine)
                look++;
            string message = look < tokens.Count && tokens[look].Type == TokenType.Word && tokens[look].Text == "when"
                ? "events stack one after another — a `when` never sits inside another event"
                : "this line is indented too deep — every line under a `when` starts at the same 2 spaces";
            return new ParseException(message, indentToken.Line);
        }

        /// <summary>
        /// <c>include "FPS_Controls"</c> (controller reuse): the name of another GameFiles
        /// <c>.events</c> file, without the extension. Quotes are optional, so <c>include
        /// FPS_Controls</c> and <c>include "FPS_Controls.events"</c> read the same. Nothing is
        /// indented under the line — it is a file-level directive, like `bind` standing alone.
        /// </summary>
        private string ParseInclude()
        {
            var includeToken = tokens[pos];
            pos++;
            var words = new List<Token>();
            while (pos < tokens.Count &&
                   (tokens[pos].Type == TokenType.Word || tokens[pos].Type == TokenType.Number || tokens[pos].Type == TokenType.Str))
                words.Add(tokens[pos++]);
            if (pos < tokens.Count && tokens[pos].Type == TokenType.NewLine)
                pos++;
            if (pos < tokens.Count && tokens[pos].Type == TokenType.Indent)
                throw new ParseException("`include` stands on its own line — nothing is indented under it", includeToken.Line);
            if (words.Count == 0)
                throw new ParseException("`include` needs the event file to pull in — `include \"FPS_Controls\"` names a .events file in GameFiles without the extension", includeToken.Line);
            if (words[0].Type != TokenType.Word && words[0].Type != TokenType.Str)
                throw new ParseException("`include` takes a file name — the .events file's name without the extension, like `include \"FPS_Controls\"`", includeToken.Line);
            string name = words[0].Text;
            if (name.EndsWith(".events", StringComparison.OrdinalIgnoreCase))
                name = name.Substring(0, name.Length - ".events".Length);
            if (name.Length == 0)
                throw new ParseException("`include` needs a name before `.events` — `include \"FPS_Controls\"`", includeToken.Line);
            if (words.Count > 1)
                throw new ParseException($"`include` takes one file name — \"{words[1].Text}\" comes after it, and an included file is pulled in whole", words[1].Line);
            return name;
        }

        /// <summary>`var &lt;name&gt; = &lt;value&gt;` / `const &lt;name&gt; = &lt;value&gt;` (round 2 §12.1) at the
        /// top level: the name may be several words (`var Star Count = 0`); the value is one
        /// value read with the set-line reader.</summary>
        private Declaration ParseDeclaration()
        {
            var keyword = tokens[pos];
            var line = new List<Token>();
            while (pos < tokens.Count && tokens[pos].Type != TokenType.NewLine &&
                   tokens[pos].Type != TokenType.EndOfFile)
                line.Add(tokens[pos++]);
            if (pos < tokens.Count && tokens[pos].Type == TokenType.NewLine)
                pos++;
            if (pos < tokens.Count && tokens[pos].Type == TokenType.Indent)
                throw new ParseException($"`{keyword.Text}` stands on its own line — nothing is indented under it", keyword.Line);
            int equals = -1;
            for (int i = 1; i < line.Count; i++)
            {
                if (line[i].Text == "=")
                {
                    equals = i;
                    break;
                }
            }
            if (equals < 0)
                throw new ParseException($"a `{keyword.Text}` declaration joins a name and a value with `=` — `{keyword.Text} Score = 0`", keyword.Line);
            if (equals == 1)
                throw new ParseException($"a `{keyword.Text}` declaration needs a name before the `=` — `{keyword.Text} Score = 0`", keyword.Line);
            if (equals == line.Count - 1)
                throw new ParseException($"a `{keyword.Text}` declaration needs a value after the `=` — `{keyword.Text} Score = 0`", keyword.Line);
            string name = "";
            for (int i = 1; i < equals; i++)
            {
                if (name.Length > 0)
                    name += " ";
                name += line[i].Text;
            }
            var valueTokens = line.GetRange(equals + 1, line.Count - equals - 1);
            int valueIndex = 0;
            ValueNode value = ReadValue(valueTokens, ref valueIndex, keyword.Line);
            if (valueIndex < valueTokens.Count)
                throw new ParseException($"a `{keyword.Text}` declaration takes one value — the line has more after it", valueTokens[valueIndex].Line);
            return new Declaration
            {
                Line = keyword.Line,
                IsConst = keyword.Text == "const",
                Name = name,
                Value = value,
            };
        }

        /// <summary>`== name ==` / `== name with p1 and p2 ==` plus its indented block (round 2
        /// §9.4; parameters GTA2 language upgrade 5): the label a `run "name"` line jumps to.
        /// The name is words (or one quoted string) between the two `==` markers; a bare `with`
        /// starts the parameter list. A second block with the same name (any case) is a load error.</summary>
        private void ParseNamedBlock(ProgramFile file)
        {
            var start = tokens[pos];
            var words = new List<Token>();
            while (pos < tokens.Count && tokens[pos].Type != TokenType.NewLine &&
                   tokens[pos].Type != TokenType.EndOfFile)
                words.Add(tokens[pos++]);
            if (pos < tokens.Count && tokens[pos].Type == TokenType.NewLine)
                pos++;
            if (words.Count < 3 || words[words.Count - 1].Text != "==")
                throw new ParseException("a named block opens and closes with `==` — like `== cleanup ==`", start.Line);
            int headerEnd = words.Count - 1;
            int withIndex = -1;
            for (int i = 1; i < headerEnd; i++)
            {
                if (words[i].Type == TokenType.Word && words[i].Text == "with")
                {
                    withIndex = i;
                    break;
                }
            }
            int nameEnd = withIndex < 0 ? headerEnd : withIndex;
            string name;
            if (nameEnd - 1 == 1 && words[1].Type == TokenType.Str)
            {
                name = words[1].Text;
            }
            else
            {
                name = "";
                for (int i = 1; i < nameEnd; i++)
                {
                    if (words[i].Type != TokenType.Word && words[i].Type != TokenType.Str)
                        throw new ParseException("a block name is words — like `== cleanup ==`", words[i].Line);
                    if (name.Length > 0)
                        name += " ";
                    name += words[i].Text;
                }
            }
            if (name.Length == 0)
                throw new ParseException("a named block needs a name between the `==` markers — like `== cleanup ==`", start.Line);
            if (file.NamedBlocks.ContainsKey(name))
                throw new ParseException("two blocks named \"" + name + "\" — a `run` could not tell them apart", start.Line);
            var block = new NamedBlock { Name = name };
            if (withIndex >= 0)
            {
                int i = withIndex + 1;
                if (i >= headerEnd)
                    throw new ParseException("`with` needs at least one parameter name — like `== award respect with gang and amount ==`", start.Line);
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                while (i < headerEnd)
                {
                    if (words[i].Type != TokenType.Word)
                        throw new ParseException("a block parameter is one word — like `with amount`", words[i].Line);
                    string parameter = words[i].Text;
                    if (!seen.Add(parameter))
                        throw new ParseException("the parameter \"" + parameter + "\" is named twice in this block header", words[i].Line);
                    block.Parameters.Add(parameter);
                    i++;
                    if (i < headerEnd)
                    {
                        if (words[i].Type != TokenType.Word || words[i].Text != "and")
                            throw new ParseException("block parameters are separated by `and` — like `== award respect with gang and amount ==`", words[i].Line);
                        i++;
                        if (i >= headerEnd)
                            throw new ParseException("`and` needs another parameter name after it — like `with gang and amount`", words[i - 1].Line);
                    }
                }
            }
            if (pos >= tokens.Count || tokens[pos].Type != TokenType.Indent)
            {
                int anchorLine = pos < tokens.Count ? tokens[pos].Line : start.Line;
                throw new ParseException("this `== " + name + " ==` line has nothing indented under it — a named block needs at least one line saying what happens", anchorLine);
            }
            pos++;
            var body = new List<BodyLineNode>();
            ParseBody(body);
            block.Body = body;
            file.NamedBlocks[name] = block;
        }

        /// <summary>
        /// <c>bind &lt;label&gt; to &lt;variable&gt;</c>, <c>bind progress of &lt;thing&gt; to &lt;variable&gt;</c>,
        /// plus <c>and &lt;variable&gt;</c> and <c>format "&lt;template&gt;"</c>. Returns the ordinary
        /// change events the line stands for (see <see cref="Bindings.Expand"/>).
        /// </summary>
        private List<EventNode> ParseBind()
        {
            var bindToken = tokens[pos];
            pos++;
            var words = new List<Token>();
            while (pos < tokens.Count &&
                   (tokens[pos].Type == TokenType.Word || tokens[pos].Type == TokenType.Number || tokens[pos].Type == TokenType.Str))
                words.Add(tokens[pos++]);
            if (pos < tokens.Count && tokens[pos].Type == TokenType.NewLine)
                pos++;
            if (pos < tokens.Count && tokens[pos].Type == TokenType.Indent)
                throw new ParseException("`bind` makes its own event, so nothing is indented under it — write `bind ScoreLabel to Score` on its own line", bindToken.Line);

            var spec = new BindSpec { Line = bindToken.Line };
            int index = 0;
            if (index < words.Count && words[index].Type == TokenType.Word &&
                (words[index].Text == "text" || words[index].Text == "progress"))
            {
                spec.Kind = words[index].Text == "progress" ? BindKind.Progress : BindKind.Text;
                index++;
            }
            if (index < words.Count && words[index].Type == TokenType.Word && words[index].Text == "of")
                index++;
            if (index >= words.Count || words[index].Type != TokenType.Word)
                throw new ParseException("`bind` needs a control to keep in sync, like `bind ScoreLabel to Score`", bindToken.Line);
            spec.Thing = words[index].Text;
            index++;
            if (index >= words.Count || words[index].Type != TokenType.Word || words[index].Text != "to")
                throw new ParseException("a `bind` line joins the control and a variable with `to` — `bind ScoreLabel to Score`", bindToken.Line);
            index++;
            spec.Variables.Add(ReadVariable(words, ref index, bindToken.Line, "`bind`"));
            while (index < words.Count && words[index].Type == TokenType.Word && words[index].Text == "and")
            {
                index++;
                spec.Variables.Add(ReadVariable(words, ref index, bindToken.Line, "`bind`"));
            }
            if (index < words.Count)
            {
                if (words[index].Type != TokenType.Word || words[index].Text != "format")
                    throw new ParseException("after the variable, `bind` only takes `and <variable>` or `format \"<template>\"`", words[index].Line);
                index++;
                if (index >= words.Count || words[index].Type != TokenType.Str)
                    throw new ParseException("`format` needs the template in quotes, like `bind HealthLabel to Health format \"Health: {0}\"`", bindToken.Line);
                if (spec.Kind == BindKind.Progress)
                    throw new ParseException("a progress bar can't use `format` — it takes a number from one variable", words[index].Line);
                spec.HasTemplate = true;
                spec.Template = words[index].Text;
                index++;
                CheckEndOfLine(words, index, bindToken.Line, "bind <label> to <variable> format \"<template>\"");
                CheckTemplateArguments(spec, bindToken.Line);
            }
            else if (spec.Variables.Count > 1)
            {
                throw new ParseException("binding several variables needs a `format` template — like `bind HealthLabel to Health and MaxHealth format \"Health: {0}/{1}\"`", bindToken.Line);
            }
            return Bindings.Expand(spec);
        }

        /// <summary>Every <c>{n}</c> placeholder needs a variable to fill it.</summary>
        private static void CheckTemplateArguments(BindSpec spec, int line)
        {
            for (int i = 0; i < spec.Template.Length; i++)
            {
                if (spec.Template[i] != '{')
                    continue;
                int end = spec.Template.IndexOf('}', i + 1);
                if (end < 0)
                    break;
                string inner = spec.Template.Substring(i + 1, end - i - 1);
                if (!int.TryParse(inner, out int argIndex))
                {
                    i = end;
                    continue;
                }
                if (argIndex < 0 || argIndex >= spec.Variables.Count)
                    throw new ParseException(
                        $"the template placeholder {{{inner}}} has no variable — this `bind` has {spec.Variables.Count} variable{(spec.Variables.Count == 1 ? "" : "s")} (they fill {{0}}, {{1}}, ... in order)",
                        line);
                i = end;
            }
        }

        private BodyLineNode ParseBodyLine()
        {
            var line = new BodyLineNode { Line = tokens[pos].Line };
            while (pos < tokens.Count &&
                   (tokens[pos].Type == TokenType.Word || tokens[pos].Type == TokenType.Number || tokens[pos].Type == TokenType.Str))
                line.Words.Add(tokens[pos++]);
            Classify(line);
            if (line.IsCondition)
                Conditions.ValidateGrouping(line.Words);
            if (pos < tokens.Count && tokens[pos].Type == TokenType.NewLine)
                pos++;
            return line;
        }

        private BodyLineNode ParseBodyLine(List<BodyLineNode> body, bool switchBody = false)
        {
            var line = ParseBodyLine();
            if (switchBody)
            {
                // Inside a `switch` only `case` and `otherwise` sit at this level; everything else
                // belongs inside a case's own indented block.
                if (line.IsOtherwise)
                {
                    ValidateSwitchOtherwise(body, line);
                    return line;
                }
                if (!line.IsCase)
                    throw new ParseException("a `switch` holds only `case <label>` lines and an optional `otherwise` — indent this line under a `case`", line.Line);
                for (int i = body.Count - 1; i >= 0; i--)
                {
                    if (body[i].IsOtherwise)
                        throw new ParseException("`otherwise` goes last in a `switch` — move this `case` above it", line.Line);
                }
                return line;
            }
            if (line.IsCase)
                throw new ParseException("`case` only sits inside a `switch` block — like `switch RadioStation` with `case \"K-JAH\"` indented under it", line.Line);
            if (line.IsElif)
                ValidateElif(body, line);
            if (line.IsOtherwise)
                ValidateOtherwise(body, line);
            return line;
        }

        /// <summary><c>elif</c> continues the <c>if</c>/<c>elif</c> chain right above it at the same
        /// indent: it cannot open a body, follow a statement, or come after <c>otherwise</c>.</summary>
        private static void ValidateElif(List<BodyLineNode> body, BodyLineNode line)
        {
            if (body.Count == 0)
                throw new ParseException("put an `if` line right above `elif` — `elif` continues the same chain", line.Line);
            BodyLineNode previous = body[body.Count - 1];
            bool continuesChain = previous.IsCondition && previous.Words.Count > 0 &&
                                  (previous.Words[0].Text == "if" || previous.IsElif);
            if (!continuesChain)
                throw new ParseException("put an `if` or `elif` line right above `elif` — `elif` continues the same chain", line.Line);
        }

        /// <summary>Inside a <c>switch</c>: one optional <c>otherwise</c>, and it comes after at least
        /// one <c>case</c> line.</summary>
        private static void ValidateSwitchOtherwise(List<BodyLineNode> body, BodyLineNode line)
        {
            bool sawCase = false;
            for (int i = body.Count - 1; i >= 0; i--)
            {
                if (body[i].IsOtherwise)
                    throw new ParseException("a `switch` takes one `otherwise` at the end", line.Line);
                if (body[i].IsCase)
                    sawCase = true;
            }
            if (!sawCase)
                throw new ParseException("put at least one `case` line in the `switch` before `otherwise`", line.Line);
        }

        /// <summary>
        /// Lowers a parsed <c>switch</c> (its <see cref="BodyLineNode.Body"/> already holds the
        /// <c>case</c> and <c>otherwise</c> lines) to the <c>if</c> / <c>elif</c> / <c>otherwise</c>
        /// chain the runtime already runs, replacing the switch line in its parent body. Each
        /// <c>case &lt;label&gt;</c> becomes <c>if &lt;value&gt; is &lt;label&gt;</c> (first case) or
        /// <c>elif &lt;value&gt; is &lt;label&gt;</c> (the rest) with the case's own body. Empty stacked
        /// labels share the next non-empty case's body, so <c>case 1</c> / <c>case 2</c> /
        /// <c>case 3</c> above one block runs that block for any of the three. Labels compare like
        /// <c>is</c>; <c>otherwise</c> stays <c>otherwise</c> and runs only when no case matched.
        /// </summary>
        private static void ExpandSwitch(List<BodyLineNode> body, BodyLineNode switchLine)
        {
            int index = body.Count - 1;
            body.RemoveAt(index);
            List<Token> valueTokens = switchLine.Words.GetRange(1, switchLine.Words.Count - 1);
            var chain = new List<BodyLineNode>();
            var pendingLabels = new List<BodyLineNode>();
            foreach (BodyLineNode child in switchLine.Body)
            {
                if (child.IsOtherwise)
                {
                    pendingLabels.Clear();
                    chain.Add(new BodyLineNode
                    {
                        Line = child.Line,
                        Words = child.Words,
                        IsOtherwise = true,
                        Body = child.Body,
                    });
                    continue;
                }
                if (!child.IsCase)
                    continue;
                if (child.Body == null || child.Body.Count == 0)
                {
                    pendingLabels.Add(child);
                    continue;
                }
                var labels = new List<BodyLineNode>(pendingLabels) { child };
                pendingLabels.Clear();
                foreach (BodyLineNode label in labels)
                {
                    var condition = new BodyLineNode
                    {
                        Line = label.Line,
                        IsCondition = true,
                        IsElif = chain.Count > 0,
                        Body = child.Body,
                    };
                    condition.Words.Add(new Token
                    {
                        Type = TokenType.Word,
                        Text = chain.Count > 0 ? "elif" : "if",
                        Line = label.Line,
                    });
                    condition.Words.AddRange(valueTokens);
                    condition.Words.Add(new Token { Type = TokenType.Word, Text = "is", Line = label.Line });
                    condition.Words.AddRange(label.Words.GetRange(1, label.Words.Count - 1));
                    chain.Add(condition);
                }
            }
            if (pendingLabels.Count > 0)
                throw new ParseException("the last `case` in a `switch` needs at least one line indented under it", pendingLabels[0].Line);
            bool anyCase = false;
            for (int i = 0; i < chain.Count; i++)
                if (chain[i].IsCondition)
                    anyCase = true;
            if (!anyCase)
                throw new ParseException("`switch` needs at least one `case <label>` with a block indented under it", switchLine.Line);
            body.InsertRange(index, chain);
        }

        /// <summary><c>otherwise</c> pairs with the nearest condition line above it, and each
        /// condition gets at most one <c>otherwise</c>.</summary>
        private static void ValidateOtherwise(List<BodyLineNode> body, BodyLineNode line)
        {
            int lastCondition = -1;
            bool alreadyPaired = false;
            for (int i = body.Count - 1; i >= 0; i--)
            {
                if (body[i].IsCondition)
                {
                    lastCondition = i;
                    break;
                }
                if (body[i].IsOtherwise)
                    alreadyPaired = true;
            }
            if (lastCondition < 0 || alreadyPaired)
                throw new ParseException("put an `if`/`unless` line right above `otherwise`", line.Line);
        }

        /// <summary>The three loop shapes (Task 65.2): `repeat &lt;n&gt; [times]`, `repeat for each
        /// &lt;thing&gt;`, `repeat while &lt;condition&gt;`. Light shape check here; the runtime
        /// (`EventRuntime.ParseRepeat`) reads the operands.</summary>
        private static void ValidateRepeat(BodyLineNode line)
        {
            var words = line.Words;
            if (words.Count < 2)
                throw new ParseException("`repeat` needs a count, `for each <thing>`, or `while <condition>` after it — like `repeat 3 times`", line.Line);
            if (words[1].Text == "for")
            {
                if (words.Count < 4 || words[2].Text != "each")
                    throw new ParseException("`repeat for each` names the actors to loop over — like `repeat for each Enemy`", line.Line);
                // `repeat for each key in <table>` (GTA2 language upgrade 1 follow-up): walks a
                // keyed table's keys; the table name is read with the same rules as other tables.
                if (words.Count >= 5 && words[3].Text == "key" && words[4].Text == "in")
                {
                    int tableIndex = 5;
                    if (tableIndex >= words.Count)
                        throw new ParseException("`repeat for each key in` needs a table after `in` — like `repeat for each key in Respect`", line.Line);
                    if (!TableValues.TryReadTableRef(words, ref tableIndex, words.Count,
                            out _, out string tableError))
                        throw new ParseException(tableError ?? "`repeat for each key in` needs a table after `in` — like `repeat for each key in Respect`", line.Line);
                    if (tableIndex < words.Count)
                        throw new ParseException("`repeat for each key in` takes one table name — nothing comes after it", words[tableIndex].Line);
                    return;
                }
                return;
            }
            if (words[1].Text == "while")
            {
                if (words.Count < 3)
                    throw new ParseException("`repeat while` needs a condition after it — like `repeat while my Health is higher than 0`", line.Line);
                Conditions.ValidateGrouping(words, 2, words.Count);
                return;
            }
            int last = words.Count - 1;
            if (last >= 2 && words[last].Text == "times")
                last--;
            if (last < 1)
                throw new ParseException("`repeat` needs a count — like `repeat 3 times` or `repeat my Count times`", line.Line);
        }

        private void Classify(BodyLineNode line)
        {
            var first = line.Words[0];
            if (first.Type != TokenType.Word)
            {
                string kind = first.Type == TokenType.Number ? "a number" : "quoted text";
                throw new ParseException($"a line can't start with {kind} — lines start with a word", first.Line);
            }
            if (first.Text == "when")
                throw new ParseException("events stack one after another — a `when` never sits inside another event", first.Line);
            if (first.Text == "bind" && !(line.Words.Count > 1 && line.Words[1].Type == TokenType.Word && line.Words[1].Text == "player"))
                throw new ParseException("`bind` makes its own event, so it sits on its own line — like `bind ScoreLabel to Score` — not indented under a `when`", first.Line);
            if (first.Text == "if")
            {
                line.IsCondition = true;
                return;
            }
            // `elif <condition>` (GTA2 language upgrade 3): continues the `if`/`elif` chain above it.
            // Marked as a condition line too, so it owns an indented block like `if`; `IsElif` tells
            // the runtime it must stay shut once an earlier branch of the chain has run.
            if (first.Text == "elif")
            {
                if (line.Words.Count < 2)
                    throw new ParseException("`elif` needs a condition after it — like `elif WantedLevel is higher than 3`", first.Line);
                line.IsCondition = true;
                line.IsElif = true;
                return;
            }
            // `switch <value>` / `case <label>` (GTA2 language upgrade 3): the parser lowers the
            // whole switch to an `if`/`elif`/`otherwise` chain, so both are parser-only markers.
            if (first.Text == "switch")
            {
                if (line.Words.Count < 2)
                    throw new ParseException("`switch` needs a value after it — like `switch RadioStation`", first.Line);
                line.IsSwitch = true;
                return;
            }
            if (first.Text == "case")
            {
                if (line.Words.Count < 2)
                    throw new ParseException("`case` needs a label — like `case 0` or `case \"K-JAH\"`", first.Line);
                line.IsCase = true;
                return;
            }
            if (first.Text == "otherwise" || first.Text == "else")
            {
                if (line.Words.Count > 1)
                    throw new ParseException("`otherwise` stands alone on its line — it opens the block that runs when the condition above it is false", first.Line);
                line.IsOtherwise = true;
                return;
            }
            if (first.Text == "repeat")
            {
                ValidateRepeat(line);
                line.IsRepeat = true;
                return;
            }
            if (first.Text == "unless")
            {
                line.IsCondition = true;
                return;
            }
            // `all players dead` (Task 16 Part F) is a condition with no condition mark in it,
            // so name its shape here rather than adding `all` to the mark list.
            if (first.Text == "all" && line.Words.Count >= 2 && line.Words[1].Type == TokenType.Word &&
                line.Words[1].Text == "players")
            {
                line.IsCondition = true;
                return;
            }
            // `me can attack air` / `me can attack other` is a condition with no condition mark in
            // it (13.7f): `can` is not a mark anywhere else, so name the shape here instead of
            // letting the line fall through to the action words.
            if (first.Text == "me" && line.Words.Count >= 4 &&
                line.Words[1].Type == TokenType.Word && line.Words[1].Text == "can" &&
                line.Words[2].Type == TokenType.Word && line.Words[2].Text == "attack")
            {
                line.IsCondition = true;
                return;
            }
            // Weapon words (Task 16 Part C). `reload` is an action, and `weapon <name>` sets the
            // current weapon — while `weapon is Pistol` is the condition of the same shape, so
            // the check happens here, before the action-verb branch below.
            if (first.Text == "reload")
            {
                var reloadNode = new ReloadNode { Line = line.Line };
                int reloadIndex = 1;
                if (reloadIndex < line.Words.Count)
                {
                    if (!TryReadWeaponName(line.Words, ref reloadIndex, out string reloadWeapon, out string reloadVariable))
                        throw new ParseException("`reload` stands alone, or names a weapon like `reload Shotgun`", first.Line);
                    reloadNode.Weapon = reloadWeapon;
                    reloadNode.WeaponVariable = reloadVariable;
                }
                CheckEndOfLine(line.Words, reloadIndex, line.Line, "reload");
                line.Statement = reloadNode;
                return;
            }
            if (first.Text == "weapon")
            {
                if (line.Words.Count >= 2 && line.Words[1].Type == TokenType.Word && line.Words[1].Text == "is")
                {
                    line.IsCondition = true;
                    return;
                }
                if (line.Words.Count < 2)
                    throw new ParseException("`weapon` needs a name, like `weapon \"Shotgun\"` — or use `weapon is Shotgun` as a condition", first.Line);
                var weaponNode = new SetWeaponNode { Line = line.Line };
                int weaponIndex = 1;
                weaponNode.Value = ReadValue(line.Words, ref weaponIndex, line.Line);
                CheckEndOfLine(line.Words, weaponIndex, line.Line, "weapon \"Shotgun\"");
                line.Statement = weaponNode;
                return;
            }
            // Action verbs take priority over condition marks, so `print W is held`
            // isn't misclassified as a condition just because `is` is a condition mark.
            // Cursor words (Task 48 Part E): `set cursor "Attack"`, `set cursor to default`,
            // `push cursor "Attack"` / `pop cursor`, `hide cursor` / `show cursor`. They are
            // checked before the word table because `pop` is not an action word anywhere else -
            // and before the generic `set` / `push` / `hide` forms, so "cursor" is never read as
            // a variable name or as an actor to hide.
            if (line.Words.Count >= 2 && line.Words[1].Type == TokenType.Word &&
                line.Words[1].Text == "cursor")
            {
                CursorNode cursor = ParseCursor(line);
                if (cursor != null)
                {
                    line.Statement = cursor;
                    return;
                }
            }
            // `clear dialogue` — dismiss the whole open dialogue in one word (Task 35 Part D).
            // Checked before the action-word table so `dialogue` is never read as a thing.
            if (first.Text == "clear" && line.Words.Count >= 2 &&
                line.Words[1].Type == TokenType.Word && line.Words[1].Text == "dialogue")
            {
                CheckEndOfLine(line.Words, 2, line.Line, "clear dialogue");
                line.Statement = new ClearDialogueNode { Line = line.Line };
                return;
            }
            // `clear list <thing>` — empty a runtime list (Task 34 Part A). Checked before the
            // action-word table so `list` is never read as a thing.
            // `run "<name>"` (round 2 §9.4) — jump to a named block in this sheet; checked
            // before the action-word table so `run` is never read as an action verb.
            if (first.Text == "run")
            {
                if (!RunValues.TryParseCall(line.Words, 0, line.Words.Count, out string runName,
                        out List<ValueNode> runArgs, out string runError))
                    throw new ParseException(runError ?? "`run` needs a block name — `run \"cleanup\"`", first.Line);
                line.Statement = new RunBlockNode { Line = line.Line, Name = runName, Args = runArgs };
                return;
            }
            // `return <value>` (GTA2 language upgrade 5): ends a named block and gives the value
            // to a value-form `run`. Only valid inside a named block; NamedBlockAudit checks that.
            if (first.Text == "return")
            {
                if (line.Words.Count < 2)
                    throw new ParseException("`return` needs a value — like `return 500 * my Multiplier`", first.Line);
                var returnNode = new ReturnNode { Line = line.Line };
                int returnIndex = 1;
                returnNode.Value = ReadExpressionValue(line.Words, ref returnIndex, line.Line);
                CheckEndOfLine(line.Words, returnIndex, line.Line, "return <value>");
                line.Statement = returnNode;
                return;
            }
            if (first.Text == "clear" && line.Words.Count >= 2 &&
                line.Words[1].Type == TokenType.Word && line.Words[1].Text == "list")
            {
                if (line.Words.Count != 3 || line.Words[2].Type != TokenType.Word)
                    throw new ParseException("`clear list` names the list — `clear list QuestList`", line.Line);
                CheckEndOfLine(line.Words, 3, line.Line, "clear list QuestList");
                line.Statement = new ClearListNode { Line = line.Line, Thing = line.Words[2].Text };
                return;
            }
            // `clear grid <thing>` — empty a runtime grid (Task 34 Part B).
            if (first.Text == "clear" && line.Words.Count >= 2 &&
                line.Words[1].Type == TokenType.Word && line.Words[1].Text == "grid")
            {
                if (line.Words.Count != 3 || line.Words[2].Type != TokenType.Word)
                    throw new ParseException("`clear grid` names the grid — `clear grid BagGrid`", line.Line);
                CheckEndOfLine(line.Words, 3, line.Line, "clear grid BagGrid");
                line.Statement = new ClearGridNode { Line = line.Line, Thing = line.Words[2].Text };
                return;
            }
            // `clear <table>` / `clear my <table>` — empty a keyed table (GTA2 language upgrade 1).
            // `clear orders` and other lowercase words stay action words, so only a capitalised
            // global table or a `my`/`global` form is read here.
            if (first.Text == "clear")
            {
                StatementNode clearTable = TryParseClearTable(line);
                if (clearTable != null)
                {
                    line.Statement = clearTable;
                    return;
                }
            }
            // `fill list <thing> from my bag` — the one fill word (Task 34 Part A): the runtime
            // turns the bag's stacks into rows, so a bag window needs no line per item.
            if (first.Text == "fill" && line.Words.Count >= 2 &&
                line.Words[1].Type == TokenType.Word && line.Words[1].Text == "list")
            {
                line.Statement = ParseFillList(line);
                return;
            }
            // `hold inventory slot <n>` / `move held item to slot <n>` — click-then-click moves
            // (Task_FPS Phase 6 Part C). Checked before the action-word table because `hold` and
            // `move` are already movement words.
            if (first.Text == "hold" && line.Words.Count >= 2 &&
                line.Words[1].Type == TokenType.Word && line.Words[1].Text == "inventory")
            {
                line.Statement = ParseHoldInventory(line);
                return;
            }
            if (first.Text == "move" && line.Words.Count >= 2 &&
                line.Words[1].Type == TokenType.Word && line.Words[1].Text == "held")
            {
                line.Statement = ParseMoveHeldItem(line);
                return;
            }
            // `buy <thing> [for <n> credits]` / `sell …` — the vendor pair (Task_FPS Phase 6 Part
            // D). Checked before the action-word table so the verb is never read as a thing.
            if (first.Text == "buy" || first.Text == "sell")
            {
                line.Statement = ParseTrade(line, first.Text == "buy");
                return;
            }
            // `combine <thing> with <thing> [into <thing>]` — crafting (Task_FPS Phase 6 Part E).
            // The recipe itself comes from `RecipeData.events` at run time, so this branch only
            // records the pair and the result the author expected.
            if (first.Text == "combine")
            {
                line.Statement = ParseCombine(line);
                return;
            }
            // `fill grid <thing> from my bag` — the same one fill word for a grid (Task 34 Part B).
            if (first.Text == "fill" && line.Words.Count >= 2 &&
                line.Words[1].Type == TokenType.Word && line.Words[1].Text == "grid")
            {
                line.Statement = ParseFillGrid(line);
                return;
            }
            // `talk to "<name>"` — runs a `.dialog` conversation on this sheet (Task 50 Part B).
            // Checked before the action-word table so `talk` is never read as a thing.
            if (first.Text == "talk" && line.Words.Count >= 2 &&
                line.Words[1].Type == TokenType.Word && line.Words[1].Text == "to")
            {
                if (line.Words.Count < 3)
                    throw new ParseException("`talk to` needs the conversation's name — like `talk to \"Innkeeper\"` (a `.dialog` file in GameFiles, without the extension)", line.Line);
                var talk = new TalkNode { Line = line.Line };
                int talkIndex = 2;
                talk.Value = ReadValue(line.Words, ref talkIndex, line.Line);
                CheckEndOfLine(line.Words, talkIndex, line.Line, "talk to \"<name>\"");
                line.Statement = talk;
                return;
            }
            // `show choice "…"` — numbered dialogue choices (Task 35 Part C). Checked before the
            // action-word table so `choice` is never read as an actor to show.
            if (first.Text == "show" && line.Words.Count >= 2 &&
                line.Words[1].Type == TokenType.Word && line.Words[1].Text == "choice")
            {
                line.Statement = ParseShowChoice(line);
                return;
            }
            // `type text "…" into <thing> speed <n>` — the typewriter (Task 35 Part A). Checked
            // before the action-word table so its own statement carries the timing.
            if (first.Text == "type" && line.Words.Count >= 2 &&
                line.Words[1].Type == TokenType.Word && line.Words[1].Text == "text")
            {
                line.Statement = ParseTypeText(line);
                return;
            }
            // `expect <condition>` — Task 51 Part A. Any condition the language accepts; the words
            // are kept and read through Conditions.Parse when the case runs.
            if (first.Text == "expect")
            {
                var expect = new ExpectNode { Line = line.Line };
                for (int i = 1; i < line.Words.Count; i++)
                    expect.Words.Add(line.Words[i]);
                if (expect.Words.Count == 0)
                    throw new ParseException("`expect` needs a condition — like `expect my Health is 3`", line.Line);
                Conditions.ValidateGrouping(expect.Words);
                var parts = new List<string>();
                foreach (Token word in expect.Words)
                    parts.Add(word.Text);
                expect.Text = string.Join(" ", parts);
                line.Statement = expect;
                return;
            }
            // `pass` — Task 51 Part A. Closes the currently running self-test case as passed;
            // `pass` outside a case is a friendly runtime error, not a parse error.
            if (first.Text == "pass")
            {
                CheckEndOfLine(line.Words, 1, line.Line, "pass");
                line.Statement = new PassNode { Line = line.Line };
                return;
            }
            // Task 51 Part B: `test "<label>"` names the current self-test case; a no-op at
            // runtime, the label is captured at load by EventRuntime.ReadyTree.
            if (first.Text == "test")
            {
                if (line.Words.Count != 2 || line.Words[1].Type != TokenType.Str)
                    throw new ParseException("`test` needs a quoted label — like `test \"player can jump\"`", line.Line);
                CheckEndOfLine(line.Words, 2, line.Line, "test \"<label>\"");
                line.Statement = new TestNode { Line = line.Line, Label = line.Words[1].Text };
                return;
            }
            // Task 51 Part B: `self test timeout <n> seconds` sets the self-test deadline.
            if (first.Text == "self")
            {
                if (line.Words.Count < 2 || line.Words[1].Type != TokenType.Word || line.Words[1].Text != "test")
                    throw UnknownWord(first);
                if (line.Words.Count != 5 || line.Words[2].Text != "timeout" || line.Words[3].Type != TokenType.Number ||
                    line.Words[4].Text != "seconds")
                    throw new ParseException("`self test timeout` reads `self test timeout <n> seconds` — like `self test timeout 2 seconds`", line.Line);
                CheckEndOfLine(line.Words, 5, line.Line, "self test timeout <n> seconds");
                line.Statement = new TimeoutNode { Line = line.Line, Seconds = line.Words[3].Number };
                return;
            }
            // `delete save "slot"` (Task 30 Part E): `delete` is not an action word anywhere
            // else, so the disk word is checked here and then handed to ActionWords like every
            // other ordinary action line.
            if (first.Text == "delete" && line.Words.Count >= 2 &&
                line.Words[1].Type == TokenType.Word && line.Words[1].Text == "save")
            {
                var deleteRaw = new RawActionNode { Line = line.Line };
                deleteRaw.Words.AddRange(line.Words);
                line.Statement = deleteRaw;
                return;
            }
            // `complete objective "<id>"` / `fail objective "<id>"` (Task_FPS Phase 7): neither
            // verb is an action word anywhere else, so they are read here and become their own
            // statement rather than a raw action a later system might try to interpret.
            if ((first.Text == "complete" || first.Text == "fail") && line.Words.Count >= 2 &&
                line.Words[1].Type == TokenType.Word && line.Words[1].Text == "objective")
            {
                if (line.Words.Count != 3 || line.Words[2].Type != TokenType.Str)
                    throw new ParseException($"`{first.Text} objective` names the objective in quotes — `{first.Text} objective \"reach_lab\"`", line.Line);
                line.Statement = new ObjectiveNode
                {
                    Line = line.Line,
                    Id = line.Words[2].Text,
                    Failed = first.Text == "fail",
                };
                return;
            }
            if (Array.IndexOf(WordRegistry.ActionWords, first.Text) >= 0)
            {
            if (first.Text == "set")
            {
                if (line.Words.Count >= 2 && line.Words[1].Type == TokenType.Word && line.Words[1].Text == "state")
                {
                    line.Statement = ParseSetState(line);
                    return;
                }
                line.Statement = ParseSet(line);
                return;
            }
            if (first.Text == "add")
            {
                line.Statement = ParseAdd(line);
                return;
            }
            if (first.Text == "deduct")
            {
                line.Statement = ParseDeduct(line);
                return;
            }
            if (first.Text == "increase")
            {
                line.Statement = ParseIncrease(line);
                return;
            }
            if (first.Text == "remove")
            {
                line.Statement = ParseRemove(line);
                return;
            }
            if (first.Text == "equip")
            {
                line.Statement = ParseEquip(line);
                return;
            }
            if (first.Text == "drop")
            {
                line.Statement = ParseDrop(line);
                return;
            }
            if (first.Text == "play")
            {
                if (line.Words.Count >= 4 && line.Words[1].Text == "step" && line.Words[2].Text == "sound" && line.Words[3].Type == TokenType.Str)
                {
                    line.Statement = new PlayStepSoundNode { Line = line.Line, Material = line.Words[3].Text };
                    return;
                }
            }
                var action = new RawActionNode { Line = line.Line };
                action.Words.AddRange(line.Words);
                line.Statement = action;
                return;
            }
            bool hasConditionMark = false;
            foreach (var w in line.Words)
            {
                if (w.Type == TokenType.Word && Array.IndexOf(WordRegistry.ConditionMarks, w.Text) >= 0)
                {
                    hasConditionMark = true;
                    break;
                }
            }
            if (hasConditionMark)
            {
                line.IsCondition = true;
                return;
            }
            if (first.Text == "use")
            {
                var useRaw = new RawActionNode { Line = line.Line };
                useRaw.Words.AddRange(line.Words);
                line.Statement = useRaw;
                return;
            }
            throw UnknownWord(first);
        }

        private void CheckEndOfLine(List<Token> words, int index, int flagLine, string shape)
        {
            if (index >= words.Count)
                return;
            var left = words[index];
            throw new ParseException($"I can't read the rest of this line — it should look like `{shape}`, but {DescribeWord(left)} comes after the value", left.Line);
        }

        /// <summary>Reads one value plus an optional arithmetic tail (`500 * my multiplier`), the
        /// shape `return <value>` accepts (GTA2 language upgrade 5).</summary>
        private ValueNode ReadExpressionValue(List<Token> words, ref int index, int flagLine)
        {
            ValueNode first = ReadValue(words, ref index, flagLine);
            var ops = new List<char>();
            var values = new List<ValueNode>();
            while (index < words.Count && words[index].Type == TokenType.Word &&
                   words[index].Text.Length == 1 && Array.IndexOf(MathOps, words[index].Text) >= 0)
            {
                if (ops.Count >= MaxSetOperators)
                    throw new ParseException($"this line does more than {MaxSetOperators} calculations — split it in two: work out the first part on a line above, like `set result to {Values.Describe(first)} {ops[0]} {Values.Describe(values[0])}`, then return the variable", words[index].Line);
                ops.Add(words[index].Text[0]);
                index++;
                values.Add(ReadValue(words, ref index, flagLine));
            }
            if (ops.Count == 0)
                return first;
            if (ops.Count == 1)
                return new MathValue { Line = flagLine, Left = first, Op = ops[0], Right = values[0] };
            var expression = new ExpressionValue { Line = flagLine };
            expression.Parts.Add(first);
            expression.Parts.AddRange(values);
            expression.Ops.AddRange(ops);
            return expression;
        }

        private ValueNode ReadValue(List<Token> words, ref int index, int flagLine)
        {
            if (index >= words.Count)
                throw new ParseException("the value is missing — this line ends where a number, quoted text, or a variable was expected", flagLine);
            SplitValuePunctuation(words, index);
            var t = words[index];
            if (t.Type == TokenType.Number)
            {
                index++;
                return new NumberValue { Line = t.Line, Value = t.Number };
            }
            if (t.Type == TokenType.Str)
            {
                index++;
                return new TextValue { Line = t.Line, Text = t.Text };
            }
            if (t.Type == TokenType.Word && (t.Text == "true" || t.Text == "false"))
            {
                index++;
                return new BooleanValue { Line = t.Line, Value = t.Text == "true" };
            }
            if (t.Type == TokenType.Word)
            {
                // `get variable named <name>` / `variable named <name>` / `my variable named <name>`
                // (GTA2 language upgrade 8): read a variable whose name comes from text.
                int namedIndex = index;
                if (DynamicNames.TryReadPrefix(words, ref namedIndex, words.Count, out string namedOwner))
                {
                    if (namedIndex >= words.Count)
                        throw new ParseException("`variable named` needs a name after it \u2014 like `get variable named my StatName`", flagLine);
                    index = namedIndex;
                    ValueNode namedValue = ReadValue(words, ref index, flagLine);
                    return new VariableNamedValue { Line = t.Line, Owner = namedOwner, Name = namedValue };
                }
                // `random key of [my] <table>` and `[my] <table> key <key>` (GTA2 language
                // upgrade 1). The table shape is spotted before the plain variable read.
                if (TableValues.TryParseRandomKey(words, index, words.Count, out RandomTableKeyValue randomKeyNode,
                        out int randomKeyNext, out string randomKeyError))
                {
                    index = randomKeyNext;
                    return randomKeyNode;
                }
                if (randomKeyError != null ||
                    (t.Text == "random" && index + 1 < words.Count && words[index + 1].Type == TokenType.Word &&
                     words[index + 1].Text == "key"))
                    throw new ParseException(randomKeyError ?? TableValues.RandomKeyShape, flagLine);
                if (TableValues.TryParseKeyRead(words, index, words.Count, out TableKeyValue tableKeyNode,
                        out int tableKeyNext, out string tableKeyError))
                {
                    index = tableKeyNext;
                    return tableKeyNode;
                }
                if (tableKeyError != null)
                    throw new ParseException(tableKeyError, flagLine);
            }
            if (t.Type == TokenType.Word && t.Text == "run")
            {
                // `run "<name>" [with <v1> and <v2>]` as a value (GTA2 language upgrade 5).
                if (!RunValues.TryParseCall(words, index, words.Count, out string runName,
                        out List<ValueNode> runArgs, out string runError))
                    throw new ParseException(runError ?? "`run` needs a block name — `run \"cleanup\"`", flagLine);
                index = words.Count;
                return new RunValue { Line = t.Line, Name = runName, Args = runArgs };
            }
            if (t.Type == TokenType.Word && t.Text == "random")
            {
                // `random from "a, b"` / `random row in "<table>" weighted by "<field>"`
                // (GTA2 language upgrade 6); the range `random <low> to <high>` follows below.
                if (RandomValues.TryParse(words, index, words.Count, out ValueNode pick, out string pickError))
                {
                    index = words.Count;
                    return pick;
                }
                if (pickError != null)
                    throw new ParseException(pickError, flagLine);
                index++;
                var min = ReadRangeBound(words, ref index, flagLine);
                if (index >= words.Count || words[index].Type != TokenType.Word || words[index].Text != "to")
                    throw new ParseException("`random` needs a range in the shape `random <low> to <high>` — like `random 1 to 4`", flagLine);
                index++;
                var max = ReadRangeBound(words, ref index, flagLine);
                return new RandomRangeValue { Line = t.Line, Min = min, Max = max };
            }
            if (t.Type == TokenType.Word && t.Text == "(")
                return ReadParenthesized(words, ref index, flagLine);
            if (t.Type == TokenType.Word && t.Text == ")")
                throw new ParseException("this `)` has no `(` before it — put the opening `(` in front of the value", t.Line);
            if (t.Type == TokenType.Word && t.Text == "]")
                throw new ParseException("this `]` has no `[` before it — put the table key inside brackets, like `Respect[\"Zaibatsu\"]`", t.Line);
            if (IsHelperWord(t))
            {
                // Function-call sugar: `clamp(X, 0, 6)` (GTA2 language upgrade 7). The
                // whitespace lexer left `clamp(` as one word, so `SplitValuePunctuation`
                // already separated the helper name and the `(`.
                if (HelperCallArity(t.Text) >= 0 && index + 1 < words.Count &&
                    words[index + 1].Type == TokenType.Word && words[index + 1].Text == "(")
                    return ReadHelperCall(words, ref index, flagLine);
                return ReadHelper(words, ref index, flagLine);
            }
            if (t.Type == TokenType.Word && t.Text == "field")
                return ReadFieldValue(words, ref index, flagLine);
            if (t.Type == TokenType.Word)
            {
                // `distance to <thing>` / `angle to <thing>` / `height above ground` (GTA2
                // gameplay trigger upgrade: facing / relative geometry). The thing runs to the end
                // of the value or the next arithmetic operator; EventContext.Read answers it.
                if ((t.Text == "distance" || t.Text == "angle") && index + 2 < words.Count &&
                    words[index + 1].Type == TokenType.Word && words[index + 1].Text == "to")
                {
                    var relativeParts = new List<string>();
                    int relativeScan = index + 2;
                    while (relativeScan < words.Count && words[relativeScan].Type == TokenType.Word &&
                           !(words[relativeScan].Text.Length == 1 &&
                             "+-*/".IndexOf(words[relativeScan].Text[0]) >= 0))
                    {
                        relativeParts.Add(words[relativeScan].Text);
                        relativeScan++;
                    }
                    if (relativeParts.Count > 0)
                    {
                        index = relativeScan;
                        return new VariableValue
                        {
                            Line = t.Line,
                            Name = t.Text.ToLowerInvariant() + " to " + string.Join(" ", relativeParts),
                        };
                    }
                }
                if (t.Text == "height" && index + 2 < words.Count &&
                    words[index + 1].Type == TokenType.Word && words[index + 1].Text == "above" &&
                    words[index + 2].Type == TokenType.Word && words[index + 2].Text == "ground")
                {
                    index += 3;
                    return new VariableValue { Line = t.Line, Name = "height above ground" };
                }
                // `-my DamageTaken`, `-Score` — a negated value (Task 18 Part G): the lexer keeps
                // the sign attached to the first word, so a captured damage number can be spent in
                // one action, `add -my DamageTaken to Health`.
                if (t.Text.Length > 1 && t.Text[0] == '-' && !char.IsDigit(t.Text[1]))
                {
                    var negated = ReadNegatedValue(words, ref index, flagLine);
                    if (negated != null)
                        return negated;
                }
                // `Tank1's position x` / `other's yaw` — another actor's transform component.
                if (t.Text.EndsWith("'s", StringComparison.Ordinal) && t.Text.Length > 2)
                {
                    string owner = t.Text.Substring(0, t.Text.Length - 2);
                    if (index + 2 < words.Count && words[index + 1].Type == TokenType.Word &&
                        words[index + 2].Type == TokenType.Word &&
                        TransformValues.IsFieldWord(words[index + 1].Text) &&
                        TransformValues.IsAxisWord(words[index + 2].Text))
                    {
                        string name = words[index + 1].Text.ToLowerInvariant() + " " +
                                      words[index + 2].Text.ToLowerInvariant();
                        index += 3;
                        return new VariableValue { Line = t.Line, Owner = owner, Name = name };
                    }
                    if (index + 1 < words.Count && words[index + 1].Type == TokenType.Word &&
                        TransformValues.IsAngleAlias(words[index + 1].Text))
                    {
                        string angle = words[index + 1].Text.ToLowerInvariant();
                        index += 2;
                        return new VariableValue { Line = t.Line, Owner = owner, Name = angle };
                    }
                }
                // `position x of Tank1` / `position x of nearest Enemy` — the cross-actor
                // transform read (GTA2 gameplay trigger upgrade: the target may be `nearest
                // <thing>`, `random <thing>`, `other`, `me` or an actor name). The thing runs to
                // the end of the value or the next arithmetic operator.
                if (TransformValues.IsFieldWord(t.Text) && index + 3 < words.Count &&
                    words[index + 1].Type == TokenType.Word && TransformValues.IsAxisWord(words[index + 1].Text) &&
                    words[index + 2].Type == TokenType.Word && words[index + 2].Text == "of" &&
                    words[index + 3].Type == TokenType.Word)
                {
                    string name = t.Text.ToLowerInvariant() + " " + words[index + 1].Text.ToLowerInvariant();
                    var actorParts = new List<string>();
                    int actorScan = index + 3;
                    while (actorScan < words.Count && words[actorScan].Type == TokenType.Word &&
                           !(words[actorScan].Text.Length == 1 &&
                             "+-*/".IndexOf(words[actorScan].Text[0]) >= 0))
                    {
                        actorParts.Add(words[actorScan].Text);
                        actorScan++;
                    }
                    index = actorScan;
                    return new VariableValue
                    {
                        Line = t.Line,
                        Name = name + " of " + string.Join(" ", actorParts),
                    };
                }
                if (TransformValues.IsAngleAlias(t.Text) && index + 2 < words.Count &&
                    words[index + 1].Type == TokenType.Word && words[index + 1].Text == "of" &&
                    words[index + 2].Type == TokenType.Word)
                {
                    string actor = words[index + 2].Text;
                    index += 3;
                    return new VariableValue { Line = t.Line, Owner = actor, Name = t.Text.ToLowerInvariant() };
                }
                // `other's damage`, `Player's gold` — read another actor's `my` variable
                if (t.Text.EndsWith("'s", StringComparison.Ordinal) && t.Text.Length > 2 &&
                    index + 1 < words.Count && words[index + 1].Type == TokenType.Word)
                {
                    var owner = t.Text.Substring(0, t.Text.Length - 2);
                    var nameToken = words[index + 1];
                    index += 2;
                    return new VariableValue { Line = t.Line, Owner = owner, Name = nameToken.Text };
                }
                return ReadVariable(words, ref index, flagLine, "`set`");
            }
            throw new ParseException("a value was expected here — a number, quoted text, or a variable", t.Line);
        }

        /// <summary>
        /// Reads <c>field "&lt;field&gt;" of "&lt;row&gt;" in "&lt;table&gt;"</c> (Task 29 Part C). All three
        /// parts are quoted on purpose: they are data names, not variables, so a row called
        /// <c>Supply Max</c> is written in full instead of being mistaken for a variable read.
        /// </summary>
        private ValueNode ReadFieldValue(List<Token> words, ref int index, int flagLine)
        {
            // The shape lives in FieldValues so conditions and triggers read `field` too (Task 29
            // Part C fix); trailing operator tokens stay for the `set` expression loop.
            int start = index;
            if (!FieldValues.TryParse(words, start, words.Count, out FieldValue node, out int next, out string error))
                throw new ParseException(error ?? FieldValues.Shape, flagLine);
            index = next;
            return node;
        }

        /// <summary>Whether this token starts a numeric helper (Task 29 Part B): one of
        /// <c>clamp</c>, <c>min</c>, <c>max</c>, <c>round</c>, <c>floor</c>, <c>ceil</c>, <c>abs</c>,
        /// or a percentage like <c>10%</c>.</summary>
        private static bool IsHelperWord(Token token)
        {
            if (token.Type != TokenType.Word)
                return false;
            switch (token.Text)
            {
                case "clamp":
                case "min":
                case "max":
                case "round":
                case "floor":
                case "ceil":
                case "abs":
                case "sqrt":
                case "sin":
                case "cos":
                case "atan2":
                case "lerp":
                    return true;
            }
            return token.Text.Length > 1 && token.Text.EndsWith("%", StringComparison.Ordinal);
        }

        /// <summary>
        /// Reads a numeric helper as one value (Task 29 Part B). Every operand goes through
        /// <see cref="ReadValue"/>, so helpers nest and take any value form: <c>clamp my Mana to 0</c>,
        /// <c>max my BaseSpeed and 10</c>, <c>round random 1 to 6</c>, <c>clamp random 1 to 6 to 1 and 4</c>.
        /// </summary>
        private ValueNode ReadHelper(List<Token> words, ref int index, int flagLine)
        {
            var token = words[index];
            string word = token.Text;
            index++;

            var helper = new HelperValue { Line = token.Line };
            if (word.EndsWith("%", StringComparison.Ordinal))
            {
                string number = word.Substring(0, word.Length - 1);
                if (!double.TryParse(number, System.Globalization.NumberStyles.Float,
                                     System.Globalization.CultureInfo.InvariantCulture, out double percent))
                    throw new ParseException(
                        $"I can't read \u201C{word}\u201D as a percentage — write it like `10% of my Gold`",
                        token.Line);
                helper.Kind = ValueHelper.PercentOf;
                helper.First = new NumberValue { Line = token.Line, Value = percent };
                ExpectWord(words, ref index, "of", token.Line, $"`{word}` reads like `10% of my Gold`");
                helper.Second = ReadOperandExpression(words, ref index, flagLine);
                return helper;
            }

            if (word == "clamp")
            {
                helper.Kind = ValueHelper.Clamp;
                helper.First = ReadOperandExpression(words, ref index, flagLine);
                ExpectWord(words, ref index, "to", token.Line,
                           "`clamp` reads `clamp <value> to <min> and <max>`, like `clamp my Mana to 0 and my MaxMana`");
                helper.Second = ReadOperandExpression(words, ref index, flagLine);
                ExpectWord(words, ref index, "and", token.Line,
                           "`clamp` reads `clamp <value> to <min> and <max>`, like `clamp my Mana to 0 and my MaxMana`");
                helper.Third = ReadOperandExpression(words, ref index, flagLine);
                return helper;
            }

            if (word == "min" || word == "max" || word == "atan2")
            {
                helper.Kind = word == "min" ? ValueHelper.Min
                    : word == "max" ? ValueHelper.Max : ValueHelper.Atan2;
                helper.First = ReadOperandExpression(words, ref index, flagLine);
                ExpectWord(words, ref index, "and", token.Line,
                           word == "atan2"
                               ? "`atan2` reads `atan2 <y> and <x>`, like `atan2 my dz and my dx`"
                               : $"`{word}` reads `{word} <a> and <b>`, like `{word} my BaseSpeed and 10`");
                helper.Second = ReadOperandExpression(words, ref index, flagLine);
                return helper;
            }

            if (word == "lerp")
            {
                helper.Kind = ValueHelper.Lerp;
                helper.First = ReadOperandExpression(words, ref index, flagLine);
                ExpectWord(words, ref index, "and", token.Line,
                           "`lerp` reads `lerp <a> and <b> and <t>`, like `lerp 0 and 100 and my Half`");
                helper.Second = ReadOperandExpression(words, ref index, flagLine);
                ExpectWord(words, ref index, "and", token.Line,
                           "`lerp` reads `lerp <a> and <b> and <t>`, like `lerp 0 and 100 and my Half`");
                helper.Third = ReadOperandExpression(words, ref index, flagLine);
                return helper;
            }

            switch (word)
            {
                case "round": helper.Kind = ValueHelper.Round; break;
                case "floor": helper.Kind = ValueHelper.Floor; break;
                case "ceil": helper.Kind = ValueHelper.Ceil; break;
                case "sqrt": helper.Kind = ValueHelper.Sqrt; break;
                case "sin": helper.Kind = ValueHelper.Sin; break;
                case "cos": helper.Kind = ValueHelper.Cos; break;
                default: helper.Kind = ValueHelper.Abs; break;
            }
            if (index >= words.Count)
                throw new ParseException($"`{word}` needs a value after it — like `{word} my Gold`", token.Line);
            helper.First = ReadOperandExpression(words, ref index, flagLine);
            return helper;
        }

        /// <summary>Whether a token is one of the arithmetic operators a value expression
        /// accepts (GTA2 language upgrade 7).</summary>
        private static bool IsArithmeticOperator(Token token)
        {
            return token != null && token.Type == TokenType.Word && token.Text.Length == 1 &&
                   "+-*/".IndexOf(token.Text[0]) >= 0;
        }

        /// <summary>
        /// One helper operand or call argument as an expression (GTA2 language upgrade 7): a
        /// value followed by up to three arithmetic operators, folded with the same precedence
        /// as `set` lines. It stops at the next word that is not an operator, so `to`, `and`,
        /// `,` and `)` end the operand for the caller.
        /// </summary>
        private ValueNode ReadOperandExpression(List<Token> words, ref int index, int flagLine)
        {
            ValueNode first = ReadValue(words, ref index, flagLine);
            return ReadOperandTail(words, ref index, flagLine, first);
        }

        private ValueNode ReadOperandTail(List<Token> words, ref int index, int flagLine, ValueNode first)
        {
            var ops = new List<char>();
            var values = new List<ValueNode>();
            while (index < words.Count && IsArithmeticOperator(words[index]))
            {
                if (ops.Count >= MaxSetOperators)
                    throw new ParseException(
                        $"this calculation has more than {MaxSetOperators} operators — split it in two: work out the first part in a variable, then use the variable",
                        words[index].Line);
                ops.Add(words[index].Text[0]);
                index++;
                values.Add(ReadValue(words, ref index, flagLine));
            }
            if (ops.Count == 0)
                return first;
            // Always an ExpressionValue, even for one operator, so operand arithmetic uses
            // `Expressions.Fold`: `* /` before `+ -` and text `+` joins text.
            var expression = new ExpressionValue { Line = flagLine };
            expression.Parts.Add(first);
            expression.Parts.AddRange(values);
            expression.Ops.AddRange(ops);
            return expression;
        }

        /// <summary>
        /// How many values one function-call helper takes: `clamp` 3, `min`/`max` 2, the rest 1;
        /// -1 when the word is not a call-style helper (GTA2 language upgrade 7).</summary>
        private static int HelperCallArity(string word)
        {
            switch (word)
            {
                case "clamp": return 3;
                case "min":
                case "max":
                case "atan2": return 2;
                case "round":
                case "floor":
                case "ceil":
                case "abs":
                case "sqrt":
                case "sin":
                case "cos": return 1;
                case "lerp": return 3;
                default: return -1;
            }
        }

        private static string HelperCallExample(string word)
        {
            switch (word)
            {
                case "clamp": return "clamp(my Health, 0, 100)";
                case "min": return "min(my Speed, 10)";
                case "max": return "max(my Speed, 10)";
                case "round": return "round(my X)";
                case "floor": return "floor(my X)";
                case "ceil": return "ceil(my X)";
                case "sqrt": return "sqrt(my X)";
                case "sin": return "sin(my Yaw)";
                case "cos": return "cos(my Yaw)";
                case "atan2": return "atan2(my dz, my dx)";
                case "lerp": return "lerp(0, 100, my Half)";
                default: return "abs(my X)";
            }
        }

        /// <summary>
        /// Function-call helper: <c>clamp(&lt;value&gt;, &lt;min&gt;, &lt;max&gt;)</c>, <c>min(&lt;a&gt;, &lt;b&gt;)</c>,
        /// <c>max(&lt;a&gt;, &lt;b&gt;)</c>, <c>round/floor/ceil/abs(&lt;value&gt;)</c> (GTA2 language upgrade 7).
        /// Arguments are full expressions, so calls nest and take arithmetic.
        /// </summary>
        private ValueNode ReadHelperCall(List<Token> words, ref int index, int flagLine)
        {
            Token nameToken = words[index];
            string word = nameToken.Text;
            int expected = HelperCallArity(word);
            if (expected < 0)
                throw new ParseException(
                    $"`{word}(` is not a helper call — the helpers are `clamp`, `min`, `max`, `round`, `floor`, `ceil`, `abs`, `sqrt`, `sin`, `cos`, `atan2` and `lerp`",
                    nameToken.Line);
            index += 2; // the helper name and `(`
            var args = new List<ValueNode>();
            if (index >= words.Count || (words[index].Type == TokenType.Word && words[index].Text == ")"))
                throw new ParseException(
                    $"`{word}(` needs {expected} value{(expected == 1 ? "" : "s")} — like `{HelperCallExample(word)}`",
                    nameToken.Line);
            while (true)
            {
                args.Add(ReadOperandExpression(words, ref index, flagLine));
                if (index < words.Count && words[index].Type == TokenType.Word && words[index].Text == ",")
                {
                    index++;
                    if (index >= words.Count || (words[index].Type == TokenType.Word && words[index].Text == ")"))
                        throw new ParseException(
                            $"`,` needs another value after it — like `{HelperCallExample(word)}`", nameToken.Line);
                    continue;
                }
                if (index < words.Count && words[index].Type == TokenType.Word && words[index].Text == ")")
                {
                    index++;
                    break;
                }
                throw new ParseException(
                    $"`{word}(` needs a `)` after its values — like `{HelperCallExample(word)}`", nameToken.Line);
            }
            if (args.Count != expected)
                throw new ParseException(
                    $"`{word}(` takes {expected} value{(expected == 1 ? "" : "s")}, not {args.Count} — like `{HelperCallExample(word)}`",
                    nameToken.Line);
            var helper = new HelperValue { Line = nameToken.Line };
            switch (word)
            {
                case "clamp":
                    helper.Kind = ValueHelper.Clamp;
                    helper.First = args[0];
                    helper.Second = args[1];
                    helper.Third = args[2];
                    break;
                case "min":
                    helper.Kind = ValueHelper.Min;
                    helper.First = args[0];
                    helper.Second = args[1];
                    break;
                case "max":
                    helper.Kind = ValueHelper.Max;
                    helper.First = args[0];
                    helper.Second = args[1];
                    break;
                case "round": helper.Kind = ValueHelper.Round; helper.First = args[0]; break;
                case "floor": helper.Kind = ValueHelper.Floor; helper.First = args[0]; break;
                case "ceil": helper.Kind = ValueHelper.Ceil; helper.First = args[0]; break;
                case "sqrt": helper.Kind = ValueHelper.Sqrt; helper.First = args[0]; break;
                case "sin": helper.Kind = ValueHelper.Sin; helper.First = args[0]; break;
                case "cos": helper.Kind = ValueHelper.Cos; helper.First = args[0]; break;
                case "atan2":
                    helper.Kind = ValueHelper.Atan2;
                    helper.First = args[0];
                    helper.Second = args[1];
                    break;
                case "lerp":
                    helper.Kind = ValueHelper.Lerp;
                    helper.First = args[0];
                    helper.Second = args[1];
                    helper.Third = args[2];
                    break;
                default: helper.Kind = ValueHelper.Abs; helper.First = args[0]; break;
            }
            return helper;
        }

        /// <summary>Grouping parentheses in a value expression (GTA2 language upgrade 7):
        /// `(A + B) * 2`. Returns the inner expression; the caller's own operator loop reads
        /// whatever follows the `)`.</summary>
        private ValueNode ReadParenthesized(List<Token> words, ref int index, int flagLine)
        {
            Token open = words[index];
            index++;
            if (index >= words.Count || (words[index].Type == TokenType.Word && words[index].Text == ")"))
                throw new ParseException("`(` needs a value inside it — like `(A + B) * 2`", open.Line);
            ValueNode inner = ReadOperandExpression(words, ref index, flagLine);
            if (index >= words.Count || words[index].Type != TokenType.Word || words[index].Text != ")")
            {
                if (index < words.Count && words[index].Type == TokenType.Word && words[index].Text == ",")
                    throw new ParseException("`,` only separates values inside a helper call — like `clamp(my X, 0, 6)`", words[index].Line);
                throw new ParseException("this `(` never closes — add a `)` after the value", open.Line);
            }
            index++;
            return inner;
        }

        /// <summary>
        /// Splits `(`, `)`, `,`, `[` and `]` out of adjacent tokens in a value position (GTA2
        /// language upgrades 7 and 1 follow-up): the whitespace lexer reads `clamp(X,` or
        /// `Respect["Zaibatsu"]` as one word, so the value reader breaks it into pieces before
        /// parsing. Only called in value positions, so names, quoted text and `cell 0,3` are
        /// untouched.
        /// </summary>
        private static void SplitValuePunctuation(List<Token> words, int from)
        {
            for (int i = from; i < words.Count; i++)
            {
                Token t = words[i];
                if ((t.Type != TokenType.Word && t.Type != TokenType.Number) || string.IsNullOrEmpty(t.Text))
                    continue;
                if (t.Text.IndexOf('(') < 0 && t.Text.IndexOf(')') < 0 && t.Text.IndexOf(',') < 0 &&
                    t.Text.IndexOf('[') < 0 && t.Text.IndexOf(']') < 0)
                    continue;
                var pieces = new List<Token>();
                var buffer = new System.Text.StringBuilder();
                for (int c = 0; c < t.Text.Length; c++)
                {
                    char ch = t.Text[c];
                    if (ch == '(' || ch == ')' || ch == ',' || ch == '[' || ch == ']')
                    {
                        AddValuePiece(pieces, buffer, t.Line);
                        pieces.Add(new Token { Type = TokenType.Word, Text = ch.ToString(), Line = t.Line });
                    }
                    else
                    {
                        buffer.Append(ch);
                    }
                }
                AddValuePiece(pieces, buffer, t.Line);
                words.RemoveAt(i);
                words.InsertRange(i, pieces);
                i += pieces.Count - 1;
            }
        }

        private static void AddValuePiece(List<Token> pieces, System.Text.StringBuilder buffer, int line)
        {
            if (buffer.Length == 0)
                return;
            string text = buffer.ToString();
            buffer.Length = 0;
            if (double.TryParse(text, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out double number))
                pieces.Add(new Token { Type = TokenType.Number, Number = number, Text = text, Line = line });
            else
                pieces.Add(new Token { Type = TokenType.Word, Text = text, Line = line });
        }

        /// <summary>Consumes one expected word, or explains the shape the line should have.</summary>
        private void ExpectWord(List<Token> words, ref int index, string word, int line, string shape)
        {
            if (index >= words.Count || words[index].Type != TokenType.Word || words[index].Text != word)
                throw new ParseException($"{shape} — I expected \u201C{word}\u201D here", line);
            index++;
        }

        /// <summary>
        /// Reads a value written with a leading minus: <c>-my DamageTaken</c>, <c>-other's damage</c>
        /// or a plain global like <c>-Score</c>. Returns null when the word after the sign is not a
        /// variable the language knows, so the caller can report its usual error.
        /// </summary>
        private ValueNode ReadNegatedValue(List<Token> words, ref int index, int flagLine)
        {
            var token = words[index];
            string stripped = token.Text.Substring(1);
            var negated = new VariableValue { Line = token.Line, Negated = true };
            if (stripped == "my" || stripped == "me")
            {
                if (index + 1 >= words.Count || words[index + 1].Type != TokenType.Word)
                    throw new ParseException("`-my` needs a variable name right after it — like `-my DamageTaken`", token.Line);
                negated.Owner = "my";
                negated.Name = words[index + 1].Text;
                index += 2;
                return negated;
            }
            if (stripped == "other" || stripped == "other's")
            {
                if (stripped == "other's")
                {
                    if (index + 1 >= words.Count || words[index + 1].Type != TokenType.Word)
                        throw new ParseException("`-other's` needs a variable name right after it — like `-other's damage`", token.Line);
                    negated.Owner = "other";
                    negated.Name = words[index + 1].Text;
                    index += 2;
                    return negated;
                }
                negated.Owner = "other";
                negated.Name = "other";
                index++;
                return negated;
            }
            if (!char.IsLetter(stripped[0]) || !char.IsUpper(stripped[0]))
                throw new ParseException($"I can't use \u201C-{stripped}\u201D as a value — after a minus comes `my`, `other's`, or a variable that starts with a capital letter", token.Line);
            negated.Name = ResourceManager.CanonicalOrName(stripped);
            index++;
            return negated;
        }

        private ValueNode ReadRangeBound(List<Token> words, ref int index, int flagLine)
        {
            if (index >= words.Count)
                throw new ParseException("`random` needs two numbers — `random 1 to 4`", flagLine);
            var t = words[index];
            if (t.Type == TokenType.Number)
            {
                index++;
                return new NumberValue { Line = t.Line, Value = t.Number };
            }
            if (t.Type == TokenType.Str)
                throw new ParseException("`random` ranges take numbers, not quoted text — like `random 1 to 4`", t.Line);
            return ReadVariable(words, ref index, flagLine, "`random`");
        }

        /// <summary>
        /// Parses the cursor words (Task 48 Part E, plus `lock`/`unlock` from Task_FPS Phase 1)
        /// into one node: the name is the quoted or
        /// bare word after <c>cursor</c>, and <c>to default</c> is spelled the long way so a sheet
        /// reads as English. A shape this method does not recognise answers null, which lets the
        /// ordinary `set` parser warn about it instead of silently doing nothing.
        /// </summary>
        private static CursorNode ParseCursor(BodyLineNode line)
        {
            List<Token> words = line.Words;
            string first = words[0].Text;
            if (first == "set")
            {
                string name = null;
                if (words.Count == 3)
                    name = words[2].Text;
                else if (words.Count == 4 && words[2].Type == TokenType.Word && words[2].Text == "to")
                    name = words[3].Text;
                if (string.IsNullOrWhiteSpace(name))
                    return null;
                return new CursorNode { Line = line.Line, Op = CursorOp.Set, Name = name };
            }
            if (first == "push" && words.Count == 3)
                return new CursorNode { Line = line.Line, Op = CursorOp.Push, Name = words[2].Text };
            if (first == "pop" && words.Count == 2)
                return new CursorNode { Line = line.Line, Op = CursorOp.Pop };
            if ((first == "hide" || first == "show") && words.Count == 2)
            {
                return new CursorNode
                {
                    Line = line.Line,
                    Op = first == "hide" ? CursorOp.Hide : CursorOp.Show,
                };
            }
            // `lock cursor` / `unlock cursor` — capture the pointer for first-person look
            // (Task_FPS Phase 1). Same word family: the pointer is game-wide state.
            if ((first == "lock" || first == "unlock") && words.Count == 2)
            {
                return new CursorNode
                {
                    Line = line.Line,
                    Op = first == "lock" ? CursorOp.Lock : CursorOp.Unlock,
                };
            }
            // `toggle cursor lock` — one key flips capture. The long form keeps `toggle cursor`
            // from reading like the cursor ART the words above draw; a sheet that writes it that
            // way gets the ordinary `toggle` hint instead of a surprise.
            if (first == "toggle" && words.Count == 3 &&
                words[2].Type == TokenType.Word && words[2].Text == "lock")
            {
                return new CursorNode { Line = line.Line, Op = CursorOp.Toggle };
            }
            return null;
        }

        private VariableValue ReadVariable(List<Token> words, ref int index, int flagLine, string afterWhat)
        {
            if (index >= words.Count)
                throw new ParseException($"after {afterWhat} there must come a variable name — like `Score` or `my health`", flagLine);
            var t = words[index];
            if (t.Type != TokenType.Word)
            {
                string kind = t.Type == TokenType.Number ? "a number" : t.Type == TokenType.Str ? "quoted text" : DescribeWord(t);
                throw new ParseException($"{kind} can't be a variable — variables are named things, like `Score` or `my health`", t.Line);
            }
            if (t.Text == "my")
            {
                // `my position x` / `my rotation y` / `my scale z` / `my pitch` / `my yaw` /
                // `my roll` — direct transform read and write targets.
                if (index + 2 < words.Count && words[index + 1].Type == TokenType.Word &&
                    words[index + 2].Type == TokenType.Word &&
                    TransformValues.IsFieldWord(words[index + 1].Text) &&
                    TransformValues.IsAxisWord(words[index + 2].Text))
                {
                    string transformName = words[index + 1].Text.ToLowerInvariant() + " " +
                                           words[index + 2].Text.ToLowerInvariant();
                    index += 3;
                    return new VariableValue { Line = t.Line, Owner = "my", Name = transformName };
                }
                if (index + 1 < words.Count && words[index + 1].Type == TokenType.Word &&
                    TransformValues.IsAngleAlias(words[index + 1].Text))
                {
                    string angleName = words[index + 1].Text.ToLowerInvariant();
                    index += 2;
                    return new VariableValue { Line = t.Line, Owner = "my", Name = angleName };
                }
                // `my "stim" time left` — the seconds a buff still has (Task 27 Part C).
                if (index + 3 < words.Count && words[index + 1].Type == TokenType.Str &&
                    words[index + 2].Text == "time" && words[index + 3].Text == "left")
                {
                    string buffName = words[index + 1].Text;
                    index += 4;
                    return new VariableValue { Line = t.Line, Owner = "my", Name = Buffs.TimeLeftName(buffName) };
                }
                // `my "stim" cooldown` — the seconds left on a shared timer (Task 27 Part E).
                if (index + 2 < words.Count && words[index + 1].Type == TokenType.Str &&
                    words[index + 2].Text == "cooldown")
                {
                    string timerName = words[index + 1].Text;
                    index += 3;
                    return new VariableValue { Line = t.Line, Owner = "my", Name = Cooldowns.VariableName(timerName) };
                }
                // `my "Fire Mastery" level` — this actor's level in a skill tree node (Task 54 Part B).
                if (index + 2 < words.Count && words[index + 1].Type == TokenType.Str &&
                    words[index + 2].Text == "level")
                {
                    string skillName = words[index + 1].Text;
                    index += 3;
                    return new VariableValue { Line = t.Line, Owner = "my", Name = "skill level " + skillName };
                }
                // `my game file` — the active scene-wide global sheet name (Task 23). It is one
                // project-wide setting, so the read answers the global the bridge keeps in sync.
                if (index + 2 < words.Count && words[index + 1].Type == TokenType.Word &&
                    words[index + 2].Type == TokenType.Word &&
                    words[index + 1].Text == "game" && words[index + 2].Text == "file")
                {
                    index += 3;
                    return new VariableValue { Line = t.Line, Name = GameFile.Variable };
                }
                // `my cursor` — the cursor in effect right now (Task 48 Part E). It reads the
                // global the bridge keeps in sync each frame, so a condition can compare it and
                // `when my cursor changes` can watch it with the ordinary changes trigger.
                if (index + 1 < words.Count && words[index].Type == TokenType.Word &&
                    words[index].Text == "my" && words[index + 1].Type == TokenType.Word &&
                    words[index + 1].Text == "cursor")
                {
                    index += 2;
                    return new VariableValue { Line = t.Line, Owner = "", Name = EventRuntime.CursorGlobal };
                }
                // `my Cursor fps` / `my Cursor hotspot` / `my Cursor fallback` / `my Cursor image`
                // — the settings a cursor actor carries for its own art (Task 48 Part C). They
                // are one variable each, so `set my Cursor fps to 12` lands on that actor.
                if (index + 2 < words.Count && words[index + 1].Type == TokenType.Word &&
                    words[index + 2].Type == TokenType.Word && words[index + 1].Text == "Cursor")
                {
                    string cursorVariable = null;
                    switch (words[index + 2].Text)
                    {
                        case "fps": cursorVariable = CursorVariables.FpsVariable; break;
                        case "hotspot": cursorVariable = CursorVariables.HotspotVariable; break;
                        case "fallback": cursorVariable = CursorVariables.FallbackVariable; break;
                        case "image": cursorVariable = CursorVariables.ImageVariable; break;
                    }
                    if (cursorVariable != null)
                    {
                        index += 3;
                        return new VariableValue { Line = t.Line, Owner = "my", Name = cursorVariable };
                    }
                }
                // `my bag count of <thing>` — how many of that item the bag holds (Task_FPS
                // Phase 6 Part A), the number `my bag` shows as `x2`. It is stored as one read
                // (the prefix plus the item name) and answered by `EventContext.ReadMy`, the same
                // way `my "Fire Mastery" level` carries its skill in the name.
                if (index + 3 < words.Count && words[index + 1].Type == TokenType.Word &&
                    words[index + 1].Text == "bag" &&
                    words[index + 2].Type == TokenType.Word && words[index + 2].Text == "count" &&
                    words[index + 3].Type == TokenType.Word && words[index + 3].Text == "of")
                {
                    if (index + 4 >= words.Count || words[index + 4].Type != TokenType.Word)
                        throw new ParseException(
                            "`my bag count of` needs an item name \u2014 like `my bag count of Sword`", t.Line);
                    string countedItem = words[index + 4].Text;
                    index += 5;
                    return new VariableValue
                    {
                        Line = t.Line,
                        Owner = "my",
                        Name = EventRuntime.BagCountPrefix + countedItem,
                    };
                }
                // `my bag has room` — the thing-less form: 1 when anything at all would fit.
                if (index + 3 < words.Count && words[index + 1].Type == TokenType.Word &&
                    words[index + 1].Text == "bag" &&
                    words[index + 2].Type == TokenType.Word && words[index + 2].Text == "has" &&
                    words[index + 3].Type == TokenType.Word && words[index + 3].Text == "room" &&
                    !(index + 4 < words.Count && words[index + 4].Type == TokenType.Word && words[index + 4].Text == "for"))
                {
                    index += 4;
                    return new VariableValue { Line = t.Line, Owner = "my", Name = "bag room" };
                }
                // `my bag has room for <thing>` — 1 when one more of that item would fit the
                // grid (footprint and stacking trial-placed on a copy), else 0. Same
                // prefix-read shape as `bag count of`, answered by `ReadMy`.
                if (index + 4 < words.Count && words[index + 1].Type == TokenType.Word &&
                    words[index + 1].Text == "bag" &&
                    words[index + 2].Type == TokenType.Word && words[index + 2].Text == "has" &&
                    words[index + 3].Type == TokenType.Word && words[index + 3].Text == "room" &&
                    words[index + 4].Type == TokenType.Word && words[index + 4].Text == "for")
                {
                    if (index + 5 >= words.Count || words[index + 5].Type != TokenType.Word)
                        throw new ParseException(
                            "`my bag has room for` needs an item name — like `my bag has room for Sword`", t.Line);
                    string roomItem = words[index + 5].Text;
                    index += 6;
                    return new VariableValue
                    {
                        Line = t.Line,
                        Owner = "my",
                        Name = EventRuntime.BagRoomPrefix + roomItem,
                    };
                }
                // `my mouse delta x` / `my mouse delta y` — pointer movement this tick in pixels
                // (input / session extras), the same read as the bare spelling.
                if (index + 3 < words.Count && words[index + 1].Type == TokenType.Word &&
                    words[index + 2].Type == TokenType.Word && words[index + 3].Type == TokenType.Word &&
                    words[index + 1].Text == "mouse" && words[index + 2].Text == "delta" &&
                    (words[index + 3].Text == "x" || words[index + 3].Text == "y"))
                {
                    string mouseAxis = words[index + 3].Text;
                    index += 4;
                    return new VariableValue { Line = t.Line, Owner = "my", Name = "mouse delta " + mouseAxis };
                }
                if (index + 2 < words.Count && words[index + 1].Type == TokenType.Word &&
                    words[index + 2].Type == TokenType.Word)
                {
                    string pair = words[index + 1].Text + " " + words[index + 2].Text;
                    // `my aim x` / `my aim z` / `my aim target` — the target-pick result
                    // (Task 27 Part A), read as one variable like the order state.
                    // `my selected unit` / `my selected building` / `my selected kind` /
                    // `my selected count` — the selection as a value (Task 29 Part D), read like
                    // the order state so an expression and a condition see the same thing.
                    // `my train time` / `my queue cap` — the production read-outs a command card
                    // shows (Task 29 Part E).
                    if (pair == "train time" || pair == "queue cap" ||
                        pair == "queue count" || pair == "train left")
                    {
                        index += 3;
                        return new VariableValue { Line = t.Line, Owner = "my", Name = pair };
                    }
                    // `my skill points` — this actor's unspent skill points (Task 54 Part B).
                    if (pair == "skill points")
                    {
                        index += 3;
                        return new VariableValue { Line = t.Line, Owner = "my", Name = "SkillPoints" };
                    }
                    // `my bag items` — the carried instances by their display names (Task 37 F11).
                    if (pair == "bag items")
                    {
                        index += 3;
                        return new VariableValue { Line = t.Line, Owner = "my", Name = pair };
                    }
                    // `my state time` / `my old state` / `my previous state` — state timing and
                    // the state just left (GTA2 gameplay trigger upgrade), read as one variable.
                    if (pair == "current order" || pair == "order target" || pair == "order queue" ||
                        pair == "aim x" || pair == "aim z" || pair == "aim target" ||
                        pair == "selected unit" || pair == "selected building" ||
                        pair == "selected kind" || pair == "selected count" ||
                        pair == "cell x" || pair == "cell z" ||
                        pair == "state time" || pair == "old state" || pair == "previous state" ||
                        pair == "noise level" || pair == "vehicle speed" || pair == "vehicle health" ||
                        pair == "selection count")
                    {
                        index += 3;
                        return new VariableValue { Line = t.Line, Owner = "my", Name = pair };
                    }
                }
                // `my vehicle max health` (GTA2 §7, Part B): the bound vehicle's MaxHealth stat.
                if (index + 3 < words.Count && words[index + 1].Type == TokenType.Word &&
                    words[index + 2].Type == TokenType.Word && words[index + 3].Type == TokenType.Word &&
                    words[index + 1].Text == "vehicle" && words[index + 2].Text == "max" &&
                    words[index + 3].Text == "health")
                {
                    index += 4;
                    return new VariableValue { Line = t.Line, Owner = "my", Name = "vehicle max health" };
                }
                // `my camera zoom` / `my camera position` — the RTS camera state (Task 26
                // Part D), read as one variable like `my attack range`.
                if (index + 2 < words.Count && words[index + 1].Type == TokenType.Word &&
                    words[index + 2].Type == TokenType.Word &&
                    words[index + 1].Text == "camera" &&
                    (words[index + 2].Text == "zoom" || words[index + 2].Text == "position"))
                {
                    string cameraName = "camera " + words[index + 2].Text;
                    index += 3;
                    return new VariableValue { Line = t.Line, Owner = "my", Name = cameraName };
                }
                // `my attack type` — RTS melee/ranged (Task 23 Part A).
                if (index + 2 < words.Count && words[index + 1].Type == TokenType.Word &&
                    words[index + 2].Type == TokenType.Word &&
                    words[index + 1].Text == "attack" && words[index + 2].Text == "type")
                {
                    index += 3;
                    return new VariableValue { Line = t.Line, Owner = "my", Name = AttackTypes.Variable };
                }
                // `my unit type` — RTS land/air/sea (Task 22 Part A).
                if (index + 2 < words.Count && words[index + 1].Type == TokenType.Word &&
                    words[index + 2].Type == TokenType.Word &&
                    words[index + 1].Text == "unit" && words[index + 2].Text == "type")
                {
                    index += 3;
                    return new VariableValue { Line = t.Line, Owner = "my", Name = UnitTypes.Variable };
                }
                // `my picked choice` — the dialogue branch index (Task 35 Part C). One variable
                // with a space, so a sheet may write it by hand as well as read it.
                if (index + 2 < words.Count && words[index + 1].Type == TokenType.Word &&
                    words[index + 2].Type == TokenType.Word &&
                    words[index + 1].Text == "picked" && words[index + 2].Text == "choice")
                {
                    index += 3;
                    return new VariableValue { Line = t.Line, Owner = "my", Name = ChoiceManager.PickedVariable };
                }
                // `my attack range` — the distance an attack stops at (Task 21 Part A).
                if (index + 2 < words.Count && words[index + 1].Type == TokenType.Word &&
                    words[index + 2].Type == TokenType.Word &&
                    words[index + 1].Text == "attack" && words[index + 2].Text == "range")
                {
                    index += 3;
                    return new VariableValue { Line = t.Line, Owner = "my", Name = "attack range" };
                }
                // `my Max Health` / `my Max Shield` — a multiword health stat is one variable
                // (Task 18 Part G), so it is joined before the single-word rule takes `Max`.
                if (index + 2 < words.Count && words[index + 1].Type == TokenType.Word &&
                    words[index + 2].Type == TokenType.Word &&
                    HealthManager.TryStat(words[index + 1].Text + " " + words[index + 2].Text, out _))
                {
                    string pairName = words[index + 1].Text + " " + words[index + 2].Text;
                    index += 3;
                    return new VariableValue { Line = t.Line, Owner = "my", Name = pairName };
                }
                if (index + 1 < words.Count && words[index + 1].Type == TokenType.Word)
                {
                    var name = words[index + 1];
                    index += 2;
                    return new VariableValue { Line = t.Line, Owner = "my", Name = name.Text };
                }
                throw new ParseException("`my` needs a variable name right after it — like `my health`", t.Line);
            }
            // `count of <thing> [in row <n> | in column <n>]` (Task 65.1) — how many live actors
            // match that name (numbered clones included) or tag now, optionally on one grid row
            // (cell Z == n) or column (cell X == n). Carried in the variable name after the
            // prefix and answered by `EventContext.Read`. The line index may be a number,
            // `my <var>`, a global, or arithmetic over them, read live on every use.
            if (t.Text == "count" && index + 1 < words.Count &&
                words[index + 1].Type == TokenType.Word && words[index + 1].Text == "of")
            {
                int scan = index + 2;
                var thingParts = new List<string>();
                while (scan < words.Count && words[scan].Type == TokenType.Word &&
                       !global::EventRuntime.IsCountStopWord(words[scan].Text) &&
                       !global::EventRuntime.IsCellOperator(words[scan]))
                {
                    thingParts.Add(words[scan].Text);
                    scan++;
                }
                if (thingParts.Count == 0)
                    throw new ParseException("`count of` needs a thing name — like `count of Block`", t.Line);
                string countName = global::EventRuntime.CountPrefix + string.Join(" ", thingParts);
                if (scan < words.Count && words[scan].Type == TokenType.Word && words[scan].Text == "in")
                {
                    if (scan + 2 >= words.Count || words[scan + 1].Type != TokenType.Word ||
                        (words[scan + 1].Text != "row" && words[scan + 1].Text != "column"))
                        throw new ParseException(
                            "`count of` takes `in row <n>` or `in column <n>` — like `count of Block in row 2`",
                            words[scan].Line);
                    bool column = words[scan + 1].Text == "column";
                    int exprStart = scan + 2;
                    int exprEnd = exprStart;
                    while (exprEnd < words.Count && !global::EventRuntime.IsCellOperator(words[exprEnd]))
                        exprEnd++;
                    var exprTokens = words.GetRange(exprStart, exprEnd - exprStart);
                    if (exprTokens.Count == 0 || !global::EventRuntime.TryReadCellSide(exprTokens, out _))
                        throw new ParseException(
                            "`in " + (column ? "column" : "row") +
                            "` needs a cell number or variable — like `in row my R`",
                            words[scan].Line);
                    var exprParts = new List<string>();
                    for (int k = 0; k < exprTokens.Count; k++)
                        exprParts.Add(exprTokens[k].Text);
                    countName += (column ? " in column " : " in row ") + string.Join(" ", exprParts);
                    scan = exprEnd;
                }
                index = scan;
                return new VariableValue { Line = t.Line, Name = countName };
            }
            // `description of <thing>` — an item base's Description (Task 59b), read as one
            // value like `my bag count of <thing>`: a bare item name, or `my <var>` for a
            // dynamic name (inspect-on-click reads `description of my ClickedSlot`). The
            // operand rides in the variable name after the prefix; EventContext.Read answers it.
            // `row <n> of list <thing>` (round 2 §9.5) — one runtime list row read as a value,
            // carried in the variable name like `description of …` and answered by
            // EventContext.Read. The list name may be several words; it ends at an operator.
            if (t.Text == "row" && index + 4 < words.Count &&
                words[index + 1].Type == TokenType.Number &&
                words[index + 2].Text == "of" && words[index + 3].Text == "list" &&
                words[index + 4].Type == TokenType.Word)
            {
                string rowName = "row " + words[index + 1].Text + " of list";
                int nameIndex = index + 4;
                while (nameIndex < words.Count && words[nameIndex].Type == TokenType.Word &&
                       !(words[nameIndex].Text.Length == 1 && "+-*/".IndexOf(words[nameIndex].Text[0]) >= 0))
                {
                    rowName += " " + words[nameIndex].Text;
                    nameIndex++;
                }
                index = nameIndex;
                return new VariableValue { Line = t.Line, Name = rowName };
            }
            if (t.Text == "description" && index + 1 < words.Count &&
                words[index + 1].Type == TokenType.Word && words[index + 1].Text == "of")
            {
                if (index + 2 < words.Count && words[index + 2].Type == TokenType.Word &&
                    words[index + 2].Text == "my")
                {
                    if (index + 3 >= words.Count || words[index + 3].Type != TokenType.Word)
                        throw new ParseException(
                            "`description of my` needs a variable name — like `description of my ClickedSlot`", t.Line);
                    string operand = "my " + words[index + 3].Text;
                    index += 4;
                    return new VariableValue { Line = t.Line, Name = EventRuntime.DescriptionPrefix + operand };
                }
                if (index + 2 >= words.Count || words[index + 2].Type != TokenType.Word)
                    throw new ParseException(
                        "`description of` needs an item name — like `description of Sword`", t.Line);
                string item = words[index + 2].Text;
                index += 3;
                return new VariableValue { Line = t.Line, Name = EventRuntime.DescriptionPrefix + item };
            }
            // `Player1 Score` / `Player2 Kills` — a per-player counter is written as two words
            // (Task 16 Part F). Only a player name plus a known counter (Score/Lives/Kills)
            // joins, so an ordinary `set Foo Bar` is untouched.
            if (index + 1 < words.Count && words[index + 1].Type == TokenType.Word &&
                Players.TryReadVariableName(t.Text, words[index + 1].Text, out string playerVariable))
            {
                index += 2;
                return new VariableValue { Line = t.Line, Name = playerVariable };
            }
            // `Player2 ShootKey` / `Player2 ForwardButton` — a saved input binding (key or pad
            // button), so a label can show what a player presses (Task 16 input follow-ups).
            if (index + 1 < words.Count && words[index + 1].Type == TokenType.Word &&
                PlayerInput.TryReadSettingName(t.Text, words[index + 1].Text, out int bindPlayer, out string bindAction, out bool bindIsButton))
            {
                string setting = bindIsButton
                    ? PlayerInput.ButtonSettingName(bindPlayer, bindAction)
                    : PlayerInput.SettingName(bindPlayer, bindAction);
                index += 2;
                return new VariableValue { Line = t.Line, Name = setting };
            }
            // `Player2 UpgradeStim` / `Player2 PistolDamage` — per-player tech and weapon values
            // (Task 27 Part B). A player name plus a capitalised name is one global, so research
            // can raise one side's levels and an upgrade can buff one side's guns.
            if (index + 1 < words.Count && words[index + 1].Type == TokenType.Word &&
                Tech.TryReadVariableName(t.Text, words[index + 1].Text, out string techVariable))
            {
                index += 2;
                return new VariableValue { Line = t.Line, Name = techVariable };
            }
            // `mouse delta x` / `mouse delta y` — pointer movement this tick in pixels, x right
            // and y down positive (input / session extras).
            if (index + 2 < words.Count && t.Type == TokenType.Word && t.Text == "mouse" &&
                words[index + 1].Type == TokenType.Word && words[index + 2].Type == TokenType.Word &&
                words[index + 1].Text == "delta" &&
                (words[index + 2].Text == "x" || words[index + 2].Text == "y"))
            {
                string mouseAxis = words[index + 2].Text;
                index += 3;
                return new VariableValue { Line = t.Line, Name = "mouse delta " + mouseAxis };
            }
            // `delta time` — the scaled event clock step for this tick (same clock as timers).
            if (index + 1 < words.Count && words[index + 1].Type == TokenType.Word &&
                t.Text == "delta" && words[index + 1].Text == "time")
            {
                index += 2;
                return new VariableValue { Line = t.Line, Name = "delta time" };
            }
            // Level statistics (Task 16 Part G): `kills total`, `kills Zombie`, `accuracy`,
            // `time elapsed`, `level number` and `level name`. These are lowercase words, so
            // they must be recognised before the capital-letter variable rule below.
            if (Levels.TryReadStatName(words, index, out string statName, out int statUsed))
            {
                index += statUsed;
                return new VariableValue { Line = t.Line, Name = statName };
            }
            // `Max Health` / `Max Shield` — a multiword health stat used without `my` on a
            // unit's own sheet (Task 18 Part G).
            if (index + 1 < words.Count && words[index + 1].Type == TokenType.Word &&
                HealthManager.TryStat(t.Text + " " + words[index + 1].Text, out _))
            {
                string statPair = t.Text + " " + words[index + 1].Text;
                index += 2;
                return new VariableValue { Line = t.Line, Name = statPair };
            }
            // The run-together spelling `Player1Score` reads as the same variable.
            if (Players.TryReadVariableName(t.Text, out string runTogetherVariable))
            {
                index++;
                return new VariableValue { Line = t.Line, Name = runTogetherVariable };
            }
            // ... and so does `Player2UpgradeStim` / `Player2PistolDamage` (Task 27 Part B).
            if (Tech.TryReadVariableName(t.Text, out string runTogetherTech))
            {
                index++;
                return new VariableValue { Line = t.Line, Name = runTogetherTech };
            }
            if (!char.IsLetter(t.Text[0]) || !char.IsUpper(t.Text[0]))
                throw new ParseException($@"I can't use {DescribeWord(t)} as a variable — variables start with a capital letter, or use `my` for a per-object one (like `Score` or `my health`)", t.Line);
            index++;
            return new VariableValue { Line = t.Line, Name = t.Text };
        }

        private StatementNode ParseSet(BodyLineNode line)
        {
            var words = line.Words;
            // `set objective "<id>" to "<text>"` — a mission objective (Task_FPS Phase 7), not a
            // global variable called "objective". The id is quoted like every other named thing,
            // so `set objective "reach lab" to "Reach the lab"` keeps the space in the text but
            // not in the variable name (see Quests.Canonical).
            if (words.Count >= 2 && words[1].Type == TokenType.Word && words[1].Text == "objective")
            {
                if (words.Count < 5 || words[2].Type != TokenType.Str ||
                    words[3].Type != TokenType.Word || words[3].Text != "to")
                    throw new ParseException("`set objective` reads `set objective \"<id>\" to \"<text>\"` — the id in quotes, like `set objective \"reach_lab\" to \"Reach the lab\"`", line.Line);
                var objectiveNode = new SetObjectiveNode { Line = line.Line, Id = words[2].Text };
                int objectiveIndex = 4;
                objectiveNode.Value = ReadValue(words, ref objectiveIndex, line.Line);
                CheckEndOfLine(words, objectiveIndex, line.Line, "set objective \"<id>\" to \"<text>\"");
                return objectiveNode;
            }
            // `set game file to "<name>"` — the scene-wide global sheet (Task 23): an action word,
            // not a global variable called "game".
            if (words.Count >= 3 && words[1].Type == TokenType.Word && words[1].Text == "game" &&
                words[2].Type == TokenType.Word && words[2].Text == "file")
            {
                if (words.Count < 5 || words[3].Type != TokenType.Word || words[3].Text != "to")
                    throw new ParseException("`set game file` looks like this: `set game file to \"rpg_game\"`", line.Line);
                var gameFileNode = new SetGameFileNode { Line = line.Line };
                int gameFileIndex = 4;
                gameFileNode.Value = ReadValue(words, ref gameFileIndex, line.Line);
                CheckEndOfLine(words, gameFileIndex, line.Line, "set game file to \"rpg_game\"");
                return gameFileNode;
            }
            // `set row <n> of list <thing> to <value>` — a runtime list row (Task 34 Part A),
            // not a global variable called "row".
            if (words.Count >= 2 && words[1].Type == TokenType.Word && words[1].Text == "row")
                return ParseSetListRow(line);
            // `set slot <n> of grid <thing> to <value>` / `… empty` — a runtime grid slot
            // (Task 34 Part B), not a global variable called "slot".
            if (words.Count >= 2 && words[1].Type == TokenType.Word && words[1].Text == "slot")
                return ParseSetGridSlot(line);
            // `set root motion on` / `off` — the actor's root-motion switch (Task 33 Part D). Another
            // action word, not a global called "root motion", so it goes to the action parser (which
            // also owns the friendly warning for a bare `set root motion`).
            if (words.Count >= 3 && words[1].Type == TokenType.Word && words[1].Text == "root" &&
                words[2].Type == TokenType.Word && words[2].Text == "motion")
            {
                var rootMotionRaw = new RawActionNode { Line = line.Line };
                rootMotionRaw.Words.AddRange(words);
                return rootMotionRaw;
            }
            // `set anim speed to <n>` — animation playback speed (Task 33 Part A). An action word,
            // not a global variable called "anim speed", so it goes to the action parser.
            if (words.Count >= 3 && words[1].Type == TokenType.Word && words[1].Text == "anim" &&
                words[2].Type == TokenType.Word && words[2].Text == "speed")
            {
                var animSpeedRaw = new RawActionNode { Line = line.Line };
                animSpeedRaw.Words.AddRange(words);
                return animSpeedRaw;
            }
            // `set music volume to 0.4`, `set sound volume to 0.7`, `set master volume to 0.8`
            // — the audio volume groups (Task 31). They are action words, not a global called
            // "music volume", so they go to the raw action parser.
            if (words.Count >= 4 && words[1].Type == TokenType.Word && words[2].Type == TokenType.Word &&
                words[2].Text == "volume" &&
                (words[1].Text == "music" || words[1].Text == "sound" || words[1].Text == "master"))
            {
                var volumeRaw = new RawActionNode { Line = line.Line };
                volumeRaw.Words.AddRange(words);
                return volumeRaw;
            }
            if (words.Count > 2 && words[1].Type == TokenType.Word && words[1].Text == "text" &&
                words[2].Type == TokenType.Word && words[2].Text == "of")
                return ParseSetText(line);
            if (words.Count > 2 && words[1].Type == TokenType.Word && words[1].Text == "tooltip" &&
                words[2].Type == TokenType.Word && words[2].Text == "of")
                return ParseSetTooltip(line);
            // `set build progress to <n>` / `set build progress of <building> to <n>`
            // — RTS construction progress (Task 18 Part C).
            if (words.Count >= 3 && words[1].Type == TokenType.Word && words[1].Text == "build" &&
                words[2].Type == TokenType.Word && words[2].Text == "time")
                return ParseSetBuildTime(line);
            if (words.Count >= 3 && words[1].Type == TokenType.Word && words[1].Text == "build" &&
                words[2].Type == TokenType.Word && words[2].Text == "progress")
            {
                if (words.Count >= 5 && words[3].Type == TokenType.Word && words[3].Text == "to")
                {
                    var buildNode = new SetBuildProgressNode { Line = line.Line };
                    int idx = 4;
                    buildNode.Value = ReadValue(words, ref idx, line.Line);
                    CheckEndOfLine(words, idx, line.Line, "set build progress to <n>");
                    return buildNode;
                }
                if (words.Count >= 7 && words[3].Type == TokenType.Word && words[3].Text == "of")
                {
                    int progressToIndex = -1;
                    for (int i = 4; i < words.Count; i++)
                    {
                        if (words[i].Type == TokenType.Word && words[i].Text == "to")
                        {
                            progressToIndex = i;
                            break;
                        }
                    }
                    if (progressToIndex > 4)
                    {
                        var buildNode = new SetBuildProgressNode
                        {
                            Line = line.Line,
                            Thing = JoinWords(words, 4, progressToIndex),
                        };
                        int idx = progressToIndex + 1;
                        buildNode.Value = ReadValue(words, ref idx, line.Line);
                        CheckEndOfLine(words, idx, line.Line, "set build progress of <building> to <n>");
                        return buildNode;
                    }
                }
                throw new ParseException(
                    "`set build progress` looks like this: `set build progress to 0` or `set build progress of Barracks to 0`",
                    line.Line);
            }
            // `set my control group to <n>` — RTS control group assignment (Task 18 Part A).
            if (words.Count >= 3 && words[1].Type == TokenType.Word && words[1].Text == "my" &&
                words[2].Type == TokenType.Word && words[2].Text == "control")
            {
                if (words.Count >= 6 && words[3].Text == "group" && words[4].Text == "to" &&
                    words[5].Type == TokenType.Number)
                {
                    var groupNode = new SetControlGroupNode { Line = line.Line, Group = (int)words[5].Number };
                    if (groupNode.Group < 0 || groupNode.Group > 9)
                        throw new ParseException("control groups are 1 to 0 (ten groups) — `set my control group to 1`", line.Line);
                    CheckEndOfLine(words, 6, line.Line, "set my control group to 1");
                    return groupNode;
                }
                // `set my control "vehicle"` / `set my control "normal"` (GTA2 §7, Part F), with an
                // optional `to` before the quoted control name.
                int modeIndex = 3;
                if (modeIndex < words.Count && words[modeIndex].Type == TokenType.Word &&
                    words[modeIndex].Text == "to")
                    modeIndex++;
                if (modeIndex < words.Count && words[modeIndex].Type == TokenType.Str)
                {
                    string rawMode = words[modeIndex].Text.Trim();
                    if (!string.Equals(rawMode, VehicleControlRule.Vehicle, StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(rawMode, VehicleControlRule.Normal, StringComparison.OrdinalIgnoreCase))
                        throw new ParseException("`set my control` takes \"vehicle\" or \"normal\" — like `set my control \"vehicle\"`", line.Line);
                    CheckEndOfLine(words, modeIndex + 1, line.Line, "set my control \"vehicle\"");
                    return new SetControlModeNode { Line = line.Line, Mode = VehicleControlRule.Normalize(rawMode) };
                }
                throw new ParseException("`set my control` looks like this: `set my control \"vehicle\"`, `set my control \"normal\"` or `set my control group to 1`", line.Line);
            }
            // `set weapon to "Pistol"` — Task 16 Part C. This is the current weapon, not a
            // global variable called "weapon", so it gets its own statement.
            if (words.Count >= 2 && words[1].Type == TokenType.Word && words[1].Text == "weapon")
            {
                if (words.Count < 4 || words[2].Type != TokenType.Word || words[2].Text != "to")
                    throw new ParseException("`set weapon` looks like this: `set weapon to \"Pistol\"`", line.Line);
                var weaponNode = new SetWeaponNode { Line = line.Line };
                int weaponIndex = 3;
                weaponNode.Value = ReadValue(words, ref weaponIndex, line.Line);
                CheckEndOfLine(words, weaponIndex, line.Line, "set weapon to \"Pistol\"");
                return weaponNode;
            }
            // `set ammo Pistol to 12` — that weapon's ammo count on the acting actor.
            if (words.Count >= 2 && words[1].Type == TokenType.Word && words[1].Text == "ammo")
            {
                var ammoNode = new SetAmmoNode { Line = line.Line };
                int ammoIndex = 2;
                if (!TryReadWeaponName(words, ref ammoIndex, out string ammoWeapon, out string ammoVariable) ||
                    ammoIndex >= words.Count || words[ammoIndex].Type != TokenType.Word ||
                    words[ammoIndex].Text != "to")
                    throw new ParseException("`set ammo` looks like this: `set ammo Pistol to 12`", line.Line);
                ammoNode.Weapon = ammoWeapon;
                ammoNode.WeaponVariable = ammoVariable;
                ammoIndex++;
                ammoNode.Value = ReadValue(words, ref ammoIndex, line.Line);
                CheckEndOfLine(words, ammoIndex, line.Line, "set ammo Pistol to 12");
                return ammoNode;
            }
            // `set level to <n>` — level progression (Task 16 Part G). The current level is
            // runtime state, not a global variable called "level".
            if (words.Count >= 2 && words[1].Type == TokenType.Word && words[1].Text == "level")
            {
                var levelRaw = new RawActionNode { Line = line.Line };
                levelRaw.Words.AddRange(words);
                return levelRaw;
            }
            // `set light intensity/color/range to <value>` — handled as a raw action word.
            if (words.Count >= 2 && words[1].Type == TokenType.Word && words[1].Text == "light")
            {
                var raw = new RawActionNode { Line = line.Line };
                raw.Words.AddRange(words);
                return raw;
            }
            // `set button <thing> enabled/disabled`.
            if (words.Count >= 4 && words[1].Type == TokenType.Word && words[1].Text == "button" &&
                words[2].Type == TokenType.Word)
            {
                string buttonThing = words[2].Text;
                if (words[3].Text == "enabled")
                {
                    CheckEndOfLine(words, 4, line.Line, "set button <thing> enabled");
                    return new SetButtonEnabledNode { Line = line.Line, Thing = buttonThing, Enabled = true };
                }
                if (words[3].Text == "disabled")
                {
                    CheckEndOfLine(words, 4, line.Line, "set button <thing> disabled");
                    return new SetButtonEnabledNode { Line = line.Line, Thing = buttonThing, Enabled = false };
                }
            }
            // `set button <thing> text to <value>` — a Button is a Label, so this reuses SetTextNode.
            if (words.Count >= 6 && words[1].Type == TokenType.Word && words[1].Text == "button" &&
                words[2].Type == TokenType.Word &&
                words[3].Type == TokenType.Word && words[3].Text == "text" &&
                words[4].Type == TokenType.Word && words[4].Text == "to")
            {
                var textNode = new SetTextNode { Line = line.Line, Target = words[2].Text };
                int idx = 5;
                textNode.Value = ReadValue(words, ref idx, line.Line);
                CheckEndOfLine(words, idx, line.Line, $"set button {textNode.Target} text to <value>");
                return textNode;
            }
            // `set image of <thing> to <sprite>`.
            if (words.Count >= 6 && words[1].Type == TokenType.Word && words[1].Text == "image" &&
                words[2].Type == TokenType.Word && words[2].Text == "of" &&
                words[3].Type == TokenType.Word &&
                words[4].Type == TokenType.Word && words[4].Text == "to")
            {
                var imgNode = new SetImageBrushNode { Line = line.Line, Thing = words[3].Text };
                int idx = 5;
                var value = ReadValue(words, ref idx, line.Line);
                imgNode.Sprite = value is TextValue tv ? tv.Text : Values.Describe(value);
                CheckEndOfLine(words, idx, line.Line, $"set image of {imgNode.Thing} to <sprite>");
                return imgNode;
            }
            // `set portrait of <thing> to "<sprite>"` — dialogue portrait (Task 35 Part B). It goes
            // to its own node so the sprite keeps the `set image` resolver and the speaker label
            // stays a separate word.
            if (words.Count >= 2 && words[1].Type == TokenType.Word && words[1].Text == "portrait")
                return ParseSetPortrait(line);
            // `set speaker to "<name>"` — the name goes into its own label (Task 35 Part B).
            if (words.Count >= 2 && words[1].Type == TokenType.Word && words[1].Text == "speaker")
            {
                var speakerNode = new SetSpeakerNode { Line = line.Line };
                if (words.Count < 4 || words[2].Type != TokenType.Word || words[2].Text != "to")
                    throw new ParseException("a `set speaker` line joins the name with `to` — `set speaker to \"Innkeeper\"`", line.Line);
                int speakerIndex = 3;
                speakerNode.Value = ReadValue(words, ref speakerIndex, line.Line);
                CheckEndOfLine(words, speakerIndex, line.Line, "set speaker to \"<name>\"");
                return speakerNode;
            }
            // `set color of <thing> to <color>`.
            if (words.Count >= 6 && words[1].Type == TokenType.Word && words[1].Text == "color" &&
                words[2].Type == TokenType.Word && words[2].Text == "of" &&
                words[3].Type == TokenType.Word &&
                words[4].Type == TokenType.Word && words[4].Text == "to")
            {
                var colorNode = new SetControlColorNode { Line = line.Line, Thing = words[3].Text };
                int idx = 5;
                var value = ReadValue(words, ref idx, line.Line);
                colorNode.Color = value is TextValue cv ? cv.Text : Values.Describe(value);
                CheckEndOfLine(words, idx, line.Line, $"set color of {colorNode.Thing} to <color>");
                return colorNode;
            }
            // `set progress of <thing> to <value>` (0-1 or 0-100).
            if (words.Count >= 6 && words[1].Type == TokenType.Word && words[1].Text == "progress" &&
                words[2].Type == TokenType.Word && words[2].Text == "of" &&
                words[3].Type == TokenType.Word &&
                words[4].Type == TokenType.Word && words[4].Text == "to")
            {
                var progressNode = new SetProgressNode { Line = line.Line, Thing = words[3].Text };
                int idx = 5;
                progressNode.Value = ReadValue(words, ref idx, line.Line);
                CheckEndOfLine(words, idx, line.Line, $"set progress of {progressNode.Thing} to <value>");
                return progressNode;
            }
            // `set slider <thing> to <value>` (0-1 or 0-100).
            if (words.Count >= 5 && words[1].Type == TokenType.Word && words[1].Text == "slider" &&
                words[2].Type == TokenType.Word &&
                words[3].Type == TokenType.Word && words[3].Text == "to")
            {
                var sliderNode = new SetSliderNode { Line = line.Line, Thing = words[2].Text };
                int idx = 4;
                sliderNode.Value = ReadValue(words, ref idx, line.Line);
                CheckEndOfLine(words, idx, line.Line, $"set slider {sliderNode.Thing} to <value>");
                return sliderNode;
            }
            // `set time scale to <value>` — handled as a raw action word.
            if (words.Count >= 2 && words[1].Type == TokenType.Word && words[1].Text == "time" &&
                words[2].Type == TokenType.Word && words[2].Text == "scale")
            {
                var raw = new RawActionNode { Line = line.Line };
                raw.Words.AddRange(words);
                return raw;
            }
            // `set look sensitivity to <n>` / `set look invert x|y to true|false` — the first-person
            // look feel words (FPS Phase 1, 62f), handled as raw action words like `set time scale`
            // so the ordinary `set <name> to <value>` variable write below stays untouched.
            if (words.Count >= 4 && words[1].Type == TokenType.Word && words[1].Text == "look" &&
                words[2].Type == TokenType.Word &&
                (words[2].Text == "sensitivity" || words[2].Text == "invert"))
            {
                var lookRaw = new RawActionNode { Line = line.Line };
                lookRaw.Words.AddRange(words);
                return lookRaw;
            }
            // `set rally point to <target>` — an RTS order action (Task 18 Part E), parsed by
            // ActionWords rather than as a variable called "rally".
            if (words.Count >= 5 && words[1].Type == TokenType.Word && words[1].Text == "rally" &&
                words[2].Type == TokenType.Word && words[2].Text == "point" &&
                words[3].Type == TokenType.Word && words[3].Text == "to")
            {
                var raw = new RawActionNode { Line = line.Line };
                raw.Words.AddRange(words);
                return raw;
            }
            // `set visibility to <radius>` — RTS fog of war (Task 18 Part F), also parsed by
            // ActionWords rather than as a variable called "visibility".
            // `set anim float|bool|integer|trigger "<name>" …` (58a) is an action word too: the
            // runtime parses its own shapes, so `anim` must not be read as a variable name.
            if (words.Count >= 4 && words[1].Type == TokenType.Word && words[1].Text == "anim" &&
                words[2].Type == TokenType.Word && AnimParams.KindOfWord(words[2].Text) != AnimParamKind.Unknown)
            {
                var raw = new RawActionNode { Line = line.Line };
                raw.Words.AddRange(words);
                return raw;
            }
            // `set local <name> to <value>` (round 2 §9.2) — the event-scoped scratch write, parsed
            // by ActionWords rather than as a variable called "local <name>". The name may be
            // several words, so the escape only needs a `to` somewhere after `local`.
            if (words.Count >= 4 && words[1].Type == TokenType.Word && words[1].Text == "local")
            {
                bool hasTo = false;
                for (int i = 2; i < words.Count; i++)
                {
                    if (words[i].Text == "to")
                    {
                        hasTo = true;
                        break;
                    }
                }
                if (hasTo)
                {
                    var raw = new RawActionNode { Line = line.Line };
                    raw.Words.AddRange(words);
                    return raw;
                }
            }
            // `set best score to <var>` (round 2 §10.3) — the gated high-score write, parsed by
            // ActionWords rather than as a variable called "best score".
            if (words.Count >= 4 && words[1].Type == TokenType.Word && words[1].Text == "best" &&
                words[2].Type == TokenType.Word && words[2].Text == "score" &&
                words[3].Type == TokenType.Word && words[3].Text == "to")
            {
                var raw = new RawActionNode { Line = line.Line };
                raw.Words.AddRange(words);
                return raw;
            }
            if (words.Count >= 4 && words[1].Type == TokenType.Word && words[1].Text == "visibility" &&
                words[2].Type == TokenType.Word && words[2].Text == "to")
            {
                var raw = new RawActionNode { Line = line.Line };
                raw.Words.AddRange(words);
                return raw;
            }
            var node = new SetNode { Line = line.Line };
            int index = 1;
            // Split value punctuation first so a bracketed table target like `Respect["Zaibatsu"]`
            // has its `[` and `]` as separate tokens (GTA2 language upgrade 1 follow-up).
            SplitValuePunctuation(words, index);
            // `set variable named <name> to <value>` / `set my variable named <name> to <value>`
            // — write a variable whose name comes from text (GTA2 language upgrade 8).
            if (DynamicNames.TryReadPrefix(words, ref index, words.Count, out string namedSetOwner))
            {
                if (index >= words.Count)
                    throw new ParseException("`set variable named` needs a name after it \u2014 like `set variable named my StatName to 5`", line.Line);
                ValueNode setNamedName = ReadValue(words, ref index, line.Line);
                if (index >= words.Count || words[index].Type != TokenType.Word || words[index].Text != "to")
                    throw new ParseException("a `set variable named` line joins the name and the value with `to` \u2014 `set variable named my StatName to 5`", line.Line);
                index++;
                var setNamedNode = new SetVariableNamedNode { Line = line.Line, Owner = namedSetOwner, Name = setNamedName };
                setNamedNode.Value = ReadExpressionValue(words, ref index, line.Line);
                CheckEndOfLine(words, index, line.Line,
                    namedSetOwner == "my" ? "set my variable named <name> to <value>" : "set variable named <name> to <value>");
                return setNamedNode;
            }
            // `set Respect["Zaibatsu"] to 10` / `set my Respect[...] to ...` — bracket sugar for a
            // keyed table write (GTA2 language upgrade 1 follow-up).
            {
                int bracketIndex = index;
                if (TableValues.TryReadTableRef(words, ref bracketIndex, words.Count,
                        out VariableValue bracketTable, out string bracketTableError) &&
                    bracketIndex < words.Count && words[bracketIndex].Type == TokenType.Word &&
                    words[bracketIndex].Text == "[")
                {
                    if (!TableValues.TryReadBracketKey(words, ref bracketIndex, words.Count,
                            out ValueNode bracketKey, out string bracketKeyError))
                        throw new ParseException(bracketKeyError, line.Line);
                    if (bracketIndex >= words.Count || words[bracketIndex].Type != TokenType.Word ||
                        words[bracketIndex].Text != "to")
                        throw new ParseException("a bracketed table write joins the key and the value with `to` — `set Respect[\"Zaibatsu\"] to 10`", line.Line);
                    bracketIndex++;
                    var bracketNode = new SetTableKeyNode { Line = line.Line, Target = bracketTable, Key = bracketKey };
                    bracketNode.Value = ReadExpressionValue(words, ref bracketIndex, line.Line);
                    CheckEndOfLine(words, bracketIndex, line.Line, bracketTable.Owner.Length == 0
                        ? $"set {bracketTable.Name}[\"<key>\"] to <value>"
                        : $"set my {bracketTable.Name}[\"<key>\"] to <value>");
                    return bracketNode;
                }
                if (bracketTableError != null)
                {
                    int scanBracket = index;
                    if (scanBracket < words.Count && words[scanBracket].Type == TokenType.Word &&
                        (words[scanBracket].Text == "my" || words[scanBracket].Text == "me" ||
                         words[scanBracket].Text == "global" || words[scanBracket].Text == "other's"))
                        scanBracket++;
                    if (scanBracket + 1 < words.Count && words[scanBracket + 1].Type == TokenType.Word &&
                        words[scanBracket + 1].Text == "[")
                        throw new ParseException(bracketTableError, line.Line);
                }
            }
            // `set Supply Used to 5` / `set Minerals to 500`: resources may be multiword.
            if (TryReadResourcePrefix(words, index, "to", out VariableValue resourceTarget, out int toIndex))
            {
                node.Target = resourceTarget;
                index = toIndex;
            }
            else
            {
                node.Target = ReadVariable(words, ref index, line.Line, "`set`");
            }
            // `set <var> key <key> to <value>` — a keyed table write (GTA2 language upgrade 1).
            if (index < words.Count && words[index].Type == TokenType.Word && words[index].Text == "key")
            {
                index++;
                if (!TableValues.TryReadKeyOperand(words, ref index, words.Count, out ValueNode tableKey, out string tableKeyError))
                    throw new ParseException(tableKeyError, line.Line);
                if (index >= words.Count || words[index].Type != TokenType.Word || words[index].Text != "to")
                    throw new ParseException("a `set … key` line joins the key and the value with `to` — `set Respect key \"Zaibatsu\" to 10`", line.Line);
                index++;
                var tableNode = new SetTableKeyNode { Line = line.Line, Target = node.Target, Key = tableKey };
                tableNode.Value = ReadExpressionValue(words, ref index, line.Line);
                CheckEndOfLine(words, index, line.Line, node.Target.Owner.Length == 0
                    ? $"set {node.Target.Name} key <key> to <value>"
                    : $"set my {node.Target.Name} key <key> to <value>");
                return tableNode;
            }
            if (index >= words.Count || words[index].Type != TokenType.Word || words[index].Text != "to")
                throw new ParseException("a `set` line joins a variable and a value with `to` — `set Score to 0`", line.Line);
            index++;
            node.Value = ReadValue(words, ref index, line.Line);
            // Task 29 Part A: up to three operators on one `set` line. One operator keeps the
            // older SetNode.Op/Right shape, so every sheet written before this already reads
            // exactly as it did; two or three collect into an ExpressionValue, which the
            // runtime folds with `* /` before `+ -` (see Expressions.Fold).
            var extraOps = new List<char>();
            var extraValues = new List<ValueNode>();
            while (index < words.Count && words[index].Type == TokenType.Word &&
                   words[index].Text.Length == 1 && Array.IndexOf(MathOps, words[index].Text) >= 0)
            {
                if (extraOps.Count >= MaxSetOperators)
                {
                    string firstPart = Values.Describe(node.Value) + " " + extraOps[0] + " " +
                                       Values.Describe(extraValues[0]);
                    throw new ParseException(
                        $"this line does {extraOps.Count + 1} calculations and I can read " +
                        $"{MaxSetOperators} — split it in two: work out the first part on the " +
                        $"line above, like `set running to {firstPart}`, then use `running` here",
                        words[index].Line);
                }
                extraOps.Add(words[index].Text[0]);
                index++;
                extraValues.Add(ReadValue(words, ref index, line.Line));
            }
            if (extraOps.Count == 1)
            {
                node.Op = extraOps[0];
                node.Right = extraValues[0];
            }
            else if (extraOps.Count > 1)
            {
                var expression = new ExpressionValue { Line = line.Line };
                expression.Parts.Add(node.Value);
                expression.Parts.AddRange(extraValues);
                expression.Ops.AddRange(extraOps);
                node.Value = expression;
            }
            CheckEndOfLine(words, index, line.Line, node.Target.Owner.Length == 0
                ? $"set {node.Target.Name} to <value>"
                : $"set my {node.Target.Name} to <value>");
            return node;
        }

        /// <summary>
        /// Reads <c>clear &lt;table&gt;</c> / <c>clear my &lt;table&gt;</c> (GTA2 language upgrade 1).
        /// Returns null when the line is not that shape, so <c>clear orders</c> and the list and
        /// grid forms keep their own paths.
        /// </summary>
        private StatementNode TryParseClearTable(BodyLineNode line)
        {
            var words = line.Words;
            string owner = "";
            int nameIndex = 1;
            if (words.Count == 3 && words[1].Type == TokenType.Word &&
                (words[1].Text == "my" || words[1].Text == "me" || words[1].Text == "global"))
            {
                owner = words[1].Text == "global" ? "" : "my";
                nameIndex = 2;
            }
            if (words.Count != nameIndex + 1 || words[nameIndex].Type != TokenType.Word)
                return null;
            string name = words[nameIndex].Text;
            if (owner.Length == 0 && (name.Length == 0 || !char.IsUpper(name[0])))
                return null;
            if (name == "key" || name == "of")
                return null;
            return new ClearTableNode
            {
                Line = line.Line,
                Target = new VariableValue { Line = words[nameIndex].Line, Owner = owner, Name = name },
            };
        }

        /// <summary><c>set build time to &lt;n&gt; [seconds]</c> and the optional
        /// <c>set build time of &lt;building&gt; to &lt;n&gt; [seconds]</c> — RTS
        /// production timing (Task 18 Part D).</summary>
        private StatementNode ParseSetBuildTime(BodyLineNode line)
        {
            var words = line.Words;
            int toIndex = -1;
            for (int i = 3; i < words.Count; i++)
            {
                if (words[i].Type == TokenType.Word && words[i].Text == "to")
                {
                    toIndex = i;
                    break;
                }
            }
            if (toIndex < 3 || toIndex == 4 || toIndex + 1 >= words.Count)
                throw new ParseException(
                    "`set build time` looks like this: `set build time to 10 seconds` or `set build time of Barracks to 10 seconds`",
                    line.Line);

            var node = new SetBuildTimeNode { Line = line.Line };
            if (toIndex > 4)
            {
                if (words[3].Type != TokenType.Word || words[3].Text != "of")
                    throw new ParseException(
                        "`set build time` looks like this: `set build time to 10 seconds` or `set build time of Barracks to 10 seconds`",
                        line.Line);
                node.Thing = JoinWords(words, 4, toIndex);
            }

            int index = toIndex + 1;
            node.Value = ReadValue(words, ref index, line.Line);
            if (index < words.Count && words[index].Type == TokenType.Word && words[index].Text == "seconds")
                index++;
            CheckEndOfLine(words, index, line.Line, node.Thing.Length == 0
                ? "set build time to 10 seconds"
                : $"set build time of {node.Thing} to 10 seconds");
            return node;
        }

        private SetTextNode ParseSetText(BodyLineNode line)
        {
            var words = line.Words;
            var node = new SetTextNode { Line = line.Line };
            int index = 3;
            if (index >= words.Count || words[index].Type != TokenType.Word)
                throw new ParseException("after `set text of` comes the name of the thing — `set text of ScoreLabel to Score`", line.Line);
            node.Target = words[index].Text;
            index++;
            if (index >= words.Count || words[index].Type != TokenType.Word || words[index].Text != "to")
                throw new ParseException("a `set text of` line joins the thing and the value with `to` — `set text of ScoreLabel to Score`", line.Line);
            index++;
            node.Value = ReadValue(words, ref index, line.Line);
            CheckEndOfLine(words, index, line.Line, $"set text of {node.Target} to <value>");
            return node;
        }

        /// <summary>
        /// <c>set tooltip of &lt;thing&gt; to &lt;value&gt;</c> — hover text on a UI control
        /// (Task 34 Part D). The value is evaluated like any other, so a tooltip can come from a
        /// variable; an empty text clears the tip.
        /// </summary>
        private SetTooltipNode ParseSetTooltip(BodyLineNode line)
        {
            var words = line.Words;
            var node = new SetTooltipNode { Line = line.Line };
            int index = 3;
            if (index >= words.Count || words[index].Type != TokenType.Word)
                throw new ParseException("after `set tooltip of` comes the name of the thing — `set tooltip of SwordSlot to \"12 damage\"`", line.Line);
            node.Thing = words[index].Text;
            index++;
            if (index >= words.Count || words[index].Type != TokenType.Word || words[index].Text != "to")
                throw new ParseException("a `set tooltip of` line joins the thing and the text with `to` — `set tooltip of SwordSlot to \"12 damage\"`", line.Line);
            index++;
            node.Value = ReadValue(words, ref index, line.Line);
            CheckEndOfLine(words, index, line.Line, $"set tooltip of {node.Thing} to <value>");
            return node;
        }

        /// <summary>
        /// <c>add to backlog "&lt;text&gt;"</c> — Task 35 Part D. The line is kept as written; the
        /// bridge fills the scene's newest row labels with the history.
        /// </summary>
        private StatementNode ParseAddListRow(BodyLineNode line)
        {
            var words = line.Words;
            const string shape = "add row to list QuestList with \"Find the key\"";
            if (words.Count < 6 || words[2].Type != TokenType.Word || words[2].Text != "to" ||
                words[3].Type != TokenType.Word || words[3].Text != "list" ||
                words[4].Type != TokenType.Word || words[5].Type != TokenType.Word || words[5].Text != "with")
                throw new ParseException($"`add row` looks like this: `{shape}`", line.Line);
            var node = new AddListRowNode { Line = line.Line, Thing = words[4].Text };
            int index = 6;
            if (index >= words.Count)
                throw new ParseException($"`add row to list {node.Thing}` needs the value after `with` — `{shape}`", line.Line);
            node.Value = ReadValue(words, ref index, line.Line);
            CheckEndOfLine(words, index, line.Line, $"add row to list {node.Thing} with <value>");
            return node;
        }

        private StatementNode ParseSetListRow(BodyLineNode line)
        {
            var words = line.Words;
            const string shape = "set row 1 of list QuestList to my Quest";
            if (words.Count < 7 || words[2].Type != TokenType.Number ||
                words[3].Type != TokenType.Word || words[3].Text != "of" ||
                words[4].Type != TokenType.Word || words[4].Text != "list" ||
                words[5].Type != TokenType.Word || words[6].Type != TokenType.Word || words[6].Text != "to")
                throw new ParseException($"`set row` looks like this: `{shape}`", line.Line);
            int number = (int)words[2].Number;
            if (number < 1 || words[2].Number != number)
                throw new ParseException($"rows are numbered from 1 — `set row 1 of list {words[5].Text} to my Quest`", line.Line);
            var node = new SetListRowNode { Line = line.Line, Thing = words[5].Text, Index = number };
            int index = 7;
            if (index >= words.Count)
                throw new ParseException($"`set row {number} of list {node.Thing}` needs the value after `to`", line.Line);
            node.Value = ReadValue(words, ref index, line.Line);
            CheckEndOfLine(words, index, line.Line, $"set row {number} of list {node.Thing} to <value>");
            return node;
        }

        private StatementNode ParseSetGridSlot(BodyLineNode line)
        {
            var words = line.Words;
            const string shape = "set slot 1 of grid BagGrid to Sword";
            if (words.Count < 7 || words[2].Type != TokenType.Number ||
                words[3].Type != TokenType.Word || words[3].Text != "of" ||
                words[4].Type != TokenType.Word || words[4].Text != "grid" ||
                words[5].Type != TokenType.Word)
                throw new ParseException($"`set slot` looks like this: `{shape}` or `set slot 3 of grid BagGrid empty`", line.Line);
            int number = (int)words[2].Number;
            if (number < 1 || words[2].Number != number)
                throw new ParseException($"slots are numbered from 1 — `set slot 1 of grid {words[5].Text} to Sword`", line.Line);
            if (words[6].Type == TokenType.Word && words[6].Text == "empty")
            {
                CheckEndOfLine(words, 7, line.Line, $"set slot {number} of grid {words[5].Text} empty");
                return new SetGridSlotNode { Line = line.Line, Thing = words[5].Text, Index = number, IsEmpty = true };
            }
            if (words[6].Type != TokenType.Word || words[6].Text != "to")
                throw new ParseException($"`set slot` joins the item with `to`, or clears it with `empty` — `{shape}`", line.Line);
            var node = new SetGridSlotNode { Line = line.Line, Thing = words[5].Text, Index = number };
            int index = 7;
            if (index >= words.Count)
                throw new ParseException($"`set slot {number} of grid {node.Thing}` needs the item after `to`", line.Line);
            node.Value = ReadValue(words, ref index, line.Line);
            CheckEndOfLine(words, index, line.Line, $"set slot {number} of grid {node.Thing} to <value>");
            return node;
        }

        private StatementNode ParseFillGrid(BodyLineNode line)
        {
            var words = line.Words;
            const string shape = "fill grid BagGrid from my bag";
            if (words.Count != 6 || words[2].Type != TokenType.Word ||
                words[3].Type != TokenType.Word || words[3].Text != "from" ||
                words[4].Type != TokenType.Word || words[4].Text != "my" ||
                words[5].Type != TokenType.Word || words[5].Text != "bag")
                throw new ParseException($"`fill grid` looks like this: `{shape}`", line.Line);
            CheckEndOfLine(words, 6, line.Line, shape);
            return new FillGridNode { Line = line.Line, Thing = words[2].Text };
        }

        /// <summary><c>hold inventory slot 3</c>: names the cell a move starts from. The slot may
        /// also be a value (`hold inventory slot my ClickedSlotIndex`) for wildcard blocks.</summary>
        private StatementNode ParseHoldInventory(BodyLineNode line)
        {
            var words = line.Words;
            const string shape = "hold inventory slot 3";
            if (words.Count < 4 || words[2].Type != TokenType.Word || words[2].Text != "slot")
                throw new ParseException($"`hold` looks like this: `{shape}`", line.Line);
            if (words[3].Type != TokenType.Number)
            {
                int index = 3;
                ValueNode value = ReadValue(words, ref index, line.Line);
                if (index != words.Count)
                    throw new ParseException($"`hold` looks like this: `{shape}`", line.Line);
                return new HoldInventoryNode { Line = line.Line, SlotValue = value };
            }
            if (words.Count != 4)
                throw new ParseException($"`hold` looks like this: `{shape}`", line.Line);
            int slot = (int)System.Math.Round(words[3].Number);
            if (slot < 1)
                throw new ParseException(
                    "inventory slots are numbered from 1 — `hold inventory slot 3`", line.Line);
            CheckEndOfLine(words, 4, line.Line, shape);
            return new HoldInventoryNode { Line = line.Line, Slot = slot };
        }

        /// <summary><c>move held item to slot 9</c>: the second click of a click-then-click move.
        /// The slot may also be a value (`move held item to slot my ClickedSlotIndex`).</summary>
        private StatementNode ParseMoveHeldItem(BodyLineNode line)
        {
            var words = line.Words;
            const string shape = "move held item to slot 9";
            if (words.Count < 6 || words[2].Type != TokenType.Word || words[2].Text != "item" ||
                words[3].Type != TokenType.Word || words[3].Text != "to" ||
                words[4].Type != TokenType.Word || words[4].Text != "slot")
                throw new ParseException($"`move held` looks like this: `{shape}`", line.Line);
            if (words[5].Type != TokenType.Number)
            {
                int index = 5;
                ValueNode value = ReadValue(words, ref index, line.Line);
                if (index != words.Count)
                    throw new ParseException($"`move held` looks like this: `{shape}`", line.Line);
                return new MoveHeldItemNode { Line = line.Line, SlotValue = value };
            }
            if (words.Count != 6)
                throw new ParseException($"`move held` looks like this: `{shape}`", line.Line);
            int slot = (int)System.Math.Round(words[5].Number);
            if (slot < 1)
                throw new ParseException(
                    "inventory slots are numbered from 1 — `move held item to slot 9`", line.Line);
            CheckEndOfLine(words, 6, line.Line, shape);
            return new MoveHeldItemNode { Line = line.Line, Slot = slot };
        }

        /// <summary>
        /// <c>buy Sword</c> / <c>buy Sword for 120 credits</c> / <c>sell Sword</c> (Task_FPS Phase
        /// 6 Part D). The item must be one word, and `for` may be followed by the number alone or
        /// by `credits`, so both reads of the same line work. The price is a literal, not a
        /// variable: a price that changes with the world belongs in `VendorData.events`.
        /// </summary>
        private StatementNode ParseTrade(BodyLineNode line, bool buying)
        {
            var words = line.Words;
            string verb = buying ? "buy" : "sell";
            string shape = verb + " Sword for 120 credits";
            if (words.Count < 2 || words[1].Type != TokenType.Word)
                throw new ParseException($"`{verb}` needs the item — `{shape}`", line.Line);
            string thing = words[1].Text;
            int index = 2;
            bool hasPrice = false;
            double price = 0;
            if (index < words.Count)
            {
                if (words[index].Type != TokenType.Word || words[index].Text != "for")
                    throw new ParseException($"`{verb}` looks like this: `{shape}`", line.Line);
                index++;
                if (index >= words.Count || words[index].Type != TokenType.Number)
                    throw new ParseException($"`for` takes a price — `{shape}`", line.Line);
                price = words[index].Number;
                if (price < 0)
                    throw new ParseException($"a price is zero or more — `{shape}`", line.Line);
                index++;
                if (index < words.Count)
                {
                    if (words[index].Type != TokenType.Word || words[index].Text != "credits")
                        throw new ParseException($"`for` takes a price in credits — `{shape}`", line.Line);
                    index++;
                }
                hasPrice = true;
            }
            CheckEndOfLine(words, index, line.Line, shape);
            if (buying)
                return new BuyNode { Line = line.Line, Thing = thing, HasPrice = hasPrice, Price = price };
            return new SellNode { Line = line.Line, Thing = thing, HasPrice = hasPrice, Price = price };
        }

        /// <summary>
        /// <c>combine Ring with Amulet</c> / <c>combine Ring with Amulet into Crate</c> (Task_FPS
        /// Phase 6 Part E). Both ingredients are one word, like every item name; `into` only says
        /// which result the author meant, so the line can confirm a recipe but never invent one.
        /// An ingredient may also be a value (`combine my First with my Second`) so a staging
        /// panel can combine what the player picked without naming items in the sheet.
        /// </summary>
        private StatementNode ParseCombine(BodyLineNode line)
        {
            var words = line.Words;
            const string shape = "combine Ring with Amulet into Crate";
            int index = 1;
            var node = new CombineNode { Line = line.Line };
            if (!TryReadCombineOperand(words, ref index, out ValueNode firstValue, out string first))
                throw new ParseException($"`combine` needs the first item — `{shape}`", line.Line);
            node.First = first;
            node.FirstValue = firstValue;
            if (index >= words.Count || words[index].Type != TokenType.Word ||
                words[index].Text != "with")
                throw new ParseException(
                    $"`combine` reads `combine <thing> with <thing>` — `{shape}`", line.Line);
            index++;
            if (!TryReadCombineOperand(words, ref index, out ValueNode secondValue, out string second))
                throw new ParseException($"`with` needs the second item — `{shape}`", line.Line);
            node.Second = second;
            node.SecondValue = secondValue;
            if (index < words.Count)
            {
                if (words[index].Type != TokenType.Word || words[index].Text != "into")
                    throw new ParseException($"`combine` looks like this: `{shape}`", line.Line);
                index++;
                if (index >= words.Count || words[index].Type != TokenType.Word)
                    throw new ParseException($"`into` needs the result — `{shape}`", line.Line);
                node.HasTarget = true;
                node.Target = words[index].Text;
                index++;
            }
            CheckEndOfLine(words, index, line.Line, shape);
            return node;
        }

        /// <summary>One combine ingredient: a literal item word, or `my &lt;Var&gt;` / `other's
        /// &lt;Var&gt;` read as a variable when the line runs.</summary>
        private static bool TryReadCombineOperand(List<Token> words, ref int index,
            out ValueNode value, out string literal)
        {
            value = null;
            literal = "";
            if (index >= words.Count || words[index].Type != TokenType.Word)
                return false;
            string head = words[index].Text;
            int line = words[index].Line;
            if ((head == "my" || head == "other's") && index + 1 < words.Count &&
                words[index + 1].Type == TokenType.Word)
            {
                value = new VariableValue
                {
                    Line = line,
                    Owner = head == "my" ? "my" : "other",
                    Name = words[index + 1].Text,
                };
                index += 2;
                return true;
            }
            literal = head;
            index++;
            return true;
        }

        private StatementNode ParseFillList(BodyLineNode line)
        {
            var words = line.Words;
            const string shape = "fill list BagList from my bag";
            if (words.Count != 6 || words[2].Type != TokenType.Word ||
                words[3].Type != TokenType.Word || words[3].Text != "from" ||
                words[4].Type != TokenType.Word || words[4].Text != "my" ||
                words[5].Type != TokenType.Word || words[5].Text != "bag")
                throw new ParseException($"`fill list` looks like this: `{shape}`", line.Line);
            CheckEndOfLine(words, 6, line.Line, shape);
            return new FillListNode { Line = line.Line, Thing = words[2].Text };
        }

        private StatementNode ParseAddBacklog(BodyLineNode line)
        {
            var words = line.Words;
            const string shape = "add to backlog \"Innkeeper: Hello.\"";
            if (words.Count < 4 || words[3].Type != TokenType.Str)
                throw new ParseException($"`add to backlog` needs the line in quotes — `{shape}`", line.Line);
            var node = new AddBacklogNode { Line = line.Line };
            int index = 3;
            node.Value = ReadValue(words, ref index, line.Line);
            CheckEndOfLine(words, index, line.Line, "add to backlog \"<text>\"");
            return node;
        }

        /// <summary>
        /// <c>show choice "&lt;text&gt;"</c> — Task 35 Part C. The button is scene content, so the
        /// line only carries the words; the runtime finds the next slot and numbers it.
        /// </summary>
        private StatementNode ParseShowChoice(BodyLineNode line)
        {
            var words = line.Words;
            const string shape = "show choice \"I need a room.\"";
            if (words.Count < 3 || words[2].Type != TokenType.Str)
                throw new ParseException($"`show choice` needs the words on the button in quotes — `{shape}`", line.Line);
            var node = new ShowChoiceNode { Line = line.Line };
            int index = 2;
            node.Value = ReadValue(words, ref index, line.Line);
            CheckEndOfLine(words, index, line.Line, "show choice \"<text>\"");
            return node;
        }

        /// <summary>
        /// <c>set portrait of &lt;thing&gt; to "&lt;sprite&gt;"</c> — Task 35 Part B. The sprite is the
        /// same loose name <c>set image of</c> and <c>play sound</c> take (no folder, no
        /// extension, case ignored), resolved by the bridge's shared texture index.
        /// </summary>
        private StatementNode ParseSetPortrait(BodyLineNode line)
        {
            var words = line.Words;
            const string shape = "set portrait of PortraitBox to \"innkeeper\"";
            if (words.Count < 5 || words[2].Type != TokenType.Word || words[2].Text != "of" ||
                words[3].Type != TokenType.Word)
                throw new ParseException($"`set portrait` names the actor and then the sprite — `{shape}`", line.Line);
            var node = new SetPortraitNode { Line = line.Line, Thing = words[3].Text };
            int index = 4;
            if (words[index].Type != TokenType.Word || words[index].Text != "to")
                throw new ParseException($"a `set portrait` line joins the actor and the sprite with `to` — `{shape}`", line.Line);
            index++;
            if (index >= words.Count)
                throw new ParseException($"`set portrait of {node.Thing}` needs a sprite name — `{shape}`", line.Line);
            var value = ReadValue(words, ref index, line.Line);
            node.Sprite = value is TextValue text ? text.Text : Values.Describe(value);
            CheckEndOfLine(words, index, line.Line, $"set portrait of {node.Thing} to \"<sprite>\"");
            return node;
        }

        /// <summary>
        /// <c>type text "&lt;text&gt;" into &lt;thing&gt; speed &lt;n&gt;</c> — Task 35 Part A. The text and
        /// the speed both take a value, so a character sheet can type a variable line at
        /// <c>my TypeSpeed</c> as well as a quoted one.
        /// </summary>
        private StatementNode ParseTypeText(BodyLineNode line)
        {
            var words = line.Words;
            const string shape = "type text \"Hello, traveler.\" into DialogLabel speed 30";
            var node = new TypeTextNode { Line = line.Line };
            int index = 2;
            if (index >= words.Count || (words[index].Type != TokenType.Str && words[index].Type != TokenType.Word))
                throw new ParseException($"`type text` needs the words to type — `{shape}`", line.Line);
            node.Value = ReadValue(words, ref index, line.Line);
            if (index >= words.Count || words[index].Type != TokenType.Word || words[index].Text != "into")
                throw new ParseException($"a `type text` line joins the words and the label with `into` — `{shape}`", line.Line);
            index++;
            if (index >= words.Count || words[index].Type != TokenType.Word)
                throw new ParseException($"after `into` comes the name of the thing to type into — `{shape}`", line.Line);
            node.Target = words[index].Text;
            index++;
            if (index >= words.Count || words[index].Type != TokenType.Word || words[index].Text != "speed")
                throw new ParseException($"`type text` needs a speed after the label, in characters per second — `{shape}`", line.Line);
            index++;
            if (index >= words.Count)
                throw new ParseException($"after `speed` comes a number, like `{shape}`", line.Line);
            node.Speed = ReadValue(words, ref index, line.Line);
            CheckEndOfLine(words, index, line.Line, $"type text \"<text>\" into {node.Target} speed <n>");
            return node;
        }

        private StatementNode ParseSetState(BodyLineNode line)
        {
            var words = line.Words;
            // `set state chase` — changes the sheet's current state
            if (words.Count < 3 || words[2].Type != TokenType.Word)
                throw new ParseException("`set state` needs a state name, like `set state patrol`", line.Line);
            var node = new SetStateNode { Line = line.Line, State = words[2].Text };
            CheckEndOfLine(words, 3, line.Line, "set state <name>");
            return node;
        }

        private StatementNode ParseAdd(BodyLineNode line)
        {
            var words = line.Words;
            // `add to backlog "…"` — dialogue history (Task 35 Part D), not the
            // `add <value> to <variable>` statement (`backlog` is not a variable).
            if (words.Count >= 3 && words[1].Type == TokenType.Word && words[1].Text == "to" &&
                words[2].Type == TokenType.Word && words[2].Text == "backlog")
                return ParseAddBacklog(line);
            // `add row to list <thing> with <value>` — a runtime list row (Task 34 Part A),
            // not `add <value> to <variable>` with a variable called "row".
            if (words.Count >= 2 && words[1].Type == TokenType.Word && words[1].Text == "row")
                return ParseAddListRow(line);
            // `add buff "stim" to me for 8 seconds` is a buff word (Task 38c), not the
            // `add <value> to <variable>` statement.
            if (words.Count >= 2 && words[1].Type == TokenType.Word && words[1].Text == "buff")
                return ParseBuff(line, false);
            // `add order to queue` is an RTS order action (Task 18 Part E), not the
            // `add <value> to <variable>` statement.
            if (words.Count >= 2 && words[1].Type == TokenType.Word && words[1].Text == "order")
            {
                var orderRaw = new RawActionNode { Line = line.Line };
                orderRaw.Words.AddRange(words);
                return orderRaw;
            }
            // `add scene "HUD"` is an action word (additive scene load), not the
            // `add <value> to <variable>` statement — hand it to the action parser.
            if (words.Count >= 2 && words[1].Type == TokenType.Word && words[1].Text == "scene")
            {
                var raw = new RawActionNode { Line = line.Line };
                raw.Words.AddRange(words);
                return raw;
            }
            // `add -1 to ammo Pistol` — the shot cost (Task 16 Part C). Detected before the
            // generic `add` shape so `ammo <weapon>` is not read as a variable called "ammo".
            {
                int ammoTo = -1;
                for (int i = 2; i < words.Count; i++)
                {
                    if (words[i].Type == TokenType.Word && words[i].Text == "to")
                    {
                        ammoTo = i;
                        break;
                    }
                }
                if (ammoTo > 1 && ammoTo + 1 < words.Count && words[ammoTo + 1].Type == TokenType.Word &&
                    words[ammoTo + 1].Text == "ammo")
                {
                    var ammoNode = new AddAmmoNode { Line = line.Line };
                    int ammoIndex = 1;
                    ammoNode.Amount = ReadValue(words, ref ammoIndex, line.Line);
                    if (ammoNode.Amount is MathValue)
                        throw new ParseException("`add` takes one plain value — do the math in a `set` line instead", line.Line);
                    if (ammoIndex != ammoTo)
                        throw new ParseException("`add` to ammo looks like this: `add -1 to ammo Pistol`", line.Line);
                    ammoIndex = ammoTo + 2;
                    if (!TryReadWeaponName(words, ref ammoIndex, out string ammoWeapon, out string ammoVariable))
                        throw new ParseException("`add` to ammo names a weapon, like `add -1 to ammo Pistol`", line.Line);
                    ammoNode.Weapon = ammoWeapon;
                    ammoNode.WeaponVariable = ammoVariable;
                    CheckEndOfLine(words, ammoIndex, line.Line, "add -1 to ammo Pistol");
                    return ammoNode;
                }
            }
            // `add 1 to kills <enemyType>` / `add 1 to kills my Type` — level statistics
            // (Task 16 Part G). Detected before the generic `add` shape so `kills` is never
            // read as a variable.
            {
                int killsTo = -1;
                for (int i = 2; i < words.Count; i++)
                {
                    if (words[i].Type == TokenType.Word && words[i].Text == "to")
                    {
                        killsTo = i;
                        break;
                    }
                }
                if (killsTo > 1 && killsTo + 1 < words.Count && words[killsTo + 1].Type == TokenType.Word &&
                    words[killsTo + 1].Text == "kills")
                {
                    var killNode = new AddKillNode { Line = line.Line };
                    int killIndex = 1;
                    killNode.Amount = ReadValue(words, ref killIndex, line.Line);
                    if (killNode.Amount is MathValue)
                        throw new ParseException("`add` takes one plain value — do the math in a `set` line instead", line.Line);
                    if (killIndex != killsTo)
                        throw new ParseException("`add` to kills looks like this: `add 1 to kills Zombie`", line.Line);

                    int typeIndex = killsTo + 2;
                    if (typeIndex >= words.Count)
                        throw new ParseException("`add` to kills names an enemy type — `add 1 to kills Zombie` or `add 1 to kills my Type`", line.Line);
                    if (words[typeIndex].Type == TokenType.Word && words[typeIndex].Text == "my")
                    {
                        if (typeIndex + 1 >= words.Count || words[typeIndex + 1].Type != TokenType.Word)
                            throw new ParseException("`add` to kills my Type` needs the variable after `my` — `add 1 to kills my Type`", line.Line);
                        killNode.TypeVariable = words[typeIndex + 1].Text;
                        typeIndex += 2;
                    }
                    else
                    {
                        if (words[typeIndex].Type != TokenType.Word)
                            throw new ParseException("`add` to kills names an enemy type — `add 1 to kills Zombie`", line.Line);
                        killNode.EnemyType = words[typeIndex].Text;
                        typeIndex += 1;
                    }
                    CheckEndOfLine(words, typeIndex, line.Line, "add 1 to kills Zombie");
                    return killNode;
                }
            }
            // `add <value> to list <thing>` (round 2 §9.5) — the value-first spelling of
            // `add row to list <thing> with <value>` above; both append the same row.
            {
                int listTo = -1;
                for (int i = 2; i < words.Count; i++)
                {
                    if (words[i].Type == TokenType.Word && words[i].Text == "to")
                    {
                        listTo = i;
                        break;
                    }
                }
                if (listTo > 1 && listTo + 2 < words.Count && words[listTo + 1].Type == TokenType.Word &&
                    words[listTo + 1].Text == "list" && words[listTo + 2].Type == TokenType.Word)
                {
                    var listNode = new AddListRowNode { Line = line.Line, Thing = words[listTo + 2].Text };
                    int valueIndex = 1;
                    listNode.Value = ReadValue(words, ref valueIndex, line.Line);
                    if (listNode.Value is MathValue)
                        throw new ParseException("`add` takes one plain value — do the math in a `set` line instead", line.Line);
                    if (valueIndex != listTo)
                        throw new ParseException("`add` to a list looks like this: `add \"Find the key\" to list QuestList`", line.Line);
                    CheckEndOfLine(words, listTo + 3, line.Line, "add <value> to list QuestList");
                    return listNode;
                }
            }
            // `add <n> to build progress of <building>` — named RTS construction
            // progress (Task 18 Part C follow-up). Detected before the trailing-word
            // form so a building name after `of` is not read as a variable.
            if (words.Count >= 2)
            {
                int namedTo = -1;
                for (int i = 2; i < words.Count; i++)
                {
                    if (words[i].Type == TokenType.Word && words[i].Text == "to")
                    {
                        namedTo = i;
                        break;
                    }
                }
                if (namedTo > 1 && namedTo + 4 < words.Count &&
                    words[namedTo + 1].Type == TokenType.Word && words[namedTo + 1].Text == "build" &&
                    words[namedTo + 2].Type == TokenType.Word && words[namedTo + 2].Text == "progress" &&
                    words[namedTo + 3].Type == TokenType.Word && words[namedTo + 3].Text == "of")
                {
                    var namedNode = new AddBuildProgressNode
                    {
                        Line = line.Line,
                        Thing = JoinWords(words, namedTo + 4, words.Count),
                    };
                    int namedIndex = 1;
                    namedNode.Amount = ReadValue(words, ref namedIndex, line.Line);
                    if (namedNode.Amount is MathValue)
                        throw new ParseException("`add` takes one plain value — do the math in a `set` line instead", line.Line);
                    if (namedIndex != namedTo)
                        throw new ParseException(
                            "`add` to build progress looks like this: `add 10 to build progress` or `add 10 to build progress of Barracks`",
                            line.Line);
                    return namedNode;
                }
            }
            // `add <n> to build progress` — RTS construction progress (Task 18 Part C).
            // Only the exact trailing words `build progress` switch modes, so normal
            // `add 1 to Score` / `add 50 to Minerals` stay untouched.
            if (words.Count >= 2 && words[words.Count - 2].Type == TokenType.Word &&
                words[words.Count - 2].Text == "build" &&
                words[words.Count - 1].Type == TokenType.Word && words[words.Count - 1].Text == "progress")
            {
                if (words.Count >= 5 && words[words.Count - 3].Type == TokenType.Word &&
                    words[words.Count - 3].Text == "to")
                {
                    var buildNode = new AddBuildProgressNode { Line = line.Line };
                    int buildIndex = 1;
                    buildNode.Amount = ReadValue(words, ref buildIndex, line.Line);
                    if (buildNode.Amount is MathValue)
                        throw new ParseException("`add` takes one plain value — do the math in a `set` line instead", line.Line);
                    if (buildIndex != words.Count - 3)
                        throw new ParseException("`add` to build progress looks like this: `add 10 to build progress`", line.Line);
                    return buildNode;
                }
                throw new ParseException("`add` to build progress looks like this: `add 10 to build progress`", line.Line);
            }
            // `add random icon item to my bag` — the pool is the ItemData bases that have an
            // `Icon<base>` template actor in this scene, so the random pick always lands on
            // something the bag can draw. Same AddNode, flagged; the runtime picks the name.
            if (words.Count >= 4 && words[1].Type == TokenType.Word && words[1].Text == "random" &&
                words[2].Type == TokenType.Word && words[2].Text == "icon" &&
                words[3].Type == TokenType.Word && words[3].Text == "item")
            {
                var randomNode = new AddNode { Line = line.Line, RandomIconItem = true };
                int randomIndex = 4;
                if (randomIndex >= words.Count || words[randomIndex].Type != TokenType.Word || words[randomIndex].Text != "to")
                    throw new ParseException("`add random icon item` joins the bag with `to` — `add random icon item to my bag`", line.Line);
                randomIndex++;
                randomNode.Target = ReadVariable(words, ref randomIndex, line.Line, "`add`");
                bool toBagTarget = (randomNode.Target.Owner == "my" && randomNode.Target.Name == "bag") ||
                                   (string.IsNullOrEmpty(randomNode.Target.Owner) && randomNode.Target.Name == "my bag");
                if (!toBagTarget)
                    throw new ParseException("`add random icon item` only goes to the bag — `add random icon item to my bag`", line.Line);
                CheckEndOfLine(words, randomIndex, line.Line, "add random icon item to my bag");
                return randomNode;
            }
            var node = new AddNode { Line = line.Line };
            int index = 1;
            node.Amount = ReadValue(words, ref index, line.Line);
            if (node.Amount is MathValue)
                throw new ParseException("`add` takes one plain value — do the math in a `set` line instead, like `set Score to Score + 1`", line.Line);
            if (index >= words.Count || words[index].Type != TokenType.Word || words[index].Text != "to")
                throw new ParseException("an `add` line joins a value and a variable with `to` — `add 1 to Score`", line.Line);
            index++;
            // `add 5 to Respect["Zaibatsu"]` — bracket sugar for a keyed table add (GTA2 language
            // upgrade 1 follow-up).
            {
                int bracketIndex = index;
                if (TableValues.TryReadTableRef(words, ref bracketIndex, words.Count,
                        out VariableValue addBracketTable, out string addBracketTableError) &&
                    bracketIndex < words.Count && words[bracketIndex].Type == TokenType.Word &&
                    words[bracketIndex].Text == "[")
                {
                    if (!TableValues.TryReadBracketKey(words, ref bracketIndex, words.Count,
                            out ValueNode addBracketKey, out string addBracketError))
                        throw new ParseException(addBracketError, line.Line);
                    CheckEndOfLine(words, bracketIndex, line.Line, addBracketTable.Owner.Length == 0
                        ? $"add <amount> to {addBracketTable.Name}[\"<key>\"]"
                        : $"add <amount> to my {addBracketTable.Name}[\"<key>\"]");
                    return new AddTableKeyNode { Line = line.Line, Target = addBracketTable, Key = addBracketKey, Amount = node.Amount };
                }
                if (addBracketTableError != null)
                {
                    int scanBracket = index;
                    if (scanBracket < words.Count && words[scanBracket].Type == TokenType.Word &&
                        (words[scanBracket].Text == "my" || words[scanBracket].Text == "me" ||
                         words[scanBracket].Text == "global" || words[scanBracket].Text == "other's"))
                        scanBracket++;
                    if (scanBracket + 1 < words.Count && words[scanBracket + 1].Type == TokenType.Word &&
                        words[scanBracket + 1].Text == "[")
                        throw new ParseException(addBracketTableError, line.Line);
                }
            }
            // `add <amount> to variable named <name>` / `add <amount> to my variable named <name>`
            // — add to a variable whose name comes from text (GTA2 language upgrade 8).
            {
                int addNamedIndex = index;
                if (DynamicNames.TryReadPrefix(words, ref addNamedIndex, words.Count, out string addNamedOwner))
                {
                    if (addNamedIndex >= words.Count)
                        throw new ParseException("`add ... to variable named` needs a name after it \u2014 like `add 1 to variable named my StatName`", line.Line);
                    int addNamedNameIndex = addNamedIndex;
                    ValueNode addNamedName = ReadValue(words, ref addNamedNameIndex, line.Line);
                    CheckEndOfLine(words, addNamedNameIndex, line.Line, "add <amount> to variable named <name>");
                    return new AddVariableNamedNode { Line = line.Line, Owner = addNamedOwner, Name = addNamedName, Amount = node.Amount };
                }
            }
            // `add Sword to my inventory [at 2,3]` — the 2-D grid (Task_FPS Phase 6 Part B). The
            // item name is what the amount slot read as a bare word, exactly like
            // `add Sword to my bag`; the optional point must be a cell, not a variable.
            if (index + 1 < words.Count && words[index].Type == TokenType.Word && words[index].Text == "my" &&
                words[index + 1].Type == TokenType.Word && words[index + 1].Text == "inventory")
            {
                var inventoryNode = new AddInventoryNode { Line = line.Line };
                switch (node.Amount)
                {
                    case VariableValue bare when bare.Owner.Length == 0:
                        inventoryNode.Thing = bare.Name;
                        break;
                    case TextValue text:
                        inventoryNode.Thing = text.Text;
                        break;
                    default:
                        throw new ParseException(
                            "`add` to my inventory takes an item name — `add Sword to my inventory`", line.Line);
                }
                index += 2;
                if (index < words.Count && words[index].Type == TokenType.Word && words[index].Text == "at")
                {
                    if (!TryReadCellPoint(words, ref index, out int pointX, out int pointY))
                        throw new ParseException(
                            "`at` takes a cell like `at 2,3` — column,row", line.Line);
                    inventoryNode.HasPoint = true;
                    inventoryNode.PointX = pointX;
                    inventoryNode.PointY = pointY;
                }
                CheckEndOfLine(words, index, line.Line,
                    "add Sword to my inventory at 2,3");
                return inventoryNode;
            }
            if (TryReadResourceSuffix(words, index, out VariableValue resourceTarget))
            {
                node.Target = resourceTarget;
                index = words.Count;
            }
            else
            {
                node.Target = ReadVariable(words, ref index, line.Line, "`add`");
            }
            // `add <amount> to <table> key <key>` (GTA2 language upgrade 1).
            if (index < words.Count && words[index].Type == TokenType.Word && words[index].Text == "key")
            {
                index++;
                if (!TableValues.TryReadKeyOperand(words, ref index, words.Count, out ValueNode addKey, out string addKeyError))
                    throw new ParseException(addKeyError, line.Line);
                CheckEndOfLine(words, index, line.Line, node.Target.Owner.Length == 0
                    ? $"add <amount> to {node.Target.Name} key <key>"
                    : $"add <amount> to my {node.Target.Name} key <key>");
                return new AddTableKeyNode { Line = line.Line, Target = node.Target, Key = addKey, Amount = node.Amount };
            }
            CheckEndOfLine(words, index, line.Line, node.Target.Owner.Length == 0
                ? $"add 1 to {node.Target.Name}"
                : $"add 1 to my {node.Target.Name}");
            return node;
        }

        private StatementNode ParseDeduct(BodyLineNode line)
        {
            var words = line.Words;
            var node = new DeductNode { Line = line.Line };
            int index = 1;
            node.Amount = ReadValue(words, ref index, line.Line);
            if (index >= words.Count || words[index].Type != TokenType.Word || words[index].Text != "from")
                throw new ParseException("a `deduct` line joins a value and a resource with `from` — `deduct 100 from Minerals`", line.Line);
            index++;
            // `deduct 5 from Respect["Zaibatsu"]` — bracket target (GTA2 language upgrade 1 follow-up).
            if (TableValues.TryReadBracketTarget(words, index, words.Count,
                    out VariableValue deductTable, out ValueNode deductKey, out int deductNext,
                    out string deductBracketError))
            {
                CheckEndOfLine(words, deductNext, line.Line, deductTable.Owner.Length == 0
                    ? $"deduct <amount> from {deductTable.Name}[\"<key>\"]"
                    : $"deduct <amount> from my {deductTable.Name}[\"<key>\"]");
                return new DeductTableKeyNode { Line = line.Line, Target = deductTable, Key = deductKey, Amount = node.Amount };
            }
            if (deductBracketError != null)
                throw new ParseException(deductBracketError, line.Line);
            if (TryReadResourceSuffix(words, index, out VariableValue resourceTarget))
            {
                node.Target = resourceTarget;
                index = words.Count;
            }
            else
            {
                node.Target = ReadVariable(words, ref index, line.Line, "`deduct`");
            }
            CheckEndOfLine(words, index, line.Line, $"deduct <amount> from {node.Target.Name}");
            return node;
        }

        private StatementNode ParseIncrease(BodyLineNode line)
        {
            var words = line.Words;
            SplitValuePunctuation(words, 1);
            // `increase Respect["Zaibatsu"] by 5` — bracket target (GTA2 language upgrade 1 follow-up).
            if (TableValues.TryReadBracketTarget(words, 1, words.Count,
                    out VariableValue increaseTable, out ValueNode increaseKey, out int increaseNext,
                    out string increaseBracketError))
            {
                if (increaseNext >= words.Count || words[increaseNext].Type != TokenType.Word ||
                    words[increaseNext].Text != "by")
                    throw new ParseException("an `increase` line joins a bracket target and an amount with `by` — `increase Respect[\"Zaibatsu\"] by 5`", line.Line);
                int increaseIndex = increaseNext + 1;
                var increaseNode = new AddTableKeyNode { Line = line.Line, Target = increaseTable, Key = increaseKey };
                increaseNode.Amount = ReadValue(words, ref increaseIndex, line.Line);
                CheckEndOfLine(words, increaseIndex, line.Line, increaseTable.Owner.Length == 0
                    ? $"increase {increaseTable.Name}[\"<key>\"] by <amount>"
                    : $"increase my {increaseTable.Name}[\"<key>\"] by <amount>");
                return increaseNode;
            }
            if (increaseBracketError != null)
                throw new ParseException(increaseBracketError, line.Line);
            int byIndex = -1;
            for (int i = 1; i < words.Count; i++)
                if (words[i].Type == TokenType.Word && words[i].Text == "by")
                {
                    byIndex = i;
                    break;
                }
            if (byIndex < 2)
                throw new ParseException("`increase` looks like this: `increase Supply Max by 8`", line.Line);
            string name = JoinWords(words, 1, byIndex);
            if (!ResourceManager.TryCanonical(name, out string canonical))
                throw new ParseException($"`increase` needs a resource name like `Minerals` or `Supply Max` — I don't know one called \u201C{name}\u201D", line.Line);
            var node = new AddNode
            {
                Line = line.Line,
                Target = new VariableValue { Line = words[1].Line, Name = canonical },
            };
            int index = byIndex + 1;
            node.Amount = ReadValue(words, ref index, line.Line);
            CheckEndOfLine(words, index, line.Line, $"increase Supply Max by <amount>");
            return node;
        }

        /// <summary>
        /// Reads the weapon an ammo line targets: a plain name (`Pistol`), or `my Weapon` to mean
        /// whatever the actor holds right now.
        /// </summary>
        private static bool TryReadWeaponName(List<Token> words, ref int index, out string weapon, out string variable)
        {
            weapon = "";
            variable = "";
            if (index >= words.Count)
                return false;
            if (words[index].Type == TokenType.Word &&
                (words[index].Text == "my" || words[index].Text == "me"))
            {
                if (index + 1 >= words.Count || words[index + 1].Type != TokenType.Word)
                    return false;
                variable = words[index + 1].Text;
                index += 2;
                return true;
            }
            if (words[index].Type == TokenType.Word && words[index].Text == "to")
                return false;
            if (words[index].Type == TokenType.Word || words[index].Type == TokenType.Str)
            {
                weapon = words[index].Text;
                index++;
                return true;
            }
            return false;
        }

        /// <summary>Joins a run of words back into one name (used for multiword resources).</summary>
        private static string JoinWords(List<Token> words, int from, int until)
        {
            var parts = new System.Text.StringBuilder();
            for (int i = from; i < until; i++)
            {
                if (parts.Length > 0)
                    parts.Append(' ');
                parts.Append(words[i].Text);
            }
            return parts.ToString();
        }

        /// <summary>Reads a resource name that runs up to <paramref name="separator"/>
        /// (e.g. `set Supply Used to 5`). Returns false when the words are not a resource.</summary>
        private static bool TryReadResourcePrefix(List<Token> words, int start, string separator,
            out VariableValue target, out int separatorIndex)
        {
            target = null;
            separatorIndex = -1;
            int separatorAt = -1;
            for (int i = start; i < words.Count; i++)
            {
                if (words[i].Type == TokenType.Word && words[i].Text == separator)
                {
                    separatorAt = i;
                    break;
                }
            }
            if (separatorAt <= start)
                return false;
            string name = JoinWords(words, start, separatorAt);
            if (!ResourceManager.TryCanonical(name, out string canonical))
                return false;
            target = new VariableValue { Line = words[start].Line, Name = canonical };
            separatorIndex = separatorAt;
            return true;
        }

        /// <summary>Reads a trailing resource name (e.g. `deduct 5 from Supply Used`).</summary>
        private static bool TryReadResourceSuffix(List<Token> words, int start, out VariableValue target)
        {
            target = null;
            if (start >= words.Count)
                return false;
            string name = JoinWords(words, start, words.Count);
            if (!ResourceManager.TryCanonical(name, out string canonical))
                return false;
            target = new VariableValue { Line = words[start].Line, Name = canonical };
            return true;
        }

        /// <summary>
        /// Reads the cell of `at &lt;x&gt;,&lt;y&gt;` (Task_FPS Phase 6 Part B). The lexer has no
        /// comma token, so the point arrives as one word (`2,3`) or as `2,` then `3`; both spell the
        /// same cell. The numbers are columns/rows from 1, and a point without a comma is refused
        /// rather than guessed at.
        /// </summary>
        private static bool TryReadCellPoint(List<Token> words, ref int index, out int x, out int y)
        {
            x = 0;
            y = 0;
            var parts = new List<string>();
            bool sawComma = false;
            int scan = index + 1; // index sits on the word `at`
            while (scan < words.Count && parts.Count < 2)
            {
                Token token = words[scan];
                if (token.Type == TokenType.Number)
                {
                    parts.Add(token.Text);
                    scan++;
                    continue;
                }
                if (token.Type == TokenType.Word && token.Text.Contains(','))
                {
                    sawComma = true;
                    foreach (string piece in token.Text.Split(','))
                        if (piece.Length > 0)
                            parts.Add(piece);
                    scan++;
                    continue;
                }
                break;
            }
            if (!sawComma || parts.Count != 2 ||
                !double.TryParse(parts[0], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out double px) ||
                !double.TryParse(parts[1], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out double py))
                return false;
            if (px < 1 || py < 1 || px > 200 || py > 200)
                return false;
            index = scan;
            x = (int)System.Math.Round(px);
            y = (int)System.Math.Round(py);
            return true;
        }

        /// <summary>
        /// `add buff "stim" to me for 8 seconds adding 40 to my Speed and multiplying my Speed
        /// by 1.5` / `remove buff "stim" from me` (Task 38c, Flax `ActionWords.AddBuff` /
        /// `RemoveBuff`). The duration is required, so a line without `for <n> seconds` fails at
        /// load instead of silently taking the manager's default.
        /// </summary>
        private StatementNode ParseBuff(BodyLineNode line, bool remove)
        {
            var words = line.Words;
            var node = new BuffNode { Line = line.Line, Remove = remove };
            int index = 2;
            if (index >= words.Count || words[index].Type != TokenType.Str)
                throw new ParseException(
                    remove
                        ? "a buff has a quoted name — `remove buff \"stim\" from me`"
                        : "a buff has a quoted name — `add buff \"stim\" to me for 8 seconds adding 40 to my Speed`",
                    line.Line);
            node.Name = words[index].Text;
            index++;
            bool sawDuration = false;

            while (index < words.Count)
            {
                Token word = words[index];
                if (word.Type != TokenType.Word)
                    throw new ParseException(
                        "`" + word.Text + "` does not belong here — a buff line uses `to`, `for <n> seconds`, " +
                        "`refresh`/`stack`/`ignore`, `adding <n> to my <stat>` and `multiplying my <stat> by <n>`",
                        word.Line);

                if (word.Text == "and")
                {
                    index++;
                    continue;
                }
                if (word.Text == "to" || word.Text == "from")
                {
                    if (index + 1 >= words.Count || words[index + 1].Type != TokenType.Word)
                        throw new ParseException("`" + word.Text + "` needs a target after it — `" + word.Text + " me`", word.Line);
                    node.Target = words[index + 1].Text;
                    index += 2;
                    continue;
                }
                if (remove)
                    throw new ParseException(
                        "`remove buff` only names the buff and the actor — `remove buff \"stim\" from me`",
                        word.Line);
                if (word.Text == "for")
                {
                    index++;
                    node.Duration = ReadValue(words, ref index, line.Line);
                    if (index >= words.Count || words[index].Type != TokenType.Word || words[index].Text != "seconds")
                        throw new ParseException("the duration needs `seconds` after it — `for 8 seconds`", line.Line);
                    index++;
                    sawDuration = true;
                    continue;
                }
                if (word.Text == "refresh")
                {
                    node.Rule = BuffRule.Refresh;
                    index++;
                    continue;
                }
                if (word.Text == "stack")
                {
                    node.Rule = BuffRule.Stack;
                    index++;
                    continue;
                }
                if (word.Text == "ignore")
                {
                    node.Rule = BuffRule.Ignore;
                    index++;
                    continue;
                }
                if (word.Text == "adding")
                {
                    index++;
                    var modifier = new BuffModifierWord
                    {
                        Multiply = false,
                        Value = ReadValue(words, ref index, line.Line),
                    };
                    if (index >= words.Count || words[index].Type != TokenType.Word || words[index].Text != "to")
                        throw new ParseException("`adding` says what it changes — `adding 40 to my Speed`", line.Line);
                    index++;
                    if (index >= words.Count || words[index].Type != TokenType.Word || words[index].Text != "my")
                        throw new ParseException("a buff changes this actor's own stat — `adding 40 to my Speed`", line.Line);
                    index++;
                    int statStart = index;
                    while (index < words.Count && words[index].Type == TokenType.Word && words[index].Text != "and")
                        index++;
                    if (index == statStart)
                        throw new ParseException("`adding` needs the stat to change — `adding 40 to my Speed`", line.Line);
                    modifier.Stat = BuffStatText(words, statStart, index);
                    node.Modifiers.Add(modifier);
                    continue;
                }
                if (word.Text == "multiplying")
                {
                    index++;
                    if (index >= words.Count || words[index].Type != TokenType.Word || words[index].Text != "my")
                        throw new ParseException(
                            "a buff changes this actor's own stat — `multiplying my Speed by 1.5`", line.Line);
                    index++;
                    int statStart = index;
                    while (index < words.Count && words[index].Type == TokenType.Word && words[index].Text != "by")
                        index++;
                    if (index == statStart || index >= words.Count || words[index].Text != "by")
                        throw new ParseException("`multiplying` needs its factor — `multiplying my Speed by 1.5`", line.Line);
                    string stat = BuffStatText(words, statStart, index);
                    index++;
                    node.Modifiers.Add(new BuffModifierWord
                    {
                        Stat = stat,
                        Multiply = true,
                        Value = ReadValue(words, ref index, line.Line),
                    });
                    continue;
                }
                throw new ParseException(
                    "`" + word.Text + "` is not a buff word — use `for <n> seconds`, `refresh`/`stack`/`ignore`, " +
                    "`adding <n> to my <stat>` or `multiplying my <stat> by <n>`",
                    word.Line);
            }

            if (!remove && !sawDuration)
                throw new ParseException(
                    "an `add buff` line needs a duration — `add buff \"stim\" to me for 8 seconds adding 40 to my Speed`",
                    line.Line);
            return node;
        }

        /// <summary>The stat words a buff modifier names, joined so `my Max Health` stays one stat.</summary>
        private static string BuffStatText(List<Token> words, int from, int toExclusive)
        {
            var parts = new List<string>();
            for (int i = from; i < toExclusive && i < words.Count; i++)
                parts.Add(words[i].Text);
            return string.Join(" ", parts);
        }

        private StatementNode ParseRemove(BodyLineNode line)
        {
            var words = line.Words;
            int index = 1;
            // `remove key "<key>" from <table>` — drop one keyed table key (GTA2 language upgrade 1).
            if (words.Count >= 2 && words[1].Type == TokenType.Word && words[1].Text == "key")
            {
                SplitValuePunctuation(words, 2);
                // `remove key Respect["Zaibatsu"]` — bracket target (GTA2 language upgrade 1 follow-up).
                if (TableValues.TryReadBracketTarget(words, 2, words.Count,
                        out VariableValue removeTable, out ValueNode removeTableKey, out int removeNext,
                        out string removeBracketError))
                {
                    CheckEndOfLine(words, removeNext, line.Line, removeTable.Owner.Length == 0
                        ? $"remove key {removeTable.Name}[\"<key>\"]"
                        : $"remove key my {removeTable.Name}[\"<key>\"]");
                    return new RemoveTableKeyNode { Line = line.Line, Target = removeTable, Key = removeTableKey };
                }
                if (removeBracketError != null)
                    throw new ParseException(removeBracketError, line.Line);
                int keyIndex = 2;
                if (!TableValues.TryReadKeyOperand(words, ref keyIndex, words.Count, out ValueNode removeKey, out string removeKeyError))
                    throw new ParseException(removeKeyError, line.Line);
                if (keyIndex >= words.Count || words[keyIndex].Type != TokenType.Word || words[keyIndex].Text != "from")
                    throw new ParseException("`remove key` joins the key and the table with `from` — `remove key \"Zaibatsu\" from Respect`", line.Line);
                keyIndex++;
                VariableValue removeTarget = ReadVariable(words, ref keyIndex, line.Line, "`remove key`");
                CheckEndOfLine(words, keyIndex, line.Line, "remove key \"Zaibatsu\" from Respect");
                return new RemoveTableKeyNode { Line = line.Line, Target = removeTarget, Key = removeKey };
            }
            // `remove buff "stim" from me` ends a buff (Task 38c).
            if (words.Count >= 2 && words[1].Type == TokenType.Word && words[1].Text == "buff")
                return ParseBuff(line, true);
            // `remove Sword from my inventory slot 3` — one item out of the 2-D grid
            // (Task_FPS Phase 6 Part B). The slot is the cell a click on the grid names.
            if (words.Count >= 5 && words[1].Type == TokenType.Word &&
                words[2].Text == "from" && words[3].Text == "my" && words[4].Text == "inventory")
            {
                if (words.Count < 7 || words[5].Type != TokenType.Word || words[5].Text != "slot" ||
                    words[6].Type != TokenType.Number)
                    throw new ParseException(
                        "`remove` from an inventory looks like this: `remove Sword from my inventory slot 3`",
                        line.Line);
                int slot = (int)System.Math.Round(words[6].Number);
                if (slot < 1)
                    throw new ParseException(
                        "inventory slots are numbered from 1 — `remove Sword from my inventory slot 3`",
                        line.Line);
                var inventoryRemove = new RemoveInventoryNode
                {
                    Line = line.Line,
                    Thing = words[1].Text,
                    Slot = slot,
                };
                CheckEndOfLine(words, 7, line.Line, "remove Sword from my inventory slot 3");
                return inventoryRemove;
            }
            // `remove Potion from my bag` — takes one named item out of the bag
            if (words.Count >= 5 && words[index].Type == TokenType.Word &&
                words[index + 1].Text == "from" && words[index + 2].Text == "my" && words[index + 3].Text == "bag")
            {
                var node = new BagRemoveNode { Line = line.Line, Thing = words[index].Text };
                CheckEndOfLine(words, index + 4, line.Line, "remove Potion from my bag");
                return node;
            }
            // `remove <value> from list <thing>` (round 2 §9.5) — the first matching row out
            // of a runtime list (absent is a silent no-op at run time).
            {
                int valueIndex = 1;
                ValueNode value = ReadValue(words, ref valueIndex, line.Line);
                if (value is MathValue)
                    throw new ParseException("`remove` takes one plain value — do the math in a `set` line instead", line.Line);
                if (valueIndex + 2 < words.Count && words[valueIndex].Text == "from" &&
                    words[valueIndex + 1].Text == "list" && words[valueIndex + 2].Type == TokenType.Word)
                {
                    var node = new RemoveListRowNode { Line = line.Line, Thing = words[valueIndex + 2].Text, Value = value };
                    CheckEndOfLine(words, valueIndex + 3, line.Line, "remove <value> from list QuestList");
                    return node;
                }
            }
            throw new ParseException("`remove` looks like this: `remove Potion from my bag`", line.Line);
        }

        private StatementNode ParseEquip(BodyLineNode line)
        {
            var words = line.Words;
            // `equip Sword` / `equip Ring 2` — takes that carried instance from the bag and wears it.
            // The number picks among same-named items (Task 37 F11) and counts from 1, the way the
            // grid and list rows do.
            if (words.Count >= 2 && words[1].Type == TokenType.Word)
            {
                var node = new EquipNode { Line = line.Line, Thing = words[1].Text };
                if (words.Count >= 3 && words[2].Type == TokenType.Number)
                {
                    if (!int.TryParse(words[2].Text, out int number) || number < 1)
                        throw new ParseException("`equip` counts carried items from 1, like `equip Ring 2`", words[2].Line);
                    node.Index = number - 1;
                    CheckEndOfLine(words, 3, line.Line, "equip Ring 2");
                    return node;
                }
                CheckEndOfLine(words, 2, line.Line, "equip Sword");
                return node;
            }
            throw new ParseException("`equip` looks like this: `equip Sword` or `equip Ring 2`", line.Line);
        }

        private StatementNode ParseDrop(BodyLineNode line)
        {
            var words = line.Words;
            // `drop Sword` — unequips if worn, takes from the bag, drops the item at my feet
            if (words.Count >= 2 && words[1].Type == TokenType.Word)
            {
                var node = new DropNode { Line = line.Line, Thing = words[1].Text };
                CheckEndOfLine(words, 2, line.Line, "drop Sword");
                return node;
            }
            throw new ParseException("`drop` looks like this: `drop Sword`", line.Line);
        }

        private ParseException UnknownWord(Token word)
        {
            string suggestion = Suggest(word.Text);
            if (suggestion.Length > 0)
                return new ParseException($"I don't know the word \u201C{word.Text}\u201D. Did you mean \u201C{suggestion}\u201D?", word.Line);
            return new ParseException($"I don't know what \u201C{word.Text}\u201D means yet.", word.Line);
        }

        private static string Suggest(string word)
        {
            string best = "";
            int bestDistance = int.MaxValue;
            foreach (var candidate in WordRegistry.Suggestables)
            {
                int distance = WordDistance.Between(word, candidate);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = candidate;
                }
            }
            return bestDistance <= 2 ? best : "";
        }

        private static string DescribeWord(Token token)
        {
            switch (token.Type)
            {
                case TokenType.Word: return $@"the word ""{token.Text}""";
                case TokenType.Number: return $"the number {token.Text}";
                case TokenType.Str: return $@"quoted text ""{token.Text}""";
                default: return token.Text;
            }
        }
    }
}
