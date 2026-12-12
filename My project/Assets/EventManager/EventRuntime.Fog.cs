using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// The runtime half of 13.7e (Flax Task 18 Part F): feeds every sheet actor's position, player,
/// vision radius and building footprint into <see cref="FogOfWarManager"/>, runs its tick so the
/// reveal / hide / enter-fog edges land before the pushes are drained, and executes the three fog
/// verbs — `reveal area around me by &lt;n&gt;`, `hide area around me by &lt;n&gt;` and
/// `set visibility to &lt;n&gt;`.
///
/// The gate: a right click on an enemy the local player cannot see reads as bare ground instead of
/// ordering an attack (<see cref="IsFogHidden"/>), which is Flax's `HiddenFromPlayer`
/// (<c>Bridge/FlaxActions/FlaxActions.Orders.cs:365</c>). Flax swapped draw passes so a hidden unit's
/// collider still caught the ray; Misty has no such pass and does not hide the model, so the click
/// gate is one visible effect of fog here; the other is the drawing in <c>EventRuntime.FogDraw.cs</c>
/// (Task 62g), which lays dark quads over the cells the local player has not seen — the grid itself
/// is what `me is hidden`, `me is visible to enemy` and the three edges read.
///
/// A scene that never writes `my Player` puts everyone on player 0, so nobody is ever hidden and
/// every existing sheet behaves exactly as before.
/// </summary>
public partial class EventRuntime
{
    private FogOfWarManager fogManager;

    /// <summary>The per-player visibility grid, created on first use.</summary>
    public FogOfWarManager Fog
    {
        get
        {
            if (fogManager == null)
                fogManager = new FogOfWarManager();
            return fogManager;
        }
    }

    /// <summary>The player an actor belongs to as the grid records it (`my Player`, default 0).</summary>
    public int PlayerOf(GameObject actor)
    {
        return fogManager != null ? fogManager.PlayerOf(actor) : 0;
    }

    /// <summary>
    /// One number a sheet wrote for its own actor (`my Player`, `my VisionRadius`, `my Footprint`),
    /// or <paramref name="fallback"/> when it wrote none. Locals live in the actor's own sheet.
    /// </summary>
    private static double FogNumber(EventVariables variables, GameObject actor, string name, double fallback)
    {
        if (variables == null || actor == null || !variables.HasLocal(actor, name))
            return fallback;
        return variables.GetLocal(actor, name).AsNumber();
    }

    /// <summary>
    /// Registers one actor with the grid: its player, vision radius (falling back to the global
    /// `VisionRadius`), and — for a building — the footprint rectangle from `my Footprint`.
    /// </summary>
    private void RegisterFogActor(SheetInstance sheet)
    {
        if (sheet == null || sheet.Actor == null)
            return;
        GameObject actor = sheet.Actor;
        EventVariables variables = sheet.Variables;
        EventVariables controller = sheetsControllerVariables;
        double globalRadius = controller != null && controller.HasGlobal(FogOfWarManager.VisionRadiusVariable)
            ? controller.GetGlobal(FogOfWarManager.VisionRadiusVariable).AsNumber()
            : 0;
        int player = (int)FogNumber(variables, actor, FogOfWarManager.PlayerVariable, 0);
        double radius = FogNumber(variables, actor, FogOfWarManager.VisionRadiusVariable, globalRadius);
        bool building = IsBuildingActor(actor);
        double footprint = building
            ? FogNumber(variables, actor, FogOfWarManager.FootprintVariable, 0)
            : 0;
        Fog.SetActor(actor, player, actor.transform.position.x, actor.transform.position.z,
            radius, footprint, footprint);
        // A building that is up — `lift off`, or `fly to … at …` — stops lighting the ground under
        // it, and lights it again the tick after it lands (27c-4's fog piece). The check is a poll,
        // so all three moments come right with no per-verb bookkeeping.
        Fog.SetAirborne(actor, IsLifted(actor) || Altitude.Of(variables, actor) > 0);
    }

    /// <summary>
    /// The store a scene-wide global is read from. Misty keeps globals per sheet, so the first live
    /// sheet stands in for Flax's one shared table (the same rule 13.7b's economy uses).
    /// </summary>
    private EventVariables sheetsControllerVariables
    {
        get
        {
            for (int s = 0; s < Sheets.Count; s++)
                if (Sheets[s] != null && Sheets[s].Actor != null)
                    return Sheets[s].Variables;
            return null;
        }
    }

    /// <summary>
    /// Feeds the grid every tick and runs its reveal / hide / enter-fog edges. Called before the
    /// pushes are drained so a sheet answers `when area becomes revealed` the same frame the vision
    /// moved.
    /// </summary>
    private void TickFog()
    {
        EventVariables controller = sheetsControllerVariables;
        Fog.Enabled = controller == null || !controller.HasGlobal(FogOfWarManager.EnabledVariable) ||
                      controller.GetGlobal(FogOfWarManager.EnabledVariable).AsNumber() != 0;

        var alive = new HashSet<object>();
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (sheet == null || !Alive(sheet))
                continue;
            alive.Add(sheet.Actor);
            RegisterFogActor(sheet);
        }
        Fog.Prune(alive);
        Fog.Tick(this);
    }

    /// <summary>The radius a fog verb carries, read when the word runs.</summary>
    private static double FogRadius(EventContext context, ActionSpec spec)
    {
        double radius = spec.AmountNode != null
            ? ValueEvaluator.Evaluate(spec.AmountNode, context.Resolve).AsNumber()
            : spec.HasNumber ? spec.Number : 0;
        return radius < 0 ? 0 : radius;
    }

    /// <summary>`reveal area around me by &lt;n&gt;` — the circle stays visible until hidden.</summary>
    private void ExecuteRevealArea(EventContext context, ActionSpec spec)
    {
        GameObject me = context.Me;
        if (me == null)
        {
            if (warnedActions.Add("reveal-none"))
                Debug.Log("EventRuntime: `reveal area` needs an actor \u2014 run it on that actor's sheet.");
            return;
        }
        RegisterFogActor(context.Sheet);
        Fog.RevealAround(me, FogRadius(context, spec));
    }

    /// <summary>`hide area around me by &lt;n&gt;` — the circle goes back to unexplored.</summary>
    private void ExecuteHideArea(EventContext context, ActionSpec spec)
    {
        GameObject me = context.Me;
        if (me == null)
        {
            if (warnedActions.Add("hide-area-none"))
                Debug.Log("EventRuntime: `hide area` needs an actor \u2014 run it on that actor's sheet.");
            return;
        }
        RegisterFogActor(context.Sheet);
        Fog.HideAround(me, FogRadius(context, spec));
    }

    /// <summary>
    /// `set visibility to &lt;n&gt;` — the actor's own vision radius. Written back to `my
    /// VisionRadius` as well, so the next tick re-registers the same number instead of the one the
    /// sheet declared earlier.
    /// </summary>
    private void ExecuteSetVisibility(EventContext context, ActionSpec spec)
    {
        GameObject me = context.Me;
        if (me == null)
        {
            if (warnedActions.Add("visibility-none"))
                Debug.Log("EventRuntime: `set visibility` needs an actor \u2014 run it on that actor's sheet.");
            return;
        }
        double radius = FogRadius(context, spec);
        EventVariables variables = context.Sheet != null ? context.Sheet.Variables : context.Variables;
        if (variables != null)
            variables.SetLocal(me, FogOfWarManager.VisionRadiusVariable, ValueBox.OfNumber(radius));
        RegisterFogActor(context.Sheet);
        Fog.SetVisionRadius(me, radius);
    }

    /// <summary>
    /// Flax's `HiddenFromPlayer`: true when fog is on, the clicked actor is another player's, and
    /// the local player cannot see it. Only an actor the grid knows can be hidden, so a scene with
    /// no players authored is never affected.
    /// </summary>
    private bool IsFogHidden(GameObject me, GameObject target, bool samePlayer)
    {
        if (target == null || samePlayer || !Fog.Enabled || !Fog.IsKnown(target))
            return false;
        return !Fog.IsVisibleTo(Fog.LocalPlayer, target);
    }
}
