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

    /// <summary>
    /// <c>me</c> / <c>other</c> as a <c>run ... with</c> argument (GTA2 language upgrade 5): the
    /// actor reference itself, bound in the block's parameter for <c>face target</c>,
    /// <c>damage target by 1</c> and <c>print my target</c>.
    /// </summary>
    public class ActorValue : ValueNode
    {
        public string Which = "";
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
    /// (Task 29 Part C). The row and field name the global <c>Sword Damage</c> the data files
    /// already set; the table name is where that row lives, kept for the warning that lists what
    /// the table does have.
    /// </summary>
    public class FieldValue : ValueNode
    {
        public string Table = "";
        public string Row = "";
        public string Field = "";
    }

    /// <summary>
    /// <c>[my] Respect key &lt;key&gt;</c> — one value read out of a keyed table
    /// (GTA2 language upgrade 1). The key is any plain value, so <c>Respect key "Zaibatsu"</c>,
    /// <c>Respect key 3</c> and <c>Respect key my Gang</c> all work.
    /// </summary>
    public class TableKeyValue : ValueNode
    {
        public VariableValue Table = new VariableValue();
        public ValueNode Key = new NumberValue();
    }

    /// <summary>
    /// <c>random key of [my] &lt;table&gt;</c> — one key out of a keyed table, as text
    /// (GTA2 language upgrade 1). Empty text when the table is missing or has no keys.
    /// </summary>
    public class RandomTableKeyValue : ValueNode
    {
        public VariableValue Table = new VariableValue();
    }

    /// <summary>
    /// <c>get variable named &lt;name&gt;</c> / <c>variable named &lt;name&gt;</c> — reads a
    /// variable by text name (GTA2 language upgrade 8). <see cref="Owner"/> is empty for a
    /// shared global, <c>my</c> for this actor's local, <c>other</c> for the other actor's local.
    /// <see cref="Name"/> is a value, so the name may be quoted text, a variable or a table key.
    /// </summary>
    public class VariableNamedValue : ValueNode
    {
        public string Owner = "";
        public ValueNode Name = new TextValue();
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
        PercentOf,
        /// <summary><c>sqrt &lt;v&gt;</c> / <c>sqrt(v)</c>: square root; a negative value reads 0.</summary>
        Sqrt,
        /// <summary><c>sin &lt;deg&gt;</c> / <c>sin(deg)</c>: sine of an angle in degrees.</summary>
        Sin,
        /// <summary><c>cos &lt;deg&gt;</c> / <c>cos(deg)</c>: cosine of an angle in degrees.</summary>
        Cos,
        /// <summary><c>atan2 &lt;y&gt; and &lt;x&gt;</c> / <c>atan2(y, x)</c>: angle in degrees.</summary>
        Atan2,
        /// <summary><c>lerp &lt;a&gt; and &lt;b&gt; and &lt;t&gt;</c> / <c>lerp(a, b, t)</c>.</summary>
        Lerp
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

    /// <summary>
    /// <c>run "&lt;name&gt;" [with &lt;v1&gt; and &lt;v2&gt;]</c> as a value (GTA2 language upgrade 5):
    /// runs the block and evaluates to its <c>return</c> value. Evaluated by the runtime through
    /// the run resolver, because running a block needs the sheet context.
    /// </summary>
    public class RunValue : ValueNode
    {
        public string Name = "";
        public List<ValueNode> Args = new List<ValueNode>();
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
    /// The prefix shared by the three value readers and the `set` / `add` statements for
    /// reading or writing a variable by text name (GTA2 language upgrade 8):
    /// <c>get variable named</c>, <c>variable named</c>, <c>my variable named</c>,
    /// <c>global variable named</c> and <c>other's variable named</c>.
    /// </summary>
    public static class DynamicNames
    {
        public const string Shape =
            "`get variable named <name>` reads a variable by its text name — like `get variable named my StatName`";

        /// <summary>
        /// Tries the words <c>[get] variable named</c> or <c>[my|me|global|other's] variable named</c>
        /// at <paramref name="index"/> within <paramref name="end"/>. True with
        /// <paramref name="index"/> moved past <c>named</c> and <paramref name="owner"/> set
        /// (empty for a global, <c>my</c> for this actor, <c>other</c> for the other actor).
        /// False when the words do not have that shape.
        /// </summary>
        public static bool TryReadPrefix(List<Token> words, ref int index, int end, out string owner)
        {
            owner = "";
            if (words == null || index >= end || words[index].Type != TokenType.Word)
                return false;
            int i = index;
            string candidateOwner = "";
            string first = words[i].Text;
            if (first == "get")
                i++;
            else if (first == "my" || first == "me")
            {
                candidateOwner = "my";
                i++;
            }
            else if (first == "other's")
            {
                candidateOwner = "other";
                i++;
            }
            else if (first == "global")
                i++;
            if (i + 1 >= end || words[i].Type != TokenType.Word || words[i].Text != "variable" ||
                words[i + 1].Type != TokenType.Word || words[i + 1].Text != "named")
                return false;
            owner = candidateOwner;
            index = i + 2;
            return true;
        }
    }

    /// <summary>
    /// The parser shared by the three value readers and the table statements for keyed tables
    /// (GTA2 language upgrade 1): <c>[my] &lt;table&gt; key &lt;key&gt;</c> and
    /// <c>random key of [my] &lt;table&gt;</c>. A table name is one word; a global table name
    /// starts with a capital letter, the same as any global variable.
    /// </summary>
    public static class TableValues
    {
        public const string KeyShape =
            "`Respect key \"Zaibatsu\"` reads one table key — the table name, then `key`, then the key";
        public const string BracketShape =
            "`Respect[\"Zaibatsu\"]` reads one table key — the table name, then the key in square brackets";
        public const string RandomKeyShape =
            "`random key of` reads one table key at random — like `random key of Respect`";

        /// <summary>
        /// Reads the table name at <paramref name="index"/>: an optional owner (<c>my</c>,
        /// <c>me</c>, <c>global</c>, <c>other's</c>) and one word. Advances past it.
        /// </summary>
        public static bool TryReadTableRef(List<Token> words, ref int index, int end,
            out VariableValue table, out string error)
        {
            table = null;
            error = null;
            if (words == null || index >= end)
            {
                error = "a table name is missing \u2014 " + KeyShape;
                return false;
            }
            string owner = "";
            Token first = words[index];
            if (first.Type == TokenType.Word && (first.Text == "my" || first.Text == "me"))
            {
                owner = "my";
                index++;
            }
            else if (first.Type == TokenType.Word && first.Text == "global")
            {
                owner = "";
                index++;
            }
            else if (first.Type == TokenType.Word && first.Text == "other's")
            {
                owner = "other";
                index++;
            }
            if (index >= end || words[index].Type != TokenType.Word)
            {
                error = "a table name is missing \u2014 " + KeyShape;
                return false;
            }
            string name = words[index].Text;
            if (name.Length == 0 || IsReservedTableWord(name) ||
                (owner.Length == 0 && !char.IsUpper(name[0])))
            {
                error = "\u201C" + name + "\u201D is not a table name \u2014 a global table starts with a capital letter, like `Respect`, or use `my` for a per-object table";
                return false;
            }
            index++;
            table = new VariableValue { Line = first.Line, Owner = owner, Name = name };
            return true;
        }

        /// <summary>
        /// Tries one table key read starting at <paramref name="start"/>
        /// (<c>[my] &lt;table&gt; key &lt;key&gt;</c>) within <paramref name="end"/>. True with the
        /// node and <paramref name="next"/> after the key; false with error null when the words
        /// do not have that shape, and false with a message when they look like it but are wrong.
        /// </summary>
        public static bool TryParseKeyRead(List<Token> words, int start, int end,
            out TableKeyValue node, out int next, out string error)
        {
            node = null;
            next = start;
            error = null;
            if (words == null || start >= end || words[start].Type != TokenType.Word)
                return false;
            // Spot the shape before reading anything, so an ordinary `my Health` is left alone.
            int scan = start;
            if (words[scan].Text == "my" || words[scan].Text == "me" ||
                words[scan].Text == "global" || words[scan].Text == "other's")
                scan++;
            if (scan + 1 >= end || words[scan].Type != TokenType.Word ||
                words[scan + 1].Type != TokenType.Word ||
                (words[scan + 1].Text != "key" && words[scan + 1].Text != "["))
                return false;
            int i = start;
            if (!TryReadTableRef(words, ref i, end, out VariableValue table, out error))
                return false;
            if (i < end && words[i].Type == TokenType.Word && words[i].Text == "[")
            {
                // Bracket sugar (GTA2 language upgrade 1 follow-up): `Respect["Zaibatsu"]`.
                if (!TryReadBracketKey(words, ref i, end, out ValueNode bracketKey, out error))
                    return false;
                node = new TableKeyValue { Line = words[start].Line, Table = table, Key = bracketKey };
                next = i;
                return true;
            }
            i++; // `key`
            if (!TryReadKeyOperand(words, ref i, end, out ValueNode key, out error))
                return false;
            node = new TableKeyValue { Line = words[start].Line, Table = table, Key = key };
            next = i;
            return true;
        }

        /// <summary>
        /// Reads the bracketed key of `Respect["Zaibatsu"]` (GTA2 language upgrade 1 follow-up).
        /// <paramref name="index"/> must point at the `[`; it advances past the closing `]`.
        /// The key is quoted text, a number, true/false, or a variable: `my`/`me`, `other's` or
        /// `global` plus one or more words (so `Respect[my repeat key]` works), or a bare global
        /// name starting with a capital letter.
        /// </summary>
        public static bool TryReadBracketKey(List<Token> words, ref int index, int end,
            out ValueNode key, out string error)
        {
            key = null;
            error = null;
            if (words == null || index >= end || words[index].Type != TokenType.Word || words[index].Text != "[")
            {
                error = BracketShape;
                return false;
            }
            int close = -1;
            for (int i = index + 1; i < end; i++)
            {
                Token t = words[i];
                if (t.Type == TokenType.Word && t.Text == "]")
                {
                    close = i;
                    break;
                }
                if (t.Type == TokenType.Word && t.Text == "[")
                {
                    error = "a table key in brackets cannot hold another `[` — like `Respect[\"Zaibatsu\"]`";
                    return false;
                }
            }
            if (close < 0)
            {
                error = "this `[` has no closing `]` — like `Respect[\"Zaibatsu\"]`";
                return false;
            }
            int from = index + 1;
            if (from >= close)
            {
                error = "the brackets need a key — like `Respect[\"Zaibatsu\"]`";
                return false;
            }
            Token first = words[from];
            if (close - from == 1)
            {
                if (first.Type == TokenType.Str)
                {
                    key = new TextValue { Line = first.Line, Text = first.Text };
                    index = close + 1;
                    return true;
                }
                if (first.Type == TokenType.Number)
                {
                    double number;
                    if (!double.TryParse(first.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out number))
                        number = first.Number;
                    key = new NumberValue { Line = first.Line, Value = number };
                    index = close + 1;
                    return true;
                }
                if (first.Type == TokenType.Word && (first.Text == "true" || first.Text == "false"))
                {
                    key = new BooleanValue { Line = first.Line, Value = first.Text == "true" };
                    index = close + 1;
                    return true;
                }
            }
            if (first.Type != TokenType.Word)
            {
                error = "a table key in brackets is quoted text, a number, true/false or a variable — like `Respect[\"Zaibatsu\"]`";
                return false;
            }
            string owner = "";
            int nameFrom = from;
            if (first.Text == "my" || first.Text == "me")
            {
                owner = "my";
                nameFrom = from + 1;
            }
            else if (first.Text == "other's")
            {
                owner = "other";
                nameFrom = from + 1;
            }
            else if (first.Text == "global")
            {
                nameFrom = from + 1;
            }
            if (nameFrom >= close)
            {
                error = "`" + first.Text + "` in a table key needs a variable name after it — like `Respect[my Gang]`";
                return false;
            }
            var parts = new List<string>();
            for (int i = nameFrom; i < close; i++)
            {
                if (words[i].Type != TokenType.Word)
                {
                    error = "a table key name in brackets is words — like `Respect[my Gang]`";
                    return false;
                }
                parts.Add(words[i].Text);
            }
            string name = string.Join(" ", parts);
            if (owner.Length == 0 && (name.Length == 0 || !char.IsUpper(name[0])))
            {
                error = "\u201C" + name + "\u201D is not a table key — quote text like `Respect[\"Zaibatsu\"]`, or name a variable starting with a capital letter";
                return false;
            }
            key = new VariableValue { Line = first.Line, Owner = owner, Name = name };
            index = close + 1;
            return true;
        }

        /// <summary>
        /// Tries a bracket table target `[my|global|other's] &lt;table&gt;[&lt;key&gt;]` starting at
        /// <paramref name="start"/> (GTA2 language upgrade 1 follow-up): used by `set`, `add`,
        /// `remove key`, `deduct` and `increase`. True with the table, key and <paramref name="next"/>
        /// after `]`; false with error null when the words do not have that shape, and false with
        /// a message when they look like it but the table name or brackets are wrong.
        /// </summary>
        public static bool TryReadBracketTarget(List<Token> words, int start, int end,
            out VariableValue table, out ValueNode key, out int next, out string error)
        {
            table = null;
            key = null;
            next = start;
            error = null;
            if (words == null || start >= end || words[start].Type != TokenType.Word)
                return false;
            int scan = start;
            if (words[scan].Text == "my" || words[scan].Text == "me" ||
                words[scan].Text == "global" || words[scan].Text == "other's")
                scan++;
            if (scan + 1 >= end || words[scan].Type != TokenType.Word ||
                words[scan + 1].Type != TokenType.Word || words[scan + 1].Text != "[")
                return false;
            int i = start;
            if (!TryReadTableRef(words, ref i, end, out table, out error))
                return false;
            if (!TryReadBracketKey(words, ref i, end, out key, out error))
                return false;
            next = i;
            return true;
        }

        /// <summary>True when a token from <paramref name="from"/> on still has `[` or `]`
        /// attached to a word or number, so a trigger value reader needs a split copy.</summary>
        public static bool NeedsBracketSplit(List<Token> words, int from)
        {
            for (int i = from; i < words.Count; i++)
            {
                Token t = words[i];
                if ((t.Type == TokenType.Word || t.Type == TokenType.Number) && !string.IsNullOrEmpty(t.Text) &&
                    t.Text.Length > 1 && (t.Text.IndexOf('[') >= 0 || t.Text.IndexOf(']') >= 0))
                    return true;
            }
            return false;
        }

        /// <summary>Splits `[` and `]` off adjacent word/number tokens from <paramref name="from"/>,
        /// returning a new token list (the lexer stays a whitespace splitter).</summary>
        public static List<Token> SplitBrackets(List<Token> words, int from)
        {
            var result = new List<Token>();
            for (int i = from; i < words.Count; i++)
            {
                Token t = words[i];
                if ((t.Type != TokenType.Word && t.Type != TokenType.Number) || string.IsNullOrEmpty(t.Text) ||
                    (t.Text.IndexOf('[') < 0 && t.Text.IndexOf(']') < 0))
                {
                    result.Add(t);
                    continue;
                }
                var buffer = new System.Text.StringBuilder();
                for (int c = 0; c < t.Text.Length; c++)
                {
                    char ch = t.Text[c];
                    if (ch == '[' || ch == ']')
                    {
                        AddBracketPiece(result, buffer, t.Line);
                        result.Add(new Token { Type = TokenType.Word, Text = ch.ToString(), Line = t.Line });
                    }
                    else
                    {
                        buffer.Append(ch);
                    }
                }
                AddBracketPiece(result, buffer, t.Line);
            }
            return result;
        }

        private static void AddBracketPiece(List<Token> pieces, System.Text.StringBuilder buffer, int line)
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

        /// <summary>
        /// Tries <c>random key of [my] &lt;table&gt;</c> starting at <paramref name="start"/>.
        /// False with error null when the words are not that shape.
        /// </summary>
        public static bool TryParseRandomKey(List<Token> words, int start, int end,
            out RandomTableKeyValue node, out int next, out string error)
        {
            node = null;
            next = start;
            error = null;
            if (words == null || start + 2 >= end || words[start].Type != TokenType.Word ||
                words[start].Text != "random" || words[start + 1].Type != TokenType.Word ||
                words[start + 1].Text != "key" || words[start + 2].Type != TokenType.Word ||
                words[start + 2].Text != "of")
                return false;
            int i = start + 3;
            if (!TryReadTableRef(words, ref i, end, out VariableValue table, out error))
            {
                error = error ?? RandomKeyShape;
                return false;
            }
            node = new RandomTableKeyValue { Line = words[start].Line, Table = table };
            next = i;
            return true;
        }

        /// <summary>Reads one key: a number, quoted text, true/false or a variable.</summary>
        public static bool TryReadKeyOperand(List<Token> words, ref int index, int end,
            out ValueNode key, out string error)
        {
            key = null;
            error = null;
            if (words == null || index >= end)
            {
                error = "`key` needs a key after it \u2014 like `Respect key \"Zaibatsu\"`";
                return false;
            }
            Token t = words[index];
            if (t.Type == TokenType.Number)
            {
                // The lexer keeps a signed number (`3` here; `-3` is its own token text).
                double number;
                if (!double.TryParse(t.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out number))
                    number = t.Number;
                index++;
                key = new NumberValue { Line = t.Line, Value = number };
                return true;
            }
            if (t.Type == TokenType.Str)
            {
                index++;
                key = new TextValue { Line = t.Line, Text = t.Text };
                return true;
            }
            if (t.Type == TokenType.Word)
            {
                if (t.Text == "true" || t.Text == "false")
                {
                    index++;
                    key = new BooleanValue { Line = t.Line, Value = t.Text == "true" };
                    return true;
                }
                if (t.Text == "my" || t.Text == "me" || t.Text == "other's" || t.Text == "global")
                {
                    string owner = t.Text == "my" || t.Text == "me" ? "my" : t.Text == "other's" ? "other" : "";
                    if (index + 1 >= end || words[index + 1].Type != TokenType.Word)
                    {
                        error = "`" + t.Text + "` in a table key needs a variable name after it \u2014 like `Respect key my Gang`";
                        return false;
                    }
                    key = new VariableValue { Line = t.Line, Owner = owner, Name = words[index + 1].Text };
                    index += 2;
                    return true;
                }
                if (char.IsUpper(t.Text[0]))
                {
                    index++;
                    key = new VariableValue { Line = t.Line, Name = t.Text };
                    return true;
                }
            }
            error = "a table key is a number, quoted text or a variable \u2014 like `Respect key \"Zaibatsu\"`";
            return false;
        }

        private static bool IsReservedTableWord(string word)
        {
            return word == "key" || word == "of" || word == "in" || word == "from" ||
                   word == "to" || word == "has" || word == "does" || word == "not" ||
                   word == "is" || word == "and";
        }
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

    /// <summary>
    /// The parser shared by the three value readers and the `run` statement for parameterized
    /// subroutine calls (GTA2 language upgrade 5): <c>run "&lt;name&gt;" [with &lt;v1&gt; and &lt;v2&gt;]</c>.
    /// Each argument is one plain value (number, quoted text, boolean, variable, `field`, `random`).
    /// `and` separates arguments; compute helpers or arithmetic in a variable first, because a
    /// helper like `min a and b` also uses `and`.
    /// </summary>
    public static class RunValues
    {
        public const string Shape =
            "`run` takes a block name, then optional arguments: `run \"cleanup\"` or `run \"award respect\" with gang and 5`";

        /// <summary>
        /// Tries one run call starting at <paramref name="start"/> (the <c>run</c> word) within
        /// <paramref name="end"/>. True with the block name and argument values; false with error
        /// null when the words do not start with <c>run</c>, and false with a message when the
        /// call is malformed.
        /// </summary>
        public static bool TryParseCall(List<Token> words, int start, int end, out string name,
            out List<ValueNode> args, out string error)
        {
            name = "";
            args = new List<ValueNode>();
            error = null;
            if (words == null || start < 0 || start >= end || words[start].Type != TokenType.Word ||
                words[start].Text != "run")
                return false;
            int withIndex = -1;
            for (int i = start + 1; i < end; i++)
            {
                if (words[i].Type == TokenType.Word && words[i].Text == "with")
                {
                    withIndex = i;
                    break;
                }
            }
            int nameEnd = withIndex < 0 ? end : withIndex;
            int nameStart = start + 1;
            if (nameStart >= nameEnd)
            {
                error = "`run` needs a block name — `run \"cleanup\"`";
                return false;
            }
            if (nameEnd - nameStart == 1 && words[nameStart].Type == TokenType.Str)
            {
                name = words[nameStart].Text;
            }
            else
            {
                for (int i = nameStart; i < nameEnd; i++)
                {
                    if (words[i].Type != TokenType.Word && words[i].Type != TokenType.Str)
                    {
                        error = "`run` takes a block name — `run \"cleanup\"`";
                        return false;
                    }
                    if (name.Length > 0)
                        name += " ";
                    name += words[i].Text;
                }
            }
            if (name.Trim().Length == 0)
            {
                error = "`run` needs a block name — `run \"cleanup\"`";
                return false;
            }
            if (withIndex < 0)
                return true;
            int argStart = withIndex + 1;
            if (argStart >= end)
            {
                error = "`with` needs an argument after it — like `run \"award respect\" with 5`";
                return false;
            }
            int segmentStart = argStart;
            for (int i = argStart; i <= end; i++)
            {
                bool atAnd = i < end && words[i].Type == TokenType.Word && words[i].Text == "and";
                if (i == end || atAnd)
                {
                    if (i == segmentStart)
                    {
                        error = i == argStart
                            ? "`with` needs an argument after it — like `run \"award respect\" with 5`"
                            : "`and` needs an argument after it — like `with gang and 5`";
                        return false;
                    }
                    if (!TryParseArg(words, segmentStart, i, out ValueNode arg, out string argError))
                    {
                        error = argError ?? Shape;
                        return false;
                    }
                    args.Add(arg);
                    segmentStart = i + 1;
                }
            }
            return true;
        }

        /// <summary>Reads one argument: exactly one plain value. Trailing words that are not
        /// part of a `field` or `random` value are a variable name, so `my X` and a bare global
        /// work; arithmetic and helpers are refused with a hint to use a variable first.</summary>
        public static bool TryParseArg(List<Token> words, int from, int toExclusive,
            out ValueNode node, out string error)
        {
            node = null;
            error = null;
            if (from >= toExclusive)
            {
                error = "an argument is missing";
                return false;
            }
            Token first = words[from];
            if (first.Type == TokenType.Number)
            {
                if (from + 1 != toExclusive)
                {
                    error = "an argument is one value — work out the arithmetic in a variable first, then pass the variable";
                    return false;
                }
                node = new NumberValue { Line = first.Line, Value = first.Number };
                return true;
            }
            if (first.Type == TokenType.Str)
            {
                if (from + 1 != toExclusive)
                {
                    error = "an argument is one value — quoted text stands alone";
                    return false;
                }
                node = new TextValue { Line = first.Line, Text = first.Text };
                return true;
            }
            if (first.Type != TokenType.Word)
            {
                error = "an argument is one value — a number, quoted text, or a variable";
                return false;
            }
            if (toExclusive - from == 1 && (first.Text == "true" || first.Text == "false"))
            {
                node = new BooleanValue { Line = first.Line, Value = first.Text == "true" };
                return true;
            }
            if (toExclusive - from == 1 && (first.Text == "me" || first.Text == "other"))
            {
                node = new ActorValue { Line = first.Line, Which = first.Text };
                return true;
            }
            if (first.Text == "field")
            {
                if (FieldValues.TryParse(words, from, toExclusive, out FieldValue field, out int next, out string fieldError) &&
                    next == toExclusive)
                {
                    node = field;
                    return true;
                }
                error = fieldError ?? FieldValues.Shape;
                return false;
            }
            if (first.Text == "random")
            {
                if (RandomValues.TryParse(words, from, toExclusive, out ValueNode pick, out string randomError))
                {
                    node = pick;
                    return true;
                }
                if (randomError != null)
                {
                    error = randomError;
                    return false;
                }
                int toIndex = -1;
                for (int i = from + 1; i < toExclusive; i++)
                {
                    if (words[i].Type == TokenType.Word && words[i].Text == "to")
                    {
                        toIndex = i;
                        break;
                    }
                }
                if (toIndex < 0 || toIndex == from + 1 || toIndex + 1 >= toExclusive ||
                    !TryParseArg(words, from + 1, toIndex, out ValueNode low, out _) ||
                    !TryParseArg(words, toIndex + 1, toExclusive, out ValueNode high, out _))
                {
                    error = "`random` needs a range in the shape `random <low> to <high>` — like `random 1 to 4`";
                    return false;
                }
                node = new RandomRangeValue { Line = first.Line, Min = low, Max = high };
                return true;
            }
            if (first.Text == "run")
            {
                error = "`run` cannot be an argument of another `run` — set a variable to the inner `run` first";
                return false;
            }
            if (IsValueHelperWord(first) || first.Text.IndexOf('(') >= 0 ||
                first.Text.IndexOf(')') >= 0 || first.Text.IndexOf(',') >= 0)
            {
                error = "an argument is one plain value — work out the helper in a variable first, then pass the variable";
                return false;
            }
            var variable = new VariableValue { Line = first.Line };
            int nameFrom = from;
            if (first.Text == "my" || first.Text == "me")
            {
                variable.Owner = "my";
                nameFrom = from + 1;
            }
            else if (first.Text == "global")
            {
                variable.Owner = "global";
                nameFrom = from + 1;
            }
            else if (first.Text == "other's")
            {
                variable.Owner = "other";
                nameFrom = from + 1;
            }
            else if (first.Text.Length > 1 && first.Text[0] == '-' && !char.IsDigit(first.Text[1]))
            {
                string stripped = first.Text.Substring(1);
                variable.Negated = true;
                if (stripped == "my" || stripped == "me")
                {
                    variable.Owner = "my";
                    nameFrom = from + 1;
                }
                else if (stripped == "other's")
                {
                    variable.Owner = "other";
                    nameFrom = from + 1;
                }
                else if (char.IsLetter(stripped[0]) && char.IsUpper(stripped[0]))
                {
                    variable.Name = stripped;
                    node = variable;
                    return true;
                }
                else
                {
                    error = "an argument is one value — a number, quoted text, or a variable";
                    return false;
                }
            }
            if (nameFrom >= toExclusive)
            {
                error = "an argument is missing";
                return false;
            }
            var parts = new List<string>();
            for (int i = nameFrom; i < toExclusive; i++)
            {
                if (words[i].Type != TokenType.Word)
                {
                    error = "an argument is one value — a number, quoted text, or a variable";
                    return false;
                }
                if (words[i].Text.Length == 1 && "+-*/".IndexOf(words[i].Text[0]) >= 0)
                {
                    error = "an argument is one value — work out the arithmetic in a variable first, then pass the variable";
                    return false;
                }
                if (words[i].Text.IndexOf('(') >= 0 || words[i].Text.IndexOf(')') >= 0 ||
                    words[i].Text.IndexOf(',') >= 0)
                {
                    error = "an argument is one plain value — work out the helper in a variable first, then pass the variable";
                    return false;
                }
                parts.Add(words[i].Text);
            }
            variable.Name = string.Join(" ", parts);
            node = variable;
            return true;
        }

        private static bool IsValueHelperWord(Token token)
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
            return token.Text.Length > 1 && token.Text[token.Text.Length - 1] == '%';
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
                case ValueHelper.Sqrt: return "sqrt";
                case ValueHelper.Sin: return "sin";
                case ValueHelper.Cos: return "cos";
                case ValueHelper.Atan2: return "atan2";
                case ValueHelper.Lerp: return "lerp";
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
                case ValueHelper.Atan2:
                    return $"atan2 {Describe(helper.First)} and {Describe(helper.Second)}";
                case ValueHelper.Lerp:
                    return $"lerp {Describe(helper.First)} and {Describe(helper.Second)} and {Describe(helper.Third)}";
                default:
                    return $"{HelperWord(helper.Kind)} {Describe(helper.First)}";
            }
        }

        private static string TableRef(VariableValue table)
        {
            if (table == null)
                return "";
            return table.Owner.Length == 0 ? table.Name : table.Owner + " " + table.Name;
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
                case TableKeyValue tk:
                    return TableRef(tk.Table) + " key " + Describe(tk.Key);
                case RandomTableKeyValue rk:
                    return "random key of " + TableRef(rk.Table);
                case VariableNamedValue vn:
                    return (vn.Owner.Length == 0 ? "" : vn.Owner + " ") + "variable named " + Describe(vn.Name);
                case RunValue run:
                {
                    var text = "run \"" + run.Name + "\"";
                    if (run.Args.Count > 0)
                    {
                        text += " with ";
                        for (int i = 0; i < run.Args.Count; i++)
                        {
                            if (i > 0)
                                text += " and ";
                            text += Describe(run.Args[i]);
                        }
                    }
                    return text;
                }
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
