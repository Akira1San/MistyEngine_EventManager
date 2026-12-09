using System;
using Game;

/// <summary>
/// The RTS free camera (Flax Task 26, sub-slice 60a), ported from <c>Runtime/CameraRig.cs</c> without
/// the Flax types: the zoom rule and the four globals a sheet reads and writes. No engine types live
/// here, so the harness drives it; the tick that moves the real camera is
/// <c>EventRuntime.Camera.cs</c>.
///
/// <b>Zoom</b> is the camera's height as a multiple of the height it was authored at, which is
/// Flax's rule: 0.25 to 4 times that height, with a floor so a tall camera cannot sink below the
/// ground. A small zoom brings the camera closer, a large one pulls it back. Zoom scales the height
/// <b>and</b> the depth behind the focus point — never the field of view — so the view keeps its
/// pitch and the ground keeps its true shape.
///
/// The source names the deeper rules this slice does not port yet: <c>PanSpeedFor</c>,
/// <c>EdgeDirection</c> and <c>KeyDirection</c> arrive with edge and key pan (60b), and the pitch
/// framing with 60c.
///
/// <b>Globals</b>: <c>CameraZoom</c> (default 1), <c>CameraFree</c> (1 while the rig drives the
/// camera), <c>CameraPanX</c> / <c>CameraPanZ</c> (the ground point the camera looks at, default 0),
/// and from 60b <c>CameraEdgePan</c> (on unless 0), <c>CameraEdgeThickness</c> (12 px) and
/// <c>CameraPanSpeed</c> (8 m/s at zoom 1).
/// </summary>
public sealed class CameraRig
{
    public const string ZoomVariable = "CameraZoom";
    public const string FreeVariable = "CameraFree";
    public const string PanXVariable = "CameraPanX";
    public const string PanZVariable = "CameraPanZ";
    public const string EdgePanVariable = "CameraEdgePan";
    public const string EdgeThicknessVariable = "CameraEdgeThickness";
    public const string PanSpeedVariable = "CameraPanSpeed";

    public const double DefaultZoom = 1.0;
    public const double MinZoom = 0.25;
    public const double MaxZoom = 4.0;

    /// <summary>No zoom goes below this height, so the camera cannot end up in the ground.</summary>
    public const double MinHeight = 0.5;

    /// <summary>The height multiplier of one wheel notch towards the ground.</summary>
    public const double WheelStep = 0.85;

    /// <summary>How close to a screen edge the pointer starts a pan, in pixels, when nothing sets it.</summary>
    public const double DefaultEdgeThickness = 12;

    /// <summary>Pan speed at zoom 1, in metres per second, when nothing sets it.</summary>
    public const double DefaultPanSpeed = 8;

    public double Zoom = DefaultZoom;
    public double PanX;
    public double PanZ;

    /// <summary>The camera's height above the ground at zoom 1, in metres.</summary>
    public double BaseHeight = 1.0;

    /// <summary>How far behind the focus point the camera stands at zoom 1, in metres.</summary>
    public double BaseDepth;

    /// <summary>A zoom is always inside 0.25 to 4, so a bad global cannot lose the camera.</summary>
    public static double ClampZoom(double zoom)
    {
        if (double.IsNaN(zoom))
            return DefaultZoom;
        return zoom < MinZoom ? MinZoom : zoom > MaxZoom ? MaxZoom : zoom;
    }

    /// <summary>The camera's height for a zoom, never under <see cref="MinHeight"/>.</summary>
    public static double HeightFor(double baseHeight, double zoom)
        => Math.Max(MinHeight, baseHeight * ClampZoom(zoom));

    /// <summary>How far behind the focus point the camera stands for a zoom.</summary>
    public static double DepthFor(double baseDepth, double zoom)
        => Math.Max(0, baseDepth * ClampZoom(zoom));

    /// <summary>
    /// The zoom after <paramref name="notches"/> wheel steps. Positive steps come closer (a smaller
    /// height), negative steps pull back, and the result stays inside the clamps.
    /// </summary>
    public static double WheelZoom(double zoom, double notches)
    {
        if (Math.Abs(notches) < 0.0001)
            return ClampZoom(zoom);
        return ClampZoom(ClampZoom(zoom) * Math.Pow(WheelStep, notches));
    }

    /// <summary>Edge pan is on unless a sheet turned it off (`CameraEdgePan 0`).</summary>
    public static bool EdgePanEnabled(EventVariables variables)
        => ReadGlobal(variables, EdgePanVariable, 1) != 0;

    /// <summary>How close to a screen edge the pointer starts a pan, in pixels.</summary>
    public static double EdgeThicknessOf(EventVariables variables)
    {
        double pixels = ReadGlobal(variables, EdgeThicknessVariable, DefaultEdgeThickness);
        return pixels > 0 ? pixels : DefaultEdgeThickness;
    }

    /// <summary>The pan speed at zoom 1, in metres per second.</summary>
    public static double PanSpeedOf(EventVariables variables)
    {
        double speed = ReadGlobal(variables, PanSpeedVariable, DefaultPanSpeed);
        return speed > 0 ? speed : DefaultPanSpeed;
    }

    /// <summary>
    /// Pan speed for a zoom (60b): a closer camera pans slower, and a pulled-back one faster, both in
    /// step with the height it shows, so the view moves the same amount of ground per second either
    /// way. Flax's <c>PanSpeedFor</c>.
    /// </summary>
    public static double PanSpeedFor(double baseSpeed, double zoom)
        => Math.Max(0, baseSpeed) * ClampZoom(zoom);

    /// <summary>
    /// Where a pointer near a screen edge asks the view to pan, in world XZ (x right, z forward).
    /// The pointer's coordinates are <c>Input.mousePosition</c>'s: pixels from the bottom left, so the
    /// top edge is +Z. False when the pointer is away from every edge. <paramref name="thickness"/> is
    /// cut to half the screen, so a huge band cannot swallow the whole view.
    /// </summary>
    public static bool EdgeDirection(double mouseX, double mouseY, double screenWidth,
        double screenHeight, double thickness, out double dx, out double dz)
    {
        dx = 0;
        dz = 0;
        if (screenWidth <= 0 || screenHeight <= 0 || thickness <= 0)
            return false;
        double band = Math.Min(thickness, Math.Min(screenWidth, screenHeight) * 0.5);
        if (mouseX <= band)
            dx -= 1;
        else if (mouseX >= screenWidth - band)
            dx += 1;
        if (mouseY >= screenHeight - band)
            dz += 1;
        else if (mouseY <= band)
            dz -= 1;
        return dx != 0 || dz != 0;
    }

    /// <summary>
    /// <see cref="EdgeDirection"/> with the map taken out of it: a pointer that is over the minimap
    /// panel, a cell or a dot never pans the view, so using the map cannot slide the ground away
    /// under the pointer (61c/60b). Everything else is the edge rule unchanged.
    /// </summary>
    public static bool EdgePanDirection(double mouseX, double mouseY, double screenWidth,
        double screenHeight, double thickness, bool overMinimap, out double dx, out double dz)
    {
        if (overMinimap)
        {
            dx = 0;
            dz = 0;
            return false;
        }
        return EdgeDirection(mouseX, mouseY, screenWidth, screenHeight, thickness, out dx, out dz);
    }

    /// <summary>
    /// The pan direction the held keys ask for, in world XZ. Forward is +Z and the left key moves
    /// -X, so the direction depends only on the keys, not on which way the camera faces (that is
    /// 60d's camera-relative work). False when no key is held or two opposite keys cancel out.
    /// </summary>
    public static bool KeyDirection(bool left, bool right, bool forward, bool back,
        out double dx, out double dz)
    {
        dx = 0;
        dz = 0;
        if (left)
            dx -= 1;
        if (right)
            dx += 1;
        if (forward)
            dz += 1;
        if (back)
            dz -= 1;
        return dx != 0 || dz != 0;
    }

    /// <summary>
    /// Turns a pan direction into a unit one, so a diagonal pans at the same speed as an edge and a
    /// corner does not go faster than a side.
    /// </summary>
    public static void NormalizeDirection(ref double dx, ref double dz)
    {
        double length = Math.Sqrt(dx * dx + dz * dz);
        if (length < 0.0001)
        {
            dx = 0;
            dz = 0;
            return;
        }
        dx /= length;
        dz /= length;
    }

    /// <summary>How far to pan this frame, in metres — speed times the frame time.</summary>
    public static double Step(double speed, double delta)
        => speed > 0 && delta > 0 ? speed * delta : 0;

    /// <summary>
    /// True when the camera has to be placed again: the zoom or the focus moved since the rig last
    /// placed it. A tick where nothing moved leaves the transform alone, so a `shake`, a `look at` or
    /// any other code that moves the camera is not undone by an idle rig — which matters because a
    /// scene may call `camera free` only to drop a follow and never touch the wheel at all.
    /// </summary>
    public static bool NeedsApply(double zoom, double panX, double panZ,
        double appliedZoom, double appliedPanX, double appliedPanZ)
        => Math.Abs(zoom - appliedZoom) > 0.0000001 ||
           Math.Abs(panX - appliedPanX) > 0.0000001 ||
           Math.Abs(panZ - appliedPanZ) > 0.0000001;

    /// <summary>
    /// True when arming has to place the camera: the rig's zoom or focus differs from what the scene
    /// camera was showing when it was measured (zoom 1 at the measured focus). A scene can author
    /// `CameraPanX` / `CameraPanZ` (or `CameraZoom`) and then call `camera free` to move the view to
    /// that spot; without this the arm would mark the camera as already placed and never go there.
    /// </summary>
    public static bool NeedsArmPlace(double zoom, double panX, double panZ,
        double measuredFocusX, double measuredFocusZ)
        => NeedsApply(zoom, panX, panZ, DefaultZoom, measuredFocusX, measuredFocusZ);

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
}
