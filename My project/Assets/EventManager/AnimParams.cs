using System;
using Game;

/// <summary>The four parameter kinds Misty's <c>Animator</c> can write and read by name
/// (<c>SetFloat</c>/<c>SetInteger</c>/<c>SetBool</c>/<c>SetTrigger</c>), plus <see cref="Unknown"/>
/// for a word that is not one of them. The current C# API can enumerate a controller's
/// parameters, but a sheet still names the kind on a write; the enumeration is used to check
/// that the named kind is the parameter's real kind.</summary>
public enum AnimParamKind
{
    Unknown,
    Float,
    Integer,
    Bool,
    Trigger,
}

/// <summary>Which Misty animation component a `play anim` play is running on. Misty has two:
/// the controller-driven <c>Animator</c> (states, parameters, layers) and the legacy direct-clip
/// <c>Animation</c> component (simple top-down actors with no state machine). The sheet word is
/// the same for both; the runtime records which one actually started the play so the
/// `when anim ...` polls can read the right engine state.</summary>
public enum AnimBackend
{
    Unknown,
    Animator,
    Animation,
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

    /// <summary>Maps an enumerated <c>AnimatorControllerParameterType</c> numeric value
    /// (Float 1, Int 3, Bool 4, Trigger 9) to a sheet kind — from the numbers, so this file
    /// stays engine-free while the runtime reads <c>Animator.parameters</c>.</summary>
    public static AnimParamKind KindOfTypeCode(int code)
    {
        switch (code)
        {
            case 1: return AnimParamKind.Float;
            case 3: return AnimParamKind.Integer;
            case 4: return AnimParamKind.Bool;
            case 9: return AnimParamKind.Trigger;
            default: return AnimParamKind.Unknown;
        }
    }

    /// <summary>Chooses the playback backend for one target actor: an Animator wins when the
    /// actor has one (every controller/parameter sheet does), otherwise the legacy Animation
    /// component drives simple clips, otherwise nothing can play.</summary>
    public static AnimBackend Choose(bool hasAnimator, bool hasAnimation)
    {
        if (hasAnimator)
            return AnimBackend.Animator;
        if (hasAnimation)
            return AnimBackend.Animation;
        return AnimBackend.Unknown;
    }

    /// <summary>The 0..1 progress inside one loop of an <c>AnimatorStateInfo.normalizedTime</c>.
    /// Misty's normalized time keeps growing while a state loops (1.5 is halfway through the
    /// second loop), so a looping state's progress is its fractional part; an exact loop
    /// boundary reads as the end of the loop that just finished. A non-looping state clamps at
    /// 1. NaN or negative readings (no state found yet) read as 0.</summary>
    public static double FractionalTime(double normalizedTime, bool loop)
    {
        if (double.IsNaN(normalizedTime) || normalizedTime <= 0)
            return 0;
        if (!loop)
            return normalizedTime >= 1.0 ? 1.0 : normalizedTime;
        double frac = normalizedTime - Math.Floor(normalizedTime);
        return frac == 0.0 ? 1.0 : frac;
    }

    /// <summary>Which loop of a looping state a normalized time is in (0-based).</summary>
    public static int LoopIndex(double normalizedTime)
    {
        if (double.IsNaN(normalizedTime) || normalizedTime <= 0)
            return 0;
        return (int)Math.Floor(normalizedTime);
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
