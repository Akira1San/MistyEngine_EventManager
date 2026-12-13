using System;
using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// The augmentation half of the runtime (Flax Task_FPS Phase 2), ported from
/// <c>Bridge/FlaxActions/FlaxActions.Aug.cs</c>. Every actor that carries flat aug variables
/// (<c>my Aug_&lt;Name&gt;</c>, <c>my AugEnergy</c>, <c>my Praxis</c>) gets one <see cref="AugManager"/>,
/// ticked here so the energy pool and the cooldowns keep running whether or not a sheet wrote a
/// timer loop for them. The two optional effects come from the same variable names:
/// <list type="bullet">
/// <item><c>my Aug_&lt;Name&gt;_Speed</c> multiplies every <c>move</c> while that aug is on.</item>
/// <item><c>my Aug_&lt;Name&gt;_Hide</c> turns off the actor's renderers while that aug is on
/// (cloak). The actor stays active, so its body, its sheet and its camera child keep working.</item>
/// </list>
/// Nothing here knows the name of an aug: <c>Aug_Cloak</c> and <c>Aug_WallPunch</c> take the same
/// path.
///
/// <b>Deviation:</b> the source hid a Cloak by draw pass (<c>DrawModes = None</c>). This engine has
/// no draw passes, so the bridge switches each <c>Renderer</c> off and remembers which ones were on,
/// exactly as <c>set image of</c> hides its scene children.
/// </summary>
public partial class EventRuntime
{
    /// <summary>One manager per actor for the session, so a flag that appeared while the pool was
    /// empty is still recognised as a fresh attempt.</summary>
    private readonly Dictionary<GameObject, AugManager> augManagers =
        new Dictionary<GameObject, AugManager>();

    /// <summary>The renderers an active <c>_Hide</c> aug switched off, and whether each was on
    /// before, so the restore puts back exactly what the scene authored.</summary>
    private readonly Dictionary<GameObject, List<KeyValuePair<Renderer, bool>>> augHiddenRenderers =
        new Dictionary<GameObject, List<KeyValuePair<Renderer, bool>>>();

    /// <summary>True when an actor is currently drawn as cloaked (for tests and HUDs).</summary>
    public bool AugHidesBody(GameObject actor)
        => actor != null && augHiddenRenderers.ContainsKey(actor);

    /// <summary>
    /// One tick of every sheet actor that declared aug variables: the pool, the cooldowns and the
    /// exhaustion switch-off, then the cloak's look. An actor with no aug variable is left alone,
    /// so a scene without augs pays one dictionary lookup per sheet.
    /// </summary>
    private void TickAugs(double delta)
    {
        var seen = new HashSet<GameObject>();
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (sheet == null || sheet.Actor == null || !seen.Add(sheet.Actor))
                continue;
            if (!HasAugVariables(Variables, sheet.Actor))
                continue;
            AugManager manager = AugManagerFor(sheet.Actor);
            manager.Tick(delta);
            ApplyAugLook(sheet.Actor, manager);
        }

        if (augManagers.Count == 0)
            return;
        // A new scene's actors are new objects, and a destroyed actor must not keep its renderers
        // (or its manager) in the runtime's dictionaries.
        List<GameObject> gone = null;
        foreach (KeyValuePair<GameObject, AugManager> pair in augManagers)
        {
            if (pair.Key == null)
            {
                gone ??= new List<GameObject>();
                gone.Add(pair.Key);
            }
        }
        if (gone == null)
            return;
        foreach (GameObject actor in gone)
        {
            augManagers.Remove(actor);
            augHiddenRenderers.Remove(actor);
        }
    }

    /// <summary>True when this actor declared anything the aug manager owns — a level or the pool.
    /// An actor with none is left completely alone (no invented variables).</summary>
    private static bool HasAugVariables(EventVariables variables, GameObject actor)
    {
        if (variables == null || actor == null)
            return false;
        if (variables.HasLocal(actor, AugManager.EnergyVariable))
            return true;
        foreach (string name in variables.LocalNames(actor))
            if (AugManager.IsLevelVariable(name))
                return true;
        return false;
    }

    /// <summary>The one manager an actor keeps for the session.</summary>
    private AugManager AugManagerFor(GameObject actor)
    {
        if (augManagers.TryGetValue(actor, out AugManager manager) && manager != null)
            return manager;
        manager = AugManager.For(Variables, actor);
        augManagers[actor] = manager;
        return manager;
    }

    /// <summary>
    /// The data-driven half of the aug effects: an active aug whose
    /// <c>my Aug_&lt;Name&gt;_Speed</c> is set multiplies the speed every <c>move</c> asks for. A
    /// sheet that computes <c>my Pace</c> itself never sets that variable, so the two routes cannot
    /// double-count.
    /// </summary>
    private double AugSpeedFactor(GameObject actor)
    {
        if (actor == null)
            return 1.0;
        if (augManagers.TryGetValue(actor, out AugManager manager) && manager != null)
            return manager.SpeedFactor();
        return 1.0;
    }

    /// <summary>Hide or restore an actor's renderers for an active <c>_Hide</c> aug (the cloak).</summary>
    private void ApplyAugLook(GameObject actor, AugManager manager)
    {
        if (manager.HidesBody())
        {
            if (!augHiddenRenderers.ContainsKey(actor))
                augHiddenRenderers[actor] = HideAugRenderers(actor.transform, null);
            return;
        }
        if (!augHiddenRenderers.TryGetValue(actor, out List<KeyValuePair<Renderer, bool>> hidden))
            return;
        augHiddenRenderers.Remove(actor);
        foreach (KeyValuePair<Renderer, bool> pair in hidden)
            if (pair.Key != null)
                pair.Key.enabled = pair.Value;
    }

    /// <summary>
    /// Switches off every renderer on this actor and its children, remembering which were on, so the
    /// restore puts back exactly what the scene authored. A part that was already hidden stays
    /// hidden when the cloak ends.
    /// </summary>
    private static List<KeyValuePair<Renderer, bool>> HideAugRenderers(Transform node,
        List<KeyValuePair<Renderer, bool>> hidden)
    {
        if (node == null)
            return hidden;
        hidden ??= new List<KeyValuePair<Renderer, bool>>();
        GameObject go = node.gameObject;
        if (go != null)
        {
            Renderer[] renderers = go.GetComponents<Renderer>();
            if (renderers != null)
            {
                foreach (Renderer renderer in renderers)
                {
                    if (renderer == null || !renderer.enabled)
                        continue;
                    hidden.Add(new KeyValuePair<Renderer, bool>(renderer, true));
                    renderer.enabled = false;
                }
            }
        }
        for (int i = 0; i < node.childCount; i++)
            HideAugRenderers(node.GetChild(i), hidden);
        return hidden;
    }
}
