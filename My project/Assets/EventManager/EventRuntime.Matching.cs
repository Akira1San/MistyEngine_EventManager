using System;
using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// Trigger matching and messages (section 63 step 3): `Matches`, the construction and production edge match, `ExtraConditionsPass`, and `send message` with its target resolve. Moved unchanged from EventRuntime.cs.
/// </summary>
public partial class EventRuntime
{
    private bool Matches(SheetInstance sheet, TriggerDescriptor trigger, PushSignal signal)
    {
        if (signal == null || trigger.Kind != signal.Kind)
            return false;
        switch (trigger.Kind)
        {
            case TriggerKind.SceneStart:
            case TriggerKind.GameStart:
            case TriggerKind.Appears:
                break;
            case TriggerKind.KeyPressed:
            case TriggerKind.KeyReleased:
                if (!string.Equals(trigger.Key, signal.Name, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            case TriggerKind.MessageArrives:
                // `"damage <amount>"` matches any message of that shape and captures its numbers
                // when the body runs; a slot-less name stays an exact compare (38a).
                if (trigger.MessagePattern)
                {
                    if (!MessagePattern.TryMatch(trigger.RequireName, signal.Name, out _))
                        return false;
                    break;
                }
                if (!string.Equals(trigger.RequireName, signal.Name, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            case TriggerKind.EventArrives:
                // A typed event (upgrade 4): the name matches without case; the fields ride on the
                // signal and are bound on the receiving sheet before the body runs.
                if (!string.Equals(trigger.RequireName, signal.Name, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            case TriggerKind.LiftOff:
            case TriggerKind.Lands:
            case TriggerKind.BuildingDestroyed:
            {
                // `when <building> lifts off` / `lands` / `is destroyed`: `me`/`my` is this
                // sheet's own actor (the
                // push carries it in `Other`); anything else names the building template, and the
                // actor's own name is accepted too, as `when <building> is placed` does (62b).
                bool mine = string.IsNullOrEmpty(trigger.RequireName) ||
                            string.Equals(trigger.RequireName, "me", System.StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(trigger.RequireName, "my", System.StringComparison.OrdinalIgnoreCase);
                if (mine)
                {
                    if (!ReferenceEquals(sheet.Actor, signal.Other))
                        return false;
                    break;
                }
                if (string.Equals(trigger.RequireName, signal.Name, System.StringComparison.OrdinalIgnoreCase))
                    break;
                GameObject lifted = signal.Other as GameObject;
                if (lifted == null ||
                    !string.Equals(trigger.RequireName, World.NameOf(lifted), System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            }
            case TriggerKind.EntersVehicle:
            case TriggerKind.ExitsVehicle:
            {
                // GTA2 gameplay trigger upgrade (item 7): the push already reached only the
                // occupant's own sheet; RequireName filters the vehicle (empty or `me`/`my` = any).
                bool anyVehicle = string.IsNullOrEmpty(trigger.RequireName) ||
                                  string.Equals(trigger.RequireName, "me", System.StringComparison.OrdinalIgnoreCase) ||
                                  string.Equals(trigger.RequireName, "my", System.StringComparison.OrdinalIgnoreCase);
                if (anyVehicle)
                    break;
                if (!string.Equals(trigger.RequireName, signal.Name, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            }
            case TriggerKind.Collides:
            case TriggerKind.StopsColliding:
            {
                // `when me collides with <thing>` (64b): the push queue already targets this
                // sheet's own actor (the relay raises on it), so only the other side is tested —
                // its name, an empty name from `with any` (every contact), or `wall` for
                // wall-tagged geometry (or an actor actually named that).
                if (string.IsNullOrEmpty(trigger.RequireName))
                    break;
                if (string.Equals(trigger.RequireName, "wall", System.StringComparison.OrdinalIgnoreCase))
                {
                    GameObject wallHit = signal.Other as GameObject;
                    if ((wallHit != null && World.HasTag(wallHit, "wall")) ||
                        string.Equals(trigger.RequireName, signal.Name, System.StringComparison.OrdinalIgnoreCase))
                        break;
                    return false;
                }
                if (!string.Equals(trigger.RequireName, signal.Name, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            }
            case TriggerKind.TweenEnds:
                // `when tween <thing> ends` names the tweened actor.
                if (!string.Equals(trigger.RequireName, signal.Name, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            case TriggerKind.SelfTestEnds:
                break;
            case TriggerKind.AreaRevealed:
            case TriggerKind.AreaHidden:
                break;
            case TriggerKind.EntersFog:
            {
                // `when me enters fog` is this sheet's own actor; anything else names a unit.
                if (string.IsNullOrEmpty(trigger.RequireName))
                    break;
                if (string.Equals(trigger.RequireName, "me", System.StringComparison.OrdinalIgnoreCase))
                {
                    if (!ReferenceEquals(sheet.Actor, signal.Other))
                        return false;
                    break;
                }
                if (!string.Equals(trigger.RequireName, signal.Name, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            }
            case TriggerKind.StateIs:
                if (!string.Equals(trigger.RequireName, signal.Name, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            case TriggerKind.StateChanges:
                // `when state changes` — the push already reached only this sheet, and it is
                // raised only when the written name differs from the old one.
                break;
            case TriggerKind.StateLeaves:
                // `when state leaves <name>` — the old name the sheet changed away from.
                if (!string.Equals(trigger.RequireName, signal.Name, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            case TriggerKind.TextFinishes:
                if (!string.IsNullOrEmpty(trigger.RequireName) && !string.Equals(trigger.RequireName, signal.Name, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            case TriggerKind.Equipped:
            case TriggerKind.Unequipped:
            case TriggerKind.Dropped:
                // Item-sheet edges (F9 remainder): routed only to sheets using this item's
                // source (see RaiseEquipEdge), so the push itself is the match. Trigger
                // conditions still evaluate below, with the wearer as `me`.
                break;
            case TriggerKind.Clicked:
            case TriggerKind.ButtonPressed:
            case TriggerKind.ButtonReleased:
            {
                // UI click edges (Task 32c-2): `me`/`my` is this sheet's own button (the push
                // carries it in `Other`); anything else names the button. The 3D `is clicked`
                // poll in PollTriggers keeps serving collider actors and never comes here.
                bool mine = string.Equals(trigger.RequireName, "me", System.StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(trigger.RequireName, "my", System.StringComparison.OrdinalIgnoreCase);
                if (mine)
                {
                    var otherActor = signal.Other as GameObject;
                    if (otherActor == null || otherActor != sheet.Actor)
                        return false;
                }
                else if (!string.Equals(trigger.RequireName, signal.Name, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            }
            case TriggerKind.GridSlotClicked:
                // Slot 0 is the wildcard (`when any slot ...`): any cell of the grid matches.
                if (trigger.Slot != 0 && trigger.Slot != signal.Slot)
                    return false;
                if (!string.IsNullOrEmpty(trigger.Grid) && !string.Equals(trigger.Grid, signal.Grid, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            case TriggerKind.SlotDragStarted:
                // Slot 0 is the wildcard (`when any slot ...`): any cell of the grid matches.
                if (trigger.Slot != 0 && trigger.Slot != signal.Slot)
                    return false;
                if (!string.IsNullOrEmpty(trigger.Grid) && !string.Equals(trigger.Grid, signal.Grid, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            case TriggerKind.SlotDropped:
                if (trigger.Slot != 0 && trigger.Slot != signal.Slot)
                    return false;
                if (!string.IsNullOrEmpty(trigger.Grid) && !string.Equals(trigger.Grid, signal.Grid, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                if (trigger.TargetSlot != 0 && trigger.TargetSlot != signal.TargetSlot)
                    return false;
                if (!string.IsNullOrEmpty(trigger.TargetGrid) && !string.Equals(trigger.TargetGrid, signal.TargetGrid, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            case TriggerKind.RowClicked:
                if (trigger.Row != signal.Row)
                    return false;
                if (!string.IsNullOrEmpty(trigger.List) && !string.Equals(trigger.List, signal.List, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            case TriggerKind.DialogueEnds:
                break;
            case TriggerKind.BagChanges:
                break;
            case TriggerKind.Selected:
            case TriggerKind.Deselected:
            {
                // `when me is selected` names this sheet's own actor; anything else names an actor.
                bool mine = string.Equals(trigger.RequireName, "me", System.StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(trigger.RequireName, "my", System.StringComparison.OrdinalIgnoreCase);
                if (mine)
                {
                    var otherActor = signal.Other as GameObject;
                    if (otherActor == null || otherActor != sheet.Actor)
                        return false;
                }
                else if (!string.Equals(trigger.RequireName, signal.Name, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            }
            case TriggerKind.SelectionChanged:
                break;
            case TriggerKind.AimPicked:
                // `when my aim picks a target` names no ability, so any pick matches; the ability
                // rides in `name` for a sheet that wants to branch on it.
                break;
            case TriggerKind.ControlGroupPressed:
                if (!string.Equals(trigger.RequireName, signal.Name, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            case TriggerKind.AnimStarts:
                if (!string.Equals(trigger.RequireName, signal.Name, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            case TriggerKind.SkillLearned:
                // `when skill learned "Fire Mastery"` names the skill the point bought (39b).
                if (!string.Equals(trigger.RequireName, signal.Name, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            case TriggerKind.SkillsReset:
                break;
            // `when objective "<id>" is completed` / `... is failed` (task 41): each edge has its
            // own kind, and the id matches ignoring case, spaces and punctuation. `when all
            // objectives are completed` has no name, so the push itself is the match.
            case TriggerKind.ObjectiveCompleted:
            case TriggerKind.ObjectiveFailed:
                if (!Quests.SameId(trigger.RequireName, signal.Name))
                    return false;
                break;
            case TriggerKind.AllObjectivesCompleted:
                break;
            case TriggerKind.CastFailed:
                // `when cast fails "Fireball"` names the spell the refusal carried (38e).
                if (!string.Equals(trigger.RequireName, signal.Name, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            case TriggerKind.BuffStarts:
            case TriggerKind.BuffEnds:
                // `when buff "stim" starts` names the buff; the push already reached only the
                // buffed actor's sheet, so nothing else is filtered (38c).
                if (!string.Equals(trigger.RequireName, signal.Name, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            case TriggerKind.OrderStarts:
            case TriggerKind.OrderCompletes:
                // `when order completes` names no order and answers every one; `when attack-move
                // order completes` filters on the canonical name the push carries. `when queued
                // order starts` names none either, so it answers a promoted order and a freshly
                // issued one alike.
                if (!string.IsNullOrEmpty(trigger.RequireName) &&
                    !string.Equals(trigger.RequireName, signal.Name, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            case TriggerKind.BuildingPlaced:
            case TriggerKind.ConstructionCompleted:
                // `when construction completes` names no building and answers any; the named form
                // compares the template the building was placed from (its scene name carries a
                // clone suffix, so the template is the name a sheet writes), and `me`/`my` means
                // the sheet's own actor.
                if (!BuildingEdgeMatches(trigger.RequireName, signal, sheet) &&
                    !string.Equals(trigger.RequireName, World.NameOf(signal.Other), System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            case TriggerKind.TrainingStarted:
            case TriggerKind.TrainingFinished:
                if (!BuildingEdgeMatches(trigger.RequireName, signal, sheet))
                    return false;
                if (!string.IsNullOrEmpty(trigger.RequireUnit) &&
                    !string.Equals(trigger.RequireUnit, signal.Name, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            case TriggerKind.ProductionQueueEmpty:
                if (!BuildingEdgeMatches(trigger.RequireName, signal, sheet))
                    return false;
                break;
            case TriggerKind.ResearchStarted:
            case TriggerKind.ResearchFinished:
                if (!BuildingEdgeMatches(trigger.RequireName, signal, sheet))
                    return false;
                if (!string.IsNullOrEmpty(trigger.RequireUnit) &&
                    !string.Equals(trigger.RequireUnit, signal.Name, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            case TriggerKind.ResearchQueueEmpty:
                if (!BuildingEdgeMatches(trigger.RequireName, signal, sheet))
                    return false;
                break;
            default:
                return false;
        }
        var context = new EventContext
        {
            Me = signal.MeOverride as GameObject ?? sheet.Actor,
            Other = signal.Other,
            Runtime = this,
            Sheet = sheet,
        };
        return ExtraConditionsPass(trigger, context);
    }

    /// <summary>
    /// Whether a construction/production edge answers the building a trigger names (13.7d): an
    /// unnamed trigger answers every building, `me` / `my` answers only the sheet's own actor, and
    /// anything else matches the template the building was placed from. The clone's scene name
    /// carries a suffix, so the template name the push carries is what a sheet writes.
    /// </summary>
    private static bool BuildingEdgeMatches(string written, PushSignal signal, SheetInstance sheet)
    {
        if (string.IsNullOrEmpty(written))
            return true;
        bool mine = string.Equals(written, "me", System.StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(written, "my", System.StringComparison.OrdinalIgnoreCase);
        if (mine)
            return sheet != null && ReferenceEquals(signal.Other, sheet.Actor);
        return string.Equals(written, signal.Material, System.StringComparison.OrdinalIgnoreCase);
    }

    private static bool ExtraConditionsPass(TriggerDescriptor trigger, EventContext context)
    {
        for (int i = 0; i < trigger.ExtraConditions.Count; i++)
        {
            if (!Conditions.Evaluate(trigger.ExtraConditions[i], context))
                return false;
        }
        return true;
    }

    public void SendMessage(string name, string toName)
    {
        SendMessage(name, toName, null);
    }

    /// <summary>
    /// Raises <c>message "&lt;name&gt;"</c> on the sheets of the matching actors. The
    /// <paramref name="sender"/> rides along as `other`, so a receiving sheet can read
    /// `other's damage` — a bullet's hit carries the number its weapon stamped on it (Task 38g).
    /// </summary>
    public void SendMessage(string name, string toName, GameObject sender)
    {
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (!Alive(sheet))
                continue;
            if (!string.IsNullOrEmpty(toName) && !string.Equals(sheet.Actor.name, toName, System.StringComparison.OrdinalIgnoreCase))
                continue;
            // A bullet's `send message "damage" to other` is a hit too, so the death it causes
            // credits the shooter (38a). `RaisePush` notes the verb's own message.
            if (IsDamageMessage(name))
                NoteDamage(sheet.Actor, sender);
            sheet.PushQueue.Enqueue(new PushSignal
            {
                Kind = TriggerKind.MessageArrives,
                Name = name,
                Other = sender,
            });
        }
    }

    /// <summary>
    /// Raises typed <c>event "&lt;name&gt;"</c> on the sheets of the matching actors. Same target
    /// rule as <see cref="SendMessage"/>; the typed fields ride on the signal and become
    /// `my event_&lt;field&gt;` on the receiving sheet (GTA2 language upgrade 4, typed form).
    /// </summary>
    public void SendEvent(string name, string toName, List<KeyValuePair<string, ValueBox>> fields, GameObject sender)
    {
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (!Alive(sheet))
                continue;
            if (!string.IsNullOrEmpty(toName) && !string.Equals(sheet.Actor.name, toName, System.StringComparison.OrdinalIgnoreCase))
                continue;
            sheet.PushQueue.Enqueue(new PushSignal
            {
                Kind = TriggerKind.EventArrives,
                Name = name,
                Other = sender,
                EventFields = fields,
            });
        }
    }

    /// <summary>
    /// Resolves a `send message … to <target>` into the sheet name to deliver to, or false when the
    /// target names a player with no body — a private message must not fall through to a broadcast
    /// (13.7g). An empty target means "everyone", which is also how `to all players` reads.
    /// </summary>
    private bool TryResolveMessageTarget(EventContext context, string to, out string toName)
    {
        toName = "";
        switch (Players.TargetKind(to, out int number))
        {
            case PlayerTargetKind.Broadcast:
                return true;
            case PlayerTargetKind.Other:
                // `send message "damage" to other` — the actor the trigger matched, so a touch or a
                // sighting can answer whoever it was without naming them (Task 38g).
                toName = context.Other != null ? World.NameOf(context.Other) : "";
                return true;
            case PlayerTargetKind.Nearest:
            {
                GameObject nearest = null;
                float best = float.MaxValue;
                Vector3 me = context.Me != null ? context.Me.transform.position : Vector3.zero;
                for (int id = 1; id <= Players.MaxPlayers; id++)
                {
                    GameObject actor = PlayerActor(id);
                    if (actor == null || actor == context.Me)
                        continue;
                    float d = (actor.transform.position - me).magnitude;
                    if (d < best)
                    {
                        best = d;
                        nearest = actor;
                    }
                }
                if (nearest == null)
                {
                    if (warnedActions.Add("message-nearest"))
                        Debug.Log("EventRuntime: `send message … to nearest player` found no other player in the scene, so nothing was sent.");
                    return false;
                }
                toName = nearest.name;
                return true;
            }
            case PlayerTargetKind.Player:
            {
                GameObject actor = PlayerActor(number);
                if (actor == null)
                {
                    if (warnedActions.Add("message-player:" + number))
                        Debug.Log("EventRuntime: player " + number + " has no body in the scene (an actor named \"" +
                                  Players.ActorName(number) + "\"), so nothing was sent.");
                    return false;
                }
                toName = actor.name;
                return true;
            }
            default:
                // `send message "grabbed" to nearest Enemy` (66d): nearest/random picks resolve
                // to the chosen actor's name, the same rule targets and damage use.
                if (to != null && (to.StartsWith("nearest ", StringComparison.OrdinalIgnoreCase) ||
                                   to.StartsWith("random ", StringComparison.OrdinalIgnoreCase)))
                {
                    GameObject picked = EventRuntime.ResolveThing(context, to);
                    if (picked == null)
                    {
                        if (warnedActions.Add("message:" + to))
                            Debug.Log("EventRuntime: `send message … to " + to + "` found no actor, so nothing was sent.");
                        return false;
                    }
                    toName = World.NameOf(picked);
                    return true;
                }
                toName = to;
                return true;
        }
    }
}
