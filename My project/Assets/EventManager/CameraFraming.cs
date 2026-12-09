using System;
using Game;

/// <summary>
/// The RTS camera framing (Flax Task 26, sub-slice 60c), ported from <c>Runtime/CameraFraming.cs</c>
/// without the Flax types: the height, depth and pitch a scene can author, the 1 to 90 degree pitch
/// clamp, and the back offset that puts the target in the middle of the view.
///
/// <b>The rule:</b> a camera that looks at a point from <c>height</c> above the ground at
/// <c>pitch</c> degrees must stand <c>height / tan(pitch)</c> behind that point for the point to be
/// in the middle of the screen. That is <see cref="BackOffset"/>. At 90 degrees the camera is straight
/// overhead, the tangent goes to infinity and the offset is zero — the straight-down mode.
///
/// <b>Globals</b>: <c>CameraHeight</c> (metres above the ground), <c>CameraDepth</c> (metres behind
/// the focus) and <c>CameraPitch</c> (degrees, 1 to 90). A scene can author any of them; a missing one
/// falls back to what the camera already had, and when none is authored the rig keeps its 60a
/// behaviour (measured height and depth, rotation untouched).
///
/// The defaults here (12 m, 60 degrees) are this port's choice: the Flax source is not on this
/// computer, so its own numbers could not be copied.
/// </summary>
public sealed class CameraFraming
{
    public const string HeightVariable = "CameraHeight";
    public const string DepthVariable = "CameraDepth";
    public const string PitchVariable = "CameraPitch";

    public const double DefaultHeight = 12;
    public const double DefaultPitch = 60;
    public const double MinPitch = 1;
    public const double MaxPitch = 90;

    public double Height = DefaultHeight;
    public double Depth;
    public double Pitch = DefaultPitch;

    /// <summary>True when the scene authored this global, so a missing one is not overridden.</summary>
    public bool HasHeight;
    public bool HasDepth;
    public bool HasPitch;

    /// <summary>True when a scene authored any of the three framing globals.</summary>
    public static bool HasAuthoring(EventVariables variables)
        => variables != null &&
           (variables.HasGlobal(HeightVariable) || variables.HasGlobal(DepthVariable) ||
            variables.HasGlobal(PitchVariable));

    public static double ReadHeight(EventVariables variables)
        => Math.Max(0, CameraRig.ReadGlobal(variables, HeightVariable, DefaultHeight));

    public static double ReadDepth(EventVariables variables)
        => Math.Max(0, CameraRig.ReadGlobal(variables, DepthVariable, 0));

    public static double ReadPitch(EventVariables variables)
        => ClampPitch(CameraRig.ReadGlobal(variables, PitchVariable, DefaultPitch));

    /// <summary>A pitch is always 1 to 90 degrees: below 1 the view is the ground itself, and past
    /// 90 the camera would look up at the sky.</summary>
    public static double ClampPitch(double pitch)
    {
        if (double.IsNaN(pitch))
            return DefaultPitch;
        return pitch < MinPitch ? MinPitch : pitch > MaxPitch ? MaxPitch : pitch;
    }

    /// <summary>True at 90 degrees, where the camera stands straight above the focus.</summary>
    public static bool StraightDown(double pitch)
        => ClampPitch(pitch) >= MaxPitch - 0.0001;

    /// <summary>
    /// How far behind the focus point the camera stands so the focus is in the middle of the view:
    /// <c>height / tan(pitch)</c>. Zero at 90 degrees, where the camera is straight overhead.
    /// </summary>
    public static double BackOffset(double height, double pitch)
    {
        double h = Math.Max(0, height);
        double p = ClampPitch(pitch);
        if (StraightDown(p))
            return 0;
        double back = h / Math.Tan(p * Math.PI / 180);
        return back > 0 ? back : 0;
    }
}
