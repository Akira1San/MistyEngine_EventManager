using System.Collections.Generic;
using Game;

public enum TriggerKind
{
    Unknown,
    SceneStart,
    GameStart,
    Appears,
    KeyPressed,
    KeyHeld,
    KeyReleased,
    EverySeconds,
    MessageArrives,
    VarBecomes,
    VarChanges,
}

public class TriggerDescriptor
{
    public TriggerKind Kind = TriggerKind.Unknown;
    public string Name = "";
    public double Seconds;
    public double Value;
}

public class PushSignal
{
    public TriggerKind Kind = TriggerKind.Unknown;
    public string Name = "";
    public object Other;
}

public class PendingRun
{
    public int EventIndex;
    public int LineIndex;
    public bool Gate;
    public bool ConditionGate;
    public double ResumeAt;
}

public static class Triggers
{
    private static bool Is(string[] words, int index, string text)
    {
        return index < words.Length && words[index] == text;
    }

    public static TriggerDescriptor Classify(List<Token> trigger)
    {
        var words = new string[trigger.Count];
        for (int i = 0; i < trigger.Count; i++)
            words[i] = trigger[i].Text;

        if (Is(words, 0, "scene") && Is(words, 1, "starts"))
            return new TriggerDescriptor { Kind = TriggerKind.SceneStart };
        if (Is(words, 0, "game") && Is(words, 1, "starts"))
            return new TriggerDescriptor { Kind = TriggerKind.GameStart };
        if (Is(words, 0, "me") && Is(words, 1, "appears"))
            return new TriggerDescriptor { Kind = TriggerKind.Appears };
        if (Is(words, 0, "every") && trigger.Count >= 3 && trigger[1].Type == TokenType.Number && Is(words, 2, "seconds"))
            return new TriggerDescriptor { Kind = TriggerKind.EverySeconds, Seconds = trigger[1].Number };
        return new TriggerDescriptor { Kind = TriggerKind.Unknown };
    }
}