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
    /// `cancel build [&lt;building&gt;]` (13.7d): stop construction on the sheet's own building or a
    /// named one, free its grid cells, and destroy the site silently — no `when <thing> is
    /// destroyed` push, so a sheet can tell a cancelled site from a killed building. This is
    /// Flax's `CancelBuild`, which also dropped the actor from the selection, its orders and any
    /// production queue; the same three calls run here before the destroy.
    /// </summary>
    private void ExecuteCancelBuild(EventContext context, ActionSpec spec)
    {
        GameObject building = string.IsNullOrEmpty(spec.Thing) ? context.Me : ResolveActor(context, spec.Thing);
        if (building == null)
        {
            if (warnedActions.Add("cancel-build-none"))
                Debug.Log("EventRuntime: I couldn't find the building to cancel.");
            return;
        }
        string name = BuildingNameOf(building);
        if (Construction.Cancel(VariablesFor(building, context), building))
        {
            Production.Destroyed(building);
            Research.Destroyed(building);
            Orders.Destroyed(building);
            ForgetSelection(building);
            Misty.Object.Destroy(building);
            spawnedRoots.Forget(building);
            return;
        }
        // Not a site this runtime has been tracking: a finished building, or one the scene placed
        // by hand without ever writing its progress. Refuse rather than destroy something the
        // sheet did not say was under construction.
        if (warnedActions.Add("cancel-build-idle:" + name))
            Debug.Log("EventRuntime: \"" + name + "\" isn't under construction, so there is nothing to cancel.");
    }

    /// <summary>
    /// `cancel training &lt;unit&gt; [at &lt;building&gt;]` (13.7d): drop that unit from a
    /// building's queue — the one being trained or a later one. Cancelling the unit that is
    /// current starts the next order (or raises `when production queue is empty`) through
    /// <see cref="ProductionManager.Cancel"/>.
    /// </summary>
    private void ExecuteCancelTraining(EventContext context, ActionSpec spec)
    {
        GameObject building = string.IsNullOrEmpty(spec.To) ? context.Me : ResolveActor(context, spec.To);
        if (building == null)
        {
            string key = "cancel-training:" + (string.IsNullOrEmpty(spec.To) ? "me" : spec.To);
            if (warnedActions.Add(key))
                Debug.Log(string.IsNullOrEmpty(spec.To)
                    ? "EventRuntime: `cancel training` needs a production building \u2014 run it on the building's sheet or write `cancel training Marine at Barracks`."
                    : "EventRuntime: I couldn't find the building \"" + spec.To + "\" to cancel training at.");
            return;
        }
        if (Production.Cancel(VariablesFor(building, context), this, building, spec.Thing))
            return;
        string buildingName = BuildingNameOf(building);
        if (warnedActions.Add("cancel-training-missing:" + buildingName + ":" + spec.Thing))
            Debug.Log("EventRuntime: \"" + buildingName + "\" has no \"" + spec.Thing + "\" in its production queue.");
    }

    /// <summary>
    /// `place &lt;building&gt; at &lt;target|Mouse&gt; [on grid [by &lt;n&gt;]]` (13.7d): clone the
    /// scene actor named after the building, put it where the click or the target is, and — with
    /// `on grid` — snap it to a cell and reserve its footprint so two buildings cannot overlap.
    ///
    /// The clone is registered with <see cref="ConstructionManager.RegisterPlaced"/>, so it starts
    /// at 0% and `when construction completes` answers it once something builds it. Left out with a
    /// name rather than a stub: Flax's terrain gate (needs 22b's map), its construction animation
    /// (Misty has no runtime clip API at load) and its `when &lt;building&gt; is placed` push.
    /// </summary>
    private void ExecutePlace(EventContext context, ActionSpec spec)
    {
        string templateName = spec.Thing;
        if (string.IsNullOrEmpty(templateName))
        {
            if (warnedActions.Add("place-noname"))
                Debug.Log("EventRuntime: `place` needs a building — like `place Barracks at Mouse`.");
            return;
        }
        GameObject template = GameObject.Find(templateName);
        if (template == null)
        {
            if (warnedActions.Add("place:" + templateName))
                Debug.Log("EventRuntime: to place \"" + templateName + "\" first put an actor with that name in the scene (hidden if you like \u2014 it stages the clones).");
            return;
        }

        Vector3 position;
        Quaternion rotation = template.transform.rotation;
        if (string.Equals(spec.To, "Mouse", StringComparison.OrdinalIgnoreCase))
        {
            // A click with no ground under it is refused (as the rally verb does): placing a
            // building at the origin nobody chose is worse than saying so.
            if (!World.TryGroundPoint(out position))
            {
                if (warnedActions.Add("place-mouse"))
                    Debug.Log("EventRuntime: I couldn't work out where the mouse is pointing, so \"" + templateName + "\" was not placed.");
                return;
            }
        }
        else
        {
            GameObject at = ResolveActor(context, spec.To);
            if (at == null)
            {
                if (warnedActions.Add("place-at:" + spec.To))
                    Debug.Log("EventRuntime: I couldn't find \"" + spec.To + "\" to place the building at.");
                return;
            }
            position = at.transform.position;
            rotation = at.transform.rotation;
        }

        EventVariables placerVariables = context.Sheet != null ? context.Sheet.Variables : context.Variables;
        double gridSize = 0;
        if (spec.OnGrid)
        {
            gridSize = ConstructionManager.ResolveGridSize(placerVariables, spec.HasGridSize, spec.GridSize);
            position = new Vector3(
                (float)ConstructionManager.SnapToGrid(position.x, gridSize), position.y,
                (float)ConstructionManager.SnapToGrid(position.z, gridSize));
        }

        GameObject clone = Misty.Object.Instantiate(template, position, rotation);
        if (clone == null)
            return;

        if (spec.OnGrid &&
            !Construction.TryReserveCells(clone, templateName, placerVariables, position.x, position.z, gridSize))
        {
            Misty.Object.Destroy(clone);
            if (warnedActions.Add("place-occupied:" + templateName))
                Debug.Log("EventRuntime: that grid cell is already occupied, so \"" + templateName + "\" was not placed.");
            return;
        }

        MarkSpawnedRoot(clone, templateName, SaveSpawned.KindClone);

        // Terrain gate (22b, Flax `Place`): a building only stands on ground its own type crosses —
        // a barracks never on water, a shipyard only there. The clone's own sheet has not run when
        // it is instantiated here, so the template's variables answer, and a template that wrote no
        // `my unit type` is land, exactly like every other untyped actor. Checked after the grid
        // cells are taken, so a refused spot gives them straight back.
        SheetInstance templateSheet = SheetFor(template);
        EventVariables buildingVariables = templateSheet != null && templateSheet.Variables != null
            ? templateSheet.Variables
            : placerVariables;
        string buildingType = UnitTypes.TypeOf(buildingVariables, template);
        if (terrainMap != null)
        {
            Terrain.ResolveCellSize(buildingVariables);
            if (!Terrain.IsPassable(buildingType, position.x, position.z))
            {
                string ground = UnitTypes.GroundName(Terrain.KindAt(position.x, position.z));
                if (spec.OnGrid)
                    Construction.ReleaseCells(clone);
                Misty.Object.Destroy(clone);
                spawnedRoots.Forget(clone);
                if (warnedActions.Add("place-terrain:" + templateName))
                    Debug.Log("EventRuntime: \"" + templateName + "\" is a " + buildingType +
                              " building and that spot is " + ground + ", so it was not placed.");
                return;
            }
        }

        Construction.RegisterPlaced(clone, templateName, VariablesFor(clone, context));
        // `when <building> is placed` (13.7d's last piece, Flax `Place`): every live sheet hears it,
        // carrying the template name and the new clone, so a HUD or a rival answers a placement the
        // clone's own sheet cannot yet.
        RaisePushAll(new PushSignal
        {
            Kind = TriggerKind.BuildingPlaced,
            Name = templateName,
            Other = clone,
        });
    }

    /// <summary>
    /// `train &lt;unit&gt; at &lt;building&gt;` (13.7d): add a unit to that building's production
    /// queue. A missing `at` means the acting building. The queue's own tick finishes the unit and
    /// raises `when &lt;building&gt; finishes training &lt;unit&gt;`; spawning the unit is the sheet's
    /// business, exactly as `spawn` already is.
    /// </summary>
    private void ExecuteTrain(EventContext context, ActionSpec spec)
    {
        GameObject building = string.IsNullOrEmpty(spec.To) ? context.Me : ResolveActor(context, spec.To);
        if (building == null)
        {
            string key = "train:" + (string.IsNullOrEmpty(spec.To) ? "me" : spec.To);
            if (warnedActions.Add(key))
                Debug.Log(string.IsNullOrEmpty(spec.To)
                    ? "EventRuntime: `train` needs a production building \u2014 run it on the building's sheet or write `train Marine at Barracks`."
                    : "EventRuntime: I couldn't find the building \"" + spec.To + "\" to train \"" + spec.Thing + "\" at.");
            return;
        }
        if (string.IsNullOrEmpty(spec.Thing))
        {
            if (warnedActions.Add("train-nounit"))
                Debug.Log("EventRuntime: `train` needs a unit \u2014 like `train Marine at Barracks`.");
            return;
        }

        string buildingName = BuildingNameOf(building);
        EventVariables variables = VariablesFor(building, context);
        int player = (int)RightClickOrders.PlayerOf(variables, building);
        ProductionStartResult result = Production.Enqueue(variables, this, building, buildingName,
            spec.Thing, player);
        if (result == ProductionStartResult.Started)
            return;
        // Say which refusal it was, once each, rather than dropping the order silently.
        if (result == ProductionStartResult.CannotAfford)
        {
            if (warnedActions.Add("train-cost:" + buildingName + ":" + spec.Thing))
                Debug.Log("EventRuntime: \"" + buildingName + "\" cannot train \"" + spec.Thing +
                          "\" \u2014 its cost is more than player " + (player + 1) +
                          "'s bank holds.");
            return;
        }
        // The queue is full: say so once. A card's Train button greys out at the same cap
        // (`queue has room`).
        double cap = Production.QueueCapOf(variables, building);
        if (warnedActions.Add("train-full:" + buildingName))
            Debug.Log("EventRuntime: \"" + buildingName + "\" already has " + cap +
                      " unit" + (cap == 1 ? "" : "s") + " queued \u2014 its production queue is full, so \"" +
                      spec.Thing + "\" was not queued.");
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

    /// <summary>
    /// True when the actor was removed. A sheet that ran the write on its own actor answers it
    /// with `return true`, which stops that block: every later line would run on a destroyed body.
    /// </summary>
    /// <remarks>
    /// A building whose health reached 0 (62b): the same tidy-up `cancel build` does — its
    /// progress, both queues, its grid cells and its selection — then `when &lt;building&gt; is
    /// destroyed` for the whole scene, then the actor goes. The push goes out before the removal
    /// so a sheet reading it still knows the name. `cancel build` stays silent, so a sheet can
    /// tell a cancelled site from a killed building, which is exactly what Flax's edge did.
    /// </summary>
    internal bool DestroyBuildingAtDeath(object victim)
    {
        GameObject building = victim as GameObject;
        if (building == null || !IsBuildingActor(building))
            return false;
        RemoveLiftState(building);
        RaisePushAll(new PushSignal
        {
            Kind = TriggerKind.BuildingDestroyed,
            Name = BuildingNameOf(building),
            Other = building,
        });
        SheetInstance sheet = SheetForActor(building);
        Construction.Destroyed(sheet != null ? sheet.Variables : Variables, building);
        Production.Destroyed(building);
        Research.Destroyed(building);
        Orders.Destroyed(building);
        ForgetSelection(building);
        spawnedRoots.Forget(building);
        Misty.Object.Destroy(building);
        return true;
    }

    /// <summary>The template a placed building was built from, falling back to the actor's name —
    /// what `<Building>BuildTime` / `<Building>QueueCap` are keyed by.</summary>
    internal string BuildingNameOf(GameObject building)
    {
        string name = Construction.BuildingOf(building);
        return string.IsNullOrEmpty(name) ? World.NameOf(building) : name;
    }
}
