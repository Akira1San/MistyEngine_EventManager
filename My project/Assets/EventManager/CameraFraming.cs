using System;

/// <summary>
/// The RTS camera framing (Flax Task 26, sub-slice 60c), ported from <c>Runtime/CameraFraming.cs</c>:
/// the pitch clamp and the back offset that puts the target in the middle of the view. No engine
/// types live here, so the harness drives it; the bridge applies it to the real camera.
///
/// <b>The source's model:</b> the camera sits at <c>target + (0, height, depth)</c> and is rotated
/// <c>Euler(pitch, 0, 0)</c>. The depth is <b>negative</b> — the camera stands behind the target in
/// -Z — and the target lands in the middle of the screen only when
/// <c>depth = -height / tan(pitch)</c>, which is <see cref="CenteredDepth"/>. At 90° the view looks
/// straight down, the tangent goes to infinity and no backward offset is needed.
///
/// <b>Globals</b>: <c>CameraHeight</c>, <c>CameraDepth</c> and <c>CameraPitch</c>, read by the bridge.
/// The source authors them in a scene; a missing one falls back to the camera's own framing.
/// </summary>
public static class CameraFraming
{
    public const string HeightVariable = "CameraHeight";
    public const string DepthVariable = "CameraDepth";
    public const string PitchVariable = "CameraPitch";

    /// <summary>Default pitch: the oblique top-down view the source's scenes already use.</summary>
    public const double DefaultPitch = 45.0;

    /// <summary>A flat view cannot be squared up with the world; 1° keeps a little depth.</summary>
    public const double MinPitch = 1.0;

    /// <summary>Straight down.</summary>
    public const double MaxPitch = 90.0;

    /// <summary>Keeps an authored pitch inside what a top-down camera can use.</summary>
    public static double ClampPitch(double pitch)
    {
        if (pitch < MinPitch)
            return MinPitch;
        if (pitch > MaxPitch)
            return MaxPitch;
        return pitch;
    }

    /// <summary>True at 90 degrees, where the camera stands straight above the focus.</summary>
    public static bool StraightDown(double pitch) => ClampPitch(pitch) >= MaxPitch;

    /// <summary>How far behind the target the camera must sit so the target is centred:
    /// <c>height / tan(pitch)</c>. Straight down (90°) needs none.</summary>
    public static double BackOffset(double height, double pitch)
    {
        double tangent = Math.Tan(ClampPitch(pitch) * Math.PI / 180.0);
        if (tangent <= 1e-9)
            return 0.0;
        return Math.Max(0.0, height) / tangent;
    }

    /// <summary>The <c>CameraDepth</c> value that centres the target for this height and pitch
    /// (negative: behind the target, since forward is +Z).</summary>
    public static double CenteredDepth(double height, double pitch)
        => -BackOffset(height, pitch);
}
