using System;
using System.Collections.Generic;
using System.Globalization;

namespace Game
{
    /// <summary>
    /// Function-call helper values used by conditions and trigger values (and the transform/math
    /// task): <c>sqrt(v)</c>, <c>sin(deg)</c>, <c>cos(deg)</c>, <c>atan2(y, x)</c> (degrees) and the
    /// older <c>clamp</c>, <c>min</c>, <c>max</c>, <c>round</c>, <c>floor</c>, <c>ceil</c>, <c>abs</c>,
    /// plus <c>lerp(a, b, t)</c>. The event parser has its own richer reader for `set` lines; this
    /// one is the smaller reader the condition and trigger value paths share, so a helper call in
    /// an `if` comparison parses the same shape.
    /// </summary>
    public static class HelperCalls
    {
        public static bool IsWord(string word)
        {
            if (string.IsNullOrEmpty(word))
                return false;
            switch (word)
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
            return false;
        }

        public static int Arity(string word)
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

        public static ValueHelper KindOf(string word)
        {
            switch (word)
            {
                case "clamp": return ValueHelper.Clamp;
                case "min": return ValueHelper.Min;
                case "max": return ValueHelper.Max;
                case "round": return ValueHelper.Round;
                case "floor": return ValueHelper.Floor;
                case "ceil": return ValueHelper.Ceil;
                case "sqrt": return ValueHelper.Sqrt;
                case "sin": return ValueHelper.Sin;
                case "cos": return ValueHelper.Cos;
                case "atan2": return ValueHelper.Atan2;
                case "lerp": return ValueHelper.Lerp;
                default: return ValueHelper.Abs;
            }
        }

        /// <summary>
        /// Parses <c>name(arg, ...)</c> over the full token range. Runs of <c>(</c>, <c>)</c> and
        /// <c>,</c> glued to words are split out first, because condition tokens do not split them.
        /// Each argument is handed to <paramref name="readExpression"/>, so arithmetic and nested
        /// helpers work inside the parentheses.
        /// </summary>
        public static bool TryParse(List<Token> words, int from, int toExclusive,
            Func<List<Token>, int, int, ValueNode> readExpression, out ValueNode node)
        {
            node = null;
            if (words == null || from >= toExclusive || readExpression == null)
                return false;
            List<Token> split = SplitPunctuation(words, from, toExclusive);
            if (split.Count < 4 || split[0].Type != TokenType.Word || !IsWord(split[0].Text))
                return false;
            if (split[1].Type != TokenType.Word || split[1].Text != "(")
                return false;
            string word = split[0].Text;
            int expected = Arity(word);
            if (expected < 0)
                return false;
            int depth = 0;
            int close = -1;
            for (int i = 1; i < split.Count; i++)
            {
                if (split[i].Type != TokenType.Word)
                    continue;
                if (split[i].Text == "(")
                    depth++;
                else if (split[i].Text == ")")
                {
                    depth--;
                    if (depth == 0)
                    {
                        close = i;
                        break;
                    }
                }
            }
            if (close < 0 || close != split.Count - 1)
                return false;
            var args = new List<ValueNode>();
            int argStart = 2;
            int nested = 0;
            for (int i = 2; i <= close; i++)
            {
                bool atEnd = i == close;
                bool atComma = !atEnd && split[i].Type == TokenType.Word &&
                               split[i].Text == "," && nested == 0;
                if (!atEnd && !atComma)
                {
                    if (split[i].Type == TokenType.Word && split[i].Text == "(")
                        nested++;
                    else if (split[i].Type == TokenType.Word && split[i].Text == ")")
                        nested--;
                    continue;
                }
                if (i == argStart)
                    return false;
                List<Token> slice = split.GetRange(argStart, i - argStart);
                args.Add(readExpression(slice, 0, slice.Count));
                argStart = i + 1;
            }
            if (args.Count != expected)
                return false;
            var helper = new HelperValue { Line = split[0].Line, Kind = KindOf(word) };
            helper.First = args[0];
            if (args.Count > 1)
                helper.Second = args[1];
            if (args.Count > 2)
                helper.Third = args[2];
            node = helper;
            return true;
        }

        private static List<Token> SplitPunctuation(List<Token> words, int from, int toExclusive)
        {
            var result = new List<Token>();
            for (int i = from; i < toExclusive; i++)
            {
                Token t = words[i];
                if ((t.Type != TokenType.Word && t.Type != TokenType.Number) ||
                    string.IsNullOrEmpty(t.Text) ||
                    (t.Text.IndexOf('(') < 0 && t.Text.IndexOf(')') < 0 && t.Text.IndexOf(',') < 0))
                {
                    result.Add(t);
                    continue;
                }
                var buffer = new System.Text.StringBuilder();
                for (int c = 0; c < t.Text.Length; c++)
                {
                    char ch = t.Text[c];
                    if (ch == '(' || ch == ')' || ch == ',')
                    {
                        AddPiece(result, buffer, t.Line);
                        result.Add(new Token { Type = TokenType.Word, Text = ch.ToString(), Line = t.Line });
                    }
                    else
                    {
                        buffer.Append(ch);
                    }
                }
                AddPiece(result, buffer, t.Line);
            }
            return result;
        }

        private static void AddPiece(List<Token> pieces, System.Text.StringBuilder buffer, int line)
        {
            if (buffer.Length == 0)
                return;
            string text = buffer.ToString();
            buffer.Length = 0;
            if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
                pieces.Add(new Token { Type = TokenType.Number, Number = number, Text = text, Line = line });
            else
                pieces.Add(new Token { Type = TokenType.Word, Text = text, Line = line });
        }
    }
}
