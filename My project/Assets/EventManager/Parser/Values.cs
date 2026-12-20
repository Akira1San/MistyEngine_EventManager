using System.Collections.Generic;
using System.Globalization;

namespace Game
{
    public abstract class ValueNode
    {
        public int Line;
    }

    public class NumberValue : ValueNode
    {
        public double Value;
    }

    public class TextValue : ValueNode
    {
        public string Text = "";
    }

    public class BooleanValue : ValueNode
    {
        public bool Value;
    }

    public class VariableValue : ValueNode
    {
        public string Owner = "";
        public string Name = "";
        /// <summary>Written with a leading minus (<c>-my DamageTaken</c>): the value is read
        /// and then negated, so one action can spend a captured amount — like
        /// <c>add -my DamageTaken to Health</c> (Task 18 Part G).</summary>
        public bool Negated;
    }

    /// <summary>
    /// <c>field "Damage" of "Sword" in "item"</c> — one value read out of a data table
    /// (Task 29 Part C). The row and field name the global <c>SwordDamage</c> the data files
    /// already set; the table name is where that row lives, kept for the warning that lists what
    /// the table does have.
    /// </summary>
    public class FieldValue : ValueNode
    {
        public string Table = "";
        public string Row = "";
        public string Field = "";
    }

    /// <summary>Which numeric helper a <see cref="HelperValue"/> is (Task 29 Part B).</summary>
    public enum ValueHelper
    {
        Clamp,
        Min,
        Max,
        Round,
        Floor,
        Ceil,
        Abs,
        PercentOf
    }

    /// <summary>
    /// One numeric helper: <c>clamp &lt;v&gt; to &lt;min&gt; and &lt;max&gt;</c>,
    /// <c>min &lt;a&gt; and &lt;b&gt;</c>, <c>max &lt;a&gt; and &lt;b&gt;</c>,
    /// <c>round</c>/<c>floor</c>/<c>ceil</c>/<c>abs &lt;v&gt;</c> and <c>10% of &lt;v&gt;</c>.
    /// <see cref="First"/> is the value being worked on and <see cref="Second"/> / <see cref="Third"/>
    /// are the extra operands the two- and three-argument helpers take, so every helper is one node
    /// type and the evaluator switch stays in one place.
    /// </summary>
    public class HelperValue : ValueNode
    {
        public ValueHelper Kind;
        public ValueNode First = new NumberValue();
        public ValueNode Second = new NumberValue();
        public ValueNode Third = new NumberValue();
    }

    public class RandomRangeValue : ValueNode
    {
        public ValueNode Min = new NumberValue();
        public ValueNode Max = new NumberValue();
    }

    /// <summary>
    /// <c>random from "a, b, c"</c> (GTA2 language upgrade 6): one choice out of a quoted
    /// comma list, as text. The choices are split and trimmed when the line is parsed.
    /// </summary>
    public class RandomFromValue : ValueNode
    {
        public List<string> Choices = new List<string>();
    }

    /// <summary>
    /// <c>random row in "&lt;table&gt;" [weighted by "&lt;field&gt;"]</c> (GTA2 language upgrade 6):
    /// one row name out of a loaded data table, in file order, optionally by a numeric weight
    /// field. Evaluates to empty text when the table is unknown or nothing can win.
    /// </summary>
    public class RandomRowValue : ValueNode
    {
        public string Table = "";
        public string WeightField = "";
    }

    public class MathValue : ValueNode
    {
        public ValueNode Left = new NumberValue();
        public char Op;
        public ValueNode Right = new NumberValue();
    }

    /// <summary>
    /// Two or three operators on one line — <c>my Strength * 2 + 5</c> (Task 29 Part A).
    /// <see cref="Parts"/> holds the operands (one more than <see cref="Ops"/>) and
    /// <see cref="Ops"/> the operators between them, in the order they were written. It stays
    /// flat instead of nested so the runtime can apply precedence without the parser rebuilding
    /// a tree; a single-operator line still uses <see cref="SetNode.Op"/> and
    /// <see cref="SetNode.Right"/>, so nothing that already parsed changes shape.
    /// </summary>
    public class ExpressionValue : ValueNode
    {
        public List<ValueNode> Parts = new List<ValueNode>();
        public List<char> Ops = new List<char>();
    }

    /// <summary>
    /// <c>format "Health: {0}/{1}"</c> — a template whose <c>{0}</c>, <c>{1}</c>, ...
    /// placeholders are filled from <see cref="Args"/>. Used by <c>bind ... format</c>.
    /// </summary>
    public class FormatValue : ValueNode
    {
        public string Template = "";
        public List<ValueNode> Args = new List<ValueNode>();
    }

    /// <summary>
    /// The parser shared by the three value readers (set lines, conditions and triggers) for
    /// the random pick values (GTA2 language upgrade 6): <c>random from "a, b, c"</c> and
    /// <c>random row in "&lt;table&gt;" [weighted by "&lt;field&gt;"]</c>. The number range
    /// <c>random &lt;low&gt; to &lt;high&gt;</c> is left to the caller.
    /// </summary>
    public static class RandomValues
    {
        public const string FromShape =
            "`random from` reads a quoted comma list — like `random from \"Zaibatsu, Loonies\"`";
        public const string RowShape =
            "`random row` reads `random row in \"<table>\"` or `random row in \"<table>\" weighted by \"<field>\"` — like `random row in \"EnemyTypes\" weighted by \"Weight\"`";

        /// <summary>
        /// Tries one pick value starting at <paramref name="start"/> (the <c>random</c> word)
        /// and ending at <paramref name="end"/>. Returns true with the node when a pick parsed
        /// (it always consumes to <paramref name="end"/>); returns false with
        /// <paramref name="error"/> null when the words are not a pick (a number range or a
        /// variable), and false with a message when they look like a pick but are malformed.
        /// </summary>
        public static bool TryParse(List<Token> words, int start, int end, out ValueNode node, out string error)
        {
            node = null;
            error = null;
            if (words == null || start < 0 || start + 1 >= end ||
                words[start].Type != TokenType.Word || words[start].Text != "random")
                return false;
            Token kind = words[start + 1];
            if (kind.Type != TokenType.Word || (kind.Text != "from" && kind.Text != "row"))
                return false;

            if (kind.Text == "from")
            {
                if (start + 2 >= end || words[start + 2].Type != TokenType.Str)
                {
                    error = FromShape;
                    return false;
                }
                if (start + 3 != end)
                {
                    error = "`random from` takes one quoted comma list and nothing after it — like `random from \"Zaibatsu, Loonies\"`";
                    return false;
                }
                node = new RandomFromValue
                {
                    Line = words[start].Line,
                    Choices = AudioMix.SplitChoices(words[start + 2].Text),
                };
                return true;
            }

            // `random row in "<table>" [weighted by "<field>"]`
            int i = start + 2;
            if (i >= end || words[i].Type != TokenType.Word || words[i].Text != "in")
            {
                error = RowShape;
                return false;
            }
            i++;
            if (i >= end || words[i].Type != TokenType.Str)
            {
                error = "after `random row in` comes a quoted table name — like `random row in \"EnemyTypes\"`";
                return false;
            }
            var row = new RandomRowValue { Line = words[start].Line, Table = words[i].Text.Trim() };
            if (row.Table.Length == 0)
            {
                error = "the table name inside `random row in` is empty — like `random row in \"EnemyTypes\"`";
                return false;
            }
            i++;
            if (i < end)
            {
                if (i + 2 >= end || words[i].Type != TokenType.Word || words[i].Text != "weighted" ||
                    words[i + 1].Type != TokenType.Word || words[i + 1].Text != "by" ||
                    words[i + 2].Type != TokenType.Str)
                {
                    error = RowShape;
                    return false;
                }
                row.WeightField = words[i + 2].Text.Trim();
                if (row.WeightField.Length == 0)
                {
                    error = "the field name inside `weighted by` is empty — like `weighted by \"Weight\"`";
                    return false;
                }
                i += 3;
                if (i != end)
                {
                    error = "nothing comes after `weighted by \"<field>\"` — like `random row in \"EnemyTypes\" weighted by \"Weight\"`";
                    return false;
                }
            }
            node = row;
            return true;
        }
    }

    /// <summary>
    /// The parser shared by the three value readers (set lines, conditions and triggers) for
    /// <c>field "&lt;field&gt;" of "&lt;row&gt;" in "&lt;table&gt;"</c> (Task 29 Part C).
    /// </summary>
    public static class FieldValues
    {
        public const string Shape =
            "`field` reads `field \"<field>\" of \"<row>\" in \"<table>\"`, like `field \"Damage\" of \"Sword\" in \"item\"`";

        /// <summary>
        /// Tries one field lookup starting at <paramref name="start"/> (the <c>field</c> word)
        /// within <paramref name="end"/>. True with the node and <paramref name="next"/> after the
        /// table name (trailing words stay for the caller); false with error null when the words do
        /// not start with <c>field</c>, and false with a message when the shape is wrong.
        /// </summary>
        public static bool TryParse(List<Token> words, int start, int end, out FieldValue node, out int next, out string error)
        {
            node = null;
            next = start;
            error = null;
            if (words == null || start >= end || words[start].Type != TokenType.Word || words[start].Text != "field")
                return false;
            int i = start + 1;
            if (!TryName(words, ref i, end, "field", "after `field` comes a quoted field name", out string fieldName, out error))
                return false;
            if (!IsWord(words, i, end, "of"))
            {
                error = "after the field name comes `of` and a quoted row \u2014 " + Shape;
                return false;
            }
            i++;
            if (!TryName(words, ref i, end, "row", "after `of` comes a quoted row name", out string rowName, out error))
                return false;
            if (!IsWord(words, i, end, "in"))
            {
                error = "after the row name comes `in` and a quoted table \u2014 " + Shape;
                return false;
            }
            i++;
            if (!TryName(words, ref i, end, "table", "after `in` comes a quoted table name", out string tableName, out error))
                return false;
            node = new FieldValue
            {
                Line = words[start].Line,
                Field = fieldName,
                Row = rowName,
                Table = tableName,
            };
            next = i;
            return true;
        }

        private static bool IsWord(List<Token> words, int index, int end, string word)
        {
            return index < end && words[index].Type == TokenType.Word && words[index].Text == word;
        }

        private static bool TryName(List<Token> words, ref int index, int end, string what, string missing,
            out string name, out string error)
        {
            name = "";
            error = null;
            if (index >= end || words[index].Type != TokenType.Str)
            {
                error = missing + " \u2014 " + Shape;
                return false;
            }
            string text = words[index].Text.Trim();
            if (text.Length == 0)
            {
                error = "the " + what + " name inside `field` is empty \u2014 " + Shape;
                return false;
            }
            index++;
            name = text;
            return true;
        }
    }

    public static class WordDistance
    {
        public static int Between(string a, string b)
        {
            if (a.Length == 0) return b.Length;
            if (b.Length == 0) return a.Length;
            var d = new int[a.Length + 1, b.Length + 1];
            for (int i = 0; i <= a.Length; i++)
                d[i, 0] = i;
            for (int j = 0; j <= b.Length; j++)
                d[0, j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                for (int j = 1; j <= b.Length; j++)
                {
                    int cost = char.ToLowerInvariant(a[i - 1]) == char.ToLowerInvariant(b[j - 1]) ? 0 : 1;
                    int del = d[i - 1, j] + 1;
                    int ins = d[i, j - 1] + 1;
                    int sub = d[i - 1, j - 1] + cost;
                    int best = del < ins ? del : ins;
                    if (sub < best)
                        best = sub;
                    d[i, j] = best;
                }
            }
            return d[a.Length, b.Length];
        }
    }

    public static class Values
    {
        /// <summary>The word a helper is written with — also used in its friendly errors.</summary>
        public static string HelperWord(ValueHelper kind)
        {
            switch (kind)
            {
                case ValueHelper.Clamp: return "clamp";
                case ValueHelper.Min: return "min";
                case ValueHelper.Max: return "max";
                case ValueHelper.Round: return "round";
                case ValueHelper.Floor: return "floor";
                case ValueHelper.Ceil: return "ceil";
                case ValueHelper.Abs: return "abs";
                default: return "percent";
            }
        }

        private static string DescribeHelper(HelperValue helper)
        {
            switch (helper.Kind)
            {
                case ValueHelper.Clamp:
                    return $"clamp {Describe(helper.First)} to {Describe(helper.Second)} and {Describe(helper.Third)}";
                case ValueHelper.Min:
                    return $"min {Describe(helper.First)} and {Describe(helper.Second)}";
                case ValueHelper.Max:
                    return $"max {Describe(helper.First)} and {Describe(helper.Second)}";
                case ValueHelper.PercentOf:
                    return $"{Describe(helper.First)}% of {Describe(helper.Second)}";
                default:
                    return $"{HelperWord(helper.Kind)} {Describe(helper.First)}";
            }
        }

        public static string Describe(ValueNode value)
        {
            switch (value)
            {
                case NumberValue n:
                    return n.Value.ToString("R", CultureInfo.InvariantCulture);
                case TextValue t:
                    return $"\"{t.Text}\"";
                case BooleanValue b:
                    return b.Value ? "true" : "false";
                case VariableValue var:
                    return var.Owner.Length == 0 ? var.Name : $"{var.Owner} {var.Name}";
                case RandomRangeValue r:
                    return $"random {Describe(r.Min)} to {Describe(r.Max)}";
                case RandomFromValue r:
                    return $"random from \"{string.Join(", ", r.Choices)}\"";
                case RandomRowValue r:
                    return r.WeightField.Length == 0
                        ? $"random row in \"{r.Table}\""
                        : $"random row in \"{r.Table}\" weighted by \"{r.WeightField}\"";
                case MathValue m:
                    return $"{Describe(m.Left)} {m.Op} {Describe(m.Right)}";
                case HelperValue h:
                    return DescribeHelper(h);
                case FieldValue f:
                    return $"field \"{f.Field}\" of \"{f.Row}\" in \"{f.Table}\"";
                case ExpressionValue e:
                {
                    var text = new System.Text.StringBuilder();
                    for (int i = 0; i < e.Parts.Count; i++)
                    {
                        if (i > 0)
                            text.Append(' ').Append(e.Ops[i - 1]).Append(' ');
                        text.Append(Describe(e.Parts[i]));
                    }
                    return text.ToString();
                }
                case FormatValue f:
                    return $"format \"{f.Template}\"";
                default:
                    return "a value";
            }
        }
    }
}
