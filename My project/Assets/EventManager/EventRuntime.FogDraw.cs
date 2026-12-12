using System;
using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// The drawing half of 13.7e (Task 62g): the fog rectangles <see cref="FogDraw"/> plans are put on the
/// ground as flat quads. The decisions — which cells, merged into which rows, up to how many — stay
/// engine-free; this partial only places and colours the quads.
///
/// <b>Why quads:</b> Flax blended fog in its renderer. Misty has no blend-mode switch and its only
/// draw switch is <c>Renderer.enabled</c>, so the port draws over the ground instead: dark quads on
/// cells nobody has seen, dimmer ones on cells seen before, none while a cell is in live vision.
///
/// <b>What a scene must hold:</b> one flat quad (a 1 m × 1 m plate is the natural one) named
/// <c>FogCell</c>, lying flat (facing +Y) — a clone takes the template's own rotation and is scaled to
/// its row. It needs a <b>transparent</b> material: the engine cannot change a material's blend mode,
/// so the template's shader decides whether the fog dims the ground or hides it. Leave the template
/// wherever you like; it is hidden while it works, and a scene without one simply keeps the fog
/// undrawn (one warning).
///
/// <b>Cost:</b> the tick is free when fog is off or the grid knows no cell. A drawn frame walks the
/// seen box once and reuses its quads and material wrappers, so it allocates nothing; a quad's colour
/// is written only when its state changed. The rectangles are capped at
/// <see cref="FogDraw.DefaultMaxRects"/> a frame, so a huge map loses its far fog rather than its frame
/// time. The quads sit at <see cref="FogDraw.DefaultHeight"/> above y = 0, so a map whose ground is
/// above that needs the plates lifted by hand.
/// </summary>
public partial class EventRuntime
{
    /// <summary>The authored flat quad every fog rectangle is cloned from.</summary>
    public const string FogCellName = FogDraw.CellName;

    private static readonly Color FogUnexploredColor = new Color(0f, 0f, 0f, 0.85f);
    private static readonly Color FogExploredColor = new Color(0f, 0f, 0f, 0.4f);

    /// <summary>The pool of fog quads: one template, then clones handed out per rectangle and reused
    /// across frames.</summary>
    private sealed class FogQuadPool
    {
        public GameObject Template;
        public bool TemplateMissing;
        public readonly List<GameObject> Quads = new List<GameObject>();
        public readonly List<Renderer> Renderers = new List<Renderer>();
        /// <summary>One <see cref="Material"/> wrapper per quad, taken once when the clone is made.</summary>
        public readonly List<Material> Materials = new List<Material>();
        /// <summary>The state last written to each quad, so an unchanged quad costs no native write.</summary>
        public readonly List<FogState> States = new List<FogState>();
        /// <summary>How many quads this frame's rectangles used; the rest are hidden.</summary>
        public int Used;
    }

    private FogQuadPool fogQuads;
    private readonly List<FogRect> fogRectPool = new List<FogRect>();

    /// <summary>How many fog quads were drawn last frame — what a test or a HUD asks.</summary>
    public int FogQuadsDrawn => fogQuads != null ? fogQuads.Used : 0;

    /// <summary>True when at least one fog quad was drawn last frame.</summary>
    public bool FogShown => FogQuadsDrawn > 0;

    /// <summary>
    /// One frame of fog drawing, run right after the fog grid's tick so the quads answer this frame's
    /// vision. A tick with no fog manager, fog off, or a grid that knows no cell costs a check and
    /// hides the quads that were up.
    /// </summary>
    private void TickFogDraw()
    {
        if (fogManager == null || !fogManager.Enabled)
        {
            HideFogQuads();
            return;
        }
        FogDraw.Rows(fogManager, fogManager.LocalPlayer, FogDraw.DefaultMaxRects, fogRectPool);
        if (fogRectPool.Count == 0)
        {
            HideFogQuads();
            return;
        }
        if (fogQuads == null)
            fogQuads = new FogQuadPool();
        fogQuads.Used = 0;
        EnsureFogTemplate();
        if (fogQuads.Template == null)
        {
            HideFogQuads();
            WarnFogCellMissing();
            return;
        }
        for (int i = 0; i < fogRectPool.Count; i++)
            DrawFogQuad(fogRectPool[i]);
        HideUnusedFogQuads();
    }

    /// <summary>Places one fog rectangle, or hides it when the pool cannot grow.</summary>
    private void DrawFogQuad(FogRect rect)
    {
        GameObject quad = TakeFogQuad();
        if (quad == null)
            return;

        fogQuads.Used++;
        quad.transform.position = new Vector3((float)rect.CenterX, (float)FogDraw.DefaultHeight,
            (float)rect.CenterZ);
        Vector3 scale = quad.transform.localScale;
        quad.transform.localScale = new Vector3((float)rect.Width, scale.y, (float)rect.Depth);

        Renderer renderer = fogQuads.Renderers[fogQuads.Used - 1];
        if (renderer != null)
            renderer.enabled = true;
        int index = fogQuads.Used - 1;
        if (fogQuads.States[index] != rect.State)
        {
            fogQuads.States[index] = rect.State;
            Material material = fogQuads.Materials[index];
            if (material != null)
            {
                try
                {
                    material.color = rect.State == FogState.Explored
                        ? FogExploredColor
                        : FogUnexploredColor;
                }
                catch (InvalidOperationException)
                {
                    if (warnedActions.Add("fog-cell-material"))
                        Debug.Log("EventRuntime: assign a transparent material to \"" + FogCellName +
                                  "\" to tint the fog; it keeps its own colour for now.");
                }
            }
        }
        if (!quad.activeSelf)
            quad.SetActive(true);
    }

    /// <summary>Finds the template once. A scene without one keeps the fog undrawn.</summary>
    private void EnsureFogTemplate()
    {
        if (fogQuads.Template != null || fogQuads.TemplateMissing)
            return;
        fogQuads.Template = GameObject.Find(FogCellName);
        if (fogQuads.Template == null)
            fogQuads.TemplateMissing = true;
    }

    /// <summary>Hands out one quad: a pooled clone when there is one, else a new clone of the
    /// template. The template is hidden while it stamps, so only quads show.</summary>
    private GameObject TakeFogQuad()
    {
        if (fogQuads.Used < fogQuads.Quads.Count)
            return fogQuads.Quads[fogQuads.Used];

        GameObject template = fogQuads.Template;
        if (template == null)
            return null;
        bool wasActive = template.activeSelf;
        if (!wasActive)
            template.SetActive(true);
        GameObject clone = Misty.Object.Instantiate(template, template.transform.position,
            template.transform.rotation);
        clone.name = FogCellName + " " + fogQuads.Quads.Count;
        Renderer renderer = clone.GetComponent<Renderer>();
        if (renderer != null)
            renderer.enabled = true;
        if (!wasActive)
            template.SetActive(false);

        fogQuads.Quads.Add(clone);
        fogQuads.Renderers.Add(renderer);
        fogQuads.Materials.Add(renderer != null ? renderer.material : null);
        // A fresh quad has no written state; Visible is never drawn, so the first colour is written.
        fogQuads.States.Add(FogState.Visible);
        return clone;
    }

    /// <summary>Hides every quad this frame did not use.</summary>
    private void HideUnusedFogQuads()
    {
        if (fogQuads == null)
            return;
        for (int i = fogQuads.Used; i < fogQuads.Quads.Count; i++)
        {
            GameObject quad = fogQuads.Quads[i];
            if (quad != null && quad.activeSelf)
                quad.SetActive(false);
        }
    }

    /// <summary>Puts every fog quad away — fog off, no template, or no drawn cell.</summary>
    private void HideFogQuads()
    {
        if (fogQuads == null)
            return;
        fogQuads.Used = 0;
        HideUnusedFogQuads();
    }

    /// <summary>Says once what the scene is missing, in the same treatment the minimap gets.</summary>
    private void WarnFogCellMissing()
    {
        if (fogQuads.TemplateMissing && warnedActions.Add("fog-cell"))
            Debug.Log("EventRuntime: fog is on but there is no flat quad actor called \"" + FogCellName +
                      "\" to draw it. Put one in the scene with a transparent material; the grid, the conditions and the click gate work without it.");
    }
}
