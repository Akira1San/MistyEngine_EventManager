using Game;
using Misty;

/// <summary>
/// Stats and player verbs (section 63 follow-up): set, add, damage, aim, enemy type, player
/// join/death/kills and time scale.
/// </summary>
public partial class EventRuntime
{
    private void ExecuteStats(EventContext context, ActionSpec spec)
    {
        switch (spec.Verb)
        {
            case ActionVerb.SetTimeScale:
            {
                if (!spec.HasNumber)
                {
                    if (warnedActions.Add("timescale-non"))
                        Debug.Log("EventRuntime: set time scale needs a number — like \"set time scale to 0\" (pause) or \"set time scale to 1\" (resume)");
                    break;
                }
                TimeScale = spec.Number;
                if (TimeScale < 0)
                    TimeScale = 0;
                break;
            }
            case ActionVerb.EnemyType:
            {
                string typeName = (string.IsNullOrEmpty(spec.Thing) || spec.Thing == "my")
                    ? (context.Me != null ? context.Me.name : "")
                    : spec.Thing;
                // The type copies its stats onto the actor (`my Speed`, `my Health`, `my Hostile` …)
                // and writes canonical `my Type` (Flax EnemyTypes.Apply). An unknown type writes
                // nothing, as in Flax, and says which names do exist.
                if (!EnemyTypes.Apply(context, typeName) && warnedEnemyTypes.Add(typeName))
                {
                    Debug.Log("EventRuntime: no enemy type \"" + typeName +
                              "\" — known types: " + EnemyTypes.KnownTypeNames() + " (nothing was written)");
                }
                break;
            }
            case ActionVerb.PlayerJoins:
            {
                PlayerState ps = Player((int)spec.Number);
                // The sheet that declares a join is that player's body when the scene has no
                // actor named `Player<n>` (13.7g).
                if (ps.Actor == null && context.Me != null)
                    ps.Actor = context.Me;
                if (!ps.Joined)
                {
                    ps.Joined = true;
                    ps.JoinVersion++;
                }
                break;
            }
            case ActionVerb.PlayerDies:
            {
                PlayerState ps = Player((int)spec.Number);
                if (!ps.Dead)
                {
                    ps.Dead = true;
                    ps.DeathVersion++;
                }
                if (AllJoinedPlayersDead())
                    allPlayersDeadVersion++;
                break;
            }
            case ActionVerb.PlayerKills:
            {
                PlayerState killer = Player((int)spec.Number);
                int victimId;
                if (int.TryParse(spec.To, out victimId))
                {
                    PlayerState victim = Player(victimId);
                    if (!victim.Dead)
                    {
                        victim.Dead = true;
                        victim.DeathVersion++;
                    }
                }
                killer.KillVersion++;
                killer.Score++;
                // `Player1 Score` / `Player1 Kills` read back what this action just counted
                // (13.7f): the number a sheet reads is the one the counter holds.
                EventVariables playerVariables = context.Sheet != null ? context.Sheet.Variables : null;
                Players.Write(playerVariables, killer.Id, "Score", killer.Score);
                Players.Write(playerVariables, killer.Id, "Kills",
                    Players.Read(playerVariables, killer.Id, "Kills") + 1);
                if (AllJoinedPlayersDead())
                    allPlayersDeadVersion++;
                break;
            }
            case ActionVerb.Set:
            case ActionVerb.Add:
                break;
            case ActionVerb.Damage:
                ExecuteDamage(context, spec);
                break;
            case ActionVerb.DamageArea:
                ExecuteDamageArea(context, spec);
                break;
            case ActionVerb.Aim:
                ExecuteAim(context, spec);
                break;
            case ActionVerb.CancelAim:
                ExecuteCancelAim(context);
                break;
            default:
                break;
        }
    }
}
