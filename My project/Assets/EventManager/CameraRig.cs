using System;
using Game;

/// <summary>
/// The RTS free camera (Flax Task 26, sub-slices 60a/60b), ported from <c>Runtime/CameraRig.cs</c>:
/// zoom clamps, the zoomed height and depth, the pan speed that scales with zoom, edge and key pan,
/// and the pan step. No engine types live here, so the harness drives it; the tick that moves the
/// real camera is <c>EventRuntime.Camera.cs</c>.
///
/// <b>Zoom</b> is the source's rule: 1 is the framing the scene authored, and a <b>larger</b> zoom
/// brings the camera <b>closer</b>. 0.25 is the furthest out and 4 the closest in. Zoom divides the
/// height and the depth (<see cref="ScaleFor"/>) — never the field of view — so the view keeps its
/// pitch and the ground keeps its true shape. <c>camera zoom in</c> and the wheel add
/// <see cref="ZoomStep"/>; <c>zoom camera by &lt;n&gt;</c> adds n.
///
/// <b>Units:</b> Flax is centimetre-based; this port uses metres. The source's <c>MinHeight</c> 30
/// and <c>DefaultPanSpeed</c> 600 become <b>0.3 m</b> and <b>6 m/s</b>. Pixels (the edge band) are a
/// count and are unchanged.
///
/// <b>Globals</b>: <c>CameraZoom</c>, <c>CameraFree</c>, <c>CameraPanX</c> / <c>CameraPanZ</c>,
/// <c>CameraEdgePan</c>, <c>CameraEdgeThickness</c> and <c>CameraPanSpeed</c>.
/// </summary>
public static class CameraRig
{
    public const string ZoomVariable = "CameraZoom";
    public const string FreeVariable = "CameraFree";
    public const string PanXVariable = "CameraPanX";
    public const string PanZVariable = "CameraPanZ";
    public const string EdgePanVariable = "CameraEdgePan";
    public const string EdgeThicknessVariable = "CameraEdgeThickness";
    public const string PanSpeedVariable = "CameraPanSpeed";

    /// <summary>As authored: the camera sits at the scene's own height and depth.</summary>
    public const double DefaultZoom = 1.0;

    /// <summary>Furthest out: the source's 0.25, which is four times the authored offsets.</summary>
    public const double MinZoom = 0.25;

    /// <summary>Closest in: a quarter of the authored offsets.</summary>
    public const double MaxZoom = 4.0;

    /// <summary>One wheel notch, or <c>camera zoom in</c>.</summary>
    public const double ZoomStep = 0.1;

    /// <summary>How many pixels from a screen edge count as "at the edge".</summary>
    public const double DefaultEdgeThickness = 12;

    /// <summary>Metres a free camera pans per second at zoom 1 (the source's 600 cm).</summary>
    public const double DefaultPanSpeed = 6;

    /// <summary>Never let zoom push the camera into the floor, in metres (the source's 30 cm).</summary>
    public const double MinHeight = 0.3;

    public static double ClampZoom(double zoom)
    {
        if (zoom < MinZoom)
            return MinZoom;
        if (zoom > MaxZoom)
            return MaxZoom;
        return zoom;
    }

    /// <summary>The zoom this game uses right now (1 when never set).</summary>
    public static double ZoomFrom(EventVariables variables)
    {
        if (variables == null || !variables.HasGlobal(ZoomVariable))
            return DefaultZoom;
        return ClampZoom(variables.GetGlobal(ZoomVariable).AsNumber());
    }

    /// <summary><c>zoom camera by &lt;n&gt;</c>: positive moves closer, negative further out.</summary>
    public static double ZoomBy(double zoom, double delta)
        => ClampZoom(ClampZoom(zoom) + delta);

    /// <summary><c>camera zoom in</c>.</summary>
    public static double ZoomedIn(double zoom) => ZoomBy(zoom, ZoomStep);

    /// <summary><c>camera zoom out</c>.</summary>
    public static double ZoomedOut(double zoom) => ZoomBy(zoom, -ZoomStep);

    /// <summary>Multiplier for the camera's height and depth offsets: smaller when zoomed in.</summary>
    public static double ScaleFor(double zoom) => 1.0 / ClampZoom(zoom);

    /// <summary>The height the camera sits above its focus at this zoom, never into the floor.</summary>
    public static double HeightFor(double baseHeight, double zoom)
    {
        if (baseHeight <= 0)
            return baseHeight; // a scene that authored no height keeps none
        double height = baseHeight * ScaleFor(zoom);
        // The floor is MinHeight, but never above the height the scene authored: a scene that sits
        // its camera low keeps its framing instead of being pushed up.
        return height < MinHeight ? Math.Min(baseHeight, MinHeight) : height;
    }

    /// <summary>The depth offset at this zoom (negative: behind the focus).</summary>
    public static double DepthFor(double baseDepth, double zoom) => baseDepth * ScaleFor(zoom);

    /// <summary>
    /// How far the free camera pans per second while zoomed in. Zooming in shrinks what is on screen,
    /// so the camera crosses the ground more slowly and a nudge stays a nudge.
    /// </summary>
    public static double PanSpeedFor(double baseSpeed, double zoom)
    {
        double speed = baseSpeed <= 0 ? DefaultPanSpeed : baseSpeed;
        return speed * ScaleFor(zoom);
    }

    /// <summary>The ground direction a written pan word means (<c>left</c>, <c>right</c>,
    /// <c>forward</c>/<c>up</c>, <c>backward</c>/<c>back</c>/<c>down</c>). The camera has no yaw in
    /// this project, so screen forward is world +Z and screen right is world +X.</summary>
    public static bool TryDirection(string written, out double dx, out double dz)
    {
        dx = 0;
        dz = 0;
        if (string.IsNullOrWhiteSpace(written))
            return false;
        switch (written.Trim().ToLowerInvariant())
        {
            case "left":
                dx = -1;
                return true;
            case "right":
                dx = 1;
                return true;
            case "forward":
            case "up":
                dz = 1;
                return true;
            case "backward":
            case "back":
            case "down":
                dz = -1;
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// Which way a pointer parked near a screen edge should pan the ground, as a unit vector. Both
    /// edges at once pan along the diagonal at no extra speed. The source reads screen Y growing
    /// downward; Misty's <c>Input.mousePosition</c> Y grows upward, so the two Y tests are swapped —
    /// the top of the screen pans +Z either way.
    /// </summary>
    public static bool EdgeDirection(double mouseX, double mouseY, double width, double height,
        double thickness, out double dx, out double dz)
    {
        dx = 0;
        dz = 0;
        if (width <= 0 || height <= 0)
            return false;
        if (thickness <= 0)
            thickness = DefaultEdgeThickness;

        if (mouseX < thickness)
            dx = -1;
        else if (mouseX > width - thickness)
            dx = 1;
        if (mouseY > height - thickness)
            dz = 1;
        else if (mouseY < thickness)
            dz = -1;

        if (dx == 0 && dz == 0)
            return false;
        double length = Math.Sqrt(dx * dx + dz * dz);
        dx /= length;
        dz /= length;
        return true;
    }

    /// <summary>
    /// <see cref="EdgeDirection"/> with the map taken out of it: a pointer over the minimap panel, a
    /// cell or a dot never pans the view, so using the map cannot slide the ground under the pointer.
    /// </summary>
    public static bool EdgePanDirection(double mouseX, double mouseY, double width, double height,
        double thickness, bool overMinimap, out double dx, out double dz)
    {
        if (overMinimap)
        {
            dx = 0;
            dz = 0;
            return false;
        }
        return EdgeDirection(mouseX, mouseY, width, height, thickness, out dx, out dz);
    }

    /// <summary>The direction the held pan keys ask for, combining whatever is down.</summary>
    public static bool KeyDirection(bool left, bool right, bool forward, bool backward,
        out double dx, out double dz)
    {
        dx = (right ? 1 : 0) - (left ? 1 : 0);
        dz = (forward ? 1 : 0) - (backward ? 1 : 0);
        if (dx == 0 && dz == 0)
            return false;
        double length = Math.Sqrt(dx * dx + dz * dz);
        dx /= length;
        dz /= length;
        return true;
    }

    /// <summary>Moves the pan focus, normalising a diagonal so it is no faster than a straight pan.</summary>
    public static void Step(double focusX, double focusZ, double dx, double dz, double distance,
        out double x, out double z)
    {
        x = focusX;
        z = focusZ;
        if (distance == 0 || (dx == 0 && dz == 0))
            return;
        double length = Math.Sqrt(dx * dx + dz * dz);
        x = focusX + dx / length * distance;
        z = focusZ + dz / length * distance;
    }

    /// <summary>True when the sheet set this global, so a default does not hide its value.</summary>
    public static bool HasGlobal(EventVariables variables, string name)
        => variables != null && variables.HasGlobal(name);

    /// <summary>A number global, or <paramref name="fallback"/> when nothing set it.</summary>
    public static double ReadGlobal(EventVariables variables, string name, double fallback)
    {
        if (variables == null || !variables.HasGlobal(name))
            return fallback;
        return variables.GetGlobal(name).AsNumber();
    }

    /// <summary>Writes a number global, so a sheet reads back what the rig is doing.</summary>
    public static void WriteGlobal(EventVariables variables, string name, double value)
    {
        if (variables == null)
            return;
        variables.SetGlobal(name, ValueBox.OfNumber(value));
    }

    /// <summary>True while a sheet says the rig drives the camera (`CameraFree 1`).</summary>
    public static bool Free(EventVariables variables)
        => ReadGlobal(variables, FreeVariable, 0) != 0;

    /// <summary>Edge pan is on unless a sheet turned it off (`CameraEdgePan 0`).</summary>
    public static bool EdgePanEnabled(EventVariables variables)
        => ReadGlobal(variables, EdgePanVariable, 1) != 0;

    /// <summary>
    /// True when the camera has to be placed again: the zoom or the focus moved since the rig last
    /// placed it. A tick where nothing moved leaves the transform alone, so a `shake`, a `look at` or
    /// any other code that moves the camera is not undone by an idle rig — which matters because a
    /// scene may call `camera free` only to drop a follow and never touch the wheel at all. (This
    /// gate is a port decision: the source places the camera every tick.)
    /// </summary>
    public static bool NeedsApply(double zoom, double panX, double panZ,
        double appliedZoom, double appliedPanX, double appliedPanZ)
        => Math.Abs(zoom - appliedZoom) > 0.0000001 ||
           Math.Abs(panX - appliedPanX) > 0.0000001 ||
           Math.Abs(panZ - appliedPanZ) > 0.0000001;
}
