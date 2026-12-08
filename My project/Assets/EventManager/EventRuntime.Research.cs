using System;
using Game;
using Misty;

/// <summary>
/// The research half of the runtime (13.7d): the per-building research queue, the two verbs
/// (`research "&lt;name&gt;" [at &lt;building&gt;]` and `cancel research "&lt;name&gt;" [at
/// &lt;building&gt;]`), and the tick that finishes an upgrade and raises its edges.
///
/// Costs are charged up front through <see cref="ResourceManager"/> against the building owner's
/// bank (`Player2 Minerals`), so a cancel has something exact to refund; finishing raises that
/// player's level global (<c>Player2 StimPack</c>) through <see cref="Tech"/> and nothing else.
/// Spawning or buffing on a finished upgrade is the sheet's business:
/// `when Barracks finishes researching "Stim Pack"` is the line that does it.
/// </summary>
public partial class EventRuntime
{
    private ResearchManager researchManager;

    /// <summary>This session's research queues, created on first use so a scene with no research
    /// allocates nothing.</summary>
    public ResearchManager Research
    {
        get
        {
            if (researchManager == null)
                researchManager = new ResearchManager();
            return researchManager;
        }
    }

    /// <summary>
    /// `research "&lt;name&gt;" at &lt;building&gt;` (13.7d): queue an upgrade for that building's
    /// owner, charging its cost up front so a cancel can refund. Every refusal says why once:
    /// the wrong building, already queued, at its top level, or unaffordable.
    /// </summary>
    private void ExecuteResearch(EventContext context, ActionSpec spec)
    {
        GameObject building = string.IsNullOrEmpty(spec.To) ? context.Me : ResolveActor(context, spec.To);
        if (building == null)
        {
            string key = "research:" + (string.IsNullOrEmpty(spec.To) ? "me" : spec.To);
            if (warnedActions.Add(key))
                Debug.Log(string.IsNullOrEmpty(spec.To)
                    ? "EventRuntime: `research` needs a building \u2014 run it on the building's sheet or write `research \"Stim Pack\" at Barracks`."
                    : "EventRuntime: I couldn't find the building \"" + spec.To + "\" to research \"" + spec.Thing + "\" at.");
            return;
        }
        if (string.IsNullOrEmpty(spec.Thing))
        {
            if (warnedActions.Add("research-noname"))
                Debug.Log("EventRuntime: `research` needs an upgrade name \u2014 write `research \"Stim Pack\" at Barracks`.");
            return;
        }

        string buildingName = BuildingNameOf(building);
        EventVariables variables = VariablesFor(building, context);
        int player = (int)RightClickOrders.PlayerOf(variables, building);
        ResearchStartResult result = Research.Enqueue(variables, this, building, buildingName, spec.Thing, player);
        string keyName = buildingName + ":" + spec.Thing;
        switch (result)
        {
            case ResearchStartResult.WrongBuilding:
                if (warnedActions.Add("research-wrong:" + keyName))
                    Debug.Log("EventRuntime: \"" + spec.Thing + "\" has to be researched at \"" +
                              Upgrades.RequiresOf(spec.Thing) + "\", not \"" + buildingName + "\".");
                break;
            case ResearchStartResult.AlreadyQueued:
                if (warnedActions.Add("research-queued:" + keyName))
                    Debug.Log("EventRuntime: \"" + buildingName + "\" is already researching \"" + spec.Thing + "\".");
                break;
            case ResearchStartResult.AtMaxLevel:
                if (warnedActions.Add("research-max:" + keyName))
                    Debug.Log("EventRuntime: \"" + spec.Thing + "\" is already at its highest level for " +
                              Players.ActorName(player + 1) + ".");
                break;
            case ResearchStartResult.CannotAfford:
                if (warnedActions.Add("research-cost:" + keyName))
                    Debug.Log("EventRuntime: " + Players.ActorName(player + 1) + " can't afford \"" + spec.Thing +
                              "\" right now \u2014 check its cost globals or Upgrades.events.");
                break;
            case ResearchStartResult.Invalid:
                if (warnedActions.Add("research-invalid"))
                    Debug.Log("EventRuntime: `research` needs an upgrade name \u2014 write `research \"Stim Pack\" at Barracks`.");
                break;
        }
    }

    /// <summary>
    /// `cancel research "&lt;name&gt;" at &lt;building&gt;` (13.7d): remove it from the queue and
    /// refund what was paid, scaled by `ResearchRefund` (1 by default). Cancelling what is being
    /// researched promotes the next upgrade or raises `when research queue is empty`.
    /// </summary>
    private void ExecuteCancelResearch(EventContext context, ActionSpec spec)
    {
        GameObject building = string.IsNullOrEmpty(spec.To) ? context.Me : ResolveActor(context, spec.To);
        if (building == null)
        {
            string key = "cancel-research:" + (string.IsNullOrEmpty(spec.To) ? "me" : spec.To);
            if (warnedActions.Add(key))
                Debug.Log(string.IsNullOrEmpty(spec.To)
                    ? "EventRuntime: `cancel research` needs a building \u2014 run it on the building's sheet or write `cancel research \"Stim Pack\" at Barracks`."
                    : "EventRuntime: I couldn't find the building \"" + spec.To + "\" to cancel research at.");
            return;
        }
        if (Research.Cancel(VariablesFor(building, context), this, building, spec.Thing))
            return;
        string buildingName = BuildingNameOf(building);
        if (warnedActions.Add("cancel-research-missing:" + buildingName + ":" + spec.Thing))
            Debug.Log("EventRuntime: \"" + buildingName + "\" has no \"" + spec.Thing + "\" in its research queue.");
    }
}
