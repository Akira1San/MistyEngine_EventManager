using System;
using Game;

/// <summary>The four parameter kinds Misty's <c>Animator</c> can write and read by name
/// (<c>SetFloat</c>/<c>SetInteger</c>/<c>SetBool</c>/<c>SetTrigger</c>), plus <see cref="Unknown"/>
/// for a word that is not one of them. There is no parameter enumeration in the C# API, so a
/// sheet always names the kind.</summary>
public enum AnimParamKind
{
    Unknown,
    Float,
    Integer,
    Bool,
    Trigger,
}

/// <summary>
/// The engine-free half of the animator parameter words (§58 / 62e). It knows the kind words and
/// the rule that compares a stored parameter value with the value a sheet wrote, so the harness
/// can test both without an <c>Animator</c>. The reading and writing themselves live in
/// <c>EventRuntime.Anim.cs</c>, because only the engine can do those.
/// </summary>
public static class AnimParams
{
    /// <summary>`float` / `bool` / `integer` (also `int`) / `trigger` — the word after `set anim`.</summary>
    public static AnimParamKind KindOfWord(string word)
    {
        switch (word)
        {
            case "float": return AnimParamKind.Float;
            case "integer":
            case "int": return AnimParamKind.Integer;
            case "bool":
            case "boolean": return AnimParamKind.Bool;
            case "trigger": return AnimParamKind.Trigger;
            default: return AnimParamKind.Unknown;
        }
    }

    /// <summary>The word a warning uses for a kind.</summary>
    public static string NameOf(AnimParamKind kind)
    {
        switch (kind)
        {
            case AnimParamKind.Float: return "float";
            case AnimParamKind.Integer: return "integer";
            case AnimParamKind.Bool: return "bool";
            case AnimParamKind.Trigger: return "trigger";
            default: return "unknown";
        }
    }

    /// <summary>
    /// True when the value a sheet wrote on the right of `is` asks for a bool read: the words
    /// `on` / `off` / `true` / `false` / `yes` / `no`, or a Boolean value. The read uses this to
    /// try <c>GetBool</c> before <c>GetFloat</c>, because a bool parameter read as a float is a
    /// value the sheet did not write.
    /// </summary>
    public static bool WantsBoolean(ValueBox wanted)
    {
        if (wanted == null)
            return false;
        if (wanted.Kind == ValueKind.Boolean)
            return true;
        if (wanted.Kind != ValueKind.Text)
            return false;
        string text = wanted.Text ?? "";
        return string.Equals(text, "on", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(text, "off", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(text, "true", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(text, "false", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(text, "yes", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(text, "no", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The comparison behind `<actor> anim "<name>" is <value>`: a bool parameter against an
    /// on/off word, otherwise a number with a small tolerance (a float and an integer parameter
    /// both answer as numbers). A box of no kind never matches.
    /// </summary>
    public static bool Same(ValueBox actual, ValueBox wanted)
    {
        if (actual == null || wanted == null || actual.IsNone())
            return false;
        if (WantsBoolean(wanted))
        {
            bool target = wanted.Kind == ValueKind.Boolean
                ? wanted.Boolean
                : IsYes(wanted.Text);
            return actual.AsBoolean() == target;
        }
        return Math.Abs(actual.AsNumber() - wanted.AsNumber()) <= 0.0001;
    }

    /// <summary>`on` / `yes` / `true` (and any number but 0) read as true; `off` / `no` /
    /// `false` as false.</summary>
    public static bool IsYes(string text)
    {
        if (string.IsNullOrEmpty(text))
            return false;
        return string.Equals(text, "on", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(text, "yes", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(text, "true", StringComparison.OrdinalIgnoreCase);
    }
}
