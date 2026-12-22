using System;
using System.IO;
using Game;

/// <summary>
/// The shipped factory player keys (62f, Flax <c>Runtime/KeyboardDefaults.cs</c>).
///
/// <c>GameFiles/Keyboard.events</c> is the only place the starting keys live. Its
/// <c>when game starts</c> block writes the same <c>PlayerN &lt;Action&gt;Key</c> globals
/// <c>save bindings</c> writes, so the session applies this file first and then the player's own
/// saved keys — a saved rebind still wins over the factory value. Nothing here touches the
/// per-player map directly: the globals are the hand-off, exactly as they are for a normal rebind.
/// </summary>
public static class KeyboardDefaults
{
    public const string FileName = "Keyboard";

    /// <summary>
    /// Reads the shipped sheet. A project without GameFiles, a missing file or a broken one comes
    /// back as null with a message for the caller to warn with — never as an exception, so a bad
    /// data edit cannot stop the session from starting.
    /// </summary>
    public static ProgramFile Load(string gameFilesFolder, out string error)
    {
        error = "";
        if (string.IsNullOrEmpty(gameFilesFolder))
        {
            error = Missing("the project has no GameFiles folder");
            return null;
        }
        string path = Path.Combine(gameFilesFolder, FileName + ".events");
        if (!File.Exists(path))
        {
            error = Missing("there is no " + FileName + ".events in " + gameFilesFolder);
            return null;
        }
        try
        {
            return new EventParser().Parse(File.ReadAllText(path));
        }
        catch (Exception problem)
        {
            error = "`" + FileName + ".events` doesn't parse, so player keys start unbound until " +
                    "`rebind` or `save bindings` — " + problem.Message;
            return null;
        }
    }

    private static string Missing(string why)
    {
        return "I couldn't load the factory player keys: " + why + ". Player keys start unbound " +
               "until `rebind` or `save bindings`.";
    }

    /// <summary>
    /// Runs the sheet's <c>when game starts</c> blocks into the globals, ignoring every line that
    /// is not a player binding: a stray <c>set</c> must not write gameplay globals before the
    /// project's own sheets start. Both setting rows count — <c>Player1 ShootKey</c> and
    /// <c>Player2 ForwardButton</c> — and each is written under its canonical spelling, so a
    /// row with compact or odd casing still lands where <c>PlayerInput.LoadFrom</c> reads it.
    /// Returns how many bindings it wrote, so the caller can warn about a table with no rows.
    /// </summary>
    public static int Apply(ProgramFile program, EventVariables variables)
    {
        if (program == null || variables == null)
            return 0;
        VariableResolver resolve = variable =>
            variable.Owner.Length == 0 && variables.HasGlobal(variable.Name)
                ? variables.GetGlobal(variable.Name)
                : new ValueBox();
        Func<ValueNode, ValueBox> evaluate = node => ValueEvaluator.Evaluate(node, resolve);
        int applied = 0;
        foreach (EventNode node in program.Events)
        {
            if (node == null || TriggerClassifier.Classify(node.Trigger).Kind != TriggerKind.GameStart)
                continue;
            foreach (BodyLineNode line in node.Body)
            {
                if (line.IsCondition || line.IsOtherwise)
                    continue;
                if (!(line.Statement is SetNode set) || set.Target.Owner.Length != 0)
                    continue;
                // `Player1 TurnLeftKey` / `Player2 ForwardButton` — only the settings
                // `PlayerInput` reads count.
                int space = set.Target.Name.LastIndexOf(' ');
                if (space <= 0 || !PlayerInput.TryReadSettingName(
                        set.Target.Name.Substring(0, space),
                        set.Target.Name.Substring(space + 1), out int settingPlayer, out string settingAction, out bool settingIsButton))
                    continue;
                ValueBox value = set.Value is ExpressionValue expression
                    ? Expressions.Fold(expression, evaluate)
                    : evaluate(set.Value);
                variables.SetGlobal(settingIsButton
                    ? PlayerInput.ButtonSettingName(settingPlayer, settingAction)
                    : PlayerInput.SettingName(settingPlayer, settingAction), value);
                applied++;
            }
        }
        return applied;
    }
}
