using System;
using Game;

/// <summary>
/// The runtime half of <see cref="Playstyle"/> (Flax <c>Runtime/Playstyle.cs</c>, <c>Task_FPS</c>
/// Phase 10). Flax had no caller: its shipped sheets derived the label in words. This port has no
/// C# HUD either, so the tick can keep the one global a sheet gates on up to date — <c>Playstyle</c>
/// — and writes it only when the label changes, so a `when Playstyle changes` block does not wake
/// sixty times a second.
///
/// <b>It is opt-in, and that is the point:</b> Flax content writes <c>Playstyle</c> itself from the
/// same two counters, and a runtime that also wrote it would silently overwrite the words. So the
/// tick does nothing until the scene writes <c>PlaystyleAuto</c> as 1. Without that global a sheet's
/// own label is left exactly as its words wrote it.
///
/// <b>What an opted-in scene writes:</b> the two counters as ordinary globals (<c>LethalCount</c>,
/// <c>StealthCount</c>), <c>PlaystyleAuto</c> as 1, and, if it wants a margin, <c>PlaystyleBias</c>.
/// A counter that was never written counts as 0, so a scene that writes neither reads `clean`.
/// </summary>
public partial class EventRuntime
{
    /// <summary>The global holding the run's kill count (Flax's sheet counter).</summary>
    public const string PlaystyleLethalVariable = "LethalCount";

    /// <summary>The global holding the run's non-lethal takedown count.</summary>
    public const string PlaystyleStealthVariable = "StealthCount";

    /// <summary>The global holding the margin one counter must lead by (Flax passed it in words).</summary>
    public const string PlaystyleBiasVariable = "PlaystyleBias";

    /// <summary>The global that turns this tick on: <see cref="Playstyle.AutoVariable"/>.</summary>
    public const string PlaystyleAutoVariable = Playstyle.AutoVariable;

    /// <summary>The label written last, so a global a sheet overwrote is put back.</summary>
    private string lastPlaystyle;

    /// <summary>
    /// Writes the derived label when it changed. It reads the numbers a sheet keeps, so it runs
    /// after the bodies have moved and before the pushes are drained: a mission-end gate written as
    /// `when Playstyle becomes "lethal"` sees this tick's answer.
    /// </summary>
    private void TickPlaystyle()
    {
        EventVariables variables = Variables;
        if (variables == null)
            return;
        // Opt-in: a sheet that derives the label in words, as Flax content does, keeps its own
        // `Playstyle` value. Only a scene that wrote `PlaystyleAuto` above 0 hands it to the runtime.
        if (!Playstyle.AutoWrites(GlobalNumber(variables, PlaystyleAutoVariable)))
            return;
        double lethal = GlobalNumber(variables, PlaystyleLethalVariable);
        double stealth = GlobalNumber(variables, PlaystyleStealthVariable);
        double bias = GlobalNumber(variables, PlaystyleBiasVariable, Playstyle.DefaultBias);
        string label = Playstyle.Derive(lethal, stealth, bias);
        if (label == lastPlaystyle &&
            variables.HasGlobal(Playstyle.Variable) &&
            string.Equals(variables.GetGlobal(Playstyle.Variable).AsText(), label, StringComparison.Ordinal))
            return;
        lastPlaystyle = label;
        variables.SetGlobal(Playstyle.Variable, ValueBox.OfText(label));
    }

    /// <summary>A global as a number, 0 when no sheet wrote it — never a warning for a counter a
    /// scene does not keep.</summary>
    private static double GlobalNumber(EventVariables variables, string name, double fallback = 0.0)
    {
        return variables.HasGlobal(name) ? variables.GetGlobal(name).AsNumber() : fallback;
    }
}
