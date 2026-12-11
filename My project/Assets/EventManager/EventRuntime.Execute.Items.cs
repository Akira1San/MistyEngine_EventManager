using Game;
using Misty;

/// <summary>
/// Item and ability verbs (section 63 follow-up): spawn, destroy, use, loot, cooldown,
/// cast and skill points.
/// </summary>
public partial class EventRuntime
{
    private void ExecuteItems(EventContext context, ActionSpec spec)
    {
        switch (spec.Verb)
        {
            case ActionVerb.Spawn:
                SpawnAction(context, spec);
                break;
            case ActionVerb.Destroy:
            {
                GameObject go = ResolveActor(context, spec.Thing);
                if (go != null)
                {
                    Misty.Object.Destroy(go);
                    spawnedRoots.Forget(go);
                }
                break;
            }
            case ActionVerb.Use:
                DoUse(context, spec);
                break;
            case ActionVerb.SpawnLoot:
                ExecuteLoot(context, spec, false);
                break;
            case ActionVerb.RollLoot:
                ExecuteLoot(context, spec, true);
                break;
            case ActionVerb.Cast:
                ExecuteCast(context, spec);
                break;
            case ActionVerb.SpendSkillPoint:
                ExecuteSpendSkillPoint(context, spec);
                break;
            case ActionVerb.ResetSkills:
                ExecuteResetSkills(context);
                break;
            case ActionVerb.PutOnCooldown:
            {
                // `put "stim" on cooldown for 10 seconds` (38d): one shared named timer, the
                // same table `cast` and `reload` use. A body is needed, so a global sheet is told
                // once instead of silently timing nothing.
                if (string.IsNullOrEmpty(spec.Thing))
                    break;
                if (context.Me == null)
                {
                    if (warnedActions.Add("put cooldown"))
                        Debug.Log("EventRuntime: `put … on cooldown` needs an actor — run it on the unit's own sheet.");
                    break;
                }
                double seconds = spec.AmountNode != null
                    ? ValueEvaluator.Evaluate(spec.AmountNode, context.Resolve).AsNumber()
                    : spec.HasNumber ? spec.Number : 0;
                if (seconds < 0)
                    seconds = 0;
                Timers.Start(context.Me, spec.Thing, seconds);
                break;
            }
            default:
                break;
        }
    }
}
