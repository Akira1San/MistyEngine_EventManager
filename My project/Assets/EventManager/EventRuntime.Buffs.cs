using System.Collections.Generic;
using Game;
using Misty;

public partial class EventRuntime
{
    private readonly Buffs buffs = new Buffs();
    /// <summary>One warning per target a buff line names but the scene does not hold.</summary>
    private readonly HashSet<string> warnedBuffTargets = new HashSet<string>();

    /// <summary>The buff table `add buff`, `remove buff` and `my "stim" time left` read (38c).</summary>
    public Buffs Buffs { get { return buffs; } }

    /// <summary>
    /// Advances every buff and raises `when buff ... ends` before the tick's push drain, so the
    /// event runs in the tick the timer ran out and the stats are already restored when it does.
    /// </summary>
    internal void TickBuffs(double delta)
    {
        foreach (BuffEnd end in buffs.Tick(delta))
        {
            RaisePush(end.Actor, new PushSignal
            {
                Kind = TriggerKind.BuffEnds,
                Name = end.Name,
                Other = end.Source,
            });
        }
    }

    /// <summary>
    /// Runs one buff line (38c, Flax `BuffCommands.ExecuteAdd` / `ExecuteRemove`): resolves the
    /// target, evaluates the modifiers, applies the rule and raises `when buff ... starts` only
    /// when a fresh copy began (a refresh does not re-fire).
    /// </summary>
    internal bool ExecuteBuff(EventContext context, BuffNode node)
    {
        if (context == null || node == null)
            return false;
        GameObject target = ResolveActor(context, node.Target);
        if (target == null)
        {
            if (warnedBuffTargets.Add((node.Target ?? "") + ":" + node.Name))
                Debug.Log("EventRuntime: I couldn't find the actor \"" + node.Target + "\" to put the buff on.");
            return false;
        }
        // The buffed actor's own store, so its sheet reads its own `my Speed` (one store per
        // sheet in this port, where Flax had one for the whole game).
        EventVariables variables = VariablesFor(target, context);

        if (node.Remove)
        {
            if (!buffs.Remove(target, node.Name))
                return false;
            RaisePush(target, new PushSignal
            {
                Kind = TriggerKind.BuffEnds,
                Name = node.Name,
                Other = context.Me,
            });
            return true;
        }

        double duration = ValueEvaluator.Evaluate(node.Duration, context.Resolve).AsNumber();
        var buff = new BuffInstance
        {
            Name = node.Name,
            Duration = duration,
            Remaining = duration,
            Rule = node.Rule,
            Source = context.Me,
        };
        foreach (BuffModifierWord word in node.Modifiers)
        {
            if (string.IsNullOrEmpty(word.Stat))
                continue;
            double value = ValueEvaluator.Evaluate(word.Value, context.Resolve).AsNumber();
            var modifier = new BuffModifier
            {
                Stat = word.Stat,
                HasAmount = !word.Multiply,
                HasMultiplier = word.Multiply,
            };
            if (word.Multiply)
                modifier.Multiplier = value;
            else
                modifier.Amount = value;
            buff.Modifiers.Add(modifier);
        }

        if (!buffs.Add(variables, target, buff, out bool started))
            return false;
        if (started)
            RaisePush(target, new PushSignal
            {
                Kind = TriggerKind.BuffStarts,
                Name = buff.Name,
                Other = context.Me,
            });
        return true;
    }
}
