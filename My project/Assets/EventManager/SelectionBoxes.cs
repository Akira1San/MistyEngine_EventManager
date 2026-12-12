using System;
using System.Collections.Generic;

/// <summary>
/// The screen-space box drawn around each selected actor (Flax <c>Runtime/SelectionBoxes.cs</c>,
/// Task 32 part B). Plain numbers in the same space the marquee uses — pixels, top-left origin, Y
/// growing downward — so the view can reuse the marquee's projection and the tests can drive this
/// directly.
///
/// One candidate, one box: a unit is its projected centre with a minimum size (nothing to measure
/// at RTS distance, and a 1 px box on a far-away Marine reads as nothing), a building is its whole
/// projected bounds, because a building is a shape you box rather than a point. Every box is then
/// clamped into the viewport, so a box at the screen edge slides in instead of being cut in half.
///
/// The engine has no canvas and no immediate-mode drawing, so the view draws a box as four flat
/// quads in front of the camera; <see cref="Bars"/> and <see cref="WorldPerPixel"/> are the two
/// port-added helpers that turn a box into those quads. They are engine-free so the harness checks
/// them.
/// </summary>
public static class SelectionBoxes
{
    /// <summary>Smallest a box may be, in pixels. A distant or tiny unit still gets a box you can
    /// see and count.</summary>
    public const double MinimumSize = 18.0;

    /// <summary>Breathing room between a building's projected bounds and its box, in pixels, so the
    /// outline does not sit on the model's own silhouette.</summary>
    public const double Margin = 6.0;

    /// <summary>One box per selectable, friendly, on-screen candidate, in candidate order.</summary>
    public static List<BoxScreenRect> Boxes(IEnumerable<BoxSelectCandidate> candidates,
        double viewportWidth, double viewportHeight)
    {
        return Boxes(candidates, viewportWidth, viewportHeight, MinimumSize);
    }

    /// <summary>The same list with an explicit minimum size (the tests vary it).</summary>
    public static List<BoxScreenRect> Boxes(IEnumerable<BoxSelectCandidate> candidates,
        double viewportWidth, double viewportHeight, double minimumSize)
    {
        var boxes = new List<BoxScreenRect>();
        if (candidates == null)
            return boxes;
        foreach (BoxSelectCandidate candidate in candidates)
        {
            if (TryBox(candidate, viewportWidth, viewportHeight, minimumSize, out BoxScreenRect box))
                boxes.Add(box);
        }
        return boxes;
    }

    /// <summary>
    /// The box for one candidate, or false when it deserves none: a null or dead candidate, one
    /// that may not be selected, one that is not the local player's, one that is off screen, or a
    /// viewport with no size.
    /// </summary>
    public static bool TryBox(BoxSelectCandidate candidate, double viewportWidth,
        double viewportHeight, double minimumSize, out BoxScreenRect box)
    {
        box = default;
        if (candidate == null || candidate.Actor == null)
            return false;
        if (!candidate.Selectable || !candidate.Friendly || !candidate.OnScreen)
            return false;
        if (viewportWidth <= 0.0 || viewportHeight <= 0.0)
            return false;

        double minX;
        double minY;
        double maxX;
        double maxY;
        if (candidate.Building && candidate.HasBounds)
        {
            // A building is boxed by what it projects as, which is what makes a tall barracks read
            // as tall rather than as a point at its feet.
            minX = candidate.Bounds.MinX - Margin;
            minY = candidate.Bounds.MinY - Margin;
            maxX = candidate.Bounds.MaxX + Margin;
            maxY = candidate.Bounds.MaxY + Margin;
        }
        else
        {
            minX = maxX = candidate.X;
            minY = maxY = candidate.Y;
        }

        // Grow to the minimum around the box's own centre, so a unit does not shift when it gets
        // its box and a thin building stays centred on itself.
        double size = Math.Max(minimumSize, 0.0);
        double centreX = (minX + maxX) * 0.5;
        double centreY = (minY + maxY) * 0.5;
        if (maxX - minX < size)
        {
            minX = centreX - size * 0.5;
            maxX = centreX + size * 0.5;
        }
        if (maxY - minY < size)
        {
            minY = centreY - size * 0.5;
            maxY = centreY + size * 0.5;
        }

        box = Clamp(new BoxScreenRect { MinX = minX, MinY = minY, MaxX = maxX, MaxY = maxY },
            viewportWidth, viewportHeight);
        return true;
    }

    /// <summary>
    /// Slides a box inside the viewport without resizing it, and shrinks it to the viewport when it
    /// is larger than the screen — a box bigger than the window cannot be slid anywhere, and letting
    /// it hang outside would draw half a border.
    /// </summary>
    public static BoxScreenRect Clamp(BoxScreenRect rect, double viewportWidth, double viewportHeight)
    {
        double width = Math.Min(rect.Width, viewportWidth);
        double height = Math.Min(rect.Height, viewportHeight);
        double minX = Math.Min(Math.Max(rect.MinX, 0.0), viewportWidth - width);
        double minY = Math.Min(Math.Max(rect.MinY, 0.0), viewportHeight - height);
        return new BoxScreenRect
        {
            MinX = minX,
            MinY = minY,
            MaxX = minX + width,
            MaxY = minY + height,
        };
    }

    /// <summary>
    /// The four edges of one box, as thin rectangles, in bottom-to-top drawing order. Port-added:
    /// the engine has no rectangle stroke, so the view draws each edge as its own quad. A thin edge
    /// is grown to the box's own height (or width), so a box smaller than the line still draws a
    /// line instead of nothing.
    /// </summary>
    public static void Bars(BoxScreenRect box, double thickness, List<BoxScreenRect> into)
    {
        if (into == null)
            return;
        double edge = Math.Max(thickness, 0.0);
        if (box.Width <= 0.0 || box.Height <= 0.0 || edge <= 0.0)
            return;
        double vertical = Math.Min(edge, box.Width);
        double horizontal = Math.Min(edge, box.Height);
        into.Add(new BoxScreenRect { MinX = box.MinX, MinY = box.MinY, MaxX = box.MaxX, MaxY = box.MinY + horizontal });
        into.Add(new BoxScreenRect { MinX = box.MinX, MinY = box.MaxY - horizontal, MaxX = box.MaxX, MaxY = box.MaxY });
        into.Add(new BoxScreenRect { MinX = box.MinX, MinY = box.MinY, MaxX = box.MinX + vertical, MaxY = box.MaxY });
        into.Add(new BoxScreenRect { MinX = box.MaxX - vertical, MinY = box.MinY, MaxX = box.MaxX, MaxY = box.MaxY });
    }

    /// <summary>How many near-clip planes in front of the camera the overlay sits. Two leaves room
    /// for the plane itself and any clipping slop.</summary>
    public const double OverlayNearFactor = 2.0;

    /// <summary>The depth used when a camera reports no usable near plane, in metres.</summary>
    public const double DefaultOverlayDepth = 0.75;

    /// <summary>
    /// How far in front of the camera the drawn quads sit, in metres — past the near clip plane,
    /// which would otherwise cut them away entirely. A camera with a 5 m near plane needs its
    /// quads at 10 m, not at a fixed 0.75 m. A zero, negative or NaN near plane answers the
    /// fallback depth.
    /// </summary>
    public static double OverlayDepth(double nearClipPlane)
    {
        if (double.IsNaN(nearClipPlane) || nearClipPlane <= 0.0)
            return DefaultOverlayDepth;
        return nearClipPlane * OverlayNearFactor;
    }

    /// <summary>
    /// How many metres one pixel spans at <paramref name="distance"/> metres in front of a camera
    /// with a vertical field of view of <paramref name="fieldOfViewDegrees"/>, on a screen
    /// <paramref name="pixelHeight"/> pixels tall. Port-added: the view needs it to size a screen
    /// box's quads in the world.
    /// </summary>
    public static double WorldPerPixel(double distance, double fieldOfViewDegrees, double pixelHeight)
    {
        if (distance <= 0.0 || pixelHeight <= 0.0)
            return 0.0;
        double half = Math.Max(0.0, fieldOfViewDegrees) * 0.5 * Math.PI / 180.0;
        return 2.0 * distance * Math.Tan(half) / pixelHeight;
    }
}
