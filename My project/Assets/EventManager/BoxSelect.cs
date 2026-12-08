using System;
using System.Collections.Generic;

/// <summary>
/// A screen-space rectangle dragged over the world (Flax <c>Runtime/BoxSelect.cs</c>, 13.7a part B).
/// Plain numbers: pixels with the top-left corner as the origin and Y growing downward, which is
/// what the engine's projection uses once the mouse Y is flipped, so the runtime can hand projected
/// points straight in.
/// </summary>
public struct BoxScreenRect
{
    public double MinX;
    public double MinY;
    public double MaxX;
    public double MaxY;

    /// <summary>A rectangle from two opposite corners, in either order — a drag can go up and to
    /// the left as easily as down and to the right.</summary>
    public static BoxScreenRect FromCorners(double ax, double ay, double bx, double by)
    {
        var rect = new BoxScreenRect
        {
            MinX = Math.Min(ax, bx),
            MinY = Math.Min(ay, by),
            MaxX = Math.Max(ax, bx),
            MaxY = Math.Max(ay, by),
        };
        return rect;
    }

    /// <summary>A zero-size rectangle, used as the seed when growing bounds from corners.</summary>
    public static BoxScreenRect At(double x, double y)
    {
        return new BoxScreenRect { MinX = x, MinY = y, MaxX = x, MaxY = y };
    }

    public double Width { get { return MaxX - MinX; } }
    public double Height { get { return MaxY - MinY; } }

    /// <summary>True when the point is inside the rectangle; the edges count as inside, so a unit
    /// exactly on the marquee's line is selected (the same rule the minimap uses).</summary>
    public bool Contains(double x, double y)
    {
        return x >= MinX && x <= MaxX && y >= MinY && y <= MaxY;
    }

    /// <summary>True when <paramref name="inner"/> fits entirely inside this rectangle —
    /// StarCraft's rule for buildings, which you must box whole rather than clip.</summary>
    public bool Covers(BoxScreenRect inner)
    {
        return Contains(inner.MinX, inner.MinY) && Contains(inner.MaxX, inner.MaxY);
    }

    /// <summary>Grows to include one more point (the corners of a projected bounding box).</summary>
    public BoxScreenRect Grown(double x, double y)
    {
        return new BoxScreenRect
        {
            MinX = Math.Min(MinX, x),
            MinY = Math.Min(MinY, y),
            MaxX = Math.Max(MaxX, x),
            MaxY = Math.Max(MaxY, y),
        };
    }
}

/// <summary>
/// One actor as the marquee sees it (13.7a part B): where its centre projects, the screen rectangle
/// of its bounds (buildings must be covered whole), and the three filters the selection applies —
/// selectable, on screen, friendly. The runtime fills this from the camera; a harness fills it by
/// hand.
/// </summary>
public class BoxSelectCandidate
{
    /// <summary>The actor this describes.</summary>
    public object Actor;

    /// <summary>Projected screen X of the actor's centre.</summary>
    public double X;

    /// <summary>Projected screen Y of the actor's centre (downward).</summary>
    public double Y;

    /// <summary>Screen rectangle of the actor's bounds; only used for buildings.</summary>
    public BoxScreenRect Bounds;

    /// <summary>True when <see cref="Bounds"/> was measured. A building with no measurable bounds
    /// stays out of a drag rather than sneaking in as a point.</summary>
    public bool HasBounds;

    /// <summary>A building (or a lifted one) — it only joins when the marquee covers it whole.</summary>
    public bool Building;

    /// <summary>The actor may be selected (<see cref="ClickSelect.IsSelectable"/>).</summary>
    public bool Selectable;

    /// <summary>The actor is inside the viewport.</summary>
    public bool OnScreen;

    /// <summary>The actor is the local player's, or fog is off so everyone counts.</summary>
    public bool Friendly;

    /// <summary>Grows <see cref="Bounds"/> to include one projected corner of the box.</summary>
    public void AddCorner(double x, double y)
    {
        Bounds = HasBounds ? Bounds.Grown(x, y) : BoxScreenRect.At(x, y);
        HasBounds = true;
    }
}

/// <summary>
/// StarCraft-style drag selection (13.7a part B): the decision half, kept free of engine types so
/// the runtime and a harness drive it directly. The runtime draws nothing and projects the actors;
/// this decides whether a drag counts as one and who is inside it.
///
/// The rectangle is screen-space over projected positions — no physics volume, no colliders, no
/// per-unit table — so a unit standing behind a rock (projecting inside the box) is still selected.
/// Flax's <c>SelectionBoxes.cs</c> paints the boxes as UI images; Misty has no canvas and no ring
/// art, so the hit test ports and the drawing does not.
/// </summary>
public static class BoxSelect
{
    /// <summary>How far the mouse must travel before a press becomes a marquee. A drag under this
    /// stays a plain click, so a shaky click never clears the selection by accident.</summary>
    public const double DragThreshold = 4.0;

    /// <summary>True when the mouse moved far enough from where it went down to be a drag.</summary>
    /// <summary>
    /// The marquee's friendly test, Flax's <c>MarqueeView.TryProject</c>
    /// (<c>Bridge/MarqueeView.cs:156</c>): with fog on only the local player's own, currently
    /// visible actors are friendly, the same rule <see cref="FogOfWarManager.IsVisibleTo"/> applies
    /// to a right click; with fog off everything is. A box drag therefore never picks up an enemy,
    /// visible or not, which is what stops a drag from grabbing the units it was drawn around.
    /// </summary>
    public static bool IsFriendly(bool fogEnabled, int localPlayer, int actorPlayer, bool visible)
    {
        return !fogEnabled || (actorPlayer == localPlayer && visible);
    }

    public static bool IsDrag(double startX, double startY, double currentX, double currentY)
    {
        return IsDrag(startX, startY, currentX, currentY, DragThreshold);
    }

    /// <summary>The same test with an explicit threshold (a harness varies it).</summary>
    public static bool IsDrag(double startX, double startY, double currentX, double currentY,
        double threshold)
    {
        double dx = currentX - startX;
        double dy = currentY - startY;
        return dx * dx + dy * dy > threshold * threshold;
    }

    /// <summary>
    /// Whether one actor is inside the marquee. A unit joins when its centre projects inside the
    /// rectangle; a building joins only when the rectangle covers its whole projected box
    /// (StarCraft's rule, so a half-boxed barracks stays out). An actor that may not be selected, is
    /// off screen, or is not the local player's is never included.
    /// </summary>
    public static bool Includes(BoxScreenRect marquee, BoxSelectCandidate candidate)
    {
        if (candidate == null || candidate.Actor == null)
            return false;
        if (!candidate.Selectable || !candidate.OnScreen || !candidate.Friendly)
            return false;
        if (candidate.Building)
            return candidate.HasBounds && marquee.Covers(candidate.Bounds);
        return marquee.Contains(candidate.X, candidate.Y);
    }

    /// <summary>
    /// The selection a released marquee produces: everything inside it, plus the actors already
    /// selected when Shift is held (<paramref name="keep"/>). Order is kept-then-new, duplicates
    /// drop, and an empty result is a legitimate answer — a plain drag over empty ground clears the
    /// selection, the way <see cref="Selection.ReplaceSelection"/> already does.
    /// </summary>
    public static List<object> Resolve(BoxScreenRect marquee,
        IEnumerable<BoxSelectCandidate> candidates, IEnumerable<object> keep)
    {
        var wanted = new List<object>();
        if (keep != null)
        {
            foreach (object actor in keep)
            {
                if (actor != null && !wanted.Contains(actor))
                    wanted.Add(actor);
            }
        }
        if (candidates != null)
        {
            foreach (BoxSelectCandidate candidate in candidates)
            {
                if (!Includes(marquee, candidate) || wanted.Contains(candidate.Actor))
                    continue;
                wanted.Add(candidate.Actor);
            }
        }
        return wanted;
    }
}
