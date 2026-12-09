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
/// camera), <c>CameraPanX</c> / <c>CameraPanZ</c> (the ground point the camera looks at, default 0).
/// </summary>
public sealed class CameraRig
{
    public const string ZoomVariable = "CameraZoom";
    public const string FreeVariable = "CameraFree";
    public const string PanXVariable = "CameraPanX";
    public const string PanZVariable = "CameraPanZ";

    public const double DefaultZoom = 1.0;
    public const double MinZoom = 0.25;
    public const double MaxZoom = 4.0;

    /// <summary>No zoom goes below this height, so the camera cannot end up in the ground.</summary>
    public const double MinHeight = 0.5;

    /// <summary>The height multiplier of one wheel notch towards the ground.</summary>
    public const double WheelStep = 0.85;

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
