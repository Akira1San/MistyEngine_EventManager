using System;
using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// The drawing half of the resolved cursor (62f port of Flax <c>Bridge/CursorView.cs</c> and
/// <c>Bridge/CursorCatalog.cs</c>, Task 48 Parts B and C). Which cursor is right stays where it
/// already was — <c>push cursor</c> / <c>pop cursor</c> / <c>hide cursor</c> resolve a name and
/// mirror it in the <c>cursor</c> global — and this partial only puts the art on screen.
///
/// <b>Why the art is a scene actor:</b> this engine's <c>Cursor</c> exposes only
/// <c>visible</c> and <c>lockState</c> — no custom image, no cursor type — and it has no canvas to
/// host a UI cursor. So one actor per cursor, named <c>Cursor_&lt;Name&gt;</c>, is the art: the
/// actor itself is the frame, and each child actor is one more frame in child order. The actor is
/// placed where the pointer is, in front of the camera, and turned with it.
///
/// <b>What a sheet writes, on the cursor actor's own sheet:</b> <c>my Cursor fps</c> (else
/// <see cref="CursorArt.DefaultFps"/>), <c>my Cursor hotspot</c> (pixels, <c>4, 4</c>) and
/// <c>my Cursor fallback</c>. The fallback word is read and reported, not applied: there is no OS
/// cursor type to set.
///
/// <b>Deviations from Flax, stated:</b> the pointer is not hidden while the art shows — a scene
/// that wants that already has <c>hide cursor</c>, and this engine's pointer visibility is one
/// flag the words own. The frame's reference point is the actor's own origin, not a control's
/// top-left corner, because an actor has no layout rectangle. And the placement is the point under
/// the pointer at twice the camera's near clip distance, the same depth the selection boxes use.
/// </summary>
public partial class EventRuntime
{
    /// <summary>The actor drawing the cursor right now, and which cursor it draws.</summary>
    private GameObject cursorPlate;
    private string cursorPlateName = "";

    /// <summary>The frame child shown last, or -1 while none is.</summary>
    private int cursorFrame = -1;

    /// <summary>The hotspot of the cursor being drawn, in pixels.</summary>
    private double cursorHotspotX;
    private double cursorHotspotY;

    /// <summary>True when the cursor art is on screen — what a test or a HUD asks.</summary>
    public bool CursorArtShown => cursorPlate != null && cursorPlate.activeSelf;

    /// <summary>
    /// One frame of cursor art, run after the camera has settled so the plate lands where the
    /// view is this frame. The idle path costs one string compare: a scene whose cursor has no
    /// <c>Cursor_</c> actor draws nothing and says so once.
    /// </summary>
    private void TickCursorArt()
    {
        // `lock cursor` captures the pointer for look, so no rule may draw it (Flax's rule).
        if (cursorLocked)
        {
            HideCursorPlate();
            return;
        }
        string name = ResolvedCursorName();
        if (!CursorArt.IsDrawable(name))
        {
            HideCursorPlate();
            return;
        }
        if (cursorPlate == null || !string.Equals(cursorPlateName, name, StringComparison.OrdinalIgnoreCase))
        {
            GameObject found = GameObject.Find(CursorArt.ActorName(name));
            if (found == null)
            {
                HideCursorPlate();
                cursorPlateName = "";
                if (warnedActions.Add("cursor-art:" + name))
                    Debug.Log("EventRuntime: the cursor \u201C" + name + "\u201D has art but the scene has no " +
                              "actor named \u201C" + CursorArt.ActorName(name) + "\u201D. Add one with a child " +
                              "actor per frame, or give the cursor no art so the OS pointer shows. Cursor " +
                              "actors in this scene: " + CursorActorNames() + ".");
                return;
            }
            HideCursorPlate();
            cursorPlate = found;
            cursorPlateName = name;
        }

        Camera cam = PointerCamera();
        if (cam == null || cam.pixelWidth <= 0 || cam.pixelHeight <= 0)
        {
            HideCursorPlate();
            return;
        }

        SheetInstance owner = SheetFor(cursorPlate);
        EventVariables variables = owner != null ? owner.Variables : null;
        double fps = ReadCursorNumber(variables, cursorPlate, CursorVariables.FpsVariable, CursorArt.DefaultFps);
        string hotspotText = ReadCursorText(variables, cursorPlate, CursorVariables.HotspotVariable);
        if (CursorArt.TryHotspot(hotspotText, out double hotspotX, out double hotspotY))
        {
            cursorHotspotX = hotspotX;
            cursorHotspotY = hotspotY;
        }
        string fallback = CursorArt.FallbackName(
            ReadCursorText(variables, cursorPlate, CursorVariables.FallbackVariable));
        if (fallback.Length > 0 && warnedActions.Add("cursor-fallback:" + name))
            Debug.Log("EventRuntime: `my Cursor fallback` is \u201C" + fallback + "\u201D, but this engine's " +
                      "pointer has no type or image to set \u2014 the cursor actor \u201C" + CursorArt.ActorName(name) +
                      "\u201D is the art to show.");

        if (!cursorPlate.activeSelf)
            cursorPlate.SetActive(true);
        ShowCursorFrame(CursorArt.FrameIndexAt(fps, cursorPlate.transform.childCount, Misty.Time.time));

        // Pixels are bottom-left with Y up in this engine (Flax's grew down), so the hotspot's Y
        // lifts the art up the screen; CursorArt.Offset owns that sign.
        float depth = OverlayDepthOf(cam);
        double worldPerPixel = SelectionBoxes.WorldPerPixel(depth, cam.fieldOfView, cam.pixelHeight);
        CursorArt.Offset(cursorHotspotX, cursorHotspotY, worldPerPixel, out double right, out double up);
        Vector3 mouse = Input.mousePosition;
        Vector3 point = cam.ScreenToWorldPoint(new Vector3(mouse.x, mouse.y, depth));
        Transform view = cam.transform;
        cursorPlate.transform.position = point + view.right * (float)right + view.up * (float)up;
        cursorPlate.transform.rotation = view.rotation;
    }

    /// <summary>
    /// Switches the frame children so only the shown one is active. A still cursor (no children)
    /// shows the actor itself. The work happens only on a frame change, so a 12 fps cursor costs
    /// one comparison on the other ticks.
    /// </summary>
    private void ShowCursorFrame(int index)
    {
        if (index < 0 || cursorFrame == index)
            return;
        cursorFrame = index;
        Transform root = cursorPlate.transform;
        for (int i = 0; i < root.childCount; i++)
        {
            GameObject frame = root.GetChild(i).gameObject;
            bool wanted = i == index;
            if (frame != null && frame.activeSelf != wanted)
                frame.SetActive(wanted);
        }
    }

    /// <summary>Puts the cursor art away and makes the next show re-pick its frame.</summary>
    private void HideCursorPlate()
    {
        if (cursorPlate != null && cursorPlate.activeSelf)
            cursorPlate.SetActive(false);
        cursorFrame = -1;
    }

    /// <summary>A number the cursor actor wrote on its own sheet, or the fallback when it wrote
    /// none. A text value that is not a number reads as 0, the same "unset" a sheet sees.</summary>
    private static double ReadCursorNumber(EventVariables variables, object actor, string name, double fallback)
    {
        if (variables == null || actor == null || !variables.HasLocal(actor, name))
            return fallback;
        return variables.GetLocal(actor, name).AsNumber();
    }

    /// <summary>A text the cursor actor wrote on its own sheet, or "" when it wrote none.</summary>
    private static string ReadCursorText(EventVariables variables, object actor, string name)
    {
        if (variables == null || actor == null || !variables.HasLocal(actor, name))
            return "";
        return variables.GetLocal(actor, name).AsText();
    }

    /// <summary>Names of this scene's cursor actors, for the "I couldn't find it" warning.</summary>
    private string CursorActorNames()
    {
        var names = new List<string>();
        IReadOnlyList<object> actors = World.Actors();
        for (int i = 0; i < actors.Count; i++)
        {
            GameObject go = actors[i] as GameObject;
            if (go == null || go.name == null)
                continue;
            if (go.name.StartsWith(CursorArt.ActorPrefix, StringComparison.OrdinalIgnoreCase))
                names.Add(go.name);
        }
        names.Sort(StringComparer.OrdinalIgnoreCase);
        return names.Count == 0 ? "(none)" : string.Join(", ", names.ToArray());
    }
}
