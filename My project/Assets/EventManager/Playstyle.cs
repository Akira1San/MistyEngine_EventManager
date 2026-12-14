using System;

/// <summary>
/// The label a run's two counters add up to (Flax <c>Runtime/Playstyle.cs</c>, <c>Task_FPS</c>
/// Phase 10), ported whole. Stateless and pure: the numbers live in the sheet's ordinary globals
/// (<c>LethalCount</c> and <c>StealthCount</c>), and this is the rule they share, so a HUD or a
/// mission-end branch reads the same four labels.
///
/// <code>
/// Playstyle.Derive(0, 0, 0) == "clean"     // nobody was hurt, nothing was spared
/// Playstyle.Derive(3, 1, 0) == "lethal"    // kills outnumber takedowns
/// Playstyle.Derive(1, 3, 0) == "stealth"   // takedowns outnumber kills
/// Playstyle.Derive(2, 2, 0) == "mixed"     // level pegging
/// Playstyle.Derive(5, 4, 2) == "mixed"     // a bias wider than the gap keeps it mixed
/// </code>
///
/// <c>bias</c> is how far ahead one counter has to be before the run is called that way: 0 (the
/// default) means any lead counts, and 2 means a run only earns the label once it is three clear.
/// Negative counters and a negative bias are typos and are clamped, so a sheet that subtracts too
/// much cannot produce a fifth label.
/// </summary>
public static class Playstyle
{
    /// <summary>The global the sheet, or the runtime, writes the derived label to.</summary>
    public const string Variable = "Playstyle";

    /// <summary>No kill and no takedown: the run has not hurt anyone yet.</summary>
    public const string Clean = "clean";

    /// <summary>More non-lethal takedowns than kills.</summary>
    public const string Stealth = "stealth";

    /// <summary>More kills than non-lethal takedowns.</summary>
    public const string Lethal = "lethal";

    /// <summary>Both counters used, and neither ahead by more than the bias.</summary>
    public const string Mixed = "mixed";

    /// <summary>Any lead names the style; a game that wants a wider margin passes its own.</summary>
    public const double DefaultBias = 0.0;

    /// <summary>
    /// The global that switches the runtime's own derivation on. Flax content derives the label in
    /// words and writes <see cref="Variable"/> itself, so the runtime must stay out of the way: a
    /// scene that writes <c>PlaystyleAuto</c> as 1 asks the runtime to keep the global up to date,
    /// and a scene that never writes it keeps its own label untouched.
    /// </summary>
    public const string AutoVariable = "PlaystyleAuto";

    /// <summary>True when the runtime may derive the label — the scene opted in with
    /// <c>PlaystyleAuto</c> above 0.</summary>
    public static bool AutoWrites(double auto)
    {
        return auto > 0.0;
    }

    /// <summary>The label for two counters and the margin one has to lead by.</summary>
    public static string Derive(double lethal, double stealth, double bias)
    {
        lethal = Math.Max(0.0, lethal);
        stealth = Math.Max(0.0, stealth);
        bias = Math.Max(0.0, bias);

        if (lethal <= 0.0 && stealth <= 0.0)
            return Clean;
        if (lethal - stealth > bias)
            return Lethal;
        if (stealth - lethal > bias)
            return Stealth;
        return Mixed;
    }

    /// <summary>The label with <see cref="DefaultBias"/>, for a game that wants no margin.</summary>
    public static string Derive(double lethal, double stealth)
    {
        return Derive(lethal, stealth, DefaultBias);
    }

    /// <summary>True when the text is one of the four labels — what a sheet may compare against.</summary>
    public static bool IsLabel(string text)
    {
        return text == Clean || text == Stealth || text == Lethal || text == Mixed;
    }
}
