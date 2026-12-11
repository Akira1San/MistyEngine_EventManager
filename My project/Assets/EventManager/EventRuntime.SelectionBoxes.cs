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
/// thin quads placed <see cref="OverlayDepth"/> metres in front of the camera, turned with it and
/// scaled by <see cref="SelectionBoxes.WorldPerPixel"/>. The numbers behind that are engine-free
/// and checked headlessly; the quads themselves are only as good as the scene's template.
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

    /// <summary>How far in front of the camera the bars sit, in metres — past the near plane and
    /// past anything the camera is allowed to see.</summary>
    private const float OverlayDepth = 0.75f;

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
        /// <summary>How many bars this frame's boxes used; the rest are hidden.</summary>
        public int Used;
    }

    private SelectionBarPool selectionBars;

    /// <summary>The candidates and boxes are rebuilt every frame; keeping the lists avoids garbage
    /// in a system that runs even when nothing is selected.</summary>
    private readonly List<BoxSelectCandidate> overlayCandidates = new List<BoxSelectCandidate>();
    private readonly List<BoxScreenRect> overlayBoxes = new List<BoxScreenRect>();
    private readonly List<BoxScreenRect> overlayBarRects = new List<BoxScreenRect>();

    /// <summary>The actors that were given a ring last frame, so a deselected unit's ring is turned
    /// off without searching the whole scene.</summary>
    private readonly List<object> ringedActors = new List<object>();

    /// <summary>How many bars were drawn last frame — what a test or a HUD asks.</summary>
    public int SelectionOverlayBars => selectionBars != null ? selectionBars.Used : 0;

    /// <summary>True when at least one bar was drawn last frame.</summary>
    public bool SelectionOverlayShown => SelectionOverlayBars > 0;

    /// <summary>
    /// One frame of selection feedback, run after the camera has settled so the boxes land where the
    /// units are drawn this frame. Cheap when nothing is selected and no box is hovered or dragged:
    /// the pool is hidden and no projection runs.
    /// </summary>
    private void TickSelectionOverlay()
    {
        if (selectionBars == null)
            selectionBars = new SelectionBarPool();
        selectionBars.Used = 0;

        Camera cam = Camera.main;
        if (cam == null || cam.pixelWidth <= 0 || cam.pixelHeight <= 0)
        {
            HideSelectionBars();
            TickSelectionRings();
            return;
        }

        EnsureSelectionBarTemplate();

        IReadOnlyList<object> selected = Selection.Selected;
        int drawn = 0;

        if (selected.Count > 0 && selectionBars.Template != null)
        {
            overlayCandidates.Clear();
            for (int i = 0; i < selected.Count; i++)
            {
                var actor = selected[i] as GameObject;
                if (actor != null && TryProjectActor(cam, actor, out BoxSelectCandidate candidate))
                    overlayCandidates.Add(candidate);
            }
            overlayBoxes.Clear();
            overlayBoxes.AddRange(SelectionBoxes.Boxes(overlayCandidates, cam.pixelWidth, cam.pixelHeight));
            for (int i = 0; i < overlayBoxes.Count; i++)
            {
                DrawScreenBox(cam, overlayBoxes[i], SelectionBorderPixels, SelectionColor);
                drawn++;
            }
        }

        // The drag rectangle: the same marquee the release will resolve, drawn while the button is
        // down and the pointer has travelled past the click threshold.
        if (selectionDragging && selectionBars.Template != null)
        {
            Vector3 mouse = Input.mousePosition;
            BoxScreenRect marquee = BoxScreenRect.FromCorners(selectionPressX, selectionPressY,
                mouse.x, cam.pixelHeight - mouse.y);
            marquee = SelectionBoxes.Clamp(marquee, cam.pixelWidth, cam.pixelHeight);
            if (marquee.Width > 0.0 && marquee.Height > 0.0)
            {
                DrawScreenBox(cam, marquee, SelectionBorderPixels, SelectionColor);
                drawn++;
            }
        }

        if (selectionBars.Template != null && TryHoveredActor(cam, out GameObject hovered) &&
            TryProjectActor(cam, hovered, out BoxSelectCandidate hoverCandidate))
        {
            var one = new List<BoxSelectCandidate> { hoverCandidate };
            List<BoxScreenRect> boxes = SelectionBoxes.Boxes(one, cam.pixelWidth, cam.pixelHeight);
            if (boxes.Count > 0)
            {
                DrawScreenBox(cam, boxes[0], HoverBorderPixels, HoverColor);
                drawn++;
            }
        }

        HideUnusedBars();
        if (drawn == 0 && selected.Count > 0 && selectionBars.Template == null)
            WarnSelectionBarMissing();
        TickSelectionRings();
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
    /// Draws one screen rectangle's four edges. Each edge becomes a quad at
    /// <see cref="OverlayDepth"/>, turned with the camera: the horizontal and vertical side of the
    /// view are the camera's own, so the rectangle stays parallel to the screen however the view
    /// turns.
    /// </summary>
    private void DrawScreenBox(Camera cam, BoxScreenRect box, double thicknessPixels, Color color)
    {
        if (box.Width <= 0.0 || box.Height <= 0.0)
            return;
        double worldPerPixel = SelectionBoxes.WorldPerPixel(OverlayDepth, cam.fieldOfView,
            cam.pixelHeight);
        if (worldPerPixel <= 0.0)
            return;

        overlayBarRects.Clear();
        SelectionBoxes.Bars(box, thicknessPixels, overlayBarRects);
        for (int i = 0; i < overlayBarRects.Count; i++)
            DrawBar(cam, overlayBarRects[i], worldPerPixel, color);
    }

    /// <summary>Places one bar, or hides it when the pool cannot grow.</summary>
    private void DrawBar(Camera cam, BoxScreenRect rect, double worldPerPixel, Color color)
    {
        GameObject bar = TakeBar();
        if (bar == null)
            return;

        // Pixels are top-left with Y down; the camera's points are bottom-left with Y up.
        float screenX = (float)(rect.MinX + rect.Width * 0.5);
        float screenY = cam.pixelHeight - (float)(rect.MinY + rect.Height * 0.5);
        bar.transform.position = cam.ScreenToWorldPoint(new Vector3(screenX, screenY, OverlayDepth));
        bar.transform.rotation = cam.transform.rotation;
        Vector3 scale = bar.transform.localScale;
        bar.transform.localScale = new Vector3(
            (float)(rect.Width * worldPerPixel), (float)(rect.Height * worldPerPixel), scale.z);

        Renderer renderer = selectionBars.Renderers[selectionBars.Used];
        if (renderer != null)
        {
            renderer.enabled = true;
            // A template still on the engine's Default-Material cannot take a colour, and the
            // engine throws for it; the box is then drawn in the template's own colour.
            try
            {
                renderer.material.color = color;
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
