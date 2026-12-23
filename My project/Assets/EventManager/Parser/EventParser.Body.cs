using System;
using System.Collections.Generic;

namespace Game
{
    /// <summary>Event body structure: indentation levels, body lines, if/elif/otherwise/switch lowering and repeat validation.</summary>
    public partial class EventParser
    {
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
    }
}
