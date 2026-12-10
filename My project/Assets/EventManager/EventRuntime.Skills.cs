using System.Collections.Generic;
using Game;
using Misty;

public partial class EventRuntime
{
    /// <summary>What each skill level applied, so `reset skills` takes back exactly that (39b).</summary>
    private readonly SkillEffects skillEffects = new SkillEffects();
    /// <summary>One warning per skill word that needs an actor.</summary>
    private readonly HashSet<string> warnedSkillActions = new HashSet<string>();

    /// <summary>The records `reset skills` reads, exposed for a test or a save.</summary>
    public SkillEffects SkillRecords { get { return skillEffects; } }

    /// <summary>
    /// `spend skill point on "Fire Mastery"` (39b, Flax `SkillTree.Learn`): spends one point,
    /// raises the level, applies the node's stat / permanent buff / spell unlock, then raises
    /// `when skill learned "<skill>"` once for this level (and `when buff ... starts` if the
    /// passive began). A refusal is silent — the sheet gates itself with `my skill points` and
    /// `my "<skill>" is maxed`.
    /// </summary>
    internal void ExecuteSpendSkillPoint(EventContext context, ActionSpec spec)
    {
        if (context.Me == null || context.Sheet == null)
        {
            if (warnedSkillActions.Add("spend"))
                Debug.Log("EventRuntime: `spend skill point` needs an actor — run it on the unit's own sheet.");
            return;
        }
        if (string.IsNullOrEmpty(spec.Thing))
            return;

        SkillSpendResult outcome = SkillTree.Learn(context.Sheet.Variables, Buffs, skillEffects,
            context.Me, spec.Thing, out SkillEffect effect);
        if (outcome != SkillSpendResult.Success)
            return;

        string learned = effect != null && !string.IsNullOrEmpty(effect.Skill)
            ? effect.Skill
            : SkillData.CanonicalFor(context.Sheet.Variables, spec.Thing) ?? spec.Thing;
        RaisePush(context.Me, new PushSignal
        {
            Kind = TriggerKind.SkillLearned,
            Name = learned,
            Other = context.Me,
        });
        if (effect != null && effect.BuffStarted && !string.IsNullOrEmpty(effect.Buff))
            RaisePush(context.Me, new PushSignal
            {
                Kind = TriggerKind.BuffStarts,
                Name = effect.Buff,
                Other = context.Me,
            });
    }

    /// <summary>
    /// `reset skills` (39b, Flax `SkillTree.Reset`): clears every learned level, takes back the
    /// recorded stat adds and permanent buffs, refunds one point per level actually bought, then
    /// raises `when skills reset` once on the actor's sheet.
    /// </summary>
    internal void ExecuteResetSkills(EventContext context)
    {
        if (context.Me == null || context.Sheet == null)
        {
            if (warnedSkillActions.Add("reset"))
                Debug.Log("EventRuntime: `reset skills` needs an actor — run it on the unit's own sheet.");
            return;
        }
        SkillTree.Reset(context.Sheet.Variables, Buffs, skillEffects, context.Me);
        RaisePush(context.Me, new PushSignal
        {
            Kind = TriggerKind.SkillsReset,
            Other = context.Me,
        });
    }
}
