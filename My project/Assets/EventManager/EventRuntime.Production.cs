using System;
using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// The construction and production half of the runtime (13.7d, first slice): the two managers,
/// and the three statements the parser has always produced but nothing executed —
/// `set build progress to <n>`, `add <n> to build progress` and
/// `set build time [of <building>] to <n> seconds`.
///
/// The optional `of <building>` form is what lets a shared or global sheet drive a building it is
/// not attached to; without it the line acts on the sheet's own actor. Progress is mirrored as
/// `my build progress` and the time as `my build time`, so the read-back is an ordinary variable
/// comparison rather than a second path.
/// </summary>
public partial class EventRuntime
{
    private ConstructionManager constructionManager;
    private ProductionManager productionManager;

    /// <summary>
    /// This session's construction state, created on first use so a scene with no RTS content pays
    /// nothing, and kept per runtime instance so re-playing a scene starts empty.
    /// </summary>
    public ConstructionManager Construction
    {
        get
        {
            if (constructionManager == null)
                constructionManager = new ConstructionManager();
            return constructionManager;
        }
    }

    /// <summary>This session's production queues (13.7d), created on first use.</summary>
    public ProductionManager Production
    {
        get
        {
            if (productionManager == null)
                productionManager = new ProductionManager();
            return productionManager;
        }
    }

    /// <summary>`set build progress to &lt;n&gt;` / `set build progress of &lt;building&gt; to &lt;n&gt;`.</summary>
    private bool ExecuteSetBuildProgress(EventContext context, SetBuildProgressNode node)
    {
        GameObject building = ResolveBuildTarget(context, node.Thing, "set build progress");
        if (building == null)
            return false;
        double value = ValueEvaluator.Evaluate(node.Value, context.Resolve).AsNumber();
        Construction.SetProgress(VariablesFor(building, context), building, value);
        return false;
    }

    /// <summary>`add &lt;n&gt; to build progress` / `add &lt;n&gt; to build progress of &lt;building&gt;`.</summary>
    private bool ExecuteAddBuildProgress(EventContext context, AddBuildProgressNode node)
    {
        GameObject building = ResolveBuildTarget(context, node.Thing, "add to build progress");
        if (building == null)
            return false;
        double amount = ValueEvaluator.Evaluate(node.Amount, context.Resolve).AsNumber();
        Construction.AddProgress(VariablesFor(building, context), building, amount);
        return false;
    }

    /// <summary>
    /// `set build time to &lt;n&gt; seconds` / `set build time of &lt;building&gt; to &lt;n&gt; seconds`:
    /// the current order's remaining time and the default for later ones.
    /// </summary>
    private bool ExecuteSetBuildTime(EventContext context, SetBuildTimeNode node)
    {
        GameObject building = ResolveBuildTarget(context, node.Thing, "set build time");
        if (building == null)
            return false;
        double seconds = ValueEvaluator.Evaluate(node.Value, context.Resolve).AsNumber();
        Production.SetBuildTime(VariablesFor(building, context), building, BuildingNameOf(building), seconds);
        return false;
    }

    /// <summary>
    /// Which building a build statement acts on: the sheet's own actor when no `of` was written,
    /// otherwise the named one (through the same actor resolution every other verb uses, so
    /// `of nearest Barracks` reads the way the rest of the language does). A miss warns once per
    /// sheet and word instead of silently doing nothing.
    /// </summary>
    private GameObject ResolveBuildTarget(EventContext context, string thing, string verb)
    {
        if (string.IsNullOrEmpty(thing) || string.Equals(thing, "me", StringComparison.OrdinalIgnoreCase))
        {
            if (context.Me != null)
                return context.Me;
            WarnBuildTarget(verb, thing);
            return null;
        }
        GameObject found = ResolveActor(context, thing);
        if (found == null)
            WarnBuildTarget(verb, thing);
        return found;
    }

    private void WarnBuildTarget(string verb, string thing)
    {
        if (!warnedActions.Add(verb + ":" + (string.IsNullOrEmpty(thing) ? "me" : thing)))
            return;
        if (string.IsNullOrEmpty(thing) || string.Equals(thing, "me", StringComparison.OrdinalIgnoreCase))
            Debug.Log("EventRuntime: `" + verb + "` needs to run on a building's sheet \u2014 on a shared sheet use `of <building>`.");
        else
            Debug.Log("EventRuntime: I couldn't find the building \"" + thing + "\" to change " + verb + ".");
    }

    /// <summary>
    /// The variables the statement writes into: the building's own sheet when it has one, so its
    /// sheet reads its own `my build progress`, else the acting sheet's.
    /// </summary>
    private EventVariables VariablesFor(GameObject actor, EventContext context)
    {
        SheetInstance sheet = SheetForActor(actor);
        if (sheet != null)
            return sheet.Variables;
        return context.Sheet != null ? context.Sheet.Variables : context.Variables;
    }

    /// <summary>The template a placed building was built from, falling back to the actor's name —
    /// what `<Building>BuildTime` / `<Building>QueueCap` are keyed by.</summary>
    private string BuildingNameOf(GameObject building)
    {
        string name = Construction.BuildingOf(building);
        return string.IsNullOrEmpty(name) ? World.NameOf(building) : name;
    }
}
