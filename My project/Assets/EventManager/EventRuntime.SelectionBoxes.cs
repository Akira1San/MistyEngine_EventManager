using System;
using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// The drawing half of RTS selection feedback (Flax <c>Bridge/SelectionBoxesView.cs</c>,
/// <c>Bridge/MarqueeView.cs</c>, <c>Bridge/HoverBoxView.cs</c> and <c>Bridge/SelectionView.cs</c>,
/// Task 32 part B). The decisions stay in <see cref="Selection"/>, <see cref="BoxSelect"/> and
/// <see cref="SelectionBoxes"/>; this partial only puts pixels on the screen.
///
/// <b>Why quads and not a canvas:</b> the engine has no canvas, no rectangle stroke and no
/// immediate-mode drawing. It does have flat meshes and a camera, so a screen box is drawn as four
/// thin quads placed twice the camera's near clip distance in front of it (never a fixed depth, or
/// a camera with a large near plane would clip them away), turned with it and scaled by
/// <see cref="SelectionBoxes.WorldPerPixel"/>. The numbers behind that are engine-free and checked
/// headlessly; the quads themselves are only as good as the scene's template.
///
/// <b>What a scene must hold:</b> one flat quad (a 1 m × 1 m plate is the natural one) named
/// <c>SelectionBoxBar</c>, facing +Z. It is the stamp, not a bar: every bar is a clone of it, so
/// leave it wherever you like — it is hidden while it works. A unit that should also show a ground
/// ring can carry a child actor named <c>SelectionRing</c>, which is switched on and off with the
/// selection.
///
/// <b>Colours:</b> cyan for a selected unit, amber for the actor under the pointer, and the same
/// cyan for the drag rectangle. They are written to each bar's own material, so a scene's template
/// colour does not matter.
///
/// <b>Cost:</b> the tick is free when the selection is empty and no drag runs — no camera read, no
/// ray, no allocation. The hover box belongs to the selected view, so it is drawn while something
/// is selected or a drag is running, and its ray is cast only when the pointer moved. A drawn
/// frame allocates nothing: the bars, their renderers and one material wrapper each are pooled,
/// and the candidate objects are refilled in place.
///
/// <b>What is not drawn:</b> the marquee's translucent fill (an opaque quad would hide the units
/// the drag is choosing between) and the control-group labels (a text panel is scene content, not a
/// view of the selection).
/// </summary>
public partial class EventRuntime
{
    /// <summary>The authored quad every bar is cloned from.</summary>
    public const string SelectionBoxBarName = "SelectionBoxBar";

    /// <summary>The optional child actor that marks one unit as selected on the ground.</summary>
    public const string SelectionRingName = "SelectionRing";

    /// <summary>How far in front of the camera the bars sit, in metres — twice the camera's own near
    /// clip plane, so a camera that clips closer than 0.75 m still shows them.
    /// See <see cref="SelectionBoxes.OverlayDepth"/>.</summary>
    private static float OverlayDepthOf(Camera cam)
    {
        return (float)global::SelectionBoxes.OverlayDepth(cam.nearClipPlane);
    }

    /// <summary>Border width of a selection box, in pixels.</summary>
    private const double SelectionBorderPixels = 1.5;

    /// <summary>Border width of a hover box, in pixels — thicker, so the two read apart by weight as
    /// well as by colour.</summary>
    private const double HoverBorderPixels = 2.0;

    private static readonly Color SelectionColor = new Color(0.45f, 0.85f, 1f, 0.9f);
    private static readonly Color HoverColor = new Color(1f, 0.72f, 0.25f, 0.95f);

    /// <summary>The pool of bars: one template, then clones handed out per edge and reused across
    /// frames.</summary>
    private sealed class SelectionBarPool
    {
        public GameObject Template;
        public bool TemplateMissing;
        public readonly List<GameObject> Bars = new List<GameObject>();
        public readonly List<Renderer> Renderers = new List<Renderer>();
        /// <summary>One <see cref="Material"/> wrapper per bar, taken once when the clone is made:
        /// asking the renderer each frame would make a new wrapper every frame.</summary>
        public readonly List<Material> Materials = new List<Material>();
        /// <summary>How many bars this frame's boxes used; the rest are hidden.</summary>
        public int Used;
    }

    private SelectionBarPool selectionBars;

    /// <summary>The candidate pool for the selected boxes and the hover box, reused every frame so
    /// a tick allocates nothing. A pooled candidate is refilled in place, bounds included.</summary>
    private readonly List<BoxSelectCandidate> overlayCandidates = new List<BoxSelectCandidate>();
    private BoxSelectCandidate hoverCandidate;
    private readonly List<BoxScreenRect> overlayBarRects = new List<BoxScreenRect>();

    /// <summary>The pointer position the hover ray was last cast for, and the actor it found. A
    /// still pointer keeps the actor and only reprojects it; a moved one looks again.</summary>
    private Vector3 hoverMouse;
    private bool hoverMouseKnown;
    private GameObject hoverActor;

    /// <summary>The actors that were given a ring last frame, so a deselected unit's ring is turned
    /// off without searching the whole scene.</summary>
    private readonly List<object> ringedActors = new List<object>();

    /// <summary>How many bars were drawn last frame — what a test or a HUD asks.</summary>
    public int SelectionOverlayBars => selectionBars != null ? selectionBars.Used : 0;

    /// <summary>True when at least one bar was drawn last frame.</summary>
    public bool SelectionOverlayShown => SelectionOverlayBars > 0;

    /// <summary>
    /// One frame of selection feedback, run after the camera has settled so the boxes land where the
    /// units are drawn this frame. The idle path is free: with nothing selected and no drag there is
    /// no box, no camera read and no ray, and the rings have nothing to change once they are off.
    /// </summary>
    private void TickSelectionOverlay()
    {
        IReadOnlyList<object> selected = Selection.Selected;
        if (selected.Count == 0 && !selectionDragging)
        {
            if (selectionBars != null && selectionBars.Used > 0)
            {
                selectionBars.Used = 0;
                HideUnusedBars();
            }
            // Nothing is hovered while the feature is idle, so the next selection looks again.
            hoverMouseKnown = false;
            hoverActor = null;
            if (ringedActors.Count > 0)
                TickSelectionRings();
            return;
        }

        if (selectionBars == null)
            selectionBars = new SelectionBarPool();
        selectionBars.Used = 0;

        Camera cam = PointerCamera();
        if (cam == null || cam.pixelWidth <= 0 || cam.pixelHeight <= 0)
        {
            HideSelectionBars();
            TickSelectionRings();
            return;
        }

        EnsureSelectionBarTemplate();
        int drawn = 0;
        if (selectionBars.Template != null)
        {
            drawn += DrawSelectedBoxes(cam, selected);
            if (selectionDragging && DrawDragRectangle(cam))
                drawn++;
            if (DrawHoverBox(cam))
                drawn++;
        }

        HideUnusedBars();
        if (drawn == 0 && selected.Count > 0 && selectionBars.Template == null)
            WarnSelectionBarMissing();
        TickSelectionRings();
    }

    /// <summary>
    /// Draws the box of every selected actor, projecting only those. The candidate objects come from
    /// a pool and are refilled in place, so a tick allocates nothing; an actor that fails the
    /// filters does not take a pool slot.
    /// </summary>
    private int DrawSelectedBoxes(Camera cam, IReadOnlyList<object> selected)
    {
        int used = 0;
        int drawn = 0;
        for (int i = 0; i < selected.Count; i++)
        {
            var actor = selected[i] as GameObject;
            if (actor == null)
                continue;
            BoxSelectCandidate candidate;
            if (used < overlayCandidates.Count)
            {
                candidate = overlayCandidates[used];
            }
            else
            {
                candidate = new BoxSelectCandidate();
                overlayCandidates.Add(candidate);
            }
            if (!ProjectActor(cam, actor, candidate))
                continue;
            used++;
            if (!SelectionBoxes.TryBox(candidate, cam.pixelWidth, cam.pixelHeight,
                    SelectionBoxes.MinimumSize, out BoxScreenRect box))
                continue;
            DrawScreenBox(cam, box, SelectionBorderPixels, SelectionColor);
            drawn++;
        }
        return drawn;
    }

    /// <summary>The drag rectangle: the same marquee the release will resolve, drawn while the
    /// button is down and the pointer has travelled past the click threshold.</summary>
    private bool DrawDragRectangle(Camera cam)
    {
        Vector3 mouse = Input.mousePosition;
        BoxScreenRect marquee = BoxScreenRect.FromCorners(selectionPressX, selectionPressY,
            mouse.x, cam.pixelHeight - mouse.y);
        marquee = SelectionBoxes.Clamp(marquee, cam.pixelWidth, cam.pixelHeight);
        if (marquee.Width <= 0.0 || marquee.Height <= 0.0)
            return false;
        DrawScreenBox(cam, marquee, SelectionBorderPixels, SelectionColor);
        return true;
    }

    /// <summary>
    /// The amber box around the actor under the pointer. The ray is cast only when the pointer
    /// moved; between moves the actor it found is projected again, so a turning camera keeps the box
    /// on the actor and a still pointer costs no ray. A pooled candidate holds the result.
    /// </summary>
    private bool DrawHoverBox(Camera cam)
    {
        Vector3 mouse = Input.mousePosition;
        if (!hoverMouseKnown || mouse.x != hoverMouse.x || mouse.y != hoverMouse.y)
        {
            hoverMouse = mouse;
            hoverMouseKnown = true;
            hoverActor = TryHoveredActor(cam, out GameObject found) ? found : null;
        }
        if (hoverActor == null)
            return false;
        if (hoverCandidate == null)
            hoverCandidate = new BoxSelectCandidate();
        if (!ProjectActor(cam, hoverActor, hoverCandidate))
            return false;
        if (!SelectionBoxes.TryBox(hoverCandidate, cam.pixelWidth, cam.pixelHeight,
                SelectionBoxes.MinimumSize, out BoxScreenRect box))
            return false;
        DrawScreenBox(cam, box, HoverBorderPixels, HoverColor);
        return true;
    }

    /// <summary>The actor under the pointer that deserves a hover box: one with a sheet, and not
    /// under a UI element (a panel owns its own hover look).</summary>
    private bool TryHoveredActor(Camera cam, out GameObject actor)
    {
        actor = null;
        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
            return false;
        Ray ray = cam.ScreenPointToRay(Input.mousePosition);
        RaycastHit hit;
        if (!Physics.Raycast(ray.origin, ray.direction, out hit, 1000f))
            return false;
        if (hit.collider == null)
            return false;
        actor = SheetActorOf(hit.collider.gameObject);
        return actor != null;
    }

    /// <summary>
    /// Draws one screen rectangle's four edges. Each edge becomes a quad just past the camera's
    /// near clip plane, turned with the camera: the horizontal and vertical side of the view are
    /// the camera's own, so the rectangle stays parallel to the screen however the view turns.
    /// </summary>
    private void DrawScreenBox(Camera cam, BoxScreenRect box, double thicknessPixels, Color color)
    {
        if (box.Width <= 0.0 || box.Height <= 0.0)
            return;
        float depth = OverlayDepthOf(cam);
        double worldPerPixel = SelectionBoxes.WorldPerPixel(depth, cam.fieldOfView,
            cam.pixelHeight);
        if (worldPerPixel <= 0.0)
            return;

        overlayBarRects.Clear();
        SelectionBoxes.Bars(box, thicknessPixels, overlayBarRects);
        for (int i = 0; i < overlayBarRects.Count; i++)
            DrawBar(cam, overlayBarRects[i], depth, worldPerPixel, color);
    }

    /// <summary>Places one bar, or hides it when the pool cannot grow.</summary>
    private void DrawBar(Camera cam, BoxScreenRect rect, float depth, double worldPerPixel, Color color)
    {
        GameObject bar = TakeBar();
        if (bar == null)
            return;

        // Pixels are top-left with Y down; the camera's points are bottom-left with Y up.
        float screenX = (float)(rect.MinX + rect.Width * 0.5);
        float screenY = cam.pixelHeight - (float)(rect.MinY + rect.Height * 0.5);
        bar.transform.position = cam.ScreenToWorldPoint(new Vector3(screenX, screenY, depth));
        bar.transform.rotation = cam.transform.rotation;
        Vector3 scale = bar.transform.localScale;
        bar.transform.localScale = new Vector3(
            (float)(rect.Width * worldPerPixel), (float)(rect.Height * worldPerPixel), scale.z);

        Renderer renderer = selectionBars.Renderers[selectionBars.Used];
        if (renderer != null)
            renderer.enabled = true;
        // The wrapper is the pooled one, so a drawn frame makes no Material object. A template still
        // on the engine's Default-Material cannot take a colour, and the engine throws for it; the
        // box is then drawn in the template's own colour.
        Material material = selectionBars.Materials[selectionBars.Used];
        if (material != null)
        {
            try
            {
                material.color = color;
            }
            catch (InvalidOperationException)
            {
                if (warnedActions.Add("selection-box-material"))
                    Debug.Log("EventRuntime: assign a material to \"" + SelectionBoxBarName +
                              "\" to colour the selection boxes; it keeps its own colour for now.");
            }
        }
        if (!bar.activeSelf)
            bar.SetActive(true);
        selectionBars.Used++;
    }

    /// <summary>Finds the template once. A scene without one still selects; it just shows no box.</summary>
    private void EnsureSelectionBarTemplate()
    {
        if (selectionBars.Template != null || selectionBars.TemplateMissing)
            return;
        selectionBars.Template = GameObject.Find(SelectionBoxBarName);
        if (selectionBars.Template == null)
            selectionBars.TemplateMissing = true;
    }

    /// <summary>
    /// Hands out one bar: a pooled clone when there is one, else a new clone of the template. The
    /// template is hidden while it stamps, so only bars show.
    /// </summary>
    private GameObject TakeBar()
    {
        if (selectionBars.Used < selectionBars.Bars.Count)
            return selectionBars.Bars[selectionBars.Used];

        GameObject template = selectionBars.Template;
        if (template == null)
            return null;
        bool wasActive = template.activeSelf;
        if (!wasActive)
            template.SetActive(true);
        GameObject clone = Misty.Object.Instantiate(template, template.transform.position,
            template.transform.rotation);
        clone.name = SelectionBoxBarName + " " + selectionBars.Bars.Count;
        Renderer renderer = clone.GetComponent<Renderer>();
        if (renderer != null)
            renderer.enabled = true;
        if (!wasActive)
            template.SetActive(false);

        selectionBars.Bars.Add(clone);
        selectionBars.Renderers.Add(renderer);
        selectionBars.Materials.Add(renderer != null ? renderer.material : null);
        return clone;
    }

    /// <summary>Hides every bar the frame did not use.</summary>
    private void HideUnusedBars()
    {
        if (selectionBars == null)
            return;
        for (int i = selectionBars.Used; i < selectionBars.Bars.Count; i++)
        {
            GameObject bar = selectionBars.Bars[i];
            if (bar != null && bar.activeSelf)
                bar.SetActive(false);
        }
    }

    /// <summary>Puts every bar away — no camera, or the view is off.</summary>
    private void HideSelectionBars()
    {
        if (selectionBars == null)
            return;
        selectionBars.Used = 0;
        HideUnusedBars();
    }

    /// <summary>
    /// Switches the optional ground rings: a selected actor's <c>SelectionRing</c> child is turned
    /// on, a deselected one off. Only the actors that changed are touched, so a selection that does
    /// not move costs a comparison per selected actor and nothing in the scene graph.
    /// </summary>
    private void TickSelectionRings()
    {
        IReadOnlyList<object> selected = Selection.Selected;
        for (int i = ringedActors.Count - 1; i >= 0; i--)
        {
            object actor = ringedActors[i];
            if (Selection.IsSelected(actor))
                continue;
            ringedActors.RemoveAt(i);
            SetRing(actor, false);
        }
        for (int i = 0; i < selected.Count; i++)
        {
            object actor = selected[i];
            if (ringedActors.Contains(actor))
                continue;
            if (SetRing(actor, true))
                ringedActors.Add(actor);
        }
    }

    /// <summary>Turns one actor's ring child on or off. False when it has none — the screen box is
    /// then the only look, which is fine.</summary>
    private static bool SetRing(object target, bool on)
    {
        var actor = target as GameObject;
        if (actor == null)
            return false;
        GameObject ring = FindRing(actor);
        if (ring == null)
            return false;
        if (ring.activeSelf != on)
            ring.SetActive(on);
        return true;
    }

    /// <summary>The first descendant named <c>SelectionRing</c>, or null.</summary>
    private static GameObject FindRing(GameObject actor)
    {
        Transform t = actor.transform;
        int count = t.childCount;
        for (int i = 0; i < count; i++)
        {
            Transform child = t.GetChild(i);
            if (child == null)
                continue;
            GameObject go = child.gameObject;
            if (go.name == SelectionRingName)
                return go;
            GameObject nested = FindRing(go);
            if (nested != null)
                return nested;
        }
        return null;
    }

    /// <summary>Says once what the scene is missing, in the same treatment the minimap gets.</summary>
    private void WarnSelectionBarMissing()
    {
        if (selectionBars.TemplateMissing && warnedActions.Add("selection-box-bar"))
            Debug.Log("EventRuntime: the selection needs a flat quad actor called \"" + SelectionBoxBarName +
                      "\" to draw the boxes around selected units. Put one in the scene; the selection itself works without it.");
    }
}
