using System;

/// <summary>
/// The split-camera layout rules (two views, one per player): `camera split vertical` gives the
/// left and right columns, `camera split horizontal` gives the top and bottom rows, and
/// `camera split off` goes back to one full-screen view. No engine types live here, so the
/// harness drives it; the bridge that sets <c>Camera.rect</c> is <c>EventRuntime.Camera.cs</c>.
///
/// A view is a rectangle in 0..1 of the screen, from the bottom-left — the same space as
/// <c>Camera.rect</c>. A pointer pixel (pixels from the bottom-left, like
/// <c>Input.mousePosition</c>) picks the view that draws under it, so screen rays use the
/// camera of the half the pointer is in.
/// </summary>
public struct ViewRect
{
    public double X;
    public double Y;
    public double Width;
    public double Height;

    public ViewRect(double x, double y, double width, double height)
    {
        X = x;
        Y = y;
        Width = width;
        Height = height;
    }

    public double Right => X + Width;
    public double Top => Y + Height;
}

public static class SplitCamera
{
    /// <summary>The whole screen, 0..1 from the bottom-left.</summary>
    public static readonly ViewRect Full = new ViewRect(0, 0, 1, 1);

    /// <summary>`camera split vertical`: the left column (view 1).</summary>
    public static readonly ViewRect Left = new ViewRect(0, 0, 0.5, 1);

    /// <summary>`camera split vertical`: the right column (view 2).</summary>
    public static readonly ViewRect Right = new ViewRect(0.5, 0, 0.5, 1);

    /// <summary>`camera split horizontal`: the top row (view 1).</summary>
    public static readonly ViewRect Top = new ViewRect(0, 0.5, 0.5, 1);

    /// <summary>`camera split horizontal`: the bottom row (view 2).</summary>
    public static readonly ViewRect Bottom = new ViewRect(0, 0, 0.5, 0.5);

    /// <summary>Pixels a full right stick turns the first-person look per second on player 2.</summary>
    public const double StickLookPixelsPerSecond = 600;

    /// <summary>
    /// The two rects for a layout word: <c>vertical</c> (also <c>columns</c>) is left and right;
    /// <c>horizontal</c> (also <c>rows</c>) is top and bottom.
    /// </summary>
    public static bool TryLayout(string word, out ViewRect first, out ViewRect second)
    {
        first = Full;
        second = Full;
        if (string.IsNullOrWhiteSpace(word))
            return false;
        switch (word.Trim().ToLowerInvariant())
        {
            case "vertical":
            case "columns":
                first = Left;
                second = Right;
                return true;
            case "horizontal":
            case "rows":
                first = Top;
                second = Bottom;
                return true;
            default:
                return false;
        }
    }

    /// <summary>True when a viewport point (0..1 from the bottom-left) is inside the rect.</summary>
    public static bool Contains(ViewRect rect, double x, double y)
        => x >= rect.X && x <= rect.Right && y >= rect.Y && y <= rect.Top;

    /// <summary>The view a viewport point falls in: 1, 2, or 0 outside both.</summary>
    public static int ViewForViewport(double x, double y, ViewRect first, ViewRect second)
    {
        if (Contains(first, x, y))
            return 1;
        if (Contains(second, x, y))
            return 2;
        return 0;
    }

    /// <summary>1 or 2 for the view under a screen pixel (pixels from the bottom-left), else 0.</summary>
    public static int ViewForPoint(double mouseX, double mouseY, double screenWidth, double screenHeight,
        ViewRect first, ViewRect second)
    {
        if (screenWidth <= 0 || screenHeight <= 0)
            return 0;
        return ViewForViewport(mouseX / screenWidth, mouseY / screenHeight, first, second);
    }
}
