using System;
using System.Collections.Generic;

namespace Game
{
    /// <summary>Value readers: value literals, helpers, arithmetic expressions, function-call helpers and cursor values.</summary>
    public partial class EventParser
    {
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
    }
}
