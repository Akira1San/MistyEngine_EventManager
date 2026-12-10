using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Game
{
    /// <summary>What one JSON value is. Kept small on purpose: a save file needs no more.</summary>
    public enum JsonKind
    {
        Null,
        Boolean,
        Number,
        String,
        Array,
        Object,
    }

    /// <summary>
    /// One JSON value: a tree built by <see cref="MiniJson"/> and read back by it. Object members
    /// keep the order they were set in, so the writer decides the file's key order, not a hash.
    /// Nothing here throws on a missing member: <see cref="At(string)"/> answers a null value, so a
    /// hand-edited or partial save is repaired while it is read (Task 40b).
    /// </summary>
    public sealed class JsonValue
    {
        public JsonKind Kind = JsonKind.Null;
        public bool Boolean;
        public double Number;
        public string Text = "";

        /// <summary>The array's items, in order.</summary>
        public List<JsonValue> Items = new List<JsonValue>();

        /// <summary>The object's members, in the order they were set.</summary>
        public List<KeyValuePair<string, JsonValue>> Members = new List<KeyValuePair<string, JsonValue>>();

        public static JsonValue MakeNull()
        {
            return new JsonValue { Kind = JsonKind.Null };
        }

        public static JsonValue Of(bool value)
        {
            return new JsonValue { Kind = JsonKind.Boolean, Boolean = value };
        }

        public static JsonValue Of(double value)
        {
            return new JsonValue { Kind = JsonKind.Number, Number = value };
        }

        public static JsonValue Of(string value)
        {
            return new JsonValue { Kind = JsonKind.String, Text = value ?? "" };
        }

        public static JsonValue NewArray()
        {
            return new JsonValue { Kind = JsonKind.Array };
        }

        public static JsonValue NewObject()
        {
            return new JsonValue { Kind = JsonKind.Object };
        }

        /// <summary>Appends one item to an array and returns this value, for chained building.</summary>
        public JsonValue Add(JsonValue value)
        {
            Items.Add(value ?? MakeNull());
            return this;
        }

        /// <summary>Sets a member (replacing it in place, keeping its position) and returns this value.</summary>
        public JsonValue Set(string name, JsonValue value)
        {
            string key = name ?? "";
            JsonValue stored = value ?? MakeNull();
            for (int i = 0; i < Members.Count; i++)
            {
                if (string.Equals(Members[i].Key, key, StringComparison.Ordinal))
                {
                    Members[i] = new KeyValuePair<string, JsonValue>(key, stored);
                    return this;
                }
            }
            Members.Add(new KeyValuePair<string, JsonValue>(key, stored));
            return this;
        }

        /// <summary>A member, or a null value when it is not there. The name is matched exactly
        /// first, then without case, so a hand-edited file still reads.</summary>
        public JsonValue At(string name)
        {
            string key = name ?? "";
            for (int i = 0; i < Members.Count; i++)
            {
                if (string.Equals(Members[i].Key, key, StringComparison.Ordinal))
                    return Members[i].Value ?? MakeNull();
            }
            for (int i = 0; i < Members.Count; i++)
            {
                if (string.Equals(Members[i].Key, key, StringComparison.OrdinalIgnoreCase))
                    return Members[i].Value ?? MakeNull();
            }
            return MakeNull();
        }

        /// <summary>An array item, or a null value when the index is past the end.</summary>
        public JsonValue At(int index)
        {
            return index >= 0 && index < Items.Count ? Items[index] : MakeNull();
        }

        public bool IsNull => Kind == JsonKind.Null;
        public bool IsNumber => Kind == JsonKind.Number;
        public bool IsString => Kind == JsonKind.String;

        /// <summary>The text when this is a string, else the fallback.</summary>
        public string AsText(string fallback = "")
        {
            return Kind == JsonKind.String ? Text : fallback;
        }

        public double AsNumber(double fallback = 0)
        {
            return Kind == JsonKind.Number ? Number : fallback;
        }

        public int AsInt(int fallback = 0)
        {
            if (Kind != JsonKind.Number)
                return fallback;
            if (Number < int.MinValue || Number > int.MaxValue)
                return fallback;
            return (int)Number;
        }

        public bool AsBoolean(bool fallback = false)
        {
            return Kind == JsonKind.Boolean ? Boolean : fallback;
        }
    }

    /// <summary>
    /// A small JSON reader and writer, because the port has no JSON package and the harness must
    /// be able to run the same code as the game (Task 40b). It writes pretty-printed JSON with
    /// invariant numbers, so a comma-decimal machine writes the same file any other machine reads.
    /// It reads strict JSON: no comments, no trailing commas, no trailing text.
    /// </summary>
    public static class MiniJson
    {
        private const int MaxDepth = 64;

        /// <summary>The text for one value. <paramref name="pretty"/> indents with two spaces.</summary>
        public static string Write(JsonValue value, bool pretty = true)
        {
            var text = new StringBuilder();
            WriteValue(text, value ?? JsonValue.MakeNull(), pretty, 0);
            return text.ToString();
        }

        /// <summary>Parses one JSON value. A damaged text returns false with a sentence, never an exception.</summary>
        public static bool TryParse(string text, out JsonValue value, out string error)
        {
            value = null;
            error = "";
            if (text == null)
            {
                error = "There is no JSON text to read.";
                return false;
            }
            int index = 0;
            try
            {
                value = ParseValue(text, ref index, 0);
            }
            catch (FormatException problem)
            {
                value = null;
                error = problem.Message;
                return false;
            }
            SkipSpace(text, ref index);
            if (index != text.Length)
            {
                value = null;
                error = "Unexpected text after the JSON value.";
                return false;
            }
            return true;
        }

        /// <summary>A number the way the save writes it: whole numbers without a decimal point,
        /// every other number in its shortest round-trip form. Always invariant.</summary>
        public static string NumberText(double number)
        {
            if (double.IsNaN(number) || double.IsInfinity(number))
                return "0";
            if (number == Math.Floor(number) && Math.Abs(number) < 1e15)
                return ((long)number).ToString(CultureInfo.InvariantCulture);
            return number.ToString("R", CultureInfo.InvariantCulture);
        }

        private static void WriteValue(StringBuilder text, JsonValue value, bool pretty, int depth)
        {
            switch (value.Kind)
            {
                case JsonKind.Boolean:
                    text.Append(value.Boolean ? "true" : "false");
                    return;
                case JsonKind.Number:
                    text.Append(NumberText(value.Number));
                    return;
                case JsonKind.String:
                    WriteString(text, value.Text);
                    return;
                case JsonKind.Array:
                    WriteArray(text, value, pretty, depth);
                    return;
                case JsonKind.Object:
                    WriteObject(text, value, pretty, depth);
                    return;
                default:
                    text.Append("null");
                    return;
            }
        }

        private static void WriteArray(StringBuilder text, JsonValue value, bool pretty, int depth)
        {
            if (value.Items.Count == 0)
            {
                text.Append("[]");
                return;
            }
            text.Append('[');
            for (int i = 0; i < value.Items.Count; i++)
            {
                if (i > 0)
                    text.Append(',');
                NewLine(text, pretty, depth + 1);
                WriteValue(text, value.Items[i] ?? JsonValue.MakeNull(), pretty, depth + 1);
            }
            NewLine(text, pretty, depth);
            text.Append(']');
        }

        private static void WriteObject(StringBuilder text, JsonValue value, bool pretty, int depth)
        {
            if (value.Members.Count == 0)
            {
                text.Append("{}");
                return;
            }
            text.Append('{');
            for (int i = 0; i < value.Members.Count; i++)
            {
                if (i > 0)
                    text.Append(',');
                NewLine(text, pretty, depth + 1);
                WriteString(text, value.Members[i].Key);
                text.Append(pretty ? ": " : ":");
                WriteValue(text, value.Members[i].Value ?? JsonValue.MakeNull(), pretty, depth + 1);
            }
            NewLine(text, pretty, depth);
            text.Append('}');
        }

        private static void NewLine(StringBuilder text, bool pretty, int depth)
        {
            if (!pretty)
                return;
            text.Append('\n');
            text.Append(' ', depth * 2);
        }

        private static void WriteString(StringBuilder text, string value)
        {
            text.Append('"');
            string source = value ?? "";
            for (int i = 0; i < source.Length; i++)
            {
                char c = source[i];
                switch (c)
                {
                    case '"':
                        text.Append("\\\"");
                        break;
                    case '\\':
                        text.Append("\\\\");
                        break;
                    case '\b':
                        text.Append("\\b");
                        break;
                    case '\f':
                        text.Append("\\f");
                        break;
                    case '\n':
                        text.Append("\\n");
                        break;
                    case '\r':
                        text.Append("\\r");
                        break;
                    case '\t':
                        text.Append("\\t");
                        break;
                    default:
                        if (c < 0x20)
                        {
                            text.Append("\\u");
                            text.Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            text.Append(c);
                        }
                        break;
                }
            }
            text.Append('"');
        }

        private static JsonValue ParseValue(string text, ref int index, int depth)
        {
            if (depth > MaxDepth)
                throw new FormatException("The JSON is nested too deeply.");
            SkipSpace(text, ref index);
            if (index >= text.Length)
                throw new FormatException("The JSON ends before its value.");
            char c = text[index];
            switch (c)
            {
                case '{':
                    return ParseObject(text, ref index, depth);
                case '[':
                    return ParseArray(text, ref index, depth);
                case '"':
                    return JsonValue.Of(ParseString(text, ref index));
                case 't':
                    Expect(text, ref index, "true");
                    return JsonValue.Of(true);
                case 'f':
                    Expect(text, ref index, "false");
                    return JsonValue.Of(false);
                case 'n':
                    Expect(text, ref index, "null");
                    return JsonValue.MakeNull();
                default:
                    return JsonValue.Of(ParseNumber(text, ref index));
            }
        }

        private static JsonValue ParseObject(string text, ref int index, int depth)
        {
            var value = JsonValue.NewObject();
            index++; // '{'
            SkipSpace(text, ref index);
            if (index < text.Length && text[index] == '}')
            {
                index++;
                return value;
            }
            while (true)
            {
                SkipSpace(text, ref index);
                if (index >= text.Length || text[index] != '"')
                    throw new FormatException("A JSON object member needs a quoted name.");
                string name = ParseString(text, ref index);
                SkipSpace(text, ref index);
                if (index >= text.Length || text[index] != ':')
                    throw new FormatException("A JSON object member needs a colon.");
                index++;
                value.Set(name, ParseValue(text, ref index, depth + 1));
                SkipSpace(text, ref index);
                if (index >= text.Length)
                    throw new FormatException("The JSON object ends before its closing brace.");
                if (text[index] == ',')
                {
                    index++;
                    continue;
                }
                if (text[index] == '}')
                {
                    index++;
                    return value;
                }
                throw new FormatException("A JSON object member needs a comma or a closing brace.");
            }
        }

        private static JsonValue ParseArray(string text, ref int index, int depth)
        {
            var value = JsonValue.NewArray();
            index++; // '['
            SkipSpace(text, ref index);
            if (index < text.Length && text[index] == ']')
            {
                index++;
                return value;
            }
            while (true)
            {
                value.Add(ParseValue(text, ref index, depth + 1));
                SkipSpace(text, ref index);
                if (index >= text.Length)
                    throw new FormatException("The JSON array ends before its closing bracket.");
                if (text[index] == ',')
                {
                    index++;
                    continue;
                }
                if (text[index] == ']')
                {
                    index++;
                    return value;
                }
                throw new FormatException("A JSON array item needs a comma or a closing bracket.");
            }
        }

        private static string ParseString(string text, ref int index)
        {
            var value = new StringBuilder();
            index++; // '"'
            while (true)
            {
                if (index >= text.Length)
                    throw new FormatException("The JSON string ends before its closing quote.");
                char c = text[index++];
                if (c == '"')
                    return value.ToString();
                if (c != '\\')
                {
                    value.Append(c);
                    continue;
                }
                if (index >= text.Length)
                    throw new FormatException("The JSON string ends inside an escape.");
                char escape = text[index++];
                switch (escape)
                {
                    case '"':
                        value.Append('"');
                        break;
                    case '\\':
                        value.Append('\\');
                        break;
                    case '/':
                        value.Append('/');
                        break;
                    case 'b':
                        value.Append('\b');
                        break;
                    case 'f':
                        value.Append('\f');
                        break;
                    case 'n':
                        value.Append('\n');
                        break;
                    case 'r':
                        value.Append('\r');
                        break;
                    case 't':
                        value.Append('\t');
                        break;
                    case 'u':
                        if (index + 4 > text.Length)
                            throw new FormatException("The JSON string ends inside a \\u escape.");
                        string digits = text.Substring(index, 4);
                        if (!int.TryParse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
                            throw new FormatException("A JSON \\u escape is not four hex digits.");
                        value.Append((char)code);
                        index += 4;
                        break;
                    default:
                        throw new FormatException("A JSON string has an unknown escape.");
                }
            }
        }

        private static double ParseNumber(string text, ref int index)
        {
            int start = index;
            if (index < text.Length && text[index] == '-')
                index++;
            while (index < text.Length && char.IsDigit(text[index]))
                index++;
            if (index < text.Length && text[index] == '.')
            {
                index++;
                while (index < text.Length && char.IsDigit(text[index]))
                    index++;
            }
            if (index < text.Length && (text[index] == 'e' || text[index] == 'E'))
            {
                index++;
                if (index < text.Length && (text[index] == '+' || text[index] == '-'))
                    index++;
                while (index < text.Length && char.IsDigit(text[index]))
                    index++;
            }
            string literal = text.Substring(start, index - start);
            if (!double.TryParse(literal, NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
                throw new FormatException("That is not a JSON number.");
            return number;
        }

        private static void Expect(string text, ref int index, string literal)
        {
            if (index + literal.Length > text.Length ||
                !string.Equals(text.Substring(index, literal.Length), literal, StringComparison.Ordinal))
            {
                throw new FormatException("That is not a JSON value.");
            }
            index += literal.Length;
        }

        private static void SkipSpace(string text, ref int index)
        {
            while (index < text.Length && (text[index] == ' ' || text[index] == '\t' || text[index] == '\n' || text[index] == '\r'))
                index++;
        }
    }
}
