using System;
using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// The Misty half of mission objectives (port task 41): runs the three action nodes the parser
/// already builds, raises the two edges and the all-completed gate, and repaints the
/// <c>ObjectiveList</c> tracker. The rules themselves are engine-free and live in
/// <c>Quests.cs</c>, so the harness runs them without a scene.
///
/// The state is written into this sheet's globals, like every other global in the port (a save
/// merges the globals of every sheet, and a load hands the restored set to every sheet), so a
/// mission staged by one sheet is in the save and comes back for all of them.
/// </summary>
public partial class EventRuntime
{
    /// <summary>Objective ids already warned about: a door re-entered every tick must not repeat
    /// "I don't know that objective" on every touch.</summary>
    private readonly HashSet<string> objectiveWarned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// <c>set objective "&lt;id&gt;" to "&lt;text&gt;"</c>: stages the objective and repaints the
    /// tracker. The text is a value, so `set objective "find_key" to my ObjectiveText` works like
    /// any other `set`.
    /// </summary>
    private void ExecuteSetObjective(EventContext context, SetObjectiveNode node)
    {
        string id = Quests.Canonical(node.Id);
        if (id.Length == 0)
        {
            if (objectiveWarned.Add("set:" + node.Id))
                Debug.Log("EventRuntime: `set objective \"" + node.Id + "\"` has no usable id — an id needs at least one letter or digit, like `set objective \"reach_lab\" to \"Reach the lab\"`.");
            return;
        }
        ValueBox value = ValueEvaluator.Evaluate(node.Value, context.Resolve);
        Quests.Set(context.Variables, id, value.AsText());
        RefreshObjectives(context);
    }

    /// <summary>
    /// <c>complete objective "&lt;id&gt;"</c> / <c>fail objective "&lt;id&gt;"</c>: the one
    /// transition an objective accepts. Only a real change raises a trigger, so a block a held key
    /// re-enters cannot complete (or fail) the same objective twice. Completion raises the
    /// completed edge and may raise all-completed; failure raises only its own edge.
    /// </summary>
    private void ExecuteObjective(EventContext context, ObjectiveNode node)
    {
        string id = Quests.Canonical(node.Id);
        string shape = node.Failed ? "fail" : "complete";
        if (!Quests.Exists(context.Variables, id))
        {
            if (objectiveWarned.Add(id))
            {
                List<string> staged = Quests.Ids(context.Variables);
                Debug.Log("EventRuntime: I don't know the objective \"" + node.Id + "\" — `" + shape +
                    " objective` needs one that was staged first, like `set objective \"" + id +
                    "\" to \"...\"`. The staged objectives are " +
                    (staged.Count == 0 ? "none yet" : string.Join(", ", staged)) + ".");
            }
            return;
        }
        bool changed = node.Failed ? Quests.Fail(context.Variables, id) : Quests.Complete(context.Variables, id);
        if (!changed)
            return;
        RefreshObjectives(context);
        // Every sheet hears the edge, with the canonical id on the signal; a failure has its own
        // edge so a "mission complete" banner can never hang off one.
        RaisePushAll(new PushSignal
        {
            Kind = node.Failed ? TriggerKind.ObjectiveFailed : TriggerKind.ObjectiveCompleted,
            Name = id,
        });
        if (node.Failed)
            return;
        if (Quests.AllCompleted(context.Variables))
            RaisePushAll(new PushSignal { Kind = TriggerKind.AllObjectivesCompleted });
    }

    /// <summary>
    /// Repaints the tracker from quest state: the pending objectives' text in id order, through
    /// the list paint already in place (`ObjectiveListRow&lt;n&gt;` are its rows). A completed or
    /// failed objective leaves the list with no per-sheet bookkeeping.
    /// </summary>
    private void RefreshObjectives(EventContext context)
    {
        List<string> rows = ListOf(Quests.TrackerList);
        rows.Clear();
        rows.AddRange(Quests.PendingTexts(context != null ? context.Variables : null));
        PaintList(context, Quests.TrackerList, rows);
    }
}
