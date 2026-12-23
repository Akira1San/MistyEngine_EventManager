using System;
using System.Collections.Generic;

namespace Game
{
    public partial class EventParser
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
